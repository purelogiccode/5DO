using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Host;

/// <summary>Result of validating one runtime game-patch entry.</summary>
/// <param name="Ok">Whether the entry is valid.</param>
/// <param name="Message">Human-readable result.</param>
/// <param name="SourceSha256">Clean-image SHA-256 reported by a disc validation, if any.</param>
/// <param name="TargetSha256">Patched-image SHA-256 reported by a disc validation, if any.</param>
public sealed record GamePatchValidationResult(
    bool Ok,
    string Message,
    string? SourceSha256 = null,
    string? TargetSha256 = null);

/// <summary>Validates runtime game-patch entries before they are saved or booted.</summary>
public static class GamePatchValidation
{
    /// <summary>Validates a patch entry's code or file, optionally against a clean image.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="entry">Entry to validate.</param>
    /// <param name="discPath">Optional clean ISO/IMG used for source/target validation.</param>
    /// <param name="logger">Optional logger for disc diagnostics.</param>
    /// <returns>The validation result.</returns>
    public static GamePatchValidationResult Validate(
        string directory,
        GamePatchEntry entry,
        string? discPath = null,
        IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind == GamePatchKind.Ram)
        {
            if (string.IsNullOrWhiteSpace(entry.Code))
            {
                return new GamePatchValidationResult(false, "The RAM code is empty.");
            }

            try
            {
                _ = MemoryPatch.Parse(entry.Code);
                return new GamePatchValidationResult(
                    true,
                    "The RAM code is valid and will be written once when the game boots.");
            }
            catch (FormatException exception)
            {
                return new GamePatchValidationResult(false, exception.Message);
            }
        }

        GamePatchVerification verification = GamePatchStore.Verify(directory, entry);
        if (!verification.Exists || !verification.HashMatches)
        {
            return new GamePatchValidationResult(false, verification.Message);
        }

        if (string.IsNullOrWhiteSpace(discPath) || !File.Exists(discPath))
        {
            return new GamePatchValidationResult(
                true,
                $"{verification.Message} Open the clean ISO/IMG to validate source and target hashes.");
        }

        try
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath, logger: logger);
            byte[] patch = File.ReadAllBytes(verification.Path);
            DiscPatchOverlayResult applied = DiscPatch.ApplyOverlay(
                disc,
                patch,
                entry.SourceSha256,
                entry.TargetSha256,
                entry.Sha256);
            applied.Disc.Dispose();
            return new GamePatchValidationResult(
                true,
                "The patch applies cleanly to the clean image.",
                applied.Result.SourceSha256,
                applied.Result.TargetSha256);
        }
        catch (Exception exception) when (exception is DiscPatchException
            or IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            return new GamePatchValidationResult(false, exception.Message);
        }
    }
}
