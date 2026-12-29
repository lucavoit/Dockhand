# The editor

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="images/editor-dark.png">
  <img alt="The Dockhand editor" src="images/editor-light.png">
</picture>

Left-click the tray icon to open it. It shows your deck with the live pictures: click a control, pick an action, fill in its
settings. A change is saved to `profile.json` and is on the deck within a second.

- **Languages and light mode.** English and German, on the keys too, light or dark. Both follow your system until you
  choose in *Settings > General*.
- **Moving things.** Drag a control onto another to move it; two used ones swap. `Ctrl+C`, `Ctrl+X`, `Ctrl+V` and `Delete`
  work from one page to another, and `Ctrl+Z` and `Ctrl+Y` undo and redo any change. With the keyboard, `Tab` reaches the
  deck and the arrow keys go from control to control.
- **Getting back.** A new page starts with a *Back* key. On a page without any keys, a press on any of them goes back too.
  Deleting a page says first how many keys lead to it.
- **Deck** in the header holds the brightness, the theme and *Try the keys*, where a click presses the control on the
  running deck, also without the hardware.
- **Screensaver** is always the tab beside the pages. It sets what the deck shows while nobody uses it or the PC is
  locked: a picture or GIF over all keys, the time, a text. Keys ignore presses while the PC is locked.
- **The tour** of the first start is behind the *?* at the top right. A starter layout from there becomes a new page, so
  your own pages stay as they are.
- **Which keys do you use?** Every press is counted; the editor shows the count per key and lists those never pressed.

## The shelf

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

## Without the dock

`Ctrl+Alt+D` (changeable) opens a small window with the same keys, buttons and knobs, and a click presses them. So does a
left click on the tray icon while no deck is plugged in. The shortcut or Esc closes it.

*Phone remote* in the settings shows a link for your phone (same Wi-Fi): the deck in the browser, no app to install. It is
off until you turn it on. If another program uses its port, the settings say so. A macro pad or a keyboard with spare keys can press the deck's controls or get
[keys of its own](PROFILE.md#extra-pads).

## Backups and another PC

*Export…* writes a `.dockhand` file with the profile and every picture it uses, and *Import…* reads one. Every change is
also saved as a backup in Dockhand's data folder (`backups`), which keeps the last 30. Choose a folder, for example in
OneDrive, and they go there instead. Exports and backups never contain scripts or secrets.

If `profile.json` is damaged, the editor offers the newest backup that works or a fresh start. The damaged file stays beside
it, with `.damaged` at the end of its name.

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
