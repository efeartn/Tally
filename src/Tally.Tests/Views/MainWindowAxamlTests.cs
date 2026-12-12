using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
                dispatchToUi: action =>
                {
                    if (Dispatcher.UIThread.CheckAccess())
                    {
                        action();
                    }
                    else
                    {
                        Dispatcher.UIThread.Post(action);
                    }
                },
                applyAccentCallback: preset => ThemeAccentManager.ApplyAccent(preset),
                searchDebounceMs: 0);

            window = new MainWindow(vm);
            vm.Initialize();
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

            // Toggle Low-RAM mode -> toggles .low-ram CSS class & platform-aware TransparencyLevelHint
            Assert.DoesNotContain("low-ram", window.Classes);
            if (OperatingSystem.IsWindows())
            {
                Assert.Contains(WindowTransparencyLevel.Mica, window.TransparencyLevelHint);
            }
            else
            {
                Assert.Contains(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            }

            vm.LowRamMode = true;
            window.UpdateLayout();
            Assert.Contains("low-ram", window.Classes);
            Assert.Equal([WindowTransparencyLevel.None], window.TransparencyLevelHint);

            vm.LowRamMode = false;
            window.UpdateLayout();
            Assert.DoesNotContain("low-ram", window.Classes);
            if (OperatingSystem.IsWindows())
            {
                Assert.Contains(WindowTransparencyLevel.Mica, window.TransparencyLevelHint);
            }
            else
            {
                Assert.Contains(WindowTransparencyLevel.AcrylicBlur, window.TransparencyLevelHint);
            }

            // Verify macOS chrome mode applies .mac-os class & PreferSystemChrome
            var macVm = new MainViewModel(
                new FakeSteamLocator(_rootDir),
                new SteamLibraryScanner(),
                supervisor,
                idler,
                new FakeProcessGuard(),
                artwork,
                settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "mac_settings.json")),
                dispatchToUi: action => action(),
                searchDebounceMs: 0,
                isMacOsOverride: true);
            try
            {
                var macWindow = new MainWindow(macVm);
                Assert.Contains("mac-os", macWindow.Classes);
                Assert.Equal(Avalonia.Platform.ExtendClientAreaChromeHints.PreferSystemChrome, macWindow.ExtendClientAreaChromeHints);
                macWindow.AllowRealClose();
                macWindow.Close();
            }
            finally
            {
                macVm.Dispose();
            }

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

            // Verify WindowState.Maximized toggles .maximized class and F5 / Ctrl+S shortcuts execute cleanly
            window.WindowState = WindowState.Maximized;
            window.UpdateLayout();
            Assert.Contains("maximized", window.Classes);
            window.WindowState = WindowState.Normal;
            window.UpdateLayout();
            Assert.DoesNotContain("maximized", window.Classes);

            vm.FilteredAchievements[0].IsAchieved = true;
            Assert.True(vm.HasPendingChanges);
            window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.S,
                KeyModifiers = vm.IsMacOsPlatform ? KeyModifiers.Meta : KeyModifiers.Control,
            });
            await Task.Delay(50);
            Assert.False(vm.HasPendingChanges);

            window.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.F5,
            });

            window.AllowRealClose();
            window.Close();
        }
        finally
        {
            vm?.Dispose();
            await idler.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_BannerVisibility_ModalShortcutGuards_AndTextBoxCtrlA()
    {
        string settingsPath = Path.Combine(_rootDir, "settings_guard.json");
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork_guard"));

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
                dispatchToUi: action =>
                {
                    if (Dispatcher.UIThread.CheckAccess())
                    {
                        action();
                    }
                    else
                    {
                        Dispatcher.UIThread.Post(action);
                    }
                },
                searchDebounceMs: 0);

            window = new MainWindow(vm);
            vm.Initialize();
            window.Show();
            window.UpdateLayout();

            // 1. HasAnyBanner tracks GlobalNoticeText / ErrorBannerText accurately
            Assert.False(vm.HasAnyBanner);
            vm.GlobalNoticeText = "Saved preset";
            Assert.True(vm.HasAnyBanner);
            vm.DismissGlobalNoticeCommand.Execute(null);
            Assert.False(vm.HasAnyBanner);
            vm.ErrorBannerText = "Example error";
            Assert.True(vm.HasAnyBanner);
            vm.DismissErrorBannerCommand.Execute(null);
            Assert.False(vm.HasAnyBanner);

            // 2. Escape is not swallowed when no overlay/mode is open, and dismisses Select Mode when open
            var idleEsc = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape,
            };
            window.RaiseEvent(idleEsc);
            Assert.False(idleEsc.Handled);

            await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
            window.UpdateLayout();

            vm.IsAchievementSelectMode = true;
            Assert.True(vm.HasDismissibleOverlayOrMode);

            var closeSelectEsc = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape,
            };
            window.RaiseEvent(closeSelectEsc);
            Assert.True(closeSelectEsc.Handled);
            Assert.False(vm.IsAchievementSelectMode);

            // 3. Ctrl/Cmd+A inside a TextBox visual child does not select all achievements
            vm.IsAchievementSelectMode = true;
            TextBox? searchBox = window.FindControl<TextBox>("AchievementSearchBox");
            Assert.NotNull(searchBox);
            InputElement textChild = searchBox.GetVisualDescendants().OfType<InputElement>().FirstOrDefault() ?? searchBox;
            var textBoxCtrlA = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.A,
                KeyModifiers = vm.IsMacOsPlatform ? KeyModifiers.Meta : KeyModifiers.Control,
            };
            textChild.RaiseEvent(textBoxCtrlA);
            Assert.Equal(0, vm.SelectedBatchCount);

            // 4. Ctrl/Cmd+S is blocked while a blocking modal is open
            vm.FilteredAchievements[0].IsAchieved = true;
            Assert.True(vm.HasPendingChanges);
            vm.RequestResetStatsCommand.Execute(null);
            Assert.True(vm.IsResetConfirmationOpen);
            Assert.True(vm.HasBlockingModalOpen);

            var blockedSave = new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.S,
                KeyModifiers = vm.IsMacOsPlatform ? KeyModifiers.Meta : KeyModifiers.Control,
            };
            window.RaiseEvent(blockedSave);
            await Task.Delay(50);
            Assert.True(vm.HasPendingChanges);

            vm.CancelResetStatsCommand.Execute(null);
            Assert.False(vm.HasBlockingModalOpen);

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
