<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/dockhand-logo-dark.svg">
    <img alt="Dockhand" src="docs/brand/dockhand-logo-light.svg" height="72">
  </picture>
</p>

# Dockhand

<img align="right" alt="Helpmut, a pixel otter with a red scarf, waves" src="docs/images/helpmut.gif" height="116">

A small Windows background app that replaces the Ajazz Stream Dock software for the **AKP03 family**
(6 display keys, 3 buttons, 3 knobs). One process, no plugin runtime, no browser engine. Design and
reasoning: [docs/DESIGN.md](docs/DESIGN.md).

**Helpmut**, Heli for short, is an otter who visits one of the keys. He waits there until something needs you,
such as your train or a break. His home is the meadow in [Feierabend](https://github.com/lucavoit/feierabend), a small
work time tracker. With both running, Dockhand knows when your workday ends and finds your ride home.

> **Status: runs on a real AKP03E rev. 2** (`0300:3002`): icons and buttons confirmed on 2026-12-22.
> The USB protocol is ported from the open-source mirajazz / opendeck-akp03 drivers. The other
> models in the table are untested.

![The Dockhand editor](docs/images/editor.png)

The editor follows the light or dark mode of your system, or stays with one (*Settings > General*):

![The editor in light and in dark](docs/images/editor-light-dark.png)

Dockhand speaks English and German, on the keys too. It takes the language of your system; *Settings > General* has a switch.

## What it does

- **Keys light up immediately.** The last image of every key is cached on disk and sent the moment
  the deck is opened, before any action or service loads. The app starts from Task Scheduler at
  logon with no delay, and re-sends everything after sleep, unplugging or a USB reset.
- **Services start before the actions that need them.** An action names the services it needs as
  constructor parameters. They start in dependency order, restart with back-off when they crash,
  and the key shows a placeholder with a status dot until they are ready.
- **Built-in actions** instead of third-party plugins (table below), plus your two plugins ported:
  `ai.usage` (with the Node helper folded in as a service) and `toggl.switch`.
- **Tray icon and editor.** The tray icon shows the connected deck and page; right-click for pages,
  screen off, logs and quit, left-click to open the editor. The editor shows a virtual deck with
  the live key images: click a control, pick an action, fill in its settings. Changes are saved to
  `profile.json` and appear on the deck within a second. Shortcuts are
  recorded by pressing them. *Deck* in the header holds the brightness, the theme of all keys and
  *Try the keys*, where a click presses the control on the running deck, also without the hardware.
  With the keyboard, `Tab` reaches the deck and the arrow keys go from control to control.
  Drag a control onto another to move it (two used ones swap). Copy, cut, paste and clear with
  `Ctrl+C`, `Ctrl+X`, `Ctrl+V` and `Delete` or the right-click menu, also from one page to another.
  `Ctrl+Z` and `Ctrl+Y` undo and redo any change. The **Screensaver** tab beside the
  pages is always there: it designs what the deck shows while nobody uses it (see below). The gear
  opens the settings: start with Windows or Linux, on-screen deck, phone remote, backups, usage.
- **Getting started.** The very first start opens the editor with a short wizard: it checks that the
  dock is found (and can light up all keys), offers a starter layout, has you drag the first tile onto
  a key, introduces Helpmut the otter, shows how to use Dockhand without the dock, and sets up an extra pad. It works without a dock
  too, and never opens by itself again; the *?* at the top right does. Opened later, a starter layout
  becomes a new page, so your own pages stay as they are.
- **Double and long press.** Every key, button and knob has one action to begin with; add a second for
  pressing twice and a third for holding (see [Double and long press](#double-and-long-press)).
- **Right now key.** It shows whatever needs you: time to leave for your train, a countdown that ended, rain, a break.
  A press deals with it. The rest of the time Heli the otter visits it (see [The right now key](#the-right-now-key)).
- **Carousel key.** One key takes turns showing up to eight actions, and a press runs the one you see
  (see [Carousel keys](#carousel-keys)). A [group of keys](#a-group-that-takes-turns) can take turns too.
- **Menus at the mouse pointer.** Hold the middle mouse button, move toward an action and let go. This ring is a look any
  menu can have. It changes with the program in front, and any menu can have its own shortcut or mouse button (see [The ring](#the-ring)).
- **Themes.** Six colors, a font and a look (Modern, Glass or Cartoon) for the whole deck, or for one page. Make one
  from a picture, or open a Base16 scheme or a classic Winamp skin. Any key can still have its own look (see [Themes](#themes)).
  Halloween, Christmas, New Year and Easter have moving themes that can come and go by date.
- **No deck plugged in? Use it on screen.** `Ctrl+Alt+D` (changeable), or a left click on the tray
  icon while no deck is plugged in, opens a small window in the bottom right corner with the same keys, buttons and knobs; a
  click presses them. Press the shortcut again or Esc to close it.
- **Integrations you can turn off.** Toggl, ShareNot, songs, weather, trains and buses, water and AI usage each have a
  switch, and so does every connected app (see [Turning integrations off](#turning-integrations-off)).
- **Phone remote.** Turn on *Phone remote* in the editor's settings and open the link it shows on your phone
  (same Wi-Fi): the deck's pages and keys in the browser, no app to install. Off by default.
- **Backups and moving to another PC.** *Export…* writes a `.dockhand` file with the profile and
  every picture it uses; *Import…* reads one back. Every change is also saved as a backup in Dockhand's
  data folder (`backups`), keeping the last 30. Choose a folder (e.g. in OneDrive) and they go there instead.
- **Which keys do you use?** Every press is counted; the editor shows the count per key and lists
  the keys that were never pressed.
- **Only your code runs.** Tokens live in Windows Credential Manager or the Linux desktop's password store, every HTTP client has a host
  allowlist, and the deck is controlled through a named pipe that only your user can open. The
  phone remote is the only network port, and only while you turn it on.

## Layout

```
deck/
  src/Dockhand.Device/    USB HID protocol, device table, connection threads, frame cache
  src/Dockhand.Core/      the extension API (DeckAction, DeckService, KeyCanvas) and the runtime
  src/Dockhand.Actions/   built-in actions, AI usage, Toggl
  src/Dockhand.Editor/    the settings editor (Avalonia); loaded only by "Dockhand edit"
  src/Dockhand.Host/      Dockhand.exe: host, tray icon, CLI verbs, autostart, control pipe
  installer/               MSI via InstallKit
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
# Linux   -> the same folder: AppImage and Flatpak (needs flatpak and flatpak-builder, see below)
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

### New versions

When there is a newer version, the editor shows it beside the status and the tray menu has an entry for it. One click
gets it, checks it against the checksums of the release and installs it, then the editor opens again with a short list
of what is new. As a Flatpak you copy one command instead, and a .deb or .rpm opens in your system's software app.
Your profile stays as it is.

Dockhand asks GitHub once a day which version is the newest. The settings can turn that off, and then it only looks when
you press *Look now*. The sentences about a version come from the *Release note* part of the pull requests in it.
`OTTERKIT_RELEASES` points it to releases on this computer instead (only `http://127.0.0.1`), which is how CI tries a real update.

## Linux

The deck itself (device, profile, keys, knobs, Connect, remote, Toggl and the other web actions) runs on Linux;
so do key presses, typing and mouse events in other windows, volume and mute, now playing, media keys, menus, the ring
at the pointer, the on-screen deck, pages that follow the program in front (see below for which desktops), PC stats,
passwords and tokens, and screenshots. The editor is the same Avalonia app (`Dockhand edit`). It has not been run on a
real Linux desktop with a deck yet, so expect rough edges. The table below comes from tries in GNOME 50 and KDE 5.27 without a deck.

What still needs Windows: ShareNot (GIFs, videos, its menu) and PowerShell scripts. In the
Flatpak, keys can't start programs until you allow it (step 4 below); closing them works on KDE without that. The AppImage, .deb and .rpm have no such limit.

Which package: **Flatpak** on Bazzite and other immutable systems (`flatpak install --user ./Dockhand-x.y.z-x86_64.flatpak`),
**AppImage** if you want one file without installing, **.deb** for Debian and Ubuntu, **.rpm** for Fedora and openSUSE.

1. Let your user open the deck, once. `Dockhand udev` prints the rule, so for the Flatpak that is
   `flatpak run io.github.lucavoit.Dockhand udev | sudo tee /etc/udev/rules.d/70-dockhand.rules && sudo udevadm control --reload && sudo udevadm trigger`,
   then plug the deck in again. Without it the editor, the tray menu, the log, `Dockhand detect` and `Dockhand ctl status` say so and show the command for your copy.
   The deck lights up by itself once the rule works; there is no need to restart Dockhand.
2. Start it: `flatpak run io.github.lucavoit.Dockhand` (Flatpak), the AppImage file, or `dockhand` (packages).
   The tray icon has the same menu as on Windows (KDE shows it by itself, GNOME needs its AppIndicator extension, and a click there always opens the menu).
   Starting Dockhand again from the application menu opens the editor. After an update that start also ends the old
   version, which a Flatpak or an AppImage leaves running, and the new one takes its place.
3. Autostart at login: the switch *Start Dockhand when I sign in* in the settings does it, or
   `Dockhand autostart enable` writes `~/.config/autostart/dockhand.desktop`
   (`flatpak run io.github.lucavoit.Dockhand autostart enable` for the Flatpak).
4. Flatpak only, if keys should start programs or connected apps:
   `flatpak override --user --talk-name=org.freedesktop.Flatpak io.github.lucavoit.Dockhand`, then start Dockhand again.
   It lets Dockhand run any command as you, outside the Flatpak's sandbox. Closing by force needs it too. Undo it with
   `--no-talk-name` in place of `--talk-name`.

What the desktop decides:

| | KDE | GNOME 48 and newer (Bazzite's GNOME edition) | Other desktops on X11 |
|---|---|---|---|
| Menus, ring and on-screen deck | yes | yes | yes |
| Shortcuts for menus, the on-screen deck and extra pads | yes | yes, after you allow them in a dialog | yes |
| Arrow keys, Enter and Esc while a menu or the on-screen deck is open | yes | no, use the deck or the mouse | yes |
| On-screen deck closes when another program comes to the front | yes | no, press its shortcut again | yes |
| Pages that follow the program in front | yes | no | yes |
| Closing a program from the Flatpak | yes | only after step 4 | only after step 4 |

GNOME shows all new shortcuts in one dialog, "Add Keyboard Shortcuts". It comes again only when you add or change one.
After *Cancel*, Dockhand doesn't ask for those again; take the shortcut away and set it again to get the dialog back.
GNOME before 48 and other Wayland desktops whose portal has no shortcuts go without them. GNOME also doesn't show its
volume bar when Dockhand changes the volume. On GNOME, allowing key presses means turning on *Allow Remote Interaction*
and then *Share*. The orange sign in GNOME's top bar says that Dockhand may press keys just now; it goes away ten seconds after the
last one.

Mouse buttons can't open menus on any of them; use a shortcut. Ctrl+Alt+F1 to F12 belong to Linux itself (it switches
to a text screen), so pick something else; with Shift added they work. The on-screen deck doesn't close
with a click elsewhere. The first shortcut, text or mouse key makes the desktop ask
whether Dockhand may control the keyboard and mouse; allow it and press again. The answer is remembered if the desktop
offers that. Text is typed with the keys of your layout, so a character that the layout doesn't have is left out (é on a
German one): check that for passwords. Tokens and passwords
are kept in the desktop's password store (KWallet, GNOME Keyring); if it is locked, the desktop asks for its password.
Screenshots are taken by Spectacle on KDE and by the desktop's own tool elsewhere, which also decide where they go.
GPU load shows up for AMD cards only. Media keys go to the player that the now playing key
shows, so one that hasn't played anything yet stays silent. In the Flatpak, covers from the web (Spotify) show up, but
those that a browser keeps in its own folder don't. Linux gives F13 to F24
other names, so a pad that sends them on their own may do nothing on KDE; let it send shortcuts such as
Ctrl+Alt+Shift+F12 there.

The Flatpak is allowed all devices (for hidraw), the network, the screen and sound, may talk to KDE's window manager and
shortcuts, and may create the autostart entry. Building the
Flatpak needs `flatpak` and `flatpak-builder` and the freedesktop 26.08 runtime and SDK; see InstallKit's `docs/linux.md`.

## First run on the hardware

1. Quit the Stream Dock software (both can't own the device).
2. `Dockhand detect` prints the deck's USB id and which model it was matched to.
3. `Dockhand test` numbers the six keys and prints every press, release and knob turn with a
   timestamp. Check that each number is upright with "▲ top" at the top, that the numbers run
   left to right, top to bottom, and whether releases (`Up`) show up at all.
4. If anything is off, fix the model's entry in `src/Dockhand.Device/DeviceModel.cs`
   (image size, rotation, mirroring) or pin a model with `"model": "<id>"` in the profile.

## Profile

`%APPDATA%\Dockhand\profile.json` (comments allowed). Saving it applies the change at once. The
editor writes the same file; the first time it rewrites a hand-written file with comments, it
keeps a copy as `profile.json.bak`.

```jsonc
{
  "brightness": 70,
  "screen": { "screensaverAfterMinutes": 5, "screensaverWhenLocked": true, "screensaverImage": "C:\\Pictures\\waves.gif", "screensaverFit": "fill", "screensaverScale": 100, "keys": [ { "show": "clock", "withDate": true }, null, { "show": "text", "label": "Back at 14:00", "icon": "coffee" } ], "sleepAfterMinutes": 30 },
  "popup": { "hotkey": "Ctrl+Alt+D", "closeAfterPress": false },
  "remote": { "enabled": false, "port": 8765 },
  "backup": { "folder": "C:\\Users\\you\\OneDrive\\Dockhand", "keep": 30 },
  "theme": "Glass",
  "style": { "textSize": 100, "iconSize": 110 },
  "menus": {
    "Work": { "look": "list", "knob": 1, "seconds": 4, "icon": "briefcase",
              "entries": [ { "action": "system.url", "settings": { "path": "https://example.com", "label": "Team board" } }, … ] },
    "Toggl": { "show": "toggl", "look": "dial", "openWith": [ { "input": "Ctrl+Alt+T", "how": "press" } ] }
  },
  "pages": {
    "main": {
      "keys":    [ { "menu": "Work" }, { "action": "ai.usage", "settings": { "provider": "claude", "style": "ring" } },
                   { "action": "info.clock", "style": { "textColor": "#34d399", "textSize": 130 } }, null, … ],
      "buttons": [ { "action": "media.key", "settings": { "key": "playPause" } }, … ],
      "knobs":   [ { "action": "media.volume", "menu": "Toggl" }, … ]
    }
  }
}
```

`screensaverFit` places the picture like a Windows wallpaper: `fill`, `fit`, `stretch`, `tile` or
`center`. `screensaverScale` (percent) makes it larger or smaller on top of that, and
`screensaverBackground` colors what it leaves free. For `tile` and `center` a key counts as 144 pixels.

`keys` in `screen` puts something on top of that picture, key by key: `clock` (`withDate`), `date`,
`text` (`label`, `icon`) or `picture` (`image`, also a GIF). `seeThrough: false` hides the background
behind it. That is the whole list, because anyone can see the deck while Windows is locked: an action
or a connected app written there shows only the background. Without `keys`, the time and date stand in
the middle column, unless `screensaverClock` is `false`.

`popup` is the on-screen deck: its global `hotkey` and whether it closes after a press. `remote`
turns the phone remote on (the port must be free; Windows asks once to allow it through the
firewall, choose *Private networks*). `backup` copies every change as a `.dockhand`
file and keeps the newest `keep`; identical saves are skipped. Without a `folder` they go to the
`backups` folder in Dockhand's data folder. `connect` (`enabled`, `port`, default
`true` and 8766) is the local interface for other apps, see [Connecting other apps](#connecting-other-apps).

`inputs` lets extra keyboards, macro pads and knobs act as deck controls: each entry is a `chord` the
device sends (`Ctrl+Alt+Shift+F12`, or `F13` to `F24` on their own), the deck control it stands for
(`control` key/button/knob, `index` from 0) and its `kind` (`press`, or `turnLeft`/`turnRight` for a
knob). Settings > Other inputs edits them: *Add* waits for the key on the pad and reads its shortcut.
Whatever sits on that control on the current page runs, menus included.

A pad can have keys of its own instead: in the editor press **+ Pad**. A pad is a page with a shape,
`"Keychron": { "pad": { "rows": 4, "columns": 4, "knobs": 2 }, "keys": [ { "chord": "F13", "action": "media.mute" }, ... ], "knobs": [ ... ] }`
(*Your pad* on its page sets the size and the knobs). Each key is like a deck key (action, settings, title, menu) minus the
picture, plus the `chord` the pad sends; a knob also has `turnLeft` and `turnRight` chords, which turn the action. *Record all keys*
goes through the pad: press the key that is lit, and the next one lights up. A single one can be recorded again under *Shortcut from the pad*. A pad's keys work whatever page the deck shows, and the deck never shows a pad page.
Profiles from the first version (`"pads": { "Name": { "keys": [...] } }`) are turned into pad pages when they are read.

A key can show another action's picture than the one it does when pressed: `"display": { "action": "info.clock" }` next to its `action`. `"display": { "action": "" }` means the action's own picture even if an app gave it a default one.

A page can belong to programs: `"code": { "apps": ["Code.exe", "devenv"], "keys": [ … ] }`. The deck
shows it when one of them comes to the front and goes back when you leave it. In the editor:
click the arrow on the page (or right-click it), *Show for apps…*. The same menu renames, deletes and sets the home page.

A page can have an `icon` (built-in or an image file) and a `color`: `"media": { "icon": "music", "color": "#4ade80" }`,
or *Icon and color…* in the same menu. They show on the page's tab, in the *Pages* menu and on `deck.page`
keys that lead there and have no icon of their own.

**Menus** open on the PC's screen. Any key, button or knob opens one with `"menu": "<name>"`; one knob
then turns and chooses, and does its normal job again once the menu is closed.

- Press the menu's knob to choose. `seconds` after the last turn the choice is taken as well;
  without a turn the menu only closes. With `"seconds": 0` only a press chooses, which is safer for
  menus with scripts. Pressing the same key again closes without choosing.
- `knob` is the knob that turns: 0 left, 1 big (default), 2 right. `look` is `list`, `dial` or `ring` (see [The ring](#the-ring)).
- `show` is `own` (default: your `entries`), `toggl` (projects), `media` (right for the next song,
  left for the previous one), `capture` (screenshot, GIF, MP4, window, screen, read text, your ShareNot workflows),
  `latestCapture` (edit, copy or pin the newest capture, read its text, show its folder), `pages` (go to any page of the deck) `keys` (the keys of the page in `source`, in their order)
  or `glance` (only shows things, see [Glance](#glance)). `items` sorts, renames (`label`)
  and hides (`hidden`) what these menus offer: `"items": [ { "id": "gif", "name": "GIF", "label": "Clip" }, { "id": "last", "name": "…", "hidden": true } ]`.
  Entries that aren't listed follow at the end, so new workflows and pages show up by themselves. Of Toggl's projects only the listed
  ones are offered, unless `"others": true`; without `items` all are, the ones used today first. "Stop recording" always comes first.
- While ShareNot records, a key that only opens a `capture` menu turns red and shows the time.
- Every profile has the menus *Toggl*, *Songs*, *Capture*, *Latest capture*, *Pages*, *Glance*, *Everywhere*, *Code*, *Browser* and *Music*; if one is missing, it is added. They can be renamed and
  changed, entry by entry, but not deleted. If there are several of a kind, this goes for the first one.
- An entry is an action with its settings, as on a key, plus a `title`, `icon`, `color` and `hidden` of its own. If it fails, the screen says so.
  An entry with a `fan` opens more entries. In the editor the arrow on it shows them below it in the same list, and you drag entries in and out.
- A key with only a menu shows the menu's `icon`, `color` and name. A key with an action and a menu
  keeps showing its action, but a press opens the menu. Both get a small sign in the corner.

- A menu looks like the key that opened it, and that like the deck. Its own `style` (fields as below, `textSize`
  scales the whole menu) wins over both, field by field.

In the editor, menus live on the shelf's *Menus* tab (see [The editor's shelf](#the-editors-shelf)).

A key's own `style` wins over the theme, field by field. The deck-wide `style` holds only the two sizes; the rest is in the [theme](#themes).

| Style field | Meaning |
|---|---|
| `preset` | `modern` (default: flat and quiet), `glass` (frosted pane over soft colour) or `cartoon` (bright pastel sticker, thick outline, rounded Fredoka font). |
| `font` | Any font family installed on the PC. Default: Segoe UI. |
| `textColor` | `#rrggbb`. Replaces white and grey text; coloured text (gauges, warnings, accents) keeps its colour so it still means something. |
| `textSize` | Percent of normal, 50–200. |
| `iconSize` | Percent of normal, 50–200. Icons stop growing where they would touch the label; without a label they can nearly fill the key. |
| `background` | `#rrggbb`. Replaces the action's background colour. |

Keys with a `label`, `color` and `icon` (hotkey, text, launch, media, page, multi, Toggl) take
`"icon": "mic"`: any of the ~2,500 built-in [Lucide](https://lucide.dev/icons) icons by name, or
Icons can be animated GIFs too. `"icon": "brand:spotify"`: any of the ~3,400 [Simple Icons](https://simpleicons.org) brand logos,
drawn in the brand's own colour unless `color` is set; or the path of your own PNG/JPEG. Images
keep their colours unless `color` is set. The editor's icon picker starts with the icons on your deck and
common ones, and one search covers icons and brands by name and keyword. Brand logos are trademarks of their owners; some brands (Slack,
Microsoft Teams) asked Simple Icons to remove theirs, so use your own PNG for those.

| Action | Where | Settings |
|---|---|---|
| `system.hotkey` | key/button | `keys: ["Ctrl+Shift+M", …]`, `delayMs`, `hardware` (scan codes, for games), `label`, `color`, `icon` |
| `system.text` | key/button | `text` |
| `system.close` | key/button | `process` (e.g. spotify; empty = front window, Alt+F4), `force` |
| `system.screenshot` | key/button | `capture`: screenshot, gif, mp4. `mode`: snip (pick an area), window, screen, last (the same area again), clipboard (all screens). `tool`: windows, sharenot. GIF and MP4 need ShareNot: a press starts, the key turns red and counts, the next press stops. |
| `sharenot.latest` | key | The newest ShareNot capture as the key's picture, `showTime`. A press opens the menu *Latest capture*. |
| `sharenot.use` | key/button | `do`: edit, copy, pin, readText, folder. Does it with the newest capture. |
| `sharenot.text` | key/button | Reads the text in an area you pick. |
| `sharenot.workflow` | key/button | `workflow`: the description of a workflow in ShareNot's shortcut settings |
| `system.password` | key/button | `secret`: the name of a password. Save the password itself in the editor (or with `Dockhand secret set <name>`); it never goes into the profile. `pressEnter` |
| `system.script` | key/button | `file` (.ps1) or `script` (inline PowerShell), `shell` (powershell, pwsh), `hidden`, `showOutput`, `timeoutSeconds`. Flashes green or red by exit code. |
| `mouse.event` | key/button | `action`: click, rightClick, middleClick, doubleClick, scrollUp/Down/Left/Right, moveTo, moveBy; `x`, `y`, `amount` |
| `system.launch`, `system.url` | key/button | `path`, `arguments`, `workingDirectory`, `hidden`, `browser` (websites: chrome, msedge, firefox, … or an .exe) |
| `media.key` | key/button | `key`: playPause, next, previous, stop, mute, volumeUp, volumeDown |
| `audio.mute` | key/button | `device` (speakers, microphone), `onIcon`, `mutedIcon`, `label`, `color`. Reads Windows' mute state and shows it. |
| `media.nowPlaying` | key | `look`: title, cover, progress, ring, vinyl, card, blur, ticker, bars, text. `app` (what a press opens: a program or a link, default `spotify:`; other players such as Spotifast work too), `onlyThisApp`, `press` (open, playPause, next), `showPaused`, `icon`, `label`, `color`. Shows the app's logo while nothing plays. |
| `media.volume` | knob | `step`; press mutes |
| `knob.keys` | knob | `clockwise`, `counterClockwise`, `press` (hotkeys) |
| `deck.screen` | key/button | Shows or hides the on-screen deck. |
| `deck.page` | key/button | `page`: a name, `next`, `previous`, `home` (the profile's `startPage`; set it by right-clicking the page), `back` |
| `deck.brightness` | knob | `step`; press turns the screen off/on |
| `deck.multi` | key/button | `steps: [{ action, settings, delayMs }]` |
| `deck.carousel` | key | Its entries are in `carousel` (see [Carousel keys](#carousel-keys)). |
| `deck.now` | key | `quiet` (heli, clock, song), `order` (what may speak up, the topmost first; `-` in front = off), `lockPc`. See [The right now key](#the-right-now-key). |
| `deck.toggle` | key/button | `on`, `off` (each `{ action, settings }`), `onLabel`, `offLabel`, `onIcon`, `offIcon` |
| `info.clock` | key | `format`, `dateFormat` |
| `info.stats` | key | `metric` (cpu, ram, gpu, temperature, disk, download, upload), `display` (ring, graph), `drive`, `interval`, `label`, `color`. Press opens Task Manager. |
| `info.timer` | key/knob | `mode` (stopwatch, countdown), `minutes`, `seconds`, `label`, `sound`. Press starts/pauses, double or long press resets; turning a knob sets the countdown. |
| `info.departure` | key | The next train or bus of a route that you can still reach: line, time, minutes left, delay. The key gets an amber frame when it is time to go. Settings as for the *Train and bus* card in [Glance](#glance), plus `label` and `color`. A press opens the menu *Glance*. |
| `info.home` | key | The ride home that fits the end of your workday, and when to leave for it. The route is in `shared.home`; see [The way home](#the-way-home). A press opens the menu *Glance*. |
| `info.weather` | key | One thing about the weather of a place. `show`: `now`, `rain` (the next 6 hours), `today`, `tomorrow`, `in 2 days`, `wind`, `uv`, `humidity`, `sun` (sunrise and sunset). `now` and `rain` get an amber frame when rain is likely within the hour. Other settings as for the *Weather* card in [Glance](#glance), plus `label` and `color`. A press opens the menu *Glance*. |
| `water.drink` | key | `press`: `add` a glass (`amount` in ml for a bottle, 0 = your glass), `undo` the last one, or `snooze` reminders for 15 minutes. `show`: `glass` (fills up), `next` (the next drink), `day` (by the hour), `week`, `streak`. Only `next` gets an amber frame when a glass is due. Plus `label`, `color` and the [shared settings](#water). |
| `water.reminders` | key | Turns the reminders on or off; the frame is red while they are off. `label`. |
| `ai.usage` | key | `provider` (claude, copilot), `claudeMetric`, `claudeLimit`, `style`, `theme`: same as the old plugin. Copilot uses `Dockhand copilot-login`, else the old plugin's sign-in (copied to Credential Manager the first time it works), else other Copilot clients or `gh`. If none works, the key says *Sign in*: press it and a window shows the code and opens GitHub. |
| `toggl.timer` | key | `showToday`, `showDescription`, `syncMinutes` (default 5, 0 = only at start and on presses). The running timer, ticking every second: project, description, today's total. Press stops it, or resumes the last entry. Replaces Toggl's mini timer window. |
| `toggl.knob` | knob | Turn or press to open the project popup, turn to pick, press to start (or "Stop timer"). It uses the look and projects of the profile's first `toggl` menu, if there is one. Where no popup can be shown, turning picks on the Toggl timer key instead. |
| `toggl.switch` | key | `projectId` (empty = stop key), `workspaceId`, `projectName`, `projectColor`, `description`, `label`, `icon`. In the editor, pick the project from a dropdown; it fills in the first four. |

## Glance

![Glance: all cards, one route in full, and the key for the next departure](docs/images/glance.png)

*Glance* is a menu that only shows things. It opens with all cards; turn the knob to go through them one by one, each with
everything it knows. A press closes it, and so do 8 seconds without a turn (`seconds`, 0 = it stays open). With `"look": "single"` it
starts with the first card instead.

In the editor, click *Glance* on the shelf's *Menus* tab. Cards can be added, sorted, renamed, hidden and removed, and each has its own
settings. The same kind can be there several times, e.g. one *Train and bus* card per route. You can also make more menus of this kind.

| Card | `show` | Settings |
|---|---|---|
| Train and bus | `departures` | The route (below), and `count`: departures in the overview, 1 to 4 |
| Weather | `weather` | The place (below), `rain`: say when it rains next, `days`: 0 to 3 days in the overview |
| Water | `water` | `next`: the next drink in the overview. On its own page also the last 7 days. Goal and glass: see [Water](#water) |
| Toggl | `toggl` | `today` (today's hours), `goal` (hours a day, shown as a bar) |
| PC | `pc` | `processor`, `memory`, `graphics`, `temperature`: what the overview shows |
| AI usage | `ai` | `provider` (claude, copilot), `claudeLimit` |
| Countdown | `countdown` | `date` (2027-07-10), `everyYear` |

```jsonc
"Glance": { "show": "glance", "cards": [
  { "show": "departures", "name": "To work", "settings": { "from": { … }, "fromWalk": 6, "to": { … }, "backFrom": "13:00" } },
  { "show": "pc" }, { "show": "toggl", "hidden": true } ] }
```

A route has these settings, on the card and on the `info.departure` key:

- `from` and `to`: type a stop in the editor and pick it from the results. `alsoFrom` and `alsoTo` add a second stop on each side,
  e.g. the bus stop next to the station. Only direct rides are shown, trains and buses in one list.
- `fromWalk`, `alsoFromWalk`: minutes on foot to those stops. What you can't reach any more is left out, and Glance says when to go.
- `backFrom`: from this time until midnight the route is shown the other way round, with `backWalk` minutes to the stop there.
- `show` (trains and buses, only trains, only buses and trams) and `lines` (e.g. `["S1", "100"]`; empty = all).
- `source`: where the data comes from.

The first source is [Transitous](https://transitous.org), a free service run by volunteers, with
[timetables of many countries](https://transitous.org/sources/). Whether delays are known depends on the operator; without them the card says
*timetable*. Dockhand asks only while a key or a card shows the route: every 2 minutes before a departure, otherwise every 10 to 30.

![Weather: six keys, and the card in Glance](docs/images/weather.png)

The weather card and the `info.weather` key share these settings:

- `place`: type a town in the editor and pick it. For two places, add a card or key for each.
- `units`: `celsius` (with km/h) or `fahrenheit` (with mph).
- `rainFrom`: how likely rain has to be, in percent, before it is mentioned (60).
- `source`: where the forecast comes from.

The first source is [meteoblue](https://www.meteoblue.com). It needs a key, which is [free for a year](https://docs.meteoblue.com/en/weather-apis/free-weather-api/overview);
the editor asks for it at *Place* and keeps it in Windows Credential Manager. Every forecast uses up some of the key's credits, so
Dockhand asks at 6:00, 12:00 and 18:00, once for each place, and remembers the answer over a restart. What the *rain* key says can
therefore be a few hours old.

## Water

![Water: six keys, and the card in Glance](docs/images/water.png)

One press logs a glass. There is no fixed timer: the day's goal is spread evenly over your hours, and a glass is due when you are
behind. Drink more now and the next one comes later. A reminder is only an amber frame on the key that shows the next drink, with no
sound and no window.

These settings are the same for all water keys and the card. Change them on any of them; the profile keeps them once:

```jsonc
"shared": { "water": { "goal": 2, "glass": 250, "from": 9, "until": 18, "onlyWithToggl": false } }
```

- `goal` in liters (2 is only a number to start with), `glass` in ml.
- `from`, `until`: the hours in which you want to be reminded.
- `onlyWithToggl`: remind only while a Toggl timer runs.

To take back a wrong press, add a double or long press with *Takes the last one back*. The log is the file `water.json` next to
Dockhand's other data; it stays on your PC. A streak counts the days in a row at your goal and skips days without any drink.

## Themes

![The theme picker: every theme shown on your own keys](docs/images/themes.png)

**Deck** > *Change theme* shows every theme on your own keys; a click switches. *Use on* picks between the whole deck and
the page you are on. Menus, the on-screen deck and the screensaver follow the theme.

- **Colors by role.** Background, text, two accents, active (a running timer, an open mic) and warning. Red stays red in
  every theme, and keys with a color of their own keep it.
- **Modern, Glass and Cartoon can't be changed.** Edit one and Dockhand saves your version as a new theme.
- **What wins:** the key's own look, then the page's theme, then the deck's. *Reset* under **Deck** removes the looks of
  single keys.
- **Add a theme** from a picture, from six ready-made schemes, or from a file: a Dockhand theme, a
  [Base16](https://github.com/tinted-theming/schemes) scheme (`.yaml`, `.json`) or a classic Winamp skin (`.wsz`, only its
  playlist colors and font). *Share* saves a theme as a `.dockhand-theme.json`. It holds looks only, so a theme from
  someone else can't run anything.
- **After the update** your old settings are a theme called *My deck*, and the keys look as they did.

```json
"theme": "Harbour",
"themes": {
  "Harbour": {
    "look": "glass", "icons": "two",
    "day": { "background": "#dfe7f7", "text": "#1b2140", "accent": "#4f46e5", "accent2": "#0284c7", "active": "#0f8a63", "warning": "#c2410c" },
    "night": { "background": "#0c2a35", "text": "#eaf6f2", "accent": "#7fe0c3", "accent2": "#8fd0ee", "active": "#7fe0c3", "warning": "#f3c777" }
  }
},
"pages": { "Media": { "theme": "Cartoon" } }
```

`icons` says which colors icons take: `one` (the accent), `two` (both accents in turn) or `varied` (by what the key does).
Without `night` a theme has the same colors all day.

### Holiday themes

![Halloween, Christmas, New Year and Easter on the same six keys](docs/images/holidays.png)

Halloween, Christmas, New Year and Easter are one moving picture behind all keys, and each key reacts when you press it: a
ghost looks out, the snow falls off, a firework goes off, a chick hatches.

- **Movement:** *Full*, *Now and then* (something passes by every few seconds) or *None*. The movement stops while the
  deck sleeps or shows the screensaver, and a slower deck shows fewer pictures.
- **Switch on by date:** off until you turn it on, for each holiday by itself. The usual days are Halloween 14 before and 1
  after, Christmas 24 and 4, New Year 2 and 1, Easter 14 and 1; Easter's date is worked out for each year. If two
  overlap, the nearer holiday shows. Afterwards your own theme returns.
- **Another theme chosen meanwhile** sends the holiday away until next year. Choose the holiday theme to bring it back.
- **What stays:** warnings that fill a key, like a muted mic, cover the picture. Pages with their own theme, keys with
  their own background or look, and key groups don't take part. Album colors rest.

```json
"visuals": { "holidays": { "movement": "full", "dates": { "Christmas": { "on": true, "before": 24, "after": 4 } } } }
```

## Visuals

![Live states in four looks: plain, the Modern theme by day, the Glass theme at night, and the colors of an album cover](docs/images/visuals.png)

All of this is set in the editor under **Deck**; the look of a single key's states is on the key, under *Display* > *Live states*.

- **Live states.** Keys change with what happens. Muted is a still red frame, a running timer closes a line around its
  key and turns amber near the end, PC load rises like water, and a Toggl timer you forgot has an amber frame. Only a
  finished timer pulses. Each state of each key has its own color, look (`icon`, `frame`, `glow`, `fill`, and for
  progress `edge`, `level`, `bar`) and pulse.
- **Day and night.** A theme can have two sets of colors. The deck shows the night ones all day, the day ones all day, or
  both in turn: at set times, or with Windows' light and dark mode. When they take turns, each has its brightness.
- **Album colors.** The music keys, or all keys, take their colors from the cover of the song: `icons` only, the whole
  `key`, or the `cover` itself spread over the deck. Warnings and live states stay as they are.
- **Animations.** A pressed key moves (`dip`, `ripple`, `bounce`, `invert`) and a page change does too (`split-flap`,
  `slide`, `deal`, `fade`). *Check my deck's speed* measures how many pictures a second your deck takes; a slower deck
  shows fewer steps in the same time.

Live states and animations are on. Album colors are off until you turn them on.

```json
"visuals": {
  "liveStates": true,
  "theme": { "switch": "time", "dayFrom": "07:00", "nightFrom": "19:00", "dayBrightness": 100, "nightBrightness": 70 },
  "album": { "keys": "music", "strength": "key", "backWhenPaused": true },
  "motion": { "press": "dip", "page": "split-flap", "speed": "normal" }
},
"pages": { "main": { "keys": [ { "action": "audio.mute", "live": { "muted": { "color": "#ff3355", "look": "fill", "pulse": true } } } ] } }
```
## Double and long press

```jsonc
{ "action": "system.hotkey", "settings": { "keys": ["Ctrl+Shift+M"], "label": "Mute" },
  "double": { "action": "system.hotkey", "settings": { "keys": ["Ctrl+Shift+K"] }, "label": "Raise hand", "icon": "hand" },
  "long": { "menu": "Work" } }
```

`double` and `long` take an action with its settings, or a `menu`. Their `label`, `color` and `icon` are
shown for a second when they run: on the key itself, or as a note on the PC's screen for buttons and
knobs. Actions that need turning, only show something, or remember a state on their key (timer, toggle)
can't be one. What the key shows stays as it is.

- **A control without them is as fast as ever:** its action runs on the touch.
- **With a double press** the normal press runs 0.3 s after the touch, once no second one can follow.
  **With a long press** it runs when you let go. `"pressAtOnce": true` skips the wait; a double or long
  press then runs the normal press too.
- A long press runs after 0.5 s, while you still hold. Touching another control settles a press that
  still waits. While a menu is open, its knob chooses at once.
- The timer brings its own: both reset it. One you set yourself replaces that.
- Double and long presses also work on the phone remote, the on-screen deck and while trying the keys in
  the editor. A pad's shortcut doesn't say when the key is let go, so pads have the double press only.
  The same goes for decks with the older v2 protocol.

`presses` in the profile holds the timing and signs, set under *Deck* in the editor: `doubleMs` (200 to
500, default 300), `longMs` (350 to 1000, default 500), `marks` (two dots and a dash on keys that have
more presses; `"marks"` on a key overrides it), `progress` (a frame fills while you hold a key) and
`showRan`.

## Carousel keys

```jsonc
{ "action": "deck.carousel", "carousel": {
    "items": [ { "action": "toggl.timer" }, { "action": "media.nowPlaying" }, { "action": "info.timer", "settings": { "mode": "countdown", "minutes": 5 } } ],
    "seconds": 6, "turn": "knob", "attention": true } }
```

One key shows its `items` in turn, up to eight, and a press runs the one on show. The dots at the bottom
tell which one that is. An item is an action with its settings, as on a key, and keeps running while another one shows.

- `seconds` is how long each one shows (default 6). With 0 it only turns by hand. After a press or a
  turn by hand it stays for at least 10 seconds.
- If it turned by itself less than 0.4 s before your press, the action you were aiming at runs, not the new one.
- `turn` is how you turn it by hand: `knob` (default) is the big knob, which then doesn't do its own action on
  that page; `long` is a long press; `none` is neither. With several carousels on a page, the knob turns the
  first. A long press action of the key wins over turning.
- With `attention`, an item that needs you comes to the front with an amber frame and stays until you
  press or turn: a countdown that ended, or a live state set to pulse.
- A double or long press and the key's look belong to the key, whichever item shows.

In the editor, put the *Carousel* tile on a key. What the key did becomes the first entry, and tiles
you click or drop on it from then on are added. A carousel can't hold another carousel. In a key group the key itself doesn't turn, but [the group can](#a-group-that-takes-turns).

## The right now key

```jsonc
{ "action": "deck.now", "settings": { "quiet": "heli", "order": ["ride", "timer", "in", "break", "-rain", "water"], "lockPc": false } }
```

One key for whatever needs you. It shows one thing at a time, the topmost in `order` first, and small dots for the
others that wait. A press deals with it. A long press means "not now" and sends it away for 15 minutes.

| | Speaks up when | A press |
|---|---|---|
| `ride` | you have to leave for your ride home within 10 minutes | clocks you out in Feierabend, and locks the PC with `lockPc` |
| `timer` | a countdown on this page ended | stops it |
| `in` | the PC is in use on a workday, but you aren't clocked in | clocks you in |
| `break` | you have worked long enough without a break | starts it |
| `rain` | rain is likely when you leave | opens *Glance* |
| `water` | your next glass is due (only once you have counted a first one) | adds it |

`ride`, `in`, `break` and `rain` need [Feierabend](https://github.com/lucavoit/feierabend) running. A press less than
0.4 s after the key changed counts for what it showed before.

While nothing needs you, the key shows the time, the song, or Heli. Helpmut, Heli for short, is an otter
from Feierabend who comes to visit, also when only Dockhand is installed. He breathes, blinks, looks over when you press another key, and walks behind the keys of his row every few minutes. When something
comes up he looks in from below. With Feierabend running he cheers when you reach your goal, dresses for your days off
and leaves the deck to join the reward when you clock out. He needs nothing from you. A key is only drawn again when he moved, and nothing is
drawn while the deck sleeps, is locked or shows the screensaver.

### The way home

Set where you get on and off once, on a *Way home* or *Right now* key. It is kept in `shared.home` and has the settings
of the *Train and bus* card. With Feierabend running, it picks the first ride you can reach after your workday ends;
without, simply the next one.

### Together with Feierabend

*Settings > Integrations* has three switches for what the two apps share: when your workday ends, your ride home, and
whether Heli walks over when Feierabend's window is in front. Feierabend shows the same three, and changing one there
changes it here. While the other app isn't running they are gray, nothing is shared, and your choices stay.
The messages are described in [docs/CONNECT.md](docs/CONNECT.md#together-with-feierabend).

## The ring

![The menu Code in the editor, as a ring with the Git fan open](docs/images/ring-editor.png)

`ring` is the third look of a menu, next to `list` and `dial`: up to eight entries in a circle around the mouse pointer.
Move toward one and it lights up; how far you move doesn't matter. In the middle nothing is chosen, so letting go there
closes it, and so does Esc. If a menu has more entries, the last place becomes *More* and holds six of the rest.
`"at": "center"` opens it in the middle of the screen, and `textSize` in the menu's `style` makes it larger or smaller.
Any knob of the deck turns through it as well, and a press chooses.

**Fans** work in every look. An entry with a `fan` opens more entries: on a ring right outside its slice (up to six), in a list or
on a dial with a press of the knob, where *Back* leads out again. An entry with a `menu` does the same with your own menu of
that name, and opens the other kinds. A fan can't hold another fan. The countdown of a list never opens a fan, and never
takes a choice inside one that you haven't turned to.

**What opens a menu** besides the deck is its list `openWith`. In the editor *How it opens* lists every way at once, also the keys
that open it, and each can be removed there. An opener is a shortcut or a mouse button
(middle, right, back, forward, also with Ctrl, Alt, Shift or Win; the left one only with one of these), and one of three ways:

- `hold`: the menu is there while you hold, and letting go chooses. A quick click with the button still does
  its normal job. Dragging with it doesn't.
- `press`: the menu stays until you choose. The button or shortcut does nothing else any more.
- `double`: the same after two quick presses. A single click of that button arrives 0.3 s later.

Lists and dials opened this way turn with the mouse wheel or the arrow keys, and Enter chooses.
Mouse buttons are left alone while a program fills the whole screen, so games keep theirs, unless
`inFullScreen` is on. Windows doesn't tell Dockhand about clicks in programs that run as administrator.

**Menus for programs.** *Everywhere* opens with the held middle button and Ctrl+Alt+Space, or from any key you put it on. A menu
with `apps` opens in its place while one of these programs is in front, by the same rule as pages. *Code*, *Browser* and *Music* are such
menus. All four are there from the start and can be changed, but not deleted; *Original entries* brings theirs back.

```jsonc
"menus": {
  "Everywhere": { "preset": "everywhere", "look": "ring",
                  "openWith": [ { "input": "MiddleClick", "how": "hold" }, { "input": "Ctrl+Alt+Space", "how": "press" } ], "entries": [ … ] },
  "Code": { "preset": "code", "look": "ring", "apps": ["Code"], "color": "#38bdf8", "entries": [
    { "title": "Save all", "icon": "save", "action": "system.hotkey", "settings": { "keys": ["Ctrl+K", "S"] } },
    { "menu": "Work" },
    { "title": "Git", "icon": "git-branch", "fan": [ … ] } ] }
}
```

The Git entries in *Code* type the command into VS Code's command list and leave Enter to you.

## Key groups

Neighbouring display keys can show **one bigger picture** together while every key keeps its own
action. Select a key in the editor and, under *Merge with neighbours*, pick a size that starts at it: 2 wide,
3 wide, 2 tall, 2 × 2 or all six. A group is always a rectangle.

![Key groups: clock, PC stats, now playing and text across keys](docs/images/groups.png)

In `profile.json`:

```json
"main": {
  "groups": [ { "column": 0, "row": 0, "columns": 3, "rows": 1, "show": "clock", "gap": 14, "indicator": "icon" } ],
  "keys": [ { "action": "audio.mute" }, { "action": "system.screenshot", "indicator": "text" } ]
}
```

- `show`: `clock`, `stats` (CPU, RAM, GPU, disk, temperature, network), `media` (the song that plays), `text`
  (`text`, spread over the keys word by word) or `image` (`image`: a picture or an icon) or `app` (what the connected app's action on the group's first key shows: its title, value and progress; layout `panel`).
- `layout`: made for the group's shape; empty takes the first that fits. Clock: `time` (hours and minutes, the
  free keys show weekday and date), `digits` (2 × 2, one digit per key). Media: `side` (cover and title, one
  row), `cover` (the cover as background, words on the bottom keys). Stats: `ring` or `bar`, one reading per key.
- `gap`: the space between two keys as the picture sees it, 0–40. The real gap hides that much of the
  picture, so shapes carry on across keys.
- `indicator`: `off` (default), `icon`, `text` or `both` names each key's action at the bottom of its part of
  the picture; `plain` drops the dark pill behind it. A key's own `indicator` wins over the group's.
- Backgrounds and pictures run across the gaps, but every number, word and icon sits inside one key with a
  margin, so a gap never cuts anything. A test checks this for every layout and shape.

### A group that takes turns

A group can hold up to eight pictures. It shows them in turn, and a press does what belongs to the one you see:

```json
{ "column": 0, "row": 0, "columns": 3, "rows": 1, "show": "clock", "indicator": "icon",
  "carousel": { "seconds": 6, "turn": "knob", "songs": true },
  "more": [
    { "show": "media", "press": "each", "actions": [
        { "action": "media.key", "settings": { "key": "previous" } },
        { "action": "media.key", "settings": { "key": "playPause" } },
        { "action": "media.key", "settings": { "key": "next" } } ] },
    { "show": "stats", "press": "one", "actions": [ { "action": "system.launch", "settings": { "path": "taskmgr.exe" } } ] } ] }
```

- The first picture is the group's own; the others are in `more`, each with its `show`, `layout`, `text` or `image`.
- `press` says what a press does while that picture shows. Without it, each key does its own action. `one` is one
  action on every key (the first in `actions`), `each` is one per key, in reading order; `null` leaves a key its own.
  It also works for a group with a single picture. Double and long presses always stay the key's own.
- `carousel` has the same `seconds` and `turn` as a [carousel key](#carousel-keys), and the same 10 seconds after a
  press. With `songs`, a new song brings the song's picture to the front for 10 seconds.
- All keys change together: one picture slides across them. The dots are on the last key.

In the editor, select a key of the group and choose *Add a picture*. Song and PC stats come with presses that suit
them. *Show what each key does* is switched on with the second picture, because what a key does then changes.

## The editor's shelf

Every action and menu is a tile under the deck that looks like the finished key. What you used last
comes first. Tiles that don't fit the selected control are left out until you click *Show … more* at
the end; round ones need a knob. Search covers all groups; each connected app has a group of its own, and its tiles carry the
app's icon or initials.

- **Drag a tile onto a key.** The top third sets only the display, the bottom third only what a press
  does, the middle both. Tiles that have nothing to press (the clock) set the display. Where a tile
  doesn't fit, the deck says why. Esc cancels.
- **Or click a tile** to use it on the selected control. The sidebar lists what
  the control has: *Display* (keys only), *Press*, *Double press* and *Long press*. One row is open, and tiles change
  that one; they can also be dragged onto any row. The display follows the press until you give it one
  of its own; *Same as the press action* joins them again.
- **Menus tab:** drag a menu onto a control and a press opens it (a knob keeps its action for
  turning). Click a menu to edit it in the sidebar; the shelf then offers the tiles that work as
  entries. Drag them into the list, or click to add at the end. Grips sort, and a click on an entry
  opens its name and settings. *New menu* can be clicked, or dropped on the control that opens it.
- **Connected apps:** if an app isn't running, its tiles are grey with a plug. Its group shows the
  app's state and *Remove app*. Keys of a removed app stay and show "Removed". Each of an app's lists
  is offered as a ready-made menu.

## Turning integrations off

*Settings > Integrations* has a switch for each built-in integration and for each connected app. While one is off:

- its actions, menus and Glance cards aren't offered, and its service doesn't run or connect,
- menus, Glance and carousel keys leave out what belongs to it, and *Multi action* skips those steps,
- keys that use it are dimmed and do nothing. If only the double press, long press or display belongs to it, the rest
  of the key works as usual,
- screenshots set to ShareNot use Windows instead. GIF and MP4 recordings need ShareNot,
- water reminders set to *Only while Toggl runs* come without Toggl.

If keys, buttons or knobs use it, a window lists them and asks whether to keep them dimmed or to remove them. Menus and
Glance cards always keep their entries. Turning it on again brings everything back that wasn't removed, and *Undo* brings
back the rest. Sign-ins stay saved. In `profile.json` this is the list `off`, e.g. `"off": ["toggl", "app:demo"]`.

## Connecting other apps

Any program on the PC can add actions to Dockhand: it registers over a small local HTTP interface
(`127.0.0.1:8766`, JSON), declares its actions with typed options, and gets presses and knob turns
as events. The actions show up on the editor's shelf (each app has its own group) and their options get
a form, like built-in actions. Apps can also push live content to their keys (a value, progress
ring, badge), pair an action with a default picture that the person can still swap separately from the press, and serve lists that show as knob menus on the deck (menu kind *App list*). Each app
needs your OK once, in a dialog (on Linux in a notification); *Settings > Integrations* lists the allowed apps, turns them off and removes them.
Full guide, API reference and security notes: [docs/CONNECT.md](docs/CONNECT.md); runnable examples
(a one-file C# connector with a sample app, Python, PowerShell) in [examples/connect](examples/connect).

```
Dockhand ctl connect list                  # allowed apps, online or not
Dockhand ctl connect revoke <app>          # take an app's permission away
```

## Load test

Dockhand runs all day, so it should cost next to nothing. `Dockhand loadtest` runs the real app for about
a minute and a half on a deck that exists only in memory, and prints processor use, pictures and data sent, memory, and
the time from a press to the first picture. It covers a resting deck, running timers and PC stats with and
without visuals, quick presses and page changes, a new album cover every three seconds, six GIFs, a holiday theme, Heli sitting and walking, and 300
page changes in a row to find memory that is never given back. It leaves your deck, profile and running
Dockhand alone, and also says what that one uses.

CI runs it on Windows with the published app for every PR and fails when a limit is passed. The limits stand
next to each scenario in `src/Dockhand.Host/LoadTest.cs`, well above what a run needs, because CI machines
vary. How fast the real deck takes pictures is a different question: *Check my deck's speed* in the editor.

```powershell
Start-Process Dockhand -ArgumentList loadtest, report.md -Wait   # or: Dockhand loadtest --only=gifs
```

## CLI

```
Dockhand [--no-tray]              run (what the logon task starts)
Dockhand start                    run in the background and return
Dockhand edit                     open the editor (same as left-clicking the tray icon)
Dockhand detect | test            hardware check
Dockhand loadtest [report.md]     what Dockhand costs this PC (see Load test)
Dockhand ctl status               page, brightness, every key's action, every service's state
Dockhand popup                    open or close the on-screen deck
Dockhand profile export <file>    profile + its pictures -> one .dockhand file
Dockhand profile import <file>    the reverse; the current profile is kept as a .bak first
Dockhand stats                    presses per key, and keys never pressed
Dockhand ctl page <name> | next | prev | brightness <n> | sleep | screensaver | wake | reconnect | reload | version | quit
Dockhand secret set toggl         API token -> Windows Credential Manager (or: Connect, in a Toggl project key's settings)
Dockhand copilot-login            one-time GitHub device login for the Copilot quota
Dockhand toggl projects           project ids and colours to paste into the profile
Dockhand autostart enable|disable [--all-users]
```

Logs: `%LOCALAPPDATA%\Dockhand\logs`. Cached frames: `%LOCALAPPDATA%\Dockhand\frames`. Key press
counts: `%LOCALAPPDATA%\Dockhand\stats.json`. Imported pictures: `%APPDATA%\Dockhand\assets`.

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

## Design choices

Decisions that shape the code, and why. New ones get added here.

| Choice | Why | Instead of |
|---|---|---|
| **What Dockhand shares with Feierabend is a copy** in `otter-kit` | Helpmut, the title bar, autostart on Linux and the release notes are written once, in a private repository. A test fails when somebody changes the copy here. | A NuGet package or a submodule: the first would be public, the second would keep others from building Dockhand. |
| **C# / .NET 10** for everything | Same language as your other projects; the Generic Host gives ordered startup, restarts and logging for free; one self-contained `Dockhand.exe`. | Rust (lighter, but a second toolchain for you), Node/Electron (what makes the official app heavy). |
| **One background process, no plugin runtime** | Actions are C# classes compiled in. Nothing downloaded runs, nothing to sandbox, and a key press is a method call, not a WebSocket round trip. | The Stream Dock plugin model (a Node or browser process per plugin). |
| **Keys drawn with SkiaSharp** on a 144×144 canvas | Vector drawing scaled to the device size keeps text sharp; the same code draws the deck, the editor previews and the tests. | HTML/canvas in a web view, or bitmaps scaled down. |
| **Deck opened afresh when the PC or its display wakes** | After standby the old connection can be half dead: presses arrive, but pictures never show and nothing reports an error. *Reconnect deck* in the tray does the same by hand. | Sending the pictures again on the old connection. |
| **Last images cached on disk** and sent before anything loads | This is what makes keys light up immediately at logon and after sleep. | Waiting for every action to start. |
| **Styles applied by the canvas**, not by each action | Font, text colour/size and background work for every action, including new ones, with no extra code. Only white/grey text is recoloured, so status colours keep their meaning. | A style setting on every action. |
| **Editor in Avalonia 12, written in C# code (no XAML)** | Native, cross-platform .NET UI with a dark Fluent theme; plain code is compile-checked and short for a handful of screens; renders headless, so tests take the screenshots. | WPF/WinForms (Windows-only, can't be tested headless here), a web UI (needs a browser engine). |
| **Light mode changes the brushes, not the controls** (`Ui`, setting `app.mode`) | The editor follows the light or dark mode of the system, or stays with one (*Settings > General*). Each colour is one brush that the whole editor shares, and switching changes the brush, so an open window follows at once and no code that builds the screen has to know about modes. Amber on white can't be read, so amber text has a darker shade there; a test measures the contrast of all text colours in both modes. The deck in the editor stays dark, because the real one is. Menus, the ring and the on-screen deck keep the theme of the deck. | Looking colours up by name in every control, which means touching several hundred places and rebuilding pictures. |
| **Both languages stand side by side in the code** (`Texts`, `T("Save", "Speichern")`) | A new text gets its German where it is written, and nothing has to be looked up by a key. Attributes can't call code, so the names and descriptions of settings and actions have their German in one list (`GermanTexts`). Two tests find what was forgotten: one goes through that list, one through every screen of the editor. Names you gave, also those of menus and pages, stay as they are. Logs and the command line stay English. | Resource files (.resx: a key and two files for each text). |
| **The editor draws its own title bar** (`TitleBar`) | Logo on the left, window buttons on the right, in the colour of the header, so the window looks the same on Windows and Linux. Avalonia draws the buttons and does the moving, resizing and snapping. Catches: on Linux it needs the drawn decorations of the X11 backend, which Avalonia still calls experimental, and the window sets its own shadow size so a snapped window leaves no gap. The bar starts a move only after the mouse has moved, or the desktop would swallow the second click of a double click. | The system's title bar, which is white or themed by the desktop and clashes with the editor. |
| **Key looks as presets drawn by the canvas** (`KeyCanvas.Surface`, `Glyph`, `Badge`; modern, glass, cartoon) | Actions say *what* to show (accent colour, icon, label); the canvas decides *how* for the chosen preset, so every action, including future ones, gets all three looks. Icons are vector line drawings: sharp at 60 px, nothing to ship. Cartoon maps the whole canvas onto its sticker face, so actions never need to know about the outline. Frames run along the key's edge and icons are large, because the deck's own bezel already frames each small screen. Each kind of action has its own default colour (hotkeys amber, media blue, pages violet, apps green). | Flat colour bars and text only. |
| **Built-in icons: Lucide, bundled and drawn as vectors** | ~2,500 consistent line icons (ISC licence) in one 170 KB compressed file inside the app, converted at build time to one SVG path per icon and drawn with Skia, so they match the look of the built-in glyphs and stay sharp at 60 px. Nothing is downloaded at run time. | Icon fonts, PNG packs, or fetching icons online. |
| **Brand logos: Simple Icons, bundled** (`brand:` names) | ~3,400 single-colour brand logos (CC0) with each brand's colour, in one compressed file next to Lucide, so app keys need no third-party plugin or download. Dark brand colours are lightened so they show on dark keys. | Asking for PNGs for every app. |
| **Mute toggle reads Windows' state** (`audio.mute`, Core Audio COM, polled every 0.7 s while visible) | The key shows the real state even when you mute elsewhere (Teams, the taskbar). A small COM interop file, no NuGet package. Polling is cheaper and simpler than registering audio callbacks. | Sending the mute media key and guessing the state. |
| **Animated GIFs decoded once, frame picked by time** (`AnimatedImage`) | Frames are decoded into memory once per file; a key redraws at the GIF's frame rate (at most ~15 fps) and only changed images are uploaded. Animated frames skip the disk frame cache. | Re-decoding per frame, or caching every frame on disk. |
| **What's playing comes from Windows** (`NowPlayingService`, the media session API behind the volume flyout) | Works for Spotify, browsers, VLC and others with no account, token or web request, and changes arrive as events. Microsoft's own .NET projection is referenced directly, so the projects stay buildable on Linux; it adds about 6 MB to the app and is only loaded when a now playing key is on the shown page. | Spotify's web API (sign-in, limits, Spotify only); reading the window title (no cover); hand-written COM. |
| **Pages follow the window in front** (`apps` on a page) | Windows reports the change (`SetWinEventHook`), so nothing polls; 0.2 s of settling skips Alt+Tab in between. A page picked by hand wins until the next app with a page, and Dockhand's own windows don't count, so editing never switches the page. | Separate profiles per app. |
| **Missing characters come from another font** (`KeyCanvas.Text`) | The cartoon font only has Latin letters; symbols, Cyrillic or Japanese song titles would show as boxes. | Shipping large fonts. |
| **Screensaver drawn by the runtime** (`screen` in profile.json) | One picture or GIF spread across all keys like a wallpaper, with an optional clock; while it shows, keys don't upload and the next press only ends it. Sleep after idle still turns the screen off later. It also shows while Windows is locked (`screensaverWhenLocked`, on by default): the deck then ignores presses, and unlocking brings the keys back at once. Windows reports both to the tray's window, so nothing polls. | A screensaver action per key. |
| **Screenshots via Windows' own shortcuts** | Snipping Tool (Win+Shift+S) and Win+PrintScreen already save and copy; no capture code or extra install. | Own GDI capture. |
| **ShareNot is run by its command line and watched from outside** (`ShareNotClient`) | [ShareNot](https://github.com/Cosebdd/ShareNot) records GIF and MP4, reads text and edits, and takes commands from a second start of its .exe. It reports nothing back, so a recording is told by the ffmpeg it runs (checked twice a second, only while such a key is visible) and captures by the folder it saves to. Catches: a paused recording looks stopped, and a ShareNot window that is open comes to the front with every command, so keep it in the tray. | Sending ShareNot's hotkeys (breaks when they change), reading its memory, or capturing and encoding here. |
| **A page's icon and color belong to the page** (`icon`, `color`) | Set once, they show wherever the page does, and keys that lead there follow. A key's own icon still wins. | Setting them again on every key and menu entry. |
| **Ready-made menus store only differences** (`items` on a menu) | Order, own names and hidden entries are kept by id, and what isn't listed is added at the end. So a later version's new entries appear in menus you have changed. | Turning a ready-made menu into a copy of its entries, which would never get new ones. |
| **Departures come through one small interface** (`IDepartureSource`) | Keys, cards and the editor don't know the service behind it. Another one (a city's own API, a home server) is a class with two methods, find stops and list departures, and one `AddDepartureSource` line; it then shows up under *Data source*. | Calling one service's API from the key. |
| **Transitous as the first source** (`TransitousSource`) | Free, needs no key, and has live times where operators publish them. What leaves at one stop and arrives at the other with the same trip id is a direct ride, so a refresh is two small requests and slower rides aren't dropped as they are by its trip planner. Stop ids change with new timetables, so a stop is found again by its name and place. | Reading timetable websites (their terms forbid it); an API key per user. |
| **Forecasts come through one small interface** (`IWeatherSource`) | As for departures: find places, get a forecast, and say at which hours a new one is worth asking for. All keys and cards of a place share one answer, which is kept in `weather.json`, so restarts don't use up the key. | A request per key; asking every hour, which the free key doesn't last for. |
| **Sunrise and sunset are calculated** (`Sun`) | They follow from the place and the date. The free forecast doesn't include them, and a short formula is right to a few minutes. | Another service or package for two times a day. |
| **A search can ask for a key** (`ISettingAccount`) | The field that needs the service asks for its key and tries it before it is saved. Toggl's project list uses the same box. | A separate page for accounts. |
| **Settings that several keys share** (`[SharedSettings]`) | The water goal is one number, however many keys show it. The attribute adds these fields to each form, and the profile keeps them once under `shared`. | The same goal on every key, which soon differs; a separate settings page. |
| **Water follows a pace, not a timer** (`WaterService`) | What should be drunk by now is worked out when a key is drawn, so nothing runs in the background and a late start or a big glass moves the next reminder by itself. | A reminder every hour, no matter what you drank. |
| **Glance cards are data, not drawings** (`GlanceCard`) | A card returns rows (text, note, value, bar) and the menu draws them, so every card fits every theme. A new one is a class and one `AddGlanceCard` line; its form comes from its settings class. | A drawing routine per card. |
| **Captures are never cached** | The key with the latest capture shows what was on your screen, so its picture stays in memory only. | The frame cache on disk. |
| **Toggl synced every 5 minutes, ticking locally** | The free plan allows about 30 requests an hour. One request (today's entries) gives the running timer, its start and today's total; the seconds are counted on the PC. Timers started in the Toggl app or website show up within `syncMinutes` (default 5, a setting on the timer key); presses update at once. | Polling every few seconds like the desktop app. |
| **PC stats from Windows' own counters** (`SystemStats`) | CPU from kernel times, RAM from memory status, GPU and temperature from performance counters, network from adapter byte counts: no driver, no admin rights, no package such as LibreHardwareMonitor. The catch: temperature is the ACPI thermal zone (a board sensor), not the exact CPU core. | LibreHardwareMonitor (needs admin and a kernel driver). |
| **Scripts run as `-EncodedCommand`** | Inline PowerShell is passed base64-encoded, so quotes and newlines never break. Scripts run off the input queue, so the key shows "running" and other keys stay responsive. | Writing temp .ps1 files, or quoting on the command line. |
| **Passwords from Credential Manager** | `system.password` types a secret saved in the editor or with `Dockhand secret set`; nothing in the profile. The names of Dockhand's own tokens are refused, so a key can't type or replace them. | Passwords in profile.json. |
| **Dropdowns filled from an account** (`[OptionsFrom]` + `ISettingOptions`) | The editor asks Toggl for your projects itself, so it works without the deck running, and any action can offer such a list without editor code. One request per editor session, because of Toggl's quota. The token is checked, then kept in Credential Manager. | Typing ids by hand; routing the list through the control pipe. |
| **What a key shows and what it does are two settings** (`display` on a slot) | Any action's picture can go on any key, e.g. an app's live value on a key that does something else. A connected app can give an action a default picture (`display` on the action); the key's own choice overrides it, the press can be changed without touching the picture, and "same as the action" turns the default off. The picture is created as a second action on the same key, so it needs no changes in the actions themselves. Options with the same name are shared between the two, so one setting (e.g. a project) can drive both. | Copying a picture's settings into the press action, or a combined "key preset" that can only be edited as a whole. |
| **Dockhand Connect: apps declare actions with an options schema over local HTTP+JSON** (`ConnectHub`, `ConnectServer`, [docs/CONNECT.md](docs/CONNECT.md)) | Any language can use it with no library; the schema (text, choice, toggle, number, colour, icon, list) lets the editor draw the form for an app's key exactly like for built-in actions, and Dockhand fits saved values to the schema before an app sees them. One generic `ExternalAction` serves every app, so nothing is compiled in. Apps' actions are saved to disk, so keys and the editor work while the app is off. Presses and turns go out over a server-sent-events stream or a localhost webhook, because both are a few lines in any language. The server reads chunked request bodies, because .NET's `HttpClient` and many others send JSON that way. An app's list is a menu of its own kind (`app`) in the menu system, so it needs no menu code in the app. | A plugin runtime (a process and a protocol per plugin, what the official app does), a DLL plugin API (C# only), MCP (made for AI models calling tools; can be a thin layer on top later). |
| **Connect is loopback-only, approved per app, closed to web pages** | The port is bound to `127.0.0.1`; requests with an `Origin` header or a foreign `Host` are refused, so a web page cannot use it (not even by DNS rebinding). A new app, or one whose launch command or callback changed, triggers a Windows dialog showing exactly that. Tokens are random, shown once, stored hashed, and open only the app's own keys. Input is size-limited and checked. Unlike the phone remote it is on by default, because nothing happens until you approve an app. | An open port with a shared secret; trusting any local program. |
| **Editor look: Fluent dark + brand amber**, styles in one file (`Ui.cs`) | Amber `#F59E0B` from the logo is the only accent (selection, toggles, primary buttons) on deep slate surfaces; pages are tabs, settings sit in cards. One palette file keeps it consistent and easy to change. | Per-control colours scattered through the code. |
| **Knob presses are filtered** (`KnobFilter`): a second press within 100 ms, or within 40 ms of the release, and turns during and just after a press are ignored | A bouncing contact would mute and unmute, and so would a slip of the knob, because Windows unmutes on a volume step. Ignored input is written to the log. | Filtering in the volume action only, which leaves the other knob actions with the problem. |
| **Menus are the one way to choose on screen**: any control opens one, a set knob turns and chooses (`PopupMenus`, `PopupMenu`) | Menus have names, so several keys and pages share one. The AKP03E sends no turns while a knob is held down, so a menu that is only open during a press can't work. A new kind of menu is one class plus one `AddPopupMenu` line. | A popup tied to the knob that opens it; holding to open. |
| **Menu entries are ordinary actions** (`OwnMenu`) | Every action a press is enough for works in a menu, with the same settings form. Toggle and timer are left out: they remember their state on their key. | A separate list of things a menu can do. |
| **Menu style: own, then the opening key's, then the deck's** | One theme covers keys and menus, and a single menu can still differ. Glass is see-through but not blurred. | Menus in one fixed look; blurring the screen behind, which needs undocumented Windows calls for such a window. |
| **Menus are a plain Win32 layered window drawn with SkiaSharp** (`PopupOverlay`) | It opens at once, never takes the keyboard focus, lets clicks through, and the background process still loads no UI framework. It is sharp at any display scaling because only its own thread is DPI-aware. | An Avalonia window (slow to start, large process); a Windows notification (can't follow the knob). |
| **Actions and menus are tiles on a shelf** (`Shelf`, `EditorSession.Assign`) | You see what a key will look like before you pick it, and where you drop a tile says whether it is the picture, the press or both. Menus are filled from the same tiles. A tile dropped on the press part leaves the picture as it was: the old action's picture is written into the slot's `display`. Whether the two halves are linked isn't stored; it follows from the slot (no `display`, no menu over an action). | A dropdown of 25 names per half; a gallery window that hides the deck. |
| **The sidebar shows a key's main settings first** (`Inspector`, `[Advanced]`, `SettingField.IsLook`) | What the action needs, then how the key looks; rare options and the key's own style are folded. The order comes from the settings class, so every action, also an app's, gets it without editor code. The sidebar has the full window height, and the shelf only the width of the deck. | One long form in the order of the class; a tab per kind of setting. |
| **Shortcuts are recorded, typing stays possible** (`ChordCapture`, `FormPanel.Inputs.cs`) | Pressing the keys can't be misspelt. Keys a keyboard doesn't have (F13 to F24) can only be typed, and typed ones are checked right away. | A text box with the names of the keys to learn. |
| **The getting-started wizard is a layer over the editor, shown once by a mark in the data folder** (`Wizard`, `FirstRun`) | The mark is only left when the example profile is copied, so nobody who updates sees the wizard. Its steps make ordinary edits through `EditorSession`, so they save, show on the deck and undo like any other. | A flag in `profile.json`, which would travel with exports; a separate window with its own copy of the editing code. |
| **The light test runs in the deck process** (`DeckRuntime.LightTest`) | Only one process can own the USB device. Keys drawn during the three seconds are dropped, then the page is sent again. | The editor opening the dock itself. |
| **Recently used actions are kept in a file on this PC** (`recent-actions.json`), not in the profile | They are a habit, not a setting, so exports and backups stay the same. | A list in `profile.json`. |
| **Copied keys stay inside the editor**, drag and drop uses plain pointer events | Copying a key never overwrites the text on your clipboard, and key settings never end up in another program. | The Windows clipboard and system drag and drop. |
| **Undo keeps whole-profile snapshots** (last 100 edits, until the editor closes) | A profile is a few KB, and one mechanism covers every edit, including pages, settings and imports. Quick edits to one field count as one step. | An undo command per kind of edit, easy to forget for a new one. |
| **Each control only offers actions that work on it** (`ActionPlacement`) | Volume needs a knob, a clock needs a screen. On a knob, actions that react to turning are listed first. | One long list for everything. |
| **Editor is a separate process** (`Dockhand.exe edit`) | The always-running deck process never loads the UI framework, so it stays small (about 90 MB, no Avalonia). Closing or crashing the editor can't stop the deck. | Editor inside the background process. |
| **Forms built from the settings classes** | `[Description]`, `[Choices]`, `[Color]`, `[Multiline]` on a settings property give it a form field; adding an action needs no UI code. | A hand-made form per action. |
| **Forms show only what matters now** (`[ShowWhen]`, `[Needed]`, `[Choices("value\|Name")]`) | A setting that has no effect is a question nobody can answer, and a key that does nothing needs a reason next to the field, not in the log. Values keep their short names in `profile.json` and get plain words in the editor. | All settings at once with notes on when they count; a check when saving. |
| **Tray icon in plain Win32** | A few API calls; no UI framework in the background process. | Avalonia or WinForms tray icon. |
| **Named pipe for control**, current user only | The pipe always belongs to your user account, so an administrator terminal and the normally started deck can talk to each other. The editor, tray and CLI talk to the deck without a network port anyone else can reach. | The old plugin's open `127.0.0.1` HTTP port. |
| **`profile.json` is the single source of truth** | Hand-editable, diffable, reloaded on save; the editor just writes the same file (atomic, with a one-time `.bak` of hand-written files). | A database or hidden settings store. |
| **Secrets in Windows Credential Manager** | Tokens never end up in the profile or the repo. | Tokens in plugin settings. |
| **Logo as SVG outlines, small variant for 16–24 px** | Text-free files render the same everywhere; the knob's inner ring disappears at tray size, so the small mark keeps only the D and a thick pointer. | One mark scaled down. |
| **Extra pads and knobs send shortcuts that Dockhand registers with `RegisterHotKey`** (`InputBinding`, `TrayIcon.UpdateInputs`) | Windows removes a registered shortcut from the key stream, so it never types into another app, and no driver is needed. Raw Input can tell keyboards apart but cannot block one device's keys, and the hook trick that does is timing-based and sometimes leaks. A lone key is allowed only for F13 to F24, which no keyboard has. The shortcut triggers the deck control, so actions, menus and styles are shared with the real deck. | A kernel keyboard filter driver (exact, but kernel code); a low-level hook correlated with Raw Input (can leak keys). |
| **A pad is a page with a shape; its keys are bindings like the deck's, numbered from 1000** (`Page.Pad`, `PadShape`, `Profile.PadSlots`, `DeckRuntime.SyncPads`) | The editor edits it like any page (shelf, drag and drop, inspector, undo, copy/paste), so nothing is built twice, and a pad can be any grid of keys and knobs, not just the Ajazz's. The runtime gives its keys control numbers from `InputBinding.PadBase`, past any deck control, so nothing draws or uploads them to the deck, and pages never remove them. The chord goes through the same hotkey registration as the deck mapping. | A separate pad editor and runtime; a fixed pad shape; pad keys on the deck's own pages (they would change with the page). |
| **On-screen deck is a Win32 layered window drawn by the background process** (`DeckOverlay`, `DeckOverlayModel`) | Same technique as the menus: it opens at once (no second process to start), never takes the keyboard focus, and loads no UI framework. The model that decides what keys and clicks do and draws the picture has no window code, so it is tested on Linux. While it is open a keyboard hook turns 1-9, the arrows, Enter, Tab and Esc into deck input and swallows just those keys; a mouse hook closes it when you click elsewhere. Both hooks exist only while it is visible. | The first version, an Avalonia window in its own process (slow to open, took focus and closed itself, mouse only). |
| **Phone remote: a tiny HTTP server on a socket, one page, polling** | `HttpListener` needs an admin-made URL reservation to listen beyond localhost; a `TcpListener` with a 16 KB request limit doesn't. The page is one self-contained HTML file in the app (no CDN). It polls every 0.7 s and only gets key images that changed. | ASP.NET Core (adds ~20 MB), WebSockets, a phone app. |
| **Remote is off by default, LAN-only, with a token** | Only private, link-local and loopback addresses get an answer. Every API call needs a random token that lives after the `#` in the link, so it never shows up in a request line or log. It can press keys, so it can do what your keys do: leave it off if you don't use it. The connection is plain HTTP, so use it only on Wi-Fi you trust; delete `%LOCALAPPDATA%\Dockhand\remote-token` to make old links stop working. Requests time out after 10 s and at most 32 run at once. | Open port, or a password form. |
| **The screensaver has its own four kinds of tile** (`SaverTile`), drawn by the runtime | It shows while Windows is locked, so it may only hold what isn't private: time, date, own text, pictures. A type of its own has no field for an action or an app, so a profile edited by hand can't leak live data either, and nothing on the page can be pressed. | A normal page of actions with a list of allowed ones, which every new action could slip through. |
| **Export as a `.dockhand` zip with the pictures inside** | Icon and screensaver paths are swapped for files in the zip, so a profile works on another PC. Import checks the profile first, unpacks into its own folder and refuses paths that climb out of it. Only pictures travel: scripts and programs keep their original path, so nothing runnable is copied to a synced folder or unpacked. Secrets saved with `Dockhand secret` aren't in the profile, so they are never exported; text you type into an inline script or hotkey text is. | Copying profile.json and fixing paths by hand. |
| **Backups are the same `.dockhand` files**, 10 s after a change, into the data folder unless you pick one | A copy exists from the first start, and a synced folder (OneDrive, Dropbox) gives an off-PC copy with no sync code in Dockhand. Unchanged saves are skipped by hash; the oldest are pruned. | Our own cloud sync; backups only after choosing a folder. |
| **The editor writes its own `editor-error.log`** next to the deck's logs | It runs in a separate process, so when it dies nobody sees why. Tray: *Open logs*. | Printing to a console nobody has. |
| **Dockhand updates itself with the installers of the release** (`Updates` in otter-kit) | The same files people download by hand, so there is no second way to install. The code is shared with Feierabend. | An update framework with its own install format; only a link to the download page. |
| **CI installs, updates and removes the MSI** | The installer ends a running Dockhand first; only a real run shows that an update with the app running works and leaves the profile alone. | Trusting that it works. |
| **Press counts per page and control**, reset when the action changes | A key that got a new action starts at zero, so "never pressed" means the current action. Saved about once a minute, not on every press. | Counting per action type. |
| **Vulnerable packages fail CI** (`security.yml`: NuGet audit on every PR and weekly) | Covers direct and indirect packages of the app, editor, tests and installer at every severity, with the tool that ships in the .NET SDK. | A third-party scanning service. |
| **Dependabot proposes minor and patch updates only** (NuGet) | Major versions change APIs (SkiaSharp 4 breaks our build), so they are done by hand when there is a reason. The vulnerability check still covers the versions in use. | Weekly PRs that can't be merged. |
| **Key groups are rectangles that only decide the picture** (`pages.*.groups`) | A group joins neighbouring display keys into one picture (clock, PC stats, now playing, text or an image) while every key keeps its own action, so a bigger display never costs a key. Rectangles only, because a picture needs straight edges to be cut cleanly. | Merging keys into one big key with one action. |
| **Built-in group layouts keep every number and word inside one key** | Backgrounds and pictures run across the gaps between keys (the gap setting says how much of the picture the real gap hides), but text, numbers and icons never do. A test draws every layout on every shape and fails if anything reaches a key's edge. | Letting text run over several keys and trusting the margin. |
| **An optional action indicator per key on a group's picture** | Off by default for a clean picture; icon, text or both, set for the group and overridable per key, so a key can still say what it does. | Always showing the action's own icon, which would cut up the picture. |
| **An action names its states, the drawing code gives them a look** (`LiveStateAttribute`, `KeyCanvas.Live`) | A new action gets every look, the per-key colors and the editor's form from one line per state. With live states off, keys draw exactly as before. | Drawing each state by hand in each action. |
| **Muted is a still red frame; only a finished timer pulses** | Movement means "do something now". A muted mic is often on purpose, so it should be easy to see but not nag. A fully red key is kept for things like a running recording. | Letting every warning pulse. |
| **A theme names colors by role, and actions keep drawing with the usual ones** (`DeckTheme`, `ThemeRoles`) | The drawing code swaps amber, green and blue for the theme's accents, active and warning, so every action, also an app's, follows a theme without knowing about it. Red is never swapped. The order is key, page, deck. Text and icons move towards black or white where they couldn't be read. | A color setting per action; themes that bring their own drawing code. |
| **Old settings become the theme *My deck*** (`Themes.Migrate`) | An update must not change how a deck looks. Its colors stay empty, which means "as each action draws it", until the first edit. | Switching everybody to a new default. |
| **Themes come from formats that exist** (`ThemeFiles`) | Base16 has hundreds of schemes, and a Winamp skin's playlist file has just what a theme needs: colors and a font. Files are read with size limits, and nothing else in a skin is opened. | Our own gallery; whole skins, whose bitmaps fit one window layout. |
| **Holiday themes are drawn in code** (`HolidayScene`, `SceneFace`) | Vector drawings stay sharp on any deck, need no files, and can react to a press. An action's drawing is recorded once without a background, so the scene moves behind it about eight times a second without asking the action again. | GIFs or videos per key, which are large and can't sit behind a live timer; an animation library. |
| **A date never changes the chosen theme** (`Holiday.On`) | The holiday is worked out from the date each time and laid over the profile's theme, so the own theme is back by itself, also if the PC was off on the last day. | Writing the holiday theme into the profile and back. |
| **A small color picker of our own** (`ColorPicker`) | A field, a hue bar and a hex box are about 150 lines, and there is no extra package to keep up to date. | Avalonia's color picker package. |
| **Album colors tint backgrounds and icons only** | Three colors come from the cover (its largest field, a second one, its most vivid spot), toned down so text stays readable. States, red and amber keep theirs, so a red cover can't hide a muted mic. Tinted pictures aren't kept for the next start. | Recoloring everything. |
| **What may speak up on the "right now" key is a list of small classes** (`INowReason`, `NowBoard`) | Each answers one question: is there something now, and what does a press do? Order, "not now" and drawing are in one place, so another reason is one class and one line. | One action with a branch per case; the carousel's `attention`, which only knows entries that sit on the same key. |
| **Dockhand keeps the switches it shares with Feierabend** (`Together`) | There is one of each, so the two apps can't disagree. It uses Dockhand Connect, which both had already, with two more messages. | Settings in both apps that have to be kept the same; a second connection. |
| **Heli is one copy of the pictures in each app, and one message says who draws him** (`HeliLife`) | Nothing runs in the background for him, and he can't be in two places. If the other app doesn't answer within three seconds he comes back anyway. | A window of his own above both apps; streaming pictures from one app to the other. |
| **Heli's clock looks eight times a second, but draws only what changed** (`HeliLife.Look`) | His key gets about 1.5 new pictures a second while he sits, and none while nobody can see him. The load test has a limit for sitting and one for walking. | A GIF, which would send every picture. |
| **Animations run by time, and wait for the deck** (`KeyAnimator`) | A picture is only sent when the deck has taken the last ones, at most 15 a second. A slow deck shows fewer steps, but a page change never takes longer and nothing piles up. Presses count for the new page from the start. | A fixed number of steps, which would lag behind on a slow deck. |
| **The app file isn't compressed** | Compressed it is 85 MB on disk instead of 215, but unpacks itself into memory at every start. Measured on Windows: 180 MB while running instead of 70 MB. | A smaller `Dockhand.exe`. |
| **The load test runs the real app on a deck in memory** (`Dockhand loadtest`) | The same measurement works in CI and on any PC, without a deck and without touching the one that is there. It counts processor time rather than elapsed time, so other work on the machine changes little. | Timing single functions, which says nothing about a program that mostly waits. |
| **The load test counts .NET's compiling apart** (its own column, not in the limit) **and warms up for 20 seconds** | Both are paid once after a start, not for as long as Dockhand runs. The first lively scenario got most of it and passed its limit on some CI machines: the same scenario three times in one run took 2.5 %, 2.2 % and 1.0 %. | A higher limit (hides a real slowdown); only a longer warm-up (methods are compiled again after some use, so there is no sure end). |
| **The mouse buttons that open menus come from a low-level hook on a thread of its own** (`MenuWatcher`) | Windows has no other way to take a click before the program below gets it. It calls the hook for every mouse event of the PC, so the hook only sorts and hands the work on, and it exists only while a mouse button is set or such a menu is open. Shortcuts use `RegisterHotKey` and need no hook. | A hook in the deck's thread, where a slow key would make the pointer stutter; a hook that is always there. |
| **A held button that turns out to be a click is given back** (`RingPresses`) | The button is kept for 0.18 s. If you let go before that, Dockhand clicks for you, so the middle button still opens links in a new tab. | Giving up the button's normal job. |
| **The direction chooses, not the distance** (`RingShape`, `RingChoice`) | A slice reaches as far as you like, so a quick flick is enough. A fan touches the ring's edge and stays open on the way to its outer entries. | Exact clicking on small targets. |
| **A pad is recorded in one run, and starting over forgets its shortcuts first** (`EditorSession.RecordPad`) | Windows gives a registered shortcut to Dockhand alone, so the editor wouldn't hear a key that already has one. Undo brings the old ones back. | Pausing all shortcuts while the editor listens. |
| **The ring is a look of menus** (`ActionRing` shows any `PopupMenu`, `MenuTrigger`, `DeckMenu.Apps`) | There is one kind of thing to learn and edit. Every menu with a list, also Toggl's or a connected app's, can be a ring, and every menu can have a shortcut, a mouse button or programs. | Rings with their own settings and editor, which the first draft had. |
| **A fan is part of its entry, one level deep** (`Slot.Fan`, `ChoiceMenu`) | The editor shows everything in one list, and dragging is enough to sort it. A fan works in all three looks. For entries used in several places there are menus. | Menus nested without limit; a separate screen for each fan. |
| **Double and long press are added per control, and only those controls wait** (`double`, `long`) | A press can't be told from the first half of a double press before the time is up, so waiting is the price of having one. Controls without extras never pay it, and *Run without waiting* turns it off where running both is fine. | Telling presses apart everywhere, which delays every key. |
| **One state machine decides what a press was** (`PressSorter`) | It gets the time with every call and has no timers of its own, so every rule is tested without waiting, and actions don't look for double presses themselves (the timer used to). | A timer in each action. |
| **A carousel key is a list on the key, not an action that wraps others** (`carousel`) | Every entry is a real key of its own that stays on, so a countdown goes on out of sight and pictures are ready when it turns. The editor can use the same list as for menus. | An action with actions in its settings, like `deck.multi`, which can't show them. |
| **When a carousel turns is decided in one place** (`CarouselTurner`) | Like `PressSorter` it gets the time with every call, so the rules for presses right after a turn are tested without waiting. | A timer per key. |
| **A group's pictures share the keys' own actions as the default** (`press`) | A clock has nothing to press, so the keys keep working as before. Only pictures that say otherwise change them, and those actions are ready before their picture shows. | One action list per picture, which would have to be filled in for each. |
| **A knob's release within 20 ms of its press is a bounce** (`KnobFilter`) | Otherwise a bouncing contact would end a long press as it starts. | Taking the first release. |
| **Turning an integration off changes nothing it is used in** (`Integrations`, `Profile.Off`) | The profile only gets a list of what is off, and the deck and the editor leave it out while drawing, so turning it on is complete. Only *Remove them* edits the keys, as one undo step. | Taking keys and entries out and remembering them elsewhere. |
| **MSI via InstallKit, for all users, autostart from Task Scheduler** | The installer adds a task that starts Dockhand when you sign in, without the Startup folder's delay. The deck itself runs without admin rights. | Startup folder shortcut. |
| **One InstallKit 2.0 definition for MSI, .deb, .rpm, AppImage and Flatpak** | Windows builds the MSI, .deb and .rpm and Linux the AppImage and Flatpak, from the same app description, so the version and name can't drift apart. Bazzite is immutable, so the Flatpak is the one meant for it. The udev rule is a file to copy by hand: InstallKit doesn't write to `/etc` yet. | Own packaging scripts per format; Linux builds from source. |
| **Own hidraw code on Linux** (`HidrawDeviceSource`), HidSharp stays on Windows | HidSharp waits for udev's messages to notice a deck being plugged in, and those don't reach a Flatpak. The kernel's files do, and they tell a deck without permission apart from no deck. It is about 200 lines. | HidSharp everywhere (no reconnect in the Flatpak); a second HID library. |
| **Tray icon on Linux over D-Bus** (StatusNotifierItem and dbusmenu, `LinuxTrayIcon`) | As on Windows, the desktop draws icon and menu, and the running deck loads no UI framework. `Tmds.DBus.Protocol` is the library Avalonia already ships for the editor, so there is nothing new to trust. The same connection tells Dockhand about the lock screen and waking up. | Avalonia's tray icon (keeps the whole framework in memory); GTK or Qt. |
| **Lock file and control pipe in `XDG_RUNTIME_DIR` on Linux** | Every start of a Flatpak has a `/tmp` of its own, where .NET would put both: a second start would not see the first, and the editor could not talk to the deck. | `/tmp`, as .NET does. |
| **Menus, ring and on-screen deck on Linux are X11 windows** (`X11Screen`, `X11Picture`) | Wayland lets no program put a window at the pointer or in a corner, but every Wayland desktop runs Xwayland, where that works. It is the same idea as the Win32 windows: drawn by the deck itself, no focus, no UI framework, about 300 lines. The libraries are there on every desktop and in Flatpak's runtime. | The layer-shell protocol (not on GNOME, needs a Wayland library); Avalonia windows (keep the framework in memory). |
| **KDE is asked for shortcuts, the pointer and the program in front** (`LinuxShortcuts`, `LinuxFront`) | Wayland tells a program none of these. KDE's shortcut service reports press and release, and its window manager runs a script of a few lines that says which window came to the front. The arrow keys, Enter and Esc are taken only while a menu is open. | The portal for shortcuts (a dialog for every change, and the user picks the keys, not Dockhand; other Wayland desktops get it, see below); reading `/dev/input` (sees everything typed). |
| **GNOME is asked for shortcuts through its portal** (`PortalShortcuts`) | It is the only way GNOME offers, and it works in a Flatpak. All shortcuts go into one dialog, a second after the last change, and what was allowed needs no dialog at the next start. The keys of an open menu are left out, because each opening would be a question. | Writing shortcuts into GNOME's settings (each would start a program, slowly, and the Flatpak can't reach them); reading `/dev/input` (sees everything typed). |
| **On GNOME the permission to press keys is given back after ten seconds** (`LinuxInput`) | GNOME shows an orange sign for as long as a program holds it, which would be always. Taking it again needs no dialog. | Keeping it (the sign never goes); giving it back after each press (the sign would flicker). |
| **The pointer is moved from the top edge, not the corner** (`PortalInput`) | The portal only moves it by a distance, so it first goes to the edges of the screen. In the top left corner GNOME opens its overview and holds the pointer. | Recording the screen to get positions (a dialog, and Dockhand would see everything). |
| **An invisible window follows the mouse while a menu is open** (`LinuxPointer`) | Only a program's own windows hear about the mouse on Wayland. It covers the screen just as long as the menu is there, so clicks choose instead of reaching the program below, as on Windows. | Choosing with the deck and keyboard only. |
| **Volume and mute on Linux through libpulse** (`LinuxAudio`) | It works with PipeWire and PulseAudio, and one open connection hears about every change, so the mute key follows other programs without asking them again and again. KDE shows its own volume bar when it is there. | Starting `wpctl` or `pactl` for every click of the knob (not in Flatpak's runtime for sure, and slow); sending volume keys (needs the permission to type). |
| **What's playing on Linux comes from MPRIS over D-Bus** (`LinuxMediaSource`) | Spotify, browsers, VLC and nearly every other player report there, with changes as events, as on Windows. The media keys ask the same player, so they need no permission to type. Covers are fetched from the address the player names, at most 8 MB. | `playerctl` as a program of its own; pressing the keyboard's media keys. |
| **Key presses on Linux go through the desktop's RemoteDesktop portal** (`LinuxInput`), and through XTEST on X11 | The desktop asks the user once and can take it back, it works inside a Flatpak, and characters follow the user's layout. While the question is open nothing is queued, so a password can't end up in another window. | `/dev/uinput`: needs a rule that lets every program of the user press keys, and knows only key positions, not the layout. `ydotool`, `wtype`: another program to install; `wtype` doesn't work on KDE. |
| **Secrets on Linux in the Secret Service** (`LinuxSecretStore`) | KWallet, GNOME Keyring and KeePassXC all offer it on D-Bus, also to a Flatpak. After a "no" to unlocking, keys don't ask again for ten minutes. A variable `AJAZZDECK_SECRET_<NAME>` comes first, for machines without a desktop. | A file with a password of its own; `libsecret` (one more library for a few calls). |
| **Load and temperature on Linux from `/proc` and `/sys`** (`LinuxStats`) | Plain files that need no rights or tools and work in a Flatpak. | NVIDIA's library (not in the Flatpak's reach, and could not be tried); starting `sensors` or `nvidia-smi` every second. |
| **The Flatpak starts programs only after you allow it** (`OutsideSandbox`) | Starting any program means leaving the sandbox (`flatpak-spawn --host`), and Flatpak has no smaller permission for it. A key says how to allow it when it is pressed without. Closing goes through a KWin script, which needs nothing more. | The permission in the package (every install could run anything); no starting at all. |
| **On Linux a notification asks whether an app may connect** (`LinuxConnectPrompt`) | Every desktop has them, with buttons, and a Flatpak may show them. Only the "Allow" button counts as a yes. The text says what Dockhand may start and where presses go, with the app's own words made harmless. | A window of our own (the deck process has no UI framework; starting the editor for it takes seconds); the portal's notifications (need an installed app, so not from a plain folder). |
| **Screenshots on Linux by Spectacle, else the portal** (`LinuxScreenshot`) | The user's own tool, with its folder, clipboard and editing. | Pressing its shortcuts (they can be changed); taking the picture in Dockhand (Wayland asks each time). |

## Brand

The logo is a **D that is also a knob**, turned to the right, in amber `#F59E0B`. Files in
[docs/brand](docs/brand): the mark (`dockhand-mark.svg`, plus `dockhand-mark-small.svg` with a
simpler pointer for 16–24 px), logo lockups and wordmarks for dark and light backgrounds. Built-in key icons are [Lucide](https://lucide.dev) (ISC licence) and brand logos [Simple Icons](https://simpleicons.org) (CC0, see its disclaimer), both in
`src/Dockhand.Core/Rendering/Icons`. The cartoon key preset uses Fredoka
(SIL Open Font License, `src/Dockhand.Core/Rendering/Fonts`), embedded in the app. The
wordmark is Sora Bold (SIL Open Font License), converted to outlines so no font is needed. The app
icon `src/Dockhand.Host/Assets/dockhand.ico` uses the small mark at 16 and 24 px (that is what the
tray shows) and the full mark from 32 px up.

## Not done yet

- Confirming key releases, knob turns and waking from sleep on the real deck.
- Audio device switching, OBS/Home Assistant integrations.
- A QR code for the phone remote link (copy it from the editor for now).
