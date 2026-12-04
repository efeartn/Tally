using Tally.Core.Models;
using Tally.Core.Services;
using Xunit;

namespace Tally.Tests.Services;

public sealed class AchievementBackupServiceTests
{
    private static GameStatsSnapshot CreateSnapshot(uint appId = 440) => new(
        AppId: appId,
        GameName: "Team Fortress 2: Special / Edition?",
        Language: "english",
        SchemaLoadedFromFile: true,
        Achievements:
        [
            new AchievementState("ACH_1", "First Blood", "Desc", false, null, null, false, false, null),
            new AchievementState("ACH_2", "Veteran", "Desc", false, null, null, false, true, DateTimeOffset.UnixEpoch),
            new AchievementState("ACH_PROT", "Protected", "Desc", false, null, null, true, false, null),
        ],
        Stats:
        [
            new StatState("KILLS", "Kills", StatKind.Integer, 0, 1000, 0, 0, IncrementOnly: true, SetByTrustedGameServer: false, Permission: 0, IsProtected: false, IntValue: 40, FloatValue: null),
            new StatState("RATIO", "Ratio", StatKind.Float, 0f, 100f, 0f, 0f, IncrementOnly: false, SetByTrustedGameServer: false, Permission: 0, IsProtected: false, IntValue: null, FloatValue: 1.5f),
            new StatState("SERVER_RANK", "Rank", StatKind.Integer, 0, 100, 0, 0, IncrementOnly: false, SetByTrustedGameServer: true, Permission: 2, IsProtected: true, IntValue: 5, FloatValue: null),
        ]);

    [Fact]
    public void CreateSerializeDeserialize_RoundTripsCleanly()
    {
        var now = new DateTimeOffset(2026, 12, 4, 15, 30, 0, TimeSpan.Zero);
        var backup = AchievementBackupService.CreateBackup(CreateSnapshot(), now);
        string json = AchievementBackupService.Serialize(backup);
        var restored = AchievementBackupService.Deserialize(json);

        Assert.Equal(AchievementBackupService.CurrentSchemaVersion, restored.SchemaVersion);
        Assert.Equal(440u, restored.AppId);
        Assert.Equal(3, restored.Achievements.Count);
        Assert.Equal(3, restored.Stats.Count);
        Assert.True(restored.Achievements.First(a => a.Id == "ACH_2").IsAchieved);
        Assert.Equal(40, restored.Stats.First(s => s.Id == "KILLS").IntValue);
        Assert.Equal(1.5f, restored.Stats.First(s => s.Id == "RATIO").FloatValue);
    }

    [Fact]
    public void Deserialize_RejectsEmptyCorruptOrUnsupportedSchema()
    {
        Assert.Throws<InvalidDataException>(() => AchievementBackupService.Deserialize(""));
        Assert.Throws<InvalidDataException>(() => AchievementBackupService.Deserialize("{ bad json"));
        Assert.Throws<InvalidDataException>(() => AchievementBackupService.Deserialize("{\"schemaVersion\":99,\"appId\":440,\"achievements\":[],\"stats\":[]}"));
        Assert.Throws<InvalidDataException>(() => AchievementBackupService.Deserialize("{\"schemaVersion\":1,\"appId\":0,\"achievements\":[],\"stats\":[]}"));
    }

    [Fact]
    public void StageBackupIntoEditor_EnforcesAppIdProtectedAndStatConstraints()
    {
        var targetEditor = new AchievementSessionEditor();
        targetEditor.LoadSnapshot(CreateSnapshot(440));

        var wrongAppBackup = new GameStatsBackup(1, 620, "Portal 2", DateTimeOffset.UtcNow, [], []);
        Assert.Throws<InvalidOperationException>(() =>
            AchievementBackupService.StageBackupIntoEditor(wrongAppBackup, targetEditor));

        var incomingBackup = new GameStatsBackup(
            SchemaVersion: 1,
            AppId: 440,
            GameName: "Team Fortress 2",
            ExportedAtUtc: DateTimeOffset.UtcNow,
            Achievements:
            [
                new AchievementBackupEntry("ACH_1", true, null),
                new AchievementBackupEntry("ACH_2", false, null),
                new AchievementBackupEntry("ACH_PROT", true, null),
                new AchievementBackupEntry("ACH_MISSING", true, null),
            ],
            Stats:
            [
                new StatBackupEntry("KILLS", StatKind.Integer, 120, null),
                new StatBackupEntry("RATIO", StatKind.Float, null, 3.25f),
                new StatBackupEntry("SERVER_RANK", StatKind.Integer, 99, null),
                new StatBackupEntry("NO_SUCH_STAT", StatKind.Integer, 1, null),
            ]);

        var summary = AchievementBackupService.StageBackupIntoEditor(incomingBackup, targetEditor);
        Assert.Equal(2, summary.StagedAchievements);
        Assert.Equal(2, summary.StagedStats);
        Assert.Equal(2, summary.SkippedProtectedOrInvalid);
        Assert.Equal(2, summary.UnmatchedEntries);

        Assert.True(targetEditor.GetEffectiveAchievementState("ACH_1"));
        Assert.False(targetEditor.GetEffectiveAchievementState("ACH_2"));
        Assert.False(targetEditor.GetEffectiveAchievementState("ACH_PROT"));
        Assert.Equal(120, targetEditor.PendingIntStats["KILLS"]);
        Assert.Equal(3.25f, targetEditor.PendingFloatStats["RATIO"]);
    }

    [Fact]
    public void BuildSuggestedFileName_SanitizesInvalidCharacters()
    {
        var now = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        string fileName = AchievementBackupService.BuildSuggestedFileName(440, "Team: Fortress? <2>", now);

        Assert.DoesNotContain(':', fileName);
        Assert.DoesNotContain('?', fileName);
        Assert.DoesNotContain('<', fileName);
        Assert.StartsWith("Tally_440_Team_Fortress_2_", fileName);
        Assert.EndsWith(".json", fileName);
    }
}
