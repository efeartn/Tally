using Tally.Core.Models;
using Tally.Core.Services;
using Xunit;

namespace Tally.Tests.Services;

public sealed class AchievementSessionEditorTests
{
    private static GameStatsSnapshot CreateSampleSnapshot() => new(
        AppId: 440,
        GameName: "Sample",
        Language: "english",
        SchemaLoadedFromFile: true,
        Achievements:
        [
            new AchievementState("A_LOCKED", "Locked One", "Desc", false, null, null, false, false, null),
            new AchievementState("A_UNLOCKED", "Unlocked One", "Desc", false, null, null, false, true, DateTimeOffset.UnixEpoch),
            new AchievementState("A_PROTECTED", "Protected", "Desc", true, null, null, true, false, null),
        ],
        Stats:
        [
            new StatState("S_INT", "Score", StatKind.Integer, 0, 100, 0, 0, IncrementOnly: true, SetByTrustedGameServer: false, Permission: 0, IsProtected: false, IntValue: 25, FloatValue: null),
            new StatState("S_FLT", "Rate", StatKind.Float, 0f, 10f, 0f, 0f, IncrementOnly: false, SetByTrustedGameServer: false, Permission: 0, IsProtected: false, IntValue: null, FloatValue: 2.5f),
            new StatState("S_PROT", "Trusted", StatKind.Integer, 0, 100, 0, 0, IncrementOnly: false, SetByTrustedGameServer: true, Permission: 2, IsProtected: true, IntValue: 1, FloatValue: null),
        ]);

    [Fact]
    public void ToggleAndRevert_TracksOnlyEffectiveDifferences()
    {
        var editor = new AchievementSessionEditor();
        editor.LoadSnapshot(CreateSampleSnapshot());

        Assert.False(editor.HasPendingChanges);
        Assert.True(editor.SetAchievement("A_LOCKED", true));
        Assert.True(editor.HasPendingChanges);
        Assert.Equal(1, editor.PendingUnlockCount);

        // Reverting back to original removes dirty entry
        Assert.True(editor.SetAchievement("A_LOCKED", false));
        Assert.False(editor.HasPendingChanges);

        // Protected achievements are skipped
        Assert.False(editor.SetAchievement("A_PROTECTED", true));
        Assert.False(editor.HasPendingChanges);
    }

    [Fact]
    public void UnlockAllLockAllDiscardAndCommit_RespectsProtectedItems()
    {
        var editor = new AchievementSessionEditor();
        editor.LoadSnapshot(CreateSampleSnapshot());

        int unlocked = editor.UnlockAll();
        Assert.Equal(1, unlocked);
        Assert.True(editor.GetEffectiveAchievementState("A_LOCKED"));
        Assert.False(editor.GetEffectiveAchievementState("A_PROTECTED"));

        editor.DiscardChanges();
        Assert.False(editor.HasPendingChanges);
        Assert.False(editor.GetEffectiveAchievementState("A_LOCKED"));

        int locked = editor.LockAll();
        Assert.Equal(1, locked);
        var payload = editor.BuildCommitPayload();
        Assert.Single(payload.Achievements);
        Assert.Equal("A_UNLOCKED", payload.Achievements[0].Id);
        Assert.False(payload.Achievements[0].Unlock);

        var committedAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var updated = editor.ApplyCommittedState(committedAt);
        Assert.False(editor.HasPendingChanges);
        Assert.False(updated.Achievements.First(a => a.Id == "A_UNLOCKED").IsAchieved);
    }

    [Fact]
    public void StatValidation_EnforcesBoundsIncrementOnlyAndProtectedRules()
    {
        var editor = new AchievementSessionEditor();
        editor.LoadSnapshot(CreateSampleSnapshot());

        // Out of range
        var tooHigh = editor.SetIntStat("S_INT", 150);
        Assert.False(tooHigh.Accepted);
        Assert.NotNull(tooHigh.ValidationError);

        // Increment-only violation
        var lowered = editor.SetIntStat("S_INT", 10);
        Assert.False(lowered.Accepted);
        Assert.NotNull(lowered.ValidationError);

        // Valid increment
        var ok = editor.SetIntStat("S_INT", 42);
        Assert.True(ok.Accepted);
        Assert.True(ok.IsDirty);

        // Protected stat rejected
        var prot = editor.SetIntStat("S_PROT", 99);
        Assert.False(prot.Accepted);

        // Valid float edit and revert
        var fltOk = editor.SetFloatStat("S_FLT", 4.5f);
        Assert.True(fltOk.Accepted);
        Assert.True(fltOk.IsDirty);

        var fltRevert = editor.SetFloatStat("S_FLT", 2.5f);
        Assert.True(fltRevert.Accepted);
        Assert.False(fltRevert.IsDirty);
    }
}
