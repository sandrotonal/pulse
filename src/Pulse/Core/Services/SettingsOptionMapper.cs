using System;

namespace Pulse.Core.Services;

/// <summary>
/// Pure bidirectional mapping between persisted <see cref="Pulse.Core.Models.AppSettings"/>
/// string/boolean values and Settings UI ComboBox/Toggle indices.
/// </summary>
public static class SettingsOptionMapper
{
    public static int ToCompactClickActionIndex(string? action) => action switch
    {
        "ActivateApp" => 1,
        "PlayPause" => 2,
        _ => 0
    };

    public static string FromCompactClickActionIndex(int index) => index switch
    {
        1 => "ActivateApp",
        2 => "PlayPause",
        _ => "Expand"
    };

    public static int ToHoverActionIndex(string? action)
        => string.Equals(action, "ExpandCard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

    public static string FromHoverActionIndex(int index)
        => index == 1 ? "ExpandCard" : "Preview";

    public static int ToThemeIndex(string? theme) => theme switch
    {
        "Dark" => 1,
        "Light" => 2,
        _ => 0
    };

    public static string FromThemeIndex(int index) => index switch
    {
        1 => "Dark",
        2 => "Light",
        _ => "System"
    };

    public static int ToAnimationIndex(string? intensity) => intensity switch
    {
        "Minimal" => 0,
        "Dynamic" => 2,
        _ => 1
    };

    public static string FromAnimationIndex(int index) => index switch
    {
        0 => "Minimal",
        2 => "Dynamic",
        _ => "Normal"
    };

    public static int ToClockFormatIndex(bool use24HourClock) => use24HourClock ? 0 : 1;

    public static bool FromClockFormatIndex(int index) => index == 0;

    public static int ToTemperatureUnitIndex(string? unit)
        => string.Equals(unit, "F", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

    public static string FromTemperatureUnitIndex(int index) => index == 1 ? "F" : "C";

    public static int ToIdleLocationSourceIndex(string? source)
        => string.Equals(source, "Manual", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

    public static string FromIdleLocationSourceIndex(int index) => index == 1 ? "Manual" : "Auto";

    public static int ToLanguageIndex(string? language) => Core.Localization.AppLocalization.NormalizeLanguageSetting(language) switch
    {
        Core.Localization.AppLocalization.TurkishLanguage => 1,
        Core.Localization.AppLocalization.EnglishLanguage => 2,
        _ => 0
    };

    public static string FromLanguageIndex(int index) => index switch
    {
        1 => Core.Localization.AppLocalization.TurkishLanguage,
        2 => Core.Localization.AppLocalization.EnglishLanguage,
        _ => Core.Localization.AppLocalization.AutoLanguage
    };
}
