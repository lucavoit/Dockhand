using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Core.Linux;

/// <summary>The desktop's portal: what programs may ask of it, also from inside a Flatpak. It asks the user where needed.</summary>
public static class LinuxPortal
{
    public const string Name = "org.freedesktop.portal.Desktop", Root = "/org/freedesktop/portal/desktop";

    /// <summary>
    /// Makes a request. The portal answers with a signal of its own, however long the user takes. Null when the user
    /// or the desktop says no.
    /// </summary>
    public static async Task<Dictionary<string, VariantValue>?> AskAsync(this DBusConnection bus, string portal, string method, string signature, LinuxBus.WriteBody arguments, Dictionary<string, VariantValue> options)
    {
        var token = "dockhand" + Guid.NewGuid().ToString("N");
        options["handle_token"] = token;
        var request = $"{Root}/request/{bus.UniqueName![1..].Replace('.', '_')}/{token}";
        var answer = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = false;
        using var gone = await bus.WatchServiceAsync(Name, there =>
        {
            if (!there && Volatile.Read(ref asked))
                answer.TrySetException(new InvalidOperationException(T("The desktop closed the question.", "Der Desktop hat die Frage geschlossen.")));
        });
        using var watch = await bus.OnAsync(Name, request, "org.freedesktop.portal.Request", "Response", static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadUInt32(), reader.ReadDictionaryOfStringToVariantValue());
        }, r => answer.TrySetResult(r));
        await bus.CallAsync(Name, Root, portal, method, signature, (ref MessageWriter w) =>
        {
            arguments(ref w);
            w.WriteDictionary(options);
        });
        Volatile.Write(ref asked, true);
        var (code, results) = await answer.Task;
        return code == 0 ? results : null;
    }
}
