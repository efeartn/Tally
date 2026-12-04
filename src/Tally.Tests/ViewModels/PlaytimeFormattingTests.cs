using System.Windows;
using System.Windows.Media;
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

    [Fact]
    public void ThemeAccentManager_NormalizesAndAppliesFrozenBrushesToResourceDictionary()
    {
        Assert.Equal("Indigo", ThemeAccentManager.NormalizePreset("unknown-theme"));
        Assert.Equal("Emerald", ThemeAccentManager.NormalizePreset("emerald"));

        var resources = new ResourceDictionary();
        ThemeAccentManager.ApplyAccent("Sky", resources);

        var accent = Assert.IsType<SolidColorBrush>(resources["AccentBrush"]);
        var hover = Assert.IsType<SolidColorBrush>(resources["AccentHoverBrush"]);
        var subtle = Assert.IsType<SolidColorBrush>(resources["AccentSubtleBrush"]);
        var text = Assert.IsType<SolidColorBrush>(resources["AccentTextBrush"]);

        Assert.True(accent.IsFrozen);
        Assert.True(hover.IsFrozen);
        Assert.True(subtle.IsFrozen);
        Assert.True(text.IsFrozen);
        Assert.Equal(Color.FromRgb(0x03, 0x69, 0xA1), accent.Color);
    }
}
