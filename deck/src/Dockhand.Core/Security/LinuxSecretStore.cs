using System.Runtime.Versioning;
using System.Text;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Security;

/// <summary>
/// The desktop's password store (KWallet, GNOME Keyring, KeePassXC), through the Secret Service that all of them offer
/// on D-Bus. A variable AJAZZDECK_SECRET_&lt;NAME&gt; comes first, for machines without a desktop.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxSecretStore : ISecretStore
{
    private const string Service = "org.freedesktop.secrets", Root = "/org/freedesktop/secrets", Main = "org.freedesktop.Secret.Service";
    private const string Collection = "org.freedesktop.Secret.Collection", Item = "org.freedesktop.Secret.Item", None = "/";
    private static readonly TimeSpan Answer = TimeSpan.FromSeconds(10), UserAnswer = TimeSpan.FromMinutes(2), Peace = TimeSpan.FromMinutes(10);

    private readonly Func<Task<DBusConnection?>> _connect;
    private readonly EnvironmentSecretStore _environment = new();
    private readonly SemaphoreSlim _one = new(1, 1);
    private DBusConnection? _bus;
    private string _session = "";
    private long? _refused;

    public LinuxSecretStore() : this(() => LinuxBus.ConnectAsync()) { }

    internal LinuxSecretStore(Func<Task<DBusConnection?>> connect) => _connect = connect;

    public string? Get(string name)
    {
        if (_environment.Get(name) is { } set)
            return set;
        try
        {
            return Run(bus => GetAsync(bus, name));
        }
        catch (InvalidOperationException)
        {
            return null; // no store, or it stays locked: the same as no secret
        }
    }

    public void Set(string name, string value)
    {
        _refused = null; // the user is at it right now, so asking is fine again
        Run(async bus =>
        {
            await SetAsync(bus, name, value);
            return true;
        });
    }

    public void Delete(string name)
    {
        _refused = null;
        Run(async bus =>
        {
            foreach (var item in await FindAsync(bus, name))
                await PromptAsync(bus, await bus.CallAsync(Service, item, Item, "Delete", null, null, static (m, _) => m.GetBodyReader().ReadObjectPathAsString()));
            return true;
        });
    }

    private T Run<T>(Func<DBusConnection, Task<T>> work) => Task.Run(async () =>
    {
        await _one.WaitAsync();
        try
        {
            if (_bus is null)
            {
                var bus = await _connect() ?? throw new InvalidOperationException(Texts.T("There is no desktop session, so no password store.", "Es gibt keine Desktop-Sitzung, also auch keinen Passwortspeicher."));
                _session = await bus.CallAsync(Service, Root, Main, "OpenSession", "sv", (ref MessageWriter w) =>
                {
                    w.WriteString("plain");
                    w.WriteVariant("");
                }, static (m, _) =>
                {
                    var reader = m.GetBodyReader();
                    reader.ReadVariantValue();
                    return reader.ReadObjectPathAsString();
                }).WaitAsync(Answer);
                _bus = bus;
            }
            return await work(_bus);
        }
        catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException)
        {
            // The store was closed or restarted; the next call starts over.
            _bus?.Dispose();
            _bus = null;
            throw new InvalidOperationException(Texts.T($"The desktop's password store doesn't answer ({ex.Message}).", $"Der Passwortspeicher des Desktops antwortet nicht ({ex.Message})."), ex);
        }
        finally
        {
            _one.Release();
        }
    }).GetAwaiter().GetResult();

    private async Task<string?> GetAsync(DBusConnection bus, string name)
    {
        if ((await FindAsync(bus, name)).FirstOrDefault() is not { } item)
            return null;
        return await bus.CallAsync(Service, item, Item, "GetSecret", "o", (ref MessageWriter w) => w.WriteObjectPath(_session), static (m, _) =>
        {
            var reader = m.GetBodyReader();
            reader.AlignStruct();
            reader.ReadObjectPathAsString();
            reader.ReadArrayOfByte();
            return Encoding.UTF8.GetString(reader.ReadArrayOfByte());
        }).WaitAsync(Answer);
    }

    private async Task SetAsync(DBusConnection bus, string name, string value)
    {
        var collection = await bus.CallAsync(Service, Root, Main, "ReadAlias", "s", (ref MessageWriter w) => w.WriteString("default"), static (m, _) => m.GetBodyReader().ReadObjectPathAsString()).WaitAsync(Answer);
        if (collection == None)
        {
            var (made, question) = await bus.CallAsync(Service, Root, Main, "CreateCollection", "a{sv}s", (ref MessageWriter w) =>
            {
                w.WriteDictionary(new Dictionary<string, VariantValue> { [Collection + ".Label"] = "Default" });
                w.WriteString("default");
            }, ReadTwoPaths);
            var result = await PromptAsync(bus, question);
            collection = made != None ? made : result?.GetObjectPathAsString() ?? None;
        }
        await UnlockAsync(bus, [collection]);
        var (_, prompt) = await bus.CallAsync(Service, collection, Collection, "CreateItem", "a{sv}(oayays)b", (ref MessageWriter w) =>
        {
            var attributes = new Dict<string, string>();
            foreach (var (key, v) in Attributes(name))
                attributes.Add(key, v);
            w.WriteDictionary(new Dictionary<string, VariantValue> { [Item + ".Label"] = $"Dockhand: {name}", [Item + ".Attributes"] = attributes.AsVariantValue() });
            w.WriteStructureStart();
            w.WriteObjectPath(_session);
            w.WriteArray(Array.Empty<byte>());
            w.WriteArray(Encoding.UTF8.GetBytes(value));
            w.WriteString("text/plain");
            w.WriteBool(true); // in place of an older one
        }, ReadTwoPaths).WaitAsync(Answer);
        await PromptAsync(bus, prompt);
    }

    private static Dictionary<string, string> Attributes(string name) => new() { ["application"] = "Dockhand", ["name"] = name.ToLowerInvariant() };

    private static (string, string) ReadTwoPaths(Message message, object? state)
    {
        var reader = message.GetBodyReader();
        return (reader.ReadObjectPathAsString(), reader.ReadObjectPathAsString());
    }

    /// <summary>The unlocked items of that name. Asks the user to unlock the store if they are in a locked one.</summary>
    private async Task<IReadOnlyList<string>> FindAsync(DBusConnection bus, string name)
    {
        var (open, locked) = await bus.CallAsync(Service, Root, Main, "SearchItems", "a{ss}", (ref MessageWriter w) =>
        {
            var start = w.WriteDictionaryStart();
            foreach (var (key, value) in Attributes(name))
            {
                w.WriteDictionaryEntryStart();
                w.WriteString(key);
                w.WriteString(value);
            }
            w.WriteDictionaryEnd(start);
        }, static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadArrayOfObjectPath().Select(p => p.ToString()).ToArray(), reader.ReadArrayOfObjectPath().Select(p => p.ToString()).ToArray());
        }).WaitAsync(Answer);
        if (open.Length > 0 || locked.Length == 0)
            return open;
        await UnlockAsync(bus, locked);
        return locked;
    }

    private async Task UnlockAsync(DBusConnection bus, string[] what)
    {
        // Keys ask for their secret again and again; the user said no once and means it for a while.
        if (_refused is { } at && Environment.TickCount64 - at < Peace.TotalMilliseconds)
            throw new InvalidOperationException(T("The password store is locked.", "Der Passwortspeicher ist gesperrt."));
        var prompt = await bus.CallAsync(Service, Root, Main, "Unlock", "ao", (ref MessageWriter w) => w.WriteArray(what.Select(p => new ObjectPath(p)).ToArray()), static (m, _) =>
        {
            var reader = m.GetBodyReader();
            reader.ReadArrayOfObjectPath();
            return reader.ReadObjectPathAsString();
        }).WaitAsync(UserAnswer);
        await PromptAsync(bus, prompt);
    }

    /// <summary>Lets the store ask the user, where it wants to.</summary>
    private async Task<VariantValue?> PromptAsync(DBusConnection bus, string prompt)
    {
        if (prompt == None)
            return null;
        var done = new TaskCompletionSource<(bool No, VariantValue Result)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await bus.OnAsync(Service, prompt, "org.freedesktop.Secret.Prompt", "Completed", static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadBool(), reader.ReadVariantValue());
        }, r => done.TrySetResult(r));
        await bus.CallAsync(Service, prompt, "org.freedesktop.Secret.Prompt", "Prompt", "s", (ref MessageWriter w) => w.WriteString(""));
        var answered = await Task.WhenAny(done.Task, Task.Delay(UserAnswer)) == done.Task;
        if (answered && !done.Task.Result.No)
            return done.Task.Result.Result;
        _refused = Environment.TickCount64;
        throw new InvalidOperationException(T("The password store stayed locked.", "Der Passwortspeicher blieb gesperrt."));
    }
}
