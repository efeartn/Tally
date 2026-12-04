using System.Windows;
using System.Windows.Media;

namespace Tally.App.Themes;

public sealed record AccentPresetInfo(
    string Name,
    string AccentHex,
    string HoverHex,
    string SubtleHex,
    string TextHex,
    SolidColorBrush SwatchBrush);

/// <summary>
/// Swaps dynamic accent brushes across WPF resources using frozen SolidColorBrushes for zero overhead.
/// </summary>
public static class ThemeAccentManager
{
    public const string DefaultPresetName = "Indigo";

    private static readonly IReadOnlyList<AccentPresetInfo> PresetList =
    [
        CreatePreset("Indigo",  "#4F46E5", "#6366F1", "#1B1E38", "#C7D2FE", "#6366F1"),
        CreatePreset("Emerald", "#047857", "#059669", "#0D2A23", "#A7F3D0", "#10B981"),
        CreatePreset("Sky",     "#0369A1", "#0284C7", "#0E273B", "#BAE6FD", "#0EA5E9"),
        CreatePreset("Violet",  "#6D28D9", "#7C3AED", "#22183A", "#DDD6FE", "#8B5CF6"),
        CreatePreset("Amber",   "#B45309", "#D97706", "#2B210D", "#FDE68A", "#F59E0B"),
    ];

    public static IReadOnlyList<AccentPresetInfo> Presets => PresetList;

    public static string NormalizePreset(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            foreach (var preset in PresetList)
            {
                if (string.Equals(preset.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return preset.Name;
                }
            }
        }
        return DefaultPresetName;
    }

    public static void ApplyAccent(string? presetName, ResourceDictionary? targetResources = null)
    {
        ResourceDictionary? resources = targetResources ?? Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        string normalized = NormalizePreset(presetName);
        AccentPresetInfo preset = PresetList.First(p => string.Equals(p.Name, normalized, StringComparison.Ordinal));

        resources["AccentBrush"] = CreateFrozenBrush(preset.AccentHex);
        resources["AccentHoverBrush"] = CreateFrozenBrush(preset.HoverHex);
        resources["AccentSubtleBrush"] = CreateFrozenBrush(preset.SubtleHex);
        resources["AccentTextBrush"] = CreateFrozenBrush(preset.TextHex);
    }

    private static AccentPresetInfo CreatePreset(
        string name,
        string accentHex,
        string hoverHex,
        string subtleHex,
        string textHex,
        string swatchHex) =>
        new(name, accentHex, hoverHex, subtleHex, textHex, CreateFrozenBrush(swatchHex));

    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var color = ParseHexColor(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color ParseHexColor(string hex)
    {
        ReadOnlySpan<char> span = hex.AsSpan().TrimStart('#');
        byte r = byte.Parse(span.Slice(0, 2), System.Globalization.NumberStyles.HexNumber);
        byte g = byte.Parse(span.Slice(2, 2), System.Globalization.NumberStyles.HexNumber);
        byte b = byte.Parse(span.Slice(4, 2), System.Globalization.NumberStyles.HexNumber);
        return Color.FromRgb(r, g, b);
    }
}
