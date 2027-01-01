using Avalonia;
using Avalonia.Input;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

public sealed class InputControllerTests
{
    [Fact]
    public void ResolveKey_MapsDefaultAndCustomHotkeys()
    {
        InputProfile profile = InputProfile.CreateDefault();

        ResolvedHotkey f5 = InputController.ResolveKey(profile, Key.F5);
        Assert.Equal("F5", f5.KeyName);
        Assert.Equal(HotkeyAction.SaveState, f5.Action);

        Assert.Equal(HotkeyAction.Fullscreen, InputController.ResolveKey(profile, Key.F11).Action);
        Assert.Equal(HotkeyAction.Pause, InputController.ResolveKey(profile, Key.P).Action);
        Assert.Equal(HotkeyAction.None, InputController.ResolveKey(profile, Key.Q).Action);

        profile.Hotkeys["SlotNext"] = "J";
        ResolvedHotkey custom = InputController.ResolveKey(profile, Key.J);
        Assert.Equal("J", custom.KeyName);
        Assert.Equal(HotkeyAction.SlotNext, custom.Action);
    }

    [Theory]
    [InlineData(HotkeyAction.Pause)]
    [InlineData(HotkeyAction.ToggleFastForward)]
    [InlineData(HotkeyAction.SlowMotion)]
    [InlineData(HotkeyAction.ToggleGamegun)]
    public void AcceptToggleHotkey_IgnoresRepeatsUntilReleased(HotkeyAction action)
    {
        var controller = new InputController();

        Assert.True(controller.AcceptToggleHotkey(action, Key.P));
        Assert.True(controller.IsToggleKeyHeld(Key.P));
        Assert.False(controller.AcceptToggleHotkey(action, Key.P));

        controller.ReleaseToggleKey(Key.P);
        Assert.False(controller.IsToggleKeyHeld(Key.P));
        Assert.True(controller.AcceptToggleHotkey(action, Key.P));
    }

    [Fact]
    public void AcceptToggleHotkey_DoesNotTrackNonToggleActions()
    {
        var controller = new InputController();

        Assert.True(controller.AcceptToggleHotkey(HotkeyAction.Screenshot, Key.F12));
        Assert.True(controller.AcceptToggleHotkey(HotkeyAction.Screenshot, Key.F12));
        Assert.False(controller.IsToggleKeyHeld(Key.F12));
        Assert.True(controller.AcceptToggleHotkey(HotkeyAction.Pause, Key.P));
        controller.ClearHeldToggleKeys();
        Assert.False(controller.IsToggleKeyHeld(Key.P));
    }

    [Fact]
    public void PointerAndFastForwardState_TransitionsAreTracked()
    {
        var controller = new InputController();

        Assert.Null(controller.LastPointerPosition);
        Assert.False(controller.PointerLeftDown);
        Assert.False(controller.PointerMiddleDown);
        Assert.False(controller.PointerRightDown);
        Assert.False(controller.IsFastForwardHeld);

        controller.SetPointerButtons(left: true, middle: false, right: true);
        controller.SetLastPointerPosition(new Point(12, 34));
        Assert.True(controller.PointerLeftDown);
        Assert.False(controller.PointerMiddleDown);
        Assert.True(controller.PointerRightDown);
        Assert.Equal(new Point(12, 34), controller.LastPointerPosition);

        controller.MarkFastForwardHeld();
        Assert.True(controller.IsFastForwardHeld);
        controller.ClearFastForwardHeld();
        Assert.False(controller.IsFastForwardHeld);

        controller.ClearPointerState();
        Assert.Null(controller.LastPointerPosition);
        Assert.False(controller.PointerLeftDown);
        Assert.False(controller.PointerMiddleDown);
        Assert.False(controller.PointerRightDown);
    }

    [Theory]
    [InlineData(false, false, false, false, true)]
    [InlineData(true, true, false, false, true)]
    [InlineData(true, false, true, false, true)]
    [InlineData(true, false, false, true, true)]
    [InlineData(true, false, false, false, false)]
    public void ShouldUseDesktopGamepadNavigation_DetectsDesktopContexts(
        bool hasMachine,
        bool quickMenuOpen,
        bool libraryVisible,
        bool otherWindowActive,
        bool expected)
    {
        Assert.Equal(
            expected,
            InputController.ShouldUseDesktopGamepadNavigation(
                hasMachine,
                quickMenuOpen,
                libraryVisible,
                otherWindowActive));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void ShouldHandleQuickMenuGamepadAction_RequiresActiveQuickMenu(
        bool quickMenuOpen,
        bool activeWindowIsMainWindow,
        bool expected)
    {
        Assert.Equal(
            expected,
            InputController.ShouldHandleQuickMenuGamepadAction(quickMenuOpen, activeWindowIsMainWindow));
    }

    [Theory]
    [InlineData(true, true, true, 0)]
    [InlineData(false, true, true, 1)]
    [InlineData(false, false, true, 2)]
    [InlineData(false, false, false, 3)]
    public void ResolveLibraryFocusTarget_PrefersVisibleLibrarySurface(
        bool gridVisible,
        bool listVisible,
        bool coverlessVisible,
        int expected)
    {
        Assert.Equal(
            (LibraryFocusTarget)expected,
            InputController.ResolveLibraryFocusTarget(gridVisible, listVisible, coverlessVisible));
    }

    [Fact]
    public void UpdateDesktopGamepad_RoutesThroughNavigatorAndReset()
    {
        var controller = new InputController();
        var held = new GamepadState(GamepadButtons.DpadUp);

        Assert.Equal(DesktopGamepadAction.Up, controller.UpdateDesktopGamepad(held, 0));
        Assert.Equal(DesktopGamepadAction.None, controller.UpdateDesktopGamepad(held, 100));
        Assert.Equal(DesktopGamepadAction.Up, controller.UpdateDesktopGamepad(held, 380));

        controller.ResetDesktopGamepad();
        Assert.Equal(DesktopGamepadAction.Up, controller.UpdateDesktopGamepad(held, 400));
    }
}
