using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Host.Netplay;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Computes the netplay disc identity and content fingerprint, converting disc read
/// failures into a user-facing error instead of an unhandled exception.
/// </summary>
internal static class NetplayDiscIdentity
{
    /// <summary>Tries to compute the disc identity and netplay content hash.</summary>
    /// <param name="disc">Loaded disc source.</param>
    /// <param name="bios1">Primary BIOS image bytes.</param>
    /// <param name="bios2">Optional secondary BIOS image bytes.</param>
    /// <param name="tuning">Emulator tuning that affects execution.</param>
    /// <param name="patchSetHash">Active game patch-set hash, if any.</param>
    /// <param name="discId">Receives the stable disc identity.</param>
    /// <param name="contentHash">Receives the netplay content fingerprint.</param>
    /// <param name="error">Receives the failure reason when hashing fails.</param>
    /// <returns><see langword="true"/> when both values were computed.</returns>
    internal static bool TryCompute(
        IDiscSource disc,
        ReadOnlySpan<byte> bios1,
        ReadOnlySpan<byte> bios2,
        EmulatorTuning tuning,
        string? patchSetHash,
        out string discId,
        out ulong contentHash,
        out string error)
    {
        try
        {
            discId = GameId.Compute(disc);
            contentHash = NetplayContentHash.Compute(
                bios1,
                bios2,
                discId,
                DiscContentHash.Compute(disc),
                tuning,
                patchSetHash);
            error = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or DiscImageException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            discId = string.Empty;
            contentHash = 0;
            error = exception.Message;
            return false;
        }
    }
}
