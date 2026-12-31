using System;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Behavioral model of the M2 Low-Cost CD (LCCD) drive firmware attached to the CDE serial link.
/// </summary>
/// <remarks>
/// Implements the synchronous Dipir command/report protocol and the sector/WData streams used
/// by the CDE CD DMA channels. The model is an original C# implementation informed by the
/// 3DO M2 Dipir and LCCD driver protocol documentation; it does not copy driver source.
/// </remarks>
internal sealed class M2LccdDrive : IM2Stateful
{
    private const byte CommandLed = 0x01;
    private const byte CommandSetSpeed = 0x04;
    private const byte CommandSpinDownTime = 0x05;
    private const byte CommandSectorFormat = 0x06;
    private const byte CommandPpso = 0x08;
    private const byte CommandSeek = 0x09;
    private const byte CommandCheckWobble = 0x0A;
    private const byte CommandCipReportEnable = 0x0B;
    private const byte CommandQCodeReportEnable = 0x0C;
    private const byte CommandSwitchReportEnable = 0x0D;
    private const byte CommandReadFirmware = 0x20;
    private const byte CommandMechType = 0x21;
    private const byte CommandCopyProtectionThreshold = 0x23;
    private const byte CommandGetWData = 0x24;
    private const byte CommandReadError = 0x82;
    private const byte CommandReadId = 0x83;

    private const byte ReportDriveState = 0x1B;
    private const byte ReportQCode = 0x1C;
    private const byte ReportSwitch = 0x1D;

    private const byte ReportNever = 0;
    private const byte ReportNow = 1;
    private const byte ReportEnable = 2;
    private const byte ReportEnableDetail = 3;

    private const byte DriveOpen = 0;
    private const byte DriveStop = 1;
    private const byte DrivePause = 2;
    private const byte DrivePlay = 3;

    private const byte PpsoOpen = 0;
    private const byte PpsoStop = 1;
    private const byte PpsoPause = 2;
    private const byte PpsoPlay = 3;

    private const byte SwitchOpen = 0x01;
    private const byte SwitchClose = 0x02;

    private const int DiscBlockLength = 2344;
    private const int AudioBlockLength = 2352;
    private const int SubcodeBlockLength = 98;
    private const int SubcodeDataLength = 96;
    private const byte SubcodeSyncMark = 0x80;
    private const int WDataPatternLength = 16_384;
    private const int WDataChunkLength = 64;

    // Raw LCCD subcode bytes are interleaved across three consecutive 98-byte
    // blocks. Each entry is the logical stream offset for one descrambled byte:
    // block = offset / 96, byte = offset % 96.
    private static readonly int[] SubcodeScrambleOffsets =
    [
        0, 66, 125, 191, 100, 50, 150, 175, 8, 33, 58, 83, 108, 133, 158, 183,
        16, 41, 25, 91, 116, 141, 166, 75, 24, 90, 149, 215, 124, 74, 174, 199,
        32, 57, 82, 107, 132, 157, 182, 207, 40, 65, 49, 115, 140, 165, 190, 99,
        48, 114, 173, 239, 148, 98, 198, 223, 56, 81, 106, 131, 156, 181, 206, 231,
        64, 89, 73, 139, 164, 189, 214, 123, 72, 138, 197, 263, 172, 122, 222, 247,
        80, 105, 130, 155, 180, 205, 230, 255, 88, 113, 97, 163, 188, 213, 238, 147,
    ];

    private readonly M2Disc _disc;
    private readonly M2Timer _playTimer;
    private readonly M2Timer _wdataTimer;
    private readonly byte[] _command = new byte[8];
    private int _commandCount;

    private byte _state;
    private byte _sectorFormat;
    private bool _subcodeEnabled;
    private byte _speed = 4;
    private byte _pitch;
    private byte _cipReportMode;
    private byte _qReportMode;
    private byte _switchReportMode;
    private uint _currentLba;
    private bool _tocMode;
    private int _tocQIndex;
    private uint _wdataRemaining;
    private uint _wdataOffset;
    private bool _wdataActive;

    public M2LccdDrive(M2Scheduler scheduler, ITrackedDiscSource? disc)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _disc = new M2Disc(disc);
        _playTimer = scheduler.CreateTimer("cde-lccd-play", OnPlayTimer);
        _wdataTimer = scheduler.CreateTimer("cde-lccd-wdata", OnWDataTimer);
        Reset();
    }

    public Action<byte[]>? StatusPacketHandler { get; set; }

    public Action<byte[]>? DataBlockHandler { get; set; }

    public Action<byte[]>? SubcodeBlockHandler { get; set; }

    public Action<byte[]>? WDataHandler { get; set; }

    public Action? StatusBatchCompleted { get; set; }

    public Action<string>? Trace { get; set; }

    public void Reset()
    {
        _playTimer.Cancel();
        _wdataTimer.Cancel();
        Array.Clear(_command);
        _commandCount = 0;
        _state = _disc.Exists ? DrivePause : DriveOpen;
        _sectorFormat = 0;
        _subcodeEnabled = false;
        _speed = 4;
        _pitch = 0;
        _cipReportMode = 0;
        _qReportMode = 0;
        _switchReportMode = 0;
        _currentLba = 0;
        _tocMode = false;
        _tocQIndex = 0;
        _wdataRemaining = 0;
        _wdataOffset = 0;
        _wdataActive = false;
    }

    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteByte(_state);
        writer.WriteByte(_sectorFormat);
        writer.WriteBoolean(_subcodeEnabled);
        writer.WriteByte(_speed);
        writer.WriteByte(_pitch);
        writer.WriteByte(_cipReportMode);
        writer.WriteByte(_qReportMode);
        writer.WriteByte(_switchReportMode);
        writer.WriteUInt32(_currentLba);
        writer.WriteBoolean(_tocMode);
        writer.WriteInt32(_tocQIndex);
        writer.WriteUInt32(_wdataRemaining);
        writer.WriteUInt32(_wdataOffset);
        writer.WriteBoolean(_wdataActive);
        writer.WriteInt32(_commandCount);
        for (int i = 0; i < _command.Length; i++)
        {
            writer.WriteByte(_command[i]);
        }
    }

    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _state = reader.ReadByte();
        _sectorFormat = reader.ReadByte();
        _subcodeEnabled = reader.ReadBoolean();
        _speed = reader.ReadByte();
        _pitch = reader.ReadByte();
        _cipReportMode = reader.ReadByte();
        _qReportMode = reader.ReadByte();
        _switchReportMode = reader.ReadByte();
        _currentLba = reader.ReadUInt32();
        _tocMode = reader.ReadBoolean();
        _tocQIndex = reader.ReadInt32();
        _wdataRemaining = reader.ReadUInt32();
        _wdataOffset = reader.ReadUInt32();
        _wdataActive = reader.ReadBoolean();
        _commandCount = reader.ReadInt32();
        for (int i = 0; i < _command.Length; i++)
        {
            _command[i] = reader.ReadByte();
        }
    }

    public void ReceiveCommandByte(byte value)
    {
        if (_commandCount == 0)
        {
            _command[0] = value;
            _commandCount = 1;
        }
        else
        {
            _command[_commandCount++] = value;
        }

        int expected = CommandLength(_command[0]);
        if (_commandCount < expected)
        {
            return;
        }

        byte[] command = _command.AsSpan(0, _commandCount).ToArray();
        _commandCount = 0;
        ExecuteCommand(command);
        StatusBatchCompleted?.Invoke();
    }

    private static int CommandLength(byte command)
    {
        return command switch
        {
            CommandLed => 2,
            CommandSetSpeed => 3,
            CommandSpinDownTime => 2,
            CommandSectorFormat => 3,
            CommandPpso => 2,
            CommandSeek => 4,
            CommandCheckWobble => 1,
            CommandCipReportEnable => 2,
            CommandQCodeReportEnable => 2,
            CommandSwitchReportEnable => 2,
            CommandReadFirmware => 4,
            CommandMechType => 4,
            CommandCopyProtectionThreshold => 1,
            CommandGetWData => 4,
            CommandReadError => 1,
            CommandReadId => 7,
            _ => 1,
        };
    }

    private void ExecuteCommand(byte[] command)
    {
        byte opcode = command[0];
        Trace?.Invoke(FormattableString.Invariant(
            $"cmd 0x{opcode:X2} [{string.Join(",", command)}] state={_state} lba={_currentLba} fmt=0x{_sectorFormat:X2}"));

        switch (opcode)
        {
            case CommandLed:
                SendPacket([opcode]);
                break;

            case CommandSetSpeed:
                // Low nibble holds the speed multiplier; bit 0x10 enables fine pitch
                // (Portfolio sends 0x11 for single-speed audio).
                _speed = (byte)(command[1] & 0x0F);
                if (_speed == 0)
                {
                    _speed = 4;
                }

                _pitch = command[2];
                SendPacket([opcode]);
                break;

            case CommandSpinDownTime:
                SendPacket([opcode]);
                break;

            case CommandSectorFormat:
                _sectorFormat = command[1];
                _subcodeEnabled = command[2] != 0;
                if ((_sectorFormat & 0xE0) != 0)
                {
                    _tocMode = false;
                }

                SendPacket([opcode]);
                break;

            case CommandPpso:
                HandlePpso(command[1]);
                SendPacket([opcode]);
                SendCipReportIfEnabled();
                break;

            case CommandSeek:
                HandleSeek(command);
                SendPacket([opcode]);
                SendCipReportIfEnabled();
                break;

            case CommandCheckWobble:
                SendPacket([opcode, 0, 0, 0, 0, 0, 0, 0, 0]);
                break;

            case CommandCipReportEnable:
                HandleCipReportEnable(command[1]);
                break;

            case CommandQCodeReportEnable:
                HandleQCodeReportEnable(command[1]);
                break;

            case CommandSwitchReportEnable:
                HandleSwitchReportEnable(command[1]);
                break;

            case CommandReadFirmware:
                SendPacket([opcode, 0, 0, 0, 0, 0, 0, 0]);
                break;

            case CommandMechType:
                SendPacket([opcode, 0x02, 0x03, 0, 0, 0, 0, 0]);
                break;

            case CommandCopyProtectionThreshold:
                SendPacket([opcode, 0, 0, 0, 0, 0, 0, 0]);
                break;

            case CommandGetWData:
                HandleGetWData(command);
                break;

            case CommandReadError:
                SendPacket([opcode, 0, 0, 0]);
                break;

            case CommandReadId:
                SendPacket([opcode, 0x00, 0x00, 0x00, 0x00, 0x30, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00]);
                break;

            default:
                SendPacket([opcode]);
                break;
        }
    }

    private void HandlePpso(byte action)
    {
        switch (action)
        {
            case PpsoOpen:
                StopPlayback();
                _state = DriveOpen;
                break;

            case PpsoStop:
                StopPlayback();
                _state = DriveStop;
                break;

            case PpsoPause:
                StopPlayback();
                _state = DrivePause;
                break;

            case PpsoPlay:
                if (!_disc.Exists || _state == DriveOpen)
                {
                    _state = _disc.Exists ? DrivePause : DriveOpen;
                    break;
                }

                _state = DrivePlay;
                _tocQIndex = 0;
                SchedulePlayTick();
                break;
        }
    }

    private void HandleSeek(byte[] command)
    {
        StopPlayback();
        _currentLba = ((uint)command[1] << 16) | ((uint)command[2] << 8) | command[3];
        _state = _disc.Exists ? DrivePause : DriveOpen;
        _tocMode = _disc.Exists && (_sectorFormat & 0xE0) == 0 && _currentLba == 0;
        _tocQIndex = 0;
    }

    private void HandleCipReportEnable(byte mode)
    {
        _cipReportMode = mode;
        if (mode == ReportNow || mode == ReportEnableDetail)
        {
            SendPacket([CommandCipReportEnable]);
            SendPacket([ReportDriveState, _state]);
        }
        else
        {
            SendPacket([CommandCipReportEnable]);
        }
    }

    private void HandleQCodeReportEnable(byte mode)
    {
        _qReportMode = mode;
        SendPacket([CommandQCodeReportEnable]);
        if (mode == ReportNow)
        {
            SendPacket(BuildQCodeReport());
        }
        else if (mode >= ReportEnable && _state == DrivePlay)
        {
            if (!_playTimer.IsScheduled)
            {
                SchedulePlayTick();
            }
        }
    }

    private void HandleSwitchReportEnable(byte mode)
    {
        _switchReportMode = mode;
        SendPacket([CommandSwitchReportEnable]);
        if (mode != ReportNever)
        {
            SendPacket([ReportSwitch, CurrentSwitchState(), 0x00]);
        }
    }

    private void HandleGetWData(byte[] command)
    {
        uint totalSize = ((uint)command[1] << 16) | ((uint)command[2] << 8) | command[3];
        _playTimer.Cancel();
        _wdataRemaining = totalSize;
        _wdataOffset = 0;
        _wdataActive = totalSize != 0;
        if (_wdataActive)
        {
            _wdataTimer.Schedule(M2Timing.FromMicroseconds(100));
        }
    }

    private void SendCipReportIfEnabled()
    {
        if (_cipReportMode >= ReportEnable)
        {
            SendPacket([ReportDriveState, _state]);
        }
    }

    private byte CurrentSwitchState()
    {
        return _disc.Exists ? SwitchClose : SwitchOpen;
    }

    private void SendPacket(byte[] packet)
    {
        Trace?.Invoke(FormattableString.Invariant($"status {string.Join(",", packet)}"));
        StatusPacketHandler?.Invoke(packet);
    }

    private void StopPlayback()
    {
        _playTimer.Cancel();
    }

    private void SchedulePlayTick()
    {
        if (_state != DrivePlay || _wdataActive)
        {
            return;
        }

        uint speed = (uint)(_speed & 0x0F);
        if (speed == 0)
        {
            speed = 4;
        }

        // Variable pitch is valid only at single speed; pitch is signed in
        // 0.1% steps (0x0A = +1%, 0xF6 = -1%).
        int pitch = speed == 1 ? unchecked((sbyte)_pitch) : 0;
        ulong frequency = 75ul * speed * (ulong)(1000 + pitch);
        UInt128 numerator = (UInt128)M2Timing.TicksPerSecond * 1000;
        ulong ticks = (ulong)((numerator + (frequency / 2)) / frequency);
        _playTimer.Schedule(ticks);
    }

    private void OnPlayTimer(ulong param)
    {
        if (_state != DrivePlay || _wdataActive)
        {
            return;
        }

        if (_tocMode)
        {
            if (_qReportMode >= ReportEnable)
            {
                SendPacket(BuildQCodeReport());
            }

            StatusBatchCompleted?.Invoke();
            SchedulePlayTick();
            return;
        }

        bool audioFormat = (_sectorFormat & 0xE0) == 0;
        byte[]? block = audioFormat ? BuildAudioBlock(_currentLba) : BuildDiscBlock(_currentLba);
        if (block is not null)
        {
            DataBlockHandler?.Invoke(block);
        }

        if (_subcodeEnabled && _currentLba >= 150 && SubcodeBlockHandler is not null)
        {
            SubcodeBlockHandler(BuildSubcodeBlock(_currentLba));
        }

        _currentLba++;

        if (_qReportMode >= ReportEnable)
        {
            SendPacket(BuildQCodeReport());
        }

        StatusBatchCompleted?.Invoke();
        SchedulePlayTick();
    }

    private void OnWDataTimer(ulong param)
    {
        if (!_wdataActive)
        {
            return;
        }

        int count = (int)Math.Min(WDataChunkLength, _wdataRemaining);
        byte[] chunk = new byte[count];
        for (int i = 0; i < count; i++)
        {
            chunk[i] = WDataByte(_wdataOffset + (uint)i);
        }

        _wdataOffset += (uint)count;
        _wdataRemaining -= (uint)count;
        WDataHandler?.Invoke(chunk);

        if (_wdataRemaining == 0)
        {
            _wdataActive = false;
            SendPacket([CommandGetWData, 0, 0, 0, 0, 0, 0, 0]);
            StatusBatchCompleted?.Invoke();
            return;
        }

        _wdataTimer.Schedule(M2Timing.FromMicroseconds(100));
    }

    private static byte WDataByte(uint offset)
    {
        uint index = offset % WDataPatternLength;
        if (index < 8191)
        {
            return 0x81;
        }

        if (index < 16_382)
        {
            return 0x19;
        }

        return index == 16_382 ? (byte)0x21 : (byte)0x00;
    }

    private byte[]? BuildDiscBlock(uint absoluteBlock)
    {
        if (!_disc.Exists || absoluteBlock < 150)
        {
            return null;
        }

        uint lba = absoluteBlock - 150;
        if (lba >= _disc.TotalSectors)
        {
            return null;
        }

        byte[] block = new byte[DiscBlockLength];
        ToBcdMsf(absoluteBlock, out byte minutes, out byte seconds, out byte frames);
        block[0] = minutes;
        block[1] = seconds;
        block[2] = frames;
        block[3] = 0x01;
        _ = _disc.ReadUserData(lba, block.AsSpan(4, 2048));
        block[2340] = minutes;
        block[2341] = seconds;
        block[2342] = frames;
        block[2343] = 0x00;
        return block;
    }

    private byte[]? BuildAudioBlock(uint absoluteBlock)
    {
        if (!_disc.Exists || absoluteBlock < 150)
        {
            return null;
        }

        uint lba = absoluteBlock - 150;
        if (lba >= _disc.TotalSectors)
        {
            return null;
        }

        byte[] block = new byte[AudioBlockLength];
        return _disc.ReadRawSector(lba, block) ? block : null;
    }

    private byte[] BuildSubcodeBlock(uint absoluteBlock)
    {
        byte[] raw = new byte[SubcodeBlockLength];
        raw[0] = SubcodeSyncMark;
        raw[1] = SubcodeSyncMark;

        byte[] current = BuildLogicalSubcode(absoluteBlock);
        byte[] older1 = absoluteBlock >= 1
            ? BuildLogicalSubcode(absoluteBlock - 1)
            : new byte[SubcodeDataLength];
        byte[] older2 = absoluteBlock >= 2
            ? BuildLogicalSubcode(absoluteBlock - 2)
            : new byte[SubcodeDataLength];

        for (int x = 0; x < SubcodeDataLength; x++)
        {
            int offset = SubcodeScrambleOffsets[x];
            int sourceBlock = offset / SubcodeDataLength;
            int sourceByte = offset % SubcodeDataLength;
            byte value = sourceBlock switch
            {
                0 => current[x],
                1 => older1[x],
                _ => older2[x],
            };
            raw[2 + sourceByte] = value;
        }

        return raw;
    }

    private byte[] BuildLogicalSubcode(uint absoluteBlock)
    {
        byte[] subcode = new byte[SubcodeDataLength];
        if (!_disc.Exists || absoluteBlock < 150)
        {
            return subcode;
        }

        uint lba = absoluteBlock - 150;
        if (lba >= _disc.TotalSectors)
        {
            return subcode;
        }

        int trackIndex = (int)_disc.GetTrack(lba);
        uint trackStart = _disc.GetTrackStart((uint)trackIndex);
        uint relative = lba >= trackStart ? lba - trackStart : 0;
        byte control = (byte)_disc.GetAdrControl(trackIndex);
        byte controlAddress = (byte)(((control << 4) & 0xF0) | ((control >> 4) & 0x0F));

        byte[] q = new byte[12];
        q[0] = 0x00;
        q[1] = controlAddress;
        q[2] = ToBcd((uint)(trackIndex + 1));
        q[3] = 0x01;
        ToBcdMsf(absoluteBlock, out q[4], out q[5], out q[6]);
        ToBcdMsf(relative, out q[7], out q[8], out q[9]);
        ushort crc = ComputeSubcodeCrc(q.AsSpan(0, 10));
        q[10] = (byte)(crc >> 8);
        q[11] = (byte)crc;

        int bit = 0;
        foreach (byte value in q)
        {
            for (int mask = 0x80; mask != 0; mask >>= 1)
            {
                if ((value & mask) != 0)
                {
                    subcode[bit] = 0x40;
                }

                bit++;
            }
        }

        return subcode;
    }

    private static ushort ComputeSubcodeCrc(ReadOnlySpan<byte> data)
    {
        ushort crc = 0;
        foreach (byte value in data)
        {
            crc ^= (ushort)(value << 8);
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }
        }

        return (ushort)~crc;
    }

    private byte[] BuildQCodeReport()
    {
        byte[] report = new byte[11];
        report[0] = ReportQCode;

        if (_tocMode)
        {
            int entryCount = 3 + Math.Max(1, _disc.LastTrack);
            int entry = _tocQIndex % entryCount;
            _tocQIndex++;
            report[1] = 0x41;
            report[2] = 0x00;
            if (entry == 0)
            {
                report[3] = 0xA0;
                report[8] = ToBcd(1);
            }
            else if (entry == 1)
            {
                report[3] = 0xA1;
                report[8] = ToBcd((uint)Math.Max(1, _disc.LastTrack));
            }
            else if (entry == 2)
            {
                report[3] = 0xA2;
                ToBcdMsf16(_disc.TotalSectors + 150, report, 8);
            }
            else
            {
                int trackIndex = Math.Min(entry - 3, Math.Max(0, _disc.LastTrack - 1));
                uint trackNumber = (uint)(trackIndex + 1);
                report[1] = (byte)SwapNibbles((byte)_disc.GetAdrControl(trackIndex));
                report[3] = ToBcd(trackNumber);
                ToBcdMsf16(_disc.GetTrackStart((uint)trackIndex) + 150, report, 8);
            }

            return report;
        }

        uint lba = _currentLba >= 150 ? _currentLba - 150 : 0;
        lba = lba < _disc.TotalSectors ? lba : 0;
        int track = _disc.LastTrack > 0 ? (int)_disc.GetTrack(lba) : 0;
        uint trackStart = _disc.LastTrack > 0 ? _disc.GetTrackStart((uint)track) : 0;
        report[1] = (byte)SwapNibbles((byte)_disc.GetAdrControl(track));
        report[2] = ToBcd((uint)(track + 1));
        report[3] = 0x01;
        ToBcdMsf16(lba - Math.Min(lba, trackStart), report, 4);
        ToBcdMsf16(lba + 150, report, 8);
        return report;
    }

    private static void ToBcdMsf16(uint offset, byte[] destination, int index)
    {
        ToBcdMsf(offset, out byte minutes, out byte seconds, out byte frames);
        destination[index] = minutes;
        destination[index + 1] = seconds;
        destination[index + 2] = frames;
    }

    private static void ToBcdMsf(uint offset, out byte minutes, out byte seconds, out byte frames)
    {
        uint totalFrames = offset;
        uint minuteValue = totalFrames / (60 * 75);
        uint secondValue = (totalFrames / 75) % 60;
        uint frameValue = totalFrames % 75;
        minutes = ToBcd(minuteValue % 100);
        seconds = ToBcd(secondValue);
        frames = ToBcd(frameValue);
    }

    private static byte ToBcd(uint value)
    {
        return (byte)(((value / 10) << 4) | (value % 10));
    }

    private static uint SwapNibbles(byte value)
    {
        return (uint)(((value & 0x0F) << 4) | ((value & 0xF0) >> 4));
    }
}
