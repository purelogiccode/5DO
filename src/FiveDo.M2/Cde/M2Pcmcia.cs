using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Memory image for a synthetic PCMCIA card attached to a home CDE slot.
/// </summary>
/// <remarks>
/// The card exposes separate Common and Attribute memory spaces plus an optional
/// little-endian VISA configuration ROM. The model is intended for behavioral
/// validation of Portfolio's <c>Dipir</c> and <c>pcmciaslot</c> register and
/// memory-window paths; it is not a vendor-specific card implementation.
/// </remarks>
public sealed class M2PcmciaCard
{
    /// <summary>Maximum card memory array accepted by the model (64 MB BioBus slot size).</summary>
    public const int MaxMemorySize = 0x0400_0000;

    private readonly byte[] _commonMemory;
    private readonly byte[] _attributeMemory;
    private readonly byte[] _visaRom;

    /// <summary>Initializes a new instance of the <see cref="M2PcmciaCard"/> class.</summary>
    /// <param name="commonMemory">Initial common-memory contents.</param>
    /// <param name="attributeMemory">Initial attribute-memory contents.</param>
    /// <param name="visaRom">Optional little-endian VISA ROM bytes.</param>
    /// <param name="writeProtected">Whether writes to the card are ignored.</param>
    /// <exception cref="ArgumentException">Thrown when a memory image exceeds 64 MB.</exception>
    public M2PcmciaCard(
        ReadOnlySpan<byte> commonMemory = default,
        ReadOnlySpan<byte> attributeMemory = default,
        ReadOnlySpan<byte> visaRom = default,
        bool writeProtected = false)
    {
        if (commonMemory.Length > MaxMemorySize)
        {
            throw new ArgumentException("PCMCIA common memory cannot exceed 64 MB.", nameof(commonMemory));
        }

        if (attributeMemory.Length > MaxMemorySize)
        {
            throw new ArgumentException("PCMCIA attribute memory cannot exceed 64 MB.", nameof(attributeMemory));
        }

        if (visaRom.Length > MaxMemorySize)
        {
            throw new ArgumentException("PCMCIA VISA ROM cannot exceed 64 MB.", nameof(visaRom));
        }

        _commonMemory = commonMemory.ToArray();
        _attributeMemory = attributeMemory.ToArray();
        _visaRom = visaRom.ToArray();
        WriteProtected = writeProtected;
    }

    /// <summary>Gets the common-memory contents.</summary>
    public ReadOnlySpan<byte> CommonMemory => _commonMemory;

    /// <summary>Gets the attribute-memory contents.</summary>
    public ReadOnlySpan<byte> AttributeMemory => _attributeMemory;

    /// <summary>Gets the little-endian VISA ROM bytes.</summary>
    public ReadOnlySpan<byte> VisaRom => _visaRom;

    /// <summary>Gets a value indicating whether writes to the card are ignored.</summary>
    public bool WriteProtected { get; }

    internal byte[] CommonStorage => _commonMemory;

    internal byte[] AttributeStorage => _attributeMemory;

    internal byte[] VisaStorage => _visaRom;
}

/// <summary>
/// Home CDE PCMCIA slot configuration, VISA download, and card-memory model.
/// </summary>
/// <remarks>
/// Implements the per-slot <c>CDE_DEVx_CONF</c>, <c>CDE_DEVx_VISA_CONF</c>,
/// <c>CDE_DEV_STATE</c>, <c>CDE_DEV_DETECT</c>, and card memory windows used by
/// Portfolio's <c>Dipir</c> PCMCIA channel and <c>pcmciaslot</c> driver. Slots 5
/// and 6 can hold optional <see cref="M2PcmciaCard"/> instances; slot 7 retains
/// register/cardless behavior because its address window also hosts other home
/// devices. Set bits use write-set/clear-register semantics matching
/// <c>SetPowerBusBits</c>/<c>ClearPowerBusBits</c>.
/// </remarks>
public sealed class M2Pcmcia : IM2Stateful
{
    /// <summary>Configuration bit selecting PCMCIA attribute memory.</summary>
    public const uint DeviceConfAttrSpace = 0x0000_0001;

    /// <summary>Configuration bit selecting PCMCIA I/O space.</summary>
    public const uint DeviceConfIoSpace = 0x0000_0002;

    /// <summary>Configuration bit enabling I/O configuration.</summary>
    public const uint DeviceConfIoConf = 0x0000_0004;

    /// <summary>Configuration bit selecting 16-bit I/O.</summary>
    public const uint DeviceConfIoIs16 = 0x0000_0008;

    /// <summary>Configuration bit resetting the BioBus card interface.</summary>
    public const uint DeviceConfBioBusReset = 0x0000_0020;

    /// <summary>Configuration bit requesting a VISA configuration download.</summary>
    public const uint DeviceConfVisaDownload = 0x0000_0040;

    /// <summary>Configuration bit selecting BioBus safe mode.</summary>
    public const uint DeviceConfSafe = 0x0000_0100;

    private const int FirstSlot = 5;
    private const int SlotCount = 3;
    private const uint Dev5Present = 0x0000_0080;
    private const uint Dev6Present = 0x0000_0100;
    private const uint Dev7Present = 0x0000_0200;
    private const uint Dev5WriteProtect = 0x0000_0001;
    private const uint Dev6WriteProtect = 0x0000_0008;
    private const uint Dev7WriteProtect = 0x0000_0040;

    private readonly SlotState[] _slots = [new(), new(), new()];

    /// <summary>Initializes a new instance of the <see cref="M2Pcmcia"/> class.</summary>
    /// <param name="slot5Card">Optional card in PCMCIA slot 5.</param>
    /// <param name="slot6Card">Optional card in PCMCIA slot 6.</param>
    public M2Pcmcia(M2PcmciaCard? slot5Card = null, M2PcmciaCard? slot6Card = null)
    {
        _slots[0].Card = slot5Card;
        _slots[1].Card = slot6Card;
        Reset();
    }

    /// <summary>Gets the CDE_DEV_DETECT register value.</summary>
    /// <returns>Device presence bits for slots 5-7.</returns>
    public uint ReadDeviceDetect()
    {
        uint result = 0;
        if (_slots[0].Card is not null)
        {
            result |= Dev5Present;
        }

        if (_slots[1].Card is not null)
        {
            result |= Dev6Present;
        }

        if (_slots[2].Card is not null)
        {
            result |= Dev7Present;
        }

        return result;
    }

    /// <summary>Gets the CDE_DEV_STATE register value.</summary>
    /// <returns>Write-protect and VISA handshake bits for slots 5-7.</returns>
    public uint ReadDeviceState()
    {
        uint result = 0;
        if (_slots[0].Card?.WriteProtected == true)
        {
            result |= Dev5WriteProtect;
        }

        if (_slots[1].Card?.WriteProtected == true)
        {
            result |= Dev6WriteProtect;
        }

        if (_slots[2].Card?.WriteProtected == true)
        {
            result |= Dev7WriteProtect;
        }

        return result;
    }

    /// <summary>Gets the CDE_DEV_ERROR register value.</summary>
    /// <returns>Zero when no slot error is latched.</returns>
    public uint ReadDeviceError() => 0;

    /// <summary>Reads a slot's CDE_DEVx_CONF register.</summary>
    /// <param name="slot">PCMCIA slot number 5-7.</param>
    /// <returns>The configuration register value.</returns>
    public uint ReadDeviceConf(int slot)
    {
        return _slots[SlotIndex(slot)].Conf;
    }

    /// <summary>Writes set or clear bits to a slot's CDE_DEVx_CONF register.</summary>
    /// <param name="slot">PCMCIA slot number 5-7.</param>
    /// <param name="data">Bit mask to set or clear.</param>
    /// <param name="clear">True for clear-register mode, false for set-register mode.</param>
    public void WriteDeviceConf(int slot, uint data, bool clear)
    {
        int index = SlotIndex(slot);
        ref SlotState state = ref _slots[index];
        uint old = state.Conf;
        uint updated = clear ? old & ~data : old | data;
        state.Conf = updated;
        if ((old & DeviceConfVisaDownload) == 0 && (updated & DeviceConfVisaDownload) != 0)
        {
            HandleVisaDownload(ref state);
        }
    }

    /// <summary>Reads a slot's CDE_DEVx_VISA_CONF register.</summary>
    /// <param name="slot">PCMCIA slot number 5-7.</param>
    /// <returns>The last downloaded VISA word, or zero.</returns>
    public uint ReadVisaConf(int slot)
    {
        return _slots[SlotIndex(slot)].VisaConf;
    }

    /// <summary>Reads one byte from the selected slot's PCMCIA memory window.</summary>
    /// <param name="slot">PCMCIA slot number 5-7.</param>
    /// <param name="offset">Offset within the 64 MB slot window.</param>
    /// <returns>The memory byte, or zero when no card or out of range.</returns>
    public byte ReadMemory(int slot, uint offset)
    {
        SlotState state = _slots[SlotIndex(slot)];
        M2PcmciaCard? card = state.Card;
        if (card is null)
        {
            return 0;
        }

        byte[] memory = (state.Conf & DeviceConfAttrSpace) != 0
            ? card.AttributeStorage
            : card.CommonStorage;
        return offset < (uint)memory.Length ? memory[offset] : (byte)0;
    }

    /// <summary>Writes one byte to the selected slot's PCMCIA memory window.</summary>
    /// <param name="slot">PCMCIA slot number 5-7.</param>
    /// <param name="offset">Offset within the 64 MB slot window.</param>
    /// <param name="value">Value to write.</param>
    public void WriteMemory(int slot, uint offset, byte value)
    {
        SlotState state = _slots[SlotIndex(slot)];
        M2PcmciaCard? card = state.Card;
        if (card is null || card.WriteProtected)
        {
            return;
        }

        byte[] memory = (state.Conf & DeviceConfAttrSpace) != 0
            ? card.AttributeStorage
            : card.CommonStorage;
        if (offset < (uint)memory.Length)
        {
            memory[offset] = value;
        }
    }

    /// <summary>Resets slot configuration and VISA download state while preserving card contents.</summary>
    public void Reset()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            ref SlotState state = ref _slots[i];
            state.Conf = 0;
            state.VisaConf = 0;
            state.VisaWordIndex = 0;
        }
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        for (int i = 0; i < SlotCount; i++)
        {
            SlotState state = _slots[i];
            writer.WriteBoolean(state.Card is not null);
            if (state.Card is not null)
            {
                writer.WriteBoolean(state.Card.WriteProtected);
                WriteArray(writer, state.Card.CommonStorage);
                WriteArray(writer, state.Card.AttributeStorage);
                WriteArray(writer, state.Card.VisaStorage);
            }

            writer.WriteUInt32(state.Conf);
            writer.WriteUInt32(state.VisaConf);
            writer.WriteInt32(state.VisaWordIndex);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        for (int i = 0; i < SlotCount; i++)
        {
            ref SlotState state = ref _slots[i];
            bool hasCard = reader.ReadBoolean();
            if (hasCard)
            {
                bool writeProtected = reader.ReadBoolean();
                byte[] common = ReadArray(reader);
                byte[] attribute = ReadArray(reader);
                byte[] visa = ReadArray(reader);
                state.Card = CreateLoadedCard(common, attribute, visa, writeProtected);
            }
            else
            {
                state.Card = null;
            }

            state.Conf = reader.ReadUInt32();
            state.VisaConf = reader.ReadUInt32();
            state.VisaWordIndex = reader.ReadInt32();
        }
    }

    private static int SlotIndex(int slot)
    {
        if (slot is < FirstSlot or >= FirstSlot + SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "PCMCIA slot must be 5, 6, or 7.");
        }

        return slot - FirstSlot;
    }

    private void HandleVisaDownload(ref SlotState state)
    {
        if ((state.Conf & DeviceConfAttrSpace) == 0)
        {
            state.VisaWordIndex = 0;
            state.VisaConf = 0;
            return;
        }

        M2PcmciaCard? card = state.Card;
        if (card is null)
        {
            state.VisaConf = 0;
            return;
        }

        long offset = (long)state.VisaWordIndex * 4;
        byte[] visa = card.VisaStorage;
        uint b0 = offset < visa.Length ? visa[(int)offset] : 0u;
        uint b1 = offset + 1 < visa.Length ? visa[(int)offset + 1] : 0u;
        uint b2 = offset + 2 < visa.Length ? visa[(int)offset + 2] : 0u;
        uint b3 = offset + 3 < visa.Length ? visa[(int)offset + 3] : 0u;
        state.VisaConf = b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
        state.VisaWordIndex++;
    }

    private static void WriteArray(IStateWriter writer, byte[] array)
    {
        writer.WriteInt32(array.Length);
        writer.WriteBytes(array);
    }

    private static byte[] ReadArray(IStateReader reader)
    {
        int length = reader.ReadInt32();
        byte[] array = new byte[length];
        reader.ReadBytes(array);
        return array;
    }

    private static M2PcmciaCard CreateLoadedCard(
        byte[] common,
        byte[] attribute,
        byte[] visa,
        bool writeProtected)
    {
        return new M2PcmciaCard(common, attribute, visa, writeProtected);
    }

    private struct SlotState
    {
        public M2PcmciaCard? Card;
        public uint Conf;
        public uint VisaConf;
        public int VisaWordIndex;
    }
}

/// <summary>
/// Bus window exposing one PCMCIA slot's memory at a 64 MB BioBus region.
/// </summary>
public sealed class M2PcmciaWindow : IM2BusDevice
{
    private readonly M2Pcmcia _pcmcia;
    private readonly int _slot;
    private readonly uint _baseOffset;

    internal M2PcmciaWindow(M2Pcmcia pcmcia, int slot, uint baseOffset)
    {
        _pcmcia = pcmcia;
        _slot = slot;
        _baseOffset = baseOffset;
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset) => _pcmcia.ReadMemory(_slot, _baseOffset + offset);

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return (ushort)((ReadByte(offset) << 8) | ReadByte(offset + 1));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ((uint)ReadByte(offset) << 24)
            | ((uint)ReadByte(offset + 1) << 16)
            | ((uint)ReadByte(offset + 2) << 8)
            | ReadByte(offset + 3);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadByte(offset) << 56)
            | ((ulong)ReadByte(offset + 1) << 48)
            | ((ulong)ReadByte(offset + 2) << 40)
            | ((ulong)ReadByte(offset + 3) << 32)
            | ((ulong)ReadByte(offset + 4) << 24)
            | ((ulong)ReadByte(offset + 5) << 16)
            | ((ulong)ReadByte(offset + 6) << 8)
            | ReadByte(offset + 7);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value) => _pcmcia.WriteMemory(_slot, _baseOffset + offset, value);

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        WriteByte(offset, (byte)(value >> 8));
        WriteByte(offset + 1, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteByte(offset, (byte)(value >> 24));
        WriteByte(offset + 1, (byte)(value >> 16));
        WriteByte(offset + 2, (byte)(value >> 8));
        WriteByte(offset + 3, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        for (int i = 0; i < 8; i++)
        {
            WriteByte(offset + (uint)i, (byte)(value >> (56 - (i * 8))));
        }
    }
}
