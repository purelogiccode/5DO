namespace FiveDo.Input;

/// <summary>
/// Identifies the platform backend that enumerated a gamepad.
/// </summary>
public enum GamepadBackendKind
{
    /// <summary>Unknown or synthetic backend.</summary>
    Unknown,

    /// <summary>Windows XInput slot.</summary>
    XInput,

    /// <summary>Windows DirectInput device.</summary>
    DirectInput,

    /// <summary>Linux evdev event device.</summary>
    Evdev,

    /// <summary>macOS IOKit HID device.</summary>
    IOKit,
}
