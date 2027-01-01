using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FiveDo.Core;
using FiveDo.Host.Presentation;
using FiveDo.Video;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Owns the CPU/offscreen presenter bitmap, pixel buffer, and render timer.
/// </summary>
/// <remarks>
/// The shell still controls presenter selection; this surface owns the per-frame
/// rendering loop and disappears from <c>MainWindow</c>'s field list.
/// </remarks>
internal sealed class CpuFrameSurface : IDisposable
{
    private readonly Image _image;
    private readonly Func<ICpuFrameRenderer?> _renderer;
    private readonly Func<PresentationFrameInfo> _presentationInfo;
    private readonly Func<(int Width, int Height)> _fallbackSourceSize;
    private readonly Func<int, int, (int Width, int Height)> _resolveOutputSize;
    private readonly Action<ICpuFrameRenderer, int, int> _renderSnapshot;
    private readonly Action _recordPresented;
    private WriteableBitmap? _bitmap;
    private byte[]? _pixels;
    private DispatcherTimer? _timer;
    private bool _disposed;

    /// <summary>Initializes the CPU frame surface.</summary>
    /// <param name="image">Image control that displays the bitmap.</param>
    /// <param name="renderer">Active CPU/offscreen renderer accessor.</param>
    /// <param name="presentationInfo">Current presentation geometry snapshot.</param>
    /// <param name="fallbackSourceSize">Fallback source dimensions when no snapshot is available.</param>
    /// <param name="resolveOutputSize">Resolves the configured output size.</param>
    /// <param name="renderSnapshot">Presents the machine frame into the CPU renderer.</param>
    /// <param name="recordPresented">Records a presented frame for timing/cadence.</param>
    public CpuFrameSurface(
        Image image,
        Func<ICpuFrameRenderer?> renderer,
        Func<PresentationFrameInfo> presentationInfo,
        Func<(int Width, int Height)> fallbackSourceSize,
        Func<int, int, (int Width, int Height)> resolveOutputSize,
        Action<ICpuFrameRenderer, int, int> renderSnapshot,
        Action recordPresented)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(presentationInfo);
        ArgumentNullException.ThrowIfNull(fallbackSourceSize);
        ArgumentNullException.ThrowIfNull(resolveOutputSize);
        ArgumentNullException.ThrowIfNull(renderSnapshot);
        ArgumentNullException.ThrowIfNull(recordPresented);
        _image = image;
        _renderer = renderer;
        _presentationInfo = presentationInfo;
        _fallbackSourceSize = fallbackSourceSize;
        _resolveOutputSize = resolveOutputSize;
        _renderSnapshot = renderSnapshot;
        _recordPresented = recordPresented;
    }

    /// <summary>Gets a value indicating whether the render timer is running.</summary>
    public bool IsActive => _timer is not null;

    /// <summary>Gets or sets the timer interval; no-op when the surface is stopped.</summary>
    public TimeSpan FrameInterval
    {
        get => _timer?.Interval ?? TimeSpan.FromMilliseconds(16);
        set
        {
            if (_timer is not null)
            {
                _timer.Interval = value;
            }
        }
    }

    /// <summary>Starts the per-frame render timer and allocates the initial bitmap.</summary>
    /// <param name="width">Initial surface width.</param>
    /// <param name="height">Initial surface height.</param>
    public void Start(int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureBitmap(width, height);
        _image.IsVisible = true;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Render();
        _timer.Start();
    }

    /// <summary>Stops the render timer and releases the displayed bitmap.</summary>
    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _image.IsVisible = false;
        _image.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _pixels = null;
    }

    /// <summary>Renders one frame into the displayed bitmap.</summary>
    public void Render()
    {
        ICpuFrameRenderer? renderer = _renderer();
        if (renderer is null)
        {
            return;
        }

        PresentationFrameInfo presentation = _presentationInfo();
        (int fallbackWidth, int fallbackHeight) = _fallbackSourceSize();
        bool usePresentation = presentation.IsCropped
            && presentation.SourceWidth > 0
            && presentation.SourceHeight > 0;
        var sourceWidth = usePresentation
            ? presentation.SourceWidth
            : fallbackWidth > 0 ? fallbackWidth : presentation.SourceWidth;
        var sourceHeight = usePresentation
            ? presentation.SourceHeight
            : fallbackHeight > 0 ? fallbackHeight : presentation.SourceHeight;
        if (sourceWidth <= 0 || sourceHeight <= 0)
        {
            sourceWidth = EmulatorConstants.VideoWidth;
            sourceHeight = EmulatorConstants.VideoHeight;
        }

        var (width, height) = _resolveOutputSize(sourceWidth, sourceHeight);
        if (_bitmap is null
            || _pixels is null
            || renderer.Frame.Width != width
            || renderer.Frame.Height != height)
        {
            renderer.Resize(width, height);
            EnsureBitmap(width, height);
        }

        _renderSnapshot(renderer, width, height);
        var pixels = renderer.Frame.PixelSpan;
        if (_pixels!.Length != pixels.Length)
        {
            _pixels = new byte[pixels.Length];
        }

        pixels.CopyTo(_pixels);
        using (var buffer = _bitmap!.Lock())
        {
            var rowBytes = width * 4;
            if (buffer.RowBytes == rowBytes)
            {
                Marshal.Copy(_pixels, 0, buffer.Address, _pixels.Length);
            }
            else
            {
                for (var y = 0; y < height; y++)
                {
                    Marshal.Copy(
                        _pixels,
                        y * rowBytes,
                        IntPtr.Add(buffer.Address, y * buffer.RowBytes),
                        rowBytes);
                }
            }
        }

        _recordPresented();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    private void EnsureBitmap(int width, int height)
    {
        if (_bitmap is not null && _pixels is not null && _bitmap.PixelSize.Width == width && _bitmap.PixelSize.Height == height)
        {
            return;
        }

        _pixels = new byte[width * height * 4];
        _image.Source = null;
        _bitmap?.Dispose();
        _bitmap = new WriteableBitmap(
            new global::Avalonia.PixelSize(width, height),
            new global::Avalonia.Vector(96, 96),
            global::Avalonia.Platform.PixelFormat.Bgra8888,
            global::Avalonia.Platform.AlphaFormat.Premul);
        _image.Source = _bitmap;
    }
}
