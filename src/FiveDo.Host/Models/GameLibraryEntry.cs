
using System;
using System.Collections.Generic;
using System.Globalization;

namespace FiveDo.Host;

/// <summary>Emulated platform that owns a library entry.</summary>
public enum GamePlatform
{
    /// <summary>Original 3DO Interactive Multiplayer.</summary>
    ThreeDo,

    /// <summary>3DO M2 / Konami M2 sibling core.</summary>
    M2,
}

/// <summary>One disc found by the library scanner.</summary>
/// <param name="Path">Disc file path.</param>
/// <param name="Format">Container format label.</param>
/// <param name="SectorCount">Number of 2048-byte sectors.</param>
/// <param name="GameId">MD5 game identifier, or empty when the image is unreadable.</param>
/// <param name="Name">Database title, or the file name for unknown discs.</param>
/// <param name="Known">Whether the 4DO game database recognized the disc.</param>
/// <param name="Error">Error message when the image could not be opened.</param>
/// <param name="CoverPath">Cover-art image path, or empty when none was found.</param>
/// <param name="Pending">
/// Whether the entry was listed before its game ID and sector count were computed.
/// </param>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "The game identifier is part of the scanner's public result for host tooling.")]
public sealed record GameLibraryEntry(
    string Path,
    string Format,
    int SectorCount,
    string GameId,
    string Name,
    bool Known,
    string Error,
    string CoverPath = "",
    bool Pending = false)
{
    /// <summary>Gets the release year from the game database or an offline metadata overlay.</summary>
    public string ReleaseYear { get; init; } = string.Empty;

    /// <summary>Gets the publisher from the game database or an offline metadata overlay.</summary>
    public string Publisher { get; init; } = string.Empty;

    /// <summary>Gets the region codes from the game database or an offline metadata overlay.</summary>
    public string Regions { get; init; } = string.Empty;

    /// <summary>Gets the developer from an offline metadata overlay.</summary>
    public string Developer { get; init; } = string.Empty;

    /// <summary>Gets the genre from an offline metadata overlay.</summary>
    public string Genre { get; init; } = string.Empty;

    /// <summary>Gets the supported player count from an offline metadata overlay.</summary>
    public int Players { get; init; }

    /// <summary>Gets the description from an offline metadata overlay.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets the cover-resolution source label, or an empty string.</summary>
    public string CoverSource { get; init; } = string.Empty;

    /// <summary>Gets the cover-match confidence from 0.0 to 1.0.</summary>
    public double CoverConfidence { get; init; }

    /// <summary>Gets the cover alias or file name that matched.</summary>
    public string CoverMatchName { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the user marked this disc as a favorite.</summary>
    public bool Favorite { get; init; }

    /// <summary>Gets the accumulated play time in seconds.</summary>
    public long PlaytimeSeconds { get; init; }

    /// <summary>Gets the UTC timestamp of the last launch or play session.</summary>
    public DateTime? LastPlayedUtc { get; init; }

    /// <summary>Gets the number of times the disc was opened.</summary>
    public int LaunchCount { get; init; }

    /// <summary>Gets the emulated platform for this entry.</summary>
    public GamePlatform Platform { get; init; } = GamePlatform.ThreeDo;

    /// <summary>Gets a value indicating whether this entry belongs to the 3DO M2 core.</summary>
    public bool IsM2 => Platform == GamePlatform.M2;

    /// <summary>Gets the M2 board set name when <see cref="Platform"/> is <see cref="GamePlatform.M2"/>.</summary>
    public string M2SetName { get; init; } = string.Empty;

    /// <summary>Gets the paired M2 ROM ZIP path when <see cref="Platform"/> is <see cref="GamePlatform.M2"/>.</summary>
    public string M2RomZipPath { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the user hid this game from the main library.</summary>
    public bool Hidden { get; init; }

    /// <summary>Gets the user collections that contain this game.</summary>
    public IReadOnlyList<string> Collections { get; init; } = [];

    /// <summary>Gets the user completion state, or <see cref="LibraryCompletionStatus.Unset"/>.</summary>
    public LibraryCompletionStatus CompletionStatus { get; init; }

    /// <summary>Gets the UTC completion timestamp, or <see langword="null"/>.</summary>
    public DateTime? CompletedAtUtc { get; init; }

    /// <summary>Gets the user's private note for this game, or an empty string.</summary>
    public string Notes { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the user wrote a note for this game.</summary>
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    /// <summary>Gets a value indicating whether the game is marked completed.</summary>
    public bool IsCompleted => CompletionStatus == LibraryCompletionStatus.Completed;

    /// <summary>Gets a value indicating whether the game is marked abandoned.</summary>
    public bool IsAbandoned => CompletionStatus == LibraryCompletionStatus.Abandoned;

    /// <summary>Gets a value indicating whether the game is marked as being played.</summary>
    public bool IsPlaying => CompletionStatus == LibraryCompletionStatus.Playing;

    /// <summary>Gets a value indicating whether a completion badge should be shown.</summary>
    public bool HasCompletionBadge => CompletionStatus != LibraryCompletionStatus.Unset;

    /// <summary>Gets the compact completion badge text.</summary>
    public string CompletionBadge => CompletionStatus switch
    {
        LibraryCompletionStatus.Playing => "Playing",
        LibraryCompletionStatus.Completed => "Completed",
        LibraryCompletionStatus.Abandoned => "Abandoned",
        _ => string.Empty,
    };

    /// <summary>Gets the completion summary shown by the details window and tooltips.</summary>
    public string CompletionText
    {
        get
        {
            if (CompletionStatus == LibraryCompletionStatus.Unset)
            {
                return string.Empty;
            }

            return CompletedAtUtc is null
                ? CompletionBadge
                : string.Create(
                    CultureInfo.CurrentCulture,
                    $"{CompletionBadge} on {CompletedAtUtc.Value.ToLocalTime():d}");
        }
    }

    /// <summary>Gets the completion tooltip text.</summary>
    public string CompletionTip => CompletionStatus switch
    {
        LibraryCompletionStatus.Playing => "Marked as playing.",
        LibraryCompletionStatus.Completed => CompletedAtUtc is null
            ? "Marked completed."
            : $"Marked completed on {CompletedAtUtc.Value.ToLocalTime():d}.",
        LibraryCompletionStatus.Abandoned => "Marked abandoned.",
        _ => string.Empty,
    };

    /// <summary>Gets the coarse compatibility grade from the embedded catalog.</summary>
    public CompatibilityGrade Compatibility { get; init; }

    /// <summary>Gets the raw catalog grade text, or an empty string when the title is not graded.</summary>
    public string CompatibilityGradeText { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the catalog has a definite compatibility grade.</summary>
    public bool HasCompatibilityBadge => Compatibility != CompatibilityGrade.Unknown;

    /// <summary>Gets the compact compatibility badge text.</summary>
    public string CompatibilityBadge => Compatibility switch
    {
        CompatibilityGrade.Playable => "Playable",
        CompatibilityGrade.Unplayable => "Unplayable",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether the catalog grades the game playable.</summary>
    public bool IsCompatibilityPlayable => Compatibility == CompatibilityGrade.Playable;

    /// <summary>Gets a value indicating whether the catalog grades the game unplayable.</summary>
    public bool IsCompatibilityUnplayable => Compatibility == CompatibilityGrade.Unplayable;

    /// <summary>Gets the compatibility tooltip text.</summary>
    public string CompatibilityTip => Compatibility switch
    {
        CompatibilityGrade.Playable =>
            "Compatibility: playable. Open File > Compatibility... for notes and recommendations.",
        CompatibilityGrade.Unplayable =>
            "Compatibility: unplayable. Open File > Compatibility... for known issues.",
        _ => string.Empty,
    };

    /// <summary>Gets a value indicating whether the game has enabled in-memory patches.</summary>
    public bool HasGamePatches { get; init; }

    /// <summary>Gets the compact game-patch badge text.</summary>
    public string GamePatchBadge { get; init; } = string.Empty;

    /// <summary>Gets the game-patch tooltip text.</summary>
    public string GamePatchTip { get; init; } = string.Empty;

    /// <summary>Gets the comma-separated collection names for display.</summary>
    public string CollectionsText => Collections.Count == 0
        ? string.Empty
        : string.Join(", ", Collections);

    /// <summary>Gets the favorite indicator shown by the desktop shell.</summary>
    public string FavoriteGlyph => Favorite ? "★" : "☆";

    /// <summary>Gets a compact metadata line for the library views.</summary>
    public string MetadataText
    {
        get
        {
            var parts = new List<string>(4);
            Add(parts, ReleaseYear);
            Add(parts, Publisher);
            Add(parts, Developer);
            Add(parts, Genre);
            Add(parts, Regions);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Gets the accumulated play time formatted for the library views.</summary>
    public string PlaytimeText => PlaytimeSeconds <= 0
        ? string.Empty
        : FormatPlaytime(PlaytimeSeconds);

    /// <summary>Gets the last-played timestamp formatted for the library views.</summary>
    public string LastPlayedText => LastPlayedUtc is null
        ? string.Empty
        : LastPlayedUtc.Value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    /// <summary>Gets a detailed tooltip line for the library views.</summary>
    public string DetailText
    {
        get
        {
            var parts = new List<string>(7);
            Add(parts, MetadataText);
            Add(parts, Players > 0 ? string.Create(CultureInfo.InvariantCulture, $"{Players} players") : string.Empty);
            Add(parts, CompletionText);
            Add(parts, PlaytimeText.Length == 0 ? string.Empty : $"Played {PlaytimeText}");
            Add(parts, LaunchCount > 0 ? string.Create(CultureInfo.InvariantCulture, $"Launched {LaunchCount} times") : string.Empty);
            Add(parts, HasNotes ? $"Note: {Notes}" : string.Empty);
            Add(parts, Description);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Gets the cached disc-health status, or <see cref="DiscHealthStatus.Unknown"/>.</summary>
    public DiscHealthStatus DumpStatus { get; init; }

    /// <summary>Gets the matched DAT game name, or an empty string.</summary>
    public string DumpGameName { get; init; } = string.Empty;

    /// <summary>Gets the disc-health detail (hashes, DAT match, or read error).</summary>
    public string DumpDetail { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the disc has a current health result.</summary>
    public bool HasDumpBadge => DumpStatus != DiscHealthStatus.Unknown;

    /// <summary>Gets the compact disc-health badge text.</summary>
    public string DumpBadge => DumpStatus switch
    {
        DiscHealthStatus.Verified => "Known dump",
        DiscHealthStatus.Mismatch => "Not in DAT",
        DiscHealthStatus.ReadError => "Read error",
        DiscHealthStatus.NoDat => "Checked",
        _ => string.Empty,
    };

    /// <summary>Gets the disc-health tooltip text.</summary>
    public string DumpTip
    {
        get
        {
            if (DumpStatus == DiscHealthStatus.Unknown)
            {
                return string.Empty;
            }

            var parts = new List<string>(2) { DumpBadge };
            Add(parts, DumpGameName);
            Add(parts, DumpDetail);
            return string.Join(" · ", parts);
        }
    }

    private static void Add(List<string> parts, string value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            parts.Add(value.Trim());
        }
    }

    private static string FormatPlaytime(long seconds)
    {
        if (seconds >= 3600)
        {
            return string.Create(
                CultureInfo.InvariantCulture,
                $"{seconds / 3600}h {seconds % 3600 / 60:00}m");
        }

        return seconds >= 60
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}m")
            : string.Create(CultureInfo.InvariantCulture, $"{seconds}s");
    }
}
