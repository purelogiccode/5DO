using System;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2ScaffoldingTests
{
    [Fact]
    public void Constants_MatchDocumentedHardwareClocks()
    {
        Assert.Equal(66_666_700, M2Constants.CpuClockHz);
        Assert.Equal(33_333_350, M2Constants.BusClockHz);
        Assert.Equal(44_100, M2Constants.AudioSampleRateHz);
        Assert.Equal(0x2000_0000u, M2Constants.BootRomBaseAddress);
        Assert.Equal(0xFFF0_0000u, M2Constants.BootRomMirrorBaseAddress);
        Assert.Equal(0x0020_0000u, M2Constants.BootRomSize);
        Assert.Equal(0x0010_0000u, M2Constants.BootRomMirrorSize);
        Assert.Equal(0x4000_0000u, M2Constants.MainRamBaseAddress);
        Assert.Equal(0x0100_0000u, M2Constants.MainRamMaxSize);
    }

    [Fact]
    public void Bus_MapsMainRamWithBigEndianAccess()
    {
        var bus = new M2Bus();
        var ram = new M2Memory(0x1000);
        bus.Map(M2Constants.MainRamBaseAddress, 0x1000, ram, "main-ram");

        bus.WriteUInt32(M2Constants.MainRamBaseAddress + 0x10, 0x1234_5678);
        Assert.Equal(0x12, bus.ReadByte(M2Constants.MainRamBaseAddress + 0x10));
        Assert.Equal(0x34, bus.ReadByte(M2Constants.MainRamBaseAddress + 0x11));
        Assert.Equal(0x1234_5678u, bus.ReadUInt32(M2Constants.MainRamBaseAddress + 0x10));
        Assert.Equal(0x1234_5678u, ram.ReadUInt32(0x10));

        bus.WriteUInt16(M2Constants.MainRamBaseAddress + 0x20, 0xABCD);
        Assert.Equal(0xAB, bus.ReadByte(M2Constants.MainRamBaseAddress + 0x20));
        Assert.Equal(0xCD, bus.ReadByte(M2Constants.MainRamBaseAddress + 0x21));

        bus.WriteUInt64(M2Constants.MainRamBaseAddress + 0x30, 0x0123_4567_89AB_CDEFul);
        Assert.Equal(0x0123_4567_89AB_CDEFul, bus.ReadUInt64(M2Constants.MainRamBaseAddress + 0x30));
        Assert.Equal(1, bus.RegionCount);
    }

    [Fact]
    public void Bus_SupportsAliasedRegions()
    {
        var bus = new M2Bus();
        var bootRom = new M2Memory(0x1000);
        bus.Map(M2Constants.BootRomBaseAddress, 0x1000, bootRom, "boot-rom");
        bus.Map(M2Constants.BootRomMirrorBaseAddress, 0x1000, bootRom, "boot-rom-mirror");

        bus.WriteUInt32(M2Constants.BootRomBaseAddress, 0xDEAD_BEEF);

        Assert.Equal(0xDEAD_BEEFu, bus.ReadUInt32(M2Constants.BootRomMirrorBaseAddress));
        Assert.Equal(0xDEAD_BEEFu, bootRom.ReadUInt32(0));
    }

    [Fact]
    public void Bus_UnmappedAccess_ThrowsWithAddressAndWidth()
    {
        var bus = new M2Bus();

        M2BusAccessException exception = Assert.Throws<M2BusAccessException>(() => bus.ReadUInt32(0x1234_0000));

        Assert.Equal(0x1234_0000u, exception.Address);
        Assert.Equal(4, exception.Width);
        Assert.Contains("0x12340000", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bus_AccessCrossingRegionBoundary_Throws()
    {
        var bus = new M2Bus();
        bus.Map(M2Constants.MainRamBaseAddress, 0x1000, new M2Memory(0x1000), "main-ram");

        M2BusAccessException exception = Assert.Throws<M2BusAccessException>(
            () => bus.ReadUInt32(M2Constants.MainRamBaseAddress + 0x0FFE));

        Assert.Equal(M2Constants.MainRamBaseAddress + 0x0FFEu, exception.Address);
        Assert.Equal(4, exception.Width);
        Assert.Contains("boundary", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Bus_OverlappingRegion_Throws()
    {
        var bus = new M2Bus();
        bus.Map(M2Constants.MainRamBaseAddress, 0x1000, new M2Memory(0x1000), "main-ram");

        Assert.Throws<InvalidOperationException>(
            () => bus.Map(M2Constants.MainRamBaseAddress + 0x0800, 0x0800, new M2Memory(0x0800), "overlap"));
    }

    [Fact]
    public void Memory_OutOfRangeAccess_Throws()
    {
        var memory = new M2Memory(16);

        M2BusAccessException exception = Assert.Throws<M2BusAccessException>(() => memory.ReadUInt32(14));

        Assert.Equal(14u, exception.Address);
        Assert.Equal(4, exception.Width);
        Assert.Equal(16, memory.Size);
    }

    [Fact]
    public void RawFrame_ValidatesGeometryAndCrop()
    {
        byte[] pixels = new byte[768 * 262 * 2];
        var crop = new M2FrameCrop(126, 20, 640, 240);
        var frame = new M2RawFrame(
            768,
            262,
            768 * 2,
            M2PixelFormat.Rgb555,
            7,
            pixels,
            crop);

        Assert.Equal(768, frame.Width);
        Assert.Equal(262, frame.Height);
        Assert.Equal(768 * 2, frame.Stride);
        Assert.Equal(M2PixelFormat.Rgb555, frame.PixelFormat);
        Assert.Equal(7, frame.Sequence);
        Assert.Equal(pixels.Length, frame.Pixels.Length);
        Assert.Equal(crop, frame.Crop);
        Assert.Equal(2, M2RawFrame.GetBytesPerPixel(M2PixelFormat.Rgb555));
        Assert.Equal(3, M2RawFrame.GetBytesPerPixel(M2PixelFormat.Rgb888));
        Assert.Equal(4, M2RawFrame.GetBytesPerPixel(M2PixelFormat.Bgra8888));

        Assert.Throws<ArgumentException>(
            () => new M2RawFrame(768, 262, 768, M2PixelFormat.Rgb555, 0, pixels));
        Assert.Throws<ArgumentException>(
            () => new M2RawFrame(768, 262, 768 * 2, M2PixelFormat.Rgb555, 0, new byte[10]));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new M2RawFrame(768, 262, 768 * 2, M2PixelFormat.Rgb555, 0, pixels, new M2FrameCrop(700, 20, 100, 240)));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => M2RawFrame.GetBytesPerPixel((M2PixelFormat)99));
    }

    [Fact]
    public void InputState_DefaultsToNeutral()
    {
        M2InputState empty = M2InputState.Empty;

        Assert.Equal(0, empty.DipSwitches);
        Assert.False(empty.Service);
        Assert.Equal(0, empty.CoinMask);
        Assert.Equal(0, empty.StartMask);
        Assert.Equal(default, empty.Player1);
        Assert.Equal(default, empty.Player4);

        var state = new M2InputState
        {
            DipSwitches = 0x5A,
            Service = true,
            CoinMask = 0b0001,
            StartMask = 0b0010,
            Player1 = new M2PlayerInput
            {
                StickX = -1,
                StickY = 2,
                Buttons = 0x0101,
                GunX = 320,
                GunY = 240,
                Trigger = true,
                Reload = true,
                AimUp = false,
            },
        };

        Assert.Equal(0x5A, state.DipSwitches);
        Assert.True(state.Service);
        Assert.Equal(0b0001, state.CoinMask);
        Assert.Equal(0b0010, state.StartMask);
        Assert.Equal(-1, state.Player1.StickX);
        Assert.Equal(2, state.Player1.StickY);
        Assert.Equal(0x0101, state.Player1.Buttons);
        Assert.Equal(320, state.Player1.GunX);
        Assert.Equal(240, state.Player1.GunY);
        Assert.True(state.Player1.Trigger);
        Assert.True(state.Player1.Reload);
        Assert.False(state.Player1.AimUp);
    }

    [Fact]
    public void StateSection_RoundTripsSyntheticM2State()
    {
        var original = new SyntheticM2State
        {
            Cycle = 0x0123_4567_89AB_CDEFul,
            Counter = -42,
            Scalar = 1.25f,
            Bytes = [1, 2, 3, 4, 5, 6],
        };
        var writer = new StateWriter();
        writer.WriteSection(new SyntheticM2Section(original));

        var reader = new StateReader(writer.ToArray());
        Assert.True(reader.TryReadSection(out StateSectionReader? sectionReader));
        Assert.NotNull(sectionReader);
        Assert.Equal(M2StateSectionIds.Machine, sectionReader.Id);
        Assert.Equal(SyntheticM2Section.SectionVersion, sectionReader.Version);

        var restored = new SyntheticM2State();
        new SyntheticM2Section(restored).Load(sectionReader);
        Assert.Equal(original.Cycle, restored.Cycle);
        Assert.Equal(original.Counter, restored.Counter);
        Assert.Equal(original.Scalar, restored.Scalar);
        Assert.Equal(original.Bytes, restored.Bytes);
        Assert.Equal(0, sectionReader.Remaining);
        Assert.False(reader.TryReadSection(out _));
        Assert.Equal("M2 Machine", M2StateSectionIds.GetName(M2StateSectionIds.Machine));
        Assert.Equal("Unknown", M2StateSectionIds.GetName(0xFFFF));
        Assert.True(M2StateSectionIds.Machine > StateSectionIds.RetroAchievements);
    }

    private sealed class SyntheticM2State : IM2Stateful
    {
        public ulong Cycle { get; set; }

        public int Counter { get; set; }

        public float Scalar { get; set; }

        public byte[] Bytes { get; set; } = [];

        public void Save(IStateWriter writer)
        {
            writer.WriteUInt64(Cycle);
            writer.WriteInt32(Counter);
            writer.WriteSingle(Scalar);
            writer.WriteInt32(Bytes.Length);
            writer.WriteBytes(Bytes);
        }

        public void Load(IStateReader reader)
        {
            Cycle = reader.ReadUInt64();
            Counter = reader.ReadInt32();
            Scalar = reader.ReadSingle();
            int length = reader.ReadInt32();
            byte[] bytes = new byte[length];
            reader.ReadBytes(bytes);
            Bytes = bytes;
        }
    }

    private sealed class SyntheticM2Section : IStateSection
    {
        public const ushort SectionVersion = 1;

        private readonly SyntheticM2State _state;

        public SyntheticM2Section(SyntheticM2State state)
        {
            _state = state;
        }

        public uint Id => M2StateSectionIds.Machine;

        public ushort Version => SectionVersion;

        public void Save(IStateWriter writer)
        {
            _state.Save(writer);
        }

        public void Load(IStateReader reader)
        {
            _state.Load(reader);
        }
    }
}
