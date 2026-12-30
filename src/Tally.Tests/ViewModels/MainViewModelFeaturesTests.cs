using System.Net;
using System.Net.Http;
using Tally.App.ViewModels;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;
using Tally.Core.Services;
using Tally.Core.Settings;
using Tally.Core.Updates;
using Xunit;

namespace Tally.Tests.ViewModels;

public sealed class MainViewModelFeaturesTests : IDisposable
{
    private readonly string _rootDir;
    private readonly string _steamDir;
    private readonly string _settingsPath;

    public MainViewModelFeaturesTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyVmTests_" + Guid.NewGuid().ToString("N"));
        _steamDir = Path.Combine(_rootDir, "Steam");
        _settingsPath = Path.Combine(_rootDir, "settings.json");

        Directory.CreateDirectory(Path.Combine(_steamDir, "steamapps"));
        Directory.CreateDirectory(Path.Combine(_steamDir, "userdata", "919289816", "config"));
        Directory.CreateDirectory(Path.Combine(_steamDir, "cache"));

        WriteManifest(440, "Team Fortress 2", "Team Fortress 2");
        WriteManifest(620, "Portal 2", "Portal 2");
        WriteManifest(220, "Half-Life 2", "Half-Life 2");
        WriteManifest(208650, "Batman: Arkham Knight", "Batman Arkham Knight");
    }

    private void WriteManifest(uint appId, string name, string installDir)
    {
        File.WriteAllText(
            Path.Combine(_steamDir, "steamapps", $"appmanifest_{appId}.acf"),
            $"\"AppState\"\n{{\n\t\"appid\"\t\"{appId}\"\n\t\"name\"\t\"{name}\"\n\t\"installdir\"\t\"{installDir}\"\n}}");
    }

    private (MainViewModel Vm, FakeWorkerSupervisor Supervisor, FakeFileDialogService Dialogs, IdlerCoordinator Idler) CreateViewModel(
        Action? clearMemory = null, Action<string>? openFolder = null, Action<string>? openExternal = null)
    {
        var locator = new FakeSteamLocator(_steamDir);
        var scanner = new SteamLibraryScanner();
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        var guard = new FakeProcessGuard();
        var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "cache"),
            new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var metaCache = new LocalMetadataCache(Path.Combine(_rootDir, "meta.json"));
        var settingsStore = new AppSettingsStore(_settingsPath);
        var dialogs = new FakeFileDialogService();

        var vm = new MainViewModel(
            locator,
            scanner,
            supervisor,
            idler,
            guard,
            artwork,
            metadataResolver: null,
            metadataCache: metaCache,
            settingsStore: settingsStore,
            updateService: null,
            updateApplier: null,
            timeProvider: SystemTimeProvider.Instance,
            dispatchToUi: action => action(),
            fileDialogService: dialogs,
            applyAccentCallback: null,
            applyLowRamCallback: null,
            clearImageMemoryCacheCallback: clearMemory,
            openFolder: openFolder,
            openExternal: openExternal,
            searchDebounceMs: 0);

        return (vm, supervisor, dialogs, idler);
    }

    [Fact]
    public void BulkObservableCollection_ReplaceAll_EmitsSingleResetAndUpdatesItems()
    {
        var collection = new BulkObservableCollection<int>();
        collection.Add(1);
        collection.Add(2);

        int resetCount = 0;
        int otherCount = 0;
        collection.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
            {
                resetCount++;
            }
            else
            {
                otherCount++;
            }
        };

        collection.ReplaceAll([10, 20, 30, 40]);

        Assert.Equal([10, 20, 30, 40], collection.ToArray());
        Assert.Equal(1, resetCount);
        Assert.Equal(0, otherCount);
    }

    [Fact]
    public async Task AchievementSort_PersistsAcrossRestarts()
    {
        var (vm1, _, _, idler1) = CreateViewModel();
        await using (idler1)
        using (vm1)
        {
            await vm1.InitializeAsync();
            vm1.AchievementSort = AchievementSortKind.Name;
        }

        var (vm2, _, _, idler2) = CreateViewModel();
        await using (idler2)
        using (vm2)
        {
            Assert.Equal(AchievementSortKind.Name, vm2.AchievementSort);
            Assert.Equal((int)AchievementSortKind.Name, vm2.AchievementSortIndex);
        }
    }

    [Fact]
    public async Task StatsMatchText_AndOpenSteamStorePage_AndIndexedIdlerTick_WorkCleanly()
    {
        string? openedUrl = null;
        var (vm, _, _, idler) = CreateViewModel(openExternal: url => openedUrl = url);
        await using var sessions = idler;
        using var model = vm;
        await vm.InitializeAsync();

        vm.OpenSteamStorePageCommand.Execute(620u);
        Assert.Equal("https://store.steampowered.com/app/620/", openedUrl);

        await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
        Assert.Equal("Showing 1 of 1", vm.StatsMatchText);
        vm.StatsSearchQuery = "nonexistent";
        Assert.Equal("Showing 0 of 1", vm.StatsMatchText);
        vm.StatsSearchQuery = "";
        Assert.Equal("Showing 1 of 1", vm.StatsMatchText);

        await idler.StartIdlingAsync(440, "Team Fortress 2");
        await vm.TickIdlerTimersAsync();
        var tf2 = Assert.Single(vm.FilteredGames, g => g.AppId == 440u);
        Assert.False(string.IsNullOrWhiteSpace(tf2.IdleElapsedText));
    }

    [Fact]
    public async Task AchievementSort_PreservesSelectionAndUpdatesMatchesAfterEdits()
    {
        var (vm, supervisor, _, idler) = CreateViewModel();
        await using var sessions = idler;
        using var model = vm;
        await vm.InitializeAsync();
        await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
        var first = vm.FilteredAchievements[0];
        var second = vm.FilteredAchievements[1];
        vm.IsAchievementSelectMode = true;
        first.IsSelectedForBatch = true;
        vm.AchievementSort = AchievementSortKind.UnlockedFirst;
        Assert.Equal([second, first], vm.FilteredAchievements.ToArray());
        vm.AchievementSearchQuery = "setup";
        Assert.Same(second, Assert.Single(vm.FilteredAchievements));
        Assert.Equal("Showing 1 of 2", vm.AchievementMatchText);
        vm.AchievementFilter = AchievementFilterKind.Locked;
        Assert.Equal("Showing 0 of 2", vm.AchievementMatchText);
        vm.AchievementSearchQuery = "";
        Assert.Same(first, Assert.Single(vm.FilteredAchievements));
        vm.BatchUnlockSelectedCommand.Execute(null);
        Assert.Empty(vm.FilteredAchievements);
        Assert.Equal(1, vm.SelectedBatchCount);
        vm.DiscardChangesCommand.Execute(null);
        Assert.Same(first, Assert.Single(vm.FilteredAchievements));
        vm.AchievementFilter = AchievementFilterKind.All;
        vm.AchievementSort = AchievementSortKind.LockedFirst;
        Assert.Equal([first, second], vm.FilteredAchievements.ToArray());
        first.IsAchieved = true;
        second.IsAchieved = false;
        Assert.Equal([second, first], vm.FilteredAchievements.ToArray());
        vm.AchievementSort = AchievementSortKind.Default;
        Assert.Equal([first, second], vm.FilteredAchievements.ToArray());
        Assert.True(first.IsSelectedForBatch);
        Assert.Empty(supervisor.CommittedPayloads);
    }

    [Fact]
    public async Task IdlerSelectAll_RespectsFiltersActiveSessionsHiddenGamesAndExistingSelections()
    {
        for (uint i = 1; i <= 35; i++)
        {
            WriteManifest(80000 + i, $"Sample {i}", $"Sample{i}");
        }
        var (vm, _, _, idler) = CreateViewModel();
        await using var sessions = idler;
        using var model = vm;
        await vm.InitializeAsync();
        await idler.StartIdlingAsync(80001, "Sample 1");
        vm.ToggleHideGameCommand.Execute(80002u);
        vm.IdlerPickerSearchQuery = "Portal";
        Assert.Equal("Showing 1 of 38", vm.IdlerPickerMatchText);
        var portal = Assert.Single(vm.FilteredIdlerPickerGames);
        vm.SelectAllVisibleIdlerGamesCommand.Execute(null);
        Assert.True(portal.IsSelectedForIdle);
        vm.IdlerPickerSearchQuery = "Sample";
        Assert.Equal("Showing 34 of 38", vm.IdlerPickerMatchText);
        vm.SelectAllVisibleIdlerGamesCommand.Execute(null);
        vm.SelectAllVisibleIdlerGamesCommand.Execute(null);
        Assert.Equal(31, vm.SelectedPickerCount);
        Assert.Equal(1, vm.ActiveIdlerCount);
        Assert.True(portal.IsSelectedForIdle);
        Assert.All(vm.FilteredIdlerPickerGames.Where(g => !g.IsIdling).Take(30), g => Assert.True(g.IsSelectedForIdle));
        Assert.DoesNotContain(vm.FilteredIdlerPickerGames, g => g.IsIdling && g.IsSelectedForIdle);
        vm.ClearIdlerPickerSelectionCommand.Execute(null);
        Assert.False(portal.IsSelectedForIdle);
        Assert.Equal(0, vm.SelectedPickerCount);
    }

    [Fact]
    public async Task Settings_SeparatesMemoryAndDiskAndRefreshesSizeOnReopen()
    {
        int cleared = 0;
        var (vm, _, _, idler) = CreateViewModel(() => cleared++);
        await using var sessions = idler;
        using var model = vm;
        await vm.OpenSettingsDrawerCommand.ExecuteAsync(null);
        Assert.Equal("0 B", vm.DiskArtworkSizeText);
        vm.CloseSettingsDrawerCommand.Execute(null);
        var headers = Directory.CreateDirectory(Path.Combine(_rootDir, "cache", "headers"));
        string path = Path.Combine(headers.FullName, "620.jpg");
        File.WriteAllBytes(path, new byte[1024]);
        await vm.OpenSettingsDrawerCommand.ExecuteAsync(null);
        Assert.Equal("1 KB", vm.DiskArtworkSizeText);
        vm.ClearImageCacheCommand.Execute(null);
        Assert.True(File.Exists(path));
        Assert.Equal(1, cleared);
        await vm.ClearDiskArtworkCacheCommand.ExecuteAsync(null);
        Assert.Equal(1, cleared);
        Assert.False(File.Exists(path));
        Assert.Equal("0 B", vm.DiskArtworkSizeText);
    }

    [Fact]
    public async Task OpenAppDataFolder_UsesPlatformPathAndReportsLauncherFailure()
    {
        string? requested = null;
        var (vm, _, _, idler) = CreateViewModel(openFolder: path =>
        {
            requested = path;
            throw new IOException("No file manager");
        });
        await using var sessions = idler;
        using var model = vm;
        vm.OpenAppDataFolderCommand.Execute(null);
        Assert.Equal(AppDataPaths.GetTallyDataDirectory(), requested);
        Assert.Equal(Path.GetDirectoryName(new AppSettingsStore().SettingsFilePath), requested);
        Assert.True(Path.IsPathFullyQualified(requested!));
        Assert.Equal("Tally", Path.GetFileName(requested));
        Assert.Contains("No file manager", vm.StorageStatusText);
    }

    [Fact]
    public async Task FavoritesAndHide_PinSortFilterAndPersistCleanly()
    {
        var (vm, _, _, idler) = CreateViewModel();
        try
        {
            await vm.InitializeAsync();
            Assert.Equal(4, vm.FilteredGames.Count);

            // Pin Half-Life 2 (220) to top & hide Batman (208650)
            vm.ToggleFavoriteGameCommand.Execute(220u);
            Assert.Equal(220u, vm.FilteredGames[0].AppId);
            Assert.Equal(1, vm.FavoriteGamesCount);

            vm.LibraryFilter = LibraryFilterKind.Favorites;
            var favOnly = Assert.Single(vm.FilteredGames);
            Assert.Equal(220u, favOnly.AppId);

            vm.LibraryFilter = LibraryFilterKind.Games;
            vm.ToggleHideGameCommand.Execute(208650u);
            Assert.Equal(3, vm.FilteredGames.Count);
            Assert.DoesNotContain(vm.FilteredGames, g => g.AppId == 208650u);
            Assert.Equal(1, vm.HiddenGamesCount);

            vm.LibraryFilter = LibraryFilterKind.Hidden;
            var hiddenOnly = Assert.Single(vm.FilteredGames);
            Assert.Equal(208650u, hiddenOnly.AppId);

            vm.UnhideAllGamesCommand.Execute(null);
            Assert.Equal(0, vm.HiddenGamesCount);
            vm.LibraryFilter = LibraryFilterKind.Games;
            Assert.Equal(4, vm.FilteredGames.Count);

            // Verify Favorites & Unhidden state persisted across reload
            var persisted = new AppSettingsStore(_settingsPath).Load();
            Assert.Equal([220u], persisted.FavoriteAppIds);
            Assert.Null(persisted.HiddenAppIds);

            vm.ToggleHideGameCommand.Execute(999999u);
            vm.LibraryFilter = LibraryFilterKind.Installed;
            Assert.Equal("Showing 4 of 4 games", vm.LibraryFilterStatusText);
        }
        finally
        {
            vm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task IdlerPickerPresetsAndCustomAutoStop_StartSaveAndRunSessionsCleanly()
    {
        var (vm, _, _, idler) = CreateViewModel();
        try
        {
            await vm.InitializeAsync();
            Assert.Equal(4, vm.FilteredIdlerPickerGames.Count);

            // Custom auto-stop validation & apply
            vm.CustomAutoStopMinutesText = "90";
            vm.ApplyCustomAutoStopCommand.Execute(null);
            Assert.Equal(90, vm.SelectedDefaultAutoStopMinutes);
            Assert.True(vm.IsCustomAutoStopActive);

            // Select two games in picker & start
            var tf2 = vm.FilteredIdlerPickerGames.First(g => g.AppId == 440u);
            var portal2 = vm.FilteredIdlerPickerGames.First(g => g.AppId == 620u);

            vm.TogglePickerGameSelectionCommand.Execute(tf2);
            vm.TogglePickerGameSelectionCommand.Execute(portal2);
            Assert.Equal(2, vm.SelectedPickerCount);

            await vm.StartSelectedIdlerGamesCommand.ExecuteAsync(null);
            Assert.Equal(2, vm.ActiveIdlerCount);
            Assert.Equal(0, vm.SelectedPickerCount);
            Assert.Equal(30, vm.RemainingIdlerSlots);
            Assert.Contains(vm.ActiveIdlerSessions, s => s.AppId == 440u && s.AutoStopAfter == TimeSpan.FromMinutes(90));

            // Save preset from active sessions
            vm.NewPresetNameText = "Co-op Pair";
            vm.SaveIdlerPresetCommand.Execute(null);
            var preset = Assert.Single(vm.SavedIdlerPresets);
            Assert.Equal("Co-op Pair", preset.Name);
            Assert.Equal(2, preset.AppIds.Count);

            // Stop all, then replay preset in 1 click
            await vm.StopAllIdlingCommand.ExecuteAsync(null);
            Assert.Equal(0, vm.ActiveIdlerCount);

            await vm.RunIdlerPresetCommand.ExecuteAsync(preset);
            Assert.Equal(2, vm.ActiveIdlerCount);

            vm.DeleteIdlerPresetCommand.Execute(preset);
            Assert.Empty(vm.SavedIdlerPresets);
        }
        finally
        {
            vm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task BackupExportImportAndDripUnlocker_WorkEndToEnd()
    {
        var (vm, supervisor, dialogs, idler) = CreateViewModel();
        try
        {
            await vm.InitializeAsync();
            await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
            Assert.True(vm.HasSelectedGame);
            Assert.Equal(2, vm.TotalAchievementCount);

            // Export JSON backup
            string backupFile = Path.Combine(_rootDir, "tf2_backup.json");
            dialogs.SavePath = backupFile;
            await vm.ExportBackupCommand.ExecuteAsync(null);
            Assert.True(File.Exists(backupFile));

            // Create modified backup (unlock A_LOCKED, change KILLS stat 10 -> 42) and restore into pending review
            var editedBackup = new GameStatsBackup(
                SchemaVersion: 1,
                AppId: 440u,
                GameName: "Team Fortress 2",
                ExportedAtUtc: DateTimeOffset.UtcNow,
                Achievements: [new AchievementBackupEntry("A_LOCKED", true, null)],
                Stats: [new StatBackupEntry("KILLS", StatKind.Integer, 42, null)]);
            string restoreFile = Path.Combine(_rootDir, "restore.json");
            await File.WriteAllTextAsync(restoreFile, AchievementBackupService.Serialize(editedBackup));

            dialogs.OpenPath = restoreFile;
            await vm.ImportBackupCommand.ExecuteAsync(null);
            Assert.True(vm.HasPendingChanges);
            Assert.True(vm.FilteredAchievements.First(a => a.Id == "A_LOCKED").IsAchieved);
            Assert.Equal("42", vm.FilteredStats.First(s => s.Id == "KILLS").EditValueText);

            // Discard edits & test Drip Unlocker validation + execution
            vm.DiscardChangesCommand.Execute(null);
            Assert.False(vm.HasPendingChanges);

            vm.OpenDripModalCommand.Execute(null);
            Assert.True(vm.IsDripModalOpen);
            Assert.Equal(1, vm.AllLockedCountForDrip);

            vm.DripMinDelaySecondsText = "20";
            vm.DripMaxDelaySecondsText = "5";
            await vm.StartDripUnlockCommand.ExecuteAsync(null);
            Assert.NotNull(vm.DripModalErrorText);
            Assert.True(vm.IsDripModalOpen);

            vm.DripMinDelaySecondsText = "1";
            vm.DripMaxDelaySecondsText = "1";
            await vm.StartDripUnlockCommand.ExecuteAsync(null);

            Assert.False(vm.IsDripModalOpen);
            Assert.False(vm.IsDripUnlockRunning);
            Assert.Equal(2, vm.UnlockedAchievementCount);
            Assert.Contains(supervisor.CommittedPayloads, p => p.Achievements.Any(a => a.Id == "A_LOCKED" && a.Unlock));
        }
        finally
        {
            vm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task SettingsDrawerPreferences_InvokeCallbacksAndPersistCleanly()
    {
        string? appliedAccent = null;
        bool? appliedLowRam = null;

        var locator = new FakeSteamLocator(_steamDir);
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "cache"), new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var vm = new MainViewModel(
            locator,
            new SteamLibraryScanner(),
            supervisor,
            idler,
            new FakeProcessGuard(),
            artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: new AppSettingsStore(_settingsPath),
            dispatchToUi: action => action(),
            applyAccentCallback: preset => appliedAccent = preset,
            applyLowRamCallback: lowRam => appliedLowRam = lowRam,
            searchDebounceMs: 0);

        try
        {
            Assert.Equal("Indigo", appliedAccent);
            Assert.False(appliedLowRam);

            vm.SelectAccentPresetCommand.Execute("Violet");
            vm.LowRamMode = true;
            vm.SetCloseBehaviorCommand.Execute("AlwaysExit");

            Assert.Equal("Violet", appliedAccent);
            Assert.True(appliedLowRam);
            Assert.Equal(CloseBehaviorKind.AlwaysExit, vm.CloseBehavior);

            var persisted = new AppSettingsStore(_settingsPath).Load();
            Assert.Equal("Violet", persisted.AccentPreset);
            Assert.True(persisted.LowRamMode);
            Assert.Equal(CloseBehaviorKind.AlwaysExit, persisted.CloseBehavior);
        }
        finally
        {
            vm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task AchievementSelectMode_TicksEditableRows_RunsBatchActionsAndDrip_AndClearsOnExit()
    {
        var (vm, _, _, idler) = CreateViewModel();
        try
        {
            await vm.InitializeAsync();
            await vm.OpenGameForManagementCommand.ExecuteAsync(440u);

            Assert.False(vm.IsAchievementSelectMode);
            Assert.False(vm.ShowBatchSelectBar);
            Assert.Equal(2, vm.FilteredAchievements.Count);

            // Enable Select Mode -> reveals batch bar cleanly
            vm.ToggleAchievementSelectModeCommand.Execute(null);
            Assert.True(vm.IsAchievementSelectMode);
            Assert.True(vm.ShowBatchSelectBar);

            // Protected rows cannot be selected for batch edits (test guard on AchievementItemViewModel)
            var protectedItem = new AchievementItemViewModel(
                new AchievementState("A_PROT", "Protected", "Server only", false, null, null, true, false, null),
                _ => { });
            protectedItem.IsSelectedForBatch = true;
            Assert.False(protectedItem.IsSelectedForBatch);

            // Clicking an achievement row while in Select Mode toggles its batch tickbox instead of committing/editing IsAchieved directly
            var lockedRow = vm.FilteredAchievements.First(a => a.Id == "A_LOCKED");
            vm.ToggleAchievementItemCommand.Execute(lockedRow);
            Assert.True(lockedRow.IsSelectedForBatch);
            Assert.False(lockedRow.IsAchieved);
            Assert.Equal(1, vm.SelectedBatchCount);
            Assert.Equal(1, vm.SelectedBatchLockedCount);

            // Select All Visible selects all editable visible rows
            vm.SelectAllVisibleAchievementsCommand.Execute(null);
            Assert.Equal(2, vm.SelectedBatchCount);
            Assert.Equal(1, vm.SelectedBatchLockedCount);

            // Open Drip for Selected sets target directly to SelectedBatch
            vm.OpenDripForSelectedCommand.Execute(null);
            Assert.True(vm.IsDripModalOpen);
            Assert.Equal(DripTargetKind.SelectedBatch, vm.DripTarget);
            vm.CloseDripModalCommand.Execute(null);

            // Batch Unlock stages changes on ticked rows
            vm.BatchUnlockSelectedCommand.Execute(null);
            Assert.True(lockedRow.IsAchieved);
            Assert.True(lockedRow.IsDirty);
            Assert.True(vm.HasPendingChanges);

            // Batch Lock stages lock on ticked rows
            vm.BatchLockSelectedCommand.Execute(null);
            Assert.False(lockedRow.IsAchieved);

            // Exiting Select Mode clears tickboxes automatically
            vm.ToggleAchievementSelectModeCommand.Execute(null);
            Assert.False(vm.IsAchievementSelectMode);
            Assert.Equal(0, vm.SelectedBatchCount);
            Assert.All(vm.FilteredAchievements, a => Assert.False(a.IsSelectedForBatch));
        }
        finally
        {
            vm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task CrossPlatformUiHints_EmptyStates_AndManualUpdateStatusText_WorkCleanly()
    {
        var locator = new FakeSteamLocator(_steamDir);
        var supervisor = new FakeWorkerSupervisor();
        var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "cache"), new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"tag_name":"v0.0.1","html_url":"https://github.com/efeartn/Tally/releases","body":"","assets":[]}""", System.Text.Encoding.UTF8, "application/json"),
        });
        using var updateSvc = new GitHubUpdateService(
            TallyInstallKind.MacAppBundle,
            "https://example.test/latest",
            _rootDir,
            handler,
            new UpdatePlatform("osx", "arm64"));

        var macVm = new MainViewModel(
            locator,
            new SteamLibraryScanner(),
            supervisor,
            idler,
            new FakeProcessGuard(),
            artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: new AppSettingsStore(_settingsPath),
            updateService: updateSvc,
            dispatchToUi: action => action(),
            searchDebounceMs: 0,
            isMacOsOverride: true);

        try
        {
            Assert.True(macVm.IsMacOsPlatform);
            Assert.False(macVm.ShowCustomWindowControls);
            Assert.Equal("⌘ K", macVm.QuickSwitcherShortcutBadge);
            Assert.Contains("⌘F", macVm.LibrarySearchWatermark);
            Assert.Contains("⌘+Enter", macVm.QuickSwitcherFooterHint);
            Assert.Contains("⌘K", macVm.EmptyManagerHintText);
            Assert.Contains("⌘R", macVm.RefreshShortcutTooltip);
            Assert.Equal("App Bundle · macOS Apple Silicon", macVm.InstallModeBadge);
            Assert.True(macVm.HasNoActiveIdlerSessions);
            Assert.Equal("Start Idling", macVm.SelectedGameIdlerButtonText);

            await macVm.InitializeAsync();
            macVm.OpenQuickSwitcherCommand.Execute(null);
            Assert.False(macVm.HasQuickSwitcherEmpty);
            macVm.QuickSwitcherQuery = "nonexistent_game_xyz";
            Assert.True(macVm.HasQuickSwitcherEmpty);
            Assert.Equal("Idle", new QuickSwitcherItem(440, "TF2", "AppID 440", false, false).IdleButtonText);
            Assert.Equal("Stop", new QuickSwitcherItem(440, "TF2", "AppID 440", false, true).IdleButtonText);
            macVm.CloseQuickSwitcherCommand.Execute(null);

            await macVm.CheckForUpdatesCommand.ExecuteAsync(null);
            Assert.Contains("up to date", macVm.UpdateStatusText ?? string.Empty, StringComparison.OrdinalIgnoreCase);

            await macVm.OpenGameForManagementCommand.ExecuteAsync(440u);
            Assert.False(macVm.HasNoAchievementsLoaded);
            Assert.False(macVm.HasNoStatsLoaded);

            await macVm.ToggleIdleGameCommand.ExecuteAsync(440u);
            Assert.Equal("Stop Idling", macVm.SelectedGameIdlerButtonText);
            Assert.False(macVm.HasNoActiveIdlerSessions);
        }
        finally
        {
            macVm.Dispose();
            await idler.DisposeAsync();
        }
    }

    [Fact]
    public async Task V080Features_PersistSortTimerCopyFolderPendingRevertQuickSwitcherAndHeaderContinuity()
    {
        string installDir = Path.Combine(_rootDir, "steamapps", "common", "TF2");
        Directory.CreateDirectory(installDir);
        string manifest440 = "\"AppState\" { \"appid\" \"440\" \"name\" \"Team Fortress 2\" \"installdir\" \"TF2\" \"LastPlayed\" \"1700000000\" }";
        string manifest620 = "\"AppState\" { \"appid\" \"620\" \"name\" \"Portal 2\" \"installdir\" \"Portal2\" \"LastPlayed\" \"1700000100\" }";
        string manifest730 = "\"AppState\" { \"appid\" \"730\" \"name\" \"Counter-Strike 2\" \"installdir\" \"CS2\" \"LastPlayed\" \"1700000200\" }";
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_440.acf"), manifest440);
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_620.acf"), manifest620);
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_730.acf"), manifest730);

        string settingsPath = Path.Combine(_rootDir, "v080_settings.json");
        string? copied = null;
        string? openedFolder = null;
        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "art"), new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        var store = new AppSettingsStore(settingsPath);
        using var vm = new MainViewModel(
            new FakeSteamLocator(_rootDir),
            new SteamLibraryScanner(),
            supervisor,
            idler,
            new FakeProcessGuard(),
            artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: store,
            searchDebounceMs: 0,
            openExternal: path => openedFolder = path,
            copyToClipboard: text => { copied = text; return Task.CompletedTask; });

        await vm.InitializeAsync();

        // Persist LibrarySort & DefaultAutoStopMinutes
        vm.SetLibrarySortCommand.Execute("Name");
        vm.SetDefaultAutoStopMinutesCommand.Execute("120");
        var saved = store.Load();
        Assert.Equal("Name", saved.LibrarySort);
        Assert.Equal(120, saved.DefaultAutoStopMinutes);

        // Copy AppID & Open Install Folder
        await vm.CopyAppIdCommand.ExecuteAsync(440u);
        Assert.Equal("440", copied);
        vm.OpenGameInstallFolderCommand.Execute(440u);
        Assert.Equal(installDir, openedFolder);

        // Missing folder shows error banner without crashing
        vm.OpenGameInstallFolderCommand.Execute(620u);
        Assert.Contains("Install folder not found", vm.ErrorBannerText);
        vm.DismissErrorBannerCommand.Execute(null);

        // Quick Switcher hides hidden apps, puts favorites first, ranks prefix ahead of substring, allows exact AppID
        vm.ToggleFavoriteGameCommand.Execute(440u);
        vm.ToggleHideGameCommand.Execute(730u);
        vm.OpenQuickSwitcherCommand.Execute(null);
        Assert.Equal(440u, vm.QuickSwitcherResults[0].AppId);
        Assert.DoesNotContain(vm.QuickSwitcherResults, r => r.AppId == 730u);
        vm.QuickSwitcherQuery = "730";
        Assert.Equal(730u, vm.QuickSwitcherResults[0].AppId);
        Assert.True(vm.QuickSwitcherResults[0].IsManualEntry);
        vm.CloseQuickSwitcherCommand.Execute(null);

        // Reload into a fresh VM to confirm persistence across restarts
        using var vm2 = new MainViewModel(
            new FakeSteamLocator(_rootDir),
            new SteamLibraryScanner(),
            supervisor,
            idler,
            new FakeProcessGuard(),
            artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta.json")),
            settingsStore: store,
            searchDebounceMs: 0);
        Assert.Equal(LibrarySortKind.Name, vm2.LibrarySort);
        Assert.Equal(120, vm2.SelectedDefaultAutoStopMinutes);

        // Pending filter, Invert, RevertAchievement & RevertStat
        await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
        vm.FilteredAchievements[0].IsAchieved = true;
        vm.FilteredStats[0].EditValueText = "50";
        Assert.Equal(1, vm.PendingAchievementCount);
        Assert.Equal("Pending (1)", vm.PendingFilterChipText);
        Assert.True(vm.ShowPendingAchievementFilter);
        vm.AchievementFilter = AchievementFilterKind.Pending;
        Assert.Single(vm.FilteredAchievements);

        // Revert single achievement without touching pending stat
        vm.RevertAchievementCommand.Execute(vm.FilteredAchievements[0]);
        Assert.Equal(0, vm.PendingAchievementCount);
        Assert.True(vm.HasPendingChanges);
        vm.RevertStatCommand.Execute(vm.FilteredStats[0]);
        Assert.False(vm.HasPendingChanges);

        // Invert selection
        vm.AchievementFilter = AchievementFilterKind.All;
        vm.IsAchievementSelectMode = true;
        vm.FilteredAchievements[0].IsSelectedForBatch = true;
        vm.InvertAchievementSelectionCommand.Execute(null);
        Assert.False(vm.FilteredAchievements[0].IsSelectedForBatch);
        Assert.True(vm.FilteredAchievements[1].IsSelectedForBatch);

        // Header path preserved across timer update for manual AppID session
        await vm.ToggleIdleGameCommand.ExecuteAsync(999999u);
        vm.ActiveIdlerSessions[0].HeaderImagePath = "cached_manual.jpg";
        vm.ActiveIdlerSessions[0].ExtendAutoStopMinutesCommand.Execute("30");
        Assert.Equal("cached_manual.jpg", vm.ActiveIdlerSessions[0].HeaderImagePath);
        Assert.NotNull(vm.ActiveIdlerSessions[0].AutoStopAtUtc);
    }

    [Fact]
    public async Task V090Features_CanExecuteStatesBatchStagedCountsPendingResetAndAutoStopLabel()
    {
        Directory.CreateDirectory(Path.Combine(_rootDir, "steamapps"));
        string manifest440 = "\"AppState\" { \"appid\" \"440\" \"name\" \"Team Fortress 2\" \"installdir\" \"TF2\" }";
        string manifest620 = "\"AppState\" { \"appid\" \"620\" \"name\" \"Portal 2\" \"installdir\" \"Portal2\" }";
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_440.acf"), manifest440);
        File.WriteAllText(Path.Combine(_rootDir, "steamapps", "appmanifest_620.acf"), manifest620);

        var supervisor = new FakeWorkerSupervisor();
        await using var idler = new IdlerCoordinator(supervisor);
        using var artwork = new LocalArtworkCacheService(Path.Combine(_rootDir, "art9"), new StubHttpHandler(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        using var vm = new MainViewModel(
            new FakeSteamLocator(_rootDir),
            new SteamLibraryScanner(),
            supervisor,
            idler,
            new FakeProcessGuard(),
            artwork,
            metadataCache: new LocalMetadataCache(Path.Combine(_rootDir, "meta9.json")),
            settingsStore: new AppSettingsStore(Path.Combine(_rootDir, "settings9.json")),
            searchDebounceMs: 0);

        await vm.InitializeAsync();

        // ActiveDefaultAutoStopLabel formatting
        vm.SetDefaultAutoStopMinutesCommand.Execute("0");
        Assert.Equal("Off", vm.ActiveDefaultAutoStopLabel);
        vm.SetDefaultAutoStopMinutesCommand.Execute("30");
        Assert.Equal("30m", vm.ActiveDefaultAutoStopLabel);
        vm.SetDefaultAutoStopMinutesCommand.Execute("60");
        Assert.Equal("1h", vm.ActiveDefaultAutoStopLabel);
        vm.SetDefaultAutoStopMinutesCommand.Execute("90");
        Assert.Equal("1h 30m", vm.ActiveDefaultAutoStopLabel);
        vm.SetDefaultAutoStopMinutesCommand.Execute("120");
        Assert.Equal("2h", vm.ActiveDefaultAutoStopLabel);

        // StopAll & ClearIdlerPickerSelection CanExecute states
        Assert.False(vm.StopAllIdlingCommand.CanExecute(null));
        Assert.False(vm.ClearIdlerPickerSelectionCommand.CanExecute(null));
        vm.TogglePickerGameSelectionCommand.Execute(vm.FilteredGames[0]);
        Assert.True(vm.ClearIdlerPickerSelectionCommand.CanExecute(null));
        vm.ClearIdlerPickerSelectionCommand.Execute(null);
        Assert.False(vm.ClearIdlerPickerSelectionCommand.CanExecute(null));

        await vm.ToggleIdleGameCommand.ExecuteAsync(440u);
        Assert.True(vm.StopAllIdlingCommand.CanExecute(null));
        await vm.StopAllIdlingCommand.ExecuteAsync(null);
        Assert.False(vm.StopAllIdlingCommand.CanExecute(null));

        // ClearAchievementSelection CanExecute & accurate newly-staged count
        await vm.OpenGameForManagementCommand.ExecuteAsync(440u);
        vm.IsAchievementSelectMode = true;
        Assert.False(vm.ClearAchievementSelectionCommand.CanExecute(null));
        vm.SelectAllVisibleAchievementsCommand.Execute(null);
        Assert.True(vm.ClearAchievementSelectionCommand.CanExecute(null));
        vm.BatchUnlockSelectedCommand.Execute(null);
        Assert.Equal("Staged unlock for 1 selected achievement.", vm.StatusFeedbackText);

        // Switching games resets Pending filter to All
        vm.AchievementFilter = AchievementFilterKind.Pending;
        await vm.OpenGameForManagementCommand.ExecuteAsync(620u);
        Assert.Equal(AchievementFilterKind.All, vm.AchievementFilter);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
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
            // Ignore cleanup failure.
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

    private sealed class FakeFileDialogService : IFileDialogService
    {
        public string? SavePath { get; set; }
        public string? OpenPath { get; set; }
        public Task<string?> ShowSaveJsonDialogAsync(string title, string defaultFileName, string? initialDirectory = null)
            => Task.FromResult(SavePath);
        public Task<string?> ShowOpenJsonDialogAsync(string title, string? initialDirectory = null)
            => Task.FromResult(OpenPath);
    }

    private sealed class FakeWorkerSupervisor : IWorkerSupervisor
    {
        private readonly HashSet<uint> _active = [];
        public IReadOnlyCollection<uint> ActiveAppIds => _active;
        public List<StatsCommitPayload> CommittedPayloads { get; } = [];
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

        public Task StopAllWorkersAsync(CancellationToken ct = default)
        {
            _active.Clear();
            return Task.CompletedTask;
        }

        public Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default)
        {
            _active.Add(appId);
            return Task.FromResult(new GameStatsSnapshot(
                appId,
                "Team Fortress 2",
                "english",
                true,
                [
                    new AchievementState("A_LOCKED", "First Win", "Win a match", false, null, null, false, false, null),
                    new AchievementState("A_DONE", "Tutorial", "Complete setup", false, null, null, false, true, DateTimeOffset.UnixEpoch),
                ],
                [
                    new StatState("KILLS", "Kills", StatKind.Integer, 0, 1000, 0, 0, false, false, 0, false, 10, null),
                ]));
        }

        public Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default)
        {
            CommittedPayloads.Add(payload);
            return Task.FromResult(new CommitStatsResult(true, null, payload.Achievements.Count, payload.IntStats.Count + payload.FloatStats.Count));
        }

        public Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default) =>
            Task.FromResult(new CommitStatsResult(true, null, 0, 0));

        public bool IsWorkerPid(int processId) => false;

        public ValueTask DisposeAsync()
        {
            _active.Clear();
            return ValueTask.CompletedTask;
        }
    }
}
