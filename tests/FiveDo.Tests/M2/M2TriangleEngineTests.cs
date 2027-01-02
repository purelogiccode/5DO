using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2TriangleEngineTests
{
    private const uint RamBase = 0x4000_0000;
    private const int RamSize = 8 * 1024 * 1024;
    private const uint FramebufferAddress = 0x4060_0000;
    private const uint ListAddress = 0x4070_0000;
    private const uint Width = 160;
    private const uint Height = 120;

    [Fact]
    public void Registers_SupportWriteModesMirroringAndStateRoundTrip()
    {
        var scheduler = new M2Scheduler();
        var engine = new M2TriangleEngine(scheduler);

        engine.WriteUInt32(0x0000, 0x0000_0012);
        Assert.Equal(0x0000_0012u, engine.ReadUInt32(0x0000));
        engine.WriteUInt32(0x1000, 0x0000_0005); // mode 2: set bits
        Assert.Equal(0x0000_0017u, engine.ReadUInt32(0x0000));
        engine.WriteUInt32(0x1800, 0x0000_0003); // mode 3: clear bits
        Assert.Equal(0x0000_0014u, engine.ReadUInt32(0x0000));

        // SE vertex state at unit 1 register 67 (the port includes all 68 union words).
        engine.WriteUInt32(0x210C, 0x0102_0304);
        Assert.Equal(0x0102_0304u, engine.ReadUInt32(0x210C));
        Assert.Equal(0x0102_0304u, engine.ReadUInt32(0x310C));
        Assert.Throws<NotSupportedException>(() => engine.WriteUInt32(0x290C, 1));

        // Unit 4 uses write-mode handling and rejects invalid mode 1.
        engine.WriteUInt32(0x8004, 0x1122_3344);
        engine.WriteByte(0x8004, 0xAA);
        Assert.Equal(0xAA22_3344u, engine.ReadUInt32(0x8004));
        engine.WriteUInt16(0x8006, 0xBBCC);
        Assert.Equal(0xAA22_BBCCu, engine.ReadUInt32(0x8004));
        Assert.Throws<NotSupportedException>(() => engine.WriteUInt32(0x8800, 1));

        // PIP RAM ignores write modes, matching MAME's direct assignment.
        engine.WriteUInt32(0x6800, 0xDEAD_BEEF);
        Assert.Equal(0xDEAD_BEEFu, engine.GetPipWord(0));
        Assert.Equal(0xDEAD_BEEFu, engine.ReadUInt32(0x6000));
        Assert.Equal(0u, engine.ReadUInt32(0xA000));

        engine.Tram.WriteUInt32(4, 0xCAFE_BABE);
        ulong writes = engine.RegisterWriteCount;
        var writer = new StateWriter();
        engine.Save(writer);

        var restored = new M2TriangleEngine(new M2Scheduler());
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(engine.ReadUInt32(0x0000), restored.ReadUInt32(0x0000));
        Assert.Equal(engine.ReadUInt32(0x8004), restored.ReadUInt32(0x8004));
        Assert.Equal(engine.GetPipWord(0), restored.GetPipWord(0));
        Assert.Equal(0xCAFE_BABEu, restored.Tram.ReadUInt32(4));
        Assert.Equal(writes, restored.RegisterWriteCount);
    }

    [Fact]
    public void InterruptsAndCommandExecution_UpdateStatusAndRegisters()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        var generalStates = new List<bool>();
        var deferredStates = new List<bool>();
        var immediateInstructionStates = new List<bool>();
        var listEndStates = new List<bool>();
        engine.GeneralInterruptHandler = generalStates.Add;
        engine.DeferredInstructionInterruptHandler = deferredStates.Add;
        engine.ImmediateInstructionInterruptHandler = immediateInstructionStates.Add;
        engine.ListEndInterruptHandler = listEndStates.Add;

        engine.WriteUInt32(0x0020, 0x0000_0F00); // int enable
        engine.WriteUInt32(0x0024, 0x0000_0100); // int status: deferred instruction
        Assert.True(generalStates[^1]);
        Assert.True(deferredStates[^1]);
        engine.WriteUInt32(0x0024, 0);
        Assert.False(generalStates[^1]);
        Assert.False(deferredStates[^1]);

        engine.WriteUInt32(0x0024, 0x0000_0200);
        Assert.True(immediateInstructionStates[^1]);
        engine.WriteUInt32(0x0024, 0);
        Assert.False(immediateInstructionStates[^1]);

        engine.WriteUInt32(0x0014, 0x0000_0008); // TEDCntl INT sets INTSTAT_IMMEDIATE
        Assert.NotEqual(0u, engine.ReadUInt32(0x0024) & 0x0008_0000u);
        engine.WriteUInt32(0x0024, 0);

        engine.WriteUInt32(0x0010, 0x4070_0020);
        engine.WriteUInt32(0x0014, 0x0000_0002); // TEDCntl JA
        Assert.Equal(0x4070_0020u, engine.ReadUInt32(0x001C));
        engine.WriteUInt32(0x0010, 0x0000_0010);
        engine.WriteUInt32(0x0014, 0x0000_0004); // TEDCntl JR
        Assert.Equal(0x4070_0030u, engine.ReadUInt32(0x001C));
        engine.WriteUInt32(0x0014, 0x0000_0020); // TEDCntl SYNC is a no-op
        Assert.Equal(0x4070_0030u, engine.ReadUInt32(0x001C));

        uint[] list = [0x1000_8054, 0xDEAD_BEEF]; // write unit4 register 21
        LoadList(ram, list);
        engine.WriteUInt32(0x0008, ListAddress);
        engine.WriteUInt32(0x0018, ListAddress + (uint)list.Length * 4);
        engine.WriteUInt32(0x100C, 0x0000_0020); // TEICntl STRT in SET mode
        Assert.Equal(0xDEAD_BEEFu, engine.ReadUInt32(0x8054));
        Assert.Equal(ListAddress + (uint)list.Length * 4, engine.ReadUInt32(0x001C));
        Assert.NotEqual(0u, engine.ReadUInt32(0x0024) & 0x0000_0400u);
        Assert.True(listEndStates[^1]);

        // Restart executes from the current IRP without reloading TEICntlData.
        LoadList(ram, [0x1000_8054, 0xCAFE_BABE]);
        engine.WriteUInt32(0x0010, ListAddress);
        engine.WriteUInt32(0x0014, 0x0000_0002); // JA to list start
        engine.WriteUInt32(0x000C, 0x0000_0010); // TEICntl RSTRT
        Assert.Equal(0xCAFE_BABEu, engine.ReadUInt32(0x8054));
        Assert.Equal(ListAddress + 8, engine.ReadUInt32(0x001C));

        // A single register-write command can write multiple consecutive registers.
        LoadList(ram, [0x1001_8054, 0x1111_2222, 0x3333_4444]);
        engine.WriteUInt32(0x0008, ListAddress);
        engine.WriteUInt32(0x0018, ListAddress + 12);
        engine.WriteUInt32(0x100C, 0x0000_0020);
        Assert.Equal(0x1111_2222u, engine.ReadUInt32(0x8054));
        Assert.Equal(0x3333_4444u, engine.ReadUInt32(0x8058));

        // Invalid instruction sets UNIMPLEMENTED and stops.
        engine.WriteUInt32(0x0024, 0);
        uint[] badList = [0x5000_0000];
        LoadList(ram, badList);
        engine.WriteUInt32(0x0008, ListAddress);
        engine.WriteUInt32(0x0018, ListAddress + 8);
        engine.WriteUInt32(0x100C, 0x0000_0020);
        Assert.NotEqual(0u, engine.ReadUInt32(0x0024) & 0x0000_2000u);

        // Long vertex instructions are unsupported in MAME.
        LoadList(ram, [0x3000_0000]);
        engine.WriteUInt32(0x0008, ListAddress);
        engine.WriteUInt32(0x0018, ListAddress + 4);
        Assert.Throws<NotSupportedException>(() => engine.WriteUInt32(0x100C, 0x0000_0020));

        // Command-done timer sets INTSTAT_IMMEDIATE_INSTR when TEICntl INT is set.
        (M2Scheduler timerScheduler, M2Memory timerRam, M2TriangleEngine timerEngine) = CreateEngine();
        var immediateAfterDone = new List<bool>();
        timerEngine.ImmediateInstructionInterruptHandler = immediateAfterDone.Add;
        LoadList(timerRam, [0x1000_8054, 0x1234_5678]);
        timerEngine.WriteUInt32(0x0008, ListAddress);
        timerEngine.WriteUInt32(0x0018, ListAddress + 8);
        timerEngine.WriteUInt32(0x000C, 0x0000_0021); // STRT | INT
        Assert.Equal(0u, timerEngine.ReadUInt32(0x0024) & 0x0000_0200u);
        Assert.False(immediateAfterDone[^1]);
        timerScheduler.Advance(1);
        Assert.True(immediateAfterDone[^1]);
        Assert.NotEqual(0u, timerEngine.ReadUInt32(0x0024) & 0x0000_0200u);
        Assert.Equal(0u, timerEngine.ReadUInt32(0x0024) & 0x0008_0000u);
    }

    [Fact]
    public void Renders_ShadedTrianglesAndRasterModes()
    {
        var simpleVertices = new[]
        {
            V(10, 10, 1, 0, 0, 1),
            V(100, 10, 0, 1, 0, 1),
            V(10, 100, 0, 0, 1, 1),
        };

        (_, M2Memory ram32, M2TriangleEngine engine32) = CreateEngine();
        SetupSolid(engine32, bpp32: true);
        RunList(engine32, ram32, BuildList((FlagNew | FlagShad, simpleVertices)));
        AssertFramebufferHash(ram32, 4, 0xADD7C549CA0DD344ul);

        (_, M2Memory ram16, M2TriangleEngine engine16) = CreateEngine();
        SetupSolid(engine16, bpp32: false);
        RunList(engine16, ram16, BuildList((FlagNew | FlagShad, simpleVertices)));
        AssertFramebufferHash(ram16, 2, 0x018CAC2DEBB11097ul);

        (_, M2Memory ramDsp, M2TriangleEngine engineDsp) = CreateEngine();
        SetupSolid(engineDsp, bpp32: true);
        engineDsp.WriteUInt32(0x4000, 1);
        RunList(engineDsp, ramDsp, BuildList((FlagNew | FlagShad, [
            V(12, 18, 0.8f, 0.2f, 0.5f, 1),
            V(120, 35, 0.2f, 0.7f, 0.3f, 1),
            V(40, 108, 0.4f, 0.3f, 0.9f, 1),
        ])));
        AssertFramebufferHash(ramDsp, 4, 0xE00C8CA4356530F5ul);

        (_, M2Memory ramStrip, M2TriangleEngine engineStrip) = CreateEngine();
        SetupSolid(engineStrip, bpp32: true);
        uint[] stripList = BuildList(
            (FlagNew | FlagShad, [
                V(5, 5, 1, 0, 0, 1),
                V(70, 12, 0, 1, 0, 1),
                V(25, 65, 0, 0, 1, 1),
            ]),
            (FlagShad, [V(80, 70, 1, 1, 0, 1)]),
            (FlagNew | FlagShad | FlagRm, [
                V(90, 15, 0.2f, 0.5f, 0.8f, 1),
                V(140, 20, 0.8f, 0.5f, 0.2f, 1),
                V(115, 75, 0.1f, 0.9f, 0.4f, 1),
            ]),
            (FlagShad | FlagRm, [V(145, 90, 0.9f, 0.1f, 0.7f, 1)]));
        RunList(engineStrip, ramStrip, stripList);
        AssertFramebufferHash(ramStrip, 4, 0xA38D8AC4B2E0CB87ul);

        (_, M2Memory ramCcw, M2TriangleEngine engineCcw) = CreateEngine();
        SetupSolid(engineCcw, bpp32: true);
        RunList(engineCcw, ramCcw, BuildList((FlagNew | FlagShad, [
            V(10, 10, 0.8f, 0.2f, 0.5f, 1),
            V(10, 100, 0.2f, 0.7f, 0.3f, 1),
            V(100, 10, 0.4f, 0.3f, 0.9f, 1),
        ])));
        AssertFramebufferHash(ramCcw, 4, 0x551CE1F5EFBF1732ul);
    }

    [Fact]
    public void Renders_IndexedPointAndBilinearTextures()
    {
        (_, M2Memory ramPoint, M2TriangleEngine enginePoint) = CreateEngine();
        SetupTexturePipeline(enginePoint, ramPoint, mmdmaPip: false);
        SetupSolid(enginePoint, bpp32: true);
        WritePointTextureRegisters(enginePoint, 0x2000, 0x0200, 0x8200);
        enginePoint.WriteUInt32(0x4000, 4);
        enginePoint.WriteUInt32(0x0000, 0x38);
        RunList(enginePoint, ramPoint, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 0, 0, 0, 1, 0, 0, 0),
            V(110, 15, 0, 0, 0, 1, 0, 3, 0),
            V(15, 105, 0, 0, 0, 1, 0, 0, 3),
        ])));
        AssertFramebufferHash(ramPoint, 4, 0x7ED7B47C2044E287ul);

        (_, M2Memory ramBilinear, M2TriangleEngine engineBilinear) = CreateEngine();
        SetupTexturePipeline(engineBilinear, ramBilinear, mmdmaPip: false);
        SetupSolid(engineBilinear, bpp32: true);
        WritePointTextureRegisters(engineBilinear, 0x2020, 0x9200, 0x8459);
        engineBilinear.WriteUInt32(0x4000, 4);
        engineBilinear.WriteUInt32(0x0000, 0x38);
        RunList(engineBilinear, ramBilinear, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 0.9f, 0.3f, 0.1f, 1, 0, 0, 0),
            V(110, 15, 0.1f, 0.8f, 0.4f, 1, 0, 3, 0),
            V(15, 105, 0.4f, 0.2f, 0.9f, 1, 0, 0, 3),
        ])));
        AssertFramebufferHash(ramBilinear, 4, 0xA782C9B2761548EBul);
    }

    [Fact]
    public void Renders_PerspectiveAndMultiplyTextures()
    {
        (_, M2Memory ramPersp, M2TriangleEngine enginePersp) = CreateEngine();
        SetupTexturePipeline(enginePersp, ramPersp, mmdmaPip: false);
        SetupSolid(enginePersp, bpp32: true);
        WritePointTextureRegisters(enginePersp, 0x2000, 0x0200, 0x8200);
        enginePersp.WriteUInt32(0x4000, 0);
        enginePersp.WriteUInt32(0x0000, 0x38);
        RunList(enginePersp, ramPersp, BuildList((FlagNew | FlagShad | FlagText | FlagPrsp, [
            V(10, 10, 1, 0, 0, 1, 0.25f, 0, 0),
            V(110, 15, 0, 1, 0, 1, 0.5f, 3, 0),
            V(15, 105, 0, 0, 1, 1, 0.75f, 0, 3),
        ])));
        AssertFramebufferHash(ramPersp, 4, 0xA041710747554570ul);

        (_, M2Memory ramMult, M2TriangleEngine engineMult) = CreateEngine();
        SetupTexturePipeline(engineMult, ramMult, mmdmaPip: false);
        SetupSolid(engineMult, bpp32: true);
        WritePointTextureRegisters(engineMult, 0x2020, 0x9200, 0x33459);
        engineMult.WriteUInt32(0x4000, 4);
        engineMult.WriteUInt32(0x0000, 0x38);
        RunList(engineMult, ramMult, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 0.9f, 0.3f, 0.1f, 0.8f, 0, 0, 0),
            V(110, 15, 0.1f, 0.8f, 0.4f, 0.6f, 0, 3, 0),
            V(15, 105, 0.4f, 0.2f, 0.9f, 0.9f, 0, 0, 3),
        ])));
        AssertFramebufferHash(ramMult, 4, 0x1D9DF15048DC4A3Cul);
    }

    [Fact]
    public void FlatTopFixedPointWrapUsesSpecialCaseEndpointSwap()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        SetupSolid(engine, bpp32: true);

        // The top vertices are flat (y=10) with integer x 4095 and 4096.
        // scan_lr is true from the float x order, but 12-bit fixed-point XY
        // conversion wraps 4096 to 0, so x1 > x2 in edge state. MAME's
        // commented-out RL flat-top special case swaps the span endpoints.
        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(4096, 10, 0, 1, 0, 1),
            V(4095, 10, 0, 1, 0, 1),
            V(4095, 20, 0, 1, 0, 1),
        ])));

        uint framebufferOffset = FramebufferAddress - RamBase;
        int nonZero = 0;
        for (uint y = 10; y < 20; y++)
        {
            for (uint x = 0; x < Width; x++)
            {
                if (ram.ReadUInt32(framebufferOffset + (((y * Width) + x) * 4u)) != 0)
                {
                    nonZero++;
                }
            }
        }

        Assert.True(nonZero >= 1000);
        Assert.NotEqual(0u, ram.ReadUInt32(framebufferOffset + (((10u * Width) + 10u) * 4u)));
        Assert.NotEqual(0u, ram.ReadUInt32(framebufferOffset + (((19u * Width) + 159u) * 4u)));
    }

    [Fact]
    public void RegularTexLoad_CopiesDestinationRowBitsFromSourceRows()
    {
        const uint srcAddress = 0x4071_0000;
        const uint dstBaseBytes = 4;
        const uint rows = 6;
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        for (uint i = 0; i < 64; i++)
        {
            ram.WriteByte(srcAddress - RamBase + i, (byte)(((i * 37u) + 11u) & 0xFFu));
        }

        engine.WriteUInt32(0x6404, 0);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6414, dstBaseBytes);
        engine.WriteUInt32(0x6428, rows);
        engine.WriteUInt32(0x642C, (16u << 16) | 32u);
        engine.WriteUInt32(0x643C, 0x0408);
        engine.WriteUInt32(0x0014, 1);

        Assert.Equal(0, ReadRawTramByte(engine, dstBaseBytes - 1));
        for (uint row = 0; row < rows; row++)
        {
            uint srcOffset = srcAddress - RamBase + (row * 4);
            uint dstOffset = dstBaseBytes + (row * 2);
            Assert.Equal(ram.ReadByte(srcOffset), ReadRawTramByte(engine, dstOffset));
            Assert.Equal(ram.ReadByte(srcOffset + 1), ReadRawTramByte(engine, dstOffset + 1));
        }

        Assert.Equal(0, ReadRawTramByte(engine, dstBaseBytes + (rows * 2)));
    }

    [Fact]
    public void RegularTexLoad_CopiesUnalignedRowsBitAccurately()
    {
        const uint srcAddress = 0x4071_0000;
        const uint srcBitOffset = 3;
        const uint srcRowBits = 13;
        const uint dstRowBits = 11;
        const uint rows = 4;
        const uint dstBaseBytes = 1;
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        for (uint i = 0; i < 64; i++)
        {
            ram.WriteByte(srcAddress - RamBase + i, (byte)(((i * 29u) + 7u) & 0xFFu));
        }

        engine.WriteUInt32(0x6404, srcBitOffset);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6414, dstBaseBytes);
        engine.WriteUInt32(0x6428, rows);
        engine.WriteUInt32(0x642C, (dstRowBits << 16) | srcRowBits);
        engine.WriteUInt32(0x643C, 0x0408);
        engine.WriteUInt32(0x0014, 1);

        byte[] expected = new byte[0x4000];
        for (uint row = 0; row < rows; row++)
        {
            for (uint bit = 0; bit < dstRowBits; bit++)
            {
                uint srcBit = srcBitOffset + (row * srcRowBits) + bit;
                byte src = ram.ReadByte((srcAddress - RamBase) + (srcBit >> 3));
                uint value = ((uint)src >> (int)(7u - (srcBit & 7u))) & 1u;
                uint dstBit = (dstBaseBytes * 8u) + (row * dstRowBits) + bit;
                if (value != 0)
                {
                    expected[dstBit >> 3] |= (byte)(1u << (int)(7u - (dstBit & 7u)));
                }
            }
        }

        byte[] actual = new byte[0x4000];
        for (uint i = 0; i < actual.Length; i++)
        {
            actual[i] = ReadRawTramByte(engine, i);
        }

        Assert.Equal(expected, actual);

        (_, _, M2TriangleEngine zeroEngine) = CreateEngine();
        zeroEngine.WriteUInt32(0x6424, srcAddress);
        zeroEngine.WriteUInt32(0x6428, 0);
        zeroEngine.WriteUInt32(0x642C, 32u << 16);
        zeroEngine.WriteUInt32(0x0014, 1);
        zeroEngine.WriteUInt32(0x6428, 4);
        zeroEngine.WriteUInt32(0x642C, 0);
        zeroEngine.WriteUInt32(0x0014, 1);
        Assert.Equal(new byte[0x4000], zeroEngine.Tram.Span.ToArray());
    }

    [Fact]
    public void PipTextureLoads_MaskByteCountsToWholeWords()
    {
        const uint srcAddress = 0x4071_0000;
        (_, M2Memory pipRam, M2TriangleEngine pipEngine) = CreateEngine();
        for (uint i = 0; i < 8; i++)
        {
            pipRam.WriteByte(srcAddress - RamBase + i, (byte)(0x10 + i));
        }

        pipEngine.WriteUInt32(0x6404, 0x0200); // PIPLOAD
        pipEngine.WriteUInt32(0x6414, 0);
        pipEngine.WriteUInt32(0x6424, srcAddress);
        pipEngine.WriteUInt32(0x6428, 7);
        pipEngine.WriteUInt32(0x0014, 1);
        Assert.Equal(0x1011_1213u, pipEngine.GetPipWord(0));
        Assert.Equal(0u, pipEngine.GetPipWord(1));

        (_, M2Memory mmdmaRam, M2TriangleEngine mmdmaEngine) = CreateEngine();
        for (uint i = 0; i < 8; i++)
        {
            mmdmaRam.WriteByte(srcAddress - RamBase + i, (byte)(0x40 + i));
        }

        mmdmaEngine.WriteUInt32(0x6400, 8); // MMDMA PIP on
        mmdmaEngine.WriteUInt32(0x6404, 0x0100); // MMDMA
        mmdmaEngine.WriteUInt32(0x6414, 0);
        mmdmaEngine.WriteUInt32(0x6424, srcAddress);
        mmdmaEngine.WriteUInt32(0x6428, 7);
        mmdmaEngine.WriteUInt32(0x0014, 1);
        Assert.Equal(0x4041_4243u, mmdmaEngine.GetPipWord(0));
        Assert.Equal(0u, mmdmaEngine.GetPipWord(1));
    }

    [Fact]
    public void MmdmaTramLoad_WrapsSourceAtRamEnd()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        const uint srcAddress = RamBase + RamSize - 4;
        const uint dstBaseBytes = 8;
        byte[] expected = [0x11, 0x22, 0x33, 0x44, 0xA0, 0xA1, 0xA2, 0xA3];
        for (int i = 0; i < 4; i++)
        {
            ram.WriteByte((uint)RamSize - 4 + (uint)i, expected[i]);
            ram.WriteByte((uint)i, expected[4 + i]);
        }

        engine.WriteUInt32(0x6400, 4); // MMDMA TRAM on
        engine.WriteUInt32(0x6404, 0x0100); // MMDMA
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6414, dstBaseBytes);
        engine.WriteUInt32(0x6428, 8);
        engine.WriteUInt32(0x0014, 1);

        for (uint i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], ReadRawTramByte(engine, dstBaseBytes + i));
        }
    }

    [Fact]
    public void MmdmaPipLoad_WrapsSourceAtRamEnd()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        const uint srcAddress = RamBase + RamSize - 2;
        byte[] source = [0x11, 0x22, 0x33, 0x44, 0xA0, 0xA1, 0xA2, 0xA3];
        for (int i = 0; i < 2; i++)
        {
            ram.WriteByte((uint)RamSize - 2 + (uint)i, source[i]);
        }

        for (int i = 2; i < source.Length; i++)
        {
            ram.WriteByte((uint)(i - 2), source[i]);
        }

        engine.WriteUInt32(0x6400, 8); // MMDMA PIP on
        engine.WriteUInt32(0x6404, 0x0100); // MMDMA
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6428, (uint)source.Length);
        engine.WriteUInt32(0x0014, 1);

        Assert.Equal(0x1122_3344u, engine.GetPipWord(0));
        Assert.Equal(0xA0A1_A2A3u, engine.GetPipWord(1));
    }

    [Fact]
    public void PipLoad_WrapsSourceAtRamEnd()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        const uint srcAddress = RamBase + RamSize - 2;
        byte[] source = [0x11, 0x22, 0x33, 0x44];
        ram.WriteByte((uint)RamSize - 2, source[0]);
        ram.WriteByte((uint)RamSize - 1, source[1]);
        ram.WriteByte(0, source[2]);
        ram.WriteByte(1, source[3]);

        engine.WriteUInt32(0x6404, 0x0200); // PIPLOAD
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6428, (uint)source.Length);
        engine.WriteUInt32(0x0014, 1);

        Assert.Equal(0x1122_3344u, engine.GetPipWord(0));
    }

    [Fact]
    public void RegularTexLoad_MatchesMmdmaByteStreamAndSamplesLiteralTexels()
    {
        const uint srcAddress = 0x4071_0000;
        const uint dstBaseBytes = 8;
        (_, M2Memory ramMmdma, M2TriangleEngine engineMmdma) = CreateEngine();
        (_, M2Memory ramRegular, M2TriangleEngine engineRegular) = CreateEngine();
        for (uint i = 0; i < 48; i++)
        {
            byte value = (byte)(((i * 43u) + 19u) & 0xFFu);
            ramMmdma.WriteByte(srcAddress - RamBase + i, value);
            ramRegular.WriteByte(srcAddress - RamBase + i, value);
        }

        engineMmdma.WriteUInt32(0x6400, 4);
        engineMmdma.WriteUInt32(0x6404, 0x0100);
        engineMmdma.WriteUInt32(0x6424, srcAddress);
        engineMmdma.WriteUInt32(0x6414, dstBaseBytes);
        engineMmdma.WriteUInt32(0x6428, 24);
        engineMmdma.WriteUInt32(0x0014, 1);

        engineRegular.WriteUInt32(0x6404, 0);
        engineRegular.WriteUInt32(0x6424, srcAddress);
        engineRegular.WriteUInt32(0x6414, dstBaseBytes);
        engineRegular.WriteUInt32(0x6428, 6);
        engineRegular.WriteUInt32(0x642C, (32u << 16) | 32u);
        engineRegular.WriteUInt32(0x643C, 0x0408);
        engineRegular.WriteUInt32(0x0014, 1);

        Assert.Equal(engineMmdma.Tram.Span.ToArray(), engineRegular.Tram.Span.ToArray());

        (_, M2Memory ram16, M2TriangleEngine engine16) = CreateEngine();
        ram16.WriteByte(srcAddress - RamBase, 0xFD);
        ram16.WriteByte((srcAddress - RamBase) + 1, 0x55);
        LoadAndRenderLiteralTexture(engine16, ram16, srcAddress, 0x1605, 2, 0x801F0A15u);

        (_, M2Memory ram32, M2TriangleEngine engine32) = CreateEngine();
        ram32.WriteByte(srcAddress - RamBase, 0xFF);
        ram32.WriteByte((srcAddress - RamBase) + 1, 0x12);
        ram32.WriteByte((srcAddress - RamBase) + 2, 0x34);
        ram32.WriteByte((srcAddress - RamBase) + 3, 0x56);
        LoadAndRenderLiteralTexture(engine32, ram32, srcAddress, 0x1E78, 4, 0xFF123456u);
    }

    [Fact]
    public void Renders_MmdmaPipAndCompressedTextureLoads()
    {
        (_, M2Memory ramMmdma, M2TriangleEngine engineMmdma) = CreateEngine();
        SetupTexturePipeline(engineMmdma, ramMmdma, mmdmaPip: true);

        SetupSolid(engineMmdma, bpp32: true);
        WritePointTextureRegisters(engineMmdma, 0x2000, 0x9200, 0x33459);
        engineMmdma.WriteUInt32(0x4000, 4);
        engineMmdma.WriteUInt32(0x0000, 0x38);
        RunList(engineMmdma, ramMmdma, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 0.8f, 0.2f, 0.4f, 0.7f, 0, 0, 0),
            V(110, 15, 0.2f, 0.8f, 0.4f, 0.8f, 0, 3, 0),
            V(15, 105, 0.4f, 0.2f, 0.8f, 0.9f, 0, 0, 3),
        ])));
        AssertFramebufferHash(ramMmdma, 4, 0x2D8A1F931C10818Eul);

        (_, M2Memory ramCompressed, M2TriangleEngine engineCompressed) = CreateEngine();
        SetupSolid(engineCompressed, bpp32: true);
        ramCompressed.WriteUInt32(0x701000, 0);
        engineCompressed.WriteUInt32(0x643C, 0x0404);
        engineCompressed.WriteUInt32(0x6434, 0x0404);
        engineCompressed.WriteUInt32(0x6440, 2);
        engineCompressed.WriteUInt32(0x6404, 0x0400);
        engineCompressed.WriteUInt32(0x6424, 0x4070_1000);
        engineCompressed.WriteUInt32(0x6414, 0);
        engineCompressed.WriteUInt32(0x6428, 1);
        engineCompressed.WriteUInt32(0x0014, 1);
        ramCompressed.WriteUInt32(0x702000, 0);
        ramCompressed.WriteUInt32(0x702004, 0);
        ramCompressed.WriteUInt32(0x702008, 0x7F11_2233);
        engineCompressed.WriteUInt32(0x6404, 0x0200);
        engineCompressed.WriteUInt32(0x6424, 0x4070_2000);
        engineCompressed.WriteUInt32(0x6414, 0);
        engineCompressed.WriteUInt32(0x6428, 64);
        engineCompressed.WriteUInt32(0x0014, 1);
        engineCompressed.WriteUInt32(0x6400, 0);
        engineCompressed.WriteUInt32(0x6408, 0x2000);
        engineCompressed.WriteUInt32(0x640C, 0x0200);
        engineCompressed.WriteUInt32(0x6410, 0x8200);
        engineCompressed.WriteUInt32(0x6414, 0);
        engineCompressed.WriteUInt32(0x642C, 0);
        engineCompressed.WriteUInt32(0x6430, 0);
        engineCompressed.WriteUInt32(0x643C, 0x0404);
        engineCompressed.WriteUInt32(0x6440, 0x7F00_0000);
        engineCompressed.WriteUInt32(0x6444, 0);
        engineCompressed.WriteUInt32(0x4000, 4);
        engineCompressed.WriteUInt32(0x0000, 0x38);
        RunList(engineCompressed, ramCompressed, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 0, 0, 0, 1, 0, 0, 0),
            V(80, 15, 0, 0, 0, 1, 0, 1, 0),
            V(15, 80, 0, 0, 0, 1, 0, 0, 1),
        ])));
        AssertFramebufferHash(ramCompressed, 4, 0xA220880FCBA84182ul);
    }

    [Fact]
    public void CompressedTexLoad_DecodesStringRunAndTransparentGroups()
    {
        const uint srcAddress = 0x4071_0000;
        const uint dstBaseBytes = 4;
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        byte[] source = PackBits(
            (0x21, 8),
            (0x1A5, 9),
            (0x037, 9),
            (0x42, 8),
            (0x2, 2),
            (0x81, 8));
        for (int i = 0; i < source.Length; i++)
        {
            ram.WriteByte(srcAddress - RamBase + (uint)i, source[i]);
        }

        // Destination: 5-bit indexed color, 7-bit alpha, 1-bit SSB (13 bits).
        // Type 0: 4-bit indexed color + 4-bit alpha + SSB.
        // Type 1: 2-bit indexed color only.
        // Type 2: transparent constant.
        engine.WriteUInt32(0x643C, 0x0E75);
        engine.WriteUInt32(0x6434, (0x0402u << 16) | 0x0E44u);
        engine.WriteUInt32(0x6438, 0x0000_0100u);
        engine.WriteUInt32(0x6440, 0x0000_0012u);
        engine.WriteUInt32(0x6444, 0xD500_0003u);
        engine.WriteUInt32(0x6448, 0xBF00_000Au);
        engine.WriteUInt32(0x644C, 0);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6414, dstBaseBytes);
        engine.WriteUInt32(0x6428, 7);
        engine.WriteUInt32(0x6404, 0x0400);
        engine.WriteUInt32(0x0014, 1);

        byte[] expected = new byte[16];
        const int texelBits = 13;
        uint[] texels = [0x1AB7, 0x0339, 0x1AA5, 0x1AA5, 0x1AA5, 0x17EA, 0x17EA];
        int bitPos = (int)dstBaseBytes * 8;
        foreach (uint texel in texels)
        {
            for (int bit = texelBits - 1; bit >= 0; bit--)
            {
                if (((texel >> bit) & 1u) != 0)
                {
                    expected[bitPos >> 3] |= (byte)(1u << (7 - (bitPos & 7)));
                }

                bitPos++;
            }
        }

        for (uint i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], ReadRawTramByte(engine, i));
        }
    }

    [Fact]
    public void Blends_DestinationSourcesAndZBuffers()
    {
        var blendVertices = new[]
        {
            V(20, 20, 0.8f, 0.4f, 0.2f, 1),
            V(130, 30, 0.2f, 0.8f, 0.4f, 1),
            V(30, 100, 0.4f, 0.2f, 0.8f, 1),
        };

        (_, M2Memory ramBlend32, M2TriangleEngine engineBlend32) = CreateEngine();
        SetupSolid(engineBlend32, bpp32: true);
        const uint sourceAddress = 0x4062_0000;
        uint seed32 = 0xA5A5_A5A5;
        for (uint i = 0; i < Width * Height; i++)
        {
            seed32 = unchecked((seed32 * 1_664_525u) + 1_013_904_223u);
            ramBlend32.WriteUInt32(sourceAddress - RamBase + (i * 4), seed32 & 0x7FFF_FFFFu);
        }

        SetupDestinationBlend(engineBlend32, sourceAddress, srcCtrl: 1, txtCoefCmp: false, srcCoefCmp: false, aluCtrl: 0);
        RunList(engineBlend32, ramBlend32, BuildList((FlagNew | FlagShad, blendVertices)));
        AssertFramebufferHash(ramBlend32, 4, 0xB3B6580601FB7F55ul);

        (_, M2Memory ramBlend16, M2TriangleEngine engineBlend16) = CreateEngine();
        SetupSolid(engineBlend16, bpp32: false);
        for (uint i = 0; i < Width * Height; i++)
        {
            ushort value = (ushort)((i * 37u + (i >> 2) * 13u) & 0xFFFFu);
            ramBlend16.WriteUInt16(sourceAddress - RamBase + (i * 2), value);
        }

        SetupDestinationBlend(engineBlend16, sourceAddress, srcCtrl: 2, txtCoefCmp: false, srcCoefCmp: false, aluCtrl: 0);
        RunList(engineBlend16, ramBlend16, BuildList((FlagNew | FlagShad, blendVertices)));
        AssertFramebufferHash(ramBlend16, 2, 0x5474684695D58711ul);

        (_, M2Memory ramSub, M2TriangleEngine engineSub) = CreateEngine();
        SetupSolid(engineSub, bpp32: true);
        uint seed = 0x3579_BDF1;
        for (uint i = 0; i < Width * Height; i++)
        {
            seed = (seed * 1_664_525u) + 1_013_904_223u;
            ramSub.WriteUInt32(sourceAddress - RamBase + (i * 4), seed & 0x3FFF_FFFFu);
        }

        SetupDestinationBlend(engineSub, sourceAddress, srcCtrl: 1, txtCoefCmp: true, srcCoefCmp: true, aluCtrl: 0x82);
        engineSub.WriteUInt32(0x8000 + (30 * 4), 2);
        engineSub.WriteUInt32(0x8000 + (31 * 4), 0x0055_C033);
        engineSub.WriteUInt32(0x8000 + (20 * 4), 1);
        RunList(engineSub, ramSub, BuildList((FlagNew | FlagShad, [
            V(15, 25, 0.7f, 0.5f, 0.3f, 0.9f),
            V(125, 35, 0.3f, 0.7f, 0.5f, 0.9f),
            V(25, 95, 0.5f, 0.3f, 0.7f, 0.9f),
        ])));
        AssertFramebufferHash(ramSub, 4, 0xB80661DCD4A6C68Cul);

        (_, M2Memory ramZ, M2TriangleEngine engineZ) = CreateEngine();
        SetupSolid(engineZ, bpp32: true);
        const uint zBase = 0x4064_0000;
        for (uint i = 0; i < Width * Height; i++)
        {
            ushort value = ((i * 7u) + ((i / Width) * 3u)) % 4 != 0 ? (ushort)0x4000 : (ushort)0xB000;
            ramZ.WriteUInt16(zBase - RamBase + (i * 2), value);
        }

        engineZ.WriteUInt32(0x0000, 0x2A);
        engineZ.WriteUInt32(0x8008, 0x60F);
        engineZ.WriteUInt32(0x8000 + (16 * 4), 3);
        engineZ.WriteUInt32(0x8000 + (17 * 4), zBase);
        engineZ.WriteUInt32(0x8000 + (18 * 4), 0);
        engineZ.WriteUInt32(0x8000 + (19 * 4), 0x07FF_07FF);
        RunList(engineZ, ramZ, BuildList((FlagNew | FlagShad | FlagPrsp, [
            V(20, 20, 0.8f, 0.4f, 0.2f, 1, 0.5f, 0, 0),
            V(130, 30, 0.2f, 0.8f, 0.4f, 1, 0.5f, 0, 0),
            V(30, 100, 0.4f, 0.2f, 0.8f, 1, 0.5f, 0, 0),
        ])));
        AssertFramebufferHash(ramZ, 4, 0x7A590B28FFA7AC63ul);
        Assert.Equal(0x5D63015DA807A465ul, Fnv1a64(ramZ.Span.Slice((int)(zBase - RamBase), (int)(Width * Height * 2))));
    }

    [Fact]
    public void ClipsAndDithers_SolidTriangles()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        SetupSolid(engine, bpp32: true);
        engine.WriteUInt32(0x0000, 0x3A);
        engine.WriteUInt32(0x8008, 0x9F);
        engine.WriteUInt32(0x8018, 0x0078_0050);
        engine.WriteUInt32(0x801C, 0x0019_005F);
        engine.WriteUInt32(0x8020, 0x000F_0046);
        engine.WriteUInt32(0x8000 + (32 * 4), 0x79E3_B465);
        engine.WriteUInt32(0x8000 + (33 * 4), 0xF012_8AC6);
        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(0, 0, 0.8f, 0.4f, 0.2f, 1),
            V(150, 10, 0.2f, 0.8f, 0.4f, 1),
            V(10, 110, 0.4f, 0.2f, 0.8f, 1),
        ])));
        AssertFramebufferHash(ram, 4, 0xE0AF4C925206134Eul);
    }

    [Fact]
    public void PerspectiveTexture_LargeConstantWUsesPerspectivePath()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        SetupTexturePipeline(engine, ram, mmdmaPip: false);
        SetupSolid(engine, bpp32: true);
        WritePointTextureRegisters(engine, 0x2000, 0x0200, 0x8200);
        engine.WriteUInt32(0x4000, 0);
        engine.WriteUInt32(0x0000, 0x38);
        RunList(engine, ram, BuildList((FlagNew | FlagShad | FlagText | FlagPrsp, [
            V(10, 10, 1, 1, 1, 1, 1.25f, 0, 0),
            V(110, 10, 1, 1, 1, 1, 1.25f, 3, 0),
            V(10, 100, 1, 1, 1, 1, 1.25f, 0, 3),
        ])));

        AssertFramebufferHash(ram, 4, 4216601139069819955ul);
    }

    [Fact]
    public void DestinationBlend_SixteenBitSourceDsbSetsOutputBit()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        SetupSolid(engine, bpp32: false);
        const uint sourceAddress = 0x4062_0000;
        uint pixelOffset = ((20u * Width) + 20u) * 2u;
        ram.WriteUInt16(sourceAddress - RamBase + pixelOffset, 0x8000);
        SetupDestinationBlend(engine, sourceAddress, srcCtrl: 0, txtCoefCmp: false, srcCoefCmp: false, aluCtrl: 0);
        engine.WriteUInt32(0x8000 + (20 * 4), 2); // DbSsbDsbCtrl: DSB comes from the source pixel.

        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(10, 10, 1, 1, 1, 1),
            V(100, 10, 1, 1, 1, 1),
            V(10, 100, 1, 1, 1, 1),
        ])));

        ushort destination = ram.ReadUInt16(FramebufferAddress - RamBase + pixelOffset);
        Assert.NotEqual(0, destination & 0x8000);
    }

    [Fact]
    public void DestinationBlend_ClippedPixelStillUpdatesAlphaState()
    {
        (_, M2Memory ram, M2TriangleEngine engine) = CreateEngine();
        SetupSolid(engine, bpp32: true);
        engine.WriteUInt32(0x8000 + (29 * 4), 0x0C); // Alpha 255/0 pass through; partial reuses previous.

        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(10, 10, 1, 1, 1, 1),
            V(20, 10, 1, 1, 1, 1),
            V(10, 20, 1, 1, 1, 1),
        ])));

        engine.WriteUInt32(0x8018, (15u << 16) | 15u); // DbFbClip: pixels >= 15 are clipped.
        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(18, 18, 1, 1, 1, 0),
            V(24, 18, 1, 1, 1, 0),
            V(18, 24, 1, 1, 1, 0),
        ])));
        engine.WriteUInt32(0x8018, 0x07FF_07FF);

        RunList(engine, ram, BuildList((FlagNew | FlagShad, [
            V(10, 10, 1, 1, 1, 0.5f),
            V(20, 10, 1, 1, 1, 0.5f),
            V(10, 20, 1, 1, 1, 0.5f),
        ])));

        uint pixel = ram.ReadUInt32(FramebufferAddress - RamBase + (((12u * Width) + 12u) * 4u));
        Assert.Equal(0u, pixel >> 24);
    }

    private const uint FlagShad = 0x0001_0000;
    private const uint FlagText = 0x0002_0000;
    private const uint FlagPrsp = 0x0004_0000;
    private const uint FlagNew = 0x0008_0000;
    private const uint FlagRm = 0x0010_0000;

    private static (M2Scheduler Scheduler, M2Memory Ram, M2TriangleEngine Engine) CreateEngine()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(RamSize);
        return (scheduler, ram, new M2TriangleEngine(scheduler, ram));
    }

    private static uint F(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    private static Vtx V(
        float x,
        float y,
        float r,
        float g,
        float b,
        float a)
    {
        return new Vtx(x, y, r, g, b, a, 0, 0, 0);
    }

    private static Vtx V(
        float x,
        float y,
        float r,
        float g,
        float b,
        float a,
        float w,
        float uw,
        float vw)
    {
        return new Vtx(x, y, r, g, b, a, w, uw, vw);
    }

    private static uint[] BuildList(params (uint Flags, Vtx[] Vertices)[] groups)
    {
        var words = new List<uint>();
        foreach ((uint flags, Vtx[] vertices) in groups)
        {
            words.Add(0x2000_0000u | flags | (uint)(vertices.Length - 1));
            foreach (Vtx vertex in vertices)
            {
                words.Add(F(vertex.X));
                words.Add(F(vertex.Y));
                if ((flags & FlagShad) != 0)
                {
                    words.Add(F(vertex.R));
                    words.Add(F(vertex.G));
                    words.Add(F(vertex.B));
                    words.Add(F(vertex.A));
                }

                if ((flags & FlagPrsp) != 0)
                {
                    words.Add(F(vertex.W));
                }

                if ((flags & FlagText) != 0)
                {
                    words.Add(F(vertex.Uw));
                    words.Add(F(vertex.Vw));
                }
            }
        }

        return words.ToArray();
    }

    private static void LoadList(M2Memory ram, uint[] words)
    {
        uint offset = ListAddress - RamBase;
        for (int i = 0; i < words.Length; i++)
        {
            ram.WriteUInt32(offset + ((uint)i * 4), words[i]);
        }
    }

    private static void RunList(M2TriangleEngine engine, M2Memory ram, uint[] words)
    {
        LoadList(ram, words);
        engine.WriteUInt32(0x0008, ListAddress);
        engine.WriteUInt32(0x0018, ListAddress + ((uint)words.Length * 4));
        engine.WriteUInt32(0x100C, 0x0000_0020);
    }

    private static void SetupSolid(M2TriangleEngine engine, bool bpp32)
    {
        engine.WriteUInt32(0x0000, 0x0000_003A);
        engine.WriteUInt32(0x8004, 1);
        engine.WriteUInt32(0x8008, 0x0F);
        engine.WriteUInt32(0x8018, 0x07FF_07FF);
        engine.WriteUInt32(0x8024, bpp32 ? 1u : 0u);
        engine.WriteUInt32(0x8028, FramebufferAddress);
        engine.WriteUInt32(0x802C, Width);
    }

    private static void SetupDestinationBlend(
        M2TriangleEngine engine,
        uint sourceAddress,
        uint srcCtrl,
        bool txtCoefCmp,
        bool srcCoefCmp,
        uint aluCtrl)
    {
        engine.WriteUInt32(0x0000, 0x32);
        engine.WriteUInt32(0x8008, 0x6F);
        engine.WriteUInt32(0x800C, 0);
        engine.WriteUInt32(0x8030, srcCtrl);
        engine.WriteUInt32(0x8034, sourceAddress);
        engine.WriteUInt32(0x8038, Width);
        engine.WriteUInt32(0x803C, 0);
        engine.WriteUInt32(0x8000 + (22 * 4), 0x20 | (txtCoefCmp ? 2u : 0u));
        engine.WriteUInt32(0x8000 + (23 * 4), txtCoefCmp ? 0xB0A0_9080u : 0x8080_8080u);
        engine.WriteUInt32(0x8000 + (24 * 4), txtCoefCmp ? 0x5040_3020u : 0x4040_4040u);
        engine.WriteUInt32(0x8000 + (25 * 4), 0x20 | (srcCoefCmp ? 2u : 0u));
        engine.WriteUInt32(0x8000 + (26 * 4), srcCoefCmp ? 0xB0A0_9080u : 0x8080_8080u);
        engine.WriteUInt32(0x8000 + (27 * 4), srcCoefCmp ? 0x5040_3020u : 0x4040_4040u);
        engine.WriteUInt32(0x8000 + (28 * 4), aluCtrl);
    }

    private static void SetupTexturePipeline(M2TriangleEngine engine, M2Memory ram, bool mmdmaPip)
    {
        if (mmdmaPip)
        {
            for (int i = 0; i < 16; i++)
            {
                uint b = (uint)(((i * 11) + 3) & 0xFF);
                uint g = (uint)(((i * 23) + 7) & 0xFF);
                uint r = (uint)(((i * 41) + 13) & 0xFF);
                uint a = (uint)(0x30 + (i & 0x3F));
                uint ssb = (uint)(i & 1);
                uint word = (ssb << 31) | (a << 24) | (r << 16) | (g << 8) | b;
                ram.WriteUInt32(0x701000 + ((uint)i * 4), word);
            }

            engine.WriteUInt32(0x6400, 8);
            engine.WriteUInt32(0x6404, 0x100);
            engine.WriteUInt32(0x6424, 0x4070_1000);
            engine.WriteUInt32(0x6414, 0);
            engine.WriteUInt32(0x6428, 64);
            engine.WriteUInt32(0x0014, 1);
        }
        else
        {
            for (int i = 0; i < 16; i++)
            {
                uint b = (uint)((i * 17) & 0xFF);
                uint g = (uint)(((i * 37) + 40) & 0xFF);
                uint r = (uint)(((i * 53) + 90) & 0xFF);
                uint a = (uint)(0x40 + (i & 0x3F));
                uint ssb = (uint)(i & 1);
                uint word = (ssb << 31) | (a << 24) | (r << 16) | (g << 8) | b;
                ram.WriteUInt32(0x701000 + ((uint)i * 4), word);
            }

            engine.WriteUInt32(0x6404, 0x200);
            engine.WriteUInt32(0x6424, 0x4070_1000);
            engine.WriteUInt32(0x6414, 0);
            engine.WriteUInt32(0x6428, 64);
            engine.WriteUInt32(0x0014, 1);
        }

        for (int i = 0; i < 64; i++)
        {
            byte value = mmdmaPip
                ? (byte)((((i * 17) + (i * i * 3)) ^ 0xC3) & 0xFF)
                : (byte)((((i * 29) + (i * i * 7)) ^ 0x5A) & 0xFF);
            ram.WriteByte(0x702000 + (uint)i, value);
        }

        engine.WriteUInt32(0x6400, 4);
        engine.WriteUInt32(0x6404, 0x100);
        engine.WriteUInt32(0x6424, 0x4070_2000);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6428, 64);
        engine.WriteUInt32(0x0014, 1);
    }

    private static byte[] PackBits(params (uint Value, int Bits)[] fields)
    {
        int totalBits = 0;
        foreach ((uint _, int bits) in fields)
        {
            totalBits += bits;
        }

        byte[] result = new byte[(totalBits + 7) / 8];
        int bitPos = 0;
        foreach ((uint value, int bits) in fields)
        {
            for (int bit = bits - 1; bit >= 0; bit--)
            {
                if (((value >> bit) & 1u) != 0)
                {
                    result[bitPos >> 3] |= (byte)(1u << (7 - (bitPos & 7)));
                }

                bitPos++;
            }
        }

        return result;
    }

    private static byte ReadRawTramByte(M2TriangleEngine engine, uint rawByteAddress)
    {
        return engine.Tram.ReadByte((rawByteAddress & 0x3FFFu) ^ 7u);
    }

    private static void LoadAndRenderLiteralTexture(
        M2TriangleEngine engine,
        M2Memory ram,
        uint srcAddress,
        uint expType,
        int texelBytes,
        uint expectedPixel)
    {
        uint rowBits = (uint)texelBytes * 8u;
        engine.WriteUInt32(0x6404, 0);
        engine.WriteUInt32(0x6424, srcAddress);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x6428, 1);
        engine.WriteUInt32(0x642C, (rowBits << 16) | rowBits);
        engine.WriteUInt32(0x643C, expType);
        engine.WriteUInt32(0x0014, 1);

        SetupSolid(engine, bpp32: true);
        WritePointTextureRegisters(engine, 0x2000, 0x4900, 0x8200);
        engine.WriteUInt32(0x643C, expType);
        engine.WriteUInt32(0x642C, 0);
        engine.WriteUInt32(0x6430, 0);
        engine.WriteUInt32(0x4000, 4);
        engine.WriteUInt32(0x0000, 0x38);
        RunList(engine, ram, BuildList((FlagNew | FlagShad | FlagText, [
            V(10, 10, 1, 1, 1, 1, 0, 0, 0),
            V(130, 10, 1, 1, 1, 1, 0, 0, 0),
            V(10, 100, 1, 1, 1, 1, 0, 0, 0),
        ])));

        uint pixel = ram.ReadUInt32(FramebufferAddress - RamBase + ((20u * Width) + 20u) * 4u);
        Assert.Equal(expectedPixel, pixel);
    }

    private static void WritePointTextureRegisters(
        M2TriangleEngine engine,
        uint texAddrCntl,
        uint texPipCntl,
        uint texTabCntl)
    {
        engine.WriteUInt32(0x6400, 0);
        engine.WriteUInt32(0x6408, texAddrCntl);
        engine.WriteUInt32(0x640C, texPipCntl);
        engine.WriteUInt32(0x6410, texTabCntl);
        engine.WriteUInt32(0x6414, 0);
        engine.WriteUInt32(0x642C, 0x0003_0003);
        engine.WriteUInt32(0x6430, 0x0003_0003);
        engine.WriteUInt32(0x643C, 0x0404);
        engine.WriteUInt32(0x6440, 0x7F00_0000);
        engine.WriteUInt32(0x6444, 0);
    }

    private static void AssertFramebufferHash(M2Memory ram, int bytesPerPixel, ulong expected)
    {
        int length = (int)(Width * Height * (uint)bytesPerPixel);
        ReadOnlySpan<byte> framebuffer = ram.Span.Slice((int)(FramebufferAddress - RamBase), length);
        Assert.Equal(expected, Fnv1a64(framebuffer));
    }

    private static ulong Fnv1a64(ReadOnlySpan<byte> data)
    {
        ulong hash = 14_695_981_039_346_656_037ul;
        foreach (byte value in data)
        {
            hash ^= value;
            hash *= 1_099_511_628_211ul;
        }

        return hash;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Vtx
    {
        public Vtx(float x, float y, float r, float g, float b, float a, float w, float uw, float vw)
        {
            X = x;
            Y = y;
            R = r;
            G = g;
            B = b;
            A = a;
            W = w;
            Uw = uw;
            Vw = vw;
        }

        public float X { get; }

        public float Y { get; }

        public float R { get; }

        public float G { get; }

        public float B { get; }

        public float A { get; }

        public float W { get; }

        public float Uw { get; }

        public float Vw { get; }
    }
}
