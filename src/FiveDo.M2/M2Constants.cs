namespace FiveDo.M2;

/// <summary>
/// Hardware constants for the 3DO M2 (Bulldog) platform.
/// </summary>
public static class M2Constants
{
    /// <summary>PowerPC 602 clock frequency in hertz.</summary>
    public const int CpuClockHz = 66_666_700;

    /// <summary>PowerPC bus clock frequency in hertz.</summary>
    public const int BusClockHz = CpuClockHz / 2;

    /// <summary>Audio sample rate in hertz shared by DSPP and CD-DA.</summary>
    public const int AudioSampleRateHz = 44_100;

    /// <summary>Physical base address of the 2 MB boot ROM.</summary>
    public const uint BootRomBaseAddress = 0x2000_0000;

    /// <summary>Physical base address of the 1 MB boot ROM mirror.</summary>
    public const uint BootRomMirrorBaseAddress = 0xFFF0_0000;

    /// <summary>Boot ROM size in bytes.</summary>
    public const uint BootRomSize = 0x0020_0000;

    /// <summary>Boot ROM mirror size in bytes.</summary>
    public const uint BootRomMirrorSize = 0x0010_0000;

    /// <summary>Physical base address of shared main RAM.</summary>
    public const uint MainRamBaseAddress = 0x4000_0000;

    /// <summary>Maximum shared main RAM size in bytes.</summary>
    public const uint MainRamMaxSize = 0x0100_0000;
}
