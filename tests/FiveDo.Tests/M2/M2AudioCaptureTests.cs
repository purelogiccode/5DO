using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2AudioCaptureTests
{
    [Fact]
    public void WavSink_WritesStereoPcmAndPatchesHeaderAfterBuffering()
    {
        string path = Path.Combine(Path.GetTempPath(), $"fivedo-m2-audio-{Guid.NewGuid():N}.wav");
        try
        {
            const int frames = 20_000;
            short[] samples = new short[frames * 2];
            for (int i = 0; i < frames; i++)
            {
                samples[i * 2] = unchecked((short)((i * 7) - 30_000));
                samples[i * 2 + 1] = unchecked((short)(12_000 - (i * 5)));
            }

            using (var sink = new M2WavAudioSink(path))
            {
                Assert.Equal(0, sink.SampleCount);
                Assert.Equal(0, sink.DataBytes);
                sink.Submit(samples.AsSpan(0, 1234));
                sink.Submit(samples.AsSpan(1234));
                Assert.Equal(frames, sink.SampleCount);
                Assert.Equal(frames * 4L, sink.DataBytes);
            }

            byte[] wav = File.ReadAllBytes(path);
            Assert.Equal(44 + (frames * 4), wav.Length);
            Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
            Assert.Equal(36 + (frames * 4), BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(4, 4)));
            Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
            Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
            Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(16, 4)));
            Assert.Equal((short)1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(20, 2)));
            Assert.Equal((short)2, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(22, 2)));
            Assert.Equal(44_100, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24, 4)));
            Assert.Equal(176_400, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(28, 4)));
            Assert.Equal((short)4, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(32, 2)));
            Assert.Equal((short)16, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(34, 2)));
            Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));
            Assert.Equal(frames * 4, BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40, 4)));

            for (int i = 0; i < frames; i++)
            {
                int offset = 44 + (i * 4);
                Assert.Equal(samples[i * 2], BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(offset, 2)));
                Assert.Equal(samples[i * 2 + 1], BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(offset + 2, 2)));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WavSink_RespectsFrameLimitAndValidatesArguments()
    {
        string path = Path.Combine(Path.GetTempPath(), $"fivedo-m2-audio-{Guid.NewGuid():N}.wav");
        try
        {
            short[] stereo = [1, 2, 3, 4, 5, 6, 7, 8];
            using (var sink = new M2WavAudioSink(path, maxFrames: 3))
            {
                sink.Submit(stereo);
                Assert.Equal(3, sink.SampleCount);
                Assert.Equal(12, sink.DataBytes);
                short[] odd = [1];
                Assert.Throws<ArgumentException>(() => sink.Submit(odd));
            }

            byte[] wav = File.ReadAllBytes(path);
            Assert.Equal(44 + 12, wav.Length);
            Assert.Equal((short)1, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44, 2)));
            Assert.Equal((short)2, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(46, 2)));
            Assert.Equal((short)5, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(52, 2)));
            Assert.Equal((short)6, BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(54, 2)));

            var disposed = new M2WavAudioSink(path);
            disposed.Dispose();
            disposed.Dispose();
            short[] frame = [1, 2];
            Assert.Throws<ObjectDisposedException>(() => disposed.Submit(frame));
            Assert.Throws<ArgumentException>(() => new M2WavAudioSink(string.Empty));
            Assert.Throws<ArgumentOutOfRangeException>(() => new M2WavAudioSink(path, -1));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
