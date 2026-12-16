using System;
using System.Collections.Generic;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class GamepadDeviceProfileTests
{
    private static readonly GamepadDeviceInfo PadA =
        new("dinput:00000000-0000-0000-0000-0000000000a1", GamepadBackendKind.DirectInput, "Pad A");

    private static readonly GamepadDeviceInfo PadB =
        new("xinput:slot0", GamepadBackendKind.XInput, "Pad B");

    [Fact]
    public void DeviceProfiles_NormalizeCloneAndRoundtripThroughJson()
    {
        var profile = InputProfile.CreateDefault();
        var deviceProfile = GamepadDeviceProfile.Create(
            PadA,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
            {
                ["South"] = ControllerButton.C,
                ["North"] = ControllerButton.A,
            });
        profile.SetDeviceProfile(deviceProfile);

        InputProfile clone = profile.Clone();
        clone.GetDeviceProfile(PadA.DeviceId)!.Player = 4;
        clone.GetDeviceProfile(PadA.DeviceId)!.Gamepad!["South"] = ControllerButton.B;

        Assert.Equal(2, profile.GetDeviceProfile(PadA.DeviceId)!.Player);
        Assert.Equal(ControllerButton.C, profile.GetDeviceProfile(PadA.DeviceId)!.Gamepad!["South"]);
        Assert.Equal(4, clone.GetDeviceProfile(PadA.DeviceId)!.Player);
        Assert.Equal(ControllerButton.B, clone.GetDeviceProfile(PadA.DeviceId)!.Gamepad!["South"]);

        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"5do-device-profile-{Guid.NewGuid():N}.json");
        try
        {
            InputProfileStore.Save(path, profile);
            InputProfile loaded = InputProfileStore.Load(path);
            GamepadDeviceProfile? restored = loaded.GetDeviceProfile(PadA.DeviceId.ToUpperInvariant());
            Assert.NotNull(restored);
            Assert.Equal(PadA.DeviceId, restored.DeviceId);
            Assert.Equal(GamepadBackendKind.DirectInput, restored.Backend);
            Assert.Equal("Pad A", restored.Name);
            Assert.Equal(2, restored.Player);
            Assert.Equal(ControllerButton.C, restored.Gamepad!["South"]);
            Assert.Equal(ControllerButton.A, restored.Gamepad["North"]);
            Assert.True(loaded.RemoveDeviceProfile(PadA.DeviceId));
            Assert.Null(loaded.GetDeviceProfile(PadA.DeviceId));

            var nullMap = InputProfile.CreateDefault();
            nullMap.DeviceProfiles = null!;
            Assert.Empty(nullMap.Clone().DeviceProfiles);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void LegacyProfileWithoutDeviceProfiles_LoadsWithEmptyMapAndPreservedBindings()
    {
        const string legacyJson = """
            {
              "Players": [
                {
                  "Name": "Player 1",
                  "Keyboard": { "Q": "A" },
                  "Gamepad": { "South": "C" }
                }
              ],
              "Hotkeys": {}
            }
            """;
        string path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            $"5do-legacy-input-{Guid.NewGuid():N}.json");
        try
        {
            System.IO.File.WriteAllText(path, legacyJson);
            InputProfile loaded = InputProfileStore.Load(path);

            Assert.Empty(loaded.DeviceProfiles);
            Assert.Equal(8, loaded.Players.Length);
            Assert.Equal(ControllerButton.A, loaded.Players[0].Keyboard["Q"]);
            Assert.Equal(ControllerButton.C, loaded.Players[0].Gamepad["South"]);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Fact]
    public void DeviceProfileNormalize_RepairsNullAndOutOfRangeMembers()
    {
        var profile = new GamepadDeviceProfile
        {
            DeviceId = "  pad  ",
            Backend = (GamepadBackendKind)99,
            Name = "",
            Player = 99,
            Gamepad = new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
            {
                [" South "] = ControllerButton.A,
                [""] = ControllerButton.B,
                ["Broken"] = (ControllerButton)999,
            },
        };

        profile.Normalize();

        Assert.Equal("pad", profile.DeviceId);
        Assert.Equal(GamepadBackendKind.Unknown, profile.Backend);
        Assert.Equal("pad", profile.Name);
        Assert.Equal(PbusEncoder.MaxPorts, profile.Player);
        Assert.Single(profile.Gamepad!);
        Assert.Equal(ControllerButton.A, profile.Gamepad!["South"]);

        profile.Player = -3;
        profile.Normalize();
        Assert.Equal(1, profile.Player);
    }

    [Fact]
    public void Router_TwoDevicesUseDifferentMappingsInTheSameSession()
    {
        var profile = InputProfile.CreateDefault();
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadA,
            player: 1,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
            {
                ["South"] = ControllerButton.A,
                ["West"] = ControllerButton.L,
            }));
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadB,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)
            {
                ["South"] = ControllerButton.C,
                ["East"] = ControllerButton.B,
            }));

        GamepadDeviceInfo[] devices = [PadA, PadB];
        GamepadState[] samples =
        [
            new(GamepadButtons.South | GamepadButtons.West),
            new(GamepadButtons.South | GamepadButtons.East),
        ];
        ControllerState[] players = new ControllerState[PbusEncoder.MaxPorts];

        int mapped = GamepadDeviceRouter.MapConnected(profile, devices, samples, players);

        Assert.Equal(2, mapped);
        Assert.True(players[0].IsDown(ControllerButton.A));
        Assert.True(players[0].IsDown(ControllerButton.L));
        Assert.False(players[0].IsDown(ControllerButton.C));
        Assert.True(players[1].IsDown(ControllerButton.C));
        Assert.True(players[1].IsDown(ControllerButton.B));
        Assert.False(players[1].IsDown(ControllerButton.A));
        Assert.False(players[2].IsDown(ControllerButton.A));
    }

    [Fact]
    public void Router_HotplugOrderChangeKeepsDeviceOnAssignedPlayerAndMapping()
    {
        var profile = InputProfile.CreateDefault();
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadA,
            player: 1,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.A }));
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadB,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.B }));
        var stateA = new GamepadState(GamepadButtons.South);
        var stateB = new GamepadState(GamepadButtons.South);
        ControllerState[] players = new ControllerState[PbusEncoder.MaxPorts];

        GamepadDeviceRouter.MapConnected(profile, [PadA, PadB], [stateA, stateB], players);
        Assert.True(players[0].IsDown(ControllerButton.A));
        Assert.True(players[1].IsDown(ControllerButton.B));

        // Pad B moves to compact index 0 after being unplugged and replugged in a
        // different order. Its stable device profile still targets player 2.
        GamepadDeviceRouter.MapConnected(profile, [PadB, PadA], [stateB, stateA], players);
        Assert.True(players[0].IsDown(ControllerButton.A));
        Assert.True(players[1].IsDown(ControllerButton.B));

        GamepadDeviceRouter.MapConnected(profile, [PadB], [stateB], players);
        Assert.False(players[0].IsDown(ControllerButton.A));
        Assert.True(players[1].IsDown(ControllerButton.B));
    }

    [Fact]
    public void Router_FallsBackToGlobalPlayerBindingsAndHonorsNullOrEmptyOverrides()
    {
        var profile = InputProfile.CreateDefault();
        profile.Players[0].Gamepad.Clear();
        profile.Players[0].Gamepad["South"] = ControllerButton.A;
        profile.Players[1].Gamepad.Clear();
        profile.Players[1].Gamepad["South"] = ControllerButton.L;

        GamepadDeviceRoute fallback = GamepadDeviceRouter.Resolve(profile, PadA, compactIndex: 1);
        Assert.Equal(1, fallback.PlayerIndex);
        Assert.False(fallback.UsesDeviceBindings);
        Assert.True(GamepadDeviceRouter.Map(
            profile,
            fallback,
            new GamepadState(GamepadButtons.South)).IsDown(ControllerButton.L));

        profile.SetDeviceProfile(GamepadDeviceProfile.Create(PadA, player: 2, bindings: null));
        GamepadDeviceRoute inherited = GamepadDeviceRouter.Resolve(profile, PadA, compactIndex: 0);
        Assert.Equal(1, inherited.PlayerIndex);
        Assert.True(inherited.UsesDeviceBindings is false);
        Assert.True(GamepadDeviceRouter.Map(
            profile,
            inherited,
            new GamepadState(GamepadButtons.South)).IsDown(ControllerButton.L));

        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadA,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase)));
        GamepadDeviceRoute cleared = GamepadDeviceRouter.Resolve(profile, PadA, compactIndex: 0);
        Assert.Equal(1, cleared.PlayerIndex);
        Assert.True(cleared.UsesDeviceBindings);
        Assert.Equal(
            ControllerButton.None,
            GamepadDeviceRouter.Map(profile, cleared, new GamepadState(GamepadButtons.South)).Buttons);
    }

    [Fact]
    public void Router_MergesTwoDevicesAssignedToTheSamePlayer()
    {
        var profile = InputProfile.CreateDefault();
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadA,
            player: 3,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.A }));
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            PadB,
            player: 3,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.R }));
        ControllerState[] players = new ControllerState[PbusEncoder.MaxPorts];

        GamepadDeviceRouter.MapConnected(
            profile,
            [PadA, PadB],
            [new GamepadState(GamepadButtons.South), new GamepadState(GamepadButtons.South)],
            players);

        Assert.True(players[2].IsDown(ControllerButton.A));
        Assert.True(players[2].IsDown(ControllerButton.R));
        Assert.False(players[0].IsDown(ControllerButton.A));
    }

    [Fact]
    public void Wizard_CapturesNewlyPressedControlsAndSkipsTargets()
    {
        var wizard = new GamepadDeviceMappingWizard(
            PadA,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.A },
            targets: [ControllerButton.A, ControllerButton.Up, ControllerButton.B]);

        Assert.Equal(ControllerButton.A, wizard.CurrentTarget);
        Assert.False(wizard.IsComplete);

        GamepadState pressedEast = new(GamepadButtons.East);
        string? captured = wizard.Capture(GamepadState.Empty, pressedEast);
        Assert.Equal("East", captured);
        Assert.Equal(1, wizard.Step);
        Assert.Equal(ControllerButton.A, wizard.Profile.Gamepad!["East"]);
        Assert.Equal(ControllerButton.A, wizard.Profile.Gamepad["South"]);

        // Holding the same control does not capture again.
        Assert.Null(wizard.Capture(pressedEast, pressedEast));
        Assert.Equal(1, wizard.Step);

        Assert.True(wizard.Skip());
        Assert.Equal(2, wizard.Step);
        Assert.Equal(ControllerButton.B, wizard.CurrentTarget);

        GamepadState pressedDpadUp = pressedEast with { Buttons = GamepadButtons.East | GamepadButtons.DpadUp };
        Assert.Equal("DpadUp", wizard.Capture(pressedEast, pressedDpadUp));
        Assert.True(wizard.IsComplete);
        Assert.Equal(ControllerButton.B, wizard.Profile.Gamepad!["DpadUp"]);
        Assert.False(wizard.MapControl("South"));
        Assert.Equal(2, wizard.Profile.Player);
        Assert.Equal(PadA.DeviceId, wizard.Profile.DeviceId);
        Assert.Equal(GamepadBackendKind.DirectInput, wizard.Profile.Backend);
    }

    [Fact]
    public void Wizard_RejectsUnknownControlsAndTracksStickEdges()
    {
        var wizard = new GamepadDeviceMappingWizard(PadA, player: 1, targets: [ControllerButton.Left, ControllerButton.Right]);
        Assert.False(wizard.MapControl("NotAControl"));
        Assert.Equal(0, wizard.Step);

        GamepadState centered = GamepadState.Empty;
        GamepadState right = new(GamepadButtons.None, LeftStickX: 0.9f);
        Assert.Equal("LeftStickRight", wizard.Capture(centered, right));
        Assert.Equal(ControllerButton.Left, wizard.Profile.Gamepad!["LeftStickRight"]);
        Assert.Null(wizard.Capture(right, right));
        Assert.Equal(1, wizard.Step);
    }
}
