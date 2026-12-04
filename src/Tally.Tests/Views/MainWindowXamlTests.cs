using System.Windows;
using Tally.App.Converters;
using Tally.App.Themes;
using Tally.App.ViewModels;
using Tally.App.Views;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;
using Tally.Core.Services;
using Tally.Core.Settings;
using Xunit;

namespace Tally.Tests.Views;

public sealed class MainWindowXamlTests
{
    [Fact]
    public void MainWindowAndAllThemeAccents_InstantiateAndMeasureWithoutResourceErrors()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "TallyXamlTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                var app = Application.Current;
                if (app is null)
                {
                    app = new Application
                    {
                        ShutdownMode = ShutdownMode.OnExplicitShutdown,
                    };
                }

                app.Resources.MergedDictionaries.Clear();
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Tally;component/Themes/Colors.xaml", UriKind.Relative),
                });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Tally;component/Themes/Typography.xaml", UriKind.Relative),
                });
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Tally;component/Themes/Controls.xaml", UriKind.Relative),
                });

                var locator = new EmptySteamLocator();
                var supervisor = new EmptyWorkerSupervisor();
                var idler = new IdlerCoordinator(supervisor);
                var vm = new MainViewModel(
                    locator,
                    new SteamLibraryScanner(),
                    supervisor,
                    idler,
                    new EmptyProcessGuard(),
                    new LocalArtworkCacheService(Path.Combine(tempDir, "cache")),
                    metadataCache: new LocalMetadataCache(Path.Combine(tempDir, "meta.json")),
                    settingsStore: new AppSettingsStore(Path.Combine(tempDir, "settings.json")),
                    applyAccentCallback: preset => ThemeAccentManager.ApplyAccent(preset, app.Resources),
                    applyLowRamCallback: BitmapImageCache.ApplyLowRamMode,
                    searchDebounceMs: 0);

                var window = new MainWindow(vm);
                foreach (var preset in ThemeAccentManager.Presets)
                {
                    ThemeAccentManager.ApplyAccent(preset.Name, app.Resources);
                }

                // Exercise layout measure cleanly without ever showing a visible window.
                window.Width = 1060;
                window.Height = 680;
                if (window.Content is UIElement rootElement)
                {
                    rootElement.Measure(new Size(1060, 680));
                    rootElement.Arrange(new Rect(0, 0, 1060, 680));
                    rootElement.Measure(new Size(820, 540));
                    rootElement.Arrange(new Rect(0, 0, 820, 540));
                }

                vm.Dispose();
                idler.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                BitmapImageCache.ApplyLowRamMode(false);
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    private sealed class EmptySteamLocator : ISteamLocator
    {
        public SteamInstallation? LocateInstallation() => null;
        public SteamClientStatus GetClientStatus() => new(false, false, null, 0, null);
    }

    private sealed class EmptyProcessGuard : IGameProcessGuard
    {
        public RunningGameCheckResult CheckRunningGames(IReadOnlyList<SteamGame> knownGames, Func<int, bool> isOwnWorkerPid) =>
            new([]);
    }

    private sealed class EmptyWorkerSupervisor : IWorkerSupervisor
    {
        public IReadOnlyCollection<uint> ActiveAppIds => [];
#pragma warning disable CS0067
        public event EventHandler<WorkerExitedEventArgs>? WorkerExited;
#pragma warning restore CS0067
        public Task<WorkerSessionInfo> EnsureWorkerAsync(uint appId, bool pinForIdling, CancellationToken ct = default) =>
            Task.FromResult(new WorkerSessionInfo(appId, 1, DateTimeOffset.UtcNow));
        public Task ReleaseWorkerAsync(uint appId, bool releaseIdlingPin, bool releaseManagerPin, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task StopAllWorkersAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default) =>
            Task.FromResult(new CommitStatsResult(false, "Unused", 0, 0));
        public Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default) =>
            Task.FromResult(new CommitStatsResult(false, "Unused", 0, 0));
        public bool IsWorkerPid(int processId) => false;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
