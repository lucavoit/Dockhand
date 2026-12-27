using System.Globalization;

namespace Dockhand.Actions.Desktop;

/// <summary>Load and temperature from the files in which the kernel shows them. Anyone may read them, also in a Flatpak.</summary>
internal sealed class LinuxStats(string root = "/")
{
    // The processor's own sensor, AMD and Intel.
    private static readonly string[] Processors = ["k10temp", "zenpower", "coretemp"];

    private double _idle, _total;

    public double? Cpu()
    {
        // cpu user nice system idle iowait irq softirq steal …; guests are already part of user.
        var times = Text("proc/stat")?.Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(Number).ToList();
        if (times is not { Count: 8 } || times.Contains(null))
            return null;
        var (idle, total) = (times[3]!.Value + times[4]!.Value, times.Sum()!.Value);
        var (dIdle, dTotal) = (idle - _idle, total - _total);
        var first = _total == 0;
        (_idle, _total) = (idle, total);
        return first || dTotal <= 0 ? null : Math.Clamp(100 * (dTotal - dIdle) / dTotal, 0, 100);
    }

    /// <summary>The busiest AMD card. Other drivers have no such file.</summary>
    public double? Gpu() => Folders("sys/class/drm", "card*").Max(card => Number(Text(card, "device", "gpu_busy_percent")));

    public double? Temperature()
    {
        var chips = Folders("sys/class/hwmon", "hwmon*").Select(chip => (Name: Text(chip, "name"), Value: Number(Text(chip, "temp1_input")))).Where(c => c.Value is not null).ToList();
        return (Processors.Select(p => chips.Find(c => c.Name == p).Value).FirstOrDefault(v => v is not null)
            ?? Folders("sys/class/thermal", "thermal_zone*").Max(zone => Number(Text(zone, "temp")))) / 1000;
    }

    private IEnumerable<string> Folders(string path, string pattern)
    {
        try
        {
            return Directory.GetDirectories(Path.Combine(root, path), pattern);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private string? Text(params string[] path)
    {
        try
        {
            return File.ReadAllText(Path.Combine([root, .. path])).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // a sensor that sleeps answers with an error
        }
    }

    private static double? Number(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
}
