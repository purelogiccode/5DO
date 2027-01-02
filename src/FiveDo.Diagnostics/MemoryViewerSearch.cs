using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FiveDo.Diagnostics;

/// <summary>Value format used by a memory search.</summary>
public enum MemorySearchKind
{
    /// <summary>UTF-8 text, optionally ASCII case-insensitive.</summary>
    Text,

    /// <summary>Hex bytes such as <c>48 65 6C 6C 6F</c>.</summary>
    Hex,

    /// <summary>One-byte little-endian value.</summary>
    Byte,

    /// <summary>Two-byte little-endian value.</summary>
    Word,

    /// <summary>Four-byte little-endian value.</summary>
    Dword,
}

/// <summary>One memory-search match.</summary>
/// <param name="Region">Region containing the match.</param>
/// <param name="Address">Region-relative address.</param>
/// <param name="AbsoluteAddress">CPU-visible absolute address.</param>
/// <param name="Length">Matched byte count.</param>
/// <param name="Preview">Printable preview of the bytes at the match.</param>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "NotAccessedPositionalProperty.Global",
    Justification = "Public diagnostics DTO consumed by the desktop viewer and CLI JSON.")]
public readonly record struct MemorySearchMatch(
    MemoryRegion Region,
    uint Address,
    uint AbsoluteAddress,
    int Length,
    string Preview);

/// <summary>
/// Searches a captured <see cref="MemoryViewerSnapshot"/> for text, byte patterns, or values.
/// </summary>
/// <remarks>
/// Searches run on the host-copied snapshot, never on the live machine. Numeric matches are
/// naturally aligned to their width; text and hex patterns scan every byte offset.
/// </remarks>
public static class MemoryViewerSearch
{
    /// <summary>Default maximum number of matches returned by one search.</summary>
    public const int DefaultLimit = 1000;

    /// <summary>Searches a snapshot region.</summary>
    /// <param name="snapshot">Snapshot to search.</param>
    /// <param name="region">Region to search.</param>
    /// <param name="kind">Search value format.</param>
    /// <param name="query">Text, hex bytes, or a decimal/hexadecimal number.</param>
    /// <param name="ignoreCase">Use ASCII case-insensitive matching for text searches.</param>
    /// <param name="limit">Maximum matches to return. Defaults to 1000.</param>
    /// <returns>Matches in ascending address order.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="snapshot"/> or <paramref name="query"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="limit"/> is less than one.</exception>
    /// <exception cref="FormatException">Thrown when the query is not valid for the selected format.</exception>
    public static IReadOnlyList<MemorySearchMatch> Find(
        MemoryViewerSnapshot snapshot,
        MemoryRegion region,
        MemorySearchKind kind,
        string query,
        bool ignoreCase = false,
        int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown memory search format.");
        }

        MemoryRegionInfo info = snapshot.GetRegion(region);
        ReadOnlySpan<byte> data = snapshot.Bytes.Slice(info.SnapshotOffset, info.Length);
        int vramBase = snapshot.Layout.VramBase;

        if (kind is MemorySearchKind.Byte or MemorySearchKind.Word or MemorySearchKind.Dword)
        {
            uint value = ParseValue(query);
            int width = kind switch
            {
                MemorySearchKind.Byte => 1,
                MemorySearchKind.Word => 2,
                _ => 4,
            };
            return FindNumeric(data, region, info, vramBase, value, width, limit);
        }

        byte[] pattern = kind == MemorySearchKind.Hex
            ? ParseHex(query)
            : Encoding.UTF8.GetBytes(query);
        if (pattern.Length == 0)
        {
            throw new FormatException("The search value is empty.");
        }

        return FindPattern(data, region, info, vramBase, pattern, ignoreCase && kind == MemorySearchKind.Text, limit);
    }

    /// <summary>Parses a decimal or <c>0x</c>-prefixed hexadecimal value.</summary>
    /// <param name="text">Value text.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">Thrown when the text is not a 32-bit unsigned value.</exception>
    public static uint ParseValue(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var value = text.Trim();
        try
        {
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return uint.Parse(
                    value[2..],
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
            }

            if (value.StartsWith("0d", StringComparison.OrdinalIgnoreCase))
            {
                return uint.Parse(
                    value[2..],
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture);
            }

            return uint.TryParse(
                value,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out uint number)
                ? number
                : uint.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        catch (OverflowException exception)
        {
            throw new FormatException($"'{text}' is not a 32-bit unsigned value.", exception);
        }
    }

    /// <summary>Parses a hexadecimal byte pattern with optional spaces, colons, or dashes.</summary>
    /// <param name="text">Hex bytes such as <c>48 65 6c 6c 6f</c>.</param>
    /// <returns>The decoded bytes.</returns>
    /// <exception cref="FormatException">Thrown when the pattern has non-hex characters or an odd digit count.</exception>
    public static byte[] ParseHex(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var digits = new StringBuilder(text.Length);
        var started = false;
        foreach (char character in text.Trim())
        {
            if (char.IsAsciiHexDigit(character))
            {
                digits.Append(character);
                started = true;
                continue;
            }

            if (started && character is ' ' or '\t' or ':' or '-' or ',')
            {
                continue;
            }

            throw new FormatException(
                $"'{character}' is not a hexadecimal digit or separator.");
        }

        if (digits.Length == 0)
        {
            return [];
        }

        if ((digits.Length & 1) != 0)
        {
            throw new FormatException("A hex search needs an even number of digits.");
        }

        var bytes = new byte[digits.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = byte.Parse(
                digits.ToString(i * 2, 2),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture);
        }

        return bytes;
    }

    private static List<MemorySearchMatch> FindNumeric(
        ReadOnlySpan<byte> data,
        MemoryRegion region,
        MemoryRegionInfo info,
        int vramBase,
        uint value,
        int width,
        int limit)
    {
        var matches = new List<MemorySearchMatch>();
        for (var address = 0; address + width <= data.Length; address += width)
        {
            uint candidate = 0;
            for (var i = 0; i < width; i++)
            {
                candidate |= (uint)data[address + i] << (i * 8);
            }

            if (candidate != value)
            {
                continue;
            }

            matches.Add(CreateMatch(region, info, vramBase, data, address, width));
            if (matches.Count >= limit)
            {
                break;
            }
        }

        return matches;
    }

    private static List<MemorySearchMatch> FindPattern(
        ReadOnlySpan<byte> data,
        MemoryRegion region,
        MemoryRegionInfo info,
        int vramBase,
        ReadOnlySpan<byte> pattern,
        bool ignoreCase,
        int limit)
    {
        var matches = new List<MemorySearchMatch>();
        int last = data.Length - pattern.Length;
        for (var address = 0; address <= last; address++)
        {
            if (!MatchesAt(data, address, pattern, ignoreCase))
            {
                continue;
            }

            matches.Add(CreateMatch(region, info, vramBase, data, address, pattern.Length));
            if (matches.Count >= limit)
            {
                break;
            }
        }

        return matches;
    }

    private static bool MatchesAt(
        ReadOnlySpan<byte> data,
        int address,
        ReadOnlySpan<byte> pattern,
        bool ignoreCase)
    {
        for (var i = 0; i < pattern.Length; i++)
        {
            byte left = data[address + i];
            byte right = pattern[i];
            if (left == right)
            {
                continue;
            }

            if (!ignoreCase || ToLowerAscii(left) != ToLowerAscii(right))
            {
                return false;
            }
        }

        return true;
    }

    private static byte ToLowerAscii(byte value)
    {
        return value is >= (byte)'A' and <= (byte)'Z'
            ? (byte)(value + ('a' - 'A'))
            : value;
    }

    private static MemorySearchMatch CreateMatch(
        MemoryRegion region,
        MemoryRegionInfo info,
        int vramBase,
        ReadOnlySpan<byte> data,
        int address,
        int length)
    {
        int previewLength = Math.Min(DefaultPreviewLength, data.Length - address);
        var preview = new StringBuilder(previewLength);
        for (var i = 0; i < previewLength; i++)
        {
            byte value = data[address + i];
            preview.Append(value is >= 0x20 and <= 0x7E ? (char)value : '.');
        }

        MemoryRegion matchRegion = region;
        uint matchAddress = (uint)address;
        uint absolute = info.BaseAddress + matchAddress;
        if (region == MemoryRegion.All)
        {
            if (address >= vramBase)
            {
                matchRegion = MemoryRegion.Vram;
                matchAddress = (uint)(address - vramBase);
            }
            else
            {
                matchRegion = MemoryRegion.Dram;
            }
        }

        return new MemorySearchMatch(
            matchRegion,
            matchAddress,
            absolute,
            length,
            preview.ToString());
    }

    private const int DefaultPreviewLength = 16;
}
