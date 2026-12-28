using System.ComponentModel;
using System.Diagnostics;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using Dockhand.Core.Security;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Desktop;

public sealed class CloseSettings : LabelSettings
{
    [DisplayName("Program")]
    [Example("The window in front")]
    [Description("Leave it empty to close whatever window is in front.")]
    [Format(SettingFormat.Program)]
    public string? Process { get; set; }

    [DisplayName("Close it by force")]
    [Description("Also when it doesn't respond. Unsaved work is lost.")]
    public bool Force { get; set; }
}

/// <summary>system.close: closes the front window, or every window of a program.</summary>
public sealed class CloseAction : LabelledAction<CloseSettings>
{
    protected override string DefaultIcon => "circle-x";
    protected override string DefaultLabel => string.IsNullOrWhiteSpace(Settings.Process) ? T("Close", "Schließen") : T($"Close {ProcessName(Settings.Process)}", $"{ProcessName(Settings.Process)} schließen");
    protected override SKColor DefaultAccent => KeyCanvas.Color("#fb7185");

    /// <summary>SIGTERM: Linux programs save and end on it, as they do when the user signs out.</summary>
    private const int PleaseEnd = 15;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill")]
    private static extern int SendSignal(int process, int signal);

    public static string ProcessName(string value) =>
        Path.GetFileNameWithoutExtension(value.Trim());

    public override async Task OnKeyDownAsync()
    {
        if (string.IsNullOrWhiteSpace(Settings.Process))
        {
            WindowsInput.SendChord(WindowsInput.ParseChord("Alt+F4"));
            return;
        }
        if (Core.Linux.OutsideSandbox.InFlatpak)
        {
            if (await Core.Linux.OutsideSandbox.CloseAsync(ProcessName(Settings.Process), Settings.Force))
                ShowOk();
            else
                ShowAlert();
            return;
        }
        var processes = System.Diagnostics.Process.GetProcessesByName(ProcessName(Settings.Process));
        if (processes.Length == 0)
        {
            ShowAlert();
            return;
        }
        foreach (var process in processes)
        {
            using (process)
            {
                try
                {
                    if (OperatingSystem.IsLinux() && !Settings.Force)
                        _ = SendSignal(process.Id, PleaseEnd);
                    else if (Settings.Force || !process.CloseMainWindow())
                        process.Kill(entireProcessTree: Settings.Force);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    Log.LogDebugMessage($"Could not close {process.ProcessName}: {ex.Message}");
                }
            }
        }
        ShowOk();
    }
}

public sealed class MouseSettings : LabelSettings
{
    [DisplayName("What it does")]
    [Choices("click", "rightClick", "middleClick", "doubleClick", "scrollUp", "scrollDown", "scrollLeft", "scrollRight", "moveTo|Move to a place on the screen", "moveBy|Move from where it is")]
    public string Action { get; set; } = "click";

    [DisplayName("Across")]
    [Unit("pixels")]
    [ShowWhen(nameof(Action), "click", "rightClick", "middleClick", "doubleClick", "moveTo", "moveBy")]
    public int? X { get; set; }

    [DisplayName("Down")]
    [Unit("pixels")]
    [Description("From the top left of the screen. For a click, leave both empty to click where the pointer is.")]
    [ShowWhen(nameof(Action), "click", "rightClick", "middleClick", "doubleClick", "moveTo", "moveBy")]
    public int? Y { get; set; }

    [DisplayName("How far")]
    [Unit("wheel clicks")]
    [ShowWhen(nameof(Action), "scrollUp", "scrollDown", "scrollLeft", "scrollRight")]
    public int Amount { get; set; } = 3;
}

/// <summary>mouse.event: clicks, scrolls or moves the pointer.</summary>
public sealed class MouseAction : LabelledAction<MouseSettings>
{
    protected override string DefaultIcon => Settings.Action switch
    {
        "scrollUp" => "arrow-up",
        "scrollDown" => "arrow-down",
        "scrollLeft" => "arrow-left",
        "scrollRight" => "arrow-right",
        "moveTo" or "moveBy" => "move",
        _ => "mouse-pointer-click",
    };
    protected override string DefaultLabel => Settings.Action switch
    {
        "rightClick" => T("Right click", "Rechtsklick"),
        "middleClick" => T("Middle click", "Mittelklick"),
        "doubleClick" => T("Double click", "Doppelklick"),
        "scrollUp" => T("Scroll up", "Hinauf scrollen"),
        "scrollDown" => T("Scroll down", "Hinunter scrollen"),
        "scrollLeft" => T("Scroll left", "Nach links scrollen"),
        "scrollRight" => T("Scroll right", "Nach rechts scrollen"),
        "moveTo" => T("Move pointer", "Zeiger bewegen"),
        "moveBy" => T("Nudge pointer", "Zeiger stupsen"),
        _ => T("Click", "Klick"),
    };
    protected override SKColor DefaultAccent => KeyCanvas.Color("#38bdf8");

    public override Task OnKeyDownAsync()
    {
        var at = Settings is { X: { } x, Y: { } y } ? (x, y) : ((int, int)?)null;
        switch (Settings.Action)
        {
            case "moveTo" when at is { } p:
                WindowsInput.MoveTo(p.Item1, p.Item2);
                break;
            case "moveBy":
                WindowsInput.MoveBy(Settings.X ?? 0, Settings.Y ?? 0);
                break;
            case "scrollUp": WindowsInput.Scroll(Settings.Amount); break;
            case "scrollDown": WindowsInput.Scroll(-Settings.Amount); break;
            case "scrollRight": WindowsInput.Scroll(Settings.Amount, horizontal: true); break;
            case "scrollLeft": WindowsInput.Scroll(-Settings.Amount, horizontal: true); break;
            case "click" or "rightClick" or "middleClick" or "doubleClick":
                if (at is { } c)
                    WindowsInput.MoveTo(c.Item1, c.Item2);
                WindowsInput.Click(Settings.Action switch
                {
                    "rightClick" => WindowsInput.MouseButton.Right,
                    "middleClick" => WindowsInput.MouseButton.Middle,
                    _ => WindowsInput.MouseButton.Left,
                }, Settings.Action == "doubleClick" ? 2 : 1);
                break;
            default:
                ShowAlert();
                break;
        }
        return Task.CompletedTask;
    }
}

public sealed class PasswordSettings : LabelSettings
{
    [DisplayName("Name of the password")]
    [Example("For example Work PC")]
    [Format(SettingFormat.Secret)]
    public string Secret { get; set; } = "";

    [DisplayName("Press Enter afterwards")]
    public bool PressEnter { get; set; }
}

/// <summary>system.password: types a password from the system's password store.</summary>
public sealed class PasswordAction(ISecretStore secrets) : LabelledAction<PasswordSettings>
{
    protected override string DefaultIcon => "key-round";
    protected override string DefaultLabel => string.IsNullOrWhiteSpace(Settings.Secret) ? T("Password", "Passwort") : Settings.Secret;
    protected override SKColor DefaultAccent => KeyCanvas.Color("#f472b6");

    public override Task OnKeyDownAsync()
    {
        if (string.IsNullOrWhiteSpace(Settings.Secret) || secrets.Get(Settings.Secret) is not { Length: > 0 } password)
        {
            ShowAlert();
            return Task.CompletedTask;
        }
        WindowsInput.Type(password);
        if (Settings.PressEnter)
            WindowsInput.Tap(0x0D);
        return Task.CompletedTask;
    }
}

internal static class LogExtensions
{
    public static void LogDebugMessage(this Microsoft.Extensions.Logging.ILogger log, string message) =>
        Microsoft.Extensions.Logging.LoggerExtensions.LogDebug(log, "{Message}", message);
}
