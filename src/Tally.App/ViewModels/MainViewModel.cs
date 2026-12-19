using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tally.App.Converters;
using Tally.App.Themes;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;
using Tally.Core.Services;
using Tally.Core.Settings;
using Tally.Core.Updates;

namespace Tally.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ISteamLocator _steamLocator;
    private readonly SteamLibraryScanner _libraryScanner;
    private readonly IWorkerSupervisor _workerSupervisor;
    private readonly IdlerCoordinator _idlerCoordinator;
    private readonly IGameProcessGuard _processGuard;
    private readonly IArtworkCacheService _artworkCache;
    private readonly ISteamMetadataResolver? _metadataResolver;
    private readonly LocalMetadataCache _metadataCache;
    private readonly AppSettingsStore _settingsStore;
    private readonly IUpdateService? _updateService;
    private readonly IUpdateApplier? _updateApplier;
    private readonly ITimeProvider _timeProvider;
    private readonly Action<Action> _dispatchToUi;
    private readonly IFileDialogService? _fileDialogService;
    private readonly Action<string>? _applyAccentCallback;
    private readonly Action<bool>? _applyLowRamCallback;
    private readonly Action? _clearImageMemoryCacheCallback;
    private readonly Action<string> _openFolder;
    private readonly Action<string> _openExternal;
    private readonly int _searchDebounceMs;
    private readonly AchievementSessionEditor _sessionEditor = new();

    private readonly List<GameItemViewModel> _allGames = [];
    private readonly Dictionary<uint, GameItemViewModel> _gamesByAppId = [];
    private IReadOnlyList<SteamGame> _gameModelsSnapshot = [];
    private readonly List<AchievementItemViewModel> _allAchievements = [];
    private readonly List<StatItemViewModel> _allStats = [];
    private readonly HashSet<uint> _favoriteAppIds = [];
    private readonly HashSet<uint> _hiddenAppIds = [];

    private AppSettings _settings;
    private Dictionary<uint, SteamAppMetadata> _knownMetadata = [];
    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _headerLoadCts;
    private CancellationTokenSource? _gameLoadCts;
    private CancellationTokenSource? _metadataCts;
    private CancellationTokenSource? _updateCheckCts;
    private CancellationTokenSource? _updateCts;
    private CancellationTokenSource? _libraryDebounceCts;
    private CancellationTokenSource? _achievementDebounceCts;
    private CancellationTokenSource? _statsDebounceCts;
    private CancellationTokenSource? _idlerPickerDebounceCts;
    private CancellationTokenSource? _dripUnlockCts;

    private string? _steamInstallPath;
    private uint? _activeManagerAppId;
    private int _gameLoadSequence;
    private int _isPollingEnvironment;
    private int _isUpdateCheckInFlight;
    private bool _hasLoadedSnapshot;
    private bool _hasResolvedMetadataThisSession;
    private bool _suppressSectionSideEffects;
    private bool _disposed;

    public MainViewModel(
        ISteamLocator steamLocator,
        SteamLibraryScanner libraryScanner,
        IWorkerSupervisor workerSupervisor,
        IdlerCoordinator idlerCoordinator,
        IGameProcessGuard processGuard,
        IArtworkCacheService artworkCache,
        ISteamMetadataResolver? metadataResolver = null,
        LocalMetadataCache? metadataCache = null,
        AppSettingsStore? settingsStore = null,
        IUpdateService? updateService = null,
        IUpdateApplier? updateApplier = null,
        ITimeProvider? timeProvider = null,
        Action<Action>? dispatchToUi = null,
        IFileDialogService? fileDialogService = null,
        Action<string>? applyAccentCallback = null,
        Action<bool>? applyLowRamCallback = null,
        Action? clearImageMemoryCacheCallback = null,
        int searchDebounceMs = 120,
        bool? isMacOsOverride = null,
        Action<string>? openFolder = null,
        Action<string>? openExternal = null)
    {
        _steamLocator = steamLocator ?? throw new ArgumentNullException(nameof(steamLocator));
        _libraryScanner = libraryScanner ?? throw new ArgumentNullException(nameof(libraryScanner));
        _workerSupervisor = workerSupervisor ?? throw new ArgumentNullException(nameof(workerSupervisor));
        _idlerCoordinator = idlerCoordinator ?? throw new ArgumentNullException(nameof(idlerCoordinator));
        _processGuard = processGuard ?? throw new ArgumentNullException(nameof(processGuard));
        _artworkCache = artworkCache ?? throw new ArgumentNullException(nameof(artworkCache));
        _metadataResolver = metadataResolver;
        _metadataCache = metadataCache ?? new LocalMetadataCache();
        _settingsStore = settingsStore ?? new AppSettingsStore();
        _updateService = updateService;
        _updateApplier = updateApplier;
        _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
        _dispatchToUi = dispatchToUi ?? (action => action());
        _fileDialogService = fileDialogService;
        _applyAccentCallback = applyAccentCallback;
        _applyLowRamCallback = applyLowRamCallback;
        _clearImageMemoryCacheCallback = clearImageMemoryCacheCallback;
        _openFolder = openFolder ?? (path => OpenExternal(Directory.CreateDirectory(path).FullName));
        _openExternal = openExternal ?? OpenExternal;
        _searchDebounceMs = Math.Max(0, searchDebounceMs);
        IsMacOsPlatform = isMacOsOverride ?? OperatingSystem.IsMacOS();

        _settings = _settingsStore.Load();
        _useGridView = _settings.UseGridView;
        _autoCheckUpdates = _settings.AutoCheckUpdates;
        _selectedAccentPreset = ThemeAccentManager.NormalizePreset(_settings.AccentPreset);
        _lowRamMode = _settings.LowRamMode;
        _closeBehavior = _settings.CloseBehavior;
        if (Enum.TryParse<AchievementSortKind>(_settings.AchievementSort, ignoreCase: true, out var savedSort))
        {
            _achievementSort = savedSort;
        }

        if (_settings.FavoriteAppIds is not null)
        {
            foreach (uint appId in _settings.FavoriteAppIds)
            {
                if (appId > 0) _favoriteAppIds.Add(appId);
            }
        }

        if (_settings.HiddenAppIds is not null)
        {
            foreach (uint appId in _settings.HiddenAppIds)
            {
                if (appId > 0) _hiddenAppIds.Add(appId);
            }
        }

        if (_settings.IdlerPresets is not null)
        {
            foreach (var preset in _settings.IdlerPresets)
            {
                if (!string.IsNullOrWhiteSpace(preset.Name) && preset.AppIds is { Count: > 0 })
                {
                    SavedIdlerPresets.Add(new IdlerPresetViewModel(preset.Name.Trim(), preset.AppIds, Math.Max(0, preset.AutoStopMinutes)));
                }
            }
        }
        HasSavedPresets = SavedIdlerPresets.Count > 0;

        _applyLowRamCallback?.Invoke(_lowRamMode);
        _applyAccentCallback?.Invoke(_selectedAccentPreset);
        UpdateFavoriteHiddenCounts();

        AppVersionText = ResolveAppVersionText();
        string platformDisplay = _updateService is GitHubUpdateService ghUpdate
            ? ghUpdate.TargetPlatform.DisplayName
            : UpdatePlatform.Current.DisplayName;
        string modeLabel = _updateService?.CurrentInstallKind switch
        {
            TallyInstallKind.Setup => "Setup",
            TallyInstallKind.AppImage => "AppImage",
            TallyInstallKind.MacAppBundle => "App Bundle",
            _ => "Portable",
        };
        InstallModeBadge = $"{modeLabel} · {platformDisplay}";
        _idlerCoordinator.SessionsChanged += OnIdlerSessionsChanged;
    }

    public bool IsMacOsPlatform { get; }
    public bool ShowCustomWindowControls => !IsMacOsPlatform;
    public string QuickSwitcherShortcutBadge => IsMacOsPlatform ? "⌘ K" : "Ctrl K";
    public string LibrarySearchWatermark => IsMacOsPlatform ? "Search library... (⌘F)" : "Search library... (Ctrl+F)";
    public string AchievementSearchWatermark => IsMacOsPlatform ? "Search achievements... (⌘F)" : "Search achievements... (Ctrl+F)";
    public string StatsSearchWatermark => IsMacOsPlatform ? "Search stats by display name or API ID... (⌘F)" : "Search stats by display name or API ID... (Ctrl+F)";
    public string IdlerPickerSearchWatermark => IsMacOsPlatform ? "Filter games for multi-idling... (⌘F)" : "Filter games for multi-idling... (Ctrl+F)";
    public string QuickSwitcherFooterHint => IsMacOsPlatform
        ? "Enter: Open Manager   •   ⌘+Enter: Toggle Idle   •   Esc: Close"
        : "Enter: Open Manager   •   Ctrl+Enter: Toggle Idle   •   Esc: Close";
    public string EmptyManagerHintText => IsMacOsPlatform
        ? "Pick a game from your Library, press ⌘K to jump quickly, or load any Steam AppID below."
        : "Pick a game from your Library, press Ctrl+K to jump quickly, or load any Steam AppID below.";
    public string RefreshShortcutTooltip => IsMacOsPlatform
        ? "Click to refresh Steam status & library (⌘R / F5)"
        : "Click to refresh Steam status & library (F5)";

    public string AppVersionText { get; }
    public string InstallModeBadge { get; }
    public IReadOnlyList<AccentPresetInfo> AccentPresets => ThemeAccentManager.Presets;

    public BulkObservableCollection<GameItemViewModel> FilteredGames { get; } = [];
    public BulkObservableCollection<GameRowGroup> FilteredGameRows { get; } = [];
    public BulkObservableCollection<GameItemViewModel> FilteredIdlerPickerGames { get; } = [];
    public ObservableCollection<IdlerPresetViewModel> SavedIdlerPresets { get; } = [];
    public BulkObservableCollection<AchievementItemViewModel> FilteredAchievements { get; } = [];
    public BulkObservableCollection<StatItemViewModel> FilteredStats { get; } = [];
    public BulkObservableCollection<IdlerSessionViewModel> ActiveIdlerSessions { get; } = [];
    public BulkObservableCollection<QuickSwitcherItem> QuickSwitcherResults { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowManagerFooter))]
    private AppSection _activeSection = AppSection.Library;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBatchSelectBar))]
    private ManagerSubTabKind _managerSubTab = ManagerSubTabKind.Achievements;

    [ObservableProperty]
    private bool _isSteamInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartDripUnlockCommand))]
    private bool _isSteamConnected;

    [ObservableProperty]
    private string _steamStatusText = "Checking Steam...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyPropertyChangedFor(nameof(HasAnyBanner))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartDripUnlockCommand))]
    private bool _hasRunningGameWarning;

    [ObservableProperty]
    private bool _hasVacWarning;

    [ObservableProperty]
    private string? _runningGameWarningMessage;

    [ObservableProperty]
    private string _librarySearchQuery = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHiddenFilterActive))]
    private LibraryFilterKind _libraryFilter = LibraryFilterKind.Games;

    [ObservableProperty]
    private LibrarySortKind _librarySort = LibrarySortKind.Default;

    [ObservableProperty]
    private string _libraryFilterStatusText = "Scanning Steam library...";

    [ObservableProperty]
    private bool _useGridView;

    [ObservableProperty]
    private int _gridColumns = 4;

    [ObservableProperty]
    private bool _isResolvingMetadata;

    [ObservableProperty]
    private string _manualAppIdText = string.Empty;

    [ObservableProperty]
    private string _librarySummaryText = "Scanning Steam library...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHiddenGames))]
    private int _hiddenGamesCount;

    [ObservableProperty]
    private int _favoriteGamesCount;

    [ObservableProperty]
    private bool _isHiddenFilterEmpty;

    [ObservableProperty]
    private string _libraryEmptyTitle = "No matching games found";

    [ObservableProperty]
    private string _libraryEmptySubtitle = "Adjust your search/filter or enter any Steam AppID in the top bar.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedGame))]
    [NotifyPropertyChangedFor(nameof(SelectedGameAppIdText))]
    [NotifyPropertyChangedFor(nameof(ShowBatchSelectBar))]
    [NotifyPropertyChangedFor(nameof(HasNoAchievementsLoaded))]
    [NotifyPropertyChangedFor(nameof(HasNoStatsLoaded))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(UnlockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(LockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripModalCommand))]
    private uint _selectedGameAppId;

    [ObservableProperty]
    private string _selectedGameTitle = "Select a game";

    [ObservableProperty]
    private string? _selectedGameHeaderPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedGameIdlerButtonText))]
    private bool _isSelectedGameIdling;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBatchSelectBar))]
    [NotifyPropertyChangedFor(nameof(HasNoAchievementsLoaded))]
    [NotifyPropertyChangedFor(nameof(HasNoStatsLoaded))]
    [NotifyCanExecuteChangedFor(nameof(UnlockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(LockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripModalCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchUnlockSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchLockSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripForSelectedCommand))]
    private bool _isLoadingGame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowManagerFooter))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    private bool _isCommitting;

    [ObservableProperty]
    private string _achievementSearchQuery = string.Empty;

    [ObservableProperty]
    private string _statsSearchQuery = string.Empty;

    [ObservableProperty]
    private AchievementFilterKind _achievementFilter = AchievementFilterKind.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AchievementSortIndex))]
    private AchievementSortKind _achievementSort;

    public int AchievementSortIndex
    {
        get => (int)AchievementSort;
        set
        {
            if (Enum.IsDefined((AchievementSortKind)value))
            {
                AchievementSort = (AchievementSortKind)value;
            }
        }
    }

    public string AchievementMatchText => $"Showing {FilteredAchievements.Count} of {_allAchievements.Count}";
    public string StatsMatchText => $"Showing {FilteredStats.Count} of {_allStats.Count}";

    [ObservableProperty]
    private string _idlerPickerMatchText = "Showing 0 of 0";

    [ObservableProperty]
    private bool _revealHiddenAchievements;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBatchSelectBar))]
    private bool _isAchievementSelectMode;

    private bool _suppressBatchSelectionCountUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedBatchAchievements))]
    [NotifyPropertyChangedFor(nameof(BatchUnlockButtonText))]
    [NotifyPropertyChangedFor(nameof(BatchLockButtonText))]
    [NotifyPropertyChangedFor(nameof(BatchSelectionSummaryText))]
    [NotifyCanExecuteChangedFor(nameof(BatchUnlockSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchLockSelectedCommand))]
    private int _selectedBatchCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedBatchLocked))]
    [NotifyPropertyChangedFor(nameof(BatchDripButtonText))]
    [NotifyPropertyChangedFor(nameof(BatchSelectionSummaryText))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripForSelectedCommand))]
    private int _selectedBatchLockedCount;

    [ObservableProperty]
    private string _achievementSummaryText = string.Empty;

    [ObservableProperty]
    private int _unlockedAchievementCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyAchievements))]
    [NotifyPropertyChangedFor(nameof(HasNoAchievementsLoaded))]
    private int _totalAchievementCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyStats))]
    [NotifyPropertyChangedFor(nameof(HasNoStatsLoaded))]
    private int _totalStatCount;

    [ObservableProperty]
    private bool _hasFilteredAchievementsEmpty;

    [ObservableProperty]
    private bool _hasFilteredStatsEmpty;

    public bool HasAnyAchievements => TotalAchievementCount > 0;
    public bool HasAnyStats => TotalStatCount > 0;

    [ObservableProperty]
    private double _unlockProgressPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowManagerFooter))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(DiscardChangesCommand))]
    private bool _hasPendingChanges;

    [ObservableProperty]
    private string _pendingSummaryText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    private bool _hasStatValidationErrors;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowManagerFooter))]
    private string? _statusFeedbackText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyBanner))]
    private string? _errorBannerText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdlerCapacityText))]
    [NotifyPropertyChangedFor(nameof(RemainingIdlerSlots))]
    [NotifyPropertyChangedFor(nameof(HasActiveIdlerSessions))]
    [NotifyPropertyChangedFor(nameof(HasNoActiveIdlerSessions))]
    [NotifyCanExecuteChangedFor(nameof(StartSelectedIdlerGamesCommand))]
    private int _activeIdlerCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomAutoStopActive))]
    [NotifyPropertyChangedFor(nameof(ActiveDefaultAutoStopLabel))]
    private int _selectedDefaultAutoStopMinutes;

    [ObservableProperty]
    private string _customAutoStopMinutesText = string.Empty;

    [ObservableProperty]
    private string _idlerManualAppIdText = string.Empty;

    [ObservableProperty]
    private string _idlerPickerSearchQuery = string.Empty;

    [ObservableProperty]
    private IdlerPickerFilterKind _idlerPickerFilter = IdlerPickerFilterKind.Games;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedPickerGames))]
    [NotifyPropertyChangedFor(nameof(StartSelectedButtonText))]
    [NotifyCanExecuteChangedFor(nameof(StartSelectedIdlerGamesCommand))]
    private int _selectedPickerCount;

    [ObservableProperty]
    private bool _hasFilteredIdlerPickerEmpty;

    [ObservableProperty]
    private string _newPresetNameText = string.Empty;

    [ObservableProperty]
    private bool _hasSavedPresets;

    // Drip Achievement Unlocker state
    [ObservableProperty]
    private bool _isDripModalOpen;

    [ObservableProperty]
    private DripTargetKind _dripTarget = DripTargetKind.AllLocked;

    [ObservableProperty]
    private string _dripMinDelaySecondsText = "15";

    [ObservableProperty]
    private string _dripMaxDelaySecondsText = "45";

    [ObservableProperty]
    private bool _dripShuffleOrder = true;

    [ObservableProperty]
    private string? _dripModalErrorText;

    [ObservableProperty]
    private int _pendingUnlockCountForDrip;

    [ObservableProperty]
    private int _selectedBatchCountForDrip;

    [ObservableProperty]
    private int _filteredLockedCountForDrip;

    [ObservableProperty]
    private int _allLockedCountForDrip;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowBatchSelectBar))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(UnlockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(LockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportBackupCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripModalCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchUnlockSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(BatchLockSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenDripForSelectedCommand))]
    private bool _isDripUnlockRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DripPauseButtonLabel))]
    private bool _isDripUnlockPaused;

    [ObservableProperty]
    private int _dripCompletedCount;

    [ObservableProperty]
    private int _dripTotalCount;

    [ObservableProperty]
    private double _dripProgressPercent;

    [ObservableProperty]
    private string _dripStatusText = string.Empty;

    // Compact Settings Drawer state
    [ObservableProperty]
    private bool _isSettingsDrawerOpen;

    [ObservableProperty]
    private string _diskArtworkSizeText = "Calculating…";

    [ObservableProperty]
    private string? _storageStatusText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearDiskArtworkCacheCommand))]
    private bool _isMeasuringArtwork;

    [ObservableProperty]
    private string _selectedAccentPreset = ThemeAccentManager.DefaultPresetName;

    [ObservableProperty]
    private bool _lowRamMode;

    [ObservableProperty]
    private CloseBehaviorKind _closeBehavior = CloseBehaviorKind.SmartTrayWhenIdling;

    [ObservableProperty]
    private bool _isQuickSwitcherOpen;

    [ObservableProperty]
    private string _quickSwitcherQuery = string.Empty;

    [ObservableProperty]
    private int _selectedQuickSwitcherIndex;

    public bool HasQuickSwitcherEmpty => QuickSwitcherResults.Count == 0;

    [ObservableProperty]
    private bool _isResetConfirmationOpen;

    [ObservableProperty]
    private bool _confirmResetIncludeAchievements;

    // Auto-update state
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAvailableUpdate))]
    [NotifyPropertyChangedFor(nameof(UpdateAssetSizeText))]
    [NotifyPropertyChangedFor(nameof(UpdateActionLabel))]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndApplyUpdateCommand))]
    private UpdateInfo? _availableUpdate;

    [ObservableProperty]
    private bool _isUpdateModalOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _isCheckingForUpdates;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadAndApplyUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseUpdateModalCommand))]
    [NotifyCanExecuteChangedFor(nameof(SkipAvailableUpdateCommand))]
    [NotifyCanExecuteChangedFor(nameof(CheckForUpdatesCommand))]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private double _updateDownloadProgress;

    [ObservableProperty]
    private string? _updateStatusText;

    [ObservableProperty]
    private bool _autoCheckUpdates;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyBanner))]
    private string? _globalNoticeText;

    public bool HasSelectedGame => SelectedGameAppId > 0;
    public bool HasAnyBanner => HasRunningGameWarning || !string.IsNullOrWhiteSpace(GlobalNoticeText) || !string.IsNullOrWhiteSpace(ErrorBannerText);
    public bool HasBlockingModalOpen => IsUpdateModalOpen || IsResetConfirmationOpen || IsDripModalOpen;
    public bool HasDismissibleOverlayOrMode => (IsUpdateModalOpen && !IsDownloadingUpdate) || IsResetConfirmationOpen || IsDripModalOpen || IsQuickSwitcherOpen || IsSettingsDrawerOpen || IsAchievementSelectMode;
    public string SelectedGameIdlerButtonText => IsSelectedGameIdling ? "Stop Idling" : "Start Idling";
    public bool HasActiveIdlerSessions => ActiveIdlerCount > 0;
    public bool HasNoActiveIdlerSessions => ActiveIdlerCount == 0;
    public bool HasNoAchievementsLoaded => HasSelectedGame && !IsLoadingGame && TotalAchievementCount == 0;
    public bool HasNoStatsLoaded => HasSelectedGame && !IsLoadingGame && TotalStatCount == 0;
    public int RemainingIdlerSlots => Math.Max(0, IdlerCoordinator.MaxConcurrentSessions - ActiveIdlerCount);
    public bool HasSelectedPickerGames => SelectedPickerCount > 0;
    public string StartSelectedButtonText => SelectedPickerCount > 0 ? $"Start Selected ({SelectedPickerCount})" : "Start Selected";
    public bool IsCustomAutoStopActive => SelectedDefaultAutoStopMinutes > 0 && SelectedDefaultAutoStopMinutes is not (30 or 60 or 120 or 240);
    public string ActiveDefaultAutoStopLabel => SelectedDefaultAutoStopMinutes <= 0 ? "Off" : $"{SelectedDefaultAutoStopMinutes}m";
    public bool HasHiddenGames => HiddenGamesCount > 0;
    public bool IsHiddenFilterActive => LibraryFilter == LibraryFilterKind.Hidden;
    public string SelectedGameAppIdText => SelectedGameAppId > 0 ? $"#{SelectedGameAppId}" : string.Empty;
    public bool ShowBatchSelectBar =>
        IsAchievementSelectMode &&
        HasSelectedGame &&
        !IsLoadingGame &&
        !IsDripUnlockRunning &&
        ManagerSubTab == ManagerSubTabKind.Achievements;
    public bool HasSelectedBatchAchievements => SelectedBatchCount > 0;
    public bool HasSelectedBatchLocked => SelectedBatchLockedCount > 0;
    public string BatchUnlockButtonText => SelectedBatchCount > 0 ? $"Unlock Selected ({SelectedBatchCount})" : "Unlock Selected";
    public string BatchLockButtonText => SelectedBatchCount > 0 ? $"Lock Selected ({SelectedBatchCount})" : "Lock Selected";
    public string BatchDripButtonText => SelectedBatchLockedCount > 0 ? $"Drip Selected ({SelectedBatchLockedCount})" : "Drip Selected";
    public string BatchSelectionSummaryText => SelectedBatchCount == 0
        ? "Tick achievements below to apply batch edits or timed drip unlocks."
        : $"{SelectedBatchCount} ticked ({SelectedBatchLockedCount} locked)";
    public string DripPauseButtonLabel => IsDripUnlockPaused ? "Resume" : "Pause";
    public bool HasAvailableUpdate => AvailableUpdate is not null;
    public bool ShowManagerFooter =>
        ActiveSection == AppSection.Achievements &&
        (HasPendingChanges || IsCommitting || !string.IsNullOrWhiteSpace(StatusFeedbackText));

    public string UpdateAssetSizeText => AvailableUpdate is { AssetSizeBytes: > 0 } u
        ? string.Create(CultureInfo.InvariantCulture, $"{u.AssetSizeBytes / (1024.0 * 1024.0):0.0} MB")
        : string.Empty;

    public string UpdateActionLabel => AvailableUpdate is null
        ? "Download Update"
        : AvailableUpdate.AssetName.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase)
            ? "Download & Open DMG"
            : AvailableUpdate.InstallKind switch
            {
                TallyInstallKind.Setup => "Download & Install Update",
                TallyInstallKind.MacAppBundle => "Download & Open DMG",
                TallyInstallKind.AppImage => "Download & Restart",
                _ when AvailableUpdate.AssetName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) => "Download & Apply Update",
                _ => "Download & Restart",
            };

    public string? CommitBlockedReason =>
        !IsSteamConnected ? "Steam client is offline — start Steam to commit changes." :
        HasRunningGameWarning ? "A game process is running — close all games before committing changes." :
        HasStatValidationErrors ? "Fix stat validation errors before committing." :
        null;

    public string IdlerCapacityText => $"{ActiveIdlerCount} / {IdlerCoordinator.MaxConcurrentSessions}";

    public event EventHandler? MinimizeToTrayRequested;
    public event EventHandler<(int IdlingCount, bool IsSteamConnected)>? TrayStatusChanged;
    public event EventHandler? ExitForUpdateRequested;

    public void Initialize()
    {
        _knownMetadata = _metadataCache.Load();
        PollEnvironmentSync(includeProcessScan: false);
        RefreshLibrary();
        SyncIdlerSessions();
        _ = PollEnvironmentAsync(includeProcessScan: true);
    }

    public void UpdateViewportWidth(double width)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            return;
        }

        int targetCols = width >= 1340 ? 5 : width >= 1040 ? 4 : width >= 780 ? 3 : 2;
        if (targetCols != GridColumns)
        {
            GridColumns = targetCols;
            RebuildGameRows();
        }
    }

    public async Task PollEnvironmentAsync(bool includeProcessScan)
    {
        if (_disposed || Interlocked.CompareExchange(ref _isPollingEnvironment, 1, 0) != 0)
        {
            return;
        }

        try
        {
            var modelsSnapshot = includeProcessScan
                ? _gameModelsSnapshot
                : null;

            var (status, check) = await Task.Run(() =>
            {
                var st = _steamLocator.GetClientStatus();
                RunningGameCheckResult? chk = modelsSnapshot is not null
                    ? _processGuard.CheckRunningGames(modelsSnapshot, _workerSupervisor.IsWorkerPid)
                    : null;
                return (st, chk);
            }).ConfigureAwait(false);

            if (_disposed)
            {
                return;
            }

            _dispatchToUi(() =>
            {
                if (_disposed)
                {
                    return;
                }

                bool wasConnected = IsSteamConnected;
                ApplyEnvironmentResults(status, check);

                if (!wasConnected && IsSteamConnected && !_hasResolvedMetadataThisSession)
                {
                    _ = ResolveLibraryMetadataAsync();
                }
            });
        }
        catch
        {
            // Keep background polling completely resilient.
        }
        finally
        {
            Interlocked.Exchange(ref _isPollingEnvironment, 0);
        }
    }

    private void PollEnvironmentSync(bool includeProcessScan = true)
    {
        if (_disposed)
        {
            return;
        }

        var status = _steamLocator.GetClientStatus();
        RunningGameCheckResult? check = includeProcessScan
            ? _processGuard.CheckRunningGames(_gameModelsSnapshot, _workerSupervisor.IsWorkerPid)
            : null;
        ApplyEnvironmentResults(status, check);
    }

    private void ApplyEnvironmentResults(SteamClientStatus status, RunningGameCheckResult? check)
    {
        IsSteamInstalled = status.IsInstalled;
        IsSteamConnected = status.IsRunning;
        SteamStatusText = status.StatusText;
        _steamInstallPath = status.InstallPath;

        if (check is not null)
        {
            HasRunningGameWarning = check.HasRunningGames;
            HasVacWarning = check.HasVacProtectedGame;

            if (check.HasRunningGames)
            {
                var first = check.Warnings[0];
                string gameLabel = first.MatchedGameName ?? first.ProcessName;
                RunningGameWarningMessage = check.HasVacProtectedGame
                    ? $"VAC-protected process detected ({gameLabel}, PID {first.ProcessId}). Commits blocked until games exit."
                    : $"Running game detected ({gameLabel}, PID {first.ProcessId}). Close it before committing changes.";
            }
            else
            {
                RunningGameWarningMessage = null;
            }
        }

        CommitChangesCommand.NotifyCanExecuteChanged();
        RequestResetStatsCommand.NotifyCanExecuteChanged();
        TrayStatusChanged?.Invoke(this, (ActiveIdlerCount, IsSteamConnected));
    }

    public async Task TickIdlerTimersAsync()
    {
        if (_disposed || ActiveIdlerSessions.Count == 0)
        {
            return;
        }

        DateTimeOffset now = _timeProvider.UtcNow;
        foreach (var session in ActiveIdlerSessions)
        {
            session.UpdateTimers(now);
            if (_gamesByAppId.TryGetValue(session.AppId, out var game))
            {
                game.IdleElapsedText = session.ElapsedText;
            }
        }

        await _idlerCoordinator.CheckAutoStopTimersAsync();
    }

    public async Task CheckForUpdatesOnStartupAsync()
    {
        if (_disposed || _updateService is null || !AutoCheckUpdates)
        {
            return;
        }

        await CheckForUpdatesInternalAsync(isManual: false).ConfigureAwait(false);
    }

    private bool CanCheckForUpdates() => _updateService is not null && !IsCheckingForUpdates && !IsDownloadingUpdate;

    [RelayCommand(CanExecute = nameof(CanCheckForUpdates))]
    private Task CheckForUpdatesAsync() => CheckForUpdatesInternalAsync(isManual: true);

    private async Task CheckForUpdatesInternalAsync(bool isManual)
    {
        if (_disposed || _updateService is null || Interlocked.CompareExchange(ref _isUpdateCheckInFlight, 1, 0) != 0)
        {
            return;
        }

        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCheckCts = new CancellationTokenSource();
        var ct = _updateCheckCts.Token;

        _dispatchToUi(() =>
        {
            IsCheckingForUpdates = true;
            if (isManual)
            {
                GlobalNoticeText = "Checking for updates...";
            }
        });

        try
        {
            var result = await _updateService.CheckForUpdateAsync(
                AppVersionText,
                skippedTag: _settings.SkippedUpdateTag,
                ignoreSkipped: isManual,
                ct: ct).ConfigureAwait(false);

            if (_disposed || ct.IsCancellationRequested)
            {
                return;
            }

            _dispatchToUi(() =>
            {
                if (_disposed || IsDownloadingUpdate)
                {
                    return;
                }

                if (result.IsUpdateAvailable && result.Update is not null)
                {
                    AvailableUpdate = result.Update;
                    UpdateStatusText = null;
                    UpdateDownloadProgress = 0;
                    GlobalNoticeText = null;

                    if (!IsResetConfirmationOpen)
                    {
                        IsQuickSwitcherOpen = false;
                        IsUpdateModalOpen = true;
                    }
                }
                else
                {
                    if (isManual)
                    {
                        AvailableUpdate = null;
                        GlobalNoticeText = result.Message;
                        UpdateStatusText = result.Message;
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
            // App shutting down or newer check started.
        }
        catch (Exception ex)
        {
            if (isManual && !_disposed)
            {
                _dispatchToUi(() =>
                {
                    GlobalNoticeText = $"Update check failed: {ex.Message}";
                    UpdateStatusText = $"Update check failed: {ex.Message}";
                });
            }
        }
        finally
        {
            Interlocked.Exchange(ref _isUpdateCheckInFlight, 0);
            if (!_disposed)
            {
                _dispatchToUi(() => IsCheckingForUpdates = false);
            }
        }
    }

    [RelayCommand]
    private void OpenUpdateModal()
    {
        if (AvailableUpdate is not null)
        {
            IsQuickSwitcherOpen = false;
            IsResetConfirmationOpen = false;
            IsDripModalOpen = false;
            IsSettingsDrawerOpen = false;
            IsUpdateModalOpen = true;
        }
    }

    private bool CanCloseUpdateModal() => !IsDownloadingUpdate;

    [RelayCommand(CanExecute = nameof(CanCloseUpdateModal))]
    private void CloseUpdateModal() => IsUpdateModalOpen = false;

    [RelayCommand(CanExecute = nameof(CanCloseUpdateModal))]
    private void SkipAvailableUpdate()
    {
        if (IsDownloadingUpdate || AvailableUpdate is null)
        {
            return;
        }

        _settings = _settings with { SkippedUpdateTag = AvailableUpdate.LatestTag };
        PersistSettings();
        IsUpdateModalOpen = false;
        AvailableUpdate = null;
        GlobalNoticeText = null;
    }

    [RelayCommand]
    private void OpenReleasePage()
    {
        string url = AvailableUpdate?.ReleaseUrl ?? "https://github.com/efeartn/Tally/releases";
        if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://github.com/efeartn/Tally/releases";
        }

        try
        {
            OpenExternal(url);
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Could not open browser: {ex.Message}";
        }
    }

    private static void OpenExternal(string target)
    {
        if (OperatingSystem.IsWindows())
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return;
        }

        var startInfo = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(target);
        Process.Start(startInfo);
    }

    private bool CanDownloadAndApplyUpdate() =>
        AvailableUpdate is not null &&
        _updateService is not null &&
        _updateApplier is not null &&
        !IsDownloadingUpdate;

    [RelayCommand(CanExecute = nameof(CanDownloadAndApplyUpdate))]
    private async Task DownloadAndApplyUpdateAsync()
    {
        if (AvailableUpdate is null || _updateService is null || _updateApplier is null)
        {
            return;
        }

        var update = AvailableUpdate;
        _updateCts?.Cancel();
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();

        IsDownloadingUpdate = true;
        UpdateDownloadProgress = 0;
        UpdateStatusText = $"Downloading {update.AssetName}...";

        bool downloadFinished = false;
        try
        {
            var progress = new Progress<double>(pct =>
            {
                if (downloadFinished || _disposed)
                {
                    return;
                }
                UpdateDownloadProgress = pct;
                UpdateStatusText = pct < 99.9
                    ? $"Downloading {update.AssetName}... {pct:0}%"
                    : "Verifying SHA-256 checksum...";
            });

            string verifiedPath = await _updateService.DownloadAndVerifyUpdateAsync(update, progress, _updateCts.Token);
            downloadFinished = true;
            UpdateDownloadProgress = 100;
            UpdateStatusText = update.AssetName.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase)
                ? "Verified! Opening disk image..."
                : update.InstallKind == TallyInstallKind.Setup
                    ? "Verified! Launching Setup installer..."
                    : "Verified! Applying update and restarting...";

            bool launched = _updateApplier.LaunchUpdateAndPrepareExit(verifiedPath, update.InstallKind);
            if (!launched)
            {
                UpdateStatusText = "Downloaded & verified, but could not launch automatic updater in this environment. Use 'Release Notes' or open the downloaded file manually.";
                return;
            }

            ExitForUpdateRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            downloadFinished = true;
            UpdateStatusText = "Update download canceled.";
        }
        catch (Exception ex)
        {
            downloadFinished = true;
            UpdateStatusText = $"Update failed: {ex.Message}";
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void DismissGlobalNotice() => GlobalNoticeText = null;

    [RelayCommand]
    private void ToggleGridView(string? mode)
    {
        UseGridView = !string.Equals(mode, "list", StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void SetLibrarySort(string? sortName)
    {
        if (Enum.TryParse<LibrarySortKind>(sortName, ignoreCase: true, out var kind))
        {
            LibrarySort = kind;
        }
    }

    [RelayCommand]
    private void ClearLibrarySearch() => LibrarySearchQuery = string.Empty;

    [RelayCommand]
    private void ClearIdlerPickerSearch() => IdlerPickerSearchQuery = string.Empty;

    [RelayCommand]
    private void ClearAchievementSearch()
    {
        AchievementSearchQuery = string.Empty;
        AchievementFilter = AchievementFilterKind.All;
    }

    [RelayCommand]
    private void ClearStatsSearch() => StatsSearchQuery = string.Empty;

    [RelayCommand]
    private void RefreshSteamAndLibrary()
    {
        _ = PollEnvironmentAsync(includeProcessScan: true);
        RefreshLibrary();
    }

    [RelayCommand]
    private void ToggleAchievementItem(AchievementItemViewModel? item)
    {
        if (item is null || !item.IsEditable || IsDripUnlockRunning)
        {
            return;
        }

        if (IsAchievementSelectMode)
        {
            item.IsSelectedForBatch = !item.IsSelectedForBatch;
            return;
        }

        item.IsAchieved = !item.IsAchieved;
    }

    [RelayCommand]
    private void ToggleAchievementSelectMode()
    {
        IsAchievementSelectMode = !IsAchievementSelectMode;
    }

    [RelayCommand]
    private void ToggleAchievementBatchSelection(AchievementItemViewModel? item)
    {
        if (item is null || !item.IsEditable || IsDripUnlockRunning)
        {
            return;
        }

        item.IsSelectedForBatch = !item.IsSelectedForBatch;
    }

    [RelayCommand]
    private void SelectAllVisibleAchievements()
    {
        if (FilteredAchievements.Count == 0)
        {
            return;
        }

        _suppressBatchSelectionCountUpdate = true;
        try
        {
            foreach (var item in FilteredAchievements)
            {
                if (item.IsEditable)
                {
                    item.IsSelectedForBatch = true;
                }
            }
        }
        finally
        {
            _suppressBatchSelectionCountUpdate = false;
        }

        UpdateBatchSelectionCounts();
    }

    [RelayCommand]
    private void ClearAchievementSelection()
    {
        _suppressBatchSelectionCountUpdate = true;
        try
        {
            foreach (var item in _allAchievements)
            {
                if (item.IsSelectedForBatch)
                {
                    item.IsSelectedForBatch = false;
                }
            }
        }
        finally
        {
            _suppressBatchSelectionCountUpdate = false;
        }

        UpdateBatchSelectionCounts();
    }

    private bool CanBatchUnlockOrLock() =>
        CanBulkEditAchievements() && SelectedBatchCount > 0;

    [RelayCommand(CanExecute = nameof(CanBatchUnlockOrLock))]
    private void BatchUnlockSelected()
    {
        if (!CanBatchUnlockOrLock())
        {
            return;
        }

        int stagedCount = 0;
        foreach (var item in _allAchievements)
        {
            if (item.IsSelectedForBatch && item.IsEditable && _sessionEditor.SetAchievement(item.Id, true))
            {
                stagedCount++;
            }
        }

        SyncAchievementRowsFromEditor();
        UpdatePendingStateSummary();
        UpdateBatchSelectionCounts();
        if (stagedCount > 0)
        {
            StatusFeedbackText = $"Staged unlock for {Plural(stagedCount, "selected achievement", "selected achievements")}.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanBatchUnlockOrLock))]
    private void BatchLockSelected()
    {
        if (!CanBatchUnlockOrLock())
        {
            return;
        }

        int stagedCount = 0;
        foreach (var item in _allAchievements)
        {
            if (item.IsSelectedForBatch && item.IsEditable && _sessionEditor.SetAchievement(item.Id, false))
            {
                stagedCount++;
            }
        }

        SyncAchievementRowsFromEditor();
        UpdatePendingStateSummary();
        UpdateBatchSelectionCounts();
        if (stagedCount > 0)
        {
            StatusFeedbackText = $"Staged lock for {Plural(stagedCount, "selected achievement", "selected achievements")}.";
        }
    }

    private bool CanOpenDripForSelected() =>
        CanBulkEditAchievements() && SelectedBatchLockedCount > 0;

    [RelayCommand(CanExecute = nameof(CanOpenDripForSelected))]
    private void OpenDripForSelected()
    {
        if (!CanOpenDripForSelected())
        {
            return;
        }

        OpenDripModal();
        if (IsDripModalOpen)
        {
            DripTarget = DripTargetKind.SelectedBatch;
        }
    }

    [RelayCommand]
    private void ToggleFavoriteGame(uint appId)
    {
        if (appId == 0)
        {
            return;
        }

        bool isFav = _favoriteAppIds.Add(appId);
        if (!isFav)
        {
            _favoriteAppIds.Remove(appId);
        }

        if (_gamesByAppId.TryGetValue(appId, out var vm))
        {
            vm.IsFavorite = isFav;
        }

        UpdateFavoriteHiddenCounts();
        PersistSettings();
        ApplyLibraryFilter();
        ApplyIdlerPickerFilter();
    }

    [RelayCommand]
    private void ToggleHideGame(uint appId)
    {
        if (appId == 0)
        {
            return;
        }

        bool isHidden = _hiddenAppIds.Add(appId);
        if (!isHidden)
        {
            _hiddenAppIds.Remove(appId);
        }

        if (_gamesByAppId.TryGetValue(appId, out var vm))
        {
            vm.IsHidden = isHidden;
            if (isHidden && vm.IsSelectedForIdle)
            {
                vm.IsSelectedForIdle = false;
                UpdatePickerSelectionSummary();
            }
        }

        UpdateLibrarySummaryText(hasSteamInstall: _steamInstallPath is not null);
        UpdateFavoriteHiddenCounts();
        PersistSettings();
        ApplyLibraryFilter();
        ApplyIdlerPickerFilter();
    }

    [RelayCommand]
    private void UnhideAllGames()
    {
        if (_hiddenAppIds.Count == 0)
        {
            return;
        }

        _hiddenAppIds.Clear();
        foreach (var game in _allGames)
        {
            game.IsHidden = false;
        }

        UpdateLibrarySummaryText(hasSteamInstall: _steamInstallPath is not null);
        UpdateFavoriteHiddenCounts();
        PersistSettings();
        ApplyLibraryFilter();
        ApplyIdlerPickerFilter();
        GlobalNoticeText = "All hidden apps restored.";
    }

    [RelayCommand]
    private void BackToGames()
    {
        ActiveSection = AppSection.Library;
    }

    [RelayCommand]
    private void RefreshLibrary()
    {
        var previouslySelected = _allGames
            .Where(g => g.IsSelectedForIdle)
            .Select(g => g.AppId)
            .ToHashSet();

        var installation = _steamLocator.LocateInstallation();
        _steamInstallPath = installation?.InstallPath;

        var discovered = installation is not null
            ? _libraryScanner.Scan(installation, _knownMetadata)
            : [];

        _allGames.Clear();
        foreach (var game in discovered)
        {
            bool isHidden = _hiddenAppIds.Contains(game.AppId);
            bool isIdling = _idlerCoordinator.IsIdling(game.AppId);
            var vm = new GameItemViewModel(game)
            {
                IsIdling = isIdling,
                IsFavorite = _favoriteAppIds.Contains(game.AppId),
                IsHidden = isHidden,
                IsSelectedForIdle = !isHidden && !isIdling && previouslySelected.Contains(game.AppId),
                HeaderImagePath = _artworkCache.TryGetLocalHeaderPath(game.AppId, _steamInstallPath, game.HeaderImageAsset),
            };
            _allGames.Add(vm);
        }

        RebuildGamesIndex();
        UpdateLibrarySummaryText(installation is not null);
        UpdatePickerSelectionSummary();
        ApplyLibraryFilter();
        ApplyIdlerPickerFilter();
        _ = ResolveLibraryMetadataAsync();
    }

    private async Task ResolveLibraryMetadataAsync()
    {
        if (_disposed || _metadataResolver is null || _allGames.Count == 0 || !IsSteamConnected)
        {
            LoadMissingLibraryHeadersAsync();
            return;
        }

        _metadataCts?.Cancel();
        _metadataCts?.Dispose();
        _metadataCts = new CancellationTokenSource();
        var ct = _metadataCts.Token;

        var appIds = _allGames.Select(g => g.AppId).Distinct().ToList();
        _dispatchToUi(() => IsResolvingMetadata = true);

        try
        {
            var resolved = await _metadataResolver.ResolveMetadataAsync(appIds, ct).ConfigureAwait(false);
            if (ct.IsCancellationRequested || _disposed)
            {
                return;
            }

            if (resolved.Count > 0)
            {
                _hasResolvedMetadataThisSession = true;
                var mergedCache = new Dictionary<uint, SteamAppMetadata>(_knownMetadata);
                foreach (var kv in resolved)
                {
                    mergedCache[kv.Key] = kv.Value;
                }
                _knownMetadata = mergedCache;
                _metadataCache.Save(mergedCache);

                _dispatchToUi(() =>
                {
                    if (_disposed || ct.IsCancellationRequested)
                    {
                        return;
                    }

                    var currentModels = _allGames.Select(g => g.Model).ToList();
                    var enrichedModels = SteamLibraryScanner.MergeMetadata(currentModels, mergedCache);
                    var existingById = _allGames.ToDictionary(g => g.AppId);

                    _allGames.Clear();
                    foreach (var model in enrichedModels)
                    {
                        if (existingById.TryGetValue(model.AppId, out var existingVm))
                        {
                            existingVm.UpdateFromModel(model);
                            if (string.IsNullOrWhiteSpace(existingVm.HeaderImagePath))
                            {
                                existingVm.HeaderImagePath = _artworkCache.TryGetLocalHeaderPath(model.AppId, _steamInstallPath, model.HeaderImageAsset);
                            }
                            _allGames.Add(existingVm);
                        }
                        else
                        {
                            bool isHidden = _hiddenAppIds.Contains(model.AppId);
                            _allGames.Add(new GameItemViewModel(model)
                            {
                                IsIdling = _idlerCoordinator.IsIdling(model.AppId),
                                IsFavorite = _favoriteAppIds.Contains(model.AppId),
                                IsHidden = isHidden,
                                HeaderImagePath = _artworkCache.TryGetLocalHeaderPath(model.AppId, _steamInstallPath, model.HeaderImageAsset),
                            });
                        }
                    }

                    if (SelectedGameAppId > 0 &&
                        mergedCache.TryGetValue(SelectedGameAppId, out var selectedMeta) &&
                        !string.IsNullOrWhiteSpace(selectedMeta.Name) &&
                        SelectedGameTitle.StartsWith("App ", StringComparison.Ordinal))
                    {
                        SelectedGameTitle = selectedMeta.Name;
                    }

                    RebuildGamesIndex();
                    UpdateLibrarySummaryText(hasSteamInstall: _steamInstallPath is not null);
                    ApplyLibraryFilter();
                    ApplyIdlerPickerFilter();
                    LoadMissingLibraryHeadersAsync();
                });
            }
            else
            {
                _dispatchToUi(() =>
                {
                    if (!_disposed && !ct.IsCancellationRequested)
                    {
                        LoadMissingLibraryHeadersAsync();
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer refresh.
        }
        catch
        {
            _dispatchToUi(() =>
            {
                if (!_disposed && !ct.IsCancellationRequested)
                {
                    LoadMissingLibraryHeadersAsync();
                }
            });
        }
        finally
        {
            if (!_disposed)
            {
                _dispatchToUi(() => IsResolvingMetadata = false);
            }
        }
    }

    private void UpdateLibrarySummaryText(bool hasSteamInstall)
    {
        if (!hasSteamInstall)
        {
            LibrarySummaryText = "Steam not detected — open any game by AppID";
            return;
        }

        int standardGames = _allGames.Count(g => !g.IsHidden && g.IsStandardGame && (g.IsInstalled || g.IsOwned));
        int installedCount = _allGames.Count(g => !g.IsHidden && g.IsInstalled);
        LibrarySummaryText = $"{standardGames} games · {installedCount} installed";
    }

    private void UpdateFavoriteHiddenCounts()
    {
        FavoriteGamesCount = _favoriteAppIds.Count;
        HiddenGamesCount = _hiddenAppIds.Count;
    }

    [RelayCommand]
    private async Task LoadManualAppIdAsync()
    {
        if (!uint.TryParse(ManualAppIdText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) || appId == 0)
        {
            ErrorBannerText = "Enter a valid numeric Steam AppID.";
            return;
        }

        ErrorBannerText = null;
        await OpenGameForManagementInternalAsync(appId);
    }

    [RelayCommand]
    private Task OpenGameForManagementAsync(uint appId) => OpenGameForManagementInternalAsync(appId);

    private async Task<bool> OpenGameForManagementInternalAsync(uint appId)
    {
        if (appId == 0)
        {
            return false;
        }

        CancelDripUnlockInternal();
        int sequence = ++_gameLoadSequence;
        _gameLoadCts?.Cancel();
        _gameLoadCts?.Dispose();
        _gameLoadCts = new CancellationTokenSource();
        CancellationToken ct = _gameLoadCts.Token;

        ErrorBannerText = null;
        StatusFeedbackText = null;
        _hasLoadedSnapshot = false;

        _suppressSectionSideEffects = true;
        try
        {
            ActiveSection = AppSection.Achievements;
        }
        finally
        {
            _suppressSectionSideEffects = false;
        }

        bool switchingGames = SelectedGameAppId != appId;
        if (switchingGames)
        {
            AchievementSearchQuery = string.Empty;
            StatsSearchQuery = string.Empty;
        }

        _gamesByAppId.TryGetValue(appId, out var existingGame);
        _knownMetadata.TryGetValue(appId, out var cachedMeta);
        string? headerAssetHint = existingGame?.HeaderImageAsset ?? cachedMeta?.HeaderImageAsset;
        SelectedGameAppId = appId;
        SelectedGameTitle = existingGame?.Name
            ?? (!string.IsNullOrWhiteSpace(cachedMeta?.Name) ? cachedMeta!.Name! : $"App {appId}");
        SelectedGameHeaderPath = existingGame?.HeaderImagePath
            ?? _artworkCache.TryGetLocalHeaderPath(appId, _steamInstallPath, headerAssetHint);
        IsSelectedGameIdling = _idlerCoordinator.IsIdling(appId);
        IsLoadingGame = true;
        HasPendingChanges = false;
        HasStatValidationErrors = false;
        PendingSummaryText = string.Empty;

        uint? previousManagerAppId = _activeManagerAppId;
        _activeManagerAppId = appId;

        try
        {
            if (previousManagerAppId is { } prevId && prevId != appId)
            {
                await _workerSupervisor.ReleaseWorkerAsync(prevId, releaseIdlingPin: false, releaseManagerPin: true, ct);
            }

            var snapshot = await _workerSupervisor.LoadGameStatsAsync(appId, ct);
            if (sequence != _gameLoadSequence || ct.IsCancellationRequested)
            {
                return false;
            }

            ApplySnapshot(snapshot);
            _hasLoadedSnapshot = true;
            _ = LoadSelectedGameMediaAsync(snapshot, existingGame);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            if (sequence != _gameLoadSequence)
            {
                return false;
            }

            _allAchievements.Clear();
            _allStats.Clear();
            ApplyAchievementFilter();
            ApplyStatsFilter();
            UnlockedAchievementCount = 0;
            TotalAchievementCount = 0;
            TotalStatCount = 0;
            HasFilteredAchievementsEmpty = false;
            HasFilteredStatsEmpty = false;
            UnlockProgressPercent = 0;
            HasPendingChanges = false;
            HasStatValidationErrors = false;
            PendingSummaryText = string.Empty;
            AchievementSummaryText = "Could not load game stats.";
            ErrorBannerText = ex.Message;

            if (_activeManagerAppId == appId && !_idlerCoordinator.IsIdling(appId))
            {
                _activeManagerAppId = null;
            }
            return false;
        }
        finally
        {
            if (sequence == _gameLoadSequence)
            {
                IsLoadingGame = false;
                NotifyManagerActionCommandsCanExecute();
            }
        }
    }

    private async Task ReleaseActiveManagerWorkerAsync()
    {
        CancelDripUnlockInternal();
        _gameLoadCts?.Cancel();
        _iconLoadCts?.Cancel();

        uint? prevId = _activeManagerAppId;
        _activeManagerAppId = null;
        if (prevId is null)
        {
            return;
        }

        try
        {
            await _workerSupervisor.ReleaseWorkerAsync(prevId.Value, releaseIdlingPin: false, releaseManagerPin: true);
        }
        catch
        {
            // Worker already stopped or exiting.
        }
    }

    [RelayCommand]
    private async Task ReloadSelectedGameAsync()
    {
        if (SelectedGameAppId > 0)
        {
            await OpenGameForManagementInternalAsync(SelectedGameAppId);
        }
    }

    private void NotifyManagerActionCommandsCanExecute()
    {
        UnlockAllCommand.NotifyCanExecuteChanged();
        LockAllCommand.NotifyCanExecuteChanged();
        CommitChangesCommand.NotifyCanExecuteChanged();
        RequestResetStatsCommand.NotifyCanExecuteChanged();
        ExportBackupCommand.NotifyCanExecuteChanged();
        ImportBackupCommand.NotifyCanExecuteChanged();
        OpenDripModalCommand.NotifyCanExecuteChanged();
        BatchUnlockSelectedCommand.NotifyCanExecuteChanged();
        BatchLockSelectedCommand.NotifyCanExecuteChanged();
        OpenDripForSelectedCommand.NotifyCanExecuteChanged();
    }

    private bool CanBulkEditAchievements() =>
        HasSelectedGame && _hasLoadedSnapshot && !IsLoadingGame && !IsDripUnlockRunning && _allAchievements.Count > 0;

    [RelayCommand(CanExecute = nameof(CanBulkEditAchievements))]
    private void UnlockAll()
    {
        if (_allAchievements.Count == 0)
        {
            return;
        }

        _sessionEditor.UnlockAll();
        SyncAchievementRowsFromEditor();
        UpdatePendingStateSummary();
    }

    [RelayCommand(CanExecute = nameof(CanBulkEditAchievements))]
    private void LockAll()
    {
        if (_allAchievements.Count == 0)
        {
            return;
        }

        _sessionEditor.LockAll();
        SyncAchievementRowsFromEditor();
        UpdatePendingStateSummary();
    }

    private bool CanCommitChanges() =>
        HasPendingChanges &&
        !IsCommitting &&
        !IsLoadingGame &&
        !IsDripUnlockRunning &&
        !HasStatValidationErrors &&
        IsSteamConnected &&
        !HasRunningGameWarning &&
        SelectedGameAppId > 0;

    [RelayCommand(CanExecute = nameof(CanCommitChanges))]
    private async Task CommitChangesAsync()
    {
        // Re-check Steam client & running/VAC games synchronously immediately before committing (zero TOCTOU gap).
        PollEnvironmentSync(includeProcessScan: true);
        if (!CanCommitChanges())
        {
            return;
        }

        ErrorBannerText = null;
        StatusFeedbackText = null;
        IsCommitting = true;
        var payload = _sessionEditor.BuildCommitPayload();

        try
        {
            var result = await _workerSupervisor.CommitChangesAsync(SelectedGameAppId, payload);
            if (!result.Success)
            {
                StatusFeedbackText = null;
                ErrorBannerText = result.ErrorMessage ?? "Failed to commit changes to Steam.";
                return;
            }

            var updated = _sessionEditor.ApplyCommittedState(_timeProvider.UtcNow);
            foreach (var vm in _allAchievements)
            {
                var state = updated.Achievements.FirstOrDefault(a => a.Id == vm.Id);
                if (state is not null)
                {
                    vm.SyncFromEditor(state.IsAchieved, isDirty: false, state.UnlockTimeUtc, updateOriginal: true);
                }
            }

            foreach (var vm in _allStats)
            {
                var state = updated.Stats.FirstOrDefault(s => s.Id == vm.Id);
                if (state is not null)
                {
                    vm.ResetToOriginal(state);
                }
            }

            UpdateAchievementSummary();
            UpdatePendingStateSummary();
            UpdateBatchSelectionCounts();
            ApplyAchievementFilter();
            StatusFeedbackText = $"Saved {Plural(result.AppliedAchievements, "achievement", "achievements")} and {Plural(result.AppliedStats, "stat", "stats")} to Steam.";
        }
        catch (Exception ex)
        {
            StatusFeedbackText = null;
            ErrorBannerText = ex.Message;
        }
        finally
        {
            IsCommitting = false;
        }
    }

    private bool CanDiscardChanges() => HasPendingChanges;

    [RelayCommand(CanExecute = nameof(CanDiscardChanges))]
    private void DiscardChanges()
    {
        _sessionEditor.DiscardChanges();
        SyncAchievementRowsFromEditor();
        foreach (var stat in _allStats)
        {
            stat.ResetToOriginal();
        }
        HasStatValidationErrors = false;
        UpdatePendingStateSummary();
        StatusFeedbackText = "Pending edits discarded.";
    }

    private bool CanResetStats() =>
        SelectedGameAppId > 0 &&
        _hasLoadedSnapshot &&
        !IsLoadingGame &&
        !IsDripUnlockRunning &&
        IsSteamConnected &&
        !HasRunningGameWarning;

    [RelayCommand(CanExecute = nameof(CanResetStats))]
    private void RequestResetStats()
    {
        PollEnvironmentSync(includeProcessScan: true);
        if (!CanResetStats())
        {
            return;
        }

        ConfirmResetIncludeAchievements = false;
        IsQuickSwitcherOpen = false;
        IsUpdateModalOpen = false;
        IsDripModalOpen = false;
        IsSettingsDrawerOpen = false;
        IsResetConfirmationOpen = true;
    }

    // ==================== BACKUP EXPORT / RESTORE (JSON) ====================

    private bool CanExportBackup() =>
        HasSelectedGame && _hasLoadedSnapshot && !IsLoadingGame;

    private bool CanImportBackup() =>
        HasSelectedGame && _hasLoadedSnapshot && !IsLoadingGame && !IsDripUnlockRunning;

    [RelayCommand(CanExecute = nameof(CanExportBackup))]
    private async Task ExportBackupAsync()
    {
        if (_sessionEditor.Snapshot is not { } snapshot)
        {
            return;
        }

        if (_fileDialogService is null)
        {
            ErrorBannerText = "File dialogs are unavailable in this host.";
            return;
        }

        string suggested = AchievementBackupService.BuildSuggestedFileName(
            snapshot.AppId,
            SelectedGameTitle,
            _timeProvider.UtcNow);
        string? filePath = await _fileDialogService.ShowSaveJsonDialogAsync(
            "Export Achievements & Stats Backup",
            suggested);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        ErrorBannerText = null;
        try
        {
            var backup = AchievementBackupService.CreateBackup(snapshot, _timeProvider.UtcNow);
            string json = AchievementBackupService.Serialize(backup);
            await File.WriteAllTextAsync(filePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            StatusFeedbackText = $"Exported backup ({snapshot.Achievements.Count} achievements, {snapshot.Stats.Count} stats) to {Path.GetFileName(filePath)}.";
        }
        catch (Exception ex)
        {
            ErrorBannerText = $"Could not export backup: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanImportBackup))]
    private async Task ImportBackupAsync()
    {
        if (_sessionEditor.Snapshot is null)
        {
            return;
        }

        if (_fileDialogService is null)
        {
            ErrorBannerText = "File dialogs are unavailable in this host.";
            return;
        }

        string? filePath = await _fileDialogService.ShowOpenJsonDialogAsync("Restore Achievements & Stats Backup");
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        ErrorBannerText = null;
        try
        {
            string json = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
            var backup = AchievementBackupService.Deserialize(json);
            var summary = AchievementBackupService.StageBackupIntoEditor(backup, _sessionEditor, requireMatchingAppId: true);

            SyncAchievementRowsFromEditor();

            var origStatsById = _sessionEditor.Snapshot.Stats.ToDictionary(s => s.Id, StringComparer.Ordinal);
            foreach (var statVm in _allStats)
            {
                if (!origStatsById.TryGetValue(statVm.Id, out var origStat))
                {
                    continue;
                }

                if (origStat.Kind == StatKind.Integer &&
                    _sessionEditor.PendingIntStats.TryGetValue(statVm.Id, out int pendingInt))
                {
                    statVm.ResetToOriginal();
                    statVm.EditValueText = pendingInt.ToString(CultureInfo.InvariantCulture);
                }
                else if (origStat.Kind != StatKind.Integer &&
                         _sessionEditor.PendingFloatStats.TryGetValue(statVm.Id, out float pendingFloat))
                {
                    statVm.ResetToOriginal();
                    statVm.EditValueText = pendingFloat.ToString("G9", CultureInfo.InvariantCulture);
                }
                else
                {
                    statVm.ResetToOriginal();
                }
            }

            UpdateStatValidationFlag();
            UpdatePendingStateSummary();

            if (summary.StagedAchievements == 0 && summary.StagedStats == 0)
            {
                StatusFeedbackText = summary.SkippedProtectedOrInvalid > 0
                    ? $"Backup matched current Steam state ({summary.SkippedProtectedOrInvalid} protected/invalid skipped)."
                    : "Backup already matches current staged values.";
            }
            else
            {
                string extra = summary.SkippedProtectedOrInvalid > 0
                    ? $" ({summary.SkippedProtectedOrInvalid} protected/invalid skipped)"
                    : string.Empty;
                StatusFeedbackText = $"Restored {Plural(summary.StagedAchievements, "achievement", "achievements")} and {Plural(summary.StagedStats, "stat", "stats")} into pending review{extra}.";
            }
        }
        catch (Exception ex)
        {
            ErrorBannerText = $"Could not restore backup: {ex.Message}";
        }
    }

    // ==================== TIMED / DRIP ACHIEVEMENT UNLOCKER ====================

    private bool CanOpenDripModal() => CanBulkEditAchievements();

    [RelayCommand(CanExecute = nameof(CanOpenDripModal))]
    private void OpenDripModal()
    {
        if (!CanBulkEditAchievements())
        {
            return;
        }

        PendingUnlockCountForDrip = _allAchievements.Count(a =>
            a.IsEditable &&
            !a.OriginalIsAchieved &&
            _sessionEditor.PendingAchievements.TryGetValue(a.Id, out bool p) &&
            p);
        SelectedBatchCountForDrip = _allAchievements.Count(a => a.IsEditable && !a.OriginalIsAchieved && a.IsSelectedForBatch);
        FilteredLockedCountForDrip = FilteredAchievements.Count(a => a.IsEditable && !a.OriginalIsAchieved);
        AllLockedCountForDrip = _allAchievements.Count(a => a.IsEditable && !a.OriginalIsAchieved);

        if (SelectedBatchCountForDrip > 0)
        {
            DripTarget = DripTargetKind.SelectedBatch;
        }
        else if (PendingUnlockCountForDrip > 0)
        {
            DripTarget = DripTargetKind.PendingUnlocks;
        }
        else if (FilteredLockedCountForDrip > 0 && FilteredLockedCountForDrip < AllLockedCountForDrip)
        {
            DripTarget = DripTargetKind.FilteredLocked;
        }
        else
        {
            DripTarget = DripTargetKind.AllLocked;
        }

        DripModalErrorText = null;
        IsQuickSwitcherOpen = false;
        IsUpdateModalOpen = false;
        IsResetConfirmationOpen = false;
        IsSettingsDrawerOpen = false;
        IsDripModalOpen = true;
    }

    [RelayCommand]
    private void CloseDripModal() => IsDripModalOpen = false;

    [RelayCommand]
    private async Task StartDripUnlockAsync()
    {
        DripModalErrorText = null;

        if (!HasSelectedGame || !_hasLoadedSnapshot || IsDripUnlockRunning)
        {
            return;
        }

        if (!int.TryParse(DripMinDelaySecondsText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int minSec) ||
            !int.TryParse(DripMaxDelaySecondsText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxSec))
        {
            DripModalErrorText = "Enter whole numbers of seconds (1 to 3600).";
            return;
        }

        var config = new DripUnlockConfig(minSec, maxSec, DripShuffleOrder);
        try
        {
            DripUnlockPlanner.ValidateConfig(config);
        }
        catch (Exception ex)
        {
            DripModalErrorText = ex.Message;
            return;
        }

        PollEnvironmentSync(includeProcessScan: true);
        if (!IsSteamConnected || HasRunningGameWarning)
        {
            DripModalErrorText = CommitBlockedReason ?? "Steam must be online with no game running.";
            return;
        }

        IEnumerable<string> rawIds = DripTarget switch
        {
            DripTargetKind.SelectedBatch => _allAchievements
                .Where(a => a.IsEditable && !a.OriginalIsAchieved && a.IsSelectedForBatch)
                .Select(a => a.Id),
            DripTargetKind.PendingUnlocks => _allAchievements
                .Where(a => a.IsEditable && !a.OriginalIsAchieved && _sessionEditor.PendingAchievements.TryGetValue(a.Id, out bool p) && p)
                .Select(a => a.Id),
            DripTargetKind.FilteredLocked => FilteredAchievements
                .Where(a => a.IsEditable && !a.OriginalIsAchieved)
                .Select(a => a.Id),
            _ => _allAchievements
                .Where(a => a.IsEditable && !a.OriginalIsAchieved)
                .Select(a => a.Id),
        };

        var queue = DripUnlockPlanner.BuildQueue(rawIds, DripShuffleOrder);
        if (queue.Count == 0)
        {
            DripModalErrorText = "No editable locked achievements matched the chosen target.";
            return;
        }

        uint targetAppId = SelectedGameAppId;
        CancelDripUnlockInternal();
        _dripUnlockCts = new CancellationTokenSource();
        var ct = _dripUnlockCts.Token;

        IsDripModalOpen = false;
        IsDripUnlockRunning = true;
        IsDripUnlockPaused = false;
        DripCompletedCount = 0;
        DripTotalCount = queue.Count;
        DripProgressPercent = 0;
        DripStatusText = $"Starting drip unlock for {Plural(queue.Count, "achievement", "achievements")}...";
        ErrorBannerText = null;
        NotifyManagerActionCommandsCanExecute();

        await RunDripUnlockLoopAsync(targetAppId, queue, config, ct);
    }

    [RelayCommand]
    private void TogglePauseDripUnlock()
    {
        if (IsDripUnlockRunning)
        {
            IsDripUnlockPaused = !IsDripUnlockPaused;
        }
    }

    [RelayCommand]
    private void CancelDripUnlock() => CancelDripUnlockInternal();

    private void CancelDripUnlockInternal()
    {
        _dripUnlockCts?.Cancel();
        _dripUnlockCts?.Dispose();
        _dripUnlockCts = null;
    }

    private async Task RunDripUnlockLoopAsync(
        uint appId,
        IReadOnlyList<string> queue,
        DripUnlockConfig config,
        CancellationToken ct)
    {
        int total = queue.Count;
        int completed = 0;

        try
        {
            for (int i = 0; i < total; i++)
            {
                ct.ThrowIfCancellationRequested();

                string achId = queue[i];
                string achTitle = _allAchievements.FirstOrDefault(a => a.Id == achId)?.DisplayTitle ?? achId;
                int waitSeconds = i == 0
                    ? Math.Min(2, config.MinDelaySeconds)
                    : DripUnlockPlanner.NextDelaySeconds(config);

                int remaining = waitSeconds;
                while (remaining > 0)
                {
                    ct.ThrowIfCancellationRequested();

                    if (IsDripUnlockPaused)
                    {
                        _dispatchToUi(() =>
                        {
                            if (!ct.IsCancellationRequested)
                            {
                                DripStatusText = $"Paused before '{achTitle}' ({completed}/{total})";
                            }
                        });
                        await Task.Delay(250, ct).ConfigureAwait(false);
                        continue;
                    }

                    int snapshotRemaining = remaining;
                    _dispatchToUi(() =>
                    {
                        if (!ct.IsCancellationRequested)
                        {
                            DripStatusText = $"Next: '{achTitle}' in {snapshotRemaining}s ({completed}/{total})";
                        }
                    });

                    await Task.Delay(1000, ct).ConfigureAwait(false);
                    if (!IsDripUnlockPaused)
                    {
                        remaining--;
                    }
                }

                while (IsDripUnlockPaused)
                {
                    ct.ThrowIfCancellationRequested();
                    await Task.Delay(250, ct).ConfigureAwait(false);
                }

                bool safeToCommit = false;
                string? safetyReason = null;
                var safetyReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _dispatchToUi(() =>
                {
                    try
                    {
                        PollEnvironmentSync(includeProcessScan: true);
                        safeToCommit = IsSteamConnected && !HasRunningGameWarning;
                        safetyReason = CommitBlockedReason;
                        safetyReady.TrySetResult(true);
                    }
                    catch (Exception ex)
                    {
                        safetyReady.TrySetException(ex);
                    }
                });
                await safetyReady.Task.WaitAsync(ct).ConfigureAwait(false);

                if (!safeToCommit)
                {
                    _dispatchToUi(() =>
                    {
                        IsDripUnlockPaused = true;
                        DripStatusText = $"Paused — {safetyReason ?? "Steam offline or game running."}";
                    });
                    i--;
                    continue;
                }

                _dispatchToUi(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        DripStatusText = $"Committing '{achTitle}' ({completed + 1}/{total})...";
                    }
                });

                var payload = new StatsCommitPayload([new AchievementMutation(achId, true)], [], []);
                var result = await _workerSupervisor.CommitChangesAsync(appId, payload, ct).ConfigureAwait(false);
                if (!result.Success)
                {
                    _dispatchToUi(() =>
                    {
                        ErrorBannerText = result.ErrorMessage ?? $"Steam rejected commit for '{achTitle}'.";
                        StatusFeedbackText = $"Drip unlock stopped at {completed}/{Plural(total, "achievement", "achievements")}.";
                    });
                    return;
                }

                DateTimeOffset committedAt = _timeProvider.UtcNow;
                completed++;
                int capturedCompleted = completed;

                _dispatchToUi(() =>
                {
                    if (ct.IsCancellationRequested || _disposed || SelectedGameAppId != appId)
                    {
                        return;
                    }

                    _sessionEditor.ApplySingleAchievementCommit(achId, true, committedAt);
                    var vm = _allAchievements.FirstOrDefault(a => a.Id == achId);
                    vm?.SyncFromEditor(true, isDirty: false, committedAt, updateOriginal: true);
                    DripCompletedCount = capturedCompleted;
                    DripProgressPercent = total > 0 ? Math.Round(capturedCompleted * 100.0 / total, 1) : 100;
                    UpdateAchievementSummary();
                    UpdatePendingStateSummary();
                    UpdateBatchSelectionCounts();
                    ApplyAchievementFilter();
                });
            }

            _dispatchToUi(() =>
            {
                if (!ct.IsCancellationRequested && !_disposed && SelectedGameAppId == appId)
                {
                    StatusFeedbackText = $"Drip unlock finished ({completed}/{Plural(total, "achievement", "achievements")} unlocked).";
                }
            });
        }
        catch (OperationCanceledException)
        {
            _dispatchToUi(() =>
            {
                if (!_disposed && SelectedGameAppId == appId && completed > 0)
                {
                    StatusFeedbackText = $"Drip unlock canceled ({completed}/{total} unlocked).";
                }
            });
        }
        catch (Exception ex)
        {
            _dispatchToUi(() =>
            {
                if (!_disposed)
                {
                    ErrorBannerText = $"Drip unlock error: {ex.Message}";
                }
            });
        }
        finally
        {
            _dispatchToUi(() =>
            {
                if (!_disposed)
                {
                    IsDripUnlockRunning = false;
                    IsDripUnlockPaused = false;
                    DripStatusText = string.Empty;
                    NotifyManagerActionCommandsCanExecute();
                }
            });
        }
    }

    [RelayCommand]
    private void CancelResetStats() => IsResetConfirmationOpen = false;

    [RelayCommand]
    private async Task ConfirmResetStatsAsync()
    {
        bool includeAchievements = ConfirmResetIncludeAchievements;
        IsResetConfirmationOpen = false;

        PollEnvironmentSync(includeProcessScan: true);
        if (!CanResetStats())
        {
            return;
        }

        ErrorBannerText = null;
        try
        {
            var result = await _workerSupervisor.ResetStatsAsync(SelectedGameAppId, includeAchievements);
            if (!result.Success)
            {
                ErrorBannerText = result.ErrorMessage ?? "Steam rejected ResetAllStats.";
                return;
            }

            bool reloaded = await OpenGameForManagementInternalAsync(SelectedGameAppId);
            if (reloaded)
            {
                StatusFeedbackText = includeAchievements
                    ? "All stats and achievements were reset."
                    : "Numeric stats were reset.";
            }
        }
        catch (Exception ex)
        {
            ErrorBannerText = ex.Message;
        }
    }

    [RelayCommand]
    private async Task ToggleIdleGameAsync(uint appId)
    {
        if (appId == 0)
        {
            return;
        }

        ErrorBannerText = null;
        try
        {
            if (_idlerCoordinator.IsIdling(appId))
            {
                await _idlerCoordinator.StopIdlingAsync(appId);
            }
            else
            {
                string gameName = _allGames.FirstOrDefault(g => g.AppId == appId)?.Name
                    ?? (appId == SelectedGameAppId ? SelectedGameTitle : $"App {appId}");
                TimeSpan? autoStop = SelectedDefaultAutoStopMinutes > 0
                    ? TimeSpan.FromMinutes(SelectedDefaultAutoStopMinutes)
                    : null;
                await _idlerCoordinator.StartIdlingAsync(appId, gameName, autoStop);
            }
        }
        catch (Exception ex)
        {
            ErrorBannerText = ex.Message;
        }
    }

    [RelayCommand]
    private async Task StartIdleByManualAppIdAsync()
    {
        if (!uint.TryParse(IdlerManualAppIdText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) || appId == 0)
        {
            ErrorBannerText = "Enter a valid numeric Steam AppID to idle.";
            return;
        }

        if (_idlerCoordinator.IsIdling(appId))
        {
            GlobalNoticeText = $"App {appId} is already idling.";
            return;
        }

        IdlerManualAppIdText = string.Empty;
        await ToggleIdleGameAsync(appId);
    }

    [RelayCommand]
    private async Task StopIdleGameAsync(uint appId) => await _idlerCoordinator.StopIdlingAsync(appId);

    [RelayCommand]
    private async Task StopAllIdlingAsync() => await _idlerCoordinator.StopAllAsync();

    [RelayCommand]
    private void SetDefaultAutoStopMinutes(string minutesStr)
    {
        if (int.TryParse(minutesStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) && mins >= 0)
        {
            SelectedDefaultAutoStopMinutes = mins;
        }
    }

    [RelayCommand]
    private void ApplyCustomAutoStop()
    {
        string trimmed = CustomAutoStopMinutesText.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            SelectedDefaultAutoStopMinutes = 0;
            return;
        }

        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) || mins < 0 || mins > 1440)
        {
            ErrorBannerText = "Enter an auto-stop duration between 0 and 1440 minutes (24h).";
            return;
        }

        ErrorBannerText = null;
        SelectedDefaultAutoStopMinutes = mins;
    }

    [RelayCommand]
    private void TogglePickerGameSelection(GameItemViewModel? game)
    {
        if (game is null || game.IsIdling || game.IsHidden)
        {
            return;
        }

        if (game.IsSelectedForIdle)
        {
            game.IsSelectedForIdle = false;
            UpdatePickerSelectionSummary();
            return;
        }

        if (SelectedPickerCount >= RemainingIdlerSlots)
        {
            GlobalNoticeText = RemainingIdlerSlots <= 0
                ? $"Steam 32-game concurrent limit reached ({IdlerCapacityText}). Stop an active session first."
                : $"Only {RemainingIdlerSlots} more slot(s) available (Steam 32-game cap).";
            return;
        }

        game.IsSelectedForIdle = true;
        UpdatePickerSelectionSummary();
    }

    [RelayCommand]
    private void SelectAllVisibleIdlerGames()
    {
        int available = RemainingIdlerSlots - SelectedPickerCount;
        foreach (var game in FilteredIdlerPickerGames)
        {
            if (game.IsHidden || game.IsIdling || game.IsSelectedForIdle)
            {
                continue;
            }

            if (available <= 0)
            {
                GlobalNoticeText = $"Selection limited to {IdlerCoordinator.MaxConcurrentSessions} games including active sessions.";
                break;
            }

            game.IsSelectedForIdle = true;
            available--;
        }
        UpdatePickerSelectionSummary();
    }

    [RelayCommand]
    private void ClearIdlerPickerSelection()
    {
        foreach (var game in _allGames)
        {
            game.IsSelectedForIdle = false;
        }
        UpdatePickerSelectionSummary();
    }

    private bool CanStartSelectedIdlerGames() => SelectedPickerCount > 0 && RemainingIdlerSlots > 0;

    [RelayCommand(CanExecute = nameof(CanStartSelectedIdlerGames))]
    private async Task StartSelectedIdlerGamesAsync()
    {
        var selected = _allGames
            .Where(g => g.IsSelectedForIdle && !g.IsIdling && !g.IsHidden)
            .ToList();

        if (selected.Count == 0)
        {
            UpdatePickerSelectionSummary();
            return;
        }

        ErrorBannerText = null;
        TimeSpan? autoStop = SelectedDefaultAutoStopMinutes > 0
            ? TimeSpan.FromMinutes(SelectedDefaultAutoStopMinutes)
            : null;

        int started = 0;
        foreach (var game in selected)
        {
            if (_idlerCoordinator.ActiveCount >= IdlerCoordinator.MaxConcurrentSessions)
            {
                GlobalNoticeText = $"Started {Plural(started, "game", "games")}; reached Steam's 32-game limit.";
                break;
            }

            try
            {
                await _idlerCoordinator.StartIdlingAsync(game.AppId, game.Name, autoStop);
                game.IsSelectedForIdle = false;
                started++;
            }
            catch (Exception ex)
            {
                ErrorBannerText = $"Failed to idle {game.Name}: {ex.Message}";
                break;
            }
        }

        UpdatePickerSelectionSummary();
    }

    [RelayCommand]
    private void SaveIdlerPreset()
    {
        string name = NewPresetNameText.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorBannerText = "Enter a preset name (for example: Card Farm).";
            return;
        }

        if (name.Length > 32)
        {
            name = name[..32].Trim();
        }

        IReadOnlyList<uint> appIds = ActiveIdlerSessions.Count > 0
            ? ActiveIdlerSessions.Select(s => s.AppId).Distinct().ToList()
            : _allGames.Where(g => g.IsSelectedForIdle && !g.IsHidden).Select(g => g.AppId).Distinct().ToList();

        if (appIds.Count == 0)
        {
            ErrorBannerText = "Select games in the picker or start idling sessions first to save a preset.";
            return;
        }

        ErrorBannerText = null;
        for (int i = SavedIdlerPresets.Count - 1; i >= 0; i--)
        {
            if (string.Equals(SavedIdlerPresets[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                SavedIdlerPresets.RemoveAt(i);
            }
        }

        SavedIdlerPresets.Add(new IdlerPresetViewModel(name, appIds, SelectedDefaultAutoStopMinutes));
        HasSavedPresets = SavedIdlerPresets.Count > 0;
        NewPresetNameText = string.Empty;
        PersistSettings();
        GlobalNoticeText = $"Saved preset '{name}' ({Plural(appIds.Count, "game", "games")}).";
    }

    [RelayCommand]
    private async Task RunIdlerPresetAsync(IdlerPresetViewModel? preset)
    {
        if (preset is null || preset.AppIds.Count == 0)
        {
            return;
        }

        ErrorBannerText = null;
        int minutes = preset.AutoStopMinutes > 0 ? preset.AutoStopMinutes : SelectedDefaultAutoStopMinutes;
        TimeSpan? autoStop = minutes > 0 ? TimeSpan.FromMinutes(minutes) : null;

        int started = 0;
        foreach (uint appId in preset.AppIds)
        {
            if (_idlerCoordinator.IsIdling(appId))
            {
                continue;
            }

            if (_idlerCoordinator.ActiveCount >= IdlerCoordinator.MaxConcurrentSessions)
            {
                GlobalNoticeText = $"Preset '{preset.Name}': started {started}, hit Steam's 32-game limit.";
                break;
            }

            string gameName = _gamesByAppId.TryGetValue(appId, out var gameVm)
                ? gameVm.Name
                : (_knownMetadata.TryGetValue(appId, out var meta) && !string.IsNullOrWhiteSpace(meta.Name)
                    ? meta.Name!
                    : $"App {appId}");

            try
            {
                await _idlerCoordinator.StartIdlingAsync(appId, gameName, autoStop);
                started++;
            }
            catch (Exception ex)
            {
                ErrorBannerText = $"Preset '{preset.Name}' error on {gameName}: {ex.Message}";
                return;
            }
        }

        if (started > 0)
        {
            GlobalNoticeText = $"Started preset '{preset.Name}' ({Plural(started, "new session", "new sessions")}).";
        }
        else
        {
            GlobalNoticeText = $"All games in preset '{preset.Name}' are already idling.";
        }
    }

    [RelayCommand]
    private void DeleteIdlerPreset(IdlerPresetViewModel? preset)
    {
        if (preset is null)
        {
            return;
        }

        if (SavedIdlerPresets.Remove(preset))
        {
            HasSavedPresets = SavedIdlerPresets.Count > 0;
            PersistSettings();
        }
    }

    // ==================== COMPACT SETTINGS DRAWER ====================

    [RelayCommand]
    private async Task OpenSettingsDrawerAsync()
    {
        IsQuickSwitcherOpen = false;
        IsResetConfirmationOpen = false;
        IsUpdateModalOpen = false;
        IsDripModalOpen = false;
        IsSettingsDrawerOpen = true;
        StorageStatusText = null;
        if (!IsMeasuringArtwork)
        {
            await UpdateDiskArtworkSizeAsync(clear: false);
        }
    }

    [RelayCommand]
    private void CloseSettingsDrawer() => IsSettingsDrawerOpen = false;

    [RelayCommand]
    private void SelectAccentPreset(string? presetName)
    {
        SelectedAccentPreset = ThemeAccentManager.NormalizePreset(presetName);
    }

    [RelayCommand]
    private void SetCloseBehavior(string? behaviorName)
    {
        if (Enum.TryParse<CloseBehaviorKind>(behaviorName, ignoreCase: true, out var kind))
        {
            CloseBehavior = kind;
        }
    }

    [RelayCommand]
    private void ClearImageCache()
    {
        _clearImageMemoryCacheCallback?.Invoke();
        StorageStatusText = "Artwork memory cache cleared.";
    }

    [RelayCommand]
    private void OpenSteamStorePage(uint appId)
    {
        if (appId == 0)
        {
            return;
        }

        try
        {
            _openExternal($"https://store.steampowered.com/app/{appId}/");
        }
        catch (Exception ex)
        {
            ErrorBannerText = $"Could not open Steam Store page: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenAppDataFolder()
    {
        try
        {
            _openFolder(AppDataPaths.GetTallyDataDirectory());
            StorageStatusText = null;
        }
        catch (Exception ex)
        {
            StorageStatusText = $"Could not open the app data folder: {ex.Message}";
        }
    }

    private bool CanClearDiskArtworkCache() => !IsMeasuringArtwork;

    [RelayCommand(CanExecute = nameof(CanClearDiskArtworkCache))]
    private Task ClearDiskArtworkCacheAsync() => UpdateDiskArtworkSizeAsync(clear: true);

    private async Task UpdateDiskArtworkSizeAsync(bool clear)
    {
        IsMeasuringArtwork = true;
        DiskArtworkSizeText = clear ? "Clearing…" : "Calculating…";
        try
        {
            long bytes = await Task.Run(() =>
            {
                if (clear)
                {
                    _artworkCache.ClearDiskCache();
                }
                return _artworkCache.GetDiskCacheSizeBytes();
            });
            if (_disposed)
            {
                return;
            }
            if (clear)
            {
                BitmapImageCache.ClearAllFailedPaths();
            }
            DiskArtworkSizeText = bytes switch
            {
                < 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
                < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB"),
                _ => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024):0.#} MB"),
            };
            if (clear)
            {
                StorageStatusText = bytes == 0
                    ? "Disk artwork cache cleared."
                    : "Some artwork is still in use or has been downloaded again.";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_disposed)
            {
                DiskArtworkSizeText = "Unavailable";
                StorageStatusText = $"Could not access the artwork cache: {ex.Message}";
            }
        }
        finally
        {
            if (!_disposed)
            {
                IsMeasuringArtwork = false;
            }
        }
    }

    [RelayCommand]
    private void MinimizeToTray() => MinimizeToTrayRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenQuickSwitcher()
    {
        if (IsResetConfirmationOpen || IsUpdateModalOpen || IsDripModalOpen)
        {
            return;
        }

        IsSettingsDrawerOpen = false;
        QuickSwitcherQuery = string.Empty;
        UpdateQuickSwitcherResults();
        IsQuickSwitcherOpen = true;
    }

    [RelayCommand]
    private void CloseQuickSwitcher() => IsQuickSwitcherOpen = false;

    [RelayCommand]
    private void HandleEscape()
    {
        if (IsUpdateModalOpen && !IsDownloadingUpdate)
        {
            IsUpdateModalOpen = false;
            return;
        }

        if (IsResetConfirmationOpen)
        {
            IsResetConfirmationOpen = false;
            return;
        }

        if (IsDripModalOpen)
        {
            IsDripModalOpen = false;
            return;
        }

        if (IsQuickSwitcherOpen)
        {
            IsQuickSwitcherOpen = false;
            return;
        }

        if (IsSettingsDrawerOpen)
        {
            IsSettingsDrawerOpen = false;
            return;
        }

        if (IsAchievementSelectMode)
        {
            IsAchievementSelectMode = false;
        }
    }

    [RelayCommand]
    private async Task ExecuteQuickSwitcherItemAsync(QuickSwitcherItem? item)
    {
        QuickSwitcherItem? target = item;
        if (target is null && QuickSwitcherResults.Count > 0)
        {
            int idx = Math.Clamp(SelectedQuickSwitcherIndex, 0, QuickSwitcherResults.Count - 1);
            target = QuickSwitcherResults[idx];
        }

        if (target is null)
        {
            return;
        }

        IsQuickSwitcherOpen = false;
        await OpenGameForManagementInternalAsync(target.AppId);
    }

    [RelayCommand]
    private async Task IdleQuickSwitcherItemAsync(QuickSwitcherItem? item)
    {
        QuickSwitcherItem? target = item;
        if (target is null && QuickSwitcherResults.Count > 0)
        {
            int idx = Math.Clamp(SelectedQuickSwitcherIndex, 0, QuickSwitcherResults.Count - 1);
            target = QuickSwitcherResults[idx];
        }

        if (target is null)
        {
            return;
        }

        IsQuickSwitcherOpen = false;
        await ToggleIdleGameAsync(target.AppId);
    }

    [RelayCommand]
    private void DismissErrorBanner() => ErrorBannerText = null;

    partial void OnActiveSectionChanged(AppSection value)
    {
        if (_suppressSectionSideEffects)
        {
            return;
        }

        if (value != AppSection.Achievements && _activeManagerAppId is not null)
        {
            _ = ReleaseActiveManagerWorkerAsync();
        }
        else if (value == AppSection.Achievements && SelectedGameAppId > 0 && _activeManagerAppId != SelectedGameAppId)
        {
            _ = OpenGameForManagementInternalAsync(SelectedGameAppId);
        }
    }

    partial void OnUseGridViewChanged(bool value) => PersistSettings();
    partial void OnAutoCheckUpdatesChanged(bool value) => PersistSettings();

    partial void OnSelectedAccentPresetChanged(string value)
    {
        _applyAccentCallback?.Invoke(value);
        PersistSettings();
    }

    partial void OnLowRamModeChanged(bool value)
    {
        _applyLowRamCallback?.Invoke(value);
        PersistSettings();
    }

    partial void OnCloseBehaviorChanged(CloseBehaviorKind value) => PersistSettings();

    private void PersistSettings()
    {
        _settings = _settings with
        {
            AutoCheckUpdates = AutoCheckUpdates,
            UseGridView = UseGridView,
            AccentPreset = SelectedAccentPreset,
            LowRamMode = LowRamMode,
            CloseBehavior = CloseBehavior,
            FavoriteAppIds = _favoriteAppIds.Count == 0 ? null : _favoriteAppIds.OrderBy(id => id).ToList(),
            HiddenAppIds = _hiddenAppIds.Count == 0 ? null : _hiddenAppIds.OrderBy(id => id).ToList(),
            IdlerPresets = SavedIdlerPresets.Count == 0
                ? null
                : SavedIdlerPresets.Select(p => new IdlerPreset(p.Name, p.AppIds, p.AutoStopMinutes)).ToList(),
            AchievementSort = AchievementSort.ToString(),
        };
        _settingsStore.Save(_settings);
    }

    partial void OnLibrarySearchQueryChanged(string value) =>
        DebounceFilter(ref _libraryDebounceCts, value, ApplyLibraryFilter);

    partial void OnIdlerPickerSearchQueryChanged(string value) =>
        DebounceFilter(ref _idlerPickerDebounceCts, value, ApplyIdlerPickerFilter);

    partial void OnIdlerPickerFilterChanged(IdlerPickerFilterKind value) => ApplyIdlerPickerFilter();
    partial void OnLibraryFilterChanged(LibraryFilterKind value) => ApplyLibraryFilter();
    partial void OnLibrarySortChanged(LibrarySortKind value) => ApplyLibraryFilter();

    partial void OnAchievementSearchQueryChanged(string value) =>
        DebounceFilter(ref _achievementDebounceCts, value, ApplyAchievementFilter);

    partial void OnStatsSearchQueryChanged(string value) =>
        DebounceFilter(ref _statsDebounceCts, value, ApplyStatsFilter);

    partial void OnAchievementFilterChanged(AchievementFilterKind value) => ApplyAchievementFilter();
    partial void OnAchievementSortChanged(AchievementSortKind value)
    {
        ApplyAchievementFilter();
        PersistSettings();
    }
    partial void OnQuickSwitcherQueryChanged(string value) => UpdateQuickSwitcherResults();

    private void DebounceFilter(ref CancellationTokenSource? cts, string query, Action applyFilter)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = null;

        if (_searchDebounceMs <= 0 || string.IsNullOrWhiteSpace(query))
        {
            applyFilter();
            return;
        }

        var localCts = new CancellationTokenSource();
        cts = localCts;
        _ = RunDebounceAsync(localCts.Token, applyFilter);
    }

    private async Task RunDebounceAsync(CancellationToken ct, Action applyFilter)
    {
        try
        {
            await Task.Delay(_searchDebounceMs, ct).ConfigureAwait(false);
            if (!ct.IsCancellationRequested && !_disposed)
            {
                _dispatchToUi(() =>
                {
                    if (!ct.IsCancellationRequested && !_disposed)
                    {
                        applyFilter();
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer keystroke.
        }
    }

    partial void OnRevealHiddenAchievementsChanged(bool value)
    {
        foreach (var item in _allAchievements)
        {
            item.RevealHidden = value;
        }
        ApplyAchievementFilter();
    }

    private void ApplySnapshot(GameStatsSnapshot snapshot)
    {
        _sessionEditor.LoadSnapshot(snapshot);
        if (!string.IsNullOrWhiteSpace(snapshot.GameName) &&
            !snapshot.GameName.StartsWith("App ", StringComparison.Ordinal))
        {
            SelectedGameTitle = snapshot.GameName;
        }

        IsAchievementSelectMode = false;
        _allAchievements.Clear();
        foreach (var ach in snapshot.Achievements)
        {
            var vm = new AchievementItemViewModel(ach, OnAchievementItemToggled, OnAchievementBatchSelectionChanged)
            {
                RevealHidden = RevealHiddenAchievements,
            };
            _allAchievements.Add(vm);
        }

        _allStats.Clear();
        foreach (var stat in snapshot.Stats)
        {
            _allStats.Add(new StatItemViewModel(stat, OnStatItemEdited));
        }

        TotalStatCount = _allStats.Count;
        HasStatValidationErrors = false;
        UpdateAchievementSummary();
        UpdatePendingStateSummary();
        UpdateBatchSelectionCounts();
        ApplyAchievementFilter();
        ApplyStatsFilter();
    }

    partial void OnIsAchievementSelectModeChanged(bool value)
    {
        if (!value)
        {
            ClearAchievementSelection();
        }
    }

    private void OnAchievementBatchSelectionChanged(AchievementItemViewModel item)
    {
        if (!_suppressBatchSelectionCountUpdate)
        {
            UpdateBatchSelectionCounts();
        }
    }

    private void UpdateBatchSelectionCounts()
    {
        int selected = 0;
        int selectedLocked = 0;
        foreach (var item in _allAchievements)
        {
            if (item.IsEditable && item.IsSelectedForBatch)
            {
                selected++;
                if (!item.OriginalIsAchieved)
                {
                    selectedLocked++;
                }
            }
        }

        SelectedBatchCount = selected;
        SelectedBatchLockedCount = selectedLocked;
        SelectedBatchCountForDrip = selectedLocked;
    }

    private void OnAchievementItemToggled(AchievementItemViewModel item)
    {
        if (!_sessionEditor.SetAchievement(item.Id, item.IsAchieved))
        {
            item.SyncFromEditor(_sessionEditor.GetEffectiveAchievementState(item.Id), _sessionEditor.IsAchievementPending(item.Id));
            return;
        }

        item.IsDirty = _sessionEditor.IsAchievementPending(item.Id);
        UpdatePendingStateSummary();
        RefreshAchievementOrderAfterEdit();
    }

    private void OnStatItemEdited(StatItemViewModel item)
    {
        if (item.IsProtected)
        {
            item.ValidationError = "Stat is server-protected.";
            UpdateStatValidationFlag();
            return;
        }

        StatEditResult result;
        if (item.Kind == StatKind.Integer)
        {
            if (!int.TryParse(item.EditValueText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int intVal))
            {
                _sessionEditor.ClearStatPending(item.Id);
                item.IsDirty = false;
                item.ValidationError = "Enter a valid 32-bit integer.";
                UpdateStatValidationFlag();
                UpdatePendingStateSummary();
                return;
            }
            result = _sessionEditor.SetIntStat(item.Id, intVal);
        }
        else
        {
            if (!float.TryParse(item.EditValueText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float floatVal))
            {
                _sessionEditor.ClearStatPending(item.Id);
                item.IsDirty = false;
                item.ValidationError = "Enter a valid number.";
                UpdateStatValidationFlag();
                UpdatePendingStateSummary();
                return;
            }
            result = _sessionEditor.SetFloatStat(item.Id, floatVal);
        }

        item.IsDirty = result.IsDirty;
        item.ValidationError = result.ValidationError;
        UpdateStatValidationFlag();
        UpdatePendingStateSummary();
    }

    private void UpdateStatValidationFlag() =>
        HasStatValidationErrors = _allStats.Any(s => !string.IsNullOrWhiteSpace(s.ValidationError));

    private void SyncAchievementRowsFromEditor()
    {
        foreach (var vm in _allAchievements)
        {
            bool effective = _sessionEditor.GetEffectiveAchievementState(vm.Id);
            bool dirty = _sessionEditor.IsAchievementPending(vm.Id);
            vm.SyncFromEditor(effective, dirty);
        }
        RefreshAchievementOrderAfterEdit();
    }

    private void RefreshAchievementOrderAfterEdit()
    {
        if (AchievementFilter is AchievementFilterKind.Locked or AchievementFilterKind.Unlocked ||
            AchievementSort != AchievementSortKind.Default || !string.IsNullOrWhiteSpace(AchievementSearchQuery))
        {
            ApplyAchievementFilter();
        }
    }

    private void UpdateAchievementSummary()
    {
        int total = _allAchievements.Count;
        int unlocked = _allAchievements.Count(a => a.OriginalIsAchieved);
        TotalAchievementCount = total;
        UnlockedAchievementCount = unlocked;
        UnlockProgressPercent = total > 0 ? Math.Round(unlocked * 100.0 / total, 1) : 0;

        AchievementSummaryText = total == 0
            ? $"No achievements · {_allStats.Count} stats"
            : $"{unlocked} / {total} ({UnlockProgressPercent:0}%) · {_allStats.Count} stats";
    }

    private void UpdatePendingStateSummary()
    {
        HasPendingChanges = _sessionEditor.HasPendingChanges;
        if (!HasPendingChanges)
        {
            PendingSummaryText = string.Empty;
            return;
        }

        var parts = new List<string>();
        if (_sessionEditor.PendingUnlockCount > 0)
        {
            parts.Add($"{_sessionEditor.PendingUnlockCount} unlock");
        }
        if (_sessionEditor.PendingLockCount > 0)
        {
            parts.Add($"{_sessionEditor.PendingLockCount} lock");
        }
        if (_sessionEditor.PendingStatCount > 0)
        {
            parts.Add($"{_sessionEditor.PendingStatCount} stat");
        }
        PendingSummaryText = $"{_sessionEditor.TotalPendingCount} pending ({string.Join(", ", parts)})";
    }

    private void ApplyLibraryFilter()
    {
        string query = LibrarySearchQuery.Trim();
        var matching = new List<GameItemViewModel>(_allGames.Count);

        foreach (var game in _allGames)
        {
            if (LibraryFilter == LibraryFilterKind.Hidden)
            {
                if (!game.IsHidden)
                {
                    continue;
                }
            }
            else
            {
                if (game.IsHidden)
                {
                    continue;
                }

                bool matchesFilter = LibraryFilter switch
                {
                    LibraryFilterKind.Games => game.IsStandardGame && (game.IsInstalled || game.IsOwned),
                    LibraryFilterKind.Favorites => game.IsFavorite,
                    LibraryFilterKind.Installed => game.IsInstalled,
                    LibraryFilterKind.Idling => game.IsIdling,
                    _ => true,
                };

                if (!matchesFilter)
                {
                    continue;
                }
            }

            if (!string.IsNullOrEmpty(query) &&
                !game.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !game.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matching.Add(game);
        }

        bool pinFavoritesFirst = LibraryFilter != LibraryFilterKind.Hidden;
        IEnumerable<GameItemViewModel> ordered = (LibrarySort, pinFavoritesFirst) switch
        {
            (LibrarySortKind.Name, true) => matching
                .OrderByDescending(g => g.IsFavorite)
                .ThenBy(g => g.Name.StartsWith("App ", StringComparison.Ordinal))
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.AppId),
            (LibrarySortKind.Name, false) => matching
                .OrderBy(g => g.Name.StartsWith("App ", StringComparison.Ordinal))
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.AppId),
            (LibrarySortKind.Playtime, true) => matching
                .OrderByDescending(g => g.IsFavorite)
                .ThenByDescending(g => g.Model.PlaytimeMinutes)
                .ThenByDescending(g => g.IsInstalled)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            (LibrarySortKind.Playtime, false) => matching
                .OrderByDescending(g => g.Model.PlaytimeMinutes)
                .ThenByDescending(g => g.IsInstalled)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            (_, true) => matching.OrderByDescending(g => g.IsFavorite),
            _ => matching,
        };

        FilteredGames.ReplaceAll(ordered);

        if (string.IsNullOrEmpty(query) && LibraryFilter == LibraryFilterKind.Games)
        {
            LibraryFilterStatusText = LibrarySummaryText;
        }
        else
        {
            int visibleLibraryTotal = Math.Max(0, _allGames.Count - _hiddenAppIds.Count);
            LibraryFilterStatusText = LibraryFilter == LibraryFilterKind.Hidden
                ? Plural(FilteredGames.Count, "hidden app", "hidden apps")
                : $"Showing {FilteredGames.Count} of {Plural(visibleLibraryTotal, "game", "games")}";
        }

        IsHiddenFilterEmpty = LibraryFilter == LibraryFilterKind.Hidden && FilteredGames.Count == 0;
        (LibraryEmptyTitle, LibraryEmptySubtitle) = LibraryFilter switch
        {
            LibraryFilterKind.Hidden => (
                "No hidden apps",
                "Right-click any game card or list row and choose Hide App to clutter-free your library."),
            LibraryFilterKind.Favorites => (
                "No pinned favorites yet",
                "Click ★ on any game or right-click to pin favorites to the top of Games and Idler."),
            _ => (
                "No matching games found",
                "Adjust your search/filter or enter any Steam AppID in the top bar."),
        };

        RebuildGameRows();

        if (!IsResolvingMetadata && FilteredGames.Any(g => string.IsNullOrWhiteSpace(g.HeaderImagePath)))
        {
            LoadMissingLibraryHeadersAsync();
        }
    }

    private void ApplyIdlerPickerFilter()
    {
        string query = IdlerPickerSearchQuery.Trim();
        var matching = new List<GameItemViewModel>(_allGames.Count);
        int total = 0;

        foreach (var game in _allGames)
        {
            if (game.IsHidden)
            {
                continue;
            }

            total++;
            bool matchesFilter = IdlerPickerFilter switch
            {
                IdlerPickerFilterKind.Games => game.IsStandardGame && (game.IsInstalled || game.IsOwned),
                IdlerPickerFilterKind.Installed => game.IsInstalled,
                IdlerPickerFilterKind.Favorites => game.IsFavorite,
                _ => true,
            };

            if (!matchesFilter)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(query) &&
                !game.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !game.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matching.Add(game);
        }

        FilteredIdlerPickerGames.ReplaceAll(matching
            .OrderByDescending(g => g.IsFavorite)
            .ThenBy(g => g.IsIdling));

        HasFilteredIdlerPickerEmpty = FilteredIdlerPickerGames.Count == 0;
        IdlerPickerMatchText = $"Showing {matching.Count} of {total}";

        if (!IsResolvingMetadata && FilteredIdlerPickerGames.Any(g => string.IsNullOrWhiteSpace(g.HeaderImagePath)))
        {
            LoadMissingLibraryHeadersAsync();
        }
    }

    private void UpdatePickerSelectionSummary()
    {
        SelectedPickerCount = _allGames.Count(g => g.IsSelectedForIdle && !g.IsIdling && !g.IsHidden);
    }

    private void RebuildGameRows()
    {
        int cols = Math.Max(1, GridColumns);
        var rows = new List<GameRowGroup>((FilteredGames.Count + cols - 1) / cols);
        for (int i = 0; i < FilteredGames.Count; i += cols)
        {
            int count = Math.Min(cols, FilteredGames.Count - i);
            var slice = new List<GameItemViewModel>(count);
            for (int j = 0; j < count; j++)
            {
                slice.Add(FilteredGames[i + j]);
            }
            rows.Add(new GameRowGroup(slice));
        }
        FilteredGameRows.ReplaceAll(rows);
    }

    private void ApplyAchievementFilter()
    {
        string query = AchievementSearchQuery.Trim();
        var matches = _allAchievements.Where(ach =>
        {
            bool matchesFilter = AchievementFilter switch
            {
                AchievementFilterKind.Locked => !ach.IsAchieved,
                AchievementFilterKind.Unlocked => ach.IsAchieved,
                AchievementFilterKind.Hidden => ach.IsHidden,
                _ => true,
            };

            return matchesFilter && (query.Length == 0 ||
                ach.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                ach.DisplayDescription.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                ach.Id.Contains(query, StringComparison.OrdinalIgnoreCase));
        });

        // Keep snapshot order for ties and sort only by titles the user can see.
        var ordered = AchievementSort switch
        {
            AchievementSortKind.LockedFirst => matches.OrderBy(a => a.IsAchieved),
            AchievementSortKind.UnlockedFirst => matches.OrderByDescending(a => a.IsAchieved),
            AchievementSortKind.Name => matches.OrderBy(a => a.DisplayTitle, StringComparer.CurrentCultureIgnoreCase),
            _ => matches,
        };

        FilteredAchievements.ReplaceAll(ordered);

        OnPropertyChanged(nameof(AchievementMatchText));
        HasFilteredAchievementsEmpty = _allAchievements.Count > 0 && FilteredAchievements.Count == 0;
    }

    private void ApplyStatsFilter()
    {
        string query = StatsSearchQuery.Trim();
        var matches = new List<StatItemViewModel>(_allStats.Count);

        foreach (var stat in _allStats)
        {
            if (!string.IsNullOrEmpty(query) &&
                !stat.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !stat.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            matches.Add(stat);
        }

        FilteredStats.ReplaceAll(matches);
        OnPropertyChanged(nameof(StatsMatchText));
        HasFilteredStatsEmpty = _allStats.Count > 0 && FilteredStats.Count == 0;
    }

    private void UpdateQuickSwitcherResults()
    {
        string query = QuickSwitcherQuery.Trim();
        var results = new List<QuickSwitcherItem>(13);

        IEnumerable<GameItemViewModel> pool = string.IsNullOrEmpty(query)
            ? _allGames.Where(g => g.IsStandardGame && (g.IsInstalled || g.IsOwned)).Take(12)
            : _allGames
                .Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            g.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(12);

        foreach (var game in pool)
        {
            results.Add(new QuickSwitcherItem(
                AppId: game.AppId,
                Title: game.Name,
                Subtitle: $"AppID {game.AppId} · {(game.IsInstalled ? "Installed" : game.PlaytimeText)}",
                IsManualEntry: false,
                IsIdling: game.IsIdling));
        }

        if (uint.TryParse(query, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedAppId) &&
            parsedAppId > 0 &&
            results.All(r => r.AppId != parsedAppId))
        {
            results.Insert(0, new QuickSwitcherItem(
                AppId: parsedAppId,
                Title: $"Load AppID {parsedAppId}",
                Subtitle: "Open directly by Steam AppID",
                IsManualEntry: true,
                IsIdling: _idlerCoordinator.IsIdling(parsedAppId)));
        }

        QuickSwitcherResults.ReplaceAll(results);
        SelectedQuickSwitcherIndex = QuickSwitcherResults.Count > 0 ? 0 : -1;
        OnPropertyChanged(nameof(HasQuickSwitcherEmpty));
    }

    private void RebuildGamesIndex()
    {
        _gamesByAppId.Clear();
        var models = new List<SteamGame>(_allGames.Count);
        foreach (var game in _allGames)
        {
            _gamesByAppId[game.AppId] = game;
            models.Add(game.Model);
        }
        _gameModelsSnapshot = models;
    }

    private void OnIdlerSessionsChanged(object? sender, EventArgs e) =>
        _dispatchToUi(SyncIdlerSessions);

    private void SyncIdlerSessions()
    {
        var active = _idlerCoordinator.GetActiveSessions();
        var sessionVms = new List<IdlerSessionViewModel>(active.Count);
        DateTimeOffset now = _timeProvider.UtcNow;

        foreach (var session in active)
        {
            _gamesByAppId.TryGetValue(session.AppId, out var matchedGame);
            var vm = new IdlerSessionViewModel(session, (id, dur) => _idlerCoordinator.UpdateAutoStopTimer(id, dur))
            {
                HeaderImagePath = matchedGame?.HeaderImagePath
                    ?? _artworkCache.TryGetLocalHeaderPath(session.AppId, _steamInstallPath, matchedGame?.HeaderImageAsset),
            };
            vm.UpdateTimers(now);
            sessionVms.Add(vm);
            _ = LoadSessionHeaderAsync(vm, matchedGame);
        }

        ActiveIdlerSessions.ReplaceAll(sessionVms);

        ActiveIdlerCount = ActiveIdlerSessions.Count;
        IsSelectedGameIdling = SelectedGameAppId > 0 && _idlerCoordinator.IsIdling(SelectedGameAppId);

        var activeMap = ActiveIdlerSessions.ToDictionary(s => s.AppId, s => s.ElapsedText);
        foreach (var game in _allGames)
        {
            if (activeMap.TryGetValue(game.AppId, out string? elapsed))
            {
                game.IsIdling = true;
                game.IsSelectedForIdle = false;
                game.IdleElapsedText = elapsed;
            }
            else
            {
                game.IsIdling = false;
                game.IdleElapsedText = "00:00:00";
            }
        }

        UpdatePickerSelectionSummary();
        ApplyIdlerPickerFilter();
        if (LibraryFilter == LibraryFilterKind.Idling)
        {
            ApplyLibraryFilter();
        }

        TrayStatusChanged?.Invoke(this, (ActiveIdlerCount, IsSteamConnected));
    }

    private async Task LoadSessionHeaderAsync(IdlerSessionViewModel sessionVm, GameItemViewModel? matchedGame)
    {
        if (!string.IsNullOrWhiteSpace(sessionVm.HeaderImagePath))
        {
            return;
        }
        try
        {
            string? path = await _artworkCache.GetGameHeaderPathAsync(
                sessionVm.AppId,
                _steamInstallPath,
                matchedGame?.HeaderImageAsset,
                matchedGame?.CapsuleImageAsset).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(path))
            {
                _dispatchToUi(() => sessionVm.HeaderImagePath = path);
            }
        }
        catch
        {
            // Ignore artwork fetch failures.
        }
    }

    private void LoadMissingLibraryHeadersAsync()
    {
        _headerLoadCts?.Cancel();
        _headerLoadCts?.Dispose();
        _headerLoadCts = new CancellationTokenSource();
        var ct = _headerLoadCts.Token;

        // Only fetch from CDN for visible games lacking an instant local Steam librarycache header.
        int maxPrefetch = LowRamMode ? 48 : 160;
        var missing = FilteredGames
            .Concat(FilteredIdlerPickerGames)
            .Where(g => string.IsNullOrWhiteSpace(g.HeaderImagePath))
            .DistinctBy(g => g.AppId)
            .Take(maxPrefetch)
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            using var gate = new SemaphoreSlim(3, 3);
            await Task.WhenAll(missing.Select(async game =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    string? path = await _artworkCache.GetGameHeaderPathAsync(
                        game.AppId,
                        _steamInstallPath,
                        game.HeaderImageAsset,
                        game.CapsuleImageAsset,
                        ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        _dispatchToUi(() => game.HeaderImagePath = path);
                    }
                }
                catch
                {
                    // Ignore missing artwork on private/offline apps.
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);
        }, ct);
    }

    private async Task LoadSelectedGameMediaAsync(GameStatsSnapshot snapshot, GameItemViewModel? matchedGame)
    {
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _iconLoadCts = new CancellationTokenSource();
        var ct = _iconLoadCts.Token;

        if (string.IsNullOrWhiteSpace(SelectedGameHeaderPath))
        {
            try
            {
                string? headerPath = await _artworkCache.GetGameHeaderPathAsync(
                    snapshot.AppId,
                    _steamInstallPath,
                    matchedGame?.HeaderImageAsset,
                    matchedGame?.CapsuleImageAsset,
                    ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(headerPath) && !ct.IsCancellationRequested)
                {
                    _dispatchToUi(() =>
                    {
                        if (!ct.IsCancellationRequested && SelectedGameAppId == snapshot.AppId)
                        {
                            SelectedGameHeaderPath = headerPath;
                        }
                    });
                }
            }
            catch
            {
                // Ignore header failure.
            }
        }

        var rows = _allAchievements.ToList();
        using var gate = new SemaphoreSlim(4, 4);
        await Task.WhenAll(rows.Select(async row =>
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (!string.IsNullOrWhiteSpace(row.IconUnlockedName))
                {
                    string? unlockedPath = await _artworkCache.GetAchievementIconPathAsync(snapshot.AppId, row.IconUnlockedName, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(unlockedPath))
                    {
                        _dispatchToUi(() => row.IconUnlockedPath = unlockedPath);
                    }
                }

                if (!string.IsNullOrWhiteSpace(row.IconLockedName) &&
                    !string.Equals(row.IconLockedName, row.IconUnlockedName, StringComparison.OrdinalIgnoreCase))
                {
                    string? lockedPath = await _artworkCache.GetAchievementIconPathAsync(snapshot.AppId, row.IconLockedName, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(lockedPath))
                    {
                        _dispatchToUi(() => row.IconLockedPath = lockedPath);
                    }
                }
            }
            catch
            {
                // Ignore individual icon download failures.
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
    }

    private static string ResolveAppVersionText()
    {
        var asm = typeof(MainViewModel).Assembly;
        string? infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
        {
            int plusIdx = infoVer.IndexOf('+');
            string clean = plusIdx >= 0 ? infoVer[..plusIdx] : infoVer;
            return clean.StartsWith('v') ? clean : "v" + clean;
        }

        var ver = asm.GetName().Version;
        return ver is not null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v0.6.1";
    }

    private static string Plural(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count} {plural}";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _idlerCoordinator.SessionsChanged -= OnIdlerSessionsChanged;
        _dripUnlockCts?.Cancel();
        _dripUnlockCts?.Dispose();
        _libraryDebounceCts?.Cancel();
        _libraryDebounceCts?.Dispose();
        _achievementDebounceCts?.Cancel();
        _achievementDebounceCts?.Dispose();
        _statsDebounceCts?.Cancel();
        _statsDebounceCts?.Dispose();
        _idlerPickerDebounceCts?.Cancel();
        _idlerPickerDebounceCts?.Dispose();
        _gameLoadCts?.Cancel();
        _gameLoadCts?.Dispose();
        _headerLoadCts?.Cancel();
        _headerLoadCts?.Dispose();
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _metadataCts?.Cancel();
        _metadataCts?.Dispose();
        _updateCheckCts?.Cancel();
        _updateCheckCts?.Dispose();
        _updateCts?.Cancel();
        _updateCts?.Dispose();
    }
}
