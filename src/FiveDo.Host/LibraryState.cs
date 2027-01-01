using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>User completion state for one library game.</summary>
[JsonConverter(typeof(LibraryCompletionStatusConverter))]
public enum LibraryCompletionStatus
{
    /// <summary>No completion state was recorded.</summary>
    Unset,

    /// <summary>The user is currently playing the game.</summary>
    Playing,

    /// <summary>The user finished the game.</summary>
    Completed,

    /// <summary>The user set the game aside without finishing it.</summary>
    Abandoned,
}

/// <summary>
/// User-owned library state for one game: favorite flag, play time, launch history, and
/// completion state.
/// </summary>
public sealed class LibraryGameState
{
    /// <summary>Gets or sets a value indicating whether the user marked the game as a favorite.</summary>
    public bool Favorite { get; set; }

    /// <summary>Gets or sets the accumulated play time in seconds.</summary>
    public long PlaytimeSeconds { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the last launch or play session.</summary>
    public DateTime? LastPlayedUtc { get; set; }

    /// <summary>Gets or sets the number of times the disc was opened.</summary>
    public int LaunchCount { get; set; }

    /// <summary>Gets or sets a value indicating whether the game is hidden from the main library.</summary>
    public bool Hidden { get; set; }

    /// <summary>Gets or sets the user collections that contain the game.</summary>
    public IList<string> Collections { get; set; } = [];

    /// <summary>Gets or sets the user completion state.</summary>
    public LibraryCompletionStatus CompletionStatus { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the completion. The value is cleared when the
    /// status changes away from <see cref="LibraryCompletionStatus.Completed"/>.
    /// </summary>
    public DateTime? CompletedAtUtc { get; set; }

    /// <summary>Gets or sets the user's private note for the game.</summary>
    /// <remarks>
    /// Notes are user data stored only in the library state. They are separate from the
    /// offline metadata overlay and are never sent to a metadata provider.
    /// </remarks>
    public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// Persistent user data for the game library. Records are keyed by 4DO game ID when one is
/// known and by the full disc path for unknown or unreadable images.
/// </summary>
/// <remarks>
/// Version 2 adds <see cref="LibraryGameState.CompletionStatus"/> and
/// <see cref="LibraryGameState.CompletedAtUtc"/>. Version 3 adds
/// <see cref="LibraryGameState.Notes"/>. Older files load unchanged with the new values at
/// their defaults; only unknown versions are rebuilt.
/// </remarks>
public sealed class LibraryState
{
    /// <summary>Current library-state schema version.</summary>
    public const int CurrentVersion = 3;

    /// <summary>Maximum length of a private per-game note.</summary>
    public const int MaxNotesLength = 4000;

    private const string GameIdPrefix = "id:";
    private const string PathPrefix = "path:";

    private IAppLogger _logger;

    /// <summary>Creates an empty library state using the process host logger.</summary>
    public LibraryState()
        : this(null)
    {
    }

    /// <summary>Creates an empty library state.</summary>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    public LibraryState(IAppLogger? logger)
    {
        _logger = logger ?? SerilogAppLogger.Create(LogCategory.Host);
    }

    internal void UseLogger(IAppLogger logger)
    {
        _logger = logger;
    }

    /// <summary>Gets or sets the schema version.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Gets the per-game state records keyed by <see cref="ResolveKey"/>.</summary>
    public IDictionary<string, LibraryGameState> Games { get; set; } = new Dictionary<string, LibraryGameState>(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    internal bool PreventOverwrite { get; set; }

    /// <summary>Resolves the stable state key for a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>A prefixed key that cannot collide between IDs and paths.</returns>
    public static string ResolveKey(string? gameId, string path, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalizedId = NormalizeGameId(gameId);
        return normalizedId.Length > 0
            ? GameIdPrefix + normalizedId
            : PathPrefix + NormalizePath(path, logger);
    }

    /// <summary>Finds the state for a game without creating a record.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <returns>The existing state, or <see langword="null"/>.</returns>
    public LibraryGameState? Find(string? gameId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalizedId = NormalizeGameId(gameId);
        if (normalizedId.Length > 0
            && Games.TryGetValue(GameIdPrefix + normalizedId, out LibraryGameState? byId))
        {
            return byId;
        }

        return Games.TryGetValue(PathPrefix + NormalizePath(path, _logger), out LibraryGameState? byPath)
            ? byPath
            : null;
    }

    /// <summary>Gets or creates the state for a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <returns>The existing or newly created state.</returns>
    /// <remarks>
    /// When a disc was first seen before its game ID was known, the path-keyed record is
    /// migrated to the ID key so favorites and play time survive a library metadata refresh.
    /// </remarks>
    public LibraryGameState GetOrCreate(string? gameId, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var normalizedId = NormalizeGameId(gameId);
        var key = normalizedId.Length > 0 ? GameIdPrefix + normalizedId : PathPrefix + NormalizePath(path, _logger);
        if (Games.TryGetValue(key, out LibraryGameState? existing))
        {
            return existing;
        }

        if (normalizedId.Length > 0)
        {
            var pathKey = PathPrefix + NormalizePath(path, _logger);
            if (Games.TryGetValue(pathKey, out LibraryGameState? byPath))
            {
                Games[key] = byPath;
                Games.Remove(pathKey);
                return byPath;
            }
        }

        var state = new LibraryGameState();
        Games[key] = state;
        return state;
    }

    /// <summary>Toggles the favorite flag for a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <returns>The new favorite state.</returns>
    public bool ToggleFavorite(string? gameId, string path)
    {
        LibraryGameState state = GetOrCreate(gameId, path);
        state.Favorite = !state.Favorite;
        return state.Favorite;
    }

    /// <summary>Sets whether a game is hidden from the main library.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="hidden">New hidden state.</param>
    /// <returns>The stored hidden state.</returns>
    public bool SetHidden(string? gameId, string path, bool hidden)
    {
        LibraryGameState state = GetOrCreate(gameId, path);
        state.Hidden = hidden;
        return state.Hidden;
    }

    /// <summary>Sets the user collections that contain a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="collections">Collection names; empty and duplicate names are removed.</param>
    /// <returns>The normalized collection names.</returns>
    public IReadOnlyList<string> SetCollections(
        string? gameId,
        string path,
        IEnumerable<string> collections)
    {
        ArgumentNullException.ThrowIfNull(collections);
        LibraryGameState state = GetOrCreate(gameId, path);
        state.Collections = NormalizeCollections(collections);
        return [.. state.Collections];
    }

    /// <summary>Sets the user completion state for a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="status">New completion state.</param>
    /// <param name="utcNow">Completion timestamp; defaults to the current UTC time.</param>
    /// <returns>The stored completion state.</returns>
    /// <remarks>
    /// Marking a completed game again keeps the first timestamp. Setting another status
    /// clears the timestamp, so completing the game again later starts a new completion
    /// date.
    /// </remarks>
    public LibraryCompletionStatus SetCompletion(
        string? gameId,
        string path,
        LibraryCompletionStatus status,
        DateTime? utcNow = null)
    {
        LibraryGameState state = GetOrCreate(gameId, path);
        state.CompletionStatus = status;
        if (status == LibraryCompletionStatus.Completed)
        {
            state.CompletedAtUtc ??= utcNow ?? DateTime.UtcNow;
        }
        else
        {
            state.CompletedAtUtc = null;
        }

        return state.CompletionStatus;
    }

    /// <summary>Sets the user's private note for a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="notes">Note text; empty clears the note.</param>
    /// <returns>The normalized note text.</returns>
    /// <remarks>
    /// Clearing a note keeps the other user data for the game. A clear on a game with no
    /// state record does not create one.
    /// </remarks>
    public string SetNotes(string? gameId, string path, string? notes)
    {
        var normalized = NormalizeNotes(notes);
        LibraryGameState? existing = Find(gameId, path);
        if (normalized.Length == 0)
        {
            if (existing is not null)
            {
                existing.Notes = string.Empty;
            }

            return string.Empty;
        }

        GetOrCreate(gameId, path).Notes = normalized;
        return normalized;
    }

    /// <summary>Normalizes a private per-game note.</summary>
    /// <param name="notes">Raw note text.</param>
    /// <returns>
    /// Trimmed text limited to <see cref="MaxNotesLength"/> characters. An empty result
    /// clears the note.
    /// </returns>
    public static string NormalizeNotes(string? notes)
    {
        var trimmed = notes?.Trim() ?? string.Empty;
        return trimmed.Length <= MaxNotesLength
            ? trimmed
            : trimmed[..MaxNotesLength].TrimEnd();
    }

    /// <summary>Lists every user collection present in the library state.</summary>
    /// <returns>Case-insensitively sorted collection names.</returns>
    public IReadOnlyList<string> AllCollections()
    {
        return Games.Values
            .SelectMany(state => state.Collections)
            .Select(NormalizeCollectionName)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Normalizes a user collection name.</summary>
    /// <param name="name">Raw name.</param>
    /// <returns>The trimmed name, limited to 40 characters.</returns>
    public static string NormalizeCollectionName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        return trimmed.Length <= 40 ? trimmed : trimmed[..40].TrimEnd();
    }

    /// <summary>Records that a disc was opened.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="utcNow">Timestamp to record; defaults to the current UTC time.</param>
    public void RecordLaunch(string? gameId, string path, DateTime? utcNow = null)
    {
        LibraryGameState state = GetOrCreate(gameId, path);
        state.LaunchCount = state.LaunchCount == int.MaxValue ? int.MaxValue : state.LaunchCount + 1;
        state.LastPlayedUtc = utcNow ?? DateTime.UtcNow;
    }

    /// <summary>Adds play time to a game.</summary>
    /// <param name="gameId">4DO game ID, or empty for an unknown disc.</param>
    /// <param name="path">Full disc path.</param>
    /// <param name="elapsed">Elapsed play time. Zero and negative values are ignored.</param>
    /// <param name="utcNow">Session-end timestamp; defaults to the current UTC time.</param>
    public void AddPlaytime(string? gameId, string path, TimeSpan elapsed, DateTime? utcNow = null)
    {
        if (elapsed <= TimeSpan.Zero)
        {
            return;
        }

        LibraryGameState state = GetOrCreate(gameId, path);
        var seconds = Math.Max(1L, (long)Math.Round(elapsed.TotalSeconds, MidpointRounding.AwayFromZero));
        state.PlaytimeSeconds = state.PlaytimeSeconds > long.MaxValue - seconds
            ? long.MaxValue
            : state.PlaytimeSeconds + seconds;
        state.LastPlayedUtc = utcNow ?? DateTime.UtcNow;
    }

    /// <summary>Copies user data onto a scanner entry.</summary>
    /// <param name="entry">Scanner entry to decorate.</param>
    /// <returns>
    /// The entry with favorite, hidden, collection, play time, launch history, completion
    /// state, and private notes applied.
    /// </returns>
    public GameLibraryEntry Apply(GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        LibraryGameState? state = Find(entry.GameId, entry.Path);
        return state is null
            ? entry
            : entry with
            {
                Favorite = state.Favorite,
                Hidden = state.Hidden,
                Collections = [.. state.Collections],
                PlaytimeSeconds = Math.Max(0, state.PlaytimeSeconds),
                LastPlayedUtc = state.LastPlayedUtc,
                LaunchCount = Math.Max(0, state.LaunchCount),
                CompletionStatus = state.CompletionStatus,
                CompletedAtUtc = state.CompletedAtUtc,
                Notes = state.Notes,
            };
    }

    /// <summary>Removes records that do not belong to the supplied entries.</summary>
    /// <param name="entries">Current library entries.</param>
    /// <returns>The number of records removed.</returns>
    public int Prune(IEnumerable<GameLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (GameLibraryEntry entry in entries)
        {
            keys.Add(ResolveKey(entry.GameId, entry.Path, _logger));
            var normalizedId = NormalizeGameId(entry.GameId);
            if (normalizedId.Length > 0)
            {
                keys.Add(PathPrefix + NormalizePath(entry.Path, _logger));
            }
        }

        var removed = 0;
        foreach (var key in Games.Keys.ToArray())
        {
            if (!keys.Contains(key))
            {
                Games.Remove(key);
                removed++;
            }
        }

        return removed;
    }

    internal static string[] NormalizeCollections(IEnumerable<string> collections)
    {
        var normalized = new List<string>();
        foreach (var name in collections)
        {
            var candidate = NormalizeCollectionName(name);
            if (candidate.Length > 0
                && !normalized.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            {
                normalized.Add(candidate);
            }
        }

        normalized.Sort(StringComparer.OrdinalIgnoreCase);
        return [.. normalized];
    }

    private static string NormalizeGameId(string? gameId)
    {
        var normalized = gameId?.Trim().ToUpperInvariant() ?? string.Empty;
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static string NormalizePath(string path, IAppLogger? logger)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Using the unnormalized library state path {path}."),
                exception);
            return path;
        }
    }
}

/// <summary>Loads and saves <see cref="LibraryState"/> atomically.</summary>
public static class LibraryStateStore
{
    /// <summary>Gets the default library-state file path.</summary>
    public static string DefaultPath => Path.Combine(AppSettingsStore.DefaultDirectory, "library-state.json");

    /// <summary>Loads library state, returning an empty state when the file is missing or invalid.</summary>
    /// <param name="path">State path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The loaded state.</returns>
    public static LibraryState Load(string? path = null, IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        try
        {
            if (!File.Exists(resolved))
            {
                return new LibraryState(log);
            }

            LibraryState state = JsonSerializer.Deserialize(
                File.ReadAllText(resolved),
                LibraryStateJsonContext.Default.LibraryState) ?? new LibraryState(log);
            state.UseLogger(log);
            if (state.Version is < 1 or > LibraryState.CurrentVersion)
            {
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Library state {resolved} has unsupported version {state.Version}; rebuilding it."));
                var rebuilt = new LibraryState(log);
                rebuilt.PreventOverwrite = !AtomicFile.TryBackupUnreadableFile(resolved, "library state", log);
                return rebuilt;
            }

            // Version 1 files predate completion tracking and version 2 predates notes.
            // Existing records carry every other field, so the upgrade is a version stamp;
            // the new values keep their defaults until the user sets them.
            state.Version = LibraryState.CurrentVersion;

            // JSON can deserialize null despite the non-nullable annotation, and hand-edited
            // files can contain keys that collide case-insensitively. Build the normalized
            // dictionary explicitly so a collision cannot throw during load.
            // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
            IDictionary<string, LibraryGameState> games = state.Games
                ?? new Dictionary<string, LibraryGameState>(StringComparer.OrdinalIgnoreCase);
            var normalizedGames = new Dictionary<string, LibraryGameState>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, LibraryGameState? stored) in games)
            {
                if (stored is null)
                {
                    continue;
                }

                normalizedGames[key] = stored;
            }

            state.Games = normalizedGames;
            foreach (var key in state.Games.Keys.ToArray())
            {
                LibraryGameState game = state.Games[key];
                // JSON can deserialize a null collection list despite the annotation.
                // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
                game.Collections = LibraryState.NormalizeCollections(game.Collections ?? []);
                // JSON can deserialize a null note despite the non-nullable annotation.
                game.Notes = LibraryState.NormalizeNotes(game.Notes);
                // Hand-edited files can carry an unknown or inconsistent completion state.
                if (!Enum.IsDefined(game.CompletionStatus))
                {
                    game.CompletionStatus = LibraryCompletionStatus.Unset;
                }

                if (game.CompletionStatus != LibraryCompletionStatus.Completed)
                {
                    game.CompletedAtUtc = null;
                }
            }

            return state;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library state {resolved} is unreadable; rebuilding it."),
                exception);
            var rebuilt = new LibraryState(log)
            {
                PreventOverwrite = !AtomicFile.TryBackupUnreadableFile(resolved, "library state", log),
            };
            return rebuilt;
        }
    }

    /// <summary>Saves library state atomically.</summary>
    /// <param name="state">State to save.</param>
    /// <param name="path">State path. Defaults to <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the state was written; otherwise <see langword="false"/>.</returns>
    public static bool Save(LibraryState state, string? path = null, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var resolved = path ?? DefaultPath;
        if (state.PreventOverwrite)
        {
            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library state {resolved} was not overwritten because its previous contents could not be read or backed up."));
            return false;
        }

        try
        {
            var json = JsonSerializer.Serialize(state, LibraryStateJsonContext.Default.LibraryState);
            if (!AtomicFile.WriteAllText(resolved, json, "library state", log))
            {
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Library state {resolved} could not be written."));
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library state {resolved} could not be serialized."),
                exception);
            return false;
        }
    }
}

/// <summary>
/// Reads and writes <see cref="LibraryCompletionStatus"/> as a readable string.
/// </summary>
/// <remarks>
/// An unknown or malformed value loads as <see cref="LibraryCompletionStatus.Unset"/>
/// instead of failing the whole state file, so a hand-edited status cannot discard the
/// user's favorites, play time, launch history, collections, and notes.
/// </remarks>
internal sealed class LibraryCompletionStatusConverter : JsonConverter<LibraryCompletionStatus>
{
    /// <inheritdoc />
    public override LibraryCompletionStatus Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var text = reader.GetString();
            if (Enum.TryParse(text, ignoreCase: true, out LibraryCompletionStatus status)
                && Enum.IsDefined(status))
            {
                return status;
            }

            return LibraryCompletionStatus.Unset;
        }

        if (reader.TokenType == JsonTokenType.Number
            && reader.TryGetInt32(out var number)
            && Enum.IsDefined((LibraryCompletionStatus)number))
        {
            return (LibraryCompletionStatus)number;
        }

        reader.Skip();
        return LibraryCompletionStatus.Unset;
    }

    /// <inheritdoc />
    public override void Write(
        Utf8JsonWriter writer,
        LibraryCompletionStatus value,
        JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(value.ToString());
    }
}
