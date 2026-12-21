namespace FiveDo.M2;

/// <summary>
/// Stable save-state section identifiers for the M2 core.
/// </summary>
/// <remarks>
/// Values are persisted in state files. They start at <c>0x200</c> so they never
/// collide with the 3DO <see cref="FiveDo.Core.StateSectionIds"/> values. Never
/// renumber an existing identifier.
/// </remarks>
public static class M2StateSectionIds
{
    /// <summary>Machine-level state.</summary>
    public const uint Machine = 0x200;

    /// <summary>Primary PowerPC 602 state.</summary>
    public const uint Cpu1 = 0x201;

    /// <summary>Secondary PowerPC 602 state.</summary>
    public const uint Cpu2 = 0x202;

    /// <summary>BDA memory controller, interrupts, and board glue.</summary>
    public const uint Bda = 0x203;

    /// <summary>VDU registers and frame state.</summary>
    public const uint Vdu = 0x204;

    /// <summary>Triangle Engine registers, TRAM, and PIP state.</summary>
    public const uint TriangleEngine = 0x205;

    /// <summary>DSPP Bulldog state.</summary>
    public const uint Dspp = 0x206;

    /// <summary>CDE and ATA/ATAPI drive state.</summary>
    public const uint Cde = 0x207;

    /// <summary>MPEG unit state.</summary>
    public const uint Mpeg = 0x208;

    /// <summary>Audio mixer and YMZ280B state.</summary>
    public const uint Audio = 0x209;

    /// <summary>EEPROM and timekeeper state.</summary>
    public const uint Nvram = 0x20A;

    /// <summary>Input latch and DIP switch state.</summary>
    public const uint Input = 0x20B;

    /// <summary>Deterministic scheduler state.</summary>
    public const uint Scheduler = 0x20C;

    /// <summary>Shared main RAM and boot ROM state.</summary>
    public const uint Memory = 0x20D;

    /// <summary>Returns a human-readable name for an M2 section identifier.</summary>
    /// <param name="id">Section identifier.</param>
    /// <returns>The stable name, or <c>Unknown</c> for an unrecognized identifier.</returns>
    public static string GetName(uint id) => id switch
    {
        Machine => "M2 Machine",
        Cpu1 => "M2 CPU 1",
        Cpu2 => "M2 CPU 2",
        Bda => "M2 BDA",
        Vdu => "M2 VDU",
        TriangleEngine => "M2 Triangle Engine",
        Dspp => "M2 DSPP",
        Cde => "M2 CDE",
        Mpeg => "M2 MPEG",
        Audio => "M2 Audio",
        Nvram => "M2 NVRAM",
        Input => "M2 Input",
        Scheduler => "M2 Scheduler",
        Memory => "M2 Memory",
        _ => "Unknown",
    };
}
