namespace FiveDo.M2;

/// <summary>
/// Supplies the current M2 board input snapshot.
/// </summary>
public interface IM2InputSource
{
    /// <summary>Reads the current input snapshot.</summary>
    /// <returns>The current board inputs.</returns>
    M2InputState Snapshot();
}
