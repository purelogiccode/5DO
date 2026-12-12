using System;
using System.IO;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>
/// Adapts a cooked <see cref="IDiscSource"/> to a seekable, read-only stream of
/// 2048-byte user-data sectors.
/// </summary>
/// <remarks>
/// The in-memory patch applier and the overlay reader both need random byte access.
/// This adapter keeps one sector cached so the byte-oriented patch code does not turn
/// every field read into a separate disc read.
/// </remarks>
internal sealed class DiscSourceStream : Stream
{
    /// <summary>The cooked sector size exposed by <see cref="IDiscSource"/>.</summary>
    public const int SectorBytes = 2048;

    private readonly IDiscSource _source;
    private readonly byte[] _sector = new byte[SectorBytes];
    private long _sectorLba = -1;
    private long _position;
    private readonly long _length;

    /// <summary>Initializes a stream over a disc source.</summary>
    /// <param name="source">Disc source to read.</param>
    public DiscSourceStream(IDiscSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _length = (long)source.SectorCount * SectorBytes;
    }

    /// <inheritdoc />
    public override bool CanRead => true;

    /// <inheritdoc />
    public override bool CanSeek => true;

    /// <inheritdoc />
    public override bool CanWrite => false;

    /// <inheritdoc />
    public override long Length => _length;

    /// <inheritdoc />
    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        if (_position >= _length || buffer.Length == 0)
        {
            return 0;
        }

        var available = (int)Math.Min(buffer.Length, _length - _position);
        var written = 0;
        while (written < available)
        {
            long lba = (_position + written) / SectorBytes;
            var sectorOffset = (int)((_position + written) % SectorBytes);
            if (_sectorLba != lba)
            {
                _source.ReadSector(checked((int)lba), _sector);
                _sectorLba = lba;
            }

            var copy = Math.Min(available - written, SectorBytes - sectorOffset);
            _sector.AsSpan(sectorOffset, copy).CopyTo(buffer[written..]);
            written += copy;
        }

        _position += written;
        return written;
    }

    /// <inheritdoc />
    public override int ReadByte()
    {
        Span<byte> value = stackalloc byte[1];
        return Read(value) == 1 ? value[0] : -1;
    }

    /// <inheritdoc />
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
            throw new IOException("Cannot seek before the start of the disc image.");
        }

        _position = target;
        return target;
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override void SetLength(long value) =>
        throw new NotSupportedException("The disc source stream is read-only.");

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The disc source stream is read-only.");

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer) =>
        throw new NotSupportedException("The disc source stream is read-only.");
}
