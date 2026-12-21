using System;
using System.Buffers.Binary;
using System.IO;

namespace FiveDo.M2;

/// <summary>
/// Writes M2 stereo PCM samples to a 44.1 kHz, 16-bit WAV file.
/// </summary>
/// <remarks>
/// Samples are buffered in 64 KB blocks and the RIFF/data sizes are patched when the sink
/// is disposed. Callers should dispose the sink (for example with a <c>using</c> statement)
/// before reading the completed file.
/// </remarks>
public sealed class M2WavAudioSink : IM2AudioSink, IDisposable
{
    private const int HeaderSize = 44;
    private const int BufferSize = 64 * 1024;
    private const int Channels = 2;
    private const int BitsPerSample = 16;
    private const int BlockAlign = Channels * (BitsPerSample / 8);

    private readonly FileStream _stream;
    private readonly byte[] _buffer = new byte[BufferSize];
    private readonly long _maxFrames;
    private int _bufferFill;
    private long _dataBytes;
    private long _frameCount;
    private bool _disposed;

    /// <summary>Initializes a WAV sink that creates or truncates the file at <paramref name="path"/>.</summary>
    /// <param name="path">Destination WAV path. Missing parent directories are created.</param>
    /// <param name="maxFrames">Maximum stereo frames to write, or zero for unlimited.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxFrames"/> is negative.</exception>
    public M2WavAudioSink(string path, long maxFrames = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maxFrames);
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _maxFrames = maxFrames > 0 ? maxFrames : long.MaxValue;
        _stream = new FileStream(fullPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
        try
        {
            WriteHeader();
        }
        catch
        {
            _stream.Dispose();
            throw;
        }
    }

    /// <summary>Gets the number of stereo frames written so far.</summary>
    public long SampleCount => _frameCount;

    /// <summary>Gets the number of PCM bytes written so far.</summary>
    public long DataBytes => _dataBytes;

    /// <inheritdoc />
    public void Submit(ReadOnlySpan<short> samples)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((samples.Length & 1) != 0)
        {
            throw new ArgumentException(
                "Interleaved stereo sample blocks must contain an even number of shorts.",
                nameof(samples));
        }

        for (int offset = 0; offset + 1 < samples.Length && _frameCount < _maxFrames; offset += 2)
        {
            WriteFrame(samples[offset], samples[offset + 1]);
            _frameCount++;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            Flush();
            PatchHeader();
            _stream.Flush();
        }
        finally
        {
            _stream.Dispose();
        }
    }

    private void WriteFrame(short left, short right)
    {
        if (_bufferFill + BlockAlign > _buffer.Length)
        {
            Flush();
        }

        BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(_bufferFill), left);
        BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(_bufferFill + 2), right);
        _bufferFill += BlockAlign;
        _dataBytes += BlockAlign;
    }

    private void Flush()
    {
        if (_bufferFill == 0)
        {
            return;
        }

        _stream.Write(_buffer, 0, _bufferFill);
        _bufferFill = 0;
    }

    private void PatchHeader()
    {
        Span<byte> size = stackalloc byte[4];
        _stream.Seek(4, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(size, checked((int)(HeaderSize - 8 + _dataBytes)));
        _stream.Write(size);

        _stream.Seek(40, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(size, checked((int)_dataBytes));
        _stream.Write(size);
    }

    private void WriteHeader()
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        "RIFF"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], 0);
        "WAVE"u8.CopyTo(header[8..]);
        "fmt "u8.CopyTo(header[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(header[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(header[22..], Channels);
        BinaryPrimitives.WriteInt32LittleEndian(header[24..], M2Constants.AudioSampleRateHz);
        BinaryPrimitives.WriteInt32LittleEndian(header[28..], M2Constants.AudioSampleRateHz * BlockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header[32..], BlockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header[34..], BitsPerSample);
        "data"u8.CopyTo(header[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(header[40..], 0);
        _stream.Write(header);
    }
}
