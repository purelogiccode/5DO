using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Draws the rolling presented-frame intervals used by the performance overlay.
/// </summary>
/// <remarks>
/// The graph keeps its own fixed sample buffer. <see cref="SetSamples"/> copies the
/// window on the UI thread without allocating, and <see cref="Render"/> draws each
/// segment with Avalonia primitives, so the steady-state path creates no garbage.
/// </remarks>
public sealed class FrameTimeGraph : Control
{
    /// <summary>Maximum number of intervals retained for drawing.</summary>
    public const int DefaultCapacity = 240;

    private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#50000000"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#30FFFFFF")), 1);
    private static readonly IPen TargetPen = new Pen(
        new SolidColorBrush(Color.Parse("#90FFD166")),
        1,
        new DashStyle([3, 3], 0));
    private static readonly IPen SamplePen = new Pen(new SolidColorBrush(Color.Parse("#FF7FD4FF")), 1.4);
    private static readonly IPen DroppedPen = new Pen(new SolidColorBrush(Color.Parse("#FFFF6B6B")), 1.8);

    private readonly double[] _samples = new double[DefaultCapacity];
    private int _count;
    private double _targetMilliseconds;

    /// <summary>Replaces the graph with the newest presented-frame intervals.</summary>
    /// <param name="samples">Intervals in milliseconds, oldest to newest.</param>
    /// <param name="targetMilliseconds">Expected frame interval, or zero to hide the target line.</param>
    public void SetSamples(ReadOnlySpan<double> samples, double targetMilliseconds)
    {
        int count = Math.Min(samples.Length, _samples.Length);
        if (count < samples.Length)
        {
            samples = samples[^count..];
        }

        samples.CopyTo(_samples);
        _count = count;
        _targetMilliseconds = targetMilliseconds > 0 ? targetMilliseconds : 0;
        InvalidateVisual();
    }

    /// <summary>Clears the graph.</summary>
    public void Clear()
    {
        _count = 0;
        InvalidateVisual();
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        Rect bounds = new(Bounds.Size);
        if (bounds.Width < 24 || bounds.Height < 16)
        {
            return;
        }

        context.DrawRectangle(Background, null, new Rect(bounds.Size));

        // Horizontal guides at one third and two thirds of the visible scale.
        for (var i = 1; i <= 2; i++)
        {
            double y = Math.Round(bounds.Height * i / 3) + 0.5;
            context.DrawLine(GridPen, new Point(0, y), new Point(bounds.Width, y));
        }

        double ceiling = CalculateCeiling();
        if (_targetMilliseconds > 0 && _targetMilliseconds < ceiling)
        {
            double targetY = MapY(_targetMilliseconds, ceiling, bounds.Height);
            context.DrawLine(TargetPen, new Point(0, targetY), new Point(bounds.Width, targetY));
        }

        if (_count < 2)
        {
            return;
        }

        double droppedThreshold = _targetMilliseconds > 0 ? _targetMilliseconds * 1.5 : double.PositiveInfinity;
        double step = bounds.Width / (_count - 1);
        var previous = new Point(0, MapY(_samples[0], ceiling, bounds.Height));
        for (var i = 1; i < _count; i++)
        {
            double x = i * step;
            double y = MapY(_samples[i], ceiling, bounds.Height);
            IPen pen = _samples[i] > droppedThreshold ? DroppedPen : SamplePen;
            context.DrawLine(pen, previous, new Point(x, y));
            previous = new Point(x, y);
        }
    }

    private double CalculateCeiling()
    {
        var maximum = 0.0;
        for (var i = 0; i < _count; i++)
        {
            maximum = Math.Max(maximum, _samples[i]);
        }

        double floor = _targetMilliseconds > 0 ? _targetMilliseconds * 2 : 33.3;
        return Math.Max(floor, Math.Min(maximum, 1000.0));
    }

    private static double MapY(double milliseconds, double ceiling, double height)
    {
        double normalized = Math.Clamp(milliseconds / ceiling, 0, 1);
        return height - (normalized * height);
    }
}
