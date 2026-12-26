namespace Tally.App.ViewModels;

public enum AppSection
{
    Library,
    Achievements,
    Idler,
}

public enum LibraryFilterKind
{
    Games,
    Favorites,
    Installed,
    Idling,
    All,
    Hidden,
}

public enum IdlerPickerFilterKind
{
    Games,
    Installed,
    Favorites,
    All,
}

public enum AchievementFilterKind
{
    All,
    Locked,
    Unlocked,
    Hidden,
    Pending,
}

public enum AchievementSortKind
{
    Default,
    LockedFirst,
    UnlockedFirst,
    Name,
}

public enum ManagerSubTabKind
{
    Achievements,
    Stats,
}

public enum LibrarySortKind
{
    Default,
    Name,
    Playtime,
}

public enum DripTargetKind
{
    SelectedBatch,
    PendingUnlocks,
    FilteredLocked,
    AllLocked,
}
