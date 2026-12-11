using System;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers the controller-only desktop focus state machine (UX-44).</summary>
public sealed class DesktopGamepadNavigatorTests
{
    [Fact]
    public void Update_MapsFaceButtonsAndStartToSingleActions()
    {
        var navigator = new DesktopGamepadNavigator();

        Assert.Equal(
            DesktopGamepadAction.Accept,
            navigator.Update(new GamepadState(GamepadButtons.South), 0));
        Assert.Equal(
            DesktopGamepadAction.None,
            navigator.Update(new GamepadState(GamepadButtons.South), 100));
        Assert.Equal(
            DesktopGamepadAction.Cancel,
            navigator.Update(new GamepadState(GamepadButtons.East), 120));
        Assert.Equal(
            DesktopGamepadAction.Menu,
            navigator.Update(new GamepadState(GamepadButtons.Start), 140));
    }

    [Fact]
    public void Update_MapsDpadToDirection()
    {
        var navigator = new DesktopGamepadNavigator();

        Assert.Equal(
            DesktopGamepadAction.Up,
            navigator.Update(new GamepadState(GamepadButtons.DpadUp), 0));
        Assert.Equal(
            DesktopGamepadAction.Down,
            navigator.Update(new GamepadState(GamepadButtons.DpadDown), 100));
        Assert.Equal(
            DesktopGamepadAction.Left,
            navigator.Update(new GamepadState(GamepadButtons.DpadLeft), 200));
        Assert.Equal(
            DesktopGamepadAction.Right,
            navigator.Update(new GamepadState(GamepadButtons.DpadRight), 300));
    }

    [Fact]
    public void Update_RepeatsHeldDirectionAfterTheInitialDelayOnly()
    {
        var navigator = new DesktopGamepadNavigator();
        var held = new GamepadState(GamepadButtons.DpadDown);

        Assert.Equal(DesktopGamepadAction.Down, navigator.Update(held, 0));
        Assert.Equal(DesktopGamepadAction.None, navigator.Update(held, 100));
        Assert.Equal(DesktopGamepadAction.None, navigator.Update(held, 379));
        Assert.Equal(DesktopGamepadAction.Down, navigator.Update(held, 380));
        Assert.Equal(DesktopGamepadAction.None, navigator.Update(held, 400));
        Assert.Equal(DesktopGamepadAction.Down, navigator.Update(held, 475));
    }

    [Fact]
    public void Update_AcceptsLeftStickPastTheDeadZone()
    {
        var navigator = new DesktopGamepadNavigator();

        Assert.Equal(
            DesktopGamepadAction.None,
            navigator.Update(new GamepadState(GamepadButtons.None, LeftStickX: 0.4f), 0));
        Assert.Equal(
            DesktopGamepadAction.Right,
            navigator.Update(new GamepadState(GamepadButtons.None, LeftStickX: 0.7f), 100));
        Assert.Equal(
            DesktopGamepadAction.None,
            navigator.Update(new GamepadState(GamepadButtons.None, LeftStickX: 0.4f), 200));
        Assert.Equal(
            DesktopGamepadAction.Left,
            navigator.Update(new GamepadState(GamepadButtons.None, LeftStickX: -0.9f), 300));
    }

    [Fact]
    public void Update_PrioritizesVerticalStickMovement()
    {
        var navigator = new DesktopGamepadNavigator();

        Assert.Equal(
            DesktopGamepadAction.Up,
            navigator.Update(
                new GamepadState(GamepadButtons.None, LeftStickX: 0.9f, LeftStickY: 0.9f),
                0));
    }

    [Fact]
    public void Update_AllowsTheSameDirectionAfterRelease()
    {
        var navigator = new DesktopGamepadNavigator();
        var held = new GamepadState(GamepadButtons.DpadLeft);

        Assert.Equal(DesktopGamepadAction.Left, navigator.Update(held, 0));
        Assert.Equal(DesktopGamepadAction.None, navigator.Update(GamepadState.Empty, 100));
        Assert.Equal(DesktopGamepadAction.Left, navigator.Update(held, 200));
    }

    [Fact]
    public void Reset_ClearsHeldEdgesAndRepeatState()
    {
        var navigator = new DesktopGamepadNavigator();
        var held = new GamepadState(GamepadButtons.DpadUp | GamepadButtons.South);

        Assert.Equal(DesktopGamepadAction.Accept, navigator.Update(held, 0));
        navigator.Reset();
        Assert.Equal(DesktopGamepadAction.Accept, navigator.Update(held, 100));
    }

    [Fact]
    public void Constructor_RejectsAnInvalidDeadZone()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DesktopGamepadNavigator(-0.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DesktopGamepadNavigator(1.1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DesktopGamepadNavigator(double.NaN));
    }
}
