using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>One file or record in a <c>library data</c> response.</summary>
internal sealed record CliGameDataEntry(
    string Kind,
    string Path,
    string Key,
    long Bytes,
    string Size,
    string Description,
    bool CanDelete,
    string RefusalReason);

/// <summary>One category in a <c>library data</c> response.</summary>
internal sealed record CliGameDataCategory(
    string Category,
    string Name,
    int Items,
    long Bytes,
    string Size,
    IReadOnlyList<CliGameDataEntry> Entries);

/// <summary>Result of <c>library data</c>.</summary>
internal sealed record CliLibraryDataResult(
    bool Ok,
    string GameId,
    string GameName,
    string DiscPath,
    long TotalBytes,
    string TotalSize,
    IReadOnlyList<CliGameDataCategory> Categories);

/// <summary>One orphan candidate in a <c>library clean</c> response.</summary>
internal sealed record CliLibraryCleanEntry(
    string Category,
    string Kind,
    string Path,
    string Key,
    long Bytes,
    string Size,
    string Description,
    bool CanDelete,
    string RefusalReason);

/// <summary>Result of <c>library clean</c>.</summary>
internal sealed record CliLibraryCleanResult(
    bool Ok,
    bool DryRun,
    int Orphans,
    long Bytes,
    string Size,
    int Deleted,
    long FreedBytes,
    string FreedSize,
    IReadOnlyList<CliLibraryCleanEntry> Entries,
    IReadOnlyList<string> Refused,
    IReadOnlyList<string> Errors);
