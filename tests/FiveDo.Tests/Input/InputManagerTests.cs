using FiveDo.Host;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class InputManagerTests
{
    [Fact]
    public void KeyboardMapper_MapsAndReleasesBoundKeys()
    {
        var mapper = new KeyboardInputMapper([PlayerProfile.CreateDefault(1)]);

        Assert.True(mapper.SetKey("z", pressed: true));
        Assert.True(mapper.GetState(0).IsDown(ControllerButton.A));
        Assert.True(mapper.SetKey("Z", pressed: false));
        Assert.False(mapper.GetState(0).IsDown(ControllerButton.A));
        Assert.False(mapper.SetKey("NotAKey", pressed: true));
    }

    [Fact]
    public void KeyboardMapper_MatchesDefaultEnterAndBackspaceKeys()
    {
        var mapper = new KeyboardInputMapper([PlayerProfile.CreateDefault(1)]);

        Assert.True(mapper.SetKey("Return", pressed: true));
        Assert.True(mapper.GetState(0).IsDown(ControllerButton.P));
        Assert.True(mapper.SetKey("Return", pressed: false));
        Assert.False(mapper.GetState(0).IsDown(ControllerButton.P));

        Assert.True(mapper.SetKey("Back", pressed: true));
        Assert.True(mapper.GetState(0).IsDown(ControllerButton.X));
        Assert.True(mapper.SetKey("Back", pressed: false));
        Assert.False(mapper.GetState(0).IsDown(ControllerButton.X));
    }

    [Fact]
    public void KeyboardMapper_MatchesLegacyAliasesInUnnormalizedProfiles()
    {
        var profile = PlayerProfile.CreateDefault(1);
        profile.Keyboard.Clear();
        profile.Keyboard["Enter"] = ControllerButton.P;
        profile.Keyboard["Backspace"] = ControllerButton.X;
        var mapper = new KeyboardInputMapper([profile]);

        Assert.True(mapper.SetKey("Return", pressed: true));
        Assert.True(mapper.GetState(0).IsDown(ControllerButton.P));
        Assert.True(mapper.SetKey("Back", pressed: true));
        Assert.True(mapper.GetState(0).IsDown(ControllerButton.X));
    }

    [Fact]
    public void PlayerProfile_NormalizeMigratesLegacyKeyNames()
    {
        var profile = PlayerProfile.CreateDefault(1);
        profile.Keyboard.Clear();
        profile.Keyboard["Enter"] = ControllerButton.P;
        profile.Keyboard["Backspace"] = ControllerButton.X;

        profile.Normalize();

        Assert.Equal(ControllerButton.P, profile.Keyboard[KeyNames.ReturnKey]);
        Assert.Equal(ControllerButton.X, profile.Keyboard[KeyNames.BackKey]);
        Assert.False(profile.Keyboard.ContainsKey("Enter"));
        Assert.False(profile.Keyboard.ContainsKey("Backspace"));
    }

    [Fact]
    public void KeyboardMapper_AppliesBindingsPerPlayer()
    {
        var profile = PlayerProfile.CreateDefault(1);
        var profile2 = PlayerProfile.CreateDefault(2);
        profile2.Keyboard["Q"] = ControllerButton.C;
        var mapper = new KeyboardInputMapper([profile, profile2]);

        Assert.True(mapper.SetKey("Q", pressed: true));
        Assert.False(mapper.GetState(0).IsDown(ControllerButton.C));
        Assert.True(mapper.GetState(1).IsDown(ControllerButton.C));
    }

    [Fact]
    public void InputManager_MergesKeyboardAndGamepad()
    {
        var profile = InputProfile.CreateDefault();
        var gamepad = new FakeGamepad();
        var manager = new InputManager(profile, gamepad);
        manager.ControllerCount = 2;

        manager.Keyboard.SetKey("Z", pressed: true);
        gamepad.States[1] = new ControllerState(ControllerButton.B);

        var packet = new byte[PbusEncoder.PacketSize];
        manager.GetPbusData(packet);

        Assert.Equal(0x00, packet[2]);
        Assert.Equal(0x81, packet[3]);
        Assert.Equal(0x80, packet[4]);
        Assert.Equal(0x80, packet[5]);
    }

    [Fact]
    public void InputManager_IgnoresInactiveNonePortsWhenChoosingPacketFormat()
    {
        var manager = new InputManager(InputProfile.CreateDefault());
        manager.Devices.SetDevice(7, InputDeviceType.None);
        manager.ControllerCount = 1;

        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        int length = manager.GetPbusData(packet);

        Assert.Equal(PbusEncoder.PacketSize, length);
    }

    [Fact]
    public void ApplyInputDevices_OneActivePadWithInactiveNonePorts_KeepsTheLegacyPacket()
    {
        var settings = new AppSettings
        {
            ActiveInputDevices = 1,
            InputDevices =
            [
                "Joypad",
                "Joypad",
                "Joypad",
                "Joypad",
                "Joypad",
                "Joypad",
                "None",
                "None",
            ],
        };
        var manager = new InputManager(InputProfile.CreateDefault());
        settings.ApplyInputDevices(manager);
        manager.Keyboard.SetKey("Z", pressed: true);

        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        int length = manager.GetPbusData(packet);

        Assert.Equal(PbusEncoder.PacketSize, length);
        Assert.Equal(0x01, packet[3] & 0x01);
    }

    [Fact]
    public void InputManager_NonePortDoesNotGrowTheChain()
    {
        var manager = new InputManager(InputProfile.CreateDefault());
        manager.SetDevice(7, InputDeviceType.None);
        var packet = new byte[PbusEncoder.PacketSize];

        Assert.Equal(1, manager.ControllerCount);
        Assert.Equal(PbusEncoder.PacketSize, manager.GetPbusData(packet));
    }

    [Fact]
    public void InputManager_UsesTheChainForAnActivePeripheral()
    {
        var manager = new InputManager(InputProfile.CreateDefault());
        manager.Devices.SetDevice(0, InputDeviceType.Mouse);
        manager.ControllerCount = 1;

        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        int length = manager.GetPbusData(packet);

        Assert.NotEqual(PbusEncoder.PacketSize, length);
        Assert.True(length > 0);
    }

    private sealed class FakeGamepad : IGamepadBackend
    {
        internal ControllerState[] States { get; } = new ControllerState[PbusEncoder.MaxControllers];

        public int ControllerCount => 2;

        public void Poll()
        {
        }

        public ControllerState GetState(int player)
        {
            return States[player];
        }
    }
}
