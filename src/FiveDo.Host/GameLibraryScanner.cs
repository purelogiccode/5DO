using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Host.M2;
using FiveDo.Storage;

namespace FiveDo.Host;

/// <summary>An initial library listing plus files whose metadata still needs inspection.</summary>
/// <param name="Entries">Entries available immediately, including pending placeholders.</param>
/// <param name="PendingPaths">Disc paths that still need a game ID and sector count.</param>
/// <param name="ImageCount">
/// Number of disc image files found, before duplicate copies were collapsed by game ID.
/// </param>
public sealed record GameLibraryScanResult(
    IReadOnlyList<GameLibraryEntry> Entries,
    IReadOnlyList<string> PendingPaths,
    int ImageCount = 0);

/// <summary>
/// Scans folders for ISO/BIN/CUE/CHD/CDI/NRG/MDS/CCD images and ZIP/7z containers, and resolves
/// titles through the 4DO game database.
/// </summary>
public static class GameLibraryScanner
{
    private static readonly string[] Extensions =
        [".iso", ".bin", ".cue", ".chd", ".cdi", ".nrg", ".mds", ".mdx", ".ccd", ".zip", ".7z"];

    private static readonly string[] CoverExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    /// <summary>Gets the default persistent cache path.</summary>
    public static string DefaultCachePath => LibraryCacheStore.DefaultPath;

    /// <summary>
    /// Lists discs immediately, reusing cached metadata for unchanged files.
    /// </summary>
    /// <param name="folders">Folders to scan. Missing folders are skipped.</param>
    /// <param name="maximumDepth">Maximum recursion depth (0 scans only the top level).</param>
    /// <param name="cachePath">Optional persistent cache path.</param>
    /// <param name="coverDirectory">
    /// Optional directory containing cover images named after the disc files.
    /// </param>
    /// <param name="deduplicate">
    /// When true, disc images that share a 3DO game ID are collapsed to one entry.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <param name="cancellationToken">Cancellation token for a superseded scan.</param>
    /// <returns>
    /// Cached/full entries plus placeholders for files that need <see cref="InspectPending"/>.
    /// </returns>
    public static GameLibraryScanResult BeginScan(
        IEnumerable<string> folders,
        int maximumDepth = 4,
        string? cachePath = null,
        string? coverDirectory = null,
        bool deduplicate = true,
        IAppLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDepth);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);

        HashSet<string> files = CollectFolders(folders, maximumDepth, log, cancellationToken);
        LibraryCache cache = cachePath is null ? new LibraryCache() : LibraryCacheStore.Load(cachePath, log);
        var cachedByPath = new Dictionary<string, CachedLibraryEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (CachedLibraryEntry cached in cache.Entries)
        {
            if (!string.IsNullOrWhiteSpace(cached.Path))
            {
                cachedByPath[cached.Path] = cached;
            }
        }

        var coverIndex = new CoverIndex(coverDirectory, log);
        (List<GameLibraryEntry> m2Entries, HashSet<string> m2ClaimedPaths) =
            DiscoverM2Entries(files, coverIndex, log, cancellationToken);
        var entries = new List<GameLibraryEntry>(files.Count + m2Entries.Count);
        entries.AddRange(m2Entries);
        var pending = new List<string>();
        var listedFiles = m2Entries.Count;
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (m2ClaimedPaths.Contains(file))
            {
                continue;
            }

            try
            {
                var info = new FileInfo(file);
                if (cachedByPath.TryGetValue(file, out CachedLibraryEntry? cached) && cached.Matches(info))
                {
                    entries.Add(CreateEntry(cached, coverIndex));
                }
                else
                {
                    entries.Add(CreatePlaceholder(file, coverIndex));
                    pending.Add(file);
                }

                listedFiles++;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // A single unreadable path must not abort the folder listing.
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Could not inspect library entry {file}."),
                    exception);
            }
        }

        SortEntries(entries);
        IReadOnlyList<GameLibraryEntry> listed = deduplicate ? Deduplicate(entries, log) : entries;
        return new GameLibraryScanResult(listed, pending, listedFiles);
    }

    /// <summary>
    /// Loads the last known library entries from the metadata cache without walking the
    /// configured folders. The shell uses this to paint the first page immediately while
    /// the full scan runs in the background.
    /// </summary>
    /// <param name="folders">Configured library folders. Cached paths outside them are ignored.</param>
    /// <param name="cachePath">Cache file path, or <see langword="null"/> to return no entries.</param>
    /// <param name="coverDirectory">Optional directory containing cover images named after disc files.</param>
    /// <param name="deduplicate">When true, disc images that share a 3DO game ID are collapsed to one entry.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>Cached entries sorted by title then path.</returns>
    public static IReadOnlyList<GameLibraryEntry> LoadCachedEntries(
        IEnumerable<string> folders,
        string? cachePath,
        string? coverDirectory = null,
        bool deduplicate = true,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        if (string.IsNullOrWhiteSpace(cachePath) || !File.Exists(cachePath))
        {
            return [];
        }

        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var normalizedFolders = new List<string>();
        foreach (string folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            try
            {
                normalizedFolders.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Skipped invalid library folder {folder} while loading the cache."),
                    exception);
            }
        }

        if (normalizedFolders.Count == 0)
        {
            return [];
        }

        LibraryCache cache = LibraryCacheStore.Load(cachePath, log);
        var coverIndex = new CoverIndex(coverDirectory, log);
        var entries = new List<GameLibraryEntry>(cache.Entries.Count);
        foreach (CachedLibraryEntry cached in cache.Entries)
        {
            if (!IsUnderAnyFolder(cached.Path, normalizedFolders))
            {
                continue;
            }

            entries.Add(CreateEntry(cached, coverIndex));
        }

        SortEntries(entries);
        return deduplicate ? Deduplicate(entries, log) : entries;
    }

    private static bool IsUnderAnyFolder(string path, IReadOnlyList<string> folders)
    {
        foreach (string folder in folders)
        {
            if (string.Equals(path, folder, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string prefix = folder.EndsWith(Path.DirectorySeparatorChar)
                || folder.EndsWith(Path.AltDirectorySeparatorChar)
                ? folder
                : folder + Path.DirectorySeparatorChar;
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Computes game IDs and sector counts for the entries returned by <see cref="BeginScan"/>.
    /// </summary>
    /// <param name="paths">Pending disc paths.</param>
    /// <param name="cachePath">Optional persistent cache path.</param>
    /// <param name="progress">Optional progress receiver for the number of inspected entries.</param>
    /// <param name="coverDirectory">
    /// Optional directory containing cover images named after the disc files.
    /// </param>
    /// <param name="deduplicate">
    /// When true, disc images that share a 3DO game ID are collapsed to one entry.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <param name="cancellationToken">Cancellation token for a superseded scan.</param>
    /// <returns>The enriched entries, sorted by title then path.</returns>
    public static IReadOnlyList<GameLibraryEntry> InspectPending(
        IReadOnlyList<string> paths,
        string? cachePath = null,
        IProgress<int>? progress = null,
        string? coverDirectory = null,
        bool deduplicate = true,
        IAppLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0)
        {
            return [];
        }

        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        var entries = new ConcurrentBag<GameLibraryEntry>();
        var inspected = new ConcurrentDictionary<string, CachedLibraryEntry>(StringComparer.OrdinalIgnoreCase);
        var coverIndex = new CoverIndex(coverDirectory, log);
        var found = 0;
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
        };
        Parallel.ForEach(paths, options, file =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(file);
                GameLibraryEntry? entry = Inspect(file, chdReadAheadHunks: 0, coverIndex, log);
                if (entry is null)
                {
                    return;
                }

                entries.Add(entry);
                if (entry.Error.Length == 0)
                {
                    inspected[file] = CachedLibraryEntry.From(entry, info);
                }

                var count = Interlocked.Increment(ref found);
                if ((count & 15) == 0)
                {
                    progress?.Report(count);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // One malformed container must not fault the parallel scan; the file is
                // simply left out (or reported by Inspect as an error entry).
                log.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Could not inspect library entry {file}."),
                    exception);
            }
        });

        progress?.Report(found);

        if (cachePath is not null && !cancellationToken.IsCancellationRequested)
        {
            LibraryCache cache = LibraryCacheStore.Load(cachePath, log);
            var merged = new Dictionary<string, CachedLibraryEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (CachedLibraryEntry cached in cache.Entries)
            {
                if (!string.IsNullOrWhiteSpace(cached.Path))
                {
                    merged[cached.Path] = cached;
                }
            }

            // Re-inspect unreadable or deleted files on the next scan.
            foreach (var path in paths)
            {
                merged.Remove(path);
            }

            foreach (KeyValuePair<string, CachedLibraryEntry> pair in inspected)
            {
                merged[pair.Key] = pair.Value;
            }

            LibraryCacheStore.Save(cachePath, new LibraryCache { Entries = merged.Values.ToList() }, log);
        }

        var result = entries.ToList();
        SortEntries(result);
        return deduplicate ? Deduplicate(result, log) : result;
    }

    /// <summary>Scans one or more folders, recursively, and returns fully inspected entries.</summary>
    /// <param name="folders">Folders to scan. Missing folders are skipped.</param>
    /// <param name="maximumDepth">Maximum recursion depth (0 scans only the top level).</param>
    /// <param name="cachePath">
    /// Optional cache path. When supplied, unchanged files reuse their previous metadata
    /// instead of reopening and hashing every disc.
    /// </param>
    /// <param name="progress">Optional progress receiver for the number of entries inspected.</param>
    /// <param name="coverDirectory">
    /// Optional directory containing cover images named after the disc files.
    /// </param>
    /// <param name="deduplicate">
    /// When true, disc images that share a 3DO game ID are collapsed to one entry.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <param name="cancellationToken">Cancellation token for a superseded scan.</param>
    /// <returns>Entries sorted by title then path.</returns>
    public static IReadOnlyList<GameLibraryEntry> Scan(
        IEnumerable<string> folders,
        int maximumDepth = 4,
        string? cachePath = null,
        IProgress<int>? progress = null,
        string? coverDirectory = null,
        bool deduplicate = true,
        IAppLogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        GameLibraryScanResult initial = BeginScan(
            folders,
            maximumDepth,
            cachePath,
            coverDirectory,
            deduplicate,
            log,
            cancellationToken);
        if (initial.PendingPaths.Count == 0)
        {
            return initial.Entries;
        }

        IReadOnlyList<GameLibraryEntry> inspected = InspectPending(
            initial.PendingPaths,
            cachePath,
            progress,
            coverDirectory,
            deduplicate,
            log,
            cancellationToken);
        var all = initial.Entries
            .Where(entry => !entry.Pending)
            .Concat(inspected)
            .ToList();
        SortEntries(all);
        return deduplicate ? Deduplicate(all, log) : all;
    }

    /// <summary>
    /// Removes duplicate copies of the same disc. Two folders can contain the same game
    /// (for example the same library on two drives); the 4DO game ID identifies those
    /// copies, so the library lists the game once.
    /// </summary>
    /// <param name="entries">Entries to deduplicate.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The entries in their original order with one entry per known game ID.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is null.</exception>
    public static IReadOnlyList<GameLibraryEntry> Deduplicate(
        IReadOnlyList<GameLibraryEntry> entries,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var byGameId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<GameLibraryEntry>(entries.Count);
        var duplicates = 0;
        foreach (GameLibraryEntry entry in entries)
        {
            if (string.IsNullOrWhiteSpace(entry.GameId))
            {
                result.Add(entry);
                continue;
            }

            if (!byGameId.TryGetValue(entry.GameId, out var index))
            {
                byGameId[entry.GameId] = result.Count;
                result.Add(entry);
                continue;
            }

            duplicates++;
            if (Prefer(entry, result[index]))
            {
                result[index] = entry;
            }
        }

        if (duplicates > 0)
        {
            IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
            log.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Library deduplicated {duplicates} disc(s) that share a 3DO game ID."));
        }

        return result;
    }

    private static bool Prefer(GameLibraryEntry candidate, GameLibraryEntry existing)
    {
        if (candidate.Error.Length == 0 && existing.Error.Length > 0)
        {
            return true;
        }

        if (candidate.Error.Length > 0 && existing.Error.Length == 0)
        {
            return false;
        }

        if (!candidate.Pending && existing.Pending)
        {
            return true;
        }

        if (candidate.Pending && !existing.Pending)
        {
            return false;
        }

        if (candidate.CoverPath.Length > 0 && existing.CoverPath.Length == 0)
        {
            return true;
        }

        return false;
    }

    /// <summary>Builds a library entry for one disc, or returns null for an unsupported file.</summary>
    /// <param name="path">Disc path.</param>
    /// <param name="chdReadAheadHunks">
    /// CHD hunks to pre-decompress. Metadata scans pass zero to avoid background work.
    /// </param>
    /// <param name="coverDirectory">
    /// Optional directory containing cover images named after the disc files.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The entry, or null when the extension is not a supported disc container.</returns>
    public static GameLibraryEntry? Inspect(
        string path,
        int chdReadAheadHunks = 0,
        string? coverDirectory = null,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        return Inspect(path, chdReadAheadHunks, new CoverIndex(coverDirectory, log), log);
    }

    private static GameLibraryEntry? Inspect(
        string path,
        int chdReadAheadHunks,
        CoverIndex coverIndex,
        IAppLogger logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!IsDiscPath(path))
        {
            return null;
        }

        var coverPath = coverIndex.Find(path);
        try
        {
            int sectorCount;
            string gameId;
            if (DiscImageFactory.TryProbe(path, out DiscProbeInfo probe))
            {
                // Archives can hold a full CD image; reading only the metadata keeps a
                // library scan from decompressing several images into memory at once.
                sectorCount = probe.SectorCount;
                gameId = probe.GameId;
            }
            else
            {
                using IDiscSource disc = DiscImageFactory.Open(path, chdReadAheadHunks: chdReadAheadHunks, logger: logger);
                sectorCount = disc.SectorCount;
                gameId = disc.SectorCount >= 2 ? GameId.Compute(disc) : string.Empty;
            }

            GameRecord? record = gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(gameId);
            return new GameLibraryEntry(
                path,
                FormatFor(path),
                sectorCount,
                gameId,
                record?.Name ?? Path.GetFileNameWithoutExtension(path),
                record is not null,
                string.Empty,
                coverPath)
            {
                ReleaseYear = record?.ReleaseYear ?? string.Empty,
                Publisher = record?.Publisher ?? string.Empty,
                Regions = record?.Regions ?? string.Empty,
            };
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Archive parsers can surface arbitrary exceptions for a corrupt container.
            // Keep the entry visible with its error instead of failing the whole scan.
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Skipped unreadable library entry {path}."),
                exception);
            return new GameLibraryEntry(
                path,
                FormatFor(path),
                0,
                string.Empty,
                Path.GetFileNameWithoutExtension(path),
                false,
                exception.Message,
                coverPath);
        }
    }

    /// <summary>
    /// Finds cover art for a disc. A sibling image with the same base name next to the
    /// disc takes precedence (for example <c>game.png</c> beside <c>game.iso</c>);
    /// otherwise the configured cover directory is searched for the same base name.
    /// </summary>
    /// <param name="discPath">Disc path.</param>
    /// <param name="coverDirectory">
    /// Optional directory containing cover images named after the disc files.
    /// </param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The cover path, or an empty string when none exists.</returns>
    public static string FindCover(
        string discPath,
        string? coverDirectory = null,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(discPath);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        return new CoverIndex(coverDirectory, log).Find(discPath);
    }

    private static (List<GameLibraryEntry> Entries, HashSet<string> ClaimedPaths) DiscoverM2Entries(
        HashSet<string> files,
        CoverIndex coverIndex,
        IAppLogger logger,
        CancellationToken cancellationToken)
    {
        var claimedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var romBySet = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var zipCandidates = files
            .Where(static file => string.Equals(Path.GetExtension(file), ".zip", StringComparison.OrdinalIgnoreCase))
            .OrderBy(static file => file, StringComparer.OrdinalIgnoreCase);
        foreach (string zipPath in zipCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!M2BoardCatalog.TryResolve(zipPath, out M2BoardDescriptor descriptor))
            {
                continue;
            }

            try
            {
                using M2LoadedMedia media = M2MediaLoader.Load(zipPath, discPath: null, boardName: descriptor.SetName);
            }
            catch (Exception exception) when (exception is IOException
                or InvalidDataException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Skipped non-M2 library archive {zipPath}."),
                    exception);
                continue;
            }

            claimedPaths.Add(zipPath);
            if (!romBySet.ContainsKey(descriptor.SetName))
            {
                romBySet[descriptor.SetName] = zipPath;
            }
        }

        var entries = new List<GameLibraryEntry>();
        if (romBySet.Count == 0)
        {
            return (entries, claimedPaths);
        }

        var discCandidates = files
            .Where(static file => IsM2DiscCandidate(file))
            .OrderBy(static file => file, StringComparer.OrdinalIgnoreCase);
        foreach (string discPath in discCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            M2BoardDescriptor? board = null;
            var parentName = Path.GetFileName(Path.GetDirectoryName(discPath)) ?? string.Empty;
            var stem = Path.GetFileNameWithoutExtension(discPath);
            if (M2BoardCatalog.TryResolve(parentName, out M2BoardDescriptor parentBoard)
                && HasRomForBoard(romBySet, parentBoard))
            {
                board = parentBoard;
            }
            else if (M2BoardCatalog.TryResolve(stem, out M2BoardDescriptor stemBoard)
                && HasRomForBoard(romBySet, stemBoard))
            {
                board = stemBoard;
            }
            else if (romBySet.ContainsKey("3do_m2") && IsM2HomePrototypeDisc(discPath))
            {
                board = M2BoardCatalog.TryResolve("3do_m2", out M2BoardDescriptor homeBoard)
                    ? homeBoard
                    : null;
            }

            if (board is null)
            {
                continue;
            }

            string? romZip = null;
            if (!romBySet.TryGetValue(board.SetName, out romZip)
                && board.ParentSetName is { } parentSet)
            {
                romBySet.TryGetValue(parentSet, out romZip);
            }

            if (romZip is null)
            {
                continue;
            }

            claimedPaths.Add(discPath);
            entries.Add(new GameLibraryEntry(
                discPath,
                "M2",
                0,
                string.Empty,
                board.DisplayName,
                true,
                string.Empty,
                coverIndex.Find(discPath))
            {
                Platform = GamePlatform.M2,
                M2SetName = board.SetName,
                M2RomZipPath = romZip,
            });
        }

        return (entries, claimedPaths);
    }

    private static bool HasRomForBoard(Dictionary<string, string> romBySet, M2BoardDescriptor board)
    {
        return romBySet.ContainsKey(board.SetName)
            || (board.ParentSetName is { } parent && romBySet.ContainsKey(parent));
    }

    private static bool IsM2DiscCandidate(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".chd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".iso", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cue", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bin", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsM2HomePrototypeDisc(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        return stem.StartsWith("ponponland", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("multimega", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("poly-wip", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("shootr2d", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("oldsmobile", StringComparison.OrdinalIgnoreCase)
            || stem.StartsWith("ols", StringComparison.OrdinalIgnoreCase);
    }

    private static GameLibraryEntry CreateEntry(CachedLibraryEntry cached, CoverIndex coverIndex)
    {
        GameRecord? record = cached.GameId.Length == 0
            ? null
            : GameDatabase.Default.FindByChecksum(cached.GameId);
        return new GameLibraryEntry(
            cached.Path,
            cached.Format,
            cached.SectorCount,
            cached.GameId,
            record?.Name ?? Path.GetFileNameWithoutExtension(cached.Path),
            record is not null,
            cached.Error,
            coverIndex.Find(cached.Path))
        {
            ReleaseYear = record?.ReleaseYear ?? string.Empty,
            Publisher = record?.Publisher ?? string.Empty,
            Regions = record?.Regions ?? string.Empty,
        };
    }

    private static GameLibraryEntry CreatePlaceholder(string path, CoverIndex coverIndex)
    {
        return new GameLibraryEntry(
            path,
            FormatFor(path),
            0,
            string.Empty,
            Path.GetFileNameWithoutExtension(path),
            false,
            string.Empty,
            coverIndex.Find(path),
            Pending: true);
    }

    private static HashSet<string> CollectFolders(
        IEnumerable<string> folders,
        int maximumDepth,
        IAppLogger logger,
        CancellationToken cancellationToken)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                continue;
            }

            CollectFiles(folder, maximumDepth, files, logger, cancellationToken);
        }

        return files;
    }

    private static string FormatFor(string path)
    {
        return Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
    }

    private static void SortEntries(List<GameLibraryEntry> entries)
    {
        entries.Sort(static (left, right) =>
        {
            var title = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
            return title != 0
                ? title
                : string.Compare(left.Path, right.Path, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static void CollectFiles(
        string folder,
        int depth,
        HashSet<string> files,
        IAppLogger logger,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsDiscPath(file))
                {
                    files.Add(Path.GetFullPath(file));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Could not enumerate files in {folder}."),
                exception);
            return;
        }

        if (depth == 0)
        {
            return;
        }

        try
        {
            foreach (var directory in Directory.EnumerateDirectories(folder))
            {
                cancellationToken.ThrowIfCancellationRequested();
                CollectFiles(directory, depth - 1, files, logger, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Could not enumerate subdirectories in {folder}."),
                exception);
        }
    }

    private static bool IsDiscPath(string path)
    {
        var extension = Path.GetExtension(path);
        foreach (var candidate in Extensions)
        {
            if (string.Equals(candidate, extension, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Indexes cover images once per directory instead of probing every possible cover path
    /// for every disc. A cold scan of thousands of discs otherwise spends most of its time in
    /// <see cref="File.Exists(string)"/>.
    /// </summary>
    private sealed class CoverIndex
    {
        private readonly Lock _gate = new();
        private readonly IAppLogger _logger;
        private readonly string? _coverDirectory;
        private readonly Dictionary<string, Dictionary<string, string>> _directoryIndexes =
            new(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string>? _coverIndex;

        internal CoverIndex(string? coverDirectory, IAppLogger logger)
        {
            _logger = logger;
            if (string.IsNullOrWhiteSpace(coverDirectory))
            {
                return;
            }

            try
            {
                _coverDirectory = Path.GetFullPath(coverDirectory);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                _logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Cover directory {coverDirectory} could not be resolved."),
                    exception);
            }
        }

        internal string Find(string discPath)
        {
            var baseName = Path.GetFileNameWithoutExtension(discPath);
            if (baseName.Length == 0)
            {
                return string.Empty;
            }

            string? directory;
            try
            {
                directory = Path.GetDirectoryName(Path.GetFullPath(discPath));
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
            {
                _logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Disc path {discPath} could not be resolved for cover lookup."),
                    exception);
                return string.Empty;
            }

            lock (_gate)
            {
                if (!string.IsNullOrEmpty(directory))
                {
                    Dictionary<string, string> siblings = GetIndex(directory);
                    if (siblings.TryGetValue(baseName, out var sibling))
                    {
                        return sibling;
                    }
                }

                if (_coverDirectory is not null)
                {
                    _coverIndex ??= BuildIndex(_coverDirectory);
                    if (_coverIndex.TryGetValue(baseName, out var cover))
                    {
                        return cover;
                    }
                }
            }

            return string.Empty;
        }

        private Dictionary<string, string> GetIndex(string directory)
        {
            if (!_directoryIndexes.TryGetValue(directory, out Dictionary<string, string>? index))
            {
                index = BuildIndex(directory);
                _directoryIndexes[directory] = index;
            }

            return index;
        }

        private Dictionary<string, string> BuildIndex(string directory)
        {
            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    var rank = CoverRank(Path.GetExtension(file));
                    if (rank < 0)
                    {
                        continue;
                    }

                    var baseName = Path.GetFileNameWithoutExtension(file);
                    if (index.TryGetValue(baseName, out var existing)
                        && CoverRank(Path.GetExtension(existing)) <= rank)
                    {
                        continue;
                    }

                    index[baseName] = file;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _logger.Debug(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Cover directory {directory} could not be searched."),
                    exception);
            }

            return index;
        }

        private static int CoverRank(string extension)
        {
            for (var i = 0; i < CoverExtensions.Length; i++)
            {
                if (string.Equals(CoverExtensions[i], extension, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
