using System;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Bridges the M2 interleaved 16-bit audio stream into a 5DO packed-sample audio sink.
/// </summary>
public sealed class M2CoreAudioSink : IM2AudioSink
{
    private readonly IAudioSink _sink;

    /// <summary>Initializes a new audio bridge.</summary>
    /// <param name="sink">Destination 5DO audio sink.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="sink"/> is null.</exception>
    public M2CoreAudioSink(IAudioSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        _sink = sink;
    }

    /// <inheritdoc />
    public void Submit(ReadOnlySpan<short> samples)
    {
        int pairCount = samples.Length / 2;
        for (int i = 0; i < pairCount; i++)
        {
            int index = i * 2;
            _sink.PushSample(new AudioSample(samples[index], samples[index + 1]).Packed);
        }
    }
}
