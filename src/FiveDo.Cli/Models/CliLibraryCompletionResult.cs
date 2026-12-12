using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>One library game in a <c>library completion</c> response.</summary>
internal sealed record CliLibraryCompletionEntry(
    string Path,
    string GameId,
    string GameName,
    string Status,
    string CompletedAtUtc);

/// <summary>Result of <c>library completion</c>.</summary>
internal sealed record CliLibraryCompletionResult(
    bool Ok,
    string StatePath,
    int Total,
    int Unset,
    int Playing,
    int Completed,
    int Abandoned,
    string? Updated,
    IReadOnlyList<CliLibraryCompletionEntry> Games);
