namespace FiveDo.Host;

/// <summary>Selects the image encoding used for new screenshots.</summary>
public enum ScreenshotFormat
{
    /// <summary>Lossless PNG. This is the default and matches older builds.</summary>
    Png,

    /// <summary>Lossy JPEG with a fixed high quality.</summary>
    Jpeg,

    /// <summary>Lossy WebP with a fixed high quality.</summary>
    Webp,
}
