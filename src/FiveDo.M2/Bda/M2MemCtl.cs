using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA memory controller at physical address <c>0x00020000</c>.
/// </summary>
/// <remarks>
/// Models MAME's <c>m2_memctl_device</c>: memory configuration (<c>MCFG</c> derived
/// from the two RAM bank sizes), memory refresh/GPIO register (<c>MREF</c>), and the
/// <c>MCNTL</c>/<c>MRESET</c> registers.
/// </remarks>
public sealed class M2MemCtl : IM2BusDevice, IM2Stateful
{
    private const uint RegConfig = 0x0;
    private const uint RegRefresh = 0x4;
    private const uint RegControl = 0x8;
    private const uint RegReset = 0xC;

    private const uint MrefGpio0Gp = 0x0000_4000;
    private const uint MrefGpio0Out = 0x0000_2000;
    private const uint MrefGpio0Value = 0x0000_1000;
    private const uint MrefGpio1Gp = 0x0002_0000;
    private const uint MrefGpio1Out = 0x0001_0000;
    private const uint MrefGpio1Value = 0x0000_8000;
    private const uint MrefGpio2Gp = 0x0010_0000;
    private const uint MrefGpio2Out = 0x0008_0000;
    private const uint MrefGpio2Value = 0x0004_0000;
    private const uint MrefGpio3Gp = 0x0080_0000;
    private const uint MrefGpio3Out = 0x0040_0000;
    private const uint MrefGpio3Value = 0x0020_0000;

    private static readonly uint[] s_gpioGp = [MrefGpio0Gp, MrefGpio1Gp, MrefGpio2Gp, MrefGpio3Gp];
    private static readonly uint[] s_gpioOut = [MrefGpio0Out, MrefGpio1Out, MrefGpio2Out, MrefGpio3Out];
    private static readonly uint[] s_gpioValue = [MrefGpio0Value, MrefGpio1Value, MrefGpio2Value, MrefGpio3Value];

    private uint _mcfg;
    private uint _mref;
    private uint _mcntl;
    private uint _reset;

    /// <summary>Initializes a new instance of the <see cref="M2MemCtl"/> class.</summary>
    /// <param name="bank1Megabytes">Size of RAM bank 0 in megabytes (0, 2, 4, 8, or 16).</param>
    /// <param name="bank2Megabytes">Size of RAM bank 1 in megabytes (0, 2, 4, 8, or 16).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a bank size is not one of the supported values.</exception>
    public M2MemCtl(int bank1Megabytes, int bank2Megabytes)
    {
        _mcfg = (RamSizeToMcfgField(bank2Megabytes) << 13) | (RamSizeToMcfgField(bank1Megabytes) << 10);
    }

    /// <summary>Gets or sets the GPIO output callback invoked with (line, state).</summary>
    public Action<int, bool>? GpioOutputHandler { get; set; }

    /// <summary>Gets or sets the GPIO input callback; unset inputs read as zero.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Func<int, bool>? GpioInputHandler { get; set; }

    /// <summary>Gets the memory configuration register value.</summary>
    public uint Config => _mcfg;

    /// <summary>Gets the memory refresh/GPIO register value.</summary>
    public uint RefreshControl => _mref;

    /// <summary>Gets whether a MREF GPIO line is configured as a driven output and its level.</summary>
    /// <param name="gpio">GPIO line number 0-3.</param>
    /// <param name="value">Driven output level when the method returns true.</param>
    /// <returns>True when both the general-purpose and output-enable bits are set for the line.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="gpio"/> is outside 0-3.</exception>
    public bool TryGetGpioOutput(int gpio, out bool value)
    {
        if (gpio is < 0 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(gpio), gpio, "MREF GPIO line must be between 0 and 3.");
        }

        if ((_mref & s_gpioGp[gpio]) == 0 || (_mref & s_gpioOut[gpio]) == 0)
        {
            value = false;
            return false;
        }

        value = (_mref & s_gpioValue[gpio]) != 0;
        return true;
    }

    /// <summary>Resets the refresh register and updates GPIO outputs.</summary>
    public void Reset()
    {
        _mref = 0;
        UpdateGpioOutputs(0);
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        uint aligned = offset & ~3u;
        return M2RegisterLane.ReadByte(ReadRegister(aligned, applyInputs: true), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        uint aligned = offset & ~3u;
        return M2RegisterLane.ReadUInt16(ReadRegister(aligned, applyInputs: true), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegister(offset & ~3u, applyInputs: true);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegister(offset & ~3u, applyInputs: true) << 32)
            | ReadRegister((offset + 4) & ~3u, applyInputs: true);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(aligned, M2RegisterLane.InsertByte(ReadRegister(aligned, applyInputs: false), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(aligned, M2RegisterLane.InsertUInt16(ReadRegister(aligned, applyInputs: false), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegister(offset & ~3u, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteRegister(offset & ~3u, (uint)(value >> 32));
        WriteRegister((offset + 4) & ~3u, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_mcfg);
        writer.WriteUInt32(_mref);
        writer.WriteUInt32(_mcntl);
        writer.WriteUInt32(_reset);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _mcfg = reader.ReadUInt32();
        _mref = reader.ReadUInt32();
        _mcntl = reader.ReadUInt32();
        _reset = reader.ReadUInt32();
    }

    private static uint RamSizeToMcfgField(int size)
    {
        return size switch
        {
            0 => 0u,
            2 => 1u,
            4 => 2u,
            8 => 5u,
            16 => 6u,
            _ => throw new ArgumentOutOfRangeException(nameof(size), size, "Unsupported M2 RAM bank size in megabytes."),
        };
    }

    private uint ReadRegister(uint byteOffset, bool applyInputs)
    {
        switch (byteOffset)
        {
            case RegConfig:
                return _mcfg;
            case RegRefresh:
                if (applyInputs)
                {
                    SampleGpioInputs();
                }

                return _mref;
            default:
                return 0;
        }
    }

    private void SampleGpioInputs()
    {
        for (int line = 0; line < 4; line++)
        {
            if ((_mref & s_gpioGp[line]) != 0 && (_mref & s_gpioOut[line]) == 0)
            {
                bool input = GpioInputHandler?.Invoke(line) ?? false;
                if (input)
                {
                    _mref |= s_gpioValue[line];
                }
                else
                {
                    _mref &= ~s_gpioValue[line];
                }
            }
        }
    }

    private void WriteRegister(uint byteOffset, uint data)
    {
        switch (byteOffset)
        {
            case RegConfig:
                _mcfg = data;
                break;
            case RegRefresh:
                UpdateGpioOutputs(data);
                _mref = data;
                break;
            case RegControl:
                _mcntl = data;
                break;
            case RegReset:
                _reset = data;
                break;
        }
    }

    private void UpdateGpioOutputs(uint data)
    {
        for (int line = 0; line < 4; line++)
        {
            if ((data & (s_gpioGp[line] | s_gpioOut[line])) != 0)
            {
                GpioOutputHandler?.Invoke(line, (data & s_gpioValue[line]) != 0);
            }
        }
    }
}
