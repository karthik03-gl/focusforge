namespace FocusForge.Service.Enforcement;

public sealed class SystemProcessGuard
{
    private static readonly HashSet<string> ProtectedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "csrss.exe", "dwm.exe", "explorer.exe", "fontdrvhost.exe", "lsass.exe",
        "services.exe", "sihost.exe", "smss.exe", "svchost.exe", "system",
        "taskhostw.exe", "wininit.exe", "winlogon.exe"
    };

    public bool IsProtected(string executablePath)
    {
        var fullPath = Path.GetFullPath(executablePath);
        var windowsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(windowsDirectory, StringComparison.OrdinalIgnoreCase)
            || ProtectedFileNames.Contains(Path.GetFileName(fullPath));
    }
}

