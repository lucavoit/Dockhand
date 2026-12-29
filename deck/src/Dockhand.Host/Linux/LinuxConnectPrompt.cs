using System.Threading.Channels;
using Dockhand.Core.Connect;
using Dockhand.Core.Linux;
using Tmds.DBus.Protocol;
using static Dockhand.Core.Texts;

namespace Dockhand.Host.Linux;

/// <summary>
/// Asks in a notification with two buttons whether an app may connect. Only the "Allow" button is a yes: a click on
/// the text, closing it, and silence are a no.
/// </summary>
internal static class LinuxConnectPrompt
{
    private const string Service = "org.freedesktop.Notifications", Root = "/org/freedesktop/Notifications", Allow = "dockhand-allow";
    private const byte Critical = 2; // stays until answered, and shows during "do not disturb"

    public static async Task<bool> AskAsync(DBusConnection? bus, ConnectApprovalRequest request, CancellationToken ct)
    {
        using var connection = bus ?? throw new InvalidOperationException("There is no desktop session to ask in.");
        var answers = Channel.CreateUnbounded<(uint Id, string Key)>();
        // Before asking, so that no answer is missed; only the desktop's own signals count.
        using var pressed = await bus.OnAsync(Service, Root, Service, "ActionInvoked", static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadUInt32(), reader.ReadString());
        }, a => answers.Writer.TryWrite(a));
        using var closed = await bus.OnAsync(Service, Root, Service, "NotificationClosed", static (m, _) => m.GetBodyReader().ReadUInt32(), id => answers.Writer.TryWrite((id, "")));

        var can = await bus.CallAsync(Service, Root, Service, "GetCapabilities", null, null, static (m, _) => m.GetBodyReader().ReadArrayOfString()).WaitAsync(ct);
        if (!can.Contains("actions"))
            throw new InvalidOperationException("This desktop's notifications have no buttons, so it can't be asked.");
        var text = Text(request);
        var id = await bus.CallAsync(Service, Root, Service, "Notify", "susssasa{sv}i", (ref MessageWriter w) =>
        {
            w.WriteString("Dockhand");
            w.WriteUInt32(0);
            w.WriteString("io.github.madebyotters.Dockhand");
            w.WriteString(T("Allow an app to use your deck?", "Darf eine App dein Deck verwenden?"));
            w.WriteString(can.Contains("body-markup") ? Escape(text) : text);
            w.WriteArray(new[] { Allow, T("Allow", "Erlauben"), "dockhand-deny", T("Don't allow", "Nicht erlauben") });
            w.WriteDictionary(new Dictionary<string, VariantValue> { ["urgency"] = Critical, ["desktop-entry"] = "io.github.madebyotters.Dockhand" });
            w.WriteInt32(0); // never by itself
        }, static (m, _) => m.GetBodyReader().ReadUInt32()).WaitAsync(ct);
        try
        {
            await foreach (var (of, key) in answers.Reader.ReadAllAsync(ct))
            {
                if (of == id)
                    return key == Allow;
            }
            return false;
        }
        finally
        {
            try
            {
                // Some desktops leave it standing after a press; after a minute without an answer it must go too.
                await bus.CallAsync(Service, Root, Service, "CloseNotification", "u", (ref MessageWriter w) => w.WriteUInt32(id)).WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None);
            }
            catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException)
            {
                // It is gone already.
            }
        }
    }

    /// <summary>Whole sentences, since GNOME drops the line breaks. Shorter than the Windows dialog, because desktops cut long notifications: what it may start and call comes first.</summary>
    internal static string Text(ConnectApprovalRequest r)
    {
        var lines = new List<string> { T($"\"{r.Name}\" ({r.App}) wants to {(r.Replacing ? "connect again with new details" : "add keys to your deck")}.", $"„{r.Name}“ ({r.App}) will {(r.Replacing ? "sich mit neuen Angaben wieder verbinden" : "Tasten zu deinem Deck hinzufügen")}.") };
        if (r.Launch is not null)
            lines.Add(T($"Dockhand may start \"{r.Launch}\".", $"Dockhand darf „{r.Launch}“ starten."));
        if (r.Callback is not null)
            lines.Add(T($"Presses are sent to \"{r.Callback}\".", $"Tastendrücke gehen an „{r.Callback}“."));
        lines.Add(T("It cannot see your profile or other apps' keys.", "Dein Profil und die Tasten anderer Apps sieht sie nicht."));
        return string.Join('\n', lines.Select(l => new string([.. l.Where(c => !char.IsControl(c))])));
    }

    /// <summary>Desktops read the text as simple HTML, in which an app's name could otherwise hide or add words.</summary>
    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
