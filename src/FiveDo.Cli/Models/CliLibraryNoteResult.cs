using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>One library game in a <c>library note</c> response.</summary>
internal sealed record CliLibraryNoteEntry(
    string Path,
    string GameId,
    string GameName,
    string Notes);

/// <summary>Result of <c>library note</c>.</summary>
internal sealed record CliLibraryNoteResult(
    bool Ok,
    string StatePath,
    int Total,
    int WithNotes,
    string? Updated,
    IReadOnlyList<CliLibraryNoteEntry> Games);
