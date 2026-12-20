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
/// Renderer selection, presenter fallbacks, frame submission, display refresh, and presentation settings.
/// </summary>
public partial class MainWindow
{
    private void SetRendererLabel(string label)
    {
        _presentation.RendererLabel = label;
        UpdateRendererText();
    }

    private void UpdateRendererText()
    {
        if (_presentation.RendererLabel.Length == 0)
        {
            return;
        }

        var filter = _settings.CreateEffectiveForGame(_gameId).ResolveFilter(_gameId);
        var filterText = _presentation.CpuRenderer switch
        {
            null => FormatVideoFilter(filter),
            VulkanOffscreenRenderer => $"{FormatVideoFilter(filter)} (GPU)",
            _ => filter switch
            {
                VideoFilter.Accurate or VideoFilter.Nearest => "Nearest (CPU)",
                VideoFilter.Bicubic => "Bicubic (CPU)",
                VideoFilter.Crt => "CRT (CPU)",
                VideoFilter.ArcadeCrt => "Arcade CRT (CPU)",
                VideoFilter.Mmpx => "MMPX (CPU)",
                _ => "Bilinear (CPU)",
            },
        };
        RendererText.Text = $"{_presentation.RendererLabel} · {filterText}";
    }

    private static string FormatVideoFilter(VideoFilter filter)
    {
        return filter switch
        {
            VideoFilter.Accurate => "Accurate",
            VideoFilter.Nearest => "Nearest",
            VideoFilter.SharpBilinear => "SharpBilinear",
            VideoFilter.Bicubic => "Bicubic",
            VideoFilter.Crt => "CRT",
            VideoFilter.ArcadeCrt => "Arcade CRT",
            VideoFilter.Xbr => "xBR",
            VideoFilter.Hqx => "HQx 2x",
            VideoFilter.Hqx3x => "HQx 3x",
            VideoFilter.Hqx4x => "HQx 4x",
            VideoFilter.Mmpx => "MMPX",
            VideoFilter.Fsr => "FSR 1.0",
            _ => filter.ToString(),
        };
    }

    private void OnOpenGlReady(object? sender, OpenGlReadyEventArgs e)
    {
        StopOpenGlRecoveryWatchdog();
        if (_presentation.RendererKind != VideoRendererKind.OpenGl || _presentation.VulkanPresenter || _presentation.Direct3DPresenter || _presentation.OpenGlDisabled)
        {
            return;
        }

        var capabilities = e.Capabilities;
        StopCpuFallback();
        SetRendererLabel($"{capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion}");
        StatusText.Text =
            $"{capabilities.Name} {capabilities.MajorVersion}.{capabilities.MinorVersion} renderer ready.";
        _logger.ForCategory(LogCategory.Video).Information(
            "OpenGL renderer ready: {Name} {Major}.{Minor} ({Api}), max texture {MaxTextureSize}.",
            capabilities.Name,
            capabilities.MajorVersion,
            capabilities.MinorVersion,
            capabilities.Api,
            capabilities.MaxTextureSize);
    }

    private void OnVulkanStarted(object? sender, EventArgs e)
    {
        if (_presentation.RendererKind != VideoRendererKind.Vulkan || !_presentation.VulkanPresenter)
        {
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            "Vulkan renderer ready: {Device}.",
            VulkanVideo.DeviceName);
        if (!_running)
        {
            StatusText.Text = "Vulkan renderer ready.";
        }
    }

    private void OnVulkanFailed(object? sender, VulkanFailedEventArgs e)
    {
        if (_presentation.RendererKind != VideoRendererKind.Vulkan || !_presentation.VulkanPresenter)
        {
            return;
        }

        var exception = e.Exception;
        _presentation.VulkanPresenter = false;
        VulkanVideo.Stop();
        VulkanVideo.IsVisible = false;
        if (OperatingSystem.IsMacOS())
        {
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The native Metal surface failed; falling back to the MoltenVK offscreen presenter.");
            StartCpuFallback(exception, allowGpuPresenters: true, allowNativeVulkan: false);
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            exception,
            "Vulkan surface failed; switching to OpenGL.");
        _presentation.RendererKind = VideoRendererKind.OpenGl;
        _presentation.OpenGlDisabled = false;
        Video.IsVisible = true;
        ReattachOpenGlSurface();
        SetRendererLabel("OpenGL");
        StatusText.Text = $"Vulkan unavailable ({exception.Message}); using OpenGL.";
    }

    private void OnDirect3DStarted(object? sender, EventArgs e)
    {
        if (_presentation.RendererKind != VideoRendererKind.Direct3D11 || !_presentation.Direct3DPresenter)
        {
            return;
        }

        _logger.ForCategory(LogCategory.Video).Information(
            "Direct3D 11 renderer ready: {Device}.",
            Direct3DVideo.DeviceName);
        if (!_running)
        {
            StatusText.Text = "Direct3D 11 renderer ready.";
        }
    }

    private void OnDirect3DFailed(object? sender, Direct3D11FailedEventArgs e)
    {
        if (_presentation.RendererKind != VideoRendererKind.Direct3D11 || !_presentation.Direct3DPresenter)
        {
            return;
        }

        var exception = e.Exception;
        // OpenGL is the fallback presenter, so this is a handled condition rather than
        // a defect report. The log still records the driver/shader error.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            exception,
            "Direct3D 11 surface failed; trying the OpenGL presenter.");
        _presentation.Direct3DPresenter = false;
        Direct3DVideo.Stop();
        Direct3DVideo.IsVisible = false;

        // OpenGL remains the default and the first fallback. If it also fails,
        // OnOpenGlFailed switches to the CPU presenter.
        _presentation.RendererKind = VideoRendererKind.OpenGl;
        _presentation.OpenGlDisabled = false;
        Video.IsVisible = true;
        ReattachOpenGlSurface();
        SetRendererLabel("OpenGL");
        StatusText.Text = $"Direct3D 11 unavailable ({exception.Message}); trying OpenGL.";
    }

    /// <summary>
    /// Stops using Avalonia's OpenGL surface after the compositor reports that it cannot
    /// allocate the control's framebuffer, and falls back to the CPU presenter.
    /// </summary>
    /// <param name="exception">Compositor failure to report.</param>
    internal void DisableOpenGlPresenter(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        StopOpenGlRecoveryWatchdog();
        if (Video.Parent is Panel parent)
        {
            // Removing the control tears down its GL context and stops the compositor
            // from retrying the framebuffer allocation that keeps failing. Detaching is
            // also what makes this safe to call when the control was only hidden (for
            // example after the software or Vulkan renderer was selected).
            parent.Children.Remove(Video);
            if (_presentation.RendererKind == VideoRendererKind.OpenGl)
            {
                // The fallback is handled, so it must not create a bug report on every
                // affected driver; the log still records the driver error.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    exception,
                    "The OpenGL surface could not allocate a framebuffer; switching to the CPU presenter.");
            }
        }

        _presentation.OpenGlDisabled = true;
        Video.IsVisible = false;
        if (_presentation.RendererKind == VideoRendererKind.OpenGl)
        {
            StartCpuFallback(exception);
        }
    }

    /// <summary>
    /// Handles a transient OpenGL context loss. Avalonia recreates the context for the
    /// next render pass, so the presenter is kept attached and a short watchdog checks
    /// that the renderer really comes back before falling back to the CPU presenter.
    /// </summary>
    /// <param name="sender">Video surface that lost its context.</param>
    /// <param name="e">Event arguments.</param>
    private void OnOpenGlLost(object? sender, EventArgs e)
    {
        if (_presentation.RendererKind != VideoRendererKind.OpenGl
            || _presentation.VulkanPresenter
            || _presentation.Direct3DPresenter
            || _presentation.OpenGlDisabled
            || _shuttingDown)
        {
            return;
        }

        // A context loss is an expected driver/compositor event (display mode change,
        // driver reset, remote session, hybrid-GPU switch) and Avalonia recovers from
        // it, so it must not create a bug report.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Information(
            "The OpenGL context was lost; waiting for the compositor to recreate it.");
        SetRendererLabel("OpenGL");
        StatusText.Text = "OpenGL context lost; recreating the renderer...";
        StartOpenGlRecoveryWatchdog();
    }

    private void StartOpenGlRecoveryWatchdog()
    {
        StopOpenGlRecoveryWatchdog();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            StopOpenGlRecoveryWatchdog();
            if (_shuttingDown || Video.IsOpenGlAvailable)
            {
                return;
            }

            var exception = new InvalidOperationException("The OpenGL context was not recreated by the compositor.");
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The OpenGL context was not recreated; falling back to the CPU presenter.");
            StartCpuFallback(exception);
        };
        _openGlRecoveryTimer = timer;
        timer.Start();
    }

    private void StopOpenGlRecoveryWatchdog()
    {
        _openGlRecoveryTimer?.Stop();
        _openGlRecoveryTimer = null;
    }

    private void OnOpenGlFailed(object? sender, OpenGlFailedEventArgs e)
    {
        StopOpenGlRecoveryWatchdog();
        if (_presentation.RendererKind != VideoRendererKind.OpenGl || _presentation.OpenGlDisabled)
        {
            return;
        }

        var exception = e.Exception;

        // The CPU presenter keeps emulation running, so this is a handled fallback,
        // not a bug. The log still records the driver error for diagnostics, but an
        // affected machine must not file a report on every launch.
        _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
            exception,
            "OpenGL unavailable; falling back to the CPU presenter.");
        StartCpuFallback(exception);
    }

    private VideoRendererKind ResolveRendererKind()
    {
        VideoRendererKind kind = Program.RequestedGlBackend switch
        {
            GlBackend.Vulkan => VideoRendererKind.Vulkan,
            GlBackend.Direct3D11 => OperatingSystem.IsWindows()
                ? VideoRendererKind.Direct3D11
                : VideoRendererKind.OpenGl,
            GlBackend.Software => VideoRendererKind.Software,
            GlBackend.Wgl or GlBackend.Angle => VideoRendererKind.OpenGl,
            _ => _settings.CreateEffectiveForGame(_gameId).Renderer,
        };
        return NormalizeRendererKind(kind);
    }

    /// <summary>
    /// Maps renderer kinds that cannot present on the current platform.
    /// </summary>
    /// <remarks>
    /// Avalonia's macOS backend has no OpenGL control, so macOS uses the native Metal
    /// surface (MoltenVK) through the same Vulkan video control Windows and Linux use.
    /// </remarks>
    private static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind)
    {
        VideoRendererKind normalized = NormalizeRendererKind(kind, OperatingSystem.IsMacOS());
        if (normalized != kind)
        {
            Program.Logger.Information(
                "macOS has no Avalonia OpenGL presenter; using the native Vulkan/MoltenVK surface.");
        }

        return normalized;
    }

    /// <summary>Returns whether a key event is the Alt+Enter fullscreen toggle.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="modifiers">Active key modifiers.</param>
    /// <returns><see langword="true"/> for Alt+Enter.</returns>
    internal static bool IsFullscreenShortcut(Key key, KeyModifiers modifiers)
    {
        return key == Key.Enter && modifiers.HasFlag(KeyModifiers.Alt);
    }

    /// <summary>
    /// Returns whether VRR should present each emulated field directly instead of
    /// re-presenting the latest frame from the compositor.
    /// </summary>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when source-paced VRR presentation is active.</returns>
    internal static bool UsesSourcePacedVrr(bool vrr, bool cpuFallback)
    {
        return vrr && !cpuFallback;
    }

    /// <summary>
    /// Returns whether presentation should follow the compositor animation-frame loop.
    /// </summary>
    /// <param name="rate">Configured display refresh rate; zero means match the compositor.</param>
    /// <param name="vrr">Whether adaptive-sync presentation is requested.</param>
    /// <param name="cpuFallback">Whether the CPU fallback owns the render loop.</param>
    /// <returns><see langword="true"/> when the compositor loop should be started.</returns>
    internal static bool UsesCompositorDisplayLoop(int rate, bool vrr, bool cpuFallback)
    {
        return !cpuFallback && !vrr && rate == 0;
    }

    /// <summary>Applies platform renderer constraints for a known operating system.</summary>
    /// <param name="kind">Requested renderer.</param>
    /// <param name="isMacOs">Whether the host is macOS.</param>
    /// <returns>The renderer to use.</returns>
    internal static VideoRendererKind NormalizeRendererKind(VideoRendererKind kind, bool isMacOs)
    {
        if (!isMacOs)
        {
            return kind;
        }

        return kind switch
        {
            VideoRendererKind.OpenGl => VideoRendererKind.Vulkan,
            VideoRendererKind.Direct3D11 => VideoRendererKind.Vulkan,
            _ => kind,
        };
    }

    private void ApplyRendererSelection()
    {
        var previousRenderer = _presentation.RendererKind;
        _presentation.RendererKind = ResolveRendererKind();
        RendererSettings presentationSettings = _settings.ToRendererSettings(_gameId);
        Video.Settings = presentationSettings;
        Direct3DVideo.Settings = presentationSettings;
        VulkanVideo.Settings = presentationSettings;
        if (_presentation.CpuRenderer is not null)
        {
            _presentation.CpuRenderer.Settings = presentationSettings;
        }

        if (_presentation.RendererKind == VideoRendererKind.OpenGl)
        {
            var hadCpuPresenter = _presentation.CpuRenderer is not null || _presentation.VulkanPresenter || _presentation.Direct3DPresenter;
            if (hadCpuPresenter)
            {
                StopCpuFallback();
            }

            _presentation.OpenGlDisabled = false;
            _presentation.VulkanPresenter = false;
            _presentation.Direct3DPresenter = false;
            VulkanVideo.IsVisible = false;
            Direct3DVideo.IsVisible = false;
            Video.IsVisible = true;
            if (previousRenderer != VideoRendererKind.OpenGl || hadCpuPresenter)
            {
                ReattachOpenGlSurface();
            }

            SetRendererLabel("OpenGL");
            StatusText.Text = "OpenGL renderer enabled.";
            _logger.ForCategory(LogCategory.Video).Information("OpenGL renderer enabled by settings.");
            return;
        }

        _presentation.OpenGlDisabled = true;
        Video.IsVisible = false;
        VulkanVideo.IsVisible = false;
        Direct3DVideo.IsVisible = false;
        if (_presentation.CpuRenderer is not null || _presentation.VulkanPresenter || _presentation.Direct3DPresenter)
        {
            StopCpuFallback(showVideo: false);
        }

        StartCpuFallback(new NotSupportedException(
            _presentation.RendererKind == VideoRendererKind.Vulkan
                ? "Vulkan renderer selected in settings."
                : _presentation.RendererKind == VideoRendererKind.Direct3D11
                    ? "Direct3D 11 renderer selected in settings."
                    : "Software renderer selected in settings."));
    }

    private void ReattachOpenGlSurface()
    {
        // OpenGlControlBase only creates its context when it is attached to the visual
        // tree. Reattach it when returning from the software/Vulkan presenter so a
        // previously hidden or failed surface is initialized again. A surface detached
        // by DisableOpenGlPresenter has no Parent, so reinsert into the known host grid.
        if (Video.Parent is Panel parent)
        {
            parent.Children.Remove(Video);
        }

        if (!VideoSurfaceHost.Children.Contains(Video))
        {
            VideoSurfaceHost.Children.Insert(0, Video);
        }

        _logger.ForCategory(LogCategory.Video).Information("OpenGL surface reattached.");
    }

    /// <summary>
    /// Creates the macOS fallback GPU presenter. The native Metal surface is preferred;
    /// when it cannot start, MoltenVK still renders offscreen and the shell copies the
    /// readback into the bitmap presenter.
    /// </summary>
    private ICpuFrameRenderer CreateMacVulkanPresenter(RendererSettings settings, int width, int height)
    {
        VulkanOffscreenRenderer? vulkan = null;
        try
        {
            vulkan = new VulkanOffscreenRenderer(_logger)
            {
                CaptureToFrame = true,
                Settings = settings,
            };
            vulkan.Initialize(width, height);
            return vulkan;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            vulkan?.Dispose();
            _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                exception,
                "The Vulkan/MoltenVK presenter is unavailable; using the CPU presenter.");
            return new CpuVideoRenderer { Settings = settings };
        }
    }

    private void StartCpuFallback(
        Exception exception,
        bool allowGpuPresenters = true,
        bool allowNativeVulkan = true)
    {
        StopOpenGlRecoveryWatchdog();
        if (_presentation.CpuRenderer is not null || _presentation.VulkanPresenter || _presentation.Direct3DPresenter || _shuttingDown)
        {
            return;
        }

        var sourceWidth = _machine?.Frame.SourceWidth > 0
            ? _machine.Frame.SourceWidth
            : EmulatorConstants.VideoWidth;
        var sourceHeight = _machine?.Frame.SourceHeight > 0
            ? _machine.Frame.SourceHeight
            : EmulatorConstants.VideoHeight;
        var (width, height) = ResolveOutputSize(sourceWidth, sourceHeight);
        RendererSettings rendererSettings = _settings.ToRendererSettings(_gameId);

        if (allowGpuPresenters && _presentation.RendererKind == VideoRendererKind.Direct3D11)
        {
            try
            {
                Direct3DVideo.Settings = rendererSettings;
                if (!Direct3DVideo.Start())
                {
                    throw new InvalidOperationException("The embedded Direct3D 11 surface is unavailable.");
                }

                _presentation.Direct3DPresenter = true;
                _presentation.VulkanPresenter = false;
                _presentation.CpuRenderer = null;
                _cpuSurface.Stop();
                CpuVideo.IsVisible = false;
                Video.IsVisible = false;
                VulkanVideo.IsVisible = false;
                Direct3DVideo.IsVisible = true;
                Direct3DVideo.SetPresentationVisible(EmulationView.IsVisible);
                SetRendererLabel("Direct3D 11");
                StatusText.Text = "Direct3D 11 renderer active.";
                if (Direct3DVideo.DeviceName is { } deviceName)
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Direct3D 11 renderer ready: {Device}.",
                        deviceName);
                }
                else
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Direct3D surface initializing; waiting for the control to attach.");
                }

                return;
            }
            catch (Exception direct3DException) when (direct3DException is not OutOfMemoryException)
            {
                Direct3DVideo.Stop();
                Direct3DVideo.IsVisible = false;
                // OpenGL is the fallback presenter, so this is a handled condition rather
                // than a defect report. The log still records the driver/shader error.
                _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                    direct3DException,
                    "Direct3D 11 is unavailable; trying OpenGL.");
                _presentation.RendererKind = VideoRendererKind.OpenGl;
                _presentation.OpenGlDisabled = false;
                Video.IsVisible = true;
                ReattachOpenGlSurface();
                SetRendererLabel("OpenGL");
                StatusText.Text = $"Direct3D 11 unavailable ({direct3DException.Message}); trying OpenGL.";
                return;
            }
        }

        if (allowGpuPresenters
            && _presentation.RendererKind == VideoRendererKind.Vulkan
            && (allowNativeVulkan || !OperatingSystem.IsMacOS()))
        {
            try
            {
                VulkanVideo.Settings = rendererSettings;
                if (!VulkanVideo.Start())
                {
                    throw new InvalidOperationException("The embedded Vulkan surface is unavailable.");
                }

                _presentation.VulkanPresenter = true;
                _presentation.Direct3DPresenter = false;
                _presentation.CpuRenderer = null;
                _cpuSurface.Stop();
                CpuVideo.IsVisible = false;
                Video.IsVisible = false;
                VulkanVideo.IsVisible = true;
                Direct3DVideo.IsVisible = false;
                VulkanVideo.SetPresentationVisible(EmulationView.IsVisible);
                SetRendererLabel("Vulkan");
                StatusText.Text = "Vulkan renderer active.";
                if (VulkanVideo.DeviceName is { } deviceName)
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Vulkan renderer ready: {Device}.",
                        deviceName);
                }
                else
                {
                    _logger.ForCategory(LogCategory.Video).Information(
                        "Vulkan surface initializing; waiting for the control to attach.");
                }

                return;
            }
            catch (Exception vulkanException) when (vulkanException is not OutOfMemoryException)
            {
                VulkanVideo.Stop();
                VulkanVideo.IsVisible = false;
                if (OperatingSystem.IsMacOS())
                {
                    // macOS has no Avalonia OpenGL presenter; keep MoltenVK, but fall
                    // back to its offscreen readback presenter instead of the CPU path.
                    _logger.ForCategory(LogCategory.Video).WithoutBugReport().Warning(
                        vulkanException,
                        "The native Metal surface is unavailable; using the MoltenVK offscreen presenter.");
                    StartCpuFallback(vulkanException, allowGpuPresenters, allowNativeVulkan: false);
                    return;
                }

                _logger.ForCategory(LogCategory.Video).Information(
                    vulkanException,
                    "Vulkan is unavailable; switching to OpenGL.");
                _presentation.RendererKind = VideoRendererKind.OpenGl;
                _presentation.OpenGlDisabled = false;
                Video.IsVisible = true;
                ReattachOpenGlSurface();
                SetRendererLabel("OpenGL");
                StatusText.Text = $"Vulkan unavailable ({vulkanException.Message}); trying OpenGL.";
                return;
            }
        }

        ICpuFrameRenderer renderer;
        if (allowGpuPresenters
            && OperatingSystem.IsMacOS()
            && _presentation.RendererKind == VideoRendererKind.Vulkan)
        {
            renderer = CreateMacVulkanPresenter(rendererSettings, width, height);
        }
        else
        {
            renderer = new CpuVideoRenderer { Settings = rendererSettings };
        }

        renderer.Initialize(width, height);
        _presentation.CpuRenderer = renderer;
        var vulkanOffscreen = renderer is VulkanOffscreenRenderer;
        _cpuSurface.Start(width, height);
        Video.IsVisible = false;
        VulkanVideo.IsVisible = false;
        Direct3DVideo.IsVisible = false;
        ApplyDisplayRefreshRate();
        if (vulkanOffscreen)
        {
            _logger.ForCategory(LogCategory.Video).Information(
                "Vulkan presenter active through MoltenVK ({Renderer}).",
                renderer.Capabilities.Name);
        }
        else
        {
            _logger.ForCategory(LogCategory.Video).Information(
                "CPU presenter active ({Reason}).",
                _presentation.RendererKind == VideoRendererKind.Software
                    ? "software renderer selected"
                    : exception.Message);
        }

        var softwareSelected = _presentation.RendererKind == VideoRendererKind.Software;
        var vulkanSelected = _presentation.RendererKind == VideoRendererKind.Vulkan;
        var direct3DSelected = _presentation.RendererKind == VideoRendererKind.Direct3D11;
        SetRendererLabel(
            vulkanOffscreen
                ? "Vulkan (Metal)"
                : softwareSelected
                    ? "Software (CPU)"
                    : "CPU fallback");
        StatusText.Text = vulkanOffscreen
            ? "Vulkan renderer active through MoltenVK (Metal)."
            : softwareSelected
                ? "Software renderer active (CPU)."
                : direct3DSelected
                    ? $"Direct3D 11 unavailable ({exception.Message}); using the CPU renderer."
                    : vulkanSelected
                        ? $"Vulkan unavailable ({exception.Message}); using the CPU renderer."
                        : $"OpenGL unavailable ({exception.Message}); using the CPU renderer.";
    }

    private void StopCpuFallback(bool showVideo = true)
    {
        var hadPresenter = _presentation.CpuRenderer is not null || _presentation.VulkanPresenter || _presentation.Direct3DPresenter;
        _cpuSurface.Stop();
        VulkanVideo.SetPresentationVisible(false);
        VulkanVideo.IsVisible = false;
        VulkanVideo.Stop();
        Direct3DVideo.SetPresentationVisible(false);
        Direct3DVideo.IsVisible = false;
        Direct3DVideo.Stop();
        Video.IsVisible = showVideo;
        _presentation.CpuRenderer?.Dispose();
        _presentation.CpuRenderer = null;
        _presentation.VulkanPresenter = false;
        _presentation.Direct3DPresenter = false;
        if (hadPresenter && showVideo)
        {
            _logger.ForCategory(LogCategory.Video).Information("OpenGL presenter restored.");
            ApplyDisplayRefreshRate();
        }
    }

    private void ApplyFieldHandling(DeinterlaceMode mode)
    {
        if (_machine is null)
        {
            return;
        }

        if (_runner is null)
        {
            _machine.Deinterlace = mode;
            return;
        }

        // The mode setter discards the retained field, so run it on the core thread.
        _runner.Invoke(() => _machine.Deinterlace = mode);
    }

    private void SubmitFrameToActiveRenderer(VdlFrame frame)
    {
        _presentation.Frames.Submit(frame, presented =>
        {
            if (_waitingForFirstFrame
                && !_firstVisibleFrameSubmitted
                && HasVisibleContent(presented))
            {
                _firstVisibleFrameSubmitted = true;
                _logger.Debug("First visible frame submitted while loading.");
            }

            if (_presentation.Direct3DPresenter)
            {
                Direct3DVideo.SubmitFrame(presented);
            }
            else if (_presentation.VulkanPresenter)
            {
                VulkanVideo.SubmitFrame(presented);
            }
            else
            {
                Video.SubmitFrame(presented);
            }
        });
    }

    private void RefreshOverscanSettings()
    {
        // A per-game profile (including an explicit zero crop) is the manual override;
        // without one, a curated per-game recommendation applies while AutoGameFixes is on.
        bool manualOverscanSet = _settings.TryResolveManualCrop(_gameId, out CropInsets manualOverscan);
        _presentation.Frames.Configure(
            autoCropEnabled: _settings.AutoCrop,
            manualCropSet: manualOverscanSet,
            manualCrop: manualOverscan,
            highResolution: _machine?.Compatibility.HighResolution == true);
    }

    internal static CropInsets ScaleManualOverscan(CropInsets crop, bool highResolution)
    {
        return PresentationFramePipeline.ScaleManualOverscan(crop, highResolution);
    }

    private void ApplyVideoPresentationSettings()
    {
        RefreshOverscanSettings();
        int border = Math.Clamp(_settings.VideoBorderPixels, 0, 64);
        Color color;
        try
        {
            color = Color.Parse(_settings.ResolveVoidAreaColor());
        }
        catch (FormatException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The configured void-area color could not be parsed; using the default.");
            color = Color.Parse(AppSettings.DefaultVoidAreaColor);
        }

        IBrush brush = CreateVoidBrush(color, _settings.ResolveVoidAreaPattern());
        VideoFrameBorder.Padding = new Thickness(border);
        VideoFrameBorder.Background = brush;
        VideoHost.Background = brush;
    }

    internal static IBrush CreateVoidBrush(Color color, VoidPattern pattern)
    {
        if (pattern == VoidPattern.Solid)
        {
            return new SolidColorBrush(color);
        }

        Color accent = Color.FromArgb(
            color.A,
            (byte)Math.Min(255, color.R + 28),
            (byte)Math.Min(255, color.G + 28),
            (byte)Math.Min(255, color.B + 28));
        var tileSize = pattern == VoidPattern.FourDO ? 32 : 16;
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing
        {
            Brush = new SolidColorBrush(color),
            Geometry = new RectangleGeometry(new Rect(0, 0, tileSize, tileSize)),
        });

        switch (pattern)
        {
            case VoidPattern.Checker:
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = new GeometryGroup
                    {
                        Children =
                        {
                            new RectangleGeometry(new Rect(0, 0, 8, 8)),
                            new RectangleGeometry(new Rect(8, 8, 8, 8)),
                        },
                    },
                });
                break;

            case VoidPattern.Grid:
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = new GeometryGroup
                    {
                        Children =
                        {
                            new RectangleGeometry(new Rect(0, 0, 16, 1)),
                            new RectangleGeometry(new Rect(0, 0, 1, 16)),
                        },
                    },
                });
                break;

            case VoidPattern.Scanline:
                var lines = new GeometryGroup();
                for (var y = 0; y < 16; y += 4)
                {
                    lines.Children.Add(new RectangleGeometry(new Rect(0, y, 16, 1)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new SolidColorBrush(accent),
                    Geometry = lines,
                });
                break;

            case VoidPattern.FourDO:
                // 4DO's backdrop is a diagonal blue gradient; derive it from the void color
                // so a custom background still tints the pattern.
                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 0),
                            new GradientStop(Color.FromArgb(96, 0x3A, 0x6E, 0xA5), 0.55),
                            new GradientStop(Color.FromArgb(160, 0x1B, 0x3A, 0x5C), 1),
                        },
                    },
                    Geometry = new RectangleGeometry(new Rect(0, 0, 32, 32)),
                });
                break;

            case VoidPattern.Bumps:
                var bumps = new GeometryGroup();
                foreach (var (x, y) in new[] { (4, 4), (12, 4), (4, 12), (12, 12) })
                {
                    bumps.Children.Add(new EllipseGeometry(new Rect(x - 3, y - 3, 6, 6)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(90, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.5),
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                        },
                    },
                    Geometry = bumps,
                });
                break;

            case VoidPattern.Metal:
                var streaks = new GeometryGroup();
                for (var y = 0; y < 16; y += 2)
                {
                    streaks.Children.Add(new RectangleGeometry(new Rect(0, y, 16, 1)));
                }

                drawing.Children.Add(new GeometryDrawing
                {
                    Brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(70, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb(12, 255, 255, 255), 0.35),
                            new GradientStop(Color.FromArgb(40, 0, 0, 0), 0.7),
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                        },
                    },
                    Geometry = streaks,
                });
                break;
        }

        return new DrawingBrush
        {
            Drawing = drawing,
            TileMode = TileMode.Tile,
            DestinationRect = new RelativeRect(0, 0, tileSize, tileSize, RelativeUnit.Absolute),
            Stretch = Stretch.None,
        };
    }

    private void OnFramePresented(object? sender, FramePresentedEventArgs e)
    {
        RecordPresentedFrame();
    }

    private void RecordPresentedFrame()
    {
        if (_waitingForFirstFrame && _firstVisibleFrameSubmitted)
        {
            HideLoadingOverlay();
        }

        _displayPresents++;
        _presentCadence.Add(Stopwatch.GetTimestamp());
    }

    private static bool HasVisibleContent(VdlFrame frame)
    {
        int width = Math.Clamp(frame.SourceWidth, 0, VdlLine.MaxPixels);
        int height = Math.Clamp(frame.SourceHeight, 0, VdlFrame.MaxLines);
        for (var line = 0; line < height; line += 2)
        {
            VdlLine sourceLine = frame[line];
            Span<ushort> pixels = sourceLine.PixelBuffer;
            for (var x = 0; x < width; x += 2)
            {
                FrameAssembler.ExpandPixel(sourceLine, pixels[x], out byte red, out byte green, out byte blue);
                if (red > 0x08 || green > 0x08 || blue > 0x08)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Applies the configured presentation refresh rate.
    /// </summary>
    /// <remarks>
    /// The default 60 Hz leaves the render-on-demand path untouched. Higher rates
    /// re-present the latest mailbox frame on a timer so the swap chain runs at the
    /// requested rate even though the 3DO only produces 60 fields per second. Zero
    /// follows the compositor's animation frames instead of a fixed interval. VRR takes
    /// precedence over both: it presents each new emulated field and does not start a
    /// re-presentation loop.
    /// </remarks>
    private void ApplyDisplayRefreshRate()
    {
        StopDisplayRefresh();
        _frameInterpolationActive = false;

        AppSettings effective = _settings.CreateEffectiveForGame(_gameId);
        int rate;
        try
        {
            rate = effective.ResolveDisplayRefreshRate();
        }
        catch (ArgumentOutOfRangeException exception)
        {
            _logger.ForCategory(LogCategory.Host).Debug(
                exception,
                "The configured display refresh rate is out of range; using the default.");
            rate = AppSettings.DefaultDisplayRefreshRate;
        }

        _vrrActive = UsesSourcePacedVrr(effective.Vrr, _cpuSurface.IsActive);
        _configuredDisplayRefreshRate = rate;
        if (_cpuSurface.IsActive)
        {
            // The CPU fallback owns its render loop; retime it instead of stacking a
            // second timer on top. It stays at the 60 Hz cadence by default.
            _cpuSurface.FrameInterval = rate > AppSettings.DefaultDisplayRefreshRate && !effective.Vrr
                ? TimeSpan.FromSeconds(1.0 / rate)
                : TimeSpan.FromMilliseconds(16);
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (!_running)
        {
            return;
        }

        if (effective.Vrr)
        {
            // The emulated field rate owns the cadence. Re-presenting the latest
            // frame from the compositor would keep a VRR display at its maximum
            // refresh instead of letting it follow the 3DO's ~59.94 Hz output.
            _logger.ForCategory(LogCategory.Video).Information(
                "Adaptive sync (VRR) presentation requested; swap interval is disabled and each new emulated field is presented without a compositor re-presentation loop.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (UsesCompositorDisplayLoop(rate, effective.Vrr, cpuFallback: _cpuSurface.IsActive))
        {
            _displayFrameLoop = true;
            int generation = ++_displayFrameGeneration;
            RequestDisplayFrame(generation);
            _logger.ForCategory(LogCategory.Video).Information(
                "Presentation refresh rate follows the compositor.");
            SetFrameInterpolationState(effective, rate);
            return;
        }

        if (rate <= AppSettings.DefaultDisplayRefreshRate)
        {
            SetFrameInterpolationState(effective, rate);
            return;
        }

        _displayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / rate) };
        _displayTimer.Tick += (_, _) => PresentLatestFrame();
        _displayTimer.Start();
        _logger.ForCategory(LogCategory.Video).Information(
            "Presentation refresh rate set to {Rate} Hz.",
            rate);
        SetFrameInterpolationState(effective, rate);
    }

    private void SetFrameInterpolationState(AppSettings effective, int rate)
    {
        var active = rate > AppSettings.DefaultDisplayRefreshRate
            && effective.ResolveFrameInterpolation();
        if (active != _frameInterpolationWasActive)
        {
            if (active)
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation enabled: blending the last two completed frames at {Rate} Hz. Emulation, audio, and frame hashes stay at the native rate; the visible output lags the newest field by up to one field.",
                    rate);
            }
            else
            {
                _logger.ForCategory(LogCategory.Video).Information(
                    "Frame interpolation disabled; presenting the latest completed frame.");
            }

            _frameInterpolationWasActive = active;
        }
        else if (!active && effective.FrameInterpolation)
        {
            _logger.ForCategory(LogCategory.Video).Debug(
                "Frame interpolation was requested but needs a fixed display rate above 60 Hz and VRR off.");
        }

        _frameInterpolationActive = active;
    }

    private void RequestDisplayFrame(int generation)
    {
        if (!_displayFrameLoop || generation != _displayFrameGeneration)
        {
            return;
        }

        PresentLatestFrame();
        GetTopLevel(this)?.RequestAnimationFrame(_ => RequestDisplayFrame(generation));
    }

    private void PresentLatestFrame()
    {
        if (!_running)
        {
            return;
        }

        if (_presentation.Direct3DPresenter)
        {
            Direct3DVideo.RequestRedraw();
        }
        else if (_presentation.VulkanPresenter)
        {
            VulkanVideo.RequestRedraw();
        }
        else if (Video.IsVisible)
        {
            Video.RequestRedraw();
        }
    }

    private void RequestActiveRendererRedraw()
    {
        if (_presentation.CpuRenderer is not null)
        {
            _cpuSurface.Render();
        }
        else if (_presentation.Direct3DPresenter)
        {
            Direct3DVideo.RequestRedraw();
        }
        else if (_presentation.VulkanPresenter)
        {
            VulkanVideo.RequestRedraw();
        }
        else if (Video.IsVisible)
        {
            Video.RequestRedraw();
        }
    }

    private void StopDisplayRefresh()
    {
        _displayTimer?.Stop();
        _displayTimer = null;
        _displayFrameLoop = false;
        _displayFrameGeneration++;
    }
}
