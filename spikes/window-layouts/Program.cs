using System.Diagnostics;
using static Layout;

// Spike: can Dockhand move windows by itself? "list" only reads; "test" starts apps and moves them.
Native.SetProcessDpiAwarenessContext(-4);
var mode = args.FirstOrDefault() ?? "list";

if (mode == "list")
{
    foreach (var s in Screens()) Console.WriteLine($"Monitor {s.Device}{(s.Main ? " (main)" : "")}: {s.All}, free {s.Work}\n  id {s.Id}");
    foreach (var w in Windows()) Console.WriteLine($"Window {w.Exe} [{w.Class}] {w.Frame}{(w.Min ? " minimized" : "")}{(w.Max ? " maximized" : "")}  \"{w.Title}\"");
    return;
}
if (mode == "move") // move <handle>: used to try it from a process without admin rights
{
    var h = nint.Parse(args[1]);
    var before = Frame(h);
    var error = Move(h, new Rect(50, 50, 650, 450));
    Thread.Sleep(500);
    File.WriteAllText(args[2], $"error {error}, moved {Frame(h) != before}");
    return;
}

var main = Screens().First(s => s.Main);
Console.WriteLine($"Screen {main.All}, free {main.Work}, id {main.Id}\n");
var baseline = Windows().Select(w => w.Handle).ToHashSet();

Win? Wait(Func<Win, bool> match, int ms, out long took)
{
    var clock = Stopwatch.StartNew();
    while (clock.ElapsedMilliseconds < ms)
    {
        if (Windows().FirstOrDefault(w => !baseline.Contains(w.Handle) && match(w)) is { } found)
        {
            took = clock.ElapsedMilliseconds;
            baseline.Add(found.Handle);
            return found;
        }
        Thread.Sleep(50);
    }
    took = clock.ElapsedMilliseconds;
    return null;
}

string Temp(string name) => Path.Combine(Path.GetTempPath(), "spike-" + name);
File.WriteAllText(Temp("docs.html"), "<title>Docs page</title>docs");
File.WriteAllText(Temp("mail.html"), "<title>Mail page</title>mail");
string[] Browser(string page, string profile) => ["--no-first-run", "--no-default-browser-check", "--user-data-dir=" + Temp(profile), "--new-window", Temp(page)];
const string Files = @"C:\Program Files", Files86 = @"C:\Program Files (x86)";
(string Name, string Path, string[] Args, Func<Win, bool> Match)[] apps =
[
    ("Notepad", "notepad.exe", [], w => w.Exe.Equals("notepad.exe", StringComparison.OrdinalIgnoreCase)),
    ("Explorer", "explorer.exe", [@"C:\Windows"], w => w.Class == "CabinetWClass"),
    ("Chrome, Docs window", Files + @"\Google\Chrome\Application\chrome.exe", Browser("docs.html", "chrome"), w => w.Exe == "chrome.exe" && w.Title.Contains("Docs")),
    ("Chrome, Mail window", Files + @"\Google\Chrome\Application\chrome.exe", Browser("mail.html", "chrome"), w => w.Exe == "chrome.exe" && w.Title.Contains("Mail")),
    ("Edge", Files86 + @"\Microsoft\Edge\Application\msedge.exe", Browser("docs.html", "edge"), w => w.Exe == "msedge.exe"),
    ("Firefox", Files + @"\Mozilla Firefox\firefox.exe", ["-no-remote", "-profile", Directory.CreateDirectory(Temp("ff")).FullName, Temp("docs.html")], w => w.Exe == "firefox.exe"),
    ("Task Manager", "taskmgr.exe", [], w => w.Exe.Equals("taskmgr.exe", StringComparison.OrdinalIgnoreCase)),
];

Console.WriteLine("1. Start an app, find its window, move it the moment it appears");
Spot[] spots = [new("m", 0, 0, .5, .5), new("m", .5, 0, .5, .5), new("m", 0, .5, .5, .5), new("m", .5, .5, .5, .5), new("m", 0, 0, .667, 1), new("m", .667, 0, .333, 1), new("m", .25, .25, .5, .5)];
var open = new List<(string Name, Win Win, Spot Spot)>();
for (var i = 0; i < apps.Length; i++)
{
    var app = apps[i];
    if (Path.IsPathRooted(app.Path) && !File.Exists(app.Path)) { Console.WriteLine($"  {app.Name}: not installed here"); continue; }
    var start = new ProcessStartInfo(app.Path) { UseShellExecute = true };
    foreach (var a in app.Args) start.ArgumentList.Add(a);
    try { Process.Start(start); } catch (Exception ex) { Console.WriteLine($"  {app.Name}: {ex.Message}"); continue; }
    if (Wait(app.Match, 40000, out var took) is not { } win) { Console.WriteLine($"  {app.Name}: NO WINDOW after {took} ms"); continue; }
    var target = Target(spots[i], main.Work);
    var error = Move(win.Handle, target);
    Thread.Sleep(300); var soon = Frame(win.Handle).Off(target);
    Thread.Sleep(2700); var later = Frame(win.Handle).Off(target);
    Console.WriteLine($"  {app.Name}: window after {took} ms, error {error}, off by {soon} px after 0.3 s, {later} px after 3 s");
    open.Add((app.Name, win, spots[i]));
}

void Apply(string what, Rect work)
{
    var clock = Stopwatch.StartNew();
    var errors = open.Select(o => Move(o.Win.Handle, Target(o.Spot, work))).ToList();
    var sent = clock.Elapsed.TotalMilliseconds;
    var done = -1.0;
    while (clock.ElapsedMilliseconds < 3000)
    {
        if (open.All(o => Frame(o.Win.Handle).Off(Target(o.Spot, work)) <= 2)) { done = clock.Elapsed.TotalMilliseconds; break; }
        Thread.Sleep(5);
    }
    Console.WriteLine($"  {what}: sent in {sent:0} ms, " + (done >= 0 ? $"all in place after {done:0} ms" : "NOT all in place after 3 s"));
    for (var i = 0; i < open.Count; i++)
        if (Frame(open[i].Win.Handle).Off(Target(open[i].Spot, work)) is > 2 and var off)
            Console.WriteLine($"    {open[i].Name}: off by {off} px, error {errors[i]}, is {Frame(open[i].Win.Handle)}, wanted {Target(open[i].Spot, work)}");
}

Console.WriteLine($"\n2. {open.Count} windows, scattered, then the layout in one go");
var rnd = new Random(1);
void Scatter() { foreach (var o in open) { var x = rnd.Next(0, 200); var y = rnd.Next(0, 150); Move(o.Win.Handle, new Rect(x, y, x + 700, y + 500)); } Thread.Sleep(1000); }
for (var run = 1; run <= 3; run++) { Scatter(); Apply("Run " + run, main.Work); }
Native.ShowWindowAsync(open[0].Win.Handle, 6); Native.ShowWindowAsync(open[1].Win.Handle, 3); Thread.Sleep(1000);
Apply("One minimized, one maximized before", main.Work);

Console.WriteLine("\n3. Without correcting for the invisible border");
foreach (var o in open) { var t = Target(o.Spot, main.Work); Move(o.Win.Handle, t, allowBorder: false); Thread.Sleep(400); Console.WriteLine($"  {o.Name}: off by {Frame(o.Win.Handle).Off(t)} px"); }

Console.WriteLine("\n4. Undo: back to the exact place");
Scatter();
var before2 = open.Select(o => Frame(o.Win.Handle)).ToList();
Apply("Layout", main.Work);
for (var i = 0; i < open.Count; i++) Move(open[i].Win.Handle, before2[i]);
Thread.Sleep(800);
Console.WriteLine($"  Largest difference after undo: {open.Select((o, i) => Frame(o.Win.Handle).Off(before2[i])).Max()} px");

Console.WriteLine("\n5. Cost of looking at all windows (for the lit key and for capture)");
var many = Stopwatch.StartNew();
for (var i = 0; i < 200; i++) Windows();
Console.WriteLine($"  {many.Elapsed.TotalMilliseconds / 200:0.00} ms for {Windows().Count} windows");
foreach (var w in Windows()) Console.WriteLine($"  sees {w.Exe} [{w.Class}] \"{w.Title}\"");

Console.WriteLine("\n6. A window whose app hangs");
var script = "Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = 'Hung app'; $f.Show(); [Windows.Forms.Application]::DoEvents(); Start-Sleep 25";
Process.Start(new ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-Command", script }, CreateNoWindow = true });
if (Wait(w => w.Title == "Hung app", 30000, out _) is { } hung)
{
    Thread.Sleep(7000);
    var c = Stopwatch.StartNew(); Move(hung.Handle, new Rect(10, 10, 400, 300)); 
    Console.WriteLine($"  Windows calls it hung: {Native.IsHungAppWindow(hung.Handle)}. Without waiting: {c.ElapsedMilliseconds} ms");
    c.Restart(); Move(hung.Handle, new Rect(20, 20, 400, 300), async: false);
    Console.WriteLine($"  Waiting for the app: {c.ElapsedMilliseconds} ms");
}
else Console.WriteLine("  no window");

Console.WriteLine("\n7. A mover without admin rights and a window with them");
if (open.Count > 0)
{
    var result = Temp("move.txt"); File.Delete(result);
    var run = Process.Start(new ProcessStartInfo("runas.exe") { ArgumentList = { "/trustlevel:0x20000", $"\"{Environment.ProcessPath}\" move {open[0].Win.Handle} {result}" }, UseShellExecute = false });
    run!.WaitForExit(15000);
    for (var i = 0; i < 50 && !File.Exists(result); i++) Thread.Sleep(200);
    Thread.Sleep(300);
    Console.WriteLine("  " + (File.Exists(result) ? File.ReadAllText(result) : "no answer, not tested"));
}
