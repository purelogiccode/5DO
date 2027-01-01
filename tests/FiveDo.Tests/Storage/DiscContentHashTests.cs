using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Tests.Storage;

public sealed class DiscContentHashTests
{
    [Fact]
    public void Compute_ChangesWhenALaterSectorChanges()
    {
        var first = new FakeDisc(BuildSectors(0x11));
        var same = new FakeDisc(BuildSectors(0x11));
        var changed = new FakeDisc(BuildSectors(0x22));

        string baseline = DiscContentHash.Compute(first);
        Assert.Equal(baseline, DiscContentHash.Compute(same));
        Assert.False(string.Equals(
            baseline,
            DiscContentHash.Compute(changed),
            StringComparison.Ordinal));
        Assert.Equal(64, baseline.Length);
    }

    [Fact]
    public void Compute_HandlesTrackedMixedModeAndAudioOnlyDiscs()
    {
        var data = new byte[2048];
        data[0] = 7;
        var audio = new byte[2352];
        audio[0] = 9;
        var mixed = new FakeTrackedDisc(data, audio);
        var changedAudio = new FakeTrackedDisc(data, audio, audioWithFirstByte: 10);

        string baseline = DiscContentHash.Compute(mixed);
        Assert.Equal(baseline, DiscContentHash.Compute(new FakeTrackedDisc(data, audio)));
        Assert.NotEqual(baseline, DiscContentHash.Compute(changedAudio), StringComparer.Ordinal);
        Assert.True(DiscContentHash.Compute(new FakeTrackedDisc(null, audio)).Length == 64);
    }

    private static byte[][] BuildSectors(byte value)
    {
        var sectors = new byte[3][];
        for (var sector = 0; sector < sectors.Length; sector++)
        {
            sectors[sector] = new byte[2048];
            sectors[sector].AsSpan().Fill((byte)(value + sector));
        }

        return sectors;
    }

    private sealed class FakeDisc : IDiscSource
    {
        private readonly byte[][] _sectors;

        internal FakeDisc(byte[][] sectors)
        {
            _sectors = sectors;
        }

        public int SectorCount => _sectors.Length;

        public int SectorSize => 2048;

        public void ReadSector(int lba, Span<byte> destination)
        {
            _sectors[lba].AsSpan().CopyTo(destination);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeTrackedDisc : ITrackedDiscSource
    {
        private readonly byte[]? _data;
        private readonly byte[] _audio;

        internal FakeTrackedDisc(byte[]? data, byte[] audio, byte audioWithFirstByte = 9)
        {
            _data = data;
            _audio = (byte[])audio.Clone();
            _audio[0] = audioWithFirstByte;
            if (data is not null)
            {
                Tracks =
                [
                    new DiscTrack(1, DiscTrackKind.Data, 0, 1, 2048),
                    new DiscTrack(2, DiscTrackKind.Audio, 1, 1, 2352),
                ];
            }
            else
            {
                Tracks = [new DiscTrack(1, DiscTrackKind.Audio, 0, 1, 2352)];
            }
        }

        public IReadOnlyList<DiscTrack> Tracks { get; }

        public int TotalSectorCount => Tracks.Count == 2 ? 2 : 1;

        public int SectorCount => TotalSectorCount;

        public int SectorSize => 2048;

        public void ReadSector(int lba, Span<byte> destination)
        {
            if (Tracks[lba].IsAudio || _data is null)
            {
                throw new DiscImageException("audio track has no user data");
            }

            _data.AsSpan().CopyTo(destination);
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            DiscTrack track = Tracks[lba];
            if (track.IsAudio)
            {
                _audio.AsSpan().CopyTo(destination);
                return _audio.Length;
            }

            byte[] trackData = _data!;
            trackData.AsSpan().CopyTo(destination);
            return trackData.Length;
        }

        public void Dispose()
        {
        }
    }
}
