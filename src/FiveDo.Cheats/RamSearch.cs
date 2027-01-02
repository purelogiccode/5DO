using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.Cheats;

/// <summary>Value width used by a RAM search.</summary>
public enum RamSearchSize
{
    /// <summary>One-byte value.</summary>
    Byte = 1,

    /// <summary>Two-byte little-endian value.</summary>
    Word = 2,

    /// <summary>Four-byte little-endian value.</summary>
    Dword = 4,
}

/// <summary>Comparison used by a follow-up RAM scan.</summary>
public enum RamSearchComparison
{
    /// <summary>Current value equals the entered value.</summary>
    Equal,

    /// <summary>Current value differs from the entered value.</summary>
    NotEqual,

    /// <summary>Current value is less than the entered value.</summary>
    Less,

    /// <summary>Current value is less than or equal to the entered value.</summary>
    LessOrEqual,

    /// <summary>Current value is greater than the entered value.</summary>
    Greater,

    /// <summary>Current value is greater than or equal to the entered value.</summary>
    GreaterOrEqual,

    /// <summary>Current value differs from the previous scan value.</summary>
    Changed,

    /// <summary>Current value equals the previous scan value.</summary>
    Unchanged,

    /// <summary>Current value is greater than the previous scan value.</summary>
    Increased,

    /// <summary>Current value is less than the previous scan value.</summary>
    Decreased,
}

/// <summary>One scanned guest-RAM address and its value from the previous scan.</summary>
/// <param name="Address">Byte offset in guest RAM.</param>
/// <param name="Value">Value read at the previous scan.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct RamSearchResult(uint Address, uint Value);

/// <summary>Serializable state for a resumable RAM search.</summary>
public sealed class RamSearchDocument
{
    /// <summary>Gets or sets the scanned value width.</summary>
    public RamSearchSize Size { get; set; } = RamSearchSize.Dword;

    /// <summary>Gets or sets the address alignment/step.</summary>
    public int Alignment { get; set; } = 1;

    /// <summary>Gets or sets a value indicating whether the result list was truncated.</summary>
    public bool Truncated { get; set; }

    /// <summary>Gets or sets the candidate addresses, or null for an empty list.</summary>
    public IList<RamSearchResult>? Results { get; set; } = new List<RamSearchResult>();
}

/// <summary>
/// First/next scan RAM search over the guest's CPU-visible memory.
/// </summary>
/// <remarks>
/// A first scan finds every aligned address holding a value. Follow-up scans filter the
/// previous candidates by a comparison (equal, less, greater, changed, and so on). The
/// resulting address/value can be turned into a normal cheat <c>write</c> code; applying
/// that code every frame is the freeze behavior.
/// </remarks>
public sealed class RamSearch
{
    /// <summary>Largest candidate list kept by one scan.</summary>
    public const int MaxResults = 100_000;

    private List<RamSearchResult> _results = [];
    private bool _hasScanned;

    /// <summary>Initializes a search.</summary>
    /// <param name="size">Value width.</param>
    /// <param name="alignment">Address step in bytes, at least the value width.</param>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the size or alignment is invalid.</exception>
    public RamSearch(RamSearchSize size = RamSearchSize.Dword, int alignment = 1)
    {
        if (!Enum.IsDefined(size))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Unknown RAM search width.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(alignment, 1);
        Size = size;
        Alignment = Math.Max(alignment, (int)size);
    }

    /// <summary>Gets the value width.</summary>
    public RamSearchSize Size { get; }

    /// <summary>Gets the address step.</summary>
    public int Alignment { get; }

    /// <summary>Gets a value indicating whether the previous scan hit <see cref="MaxResults"/>.</summary>
    public bool Truncated { get; private set; }

    /// <summary>Gets the candidate addresses from the latest scan.</summary>
    public IReadOnlyList<RamSearchResult> Results => _results;

    /// <summary>Creates a CPU-visible RAM snapshot.</summary>
    /// <param name="ram">Guest RAM accessor.</param>
    /// <param name="length">Number of bytes to copy.</param>
    /// <returns>A byte snapshot in guest byte order.</returns>
    public static byte[] Snapshot(IRam ram, int length)
    {
        ArgumentNullException.ThrowIfNull(ram);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var snapshot = new byte[length];
        for (var address = 0; address < length; address++)
        {
            snapshot[address] = ram.Read8((uint)address);
        }

        return snapshot;
    }

    /// <summary>Finds every address holding an exact value.</summary>
    /// <param name="ram">RAM snapshot.</param>
    /// <param name="value">Value to find.</param>
    /// <returns>The matching candidates.</returns>
    public IReadOnlyList<RamSearchResult> FirstScan(ReadOnlySpan<byte> ram, uint value)
    {
        var results = new List<RamSearchResult>();
        Truncated = false;
        _hasScanned = true;
        long step = Alignment;
        int width = (int)Size;
        for (long address = 0; address + width <= ram.Length; address += step)
        {
            int offset = (int)address;
            uint current = Read(ram, offset, Size);
            if (current != value)
            {
                continue;
            }

            results.Add(new RamSearchResult((uint)offset, current));
            if (results.Count >= MaxResults)
            {
                Truncated = true;
                break;
            }
        }

        _results = results;
        return _results;
    }

    /// <summary>Filters the previous candidates with a comparison.</summary>
    /// <param name="ram">New RAM snapshot.</param>
    /// <param name="comparison">Comparison to apply.</param>
    /// <param name="value">Value for absolute comparisons; ignored by changed/increased.</param>
    /// <returns>The surviving candidates.</returns>
    /// <exception cref="InvalidOperationException">No first scan has been run.</exception>
    public IReadOnlyList<RamSearchResult> NextScan(
        ReadOnlySpan<byte> ram,
        RamSearchComparison comparison,
        uint value = 0)
    {
        if (!Enum.IsDefined(comparison))
        {
            throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "Unknown comparison.");
        }

        if (!_hasScanned)
        {
            throw new InvalidOperationException("Run a first scan before filtering the results.");
        }

        var results = new List<RamSearchResult>(_results.Count);
        Truncated = false;
        int width = (int)Size;
        foreach (RamSearchResult previous in _results)
        {
            if (previous.Address > int.MaxValue)
            {
                continue;
            }

            int address = (int)previous.Address;
            if ((long)address + width > ram.Length)
            {
                continue;
            }

            uint current = Read(ram, address, Size);
            if (!Matches(current, previous.Value, comparison, value))
            {
                continue;
            }

            results.Add(new RamSearchResult(previous.Address, current));
            if (results.Count >= MaxResults)
            {
                Truncated = true;
                break;
            }
        }

        _results = results;
        return _results;
    }

    /// <summary>Clears the candidate list.</summary>
    public void Clear()
    {
        _results = [];
        _hasScanned = false;
        Truncated = false;
    }

    /// <summary>Reads a little-endian value from a RAM snapshot.</summary>
    /// <param name="ram">RAM snapshot.</param>
    /// <param name="address">Byte offset.</param>
    /// <param name="size">Value width.</param>
    /// <returns>The decoded value.</returns>
    public static uint Read(ReadOnlySpan<byte> ram, int address, RamSearchSize size)
    {
        int width = (int)size;
        if (address < 0 || (long)address + width > ram.Length)
        {
            return 0;
        }

        uint value = 0;
        for (var i = 0; i < width; i++)
        {
            value |= (uint)ram[address + i] << (i * 8);
        }

        return value;
    }

    /// <summary>Formats a normal cheat write code for a candidate.</summary>
    /// <param name="result">Candidate address and value.</param>
    /// <param name="size">Value width.</param>
    /// <returns>A <c>write8</c>, <c>write16</c>, or <c>write32</c> statement.</returns>
    public static string WriteCode(RamSearchResult result, RamSearchSize size)
    {
        return size switch
        {
            RamSearchSize.Byte => $"write8 0x{result.Address:x8} = 0x{result.Value & 0xFF:x2}",
            RamSearchSize.Word => $"write16 0x{result.Address:x8} = 0x{result.Value & 0xFFFF:x4}",
            _ => $"write32 0x{result.Address:x8} = 0x{result.Value:x8}",
        };
    }

    /// <summary>Creates a resumable document from the current search.</summary>
    /// <returns>A serializable snapshot.</returns>
    public RamSearchDocument ToDocument()
    {
        return new RamSearchDocument
        {
            Size = Size,
            Alignment = Alignment,
            Truncated = Truncated,
            Results = _results.ToList(),
        };
    }

    /// <summary>Restores a search from a document.</summary>
    /// <param name="document">Saved search.</param>
    /// <returns>The restored search.</returns>
    /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
    public static RamSearch FromDocument(RamSearchDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var search = new RamSearch(document.Size, document.Alignment)
        {
            _results = document.Results?.ToList() ?? [],
            _hasScanned = true,
            Truncated = document.Truncated,
        };
        return search;
    }

    private static bool Matches(
        uint current,
        uint previous,
        RamSearchComparison comparison,
        uint value)
    {
        return comparison switch
        {
            RamSearchComparison.Equal => current == value,
            RamSearchComparison.NotEqual => current != value,
            RamSearchComparison.Less => current < value,
            RamSearchComparison.LessOrEqual => current <= value,
            RamSearchComparison.Greater => current > value,
            RamSearchComparison.GreaterOrEqual => current >= value,
            RamSearchComparison.Changed => current != previous,
            RamSearchComparison.Unchanged => current == previous,
            RamSearchComparison.Increased => current > previous,
            RamSearchComparison.Decreased => current < previous,
            _ => false,
        };
    }
}
