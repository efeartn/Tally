namespace Tally.Core.Settings;

/// <summary>
/// Resolves per-user Tally storage directories across Windows (%LocalAppData%\Tally),
/// macOS (~/Library/Application Support/Tally), and Linux ($XDG_DATA_HOME/Tally or ~/.local/share/Tally).
/// </summary>
public static class AppDataPaths
{
    public static string GetTallyDataDirectory()
    {
        string? localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            string? home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(home))
            {
                localAppData = OperatingSystem.IsMacOS()
                    ? Path.Combine(home, "Library", "Application Support")
                    : OperatingSystem.IsLinux()
                        ? Path.Combine(home, ".local", "share")
                        : Path.GetTempPath();
            }
            else
            {
                localAppData = Path.GetTempPath();
            }
        }

        return Path.Combine(localAppData, "Tally");
    }
}
