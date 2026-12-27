namespace Dockhand.Tests;

internal static class TempFolder
{
    /// <summary>
    /// Deletes a folder that a deck was using. A key picture that was being drawn when the deck stopped can still
    /// be on its way to the frame cache, so a file may appear while the folder is being emptied: then try again.
    /// </summary>
    public static void Delete(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(50);
            }
        }
    }
}
