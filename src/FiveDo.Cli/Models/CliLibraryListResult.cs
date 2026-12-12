using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>One library game in a <c>library list</c> response.</summary>
internal sealed record CliLibraryListEntry(
    string Path,
    string GameId,
    string GameName,
    string Format,
    string Compatibility,
    string Grade);

/// <summary>Result of <c>library list</c>.</summary>
internal sealed record CliLibraryListResult(
    bool Ok,
    IReadOnlyList<string> Folders,
    int Total,
    int Playable,
    int Unplayable,
    int Ungraded,
    bool ShowCompatibility,
    IReadOnlyList<CliLibraryListEntry> Games);
