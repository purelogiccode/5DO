namespace FiveDo.M2;

/// <summary>
/// Receives completed M2 raw frames.
/// </summary>
public interface IM2FrameSink
{
    /// <summary>Presents one completed frame.</summary>
    /// <param name="frame">Completed frame.</param>
    void Submit(M2RawFrame frame);
}
