using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2.Mpeg;

namespace FiveDo.M2;

/// <summary>
/// BDA MPEG unit at physical address <c>0x00080000</c>.
/// </summary>
/// <remarks>
/// Models the register file, video bitstream DMA/parser handshake, picture
/// buffer bookkeeping, MPEG-1 video decoding, output formatter and interrupt
/// behavior used by 3DO M2 titles. The guest driver parses sequence, GOP and
/// picture headers and supplies slice data; the unit scans slices, stops on the
/// terminating start code, consumes two read-ahead bytes (steppable through
/// <c>PARSERSTATUS0</c>), decodes the picture and formats it into main RAM.
/// </remarks>
public sealed class M2Mpeg : IM2BusDevice, IM2Stateful
{
    private const uint RegDeviceId = 0x00;
    private const uint RegConfig = 0x04;
    private const uint RegIntEnable = 0x08;
    private const uint RegIntStatus = 0x0c;
    private const uint RegVbsCurAddr = 0x10;
    private const uint RegVbsCurLen = 0x14;
    private const uint RegVbsNextAddr = 0x18;
    private const uint RegVbsNextLen = 0x1c;
    private const uint RegVbsConfig = 0x20;
    private const uint RegParserConfig = 0x24;
    private const uint RegParserStatus0 = 0x28;
    private const uint RegImageSize = 0x2c;
    private const uint RegFwdPredBuf = 0x30;
    private const uint RegOutDmaConfig = 0x34;
    private const uint RegFormatConfig = 0x38;
    private const uint RegFormatInput = 0x3c;
    private const uint RegFormatCrop = 0x40;
    private const uint RegFormatOutput = 0x44;
    private const uint RegUpperDither = 0x48;
    private const uint RegLowerDither = 0x4c;
    private const uint RegFormatSize = 0x50;
    private const uint RegRevPredBuf = 0x54;
    private const uint RegDriverType = 0x58;
    private const uint RegParserStatus1 = 0x5c;
    private const uint RegFormatAlphaFill = 0x60;
    private const uint RegIntraQuant = 0x200;
    private const uint RegNonIntraQuant = 0x240;

    private const uint ConfigParserEnable = 0x0000_0002;
    private const uint ConfigParserStep = 0x0000_0010;
    private const uint VbsConfigSnoopEnable = 0x0001_0000;

    private const uint StatusVideoBitstreamDma = 0x01;
    private const uint StatusEndOfPicture = 0x02;
    private const uint StatusBitstreamError = 0x04;
    private const uint StatusOutputDma = 0x08;
    private const uint StatusOutputFormatter = 0x10;
    private const uint StatusEverythingDone = 0x20;
    private const uint StatusStripBufferError = 0x40;
    private const uint StatusPictureDone = StatusEndOfPicture | StatusOutputFormatter | StatusEverythingDone;
    private const uint StatusAll = StatusVideoBitstreamDma
        | StatusEndOfPicture
        | StatusBitstreamError
        | StatusOutputDma
        | StatusOutputFormatter
        | StatusEverythingDone
        | StatusStripBufferError;

    private const uint Format16Bpp = 0x0010_0000;
    private const uint FormatCsc = 0x0000_1000;
    private const uint FormatRowChunksMask = 0x0000_01ff;

    private const uint ParserPictureTypeMask = 0x0000_0007;
    private const uint ParserForwardRSizeShift = 16;
    private const uint ParserForwardFullPel = 0x0010_0000;
    private const uint ParserBackwardRSizeShift = 24;
    private const uint ParserBackwardFullPel = 0x1000_0000;

    private const uint DeviceIdPass1 = 0x0001_0000;
    private const int ParseDelayTicks = 667;
    private const uint PictureKeyMask = 0x01ff_f000;

    private enum ParserState
    {
        Idle,
        Slices,
        Readahead,
        Done,
    }

    private readonly M2Memory _ram;
    private readonly M2Timer _parseTimer;
    private readonly M2Mpeg1VideoDecoder _decoder = new();
    private readonly List<byte> _pictureData = [];
    private readonly byte[] _intraQuant = new byte[64];
    private readonly byte[] _nonIntraQuant = new byte[64];
    private readonly byte[] _readahead = new byte[2];
    private readonly uint[] _dither = new uint[2];
    private readonly SortedDictionary<uint, M2Mpeg1Picture> _pictures = [];

    private uint _config;
    private uint _intEnable;
    private uint _intStatus;
    private uint _curAddr;
    private uint _curLen;
    private uint _nextAddr;
    private uint _nextLen;
    private uint _vbsConfig;
    private uint _parserConfig;
    private uint _imageSize;
    private uint _fwdPredBuf;
    private uint _revPredBuf;
    private uint _outDmaConfig;
    private uint _formatConfig;
    private uint _formatInput;
    private uint _formatCrop;
    private uint _formatOutput;
    private uint _formatSize;
    private uint _driverType;
    private uint _alphaFill;

    private ParserState _state;
    private uint _shift;
    private byte _lastStartCode;
    private int _raCount;
    private int _evalPos;
    private uint _consumed;
    private bool _interruptLine;
    private bool _vbdInterruptLine;

    /// <summary>Initializes a new instance of the <see cref="M2Mpeg"/> class.</summary>
    /// <param name="scheduler">Machine scheduler used for post-start parser delay.</param>
    /// <param name="ram">Shared main RAM backing bitstream reads and formatted writes.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public M2Mpeg(M2Scheduler scheduler, M2Memory ram)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        ArgumentNullException.ThrowIfNull(ram);
        _ram = ram;
        _parseTimer = scheduler.CreateTimer("mpeg-parse", OnParseTimer);
        Array.Fill(_intraQuant, (byte)16);
        Array.Fill(_nonIntraQuant, (byte)16);
    }

    /// <summary>Gets or sets the callback for the aggregate MPEG interrupt line (PowerBus line 26).</summary>
    public Action<bool>? InterruptHandler { get; set; }

    /// <summary>Gets or sets the callback for the video-bitstream-DMA interrupt line (PowerBus line 20).</summary>
    public Action<bool>? VideoBitstreamDmaInterruptHandler { get; set; }

    /// <summary>Gets or sets a callback invoked for formatted memory writes so CPU code caches can be invalidated.</summary>
    public Action<uint, int>? CodeWriteObserver { get; set; }

    /// <summary>Gets the number of writes accepted by the unit.</summary>
    public ulong WriteCount { get; private set; }

    /// <summary>Gets the number of pictures processed by the decoder/formatter.</summary>
    public ulong PictureCount { get; private set; }

    /// <summary>Gets the last decoder error message, or <see langword="null"/> when the last picture decoded cleanly.</summary>
    public string? LastDecodeError { get; private set; }

    /// <summary>Gets the current register value for diagnostics.</summary>
    public uint InterruptStatus => _intStatus;

    /// <summary>Gets the current register value for diagnostics.</summary>
    public uint InterruptEnable => _intEnable;

    /// <summary>Resets the MPEG unit to its power-on state.</summary>
    public void Reset()
    {
        _config = 0;
        _intEnable = 0;
        _intStatus = 0;
        _curAddr = 0;
        _curLen = 0;
        _nextAddr = 0;
        _nextLen = 0;
        _vbsConfig = 0;
        _parserConfig = 0;
        _imageSize = 0;
        _fwdPredBuf = 0;
        _revPredBuf = 0;
        _outDmaConfig = 0;
        _formatConfig = 0;
        _formatInput = 0;
        _formatCrop = 0;
        _formatOutput = 0;
        _formatSize = 0;
        _driverType = 0;
        _alphaFill = 0;
        _dither[0] = 0;
        _dither[1] = 0;
        Array.Fill(_intraQuant, (byte)16);
        Array.Fill(_nonIntraQuant, (byte)16);
        _state = ParserState.Idle;
        _shift = 0xffff_ffff;
        _lastStartCode = 0;
        _raCount = 0;
        _evalPos = 0;
        _consumed = 0;
        _readahead[0] = 0;
        _readahead[1] = 0;
        _pictureData.Clear();
        _pictures.Clear();
        _parseTimer.Cancel();
        WriteCount = 0;
        PictureCount = 0;
        LastDecodeError = null;
        UpdateInterrupts();
    }

    /// <inheritdoc />
    public byte ReadByte(uint offset)
    {
        return M2RegisterLane.ReadByte(ReadRegister(offset & ~3u), offset);
    }

    /// <inheritdoc />
    public ushort ReadUInt16(uint offset)
    {
        return M2RegisterLane.ReadUInt16(ReadRegister(offset & ~3u), offset);
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ReadRegister(offset & ~3u);
    }

    /// <inheritdoc />
    public ulong ReadUInt64(uint offset)
    {
        return ((ulong)ReadRegister(offset & ~3u) << 32) | ReadRegister((offset + 4) & ~3u);
    }

    /// <inheritdoc />
    public void WriteByte(uint offset, byte value)
    {
        uint aligned = offset & ~3u;
        if (aligned == RegIntStatus)
        {
            WriteRegister(aligned, (uint)value << (24 - (8 * (int)(offset & 3))));
            return;
        }

        WriteRegister(aligned, M2RegisterLane.InsertByte(ReadRegister(aligned), offset, value));
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        uint aligned = offset & ~3u;
        if (aligned == RegIntStatus)
        {
            WriteRegister(aligned, (offset & 2) == 0 ? (uint)value << 16 : value);
            return;
        }

        WriteRegister(aligned, M2RegisterLane.InsertUInt16(ReadRegister(aligned), offset, value));
    }

    private static bool IsQuantTableOffset(uint offset)
    {
        return offset >= RegIntraQuant && offset < RegNonIntraQuant + 0x40;
    }

    private uint ReadQuantWord(uint offset)
    {
        byte[] table = offset < RegNonIntraQuant ? _intraQuant : _nonIntraQuant;
        int index = (int)(offset & 0x3c);
        return ((uint)table[index] << 24)
            | ((uint)table[index + 1] << 16)
            | ((uint)table[index + 2] << 8)
            | table[index + 3];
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
        writer.WriteUInt32(_config);
        writer.WriteUInt32(_intEnable);
        writer.WriteUInt32(_intStatus);
        writer.WriteUInt32(_curAddr);
        writer.WriteUInt32(_curLen);
        writer.WriteUInt32(_nextAddr);
        writer.WriteUInt32(_nextLen);
        writer.WriteUInt32(_vbsConfig);
        writer.WriteUInt32(_parserConfig);
        writer.WriteUInt32(_imageSize);
        writer.WriteUInt32(_fwdPredBuf);
        writer.WriteUInt32(_revPredBuf);
        writer.WriteUInt32(_outDmaConfig);
        writer.WriteUInt32(_formatConfig);
        writer.WriteUInt32(_formatInput);
        writer.WriteUInt32(_formatCrop);
        writer.WriteUInt32(_formatOutput);
        writer.WriteUInt32(_formatSize);
        writer.WriteUInt32(_driverType);
        writer.WriteUInt32(_alphaFill);
        writer.WriteUInt32(_dither[0]);
        writer.WriteUInt32(_dither[1]);
        writer.WriteBytes(_intraQuant);
        writer.WriteBytes(_nonIntraQuant);
        writer.WriteInt32((int)_state);
        writer.WriteUInt32(_shift);
        writer.WriteByte(_lastStartCode);
        writer.WriteInt32(_raCount);
        writer.WriteInt32(_evalPos);
        writer.WriteUInt32(_consumed);
        writer.WriteBytes(_readahead);
        writer.WriteInt32(_pictureData.Count);
        writer.WriteBytes(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_pictureData));
        writer.WriteUInt64(WriteCount);
        writer.WriteUInt64(PictureCount);
        writer.WriteString(LastDecodeError ?? string.Empty);
        writer.WriteInt32(_pictures.Count);
        foreach (KeyValuePair<uint, M2Mpeg1Picture> pair in _pictures)
        {
            writer.WriteUInt32(pair.Key);
            writer.WriteInt32(pair.Value.Width);
            writer.WriteInt32(pair.Value.Height);
            writer.WriteBytes(pair.Value.Y);
            writer.WriteBytes(pair.Value.Cb);
            writer.WriteBytes(pair.Value.Cr);
        }
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _config = reader.ReadUInt32();
        _intEnable = reader.ReadUInt32();
        _intStatus = reader.ReadUInt32();
        _curAddr = reader.ReadUInt32();
        _curLen = reader.ReadUInt32();
        _nextAddr = reader.ReadUInt32();
        _nextLen = reader.ReadUInt32();
        _vbsConfig = reader.ReadUInt32();
        _parserConfig = reader.ReadUInt32();
        _imageSize = reader.ReadUInt32();
        _fwdPredBuf = reader.ReadUInt32();
        _revPredBuf = reader.ReadUInt32();
        _outDmaConfig = reader.ReadUInt32();
        _formatConfig = reader.ReadUInt32();
        _formatInput = reader.ReadUInt32();
        _formatCrop = reader.ReadUInt32();
        _formatOutput = reader.ReadUInt32();
        _formatSize = reader.ReadUInt32();
        _driverType = reader.ReadUInt32();
        _alphaFill = reader.ReadUInt32();
        _dither[0] = reader.ReadUInt32();
        _dither[1] = reader.ReadUInt32();
        reader.ReadBytes(_intraQuant);
        reader.ReadBytes(_nonIntraQuant);
        _state = (ParserState)reader.ReadInt32();
        _shift = reader.ReadUInt32();
        _lastStartCode = reader.ReadByte();
        _raCount = reader.ReadInt32();
        _evalPos = reader.ReadInt32();
        _consumed = reader.ReadUInt32();
        reader.ReadBytes(_readahead);
        int pictureDataLength = reader.ReadInt32();
        byte[] pictureData = new byte[pictureDataLength];
        reader.ReadBytes(pictureData);
        _pictureData.Clear();
        _pictureData.AddRange(pictureData);
        WriteCount = reader.ReadUInt64();
        PictureCount = reader.ReadUInt64();
        string error = reader.ReadString();
        LastDecodeError = error.Length == 0 ? null : error;
        int pictureCount = reader.ReadInt32();
        _pictures.Clear();
        for (int i = 0; i < pictureCount; i++)
        {
            uint key = reader.ReadUInt32();
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            var picture = new M2Mpeg1Picture(width, height);
            reader.ReadBytes(picture.Y);
            reader.ReadBytes(picture.Cb);
            reader.ReadBytes(picture.Cr);
            _pictures[key] = picture;
        }

        UpdateInterrupts();
    }

    private uint ReadRegister(uint offset)
    {
        if (IsQuantTableOffset(offset))
        {
            return ReadQuantWord(offset);
        }

        return offset switch
        {
            RegDeviceId => DeviceIdPass1,
            RegConfig => _config,
            RegIntEnable => _intEnable,
            RegIntStatus => _intStatus,
            RegVbsCurAddr => _curAddr,
            RegVbsCurLen => _curLen,
            RegVbsNextAddr => _nextAddr,
            RegVbsNextLen => _nextLen,
            RegVbsConfig => _vbsConfig,
            RegParserConfig => _parserConfig,
            RegParserStatus0 => ReadParserStatus0(),
            RegImageSize => _imageSize,
            RegFwdPredBuf => _fwdPredBuf,
            RegOutDmaConfig => _outDmaConfig,
            RegFormatConfig => _formatConfig,
            RegFormatInput => _formatInput,
            RegFormatCrop => _formatCrop,
            RegFormatOutput => _formatOutput,
            RegUpperDither => _dither[0],
            RegLowerDither => _dither[1],
            RegFormatSize => _formatSize,
            RegRevPredBuf => _revPredBuf,
            RegDriverType => _driverType,
            RegParserStatus1 => 0x0003_0000u | ((uint)_lastStartCode << 8),
            RegFormatAlphaFill => _alphaFill,
            _ => 0u,
        };
    }

    private void WriteRegister(uint offset, uint value)
    {
        WriteCount++;
        if (offset >= RegIntraQuant && offset < RegNonIntraQuant + 0x40)
        {
            byte[] table = offset < RegNonIntraQuant ? _intraQuant : _nonIntraQuant;
            int index = (int)(offset & 0x3c);
            table[index] = (byte)(value >> 24);
            table[index + 1] = (byte)(value >> 16);
            table[index + 2] = (byte)(value >> 8);
            table[index + 3] = (byte)value;
            return;
        }

        switch (offset)
        {
            case RegConfig:
                WriteConfig(value);
                break;
            case RegIntEnable:
                _intEnable = value;
                UpdateInterrupts();
                break;
            case RegIntStatus:
                _intStatus &= ~value;
                UpdateInterrupts();
                break;
            case RegVbsCurAddr:
                _curAddr = value;
                break;
            case RegVbsCurLen:
                _curLen = value;
                break;
            case RegVbsNextAddr:
                _nextAddr = value;
                break;
            case RegVbsNextLen:
                _nextLen = value;
                if (value != 0 && _curLen == 0 && (_state == ParserState.Slices || _state == ParserState.Readahead))
                {
                    ScheduleParse();
                }

                break;
            case RegVbsConfig:
                // bufferByteCount is read-only status; the parser keeps no bytes
                // beyond the two-byte read-ahead exposed through PARSERSTATUS0.
                _vbsConfig = value & VbsConfigSnoopEnable;
                break;
            case RegParserConfig:
                _parserConfig = value;
                break;
            case RegImageSize:
                _imageSize = value;
                break;
            case RegFwdPredBuf:
                _fwdPredBuf = value;
                break;
            case RegRevPredBuf:
                _revPredBuf = value;
                break;
            case RegOutDmaConfig:
                _outDmaConfig = value;
                break;
            case RegFormatConfig:
                _formatConfig = value;
                break;
            case RegFormatInput:
                _formatInput = value;
                break;
            case RegFormatCrop:
                _formatCrop = value;
                break;
            case RegFormatOutput:
                _formatOutput = value;
                break;
            case RegUpperDither:
                _dither[0] = value;
                break;
            case RegLowerDither:
                _dither[1] = value;
                break;
            case RegFormatSize:
                _formatSize = value;
                break;
            case RegDriverType:
                _driverType = value;
                break;
            case RegFormatAlphaFill:
                _alphaFill = value;
                break;
        }
    }

    private void WriteConfig(uint value)
    {
        uint old = _config;
        _config = value;
        if ((value & ConfigParserEnable) == 0)
        {
            _state = ParserState.Idle;
            _parseTimer.Cancel();
        }
        else if ((old & ConfigParserEnable) == 0)
        {
            _state = ParserState.Slices;
            _shift = 0xffff_ffff;
            _raCount = 0;
            _evalPos = 0;
            _consumed = 0;
            _pictureData.Clear();
            if (_nextLen != 0)
            {
                ScheduleParse();
            }
        }
        else if ((value & ConfigParserStep) != 0 && _state == ParserState.Done)
        {
            if (_evalPos < 7)
            {
                _evalPos++;
            }
        }
    }

    private void ScheduleParse()
    {
        if (!_parseTimer.IsScheduled)
        {
            _parseTimer.Schedule(ParseDelayTicks);
        }
    }

    private uint ReadParserStatus0()
    {
        uint result = 0;
        if (_evalPos < _raCount)
        {
            result |= (uint)_readahead[_evalPos] << 8;
        }

        if (_evalPos + 1 < _raCount)
        {
            result |= _readahead[_evalPos + 1];
        }

        return result;
    }

    private void OnParseTimer(ulong param)
    {
        if (_state != ParserState.Slices && _state != ParserState.Readahead)
        {
            return;
        }

        ProcessBuffer();
    }

    private void ProcessBuffer()
    {
        if (_curLen == 0 && _nextLen != 0)
        {
            _curAddr = _nextAddr;
            _curLen = _nextLen;
            _nextLen = 0;
            _consumed = 0;
        }

        while (_curLen != 0 && (_state == ParserState.Slices || _state == ParserState.Readahead))
        {
            byte data = ReadRamByte(_curAddr);
            _curAddr++;
            _curLen--;
            _consumed++;

            if (_state == ParserState.Slices)
            {
                _pictureData.Add(data);
                _shift = (_shift << 8) | data;
                if ((_shift & 0xffff_ff00) == 0x0000_0100 && (data < 0x01 || data > 0xaf))
                {
                    _lastStartCode = data;
                    int mbHeight = (int)((_imageSize >> 8) & 0xff);
                    bool croppedB = (_parserConfig & ParserPictureTypeMask) == 3 && (((_formatCrop & 0x7f) + 1) < mbHeight);
                    if (croppedB)
                    {
                        if (_consumed >= 4)
                        {
                            _curAddr -= 4;
                            _curLen += 4;
                            _consumed -= 4;
                        }

                        FinishPicture();
                        return;
                    }

                    _state = ParserState.Readahead;
                    _raCount = 0;
                }
            }
            else
            {
                _readahead[_raCount] = data;
                _raCount++;
                if (_raCount == 2)
                {
                    FinishPicture();
                    return;
                }
            }
        }

        if (_curLen == 0 && (_state == ParserState.Slices || _state == ParserState.Readahead))
        {
            _intStatus |= StatusVideoBitstreamDma;
            UpdateInterrupts();
        }
    }

    private void FinishPicture()
    {
        _state = ParserState.Done;
        _evalPos = 0;
        DecodeAndFormatPicture();
        _intStatus |= StatusPictureDone;
        UpdateInterrupts();
    }

    private void DecodeAndFormatPicture()
    {
        int mbWidth = (int)(_imageSize & 0xff);
        int mbHeight = (int)((_imageSize >> 8) & 0xff);
        PictureCount++;
        if (mbWidth <= 0 || mbHeight <= 0)
        {
            LastDecodeError = "invalid image size";
            return;
        }

        var parameters = new M2Mpeg1PictureParameters
        {
            MbWidth = mbWidth,
            MbHeight = mbHeight,
            PictureType = (int)(_parserConfig & ParserPictureTypeMask),
            ForwardRSize = (int)((_parserConfig >> (int)ParserForwardRSizeShift) & 7),
            BackwardRSize = (int)((_parserConfig >> (int)ParserBackwardRSizeShift) & 7),
            ForwardFullPel = (_parserConfig & ParserForwardFullPel) != 0,
            BackwardFullPel = (_parserConfig & ParserBackwardFullPel) != 0,
            IntraQuant = _intraQuant,
            NonIntraQuant = _nonIntraQuant,
        };

        uint forwardKey = PictureKey(_fwdPredBuf);
        uint backwardKey = PictureKey(_revPredBuf);
        uint outputKey = PictureKey(_outDmaConfig);
        uint inputKey = PictureKey(_formatInput);
        M2Mpeg1Picture? forward = parameters.PictureType >= 2 && _pictures.TryGetValue(forwardKey, out M2Mpeg1Picture? fwd) ? fwd : null;
        M2Mpeg1Picture? backward = parameters.PictureType == 3 && _pictures.TryGetValue(backwardKey, out M2Mpeg1Picture? rev) ? rev : null;

        var decoded = new M2Mpeg1Picture(mbWidth * 16, mbHeight * 16);
        LastDecodeError = _decoder.Decode(_pictureData.ToArray(), parameters, decoded, forward, backward);
        KeepPicture(outputKey, decoded, forwardKey, backwardKey, inputKey);
        FormatPicture(inputKey);
    }

    private void KeepPicture(uint outputKey, M2Mpeg1Picture decoded, uint forwardKey, uint backwardKey, uint inputKey)
    {
        if (_pictures.Count >= 4)
        {
            var remove = new List<uint>();
            foreach (uint key in _pictures.Keys)
            {
                if (key != forwardKey && key != backwardKey && key != inputKey)
                {
                    remove.Add(key);
                }
            }

            foreach (uint key in remove)
            {
                _pictures.Remove(key);
            }
        }

        _pictures[outputKey] = decoded;
    }

    private void FormatPicture(uint inputKey)
    {
        if (!_pictures.TryGetValue(inputKey, out M2Mpeg1Picture? picture))
        {
            return;
        }

        bool is16Bpp = (_formatConfig & Format16Bpp) != 0;
        bool csc = (_formatConfig & FormatCsc) != 0;
        uint stride = (_formatConfig & FormatRowChunksMask) * 32;
        byte alpha = (byte)(_alphaFill & 0xff);
        int x0 = (int)(((_formatCrop >> 24) & 0x7f) * 16);
        int y0 = (int)(((_formatCrop >> 16) & 0x7f) * 16);
        int x1 = Math.Min((int)(((_formatCrop >> 8) & 0x7f) * 16) + 16, picture.Width);
        int y1 = Math.Min((int)((_formatCrop & 0x7f) * 16) + 16, picture.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        ulong ramStart = M2Constants.MainRamBaseAddress;
        ulong ramEndExclusive = ramStart + (ulong)_ram.Size;
        int chromaStride = picture.Width / 2;
        for (int y = y0; y < y1; y++)
        {
            ulong row = _formatOutput + ((ulong)(y - y0) * stride);
            ulong rowBytes = (ulong)(x1 - x0) * (is16Bpp ? 2UL : 4UL);
            if (row < ramStart || row + rowBytes > ramEndExclusive)
            {
                continue;
            }

            int lumaRow = y * picture.Width;
            int chromaRow = (y >> 1) * chromaStride;
            for (int x = x0; x < x1; x++)
            {
                int luma = picture.Y[lumaRow + x];
                int chromaIndex = chromaRow + (x >> 1);
                int cb = picture.Cb[chromaIndex] - 128;
                int cr = picture.Cr[chromaIndex] - 128;
                int red;
                int green;
                int blue;
                if (csc)
                {
                    int l = (luma - 16) * 76284;
                    red = (l + (104595 * cr)) >> 16;
                    green = (l - (25624 * cb) - (53280 * cr)) >> 16;
                    blue = (l + (132251 * cb)) >> 16;
                }
                else
                {
                    red = cr + 128;
                    green = luma;
                    blue = cb + 128;
                }

                uint address = (uint)(row + ((ulong)(x - x0) * (is16Bpp ? 2u : 4u)));
                uint ramOffset = address - M2Constants.MainRamBaseAddress;
                if (is16Bpp)
                {
                    int index = ((y & 3) * 4) + (x & 3);
                    int dither = (int)((_dither[index >> 3] >> (28 - ((index & 7) * 4))) & 0xf);
                    red = Math.Clamp(red + (dither >> 1), 0, 255);
                    green = Math.Clamp(green + (dither >> 1), 0, 255);
                    blue = Math.Clamp(blue + (dither >> 1), 0, 255);
                    ushort pixel = (ushort)((((alpha >> 7) & 1) << 15) | ((red >> 3) << 10) | ((green >> 3) << 5) | (blue >> 3));
                    _ram.WriteUInt16(ramOffset, pixel);
                }
                else
                {
                    red = Math.Clamp(red, 0, 255);
                    green = Math.Clamp(green, 0, 255);
                    blue = Math.Clamp(blue, 0, 255);
                    uint pixel = ((uint)alpha << 24) | ((uint)red << 16) | ((uint)green << 8) | (uint)blue;
                    _ram.WriteUInt32(ramOffset, pixel);
                }
            }

            CodeWriteObserver?.Invoke((uint)row, (x1 - x0) * (is16Bpp ? 2 : 4));
        }
    }

    private byte ReadRamByte(uint address)
    {
        ulong offset = (ulong)address - M2Constants.MainRamBaseAddress;
        if (address < M2Constants.MainRamBaseAddress || offset >= (ulong)_ram.Size)
        {
            return 0;
        }

        return _ram.ReadByte((uint)offset);
    }

    private static uint PictureKey(uint address)
    {
        return address & PictureKeyMask;
    }

    private void UpdateInterrupts()
    {
        bool aggregate = (_intStatus & _intEnable & StatusAll) != 0;
        bool vbd = ((_intStatus & _intEnable) & StatusVideoBitstreamDma) != 0;
        if (aggregate != _interruptLine)
        {
            _interruptLine = aggregate;
            InterruptHandler?.Invoke(aggregate);
        }

        if (vbd != _vbdInterruptLine)
        {
            _vbdInterruptLine = vbd;
            VideoBitstreamDmaInterruptHandler?.Invoke(vbd);
        }
    }
}
