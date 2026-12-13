using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using FiveDo.Core;
using FiveDo.Machine;

namespace FiveDo.Host;

/// <summary>One named hardware register in an inspector snapshot.</summary>
/// <param name="Name">Human-readable register name.</param>
/// <param name="Offset">Register offset within its device window.</param>
/// <param name="Value">Register value.</param>
public sealed record HardwareRegister(string Name, uint Offset, uint Value);

/// <summary>One CLIO timer-ledger row captured by the inspector.</summary>
/// <param name="Timer">Timer index.</param>
/// <param name="Executions">Timer decrements since the ledger was reset.</param>
/// <param name="Underflows">Counter wraps observed for this timer.</param>
/// <param name="Reloads">Underflows that reloaded from the reload register.</param>
/// <param name="Stops">Underflows that stopped the timer.</param>
/// <param name="Fiqs">FIQs raised by underflows.</param>
public sealed record HardwareTimerUsage(
    int Timer,
    long Executions,
    long Underflows,
    long Reloads,
    long Stops,
    long Fiqs);

/// <summary>One address-map row.</summary>
/// <param name="Range">Address range.</param>
/// <param name="Device">Device or region name.</param>
/// <param name="Notes">Decode notes.</param>
public sealed record HardwareMemoryRange(string Range, string Device, string Notes);

/// <summary>ARM60 register, mode, and execution state.</summary>
/// <param name="Registers">R0-R15.</param>
/// <param name="Cpsr">Current program status register.</param>
/// <param name="Spsr">SPSR for the current mode.</param>
/// <param name="Mode">Current processor mode name.</param>
/// <param name="Flags">Set CPSR flags as a compact string.</param>
/// <param name="ProgramCounter">R15 value.</param>
/// <param name="Instructions">Retired instruction count.</param>
/// <param name="Cycles">Consumed ARM cycles.</param>
/// <param name="FiqPending">Whether a FIQ is pending.</param>
/// <param name="SecondRom">Whether the second ROM bank is selected.</param>
/// <param name="DataAbortPending">Whether an unmapped access is pending.</param>
/// <param name="SwiHleEnabled">Whether SWI HLE is enabled.</param>
/// <param name="SwiInstructions">SWI instructions retired.</param>
/// <param name="SwiHleInstructions">SWIs handled by HLE.</param>
/// <param name="LastSwiComment">Last SWI comment code.</param>
public sealed record HardwareArmState(
    uint[] Registers,
    uint Cpsr,
    uint Spsr,
    string Mode,
    string Flags,
    uint ProgramCounter,
    long Instructions,
    long Cycles,
    bool FiqPending,
    bool SecondRom,
    bool DataAbortPending,
    bool SwiHleEnabled,
    long SwiInstructions,
    long SwiHleInstructions,
    uint LastSwiComment);

/// <summary>CLIO timer, interrupt, and register state.</summary>
/// <param name="ArmClock">Configured ARM clock.</param>
/// <param name="TimerDelay">Timer delay register.</param>
/// <param name="TimerValue">Current shared timer value.</param>
/// <param name="TimerCarry">Current timer carry.</param>
/// <param name="NeedFiq">Whether CLIO is requesting a FIQ.</param>
/// <param name="V0Line">V0 line register.</param>
/// <param name="V1Line">V1 line register.</param>
/// <param name="ActiveFiqReason1">Active FIQ reason register 1.</param>
/// <param name="ActiveFiqReason2">Active FIQ reason register 2.</param>
/// <param name="RandomState">CLIO PRNG state.</param>
/// <param name="Registers">Curated CLIO register values.</param>
/// <param name="Timers">Timer ledger rows.</param>
public sealed record HardwareClioState(
    int ArmClock,
    uint TimerDelay,
    int TimerValue,
    bool TimerCarry,
    bool NeedFiq,
    int V0Line,
    int V1Line,
    uint ActiveFiqReason1,
    uint ActiveFiqReason2,
    uint RandomState,
    IReadOnlyList<HardwareRegister> Registers,
    IReadOnlyList<HardwareTimerUsage> Timers);

/// <summary>MADAM CEL, DMA, and register state.</summary>
/// <param name="Fsm">CEL finite-state machine.</param>
/// <param name="Timing">CEL timing model.</param>
/// <param name="ArmClock">Configured ARM clock.</param>
/// <param name="CelDrawPending">Whether a CEL draw is pending.</param>
/// <param name="CelBusyCyclesRemaining">Remaining CEL busy cycles.</param>
/// <param name="CelBusyCyclesTotal">Total CEL busy cycles for the current list.</param>
/// <param name="ClutDmaEnabled">Whether CLUT DMA is enabled.</param>
/// <param name="VideoDmaEnabled">Whether video DMA is enabled.</param>
/// <param name="CelPixelsDrawn">Pixels drawn since reset.</param>
/// <param name="CelTexelsWalked">Texels walked since reset.</param>
/// <param name="CelCelsProcessed">CELs processed since reset.</param>
/// <param name="ReadModulo">Current read modulo.</param>
/// <param name="WriteModulo">Current write modulo.</param>
/// <param name="Plut">Palette lookup table.</param>
/// <param name="PbusQueue">Controller packet queue.</param>
/// <param name="Registers">Curated MADAM register values.</param>
public sealed record HardwareMadamState(
    string Fsm,
    string Timing,
    int ArmClock,
    bool CelDrawPending,
    ulong CelBusyCyclesRemaining,
    ulong CelBusyCyclesTotal,
    bool ClutDmaEnabled,
    bool VideoDmaEnabled,
    long CelPixelsDrawn,
    long CelTexelsWalked,
    int CelCelsProcessed,
    int ReadModulo,
    int WriteModulo,
    ushort[] Plut,
    byte[] PbusQueue,
    IReadOnlyList<HardwareRegister> Registers);

/// <summary>SPORT fill/copy engine state.</summary>
/// <param name="Color">Fill color.</param>
/// <param name="Source">Source page word index.</param>
/// <param name="Destination">Destination page word index.</param>
/// <param name="Operations">Fill and copy operations since reset.</param>
/// <param name="HighResolutionMirrorOperations">Operations mirrored into extra VRAM planes.</param>
public sealed record HardwareSportState(
    uint Color,
    uint Source,
    uint Destination,
    long Operations,
    long HighResolutionMirrorOperations);

/// <summary>DSP execution, semaphore, and memory state.</summary>
/// <param name="Running">Whether the DSP is running.</param>
/// <param name="ProgramCounter">DSP program counter.</param>
/// <param name="SemaphoreStatus">Semaphore status latch.</param>
/// <param name="SemaphoreData">Semaphore data latch.</param>
/// <param name="PeriodReload">Audio period reload.</param>
/// <param name="AudioCounter">Audio counter.</param>
/// <param name="InstructionsExecuted">DSP instructions retired.</param>
/// <param name="LoopCalls">Host sample loops.</param>
/// <param name="RunningLoops">Loops that executed instructions.</param>
/// <param name="SleepingLoops">Loops that observed a sleeping DSP.</param>
/// <param name="MaxInstructionsPerLoop">Largest instruction count in one loop.</param>
/// <param name="AverageInstructionsPerLoop">Mean instructions per running loop.</param>
/// <param name="TraceEnabled">Whether DSP tracing is enabled.</param>
/// <param name="TraceCount">Recorded trace entries.</param>
/// <param name="Seed">PRNG seed.</param>
/// <param name="DataMemoryHash">FNV-1a hash of DSP data memory.</param>
/// <param name="InstructionMemoryHash">FNV-1a hash of DSP instruction memory.</param>
public sealed record HardwareDspState(
    bool Running,
    uint ProgramCounter,
    ushort SemaphoreStatus,
    ushort SemaphoreData,
    short PeriodReload,
    short AudioCounter,
    long InstructionsExecuted,
    long LoopCalls,
    long RunningLoops,
    long SleepingLoops,
    long MaxInstructionsPerLoop,
    double AverageInstructionsPerLoop,
    bool TraceEnabled,
    int TraceCount,
    uint Seed,
    uint DataMemoryHash,
    uint InstructionMemoryHash);

/// <summary>CD-ROM device state.</summary>
/// <param name="TrayOpen">Whether the tray is open.</param>
/// <param name="DiscPresent">Whether a disc is present.</param>
/// <param name="DiscSectorCount">Sector count of the inserted disc, or 0.</param>
/// <param name="IsAudioPlaying">Whether CD audio is playing.</param>
/// <param name="AudioPositionLba">Current CD audio LBA.</param>
/// <param name="ReadSectorSize">Current read sector size.</param>
/// <param name="Poll">Current poll byte.</param>
/// <param name="DriveStatus">Current drive-status byte.</param>
/// <param name="Command">Last command bytes.</param>
/// <param name="Status">Last status bytes.</param>
/// <param name="Cycles">CD device cycle counter.</param>
/// <param name="NextReadyCycle">Next ready cycle.</param>
/// <param name="LastReadFrame">Last frame that read a sector.</param>
/// <param name="DiscReadErrorCount">Sector read errors since reset.</param>
/// <param name="LastDiscReadErrorSector">Last failing sector, or -1.</param>
public sealed record HardwareCdromState(
    bool TrayOpen,
    bool DiscPresent,
    int DiscSectorCount,
    bool IsAudioPlaying,
    int AudioPositionLba,
    int ReadSectorSize,
    byte Poll,
    byte DriveStatus,
    byte[] Command,
    byte[] Status,
    ulong Cycles,
    ulong NextReadyCycle,
    long LastReadFrame,
    int DiscReadErrorCount,
    int LastDiscReadErrorSector);

/// <summary>Memory geometry, MADAM RED SYSBITS, and the address map.</summary>
/// <param name="Configuration">Memory configuration code.</param>
/// <param name="Description">Human-readable DRAM/VRAM sizes.</param>
/// <param name="DramSize">DRAM size in bytes.</param>
/// <param name="VramSize">VRAM size in bytes.</param>
/// <param name="VramBase">VRAM byte offset in the RAM backing array.</param>
/// <param name="RamSize">CPU-visible RAM/VRAM size in bytes.</param>
/// <param name="RedSysBits">MADAM RED SYSBITS value.</param>
/// <param name="HighResolutionVramReads">High-resolution VRAM read counters.</param>
/// <param name="Ranges">Address-map rows.</param>
public sealed record HardwareMemoryState(
    string Configuration,
    string Description,
    int DramSize,
    int VramSize,
    int VramBase,
    int RamSize,
    uint RedSysBits,
    long HighResolutionVramReads,
    IReadOnlyList<HardwareMemoryRange> Ranges);

/// <summary>
/// A deterministic read-only snapshot of ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and memory
/// state for the live hardware inspector and diagnostics bundles.
/// </summary>
/// <remarks>
/// <para>
/// Capture runs on the emulation thread (or while the core is paused) and never mutates the
/// machine. It deliberately avoids registers with read side effects, such as the CLIO random
/// and DSP FIFO windows. The snapshot contains no paths, user names, or timestamps, so two
/// captures at the same frame serialize identically and can be attached to a diagnostics
/// bundle.
/// </para>
/// <para>
/// This is an inspection surface, not a debugger: it adds no breakpoints and no writes.
/// </para>
/// </remarks>
/// <param name="Frame">Emulated frame.</param>
/// <param name="Instructions">Retired ARM instruction count.</param>
/// <param name="Cycles">Consumed ARM cycle count.</param>
/// <param name="Arm">ARM60 state.</param>
/// <param name="Clio">CLIO state.</param>
/// <param name="Madam">MADAM state.</param>
/// <param name="Sport">SPORT state.</param>
/// <param name="Dsp">DSP state.</param>
/// <param name="Cdrom">CD-ROM state.</param>
/// <param name="Memory">Memory geometry and address map.</param>
public sealed record HardwareInspectorSnapshot(
    long Frame,
    long Instructions,
    long Cycles,
    HardwareArmState Arm,
    HardwareClioState Clio,
    HardwareMadamState Madam,
    HardwareSportState Sport,
    HardwareDspState Dsp,
    HardwareCdromState Cdrom,
    HardwareMemoryState Memory)
{
    /// <summary>Captures the live machine state.</summary>
    /// <param name="machine">Machine to inspect.</param>
    /// <returns>An immutable snapshot.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="machine"/> is null.</exception>
    public static HardwareInspectorSnapshot Capture(FiveDoMachine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        return new HardwareInspectorSnapshot(
            machine.FramesExecuted,
            machine.Cpu.InstructionsExecuted,
            machine.Cpu.CyclesExecuted,
            CaptureArm(machine),
            CaptureClio(machine),
            CaptureMadam(machine),
            CaptureSport(machine),
            CaptureDsp(machine),
            CaptureCdrom(machine),
            CaptureMemory(machine));
    }

    /// <summary>Serializes the snapshot as indented camel-case JSON.</summary>
    /// <returns>The JSON document.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, HardwareInspectorJsonContext.Default.HardwareInspectorSnapshot);
    }

    /// <summary>Deserializes a snapshot written by <see cref="ToJson"/>.</summary>
    /// <param name="json">JSON document.</param>
    /// <returns>The reopened snapshot.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="json"/> is empty.</exception>
    /// <exception cref="JsonException">Thrown when the document is malformed.</exception>
    public static HardwareInspectorSnapshot FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize(json, HardwareInspectorJsonContext.Default.HardwareInspectorSnapshot)
            ?? throw new JsonException("The hardware snapshot is empty.");
    }

    /// <summary>Formats the complete snapshot as a sectioned text report.</summary>
    /// <returns>The text report.</returns>
    public string ToText()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture, $"frame={Frame} instructions={Instructions} cycles={Cycles}");
        builder.AppendLine("[ARM60]");
        builder.AppendLine(HardwareInspectorText.Arm(Arm));
        builder.AppendLine("[CLIO]");
        builder.AppendLine(HardwareInspectorText.Clio(Clio));
        builder.AppendLine("[MADAM]");
        builder.AppendLine(HardwareInspectorText.Madam(Madam));
        builder.AppendLine("[SPORT]");
        builder.AppendLine(HardwareInspectorText.Sport(Sport));
        builder.AppendLine("[DSP]");
        builder.AppendLine(HardwareInspectorText.Dsp(Dsp));
        builder.AppendLine("[CD-ROM]");
        builder.AppendLine(HardwareInspectorText.Cdrom(Cdrom));
        builder.AppendLine("[Memory]");
        builder.Append(HardwareInspectorText.Memory(Memory));
        return builder.ToString();
    }

    private static HardwareArmState CaptureArm(FiveDoMachine machine)
    {
        var registers = new uint[16];
        for (var index = 0; index < registers.Length; index++)
        {
            registers[index] = machine.Cpu.State[index];
        }

        uint cpsr = machine.Cpu.Cpsr;
        return new HardwareArmState(
            registers,
            cpsr,
            machine.Cpu.State.ReadSpsr(CurrentSpsrIndex(cpsr)),
            FormatArmMode(cpsr),
            FormatArmFlags(cpsr),
            machine.Cpu.ProgramCounter,
            machine.Cpu.InstructionsExecuted,
            machine.Cpu.CyclesExecuted,
            machine.Cpu.FiqPending,
            machine.Cpu.SecondRom,
            machine.Cpu.DataAbortPending,
            machine.Cpu.SwiHleEnabled,
            machine.Cpu.SwiInstructions,
            machine.Cpu.SwiHleInstructions,
            machine.Cpu.LastSwiComment);
    }

    private static HardwareClioState CaptureClio(FiveDoMachine machine)
    {
        uint[] offsets = [0x000, 0x008, 0x00c, 0x028, 0x02c, 0x034, 0x040, 0x048,
            0x060, 0x068, 0x120, 0x200, 0x204, 0x208, 0x20c, 0x220, 0x304, 0x308,
            0x410, 0x414];
        var registers = new List<HardwareRegister>(offsets.Length);
        foreach (var offset in offsets)
        {
            registers.Add(new HardwareRegister(ClioRegisterName(offset), offset, machine.Clio.Peek(offset)));
        }

        var timers = machine.Clio.GetTimerUsage()
            .Select(timer => new HardwareTimerUsage(
                timer.Timer,
                timer.Executions,
                timer.Underflows,
                timer.Reloads,
                timer.Stops,
                timer.Fiqs))
            .ToArray();
        return new HardwareClioState(
            machine.Clio.ArmClock,
            machine.Clio.TimerDelay,
            machine.Clio.TimerValue,
            machine.Clio.TimerCarry,
            machine.Clio.NeedFiq,
            machine.Clio.V0Line,
            machine.Clio.V1Line,
            machine.Clio.ActiveFiqReason1,
            machine.Clio.ActiveFiqReason2,
            machine.Clio.RandomState,
            registers,
            timers);
    }

    private static HardwareMadamState CaptureMadam(FiveDoMachine machine)
    {
        uint[] offsets = [0x000, 0x004, 0x008, 0x028, 0x100, 0x104, 0x108, 0x10c,
            0x130, 0x570, 0x574, 0x578, 0x580, 0x584, 0x588, 0x58c, 0x590, 0x594,
            0x598, 0x59c, 0x5a4, 0x660, 0x664, 0x668, 0x66c, 0x7fc];
        var registers = new List<HardwareRegister>(offsets.Length);
        foreach (var offset in offsets)
        {
            registers.Add(new HardwareRegister(MadamRegisterName(offset), offset, machine.Madam.Peek(offset)));
        }

        return new HardwareMadamState(
            machine.Madam.Fsm.ToString(),
            machine.Madam.CelTiming.ToString(),
            machine.Madam.ArmClock,
            machine.Madam.CelDrawPending,
            machine.Madam.CelBusyCyclesRemaining,
            machine.Madam.CelBusyCyclesTotal,
            machine.Madam.ClutDmaEnabled,
            machine.Madam.VideoDmaEnabled,
            machine.Madam.CelPixelsDrawn,
            machine.Madam.CelTexelsWalked,
            machine.Madam.CelCelsProcessed,
            machine.Madam.ReadModulo,
            machine.Madam.WriteModulo,
            machine.Madam.Plut.ToArray(),
            machine.Madam.PbusQueue.ToArray(),
            registers);
    }

    private static HardwareSportState CaptureSport(FiveDoMachine machine)
    {
        return new HardwareSportState(
            machine.Sport.Color,
            machine.Sport.Source,
            machine.Sport.Destination,
            machine.Sport.Operations,
            machine.Sport.HighResolutionMirrorOperations);
    }

    private static HardwareDspState CaptureDsp(FiveDoMachine machine)
    {
        var data = new ushort[2048];
        var instructions = new ushort[1024];
        machine.Dsp.CopyDataMemory(data);
        machine.Dsp.CopyInstructionMemory(instructions);
        return new HardwareDspState(
            machine.Dsp.IsRunning,
            machine.Dsp.ProgramCounter,
            machine.Dsp.SemaphoreStatus,
            machine.Dsp.SemaphoreData,
            machine.Dsp.PeriodReload,
            machine.Dsp.AudioCounter,
            machine.Dsp.InstructionsExecuted,
            machine.Dsp.LoopCalls,
            machine.Dsp.RunningLoops,
            machine.Dsp.SleepingLoops,
            machine.Dsp.MaxInstructionsPerLoop,
            machine.Dsp.AverageInstructionsPerLoop,
            machine.Dsp.DspTraceEnabled,
            machine.Dsp.DspTrace.Count,
            machine.Dsp.Seed,
            HashWords(data),
            HashWords(instructions));
    }

    private static HardwareCdromState CaptureCdrom(FiveDoMachine machine)
    {
        return new HardwareCdromState(
            machine.Cdrom.TrayOpen,
            machine.Cdrom.DiscPresent,
            machine.Cdrom.Disc?.SectorCount ?? 0,
            machine.Cdrom.IsAudioPlaying,
            machine.Cdrom.AudioPositionLba,
            machine.Cdrom.ReadSectorSize,
            machine.Cdrom.Poll,
            machine.Cdrom.DriveStatus,
            machine.Cdrom.CommandBytes.ToArray(),
            machine.Cdrom.StatusBytes.ToArray(),
            machine.Cdrom.Cycles,
            machine.Cdrom.NextReadyCycle,
            machine.Cdrom.LastReadFrame,
            machine.Cdrom.DiscReadErrorCount,
            machine.Cdrom.LastDiscReadErrorSector);
    }

    private static HardwareMemoryState CaptureMemory(FiveDoMachine machine)
    {
        MemoryLayout layout = machine.Memory.Layout;
        var ranges = new HardwareMemoryRange[]
        {
            new(
                $"0x00000000-0x{(layout.DramSize - 1):X8}",
                "DRAM",
                $"{layout.DramMegabytes} MB, word-swapped byte lanes"),
            new(
                $"0x{layout.VramBase:X8}-0x{(layout.VramBase + layout.VramSize - 1):X8}",
                "VRAM",
                $"{layout.VramMegabytes} MB, CPU-visible"),
            new("0x03000000-0x030FFFFF", "ROM bank 0/1", "CLIO 0x84 selects the bank"),
            new("0x03100000-0x0313FFFF", "Reserved", "Reads return 0xBADACCE5"),
            new("0x03140000-0x0317FFFF", "NVRAM", "32 KB backed, one byte per word"),
            new("0x03180000-0x031FFFFF", "Diag port", "Word accesses only"),
            new("0x03200000-0x032FFFFF", "SPORT", "VRAM fill and copy engine"),
            new("0x03300000-0x033FFFFF", "MADAM", "2048+64 registers, CEL, VDLP"),
            new("0x03400000-0x034FFFFF", "CLIO", "Registers, timers, FIFOs, XBUS, DSP"),
        };
        return new HardwareMemoryState(
            MemoryLayout.FormatCode(layout.Configuration),
            MemoryLayout.FormatDescription(layout.Configuration),
            layout.DramSize,
            layout.VramSize,
            layout.VramBase,
            layout.RamSize,
            layout.MadamRedSysBits,
            machine.Memory.HighResolutionVramReads,
            ranges);
    }

    private static int CurrentSpsrIndex(uint cpsr)
    {
        return (cpsr & 0x1f) switch
        {
            0x11 => 1,
            0x12 => 2,
            0x13 => 3,
            0x17 => 4,
            0x1b => 5,
            _ => 0,
        };
    }

    private static string FormatArmMode(uint cpsr)
    {
        return (cpsr & 0x1f) switch
        {
            0x10 => "User",
            0x11 => "FIQ",
            0x12 => "IRQ",
            0x13 => "Supervisor",
            0x17 => "Abort",
            0x1b => "Undefined",
            0x1f => "System",
            var mode => $"0x{mode:X2}",
        };
    }

    private static string FormatArmFlags(uint cpsr)
    {
        Span<char> flags = stackalloc char[7];
        flags[0] = (cpsr & (1u << 31)) != 0 ? 'N' : '-';
        flags[1] = (cpsr & (1u << 30)) != 0 ? 'Z' : '-';
        flags[2] = (cpsr & (1u << 29)) != 0 ? 'C' : '-';
        flags[3] = (cpsr & (1u << 28)) != 0 ? 'V' : '-';
        flags[4] = (cpsr & (1u << 7)) != 0 ? 'I' : '-';
        flags[5] = (cpsr & (1u << 6)) != 0 ? 'F' : '-';
        flags[6] = (cpsr & (1u << 5)) != 0 ? 'T' : '-';
        return new string(flags);
    }

    private static string ClioRegisterName(uint offset)
    {
        return offset switch
        {
            0x000 => "ID",
            0x008 => "V0 line",
            0x00c => "V1 line",
            0x028 => "CSTAT",
            0x02c => "CSTAT mask",
            0x034 => "FIQ control",
            0x040 => "FIQ reason 1",
            0x048 => "FIQ reason 1 status",
            0x060 => "FIQ reason 2",
            0x068 => "FIQ reason 2 status",
            0x120 => "Timer value",
            0x200 => "Timer 0 control",
            0x204 => "Timer 0 value",
            0x208 => "Timer 1 control",
            0x20c => "Timer 1 value",
            0x220 => "Timer delay",
            0x304 => "DSP control",
            0x308 => "DSP status",
            0x410 => "DIPIR",
            0x414 => "DIPIR reset",
            _ => $"CLIO 0x{offset:X3}",
        };
    }

    private static string MadamRegisterName(uint offset)
    {
        return offset switch
        {
            0x000 => "KPRINT / command",
            0x004 => "REV / RED SYSBITS",
            0x008 => "MCTL",
            0x028 => "CEL status",
            0x100 => "CEL start",
            0x104 => "CEL stop",
            0x108 => "CEL continue",
            0x10c => "CEL pause",
            0x130 => "CEL register modulo",
            0x570 => "DMA address",
            0x574 => "DMA length",
            0x578 => "DMA current",
            0x580 => "VDL control",
            0x584 => "VDL 0x584",
            0x588 => "VDL 0x588",
            0x58c => "VDL 0x58c",
            0x590 => "VDL 0x590",
            0x594 => "VDL 0x594",
            0x598 => "VDL 0x598",
            0x59c => "VDL 0x59c",
            0x5a4 => "CEL status 2",
            0x660 => "Matrix result 0",
            0x664 => "Matrix result 1",
            0x668 => "Matrix result 2",
            0x66c => "Matrix result 3",
            0x7fc => "Matrix command",
            _ => $"MADAM 0x{offset:X3}",
        };
    }

    private static uint HashWords(ReadOnlySpan<ushort> words)
    {
        var hash = 2166136261u;
        foreach (var word in words)
        {
            hash = unchecked((hash ^ (byte)word) * 16777619u);
            hash = unchecked((hash ^ (byte)(word >> 8)) * 16777619u);
        }

        return hash;
    }
}

/// <summary>Formats hardware snapshot sections for the inspector and text reports.</summary>
public static class HardwareInspectorText
{
    /// <summary>Formats ARM60 state.</summary>
    /// <param name="arm">ARM state.</param>
    /// <returns>A text section.</returns>
    public static string Arm(HardwareArmState arm)
    {
        ArgumentNullException.ThrowIfNull(arm);
        var builder = new StringBuilder();
        for (var index = 0; index < arm.Registers.Length; index++)
        {
            if (index > 0 && index % 4 == 0)
            {
                builder.AppendLine();
            }

            builder.Append(CultureInfo.InvariantCulture, $"R{index}=0x{arm.Registers[index]:X8} ");
        }

        builder.AppendLine();
        builder.AppendLine(CultureInfo.InvariantCulture, $"PC=0x{arm.ProgramCounter:X8}  CPSR=0x{arm.Cpsr:X8}  SPSR=0x{arm.Spsr:X8}");
        builder.AppendLine(CultureInfo.InvariantCulture, $"Mode={arm.Mode}  Flags={arm.Flags}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Instructions={arm.Instructions}  Cycles={arm.Cycles}  FIQ pending={arm.FiqPending}  Second ROM={arm.SecondRom}  Data abort={arm.DataAbortPending}");
        builder.Append(CultureInfo.InvariantCulture,
            $"SWI HLE={arm.SwiHleEnabled}  SWI={arm.SwiInstructions}  HLE={arm.SwiHleInstructions}  Last SWI comment=0x{arm.LastSwiComment:X8}");
        return builder.ToString();
    }

    /// <summary>Formats CLIO state.</summary>
    /// <param name="clio">CLIO state.</param>
    /// <returns>A text section.</returns>
    public static string Clio(HardwareClioState clio)
    {
        ArgumentNullException.ThrowIfNull(clio);
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"ARM clock={clio.ArmClock}  Timer value={clio.TimerValue}  Timer carry={clio.TimerCarry}  Timer delay=0x{clio.TimerDelay:X8}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"FIQ needed={clio.NeedFiq}  Reason 1=0x{clio.ActiveFiqReason1:X8}  Reason 2=0x{clio.ActiveFiqReason2:X8}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"V0 line={clio.V0Line}  V1 line={clio.V1Line}  PRNG=0x{clio.RandomState:X8}");
        AppendRegisters(builder, clio.Registers);
        if (clio.Timers.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("Timer ledger:");
            foreach (HardwareTimerUsage timer in clio.Timers)
            {
                builder.AppendLine(CultureInfo.InvariantCulture,
                    $"  {timer.Timer,2}: exec={timer.Executions} under={timer.Underflows} reload={timer.Reloads} stop={timer.Stops} fiq={timer.Fiqs}");
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>Formats MADAM state.</summary>
    /// <param name="madam">MADAM state.</param>
    /// <returns>A text section.</returns>
    public static string Madam(HardwareMadamState madam)
    {
        ArgumentNullException.ThrowIfNull(madam);
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"FSM={madam.Fsm}  Timing={madam.Timing}  ARM clock={madam.ArmClock}  Draw pending={madam.CelDrawPending}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"CEL busy={madam.CelBusyCyclesRemaining}/{madam.CelBusyCyclesTotal} cycles  Pixels={madam.CelPixelsDrawn}  Texels={madam.CelTexelsWalked}  CELs={madam.CelCelsProcessed}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"CLUT DMA={madam.ClutDmaEnabled}  Video DMA={madam.VideoDmaEnabled}  Read modulo={madam.ReadModulo}  Write modulo={madam.WriteModulo}");
        builder.Append(CultureInfo.InvariantCulture, $"PLUT: {string.Join(' ', madam.Plut.Select(value => value.ToString("X4", CultureInfo.InvariantCulture)))}");
        builder.AppendLine();
        builder.Append(CultureInfo.InvariantCulture, $"PBUS: {string.Join(' ', madam.PbusQueue.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)))}");
        builder.AppendLine();
        AppendRegisters(builder, madam.Registers);
        return builder.ToString().TrimEnd();
    }

    /// <summary>Formats SPORT state.</summary>
    /// <param name="sport">SPORT state.</param>
    /// <returns>A text section.</returns>
    public static string Sport(HardwareSportState sport)
    {
        ArgumentNullException.ThrowIfNull(sport);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"Color=0x{sport.Color:X8}  Source=0x{sport.Source:X8}  Destination=0x{sport.Destination:X8}{Environment.NewLine}"
            + $"Operations={sport.Operations}  High-resolution mirrors={sport.HighResolutionMirrorOperations}");
    }

    /// <summary>Formats DSP state.</summary>
    /// <param name="dsp">DSP state.</param>
    /// <returns>A text section.</returns>
    public static string Dsp(HardwareDspState dsp)
    {
        ArgumentNullException.ThrowIfNull(dsp);
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Running={dsp.Running}  PC=0x{dsp.ProgramCounter:X4}  Semaphore=0x{dsp.SemaphoreStatus:X4}:0x{dsp.SemaphoreData:X4}  Seed=0x{dsp.Seed:X8}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Period reload={dsp.PeriodReload}  Audio counter={dsp.AudioCounter}  Instructions={dsp.InstructionsExecuted}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Loops={dsp.LoopCalls}  Running={dsp.RunningLoops}  Sleeping={dsp.SleepingLoops}  Max/loop={dsp.MaxInstructionsPerLoop}  Avg/loop={dsp.AverageInstructionsPerLoop:F2}");
        builder.Append(CultureInfo.InvariantCulture,
            $"Trace={dsp.TraceEnabled} ({dsp.TraceCount})  Data memory hash=0x{dsp.DataMemoryHash:X8}  Instruction memory hash=0x{dsp.InstructionMemoryHash:X8}");
        return builder.ToString();
    }

    /// <summary>Formats CD-ROM state.</summary>
    /// <param name="cdrom">CD-ROM state.</param>
    /// <returns>A text section.</returns>
    public static string Cdrom(HardwareCdromState cdrom)
    {
        ArgumentNullException.ThrowIfNull(cdrom);
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Tray open={cdrom.TrayOpen}  Disc present={cdrom.DiscPresent}  Sectors={cdrom.DiscSectorCount}  Audio playing={cdrom.IsAudioPlaying}  Audio LBA={cdrom.AudioPositionLba}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Poll=0x{cdrom.Poll:X2}  Drive=0x{cdrom.DriveStatus:X2}  Read sector={cdrom.ReadSectorSize}  Cycles={cdrom.Cycles}  Next ready={cdrom.NextReadyCycle}  Last read frame={cdrom.LastReadFrame}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Read errors={cdrom.DiscReadErrorCount}  Last error sector={cdrom.LastDiscReadErrorSector}");
        builder.Append(CultureInfo.InvariantCulture, $"Command: {FormatBytes(cdrom.Command)}");
        builder.AppendLine();
        builder.Append(CultureInfo.InvariantCulture, $"Status:  {FormatBytes(cdrom.Status)}");
        return builder.ToString();
    }

    /// <summary>Formats memory geometry and the address map.</summary>
    /// <param name="memory">Memory state.</param>
    /// <returns>A text section.</returns>
    public static string Memory(HardwareMemoryState memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"Configuration={memory.Configuration}  {memory.Description}  DRAM={memory.DramSize}  VRAM={memory.VramSize}  VRAM base=0x{memory.VramBase:X8}  RAM={memory.RamSize}");
        builder.AppendLine(CultureInfo.InvariantCulture,
            $"RED SYSBITS=0x{memory.RedSysBits:X8}  High-resolution VRAM reads={memory.HighResolutionVramReads}");
        foreach (HardwareMemoryRange range in memory.Ranges)
        {
            builder.AppendLine(CultureInfo.InvariantCulture,
                $"  {range.Range}  {range.Device,-20}  {range.Notes}");
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendRegisters(StringBuilder builder, IReadOnlyList<HardwareRegister> registers)
    {
        foreach (HardwareRegister register in registers)
        {
            builder.AppendLine(CultureInfo.InvariantCulture,
                $"  {register.Offset:X3}  {register.Name,-24} 0x{register.Value:X8}");
        }
    }

    private static string FormatBytes(ReadOnlySpan<byte> bytes)
    {
        return string.Join(' ', bytes.ToArray().Select(value => value.ToString("X2", CultureInfo.InvariantCulture)));
    }
}
