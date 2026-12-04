namespace Tally.Core.Services;

public sealed record DripUnlockConfig(
    int MinDelaySeconds,
    int MaxDelaySeconds,
    bool ShuffleOrder);

/// <summary>
/// Validates configuration and builds randomized/sequential queues for gradual achievement unlocking.
/// </summary>
public static class DripUnlockPlanner
{
    public const int MinAllowedSeconds = 1;
    public const int MaxAllowedSeconds = 3600;

    public static void ValidateConfig(DripUnlockConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (config.MinDelaySeconds < MinAllowedSeconds || config.MinDelaySeconds > MaxAllowedSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(config),
                $"Minimum delay must be between {MinAllowedSeconds} and {MaxAllowedSeconds} seconds.");
        }

        if (config.MaxDelaySeconds < config.MinDelaySeconds || config.MaxDelaySeconds > MaxAllowedSeconds)
        {
            throw new ArgumentOutOfRangeException(
                nameof(config),
                $"Maximum delay must be between minimum delay ({config.MinDelaySeconds}s) and {MaxAllowedSeconds} seconds.");
        }
    }

    public static IReadOnlyList<string> BuildQueue(
        IEnumerable<string> achievementIds,
        bool shuffleOrder,
        Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(achievementIds);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new List<string>();
        foreach (string id in achievementIds)
        {
            if (!string.IsNullOrWhiteSpace(id) && seen.Add(id))
            {
                queue.Add(id);
            }
        }

        if (shuffleOrder && queue.Count > 1)
        {
            var rng = random ?? Random.Shared;
            for (int i = queue.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (queue[i], queue[j]) = (queue[j], queue[i]);
            }
        }

        return queue;
    }

    public static int NextDelaySeconds(DripUnlockConfig config, Random? random = null)
    {
        ValidateConfig(config);
        if (config.MinDelaySeconds == config.MaxDelaySeconds)
        {
            return config.MinDelaySeconds;
        }

        var rng = random ?? Random.Shared;
        return rng.Next(config.MinDelaySeconds, config.MaxDelaySeconds + 1);
    }
}
