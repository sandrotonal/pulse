using System;

namespace Pulse.Core.Services;

/// <summary>
/// Resolves friendly display names and compact monogram badges from Windows GSMTC source app IDs.
/// </summary>
public static class MediaAppIdentity
{
    public static string ResolveDisplayName(string? sourceApplicationId)
    {
        var id = sourceApplicationId ?? string.Empty;
        if (id.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (id.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
        if (id.Contains("Edge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
        if (id.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase)) return "Apple Music";
        if (id.Contains("YouTube", StringComparison.OrdinalIgnoreCase)) return "YouTube Music";
        return !string.IsNullOrWhiteSpace(id) ? id : "Pulse";
    }

    public static string ResolveBadgeText(string? displayName) => displayName switch
    {
        "Spotify" => "S",
        "YouTube Music" => "YT",
        "Apple Music" => "AM",
        "Google Chrome" => "C",
        "Microsoft Edge" => "E",
        _ => "P"
    };
}
