using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Cdrom;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Rewind;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Tests.TestUtilities;

namespace FiveDo.Tests.Host;

/// <summary>Threading and pacing tests for the dedicated core runner.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "AccessToDisposedClosure",
    Justification = "Callbacks complete before the runner is disposed at the end of each test.")]
public sealed class CoreRunnerTests
{
    [Fact]
    public void Start_RunsFramesAndPauseStopsAdvancing()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        var faults = 0;
        runner.Faulted += (_, _) => Interlocked.Increment(ref faults);

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));
        runner.Pause();

        var paused = runner.Frames;
        Thread.Sleep(150);
        Assert.Equal(paused, runner.Frames);

        runner.Resume();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames > paused, TimeSpan.FromSeconds(5)));
        runner.Stop();

        Assert.Equal(0, faults);
    }

    [Fact]
    public void StopThenStart_RunsAgain()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));

        runner.Stop();
        var stopped = runner.Frames;
        Thread.Sleep(100);
        Assert.Equal(stopped, runner.Frames);

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames > stopped, TimeSpan.FromSeconds(5)));
        runner.Stop();
    }

    [Fact]
    public void StopAndWait_ReportsThatTheCoreThreadExited()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));

        Assert.True(runner.StopAndWait());

        var stopped = runner.Frames;
        Thread.Sleep(100);
        Assert.Equal(stopped, runner.Frames);
    }

    [Fact]
    public void Invoke_PausesTheLoopWhileTheActionRuns()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));

        var before = 0L;
        var during = 0L;
        runner.Invoke(() =>
        {
            before = runner.Frames;
            Thread.Sleep(100);
            during = runner.Frames;
        });

        Assert.Equal(before, during);
        Assert.True(SpinWait.SpinUntil(() => runner.Frames > during, TimeSpan.FromSeconds(5)));
        runner.Stop();
    }

    [Fact]
    public void PauseAndResume_PreserveThePauseStateAcrossInvoke()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));

        runner.Pause();
        var paused = runner.Frames;
        runner.Invoke(() => Thread.Sleep(20));
        Thread.Sleep(80);
        Assert.Equal(paused, runner.Frames);

        runner.Resume();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames > paused, TimeSpan.FromSeconds(5)));
        runner.Stop();
    }

    [Fact]
    public void RapidPauseResumeAndInvoke_KeepFramesConsistent()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));

        for (var i = 0; i < 50; i++)
        {
            runner.Pause();
            var paused = runner.Frames;
            runner.Invoke(() => Assert.Equal(paused, runner.Frames));
            Assert.Equal(paused, runner.Frames);
            runner.Resume();
            Assert.True(SpinWait.SpinUntil(() => runner.Frames > paused, TimeSpan.FromSeconds(5)));
        }

        runner.Stop();
    }

    [Fact]
    public void StepFrame_AdvancesExactlyOneFrameWhilePaused()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));
        runner.Pause();

        var runnerFrames = runner.Frames;
        var machineFrames = machine.FramesExecuted;
        runner.StepFrame();

        Assert.Equal(runnerFrames + 1, runner.Frames);
        Assert.Equal(machineFrames + 1, machine.FramesExecuted);
        Thread.Sleep(80);
        Assert.Equal(runnerFrames + 1, runner.Frames);

        runner.Stop();
    }

    [Fact]
    public void StepFrame_ReportsTheNewFrameToTheSink()
    {
        FiveDoMachine machine = CreateMachine();
        VdlFrame? last = null;
        using var runner = new CoreRunner(machine, frame => last = frame);
        runner.Pause();
        runner.StepFrame();

        Assert.NotNull(last);
        Assert.Equal(1, runner.Frames);
        Assert.Equal(1, machine.FramesExecuted);
    }

    [Fact]
    public void OneInTwo_SkipsPresentationButRunsEveryEmulatedFrame()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        runner.FrameSkip = FrameSkipMode.OneInTwo;
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 20, TimeSpan.FromSeconds(5)));
        runner.Stop();

        Assert.Equal(runner.Frames, machine.FramesExecuted);
        Assert.InRange(runner.PresentedFrames, (runner.Frames / 2) - 1, (runner.Frames / 2) + 1);
    }

    [Fact]
    public void FrameSkip_RejectsUnknownModes()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);

        Assert.Throws<ArgumentOutOfRangeException>(() => runner.FrameSkip = (FrameSkipMode)99);
    }

    [Fact]
    public void SpeedMultiplier_RejectsOutOfRangeValues()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);

        Assert.Throws<ArgumentOutOfRangeException>(() => runner.SpeedMultiplier = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => runner.SpeedMultiplier = 11);
    }

    [Fact]
    public void SpeedMultiplier_RunsEveryEmulatedFrameAndMutesAudio()
    {
        FiveDoMachine machine = CreateMachine();
        var audio = new RecordingAudioSink();
        machine.AudioSink = audio;
        using var runner = new CoreRunner(machine);
        runner.SpeedMultiplier = 4;

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 40, TimeSpan.FromSeconds(10)));
        runner.Stop();

        Assert.Equal(runner.Frames, machine.FramesExecuted);
        Assert.Equal(0, audio.SampleCount);
        Assert.True(audio.ResetCount > 0);
    }

    [Fact]
    public void SpeedMultiplier_KeepsTimeStretchAwareAudioAttached()
    {
        FiveDoMachine machine = CreateMachine();
        var live = new StretchProbeSink();
        var capture = new RecordingAudioSink();
        machine.AudioSink = new LiveCaptureAudioSink(live, capture);
        using var runner = new CoreRunner(machine);
        runner.SpeedMultiplier = 2;

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 40, TimeSpan.FromSeconds(10)));
        runner.Stop();

        Assert.True(live.RatioCalls > 0);
        Assert.Equal(2, live.LastRatio);
        Assert.Equal(0, live.Resets);
        Assert.Equal(0, capture.SampleCount);
    }

    [Fact]
    public void SlowMotionFactor_RejectsUnsupportedValues()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);

        Assert.Throws<ArgumentOutOfRangeException>(() => runner.SlowMotionFactor = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => runner.SlowMotionFactor = 3);
        Assert.Throws<ArgumentOutOfRangeException>(() => runner.SlowMotionFactor = 8);

        runner.SlowMotionFactor = 4;
        Assert.Equal(4, runner.SlowMotionFactor);
    }

    [Fact]
    public void SlowMotionFactor_HoldsFramesAndMutesAudio()
    {
        FiveDoMachine machine = CreateMachine();
        var audio = new RecordingAudioSink();
        machine.AudioSink = audio;
        using var runner = new CoreRunner(machine);
        runner.SlowMotionFactor = 2;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 8, TimeSpan.FromSeconds(10)));
        clock.Stop();
        runner.Stop();

        Assert.Equal(runner.Frames, machine.FramesExecuted);
        Assert.Equal(0, audio.SampleCount);
        Assert.True(audio.ResetCount > 0);
        Assert.True(
            clock.Elapsed >= TimeSpan.FromMilliseconds(200),
            $"Eight frames took {clock.ElapsedMilliseconds} ms; half speed should need about 266 ms.");
    }

    [Fact]
    public void Rewind_RestoresAnEarlierFrameAndUpdatesTheRunnerCounter()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(
            machine,
            rewindOptions: new RewindOptions { Seconds = 30, KeyframeInterval = 5 });
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 30, TimeSpan.FromSeconds(10)));
        runner.Pause();

        var before = machine.FramesExecuted;
        Assert.True(runner.Rewind(10));

        Assert.True(machine.FramesExecuted < before);
        Assert.Equal(machine.FramesExecuted, runner.Frames);
        Assert.True(runner.PresentedFrames <= runner.Frames);
        Assert.True(runner.CanRewind);
        runner.Stop();
    }

    [Fact]
    public void Rewind_ReturnsFalseWhenHistoryIsDisabled()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(
            machine,
            rewindOptions: new RewindOptions { Enabled = false });
        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 3, TimeSpan.FromSeconds(5)));
        runner.Pause();

        Assert.False(runner.Rewind(1));
        runner.Stop();
    }

    [Fact]
    public void Rewind_RejectsNegativeFrameCounts()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);

        Assert.Throws<ArgumentOutOfRangeException>(() => runner.Rewind(-1));
    }

    [Fact]
    public void Status_ReportsTheAudioDerivedTargetFrameRate()
    {
        FiveDoMachine machine = CreateMachine();
        CoreStatus? last = null;
        using var signal = new ManualResetEventSlim();
        using var runner = new CoreRunner(
            machine,
            statusSink: status =>
            {
                last = status;
                if (status.TargetFramesPerSecond > 0)
                {
                    signal.Set();
                }
            });

        runner.Start();
        Assert.True(signal.Wait(TimeSpan.FromSeconds(10)));
        runner.Stop();

        Assert.NotNull(last);
        Assert.InRange(last.Value.TargetFramesPerSecond, 59.5, 60.5);
        Assert.True(last.Value.SkippedFrames >= 0);
        Assert.True(last.Value.LagFrames >= 0);
        Assert.Equal(1, last.Value.InputPlayer);
        Assert.Equal(ControllerState.Empty, last.Value.Player1);
    }

    [Fact]
    public void InputPlayer_RejectsPortsOutsideOneToSix()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);

        Assert.Throws<ArgumentOutOfRangeException>(() => runner.InputPlayer = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => runner.InputPlayer = 7);
        runner.InputPlayer = 6;
        Assert.Equal(6, runner.InputPlayer);
    }

    [Fact]
    public void LagFrames_CountFramesWithoutAGuestControllerPoll()
    {
        FiveDoMachine machine = CreateMachine();
        using var runner = new CoreRunner(machine);
        machine.BeforeFrame = () => PollController(machine);
        runner.StepFrame();
        runner.StepFrame();
        Assert.False(runner.LastFrameWasLag);
        Assert.True(runner.LagFrames <= 1);

        machine.BeforeFrame = null;
        long before = runner.LagFrames;
        runner.StepFrame();
        Assert.True(runner.LastFrameWasLag);
        Assert.Equal(before + 1, runner.LagFrames);
    }

    private static void PollController(FiveDoMachine machine)
    {
        machine.Madam.Poke(0x570, 0x1000);
        machine.Madam.Poke(0x574, 8);
        machine.Madam.Poke(0x008, 0x8000);
    }

    [Fact]
    public void RunAhead_PresentsVisibleFrameBeforeCaptureCallbacks()
    {
        FiveDoMachine machine = CreateMachine();
        var gate = new Lock();
        var order = new List<string>();
        using var runner = new CoreRunner(
            machine,
            _ =>
            {
                lock (gate)
                {
                    order.Add("sink");
                }
            });
        runner.GuestDiscEjected += (_, _) =>
        {
            lock (gate)
            {
                order.Add("eject");
            }
        };
        runner.RunAhead = 1;

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => runner.Frames >= 2, TimeSpan.FromSeconds(5)));
        runner.Invoke(() =>
        {
            lock (gate)
            {
                order.Clear();
            }

            EjectFromGuest(machine);
        });
        Assert.True(
            SpinWait.SpinUntil(
                () =>
                {
                    lock (gate)
                    {
                        return order.Contains("eject");
                    }
                },
                TimeSpan.FromSeconds(5)));
        runner.Pause();
        runner.Stop();

        lock (gate)
        {
            int sink = order.IndexOf("sink");
            int eject = order.IndexOf("eject");
            Assert.True(sink >= 0, "The visible frame was not submitted to the sink.");
            Assert.True(eject >= 0, "The guest eject capture callback did not run.");
            Assert.True(sink < eject, $"Expected sink before eject, got: {string.Join(',', order)}.");
        }
    }

    [Fact]
    public void GuestEject_RaisesTheOdeCallbackOnlyWhenTheTrayOpens()
    {
        FiveDoMachine machine = CreateMachine();
        var ejections = 0;
        using var runner = new CoreRunner(machine);
        runner.GuestDiscEjected += (_, _) => ejections++;
        runner.StepFrame();
        Assert.Equal(0, ejections);

        EjectFromGuest(machine);
        runner.StepFrame();
        Assert.Equal(1, ejections);
        Assert.True(machine.Cdrom.TrayOpen);
        Assert.False(machine.Cdrom.DiscPresent);

        // A game that reissues eject while the tray is already open must not trigger
        // a second automatic swap.
        EjectFromGuest(machine);
        runner.StepFrame();
        Assert.Equal(1, ejections);
        Assert.Equal(2, machine.Cdrom.GuestEjectCount);
    }

    private static void EjectFromGuest(FiveDoMachine machine)
    {
        machine.Cdrom.SetCommand(0x06);
        for (var i = 1; i < 7; i++)
        {
            machine.Cdrom.SetCommand(0);
        }
    }

    [Fact]
    public void OdeLaunch_RaisesTheCallbackOnceWithTheSelectedImage()
    {
        var root = Directory.CreateTempSubdirectory("5do-ode-runner-").FullName;
        try
        {
            string disc = Path.Combine(root, "disc.iso");
            File.WriteAllBytes(disc, [0]);
            FiveDoMachine machine = CreateMachine();
            machine.Cdrom.OdeRoot = root;
            using var runner = new CoreRunner(machine);
            string? launched = null;
            var launches = 0;
            runner.OdeDiscLaunchRequested += (_, args) =>
            {
                launched = args.Path;
                launches++;
            };

            SendOde(machine.Cdrom, 0xC4, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00);
            Assert.Equal(1, ReadOdeStatus(machine.Cdrom, 4)[2]);
            SendOde(machine.Cdrom, 0xC5);
            _ = ReadOdeStatus(machine.Cdrom, 2);
            Assert.True(machine.Cdrom.OdeRestartPending);

            runner.StepFrame();
            Assert.Equal(1, launches);
            Assert.Equal(disc, launched, StringComparer.OrdinalIgnoreCase);
            Assert.False(machine.Cdrom.OdeRestartPending);

            runner.StepFrame();
            Assert.Equal(1, launches);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static void SendOde(CdromDevice cdrom, params byte[] command)
    {
        foreach (byte value in command)
        {
            cdrom.SetCommand(value);
        }

        for (var i = command.Length; i < 7; i++)
        {
            cdrom.SetCommand(0);
        }
    }

    private static byte[] ReadOdeStatus(CdromDevice cdrom, int count)
    {
        var status = new byte[count];
        for (var i = 0; i < count; i++)
        {
            status[i] = (byte)cdrom.GetStatus();
        }

        return status;
    }

    private sealed class StretchProbeSink : IAudioSink
    {
        public int RatioCalls { get; private set; }

        public double LastRatio { get; private set; } = 1;

        public int Resets { get; private set; }

        public void PushSample(uint packedSample)
        {
        }

        public bool TrySetTimeStretch(double playbackRatio)
        {
            RatioCalls++;
            LastRatio = playbackRatio;
            return true;
        }

        public void Reset()
        {
            Resets++;
        }
    }

    private static FiveDoMachine CreateMachine()
    {
        var machine = new FiveDoMachine();
        machine.LoadBios(new byte[EmulatorConstants.RomBankSize]);
        machine.Reset();
        return machine;
    }
}
