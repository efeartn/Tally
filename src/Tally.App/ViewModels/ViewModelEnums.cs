namespace Tally.App.ViewModels;

public enum AppSection
{
    Library,
    Achievements,
    Idler,
}

public enum LibraryFilterKind
{
    All,
    Installed,
    Known,
    Idling,
}

public enum AchievementFilterKind
{
    All,
    Locked,
    Unlocked,
    Hidden,
}

public enum ManagerSubTabKind
{
    Achievements,
    Stats,
}
