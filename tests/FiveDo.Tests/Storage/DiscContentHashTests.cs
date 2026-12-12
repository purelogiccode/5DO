using System;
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
}
