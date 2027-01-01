using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>One patch that was applied by <see cref="GamePatchSet.Apply"/>.</summary>
/// <param name="Entry">Entry that was applied.</param>
/// <param name="Result">Patch metadata and hashes.</param>
public sealed record GamePatchAppliedEntry(GamePatchEntry Entry, DiscPatchResult Result);

/// <summary>The result of applying an in-memory patch set.</summary>
/// <param name="Disc">Patched disc view. The caller owns and must dispose it.</param>
/// <param name="PatchSetHash">Stable hash of the enabled patch set.</param>
/// <param name="Applied">Applied entries in order.</param>
public sealed record GamePatchApplyResult(
    PatchedDiscSource Disc,
    string PatchSetHash,
    IReadOnlyList<GamePatchAppliedEntry> Applied);

/// <summary>
/// Resolves and applies per-game IPS, BPS, and xdelta3 patches in memory.
/// </summary>
public static class GamePatchSet
{
    /// <summary>
    /// Applies the enabled entries of a resolved patch set to a clean disc source.
    /// </summary>
    /// <param name="source">Clean 2048-byte image. Ownership transfers on success.</param>
    /// <param name="directory">Patch directory used to resolve relative patch paths.</param>
    /// <param name="entries">Resolved entries, including disabled ones.</param>
    /// <param name="verifyFiles">Whether to verify each patch file hash before applying.</param>
    /// <param name="additionalPatchPaths">
    /// Optional ad-hoc patch paths applied after the document entries, in list order.
    /// </param>
    /// <returns>
    /// The patched disc and applied entries, or <see langword="null"/> when no patch is
    /// enabled and no ad-hoc patch was supplied.
    /// </returns>
    /// <exception cref="DiscPatchException">Thrown when a patch is missing, mismatched, or malformed.</exception>
    public static GamePatchApplyResult? Apply(
        IDiscSource source,
        string directory,
        IReadOnlyList<GamePatchEntry> entries,
        bool verifyFiles = true,
        IReadOnlyList<string>? additionalPatchPaths = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entries);
        var plan = new List<PlannedPatch>();
        var hashEntries = new List<GamePatchEntry>(entries);
        foreach (GamePatchEntry entry in entries)
        {
            if (!entry.Enabled || entry.Kind != GamePatchKind.Disc)
            {
                continue;
            }

            if (verifyFiles)
            {
                GamePatchVerification verification = GamePatchStore.Verify(directory, entry);
                if (!verification.Exists || !verification.HashMatches)
                {
                    throw new DiscPatchException(
                        $"Patch '{entry.Name}' failed verification: {verification.Message} "
                        + verification.Path);
                }
            }

            plan.Add(new PlannedPatch(entry.Clone(), GamePatchStore.ResolvePatchPath(directory, entry)));
        }

        if (additionalPatchPaths is not null)
        {
            int adhocOrder = plan.Count;
            for (var i = 0; i < additionalPatchPaths.Count; i++)
            {
                PlannedPatch adHoc = PlanAdHocPatch(additionalPatchPaths[i], adhocOrder + i);
                plan.Add(adHoc);
                hashEntries.Add(adHoc.Entry);
            }
        }

        if (plan.Count == 0)
        {
            return null;
        }

        return ApplyPlan(source, plan, hashEntries);
    }

    /// <summary>
    /// Applies ad-hoc patch files in the supplied order.
    /// </summary>
    /// <param name="source">Clean 2048-byte image. Ownership transfers on success.</param>
    /// <param name="patchPaths">IPS, BPS, or xdelta3 paths.</param>
    /// <returns>The patched disc and a stable hash of the applied files.</returns>
    /// <exception cref="DiscPatchException">Thrown when a patch is missing or malformed.</exception>
    public static GamePatchApplyResult ApplyFiles(IDiscSource source, IReadOnlyList<string> patchPaths)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(patchPaths);
        if (patchPaths.Count == 0)
        {
            throw new ArgumentException("At least one patch path is required.", nameof(patchPaths));
        }

        var plan = new List<PlannedPatch>(patchPaths.Count);
        for (var i = 0; i < patchPaths.Count; i++)
        {
            plan.Add(PlanAdHocPatch(patchPaths[i], i));
        }

        return ApplyPlan(source, plan, plan.ConvertAll(static item => item.Entry));
    }

    private static GamePatchApplyResult ApplyPlan(
        IDiscSource source,
        List<PlannedPatch> plan,
        IReadOnlyList<GamePatchEntry> hashEntries)
    {
        if (!DiscPatch.SupportsInMemoryPatch(source))
        {
            throw new DiscPatchException(
                "In-memory game patches currently support single-track ISO/IMG sources. "
                + "Convert the current disc to ISO first.");
        }

        IDiscSource current = source;
        var ownsCurrent = false;
        var applied = new List<GamePatchAppliedEntry>(plan.Count);
        try
        {
            foreach (PlannedPatch planned in plan)
            {
                var info = new FileInfo(planned.Path);
                if (info.Length > DiscPatch.MaxPatchBytes)
                {
                    throw new DiscPatchException(
                        $"Patch '{planned.Entry.Name}' is {info.Length} bytes; the maximum is "
                        + $"{DiscPatch.MaxPatchBytes}.");
                }

                byte[] patch = File.ReadAllBytes(planned.Path);
                DiscPatchOverlayResult result = DiscPatch.ApplyOverlay(
                    current,
                    patch,
                    planned.Entry.SourceSha256,
                    planned.Entry.TargetSha256,
                    planned.Entry.Sha256);
                current = result.Disc;
                ownsCurrent = true;
                applied.Add(new GamePatchAppliedEntry(planned.Entry.Clone(), result.Result));
            }
        }
        catch
        {
            if (ownsCurrent)
            {
                if (current is PatchedDiscSource failedOverlay)
                {
                    // Source ownership only transfers on success; release the intermediate
                    // overlays without disposing the caller's clean source.
                    failedOverlay.ReleaseOverlaysWithoutSource();
                }
                else
                {
                    current.Dispose();
                }
            }

            throw;
        }

        var patched = (PatchedDiscSource)current;
        string setHash = GamePatchStore.ComputeSetHash(hashEntries);
        patched.PatchSetHash = setHash;
        return new GamePatchApplyResult(patched, patched.PatchSetHash, applied);
    }

    private static PlannedPatch PlanAdHocPatch(string patchPath, int order)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(patchPath);
        string path = Path.GetFullPath(patchPath);
        if (!File.Exists(path))
        {
            throw new DiscPatchException($"The patch file '{patchPath}' does not exist.");
        }

        var info = new FileInfo(path);
        if (info.Length > DiscPatch.MaxPatchBytes)
        {
            throw new DiscPatchException(
                $"Patch '{Path.GetFileName(path)}' is {info.Length} bytes; the maximum is "
                + $"{DiscPatch.MaxPatchBytes}.");
        }

        byte[] patch = File.ReadAllBytes(path);
        DiscPatchFormat format = DiscPatch.DetectFormat(patch);
        var entry = new GamePatchEntry
        {
            Id = $"adhoc-{order + 1}",
            Name = Path.GetFileName(path),
            File = path,
            Format = format,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(patch)),
            Enabled = true,
            Order = order,
        };
        return new PlannedPatch(entry, path);
    }

    private sealed record PlannedPatch(GamePatchEntry Entry, string Path);
}
