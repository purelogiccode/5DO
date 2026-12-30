using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2BoardConfigTests
{
    [Fact]
    public void BoardConfigs_MatchMameKonamiSetMatrixAndWireOptionalDevices()
    {
        (
            string SetName,
            M2BoardConfig Config,
            int RamMegabytes,
            M2RasterPreset Raster,
            bool VideoResolutionLow,
            byte DipSwitches,
            bool HasTimekeeper,
            bool HasYmz280b,
            M2InputProfile Profile,
            int GunXMax,
            int GunYMax)[] cases =
        [
            ("polystar", M2BoardConfig.CreatePolystar(), 8, M2RasterPreset.Ntsc, true, 0xFF, false, false, M2InputProfile.Polystar, 639, 239),
            ("totlvice", M2BoardConfig.CreateTotalVice(), 16, M2RasterPreset.Ntsc2, false, 0xFE, false, true, M2InputProfile.LightGun, 639, 239),
            ("btltryst", M2BoardConfig.CreateBattleTryst(), 16, M2RasterPreset.Ntsc, true, 0xFF, true, false, M2InputProfile.Polystar, 639, 239),
            ("heatof11", M2BoardConfig.CreateHeatOfEleven(), 16, M2RasterPreset.ArcRes, false, 0xFE, true, false, M2InputProfile.Polystar, 639, 239),
            ("evilngt", M2BoardConfig.CreateEvilNight(), 16, M2RasterPreset.Ntsc, false, 0xFF, true, true, M2InputProfile.LightGun, 639, 239),
            ("hellngt", M2BoardConfig.CreateHellNight(), 16, M2RasterPreset.ArcRes, false, 0xFF, true, true, M2InputProfile.LightGun, 511, 383),
        ];

        foreach (var item in cases)
        {
            M2BoardConfig config = item.Config;
            Assert.Equal(item.SetName, config.SetName);
            Assert.Equal(item.RamMegabytes / 2, config.RamBank1Megabytes);
            Assert.Equal(item.RamMegabytes / 2, config.RamBank2Megabytes);
            Assert.Equal(item.Raster, config.Raster);
            Assert.Equal(item.VideoResolutionLow, config.VideoResolutionLow);
            Assert.Equal(item.DipSwitches, config.DefaultDipSwitches);
            Assert.Equal(item.HasTimekeeper, config.HasTimekeeper);
            Assert.False(config.HasSplitterJr);
            Assert.False(config.HasMicroSlot);
            Assert.False(config.HasPcmcia);
            Assert.Equal(item.HasYmz280b, config.HasYmz280b);
            Assert.Equal(item.Profile, config.InputProfile);
            Assert.Equal(item.GunXMax, config.GunXMax);
            Assert.Equal(item.GunYMax, config.GunYMax);

            var machine = new M2Machine(config, new byte[0x200], ymz280bRom: new byte[4]);
            Assert.Equal(item.RamMegabytes * 1024 * 1024, machine.Ram.Size);
            Assert.Equal(item.Raster, machine.Timing.Preset);
            Assert.Equal(1, machine.Timing.FieldsPerFrame);
            Assert.Equal(item.VideoResolutionLow, machine.VideoResolutionLow);
            Assert.Equal(item.DipSwitches, machine.Input.DipSwitches);
            Assert.Equal(item.HasTimekeeper, machine.Timekeeper is not null);
            Assert.Null(machine.SplitterJr);
            Assert.Equal(item.HasYmz280b, machine.Ymz280B is not null);

            machine.Input = new M2InputState
            {
                Player1 = new M2PlayerInput { GunX = 320, GunY = 120, Trigger = true },
            };
            Assert.Equal(item.Profile == M2InputProfile.LightGun ? 0x4001 : 0, machine.Io0.PeekRegister(0));
            Assert.Equal(item.Profile == M2InputProfile.LightGun ? 0x7800 : 0, machine.Io0.PeekRegister(4));
        }
    }

    [Fact]
    public void HomeFz35sConfigMatchesHomeBiosConstants()
    {
        M2BoardConfig config = M2BoardConfig.CreateHomeFz35s();
        Assert.Equal("3do_m2", config.SetName);
        Assert.Equal(4, config.RamBank1Megabytes);
        Assert.Equal(4, config.RamBank2Megabytes);
        Assert.Equal(M2RasterPreset.HomeNtsc, config.Raster);
        Assert.False(config.VideoResolutionLow);
        Assert.False(config.HasTimekeeper);
        Assert.True(config.HasSplitterJr);
        Assert.True(config.HasMicroSlot);
        Assert.True(config.HasPcmcia);
        Assert.False(config.HasYmz280b);
        Assert.Equal(M2Cde.HomeSystemConfig, config.SystemConfig);
        Assert.Equal(0xFFFF_F7FBu, config.SystemConfig);
        Assert.Equal(M2Cde.CreateDallasUniqueId(1), config.UniqueIdRom);

        var machine = new M2Machine(config, new byte[0x200]);
        Assert.Equal(8 * 1024 * 1024, machine.Ram.Size);
        Assert.Equal(0xFFFF_F7FBu, machine.Cde.SystemConfig);
        Assert.Equal(M2Cde.CreateDallasUniqueId(1), machine.Cde.UniqueIdRom);
        Assert.NotNull(machine.SplitterJr);
        Assert.Equal(new byte[15], machine.SplitterJr!.BatteryImage.ToArray());
        Assert.True(machine.Timing.RefreshRateHz is > 59.939 and < 59.941);
        Assert.Equal(M2RasterPreset.HomeNtsc, machine.Timing.Preset);
        Assert.Equal(768, machine.Timing.Width);
        Assert.Equal(262, machine.Timing.Height);
        Assert.Equal(2, machine.Timing.FieldsPerFrame);
        Assert.Equal(new M2FrameCrop(112, 18, 640, 240),
            new M2FrameCrop(machine.Timing.VisibleX, machine.Timing.VisibleY, machine.Timing.VisibleWidth, machine.Timing.VisibleHeight));
    }

}
