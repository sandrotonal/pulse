using Pulse.Core.Localization;

namespace Pulse.Core.Services.Weather;

public enum WeatherIconKind
{
    ClearDay,
    ClearNight,
    PartlyCloudyDay,
    PartlyCloudyNight,
    Cloudy,
    Fog,
    Rain,
    HeavyRain,
    Snow,
    Thunderstorm
}

public readonly record struct WeatherVisual(
    string Glyph,
    string Description,
    WeatherIconKind IconKind = WeatherIconKind.Cloudy);

/// <summary>Maps WMO weather codes to semantic icon kinds, safe fallback glyphs, and localized labels.</summary>
public static class WeatherCodeMapper
{
    private const string SunGlyph = "\uE706";
    private const string MoonGlyph = "\uE708";
    private const string CloudGlyph = "\uE753";

    public static WeatherVisual Map(int weatherCode, bool isDay) => weatherCode switch
    {
        0 => isDay
            ? new(SunGlyph, AppLocalization.Get("Weather_Clear"), WeatherIconKind.ClearDay)
            : new(MoonGlyph, AppLocalization.Get("Weather_Clear"), WeatherIconKind.ClearNight),
        1 => isDay
            ? new(SunGlyph, AppLocalization.Get("Weather_MostlyClear"), WeatherIconKind.PartlyCloudyDay)
            : new(MoonGlyph, AppLocalization.Get("Weather_MostlyClear"), WeatherIconKind.PartlyCloudyNight),
        2 => isDay
            ? new(CloudGlyph, AppLocalization.Get("Weather_PartlyCloudy"), WeatherIconKind.PartlyCloudyDay)
            : new(CloudGlyph, AppLocalization.Get("Weather_PartlyCloudy"), WeatherIconKind.PartlyCloudyNight),
        3 => new(CloudGlyph, AppLocalization.Get("Weather_Overcast"), WeatherIconKind.Cloudy),
        45 or 48 => new(CloudGlyph, AppLocalization.Get("Weather_Fog"), WeatherIconKind.Fog),
        51 or 53 or 55 => new(CloudGlyph, AppLocalization.Get("Weather_Drizzle"), WeatherIconKind.Rain),
        56 or 57 => new(CloudGlyph, AppLocalization.Get("Weather_FreezingDrizzle"), WeatherIconKind.Rain),
        61 or 63 or 65 => new(CloudGlyph, AppLocalization.Get("Weather_Rain"), WeatherIconKind.Rain),
        66 or 67 => new(CloudGlyph, AppLocalization.Get("Weather_FreezingRain"), WeatherIconKind.Rain),
        71 or 73 or 75 => new(CloudGlyph, AppLocalization.Get("Weather_Snow"), WeatherIconKind.Snow),
        77 => new(CloudGlyph, AppLocalization.Get("Weather_SnowGrains"), WeatherIconKind.Snow),
        80 or 81 or 82 => new(CloudGlyph, AppLocalization.Get("Weather_RainShowers"), WeatherIconKind.HeavyRain),
        85 or 86 => new(CloudGlyph, AppLocalization.Get("Weather_SnowShowers"), WeatherIconKind.Snow),
        95 => new(CloudGlyph, AppLocalization.Get("Weather_Thunderstorm"), WeatherIconKind.Thunderstorm),
        96 or 99 => new(CloudGlyph, AppLocalization.Get("Weather_ThunderstormHail"), WeatherIconKind.Thunderstorm),
        _ => new(CloudGlyph, AppLocalization.Get("Weather_Unknown"), WeatherIconKind.Cloudy)
    };
}
