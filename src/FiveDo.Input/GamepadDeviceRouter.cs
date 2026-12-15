using System;
using System.Collections.Generic;

namespace FiveDo.Input;

/// <summary>
/// Resolves how a connected gamepad is mapped to a 3DO player port.
/// </summary>
/// <param name="PlayerIndex">Zero-based 3DO player index, 0-7.</param>
/// <param name="Profile">Matching saved device profile, or <see langword="null"/> when using global fallback.</param>
/// <param name="UsesDeviceBindings">
/// <see langword="true"/> when <paramref name="Profile"/> supplies a non-null binding map.
/// </param>
public readonly record struct GamepadDeviceRoute(
    int PlayerIndex,
    GamepadDeviceProfile? Profile,
    bool UsesDeviceBindings);

/// <summary>
/// Routes raw connected gamepads through per-device profiles with global fallback.
/// </summary>
/// <remarks>
/// A device with a saved profile keeps its assigned <see cref="GamepadDeviceProfile.Player"/>
/// regardless of its compact enumeration index, so unplugging another pad or changing
/// enumeration order does not move it to a different 3DO port. Devices without a profile
/// keep the existing behavior: compact index <c>i</c> maps to player <c>i</c> using that
/// player's global gamepad bindings. Multiple devices targeting the same player merge
/// their buttons with a bitwise OR.
/// </remarks>
public static class GamepadDeviceRouter
{
    /// <summary>Resolves the player port and profile for a connected device.</summary>
    /// <param name="profile">Input profile containing global players and device profiles.</param>
    /// <param name="device">Connected device identity.</param>
    /// <param name="compactIndex">Zero-based connected-controller index from the backend.</param>
    /// <returns>The resolved route.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public static GamepadDeviceRoute Resolve(
        InputProfile profile,
        GamepadDeviceInfo device,
        int compactIndex)
    {
        ArgumentNullException.ThrowIfNull(profile);
        GamepadDeviceProfile? deviceProfile = profile.GetDeviceProfile(device.DeviceId);
        int playerIndex = deviceProfile is not null
            ? Math.Clamp(deviceProfile.Player - 1, 0, PbusEncoder.MaxPorts - 1)
            : Math.Clamp(compactIndex, 0, PbusEncoder.MaxPorts - 1);
        bool usesDeviceBindings = deviceProfile?.Gamepad is not null;
        return new GamepadDeviceRoute(playerIndex, deviceProfile, usesDeviceBindings);
    }

    /// <summary>Gets the effective player bindings for one resolved device route.</summary>
    /// <param name="profile">Input profile containing global players and device profiles.</param>
    /// <param name="route">Resolved device route.</param>
    /// <returns>The player profile whose gamepad bindings apply to the device.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public static PlayerProfile ResolvePlayerBindings(InputProfile profile, GamepadDeviceRoute route)
    {
        ArgumentNullException.ThrowIfNull(profile);
        PlayerProfile player = route.PlayerIndex < profile.Players.Length
            ? profile.Players[route.PlayerIndex]
            : PlayerProfile.CreateDefault(route.PlayerIndex + 1);
        if (route.UsesDeviceBindings && route.Profile?.Gamepad is { } deviceBindings)
        {
            return new PlayerProfile
            {
                Name = player.Name,
                Keyboard = player.Keyboard,
                Gamepad = deviceBindings,
            };
        }

        return player;
    }

    /// <summary>Maps one device sample through its resolved route.</summary>
    /// <param name="profile">Input profile containing global players and device profiles.</param>
    /// <param name="route">Resolved device route.</param>
    /// <param name="state">Raw platform sample.</param>
    /// <param name="deadZone">Stick dead zone, 0-1.</param>
    /// <param name="triggerThreshold">Trigger threshold, 0-1.</param>
    /// <param name="stickCurve">Stick response curve, 0.5-2.</param>
    /// <returns>The mapped 3DO controller state.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public static ControllerState Map(
        InputProfile profile,
        GamepadDeviceRoute route,
        GamepadState state,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
    {
        return GamepadMapper.Map(
            ResolvePlayerBindings(profile, route),
            state,
            deadZone,
            triggerThreshold,
            stickCurve);
    }

    /// <summary>Maps every connected device into the eight player ports.</summary>
    /// <param name="profile">Input profile containing global players and device profiles.</param>
    /// <param name="devices">Connected device identities in compact backend order.</param>
    /// <param name="samples">Raw samples matching <paramref name="devices"/>.</param>
    /// <param name="destination">Destination eight-player state span; cleared before mapping.</param>
    /// <param name="deadZone">Stick dead zone, 0-1.</param>
    /// <param name="triggerThreshold">Trigger threshold, 0-1.</param>
    /// <param name="stickCurve">Stick response curve, 0.5-2.</param>
    /// <returns>The number of connected devices mapped.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> is null.</exception>
    public static int MapConnected(
        InputProfile profile,
        IReadOnlyList<GamepadDeviceInfo> devices,
        IReadOnlyList<GamepadState> samples,
        Span<ControllerState> destination,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(samples);
        destination.Clear();
        int count = Math.Min(Math.Min(devices.Count, samples.Count), PbusEncoder.MaxPorts);
        for (var index = 0; index < count; index++)
        {
            GamepadDeviceRoute route = Resolve(profile, devices[index], index);
            ControllerState mapped = Map(profile, route, samples[index], deadZone, triggerThreshold, stickCurve);
            destination[route.PlayerIndex] = new ControllerState(
                destination[route.PlayerIndex].Buttons | mapped.Buttons);
        }

        return count;
    }
}
