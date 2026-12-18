using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Core;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Tas;
using FiveDo.Video;

namespace FiveDo.Tests.Tas;

/// <summary>
/// Covers multi-player input recording and timeline editing (UX-50).
/// </summary>
public sealed class MultiPlayerTimelineTests
{
    [Fact]
    public void InputScript_ReadsPlayerTokensAndKeepsPortsIndependent()
    {
        IReadOnlyList<InputScriptEntry> entries = InputScript.Parse(
            """
            0 A
            0 @p2 B
            10 @p2 None
            20 @p1 None
            """);

        Assert.Equal(4, entries.Count);
        Assert.Equal(0, entries[0].Player);
        Assert.Equal(ControllerButton.A, entries[0].State.Buttons);
        Assert.Equal(1, entries[1].Player);
        Assert.Equal(ControllerButton.B, entries[1].State.Buttons);
        Assert.Equal(1, entries[2].Player);
        Assert.Equal(ControllerButton.None, entries[2].State.Buttons);
        Assert.Equal(0, entries[3].Player);
        Assert.Equal(ControllerButton.None, entries[3].State.Buttons);
    }

    [Fact]
    public void InputScript_KeepsLastDuplicateFramePerPlayer()
    {
        IReadOnlyList<InputScriptEntry> entries = InputScript.Parse(
            "0 A\n0 @p2 B\n0 C\n0 @p2 Down\n");

        Assert.Equal(2, entries.Count);
        Assert.Equal(0, entries[0].Player);
        Assert.Equal(ControllerButton.C, entries[0].State.Buttons);
        Assert.Equal(1, entries[1].Player);
        Assert.Equal(ControllerButton.Down, entries[1].State.Buttons);
    }

    [Fact]
    public void ScriptedPbusSource_DrivesEveryPort()
    {
        var source = new ScriptedPbusSource(InputScript.Parse("0 A\n0 @p2 B\n"));
        source.AdvanceTo(0);

        Assert.Equal(ControllerButton.A, source.CurrentState.Buttons);
        ControllerState[] states = source.GetCurrentStates();
        Assert.Equal(ControllerButton.A, states[0].Buttons);
        Assert.Equal(ControllerButton.B, states[1].Buttons);

        var packet = new byte[PbusEncoder.PacketSize];
        Assert.Equal(PbusEncoder.PacketSize, source.GetPbusData(packet));
        Assert.Equal(0x81, packet[3]); // Player 1 A plus the connectivity bit.
        Assert.Equal(0x80, packet[4]); // Player 2 B in the low button byte.
        Assert.Equal(0x80, packet[5]); // Player 2 connectivity bit.
    }

    [Fact]
    public void InputRecorder_RoundTripsEveryPort()
    {
        var recorder = new InputRecorder();
        ReadOnlySpan<ControllerState> first =
        [
            ControllerState.Empty,
            new ControllerState(ControllerButton.B),
        ];
        ReadOnlySpan<ControllerState> second =
        [
            new ControllerState(ControllerButton.A),
            new ControllerState(ControllerButton.B | ControllerButton.C),
        ];
        ReadOnlySpan<ControllerState> third =
        [
            new ControllerState(ControllerButton.A),
            ControllerState.Empty,
        ];
        recorder.Record(0, first);
        recorder.Record(1, second);
        recorder.Record(2, third);

        var script = recorder.ToScript();
        Assert.Contains("@p2", script, StringComparison.Ordinal);
        IReadOnlyList<InputScriptEntry> entries = InputScript.Parse(script);
        Assert.Equal(5, entries.Count);
        Assert.Equal(0, entries[0].Player);
        Assert.Equal(ControllerButton.None, entries[0].State.Buttons);
        Assert.Equal(1, entries[1].Player);
        Assert.Equal(ControllerButton.B, entries[1].State.Buttons);
        Assert.Equal(ControllerButton.A, entries[2].State.Buttons);
        Assert.Equal(ControllerButton.B | ControllerButton.C, entries[3].State.Buttons);
        Assert.Equal(1, entries[4].Player);
        Assert.Equal(ControllerButton.None, entries[4].State.Buttons);
    }

    [Fact]
    public void InputRecorder_ReleasesPortsWhenTheSpanShrinks()
    {
        var recorder = new InputRecorder();
        ReadOnlySpan<ControllerState> twoPorts =
        [
            ControllerState.Empty,
            new ControllerState(ControllerButton.B),
        ];
        recorder.Record(0, twoPorts);
        recorder.Record(1, [ControllerState.Empty]);

        IReadOnlyList<InputScriptEntry> entries = InputScript.Parse(recorder.ToScript());
        Assert.Contains(
            entries,
            entry => entry.Frame == 1
                && entry.Player == 1
                && entry.State.Buttons == ControllerButton.None);
    }

    [Fact]
    public void MultiPlayerMovie_RecordsAndReplaysMatchingHashes()
    {
        IReadOnlyList<InputScriptEntry> entries =
        [
            new(0, new ControllerState(ControllerButton.A)),
            new(0, new ControllerState(ControllerButton.B), Player: 1),
            new(3, new ControllerState(ControllerButton.C), Player: 1),
            new(5, ControllerState.Empty, Player: 1),
        ];
        Movie movie = Record(entries, 8);

        Assert.Equal(ControllerButton.B, movie.GetControllers(0)[1].Buttons);
        Assert.Equal(ControllerButton.C, movie.GetControllers(3)[1].Buttons);
        Assert.False(movie.GetControllers(5)[1].IsPressed);

        FiveDoMachine replay = new();
        var playback = new MoviePbusSource(movie);
        replay.PbusSource = playback;
        replay.RunFrames(movie.FrameCount);

        Assert.Equal(movie.Header.FinalFrameHash, FrameHasher.Hash(replay.Frame));
        Assert.Equal(movie.Header.FinalProgramCounter, replay.Cpu.ProgramCounter);
        Assert.Equal(movie.Header.FinalStateHash, HashState(replay));
        Assert.Equal(movie.FrameCount, playback.Position);
    }

    [Fact]
    public void InputTimeline_EditsAndRoundTripsSelectedPlayerOnly()
    {
        IReadOnlyList<InputScriptEntry> entries =
        [
            new(0, new ControllerState(ControllerButton.A)),
            new(2, new ControllerState(ControllerButton.B), Player: 1),
        ];
        Movie movie = Record(entries, 8);
        InputTimeline timeline = InputTimeline.FromMovie(movie);

        Assert.Equal(ControllerButton.A, timeline.StateAt(0).Buttons);
        Assert.Equal(ControllerButton.B, timeline.StateAt(2, 1).Buttons);

        InputTimeline edited = timeline
            .WithFrame(3, 1, new ControllerState(ControllerButton.C))
            .WithButton(3, 1, ControllerButton.Down, pressed: true);
        Movie updated = edited.ApplyTo(movie);
        Assert.Equal(ControllerButton.C | ControllerButton.Down, updated.GetControllers(3)[1].Buttons);
        Assert.Equal(ControllerButton.C | ControllerButton.Down, updated.GetControllers(4)[1].Buttons);
        Assert.Equal(movie.GetControllers(3)[0], updated.GetControllers(3)[0]);
        Assert.Equal(ControllerButton.A, updated.GetControllers(3)[0].Buttons);

        var path = Path.Combine(Path.GetTempPath(), $"fivedo-multitrack-{Guid.NewGuid():N}.txt");
        try
        {
            edited.Save(path);
            InputTimeline loaded = InputTimeline.Load(path, 8);
            Assert.Equal(edited.Entries.Count, loaded.Entries.Count);
            Assert.Equal(ControllerButton.C | ControllerButton.Down, loaded.StateAt(3, 1).Buttons);
            Assert.Equal(ControllerButton.A, loaded.StateAt(3, 0).Buttons);
            Movie reapplied = loaded.ApplyTo(movie);
            for (var frame = 0; frame < movie.FrameCount; frame++)
            {
                Assert.Equal(updated.GetControllers(frame)[0], reapplied.GetControllers(frame)[0]);
                Assert.Equal(updated.GetControllers(frame)[1], reapplied.GetControllers(frame)[1]);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void InputTimeline_PreservesChainPeripheralsAndClearsEmulatedSpan()
    {
        var devices = new InputDeviceSet();
        devices.SetPortCount(2);
        devices.SetDevice(0, InputDeviceType.Joypad);
        devices.SetJoypad(0, new ControllerState(ControllerButton.A));
        devices.SetDevice(1, InputDeviceType.Mouse);
        devices.SetMouse(1, new MouseState(7, -3, true, false, false, true));
        byte[] first = EncodeDevices(devices);
        devices.SetJoypad(0, ControllerState.Empty);
        byte[] second = EncodeDevices(devices);
        var movie = new Movie(
            new MovieHeader { FrameCount = 2, EmulatedFrames = 5, FinalFrameHash = 0x1234 },
            [first, second]);

        InputTimeline timeline = InputTimeline.FromMovie(movie);
        Assert.Equal(ControllerButton.A, timeline.StateAt(0).Buttons);
        Movie edited = timeline
            .WithFrame(1, new ControllerState(ControllerButton.C))
            .ApplyTo(movie);

        devices.SetJoypad(0, new ControllerState(ControllerButton.A));
        Assert.Equal(EncodeDevices(devices), edited.Frames[0]);
        devices.SetJoypad(0, new ControllerState(ControllerButton.C));
        Assert.Equal(EncodeDevices(devices), edited.Frames[1]);
        Assert.Null(edited.Header.EmulatedFrames);
        Assert.Null(edited.Header.FinalFrameHash);
    }

    [Fact]
    public void InputTimeline_RejectsPointerEntries()
    {
        Assert.Throws<FormatException>(
            () => InputTimeline.Parse("0 @mouse 10 5 left\n", 4));
        Assert.Throws<ArgumentException>(
            () => new InputTimeline(
                [
                    new InputScriptEntry(
                        0,
                        ControllerState.Empty,
                        InputScriptPointer.FromMouse(new MouseState(10, 5, true, false, false, false))),
                ],
                4));
    }

    private static byte[] EncodeDevices(InputDeviceSet devices)
    {
        var packet = new byte[PbusChainEncoder.MaxPacketSize];
        var length = PbusChainEncoder.Encode(devices, packet);
        return packet[..length];
    }

    private static Movie Record(IReadOnlyList<InputScriptEntry> entries, int frames)
    {
        FiveDoMachine machine = new();
        var recorder = new MovieRecorder();
        machine.PbusSource = new MovieRecordingPbusSource(
            new AdvancingSource(new ScriptedPbusSource(entries)),
            recorder);
        machine.RunFrames(frames);
        var header = new MovieHeader
        {
            GameName = "Multi-player synthetic",
            FrameCount = recorder.FrameCount,
            FinalFrameHash = FrameHasher.Hash(machine.Frame),
            FinalProgramCounter = machine.Cpu.ProgramCounter,
            FinalStateHash = HashState(machine),
        };
        return recorder.Build(header);
    }

    private static uint HashState(FiveDoMachine machine)
    {
        using var stream = new MemoryStream();
        machine.SaveState(stream);
        return MovieHash.Fnv1a(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    private sealed class AdvancingSource(ScriptedPbusSource inner) : IPbusSource
    {
        private long _frame;

        public int GetPbusData(Span<byte> destination)
        {
            inner.AdvanceTo(_frame++);
            return inner.GetPbusData(destination);
        }
    }
}
