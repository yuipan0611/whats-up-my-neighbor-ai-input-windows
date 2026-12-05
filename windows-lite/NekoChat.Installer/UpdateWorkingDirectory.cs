using System.IO;

namespace NekoChat.Installer;

internal static class UpdateWorkingDirectory
{
    // Windows refuses to rename a folder that is any process's current directory. The app starts
    // this installer through ShellExecute, so the installer inherits the app's current directory:
    // the install folder whenever the app was opened from its shortcut or relaunched by an earlier
    // update. Leaving it first lets the install folder be moved aside for the new version.
    internal static void LeaveInstallFolder() => Directory.SetCurrentDirectory(Environment.SystemDirectory);
}
