using System;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Memory;

namespace FiveDo.Tests.Diagnostics;

/// <summary>Covers the UX-52 memory snapshot, dump, and search helpers.</summary>
public sealed class MemoryViewerSnapshotTests
{
    [Fact]
    public void Capture_CopiesCpuVisibleRamAndIgnoresLaterWrites()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write32(0x100, 0x11223344);

        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(
            memory.Ram,
            frame: 120,
            programCounter: 0x00001234);

        Assert.Equal(120, snapshot.Frame);
        Assert.Equal(0x00001234u, snapshot.ProgramCounter);
        Assert.Equal(0x11223344u, snapshot.ReadValue(MemoryRegion.Dram, 0x100, 4));
        Assert.Equal(0x44u, snapshot.ReadValue(MemoryRegion.Dram, 0x100, 1));

        memory.Ram.Write32(0x100, 0xAABBCCDD);
        Assert.Equal(0x11223344u, snapshot.ReadValue(MemoryRegion.Dram, 0x100, 4));
        for (var address = 0; address < snapshot.Size; address++)
        {
            if (address is >= 0x100 and < 0x104)
            {
                continue;
            }

            Assert.Equal(memory.Ram.Read8((uint)address), snapshot.Bytes[address]);
        }

        Assert.Equal(
            new byte[] { 0x44, 0x33, 0x22, 0x11 },
            snapshot.Bytes.Slice(0x100, 4).ToArray());
    }

    [Fact]
    public void RegionGeometry_UsesTheActiveLayout()
    {
        var memory = new FiveDoMemory();
        memory.SetMemoryConfiguration(MemoryConfiguration.Dram4MbVram2Mb);
        memory.Ram.Write8((uint)memory.Layout.VramBase + 0x20, 0xAB);

        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 7, 0x03000100);

        MemoryRegionInfo dram = snapshot.GetRegion(MemoryRegion.Dram);
        MemoryRegionInfo vram = snapshot.GetRegion(MemoryRegion.Vram);
        MemoryRegionInfo all = snapshot.GetRegion(MemoryRegion.All);
        Assert.Equal(4 * 1024 * 1024, dram.Length);
        Assert.Equal(0, dram.SnapshotOffset);
        Assert.Equal(2 * 1024 * 1024, vram.Length);
        Assert.Equal(4 * 1024 * 1024, vram.SnapshotOffset);
        Assert.Equal(6 * 1024 * 1024, all.Length);
        Assert.Equal(0xABu, snapshot.ReadValue(MemoryRegion.Vram, 0x20, 1));
        Assert.Equal(0xABu, snapshot.Bytes[vram.SnapshotOffset + 0x20]);

        Assert.True(snapshot.TryGetOffset(MemoryRegion.Vram, 0x1FFFFF, out int lastOffset));
        Assert.Equal(vram.SnapshotOffset + 0x1FFFFF, lastOffset);
        Assert.False(snapshot.TryGetOffset(MemoryRegion.Vram, 0x200000, out _));
        Assert.Equal(0x400020u, snapshot.ToAbsoluteAddress(MemoryRegion.Vram, 0x20));
    }

    [Fact]
    public void FormatHexDump_AlignsHexAndAsciiRows()
    {
        byte[] bytes =
        [
            0x48, 0x65, 0x6C, 0x6C, 0x6F, 0x00, 0x41, 0x42,
            0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4A,
            0x7F,
        ];

        string dump = MemoryViewerSnapshot.FormatHexDump(bytes, 0x00123450);

        string[] lines = dump.Split(Environment.NewLine);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("0x00123450  48 65 6C 6C 6F 00 41 42", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("|Hello.ABCDEFGHIJ|", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("0x00123460  7F", lines[1], StringComparison.Ordinal);
        Assert.EndsWith("|.|", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void FormatDump_ShowsVramAtItsRegionRelativeAddress()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write8((uint)memory.Layout.VramBase, 0x41);

        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 1, 0);
        string dump = snapshot.FormatDump(MemoryRegion.Vram, 0, 1);

        Assert.StartsWith("0x00000000  41", dump, StringComparison.Ordinal);
        Assert.StartsWith("|A", dump[dump.IndexOf('|')..], StringComparison.Ordinal);
    }

    [Fact]
    public void ReadValue_RejectsOutOfRangeWidthsAndAddresses()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write32(0, 0x12345678);
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 0, 0);

        Assert.Equal(0x12345678u, snapshot.ReadValue(MemoryRegion.Dram, 0, 4));
        Assert.Equal(0u, snapshot.ReadValue(MemoryRegion.Dram, (uint)snapshot.Size, 1));
        Assert.Equal(0u, snapshot.ReadValue(MemoryRegion.Dram, 0, 3));

        uint dramEnd = (uint)snapshot.GetRegion(MemoryRegion.Dram).Length;
        Assert.True(snapshot.IsRangeValid(MemoryRegion.Dram, dramEnd - 4, 4));
        Assert.True(snapshot.IsRangeValid(MemoryRegion.Dram, dramEnd - 2, 2));
        Assert.False(snapshot.IsRangeValid(MemoryRegion.Dram, dramEnd - 2, 4));
        Assert.Equal(0u, snapshot.ReadValue(MemoryRegion.Dram, dramEnd - 2, 4));
    }

    [Fact]
    public void Search_FindsTextHexAndValuesAcrossRegions()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write32(0x100, 0);
        memory.Ram.Write8(0x104, (byte)'H');
        memory.Ram.Write8(0x105, (byte)'e');
        memory.Ram.Write8(0x106, (byte)'L');
        memory.Ram.Write8(0x107, (byte)'L');
        memory.Ram.Write8(0x108, (byte)'o');
        memory.Ram.Write32(0x200, 0xDEADBEEF);
        memory.Ram.Write32((uint)memory.Layout.VramBase + 0x40, 0xCAFEBABE);
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 1, 0);

        Assert.Equal(
            0x104u,
            Assert.Single(MemoryViewerSearch.Find(
                snapshot,
                MemoryRegion.Dram,
                MemorySearchKind.Text,
                "hello",
                ignoreCase: true)).Address);
        Assert.Equal(
            0x200u,
            Assert.Single(MemoryViewerSearch.Find(
                snapshot,
                MemoryRegion.All,
                MemorySearchKind.Hex,
                "EF BE AD DE")).Address);
        Assert.Equal(
            0x200u,
            Assert.Single(MemoryViewerSearch.Find(
                snapshot,
                MemoryRegion.Dram,
                MemorySearchKind.Dword,
                "0xDEADBEEF")).Address);

        MemorySearchMatch vramMatch = Assert.Single(MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.All,
            MemorySearchKind.Dword,
            "0xCAFEBABE"));
        Assert.Equal(MemoryRegion.Vram, vramMatch.Region);
        Assert.Equal(0x40u, vramMatch.Address);
        Assert.Equal((uint)memory.Layout.VramBase + 0x40, vramMatch.AbsoluteAddress);
    }

    [Fact]
    public void Search_RespectsLimitAndNumericAlignment()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write8(0x10, 0x7F);
        memory.Ram.Write8(0x11, 0x7F);
        memory.Ram.Write8(0x12, 0x7F);
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 1, 0);

        Assert.Equal(
            2,
            MemoryViewerSearch.Find(
                snapshot,
                MemoryRegion.Dram,
                MemorySearchKind.Byte,
                "0x7F",
                limit: 2).Count);
        Assert.Equal(
            0x10u,
            Assert.Single(MemoryViewerSearch.Find(
                snapshot,
                MemoryRegion.Dram,
                MemorySearchKind.Word,
                "0x7F7F")).Address);
    }

    [Fact]
    public void Search_IgnoresCaseFlagForHexPatterns()
    {
        var memory = new FiveDoMemory();
        memory.Ram.Write8(0x10, (byte)'a');
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 1, 0);

        Assert.Empty(MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Hex,
            "41",
            ignoreCase: true));
        Assert.Single(MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Text,
            "A",
            ignoreCase: true));
    }

    [Fact]
    public void ParseValue_ConvertsOverflowToFormatException()
    {
        Assert.Throws<FormatException>(() => MemoryViewerSearch.ParseValue("0xFFFFFFFFF"));
        Assert.Throws<FormatException>(() => MemoryViewerSearch.ParseValue("0d9999999999"));
        Assert.Throws<FormatException>(() => MemoryViewerSearch.ParseValue("FFFFFFFFF"));
    }

    [Fact]
    public void Search_RejectsMalformedQueries()
    {
        var memory = new FiveDoMemory();
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(memory.Ram, 0, 0);

        Assert.Throws<FormatException>(() => MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Hex,
            "ABC"));
        Assert.Throws<FormatException>(() => MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Hex,
            "GG"));
        Assert.Throws<FormatException>(() => MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Text,
            string.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Text,
            "x",
            limit: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MemoryViewerSearch.Find(
            snapshot,
            MemoryRegion.Dram,
            MemorySearchKind.Text,
            "x",
            limit: 0));
    }
}
