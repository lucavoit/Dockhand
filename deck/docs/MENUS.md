# Menus

![Project lists, a dial, and a now playing menu](images/knob-popups.png)

**Menus** open on the PC's screen. Any key, button or knob opens one with `"menu": "<name>"`; one knob
then turns and chooses, and does its normal job again once the menu is closed.

- Press the menu's knob to choose. `seconds` after the last turn the choice is taken as well;
  without a turn the menu only closes. With `"seconds": 0` only a press chooses, which is safer for
  menus with scripts. Pressing the same key again closes without choosing.
- `knob` is the knob that turns: 0 left, 1 big (default), 2 right. `look` is `list`, `dial` or `ring` (see [The ring](#the-ring)).
- `show` is `own` (default: your `entries`), `toggl` (projects), `media` (right for the next song,
  left for the previous one), `capture` (screenshot, GIF, MP4, window, screen, read text, your ShareNot workflows),
  `latestCapture` (edit, copy or pin the newest capture, read its text, show its folder), `pages` (go to any page of the deck), `keys` (the keys of the page in `source`, in their order)
  or `glance` (only shows things, see [Glance](GLANCE.md#glance)). `items` sorts, renames (`label`)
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

In the editor, menus live on the shelf's *Menus* tab (see [The editor's shelf](EDITOR.md#the-shelf)).

## The ring

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/ring-editor-dark.png">
  <img alt="The menu Code in the editor, as a ring with the Git fan open" src="images/ring-editor-light.png">
</picture>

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
