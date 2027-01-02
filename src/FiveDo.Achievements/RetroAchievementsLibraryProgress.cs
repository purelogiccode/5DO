using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Achievements.Models;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Achievements;

/// <summary>RetroAchievements progress for a game that is not currently running.</summary>
/// <param name="Success">Whether the progress request completed.</param>
/// <param name="GameTitle">RetroAchievements game title.</param>
/// <param name="GameId">RetroAchievements game ID.</param>
/// <param name="TotalAchievements">Official achievement count.</param>
/// <param name="UnlockedAchievements">Official achievements unlocked by the user.</param>
/// <param name="TotalPoints">Official points available.</param>
/// <param name="UnlockedPoints">Official points unlocked by the user.</param>
/// <param name="Error">Failure reason, or an empty string.</param>
public sealed record LibraryAchievementProgress(
    bool Success,
    string GameTitle,
    uint GameId,
    int TotalAchievements,
    int UnlockedAchievements,
    uint TotalPoints,
    uint UnlockedPoints,
    string Error);

/// <summary>Fetches RetroAchievements progress from a disc image without booting it.</summary>
public static class RetroAchievementsLibraryProgress
{
    /// <summary>Loads progress for a disc path.</summary>
    /// <param name="discPath">Disc image path.</param>
    /// <param name="settings">RetroAchievements account settings.</param>
    /// <param name="httpClient">Optional HTTP client for tests.</param>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Progress or a descriptive failure.</returns>
    public static async Task<LibraryAchievementProgress> LoadAsync(
        string discPath,
        RetroAchievementsSettings settings,
        HttpClient? httpClient = null,
        IAppLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(discPath);
        IAppLogger log = logger ?? NullAppLogger.Instance;
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath, logger: log);
            if (!ThreeDoHasher.TryHash(disc, out var gameHash, log))
            {
                return Failure("The disc is not a recognizable 3DO image.");
            }

            return await LoadFromHashAsync(gameHash, settings, httpClient, log, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or NotSupportedException
            or InvalidDataException
            or DiscImageException)
        {
            log.Debug($"RetroAchievements progress could not read {discPath}.", exception);
            return Failure($"The disc could not be read: {exception.Message}");
        }
    }

    /// <summary>Loads progress from an already-computed 3DO hash.</summary>
    /// <param name="gameHash">32-character RetroAchievements disc hash.</param>
    /// <param name="settings">RetroAchievements account settings.</param>
    /// <param name="httpClient">Optional HTTP client for tests.</param>
    /// <param name="logger">Optional logger; defaults to a no-op logger.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Progress or a descriptive failure.</returns>
    public static async Task<LibraryAchievementProgress> LoadFromHashAsync(
        string gameHash,
        RetroAchievementsSettings settings,
        HttpClient? httpClient = null,
        IAppLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameHash);
        IAppLogger log = logger ?? NullAppLogger.Instance;
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.Enabled)
        {
            return Failure("RetroAchievements is disabled in Configuration.");
        }

        if (string.IsNullOrWhiteSpace(settings.Username) || string.IsNullOrWhiteSpace(settings.ApiToken))
        {
            return Failure("Sign in from Configuration > RetroAchievements first.");
        }

        try
        {
            using var client = new RetroAchievementsClient(settings.Host, httpClient, logger: log);
            RaGameIdResult game = await client.ResolveHashAsync(gameHash, cancellationToken)
                .ConfigureAwait(false);
            if (!game.Success || game.GameId == 0)
            {
                return Failure(string.IsNullOrWhiteSpace(game.Error)
                    ? "RetroAchievements does not recognize this disc."
                    : game.Error);
            }

            RaGameData? data = await client
                .FetchGameAsync(game.GameId, settings.Username, settings.ApiToken, cancellationToken)
                .ConfigureAwait(false);
            if (data is null)
            {
                return Failure("RetroAchievements game data could not be loaded.");
            }

            RaUserUnlocksResult unlocks = await client
                .FetchUserUnlocksAsync(
                    game.GameId,
                    settings.Username,
                    settings.ApiToken,
                    settings.Hardcore,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!unlocks.Success)
            {
                return Failure(string.IsNullOrWhiteSpace(unlocks.Error)
                    ? "RetroAchievements unlocks could not be loaded."
                    : unlocks.Error);
            }

            RaAchievement[] official = data.Achievements
                .Where(achievement => achievement.IsOfficial)
                .ToArray();
            var unlockedIds = new HashSet<uint>(unlocks.AchievementIds);
            var unlocked = official.Count(achievement => unlockedIds.Contains(achievement.Id));
            var totalPoints = official.Aggregate(0u, (sum, achievement) => sum + achievement.Points);
            var unlockedPoints = official
                .Where(achievement => unlockedIds.Contains(achievement.Id))
                .Aggregate(0u, (sum, achievement) => sum + achievement.Points);
            return new LibraryAchievementProgress(
                Success: true,
                GameTitle: data.Title,
                GameId: game.GameId,
                TotalAchievements: official.Length,
                UnlockedAchievements: unlocked,
                TotalPoints: totalPoints,
                UnlockedPoints: unlockedPoints,
                Error: string.Empty);
        }
        catch (Exception exception) when (exception is HttpRequestException
            or IOException
            or InvalidDataException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            log.Debug("RetroAchievements progress request failed.", exception);
            return Failure($"RetroAchievements is unavailable: {exception.Message}");
        }
    }

    private static LibraryAchievementProgress Failure(string error)
    {
        return new LibraryAchievementProgress(
            Success: false,
            GameTitle: string.Empty,
            GameId: 0,
            TotalAchievements: 0,
            UnlockedAchievements: 0,
            TotalPoints: 0,
            UnlockedPoints: 0,
            Error: error);
    }
}
