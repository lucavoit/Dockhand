using Tmds.DBus.Protocol;

namespace Dockhand.Core.Linux;

/// <summary>
/// D-Bus, over which Linux desktops offer what Windows has an API for. The library is the one the
/// editor's Avalonia already brings along; it is only loaded on Linux.
/// </summary>
public static class LinuxBus
{
    public const string Properties = "org.freedesktop.DBus.Properties";

    public delegate void WriteBody(ref MessageWriter writer);

    /// <summary>A connection of its own, or null when this session has no bus (a container, a bare terminal).</summary>
    public static async Task<DBusConnection?> ConnectAsync(bool system = false)
    {
        if ((system ? DBusAddress.System : DBusAddress.Session) is not { Length: > 0 } address)
            return null;
        return await ConnectToAsync(address);
    }

    internal static async Task<DBusConnection?> ConnectToAsync(string address)
    {
        var bus = new DBusConnection(address);
        try
        {
            await bus.ConnectAsync();
            return bus;
        }
        catch (DBusConnectionException)
        {
            bus.Dispose();
            return null;
        }
    }

    private static MessageBuffer Message(DBusConnection bus, string to, string path, string on, string member, string? signature, WriteBody? body)
    {
        var writer = bus.GetMessageWriter();
        try
        {
            writer.WriteMethodCallHeader(to, path, on, member, signature, MessageFlags.None);
            body?.Invoke(ref writer);
            return writer.CreateMessage();
        }
        finally
        {
            writer.Dispose();
        }
    }

    public static Task CallAsync(this DBusConnection bus, string to, string path, string on, string member, string? signature = null, WriteBody? body = null) =>
        bus.CallMethodAsync(Message(bus, to, path, on, member, signature, body));

    public static Task<T> CallAsync<T>(this DBusConnection bus, string to, string path, string on, string member, string? signature, WriteBody? body, MessageValueReader<T> read) =>
        bus.CallMethodAsync(Message(bus, to, path, on, member, signature, body), read, null);

    public static Task<VariantValue> GetAsync(this DBusConnection bus, string to, string path, string on, string property) =>
        bus.CallAsync(to, path, Properties, "Get", "ss", (ref MessageWriter w) => { w.WriteString(on); w.WriteString(property); }, static (m, _) => m.GetBodyReader().ReadVariantValue());

    public static Task<Dictionary<string, VariantValue>> GetAllAsync(this DBusConnection bus, string to, string path, string on) =>
        bus.CallAsync(to, path, Properties, "GetAll", "s", (ref MessageWriter w) => w.WriteString(on), static (m, _) => m.GetBodyReader().ReadDictionaryOfStringToVariantValue());

    /// <summary>Calls <paramref name="handler"/> for each signal until the result is disposed. A null means any.</summary>
    public static ValueTask<IDisposable> OnAsync<T>(this DBusConnection bus, string? from, string? path, string on, string signal, MessageValueReader<T> read, Action<T> handler) =>
        bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = from, Path = path, Interface = on, Member = signal }, read,
            (Notification<T> n) =>
            {
                if (n.HasValue)
                    handler(n.Value);
            }, emitOnCapturedContext: false);

    /// <summary>Tells whether a service is there now and whenever that changes.</summary>
    public static async Task<IDisposable> WatchServiceAsync(this DBusConnection bus, string name, Action<bool> changed)
    {
        var watch = await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged", Arg0 = name },
            static (m, _) =>
            {
                var reader = m.GetBodyReader();
                reader.ReadString();
                reader.ReadString();
                return reader.ReadString().Length > 0;
            },
            (Notification<bool> n) =>
            {
                if (n.HasValue)
                    changed(n.Value);
            }, emitOnCapturedContext: false);
        changed(await bus.HasServiceAsync(name));
        return watch;
    }

    public static Task<bool> HasServiceAsync(this DBusConnection bus, string name) =>
        bus.CallAsync("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameHasOwner", "s", (ref MessageWriter w) => w.WriteString(name), static (m, _) => m.GetBodyReader().ReadBool());
}
