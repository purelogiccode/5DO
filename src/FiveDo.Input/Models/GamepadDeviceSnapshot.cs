namespace FiveDo.Input;

/// <summary>
/// A connected gamepad's identity and its latest raw sample.
/// </summary>
/// <param name="Info">Stable device identity and display name.</param>
/// <param name="State">Latest normalized raw platform sample.</param>
public readonly record struct GamepadDeviceSnapshot(GamepadDeviceInfo Info, GamepadState State);
