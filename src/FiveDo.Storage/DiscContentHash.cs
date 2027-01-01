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
        AppendInt32(hash, disc.SectorCount);
        if (disc is ITrackedDiscSource { Tracks.Count: > 0 } tracked)
        {
            hash.AppendData("tracked-disc-v1"u8);
            AppendInt32(hash, tracked.Tracks.Count);
            foreach (DiscTrack track in tracked.Tracks)
            {
                AppendInt32(hash, track.Number);
                hash.AppendData([track.IsAudio ? (byte)1 : (byte)0]);
                AppendInt32(hash, track.StartLba);
                AppendInt32(hash, track.SectorCount);
                AppendInt32(hash, track.SectorSize);
                AppendInt32(hash, track.PayloadOffset);
            }

            int bufferSize = Math.Max(disc.SectorSize, 1);
            foreach (DiscTrack track in tracked.Tracks)
            {
                bufferSize = Math.Max(bufferSize, track.SectorSize);
            }

            var buffer = new byte[bufferSize];
            foreach (DiscTrack track in tracked.Tracks)
            {
                for (int lba = track.StartLba; lba < track.EndLba; lba++)
                {
                    if (track.IsAudio)
                    {
                        int read = tracked.ReadTrackSector(lba, buffer);
                        if (read < 0 || read > buffer.Length)
                        {
                            throw new DiscImageException(
                                $"Track {track.Number} reported an invalid sector read at LBA {lba}.");
                        }

                        hash.AppendData(buffer, 0, read);
                    }
                    else
                    {
                        disc.ReadSector(lba, buffer.AsSpan(0, disc.SectorSize));
                        hash.AppendData(buffer, 0, disc.SectorSize);
                    }
                }
            }
        }
        else
        {
            var buffer = new byte[Math.Max(disc.SectorSize, 1)];
            for (var lba = 0; lba < disc.SectorCount; lba++)
            {
                disc.ReadSector(lba, buffer);
                hash.AppendData(buffer, 0, disc.SectorSize);
            }
        }

        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    private static void AppendInt32(IncrementalHash hash, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        hash.AppendData(bytes);
    }
}
