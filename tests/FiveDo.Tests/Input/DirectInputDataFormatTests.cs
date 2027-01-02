using System;
using System.Runtime.InteropServices;
using FiveDo.Frontend.Avalonia.Input;

namespace FiveDo.Tests.Input;

public sealed class DirectInputDataFormatTests
{
    private const uint AxisType = 0x80000003u | 0x00FFFF00u;
    private const uint ButtonType = 0x8000000Cu | 0x00FFFF00u;
    private const uint PovType = 0x80000010u | 0x00FFFF00u;
    private const uint AspectPosition = 0x00000100u;

    [Fact]
    public void Header_DescribesTheJoystick2Layout()
    {
        using var format = DirectInputDataFormat.Create();

        DidDataFormat header = format.ReadHeader();
        Assert.Equal((uint)Marshal.SizeOf<DidDataFormat>(), header.Size);
        Assert.Equal((uint)Marshal.SizeOf<DidObjectDataFormat>(), header.ObjectSize);
        Assert.Equal(1u, header.Flags);
        Assert.Equal(272u, header.DataSize);
        Assert.Equal(140u, header.ObjectCount);
        Assert.NotEqual(IntPtr.Zero, header.Objects);
        Assert.NotEqual(IntPtr.Zero, format.Pointer);
    }

    [Fact]
    public void Objects_CoverAxesPovHatsAndButtons()
    {
        using var format = DirectInputDataFormat.Create();

        for (var axis = 0; axis < DirectInputDataFormat.AxisCount; axis++)
        {
            DidObjectDataFormat entry = format.ReadObject(axis);
            Assert.Equal((uint)(axis * sizeof(int)), entry.Offset);
            Assert.Equal(AxisType, entry.Type);
            Assert.Equal(AspectPosition, entry.Flags);
            Assert.NotEqual(IntPtr.Zero, entry.Guid);
        }

        for (var pov = 0; pov < DirectInputDataFormat.PovCount; pov++)
        {
            DidObjectDataFormat entry = format.ReadObject(DirectInputDataFormat.AxisCount + pov);
            Assert.Equal(
                (uint)(DirectInputDataFormat.PovOffset + (pov * sizeof(int))),
                entry.Offset);
            Assert.Equal(PovType, entry.Type);
            Assert.NotEqual(IntPtr.Zero, entry.Guid);
        }

        for (var button = 0; button < DirectInputDataFormat.ButtonCount; button++)
        {
            DidObjectDataFormat entry = format.ReadObject(
                DirectInputDataFormat.AxisCount + DirectInputDataFormat.PovCount + button);
            Assert.Equal((uint)(DirectInputDataFormat.ButtonOffset + button), entry.Offset);
            Assert.Equal(ButtonType, entry.Type);
            Assert.Equal(IntPtr.Zero, entry.Guid);
        }
    }

    [Fact]
    public void Guids_MatchTheDirectInputAxisAndPovGuids()
    {
        using var format = DirectInputDataFormat.Create();

        string[] expected =
        [
            "A36D02E0-C9F3-11CF-BFC7-444553540000",
            "A36D02E1-C9F3-11CF-BFC7-444553540000",
            "A36D02E2-C9F3-11CF-BFC7-444553540000",
            "A36D02F4-C9F3-11CF-BFC7-444553540000",
            "A36D02F5-C9F3-11CF-BFC7-444553540000",
            "A36D02E3-C9F3-11CF-BFC7-444553540000",
            "A36D02E4-C9F3-11CF-BFC7-444553540000",
            "A36D02F2-C9F3-11CF-BFC7-444553540000",
        ];

        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(Guid.Parse(expected[index]), format.ReadGuid(index));
        }
    }

    [Fact]
    public void Objects_ReferenceTheExpectedAxisSliderAndPovGuids()
    {
        using var format = DirectInputDataFormat.Create();
        var slider = Guid.Parse("A36D02E4-C9F3-11CF-BFC7-444553540000");
        var pov = Guid.Parse("A36D02F2-C9F3-11CF-BFC7-444553540000");

        Assert.Equal(
            Guid.Parse("A36D02E0-C9F3-11CF-BFC7-444553540000"),
            Marshal.PtrToStructure<Guid>(format.ReadObject(0).Guid));
        Assert.Equal(slider, Marshal.PtrToStructure<Guid>(format.ReadObject(6).Guid));
        Assert.Equal(slider, Marshal.PtrToStructure<Guid>(format.ReadObject(7).Guid));
        for (var index = 0; index < DirectInputDataFormat.PovCount; index++)
        {
            Assert.Equal(
                pov,
                Marshal.PtrToStructure<Guid>(format.ReadObject(DirectInputDataFormat.AxisCount + index).Guid));
        }
    }

    [Fact]
    public void TryCreate_LoadsTheDirectInputBootstrapOnWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using DirectInputGamepadSource? source = DirectInputGamepadSource.TryCreate();
        Assert.NotNull(source);
    }
}
