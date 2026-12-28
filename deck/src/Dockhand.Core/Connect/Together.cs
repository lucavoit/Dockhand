using System.Text.Json;
using System.Text.Json.Nodes;
using Dockhand.Core.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dockhand.Core.Connect;

/// <summary>What Dockhand and Feierabend tell each other. On from the start, and only while both run.</summary>
public sealed record TogetherLinks(bool End = true, bool Ride = true, bool Heli = true)
{
    public const string EndName = "end", RideName = "ride", HeliName = "heli";

    /// <summary>With one switch set, or null for a name there is none for.</summary>
    public TogetherLinks? With(string name, bool on) => name switch
    {
        EndName => this with { End = on },
        RideName => this with { Ride = on },
        HeliName => this with { Heli = on },
        _ => null,
    };
}

/// <summary>What the other app says about the workday (docs/CONNECT.md, "Together"). Everything can be left out.</summary>
public sealed record WorkdayStatus
{
    public const string NotIn = "notIn", Working = "working", OnBreak = "break", Over = "done";

    public string Status { get; init; } = NotIn;
    public DateTimeOffset? DayEnds { get; init; }

    /// <summary>The PC is in use on a workday, but nobody clocked in.</summary>
    public bool ClockInDue { get; init; }
    public bool BreakDue { get; init; }

    /// <summary>The app's window is the one in use.</summary>
    public bool Front { get; init; }

    /// <summary>Heli walked out of the app's window and is on his way to the deck.</summary>
    public bool HeliLeft { get; init; }

    /// <summary>The app introduced Helpmut already.</summary>
    public bool Met { get; init; }

    /// <summary>Heli is in the app's reward for the end of the day. He goes there even when something calls.</summary>
    public bool InReward { get; init; }

    /// <summary>"vacation", "sick" or "rest" while nobody clocked in on a day off.</summary>
    public string? DayOff { get; init; }

    /// <summary>"goal" or "plus" for a few seconds after a small win. Calm means without jumping.</summary>
    public string? Cheer { get; init; }
    public bool Calm { get; init; }

    public bool AtWork => Status is Working or OnBreak;
}

/// <summary>The way home that fits the workday: when to leave for it, and when it departs.</summary>
public sealed record RideHome(string Line, DateTimeOffset Leave, DateTimeOffset Departs);

/// <summary>For the settings: is the other app there, and what do the switches say?</summary>
public sealed record TogetherInfo(bool Online, TogetherLinks Links, bool Met);

/// <summary>
/// The connection between Dockhand and Feierabend. It uses Dockhand Connect: Feierabend sends its workday, and gets the
/// switches, the ride home and where Heli is. The switches are kept here, once for both apps.
/// </summary>
public sealed class Together
{
    public const string Partner = "feierabend";
    public const string OnDeck = "deck", InApp = "app", InBoth = "both";

    private sealed class Book
    {
        public TogetherLinks Links { get; set; } = new();
        public bool Met { get; set; }
    }

    private readonly ConnectHub _hub;
    private readonly string _path;
    private readonly ILogger _log;
    private readonly object _gate = new();
    private readonly Book _book;
    private WorkdayStatus? _status;
    private RideHome? _ride;
    private string _heli = InBoth;
    private string? _sent;

    public Together(ConnectHub hub, DeckPaths paths, ILogger<Together>? log = null)
    {
        (_hub, _path, _log) = (hub, Path.Combine(paths.DataDirectory, "together.json"), log ?? NullLogger<Together>.Instance);
        _book = Read(_path) ?? new Book();
        hub.Subscribed += app =>
        {
            if (app == Partner)
                Send(always: true);
        };
    }

    /// <summary>The workday, a switch or the connection changed.</summary>
    public event Action? Changed;

    public bool IsOnline => _hub.IsOnline(Partner);

    public TogetherLinks Links { get { lock (_gate) return _book.Links; } }

    /// <summary>The workday, or null while the other app isn't running.</summary>
    public WorkdayStatus? Day { get { lock (_gate) if (_status is null) return null; return IsOnline ? _status : null; } }

    /// <summary>When the workday ends, if that is shared and still ahead of being over.</summary>
    public DateTimeOffset? DayEnds => Links.End && Day is { AtWork: true, DayEnds: { } end } ? end : null;

    /// <summary>True while Heli can walk over to the other app.</summary>
    public bool HeliMayVisit => Links.Heli && Day is not null;

    public bool Met { get { lock (_gate) return _book.Met; } }

    public TogetherInfo Info => new(IsOnline, Links, Day?.Met == true);

    /// <summary>Whether Helpmut introduced himself in Dockhand, for the editor, which has no connection of its own.</summary>
    public static bool WasMet(DeckPaths paths) => Read(Path.Combine(paths.DataDirectory, "together.json"))?.Met == true;

    public void Update(WorkdayStatus status)
    {
        lock (_gate)
        {
            if (_status == status)
                return;
            _status = status;
        }
        Changed?.Invoke();
    }

    /// <summary>False if there is no such switch.</summary>
    public bool Switch(string name, bool on)
    {
        lock (_gate)
        {
            if (_book.Links.With(name, on) is not { } links)
                return false;
            if (links == _book.Links)
                return true;
            _book.Links = links;
            Write();
        }
        Send();
        Changed?.Invoke();
        return true;
    }

    public void WasIntroduced()
    {
        lock (_gate)
        {
            if (_book.Met)
                return;
            _book.Met = true;
            Write();
        }
        Send();
    }

    /// <summary>The ride to show in the other app; null for none.</summary>
    public void Offer(RideHome? ride)
    {
        lock (_gate)
            _ride = ride;
        Send();
    }

    /// <summary>Says where Heli is: <see cref="OnDeck"/>, <see cref="InApp"/>, or <see cref="InBoth"/> while each app has its own.</summary>
    public void HeliIs(string where)
    {
        lock (_gate)
            _heli = where;
        Send();
    }

    internal string Heli { get { lock (_gate) return _heli; } }

    /// <summary>Sends what the other app should know, if it is news.</summary>
    private void Send(bool always = false)
    {
        JsonObject news;
        lock (_gate)
        {
            var (links, ride) = (_book.Links, _book.Links.Ride ? _ride : null);
            news = new JsonObject
            {
                ["event"] = "together",
                ["links"] = new JsonObject { [TogetherLinks.EndName] = links.End, [TogetherLinks.RideName] = links.Ride, [TogetherLinks.HeliName] = links.Heli },
                ["ride"] = ride is null ? null : new JsonObject { ["line"] = ride.Line, ["leave"] = ride.Leave.ToString("o"), ["departs"] = ride.Departs.ToString("o") },
                ["heli"] = links.Heli ? _heli : InBoth,
                ["met"] = _book.Met,
            };
            var text = news.ToJsonString();
            if (text == _sent && !always)
                return;
            _sent = text;
        }
        _hub.Emit(Partner, news);
    }

    private static Book? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Book>(File.ReadAllText(path), ConnectJson.Options) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null; // the switches are on again, and he says hello once more
        }
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var next = _path + ".new";
            File.WriteAllText(next, JsonSerializer.Serialize(_book, ConnectJson.Options));
            File.Move(next, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Could not save {Path}: {Message}", _path, ex.Message);
        }
    }
}
