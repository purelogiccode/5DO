using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FiveDo.Core;

namespace FiveDo.Diagnostics;

/// <summary>Selects the guest memory area shown by the memory viewer.</summary>
public enum MemoryRegion
{
    /// <summary>CPU-visible DRAM, addressed from zero.</summary>
    Dram,

    /// <summary>CPU-visible VRAM, addressed from zero relative to the VRAM base.</summary>
    Vram,

    /// <summary>The linear CPU-visible DRAM followed by VRAM.</summary>
    All,
}

/// <summary>Describes one addressable memory region inside a snapshot.</summary>
/// <param name="Label">Short human-readable label.</param>
/// <param name="BaseAddress">CPU-visible absolute address of the first byte.</param>
/// <param name="Length">Region length in bytes.</param>
/// <param name="SnapshotOffset">Byte offset of the first region byte in the snapshot.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MemoryRegionInfo(
    string Label,
    uint BaseAddress,
    int Length,
    int SnapshotOffset);

/// <summary>
/// An immutable copy of the CPU-visible DRAM and VRAM taken between emulated frames.
/// </summary>
/// <remarks>
/// The desktop shell requests a capture at the end of a frame on the emulation thread, so
/// the viewer never reads the live machine while it is mutating. Rows and searches work
/// from this copy and cannot tear or change emulation timing.
/// </remarks>
public sealed class MemoryViewerSnapshot
{
    /// <summary>Default number of bytes shown per row in a hex dump.</summary>
    public const int DefaultBytesPerRow = 16;

    private readonly byte[] _data;

    /// <summary>Initializes a snapshot from a full CPU-visible RAM/VRAM copy.</summary>
    /// <param name="data">DRAM followed by VRAM. Must cover <see cref="MemoryLayout.RamSize"/>.</param>
    /// <param name="layout">Active DRAM/VRAM geometry.</param>
    /// <param name="frame">Emulated frame number at capture time.</param>
    /// <param name="programCounter">ARM program counter at capture time.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="data"/> or <paramref name="layout"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="data"/> is shorter than the layout.</exception>
    public MemoryViewerSnapshot(
        byte[] data,
        MemoryLayout layout,
        long frame,
        uint programCounter)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        if (data.Length < layout.RamSize)
        {
            throw new ArgumentException(
                $"A memory snapshot needs at least {layout.RamSize} bytes for this layout.",
                nameof(data));
        }

        _data = data;
        Layout = layout;
        Frame = frame;
        ProgramCounter = programCounter;
    }

    /// <summary>Gets the active DRAM/VRAM geometry.</summary>
    public MemoryLayout Layout { get; }

    /// <summary>Gets the emulated frame number at capture time.</summary>
    public long Frame { get; }

    /// <summary>Gets the ARM program counter at capture time.</summary>
    public uint ProgramCounter { get; }

    /// <summary>Gets the DRAM size in bytes.</summary>
    public int DramSize => Layout.DramSize;

    /// <summary>Gets the VRAM size in bytes.</summary>
    public int VramSize => Layout.VramSize;

    /// <summary>Gets the combined linear CPU-visible size in bytes.</summary>
    public int Size => Layout.RamSize;

    /// <summary>Gets a read-only view of the captured bytes.</summary>
    public ReadOnlySpan<byte> Bytes => _data.AsSpan(0, Size);

    /// <summary>Captures the CPU-visible RAM and VRAM of a machine memory accessor.</summary>
    /// <param name="ram">Live machine memory accessor.</param>
    /// <param name="frame">Emulated frame number at capture time.</param>
    /// <param name="programCounter">ARM program counter at capture time.</param>
    /// <returns>A detached snapshot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="ram"/> is null.</exception>
    public static MemoryViewerSnapshot Capture(IRam ram, long frame, uint programCounter)
    {
        ArgumentNullException.ThrowIfNull(ram);
        return Capture(ram, ram.Layout, frame, programCounter);
    }

    /// <summary>Captures the CPU-visible RAM and VRAM with an explicit layout.</summary>
    /// <param name="ram">Live machine memory accessor.</param>
    /// <param name="layout">Active DRAM/VRAM geometry.</param>
    /// <param name="frame">Emulated frame number at capture time.</param>
    /// <param name="programCounter">ARM program counter at capture time.</param>
    /// <returns>A detached snapshot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="ram"/> or <paramref name="layout"/> is null.</exception>
    public static MemoryViewerSnapshot Capture(
        IRam ram,
        MemoryLayout layout,
        long frame,
        uint programCounter)
    {
        ArgumentNullException.ThrowIfNull(ram);
        ArgumentNullException.ThrowIfNull(layout);
        int size = layout.RamSize;
        var data = new byte[size];

        ReadOnlySpan<uint> words = ram.Words;
        int requiredWords = (size + sizeof(uint) - 1) / sizeof(uint);
        if (BitConverter.IsLittleEndian && words.Length >= requiredWords)
        {
            ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(words[..requiredWords]);
            bytes[..size].CopyTo(data);
        }
        else
        {
            for (var address = 0; address < size; address++)
            {
                data[address] = ram.Read8((uint)address);
            }
        }

        return new MemoryViewerSnapshot(data, layout, frame, programCounter);
    }

    /// <summary>Returns the geometry of a region.</summary>
    /// <param name="region">Region to describe.</param>
    /// <returns>The region description.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for an unknown region.</exception>
    public MemoryRegionInfo GetRegion(MemoryRegion region)
    {
        return region switch
        {
            MemoryRegion.Dram => new MemoryRegionInfo(
                "DRAM",
                BaseAddress: 0,
                DramSize,
                SnapshotOffset: 0),
            MemoryRegion.Vram => new MemoryRegionInfo(
                "VRAM",
                BaseAddress: (uint)Layout.VramBase,
                VramSize,
                SnapshotOffset: Layout.VramBase),
            MemoryRegion.All => new MemoryRegionInfo(
                "CPU RAM",
                BaseAddress: 0,
                Size,
                SnapshotOffset: 0),
            _ => throw new ArgumentOutOfRangeException(nameof(region), region, "Unknown memory region."),
        };
    }

    /// <summary>Resolves a region-relative address to a snapshot offset.</summary>
    /// <param name="region">Region to address.</param>
    /// <param name="address">Region-relative address.</param>
    /// <param name="offset">Snapshot byte offset when the address is valid.</param>
    /// <returns><see langword="true"/> when the address is inside the region.</returns>
    public bool TryGetOffset(MemoryRegion region, uint address, out int offset)
    {
        MemoryRegionInfo info = GetRegion(region);
        if (address >= (uint)info.Length)
        {
            offset = 0;
            return false;
        }

        offset = info.SnapshotOffset + (int)address;
        return true;
    }

    /// <summary>Converts a region-relative address to the CPU-visible absolute address.</summary>
    /// <param name="region">Region to address.</param>
    /// <param name="address">Region-relative address.</param>
    /// <returns>The absolute address used by cheat write codes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for an unknown region.</exception>
    public uint ToAbsoluteAddress(MemoryRegion region, uint address)
    {
        return region switch
        {
            MemoryRegion.Dram => address,
            MemoryRegion.Vram => (uint)Layout.VramBase + address,
            MemoryRegion.All => address,
            _ => throw new ArgumentOutOfRangeException(nameof(region), region, "Unknown memory region."),
        };
    }

    /// <summary>Reads a little-endian value from a region.</summary>
    /// <param name="region">Region to read.</param>
    /// <param name="address">Region-relative address.</param>
    /// <param name="size">Value width in bytes: 1, 2, or 4.</param>
    /// <returns>The decoded value, or zero when the address or width is out of range.</returns>
    public uint ReadValue(MemoryRegion region, uint address, int size)
    {
        if (size is not (1 or 2 or 4)
            || !IsRangeValid(region, address, size)
            || !TryGetOffset(region, address, out int offset))
        {
            return 0;
        }

        uint value = 0;
        for (var i = 0; i < size; i++)
        {
            value |= (uint)_data[offset + i] << (i * 8);
        }

        return value;
    }

    /// <summary>Returns whether a value width fits entirely inside a region.</summary>
    /// <param name="region">Region to test.</param>
    /// <param name="address">Region-relative first byte.</param>
    /// <param name="size">Value width in bytes: 1, 2, or 4.</param>
    /// <returns><see langword="true"/> when the whole value is inside the region.</returns>
    public bool IsRangeValid(MemoryRegion region, uint address, int size)
    {
        if (size is not (1 or 2 or 4))
        {
            return false;
        }

        MemoryRegionInfo info = GetRegion(region);
        return address < (uint)info.Length
            && (ulong)address + (uint)size <= (ulong)info.Length;
    }

    /// <summary>Formats a region as a readable hex and ASCII dump.</summary>
    /// <param name="region">Region to show.</param>
    /// <param name="address">First region-relative address.</param>
    /// <param name="rows">Number of rows to write.</param>
    /// <param name="bytesPerRow">Bytes per row. Defaults to 16.</param>
    /// <returns>The formatted dump. A trailing newline is not written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the row size is invalid.</exception>
    public string FormatDump(
        MemoryRegion region,
        uint address,
        int rows,
        int bytesPerRow = DefaultBytesPerRow)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(bytesPerRow, 1);
        MemoryRegionInfo info = GetRegion(region);
        if (address >= (uint)info.Length)
        {
            return string.Empty;
        }

        int offset = info.SnapshotOffset + (int)address;
        int available = info.Length - (int)address;
        int length = Math.Min(Math.Max(rows, 0) * bytesPerRow, available);
        return FormatHexDump(
            _data.AsSpan(offset, length),
            address,
            bytesPerRow);
    }

    /// <summary>Formats bytes as a hex and ASCII dump.</summary>
    /// <param name="data">Bytes to format.</param>
    /// <param name="startAddress">Address shown for the first byte.</param>
    /// <param name="bytesPerRow">Bytes per row. Defaults to 16.</param>
    /// <returns>The formatted dump. A trailing newline is not written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the row size is invalid.</exception>
    public static string FormatHexDump(
        ReadOnlySpan<byte> data,
        uint startAddress,
        int bytesPerRow = DefaultBytesPerRow)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bytesPerRow, 1);
        var builder = new StringBuilder();
        for (var rowStart = 0; rowStart < data.Length; rowStart += bytesPerRow)
        {
            if (rowStart > 0)
            {
                builder.AppendLine();
            }

            int rowLength = Math.Min(bytesPerRow, data.Length - rowStart);
            ReadOnlySpan<byte> row = data.Slice(rowStart, rowLength);
            uint rowAddress = unchecked(startAddress + (uint)rowStart);
            builder.Append("0x");
            builder.Append(rowAddress.ToString("X8", CultureInfo.InvariantCulture));
            builder.Append("  ");

            for (var i = 0; i < bytesPerRow; i++)
            {
                if (i < row.Length)
                {
                    builder.Append(row[i].ToString("X2", CultureInfo.InvariantCulture));
                }
                else
                {
                    builder.Append("  ");
                }

                builder.Append(' ');
            }

            builder.Append(" |");
            foreach (byte value in row)
            {
                builder.Append(value is >= 0x20 and <= 0x7E ? (char)value : '.');
            }

            builder.Append('|');
        }

        return builder.ToString();
    }
}
