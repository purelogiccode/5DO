using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2Ymz280BTests
{
    [Fact]
    public void Ymz280B_RegisterPortReadsRomAndWritesRam()
    {
        var ymz = new M2Ymz280B(new byte[] { 0x00, 0x11, 0x22, 0x33 });
        Assert.Equal(0xFF, ymz.ReadByte(0));
        WriteRegister(ymz, 0xFF, 0x40);
        WriteRegister(ymz, 0x84, 0x00);
        WriteRegister(ymz, 0x85, 0x00);
        WriteRegister(ymz, 0x86, 0x00);
        Assert.Equal(0x00, ymz.ReadByte(0));
        Assert.Equal(0x00, ymz.ReadByte(0));
        Assert.Equal(0x11, ymz.ReadByte(0));
        Assert.Equal(0x22, ymz.ReadByte(0));

        WriteRegister(ymz, 0x84, 0x00);
        WriteRegister(ymz, 0x85, 0x00);
        WriteRegister(ymz, 0x86, 0x01);
        WriteRegister(ymz, 0x87, 0xAB);
        WriteRegister(ymz, 0x84, 0x00);
        WriteRegister(ymz, 0x85, 0x00);
        WriteRegister(ymz, 0x86, 0x01);
        Assert.Equal(0xAB, ymz.ReadByte(0));
        Assert.Equal(0x00, ymz.ReadByte(2));
    }

    [Fact]
    public void Ymz280B_Pcm16VoicePlaysRaisesStatusAndClearsStatus()
    {
        var ymz = new M2Ymz280B(new byte[] { 0x34, 0x12, 0x21, 0x43 });
        var irqs = new List<bool>();
        ymz.IrqHandler = state => irqs.Add(state);
        WriteRegister(ymz, 0xFE, 0x01);
        WriteRegister(ymz, 0xFF, 0xD0);
        WriteRegister(ymz, 0x02, 0xFF);
        WriteRegister(ymz, 0x03, 0x08);
        WriteRegister(ymz, 0x20, 0x00);
        WriteRegister(ymz, 0x40, 0x00);
        WriteRegister(ymz, 0x60, 0x00);
        WriteRegister(ymz, 0x23, 0x00);
        WriteRegister(ymz, 0x43, 0x00);
        WriteRegister(ymz, 0x63, 0x04);
        WriteRegister(ymz, 0x00, 0xFF);
        WriteRegister(ymz, 0x01, 0xE1);

        float[] buffer = new float[16];
        ymz.GenerateSamples(buffer);

        Assert.Equal(0f, buffer[0]);
        Assert.Equal(0f, buffer[1]);
        float expectedFirst = ExpectedSample(0x1234, 255);
        float expectedSecond = ExpectedSample(0x4321, 255);
        Assert.Equal(expectedFirst, buffer[2], 6);
        Assert.Equal(expectedFirst, buffer[3], 6);
        Assert.Equal(expectedSecond, buffer[4], 6);
        Assert.Equal(expectedSecond, buffer[5], 6);
        Assert.True(buffer[6] < expectedSecond && buffer[6] > 0);
        Assert.Equal(0x01, ymz.ReadByte(2));
        Assert.Equal(0x00, ymz.ReadByte(2));
        Assert.Collection(irqs, first => Assert.True(first), second => Assert.False(second));
    }

    [Fact]
    public void Ymz280B_Pcm8VoicePlaysAndEnds()
    {
        var ymz = new M2Ymz280B(new byte[] { 0x80, 0x7F });
        WriteRegister(ymz, 0xFF, 0xD0);
        WriteRegister(ymz, 0x02, 0xFF);
        WriteRegister(ymz, 0x03, 0x08);
        WriteRegister(ymz, 0x20, 0x00);
        WriteRegister(ymz, 0x40, 0x00);
        WriteRegister(ymz, 0x60, 0x00);
        WriteRegister(ymz, 0x23, 0x00);
        WriteRegister(ymz, 0x43, 0x00);
        WriteRegister(ymz, 0x63, 0x02);
        WriteRegister(ymz, 0x00, 0xFF);
        WriteRegister(ymz, 0x01, 0xC1);

        float[] buffer = new float[16];
        ymz.GenerateSamples(buffer);

        float expectedFirst = ExpectedSample(-32768, 255);
        float expectedSecond = ExpectedSample(32512, 255);
        Assert.Equal(expectedFirst, buffer[2], 6);
        Assert.Equal(expectedSecond, buffer[4], 6);
        Assert.Equal(0x01, ymz.ReadByte(2));
    }

    [Fact]
    public void Ymz280B_StateRoundTrips()
    {
        byte[] rom = [0x34, 0x12, 0x21, 0x43, 0x00, 0x00, 0x00, 0x00];
        var original = new M2Ymz280B(rom);
        WriteRegister(original, 0xFF, 0xD0);
        WriteRegister(original, 0xFE, 0x01);
        WriteRegister(original, 0x02, 0xFF);
        WriteRegister(original, 0x03, 0x08);
        WriteRegister(original, 0x20, 0x00);
        WriteRegister(original, 0x40, 0x00);
        WriteRegister(original, 0x60, 0x00);
        WriteRegister(original, 0x23, 0x00);
        WriteRegister(original, 0x43, 0x00);
        WriteRegister(original, 0x63, 0x04);
        WriteRegister(original, 0x00, 0xFF);
        WriteRegister(original, 0x01, 0xE1);
        float[] first = new float[4];
        original.GenerateSamples(first);

        var writer = new StateWriter();
        original.Save(writer);
        var restored = new M2Ymz280B(rom);
        restored.Load(new StateReader(writer.ToArray()));

        float[] nextOriginal = new float[8];
        float[] nextRestored = new float[8];
        original.GenerateSamples(nextOriginal);
        restored.GenerateSamples(nextRestored);
        Assert.Equal(nextOriginal, nextRestored);
        Assert.Equal(original.ReadByte(2), restored.ReadByte(2));
    }

    [Fact]
    public void Machine_MapsYmz280BAndMixesIntoAudioSink()
    {
        var config = new M2BoardConfig { HasYmz280b = true };
        byte[] rom = [0x00, 0x40, 0x00, 0x40];
        var machine = new M2Machine(config, new byte[0x200], default, default, null, rom);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;
        Assert.NotNull(machine.Ymz280B);

        WriteRegister(machine, 0xFF, 0xC0);
        WriteRegister(machine, 0x02, 0xFF);
        WriteRegister(machine, 0x03, 0x08);
        WriteRegister(machine, 0x20, 0x00);
        WriteRegister(machine, 0x40, 0x00);
        WriteRegister(machine, 0x60, 0x00);
        WriteRegister(machine, 0x21, 0x00);
        WriteRegister(machine, 0x41, 0x00);
        WriteRegister(machine, 0x61, 0x00);
        WriteRegister(machine, 0x22, 0x00);
        WriteRegister(machine, 0x42, 0x00);
        WriteRegister(machine, 0x62, 0x04);
        WriteRegister(machine, 0x23, 0x00);
        WriteRegister(machine, 0x43, 0x00);
        WriteRegister(machine, 0x63, 0x04);
        WriteRegister(machine, 0x00, 0xFF);
        WriteRegister(machine, 0x01, 0xF1);

        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(60));

        Assert.NotEmpty(sink.Samples);
        Assert.NotEqual(0, sink.MaxAbs);
    }

    [Fact]
    public void Machine_StateRoundTripsOptionalYmz280B()
    {
        var config = new M2BoardConfig { HasYmz280b = true };
        byte[] rom = [0x34, 0x12, 0x21, 0x43];
        var original = new M2Machine(config, new byte[0x200], default, default, null, rom);
        WriteRegister(original, 0xFF, 0xC0);
        WriteRegister(original, 0x02, 0xFF);
        WriteRegister(original, 0x03, 0x08);
        WriteRegister(original, 0x20, 0x00);
        WriteRegister(original, 0x40, 0x00);
        WriteRegister(original, 0x60, 0x00);
        WriteRegister(original, 0x23, 0x00);
        WriteRegister(original, 0x43, 0x00);
        WriteRegister(original, 0x63, 0x04);
        WriteRegister(original, 0x00, 0xFF);
        WriteRegister(original, 0x01, 0xE1);

        var writer = new StateWriter();
        original.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200], default, default, null, rom);
        restored.LoadState(new StateReader(writer.ToArray()));

        float[] originalSamples = new float[16];
        float[] restoredSamples = new float[16];
        original.Ymz280B!.GenerateSamples(originalSamples);
        restored.Ymz280B!.GenerateSamples(restoredSamples);
        Assert.Equal(originalSamples, restoredSamples);
    }

    private static float ExpectedSample(int sample, int level)
    {
        int scaled = sample * level / 2;
        return (float)(scaled / (32768.0 * 256.0));
    }

    [Fact]
    public void Ymz280B_UsesMame64BitLaneMaskForRegisterAndDataPorts()
    {
        var config = new M2BoardConfig { HasYmz280b = true };
        byte[] rom = [0x34, 0x12, 0x21, 0x43];
        var machine = new M2Machine(config, new byte[0x200], default, default, null, rom);
        var sink = new RecordingAudioSink();
        machine.AudioSink = sink;

        // MAME routes the 16-bit device through a 64-bit bus lane mask
        // (0xff00ff0000000000): the high byte of stores at offsets 0 and 2
        // reaches the register-select and data ports respectively; the low bytes
        // at offsets 1 and 3 are inactive.
        machine.BusCpu1.WriteUInt16(0x3E80_0000, 0xFF00);
        machine.BusCpu1.WriteUInt16(0x3E80_0002, 0xC000);
        SetVoice(machine);

        machine.Scheduler.AdvanceTo(M2Timing.FromMilliseconds(100));

        Assert.NotEmpty(sink.Samples);
        Assert.NotEqual(0, sink.MaxAbs);
        Assert.Equal(0x01, machine.Ymz280B!.ReadByte(2));
        Assert.Equal(0x00, machine.Ymz280B.ReadByte(1));
    }

    [Fact]
    public void Ymz280B_32BitLaneWriteSelectsRegisterAndWritesData()
    {
        var ymz = new M2Ymz280B(new byte[] { 0x34, 0x12, 0x21, 0x43 });
        WriteRegister(ymz, 0xFF, 0xC0);
        WriteRegister(ymz, 0x02, 0xFF);
        WriteRegister(ymz, 0x03, 0x08);
        WriteRegister(ymz, 0x20, 0x00);
        WriteRegister(ymz, 0x40, 0x00);
        WriteRegister(ymz, 0x60, 0x00);
        WriteRegister(ymz, 0x23, 0x00);
        WriteRegister(ymz, 0x43, 0x00);
        WriteRegister(ymz, 0x63, 0x04);
        WriteRegister(ymz, 0x00, 0xFF);
        ymz.WriteUInt32(0, 0x0100_E100);
        Assert.Equal(0x00, ymz.ReadByte(1));
        Assert.Equal(0x00, ymz.ReadByte(2));
        float[] samples = new float[16];
        ymz.GenerateSamples(samples);
        Assert.Contains(samples, sample => sample != 0f);
        Assert.Equal(0x01, ymz.ReadByte(2));
    }

    private static void SetVoice(M2Machine machine)
    {
        WriteRegister(machine, 0x02, 0xFF);
        WriteRegister(machine, 0x03, 0x08);
        WriteRegister(machine, 0x20, 0x00);
        WriteRegister(machine, 0x40, 0x00);
        WriteRegister(machine, 0x60, 0x00);
        WriteRegister(machine, 0x23, 0x00);
        WriteRegister(machine, 0x43, 0x00);
        WriteRegister(machine, 0x63, 0x04);
        WriteRegister(machine, 0x00, 0xFF);
        WriteRegister(machine, 0x01, 0xE1);
    }

    private static void WriteRegister(M2Ymz280B ymz, byte register, byte data)
    {
        ymz.WriteByte(0, register);
        ymz.WriteByte(2, data);
    }

    private static void WriteRegister(M2Machine machine, byte register, byte data)
    {
        machine.BusCpu1.WriteUInt16(0x3E80_0000, (ushort)(register << 8));
        machine.BusCpu1.WriteUInt16(0x3E80_0002, (ushort)(data << 8));
    }

    private sealed class RecordingAudioSink : IM2AudioSink
    {
        public List<short> Samples { get; } = [];

        public int MaxAbs { get; private set; }

        public void Submit(ReadOnlySpan<short> samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                short sample = samples[i];
                Samples.Add(sample);
                int magnitude = Math.Abs((int)sample);
                if (magnitude > MaxAbs)
                {
                    MaxAbs = magnitude;
                }
            }
        }
    }
}
