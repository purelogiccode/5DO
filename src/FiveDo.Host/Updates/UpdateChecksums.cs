using System;
using System.Collections.Generic;
using System.IO;

namespace FiveDo.Host.Updates;

/// <summary>
/// Parses the release <c>SHA256SUMS.txt</c> manifest.
/// </summary>
/// <remarks>
/// The release workflow writes the standard <c>sha256sum</c> format
/// (<c>&lt;64 hex characters&gt;  &lt;file name&gt;</c>). Lines may also use a single
/// space or the binary marker <c>*</c>. Blank lines and lines beginning with <c>#</c>
/// are ignored. The manifest is downloaded over HTTPS and is the trust anchor for an
/// unsigned update.
/// </remarks>
public sealed class UpdateChecksums
{
    private const int Sha256HexLength = 64;

    private readonly Dictionary<string, string> _hashes;

    private UpdateChecksums(Dictionary<string, string> hashes)
    {
        _hashes = hashes;
    }

    /// <summary>Gets the number of file entries in the manifest.</summary>
    public int Count => _hashes.Count;

    /// <summary>Parses a checksum manifest.</summary>
    /// <param name="text">Manifest text.</param>
    /// <returns>The parsed manifest.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="InvalidDataException">Thrown when the manifest is empty or malformed.</exception>
    public static UpdateChecksums Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r').Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var separator = line.IndexOfAny([' ', '\t']);
            if (separator != Sha256HexLength)
            {
                throw new InvalidDataException(
                    $"The checksum line '{line}' does not contain a 64-character SHA-256 value.");
            }

            var hash = line[..Sha256HexLength];
            if (!IsHex(hash))
            {
                throw new InvalidDataException(
                    $"The checksum line '{line}' contains a non-hexadecimal SHA-256 value.");
            }

            var name = line[(separator + 1)..].TrimStart();
            if (name.StartsWith('*'))
            {
                name = name[1..];
            }

            if (name.Length == 0)
            {
                throw new InvalidDataException("A checksum line has no file name.");
            }

            var fileName = Path.GetFileName(name);
            if (!string.Equals(fileName, name, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"The checksum entry '{name}' must be a plain file name.");
            }

            hashes[fileName] = hash.ToLowerInvariant();
        }

        if (hashes.Count == 0)
        {
            throw new InvalidDataException("The checksum manifest contains no entries.");
        }

        return new UpdateChecksums(hashes);
    }

    /// <summary>Gets the SHA-256 for a file, or <see langword="null"/> when it is absent.</summary>
    /// <param name="fileName">Asset file name.</param>
    /// <returns>Lowercase SHA-256, or <see langword="null"/>.</returns>
    public string? GetSha256(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        return _hashes.TryGetValue(Path.GetFileName(fileName.Trim()), out var hash) ? hash : null;
    }

    private static bool IsHex(string value)
    {
        foreach (var character in value)
        {
            if (!char.IsAsciiHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }
}
