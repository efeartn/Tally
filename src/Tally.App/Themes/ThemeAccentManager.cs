using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Tally.App.Themes;

public sealed record AccentPresetInfo(
    string Name,
    string SwatchHex,
    Color AccentColor,
    Color HoverColor,
    Color SubtleColor,
    Color BorderColor,
    Color TextColor,
    ImmutableSolidColorBrush SwatchBrush);

/// <summary>
/// Swaps dynamic Obsidian Glass accent brushes across Avalonia resources using immutable brushes for zero overhead.
/// </summary>
public static class ThemeAccentManager
{
    public const string DefaultPresetName = "Indigo";

    private static readonly Dictionary<string, AccentPresetInfo> PaletteMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Indigo"]  = CreatePreset("Indigo",  "#6366F1", "#818CF8", "#266366F1", "#66818CF8", "#A5B4FC"),
        ["Emerald"] = CreatePreset("Emerald", "#10B981", "#34D399", "#2610B981", "#6634D399", "#6EE7B7"),
        ["Sky"]     = CreatePreset("Sky",     "#0EA5E9", "#38BDF8", "#260EA5E9", "#6638BDF8", "#7DD3FC"),
        ["Violet"]  = CreatePreset("Violet",  "#8B5CF6", "#A78BFA", "#268B5CF6", "#66A78BFA", "#C4B5FD"),
        ["Amber"]   = CreatePreset("Amber",   "#F59E0B", "#FBBF24", "#26F59E0B", "#66FBBF24", "#FDE68A"),
    };

    public static IReadOnlyList<AccentPresetInfo> Presets { get; } =
    [
        PaletteMap["Indigo"],
        PaletteMap["Emerald"],
        PaletteMap["Sky"],
        PaletteMap["Violet"],
        PaletteMap["Amber"],
    ];

    public static string NormalizePreset(string? name)
    {
        if (!string.IsNullOrWhiteSpace(name) &&
            PaletteMap.TryGetValue(name.Trim(), out AccentPresetInfo? preset))
        {
            return preset.Name;
        }

        return DefaultPresetName;
    }

    public static void ApplyAccent(string? presetName, IResourceDictionary? targetResources = null)
    {
        IResourceDictionary? resources = targetResources ?? Application.Current?.Resources;
        if (resources is null)
        {
            return;
        }

        AccentPresetInfo preset = PaletteMap[NormalizePreset(presetName)];

        resources["SystemAccentColor"] = preset.AccentColor;
        resources["AccentColor"] = preset.AccentColor;
        resources["AccentBrush"] = new ImmutableSolidColorBrush(preset.AccentColor);
        resources["AccentHoverBrush"] = new ImmutableSolidColorBrush(preset.HoverColor);
        resources["AccentSubtleBrush"] = new ImmutableSolidColorBrush(preset.SubtleColor);
        resources["AccentBorderBrush"] = new ImmutableSolidColorBrush(preset.BorderColor);
        resources["AccentTextBrush"] = new ImmutableSolidColorBrush(preset.TextColor);
    }

    private static AccentPresetInfo CreatePreset(
        string name,
        string accentHex,
        string hoverHex,
        string subtleHex,
        string borderHex,
        string textHex)
    {
        Color accent = ParseHexColor(accentHex);
        return new AccentPresetInfo(
            Name: name,
            SwatchHex: accentHex,
            AccentColor: accent,
            HoverColor: ParseHexColor(hoverHex),
            SubtleColor: ParseHexColor(subtleHex),
            BorderColor: ParseHexColor(borderHex),
            TextColor: ParseHexColor(textHex),
            SwatchBrush: new ImmutableSolidColorBrush(accent));
    }

    private static Color ParseHexColor(string hex)
    {
        ReadOnlySpan<char> span = hex.AsSpan().TrimStart('#');
        if (span.Length == 8)
        {
            byte a = byte.Parse(span.Slice(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte r = byte.Parse(span.Slice(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g = byte.Parse(span.Slice(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b = byte.Parse(span.Slice(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromArgb(a, r, g, b);
        }

        byte rr = byte.Parse(span.Slice(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte gg = byte.Parse(span.Slice(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte bb = byte.Parse(span.Slice(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return Color.FromRgb(rr, gg, bb);
    }
}
