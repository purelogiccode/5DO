namespace FiveDo.Input;

/// <summary>
/// Stable identity and display metadata for one connected gamepad.
/// </summary>
/// <param name="DeviceId">
/// Stable identifier scoped by backend, for example <c>xinput:slot0</c> or
/// <c>dinput:&lt;instance-guid&gt;</c>. Device profiles are keyed by this value.
/// </param>
/// <param name="Backend">Platform backend that enumerated the device.</param>
/// <param name="Name">Human-readable device or product name.</param>
public readonly record struct GamepadDeviceInfo(
    string DeviceId,
    GamepadBackendKind Backend,
    string Name)
{
    /// <summary>Gets a value indicating whether this record carries a usable device ID.</summary>
    public bool IsValid => !string.IsNullOrWhiteSpace(DeviceId);

    /// <summary>Gets the display name, falling back to the device ID when no name is known.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Name)
        ? (DeviceId ?? string.Empty)
        : Name.Trim();

    /// <summary>Gets the backend name for display in the device picker and diagnostics.</summary>
    public string BackendLabel => Backend switch
    {
        GamepadBackendKind.XInput => "XInput",
        GamepadBackendKind.DirectInput => "DirectInput",
        GamepadBackendKind.Evdev => "evdev",
        GamepadBackendKind.IOKit => "IOKit",
        _ => "Unknown",
    };
}
