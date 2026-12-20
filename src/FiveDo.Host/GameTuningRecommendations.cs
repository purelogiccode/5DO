using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>Curated per-game machine and presentation recommendations.</summary>
/// <param name="ArmTiming">Recommended ARM timing, or null to keep the global value.</param>
/// <param name="CelTiming">Recommended CEL timing, or null to keep the global value.</param>
/// <param name="Overscan">Recommended native-pixel presentation crop, or null to keep the global value.</param>
public sealed record GameTuningRecommendation(
    ArmTimingMode? ArmTiming = null,
    CelTimingMode? CelTiming = null,
    CropInsets? Overscan = null);

/// <summary>
/// Curated per-game recommendations loaded from the bundled per-game JSON setting files
/// under <c>game-configs/</c> and keyed by the 4DO eight-character game ID.
/// </summary>
/// <remarks>
/// Each bundled file describes one game ID, the titles it covers, and the recommended
/// settings. When a user config file exists under the settings directory, its editable
/// <c>recommended</c> section is authoritative for that game. Recommendations are
/// auto-applied only when <see cref="AppSettings.AutoGameFixes"/> is enabled and the game
/// has no explicit per-game profile; the Compatibility panel can also persist them as a
/// profile. Global timing defaults stay FreeDO-compatible.
/// </remarks>
public static class GameTuningRecommendations
{
    private static readonly Entry[] Entries = LoadBundled();
    private static readonly Dictionary<string, GameTuningRecommendation> ById = BuildById(Entries);

    /// <summary>Gets the bundled seed directory next to the application.</summary>
    internal static string BundledDirectoryPath => GameConfigStore.GetApplicationSeedDirectory();

    /// <summary>Finds the recommendation for a 4DO game ID.</summary>
    /// <param name="gameId">Game ID, case-insensitive. A full MD5 is truncated to eight characters.</param>
    /// <returns>The matching recommendation, or null when the title keeps the global values.</returns>
    public static GameTuningRecommendation? ForGameId(string? gameId)
    {
        var normalized = NormalizeGameId(gameId);
        return normalized.Length == 0 ? null : ById.GetValueOrDefault(normalized);
    }

    /// <summary>Finds the recommendation for a compatibility-catalog title.</summary>
    /// <param name="title">Catalog title, such as "AutoBahn Tokio".</param>
    /// <returns>The matching recommendation, or null when the title keeps the global values.</returns>
    public static GameTuningRecommendation? ForTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var trimmed = title.Trim();
        foreach (Entry entry in Entries)
        {
            foreach (var match in entry.TitleMatches)
            {
                if (trimmed.Contains(match, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Recommendation;
                }
            }
        }

        return null;
    }

    /// <summary>Gets the bundled display title for a game ID, when one exists.</summary>
    internal static string? TitleForGameId(string? gameId)
    {
        var normalized = NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            return null;
        }

        foreach (Entry entry in Entries)
        {
            foreach (var id in entry.GameIds)
            {
                if (string.Equals(id, normalized, StringComparison.Ordinal))
                {
                    return entry.Title;
                }
            }
        }

        return null;
    }

    /// <summary>Lists the bundled per-game config files loaded by the application.</summary>
    internal static IReadOnlyList<string> BundledFilePaths()
    {
        var files = new List<string>();
        if (!Directory.Exists(BundledDirectoryPath))
        {
            return files;
        }

        try
        {
            files.AddRange(Directory.EnumerateFiles(
                BundledDirectoryPath,
                "*.json",
                SearchOption.TopDirectoryOnly));
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException)
        {
            files.Clear();
        }

        files.Sort(StringComparer.Ordinal);
        return files;
    }

    private static Entry[] LoadBundled()
    {
        IAppLogger log = SerilogAppLogger.Create(LogCategory.Host);
        IReadOnlyList<string> paths = BundledFilePaths();
        if (paths.Count == 0)
        {
            return [];
        }

        var entries = new List<Entry>(paths.Count);
        foreach (string path in paths)
        {
            try
            {
                Entry? entry = ParseEntry(path);
                if (entry is not null)
                {
                    entries.Add(entry);
                }
            }
            catch (Exception exception) when (exception is JsonException
                or InvalidDataException
                or IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                // In portable mode the user-editable config directory is the same folder
                // as the bundled seeds. User-created or hand-edited files must not poison
                // this static initializer.
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Per-game config file {path} was skipped while loading curated recommendations."),
                    exception);
            }
        }

        return entries.ToArray();
    }

    private static Entry? ParseEntry(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!root.TryGetProperty("recommended", out JsonElement recommendedElement)
            || recommendedElement.ValueKind != JsonValueKind.Object)
        {
            // Ordinary user config files omit "recommended" when the game has no seed
            // or when the user removed the optional recommendation section.
            return null;
        }

        string fallbackId = Path.GetFileNameWithoutExtension(path);
        var rawGameId = root.TryGetProperty("gameId", out JsonElement gameIdElement)
            && gameIdElement.ValueKind == JsonValueKind.String
            ? gameIdElement.GetString() ?? fallbackId
            : fallbackId;
        var gameId = NormalizeGameId(rawGameId);
        if (gameId.Length == 0)
        {
            throw Invalid(path, "a non-empty 'gameId' is required.");
        }

        var title = root.TryGetProperty("title", out JsonElement titleElement)
            && titleElement.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(titleElement.GetString())
            ? titleElement.GetString()!.Trim()
            : gameId;
        List<string> titleMatches = ReadTitleMatches(root, title, path);

        ArmTimingMode? armTiming = ReadEnum<ArmTimingMode>(
            recommendedElement,
            "armTiming",
            path);
        CelTimingMode? celTiming = ReadEnum<CelTimingMode>(
            recommendedElement,
            "celTiming",
            path);
        CropInsets? overscan = ReadOverscan(recommendedElement, path);
        if (armTiming is null && celTiming is null && overscan is null)
        {
            throw Invalid(
                path,
                "'recommended' must define at least one of armTiming, celTiming, or overscan.");
        }

        return new Entry(
            title,
            [gameId],
            titleMatches,
            new GameTuningRecommendation(armTiming, celTiming, overscan));
    }

    private static List<string> ReadTitleMatches(
        JsonElement root,
        string title,
        string path)
    {
        if (!root.TryGetProperty("titleMatches", out JsonElement value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return [title];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Invalid(path, "'titleMatches' must be an array of strings.");
        }

        var matches = new List<string>();
        foreach (JsonElement item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(item.GetString()))
            {
                throw Invalid(path, "'titleMatches' entries must be non-empty strings.");
            }

            matches.Add(item.GetString()!.Trim());
        }

        return matches.Count == 0
            ? throw Invalid(path, "'titleMatches' must contain at least one title.")
            : matches;
    }

    private static T? ReadEnum<T>(JsonElement element, string property, string path)
        where T : struct, Enum
    {
        if (!element.TryGetProperty(property, out JsonElement value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid(path, $"'{property}' must be a string enum value.");
        }

        var text = value.GetString()?.Trim() ?? string.Empty;
        if (!Enum.TryParse(text, ignoreCase: true, out T parsed) || !Enum.IsDefined(parsed))
        {
            throw Invalid(
                path,
                $"'{text}' is not a valid {typeof(T).Name}. Supported values: "
                + string.Join(", ", Enum.GetNames<T>()) + ".");
        }

        return parsed;
    }

    private static CropInsets? ReadOverscan(JsonElement recommended, string path)
    {
        if (!recommended.TryGetProperty("overscan", out JsonElement value)
            || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(path, "'overscan' must be an object with left/top/right/bottom.");
        }

        int left = ReadCropEdge(value, "left", path);
        int top = ReadCropEdge(value, "top", path);
        int right = ReadCropEdge(value, "right", path);
        int bottom = ReadCropEdge(value, "bottom", path);
        return new CropInsets(left, top, right, bottom);
    }

    private static int ReadCropEdge(JsonElement overscan, string property, string path)
    {
        if (!overscan.TryGetProperty(property, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt32(out int pixels)
            || pixels < 0
            || pixels > CropInsets.MaxPixels)
        {
            throw Invalid(
                path,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"overscan '{property}' must be an integer between 0 and {CropInsets.MaxPixels}."));
        }

        return pixels;
    }

    private static Dictionary<string, GameTuningRecommendation> BuildById(Entry[] entries)
    {
        IAppLogger log = SerilogAppLogger.Create(LogCategory.Host);
        var byId = new Dictionary<string, GameTuningRecommendation>(StringComparer.Ordinal);
        foreach (Entry entry in entries)
        {
            foreach (var gameId in entry.GameIds)
            {
                if (!byId.TryAdd(gameId, entry.Recommendation))
                {
                    log.Debug(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Game ID {gameId} is listed by more than one per-game config file; the first entry is kept."));
                }
            }
        }

        return byId;
    }

    private static string NormalizeGameId(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return string.Empty;
        }

        var normalized = gameId.Trim().ToUpperInvariant();
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static InvalidDataException Invalid(string path, string message) =>
        new($"Invalid bundled per-game config file '{path}': {message}");

    private sealed class Entry
    {
        public Entry(
            string title,
            IReadOnlyList<string> gameIds,
            IReadOnlyList<string> titleMatches,
            GameTuningRecommendation recommendation)
        {
            Title = title;
            GameIds = gameIds;
            TitleMatches = titleMatches;
            Recommendation = recommendation;
        }

        public string Title { get; }

        public IReadOnlyList<string> GameIds { get; }

        public IReadOnlyList<string> TitleMatches { get; }

        public GameTuningRecommendation Recommendation { get; }
    }
}
