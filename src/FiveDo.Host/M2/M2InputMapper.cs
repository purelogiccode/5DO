using System;
using System.Collections.Generic;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Maps physical keyboard and gamepad state through an <see cref="M2InputConfig"/>
/// into an <see cref="M2InputState"/> snapshot.
/// </summary>
public static class M2InputMapper
{
    /// <summary>Maps physical inputs to one M2 board input snapshot.</summary>
    /// <param name="profile">Input profile providing bindings, pod settings, and optional DIP override.</param>
    /// <param name="keysDown">Set of canonical key names currently held down.</param>
    /// <param name="gamepad">Raw first-controller sample.</param>
    /// <param name="gunX">Light-gun X coordinate in screen pixels.</param>
    /// <param name="gunY">Light-gun Y coordinate in screen pixels.</param>
    /// <param name="pointerTrigger">Whether the mouse pointer trigger is held.</param>
    /// <param name="boardDefaultDipSwitches">Board-config default DIP switch byte.</param>
    /// <param name="deadZone">Gamepad stick dead zone.</param>
    /// <param name="triggerThreshold">Gamepad trigger threshold.</param>
    /// <param name="stickCurve">Gamepad stick response exponent.</param>
    /// <returns>The mapped M2 input snapshot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="profile"/> or <paramref name="keysDown"/> is null.</exception>
    public static M2InputState Map(
        M2InputConfig profile,
        IReadOnlySet<string> keysDown,
        GamepadState gamepad,
        int gunX,
        int gunY,
        bool pointerTrigger,
        byte boardDefaultDipSwitches,
        float deadZone = GamepadMapper.DefaultDeadZone,
        float triggerThreshold = GamepadMapper.DefaultTriggerThreshold,
        float stickCurve = GamepadMapper.DefaultStickCurve)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(keysDown);
        var pressed = new bool[M2InputActions.All.Count];
        foreach ((string key, M2InputAction action) in profile.Keyboard)
        {
            if ((uint)(int)action < (uint)pressed.Length && keysDown.Contains(key))
            {
                pressed[(int)action] = true;
            }
        }

        foreach ((string control, M2InputAction action) in profile.Gamepad)
        {
            if ((uint)(int)action >= (uint)pressed.Length)
            {
                continue;
            }

            if (GamepadMapper.IsControlPressed(control, gamepad, deadZone, triggerThreshold, stickCurve))
            {
                pressed[(int)action] = true;
            }
        }

        int stickX = (pressed[(int)M2InputAction.StickRight] ? 1 : 0)
            - (pressed[(int)M2InputAction.StickLeft] ? 1 : 0);
        int stickY = (pressed[(int)M2InputAction.StickDown] ? 1 : 0)
            - (pressed[(int)M2InputAction.StickUp] ? 1 : 0);
        ushort buttons = 0;
        if (pressed[(int)M2InputAction.A])
        {
            buttons |= 1 << 0;
        }

        if (pressed[(int)M2InputAction.B])
        {
            buttons |= 1 << 1;
        }

        if (pressed[(int)M2InputAction.C])
        {
            buttons |= 1 << 2;
        }

        if (pressed[(int)M2InputAction.D])
        {
            buttons |= 1 << 3;
        }

        if (pressed[(int)M2InputAction.E])
        {
            buttons |= 1 << 4;
        }

        if (pressed[(int)M2InputAction.F])
        {
            buttons |= 1 << 5;
        }

        bool fire = pressed[(int)M2InputAction.Trigger] || pointerTrigger;
        if (fire)
        {
            buttons |= 1 << 6;
        }

        uint stickButtons = 0;
        if (fire)
        {
            stickButtons |= M2StickInput.ButtonFire;
        }

        if (pressed[(int)M2InputAction.A])
        {
            stickButtons |= M2StickInput.ButtonA;
        }

        if (pressed[(int)M2InputAction.B])
        {
            stickButtons |= M2StickInput.ButtonB;
        }

        if (pressed[(int)M2InputAction.C])
        {
            stickButtons |= M2StickInput.ButtonC;
        }

        if (pressed[(int)M2InputAction.StickUp])
        {
            stickButtons |= M2StickInput.ButtonUp;
        }

        if (pressed[(int)M2InputAction.StickDown])
        {
            stickButtons |= M2StickInput.ButtonDown;
        }

        if (pressed[(int)M2InputAction.StickLeft])
        {
            stickButtons |= M2StickInput.ButtonLeft;
        }

        if (pressed[(int)M2InputAction.StickRight])
        {
            stickButtons |= M2StickInput.ButtonRight;
        }

        ushort axisX = AxisFromUnit(gamepad.LeftStickX);
        ushort axisY = AxisFromUnit(-gamepad.LeftStickY);
        ushort axisZ = AxisFromTriggerDelta(gamepad.RightTrigger - gamepad.LeftTrigger);
        var analogStick = new M2StickInput
        {
            X = axisX,
            Y = axisY,
            Z = axisZ,
            Buttons = stickButtons,
        };
        var steeringWheel = new M2StickInput
        {
            X = axisX,
            Y = 512,
            Z = axisZ,
            Buttons = stickButtons,
        };
        var lightGun = new M2LightGunInput
        {
            Buttons = fire ? M2LightGunInput.ButtonTrigger : 0u,
            Counter = PbusChainEncoder.LightgunCounter(gunX, gunY) & 0x000F_FFFFu,
            LinePulseCount = fire ? (byte)1 : (byte)0,
        };

        return new M2InputState
        {
            DipSwitches = profile.ResolveDipSwitches(boardDefaultDipSwitches),
            Service = pressed[(int)M2InputAction.Service],
            Service2 = pressed[(int)M2InputAction.Service2],
            Service3 = pressed[(int)M2InputAction.Service3],
            CoinMask = pressed[(int)M2InputAction.Coin] ? (byte)0x01 : (byte)0x00,
            StartMask = pressed[(int)M2InputAction.Start] ? (byte)0x01 : (byte)0x00,
            Player1 = new M2PlayerInput
            {
                StickX = (sbyte)stickX,
                StickY = (sbyte)stickY,
                Buttons = buttons,
                GunX = (ushort)Math.Clamp(gunX, 0, ushort.MaxValue),
                GunY = (ushort)Math.Clamp(gunY, 0, ushort.MaxValue),
                Trigger = fire,
                Reload = pressed[(int)M2InputAction.Reload],
                AimUp = pressed[(int)M2InputAction.AimUp],
            },
            AnalogStick = analogStick,
            SteeringWheel = steeringWheel,
            LightGun = lightGun,
        };
    }

    private static ushort AxisFromUnit(float axis)
    {
        float clamped = float.IsFinite(axis) ? Math.Clamp(axis, -1f, 1f) : 0f;
        return (ushort)Math.Clamp((int)MathF.Round(512f + (clamped * 511f)), 0, 1023);
    }

    private static ushort AxisFromTriggerDelta(float delta)
    {
        float clamped = float.IsFinite(delta) ? Math.Clamp(delta, -1f, 1f) : 0f;
        return (ushort)Math.Clamp((int)MathF.Round(512f + (clamped * 511f)), 0, 1023);
    }
}
