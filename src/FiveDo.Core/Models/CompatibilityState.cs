namespace FiveDo.Core;

/// <summary>
/// Mutable runtime compatibility flags ported from FreeDOCore's file-scope globals.
/// </summary>
/// <remarks>
/// One instance belongs to one <c>FiveDoMachine</c>. These values are not shared statically.
/// </remarks>
public sealed class CompatibilityState
{
    /// <summary>Gets or sets the active fix-mode bits. FreeDO: <c>fixmode</c>.</summary>
    public FixMode FixMode { get; set; }

    /// <summary>Gets or sets the detected Anvil BIOS type. FreeDO: <c>isanvil</c>.</summary>
    public int IsAnvil { get; set; }

    /// <summary>Gets or sets a value indicating whether the BIOS Anvil workaround is active. FreeDO: <c>biosanvil</c>.</summary>
    public bool BiosAnvil { get; set; }

    /// <summary>Gets or sets the CEL timing heuristic state. FreeDO: <c>speedfixes</c>.</summary>
    public int SpeedFixes { get; set; }

    /// <summary>Gets or sets the CEL frame counter used by the timing heuristics. FreeDO: <c>sf</c>.</summary>
    public int Sf { get; set; } = 5_000_000;

    /// <summary>Gets or sets the CEL scale-delay state. FreeDO: <c>sdf</c>.</summary>
    public int Sdf { get; set; }

    /// <summary>Gets or sets the undocumented CEL flag 11 state. FreeDO: <c>unknownflag11</c>.</summary>
    public int UnknownFlag11 { get; set; }

    /// <summary>Gets or sets the <c>jw</c> compatibility state.</summary>
    public int Jw { get; set; }

    /// <summary>Gets or sets a value indicating whether the one-shot Crash 'n Burn PC jump has occurred. FreeDO: <c>cnbfix</c>.</summary>
    public bool Cnbfix { get; set; }

    /// <summary>Gets or sets a value indicating whether high-resolution CEL rendering is active. FreeDO: <c>HightResMode</c>.</summary>
    public bool HighResolution { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the high-resolution path renders
    /// independent 480-line fields instead of line-doubling each 240-line field.
    /// </summary>
    public bool TrueHighResolution { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the active VDL mode is wider than the
    /// region's native bitmap width.
    /// </summary>
    /// <remarks>
    /// True 2x is a 2x expansion of a native-width field. A title that programs a
    /// 384/512/640/1024-pixel VDL mode already addresses a wider native bitmap, so the
    /// four-plane 2x layout would sample only the left half of every line. The CEL
    /// rasterizer, SPORT, CPU VRAM mirroring, and VDLP switch to the native wide layout
    /// while this flag is set. The flag is derived from the VDL list on every field and
    /// is intentionally not part of a save state.
    /// </remarks>
    public bool WideScreen { get; set; }

    /// <summary>
    /// Gets or sets the active visible source width in pixels.
    /// </summary>
    /// <remarks>
    /// This is the region width for a native-width field and the VDL modulo for a wide
    /// field. The true 2x CEL path clips its source writes to this width so a title that
    /// programs the hardware clip to 639 with a 320-pixel display cannot wrap scaled
    /// writes into the next scanline. Runtime-only and not saved.
    /// </remarks>
    public int ScreenWidth { get; set; } = EmulatorConstants.VideoWidth;

    /// <summary>Restores the values used at machine initialization.</summary>
    public void Reset()
    {
        FixMode = FixMode.None;
        IsAnvil = 0;
        BiosAnvil = false;
        SpeedFixes = 0;
        Sf = 5_000_000;
        Sdf = 0;
        UnknownFlag11 = 0;
        Jw = 0;
        Cnbfix = false;
        HighResolution = false;
        TrueHighResolution = false;
        WideScreen = false;
        ScreenWidth = EmulatorConstants.VideoWidth;
    }
}
