# Install Dockhand

Every [release](https://github.com/otterwerk/dockhand/releases) has an installer for Windows and four packages for Linux.

## With a deck

Dockhand also works without one. It can drive the Ajazz AKP03 family: six display keys, three buttons and three knobs. It
runs on a real AKP03E rev. 2 (`0300:3002`); the others in [the device table](DEVICE.md#transport-and-identity) should work
but are untested. Quit the maker's software (Stream Dock) first, because only one program can use the deck at a time. On
Linux you allow the deck once, see [below](#linux).

## Windows

Open `Dockhand-x.y.z-x64.msi`. A deck lights up at the end, and Dockhand starts by itself when you sign in; the settings
have a switch for that. The first start opens the editor with a short tour. Removing Dockhand keeps your profile.

## New versions

When there is a newer version, the editor shows it beside the status and the tray menu has an entry for it. One click
gets it, checks it against the checksums of the release and installs it, then the editor opens again with a short list
of what is new. As a Flatpak you copy one command instead, which installs it and starts Dockhand again. A .deb or .rpm
opens in your system's software app.
Your profile stays as it is.

If you download a newer Flatpak yourself, install it in a terminal with `flatpak install --user ./Dockhand-x.y.z-x86_64.flatpak`.
Opening the file in Bazaar, the store on Bazzite, only says that Dockhand is already installed. If you installed it with
the store the first time, use `--system` instead of `--user`.

Dockhand asks GitHub once a day which version is the newest. The settings can turn that off, and then it only looks when
you press *Look now*.

## Linux

The deck itself (device, profile, keys, knobs, Connect, remote, Toggl and the other web actions) runs on Linux;
so do key presses, typing and mouse events in other windows, volume and mute, now playing, media keys, menus, the ring
at the pointer, the on-screen deck, pages that follow the program in front (see below for which desktops), PC stats,
passwords and tokens, and screenshots. The editor is the same.
The table below comes from tries in GNOME 50 and KDE 5.27 without a deck, so expect rough edges with a real one.

What still needs Windows: ShareNot (GIFs, videos, its menu) and PowerShell scripts. In the
Flatpak, keys can't start programs until you allow it (step 4 below); closing them works on KDE without that. The AppImage, .deb and .rpm have no such limit.

Which package: **Flatpak** on Bazzite and other immutable systems (`flatpak install --user ./Dockhand-x.y.z-x86_64.flatpak`),
**AppImage** if you want one file without installing, **.deb** for Debian and Ubuntu, **.rpm** for Fedora and openSUSE.

1. If you have a deck: let your user open it, once. `Dockhand udev` prints the rule, so for the Flatpak that is
   `flatpak run io.github.otterwerk.Dockhand udev | sudo tee /etc/udev/rules.d/70-dockhand.rules && sudo udevadm control --reload && sudo udevadm trigger`,
   then plug the deck in again. Without it the editor, the tray menu, the log, `Dockhand detect` and `Dockhand ctl status` say so and show the command for your copy.
   The deck lights up by itself once the rule works; there is no need to restart Dockhand.
2. Start it: `flatpak run io.github.otterwerk.Dockhand` (Flatpak), the AppImage file, or `dockhand` (packages).
   The tray icon has the same menu as on Windows (KDE shows it by itself, GNOME needs its AppIndicator extension, and a click there always opens the menu).
   Starting Dockhand again from the application menu opens the editor. After an update that start also ends the old
   version, which a Flatpak or an AppImage leaves running, and the new one takes its place.
3. Autostart at login: the switch *Start Dockhand when I sign in* in the settings does it, or
   `Dockhand autostart enable` writes `~/.config/autostart/dockhand.desktop`
   (`flatpak run io.github.otterwerk.Dockhand autostart enable` for the Flatpak).
4. Flatpak only, if keys should start programs or connected apps:
   `flatpak override --user --talk-name=org.freedesktop.Flatpak io.github.otterwerk.Dockhand`, then start Dockhand again.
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
shortcuts, and may create the autostart entry.

## If the pictures look wrong

1. `Dockhand detect` prints the deck's USB id and which model it was matched to.
2. `Dockhand test` numbers the six keys and prints every press, release and knob turn with a
   timestamp. Check that each number is upright with "▲ top" at the top, that the numbers run
   left to right, top to bottom, and whether releases (`Up`) show up at all.
3. If anything is off, fix the model's entry in `src/Dockhand.Device/DeviceModel.cs`
   (image size, rotation, mirroring) or pin a model with `"model": "<id>"` in the profile.
