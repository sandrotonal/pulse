using Pulse.Core.Services;
using Xunit;

namespace Pulse.Tests.Services;

public sealed class CompatibilityMapperTests
{
    [Theory]
    [InlineData("Expand", 0)]
    [InlineData("ActivateApp", 1)]
    [InlineData("PlayPause", 2)]
    [InlineData("unknown", 0)]
    [InlineData(null, 0)]
    public void CompactClickAction_MapsBidirectionally(string? action, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToCompactClickActionIndex(action));
        var roundTrip = SettingsOptionMapper.FromCompactClickActionIndex(expectedIndex);
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToCompactClickActionIndex(roundTrip));
    }

    [Theory]
    [InlineData("Preview", 0)]
    [InlineData("ExpandCard", 1)]
    [InlineData("expandcard", 1)]
    [InlineData(null, 0)]
    public void HoverAction_MapsBidirectionally(string? action, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToHoverActionIndex(action));
        var roundTrip = SettingsOptionMapper.FromHoverActionIndex(expectedIndex);
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToHoverActionIndex(roundTrip));
    }

    [Theory]
    [InlineData("System", 0)]
    [InlineData("Dark", 1)]
    [InlineData("Light", 2)]
    [InlineData(null, 0)]
    public void Theme_MapsBidirectionally(string? theme, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToThemeIndex(theme));
        var roundTrip = SettingsOptionMapper.FromThemeIndex(expectedIndex);
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToThemeIndex(roundTrip));
    }

    [Theory]
    [InlineData("Minimal", 0)]
    [InlineData("Normal", 1)]
    [InlineData("Dynamic", 2)]
    [InlineData(null, 1)]
    public void AnimationIntensity_MapsBidirectionally(string? intensity, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToAnimationIndex(intensity));
        var roundTrip = SettingsOptionMapper.FromAnimationIndex(expectedIndex);
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToAnimationIndex(roundTrip));
    }

    [Fact]
    public void ClockTemperatureAndLocation_MapBidirectionally()
    {
        Assert.Equal(0, SettingsOptionMapper.ToClockFormatIndex(true));
        Assert.Equal(1, SettingsOptionMapper.ToClockFormatIndex(false));
        Assert.True(SettingsOptionMapper.FromClockFormatIndex(0));
        Assert.False(SettingsOptionMapper.FromClockFormatIndex(1));

        Assert.Equal(0, SettingsOptionMapper.ToTemperatureUnitIndex("C"));
        Assert.Equal(1, SettingsOptionMapper.ToTemperatureUnitIndex("f"));
        Assert.Equal("C", SettingsOptionMapper.FromTemperatureUnitIndex(0));
        Assert.Equal("F", SettingsOptionMapper.FromTemperatureUnitIndex(1));

        Assert.Equal(0, SettingsOptionMapper.ToIdleLocationSourceIndex("Auto"));
        Assert.Equal(1, SettingsOptionMapper.ToIdleLocationSourceIndex("manual"));
        Assert.Equal("Auto", SettingsOptionMapper.FromIdleLocationSourceIndex(0));
        Assert.Equal("Manual", SettingsOptionMapper.FromIdleLocationSourceIndex(1));
    }

    [Theory]
    [InlineData("Spotify.exe", "Spotify", "S")]
    [InlineData("chrome.exe", "Google Chrome", "C")]
    [InlineData("msedge.exe", "Microsoft Edge", "E")]
    [InlineData("AppleMusic.exe", "Apple Music", "AM")]
    [InlineData("YouTubeMusic.exe", "YouTube Music", "YT")]
    [InlineData("vlc.exe", "vlc.exe", "P")]
    [InlineData(null, "Pulse", "P")]
    public void MediaAppIdentity_ResolvesDisplayNameAndBadge(string? sourceId, string expectedName, string expectedBadge)
    {
        var name = MediaAppIdentity.ResolveDisplayName(sourceId);
        var badge = MediaAppIdentity.ResolveBadgeText(name);

        Assert.Equal(expectedName, name);
        Assert.Equal(expectedBadge, badge);
    }
}
