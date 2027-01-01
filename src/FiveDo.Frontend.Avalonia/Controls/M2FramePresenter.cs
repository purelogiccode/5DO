using System;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FiveDo.M2;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Copies completed raw M2 frames from the core thread into a BGRA writeable bitmap on
/// the UI thread.
/// </summary>
internal sealed class M2FramePresenter : IDisposable
{
    private readonly Image _image;
    private readonly Lock _gate = new();
    private readonly DispatcherTimer _timer;
    private byte[] _pixels = [];
    private int _width;
    private int _height;
    private bool _dirty;
    private WriteableBitmap? _bitmap;
    private bool _disposed;

    /// <summary>Initializes a new presenter targeting an image control.</summary>
    /// <param name="image">Image control that displays the latest M2 frame.</param>
    public M2FramePresenter(Image image)
    {
        ArgumentNullException.ThrowIfNull(image);
        _image = image;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Present();
    }

    /// <summary>Starts the UI presentation timer.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _timer.Start();
    }

    /// <summary>Accepts one completed raw frame on the core thread.</summary>
    /// <param name="frame">Frame to stage for presentation.</param>
    public void Submit(M2RawFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        M2FrameCrop crop = frame.Crop ?? new M2FrameCrop(0, 0, frame.Width, frame.Height);
        int rowBytes = checked(crop.Width * 4);
        int required = checked(rowBytes * crop.Height);
        ReadOnlySpan<byte> source = frame.Pixels.Span;
        lock (_gate)
        {
            if (_pixels.Length != required)
            {
                _pixels = new byte[required];
            }

            for (int y = 0; y < crop.Height; y++)
            {
                int sourceOffset = ((crop.Y + y) * frame.Stride) + (crop.X * 4);
                source.Slice(sourceOffset, rowBytes).CopyTo(_pixels.AsSpan(y * rowBytes, rowBytes));
            }

            _width = crop.Width;
            _height = crop.Height;
            _dirty = true;
        }
    }

    /// <summary>Copies the latest staged frame for a screenshot or export.</summary>
    /// <param name="pixels">Tightly packed BGRA8888 pixels of the visible crop.</param>
    /// <param name="width">Visible width.</param>
    /// <param name="height">Visible height.</param>
    /// <returns><see langword="true"/> when a frame has been staged.</returns>
    public bool TryCopyFrame(out byte[] pixels, out int width, out int height)
    {
        lock (_gate)
        {
            if (_width <= 0 || _height <= 0 || _pixels.Length == 0)
            {
                pixels = [];
                width = 0;
                height = 0;
                return false;
            }

            pixels = _pixels[..];
            width = _width;
            height = _height;
            return true;
        }
    }

    /// <summary>Copies the latest staged frame into the displayed bitmap.</summary>
    public void Present()
    {
        if (_disposed)
        {
            return;
        }

        lock (_gate)
        {
            if (!_dirty || _width <= 0 || _height <= 0)
            {
                return;
            }

            EnsureBitmap(_width, _height);
            using (var buffer = _bitmap!.Lock())
            {
                int rowBytes = _width * 4;
                if (buffer.RowBytes == rowBytes)
                {
                    Marshal.Copy(_pixels, 0, buffer.Address, _pixels.Length);
                }
                else
                {
                    for (int y = 0; y < _height; y++)
                    {
                        Marshal.Copy(
                            _pixels,
                            y * rowBytes,
                            IntPtr.Add(buffer.Address, y * buffer.RowBytes),
                            rowBytes);
                    }
                }
            }

            _dirty = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _image.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _pixels = [];
    }

    private void EnsureBitmap(int width, int height)
    {
        if (_bitmap is not null && _bitmap.PixelSize.Width == width && _bitmap.PixelSize.Height == height)
        {
            return;
        }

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
