using System.Collections.Generic;

namespace FiveDo.Storage;

/// <summary>The resolved, ordered patch entries for one game.</summary>
/// <param name="GameId">The normalized game ID.</param>
/// <param name="Entries">All entries, including disabled ones, in apply order.</param>
/// <param name="Warnings">Non-fatal ordering or duplicate warnings.</param>
/// <param name="Errors">Fatal validation failures.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The CLI, desktop, and tests consume the resolved patch set.")]
public sealed record GamePatchResolution(
    string GameId,
    IReadOnlyList<GamePatchEntry> Entries,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors)
{
    /// <summary>Gets a value indicating whether the patch set can be applied.</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>Gets the enabled entries in apply order.</summary>
    public IReadOnlyList<GamePatchEntry> EnabledEntries
    {
        get
        {
            var enabled = new List<GamePatchEntry>(Entries.Count);
            foreach (GamePatchEntry entry in Entries)
            {
                if (entry.Enabled)
                {
                    enabled.Add(entry);
                }
            }

            return enabled;
        }
    }
}

/// <summary>Metadata discovered by scanning a directory for patch files.</summary>
/// <param name="Path">Absolute patch path.</param>
/// <param name="Format">Detected format.</param>
/// <param name="Bytes">Patch file size.</param>
/// <param name="Sha256">Lowercase patch SHA-256.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The CLI and desktop scan results expose the file metadata.")]
public sealed record GamePatchScanItem(
    string Path,
    DiscPatchFormat Format,
    long Bytes,
    string Sha256);

/// <summary>Result of verifying one entry's patch file.</summary>
/// <param name="Entry">Entry that was checked.</param>
/// <param name="Path">Resolved patch path.</param>
/// <param name="Exists">Whether the file exists.</param>
/// <param name="HashMatches">Whether the recorded SHA-256 matches the file.</param>
/// <param name="ActualSha256">Actual file SHA-256, or an empty string when missing.</param>
/// <param name="Message">Human-readable result.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The CLI and desktop verification views consume the entry and hash.")]
public sealed record GamePatchVerification(
    GamePatchEntry Entry,
    string Path,
    bool Exists,
    bool HashMatches,
    string ActualSha256,
    string Message);
