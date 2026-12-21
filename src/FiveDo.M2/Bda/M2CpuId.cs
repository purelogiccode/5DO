using System;

namespace FiveDo.M2;

/// <summary>
/// CPU ID register at physical address <c>0x10000000</c>.
/// </summary>
/// <remarks>
/// Bit 31 identifies CPU 2, bit 30 reflects the board video-resolution input, and
/// writes are ignored, matching <c>m2_bda_device::cpu_id_r</c>/<c>cpu_id_w</c>.
/// </remarks>
public sealed class M2CpuId : IM2BusDevice
{
    private readonly bool _isCpu2;
    private readonly Func<bool> _videoResolutionLow;

    /// <summary>Initializes a new instance of the <see cref="M2CpuId"/> class.</summary>
    /// <param name="isCpu2">Whether this view belongs to CPU 2.</param>
    /// <param name="videoResolutionLow">Returns the current video resolution DIP value.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="videoResolutionLow"/> is null.</exception>
    public M2CpuId(bool isCpu2, Func<bool> videoResolutionLow)
    {
        ArgumentNullException.ThrowIfNull(videoResolutionLow);
        _isCpu2 = isCpu2;
        _videoResolutionLow = videoResolutionLow;
    }

    /// <summary>Gets the current CPU ID register value.</summary>
    public uint Value => (_isCpu2 ? 0x8000_0000u : 0u) | (_videoResolutionLow() ? 0x4000_0000u : 0u);

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(Value, offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(Value, offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return Value;
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)Value << 32) | Value;
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
    }
}
