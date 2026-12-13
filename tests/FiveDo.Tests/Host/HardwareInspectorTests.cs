using System;
using FiveDo.Host;
using FiveDo.Machine;

namespace FiveDo.Tests.Host;

public sealed class HardwareInspectorTests
{
    [Fact]
    public void Capture_ReadsTheLiveMachineState()
    {
        var machine = new FiveDoMachine();
        machine.Cpu.WriteRegister(0, 0x12345678);
        machine.Cpu.WriteRegister(1, 0x9abcdef0);
        machine.Cpu.ProgramCounter = 0x03000010;
        machine.Cpu.Cpsr = 0x13;
        machine.Clio.Poke(0x08, 0x1a2);
        machine.Clio.Poke(0x0c, 0x2b3);
        machine.Clio.Poke(0x220, 0x1234);
        machine.Madam.Poke(0x130, 0x0102);
        machine.Dsp.ArmWriteSemaphore(0xabcd);

        HardwareInspectorSnapshot snapshot = HardwareInspectorSnapshot.Capture(machine);

        Assert.Equal(machine.FramesExecuted, snapshot.Frame);
        Assert.Equal(machine.Cpu.InstructionsExecuted, snapshot.Instructions);
        Assert.Equal(machine.Cpu.CyclesExecuted, snapshot.Cycles);
        Assert.Equal(0x12345678u, snapshot.Arm.Registers[0]);
        Assert.Equal(0x9abcdef0u, snapshot.Arm.Registers[1]);
        Assert.Equal(0x03000010u, snapshot.Arm.ProgramCounter);
        Assert.Equal(0x13u, snapshot.Arm.Cpsr);
        Assert.Equal("Supervisor", snapshot.Arm.Mode);
        Assert.Equal("-------", snapshot.Arm.Flags);
        Assert.Equal(machine.Clio.TimerDelay, snapshot.Clio.TimerDelay);
        Assert.Equal(machine.Clio.TimerValue, snapshot.Clio.TimerValue);
        Assert.Equal(0x1a2, snapshot.Clio.V0Line);
        Assert.Equal(0x2b3, snapshot.Clio.V1Line);
        Assert.Equal(machine.Madam.Fsm.ToString(), snapshot.Madam.Fsm);
        Assert.Equal(machine.Madam.ReadModulo, snapshot.Madam.ReadModulo);
        Assert.Equal(machine.Madam.WriteModulo, snapshot.Madam.WriteModulo);
        Assert.Equal((ushort)0x8, snapshot.Dsp.SemaphoreStatus);
        Assert.Equal((ushort)0xabcd, snapshot.Dsp.SemaphoreData);
        Assert.Equal(machine.Sport.Operations, snapshot.Sport.Operations);
        Assert.Equal(machine.Cdrom.Poll, snapshot.Cdrom.Poll);
        Assert.Equal("21", snapshot.Memory.Configuration);
        Assert.Equal(machine.Memory.Layout.DramSize, snapshot.Memory.DramSize);
        Assert.Equal(machine.Memory.Layout.VramBase, snapshot.Memory.VramBase);
        Assert.Equal(machine.Memory.Layout.MadamRedSysBits, snapshot.Memory.RedSysBits);
        Assert.Contains(snapshot.Memory.Ranges, range => string.Equals(range.Device, "MADAM", StringComparison.Ordinal));
        Assert.Contains(snapshot.Memory.Ranges, range => string.Equals(range.Device, "CLIO", StringComparison.Ordinal));
    }

    [Fact]
    public void Capture_IsDeterministicAtTheSameFrame()
    {
        var machine = new FiveDoMachine();
        machine.Cpu.WriteRegister(3, 0x01020304);

        var first = HardwareInspectorSnapshot.Capture(machine).ToJson();
        var second = HardwareInspectorSnapshot.Capture(machine).ToJson();

        Assert.Equal(first, second);
        Assert.Contains("\"frame\": 0", first, StringComparison.Ordinal);
        Assert.Contains("\"registers\"", first, StringComparison.Ordinal);
        Assert.Contains("\"memory\"", first, StringComparison.Ordinal);
        Assert.Contains("\"ranges\"", first, StringComparison.Ordinal);
    }

    [Fact]
    public void Json_RoundTripsWithoutLosingValues()
    {
        var machine = new FiveDoMachine();
        machine.Cpu.WriteRegister(7, 0xdeadbeef);
        machine.Cpu.Cpsr = 0x11;
        machine.Dsp.ArmWriteSemaphore(0x55aa);

        HardwareInspectorSnapshot snapshot = HardwareInspectorSnapshot.Capture(machine);
        var json = snapshot.ToJson();
        HardwareInspectorSnapshot reopened = HardwareInspectorSnapshot.FromJson(json);

        Assert.Equal(json, reopened.ToJson());
        Assert.Equal("FIQ", reopened.Arm.Mode);
        Assert.Equal(0xdeadbeefu, reopened.Arm.Registers[7]);
        Assert.Equal((ushort)0x55aa, reopened.Dsp.SemaphoreData);
    }

    [Fact]
    public void Text_FormatsEverySection()
    {
        var machine = new FiveDoMachine();
        machine.Cpu.WriteRegister(0, 0x12345678);

        var text = HardwareInspectorSnapshot.Capture(machine).ToText();

        Assert.Contains("[ARM60]", text, StringComparison.Ordinal);
        Assert.Contains("R0=0x12345678", text, StringComparison.Ordinal);
        Assert.Contains("CPSR=0x00000013", text, StringComparison.Ordinal);
        Assert.Contains("Mode=Supervisor", text, StringComparison.Ordinal);
        Assert.Contains("[CLIO]", text, StringComparison.Ordinal);
        Assert.Contains("[MADAM]", text, StringComparison.Ordinal);
        Assert.Contains("[SPORT]", text, StringComparison.Ordinal);
        Assert.Contains("[DSP]", text, StringComparison.Ordinal);
        Assert.Contains("[CD-ROM]", text, StringComparison.Ordinal);
        Assert.Contains("[Memory]", text, StringComparison.Ordinal);
        Assert.Contains("0x03300000-0x033FFFFF", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FromJson_RejectsEmptyInput()
    {
        Assert.Throws<ArgumentException>(() => HardwareInspectorSnapshot.FromJson(" "));
    }
}
