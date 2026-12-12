using System;

namespace FiveDo.Host;

/// <summary>
/// Thrown when an MP4 recording requests a codec that the installed FFmpeg does not
/// provide.
/// </summary>
public sealed class RecordingCodecUnavailableException : InvalidOperationException
{
    /// <summary>Initializes a new empty exception.</summary>
    public RecordingCodecUnavailableException()
    {
    }

    /// <summary>Initializes a new exception with a message.</summary>
    /// <param name="message">The exception message.</param>
    public RecordingCodecUnavailableException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new exception with a message and inner exception.</summary>
    /// <param name="message">The exception message.</param>
    /// <param name="innerException">The inner exception.</param>
    public RecordingCodecUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new exception for a missing encoder.</summary>
    /// <param name="codec">The requested codec.</param>
    /// <param name="message">A message naming the missing encoder.</param>
    public RecordingCodecUnavailableException(VideoRecordingCodec codec, string message)
        : base(message)
    {
        Codec = codec;
    }

    /// <summary>Gets the codec that the FFmpeg build does not provide.</summary>
    public VideoRecordingCodec Codec { get; }
}
