using System;
using Avalonia.Controls;
using Avalonia.Media;
using FiveDo.Host;

namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Applies the desktop interface scale to window content. Windows are wrapped in a
/// <see cref="LayoutTransformControl"/> at load time and their initial size, minimum size,
/// and minimum constraints are scaled with the same factor. The scale is read once at
/// startup; changing it takes effect on the next launch.
/// </summary>
internal static class UiScaleManager
{
    private static int _percent = AppSettings.MinUiScale;

    /// <summary>Gets the active percentage.</summary>
    internal static int Percent => _percent;

    /// <summary>Gets the active multiplier.</summary>
    internal static double Scale => _percent / 100.0;

    /// <summary>Selects the startup scale.</summary>
    /// <param name="percent">Requested percentage; values outside 100-200 are clamped.</param>
    internal static void Initialize(int percent)
    {
        _percent = Normalize(percent);
    }

    /// <summary>Clamps a configured percentage to the supported range.</summary>
    /// <param name="percent">Requested percentage.</param>
    /// <returns>A value in the inclusive range 100 through 200.</returns>
    internal static int Normalize(int percent)
    {
        return Math.Clamp(percent, AppSettings.MinUiScale, AppSettings.MaxUiScale);
    }

    /// <summary>Scales one layout dimension while preserving an unset value.</summary>
    /// <param name="value">Dimension in logical pixels, or <see cref="double.NaN"/>.</param>
    /// <param name="percent">Scale percentage.</param>
    /// <returns>The scaled dimension, or <see cref="double.NaN"/>.</returns>
    internal static double ScaleDimension(double value, int percent)
    {
        return double.IsNaN(value) ? value : value * Normalize(percent) / 100.0;
    }

    /// <summary>Clamps a dimension to a positive screen limit.</summary>
    /// <param name="value">Dimension to clamp.</param>
    /// <param name="maximum">Positive maximum, or zero when unknown.</param>
    /// <returns>The clamped dimension.</returns>
    internal static double ClampDimension(double value, double maximum)
    {
        return maximum > 0 && value > maximum ? maximum : value;
    }

    /// <summary>Wraps a loaded window's content and scales its size constraints.</summary>
    /// <param name="window">Window to scale.</param>
    internal static void Apply(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_percent == AppSettings.MinUiScale || window is Views.MainWindow)
        {
            // The main window scales its chrome and library separately so the game
            // video surface keeps its native presentation resolution.
            return;
        }

        if (window.Content is not Control content || content is LayoutTransformControl)
        {
            return;
        }

        var transformed = new LayoutTransformControl
        {
            LayoutTransform = new ScaleTransform(Scale, Scale),
            UseRenderTransform = false,
        };
        window.Content = null;
        transformed.Child = content;
        window.Content = transformed;
        ApplyWindowSize(window);
    }

    /// <summary>Scales a main-window chrome surface already wrapped in XAML.</summary>
    /// <param name="controls">Layout-transform hosts to scale.</param>
    internal static void ApplyTo(params LayoutTransformControl[] controls)
    {
        if (_percent == AppSettings.MinUiScale)
        {
            return;
        }

        var transform = new ScaleTransform(Scale, Scale);
        foreach (LayoutTransformControl control in controls)
        {
            control.LayoutTransform = transform;
            control.UseRenderTransform = false;
        }
    }

    /// <summary>Scales a window's initial and minimum size, clamped to the screen.</summary>
    /// <param name="window">Window whose size constraints should be scaled.</param>
    internal static void ApplyWindowSize(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_percent == AppSettings.MinUiScale)
        {
            return;
        }

        window.Width = ScaleDimension(window.Width, _percent);
        window.Height = ScaleDimension(window.Height, _percent);
        window.MinWidth = ScaleDimension(window.MinWidth, _percent);
        window.MinHeight = ScaleDimension(window.MinHeight, _percent);

        double maximumWidth = 0;
        double maximumHeight = 0;
        if (window.RenderScaling > 0
            && window.Screens.ScreenFromWindow(window) is { } screen)
        {
            maximumWidth = screen.WorkingArea.Width / window.RenderScaling;
            maximumHeight = screen.WorkingArea.Height / window.RenderScaling;
        }

        if (maximumWidth > 0)
        {
            window.MinWidth = ClampDimension(window.MinWidth, maximumWidth);
            window.Width = ClampDimension(window.Width, maximumWidth);
        }

        if (maximumHeight > 0)
        {
            window.MinHeight = ClampDimension(window.MinHeight, maximumHeight);
            window.Height = ClampDimension(window.Height, maximumHeight);
        }
    }
}
