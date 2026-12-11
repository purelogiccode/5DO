namespace FiveDo.Core;

/// <summary>
/// Receives packed stereo samples from the DSP.
/// </summary>
public interface IAudioSink
{
    /// <summary>Pushes one packed 32-bit stereo sample.</summary>
    /// <param name="packedSample">Packed sample. See <see cref="AudioSample"/>.</param>
    void PushSample(uint packedSample);

    /// <summary>
    /// Drops queued audio after a machine reset or state load.
    /// </summary>
    /// <remarks>
    /// Live backends should clear their ring/queue so the next timeline does not replay
    /// samples from the old one. Offline sinks that intentionally capture continuously
    /// may leave the default no-op implementation.
    /// </remarks>
    void Reset()
    {
    }

    /// <summary>
    /// Sets a live pitch-preserving playback ratio, or disables it with a ratio of one.
    /// </summary>
    /// <param name="playbackRatio">
    /// Playback speed relative to normal: 2 for fast-forward at double speed, 0.5 for
    /// half-speed slow motion, and 1 for normal output.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when this sink accepted the ratio. The default returns
    /// <see langword="false"/>, so capture sinks, hashing sinks, and headless sinks keep
    /// receiving the unscaled emulated stream.
    /// </returns>
    /// <remarks>
    /// This is a host presentation option. It must never alter the emulated PCM stream,
    /// recordings, the audio hash, or save states.
    /// </remarks>
    bool TrySetTimeStretch(double playbackRatio) => false;
}
