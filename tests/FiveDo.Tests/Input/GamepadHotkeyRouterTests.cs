using System;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class GamepadHotkeyRouterTests
{
    [Fact]
    public void ResolveMask_IsEmptyByDefault()
    {
        InputProfile profile = InputProfile.CreateDefault();

        Assert.Equal(0, GamepadHotkeyRouter.ResolveMask(profile, GamepadState.Empty));
    }

    [Fact]
    public void ResolveMask_ResolvesBoundButtonsAndTriggers()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["SaveState"] = "South";
        profile.GamepadHotkeys["LoadState"] = "LeftTrigger";
        profile.GamepadHotkeys["Screenshot"] = "LeftStickUp";

        int mask = GamepadHotkeyRouter.ResolveMask(
            profile,
            new GamepadState(
                GamepadButtons.South,
                LeftStickY: 0.8f,
                LeftTrigger: 0.7f));

        Assert.True((mask & (1 << (int)HotkeyAction.SaveState)) != 0);
        Assert.True((mask & (1 << (int)HotkeyAction.LoadState)) != 0);
        Assert.True((mask & (1 << (int)HotkeyAction.Screenshot)) != 0);
    }

    [Fact]
    public void ResolveMask_IgnoresControlsBelowTheirThresholds()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["LoadState"] = "LeftTrigger";
        profile.GamepadHotkeys["Screenshot"] = "LeftStickUp";

        int mask = GamepadHotkeyRouter.ResolveMask(
            profile,
            new GamepadState(
                GamepadButtons.None,
                LeftStickY: 0.3f,
                LeftTrigger: 0.3f));

        Assert.Equal(0, mask);
    }

    [Fact]
    public void ResolveMask_IgnoresUnknownActionsAndControls()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["NotARealAction"] = "South";
        profile.GamepadHotkeys["SaveState"] = "NotAControl";

        Assert.Equal(0, GamepadHotkeyRouter.ResolveMask(profile, new GamepadState(GamepadButtons.South)));
    }

    [Fact]
    public void Decode_ReturnsActionsInEnumOrder()
    {
        var mask = (1 << (int)HotkeyAction.SaveState)
            | (1 << (int)HotkeyAction.LoadState)
            | (1 << (int)HotkeyAction.Screenshot);

        var actions = GamepadHotkeyRouter.Decode(mask);

        Assert.Equal(
            new[] { HotkeyAction.SaveState, HotkeyAction.LoadState, HotkeyAction.Screenshot },
            actions);
    }

    [Fact]
    public void ResolveMask_UsesTheStickCurve()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["Screenshot"] = "LeftStickRight";
        var state = new GamepadState(GamepadButtons.None, LeftStickX: 0.45f);

        Assert.Equal(0, GamepadHotkeyRouter.ResolveMask(profile, state));
        Assert.Equal(
            1 << (int)HotkeyAction.Screenshot,
            GamepadHotkeyRouter.ResolveMask(profile, state, stickCurve: 0.5f));
    }

    [Fact]
    public void ResolveMask_RejectsNullProfileAndInvalidThresholds()
    {
        Assert.Throws<ArgumentNullException>(() => GamepadHotkeyRouter.ResolveMask(null!, GamepadState.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadHotkeyRouter.ResolveMask(InputProfile.CreateDefault(), GamepadState.Empty, deadZone: 2f));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadHotkeyRouter.ResolveMask(
                InputProfile.CreateDefault(),
                GamepadState.Empty,
                triggerThreshold: -1f));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => GamepadHotkeyRouter.ResolveMask(
                InputProfile.CreateDefault(),
                GamepadState.Empty,
                stickCurve: 3f));
    }
}
