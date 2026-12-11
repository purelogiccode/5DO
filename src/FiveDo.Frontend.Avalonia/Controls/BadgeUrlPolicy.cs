using System;
using System.Diagnostics.CodeAnalysis;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>Validates RetroAchievements badge URLs before a network request.</summary>
internal static class BadgeUrlPolicy
{
    /// <summary>Creates an absolute HTTP or HTTPS badge URI.</summary>
    /// <param name="value">Badge URL from the RetroAchievements API.</param>
    /// <param name="uri">The parsed URI when supported.</param>
    /// <returns><see langword="true"/> when the URL is safe to request.</returns>
    internal static bool TryCreate(string? value, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(value, UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme is not ("http" or "https"))
        {
            return false;
        }

        uri = parsed;
        return true;
    }
}
