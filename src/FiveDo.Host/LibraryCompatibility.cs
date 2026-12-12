using System;

namespace FiveDo.Host;

/// <summary>
/// Coarse compatibility category shown, filtered, and sorted by the game library.
/// It is a display projection of the embedded compatibility grade; it never changes
/// the game database mapping, game fixes, or boot behavior.
/// </summary>
public enum CompatibilityGrade
{
    /// <summary>The catalog has no definite grade (untested, no data, or no entry).</summary>
    Unknown,

    /// <summary>The catalog grades the title playable (including Good and better).</summary>
    Playable,

    /// <summary>The catalog grades the title unplayable or not loadable.</summary>
    Unplayable,
}

/// <summary>
/// Maps embedded compatibility grades to the coarse library category and decorates
/// library entries with it. Grades come from <see cref="CompatibilityCatalog"/>, the same
/// data the **File > Compatibility...** panel shows.
/// </summary>
public static class LibraryCompatibility
{
    /// <summary>Classifies a compatibility catalog grade.</summary>
    /// <param name="grade">Grade text such as "Playable", "Good", "Unplayable", or "No data".</param>
    /// <returns>The coarse library grade; unrecognized or missing text is Unknown.</returns>
    public static CompatibilityGrade Classify(string? grade)
    {
        if (string.IsNullOrWhiteSpace(grade))
        {
            return CompatibilityGrade.Unknown;
        }

        var text = grade.Trim();
        if (IsPlayable(text))
        {
            return CompatibilityGrade.Playable;
        }

        return IsUnplayable(text) ? CompatibilityGrade.Unplayable : CompatibilityGrade.Unknown;
    }

    /// <summary>Gets the library label for a coarse grade.</summary>
    /// <param name="grade">Coarse grade.</param>
    /// <returns>"Playable", "Unplayable", or "Unknown".</returns>
    public static string Label(CompatibilityGrade grade)
    {
        return grade switch
        {
            CompatibilityGrade.Playable => "Playable",
            CompatibilityGrade.Unplayable => "Unplayable",
            _ => "Unknown",
        };
    }

    /// <summary>Decorates an entry with the compatibility grade from the embedded catalog.</summary>
    /// <param name="entry">Scanner result to decorate.</param>
    /// <param name="catalog">Optional catalog override; the embedded catalog is used when omitted.</param>
    /// <returns>A copy of the entry with its compatibility fields set.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the entry is null.</exception>
    public static GameLibraryEntry Apply(GameLibraryEntry entry, CompatibilityCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        CompatibilityInfo? info = (catalog ?? CompatibilityCatalog.Default).Find(entry.Name, entry.Path);
        return entry with
        {
            Compatibility = Classify(info?.Grade),
            CompatibilityGradeText = info?.Grade ?? string.Empty,
        };
    }

    private static bool IsPlayable(string grade)
    {
        return string.Equals(grade, "Playable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(grade, "Good", StringComparison.OrdinalIgnoreCase)
            || string.Equals(grade, "Great", StringComparison.OrdinalIgnoreCase)
            || string.Equals(grade, "Perfect", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnplayable(string grade)
    {
        return string.Equals(grade, "Unplayable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(grade, "Not Loadable", StringComparison.OrdinalIgnoreCase);
    }
}
