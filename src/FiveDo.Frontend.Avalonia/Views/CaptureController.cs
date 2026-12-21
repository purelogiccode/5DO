using System;
using System.Globalization;
using System.IO;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Tas;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Action selected by a capture/recording start-stop gate.</summary>
internal enum CaptureAction
{
    /// <summary>Start the capture or recording.</summary>
    Start,

    /// <summary>Stop the active capture or recording.</summary>
    Stop,

    /// <summary>Refuse the request and optionally show a message.</summary>
    Refuse,
}

/// <summary>Structured result of a recording or screenshot gate decision.</summary>
/// <param name="Action">Selected action.</param>
/// <param name="Message">User-facing refusal message, when refused.</param>
/// <param name="ShowStatus">Whether the refusal should update the status line.</param>
/// <param name="ShowOsd">Whether the refusal should show a warning OSD.</param>
internal sealed record CaptureGate(
    CaptureAction Action,
    string Message = "",
    bool ShowStatus = false,
    bool ShowOsd = false)
{
    /// <summary>Gets the gate allowing a capture to start.</summary>
    public static CaptureGate AllowStart { get; } = new(CaptureAction.Start);

    /// <summary>Gets the gate requesting an active capture to stop.</summary>
    public static CaptureGate AllowStop { get; } = new(CaptureAction.Stop);

    /// <summary>Gets a value indicating whether the request was refused.</summary>
    public bool IsRefused => Action == CaptureAction.Refuse;

    /// <summary>Creates a refusal gate.</summary>
    /// <param name="message">User-facing message.</param>
    /// <param name="showStatus">Whether to update the status line.</param>
    /// <param name="showOsd">Whether to show a warning OSD.</param>
    /// <returns>A refusal gate.</returns>
    public static CaptureGate Refuse(string message, bool showStatus, bool showOsd)
    {
        return new CaptureGate(CaptureAction.Refuse, message, showStatus, showOsd);
    }
}

/// <summary>State captured when an active audio recording is detached for stop.</summary>
/// <param name="Recorder">Active WAV sink.</param>
/// <param name="Path">Destination path, when known.</param>
internal sealed record AudioRecordingSession(WavAudioSink Recorder, string? Path);

/// <summary>State captured when an active GIF recording is detached for stop.</summary>
/// <param name="Recorder">Active GIF recorder.</param>
/// <param name="Stream">Destination file stream.</param>
/// <param name="Path">Destination path, when known.</param>
/// <param name="PreviousFrameSkip">Frame-skip mode to restore after stopping.</param>
internal sealed record GifRecordingSession(
    GifRecorder Recorder,
    FileStream? Stream,
    string? Path,
    FrameSkipMode PreviousFrameSkip);

/// <summary>State captured when an active MP4 recording is detached for stop.</summary>
/// <param name="Recorder">Active MP4 recorder.</param>
/// <param name="Path">Destination path, when known.</param>
/// <param name="PreviousFrameSkip">Frame-skip mode to restore after stopping.</param>
internal sealed record Mp4RecordingSession(
    Mp4Recorder Recorder,
    string? Path,
    FrameSkipMode PreviousFrameSkip);

/// <summary>State captured when an active input recording is detached for stop.</summary>
/// <param name="Recorder">Active input recorder.</param>
/// <param name="Path">Destination path, when known.</param>
internal sealed record InputRecordingSession(InputRecorder Recorder, string? Path);

/// <summary>Movie recording/playback state detached atomically when stopping playback.</summary>
/// <param name="Recorder">Active movie recorder, if any.</param>
/// <param name="RecordingSource">Movie recording PBUS wrapper, if any.</param>
/// <param name="PlaybackSource">Movie playback PBUS source, if any.</param>
/// <param name="Playback">Movie being played, if any.</param>
/// <param name="RecordingPath">Destination movie path, if recording.</param>
/// <param name="StartState">Starting state snapshot captured for recording.</param>
/// <param name="StartFrame">Machine frame at recording start.</param>
internal sealed record MovieStopSession(
    MovieRecorder? Recorder,
    MovieRecordingPbusSource? RecordingSource,
    MoviePbusSource? PlaybackSource,
    Movie? Playback,
    string? RecordingPath,
    byte[]? StartState,
    long StartFrame);

/// <summary>Result of detecting that movie playback reached its final frame.</summary>
/// <param name="Movie">Movie that reached its boundary.</param>
/// <param name="Span">Expected emulated frame span.</param>
/// <param name="Played">Frames played since playback started.</param>
/// <param name="HasCompletionEvidence">Whether the header carries verification evidence.</param>
internal sealed record MoviePlaybackBoundary(
    Movie Movie,
    int Span,
    long Played,
    bool HasCompletionEvidence);

/// <summary>Progress snapshot for the movie playback status timer.</summary>
/// <param name="Playback">Active playback source.</param>
/// <param name="Span">Expected emulated frame span.</param>
/// <param name="Played">Frames played since playback started.</param>
/// <param name="Finished">Whether the playback source consumed every frame.</param>
internal sealed record MoviePlaybackProgress(
    MoviePbusSource Playback,
    int Span,
    long Played,
    bool Finished);

/// <summary>Resolved screenshot destination paths and format.</summary>
/// <param name="Path">Primary screenshot path.</param>
/// <param name="NativePath">Native-resolution sibling path.</param>
/// <param name="Format">Selected screenshot format.</param>
internal sealed record ScreenshotTarget(
    string Path,
    string NativePath,
    ScreenshotFormat Format);

/// <summary>
/// Owns capture recording state, recording start/stop gates, movie boundary/completion
/// decisions, and screenshot path/metadata decisions for the desktop shell.
/// </summary>
/// <remarks>
/// Dialogs, UI updates, and concrete machine/recorder I/O stay in <c>MainWindow</c>.
/// This controller owns the active session references and returns structured decisions and
/// detach snapshots so the window can execute them in the required order.
/// </remarks>
internal sealed class CaptureController
{
    private InputRecorder? _inputRecorder;
    private string? _inputRecordingPath;
    private GifRecorder? _gifRecorder;
    private FileStream? _gifStream;
    private string? _gifPath;
    private FrameSkipMode _gifPreviousFrameSkip;
    private Mp4Recorder? _mp4Recorder;
    private string? _mp4Path;
    private FrameSkipMode _mp4PreviousFrameSkip;
    private WavAudioSink? _audioRecorder;
    private string? _audioRecordingPath;
    private MovieRecorder? _movieRecorder;
    private MovieRecordingPbusSource? _movieRecordingSource;
    private MoviePbusSource? _moviePlaybackSource;
    private Movie? _moviePlayback;
    private string? _movieRecordingPath;
    private byte[]? _movieStartState;
    private long _movieStartFrame;
    private long _moviePlaybackStartFrame;
    private int _moviePlaybackFrameSpan;
    private int _moviePlaybackCompletionPosted;

    /// <summary>Gets the active WAV recording sink, if any.</summary>
    public WavAudioSink? AudioRecorder => _audioRecorder;

    /// <summary>Gets the active MP4 recorder, if any.</summary>
    public Mp4Recorder? Mp4Recorder => _mp4Recorder;

    /// <summary>Gets the active GIF recorder, if any.</summary>
    public GifRecorder? GifRecorder => _gifRecorder;

    /// <summary>Gets the active input recorder, if any.</summary>
    public InputRecorder? InputRecorder => _inputRecorder;

    /// <summary>Gets the active movie recorder, if any.</summary>
    public MovieRecorder? MovieRecorder => _movieRecorder;

    /// <summary>Gets the active movie recording PBUS source, if any.</summary>
    public MovieRecordingPbusSource? MovieRecordingSource => _movieRecordingSource;

    /// <summary>Gets the active movie playback PBUS source, if any.</summary>
    public MoviePbusSource? MoviePlaybackSource => _moviePlaybackSource;

    /// <summary>Gets the movie currently being played, if any.</summary>
    public Movie? MoviePlayback => _moviePlayback;

    /// <summary>Gets a value indicating whether audio is recording.</summary>
    public bool IsAudioRecording => _audioRecorder is not null;

    /// <summary>Gets a value indicating whether GIF recording is active.</summary>
    public bool IsGifRecording => _gifRecorder is not null;

    /// <summary>Gets a value indicating whether MP4 recording is active.</summary>
    public bool IsMp4Recording => _mp4Recorder is not null;

    /// <summary>Gets a value indicating whether input recording is active.</summary>
    public bool IsInputRecording => _inputRecorder is not null;

    /// <summary>Gets a value indicating whether movie recording is active.</summary>
    public bool IsMovieRecording => _movieRecorder is not null;

    /// <summary>Gets a value indicating whether a movie is being played.</summary>
    public bool IsMoviePlayback => _moviePlayback is not null;

    /// <summary>Gets a value indicating whether movie playback has completed verification posting.</summary>
    public bool IsMovieCompletionPosted => Volatile.Read(ref _moviePlaybackCompletionPosted) != 0;

    /// <summary>Gets a value indicating whether recording or playback blocks a movie restart.</summary>
    public bool HasMovieRecordingOrPlayback => _movieRecorder is not null || _moviePlaybackSource is not null;

    /// <summary>Decides whether toggling audio recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <returns>The gate decision.</returns>
    public CaptureGate PlanToggleAudio(bool hasMachine)
    {
        return PlanToggleAudio(hasMachine, IsAudioRecording);
    }

    /// <summary>Decides whether audio recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="audioRecording">Whether audio is already recording.</param>
    /// <returns>The gate decision.</returns>
    internal static CaptureGate PlanToggleAudio(bool hasMachine, bool audioRecording)
    {
        if (audioRecording)
        {
            return CaptureGate.AllowStop;
        }

        return hasMachine
            ? CaptureGate.AllowStart
            : CaptureGate.Refuse("Boot a disc before recording audio.", showStatus: false, showOsd: true);
    }

    /// <summary>Decides whether toggling GIF recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <returns>The gate decision.</returns>
    public CaptureGate PlanToggleGif(bool hasMachine)
    {
        return PlanToggleGif(hasMachine, IsGifRecording, IsMp4Recording);
    }

    /// <summary>Decides whether GIF recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="gifRecording">Whether GIF recording is already active.</param>
    /// <param name="mp4Recording">Whether MP4 recording is active.</param>
    /// <returns>The gate decision.</returns>
    internal static CaptureGate PlanToggleGif(bool hasMachine, bool gifRecording, bool mp4Recording)
    {
        if (gifRecording)
        {
            return CaptureGate.AllowStop;
        }

        if (mp4Recording)
        {
            return CaptureGate.Refuse("Stop MP4 recording first.", showStatus: false, showOsd: true);
        }

        return hasMachine
            ? CaptureGate.AllowStart
            : CaptureGate.Refuse("Boot a disc before recording.", showStatus: false, showOsd: true);
    }

    /// <summary>Decides whether toggling MP4 recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <returns>The gate decision.</returns>
    public CaptureGate PlanToggleMp4(bool hasMachine)
    {
        return PlanToggleMp4(hasMachine, IsMp4Recording, IsGifRecording);
    }

    /// <summary>Decides whether MP4 recording should start, stop, or refuse.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="mp4Recording">Whether MP4 recording is already active.</param>
    /// <param name="gifRecording">Whether GIF recording is active.</param>
    /// <returns>The gate decision.</returns>
    internal static CaptureGate PlanToggleMp4(bool hasMachine, bool mp4Recording, bool gifRecording)
    {
        if (mp4Recording)
        {
            return CaptureGate.AllowStop;
        }

        if (gifRecording)
        {
            return CaptureGate.Refuse("Stop GIF recording first.", showStatus: false, showOsd: true);
        }

        return hasMachine
            ? CaptureGate.AllowStart
            : CaptureGate.Refuse("Boot a disc before recording.", showStatus: false, showOsd: true);
    }

    /// <summary>Decides whether input recording may start.</summary>
    /// <param name="hardcoreBlocked">Whether RetroAchievements hardcore mode blocks the feature.</param>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="hasRunner">Whether a core runner is available.</param>
    /// <returns>The gate decision.</returns>
    public static CaptureGate PlanStartInputRecording(
        bool hardcoreBlocked,
        bool hasMachine,
        bool hasRunner)
    {
        if (hardcoreBlocked)
        {
            return CaptureGate.Refuse(
                "Input recording is disabled in RetroAchievements hardcore mode.",
                showStatus: true,
                showOsd: true);
        }

        if (!hasMachine || !hasRunner)
        {
            return CaptureGate.Refuse(
                "Open a 3DO BIOS before recording input.",
                showStatus: true,
                showOsd: false);
        }

        return CaptureGate.AllowStart;
    }

    /// <summary>Decides whether movie recording may start.</summary>
    /// <param name="hardcoreBlocked">Whether RetroAchievements hardcore mode blocks the feature.</param>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="hasRunner">Whether a core runner is available.</param>
    /// <param name="runAheadFrames">Current run-ahead depth.</param>
    /// <returns>The gate decision.</returns>
    public static CaptureGate PlanStartMovieRecording(
        bool hardcoreBlocked,
        bool hasMachine,
        bool hasRunner,
        int runAheadFrames)
    {
        if (hardcoreBlocked)
        {
            return CaptureGate.Refuse(
                "Movie recording is disabled in RetroAchievements hardcore mode.",
                showStatus: true,
                showOsd: true);
        }

        if (!hasMachine || !hasRunner)
        {
            return CaptureGate.Refuse(
                "Open a 3DO BIOS before recording a movie.",
                showStatus: true,
                showOsd: false);
        }

        if (runAheadFrames > 0)
        {
            return CaptureGate.Refuse(
                "Disable run-ahead before recording a deterministic movie.",
                showStatus: true,
                showOsd: true);
        }

        return CaptureGate.AllowStart;
    }

    /// <summary>Decides whether movie playback may start.</summary>
    /// <param name="hardcoreBlocked">Whether RetroAchievements hardcore mode blocks the feature.</param>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="hasRunner">Whether a core runner is available.</param>
    /// <param name="runAheadFrames">Current run-ahead depth.</param>
    /// <returns>The gate decision.</returns>
    public static CaptureGate PlanStartMoviePlayback(
        bool hardcoreBlocked,
        bool hasMachine,
        bool hasRunner,
        int runAheadFrames)
    {
        if (hardcoreBlocked)
        {
            return CaptureGate.Refuse(
                "Movie playback is disabled in RetroAchievements hardcore mode.",
                showStatus: true,
                showOsd: true);
        }

        if (!hasMachine || !hasRunner)
        {
            return CaptureGate.Refuse(
                "Open a 3DO BIOS before playing a movie.",
                showStatus: true,
                showOsd: false);
        }

        if (runAheadFrames > 0)
        {
            return CaptureGate.Refuse(
                "Disable run-ahead before playing a deterministic movie.",
                showStatus: true,
                showOsd: true);
        }

        return CaptureGate.AllowStart;
    }

    /// <summary>Decides whether a screenshot capture may proceed.</summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="quiet">Whether OSD feedback is suppressed.</param>
    /// <returns>The gate decision.</returns>
    public static CaptureGate PlanScreenshot(bool hasMachine, bool quiet)
    {
        if (hasMachine)
        {
            return CaptureGate.AllowStart;
        }

        return CaptureGate.Refuse(
            "Boot a disc before taking a screenshot.",
            showStatus: false,
            showOsd: !quiet);
    }

    /// <summary>Records the start of an audio recording session.</summary>
    /// <param name="recorder">Active WAV sink.</param>
    /// <param name="path">Destination path.</param>
    public void MarkAudioRecordingStarted(WavAudioSink recorder, string path)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _audioRecorder = recorder;
        _audioRecordingPath = path;
    }

    /// <summary>Clears audio recording state after a failed start.</summary>
    public void ClearAudioRecording()
    {
        _audioRecorder = null;
        _audioRecordingPath = null;
    }

    /// <summary>Detaches and clears active audio recording state for stop.</summary>
    /// <returns>The detached session, or <see langword="null"/> when not recording.</returns>
    public AudioRecordingSession? TakeAudioRecording()
    {
        if (_audioRecorder is null)
        {
            return null;
        }

        var session = new AudioRecordingSession(_audioRecorder, _audioRecordingPath);
        _audioRecorder = null;
        _audioRecordingPath = null;
        return session;
    }

    /// <summary>Restores audio recording state when sink detachment fails.</summary>
    /// <param name="session">Previously detached session.</param>
    public void RestoreAudioRecording(AudioRecordingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _audioRecorder = session.Recorder;
        _audioRecordingPath = session.Path;
    }

    /// <summary>Records the start of a GIF recording session.</summary>
    /// <param name="recorder">Active GIF recorder.</param>
    /// <param name="stream">Destination file stream.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="previousFrameSkip">Frame-skip mode to restore after stopping.</param>
    public void MarkGifRecordingStarted(
        GifRecorder recorder,
        FileStream? stream,
        string path,
        FrameSkipMode previousFrameSkip)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _gifRecorder = recorder;
        _gifStream = stream;
        _gifPath = path;
        _gifPreviousFrameSkip = previousFrameSkip;
    }

    /// <summary>Clears GIF recording state after a failed start.</summary>
    public void ClearGifRecording()
    {
        _gifRecorder = null;
        _gifStream = null;
        _gifPath = null;
    }

    /// <summary>Detaches and clears active GIF recording state for stop.</summary>
    /// <returns>The detached session, or <see langword="null"/> when not recording.</returns>
    public GifRecordingSession? TakeGifRecording()
    {
        if (_gifRecorder is null)
        {
            return null;
        }

        var session = new GifRecordingSession(
            _gifRecorder,
            _gifStream,
            _gifPath,
            _gifPreviousFrameSkip);
        _gifRecorder = null;
        _gifStream = null;
        _gifPath = null;
        return session;
    }

    /// <summary>Records the start of an MP4 recording session.</summary>
    /// <param name="recorder">Active MP4 recorder.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="previousFrameSkip">Frame-skip mode to restore after stopping.</param>
    public void MarkMp4RecordingStarted(
        Mp4Recorder recorder,
        string path,
        FrameSkipMode previousFrameSkip)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _mp4Recorder = recorder;
        _mp4Path = path;
        _mp4PreviousFrameSkip = previousFrameSkip;
    }

    /// <summary>Clears MP4 recording state after a failed start.</summary>
    public void ClearMp4Recording()
    {
        _mp4Recorder = null;
        _mp4Path = null;
    }

    /// <summary>Detaches and clears active MP4 recording state for stop.</summary>
    /// <returns>The detached session, or <see langword="null"/> when not recording.</returns>
    public Mp4RecordingSession? TakeMp4Recording()
    {
        if (_mp4Recorder is null)
        {
            return null;
        }

        var session = new Mp4RecordingSession(
            _mp4Recorder,
            _mp4Path,
            _mp4PreviousFrameSkip);
        _mp4Recorder = null;
        _mp4Path = null;
        return session;
    }

    /// <summary>Restores MP4 recording state when detachment or sink refresh fails.</summary>
    /// <param name="session">Previously detached session.</param>
    public void RestoreMp4Recording(Mp4RecordingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _mp4Recorder = session.Recorder;
        _mp4Path = session.Path;
    }

    /// <summary>Records the start of an input recording session.</summary>
    /// <param name="recorder">Active input recorder.</param>
    /// <param name="path">Destination path.</param>
    public void MarkInputRecordingStarted(InputRecorder recorder, string path)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _inputRecorder = recorder;
        _inputRecordingPath = path;
    }

    /// <summary>Detaches and clears active input recording state for stop.</summary>
    /// <returns>The detached session, or <see langword="null"/> when not recording.</returns>
    public InputRecordingSession? TakeInputRecording()
    {
        if (_inputRecorder is null)
        {
            return null;
        }

        var session = new InputRecordingSession(_inputRecorder, _inputRecordingPath);
        _inputRecorder = null;
        _inputRecordingPath = null;
        return session;
    }

    /// <summary>Records the start of a movie recording session.</summary>
    /// <param name="recorder">Active movie recorder.</param>
    /// <param name="path">Destination movie path.</param>
    public void MarkMovieRecordingStarted(MovieRecorder recorder, string path)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _movieRecorder = recorder;
        _movieRecordingPath = path;
    }

    /// <summary>Completes movie recording setup with the captured starting frame/state.</summary>
    /// <param name="startFrame">Machine frame at recording start.</param>
    /// <param name="startState">Serialized starting machine state, when available.</param>
    /// <param name="source">Recording PBUS source attached to the machine.</param>
    public void CompleteMovieRecordingStart(
        long startFrame,
        byte[]? startState,
        MovieRecordingPbusSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _movieStartFrame = startFrame;
        _movieStartState = startState;
        _movieRecordingSource = source;
    }

    /// <summary>Starts movie playback tracking.</summary>
    /// <param name="movie">Movie being played.</param>
    /// <param name="source">Playback PBUS source attached to the machine.</param>
    /// <param name="startFrame">Machine frame when playback began.</param>
    /// <param name="frameSpan">Expected emulated frame span.</param>
    public void StartMoviePlayback(
        Movie movie,
        MoviePbusSource source,
        long startFrame,
        int frameSpan)
    {
        ArgumentNullException.ThrowIfNull(movie);
        ArgumentNullException.ThrowIfNull(source);
        _moviePlaybackStartFrame = startFrame;
        _moviePlaybackFrameSpan = frameSpan;
        Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 0);
        _moviePlayback = movie;
        _moviePlaybackSource = source;
    }

    /// <summary>
    /// Atomically detaches movie recording and playback state so the window can detach
    /// the PBUS source, build a header from the machine, and save the recording.
    /// </summary>
    /// <returns>The detached movie state.</returns>
    public MovieStopSession TakeMovieForStop()
    {
        var session = new MovieStopSession(
            _movieRecorder,
            _movieRecordingSource,
            _moviePlaybackSource,
            _moviePlayback,
            _movieRecordingPath,
            _movieStartState,
            _movieStartFrame);
        _movieRecorder = null;
        _movieRecordingSource = null;
        _moviePlaybackSource = null;
        _moviePlayback = null;
        _movieRecordingPath = null;
        _movieStartState = null;
        _moviePlaybackStartFrame = 0;
        _moviePlaybackFrameSpan = 0;
        Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 0);
        return session;
    }

    /// <summary>
    /// Returns progress for the movie status timer, or <see langword="null"/> when no
    /// playback exists or completion was already posted.
    /// </summary>
    /// <param name="machineFrames">Current machine frame count.</param>
    /// <returns>The progress snapshot, or <see langword="null"/>.</returns>
    public MoviePlaybackProgress? GetMoviePlaybackProgress(long machineFrames)
    {
        MoviePbusSource? playback = _moviePlaybackSource;
        if (playback is null || Volatile.Read(ref _moviePlaybackCompletionPosted) != 0)
        {
            return null;
        }

        int span = _moviePlaybackFrameSpan > 0 ? _moviePlaybackFrameSpan : playback.FrameCount;
        long played = machineFrames - _moviePlaybackStartFrame;
        return new MoviePlaybackProgress(playback, span, played, playback.IsFinished);
    }

    /// <summary>
    /// Evaluates whether movie playback reached its boundary on the core thread and
    /// claims the one-time completion post.
    /// </summary>
    /// <param name="machineFrames">Current machine frame count on the core thread.</param>
    /// <returns>The boundary result when completion should be posted; otherwise <see langword="null"/>.</returns>
    public MoviePlaybackBoundary? EvaluateMoviePlaybackBoundary(long machineFrames)
    {
        MoviePbusSource? playback = _moviePlaybackSource;
        Movie? movie = _moviePlayback;
        if (playback is null
            || movie is null
            || Volatile.Read(ref _moviePlaybackCompletionPosted) != 0)
        {
            return null;
        }

        int span = _moviePlaybackFrameSpan > 0 ? _moviePlaybackFrameSpan : playback.FrameCount;
        long played = machineFrames - _moviePlaybackStartFrame;
        if (!playback.IsFinished || played < span)
        {
            return null;
        }

        if (Interlocked.Exchange(ref _moviePlaybackCompletionPosted, 1) != 0)
        {
            return null;
        }

        return new MoviePlaybackBoundary(
            movie,
            span,
            played,
            HasMovieCompletionEvidence(movie.Header));
    }

    /// <summary>Checks whether the playback still points at the supplied movie.</summary>
    /// <param name="movie">Movie from the completion callback.</param>
    /// <returns><see langword="true"/> when playback is still current.</returns>
    public bool IsCurrentMoviePlayback(Movie movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        return ReferenceEquals(_moviePlayback, movie) && _moviePlaybackSource is not null;
    }

    /// <summary>Returns whether a movie header carries final verification evidence.</summary>
    /// <param name="header">Movie metadata.</param>
    /// <returns><see langword="true"/> when any final evidence field is recorded.</returns>
    public static bool HasMovieCompletionEvidence(MovieHeader header)
    {
        ArgumentNullException.ThrowIfNull(header);
        return header.FinalFrameHash is not null
            || header.FinalProgramCounter is not null
            || header.FinalStateHash is not null;
    }

    /// <summary>Builds a unique screenshot target path and native sibling path.</summary>
    /// <param name="directory">Destination directory.</param>
    /// <param name="gameName">Game title used for the base name.</param>
    /// <param name="label">Optional capture label.</param>
    /// <param name="framesExecuted">Machine frame number embedded in the name.</param>
    /// <param name="format">Screenshot format.</param>
    /// <param name="now">Local timestamp used in the file name.</param>
    /// <returns>The resolved target paths and format.</returns>
    public static ScreenshotTarget BuildScreenshotTarget(
        string directory,
        string? gameName,
        string? label,
        long framesExecuted,
        ScreenshotFormat format,
        DateTime now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var name = string.IsNullOrWhiteSpace(gameName) ? "5do" : ScreenshotNaming.SanitizeFileName(gameName);
        var labelPart = string.IsNullOrWhiteSpace(label)
            ? string.Empty
            : $"-{ScreenshotNaming.SanitizeFileName(label)}";
        var stamp = now.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        var extension = format switch
        {
            ScreenshotFormat.Jpeg => ".jpg",
            ScreenshotFormat.Webp => ".webp",
            _ => ".png",
        };
        var baseName = $"{name}-{stamp}{labelPart}-f{framesExecuted:D6}";
        var path = ScreenshotNaming.ResolveUniquePath(directory, baseName, extension);
        return new ScreenshotTarget(
            path,
            ScreenshotNaming.GetNativeSibling(path),
            format);
    }

    /// <summary>Captures screenshot metadata from the effective settings and frame state.</summary>
    /// <param name="settings">Effective settings for the current game.</param>
    /// <param name="gameName">Game title.</param>
    /// <param name="gameId">Game ID.</param>
    /// <param name="frame">Emulated frame number.</param>
    /// <param name="activeDeinterlace">Active field-handling mode, or <see langword="null"/>.</param>
    /// <param name="woven">Whether the frame was woven from interlaced fields.</param>
    /// <returns>The metadata snapshot to save beside the screenshot.</returns>
    public static ScreenshotMetadata CaptureScreenshotMetadata(
        AppSettings settings,
        string gameName,
        string gameId,
        long frame,
        DeinterlaceMode? activeDeinterlace,
        bool woven)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ScreenshotMetadata.Capture(
            settings,
            gameName,
            gameId,
            frame,
            activeDeinterlace,
            woven);
    }
}
