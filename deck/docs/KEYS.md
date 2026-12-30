# What keys can do

Every key, button and knob has one action to begin with. This page has the ways to give a key more. The settings of each
action are in [PROFILE.md](PROFILE.md#actions).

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

![A carousel key in three looks, with the dots at the bottom showing the position](images/carousel.png)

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

![Dockmar on the key, and the key calling for a train, a break, a timer, rain and water](images/right-now.png)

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

`ride`, `in`, `break` and `rain` need [Feierabend](https://github.com/otterwerk/feierabend) running. A press less than
0.4 s after the key changed counts for what it showed before.

While nothing needs you, the key shows the time, the song, or Dockmar (`heli` in the settings). He is the otter who
lives in Dockhand, on a pier. He breathes, blinks, looks over when you press another key, and walks behind the keys of his
row every few minutes. From five in the afternoon he has his lantern with him. When something comes up he looks in from
below. With Feierabend running he cheers when you reach your goal and dresses for your days off. He needs nothing from you. A key is only drawn again when he moved, and nothing is
drawn while the deck sleeps, is locked or shows the screensaver.

### The way home

Set where you get on and off once, on a *Way home* or *Right now* key. It is kept in `shared.home` and has the settings
of the *Train and bus* card. With Feierabend running, it picks the first ride you can reach after your workday ends;
without, simply the next one.

### Together with Feierabend

*Settings > Integrations* has three switches for what the two apps share: Helpmut
tells when your workday ends, Dockmar brings your ride home, and the two visit each other. Helpmut comes to Dockmar's key
when it is time to go home and when you clocked out. Dockmar goes to Helpmut's meadow while Feierabend's window is in front:
in your break, shortly before you have to leave, and for the reward at the end of the day. Feierabend shows the same three, and changing one there
changes it here. While the other app isn't running they are gray, nothing is shared, and your choices stay.
The messages are described in [CONNECT.md](CONNECT.md#together-with-feierabend).

## Key groups

Neighbouring display keys can show **one bigger picture** together while every key keeps its own
action. Select a key in the editor and, under *Merge with neighbours*, pick a size that starts at it: 2 wide,
3 wide, 2 tall, 2 × 2 or all six. A group is always a rectangle.

![Key groups: clock, PC stats, now playing and text across keys](images/groups.png)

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
