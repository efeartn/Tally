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
    Installed,
    Idling,
    All,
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

public enum LibrarySortKind
{
    Default,
    Name,
    Playtime,
}
