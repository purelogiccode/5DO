using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>Track data encoding categories used by the ATAPI command layer.</summary>
internal enum M2TrackType
{
    Mode1 = 0,
    Mode1Raw = 1,
    Mode2 = 2,
    Mode2Form1 = 3,
    Mode2Form2 = 4,
    Mode2FormMix = 5,
    Mode2Raw = 6,
    Audio = 7,
}

/// <summary>
/// Adapter presenting a 5DO tracked disc source with the MAME cdrom_file query
/// surface needed by the ATAPI/CR589 command implementation.
/// </summary>
internal sealed class M2Disc
{
    private readonly ITrackedDiscSource? _source;
    private readonly List<DiscTrack> _tracks = [];

    public M2Disc(ITrackedDiscSource? source)
    {
        _source = source;
        if (source is not null)
        {
            foreach (DiscTrack track in source.Tracks)
            {
                _tracks.Add(track);
            }
        }
    }

    public bool Exists => _source is not null && _tracks.Count > 0;

    public int LastTrack => _tracks.Count;

    public int LastSession => 1;

    public uint TotalSectors
    {
        get
        {
            if (_tracks.Count == 0)
            {
                return 0;
            }

            DiscTrack last = _tracks[^1];
            return (uint)last.EndLba;
        }
    }

    public uint GetTrack(uint lba)
    {
        for (int i = 0; i < _tracks.Count; i++)
        {
            DiscTrack track = _tracks[i];
            uint nextStart = i + 1 < _tracks.Count ? (uint)_tracks[i + 1].StartLba : (uint)track.EndLba;
            if (lba < nextStart)
            {
                return (uint)i;
            }
        }

        return 0;
    }

    public uint GetTrackStart(uint track)
    {
        if (track == 0xAA)
        {
            return TotalSectors;
        }

        if (track >= (uint)_tracks.Count)
        {
            return TotalSectors;
        }

        return (uint)_tracks[(int)track].StartLba;
    }

    public M2TrackType GetTrackType(int track)
    {
        if (track < 0 || track >= _tracks.Count)
        {
            return M2TrackType.Mode1;
        }

        DiscTrack t = _tracks[track];
        if (t.IsAudio)
        {
            return M2TrackType.Audio;
        }

        return t.SectorSize switch
        {
            2352 when t.PayloadOffset == 16 => M2TrackType.Mode1Raw,
            2352 => M2TrackType.Mode2Raw,
            2336 => M2TrackType.Mode2,
            2324 => M2TrackType.Mode2Form2,
            _ => M2TrackType.Mode1,
        };
    }

    public bool IsAudio(uint lba)
    {
        int track = (int)GetTrack(lba);
        return GetTrackType(track) == M2TrackType.Audio;
    }

    public uint GetAdrControl(int track)
    {
        int index = track;
        if (track == 0xAA)
        {
            index = Math.Max(0, _tracks.Count - 1);
        }
        else if (track >= _tracks.Count)
        {
            index = 0;
        }

        bool audio = index < _tracks.Count && _tracks[index].IsAudio;
        return audio ? 0x10u : 0x14u;
    }

    public static int GetTrackIndex(uint lba) => 1;

    public bool ReadUserData(uint lba, Span<byte> destination)
    {
        if (_source is null || _tracks.Count == 0)
        {
            return false;
        }

        if (lba >= TotalSectors)
        {
            return false;
        }

        DiscTrack track = _tracks[(int)GetTrack(lba)];
        if (track.IsAudio)
        {
            return false;
        }

        try
        {
            _source.ReadSector((int)lba, destination[..2048]);
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public bool ReadRawSector(uint lba, Span<byte> destination)
    {
        if (_source is null || _tracks.Count == 0 || lba >= TotalSectors)
        {
            return false;
        }

        int trackIndex = (int)GetTrack(lba);
        DiscTrack track = _tracks[trackIndex];
        M2TrackType type = GetTrackType(trackIndex);
        try
        {
            if (type == M2TrackType.Audio)
            {
                return _source.ReadTrackSector((int)lba, destination[..2352]) == 2352;
            }

            if (track.SectorSize == 2352)
            {
                return _source.ReadTrackSector((int)lba, destination[..2352]) == 2352;
            }

            destination[..2352].Clear();
            if (track.SectorSize == 2048)
            {
                WriteMode1RawHeader(destination, lba);
                if (!ReadUserData(lba, destination[16..]))
                {
                    return false;
                }

                return true;
            }

            if (track.SectorSize == 2336)
            {
                return _source.ReadTrackSector((int)lba, destination[..2336]) == 2336;
            }

            if (track.SectorSize == 2324)
            {
                return _source.ReadTrackSector((int)lba, destination[..2324]) == 2324;
            }

            return false;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentOutOfRangeException or ArgumentException)
        {
            return false;
        }
    }

    private static void WriteMode1RawHeader(Span<byte> destination, uint lba)
    {
        destination[0] = 0x00;
        for (int i = 1; i < 11; i++)
        {
            destination[i] = 0xFF;
        }

        destination[11] = 0x00;
        uint frame = lba + 150;
        uint minutes = frame / (60 * 75);
        uint seconds = (frame / 75) % 60;
        uint frames = frame % 75;
        destination[12] = ToBcd(minutes % 100);
        destination[13] = ToBcd(seconds);
        destination[14] = ToBcd(frames);
        destination[15] = 0x01;
    }

    private static byte ToBcd(uint value)
    {
        return (byte)(((value / 10) << 4) | (value % 10));
    }
}
