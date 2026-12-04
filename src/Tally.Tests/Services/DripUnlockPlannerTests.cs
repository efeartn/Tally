using Tally.Core.Models;
using Tally.Core.Services;
using Xunit;

namespace Tally.Tests.Services;

public sealed class DripUnlockPlannerTests
{
    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 5)]
    [InlineData(20, 10)]
    [InlineData(1, 3601)]
    public void ValidateConfig_RejectsOutOfRangeDelays(int min, int max)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DripUnlockPlanner.ValidateConfig(new DripUnlockConfig(min, max, ShuffleOrder: false)));
    }

    [Fact]
    public void BuildQueue_DeduplicatesPreservesOrder_AndShufflesWhenRequested()
    {
        string[] input = ["A", "B", "A", "C", "D", "", "E"];

        var ordered = DripUnlockPlanner.BuildQueue(input, shuffleOrder: false);
        Assert.Equal(["A", "B", "C", "D", "E"], ordered);

        var shuffled = DripUnlockPlanner.BuildQueue(input, shuffleOrder: true, new Random(12345));
        Assert.Equal(5, shuffled.Count);
        Assert.Equal(ordered.OrderBy(x => x), shuffled.OrderBy(x => x));
        Assert.NotEqual(ordered, shuffled);
    }

    [Fact]
    public void NextDelaySeconds_ReturnsFixedOrBoundedRandomDelay()
    {
        var fixedCfg = new DripUnlockConfig(15, 15, ShuffleOrder: false);
        Assert.Equal(15, DripUnlockPlanner.NextDelaySeconds(fixedCfg));

        var rangedCfg = new DripUnlockConfig(5, 12, ShuffleOrder: true);
        var rng = new Random(42);
        for (int i = 0; i < 50; i++)
        {
            int delay = DripUnlockPlanner.NextDelaySeconds(rangedCfg, rng);
            Assert.InRange(delay, 5, 12);
        }
    }

    [Fact]
    public void AchievementSessionEditor_ApplySingleAchievementCommit_PreservesOtherPendingEdits()
    {
        var snapshot = new GameStatsSnapshot(
            AppId: 620,
            GameName: "Portal 2",
            Language: "english",
            SchemaLoadedFromFile: true,
            Achievements:
            [
                new AchievementState("A1", "One", "Desc", false, null, null, false, false, null),
                new AchievementState("A2", "Two", "Desc", false, null, null, false, false, null),
            ],
            Stats:
            [
                new StatState("S1", "Jumps", StatKind.Integer, 0, 1000, 0, 0, false, false, 0, false, 10, null),
            ]);

        var editor = new AchievementSessionEditor();
        editor.LoadSnapshot(snapshot);
        editor.SetAchievement("A1", true);
        editor.SetAchievement("A2", true);
        editor.SetIntStat("S1", 25);

        var committedAt = new DateTimeOffset(2026, 12, 4, 18, 0, 0, TimeSpan.Zero);
        var updated = editor.ApplySingleAchievementCommit("A1", true, committedAt);

        Assert.NotNull(updated);
        Assert.True(updated!.IsAchieved);
        Assert.False(editor.IsAchievementPending("A1"));
        Assert.True(editor.IsAchievementPending("A2"));
        Assert.True(editor.PendingIntStats.ContainsKey("S1"));
        Assert.True(editor.Snapshot!.Achievements.First(a => a.Id == "A1").IsAchieved);
        Assert.False(editor.Snapshot!.Achievements.First(a => a.Id == "A2").IsAchieved);
    }
}
