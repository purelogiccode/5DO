using System;
using System.Linq;
using FiveDo.Cheats;
using FiveDo.Core;

namespace FiveDo.Tests.Cheats;

/// <summary>Covers the UX-48 RAM search engine.</summary>
public sealed class RamSearchTests
{
    [Fact]
    public void FirstScan_FindsLittleEndianValuesAndRespectsAlignment()
    {
        byte[] ram = new byte[32];
        Write(ram, 4, 0x1234, RamSearchSize.Word);
        Write(ram, 8, 0x1234, RamSearchSize.Word);
        Write(ram, 10, 0x1234, RamSearchSize.Word);

        var search = new RamSearch(RamSearchSize.Word, alignment: 4);
        var results = search.FirstScan(ram, 0x1234);

        Assert.Equal([4u, 8u], results.Select(result => result.Address));
        Assert.All(results, result => Assert.Equal(0x1234u, result.Value));
    }

    [Fact]
    public void NextScan_FiltersEqualLessGreaterAndChanged()
    {
        byte[] first = new byte[16];
        Write(first, 0, 25, RamSearchSize.Dword);
        Write(first, 4, 25, RamSearchSize.Dword);
        Write(first, 8, 25, RamSearchSize.Dword);
        byte[] second = [.. first];
        Write(second, 0, 10, RamSearchSize.Dword);
        Write(second, 4, 30, RamSearchSize.Dword);
        Write(second, 8, 50, RamSearchSize.Dword);

        Assert.Equal(
            [4u, 8u],
            CreateSearch(first).NextScan(second, RamSearchComparison.Greater, 20)
                .Select(result => result.Address));
        Assert.Equal(
            [0u],
            CreateSearch(first).NextScan(second, RamSearchComparison.Less, 20)
                .Select(result => result.Address));
        Assert.Equal(
            [0u, 4u, 8u],
            CreateSearch(first).NextScan(second, RamSearchComparison.Changed)
                .Select(result => result.Address));
        Assert.Empty(CreateSearch(first).NextScan(second, RamSearchComparison.Unchanged));
    }

    [Fact]
    public void NextScan_AfterAZeroResultFirstScan_ReturnsEmptyAndClearRequiresAnotherFirstScan()
    {
        byte[] ram = new byte[16];
        var search = new RamSearch();
        Assert.Empty(search.FirstScan(ram, 1));
        Assert.Empty(search.NextScan(ram, RamSearchComparison.Equal, 1));
        Assert.Empty(RamSearch.FromDocument(search.ToDocument()).NextScan(ram, RamSearchComparison.Equal, 1));

        search.Clear();
        Assert.Throws<InvalidOperationException>(
            () => search.NextScan(ram, RamSearchComparison.Equal, 1));
    }

    [Fact]
    public void FirstScan_LargeAlignmentTerminatesAndReadRejectsOverflow()
    {
        var search = new RamSearch(alignment: int.MaxValue);
        Assert.Empty(search.FirstScan(new byte[16], 1));
        Assert.Equal(0u, RamSearch.Read(new byte[4], int.MaxValue, RamSearchSize.Dword));
        Assert.Equal(0u, RamSearch.Read(new byte[4], -1, RamSearchSize.Dword));
        Assert.Equal(0u, RamSearch.Read(new byte[2], 1, RamSearchSize.Dword));
    }

    [Fact]
    public void NextScan_SkipsOutOfRangeCandidate()
    {
        RamSearch restored = RamSearch.FromDocument(new RamSearchDocument
        {
            Results = [new RamSearchResult(0x7FFFFFFF, 1)],
        });

        Assert.Empty(restored.NextScan(new byte[4], RamSearchComparison.Unchanged));
    }

    [Fact]
    public void NextScan_RequiresAFirstScan()
    {
        var search = new RamSearch();
        Assert.Throws<InvalidOperationException>(
            () => search.NextScan(new byte[8], RamSearchComparison.Equal));
    }

    [Fact]
    public void WriteCode_FormatsEveryWidth()
    {
        Assert.Equal(
            "write8 0x00000010 = 0x7f",
            RamSearch.WriteCode(new RamSearchResult(0x10, 0x17f), RamSearchSize.Byte));
        Assert.Equal(
            "write16 0x00000010 = 0x017f",
            RamSearch.WriteCode(new RamSearchResult(0x10, 0x1017f), RamSearchSize.Word));
        Assert.Equal(
            "write32 0x00000010 = 0x0001017f",
            RamSearch.WriteCode(new RamSearchResult(0x10, 0x1017f), RamSearchSize.Dword));
    }

    [Fact]
    public void Document_RoundTripsCandidates()
    {
        byte[] ram = new byte[16];
        Write(ram, 4, 99, RamSearchSize.Dword);
        var search = new RamSearch(alignment: 4);
        search.FirstScan(ram, 99);

        RamSearch restored = RamSearch.FromDocument(search.ToDocument());

        Assert.Equal(search.Size, restored.Size);
        Assert.Equal(search.Alignment, restored.Alignment);
        Assert.Equal(search.Results, restored.Results);
    }

    [Fact]
    public void Snapshot_ReadsGuestWordsInLittleEndianOrder()
    {
        var ram = new FakeRam();
        ram.Write8(0, 0x34);
        ram.Write8(1, 0x12);
        ram.Write8(2, 0x78);
        ram.Write8(3, 0x56);

        byte[] snapshot = RamSearch.Snapshot(ram, 4);

        Assert.Equal([0x34, 0x12, 0x78, 0x56], snapshot);
        Assert.Equal(0x1234u, RamSearch.Read(snapshot, 0, RamSearchSize.Word));
        Assert.Equal(0x56781234u, RamSearch.Read(snapshot, 0, RamSearchSize.Dword));
    }

    private static RamSearch CreateSearch(byte[] first)
    {
        var search = new RamSearch(alignment: 2);
        search.FirstScan(first, 25);
        return search;
    }

    private static void Write(byte[] ram, int address, uint value, RamSearchSize size)
    {
        for (var i = 0; i < (int)size; i++)
        {
            ram[address + i] = (byte)(value >> (i * 8));
        }
    }

    private sealed class FakeRam : IRam
    {
        private readonly byte[] _bytes = new byte[16];

        public int Size => _bytes.Length;

        public byte Read8(uint offset) => _bytes[offset];

        public ushort Read16(uint offset)
        {
            return (ushort)(Read8(offset) | (Read8(offset + 1) << 8));
        }

        public uint Read32(uint offset)
        {
            return (uint)(Read8(offset)
                | (Read8(offset + 1) << 8)
                | (Read8(offset + 2) << 16)
                | (Read8(offset + 3) << 24));
        }

        public void Write8(uint offset, byte value) => _bytes[offset] = value;

        public void Write16(uint offset, ushort value)
        {
            Write8(offset, (byte)value);
            Write8(offset + 1, (byte)(value >> 8));
        }

        public void Write32(uint offset, uint value)
        {
            Write8(offset, (byte)value);
            Write8(offset + 1, (byte)(value >> 8));
            Write8(offset + 2, (byte)(value >> 16));
            Write8(offset + 3, (byte)(value >> 24));
        }
    }
}
