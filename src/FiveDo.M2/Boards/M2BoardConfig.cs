namespace FiveDo.M2;

/// <summary>
/// Data-driven description of a Konami M2 / 3DO M2 board configuration.
/// </summary>
public sealed class M2BoardConfig
{
    /// <summary>Gets the MAME set name used for diagnostics.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public string SetName { get; init; } = "polystar";

    /// <summary>Gets the size of RAM bank 0 in megabytes.</summary>
    public int RamBank1Megabytes { get; init; } = 4;

    /// <summary>Gets the size of RAM bank 1 in megabytes.</summary>
    public int RamBank2Megabytes { get; init; } = 4;

    /// <summary>Gets the raster timing preset.</summary>
    public M2RasterPreset Raster { get; init; } = M2RasterPreset.Ntsc;

    /// <summary>Gets a value indicating whether the video-resolution DIP selects low resolution.</summary>
    public bool VideoResolutionLow { get; init; } = true;

    /// <summary>Gets the default DIP switch port byte returned by Konami I/O 1.</summary>
    public byte DefaultDipSwitches { get; init; } = 0xFF;

    /// <summary>Gets a value indicating whether an M48T58 timekeeper is present.</summary>
    public bool HasTimekeeper { get; init; }

    /// <summary>Gets a value indicating whether the home SplitterJr battery-backed RTC/NVRAM is present.</summary>
    public bool HasSplitterJr { get; init; }

    /// <summary>Gets a value indicating whether a YMZ280B sound ROM/device is present.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public bool HasYmz280b { get; init; }

    /// <summary>Gets the Konami I/O input port layout profile.</summary>
    public M2InputProfile InputProfile { get; init; } = M2InputProfile.Polystar;

    /// <summary>Gets the maximum light-gun X coordinate.</summary>
    public int GunXMax { get; init; } = 639;

    /// <summary>Gets the maximum light-gun Y coordinate.</summary>
    public int GunYMax { get; init; } = 239;

    /// <summary>Gets the CDE system configuration register value (arcade boards).</summary>
    public uint SystemConfig { get; init; } = M2Cde.ArcadeSystemConfig;

    /// <summary>Gets a value indicating whether the CDE has an internal LCCD drive attached.</summary>
    public bool HasLccd { get; init; }

    /// <summary>Gets a value indicating whether the home CDE MicroSlot controller is enabled.</summary>
    public bool HasMicroSlot { get; init; }

    /// <summary>Gets a value indicating whether the home CDE PCMCIA slot windows are enabled.</summary>
    public bool HasPcmcia { get; init; }

    /// <summary>Gets the optional Dallas/LoneStar unique-ID ROM attached to the CDE.</summary>
    public ulong? UniqueIdRom { get; init; }

    /// <summary>Creates the 3DO M2 home FZ-35S/FZ-21S board configuration.</summary>
    /// <returns>The home M2 configuration.</returns>
    public static M2BoardConfig CreateHomeFz35s()
    {
        return new M2BoardConfig
        {
            SetName = "3do_m2",
            RamBank1Megabytes = 4,
            RamBank2Megabytes = 4,
            Raster = M2RasterPreset.HomeNtsc,
            VideoResolutionLow = false,
            DefaultDipSwitches = 0xFF,
            HasTimekeeper = false,
            HasSplitterJr = true,
            HasYmz280b = false,
            InputProfile = M2InputProfile.Polystar,
            GunXMax = 639,
            GunYMax = 239,
            SystemConfig = M2Cde.HomeSystemConfig,
            HasLccd = true,
            HasMicroSlot = true,
            HasPcmcia = true,
            UniqueIdRom = M2Cde.CreateDallasUniqueId(1),
        };
    }

    /// <summary>Creates the Tobe! Polystars board configuration.</summary>
    /// <returns>The Polystars configuration.</returns>
    public static M2BoardConfig CreatePolystar()
    {
        return new M2BoardConfig
        {
            SetName = "polystar",
            RamBank1Megabytes = 4,
            RamBank2Megabytes = 4,
            Raster = M2RasterPreset.Ntsc,
            VideoResolutionLow = true,
            DefaultDipSwitches = 0xFF,
            HasTimekeeper = false,
            HasYmz280b = false,
            InputProfile = M2InputProfile.Polystar,
            GunXMax = 639,
            GunYMax = 239,
        };
    }

    /// <summary>Creates the Total Vice (ver EBA) board configuration.</summary>
    /// <returns>The Total Vice configuration.</returns>
    public static M2BoardConfig CreateTotalVice()
    {
        return new M2BoardConfig
        {
            SetName = "totlvice",
            RamBank1Megabytes = 8,
            RamBank2Megabytes = 8,
            Raster = M2RasterPreset.Ntsc2,
            VideoResolutionLow = false,
            DefaultDipSwitches = 0xFE,
            HasTimekeeper = false,
            HasYmz280b = true,
            InputProfile = M2InputProfile.LightGun,
            GunXMax = 639,
            GunYMax = 239,
        };
    }

    /// <summary>Creates the Battle Tryst (ver JAC) board configuration.</summary>
    /// <returns>The Battle Tryst configuration.</returns>
    public static M2BoardConfig CreateBattleTryst()
    {
        return new M2BoardConfig
        {
            SetName = "btltryst",
            RamBank1Megabytes = 8,
            RamBank2Megabytes = 8,
            Raster = M2RasterPreset.Ntsc,
            VideoResolutionLow = true,
            DefaultDipSwitches = 0xFF,
            HasTimekeeper = true,
            HasYmz280b = false,
            InputProfile = M2InputProfile.Polystar,
            GunXMax = 639,
            GunYMax = 239,
        };
    }

    /// <summary>Creates the Heat of Eleven '98 (ver EAA) board configuration.</summary>
    /// <returns>The Heat of Eleven '98 configuration.</returns>
    public static M2BoardConfig CreateHeatOfEleven()
    {
        return new M2BoardConfig
        {
            SetName = "heatof11",
            RamBank1Megabytes = 8,
            RamBank2Megabytes = 8,
            Raster = M2RasterPreset.ArcRes,
            VideoResolutionLow = false,
            DefaultDipSwitches = 0xFE,
            HasTimekeeper = true,
            HasYmz280b = false,
            InputProfile = M2InputProfile.Polystar,
            GunXMax = 639,
            GunYMax = 239,
        };
    }

    /// <summary>Creates the Evil Night (ver UBA) board configuration.</summary>
    /// <returns>The Evil Night configuration.</returns>
    public static M2BoardConfig CreateEvilNight()
    {
        return new M2BoardConfig
        {
            SetName = "evilngt",
            RamBank1Megabytes = 8,
            RamBank2Megabytes = 8,
            Raster = M2RasterPreset.Ntsc,
            VideoResolutionLow = false,
            DefaultDipSwitches = 0xFF,
            HasTimekeeper = true,
            HasYmz280b = true,
            InputProfile = M2InputProfile.LightGun,
            GunXMax = 639,
            GunYMax = 239,
        };
    }

    /// <summary>Creates the Hell Night (ver EAA) board configuration.</summary>
    /// <returns>The Hell Night configuration.</returns>
    public static M2BoardConfig CreateHellNight()
    {
        return new M2BoardConfig
        {
            SetName = "hellngt",
            RamBank1Megabytes = 8,
            RamBank2Megabytes = 8,
            Raster = M2RasterPreset.ArcRes,
            VideoResolutionLow = false,
            DefaultDipSwitches = 0xFF,
            HasTimekeeper = true,
            HasYmz280b = true,
            InputProfile = M2InputProfile.LightGun,
            GunXMax = 511,
            GunYMax = 383,
        };
    }
}
