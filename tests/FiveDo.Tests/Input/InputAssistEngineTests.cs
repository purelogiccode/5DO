using System;
using System.IO;
using FiveDo.Input;

namespace FiveDo.Tests.Input;

public sealed class InputAssistEngineTests
{
    [Fact]
    public void HoldTurbo_PulsesAtTheRequestedRateAndReleases()
    {
        var engine = new InputAssistEngine(
            [new TurboBinding { Player = 0, Button = ControllerButton.A, RateHz = 10 }],
            []);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];

        for (var frame = 0; frame < 18; frame++)
        {
            states[0] = new ControllerState(ControllerButton.A);
            engine.Apply(frame, states, output);
            bool expected = (frame / 6 % 2) == 0;
            Assert.Equal(expected, output[0].IsDown(ControllerButton.A));
        }

        states[0] = ControllerState.Empty;
        engine.Apply(18, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));
    }

    [Fact]
    public void ToggleTurbo_StartsAndStopsOnRisingEdges()
    {
        var engine = new InputAssistEngine(
            [
                new TurboBinding
                {
                    Player = 0,
                    Button = ControllerButton.A,
                    RateHz = 30,
                    Mode = TurboMode.Toggle,
                },
            ],
            []);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(0, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));

        states[0] = ControllerState.Empty;
        engine.Apply(1, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(2, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));

        states[0] = ControllerState.Empty;
        engine.Apply(3, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(4, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));
    }

    [Fact]
    public void RepeatedCallsInsideOneFrame_ReturnTheCachedState()
    {
        var engine = new InputAssistEngine(
            [new TurboBinding { Player = 0, Button = ControllerButton.A, RateHz = 10 }],
            []);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var first = new ControllerState[PbusEncoder.MaxPorts];
        var second = new ControllerState[PbusEncoder.MaxPorts];

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(5, states, first);
        states[0] = new ControllerState(ControllerButton.A | ControllerButton.B);
        engine.Apply(5, states, second);

        Assert.Equal(first[0], second[0]);
        Assert.False(second[0].IsDown(ControllerButton.B));
    }

    [Fact]
    public void FrameRollback_ClearsTogglesAndPulses()
    {
        var engine = new InputAssistEngine(
            [
                new TurboBinding
                {
                    Player = 0,
                    Button = ControllerButton.A,
                    RateHz = 2,
                    Mode = TurboMode.Toggle,
                },
            ],
            []);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(0, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));

        states[0] = ControllerState.Empty;
        engine.Apply(10, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));

        engine.Apply(0, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));

        states[0] = new ControllerState(ControllerButton.A);
        engine.Apply(1, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));
    }

    [Fact]
    public void Macro_ReplaysAtFrameBoundariesAndReleasesTheTrigger()
    {
        var macro = new MacroBinding
        {
            Name = "combo",
            Player = 0,
            Trigger = ControllerButton.L,
            DurationFrames = 6,
            Steps = [new MacroStep { Frame = 0, Buttons = ControllerButton.A }, new MacroStep { Frame = 5 }],
        };
        macro.Normalize();
        var engine = new InputAssistEngine([], [macro]);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];
        states[0] = new ControllerState(ControllerButton.L);

        engine.Apply(0, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));
        Assert.False(output[0].IsDown(ControllerButton.L));

        engine.Apply(4, states, output);
        Assert.True(output[0].IsDown(ControllerButton.A));

        engine.Apply(5, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));
        Assert.False(output[0].IsDown(ControllerButton.L));

        // The macro ended; the still-held trigger passes through again.
        engine.Apply(6, states, output);
        Assert.True(output[0].IsDown(ControllerButton.L));
        Assert.False(output[0].IsDown(ControllerButton.A));
    }

    [Fact]
    public void Macro_MasksOnlyItsButtonsAndHoldsTheLastState()
    {
        var macro = new MacroBinding
        {
            Name = "hold",
            Player = 0,
            Trigger = ControllerButton.L,
            DurationFrames = 5,
            Steps = [new MacroStep { Frame = 0, Buttons = ControllerButton.A | ControllerButton.L }],
        };
        macro.Normalize();
        var engine = new InputAssistEngine([], [macro]);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];
        states[0] = new ControllerState(ControllerButton.L | ControllerButton.B);

        for (var frame = 0; frame < 5; frame++)
        {
            engine.Apply(frame, states, output);
            Assert.True(output[0].IsDown(ControllerButton.A));
            Assert.True(output[0].IsDown(ControllerButton.L));
            Assert.True(output[0].IsDown(ControllerButton.B));
        }

        engine.Apply(5, states, output);
        Assert.False(output[0].IsDown(ControllerButton.A));
        Assert.True(output[0].IsDown(ControllerButton.L));
        Assert.True(output[0].IsDown(ControllerButton.B));
    }

    [Fact]
    public void NoBindings_CopiesTheLiveStateExactly()
    {
        var engine = new InputAssistEngine([], []);
        var states = new ControllerState[PbusEncoder.MaxPorts];
        var output = new ControllerState[PbusEncoder.MaxPorts];
        states[2] = new ControllerState(ControllerButton.B | ControllerButton.Right);

        engine.Apply(1234, states, output);

        Assert.False(engine.HasBindings);
        Assert.Equal(states, output);
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToModifiedClosure",
        Justification = "The frame provider intentionally reads the current frame for each input poll.")]
    public void InputManager_KeyboardReleasePreservesToggleTurbo()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 0,
            Button = ControllerButton.A,
            RateHz = 30,
            Mode = TurboMode.Toggle,
        });
        var manager = new InputManager(profile);
        long frame = 0;
        manager.FrameProvider = () => frame;
        manager.Keyboard.SetKey("Z", pressed: true);
        manager.Update();
        Assert.True(manager.Devices.Joypads[0].IsDown(ControllerButton.A));

        // Focus loss releases held keys but must not switch off a toggle or abort a macro.
        manager.Keyboard.Reset();
        frame = 1;
        manager.Update();
        Assert.True(manager.Devices.Joypads[0].IsDown(ControllerButton.A));

        // A full stop/state-load reset still clears the runtime assists.
        manager.Reset();
        manager.Update();
        Assert.False(manager.Devices.Joypads[0].IsDown(ControllerButton.A));
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToModifiedClosure",
        Justification = "The frame provider intentionally reads the current frame for each input poll.")]
    public void InputManager_AppliesTurboAndHonorsTheHardcoreDisable()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 0,
            Button = ControllerButton.A,
            RateHz = 10,
        });
        var manager = new InputManager(profile);
        long frame = 0;
        manager.FrameProvider = () => frame;
        manager.Keyboard.SetKey("Z", pressed: true);

        manager.Update();
        Assert.True(manager.Devices.Joypads[0].IsDown(ControllerButton.A));

        frame = 6;
        manager.Update();
        Assert.False(manager.Devices.Joypads[0].IsDown(ControllerButton.A));

        frame = 12;
        manager.Update();
        Assert.True(manager.Devices.Joypads[0].IsDown(ControllerButton.A));

        manager.AssistsDisabled = true;
        manager.Update();
        Assert.True(manager.Devices.Joypads[0].IsDown(ControllerButton.A));
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToModifiedClosure",
        Justification = "The frame provider intentionally reads the current frame for each input poll.")]
    public void InputManager_TurboPulsesReachThePbusPacket()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 0,
            Button = ControllerButton.A,
            RateHz = 10,
        });
        var manager = new InputManager(profile);
        long frame = 0;
        manager.FrameProvider = () => frame;
        manager.Keyboard.SetKey("Z", pressed: true);
        var packet = new byte[PbusEncoder.PacketSize];

        frame = 0;
        _ = manager.GetPbusData(packet);
        Assert.True(PbusDecoder.DecodeController(packet, 0).IsDown(ControllerButton.A));

        frame = 6;
        _ = manager.GetPbusData(packet);
        Assert.False(PbusDecoder.DecodeController(packet, 0).IsDown(ControllerButton.A));

        frame = 12;
        _ = manager.GetPbusData(packet);
        Assert.True(PbusDecoder.DecodeController(packet, 0).IsDown(ControllerButton.A));
    }

    [Fact]
    public void MacroCompiler_RebasesFiltersAndAddsARelease()
    {
        InputScriptEntry[] entries =
        [
            new(100, new ControllerState(ControllerButton.A)),
            new(160, ControllerState.Empty),
            new(120, new ControllerState(ControllerButton.B), default, 1),
        ];

        MacroBinding macro = MacroCompiler.CreateFromScript(
            "combo",
            0,
            ControllerButton.L,
            entries);

        Assert.Equal("combo", macro.Name);
        Assert.Equal(0, macro.Player);
        Assert.Equal(ControllerButton.L, macro.Trigger);
        Assert.Equal(61, macro.DurationFrames);
        Assert.Equal(2, macro.Steps.Count);
        Assert.Equal(0, macro.Steps[0].Frame);
        Assert.Equal(ControllerButton.A, macro.Steps[0].Buttons);
        Assert.Equal(60, macro.Steps[1].Frame);
        Assert.Equal(ControllerButton.None, macro.Steps[1].Buttons);
    }

    [Fact]
    public void MacroCompiler_AddsAReleaseWhenTheScriptEndsOnAHeldButton()
    {
        InputScriptEntry[] entries =
        [
            new(10, new ControllerState(ControllerButton.A)),
        ];

        MacroBinding macro = MacroCompiler.CreateFromScript(
            "short",
            0,
            ControllerButton.L,
            entries);

        Assert.Equal(2, macro.DurationFrames);
        Assert.Equal(2, macro.Steps.Count);
        Assert.Equal(0, macro.Steps[0].Frame);
        Assert.Equal(1, macro.Steps[1].Frame);
        Assert.Equal(ControllerButton.None, macro.Steps[1].Buttons);
    }

    [Fact]
    public void MacroCompiler_RejectsMissingPlayerAndEmptyPresses()
    {
        InputScriptEntry[] otherPlayer =
        [
            new(0, new ControllerState(ControllerButton.A), default, 1),
        ];
        InputScriptEntry[] noPresses =
        [
            new(0, ControllerState.Empty),
        ];

        Assert.Throws<InvalidDataException>(() => MacroCompiler.CreateFromScript(
            "missing",
            0,
            ControllerButton.L,
            otherPlayer));
        Assert.Throws<InvalidDataException>(() => MacroCompiler.CreateFromScript(
            "empty",
            0,
            ControllerButton.L,
            noPresses));
        Assert.Throws<ArgumentException>(() => MacroCompiler.CreateFromScript(
            "bad trigger",
            0,
            ControllerButton.None,
            otherPlayer));
    }

    [Fact]
    public void ProfileRoundTripsTurboAndMacroBindings()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 1,
            Button = ControllerButton.B,
            RateHz = 7,
            Mode = TurboMode.Toggle,
        });
        profile.Macros.Add(new MacroBinding
        {
            Name = "dash",
            Player = 2,
            Trigger = ControllerButton.R,
            DurationFrames = 12,
            Steps = [new MacroStep { Frame = 0, Buttons = ControllerButton.A }, new MacroStep { Frame = 10 }],
        });
        var path = Path.Combine(
            Directory.CreateTempSubdirectory("5do-input-assist-").FullName,
            "profile.json");
        try
        {
            InputProfileStore.Save(path, profile);
            InputProfile loaded = InputProfileStore.Load(path);

            TurboBinding turbo = Assert.Single(loaded.TurboBindings);
            Assert.Equal(1, turbo.Player);
            Assert.Equal(ControllerButton.B, turbo.Button);
            Assert.Equal(7, turbo.RateHz);
            Assert.Equal(TurboMode.Toggle, turbo.Mode);

            MacroBinding macro = Assert.Single(loaded.Macros);
            Assert.Equal("dash", macro.Name);
            Assert.Equal(2, macro.Player);
            Assert.Equal(ControllerButton.R, macro.Trigger);
            Assert.Equal(12, macro.DurationFrames);
            Assert.Equal(2, macro.Steps.Count);
            Assert.Equal(ControllerButton.A, macro.Steps[0].Buttons);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void Normalize_ClampsRatesSortsMacrosAndDropsDuplicates()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 99,
            Button = ControllerButton.A,
            RateHz = 99,
        });
        profile.TurboBindings.Add(new TurboBinding
        {
            Player = 7,
            Button = ControllerButton.A,
            RateHz = 1,
        });
        profile.Macros.Add(new MacroBinding
        {
            Name = "late",
            Player = 0,
            Trigger = ControllerButton.L,
            DurationFrames = 3,
            Steps = [new MacroStep { Frame = 5, Buttons = ControllerButton.B }],
        });
        profile.Macros.Add(new MacroBinding
        {
            Name = "duplicate",
            Player = 0,
            Trigger = ControllerButton.L,
            DurationFrames = 10,
            Steps = [new MacroStep { Frame = 0, Buttons = ControllerButton.A }],
        });

        profile.Normalize();

        TurboBinding turbo = Assert.Single(profile.TurboBindings);
        Assert.Equal(PbusEncoder.MaxPorts - 1, turbo.Player);
        Assert.Equal(TurboBinding.MaxRateHz, turbo.RateHz);

        MacroBinding macro = Assert.Single(profile.Macros);
        Assert.Equal("late", macro.Name);
        Assert.Equal(6, macro.DurationFrames);
        Assert.Equal(5, macro.Steps[0].Frame);
    }

    [Fact]
    public void Clone_DeepCopiesAssistBindings()
    {
        var profile = InputProfile.CreateDefault();
        profile.TurboBindings.Add(new TurboBinding { Button = ControllerButton.A });
        profile.Macros.Add(new MacroBinding
        {
            Trigger = ControllerButton.L,
            Steps = [new MacroStep { Buttons = ControllerButton.B }],
        });

        InputProfile clone = profile.Clone();
        clone.TurboBindings[0].Button = ControllerButton.C;
        clone.Macros[0].Steps[0].Buttons = ControllerButton.X;

        Assert.Equal(ControllerButton.A, profile.TurboBindings[0].Button);
        Assert.Equal(ControllerButton.B, profile.Macros[0].Steps[0].Buttons);
    }
}
