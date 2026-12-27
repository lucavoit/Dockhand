using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Dockhand.Core.Remote;

/// <summary>
/// Opens both ends of the control pipe for the current user only. PipeOptions.CurrentUserOnly
/// would do, except on Windows it compares the token's default owner: that is the Administrators
/// group in an administrator terminal and the user everywhere else, so the two could not talk.
/// Here the pipe always belongs to the user account itself.
/// </summary>
public static class DeckPipe
{
    public static NamedPipeServerStream CreateServer(string name) =>
        OperatingSystem.IsWindows()
            ? CreateWindowsServer(name)
            : new NamedPipeServerStream(OnUnix(name), PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    /// <summary>A pipe is a file there. .NET would put it in /tmp, which two starts of a Flatpak don't share.</summary>
    private static string OnUnix(string name) => Linux.LinuxRuntimeFolder.Path is { } folder ? Path.Combine(folder, name) : name;

    /// <summary>Connects, and refuses a pipe that another account created under our name.</summary>
    public static async Task<NamedPipeClientStream> ConnectAsync(string name, int timeoutMs, CancellationToken ct = default)
    {
        var pipe = new NamedPipeClientStream(".", OperatingSystem.IsWindows() ? name : OnUnix(name), PipeDirection.InOut,
            OperatingSystem.IsWindows() ? PipeOptions.Asynchronous : PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(timeoutMs, ct);
            if (OperatingSystem.IsWindows() && !BelongsToUser(pipe))
                throw new UnauthorizedAccessException("The control pipe belongs to another user.");
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private static NamedPipeServerStream CreateWindowsServer(string name)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.SetOwner(identity.User!);
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
    }

    [SupportedOSPlatform("windows")]
    internal static bool BelongsToUser(PipeStream pipe)
    {
        using var identity = WindowsIdentity.GetCurrent();
        return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && owner == identity.User;
    }
}
