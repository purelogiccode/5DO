using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Per-device gamepad mapping profile, keyed by stable device ID in <see cref="InputProfile.DeviceProfiles"/>.
/// </summary>
/// <remarks>
/// <see cref="Gamepad"/> is an override mapping for this device. A <see langword="null"/>
/// mapping inherits the global player profile's gamepad bindings; an empty mapping
/// intentionally clears every gamepad binding for the device. The <see cref="Player"/>
/// assignment keeps the device on the same 3DO player port across hot-plug order changes.
/// </remarks>
public sealed class GamepadDeviceProfile
{
    /// <summary>Gets or sets the stable backend-scoped device ID.</summary>
    public string DeviceId { get; set; } = string.Empty;

    /// <summary>Gets or sets the backend that enumerated the device.</summary>
    public GamepadBackendKind Backend { get; set; } = GamepadBackendKind.Unknown;

    /// <summary>Gets or sets the display name captured when the profile was created.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the one-based 3DO player port, 1-8.</summary>
    public int Player { get; set; } = 1;

    /// <summary>Gets or sets device-specific gamepad bindings, or <see langword="null"/> to inherit the global player profile.</summary>
    public IDictionary<string, ControllerButton>? Gamepad { get; set; }

    /// <summary>Creates a device profile from identity metadata.</summary>
    /// <param name="device">Connected device identity.</param>
    /// <param name="player">One-based 3DO player port.</param>
    /// <param name="bindings">Optional binding override; <see langword="null"/> inherits global bindings.</param>
    /// <returns>The new profile.</returns>
    public static GamepadDeviceProfile Create(
        GamepadDeviceInfo device,
        int player,
        IDictionary<string, ControllerButton>? bindings = null)
    {
        return new GamepadDeviceProfile
        {
            DeviceId = device.DeviceId?.Trim() ?? string.Empty,
            Backend = device.Backend,
            Name = string.IsNullOrWhiteSpace(device.Name)
                ? (device.DeviceId?.Trim() ?? string.Empty)
                : device.Name.Trim(),
            Player = Math.Clamp(player, 1, PbusEncoder.MaxPorts),
            Gamepad = bindings is null
                ? null
                : new Dictionary<string, ControllerButton>(bindings, StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>Repairs missing, null, or out-of-range members after JSON deserialization.</summary>
    public void Normalize()
    {
        // JSON can deserialize null despite the non-nullable annotations.
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        DeviceId ??= string.Empty;
        // ReSharper disable once NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract
        Name ??= string.Empty;
        DeviceId = DeviceId.Trim();
        Name = Name.Trim();
        if (!Enum.IsDefined(Backend))
        {
            Backend = GamepadBackendKind.Unknown;
        }

        Player = Math.Clamp(Player, 1, PbusEncoder.MaxPorts);
        if (Name.Length == 0)
        {
            Name = DeviceId;
        }

        if (Gamepad is null)
        {
            return;
        }

        var normalized = new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase);
        foreach ((var name, ControllerButton button) in Gamepad)
        {
            if (string.IsNullOrWhiteSpace(name) || !Enum.IsDefined(button))
            {
                continue;
            }

            normalized[name.Trim()] = button;
        }

        Gamepad = normalized;
    }

    /// <summary>Creates a deep copy of this device profile.</summary>
    /// <returns>A copy that can be edited without changing the original.</returns>
    public GamepadDeviceProfile Clone()
    {
        return new GamepadDeviceProfile
        {
            DeviceId = DeviceId,
            Backend = Backend,
            Name = Name,
            Player = Player,
            Gamepad = Gamepad is null
                ? null
                : new Dictionary<string, ControllerButton>(Gamepad, StringComparer.OrdinalIgnoreCase),
        };
    }
}
