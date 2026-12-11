using System;
using System.Collections.Generic;
using System.Linq;

namespace FiveDo.Host;

/// <summary>
/// Metadata facets applied on top of the library search and collection filter.
/// Empty strings and a zero player count mean "any".
/// </summary>
public sealed record LibraryFacets
{
    /// <summary>Gets the empty facet set.</summary>
    public static LibraryFacets Empty { get; } = new();

    /// <summary>Gets or sets the exact genre facet.</summary>
    public string Genre { get; init; } = string.Empty;

    /// <summary>Gets or sets the exact publisher facet.</summary>
    public string Publisher { get; init; } = string.Empty;

    /// <summary>Gets or sets the exact release-year facet.</summary>
    public string ReleaseYear { get; init; } = string.Empty;

    /// <summary>Gets or sets the region token facet.</summary>
    public string Region { get; init; } = string.Empty;

    /// <summary>Gets or sets the exact player-count facet.</summary>
    public int Players { get; init; }

    /// <summary>Gets or sets the user collection facet.</summary>
    public string Collection { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether no facet is active.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(Genre)
        && string.IsNullOrWhiteSpace(Publisher)
        && string.IsNullOrWhiteSpace(ReleaseYear)
        && string.IsNullOrWhiteSpace(Region)
        && Players <= 0
        && string.IsNullOrWhiteSpace(Collection);

    /// <summary>Gets the number of active facets.</summary>
    public int Count
    {
        get
        {
            var count = 0;
            count += string.IsNullOrWhiteSpace(Genre) ? 0 : 1;
            count += string.IsNullOrWhiteSpace(Publisher) ? 0 : 1;
            count += string.IsNullOrWhiteSpace(ReleaseYear) ? 0 : 1;
            count += string.IsNullOrWhiteSpace(Region) ? 0 : 1;
            count += Players > 0 ? 1 : 0;
            count += string.IsNullOrWhiteSpace(Collection) ? 0 : 1;
            return count;
        }
    }

    /// <summary>Checks whether an entry satisfies every active facet.</summary>
    /// <param name="entry">Library entry.</param>
    /// <returns><see langword="true"/> when the entry should remain visible.</returns>
    public bool Matches(GameLibraryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return MatchesText(entry.Genre, Genre)
            && MatchesText(entry.Publisher, Publisher)
            && MatchesText(entry.ReleaseYear, ReleaseYear)
            && MatchesRegion(entry.Regions, Region)
            && (Players <= 0 || entry.Players == Players)
            && MatchesCollection(entry.Collections, Collection);
    }

    private static bool MatchesText(string value, string facet)
    {
        return string.IsNullOrWhiteSpace(facet)
            || string.Equals(value.Trim(), facet.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesRegion(string regions, string facet)
    {
        if (string.IsNullOrWhiteSpace(facet))
        {
            return true;
        }

        foreach (var token in regions.Split(
                     [',', ';', '/', '|', ' '],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(token, facet.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesCollection(IReadOnlyList<string> collections, string facet)
    {
        return string.IsNullOrWhiteSpace(facet)
            || collections.Any(collection => string.Equals(
                collection,
                facet.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>Distinct facet values available in the current library.</summary>
/// <param name="Genres">Genre values.</param>
/// <param name="Publishers">Publisher values.</param>
/// <param name="ReleaseYears">Release-year values.</param>
/// <param name="Regions">Region tokens.</param>
/// <param name="Players">Player counts greater than zero.</param>
/// <param name="Collections">User collection names.</param>
public sealed record LibraryFacetOptions(
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Publishers,
    IReadOnlyList<string> ReleaseYears,
    IReadOnlyList<string> Regions,
    IReadOnlyList<int> Players,
    IReadOnlyList<string> Collections)
{
    /// <summary>Builds facet options from the current library entries.</summary>
    /// <param name="entries">Entries to inspect.</param>
    /// <param name="collections">Optional user collections; entries' collections are used when omitted.</param>
    /// <returns>Sorted, distinct values.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the entries are null.</exception>
    public static LibraryFacetOptions Create(
        IEnumerable<GameLibraryEntry> entries,
        IEnumerable<string>? collections = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        GameLibraryEntry[] array = entries.ToArray();
        string[] regions = array
            .SelectMany(entry => entry.Regions.Split(
                [',', ';', '/', '|', ' '],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        int[] players = array
            .Select(entry => entry.Players)
            .Where(value => value > 0)
            .Distinct()
            .Order()
            .ToArray();
        string[] collectionNames = Distinct(
            collections ?? array.SelectMany(entry => entry.Collections));
        return new LibraryFacetOptions(
            Distinct(array.Select(entry => entry.Genre)),
            Distinct(array.Select(entry => entry.Publisher)),
            Distinct(array.Select(entry => entry.ReleaseYear)),
            regions,
            players,
            collectionNames);
    }

    private static string[] Distinct(IEnumerable<string> values)
    {
        return values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
