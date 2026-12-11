using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>One RAM-search candidate.</summary>
internal sealed record CliRamSearchEntry(uint Address, uint Value, string WriteCode);

/// <summary>Result of <c>cheat search</c>.</summary>
internal sealed record CliRamSearchResult(
    bool Ok,
    string State,
    string? ScanInput,
    string? ScanOutput,
    string Size,
    int Alignment,
    string Comparison,
    int Count,
    bool Truncated,
    IReadOnlyList<CliRamSearchEntry> Results);
