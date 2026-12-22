using System.Globalization;
using Pulse.Core.Localization;

namespace Pulse.Core.Services.Weather;

/// <summary>Culture-aware formatting for the compact idle strip.</summary>
public static class WeatherFormatter
{
    public static string FormatClock(DateTimeOffset now, bool use24HourClock = true) =>
        use24HourClock
            ? now.ToString("HH:mm", AppLocalization.CurrentCulture)
            : now.ToString("h:mm tt", CultureInfo.InvariantCulture);

    public static string FormatDate(DateTimeOffset now) => now.ToString("ddd, d MMM", AppLocalization.CurrentCulture);

    public static string FormatTemperature(double celsius, string temperatureUnit = "C")
    {
        var isFahrenheit = string.Equals(temperatureUnit, "F", StringComparison.OrdinalIgnoreCase);
        var value = isFahrenheit ? (celsius * 9.0 / 5.0) + 32.0 : celsius;
        var rounded = Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", AppLocalization.CurrentCulture);
        return isFahrenheit ? $"{rounded}°F" : $"{rounded}°";
    }

    public static string FormatTooltip(
        string city,
        string description,
        double temperatureC,
        double apparentTemperatureC,
        bool isStale,
        DateTimeOffset retrievedAtUtc,
        string temperatureUnit = "C",
        bool use24HourClock = true)
    {
        var cityText = string.IsNullOrWhiteSpace(city) ? AppLocalization.Get("Weather_FallbackLocation") : city.Trim();
        var feelsLike = AppLocalization.Get("Weather_FeelsLike");
        var text = $"{cityText} · {description} · {FormatTemperature(temperatureC, temperatureUnit)}, {feelsLike} {FormatTemperature(apparentTemperatureC, temperatureUnit)}";
        if (isStale)
        {
            text += $" · {AppLocalization.Get("Weather_LastUpdated")} {FormatClock(retrievedAtUtc.ToLocalTime(), use24HourClock)}";
        }

        return text;
    }
}
