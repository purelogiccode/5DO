using System;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class GamepadDeviceIdentityTests
{
    [Fact]
    public void XInput_IdentityIsStablePerSlot()
    {
        GamepadDeviceInfo first = XInputGamepadSource.CreateDeviceInfo(0);
        GamepadDeviceInfo again = XInputGamepadSource.CreateDeviceInfo(0);
        GamepadDeviceInfo other = XInputGamepadSource.CreateDeviceInfo(1);

        Assert.Equal("xinput:slot0", first.DeviceId);
        Assert.Equal(GamepadBackendKind.XInput, first.Backend);
        Assert.Equal("XInput controller (slot 1)", first.DisplayName);
        Assert.Equal(first, again);
        Assert.NotEqual(first.DeviceId, other.DeviceId, StringComparer.Ordinal);
    }

    [Fact]
    public void DirectInput_IdentityUsesInstanceGuidAndProductName()
    {
        Guid instance = Guid.Parse("12345678-1234-1234-1234-1234567890AB");
        GamepadDeviceInfo info = DirectInputGamepadSource.BuildDeviceInfo(
            instance,
            "Instance Name",
            "USB Gamepad");

        Assert.Equal($"dinput:{instance:D}", info.DeviceId);
        Assert.Equal(GamepadBackendKind.DirectInput, info.Backend);
        Assert.Equal("USB Gamepad", info.DisplayName);

        GamepadDeviceInfo fallback = DirectInputGamepadSource.BuildDeviceInfo(instance, "Instance Name", " ");
        Assert.Equal("Instance Name", fallback.DisplayName);
    }

    [Fact]
    public void Evdev_IdentityPrefersUniqueIdThenPhysicalPathThenName()
    {
        GamepadDeviceInfo unique = EvdevGamepadSource.BuildDeviceInfo(
            0x03,
            0x054C,
            0x0CE6,
            0x0100,
            "DualSense",
            "usb-1/input0",
            "serial-123",
            "/dev/input/event4");
        GamepadDeviceInfo moved = EvdevGamepadSource.BuildDeviceInfo(
            0x03,
            0x054C,
            0x0CE6,
            0x0100,
            "DualSense",
            "usb-2/input0",
            "serial-123",
            "/dev/input/event9");

        Assert.Equal("evdev:0003:054c:0ce6:0100:serial-123", unique.DeviceId);
        Assert.Equal(unique.DeviceId, moved.DeviceId);
        Assert.Equal(GamepadBackendKind.Evdev, unique.Backend);
        Assert.Equal("DualSense", unique.DisplayName);

        GamepadDeviceInfo byPhysical = EvdevGamepadSource.BuildDeviceInfo(
            0x03, 0x054C, 0x0CE6, 0x0100, "Pad", "usb-1/input0", "", "/dev/input/event4");
        Assert.Contains("usb-1/input0", byPhysical.DeviceId, StringComparison.Ordinal);

        GamepadDeviceInfo byName = EvdevGamepadSource.BuildDeviceInfo(
            0x03, 0x054C, 0x0CE6, 0x0100, "Pad", "", "", "/dev/input/event4");
        Assert.EndsWith(":Pad", byName.DeviceId, StringComparison.Ordinal);
    }

    [Fact]
    public void Evdev_DecodeIoctlStringTrimsAtNul()
    {
        byte[] buffer = new byte[16];
        "Pad\0garbage"u8.CopyTo(buffer);
        Assert.Equal("Pad", EvdevGamepadSource.DecodeIoctlString(buffer));
    }

    [Fact]
    public void MacOsIokit_IdentityUsesVendorProductLocationAndOptionalSerial()
    {
        GamepadDeviceInfo info = MacOsGamepadSource.BuildDeviceInfo(
            0x05AC,
            0x1234,
            0x00000042,
            " SERIAL ",
            "Gamepad");

        Assert.Equal("iokit:05ac:1234:00000042:SERIAL", info.DeviceId);
        Assert.Equal(GamepadBackendKind.IOKit, info.Backend);
        Assert.Equal("Gamepad", info.DisplayName);

        GamepadDeviceInfo noSerial = MacOsGamepadSource.BuildDeviceInfo(
            0x05AC, 0x1234, 0x00000042, null, "");
        Assert.Equal("iokit:05ac:1234:00000042", noSerial.DeviceId);
        Assert.Equal("macOS controller", noSerial.DisplayName);
    }
}
