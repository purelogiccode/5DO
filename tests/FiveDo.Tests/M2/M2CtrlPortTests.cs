using System.Collections.Generic;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Tests.M2;

public sealed class M2CtrlPortTests
{
    private const uint InputAddress = 0x4010_0000;
    private const uint OutputAddress = 0x4010_1000;

    [Fact]
    public void CtrlPort_ControlPadDmaWritesM2PadStreamAndRaisesInterrupt()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        var observedDma = new List<(uint Address, int Width)>();
        ctrl.DmaWriteObserver = (address, width) => observedDma.Add((address, width));
        ctrl.InputProvider = () => new M2InputState
        {
            StartMask = 0x01,
            Player1 = new M2PlayerInput
            {
                StickX = -100,
                StickY = 50,
                Buttons = 0x01FF,
            },
        };
        bool interruptState = false;
        int interruptChanges = 0;
        ctrl.InterruptHandler = state =>
        {
            interruptState = state;
            interruptChanges++;
        };

        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 192; i++)
        {
            ram.WriteByte(inputOffset + (uint)i, 0xAA);
            ram.WriteByte(outputOffset + (uint)i, 0x55);
        }

        ctrl.WriteUInt32(0x04, 0x07);
        ctrl.WriteUInt32(0x08, 0x0007_0049);
        ctrl.WriteUInt32(0x0C, 0);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 192);
        Assert.False(ctrl.IsTransferRunning);
        ctrl.WriteUInt32(0x1C, 192 | 0x8000_0000u);

        Assert.True(ctrl.IsTransferRunning);
        Assert.Equal(192u | 0x8000_0000u, ctrl.ReadUInt32(0x1C));
        Assert.Equal(0u, ctrl.InterruptStatus);
        Assert.False(interruptState);

        scheduler.AdvanceTo(timing.FrameStartTick(1));
        Assert.False(ctrl.IsTransferRunning);
        Assert.Equal(192u, ctrl.ReadUInt32(0x1C));
        Assert.Equal(1u, ctrl.InterruptStatus);
        Assert.True(interruptState);
        Assert.Equal(1, interruptChanges);
        Assert.Equal(1ul, ctrl.DmaTransferCount);
        Assert.Single(observedDma);
        Assert.Equal((InputAddress, 192), observedDma[0]);

        byte[] padBytes = new byte[4];
        for (int i = 0; i < padBytes.Length; i++)
        {
            padBytes[i] = ram.ReadByte(inputOffset + (uint)i);
        }

        Assert.Equal(0xB3, padBytes[0]);
        Assert.Equal(0xFF, padBytes[1]);
        Assert.Equal(0x81, padBytes[2]);
        Assert.Equal(28, ram.ReadByte(inputOffset + 3));
        Assert.Equal(178, ram.ReadByte(inputOffset + 4));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 5));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + 6));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 7));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 100));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 191));
        Assert.Equal(0x55, ram.ReadByte(outputOffset));
        Assert.Equal(192, ctrl.OutputCapture.Length);
        Assert.Equal(0x55, ctrl.OutputCapture[0]);
        Assert.Equal(0x55, ctrl.OutputCapture[191]);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, ctrl.PadAudioChannels);

        uint raw = ((uint)padBytes[0] << 24) | ((uint)padBytes[1] << 16) | ((uint)padBytes[2] << 8);
        uint decoded = ((raw << 3) & 0xFE00_0000u)
            | ((raw << 6) & 0x01E0_0000u)
            | ((raw >> 1) & 0x001C_0000u);
        Assert.Equal(0x9FFC_0000u, decoded);

        ctrl.WriteUInt32(0x00, 0);
        Assert.Equal(0u, ctrl.InterruptStatus);
        Assert.False(interruptState);
        Assert.Equal(2, interruptChanges);
    }

    [Fact]
    public void CtrlPort_StartLineDelaysDmaAndInterruptEnableGatesLine()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        bool interruptState = false;
        ctrl.InterruptHandler = state => interruptState = state;
        ulong lineTicks = (timing.FrameNumerator + (timing.FrameDenominator * (ulong)timing.Height) - 1)
            / (timing.FrameDenominator * (ulong)timing.Height);

        ctrl.WriteUInt32(0x10, 86);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);

        scheduler.Advance(60 * lineTicks);
        Assert.True(ctrl.IsTransferRunning);
        Assert.Equal(0u, ctrl.InterruptStatus);

        scheduler.Advance(60 * lineTicks);
        Assert.False(ctrl.IsTransferRunning);
        Assert.Equal(1u, ctrl.InterruptStatus);
        Assert.False(interruptState);

        ctrl.WriteUInt32(0x04, 0x01);
        Assert.True(interruptState);
        ctrl.WriteUInt32(0x00, 0);
        Assert.False(interruptState);
    }

    [Fact]
    public void CtrlPort_CapturesOutputAndParsesPadAudioChannels()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0x11);
        }

        ram.WriteByte(outputOffset + 31, 0x80);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));
        Assert.Equal(32, ctrl.OutputCapture.Length);
        Assert.Equal(0x11, ctrl.OutputCapture[0]);
        Assert.Equal(0x80, ctrl.OutputCapture[31]);
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, ctrl.PadAudioChannels);

        ram.WriteByte(outputOffset + 7, 0x00);
        ctrl.WriteUInt32(0x1C, 8 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(2));
        Assert.Equal(8, ctrl.OutputCapture.Length);
        Assert.Equal(0x00, ctrl.OutputCapture[7]);
        Assert.Equal(M2CtrlPort.AudioChannelsMute, ctrl.PadAudioChannels);

        ctrl.Reset();
        Assert.Empty(ctrl.OutputCapture.ToArray());
        Assert.Equal(M2CtrlPort.AudioChannelsStereo, ctrl.PadAudioChannels);
        Assert.Equal(0x11, ram.ReadByte(outputOffset + 8));
    }

    [Fact]
    public void CtrlPort_MachineStateRoundTripsOutputCaptureAndAudioChannels()
    {
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200]);
        const uint inputAddress = 0x4010_0000;
        const uint outputAddress = 0x4010_2000;
        uint outputOffset = outputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            machine.Ram.WriteByte(outputOffset + (uint)i, 0x22);
        }

        machine.Ram.WriteByte(outputOffset + 31, 0x40);
        machine.CtrlPort.WriteUInt32(0x10, 20);
        machine.CtrlPort.WriteUInt32(0x14, inputAddress);
        machine.CtrlPort.WriteUInt32(0x18, outputAddress);
        machine.CtrlPort.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        machine.Scheduler.AdvanceTo(machine.Timing.FrameStartTick(1));
        Assert.Equal(1ul, machine.CtrlPort.DmaTransferCount);
        Assert.Equal(32, machine.CtrlPort.OutputCapture.Length);
        Assert.Equal(0x40, machine.CtrlPort.OutputCapture[31]);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, machine.CtrlPort.PadAudioChannels);

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(1ul, restored.CtrlPort.DmaTransferCount);
        Assert.Equal(32, restored.CtrlPort.OutputCapture.Length);
        Assert.Equal(0x22, restored.CtrlPort.OutputCapture[0]);
        Assert.Equal(0x40, restored.CtrlPort.OutputCapture[31]);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, restored.CtrlPort.PadAudioChannels);
    }

    [Fact]
    public void CtrlPort_StateRoundTripsPendingTransfer()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        ctrl.InputProvider = () => new M2InputState
        {
            Player1 = new M2PlayerInput { Buttons = 0x0002 },
        };
        ctrl.WriteUInt32(0x04, 0x07);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 64 | 0x8000_0000u);
        scheduler.Advance(50_000);

        var writer = new StateWriter();
        scheduler.Save(writer);
        ctrl.Save(writer);

        var restoredScheduler = new M2Scheduler();
        var restoredRam = new M2Memory(4 * 1024 * 1024);
        var restored = new M2CtrlPort(restoredScheduler, timing, restoredRam);
        restored.InputProvider = () => new M2InputState
        {
            Player1 = new M2PlayerInput { Buttons = 0x0002 },
        };
        var reader = new StateReader(writer.ToArray());
        restoredScheduler.Load(reader);
        restored.Load(reader);
        Assert.True(restored.IsTransferRunning);

        restoredScheduler.AdvanceTo(timing.FrameStartTick(1));
        Assert.False(restored.IsTransferRunning);
        Assert.Equal(1u, restored.InterruptStatus);
        Assert.Equal(1ul, restored.DmaTransferCount);
        Assert.Equal(0xA0, restoredRam.ReadByte(InputAddress - M2Constants.MainRamBaseAddress));
        Assert.Equal(0x80, restoredRam.ReadByte(InputAddress - M2Constants.MainRamBaseAddress + 1));
        Assert.Equal(0xFF, restoredRam.ReadByte(InputAddress - M2Constants.MainRamBaseAddress + 63));
    }
}
