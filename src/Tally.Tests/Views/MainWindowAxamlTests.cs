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
    public async Task SectionShortcuts_WorkWithCtrlAndCmdAndRespectBlockingModals()
    {
        foreach (bool mac in new[] { false, true })
        {
            await WithWindowAsync((window, vm) =>
            {
                bool Press(Key key, KeyModifiers modifiers)
                {
                    var input = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
                    window.RaiseEvent(input);
                    return input.Handled;
                }

                var primary = mac ? KeyModifiers.Meta : KeyModifiers.Control;
                Assert.False(Press(Key.D2, KeyModifiers.None));
                Assert.False(Press(Key.D3, primary | KeyModifiers.Shift));
                Assert.Equal(AppSection.Library, vm.ActiveSection);
                vm.IsQuickSwitcherOpen = true;
                Assert.True(Press(Key.D2, primary));
                Assert.False(vm.IsQuickSwitcherOpen);
                Assert.Equal(AppSection.Achievements, vm.ActiveSection);
                vm.IsUpdateModalOpen = true;
                Assert.False(Press(Key.D3, primary));
                vm.IsUpdateModalOpen = false;
                vm.IsDripModalOpen = true;
                Assert.False(Press(Key.D1, primary));
                vm.IsDripModalOpen = false;
                vm.IsResetConfirmationOpen = true;
                Assert.False(Press(Key.D3, primary));
                Assert.Equal(AppSection.Achievements, vm.ActiveSection);
                vm.IsResetConfirmationOpen = false;
                Assert.True(Press(Key.D3, primary));
                Assert.Equal(AppSection.Idler, vm.ActiveSection);
                Assert.True(Press(Key.D1, primary));
                Assert.Equal(AppSection.Library, vm.ActiveSection);
                Assert.True(Press(Key.NumPad2, primary));
                Assert.Equal(AppSection.Achievements, vm.ActiveSection);
                Assert.True(Press(Key.NumPad3, primary));
                Assert.Equal(AppSection.Idler, vm.ActiveSection);
                Assert.True(Press(Key.NumPad1, primary));
                Assert.Equal(AppSection.Library, vm.ActiveSection);
                return Task.CompletedTask;
            }, mac);
        }
    }

    [AvaloniaFact]
    public Task Manager_SortPickerMatchCountAndPendingStatBadgeReflectEdits() =>
        WithWindowAsync(async (window, vm) =>
        {
            await vm.OpenGameForManagementCommand.ExecuteAsync(400u);
            window.UpdateLayout();
            var sort = window.FindControl<ComboBox>("AchievementSortBox")!;
            Assert.Equal(0, sort.SelectedIndex);
            vm.IsAchievementSelectMode = true;
            vm.FilteredAchievements[0].IsSelectedForBatch = true;
            sort.SelectedIndex = 3;
            Assert.Equal(AchievementSortKind.Name, vm.AchievementSort);
            Assert.Equal("Cupcake", vm.FilteredAchievements[0].DisplayTitle);
            Assert.True(vm.FilteredAchievements[1].IsSelectedForBatch);
            window.FindControl<TextBox>("AchievementSearchBox")!.Text = "Lab";
            Assert.Equal("Showing 1 of 2", window.FindControl<TextBlock>("AchievementMatchCount")!.Text);
            vm.ManagerSubTab = ManagerSubTabKind.Stats;
            window.UpdateLayout();
            Assert.Equal("Showing 1 of 1", window.FindControl<TextBlock>("StatsMatchCount")!.Text);
            window.FindControl<TextBox>("StatsSearchBox")!.Text = "no-such-stat";
            Assert.Equal("Showing 0 of 1", window.FindControl<TextBlock>("StatsMatchCount")!.Text);
            window.FindControl<TextBox>("StatsSearchBox")!.Text = "";
            Assert.Equal("Showing 1 of 1", window.FindControl<TextBlock>("StatsMatchCount")!.Text);
            window.UpdateLayout();
            var badge = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Pending");
            var input = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), t => t.DataContext is StatItemViewModel);
            Assert.False(badge.IsEffectivelyVisible);
            input.Text = "15";
            Assert.True(badge.IsEffectivelyVisible);
            input.Text = "invalid";
            Assert.False(badge.IsEffectivelyVisible);
            input.Text = "12";
            vm.DiscardChangesCommand.Execute(null);
            Assert.False(badge.IsEffectivelyVisible);
            input.Text = "24";
            Assert.True(badge.IsEffectivelyVisible);
            await vm.CommitChangesCommand.ExecuteAsync(null);
            Assert.False(badge.IsEffectivelyVisible);
            Assert.Equal("24", Assert.Single(vm.FilteredStats).OriginalValueText);
        });

    [AvaloniaFact]
    public Task Idler_SelectAllButtonSelectsOnlySearchResults() =>
        WithWindowAsync((window, vm) =>
        {
            vm.ActiveSection = AppSection.Idler;
            window.UpdateLayout();
            window.FindControl<TextBox>("IdlerPickerSearchBox")!.Text = "Portal";
            Assert.Equal("Showing 1 of 2", window.FindControl<TextBlock>("IdlerPickerMatchCount")!.Text);
            window.FindControl<Button>("SelectAllIdlerButton")!.Command!.Execute(null);
            vm.IdlerPickerSearchQuery = "";
            Assert.Equal(400u, Assert.Single(vm.FilteredIdlerPickerGames, g => g.IsSelectedForIdle).AppId);
            return Task.CompletedTask;
        });

    [AvaloniaFact]
    public Task Settings_StorageButtonsUseIndependentCommandsAndShowSize() =>
        WithWindowAsync(async (window, vm) =>
        {
            vm.LowRamMode = true;
            await vm.OpenSettingsDrawerCommand.ExecuteAsync(null);
            window.UpdateLayout();
            var size = window.FindControl<TextBlock>("DiskArtworkSize")!;
            Assert.Equal("2 B", size.Text);
            window.FindControl<Button>("ClearMemoryButton")!.Command!.Execute(null);
            Assert.Contains("memory", vm.StorageStatusText);
            Assert.Equal("2 B", size.Text);
            window.FindControl<Button>("OpenAppDataButton")!.Command!.Execute(null);
            Assert.Equal(AppDataPaths.GetTallyDataDirectory(), _openedFolder);
            window.FindControl<Button>("ClearDiskButton")!.Command!.Execute(null);
            await vm.ClearDiskArtworkCacheCommand.ExecutionTask!;
            Assert.Equal("0 B", size.Text);
            Assert.Contains("low-ram", window.Classes);
        });

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }

    [AvaloniaFact]
    public async Task Startup_LargeLibraryPublishesOnceAndFindsLocalArtBeyondPrefetchLimit()
    {
        var meta = new LocalMetadataCache(Path.Combine(_rootDir, "meta.json"));
        var ids = Enumerable.Range(10000, 2000).Select(x => (uint)x).ToArray();
        string config = Path.Combine(_rootDir, "userdata", "919289816", "config", "localconfig.vdf");
        File.WriteAllText(config, "\"Software\" { \"Valve\" { \"Steam\" { \"apps\" { " +
            string.Join("\n", ids.Select(i => $"\"{i}\" {{ \"Playtime\" \"10\" }}")) + " } } } }");
        meta.Save(ids.ToDictionary(i => i, i => new SteamAppMetadata(i, $"Game {i}", "game", true, null, null, null)));
        var headers = Directory.CreateDirectory(Path.Combine(_rootDir, "appcache", "librarycache"));
        string lastCover = Path.Combine(headers.FullName, "11999_header.jpg");
        File.WriteAllBytes(lastCover, [1]);

        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using var vm = new MainViewModel(new FakeSteamLocator(_rootDir), new SteamLibraryScanner(), supervisor,
            idler, new FakeProcessGuard(), artwork, metadataCache: meta,
            settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "settings.json")));
        var window = new MainWindow(vm);
        try
        {
            window.Show();
            window.UpdateLayout();
            long shown = watch.ElapsedMilliseconds;
            int resets = 0;
            vm.FilteredGameRows.CollectionChanged += (_, _) => resets++;
            await vm.InitializeAsync();
            window.UpdateLayout();
            Console.WriteLine($"Headless window {shown} ms, populated layout {watch.ElapsedMilliseconds} ms");
            Assert.Equal(2000, vm.FilteredGames.Count);
            Assert.Equal("Game 11999", vm.FilteredGames[^1].Name);
            Assert.Equal(1, resets);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (vm.FilteredGames[^1].HeaderImagePath is null) await Task.Delay(10, timeout.Token);
            Assert.Equal(lastCover, vm.FilteredGames[^1].HeaderImagePath);
        }
        finally
        {
            window.AllowRealClose();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Startup_SlowDiscoveryLeavesUiResponsiveAndAppliesCurrentSearchOnce()
    {
        var locator = new PausedLocator(_rootDir);
        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());
        using var vm = new MainViewModel(locator, new SteamLibraryScanner(), supervisor, idler,
            new FakeProcessGuard(), artwork, metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "settings.json")), searchDebounceMs: 0);
        var window = new MainWindow(vm);
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_440.acf"),
            """ "AppState" { "appid" "440" "name" "Example" } """);
        try
        {
            window.Show();
            var startup = vm.InitializeAsync();
            await locator.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(startup.IsCompleted);
            Assert.True(vm.IsScanningLibrary);
            Assert.False(vm.HasScannedLibrary);
            window.FindControl<TextBox>("LibrarySearchBox")!.Text = "missing";
            vm.OpenQuickSwitcherCommand.Execute(null);
            window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F5 });
            locator.Resume.TrySetResult();
            await startup;
            Assert.Equal(1, locator.Calls);
            Assert.False(vm.IsScanningLibrary);
            Assert.True(vm.HasScannedLibrary);
            Assert.Empty(vm.FilteredGames);
            Assert.Equal(440u, Assert.Single(vm.QuickSwitcherResults).AppId);
            vm.LibrarySearchQuery = "";
            Assert.Equal("Example", Assert.Single(vm.FilteredGames).Name);
        }
        finally
        {
            locator.Resume.TrySetResult();
            window.AllowRealClose();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ClosingDuringScan_DropsThePendingResult()
    {
        var locator = new PausedLocator(_rootDir);
        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());
        using var vm = new MainViewModel(locator, new SteamLibraryScanner(), supervisor, idler,
            new FakeProcessGuard(), artwork, metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "settings.json")));
        var startup = vm.InitializeAsync();
        await locator.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.Dispose();
        locator.Resume.TrySetResult();
        await startup;
        Assert.False(vm.HasScannedLibrary);
        Assert.False(vm.IsSteamConnected);
    }

    private sealed class PausedLocator(string path) : ISteamLocator
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls { get; private set; }
        public SteamInstallation? LocateInstallation() => throw new InvalidOperationException("Duplicate lookup");

        public SteamClientStatus GetClientStatus()
        {
            Calls++;
            Started.TrySetResult();
            if (!Resume.Task.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            return new SteamClientStatus(true, true, 1234, 919289816, path);
        }
    }

    [AvaloniaFact]
    public async Task Refresh_CancelsStaleMetadataAndSkipsUnchangedRowReset()
    {
        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());
        var resolver = new PausedResolver();
        var cache = new LocalMetadataCache(Path.Combine(_rootDir, "meta.json"));
        cache.Save(new Dictionary<uint, SteamAppMetadata> { [440] = PausedResolver.Metadata });
        Directory.CreateDirectory(Path.Combine(_rootDir, "appcache", "librarycache", "440"));
        using var vm = new MainViewModel(new FakeSteamLocator(_rootDir), new SteamLibraryScanner(), supervisor,
            idler, new FakeProcessGuard(), artwork, resolver, cache,
            new AppSettingsStore(Path.Combine(_rootDir, "settings.json")));
        int resets = 0;
        vm.FilteredGameRows.CollectionChanged += (_, _) => resets++;
        await vm.InitializeAsync();
        await resolver.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(vm.IsResolvingMetadata);
        Assert.Equal("Cached", Assert.Single(vm.FilteredGames).Name);
        vm.FilteredGames[0].IsSelectedForIdle = true;
        await vm.RefreshSteamAndLibraryCommand.ExecuteAsync(null);
        Assert.True(resolver.FirstToken.IsCancellationRequested);
        resolver.Resume.TrySetResult();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (vm.IsResolvingMetadata) await Task.Delay(10, timeout.Token);
        Assert.Equal("Cached", Assert.Single(vm.FilteredGames).Name);
        Assert.True(vm.FilteredGames[0].IsSelectedForIdle);
        Assert.Equal(2, resets);
        Assert.Equal("Cached", cache.Load()[440].Name);
    }

    private sealed class PausedResolver : ISteamMetadataResolver
    {
        public static readonly SteamAppMetadata Metadata = new(440, "Cached", "game", true, null, null, null);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken FirstToken { get; private set; }

        public async Task<IReadOnlyDictionary<uint, SteamAppMetadata>> ResolveMetadataAsync(
            IReadOnlyCollection<uint> appIds, CancellationToken ct = default)
        {
            bool first = !Started.Task.IsCompleted;
            if (first)
            {
                FirstToken = ct;
                Started.SetResult();
                await Resume.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
            return new Dictionary<uint, SteamAppMetadata> { [440] = first ? Metadata with { Name = "Stale" } : Metadata };
        }
    }

    private string? _openedFolder;

    private async Task WithWindowAsync(Func<MainWindow, MainViewModel, Task> test, bool mac = false)
    {
        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());
        var headers = Directory.CreateDirectory(Path.Combine(artwork.CacheDirectory, "headers"));
        foreach (var (id, name) in new[] { (400, "Portal"), (220, "Half-Life 2") })
        {
            File.WriteAllText(Path.Combine(_rootDir, "steamapps", $"appmanifest_{id}.acf"),
                $"\"AppState\" {{ \"appid\" \"{id}\" \"name\" \"{name}\" \"installdir\" \"{name}\" }}");
            File.WriteAllBytes(Path.Combine(headers.FullName, $"{id}.jpg"), [1]);
        }
        using var vm = new MainViewModel(new FakeSteamLocator(_rootDir), new SteamLibraryScanner(),
            supervisor, idler, new FakeProcessGuard(), artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "settings.json")),
            searchDebounceMs: 0, isMacOsOverride: mac, openFolder: path => _openedFolder = path);
        var window = new MainWindow(vm) { Width = 980, Height = 620 };
        try
        {
            await vm.InitializeAsync();
            window.Show();
            window.UpdateLayout();
            await test(window, vm);
        }
        finally
        {
            window.AllowRealClose();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task MainWindow_LoadsLayout_SwitchesSections_TogglesSelectMode_LowRam_AndAccents()
    {
        string settingsPath = Path.Combine(_rootDir, "settings.json");
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork"), new NoNetwork());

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
                metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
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
            await vm.InitializeAsync();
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
                metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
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
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "artwork_guard"), new NoNetwork());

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
                metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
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
            await vm.InitializeAsync();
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

    [AvaloniaFact]
    public Task Manager_PendingFilterInvertRevertAndIdlerExtendWork() =>
        WithWindowAsync(async (window, vm) =>
        {
            await vm.OpenGameForManagementCommand.ExecuteAsync(400u);
            window.UpdateLayout();

            var pendingChip = window.FindControl<RadioButton>("PendingAchievementFilterChip")!;
            Assert.False(pendingChip.IsVisible);

            vm.FilteredAchievements[0].IsAchieved = true;
            window.UpdateLayout();
            Assert.True(pendingChip.IsVisible);
            Assert.Equal("Pending (1)", pendingChip.Content);

            pendingChip.IsChecked = true;
            window.UpdateLayout();
            Assert.Single(vm.FilteredAchievements);

            vm.AchievementFilter = AchievementFilterKind.All;
            vm.IsAchievementSelectMode = true;
            vm.FilteredAchievements[0].IsSelectedForBatch = true;
            window.UpdateLayout();
            var invertBtn = window.FindControl<Button>("InvertAchievementSelectionButton")!;
            invertBtn.Command!.Execute(null);
            Assert.False(vm.FilteredAchievements[0].IsSelectedForBatch);
            Assert.True(vm.FilteredAchievements[1].IsSelectedForBatch);

            vm.RevertAchievementCommand.Execute(vm.FilteredAchievements[0]);
            Assert.False(vm.HasPendingAchievements);
            Assert.False(pendingChip.IsVisible);

            vm.ManagerSubTab = ManagerSubTabKind.Stats;
            window.UpdateLayout();
            var statInput = Assert.Single(window.GetVisualDescendants().OfType<TextBox>(), t => t.DataContext is StatItemViewModel);
            var statRevertBtn = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "↺"));
            Assert.False(statRevertBtn.IsEffectivelyVisible);
            statInput.Text = "99";
            window.UpdateLayout();
            Assert.True(statRevertBtn.IsEffectivelyVisible);
            statRevertBtn.Command!.Execute(statRevertBtn.CommandParameter);
            window.UpdateLayout();
            Assert.False(statRevertBtn.IsEffectivelyVisible);
            Assert.Equal("10", statInput.Text);

            vm.ActiveSection = AppSection.Idler;
            await vm.ToggleIdleGameCommand.ExecuteAsync(400u);
            window.UpdateLayout();
            var extendBtn = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "+30m"));
            extendBtn.Command!.Execute(extendBtn.CommandParameter);
            Assert.NotNull(vm.ActiveIdlerSessions[0].AutoStopAtUtc);
        });

    [AvaloniaFact]
    public Task LibraryAndIdler_StreamlinedControlsEscClearAndDisabledIdlingCheckboxWork() =>
        WithWindowAsync(async (window, vm) =>
        {
            Assert.Null(window.FindControl<TextBox>("LibraryManualAppIdBox"));
            Assert.NotNull(window.FindControl<Button>("ClearMemoryButton"));
            Assert.NotNull(window.FindControl<Button>("ClearDiskButton"));

            var searchBox = window.FindControl<TextBox>("LibrarySearchBox")!;
            vm.LibrarySearchQuery = "Portal";
            searchBox.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Escape,
                Source = searchBox,
            });
            Assert.Equal(string.Empty, vm.LibrarySearchQuery);

            vm.ActiveSection = AppSection.Idler;
            await vm.ToggleIdleGameCommand.ExecuteAsync(400u);
            window.UpdateLayout();
            var pickerCheckbox = Assert.Single(
                window.GetVisualDescendants().OfType<CheckBox>(),
                c => c.DataContext is GameItemViewModel g && g.AppId == 400u);
            Assert.False(pickerCheckbox.IsEnabled);
        });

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
                [new StatState("WINS", "Wins", StatKind.Integer, 0, 1000, 0, 0, false, false, 0, false, 10, null)]));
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
