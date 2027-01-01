namespace FiveDo.Host;

/// <summary>Selects how the desktop game library lays out entries.</summary>
public enum LibraryViewMode
{
    /// <summary>Cover-art card grid (the default).</summary>
    Grid = 0,

    /// <summary>Compact list with a cover thumbnail.</summary>
    List = 1,

    /// <summary>Text-only compact list without cover thumbnails.</summary>
    CoverlessList = 2,
}
