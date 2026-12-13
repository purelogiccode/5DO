using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace FiveDo.Storage;

/// <summary>
/// One user-supplied patch entry in a game patch document.
/// </summary>
/// <remarks>
/// Entries are ordered by <see cref="Order"/> and then by <see cref="Id"/> when a patch
/// set is resolved. <see cref="Games"/> is only used by the shared <c>global.json</c>
/// document: an empty list makes the entry available to every game, while a non-empty
/// list restricts it to the named game IDs.
/// </remarks>
public sealed class GamePatchEntry
{
    /// <summary>Gets or sets the stable identifier used by the CLI and desktop.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional group shown by the patch manager.</summary>
    public string Group { get; set; } = string.Empty;

    /// <summary>Gets or sets the patch author, or an empty string.</summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>Gets or sets user notes, or an empty string.</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>Gets or sets the patch path, relative to the patch directory.</summary>
    public string File { get; set; } = string.Empty;

    /// <summary>Gets or sets the patch kind.</summary>
    public GamePatchKind Kind { get; set; }

    /// <summary>Gets or sets the RAM code (<c>address=hexbytes</c>) for a RAM patch.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the detected patch format.</summary>
    public DiscPatchFormat Format { get; set; }

    /// <summary>Gets or sets the lowercase SHA-256 of the patch file.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the expected clean-image SHA-256, or an empty string.</summary>
    public string SourceSha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets the expected patched-image SHA-256, or an empty string.</summary>
    public string TargetSha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the patch is applied.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the apply order. Lower values apply first.</summary>
    public int Order { get; set; }

    /// <summary>Gets or sets game IDs for a shared global entry.</summary>
    public IList<string> Games { get; set; } = new List<string>();

    /// <summary>Gets or sets the UTC time when the entry was imported.</summary>
    public DateTime AddedUtc { get; set; }

    /// <summary>Gets or sets where a resolved entry came from (<c>game</c> or <c>global</c>).</summary>
    [JsonIgnore]
    public string Origin { get; set; } = string.Empty;

    /// <summary>Creates an independent copy of the entry.</summary>
    /// <returns>A copy that can be edited without changing the original.</returns>
    public GamePatchEntry Clone()
    {
        var clone = (GamePatchEntry)MemberwiseClone();
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        clone.Games = Games is null ? [] : [.. Games];
        return clone;
    }
}
