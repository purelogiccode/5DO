using System;
using System.Security.Cryptography;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>
/// Computes a full user-data fingerprint for a disc image.
/// </summary>
/// <remarks>
/// The 4DO game ID hashes only the first two sectors, which is enough to identify a
/// retail disc but not enough for netplay: two patched images can share the ID while
/// differing later in the data track. This fingerprint streams every 2048-byte sector so
/// the netplay handshake can reject a content mismatch before the first read diverges.
/// </remarks>
public static class DiscContentHash
{
    /// <summary>Computes a lowercase SHA-256 fingerprint over the data sectors.</summary>
    /// <param name="disc">Disc image to fingerprint. The caller owns and disposes it.</param>
    /// <returns>A 64-character lowercase SHA-256 string.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the disc is null.</exception>
    /// <exception cref="DiscImageException">Thrown when a sector cannot be read.</exception>
    public static string Compute(IDiscSource disc)
    {
        ArgumentNullException.ThrowIfNull(disc);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, disc.SectorCount);
        hash.AppendData(length);
        var buffer = new byte[Math.Max(disc.SectorSize, 1)];
        for (var lba = 0; lba < disc.SectorCount; lba++)
        {
            disc.ReadSector(lba, buffer);
            hash.AppendData(buffer, 0, disc.SectorSize);
        }

        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }
}
