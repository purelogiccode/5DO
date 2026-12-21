namespace FiveDo.M2;

/// <summary>
/// Pixel layouts produced by the M2 VDU.
/// </summary>
public enum M2PixelFormat
{
    /// <summary>16-bit RGB555 pixels.</summary>
    Rgb555,

    /// <summary>24-bit RGB888 pixels.</summary>
    Rgb888,

    /// <summary>32-bit BGRA pixels with an 8-bit alpha channel.</summary>
    Bgra8888,
}
