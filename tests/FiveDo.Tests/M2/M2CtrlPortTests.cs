using System;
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
    public void CtrlPort_SplitterPodReadsBackOutputAndShiftsPeripheralBits()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            SplitterEnabled = true,
            MouseEnabled = true,
            StereoGlassesEnabled = true,
            LightGunEnabled = true,
            InputProvider = () => new M2InputState(),
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0);
        }

        ram.WriteByte(outputOffset + 31, 0x80);
        ram.WriteByte(outputOffset + 30, 0x14);
        ram.WriteByte(outputOffset + 29, 0x48);
        ram.WriteByte(outputOffset + 27, 0x01);
        ram.WriteByte(outputOffset + 26, 0x64);
        ram.WriteByte(outputOffset + 25, 0x29);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        Assert.Equal(0x0100_4814u, ctrl.SplitterOutput);
        Assert.Equal(0x0000_4814u, ctrl.SplitterReadback);
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, ctrl.PadAudioChannels);
        Assert.Equal(0x09, ctrl.GlassesOutput);
        Assert.Equal(0xA5, ctrl.LightGunOutput);

        Assert.Equal(0x56, ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0x48, ram.ReadByte(inputOffset + 10));
        Assert.Equal(0x14, ram.ReadByte(inputOffset + 11));
        Assert.Equal(0x49, ram.ReadByte(inputOffset + 12));
        Assert.Equal(0x41, ram.ReadByte(inputOffset + 16));
        Assert.Equal(0x4D, ram.ReadByte(inputOffset + 17));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 22));
    }

    [Fact]
    public void CtrlPort_SplitterConfigurationWordMatchesPortfolioDriver()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            SplitterEnabled = true,
            MouseEnabled = true,
            StereoGlassesEnabled = true,
            LightGunEnabled = true,
            InputProvider = () => new M2InputState(),
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0);
        }

        // Successors after the splitter: mouse (32 in/2 out), glasses (8/4), and
        // light gun (40/8). Portfolio's SplitterDriver adds one 8-bit air frame to
        // the input count and includes the splitter's own 32 output bits:
        // bitsIn = 8 + 32 + 8 + 40 = 88 (11 bytes), bitsOut = 32 + 2 + 4 + 8 = 46.
        const uint configWord = 0x0100_0000u | (11u << 11) | (46u / 2u);
        Assert.Equal(0x0100_5817u, configWord);
        ram.WriteByte(outputOffset + 30, 0x17);
        ram.WriteByte(outputOffset + 29, 0x58);
        ram.WriteByte(outputOffset + 27, 0x01);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        Assert.Equal(configWord, ctrl.SplitterOutput);
        Assert.Equal(configWord & 0x00FF_FFFFu, ctrl.SplitterReadback);
        Assert.Equal(0x56, ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0x58, ram.ReadByte(inputOffset + 10));
        Assert.Equal(0x17, ram.ReadByte(inputOffset + 11));
        Assert.Equal(0x49, ram.ReadByte(inputOffset + 12));
        Assert.Equal(0x41, ram.ReadByte(inputOffset + 16));
        Assert.Equal(0x4D, ram.ReadByte(inputOffset + 17));
    }

    [Fact]
    public void CtrlPort_MachineStateRoundTripsSplitterPod()
    {
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200]);
        machine.CtrlPort.SplitterEnabled = true;
        machine.CtrlPort.StereoGlassesEnabled = true;
        const uint outputAddress = 0x4010_2000;
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = outputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 16; i++)
        {
            machine.Ram.WriteByte(outputOffset + (uint)i, 0);
        }

        machine.Ram.WriteByte(outputOffset + 15, 0x80);
        machine.Ram.WriteByte(outputOffset + 14, 0x17);
        machine.Ram.WriteByte(outputOffset + 13, 0x58);
        machine.Ram.WriteByte(outputOffset + 11, 0x01);
        machine.Ram.WriteByte(outputOffset + 10, 0x09);
        machine.CtrlPort.WriteUInt32(0x10, 20);
        machine.CtrlPort.WriteUInt32(0x14, InputAddress);
        machine.CtrlPort.WriteUInt32(0x18, outputAddress);
        machine.CtrlPort.WriteUInt32(0x1C, 16 | 0x8000_0000u);
        machine.Scheduler.AdvanceTo(machine.Timing.FrameStartTick(1));
        Assert.Equal(0x0100_5817u, machine.CtrlPort.SplitterOutput);
        Assert.Equal(0x09, machine.CtrlPort.GlassesOutput);

        var writer = new StateWriter(2 * 1024 * 1024);
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.True(restored.CtrlPort.SplitterEnabled);
        Assert.True(restored.CtrlPort.StereoGlassesEnabled);
        Assert.Equal(0x0100_5817u, restored.CtrlPort.SplitterOutput);
        Assert.Equal(0x0000_5817u, restored.CtrlPort.SplitterReadback);
        Assert.Equal(0x09, restored.CtrlPort.GlassesOutput);

        restored.CtrlPort.WriteUInt32(0x1C, 16 | 0x8000_0000u);
        restored.Scheduler.AdvanceTo(restored.Timing.FrameStartTick(2));
        Assert.Equal(0x56, restored.Ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x00, restored.Ram.ReadByte(inputOffset + 9));
        Assert.Equal(0x58, restored.Ram.ReadByte(inputOffset + 10));
        Assert.Equal(0x17, restored.Ram.ReadByte(inputOffset + 11));
    }

    [Fact]
    public void CtrlPort_MachineStateRoundTripsOutputCaptureAndAudioChannels()
    {
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200]);
        const uint inputAddress = 0x4010_0000;
        const uint outputAddress = 0x4010_2000;
        uint outputOffset = outputAddress - M2Constants.MainRamBaseAddress;
        machine.CtrlPort.PadCount = 2;
        machine.CtrlPort.MouseEnabled = true;
        machine.CtrlPort.StereoGlassesEnabled = true;
        machine.CtrlPort.AnalogStickEnabled = true;
        machine.CtrlPort.SteeringWheelEnabled = true;
        machine.CtrlPort.LightGunEnabled = true;
        for (int i = 0; i < 32; i++)
        {
            machine.Ram.WriteByte(outputOffset + (uint)i, 0x22);
        }

        machine.Ram.WriteByte(outputOffset + 29, 0x24);
        machine.Ram.WriteByte(outputOffset + 30, 0x80);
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
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, machine.CtrlPort.GetPadAudioChannels(2));
        Assert.Equal(0x09, machine.CtrlPort.GlassesOutput);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, machine.CtrlPort.GlassesAudioChannels);
        Assert.True(machine.CtrlPort.GlassesLeftOpaque);
        Assert.False(machine.CtrlPort.GlassesRightOpaque);

        var writer = new StateWriter();
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.Equal(2, restored.CtrlPort.PadCount);
        Assert.True(restored.CtrlPort.MouseEnabled);
        Assert.True(restored.CtrlPort.StereoGlassesEnabled);
        Assert.True(restored.CtrlPort.AnalogStickEnabled);
        Assert.True(restored.CtrlPort.SteeringWheelEnabled);
        Assert.True(restored.CtrlPort.LightGunEnabled);
        Assert.Equal(1ul, restored.CtrlPort.DmaTransferCount);
        Assert.Equal(32, restored.CtrlPort.OutputCapture.Length);
        Assert.Equal(0x22, restored.CtrlPort.OutputCapture[0]);
        Assert.Equal(0x24, restored.CtrlPort.OutputCapture[29]);
        Assert.Equal(0x80, restored.CtrlPort.OutputCapture[30]);
        Assert.Equal(0x40, restored.CtrlPort.OutputCapture[31]);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, restored.CtrlPort.PadAudioChannels);
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, restored.CtrlPort.GetPadAudioChannels(2));
        Assert.Equal(0x09, restored.CtrlPort.GlassesOutput);
        Assert.True(restored.CtrlPort.GlassesLeftOpaque);
        Assert.False(restored.CtrlPort.GlassesRightOpaque);
    }

    [Fact]
    public void CtrlPort_MouseAndGlassesPodsEncodeInputAndDecodeOutput()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            MouseEnabled = true,
            StereoGlassesEnabled = true,
            InputProvider = () => new M2InputState
            {
                Mouse = new M2MouseInput
                {
                    Buttons = M2MouseInput.ButtonLeft | M2MouseInput.ButtonShift,
                    DeltaX = -300,
                    DeltaY = 123,
                },
            },
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0x44);
        }

        ram.WriteByte(outputOffset + 30, 0x24);
        ram.WriteByte(outputOffset + 31, 0x80);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        Assert.Equal(0xA0, ram.ReadByte(inputOffset + 0));
        Assert.Equal(0x49, ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x91, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0xEE, ram.ReadByte(inputOffset + 10));
        Assert.Equal(0xD4, ram.ReadByte(inputOffset + 11));
        Assert.Equal(0x41, ram.ReadByte(inputOffset + 12));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 13));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 31));
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, ctrl.PadAudioChannels);
        Assert.Equal(0x09, ctrl.GlassesOutput);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, ctrl.GlassesAudioChannels);
        Assert.True(ctrl.GlassesLeftOpaque);
        Assert.False(ctrl.GlassesRightOpaque);
    }

    [Fact]
    public void CtrlPort_ExtendedStickPodsEncodeNineByteStreamsAndClampAxes()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            AnalogStickEnabled = true,
            SteeringWheelEnabled = true,
            InputProvider = () => new M2InputState
            {
                AnalogStick = new M2StickInput
                {
                    X = 0x2AB,
                    Y = 0x155,
                    Z = 0x3C2,
                    Buttons = 0xA5F8_0000u,
                },
                SteeringWheel = new M2StickInput
                {
                    X = 0x7FF,
                    Y = 0,
                    Z = 0x400,
                    Buttons = M2StickInput.ButtonFire,
                },
            },
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        const int analogOffset = 8;
        Assert.Equal(0x01, ram.ReadByte(inputOffset + analogOffset + 0));
        Assert.Equal(0x70, ram.ReadByte(inputOffset + analogOffset + 1));
        Assert.Equal(0x08, ram.ReadByte(inputOffset + analogOffset + 2));
        Assert.Equal(0xAA, ram.ReadByte(inputOffset + analogOffset + 3));
        Assert.Equal(0xD5, ram.ReadByte(inputOffset + analogOffset + 4));
        Assert.Equal(0x5F, ram.ReadByte(inputOffset + analogOffset + 5));
        Assert.Equal(0x0A, ram.ReadByte(inputOffset + analogOffset + 6));
        Assert.Equal(0xA5, ram.ReadByte(inputOffset + analogOffset + 7));
        Assert.Equal(0xF0, ram.ReadByte(inputOffset + analogOffset + 8));

        const int wheelOffset = analogOffset + 9;
        Assert.Equal(0x06, ram.ReadByte(inputOffset + wheelOffset + 0));
        Assert.Equal(0x70, ram.ReadByte(inputOffset + wheelOffset + 1));
        Assert.Equal(0x08, ram.ReadByte(inputOffset + wheelOffset + 2));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + wheelOffset + 3));
        Assert.Equal(0xC0, ram.ReadByte(inputOffset + wheelOffset + 4));
        Assert.Equal(0x0F, ram.ReadByte(inputOffset + wheelOffset + 5));
        Assert.Equal(0xFC, ram.ReadByte(inputOffset + wheelOffset + 6));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + wheelOffset + 7));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + wheelOffset + 8));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + wheelOffset + 9));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 31));

        DecodeStick(ram, inputOffset + analogOffset, out int analogX, out int analogY, out int analogZ, out uint analogButtons);
        Assert.Equal(0x2AB, analogX);
        Assert.Equal(0x155, analogY);
        Assert.Equal(0x3C2, analogZ);
        Assert.Equal(0xA5F8_0000u, analogButtons);

        DecodeStick(ram, inputOffset + wheelOffset, out int wheelX, out int wheelY, out int wheelZ, out uint wheelButtons);
        Assert.Equal(0x3FF, wheelX);
        Assert.Equal(0, wheelY);
        Assert.Equal(0x3FF, wheelZ);
        Assert.Equal(M2StickInput.ButtonFire, wheelButtons);
    }

    [Fact]
    public void CtrlPort_LightGunPodEncodesReportAndDecodesOutput()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            MouseEnabled = true,
            StereoGlassesEnabled = true,
            AnalogStickEnabled = true,
            SteeringWheelEnabled = true,
            LightGunEnabled = true,
            InputProvider = () => new M2InputState
            {
                LightGun = new M2LightGunInput
                {
                    Buttons = 0xFFFF_FFFFu,
                    Counter = 0x1A_BCDEu,
                    LinePulseCount = 0xFF,
                },
            },
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 64; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0);
        }

        ram.WriteByte(outputOffset + 60, 0x03);
        ram.WriteByte(outputOffset + 61, 0x14);
        ram.WriteByte(outputOffset + 63, 0x40);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 64 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        const int lightGunOffset = 8 + 4 + 1 + 9 + 9;
        Assert.Equal(0x4D, ram.ReadByte(inputOffset + lightGunOffset + 0));
        Assert.Equal(0xF9, ram.ReadByte(inputOffset + lightGunOffset + 1));
        Assert.Equal(0x57, ram.ReadByte(inputOffset + lightGunOffset + 2));
        Assert.Equal(0x9B, ram.ReadByte(inputOffset + lightGunOffset + 3));
        Assert.Equal(0xDF, ram.ReadByte(inputOffset + lightGunOffset + 4));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + lightGunOffset + 5));
        Assert.Equal(0xC5, ctrl.LightGunOutput);
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, ctrl.PadAudioChannels);

        byte b1 = ram.ReadByte(inputOffset + lightGunOffset + 1);
        byte b2 = ram.ReadByte(inputOffset + lightGunOffset + 2);
        byte b3 = ram.ReadByte(inputOffset + lightGunOffset + 3);
        byte b4 = ram.ReadByte(inputOffset + lightGunOffset + 4);
        uint buttons = (uint)b1 << 24 & 0xF800_0000u;
        uint counter = (((uint)b1 << 19)
            + ((uint)b2 << 11)
            + ((uint)b3 << 3)
            + (((uint)b4 >> 5) & 0x0Fu)) & 0x000F_FFFFu;
        Assert.Equal(0xF800_0000u, buttons);
        Assert.Equal(0x000A_BCDEu, counter);
        Assert.Equal(0x1F, b4 & 0x1F);
    }

    [Fact]
    public void CtrlPort_MouseDeltaClampsToTenBitRange()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram)
        {
            MouseEnabled = true,
            InputProvider = () => new M2InputState
            {
                Mouse = new M2MouseInput { DeltaX = 1000, DeltaY = -1000 },
            },
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        Assert.Equal(0x49, ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x08, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0x01, ram.ReadByte(inputOffset + 10));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 11));

        var scheduler2 = new M2Scheduler();
        var ram2 = new M2Memory(4 * 1024 * 1024);
        var ctrl2 = new M2CtrlPort(scheduler2, timing, ram2)
        {
            MouseEnabled = true,
            InputProvider = () => new M2InputState
            {
                Mouse = new M2MouseInput { DeltaX = -1000, DeltaY = 1000 },
            },
        };
        ctrl2.WriteUInt32(0x10, 20);
        ctrl2.WriteUInt32(0x14, InputAddress);
        ctrl2.WriteUInt32(0x18, OutputAddress);
        ctrl2.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler2.AdvanceTo(timing.FrameStartTick(1));
        Assert.Equal(0x49, ram2.ReadByte(inputOffset + 8));
        Assert.Equal(0x07, ram2.ReadByte(inputOffset + 9));
        Assert.Equal(0xFE, ram2.ReadByte(inputOffset + 10));
        Assert.Equal(0x00, ram2.ReadByte(inputOffset + 11));
    }

    [Fact]
    public void CtrlPort_MultiPadChainEncodesPlayersAndAudioChannels()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        ctrl.PadCount = 2;
        Assert.Throws<ArgumentOutOfRangeException>(() => ctrl.PadCount = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => ctrl.GetPadAudioChannels(5));
        ctrl.InputProvider = () => new M2InputState
        {
            StartMask = 0x02,
            Player1 = new M2PlayerInput { Buttons = 0x0001 },
            Player2 = new M2PlayerInput
            {
                StickX = 1,
                StickY = -1,
                Buttons = 0x0002 | 0x0040 | 0x0100,
            },
        };
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 32; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0x33);
        }

        ram.WriteByte(outputOffset + 30, 0x80);
        ram.WriteByte(outputOffset + 31, 0x40);
        ctrl.WriteUInt32(0x10, 20);
        ctrl.WriteUInt32(0x14, InputAddress);
        ctrl.WriteUInt32(0x18, OutputAddress);
        ctrl.WriteUInt32(0x1C, 32 | 0x8000_0000u);
        scheduler.AdvanceTo(timing.FrameStartTick(1));

        Assert.Equal(0xA1, ram.ReadByte(inputOffset + 0));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 1));
        Assert.Equal(0x01, ram.ReadByte(inputOffset + 2));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + 3));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + 4));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 5));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + 6));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 7));
        Assert.Equal(0xAC, ram.ReadByte(inputOffset + 8));
        Assert.Equal(0x86, ram.ReadByte(inputOffset + 9));
        Assert.Equal(0x81, ram.ReadByte(inputOffset + 10));
        Assert.Equal(0x81, ram.ReadByte(inputOffset + 11));
        Assert.Equal(0x7F, ram.ReadByte(inputOffset + 12));
        Assert.Equal(0x0F, ram.ReadByte(inputOffset + 13));
        Assert.Equal(0x80, ram.ReadByte(inputOffset + 14));
        Assert.Equal(0x00, ram.ReadByte(inputOffset + 15));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 16));
        Assert.Equal(0xFF, ram.ReadByte(inputOffset + 31));
        Assert.Equal(M2CtrlPort.AudioChannelsRightToBoth, ctrl.PadAudioChannels);
        Assert.Equal(M2CtrlPort.AudioChannelsLeftToBoth, ctrl.GetPadAudioChannels(2));
        Assert.Equal(M2CtrlPort.AudioChannelsStereo, ctrl.GetPadAudioChannels(3));

        ctrl.Reset();
        Assert.Equal(0, ctrl.OutputCapture.Length);
        Assert.Equal(2, ctrl.PadCount);
        Assert.Equal(M2CtrlPort.AudioChannelsStereo, ctrl.GetPadAudioChannels(1));
        Assert.Equal(M2CtrlPort.AudioChannelsStereo, ctrl.GetPadAudioChannels(2));
    }

    [Fact]
    public void CtrlPort_KeyboardPodEmitsScancodeFramesAndDecodesSetLedsOutput()
    {
        var scheduler = new M2Scheduler();
        M2ScreenTiming timing = M2ScreenTiming.Create(M2RasterPreset.HomeNtsc);
        var ram = new M2Memory(4 * 1024 * 1024);
        var ctrl = new M2CtrlPort(scheduler, timing, ram);
        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 16; i++)
        {
            ram.WriteByte(outputOffset + (uint)i, 0);
        }

        SetOutputBits(ram, outputOffset, 16, 8, 16, 0xED17);
        ram.WriteByte(outputOffset + 15, 0xC0);
        ctrl.EnqueueKeyboardScancode(0x1C);
        ctrl.EnqueueKeyboardScancode(0xF0);
        ctrl.EnqueueKeyboardScancode(0x1C);
        ctrl.EnqueueKeyboardScancode(0x1C);
        Assert.Equal(4, ctrl.QueuedKeyboardScancodeCount);
        Assert.Throws<ArgumentOutOfRangeException>(() => ctrl.EnqueueKeyboardScancode(0));
        Assert.True(ctrl.KeyboardOutput == 0);
        Assert.Equal(0, ctrl.KeyboardLedCommand);
        Assert.Equal(0, ctrl.KeyboardLeds);

        ctrl.KeyboardEnabled = true;
        byte[] expectedScancodes = [0x1C, 0xF0, 0x1C, 0x00, 0x1C, 0x1C];
        for (ulong frame = 1; frame <= (ulong)expectedScancodes.Length; frame++)
        {
            ctrl.WriteUInt32(0x10, 20);
            ctrl.WriteUInt32(0x14, InputAddress);
            ctrl.WriteUInt32(0x18, OutputAddress);
            ctrl.WriteUInt32(0x1C, 16 | 0x8000_0000u);
            scheduler.AdvanceTo(timing.FrameStartTick(frame));

            Assert.Equal(0x4B, ram.ReadByte(inputOffset + 8));
            Assert.Equal(expectedScancodes[frame - 1], ram.ReadByte(inputOffset + 9));
            Assert.Equal(0x00, ram.ReadByte(inputOffset + 10));
            Assert.Equal(0xFF, ram.ReadByte(inputOffset + 11));
            Assert.Equal(0xED17, ctrl.KeyboardOutput);
            Assert.Equal((byte)0xED, ctrl.KeyboardLedCommand);
            Assert.Equal((byte)0x17, ctrl.KeyboardLeds);
            Assert.Equal(M2CtrlPort.AudioChannelsStereo, ctrl.PadAudioChannels);
        }

        Assert.Equal(0, ctrl.QueuedKeyboardScancodeCount);
        ctrl.EnqueueKeyboardScancode(0x1C);
        ctrl.Reset();
        Assert.Equal(0, ctrl.QueuedKeyboardScancodeCount);
        Assert.True(ctrl.KeyboardEnabled);
    }

    [Fact]
    public void CtrlPort_KeyboardPodFollowsLightGunAndMachineStateResumesQueue()
    {
        var config = M2BoardConfig.CreateHomeFz35s();
        var machine = new M2Machine(config, new byte[0x200]);
        machine.CtrlPort.MouseEnabled = true;
        machine.CtrlPort.StereoGlassesEnabled = true;
        machine.CtrlPort.AnalogStickEnabled = true;
        machine.CtrlPort.SteeringWheelEnabled = true;
        machine.CtrlPort.LightGunEnabled = true;
        machine.CtrlPort.KeyboardEnabled = true;
        machine.Input = new M2InputState
        {
            Mouse = new M2MouseInput { Buttons = M2MouseInput.ButtonLeft, DeltaX = 10, DeltaY = -20 },
            LightGun = new M2LightGunInput { Buttons = 0x8000_0000u, Counter = 0x12345, LinePulseCount = 0x15 },
        };
        machine.CtrlPort.EnqueueKeyboardScancode(0x1C);
        machine.CtrlPort.EnqueueKeyboardScancode(0x1C);
        machine.CtrlPort.EnqueueKeyboardScancode(0xF0);

        uint inputOffset = InputAddress - M2Constants.MainRamBaseAddress;
        uint outputOffset = OutputAddress - M2Constants.MainRamBaseAddress;
        for (int i = 0; i < 64; i++)
        {
            machine.Ram.WriteByte(outputOffset + (uint)i, 0);
        }

        SetOutputBits(machine.Ram, outputOffset, 64, 8, 2, 0x02);
        SetOutputBits(machine.Ram, outputOffset, 64, 10, 4, 0x09);
        SetOutputBits(machine.Ram, outputOffset, 64, 14, 2, 0x01);
        SetOutputBits(machine.Ram, outputOffset, 64, 16, 2, 0x02);
        SetOutputBits(machine.Ram, outputOffset, 64, 18, 8, 0xC5);
        SetOutputBits(machine.Ram, outputOffset, 64, 26, 16, 0xED05);
        machine.Ram.WriteByte(outputOffset + 63, 0xC0);

        RunKeyboardDma(machine, frame: 1);
        const int keyboardOffset = 8 + 4 + 1 + 9 + 9 + 5;
        Assert.Equal(0x4B, machine.Ram.ReadByte(inputOffset + keyboardOffset));
        Assert.Equal(0x1C, machine.Ram.ReadByte(inputOffset + keyboardOffset + 1));
        Assert.Equal(0x00, machine.Ram.ReadByte(inputOffset + keyboardOffset + 2));
        Assert.Equal(0xFF, machine.Ram.ReadByte(inputOffset + keyboardOffset + 3));
        Assert.Equal(0xC5, machine.CtrlPort.LightGunOutput);
        Assert.Equal(0xED05, machine.CtrlPort.KeyboardOutput);
        Assert.Equal((byte)0xED, machine.CtrlPort.KeyboardLedCommand);
        Assert.Equal((byte)0x05, machine.CtrlPort.KeyboardLeds);

        var writer = new StateWriter(4 * 1024 * 1024);
        machine.SaveState(writer);
        var restored = new M2Machine(config, new byte[0x200]);
        restored.LoadState(new StateReader(writer.ToArray()));
        Assert.True(restored.CtrlPort.KeyboardEnabled);
        Assert.Equal(2, restored.CtrlPort.QueuedKeyboardScancodeCount);
        Assert.Equal(0xED05, restored.CtrlPort.KeyboardOutput);

        RunKeyboardDma(restored, frame: 2);
        Assert.Equal(0x00, restored.Ram.ReadByte(inputOffset + keyboardOffset + 1));

        writer = new StateWriter(4 * 1024 * 1024);
        restored.SaveState(writer);
        var restoredPending = new M2Machine(config, new byte[0x200]);
        restoredPending.LoadState(new StateReader(writer.ToArray()));
        RunKeyboardDma(restoredPending, frame: 3);
        Assert.Equal(0x1C, restoredPending.Ram.ReadByte(inputOffset + keyboardOffset + 1));
        RunKeyboardDma(restoredPending, frame: 4);
        Assert.Equal(0xF0, restoredPending.Ram.ReadByte(inputOffset + keyboardOffset + 1));
        RunKeyboardDma(restoredPending, frame: 5);
        Assert.Equal(0xF0, restoredPending.Ram.ReadByte(inputOffset + keyboardOffset + 1));
        Assert.Equal(0, restoredPending.CtrlPort.QueuedKeyboardScancodeCount);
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

    private static void RunKeyboardDma(M2Machine machine, ulong frame)
    {
        machine.CtrlPort.WriteUInt32(0x10, 20);
        machine.CtrlPort.WriteUInt32(0x14, InputAddress);
        machine.CtrlPort.WriteUInt32(0x18, OutputAddress);
        machine.CtrlPort.WriteUInt32(0x1C, 64 | 0x8000_0000u);
        machine.Scheduler.AdvanceTo(machine.Timing.FrameStartTick(frame));
    }

    private static void SetOutputBits(
        M2Memory ram,
        uint outputOffset,
        int outputLength,
        int bitOffset,
        int bitCount,
        uint value)
    {
        for (int i = 0; i < bitCount; i++)
        {
            if (((value >> i) & 1u) == 0)
            {
                continue;
            }

            int bit = bitOffset + i;
            uint byteOffset = outputOffset + (uint)(outputLength - 1 - (bit / 8));
            byte current = ram.ReadByte(byteOffset);
            current |= (byte)(1 << (bit % 8));
            ram.WriteByte(byteOffset, current);
        }
    }

    private static void DecodeStick(M2Memory ram, uint offset, out int x, out int y, out int z, out uint buttons)
    {
        byte b3 = ram.ReadByte(offset + 3);
        byte b4 = ram.ReadByte(offset + 4);
        byte b5 = ram.ReadByte(offset + 5);
        byte b6 = ram.ReadByte(offset + 6);
        byte b7 = ram.ReadByte(offset + 7);
        byte b8 = ram.ReadByte(offset + 8);
        x = (b3 << 2) | ((b4 & 0xC0) >> 6);
        y = ((b4 & 0x3F) << 4) | ((b5 & 0xF0) >> 4);
        z = ((b5 & 0x0F) << 6) | ((b6 & 0xFC) >> 2);
        buttons = (((uint)b6 & 0x03) << 18)
            | ((uint)b7 << 24)
            | (((uint)b8 & 0xF0) << 16);
    }
}
