using System;

namespace FiveDo.M2;

/// <summary>Named M2 display raster configurations from MAME's Konami driver.</summary>
public enum M2RasterPreset
{
    /// <summary>Standard arcade NTSC raster, 768x262 total with 640x240 visible.</summary>
    Ntsc,

    /// <summary>Total Vice doubled-line NTSC raster, 768x524 total with 640x240 visible.</summary>
    Ntsc2,

    /// <summary>512x384 high-resolution raster from Heat of Eleven '98 / Hell Night.</summary>
    ArcRes,

    /// <summary>
    /// 3DO M2 home FZ-35S/FZ-21S 59.94 Hz NTSC field timing used by the Portfolio
    /// boot code (<c>BV_NTSC_*</c>): 640x240 active pixels within a 768x262 field
    /// raster. Each timing period is one field; two alternating fields form a
    /// 640x480 interlaced frame.
    /// </summary>
    HomeNtsc,
}

/// <summary>
/// Deterministic M2 raster timing derived from a display configuration.
/// </summary>
/// <remarks>
/// Frame periods are stored as exact rationals in CPU clock ticks so long runs do
/// not accumulate floating-point drift.
/// </remarks>
public sealed class M2ScreenTiming
{
    private readonly ulong _vposNumeratorFactor;
    private readonly ulong _vposDenominator;
    private readonly bool _vposCanUse64;

    private M2ScreenTiming(
        M2RasterPreset preset,
        int width,
        int height,
        int visibleX,
        int visibleY,
        int visibleWidth,
        int visibleHeight,
        int fieldsPerFrame,
        ulong frameNumerator,
        ulong frameDenominator)
    {
        Preset = preset;
        Width = width;
        Height = height;
        VisibleX = visibleX;
        VisibleY = visibleY;
        VisibleWidth = visibleWidth;
        VisibleHeight = visibleHeight;
        FieldsPerFrame = fieldsPerFrame;
        FrameNumerator = frameNumerator;
        FrameDenominator = frameDenominator;
        _vposCanUse64 = frameNumerator <= ulong.MaxValue / (ulong)width
            && frameDenominator <= ulong.MaxValue / ((ulong)height * (ulong)width);
        _vposNumeratorFactor = frameDenominator * (ulong)height * (ulong)width;
        _vposDenominator = frameNumerator * (ulong)width;
    }

    /// <summary>Gets the raster preset.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public M2RasterPreset Preset { get; }

    /// <summary>Gets total horizontal pixels per line.</summary>
    public int Width { get; }

    /// <summary>Gets total scanlines per frame.</summary>
    public int Height { get; }

    /// <summary>Gets the first visible pixel column.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public int VisibleX { get; }

    /// <summary>Gets the first visible scanline.</summary>
    public int VisibleY { get; }

    /// <summary>Gets the visible width in pixels.</summary>
    // ReSharper disable once UnusedAutoPropertyAccessor.Global
    public int VisibleWidth { get; }

    /// <summary>Gets the visible height in scanlines.</summary>
    public int VisibleHeight { get; }

    /// <summary>
    /// Gets the number of interlaced fields in a display frame: 2 for the home
    /// 480i field timing, or 1 for progressive arcade field rasters.
    /// </summary>
    public int FieldsPerFrame { get; }

    /// <summary>
    /// Gets the rational field-period numerator in CPU clock ticks. For
    /// <see cref="FieldsPerFrame"/> of 1 this is also the frame period.
    /// </summary>
    public ulong FrameNumerator { get; }

    /// <summary>Gets the rational field-period denominator.</summary>
    public ulong FrameDenominator { get; }

    /// <summary>Gets the nominal field refresh rate in hertz.</summary>
    public double RefreshRateHz => (double)M2Constants.CpuClockHz * FrameDenominator / FrameNumerator;

    /// <summary>Creates the timing model for a raster preset.</summary>
    /// <param name="preset">Raster preset.</param>
    /// <returns>The timing model.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for an unknown preset.</exception>
    public static M2ScreenTiming Create(M2RasterPreset preset)
    {
        const ulong CpuClock = M2Constants.CpuClockHz;
        const ulong RefreshNumerator = 59_360_001ul;
        const ulong RefreshDenominator = 1_000_000ul;
        return preset switch
        {
            M2RasterPreset.Ntsc => new M2ScreenTiming(
                preset,
                768,
                262,
                126,
                20,
                640,
                240,
                1,
                CpuClock * RefreshDenominator,
                RefreshNumerator),
            M2RasterPreset.Ntsc2 => new M2ScreenTiming(
                preset,
                768,
                524,
                126,
                20,
                640,
                240,
                1,
                CpuClock * RefreshDenominator,
                RefreshNumerator),
            M2RasterPreset.ArcRes => new M2ScreenTiming(
                preset,
                684,
                416,
                104,
                26,
                512,
                384,
                1,
                CpuClock * 684ul * 416ul,
                16_934_500ul),
            M2RasterPreset.HomeNtsc => new M2ScreenTiming(
                preset,
                768,
                262,
                112,
                18,
                640,
                240,
                2,
                CpuClock * 1_000_000ul,
                59_940_000ul),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown M2 raster preset."),
        };
    }

    /// <summary>Returns the first CPU tick of a frame.</summary>
    /// <param name="frame">Zero-based frame number.</param>
    /// <returns>Absolute CPU tick of the frame boundary, rounded up.</returns>
    public ulong FrameStartTick(ulong frame)
    {
        if (frame <= ulong.MaxValue / FrameNumerator)
        {
            ulong product = frame * FrameNumerator;
            if (product <= ulong.MaxValue - (FrameDenominator - 1))
            {
                return (product + FrameDenominator - 1) / FrameDenominator;
            }
        }

        UInt128 numerator = (UInt128)frame * FrameNumerator;
        return (ulong)((numerator + FrameDenominator - 1) / FrameDenominator);
    }

    /// <summary>Returns the frame index containing an absolute CPU tick.</summary>
    /// <param name="tick">Absolute CPU tick.</param>
    /// <returns>Zero-based frame index.</returns>
    public ulong FrameAt(ulong tick)
    {
        ulong frame = tick <= ulong.MaxValue / FrameDenominator
            ? (tick * FrameDenominator) / FrameNumerator
            : (ulong)(((UInt128)tick * FrameDenominator) / FrameNumerator);
        while (frame != ulong.MaxValue && FrameStartTick(frame + 1) <= tick)
        {
            frame++;
        }

        while (frame > 0 && FrameStartTick(frame) > tick)
        {
            frame--;
        }

        return frame;
    }

    /// <summary>Returns the screen vertical beam position at an absolute CPU tick.</summary>
    /// <param name="tick">Absolute CPU tick.</param>
    /// <returns>Vertical position in the range 0 to <see cref="Height"/> - 1.</returns>
    public int Vpos(ulong tick)
    {
        ulong frame = FrameAt(tick);
        return VposFromFrameStart(tick, FrameStartTick(frame));
    }

    internal int VposFromFrameStart(ulong tick, ulong frameStart)
    {
        ulong delta = tick - frameStart;
        ulong line;
        if (_vposCanUse64 && delta <= (ulong.MaxValue - (FrameNumerator / 2)) / _vposNumeratorFactor)
        {
            ulong numerator = (delta * _vposNumeratorFactor) + (FrameNumerator / 2);
            line = (numerator / _vposDenominator) % (ulong)Height;
        }
        else
        {
            UInt128 numerator = (UInt128)delta * FrameDenominator * (ulong)Height * (ulong)Width + (FrameNumerator / 2);
            UInt128 denominator = (UInt128)FrameNumerator * (ulong)Width;
            line = (ulong)(numerator / denominator) % (ulong)Height;
        }

        return (int)(((ulong)(VisibleY + VisibleHeight) + line) % (ulong)Height);
    }

    /// <summary>Returns the number of CPU ticks until the beam next reaches a screen position.</summary>
    /// <param name="tick">Current absolute CPU tick.</param>
    /// <param name="vpos">Target vertical position in screen coordinates.</param>
    /// <param name="hpos">Target horizontal pixel position.</param>
    /// <returns>Positive delay in CPU clock ticks.</returns>
    public ulong TicksUntilPos(ulong tick, int vpos, int hpos = 0)
    {
        if (vpos < 0 || vpos >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(vpos), vpos, "Vertical position is outside the screen.");
        }

        if (hpos < 0 || hpos >= Width)
        {
            throw new ArgumentOutOfRangeException(nameof(hpos), hpos, "Horizontal position is outside the screen.");
        }

        int bottomExclusive = VisibleY + VisibleHeight;
        int internalLine = ((vpos + Height - (bottomExclusive % Height)) % Height + Height) % Height;
        ulong pixelsPerFrame = (ulong)Height * (ulong)Width;
        UInt128 denominator = (UInt128)FrameDenominator * pixelsPerFrame;
        ulong frame = FrameAt(tick);
        ulong targetTick = tick;
        for (int guard = 0; guard < 4; guard++)
        {
            ulong pixelOffset = ((ulong)internalLine * (ulong)Width) + (ulong)hpos;
            UInt128 numerator = ((UInt128)frame * pixelsPerFrame + pixelOffset) * FrameNumerator;
            targetTick = (ulong)((numerator + denominator - 1) / denominator);
            if (targetTick > tick)
            {
                return targetTick - tick;
            }

            frame++;
        }

        return targetTick > tick ? targetTick - tick : 1;
    }
}
