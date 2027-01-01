using System;
using System.IO;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Tas;
using FiveDo.Video;

namespace FiveDo.Tests.Frontend;

public sealed class CaptureControllerTests
{
    [Fact]
    public void PlanToggleAudio_StopsWhenActiveAndRefusesWithoutMachine()
    {
        Assert.Equal(CaptureAction.Stop, CaptureController.PlanToggleAudio(hasMachine: false, audioRecording: true).Action);
        Assert.Equal(CaptureAction.Start, CaptureController.PlanToggleAudio(hasMachine: true, audioRecording: false).Action);

        CaptureGate refused = CaptureController.PlanToggleAudio(hasMachine: false, audioRecording: false);
        Assert.True(refused.IsRefused);
        Assert.Equal("Boot a disc before recording audio.", refused.Message);
        Assert.False(refused.ShowStatus);
        Assert.True(refused.ShowOsd);
    }

    [Fact]
    public void PlanToggleGif_HandlesStopConflictAndMissingMachine()
    {
        Assert.Equal(CaptureAction.Stop, CaptureController.PlanToggleGif(hasMachine: true, gifRecording: true, mp4Recording: true).Action);

        CaptureGate conflict = CaptureController.PlanToggleGif(hasMachine: true, gifRecording: false, mp4Recording: true);
        Assert.True(conflict.IsRefused);
        Assert.Equal("Stop MP4 recording first.", conflict.Message);
        Assert.False(conflict.ShowStatus);
        Assert.True(conflict.ShowOsd);

        CaptureGate noMachine = CaptureController.PlanToggleGif(hasMachine: false, gifRecording: false, mp4Recording: false);
        Assert.True(noMachine.IsRefused);
        Assert.Equal("Boot a disc before recording.", noMachine.Message);
        Assert.Equal(CaptureAction.Start, CaptureController.PlanToggleGif(hasMachine: true, gifRecording: false, mp4Recording: false).Action);
    }

    [Fact]
    public void PlanToggleMp4_HandlesStopConflictAndMissingMachine()
    {
        Assert.Equal(CaptureAction.Stop, CaptureController.PlanToggleMp4(hasMachine: true, mp4Recording: true, gifRecording: true).Action);

        CaptureGate conflict = CaptureController.PlanToggleMp4(hasMachine: true, mp4Recording: false, gifRecording: true);
        Assert.True(conflict.IsRefused);
        Assert.Equal("Stop GIF recording first.", conflict.Message);
        Assert.True(conflict.ShowOsd);

        CaptureGate noMachine = CaptureController.PlanToggleMp4(hasMachine: false, mp4Recording: false, gifRecording: false);
        Assert.True(noMachine.IsRefused);
        Assert.Equal("Boot a disc before recording.", noMachine.Message);
        Assert.Equal(CaptureAction.Start, CaptureController.PlanToggleMp4(hasMachine: true, mp4Recording: false, gifRecording: false).Action);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void PlanStartInputRecording_ReportsRefusals(bool hardcore, bool hasMachine, bool hasRunner)
    {
        CaptureGate gate = CaptureController.PlanStartInputRecording(hardcore, hasMachine, hasRunner);

        Assert.True(gate.IsRefused);
        if (hardcore)
        {
            Assert.Equal("Input recording is disabled in RetroAchievements hardcore mode.", gate.Message);
            Assert.True(gate.ShowStatus);
            Assert.True(gate.ShowOsd);
        }
        else
        {
            Assert.Equal("Open a 3DO BIOS before recording input.", gate.Message);
            Assert.True(gate.ShowStatus);
            Assert.False(gate.ShowOsd);
        }
    }

    [Fact]
    public void PlanStartMovieRecording_AndPlayback_ReportRefusals()
    {
        Assert.Equal(
            CaptureAction.Start,
            CaptureController.PlanStartMovieRecording(false, true, true, 0).Action);
        Assert.Equal(
            CaptureAction.Start,
            CaptureController.PlanStartMoviePlayback(false, true, true, 0).Action);

        CaptureGate recordingHardcore = CaptureController.PlanStartMovieRecording(true, true, true, 0);
        Assert.Equal("Movie recording is disabled in RetroAchievements hardcore mode.", recordingHardcore.Message);
        Assert.True(recordingHardcore.ShowStatus);
        Assert.True(recordingHardcore.ShowOsd);

        CaptureGate playbackHardcore = CaptureController.PlanStartMoviePlayback(true, true, true, 0);
        Assert.Equal("Movie playback is disabled in RetroAchievements hardcore mode.", playbackHardcore.Message);

        CaptureGate noMachine = CaptureController.PlanStartMovieRecording(false, false, true, 0);
        Assert.Equal("Open a 3DO BIOS before recording a movie.", noMachine.Message);
        Assert.True(noMachine.ShowStatus);
        Assert.False(noMachine.ShowOsd);

        CaptureGate playbackNoMachine = CaptureController.PlanStartMoviePlayback(false, true, false, 0);
        Assert.Equal("Open a 3DO BIOS before playing a movie.", playbackNoMachine.Message);

        CaptureGate runAhead = CaptureController.PlanStartMoviePlayback(false, true, true, 1);
        Assert.Equal("Disable run-ahead before playing a deterministic movie.", runAhead.Message);
        Assert.True(runAhead.ShowStatus);
        Assert.True(runAhead.ShowOsd);

        CaptureGate recordRunAhead = CaptureController.PlanStartMovieRecording(false, true, true, 2);
        Assert.Equal("Disable run-ahead before recording a deterministic movie.", recordRunAhead.Message);
    }

    [Fact]
    public void PlanScreenshot_RefusesWithoutMachineAndHonorsQuiet()
    {
        Assert.Equal(CaptureAction.Start, CaptureController.PlanScreenshot(hasMachine: true, quiet: false).Action);

        CaptureGate loud = CaptureController.PlanScreenshot(hasMachine: false, quiet: false);
        Assert.True(loud.IsRefused);
        Assert.Equal("Boot a disc before taking a screenshot.", loud.Message);
        Assert.False(loud.ShowStatus);
        Assert.True(loud.ShowOsd);

        CaptureGate quiet = CaptureController.PlanScreenshot(hasMachine: false, quiet: true);
        Assert.True(quiet.IsRefused);
        Assert.False(quiet.ShowStatus);
        Assert.False(quiet.ShowOsd);
    }

    [Fact]
    public void RecordingSessions_TrackDetachRestoreAndClearState()
    {
        using var directory = new TempDirectory();
        var controller = new CaptureController();

        string wavPath = Path.Combine(directory.Path, "capture.wav");
        var wav = new WavAudioSink(wavPath);
        try
        {
            controller.MarkAudioRecordingStarted(wav, wavPath);
            Assert.True(controller.IsAudioRecording);
            Assert.Equal(CaptureAction.Stop, controller.PlanToggleAudio(hasMachine: true).Action);

            AudioRecordingSession? audio = controller.TakeAudioRecording();
            Assert.NotNull(audio);
            Assert.Same(wav, audio.Recorder);
            Assert.Equal(wavPath, audio.Path);
            Assert.False(controller.IsAudioRecording);

            controller.RestoreAudioRecording(audio);
            Assert.True(controller.IsAudioRecording);
            controller.ClearAudioRecording();
            Assert.False(controller.IsAudioRecording);
            Assert.Null(controller.AudioRecorder);
        }
        finally
        {
            wav.Dispose();
        }

        string gifPath = Path.Combine(directory.Path, "capture.gif");
        var gifStream = new FileStream(gifPath, FileMode.Create, FileAccess.Write);
        var gif = new GifRecorder(gifStream, sourceFramesPerSecond: 60, targetFramesPerSecond: 30);
        try
        {
            controller.MarkGifRecordingStarted(gif, gifStream, gifPath, FrameSkipMode.OneInTwo);
            Assert.True(controller.IsGifRecording);
            Assert.Equal(CaptureAction.Stop, controller.PlanToggleGif(hasMachine: true).Action);

            GifRecordingSession? session = controller.TakeGifRecording();
            Assert.NotNull(session);
            Assert.Same(gif, session.Recorder);
            Assert.Same(gifStream, session.Stream);
            Assert.Equal(gifPath, session.Path);
            Assert.Equal(FrameSkipMode.OneInTwo, session.PreviousFrameSkip);
            Assert.False(controller.IsGifRecording);
            Assert.Null(controller.TakeGifRecording());
        }
        finally
        {
            gif.Dispose();
            gifStream.Dispose();
        }

        var input = new InputRecorder();
        string inputPath = Path.Combine(directory.Path, "capture-input.txt");
        controller.MarkInputRecordingStarted(input, inputPath);
        Assert.True(controller.IsInputRecording);
        InputRecordingSession? inputSession = controller.TakeInputRecording();
        Assert.NotNull(inputSession);
        Assert.Same(input, inputSession.Recorder);
        Assert.Equal(inputPath, inputSession.Path);
        Assert.False(controller.IsInputRecording);
        Assert.Null(controller.TakeInputRecording());
    }

    [Fact]
    public void MovieRecordingState_DetachesSnapshotAndClearsActiveState()
    {
        var controller = new CaptureController();
        var recorder = new MovieRecorder();
        recorder.Record([0x00, 0x48, 0x01, 0x80]);
        var source = new MovieRecordingPbusSource(new NullPbusSource(), recorder);

        controller.MarkMovieRecordingStarted(recorder, "movie.5domovie");
        controller.CompleteMovieRecordingStart(12, [1, 2, 3], source);

        Assert.True(controller.IsMovieRecording);
        Assert.True(controller.HasMovieRecordingOrPlayback);
        Assert.Same(recorder, controller.MovieRecorder);
        Assert.Same(source, controller.MovieRecordingSource);

        MovieStopSession session = controller.TakeMovieForStop();

        Assert.Same(recorder, session.Recorder);
        Assert.Same(source, session.RecordingSource);
        Assert.Equal("movie.5domovie", session.RecordingPath);
        Assert.Equal([1, 2, 3], session.StartState);
        Assert.Equal(12, session.StartFrame);
        Assert.False(controller.IsMovieRecording);
        Assert.False(controller.HasMovieRecordingOrPlayback);
        Assert.Null(controller.MovieRecorder);
        Assert.Null(controller.MovieRecordingSource);
        Assert.Null(controller.MoviePlayback);
        Assert.False(controller.IsMovieCompletionPosted);
    }

    [Fact]
    public void MoviePlaybackProgress_AndBoundary_DetectCompletionOnce()
    {
        var controller = new CaptureController();
        var header = new MovieHeader
        {
            FrameCount = 2,
            EmulatedFrames = 3,
            FinalFrameHash = 0x12345678,
        };
        var movie = new Movie(header, [[0x00, 0x48, 0x01, 0x80], [0x00, 0x48, 0x02, 0x80]]);
        var playback = new MoviePbusSource(movie);
        controller.StartMoviePlayback(movie, playback, startFrame: 10, frameSpan: 3);
        Assert.True(controller.IsMoviePlayback);

        MoviePlaybackProgress? early = controller.GetMoviePlaybackProgress(11);
        Assert.NotNull(early);
        Assert.Equal(1, early.Played);
        Assert.Equal(3, early.Span);
        Assert.False(early.Finished);
        Assert.Same(playback, early.Playback);
        Assert.Null(controller.EvaluateMoviePlaybackBoundary(12));

        var destination = new byte[16];
        playback.GetPbusData(destination);
        playback.GetPbusData(destination);
        Assert.True(playback.IsFinished);

        MoviePlaybackBoundary? boundary = controller.EvaluateMoviePlaybackBoundary(13);
        Assert.NotNull(boundary);
        Assert.Same(movie, boundary.Movie);
        Assert.Equal(3, boundary.Span);
        Assert.Equal(3, boundary.Played);
        Assert.True(boundary.HasCompletionEvidence);
        Assert.True(controller.IsMovieCompletionPosted);
        Assert.Null(controller.GetMoviePlaybackProgress(13));
        Assert.Null(controller.EvaluateMoviePlaybackBoundary(13));
        Assert.True(controller.IsCurrentMoviePlayback(movie));
        var other = new Movie(new MovieHeader { FrameCount = 2 }, movie.Frames);
        Assert.False(controller.IsCurrentMoviePlayback(other));

        MovieStopSession session = controller.TakeMovieForStop();
        Assert.Same(playback, session.PlaybackSource);
        Assert.Same(movie, session.Playback);
        Assert.False(controller.IsCurrentMoviePlayback(movie));
        Assert.Null(controller.GetMoviePlaybackProgress(13));
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(1u, null, null, true)]
    [InlineData(null, 2u, null, true)]
    [InlineData(null, null, 3u, true)]
    public void HasMovieCompletionEvidence_RequiresAnyFinalEvidence(
        uint? frameHash,
        uint? programCounter,
        uint? stateHash,
        bool expected)
    {
        var header = new MovieHeader
        {
            FinalFrameHash = frameHash,
            FinalProgramCounter = programCounter,
            FinalStateHash = stateHash,
        };

        Assert.Equal(expected, CaptureController.HasMovieCompletionEvidence(header));
    }

    [Fact]
    public void BuildScreenshotTarget_BuildsTimestampedPathsAndAvoidsCollisions()
    {
        using var directory = new TempDirectory();
        var now = new DateTime(2026, 1, 2, 3, 4, 5, 678);

        ScreenshotTarget first = CaptureController.BuildScreenshotTarget(
            directory.Path,
            "My Game",
            "Boss",
            framesExecuted: 42,
            ScreenshotFormat.Jpeg,
            now);

        Assert.Equal(ScreenshotFormat.Jpeg, first.Format);
        Assert.Equal(
            Path.Combine(directory.Path, "My Game-20260102-030405678-Boss-f000042.jpg"),
            first.Path);
        Assert.Equal(
            Path.Combine(directory.Path, "My Game-20260102-030405678-Boss-f000042-native.jpg"),
            first.NativePath);

        File.WriteAllBytes(first.Path, [1]);
        ScreenshotTarget second = CaptureController.BuildScreenshotTarget(
            directory.Path,
            "My Game",
            "Boss",
            framesExecuted: 42,
            ScreenshotFormat.Jpeg,
            now);
        Assert.EndsWith("-2.jpg", second.Path, StringComparison.Ordinal);
        Assert.EndsWith("-2-native.jpg", second.NativePath, StringComparison.Ordinal);

        ScreenshotTarget webpWithoutLabel = CaptureController.BuildScreenshotTarget(
            directory.Path,
            null,
            null,
            framesExecuted: 7,
            ScreenshotFormat.Webp,
            now);
        Assert.Equal(
            Path.Combine(directory.Path, "5do-20260102-030405678-f000007.webp"),
            webpWithoutLabel.Path);
    }

    [Fact]
    public void CaptureScreenshotMetadata_RecordsFrameAndFieldState()
    {
        var settings = new AppSettings { Deinterlace = DeinterlaceMode.Blend };

        ScreenshotMetadata metadata = CaptureController.CaptureScreenshotMetadata(
            settings,
            "Game",
            "ABCD1234",
            frame: 42,
            activeDeinterlace: DeinterlaceMode.Weave,
            woven: true);

        Assert.Equal("Game", metadata.GameName);
        Assert.Equal("ABCD1234", metadata.GameId);
        Assert.Equal(42, metadata.Frame);
        Assert.Equal(nameof(DeinterlaceMode.Weave), metadata.Deinterlace);
        Assert.True(metadata.Interlaced);
    }

    private sealed class NullPbusSource : IPbusSource
    {
        public int GetPbusData(Span<byte> destination)
        {
            return 0;
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-capture-controller-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
