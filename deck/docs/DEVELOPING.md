# Working on Dockhand

## Layout

```
deck/
  src/Dockhand.Device/    USB HID protocol, device table, connection threads, frame cache
  src/Dockhand.Core/      the extension API (DeckAction, DeckService, KeyCanvas) and the runtime
  src/Dockhand.Actions/   built-in actions, AI usage, Toggl
  src/Dockhand.Editor/    the settings editor (Avalonia); loaded only by "Dockhand edit"
  src/Dockhand.Host/      Dockhand.exe: host, tray icon, CLI verbs, autostart, control pipe
  otter-kit/               code and art shared with Feierabend (a copy)
  installer/               the installers, made with InstallKit
  tests/                   unit + end-to-end tests with a fake deck
  profile.example.json     copied to %APPDATA%\Dockhand\profile.json on first run
```

## Build, test, run

Needs the .NET 10 SDK.

```powershell
cd deck
dotnet test --solution Dockhand.slnx
dotnet run --project src/Dockhand.Host            # quit the Stream Dock software first
```

Installers (WiX and PupNet are fetched as local dotnet tools, so run `dotnet tool restore` first). One definition
in `installer/Dockhand.Installer/Program.cs` builds everything with InstallKit 2.0; the project file picks what
the machine you build on can make:

```powershell
dotnet tool restore
dotnet build installer/Dockhand.Installer -c Release -p:Version=0.1.0 -p:InstallKitBuildOnBuild=true
# Windows -> installer/Dockhand.Installer/bin/installer/Release/: Dockhand.msi, .deb and .rpm
# Linux   -> the same folder: AppImage and Flatpak (needs flatpak, flatpak-builder and the freedesktop 26.08 runtime and SDK)
# -p:InstallKitEngine=Nfpm builds the .deb and .rpm on Linux too
```

The MSI installs `Dockhand.exe` (self-contained, single file) to Program Files, registers the logon
task for all users, starts the deck for you, and removes the task on uninstall.

CI (`.github/workflows/ci.yml`) builds and tests on Windows and Linux for every push to main and every
PR, and attaches the installers (MSI, .deb, .rpm, AppImage, Flatpak) as build artifacts. To publish a release,
open Actions > Release > Run workflow, keep `main` and enter a version such as `0.2.0` (or push the tag
`v0.2.0`): `release.yml` tests, builds `Dockhand-0.2.0-x64.msi`, the `.deb`, `.rpm`, `.AppImage` and `.flatpak`
(Windows and Linux jobs) and creates the tag and a GitHub release with all of them. Give each release
a new middle number, and set the same one in `ci.yml`: Windows won't install an older version over
a newer one, and test builds are numbered `0.2.<run>`.

The *What's new* list of a version comes from the *Release note* part of the pull requests in it: one sentence in English and
a line `Deutsch: …`. `OTTERKIT_RELEASES` points the update check to releases on this computer (only `http://127.0.0.1`),
which is how CI tries a real update. The code in `otter-kit` is a copy: change it in its own repository, never here.

## Load test

Dockhand runs all day, so it should cost next to nothing. `Dockhand loadtest` runs the real app for about
a minute and a half on a deck that exists only in memory, and prints processor use, pictures and data sent, memory, and
the time from a press to the first picture. It covers a resting deck, running timers and PC stats with and
without visuals, quick presses and page changes, a new album cover every three seconds, six GIFs, a holiday theme, Dockmar sitting and walking, and 300
page changes in a row to find memory that is never given back. It leaves your deck, profile and running
Dockhand alone, and also says what that one uses.

CI runs it on Windows with the published app for every PR and fails when a limit is passed. The limits stand
next to each scenario in `src/Dockhand.Host/LoadTest.cs`, well above what a run needs, because CI machines
vary. How fast the real deck takes pictures is a different question: *Check my deck's speed* in the editor.

```powershell
Start-Process Dockhand -ArgumentList loadtest, report.md -Wait   # or: Dockhand loadtest --only=gifs
```

## Adding an action

```csharp
public sealed class PingSettings { public string Host { get; set; } = "1.1.1.1"; }

public sealed class PingAction : DeckAction<PingSettings>
{
    private long? _ms;

    public override async Task OnKeyDownAsync()
    {
        using var ping = new System.Net.NetworkInformation.Ping();
        _ms = (await ping.SendPingAsync(Settings.Host)).RoundtripTime;
        Redraw();
    }

    public override void Render(KeyCanvas c)
    {
        c.Clear(Theme.Background);
        c.Text(_ms is null ? "ping" : $"{_ms} ms", KeyCanvas.Center, 84, 30, Theme.Text, FontWeight.Bold);
    }
}
```

Then one line in `DeckActionsRegistration.cs`:
`services.AddDeckAction<PingAction>("net.ping", "Ping", "Network", "Round-trip time to a host.");`.
The editor builds the settings form from the settings class: `[Description]` adds help text,
`[Choices("cpu|Processor", ...)]` makes a drop-down with a name for each value, `[Color]` a colour picker, `[Multiline]` a text area,
`[Format(...)]` a shortcut recorder, a folder or file button, a program, a password or a list of actions.
`[Unit("minutes")]` stands behind a number, `[Example(...)]` in the empty field. `[ShowWhen(nameof(Mode), "countdown")]` hides a
setting while it does nothing, and `[Needed("Add an address.")]` says what is missing until it is filled in. `[Advanced]` folds a setting under *More options*.
Draw on a 144×144 canvas; it is scaled and rotated for the device. `Redraw()` is cheap: a frame is
only uploaded when its pixels changed.

An action that belongs to something the user may want to turn off as a whole is named in an `AddIntegration` line there,
with its menus, Glance cards and services.

## Adding a service

Derive from `DeckService`, do the work in `StartAsync`, call `Ready()`, and register it with
`services.AddDeckService<T>()`. Helpers: `Every(interval, work)` for periodic work,
`Watch(dir, filter, onChange)` instead of polling, `NotifyChanged()` to make dependent keys
redraw, `Fail(ex)` to get restarted. `StartOnFirstUse` delays start until a key needs it.
For a separate program (script, local server), derive from `ProcessService` and set `FileName`,
`Arguments` and `HealthPort` or `HealthUrl`.

## Brand

The logo is a **D that is also a knob**, turned to the right, in amber `#F59E0B`. Files in
[brand](brand): the mark (`dockhand-mark.svg`, plus `dockhand-mark-small.svg` with a
simpler pointer for 16–24 px), logo lockups and wordmarks for dark and light backgrounds. Built-in key icons are [Lucide](https://lucide.dev) (ISC licence) and brand logos [Simple Icons](https://simpleicons.org) (CC0, see its disclaimer), both in
`otter-kit/OtterKit/Icons`, which Feierabend uses too. The cartoon key preset uses Fredoka
(SIL Open Font License, `src/Dockhand.Core/Rendering/Fonts`), embedded in the app. The
wordmark is Sora Bold (SIL Open Font License), converted to outlines so no font is needed. The app
icon `src/Dockhand.Host/Assets/dockhand.ico` uses the small mark at 16 and 24 px (that is what the
tray shows) and the full mark from 32 px up.

## Not done yet

- Confirming key releases, knob turns and waking from sleep on the real deck.
- Audio device switching, OBS/Home Assistant integrations.
- A QR code for the phone remote link (copy it from the editor for now).
