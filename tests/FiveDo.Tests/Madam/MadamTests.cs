using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Madam;
using FiveDo.Memory;
using FiveDo.Tests.TestUtilities;
using CelFsmState = FiveDo.Madam.CelFsmState;
using MadamChip = FiveDo.Madam.Madam;

namespace FiveDo.Tests.Madam;

public sealed class MadamTests
{
    [Fact]
    public void Reset_SetsReferenceDefaults()
    {
        var madam = new MadamChip();

        Assert.Equal(0x29u, madam.Peek(0x04));
        Assert.Equal(0x01020000u, madam.Peek(0x00));
        Assert.Equal(0xfffffffeu, madam.Peek(0x574) + 2);
        Assert.Equal(CelFsmState.Idle, madam.Fsm);
        Assert.Equal(0u, madam.Peek(0x28));
    }

    [Fact]
    public void Fsm_StatusAndTransitions()
    {
        var madam = new MadamChip();

        madam.Poke(0x100, 0);
        Assert.Equal(CelFsmState.InProcess, madam.Fsm);
        Assert.Equal(0x10u, madam.Peek(0x28));

        madam.Poke(0x10c, 0);
        Assert.Equal(CelFsmState.Suspended, madam.Fsm);
        Assert.Equal(0x30u, madam.Peek(0x28));

        madam.Poke(0x108, 0);
        Assert.Equal(CelFsmState.InProcess, madam.Fsm);

        madam.Poke(0x104, 0);
        Assert.Equal(CelFsmState.Idle, madam.Fsm);
        Assert.Equal(0u, madam.Peek(0x28));
        Assert.Equal(0u, madam.Peek(0x5a4));
    }

    [Fact]
    public void VdlHead_ForwardsToVdlp()
    {
        var vdlp = new FakeVdlp();
        var madam = new MadamChip { Vdlp = vdlp };

        madam.Poke(0x580, 0x2b0000);

        Assert.Equal(1, vdlp.CallCount);
        Assert.Equal(0x2b0000u, vdlp.LastAddress);
        Assert.Equal(0u, madam.Peek(0x580));
    }

    [Fact]
    public void MctlDmaFlags_DefaultEnabledUntilWritten()
    {
        var madam = new MadamChip();
        Assert.True(madam.ClutDmaEnabled);
        Assert.True(madam.VideoDmaEnabled);

        madam.Poke(0x008, 0);
        Assert.False(madam.ClutDmaEnabled);
        Assert.False(madam.VideoDmaEnabled);

        madam.Poke(0x008, 0x2000 | 0x4000);
        Assert.True(madam.ClutDmaEnabled);
        Assert.True(madam.VideoDmaEnabled);
    }

    [Fact]
    public void Modulo_RegisterDecodesReadAndWriteValues()
    {
        var madam = new MadamChip();

        madam.Poke(0x130, 0x00000001);
        Assert.Equal(128, madam.ReadModulo);
        Assert.Equal(0, madam.WriteModulo);

        madam.Poke(0x130, 0x00000100);
        Assert.Equal(0, madam.ReadModulo);
        Assert.Equal(128, madam.WriteModulo);

        madam.Poke(0x130, 0x00000002);
        Assert.Equal(512 * 4, madam.ReadModulo);
        Assert.Equal(0, madam.WriteModulo);

        madam.Poke(0x130, 0x00000080);
        Assert.Equal(1024 * 4, madam.ReadModulo);
    }

    [Fact]
    public void MatrixCommand1_Multiplies4x4ByVector()
    {
        var madam = new MadamChip();
        madam.Poke(0x600, 0x10000);
        madam.Poke(0x640, 0x20000);

        madam.Poke(0x7fc, 1);
        madam.Poke(0x7fc, 0);

        Assert.Equal(131072u, madam.Peek(0x660));
        Assert.Equal(0u, madam.Peek(0x664));
        Assert.Equal(0u, madam.Peek(0x7fc));
    }

    [Fact]
    public void MatrixCommand2_Multiplies3x3ByVector()
    {
        var madam = new MadamChip();
        madam.Poke(0x600, 0x8000);
        madam.Poke(0x640, 0x40000);

        madam.Poke(0x7fc, 2);
        madam.Poke(0x7fc, 0);

        Assert.Equal(131072u, madam.Peek(0x660));
    }

    [Fact]
    public void MatrixCommand3_HandlesDivisionByZero()
    {
        var madam = new MadamChip();
        madam.Poke(0x600, 0x10000);
        madam.Poke(0x640, 0x20000);
        madam.Poke(0x680, 0);
        madam.Poke(0x684, 0);

        madam.Poke(0x7fc, 3);
        madam.Poke(0x7fc, 0);

        Assert.Equal(0u, madam.Peek(0x668));
    }

    [Fact]
    public void MatrixCommand3_UsesNfracScale()
    {
        var madam = new MadamChip();
        madam.Poke(0x600, 0x10000);
        madam.Poke(0x610, 0x10000);
        madam.Poke(0x620, 0x10000);
        madam.Poke(0x640, 0x10000);
        madam.Poke(0x680, 1);
        madam.Poke(0x684, 0);

        madam.Poke(0x7fc, 3);
        madam.Poke(0x7fc, 0);

        Assert.Equal(1u, madam.Peek(0x660));
        Assert.Equal(1u, madam.Peek(0x664));
        Assert.Equal(0x10000u, madam.Peek(0x668));
    }

    [Fact]
    public void MatrixCommand0_LatchesPreviousResults()
    {
        var madam = new MadamChip();
        madam.Poke(0x600, 0x10000);
        madam.Poke(0x640, 0x20000);

        madam.Poke(0x7fc, 1);
        madam.Poke(0x7fc, 0);

        Assert.Equal(131072u, madam.Peek(0x660));
    }

    [Fact]
    public void KeyPressed_CopiesAndFillsRemainder()
    {
        var madam = new MadamChip();

        madam.KeyPressed(new byte[] { 1, 2, 3, 4 });

        Assert.Equal(1, madam.PbusQueue[0]);
        Assert.Equal(4, madam.PbusQueue[3]);
        for (var i = 4; i < 20; i++)
        {
            Assert.Equal(0xff, madam.PbusQueue[i]);
        }
    }

    [Fact]
    public void PbusDma_WritesQueueWordAndRaisesFiq()
    {
        var memory = new FiveDoMemory();
        var interrupts = new FakeInterruptSink();
        var madam = new MadamChip { Bus = memory.Bus, Interrupts = interrupts };
        madam.KeyPressed(new byte[] { 0x11, 0x22, 0x33, 0x44 });
        madam.Poke(0x570, 0x1000);
        madam.Poke(0x574, 8);
        madam.Poke(0x578, 0);

        madam.Poke(0x08, 0x8000);

        Assert.Equal(0x44332211u, memory.Ram.Read32(0x1004));
        Assert.Equal(1, madam.PbusReadCount);
        Assert.Equal(1, interrupts.GenerateCount);
        Assert.Equal(1u, interrupts.LastReason2);
        Assert.Equal(0xfffffffeu, madam.Peek(0x574) + 2);
    }

    [Fact]
    public void PbusDma_WritesFiveQueueWords()
    {
        var memory = new FiveDoMemory();
        var interrupts = new FakeInterruptSink();
        var madam = new MadamChip { Bus = memory.Bus, Interrupts = interrupts };
        madam.KeyPressed(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 });
        madam.Poke(0x570, 0x1000);
        madam.Poke(0x574, 24);
        madam.Poke(0x578, 0);

        madam.Poke(0x08, 0x8000);

        Assert.Equal(0x04030201u, memory.Ram.Read32(0x1004));
        Assert.Equal(0x08070605u, memory.Ram.Read32(0x1008));
        Assert.Equal(0x0c0b0a09u, memory.Ram.Read32(0x100c));
        Assert.Equal(0x100f0e0du, memory.Ram.Read32(0x1010));
        Assert.Equal(0xffffffffu, memory.Ram.Read32(0x1014));
        Assert.Equal(1, interrupts.GenerateCount);
        Assert.Equal(0xfffffffeu, madam.Peek(0x574) + 2);
    }

    [Fact]
    public void PbusDma_IgnoresNegativeLengthButStillAcknowledges()
    {
        var memory = new FiveDoMemory();
        var interrupts = new FakeInterruptSink();
        var madam = new MadamChip { Bus = memory.Bus, Interrupts = interrupts };
        madam.KeyPressed(new byte[] { 1, 2, 3, 4 });
        madam.Poke(0x570, 0x1000);
        madam.Poke(0x574, 0xfffffffc);
        madam.Poke(0x08, 0x8000);

        Assert.Equal(0u, memory.Ram.Read32(0x1000));
        Assert.Equal(0, madam.PbusReadCount);
        Assert.Equal(1, interrupts.GenerateCount);
        Assert.Equal(0xfffffffeu, madam.Peek(0x574) + 2);
        Assert.Equal(0u, madam.Peek(0x08) & 0x8000u);
    }

    [Fact]
    public void LoadPlut_ReadsSwappedHalfwords()
    {
        var memory = new FiveDoMemory();
        var madam = new MadamChip { Ram = memory.Ram };
        memory.Ram.Write16(0x1000, 0xaaaa);
        memory.Ram.Write16(0x1002, 0xbbbb);
        memory.Ram.Write16(0x1004, 0xcccc);
        memory.Ram.Write16(0x1006, 0xdddd);

        madam.LoadPlut(0x1000, 4);

        Assert.Equal(0xbbbb, madam.Plut[0]);
        Assert.Equal(0xaaaa, madam.Plut[1]);
        Assert.Equal(0xdddd, madam.Plut[2]);
        Assert.Equal(0xcccc, madam.Plut[3]);
    }

    [Fact]
    public void SaveLoad_RoundtripsRegistersAndFsm()
    {
        var madam = new MadamChip();
        madam.Poke(0x100, 0);
        madam.Poke(0x600, 0x1234);
        madam.KeyPressed(new byte[] { 9, 8, 7 });

        var writer = new StateWriter();
        madam.Save(writer);
        var copy = new MadamChip();
        copy.Load(new StateReader(writer.ToArray()));

        Assert.Equal(CelFsmState.InProcess, copy.Fsm);
        Assert.Equal(0x1234u, copy.Peek(0x600));
        Assert.Equal(9, copy.PbusQueue[0]);
        Assert.Equal(0xff, copy.PbusQueue[3]);
    }

    [Fact]
    public void FreeDoCelTiming_DrawsSynchronouslyAndReturnsToIdle()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;

        madam.CelTiming = CelTimingMode.FreeDoCompatible;
        madam.Poke(0x100, 0);
        var cycles = madam.HandleCel();

        Assert.True(cycles > 0);
        Assert.Equal(CelFsmState.Idle, madam.Fsm);
        Assert.False(madam.CelDrawPending);
        Assert.Equal(0UL, madam.CelBusyCyclesRemaining);
        Assert.Equal(0, madam.CelPixelsDrawn);
        Assert.Equal(1, madam.CelCelsProcessed);
    }

    [Fact]
    public void OperaCelTiming_DefersTheDrawAndHoldsStatusBusyUntilTheDeadline()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;

        madam.Poke(0x100, 0);

        Assert.Equal(CelFsmState.InProcess, madam.Fsm);
        Assert.True(madam.CelDrawPending);
        Assert.Equal(0x10u, madam.Peek(0x28));

        Assert.True(madam.TickCel(0));
        Assert.False(madam.CelDrawPending);
        Assert.Equal(CelFsmState.InProcess, madam.Fsm);
        Assert.Equal(0x10u, madam.Peek(0x28));
        Assert.Equal(4, madam.CelPixelsDrawn);
        Assert.Equal(1, madam.CelCelsProcessed);
        Assert.Equal(69UL, madam.CelBusyCyclesRemaining);

        Assert.False(madam.TickCel(68));
        Assert.Equal(1UL, madam.CelBusyCyclesRemaining);
        Assert.Equal(CelFsmState.InProcess, madam.Fsm);

        Assert.False(madam.TickCel(1));
        Assert.Equal(0UL, madam.CelBusyCyclesRemaining);
        Assert.Equal(CelFsmState.Idle, madam.Fsm);
        Assert.Equal(0u, madam.Peek(0x28));
    }

    [Fact]
    public void OperaCelTiming_PauseFreezesTheBusyCountdown()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;

        madam.Poke(0x100, 0);
        Assert.True(madam.TickCel(0));
        ulong busy = madam.CelBusyCyclesRemaining;

        madam.Poke(0x10c, 0);
        Assert.Equal(CelFsmState.Suspended, madam.Fsm);
        Assert.False(madam.TickCel(10_000));
        Assert.Equal(busy, madam.CelBusyCyclesRemaining);

        madam.Poke(0x108, 0);
        Assert.Equal(CelFsmState.InProcess, madam.Fsm);
        Assert.False(madam.TickCel((uint)busy));
        Assert.Equal(CelFsmState.Idle, madam.Fsm);
    }

    [Fact]
    public void OperaCelTiming_StartDuringBusyReplacesThePendingPeriod()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;

        madam.Poke(0x100, 0);
        Assert.True(madam.TickCel(0));
        ulong first = madam.CelBusyCyclesRemaining;

        madam.Poke(0x5a4, 0x100);
        madam.Poke(0x100, 0);
        Assert.True(madam.CelDrawPending);
        Assert.True(madam.TickCel(10));

        Assert.Equal(first, madam.CelBusyCyclesRemaining);
        Assert.Equal(4, madam.CelPixelsDrawn);
        Assert.Equal(1, madam.CelCelsProcessed);
    }

    [Fact]
    public void OperaCelTiming_SaveLoadRestoresTheBusyDeadline()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;

        madam.Poke(0x100, 0);
        Assert.True(madam.TickCel(0));
        Assert.False(madam.TickCel(10));

        var writer = new StateWriter();
        madam.Save(writer);
        var copy = new MadamChip { CelTiming = CelTimingMode.OperaBusy, ArmClock = 12_500_000 };
        copy.Load(new StateReader(writer.ToArray()));

        Assert.Equal(CelFsmState.InProcess, copy.Fsm);
        Assert.False(copy.CelDrawPending);
        Assert.Equal(madam.CelBusyCyclesRemaining, copy.CelBusyCyclesRemaining);
        Assert.False(copy.TickCel((uint)copy.CelBusyCyclesRemaining));
        Assert.Equal(CelFsmState.Idle, copy.Fsm);
    }

    [Fact]
    public void OperaCelTiming_WritesBusyTraceLine()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;
        using var writer = new StringWriter();
        madam.CelTraceWriter = writer;

        madam.Poke(0x100, 0);
        Assert.True(madam.TickCel(0));

        var trace = writer.ToString();
        Assert.Contains("cel-list cels=1 pixels=4 texels=0 busy=69", trace, StringComparison.Ordinal);
    }

    [Fact]
    public void KeyPressed_PreservesAnEightDeviceChain()
    {
        var madam = new MadamChip();
        var packet = new byte[64];
        for (var i = 0; i < packet.Length; i++)
        {
            packet[i] = (byte)i;
        }

        madam.KeyPressed(packet);

        Assert.Equal(256, madam.PbusQueue.Length);
        Assert.Equal(63, madam.PbusQueue[63]);
        Assert.Equal(0xFF, madam.PbusQueue[64]);
        Assert.Equal(0xFF, madam.PbusQueue[255]);
    }

    [Fact]
    public void SaveState_RoundTripsTheExpandedPbusQueue()
    {
        var madam = new MadamChip();
        var packet = new byte[256];
        packet[255] = 0x5A;
        madam.KeyPressed(packet);

        var writer = new StateWriter();
        writer.WriteSection(madam);
        var reader = new StateReader(writer.ToArray());
        var copy = new MadamChip();
        copy.Load(reader.ReadSection());

        Assert.Equal(0x5A, copy.PbusQueue[255]);
    }

    [Fact]
    public void LoadVersionOneState_DerivesThePendingFlagFromTheFsm()
    {
        (FiveDoMemory memory, MadamChip madam) = CreatePackedCelScene();
        _ = memory;
        madam.Poke(0x100, 0);

        var writer = new StateWriter();
        writer.WriteSection(new VersionOneSection(madam));

        var copy = new MadamChip { CelTiming = CelTimingMode.OperaBusy, ArmClock = 12_500_000 };
        var reader = new StateReader(writer.ToArray());
        copy.Load(reader.ReadSection());

        Assert.Equal(CelFsmState.InProcess, copy.Fsm);
        Assert.True(copy.CelDrawPending);
        Assert.Equal(0UL, copy.CelBusyCyclesRemaining);
    }

    [Fact]
    public void OperaCelTiming_EmptyListReturnsToIdle()
    {
        var memory = new FiveDoMemory();
        var madam = new MadamChip
        {
            Ram = memory.Ram,
            CelTiming = CelTimingMode.OperaBusy,
        };

        madam.Poke(0x100, 0);
        Assert.True(madam.TickCel(0));

        Assert.Equal(CelFsmState.Idle, madam.Fsm);
        Assert.Equal(0UL, madam.CelBusyCyclesRemaining);
    }

    [Fact]
    public void SaveLoad_PreservesRetainedCelGeometryAndPixelControl()
    {
        const uint ccb1 = 0x100;
        const uint ccb2 = 0x180;
        const uint source = 0x200;
        const uint frameBuffer = 0x2000;
        var memoryA = new FiveDoMemory();
        var madamA = new MadamChip { Ram = memoryA.Ram, ArmClock = 12_500_000 };
        madamA.Poke(0x130, 0x1414);
        madamA.Poke(0x134, 0x00070007);
        madamA.Poke(0x138, frameBuffer);
        madamA.Poke(0x13c, frameBuffer);

        CcbControl firstFlags = CcbControl.NextPointerAbsolute
                                | CcbControl.SourcePointerAbsolute
                                | CcbControl.LoadSize
                                | CcbControl.LoadPerspective
                                | CcbControl.LoadPixelProcessor
                                | CcbControl.HasPosition
                                | CcbControl.Clockwise
                                | CcbControl.Last;
        memoryA.Ram.Write32(ccb1, (uint)firstFlags);
        memoryA.Ram.Write32(ccb1 + 4, 0);
        memoryA.Ram.Write32(ccb1 + 8, source);
        memoryA.Ram.Write32(ccb1 + 12, 0);
        memoryA.Ram.Write32(ccb1 + 16, 0);
        memoryA.Ram.Write32(ccb1 + 20, 0);
        memoryA.Ram.Write32(ccb1 + 24, 0x00200000);
        memoryA.Ram.Write32(ccb1 + 28, 0);
        memoryA.Ram.Write32(ccb1 + 32, 0);
        memoryA.Ram.Write32(ccb1 + 36, 0x00020000);
        memoryA.Ram.Write32(ccb1 + 40, 0);
        memoryA.Ram.Write32(ccb1 + 44, 0);
        memoryA.Ram.Write32(ccb1 + 48, 0x00001f00);

        CcbControl secondFlags = CcbControl.NextPointerAbsolute
                                 | CcbControl.SourcePointerAbsolute
                                 | CcbControl.HasPosition
                                 | CcbControl.Clockwise
                                 | CcbControl.Last;
        memoryA.Ram.Write32(ccb2, (uint)secondFlags);
        memoryA.Ram.Write32(ccb2 + 4, 0);
        memoryA.Ram.Write32(ccb2 + 8, source);
        memoryA.Ram.Write32(ccb2 + 12, 0);
        memoryA.Ram.Write32(ccb2 + 16, 0);
        memoryA.Ram.Write32(ccb2 + 20, 0);

        memoryA.Ram.Write32(source, 6 | 0x10);
        memoryA.Ram.Write32(source + 4, 0);
        WriteBytes(memoryA, source + 8, 0x7f, 0xfe);

        madamA.Poke(0x5a4, ccb1);
        madamA.HandleCel();

        var snapshot = new StateWriter();
        snapshot.WriteSection(memoryA);
        snapshot.WriteSection(madamA);
        var snapshotReader = new StateReader(snapshot.ToArray());
        StateSectionReader memorySection = snapshotReader.ReadSection();
        StateSectionReader madamSection = snapshotReader.ReadSection();
        var memoryB = new FiveDoMemory();
        memoryB.Load(memorySection);
        var madamB = new MadamChip { Ram = memoryB.Ram, ArmClock = 12_500_000 };
        madamB.Load(madamSection);

        madamA.Poke(0x5a4, ccb2);
        madamA.HandleCel();
        madamB.Poke(0x5a4, ccb2);
        madamB.HandleCel();

        var anyPixels = false;
        for (uint offset = 0; offset < 0x100; offset += 4)
        {
            uint expected = memoryA.Ram.Read32(frameBuffer + offset);
            Assert.Equal(expected, memoryB.Ram.Read32(frameBuffer + offset));
            anyPixels |= expected != 0;
        }

        Assert.True(anyPixels);
    }

    private static (FiveDoMemory Memory, MadamChip Madam) CreatePackedCelScene()
    {
        const uint ccb = 0x100;
        const uint source = 0x200;
        const uint frameBuffer = 0x2000;

        var memory = new FiveDoMemory();
        var madam = new MadamChip
        {
            Ram = memory.Ram,
            CelTiming = CelTimingMode.OperaBusy,
            ArmClock = 12_500_000,
        };

        madam.Poke(0x130, 0x1414);
        madam.Poke(0x134, 0x00070007);
        madam.Poke(0x138, frameBuffer);
        madam.Poke(0x13c, frameBuffer);

        CcbControl flags = CcbControl.NextPointerAbsolute
                           | CcbControl.SourcePointerAbsolute
                           | CcbControl.LoadSize
                           | CcbControl.LoadPixelProcessor
                           | CcbControl.HasPosition
                           | CcbControl.Clockwise
                           | CcbControl.Last;

        memory.Ram.Write32(ccb, (uint)flags);
        memory.Ram.Write32(ccb + 4, 0);
        memory.Ram.Write32(ccb + 8, source);
        memory.Ram.Write32(ccb + 12, 0);
        memory.Ram.Write32(ccb + 16, 0);
        memory.Ram.Write32(ccb + 20, 0);
        memory.Ram.Write32(ccb + 24, 0x00200000);
        memory.Ram.Write32(ccb + 28, 0);
        memory.Ram.Write32(ccb + 32, 0);
        memory.Ram.Write32(ccb + 36, 0x00020000);
        memory.Ram.Write32(ccb + 40, 0x00001f00);

        memory.Ram.Write32(source, 6 | 0x10);
        memory.Ram.Write32(source + 4, 0);
        WriteBytes(memory, source + 8, 0x7f, 0xfe);

        madam.Poke(0x5a4, ccb);
        return (memory, madam);
    }

    private static void WriteBytes(FiveDoMemory memory, uint buffer, params byte[] bytes)
    {
        for (var i = 0; i < bytes.Length; i++)
        {
            memory.Ram.Write8(buffer + ((uint)i ^ 3), bytes[i]);
        }
    }

    private sealed class VersionOneSection : IStateSection
    {
        private readonly MadamChip _madam;

        internal VersionOneSection(MadamChip madam)
        {
            _madam = madam;
        }

        public uint Id => StateSectionIds.Madam;

        public ushort Version => 1;

        public void Save(IStateWriter writer)
        {
            // Version-1 MADAM sections stored the historical 20-byte PBUS queue. Wrap the
            // current writer so the payload keeps the old queue length while the versions
            // of the other fields stay current.
            var payload = new StateWriter();
            _madam.Save(new LegacyQueueWriter(payload));
            writer.WriteBytes(payload.ToArray());
        }

        public void Load(IStateReader reader)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class LegacyQueueWriter(IStateWriter inner) : IStateWriter
    {
        public int Length => inner.Length;

        public void WriteByte(byte value) => inner.WriteByte(value);

        public void WriteUInt16(ushort value) => inner.WriteUInt16(value);

        public void WriteUInt32(uint value) => inner.WriteUInt32(value);

        public void WriteUInt64(ulong value) => inner.WriteUInt64(value);

        public void WriteInt32(int value) => inner.WriteInt32(value);

        public void WriteInt64(long value) => inner.WriteInt64(value);

        public void WriteSingle(float value) => inner.WriteSingle(value);

        public void WriteDouble(double value) => inner.WriteDouble(value);

        public void WriteBoolean(bool value) => inner.WriteBoolean(value);

        public void WriteBytes(ReadOnlySpan<byte> value) =>
            inner.WriteBytes(value.Length >= 256 ? value[..20] : value);

        public void WriteString(string value) => inner.WriteString(value);
    }
}
