<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="deck/docs/brand/dockhand-logo-dark.svg">
    <img alt="Dockhand" src="deck/docs/brand/dockhand-logo-light.svg" height="72">
  </picture>
</p>

# Dockhand

<img align="right" alt="Helpmut, a pixel otter with a red scarf, waves" src="deck/docs/images/helpmut.gif" height="116">

A small Windows app that runs an Ajazz Stream Dock (AKP03 family: six display keys, three buttons,
three knobs) without the official software. One process, no plugin runtime, no browser engine.

**Helpmut**, Heli for short, is an otter who visits one of the keys. He waits there until something needs you,
such as your train or a break. His home is the meadow in [Feierabend](https://github.com/lucavoit/feierabend), a small
work time tracker. With both running, Dockhand knows when your workday ends and finds your ride home.

> **For research purposes only.** This is a personal, unofficial project. It is not affiliated with,
> endorsed by or supported by Ajazz, Mirabox, Elgato, GitHub, Anthropic or Toggl. Device protocol
> details come from public open-source projects. Some features use undocumented, unofficial
> endpoints that may change or break at any time. Use at your own risk; no warranty of any kind.

![The Dockhand editor](deck/docs/images/editor-now.png)

## Feature tour

### Keys that are ready when you are
The last picture of every key is cached on disk and sent to the deck as soon as it opens, before any
action loads. Start at logon, wake from sleep, replug the cable: the keys are back at once. Actions
that need a service (a login, a sync, a helper process) get it started first, in order, and restarted
if it crashes. Until it's up, the key shows a placeholder instead of a dead square.

![A deck with usage gauges, a timer, a clock and page keys](deck/docs/images/deck.png)

### Editor made for dragging
Drag a tile from the shelf onto a key: the top of the key sets its picture, the bottom sets what a
press does, the middle sets both. Move, swap, copy and paste keys, undo and redo everything, record
a shortcut by pressing it. The first start walks you through it, with or without a dock plugged in. Settings are kept short:
each screen asks only what you need and keeps the rest one click away.

### One picture across several keys
Merge neighbouring keys into one big display (a clock over three keys, a CPU/RAM/GPU row, a cover
image over six) while every key keeps its own action. Built-in layouts keep every digit and word
inside a single key, so nothing is cut by the gaps.

![Clock, PC stats, now playing and text spread over groups of keys](deck/docs/images/groups.png)

### Knob menus
Press a key or knob and a menu opens on the keys: turn a knob to choose, press (or wait) to pick.
Ready-made ones switch Toggl projects and skip songs; you can build your own for anything.

![Project lists, a dial, and a now-playing menu](deck/docs/images/knob-popups.png)

### Menus at the mouse pointer
A menu can also open as a ring around the pointer. Hold the middle mouse button, move toward an action
and let go. The ring changes with the program in front: run and Git in VS Code, tabs in the browser,
volume and next song in the music player. Any menu can have its own shortcut or mouse button, holds any
action a key can do, and an entry can fan out into more.

![The rings for everywhere, VS Code, a browser and music, three of them with a fan open](deck/docs/images/ring.png)

### Keys that react
Keys change with what happens: muted turns a red frame on, a running timer closes a line around
its key, a hot CPU shifts colour, a finished countdown turns red. Two looks can take turns by time of
day or with Windows' light and dark mode, and the music keys can borrow their colours from the
album cover. Each of these can be turned off, and with all of them off keys draw as before.

![The same keys in four looks: plain, day, night and album colours](deck/docs/images/visuals.png)

### Themes
Pick a look and see it on your own keys before you switch: Modern, Glass, Cartoon, or your own.
A theme sets colours by role (background, text, accents, active, warning), a font and a day and
night version, for the whole deck or just one page. Make one from a picture, a Base16 scheme or a
Winamp skin, and share it as a small file that holds looks only.

### Holiday themes
Halloween, Christmas, New Year and Easter: one moving picture behind all keys, and each key reacts
when you press it (a ghost looks out, the snow falls off, a firework goes off, a chick hatches). They
switch on by themselves around the date and hand back to your theme afterwards. Off until you turn
them on.

![Halloween, Christmas, New Year and Easter on the same six keys](deck/docs/images/holidays.png)

### Carousel keys
One key can show several things in turn: the timer, the song, the next train. A press runs the one
on show, and a countdown that ends or a warning comes to the front by itself. A group of keys can
take turns showing several pictures as well.

![A carousel key in three looks, with the dots at the bottom showing the position](deck/docs/images/carousel.png)

### Glance
A menu that only shows things: turn the knob through cards for the next train or bus, your Toggl
day, PC load, AI usage and a countdown to your holiday. Departures come from Transitous, a free
timetable service with many countries, so a key can say when to leave for the next ride and flag
a cancelled one.

![Glance with all cards, one route in full, and a departure key](deck/docs/images/glance.png)

### Weather and water
Weather keys show one thing each: now, the next six hours of rain, today, tomorrow, wind, UV,
sunrise and sunset. The rain key gets an amber frame when rain is likely within the hour. Forecasts
come from meteoblue (a free key) and every key for a place shares one answer.

![Six weather keys and the weather card in Glance](deck/docs/images/weather.png)

Water keys log a glass with one press. No fixed timer: the day's goal is spread over your hours, and
a reminder is just an amber frame on the next-drink key, with no sound and no window. Keys show the
level of the glass, the day, the last seven days and your streak, and Glance has a water card. The log
stays on your PC.

![Six water keys and the water card in Glance](deck/docs/images/water.png)

### Double press, long press
Every key, button and knob can do one thing on a press, another on a double press and a third on
a hold. Keys that have more than one are marked, so you can see it on the deck.

### Screenshots and recordings
Snip, window or screen shots from a key, and GIF or MP4 recording through
[ShareNot](https://github.com/Cosebdd/ShareNot): press once to start, the key turns red and counts,
press again to stop. A key can show your latest capture and open a menu to edit, copy, pin or read
the text in it.

### Pages menu
A knob or key opens a menu of your pages, each with its own icon and colour. Turn to choose, press
to go there.

### Light on the PC
Measured on GitHub's Windows runner with a simulated deck: about 70 MB of memory, 0.1% processor
while idle, about 30 ms from a press to the first reaction. CI runs the same load test on every
change and fails when a limit is passed.

### Now playing
Title, cover, progress ring, vinyl, ticker, bars and more, in three key styles (modern, glass,
cartoon). Works with Spotify and other players that report to Windows.

![Ten looks for the now-playing key in three styles](deck/docs/images/now-playing.png)

### Usage and time tracking at a glance
Claude Code and GitHub Copilot usage as ring, bar, big number, battery or segments, in five colour
themes. A Toggl timer key that ticks every second and replaces the mini timer window, plus a knob
that picks the project. Stopwatch and countdown keys, PC stats (CPU, RAM, GPU, temperature, disk,
network), a clock.

![Usage key styles and themes](deck/docs/images/ai-usage.png)

### Screensaver and sleep
A picture or GIF spread over all keys like a wallpaper, with an optional clock. It starts after
idle time or when Windows locks (keys ignore presses while locked), and unlocking brings everything
back immediately.

### Make it yours
Three key styles (modern, glass, cartoon), your own font, text colour and size, background and icon
size, set for the whole deck or per key. Lucide icons, brand logos, GIFs and your own pictures.

### Works without the dock, too
`Ctrl+Alt+D` or the tray icon opens the deck on screen, driven by mouse or keyboard. Open the
phone remote and use the same keys from a browser on your Wi-Fi. A macro pad or keyboard with
spare keys can drive the deck's controls, or get its own pages.

### Other apps can add keys
A small local HTTP interface lets any program offer keys and menus to Dockhand, with a one-time
OK dialog per app. There is a C# connector and a PowerShell example.

### Safe by design
Tokens live in Windows Credential Manager. HTTP clients only talk to hosts on an allowlist. The
deck is controlled through a named pipe only your user can open. The phone remote is the only network
port and is off by default. Exports and backups never contain scripts or secrets. CI scans the
NuGet packages for known vulnerabilities.

### And more
Hotkeys, text typing, launching apps and websites, PowerShell scripts, mouse actions,
mute toggles, multi-step actions, page switching that follows the active app, export/import and
automatic backups, per-key press statistics, a tray icon with page switching, and an MSI installer.

## Where to read on

- [`deck/README.md`](deck/README.md): all actions and settings, profile format, CLI, how to add an
  action, and the table of design choices
- [`deck/docs/DESIGN.md`](deck/docs/DESIGN.md): architecture and reasoning
- [`deck/docs/CONNECT.md`](deck/docs/CONNECT.md): connecting other apps
