using Tally.Core.Models;

namespace Tally.Core.Services;

public sealed record StatEditResult(bool Accepted, bool IsDirty, string? ValidationError);

/// <summary>
/// Tracks staged achievement and numeric stat edits in memory until explicitly committed or discarded.
/// </summary>
public sealed class AchievementSessionEditor
{
    private const float FloatEqualityEpsilon = 1e-5f;

    private readonly Dictionary<string, AchievementState> _originalAchievements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StatState> _originalStats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _pendingAchievements = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _pendingIntStats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _pendingFloatStats = new(StringComparer.Ordinal);

    public GameStatsSnapshot? Snapshot { get; private set; }

    public IReadOnlyDictionary<string, bool> PendingAchievements => _pendingAchievements;
    public IReadOnlyDictionary<string, int> PendingIntStats => _pendingIntStats;
    public IReadOnlyDictionary<string, float> PendingFloatStats => _pendingFloatStats;

    public int PendingAchievementCount => _pendingAchievements.Count;
    public int PendingUnlockCount => _pendingAchievements.Count(kv => kv.Value);
    public int PendingLockCount => _pendingAchievements.Count(kv => !kv.Value);
    public int PendingStatCount => _pendingIntStats.Count + _pendingFloatStats.Count;
    public int TotalPendingCount => PendingAchievementCount + PendingStatCount;
    public bool HasPendingChanges => TotalPendingCount > 0;

    public void LoadSnapshot(GameStatsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Snapshot = snapshot;

        _originalAchievements.Clear();
        _originalStats.Clear();
        _pendingAchievements.Clear();
        _pendingIntStats.Clear();
        _pendingFloatStats.Clear();

        foreach (var achievement in snapshot.Achievements)
        {
            _originalAchievements[achievement.Id] = achievement;
        }

        foreach (var stat in snapshot.Stats)
        {
            _originalStats[stat.Id] = stat;
        }
    }

    public bool GetEffectiveAchievementState(string id)
    {
        if (_pendingAchievements.TryGetValue(id, out bool pending))
        {
            return pending;
        }
        return _originalAchievements.TryGetValue(id, out var orig) && orig.IsAchieved;
    }

    public bool IsAchievementPending(string id) => _pendingAchievements.ContainsKey(id);

    public bool SetAchievement(string id, bool unlock)
    {
        if (!_originalAchievements.TryGetValue(id, out var orig) || orig.IsProtected)
        {
            return false;
        }

        if (orig.IsAchieved == unlock)
        {
            _pendingAchievements.Remove(id);
        }
        else
        {
            _pendingAchievements[id] = unlock;
        }

        return true;
    }

    public int UnlockAll()
    {
        int changed = 0;
        foreach (var achievement in _originalAchievements.Values)
        {
            if (achievement.IsProtected)
            {
                continue;
            }
            bool current = GetEffectiveAchievementState(achievement.Id);
            if (!current && SetAchievement(achievement.Id, true))
            {
                changed++;
            }
        }
        return changed;
    }

    public int LockAll()
    {
        int changed = 0;
        foreach (var achievement in _originalAchievements.Values)
        {
            if (achievement.IsProtected)
            {
                continue;
            }
            bool current = GetEffectiveAchievementState(achievement.Id);
            if (current && SetAchievement(achievement.Id, false))
            {
                changed++;
            }
        }
        return changed;
    }

    public StatEditResult SetIntStat(string id, int value)
    {
        if (!_originalStats.TryGetValue(id, out var stat) || stat.Kind != StatKind.Integer)
        {
            return new StatEditResult(false, false, "Integer stat not found.");
        }

        if (stat.IsProtected)
        {
            return new StatEditResult(false, _pendingIntStats.ContainsKey(id), "Stat is protected by server rules.");
        }

        if (stat.MinValue <= stat.MaxValue && (value < stat.MinValue || value > stat.MaxValue))
        {
            return new StatEditResult(false, _pendingIntStats.ContainsKey(id), $"Value must be between {stat.MinValue:0} and {stat.MaxValue:0}.");
        }

        int origVal = stat.IntValue ?? (int)stat.DefaultValue;
        if (stat.IncrementOnly && value < origVal)
        {
            return new StatEditResult(false, _pendingIntStats.ContainsKey(id), $"Increment-only stat cannot be lower than {origVal}.");
        }

        if (value == origVal)
        {
            _pendingIntStats.Remove(id);
            return new StatEditResult(true, false, null);
        }

        _pendingIntStats[id] = value;
        return new StatEditResult(true, true, null);
    }

    public StatEditResult SetFloatStat(string id, float value)
    {
        if (!_originalStats.TryGetValue(id, out var stat) || stat.Kind == StatKind.Integer)
        {
            return new StatEditResult(false, false, "Float stat not found.");
        }

        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            return new StatEditResult(false, _pendingFloatStats.ContainsKey(id), "Value must be a finite number.");
        }

        if (stat.IsProtected)
        {
            return new StatEditResult(false, _pendingFloatStats.ContainsKey(id), "Stat is protected by server rules.");
        }

        if (stat.MinValue <= stat.MaxValue && (value < stat.MinValue || value > stat.MaxValue))
        {
            return new StatEditResult(false, _pendingFloatStats.ContainsKey(id), $"Value must be between {stat.MinValue:G} and {stat.MaxValue:G}.");
        }

        float origVal = stat.FloatValue ?? (float)stat.DefaultValue;
        if (stat.IncrementOnly && value + FloatEqualityEpsilon < origVal)
        {
            return new StatEditResult(false, _pendingFloatStats.ContainsKey(id), $"Increment-only stat cannot be lower than {origVal:G}.");
        }

        if (Math.Abs(value - origVal) <= FloatEqualityEpsilon)
        {
            _pendingFloatStats.Remove(id);
            return new StatEditResult(true, false, null);
        }

        _pendingFloatStats[id] = value;
        return new StatEditResult(true, true, null);
    }

    public void ClearStatPending(string id)
    {
        _pendingIntStats.Remove(id);
        _pendingFloatStats.Remove(id);
    }

    public void DiscardChanges()
    {
        _pendingAchievements.Clear();
        _pendingIntStats.Clear();
        _pendingFloatStats.Clear();
    }

    public StatsCommitPayload BuildCommitPayload()
    {
        var ach = _pendingAchievements
            .Select(kv => new AchievementMutation(kv.Key, kv.Value))
            .ToList();
        var ints = _pendingIntStats
            .Select(kv => new IntStatMutation(kv.Key, kv.Value))
            .ToList();
        var floats = _pendingFloatStats
            .Select(kv => new FloatStatMutation(kv.Key, kv.Value))
            .ToList();

        return new StatsCommitPayload(ach, ints, floats);
    }

    public GameStatsSnapshot ApplyCommittedState(DateTimeOffset committedAtUtc)
    {
        if (Snapshot is null)
        {
            throw new InvalidOperationException("No snapshot is currently loaded.");
        }

        var updatedAchievements = new List<AchievementState>(Snapshot.Achievements.Count);
        foreach (var orig in Snapshot.Achievements)
        {
            if (_pendingAchievements.TryGetValue(orig.Id, out bool unlocked))
            {
                var updated = orig with
                {
                    IsAchieved = unlocked,
                    UnlockTimeUtc = unlocked ? committedAtUtc : null,
                };
                updatedAchievements.Add(updated);
                _originalAchievements[orig.Id] = updated;
            }
            else
            {
                updatedAchievements.Add(orig);
            }
        }

        var updatedStats = new List<StatState>(Snapshot.Stats.Count);
        foreach (var orig in Snapshot.Stats)
        {
            if (orig.Kind == StatKind.Integer && _pendingIntStats.TryGetValue(orig.Id, out int intVal))
            {
                var updated = orig with { IntValue = intVal };
                updatedStats.Add(updated);
                _originalStats[orig.Id] = updated;
            }
            else if (orig.Kind != StatKind.Integer && _pendingFloatStats.TryGetValue(orig.Id, out float floatVal))
            {
                var updated = orig with { FloatValue = floatVal };
                updatedStats.Add(updated);
                _originalStats[orig.Id] = updated;
            }
            else
            {
                updatedStats.Add(orig);
            }
        }

        var committedSnapshot = Snapshot with
        {
            Achievements = updatedAchievements,
            Stats = updatedStats,
        };
        Snapshot = committedSnapshot;
        DiscardChanges();
        return committedSnapshot;
    }

    /// <summary>
    /// Applies a single achievement commit (used by gradual drip unlocking) without discarding
    /// any unrelated pending achievement or stat edits staged in the editor.
    /// </summary>
    public AchievementState? ApplySingleAchievementCommit(string id, bool unlocked, DateTimeOffset committedAtUtc)
    {
        if (Snapshot is null)
        {
            throw new InvalidOperationException("No snapshot is currently loaded.");
        }

        if (!_originalAchievements.TryGetValue(id, out var orig))
        {
            return null;
        }

        var updated = orig with
        {
            IsAchieved = unlocked,
            UnlockTimeUtc = unlocked ? committedAtUtc : null,
        };

        _originalAchievements[id] = updated;
        _pendingAchievements.Remove(id);

        var updatedAchievements = new List<AchievementState>(Snapshot.Achievements.Count);
        foreach (var existing in Snapshot.Achievements)
        {
            updatedAchievements.Add(string.Equals(existing.Id, id, StringComparison.Ordinal) ? updated : existing);
        }

        Snapshot = Snapshot with { Achievements = updatedAchievements };
        return updated;
    }
}
