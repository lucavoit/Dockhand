using System.Buffers.Binary;
using Dockhand.Core.Configuration;
using Dockhand.Core.Linux;
using Dockhand.Core.Popups;
using Dockhand.Core.Remote;
using Dockhand.Core.Runtime;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SkiaSharp;
using Tmds.DBus.Protocol;

namespace Dockhand.Host.Linux;

/// <summary>
/// The tray icon on Linux, as a StatusNotifierItem with a dbusmenu: what KDE shows by itself and GNOME with
/// its AppIndicator extension. The desktop draws both, so nothing of a UI framework is loaded here either.
/// </summary>
internal sealed class LinuxTrayIcon(DeckRuntime runtime, DeckPaths paths, ProfileStore profiles, RemoteServer remote, IDeckOverlay overlay,
    IHostApplicationLifetime lifetime, Updates updates, ILogger<LinuxTrayIcon> log) : IHostedService
{
    private const string Watcher = "org.kde.StatusNotifierWatcher", Item = "org.kde.StatusNotifierItem", Menu = "com.canonical.dbusmenu";
    private const string ItemPath = "/StatusNotifierItem", MenuPath = "/MenuBar";

    private readonly TrayMenu _menu = new(runtime, paths, profiles, remote, overlay, lifetime, updates);
    private DBusConnection? _bus;
    private IDisposable? _watch;
    private uint _revision = 1;

    /// <summary>Tests use a bus of their own.</summary>
    internal Func<Task<DBusConnection?>> Connect { get; set; } = () => LinuxBus.ConnectAsync();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            _bus = await Connect();
            if (_bus is null)
            {
                log.LogInformation("No desktop session here, so no tray icon");
                return;
            }
            _bus.AddMethodHandler(new Handler(ItemPath, OnItem));
            _bus.AddMethodHandler(new Handler(MenuPath, OnMenu));
            // Also when the desktop's panel starts later, or again after a crash.
            _watch = await _bus.WatchServiceAsync(Watcher, there =>
            {
                if (there)
                    _ = RegisterAsync();
                else
                    log.LogInformation("This desktop shows no tray icons at the moment; Dockhand in the application menu opens the editor");
            });
            runtime.StateChanged += OnStateChanged;
            updates.Changed += OnStateChanged;
        }
        catch (Exception ex) when (ex is DBusExceptionBase or InvalidOperationException)
        {
            log.LogWarning("Tray icon unavailable: {Message}", ex.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        runtime.StateChanged -= OnStateChanged;
        updates.Changed -= OnStateChanged;
        _watch?.Dispose();
        _bus?.Dispose(); // the desktop removes the icon with the connection
        return Task.CompletedTask;
    }

    private async Task RegisterAsync()
    {
        try
        {
            await _bus!.CallAsync(Watcher, "/StatusNotifierWatcher", Watcher, "RegisterStatusNotifierItem", "s", (ref MessageWriter w) => w.WriteString(ItemPath));
        }
        catch (Exception ex) when (ex is DBusExceptionBase or ObjectDisposedException)
        {
            log.LogWarning("The desktop didn't take the tray icon: {Message}", ex.Message);
        }
    }

    private void OnStateChanged()
    {
        if (_bus is not { } bus)
            return;
        try
        {
            Signal(bus, ItemPath, Item, "NewToolTip", null, null);
            Signal(bus, MenuPath, Menu, "LayoutUpdated", "ui", (ref MessageWriter w) => { w.WriteUInt32(Interlocked.Increment(ref _revision)); w.WriteInt32(0); });
        }
        catch (Exception ex) when (ex is DBusExceptionBase or ObjectDisposedException)
        {
            // signed out
        }
    }

    private static void Signal(DBusConnection bus, string path, string on, string name, string? signature, LinuxBus.WriteBody? body)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteSignalHeader(null, path, on, name, signature);
            body?.Invoke(ref writer);
            bus.TrySendMessage(writer.CreateMessage());
        }
        finally
        {
            writer.Dispose();
        }
    }

    private void Run(Action action) => _ = Task.Run(() =>
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Tray action failed");
        }
    });

    private static void Reply(MethodContext context, string? signature = null, LinuxBus.WriteBody? body = null)
    {
        if (context.NoReplyExpected)
            return;
        var writer = context.CreateReplyWriter(signature);
        try
        {
            body?.Invoke(ref writer);
            context.Reply(writer.CreateMessage());
        }
        finally
        {
            writer.Dispose();
        }
    }

    // ---- the icon ----

    private void OnItem(MethodContext context)
    {
        var request = context.Request;
        switch (request.InterfaceAsString, request.MemberAsString)
        {
            case (LinuxBus.Properties, "GetAll"):
                Reply(context, "a{sv}", (ref MessageWriter w) => w.WriteDictionary(ItemProperties()));
                break;
            case (LinuxBus.Properties, "Get"):
                var reader = request.GetBodyReader();
                reader.ReadString();
                if (ItemProperties().TryGetValue(reader.ReadString(), out var value))
                    Reply(context, "v", (ref MessageWriter w) => w.WriteVariant(value));
                else
                    context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", "No such property");
                break;
            case (Item, "Activate" or "SecondaryActivate"):
                Run(_menu.Activate);
                Reply(context);
                break;
            case (Item, "ContextMenu" or "Scroll" or "ProvideXdgActivationToken"):
                Reply(context);
                break;
        }
    }

    private Dictionary<string, VariantValue> ItemProperties() => new()
    {
        ["Category"] = "Hardware",
        ["Id"] = "dockhand",
        ["Title"] = "Dockhand",
        ["Status"] = "Active",
        ["WindowId"] = 0,
        ["IconName"] = "",
        ["IconPixmap"] = Icon.Value,
        ["OverlayIconName"] = "",
        ["AttentionIconName"] = "",
        ["ToolTip"] = VariantValue.Struct("", Pixmaps([]), "Dockhand", _menu.Tooltip),
        ["ItemIsMenu"] = false,
        ["Menu"] = new ObjectPath(MenuPath),
    };

    private static readonly Lazy<VariantValue> Icon = new(() =>
    {
        using var stream = typeof(LinuxTrayIcon).Assembly.GetManifestResourceStream("dockhand.png")!;
        using var picture = SKBitmap.Decode(stream);
        return Pixmaps([.. new[] { 22, 32, 48, 64 }.Select(size => Pixmap(picture, size))]);
    });

    /// <summary>a(iiay): width, height, and the pixels as big-endian ARGB.</summary>
    private static VariantValue Pixmaps(IReadOnlyList<(int Size, byte[] Pixels)> pictures)
    {
        var array = new Array<Struct<int, int, Array<byte>>>();
        foreach (var (size, pixels) in pictures)
            array.Add(Struct.Create(size, size, new Array<byte>(pixels)));
        return array.AsVariantValue();
    }

    private static (int, byte[]) Pixmap(SKBitmap picture, int size)
    {
        using var small = picture.Resize(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var bytes = small.Bytes;
        for (var i = 0; i < bytes.Length; i += 4)
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(i), BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(i)));
        return (size, bytes);
    }

    // ---- its menu ----

    private void OnMenu(MethodContext context)
    {
        var request = context.Request;
        var reader = request.GetBodyReader();
        switch (request.InterfaceAsString, request.MemberAsString)
        {
            case (Menu, "GetLayout"):
                var parent = reader.ReadInt32();
                var depth = reader.ReadInt32();
                var root = new TrayEntry(0, "", Children: _menu.Entries());
                if (Find(root, parent) is not { } from)
                {
                    context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "No such entry");
                    break;
                }
                Reply(context, "u(ia{sv}av)", (ref MessageWriter w) =>
                {
                    w.WriteUInt32(Volatile.Read(ref _revision));
                    w.WriteStructureStart();
                    w.WriteInt32(from.Id);
                    w.WriteDictionary(Describe(from));
                    w.WriteArray(Children(from, depth));
                });
                break;
            case (Menu, "GetGroupProperties"):
                var ids = reader.ReadArrayOfInt32();
                var all = new TrayEntry(0, "", Children: _menu.Entries());
                Reply(context, "a(ia{sv})", (ref MessageWriter w) =>
                {
                    var array = w.WriteArrayStart(DBusType.Struct);
                    foreach (var entry in Flat(all).Where(e => ids.Length == 0 || ids.Contains(e.Id)))
                    {
                        w.WriteStructureStart();
                        w.WriteInt32(entry.Id);
                        w.WriteDictionary(Describe(entry));
                    }
                    w.WriteArrayEnd(array);
                });
                break;
            case (Menu, "GetProperty"):
                var of = reader.ReadInt32();
                var name = reader.ReadString();
                if (Find(new TrayEntry(0, "", Children: _menu.Entries()), of) is { } one && Describe(one).TryGetValue(name, out var fact))
                    Reply(context, "v", (ref MessageWriter w) => w.WriteVariant(fact));
                else
                    context.ReplyError("org.freedesktop.DBus.Error.InvalidArgs", "No such property");
                break;
            case (Menu, "Event"):
                Click(reader.ReadInt32(), reader.ReadString());
                Reply(context);
                break;
            case (Menu, "EventGroup"):
                var end = reader.ReadArrayStart(DBusType.Struct);
                while (reader.HasNext(end))
                {
                    reader.AlignStruct();
                    Click(reader.ReadInt32(), reader.ReadString());
                    reader.ReadVariantValue();
                    reader.ReadUInt32();
                }
                Reply(context, "ai", (ref MessageWriter w) => w.WriteArray(Array.Empty<int>()));
                break;
            case (Menu, "AboutToShow"):
                Reply(context, "b", (ref MessageWriter w) => w.WriteBool(true)); // read it again: the pages may be others now
                break;
            case (Menu, "AboutToShowGroup"):
                var shown = reader.ReadArrayOfInt32();
                Reply(context, "aiai", (ref MessageWriter w) => { w.WriteArray(shown); w.WriteArray(Array.Empty<int>()); });
                break;
            case (LinuxBus.Properties, "GetAll"):
                Reply(context, "a{sv}", (ref MessageWriter w) => w.WriteDictionary(MenuProperties()));
                break;
            case (LinuxBus.Properties, "Get"):
                reader.ReadString();
                if (MenuProperties().TryGetValue(reader.ReadString(), out var value))
                    Reply(context, "v", (ref MessageWriter w) => w.WriteVariant(value));
                else
                    context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", "No such property");
                break;
        }
    }

    private static Dictionary<string, VariantValue> MenuProperties() => new()
    {
        ["Version"] = 3u, ["TextDirection"] = "ltr", ["Status"] = "normal", ["IconThemePath"] = VariantValue.Array(Array.Empty<string>()),
    };

    private void Click(int id, string what)
    {
        if (what == "clicked" && Find(new TrayEntry(0, "", Children: _menu.Entries()), id)?.Run is { } run)
            Run(run);
    }

    private static IEnumerable<TrayEntry> Flat(TrayEntry entry) => [entry, .. (entry.Children ?? []).SelectMany(Flat)];

    private static TrayEntry? Find(TrayEntry root, int id) => Flat(root).FirstOrDefault(e => e.Id == id);

    private static VariantValue[] Children(TrayEntry entry, int depth) => depth == 0 ? [] :
        [.. (entry.Children ?? []).Select(c => VariantValue.Struct(c.Id, new Dict<string, VariantValue>(Describe(c)).AsVariantValue(), VariantValue.ArrayOfVariant(Children(c, depth - 1))))];

    private static Dictionary<string, VariantValue> Describe(TrayEntry entry)
    {
        var facts = new Dictionary<string, VariantValue>();
        if (entry.Id == 0)
            facts["children-display"] = "submenu";
        else if (entry.Text is null)
            facts["type"] = "separator";
        else
        {
            facts["label"] = entry.Text.Replace("_", "__"); // one alone marks the letter for the keyboard
            facts["enabled"] = entry.Enabled;
            if (entry.Children is not null)
                facts["children-display"] = "submenu";
            if (entry.Checked)
            {
                facts["toggle-type"] = "checkmark";
                facts["toggle-state"] = 1;
            }
        }
        return facts;
    }

    private sealed class Handler(string path, Action<MethodContext> handle) : IPathMethodHandler
    {
        public string Path => path;
        public bool HandlesChildPaths => false;

        public ValueTask HandleMethodAsync(MethodContext context)
        {
            handle(context); // what isn't answered here gets "unknown method" from the library
            return default;
        }
    }
}
