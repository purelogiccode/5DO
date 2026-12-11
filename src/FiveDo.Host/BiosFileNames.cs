using System.IO;

namespace FiveDo.Host;

/// <summary>
/// Maps the BIOS file names used by the compatibility sweep to the catalog MD5 values.
/// </summary>
/// <remarks>
/// The compatibility evidence names images by their common download names (for example
/// <c>panafz10</c>) while the BIOS catalog is keyed by MD5. The map is deliberately
/// limited to the names present in <c>docs/data/compatibility.json</c>; unknown names
/// return <see langword="null"/> and the panel recommends automatic selection.
/// </remarks>
public static class BiosFileNames
{
    /// <summary>Gets the catalog MD5 for a compatibility-sweep BIOS file name.</summary>
    /// <param name="fileName">File name or path, case-insensitive.</param>
    /// <returns>A lowercase MD5, or <see langword="null"/> when the name is unknown.</returns>
    public static string? ToMd5(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(fileName).Trim().ToLowerInvariant();
        return name switch
        {
            "panafz10e-anvil" => "a48e6746bd7edec0f40cff078f0bb19f",
            "panafz10ja-anvil-kanji" => "428577250f43edc902ea239c50d2240d",
            "panafz1j-kanji" => "c23fb5d5e6bb1c240d02cf968972be37",
            "panafz10j" => "20706f726c22d79d3c385e215d7428e2",
            "panafz10" => "51f2f43ae2f3508a14d9f56597e2d3ce",
            "panafz1j" => "a496cfdded3da562759be3561317b605",
            "panafz1" => "f47264dd47fe30f73ab3c010015c155b",
            _ => null,
        };
    }
}
