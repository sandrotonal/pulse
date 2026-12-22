using System;
using System.Collections.Generic;
using System.Globalization;

namespace Pulse.Core.Localization;

/// <summary>
/// Central runtime localization engine shared by Pulse.Core and WinUI views.
/// Supports instant language switching with zero restart and 100% single-file compatibility.
/// </summary>
public static class AppLocalization
{
    public const string AutoLanguage = "Auto";
    public const string TurkishLanguage = "tr";
    public const string EnglishLanguage = "en";

    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

    private static readonly object SyncRoot = new();
    private static string _languageSetting = AutoLanguage;
    private static string _resolvedLanguageCode = ResolveLanguageCode(AutoLanguage);
    private static IReadOnlyDictionary<string, string> _activeTable = GetTableForCode(_resolvedLanguageCode);

    public static event EventHandler<string>? LanguageChanged;

    public static string CurrentLanguageSetting
    {
        get
        {
            lock (SyncRoot)
            {
                return _languageSetting;
            }
        }
    }

    public static string CurrentLanguageCode
    {
        get
        {
            lock (SyncRoot)
            {
                return _resolvedLanguageCode;
            }
        }
    }

    public static CultureInfo CurrentCulture => CurrentLanguageCode switch
    {
        TurkishLanguage => TurkishCulture,
        _ => EnglishCulture
    };

    public static string NormalizeLanguageSetting(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return AutoLanguage;
        }

        var trimmed = language.Trim();
        if (trimmed.Equals(TurkishLanguage, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("tr-", StringComparison.OrdinalIgnoreCase))
        {
            return TurkishLanguage;
        }

        if (trimmed.Equals(EnglishLanguage, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
        {
            return EnglishLanguage;
        }

        return AutoLanguage;
    }

    public static string ResolveLanguageCode(string? languageSetting, CultureInfo? systemUiCulture = null)
    {
        var normalized = NormalizeLanguageSetting(languageSetting);
        if (!string.Equals(normalized, AutoLanguage, StringComparison.Ordinal))
        {
            return normalized;
        }

        var culture = systemUiCulture ?? CultureInfo.CurrentUICulture;
        return string.Equals(culture.TwoLetterISOLanguageName, TurkishLanguage, StringComparison.OrdinalIgnoreCase)
            ? TurkishLanguage
            : EnglishLanguage;
    }

    public static void SetLanguage(string? languageSetting, CultureInfo? systemUiCulture = null)
    {
        var normalized = NormalizeLanguageSetting(languageSetting);
        var resolved = ResolveLanguageCode(normalized, systemUiCulture);
        var changed = false;

        lock (SyncRoot)
        {
            if (!string.Equals(_languageSetting, normalized, StringComparison.Ordinal) ||
                !string.Equals(_resolvedLanguageCode, resolved, StringComparison.Ordinal))
            {
                _languageSetting = normalized;
                _resolvedLanguageCode = resolved;
                _activeTable = GetTableForCode(resolved);
                changed = true;
            }
        }

        if (changed)
        {
            LanguageChanged?.Invoke(null, resolved);
        }
    }

    public static string Get(string key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return string.Empty;
        }

        IReadOnlyDictionary<string, string> table;
        lock (SyncRoot)
        {
            table = _activeTable;
        }

        if (table.TryGetValue(key, out var value))
        {
            return value;
        }

        if (LocalizationStrings.En.TryGetValue(key, out var fallbackEn))
        {
            return fallbackEn;
        }

        if (LocalizationStrings.Tr.TryGetValue(key, out var fallbackTr))
        {
            return fallbackTr;
        }

        return key;
    }

    public static string Format(string key, params object[] args)
    {
        var template = Get(key);
        try
        {
            return string.Format(CurrentCulture, template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public static IReadOnlyDictionary<string, string> GetTableForCode(string languageCode) => languageCode switch
    {
        TurkishLanguage => LocalizationStrings.Tr,
        _ => LocalizationStrings.En
    };
}
