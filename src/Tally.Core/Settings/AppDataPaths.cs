namespace Tally.Core.Settings;

/// <summary>
/// Resolves per-user Tally storage directories across Windows (%LocalAppData%\Tally),
/// macOS (~/Library/Application Support/Tally), and Linux ($XDG_DATA_HOME/Tally or ~/.local/share/Tally).
/// </summary>
public static class AppDataPaths
{
    public static string GetTallyDataDirectory()
    {
        if (OperatingSystem.IsLinux() &&
            Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { } xdg && Path.IsPathFullyQualified(xdg))
        {
            return Path.Combine(xdg, "Tally");
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            if (OperatingSystem.IsMacOS())
            {
                return Path.Combine(home, "Library", "Application Support", "Tally");
            }
            if (OperatingSystem.IsLinux())
            {
                return Path.Combine(home, ".local", "share", "Tally");
            }
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);
        return Path.Combine(string.IsNullOrWhiteSpace(localAppData) ? Path.GetTempPath() : localAppData, "Tally");
    }
}
