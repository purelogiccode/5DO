using System;

namespace FiveDo.M2;

/// <summary>
/// Receives interleaved 16-bit stereo PCM samples from the M2 audio path.
/// </summary>
public interface IM2AudioSink
{
    /// <summary>Presents a block of interleaved left/right signed 16-bit samples.</summary>
    /// <param name="samples">Interleaved stereo samples at <see cref="M2Constants.AudioSampleRateHz"/> hertz.</param>
    void Submit(ReadOnlySpan<short> samples);
}
