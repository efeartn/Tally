using System.Globalization;
using Tally.Core.Models;
using Tally.Core.Vdf;

namespace Tally.Core.Schema;

public sealed record ParsedGameStatsSchema(
    uint AppId,
    string? GameName,
    IReadOnlyList<AchievementDefinition> Achievements,
    IReadOnlyList<StatDefinition> Stats);

/// <summary>
/// Extracts localized achievement and stat metadata from Valve's UserGameStatsSchema_&lt;AppID&gt;.bin binary VDF tree.
/// </summary>
public static class UserGameStatsSchemaParser
{
    public static ParsedGameStatsSchema ParseFile(string path, uint appId, string preferredLanguage = "english")
    {
        var root = BinaryVdfParser.ParseFile(path);
        return Parse(root, appId, preferredLanguage);
    }

    public static ParsedGameStatsSchema Parse(BinaryVdfNode root, uint appId, string preferredLanguage = "english")
    {
        ArgumentNullException.ThrowIfNull(root);
        string appKey = appId.ToString(CultureInfo.InvariantCulture);

        var appNode = root.GetChild(appKey)
            ?? root.Children.FirstOrDefault(c => c.Type == BinaryVdfType.None);

        if (appNode is null)
        {
            return new ParsedGameStatsSchema(appId, null, [], []);
        }

        string? gameName = appNode.GetChild("gamename")?.AsString();
        if (string.IsNullOrWhiteSpace(gameName))
        {
            gameName = null;
        }

        var achievements = new List<AchievementDefinition>();
        var stats = new List<StatDefinition>();
        var seenAchievementIds = new HashSet<string>(StringComparer.Ordinal);
        var seenStatIds = new HashSet<string>(StringComparer.Ordinal);

        var statsNode = appNode.GetChild("stats");
        if (statsNode is null)
        {
            return new ParsedGameStatsSchema(appId, gameName, achievements, stats);
        }

        foreach (var entry in statsNode.Children)
        {
            SchemaEntryKind kind = ResolveStatEntryKind(entry);
            switch (kind)
            {
                case SchemaEntryKind.Achievements:
                case SchemaEntryKind.GroupAchievements:
                    foreach (var bitsBlock in entry.GetChildren("bits"))
                    {
                        foreach (var bit in bitsBlock.Children)
                        {
                            string id = bit.GetChild("name")?.AsString() ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(id) || !seenAchievementIds.Add(id))
                            {
                                continue;
                            }

                            var display = bit.GetChild("display");
                            string title = GetLocalizedString(display?.GetChild("name"), preferredLanguage, id);
                            string desc = GetLocalizedString(display?.GetChild("desc"), preferredLanguage, string.Empty);
                            bool isHidden = display?.GetChild("hidden")?.AsBool(false) ?? false;
                            string? icon = NullIfEmpty(display?.GetChild("icon")?.AsString());
                            string? iconGray = NullIfEmpty(display?.GetChild("icon_gray")?.AsString()) ?? icon;
                            int permission = bit.GetChild("permission")?.AsInt(0) ?? 0;
                            bool trustedGs = bit.GetChild("bSetByTrustedGS")?.AsBool(false) ?? false;

                            achievements.Add(new AchievementDefinition(
                                Id: id,
                                DisplayName: title,
                                Description: desc,
                                IsHidden: isHidden,
                                IconUnlocked: icon,
                                IconLocked: iconGray,
                                Permission: permission,
                                SetByTrustedGameServer: trustedGs));
                        }
                    }
                    break;

                case SchemaEntryKind.Integer:
                    {
                        string id = entry.GetChild("name")?.AsString() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(id) || !seenStatIds.Add(id))
                        {
                            break;
                        }

                        var display = entry.GetChild("display");
                        string displayName = GetLocalizedString(display?.GetChild("name"), preferredLanguage, id);
                        double min = ParseNumericBound(entry.GetChild("min"), int.MinValue);
                        double max = ParseNumericBound(entry.GetChild("max"), int.MaxValue);
                        double maxChange = ParseNumericBound(entry.GetChild("maxchange"), 0d);
                        double defVal = ParseNumericBound(entry.GetChild("default"), 0d);
                        bool incrementOnly = entry.GetChild("incrementonly")?.AsBool(false) ?? false;
                        bool trustedGs = entry.GetChild("bSetByTrustedGS")?.AsBool(false) ?? false;
                        int permission = entry.GetChild("permission")?.AsInt(0) ?? 0;

                        stats.Add(new StatDefinition(
                            Id: id,
                            DisplayName: displayName,
                            Kind: StatKind.Integer,
                            MinValue: min,
                            MaxValue: max,
                            MaxChange: maxChange,
                            DefaultValue: defVal,
                            IncrementOnly: incrementOnly,
                            SetByTrustedGameServer: trustedGs,
                            Permission: permission));
                        break;
                    }

                case SchemaEntryKind.Float:
                case SchemaEntryKind.AverageRate:
                    {
                        string id = entry.GetChild("name")?.AsString() ?? string.Empty;
                        if (string.IsNullOrWhiteSpace(id) || !seenStatIds.Add(id))
                        {
                            break;
                        }

                        var display = entry.GetChild("display");
                        string displayName = GetLocalizedString(display?.GetChild("name"), preferredLanguage, id);
                        float min = entry.GetChild("min")?.AsFloat(float.MinValue) ?? float.MinValue;
                        float max = entry.GetChild("max")?.AsFloat(float.MaxValue) ?? float.MaxValue;
                        float maxChange = entry.GetChild("maxchange")?.AsFloat(0f) ?? 0f;
                        float defVal = entry.GetChild("default")?.AsFloat(0f) ?? 0f;
                        bool incrementOnly = entry.GetChild("incrementonly")?.AsBool(false) ?? false;
                        bool trustedGs = entry.GetChild("bSetByTrustedGS")?.AsBool(false) ?? false;
                        int permission = entry.GetChild("permission")?.AsInt(0) ?? 0;

                        stats.Add(new StatDefinition(
                            Id: id,
                            DisplayName: displayName,
                            Kind: kind == SchemaEntryKind.AverageRate ? StatKind.AverageRate : StatKind.Float,
                            MinValue: min,
                            MaxValue: max,
                            MaxChange: maxChange,
                            DefaultValue: defVal,
                            IncrementOnly: incrementOnly,
                            SetByTrustedGameServer: trustedGs,
                            Permission: permission));
                        break;
                    }
            }
        }

        return new ParsedGameStatsSchema(appId, gameName, achievements, stats);
    }

    public static string? TryExtractGameName(string schemaFilePath, uint appId)
    {
        try
        {
            var root = BinaryVdfParser.ParseFile(schemaFilePath);
            var appNode = root.GetChild(appId.ToString(CultureInfo.InvariantCulture))
                ?? root.Children.FirstOrDefault(c => c.Type == BinaryVdfType.None);
            string? name = appNode?.GetChild("gamename")?.AsString();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }

    internal static string GetLocalizedString(BinaryVdfNode? node, string preferredLanguage, string fallback)
    {
        if (node is null)
        {
            return fallback;
        }

        if (node.Type == BinaryVdfType.String)
        {
            string direct = node.AsString();
            return string.IsNullOrWhiteSpace(direct) ? fallback : direct;
        }

        if (node.Children.Count == 0)
        {
            return fallback;
        }

        if (!string.IsNullOrWhiteSpace(preferredLanguage))
        {
            string? preferred = node.GetChild(preferredLanguage)?.AsString();
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                return preferred;
            }
        }

        string? english = node.GetChild("english")?.AsString();
        if (!string.IsNullOrWhiteSpace(english))
        {
            return english;
        }

        foreach (var child in node.Children)
        {
            if (string.Equals(child.Name, "token", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            string candidate = child.AsString();
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate;
            }
        }

        return fallback;
    }

    private enum SchemaEntryKind
    {
        Invalid = 0,
        Integer = 1,
        Float = 2,
        AverageRate = 3,
        Achievements = 4,
        GroupAchievements = 5,
    }

    private static SchemaEntryKind ResolveStatEntryKind(BinaryVdfNode entry)
    {
        var typeNode = entry.GetChild("type");
        if (typeNode is { Type: BinaryVdfType.String })
        {
            string typeStr = typeNode.AsString().Trim().ToUpperInvariant();
            switch (typeStr)
            {
                case "INT":
                case "INTEGER":
                    return SchemaEntryKind.Integer;
                case "FLOAT":
                    return SchemaEntryKind.Float;
                case "AVGRATE":
                case "AVERAGERATE":
                    return SchemaEntryKind.AverageRate;
                case "ACHIEVEMENTS":
                    return SchemaEntryKind.Achievements;
                case "GROUPACHIEVEMENTS":
                    return SchemaEntryKind.GroupAchievements;
            }
        }

        var typeIntNode = entry.GetChild("type_int");
        int raw = typeIntNode?.AsInt(0) ?? typeNode?.AsInt(0) ?? 0;
        return Enum.IsDefined(typeof(SchemaEntryKind), raw)
            ? (SchemaEntryKind)raw
            : SchemaEntryKind.Invalid;
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static double ParseNumericBound(BinaryVdfNode? node, double fallback)
    {
        if (node is null)
        {
            return fallback;
        }
        return node.Value switch
        {
            int i => i,
            uint u => u,
            ulong ul => ul,
            float f => f,
            string s when double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) => d,
            _ => fallback,
        };
    }
}
