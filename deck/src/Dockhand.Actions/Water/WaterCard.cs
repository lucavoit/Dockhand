using System.ComponentModel;
using Dockhand.Actions.Glance;
using Dockhand.Core.Actions;
using static Dockhand.Core.Texts;

namespace Dockhand.Actions.Water;

[SharedSettings(WaterSettings.Name, typeof(WaterSettings))]
public sealed class WaterCardSettings
{
    [DisplayName("Next drink in the overview")]
    public bool Next { get; set; } = true;
}

/// <summary>Today's amount and the next drink; on its own page also the week.</summary>
public sealed class WaterCard(WaterService water) : GlanceCard<WaterCardSettings>
{
    public override IReadOnlyList<GlanceRow> Overview()
    {
        var s = water.Status();
        return [new GlanceRow(WaterText.Liters(s.Today), T($"of {WaterText.Liters(s.Goal)}", $"von {WaterText.Liters(s.Goal)}"), Settings.Next ? WaterText.Why(s) : "")
        {
            Level = s.Level, ValueColor = Settings.Next && s.Reminder == Reminder.Due ? Theme.Warn : null,
        }];
    }

    public override IReadOnlyList<GlanceRow> Details()
    {
        var s = water.Status();
        return
        [
            new GlanceRow(WaterText.Liters(s.Today), T($"of {WaterText.Liters(s.Goal)}", $"von {WaterText.Liters(s.Goal)}") + (s.Streak > 1 ? T($" \u00b7 {s.Streak} days in a row", $" · {s.Streak} Tage in Folge") : ""), WaterText.Why(s))
            {
                Level = s.Level, ValueColor = s.Reminder == Reminder.Due ? Theme.Warn : null,
            },
            .. s.Days.Reverse().Skip(1).Select((d, i) => new GlanceRow(i == 0 ? T("Yesterday", "Gestern") : d.Date.DayOfWeek.ToString(), "", d.Ml > 0 ? WaterText.Liters(d.Ml) : "\u2013")
            {
                Level = (float)Math.Clamp(d.Ml / s.Goal, 0, 1), Color = d.Ml >= s.Goal ? Theme.Ok : null, Faded = d.Ml == 0,
            }),
        ];
    }
}
