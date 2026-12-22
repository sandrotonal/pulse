using System;
using System.Globalization;
using System.Linq;
using Pulse.Core.Localization;
using Pulse.Core.Services;
using Pulse.Core.Services.Weather;
using Xunit;

namespace Pulse.Tests.Services;

[CollectionDefinition("Localization", DisableParallelization = true)]
public sealed class LocalizationTestCollection { }

[Collection("Localization")]
public sealed class LocalizationTests : IDisposable
{
    public void Dispose()
    {
        AppLocalization.SetLanguage(AppLocalization.AutoLanguage);
    }

    [Fact]
    public void Dictionaries_HaveExactKeyParity_AndNoEmptyValues()
    {
        var trKeys = LocalizationStrings.Tr.Keys.ToHashSet(StringComparer.Ordinal);
        var enKeys = LocalizationStrings.En.Keys.ToHashSet(StringComparer.Ordinal);

        var missingInEn = trKeys.Except(enKeys).OrderBy(k => k).ToArray();
        var missingInTr = enKeys.Except(trKeys).OrderBy(k => k).ToArray();

        Assert.Empty(missingInEn);
        Assert.Empty(missingInTr);

        foreach (var (key, value) in LocalizationStrings.Tr)
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"Empty TR value for key '{key}'");
        }

        foreach (var (key, value) in LocalizationStrings.En)
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"Empty EN value for key '{key}'");
        }
    }

    [Theory]
    [InlineData("Auto", "tr-TR", "tr")]
    [InlineData("Auto", "en-US", "en")]
    [InlineData("Auto", "de-DE", "en")]
    [InlineData("Auto", "es-ES", "en")]
    [InlineData("tr", "en-US", "tr")]
    [InlineData("en", "tr-TR", "en")]
    [InlineData("TR", "en-US", "tr")]
    [InlineData("en-GB", "tr-TR", "en")]
    [InlineData("invalid", "tr-TR", "tr")]
    [InlineData("invalid", "fr-FR", "en")]
    public void ResolveLanguageCode_HonorsAutoAndExplicitOverrides(
        string setting,
        string osCulture,
        string expected)
    {
        var resolved = AppLocalization.ResolveLanguageCode(setting, CultureInfo.GetCultureInfo(osCulture));
        Assert.Equal(expected, resolved);
    }

    [Theory]
    [InlineData("Auto", 0)]
    [InlineData("tr", 1)]
    [InlineData("en", 2)]
    [InlineData(null, 0)]
    public void SettingsOptionMapper_LanguageIndex_MapsBidirectionally(string? language, int expectedIndex)
    {
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToLanguageIndex(language));
        var roundTrip = SettingsOptionMapper.FromLanguageIndex(expectedIndex);
        Assert.Equal(expectedIndex, SettingsOptionMapper.ToLanguageIndex(roundTrip));
    }

    [Fact]
    public void WeatherFormatterAndMapper_SwitchBetweenTurkishAndEnglish()
    {
        var date = new DateTimeOffset(2026, 10, 22, 14, 5, 0, TimeSpan.Zero);

        AppLocalization.SetLanguage("tr");
        Assert.Equal("Per, 22 Eki", WeatherFormatter.FormatDate(date));
        Assert.Equal("Açık", WeatherCodeMapper.Map(0, isDay: true).Description);

        AppLocalization.SetLanguage("en");
        Assert.Equal("Thu, 22 Oct", WeatherFormatter.FormatDate(date));
        Assert.Equal("Clear", WeatherCodeMapper.Map(0, isDay: true).Description);
    }
}
