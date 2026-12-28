using System.ComponentModel;
using System.Text.Json.Serialization;
using Dockhand.Core.Actions;

namespace Dockhand.Core.Configuration;

/// <summary>profile.json <c>"app"</c>: the language, and how the windows of Dockhand look. The deck has its themes.</summary>
public sealed class AppSettings
{
    public const string System = "system", Light = "light", Dark = "dark", InEnglish = "en", InGerman = "de";

    [Description("For the windows, the menus and the texts on your keys. Names you gave stay as they are.")]
    [Choices(System + "|Like the system", InEnglish + "|English", InGerman + "|Deutsch")]
    public string Language { get; set; } = System;

    [DisplayName("Light or dark")]
    [Description("For the windows of Dockhand. The keys on your deck have their own theme.")]
    [Choices(System + "|Like the system", Light + "|Light", Dark + "|Dark")]
    public string Mode { get; set; } = System;

    [JsonIgnore]
    public bool IsDefault => Mode == System && Language == System;
}

/// <summary>profile.json <c>"popup"</c>: the on-screen deck for when the hardware isn't at hand.</summary>
public sealed class PopupSettings
{
    [DisplayName("Shortcut that opens it")]
    [Description("Works in every program. Without one, the tray icon still opens it.")]
    [Format(SettingFormat.Shortcut)]
    public string? Hotkey { get; set; } = "Ctrl+Alt+D";

    [DisplayName("Close after a press")]
    public bool CloseAfterPress { get; set; }

    [JsonIgnore]
    public bool IsDefault => Hotkey == "Ctrl+Alt+D" && !CloseAfterPress;
}

/// <summary>profile.json <c>"remote"</c>: the deck in a phone or browser on your home network.</summary>
public sealed class RemoteSettings
{
    [DisplayName("Use the deck from your phone")]
    [Description("Works on your home network, with a secret link that you get here.")]
    public bool Enabled { get; set; }

    [Description("Only change this if another program uses the same number. Windows asks once whether to allow it.")]
    [Advanced]
    public int Port { get; set; } = 8765;

    [JsonIgnore]
    public bool IsDefault => !Enabled && Port == 8765;
}

/// <summary>profile.json <c>"connect"</c>: the local interface other apps use to add keys (see docs/CONNECT.md).</summary>
public sealed class ConnectSettings
{
    [DisplayName("Let apps add keys")]
    [Description("Each new app asks you first.")]
    public bool Enabled { get; set; } = true;

    [Description("Only change this if another program uses the same number. Other PCs can't reach it.")]
    [Advanced]
    public int Port { get; set; } = 8766;

    [JsonIgnore]
    public bool IsDefault => Enabled && Port == 8766;
}

/// <summary>profile.json <c>"backup"</c>: a copy of the profile (and its images) after every change.</summary>
public sealed class BackupSettings
{
    [Description("Without a folder, copies stay in Dockhand's own data folder on this PC. A OneDrive folder keeps them off this PC too.")]
    [Format(SettingFormat.Folder)]
    public string? Folder { get; set; }

    [DisplayName("Backups to keep")]
    [Description("Older ones are deleted.")]
    [Unit("copies")]
    [ShowWhen(nameof(Folder), "!")]
    public int Keep { get; set; } = 30;

    [JsonIgnore]
    public bool IsDefault => string.IsNullOrWhiteSpace(Folder) && Keep == 30;
}
