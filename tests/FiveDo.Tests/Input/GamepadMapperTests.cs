using System;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class GamepadMapperTests
{
    [Fact]
    public void DefaultProfile_MapsFaceButtonsAndDpad()
    {
        var profile = PlayerProfile.CreateDefault(1);
        var state = new GamepadState(
            GamepadButtons.South | GamepadButtons.West | GamepadButtons.North
            | GamepadButtons.Start | GamepadButtons.DpadUp | GamepadButtons.DpadRight);

        ControllerState mapped = GamepadMapper.Map(profile, state);

        Assert.True(mapped.IsDown(ControllerButton.A));
        Assert.True(mapped.IsDown(ControllerButton.B));
        Assert.True(mapped.IsDown(ControllerButton.C));
        Assert.True(mapped.IsDown(ControllerButton.P));
        Assert.True(mapped.IsDown(ControllerButton.Up));
        Assert.True(mapped.IsDown(ControllerButton.Right));
        Assert.False(mapped.IsDown(ControllerButton.Down));
        Assert.False(mapped.IsDown(ControllerButton.Left));
    }

    [Fact]
    public void LeftStick_FallsBackToDpadBindings()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["DpadUp"] = ControllerButton.Up;
        profile.Gamepad["DpadLeft"] = ControllerButton.Left;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, LeftStickX: -0.9f, LeftStickY: 0.9f));

        Assert.True(mapped.IsDown(ControllerButton.Up));
        Assert.True(mapped.IsDown(ControllerButton.Left));
        Assert.False(mapped.IsDown(ControllerButton.Down));
        Assert.False(mapped.IsDown(ControllerButton.Right));
    }

    [Fact]
    public void ExplicitStickBindings_DisableTheDpadFallback()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["DpadUp"] = ControllerButton.Up;
        profile.Gamepad["LeftStickUp"] = ControllerButton.C;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, LeftStickY: 0.9f));

        Assert.True(mapped.IsDown(ControllerButton.C));
        Assert.False(mapped.IsDown(ControllerButton.Up));
    }

    [Fact]
    public void PartialStickBindings_KeepTheDpadFallbackForUnboundDirections()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["DpadUp"] = ControllerButton.Up;
        profile.Gamepad["DpadDown"] = ControllerButton.Down;
        profile.Gamepad["DpadLeft"] = ControllerButton.Left;
        profile.Gamepad["DpadRight"] = ControllerButton.Right;
        profile.Gamepad["LeftStickLeft"] = ControllerButton.C;

        ControllerState mapped = GamepadMapper.Map(
            profile,
            new GamepadState(GamepadButtons.None, LeftStickX: -0.9f, LeftStickY: 0.9f));

        Assert.True(mapped.IsDown(ControllerButton.C));
        Assert.True(mapped.IsDown(ControllerButton.Up));
        Assert.False(mapped.IsDown(ControllerButton.Left));
        Assert.False(mapped.IsDown(ControllerButton.Down));
        Assert.False(mapped.IsDown(ControllerButton.Right));
    }

    [Fact]
    public void AnalogTrigger_FallsBackToTheShoulderBinding()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["LeftShoulder"] = ControllerButton.L;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, LeftTrigger: 0.8f));

        Assert.True(mapped.IsDown(ControllerButton.L));
    }

    [Fact]
    public void AnalogTrigger_RespectsThresholdsAboveTheDefault()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["LeftTrigger"] = ControllerButton.C;
        profile.Gamepad["LeftShoulder"] = ControllerButton.L;

        ControllerState below = GamepadMapper.Map(
            profile,
            new GamepadState(GamepadButtons.None, LeftTrigger: 0.6f),
            triggerThreshold: 0.8f);
        ControllerState above = GamepadMapper.Map(
            profile,
            new GamepadState(GamepadButtons.None, LeftTrigger: 0.9f),
            triggerThreshold: 0.8f);

        Assert.False(below.IsDown(ControllerButton.C));
        Assert.False(below.IsDown(ControllerButton.L));
        Assert.True(above.IsDown(ControllerButton.C));
        Assert.False(above.IsDown(ControllerButton.L));
    }

    [Fact]
    public void ExplicitTriggerBinding_WinsOverTheShoulderFallback()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["LeftShoulder"] = ControllerButton.L;
        profile.Gamepad["LeftTrigger"] = ControllerButton.C;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, LeftTrigger: 0.8f));

        Assert.True(mapped.IsDown(ControllerButton.C));
        Assert.False(mapped.IsDown(ControllerButton.L));
    }

    [Theory]
    [InlineData(0.49f, false)]
    [InlineData(0.5f, false)]
    [InlineData(0.51f, true)]
    public void StickDeadZone_IsExclusive(float axis, bool pressed)
    {
        var profile = new PlayerProfile();
        profile.Gamepad["LeftStickRight"] = ControllerButton.Right;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, LeftStickX: axis));

        Assert.Equal(pressed, mapped.IsDown(ControllerButton.Right));
    }

    [Fact]
    public void BindingNames_AreCaseInsensitive()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["south"] = ControllerButton.A;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.South));

        Assert.True(mapped.IsDown(ControllerButton.A));
    }

    [Fact]
    public void RightStickBindings_MapIndependently()
    {
        var profile = new PlayerProfile();
        profile.Gamepad["RightStickUp"] = ControllerButton.C;
        profile.Gamepad["RightStickDown"] = ControllerButton.B;

        ControllerState mapped = GamepadMapper.Map(profile, new GamepadState(GamepadButtons.None, RightStickY: -0.8f));

        Assert.True(mapped.IsDown(ControllerButton.B));
        Assert.False(mapped.IsDown(ControllerButton.C));
    }

    [Theory]
    [InlineData(0.45f, 1f, false)]
    [InlineData(0.45f, 0.5f, true)]
    [InlineData(0.70f, 1f, true)]
    [InlineData(0.70f, 2f, false)]
    public void StickCurve_ShapesTravelBeforeTheDeadZone(float axis, float curve, bool pressed)
    {
        var profile = new PlayerProfile();
        profile.Gamepad["LeftStickRight"] = ControllerButton.Right;

        ControllerState mapped = GamepadMapper.Map(
            profile,
            new GamepadState(GamepadButtons.None, LeftStickX: axis),
            stickCurve: curve);

        Assert.Equal(pressed, mapped.IsDown(ControllerButton.Right));
    }

    [Fact]
    public void InvalidStickCurve_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadMapper.Map(PlayerProfile.CreateDefault(1), GamepadState.Empty, stickCurve: 0.25f));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadMapper.Map(PlayerProfile.CreateDefault(1), GamepadState.Empty, stickCurve: 2.5f));
    }

    [Fact]
    public void InvalidDeadZone_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadMapper.Map(PlayerProfile.CreateDefault(1), GamepadState.Empty, deadZone: 1.5f));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadMapper.Map(PlayerProfile.CreateDefault(1), GamepadState.Empty, triggerThreshold: -0.1f));
    }
}
