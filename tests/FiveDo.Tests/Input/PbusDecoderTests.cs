using System;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class PbusDecoderTests
{
    [Fact]
    public void Decode_RoundtripsEveryButtonForEverySlot()
    {
        ControllerButton all = ControllerButton.A | ControllerButton.B | ControllerButton.C
                               | ControllerButton.P | ControllerButton.X | ControllerButton.L
                               | ControllerButton.R | ControllerButton.Up | ControllerButton.Down
                               | ControllerButton.Left | ControllerButton.Right;
        var states = new ControllerState[PbusEncoder.MaxControllers];
        for (var i = 0; i < states.Length; i++)
        {
            states[i] = new ControllerState(all);
        }

        var packet = new byte[PbusEncoder.PacketSize];
        PbusEncoder.Encode(states, packet);
        ControllerState[] decoded = PbusDecoder.Decode(packet);

        for (var i = 0; i < PbusEncoder.MaxControllers; i++)
        {
            Assert.Equal(all, decoded[i].Buttons);
            Assert.True(PbusDecoder.IsConnected(packet, i));
        }

        // The legacy packet carries six controllers; ports 7-8 are chain-only.
        Assert.Equal(ControllerButton.None, decoded[6].Buttons);
        Assert.Equal(ControllerButton.None, decoded[7].Buttons);
        Assert.False(PbusDecoder.IsConnected(packet, 6));
        Assert.False(PbusDecoder.IsConnected(packet, 7));
    }

    [Fact]
    public void Decode_EmptyPacketReportsDisconnectedSlots()
    {
        var packet = new byte[PbusEncoder.PacketSize];
        ControllerState[] decoded = PbusDecoder.Decode(packet);

        foreach (ControllerState state in decoded)
        {
            Assert.Equal(ControllerButton.None, state.Buttons);
        }

        Assert.False(PbusDecoder.IsConnected(packet, 0));
        Assert.False(PbusDecoder.IsConnected(packet, 5));
    }

    [Fact]
    public void Decode_ShortPacketReturnsEmptyStates()
    {
        ControllerState[] decoded = PbusDecoder.Decode(new byte[] { 0x00, 0x48 });

        Assert.Equal(ControllerButton.None, decoded[0].Buttons);
        Assert.False(PbusDecoder.IsConnected(new byte[] { 0x00, 0x48 }, 0));
    }

    [Fact]
    public void Decode_ChainPacketRoundtripsJoypadsAndSkipsPeripherals()
    {
        var devices = new InputDeviceSet();
        devices.SetDevice(0, InputDeviceType.Joypad);
        devices.SetDevice(1, InputDeviceType.Mouse);
        devices.SetDevice(2, InputDeviceType.Joypad);
        devices.SetJoypad(0, new ControllerState(ControllerButton.A));
        devices.SetJoypad(2, new ControllerState(ControllerButton.B));
        devices.SetMouse(1, new MouseState(1, 2, Left: true, Middle: false, Right: false, Shift: false));
        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        var length = devices.Encode(packet);

        ControllerState[] decoded = PbusDecoder.Decode(packet.AsSpan(0, length));

        Assert.Equal(ControllerButton.A, decoded[0].Buttons);
        Assert.Equal(ControllerButton.B, decoded[1].Buttons);
        Assert.Equal(ControllerButton.None, decoded[2].Buttons);
    }

    [Fact]
    public void DecodeController_ReadsAChainJoypadSlot()
    {
        var devices = new InputDeviceSet();
        devices.SetDevice(0, InputDeviceType.Mouse);
        devices.SetDevice(1, InputDeviceType.Joypad);
        devices.SetDevice(2, InputDeviceType.Joypad);
        devices.SetJoypad(1, new ControllerState(ControllerButton.C));
        devices.SetJoypad(2, new ControllerState(ControllerButton.P));
        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        var length = devices.Encode(packet);

        Assert.Equal(
            ControllerButton.C,
            PbusDecoder.DecodeController(packet.AsSpan(0, length), 0).Buttons);
        Assert.Equal(
            ControllerButton.P,
            PbusDecoder.DecodeController(packet.AsSpan(0, length), 1).Buttons);
        Assert.Equal(
            ControllerButton.None,
            PbusDecoder.DecodeController(packet.AsSpan(0, length), 2).Buttons);
    }

    [Fact]
    public void IsConnected_FollowsChainJoypadRecords()
    {
        var devices = new InputDeviceSet();
        devices.SetDevice(0, InputDeviceType.Mouse);
        devices.SetDevice(1, InputDeviceType.Joypad);
        devices.SetDevice(2, InputDeviceType.Joypad);
        devices.SetJoypad(1, new ControllerState(ControllerButton.A));
        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        var length = devices.Encode(packet);

        Assert.True(PbusDecoder.IsConnected(packet.AsSpan(0, length), 0));
        Assert.True(PbusDecoder.IsConnected(packet.AsSpan(0, length), 1));
        Assert.False(PbusDecoder.IsConnected(packet.AsSpan(0, length), 2));
        Assert.False(PbusDecoder.IsConnected(packet.AsSpan(0, length), 3));

        var joypads = new byte[PbusChainEncoder.MaxPacketSize];
        int joypadLength = PbusChainEncoder.Encode(
            [ControllerState.Empty, ControllerState.Empty],
            joypads);
        Assert.True(PbusDecoder.IsConnected(joypads.AsSpan(0, joypadLength), 0));
        Assert.True(PbusDecoder.IsConnected(joypads.AsSpan(0, joypadLength), 1));
        Assert.False(PbusDecoder.IsConnected(joypads.AsSpan(0, joypadLength), 2));

        var empty = new byte[PbusChainEncoder.MaxPacketSize];
        int emptyLength = PbusChainEncoder.Encode([], empty);
        Assert.False(PbusDecoder.IsConnected(empty.AsSpan(0, emptyLength), 0));
    }

    [Fact]
    public void DecodeController_RejectsInvalidSlots()
    {
        var packet = new byte[PbusEncoder.PacketSize];

        Assert.Throws<ArgumentOutOfRangeException>(() => PbusDecoder.DecodeController(packet, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PbusDecoder.DecodeController(packet, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => PbusDecoder.IsConnected(packet, 8));
    }

    [Fact]
    public void FormatButtons_ReturnsNoneOrTheReferenceOrder()
    {
        Assert.Equal("None", PbusDecoder.FormatButtons(ControllerState.Empty));
        Assert.Equal(
            "A,B,C,P,X,L,R,Up,Down,Left,Right",
            PbusDecoder.FormatButtons(new ControllerState(
                ControllerButton.A | ControllerButton.B | ControllerButton.C
                | ControllerButton.P | ControllerButton.X | ControllerButton.L
                | ControllerButton.R | ControllerButton.Up | ControllerButton.Down
                | ControllerButton.Left | ControllerButton.Right)));
        Assert.Equal(
            "A,Up",
            PbusDecoder.FormatButtons(new ControllerState(ControllerButton.A | ControllerButton.Up)));
    }

    [Fact]
    public void Decode_MatchesEncodedSlotOffsets()
    {
        var packet = new byte[PbusEncoder.PacketSize];
        PbusEncoder.Encode(
            [
                new ControllerState(ControllerButton.A),
                new ControllerState(ControllerButton.B),
                new ControllerState(ControllerButton.C),
                new ControllerState(ControllerButton.L),
                new ControllerState(ControllerButton.R),
                new ControllerState(ControllerButton.Up),
            ],
            packet);

        ControllerState[] decoded = PbusDecoder.Decode(packet);

        Assert.True(decoded[0].IsDown(ControllerButton.A));
        Assert.True(decoded[1].IsDown(ControllerButton.B));
        Assert.True(decoded[2].IsDown(ControllerButton.C));
        Assert.True(decoded[3].IsDown(ControllerButton.L));
        Assert.True(decoded[4].IsDown(ControllerButton.R));
        Assert.True(decoded[5].IsDown(ControllerButton.Up));
    }
}
