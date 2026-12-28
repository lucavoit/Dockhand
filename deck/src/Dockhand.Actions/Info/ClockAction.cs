using Dockhand.Core;
using System.ComponentModel;
using System.Globalization;
using Dockhand.Core.Actions;
using Dockhand.Core.Rendering;

namespace Dockhand.Actions.Info;

public sealed class ClockSettings
{
    public const string NoDate = "none";

    [DisplayName("Time")]
    [Choices("HH:mm|14:05", "h:mm tt|2:05 PM", "h:mm|2:05")]
    public string Format { get; set; } = "HH:mm";

    [DisplayName("Date")]
    [Choices("ddd d MMM|Wed 23 Dec", "dddd|Wednesday", "d MMMM|23 December", "dd.MM.yyyy|23.12.2026", "yyyy-MM-dd|2026-12-23", NoDate + "|No date")]
    public string? DateFormat { get; set; } = "ddd d MMM";
}

/// <summary>info.clock: time and date, redrawn every few seconds (uploaded only when it changes).</summary>
public sealed class ClockAction : DeckAction<ClockSettings>
{
    /// <summary>The day with the dot it has in German. What is written in the profile stays the same in both languages.</summary>
    internal static string DateText(DateTime now, string format) =>
        now.ToString(Texts.German ? format.Replace("d MMM", "d. MMM", StringComparison.Ordinal) : format, Texts.ClockCulture);

    public override Task OnAppearAsync()
    {
        RedrawEvery(TimeSpan.FromSeconds(5));
        return Task.CompletedTask;
    }

    public override void Render(KeyCanvas canvas)
    {
        var now = DateTime.Now;
        canvas.Surface(Theme.Accent);
        canvas.Text(now.ToString(Settings.Format, Texts.ClockCulture), KeyCanvas.Center, Settings.DateFormat is null or "" or ClockSettings.NoDate ? 86 : 76, 44, Theme.Text, FontWeight.Bold);
        if (Settings.DateFormat is { Length: > 0 } date and not ClockSettings.NoDate)
            canvas.Text(DateText(now, date), KeyCanvas.Center, 112, 20, Theme.Dim, FontWeight.SemiBold);
    }

    public override void RenderPlaceholder(KeyCanvas canvas) => Render(canvas);
}
