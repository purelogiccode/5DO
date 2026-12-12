using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;

namespace FiveDo.Storage;

/// <summary>
/// A sparse, immutable record of the bytes changed by an in-memory disc patch.
/// </summary>
/// <remarks>
/// Only byte ranges that differ from the source image are stored. The length can grow
/// when a BPS or xdelta3 patch declares a larger target image. Patches that shrink an
/// image are supported through <see cref="PatchOverlayStream.SetLength"/>.
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "ChangedBytes is diagnostic metadata for tests and tooling.")]
public sealed class PatchOverlay
{
    private readonly OverlayRange[] _ranges;

    internal PatchOverlay(long length, OverlayRange[] ranges, long changedBytes)
    {
        Length = length;
        _ranges = ranges;
        ChangedBytes = changedBytes;
    }

    /// <summary>Gets the patched image length in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets the number of stored changed-byte ranges.</summary>
    public int RangeCount => _ranges.Length;

    /// <summary>Gets the number of changed bytes stored by the overlay.</summary>
    public long ChangedBytes { get; }

    internal OverlayRange[] Ranges => _ranges;

    internal void Read(long offset, Span<byte> destination, Stream baseline)
    {
        OverlayReader.Read(_ranges, offset, destination, baseline);
    }
}

/// <summary>One contiguous changed-byte range in a <see cref="PatchOverlay"/>.</summary>
internal sealed class OverlayRange
{
    public OverlayRange(long start, byte[] buffer, int length)
    {
        Start = start;
        Buffer = buffer;
        Length = length;
    }

    public long Start { get; set; }

    public byte[] Buffer { get; set; }

    public int Length { get; set; }

    public long End => Start + Length;
}

/// <summary>
/// A write target that stores only bytes differing from a baseline image.
/// </summary>
/// <remarks>
/// The IPS/BPS/xdelta3 appliers are stream based. This stream lets them run against a
/// disc source without materializing the whole patched image: writes that match the
/// baseline are discarded and writes that change bytes are kept as sparse ranges.
/// Reads return the effective patched value, which is required by BPS target copies and
/// by the CRC/SHA checks at the end of an apply.
/// </remarks>
internal sealed class PatchOverlayStream : Stream
{
    private readonly Stream _baseline;
    private readonly List<OverlayRange> _ranges = [];
    private readonly long _maximumLength;
    private long _length;
    private long _position;

    public PatchOverlayStream(Stream baseline, long maximumLength)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        _baseline = baseline;
        _length = baseline.Length;
        _maximumLength = maximumLength;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => true;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public PatchOverlay Seal()
    {
        var ranges = new OverlayRange[_ranges.Count];
        long changed = 0;
        for (var i = 0; i < _ranges.Count; i++)
        {
            OverlayRange range = _ranges[i];
            byte[] data = range.Buffer.AsSpan(0, range.Length).ToArray();
            ranges[i] = new OverlayRange(range.Start, data, data.Length);
            changed += data.Length;
        }

        return new PatchOverlay(_length, ranges, changed);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        if (_position >= _length || buffer.Length == 0)
        {
            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _length - _position);
        OverlayReader.Read(_ranges, _position, buffer[..count], _baseline);
        _position += count;
        return count;
    }

    public override int ReadByte()
    {
        Span<byte> value = stackalloc byte[1];
        return Read(value) == 1 ? value[0] : -1;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        Write(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        long end = checked(_position + buffer.Length);
        if (end > _maximumLength)
        {
            throw new DiscPatchException(
                $"The patched image would be {end} bytes, beyond the {_maximumLength}-byte limit.");
        }

        if (end > _length)
        {
            _length = end;
        }

        byte[] scratch = ArrayPool<byte>.Shared.Rent(Math.Min(64 * 1024, Math.Max(1, buffer.Length)));
        try
        {
            var consumed = 0;
            while (consumed < buffer.Length)
            {
                int chunk = Math.Min(scratch.Length, buffer.Length - consumed);
                ReadOnlySpan<byte> source = buffer.Slice(consumed, chunk);
                Span<byte> current = scratch.AsSpan(0, chunk);
                OverlayReader.Read(_ranges, _position + consumed, current, _baseline);

                var runStart = -1;
                for (var i = 0; i < chunk; i++)
                {
                    bool differs = source[i] != current[i];
                    if (differs && runStart < 0)
                    {
                        runStart = i;
                    }
                    else if (!differs && runStart >= 0)
                    {
                        StoreRange(_position + consumed + runStart, source[runStart..i]);
                        runStart = -1;
                    }
                }

                if (runStart >= 0)
                {
                    StoreRange(
                        _position + consumed + runStart,
                        source[runStart..]);
                }

                consumed += chunk;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }

        _position = end;
    }

    public override void WriteByte(byte value)
    {
        long end = _position + 1;
        if (end > _maximumLength)
        {
            throw new DiscPatchException(
                $"The patched image would be {end} bytes, beyond the {_maximumLength}-byte limit.");
        }

        if (end > _length)
        {
            _length = end;
        }

        Span<byte> current = stackalloc byte[1];
        OverlayReader.Read(_ranges, _position, current, _baseline);
        if (current[0] != value)
        {
            Span<byte> written = stackalloc byte[1];
            written[0] = value;
            StoreRange(_position, written);
        }

        _position = end;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown seek origin."),
        };
        if (target < 0)
        {
            throw new IOException("Cannot seek before the start of the patched image.");
        }

        _position = target;
        return target;
    }

    public override void SetLength(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (value > _maximumLength)
        {
            throw new DiscPatchException(
                $"The patched image would be {value} bytes, beyond the {_maximumLength}-byte limit.");
        }

        if (value < _length)
        {
            for (var i = _ranges.Count - 1; i >= 0; i--)
            {
                OverlayRange range = _ranges[i];
                if (range.Start >= value)
                {
                    _ranges.RemoveAt(i);
                    continue;
                }

                long keep = value - range.Start;
                if (keep < range.Length)
                {
                    _ranges[i] = new OverlayRange(
                        range.Start,
                        range.Buffer.AsSpan(0, (int)keep).ToArray(),
                        (int)keep);
                }

                break;
            }
        }

        _length = value;
        if (_position > value)
        {
            _position = value;
        }
    }

    public override void Flush()
    {
    }

    private void StoreRange(long start, ReadOnlySpan<byte> data)
    {
        while (data.Length > 0)
        {
            int containing = FindRangeContaining(start);
            if (containing >= 0)
            {
                OverlayRange range = _ranges[containing];
                var offset = (int)(start - range.Start);
                int copy = Math.Min(data.Length, range.Length - offset);
                data[..copy].CopyTo(range.Buffer.AsSpan(offset));
                start += copy;
                data = data[copy..];
                continue;
            }

            int next = FindNextRangeIndex(start);
            long gapEnd = next < _ranges.Count ? _ranges[next].Start : long.MaxValue;
            int count = (int)Math.Min(data.Length, gapEnd - start);
            InsertRange(start, data[..count]);
            start += count;
            data = data[count..];
        }
    }

    private void InsertRange(long start, ReadOnlySpan<byte> data)
    {
        int index = FindNextRangeIndex(start);
        long end = start + data.Length;

        if (index > 0)
        {
            OverlayRange previous = _ranges[index - 1];
            if (previous.End == start)
            {
                AppendRange(previous, data);
                if (index < _ranges.Count && _ranges[index].Start == previous.End)
                {
                    OverlayRange following = _ranges[index];
                    AppendRange(previous, following.Buffer.AsSpan(0, following.Length));
                    _ranges.RemoveAt(index);
                }

                return;
            }
        }

        if (index < _ranges.Count)
        {
            OverlayRange following = _ranges[index];
            if (following.Start == end)
            {
                var merged = new byte[data.Length + following.Length];
                data.CopyTo(merged);
                following.Buffer.AsSpan(0, following.Length).CopyTo(merged.AsSpan(data.Length));
                following.Start = start;
                following.Buffer = merged;
                following.Length = merged.Length;
                return;
            }
        }

        _ranges.Insert(index, new OverlayRange(start, data.ToArray(), data.Length));
    }

    private static void AppendRange(OverlayRange range, ReadOnlySpan<byte> data)
    {
        int needed = range.Length + data.Length;
        if (needed > range.Buffer.Length)
        {
            var expanded = new byte[Math.Max(needed, range.Buffer.Length * 2)];
            range.Buffer.AsSpan(0, range.Length).CopyTo(expanded);
            range.Buffer = expanded;
        }

        data.CopyTo(range.Buffer.AsSpan(range.Length));
        range.Length = needed;
    }

    private int FindRangeContaining(long offset)
    {
        int index = FindNextRangeIndex(offset) - 1;
        if (index >= 0 && offset < _ranges[index].End)
        {
            return index;
        }

        return -1;
    }

    private int FindNextRangeIndex(long offset)
    {
        var low = 0;
        var high = _ranges.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_ranges[middle].Start <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}

/// <summary>Reads effective overlay bytes from sparse ranges and a baseline stream.</summary>
internal static class OverlayReader
{
    public static void Read(
        IReadOnlyList<OverlayRange> ranges,
        long offset,
        Span<byte> destination,
        Stream baseline)
    {
        var written = 0;
        while (written < destination.Length)
        {
            long current = offset + written;
            int containing = FindContaining(ranges, current);
            if (containing >= 0)
            {
                OverlayRange range = ranges[containing];
                int rangeOffset = (int)(current - range.Start);
                int copy = Math.Min(destination.Length - written, range.Length - rangeOffset);
                range.Buffer.AsSpan(rangeOffset, copy).CopyTo(destination[written..]);
                written += copy;
                continue;
            }

            int next = FindNext(ranges, current);
            long gapEnd = next < ranges.Count ? ranges[next].Start : long.MaxValue;
            int gap = (int)Math.Min(destination.Length - written, gapEnd - current);
            ReadBaseline(baseline, current, destination.Slice(written, gap));
            written += gap;
        }
    }

    private static void ReadBaseline(Stream baseline, long offset, Span<byte> destination)
    {
        if (offset >= baseline.Length)
        {
            destination.Clear();
            return;
        }

        baseline.Position = offset;
        var read = 0;
        while (read < destination.Length)
        {
            int count = baseline.Read(destination[read..]);
            if (count <= 0)
            {
                break;
            }

            read += count;
        }

        if (read < destination.Length)
        {
            destination[read..].Clear();
        }
    }

    private static int FindContaining(IReadOnlyList<OverlayRange> ranges, long offset)
    {
        int index = FindNext(ranges, offset) - 1;
        return index >= 0 && offset < ranges[index].End ? index : -1;
    }

    private static int FindNext(IReadOnlyList<OverlayRange> ranges, long offset)
    {
        var low = 0;
        var high = ranges.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (ranges[middle].Start <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}
