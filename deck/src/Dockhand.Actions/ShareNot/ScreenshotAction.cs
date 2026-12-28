using System.ComponentModel;
using Dockhand.Actions.Desktop;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;
using SkiaSharp;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.ShareNot;

public sealed class ScreenshotSettings : LabelSettings
{
    [DisplayName("Takes")]
    [Choices("screenshot|A screenshot", "gif|A GIF (ShareNot)", "mp4|A video, MP4 (ShareNot)")]
    public string Capture { get; set; } = "screenshot";

    [DisplayName("Of")]
    [Choices("snip|An area you pick", "window|The window in front", "screen|The whole screen", "last|The same area again (ShareNot)", "clipboard|All screens")]
    public string Mode { get; set; } = "snip";

    [DisplayName("Take it with")]
    [Description("Without ShareNot on this PC, Windows takes it.")]
    [Choices("windows|Windows", "sharenot|ShareNot")]
    [ShowWhen(nameof(Capture), "screenshot")]
    public string Tool { get; set; } = "windows";
}

/// <summary>
/// system.screenshot: a screenshot by Windows' own shortcuts or by ShareNot, or a GIF or MP4 recording
/// by ShareNot. A recording key shows the time and stops whatever recording runs.
/// </summary>
public sealed class ScreenshotAction(ShareNotClient client) : LabelledAction<ScreenshotSettings>
{
    private readonly RecordingKeyState _recording = new(client) { Caption = T("Stop", "Stopp") };
    private IDisposable? _watch;

    private bool Records => IsRecording(Settings.Capture);

    /// <summary>The clock must not come back from the cache at the next start.</summary>
    public override bool IsAnimated => base.IsAnimated || (Records && _recording.IsLive);

    protected override string DefaultIcon => Settings.Capture switch
    {
        "gif" => "film",
        "mp4" => "video",
        _ => Settings.Mode == "snip" ? "scan" : "camera",
    };

    protected override string DefaultLabel => Settings.Capture switch
    {
        "gif" => "GIF",
        "mp4" => "MP4",
        _ => Settings.Mode switch
        {
            "screen" => T("Screenshot", "Screenshot"),
            "window" => T("Window shot", "Fensterbild"),
            "clipboard" => Settings.Tool == "sharenot" ? T("All screens", "Alle Schirme") : T("Copy screen", "Schirm kopieren"),
            "last" => T("Same area", "Gleicher Bereich"),
            _ => T("Snip", "Ausschnitt"),
        },
    };

    protected override SKColor DefaultAccent => Records ? RecordingKeyState.Accent : CaptureTools.Green;

    public static bool IsRecording(string capture) => capture is "gif" or "mp4";

    public static string Chord(string mode) => mode switch
    {
        "screen" => "Win+PrintScreen",
        "window" => "Alt+PrintScreen",
        "clipboard" => "PrintScreen",
        _ => "Win+Shift+S",
    };

    /// <summary>ShareNot's name for a capture.</summary>
    public static string Command(string capture, string mode) => (capture, mode) switch
    {
        ("gif", "window") => "ScreenRecorderGIFActiveWindow",
        ("gif", "last") => "StartScreenRecorderGIF",
        ("gif", _) => "ScreenRecorderGIF",
        ("mp4", "window") => "ScreenRecorderActiveWindow",
        ("mp4", "last") => "StartScreenRecorder",
        ("mp4", _) => "ScreenRecorder",
        (_, "window") => "ActiveWindow",
        (_, "screen") => "ActiveMonitor",
        (_, "clipboard") => "PrintScreen",
        (_, "last") => "LastRegion",
        _ => "RectangleRegion",
    };

    public override Task OnAppearAsync()
    {
        if (Records)
            _watch = _recording.Watch(Redraw);
        return base.OnAppearAsync();
    }

    public override Task OnDisappearAsync()
    {
        _watch?.Dispose();
        _watch = null;
        return base.OnDisappearAsync();
    }

    public override Task OnKeyDownAsync()
    {
        Take(client, Settings.Capture, Settings.Mode, Settings.Tool);
        return Task.CompletedTask;
    }

    internal static void Take(ShareNotClient client, string capture, string mode, string tool)
    {
        if (IsRecording(capture))
            client.Record(Command(capture, mode));
        else if (tool == "sharenot" && client.IsInstalled)
            client.Run(Command(capture, mode));
        else if (OperatingSystem.IsLinux())
            LinuxScreenshot.Take(mode);
        else
            WindowsInput.SendChord(WindowsInput.ParseChord(Chord(mode)));
    }

    public override void Render(KeyCanvas canvas)
    {
        if (Records && _recording.IsLive)
            _recording.Draw(canvas);
        else
            base.Render(canvas);
    }
}
