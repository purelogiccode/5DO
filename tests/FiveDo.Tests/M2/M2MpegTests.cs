using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;
using FiveDo.M2.Mpeg;

namespace FiveDo.Tests.M2;

public sealed class M2MpegTests
{
    private const uint BitstreamAddress = 0x4000_1000;
    private const uint PictureBufferAddress = 0x4001_0000;
    private const uint FormatOutputAddress = 0x4001_8000;

    [Fact]
    public void VideoDecoder_DecodesIntraSliceWithDcPredictionAndMpeg1Vlc()
    {
        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: false);
        var parameters = new M2Mpeg1PictureParameters
        {
            MbWidth = 1,
            MbHeight = 1,
            PictureType = 1,
            ForwardRSize = 0,
            BackwardRSize = 0,
            IntraQuant = UniformQuantTable(16),
            NonIntraQuant = UniformQuantTable(16),
        };
        var decoder = new M2Mpeg1VideoDecoder();
        var output = new M2Mpeg1Picture(16, 16);

        string? error = decoder.Decode(stream, parameters, output, null, null);

        Assert.Null(error);
        Assert.All(output.Y, value => Assert.Equal(129, value));
        // Chroma 4:2:0 plane has 8x8 samples in a 16x16 picture.
        Assert.Equal(64, output.Cb.Length);
        Assert.All(output.Cb, value => Assert.Equal(127, value));
        Assert.All(output.Cr, value => Assert.Equal(128, value));
    }

    [Fact]
    public void VideoDecoder_DecodesPForwardMacroblockFromReference()
    {
        var reference = new M2Mpeg1Picture(16, 16);
        for (int i = 0; i < reference.Y.Length; i++)
        {
            reference.Y[i] = (byte)((i * 3) & 0xff);
        }

        for (int i = 0; i < reference.Cb.Length; i++)
        {
            reference.Cb[i] = (byte)(40 + (i & 31));
            reference.Cr[i] = (byte)(200 - (i & 15));
        }

        byte[] stream = BuildForwardPictureStream();
        var parameters = new M2Mpeg1PictureParameters
        {
            MbWidth = 1,
            MbHeight = 1,
            PictureType = 2,
            ForwardRSize = 0,
            BackwardRSize = 0,
            IntraQuant = UniformQuantTable(16),
            NonIntraQuant = UniformQuantTable(16),
        };
        var decoder = new M2Mpeg1VideoDecoder();
        var output = new M2Mpeg1Picture(16, 16);

        string? error = decoder.Decode(stream, parameters, output, reference, null);

        Assert.Null(error);
        Assert.Equal(reference.Y, output.Y);
        Assert.Equal(reference.Cb, output.Cb);
        Assert.Equal(reference.Cr, output.Cr);
    }

    [Fact]
    public void VideoDecoder_DecodesBidirectionalMacroblockAveragingBothReferences()
    {
        var forward = new M2Mpeg1Picture(16, 16);
        var backward = new M2Mpeg1Picture(16, 16);
        Array.Fill(forward.Y, (byte)100);
        Array.Fill(forward.Cb, (byte)80);
        Array.Fill(forward.Cr, (byte)180);
        Array.Fill(backward.Y, (byte)201);
        Array.Fill(backward.Cb, (byte)140);
        Array.Fill(backward.Cr, (byte)60);

        byte[] stream = BuildBidirectionalPictureStream();
        var parameters = new M2Mpeg1PictureParameters
        {
            MbWidth = 1,
            MbHeight = 1,
            PictureType = 3,
            ForwardRSize = 0,
            BackwardRSize = 0,
            IntraQuant = UniformQuantTable(16),
            NonIntraQuant = UniformQuantTable(16),
        };
        var decoder = new M2Mpeg1VideoDecoder();
        var output = new M2Mpeg1Picture(16, 16);

        string? error = decoder.Decode(stream, parameters, output, forward, backward);

        Assert.Null(error);
        Assert.All(output.Y, value => Assert.Equal(151, value));
        Assert.All(output.Cb, value => Assert.Equal(110, value));
        Assert.All(output.Cr, value => Assert.Equal(120, value));
    }

    [Fact]
    public void M2Mpeg_VbsConfigAndDriverTypeRegistersRoundTrip()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);

        Assert.Equal(0u, mpeg.ReadUInt32(0x20));
        Assert.Equal(0u, mpeg.ReadUInt32(0x58));

        // vbdSnoopEnable (bit 16) is writable; bufferByteCount (bits 0-15)
        // is read-only status and stays zero: no bytes are buffered beyond
        // the two-byte read-ahead exposed through PARSERSTATUS0.
        mpeg.WriteUInt32(0x20, 0xFFFF_FFFFu);
        Assert.Equal(0x0001_0000u, mpeg.ReadUInt32(0x20));
        mpeg.WriteUInt32(0x20, 0x0000_0000u);
        Assert.Equal(0u, mpeg.ReadUInt32(0x20));

        mpeg.WriteUInt32(0x58, 0x1234_5678u);
        Assert.Equal(0x1234_5678u, mpeg.ReadUInt32(0x58));
        mpeg.WriteByte(0x59, 0xAB);
        Assert.Equal(0x12AB_5678u, mpeg.ReadUInt32(0x58));
        mpeg.WriteUInt16(0x5A, 0xCDEF);
        Assert.Equal(0x12AB_CDEFu, mpeg.ReadUInt32(0x58));
        Assert.Equal(0x12u, mpeg.ReadByte(0x58));
        Assert.Equal(0xCDEFu, mpeg.ReadUInt16(0x5A));

        mpeg.WriteUInt32(0x20, 0x0001_0000u);
        var writer = new StateWriter();
        mpeg.Save(writer);
        var restored = new M2Mpeg(new M2Scheduler(), new M2Memory(0x20000));
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(0x0001_0000u, restored.ReadUInt32(0x20));
        Assert.Equal(0x12AB_CDEFu, restored.ReadUInt32(0x58));
    }

    [Fact]
    public void M2Mpeg_QuantTableRegistersPreserveLanesAndRoundTrip()
    {
        var mpeg = new M2Mpeg(new M2Scheduler(), new M2Memory(0x20000));

        mpeg.WriteUInt32(0x200, 0x1122_3344u);
        mpeg.WriteUInt32(0x240, 0xA1B2_C3D4u);
        Assert.Equal(0x1122_3344u, mpeg.ReadUInt32(0x200));
        Assert.Equal(0xA1B2_C3D4u, mpeg.ReadUInt32(0x240));

        mpeg.WriteByte(0x201, 0xAA);
        Assert.Equal(0x11AA_3344u, mpeg.ReadUInt32(0x200));
        Assert.Equal(0xAA, mpeg.ReadByte(0x201));
        Assert.Equal(0x11AA, mpeg.ReadUInt16(0x200));

        mpeg.WriteUInt16(0x242, 0xBEEF);
        Assert.Equal(0xA1B2_BEEFu, mpeg.ReadUInt32(0x240));
        Assert.Equal(0xBEEF, mpeg.ReadUInt16(0x242));

        mpeg.WriteUInt32(0x27C, 0x0102_0304u);
        mpeg.WriteByte(0x27F, 0x99);
        mpeg.WriteUInt16(0x27E, 0x7788);
        Assert.Equal(0x0102_7788u, mpeg.ReadUInt32(0x27C));

        var writer = new StateWriter();
        mpeg.Save(writer);
        var restored = new M2Mpeg(new M2Scheduler(), new M2Memory(0x20000));
        restored.Load(new StateReader(writer.ToArray()));
        Assert.Equal(0x11AA_3344u, restored.ReadUInt32(0x200));
        Assert.Equal(0xA1B2_BEEFu, restored.ReadUInt32(0x240));
        Assert.Equal(0x0102_7788u, restored.ReadUInt32(0x27C));
    }

    [Fact]
    public void M2Mpeg_InterruptStatusLaneWritesClearOnlySelectedBits()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(ram, BitstreamAddress, stream);
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 4,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1C, (uint)stream.Length);
        scheduler.Advance(700);
        Assert.Equal(0x32u, mpeg.ReadUInt32(0x0C));

        mpeg.WriteByte(0x0C, 0xFF);
        mpeg.WriteByte(0x0D, 0xFF);
        mpeg.WriteUInt16(0x0C, 0xFFFF);
        Assert.Equal(0x32u, mpeg.ReadUInt32(0x0C));

        mpeg.WriteByte(0x0F, 0x02);
        Assert.Equal(0x30u, mpeg.ReadUInt32(0x0C));
        mpeg.WriteUInt16(0x0E, 0x0010);
        Assert.Equal(0x20u, mpeg.ReadUInt32(0x0C));
        mpeg.WriteUInt16(0x0E, 0x0020);
        Assert.Equal(0u, mpeg.ReadUInt32(0x0C));
    }

    [Fact]
    public void M2Mpeg_ParsesPictureDecodesFormatsAndRaisesInterrupts()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        var aggregateStates = new List<bool>();
        var vbdStates = new List<bool>();
        mpeg.InterruptHandler = aggregateStates.Add;
        mpeg.VideoBitstreamDmaInterruptHandler = vbdStates.Add;

        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(ram, BitstreamAddress, stream);
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 4, // no CSC, 32 bpp, rowChunks 4 => 128-byte stride
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)stream.Length);

        scheduler.Advance(700);

        Assert.Equal(1ul, mpeg.PictureCount);
        Assert.Null(mpeg.LastDecodeError);
        Assert.Equal(0x32u, mpeg.ReadUInt32(0x0c));
        Assert.True(aggregateStates[^1]);
        Assert.True(vbdStates.Count == 0 || !vbdStates[^1]);
        Assert.Equal(0x0003_B700u, mpeg.ReadUInt32(0x5c));
        Assert.Equal(0x0000_AABBu, mpeg.ReadUInt32(0x28));
        Assert.Equal(BitstreamAddress + (uint)stream.Length, mpeg.ReadUInt32(0x10));
        Assert.Equal(0u, mpeg.ReadUInt32(0x14));

        uint expectedPixel = 0x8080_817Fu;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                uint offset = 0x18000 + ((uint)y * 128) + ((uint)x * 4);
                Assert.Equal(expectedPixel, ram.ReadUInt32(offset));
            }
        }

        // Parser read-ahead stepping through PARSERSTATUS0.
        mpeg.WriteUInt32(0x04, 0x12);
        Assert.Equal(0x0000_BB00u, mpeg.ReadUInt32(0x28));
        mpeg.WriteUInt32(0x04, 0x12);
        Assert.Equal(0x0000_0000u, mpeg.ReadUInt32(0x28));

        mpeg.WriteUInt32(0x0c, 0x32);
        Assert.Equal(0u, mpeg.ReadUInt32(0x0c));
        Assert.False(aggregateStates[^1]);
    }

    [Fact]
    public void M2Mpeg_FormatsCsc16BppWithDitherAndStride()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(ram, BitstreamAddress, stream);
        const uint formatConfig = 0x0010_1002; // 16 bpp, CSC, rowChunks 2 => 64-byte stride
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: formatConfig,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x48, 0x1234_5678);
        mpeg.WriteUInt32(0x4c, 0x9abc_def0);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)stream.Length);

        scheduler.Advance(700);

        Assert.Equal(1ul, mpeg.PictureCount);
        Assert.Null(mpeg.LastDecodeError);
        const int luma = 129;
        const int cb = 127 - 128;
        const int cr = 128 - 128;
        int l = (luma - 16) * 76284;
        int red = (l + (104595 * cr)) >> 16;
        int green = (l - (25624 * cb) - (53280 * cr)) >> 16;
        int blue = (l + (132251 * cb)) >> 16;
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int index = ((y & 3) * 4) + (x & 3);
                uint ditherWord = (index >> 3) == 0 ? 0x1234_5678u : 0x9abc_def0u;
                int dither = (int)((ditherWord >> (28 - ((index & 7) * 4))) & 0xf);
                int r = Math.Clamp(red + (dither >> 1), 0, 255);
                int g = Math.Clamp(green + (dither >> 1), 0, 255);
                int b = Math.Clamp(blue + (dither >> 1), 0, 255);
                ushort expected = (ushort)(0x8000 | ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3));
                uint offset = 0x18000 + ((uint)y * 64) + ((uint)x * 2);
                Assert.Equal(expected, ram.ReadUInt16(offset));
            }
        }
    }

    [Fact]
    public void M2Mpeg_Formats16BppRowAtRamEnd()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(ram, BitstreamAddress, stream);
        uint outputAddress = M2Constants.MainRamBaseAddress + (uint)ram.Size - 512; // 16 rows * 32 bytes.
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 0x0010_0001, // 16 bpp, rowChunks 1 => 32-byte stride
            formatOutput: outputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)stream.Length);

        scheduler.Advance(700);

        Assert.Equal(1ul, mpeg.PictureCount);
        Assert.Null(mpeg.LastDecodeError);
        Assert.NotEqual((ushort)0, ram.ReadUInt16((uint)ram.Size - 2));
    }

    [Fact]
    public void M2Mpeg_CroppedBPictureFinishesOnStartCodeAndRestoresUnreadBytes()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] stream = [0x00, 0x00, 0x01, 0x01, 0x55, 0x00, 0x00, 0x01, 0xb3, 0x11, 0x22, 0x33];
        WriteRam(ram, BitstreamAddress, stream);
        ConfigurePicture(
            mpeg,
            pictureType: 3,
            imageSize: 0x0201, // 1 macroblock wide, 2 high
            formatConfig: 2,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0);
        mpeg.WriteUInt32(0x40, 0x0000_0000); // vStop = 0, so (0 + 1) < 2 -> cropped B
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)stream.Length);

        scheduler.Advance(700);

        Assert.Equal(1ul, mpeg.PictureCount);
        Assert.Equal(0x32u, mpeg.ReadUInt32(0x0c));
        Assert.Equal(0x0003_B300u, mpeg.ReadUInt32(0x5c));
        Assert.Equal(0u, mpeg.ReadUInt32(0x28));
        // The four-byte terminating start code was rewound for the driver.
        Assert.Equal(BitstreamAddress + 5, mpeg.ReadUInt32(0x10));
        Assert.Equal((uint)(stream.Length - 5), mpeg.ReadUInt32(0x14));
    }

    [Fact]
    public void M2Mpeg_BitstreamRefillAcrossBuffersCompletesPicture()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] full = BuildIntraPictureStream(0xB7, includeReadahead: true);
        int firstLength = full.Length / 2;
        WriteRam(ram, BitstreamAddress, full.AsSpan(0, firstLength));
        WriteRam(ram, BitstreamAddress + 0x800, full.AsSpan(firstLength));
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 4,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x08, 0x7f);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)firstLength);

        scheduler.Advance(700);

        Assert.Equal(0ul, mpeg.PictureCount);
        Assert.Equal(0x01u, mpeg.ReadUInt32(0x0c));
        Assert.Equal(BitstreamAddress + (uint)firstLength, mpeg.ReadUInt32(0x10));
        Assert.Equal(0u, mpeg.ReadUInt32(0x14));
        mpeg.WriteUInt32(0x0c, 0x7f);

        mpeg.WriteUInt32(0x18, BitstreamAddress + 0x800);
        mpeg.WriteUInt32(0x1c, (uint)(full.Length - firstLength));
        scheduler.Advance(700);

        Assert.Equal(1ul, mpeg.PictureCount);
        Assert.Equal(0x32u, mpeg.ReadUInt32(0x0c));
        Assert.Null(mpeg.LastDecodeError);
        Assert.Equal(0x8080_817Fu, ram.ReadUInt32(0x18000));
    }

    [Fact]
    public void M2Mpeg_StateRoundTripsIncludingReferencePictures()
    {
        var scheduler = new M2Scheduler();
        var ram = new M2Memory(0x20000);
        var mpeg = new M2Mpeg(scheduler, ram);
        byte[] intra = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(ram, BitstreamAddress, intra);
        ConfigurePicture(
            mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 4,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        mpeg.WriteUInt32(0x04, 0x02);
        mpeg.WriteUInt32(0x18, BitstreamAddress);
        mpeg.WriteUInt32(0x1c, (uint)intra.Length);
        scheduler.Advance(700);
        Assert.Equal(1ul, mpeg.PictureCount);
        mpeg.WriteUInt32(0x20, 0x0001_0000u);
        mpeg.WriteUInt32(0x58, 0x1234_5678u);

        var writer = new StateWriter();
        mpeg.Save(writer);
        byte[] saved = writer.ToArray();

        var restoredScheduler = new M2Scheduler();
        var restoredRam = new M2Memory(0x20000);
        byte[] ramCopy = ram.Span.ToArray();
        restoredRam.Load(ramCopy);
        var restored = new M2Mpeg(restoredScheduler, restoredRam);
        restored.Load(new StateReader(saved));
        Assert.Equal(0x0001_0000u, restored.ReadUInt32(0x20));
        Assert.Equal(0x1234_5678u, restored.ReadUInt32(0x58));
        Assert.Equal(saved, SaveMpegBytes(restored));

        byte[] pStream = BuildForwardPictureStream();
        WriteRam(ram, BitstreamAddress + 0x1000, pStream);
        WriteRam(restoredRam, BitstreamAddress + 0x1000, pStream);
        foreach (M2Mpeg device in new[] { mpeg, restored })
        {
            ConfigurePicture(
                device,
                pictureType: 2,
                imageSize: 0x0101,
                formatConfig: 4,
                formatOutput: FormatOutputAddress + 0x400,
                formatInput: PictureBufferAddress + 0x1000,
                outDmaConfig: PictureBufferAddress + 0x1000,
                alphaFill: 0x80);
            device.WriteUInt32(0x30, PictureBufferAddress);
            device.WriteUInt32(0x04, 0x02);
            device.WriteUInt32(0x18, BitstreamAddress + 0x1000);
            device.WriteUInt32(0x1c, (uint)pStream.Length);
        }

        scheduler.Advance(700);
        restoredScheduler.Advance(700);

        Assert.Equal(2ul, mpeg.PictureCount);
        Assert.Equal(2ul, restored.PictureCount);
        Assert.Equal(0x8080_817Fu, ram.ReadUInt32(0x18400));
        Assert.Equal(0x8080_817Fu, restoredRam.ReadUInt32(0x18400));
        Assert.Equal(SaveMpegBytes(mpeg), SaveMpegBytes(restored));
    }

    [Fact]
    public void M2Machine_WiresMpegInterruptsAndStateRoundTrip()
    {
        M2BoardConfig config = M2BoardConfig.CreateBattleTryst();
        var machine = new M2Machine(config, new byte[0x200]);
        var scheduler = machine.Scheduler;
        byte[] stream = BuildIntraPictureStream(0xB7, includeReadahead: true);
        WriteRam(machine.Ram, BitstreamAddress, stream);
        machine.BusCpu1.WriteUInt32(0x1_0000 + 0x40, 1u << 26);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x08, 0x7f);
        ConfigurePicture(
            machine.Mpeg,
            pictureType: 1,
            imageSize: 0x0101,
            formatConfig: 4,
            formatOutput: FormatOutputAddress,
            formatInput: PictureBufferAddress,
            outDmaConfig: PictureBufferAddress,
            alphaFill: 0x80);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x04, 0x02);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x18, BitstreamAddress);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x1c, (uint)stream.Length);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x20, 0x0001_0000u);
        machine.BusCpu1.WriteUInt32(0x8_0000 + 0x58, 0x0000_0000u);

        scheduler.Advance(700);

        Assert.Equal(1ul, machine.Mpeg.PictureCount);
        Assert.Equal(0x32u, machine.BusCpu1.ReadUInt32(0x8_0000 + 0x0c));
        Assert.NotEqual(0u, machine.PowerBus.InterruptStatus & (1u << 26));
        Assert.Equal(0x8080_817Fu, machine.BusCpu1.ReadUInt32(FormatOutputAddress));

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(1ul, restored.Mpeg.PictureCount);
        Assert.Equal(0x8080_817Fu, restored.BusCpu1.ReadUInt32(FormatOutputAddress));
        Assert.Equal(0x32u, restored.BusCpu1.ReadUInt32(0x8_0000 + 0x0c));
        Assert.Equal(0x0001_0000u, restored.BusCpu1.ReadUInt32(0x8_0000 + 0x20));
        Assert.Equal(0u, restored.BusCpu1.ReadUInt32(0x8_0000 + 0x58));
    }

    private static void ConfigurePicture(
        M2Mpeg mpeg,
        int pictureType,
        uint imageSize,
        uint formatConfig,
        uint formatOutput,
        uint formatInput,
        uint outDmaConfig,
        uint alphaFill)
    {
        mpeg.WriteUInt32(0x04, 0x00);
        mpeg.WriteUInt32(0x08, 0x7f);
        mpeg.WriteUInt32(0x24, (uint)pictureType);
        mpeg.WriteUInt32(0x2c, imageSize);
        mpeg.WriteUInt32(0x34, outDmaConfig);
        mpeg.WriteUInt32(0x38, formatConfig);
        mpeg.WriteUInt32(0x3c, formatInput);
        mpeg.WriteUInt32(0x40, 0);
        mpeg.WriteUInt32(0x44, formatOutput);
        mpeg.WriteUInt32(0x60, alphaFill);
    }

    private static byte[] BuildIntraPictureStream(byte terminatingStartCode, bool includeReadahead)
    {
        var writer = new MpegBitWriter();
        writer.WriteStartCode(0x01);
        writer.WriteBits(8, 5); // quantiser_scale_code
        writer.WriteBits(0, 1); // extra_information_slice exists
        writer.WriteBits(1, 1); // macroblock_address_increment 1
        writer.WriteBits(1, 1); // I picture macroblock_type: intra
        writer.WriteBits(0b00, 2); // luminance DC size 1
        writer.WriteBits(1, 1); // DC diff +1 -> predictor 1032 (129 luma)
        writer.WriteBits(0b10, 2); // end of block
        for (int block = 1; block < 4; block++)
        {
            writer.WriteBits(0b100, 3); // luminance DC size 0 (predictor unchanged)
            writer.WriteBits(0b10, 2); // end of block
        }

        writer.WriteBits(0b01, 2); // chrominance DC size 1
        writer.WriteBits(0, 1); // DC diff -1
        writer.WriteBits(0b10, 2); // end of block
        writer.WriteBits(0b00, 2); // chrominance DC size 0
        writer.WriteBits(0b10, 2); // end of block
        writer.AlignZero();
        writer.WriteStartCode(terminatingStartCode);
        if (includeReadahead)
        {
            writer.WriteByte(0xaa);
            writer.WriteByte(0xbb);
        }

        return writer.ToArray();
    }

    private static byte[] BuildForwardPictureStream()
    {
        var writer = new MpegBitWriter();
        writer.WriteStartCode(0x01);
        writer.WriteBits(8, 5);
        writer.WriteBits(0, 1);
        writer.WriteBits(1, 1); // macroblock_address_increment 1
        writer.WriteBits(0b001, 3); // P macroblock_type: motion forward, no pattern
        writer.WriteBits(0b1, 1); // forward motion_code x = 0
        writer.WriteBits(0b1, 1); // forward motion_code y = 0
        writer.AlignZero();
        writer.WriteStartCode(0xb7);
        writer.WriteByte(0xaa);
        writer.WriteByte(0xbb);
        return writer.ToArray();
    }

    private static byte[] BuildBidirectionalPictureStream()
    {
        var writer = new MpegBitWriter();
        writer.WriteStartCode(0x01);
        writer.WriteBits(8, 5);
        writer.WriteBits(0, 1);
        writer.WriteBits(1, 1); // macroblock_address_increment 1
        writer.WriteBits(0b10, 2); // B macroblock_type: forward and backward
        writer.WriteBits(0b1, 1);
        writer.WriteBits(0b1, 1);
        writer.WriteBits(0b1, 1);
        writer.WriteBits(0b1, 1);
        writer.AlignZero();
        writer.WriteStartCode(0xb7);
        writer.WriteByte(0xaa);
        writer.WriteByte(0xbb);
        return writer.ToArray();
    }

    private static byte[] UniformQuantTable(byte value)
    {
        byte[] table = new byte[64];
        Array.Fill(table, value);
        return table;
    }

    private static void WriteRam(M2Memory ram, uint address, ReadOnlySpan<byte> data)
    {
        uint offset = address - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < data.Length; i++)
        {
            ram.WriteByte(offset + (uint)i, data[i]);
        }
    }

    private static byte[] SaveMpegBytes(M2Mpeg mpeg)
    {
        var writer = new StateWriter();
        mpeg.Save(writer);
        return writer.ToArray();
    }

    private sealed class MpegBitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bitCount;
        private byte _current;

        public void WriteByte(byte value)
        {
            WriteBits(value, 8);
        }

        public void WriteStartCode(byte code)
        {
            WriteByte(0);
            WriteByte(0);
            WriteByte(1);
            WriteByte(code);
        }

        public void WriteBits(int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                _current = (byte)((_current << 1) | ((value >> i) & 1));
                _bitCount++;
                if (_bitCount == 8)
                {
                    _bytes.Add(_current);
                    _current = 0;
                    _bitCount = 0;
                }
            }
        }

        public void AlignZero()
        {
            if (_bitCount != 0)
            {
                _current <<= 8 - _bitCount;
                _bytes.Add(_current);
                _current = 0;
                _bitCount = 0;
            }
        }

        public byte[] ToArray()
        {
            AlignZero();
            return _bytes.ToArray();
        }
    }
}
