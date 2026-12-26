using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tally.Core.Models;

namespace Tally.App.ViewModels;

public sealed partial class GameItemViewModel : ObservableObject
{
    public GameItemViewModel(SteamGame model)
    {
        Model = model;
        AppId = model.AppId;
        _name = model.Name;
        IsInstalled = model.IsInstalled;
        InstallPath = model.InstallPath;
        HasLocalSchema = model.HasLocalSchema;
        _appType = model.AppType;
        _isOwned = model.IsOwned;
        _headerImageAsset = model.HeaderImageAsset;
        _capsuleImageAsset = model.CapsuleImageAsset;
        PlaytimeText = FormatPlaytime(model.PlaytimeMinutes, model.LastPlayedUtc is not null);
        PlaytimeTooltip = model.PlaytimeMinutes <= 0 && model.LastPlayedUtc is not null
            ? "Steam has a LastPlayed date for this title, but playtime is not cached locally in localconfig.vdf."
            : model.PlaytimeMinutes <= 0
                ? "0 minutes recorded locally"
                : $"{model.PlaytimeMinutes.ToString("N0", CultureInfo.InvariantCulture)} minutes ({PlaytimeText}) recorded locally";
        LastPlayedText = model.LastPlayedUtc is { } dt
            ? dt.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
            : "Never played";
    }

    public SteamGame Model { get; private set; }
    public uint AppId { get; }
    public bool IsInstalled { get; }
    public string? InstallPath { get; }
    public bool CanOpenInstallFolder => IsInstalled && !string.IsNullOrWhiteSpace(InstallPath);
    public bool HasLocalSchema { get; }
    public string PlaytimeText { get; }
    public string PlaytimeTooltip { get; }
    public string LastPlayedText { get; }
    public string AppIdBadge => AppId.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStandardGame))]
    [NotifyPropertyChangedFor(nameof(TypeBadge))]
    private string _appType;

    [ObservableProperty]
    private bool _isOwned;

    [ObservableProperty]
    private string? _headerImageAsset;

    [ObservableProperty]
    private string? _capsuleImageAsset;

    [ObservableProperty]
    private string? _headerImagePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdleToggleMenuHeader))]
    private bool _isIdling;

    [ObservableProperty]
    private string _idleElapsedText = "00:00:00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteGlyph))]
    [NotifyPropertyChangedFor(nameof(FavoriteMenuHeader))]
    private bool _isFavorite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HideMenuHeader))]
    private bool _isHidden;

    [ObservableProperty]
    private bool _isSelectedForIdle;

    public string FavoriteGlyph => IsFavorite ? "★" : "☆";
    public string FavoriteMenuHeader => IsFavorite ? "Unpin Favorite" : "Pin Favorite";
    public string HideMenuHeader => IsHidden ? "Unhide App" : "Hide App";
    public string IdleToggleMenuHeader => IsIdling ? "Stop Idling" : "Start Idling";

    public bool IsStandardGame =>
        string.IsNullOrWhiteSpace(AppType) ||
        string.Equals(AppType, "game", StringComparison.OrdinalIgnoreCase);

    public string? TypeBadge
    {
        get
        {
            if (IsStandardGame || string.IsNullOrWhiteSpace(AppType))
            {
                return null;
            }
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(AppType.ToLowerInvariant());
        }
    }

    public void UpdateFromModel(SteamGame updated)
    {
        Model = updated;
        Name = updated.Name;
        AppType = updated.AppType;
        IsOwned = updated.IsOwned;
        HeaderImageAsset = updated.HeaderImageAsset;
        CapsuleImageAsset = updated.CapsuleImageAsset;
    }

    public static string FormatPlaytime(int minutes, bool hasLastPlayed = false)
    {
        if (minutes <= 0)
        {
            return hasLastPlayed ? "—" : "0h";
        }
        if (minutes < 60)
        {
            return $"{minutes}m";
        }
        double hours = Math.Round(minutes / 60.0, 1, MidpointRounding.AwayFromZero);
        return hours >= 100
            ? string.Create(CultureInfo.InvariantCulture, $"{hours:0}h")
            : string.Create(CultureInfo.InvariantCulture, $"{hours:0.0}h");
    }
}

public sealed class IdlerPresetViewModel
{
    public IdlerPresetViewModel(string name, IReadOnlyList<uint> appIds, int autoStopMinutes = 0)
    {
        Name = name;
        AppIds = appIds;
        AutoStopMinutes = autoStopMinutes;
    }

    public string Name { get; }
    public IReadOnlyList<uint> AppIds { get; }
    public int AutoStopMinutes { get; }

    public string Subtitle
    {
        get
        {
            string countPart = AppIds.Count == 1 ? "1 game" : $"{AppIds.Count} games";
            return AutoStopMinutes > 0 ? $"{countPart} · {AutoStopMinutes}m" : countPart;
        }
    }
}

/// <summary>
/// A fixed-column row slice of games enabling native VirtualizingStackPanel virtualization for the Cover Grid.
/// </summary>
public sealed record GameRowGroup(IReadOnlyList<GameItemViewModel> Items);

public sealed partial class AchievementItemViewModel : ObservableObject
{
    private readonly Action<AchievementItemViewModel> _onUserToggled;
    private readonly Action<AchievementItemViewModel>? _onBatchSelectionChanged;
    private bool _suppressCallbacks;

    public AchievementItemViewModel(
        AchievementState state,
        Action<AchievementItemViewModel> onUserToggled,
        Action<AchievementItemViewModel>? onBatchSelectionChanged = null)
    {
        Id = state.Id;
        OriginalTitle = state.DisplayName;
        OriginalDescription = state.Description;
        IsHidden = state.IsHidden;
        IconUnlockedName = state.IconUnlocked;
        IconLockedName = state.IconLocked;
        IsProtected = state.IsProtected;
        OriginalIsAchieved = state.IsAchieved;
        UnlockTimeText = state.UnlockTimeUtc is { } dt
            ? $"Unlocked {dt.ToLocalTime():yyyy-MM-dd HH:mm}"
            : null;

        _onUserToggled = onUserToggled;
        _onBatchSelectionChanged = onBatchSelectionChanged;
        _isAchieved = state.IsAchieved;
    }

    public string Id { get; }
    public string OriginalTitle { get; }
    public string OriginalDescription { get; }
    public bool IsHidden { get; }
    public string? IconUnlockedName { get; }
    public string? IconLockedName { get; }
    public bool IsProtected { get; }
    public bool IsEditable => !IsProtected;
    public bool OriginalIsAchieved { get; private set; }
    public string? UnlockTimeText { get; private set; }

    [ObservableProperty]
    private bool _isSelectedForBatch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    [NotifyPropertyChangedFor(nameof(DisplayDescription))]
    [NotifyPropertyChangedFor(nameof(CurrentIconPath))]
    [NotifyPropertyChangedFor(nameof(PendingActionBadge))]
    private bool _isAchieved;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PendingActionBadge))]
    private bool _isDirty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    [NotifyPropertyChangedFor(nameof(DisplayDescription))]
    private bool _revealHidden;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentIconPath))]
    private string? _iconUnlockedPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentIconPath))]
    private string? _iconLockedPath;

    private bool ShouldMaskHidden => IsHidden && !OriginalIsAchieved && !IsAchieved && !RevealHidden;

    public string DisplayTitle => ShouldMaskHidden ? "Hidden Achievement" : OriginalTitle;

    public string DisplayDescription => ShouldMaskHidden
        ? "Enable 'Reveal Hidden' to inspect hidden achievement details."
        : string.IsNullOrWhiteSpace(OriginalDescription) ? "No description provided." : OriginalDescription;

    public string? CurrentIconPath => IsAchieved
        ? (IconUnlockedPath ?? IconLockedPath)
        : (IconLockedPath ?? IconUnlockedPath);

    public string? PendingActionBadge => !IsDirty
        ? null
        : IsAchieved ? "Pending Unlock" : "Pending Lock";

    partial void OnIsAchievedChanged(bool value)
    {
        if (!_suppressCallbacks)
        {
            _onUserToggled(this);
        }
    }

    partial void OnIsSelectedForBatchChanged(bool value)
    {
        if (value && IsProtected)
        {
            _suppressCallbacks = true;
            try
            {
                IsSelectedForBatch = false;
            }
            finally
            {
                _suppressCallbacks = false;
            }
            return;
        }

        if (!_suppressCallbacks)
        {
            _onBatchSelectionChanged?.Invoke(this);
        }
    }

    public void SyncFromEditor(bool achieved, bool isDirty, DateTimeOffset? unlockTimeUtc = null, bool updateOriginal = false)
    {
        _suppressCallbacks = true;
        try
        {
            if (updateOriginal)
            {
                OriginalIsAchieved = achieved;
                UnlockTimeText = unlockTimeUtc is { } dt
                    ? $"Unlocked {dt.ToLocalTime():yyyy-MM-dd HH:mm}"
                    : null;
                OnPropertyChanged(nameof(OriginalIsAchieved));
                OnPropertyChanged(nameof(UnlockTimeText));
            }
            IsAchieved = achieved;
            IsDirty = isDirty;
        }
        finally
        {
            _suppressCallbacks = false;
        }
    }
}

public sealed partial class StatItemViewModel : ObservableObject
{
    private readonly Action<StatItemViewModel> _onValueEdited;
    private bool _suppressCallbacks;

    public StatItemViewModel(StatState state, Action<StatItemViewModel> onValueEdited)
    {
        Id = state.Id;
        DisplayName = state.DisplayName;
        Kind = state.Kind;
        IsProtected = state.IsProtected;
        IncrementOnly = state.IncrementOnly;
        OriginalValueText = FormatOriginal(state);
        ConstraintsText = BuildConstraintsText(state);
        _editValueText = OriginalValueText;
        _onValueEdited = onValueEdited;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public StatKind Kind { get; }
    public bool IsProtected { get; }
    public bool IsEditable => !IsProtected;
    public bool IncrementOnly { get; }
    public string OriginalValueText { get; private set; }
    public string ConstraintsText { get; }
    public string KindLabel => Kind switch
    {
        StatKind.Integer => "INT",
        StatKind.Float => "FLOAT",
        StatKind.AverageRate => "AVGRATE",
        _ => "STAT",
    };

    [ObservableProperty]
    private string _editValueText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRevert))]
    private bool _isDirty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRevert))]
    private string? _validationError;

    public bool CanRevert => IsDirty || !string.IsNullOrWhiteSpace(ValidationError);

    partial void OnEditValueTextChanged(string value)
    {
        if (!_suppressCallbacks)
        {
            _onValueEdited(this);
        }
    }

    public void ResetToOriginal(StatState? updatedState = null)
    {
        _suppressCallbacks = true;
        try
        {
            if (updatedState is not null)
            {
                OriginalValueText = FormatOriginal(updatedState);
                OnPropertyChanged(nameof(OriginalValueText));
            }
            EditValueText = OriginalValueText;
            IsDirty = false;
            ValidationError = null;
        }
        finally
        {
            _suppressCallbacks = false;
        }
    }

    private static string FormatOriginal(StatState state) => state.Kind == StatKind.Integer
        ? (state.IntValue ?? (int)state.DefaultValue).ToString(CultureInfo.InvariantCulture)
        : (state.FloatValue ?? (float)state.DefaultValue).ToString("G", CultureInfo.InvariantCulture);

    private static string BuildConstraintsText(StatState state)
    {
        var parts = new List<string>();
        if (state.IncrementOnly)
        {
            parts.Add("Increment-only");
        }
        if (state.IsProtected)
        {
            parts.Add("Server-protected");
        }
        if (state.Kind == StatKind.Integer)
        {
            if (state.MinValue > int.MinValue && state.MaxValue < int.MaxValue && state.MinValue <= state.MaxValue)
            {
                parts.Add($"Range {state.MinValue:G}..{state.MaxValue:G}");
            }
        }
        else if (state.MinValue > float.MinValue / 2f && state.MaxValue < float.MaxValue / 2f && state.MinValue <= state.MaxValue)
        {
            parts.Add($"Range {state.MinValue:G}..{state.MaxValue:G}");
        }
        return parts.Count == 0 ? "Unrestricted" : string.Join(" · ", parts);
    }
}

public sealed partial class IdlerSessionViewModel : ObservableObject
{
    private readonly Action<uint, TimeSpan?>? _onUpdateAutoStop;
    private readonly Action<uint, TimeSpan>? _onExtendAutoStop;

    public IdlerSessionViewModel(
        IdlerSession session,
        Action<uint, TimeSpan?>? onUpdateAutoStop = null,
        Action<uint, TimeSpan>? onExtendAutoStop = null)
    {
        AppId = session.AppId;
        GameName = session.GameName;
        StartedAtUtc = session.StartedAtUtc;
        AutoStopAtUtc = session.AutoStopAtUtc;
        AutoStopAfter = session.AutoStopAfter;
        _onUpdateAutoStop = onUpdateAutoStop;
        _onExtendAutoStop = onExtendAutoStop;
    }

    public uint AppId { get; }
    public string GameName { get; }
    public DateTimeOffset StartedAtUtc { get; }
    public string AppIdBadge => AppId.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAutoStop))]
    private DateTimeOffset? _autoStopAtUtc;

    [ObservableProperty]
    private TimeSpan? _autoStopAfter;

    [ObservableProperty]
    private string _elapsedText = "00:00:00";

    [ObservableProperty]
    private string _remainingText = "Manual stop";

    [ObservableProperty]
    private string? _headerImagePath;

    public bool HasAutoStop => AutoStopAtUtc is not null;

    [RelayCommand]
    private void SetAutoStopMinutes(string minutesStr)
    {
        if (int.TryParse(minutesStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) && mins >= 0)
        {
            TimeSpan? duration = mins > 0 ? TimeSpan.FromMinutes(mins) : null;
            _onUpdateAutoStop?.Invoke(AppId, duration);
        }
    }

    [RelayCommand]
    private void ExtendAutoStopMinutes(string minutesStr)
    {
        if (int.TryParse(minutesStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mins) && mins > 0)
        {
            _onExtendAutoStop?.Invoke(AppId, TimeSpan.FromMinutes(mins));
        }
    }

    public void UpdateTimers(DateTimeOffset nowUtc)
    {
        TimeSpan elapsed = nowUtc - StartedAtUtc;
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }
        ElapsedText = FormatDuration(elapsed);

        if (AutoStopAtUtc is { } stopAt)
        {
            TimeSpan rem = stopAt - nowUtc;
            RemainingText = rem <= TimeSpan.Zero ? "Stopping..." : $"Stops in {FormatDuration(rem)}";
        }
        else
        {
            RemainingText = "No auto-stop";
        }
    }

    public static string FormatDuration(TimeSpan span)
    {
        int totalHours = (int)span.TotalHours;
        return $"{totalHours:00}:{span.Minutes:00}:{span.Seconds:00}";
    }
}

public sealed record QuickSwitcherItem(
    uint AppId,
    string Title,
    string Subtitle,
    bool IsManualEntry,
    bool IsIdling)
{
    public string IdleButtonText => IsIdling ? "Stop" : "Idle";
}
