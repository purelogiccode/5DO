using System.Collections.Generic;

namespace FiveDo.Cli;

/// <summary>Result of <c>memory read</c>.</summary>
/// <param name="Ok">Whether the read completed.</param>
/// <param name="State">Absolute save-state path.</param>
/// <param name="Region">Region identifier.</param>
/// <param name="Address">First region-relative address.</param>
/// <param name="Length">Number of bytes read.</param>
/// <param name="BytesPerRow">Bytes per dump row.</param>
/// <param name="ProgramCounter">Program counter captured in the state.</param>
/// <param name="Frame">Emulated frame captured in the state.</param>
/// <param name="MemoryLayout">DRAM/VRAM layout description.</param>
/// <param name="Dump">Formatted hex and ASCII dump.</param>
/// <param name="OutputPath">Optional path that received the dump text.</param>
internal sealed record CliMemoryReadResult(
    bool Ok,
    string State,
    string Region,
    uint Address,
    int Length,
    int BytesPerRow,
    uint ProgramCounter,
    long Frame,
    string MemoryLayout,
    string Dump,
    string? OutputPath);

/// <summary>One memory-search match.</summary>
/// <param name="Region">Region containing the match.</param>
/// <param name="Address">Region-relative address.</param>
/// <param name="AbsoluteAddress">CPU-visible absolute address.</param>
/// <param name="Length">Matched byte count.</param>
/// <param name="Preview">Printable preview.</param>
internal sealed record CliMemoryMatch(
    string Region,
    uint Address,
    uint AbsoluteAddress,
    int Length,
    string Preview);

/// <summary>Result of <c>memory search</c>.</summary>
/// <param name="Ok">Whether the search completed.</param>
/// <param name="State">Absolute save-state path.</param>
/// <param name="Region">Region identifier.</param>
/// <param name="Type">Search value format.</param>
/// <param name="Query">Search value.</param>
/// <param name="IgnoreCase">Whether text matching ignores ASCII case.</param>
/// <param name="Count">Number of returned matches.</param>
/// <param name="Truncated">Whether the result limit was reached.</param>
/// <param name="Results">Matches in ascending address order.</param>
internal sealed record CliMemorySearchResult(
    bool Ok,
    string State,
    string Region,
    string Type,
    string Query,
    bool IgnoreCase,
    int Count,
    bool Truncated,
    IReadOnlyList<CliMemoryMatch> Results);
