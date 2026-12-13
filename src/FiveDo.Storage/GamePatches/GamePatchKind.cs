namespace FiveDo.Storage;

/// <summary>The kind of runtime game patch stored in a patch document.</summary>
public enum GamePatchKind
{
    /// <summary>An IPS, BPS, or xdelta3 patch applied to the disc image in memory.</summary>
    Disc,

    /// <summary>A RAM code applied to guest memory once when the game boots.</summary>
    Ram,
}
