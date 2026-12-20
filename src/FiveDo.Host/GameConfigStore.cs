using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>Identifies the bundled recommendation revision recorded in a user config file.</summary>
internal readonly record struct GameConfigSeedMarker(int Revision, string RecommendationHash);

/// <summary>One user-editable per-game configuration file.</summary>
internal sealed class GameConfigDocument
{
    /// <summary>Gets or sets the per-game file schema version.</summary>
    public int SchemaVersion { get; set; } = GameConfigStore.CurrentSchemaVersion;

    /// <summary>Gets or sets the normalized 4DO game ID.</summary>
    public string GameId { get; set; } = string.Empty;

    /// <summary>Gets or sets the human-readable title recorded in the file.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets the bundled seed revision that last updated this file.</summary>
    public int? SeedRevision { get; set; }

    /// <summary>Gets or sets the hash of the bundled recommendation last seeded into this file.</summary>
    public string? SeedRecommendationHash { get; set; }

    /// <summary>Gets or sets the bundled special-game recommendation, applied when AutoGameFixes is enabled.</summary>
    public GameTuningRecommendation? Recommended { get; set; }

    /// <summary>Gets or sets the user's per-game overrides.</summary>
    public GameSettingsOverride? Overrides { get; set; }

    /// <summary>Gets or sets the user's saved full game profile.</summary>
    public GameProfile? Profile { get; set; }

    /// <summary>Gets or sets the user's per-game controller binding profile.</summary>
    public InputProfile? InputProfile { get; set; }

    /// <summary>Gets or sets the game's saved disc-patch profile.</summary>
    public DiscPatchProfile? DiscPatchProfile { get; set; }
}

/// <summary>Legacy per-game dictionaries read from older settings.json files.</summary>
internal sealed class LegacyPerGameSettingsData
{
    /// <summary>Gets or sets legacy BIOS overrides.</summary>
    public IDictionary<string, string>? BiosOverrides { get; set; }

    /// <summary>Gets or sets legacy fix-mode overrides.</summary>
    public IDictionary<string, FixMode>? FixModeOverrides { get; set; }

    /// <summary>Gets or sets legacy filter overrides.</summary>
    public IDictionary<string, VideoFilter>? FilterOverrides { get; set; }

    /// <summary>Gets or sets legacy region overrides.</summary>
    public IDictionary<string, VideoRegion>? RegionOverrides { get; set; }

    /// <summary>Gets or sets legacy input-device overrides.</summary>
    public IDictionary<string, IList<string>>? InputDeviceOverrides { get; set; }

    /// <summary>Gets or sets legacy full game profiles.</summary>
    public IDictionary<string, GameProfile>? GameProfiles { get; set; }

    /// <summary>Gets or sets legacy safe per-game overrides.</summary>
    public IDictionary<string, GameSettingsOverride>? GameOverrides { get; set; }

    /// <summary>Gets or sets legacy per-game controller binding profiles.</summary>
    public IDictionary<string, InputProfile>? InputProfiles { get; set; }

    /// <summary>Gets or sets legacy per-game disc-patch profiles.</summary>
    public IDictionary<string, DiscPatchProfile>? DiscPatchProfiles { get; set; }
}

/// <summary>Source-generated JSON metadata for per-game configuration files.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GameConfigDocument))]
[JsonSerializable(typeof(GameTuningRecommendation))]
internal sealed partial class GameConfigJsonContext : JsonSerializerContext;

/// <summary>
/// Loads, saves, and seeds the user-editable <c>game-configs/&lt;GAMEID&gt;.json</c> files.
/// </summary>
internal static class GameConfigStore
{
    internal const string DirectoryName = "game-configs";
    internal const int CurrentSchemaVersion = 1;

    internal static string GetDirectoryForSettingsPath(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath));
        return Path.Combine(directory ?? string.Empty, DirectoryName);
    }

    internal static string GetDirectoryForDataDirectory(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        return Path.Combine(Path.GetFullPath(dataDirectory), DirectoryName);
    }

    internal static string GetApplicationSeedDirectory() =>
        Path.Combine(PortablePaths.ApplicationDirectory, DirectoryName);

    internal static string GetConfigPath(string directory, string gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return Path.Combine(directory, NormalizeFileGameId(gameId) + ".json");
    }

    internal static string SerializeDocument(GameConfigDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, GameConfigJsonContext.Default.GameConfigDocument);
    }

    internal static string ComputeRecommendationHash(GameTuningRecommendation? recommendation)
    {
        string canonical = JsonSerializer.Serialize(
            recommendation,
            GameConfigJsonContext.Default.GameTuningRecommendation);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(hash);
    }

    internal static GameConfigDocument DeserializeDocument(string json, string fallbackGameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        GameConfigDocument? document = JsonSerializer.Deserialize(
            json,
            GameConfigJsonContext.Default.GameConfigDocument);
        if (document is null)
        {
            throw new JsonException("The per-game configuration JSON was empty.");
        }

        return NormalizeDocument(document, fallbackGameId);
    }

    internal static void EnsureSeeded(string userDirectory, string? seedDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userDirectory);
        string sourceDirectory = string.IsNullOrWhiteSpace(seedDirectory)
            ? GetApplicationSeedDirectory()
            : seedDirectory;
        if (!Directory.Exists(sourceDirectory))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(userDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not create the per-game config directory {Path}.", userDirectory);
            return;
        }

        foreach (string sourcePath in Directory
                     .EnumerateFiles(sourceDirectory, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            try
            {
                string fallbackId = Path.GetFileNameWithoutExtension(sourcePath);
                GameConfigDocument source = ReadDocument(sourcePath, fallbackId);
                int sourceRevision = source.SeedRevision ?? 1;
                source.SeedRevision = sourceRevision;
                source.SeedRecommendationHash = ComputeRecommendationHash(source.Recommended);
                string targetPath = GetConfigPath(userDirectory, source.GameId);
                if (!File.Exists(targetPath))
                {
                    _ = WriteDocument(userDirectory, source);
                    continue;
                }

                GameConfigDocument existing = ReadDocument(targetPath, source.GameId);
                if (existing.SeedRevision is null && existing.SeedRecommendationHash is null)
                {
                    // Unmarked user files predate seed tracking; never rewrite them.
                    continue;
                }

                if ((existing.SeedRevision ?? 0) >= sourceRevision)
                {
                    continue;
                }

                bool recommendationUntouched =
                    !string.IsNullOrWhiteSpace(existing.SeedRecommendationHash)
                    && string.Equals(
                        ComputeRecommendationHash(existing.Recommended),
                        existing.SeedRecommendationHash,
                        StringComparison.OrdinalIgnoreCase);
                if (recommendationUntouched)
                {
                    existing.Recommended = source.Recommended;
                }

                existing.SeedRevision = sourceRevision;
                existing.SeedRecommendationHash = source.SeedRecommendationHash;
                _ = WriteDocument(userDirectory, existing);
            }
            catch (Exception exception) when (exception is JsonException
                or ArgumentException
                or IOException
                or UnauthorizedAccessException)
            {
                LogWarning(
                    exception,
                    "Could not seed per-game config file {Path}.",
                    sourcePath);
            }
        }
    }

    internal static Dictionary<string, GameConfigDocument> LoadDocuments(string directory)
    {
        var documents = new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        if (!Directory.Exists(directory))
        {
            return documents;
        }

        foreach (string path in Directory
                     .EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            try
            {
                GameConfigDocument document = ReadDocument(
                    path,
                    Path.GetFileNameWithoutExtension(path));
                documents[document.GameId] = document;
            }
            catch (Exception exception) when (exception is JsonException
                or ArgumentException
                or IOException
                or UnauthorizedAccessException)
            {
                LogWarning(
                    exception,
                    "Per-game config file {Path} could not be loaded and was skipped.",
                    path);
            }
        }

        return documents;
    }

    internal static void LoadInto(AppSettings settings, string directory, string? seedDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!string.IsNullOrWhiteSpace(seedDirectory))
        {
            EnsureSeeded(directory, seedDirectory);
        }

        Dictionary<string, GameConfigDocument> documents = LoadDocuments(directory);
        MigrateLegacySettings(settings, documents, directory);
        ApplyDocuments(settings, documents);
    }

    internal static bool SaveFromSettings(AppSettings settings, string directory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var saved = true;
        foreach (string gameId in settings.EnumerateGameConfigIds().OrderBy(id => id, StringComparer.Ordinal))
        {
            settings.GameConfigFileIds.Add(gameId);
            GameProfile? profile = settings.GetGameProfile(gameId)?.Clone();
            GameSettingsOverride? overrides = BuildOverrides(settings, gameId);
            GameTuningRecommendation? recommended;
            if (!settings.TryGetGameConfigRecommendation(gameId, out recommended))
            {
                recommended = GameTuningRecommendations.ForGameId(gameId);
            }

            string? title = settings.GetGameConfigTitle(gameId)
                ?? GameDatabase.Default.FindById(gameId)?.Name
                ?? GameTuningRecommendations.TitleForGameId(gameId);
            int? seedRevision = null;
            string? seedHash = null;
            if (settings.GameConfigSeedMarkers.TryGetValue(
                    gameId,
                    out GameConfigSeedMarker marker))
            {
                seedRevision = marker.Revision;
                seedHash = marker.RecommendationHash;
            }

            var document = new GameConfigDocument
            {
                SchemaVersion = CurrentSchemaVersion,
                GameId = gameId,
                Title = title,
                SeedRevision = seedRevision,
                SeedRecommendationHash = seedHash,
                Recommended = recommended,
                Overrides = overrides,
                Profile = profile,
                InputProfile = settings.GetInputProfile(gameId)?.Clone(),
                DiscPatchProfile = settings.GetDiscPatchProfile(gameId)?.Clone(),
            };
            if (!WriteDocument(directory, document))
            {
                saved = false;
            }
        }

        return saved;
    }

    private static void MigrateLegacySettings(
        AppSettings settings,
        Dictionary<string, GameConfigDocument> documents,
        string directory)
    {
        var legacyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string gameId in settings.EnumerateLegacyGameConfigIds())
        {
            legacyIds.Add(gameId);
        }

        foreach (string gameId in legacyIds.OrderBy(id => id, StringComparer.Ordinal))
        {
            GameProfile? legacyProfile = settings.GetGameProfile(gameId);
            GameSettingsOverride? legacyOverrides = BuildOverrides(settings, gameId);
            InputProfile? legacyInputProfile = settings.GetInputProfile(gameId);
            DiscPatchProfile? legacyDiscPatchProfile = settings.GetDiscPatchProfile(gameId);
            if (documents.TryGetValue(gameId, out GameConfigDocument? existing))
            {
                var changed = false;
                if (existing.Profile is null && legacyProfile is not null)
                {
                    existing.Profile = legacyProfile.Clone();
                    changed = true;
                }

                if (existing.Overrides is null && legacyOverrides is not null)
                {
                    existing.Overrides = legacyOverrides;
                    changed = true;
                }

                if (existing.InputProfile is null && legacyInputProfile is not null)
                {
                    existing.InputProfile = legacyInputProfile.Clone();
                    changed = true;
                }

                if (existing.DiscPatchProfile is null && legacyDiscPatchProfile is not null)
                {
                    existing.DiscPatchProfile = legacyDiscPatchProfile.Clone();
                    changed = true;
                }

                if (changed)
                {
                    _ = WriteDocument(directory, existing);
                }

                continue;
            }

            var document = new GameConfigDocument
            {
                SchemaVersion = CurrentSchemaVersion,
                GameId = gameId,
                Title = settings.GetGameConfigTitle(gameId)
                    ?? GameDatabase.Default.FindById(gameId)?.Name
                    ?? GameTuningRecommendations.TitleForGameId(gameId),
                Recommended = GameTuningRecommendations.ForGameId(gameId),
                Overrides = legacyOverrides,
                Profile = legacyProfile?.Clone(),
                InputProfile = legacyInputProfile?.Clone(),
                DiscPatchProfile = legacyDiscPatchProfile?.Clone(),
            };
            if (document.Recommended is null
                && document.Overrides is null
                && document.Profile is null
                && document.InputProfile is null
                && document.DiscPatchProfile is null)
            {
                continue;
            }

            if (WriteDocument(directory, document))
            {
                documents[gameId] = document;
            }
        }
    }

    private static void ApplyDocuments(
        AppSettings settings,
        Dictionary<string, GameConfigDocument> documents)
    {
        foreach ((var gameId, GameConfigDocument document) in documents
                     .OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            settings.GameConfigFileIds.Add(gameId);
            if (document.SeedRevision is { } seedRevision
                && !string.IsNullOrWhiteSpace(document.SeedRecommendationHash))
            {
                settings.GameConfigSeedMarkers[gameId] = new GameConfigSeedMarker(
                    seedRevision,
                    document.SeedRecommendationHash);
            }

            settings.SetGameConfigTitle(gameId, document.Title);
            settings.SetGameConfigRecommendation(gameId, document.Recommended);
            settings.SetGameProfile(gameId, document.Profile?.Clone());
            settings.SetInputProfile(gameId, document.InputProfile?.Clone());
            settings.SetDiscPatchProfile(gameId, document.DiscPatchProfile?.Clone());
            GameSettingsOverride? overrides = document.Overrides?.Clone();
            settings.SetGameSettingsOverride(gameId, overrides);
            settings.SetFilterOverride(gameId, overrides?.Filter);
            settings.SetRegionOverride(gameId, overrides?.Region);
            settings.SetFixModeOverride(gameId, overrides?.FixMode);
            settings.SetInputDeviceOverride(
                gameId,
                overrides is { InputDevices.Count: > 0 }
                    ? overrides.InputDevices.ToList()
                    : null);
            settings.SetBiosOverride(gameId, overrides?.BiosMd5);
        }
    }

    private static GameSettingsOverride? BuildOverrides(AppSettings settings, string gameId)
    {
        GameSettingsOverride merged = settings.GetGameSettingsOverride(gameId)?.Clone()
            ?? new GameSettingsOverride();
        if (merged.Filter is null)
        {
            merged.Filter = settings.GetFilterOverride(gameId);
        }

        if (merged.InputDevices.Count == 0
            && settings.GetInputDeviceOverride(gameId) is { Count: > 0 } devices)
        {
            merged.InputDevices = devices.ToList();
        }

        if (merged.Region is null)
        {
            merged.Region = settings.GetRegionOverride(gameId);
        }

        if (merged.FixMode is null)
        {
            merged.FixMode = settings.GetFixModeOverride(gameId);
        }

        string? legacyBiosOverride = settings.GetBiosOverride(gameId);
        if (merged.BiosMd5 is null && legacyBiosOverride is { Length: > 0 })
        {
            merged.BiosMd5 = legacyBiosOverride;
        }

        merged.Normalize();
        if (merged.BiosMd5 is null && legacyBiosOverride is { Length: > 0 })
        {
            // Legacy BiosOverrides accepted short identifiers as well as MD5 hashes.
            merged.BiosMd5 = legacyBiosOverride.Trim().ToUpperInvariant();
        }

        return merged.HasAny ? merged : null;
    }

    private static GameConfigDocument ReadDocument(string path, string fallbackGameId)
    {
        var json = File.ReadAllText(path);
        return DeserializeDocument(json, fallbackGameId);
    }

    private static GameConfigDocument NormalizeDocument(
        GameConfigDocument document,
        string fallbackGameId)
    {
        string rawGameId = string.IsNullOrWhiteSpace(document.GameId)
            ? fallbackGameId
            : document.GameId;
        document.GameId = NormalizeFileGameId(rawGameId);
        document.SchemaVersion = CurrentSchemaVersion;
        document.Title = string.IsNullOrWhiteSpace(document.Title)
            ? null
            : document.Title.Trim();
        if (document.SeedRevision is <= 0)
        {
            document.SeedRevision = null;
        }

        document.SeedRecommendationHash = string.IsNullOrWhiteSpace(document.SeedRecommendationHash)
            ? null
            : document.SeedRecommendationHash.Trim().ToLowerInvariant();

        if (document.Recommended is { } recommended)
        {
            ArmTimingMode? armTiming =
                recommended.ArmTiming is { } arm && Enum.IsDefined(arm) ? arm : null;
            CelTimingMode? celTiming =
                recommended.CelTiming is { } cel && Enum.IsDefined(cel) ? cel : null;
            CropInsets? overscan = recommended.Overscan?.Clamp();
            document.Recommended = armTiming is null && celTiming is null && overscan is null
                ? null
                : new GameTuningRecommendation(armTiming, celTiming, overscan);
        }

        if (document.Overrides is { } overrides)
        {
            string? originalBiosOverride = overrides.BiosMd5;
            overrides.Normalize();
            if (overrides.BiosMd5 is null && !string.IsNullOrWhiteSpace(originalBiosOverride))
            {
                // Keep the legacy per-game BIOS identifier form editable from older files.
                overrides.BiosMd5 = originalBiosOverride.Trim().ToUpperInvariant();
            }

            if (!overrides.HasAny)
            {
                document.Overrides = null;
            }
        }

        document.Profile?.Normalize();
        document.InputProfile?.Normalize();
        if (document.DiscPatchProfile is { } discPatch)
        {
            discPatch.GameName = TrimToEmpty(discPatch.GameName);
            discPatch.PatchPath = TrimToEmpty(discPatch.PatchPath);
            discPatch.OutputPath = TrimToEmpty(discPatch.OutputPath);
            discPatch.SourceSha256 = TrimToEmpty(discPatch.SourceSha256);
            discPatch.TargetSha256 = TrimToEmpty(discPatch.TargetSha256);
        }

        return document;
    }

    private static bool WriteDocument(string directory, GameConfigDocument document)
    {
        string path = GetConfigPath(directory, document.GameId);
        string json = SerializeDocument(document);
        try
        {
            if (File.Exists(path)
                && string.Equals(File.ReadAllText(path), json, StringComparison.Ordinal))
            {
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not read per-game config file {Path} before saving.", path);
        }

        return AtomicFile.WriteAllText(path, json, "per-game config file");
    }

    private static string NormalizeFileGameId(string gameId)
    {
        string normalized = AppSettings.NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("The game ID is empty.", nameof(gameId));
        }

        var safe = new char[normalized.Length];
        for (var index = 0; index < normalized.Length; index++)
        {
            char character = normalized[index];
            safe[index] = char.IsLetterOrDigit(character) || character is '-' or '_'
                ? character
                : '_';
        }

        return new string(safe);
    }

    private static string TrimToEmpty(string? value) => value?.Trim() ?? string.Empty;

    private static void LogWarning(Exception exception, string message, string path)
    {
        Serilog.Log.ForContext(BugReportSink.SuppressProperty, false).Warning(
            exception,
            "{ConfigWarning}: {Path}",
            message,
            path);
    }
}
