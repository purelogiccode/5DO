using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// 93C46 16-bit serial EEPROM (64 x 16-bit words) used by the Konami M2 boards.
/// </summary>
/// <remarks>
/// Ported from MAME's BSD-3-Clause <c>eepromser.cpp</c>/<c>eeprom.cpp</c> serial
/// state machine (streaming disabled, lock/unlock, write-all, erase, erase-all).
/// </remarks>
public sealed class M2Eeprom93C46 : IM2Stateful
{
    private const int AddressBits = 6;
    private const uint WriteTimeMicroseconds = 1750;
    private const uint WriteAllTimeMicroseconds = 8000;
    private const uint EraseTimeMicroseconds = 1000;
    private const uint EraseAllTimeMicroseconds = 8000;

    private readonly M2Scheduler _scheduler;
    private readonly ushort[] _data = new ushort[64];

    private EepromState _state;
    private int _csState;
    private int _clkState;
    private int _diState;
    private ulong _lastCsRisingTick;
    private bool _locked;
    private uint _bitsAccum;
    private uint _commandAddressAccum;
    private EepromCommand _command;
    private uint _address;
    private uint _shiftRegister;
    private ulong _completionTick;

    /// <summary>Initializes a new instance of the <see cref="M2Eeprom93C46"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="defaultImage">
    /// Optional 128-byte default image stored as 64 big-endian words (matching the
    /// <c>ROM_REGION16_BE</c> EEPROM image). When omitted the EEPROM is initialized to all ones.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scheduler"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="defaultImage"/> is not 128 bytes.</exception>
    public M2Eeprom93C46(M2Scheduler scheduler, ReadOnlySpan<byte> defaultImage = default)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        if (!defaultImage.IsEmpty && defaultImage.Length != 128)
        {
            throw new ArgumentException("93C46 default image must be 128 bytes.", nameof(defaultImage));
        }

        _scheduler = scheduler;
        LoadDefaultImage(defaultImage);
        Reset();
    }

    /// <summary>Gets the current serial state machine state name for diagnostics.</summary>
    public string StateName => _state switch
    {
        EepromState.InReset => "InReset",
        EepromState.WaitForStartBit => "WaitForStartBit",
        EepromState.WaitForCommand => "WaitForCommand",
        EepromState.ReadingData => "ReadingData",
        EepromState.WaitForData => "WaitForData",
        EepromState.WaitForCompletion => "WaitForCompletion",
        _ => "Unknown",
    };

    /// <summary>Gets a value indicating whether the EEPROM is ready (not busy).</summary>
    public bool IsReady => _scheduler.Time >= _completionTick;

    /// <summary>Gets a value indicating whether writes and erases are locked.</summary>
    public bool IsLocked => _locked;

    /// <summary>Loads the EEPROM default image (or all ones when empty).</summary>
    /// <param name="image">128-byte big-endian image.</param>
    public void LoadDefaultImage(ReadOnlySpan<byte> image)
    {
        if (image.IsEmpty)
        {
            Array.Fill(_data, (ushort)0xFFFF);
            return;
        }

        if (image.Length != 128)
        {
            throw new ArgumentException("93C46 image must be 128 bytes.", nameof(image));
        }

        for (int i = 0; i < _data.Length; i++)
        {
            _data[i] = (ushort)((image[i * 2] << 8) | image[(i * 2) + 1]);
        }
    }

    /// <summary>Exports the EEPROM contents as a 128-byte big-endian image.</summary>
    /// <param name="destination">Destination span of at least 128 bytes.</param>
    public void ExportImage(Span<byte> destination)
    {
        if (destination.Length < 128)
        {
            throw new ArgumentException("Destination must hold 128 bytes.", nameof(destination));
        }

        for (int i = 0; i < _data.Length; i++)
        {
            destination[i * 2] = (byte)(_data[i] >> 8);
            destination[(i * 2) + 1] = (byte)_data[i];
        }
    }

    /// <summary>Gets a stored word for diagnostics and tests.</summary>
    /// <param name="address">Word address 0-63.</param>
    /// <returns>The stored 16-bit word.</returns>
    public ushort PeekWord(int address)
    {
        return _data[address];
    }

    /// <summary>Sets a stored word for diagnostics and tests.</summary>
    /// <param name="address">Word address 0-63.</param>
    /// <param name="value">Value to store.</param>
    public void PokeWord(int address, ushort value)
    {
        _data[address] = value;
    }

    /// <summary>Drives the chip-select input.</summary>
    /// <param name="state">Non-zero to assert chip select.</param>
    public void CsWrite(int state)
    {
        state &= 1;
        if (state == _csState)
        {
            return;
        }

        _csState = state;
        if (state == 1)
        {
            _lastCsRisingTick = _scheduler.Time;
        }

        HandleEvent(state == 1 ? EepromEvent.CsRisingEdge : EepromEvent.CsFallingEdge);
    }

    /// <summary>Drives the serial clock input.</summary>
    /// <param name="state">Non-zero to assert the clock.</param>
    public void ClkWrite(int state)
    {
        state &= 1;
        if (state == _clkState)
        {
            return;
        }

        _clkState = state;
        HandleEvent(state == 1 ? EepromEvent.ClkRisingEdge : EepromEvent.ClkFallingEdge);
    }

    /// <summary>Drives the serial data input.</summary>
    /// <param name="state">Non-zero to drive a one bit.</param>
    public void DiWrite(int state)
    {
        _diState = state & 1;
    }

    /// <summary>Reads the combined DO/READY line state.</summary>
    /// <returns>1 when high, 0 when low.</returns>
    public int DoRead()
    {
        if (_state == EepromState.WaitForStartBit)
        {
            return IsReady ? 1 : 0;
        }

        if (_state == EepromState.ReadingData)
        {
            return (_shiftRegister & 0x8000_0000u) != 0 ? 1 : 0;
        }

        return 1;
    }

    /// <summary>Resets the serial interface state while keeping the stored data.</summary>
    public void Reset()
    {
        _state = EepromState.InReset;
        _csState = 0;
        _clkState = 0;
        _diState = 0;
        _lastCsRisingTick = 0;
        _locked = true;
        _bitsAccum = 0;
        _commandAddressAccum = 0;
        _command = EepromCommand.Invalid;
        _address = 0;
        _shiftRegister = 0;
        _completionTick = 0;
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32((int)_state);
        writer.WriteInt32(_csState);
        writer.WriteInt32(_clkState);
        writer.WriteInt32(_diState);
        writer.WriteUInt64(_lastCsRisingTick);
        writer.WriteBoolean(_locked);
        writer.WriteUInt32(_bitsAccum);
        writer.WriteUInt32(_commandAddressAccum);
        writer.WriteInt32((int)_command);
        writer.WriteUInt32(_address);
        writer.WriteUInt32(_shiftRegister);
        writer.WriteUInt64(_completionTick);
        for (int i = 0; i < _data.Length; i++)
        {
            writer.WriteUInt16(_data[i]);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _state = (EepromState)reader.ReadInt32();
        _csState = reader.ReadInt32();
        _clkState = reader.ReadInt32();
        _diState = reader.ReadInt32();
        _lastCsRisingTick = reader.ReadUInt64();
        _locked = reader.ReadBoolean();
        _bitsAccum = reader.ReadUInt32();
        _commandAddressAccum = reader.ReadUInt32();
        _command = (EepromCommand)reader.ReadInt32();
        _address = reader.ReadUInt32();
        _shiftRegister = reader.ReadUInt32();
        _completionTick = reader.ReadUInt64();
        for (int i = 0; i < _data.Length; i++)
        {
            _data[i] = reader.ReadUInt16();
        }
    }

    private void HandleEvent(EepromEvent ev)
    {
        switch (_state)
        {
            case EepromState.InReset:
                if (ev == EepromEvent.CsRisingEdge)
                {
                    SetState(EepromState.WaitForStartBit);
                }

                break;
            case EepromState.WaitForStartBit:
                if (ev == EepromEvent.ClkRisingEdge && _diState == 1 && IsReady && _scheduler.Time > _lastCsRisingTick)
                {
                    _commandAddressAccum = 0;
                    _bitsAccum = 0;
                    SetState(EepromState.WaitForCommand);
                }
                else if (ev == EepromEvent.CsFallingEdge)
                {
                    SetState(EepromState.InReset);
                }

                break;
            case EepromState.WaitForCommand:
                if (ev == EepromEvent.ClkRisingEdge)
                {
                    _commandAddressAccum = (_commandAddressAccum << 1) | (uint)_diState;
                    _bitsAccum++;
                    if (_bitsAccum == 2 + AddressBits)
                    {
                        ExecuteCommand();
                    }
                }
                else if (ev == EepromEvent.CsFallingEdge)
                {
                    SetState(EepromState.InReset);
                }

                break;
            case EepromState.ReadingData:
                if (ev == EepromEvent.ClkRisingEdge)
                {
                    uint bitIndex = _bitsAccum++;
                    if (bitIndex % 16 == 0 && bitIndex == 0)
                    {
                        _shiftRegister = (uint)ReadWord(_address) << 16;
                    }
                    else
                    {
                        _shiftRegister = (_shiftRegister << 1) | 1;
                    }
                }
                else if (ev == EepromEvent.CsFallingEdge)
                {
                    SetState(EepromState.InReset);
                }

                break;
            case EepromState.WaitForData:
                if (ev == EepromEvent.ClkRisingEdge)
                {
                    _shiftRegister = (_shiftRegister << 1) | (uint)_diState;
                    _bitsAccum++;
                    if (_bitsAccum == 16)
                    {
                        ExecuteWriteCommand();
                    }
                }
                else if (ev == EepromEvent.CsFallingEdge)
                {
                    SetState(EepromState.InReset);
                }

                break;
            case EepromState.WaitForCompletion:
                if (ev == EepromEvent.CsFallingEdge)
                {
                    SetState(EepromState.InReset);
                }

                break;
        }
    }

    private void SetState(EepromState state)
    {
        _state = state;
    }

    private ushort ReadWord(uint address)
    {
        return _data[address & 63u];
    }

    private void WriteWord(uint address, uint value)
    {
        _data[address & 63u] = (ushort)value;
    }

    private void ExecuteCommand()
    {
        _command = EepromCommand.Invalid;
        _address = _commandAddressAccum & 0x3F;
        switch (_commandAddressAccum >> AddressBits)
        {
            case 0:
                switch (_address >> (AddressBits - 2))
                {
                    case 0:
                        _command = EepromCommand.Lock;
                        break;
                    case 1:
                        _command = EepromCommand.WriteAll;
                        break;
                    case 2:
                        _command = EepromCommand.EraseAll;
                        break;
                    case 3:
                        _command = EepromCommand.Unlock;
                        break;
                }

                _address = 0;
                break;
            case 1:
                _command = EepromCommand.Write;
                break;
            case 2:
                _command = EepromCommand.Read;
                break;
            case 3:
                _command = EepromCommand.Erase;
                break;
        }

        _bitsAccum = 0;
        switch (_command)
        {
            case EepromCommand.Read:
                _shiftRegister = 0;
                SetState(EepromState.ReadingData);
                break;
            case EepromCommand.Write:
            case EepromCommand.WriteAll:
                _shiftRegister = 0;
                SetState(EepromState.WaitForData);
                break;
            case EepromCommand.Erase:
                if (_locked)
                {
                    SetState(EepromState.InReset);
                    break;
                }

                WriteWord(_address, 0xFFFF);
                _completionTick = _scheduler.Time + M2Timing.FromMicroseconds(EraseTimeMicroseconds);
                SetState(EepromState.WaitForCompletion);
                break;
            case EepromCommand.Lock:
                _locked = true;
                SetState(EepromState.InReset);
                break;
            case EepromCommand.Unlock:
                _locked = false;
                SetState(EepromState.InReset);
                break;
            case EepromCommand.EraseAll:
                if (_locked)
                {
                    SetState(EepromState.InReset);
                    break;
                }

                Array.Fill(_data, (ushort)0xFFFF);
                _completionTick = _scheduler.Time + M2Timing.FromMicroseconds(EraseAllTimeMicroseconds);
                SetState(EepromState.WaitForCompletion);
                break;
            default:
                SetState(EepromState.InReset);
                break;
        }
    }

    private void ExecuteWriteCommand()
    {
        switch (_command)
        {
            case EepromCommand.Write:
                if (_locked)
                {
                    SetState(EepromState.InReset);
                    break;
                }

                WriteWord(_address, _shiftRegister & 0xFFFF);
                _completionTick = _scheduler.Time + M2Timing.FromMicroseconds(WriteTimeMicroseconds);
                SetState(EepromState.WaitForCompletion);
                break;
            case EepromCommand.WriteAll:
                if (_locked)
                {
                    SetState(EepromState.InReset);
                    break;
                }

                for (int i = 0; i < _data.Length; i++)
                {
                    _data[i] &= (ushort)_shiftRegister;
                }

                _completionTick = _scheduler.Time + M2Timing.FromMicroseconds(WriteAllTimeMicroseconds);
                SetState(EepromState.WaitForCompletion);
                break;
            default:
                SetState(EepromState.InReset);
                break;
        }
    }

    private enum EepromState
    {
        InReset = 0,
        WaitForStartBit = 1,
        WaitForCommand = 2,
        ReadingData = 3,
        WaitForData = 4,
        WaitForCompletion = 5,
    }

    private enum EepromCommand
    {
        Invalid = 0,
        Read = 1,
        Write = 2,
        Erase = 3,
        Lock = 4,
        Unlock = 5,
        WriteAll = 6,
        EraseAll = 7,
    }

    private enum EepromEvent
    {
        CsRisingEdge = 1 << 0,
        CsFallingEdge = 1 << 1,
        ClkRisingEdge = 1 << 2,
        ClkFallingEdge = 1 << 3,
    }
}
