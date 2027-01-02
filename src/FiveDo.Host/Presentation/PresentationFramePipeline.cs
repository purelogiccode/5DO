using System;
using System.Threading;
using FiveDo.Core;

namespace FiveDo.Host.Presentation;

/// <summary>
/// Immutable presentation dimensions derived from the most recently submitted frame.
/// </summary>
/// <param name="SourceWidth">Visible width after presentation cropping.</param>
/// <param name="SourceHeight">Visible height after presentation cropping.</param>
/// <param name="PixelAspect">Source row relative to a square output pixel.</param>
/// <param name="IsCropped">Whether a presentation crop produced this snapshot.</param>
public readonly record struct PresentationFrameInfo(
    int SourceWidth,
    int SourceHeight,
    double PixelAspect,
    bool IsCropped);

/// <summary>
/// Owns presentation-only crop state and the reused cropped frame so the core thread and
/// the UI thread never share a mutable <see cref="VdlFrame"/>.
/// </summary>
/// <remarks>
/// <para>
/// The emulation thread calls <see cref="Submit"/> once per completed frame. The pipeline
/// evaluates manual and automatic crop settings, copies the visible rectangle into a
/// private frame, and invokes the supplied presenter callback while holding the pipeline
/// lock. The callback must only copy the frame (for example into a mailbox) and must not
/// call back into the pipeline.
/// </para>
/// <para>
/// UI code reads <see cref="CurrentInfo"/> instead of touching the cropped frame. Width,
/// height, aspect ratio, and crop state are published atomically as an immutable record.
/// <see cref="Configure"/> and <see cref="ResetAutoCrop"/> are safe to call from the UI
/// thread while frames are being submitted.
/// </para>
/// </remarks>
public sealed class PresentationFramePipeline
{
    private readonly Lock _gate = new();
    private readonly AutoCropTracker _autoCrop = new();
    private readonly VdlFrame _croppedFrame = new();
    private readonly Func<bool>? _highResolutionProvider;
    private bool _autoCropEnabled;
    private bool _manualCropSet;
    private CropInsets _manualCrop;
    private bool _highResolution;
    private PresentationFrameInfo _currentInfo;

    /// <summary>Initializes a new frame pipeline.</summary>
    /// <param name="highResolutionProvider">
    /// Optional live query for high-resolution presentation state. When supplied it takes
    /// precedence over the value captured by <see cref="Configure"/>, so a state load that
    /// changes the machine's high-resolution flag is reflected on the next frame.
    /// </param>
    public PresentationFramePipeline(Func<bool>? highResolutionProvider = null)
    {
        _highResolutionProvider = highResolutionProvider;
    }

    /// <summary>Gets the presentation dimensions of the most recently submitted frame.</summary>
    public PresentationFrameInfo CurrentInfo
    {
        get
        {
            lock (_gate)
            {
                return _currentInfo;
            }
        }
    }

    /// <summary>Gets the currently accepted automatic crop.</summary>
    public AutoCropInsets CurrentAutoCrop
    {
        get
        {
            lock (_gate)
            {
                return _autoCrop.Current;
            }
        }
    }

    /// <summary>Gets a value indicating whether the last submitted frame used a manual crop.</summary>
    public bool HasManualCrop
    {
        get
        {
            lock (_gate)
            {
                return _manualCropSet;
            }
        }
    }

    /// <summary>
    /// Updates presentation crop inputs. Resets the automatic crop hysteresis so a new
    /// game or settings change starts from an uncropped frame.
    /// </summary>
    /// <param name="autoCropEnabled">Whether automatic blank-border detection is enabled.</param>
    /// <param name="manualCropSet">Whether an explicit per-game crop overrides auto-crop.</param>
    /// <param name="manualCrop">The manual crop insets in native pixels.</param>
    /// <param name="highResolution">Whether the presentation is doubled for 640x480 output.</param>
    public void Configure(bool autoCropEnabled, bool manualCropSet, CropInsets manualCrop, bool highResolution)
    {
        lock (_gate)
        {
            _autoCropEnabled = autoCropEnabled;
            _manualCropSet = manualCropSet;
            _manualCrop = manualCrop.Clamp();
            _highResolution = highResolution;
            _autoCrop.Reset();
        }
    }

    /// <summary>Resets the automatic crop hysteresis without changing the configured inputs.</summary>
    public void ResetAutoCrop()
    {
        lock (_gate)
        {
            _autoCrop.Reset();
        }
    }

    /// <summary>
    /// Clears the last published presentation geometry. Call after loading a state or
    /// replacing the machine so UI consumers fall back to the live machine frame until the
    /// next frame is submitted.
    /// </summary>
    public void InvalidateGeometry()
    {
        lock (_gate)
        {
            _currentInfo = default;
        }
    }

    /// <summary>
    /// Returns a cropped copy of a frame using the current crop settings without advancing
    /// automatic crop detection. Used by screenshot capture paths.
    /// </summary>
    /// <param name="source">Frame to crop.</param>
    /// <returns>A new cropped frame, or <paramref name="source"/> when no crop applies.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is null.</exception>
    public VdlFrame CropForCapture(VdlFrame source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_gate)
        {
            if (!TryResolveCrop(
                    source,
                    updateAutoCrop: false,
                    out int left,
                    out int top,
                    out int width,
                    out int height))
            {
                return source;
            }

            var cropped = new VdlFrame();
            cropped.CopyCroppedFrom(source, left, top, width, height);
            return cropped;
        }
    }

    /// <summary>
    /// Applies presentation cropping to a frame and submits it to the presenter.
    /// </summary>
    /// <param name="source">Completed emulation frame owned by the caller.</param>
    /// <param name="submit">Presenter callback that copies or queues the frame synchronously.</param>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public void Submit(VdlFrame source, Action<VdlFrame> submit)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(submit);
        lock (_gate)
        {
            VdlFrame presented = source;
            var isCropped = false;
            int width = source.SourceWidth;
            int height = source.SourceHeight;
            if (TryResolveCrop(
                    source,
                    updateAutoCrop: true,
                    out int left,
                    out int top,
                    out int cropWidth,
                    out int cropHeight))
            {
                _croppedFrame.CopyCroppedFrom(source, left, top, cropWidth, cropHeight);
                presented = _croppedFrame;
                isCropped = true;
                width = cropWidth;
                height = cropHeight;
            }

            // Submit while holding the lock so the reused cropped frame cannot be mutated
            // before the presenter has copied it into its mailbox.
            submit(presented);
            _currentInfo = new PresentationFrameInfo(width, height, source.PixelAspect, isCropped);
        }
    }

    /// <summary>Scales a native-pixel manual crop for high-resolution presentation.</summary>
    /// <param name="crop">Native-pixel crop.</param>
    /// <param name="highResolution">Whether the presentation is doubled.</param>
    /// <returns>The scaled crop.</returns>
    public static CropInsets ScaleManualOverscan(CropInsets crop, bool highResolution)
    {
        return highResolution
            ? new CropInsets(crop.Left * 2, crop.Top * 2, crop.Right * 2, crop.Bottom * 2)
            : crop;
    }

    private bool TryResolveCrop(
        VdlFrame frame,
        bool updateAutoCrop,
        out int left,
        out int top,
        out int width,
        out int height)
    {
        left = 0;
        top = 0;
        width = frame.SourceWidth;
        height = frame.SourceHeight;

        if (_manualCropSet)
        {
            bool highResolution = _highResolutionProvider?.Invoke() ?? _highResolution;
            CropInsets manualCrop = ScaleManualOverscan(_manualCrop, highResolution);
            // High-resolution scaling can exceed CropInsets.MaxPixels per edge, so validate
            // the actual scaled insets instead of the clamped native-pixel Fits helper.
            if (manualCrop.IsEmpty
                || manualCrop.Left < 0
                || manualCrop.Top < 0
                || manualCrop.Right < 0
                || manualCrop.Bottom < 0
                || width - manualCrop.Horizontal < CropInsets.MinimumVisibleSize
                || height - manualCrop.Vertical < CropInsets.MinimumVisibleSize)
            {
                return false;
            }

            left = manualCrop.Left;
            top = manualCrop.Top;
            width -= manualCrop.Horizontal;
            height -= manualCrop.Vertical;
            return true;
        }

        if (!_autoCropEnabled)
        {
            return false;
        }

        AutoCropInsets crop = updateAutoCrop
            ? _autoCrop.Consider(AutoCropDetector.Detect(frame), Environment.TickCount64)
            : _autoCrop.Current;
        if (crop.IsEmpty || !crop.Fits(width, height))
        {
            return false;
        }

        left = crop.Left;
        top = crop.Top;
        width -= crop.Horizontal;
        height -= crop.Vertical;
        return true;
    }
}
