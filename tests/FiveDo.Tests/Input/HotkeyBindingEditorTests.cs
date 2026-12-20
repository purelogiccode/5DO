using System;
using System.Collections.Generic;
using System.Linq;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class HotkeyBindingEditorTests
{
    [Fact]
    public void GetKey_ReadsTheDefaultProfile()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());

        Assert.Equal("F5", editor.GetKey(HotkeyAction.SaveState));
        Assert.Equal("F8", editor.GetKey(HotkeyAction.LoadState));
        Assert.Equal("F11", editor.GetKey(HotkeyAction.Fullscreen));
        Assert.Empty(editor.FindConflicts(InputProfile.CreateDefault()));
    }

    [Fact]
    public void Rebind_MovesTheKeyAwayFromItsPreviousAction()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());

        editor.Rebind(HotkeyAction.LoadState, "F5");

        Assert.Equal("F5", editor.GetKey(HotkeyAction.LoadState));
        Assert.Null(editor.GetKey(HotkeyAction.SaveState));
    }

    [Fact]
    public void Clear_IsPreservedWhenTheProfileIsNormalized()
    {
        var profile = InputProfile.CreateDefault();
        var editor = new HotkeyBindingEditor(profile);

        editor.Clear(HotkeyAction.SaveState);
        editor.ApplyTo(profile);
        profile.Normalize();

        Assert.Equal(string.Empty, profile.Hotkeys["SaveState"]);
        Assert.Null(new HotkeyBindingEditor(profile).GetKey(HotkeyAction.SaveState));
    }

    [Fact]
    public void ResetDefaults_RestoresEveryDefaultHotkey()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());
        editor.Clear(HotkeyAction.SaveState);
        editor.Rebind(HotkeyAction.LoadState, "F15");

        editor.ResetDefaults();

        Assert.Equal("F5", editor.GetKey(HotkeyAction.SaveState));
        Assert.Equal("F8", editor.GetKey(HotkeyAction.LoadState));
    }

    [Fact]
    public void ApplyTo_PreservesUnknownActionNames()
    {
        var profile = InputProfile.CreateDefault();
        profile.Hotkeys["FutureAction"] = "F13";
        var editor = new HotkeyBindingEditor(profile);
        editor.Rebind(HotkeyAction.Screenshot, "F16");

        editor.ApplyTo(profile);

        Assert.Equal("F16", profile.Hotkeys["Screenshot"]);
        Assert.Equal("F13", profile.Hotkeys["FutureAction"]);
    }

    [Fact]
    public void FindConflicts_DetectsDuplicateHotkeys()
    {
        var profile = InputProfile.CreateDefault();
        profile.Hotkeys["LoadState"] = profile.Hotkeys["SaveState"];
        var editor = new HotkeyBindingEditor(profile);

        Assert.Contains(
            editor.FindConflicts(profile),
            conflict => conflict.Contains("F5", StringComparison.Ordinal));
    }

    [Fact]
    public void FindConflicts_DetectsAPlayerKeyboardCollision()
    {
        var profile = InputProfile.CreateDefault();
        profile.Players[0].Keyboard["F5"] = ControllerButton.A;
        var editor = new HotkeyBindingEditor(profile);

        Assert.Contains(
            editor.FindConflicts(profile),
            conflict => conflict.Contains("Player 1 A", StringComparison.Ordinal));
    }

    [Fact]
    public void FindConflicts_NormalizesLegacyEnterKeyAgainstHotkeyAlias()
    {
        var profile = InputProfile.CreateDefault();
        profile.Players[0].Keyboard["Enter"] = ControllerButton.P;
        var editor = new HotkeyBindingEditor(profile);
        editor.Rebind(HotkeyAction.Pause, KeyNames.ReturnKey);

        IReadOnlyList<string> conflicts = editor.FindConflicts(profile);

        Assert.Contains(
            conflicts,
            conflict => conflict.Contains("Player 1 P", StringComparison.Ordinal));
    }

    [Fact]
    public void GetGamepadControl_IsEmptyByDefault()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());

        Assert.Null(editor.GetGamepadControl(HotkeyAction.SaveState));
    }

    [Fact]
    public void RebindGamepad_MovesTheControlToTheNewAction()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());

        editor.RebindGamepad(HotkeyAction.SaveState, "South");
        editor.RebindGamepad(HotkeyAction.LoadState, "South");

        Assert.Null(editor.GetGamepadControl(HotkeyAction.SaveState));
        Assert.Equal("South", editor.GetGamepadControl(HotkeyAction.LoadState));
    }

    [Fact]
    public void ClearGamepad_IsPreservedWhenApplied()
    {
        var profile = InputProfile.CreateDefault();
        var editor = new HotkeyBindingEditor(profile);
        editor.RebindGamepad(HotkeyAction.SaveState, "South");

        editor.ClearGamepad(HotkeyAction.SaveState);
        editor.ApplyTo(profile);

        Assert.Equal(string.Empty, profile.GamepadHotkeys["SaveState"]);
        Assert.Null(new HotkeyBindingEditor(profile).GetGamepadControl(HotkeyAction.SaveState));
    }

    [Fact]
    public void FindConflicts_DetectsGamepadPlayerCollisions()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.Players[0].Gamepad["South"] = ControllerButton.A;
        var editor = new HotkeyBindingEditor(profile);
        editor.RebindGamepad(HotkeyAction.SaveState, "South");

        Assert.Contains(
            editor.FindConflicts(profile),
            conflict => conflict.Contains("Player 1 A", StringComparison.Ordinal));
    }

    [Fact]
    public void FindConflicts_DetectsGamepadDeviceCollisions()
    {
        InputProfile profile = InputProfile.CreateDefault();
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            new GamepadDeviceInfo("xinput:slot0", GamepadBackendKind.XInput, "Pad A"),
            player: 1,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
            {
                ["South"] = ControllerButton.B,
            }));
        var editor = new HotkeyBindingEditor(profile);
        editor.RebindGamepad(HotkeyAction.SaveState, "South");

        Assert.Contains(
            editor.FindConflicts(profile),
            conflict => conflict.Contains("device Pad A", StringComparison.Ordinal));
        editor.ApplyTo(profile);
        Assert.Contains(
            profile.FindConflicts(),
            conflict => conflict.Contains("device Pad A", StringComparison.Ordinal));
    }

    [Fact]
    public void ApplyTo_PreservesUnknownGamepadActionNames()
    {
        var profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["FutureAction"] = "North";
        var editor = new HotkeyBindingEditor(profile);
        editor.RebindGamepad(HotkeyAction.Screenshot, "South");

        editor.ApplyTo(profile);

        Assert.Equal("South", profile.GamepadHotkeys["Screenshot"]);
        Assert.Equal("North", profile.GamepadHotkeys["FutureAction"]);
    }

    [Fact]
    public void Rebind_RejectsNone()
    {
        var editor = new HotkeyBindingEditor(InputProfile.CreateDefault());
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Rebind(HotkeyAction.None, "Q"));
    }

    [Fact]
    public void InputProfile_CloneCopiesGamepadHotkeys()
    {
        var profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys["SaveState"] = "South";

        InputProfile clone = profile.Clone();
        clone.GamepadHotkeys["SaveState"] = "North";

        Assert.Equal("South", profile.GamepadHotkeys["SaveState"]);
        Assert.Equal("North", clone.GamepadHotkeys["SaveState"]);
    }

    [Fact]
    public void Normalize_CreatesTheGamepadHotkeyMapForOlderProfiles()
    {
        var profile = InputProfile.CreateDefault();
        profile.GamepadHotkeys = null!;

        profile.Normalize();

        Assert.NotNull(profile.GamepadHotkeys);
        Assert.Empty(profile.GamepadHotkeys);
    }

    [Fact]
    public void Actions_ContainsEveryBindableActionOnce()
    {
        Assert.Equal(HotkeyBindingEditor.Actions.Count, HotkeyBindingEditor.Actions.Distinct().Count());
        Assert.DoesNotContain(HotkeyAction.None, HotkeyBindingEditor.Actions);
        Assert.Equal(17, HotkeyBindingEditor.Actions.Count);
    }
}
