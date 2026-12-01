using System.Collections.ObjectModel;
using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;
using Tally.Core.Services;

namespace Tally.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ISteamLocator _steamLocator;
    private readonly SteamLibraryScanner _libraryScanner;
    private readonly IWorkerSupervisor _workerSupervisor;
    private readonly IdlerCoordinator _idlerCoordinator;
    private readonly IGameProcessGuard _processGuard;
    private readonly IArtworkCacheService _artworkCache;
    private readonly ITimeProvider _timeProvider;
    private readonly Action<Action> _dispatchToUi;
    private readonly AchievementSessionEditor _sessionEditor = new();

    private readonly List<GameItemViewModel> _allGames = [];
    private readonly List<AchievementItemViewModel> _allAchievements = [];
    private readonly List<StatItemViewModel> _allStats = [];

    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _headerLoadCts;
    private CancellationTokenSource? _gameLoadCts;
    private string? _steamInstallPath;
    private uint? _activeManagerAppId;
    private int _gameLoadSequence;
    private bool _hasLoadedSnapshot;
    private bool _disposed;

    public MainViewModel(
        ISteamLocator steamLocator,
        SteamLibraryScanner libraryScanner,
        IWorkerSupervisor workerSupervisor,
        IdlerCoordinator idlerCoordinator,
        IGameProcessGuard processGuard,
        IArtworkCacheService artworkCache,
        ITimeProvider? timeProvider = null,
        Action<Action>? dispatchToUi = null)
    {
        _steamLocator = steamLocator ?? throw new ArgumentNullException(nameof(steamLocator));
        _libraryScanner = libraryScanner ?? throw new ArgumentNullException(nameof(libraryScanner));
        _workerSupervisor = workerSupervisor ?? throw new ArgumentNullException(nameof(workerSupervisor));
        _idlerCoordinator = idlerCoordinator ?? throw new ArgumentNullException(nameof(idlerCoordinator));
        _processGuard = processGuard ?? throw new ArgumentNullException(nameof(processGuard));
        _artworkCache = artworkCache ?? throw new ArgumentNullException(nameof(artworkCache));
        _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
        _dispatchToUi = dispatchToUi ?? (action => action());

        AppVersionText = ResolveAppVersionText();
        _idlerCoordinator.SessionsChanged += OnIdlerSessionsChanged;
    }

    public string AppVersionText { get; }
    public ObservableCollection<GameItemViewModel> FilteredGames { get; } = [];
    public ObservableCollection<AchievementItemViewModel> FilteredAchievements { get; } = [];
    public ObservableCollection<StatItemViewModel> FilteredStats { get; } = [];
    public ObservableCollection<IdlerSessionViewModel> ActiveIdlerSessions { get; } = [];
    public ObservableCollection<QuickSwitcherItem> QuickSwitcherResults { get; } = [];

    [ObservableProperty]
    private AppSection _activeSection = AppSection.Library;

    [ObservableProperty]
    private ManagerSubTabKind _managerSubTab = ManagerSubTabKind.Achievements;

    [ObservableProperty]
    private bool _isSteamInstalled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    private bool _isSteamConnected;

    [ObservableProperty]
    private string _steamStatusText = "Checking Steam...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CommitBlockedReason))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    private bool _hasRunningGameWarning;

    [ObservableProperty]
    private bool _hasVacWarning;

    [ObservableProperty]
    private string? _runningGameWarningMessage;

    [ObservableProperty]
    private string _librarySearchQuery = string.Empty;

    [ObservableProperty]
    private LibraryFilterKind _libraryFilter = LibraryFilterKind.All;

    [ObservableProperty]
    private string _manualAppIdText = string.Empty;

    [ObservableProperty]
    private string _librarySummaryText = "Scanning local library...";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedGame))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    [NotifyCanExecuteChangedFor(nameof(UnlockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(LockAllCommand))]
    private uint _selectedGameAppId;

    [ObservableProperty]
    private string _selectedGameTitle = "Select a game";

    [ObservableProperty]
    private string? _selectedGameHeaderPath;

    [ObservableProperty]
    private bool _isSelectedGameIdling;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(LockAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    [NotifyCanExecuteChangedFor(nameof(RequestResetStatsCommand))]
    private bool _isLoadingGame;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowManagerFooter))]
    [NotifyCanExecuteChangedFor(nameof(CommitChangesCommand))]
    private bool _isCommitting;

    [ObservableProperty]
    private string _achievementSearchQuery = string.Empty;

    [ObservableProperty]
    private AchievementFilterKind _achievementFilter = AchievementFilterKind.All;

    [ObservableProperty]
    private bool _revealHiddenAchievements;

    [ObservableProperty]
    private string _achievementSummaryText = string.Empty;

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
    private string? _errorBannerText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdlerCapacityText))]
    [NotifyPropertyChangedFor(nameof(HasActiveIdlerSessions))]
    private int _activeIdlerCount;

    [ObservableProperty]
    private int _selectedDefaultAutoStopMinutes;

    [ObservableProperty]
    private string _idlerManualAppIdText = string.Empty;

    [ObservableProperty]
    private bool _isQuickSwitcherOpen;

    [ObservableProperty]
    private string _quickSwitcherQuery = string.Empty;

    [ObservableProperty]
    private int _selectedQuickSwitcherIndex;

    [ObservableProperty]
    private bool _isResetConfirmationOpen;

    [ObservableProperty]
    private bool _confirmResetIncludeAchievements;

    public bool HasSelectedGame => SelectedGameAppId > 0;
    public bool HasActiveIdlerSessions => ActiveIdlerCount > 0;
    public bool ShowManagerFooter => HasPendingChanges || IsCommitting || !string.IsNullOrWhiteSpace(StatusFeedbackText);
    public string? CommitBlockedReason =>
        !IsSteamConnected ? "Steam client is offline — start Steam to commit changes." :
        HasRunningGameWarning ? "A game process is running — close all games before committing changes." :
        HasStatValidationErrors ? "Fix stat validation errors before committing." :
        null;
    public string IdlerCapacityText => $"{ActiveIdlerCount} / {IdlerCoordinator.MaxConcurrentSessions} active";

    public event EventHandler? MinimizeToTrayRequested;
    public event EventHandler<(int IdlingCount, bool IsSteamConnected)>? TrayStatusChanged;

    public void Initialize()
    {
        PollEnvironment();
        RefreshLibrary();
        SyncIdlerSessions();
    }

    public void PollEnvironment()
    {
        if (_disposed)
        {
            return;
        }

        var status = _steamLocator.GetClientStatus();
        IsSteamInstalled = status.IsInstalled;
        IsSteamConnected = status.IsRunning;
        SteamStatusText = status.StatusText;
        _steamInstallPath = status.InstallPath;

        var gameModels = _allGames.Select(g => g.Model).ToList();
        var check = _processGuard.CheckRunningGames(gameModels, _workerSupervisor.IsWorkerPid);
        HasRunningGameWarning = check.HasRunningGames;
        HasVacWarning = check.HasVacProtectedGame;

        if (check.HasRunningGames)
        {
            var first = check.Warnings[0];
            string gameLabel = first.MatchedGameName ?? first.ProcessName;
            RunningGameWarningMessage = check.HasVacProtectedGame
                ? $"VAC-protected process detected ({gameLabel}, PID {first.ProcessId}). Stat commits are blocked until all games exit."
                : $"Game process detected ({gameLabel}, PID {first.ProcessId}). Close running games before modifying Steam stats.";
        }
        else
        {
            RunningGameWarningMessage = null;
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
        }

        foreach (var game in _allGames)
        {
            var active = ActiveIdlerSessions.FirstOrDefault(s => s.AppId == game.AppId);
            if (active is not null)
            {
                game.IdleElapsedText = active.ElapsedText;
            }
        }

        await _idlerCoordinator.CheckAutoStopTimersAsync();
    }

    [RelayCommand]
    private void RefreshLibrary()
    {
        var installation = _steamLocator.LocateInstallation();
        _steamInstallPath = installation?.InstallPath;

        var discovered = installation is not null
            ? _libraryScanner.Scan(installation)
            : [];

        _allGames.Clear();
        foreach (var game in discovered)
        {
            var vm = new GameItemViewModel(game)
            {
                IsIdling = _idlerCoordinator.IsIdling(game.AppId),
            };
            _allGames.Add(vm);
        }

        int installedCount = _allGames.Count(g => g.IsInstalled);
        LibrarySummaryText = installation is null
            ? "Steam installation not found. You can still load an AppID manually once Steam is available."
            : $"{_allGames.Count} games discovered ({installedCount} installed)";

        ApplyLibraryFilter();
        LoadLibraryHeadersAsync();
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

        int sequence = ++_gameLoadSequence;
        _gameLoadCts?.Cancel();
        _gameLoadCts?.Dispose();
        _gameLoadCts = new CancellationTokenSource();
        CancellationToken ct = _gameLoadCts.Token;

        ErrorBannerText = null;
        StatusFeedbackText = null;
        _hasLoadedSnapshot = false;
        ActiveSection = AppSection.Achievements;
        SelectedGameAppId = appId;
        SelectedGameTitle = _allGames.FirstOrDefault(g => g.AppId == appId)?.Name ?? $"App {appId}";
        SelectedGameHeaderPath = _allGames.FirstOrDefault(g => g.AppId == appId)?.HeaderImagePath;
        IsSelectedGameIdling = _idlerCoordinator.IsIdling(appId);
        IsLoadingGame = true;
        HasPendingChanges = false;
        HasStatValidationErrors = false;
        PendingSummaryText = string.Empty;

        uint? previousManagerAppId = _activeManagerAppId;
        _activeManagerAppId = appId;

        if (previousManagerAppId is { } prevId && prevId != appId)
        {
            try
            {
                await _workerSupervisor.ReleaseWorkerAsync(prevId, releaseIdlingPin: false, releaseManagerPin: true, ct);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        try
        {
            var snapshot = await _workerSupervisor.LoadGameStatsAsync(appId, ct);
            if (sequence != _gameLoadSequence || ct.IsCancellationRequested)
            {
                return false;
            }

            ApplySnapshot(snapshot);
            _hasLoadedSnapshot = true;
            _ = LoadSelectedGameMediaAsync(snapshot);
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
            FilteredAchievements.Clear();
            FilteredStats.Clear();
            HasPendingChanges = false;
            HasStatValidationErrors = false;
            PendingSummaryText = string.Empty;
            AchievementSummaryText = "Could not load game stats.";
            ErrorBannerText = ex.Message;
            return false;
        }
        finally
        {
            if (sequence == _gameLoadSequence)
            {
                IsLoadingGame = false;
                UnlockAllCommand.NotifyCanExecuteChanged();
                LockAllCommand.NotifyCanExecuteChanged();
                CommitChangesCommand.NotifyCanExecuteChanged();
                RequestResetStatsCommand.NotifyCanExecuteChanged();
            }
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

    private bool CanBulkEditAchievements() => HasSelectedGame && _hasLoadedSnapshot && !IsLoadingGame;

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
        !HasStatValidationErrors &&
        IsSteamConnected &&
        !HasRunningGameWarning &&
        SelectedGameAppId > 0;

    [RelayCommand(CanExecute = nameof(CanCommitChanges))]
    private async Task CommitChangesAsync()
    {
        // Re-check Steam client & running/VAC games synchronously immediately before committing (zero TOCTOU gap).
        PollEnvironment();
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
            ApplyAchievementFilter();
            StatusFeedbackText = $"Committed {result.AppliedAchievements} achievement(s) and {result.AppliedStats} stat(s) to Steam.";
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

    private bool CanResetStats() => SelectedGameAppId > 0 && _hasLoadedSnapshot && !IsLoadingGame && IsSteamConnected && !HasRunningGameWarning;

    [RelayCommand(CanExecute = nameof(CanResetStats))]
    private void RequestResetStats()
    {
        PollEnvironment();
        if (!CanResetStats())
        {
            return;
        }

        ConfirmResetIncludeAchievements = false;
        IsQuickSwitcherOpen = false;
        IsResetConfirmationOpen = true;
    }

    [RelayCommand]
    private void CancelResetStats() => IsResetConfirmationOpen = false;

    [RelayCommand]
    private async Task ConfirmResetStatsAsync()
    {
        bool includeAchievements = ConfirmResetIncludeAchievements;
        IsResetConfirmationOpen = false;

        PollEnvironment();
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
            StatusFeedbackText = $"App {appId} is already idling.";
            return;
        }

        IdlerManualAppIdText = string.Empty;
        await ToggleIdleGameAsync(appId);
    }

    [RelayCommand]
    private async Task StopIdleGameAsync(uint appId)
    {
        await _idlerCoordinator.StopIdlingAsync(appId);
    }

    [RelayCommand]
    private async Task StopAllIdlingAsync()
    {
        await _idlerCoordinator.StopAllAsync();
    }

    [RelayCommand]
    private void SetDefaultAutoStopMinutes(string minutesStr)
    {
        if (int.TryParse(minutesStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) && mins >= 0)
        {
            SelectedDefaultAutoStopMinutes = mins;
        }
    }

    [RelayCommand]
    private void MinimizeToTray() => MinimizeToTrayRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenQuickSwitcher()
    {
        if (IsResetConfirmationOpen)
        {
            return;
        }

        QuickSwitcherQuery = string.Empty;
        UpdateQuickSwitcherResults();
        IsQuickSwitcherOpen = true;
    }

    [RelayCommand]
    private void CloseQuickSwitcher() => IsQuickSwitcherOpen = false;

    [RelayCommand]
    private void HandleEscape()
    {
        if (IsResetConfirmationOpen)
        {
            IsResetConfirmationOpen = false;
            return;
        }

        if (IsQuickSwitcherOpen)
        {
            IsQuickSwitcherOpen = false;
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

    partial void OnLibrarySearchQueryChanged(string value) => ApplyLibraryFilter();
    partial void OnLibraryFilterChanged(LibraryFilterKind value) => ApplyLibraryFilter();
    partial void OnAchievementSearchQueryChanged(string value) => ApplyAchievementFilter();
    partial void OnAchievementFilterChanged(AchievementFilterKind value) => ApplyAchievementFilter();
    partial void OnQuickSwitcherQueryChanged(string value) => UpdateQuickSwitcherResults();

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
        SelectedGameTitle = snapshot.GameName;

        _allAchievements.Clear();
        foreach (var ach in snapshot.Achievements)
        {
            var vm = new AchievementItemViewModel(ach, OnAchievementItemToggled)
            {
                RevealHidden = RevealHiddenAchievements,
            };
            _allAchievements.Add(vm);
        }

        _allStats.Clear();
        FilteredStats.Clear();
        foreach (var stat in snapshot.Stats)
        {
            var vm = new StatItemViewModel(stat, OnStatItemEdited);
            _allStats.Add(vm);
            FilteredStats.Add(vm);
        }

        HasStatValidationErrors = false;
        UpdateAchievementSummary();
        UpdatePendingStateSummary();
        ApplyAchievementFilter();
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
    }

    private void UpdateAchievementSummary()
    {
        int total = _allAchievements.Count;
        int unlocked = _allAchievements.Count(a => a.OriginalIsAchieved);
        AchievementSummaryText = total == 0
            ? "No achievements found for this AppID."
            : $"{unlocked} / {total} unlocked · {_allStats.Count} stats";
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
            parts.Add($"{_sessionEditor.PendingUnlockCount} unlock(s)");
        }
        if (_sessionEditor.PendingLockCount > 0)
        {
            parts.Add($"{_sessionEditor.PendingLockCount} lock(s)");
        }
        if (_sessionEditor.PendingStatCount > 0)
        {
            parts.Add($"{_sessionEditor.PendingStatCount} stat(s)");
        }
        PendingSummaryText = $"{_sessionEditor.TotalPendingCount} unsaved change(s): {string.Join(", ", parts)}";
    }

    private void ApplyLibraryFilter()
    {
        string query = LibrarySearchQuery.Trim();
        FilteredGames.Clear();

        foreach (var game in _allGames)
        {
            bool matchesFilter = LibraryFilter switch
            {
                LibraryFilterKind.Installed => game.IsInstalled,
                LibraryFilterKind.Known => !game.IsInstalled,
                LibraryFilterKind.Idling => game.IsIdling,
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

            FilteredGames.Add(game);
        }
    }

    private void ApplyAchievementFilter()
    {
        string query = AchievementSearchQuery.Trim();
        FilteredAchievements.Clear();

        foreach (var ach in _allAchievements)
        {
            bool matchesFilter = AchievementFilter switch
            {
                AchievementFilterKind.Locked => !ach.IsAchieved,
                AchievementFilterKind.Unlocked => ach.IsAchieved,
                AchievementFilterKind.Hidden => ach.IsHidden,
                _ => true,
            };

            if (!matchesFilter)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(query) &&
                !ach.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !ach.DisplayDescription.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !ach.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            FilteredAchievements.Add(ach);
        }
    }

    private void UpdateQuickSwitcherResults()
    {
        string query = QuickSwitcherQuery.Trim();
        QuickSwitcherResults.Clear();

        IEnumerable<GameItemViewModel> matches = string.IsNullOrEmpty(query)
            ? _allGames.Take(12)
            : _allGames
                .Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            g.AppIdBadge.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(12);

        foreach (var game in matches)
        {
            QuickSwitcherResults.Add(new QuickSwitcherItem(
                AppId: game.AppId,
                Title: game.Name,
                Subtitle: $"AppID {game.AppId} · {(game.IsInstalled ? "Installed" : game.PlaytimeText)}",
                IsManualEntry: false,
                IsIdling: game.IsIdling));
        }

        if (uint.TryParse(query, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsedAppId) &&
            parsedAppId > 0 &&
            QuickSwitcherResults.All(r => r.AppId != parsedAppId))
        {
            QuickSwitcherResults.Insert(0, new QuickSwitcherItem(
                AppId: parsedAppId,
                Title: $"Load AppID {parsedAppId}",
                Subtitle: "Open game directly by Steam AppID",
                IsManualEntry: true,
                IsIdling: _idlerCoordinator.IsIdling(parsedAppId)));
        }

        SelectedQuickSwitcherIndex = QuickSwitcherResults.Count > 0 ? 0 : -1;
    }

    private void OnIdlerSessionsChanged(object? sender, EventArgs e)
    {
        _dispatchToUi(SyncIdlerSessions);
    }

    private void SyncIdlerSessions()
    {
        var active = _idlerCoordinator.GetActiveSessions();
        ActiveIdlerSessions.Clear();
        DateTimeOffset now = _timeProvider.UtcNow;

        foreach (var session in active)
        {
            var vm = new IdlerSessionViewModel(session, (id, dur) => _idlerCoordinator.UpdateAutoStopTimer(id, dur))
            {
                HeaderImagePath = _allGames.FirstOrDefault(g => g.AppId == session.AppId)?.HeaderImagePath,
            };
            vm.UpdateTimers(now);
            ActiveIdlerSessions.Add(vm);
            _ = LoadSessionHeaderAsync(vm);
        }

        ActiveIdlerCount = ActiveIdlerSessions.Count;
        IsSelectedGameIdling = SelectedGameAppId > 0 && _idlerCoordinator.IsIdling(SelectedGameAppId);

        foreach (var game in _allGames)
        {
            bool idling = _idlerCoordinator.IsIdling(game.AppId);
            game.IsIdling = idling;
            if (idling)
            {
                var activeVm = ActiveIdlerSessions.FirstOrDefault(s => s.AppId == game.AppId);
                if (activeVm is not null)
                {
                    game.IdleElapsedText = activeVm.ElapsedText;
                }
            }
            else
            {
                game.IdleElapsedText = "00:00:00";
            }
        }

        if (LibraryFilter == LibraryFilterKind.Idling)
        {
            ApplyLibraryFilter();
        }

        TrayStatusChanged?.Invoke(this, (ActiveIdlerCount, IsSteamConnected));
    }

    private async Task LoadSessionHeaderAsync(IdlerSessionViewModel sessionVm)
    {
        if (!string.IsNullOrWhiteSpace(sessionVm.HeaderImagePath))
        {
            return;
        }
        try
        {
            string? path = await _artworkCache.GetGameHeaderPathAsync(sessionVm.AppId, _steamInstallPath).ConfigureAwait(false);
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

    private void LoadLibraryHeadersAsync()
    {
        _headerLoadCts?.Cancel();
        _headerLoadCts?.Dispose();
        _headerLoadCts = new CancellationTokenSource();
        var ct = _headerLoadCts.Token;
        var items = _allGames.Take(120).ToList();

        _ = Task.Run(async () =>
        {
            using var gate = new SemaphoreSlim(4, 4);
            await Task.WhenAll(items.Select(async game =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }
                await gate.WaitAsync(ct).ConfigureAwait(false);
                try
                {
                    string? path = await _artworkCache.GetGameHeaderPathAsync(game.AppId, _steamInstallPath, ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        _dispatchToUi(() => game.HeaderImagePath = path);
                    }
                }
                catch
                {
                    // Ignore missing artwork on offline/private apps.
                }
                finally
                {
                    gate.Release();
                }
            })).ConfigureAwait(false);
        }, ct);
    }

    private async Task LoadSelectedGameMediaAsync(GameStatsSnapshot snapshot)
    {
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
        _iconLoadCts = new CancellationTokenSource();
        var ct = _iconLoadCts.Token;

        try
        {
            string? headerPath = await _artworkCache.GetGameHeaderPathAsync(snapshot.AppId, _steamInstallPath, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(headerPath))
            {
                _dispatchToUi(() => SelectedGameHeaderPath = headerPath);
            }
        }
        catch
        {
            // Ignore header failure.
        }

        var rows = _allAchievements.ToList();
        using var gate = new SemaphoreSlim(6, 6);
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
        return ver is not null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v0.1.0";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _idlerCoordinator.SessionsChanged -= OnIdlerSessionsChanged;
        _gameLoadCts?.Cancel();
        _gameLoadCts?.Dispose();
        _headerLoadCts?.Cancel();
        _headerLoadCts?.Dispose();
        _iconLoadCts?.Cancel();
        _iconLoadCts?.Dispose();
    }
}
