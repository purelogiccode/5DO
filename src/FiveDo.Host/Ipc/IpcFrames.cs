using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace FiveDo.Host.Ipc;

/// <summary>Signals that a frame line exceeded the reader's size limit.</summary>
internal sealed class IpcFrameTooLargeException : Exception
{
    public IpcFrameTooLargeException()
        : base("The request line is too large.")
    {
    }

    public IpcFrameTooLargeException(string message)
        : base(message)
    {
    }

    public IpcFrameTooLargeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Reads newline-delimited UTF-8 JSON frames from a stream with a hard size limit.
/// </summary>
internal sealed class IpcFrameReader
{
    private static readonly byte[] NewLine = [(byte)'\n'];

    private readonly Stream _stream;
    private readonly int _maxLineBytes;
    private readonly byte[] _buffer = new byte[4096];
    private readonly byte[] _line;
    private int _start;
    private int _end;

    public IpcFrameReader(Stream stream, int maxLineBytes = IpcProtocol.MaxRequestBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLineBytes);
        _stream = stream;
        _maxLineBytes = maxLineBytes;
        _line = new byte[maxLineBytes + 1];
    }

    /// <summary>Reads the next line, or <see langword="null"/> at end of stream.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The decoded line without its terminator.</returns>
    /// <exception cref="IpcFrameTooLargeException">The line exceeded the size limit.</exception>
    public async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        var length = 0;
        while (true)
        {
            if (_start < _end)
            {
                int newline = Array.IndexOf(_buffer, NewLine[0], _start, _end - _start);
                if (newline >= 0)
                {
                    int count = newline - _start;
                    EnsureRoom(length, count);
                    Buffer.BlockCopy(_buffer, _start, _line, length, count);
                    length += count;
                    _start = newline + 1;
                    return Decode(length);
                }

                int remaining = _end - _start;
                EnsureRoom(length, remaining);
                Buffer.BlockCopy(_buffer, _start, _line, length, remaining);
                length += remaining;
                _start = 0;
                _end = 0;
            }

            if (_start >= _end)
            {
                _start = 0;
                _end = 0;
                int read = await _stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return length == 0 ? null : Decode(length);
                }

                _end = read;
            }
        }
    }

    private void EnsureRoom(int length, int count)
    {
        if (length + count > _maxLineBytes)
        {
            throw new IpcFrameTooLargeException();
        }
    }

    private string Decode(int length)
    {
        if (length > 0 && _line[length - 1] == (byte)'\r')
        {
            length--;
        }

        return Encoding.UTF8.GetString(_line, 0, length);
    }
}

/// <summary>Writes newline-delimited UTF-8 JSON frames to a stream.</summary>
internal static class IpcFrameWriter
{
    private static readonly byte[] NewLine = [(byte)'\n'];

    /// <summary>Writes one frame and flushes the stream.</summary>
    /// <param name="stream">Destination stream.</param>
    /// <param name="payload">UTF-8 JSON payload without a terminator.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the frame is flushed.</returns>
    public static async ValueTask WriteAsync(
        Stream stream,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken)
    {
        if (payload.Length > IpcProtocol.MaxResponseBytes)
        {
            throw new InvalidOperationException("The IPC response exceeded the protocol limit.");
        }

        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
