using System;
using System.Collections.Generic;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

public sealed class GamepadDeviceRoutingTests
{
    [Fact]
    public void Backend_RoutesTwoGamepadsDifferentlyAndPreservesHotplugAssignment()
    {
        var profile = InputProfile.CreateDefault();
        var padA = new GamepadDeviceInfo("dinput:11111111-1111-1111-1111-111111111111", GamepadBackendKind.DirectInput, "Pad A");
        var padB = new GamepadDeviceInfo("xinput:slot0", GamepadBackendKind.XInput, "Pad B");
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            padA,
            player: 1,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.A }));
        profile.SetDeviceProfile(GamepadDeviceProfile.Create(
            padB,
            player: 2,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.B }));
        var source = new MutableRawSource();
        source.Add(padA, new GamepadState(GamepadButtons.South));
        source.Add(padB, new GamepadState(GamepadButtons.South));
        using var backend = new PlatformGamepadBackend(source, profile);

        backend.Poll();

        Assert.Equal(2, backend.ControllerCount);
        Assert.True(backend.GetState(0).IsDown(ControllerButton.A));
        Assert.True(backend.GetState(1).IsDown(ControllerButton.B));
        Assert.Equal(1, backend.GetAssignedPlayer(0));
        Assert.Equal(2, backend.GetAssignedPlayer(1));
        IReadOnlyList<GamepadDeviceSnapshot> devices = backend.GetDevices();
        Assert.Equal(2, devices.Count);
        Assert.Equal(padA.DeviceId, devices[0].Info.DeviceId);
        Assert.Equal(padB.DeviceId, devices[1].Info.DeviceId);

        // Unplug Pad A: Pad B moves to compact index 0 but stays on player 2.
        source.Clear();
        source.Add(padB, new GamepadState(GamepadButtons.South));
        backend.Poll();
        Assert.Equal(2, backend.ControllerCount);
        Assert.False(backend.GetState(0).IsDown(ControllerButton.A));
        Assert.True(backend.GetState(1).IsDown(ControllerButton.B));
        Assert.Equal(2, backend.GetAssignedPlayer(0));

        // Replug Pad A after Pad B: both keep their saved players and bindings.
        source.Add(padA, new GamepadState(GamepadButtons.South));
        backend.Poll();
        Assert.Equal(2, backend.ControllerCount);
        Assert.Equal(2, backend.GetAssignedPlayer(0));
        Assert.Equal(1, backend.GetAssignedPlayer(1));
        Assert.True(backend.GetState(0).IsDown(ControllerButton.A));
        Assert.True(backend.GetState(1).IsDown(ControllerButton.B));
    }

    [Fact]
    public void Backend_UpdateProfileAppliesPerGameDeviceOverrideOnNextPoll()
    {
        var profile = InputProfile.CreateDefault();
        var pad = new GamepadDeviceInfo("xinput:slot0", GamepadBackendKind.XInput, "Pad");
        var source = new MutableRawSource();
        source.Add(pad, new GamepadState(GamepadButtons.South));
        using var backend = new PlatformGamepadBackend(source, profile);

        backend.Poll();
        Assert.True(backend.GetState(0).IsDown(ControllerButton.A));

        InputProfile gameProfile = profile.Clone();
        gameProfile.SetDeviceProfile(GamepadDeviceProfile.Create(
            pad,
            player: 1,
            new Dictionary<string, ControllerButton>(StringComparer.OrdinalIgnoreCase) { ["South"] = ControllerButton.C }));
        backend.UpdateProfile(gameProfile);
        backend.Poll();

        Assert.True(backend.GetState(0).IsDown(ControllerButton.C));
        Assert.False(backend.GetState(0).IsDown(ControllerButton.A));
    }

    private sealed class MutableRawSource : IRawGamepadSource
    {
        private readonly List<GamepadDeviceInfo> _infos = [];
        private readonly List<GamepadState> _states = [];

        public int Count => _infos.Count;

        public void Add(GamepadDeviceInfo info, GamepadState state)
        {
            _infos.Add(info);
            _states.Add(state);
        }

        public void Clear()
        {
            _infos.Clear();
            _states.Clear();
        }

        public void Poll()
        {
        }

        public GamepadState Read(int index)
        {
            return index >= 0 && index < _states.Count ? _states[index] : GamepadState.Empty;
        }

        public GamepadDeviceInfo GetDeviceInfo(int index)
        {
            return index >= 0 && index < _infos.Count ? _infos[index] : default;
        }

        public void Dispose()
        {
        }
    }
}
