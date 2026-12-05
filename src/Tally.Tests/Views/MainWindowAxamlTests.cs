using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

public sealed class MainWindowAxamlTests : IDisposable
{
    private readonly string _rootDir;

    public MainWindowAxamlTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyWindowTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_rootDir, "steamapps"));
        Directory.CreateDirectory(Path.Combine(_rootDir, "userdata", "919289816", "config"));
    }

    [AvaloniaFact]
    public async Task MainWindow_LoadsLayout_SwitchesSections_TogglesSelectMode_LowRam_AndAccents()
    {
        string settingsPath = Path.Combine(_rootDir, "settings.json");
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"));

        MainViewModel? vm = null;
        MainWindow? window = null;

        try
        {
            vm = new MainViewModel(
                new FakeSteamLocator(_rootDir),
                new SteamLibraryScanner(),
                supervisor,
                idler,
                new FakeProcessGuard(),
                artwork,
                settingsStore: new AppSettingsStore(settingsPath),
                dispatchToUi: action => action(),
                applyAccentCallback: preset => ThemeAccentManager.ApplyAccent(preset),
                searchDebounceMs: 0);

            window = new MainWindow(vm);
            window.Show();
            window.UpdateLayout();

            // Load a game so Achievements & Select Mode controls render cleanly
            await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
            window.UpdateLayout();

            Assert.Equal(AppSection.Achievements, vm.ActiveSection);
            Assert.True(vm.HasSelectedGame);
            Assert.Equal(2, vm.FilteredAchievements.Count);

            // Toggle Select Mode -> reveals batch bar cleanly
            vm.IsAchievementSelectMode = true;
            window.UpdateLayout();
            Assert.True(vm.ShowBatchSelectBar);

            vm.FilteredAchievements[0].IsSelectedForBatch = true;
            Assert.Equal(1, vm.SelectedBatchCount);
            Assert.Equal(1, vm.SelectedBatchLockedCount);

            // Toggle Low-RAM mode -> toggles .low-ram CSS class & TransparencyLevelHint
            Assert.DoesNotContain("low-ram", window.Classes);
            Assert.Contains(WindowTransparencyLevel.Mica, window.TransparencyLevelHint);

            vm.LowRamMode = true;
            window.UpdateLayout();
            Assert.Contains("low-ram", window.Classes);
            Assert.Equal([WindowTransparencyLevel.None], window.TransparencyLevelHint);

            vm.LowRamMode = false;
            window.UpdateLayout();
            Assert.DoesNotContain("low-ram", window.Classes);
            Assert.Contains(WindowTransparencyLevel.Mica, window.TransparencyLevelHint);

            // Cycle sections, Settings Drawer, Quick Switcher, Drip Modal, and all 5 accent themes
            vm.ActiveSection = AppSection.Idler;
            window.UpdateLayout();

            vm.ActiveSection = AppSection.Library;
            window.UpdateLayout();

            vm.IsSettingsDrawerOpen = true;
            window.UpdateLayout();
            foreach (AccentPresetInfo preset in ThemeAccentManager.Presets)
            {
                vm.SelectAccentPresetCommand.Execute(preset.Name);
                Assert.Equal(preset.Name, vm.SelectedAccentPreset);
            }
            vm.CloseSettingsDrawerCommand.Execute(null);

            vm.OpenQuickSwitcherCommand.Execute(null);
            window.UpdateLayout();
            Assert.True(vm.IsQuickSwitcherOpen);
            vm.CloseQuickSwitcherCommand.Execute(null);

            vm.ActiveSection = AppSection.Achievements;
            vm.OpenDripModalCommand.Execute(null);
            window.UpdateLayout();
            Assert.True(vm.IsDripModalOpen);
            vm.CloseDripModalCommand.Execute(null);

            window.AllowRealClose();
            window.Close();
        }
        finally
        {
            vm?.Dispose();
            await idler.DisposeAsync();
        }
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_rootDir))
            {
                Directory.Delete(_rootDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup error.
        }
    }

    private sealed class FakeSteamLocator(string installPath) : ISteamLocator
    {
        public SteamInstallation? LocateInstallation() => new(installPath, null, null, 919289816);
        public SteamClientStatus GetClientStatus() => new(true, true, 1234, 919289816, installPath);
    }

    private sealed class FakeProcessGuard : IGameProcessGuard
    {
        public RunningGameCheckResult CheckRunningGames(IReadOnlyList<SteamGame> knownGames, Func<int, bool> isOwnWorkerPid) =>
            new([]);
    }

    private sealed class FakeWorkerSupervisor : IWorkerSupervisor
    {
        private readonly HashSet<uint> _active = [];
        public IReadOnlyCollection<uint> ActiveAppIds => _active;
#pragma warning disable CS0067
        public event EventHandler<WorkerExitedEventArgs>? WorkerExited;
#pragma warning restore CS0067

        public Task<WorkerSessionInfo> EnsureWorkerAsync(uint appId, bool pinForIdling, CancellationToken ct = default)
        {
            _active.Add(appId);
            return Task.FromResult(new WorkerSessionInfo(appId, 1000 + (int)appId, DateTimeOffset.UtcNow));
        }

        public Task ReleaseWorkerAsync(uint appId, bool releaseIdlingPin, bool releaseManagerPin, CancellationToken ct = default)
        {
            _active.Remove(appId);
            return Task.CompletedTask;
        }

        public Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default)
        {
            _active.Add(appId);
            return Task.FromResult(new GameStatsSnapshot(
                appId,
                "Portal",
                "english",
                true,
                [
                    new AchievementState("ACH_01", "Lab Rat", "Acquire the Portal Gun", false, null, null, false, false, null),
                    new AchievementState("ACH_02", "Cupcake", "Defeat GLaDOS", false, null, null, false, false, null),
                ],
                []));
        }

        public Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default)
            => Task.FromResult(new CommitStatsResult(true, null, payload.Achievements.Count, payload.IntStats.Count + payload.FloatStats.Count));

        public Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default)
            => Task.FromResult(new CommitStatsResult(true, null, 0, 0));

        public Task StopAllWorkersAsync(CancellationToken ct = default)
        {
            _active.Clear();
            return Task.CompletedTask;
        }

        public bool IsWorkerPid(int processId) => false;

        public ValueTask DisposeAsync()
        {
            _active.Clear();
            return ValueTask.CompletedTask;
        }
    }
}
