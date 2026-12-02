using System.Globalization;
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
            return SteamWorkerHost.RunAsync(appId).GetAwaiter().GetResult();
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
