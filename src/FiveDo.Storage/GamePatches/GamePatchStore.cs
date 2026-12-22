using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FiveDo.Platform;

namespace FiveDo.Storage;

/// <summary>Options for importing a patch into a game patch document.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "The CLI and desktop set these options; Import consumes them.")]
public sealed record GamePatchImportOptions
{
    /// <summary>Gets or sets the display name. Defaults to the patch file name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets or sets the optional group.</summary>
    public string? Group { get; init; }

    /// <summary>Gets or sets the author.</summary>
    public string? Author { get; init; }

    /// <summary>Gets or sets user notes.</summary>
    public string? Notes { get; init; }

    /// <summary>Gets or sets a value indicating whether the entry starts enabled.</summary>
    public bool Enabled { get; init; }

    /// <summary>Gets or sets the apply order. Defaults to the next free order.</summary>
    public int? Order { get; init; }

    /// <summary>Gets or sets game IDs for a shared global entry.</summary>
    public IReadOnlyCollection<string>? Games { get; init; }

    /// <summary>Gets or sets an expected patch SHA-256 for download verification.</summary>
    public string? ExpectedSha256 { get; init; }
}

/// <summary>
/// Loads, saves, imports, resolves, and verifies in-memory game patch documents.
/// </summary>
/// <remarks>
/// <para>
/// Documents are stored as <c>patches/&lt;gameId&gt;.json</c> and
/// <c>patches/global.json</c> in the configured patch directory. Imported patch files
/// are copied into <c>patches/files/</c> and named by their lowercase SHA-256, so a
/// document never depends on the original download location.
/// </para>
/// <para>
/// Entries are applied in ascending <see cref="GamePatchEntry.Order"/> order, then by
/// <see cref="GamePatchEntry.Id"/> when orders tie. A global entry with an empty
/// <see cref="GamePatchEntry.Games"/> list is available to every game; entries imported
/// as disabled still participate in listing and verification but are not applied.
/// </para>
/// </remarks>
public static class GamePatchStore
{
    private static readonly string[] PatchExtensions =
        [".ips", ".bps", ".xdelta", ".xdelta3", ".vcdiff", ".delta"];

    /// <summary>Gets the default per-user patch directory.</summary>
    public static string DefaultDirectory => Path.Combine(PortablePaths.DataDirectory, "patches");

    /// <summary>Resolves a configured patch directory.</summary>
    /// <param name="configuredDirectory">Configured directory, or an empty value for the default.</param>
    /// <returns>The absolute directory path.</returns>
    public static string ResolveDirectory(string? configuredDirectory)
    {
        var directory = string.IsNullOrWhiteSpace(configuredDirectory)
            ? DefaultDirectory
            : configuredDirectory;
        return Path.GetFullPath(directory);
    }

    /// <summary>Normalizes a game ID into a safe document name.</summary>
    /// <param name="gameId">Game ID, or an empty value for the shared file.</param>
    /// <returns>The normalized identifier.</returns>
    public static string NormalizeGameId(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return "global";
        }

        var normalized = gameId.Trim().ToUpperInvariant();
        if (string.Equals(normalized, "GLOBAL", StringComparison.Ordinal))
        {
            return "global";
        }

        var buffer = new char[Math.Min(normalized.Length, 64)];
        for (var i = 0; i < buffer.Length; i++)
        {
            char character = normalized[i];
            buffer[i] = char.IsAsciiLetterOrDigit(character) || character is '-' or '_'
                ? character
                : '_';
        }

        return new string(buffer);
    }

    /// <summary>Resolves a document path.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID, or an empty value for <c>global.json</c>.</param>
    /// <returns>The absolute document path.</returns>
    public static string ResolveDocumentPath(string directory, string? gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        return Path.Combine(ResolveDirectory(directory), $"{NormalizeGameId(gameId)}.json");
    }

    /// <summary>Resolves the file path recorded by an entry.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="entry">Patch entry.</param>
    /// <returns>The absolute patch path.</returns>
    /// <exception cref="InvalidDataException">Thrown when the recorded path escapes the patch directory.</exception>
    public static string ResolvePatchPath(string directory, GamePatchEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(entry.File))
        {
            throw new ArgumentException("The entry does not record a patch file.", nameof(entry));
        }
        string root = Path.GetFullPath(ResolveDirectory(directory));
        string rootPrefix = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;
        string candidate = Path.IsPathRooted(entry.File)
            ? entry.File
            : Path.Combine(root, entry.File);
        string full = Path.GetFullPath(candidate);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!full.StartsWith(rootPrefix, comparison)
            && !string.Equals(full, root, comparison))
        {
            throw new InvalidDataException(
                $"The patch path '{entry.File}' is outside the patch directory '{root}'.");
        }

        return full;
    }

    /// <summary>Loads a patch document, returning an empty document when it is missing.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID, or an empty value for the shared document.</param>
    /// <returns>The loaded document.</returns>
    /// <exception cref="InvalidDataException">Thrown when the document is not valid or is too new.</exception>
    public static GamePatchDocument Load(string directory, string? gameId)
    {
        string normalizedId = NormalizeGameId(gameId);
        string path = ResolveDocumentPath(directory, normalizedId);
        if (!File.Exists(path) && string.Equals(normalizedId, "global", StringComparison.Ordinal))
        {
            // Older Windows-written documents used the uppercase name; keep reading them.
            string legacy = Path.Combine(ResolveDirectory(directory), "GLOBAL.json");
            if (File.Exists(legacy))
            {
                path = legacy;
            }
        }
        if (!File.Exists(path))
        {
            return GamePatchDocument.Create(normalizedId);
        }

        try
        {
            string json = File.ReadAllText(path);
            GamePatchDocument? document = JsonSerializer.Deserialize(
                json,
                GamePatchJsonContext.Default.GamePatchDocument);
            if (document is null)
            {
                throw new InvalidDataException($"The patch document '{path}' is empty.");
            }

            if (document.Version > GamePatchDocument.CurrentVersion)
            {
                throw new InvalidDataException(
                    $"The patch document '{path}' uses unsupported version {document.Version}.");
            }

            document.Version = GamePatchDocument.CurrentVersion;
            if (string.IsNullOrWhiteSpace(document.GameId))
            {
                document.GameId = normalizedId;
            }

            // JSON can deserialize null despite the non-nullable annotation.
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (document.Patches is null)
            {
                document.Patches = [];
            }

            NormalizeEntries(document.Patches);
            return document;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"The patch document '{path}' is not valid JSON.",
                exception);
        }
    }

    /// <summary>Saves a patch document atomically.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="document">Document to save.</param>
    public static void Save(string directory, GamePatchDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        string root = ResolveDirectory(directory);
        Directory.CreateDirectory(root);
        document.Version = GamePatchDocument.CurrentVersion;
        document.GameId = NormalizeGameId(document.GameId);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (document.Patches is null)
        {
            document.Patches = [];
        }

        NormalizeEntries(document.Patches);

        string path = ResolveDocumentPath(root, document.GameId);
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(document, GamePatchJsonContext.Default.GamePatchDocument));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            TryDelete(temporary);
        }
    }

    /// <summary>Exports a patch document to a standalone JSON file.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="document">Document to export.</param>
    public static void ExportDocument(string path, GamePatchDocument document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(document);
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (document.Patches is null)
        {
            document.Patches = [];
        }

        NormalizeEntries(document.Patches);

        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(
            fullPath,
            JsonSerializer.Serialize(document, GamePatchJsonContext.Default.GamePatchDocument));
    }

    /// <summary>Loads a standalone patch document JSON file.</summary>
    /// <param name="path">Source path.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="InvalidDataException">Thrown when the document is invalid or too new.</exception>
    public static GamePatchDocument ImportDocument(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        GamePatchDocument? document;
        try
        {
            document = JsonSerializer.Deserialize(
                File.ReadAllText(path),
                GamePatchJsonContext.Default.GamePatchDocument);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The patch document '{path}' is not valid JSON.", exception);
        }

        if (document is null)
        {
            throw new InvalidDataException($"The patch document '{path}' is empty.");
        }

        if (document.Version > GamePatchDocument.CurrentVersion)
        {
            throw new InvalidDataException(
                $"The patch document '{path}' uses version {document.Version}; this build supports version {GamePatchDocument.CurrentVersion}.");
        }

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (document.Patches is null)
        {
            document.Patches = [];
        }

        NormalizeEntries(document.Patches);
        return document;
    }

    /// <summary>Imports a patch file into a game document.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="patchPath">User-supplied IPS, BPS, or xdelta3 patch path.</param>
    /// <param name="gameId">Game ID, or an empty value for the shared document.</param>
    /// <param name="options">Import metadata and verification options.</param>
    /// <returns>The imported or matching existing entry.</returns>
    /// <exception cref="DiscPatchException">Thrown when the patch is malformed or the expected hash does not match.</exception>
    public static GamePatchEntry Import(
        string directory,
        string patchPath,
        string? gameId,
        GamePatchImportOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patchPath);
        options ??= new GamePatchImportOptions();
        string root = ResolveDirectory(directory);
        string fullPatch = Path.GetFullPath(patchPath);
        if (!File.Exists(fullPatch))
        {
            throw new DiscPatchException($"The patch file '{patchPath}' does not exist.");
        }

        var patchInfo = new FileInfo(fullPatch);
        if (patchInfo.Length > DiscPatch.MaxPatchBytes)
        {
            throw new DiscPatchException(
                $"The patch is {patchInfo.Length} bytes; the maximum is {DiscPatch.MaxPatchBytes}.");
        }

        byte[] patch = File.ReadAllBytes(fullPatch);
        DiscPatchFormat format = DiscPatch.DetectFormat(patch);
        string sha = Convert.ToHexStringLower(SHA256.HashData(patch));
        string? expected = NormalizeHash(options.ExpectedSha256);
        if (!string.IsNullOrWhiteSpace(options.ExpectedSha256) && expected is null)
        {
            throw new DiscPatchException(
                $"The expected SHA-256 '{options.ExpectedSha256}' is not a 64-character hexadecimal digest.");
        }

        if (expected is not null && !string.Equals(expected, sha, StringComparison.Ordinal))
        {
            throw new DiscPatchException(
                $"The patch SHA-256 is {sha}, not the expected {expected}.");
        }

        if (options.Games is not null
            && options.Games.Count > 0
            && !string.Equals(NormalizeGameId(gameId), "global", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Game IDs can only be assigned to entries in the shared global document.",
                nameof(options));
        }

        string extension = ChooseExtension(fullPatch, format);
        string relative = Path.Combine("files", sha + extension).Replace('\\', '/');
        string managedPath = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(managedPath)!);
        if (!File.Exists(managedPath))
        {
            string temporary = managedPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temporary, patch);
                File.Move(temporary, managedPath);
            }
            finally
            {
                TryDelete(temporary);
            }
        }

        GamePatchDocument document = Load(root, gameId);
        GamePatchEntry? existing = document.Patches.FirstOrDefault(entry =>
            string.Equals(entry.Sha256, sha, StringComparison.Ordinal));
        if (existing is not null)
        {
            if (options.Enabled)
            {
                existing.Enabled = true;
                Save(root, document);
            }

            return existing.Clone();
        }

        int nextOrder = options.Order
            ?? (document.Patches.Count == 0
                ? 0
                : document.Patches.Max(entry => entry.Order) + 10);
        var added = new GamePatchEntry
        {
            Id = sha[..12],
            Name = string.IsNullOrWhiteSpace(options.Name)
                ? Path.GetFileNameWithoutExtension(fullPatch)
                : options.Name.Trim(),
            Group = options.Group?.Trim() ?? string.Empty,
            Author = options.Author?.Trim() ?? string.Empty,
            Notes = options.Notes?.Trim() ?? string.Empty,
            File = relative,
            Format = format,
            Sha256 = sha,
            Enabled = options.Enabled,
            Order = nextOrder,
            AddedUtc = DateTime.UtcNow,
        };
        if (options.Games is not null)
        {
            foreach (var id in options.Games)
            {
                var normalized = NormalizeGameId(id);
                if (!added.Games.Contains(normalized, StringComparer.Ordinal))
                {
                    added.Games.Add(normalized);
                }
            }
        }

        document.Patches.Add(added);
        Save(root, document);
        return added.Clone();
    }

    /// <summary>Resolves the ordered entries that apply to a game.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID to resolve.</param>
    /// <param name="verifyFiles">Whether to hash every patch file.</param>
    /// <returns>The resolved entries, warnings, and errors.</returns>
    public static GamePatchResolution Resolve(
        string directory,
        string gameId,
        bool verifyFiles = false)
    {
        string normalized = NormalizeGameId(gameId);
        bool sharedTarget = string.Equals(normalized, "global", StringComparison.Ordinal);
        GamePatchDocument perGame = sharedTarget ? new GamePatchDocument() : Load(directory, normalized);
        GamePatchDocument global = Load(directory, null);
        var entries = new List<GamePatchEntry>();
        var perGameIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (GamePatchEntry entry in perGame.Patches)
        {
            GamePatchEntry copy = entry.Clone();
            copy.Origin = "game";
            entries.Add(copy);
            if (!string.IsNullOrWhiteSpace(copy.Id))
            {
                perGameIds.Add(copy.Id);
            }
        }

        foreach (GamePatchEntry entry in global.Patches)
        {
            if (!sharedTarget
                && entry.Games.Count != 0
                && !entry.Games.Any(id => string.Equals(
                    NormalizeGameId(id),
                    normalized,
                    StringComparison.Ordinal)))
            {
                continue;
            }

            // A per-game document overrides a shared entry with the same ID.
            if (!string.IsNullOrWhiteSpace(entry.Id) && perGameIds.Contains(entry.Id))
            {
                continue;
            }

            GamePatchEntry copy = entry.Clone();
            copy.Origin = "global";
            entries.Add(copy);
        }

        entries.Sort(static (left, right) =>
        {
            int order = left.Order.CompareTo(right.Order);
            return order != 0
                ? order
                : string.CompareOrdinal(left.Id, right.Id);
        });

        var warnings = new List<string>();
        var errors = new List<string>();
        var ids = new Dictionary<string, GamePatchEntry>(StringComparer.Ordinal);
        var enabledHashes = new Dictionary<string, GamePatchEntry>(StringComparer.Ordinal);
        int? duplicateOrder = null;
        foreach (GamePatchEntry entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Id))
            {
                errors.Add($"A patch entry named '{entry.Name}' has no ID.");
                continue;
            }

            if (!ids.TryAdd(entry.Id, entry))
            {
                errors.Add($"Patch ID '{entry.Id}' appears more than once in the resolved set.");
            }

            if (duplicateOrder == entry.Order)
            {
                warnings.Add(
                    $"Patch entries share order {entry.Order}; the ID is used as the tie-breaker.");
            }

            duplicateOrder = entry.Order;
            if (entry.Enabled && !string.IsNullOrWhiteSpace(entry.Sha256))
            {
                if (!enabledHashes.TryAdd(entry.Sha256, entry))
                {
                    errors.Add(
                        $"Patch '{entry.Name}' applies the same file twice as "
                        + $"'{enabledHashes[entry.Sha256].Name}'.");
                }
            }

            if (!verifyFiles)
            {
                continue;
            }

            GamePatchVerification verification = Verify(directory, entry);
            if (!verification.Exists)
            {
                (entry.Enabled ? errors : warnings).Add(
                    $"Patch '{entry.Name}' is missing: {verification.Path}");
            }
            else if (!verification.HashMatches)
            {
                (entry.Enabled ? errors : warnings).Add(
                    $"Patch '{entry.Name}' does not match its recorded SHA-256.");
            }
        }

        GamePatchEntry? previous = null;
        foreach (GamePatchEntry entry in entries)
        {
            if (!entry.Enabled)
            {
                continue;
            }

            if (previous is not null
                && !string.IsNullOrWhiteSpace(previous.TargetSha256)
                && !string.IsNullOrWhiteSpace(entry.SourceSha256)
                && !string.Equals(
                    previous.TargetSha256,
                    entry.SourceSha256,
                    StringComparison.Ordinal))
            {
                errors.Add(
                    $"Patch '{entry.Name}' expects source {entry.SourceSha256}, but the "
                    + $"previous patch produced {previous.TargetSha256}.");
            }

            previous = entry;
        }

        return new GamePatchResolution(normalized, entries, warnings, errors);
    }

    /// <summary>Enables or disables an entry.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID that owns the per-game document.</param>
    /// <param name="entryId">Entry ID.</param>
    /// <param name="enabled">New enabled state.</param>
    /// <param name="global">Whether to update the shared global document.</param>
    /// <returns><see langword="true"/> when the entry was found and updated.</returns>
    public static bool SetEnabled(
        string directory,
        string gameId,
        string entryId,
        bool enabled,
        bool global = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return UpdateEntry(directory, gameId, entryId, global, entry =>
        {
            entry.Enabled = enabled;
            return true;
        });
    }

    /// <summary>Adds or replaces one entry in a patch document.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID that owns the per-game document.</param>
    /// <param name="entry">Entry to save.</param>
    /// <param name="global">Whether to update the shared global document.</param>
    /// <returns>The normalized saved entry.</returns>
    public static GamePatchEntry SaveEntry(
        string directory,
        string? gameId,
        GamePatchEntry entry,
        bool global = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string normalized = NormalizeGameId(global ? null : gameId);
        GamePatchDocument document = Load(directory, normalized);
        GamePatchEntry saved = entry.Clone();
        if (string.IsNullOrWhiteSpace(saved.Id))
        {
            saved.Id = CreateEntryId(saved);
        }

        int index = document.Patches
            .Select((item, position) => (item, position))
            .Where(pair => string.Equals(pair.item.Id, saved.Id, StringComparison.Ordinal))
            .Select(pair => pair.position)
            .DefaultIfEmpty(-1)
            .First();

        // Brand-new entries keep the next free order when the editor left the default
        // zero. Editing an existing zero-order entry must preserve its place at the front.
        if (index < 0 && saved.Order == 0 && document.Patches.Count > 0)
        {
            saved.Order = document.Patches.Max(item => item.Order) + 10;
        }

        if (index >= 0)
        {
            document.Patches[index] = saved;
        }
        else
        {
            document.Patches.Add(saved);
        }

        Save(directory, document);
        return saved.Clone();
    }

    /// <summary>Removes an entry from a document.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID that owns the per-game document.</param>
    /// <param name="entryId">Entry ID.</param>
    /// <param name="global">Whether to update the shared global document.</param>
    /// <returns><see langword="true"/> when the entry was found and removed.</returns>
    public static bool Remove(
        string directory,
        string gameId,
        string entryId,
        bool global = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return UpdateEntry(directory, gameId, entryId, global, entry =>
        {
            _ = entry;
            return false;
        });
    }

    /// <summary>Computes the stable hash of the enabled patch set.</summary>
    /// <param name="entries">Resolved entries in apply order.</param>
    /// <returns>Lowercase SHA-256, or an empty string when no patch is enabled.</returns>
    public static string ComputeSetHash(IReadOnlyList<GamePatchEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var enabled = entries.Where(entry => entry.Enabled).ToList();
        if (enabled.Count == 0)
        {
            return string.Empty;
        }

        var text = new StringBuilder("5do-patch-set-v1\n");
        foreach (GamePatchEntry entry in enabled)
        {
            if (entry.Kind == GamePatchKind.Ram)
            {
                text.Append("ram:")
                    .Append(entry.Code)
                    .Append(':')
                    .Append(entry.Order.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append('\n');
                continue;
            }

            text.Append(entry.Format)
                .Append(':')
                .Append(entry.Sha256)
                .Append(':')
                .Append(entry.Order.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>Verifies that an entry's patch file exists and matches its hash.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="entry">Entry to verify.</param>
    /// <returns>The verification result.</returns>
    public static GamePatchVerification Verify(string directory, GamePatchEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind == GamePatchKind.Ram)
        {
            bool valid = !string.IsNullOrWhiteSpace(entry.Code);
            return new GamePatchVerification(
                entry,
                "ram",
                Exists: true,
                HashMatches: valid,
                ActualSha256: string.Empty,
                valid ? "The RAM code is recorded." : "The RAM code is empty.");
        }

        string path;
        try
        {
            path = ResolvePatchPath(directory, entry);
        }
        catch (Exception exception) when (exception is InvalidDataException
            or ArgumentException
            or IOException
            or UnauthorizedAccessException
            or NotSupportedException)
        {
            return new GamePatchVerification(
                entry,
                entry.File,
                Exists: false,
                HashMatches: false,
                ActualSha256: string.Empty,
                exception.Message);
        }

        if (!File.Exists(path))
        {
            return new GamePatchVerification(
                entry,
                path,
                Exists: false,
                HashMatches: false,
                ActualSha256: string.Empty,
                "The patch file does not exist.");
        }

        string actual;
        try
        {
            using FileStream stream = File.OpenRead(path);
            actual = Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException)
        {
            return new GamePatchVerification(
                entry,
                path,
                Exists: true,
                HashMatches: false,
                ActualSha256: string.Empty,
                exception.Message);
        }

        string expected = NormalizeHash(entry.Sha256) ?? string.Empty;
        bool matches = string.Equals(actual, expected, StringComparison.Ordinal);
        return new GamePatchVerification(
            entry,
            path,
            Exists: true,
            HashMatches: matches,
            ActualSha256: actual,
            matches ? "The patch file matches its recorded SHA-256." : "SHA-256 mismatch.");
    }

    /// <summary>Scans a directory for supported patch files.</summary>
    /// <param name="directory">Directory to scan.</param>
    /// <param name="recursive">Whether to include subdirectories.</param>
    /// <returns>Detected patch files in path order.</returns>
    public static IReadOnlyList<GamePatchScanItem> Scan(string directory, bool recursive = true)
    {
        string root = ResolveDirectory(directory);
        if (!Directory.Exists(root))
        {
            return [];
        }

        var results = new List<GamePatchScanItem>();
        EnumerationOptions options = new()
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        foreach (string path in Directory.EnumerateFiles(root, "*", options))
        {
            string extension = Path.GetExtension(path);
            if (extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                || (!PatchExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
                    && !HasPatchSignature(path)))
            {
                continue;
            }

            try
            {
                byte[] header = ReadHeader(path);
                DiscPatchFormat format = DiscPatch.DetectFormat(header);
                if (format == DiscPatchFormat.Ips && header.Length < 8)
                {
                    continue;
                }

                using FileStream stream = File.OpenRead(path);
                string sha = Convert.ToHexStringLower(SHA256.HashData(stream));
                results.Add(new GamePatchScanItem(
                    path,
                    format,
                    new FileInfo(path).Length,
                    sha));
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or DiscPatchException)
            {
                // Unreadable or malformed files are skipped; the caller can inspect
                // a specific path with `patch inspect`.
            }
        }

        results.Sort(static (left, right) => string.CompareOrdinal(left.Path, right.Path));
        return results;
    }

    private static bool UpdateEntry(
        string directory,
        string gameId,
        string entryId,
        bool global,
        Func<GamePatchEntry, bool> update)
    {
        string normalized = NormalizeGameId(gameId);
        var documents = new List<(GamePatchDocument Document, bool Global)>();
        if (global)
        {
            documents.Add((Load(directory, null), true));
        }
        else
        {
            GamePatchDocument perGame = Load(directory, normalized);
            documents.Add((perGame, false));
            if (!perGame.Patches.Any(entry => string.Equals(entry.Id, entryId, StringComparison.Ordinal)))
            {
                documents.Add((Load(directory, null), true));
            }
        }

        foreach ((GamePatchDocument document, _) in documents)
        {
            for (var i = 0; i < document.Patches.Count; i++)
            {
                GamePatchEntry entry = document.Patches[i];
                if (!string.Equals(entry.Id, entryId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (update(entry))
                {
                    Save(directory, document);
                }
                else
                {
                    document.Patches.RemoveAt(i);
                    Save(directory, document);
                }

                return true;
            }
        }

        return false;
    }

    private static string CreateEntryId(GamePatchEntry entry)
    {
        if (entry.Kind == GamePatchKind.Ram && !string.IsNullOrWhiteSpace(entry.Code))
        {
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(entry.Code));
            return Convert.ToHexStringLower(hash)[..12];
        }

        if (entry.Sha256.Length >= 12)
        {
            return entry.Sha256[..12];
        }

        return Guid.NewGuid().ToString("N")[..12];
    }

    private static void NormalizeEntries(IList<GamePatchEntry> entries)
    {
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (entries[i] is null)
            {
                entries.RemoveAt(i);
                continue;
            }

            NormalizeEntry(entries[i]);
        }
    }

    private static void NormalizeEntry(GamePatchEntry entry)
    {
        entry.Id = NormalizeText(entry.Id);
        entry.Name = NormalizeText(entry.Name);
        entry.Group = NormalizeText(entry.Group);
        entry.Author = NormalizeText(entry.Author);
        entry.Notes = NormalizeText(entry.Notes);
        entry.Code = NormalizeText(entry.Code);
        entry.File = NormalizeFile(entry.File);
        entry.Sha256 = NormalizeHash(entry.Sha256) ?? string.Empty;
        entry.SourceSha256 = NormalizeHash(entry.SourceSha256) ?? string.Empty;
        entry.TargetSha256 = NormalizeHash(entry.TargetSha256) ?? string.Empty;
        if (entry.Kind == GamePatchKind.Ram)
        {
            entry.Code = entry.Code.Trim();
            entry.File = string.Empty;
            entry.Sha256 = string.Empty;
            entry.SourceSha256 = string.Empty;
            entry.TargetSha256 = string.Empty;
        }
        else
        {
            entry.Code = string.Empty;
        }

        entry.Games = NormalizeGames(entry.Games);
        if (entry.Games.Count > 0)
        {
            var normalized = new List<string>(entry.Games.Count);
            foreach (var id in entry.Games)
            {
                var value = NormalizeGameId(id);
                if (!normalized.Contains(value, StringComparer.Ordinal))
                {
                    normalized.Add(value);
                }
            }

            entry.Games = normalized;
        }
    }

    private static string NormalizeText(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    private static string NormalizeFile(string? value)
    {
        return value?.Replace('\\', '/').Trim() ?? string.Empty;
    }

    private static IList<string> NormalizeGames(IList<string>? games)
    {
        return games ?? [];
    }

    private static string? NormalizeHash(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            return null;
        }

        var text = hash.Trim();
        if (text.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            text = text[7..].Trim();
        }

        if (text.Length != 64 || !text.All(char.IsAsciiHexDigit))
        {
            return null;
        }

        return text.ToLowerInvariant();
    }

    private static string ChooseExtension(string patchPath, DiscPatchFormat format)
    {
        string extension = Path.GetExtension(patchPath);
        if (PatchExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return extension.ToLowerInvariant();
        }

        return format switch
        {
            DiscPatchFormat.Ips => ".ips",
            DiscPatchFormat.Bps => ".bps",
            _ => ".xdelta3",
        };
    }

    private static bool HasPatchSignature(string path)
    {
        try
        {
            byte[] header = ReadHeader(path);
            _ = DiscPatch.DetectFormat(header);
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or DiscPatchException)
        {
            return false;
        }
    }

    private static byte[] ReadHeader(string path)
    {
        using FileStream stream = File.OpenRead(path);
        var header = new byte[Math.Min(8, checked((int)Math.Min(stream.Length, 8)))];
        if (header.Length > 0)
        {
            stream.ReadExactly(header);
        }

        return header;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup of a temporary file.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup of a temporary file.
        }
    }
}
