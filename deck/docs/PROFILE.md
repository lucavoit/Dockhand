# The profile file, all actions, the command line

You don't need this page to use Dockhand, because the editor sets all of it. It is here for writing the file by hand.

## The file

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
`true` and 8766) is the local interface for other apps, see [Connecting other apps](CONNECT.md).

## Extra pads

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

## Pages and pictures

A key can show another action's picture than the one it does when pressed: `"display": { "action": "info.clock" }` next to its `action`. `"display": { "action": "" }` means the action's own picture even if an app gave it a default one.

A page can belong to programs: `"code": { "apps": ["Code.exe", "devenv"], "keys": [ … ] }`. The deck
shows it when one of them comes to the front and goes back when you leave it. In the editor:
click the arrow on the page (or right-click it), *Show for apps…*. The same menu renames, deletes and sets the home page.

A page can have an `icon` (built-in or an image file) and a `color`: `"media": { "icon": "music", "color": "#4ade80" }`,
or *Icon and color…* in the same menu. They show on the page's tab, in the *Pages* menu and on `deck.page`
keys that lead there and have no icon of their own.

More of its fields are described where they belong: [menus](MENUS.md), [themes and looks](LOOKS.md),
[double presses, carousels and groups](KEYS.md), [Glance and water](GLANCE.md).

## Actions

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
| `deck.carousel` | key | Its entries are in `carousel` (see [Carousel keys](KEYS.md#carousel-keys)). |
| `deck.now` | key | `quiet` (heli, clock, song), `order` (what may speak up, the topmost first; `-` in front = off), `lockPc`. See [The right now key](KEYS.md#the-right-now-key). |
| `deck.toggle` | key/button | `on`, `off` (each `{ action, settings }`), `onLabel`, `offLabel`, `onIcon`, `offIcon` |
| `info.clock` | key | `format`, `dateFormat` |
| `info.stats` | key | `metric` (cpu, ram, gpu, temperature, disk, download, upload), `display` (ring, graph), `drive`, `interval`, `label`, `color`. Press opens Task Manager. |
| `info.timer` | key/knob | `mode` (stopwatch, countdown), `minutes`, `seconds`, `label`, `sound`. Press starts/pauses, double or long press resets; turning a knob sets the countdown. |
| `info.departure` | key | The next train or bus of a route that you can still reach: line, time, minutes left, delay. The key gets an amber frame when it is time to go. Settings as for the *Train and bus* card in [Glance](GLANCE.md#glance), plus `label` and `color`. A press opens the menu *Glance*. |
| `info.home` | key | The ride home that fits the end of your workday, and when to leave for it. The route is in `shared.home`; see [The way home](KEYS.md#the-way-home). A press opens the menu *Glance*. |
| `info.weather` | key | One thing about the weather of a place. `show`: `now`, `rain` (the next 6 hours), `today`, `tomorrow`, `in 2 days`, `wind`, `uv`, `humidity`, `sun` (sunrise and sunset). `now` and `rain` get an amber frame when rain is likely within the hour. Other settings as for the *Weather* card in [Glance](GLANCE.md#glance), plus `label` and `color`. A press opens the menu *Glance*. |
| `water.drink` | key | `press`: `add` a glass (`amount` in ml for a bottle, 0 = your glass), `undo` the last one, or `snooze` reminders for 15 minutes. `show`: `glass` (fills up), `next` (the next drink), `day` (by the hour), `week`, `streak`. Only `next` gets an amber frame when a glass is due. Plus `label`, `color` and the [shared settings](GLANCE.md#water). |
| `water.reminders` | key | Turns the reminders on or off; the frame is red while they are off. `label`. |
| `ai.usage` | key | `provider` (claude, copilot), `claudeMetric`, `claudeLimit`, `style`, `theme`: same as the old plugin. Copilot uses `Dockhand copilot-login`, else the old plugin's sign-in (copied to Credential Manager the first time it works), else other Copilot clients or `gh`. If none works, the key says *Sign in*: press it and a window shows the code and opens GitHub. |
| `toggl.timer` | key | `showToday`, `showDescription`, `syncMinutes` (default 5, 0 = only at start and on presses). The running timer, ticking every second: project, description, today's total. Press stops it, or resumes the last entry. Replaces Toggl's mini timer window. |
| `toggl.knob` | knob | Turn or press to open the project popup, turn to pick, press to start (or "Stop timer"). It uses the look and projects of the profile's first `toggl` menu, if there is one. Where no popup can be shown, turning picks on the Toggl timer key instead. |
| `toggl.switch` | key | `projectId` (empty = stop key), `workspaceId`, `projectName`, `projectColor`, `description`, `label`, `icon`. In the editor, pick the project from a dropdown; it fills in the first four. |

![Looks of the now playing key](images/now-playing.png)

![Usage key styles and themes](images/ai-usage.png)

## Command line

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
