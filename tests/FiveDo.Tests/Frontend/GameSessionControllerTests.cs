using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FiveDo.Frontend.Avalonia.Views;

namespace FiveDo.Tests.Frontend;

public sealed class GameSessionControllerTests
{
    [Fact]
    public void Start_RefusesWhenBiosMachineOrRunnerIsUnavailable()
    {
        var controller = new GameSessionController();
        var recorder = new Recorder();

        bool started = controller.Start(CreateStartContext(
            controller,
            recorder,
            biosLoaded: false,
            moviePlayback: false));

        Assert.False(started);
        Assert.False(controller.IsSessionActive);
        Assert.False(controller.IsRunning);
        Assert.Equal(["clear"], recorder.Names);
    }

    [Fact]
    public void Start_FromStoppedRunsLifecycleInOrderAndSetsFlags()
    {
        var controller = new GameSessionController();
        var recorder = new Recorder();

        bool started = controller.Start(CreateStartContext(controller, recorder));

        Assert.True(started);
        Assert.True(controller.IsSessionActive);
        Assert.True(controller.IsRunning);
        Assert.Equal(
            [
                "clear",
                "sync",
                "ipc",
                "gamepad",
                "loading",
                "interval",
                "gdb",
                "startRunner",
                "logStarted",
                "runtime",
                "playtime",
                "play",
                "displayRefresh",
                "showEmulation",
                "redraw",
            ],
            recorder.Names);
        Assert.Equal("sync@0/0", recorder.Events[1]);
        Assert.Equal("ipc@1/0", recorder.Events[2]);
        Assert.Equal("loading@1/0", recorder.Events[4]);
        Assert.Equal("startRunner@1/1", recorder.Events[7]);
        Assert.Equal("play:1@1/1", recorder.Events[11]);
    }

    [Fact]
    public void Start_ResumesAlreadyRunningRunnerWithoutLoadingOverlay()
    {
        var controller = new GameSessionController();
        var recorder = new Recorder();

        bool started = controller.Start(CreateStartContext(
            controller,
            recorder,
            runnerRunning: true,
            showGameView: true));

        Assert.True(started);
        Assert.True(controller.IsRunning);
        string[] names = recorder.Names;
        Assert.Contains("resumeRunner", names, StringComparer.Ordinal);
        Assert.Contains("interval", names, StringComparer.Ordinal);
        Assert.Contains("gdb", names, StringComparer.Ordinal);
        Assert.DoesNotContain("loading", names, StringComparer.Ordinal);
        Assert.DoesNotContain("startRunner", names, StringComparer.Ordinal);
        Assert.Contains("logStarted", names, StringComparer.Ordinal);
        Assert.Contains("runtime", names, StringComparer.Ordinal);
        Assert.Contains("playtime", names, StringComparer.Ordinal);
        Assert.Contains("showEmulation", names, StringComparer.Ordinal);
    }

    [Fact]
    public void Start_WhileAlreadyRunningRefreshesUiWithoutRestartingRunner()
    {
        var controller = new GameSessionController();
        var first = new Recorder();
        Assert.True(controller.Start(CreateStartContext(controller, first)));
        var recorder = new Recorder();

        bool started = controller.Start(CreateStartContext(
            controller,
            recorder,
            showGameView: false));

        Assert.True(started);
        Assert.Equal(
            [
                "clear",
                "sync",
                "ipc",
                "gamepad",
                "playtime",
                "play",
                "displayRefresh",
                "redraw",
            ],
            recorder.Names);
    }

    [Fact]
    public void Start_MoviePlaybackAllowsBootWithoutBios()
    {
        var controller = new GameSessionController();
        var recorder = new Recorder();

        bool started = controller.Start(CreateStartContext(
            controller,
            recorder,
            biosLoaded: false,
            moviePlayback: true));

        Assert.True(started);
        Assert.True(controller.IsSessionActive);
        Assert.True(controller.IsRunning);
    }

    [Fact]
    public void Pause_WhileRunningClearsRunningStateBeforePauseActions()
    {
        var controller = new GameSessionController();
        Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        var recorder = new Recorder();

        controller.Pause(CreatePauseContext(controller, recorder, showLibrary: true));

        Assert.True(controller.IsSessionActive);
        Assert.False(controller.IsRunning);
        Assert.Equal(
            [
                "stopGdb",
                "cancelFF",
                "stopDisplay",
                "pauseRunner",
                "resetInterpolation",
                "stopPlaytime",
                "refreshLibrary",
                "flushNvram",
                "writeAutoSavePause",
                "logPaused",
                "play",
                "showLibrary",
            ],
            recorder.Names);
        Assert.Equal("stopGdb@1/0", recorder.Events[0]);
        Assert.Equal("writeAutoSavePause@1/0", recorder.Events[8]);
        Assert.Equal("play:0@1/0", recorder.Events[10]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pause_WhileNotRunningSkipsInternalActionsButUpdatesUi(bool showLibrary)
    {
        var controller = new GameSessionController();
        var recorder = new Recorder();

        controller.Pause(CreatePauseContext(controller, recorder, showLibrary));

        Assert.Equal(
            showLibrary ? ["play", "showLibrary"] : ["play"],
            recorder.Names);
        Assert.False(controller.IsRunning);
        Assert.False(controller.IsSessionActive);
    }

    [Fact]
    public async Task StopAsync_OrdersCleanupAndClearsFlagsAfterRunnerStops()
    {
        var controller = new GameSessionController();
        Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        var recorder = new Recorder();

        bool stopped = await controller.StopAsync(CreateStopContext(
            controller,
            recorder,
            hasNetplay: true,
            stopResult: true));

        Assert.True(stopped);
        Assert.False(controller.IsSessionActive);
        Assert.False(controller.IsRunning);
        Assert.Equal(
            [
                "stopGdb",
                "stopNetplay",
                "clear",
                "gamepad",
                "hideOverlay",
                "stopAudio",
                "stopGif",
                "stopMp4",
                "stopMovie",
                "stopInput",
                "cancelFF",
                "stopRunner",
                "clearIpc",
                "stopPlaytime",
                "refreshLibrary",
                "flushNvram",
                "resetMachine",
                "stopDisplay",
                "resetRuntime",
                "play",
                "showLibrary",
                "status",
                "logStopped",
            ],
            recorder.Names);
        Assert.Equal("stopRunner@1/1", recorder.Events[11]);
        Assert.Equal("clearIpc@0/1", recorder.Events[12]);
        Assert.Equal("resetMachine@0/1", recorder.Events[16]);
        Assert.Equal("stopDisplay@0/0", recorder.Events[17]);
        Assert.Equal("play:0@0/0", recorder.Events[19]);
        Assert.Equal("status@0/0", recorder.Events[21]);
    }

    [Fact]
    public async Task StopAsync_WithoutNetplaySkipsNetplayCleanup()
    {
        var controller = new GameSessionController();
        Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        var recorder = new Recorder();

        bool stopped = await controller.StopAsync(CreateStopContext(
            controller,
            recorder,
            hasNetplay: false,
            stopResult: true));

        Assert.True(stopped);
        Assert.DoesNotContain("stopNetplay", recorder.Names, StringComparer.Ordinal);
        Assert.False(controller.IsRunning);
    }

    [Fact]
    public async Task StopAsync_WhenRunnerStopTimesOutKeepsFlagsAndStopsCleanup()
    {
        var controller = new GameSessionController();
        Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        var recorder = new Recorder();

        bool stopped = await controller.StopAsync(CreateStopContext(
            controller,
            recorder,
            hasNetplay: true,
            stopResult: false));

        Assert.False(stopped);
        Assert.True(controller.IsSessionActive);
        Assert.True(controller.IsRunning);
        Assert.Equal(
            [
                "stopGdb",
                "stopNetplay",
                "clear",
                "gamepad",
                "hideOverlay",
                "stopAudio",
                "stopGif",
                "stopMp4",
                "stopMovie",
                "stopInput",
                "cancelFF",
                "stopRunner",
            ],
            recorder.Names);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reset_RunsLifecycleWithoutChangingRunState(bool running)
    {
        var controller = new GameSessionController();
        if (running)
        {
            Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        }

        var recorder = new Recorder();
        controller.Reset(CreateResetContext(controller, recorder));

        Assert.Equal(
            ["cancelFF", "resetMachine", "setStatus", "showOsd", "logReset"],
            recorder.Names);
        Assert.Equal(running, controller.IsRunning);
        Assert.Equal(running, controller.IsSessionActive);
    }

    [Fact]
    public void ExternalStateHooks_UpdateOnlyTheirFlags()
    {
        var controller = new GameSessionController();
        controller.MarkNetplayRunning();
        Assert.True(controller.IsRunning);
        Assert.False(controller.IsSessionActive);

        controller.MarkCoreFaulted();
        Assert.False(controller.IsRunning);

        Assert.True(controller.Start(CreateStartContext(controller, new Recorder())));
        controller.MarkRebuilding();
        Assert.False(controller.IsRunning);
        Assert.True(controller.IsSessionActive);

        controller.MarkNetplayRunning();
        controller.MarkDiscReplacing();
        Assert.True(controller.IsRunning);
        Assert.False(controller.IsSessionActive);
        controller.MarkSessionActive();
        Assert.True(controller.IsRunning);
        Assert.True(controller.IsSessionActive);
    }

    private static GameSessionStartContext CreateStartContext(
        GameSessionController controller,
        Recorder recorder,
        bool biosLoaded = true,
        bool moviePlayback = false,
        bool hasMachine = true,
        bool hasRunner = true,
        bool runnerRunning = false,
        bool showGameView = true,
        bool hasDiscPath = true)
    {
        return new GameSessionStartContext
        {
            BiosLoaded = biosLoaded,
            MoviePlaybackActive = moviePlayback,
            HasMachine = hasMachine,
            HasRunner = hasRunner,
            RunnerIsRunning = runnerRunning,
            ShowGameView = showGameView,
            HasDiscPath = hasDiscPath,
            ClearFocusAndEscape = recorder.Action("clear", controller),
            SyncInputAssists = recorder.Action("sync", controller),
            ResetGamepadHotkeys = recorder.Action("gamepad", controller),
            ResetIpcFault = recorder.Action("ipc", controller),
            ShowLoadingOverlay = recorder.Action("loading", controller),
            MarkAutoSaveIntervalStart = recorder.Action("interval", controller),
            ApplyGdbStubSettings = recorder.Action("gdb", controller),
            ResumeRunner = recorder.Action("resumeRunner", controller),
            StartRunner = recorder.Action("startRunner", controller),
            LogEmulationStarted = recorder.Action("logStarted", controller),
            ResetRuntimeCounters = recorder.Action("runtime", controller),
            StartPlaytime = recorder.Action("playtime", controller),
            SetPlayState = recorder.BoolAction("play", controller),
            ApplyDisplayRefreshRate = recorder.Action("displayRefresh", controller),
            ShowEmulationView = recorder.Action("showEmulation", controller),
            RequestRedraw = recorder.Action("redraw", controller),
        };
    }

    private static GameSessionPauseContext CreatePauseContext(
        GameSessionController controller,
        Recorder recorder,
        bool showLibrary)
    {
        return new GameSessionPauseContext
        {
            ShowLibrary = showLibrary,
            StopGdbStub = recorder.Action("stopGdb", controller),
            CancelFastForward = recorder.Action("cancelFF", controller),
            StopDisplayRefresh = recorder.Action("stopDisplay", controller),
            PauseRunner = recorder.Action("pauseRunner", controller),
            ResetFrameInterpolation = recorder.Action("resetInterpolation", controller),
            StopPlaytime = recorder.Action("stopPlaytime", controller),
            RefreshLibraryDecorations = recorder.Action("refreshLibrary", controller),
            FlushNvram = recorder.Action("flushNvram", controller),
            WriteAutoSavePause = recorder.Action("writeAutoSavePause", controller),
            LogEmulationPaused = recorder.Action("logPaused", controller),
            SetPlayState = recorder.BoolAction("play", controller),
            ShowLibraryView = recorder.Action("showLibrary", controller),
        };
    }

    private static GameSessionStopContext CreateStopContext(
        GameSessionController controller,
        Recorder recorder,
        bool hasNetplay,
        bool stopResult)
    {
        return new GameSessionStopContext
        {
            HasNetplay = hasNetplay,
            StopGdbStub = recorder.Action("stopGdb", controller),
            StopNetplayAsync = recorder.AsyncAction("stopNetplay", controller),
            ClearFocusAndEscape = recorder.Action("clear", controller),
            ResetGamepadHotkeys = recorder.Action("gamepad", controller),
            HideLoadingOverlay = recorder.Action("hideOverlay", controller),
            StopAudioRecording = recorder.Action("stopAudio", controller),
            StopGifRecording = recorder.Action("stopGif", controller),
            StopMp4Recording = recorder.Action("stopMp4", controller),
            StopMovie = recorder.Action("stopMovie", controller),
            StopInputRecording = recorder.Action("stopInput", controller),
            CancelFastForward = recorder.Action("cancelFF", controller),
            StopRunner = recorder.BoolFunc("stopRunner", controller, stopResult),
            ClearIpcLastStatus = recorder.Action("clearIpc", controller),
            StopPlaytime = recorder.Action("stopPlaytime", controller),
            RefreshLibraryDecorations = recorder.Action("refreshLibrary", controller),
            FlushNvram = recorder.Action("flushNvram", controller),
            ResetMachineAndAchievements = recorder.Action("resetMachine", controller),
            StopDisplayRefresh = recorder.Action("stopDisplay", controller),
            ResetRuntimeState = recorder.Action("resetRuntime", controller),
            SetPlayState = recorder.BoolAction("play", controller),
            ShowLibraryView = recorder.Action("showLibrary", controller),
            SetStoppedStatus = recorder.Action("status", controller),
            LogEmulationStopped = recorder.Action("logStopped", controller),
        };
    }

    private static GameSessionResetContext CreateResetContext(
        GameSessionController controller,
        Recorder recorder)
    {
        return new GameSessionResetContext
        {
            CancelFastForward = recorder.Action("cancelFF", controller),
            ResetMachineAndAchievements = recorder.Action("resetMachine", controller),
            SetResetStatus = recorder.Action("setStatus", controller),
            ShowResetOsd = recorder.Action("showOsd", controller),
            LogMachineReset = recorder.Action("logReset", controller),
        };
    }

    private sealed class Recorder
    {
        public List<string> Events { get; } = [];

        public string[] Names => Events
            .Select(entry => entry.Split('@', 2)[0].Split(':')[0])
            .ToArray();

        public Action Action(string name, GameSessionController controller)
        {
            return () => Events.Add($"{name}@{State(controller)}");
        }

        public Action<bool> BoolAction(string name, GameSessionController controller)
        {
            return value => Events.Add($"{name}:{(value ? "1" : "0")}@{State(controller)}");
        }

        public Func<Task> AsyncAction(string name, GameSessionController controller)
        {
            return () =>
            {
                Events.Add($"{name}@{State(controller)}");
                return Task.CompletedTask;
            };
        }

        public Func<bool> BoolFunc(
            string name,
            GameSessionController controller,
            bool result)
        {
            return () =>
            {
                Events.Add($"{name}@{State(controller)}");
                return result;
            };
        }

        private static string State(GameSessionController controller)
        {
            return $"{(controller.IsSessionActive ? "1" : "0")}/{(controller.IsRunning ? "1" : "0")}";
        }
    }
}
