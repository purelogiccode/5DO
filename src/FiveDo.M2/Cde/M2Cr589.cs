using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>SCSI/ATAPI execution phase.</summary>
public enum M2ScsiPhase
{
    /// <summary>Data-out transfer.</summary>
    DataOut = 0,

    /// <summary>Data-in transfer.</summary>
    DataIn = 1,

    /// <summary>Command phase.</summary>
    Command = 2,

    /// <summary>Status phase.</summary>
    Status = 3,

    /// <summary>Message-out phase.</summary>
    MessageOut = 6,

    /// <summary>Message-in phase.</summary>
    MessageIn = 7,

    /// <summary>Bus-free phase.</summary>
    BusFree = 8,

    /// <summary>Selection phase.</summary>
    Select = 9,
}

/// <summary>
/// Matsushita CR589 ATAPI CD-ROM drive attached to the M2 ATA task-file window.
/// </summary>
/// <remarks>
/// Implements the PIO/ATAPI handshake and command subset from MAME's BSD-3-Clause
/// <c>atahle.cpp</c>, <c>atapihle.cpp</c>, <c>atapicdr.cpp</c>, <c>cr589.cpp</c>,
/// <c>t10mmc.cpp</c>, and <c>t10spc.cpp</c> sources, backed by a 5DO tracked disc
/// source. DMA modes are disabled to match the CR589 identify packet data.
/// </remarks>
public sealed class M2Cr589 : IM2BusDevice, IM2Stateful
{
    private const int AtapiBufferLength = 0xF800;
    private const int FirmwareBufferLength = 0x10000;
    private const int FirmwareIdentityOffset = 0x3AB;

    private const byte StatusErr = 0x01;
    private const byte StatusDrq = 0x08;
    private const byte StatusServ = 0x10;
    private const byte StatusDrdy = 0x40;
    private const byte StatusBsy = 0x80;

    private const byte ErrorNone = 0x00;
    private const byte ErrorAbort = 0x04;
    private const byte ErrorDiagnosticPassed = 0x01;

    private const byte DeviceHeadDrv = 0x10;

    private const byte InterruptReasonCd = 0x01;
    private const byte InterruptReasonIo = 0x02;

    private const byte CommandRecalibrate = 0x10;
    private const byte CommandPacket = 0xA0;
    private const byte CommandIdentifyPacketDevice = 0xA1;
    private const byte CommandDiagnostic = 0x90;
    private const byte CommandSetFeatures = 0xEF;
    private const byte CommandCacheFlush = 0xE7;
    private const byte CommandIdleImmediate = 0xE1;
    private const byte CommandCheckPowerMode = 0xE5;
    private const byte CommandIdentifyDevice = 0xEC;
    private const byte CommandDeviceReset = 0x08;

    private const byte SetFeaturesEnable8Bit = 0x01;
    private const byte SetFeaturesTransferMode = 0x03;
    private const byte SetFeaturesDisableRevert = 0x66;
    private const byte SetFeaturesDisable8Bit = 0x81;
    private const byte SetFeaturesEnableRevert = 0xCC;
    private const byte SetFeaturesEnableEcc = 0x88;
    private const byte SetFeaturesEnableRetries = 0x99;
    private const byte SetFeaturesDisableReadLookAhead = 0x55;
    private const byte SetFeaturesEnableReadLookAhead = 0xAA;

    private const byte SenseKeyNoSense = 0;
    private const byte SenseKeyIllegalRequest = 5;
    private const byte SenseAscIllegalFieldInCdb = 0x24;
    private const byte SenseAscIllegalModeForThisTrack = 0x64;

    private const int ReadCdFieldEcc = 0x08;
    private const int ReadCdFieldUserData = 0x10;
    private const int ReadCdFieldHeader = 0x20;
    private const int ReadCdFieldSubheader = 0x40;
    private const int ReadCdFieldSync = 0x80;

    private const byte ScsiGood = 0x00;
    private const byte ScsiCheckCondition = 0x02;

    private const byte CommandTestUnitReady = 0x00;
    private const byte CommandRequestSense = 0x03;
    private const byte CommandInquiry = 0x12;
    private const byte CommandModeSelect6 = 0x15;
    private const byte CommandModeSense6 = 0x1A;
    private const byte CommandStartStopUnit = 0x1B;
    private const byte CommandPreventAllow = 0x1E;
    private const byte CommandReadCapacity = 0x25;
    private const byte CommandRead10 = 0x28;
    private const byte CommandSeek10 = 0x2B;
    private const byte CommandWriteBuffer = 0x3B;
    private const byte CommandReadBuffer = 0x3C;
    private const byte CommandReadSubChannel = 0x42;
    private const byte CommandReadToc = 0x43;
    private const byte CommandPlayAudio10 = 0x45;
    private const byte CommandPlayAudioMsf = 0x47;
    private const byte CommandPlayAudioTrackIndex = 0x48;
    private const byte CommandPauseResume = 0x4B;
    private const byte CommandStopPlayScan = 0x4E;
    private const byte CommandModeSelect10 = 0x55;
    private const byte CommandModeSense10 = 0x5A;
    private const byte CommandRead12 = 0xA8;
    private const byte CommandPlayAudio12 = 0xA5;
    private const byte CommandReadDiscStructure = 0xAD;
    private const byte CommandSetCdSpeed = 0xBB;
    private const byte CommandMechanismStatus = 0xBD;
    private const byte CommandReadCd = 0xBE;
    private const byte CommandFirmwareDownload = 0xCC;

    private const byte PlusSenseInProgress = 0x11;
    private const byte PlusSensePaused = 0x12;
    private const byte PlusSenseCompleted = 0x13;
    private const byte PlusSenseStoppedError = 0x14;
    private const byte PlusSenseNone = 0x15;

    private readonly M2Disc _disc;
    private readonly M2Timer _busyTimer;
    private readonly byte[] _buffer = new byte[AtapiBufferLength];
    private readonly byte[] _firmware = new byte[FirmwareBufferLength];
    private readonly ushort[] _identifyBuffer = new ushort[256];
    private readonly byte[] _command = new byte[32];
    private readonly byte[] _scratch = new byte[2352];
    private readonly byte[] _cddaSectorBuffer = new byte[2352];

    private int _bufferSize;
    private byte _error;
    private byte _feature;
    private byte _sectorCount;
    private byte _sectorCountHob;
    private byte _sectorNumber;
    private byte _sectorNumberHob;
    private byte _cylinderLow;
    private byte _cylinderLowHob;
    private byte _cylinderHigh;
    private byte _cylinderHighHob;
    private byte _deviceHead;
    private byte _status;
    private byte _commandCode;
    private byte _deviceControl;
    private int _bufferOffsetInt;
    private int _dataSize;
    private bool _revertToDefaults;
    private bool _eightBitDataTransfers;
    private bool _singleDevice;
    private bool _resetting;
    private bool _packet;
    private bool _dmarq;
    private bool _irq;
    private int _dmarqOut;
    private int _csel;
    private int _daspin;
    private int _pdiagin;
    private int _dmack;
    private bool _isReady;
    private int _bufferOffsetFirmware;

    private int _commandLength;
    private M2ScsiPhase _phase;
    private byte _statusCode;
    private byte _senseKey;
    private byte _senseAsc;
    private byte _senseAscq;
    private uint _senseInformation;
    private uint _lba;
    private uint _blocks;
    private uint _lastLba;
    private uint _numSubblocks;
    private uint _curSubblock;
    private byte _audioSense;
    private byte _sotc;
    private byte _sectorSeconds;
    private byte _readCdFlags;
    private int _sectorBytes;
    private bool _download;
    private bool _mediaChange;

    private bool _audioPlaying;
    private bool _audioPaused;
    private bool _audioEndedNormally;
    private uint _audioStartLba;
    private uint _audioCurrentLba;
    private uint _audioLengthSectors;
    private uint _audioElapsedSectors;
    private uint _cddaReadLba;
    private uint _cddaSectorsRemaining;
    private int _cddaSectorOffset;
    private bool _cddaSectorValid;
    private byte _audioVolumeLeft;
    private byte _audioVolumeRight;

    /// <summary>Initializes a new instance of the <see cref="M2Cr589"/> class.</summary>
    /// <param name="scheduler">Deterministic event scheduler.</param>
    /// <param name="disc">Optional tracked disc image.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="scheduler"/> is null.</exception>
    public M2Cr589(M2Scheduler scheduler, ITrackedDiscSource? disc)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _disc = new M2Disc(disc);
        _busyTimer = scheduler.CreateTimer("cr589-busy", OnBusyTimer);
        InitializeIdentifyBuffer();
        Reset();
    }

    /// <summary>Gets or sets the optional diagnostic trace callback.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public Action<string>? Trace { get; set; }

    /// <summary>Gets or sets the ATAPI interrupt request line callback.</summary>
    public Action<bool>? IrqHandler { get; set; }

    /// <summary>Gets the number of ATAPI packet commands executed.</summary>
    public ulong PacketCommandCount { get; private set; }

    /// <summary>Gets the last ATAPI/SATA opcode executed through a PACKET command.</summary>
    public byte LastPacketOpcode { get; private set; }

    /// <summary>Gets the current task-file status register.</summary>
    public byte Status => _status;

    /// <summary>Gets the current SCSI/ATAPI phase.</summary>
    public M2ScsiPhase Phase => _phase;

    /// <summary>Gets the current SCSI sense key.</summary>
    public byte SenseKey => _senseKey;

    /// <summary>Gets a value indicating whether CD-DA playback is active.</summary>
    public bool AudioActive => _audioPlaying;

    /// <summary>Gets a value indicating whether CD-DA playback is paused.</summary>
    public bool AudioPaused => _audioPaused;

    /// <summary>Gets the current CD-DA playback LBA.</summary>
    public uint AudioLba => _audioCurrentLba;

    /// <summary>Gets the current transfer length in bytes for the last executed command.</summary>
    public int TransferLength => _dataSize;

    /// <summary>Gets the left CD-DA output gain from the last MODE SELECT audio page.</summary>
    internal float AudioGainLeft => _audioVolumeLeft / 255.0f;

    /// <summary>Gets the right CD-DA output gain from the last MODE SELECT audio page.</summary>
    internal float AudioGainRight => _audioVolumeRight / 255.0f;

    /// <summary>Gets a value indicating whether a disc image with at least one track is present.</summary>
    public bool MediaPresent => _disc.Exists;

    /// <summary>Gets the number of tracks reported by the loaded disc image.</summary>
    public int TrackCount => _disc.LastTrack;

    /// <summary>Resets the drive to its power-on state and starts the detect/diagnostic timers.</summary>
    public void Reset()
    {
        _bufferOffsetInt = 0;
        _bufferOffsetFirmware = 0;
        _bufferSize = 0;
        _dataSize = 0;
        _error = 0;
        _feature = 0;
        _sectorCount = 0;
        _sectorCountHob = 0;
        _sectorNumber = 0;
        _sectorNumberHob = 0;
        _cylinderLow = 0;
        _cylinderLowHob = 0;
        _cylinderHigh = 0;
        _cylinderHighHob = 0;
        _deviceHead = 0;
        _status = 0;
        _commandCode = 0;
        _deviceControl = 0;
        _packet = false;
        _dmarq = false;
        _dmarqOut = 0;
        _csel = 0;
        _daspin = 0;
        _pdiagin = 0;
        _dmack = 0;
        _isReady = false;
        _singleDevice = false;
        _resetting = true;
        _revertToDefaults = true;
        _eightBitDataTransfers = false;
        _commandLength = 0;
        _phase = M2ScsiPhase.BusFree;
        _statusCode = ScsiGood;
        _senseKey = 0;
        _senseAsc = 0;
        _senseAscq = 0;
        _senseInformation = 0;
        _lba = 0;
        _blocks = 0;
        _lastLba = 0;
        _numSubblocks = 1;
        _curSubblock = 0;
        _audioSense = 0;
        _sotc = 0;
        _sectorSeconds = 0;
        _readCdFlags = 0;
        _sectorBytes = 2048;
        _download = false;
        _mediaChange = true;
        _audioPlaying = false;
        _audioPaused = false;
        _audioEndedNormally = false;
        _audioStartLba = 0;
        _audioCurrentLba = 0;
        _audioLengthSectors = 0;
        _audioElapsedSectors = 0;
        _cddaReadLba = 0;
        _cddaSectorsRemaining = 0;
        _cddaSectorOffset = 0;
        _cddaSectorValid = false;
        _audioVolumeLeft = 0xFF;
        _audioVolumeRight = 0xFF;
        Array.Clear(_cddaSectorBuffer);
        Array.Clear(_buffer);
        Array.Clear(_command);
        _irq = false;
        _busyTimer.Cancel();
        SetDasp(false);
        SetDmarq(false);
        SetIrq(false);
        StartBusy(M2Timing.FromMilliseconds(2), Cr589BusyParameter.DetectDevice1);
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
        return Swap16(InternalReadCs0(offset >> 1));
    }

    /// <inheritdoc />
    public uint ReadUInt32(uint offset)
    {
        return ((uint)ReadUInt16(offset) << 16) | ReadUInt16(offset + 2);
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
        ushort current = ReadUInt16(aligned);
        ushort updated = (offset & 1) == 0 ? (ushort)((value << 8) | (current & 0xFF)) : (ushort)((current & 0xFF00) | value);
        WriteUInt16(aligned, updated);
    }

    /// <inheritdoc />
    public void WriteUInt16(uint offset, ushort value)
    {
        InternalWriteCs0(offset >> 1, Swap16(value));
    }

    /// <inheritdoc />
    public void WriteUInt32(uint offset, uint value)
    {
        WriteUInt16(offset, (ushort)(value >> 16));
        WriteUInt16(offset + 2, (ushort)value);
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
        writer.WriteInt32(_bufferOffsetInt);
        writer.WriteInt32(_bufferSize);
        writer.WriteInt32(_dataSize);
        writer.WriteByte(_error);
        writer.WriteByte(_feature);
        writer.WriteByte(_sectorCount);
        writer.WriteByte(_sectorCountHob);
        writer.WriteByte(_sectorNumber);
        writer.WriteByte(_sectorNumberHob);
        writer.WriteByte(_cylinderLow);
        writer.WriteByte(_cylinderLowHob);
        writer.WriteByte(_cylinderHigh);
        writer.WriteByte(_cylinderHighHob);
        writer.WriteByte(_deviceHead);
        writer.WriteByte(_status);
        writer.WriteByte(_commandCode);
        writer.WriteByte(_deviceControl);
        writer.WriteBoolean(_revertToDefaults);
        writer.WriteBoolean(_eightBitDataTransfers);
        writer.WriteBoolean(_singleDevice);
        writer.WriteBoolean(_resetting);
        writer.WriteBoolean(_packet);
        writer.WriteBoolean(_dmarq);
        writer.WriteBoolean(_dmarqOut != 0);
        writer.WriteBoolean(_irq);
        writer.WriteInt32(_csel);
        writer.WriteInt32(_daspin);
        writer.WriteInt32(_pdiagin);
        writer.WriteInt32(_dmack);
        writer.WriteBoolean(_isReady);
        writer.WriteInt32(_bufferOffsetFirmware);
        writer.WriteInt32(_commandLength);
        writer.WriteInt32((int)_phase);
        writer.WriteByte(_statusCode);
        writer.WriteByte(_senseKey);
        writer.WriteByte(_senseAsc);
        writer.WriteByte(_senseAscq);
        writer.WriteUInt32(_senseInformation);
        writer.WriteUInt32(_lba);
        writer.WriteUInt32(_blocks);
        writer.WriteUInt32(_lastLba);
        writer.WriteUInt32(_numSubblocks);
        writer.WriteUInt32(_curSubblock);
        writer.WriteByte(_audioSense);
        writer.WriteByte(_sotc);
        writer.WriteByte(_audioVolumeLeft);
        writer.WriteByte(_audioVolumeRight);
        writer.WriteByte(_sectorSeconds);
        writer.WriteByte(_readCdFlags);
        writer.WriteInt32(_sectorBytes);
        writer.WriteBoolean(_download);
        writer.WriteBoolean(_mediaChange);
        writer.WriteBoolean(_audioPlaying);
        writer.WriteBoolean(_audioPaused);
        writer.WriteBoolean(_audioEndedNormally);
        writer.WriteUInt32(_audioStartLba);
        writer.WriteUInt32(_audioCurrentLba);
        writer.WriteUInt32(_audioLengthSectors);
        writer.WriteUInt32(_audioElapsedSectors);
        writer.WriteUInt32(_cddaReadLba);
        writer.WriteUInt32(_cddaSectorsRemaining);
        writer.WriteInt32(_cddaSectorOffset);
        writer.WriteBytes(_buffer);
        writer.WriteBytes(_command);
        writer.WriteBytes(_firmware);
        for (int i = 0; i < _identifyBuffer.Length; i++)
        {
            writer.WriteUInt16(_identifyBuffer[i]);
        }

        writer.WriteUInt64(PacketCommandCount);
        writer.WriteByte(LastPacketOpcode);
    }

    /// <inheritdoc />
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _bufferOffsetInt = reader.ReadInt32();
        _bufferSize = reader.ReadInt32();
        _dataSize = reader.ReadInt32();
        _error = reader.ReadByte();
        _feature = reader.ReadByte();
        _sectorCount = reader.ReadByte();
        _sectorCountHob = reader.ReadByte();
        _sectorNumber = reader.ReadByte();
        _sectorNumberHob = reader.ReadByte();
        _cylinderLow = reader.ReadByte();
        _cylinderLowHob = reader.ReadByte();
        _cylinderHigh = reader.ReadByte();
        _cylinderHighHob = reader.ReadByte();
        _deviceHead = reader.ReadByte();
        _status = reader.ReadByte();
        _commandCode = reader.ReadByte();
        _deviceControl = reader.ReadByte();
        _revertToDefaults = reader.ReadBoolean();
        _eightBitDataTransfers = reader.ReadBoolean();
        _singleDevice = reader.ReadBoolean();
        _resetting = reader.ReadBoolean();
        _packet = reader.ReadBoolean();
        _dmarq = reader.ReadBoolean();
        _dmarqOut = reader.ReadBoolean() ? 1 : 0;
        _irq = reader.ReadBoolean();
        _csel = reader.ReadInt32();
        _daspin = reader.ReadInt32();
        _pdiagin = reader.ReadInt32();
        _dmack = reader.ReadInt32();
        _isReady = reader.ReadBoolean();
        _bufferOffsetFirmware = reader.ReadInt32();
        _commandLength = reader.ReadInt32();
        _phase = (M2ScsiPhase)reader.ReadInt32();
        _statusCode = reader.ReadByte();
        _senseKey = reader.ReadByte();
        _senseAsc = reader.ReadByte();
        _senseAscq = reader.ReadByte();
        _senseInformation = reader.ReadUInt32();
        _lba = reader.ReadUInt32();
        _blocks = reader.ReadUInt32();
        _lastLba = reader.ReadUInt32();
        _numSubblocks = reader.ReadUInt32();
        _curSubblock = reader.ReadUInt32();
        _audioSense = reader.ReadByte();
        _sotc = reader.ReadByte();
        _audioVolumeLeft = reader.ReadByte();
        _audioVolumeRight = reader.ReadByte();
        _sectorSeconds = reader.ReadByte();
        _readCdFlags = reader.ReadByte();
        _sectorBytes = reader.ReadInt32();
        _download = reader.ReadBoolean();
        _mediaChange = reader.ReadBoolean();
        _audioPlaying = reader.ReadBoolean();
        _audioPaused = reader.ReadBoolean();
        _audioEndedNormally = reader.ReadBoolean();
        _audioStartLba = reader.ReadUInt32();
        _audioCurrentLba = reader.ReadUInt32();
        _audioLengthSectors = reader.ReadUInt32();
        _audioElapsedSectors = reader.ReadUInt32();
        _cddaReadLba = reader.ReadUInt32();
        _cddaSectorsRemaining = reader.ReadUInt32();
        _cddaSectorOffset = reader.ReadInt32();
        _cddaSectorValid = false;
        reader.ReadBytes(_buffer);
        reader.ReadBytes(_command);
        reader.ReadBytes(_firmware);
        for (int i = 0; i < _identifyBuffer.Length; i++)
        {
            _identifyBuffer[i] = reader.ReadUInt16();
        }

        PacketCommandCount = reader.ReadUInt64();
        LastPacketOpcode = reader.ReadByte();
        ValidateLoadedState();
    }

    private void ValidateLoadedState()
    {
        if (_bufferOffsetInt < 0 || _bufferOffsetInt > _buffer.Length)
        {
            throw new InvalidOperationException("M2 CR589 buffer offset is out of range.");
        }

        if (_bufferSize < 0 || _bufferSize > AtapiBufferLength)
        {
            throw new InvalidOperationException("M2 CR589 buffer size is out of range.");
        }

        if (_dataSize < 0)
        {
            throw new InvalidOperationException("M2 CR589 transfer length is negative.");
        }

        if (_bufferOffsetFirmware < 0)
        {
            throw new InvalidOperationException("M2 CR589 firmware offset is out of range.");
        }

        if (_commandLength < 0 || _commandLength > _command.Length)
        {
            throw new InvalidOperationException("M2 CR589 packet command length is out of range.");
        }

        if (!Enum.IsDefined(_phase))
        {
            throw new InvalidOperationException("M2 CR589 SCSI phase is out of range.");
        }

        if (_sectorBytes <= 0 || _numSubblocks == 0 || _curSubblock >= _numSubblocks)
        {
            throw new InvalidOperationException("M2 CR589 sector geometry is out of range.");
        }

        if (_cddaSectorOffset < 0 || _cddaSectorOffset >= 588)
        {
            throw new InvalidOperationException("M2 CR589 CD-DA frame offset is out of range.");
        }
    }

    private enum Cr589BusyParameter
    {
        DetectDevice1 = 1,
        Diagnostic = 2,
        WaitForPdiag = 3,
        Command = 4,
    }

    private void InitializeIdentifyBuffer()
    {
        Array.Clear(_identifyBuffer);
        _identifyBuffer[0] = 0x8500;
        SetIdentifyText(23, "1.0 MATSHITA CR-589     ");
        _identifyBuffer[49] = 0x0400;
        Array.Clear(_firmware);
        WriteAscii(_firmware.AsSpan(FirmwareIdentityOffset, 28), "MATSHITACD-ROM CR-589   GS0N");
    }

    private void SetIdentifyText(int wordOffset, string text)
    {
        for (int i = 0; i + 1 < text.Length; i += 2)
        {
            _identifyBuffer[wordOffset + (i / 2)] = (ushort)((text[i] << 8) | text[i + 1]);
        }
    }

    private static void WriteAscii(Span<byte> destination, string text)
    {
        for (int i = 0; i < text.Length && i < destination.Length; i++)
        {
            destination[i] = (byte)text[i];
        }
    }

    private static ushort Swap16(ushort value)
    {
        return (ushort)((value >> 8) | (value << 8));
    }

    private static ushort GetU16Be(byte[] data, int offset)
    {
        return (ushort)((data[offset] << 8) | data[offset + 1]);
    }

    private static uint GetU24Be(byte[] data, int offset)
    {
        return ((uint)data[offset] << 16) | ((uint)data[offset + 1] << 8) | data[offset + 2];
    }

    private static uint GetU32Be(byte[] data, int offset)
    {
        return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];
    }

    private static void PutU16Be(byte[] data, int offset, int value)
    {
        data[offset] = (byte)(value >> 8);
        data[offset + 1] = (byte)value;
    }

    private static void PutU24Be(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value >> 16);
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)value;
    }

    private static void PutU32Be(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value >> 24);
        data[offset + 1] = (byte)(value >> 16);
        data[offset + 2] = (byte)(value >> 8);
        data[offset + 3] = (byte)value;
    }

    private static int SCSILengthFromU8(byte value)
    {
        return value == 0 ? 256 : value;
    }

    private static uint ToMsfRaw(uint frame)
    {
        uint minutes = (frame / (75 * 60)) % 100;
        uint seconds = (frame / 75) % 60;
        uint frames = frame % 75;
        return (Bcd(minutes) << 16) | (Bcd(seconds) << 8) | Bcd(frames);
    }

    private static uint ToMsf(int frame)
    {
        int adjusted = frame + 150;
        if (adjusted < 0)
        {
            adjusted += 450000;
        }

        return ToMsfRaw((uint)adjusted);
    }

    private static uint Bcd(uint value)
    {
        return ((value / 10) << 4) | (value % 10);
    }

    private static uint MsfToLba(uint msf)
    {
        uint lba = (((msf & 0x00FF0000) >> 16) * 60 * 75) + (((msf & 0x0000FF00) >> 8) * 75) + (msf & 0xFF);
        if (lba >= 450000)
        {
            lba -= 450000;
        }

        return lba >= 150 ? lba - 150 : 0;
    }

    private bool DeviceSelected()
    {
        int drive = (_deviceHead & DeviceHeadDrv) >> 4;
        return _csel == drive;
    }

    private bool IsPacketDevice() => true;

    private bool IsHob()
    {
        return (_deviceControl & 0x80) != 0 && (_identifyBuffer[83] & 0x400) != 0;
    }

    private byte CalculateStatus() => _status;

    private void SetIrq(bool state)
    {
        if (_irq == state)
        {
            return;
        }

        _irq = state;
        UpdateIrq();
    }

    private void UpdateIrq()
    {
        bool output = DeviceSelected() && (_deviceControl & 0x02) == 0 && _irq;
        IrqHandler?.Invoke(output);
    }

    private void SetDmarq(bool state)
    {
        if (_dmarq == state)
        {
            return;
        }

        _dmarq = state;
        _dmarqOut = state ? 1 : 0;
    }

    private void SetDasp(bool state)
    {
        _daspin = state ? 1 : 0;
    }

    private void StartBusy(ulong ticks, Cr589BusyParameter parameter)
    {
        _status |= StatusBsy;
        _busyTimer.Schedule(ticks, (ulong)parameter);
        Trace?.Invoke(FormattableString.Invariant($"ATA busy {parameter} ticks={ticks}"));
    }

    private void OnBusyTimer(ulong param)
    {
        _status &= unchecked((byte)~StatusBsy);
        FinishedBusy((Cr589BusyParameter)param);
    }

    private void FinishedBusy(Cr589BusyParameter parameter)
    {
        switch (parameter)
        {
            case Cr589BusyParameter.DetectDevice1:
                _singleDevice = _daspin == 0;
                SoftReset();
                break;
            case Cr589BusyParameter.Diagnostic:
                StartDiagnostic();
                break;
            case Cr589BusyParameter.WaitForPdiag:
                _error |= 0x80;
                FinishedDiagnostic();
                break;
            case Cr589BusyParameter.Command:
                FinishedCommand();
                break;
        }
    }

    private void SoftReset()
    {
        _bufferOffsetInt = 0;
        _bufferSize = 0;
        _status = 0;
        _status &= unchecked((byte)~StatusDrdy);
        StartBusy(M2Timing.FromMilliseconds(2), Cr589BusyParameter.Diagnostic);
    }

    private void StartDiagnostic()
    {
        _error = 0;
        _error = ErrorDiagnosticPassed;
        if (_csel == 0 && !_singleDevice && _pdiagin == 0)
        {
            StartBusy(M2Timing.FromMilliseconds(2), Cr589BusyParameter.WaitForPdiag);
            return;
        }

        FinishedDiagnostic();
    }

    private void FinishedDiagnostic()
    {
        _resetting = false;
        Signature();
    }

    private void Signature()
    {
        _status |= StatusServ;
        _sectorCount = 1;
        _sectorNumber = 1;
        _cylinderLow = 0x14;
        _cylinderHigh = 0xEB;
        _deviceHead &= DeviceHeadDrv;
    }

    private ushort InternalReadCs0(uint offset)
    {
        ushort data = 0xFFFF;
        if (!DeviceSelected())
        {
            return data;
        }

        switch (offset)
        {
            case 0:
                if ((_status & StatusBsy) != 0)
                {
                    break;
                }

                if ((_status & StatusDrq) == 0)
                {
                    break;
                }

                ReadDataWord(ref data);
                break;
            case 1:
                data = (ushort)((data & 0xFF00) | _error);
                break;
            case 2:
                data = (ushort)((data & 0xFF00) | (IsHob() ? _sectorCountHob : _sectorCount));
                break;
            case 3:
                data = (ushort)((data & 0xFF00) | (IsHob() ? _sectorNumberHob : _sectorNumber));
                break;
            case 4:
                data = (ushort)((data & 0xFF00) | (IsHob() ? _cylinderLowHob : _cylinderLow));
                break;
            case 5:
                data = (ushort)((data & 0xFF00) | (IsHob() ? _cylinderHighHob : _cylinderHigh));
                break;
            case 6:
                data = (ushort)((data & 0xFF00) | _deviceHead);
                break;
            case 7:
                data = DeviceSelected() ? (ushort)((data & 0xFF00) | CalculateStatus()) : (ushort)(data & 0xFF00);
                if (DeviceSelected())
                {
                    SetIrq(false);
                }

                break;
        }

        return data;
    }

    private void ReadDataWord(ref ushort data)
    {
        int size = !_eightBitDataTransfers ? 2 : 1;
        if (_bufferOffsetInt < _buffer.Length)
        {
            byte low = _buffer[_bufferOffsetInt];
            data = (ushort)((data & 0xFF00) | low);
            if (size == 2 && _bufferOffsetInt + 1 < _buffer.Length)
            {
                data = (ushort)((data & 0x00FF) | (_buffer[_bufferOffsetInt + 1] << 8));
            }
        }

        _bufferOffsetInt += size;
        if (_bufferOffsetInt >= _bufferSize)
        {
            ReadBufferEmpty();
        }
    }

    private void ReadBufferEmpty()
    {
        _bufferOffsetInt = 0;
        _status &= unchecked((byte)~StatusDrq);
        SetDmarq(false);
        FillBuffer();
    }

    private void FillBuffer()
    {
        switch (_commandCode)
        {
            case CommandPacket:
                if (_bufferSize >= _dataSize)
                {
                    _bufferSize = _dataSize & ~1;
                }
                else
                {
                    if ((_bufferSize & 1) != 0)
                    {
                        _bufferSize--;
                    }

                    if (_bufferSize % _sectorBytes != 0)
                    {
                        _bufferSize -= _bufferSize % _sectorBytes;
                    }
                }

                _cylinderLow = (byte)_bufferSize;
                _cylinderHigh = (byte)(_bufferSize >> 8);
                if (_bufferSize > 0)
                {
                    ReadData(_buffer, _bufferSize);
                    _dataSize -= _bufferSize;
                    _status |= StatusDrq;
                    _sectorCount = InterruptReasonIo;
                    if ((_feature & 0x01) != 0)
                    {
                        SetDmarq(true);
                    }
                    else
                    {
                        SetIrq(true);
                    }
                }
                else
                {
                    _sectorCount = InterruptReasonIo | InterruptReasonCd;
                    _status |= StatusDrdy;
                    SetIrq(true);
                }

                break;
            case CommandIdentifyPacketDevice:
                _cylinderLow = 0;
                _cylinderHigh = 0;
                _status |= StatusDrdy;
                _sectorCount = InterruptReasonIo | InterruptReasonCd;
                break;
        }
    }

    private void WaitBuffer()
    {
        if (_bufferSize >= _dataSize)
        {
            _bufferSize = _dataSize;
        }
        else if ((_bufferSize & 1) != 0)
        {
            _bufferSize--;
        }

        _cylinderLow = (byte)_bufferSize;
        _cylinderHigh = (byte)(_bufferSize >> 8);
        if (_bufferSize > 0)
        {
            _status |= StatusDrq;
            _sectorCount = 0;
            if ((_feature & 0x01) != 0)
            {
                SetDmarq(true);
            }
            else
            {
                SetIrq(true);
            }
        }
        else
        {
            _sectorCount = InterruptReasonIo | InterruptReasonCd;
            _status |= StatusDrdy;
            SetIrq(true);
        }
    }

    private void InternalWriteCs0(uint offset, ushort data)
    {
        if ((_status & StatusDrq) != 0 && offset != 0 && (offset != 6 || data != _deviceHead))
        {
            _busyTimer.Cancel();
            _status &= unchecked((byte)~StatusBsy);
            _status &= unchecked((byte)~StatusDrq);
            SetDmarq(false);
            _status |= StatusErr;
            _error = ErrorAbort;
        }

        if ((_status & StatusBsy) != 0 && !(IsPacketDevice() && offset == 7 && (data & 0xFF) == CommandDeviceReset))
        {
            return;
        }

        if (_dmack != 0)
        {
            return;
        }

        switch (offset)
        {
            case 0:
                if (!DeviceSelected())
                {
                    break;
                }

                if ((_status & StatusDrq) != 0)
                {
                    WriteDataWord(data);
                }

                break;
            case 1:
                _feature = (byte)data;
                break;
            case 2:
                _sectorCountHob = _sectorCount;
                _sectorCount = (byte)data;
                break;
            case 3:
                _sectorNumberHob = _sectorNumber;
                _sectorNumber = (byte)data;
                break;
            case 4:
                _cylinderLowHob = _cylinderLow;
                _cylinderLow = (byte)data;
                break;
            case 5:
                _cylinderHighHob = _cylinderHigh;
                _cylinderHigh = (byte)data;
                break;
            case 6:
                {
                    bool driveChanged = ((_deviceHead ^ data) & DeviceHeadDrv) != 0;
                    _deviceHead = (byte)data;
                    if (driveChanged)
                    {
                        UpdateIrq();
                    }

                    break;
                }

            case 7:
                if (DeviceSelected() || _commandCode == CommandDiagnostic)
                {
                    _commandCode = (byte)data;
                    _bufferOffsetInt = 0;
                    _status &= unchecked((byte)~StatusErr);
                    _error = ErrorNone;
                    SetIrq(false);
                    SetDasp(false);
                    Trace?.Invoke(FormattableString.Invariant($"ATA command 0x{_commandCode:X2}"));
                    ProcessCommand();
                    if (IsPacketDevice())
                    {
                        if (_commandCode == CommandDeviceReset || _commandCode == CommandDiagnostic)
                        {
                            _status &= unchecked((byte)~StatusDrdy);
                        }
                        else if (_commandCode != CommandPacket && _isReady)
                        {
                            _status |= StatusDrdy;
                        }
                    }
                }

                break;
        }
    }

    private void WriteDataWord(ushort data)
    {
        _buffer[_bufferOffsetInt++] = (byte)data;
        if (!_eightBitDataTransfers && _bufferOffsetInt < _buffer.Length)
        {
            _buffer[_bufferOffsetInt++] = (byte)(data >> 8);
        }

        if (_bufferOffsetInt >= _bufferSize)
        {
            WriteBufferFull();
        }
    }

    private void WriteBufferFull()
    {
        _bufferOffsetInt = 0;
        _status &= unchecked((byte)~StatusDrq);
        SetDmarq(false);
        ProcessBuffer();
    }

    private void ProcessCommand()
    {
        _packet = false;
        switch (_commandCode)
        {
            case CommandDeviceReset:
                SoftReset();
                break;
            case CommandRecalibrate:
                _status |= StatusDrdy;
                SetIrq(true);
                break;
            case CommandPacket:
                _status |= StatusDrq;
                _sectorCount = InterruptReasonCd;
                _packet = true;
                _bufferSize = (_identifyBuffer[0] & 3) == 1 ? 16 : 12;
                if (((_identifyBuffer[0] >> 5) & 3) == 1)
                {
                    SetIrq(true);
                }

                break;
            case CommandIdentifyPacketDevice:
                CopyIdentifyBuffer();
                _bufferSize = 512;
                _error = 0;
                _cylinderLow = (byte)(_bufferSize & 0xFF);
                _cylinderHigh = (byte)(_bufferSize >> 8);
                _status |= StatusDrq;
                _sectorCount = InterruptReasonIo;
                SetIrq(true);
                break;
            case CommandIdentifyDevice:
                Signature();
                _status |= StatusDrdy;
                _status |= StatusErr;
                _error = ErrorAbort;
                SetIrq(true);
                break;
            case CommandIdleImmediate:
                _status |= StatusDrdy;
                SetIrq(true);
                break;
            case CommandCheckPowerMode:
                _status |= StatusDrdy;
                _sectorCount = 0xFF;
                SetIrq(true);
                break;
            case CommandDiagnostic:
            case CommandSetFeatures:
            case CommandCacheFlush:
                StartBusy(M2Timing.FromMicroseconds(10), Cr589BusyParameter.Command);
                break;
            default:
                _status |= StatusErr | StatusDrdy;
                _error = ErrorAbort;
                SetIrq(true);
                break;
        }
    }

    private void CopyIdentifyBuffer()
    {
        for (int word = 0; word < 256; word++)
        {
            _buffer[(word * 2) + 1] = (byte)(_identifyBuffer[word] >> 8);
            _buffer[word * 2] = (byte)_identifyBuffer[word];
        }
    }

    private void FinishedCommand()
    {
        switch (_commandCode)
        {
            case CommandDiagnostic:
                if (_csel == 0)
                {
                    SetIrq(true);
                }

                break;
            case CommandSetFeatures:
                if (!SetFeatures())
                {
                    _status |= StatusErr;
                    _error = ErrorAbort;
                }

                SetIrq(true);
                break;
            case CommandCacheFlush:
                SetIrq(true);
                break;
        }
    }

    private bool SetFeatures()
    {
        switch (_feature)
        {
            case SetFeaturesEnable8Bit:
                _eightBitDataTransfers = true;
                return true;
            case SetFeaturesDisable8Bit:
                _eightBitDataTransfers = false;
                return true;
            case SetFeaturesDisableRevert:
                _revertToDefaults = false;
                return true;
            case SetFeaturesEnableRevert:
                _revertToDefaults = true;
                return true;
            case SetFeaturesTransferMode:
                return SetTransferMode();
            case SetFeaturesEnableEcc:
            case SetFeaturesEnableRetries:
            case SetFeaturesDisableReadLookAhead:
            case SetFeaturesEnableReadLookAhead:
                return true;
            default:
                return false;
        }
    }

    private bool SetTransferMode()
    {
        byte transferType = (byte)(_sectorCount & 0xF8);
        switch (transferType)
        {
            case 0x00:
                return (_sectorCount & 7) <= 1;
            case 0x08:
                {
                    int value = _sectorCount & 7;
                    if (value <= 2)
                    {
                        return true;
                    }

                    if (((_identifyBuffer[64] >> (value - 3)) & 1) != 0)
                    {
                        ClearDmaModes();
                        return true;
                    }

                    return false;
                }

            case 0x10:
                return SetDmaMode(62);
            case 0x20:
                return SetDmaMode(63);
            case 0x40:
                return SetDmaMode(88);
            default:
                return false;
        }
    }

    private bool SetDmaMode(int word)
    {
        int shift = _sectorCount & 7;
        if (((_identifyBuffer[word] >> shift) & 1) != 0)
        {
            ClearDmaModes();
            _identifyBuffer[word] |= (ushort)(0x100 << shift);
            return true;
        }

        return false;
    }

    private void ClearDmaModes()
    {
        _identifyBuffer[62] &= 0xFF;
        _identifyBuffer[63] &= 0xFF;
        _identifyBuffer[88] &= 0xFF;
    }

    private void ProcessBuffer()
    {
        if (_packet)
        {
            _error = 0;
            SetCommand(_buffer, _bufferSize);
            ExecCommand();
            _dataSize = _transferLength;
            if (_statusCode == ScsiCheckCondition)
            {
                _status |= StatusErr;
                _error |= (byte)(_senseKey << 4);
            }

            _bufferSize = (_cylinderHigh << 8) | _cylinderLow;
            if (_bufferSize == 0xFFFF)
            {
                _bufferSize = 0xFFFE;
            }

            if (_bufferSize > AtapiBufferLength || _bufferSize == 0)
            {
                _bufferSize = AtapiBufferLength;
            }

            switch (_phase)
            {
                case M2ScsiPhase.DataOut:
                    WaitBuffer();
                    break;
                case M2ScsiPhase.DataIn:
                    FillBuffer();
                    break;
                default:
                    _cylinderLow = 0;
                    _cylinderHigh = 0;
                    _sectorCount = InterruptReasonIo | InterruptReasonCd;
                    _status |= StatusDrdy;
                    SetIrq(true);
                    break;
            }

            _packet = false;
        }
        else
        {
            switch (_commandCode)
            {
                case CommandPacket:
                    WriteData(_buffer, _bufferSize);
                    _dataSize -= _bufferSize;
                    WaitBuffer();
                    break;
            }
        }
    }
    private int _transferLength;

    private void SetCommand(byte[] buffer, int length)
    {
        int copy = Math.Min(length, _command.Length);
        Array.Clear(_command);
        Array.Copy(buffer, _command, copy);
        _commandLength = copy;
        _phase = M2ScsiPhase.Command;
        PacketCommandCount++;
        LastPacketOpcode = _command[0];
        if (Trace is not null)
        {
            Trace(FormattableString.Invariant(
                $"ATAPI command {_command[0]:X2} {_command[1]:X2} {_command[2]:X2} {_command[3]:X2} {_command[4]:X2} {_command[5]:X2} {_command[6]:X2} {_command[7]:X2} {_command[8]:X2} {_command[9]:X2} {_command[10]:X2} {_command[11]:X2}"));
        }
    }

    private void ExecCommand()
    {
        switch (_command[0])
        {
            case CommandInquiry:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = SCSILengthFromU8(_command[4]);
                break;
            case CommandWriteBuffer:
                _bufferOffsetFirmware = (int)GetU24Be(_command, 3);
                _phase = M2ScsiPhase.DataOut;
                _statusCode = ScsiGood;
                _transferLength = (int)GetU24Be(_command, 6);
                break;
            case CommandReadBuffer:
                _bufferOffsetFirmware = (int)GetU24Be(_command, 3);
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = (int)GetU24Be(_command, 6);
                break;
            case CommandFirmwareDownload:
                _phase = M2ScsiPhase.DataOut;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 7);
                break;
            case CommandReadDiscStructure:
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiCheckCondition;
                _senseKey = SenseKeyIllegalRequest;
                _senseAsc = 0x20;
                _senseAscq = 0;
                _transferLength = 0;
                break;
            default:
                ExecMmcCommand();
                break;
        }
    }

    private void ExecMmcCommand()
    {
        if (_command[0] == CommandRequestSense && _audioSense != PlusSenseNone && _senseKey == SenseKeyNoSense && _senseAsc == 0 && _senseAscq == 0)
        {
            if (_audioSense == PlusSenseInProgress && !_audioPlaying)
            {
                _audioSense = PlusSenseCompleted;
            }

            _senseKey = SenseKeyNoSense;
            _senseAsc = (byte)(_audioSense >> 8);
            _senseAscq = _audioSense;
            if (_audioSense != PlusSenseInProgress)
            {
                _audioSense = 0;
            }
        }

        switch (_command[0])
        {
            case CommandInquiry:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = Math.Min(SCSILengthFromU8(_command[4]), 36);
                break;
            case CommandModeSelect6:
                _phase = M2ScsiPhase.DataOut;
                _statusCode = ScsiGood;
                _transferLength = SCSILengthFromU8(_command[4]);
                break;
            case CommandModeSense6:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = SCSILengthFromU8(_command[4]);
                break;
            case CommandStartStopUnit:
                AbortAudio();
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandPreventAllow:
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandReadCapacity:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = 8;
                break;
            case CommandReadDiscStructure:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 8);
                break;
            case CommandRead10:
            case CommandRead12:
                ExecReadData();
                break;
            case CommandReadSubChannel:
                if (!_disc.Exists)
                {
                    _phase = M2ScsiPhase.Status;
                    _statusCode = ScsiCheckCondition;
                    _transferLength = 0;
                    break;
                }

                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 7);
                break;
            case CommandReadToc:
                ExecReadToc();
                break;
            case CommandPlayAudio10:
                ExecPlayAudio10();
                break;
            case CommandPlayAudioMsf:
                ExecPlayAudioMsf();
                break;
            case CommandPlayAudioTrackIndex:
                ExecPlayAudioTrackIndex();
                break;
            case CommandPauseResume:
                PauseAudio((_command[8] & 0x01) == 0);
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandStopPlayScan:
                _lastLba = _audioCurrentLba;
                AbortAudio();
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandModeSelect10:
                _phase = M2ScsiPhase.DataOut;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 7);
                break;
            case CommandModeSense10:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 7);
                break;
            case CommandPlayAudio12:
                ExecPlayAudio12();
                break;
            case CommandSetCdSpeed:
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandMechanismStatus:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 8);
                break;
            case CommandReadCd:
                ExecReadCd();
                break;
            case CommandSeek10:
                _lba = GetU32Be(_command, 2);
                AbortAudio();
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            default:
                ExecSpcCommand();
                break;
        }
    }

    private void ExecSpcCommand()
    {
        switch (_command[0])
        {
            case CommandTestUnitReady:
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case CommandRequestSense:
                _phase = M2ScsiPhase.DataIn;
                _statusCode = ScsiGood;
                _transferLength = _command[4] == 0 ? 4 : Math.Min((int)_command[4], 18);
                break;
            case 0x01: // RECALIBRATE
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
            case 0x1D: // SEND DIAGNOSTIC
                _phase = M2ScsiPhase.DataOut;
                _statusCode = ScsiGood;
                _transferLength = GetU16Be(_command, 3);
                break;
            default:
                _phase = M2ScsiPhase.Status;
                _statusCode = ScsiGood;
                _transferLength = 0;
                break;
        }
    }

    private void ExecReadData()
    {
        if (!_disc.Exists)
        {
            _phase = M2ScsiPhase.Status;
            _statusCode = ScsiCheckCondition;
            _transferLength = 0;
            return;
        }

        if (_command[0] == CommandRead10)
        {
            _lba = GetU32Be(_command, 2);
            _blocks = GetU16Be(_command, 7);
        }
        else
        {
            _lba = GetU32Be(_command, 2);
            _blocks = GetU24Be(_command, 7);
        }

        if (_numSubblocks > 1)
        {
            _curSubblock = _lba % _numSubblocks;
            _lba /= _numSubblocks;
        }
        else
        {
            _curSubblock = 0;
        }

        long transfer = _blocks * _sectorBytes;
        if (transfer > int.MaxValue)
        {
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = SenseAscIllegalFieldInCdb;
            _senseAscq = 0;
            _phase = M2ScsiPhase.Status;
            _statusCode = ScsiCheckCondition;
            _transferLength = 0;
            return;
        }

        AbortAudio();
        _phase = M2ScsiPhase.DataIn;
        _statusCode = ScsiGood;
        _transferLength = (int)transfer;
    }

    private void ExecReadToc()
    {
        if (!_disc.Exists)
        {
            _phase = M2ScsiPhase.Status;
            _statusCode = ScsiCheckCondition;
            _transferLength = 0;
            return;
        }

        int length;
        int format = _command[2] & 0xF;
        if (format == 0)
        {
            format = (_command[9] >> 6) & 3;
        }

        switch (format)
        {
            case 0:
                length = 4 + (8 * TocTracks());
                break;
            case 1:
                length = 4 + 8;
                break;
            case 2:
                length = 4 + (11 * (_disc.LastTrack + 3));
                break;
            case 5:
                length = 4;
                break;
            default:
                length = 0;
                break;
        }

        int allocationLength = GetU16Be(_command, 7);
        if (length > allocationLength)
        {
            length = allocationLength;
        }

        AbortAudio();
        _phase = M2ScsiPhase.DataIn;
        _statusCode = ScsiGood;
        _transferLength = length;
    }

    private int TocTracks()
    {
        int startTrack = _command[6];
        int endTrack = _disc.LastTrack;
        if (startTrack == 0)
        {
            return endTrack + 1;
        }

        if (startTrack <= endTrack)
        {
            return (endTrack - startTrack) + 2;
        }

        if (startTrack <= 0xAA)
        {
            return 1;
        }

        return 0;
    }

    private void ExecPlayAudio10()
    {
        if (!_disc.Exists)
        {
            _phase = M2ScsiPhase.Status;
            _statusCode = ScsiCheckCondition;
            _transferLength = 0;
            return;
        }

        _lba = GetU32Be(_command, 2);
        _blocks = GetU16Be(_command, 7);
        if (_lba == 0xFFFF_FFFF)
        {
            _lba = _audioCurrentLba;
        }

        if (_lba == 0)
        {
            _lba = _disc.GetTrackType(0) == M2TrackType.Audio ? _disc.GetTrackStart(0) : 150;
        }

        int track = (int)_disc.GetTrack(_lba);
        if (_disc.GetTrackType(track) == M2TrackType.Audio)
        {
            StartAudio(_lba, _blocks);
            _audioSense = PlusSenseInProgress;
        }
        else
        {
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x64;
            _senseAscq = 0;
        }

        _phase = M2ScsiPhase.Status;
        _statusCode = ScsiGood;
        _transferLength = 0;
    }

    private void ExecPlayAudioMsf()
    {
        _phase = M2ScsiPhase.Status;
        _transferLength = 0;
        if (!_disc.Exists)
        {
            _statusCode = ScsiCheckCondition;
            return;
        }

        uint msfStart = GetU24Be(_command, 3);
        uint msfEnd = GetU24Be(_command, 6);
        if (msfStart == 0xFFFFFF)
        {
            _lba = _audioCurrentLba;
            msfStart = ToMsf((int)_lba);
        }

        _lba = MsfToLba(msfStart);
        uint endLba = MsfToLba(msfEnd);
        _blocks = endLba >= _lba ? endLba - _lba : 0;
        if (_lba == 0)
        {
            _lba = _disc.GetTrackType(0) == M2TrackType.Audio ? _disc.GetTrackStart(0) : 150;
        }

        int track = (int)_disc.GetTrack(_lba);
        if (msfStart == msfEnd)
        {
            _statusCode = ScsiGood;
            _audioSense = 0;
        }
        else if (msfStart > msfEnd)
        {
            _statusCode = ScsiCheckCondition;
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x24;
            _senseAscq = 0;
        }
        else if (_disc.GetTrackType(track) != M2TrackType.Audio)
        {
            _statusCode = ScsiCheckCondition;
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x64;
            _senseAscq = 0;
        }
        else
        {
            StartAudio(_lba, _blocks);
            _statusCode = ScsiGood;
            _audioSense = PlusSenseInProgress;
        }
    }

    private void ExecPlayAudioTrackIndex()
    {
        _phase = M2ScsiPhase.Status;
        _transferLength = 0;
        if (!_disc.Exists)
        {
            _statusCode = ScsiCheckCondition;
            return;
        }

        if (_command[4] > _command[7])
        {
            _statusCode = ScsiCheckCondition;
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x24;
            _senseAscq = 0;
            return;
        }

        int endTrack = _disc.LastTrack;
        if (endTrack > _command[7])
        {
            endTrack = _command[7];
        }

        if (_command[4] != _command[7] && _command[5] != _command[8])
        {
            if (_command[8] <= 1)
            {
                endTrack--;
            }

            if (_sotc != 0)
            {
                endTrack = _command[4];
            }
        }

        int startTrack = _command[4] - 1;
        if (startTrack < 0)
        {
            startTrack = 0;
        }

        _lba = _disc.GetTrackStart((uint)startTrack);
        _blocks = _disc.GetTrackStart((uint)Math.Max(endTrack, 1)) - _lba;
        int track = (int)_disc.GetTrack(_lba);
        if (_disc.GetTrackType(track) == M2TrackType.Audio)
        {
            StartAudio(_lba, _blocks);
            _audioSense = PlusSenseInProgress;
            _statusCode = ScsiGood;
        }
        else
        {
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x64;
            _senseAscq = 0;
            _statusCode = ScsiCheckCondition;
        }
    }

    private void ExecPlayAudio12()
    {
        if (!_disc.Exists)
        {
            _phase = M2ScsiPhase.Status;
            _statusCode = ScsiCheckCondition;
            _transferLength = 0;
            return;
        }

        _lba = GetU32Be(_command, 2);
        _blocks = GetU32Be(_command, 6);
        if (_lba == 0xFFFF_FFFF)
        {
            _lba = _audioCurrentLba;
        }

        if (_lba == 0)
        {
            _lba = _disc.GetTrackType(0) == M2TrackType.Audio ? _disc.GetTrackStart(0) : 150;
        }

        int track = (int)_disc.GetTrack(_lba);
        if (_disc.GetTrackType(track) == M2TrackType.Audio)
        {
            StartAudio(_lba, _blocks);
            _audioSense = PlusSenseInProgress;
        }
        else
        {
            _senseKey = SenseKeyIllegalRequest;
            _senseAsc = 0x64;
            _senseAscq = 0;
        }

        _phase = M2ScsiPhase.Status;
        _statusCode = ScsiGood;
        _transferLength = 0;
    }

    private void ExecReadCd()
    {
        _phase = M2ScsiPhase.Status;
        _transferLength = 0;
        if (!_disc.Exists)
        {
            _statusCode = ScsiCheckCondition;
            return;
        }

        _lba = GetU32Be(_command, 2);
        _blocks = GetU24Be(_command, 6);
        _readCdFlags = _command[9];
        _phase = M2ScsiPhase.DataIn;
        _statusCode = ScsiGood;
        _transferLength = 0;
        long transfer = 0;
        int expectedSectorType = (_command[1] >> 2) & 0x07;
        M2TrackType? lastTrackType = null;
        byte lastReadCdFlags = 0;
        for (uint offset = 0; offset < _blocks; offset++)
        {
            uint lba = unchecked(_lba + offset);
            int track = (int)_disc.GetTrack(lba);
            M2TrackType type = _disc.GetTrackType(track);
            if (lastTrackType is { } previous
                && (previous == M2TrackType.Audio) != (type == M2TrackType.Audio))
            {
                FailReadCd(SenseAscIllegalModeForThisTrack);
                return;
            }

            int mode2Form = ReadMode2Form(lba, type);
            if (expectedSectorType != 0 && !MatchesExpectedSectorType(expectedSectorType, type, mode2Form))
            {
                FailReadCd(SenseAscIllegalModeForThisTrack);
                return;
            }

            if (_readCdFlags == 0)
            {
                lastTrackType = type;
                continue;
            }

            int readFlags = _readCdFlags & 0xF8;
            if (type == M2TrackType.Audio)
            {
                readFlags = readFlags != 0 ? ReadCdFieldUserData : 0;
            }

            bool illegalCombo = IsIllegalReadCdCombo(readFlags);
            if (!illegalCombo
                && ((type is M2TrackType.Mode2Form1 or M2TrackType.Mode2Form2) || mode2Form > 0))
            {
                illegalCombo = readFlags == (ReadCdFieldHeader | ReadCdFieldUserData)
                    || readFlags == (ReadCdFieldHeader | ReadCdFieldUserData | ReadCdFieldEcc)
                    || readFlags == (ReadCdFieldSync | ReadCdFieldHeader | ReadCdFieldUserData)
                    || readFlags == (ReadCdFieldSync | ReadCdFieldHeader | ReadCdFieldUserData | ReadCdFieldEcc);
            }

            if (type is M2TrackType.Mode1 or M2TrackType.Mode1Raw)
            {
                if (readFlags != ReadCdFieldSubheader)
                {
                    readFlags &= ~ReadCdFieldSubheader;
                }
            }
            else if (type == M2TrackType.Mode2)
            {
                readFlags &= ~ReadCdFieldEcc;
                if (readFlags != ReadCdFieldSubheader)
                {
                    readFlags &= ~ReadCdFieldSubheader;
                }
            }
            else if (type == M2TrackType.Mode2Form2 || mode2Form == 2)
            {
                readFlags &= ~ReadCdFieldEcc;
            }

            if (illegalCombo || (lastTrackType is not null && readFlags != lastReadCdFlags))
            {
                FailReadCd(SenseAscIllegalFieldInCdb);
                return;
            }

            int c2ErrorCodes = (_readCdFlags >> 1) & 0x03;
            bool requestedC2 = c2ErrorCodes == 1;
            bool requestedC2Block = c2ErrorCodes == 2;
            if (requestedC2 || requestedC2Block)
            {
                transfer += 294;
            }

            if (requestedC2Block)
            {
                transfer += 2;
            }

            bool userData = (readFlags & ReadCdFieldUserData) != 0;
            bool header = (readFlags & ReadCdFieldHeader) != 0;
            bool subheader = (readFlags & ReadCdFieldSubheader) != 0;
            bool sync = (readFlags & ReadCdFieldSync) != 0;
            bool ecc = (readFlags & ReadCdFieldEcc) != 0;
            if (type == M2TrackType.Audio)
            {
                if (userData)
                {
                    transfer += 2352;
                }
            }
            else if (type is M2TrackType.Mode1 or M2TrackType.Mode1Raw)
            {
                if (sync)
                {
                    transfer += 12;
                }

                if (header)
                {
                    transfer += 4;
                }

                if (userData)
                {
                    transfer += 2048;
                }

                if (ecc)
                {
                    transfer += 288;
                }
            }
            else if (type == M2TrackType.Mode2)
            {
                if (sync)
                {
                    transfer += 12;
                }

                if (header)
                {
                    transfer += 4;
                }

                if (userData)
                {
                    transfer += 2336;
                }
            }
            else if (type == M2TrackType.Mode2Form1 || mode2Form == 1)
            {
                if (sync)
                {
                    transfer += 12;
                }

                if (header)
                {
                    transfer += 4;
                }

                if (subheader)
                {
                    transfer += 8;
                }

                if (userData)
                {
                    transfer += 2048;
                }

                if (ecc)
                {
                    transfer += 280;
                }
            }
            else if (type == M2TrackType.Mode2Form2 || mode2Form == 2)
            {
                if (sync)
                {
                    transfer += 12;
                }

                if (header)
                {
                    transfer += 4;
                }

                if (subheader)
                {
                    transfer += 8;
                }

                if (userData)
                {
                    transfer += 2328;
                }
            }

            if (transfer > int.MaxValue)
            {
                FailReadCd(SenseAscIllegalFieldInCdb);
                return;
            }

            lastTrackType = type;
            lastReadCdFlags = (byte)readFlags;
        }

        _readCdFlags = (byte)(lastReadCdFlags | (_readCdFlags & ~0xF8));
        _curSubblock = 0;
        _phase = M2ScsiPhase.DataIn;
        _statusCode = ScsiGood;
        _transferLength = (int)transfer;
    }

    private void FailReadCd(byte senseAsc)
    {
        _senseKey = SenseKeyIllegalRequest;
        _senseAsc = senseAsc;
        _senseAscq = 0;
        _phase = M2ScsiPhase.Status;
        _statusCode = ScsiCheckCondition;
        _transferLength = 0;
    }

    private int ReadMode2Form(uint lba, M2TrackType type)
    {
        if (type == M2TrackType.Mode2Raw)
        {
            return _disc.ReadRawSector(lba, _scratch)
                ? ((_scratch[0x12] >> 5) & 1) + 1
                : 0;
        }

        if (type == M2TrackType.Mode2FormMix)
        {
            return _disc.ReadRawSector(lba, _scratch)
                ? ((_scratch[2] >> 5) & 1) + 1
                : 0;
        }

        return type switch
        {
            M2TrackType.Mode2Form1 => 1,
            M2TrackType.Mode2Form2 => 2,
            _ => 0,
        };
    }

    private static bool MatchesExpectedSectorType(int expected, M2TrackType type, int mode2Form)
    {
        return expected switch
        {
            1 => type == M2TrackType.Audio,
            2 => type is M2TrackType.Mode1 or M2TrackType.Mode1Raw,
            3 => type == M2TrackType.Mode2,
            4 => type == M2TrackType.Mode2Form1 || mode2Form == 1,
            5 => type == M2TrackType.Mode2Form2 || mode2Form == 2,
            _ => true,
        };
    }

    private static bool IsIllegalReadCdCombo(int flags)
    {
        return flags == (ReadCdFieldHeader | ReadCdFieldEcc)
            || flags == (ReadCdFieldSubheader | ReadCdFieldEcc)
            || flags == (ReadCdFieldHeader | ReadCdFieldSubheader | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldUserData)
            || flags == (ReadCdFieldSync | ReadCdFieldUserData | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldHeader | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldSubheader)
            || flags == (ReadCdFieldSync | ReadCdFieldSubheader | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldSubheader | ReadCdFieldUserData)
            || flags == (ReadCdFieldSync | ReadCdFieldSubheader | ReadCdFieldUserData | ReadCdFieldEcc)
            || flags == (ReadCdFieldSync | ReadCdFieldHeader | ReadCdFieldSubheader | ReadCdFieldEcc);
    }

    private void ReadData(byte[] data, int dataLength)
    {
        switch (_command[0])
        {
            case CommandInquiry:
                Array.Clear(data, 0, dataLength);
                ReadMmcData(data, dataLength);
                WriteAscii(data.AsSpan(8, 28), _download ? "MATSHITA CD98Q4 DOWNLOADGS0N" : System.Text.Encoding.ASCII.GetString(_firmware, FirmwareIdentityOffset, 28));
                break;
            case CommandReadBuffer:
                {
                    int writable = Math.Min(Math.Max(0, dataLength), data.Length);
                    if (writable > 0)
                    {
                        Array.Clear(data, 0, writable);
                    }

                    if (_bufferOffsetFirmware >= 0 && _bufferOffsetFirmware < _firmware.Length && writable > 0)
                    {
                        int count = Math.Min(writable, _firmware.Length - _bufferOffsetFirmware);
                        if (count > 0)
                        {
                            Array.Copy(_firmware, _bufferOffsetFirmware, data, 0, count);
                        }
                    }

                    _bufferOffsetFirmware = AdvanceFirmwareOffset(_bufferOffsetFirmware, dataLength);
                    break;
                }
            default:
                ReadMmcData(data, dataLength);
                break;
        }
    }

    private void ReadMmcData(byte[] data, int dataLength)
    {
        switch (_command[0])
        {
            case CommandInquiry:
                data[0] = 0x05;
                data[1] = 0x80;
                data[2] = 0x05;
                data[3] = 0x02;
                data[4] = 0x1F;
                WriteAscii(data.AsSpan(8, 28), "MAME    Virtual CDROM   1.0 ");
                break;
            case CommandReadCapacity:
                PutU32Be(data, 0, _disc.TotalSectors > 0 ? _disc.TotalSectors - 1 : 0);
                data[4] = 0;
                data[5] = 0;
                PutU16Be(data, 6, _sectorBytes);
                break;
            case CommandRead10:
            case CommandRead12:
                ReadSectors(data, dataLength);
                break;
            case CommandMechanismStatus:
                {
                    uint transferLength = GetU16Be(_command, 8);
                    Array.Clear(data, 0, (int)Math.Min(transferLength, (uint)data.Length));
                    byte[] header = new byte[8];
                    PutU24Be(header, 2, _lastLba);
                    if (_audioPlaying)
                    {
                        _lastLba = _audioCurrentLba;
                        header[1] |= 1 << 5;
                    }

                    Array.Copy(header, 0, data, 0, Math.Min(header.Length, (int)transferLength));
                    break;
                }

            case CommandReadCd:
                ReadReadCdData(data, dataLength);
                break;
            case CommandReadSubChannel:
                ReadSubChannel(data);
                break;
            case CommandReadToc:
                ReadToc(data, dataLength);
                break;
            case CommandModeSense6:
            case CommandModeSense10:
                ReadModeSense(data);
                break;
            case CommandReadDiscStructure:
                data[0] = 0;
                data[1] = 0;
                data[2] = 0;
                data[3] = 0;
                break;
            default:
                ReadSpcData(data);
                break;
        }
    }

    private void ReadSectors(byte[] data, int dataLength)
    {
        int index = 0;
        int remaining = dataLength;
        while (remaining > 0 && _blocks > 0)
        {
            if (!_disc.ReadUserData(_lba, _scratch))
            {
                return;
            }

            int copy = Math.Min(_sectorBytes, Math.Min(remaining, data.Length - index));
            if (copy > 0)
            {
                int offset = (int)_curSubblock * _sectorBytes;
                if (offset < 2048)
                {
                    Array.Copy(_scratch, offset, data, index, Math.Min(copy, 2048 - offset));
                }
            }

            index += _sectorBytes;
            remaining -= _sectorBytes;
            _curSubblock++;
            if (_curSubblock >= _numSubblocks)
            {
                _curSubblock = 0;
                _lba++;
                _blocks--;
            }

            _lastLba = _lba;
        }
    }

    private void ReadReadCdData(byte[] data, int dataLength)
    {
        int index = 0;
        int remaining = dataLength;
        uint flags = _readCdFlags;
        if (flags == 0)
        {
            int clear = Math.Min(Math.Max(0, dataLength), data.Length);
            if (clear > 0)
            {
                Array.Clear(data, 0, clear);
            }

            return;
        }

        int c2ErrorCodes = (int)((flags >> 1) & 0x03);
        bool requestedC2 = c2ErrorCodes == 1;
        bool requestedC2Block = c2ErrorCodes == 2;
        bool sync = (flags & ReadCdFieldSync) != 0;
        bool header = (flags & ReadCdFieldHeader) != 0;
        bool subheader = (flags & ReadCdFieldSubheader) != 0;
        bool ecc = (flags & ReadCdFieldEcc) != 0;
        bool userData = (flags & ReadCdFieldUserData) != 0;
        int limit = Math.Min(dataLength, data.Length);

        void AppendZeros(int count)
        {
            int writable = Math.Min(count, Math.Max(0, limit - index));
            if (writable > 0)
            {
                Array.Clear(data, index, writable);
            }

            index += count;
            remaining -= count;
        }

        void Append(byte[] source, int sourceOffset, int count)
        {
            int writable = Math.Min(count, Math.Max(0, limit - index));
            if (writable > 0)
            {
                int available = Math.Max(0, Math.Min(count, source.Length - sourceOffset));
                int copy = Math.Min(writable, available);
                if (copy > 0)
                {
                    Array.Copy(source, sourceOffset, data, index, copy);
                }

                if (copy < writable)
                {
                    Array.Clear(data, index + copy, writable - copy);
                }
            }

            index += count;
            remaining -= count;
        }

        byte[] fakeSync = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];
        while (remaining > 0 && _blocks > 0)
        {
            int track = (int)_disc.GetTrack(_lba);
            M2TrackType type = _disc.GetTrackType(track);
            if (!_disc.ReadRawSector(_lba, _scratch))
            {
                return;
            }

            int mode2Form = type switch
            {
                M2TrackType.Mode2Raw => ((_scratch[0x12] >> 5) & 1) + 1,
                M2TrackType.Mode2FormMix => ((_scratch[2] >> 5) & 1) + 1,
                M2TrackType.Mode2Form1 => 1,
                M2TrackType.Mode2Form2 => 2,
                _ => 0,
            };
            int startIndex = index;
            bool syntheticHeader = type is M2TrackType.Mode2
                or M2TrackType.Mode2Form1
                or M2TrackType.Mode2Form2
                or M2TrackType.Mode2FormMix;

            if (sync)
            {
                if (syntheticHeader)
                {
                    Append(fakeSync, 0, 12);
                }
                else
                {
                    Append(_scratch, 0, 12);
                }
            }

            if (header)
            {
                if (syntheticHeader)
                {
                    uint msf = ToMsf((int)_lba);
                    byte[] headerBytes = [(byte)(msf >> 16), (byte)(msf >> 8), (byte)msf, 2];
                    Append(headerBytes, 0, 4);
                }
                else
                {
                    Append(_scratch, 12, 4);
                }
            }

            if (subheader)
            {
                if (type == M2TrackType.Mode2Raw)
                {
                    Append(_scratch, 16, 8);
                }
                else if (type == M2TrackType.Mode2FormMix)
                {
                    Append(_scratch, 0, 8);
                }
                else if (type is M2TrackType.Mode2Form1 or M2TrackType.Mode2Form2)
                {
                    byte[] subheaderBytes = new byte[8];
                    if (type == M2TrackType.Mode2Form2)
                    {
                        subheaderBytes[2] = 0x20;
                        subheaderBytes[6] = 0x20;
                    }

                    Append(subheaderBytes, 0, 8);
                }
            }

            if (userData)
            {
                switch (type)
                {
                    case M2TrackType.Audio:
                        Append(_scratch, 0, 2352);
                        break;
                    case M2TrackType.Mode1:
                    case M2TrackType.Mode1Raw:
                        Append(_scratch, 16, 2048);
                        break;
                    case M2TrackType.Mode2Raw:
                        if (mode2Form == 1)
                        {
                            Append(_scratch, 24, 2048);
                        }
                        else if (mode2Form == 2)
                        {
                            Append(_scratch, 24, 2328);
                        }

                        break;
                    case M2TrackType.Mode2FormMix:
                        if (mode2Form == 1)
                        {
                            Append(_scratch, 8, 2048);
                        }
                        else if (mode2Form == 2)
                        {
                            Append(_scratch, 8, 2328);
                        }

                        break;
                    case M2TrackType.Mode2:
                        Append(_scratch, 0, 2336);
                        break;
                    case M2TrackType.Mode2Form1:
                        Append(_scratch, 0, 2048);
                        break;
                    case M2TrackType.Mode2Form2:
                        Append(_scratch, 0, 2324);
                        AppendZeros(4);
                        break;
                }
            }

            if (ecc)
            {
                if (type is M2TrackType.Mode1 or M2TrackType.Mode1Raw)
                {
                    Append(_scratch, 16 + 2048, 288);
                }
                else if (type == M2TrackType.Mode2Raw && mode2Form == 1)
                {
                    Append(_scratch, 24 + 2048, 280);
                }
                else if (type == M2TrackType.Mode2FormMix && mode2Form == 1)
                {
                    Append(_scratch, 8 + 2048, 280);
                }
                else
                {
                    AppendZeros(280);
                }
            }

            if (requestedC2 || requestedC2Block)
            {
                AppendZeros(294);
            }

            if (requestedC2Block)
            {
                AppendZeros(2);
            }

            _lba++;
            _blocks--;
            _lastLba = _lba;
            if (index == startIndex)
            {
                break;
            }
        }
    }

    private void ReadSubChannel(byte[] data)
    {
        if (_command[3] != 1)
        {
            Array.Clear(data, 0, Math.Min(data.Length, SCSILengthFromU8(_command[8])));
            return;
        }

        bool msf = (_command[1] & 0x02) != 0;
        data[0] = 0x00;
        if (_audioPlaying)
        {
            _lastLba = _audioCurrentLba;
            data[1] = _audioPaused ? PlusSensePaused : PlusSenseInProgress;
        }
        else
        {
            _lastLba = 0;
            data[1] = _audioEndedNormally ? PlusSenseCompleted : PlusSenseNone;
        }

        if ((_command[2] & 0x40) != 0)
        {
            int track = (int)_disc.GetTrack(_lastLba);
            data[2] = 0;
            data[3] = 12;
            data[4] = 0x01;
            data[5] = (byte)_disc.GetAdrControl(track);
            data[6] = (byte)(track + 1);
            data[7] = (byte)M2Disc.GetTrackIndex(_lastLba);
            uint frame = _lastLba;
            if (msf)
            {
                frame = ToMsf((int)frame);
            }

            PutU32Be(data, 8, frame);
            frame = _lastLba - _disc.GetTrackStart((uint)track);
            if (msf)
            {
                frame = ToMsfRaw(frame);
            }

            PutU32Be(data, 12, frame);
        }
        else
        {
            data[2] = 0;
            data[3] = 0;
        }
    }

    private void ReadToc(byte[] data, int dataLength)
    {
        bool msf = (_command[1] & 0x02) != 0;
        int format = _command[2] & 0xF;
        if (format == 0)
        {
            format = (_command[9] >> 6) & 3;
        }

        switch (format)
        {
            case 0:
                {
                    int tracks = TocTracks();
                    int len = 2 + (tracks * 8);
                    int dptr = 0;
                    PutU16Be(data, dptr, len);
                    dptr += 2;
                    data[dptr++] = 1;
                    data[dptr++] = (byte)_disc.LastTrack;
                    int firstTrack = _command[6];
                    if (firstTrack == 0)
                    {
                        firstTrack = 1;
                    }

                    for (int i = 0; i < tracks; i++)
                    {
                        int track = firstTrack + i;
                        int cdromTrack = track - 1;
                        if (i == tracks - 1)
                        {
                            track = 0xAA;
                            cdromTrack = 0xAA;
                        }

                        if (dptr >= dataLength)
                        {
                            break;
                        }

                        data[dptr++] = 0;
                        data[dptr++] = (byte)_disc.GetAdrControl(cdromTrack);
                        data[dptr++] = (byte)track;
                        data[dptr++] = 0;
                        uint tstart = _disc.GetTrackStart((uint)cdromTrack);
                        if (msf)
                        {
                            tstart = ToMsf((int)tstart);
                        }

                        PutU32Be(data, dptr, tstart);
                        dptr += 4;
                    }

                    break;
                }

            case 1:
                {
                    int dptr = 0;
                    PutU16Be(data, dptr, 10);
                    dptr += 2;
                    data[dptr++] = 1;
                    data[dptr++] = 1;
                    data[dptr++] = 0;
                    data[dptr++] = (byte)_disc.GetAdrControl(0);
                    data[dptr++] = 1;
                    data[dptr++] = 0;
                    uint tstart = _disc.GetTrackStart(0);
                    if (msf)
                    {
                        tstart = ToMsf((int)tstart);
                    }

                    PutU32Be(data, dptr, tstart);
                    break;
                }

            case 2:
                {
                    int len = 2 + (11 * (_disc.LastTrack + 3));
                    int dptr = 2;
                    PutU16Be(data, 0, len);
                    data[dptr++] = 1;
                    data[dptr++] = 1;
                    data[dptr++] = 1;
                    data[dptr++] = (byte)_disc.GetAdrControl(0);
                    data[dptr++] = 0;
                    data[dptr++] = 0xA0;
                    PutU24Be(data, dptr, 0);
                    dptr += 3;
                    data[dptr++] = 0;
                    data[dptr++] = 1;
                    data[dptr++] = 0;
                    data[dptr++] = 0;
                    data[dptr++] = 1;
                    data[dptr++] = (byte)_disc.GetAdrControl(_disc.LastTrack - 1);
                    data[dptr++] = 0;
                    data[dptr++] = 0xA1;
                    PutU24Be(data, dptr, 0);
                    dptr += 3;
                    data[dptr++] = 0;
                    data[dptr++] = (byte)_disc.LastTrack;
                    data[dptr++] = 0;
                    data[dptr++] = 0;
                    data[dptr++] = 1;
                    data[dptr++] = (byte)_disc.GetAdrControl(_disc.LastTrack - 1);
                    data[dptr++] = 0;
                    data[dptr++] = 0xA2;
                    PutU24Be(data, dptr, 0);
                    dptr += 3;
                    data[dptr++] = 0;
                    PutU24Be(data, dptr, ToMsf((int)_disc.TotalSectors));
                    dptr += 3;
                    for (int curTrack = 0; curTrack < _disc.LastTrack; curTrack++)
                    {
                        data[dptr++] = 1;
                        data[dptr++] = (byte)_disc.GetAdrControl(curTrack);
                        data[dptr++] = 0;
                        data[dptr++] = (byte)(curTrack + 1);
                        PutU24Be(data, dptr, 0);
                        dptr += 3;
                        data[dptr++] = 0;
                        PutU24Be(data, dptr, ToMsf((int)_disc.GetTrackStart((uint)curTrack)));
                        dptr += 3;
                    }

                    break;
                }

            default:
                data[0] = 0;
                data[1] = 0;
                data[2] = 0;
                data[3] = 0;
                break;
        }
    }

    private void ReadModeSense(byte[] data)
    {
        int length = _command[0] == CommandModeSense6 ? SCSILengthFromU8(_command[4]) : GetU16Be(_command, 7);
        Array.Clear(data, 0, Math.Min(length, data.Length));
        bool dbd = (_command[1] & 0x08) != 0;
        int page = _command[2] & 0x3F;
        int ptr = dbd ? 0 : _command[0] == CommandModeSense6 ? 4 : 8;
        if (page == 0x0E || page == 0x3F)
        {
            data[ptr++] = 0x8E;
            data[ptr++] = 0x0E;
            data[ptr++] = (byte)((1 << 2) | (_sotc << 1));
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 1;
            data[ptr++] = 0xFF;
            data[ptr++] = 2;
            data[ptr++] = 0xFF;
            data[ptr++] = 4;
            data[ptr++] = 0xFF;
            data[ptr++] = 8;
            data[ptr++] = 0xFF;
        }

        if (page == 0x0D || page == 0x3F)
        {
            data[ptr++] = 0x0D;
            data[ptr++] = 6;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 60;
            data[ptr++] = 0;
            data[ptr++] = 75;
        }

        if (page == 0x2A || page == 0x3F)
        {
            data[ptr++] = 0x2A;
            data[ptr++] = 0x14;
            data[ptr++] = 0x00;
            data[ptr++] = 0x00;
            data[ptr++] = (1 << 4) | (1 << 1) | 1;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0x02;
            data[ptr++] = 0xC0;
            data[ptr++] = 0x01;
            data[ptr++] = 0x00;
            data[ptr++] = 0x00;
            data[ptr++] = 0x00;
            data[ptr++] = 0x02;
            data[ptr++] = 0xC0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
            data[ptr++] = 0;
        }

        if (!dbd)
        {
            byte mediumType = _disc.Exists
                ? (_disc.LastTrack >= 1 && _disc.GetTrackType(0) == M2TrackType.Audio ? (byte)0x02 : _disc.LastTrack > 1 ? (byte)0x03 : (byte)0x01)
                : (byte)0x01;
            if (_command[0] == CommandModeSense6)
            {
                data[0] = (byte)(ptr - 1);
                data[1] = mediumType;
                data[2] = 0;
                data[3] = 0;
            }
            else
            {
                PutU16Be(data, 0, ptr - 2);
                data[2] = mediumType;
                data[3] = 0;
            }
        }
    }

    private void ReadSpcData(byte[] data)
    {
        if (_command[0] == CommandRequestSense)
        {
            if (_command[4] == 0)
            {
                data[0] = (byte)(_senseAsc & 0x7F);
                PutU24Be(data, 1, _senseInformation & 0x1FFFFF);
            }
            else
            {
                data[0] = 0x70;
                data[1] = 0;
                data[2] = (byte)(_senseKey & 0xF);
                PutU32Be(data, 3, _senseInformation);
                data[7] = 10;
                data[8] = 0;
                data[9] = 0;
                data[10] = 0;
                data[11] = 0;
                data[12] = _senseAsc;
                data[13] = _senseAscq;
                data[14] = 0;
                data[15] = 0;
                data[16] = 0;
                data[17] = 0;
            }

            _senseKey = SenseKeyNoSense;
            _senseAsc = 0;
            _senseAscq = 0;
            _senseInformation = 0;
        }
    }

    private void WriteData(byte[] data, int dataLength)
    {
        switch (_command[0])
        {
            case CommandWriteBuffer:
                {
                    int count = dataLength - 32;
                    if (count > 0 && _bufferOffsetFirmware >= 0 && _bufferOffsetFirmware < _firmware.Length)
                    {
                        int copy = Math.Min(count, Math.Min(_firmware.Length - _bufferOffsetFirmware, data.Length - 32));
                        if (copy > 0)
                        {
                            Array.Copy(data, 32, _firmware, _bufferOffsetFirmware, copy);
                        }
                    }

                    _bufferOffsetFirmware = AdvanceFirmwareOffset(_bufferOffsetFirmware, dataLength);
                    break;
                }

            case CommandFirmwareDownload:
                {
                    string current = System.Text.Encoding.ASCII.GetString(_firmware, FirmwareIdentityOffset, 28);
                    string received = dataLength >= 28 ? System.Text.Encoding.ASCII.GetString(data, 0, 28) : string.Empty;
                    if (string.Equals(received, current, StringComparison.Ordinal))
                    {
                        _download = true;
                    }
                    else if (string.Equals(received, "MATSHITA CD98Q4 DOWNLOADGS0N", StringComparison.Ordinal))
                    {
                        _download = false;
                    }

                    break;
                }

            default:
                WriteMmcData(data, dataLength);
                break;
        }
    }

    private void WriteMmcData(byte[] data, int dataLength)
    {
        switch (_command[0])
        {
            case CommandModeSelect6:
            case CommandModeSelect10:
                {
                    int len = Math.Min(Math.Max(0, dataLength), data.Length);
                    int headerLength = _command[0] == CommandModeSelect6 ? 4 : 8;
                    if (len < headerLength)
                    {
                        break;
                    }

                    int reserved = _command[0] == CommandModeSelect6 ? data[0] + 1 : GetU16Be(data, 0) + 2;
                    if (dataLength != reserved)
                    {
                        Trace?.Invoke(FormattableString.Invariant($"T10MMC: reserved length={reserved} ({dataLength})"));
                    }

                    int bdlen = _command[0] == CommandModeSelect6 ? data[3] : GetU16Be(data, 6);
                    int ptr = headerLength;
                    if (bdlen == 8 && ptr + 8 <= len)
                    {
                        int blen = (int)GetU24Be(data, ptr + 5);
                        if (blen == 512)
                        {
                            _sectorBytes = 512;
                            _numSubblocks = 4;
                        }
                        else if (blen == 2048)
                        {
                            _sectorBytes = 2048;
                            _numSubblocks = 1;
                        }
                    }

                    ptr += bdlen;
                    while (ptr >= 0 && ptr + 1 < len)
                    {
                        int page = data[ptr] & 0x3F;
                        int pageLen = data[ptr + 1];
                        if (page == 0x0E && ptr + 11 < len)
                        {
                            _sotc = (byte)((data[ptr + 2] >> 1) & 1);
                            _audioVolumeLeft = data[ptr + 9];
                            _audioVolumeRight = data[ptr + 11];
                        }

                        if (pageLen <= 0)
                        {
                            break;
                        }

                        ptr += pageLen + 2;
                    }

                    break;
                }

        }
    }

    private static int AdvanceFirmwareOffset(int offset, int delta)
    {
        if (delta <= 0)
        {
            return offset;
        }

        long next = (long)offset + delta;
        if (next >= FirmwareBufferLength)
        {
            return FirmwareBufferLength;
        }

        return (int)next;
    }

    internal void StartAudio(uint startLba, uint blocks)
    {
        _audioPlaying = true;
        _audioPaused = false;
        _audioEndedNormally = false;
        _audioStartLba = startLba;
        _audioCurrentLba = startLba;
        _audioLengthSectors = blocks;
        _audioElapsedSectors = 0;
        _cddaReadLba = startLba;
        _cddaSectorsRemaining = blocks;
        _cddaSectorOffset = 0;
        _cddaSectorValid = false;
        if (blocks == 0)
        {
            _audioPlaying = false;
            _audioEndedNormally = true;
        }
    }

    /// <summary>Reads the next 44.1 kHz stereo CD-DA frame for the DAC mixer.</summary>
    /// <param name="left">Left signed 16-bit sample, or zero when silent.</param>
    /// <param name="right">Right signed 16-bit sample, or zero when silent.</param>
    internal void ReadCddaFrame(out short left, out short right)
    {
        left = 0;
        right = 0;
        if (!_audioPlaying || _audioPaused)
        {
            return;
        }

        if (_cddaSectorsRemaining == 0)
        {
            _audioPlaying = false;
            _audioEndedNormally = true;
            return;
        }

        if (!_cddaSectorValid)
        {
            Array.Clear(_cddaSectorBuffer);
            if (_disc.Exists && _cddaReadLba < _disc.TotalSectors)
            {
                int track = (int)_disc.GetTrack(_cddaReadLba);
                if (_disc.GetTrackType(track) == M2TrackType.Audio)
                {
                    _disc.ReadRawSector(_cddaReadLba, _cddaSectorBuffer);
                }
            }

            _cddaSectorValid = true;
        }

        int offset = _cddaSectorOffset * 4;
        left = unchecked((short)(_cddaSectorBuffer[offset] | (_cddaSectorBuffer[offset + 1] << 8)));
        right = unchecked((short)(_cddaSectorBuffer[offset + 2] | (_cddaSectorBuffer[offset + 3] << 8)));
        _audioCurrentLba = _cddaReadLba;
        _audioElapsedSectors = _cddaReadLba - _audioStartLba;
        _cddaSectorOffset++;
        if (_cddaSectorOffset >= 588)
        {
            _cddaSectorOffset = 0;
            _cddaSectorValid = false;
            _cddaSectorsRemaining--;
            _cddaReadLba++;
            _audioCurrentLba = _cddaReadLba;
            _audioElapsedSectors = _cddaReadLba - _audioStartLba;
            if (_cddaSectorsRemaining == 0)
            {
                _audioPlaying = false;
                _audioEndedNormally = true;
            }
        }
    }

    private void StopAudio()
    {
        _audioPlaying = false;
        _audioEndedNormally = true;
    }

    private void PauseAudio(bool pause)
    {
        _audioPaused = pause;
    }

    private void AbortAudio()
    {
        if (_audioPlaying)
        {
            StopAudio();
            _audioSense = PlusSenseStoppedError;
        }
    }
}
