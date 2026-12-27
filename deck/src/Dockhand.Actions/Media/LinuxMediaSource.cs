using System.Runtime.Versioning;
using Dockhand.Core.Linux;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace Dockhand.Actions.Media;

/// <summary>Reads what players say about themselves on D-Bus (MPRIS): Spotify, browsers, VLC and nearly all others do.</summary>
[SupportedOSPlatform("linux")]
internal sealed class LinuxMediaSource(Func<Task<DBusConnection?>> connect) : IMediaSource
{
    private const string Prefix = "org.mpris.MediaPlayer2.", PlayerPath = "/org/mpris/MediaPlayer2", Player = "org.mpris.MediaPlayer2.Player";
    private const int MaxCover = 8 * 1024 * 1024;

    private static readonly HttpClient Web = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaxCover };

    private readonly Dictionary<string, (string Key, SKImage? Cover, int Tries)> _covers = [];
    private readonly Dictionary<string, long> _played = [];
    private readonly List<IDisposable> _watches = [];
    private DBusConnection? _bus;

    public LinuxMediaSource() : this(() => LinuxBus.ConnectAsync()) { }

    public event Action? Changed;

    public async Task<IReadOnlyList<MediaTrack>> ReadAsync(CancellationToken ct)
    {
        if (_bus is null)
        {
            _bus = await connect();
            if (_bus is null)
                return [];
            _watches.Add(await _bus.OnAsync(null, PlayerPath, LinuxBus.Properties, "PropertiesChanged", static (_, _) => true, _ => Changed?.Invoke()));
            _watches.Add(await _bus.OnAsync(null, PlayerPath, Player, "Seeked", static (_, _) => true, _ => Changed?.Invoke()));
            _watches.Add(await _bus.OnAsync("org.freedesktop.DBus", null, "org.freedesktop.DBus", "NameOwnerChanged", static (m, _) => m.GetBodyReader().ReadString(), name =>
            {
                if (name.StartsWith(Prefix, StringComparison.Ordinal))
                    Changed?.Invoke();
            }));
        }
        var names = await _bus.CallAsync("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "ListNames", null, null, static (m, _) => m.GetBodyReader().ReadArrayOfString());
        var tracks = new List<MediaTrack>();
        // playerctld only repeats what the others say.
        foreach (var name in names.Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && !n.EndsWith(".playerctld", StringComparison.Ordinal)))
        {
            try
            {
                var player = await _bus.GetAllAsync(name, PlayerPath, Player).WaitAsync(TimeSpan.FromSeconds(2), ct);
                if (await ReadAsync(name[Prefix.Length..], player, ct) is { } track)
                    tracks.Add(track);
            }
            catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException or InvalidOperationException)
            {
                // The app closed, or hangs; the others still count.
            }
        }
        foreach (var track in tracks.Where(t => t.Playing))
            _played[track.App] = track.ReadAt;
        return [.. tracks.OrderByDescending(t => _played.GetValueOrDefault(t.App))];
    }

    private async Task<MediaTrack?> ReadAsync(string app, Dictionary<string, VariantValue> player, CancellationToken ct)
    {
        var status = Text(player, "PlaybackStatus");
        if (status is not ("Playing" or "Paused") || !player.TryGetValue("Metadata", out var data) || data.Type != VariantValueType.Dictionary)
            return null;
        var song = data.GetDictionary<string, VariantValue>();
        if (Text(song, "xesam:title") is not { Length: > 0 } title)
            return null;
        var artist = song.TryGetValue("xesam:artist", out var artists) && artists.Type == VariantValueType.Array ? string.Join(", ", artists.GetArray<string>()) : "";
        return new MediaTrack(app, title, artist, status == "Playing")
        {
            Cover = await CoverAsync(app, $"{title}\n{artist}\n{Text(song, "xesam:album")}", Text(song, "mpris:artUrl"), ct),
            Position = Time(player, "Position"),
            Length = Time(song, "mpris:length"),
        };
    }

    private static string? Text(Dictionary<string, VariantValue> values, string name) =>
        values.TryGetValue(name, out var v) && v.Type == VariantValueType.String ? v.GetString() : null;

    /// <summary>In microseconds; players disagree on the type of number.</summary>
    private static TimeSpan Time(Dictionary<string, VariantValue> values, string name)
    {
        var microseconds = !values.TryGetValue(name, out var v) ? 0 : v.Type switch
        {
            VariantValueType.Int64 => v.GetInt64(),
            VariantValueType.UInt64 => (long)Math.Min(v.GetUInt64(), long.MaxValue),
            VariantValueType.Int32 => v.GetInt32(),
            VariantValueType.UInt32 => v.GetUInt32(),
            VariantValueType.Double => (long)v.GetDouble(),
            _ => 0,
        };
        // A stream without an end gives an impossible length.
        return microseconds is > 0 and < 7L * 24 * 3600 * 1_000_000 ? TimeSpan.FromMicroseconds(microseconds) : TimeSpan.Zero;
    }

    /// <summary>The cover, loaded once per song. Apps often announce the title before the cover, so a missing one is asked for again a few times.</summary>
    private async Task<SKImage?> CoverAsync(string app, string song, string? address, CancellationToken ct)
    {
        var key = $"{song}\n{address}";
        var known = _covers.GetValueOrDefault(app);
        var tries = known.Key == key ? known.Tries : 0;
        if (known.Key == key && (known.Cover is not null || tries >= 5))
            return known.Cover;
        SKImage? cover = null;
        try
        {
            if (await LoadAsync(address, ct) is { } bytes)
                cover = CoverArt.Decode(bytes, "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or FormatException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // The key shows the song without it.
        }
        _covers[app] = (key, cover, tries + 1);
        return cover;
    }

    private static async Task<byte[]?> LoadAsync(string? address, CancellationToken ct)
    {
        if (address is null)
            return null;
        if (address.StartsWith("data:image/", StringComparison.Ordinal) && address.IndexOf(";base64,", StringComparison.Ordinal) is > 0 and var at)
            return address.Length < MaxCover ? Convert.FromBase64String(address[(at + 8)..]) : null;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return null;
        if (uri.IsFile)
            return new FileInfo(uri.LocalPath) is { Exists: true, Length: < MaxCover } file ? await File.ReadAllBytesAsync(file.FullName, ct) : null;
        return uri.Scheme is "https" or "http" ? await Web.GetByteArrayAsync(uri, ct) : null;
    }

    public Task<bool> SkipAsync(string app, bool next) => CommandAsync(app, next ? MediaCommand.Next : MediaCommand.Previous);

    public async Task<bool> CommandAsync(string app, MediaCommand command)
    {
        if (_bus is null)
            return false;
        await _bus.CallAsync(Prefix + app, PlayerPath, Player, command.ToString()).WaitAsync(TimeSpan.FromSeconds(2));
        return true;
    }

    public void Dispose()
    {
        foreach (var watch in _watches)
            watch.Dispose();
        _bus?.Dispose();
        Changed = null;
    }
}
