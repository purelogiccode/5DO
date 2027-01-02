using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Host;
using FiveDo.Host.M2;
using FiveDo.Host.Osd;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Tas;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Diagnostics bundle export, input/movie recording and playback, audio/GIF/MP4 capture, and screenshots.
/// </summary>
public partial class MainWindow
{
    private void ApplyCaptureGate(CaptureGate gate)
    {
        if (gate.ShowStatus)
        {
            StatusText.Text = gate.Message;
        }

        if (gate.ShowOsd)
        {
            ShowOsd(gate.Message, OsdSeverity.Warning);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnDiagnosticsBundleAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(SaveDiagnosticsBundleAsync, "saving a diagnostics bundle");
    }

    private async Task SaveDiagnosticsBundleAsync()
    {
        var files = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save 5DO diagnostics bundle",
            SuggestedFileName = $"5do-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip",
            DefaultExtension = "zip",
            FileTypeChoices =
            [
                new FilePickerFileType("Zip archive") { Patterns = ["*.zip"] },
            ],
        }).ConfigureAwait(true);
        var path = files?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        string? statePath = null;
        string? framePath = null;
        string? hardwarePath = null;
        string? m2StatePath = null;
        string? m2ReportPath = null;
        string notes;
        try
        {
            if (_machine is not null)
            {
                var prefix = Path.Combine(Path.GetTempPath(), $"5do-diagnostics-{Guid.NewGuid():N}");
                statePath = prefix + ".state";
                framePath = prefix + ".png";
                hardwarePath = prefix + ".hardware.json";
                FiveDoMachine machine = _machine;
                _runner?.Invoke(() =>
                {
                    machine.SaveStateToFile(
                        statePath,
                        _gameId,
                        patchSetHash: _patchSetHash);
                    File.WriteAllText(
                        hardwarePath,
                        HardwareInspectorSnapshot.Capture(machine).ToJson(),
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                });
                SaveNativeScreenshot(framePath, ScreenshotFormat.Png);
                notes = $"game={_gameName}; id={_gameId}; running={_gameSession.IsRunning}; "
                    + $"frames={_machine?.FramesExecuted}; version={FiveDoVersion.Version}";
            }
            else if (IsM2Active && _m2Runner is not null && _m2Session is not null)
            {
                var prefix = Path.Combine(Path.GetTempPath(), $"5do-diagnostics-{Guid.NewGuid():N}");
                m2StatePath = prefix + ".m2state";
                m2ReportPath = prefix + ".m2.json";
                framePath = prefix + ".png";
                string saveRoot = _settings.ResolveSaveDirectory();
                string nvramDirectory = _m2NvramDirectory;
                M2InputConfig inputConfig = _m2InputProfile.Clone();
                M2LoadedMedia media = _m2Session.Media;
                M2DiagnosticsReport? report = null;
                _m2Runner.Invoke(machine =>
                {
                    M2StateFile.Save(m2StatePath, machine, _logger);
                    report = M2Diagnostics.Create(media, saveRoot, nvramDirectory, inputConfig, machine);
                });
                if (report is not null)
                {
                    File.WriteAllText(
                        m2ReportPath,
                        M2Diagnostics.ToJson(report),
                        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                }
                else
                {
                    m2ReportPath = null;
                }

                if (_m2Presenter is not null
                    && _m2Presenter.TryCopyFrame(out byte[] m2Pixels, out int m2Width, out int m2Height))
                {
                    PngDumper.WriteBgra(m2Pixels, m2Width, m2Height, framePath);
                }
                else
                {
                    framePath = null;
                }

                notes = $"game={_m2DisplayName}; id=M2_{_m2SetName}; m2=true; running={_m2Runner.IsRunning}; "
                    + $"frames={_m2Runner.Frames}; version={FiveDoVersion.Version}";
            }
            else
            {
                notes = $"running=false; version={FiveDoVersion.Version}";
            }

            DiagnosticsBundleResult result = DiagnosticsBundle.Create(
                path,
                new DiagnosticsBundleOptions
                {
                    SettingsPath = AppSettingsStore.DefaultPath,
                    LogDirectory = LogPaths.GetLogDirectory(),
                    StatePath = statePath,
                    FramePath = framePath,
                    HardwareSnapshotPath = hardwarePath,
                    M2ReportPath = m2ReportPath,
                    M2StatePath = m2StatePath,
                    Notes = notes,
                });
            StatusText.Text =
                $"Diagnostics bundle: {result.Path} ({result.Entries.Count} entries, {result.ScrubHits} scrubbed).";
            ShowOsd(
                $"Diagnostics bundle saved: {Path.GetFileName(result.Path)}",
                OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Host).Information(
                "Diagnostics bundle written: {Path} ({Entries} entries, {Scrubs} scrubs).",
                result.Path,
                result.Entries.Count,
                result.ScrubHits);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusText.Text = $"Diagnostics bundle failed: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Error(
                exception,
                "Diagnostics bundle failed.");
            ShowError("Diagnostics bundle", exception.Message);
        }
        finally
        {
            foreach (var temporary in new[]
            {
                statePath,
                framePath,
                hardwarePath,
                m2StatePath,
                m2ReportPath,
            })
            {
                if (string.IsNullOrWhiteSpace(temporary))
                {
                    continue;
                }

                try
                {
                    File.Delete(temporary);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Temporary evidence cleanup is best-effort.
                    _logger.ForCategory(LogCategory.Host).Debug(
                        exception,
                        "Temporary diagnostics file {Path} could not be removed.",
                        temporary);
                }
            }
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnMovieEditorAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowMovieEditorAsync, "showing the movie editor");
    }

    private async Task ShowMovieEditorAsync()
    {
        if (IsHardcoreBlocked("The movie editor"))
        {
            return;
        }

        var window = new MovieEditorWindow();
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnInputTimelineAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowInputTimelineAsync, "showing the input timeline");
    }

    private async Task ShowInputTimelineAsync()
    {
        if (IsHardcoreBlocked("The input timeline"))
        {
            return;
        }

        var window = new InputTimelineWindow();
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRecordAudioAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ToggleAudioRecordingAsync, "recording audio");
    }

    private async Task ToggleAudioRecordingAsync()
    {
        CaptureGate gate = _capture.PlanToggleAudio(_machine is not null);
        if (gate.Action == CaptureAction.Stop)
        {
            StopAudioRecording();
            return;
        }

        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return;
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : ScreenshotNaming.SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record audio",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.wav",
            DefaultExtension = "wav",
            FileTypeChoices =
            [
                new FilePickerFileType("WAV audio") { Patterns = ["*.wav"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        WavAudioSink? recorder = null;
        try
        {
            recorder = new WavAudioSink(path);
            _capture.MarkAudioRecordingStarted(recorder, path);
            UpdateAudioSink();
            RecordAudioMenuItem.Header = "Stop Audio Recording";
            StatusText.Text = $"Recording audio: {path}.";
            ShowOsd($"Recording audio: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Audio).Information("Audio recording started: {Path}.", path);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException)
        {
            _capture.ClearAudioRecording();
            recorder?.Dispose();
            RecordAudioMenuItem.Header = "Record Audio...";
            ShowError("Audio recording", exception.Message);
            _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Error(
                exception,
                "Audio recording failed to start.");
        }
    }

    private void StopAudioRecording()
    {
        AudioRecordingSession? session = _capture.TakeAudioRecording();
        if (session is null)
        {
            return;
        }

        try
        {
            UpdateAudioSink();
        }
        catch (InvalidOperationException exception)
        {
            // The core thread is stopping; keep the sink attached until it is safe to
            // detach rather than disposing a recorder that may still be in use.
            _capture.RestoreAudioRecording(session);
            _logger.ForCategory(LogCategory.Audio).WithoutBugReport().Warning(
                exception,
                "Audio recording could not be detached from the stopping core thread.");
            return;
        }

        WavAudioSink recorder = session.Recorder;
        long frames = recorder.SampleCount;
        recorder.Dispose();
        RecordAudioMenuItem.Header = "Record Audio...";
        if (session.Path is { } path)
        {
            var seconds = frames / (double)EmulatorConstants.SoundClock;
            StatusText.Text =
                $"Audio saved: {path} ({frames} samples, {seconds:F2} s).";
            ShowOsd($"Audio saved: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Audio).Information(
                "Audio recording saved: {Path} ({Frames} samples).",
                path,
                frames);
        }
    }

    private void UpdateAudioSink()
    {
        if (_runner is not null && _machine is not null && _runner.IsRunning)
        {
            _runner.Invoke(UpdateAudioSinkCore);
            return;
        }

        UpdateAudioSinkCore();
    }

    private void UpdateAudioSinkCore()
    {
        if (_machine is null)
        {
            return;
        }

        _machine.AudioSink = BuildAudioOutputSink();
    }

    private IAudioSink? BuildAudioOutputSink()
    {
        IAudioSink? live = _audioController.BuildLiveSink();
        IAudioSink? capture = _capture.AudioRecorder;
        if (_capture.Mp4Recorder is { } mp4Recorder)
        {
            capture = capture is null
                ? mp4Recorder.AudioSink
                : new TeeAudioSink(capture, mp4Recorder.AudioSink);
        }

        return capture is null
            ? live
            : new LiveCaptureAudioSink(live, capture);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRecordGifAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ToggleGifRecordingAsync, "recording a GIF");
    }

    private async Task ToggleGifRecordingAsync()
    {
        CaptureGate gate = _capture.PlanToggleGif(_machine is not null);
        if (gate.Action == CaptureAction.Stop)
        {
            StopGifRecording();
            return;
        }

        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return;
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : ScreenshotNaming.SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record GIF",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.gif",
            DefaultExtension = "gif",
            FileTypeChoices =
            [
                new FilePickerFileType("Animated GIF") { Patterns = ["*.gif"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (_machine is null)
        {
            return;
        }

        FiveDoMachine machine = _machine;
        CoreRunner? runner = _runner;
        FileStream? stream = null;
        GifRecorder? recorder = null;
        var previousFrameSkip = runner?.FrameSkip ?? _settings.FrameSkip;
        try
        {
            stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            recorder = new GifRecorder(
                stream,
                machine.FramesPerSecond,
                targetFramesPerSecond: _settings.ResolveGifFrameRate());
            _capture.MarkGifRecordingStarted(recorder, stream, path, previousFrameSkip);
            if (runner is not null)
            {
                runner.FrameSkip = FrameSkipMode.Off;
                if (!TryInvokeCore(() => machine.FrameSink = recorder))
                {
                    throw new InvalidOperationException("The core thread is still stopping.");
                }
            }
            else
            {
                machine.FrameSink = recorder;
            }

            RecordGifMenuItem.Header = "Stop GIF Recording";
            ShowOsd($"Recording GIF: {Path.GetFileName(path)}", OsdSeverity.Success);
            StatusText.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"Recording GIF: {path} ({recorder.CaptureFramesPerSecond:0.##} fps).");
            _logger.ForCategory(LogCategory.Video).Information(
                "GIF recording started: {Path} ({FramesPerSecond} fps).",
                path,
                recorder.CaptureFramesPerSecond);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException)
        {
            _capture.ClearGifRecording();
            if (runner is not null)
            {
                runner.FrameSkip = previousFrameSkip;
            }

            if (recorder is not null && ReferenceEquals(machine.FrameSink, recorder))
            {
                machine.FrameSink = null;
            }

            stream?.Dispose();
            RecordGifMenuItem.Header = "Record GIF...";
            ShowError("GIF recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "GIF recording failed to start.");
        }
    }

    private void StopGifRecording()
    {
        GifRecordingSession? session = _capture.TakeGifRecording();
        if (session is null)
        {
            return;
        }

        GifRecorder recorder = session.Recorder;
        FiveDoMachine? machine = _machine;
        if (machine is not null)
        {
            void DetachSink()
            {
                if (ReferenceEquals(machine.FrameSink, recorder))
                {
                    machine.FrameSink = null;
                }
            }

            if (_runner is null || !TryInvokeCore(DetachSink))
            {
                DetachSink();
            }
        }

        var completed = false;
        try
        {
            recorder.Complete();
            completed = true;
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            ShowError("GIF recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "GIF recording failed to finish.");
        }
        finally
        {
            session.Stream?.Dispose();
            if (_runner is not null)
            {
                _runner.FrameSkip = session.PreviousFrameSkip;
            }
        }

        RecordGifMenuItem.Header = "Record GIF...";
        if (completed && session.Path is { } path)
        {
            StatusText.Text = $"GIF saved: {path} ({recorder.CapturedFrames} frames, {recorder.Width}x{recorder.Height}).";
            ShowOsd($"GIF saved: {Path.GetFileName(path)}", OsdSeverity.Success);
            _logger.ForCategory(LogCategory.Video).Information(
                "GIF recording saved: {Path} ({Frames} frames).",
                path,
                recorder.CapturedFrames);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRecordMp4Async(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ToggleMp4RecordingAsync, "recording an MP4");
    }

    private async Task ToggleMp4RecordingAsync()
    {
        CaptureGate gate = _capture.PlanToggleMp4(_machine is not null);
        if (gate.Action == CaptureAction.Stop)
        {
            StopMp4Recording();
            return;
        }

        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return;
        }

        if (Mp4Recorder.FindFfmpeg() is null)
        {
            string? installed = await FfmpegInstallWindow.ShowAsync(this).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(installed))
            {
                return;
            }
        }

        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : ScreenshotNaming.SanitizeFileName(_gameName);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record MP4",
            SuggestedFileName = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.mp4",
            DefaultExtension = "mp4",
            FileTypeChoices =
            [
                new FilePickerFileType("MP4 video") { Patterns = ["*.mp4"] },
            ],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (_machine is null)
        {
            return;
        }

        FiveDoMachine machine = _machine;
        CoreRunner? runner = _runner;
        Mp4Recorder? recorder = null;
        var previousFrameSkip = runner?.FrameSkip ?? _settings.FrameSkip;
        try
        {
            RendererSettings presented = _settings.ToRendererSettings(_gameId);
            RendererSettings recordingRenderer = presented with
            {
                Aspect = AspectMode.Stretch,
                IntegerScale = false,
                FrameInterpolation = false,
                Vsync = false,
            };
            recorder = Mp4Recorder.Start(
                path,
                machine.FramesPerSecond,
                machine.RegionProfile.FieldRateNumerator,
                machine.RegionProfile.FieldRateDenominator,
                0,
                new VideoRecordingSettings
                {
                    Backend = _settings.ResolveMp4Backend(),
                    Quality = _settings.ResolveMp4Quality(),
                    Codec = _settings.ResolveMp4Codec(),
                    BitrateKbps = _settings.ResolveMp4BitrateKbps(),
                    Resolution = _settings.ResolveMp4Resolution(),
                    FrameRate = _settings.ResolveMp4FrameRate(),
                },
                rendererSettings: recordingRenderer,
                logger: _logger.ForCategory(LogCategory.Video));
            _capture.MarkMp4RecordingStarted(recorder, path, previousFrameSkip);
            Mp4Recorder startedRecorder = recorder;
            if (runner is not null)
            {
                runner.FrameSkip = FrameSkipMode.Off;
                runner.Invoke(() =>
                {
                    machine.FrameSink = startedRecorder;
                    UpdateAudioSinkCore();
                });
            }
            else
            {
                machine.FrameSink = startedRecorder;
                UpdateAudioSinkCore();
            }

            RecordMp4MenuItem.Header = "Stop MP4 Recording";
            if (recorder.FallbackReason is { } fallbackReason)
            {
                ShowOsd("GPU recording unavailable; using FFmpeg.", OsdSeverity.Warning);
                _logger.ForCategory(LogCategory.Video).Information(
                    "MP4 recording backend fell back to FFmpeg: {Reason}",
                    fallbackReason);
            }

            ShowOsd($"Recording MP4: {Path.GetFileName(path)}", OsdSeverity.Success);
            StatusText.Text = $"Recording MP4: {path} ({recorder.DescribeSettings()}).";
            _logger.ForCategory(LogCategory.Video).Information(
                "MP4 recording started: {Path} ({Settings}, backend {Backend}).",
                path,
                recorder.DescribeSettings(),
                recorder.Backend);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            _capture.ClearMp4Recording();
            void DetachSink()
            {
                if (machine.FrameSink is Mp4Recorder)
                {
                    machine.FrameSink = null;
                }
            }

            if (runner is not null)
            {
                if (!TryInvokeCore(DetachSink))
                {
                    DetachSink();
                }

                runner.FrameSkip = previousFrameSkip;
            }
            else
            {
                DetachSink();
            }

            recorder?.Dispose();
            RecordMp4MenuItem.Header = "Record MP4...";
            ShowError("MP4 recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "MP4 recording failed to start.");
        }
    }

    private void StopMp4Recording()
    {
        Mp4RecordingSession? session = _capture.TakeMp4Recording();
        if (session is null)
        {
            return;
        }

        Mp4Recorder recorder = session.Recorder;
        if (_machine is not null)
        {
            try
            {
                if (_runner is not null && _runner.IsRunning)
                {
                    _runner.Invoke(() =>
                    {
                        if (_machine.FrameSink is Mp4Recorder)
                        {
                            _machine.FrameSink = null;
                        }
                    });
                }
                else if (_machine.FrameSink is Mp4Recorder)
                {
                    _machine.FrameSink = null;
                }
            }
            catch (InvalidOperationException exception)
            {
                _capture.RestoreMp4Recording(session);
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    exception,
                    "MP4 recording could not be detached from the stopping core thread.");
                return;
            }
        }

        if (_runner is not null && _runner.IsRunning)
        {
            _runner.FrameSkip = session.PreviousFrameSkip;
        }

        try
        {
            UpdateAudioSink();
        }
        catch (InvalidOperationException exception)
        {
            _capture.RestoreMp4Recording(session);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "MP4 recording could not be detached from the stopping core thread.");
            return;
        }

        RecordMp4MenuItem.Header = "Record MP4...";
        string? path = session.Path;
        if (recorder.CapturedFrames == 0)
        {
            recorder.Dispose();
            StatusText.Text = "MP4 recording canceled; no frames were captured.";
            ShowOsd("MP4 recording canceled; no frames were captured.", OsdSeverity.Warning);
            return;
        }

        try
        {
            recorder.Complete();
            if (path is not null)
            {
                VideoRecordingStats stats = recorder.Stats;
                StatusText.Text =
                    $"MP4 saved: {path} ({recorder.CapturedFrames} frames, {recorder.Width}x{recorder.Height}, {recorder.Backend}, {stats.DroppedFrames} dropped).";
                ShowOsd($"MP4 saved: {Path.GetFileName(path)}", OsdSeverity.Success);
                _logger.ForCategory(LogCategory.Video).Information(
                    "MP4 recording saved: {Path} ({Frames} frames, {Width}x{Height}, backend {Backend}, encoder {Encoder}, dropped {Dropped}, max queue {MaxQueue}, submit avg {AverageSubmit:F3} ms max {MaxSubmit:F3} ms, encode avg {AverageEncode:F3} ms max {MaxEncode:F3} ms).",
                    path,
                    recorder.CapturedFrames,
                    recorder.Width,
                    recorder.Height,
                    recorder.Backend,
                    recorder.Encoder,
                    stats.DroppedFrames,
                    stats.MaxQueueDepth,
                    stats.AverageSubmitMilliseconds,
                    stats.MaxSubmitMilliseconds,
                    stats.AverageEncodeMilliseconds,
                    stats.MaxEncodeMilliseconds);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ShowError("MP4 recording", exception.Message);
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Error(
                exception,
                "MP4 recording failed to finish.");
        }
        finally
        {
            recorder.Dispose();
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnScreenshotGalleryAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(ShowScreenshotGalleryAsync, "showing the screenshot gallery");
    }

    private async Task ShowScreenshotGalleryAsync()
    {
        var window = new ScreenshotGalleryWindow(_settings.ResolveScreenshotDirectory());
        await window.ShowDialog(this).ConfigureAwait(true);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnScreenshot(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        CaptureScreenshot();
    }

    private void CaptureScreenshot()
    {
        CaptureScreenshot(label: null, quiet: false);
    }

    /// <summary>
    /// Captures a screenshot through the active presenter.
    /// </summary>
    /// <param name="label">Optional file-name label.</param>
    /// <param name="quiet">Suppresses the OSD and status line.</param>
    /// <param name="captured">Receives the written path; the OpenGL path calls it asynchronously.</param>
    /// <returns><see langword="true"/> when a capture was started or written.</returns>
    private bool CaptureScreenshot(string? label, bool quiet, Action<string>? captured = null)
    {
        if (IsM2Active)
        {
            _ = label;
            _ = captured;
            return CaptureM2Screenshot();
        }

        CaptureGate gate = CaptureController.PlanScreenshot(_machine is not null, quiet);
        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return false;
        }

        ScreenshotTarget target = CaptureController.BuildScreenshotTarget(
            _settings.ResolveScreenshotDirectory(),
            _gameName,
            label,
            _machine!.FramesExecuted,
            _settings.ScreenshotFormat,
            DateTime.Now);
        string path = target.Path;
        string nativePath = target.NativePath;
        ScreenshotFormat format = target.Format;
        if (_presentation.Direct3DPresenter && Direct3DVideo.TryCapture(out byte[]? direct3DPixels, out int direct3DWidth, out int direct3DHeight))
        {
            if (!TryWriteScreenshot(path, () => ScreenshotEncoder.WriteBgra(direct3DPixels, direct3DWidth, direct3DHeight, path, format)))
            {
                return false;
            }

            if (_settings.SaveNativeScreenshot)
            {
                SaveNativeScreenshot(nativePath, format);
            }

            ReportScreenshot(path, quiet: quiet);
            captured?.Invoke(path);
            return true;
        }

        if (_presentation.RendererKind == VideoRendererKind.OpenGl && Video.IsOpenGlAvailable && !_presentation.OpenGlDisabled)
        {
            Video.CaptureCompleted += OnCaptured;
            Video.RequestCapture();
            if (!quiet)
            {
                StatusText.Text = "Capturing screenshot...";
            }

            return true;

            void OnCaptured(object? sender, CaptureCompletedEventArgs e)
            {
                Video.CaptureCompleted -= OnCaptured;
                if (!TryWriteScreenshot(path, () => ScreenshotEncoder.WriteBgra(e.Pixels, e.Width, e.Height, path, format)))
                {
                    return;
                }

                if (_settings.SaveNativeScreenshot)
                {
                    SaveNativeScreenshot(nativePath, format);
                }

                ReportScreenshot(path, quiet: quiet);
                captured?.Invoke(path);
            }
        }

        if (SaveNativeScreenshot(path, format))
        {
            ReportScreenshot(path, fromCpuFrame: true, quiet: quiet);
            captured?.Invoke(path);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Writes a screenshot and its metadata, converting filesystem failures into an OSD
    /// warning instead of an unhandled UI-thread exception.
    /// </summary>
    private bool TryWriteScreenshot(string path, Action write)
    {
        try
        {
            write();
            WriteScreenshotMetadata(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            ReportScreenshotFailure(path, exception);
            return false;
        }
    }

    private void ReportScreenshot(string path, bool fromCpuFrame = false, bool quiet = false)
    {
        if (!quiet)
        {
            StatusText.Text = $"Screenshot: {path}";
            ShowOsd($"Screenshot: {Path.GetFileName(path)}", OsdSeverity.Success);
        }

        if (fromCpuFrame)
        {
            _logger.ForCategory(LogCategory.Host).Information(
                "Screenshot written from the CPU frame: {Path}.",
                path);
        }
        else
        {
            _logger.ForCategory(LogCategory.Host).Information("Screenshot written: {Path}.", path);
        }
    }

    private void ReportScreenshotFailure(string path, Exception exception)
    {
        StatusText.Text = $"Screenshot failed: {exception.Message}";
        ShowOsd("Screenshot could not be saved.", OsdSeverity.Warning);
        _logger.ForCategory(LogCategory.Host).WithoutBugReport().Error(
            exception,
            "Screenshot could not be written to {Path}.",
            path);
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRecordInput(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        if (RecordInputMenuItem.IsChecked)
        {
            StartInputRecording();
        }
        else
        {
            StopInputRecording(save: true);
        }
    }

    private void StartInputRecording()
    {
        CaptureGate gate = CaptureController.PlanStartInputRecording(
            IsRetroAchievementsHardcore,
            _machine is not null,
            _runner is not null);
        if (gate.IsRefused)
        {
            RecordInputMenuItem.IsChecked = false;
            ApplyCaptureGate(gate);
            return;
        }

        var directory = string.IsNullOrWhiteSpace(_settings.SaveDirectory)
            ? AppSettingsStore.DefaultDirectory
            : _settings.SaveDirectory;
        var name = string.IsNullOrWhiteSpace(_gameName) ? "5do" : ScreenshotNaming.SanitizeFileName(_gameName);
        var stamp = DateTime.Now.ToString(
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture);
        var path = Path.Combine(directory, $"{name}-{stamp}-input.txt");
        var recorder = new InputRecorder();
        _capture.MarkInputRecordingStarted(recorder, path);
        _input.FrameProvider = () => _machine?.FramesExecuted ?? 0;
        _input.Recorder = recorder;
        StatusText.Text = $"Recording input to {path}.";
        _logger.ForCategory(LogCategory.Input).Information(
            "Input recording started: {Path}.",
            path);
    }

    private void StopInputRecording(bool save)
    {
        _input.Recorder = null;
        _input.FrameProvider = null;
        InputRecordingSession? session = _capture.TakeInputRecording();
        RecordInputMenuItem.IsChecked = false;
        if (!save || session is null || session.Path is null)
        {
            return;
        }

        InputRecorder recorder = session.Recorder;
        var path = session.Path;
        try
        {
            recorder.Save(path);
            StatusText.Text = $"Input recorded: {path} ({recorder.Frames} frames, {recorder.EntryCount} entries).";
            _logger.ForCategory(LogCategory.Input).Information(
                "Input recording saved: {Path} ({Frames} frames, {Entries} entries).",
                path,
                recorder.Frames,
                recorder.EntryCount);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText.Text = $"Input recording could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Input).WithoutBugReport().Warning(
                exception,
                "Input recording save failed: {Path}.",
                path);
        }
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnRecordMovieAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(StartMovieRecordingAsync, "starting movie recording");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnPlayMovieAsync(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        AsyncEvent.Run(PlayMovieAsync, "playing a movie");
    }

    [SuppressMessage("ReSharper", "UnusedMember.Local", Justification = "Wired by MainWindow.axaml.")]
    private void OnStopMovie(object? sender, RoutedEventArgs e)
    {
        _ = e;
        _ = sender;
        StopMovie(save: true);
    }

    private async Task StartMovieRecordingAsync()
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop netplay before recording a movie.", OsdSeverity.Warning);
            return;
        }

        CaptureGate gate = CaptureController.PlanStartMovieRecording(
            IsRetroAchievementsHardcore,
            _machine is not null,
            _runner is not null,
            _runner?.RunAhead ?? 0);
        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return;
        }

        StopMovie(save: true);
        var suffix = _gameId.Length > 0
            ? _gameId[..Math.Min(8, _gameId.Length)]
            : "5do";
        var stamp = DateTime.Now.ToString(
            "yyyyMMdd-HHmmss",
            CultureInfo.InvariantCulture);
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Record 5DO Movie",
            SuggestedFileName = $"{ScreenshotNaming.SanitizeFileName(_gameName.Length > 0 ? _gameName : "5do")}-{suffix}-{stamp}.5domovie",
            DefaultExtension = "5domovie",
            FileTypeChoices = [new FilePickerFileType("5DO movie") { Patterns = ["*.5domovie"] }],
        }).ConfigureAwait(true);
        var path = file?.TryGetLocalPath();
        if (path is null)
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            return;
        }

        FiveDoMachine machine = _machine;
        var recorder = new MovieRecorder();
        _capture.MarkMovieRecordingStarted(recorder, path);
        if (!TryInvokeCore(() =>
        {
            long startFrame = machine.FramesExecuted;
            using var state = new MemoryStream();
            machine.SaveState(state, _gameId, patchSetHash: _patchSetHash);
            var source = new MovieRecordingPbusSource(_input, recorder);
            _capture.CompleteMovieRecordingStart(startFrame, state.ToArray(), source);
            SetPbusSource(source);
        }))
        {
            _capture.TakeMovieForStop();
            StopMovieMenuItem.IsEnabled = false;
            StatusText.Text = "Movie recording could not start while the core thread is stopping.";
            return;
        }

        StopMovieMenuItem.IsEnabled = true;
        StatusText.Text = _gameSession.IsRunning
            ? $"Recording movie to {path}."
            : $"Movie armed for {path}; start emulation to record.";
        _logger.ForCategory(LogCategory.Host).Information("Movie recording started: {Path}.", path);
    }

    private async Task PlayMovieAsync()
    {
        if (_netplay is not null)
        {
            ShowOsd("Stop netplay before playing a movie.", OsdSeverity.Warning);
            return;
        }

        CaptureGate gate = CaptureController.PlanStartMoviePlayback(
            IsRetroAchievementsHardcore,
            _machine is not null,
            _runner is not null,
            _runner?.RunAhead ?? 0);
        if (gate.IsRefused)
        {
            ApplyCaptureGate(gate);
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Play 5DO Movie",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("5DO movie") { Patterns = ["*.5domovie"] }],
        }).ConfigureAwait(true);
        var path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is null)
        {
            return;
        }

        Movie movie;
        try
        {
            movie = MovieFile.Load(path);
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or NotSupportedException
            or ArgumentException)
        {
            StatusText.Text = $"Movie could not be loaded: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Movie load failed: {Path}.",
                path);
            return;
        }

        StopMovie(save: true);
        if (_machine is null || _runner is null)
        {
            return;
        }

        FiveDoMachine machine = _machine;
        if (!string.Equals(
                movie.Header.PatchSetHash ?? string.Empty,
                _patchSetHash,
                StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd(
                "This movie was recorded with a different game patch set.",
                OsdSeverity.Warning);
        }

        if (!string.IsNullOrEmpty(movie.Header.GameId)
            && !string.IsNullOrEmpty(_gameId)
            && !string.Equals(movie.Header.GameId, _gameId, StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd("This movie was recorded for a different disc.", OsdSeverity.Warning);
        }

        if (!string.IsNullOrEmpty(movie.Header.BiosMd5)
            && !string.IsNullOrEmpty(_biosMd5)
            && !string.Equals(movie.Header.BiosMd5, _biosMd5, StringComparison.OrdinalIgnoreCase))
        {
            ShowOsd("This movie was recorded with a different BIOS.", OsdSeverity.Warning);
        }

        Exception? movieStateError = null;
        if (!TryInvokeCore(() =>
        {
            if (movie.State is not null)
            {
                try
                {
                    using var state = new MemoryStream(movie.State);
                    machine.LoadState(state, _gameId, _patchSetHash);
                    _capture.InputRecorder?.ResetTimeline(machine.FramesExecuted);
                    _input.Reset();
                    _achievements?.ResetRuntime();
                }
                catch (Exception exception) when (exception is InvalidStateException
                    or IOException
                    or InvalidDataException
                    or UnauthorizedAccessException
                    or ArgumentException
                    or NotSupportedException)
                {
                    movieStateError = exception;
                    return;
                }
            }

            var source = new MoviePbusSource(movie);
            _capture.StartMoviePlayback(
                movie,
                source,
                machine.FramesExecuted,
                movie.Header.EmulatedFrames ?? movie.FrameCount);
            SetPbusSource(source);
        }))
        {
            StatusText.Text = "Movie playback could not start while the core thread is stopping.";
            return;
        }

        if (movieStateError is null)
        {
            ResetFrameInterpolation();
            RefreshOverscanSettings();
            _presentation.Frames.ResetAutoCrop();
            _presentation.Frames.InvalidateGeometry();
        }

        if (movieStateError is not null)
        {
            StatusText.Text = $"Movie state could not be loaded: {movieStateError.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                movieStateError,
                "Movie state load failed: {Path}.",
                path);
            return;
        }

        StopMovieMenuItem.IsEnabled = true;
        if (!_gameSession.IsRunning)
        {
            StartEmulation(showGameView: true);
        }

        StatusText.Text = $"Playing movie {Path.GetFileName(path)} ({movie.FrameCount} frames).";
        _logger.ForCategory(LogCategory.Host).Information(
            "Movie playback started: {Path} ({Frames} frames).",
            path,
            movie.FrameCount);
    }

    private void StopMovie(bool save)
    {
        MovieStopSession session = _capture.TakeMovieForStop();
        MovieRecorder? recorder = session.Recorder;
        MoviePbusSource? playback = session.PlaybackSource;
        MovieRecordingPbusSource? recording = session.RecordingSource;
        var recordingPath = session.RecordingPath;
        byte[]? startState = session.StartState;
        var startFrame = session.StartFrame;
        StopMovieMenuItem.IsEnabled = false;

        void Detach()
        {
            if (_machine is not null
                && (ReferenceEquals(_machine.PbusSource, recording)
                    || ReferenceEquals(_machine.PbusSource, playback)))
            {
                SetPbusSource(_input);
            }
        }

        bool shouldSave = save && recorder is not null && recordingPath is not null && _machine is not null;
        if (shouldSave && recorder!.FrameCount == 0)
        {
            if (!TryInvokeCore(Detach))
            {
                Detach();
            }

            StatusText.Text = "Movie canceled; no frames were recorded.";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie recording canceled without frames: {Path}.",
                recordingPath!);
            return;
        }

        MovieHeader? header = null;
        void BuildHeader()
        {
            if (!shouldSave)
            {
                return;
            }

            header = new MovieHeader
            {
                GameName = _gameName.Length > 0 ? _gameName : null,
                GameId = _gameId.Length > 0 ? _gameId : null,
                DiscHash = _gameId.Length > 0 ? _gameId : null,
                DiscFile = string.IsNullOrWhiteSpace(_settings.DiscPath)
                    ? null
                    : Path.GetFileName(_settings.DiscPath),
                PatchSetHash = _patchSetHash.Length > 0 ? _patchSetHash : null,
                BiosMd5 = _biosMd5.Length > 0 ? _biosMd5 : null,
                BiosName = string.IsNullOrWhiteSpace(_settings.BiosPath)
                    ? null
                    : Path.GetFileNameWithoutExtension(_settings.BiosPath),
                StartFrame = startFrame,
                FrameCount = recorder!.FrameCount,
                EmulatedFrames = checked((int)(_machine!.FramesExecuted - startFrame)),
                FinalFrameHash = FrameHasher.Hash(_machine.Frame),
                FinalProgramCounter = _machine.Cpu.ProgramCounter,
                FinalStateHash = HashMachineState(_machine),
                HasState = startState is not null,
                Options = BuildMovieOptions(_machine),
            };
        }

        void Capture()
        {
            Detach();
            BuildHeader();
        }

        if (_machine is not null && (recording is not null || playback is not null))
        {
            if (!TryInvokeCore(Capture))
            {
                Detach();
                if (shouldSave)
                {
                    try
                    {
                        BuildHeader();
                    }
                    catch (Exception exception) when (exception is InvalidOperationException
                        or InvalidStateException
                        or InvalidDataException
                        or IOException
                        or UnauthorizedAccessException
                        or ArgumentException
                        or ObjectDisposedException)
                    {
                        StatusText.Text = $"Movie could not be finalized: {exception.Message}";
                        _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                            exception,
                            "Movie recording could not be finalized while the core thread was stopping.");
                    }
                }
            }
        }
        else if (shouldSave)
        {
            Capture();
        }

        if (!save || recorder is null || recordingPath is null || header is null)
        {
            return;
        }

        try
        {
            MovieFile.Save(recordingPath, recorder.Build(header, startState));
            StatusText.Text = $"Movie recorded: {recordingPath} ({recorder.FrameCount} frames).";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie recording saved: {Path} ({Frames} frames).",
                recordingPath,
                recorder.FrameCount);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException)
        {
            StatusText.Text = $"Movie could not be saved: {exception.Message}";
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Movie save failed: {Path}.",
                recordingPath);
        }
    }

    private void UpdateMovieStatus()
    {
        if (!_capture.IsMoviePlayback)
        {
            return;
        }

        if (_machine is null || _runner is null)
        {
            StopMovie(save: false);
            return;
        }

        MoviePlaybackProgress? progress = _capture.GetMoviePlaybackProgress(_machine.FramesExecuted);
        if (progress is null)
        {
            return;
        }

        if (progress.Played >= progress.Span && progress.Finished)
        {
            return;
        }

        MoviePbusSource playback = progress.Playback;
        ControllerState player1 = playback.CurrentControllers.Length > 0
            ? playback.CurrentControllers[0]
            : ControllerState.Empty;
        StatusText.Text =
            $"Movie {progress.Played}/{progress.Span}: "
            + $"{PbusDecoder.FormatButtons(player1)}";
    }

    private void CheckMoviePlaybackBoundaryOnCoreThread()
    {
        if (_machine is null || _runner is null)
        {
            return;
        }

        MoviePlaybackBoundary? boundary = _capture.EvaluateMoviePlaybackBoundary(_machine.FramesExecuted);
        if (boundary is null)
        {
            return;
        }

        Movie movie = boundary.Movie;
        MovieVerification? verification = null;
        if (boundary.HasCompletionEvidence)
        {
            try
            {
                MovieHeader header = movie.Header;
                uint? finalStateHash = header.FinalStateHash is null
                    ? null
                    : HashMachineState(_machine);
                verification = MovieVerifier.Verify(
                    header,
                    (int)Math.Clamp(boundary.Played, 0, int.MaxValue),
                    FrameHasher.Hash(_machine.Frame),
                    _machine.Cpu.ProgramCounter,
                    finalStateHash,
                    _patchSetHash);
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or ObjectDisposedException
                or IOException
                or ArgumentException)
            {
                _logger.ForCategory(LogCategory.Host).Debug(
                    exception,
                    "Movie playback verification could not run.");
            }
        }

        _runner.RequestPause();
        int capturedSpan = boundary.Span;
        Dispatcher.UIThread.Post(() => CompleteMoviePlayback(
            movie,
            capturedSpan,
            verification));
    }

    private void CompleteMoviePlayback(
        Movie movie,
        int span,
        MovieVerification? verification)
    {
        if (!_capture.IsCurrentMoviePlayback(movie))
        {
            return;
        }

        StopMovie(save: false);
        PauseEmulation(showLibrary: false);
        if (verification is null)
        {
            StatusText.Text = $"Movie finished ({span} frames; no completion evidence to verify).";
        }
        else if (verification.Ok)
        {
            StatusText.Text = $"Movie finished and verified ({span} frames).";
            _logger.ForCategory(LogCategory.Host).Information(
                "Movie playback verified: {Frames} frames.",
                span);
        }
        else
        {
            StatusText.Text = $"Movie finished with a mismatch: {verification.Summary}.";
            ShowOsd("Movie playback did not match its recorded evidence.", OsdSeverity.Warning);
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                "Movie playback verification failed: {Summary}.",
                verification.Summary);
        }
    }

    private static uint HashMachineState(FiveDoMachine machine)
    {
        using var stream = new MemoryStream();
        machine.SaveState(stream);
        return MovieHash.Fnv1a(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    private static Dictionary<string, string> BuildMovieOptions(FiveDoMachine machine)
    {
        EmulatorTuning tuning = machine.Tuning;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["profile"] = EmulationProfiles.Detect(tuning).ToString(),
            ["armTiming"] = tuning.ArmTiming.ToString(),
            ["clioTimers"] = tuning.ClioTimers.ToString(),
            ["celTiming"] = tuning.CelTiming.ToString(),
            ["cdromTiming"] = tuning.CdromTiming.ToString(),
            ["cdSpeed"] = tuning.CdSpeed.ToString(),
            ["memory"] = MemoryLayout.FormatCode(tuning.MemoryConfiguration),
            ["cpuClock"] = tuning.ArmClock.ToString(CultureInfo.InvariantCulture),
            ["randomSeed"] = tuning.RandomSeed?.ToString(CultureInfo.InvariantCulture) ?? "default",
            ["fixMode"] = $"0x{(uint)tuning.FixMode:x8}",
            ["highResolution"] = tuning.HighResolution.ToString(),
            ["trueHighResolution"] = tuning.TrueHighResolution.ToString(),
            ["operaDipir"] = tuning.OperaDipir.ToString(),
            ["operaSoftReset"] = tuning.OperaSoftReset.ToString(),
            ["swiHle"] = tuning.SwiHle.ToString(),
        };
    }

    private bool SaveNativeScreenshot(string path, ScreenshotFormat format)
    {
        if (_machine is null)
        {
            return false;
        }

        Exception? failure = null;
        void Capture()
        {
            try
            {
                VdlFrame source = _presentation.Frames.CropForCapture(_machine.Frame);

                var frame = new FrameBuffer(source.SourceWidth, source.SourceHeight);
                FrameAssembler.Assemble(source, frame, frame.Width, frame.Height);
                ScreenshotEncoder.Write(frame, path, format);
                WriteScreenshotMetadata(path);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or NotSupportedException)
            {
                failure = exception;
            }
        }

        if (!TryInvokeCore(Capture))
        {
            ReportScreenshotFailure(
                path,
                new InvalidOperationException("The core thread is still stopping."));
            return false;
        }

        if (failure is null)
        {
            return true;
        }

        ReportScreenshotFailure(path, failure);
        return false;
    }

    private void WriteScreenshotMetadata(string path)
    {
        try
        {
            var frame = _machine?.FramesExecuted ?? -1;
            DeinterlaceMode? mode = _machine?.Deinterlace;
            var woven = _machine?.IsWovenFrame ?? false;
            if (_runner is not null && _machine is not null)
            {
                _ = TryInvokeCore(() =>
                {
                    frame = _machine.FramesExecuted;
                    mode = _machine.Deinterlace;
                    woven = _machine.IsWovenFrame;
                });
            }

            CaptureController.CaptureScreenshotMetadata(
                    _settings.CreateEffectiveForGame(_gameId),
                    _gameName,
                    _gameId,
                    frame,
                    mode,
                    woven)
                .Save(path);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or InvalidOperationException)
        {
            _logger.ForCategory(LogCategory.Host).WithoutBugReport().Warning(
                exception,
                "Screenshot metadata could not be written for {Path}.",
                path);
        }
    }
}
