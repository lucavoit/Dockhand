<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="deck/docs/brand/dockhand-logo-dark.svg">
    <img alt="Dockhand" src="deck/docs/brand/dockhand-logo-light.svg" height="72">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/otterwerk"><picture>
    <source media="(prefers-color-scheme: dark)" srcset="deck/docs/brand/otterwerk-dark.svg">
    <img alt="Otterwerk's sleeping otter" src="deck/docs/brand/otterwerk-light.svg" height="36">
  </picture></a>
  <br>
  An <a href="https://github.com/otterwerk">Otterwerk</a> app. Made by otters, with love.
</p>

# Dockhand

<img align="right" alt="Helpmut, a pixel otter with a red scarf, waves" src="deck/docs/images/helpmut.gif" height="116">

Dockhand puts the things you do all day on a few keys: your next train, the timer, the music, shortcuts, menus. The keys
can be on a small stream deck, on your screen, on your phone or on a macro pad. It is one small app for Windows and
Linux, in English and German.

**Helpmut**, Heli for short, is an otter who visits one of the keys. He waits there until something needs you,
such as your train or a break. His home is the meadow in [Feierabend](https://github.com/otterwerk/feierabend), a small
work time tracker. With both running, Dockhand knows when your workday ends and finds your ride home.

> **For research purposes only.** This is a personal, unofficial project. It is not affiliated with,
> endorsed by or supported by Ajazz, Mirabox, Elgato, GitHub, Anthropic or Toggl. Device protocol
> details come from public open-source projects. Some features use undocumented, unofficial
> endpoints that may change or break at any time. Use at your own risk; no warranty of any kind.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="deck/docs/images/editor-dark.png">
  <img alt="The Dockhand editor: the deck with its keys, the actions below, and the settings of the chosen key" src="deck/docs/images/editor-light.png">
</picture>

## Install it

Get the newest version from the [releases](https://github.com/otterwerk/dockhand/releases): the `.msi` for Windows, or a Flatpak,
AppImage, `.deb` or `.rpm` for Linux.

[How to install it](deck/docs/INSTALL.md) has the steps, and what works on which Linux desktop. Dockhand tells you when there
is a newer version and can install it.

You don't need a deck: `Ctrl+Alt+D` opens the keys on your screen. If you have one, see
[which decks work](deck/docs/INSTALL.md#with-a-deck).

## What it does

**You set it up by dragging.** Drop an action on a key: the top sets its picture, the bottom what a press does, the middle
both. Every change shows within a second and can be undone. A short tour helps with the first keys.
[The editor](deck/docs/EDITOR.md)

**It works where you are.** The same keys open on your screen with `Ctrl+Alt+D` and on your phone, and a macro pad gets
its own. [Without the dock](deck/docs/EDITOR.md#without-the-dock)

**A deck lights up at once.** The last picture of every key is saved and sent as soon as the deck opens: at sign-in, after
sleep, and when you plug the cable back in.

### One key for whatever needs you

The *Right now* key shows your ride home, a break, a timer that ended, rain or your next glass of water when it is time for
it, and a press deals with it. The rest of the time Heli is there. [The right now key](deck/docs/KEYS.md#the-right-now-key)

![Heli on the key, and the key calling for a train, a break, a timer, rain and water](deck/docs/images/right-now.png)

### More from six keys

A key can do one thing on a press, another on a double press and a third when you hold it. A carousel key takes turns
showing up to eight actions. Neighbouring keys can share one big picture while each keeps its own action.
[What keys can do](deck/docs/KEYS.md)

![Clock, PC stats, now playing and text spread over groups of keys](deck/docs/images/groups.png)

### Menus on the screen

A key opens a menu and a knob chooses: Toggl projects, songs, screenshots, your pages, or a list of your own. A menu can also
open as a ring around the mouse pointer, and it changes with the program in front. [Menus](deck/docs/MENUS.md)

![The rings for everywhere, VS Code, a browser and music, three of them with a fan open](deck/docs/images/ring.png)

### Trains, weather and water

Keys for the next train or bus and when to leave for it, for the weather, and for how much you drank. *Glance* shows them
all on the screen, with your Toggl day, the PC and a countdown. [Glance](deck/docs/GLANCE.md)

![Glance with all cards, one route in full, and a departure key](deck/docs/images/glance.png)

### Looks

Pick a theme on your own keys, or make one from a picture. Keys change with what happens, such as a red frame while you are
muted. Halloween, Christmas, New Year and Easter have moving themes that come and go by date. [How keys look](deck/docs/LOOKS.md)

![Halloween, Christmas, New Year and Easter on the same six keys](deck/docs/images/holidays.png)

### And the everyday things

- Shortcuts, typing text, opening programs and websites, scripts, mouse clicks, several steps with one press
- Volume, mute, now playing, screenshots, and recordings with [ShareNot](https://github.com/Cosebdd/ShareNot)
- Clock, timers, PC load, Toggl, and what you used of Claude Code and GitHub Copilot
- Pages that follow the program in front, and a screensaver for the keys
- Keys from [other apps](deck/docs/CONNECT.md), each after you allowed it once

[All actions and their settings](deck/docs/PROFILE.md#actions)

## Light and careful

On GitHub's Windows machines, Dockhand takes about 70 MB of memory and 0.1% of the processor while nothing happens, and
answers a press in about 30 ms. The [load test](deck/docs/DEVELOPING.md#load-test) checks that on every change.

There are no plugins, so only the code in this repository runs. Tokens and passwords are kept in Windows Credential Manager
or your Linux desktop's password store. Each service may only talk to the hosts on its own list. The phone remote is the only
thing open to your network, and it is off until you turn it on.

## Read on

| Page | What is in it |
|---|---|
| [Install](deck/docs/INSTALL.md) | Windows, Linux, new versions |
| [Editor](deck/docs/EDITOR.md) | the shelf, on screen and phone, backups, turning integrations off |
| [Keys](deck/docs/KEYS.md) | double press, carousel, right now, the way home, groups |
| [Menus](deck/docs/MENUS.md) | knob menus and the ring |
| [Glance](deck/docs/GLANCE.md) | trains, weather, water |
| [Looks](deck/docs/LOOKS.md) | themes, holidays, moving keys, icons |
| [Profile](deck/docs/PROFILE.md) | the file behind it, all actions, the command line |
| [Connect](deck/docs/CONNECT.md) | add keys from your own app |
| [Developing](deck/docs/DEVELOPING.md) | build, test, release, add an action |
| [How it works](deck/docs/DESIGN.md) | the parts, [the device protocol](deck/docs/DEVICE.md), [design choices](deck/docs/DECISIONS.md) |
