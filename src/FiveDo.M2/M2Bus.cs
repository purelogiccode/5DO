using System;
using System.Collections.Generic;

namespace FiveDo.M2;

/// <summary>
/// Routes physical addresses to mapped M2 bus devices.
/// </summary>
public sealed class M2Bus : IM2MemoryBus
{
    private readonly List<M2BusRegion> _regions = [];

    /// <summary>Gets the number of mapped regions.</summary>
    public int RegionCount => _regions.Count;

    /// <summary>Maps a device into the physical address space.</summary>
    /// <param name="baseAddress">First physical address of the region.</param>
    /// <param name="size">Region size in bytes.</param>
    /// <param name="device">Device handling accesses to the region.</param>
    /// <param name="name">Diagnostic region name.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="device"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="size"/> is zero.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the region overlaps an existing mapping.</exception>
    public void Map(uint baseAddress, uint size, IM2BusDevice device, string name)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (size == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Region size must be positive.");
        }

        ulong endAddress = (ulong)baseAddress + size;
        foreach (M2BusRegion region in _regions)
        {
            if ((ulong)baseAddress < region.EndAddress && endAddress > region.BaseAddress)
            {
                throw new InvalidOperationException(
                    FormattableString.Invariant(
                        $"M2 bus region '{name}' (0x{baseAddress:X8}-0x{endAddress - 1:X8}) overlaps region '{region.Name}' (0x{region.BaseAddress:X8}-0x{region.EndAddress - 1:X8})."));
            }
        }

        _regions.Add(new M2BusRegion(baseAddress, endAddress, device, name));
    }

    /// <inheritdoc />
    public byte ReadByte(uint address)
    {
        M2BusRegion region = FindRegion(address, sizeof(byte));
        return region.Device.ReadByte(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint address)
    {
        M2BusRegion region = FindRegion(address, sizeof(ushort));
        return region.Device.ReadUInt16(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint address)
    {
        M2BusRegion region = FindRegion(address, sizeof(uint));
        return region.Device.ReadUInt32(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint address)
    {
        M2BusRegion region = FindRegion(address, sizeof(ulong));
        return region.Device.ReadUInt64(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public void WriteByte(uint address, byte value)
    {
        M2BusRegion region = FindRegion(address, sizeof(byte));
        region.Device.WriteByte(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt16(uint address, ushort value)
    {
        M2BusRegion region = FindRegion(address, sizeof(ushort));
        region.Device.WriteUInt16(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint address, uint value)
    {
        M2BusRegion region = FindRegion(address, sizeof(uint));
        region.Device.WriteUInt32(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint address, ulong value)
    {
        M2BusRegion region = FindRegion(address, sizeof(ulong));
        region.Device.WriteUInt64(address - region.BaseAddress, value);
    }

    private M2BusRegion FindRegion(uint address, int width)
    {
        ulong endAddress = (ulong)address + (ulong)width;
        foreach (M2BusRegion region in _regions)
        {
            if ((ulong)address >= region.BaseAddress && (ulong)address < region.EndAddress)
            {
                if (endAddress > region.EndAddress)
                {
                    throw new M2BusAccessException(
                        address,
                        width,
                        FormattableString.Invariant(
                            $"M2 bus access of {width} byte(s) at 0x{address:X8} crosses the '{region.Name}' region boundary at 0x{region.EndAddress:X8}."));
                }

                return region;
            }
        }

        throw new M2BusAccessException(
            address,
            width,
            FormattableString.Invariant($"No M2 bus region maps the {width}-byte access at 0x{address:X8}."));
    }

    private readonly record struct M2BusRegion(
        uint BaseAddress,
        ulong EndAddress,
        IM2BusDevice Device,
        string Name);
}
