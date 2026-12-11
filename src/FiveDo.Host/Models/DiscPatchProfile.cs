using System;

namespace FiveDo.Host;

/// <summary>
/// A per-game disc-patch record: the patch file, the last patched output, and the hashes
/// used to verify the source and target images.
/// </summary>
public sealed class DiscPatchProfile
{
    /// <summary>Gets or sets the game name shown when the profile was saved.</summary>
    public string GameName { get; set; } = string.Empty;

    /// <summary>Gets or sets the IPS, BPS, or xdelta3 patch path.</summary>
    public string PatchPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the last patched image path.</summary>
    public string OutputPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the verified source SHA-256, or an empty string.</summary>
    public string SourceSha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the verified patched SHA-256, or an empty string.</summary>
    public string TargetSha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the UTC time of the last successful application.</summary>
    public DateTime? LastUsedUtc { get; set; }

    /// <summary>Creates an independent copy of the profile.</summary>
    /// <returns>A copy that can be edited without changing the original.</returns>
    public DiscPatchProfile Clone()
    {
        return (DiscPatchProfile)MemberwiseClone();
    }
}
