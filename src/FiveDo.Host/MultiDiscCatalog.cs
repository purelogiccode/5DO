using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace FiveDo.Host;

/// <summary>One disc in a detected multi-disc set.</summary>
/// <param name="Entry">Library entry for the disc.</param>
/// <param name="DiscNumber">One-based disc number, or 0 when the title has no marker.</param>
/// <param name="Label">Selector label.</param>
public sealed record MultiDiscDisc(GameLibraryEntry Entry, int DiscNumber, string Label);

/// <summary>A multi-disc set and the currently selected disc.</summary>
/// <param name="BaseTitle">Title with the disc marker removed.</param>
/// <param name="Discs">Discs sorted by disc number.</param>
/// <param name="SelectedIndex">Zero-based index of the entry the details pane was opened from.</param>
public sealed record MultiDiscSet(
    string BaseTitle,
    IReadOnlyList<MultiDiscDisc> Discs,
    int SelectedIndex);

/// <summary>Detects multi-disc library sets from disc markers in their titles.</summary>
public static class MultiDiscCatalog
{
    private static readonly Regex DiscMarker = new(
        @"(?:[\(\[]\s*(?:disc|disk|cd)\s*(?<number>\d+|[a-z])(?:\s+of\s+\d+)?\s*[\)\]]|\s+(?:disc|disk|cd)\s*(?<number>\d+|[a-z])\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));
    private static readonly Regex Whitespace = new(
        @"\s+",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    /// <summary>Finds the set that contains an entry, or null when it is not multi-disc.</summary>
    /// <param name="entry">Selected entry.</param>
    /// <param name="entries">Current library entries.</param>
    /// <returns>The set, or <see langword="null"/> when no sibling discs exist.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
    public static MultiDiscSet? FindSet(
        GameLibraryEntry entry,
        IEnumerable<GameLibraryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entries);
        var (baseTitle, key, _) = Parse(entry);
        if (key.Length == 0)
        {
            return null;
        }

        var discs = new List<(GameLibraryEntry Entry, int Number)>();
        foreach (GameLibraryEntry candidate in entries)
        {
            var (_, candidateKey, number) = Parse(candidate);
            if (string.Equals(candidateKey, key, StringComparison.OrdinalIgnoreCase))
            {
                discs.Add((candidate, number));
            }
        }

        if (discs.Count < 2 || discs.All(disc => disc.Number <= 0))
        {
            return null;
        }

        MultiDiscDisc[] sorted = discs
            .OrderBy(disc => disc.Number <= 0 ? int.MaxValue : disc.Number)
            .ThenBy(disc => disc.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(disc => new MultiDiscDisc(
                disc.Entry,
                disc.Number,
                disc.Number > 0 ? $"Disc {disc.Number}" : disc.Entry.Name))
            .ToArray();
        var selected = Array.FindIndex(
            sorted,
            disc => string.Equals(disc.Entry.Path, entry.Path, StringComparison.OrdinalIgnoreCase));
        return new MultiDiscSet(baseTitle, sorted, Math.Max(0, selected));
    }

    private static (string BaseTitle, string Key, int Number) Parse(GameLibraryEntry entry)
    {
        var name = entry.Name.Trim();
        Match match = DiscMarker.Match(name);
        if (!match.Success)
        {
            return (Clean(name), Clean(name).ToUpperInvariant(), 0);
        }

        var numberText = match.Groups["number"].Value;
        var number = int.TryParse(
                numberText,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var numeric)
            ? numeric
            : char.ToUpperInvariant(numberText[0]) - 'A' + 1;
        var baseTitle = Clean(name.Remove(match.Index, match.Length));
        return (baseTitle, baseTitle.ToUpperInvariant(), Math.Max(1, number));
    }

    private static string Clean(string value)
    {
        var collapsed = Whitespace.Replace(value, " ").Trim();
        return collapsed.Trim(' ', '-', '_', ':', ',', '.');
    }
}
