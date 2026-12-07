using Avalonia.Controls;
using Tally.App.Platform.Steam;
using Tally.App.Platform.Unix;
using Tally.App.Platform.Windows;
using Tally.App.ViewModels;
using Tally.Core.Abstractions;
using Tally.Core.Updates;

namespace Tally.App.Platform;

internal static class PlatformServiceFactory
{
    public static ISteamLocator CreateSteamLocator()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsSteamLocator();
        }

        if (OperatingSystem.IsMacOS())
        {
            return new MacSteamLocator();
        }

        return new LinuxSteamLocator();
    }

    public static NativeSteamClientBridge CreateSteamClientBridge(ISteamLocator locator)
        => new(locator);

    public static IGameProcessGuard CreateGameProcessGuard()
        => new CrossPlatformGameProcessGuard();

    public static ProcessWorkerSupervisor CreateWorkerSupervisor(ISteamLocator locator)
        => new(locator);

    public static ISteamMetadataResolver CreateMetadataResolver(ISteamLocator locator)
        => new ProcessSteamMetadataResolver(locator);

    public static IUpdateApplier CreateUpdateApplier()
        => new CrossPlatformUpdateApplier();

    public static DesktopTrayService CreateTrayService()
        => new();

    public static IFileDialogService CreateFileDialogService(Func<Window?> ownerProvider)
        => new AvaloniaFileDialogService(ownerProvider);
}
