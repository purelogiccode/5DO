using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace FiveDo.Host;

/// <summary>One screenshot image on disk.</summary>
/// <param name="Path">Absolute file path.</param>
/// <param name="FileName">File name with extension.</param>
/// <param name="GameName">Game title parsed from the file name, or the file stem.</param>
/// <param name="CapturedAt">Timestamp parsed from the file name or the file timestamp.</param>
/// <param name="FrameNumber">Emulated frame parsed from the file name, or -1.</param>
/// <param name="Native">Whether this is the optional native-resolution companion.</param>
public sealed record ScreenshotEntry(
    string Path,
    string FileName,
    string GameName,
    DateTimeOffset CapturedAt,
    long FrameNumber,
    bool Native)
{
    /// <summary>Gets a display caption for the screenshot.</summary>
    public string Caption
    {
        get
        {
            var frame = FrameNumber >= 0
                ? $" · frame {FrameNumber.ToString(CultureInfo.InvariantCulture)}"
                : string.Empty;
            var native = Native ? " · native" : string.Empty;
            return $"{GameName} · {CapturedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}{frame}{native}";
        }
    }
}

/// <summary>Lists, parses, and deletes screenshot images.</summary>
public static class ScreenshotLibrary
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
    };
    private static readonly string[] StampFormats =
    [
        "yyyyMMdd-HHmmssfff",
        "yyyyMMdd-HHmmss",
    ];

    /// <summary>Lists screenshots in a directory, newest first.</summary>
    /// <param name="directory">Screenshot directory.</param>
    /// <param name="gameFilter">Optional case-insensitive game-name substring.</param>
    /// <param name="from">Optional inclusive lower capture-time bound.</param>
    /// <param name="to">Optional inclusive upper capture-time bound.</param>
    /// <returns>Entries sorted by capture time and file name; empty when the directory is absent.</returns>
    public static IReadOnlyList<ScreenshotEntry> List(
        string directory,
        string? gameFilter = null,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return [];
        }

        var normalizedGame = gameFilter?.Trim();
        return ListFiles(directory)
            .Select(Parse)
            .Where(entry => Matches(entry, normalizedGame, from, to))
            .OrderByDescending(entry => entry.CapturedAt)
            .ThenBy(entry => entry.FileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Lists the distinct game names present in a directory.</summary>
    /// <param name="directory">Screenshot directory.</param>
    /// <returns>Game names sorted case-insensitively; empty when the directory is absent.</returns>
    public static IReadOnlyList<string> ListGames(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return [];
        }

        return ListFiles(directory)
            .Select(Parse)
            .Select(entry => entry.GameName)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Copies a screenshot to a new path, creating the destination directory.</summary>
    /// <param name="path">Source screenshot path.</param>
    /// <param name="destination">Destination file path.</param>
    /// <returns>The absolute destination path.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the source does not exist.</exception>
    public static string Export(string path, string destination)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        var source = Path.GetFullPath(path);
        if (!File.Exists(source))
        {
            throw new FileNotFoundException("The screenshot does not exist.", source);
        }

        var target = Path.GetFullPath(destination);
        var directory = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.Copy(source, target, overwrite: true);
        return target;
    }

    private static IEnumerable<string> ListFiles(string directory)
    {
        return Directory.EnumerateFiles(directory)
            .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)));
    }

    private static bool Matches(
        ScreenshotEntry entry,
        string? gameFilter,
        DateTimeOffset? from,
        DateTimeOffset? to)
    {
        if (!string.IsNullOrEmpty(gameFilter)
            && entry.GameName.IndexOf(gameFilter, StringComparison.OrdinalIgnoreCase) < 0)
        {
            return false;
        }

        if (from is { } lower && entry.CapturedAt < lower)
        {
            return false;
        }

        return to is not { } upper || entry.CapturedAt <= upper;
    }

    /// <summary>Parses a screenshot file name.</summary>
    /// <param name="path">Screenshot path.</param>
    /// <returns>The parsed entry.</returns>
    public static ScreenshotEntry Parse(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var fileName = Path.GetFileName(fullPath);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var native = stem.EndsWith("-native", StringComparison.OrdinalIgnoreCase);
        if (native)
        {
            stem = stem[..^"-native".Length];
        }

        DateTimeOffset capturedAt = File.Exists(fullPath)
            ? new DateTimeOffset(File.GetLastWriteTimeUtc(fullPath), TimeSpan.Zero)
            : DateTimeOffset.MinValue;
        long frame = -1;
        var gameName = stem;

        int frameMarker = stem.LastIndexOf("-f", StringComparison.Ordinal);
        if (frameMarker > 0 && TryParseFrameSuffix(stem.AsSpan(frameMarker + 2), out var parsedFrame))
        {
            frame = parsedFrame;
            var prefix = stem[..frameMarker];
            if (TryParseStampAndGame(prefix, out var parsedGame, out var parsedStamp))
            {
                gameName = parsedGame;
                capturedAt = parsedStamp;
            }
            else
            {
                gameName = prefix;
            }
        }

        return new ScreenshotEntry(fullPath, fileName, gameName, capturedAt, frame, native);
    }

    /// <summary>Returns whether a file name follows the generated 5DO screenshot naming scheme.</summary>
    /// <param name="fileName">Screenshot file name.</param>
    /// <returns><see langword="true"/> when the name has a timestamp and frame suffix.</returns>
    internal static bool IsGeneratedFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.EndsWith("-native", StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[..^"-native".Length];
        }

        int frameMarker = stem.LastIndexOf("-f", StringComparison.Ordinal);
        return frameMarker > 0
            && TryParseFrameSuffix(stem.AsSpan(frameMarker + 2), out _)
            && TryParseStampAndGame(stem[..frameMarker], out _, out _);
    }

    private static bool TryParseFrameSuffix(ReadOnlySpan<char> suffix, out long frame)
    {
        frame = 0;
        int separator = suffix.IndexOf('-');
        ReadOnlySpan<char> framePart = separator >= 0 ? suffix[..separator] : suffix;
        if (framePart.IsEmpty
            || !long.TryParse(
                framePart,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out frame))
        {
            return false;
        }

        if (separator < 0)
        {
            return true;
        }

        ReadOnlySpan<char> collision = suffix[(separator + 1)..];
        return !collision.IsEmpty && AllDigits(collision);
    }

    private static bool TryParseStampAndGame(
        string prefix,
        out string gameName,
        out DateTimeOffset capturedAt)
    {
        gameName = prefix;
        capturedAt = default;
        for (int marker = prefix.LastIndexOf('-'); marker > 0; marker = prefix.LastIndexOf('-', marker - 1))
        {
            ReadOnlySpan<char> candidate = prefix.AsSpan(marker + 1);
            foreach (var format in StampFormats)
            {
                if (candidate.Length < format.Length
                    || (candidate.Length > format.Length && candidate[format.Length] != '-'))
                {
                    continue;
                }

                if (DateTimeOffset.TryParseExact(
                    candidate[..format.Length],
                    format,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal,
                    out capturedAt))
                {
                    gameName = prefix[..marker];
                    return true;
                }
            }
        }

        return false;
    }

    private static bool AllDigits(ReadOnlySpan<char> value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Deletes a screenshot, its native companion, and their metadata sidecars.</summary>
    /// <param name="path">Screenshot path.</param>
    /// <returns><see langword="true"/> when the file was deleted; <see langword="false"/> when it was absent.</returns>
    public static bool Delete(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            return false;
        }

        ScreenshotEntry entry = Parse(fullPath);
        var directory = Path.GetDirectoryName(fullPath) ?? string.Empty;
        var fileName = Path.GetFileName(fullPath);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        string baseStem = entry.Native
            ? stem[..^"-native".Length]
            : stem;
        string primary = Path.Combine(directory, baseStem + extension);
        string native = Path.Combine(directory, baseStem + "-native" + extension);

        bool deleted = false;
        foreach (string candidate in new[]
                 {
                     primary,
                     native,
                     ScreenshotMetadata.GetSidecarPath(primary),
                     ScreenshotMetadata.GetSidecarPath(native),
                 }.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            File.Delete(candidate);
            if (string.Equals(candidate, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                deleted = true;
            }
        }

        return deleted;
    }
}
