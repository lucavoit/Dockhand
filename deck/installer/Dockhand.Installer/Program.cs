using InstallKit;

// One definition for every engine in the project file: the MSI (WixSharp), .deb and .rpm (Nfpm),
// AppImage and Flatpak (PupNet). Only what differs between the systems is in Windows and Linux.
return InstallerHost.Run(args, plan =>
    plan.App(AppBuilder.Create("Dockhand")
        .WithPublisher("Otterwerk", "madebyotters@gmail.com") // Linux packages must name a contact
        .WithDescription("Keys and menus for what you do all day: on a stream deck, your screen or a macro pad.")
        .WithAppId("io.github.otterwerk.Dockhand")            // for Flatpak; never change this
        .WithMainExecutable("Dockhand")                      // .exe is added on Windows
        .WithIcon("icon.png")
        .Content(c => c.Payload("Dockhand.Host"))
        .Windows(w => w
            .WithUpgradeCode("6a4f2d1e-8c3b-4e7a-9f15-2b6d0c8e4a73") // never change this
            // Windows would look for programs that hold the exe and end them itself. RunningApp has closed them by then.
            .Settings(s => s.Property("MSIRESTARTMANAGERCONTROL", "Disable"))
            .Appearance(a => a.Modern().AccentColor("#38BDF8"))
            .Lifecycle(l => l
                // The deck runs in the background and holds its exe: end it before files change.
                .OnLoad(RunningApp.Close)
                .CloseApplication("Dockhand.exe", true, 5)
                // Logon task for all users (needs the elevated part of the install).
                .RunAfterInstall("Dockhand.exe", "autostart enable --all-users")
                // Start it now, as the installing user, so nobody has to log off first.
                .RunAfterInstall("Dockhand.exe", "start", c => { c.Elevated = false; c.CheckExitCode = false; })
                .RunBeforeUninstall("Dockhand.exe", "autostart disable", c => c.CheckExitCode = false)))
        .Linux(l => l
            .WithCategory("Utility")
            // The deck talks to the controller over hidraw and to other apps over the network.
            .WithFlatpakPermission("--device=all")
            .WithFlatpakPermission("--share=network")
            // The tray icon, and hearing about the lock screen and waking up.
            .WithFlatpakPermission("--talk-name=org.kde.StatusNotifierWatcher")
            .WithFlatpakPermission("--talk-name=org.freedesktop.ScreenSaver")
            .WithFlatpakPermission("--talk-name=org.gnome.ScreenSaver")
            .WithFlatpakPermission("--system-talk-name=org.freedesktop.login1")
            .WithFlatpakPermission("--socket=pulseaudio") // volume and mute, with PipeWire too
            .WithFlatpakPermission("--talk-name=org.kde.plasmashell") // its volume bar
            .WithFlatpakPermission("--talk-name=org.mpris.MediaPlayer2.*") // what is playing, and the media keys
            .WithFlatpakPermission("--talk-name=org.freedesktop.secrets") // tokens and passwords
            .WithFlatpakPermission("--talk-name=org.kde.Spectacle") // screenshots
            .WithFlatpakPermission("--talk-name=org.freedesktop.Notifications") // asking whether an app may connect
            // Menus, the ring and the on-screen deck: KDE says which program is in front and where the mouse is, and has the shortcuts.
            .WithFlatpakPermission("--talk-name=org.kde.KWin")
            .WithFlatpakPermission("--talk-name=org.kde.kglobalaccel")
            .WithFlatpakPermission("--filesystem=~/.config/autostart:create")))); // for "autostart enable"
