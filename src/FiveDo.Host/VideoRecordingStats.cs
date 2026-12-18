namespace FiveDo.Host;

/// <summary>Per-recording frame performance and drop measurements.</summary>
/// <param name="SubmittedFrames">Frames offered to the recording backend.</param>
/// <param name="EncodedFrames">Frames accepted by the video encoder.</param>
/// <param name="DroppedFrames">Frames dropped because the backend queue was full.</param>
/// <param name="MaxQueueDepth">Largest number of frames queued or encoding at once.</param>
/// <param name="AverageSubmitMilliseconds">Mean caller-side frame render and queue time.</param>
/// <param name="MaxSubmitMilliseconds">Maximum caller-side frame render and queue time.</param>
/// <param name="AverageEncodeMilliseconds">Mean worker-side encode submission time.</param>
/// <param name="MaxEncodeMilliseconds">Maximum worker-side encode submission time.</param>
public sealed record VideoRecordingStats(
    int SubmittedFrames,
    int EncodedFrames,
    int DroppedFrames,
    int MaxQueueDepth,
    double AverageSubmitMilliseconds,
    double MaxSubmitMilliseconds,
    double AverageEncodeMilliseconds,
    double MaxEncodeMilliseconds);
