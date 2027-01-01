using System;
using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2MachineRegressionTests
{
    [Fact]
    public void Reset_RestartsDacAndYmzTimelinesFromTheResetOrigin()
    {
        var config = new M2BoardConfig { HasYmz280b = true };
        byte[] ymzRom = new byte[0x100];
        for (int i = 0; i < ymzRom.Length; i++)
        {
            ymzRom[i] = (byte)((i * 37) + 11);
        }

        var machine = new M2Machine(config, new byte[0x200], default, default, null, ymzRom);
        ulong advanceTo = M2Timing.FromMilliseconds(105);
        machine.Scheduler.AdvanceTo(advanceTo);
        machine.Scheduler.Advance(M2Timing.FromMilliseconds(5));
        ulong resetTime = machine.Scheduler.Time;
        var sink = new TimedAudioSink(machine);
        machine.AudioSink = sink;

        machine.Reset();

        Assert.Equal(resetTime, machine.Scheduler.Time);
        machine.Scheduler.AdvanceTo(checked(resetTime + M2Machine.InitialDacDelayTicks() - 1));
        Assert.Empty(sink.Times);

        machine.Scheduler.AdvanceTo(checked(resetTime + M2Machine.InitialDacDelayTicks()));
        Assert.Single(sink.Times);
        Assert.Equal(resetTime + M2Machine.InitialDacDelayTicks(), sink.Times[0]);

        WriteYmzRegister(machine, 0xFF, 0xD0);
        WriteYmzRegister(machine, 0x02, 0xFF);
        WriteYmzRegister(machine, 0x03, 0x08);
        WriteYmzRegister(machine, 0x00, 0xFF);
        WriteYmzRegister(machine, 0x01, 0xE1);
        machine.Scheduler.AdvanceTo(checked(resetTime + M2Timing.FromMilliseconds(100)));

        Assert.True(sink.Times.Count > 1);
        for (int i = 1; i < sink.Times.Count; i++)
        {
            Assert.True(sink.Times[i] > sink.Times[i - 1]);
            Assert.InRange(sink.Times[i] - sink.Times[i - 1], 1400ul, 1600ul);
        }

        Assert.NotEmpty(sink.Samples);
    }

    [Fact]
    public void StateRoundTripsPodInputsAndRejectsCorruptStateAtomically()
    {
        M2BoardConfig config = M2BoardConfig.CreatePolystar();
        byte[] bootRom = new byte[0x200];
        var machine = new M2Machine(config, bootRom);
        machine.Scheduler.Advance(M2Timing.FromMilliseconds(20));
        machine.BusCpu1.WriteUInt32(0x4000_0200, 0xCAFE_BABE);
        machine.Input = new M2InputState
        {
            DipSwitches = 0x42,
            Player1 = new M2PlayerInput
            {
                StickX = -3,
                StickY = 4,
                Buttons = 0x0145,
                GunX = 123,
                GunY = 45,
                Trigger = true,
                Reload = true,
                AimUp = true,
            },
            AnalogStick = new M2StickInput
            {
                X = 700,
                Y = 300,
                Z = 900,
                Buttons = M2StickInput.ButtonFire | M2StickInput.ButtonA,
            },
            SteeringWheel = new M2StickInput
            {
                X = 100,
                Y = 512,
                Z = 600,
                Buttons = M2StickInput.ButtonLeftShift | M2StickInput.ButtonB,
            },
            LightGun = new M2LightGunInput
            {
                Buttons = M2LightGunInput.ButtonTrigger,
                Counter = 123456,
                LinePulseCount = 7,
            },
        };

        var writer = new StateWriter();
        machine.SaveState(writer);
        byte[] saved = writer.ToArray();
        var restored = new M2Machine(config, bootRom);
        restored.LoadState(new StateReader(saved));

        Assert.Equal(machine.Input.DipSwitches, restored.Input.DipSwitches);
        Assert.Equal(machine.Input.Player1, restored.Input.Player1);
        Assert.Equal(machine.Input.AnalogStick, restored.Input.AnalogStick);
        Assert.Equal(machine.Input.SteeringWheel, restored.Input.SteeringWheel);
        Assert.Equal(machine.Input.LightGun, restored.Input.LightGun);

        byte[] truncated = new byte[saved.Length - 16];
        saved.AsSpan(0, truncated.Length).CopyTo(truncated);
        Assert.ThrowsAny<Exception>(() => restored.LoadState(new StateReader(truncated)));
        Assert.Equal(0xCAFE_BABEu, restored.BusCpu1.ReadUInt32(0x4000_0200));
        Assert.Equal(machine.Input.Player1, restored.Input.Player1);
        Assert.Equal(machine.Input.AnalogStick, restored.Input.AnalogStick);
        Assert.Equal(machine.Input.LightGun, restored.Input.LightGun);
        Assert.Equal(machine.Scheduler.Time, restored.Scheduler.Time);

        restored.Reset();
        Assert.Equal(machine.Input.AnalogStick, restored.Input.AnalogStick);
        Assert.Equal(machine.Input.LightGun, restored.Input.LightGun);
    }

    private static void WriteYmzRegister(M2Machine machine, byte register, byte value)
    {
        machine.BusCpu1.WriteUInt16(0x3E80_0000, (ushort)(register << 8));
        machine.BusCpu1.WriteUInt16(0x3E80_0002, (ushort)(value << 8));
    }

    private sealed class TimedAudioSink : IM2AudioSink
    {
        private readonly M2Machine _machine;

        public TimedAudioSink(M2Machine machine)
        {
            _machine = machine;
        }

        public List<ulong> Times { get; } = [];

        public List<short> Samples { get; } = [];

        public void Submit(ReadOnlySpan<short> samples)
        {
            Times.Add(_machine.Scheduler.Time);
            for (int i = 0; i < samples.Length; i++)
            {
                Samples.Add(samples[i]);
            }
        }
    }
}
