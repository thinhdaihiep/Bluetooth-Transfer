using System.Runtime.InteropServices;
using System.IO;

namespace BluetoothTransfer;

internal static class ShellIntegration
{
    public static void EnsureShortcuts()
    {
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            throw new InvalidOperationException("The running application path could not be located.");
        }

        var resolvedExecutablePath = executablePath;

        EnsureShortcut(
            Environment.GetFolderPath(Environment.SpecialFolder.SendTo),
            "Bluetooth Transfer.lnk",
            resolvedExecutablePath);
        EnsureShortcut(
            Environment.GetFolderPath(Environment.SpecialFolder.Startup),
            "Bluetooth Transfer.lnk",
            resolvedExecutablePath);
    }

    private static void EnsureShortcut(string folder, string fileName, string executablePath)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new InvalidOperationException($"Windows did not return a folder path for {fileName}.");
        }

        Directory.CreateDirectory(folder);
        var shortcutPath = Path.Combine(folder, fileName);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("Could not create the Windows shortcut service.");
        dynamic? shortcut = null;

        try
        {
            shortcut = shell.CreateShortcut(shortcutPath);
            var currentTarget = (string?)shortcut.TargetPath;
            if (File.Exists(shortcutPath) && PathsEqual(currentTarget, executablePath))
            {
                return;
            }

            shortcut.TargetPath = executablePath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory;
            shortcut.Description = "Bluetooth Transfer";
            shortcut.Save();
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject((object)shortcut))
            {
                Marshal.FinalReleaseComObject((object)shortcut);
            }

            if (Marshal.IsComObject((object)shell))
            {
                Marshal.FinalReleaseComObject((object)shell);
            }
        }
    }

    private static bool PathsEqual(string? first, string second) =>
        !string.IsNullOrWhiteSpace(first) &&
        string.Equals(
            Path.GetFullPath(first),
            Path.GetFullPath(second),
            StringComparison.OrdinalIgnoreCase);
}
