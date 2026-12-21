using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CHDSharp;
using CHDSharp.Models;
using FiveDo.Core;

namespace FiveDo.Storage.Chd;

/// <summary>
/// A read-only 3DO disc image backed by a MAME CHD file through the pure C# CHDSharp library.
/// </summary>
/// <remarks>
/// 3DO software is distributed on CD-ROM. CHDSharp exposes CD CHDs as 2352-byte raw sectors
/// (plus optional subcode); this adapter exposes both the normalized 2048-byte user-data
/// stream and the native track sectors, including Red Book audio tracks.
/// <para>
/// Flat CHDs created from a cooked ISO with <c>chdman createdvd</c> (or
/// <c>createhd</c> with 2048-byte units) have no CD track table. Those are exposed as a
/// single 2048-byte data track, which is sufficient for data-only 3DO discs.
/// </para>
/// </remarks>
public sealed class ChdDiscImage : ITrackedDiscSource
{
    /// <summary>The 3DO user-data sector size.</summary>
    public const int UserDataSectorSize = 2048;

    private const int RawSectorSize = 2352;

    private readonly ChdFile _chd;
    private readonly byte[] _rawSector = new byte[RawSectorSize];
    private readonly int[]? _trackRawStart;
    private readonly bool _flat;
    private bool _disposed;

    private ChdDiscImage(ChdFile chd, IReadOnlyList<DiscTrack> tracks, int[]? trackRawStart, bool flat)
    {
        _chd = chd;
        Tracks = tracks;
        _trackRawStart = trackRawStart;
        _flat = flat;
        TotalSectorCount = tracks.Sum(static track => track.SectorCount);
    }

    /// <summary>Gets the tracks in disc order.</summary>
    public IReadOnlyList<DiscTrack> Tracks { get; }

    /// <summary>Gets the total number of logical sectors across all tracks.</summary>
    public int TotalSectorCount { get; }

    /// <summary>Gets the number of logical sectors across all tracks.</summary>
    public int SectorCount => TotalSectorCount;

    /// <summary>Gets the user-data sector size (2048 bytes).</summary>
    public int SectorSize => UserDataSectorSize;

    /// <summary>Opens a CHD disc image.</summary>
    /// <param name="path">Path to the CHD file.</param>
    /// <param name="parentPath">Optional parent CHD path for a differential child image.</param>
    /// <param name="readAheadHunks">
    /// Number of hunks to pre-decompress in the background. Zero disables read-ahead.
    /// </param>
    /// <returns>An open <see cref="ChdDiscImage"/>.</returns>
    /// <exception cref="InvalidDataException">
    /// The file is not a supported 3DO CHD image (CD track table or a flat 2048-byte-sector image).
    /// </exception>
    public static ChdDiscImage Open(string path, string? parentPath = null, int readAheadHunks = 4)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(readAheadHunks);

        ChdFile? chd;
        ChdError error;
        if (parentPath is null)
        {
            error = ChdFile.Open(path, out chd);
        }
        else
        {
            error = ChdFile.Open(path, parentPath, out chd);
        }

        if (error != ChdError.Chderrnone || chd is null)
        {
            throw new InvalidDataException($"Not a readable CHD image ({error.GetMessage()}): '{path}'.");
        }

        try
        {
            if (!chd.IsCd)
            {
                return OpenFlat(chd, path, readAheadHunks);
            }

            IReadOnlyList<ChdTrackInfo>? tracks = chd.Tracks;
            if (tracks is null || tracks.Count == 0)
            {
                throw new InvalidDataException($"CHD has no track table: '{path}'.");
            }

            ChdTrackInfo? dataTrack = tracks.FirstOrDefault(track => track.TrackType != ChdTrackType.Audio);
            if (dataTrack is not null && dataTrack.Frames <= 0)
            {
                throw new InvalidDataException($"CHD data track has no sectors: '{path}'.");
            }

            var discTracks = new List<DiscTrack>(tracks.Count);
            var rawStarts = new List<int>(tracks.Count);
            var logicalStarts = new List<int>(tracks.Count);
            var validTracks = new List<ChdTrackInfo>(tracks.Count);
            long logicalCursor = 0;
            long chdCursor = 0;
            foreach (ChdTrackInfo track in tracks)
            {
                if (track.Frames <= 0)
                {
                    continue;
                }

                validTracks.Add(track);

                // Match MAME's cdrom_file CHD layout. Track pregaps without stored
                // sector data advance the logical track start, while CHD physical
                // frames advance by the track's own frame count plus 4-frame
                // alignment padding ("extra" frames).
                var isFirstTrack = validTracks.Count == 1;
                int pregap = Math.Max(0, track.PreGap);
                long logicalStart;
                if (track.PreGapDataSize == 0)
                {
                    // Pregap data is not stored: reserve its logical sectors before the track.
                    logicalCursor += pregap;
                    logicalStart = logicalCursor;
                }
                else if (isFirstTrack)
                {
                    // A stored first-track pregap precedes the addressable track data in the
                    // CHD frame stream but is not part of the logical LBA space.
                    logicalStart = 0;
                }
                else
                {
                    // Stored pregap data belongs to the previous track's logical span; this
                    // track's data starts after its pregap.
                    logicalStart = logicalCursor + pregap;
                }

                logicalStarts.Add(checked((int)logicalStart));
                rawStarts.Add(checked((int)(chdCursor + (track.PreGapDataSize > 0 ? pregap : 0))));

                long postgap = Math.Max(0, track.PostGap);
                logicalCursor += postgap;
                chdCursor += (long)track.Frames + Math.Max(0, track.ExtraFrames);
                if (track.PreGapDataSize > 0 && isFirstTrack)
                {
                    logicalCursor += Math.Max(0, track.Frames - pregap);
                }
                else
                {
                    logicalCursor += track.Frames;
                }
            }

            for (var index = 0; index < logicalStarts.Count; index++)
            {
                ChdTrackInfo track = validTracks[index];
                bool audio = track.TrackType == ChdTrackType.Audio;
                int sectorSize = audio ? RawSectorSize : track.DataSize;
                int startLba = logicalStarts[index];
                int endLba = index + 1 < logicalStarts.Count
                    ? logicalStarts[index + 1]
                    : checked((int)logicalCursor);
                int sectorCount = Math.Max(1, endLba - startLba);
                var discTrack = new DiscTrack(
                    track.TrackNumber,
                    audio ? DiscTrackKind.Audio : DiscTrackKind.Data,
                    startLba,
                    sectorCount,
                    sectorSize,
                    GetPayloadOffset(track));
                discTracks.Add(discTrack);
            }

            if (readAheadHunks > 0)
            {
                chd.ConfigureReadAhead(readAheadHunks);
            }

            return new ChdDiscImage(chd, discTracks, rawStarts.ToArray(), flat: false);
        }
        catch
        {
            chd.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens a flat CHD whose decompressed image is a cooked 2048-byte-sector ISO stream.
    /// </summary>
    private static ChdDiscImage OpenFlat(ChdFile chd, string path, int readAheadHunks)
    {
        if (chd.UnitBytes != UserDataSectorSize)
        {
            throw new InvalidDataException(
                $"CHD is not a CD image and its {chd.UnitBytes}-byte units are not 3DO 2048-byte sectors: '{path}'. "
                + "Re-create it with chdman createcd, or createdvd for a cooked 2048-byte ISO.");
        }

        if (chd.TotalBytes % UserDataSectorSize != 0)
        {
            throw new InvalidDataException(
                $"Flat CHD image '{path}' is not a whole number of 2048-byte 3DO sectors.");
        }

        int sectorCount = checked((int)(chd.TotalBytes / UserDataSectorSize));
        if (sectorCount < 2)
        {
            throw new InvalidDataException($"Flat CHD image '{path}' is too small to be a 3DO disc.");
        }

        if (readAheadHunks > 0)
        {
            chd.ConfigureReadAhead(readAheadHunks);
        }

        var track = new DiscTrack(1, DiscTrackKind.Data, 0, sectorCount, UserDataSectorSize);
        return new ChdDiscImage(chd, [track], null, flat: true);
    }

    /// <summary>Reads one 2048-byte user-data sector from a data track.</summary>
    /// <param name="lba">Logical block address, zero-based.</param>
    /// <param name="destination">Destination span of at least 2048 bytes.</param>
    public void ReadSector(int lba, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(lba);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lba, TotalSectorCount);
        if (destination.Length < UserDataSectorSize)
        {
            throw new ArgumentException("Destination must hold one 2048-byte 3DO sector.", nameof(destination));
        }

        if (_flat)
        {
            ReadFlatSector(lba, destination);
            return;
        }

        DiscTrack? track = LocateTrack(lba, out int rawLba);
        if (track is null || track.IsAudio)
        {
            throw new InvalidDataException($"LBA {lba} is not a data track sector.");
        }

        ReadRawSector(rawLba);
        _rawSector.AsSpan(track.PayloadOffset, UserDataSectorSize).CopyTo(destination);
    }

    /// <summary>Reads one native track sector (2048, 2336, or 2352 bytes).</summary>
    /// <param name="lba">Logical block address.</param>
    /// <param name="destination">Destination span.</param>
    /// <returns>The number of bytes written.</returns>
    public int ReadTrackSector(int lba, Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(lba);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lba, TotalSectorCount);
        DiscTrack track;
        int rawLba;
        if (_flat)
        {
            track = Tracks[0];
            rawLba = lba;
        }
        else
        {
            track = LocateTrack(lba, out rawLba)
                ?? throw new InvalidDataException($"LBA {lba} is outside the CHD track table.");
        }

        if (destination.Length < track.SectorSize)
        {
            throw new ArgumentException(
                $"Destination must hold {track.SectorSize} bytes for track {track.Number}.",
                nameof(destination));
        }

        if (_flat)
        {
            ReadFlatSector(lba, destination);
            return track.SectorSize;
        }

        ReadRawSector(rawLba);
        if (track.IsAudio)
        {
            // CHD stores Red Book audio byte-swapped (cdrom_file::track_info::swap).
            for (var i = 0; i < RawSectorSize; i += 2)
            {
                (_rawSector[i], _rawSector[i + 1]) = (_rawSector[i + 1], _rawSector[i]);
            }
        }

        // CHDSharp returns the frame's data at offset zero and zero-pads shorter
        // data sizes. ReadSector applies PayloadOffset to reach the 2048-byte user
        // data, but the native track sector itself starts at the frame start.
        _rawSector.AsSpan(0, track.SectorSize).CopyTo(destination);
        return track.SectorSize;
    }

    /// <summary>Disposes the underlying CHD reader.</summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _chd.Dispose();
            _disposed = true;
        }
    }

    private DiscTrack? LocateTrack(int lba, out int rawLba)
    {
        if (_trackRawStart is not null)
        {
            for (var index = 0; index < Tracks.Count; index++)
            {
                DiscTrack track = Tracks[index];
                if (track.Contains(lba))
                {
                    rawLba = _trackRawStart[index] + (lba - track.StartLba);
                    return track;
                }
            }
        }

        rawLba = lba;
        return null;
    }

    private void ReadRawSector(int rawLba)
    {
        ulong byteOffset = (ulong)(uint)rawLba * _chd.UnitBytes;
        ChdError error = _chd.Read(byteOffset, _rawSector, 0, RawSectorSize, CancellationToken.None);
        if (error != ChdError.Chderrnone)
        {
            throw new IOException($"CHD sector read failed ({error.GetMessage()}) at LBA {rawLba}.");
        }
    }

    private void ReadFlatSector(int lba, Span<byte> destination)
    {
        ChdError error = _chd.Read(
            (ulong)lba * UserDataSectorSize,
            _rawSector,
            0,
            UserDataSectorSize,
            CancellationToken.None);
        if (error != ChdError.Chderrnone)
        {
            throw new IOException($"CHD sector read failed ({error.GetMessage()}) at LBA {lba}.");
        }

        _rawSector.AsSpan(0, UserDataSectorSize).CopyTo(destination);
    }

    private static int GetPayloadOffset(ChdTrackInfo track)
    {
        if (track.TrackType == ChdTrackType.Audio)
        {
            return 0;
        }

        return GetUserDataOffset(track);
    }

    private static int GetUserDataOffset(ChdTrackInfo track)
    {
        // CHDSharp returns a 2352-byte sector buffer. Cooked 2048 tracks store the
        // payload at offset 0; 2336-byte Mode 2 frames start with the 8-byte
        // subheader; 2324-byte Form 2 frames start with user data; raw 2352 frames
        // carry the 16-byte sync/header (Mode 1) or 24-byte sync/header/subheader
        // (Mode 2).
        return track.DataSize switch
        {
            UserDataSectorSize => 0,
            2336 => 8,
            2324 => 0,
            RawSectorSize => track.TrackType switch
            {
                ChdTrackType.Mode1 or ChdTrackType.Mode1Raw => 16,
                ChdTrackType.Mode2 or ChdTrackType.Mode2Raw or ChdTrackType.Mode2Form1
                    or ChdTrackType.Mode2FormMix => 24,
                _ => throw new InvalidDataException(
                    $"Unsupported CHD track type {track.TrackType} ({track.GetTypeString()}); 3DO expects Mode 1 or Mode 2 data."),
            },
            _ => throw new InvalidDataException(
                $"Unsupported CHD track data size {track.DataSize} ({track.GetTypeString()}); 3DO expects 2048, 2336, 2324, or 2352-byte data."),
        };
    }
}
