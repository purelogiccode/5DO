using System;
using System.Collections.Generic;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Home CDE MicroSlot controller and optional storage card.
/// </summary>
/// <remarks>
/// The controller implements the four CDE MicroSlot registers used by
/// Portfolio's <c>microslot</c> and <c>Dipir</c> microcard channel: a status
/// register (clock speed, reset, cardless, attention, input/output FIFO flags),
/// a bidirectional data register, and the write-byte/opcode registers. The
/// optional card model accepts the generic microcard identify/attention
/// commands and the storage-card read-config/read/write command stream used by
/// Portfolio's <c>mchan.c</c> and <c>storagecard.c</c>. It is an original C#
/// model informed only by the Portfolio protocol behavior.
/// </remarks>
public sealed class M2MicroSlot : IM2Stateful
{
    /// <summary>Number of micro slots addressable by the microslot protocol.</summary>
    public const int SlotCount = 4;

    /// <summary>Status bit requesting or reporting a CDE microslot reset.</summary>
    public const byte StatusReset = 0x04;

    /// <summary>Status bit indicating that the selected slot has no card.</summary>
    public const byte StatusCardless = 0x08;

    /// <summary>Status bit indicating a card attention event.</summary>
    public const byte StatusAttention = 0x10;

    /// <summary>Status bit indicating a received byte is available in RWS.</summary>
    public const byte StatusInFull = 0x20;

    /// <summary>Status bit indicating the output path is busy.</summary>
    public const byte StatusOutFull = 0x40;

    private const byte CommandRead = 0x00;
    private const byte CommandReadConfig = 0x01;
    private const byte CommandWrite = 0x80;
    private const byte AttentionNewCard = 0x01;

    private enum ParserState : byte
    {
        Idle,
        ReadHeader,
        WriteHeader,
        DownloadHeader,
        WriteData,
    }

    private readonly Queue<byte> _input = new();
    private byte[] _cardImage;
    private byte _cardId;
    private int _cardSlot;
    private bool _hasCard;
    private byte _clockSpeed;
    private int _selectedSlot = -1;
    private byte _attention;
    private ParserState _parserState;
    private byte _headerIndex;
    private uint _address;
    private int _remaining;

    /// <summary>Initializes a new instance of the <see cref="M2MicroSlot"/> class.</summary>
    /// <param name="cardImage">Optional card memory/ROM image; empty means no card inserted.</param>
    /// <param name="cardId">Card ID byte returned by OUTIDENTIFY.</param>
    /// <param name="cardSlot">Slot number (0-3) containing the card.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="cardSlot"/> is outside 0-3.</exception>
    public M2MicroSlot(ReadOnlySpan<byte> cardImage = default, byte cardId = 0, int cardSlot = 0)
    {
        if (cardSlot is < 0 or >= SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(cardSlot), cardSlot, "MicroSlot card slot must be between 0 and 3.");
        }

        _cardSlot = cardSlot;
        _cardId = cardId;
        if (!cardImage.IsEmpty)
        {
            _hasCard = true;
            _cardImage = cardImage.ToArray();
            _attention = AttentionNewCard;
        }
        else
        {
            _cardImage = [];
        }

        Reset();
    }

    /// <summary>Gets a value indicating whether a card is inserted.</summary>
    public bool HasCard => _hasCard;

    /// <summary>Gets the card memory/ROM image.</summary>
    public ReadOnlySpan<byte> CardImage => _cardImage;

    /// <summary>Gets the currently selected slot, or -1 when no slot is selected.</summary>
    public int SelectedSlot => _selectedSlot;

    /// <summary>Gets the card attention latch byte.</summary>
    public byte Attention => _attention;

    /// <summary>Gets the number of bytes waiting in the received-byte FIFO.</summary>
    public int InputCount => _input.Count;

    /// <summary>Resets the controller while preserving inserted card contents and attention state.</summary>
    public void Reset()
    {
        _clockSpeed = 0;
        ResetController();
    }

    /// <summary>Gets the CDE_MICRO_STATUS register value.</summary>
    /// <returns>Status byte.</returns>
    public byte ReadStatus()
    {
        byte status = _clockSpeed;
        if (!CardSelected)
        {
            status |= StatusCardless;
        }

        if (_hasCard && _attention != 0)
        {
            status |= StatusAttention;
        }

        if (_input.Count != 0)
        {
            status |= StatusInFull;
        }

        return status;
    }

    /// <summary>Reads one received byte from CDE_MICRO_RWS.</summary>
    /// <returns>The next received byte, or zero when the FIFO is empty.</returns>
    public byte ReadRws()
    {
        return _input.Count == 0 ? (byte)0 : _input.Dequeue();
    }

    /// <summary>Writes the CDE_MICRO_STATUS register.</summary>
    /// <param name="value">Speed/reset control value.</param>
    public void WriteStatus(byte value)
    {
        if ((value & StatusReset) != 0)
        {
            ResetController();
        }

        _clockSpeed = (byte)(value & 0x03);
    }

    /// <summary>Writes CDE_MICRO_RWS; a zero write performs OUTSYNCH.</summary>
    /// <param name="value">Synchronization value.</param>
    public void WriteRws(byte value)
    {
        if (value == 0)
        {
            _selectedSlot = -1;
            ResetTransaction();
        }
    }

    /// <summary>Writes CDE_MICRO_WI (unused by the Portfolio storage-card protocol).</summary>
    /// <param name="value">Ignored value.</param>
    public void WriteWi(byte value)
    {
        _ = value;
    }

    /// <summary>Writes a card data byte through CDE_MICRO_WOB.</summary>
    /// <param name="value">Data byte.</param>
    public void WriteWob(byte value)
    {
        if (!CardSelected)
        {
            return;
        }

        switch (_parserState)
        {
            case ParserState.Idle:
                if (value is CommandRead or CommandReadConfig)
                {
                    _parserState = ParserState.ReadHeader;
                    _headerIndex = 0;
                    _address = 0;
                    _remaining = 0;
                }
                else if (value == CommandWrite)
                {
                    _parserState = ParserState.WriteHeader;
                    _headerIndex = 0;
                    _address = 0;
                    _remaining = 0;
                }

                break;

            case ParserState.ReadHeader:
            case ParserState.WriteHeader:
            case ParserState.DownloadHeader:
                AccumulateHeaderByte(value);
                break;

            case ParserState.WriteData:
                if (_remaining > 0)
                {
                    if (_address < (uint)_cardImage.Length)
                    {
                        _cardImage[(int)_address] = value;
                    }

                    _address++;
                    _remaining--;
                    if (_remaining == 0)
                    {
                        _parserState = ParserState.Idle;
                    }
                }

                break;
        }
    }

    /// <summary>Writes a micro-opcode through CDE_MICRO_WO.</summary>
    /// <param name="value">Opcode byte.</param>
    public void WriteWo(byte value)
    {
        if ((value & 0xF0) == 0x40)
        {
            SelectSlot((value >> 2) & 0x03);
            return;
        }

        switch (value)
        {
            case 0x04: // MC_OUTRESET
                ResetTransaction();
                break;
            case 0x80: // MC_OUTIDENTIFY
                if (CardSelected)
                {
                    ResetTransaction();
                    _input.Enqueue(_cardId);
                }

                break;
            case 0x90: // MC_OUTDOWNLOAD
                if (CardSelected)
                {
                    ResetTransaction();
                    _parserState = ParserState.DownloadHeader;
                }

                break;
            case 0xA0: // MC_OUTATTENREG
                if (CardSelected)
                {
                    ResetTransaction();
                    _input.Enqueue(_attention);
                    _attention = 0;
                }

                break;
        }
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBoolean(_hasCard);
        writer.WriteByte(_cardId);
        writer.WriteInt32(_cardSlot);
        writer.WriteByte(_clockSpeed);
        writer.WriteInt32(_selectedSlot);
        writer.WriteByte(_attention);
        writer.WriteByte((byte)_parserState);
        writer.WriteByte(_headerIndex);
        writer.WriteUInt32(_address);
        writer.WriteInt32(_remaining);
        writer.WriteInt32(_input.Count);
        foreach (byte value in _input)
        {
            writer.WriteByte(value);
        }

        writer.WriteInt32(_cardImage.Length);
        writer.WriteBytes(_cardImage);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _hasCard = reader.ReadBoolean();
        _cardId = reader.ReadByte();
        _cardSlot = reader.ReadInt32();
        _clockSpeed = reader.ReadByte();
        _selectedSlot = reader.ReadInt32();
        _attention = reader.ReadByte();
        _parserState = (ParserState)reader.ReadByte();
        _headerIndex = reader.ReadByte();
        _address = reader.ReadUInt32();
        _remaining = reader.ReadInt32();
        int inputCount = reader.ReadInt32();
        _input.Clear();
        for (int i = 0; i < inputCount; i++)
        {
            _input.Enqueue(reader.ReadByte());
        }

        int imageLength = reader.ReadInt32();
        _cardImage = new byte[imageLength];
        reader.ReadBytes(_cardImage);
    }

    private bool CardSelected => _hasCard && _selectedSlot == _cardSlot;

    private void SelectSlot(int slot)
    {
        _selectedSlot = slot;
        ResetTransaction();
    }

    private void ResetController()
    {
        _selectedSlot = -1;
        ResetTransaction();
    }

    private void ResetTransaction()
    {
        _input.Clear();
        _parserState = ParserState.Idle;
        _headerIndex = 0;
        _address = 0;
        _remaining = 0;
    }

    private void AccumulateHeaderByte(byte value)
    {
        switch (_headerIndex)
        {
            case 0:
                _address = (uint)value << 16;
                break;
            case 1:
                _address |= (uint)value << 8;
                break;
            case 2:
                _address |= value;
                break;
            case 3:
                _remaining = value << 8;
                break;
            case 4:
                _remaining |= value;
                _remaining++;
                _headerIndex = 0;
                CompleteHeader();
                return;
        }

        _headerIndex++;
    }

    private void CompleteHeader()
    {
        if (_parserState == ParserState.WriteHeader)
        {
            _parserState = ParserState.WriteData;
            return;
        }

        int count = _remaining;
        _remaining = 0;
        for (int i = 0; i < count; i++)
        {
            long index = _address + i;
            byte value = index < _cardImage.Length ? _cardImage[(int)index] : (byte)0;
            _input.Enqueue(value);
        }

        _parserState = ParserState.Idle;
    }
}
