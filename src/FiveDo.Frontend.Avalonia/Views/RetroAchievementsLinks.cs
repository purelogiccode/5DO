using System;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Builds official RetroAchievements web links for the desktop shell.</summary>
internal static class RetroAchievementsLinks
{
    /// <summary>Creates the public leaderboard-entry page URL for a board.</summary>
    /// <param name="host">RetroAchievements web host.</param>
    /// <param name="leaderboardId">Leaderboard ID.</param>
    /// <returns>The absolute HTTP or HTTPS URL.</returns>
    internal static Uri LeaderboardPage(string host, uint leaderboardId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(leaderboardId);
        if (!Uri.TryCreate(host.TrimEnd('/') + "/", UriKind.Absolute, out Uri? baseUri)
            || (!string.Equals(baseUri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)
                && !string.Equals(baseUri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)))
        {
            throw new ArgumentException("The RetroAchievements host must use HTTP or HTTPS.", nameof(host));
        }

        return new Uri(baseUri, $"leaderboard/{leaderboardId}");
    }
}
