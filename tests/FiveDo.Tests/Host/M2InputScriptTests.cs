using System;
using System.IO;
using FiveDo.Host.M2;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Tests.Host;

public sealed class M2InputScriptTests
{
    [Fact]
    public void Parse_EvaluatesActionsAndPersistsUntilNextEntry()
    {
        const string script = """
            # frame actions
            0        None
            10       Start,A+Up
            20       Trigger,Service,Service2,Service3,Coin,Reload,AimUp
            30       @lightgun 320 120 trigger,reload,aimup
            """;

        System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Parse(script);

        Assert.Equal(4, entries.Count);
        M2InputState idle = M2InputScript.Evaluate(entries, 0, 0xFE);
        Assert.Equal(0xFE, idle.DipSwitches);
        Assert.Equal(0, idle.StartMask);
        Assert.Equal(0, idle.Player1.Buttons);

        M2InputState pressed = M2InputScript.Evaluate(entries, 15, 0xFE);
        Assert.Equal((byte)0x01, pressed.StartMask);
        Assert.Equal(1, pressed.Player1.Buttons & (1 << 0));
        Assert.Equal(-1, pressed.Player1.StickY);

        M2InputState services = M2InputScript.Evaluate(entries, 25, 0xFE);
        Assert.True(services.Service);
        Assert.True(services.Service2);
        Assert.True(services.Service3);
        Assert.Equal((byte)0x01, services.CoinMask);
        Assert.True(services.Player1.Trigger);
        Assert.True(services.Player1.Reload);
        Assert.True(services.Player1.AimUp);
        Assert.Equal(0x40, services.Player1.Buttons);

        M2InputState gun = M2InputScript.Evaluate(entries, 30, 0xFE);
        Assert.Equal(320, gun.Player1.GunX);
        Assert.Equal(120, gun.Player1.GunY);
        Assert.True(gun.Player1.Trigger);
        Assert.True(gun.Player1.Reload);
        Assert.True(gun.Player1.AimUp);
        Assert.Equal(M2LightGunInput.ButtonTrigger, gun.LightGun.Buttons);
        Assert.Equal(PbusChainEncoder.LightgunCounter(320, 120) & 0x000F_FFFFu, gun.LightGun.Counter);
        Assert.Equal((byte)1, gun.LightGun.LinePulseCount);
    }

    [Fact]
    public void Parse_LightGunWithoutTriggerLeavesLinePulseZeroAndSetsCounter()
    {
        System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Parse(
            """
            0 @lightgun 100 60
            10 @lightgun 400 300 fire
            """);

        Assert.Equal(2, entries.Count);
        M2InputState idle = entries[0].State;
        Assert.Equal(0u, idle.LightGun.Buttons);
        Assert.Equal((byte)0, idle.LightGun.LinePulseCount);
        Assert.Equal(PbusChainEncoder.LightgunCounter(100, 60) & 0x000F_FFFFu, idle.LightGun.Counter);

        M2InputState fired = entries[1].State;
        Assert.Equal(M2LightGunInput.ButtonTrigger, fired.LightGun.Buttons);
        Assert.Equal((byte)1, fired.LightGun.LinePulseCount);
        Assert.Equal(PbusChainEncoder.LightgunCounter(400, 300) & 0x000F_FFFFu, fired.LightGun.Counter);
    }

    [Fact]
    public void Parse_SupportsMouseStickAndWheelPointerTokens()
    {
        const string script = """
            0x0 @mouse 40 -20 left,shift @stick 1023 0 -5 fire,a,right @wheel 0 1023 512 leftshift
            """;

        System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Parse(script);

        M2InputScriptEntry entry = Assert.Single(entries);
        Assert.Equal(40, entry.State.Mouse.DeltaX);
        Assert.Equal(-20, entry.State.Mouse.DeltaY);
        Assert.Equal((byte)(M2MouseInput.ButtonLeft | M2MouseInput.ButtonShift), entry.State.Mouse.Buttons);
        Assert.Equal(1023, entry.State.AnalogStick.X);
        Assert.Equal(0, entry.State.AnalogStick.Y);
        Assert.Equal(0, entry.State.AnalogStick.Z);
        Assert.Equal(M2StickInput.ButtonFire | M2StickInput.ButtonA | M2StickInput.ButtonRight, entry.State.AnalogStick.Buttons);
        Assert.Equal(0, entry.State.SteeringWheel.X);
        Assert.Equal(1023, entry.State.SteeringWheel.Y);
        Assert.Equal(512, entry.State.SteeringWheel.Z);
        Assert.Equal(M2StickInput.ButtonLeftShift, entry.State.SteeringWheel.Buttons);
    }

    [Fact]
    public void Parse_DeduplicatesFramesAndOffsetsEntries()
    {
        const string script = """
            5 A
            5 B
            10 None
            """;

        System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Parse(script);

        Assert.Equal(2, entries.Count);
        Assert.Equal(5, entries[0].Frame);
        Assert.Equal(1 << 1, entries[0].State.Player1.Buttons);
        Assert.Equal(10, entries[1].Frame);

        System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> offset = M2InputScript.Offset(entries, 100);
        Assert.Equal(105, offset[0].Frame);
        Assert.Equal(110, offset[1].Frame);
        Assert.Equal(1 << 1, offset[0].State.Player1.Buttons);
    }

    [Theory]
    [InlineData("bad A", "invalid frame")]
    [InlineData("0 Nonsense", "unknown M2 input action")]
    [InlineData("0 @unknown", "unknown M2 pointer token")]
    [InlineData("0 @lightgun 1", "pointer token needs")]
    [InlineData("0 @stick 1 2", "stick/wheel token needs")]
    [InlineData("-1 A", "must not be negative")]
    public void Parse_RejectsMalformedScripts(string script, string expectedMessage)
    {
        FormatException exception = Assert.Throws<FormatException>(() => M2InputScript.Parse(script));
        Assert.Contains(expectedMessage, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Load_ReadsScriptFile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"fivedo-m2-script-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(path, "0 A\n12 B\n");
            System.Collections.Generic.IReadOnlyList<M2InputScriptEntry> entries = M2InputScript.Load(path);
            Assert.Equal(2, entries.Count);
            Assert.Equal(12, entries[1].Frame);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
