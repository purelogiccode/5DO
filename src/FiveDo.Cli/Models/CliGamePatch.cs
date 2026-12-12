using System;
using System.Collections.Generic;

namespace FiveDo.Cli;

internal sealed record CliGamePatchEntry(
    string Id,
    string Name,
    string Group,
    string Author,
    string Notes,
    string File,
    string Format,
    string Sha256,
    string? SourceSha256,
    string? TargetSha256,
    bool Enabled,
    int Order,
    IReadOnlyList<string> Games,
    string Origin);

internal sealed record CliGamePatchListResult(
    bool Ok,
    string? GameId,
    string PatchDirectory,
    string PatchSetHash,
    IReadOnlyList<CliGamePatchEntry> Patches,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

internal sealed record CliGamePatchImportResult(
    bool Ok,
    string GameId,
    CliGamePatchEntry Entry,
    string Document,
    string PatchDirectory);

internal sealed record CliGamePatchActionResult(
    bool Ok,
    string GameId,
    string EntryId,
    bool Enabled,
    bool Removed,
    string PatchSetHash);

internal sealed record CliGamePatchVerificationItem(
    string Id,
    string Name,
    bool Exists,
    bool HashMatches,
    string Path,
    string Message);

internal sealed record CliGamePatchVerifyResult(
    bool Ok,
    string GameId,
    string PatchDirectory,
    string PatchSetHash,
    string? Source,
    long? SourceBytes,
    long? TargetBytes,
    string? SourceSha256,
    string? TargetSha256,
    IReadOnlyList<CliGamePatchVerificationItem> Entries,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors);

internal sealed record CliGamePatchScanItem(
    string Path,
    string Format,
    long Bytes,
    string Sha256);

internal sealed record CliGamePatchScanResult(
    bool Ok,
    string Directory,
    IReadOnlyList<CliGamePatchScanItem> Patches);
