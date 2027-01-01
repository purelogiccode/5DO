using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>
/// Offline metadata for one disc. Records can be keyed by 4DO game ID, by full path, or both.
/// </summary>
public sealed class LibraryMetadataRecord
{
    /// <summary>Gets or sets the 4DO game ID this record describes.</summary>
    public string GameId { get; set; } = string.Empty;

    /// <summary>Gets or sets the full disc path this record describes.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Gets or sets an optional display title that overrides the database or file name.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the developer name.</summary>
    public string Developer { get; set; } = string.Empty;

    /// <summary>Gets or sets the publisher name.</summary>
    public string Publisher { get; set; } = string.Empty;

    /// <summary>Gets or sets the release year.</summary>
    public string ReleaseYear { get; set; } = string.Empty;

    /// <summary>Gets or sets the genre.</summary>
    public string Genre { get; set; } = string.Empty;

    /// <summary>Gets or sets the region codes.</summary>
    public string Regions { get; set; } = string.Empty;

    /// <summary>Gets or sets the supported player count.</summary>
    public int Players { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Gets user-attached media paths (manual, screenshots, music, or video files).
    /// </summary>
    /// <remarks>
    /// Attachments are metadata only. The emulator stores the absolute paths and never
    /// copies or modifies the referenced files.
    /// </remarks>
    public IList<string> Media { get; set; } = [];
}

/// <summary>Offline library metadata document.</summary>
public sealed class LibraryMetadata
{
    /// <summary>Current metadata schema version.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Gets or sets the schema version.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Gets the metadata records.</summary>
    public IList<LibraryMetadataRecord> Records { get; set; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    internal bool PreventOverwrite { get; set; }
}

/// <summary>
/// Applies optional offline metadata (Redump/No-Intro/IGDB/LaunchBox-style facts) to library
/// entries. The catalog is a plain JSON file so it works without a network connection and can be
/// generated or curated by external tools.
/// </summary>
public sealed class LibraryMetadataCatalog
{
    private readonly Dictionary<string, LibraryMetadataRecord> _byGameId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LibraryMetadataRecord> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly IAppLogger _logger;

    private LibraryMetadataCatalog(IAppLogger logger)
    {
        _logger = logger;
    }

    /// <summary>Gets an empty catalog.</summary>
    public static LibraryMetadataCatalog Empty { get; } = new(NullAppLogger.Instance);

    /// <summary>Loads a catalog from a JSON file.</summary>
    /// <param name="path">Metadata path. Defaults to <see cref="LibraryMetadataStore.DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The loaded catalog, or an empty catalog when the file is missing or invalid.</returns>
    public static LibraryMetadataCatalog Load(string? path = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? LibraryMetadataStore.DefaultPath;
        try
        {
            if (!File.Exists(resolved))
            {
                return Empty;
            }

            LibraryMetadata metadata = JsonSerializer.Deserialize(
                File.ReadAllText(resolved),
                LibraryMetadataJsonContext.Default.LibraryMetadata) ?? new LibraryMetadata();
            if (metadata.Version != LibraryMetadata.CurrentVersion)
            {
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Library metadata {resolved} has unsupported version {metadata.Version}; ignoring it."));
                return Empty;
            }

            var catalog = new LibraryMetadataCatalog(log);
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            foreach (LibraryMetadataRecord record in metadata.Records ?? [])
            {
                // JSON can deserialize null despite the non-nullable annotation.
                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (record is null)
                {
                    continue;
                }

                // JSON can deserialize a null list despite the non-nullable annotation.
                // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
                record.Media ??= [];
                LibraryMetadataStore.NormalizeRecord(record);
                catalog.Add(record);
            }

            return catalog;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library metadata {resolved} is unreadable; ignoring it."),
                exception);
            return Empty;
        }
    }

    /// <summary>Adds a record to the catalog. Later records replace earlier records with the same key.</summary>
    /// <param name="record">Metadata record.</param>
    public void Add(LibraryMetadataRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var gameId = NormalizeGameId(record.GameId);
        if (gameId.Length > 0)
        {
            _byGameId[gameId] = record;
        }

        if (!string.IsNullOrWhiteSpace(record.Path))
        {
            _byPath[NormalizePath(record.Path)] = record;
        }
    }

    /// <summary>Finds metadata for a disc, preferring the game ID over the path.</summary>
    /// <param name="gameId">4DO game ID.</param>
    /// <param name="path">Full disc path.</param>
    /// <returns>The matching record, or <see langword="null"/>.</returns>
    public LibraryMetadataRecord? Find(string? gameId, string path)
    {
        var normalizedId = NormalizeGameId(gameId);
        if (normalizedId.Length > 0 && _byGameId.TryGetValue(normalizedId, out LibraryMetadataRecord? byId))
        {
            return byId;
        }

        return string.IsNullOrWhiteSpace(path)
            ? null
            : _byPath.GetValueOrDefault(NormalizePath(path));
    }

    /// <summary>Applies metadata to a scanner entry.</summary>
    /// <param name="entry">Scanner entry.</param>
    /// <returns>The entry with any matching metadata applied.</returns>
    public GameLibraryEntry Apply(GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        LibraryMetadataRecord? record = Find(entry.GameId, entry.Path);
        if (record is null)
        {
            return entry;
        }

        return entry with
        {
            Name = string.IsNullOrWhiteSpace(record.Title) ? entry.Name : record.Title.Trim(),
            Developer = FirstNonEmpty(record.Developer, entry.Developer),
            Publisher = FirstNonEmpty(record.Publisher, entry.Publisher),
            ReleaseYear = FirstNonEmpty(record.ReleaseYear, entry.ReleaseYear),
            Genre = FirstNonEmpty(record.Genre, entry.Genre),
            Regions = FirstNonEmpty(record.Regions, entry.Regions),
            Players = record.Players > 0 ? record.Players : entry.Players,
            Description = FirstNonEmpty(record.Description, entry.Description),
        };
    }

    private static string FirstNonEmpty(string preferred, string fallback)
    {
        return string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();
    }

    private static string NormalizeGameId(string? gameId)
    {
        var normalized = gameId?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Using the unnormalized library metadata path {path}."),
                exception);
            return path;
        }
    }
}

/// <summary>Loads and saves offline library metadata.</summary>
public static class LibraryMetadataStore
{
    /// <summary>Gets the default metadata file path.</summary>
    public static string DefaultPath => Path.Combine(AppSettingsStore.DefaultDirectory, "library-metadata.json");

    /// <summary>Loads a metadata document.</summary>
    /// <param name="path">Metadata path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The loaded document, or an empty document when the file is missing or invalid.</returns>
    public static LibraryMetadata Load(string? path = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        try
        {
            if (!File.Exists(resolved))
            {
                return new LibraryMetadata();
            }

            LibraryMetadata metadata = JsonSerializer.Deserialize(
                File.ReadAllText(resolved),
                LibraryMetadataJsonContext.Default.LibraryMetadata) ?? new LibraryMetadata();
            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            metadata.Records ??= [];
            for (var index = metadata.Records.Count - 1; index >= 0; index--)
            {
                LibraryMetadataRecord record = metadata.Records[index];
                // JSON can deserialize null despite the non-nullable annotation.
                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (record is null)
                {
                    metadata.Records.RemoveAt(index);
                    continue;
                }

                NormalizeRecord(record);
            }

            return metadata;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library metadata {resolved} is unreadable; ignoring it."),
                exception);
            var fallback = new LibraryMetadata();
            fallback.PreventOverwrite = !AtomicFile.TryBackupUnreadableFile(resolved, "library metadata", log);
            return fallback;
        }
    }

    /// <summary>
    /// Repairs null strings and lists that JSON can produce despite the non-nullable
    /// annotations, so callers can use the record without null checks.
    /// </summary>
    /// <param name="record">Record to normalize.</param>
    internal static void NormalizeRecord(LibraryMetadataRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        // JSON can deserialize null despite the non-nullable annotations.
        // ReSharper disable NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        record.GameId ??= string.Empty;
        record.Path ??= string.Empty;
        record.Title ??= string.Empty;
        record.Developer ??= string.Empty;
        record.Publisher ??= string.Empty;
        record.ReleaseYear ??= string.Empty;
        record.Genre ??= string.Empty;
        record.Regions ??= string.Empty;
        record.Description ??= string.Empty;
        record.Media ??= [];
        // ReSharper restore NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
    }

    /// <summary>Adds or replaces the record for a game/path and saves the document.</summary>
    /// <param name="record">Record to store.</param>
    /// <param name="path">Metadata path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the document was written; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when the record has neither a game ID nor a path.</exception>
    public static bool Upsert(
        LibraryMetadataRecord record,
        string? path = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var gameId = NormalizeGameId(record.GameId);
        var fullPath = NormalizePath(record.Path, log);
        if (gameId.Length == 0 && fullPath.Length == 0)
        {
            throw new ArgumentException("Metadata needs a game ID or disc path.", nameof(record));
        }

        LibraryMetadata metadata = Load(path, log);
        for (var i = metadata.Records.Count - 1; i >= 0; i--)
        {
            LibraryMetadataRecord existing = metadata.Records[i];
            var existingId = NormalizeGameId(existing.GameId);
            var existingPath = NormalizePath(existing.Path, log);
            if ((gameId.Length > 0 && existingId.Length > 0
                    && string.Equals(gameId, existingId, StringComparison.OrdinalIgnoreCase))
                || (fullPath.Length > 0 && existingPath.Length > 0
                    && string.Equals(fullPath, existingPath, StringComparison.OrdinalIgnoreCase)))
            {
                metadata.Records.RemoveAt(i);
            }
        }

        metadata.Records.Add(record);
        return Save(metadata, path, log);
    }

    /// <summary>Removes the record matching a game ID or path and saves the document.</summary>
    /// <param name="gameId">4DO game ID, or empty.</param>
    /// <param name="discPath">Disc path, or empty.</param>
    /// <param name="path">Metadata path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when a record was removed.</returns>
    public static bool Remove(
        string? gameId,
        string? discPath,
        string? path = null,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var normalizedId = NormalizeGameId(gameId);
        var normalizedPath = NormalizePath(discPath, log);
        LibraryMetadata metadata = Load(path, log);
        var removed = false;
        for (var i = metadata.Records.Count - 1; i >= 0; i--)
        {
            LibraryMetadataRecord existing = metadata.Records[i];
            if ((normalizedId.Length > 0
                    && string.Equals(normalizedId, NormalizeGameId(existing.GameId), StringComparison.OrdinalIgnoreCase))
                || (normalizedPath.Length > 0
                    && string.Equals(normalizedPath, NormalizePath(existing.Path, log), StringComparison.OrdinalIgnoreCase)))
            {
                metadata.Records.RemoveAt(i);
                removed = true;
            }
        }

        return removed && Save(metadata, path, log);
    }

    private static string NormalizeGameId(string? gameId)
    {
        var normalized = gameId?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static string NormalizePath(string? path, IAppLogger logger)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Using the unnormalized metadata path {path}."),
                exception);
            return path.Trim();
        }
    }

    /// <summary>Saves a metadata document atomically.</summary>
    /// <param name="metadata">Document to save.</param>
    /// <param name="path">Metadata path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the document was written; otherwise <see langword="false"/>.</returns>
    public static bool Save(LibraryMetadata metadata, string? path = null, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        if (metadata.PreventOverwrite)
        {
            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library metadata {resolved} was not overwritten because its previous contents could not be read or backed up."));
            return false;
        }

        try
        {
            var json = JsonSerializer.Serialize(metadata, LibraryMetadataJsonContext.Default.LibraryMetadata);
            if (!AtomicFile.WriteAllText(resolved, json, "library metadata", log))
            {
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Library metadata {resolved} could not be written."));
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library metadata {resolved} could not be serialized."),
                exception);
            return false;
        }
    }
}
