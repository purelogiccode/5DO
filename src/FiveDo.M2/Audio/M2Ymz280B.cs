using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Yamaha YMZ280B 8-channel PCM/ADPCM synthesizer at physical address <c>0x3e800000</c>.
/// </summary>
/// <remarks>
/// Ported from MAME's BSD-3-Clause <c>ymz280b_device</c>. The chip runs a 16.9344 MHz
/// crystal and produces a two-channel float stream at 88,200 Hz internally. M2 boards
/// route the stereo output at 0.5 gain per channel into the speaker mix. The PPC 64-bit
/// bus lane mask (<c>0xff00ff0000000000</c>) makes only byte offsets 0 and 2 in each
/// 8-byte block active: offset 0 selects the register and offset 2 writes its data, so
/// the game's 16-bit stores at <c>0x3e800000</c> and <c>0x3e800002</c> carry the
/// register index and data byte in their high bytes; the inactive low bytes are ignored.
/// </remarks>
public sealed class M2Ymz280B : IM2BusDevice, IM2Stateful
{
    private const int VoiceCount = 8;
    private const int FracBits = 9;
    private const int FracOne = 1 << FracBits;
    private const int MaxSampleChunk = 10_000;
    private const double MixMax = 32768.0 * 256.0;

    private static readonly int[] IndexScale = [0x0E6, 0x0E6, 0x0E6, 0x0E6, 0x133, 0x199, 0x200, 0x266];
    private static readonly int[] DiffLookup = CreateDiffLookup();

    private readonly byte[] _rom;
    private readonly Voice[] _voices = new Voice[VoiceCount];
    private readonly short[] _scratch = new short[MaxSampleChunk];

    private byte _currentRegister;
    private byte _statusRegister;
    private byte _irqState;
    private byte _irqMask;
    private byte _irqEnable;
    private byte _keyonEnable;
    private byte _extMemEnable;
    private byte _extReadLatch;
    private uint _extMemAddressHi;
    private uint _extMemAddressMid;
    private uint _extMemAddress;
    private bool _deferStreamSideEffects;

    /// <summary>Initializes a new instance of the <see cref="M2Ymz280B"/> class.</summary>
    /// <param name="rom">Sample ROM contents (up to 16 MB); an empty span reads as 0xFF.</param>
    /// <exception cref="ArgumentException">Thrown when the ROM is larger than 16 MB.</exception>
    public M2Ymz280B(ReadOnlySpan<byte> rom)
    {
        if (rom.Length > 0x0100_0000)
        {
            throw new ArgumentException("YMZ280B sample ROM cannot exceed 16 MB.", nameof(rom));
        }

        _rom = rom.ToArray();
        for (int i = 0; i < VoiceCount; i++)
        {
            _voices[i] = new Voice();
        }

        Reset();
    }

    /// <summary>Gets or sets the callback invoked when the YMZ280B interrupt line changes.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<bool>? IrqHandler { get; set; }

    internal Action? BeforeDataWrite { get; set; }

    internal Action? AfterDataWrite { get; set; }

    internal Action? BeforeStatusRead { get; set; }

    internal Action? AfterStatusRead { get; set; }

    /// <summary>Resets all YMZ280B registers and voice state.</summary>
    public void Reset()
    {
        for (int i = 0xFF; i >= 0; i--)
        {
            _currentRegister = unchecked((byte)i);
            WriteToRegister(0);
        }

        _currentRegister = 0;
        _statusRegister = 0;
        _extMemAddress = 0;
        for (int i = 0; i < VoiceCount; i++)
        {
            Voice voice = _voices[i];
            voice.CurrSample = 0;
            voice.LastSample = 0;
            voice.OutputPos = FracOne;
            voice.Playing = 0;
        }
    }

    /// <summary>Generates interleaved stereo float samples at the 88,200 Hz internal rate.</summary>
    /// <param name="stereo">
    /// Destination buffer; length must be even. Existing contents are replaced with a fresh
    /// stereo mix at normalized [-1, 1] full-scale.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="stereo"/> has an odd length.</exception>
    public void GenerateSamples(Span<float> stereo)
    {
        if ((stereo.Length & 1) != 0)
        {
            throw new ArgumentException("YMZ280B stereo buffer must contain an even number of samples.", nameof(stereo));
        }

        stereo.Clear();
        int totalFrames = stereo.Length / 2;
        int frameOffset = 0;
        while (totalFrames > 0)
        {
            int frames = Math.Min(totalFrames, MaxSampleChunk);
            Span<float> chunk = stereo.Slice(frameOffset * 2, frames * 2);
            for (int v = 0; v < VoiceCount; v++)
            {
                RenderVoice(v, chunk, frames);
            }

            frameOffset += frames;
            totalFrames -= frames;
        }
    }

    /// <summary>Generates source samples with IRQ line updates deferred until the caller commits them.</summary>
    /// <param name="stereo">Interleaved stereo destination buffer.</param>
    internal void GenerateSamplesDeferred(Span<float> stereo)
    {
        _deferStreamSideEffects = true;
        try
        {
            GenerateSamples(stereo);
        }
        finally
        {
            _deferStreamSideEffects = false;
        }
    }

    /// <summary>Applies any IRQ line change produced by deferred sample generation.</summary>
    internal void RefreshIrqState()
    {
        UpdateIrqState();
    }

    /// <summary>Captures the stream-mutated device state for speculative chunk rollback.</summary>
    /// <returns>Serialized runtime state bytes.</returns>
    internal byte[] SaveStreamRuntime()
    {
        var writer = new StateWriter();
        writer.WriteByte(_statusRegister);
        writer.WriteByte(_irqState);
        for (int i = 0; i < VoiceCount; i++)
        {
            SaveVoice(writer, _voices[i]);
        }

        return writer.ToArray();
    }

    /// <summary>Restores stream-mutated device state captured by <see cref="SaveStreamRuntime"/>.</summary>
    /// <param name="state">Serialized runtime state bytes.</param>
    internal void LoadStreamRuntime(ReadOnlySpan<byte> state)
    {
        var reader = new StateReader(state.ToArray());
        _statusRegister = reader.ReadByte();
        _irqState = reader.ReadByte();
        for (int i = 0; i < VoiceCount; i++)
        {
            LoadVoice(reader, _voices[i]);
        }
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return ReadLaneByte(offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return (ushort)((ReadLaneByte(offset) << 8) | ReadLaneByte(offset + 1));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ((uint)ReadLaneByte(offset) << 24)
            | ((uint)ReadLaneByte(offset + 1) << 16)
            | ((uint)ReadLaneByte(offset + 2) << 8)
            | ReadLaneByte(offset + 3);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadUInt32(offset) << 32) | ReadUInt32(offset + 4);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        WriteLaneByte(offset, value);
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        WriteLaneByte(offset, (byte)(value >> 8));
        WriteLaneByte(offset + 1, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteLaneByte(offset, (byte)(value >> 24));
        WriteLaneByte(offset + 1, (byte)(value >> 16));
        WriteLaneByte(offset + 2, (byte)(value >> 8));
        WriteLaneByte(offset + 3, (byte)value);
    }

    /// <inheritdoc />
    public void WriteUInt64(uint offset, ulong value)
    {
        WriteLaneByte(offset, (byte)(value >> 56));
        WriteLaneByte(offset + 1, (byte)(value >> 48));
        WriteLaneByte(offset + 2, (byte)(value >> 40));
        WriteLaneByte(offset + 3, (byte)(value >> 32));
        WriteLaneByte(offset + 4, (byte)(value >> 24));
        WriteLaneByte(offset + 5, (byte)(value >> 16));
        WriteLaneByte(offset + 6, (byte)(value >> 8));
        WriteLaneByte(offset + 7, (byte)value);
    }

    private byte ReadLaneByte(uint offset)
    {
        return (offset & 7) switch
        {
            0 => Read(statusPort: false),
            2 => Read(statusPort: true),
            _ => 0,
        };
    }

    private void WriteLaneByte(uint offset, byte value)
    {
        switch (offset & 7)
        {
            case 0:
                Write(dataPort: false, value);
                break;
            case 2:
                Write(dataPort: true, value);
                break;
        }
    }

    /// <inheritdoc />
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(_currentRegister);
        writer.WriteByte(_statusRegister);
        writer.WriteByte(_irqState);
        writer.WriteByte(_irqMask);
        writer.WriteByte(_irqEnable);
        writer.WriteByte(_keyonEnable);
        writer.WriteByte(_extMemEnable);
        writer.WriteByte(_extReadLatch);
        writer.WriteUInt32(_extMemAddressHi);
        writer.WriteUInt32(_extMemAddressMid);
        writer.WriteUInt32(_extMemAddress);
        for (int i = 0; i < VoiceCount; i++)
        {
            SaveVoice(writer, _voices[i]);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _currentRegister = reader.ReadByte();
        _statusRegister = reader.ReadByte();
        _irqState = reader.ReadByte();
        _irqMask = reader.ReadByte();
        _irqEnable = reader.ReadByte();
        _keyonEnable = reader.ReadByte();
        _extMemEnable = reader.ReadByte();
        _extReadLatch = reader.ReadByte();
        _extMemAddressHi = reader.ReadUInt32();
        _extMemAddressMid = reader.ReadUInt32();
        _extMemAddress = reader.ReadUInt32();
        for (int i = 0; i < VoiceCount; i++)
        {
            LoadVoice(reader, _voices[i]);
        }
    }

    private static int[] CreateDiffLookup()
    {
        int[] table = new int[16];
        for (int nib = 0; nib < 16; nib++)
        {
            int value = (nib & 7) * 2 + 1;
            table[nib] = (nib & 8) != 0 ? -value : value;
        }

        return table;
    }

    private static void SaveVoice(IStateWriter writer, Voice voice)
    {
        writer.WriteByte(voice.Playing);
        writer.WriteBoolean(voice.Ended);
        writer.WriteByte(voice.Keyon);
        writer.WriteByte(voice.Looping);
        writer.WriteByte(voice.Mode);
        writer.WriteUInt16(voice.Fnum);
        writer.WriteByte(voice.Level);
        writer.WriteByte(voice.Pan);
        writer.WriteUInt32(voice.Start);
        writer.WriteUInt32(voice.Stop);
        writer.WriteUInt32(voice.LoopStart);
        writer.WriteUInt32(voice.LoopEnd);
        writer.WriteUInt32(voice.Position);
        writer.WriteInt32(voice.Signal);
        writer.WriteInt32(voice.Step);
        writer.WriteInt32(voice.LoopSignal);
        writer.WriteInt32(voice.LoopStep);
        writer.WriteUInt32(voice.LoopCount);
        writer.WriteInt32(voice.OutputLeft);
        writer.WriteInt32(voice.OutputRight);
        writer.WriteInt32(voice.OutputStep);
        writer.WriteInt32(voice.OutputPos);
        writer.WriteUInt16(unchecked((ushort)voice.LastSample));
        writer.WriteUInt16(unchecked((ushort)voice.CurrSample));
        writer.WriteByte(voice.IrqSchedule);
    }

    private static void LoadVoice(IStateReader reader, Voice voice)
    {
        voice.Playing = reader.ReadByte();
        voice.Ended = reader.ReadBoolean();
        voice.Keyon = reader.ReadByte();
        voice.Looping = reader.ReadByte();
        voice.Mode = reader.ReadByte();
        voice.Fnum = reader.ReadUInt16();
        voice.Level = reader.ReadByte();
        voice.Pan = reader.ReadByte();
        voice.Start = reader.ReadUInt32();
        voice.Stop = reader.ReadUInt32();
        voice.LoopStart = reader.ReadUInt32();
        voice.LoopEnd = reader.ReadUInt32();
        voice.Position = reader.ReadUInt32();
        voice.Signal = reader.ReadInt32();
        voice.Step = reader.ReadInt32();
        voice.LoopSignal = reader.ReadInt32();
        voice.LoopStep = reader.ReadInt32();
        voice.LoopCount = reader.ReadUInt32();
        voice.OutputLeft = reader.ReadInt32();
        voice.OutputRight = reader.ReadInt32();
        voice.OutputStep = reader.ReadInt32();
        voice.OutputPos = reader.ReadInt32();
        voice.LastSample = unchecked((short)reader.ReadUInt16());
        voice.CurrSample = unchecked((short)reader.ReadUInt16());
        voice.IrqSchedule = reader.ReadByte();
    }

    private byte Read(bool statusPort)
    {
        if (!statusPort)
        {
            if (_extMemEnable == 0)
            {
                return 0xFF;
            }

            byte value = _extReadLatch;
            _extReadLatch = ReadRomByte(_extMemAddress);
            _extMemAddress = (_extMemAddress + 1) & 0x00FF_FFFF;
            return value;
        }

        BeforeStatusRead?.Invoke();
        byte result = _statusRegister;
        _statusRegister = 0;
        UpdateIrqState();
        AfterStatusRead?.Invoke();
        return result;
    }

    private void Write(bool dataPort, byte data)
    {
        if (!dataPort)
        {
            _currentRegister = data;
            return;
        }

        BeforeDataWrite?.Invoke();
        WriteToRegister(data);
        AfterDataWrite?.Invoke();
    }

    private void UpdateIrqState()
    {
        int irqBits = _statusRegister & _irqMask;
        if (_irqEnable == 0)
        {
            irqBits = 0;
        }

        if (irqBits != 0 && _irqState == 0)
        {
            _irqState = 1;
            IrqHandler?.Invoke(true);
        }
        else if (irqBits == 0 && _irqState != 0)
        {
            _irqState = 0;
            IrqHandler?.Invoke(false);
        }
    }

    private void UpdateStep(Voice voice)
    {
        int frequency = voice.Mode == 1 ? voice.Fnum & 0xFF : voice.Fnum & 0x1FF;
        voice.OutputStep = frequency + 1;
    }

    private void UpdateVolumes(Voice voice)
    {
        if (voice.Pan == 8)
        {
            voice.OutputLeft = voice.Level;
            voice.OutputRight = voice.Level;
        }
        else if (voice.Pan < 8)
        {
            voice.OutputLeft = voice.Level;
            voice.OutputRight = voice.Pan == 0 ? 0 : voice.Level * (voice.Pan - 1) / 7;
        }
        else
        {
            voice.OutputLeft = voice.Level * (15 - voice.Pan) / 7;
            voice.OutputRight = voice.Level;
        }
    }

    private void WriteToRegister(int data)
    {
        if (_currentRegister < 0x80)
        {
            Voice voice = _voices[(_currentRegister >> 2) & 7];
            switch (_currentRegister & 0xE3)
            {
                case 0x00:
                    voice.Fnum = (ushort)((voice.Fnum & 0x100) | (data & 0xFF));
                    UpdateStep(voice);
                    break;
                case 0x01:
                    voice.Fnum = (ushort)((voice.Fnum & 0xFF) | ((data & 0x01) << 8));
                    voice.Looping = (byte)((data & 0x10) >> 4);
                    if ((data & 0x60) == 0)
                    {
                        data &= 0x7F;
                    }
                    else
                    {
                        voice.Mode = (byte)((data & 0x60) >> 5);
                    }

                    if (voice.Keyon == 0 && (data & 0x80) != 0 && _keyonEnable != 0)
                    {
                        voice.Playing = 1;
                        voice.Position = voice.Start;
                        voice.Signal = 0;
                        voice.LoopSignal = 0;
                        voice.Step = 0x7F;
                        voice.LoopStep = 0x7F;
                        voice.LoopCount = 0;
                        voice.IrqSchedule = 0;
                    }
                    else if (voice.Keyon != 0 && (data & 0x80) == 0)
                    {
                        voice.Playing = 0;
                        voice.IrqSchedule = 0;
                    }

                    voice.Keyon = (byte)((data & 0x80) >> 7);
                    UpdateStep(voice);
                    break;
                case 0x02:
                    voice.Level = (byte)data;
                    UpdateVolumes(voice);
                    break;
                case 0x03:
                    voice.Pan = (byte)(data & 0x0F);
                    UpdateVolumes(voice);
                    break;
                case 0x20:
                    voice.Start = (voice.Start & (0x00FFFFu << 1)) | ((uint)data << 17);
                    break;
                case 0x21:
                    voice.LoopStart = (voice.LoopStart & (0x00FFFFu << 1)) | ((uint)data << 17);
                    break;
                case 0x22:
                    voice.LoopEnd = (voice.LoopEnd & (0x00FFFFu << 1)) | ((uint)data << 17);
                    break;
                case 0x23:
                    voice.Stop = (voice.Stop & (0x00FFFFu << 1)) | ((uint)data << 17);
                    break;
                case 0x40:
                    voice.Start = (voice.Start & (0xFF00FFu << 1)) | ((uint)data << 9);
                    break;
                case 0x41:
                    voice.LoopStart = (voice.LoopStart & (0xFF00FFu << 1)) | ((uint)data << 9);
                    break;
                case 0x42:
                    voice.LoopEnd = (voice.LoopEnd & (0xFF00FFu << 1)) | ((uint)data << 9);
                    break;
                case 0x43:
                    voice.Stop = (voice.Stop & (0xFF00FFu << 1)) | ((uint)data << 9);
                    break;
                case 0x60:
                    voice.Start = (voice.Start & (0xFFFF00u << 1)) | ((uint)data << 1);
                    break;
                case 0x61:
                    voice.LoopStart = (voice.LoopStart & (0xFFFF00u << 1)) | ((uint)data << 1);
                    break;
                case 0x62:
                    voice.LoopEnd = (voice.LoopEnd & (0xFFFF00u << 1)) | ((uint)data << 1);
                    break;
                case 0x63:
                    voice.Stop = (voice.Stop & (0xFFFF00u << 1)) | ((uint)data << 1);
                    break;
            }

            return;
        }

        switch (_currentRegister)
        {
            case 0x84:
                _extMemAddressHi = (uint)data << 16;
                break;
            case 0x85:
                _extMemAddressMid = (uint)data << 8;
                break;
            case 0x86:
                _extMemAddress = _extMemAddressHi | _extMemAddressMid | (uint)data;
                if (_extMemEnable != 0)
                {
                    _extReadLatch = ReadRomByte(_extMemAddress);
                }

                break;
            case 0x87:
                if (_extMemEnable != 0)
                {
                    WriteRomByte(_extMemAddress, (byte)data);
                    _extMemAddress = (_extMemAddress + 1) & 0x00FF_FFFF;
                }

                break;
            case 0xFE:
                _irqMask = (byte)data;
                UpdateIrqState();
                break;
            case 0xFF:
                _extMemEnable = (byte)((data & 0x40) >> 6);
                _irqEnable = (byte)((data & 0x10) >> 4);
                UpdateIrqState();
                if (_keyonEnable != 0 && (data & 0x80) == 0)
                {
                    for (int i = 0; i < VoiceCount; i++)
                    {
                        _voices[i].Playing = 0;
                        _voices[i].IrqSchedule = 0;
                    }
                }
                else if (_keyonEnable == 0 && (data & 0x80) != 0)
                {
                    for (int i = 0; i < VoiceCount; i++)
                    {
                        Voice voice = _voices[i];
                        if (voice.Keyon != 0 && voice.Looping != 0)
                        {
                            voice.Playing = 1;
                        }
                    }
                }

                _keyonEnable = (byte)((data & 0x80) >> 7);
                break;
        }
    }

    private void RenderVoice(int index, Span<float> buffer, int frames)
    {
        Voice voice = _voices[index];
        short prev = voice.LastSample;
        short curr = voice.CurrSample;
        int sampleIndex = 0;
        int remaining = frames;
        int leftVolume = voice.OutputLeft;
        int rightVolume = voice.OutputRight;

        if (voice.Playing == 0 && curr == 0 && prev == 0)
        {
            voice.OutputPos = FracOne;
            return;
        }

        while (remaining > 0 && voice.OutputPos < FracOne)
        {
            int interpolated = ((prev * (FracOne - voice.OutputPos)) + (curr * voice.OutputPos)) >> FracBits;
            AddInt(buffer, sampleIndex, 0, interpolated * leftVolume / 2);
            AddInt(buffer, sampleIndex, 1, interpolated * rightVolume / 2);
            sampleIndex++;
            voice.OutputPos += voice.OutputStep;
            remaining--;
        }

        if (voice.OutputPos >= FracOne)
        {
            voice.OutputPos -= FracOne;
        }
        else
        {
            return;
        }

        uint finalPos = unchecked((uint)(voice.OutputPos + remaining * voice.OutputStep));
        uint newSamples = (finalPos + FracOne) >> FracBits;
        if (newSamples > MaxSampleChunk)
        {
            newSamples = MaxSampleChunk;
        }

        uint samplesLeft;
        switch ((voice.Playing << 7) | voice.Mode)
        {
            case 0x81:
                samplesLeft = GenerateAdpcm(voice, (int)newSamples);
                break;
            case 0x82:
                samplesLeft = GeneratePcm8(voice, (int)newSamples);
                break;
            case 0x83:
                samplesLeft = GeneratePcm16(voice, (int)newSamples);
                break;
            default:
                samplesLeft = 0;
                Array.Clear(_scratch, 0, (int)newSamples);
                break;
        }

        if (samplesLeft != 0 || voice.Ended)
        {
            voice.Ended = false;
            int baseIndex = (int)(newSamples - samplesLeft);
            int tail = baseIndex == 0 ? curr : _scratch[baseIndex - 1];
            for (int i = 0; i < (int)samplesLeft; i++)
            {
                if (tail < 0)
                {
                    tail = -((-tail * 15) >> 4);
                }
                else if (tail > 0)
                {
                    tail = (tail * 15) >> 4;
                }

                _scratch[baseIndex + i] = unchecked((short)tail);
            }

            if (baseIndex != 0)
            {
                voice.Playing = 0;
                voice.IrqSchedule = 1;
                _statusRegister |= (byte)(1 << index);
                if (!_deferStreamSideEffects)
                {
                    UpdateIrqState();
                }

                voice.IrqSchedule = 0;
            }
        }

        prev = curr;
        curr = _scratch[0];
        int scratchIndex = 1;
        while (remaining > 0)
        {
            while (remaining > 0 && voice.OutputPos < FracOne)
            {
                int interpolated = ((prev * (FracOne - voice.OutputPos)) + (curr * voice.OutputPos)) >> FracBits;
                AddInt(buffer, sampleIndex, 0, interpolated * leftVolume / 2);
                AddInt(buffer, sampleIndex, 1, interpolated * rightVolume / 2);
                sampleIndex++;
                voice.OutputPos += voice.OutputStep;
                remaining--;
            }

            if (voice.OutputPos >= FracOne)
            {
                voice.OutputPos -= FracOne;
                prev = curr;
                curr = scratchIndex < _scratch.Length ? _scratch[scratchIndex++] : (short)0;
            }
        }

        voice.LastSample = prev;
        voice.CurrSample = curr;
    }

    private uint GenerateAdpcm(Voice voice, int samples)
    {
        uint position = voice.Position;
        int signal = voice.Signal;
        int step = voice.Step;
        int outputIndex = 0;

        if (voice.Looping == 0)
        {
            while (samples > 0)
            {
                int val = SampleByte(position / 2) >> (int)((~position & 1u) << 2);
                signal += step * DiffLookup[val & 15] / 8;
                signal = Math.Clamp(signal, -32768, 32767);
                step = (step * IndexScale[val & 7]) >> 8;
                if (step > 0x6000)
                {
                    step = 0x6000;
                }
                else if (step < 0x7F)
                {
                    step = 0x7F;
                }

                _scratch[outputIndex++] = unchecked((short)signal);
                samples--;
                position++;
                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }
        else
        {
            while (samples > 0)
            {
                int val = SampleByte(position / 2) >> (int)((~position & 1u) << 2);
                signal += step * DiffLookup[val & 15] / 8;
                signal = Math.Clamp(signal, -32768, 32767);
                step = (step * IndexScale[val & 7]) >> 8;
                if (step > 0x6000)
                {
                    step = 0x6000;
                }
                else if (step < 0x7F)
                {
                    step = 0x7F;
                }

                _scratch[outputIndex++] = unchecked((short)signal);
                samples--;
                position++;
                if (position == voice.LoopStart && voice.LoopCount == 0)
                {
                    voice.LoopSignal = signal;
                    voice.LoopStep = step;
                }

                if (position >= voice.LoopEnd && voice.Keyon != 0)
                {
                    position = voice.LoopStart;
                    signal = voice.LoopSignal;
                    step = voice.LoopStep;
                    voice.LoopCount++;
                }

                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }

        voice.Position = position;
        voice.Signal = signal;
        voice.Step = step;
        return (uint)samples;
    }

    private uint GeneratePcm8(Voice voice, int samples)
    {
        uint position = voice.Position;
        int outputIndex = 0;
        if (voice.Looping == 0)
        {
            while (samples > 0)
            {
                int val = SampleByte(position / 2);
                _scratch[outputIndex++] = unchecked((short)((sbyte)val * 256));
                samples--;
                position += 2;
                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }
        else
        {
            while (samples > 0)
            {
                int val = SampleByte(position / 2);
                _scratch[outputIndex++] = unchecked((short)((sbyte)val * 256));
                samples--;
                position += 2;
                if (position >= voice.LoopEnd && voice.Keyon != 0)
                {
                    position = voice.LoopStart;
                }

                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }

        voice.Position = position;
        return (uint)samples;
    }

    private uint GeneratePcm16(Voice voice, int samples)
    {
        uint position = voice.Position;
        int outputIndex = 0;
        if (voice.Looping == 0)
        {
            while (samples > 0)
            {
                int val = unchecked((short)((SampleByte(position / 2 + 1) << 8) + SampleByte(position / 2)));
                _scratch[outputIndex++] = (short)val;
                samples--;
                position += 4;
                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }
        else
        {
            while (samples > 0)
            {
                int val = unchecked((short)((SampleByte(position / 2 + 1) << 8) + SampleByte(position / 2)));
                _scratch[outputIndex++] = (short)val;
                samples--;
                position += 4;
                if (position >= voice.LoopEnd && voice.Keyon != 0)
                {
                    position = voice.LoopStart;
                }

                if (position >= voice.Stop)
                {
                    voice.Ended = true;
                    break;
                }
            }
        }

        voice.Position = position;
        return (uint)samples;
    }

    private byte SampleByte(uint offset)
    {
        return _extMemEnable != 0 ? ReadRomByte(offset) : (byte)0;
    }

    private byte ReadRomByte(uint offset)
    {
        if (_rom.Length == 0)
        {
            return 0xFF;
        }

        if ((_rom.Length & (_rom.Length - 1)) == 0)
        {
            return _rom[offset & (uint)(_rom.Length - 1)];
        }

        return offset < (uint)_rom.Length ? _rom[offset] : (byte)0xFF;
    }

    private void WriteRomByte(uint offset, byte value)
    {
        if (offset < (uint)_rom.Length)
        {
            _rom[offset] = value;
        }
    }

    private static void AddInt(Span<float> buffer, int frame, int channel, int sample)
    {
        int index = (frame * 2) + channel;
        buffer[index] += (float)(sample / MixMax);
    }

    private sealed class Voice
    {
        public byte Playing;
        public bool Ended;
        public byte Keyon;
        public byte Looping;
        public byte Mode;
        public ushort Fnum;
        public byte Level;
        public byte Pan;
        public uint Start;
        public uint Stop;
        public uint LoopStart;
        public uint LoopEnd;
        public uint Position;
        public int Signal;
        public int Step;
        public int LoopSignal;
        public int LoopStep;
        public uint LoopCount;
        public int OutputLeft;
        public int OutputRight;
        public int OutputStep;
        public int OutputPos;
        public short LastSample;
        public short CurrSample;
        public byte IrqSchedule;
    }
}
