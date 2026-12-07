using System.Globalization;
using Avalonia;
using Tally.App.Worker;

namespace Tally.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 1 &&
            string.Equals(args[0], "--resolve-apps", StringComparison.OrdinalIgnoreCase))
        {
            return SteamWorkerHost.RunResolveAppsAsync().GetAwaiter().GetResult();
        }

        if (args.Length >= 2 &&
            string.Equals(args[0], "--worker", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId))
        {
            int? parentPid = null;
            for (int i = 2; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--parent-pid", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedPid) &&
                    parsedPid > 0)
                {
                    parentPid = parsedPid;
                    break;
                }
            }

            return SteamWorkerHost.RunAsync(appId, parentPid).GetAwaiter().GetResult();
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
