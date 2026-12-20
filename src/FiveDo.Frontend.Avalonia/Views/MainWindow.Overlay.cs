using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FiveDo.Achievements;
using FiveDo.Achievements.Models;
using FiveDo.Audio;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Donations;
using FiveDo.Diagnostics.Logging;
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Frontend.Avalonia.Controls;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Frontend.Avalonia.Localization;
using FiveDo.Frontend.Avalonia.ViewModels;
using FiveDo.Host;
using FiveDo.Host.Osd;
using FiveDo.Host.Presentation;
using FiveDo.Host.Rewind;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Tas;
using FiveDo.Video;
using FiveDo.Video.Vulkan;
using AvaloniaPixelFormat = Avalonia.Platform.PixelFormat;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>
/// Status overlay rendering, presentation cadence logging, and pointer/display toggles.
/// </summary>
public partial class MainWindow
{
    private void OnCoreStatus(CoreStatus status)
    {
        _ipcLastStatus = status;
        if (_gamepad?.ConsumeQuickMenuToggle() == true && _settings.QuickMenuEnabled)
        {
            ToggleQuickMenu();
        }

        ProcessGamepadHotkeys();

        if (_quickMenuOpen)
        {
            UpdateQuickMenuState();
        }

        if (status.RunAheadAutoDisabled && !_runAheadAutoDisabledShown)
        {
            _runAheadAutoDisabledShown = true;
            ShowOsd(
                "Run-ahead disabled automatically (frame budget or incompatible state).",
                OsdSeverity.Warning);
        }

        long presents = _displayPresents;
        _displayPresents = 0;
        long presentNow = Stopwatch.GetTimestamp();
        double presentSeconds = (presentNow - _presentRateStartTicks) / (double)Stopwatch.Frequency;
        _presentRateStartTicks = presentNow;
        var display = _displayRefresh.ConfiguredRefreshRate == AppSettings.DefaultDisplayRefreshRate && !_displayRefresh.VrrActive
            ? string.Empty
            : $"  display {(presentSeconds > 0 ? presents / presentSeconds : 0):F0} Hz"
                + (_displayRefresh.FrameInterpolationActive ? " interp" : _displayRefresh.VrrActive ? " vrr" : string.Empty);
        var skip = status.FrameSkipMode == FrameSkipMode.Off && status.FrameSkipCadence <= 1
            ? string.Empty
            : $" ({FrameSkipPolicy.Describe(status.FrameSkipMode, status.FrameSkipCadence)})";
        FpsText.Text = $"{status.FramesPerSecond,5:F1} fps{display}{skip}";
        if (OverlayPanel.IsVisible)
        {
            var gpu = _presentation.Direct3DPresenter
                ? Direct3DVideo.GpuMilliseconds
                : _presentation.VulkanPresenter ? VulkanVideo.GpuMilliseconds : Video.GpuMilliseconds;
            var present = _presentation.Direct3DPresenter
                ? Direct3DVideo.PresentMilliseconds
                : _presentation.VulkanPresenter ? VulkanVideo.PresentMilliseconds : Video.PresentMilliseconds;
            var timing = gpu is null
                ? $"present {present:F2} ms"
                : $"gpu {gpu.Value:F2} ms  present {present:F2} ms";
            ILiveAudioOutput? liveAudio = _audioController.Output;
            var audio = liveAudio is null
                ? string.Empty
                : $"  audio {liveAudio.LatencyMilliseconds:F0}ms {liveAudio.BufferedFrames}f q{liveAudio.QueuedBuffers} u{liveAudio.UnderrunBuffers} "
                    + $"d{liveAudio.SamplesDropped} {FormatAudioMeter(liveAudio.TakePeakLevel())}"
                    + (_audioController.TimeStretchSink is { StageLatencyMilliseconds: > 0 } stretch
                        ? $" st{stretch.StageLatencyMilliseconds:F0}ms"
                        : string.Empty);
            var shown = status.PresentedFramesPerSecond > 0 && status.PresentedFramesPerSecond < status.FramesPerSecond - 0.5
                ? $"  shown {status.PresentedFramesPerSecond:F1}"
                : string.Empty;
            var latency = status.LatencySamples > 0
                ? $"  in {status.InputLatencyMilliseconds:F1}/{status.InputLatencyMaxMilliseconds:F1}ms"
                : string.Empty;
            var latencyMode = status.RunAheadFrames > 0
                ? $"  ra{status.RunAheadFrames}"
                : status.RunAheadAutoDisabled ? "  ra-off" : string.Empty;
            if (status.FrameDelayFrames > 0)
            {
                latencyMode += $" fd{status.FrameDelayFrames}";
            }

            OverlayText.Text =
                $"{status.FramesPerSecond,5:F1}/{status.TargetFramesPerSecond:F2} fps{display}{shown}{skip}  "
                + $"{status.Cycles,6} cyc  PC 0x{status.ProgramCounter:x8}  {timing}{audio}{latency}{latencyMode}";

            double targetMilliseconds = status.TargetFramesPerSecond > 0
                ? 1000.0 / status.TargetFramesPerSecond
                : 1000.0 / 60.0;
            if (_presentCadence.TryGetSnapshot(targetMilliseconds, out PresentCadenceSnapshot cadence))
            {
                OverlayStatsText.Text =
                    $"p50 {cadence.P50Milliseconds,5:F2}  p95 {cadence.P95Milliseconds,5:F2}  "
                    + $"p99 {cadence.P99Milliseconds,5:F2}  max {cadence.Timing.MaxMs,5:F2} ms  "
                    + $"drop {cadence.DroppedFrames,2}  {cadence.Hertz:F1} Hz";
                if (_settings.ShowOverlayGraph)
                {
                    int sampleCount = _presentCadence.CopySamples(_overlaySamples);
                    OverlayGraph.SetSamples(
                        _overlaySamples.AsSpan(0, sampleCount),
                        targetMilliseconds);
                }

                if (_settings.ShowOverlayStages)
                {
                    var stageGpu = gpu is null ? string.Empty : $"gpu {gpu.Value,4:F2} ms  ";
                    var stageAudio = liveAudio is null
                        ? string.Empty
                        : $"  audio {liveAudio.LatencyMilliseconds,3:F0} ms q{liveAudio.QueuedBuffers} "
                            + $"u{liveAudio.UnderrunBuffers} d{liveAudio.SamplesDropped}";
                    OverlayStagesText.Text =
                        $"core {status.CoreMilliseconds,4:F2} ms  {stageGpu}present {present,4:F2} ms{stageAudio}";
                }
            }
            else
            {
                OverlayStatsText.Text = "collecting frame times...";
                OverlayStagesText.Text = string.Empty;
            }
        }

        if (InputDisplayPanel.IsVisible)
        {
            var disc = status.DiscPresent
                ? "disc"
                : status.TrayOpen ? "tray open" : "no disc";
            InputFrameText.Text =
                $"frame {status.Frames} · lag {status.LagFrames}"
                + (status.IsLagFrame ? " LAG" : string.Empty)
                + $" · skip {status.SkippedFrames} · {disc}";
            InputButtonsText.Text =
                $"P{status.InputPlayer} {PbusDecoder.FormatButtons(status.Player1)}";
        }

        LogPresentCadence(status);
    }

    private void LogPresentCadence(CoreStatus status)
    {
        long now = Stopwatch.GetTimestamp();
        if (_cadenceLogTimestamp == 0)
        {
            _cadenceLogTimestamp = now;
            return;
        }

        // Keep the diagnostic low-rate: one entry per ten seconds is enough to see
        // the cadence and input latency without flooding the log during gameplay.
        if (now - _cadenceLogTimestamp < Stopwatch.Frequency * 10)
        {
            return;
        }

        if (!_presentCadence.TryGetSnapshot(out PresentCadenceSnapshot cadence))
        {
            return;
        }

        _cadenceLogTimestamp = now;
        string input = status.LatencySamples > 0
            ? $"{status.InputLatencyMilliseconds:F1}/{status.InputLatencyMaxMilliseconds:F1} ms "
                + $"({status.LatencySamples} samples)"
            : "not sampled";
        _logger.ForCategory(LogCategory.Video).Information(
            "Display cadence: {Hertz:F2} Hz ({Mean:F2} ms mean, p50 {P50:F2}, p95 {P95:F2}, p99 {P99:F2}; {Samples} presents); configured {Configured} Hz; VRR {Vrr}; {Renderer}; input-to-submit {Input}.",
            cadence.Hertz,
            cadence.MeanMilliseconds,
            cadence.P50Milliseconds,
            cadence.P95Milliseconds,
            cadence.P99Milliseconds,
            cadence.Samples,
            _displayRefresh.ConfiguredRefreshRate,
            _displayRefresh.VrrActive,
            ActiveRendererName(),
            input);
        _presentCadence.Reset();
    }

    private string ActiveRendererName()
    {
        if (_presentation.Direct3DPresenter)
        {
            return "Direct3D 11";
        }

        if (_presentation.VulkanPresenter)
        {
            return "Vulkan";
        }

        if (_cpuSurface.IsActive)
        {
            return _presentation.CpuRenderer is VulkanOffscreenRenderer ? "Vulkan (Metal)" : "CPU";
        }

        return "OpenGL";
    }

    private void OnInputDisplayChanged(object? sender, RoutedEventArgs e)
    {
        SetInputDisplay(InputDisplayMenuItem.IsChecked);
    }

    private void ToggleInputDisplay()
    {
        SetInputDisplay(!_settings.ShowInputDisplay);
    }

    private void SetInputDisplay(bool enabled)
    {
        if (_settings.ShowInputDisplay == enabled)
        {
            InputDisplayMenuItem.IsChecked = enabled;
            InputDisplayPanel.IsVisible = enabled;
            return;
        }

        _settings.ShowInputDisplay = enabled;
        InputDisplayMenuItem.IsChecked = enabled;
        InputDisplayPanel.IsVisible = enabled;
        SettingsPersistence.Save(_settings);
        ShowOsd(enabled ? "Input display on." : "Input display off.");
    }

    private void OnOverlayChanged(object? sender, RoutedEventArgs e)
    {
        SetOverlayVisible(OverlayMenuItem.IsChecked);
    }

    private void SetOverlayVisible(bool enabled)
    {
        _settings.ShowOverlay = enabled;
        OverlayPanel.IsVisible = enabled;
        OverlayMenuItem.IsChecked = enabled;
        SettingsPersistence.Save(_settings);
        ShowOsd(enabled ? "Performance overlay on." : "Performance overlay off.");
    }

    private void ResetOverlayStatistics()
    {
        OverlayStatsText.Text = string.Empty;
        OverlayStagesText.Text = string.Empty;
        OverlayGraph.Clear();
    }

    private void ApplyOverlaySettings()
    {
        double opacity = double.IsFinite(_settings.OverlayOpacity)
            ? Math.Clamp(_settings.OverlayOpacity, AppSettings.MinOverlayOpacity, AppSettings.MaxOverlayOpacity)
            : 0.85;
        double scale = double.IsFinite(_settings.OverlayScale)
            ? Math.Clamp(_settings.OverlayScale, AppSettings.MinOverlayScale, AppSettings.MaxOverlayScale)
            : 1.0;
        OverlayPanel.Opacity = opacity;
        OverlayPanel.Margin = new Thickness(
            8 + _settings.OverlayOffsetX,
            8 + _settings.OverlayOffsetY,
            0,
            0);
        OverlayText.FontSize = 12 * scale;
        OverlayStatsText.FontSize = 11 * scale;
        OverlayStagesText.FontSize = 11 * scale;
        OverlayPanel.MaxWidth = 900 * scale;
        OverlayGraph.Width = 300 * scale;
        OverlayGraph.Height = 52 * scale;
        OverlayGraph.IsVisible = _settings.ShowOverlayGraph;
        OverlayStagesText.IsVisible = _settings.ShowOverlayStages;
    }

    private void OnOverlayPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(OverlayPanel).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _overlayDragging = true;
        _overlayDragStart = e.GetPosition(this);
        _overlayDragOffsetX = _settings.OverlayOffsetX;
        _overlayDragOffsetY = _settings.OverlayOffsetY;
        e.Pointer.Capture(OverlayPanel);
        e.Handled = true;
    }

    private void OnOverlayPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_overlayDragging)
        {
            return;
        }

        Point position = e.GetPosition(this);
        SetOverlayOffset(
            _overlayDragOffsetX + position.X - _overlayDragStart.X,
            _overlayDragOffsetY + position.Y - _overlayDragStart.Y);
        e.Handled = true;
    }

    private void OnOverlayPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_overlayDragging)
        {
            return;
        }

        _overlayDragging = false;
        e.Pointer.Capture(null);
        SettingsPersistence.Save(_settings);
        e.Handled = true;
    }

    private void OnOverlayPointerWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _settings.OverlayScale = Math.Clamp(
                _settings.OverlayScale + (e.Delta.Y * 0.05),
                AppSettings.MinOverlayScale,
                AppSettings.MaxOverlayScale);
        }
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _settings.OverlayOpacity = Math.Clamp(
                _settings.OverlayOpacity + (e.Delta.Y * 0.05),
                AppSettings.MinOverlayOpacity,
                AppSettings.MaxOverlayOpacity);
        }
        else
        {
            return;
        }

        ApplyOverlaySettings();
        SettingsPersistence.Save(_settings);
        e.Handled = true;
    }

    private void SetOverlayOffset(double x, double y)
    {
        double maxX = Math.Max(
            -8,
            VideoSurfaceHost.Bounds.Width - OverlayPanel.Bounds.Width - 8);
        double maxY = Math.Max(
            -8,
            VideoSurfaceHost.Bounds.Height - OverlayPanel.Bounds.Height - 8);
        _settings.OverlayOffsetX = Math.Clamp(x, -8, maxX);
        _settings.OverlayOffsetY = Math.Clamp(y, -8, maxY);
        OverlayPanel.Margin = new Thickness(
            8 + _settings.OverlayOffsetX,
            8 + _settings.OverlayOffsetY,
            0,
            0);
    }

    private string FormatAudioMeter(float level)
    {
        // Decay the displayed peak so the bar follows the music instead of flickering
        // with the buffer boundaries.
        _meterPeak = Math.Max(level, _meterPeak * 0.85f);
        var filled = Math.Clamp((int)MathF.Round(_meterPeak * 10f), 0, 10);
        return $"{new string('█', filled)}{new string('░', 10 - filled)} {_meterPeak:F2}";
    }
}
