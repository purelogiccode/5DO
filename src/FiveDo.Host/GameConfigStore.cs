using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;
using FiveDo.Platform;
using FiveDo.Storage;
using FiveDo.Video;

namespace FiveDo.Host;

/// <summary>Identifies the bundled recommendation revision recorded in a user config file.</summary>
internal readonly record struct GameConfigSeedMarker(int Revision, string? RecommendationHash);

/// <summary>One pending per-game configuration file change.</summary>
/// <param name="Path">Destination file path.</param>
/// <param name="Json">Serialized replacement contents.</param>
/// <param name="Existed">Whether the file existed when the plan was prepared.</param>
/// <param name="PreviousJson">Previous file contents when readable; null for a new or unreadable file.</param>
internal sealed record GameConfigChange(
    string Path,
    string Json,
    bool Existed,
    string? PreviousJson);

/// <summary>Prepared per-game configuration writes and the baselines to apply on success.</summary>
/// <param name="TargetDirectory">Absolute configuration directory.</param>
/// <param name="UpdatedBaselines">Baselines to record after a successful save.</param>
/// <param name="Changes">Ordered file changes to write.</param>
/// <param name="FileIds">All game IDs represented by the settings object.</param>
internal sealed record GameConfigSavePlan(
    string TargetDirectory,
    Dictionary<string, GameConfigDocument> UpdatedBaselines,
    IReadOnlyList<GameConfigChange> Changes,
    IReadOnlyList<string> FileIds);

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

    /// <summary>Gets or sets override keys the user explicitly cleared, preventing seed updates from restoring them.</summary>
    public List<string>? ClearedOverrides { get; set; }

    /// <summary>Gets or sets the user's per-game overrides.</summary>
    public GameSettingsOverride? Overrides { get; set; }

    /// <summary>Gets or sets the user's saved full game profile.</summary>
    public GameProfile? Profile { get; set; }

    /// <summary>Gets or sets the user's per-game controller binding profile.</summary>
    public InputProfile? InputProfile { get; set; }

    /// <summary>Gets or sets the game's saved disc-patch profile.</summary>
    public DiscPatchProfile? DiscPatchProfile { get; set; }

    /// <summary>Gets or sets unrecognized properties preserved for forward compatibility.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    /// <summary>Gets or sets a value indicating whether the file was written by a newer schema.</summary>
    [JsonIgnore]
    internal bool IsNewerSchema { get; set; }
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

    /// <summary>Gets or sets full per-game documents embedded in a self-contained settings export.</summary>
    public IDictionary<string, GameConfigDocument>? GameConfigs { get; set; }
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

    private static readonly Dictionary<string, GameTuningRecommendation[]> LegacyUnmarkedRecommendations =
        new Dictionary<string, GameTuningRecommendation[]>(StringComparer.Ordinal)
        {
            // Early 1.27 snapshots shipped these Eye of Typhoon seeds before seedRevision
            // tracking existed. The right-edge crop was widened to 9 and the bottom crop
            // later adjusted to 6 after frame captures showed the stale strip extents.
            ["11E49BBD"] =
            [
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 4, 4)),
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 9, 4)),
            ],
            ["52B81082"] =
            [
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 4, 4)),
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 9, 4)),
            ],
            ["F172CAB6"] =
            [
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 4, 4)),
                new GameTuningRecommendation(Overscan: new CropInsets(4, 0, 9, 4)),
            ],
        };

    internal static string GetDirectoryForSettingsPath(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        var directory = Path.GetDirectoryName(Path.GetFullPath(settingsPath));
        return Path.Combine(directory ?? string.Empty, DirectoryName);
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

    internal static void EnsureSeeded(
        string userDirectory,
        string? seedDirectory = null,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userDirectory);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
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
            LogWarning(exception, "Could not create the per-game config directory {Path}.", userDirectory, log);
            return;
        }

        IReadOnlyList<string> sourcePaths;
        try
        {
            sourcePaths = Directory
                .EnumerateFiles(sourceDirectory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            LogWarning(exception, "Could not enumerate bundled per-game config directory {Path}.", sourceDirectory, log);
            return;
        }

        bool sameDirectory = PathsEqual(userDirectory, sourceDirectory);
        foreach (string sourcePath in sourcePaths)
        {
            try
            {
                string fallbackId = Path.GetFileNameWithoutExtension(sourcePath);
                GameConfigDocument source = ReadDocument(sourcePath, fallbackId);
                if (source.IsNewerSchema)
                {
                    continue;
                }

                int sourceRevision = source.SeedRevision ?? 1;
                source.SeedRevision = sourceRevision;
                source.SeedRecommendationHash = ComputeRecommendationHash(source.Recommended);
                string targetPath = GetConfigPath(userDirectory, source.GameId);
                if (!File.Exists(targetPath))
                {
                    _ = WriteDocument(userDirectory, source, log);
                    continue;
                }

                GameConfigDocument existing = ReadDocument(targetPath, source.GameId);
                if (existing.IsNewerSchema)
                {
                    continue;
                }

                if (existing.SeedRevision is null && existing.SeedRecommendationHash is null)
                {
                    if (sameDirectory)
                    {
                        // Portable mode uses the user's folder as the seed source; never
                        // stamp seed markers onto a custom file that has no markers.
                        continue;
                    }

                    // Unmarked user files predate seed tracking. Upgrade only files whose
                    // recommendation exactly matches a known pre-release seed value or the
                    // current seed; preserve all other sections and leave custom unmarked
                    // files untouched.
                    bool matchesLegacy = LegacyUnmarkedRecommendations.TryGetValue(
                        existing.GameId,
                        out GameTuningRecommendation[]? legacy)
                        && legacy.Any(candidate => existing.Recommended == candidate);
                    bool matchesCurrent = source.Recommended is not null
                        && existing.Recommended == source.Recommended;
                    if (source.Recommended is not null && (matchesLegacy || matchesCurrent))
                    {
                        existing.Recommended = source.Recommended;
                        _ = MergeSeedOverrides(existing, source);
                        existing.SeedRevision = sourceRevision;
                        existing.SeedRecommendationHash = source.SeedRecommendationHash;
                        _ = WriteDocument(userDirectory, existing, log);
                    }

                    continue;
                }

                if ((existing.SeedRevision ?? 0) >= sourceRevision)
                {
                    if (existing.SeedRevision == sourceRevision
                        && string.IsNullOrWhiteSpace(existing.SeedRecommendationHash))
                    {
                        // Portable installs use the shipped seed files as the user's initial
                        // files; stamp the hash without replacing the existing content.
                        existing.SeedRecommendationHash = source.SeedRecommendationHash;
                        _ = WriteDocument(userDirectory, existing, log);
                    }

                    continue;
                }

                bool legacyUnmarkedSeed =
                    string.IsNullOrWhiteSpace(existing.SeedRecommendationHash)
                    && LegacyUnmarkedRecommendations.TryGetValue(
                        existing.GameId,
                        out GameTuningRecommendation[]? legacyRecommendations)
                    && legacyRecommendations.Any(candidate => existing.Recommended == candidate);
                bool recommendationUntouched =
                    legacyUnmarkedSeed
                    || (existing.SeedRecommendationHash is not null
                        && string.Equals(
                            ComputeRecommendationHash(existing.Recommended),
                            existing.SeedRecommendationHash,
                            StringComparison.OrdinalIgnoreCase));
                if (recommendationUntouched)
                {
                    existing.Recommended = source.Recommended;
                }

                _ = MergeSeedOverrides(existing, source);
                existing.SeedRevision = sourceRevision;
                existing.SeedRecommendationHash = source.SeedRecommendationHash;
                _ = WriteDocument(userDirectory, existing, log);
            }
            catch (Exception exception) when (exception is JsonException
                or ArgumentException
                or IOException
                or UnauthorizedAccessException)
            {
                LogWarning(
                    exception,
                    "Could not seed per-game config file {Path}.",
                    sourcePath,
                    log);
            }
        }
    }

    internal static Dictionary<string, GameConfigDocument> LoadDocuments(string directory, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var documents = new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        if (!Directory.Exists(directory))
        {
            return documents;
        }

        IReadOnlyList<string> paths;
        try
        {
            paths = Directory
                .EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            LogWarning(exception, "Could not enumerate per-game config directory {Path}.", directory, log);
            return documents;
        }

        var canonicalFiles = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            try
            {
                GameConfigDocument document = ReadDocument(
                    path,
                    Path.GetFileNameWithoutExtension(path));
                if (document.IsNewerSchema)
                {
                    WarnNewerSchema(path, document.SchemaVersion, log);
                    TryBackupNewerSchemaFile(path, document.SchemaVersion, log);
                }

                bool canonical = string.Equals(
                    Path.GetFileName(path),
                    document.GameId + ".json",
                    StringComparison.OrdinalIgnoreCase);
                if (documents.TryGetValue(document.GameId, out _))
                {
                    bool existingCanonical = canonicalFiles.TryGetValue(document.GameId, out bool value) && value;
                    if (canonical && !existingCanonical)
                    {
                        documents[document.GameId] = document;
                        canonicalFiles[document.GameId] = true;
                    }

                    log.WithoutBugReport().Warning(
                        $"Duplicate per-game config file {path} for game {document.GameId} was skipped.");
                    continue;
                }

                documents[document.GameId] = document;
                canonicalFiles[document.GameId] = canonical;
            }
            catch (Exception exception) when (exception is JsonException
                or ArgumentException
                or IOException
                or UnauthorizedAccessException)
            {
                LogWarning(
                    exception,
                    "Per-game config file {Path} could not be loaded and was skipped.",
                    path,
                    log);
            }
        }

        return documents;
    }

    internal static void LoadInto(
        AppSettings settings,
        string directory,
        string? seedDirectory = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        Dictionary<string, GameConfigDocument> documents = LoadDocuments(directory, log);
        MigrateLegacySettings(settings, documents, directory, log);
        if (!string.IsNullOrWhiteSpace(seedDirectory))
        {
            EnsureSeeded(directory, seedDirectory, log);
            documents = LoadDocuments(directory, log);
        }

        ApplyDocuments(settings, documents);
        settings.GameConfigBaselines = new Dictionary<string, GameConfigDocument>(
            documents,
            StringComparer.Ordinal);
        settings.GameConfigLoadedDirectory = Path.GetFullPath(directory);
    }

    internal static bool SaveFromSettings(AppSettings settings, string directory, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        GameConfigSavePlan plan = PrepareSave(settings, directory, log);
        var written = new List<GameConfigChange>();
        foreach (GameConfigChange change in plan.Changes)
        {
            if (!WriteChange(change, log))
            {
                RollbackChanges(written, log);
                return false;
            }

            written.Add(change);
        }

        ApplyPlan(settings, plan);
        return true;
    }

    internal static GameConfigSavePlan PrepareSave(AppSettings settings, string directory, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        string targetDirectory = Path.GetFullPath(directory);
        bool sameDirectory = !string.IsNullOrWhiteSpace(settings.GameConfigLoadedDirectory)
            && PathsEqual(settings.GameConfigLoadedDirectory, targetDirectory);
        IDictionary<string, GameConfigDocument> previousBaselines = settings.GameConfigBaselines;
        var updatedBaselines = new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        var changes = new List<GameConfigChange>();
        var fileIds = new List<string>();
        foreach (string gameId in settings.EnumerateGameConfigIds().OrderBy(id => id, StringComparer.Ordinal))
        {
            fileIds.Add(gameId);
            previousBaselines.TryGetValue(gameId, out GameConfigDocument? baseline);
            GameConfigDocument document = BuildDocument(settings, gameId, baseline);
            if (sameDirectory && baseline is not null)
            {
                if (baseline.IsNewerSchema)
                {
                    updatedBaselines[gameId] = baseline;
                    continue;
                }

                if (string.Equals(
                        SerializeDocument(document),
                        SerializeDocument(baseline),
                        StringComparison.Ordinal))
                {
                    // The in-memory document is unchanged. Leave the file untouched so an
                    // external edit made through the config-file editor is not overwritten
                    // by an unrelated global settings save.
                    updatedBaselines[gameId] = baseline;
                    continue;
                }
            }

            string path = GetConfigPath(targetDirectory, gameId);
            if (!sameDirectory && File.Exists(path))
            {
                try
                {
                    GameConfigDocument onDisk = ReadDocument(path, gameId);
                    if (onDisk.IsNewerSchema)
                    {
                        WarnNewerSchema(path, onDisk.SchemaVersion, log);
                        TryBackupNewerSchemaFile(path, onDisk.SchemaVersion, log);
                        updatedBaselines[gameId] = onDisk;
                        continue;
                    }
                }
                catch (Exception exception) when (exception is JsonException
                    or ArgumentException
                    or IOException
                    or UnauthorizedAccessException)
                {
                    LogWarning(exception, "Existing per-game config file {Path} could not be inspected before saving.", path, log);
                }
            }

            string json = SerializeDocument(document);
            bool existed = File.Exists(path);
            string? previousJson = existed ? TryReadText(path, log) : null;
            if (existed && string.Equals(previousJson, json, StringComparison.Ordinal))
            {
                updatedBaselines[gameId] = document;
                continue;
            }

            changes.Add(new GameConfigChange(path, json, existed, previousJson));
            updatedBaselines[gameId] = document;
        }

        return new GameConfigSavePlan(targetDirectory, updatedBaselines, changes, fileIds);
    }

    internal static bool WriteChange(GameConfigChange change, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        try
        {
            if (File.Exists(change.Path)
                && string.Equals(File.ReadAllText(change.Path), change.Json, StringComparison.Ordinal))
            {
                return true;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not read per-game config file {Path} before saving.", change.Path, log);
        }

        return AtomicFile.WriteAllText(change.Path, change.Json, "per-game config file", log);
    }

    internal static bool RollbackChange(GameConfigChange change, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        try
        {
            if (!change.Existed)
            {
                if (File.Exists(change.Path))
                {
                    File.Delete(change.Path);
                }

                return true;
            }

            if (change.PreviousJson is null)
            {
                LogWarning(
                    new IOException("The previous per-game config contents could not be read."),
                    "Could not restore per-game config file {Path} after a failed settings save.",
                    change.Path,
                    log);
                return false;
            }

            return AtomicFile.WriteAllText(change.Path, change.PreviousJson, "per-game config rollback", log);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not restore per-game config file {Path} after a failed settings save.", change.Path, log);
            return false;
        }
    }

    internal static void RollbackChanges(IReadOnlyList<GameConfigChange> changes, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        for (var index = changes.Count - 1; index >= 0; index--)
        {
            _ = RollbackChange(changes[index], log);
        }
    }

    internal static void ApplyPlan(AppSettings settings, GameConfigSavePlan plan)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(plan);
        foreach (string gameId in plan.FileIds)
        {
            settings.GameConfigFileIds.Add(gameId);
        }

        settings.GameConfigBaselines = new Dictionary<string, GameConfigDocument>(
            plan.UpdatedBaselines,
            StringComparer.Ordinal);
        settings.GameConfigLoadedDirectory = plan.TargetDirectory;
    }

    private static string? TryReadText(string path, IAppLogger logger)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not read per-game config file {Path} before saving.", path, logger);
            return null;
        }
    }

    internal static bool EnsureDocument(
        AppSettings settings,
        string directory,
        string gameId,
        string? title = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        string id = AppSettings.NormalizeGameId(gameId);
        string targetDirectory = Path.GetFullPath(directory);
        string path = GetConfigPath(targetDirectory, id);
        if (File.Exists(path))
        {
            return true;
        }

        settings.GameConfigFileIds.Add(id);
        if (!string.IsNullOrWhiteSpace(title))
        {
            settings.SetGameConfigTitle(id, title);
        }

        if (!settings.TryGetGameConfigRecommendation(id, out _))
        {
            settings.SetGameConfigRecommendation(id, GameTuningRecommendations.ForGameId(id));
        }

        bool sameDirectory = !string.IsNullOrWhiteSpace(settings.GameConfigLoadedDirectory)
            && PathsEqual(settings.GameConfigLoadedDirectory, targetDirectory);
        GameConfigDocument? baseline = null;
        if (sameDirectory)
        {
            settings.GameConfigBaselines.TryGetValue(id, out baseline);
        }

        GameConfigDocument document = BuildDocument(settings, id, baseline);
        if (!WriteDocument(targetDirectory, document, log))
        {
            return false;
        }

        var updatedBaselines = sameDirectory
            ? new Dictionary<string, GameConfigDocument>(
                settings.GameConfigBaselines,
                StringComparer.Ordinal)
            : new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        updatedBaselines[id] = document;
        settings.GameConfigBaselines = updatedBaselines;
        settings.GameConfigLoadedDirectory = targetDirectory;
        return true;
    }

    private static GameConfigDocument BuildDocument(
        AppSettings settings,
        string gameId,
        GameConfigDocument? baseline)
    {
        GameProfile? profile = settings.GetGameProfile(gameId)?.Clone();
        GameSettingsOverride? overrides = BuildOverrides(settings, gameId);
        GameTuningRecommendation? recommended;
        if (!settings.TryGetGameConfigRecommendation(gameId, out recommended))
        {
            recommended = GameTuningRecommendations.ForGameId(gameId);
        }

        string? title = settings.GetGameConfigTitle(gameId);
        if (title is null && baseline is null)
        {
            title = GameDatabase.Default.FindById(gameId)?.Name
                ?? GameTuningRecommendations.TitleForGameId(gameId);
        }
        int? seedRevision = null;
        string? seedHash = null;
        if (settings.GameConfigSeedMarkers.TryGetValue(
                gameId,
                out GameConfigSeedMarker marker))
        {
            seedRevision = marker.Revision;
            seedHash = marker.RecommendationHash;
        }

        return new GameConfigDocument
        {
            SchemaVersion = CurrentSchemaVersion,
            GameId = gameId,
            Title = title,
            SeedRevision = seedRevision,
            SeedRecommendationHash = seedHash,
            Recommended = recommended,
            ClearedOverrides = settings.GameConfigClearedOverrides.TryGetValue(gameId, out HashSet<string>? cleared)
                && cleared.Count > 0
                ? cleared.OrderBy(key => key, StringComparer.OrdinalIgnoreCase).ToList()
                : null,
            Overrides = overrides,
            Profile = profile,
            InputProfile = settings.GetInputProfile(gameId)?.Clone(),
            DiscPatchProfile = settings.GetDiscPatchProfile(gameId)?.Clone(),
            ExtensionData = CopyExtensionData(baseline?.ExtensionData),
        };
    }

    private static Dictionary<string, JsonElement>? CopyExtensionData(
        Dictionary<string, JsonElement>? source)
    {
        return source is { Count: > 0 }
            ? new Dictionary<string, JsonElement>(source, StringComparer.Ordinal)
            : null;
    }

    private static bool PathsEqual(string left, string right)
    {
        return string.Equals(
            Path.GetFullPath(left),
            Path.GetFullPath(right),
            OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);
    }

    private static void MigrateLegacySettings(
        AppSettings settings,
        Dictionary<string, GameConfigDocument> documents,
        string directory,
        IAppLogger logger)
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
                if (existing.IsNewerSchema)
                {
                    continue;
                }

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
                else if (existing.Overrides is not null
                    && legacyOverrides is not null
                    && MergeMissingOverrides(existing.Overrides, legacyOverrides))
                {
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
                    _ = WriteDocument(directory, existing, logger);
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

            if (WriteDocument(directory, document, logger))
            {
                documents[gameId] = document;
            }
        }
    }

    private static bool MergeSeedOverrides(
        GameConfigDocument target,
        GameConfigDocument source)
    {
        if (source.Overrides is null)
        {
            return false;
        }

        HashSet<string>? cleared = target.ClearedOverrides is { Count: > 0 }
            ? new HashSet<string>(target.ClearedOverrides, StringComparer.OrdinalIgnoreCase)
            : null;
        if (target.Overrides is null)
        {
            target.Overrides = source.Overrides.Clone();
            ApplyClearedOverrideKeys(target.Overrides, cleared);
            if (target.Profile?.AudioSyncMilliseconds is not null)
            {
                target.Overrides.AudioSyncMilliseconds = null;
            }

            if (!target.Overrides.HasAny)
            {
                target.Overrides = null;
            }

            return target.Overrides is not null;
        }

        return MergeMissingOverrides(target.Overrides, source.Overrides, cleared, target.Profile);
    }

    private static void ApplyClearedOverrideKeys(GameSettingsOverride overrides, HashSet<string>? cleared)
    {
        if (cleared is null || cleared.Count == 0)
        {
            return;
        }

        if (cleared.Contains("renderer")) overrides.Renderer = null;
        if (cleared.Contains("output")) overrides.OutputResolution = null;
        if (cleared.Contains("filter")) overrides.Filter = null;
        if (cleared.Contains("aspect")) overrides.Aspect = null;
        if (cleared.Contains("custom-aspect")) overrides.CustomAspect = null;
        if (cleared.Contains("overscan")) overrides.Overscan = null;
        if (cleared.Contains("vsync")) overrides.Vsync = null;
        if (cleared.Contains("audio-device")) overrides.AudioDevice = null;
        if (cleared.Contains("volume")) overrides.AudioVolume = null;
        if (cleared.Contains("input-devices")) overrides.InputDevices.Clear();
        if (cleared.Contains("region")) overrides.Region = null;
        if (cleared.Contains("arm-timing")) overrides.ArmTiming = null;
        if (cleared.Contains("clio-timers")) overrides.ClioTimers = null;
        if (cleared.Contains("cel-timing")) overrides.CelTiming = null;
        if (cleared.Contains("cd-timing")) overrides.CdromTiming = null;
        if (cleared.Contains("cd-speed")) overrides.CdSpeed = null;
        if (cleared.Contains("cpu-clock")) overrides.CpuClockMultiplier = null;
        if (cleared.Contains("memory")) overrides.MemoryConfiguration = null;
        if (cleared.Contains("cpu-backend")) overrides.CpuBackend = null;
        if (cleared.Contains("random-seed"))
        {
            overrides.RandomSeedOverride = false;
            overrides.RandomSeed = null;
        }

        if (cleared.Contains("fix-mode")) overrides.FixMode = null;
        if (cleared.Contains("high-res")) overrides.HighResolution = null;
        if (cleared.Contains("true-2x")) overrides.TrueHighResolution = null;
        if (cleared.Contains("deinterlace")) overrides.Deinterlace = null;
        if (cleared.Contains("opera-dipir")) overrides.OperaDipir = null;
        if (cleared.Contains("opera-soft-reset")) overrides.OperaSoftReset = null;
        if (cleared.Contains("swi-hle")) overrides.SwiHle = null;
        if (cleared.Contains("cd-volume")) overrides.CdAudioVolume = null;
        if (cleared.Contains("cd-mute")) overrides.CdAudioMuted = null;
        if (cleared.Contains("run-ahead")) overrides.RunAheadFrames = null;
        if (cleared.Contains("frame-delay")) overrides.FrameDelayFrames = null;
        if (cleared.Contains("vrr")) overrides.Vrr = null;
        if (cleared.Contains("audio-sync")) overrides.AudioSyncMilliseconds = null;
        if (cleared.Contains("nvram-storage")) overrides.NvramStorageMode = null;
        if (cleared.Contains("nvram-version")) overrides.NvramVersion = null;
        if (cleared.Contains("active-input-devices")) overrides.ActiveInputDevices = null;
        if (cleared.Contains("bios")) overrides.BiosMd5 = null;
    }

    private static bool MergeMissingOverrides(
        GameSettingsOverride target,
        GameSettingsOverride source,
        HashSet<string>? cleared = null,
        GameProfile? profile = null)
    {
        var changed = false;
        if (target.Renderer is null && source.Renderer is not null)
        {
            target.Renderer = source.Renderer;
            changed = true;
        }

        if (target.OutputResolution is null && source.OutputResolution is not null)
        {
            target.OutputResolution = source.OutputResolution;
            changed = true;
        }

        if (target.Filter is null && source.Filter is not null)
        {
            target.Filter = source.Filter;
            changed = true;
        }

        if (target.Aspect is null && source.Aspect is not null)
        {
            target.Aspect = source.Aspect;
            changed = true;
        }

        if (target.CustomAspect is null && source.CustomAspect is not null)
        {
            target.CustomAspect = source.CustomAspect;
            changed = true;
        }

        if (target.Overscan is null && source.Overscan is not null)
        {
            target.Overscan = source.Overscan;
            changed = true;
        }

        if (target.Vsync is null && source.Vsync is not null)
        {
            target.Vsync = source.Vsync;
            changed = true;
        }

        if (target.AudioDevice is null && source.AudioDevice is not null)
        {
            target.AudioDevice = source.AudioDevice;
            changed = true;
        }

        if (target.AudioVolume is null && source.AudioVolume is not null)
        {
            target.AudioVolume = source.AudioVolume;
            changed = true;
        }

        if (target.InputDevices.Count == 0 && source.InputDevices.Count > 0)
        {
            target.InputDevices = new List<string>(source.InputDevices);
            changed = true;
        }

        if (target.ArmTiming is null && source.ArmTiming is not null)
        {
            target.ArmTiming = source.ArmTiming;
            changed = true;
        }

        if (target.ClioTimers is null && source.ClioTimers is not null)
        {
            target.ClioTimers = source.ClioTimers;
            changed = true;
        }

        if (target.CelTiming is null && source.CelTiming is not null)
        {
            target.CelTiming = source.CelTiming;
            changed = true;
        }

        if (target.CdromTiming is null && source.CdromTiming is not null)
        {
            target.CdromTiming = source.CdromTiming;
            changed = true;
        }

        if (target.CdSpeed is null && source.CdSpeed is not null)
        {
            target.CdSpeed = source.CdSpeed;
            changed = true;
        }

        if (target.CpuClockMultiplier is null && source.CpuClockMultiplier is not null)
        {
            target.CpuClockMultiplier = source.CpuClockMultiplier;
            changed = true;
        }

        if (target.MemoryConfiguration is null && source.MemoryConfiguration is not null)
        {
            target.MemoryConfiguration = source.MemoryConfiguration;
            changed = true;
        }

        if (target.CpuBackend is null && source.CpuBackend is not null)
        {
            target.CpuBackend = source.CpuBackend;
            changed = true;
        }

        if (!target.RandomSeedOverride
            && target.RandomSeed is null
            && (source.RandomSeedOverride || source.RandomSeed is not null))
        {
            target.RandomSeedOverride = source.RandomSeedOverride;
            target.RandomSeed = source.RandomSeed;
            changed = true;
        }

        if (target.Region is null && source.Region is not null)
        {
            target.Region = source.Region;
            changed = true;
        }

        if (target.FixMode is null && source.FixMode is not null)
        {
            target.FixMode = source.FixMode;
            changed = true;
        }

        if (target.HighResolution is null && source.HighResolution is not null)
        {
            target.HighResolution = source.HighResolution;
            changed = true;
        }

        if (target.TrueHighResolution is null && source.TrueHighResolution is not null)
        {
            target.TrueHighResolution = source.TrueHighResolution;
            changed = true;
        }

        if (target.Deinterlace is null && source.Deinterlace is not null)
        {
            target.Deinterlace = source.Deinterlace;
            changed = true;
        }

        if (target.OperaDipir is null && source.OperaDipir is not null)
        {
            target.OperaDipir = source.OperaDipir;
            changed = true;
        }

        if (target.OperaSoftReset is null && source.OperaSoftReset is not null)
        {
            target.OperaSoftReset = source.OperaSoftReset;
            changed = true;
        }

        if (target.SwiHle is null && source.SwiHle is not null)
        {
            target.SwiHle = source.SwiHle;
            changed = true;
        }

        if (target.CdAudioVolume is null && source.CdAudioVolume is not null)
        {
            target.CdAudioVolume = source.CdAudioVolume;
            changed = true;
        }

        if (target.CdAudioMuted is null && source.CdAudioMuted is not null)
        {
            target.CdAudioMuted = source.CdAudioMuted;
            changed = true;
        }

        if (target.RunAheadFrames is null && source.RunAheadFrames is not null)
        {
            target.RunAheadFrames = source.RunAheadFrames;
            changed = true;
        }

        if (target.FrameDelayFrames is null && source.FrameDelayFrames is not null)
        {
            target.FrameDelayFrames = source.FrameDelayFrames;
            changed = true;
        }

        if (target.Vrr is null && source.Vrr is not null)
        {
            target.Vrr = source.Vrr;
            changed = true;
        }

        if (target.AudioSyncMilliseconds is null
            && source.AudioSyncMilliseconds is not null
            && (cleared is null || !cleared.Contains("audio-sync"))
            && profile?.AudioSyncMilliseconds is null)
        {
            target.AudioSyncMilliseconds = source.AudioSyncMilliseconds;
            changed = true;
        }

        if (target.NvramStorageMode is null && source.NvramStorageMode is not null)
        {
            target.NvramStorageMode = source.NvramStorageMode;
            changed = true;
        }

        if (target.NvramVersion is null && source.NvramVersion is not null)
        {
            target.NvramVersion = source.NvramVersion;
            changed = true;
        }

        if (target.ActiveInputDevices is null && source.ActiveInputDevices is not null)
        {
            target.ActiveInputDevices = source.ActiveInputDevices;
            changed = true;
        }

        if (target.BiosMd5 is null && source.BiosMd5 is not null)
        {
            target.BiosMd5 = source.BiosMd5;
            changed = true;
        }

        return changed;
    }

    private static void ApplyDocuments(
        AppSettings settings,
        Dictionary<string, GameConfigDocument> documents)
    {
        foreach ((var gameId, GameConfigDocument document) in documents
                     .OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            settings.GameConfigFileIds.Add(gameId);
            if (document.SeedRevision is { } seedRevision)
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
            if (document.ClearedOverrides is { Count: > 0 })
            {
                settings.GameConfigClearedOverrides[gameId] = new HashSet<string>(
                    document.ClearedOverrides,
                    StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                settings.GameConfigClearedOverrides.Remove(gameId);
            }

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

    internal static LegacyPerGameSettingsData BuildLegacyExport(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var overrides = new Dictionary<string, GameSettingsOverride>(StringComparer.Ordinal);
        foreach (string gameId in settings.EnumerateLegacyGameConfigIds())
        {
            if (BuildOverrides(settings, gameId) is { } value)
            {
                overrides[gameId] = value;
            }
        }

        var documents = new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        foreach (string gameId in settings.EnumerateGameConfigIds().OrderBy(id => id, StringComparer.Ordinal))
        {
            settings.GameConfigBaselines.TryGetValue(gameId, out GameConfigDocument? baseline);
            documents[gameId] = BuildDocument(settings, gameId, baseline);
        }

        return new LegacyPerGameSettingsData
        {
            BiosOverrides = new Dictionary<string, string>(settings.BiosOverrides, StringComparer.Ordinal),
            FixModeOverrides = new Dictionary<string, FixMode>(settings.FixModeOverrides, StringComparer.Ordinal),
            FilterOverrides = new Dictionary<string, VideoFilter>(settings.FilterOverrides, StringComparer.Ordinal),
            RegionOverrides = new Dictionary<string, VideoRegion>(settings.RegionOverrides, StringComparer.Ordinal),
            InputDeviceOverrides = settings.InputDeviceOverrides.ToDictionary(
                pair => pair.Key,
                pair => (IList<string>)new List<string>(pair.Value),
                StringComparer.Ordinal),
            GameProfiles = settings.GameProfiles.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Clone(),
                StringComparer.Ordinal),
            GameOverrides = overrides,
            InputProfiles = new Dictionary<string, InputProfile>(settings.InputProfiles, StringComparer.Ordinal),
            DiscPatchProfiles = new Dictionary<string, DiscPatchProfile>(
                settings.DiscPatchProfiles,
                StringComparer.Ordinal),
            GameConfigs = documents,
        };
    }

    internal static void ApplyExportedDocuments(
        AppSettings settings,
        IDictionary<string, GameConfigDocument>? documents)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (documents is null || documents.Count == 0)
        {
            return;
        }

        var normalized = new Dictionary<string, GameConfigDocument>(StringComparer.Ordinal);
        foreach ((string gameId, GameConfigDocument document) in documents)
        {
            if (document is null || string.IsNullOrWhiteSpace(gameId))
            {
                continue;
            }

            NormalizeDocument(document, gameId);
            normalized[document.GameId] = document;
        }

        ApplyDocuments(settings, normalized);
        settings.GameConfigBaselines = new Dictionary<string, GameConfigDocument>(
            normalized,
            StringComparer.Ordinal);
        settings.GameConfigLoadedDirectory = null;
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
        document.GameId = AppSettings.NormalizeGameId(rawGameId);
        if (document.GameId.Length == 0)
        {
            throw new ArgumentException("The game ID is empty.", nameof(fallbackGameId));
        }
        if (document.SchemaVersion > CurrentSchemaVersion)
        {
            document.IsNewerSchema = true;
        }
        else
        {
            document.SchemaVersion = CurrentSchemaVersion;
        }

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
        if (document.ClearedOverrides is { } clearedOverrides)
        {
            List<string> normalizedCleared = clearedOverrides
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Select(key => key.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            document.ClearedOverrides = normalizedCleared.Count == 0 ? null : normalizedCleared;
        }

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

    private static bool WriteDocument(
        string directory,
        GameConfigDocument document,
        IAppLogger logger)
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
            LogWarning(exception, "Could not read per-game config file {Path} before saving.", path, logger);
        }

        return AtomicFile.WriteAllText(path, json, "per-game config file", logger);
    }

    private static string NormalizeFileGameId(string gameId)
    {
        string normalized = AppSettings.NormalizeGameId(gameId);
        if (normalized.Length == 0)
        {
            throw new ArgumentException("The game ID is empty.", nameof(gameId));
        }

        return normalized;
    }

    internal static void PruneStaleFiles(
        string directory,
        IReadOnlyList<string> keepIds,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (!Directory.Exists(directory))
        {
            return;
        }

        var keepIdsSet = new HashSet<string>(
            keepIds.Select(id => NormalizeFileGameId(id)),
            StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string path in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                if (keepIdsSet.Contains(stem))
                {
                    continue;
                }

                GameConfigDocument document;
                try
                {
                    document = ReadDocument(path, stem);
                }
                catch (Exception exception) when (exception is JsonException
                    or ArgumentException
                    or IOException
                    or UnauthorizedAccessException)
                {
                    log.Debug(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Unparseable per-game config file {path} was left untouched during cleanup."),
                        exception);
                    continue;
                }

                if (document.IsNewerSchema)
                {
                    continue;
                }

                string documentId;
                try
                {
                    documentId = NormalizeFileGameId(document.GameId);
                }
                catch (ArgumentException)
                {
                    continue;
                }

                if (keepIdsSet.Contains(documentId))
                {
                    continue;
                }

                try
                {
                    File.Delete(path);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    LogWarning(exception, "Stale per-game config file {Path} could not be removed.", path, log);
                }
            }
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            LogWarning(exception, "Could not enumerate per-game config directory {Path} for cleanup.", directory, log);
        }
    }

    private static string TrimToEmpty(string? value) => value?.Trim() ?? string.Empty;

    private static void WarnNewerSchema(string path, int version, IAppLogger logger)
    {
        logger.WithoutBugReport().Warning(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Per-game config file {path} uses schema version {version}; this build supports version {CurrentSchemaVersion}. The original is preserved as {path}.v{version.ToString(CultureInfo.InvariantCulture)}.bak."));
    }

    private static void TryBackupNewerSchemaFile(string path, int version, IAppLogger logger)
    {
        try
        {
            File.Copy(
                path,
                $"{path}.v{version.ToString(CultureInfo.InvariantCulture)}.bak",
                overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWarning(exception, "Could not back up newer per-game config file {Path}.", path, logger);
        }
    }

    private static void LogWarning(
        Exception exception,
        string message,
        string path,
        IAppLogger logger)
    {
        logger.WithoutBugReport().Warning(
            message.Replace("{Path}", path, StringComparison.Ordinal),
            exception);
    }
}
