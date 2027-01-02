using System;
using System.Collections.Generic;

namespace FiveDo.M2;

/// <summary>
/// Routes physical addresses to mapped M2 bus devices.
/// </summary>
public sealed class M2Bus : IM2MemoryBus
{
    private const int PageShift = 16;
    private const int PageCount = 1 << (32 - PageShift);
    private readonly List<M2BusRegion> _regions = [];
    private readonly int[] _pageRegion = new int[PageCount];

    /// <summary>Initializes an empty physical bus.</summary>
    public M2Bus()
    {
        Array.Fill(_pageRegion, -1);
    }

    /// <summary>Gets the number of mapped regions.</summary>
    public int RegionCount => _regions.Count;

    /// <summary>
    /// Gets or sets a value indicating whether accesses outside mapped regions read as zero
    /// and ignore writes instead of throwing <see cref="M2BusAccessException"/>.
    /// </summary>
    /// <remarks>MAME's unmapped M2 program memory returns zero; the machine buses enable this.</remarks>
    public bool ZeroFillUnmapped { get; set; }

    /// <summary>Gets or sets an optional diagnostic callback invoked for unmapped zero-filled accesses.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<uint, int>? UnmappedAccessHandler { get; set; }

    /// <summary>Gets or sets an optional diagnostic callback invoked for every bus access as (address, width, isWrite).</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<uint, int, bool>? AccessObserver
    {
        get => _accessObserver;
        set
        {
            _accessObserver = value;
            AccessObserverChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private Action<uint, int, bool>? _accessObserver;

    internal event EventHandler? AccessObserverChanged;

    /// <summary>Gets or sets an optional callback invoked after every bus write for code-cache invalidation.</summary>
    internal Action<uint, int>? CodeWriteObserver { get; set; }

    /// <summary>Gets a value indicating whether a diagnostic bus access observer is attached.</summary>
    internal bool HasAccessObserver => AccessObserver is not null;

    /// <summary>
    /// Gets or sets optional host-only performance counters for profiling.
    /// </summary>
    /// <remarks>Counters are never serialized into save states and do not affect bus behavior.</remarks>
    public M2PerformanceCounters? PerformanceCounters { get; set; }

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
        if (endAddress > 0x1_0000_0000UL)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Region extends past the 32-bit physical address space.");
        }

        foreach (M2BusRegion region in _regions)
        {
            if (baseAddress < region.EndAddress && endAddress > region.BaseAddress)
            {
                throw new InvalidOperationException(
                    FormattableString.Invariant(
                        $"M2 bus region '{name}' (0x{baseAddress:X8}-0x{endAddress - 1:X8}) overlaps region '{region.Name}' (0x{region.BaseAddress:X8}-0x{region.EndAddress - 1:X8})."));
            }
        }

        _regions.Add(new M2BusRegion(baseAddress, endAddress, device, name));
        RebuildPageTable();
    }

    /// <inheritdoc />
    public byte ReadByte(uint address)
    {
        AccessObserver?.Invoke(address, sizeof(byte), false);
        M2BusRegion? region = FindRegion(address, sizeof(byte));
        CountBusAccess(region);
        return region is null ? ZeroRead<byte>(address, sizeof(byte)) : region.Device.ReadByte(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint address)
    {
        AccessObserver?.Invoke(address, sizeof(ushort), false);
        M2BusRegion? region = FindRegion(address, sizeof(ushort));
        CountBusAccess(region);
        return region is null ? ZeroRead<ushort>(address, sizeof(ushort)) : region.Device.ReadUInt16(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint address)
    {
        AccessObserver?.Invoke(address, sizeof(uint), false);
        M2BusRegion? region = FindRegion(address, sizeof(uint));
        CountBusAccess(region);
        return region is null ? ZeroRead<uint>(address, sizeof(uint)) : region.Device.ReadUInt32(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint address)
    {
        AccessObserver?.Invoke(address, sizeof(ulong), false);
        M2BusRegion? region = FindRegion(address, sizeof(ulong));
        CountBusAccess(region);
        return region is null ? ZeroRead<ulong>(address, sizeof(ulong)) : region.Device.ReadUInt64(address - region.BaseAddress);
    }

    /// <inheritdoc />
    public void WriteByte(uint address, byte value)
    {
        AccessObserver?.Invoke(address, sizeof(byte), true);
        NotifyCodeWrite(address, sizeof(byte));
        M2BusRegion? region = FindRegion(address, sizeof(byte));
        CountBusAccess(region);
        if (region is null)
        {
            IgnoreWrite(address, sizeof(byte));
            return;
        }

        region.Device.WriteByte(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt16(uint address, ushort value)
    {
        AccessObserver?.Invoke(address, sizeof(ushort), true);
        NotifyCodeWrite(address, sizeof(ushort));
        M2BusRegion? region = FindRegion(address, sizeof(ushort));
        CountBusAccess(region);
        if (region is null)
        {
            IgnoreWrite(address, sizeof(ushort));
            return;
        }

        region.Device.WriteUInt16(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint address, uint value)
    {
        AccessObserver?.Invoke(address, sizeof(uint), true);
        NotifyCodeWrite(address, sizeof(uint));
        M2BusRegion? region = FindRegion(address, sizeof(uint));
        CountBusAccess(region);
        if (region is null)
        {
            IgnoreWrite(address, sizeof(uint));
            return;
        }

        region.Device.WriteUInt32(address - region.BaseAddress, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint address, ulong value)
    {
        AccessObserver?.Invoke(address, sizeof(ulong), true);
        NotifyCodeWrite(address, sizeof(ulong));
        M2BusRegion? region = FindRegion(address, sizeof(ulong));
        CountBusAccess(region);
        if (region is null)
        {
            IgnoreWrite(address, sizeof(ulong));
            return;
        }

        region.Device.WriteUInt64(address - region.BaseAddress, value);
    }

    private void CountBusAccess(M2BusRegion? region)
    {
        if (PerformanceCounters is not { } counters)
        {
            return;
        }

        counters.BusAccesses++;
        if (region is null)
        {
            counters.BusUnmappedAccesses++;
        }
        else
        {
            counters.BusDeviceAccesses++;
        }
    }

    internal byte[]? RamCodePageFlags { get; set; }

    internal void NotifyCodeWrite(uint address, int width)
    {
        Action<uint, int>? observer = CodeWriteObserver;
        if (observer is null)
        {
            return;
        }

        if (RamCodePageFlags is { } flags && width > 0)
        {
            const int pageShift = 12;
            const uint basePage = M2Constants.MainRamBaseAddress >> pageShift;
            const uint startPage = basePage;
            const uint endPage = basePage + (M2Constants.MainRamMaxSize >> pageShift);
            uint firstPage = address >> pageShift;
            uint lastPage = unchecked(address + (uint)(width - 1)) >> pageShift;
            if (firstPage >= startPage && lastPage < endPage)
            {
                bool codePage = false;
                for (uint page = firstPage; page <= lastPage; page++)
                {
                    if (flags[page - basePage] != 0)
                    {
                        codePage = true;
                        break;
                    }
                }

                if (!codePage)
                {
                    return;
                }
            }
        }

        observer(address, width);
    }

    internal M2Memory? FindMemoryRegion(uint baseAddress, uint maxSize)
    {
        foreach (M2BusRegion region in _regions)
        {
            if (region.BaseAddress != baseAddress
                || region.Device is not M2Memory memory
                || (uint)memory.Size > maxSize
                || region.EndAddress != baseAddress + (ulong)memory.Size)
            {
                continue;
            }

            return memory;
        }

        return null;
    }

    private T ZeroRead<T>(uint address, int width)
        where T : struct
    {
        if (!ZeroFillUnmapped)
        {
            throw new M2BusAccessException(
                address,
                width,
                FormattableString.Invariant($"No M2 bus region maps the {width}-byte access at 0x{address:X8}."));
        }

        UnmappedAccessHandler?.Invoke(address, width);
        return default;
    }

    private void IgnoreWrite(uint address, int width)
    {
        if (!ZeroFillUnmapped)
        {
            throw new M2BusAccessException(
                address,
                width,
                FormattableString.Invariant($"No M2 bus region maps the {width}-byte access at 0x{address:X8}."));
        }

        UnmappedAccessHandler?.Invoke(address, width);
    }

    private M2BusRegion? FindRegion(uint address, int width)
    {
        int cached = _pageRegion[address >> PageShift];
        if (cached >= 0)
        {
            M2BusRegion region = _regions[cached];
            if (address < region.BaseAddress || address >= region.EndAddress)
            {
                return null;
            }

            if (address + (ulong)width > region.EndAddress)
            {
                throw CreateCrossBoundaryException(address, width, region);
            }

            return region;
        }

        if (cached == -1)
        {
            return null;
        }

        ulong endAddress = address + (ulong)width;
        foreach (M2BusRegion region in _regions)
        {
            if (address >= region.BaseAddress && address < region.EndAddress)
            {
                if (endAddress > region.EndAddress)
                {
                    throw CreateCrossBoundaryException(address, width, region);
                }

                return region;
            }
        }

        return null;
    }

    private static M2BusAccessException CreateCrossBoundaryException(uint address, int width, M2BusRegion region)
    {
        return new M2BusAccessException(
            address,
            width,
            FormattableString.Invariant(
                $"M2 bus access of {width} byte(s) at 0x{address:X8} crosses the '{region.Name}' region boundary at 0x{region.EndAddress:X8}."));
    }

    private void RebuildPageTable()
    {
        Array.Fill(_pageRegion, -1);
        for (int index = 0; index < _regions.Count; index++)
        {
            M2BusRegion region = _regions[index];
            uint firstPage = region.BaseAddress >> PageShift;
            uint lastPage = (uint)((region.EndAddress - 1) >> PageShift);
            for (uint page = firstPage; page <= lastPage; page++)
            {
                ref int slot = ref _pageRegion[page];
                if (slot == -1)
                {
                    slot = index;
                }
                else if (slot != index)
                {
                    slot = -2;
                }
            }
        }
    }

    private sealed record M2BusRegion(
        uint BaseAddress,
        ulong EndAddress,
        IM2BusDevice Device,
        string Name);
}
