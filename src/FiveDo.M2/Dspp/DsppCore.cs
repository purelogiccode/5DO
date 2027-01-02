using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.M2;

/// <summary>
/// Pure C# port of MAME's <c>dspp_bulldog_device</c> core.
/// </summary>
/// <remarks>
/// Ports the non-DRC interpreter, host/DMA stack registers, FIFO channels,
/// oscillator, output FIFO and audio-frame timer from MAME's BSD-3-Clause
/// <c>devices/cpu/dspp/dspp.cpp</c> (Bulldog data map). Timing follows the
/// MAME word-cycle model: each fetched instruction/operand word consumes one
/// 66.6667 MHz clock tick, and the host advances the core with <see cref="RunCycles"/>.
/// </remarks>
internal sealed class DsppCore : IM2Stateful
{
    private const int CodeWordCount = 0x400;
    private const int DataRamWordCount = 0x2E0;
    private const int DmaChannelCount = 32;
    private const int DmaFifoDepth = 8;
    private const int DmaFifoMask = DmaFifoDepth - 1;
    private const int PcStackDepth = 4;
    private const int MaxOperands = 8;
    private const int OutputCount = 8;
    private const int OutputFifoDepth = 8;
    private const int OutputFifoMask = OutputFifoDepth - 1;
    private const uint PcMask = 0x3FF;
    private const uint DefaultNoiseSeed = 0x9D14_ABD7;

    private const uint DspxControlGwillling = 0x0001;
    private const uint DspxFDmaNextvalid = 0x0001;
    private const uint DspxFDmaGoForever = 0x0002;
    private const uint DspxFIntDmanextEn = 0x0004;
    private const uint DspxFDemanext = 0x0000_0001;
    private const uint DspxFIntConsumed = 0x0000_0002;
    private const uint DspxFIntUnderover = 0x0000_0008;
    private const uint DspxFIntAllDma = DspxFDemanext | DspxFIntConsumed | DspxFIntUnderover;
    private const uint DspxFIntTimer = 0x0000_0100;
    private const uint DspxFShadowSetNextvalid = 0x0001_0000;
    private const uint DspxFShadowSetForever = 0x0002_0000;
    private const uint DspxFShadowSetDmanext = 0x0004_0000;
    private const uint DspxFShadowSetAddressCount = 0x8000_0000;

    private static readonly int[] ShiftTable = [0, 1, 2, 3, 4, 5, 8, 16];

    private readonly ushort[] _code = new ushort[CodeWordCount];
    private readonly ushort[] _data = new ushort[DataRamWordCount];
    private readonly OperandTemplate?[] _operandTemplates = new OperandTemplate?[CodeWordCount];
    private readonly DmaChannel[] _channels = new DmaChannel[DmaChannelCount];
    private readonly ushort[] _outputs = new ushort[OutputCount];
    private readonly ushort[] _outputFifo = new ushort[OutputFifoDepth];
    private readonly Operand[] _operands = new Operand[MaxOperands];
    private readonly ushort[] _stack = new ushort[PcStackDepth];
    private readonly ushort[] _rbase = new ushort[4];

    private ushort _pc;
    private uint _stackPtr;
    private uint _rmap;
    private uint _rbaseXor;
    private uint _acc;
    private ushort _tclock;
    private uint _flagCarry;
    private uint _flagZero;
    private uint _flagNeg;
    private uint _flagOver;
    private uint _flagExact;
    private uint _flagAudlock;
    private uint _flagSleep;
    private uint _partialInt;
    private ushort _op;
    private int _opidx;
    private int _writeback;
    private uint _dspxControl;

    private uint _dspxIntEnable;
    private uint _dspxChannelEnable;
    private uint _dspxChannelComplete;
    private uint _dspxChannelDirection;
    private uint _dspxChannel8bit;
    private uint _dspxChannelSqxd;
    private uint _shadowCurrentAddr;
    private uint _shadowCurrentCount;
    private uint _shadowNextAddr;
    private uint _shadowNextCount;
    private uint _dmanextInt;
    private uint _dmanextEnable;
    private uint _consumedInt;
    private uint _consumedEnable;
    private uint _underoverInt;
    private uint _underoverEnable;
    private uint _audioTime;
    private ushort _audioDuration;

    private uint _lastOscCount;
    private uint _oscPhase;
    private uint _oscFreq;
    private uint _outputFifoStart;
    private uint _outputFifoCount;
    private uint _noiseState = DefaultNoiseSeed;
    private int _skipCycles;
    private uint _codeRevision = 1;
    private uint _fifoDmaReadyMask;
    private int _pollLoopPc = -1;
    private int _pollLoopImmediate;
    private uint _pollLoopRevision;
    private bool _pollLoopPrimed;

    private sealed class OperandTemplate
    {
        public uint Revision;
        public int NumOps;
        public OperandSlot[] Slots = [];
        public int SlotCount;
        public int WordCount;
        public Operand[]? StaticOperands;
        public int StaticWriteback = int.MinValue;
    }

    public DsppCore()
    {
        for (int i = 0; i < DmaChannelCount; i++)
        {
            _channels[i] = new DmaChannel();
        }

        Reset();
    }

    public Action<bool>? InterruptHandler { get; set; }

    public Func<uint, byte>? DmaReadHandler { get; set; }

    public Action<uint, byte>? DmaWriteHandler { get; set; }

    public Action<int>? DmaRolloverHandler { get; set; }

    public ushort Pc => _pc;

    public uint Acc => _acc;

    public uint DspxControl => _dspxControl;

    public uint DspxIntEnable => _dspxIntEnable;

    public uint ChannelEnable => _dspxChannelEnable;

    public uint ChannelComplete => _dspxChannelComplete;

    public int OutputFifoCount => (int)_outputFifoCount;

    public void Reset()
    {
        _pc = 0;
        _stackPtr = 0;
        _outputFifoStart = 0;
        _outputFifoCount = 0;
        _flagAudlock = 0;
        _flagSleep = 0;
        _stackPtr = 0;
        _writeback = ~1;
        SetRmap(0, 0);
        _partialInt = 0;
        UpdateHostInterrupt();
        SetRbase(0, 0);
        RebuildFifoDmaReadyMask();
        _pollLoopPrimed = false;
    }

    private void ScanPollLoops()
    {
        _pollLoopRevision = _codeRevision;
        _pollLoopPc = -1;
        _pollLoopPrimed = false;
        for (int pc = 0; pc < CodeWordCount; pc++)
        {
            ushort op1 = _code[pc];
            if ((op1 & 0x8000) != 0
                || ((op1 >> 13) & 3) != 2
                || ((op1 >> 10) & 3) != 1
                || ((op1 >> 8) & 3) != 2
                || ((op1 >> 4) & 0xF) != 4
                || (op1 & 0xF) != 0)
            {
                continue;
            }

            ushort operand1 = _code[(pc + 1) & (int)PcMask];
            if ((operand1 & 0xE000) != 0x8000
                || (operand1 & 0x0C00) != 0
                || (operand1 & 0x03FF) != 0x03DF)
            {
                continue;
            }

            ushort operand2 = _code[(pc + 2) & (int)PcMask];
            if ((operand2 & 0xC000) != 0xC000)
            {
                continue;
            }

            ushort branch = _code[(pc + 3) & (int)PcMask];
            if ((branch & 0x8000) == 0
                || ((branch >> 13) & 3) != 3
                || ((branch >> 10) & 7) != 2
                || (branch & 0x03FF) != (pc & 0x3FF))
            {
                continue;
            }

            int immediate;
            if ((operand2 & 0x2000) != 0)
            {
                immediate = (operand2 & 0x1FFF) << 3;
            }
            else
            {
                immediate = (operand2 & 0x1000) != 0
                    ? 0xE000 | (operand2 & 0x1FFF)
                    : operand2 & 0x1FFF;
            }

            _pollLoopPc = pc;
            _pollLoopImmediate = immediate;
            return;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool PollLoopTaken()
    {
        uint operandA = unchecked((uint)(ushort)_outputFifoCount << 4) & 0x000F_FFFFu;
        uint operandB = unchecked((uint)(ushort)_pollLoopImmediate << 4) & 0x000F_FFFFu;
        uint result = unchecked(operandA - operandB);
        bool over = (operandA & 0x80000u) == ((~operandB) & 0x80000u)
            && (operandA & 0x80000u) != (result & 0x80000u);
        bool neg = (result & 0x80000u) != 0;
        return neg == over;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void RunCycles(int cycles)
    {
        if (cycles <= 0)
        {
            return;
        }

        if ((_dspxControl & DspxControlGwillling) == 0)
        {
            while (cycles > 0)
            {
                int skip = _skipCycles;
                if (skip > 0)
                {
                    int count = cycles < skip ? cycles : skip;
                    _skipCycles = skip - count;
                    _tclock = unchecked((ushort)(_tclock - count));
                    cycles -= count;
                    continue;
                }

                if (_fifoDmaReadyMask == 0)
                {
                    _tclock = unchecked((ushort)(_tclock - cycles));
                    return;
                }

                _tclock = unchecked((ushort)(_tclock - 1));
                UpdateFifoDma();
                cycles--;
            }

            return;
        }

        if (_pollLoopRevision != _codeRevision)
        {
            ScanPollLoops();
        }

        int pendingSkip = _skipCycles;
        if (pendingSkip > 0)
        {
            int initialCount = cycles < pendingSkip ? cycles : pendingSkip;
            _skipCycles = pendingSkip - initialCount;
            _tclock = unchecked((ushort)(_tclock - initialCount));
            cycles -= initialCount;
        }

        while (cycles > 0)
        {
            if (_pollLoopPc >= 0
                && _pc == (ushort)_pollLoopPc
                && _fifoDmaReadyMask == 0
                && _writeback < 0)
            {
                if (_pollLoopPrimed)
                {
                    if (cycles >= 4 && PollLoopTaken())
                    {
                        int pairs = cycles / 4;
                        uint delta = unchecked((uint)pairs * 6u);
                        _tclock = unchecked((ushort)(_tclock - (ushort)delta));
                        cycles -= pairs * 4;
                        _pollLoopPrimed = false;
                        continue;
                    }

                    _pollLoopPrimed = false;
                }
                else if (cycles >= 8 && PollLoopTaken())
                {
                    _pollLoopPrimed = true;
                }
            }

            _tclock = unchecked((ushort)(_tclock - 1));
            if (_fifoDmaReadyMask != 0)
            {
                UpdateFifoDma();
            }

            int extraCycles = ExecuteOne();
            cycles--;
            if (extraCycles > 0)
            {
                int count = cycles < extraCycles ? cycles : extraCycles;
                if (extraCycles > count)
                {
                    _skipCycles = extraCycles - count;
                }

                _tclock = unchecked((ushort)(_tclock - count));
                cycles -= count;
            }
        }

        _pollLoopPrimed = false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RefreshFifoDmaReady(int channel)
    {
        uint bit = 1u << channel;
        if ((_dspxChannelEnable & ~_dspxChannelComplete & bit) == 0)
        {
            _fifoDmaReadyMask &= ~bit;
            return;
        }

        DmaChannel dma = _channels[channel];
        bool ready = (_dspxChannelDirection & bit) != 0
            ? dma.Depth >= 4
            : dma.Depth <= 4;
        if (ready)
        {
            _fifoDmaReadyMask |= bit;
        }
        else
        {
            _fifoDmaReadyMask &= ~bit;
        }
    }

    private void RefreshFifoDmaReadyBits(uint bits)
    {
        while (bits != 0)
        {
            int channel = BitOperations.TrailingZeroCount(bits);
            RefreshFifoDmaReady(channel);
            bits &= bits - 1;
        }
    }

    private void RebuildFifoDmaReadyMask()
    {
        _fifoDmaReadyMask = 0;
        for (int channel = 0; channel < DmaChannelCount; channel++)
        {
            RefreshFifoDmaReady(channel);
        }
    }

    public uint HostRead(uint wordOffset)
    {
        if (wordOffset < 0x400)
        {
            return _code[wordOffset];
        }

        if (wordOffset < 0x800)
        {
            return ReadDataWord(wordOffset - 0x400);
        }

        if (wordOffset >= 0x1400 && wordOffset < 0x1800)
        {
            return ReadDmaStack(wordOffset - 0x1400);
        }

        return ReadExtControl(wordOffset);
    }

    public void HostWrite(uint wordOffset, uint data)
    {
        if (wordOffset < 0x400)
        {
            _code[wordOffset] = unchecked((ushort)data);
            _codeRevision++;
        }
        else if (wordOffset < 0x800)
        {
            WriteDataWord(wordOffset - 0x400, unchecked((ushort)data));
        }
        else if (wordOffset >= 0x1400 && wordOffset < 0x1800)
        {
            WriteDmaStack(wordOffset - 0x1400, data);
        }
        else
        {
            WriteExtControl(wordOffset, data);
        }
    }

    public ushort ReadOutputFifo()
    {
        if (_outputFifoCount == 0)
        {
            return _outputFifo[_outputFifoStart];
        }

        ushort data = _outputFifo[_outputFifoStart];
        _outputFifoStart = (_outputFifoStart + 1) & OutputFifoMask;
        _outputFifoCount--;
        return data;
    }

    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        for (int i = 0; i < _code.Length; i++)
        {
            writer.WriteUInt16(_code[i]);
        }

        for (int i = 0; i < _data.Length; i++)
        {
            writer.WriteUInt16(_data[i]);
        }

        writer.WriteUInt16(_pc);
        for (int i = 0; i < _stack.Length; i++)
        {
            writer.WriteUInt16(_stack[i]);
        }

        writer.WriteUInt32(_stackPtr);
        for (int i = 0; i < _rbase.Length; i++)
        {
            writer.WriteUInt16(_rbase[i]);
        }

        writer.WriteUInt32(_rmap);
        writer.WriteUInt32(_rbaseXor);
        writer.WriteUInt32(_acc);
        writer.WriteUInt16(_tclock);
        writer.WriteUInt32(_flagCarry);
        writer.WriteUInt32(_flagZero);
        writer.WriteUInt32(_flagNeg);
        writer.WriteUInt32(_flagOver);
        writer.WriteUInt32(_flagExact);
        writer.WriteUInt32(_flagAudlock);
        writer.WriteUInt32(_flagSleep);
        writer.WriteUInt32(_partialInt);
        writer.WriteUInt16(_op);
        writer.WriteInt32(_opidx);
        writer.WriteInt32(_writeback);
        writer.WriteUInt32(_dspxControl);
        writer.WriteInt32(_skipCycles);

        for (int i = 0; i < _operands.Length; i++)
        {
            writer.WriteInt32(_operands[i].Value);
            writer.WriteInt32(_operands[i].Addr);
        }

        writer.WriteUInt32(_dspxIntEnable);
        writer.WriteUInt32(_dspxChannelEnable);
        writer.WriteUInt32(_dspxChannelComplete);
        writer.WriteUInt32(_dspxChannelDirection);
        writer.WriteUInt32(_dspxChannel8bit);
        writer.WriteUInt32(_dspxChannelSqxd);
        writer.WriteUInt32(_shadowCurrentAddr);
        writer.WriteUInt32(_shadowCurrentCount);
        writer.WriteUInt32(_shadowNextAddr);
        writer.WriteUInt32(_shadowNextCount);
        writer.WriteUInt32(_dmanextInt);
        writer.WriteUInt32(_dmanextEnable);
        writer.WriteUInt32(_consumedInt);
        writer.WriteUInt32(_consumedEnable);
        writer.WriteUInt32(_underoverInt);
        writer.WriteUInt32(_underoverEnable);
        writer.WriteUInt32(_audioTime);
        writer.WriteUInt16(_audioDuration);

        for (int i = 0; i < _channels.Length; i++)
        {
            SaveChannel(writer, _channels[i]);
        }

        for (int i = 0; i < _outputs.Length; i++)
        {
            writer.WriteUInt16(_outputs[i]);
        }

        for (int i = 0; i < _outputFifo.Length; i++)
        {
            writer.WriteUInt16(_outputFifo[i]);
        }

        writer.WriteUInt32(_outputFifoStart);
        writer.WriteUInt32(_outputFifoCount);
        writer.WriteUInt32(_lastOscCount);
        writer.WriteUInt32(_oscPhase);
        writer.WriteUInt32(_oscFreq);
        writer.WriteUInt32(_noiseState);
    }

    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        for (int i = 0; i < _code.Length; i++)
        {
            _code[i] = reader.ReadUInt16();
        }

        _codeRevision++;
        Array.Clear(_operandTemplates);

        for (int i = 0; i < _data.Length; i++)
        {
            _data[i] = reader.ReadUInt16();
        }

        _pc = reader.ReadUInt16();
        for (int i = 0; i < _stack.Length; i++)
        {
            _stack[i] = reader.ReadUInt16();
        }

        _stackPtr = reader.ReadUInt32();
        for (int i = 0; i < _rbase.Length; i++)
        {
            _rbase[i] = reader.ReadUInt16();
        }

        _rmap = reader.ReadUInt32();
        _rbaseXor = reader.ReadUInt32();
        _acc = reader.ReadUInt32();
        _tclock = reader.ReadUInt16();
        _flagCarry = reader.ReadUInt32();
        _flagZero = reader.ReadUInt32();
        _flagNeg = reader.ReadUInt32();
        _flagOver = reader.ReadUInt32();
        _flagExact = reader.ReadUInt32();
        _flagAudlock = reader.ReadUInt32();
        _flagSleep = reader.ReadUInt32();
        _partialInt = reader.ReadUInt32();
        _op = reader.ReadUInt16();
        _opidx = reader.ReadInt32();
        _writeback = reader.ReadInt32();
        _dspxControl = reader.ReadUInt32();
        _skipCycles = reader.ReadInt32();

        for (int i = 0; i < _operands.Length; i++)
        {
            _operands[i].Value = reader.ReadInt32();
            _operands[i].Addr = reader.ReadInt32();
        }

        _dspxIntEnable = reader.ReadUInt32();
        _dspxChannelEnable = reader.ReadUInt32();
        _dspxChannelComplete = reader.ReadUInt32();
        _dspxChannelDirection = reader.ReadUInt32();
        _dspxChannel8bit = reader.ReadUInt32();
        _dspxChannelSqxd = reader.ReadUInt32();
        _shadowCurrentAddr = reader.ReadUInt32();
        _shadowCurrentCount = reader.ReadUInt32();
        _shadowNextAddr = reader.ReadUInt32();
        _shadowNextCount = reader.ReadUInt32();
        _dmanextInt = reader.ReadUInt32();
        _dmanextEnable = reader.ReadUInt32();
        _consumedInt = reader.ReadUInt32();
        _consumedEnable = reader.ReadUInt32();
        _underoverInt = reader.ReadUInt32();
        _underoverEnable = reader.ReadUInt32();
        _audioTime = reader.ReadUInt32();
        _audioDuration = reader.ReadUInt16();

        for (int i = 0; i < _channels.Length; i++)
        {
            LoadChannel(reader, _channels[i]);
        }

        for (int i = 0; i < _outputs.Length; i++)
        {
            _outputs[i] = reader.ReadUInt16();
        }

        for (int i = 0; i < _outputFifo.Length; i++)
        {
            _outputFifo[i] = reader.ReadUInt16();
        }

        _outputFifoStart = reader.ReadUInt32();
        _outputFifoCount = reader.ReadUInt32();
        _lastOscCount = reader.ReadUInt32();
        _oscPhase = reader.ReadUInt32();
        _oscFreq = reader.ReadUInt32();
        _noiseState = reader.ReadUInt32();
        RebuildFifoDmaReadyMask();
        _pollLoopPrimed = false;
    }

    private static void SaveChannel(IStateWriter writer, DmaChannel dma)
    {
        writer.WriteUInt32(dma.CurrentAddr);
        writer.WriteInt32(dma.CurrentCount);
        writer.WriteUInt32(dma.NextAddr);
        writer.WriteUInt32(dma.NextCount);
        writer.WriteUInt32(dma.PrevValue);
        writer.WriteUInt32(dma.PrevCurrent);
        writer.WriteByte(dma.GoForever);
        writer.WriteByte(dma.NextValid);
        for (int i = 0; i < dma.Fifo.Length; i++)
        {
            writer.WriteUInt16(dma.Fifo[i]);
        }

        writer.WriteUInt32(dma.DmaPtr);
        writer.WriteUInt32(dma.DsppPtr);
        writer.WriteUInt32(dma.Depth);
    }

    private static void LoadChannel(IStateReader reader, DmaChannel dma)
    {
        dma.CurrentAddr = reader.ReadUInt32();
        dma.CurrentCount = reader.ReadInt32();
        dma.NextAddr = reader.ReadUInt32();
        dma.NextCount = reader.ReadUInt32();
        dma.PrevValue = reader.ReadUInt32();
        dma.PrevCurrent = reader.ReadUInt32();
        dma.GoForever = reader.ReadByte();
        dma.NextValid = reader.ReadByte();
        for (int i = 0; i < dma.Fifo.Length; i++)
        {
            dma.Fifo[i] = reader.ReadUInt16();
        }

        dma.DmaPtr = reader.ReadUInt32();
        dma.DsppPtr = reader.ReadUInt32();
        dma.Depth = reader.ReadUInt32();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadCodeWord(uint pc)
    {
        return _code[pc & PcMask];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadDataWord(uint addr)
    {
        uint word = addr & PcMask;
        if (word < DataRamWordCount)
        {
            return _data[word];
        }

        return ReadDataWordSlow(word);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort ReadDataWordSlow(uint word)
    {
        if (word == 0x2F0 || word == 0x2F1)
        {
            return InputRead();
        }

        if (word >= 0x300 && word < 0x380)
        {
            return FifoOscRead(word - 0x300);
        }

        return word switch
        {
            0x3DE => InputStatusRead(),
            0x3DF => unchecked((ushort)_outputFifoCount),
            0x3EE => _pc,
            0x3F6 => unchecked((ushort)_flagAudlock),
            0x3F7 => _tclock,
            0x3FF => NoiseRead(),
            _ => 0,
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteDataWord(uint addr, ushort data)
    {
        uint word = addr & PcMask;
        if (word < DataRamWordCount)
        {
            _data[word] = data;
            return;
        }

        WriteDataWordSlow(word, data);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WriteDataWordSlow(uint word, ushort data)
    {
        if (word < 0x2E8)
        {
            OutputWrite(word - 0x2E0, data);
        }
        else if (word >= 0x300 && word < 0x380)
        {
            FifoOscWrite(word - 0x300, data);
        }
        else
        {
            switch (word)
            {
                case 0x3D7:
                    OutputControlWrite(data);
                    break;
                case 0x3E6:
                    CpuInterruptWrite(data);
                    break;
                case 0x3EE:
                    _pc = data;
                    break;
                case 0x3F6:
                    _flagAudlock = (uint)(data & 1);
                    break;
                case 0x3F7:
                    _tclock = data;
                    break;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ExecuteOne()
    {
        _op = ReadCodeWord(_pc);
        _pc = unchecked((ushort)(_pc + 1));
        if ((_op & 0x8000) != 0)
        {
            return ExecuteControl();
        }

        return ExecuteArithmetic();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int ExecuteControl()
    {
        uint mode = (uint)((_op >> 13) & 3);
        switch (mode)
        {
            case 0:
                return ExecuteSpecial();
            case 1:
            case 2:
                ExecuteBranch();
                return 0;
            case 3:
                ExecuteComplexBranch();
                return 0;
            default:
                return 0;
        }
    }

    private int ExecuteSpecial()
    {
        switch ((_op >> 10) & 7)
        {
            case 0:
                ExecuteSuperSpecial();
                return 0;
            case 1:
                _pc = unchecked((ushort)(_op & PcMask));
                return 0;
            case 2:
                PushPc();
                _pc = unchecked((ushort)(_op & PcMask));
                return 0;
            case 3:
                return 0;
            case 4:
                return ExecuteMoveReg();
            case 5:
                SetRbase((_op & 3u) << 2, _op & 0x3FCu);
                return 0;
            case 6:
                {
                    int extraCycles = ParseOperandsFast(1);
                    WriteDataWord(_op & PcMask, ReadNextOperand());
                    return extraCycles;
                }

            case 7:
                {
                    int extraCycles = ParseOperandsFast(1);
                    WriteDataWord(ReadDataWord(_op & PcMask), ReadNextOperand());
                    return extraCycles;
                }

            default:
                return 0;
        }
    }

    private int ExecuteMoveReg()
    {
        uint regdi = (uint)(_op & 0x3F);
        uint addr = TranslateReg(regdi & 0xF);
        if ((regdi & 0x10) != 0)
        {
            addr = ReadDataWord(addr);
        }

        int extraCycles = ParseOperandsFast(1);
        WriteDataWord(addr, ReadNextOperand());
        return extraCycles;
    }

    private void ExecuteSuperSpecial()
    {
        uint sel = (uint)((_op >> 7) & 7);
        switch (sel)
        {
            case 1:
                _pc = unchecked((ushort)(_acc >> 4));
                break;
            case 2:
                SetRmap(_rmap, (_op & 0x3Fu) << 2);
                break;
            case 3:
                SetRmap(_op & 7u, _rbaseXor);
                break;
            case 4:
                _pc = PopPc();
                break;
            case 5:
                break;
            case 7:
                _pc = unchecked((ushort)(_pc - 1));
                _flagSleep = 1;
                break;
        }
    }

    private void ExecuteBranch()
    {
        uint mode = (uint)((_op >> 13) & 3);
        uint select = (uint)((_op >> 12) & 1);
        uint mask = (uint)((_op >> 10) & 3);

        bool flag0;
        bool flag1;
        if (select == 0)
        {
            flag0 = _flagNeg != 0;
            flag1 = _flagOver != 0;
        }
        else
        {
            flag0 = _flagCarry != 0;
            flag1 = _flagZero != 0;
        }

        bool mask0 = (mask & 2) != 0;
        bool mask1 = (mask & 1) != 0;
        bool branch = (flag0 || !mask0) && (flag1 || !mask1);
        if (mode == 2)
        {
            branch = !branch;
        }

        if (branch)
        {
            _pc = unchecked((ushort)(_op & PcMask));
        }
    }

    private void ExecuteComplexBranch()
    {
        uint type = (uint)((_op >> 10) & 7);
        bool c = _flagCarry != 0;
        bool z = _flagZero != 0;
        bool n = _flagNeg != 0;
        bool v = _flagOver != 0;
        bool x = _flagExact != 0;
        bool branch = type switch
        {
            0 => (n && !v) || (!n && v),
            1 => ((n && !v) || (!n && v)) || z,
            2 => (n && v) || (!n && !v),
            3 => ((n && v) || (!n && !v)) && !z,
            4 => c && !z,
            5 => !c || z,
            6 => x,
            7 => !x,
            _ => false,
        };

        if (branch)
        {
            _pc = unchecked((ushort)(_op & PcMask));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int ExecuteArithmetic()
    {
        uint numops = (uint)((_op >> 13) & 3);
        uint muxa = (uint)((_op >> 10) & 3);
        uint muxb = (uint)((_op >> 8) & 3);
        uint aluOp = (uint)((_op >> 4) & 0xF);
        uint barrelCode = (uint)(_op & 0xF);

        if (numops == 0 && (muxa == 1 || muxa == 2 || muxb == 1 || muxb == 2))
        {
            numops = 4;
        }

        if (barrelCode == 8)
        {
            numops++;
        }

        int extraCycles = ParseOperandsFast((int)numops);
        Operand[] operands = _operands;
        int opidx = 0;

        int mulRes = 0;
        if (muxa == 3 || muxb == 3)
        {
            uint mulSel = (uint)((_op >> 12) & 1);
            int op1 = unchecked((short)ReadNextOperand(operands, ref opidx));
            ushort op2Raw = mulSel != 0 ? ReadNextOperand(operands, ref opidx) : unchecked((ushort)(_acc >> 4));
            int op2 = unchecked((short)op2Raw);
            mulRes = (op1 * op2) >> 11;
        }

        int aluA;
        switch (muxa)
        {
            case 0:
                aluA = unchecked((int)_acc);
                break;
            case 1:
            case 2:
                aluA = ReadNextOperand(operands, ref opidx) << 4;
                break;
            default:
                aluA = mulRes;
                break;
        }

        int aluB;
        switch (muxb)
        {
            case 0:
                aluB = unchecked((int)_acc);
                break;
            case 1:
            case 2:
                aluB = ReadNextOperand(operands, ref opidx) << 4;
                break;
            default:
                aluB = mulRes;
                break;
        }

        aluA &= 0x000F_FFFF;
        aluB &= 0x000F_FFFF;

        uint aluRes;
        switch (aluOp)
        {
            case 0:
                aluRes = unchecked((uint)aluA);
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 1:
                aluRes = unchecked((uint)(-aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 2:
                aluRes = unchecked((uint)(aluA + aluB));
                _flagOver = ((aluA & 0x80000) == (aluB & 0x80000) && (aluA & 0x80000) != (int)(aluRes & 0x80000)) ? 1u : 0u;
                _flagCarry = (aluRes & 0x0010_0000) != 0 ? 1u : 0u;
                break;
            case 3:
                aluRes = unchecked((uint)aluA + (_flagCarry << 4));
                _flagOver = 0;
                _flagCarry = (aluRes & 0x0010_0000) != 0 ? 1u : 0u;
                break;
            case 4:
                aluRes = unchecked((uint)(aluA - aluB));
                _flagOver = ((aluA & 0x80000) == ((~aluB) & 0x80000) && (aluA & 0x80000) != (int)(aluRes & 0x80000)) ? 1u : 0u;
                _flagCarry = (aluRes & 0x0010_0000) != 0 ? 1u : 0u;
                break;
            case 5:
                aluRes = unchecked((uint)aluA - (_flagCarry << 4));
                _flagOver = 0;
                _flagCarry = (aluRes & 0x0010_0000) != 0 ? 1u : 0u;
                break;
            case 6:
                aluRes = unchecked((uint)(aluA + 1));
                _flagOver = ((aluA & 0x80000) == 0 && (aluRes & 0x80000) != 0) ? 1u : 0u;
                _flagCarry = 0;
                break;
            case 7:
                aluRes = unchecked((uint)(aluA - 1));
                _flagOver = ((aluA & 0x80000) != 0 && (aluRes & 0x80000) == 0) ? 1u : 0u;
                _flagCarry = 0;
                break;
            case 8:
                aluRes = unchecked((uint)aluA);
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 9:
                aluRes = unchecked(~(uint)aluA);
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 10:
                aluRes = unchecked((uint)(aluA & aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 11:
                aluRes = unchecked(~(uint)(aluA & aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 12:
                aluRes = unchecked((uint)(aluA | aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 13:
                aluRes = unchecked(~(uint)(aluA | aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            case 14:
                aluRes = unchecked((uint)(aluA ^ aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
            default:
                aluRes = unchecked(~(uint)(aluA ^ aluB));
                _flagOver = 0;
                _flagCarry = 0;
                break;
        }

        _flagNeg = (aluRes & 0x0008_0000) != 0 ? 1u : 0u;
        _flagZero = (aluRes & 0x000F_FFF0) == 0 ? 1u : 0u;
        _flagExact = (aluRes & 0x0000_000F) == 0 ? 1u : 0u;

        if (barrelCode == 8)
        {
            barrelCode = ReadNextOperand(operands, ref opidx);
        }

        if ((barrelCode & 8) != 0)
        {
            uint shift = (uint)ShiftTable[unchecked((int)((~barrelCode + 1u) & 7u))];
            if (aluOp < 8)
            {
                _acc = unchecked((uint)(Sext20(aluRes) >> (int)shift));
            }
            else
            {
                _acc = (aluRes & 0x000F_FFFF) >> (int)shift;
            }
        }
        else
        {
            uint shift = (uint)ShiftTable[(int)(barrelCode & 7u)];
            if (shift == 16)
            {
                if (_flagOver != 0)
                {
                    _acc = _flagNeg != 0 ? 0x0007_FFFFu : 0xFFF8_0000u;
                }
                else
                {
                    _acc = unchecked((uint)Sext20(aluRes));
                }
            }
            else
            {
                _acc = unchecked((uint)Sext20(aluRes << (int)shift));
            }
        }

        if (_writeback >= 0)
        {
            WriteDataWord((uint)_writeback, unchecked((ushort)(_acc >> 4)));
            _writeback = -1;
        }
        else if (opidx < (int)numops)
        {
            int addr = operands[opidx].Addr;
            if (addr < 0)
            {
                throw new InvalidOperationException("DSPP write operand has no destination address.");
            }

            WriteDataWord((uint)addr, unchecked((ushort)(_acc >> 4)));
            opidx++;
        }

        _opidx = opidx;
        return extraCycles;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ParseOperandsFast(int numops)
    {
        uint templateKey = unchecked((uint)(_pc - 1)) & PcMask;
        OperandTemplate? template = _operandTemplates[templateKey];
        if (template is not null
            && template.Revision == _codeRevision
            && template.NumOps == numops)
        {
            if (template.StaticOperands is { } staticOperands)
            {
                _opidx = 0;
                CopyStaticOperands(staticOperands);
                int wordCount = template.WordCount;
                _pc = unchecked((ushort)(_pc + wordCount));
                _tclock = unchecked((ushort)(_tclock - wordCount));
                if (template.StaticWriteback != int.MinValue)
                {
                    _writeback = template.StaticWriteback;
                }

                return wordCount;
            }

            return ParseOperandSlots(template);
        }

        return ParseOperands(numops);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int ParseOperands(int numops)
    {
        uint templateKey = unchecked((uint)(_pc - 1)) & PcMask;
        OperandTemplate? template = _operandTemplates[templateKey];
        if (template is null || template.Revision != _codeRevision || template.NumOps != numops)
        {
            template = BuildOperandTemplate(templateKey, numops);
            _operandTemplates[templateKey] = template;
        }

        if (template.StaticOperands is { } staticOperands)
        {
            _opidx = 0;
            CopyStaticOperands(staticOperands);
            int wordCount = template.WordCount;
            _pc = unchecked((ushort)(_pc + wordCount));
            _tclock = unchecked((ushort)(_tclock - wordCount));
            if (template.StaticWriteback != int.MinValue)
            {
                _writeback = template.StaticWriteback;
            }

            return wordCount;
        }

        return ParseOperandSlots(template);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void CopyStaticOperands(Operand[] source)
    {
        Operand[] destination = _operands;
        int count = source.Length;
        if (count == 0)
        {
            return;
        }

        destination[0] = source[0];
        if (count == 1)
        {
            return;
        }

        destination[1] = source[1];
        if (count == 2)
        {
            return;
        }

        destination[2] = source[2];
        if (count == 3)
        {
            return;
        }

        destination[3] = source[3];
        if (count == 4)
        {
            return;
        }

        for (int i = 4; i < count; i++)
        {
            destination[i] = source[i];
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int ParseOperandSlots(OperandTemplate template)
    {
        _opidx = 0;
        OperandSlot[] slots = template.Slots;
        Operand[] operands = _operands;
        int slot = 0;
        int skipCycles = 0;
        for (int i = 0; i < template.SlotCount; i++)
        {
            ref OperandSlot operand = ref slots[i];
            byte flag = operand.Flags;
            if ((flag & 1) != 0)
            {
                _pc = unchecked((ushort)(_pc + 1));
                _tclock = unchecked((ushort)(_tclock - 1));
                skipCycles++;
            }

            switch (operand.Kind)
            {
                case 0:
                    operands[slot].Value = operand.Value;
                    operands[slot].Addr = -1;
                    slot++;
                    break;
                case 1:
                    {
                        uint addr = (uint)operand.Value;
                        if ((flag & 2) != 0)
                        {
                            addr = ReadDataWord(addr);
                        }

                        if ((flag & 4) != 0)
                        {
                            _writeback = unchecked((int)addr);
                        }

                        operands[slot].Value = -1;
                        operands[slot].Addr = unchecked((int)addr);
                        slot++;
                        break;
                    }
                default:
                    {
                        uint addr = TranslateReg((uint)operand.Value);
                        if ((flag & 2) != 0)
                        {
                            addr = ReadDataWord(addr);
                        }

                        if ((flag & 4) != 0)
                        {
                            _writeback = unchecked((int)addr);
                        }

                        operands[slot].Value = -1;
                        operands[slot].Addr = unchecked((int)addr);
                        slot++;
                        break;
                    }
            }
        }

        return skipCycles;
    }

    private OperandTemplate BuildOperandTemplate(uint pc, int numops)
    {
        var slots = new List<OperandSlot>();
        uint cursor = (pc + 1) & PcMask;
        int opidx = 0;
        while (opidx < numops)
        {
            ushort operand = _code[cursor & PcMask];
            cursor++;
            bool startsWord = true;
            if ((operand & 0x8000) != 0)
            {
                if ((operand & 0xC000) == 0xC000)
                {
                    int val;
                    if ((operand & 0x2000) != 0)
                    {
                        val = (operand & 0x1FFF) << 3;
                    }
                    else
                    {
                        val = (operand & 0x1000) != 0
                            ? 0xE000 | (operand & 0x1FFF)
                            : operand & 0x1FFF;
                    }

                    slots.Add(new OperandSlot
                    {
                        Kind = 0,
                        Flags = (byte)(startsWord ? 1 : 0),
                        Value = val,
                    });
                    opidx++;
                }
                else if ((operand & 0xE000) == 0x8000)
                {
                    byte flag = (byte)((startsWord ? 1 : 0)
                        | ((operand & 0x0400) != 0 ? 2 : 0)
                        | ((operand & 0x0800) != 0 ? 4 : 0));
                    slots.Add(new OperandSlot
                    {
                        Kind = 1,
                        Flags = flag,
                        Value = operand & 0x03FF,
                    });
                    opidx++;
                }
                else if ((operand & 0xE000) == 0xA000)
                {
                    int numregs = (operand & 0x0400) != 0 ? 2 : 1;
                    AddRegisterSlots(slots, operand, numregs, ref opidx, ref startsWord);
                }
            }
            else
            {
                AddRegisterSlots(slots, operand, 3, ref opidx, ref startsWord);
            }
        }

        OperandSlot[] slotArray = slots.ToArray();
        int wordCount = 0;
        bool isStatic = true;
        int staticWriteback = int.MinValue;
        Operand[]? staticOperands = null;
        for (int i = 0; i < slotArray.Length; i++)
        {
            ref OperandSlot operand = ref slotArray[i];
            if ((operand.Flags & 1) != 0)
            {
                wordCount++;
            }

            if (operand.Kind == 2 || (operand.Flags & 2) != 0)
            {
                isStatic = false;
            }
            else if ((operand.Flags & 4) != 0)
            {
                staticWriteback = operand.Value;
            }
        }

        if (isStatic)
        {
            staticOperands = new Operand[slotArray.Length];
            for (int i = 0; i < slotArray.Length; i++)
            {
                ref OperandSlot operand = ref slotArray[i];
                staticOperands[i] = operand.Kind == 0
                    ? new Operand { Value = operand.Value, Addr = -1 }
                    : new Operand { Value = -1, Addr = operand.Value };
            }
        }

        return new OperandTemplate
        {
            Revision = _codeRevision,
            NumOps = numops,
            Slots = slotArray,
            SlotCount = slots.Count,
            WordCount = wordCount,
            StaticOperands = staticOperands,
            StaticWriteback = staticWriteback,
        };
    }

    private static void AddRegisterSlots(
        List<OperandSlot> slots,
        ushort operand,
        int numregs,
        ref int opidx,
        ref bool startsWord)
    {
        for (int i = 0; i < numregs; i++)
        {
            int shifter = ((numregs - i) - 1) * 5;
            uint regdi = (uint)(operand >> shifter) & 0x1F;
            bool writeback = false;
            if (numregs == 2)
            {
                if (i == 0 && (operand & 0x1000) != 0)
                {
                    writeback = true;
                }
                else if (i == 1 && (operand & 0x0800) != 0)
                {
                    writeback = true;
                }
            }
            else if (numregs == 1 && (operand & 0x0800) != 0)
            {
                writeback = true;
            }

            byte flag = (byte)((startsWord ? 1 : 0)
                | ((regdi & 0x10) != 0 ? 2 : 0)
                | (writeback ? 4 : 0));
            slots.Add(new OperandSlot
            {
                Kind = 2,
                Flags = flag,
                Value = (int)(regdi & 0xF),
            });
            startsWord = false;
            opidx++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadNextOperand()
    {
        int index = _opidx;
        int value = _operands[index].Value;
        if (value < 0)
        {
            value = ReadDataWord((uint)_operands[index].Addr);
        }

        _opidx = index + 1;
        return unchecked((ushort)value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadNextOperand(Operand[] operands, ref int index)
    {
        int value = operands[index].Value;
        if (value < 0)
        {
            value = ReadDataWord((uint)operands[index].Addr);
        }

        index++;
        return unchecked((ushort)value);
    }

    private void PushPc()
    {
        if (_stackPtr < PcStackDepth)
        {
            _stack[_stackPtr++] = _pc;
        }
        else
        {
            throw new InvalidOperationException("DSPP stack overflow.");
        }
    }

    private ushort PopPc()
    {
        if (_stackPtr == 0)
        {
            throw new InvalidOperationException("DSPP stack underflow.");
        }

        return _stack[--_stackPtr];
    }

    private void SetRbase(uint baseSelect, uint addr)
    {
        switch (baseSelect)
        {
            case 4:
                _rbase[1] = unchecked((ushort)(addr + 4 - baseSelect));
                break;
            case 0:
                _rbase[0] = unchecked((ushort)addr);
                _rbase[1] = unchecked((ushort)(addr + 4));
                goto case 8;
            case 8:
                _rbase[2] = unchecked((ushort)(addr + 8 - baseSelect));
                goto case 12;
            case 12:
                _rbase[3] = unchecked((ushort)(addr + 12 - baseSelect));
                break;
        }
    }

    private void SetRmap(uint rmap, uint rbase)
    {
        _rmap = rmap;
        _rbaseXor = rbase;
        for (uint group = 0; group < 4; group++)
        {
            bool x = (group & 1) != 0;
            bool y = (group & 2) != 0;
            bool sel = rmap switch
            {
                4 => y,
                5 => !y,
                6 => x && y,
                7 => x || y,
                _ => x,
            };
            uint bits = ((y ? 1u : 0u) << 9) | ((sel ? 1u : 0u) << 8) | ((x ? 1u : 0u) << 2);
            _rbase[group] = unchecked((ushort)(bits ^ rbase));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort TranslateReg(uint reg)
    {
        uint group = (reg >> 2) & 3;
        return unchecked((ushort)(_rbase[group] + reg - (reg & ~3u)));
    }

    private static int Sext20(uint value)
    {
        return unchecked((int)(value << 12)) >> 12;
    }

    private uint GetInterruptState()
    {
        uint hostInt = _partialInt;
        if ((_dmanextInt & _dmanextEnable) != 0)
        {
            hostInt |= DspxFDemanext;
        }

        if ((_consumedInt & _consumedEnable) != 0)
        {
            hostInt |= DspxFIntConsumed;
        }

        return hostInt;
    }

    private void UpdateHostInterrupt()
    {
        InterruptHandler?.Invoke((GetInterruptState() & _dspxIntEnable) != 0);
    }

    private uint ReadDmaStack(uint offset)
    {
        if (offset < 0x80)
        {
            int channel = (int)(offset / 4);
            uint reg = offset & 3;
            DmaChannel dma = _channels[channel];
            return reg switch
            {
                0 => dma.CurrentAddr,
                1 => unchecked((uint)dma.CurrentCount),
                2 => dma.NextAddr,
                3 => dma.NextCount,
                _ => 0,
            };
        }

        if (offset < 0x100)
        {
            int channel = (int)((offset - 0x80) / 4);
            DmaChannel dma = _channels[channel];
            uint data = 0;
            if (dma.GoForever != 0)
            {
                data |= DspxFDmaGoForever;
            }

            if (dma.NextValid != 0)
            {
                data |= DspxFDmaNextvalid;
            }

            return data;
        }

        throw new InvalidOperationException(
            FormattableString.Invariant($"Unhandled DSPP DMA stack read at word offset 0x{offset:X}."));
    }

    private void WriteDmaStack(uint offset, uint data)
    {
        if (offset < 0x80)
        {
            switch (offset & 3)
            {
                case 0:
                    _shadowCurrentAddr = data;
                    break;
                case 1:
                    _shadowCurrentCount = data;
                    break;
                case 2:
                    _shadowNextAddr = data;
                    break;
                case 3:
                    _shadowNextCount = data;
                    break;
            }

            return;
        }

        if (offset < 0x100)
        {
            int channel = (int)((offset - 0x80) / 4);
            DmaChannel dma = _channels[channel];
            if ((data & DspxFShadowSetNextvalid) != 0)
            {
                dma.NextValid = (data & DspxFDmaNextvalid) != 0 ? (byte)1 : (byte)0;
            }

            if ((data & DspxFShadowSetForever) != 0)
            {
                dma.GoForever = (data & DspxFDmaGoForever) != 0 ? (byte)1 : (byte)0;
            }

            if ((data & DspxFShadowSetDmanext) != 0)
            {
                if ((data & DspxFIntDmanextEn) != 0)
                {
                    _dmanextEnable |= 1u << channel;
                }
                else
                {
                    _dmanextEnable &= ~(1u << channel);
                }
            }

            if ((data & DspxFShadowSetAddressCount) != 0)
            {
                if ((offset & 2) != 0)
                {
                    dma.NextAddr = _shadowNextAddr;
                    dma.NextCount = _shadowNextCount;
                }
                else
                {
                    dma.CurrentAddr = _shadowCurrentAddr;
                    dma.CurrentCount = unchecked((int)_shadowCurrentCount);
                }
            }

            return;
        }

        throw new InvalidOperationException(
            FormattableString.Invariant($"Unhandled DSPP DMA stack write at word offset 0x{offset:X}."));
    }

    private uint ReadExtControl(uint offset)
    {
        return offset switch
        {
            0x1000 or 0x1001 => GetInterruptState(),
            0x1002 or 0x1003 => _dspxIntEnable,
            0x1004 or 0x1005 => _dmanextInt,
            0x1006 => _dmanextEnable,
            0x1008 or 0x1009 => _consumedInt,
            0x100A or 0x100B => _consumedEnable,
            0x100C or 0x100D => _underoverInt,
            0x100E or 0x100F => _underoverEnable,
            0x1800 or 0x1801 => _dspxChannelEnable,
            0x1802 or 0x1803 => _dspxChannelDirection,
            0x1804 or 0x1805 => _dspxChannel8bit,
            0x1806 or 0x1807 => _dspxChannelSqxd,
            0x180F => _dspxChannelComplete,
            0x1810 => _audioDuration,
            0x1811 => _audioTime,
            0x181C => _dspxControl,
            _ => 0,
        };
    }

    private void WriteExtControl(uint offset, uint data)
    {
        switch (offset)
        {
            case 0x1000:
                _partialInt |= data & ~DspxFIntAllDma;
                UpdateHostInterrupt();
                break;
            case 0x1001:
                _partialInt &= ~(data & ~DspxFIntAllDma);
                UpdateHostInterrupt();
                break;
            case 0x1002:
                _dspxIntEnable |= data;
                UpdateHostInterrupt();
                break;
            case 0x1003:
                _dspxIntEnable &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x1004:
                _dmanextInt |= data;
                UpdateHostInterrupt();
                break;
            case 0x1005:
                _dmanextInt &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x1006:
                _dmanextEnable |= data;
                UpdateHostInterrupt();
                break;
            case 0x1008:
                _consumedInt |= data;
                UpdateHostInterrupt();
                break;
            case 0x1009:
                _consumedInt &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x100A:
                _consumedEnable |= data;
                UpdateHostInterrupt();
                break;
            case 0x100B:
                _consumedEnable &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x100C:
                _underoverInt |= data;
                UpdateHostInterrupt();
                break;
            case 0x100D:
                _underoverInt &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x100E:
                _underoverEnable |= data;
                UpdateHostInterrupt();
                break;
            case 0x100F:
                _underoverEnable &= ~data;
                UpdateHostInterrupt();
                break;
            case 0x1800:
                _dspxChannelEnable |= data;
                RefreshFifoDmaReadyBits(data);
                UpdateHostInterrupt();
                break;
            case 0x1801:
                _dspxChannelEnable &= ~data;
                RefreshFifoDmaReadyBits(data);
                UpdateHostInterrupt();
                break;
            case 0x1802:
                _dspxChannelDirection |= data;
                RefreshFifoDmaReadyBits(data);
                break;
            case 0x1803:
                _dspxChannelDirection &= ~data;
                RefreshFifoDmaReadyBits(data);
                break;
            case 0x1804:
                _dspxChannel8bit |= data;
                break;
            case 0x1805:
                _dspxChannel8bit &= ~data;
                break;
            case 0x1806:
                _dspxChannelSqxd |= data;
                break;
            case 0x1807:
                _dspxChannelSqxd &= ~data;
                break;
            case 0x180C:
                for (int i = 0; i < DmaChannelCount; i++)
                {
                    if ((data & (1u << i)) != 0)
                    {
                        ResetChannel(i);
                    }
                }

                break;
            case 0x1810:
                _audioDuration = unchecked((ushort)data);
                break;
            case 0x1811:
                _audioTime = data;
                break;
            case 0x181C:
                _dspxControl = data;
                break;
            case 0x181D:
                if ((data & 1) != 0)
                {
                    Reset();
                }

                break;
        }
    }

    private ushort InputRead()
    {
        return 0;
    }

    private void OutputWrite(uint offset, ushort data)
    {
        _outputs[offset & 7] = data;
    }

    private ushort FifoOscRead(uint offset)
    {
        int channel = (int)(offset / 8);
        uint reg = offset & 7;
        DmaChannel dma = _channels[channel];
        uint data;
        switch (reg)
        {
            case 0:
                data = dma.Depth == 0 ? dma.PrevCurrent : dma.Fifo[dma.DsppPtr];
                break;
            case 1:
                if (dma.Depth == 0)
                {
                    data = dma.PrevCurrent;
                }
                else if (dma.Depth == 1)
                {
                    data = dma.Fifo[dma.DsppPtr];
                }
                else
                {
                    data = dma.Fifo[(dma.DsppPtr + 1) & DmaFifoMask];
                }

                break;
            case 2:
                data = _lastOscCount;
                break;
            case 3:
                data = _oscPhase;
                break;
            case 4:
                data = ReadFifoToDspp(channel);
                break;
            case 5:
                data = dma.Depth;
                break;
            default:
                data = 0;
                break;
        }

        return unchecked((ushort)data);
    }

    private void FifoOscWrite(uint offset, ushort data)
    {
        int channel = (int)(offset / 8);
        uint reg = offset & 7;
        switch (reg)
        {
            case 2:
                _oscFreq = data;
                RunOscillator(channel);
                break;
            case 3:
                _oscPhase = data;
                break;
            case 4:
                WriteDsppToFifo(channel, unchecked((short)data));
                break;
        }
    }

    private ushort InputStatusRead()
    {
        return 1;
    }

    private void OutputControlWrite(ushort data)
    {
        if ((data & 1) != 0)
        {
            if (_outputFifoCount == OutputFifoDepth)
            {
                uint end = (_outputFifoStart + _outputFifoCount) & OutputFifoMask;
                _outputFifoStart = (_outputFifoStart + 2) & OutputFifoMask;
                _outputFifo[(end + 0) & OutputFifoMask] = _outputs[0];
                _outputFifo[(end + 1) & OutputFifoMask] = _outputs[1];
            }
            else
            {
                uint end = (_outputFifoStart + _outputFifoCount) & OutputFifoMask;
                _outputFifo[(end + 0) & OutputFifoMask] = _outputs[0];
                _outputFifo[(end + 1) & OutputFifoMask] = _outputs[1];
                _outputFifoCount += 2;
            }

            AdvanceAudioFrame();
        }
    }

    private void CpuInterruptWrite(ushort data)
    {
        _partialInt |= ((uint)data << 16) & 0xFFFF_0000u;
        UpdateHostInterrupt();
    }

    private ushort NoiseRead()
    {
        _noiseState = unchecked(1_664_525u * _noiseState + 1_013_904_223u);
        uint value = (_noiseState >> 16) | (_noiseState << 16);
        return unchecked((ushort)value);
    }

    private void AdvanceAudioTimer()
    {
        _audioTime++;
        _audioDuration = unchecked((ushort)(_audioDuration - 1));
        if (_audioDuration == 0xFFFF)
        {
            _partialInt |= DspxFIntTimer;
            UpdateHostInterrupt();
        }
    }

    private void AdvanceAudioFrame()
    {
        AdvanceAudioTimer();
        if (_flagAudlock != 0)
        {
            Reset();
        }
    }

    private void RunOscillator(int channel)
    {
        _oscPhase = unchecked(_oscPhase + _oscFreq);
        uint count = (_oscPhase >> 15) & 3;
        _oscPhase &= 0x7FFF;
        DmaChannel dma = _channels[channel];
        if (count > dma.Depth)
        {
            count = dma.Depth;
        }

        for (uint i = 0; i < count; i++)
        {
            ReadFifoToDspp(channel);
        }

        _lastOscCount = count;
    }

    private void WriteDmaToFifo(int channel, short value)
    {
        DmaChannel dma = _channels[channel];
        dma.Fifo[dma.DmaPtr] = unchecked((ushort)value);
        if (dma.Depth < DmaFifoDepth)
        {
            dma.DmaPtr = (dma.DmaPtr + 1) & DmaFifoMask;
            dma.Depth++;
            RefreshFifoDmaReady(channel);
        }
        else
        {
            throw new InvalidOperationException("DSPP DMA-to-FIFO overflow.");
        }
    }

    private void WriteDsppToFifo(int channel, short value)
    {
        DmaChannel dma = _channels[channel];
        dma.Fifo[dma.DsppPtr] = unchecked((ushort)value);
        if (dma.Depth < DmaFifoDepth)
        {
            dma.DsppPtr = (dma.DsppPtr + 1) & DmaFifoMask;
            dma.Depth++;
            RefreshFifoDmaReady(channel);
        }
        else
        {
            throw new InvalidOperationException("DSPP-to-FIFO overflow.");
        }
    }

    private ushort ReadFifoToDspp(int channel)
    {
        DmaChannel dma = _channels[channel];
        if (dma.Depth > 0)
        {
            ushort data = dma.Fifo[dma.DsppPtr];
            dma.DsppPtr = (dma.DsppPtr + 1) & DmaFifoMask;
            dma.Depth--;
            RefreshFifoDmaReady(channel);
            if (dma.Depth == 0 && (_dspxChannelComplete & (1u << channel)) != 0)
            {
                _consumedInt |= 1u << channel;
                UpdateHostInterrupt();
            }

            dma.PrevCurrent = data;
            return data;
        }

        _underoverInt |= 1u << channel;
        UpdateHostInterrupt();
        return unchecked((ushort)dma.PrevCurrent);
    }

    private ushort ReadFifoToDma(int channel)
    {
        DmaChannel dma = _channels[channel];
        ushort data = dma.Fifo[dma.DmaPtr];
        if (dma.Depth > 0)
        {
            dma.DmaPtr = (dma.DmaPtr + 1) & DmaFifoMask;
            dma.Depth--;
            RefreshFifoDmaReady(channel);
        }

        return data;
    }

    private void ServiceOutputDma(int channel)
    {
        DmaChannel dma = _channels[channel];
        if (dma.CurrentCount == 0)
        {
            return;
        }

        uint count = unchecked((uint)dma.CurrentCount);
        if (count > 4)
        {
            count = 4;
        }

        for (uint i = 0; i < count; i++)
        {
            ushort sample = ReadFifoToDma(channel);
            DmaWriteHandler?.Invoke(dma.CurrentAddr++, unchecked((byte)(sample >> 8)));
            DmaWriteHandler?.Invoke(dma.CurrentAddr++, unchecked((byte)(sample & 0xFF)));
        }

        dma.CurrentCount -= (int)count;
        ProcessNextDma(channel);
    }

    private void ServiceInputDma(int channel)
    {
        DmaChannel dma = _channels[channel];
        if (dma.CurrentCount == 0)
        {
            return;
        }

        uint count = unchecked((uint)dma.CurrentCount);
        if (count > 4)
        {
            count = 4;
        }

        bool is8Bit = (_dspxChannel8bit & (1u << channel)) != 0;
        bool isSqxd = (_dspxChannelSqxd & (1u << channel)) != 0;
        if (is8Bit)
        {
            for (uint i = 0; i < count; i++)
            {
                sbyte curByte = unchecked((sbyte)(DmaReadHandler?.Invoke(dma.CurrentAddr++) ?? 0));
                short sample;
                if (isSqxd)
                {
                    sample = DecodeSqxd(curByte, unchecked((short)dma.PrevValue));
                    dma.PrevValue = unchecked((uint)sample);
                }
                else
                {
                    sample = unchecked((short)(curByte << 8));
                }

                WriteDmaToFifo(channel, sample);
            }
        }
        else
        {
            for (uint i = 0; i < count; i++)
            {
                int high = DmaReadHandler?.Invoke(dma.CurrentAddr++) ?? 0;
                int low = DmaReadHandler?.Invoke(dma.CurrentAddr++) ?? 0;
                short sample = unchecked((short)((high << 8) | low));
                WriteDmaToFifo(channel, sample);
            }
        }

        dma.CurrentCount -= (int)count;
        ProcessNextDma(channel);
    }

    private static short DecodeSqxd(sbyte data, short prev)
    {
        int temp = unchecked((sbyte)(data & 0xFE));
        int expanded = (temp * Math.Abs(temp)) << 1;
        if ((data & 1) != 0)
        {
            expanded >>= 2;
            return unchecked((short)(expanded + prev));
        }

        return unchecked((short)expanded);
    }

    private void ProcessNextDma(int channel)
    {
        DmaChannel dma = _channels[channel];
        if (dma.CurrentCount > 0)
        {
            return;
        }

        uint channelMask = 1u << channel;
        if (dma.NextValid != 0)
        {
            dma.CurrentAddr = dma.NextAddr;
            dma.CurrentCount = unchecked((int)dma.NextCount);
            if (dma.GoForever == 0)
            {
                dma.NextValid = 0;
            }

            _dspxChannelComplete &= ~channelMask;
            _dmanextInt |= channelMask;
            RefreshFifoDmaReady(channel);
            UpdateHostInterrupt();
            DmaRolloverHandler?.Invoke(channel);
        }
        else
        {
            _dspxChannelEnable &= ~channelMask;
            RefreshFifoDmaReady(channel);
        }
    }

    private void UpdateFifoDma()
    {
        uint mask = _fifoDmaReadyMask;
        if (mask == 0)
        {
            return;
        }

        int channel = BitOperations.Log2(mask);
        if ((_dspxChannelDirection & (1u << channel)) != 0)
        {
            ServiceOutputDma(channel);
        }
        else
        {
            ServiceInputDma(channel);
        }
    }

    private void ResetChannel(int channel)
    {
        DmaChannel dma = _channels[channel];
        _dspxChannelComplete &= ~(1u << channel);
        dma.DmaPtr = 0;
        dma.DsppPtr = 0;
        dma.Depth = 0;
        RefreshFifoDmaReady(channel);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Operand
    {
        public int Value;
        public int Addr;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OperandSlot
    {
        public int Value;
        public byte Kind;
        public byte Flags;
    }

    private sealed class DmaChannel
    {
        public uint CurrentAddr;
        public int CurrentCount;
        public uint NextAddr;
        public uint NextCount;
        public uint PrevValue;
        public uint PrevCurrent;
        public byte GoForever;
        public byte NextValid;
        public ushort[] Fifo { get; } = new ushort[DmaFifoDepth];
        public uint DmaPtr;
        public uint DsppPtr;
        public uint Depth;
    }
}
