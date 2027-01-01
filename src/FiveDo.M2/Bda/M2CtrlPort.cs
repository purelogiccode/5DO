using System;
using System.Collections.Generic;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// BDA control port at physical address <c>0x00070000</c>.
/// </summary>
/// <remarks>
/// Models the eight control-port registers, a line-timed DMA transfer that
/// captures the <c>CPOA</c> output stream and copies an input stream into main RAM
/// while latching the DMA-complete status, and up to four daisy-chained audio-capable
/// virtual M2 control pads. The Portfolio OS <c>controlport</c> driver and
/// <c>EventBroker</c>/<c>ControlPadDriver</c>/<c>MouseDriver</c>/<c>GlassesDriver</c>/
/// <c>StickDriver</c>/<c>SteeringWheelDriver</c>/<c>LightGunDriver</c> sources were used
/// only as behavioral reference; the implementation is original C#. Each pad input stream follows the M2 pad
/// wire format decoded by <c>ControlPadDriver</c>: 0xA0 device byte, two button bytes
/// (byte 2 bit 0 advertises the pad audio output), four analog bytes, and one padding
/// byte, followed by 0xFF chain-end bytes. Pad N uses
/// <see cref="M2InputState.Player1"/>..<see cref="M2InputState.Player4"/> and
/// <see cref="M2InputState.StartMask"/> bit N-1. Optional mouse and stereo-glasses pods
/// may be appended after the pads: the mouse emits the four-byte 0x49 report decoded by
/// <c>MouseDriver</c> (buttons plus ten-bit signed X/Y deltas), and the glasses emit
/// their single-byte 0x41 identity. Optional extended-ID analog-joystick (0x01) and
/// steering-wheel (0x06) pods follow in that order, each with the EventBroker extended
/// length header (0x70, 8) and the nine-byte input layout decoded by <c>StickDriver</c>
/// and <c>SteeringWheelDriver</c> (three packed ten-bit axes and upper button bits).
/// An optional 0x4D light-gun pod follows with the five-byte input layout decoded by
/// <c>LightGunDriver</c> (five upper button bits, a 20-bit timing counter, and a
/// five-bit line-pulse count). An optional 0x4B keyboard pod follows with a
/// three-byte 24-bit input frame (device byte, current PS/2 Scan Code Set 2 byte, and
/// zero padding) and a 16-bit PS/2 command/LED output word. An optional 0x56
/// control-port splitter pod follows the pads and precedes the peripheral pods: its
/// four-byte input block is the device byte followed by the 24-bit big-endian
/// readback of its captured 32-bit output word, as decoded by Portfolio's
/// <c>SplitterDriver</c>.
/// Captured output bytes carry pad audio-channel settings in bits 7-6, packed from the
/// end of the buffer in pad order (pad 1 in the final byte, pad 2 in the preceding byte,
/// and so on); appended pods consume output bits after those pad bytes. When enabled,
/// the splitter consumes 32 output bits after the pad outputs; peripheral pods consume
/// their output bits after the splitter. The glasses' four-bit output follows the pad
/// bytes, optional splitter word, and optional two mouse bits (audio channels in
/// bits 0-1, opaque right/left lens in bits 2/3, matching <c>GlassesDriver</c>).
/// </remarks>
public sealed class M2CtrlPort : IM2BusDevice, IM2Stateful
{
    private const uint RegCpIs = 0x00;
    private const uint RegCpIe = 0x04;
    private const uint RegCpCfg1 = 0x08;
    private const uint RegCpCfg2 = 0x0C;
    private const uint RegCpSt = 0x10;
    private const uint RegCpIa = 0x14;
    private const uint RegCpOa = 0x18;
    private const uint RegCpCt = 0x1C;

    private const uint StatusDmaComplete = 0x01;
    private const uint StatusMask = 0x07;
    private const uint ControlEnable = 0x8000_0000;
    private const uint ControlCountMask = 0x7FFF_FFFF;
    private const uint MaxTransferBytes = 0x10000u;
    private const int MaxPadCount = 4;
    private const int M2PadStreamBytes = 8;
    private const int MouseStreamBytes = 4;
    private const int StickStreamBytes = 9;
    private const int LightGunStreamBytes = 5;
    private const int KeyboardStreamBytes = 3;
    private const int SplitterStreamBytes = 4;
    private const int SplitterOutputBits = 32;
    private const int KeyboardOutputBits = 16;
    private const int MaxQueuedKeyboardScancodes = 4096;
    private const uint SplitterReadbackMask = 0x00FF_FFFFu;
    private const byte M2PadId = 0xA0;
    private const byte MouseId = 0x49;
    private const byte GlassesId = 0x41;
    private const byte LightGunId = 0x4D;
    private const byte KeyboardId = 0x4B;
    private const byte KeyboardSetLedsCommand = 0xED;
    private const byte SplitterId = 0x56;
    private const byte AnalogStickId = 0x01;
    private const byte SteeringWheelId = 0x06;
    private const byte ExtendedStickHeader = 0x70;
    private const byte ExtendedStickPayloadBytes = 8;
    private const byte AudioControllerFlag = 0x01;
    private const byte ChainEnd = 0xFF;
    private const byte AnalogCenter = 0x80;

    /// <summary>Audio channel setting that mutes the M2 pad audio output.</summary>
    public const byte AudioChannelsMute = 0;

    /// <summary>Audio channel setting that routes the right channel to both outputs.</summary>
    public const byte AudioChannelsRightToBoth = 1;

    /// <summary>Audio channel setting that routes the left channel to both outputs.</summary>
    public const byte AudioChannelsLeftToBoth = 2;

    /// <summary>Audio channel setting for normal stereo output.</summary>
    public const byte AudioChannelsStereo = 3;

    private readonly M2Scheduler _scheduler;
    private readonly M2ScreenTiming _timing;
    private readonly M2Memory _ram;
    private readonly M2Timer _dmaTimer;

    private uint _intStatus;
    private uint _intEnable;
    private uint _config1;
    private uint _config2;
    private uint _startLine;
    private uint _inputAddress;
    private uint _outputAddress;
    private uint _control;
    private uint _transferCount;
    private bool _running;
    private bool _interruptLine;
    private ulong _readCount;
    private ulong _dmaTransferCount;
    private byte[] _outputCapture = [];
    private int _outputLength;
    private int _padCount = 1;
    private bool _mouseEnabled;
    private bool _glassesEnabled;
    private bool _analogStickEnabled;
    private bool _steeringWheelEnabled;
    private bool _lightGunEnabled;
    private bool _keyboardEnabled;
    private bool _splitterEnabled;
    private readonly Queue<byte> _keyboardScancodes = new();
    private byte _keyboardCurrentScancode;
    private bool _keyboardRepeatPending;
    private byte _keyboardPendingScancode;
    private readonly byte[] _padAudioChannels =
    [
        AudioChannelsStereo,
        AudioChannelsStereo,
        AudioChannelsStereo,
        AudioChannelsStereo,
    ];

    /// <summary>Initializes a new instance of the <see cref="M2CtrlPort"/> class.</summary>
    /// <param name="scheduler">Machine scheduler used for the DMA-completion timer.</param>
    /// <param name="timing">Raster timing used to locate the <c>CPST</c> start line.</param>
    /// <param name="ram">Shared main RAM backing control-port DMA buffers.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public M2CtrlPort(M2Scheduler scheduler, M2ScreenTiming timing, M2Memory ram)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(timing);
        ArgumentNullException.ThrowIfNull(ram);
        _scheduler = scheduler;
        _timing = timing;
        _ram = ram;
        _dmaTimer = scheduler.CreateTimer("ctrlport-dma", OnDmaTimer);
        Reset();
    }

    /// <summary>Gets or sets the callback invoked when the port interrupt line state changes.</summary>
    public Action<bool>? InterruptHandler { get; set; }

    /// <summary>Gets or sets the supplier of the virtual M2 control pad's input snapshot.</summary>
    /// <remarks>
    /// The snapshot is sampled when a DMA transfer completes. Player 1 is exposed as
    /// one M2 control pad: <c>Buttons</c> bits 0-2 map to A/B/C, bits 3-5 to D/E/F,
    /// bit 6 to Trigger, bit 7 to RightShift and bit 8 to LeftShift;
    /// <c>StartMask</c> bit 0 maps to Start; <c>StickX</c>/<c>StickY</c> supply both
    /// digital directions (negative is left/up) and the two analog stick bytes.
    /// </remarks>
    public Func<M2InputState>? InputProvider { get; set; }

    /// <summary>Gets or sets the callback invoked when DMA writes the input buffer to main RAM.</summary>
    public Action<uint, int>? DmaWriteObserver { get; set; }

    /// <summary>Gets the number of register reads performed.</summary>
    public ulong ReadCount => _readCount;

    /// <summary>Gets the number of completed DMA transfers.</summary>
    public ulong DmaTransferCount => _dmaTransferCount;

    /// <summary>Gets the control-port interrupt status register.</summary>
    public uint InterruptStatus => _intStatus & StatusMask;

    /// <summary>Gets the control-port interrupt enable register.</summary>
    public uint InterruptEnable => _intEnable;

    /// <summary>Gets a value indicating whether a DMA transfer is armed or in progress.</summary>
    public bool IsTransferRunning => _running;

    /// <summary>Gets the output bytes read from <c>CPOA</c> by the most recent completed transfer.</summary>
    public ReadOnlySpan<byte> OutputCapture => _outputCapture.AsSpan(0, _outputLength);

    /// <summary>
    /// Gets or sets the number of daisy-chained virtual M2 pads (1-4).
    /// </summary>
    /// <remarks>The pad count is part of serialized control-port state.</remarks>
    public int PadCount
    {
        get => _padCount;
        set
        {
            if (value is < 1 or > MaxPadCount)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "M2 control-port pad count must be between 1 and 4.");
            }

            _padCount = value;
        }
    }

    /// <summary>Gets or sets a value indicating whether a 0x49 mouse pod follows the pads on the chain.</summary>
    /// <remarks>The mouse pod setting is part of serialized control-port state.</remarks>
    public bool MouseEnabled
    {
        get => _mouseEnabled;
        set => _mouseEnabled = value;
    }

    /// <summary>Gets or sets a value indicating whether a 0x41 stereo-glasses pod follows the pads and optional mouse.</summary>
    /// <remarks>The stereo-glasses pod setting is part of serialized control-port state.</remarks>
    public bool StereoGlassesEnabled
    {
        get => _glassesEnabled;
        set => _glassesEnabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether an extended-ID 0x01 analog joystick pod
    /// follows the pads, optional mouse, and optional stereo glasses.
    /// </summary>
    /// <remarks>
    /// The pod emits the nine-byte extended-ID input layout decoded by Portfolio's
    /// <c>StickDriver</c> from <see cref="M2InputState.AnalogStick"/>. The setting is
    /// part of serialized control-port state.
    /// </remarks>
    public bool AnalogStickEnabled
    {
        get => _analogStickEnabled;
        set => _analogStickEnabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether an extended-ID 0x06 steering wheel pod
    /// follows the pads, optional mouse, optional stereo glasses, and optional analog stick.
    /// </summary>
    /// <remarks>
    /// The wheel uses the same nine-byte input layout as the analog stick and reads
    /// <see cref="M2InputState.SteeringWheel"/>. The setting is part of serialized
    /// control-port state.
    /// </remarks>
    public bool SteeringWheelEnabled
    {
        get => _steeringWheelEnabled;
        set => _steeringWheelEnabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether a 0x4D light-gun pod follows the pads,
    /// optional mouse, optional stereo glasses, and optional extended stick pods.
    /// </summary>
    /// <remarks>
    /// The pod emits the five-byte 0x4D input report decoded by Portfolio's
    /// <c>LightGunDriver</c> from <see cref="M2InputState.LightGun"/>. The setting is
    /// part of serialized control-port state.
    /// </remarks>
    public bool LightGunEnabled
    {
        get => _lightGunEnabled;
        set => _lightGunEnabled = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether a 0x4B keyboard pod follows the light gun.
    /// </summary>
    /// <remarks>
    /// The keyboard emits the three-byte input layout parsed by Portfolio's
    /// <c>EventBroker</c> as 24 input bits and 16 output bits: the 0x4B device byte, the
    /// current PS/2 Scan Code Set 2 byte, and a reserved zero byte. The guest sends the
    /// PS/2 set-LEDs command (0xED) and LED mask in the two output bytes. The setting is
    /// part of serialized control-port state.
    /// </remarks>
    public bool KeyboardEnabled
    {
        get => _keyboardEnabled;
        set => _keyboardEnabled = value;
    }

    /// <summary>Gets the number of queued PS/2 scancode bytes waiting for the keyboard pod.</summary>
    public int QueuedKeyboardScancodeCount => _keyboardScancodes.Count;

    /// <summary>
    /// Gets or sets a value indicating whether a 0x56 control-port splitter pod sits
    /// after the pads and before the peripheral pods on the chain.
    /// </summary>
    /// <remarks>
    /// The splitter emits a four-byte input block whose final three bytes are the
    /// big-endian 24-bit readback of its captured 32-bit output word, matching
    /// Portfolio's <c>SplitterDriver</c>. Its output word occupies 32 bits after the
    /// pad output bytes. The setting is part of serialized control-port state.
    /// </remarks>
    public bool SplitterEnabled
    {
        get => _splitterEnabled;
        set => _splitterEnabled = value;
    }

    /// <summary>
    /// Gets the 32-bit splitter output word decoded from the most recent captured
    /// output buffer when <see cref="SplitterEnabled"/> is set.
    /// </summary>
    public uint SplitterOutput => _splitterEnabled
        ? ReadOutputBits(SplitterOutputBitOffset, SplitterOutputBits)
        : 0u;

    /// <summary>
    /// Gets the 24-bit splitter configuration readback returned in the splitter input
    /// block when <see cref="SplitterEnabled"/> is set.
    /// </summary>
    public uint SplitterReadback => SplitterOutput & SplitterReadbackMask;

    /// <summary>
    /// Gets the first virtual M2 pad's two-bit audio channel setting decoded from the
    /// M2 pad output byte packed by Portfolio's <c>ControlPadDriver</c> (bits 7-6 of
    /// the final output byte).
    /// </summary>
    public byte PadAudioChannels => _padAudioChannels[0];

    /// <summary>
    /// Gets the four-bit stereo-glasses output decoded from the most recent captured
    /// output buffer when <see cref="StereoGlassesEnabled"/> is set.
    /// </summary>
    /// <remarks>
    /// Bits 0-1 are the glasses audio-channel setting, bit 2 is opaque right lens, and
    /// bit 3 is opaque left lens, matching Portfolio's <c>GlassesDriver</c>.
    /// </remarks>
    public byte GlassesOutput
    {
        get
        {
            if (!_glassesEnabled)
            {
                return 0;
            }

            int bitOffset = SplitterOutputBitOffset
                + (_splitterEnabled ? SplitterOutputBits : 0)
                + (_mouseEnabled ? 2 : 0);
            return (byte)ReadOutputBits(bitOffset, 4);
        }
    }

    /// <summary>Gets the stereo-glasses two-bit audio-channel setting.</summary>
    public byte GlassesAudioChannels => (byte)(GlassesOutput & 0x03);

    /// <summary>Gets a value indicating whether the stereo-glasses output marks the right lens opaque.</summary>
    public bool GlassesRightOpaque => (GlassesOutput & 0x04) != 0;

    /// <summary>Gets a value indicating whether the stereo-glasses output marks the left lens opaque.</summary>
    public bool GlassesLeftOpaque => (GlassesOutput & 0x08) != 0;

    /// <summary>
    /// Gets the eight-bit light-gun output decoded from the most recent captured output
    /// buffer when <see cref="LightGunEnabled"/> is set.
    /// </summary>
    public byte LightGunOutput
    {
        get
        {
            if (!_lightGunEnabled)
            {
                return 0;
            }

            int bitOffset = SplitterOutputBitOffset
                + (_splitterEnabled ? SplitterOutputBits : 0)
                + (_mouseEnabled ? 2 : 0)
                + (_glassesEnabled ? 4 : 0)
                + (_analogStickEnabled ? 2 : 0)
                + (_steeringWheelEnabled ? 2 : 0);
            return (byte)ReadOutputBits(bitOffset, 8);
        }
    }

    /// <summary>
    /// Gets the 16-bit keyboard output word decoded from the most recent captured output
    /// buffer when <see cref="KeyboardEnabled"/> is set.
    /// </summary>
    public ushort KeyboardOutput
    {
        get
        {
            if (!_keyboardEnabled)
            {
                return 0;
            }

            int bitOffset = SplitterOutputBitOffset
                + (_splitterEnabled ? SplitterOutputBits : 0)
                + (_mouseEnabled ? 2 : 0)
                + (_glassesEnabled ? 4 : 0)
                + (_analogStickEnabled ? 2 : 0)
                + (_steeringWheelEnabled ? 2 : 0)
                + (_lightGunEnabled ? 8 : 0);
            return (ushort)ReadOutputBits(bitOffset, KeyboardOutputBits);
        }
    }

    /// <summary>Gets the PS/2 command byte from the keyboard output word.</summary>
    public byte KeyboardLedCommand => (byte)(KeyboardOutput >> 8);

    /// <summary>Gets the LED mask when the keyboard output carries the PS/2 set-LEDs command (0xED).</summary>
    public byte KeyboardLeds => KeyboardLedCommand == KeyboardSetLedsCommand
        ? (byte)(KeyboardOutput & 0xFFu)
        : (byte)0;

    /// <summary>
    /// Queues one PS/2 Scan Code Set 2 byte for the next keyboard pod transfer.
    /// </summary>
    /// <param name="scancode">Nonzero PS/2 scancode byte (make, release, or prefix).</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="scancode"/> is zero.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the keyboard byte queue is full.</exception>
    public void EnqueueKeyboardScancode(byte scancode)
    {
        if (scancode == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scancode), scancode, "PS/2 scancode bytes are nonzero; zero means no key in flight.");
        }

        if (_keyboardScancodes.Count >= MaxQueuedKeyboardScancodes)
        {
            throw new InvalidOperationException("M2 keyboard scancode queue is full.");
        }

        _keyboardScancodes.Enqueue(scancode);
    }

    /// <summary>Gets a pad's two-bit audio channel setting.</summary>
    /// <param name="padNumber">One-based pad number from 1 to 4.</param>
    /// <returns>The pad audio channel setting.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="padNumber"/> is outside 1-4.</exception>
    public byte GetPadAudioChannels(int padNumber)
    {
        if (padNumber is < 1 or > MaxPadCount)
        {
            throw new ArgumentOutOfRangeException(nameof(padNumber), padNumber, "M2 control-port pad number must be between 1 and 4.");
        }

        return _padAudioChannels[padNumber - 1];
    }

    /// <summary>Resets the control-port registers and cancels any pending DMA timer.</summary>
    public void Reset()
    {
        _intStatus = 0;
        _intEnable = 0;
        _config1 = 0;
        _config2 = 0;
        _startLine = 0;
        _inputAddress = 0;
        _outputAddress = 0;
        _control = 0;
        _transferCount = 0;
        _running = false;
        _interruptLine = false;
        _readCount = 0;
        _dmaTransferCount = 0;
        _outputCapture = [];
        _outputLength = 0;
        _keyboardScancodes.Clear();
        _keyboardCurrentScancode = 0;
        _keyboardRepeatPending = false;
        _keyboardPendingScancode = 0;
        Array.Fill(_padAudioChannels, AudioChannelsStereo);
        _dmaTimer.Cancel();
        UpdateInterrupt();
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(ReadRegister(offset), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegister(offset);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegister(offset) << 32) | ReadRegister(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertByte(ReadRegister(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        WriteRegister(offset, M2RegisterLane.InsertUInt16(ReadRegister(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteRegister(offset, value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteRegister(offset, (uint)(value >> 32));
        WriteRegister(offset + 4, (uint)value);
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteUInt32(_intStatus);
        writer.WriteUInt32(_intEnable);
        writer.WriteUInt32(_config1);
        writer.WriteUInt32(_config2);
        writer.WriteUInt32(_startLine);
        writer.WriteUInt32(_inputAddress);
        writer.WriteUInt32(_outputAddress);
        writer.WriteUInt32(_control);
        writer.WriteUInt32(_transferCount);
        writer.WriteBoolean(_running);
        writer.WriteUInt64(_readCount);
        writer.WriteUInt64(_dmaTransferCount);
        writer.WriteInt32(_padCount);
        writer.WriteInt32(_outputLength);
        writer.WriteBytes(_outputCapture.AsSpan(0, _outputLength));
        for (int i = 0; i < MaxPadCount; i++)
        {
            writer.WriteByte(_padAudioChannels[i]);
        }

        writer.WriteBoolean(_mouseEnabled);
        writer.WriteBoolean(_glassesEnabled);
        writer.WriteBoolean(_analogStickEnabled);
        writer.WriteBoolean(_steeringWheelEnabled);
        writer.WriteBoolean(_lightGunEnabled);
        writer.WriteBoolean(_keyboardEnabled);
        writer.WriteBoolean(_splitterEnabled);
        writer.WriteByte(_keyboardCurrentScancode);
        writer.WriteBoolean(_keyboardRepeatPending);
        writer.WriteByte(_keyboardPendingScancode);
        writer.WriteInt32(_keyboardScancodes.Count);
        foreach (byte scancode in _keyboardScancodes)
        {
            writer.WriteByte(scancode);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _intStatus = reader.ReadUInt32();
        _intEnable = reader.ReadUInt32();
        _config1 = reader.ReadUInt32();
        _config2 = reader.ReadUInt32();
        _startLine = reader.ReadUInt32();
        _inputAddress = reader.ReadUInt32();
        _outputAddress = reader.ReadUInt32();
        _control = reader.ReadUInt32();
        _transferCount = reader.ReadUInt32();
        _running = reader.ReadBoolean();
        _readCount = reader.ReadUInt64();
        _dmaTransferCount = reader.ReadUInt64();
        int padCount = reader.ReadInt32();
        if (padCount is < 1 or > MaxPadCount)
        {
            throw new InvalidOperationException("M2 control-port pad count is out of range.");
        }

        int outputLength = reader.ReadInt32();
        if (outputLength < 0 || outputLength > (int)MaxTransferBytes)
        {
            throw new InvalidOperationException("M2 control-port output capture length is out of range.");
        }

        _padCount = padCount;
        _outputCapture = new byte[outputLength];
        reader.ReadBytes(_outputCapture);
        _outputLength = outputLength;
        for (int i = 0; i < MaxPadCount; i++)
        {
            byte channels = reader.ReadByte();
            if (channels > AudioChannelsStereo)
            {
                throw new InvalidOperationException("M2 control-port pad audio channel setting is out of range.");
            }

            _padAudioChannels[i] = channels;
        }

        _mouseEnabled = reader.ReadBoolean();
        _glassesEnabled = reader.ReadBoolean();
        _analogStickEnabled = reader.ReadBoolean();
        _steeringWheelEnabled = reader.ReadBoolean();
        _lightGunEnabled = reader.ReadBoolean();
        _keyboardEnabled = reader.ReadBoolean();
        _splitterEnabled = reader.ReadBoolean();
        _keyboardCurrentScancode = reader.ReadByte();
        _keyboardRepeatPending = reader.ReadBoolean();
        _keyboardPendingScancode = reader.ReadByte();
        int queuedScancodes = reader.ReadInt32();
        if (queuedScancodes < 0 || queuedScancodes > MaxQueuedKeyboardScancodes)
        {
            throw new InvalidOperationException("M2 control-port keyboard scancode queue length is out of range.");
        }

        _keyboardScancodes.Clear();
        for (int i = 0; i < queuedScancodes; i++)
        {
            byte scancode = reader.ReadByte();
            if (scancode == 0)
            {
                throw new InvalidOperationException("M2 control-port keyboard scancode queue contains a zero byte.");
            }

            _keyboardScancodes.Enqueue(scancode);
        }

        _interruptLine = false;
        UpdateInterrupt();
    }

    private uint ReadRegister(uint offset)
    {
        _readCount++;
        uint byteOffset = offset & ~3u;
        return byteOffset switch
        {
            RegCpIs => _intStatus & StatusMask,
            RegCpIe => _intEnable,
            RegCpCfg1 => _config1,
            RegCpCfg2 => _config2,
            RegCpSt => _startLine,
            RegCpIa => _inputAddress,
            RegCpOa => _outputAddress,
            RegCpCt => _control | (_running ? ControlEnable : 0),
            _ => 0u,
        };
    }

    private void WriteRegister(uint offset, uint data)
    {
        switch (offset & ~3u)
        {
            case RegCpIs:
                // Portfolio's controlport driver clears latched status by
                // writing zero, so any write clears the status latch.
                _intStatus = 0;
                UpdateInterrupt();
                break;
            case RegCpIe:
                _intEnable = data & StatusMask;
                UpdateInterrupt();
                break;
            case RegCpCfg1:
                _config1 = data;
                break;
            case RegCpCfg2:
                _config2 = data;
                break;
            case RegCpSt:
                _startLine = data;
                break;
            case RegCpIa:
                _inputAddress = data;
                break;
            case RegCpOa:
                _outputAddress = data;
                break;
            case RegCpCt:
                WriteControl(data);
                break;
        }
    }

    private void WriteControl(uint data)
    {
        _dmaTimer.Cancel();
        _running = false;
        uint count = data & ControlCountMask;
        _control = count;
        if ((data & ControlEnable) == 0)
        {
            return;
        }

        int bytes = (int)Math.Min(count, MaxTransferBytes);
        if (bytes == 0)
        {
            return;
        }

        _transferCount = (uint)bytes;
        _running = true;
        _dmaTimer.Schedule(ComputeTransferDelay(bytes));
    }

    private ulong ComputeTransferDelay(int byteCount)
    {
        ulong now = _scheduler.Time;
        int startLine = (int)(_startLine & 0x1FFu);
        ulong startTick = FindNextStartTick(now, startLine);
        ulong duration = TicksForLines((ulong)byteCount);
        ulong delay = checked((startTick - now) + duration);
        return delay == 0 ? 1 : delay;
    }

    private ulong FindNextStartTick(ulong now, int startLine)
    {
        ulong frame = _timing.FrameAt(now);
        ulong frameStart = _timing.FrameStartTick(frame);
        int origin = (_timing.VisibleY + _timing.VisibleHeight) % _timing.Height;
        int screenPos = _timing.VposFromFrameStart(now, frameStart);
        int currentLine = (screenPos - origin + _timing.Height) % _timing.Height;
        int searchLines = _timing.Height * 2;
        for (int offset = 1; offset <= searchLines; offset++)
        {
            int absoluteLine = currentLine + offset;
            ulong candidateFrame = frame + (ulong)(absoluteLine / _timing.Height);
            int line = absoluteLine % _timing.Height;
            if (VlocVCountAtLine(line) != startLine)
            {
                continue;
            }

            ulong candidate = LineStartTick(candidateFrame, line);
            if (candidate > now)
            {
                return candidate;
            }
        }

        return checked(now + TicksForLines(1));
    }

    private ulong LineStartTick(ulong frame, int lineIndex)
    {
        return checked(_timing.FrameStartTick(frame) + TicksForLines((ulong)lineIndex));
    }

    private int VlocVCountAtLine(int lineIndex)
    {
        int total = _timing.VisibleY + _timing.VisibleHeight;
        int screenPos = ((_timing.VisibleY + _timing.VisibleHeight) + lineIndex) % _timing.Height;
        return (((screenPos + _timing.VisibleY) % total) + 1);
    }

    private ulong TicksForLines(ulong lines)
    {
        if (lines == 0)
        {
            return 0;
        }

        UInt128 numerator = (UInt128)lines * _timing.FrameNumerator;
        UInt128 denominator = (UInt128)_timing.FrameDenominator * (ulong)_timing.Height;
        return (ulong)((numerator + denominator - 1) / denominator);
    }

    private void OnDmaTimer(ulong param)
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        CaptureOutputBuffer();
        WriteInputBuffer();
        _dmaTransferCount++;
        _intStatus |= StatusDmaComplete;
        UpdateInterrupt();
    }

    private void CaptureOutputBuffer()
    {
        _outputLength = 0;
        uint ramBase = M2Constants.MainRamBaseAddress;
        if (_outputAddress < ramBase)
        {
            return;
        }

        uint startOffset = _outputAddress - ramBase;
        uint ramSize = (uint)_ram.Size;
        if (startOffset >= ramSize)
        {
            return;
        }

        int available = (int)Math.Min(_transferCount, ramSize - startOffset);
        if (available <= 0)
        {
            return;
        }

        if (_outputCapture.Length < available)
        {
            _outputCapture = new byte[available];
        }

        _ram.Span.Slice((int)startOffset, available).CopyTo(_outputCapture);
        _outputLength = available;
        if (available >= _padCount)
        {
            for (int i = 0; i < _padCount; i++)
            {
                _padAudioChannels[i] = (byte)((_outputCapture[available - 1 - i] >> 6) & 0x03);
            }
        }
    }

    private void WriteInputBuffer()
    {
        uint ramBase = M2Constants.MainRamBaseAddress;
        if (_inputAddress < ramBase)
        {
            return;
        }

        uint startOffset = _inputAddress - ramBase;
        uint ramSize = (uint)_ram.Size;
        if (startOffset >= ramSize)
        {
            return;
        }

        int available = (int)Math.Min(_transferCount, ramSize - startOffset);
        M2InputState state = InputProvider?.Invoke() ?? default;
        int padStreamBytes = _padCount * M2PadStreamBytes;
        int splitterOffset = padStreamBytes;
        int mouseOffset = splitterOffset + (_splitterEnabled ? SplitterStreamBytes : 0);
        int glassesOffset = mouseOffset + (_mouseEnabled ? MouseStreamBytes : 0);
        int analogStickOffset = glassesOffset + (_glassesEnabled ? 1 : 0);
        int steeringWheelOffset = analogStickOffset + (_analogStickEnabled ? StickStreamBytes : 0);
        int lightGunOffset = steeringWheelOffset + (_steeringWheelEnabled ? StickStreamBytes : 0);
        int keyboardOffset = lightGunOffset + (_lightGunEnabled ? LightGunStreamBytes : 0);
        byte keyboardScancode = 0;
        if (_keyboardEnabled && available > keyboardOffset + 1)
        {
            keyboardScancode = NextKeyboardScancode();
        }

        uint splitterReadback = _splitterEnabled ? SplitterReadback : 0u;
        for (int i = 0; i < available; i++)
        {
            byte value;
            if (i < padStreamBytes)
            {
                int padIndex = i / M2PadStreamBytes;
                int byteIndex = i % M2PadStreamBytes;
                M2PlayerInput player = padIndex switch
                {
                    0 => state.Player1,
                    1 => state.Player2,
                    2 => state.Player3,
                    _ => state.Player4,
                };
                bool start = (state.StartMask & (1 << padIndex)) != 0;
                value = PadByte(byteIndex, player, start);
            }
            else if (_splitterEnabled && i < splitterOffset + SplitterStreamBytes)
            {
                value = SplitterByte(i - splitterOffset, splitterReadback);
            }
            else if (_mouseEnabled && i < mouseOffset + MouseStreamBytes)
            {
                value = MouseByte(i - mouseOffset, state.Mouse);
            }
            else if (_glassesEnabled && i == glassesOffset)
            {
                value = GlassesId;
            }
            else if (_analogStickEnabled && i < analogStickOffset + StickStreamBytes)
            {
                value = StickByte(i - analogStickOffset, AnalogStickId, state.AnalogStick);
            }
            else if (_steeringWheelEnabled && i < steeringWheelOffset + StickStreamBytes)
            {
                value = StickByte(i - steeringWheelOffset, SteeringWheelId, state.SteeringWheel);
            }
            else if (_lightGunEnabled && i < lightGunOffset + LightGunStreamBytes)
            {
                value = LightGunByte(i - lightGunOffset, state.LightGun);
            }
            else if (_keyboardEnabled && i < keyboardOffset + KeyboardStreamBytes)
            {
                value = KeyboardByte(i - keyboardOffset, keyboardScancode);
            }
            else
            {
                value = ChainEnd;
            }

            _ram.WriteByte(startOffset + (uint)i, value);
        }

        DmaWriteObserver?.Invoke(_inputAddress, available);
    }

    private int SplitterOutputBitOffset => _padCount * 8;

    private static byte SplitterByte(int index, uint readback)
    {
        return index switch
        {
            0 => SplitterId,
            1 => (byte)((readback >> 16) & 0xFFu),
            2 => (byte)((readback >> 8) & 0xFFu),
            _ => (byte)(readback & 0xFFu),
        };
    }

    private uint ReadOutputBits(int bitOffset, int bitCount)
    {
        int totalBits = _outputLength * 8;
        if (bitOffset < 0 || bitCount <= 0 || bitCount > 32 || bitOffset > totalBits - bitCount)
        {
            return 0u;
        }

        uint value = 0u;
        for (int i = 0; i < bitCount; i++)
        {
            int bit = bitOffset + i;
            byte packed = _outputCapture[_outputLength - 1 - (bit / 8)];
            if (((packed >> (bit % 8)) & 1) != 0)
            {
                value |= 1u << i;
            }
        }

        return value;
    }

    private static byte StickByte(int index, byte deviceId, M2StickInput input)
    {
        int x = Math.Clamp((int)input.X, 0, 0x3FF);
        int y = Math.Clamp((int)input.Y, 0, 0x3FF);
        int z = Math.Clamp((int)input.Z, 0, 0x3FF);
        uint buttons = input.Buttons;
        return index switch
        {
            0 => deviceId,
            1 => ExtendedStickHeader,
            2 => ExtendedStickPayloadBytes,
            3 => (byte)(x >> 2),
            4 => (byte)(((x & 0x03) << 6) | ((y >> 4) & 0x3F)),
            5 => (byte)(((y & 0x0F) << 4) | ((z >> 6) & 0x0F)),
            6 => (byte)(((z & 0x3F) << 2) | (int)((buttons >> 18) & 0x03)),
            7 => (byte)((buttons >> 24) & 0xFF),
            _ => (byte)((buttons >> 16) & 0xF0),
        };
    }

    private static byte LightGunByte(int index, M2LightGunInput input)
    {
        uint counter = input.Counter & 0x000F_FFFFu;
        uint buttons = input.Buttons & 0xF800_0000u;
        uint linePulseCount = input.LinePulseCount & 0x1Fu;
        return index switch
        {
            0 => LightGunId,
            1 => (byte)((buttons >> 24) | ((counter >> 19) & 0x01u)),
            2 => (byte)((counter >> 11) & 0xFFu),
            3 => (byte)((counter >> 3) & 0xFFu),
            _ => (byte)(((counter & 0x07u) << 5) | linePulseCount),
        };
    }

    private static byte KeyboardByte(int index, byte scancode)
    {
        return index switch
        {
            0 => KeyboardId,
            1 => scancode,
            _ => 0,
        };
    }

    private byte NextKeyboardScancode()
    {
        if (_keyboardRepeatPending)
        {
            _keyboardRepeatPending = false;
            _keyboardCurrentScancode = _keyboardPendingScancode;
            return _keyboardCurrentScancode;
        }

        while (_keyboardScancodes.Count > 0)
        {
            byte scancode = _keyboardScancodes.Dequeue();
            if (scancode == _keyboardCurrentScancode)
            {
                if (scancode == 0)
                {
                    continue;
                }

                _keyboardPendingScancode = scancode;
                _keyboardRepeatPending = true;
                _keyboardCurrentScancode = 0;
                return 0;
            }

            _keyboardCurrentScancode = scancode;
            return scancode;
        }

        return _keyboardCurrentScancode;
    }

    private static byte MouseByte(int index, M2MouseInput mouse)
    {
        int deltaX = Math.Clamp((int)mouse.DeltaX, -512, 511) & 0x3FF;
        int deltaY = Math.Clamp((int)mouse.DeltaY, -512, 511) & 0x3FF;
        return index switch
        {
            0 => MouseId,
            1 => (byte)((mouse.Buttons & 0xF0) | ((deltaY >> 6) & 0x0F)),
            2 => (byte)(((deltaY & 0x3F) << 2) | ((deltaX >> 8) & 0x03)),
            _ => (byte)(deltaX & 0xFF),
        };
    }

    private static byte PadByte(int index, M2PlayerInput player, bool start)
    {
        bool down = player.StickY > 0;
        bool up = player.StickY < 0;
        bool right = player.StickX > 0;
        bool left = player.StickX < 0;
        bool a = (player.Buttons & 0x0001) != 0;
        bool b = (player.Buttons & 0x0002) != 0;
        bool c = (player.Buttons & 0x0004) != 0;
        bool d = (player.Buttons & 0x0008) != 0;
        bool e = (player.Buttons & 0x0010) != 0;
        bool f = (player.Buttons & 0x0020) != 0;
        bool trigger = (player.Buttons & 0x0040) != 0;
        bool rightShift = (player.Buttons & 0x0080) != 0;
        bool leftShift = (player.Buttons & 0x0100) != 0;
        return index switch
        {
            0 => (byte)(M2PadId
                | (down ? 0x10 : 0)
                | (up ? 0x08 : 0)
                | (right ? 0x04 : 0)
                | (left ? 0x02 : 0)
                | (a ? 0x01 : 0)),
            1 => (byte)((b ? 0x80 : 0)
                | (c ? 0x40 : 0)
                | (d ? 0x20 : 0)
                | (e ? 0x10 : 0)
                | (f ? 0x08 : 0)
                | (start ? 0x04 : 0)
                | (trigger ? 0x02 : 0)
                | (rightShift ? 0x01 : 0)),
            2 => (byte)((leftShift ? 0x80 : 0) | AudioControllerFlag),
            3 => ArrowToAnalog(player.StickX),
            4 => ArrowToAnalog(player.StickY),
            5 => (byte)((rightShift ? 0xF0 : 0) | (leftShift ? 0x0F : 0)),
            6 => AnalogCenter,
            _ => 0,
        };
    }

    private static byte ArrowToAnalog(sbyte value)
    {
        return unchecked((byte)(value + 128));
    }

    private void UpdateInterrupt()
    {
        bool asserted = (_intStatus & _intEnable & StatusMask) != 0;
        if (asserted == _interruptLine)
        {
            return;
        }

        _interruptLine = asserted;
        InterruptHandler?.Invoke(asserted);
    }
}
