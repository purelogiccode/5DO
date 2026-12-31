using System;
using System.Collections.Generic;
using FiveDo.M2.Mpeg;

namespace FiveDo.Tests.M2;

public sealed class M2MpegAudioTests
{
    private const int SamplesPerChannel = M2Mpeg1AudioDecoder.SamplesPerChannel;

    [Fact]
    public void AudioDecoder_DecodesFfmpegStereo44k128kFrame()
    {
        const string frameBase64 =
            "//2ABEQzMzIRQyIREREhRJJSJAAAAAAAAACq/6+qqqr6qjz2GIm4m3mXmWmnm3m3HG23XXXXnnXYHYHXnn33HHve973d3d3d3d22+a1bG2+fNa1rWvmvmta1r581r3ve97vDvDs7s7bfNatjbfPmta1rXzXzWta18+a17cvblOVOULkLmPcSEBeEKlTWwgpViyqE5wglSkJAuIFxTbTanInIEArWwRVMGBjFKITDDjc5wh8eIQibETYuUuUd8d8Ultzlsbdiw1sYuc3TqkxjWjhylVFKopYZYZTlTlRt8pSpQtevnNKbWhQhPa0Y3LlrcljksdWNWEeUeZCShAOnBduoQUrWvGXLKU5xcu1uju0dyJaJcQcQbbfOchUKQIHOzlra1nSlKe9gwYzaG7Q10R0RYZYY5x2MRktFSrnQhKWqRY7WrXNmtbtidsTEPEPdrdq0kClInElSprQhve3Z26EIQcOCE24+3Hi0i0F9F9ClWEG+jkKEpUY2sLG+bSkIJ04x6iPURq0K0EcEcFkW5zatzZsc5rQAQlEFCGc3jxrQ";
        int[] golden =
        [
            1662, 1613, 1614, 1577, 1619, 1634, 1752, 1823, 1847, 1934, 1790, 1850, 1683, 1710, 1624, 1647,
            1549, 1594, 1421, 1473, 1356, 1381, 1460, 1433, 1612, 1550, 1598, 1536, 1389, 1346, 1172, 1137,
        ];

        AssertGoldenFrame(
            frameBase64,
            channels: 2,
            sampleRate: 44100,
            bitrateKbps: 128,
            bound: 27,
            golden,
            expectedHash: 0xBF6B_00C5u);
    }

    [Fact]
    public void AudioDecoder_DecodesFfmpegStereo44k192kFrame()
    {
        const string frameBase64 =
            "//2gBGZEREQzVUQzQzNEkbkkkJIAAAAAAAAACqqqqvqq+vqqzz2GGmm2223HHHIW4W3HG23HIXIXHnpHZHXnnnnXYnn79+/fv3ve973ve971sWxttt3d3dbFsbbbWxttttrYti2LY222ti2LYti2LY1rX798/fvnuk90nvg98FsWxttt3d3dbFsbbbWxttttrYtjet6222ti2LYtiNo21rXrbe9bbzcUbinWo61DCMKNRp4R4RdV1YbDb5uNptK0rTHse222V5Xh0HT5vnazYpjDFMYb0Peh0IKhBVgWCp1OxexdX1fQqFb+OVOpo6jpqGpSKQ+77kKQrdt21opJepJL1GNmxs0NahrSuK6NxtgRgQyDIkkkHqMuNxqwrDkORYLA3jeLatrdN05x6hOdUJzopnFM0JahLS+L4plOJuJtR1HDQaRFJRGImSZMgSBFIorKsh2HZOk61ocZSFjKQovXF6+SvyV4RhGq1UqYqZU1TcbjSRxROJto2hpmnXa6xrGwDAM+z7OYtJFZpIrLrvdd4NNBpp1nVFothVhVu27bbbYm1yGQq6rqEIQnk8vC8D2PZpGla2cZlhjMsGwc2DmTuyd2AYCSSQ6g6izLMbbbXwxuNxo+j6Jom4nEhaFtm2cBwG1rdiVLsSpWMKxhYVdCrmIYgWCx4t4t+n6SSSLloptNoAgCtK0lEoiiKLkuTbNsUsOLUlxakmTaybbMVZimoaiJRIiUiV23bhUKUUBptNwBABAEAslkapqwZBjet7nLMTMNiZhkuclzoLZBbEjSN3O7ATAQliWZjMWot5vNydJySpLk8mjyPQhCECQJe7A=";
        int[] golden =
        [
            1052, 1001, 1244, 1228, 1325, 1372, 1340, 1324, 1214, 1158, 1016, 1044, 1017, 1076, 1200, 1177,
            1246, 1210, 1152, 1181, 1208, 1217, 1387, 1335, 1371, 1366, 1103, 1158, 784, 794, 552, 517,
        ];

        AssertGoldenFrame(
            frameBase64,
            channels: 2,
            sampleRate: 44100,
            bitrateKbps: 192,
            bound: 30,
            golden,
            expectedHash: 0x3DF4_058Eu);
    }

    [Fact]
    public void AudioDecoder_DecodesFfmpegStereo44k64kFrame()
    {
        const string frameBase64 =
            "//1ABFUzbSIaRAr6XCkEF2F2GmmXWXX24Hm4Hm3XXve971sWxbFsfPmrY+fNe973vb1vVsWx8+a3r5817NPZo7Dsl6XkqXVCew4ZH7I/UbRtYVhgwVoWhfNkPEh4QhCAfB+HDI1Dc2Go61HVFEULkuXz5UA1ettkhskESRIyTJsWJAoGMpyRuSNW5bhcFw0adNHDbfxWeKxf1/fJ8oUJp/mt9fLT5aTuO43jeixUpNETu2wm2ERpGllWX16wjL2G3ki8kVvG8Hcd0KFqfSHbgA==";
        int[] golden =
        [
            1372, 1483, 1373, 1436, 1387, 1387, 1410, 1347, 1436, 1329, 1455, 1329, 1455, 1339, 1428, 1346,
            1372, 1337, 1290, 1303, 1196, 1250, 1104, 1183, 1029, 1116, 979, 1060, 959, 1020, 962, 996,
        ];

        AssertGoldenFrame(
            frameBase64,
            channels: 2,
            sampleRate: 44100,
            bitrateKbps: 64,
            bound: 8,
            golden,
            expectedHash: 0xC07B_349Du);
    }

    [Fact]
    public void AudioDecoder_DecodesFfmpegStereo32k64kFrame()
    {
        const string frameBase64 =
            "//1IBFUzbSJaJIJJJJqq+qqqqo89RRxx5p5pppttxx11111115573ve9bFsWxbHz5rVsfNa1rWta1rXve971sWxbFsfPmtWx81rWta1rWte+z32XRdK4rgOHa0lCxCEa0hGtOc2km0mV5XUdR8OFjIWuVrZSmMe+EJyfOTyaJoeB4VKiEheuQlq1IRjFr0ruldV1XWBYEiRIQukMIKa21iEnNOmJ0yjaNBkGdmwhIetucpjCEUprZTTKaU7TsiiKhQs5KQ01roQc4AIxuW1y2XZdp6npChjGseLGNYyELWa0tWlq2RZFUJQosV74EolK+lLWIRzmzQ2aCRJGkqSp02tfKZSjb3a1zmtyPOR5MwzFuW58+a2EbNatpRKYQpQA";
        int[] golden =
        [
            1077, 1034, 1122, 1069, 1123, 1086, 1161, 1161, 1292, 1332, 1508, 1571, 1743, 1797, 1916, 1934,
            1981, 1953, 1942, 1882, 1850, 1787, 1761, 1727, 1722, 1735, 1751, 1804, 1837, 1903, 1949, 1994,
        ];

        AssertGoldenFrame(
            frameBase64,
            channels: 2,
            sampleRate: 32000,
            bitrateKbps: 64,
            bound: 12,
            golden,
            expectedHash: 0x113E_F0FDu);
    }

    [Fact]
    public void AudioDecoder_DecodesFfmpegMono44k64kFrame()
    {
        const string frameBase64 =
            "//1AxEMjEyEREkogAAAAri4vujlnmmnXGWnmmnmnW4W4GnIHHHHve7u2221tvmta1rWvmve93htttrbfNa1rWtfNe3acxiaoWyutNpJtygI0FIVGLFJ6yY1xAqdJ6GAbtppq2kJj4p6jbB8SEwxlogKqO6n8Gla1Tkh7AZGInFYlSH1wZJ2LjFVCmUZo1wrZ7QqqE5uetwZMwqDlWYmlS2uWZbJXxJZUspGmlpMNyYNbai3KwtbGOnNpT1sINblzVtmELDDhrZnGemKISZbbQA==";
        int[] golden =
        [
            2009, 2091, 2265, 2487, 2703, 2727, 2428, 1981, 1721, 1736, 1785, 1646, 1368, 1134, 1033, 1045,
        ];

        AssertGoldenFrame(
            frameBase64,
            channels: 1,
            sampleRate: 44100,
            bitrateKbps: 64,
            bound: 27,
            golden,
            expectedHash: 0x1A91_D97Bu);
    }

    [Fact]
    public void AudioDecoder_DecodesJointStereoIntensityFrameAndSkipsCrc()
    {
        byte[] unprotected = BuildJointStereoFrame(hasCrc: false);
        short[] pcm = new short[SamplesPerChannel * 2];
        var decoder = new M2Mpeg1AudioDecoder();

        Assert.True(decoder.TryDecodeFrame(unprotected, pcm, out int consumed));
        Assert.Equal(417, consumed);
        Assert.Equal(44100, decoder.SampleRate);
        Assert.Equal(2, decoder.ChannelCount);
        Assert.Equal(128, decoder.BitrateKbps);
        Assert.Equal(1, decoder.ChannelMode);
        Assert.Equal(4, decoder.Bound);
        Assert.False(decoder.HasCrc);
        Assert.Equal(417, decoder.FrameByteCount);
        Assert.Equal(1, decoder.DecodedFrameCount);
        Assert.Contains(pcm, sample => sample != 0);
        for (int sample = 0; sample < SamplesPerChannel; sample++)
        {
            int left = pcm[sample * 2];
            int right = pcm[(sample * 2) + 1];
            Assert.InRange(Math.Abs(right - (2 * left)), 0, 1);
        }

        short[] firstFrame = (short[])pcm.Clone();
        Assert.True(decoder.TryDecodeFrame(unprotected, pcm, out consumed));
        Assert.Equal(2, decoder.DecodedFrameCount);
        Assert.False(firstFrame.AsSpan().SequenceEqual(pcm));
        decoder.Reset();
        Assert.Equal(0, decoder.DecodedFrameCount);
        Assert.Equal(0, decoder.SampleRate);
        Assert.True(decoder.TryDecodeFrame(unprotected, pcm, out consumed));
        Assert.Equal(firstFrame, pcm);

        byte[] withCrc = BuildJointStereoFrame(hasCrc: true);
        var crcDecoder = new M2Mpeg1AudioDecoder();
        short[] crcPcm = new short[SamplesPerChannel * 2];
        Assert.True(crcDecoder.TryDecodeFrame(withCrc, crcPcm, out consumed));
        Assert.Equal(417, consumed);
        Assert.True(crcDecoder.HasCrc);
        Assert.Equal(firstFrame, crcPcm);
    }

    [Fact]
    public void AudioDecoder_RejectsTruncatedInvalidAndUndersizedOutput()
    {
        byte[] frame = BuildJointStereoFrame(hasCrc: false);
        short[] pcm = new short[SamplesPerChannel * 2];
        var decoder = new M2Mpeg1AudioDecoder();

        Assert.False(decoder.TryDecodeFrame(frame.AsSpan(0, frame.Length - 1), pcm, out int consumed));
        Assert.Equal(0, consumed);
        Assert.Equal(0, decoder.DecodedFrameCount);
        Assert.Equal(0, decoder.SampleRate);

        Assert.False(decoder.TryDecodeFrame(frame, pcm.AsSpan(0, pcm.Length - 1), out consumed));
        Assert.Equal(0, consumed);

        byte[] invalidLayer = (byte[])frame.Clone();
        invalidLayer[1] &= 0xFB;
        Assert.False(decoder.TryDecodeFrame(invalidLayer, pcm, out consumed));

        byte[] invalidModeBitrate = (byte[])frame.Clone();
        invalidModeBitrate[2] = (byte)((invalidModeBitrate[2] & 0x0F) | (5 << 4));
        Assert.False(decoder.TryDecodeFrame(invalidModeBitrate, pcm, out consumed));

        byte[] withTrailingJunk = new byte[frame.Length + 8];
        frame.CopyTo(withTrailingJunk, 0);
        Assert.True(decoder.TryDecodeFrame(withTrailingJunk, pcm, out consumed));
        Assert.Equal(frame.Length, consumed);
    }

    private static void AssertGoldenFrame(
        string frameBase64,
        int channels,
        int sampleRate,
        int bitrateKbps,
        int bound,
        int[] goldenSamples,
        uint expectedHash)
    {
        byte[] frame = Convert.FromBase64String(frameBase64);
        short[] pcm = new short[SamplesPerChannel * channels];
        var decoder = new M2Mpeg1AudioDecoder();

        Assert.True(decoder.TryDecodeFrame(frame, pcm, out int consumed));
        Assert.Equal(frame.Length, consumed);
        Assert.Equal(sampleRate, decoder.SampleRate);
        Assert.Equal(channels, decoder.ChannelCount);
        Assert.Equal(bitrateKbps, decoder.BitrateKbps);
        Assert.Equal(bound, decoder.Bound);
        Assert.Equal(frame.Length, decoder.FrameByteCount);
        Assert.Equal(1, decoder.DecodedFrameCount);
        Assert.False(decoder.HasCrc);

        const int goldenStartSample = 704;
        for (int i = 0; i < goldenSamples.Length; i++)
        {
            int sample = goldenStartSample + (i / channels);
            int channel = i % channels;
            int actual = pcm[(sample * channels) + channel];
            Assert.InRange(Math.Abs(actual - goldenSamples[i]), 0, 1);
        }

        uint hash = Fnv1aPcm(pcm);
        Assert.Equal(expectedHash, hash);
    }

    private static uint Fnv1aPcm(short[] pcm)
    {
        uint hash = 2_166_136_261u;
        foreach (short sample in pcm)
        {
            hash = unchecked((hash ^ (byte)(sample & 0xff)) * 16_777_619u);
            hash = unchecked((hash ^ (byte)(sample >> 8)) * 16_777_619u);
        }

        return hash;
    }

    private static byte[] BuildJointStereoFrame(bool hasCrc)
    {
        const int frameBytes = 417;
        const int tableIndex = 0;
        const int bound = 4;
        const int sblimit = 27;
        var writer = new BitWriter();
        uint header = 0x7FFu << 21;
        header |= 3u << 19;
        header |= 2u << 17;
        header |= (hasCrc ? 0u : 1u) << 16;
        header |= 8u << 12;
        header |= 1u << 6;
        writer.WriteBits(header, 32);
        if (hasCrc)
        {
            writer.WriteBits(0x1234, 16);
        }

        M2MpegAllocationTable table = M2Mpeg1AudioTables.AllocationTables[tableIndex];
        for (int sb = 0; sb < bound; sb++)
        {
            for (int channel = 0; channel < 2; channel++)
            {
                writer.WriteBits(0, table.Nbal[sb]);
            }
        }

        for (int sb = bound; sb < sblimit; sb++)
        {
            writer.WriteBits(sb == 4 ? 1u : 0u, table.Nbal[sb]);
        }

        for (int sb = 0; sb < sblimit; sb++)
        {
            if (sb == 4)
            {
                writer.WriteBits(2, 2);
                writer.WriteBits(2, 2);
            }
        }

        for (int channel = 0; channel < 2; channel++)
        {
            writer.WriteBits(channel == 0 ? 12u : 9u, 6);
        }

        for (int granule = 0; granule < 12; granule++)
        {
            writer.WriteBits(2, table.Rows[4][1].Bits);
        }

        return writer.ToByteArray(frameBytes);
    }

    private sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bitCount;

        public void WriteBits(uint value, int count)
        {
            for (int bit = count - 1; bit >= 0; bit--)
            {
                if ((_bitCount & 7) == 0)
                {
                    _bytes.Add(0);
                }

                if (((value >> bit) & 1) != 0)
                {
                    _bytes[^1] |= (byte)(1 << (7 - (_bitCount & 7)));
                }

                _bitCount++;
            }
        }

        public byte[] ToByteArray(int length)
        {
            while (_bytes.Count < length)
            {
                _bytes.Add(0);
            }

            return _bytes.GetRange(0, length).ToArray();
        }
    }
}
