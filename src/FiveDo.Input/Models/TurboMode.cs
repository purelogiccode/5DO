namespace FiveDo.Input;

/// <summary>
/// How a per-button turbo binding decides that autofire is active.
/// </summary>
public enum TurboMode
{
    /// <summary>Pulse while the button is held.</summary>
    Hold,

    /// <summary>Press the button once to start pulsing and again to stop.</summary>
    Toggle,
}
