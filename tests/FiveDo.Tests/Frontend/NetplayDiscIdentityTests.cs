using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia;

namespace FiveDo.Tests.Frontend;

public sealed class NetplayDiscIdentityTests
{
    [Fact]
    public void TryCompute_ComputesIdentityForReadableDisc()
    {
        var disc = new FakeDisc(failAtSector: -1);
        byte[] bios = new byte[16];
        bios.AsSpan().Fill(0x5A);

        Assert.True(NetplayDiscIdentity.TryCompute(
            disc,
            bios,
            ReadOnlySpan<byte>.Empty,
            EmulatorTuning.Default,
            patchSetHash: null,
            out string discId,
            out ulong contentHash,
            out string error));

        Assert.Equal(string.Empty, error);
        Assert.Equal(32, discId.Length);
        Assert.NotEqual(0UL, contentHash);
    }

    [Fact]
    public void TryCompute_ReportsDiscReadFailureInsteadOfThrowing()
    {
        var disc = new FakeDisc(failAtSector: 2);

        Assert.False(NetplayDiscIdentity.TryCompute(
            disc,
            new byte[16],
            ReadOnlySpan<byte>.Empty,
            EmulatorTuning.Default,
            patchSetHash: null,
            out string discId,
            out ulong contentHash,
            out string error));

        Assert.Equal(string.Empty, discId);
        Assert.Equal(0UL, contentHash);
        Assert.Contains("LBA 2", error, StringComparison.Ordinal);
    }

    private sealed class FakeDisc : IDiscSource
    {
        private readonly int _failAtSector;

        internal FakeDisc(int failAtSector)
        {
            _failAtSector = failAtSector;
        }

        public int SectorCount => 4;

        public int SectorSize => 2048;

        public void ReadSector(int lba, Span<byte> destination)
        {
            if (lba == _failAtSector)
            {
                throw new IOException($"CHD sector read failed at LBA {lba}.");
            }

            destination[..2048].Fill((byte)(lba + 1));
        }

        public void Dispose()
        {
        }
    }
}
