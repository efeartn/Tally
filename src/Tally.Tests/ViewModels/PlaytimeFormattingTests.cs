using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Tally.App.Themes;
using Tally.App.ViewModels;
using Tally.Core.Models;
using Xunit;

namespace Tally.Tests.ViewModels;

public sealed class PlaytimeFormattingTests
{
    [Theory]
    [InlineData(0, false, "0h")]
    [InlineData(-5, false, "0h")]
    [InlineData(0, true, "—")]
    [InlineData(45, true, "45m")]
    [InlineData(59, false, "59m")]
    [InlineData(60, true, "1.0h")]
    [InlineData(61, true, "1.0h")]
    [InlineData(562, true, "9.4h")]
    [InlineData(576, true, "9.6h")]
    [InlineData(2805, true, "46.8h")]
    [InlineData(3105, true, "51.8h")]
    [InlineData(3812, true, "63.5h")]
    [InlineData(4903, true, "81.7h")]
    [InlineData(5997, true, "100h")]
    [InlineData(20520, true, "342h")]
    public void FormatPlaytime_ProducesAccurateSteamStyleLabels(int minutes, bool hasLastPlayed, string expected)
    {
        Assert.Equal(expected, GameItemViewModel.FormatPlaytime(minutes, hasLastPlayed));
    }

    [Fact]
    public void GameItemViewModel_UncachedPlaytime_ProvidesHonestDashAndTooltip()
    {
        var uncached = new SteamGame(
            AppId: 1091500,
            Name: "Cyberpunk 2077",
            IsInstalled: false,
            InstallPath: null,
            LastPlayedUtc: DateTimeOffset.UtcNow,
            PlaytimeMinutes: 0,
            SizeOnDiskBytes: 0,
            HasLocalSchema: true);

        var vm = new GameItemViewModel(uncached);
        Assert.Equal("—", vm.PlaytimeText);
        Assert.Contains("not cached locally", vm.PlaytimeTooltip, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public void ThemeAccentManager_NormalizesAndAppliesImmutableBrushesToResourceDictionary()
    {
        Assert.Equal("Indigo", ThemeAccentManager.NormalizePreset("unknown-theme"));
        Assert.Equal("Emerald", ThemeAccentManager.NormalizePreset("emerald"));

        var resources = new ResourceDictionary();
        ThemeAccentManager.ApplyAccent("Sky", resources);

        var accent = Assert.IsType<ImmutableSolidColorBrush>(resources["AccentBrush"]);
        var hover = Assert.IsType<ImmutableSolidColorBrush>(resources["AccentHoverBrush"]);
        var subtle = Assert.IsType<ImmutableSolidColorBrush>(resources["AccentSubtleBrush"]);
        var border = Assert.IsType<ImmutableSolidColorBrush>(resources["AccentBorderBrush"]);
        var text = Assert.IsType<ImmutableSolidColorBrush>(resources["AccentTextBrush"]);
        var color = Assert.IsType<Color>(resources["AccentColor"]);

        Assert.Equal(Color.FromRgb(0x0E, 0xA5, 0xE9), accent.Color);
        Assert.Equal(accent.Color, color);
        Assert.Equal(Color.FromRgb(0x38, 0xBD, 0xF8), hover.Color);
        Assert.Equal(Color.FromArgb(0x26, 0x0E, 0xA5, 0xE9), subtle.Color);
        Assert.Equal(Color.FromArgb(0x66, 0x38, 0xBD, 0xF8), border.Color);
        Assert.Equal(Color.FromRgb(0x7D, 0xD3, 0xFC), text.Color);
    }
}
