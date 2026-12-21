using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>Konami M2 I/O register window.</summary>
public enum M2KonamiIoWindow
{
    /// <summary>I/O 0 at <c>0x37a00020</c> (light-gun/ADC and gun switches).</summary>
    Io0,

    /// <summary>Konami 003461 SIO at <c>0x37c00010</c>.</summary>
    Sio,

    /// <summary>I/O 1 at <c>0x37e00000</c> (DIPs, coins, buttons, CD/ATA status).</summary>
    Io1,
}

/// <summary>Input port layout profile for a Konami M2 title.</summary>
public enum M2InputProfile
{
    /// <summary>Tobe! Polystars, Total Vice, and other two/four-player joystick layouts.</summary>
    Polystar,

    /// <summary>Light-gun layout used by Evil Night, Hell Night, and Heat of Eleven '98.</summary>
    LightGun,
}

/// <summary>
/// Konami M2 board I/O glue for one register window (I/O 0, I/O 1, or SIO).
/// </summary>
/// <remarks>
/// Ported from MAME's BSD-3-Clause <c>konamim2.cpp</c> handlers. Values are
/// active-low port words on the 16-bit bus, with big-endian byte swaps applied to
/// the light-gun ADC values in I/O 0.
/// </remarks>
public sealed class M2KonamiIo : IM2BusDevice, IM2Stateful
{
    private readonly M2KonamiIoWindow _window;
    private readonly Func<M2InputState> _input;
    private readonly M2Eeprom93C46 _eeprom;
    private readonly Func<bool> _ataInterrupt;
    private readonly M2InputProfile _profile;
    private readonly int _gunXMax;
    private readonly int _gunYMax;

    private ushort _sioData;

    /// <summary>Initializes a new instance of the <see cref="M2KonamiIo"/> class.</summary>
    /// <param name="window">Register window implemented by this instance.</param>
    /// <param name="input">Accessor returning the latest board input snapshot.</param>
    /// <param name="eeprom">Serial EEPROM whose DO line is visible in I/O 1 bit 8.</param>
    /// <param name="ataInterrupt">Accessor returning the ATA interrupt line state.</param>
    /// <param name="profile">Input port layout profile.</param>
    /// <param name="gunXMax">Maximum light-gun X coordinate for the raster.</param>
    /// <param name="gunYMax">Maximum light-gun Y coordinate for the raster.</param>
    /// <exception cref="ArgumentNullException">Thrown when a required delegate or device is null.</exception>
    public M2KonamiIo(
        M2KonamiIoWindow window,
        Func<M2InputState> input,
        M2Eeprom93C46 eeprom,
        Func<bool> ataInterrupt,
        M2InputProfile profile = M2InputProfile.Polystar,
        int gunXMax = 639,
        int gunYMax = 239)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(eeprom);
        ArgumentNullException.ThrowIfNull(ataInterrupt);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gunXMax);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gunYMax);
        _window = window;
        _input = input;
        _eeprom = eeprom;
        _ataInterrupt = ataInterrupt;
        _profile = profile;
        _gunXMax = gunXMax;
        _gunYMax = gunYMax;
    }

    /// <summary>Gets the window implemented by this instance.</summary>
    public M2KonamiIoWindow Window => _window;

    /// <summary>Gets the last SIO data register value written.</summary>
    public ushort SioData => _sioData;

    /// <summary>Gets the current 16-bit value of a register for diagnostics.</summary>
    /// <param name="reg">Word register index.</param>
    /// <returns>The register value.</returns>
    public ushort PeekRegister(int reg)
    {
        return ReadRegister((uint)(reg & 0xFFFF));
    }

    /// <summary>Resets the SIO data register.</summary>
    public void Reset()
    {
        _sioData = 0;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        ushort value = ReadUInt16(offset & ~1u);
        return (offset & 1) == 0 ? (byte)(value >> 8) : (byte)value;
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return ReadRegister(offset >> 1);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        uint aligned = offset & ~1u;
        return ((uint)ReadRegister(aligned >> 1) << 16) | ReadRegister((aligned + 2) >> 1);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadUInt32(offset) << 32) | ReadUInt32(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~1u;
        ushort current = ReadRegister(aligned >> 1);
        ushort updated = (offset & 1) == 0
            ? (ushort)((value << 8) | (current & 0xFF))
            : (ushort)((current & 0xFF00) | value);
        WriteRegister(aligned >> 1, updated);
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        WriteRegister(offset >> 1, value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegister((offset & ~1u) >> 1, (ushort)(value >> 16));
        WriteRegister(((offset & ~1u) + 2) >> 1, (ushort)value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteUInt32(offset, (uint)(value >> 32));
        WriteUInt32(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt16(_sioData);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _sioData = reader.ReadUInt16();
    }

    private static ushort Swap16(ushort value)
    {
        return (ushort)((value >> 8) | (value << 8));
    }

    private ushort ReadRegister(uint reg)
    {
        switch (_window)
        {
            case M2KonamiIoWindow.Io0:
                return ReadIo0(reg);
            case M2KonamiIoWindow.Sio:
                return reg == 7 ? _sioData : (ushort)0;
            case M2KonamiIoWindow.Io1:
                return ReadIo1(reg);
            default:
                return 0;
        }
    }

    private void WriteRegister(uint reg, ushort value)
    {
        if (_window == M2KonamiIoWindow.Sio && reg == 7)
        {
            _sioData = value;
        }
    }

    private ushort ReadIo0(uint reg)
    {
        M2InputState state = _input();
        bool guns = _profile == M2InputProfile.LightGun;
        switch (reg)
        {
            case 0:
            case 1:
            case 2:
                {
                    ushort data = guns ? GetPlayer(state, (int)reg).GunX : (ushort)0;
                    if (!guns || data == 0 || data == _gunXMax)
                    {
                        data = 0;
                    }

                    return Swap16(data);
                }

            case 3:
                return 0xFFFF;
            case 4:
            case 5:
            case 6:
                {
                    int player = (int)reg - 4;
                    ushort x = guns ? GetPlayer(state, player).GunX : (ushort)0;
                    ushort y = guns ? GetPlayer(state, player).GunY : (ushort)0;
                    if (!guns || x == 0 || x == _gunXMax || y > _gunYMax)
                    {
                        y = 0;
                    }

                    return Swap16(y);
                }

            case 7:
                return 0;
            case 8:
                return ReadP5(state);
            default:
                return 0;
        }
    }

    private ushort ReadIo1(uint reg)
    {
        M2InputState state = _input();
        switch (reg)
        {
            case 0:
            case 1:
                return 0xFFFF;
            case 2:
                return state.DipSwitches;
            case 3:
                {
                    ushort data = ReadP1(state);
                    if (_ataInterrupt())
                    {
                        data |= 0x2000;
                    }

                    data |= 1 << 10;
                    data |= 3 << 11;
                    return data;
                }

            case 4:
                return ReadPlayerInputs(state);
            case 5:
                return 0xFFFF;
            case 6:
                return state.Service ? (ushort)0xFFFB : (ushort)0xFFFF;
            case 7:
                return 0xFFFF;
            default:
                return 0;
        }
    }

    private ushort ReadP1(M2InputState state)
    {
        ushort data = 0x00FF;
        if ((state.CoinMask & 0x01) != 0)
        {
            data &= unchecked((ushort)~0x0001);
        }

        if ((state.CoinMask & 0x02) != 0)
        {
            data &= unchecked((ushort)~0x0002);
        }

        if (state.Service)
        {
            data &= unchecked((ushort)~0x0010);
        }

        if (_eeprom.DoRead() != 0)
        {
            data |= 0x0100;
        }

        return data;
    }

    private ushort ReadPlayerInputs(M2InputState state)
    {
        if (_profile == M2InputProfile.LightGun)
        {
            ushort value = 0xFFFF;
            if ((state.StartMask & 0x01) != 0)
            {
                value &= unchecked((ushort)~0x0080);
            }

            if ((state.StartMask & 0x02) != 0)
            {
                value &= unchecked((ushort)~0x8000);
            }

            if ((state.StartMask & 0x04) != 0)
            {
                value &= unchecked((ushort)~0x0004);
            }

            if ((state.CoinMask & 0x04) != 0)
            {
                value &= unchecked((ushort)~0x0008);
            }

            if (state.Service2)
            {
                value &= unchecked((ushort)~0x0001);
            }

            if (state.Service3)
            {
                value &= unchecked((ushort)~0x0002);
            }

            return value;
        }

        ushort inputs = 0xFFFF;
        ApplyPolystarPlayer(ref inputs, state.Player1, 0, (state.StartMask & 0x01) != 0);
        ApplyPolystarPlayer(ref inputs, state.Player2, 8, (state.StartMask & 0x02) != 0);
        return inputs;
    }

    private static void ApplyPolystarPlayer(ref ushort value, M2PlayerInput player, int shift, bool start)
    {
        int bits = 0;
        if (player.StickX < 0)
        {
            bits |= 0x01;
        }
        else if (player.StickX > 0)
        {
            bits |= 0x02;
        }

        if (player.StickY < 0)
        {
            bits |= 0x04;
        }
        else if (player.StickY > 0)
        {
            bits |= 0x08;
        }

        if ((player.Buttons & 0x01) != 0)
        {
            bits |= 0x10;
        }

        if ((player.Buttons & 0x02) != 0)
        {
            bits |= 0x20;
        }

        if ((player.Buttons & 0x04) != 0)
        {
            bits |= 0x40;
        }

        if (start)
        {
            bits |= 0x80;
        }

        value &= unchecked((ushort)~(bits << shift));
    }

    private ushort ReadP5(M2InputState state)
    {
        if (_profile != M2InputProfile.LightGun)
        {
            return 0xFFFF;
        }

        ushort value = 0xFFFF;
        if (state.Player1.Trigger)
        {
            value &= unchecked((ushort)~0x0100);
        }

        if (state.Player2.Trigger)
        {
            value &= unchecked((ushort)~0x0200);
        }

        if (state.Player3.Trigger)
        {
            value &= unchecked((ushort)~0x0400);
        }

        if (state.Player1.AimUp)
        {
            value &= unchecked((ushort)~0x1000);
        }

        if (state.Player2.Reload)
        {
            value &= unchecked((ushort)~0x2000);
        }

        if (state.Player3.AimUp)
        {
            value &= unchecked((ushort)~0x4000);
        }

        return value;
    }

    private static M2PlayerInput GetPlayer(M2InputState state, int index)
    {
        return index switch
        {
            0 => state.Player1,
            1 => state.Player2,
            2 => state.Player3,
            _ => state.Player4,
        };
    }
}
