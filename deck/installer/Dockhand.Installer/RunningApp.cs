using System;
using System.ComponentModel;
using System.Diagnostics;
using InstallKit;

/// <summary>Runs on the user's computer as part of the installer.</summary>
public static class RunningApp
{
    /// <summary>
    /// Ends Dockhand (the deck and an open editor) and waits until it is gone, before Windows looks at any file.
    /// CloseApplication alone comes too late: when the app was still running, replacing its exe needed a restart.
    /// </summary>
    public static void Close(InstallEvent install)
    {
        foreach (var app in Process.GetProcessesByName("Dockhand"))
        {
            try
            {
                // Asking it to close doesn't work, because the installer runs outside the user's desktop.
                // The profile is written at once with every change, so ending it loses nothing.
                app.Kill();
                app.WaitForExit(5000);
                install.Log("Dockhand did stop: " + app.HasExited);
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // Already gone, or it runs for another user. CloseApplication tries that one as administrator.
                install.Log("Dockhand was not ended: " + e.Message);
            }
        }
    }
}
