using System.Text;
using System.Text.Json;
using Tally.Core.Models;

namespace Tally.Core.Services;

public sealed record AchievementBackupEntry(
    string Id,
    bool IsAchieved,
    DateTimeOffset? UnlockTimeUtc);

public sealed record StatBackupEntry(
    string Id,
    StatKind Kind,
    int? IntValue,
    float? FloatValue);

public sealed record GameStatsBackup(
    int SchemaVersion,
    uint AppId,
    string GameName,
    DateTimeOffset ExportedAtUtc,
    IReadOnlyList<AchievementBackupEntry> Achievements,
    IReadOnlyList<StatBackupEntry> Stats);

public sealed record BackupRestoreSummary(
    int StagedAchievements,
    int StagedStats,
    int SkippedProtectedOrInvalid,
    int UnmatchedEntries);

/// <summary>
/// Exports and stages per-game achievement and stat JSON snapshots for local backup and restore.
/// </summary>
public static class AchievementBackupService
{
    public const int CurrentSchemaVersion = 1;

    private static readonly HashSet<char> CrossPlatformInvalidFileNameChars =
    [
        .. Path.GetInvalidFileNameChars(),
        '<', '>', ':', '"', '/', '\\', '|', '?', '*',
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public static GameStatsBackup CreateBackup(GameStatsSnapshot snapshot, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var achievements = snapshot.Achievements
            .Select(a => new AchievementBackupEntry(a.Id, a.IsAchieved, a.UnlockTimeUtc))
            .ToList();

        var stats = snapshot.Stats
            .Select(s => new StatBackupEntry(
                s.Id,
                s.Kind,
                s.Kind == StatKind.Integer ? (s.IntValue ?? (int)s.DefaultValue) : null,
                s.Kind != StatKind.Integer ? (s.FloatValue ?? (float)s.DefaultValue) : null))
            .ToList();

        return new GameStatsBackup(
            SchemaVersion: CurrentSchemaVersion,
            AppId: snapshot.AppId,
            GameName: snapshot.GameName,
            ExportedAtUtc: nowUtc,
            Achievements: achievements,
            Stats: stats);
    }

    public static string Serialize(GameStatsBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        return JsonSerializer.Serialize(backup, JsonOptions);
    }

    public static GameStatsBackup Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Backup file is empty.");
        }

        GameStatsBackup? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<GameStatsBackup>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Backup file contains invalid JSON: {ex.Message}", ex);
        }

        if (parsed is null ||
            parsed.SchemaVersion != CurrentSchemaVersion ||
            parsed.AppId == 0 ||
            parsed.Achievements is null ||
            parsed.Stats is null)
        {
            throw new InvalidDataException("Backup file is not a supported Tally v1 game stats backup.");
        }

        return parsed;
    }

    public static BackupRestoreSummary StageBackupIntoEditor(
        GameStatsBackup backup,
        AchievementSessionEditor editor,
        bool requireMatchingAppId = true)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(editor);

        if (editor.Snapshot is null)
        {
            throw new InvalidOperationException("Load a game snapshot before restoring a backup.");
        }

        if (requireMatchingAppId && backup.AppId != editor.Snapshot.AppId)
        {
            throw new InvalidOperationException(
                $"Backup belongs to AppID {backup.AppId} ({backup.GameName}), not the active game (AppID {editor.Snapshot.AppId}).");
        }

        var achById = editor.Snapshot.Achievements.ToDictionary(a => a.Id, StringComparer.Ordinal);
        var statById = editor.Snapshot.Stats.ToDictionary(s => s.Id, StringComparer.Ordinal);

        int stagedAchievements = 0;
        int stagedStats = 0;
        int skipped = 0;
        int unmatched = 0;

        foreach (var entry in backup.Achievements)
        {
            if (string.IsNullOrWhiteSpace(entry.Id) || !achById.TryGetValue(entry.Id, out var origAch))
            {
                unmatched++;
                continue;
            }

            if (origAch.IsProtected)
            {
                skipped++;
                continue;
            }

            bool beforeEffective = editor.GetEffectiveAchievementState(entry.Id);
            if (!editor.SetAchievement(entry.Id, entry.IsAchieved))
            {
                skipped++;
                continue;
            }

            if (beforeEffective != entry.IsAchieved)
            {
                stagedAchievements++;
            }
        }

        foreach (var entry in backup.Stats)
        {
            if (string.IsNullOrWhiteSpace(entry.Id) || !statById.TryGetValue(entry.Id, out var origStat))
            {
                unmatched++;
                continue;
            }

            if (origStat.IsProtected)
            {
                skipped++;
                continue;
            }

            if (origStat.Kind == StatKind.Integer)
            {
                if (entry.IntValue is not { } targetInt)
                {
                    skipped++;
                    continue;
                }

                int beforeInt = editor.PendingIntStats.TryGetValue(entry.Id, out int pendingInt)
                    ? pendingInt
                    : (origStat.IntValue ?? (int)origStat.DefaultValue);

                var res = editor.SetIntStat(entry.Id, targetInt);
                if (!res.Accepted)
                {
                    skipped++;
                }
                else if (beforeInt != targetInt)
                {
                    stagedStats++;
                }
            }
            else
            {
                if (entry.FloatValue is not { } targetFloat)
                {
                    skipped++;
                    continue;
                }

                float beforeFloat = editor.PendingFloatStats.TryGetValue(entry.Id, out float pendingFloat)
                    ? pendingFloat
                    : (origStat.FloatValue ?? (float)origStat.DefaultValue);

                var res = editor.SetFloatStat(entry.Id, targetFloat);
                if (!res.Accepted)
                {
                    skipped++;
                }
                else if (Math.Abs(beforeFloat - targetFloat) > 1e-5f)
                {
                    stagedStats++;
                }
            }
        }

        return new BackupRestoreSummary(stagedAchievements, stagedStats, skipped, unmatched);
    }

    public static string BuildSuggestedFileName(uint appId, string gameName, DateTimeOffset nowUtc)
    {
        string dateStamp = nowUtc.ToLocalTime().ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(gameName))
        {
            return $"Tally_{appId}_{dateStamp}.json";
        }

        var sb = new StringBuilder(Math.Min(48, gameName.Length));
        bool prevUnderscore = false;

        foreach (char ch in gameName.Trim())
        {
            if (sb.Length >= 48)
            {
                break;
            }

            if (char.IsWhiteSpace(ch) || char.IsControl(ch) || CrossPlatformInvalidFileNameChars.Contains(ch))
            {
                if (!prevUnderscore && sb.Length > 0)
                {
                    sb.Append('_');
                    prevUnderscore = true;
                }
            }
            else
            {
                sb.Append(ch);
                prevUnderscore = ch == '_';
            }
        }

        string safeName = sb.ToString().Trim('_');
        return string.IsNullOrEmpty(safeName)
            ? $"Tally_{appId}_{dateStamp}.json"
            : $"Tally_{appId}_{safeName}_{dateStamp}.json";
    }
}
