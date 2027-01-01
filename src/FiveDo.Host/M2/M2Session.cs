using System;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Owns one booted 3DO M2 machine and the loaded media backing it.
/// </summary>
public sealed class M2Session : IDisposable
{
    private bool _disposed;

    /// <summary>Initializes a new M2 session from loaded media.</summary>
    /// <param name="media">Loaded media; ownership transfers to the session.</param>
    /// <param name="nvram">Optional persisted NVRAM images overriding the media defaults.</param>
    /// <param name="inputProfile">Optional input profile supplying home control-port pod settings.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="media"/> is null.</exception>
    public M2Session(M2LoadedMedia media, M2NvramImages? nvram = null, M2InputConfig? inputProfile = null)
    {
        ArgumentNullException.ThrowIfNull(media);
        Media = media;
        ReadOnlyMemory<byte> eeprom = nvram is not null && !nvram.EepromImage.IsEmpty
            ? nvram.EepromImage
            : media.EepromImage;
        ReadOnlyMemory<byte> timekeeper = nvram is not null && !nvram.TimekeeperImage.IsEmpty
            ? nvram.TimekeeperImage
            : media.TimekeeperImage;
        ReadOnlyMemory<byte> battery = nvram?.BatteryImage ?? ReadOnlyMemory<byte>.Empty;
        Machine = new M2Machine(
            media.Board.CreateBoardConfig(),
            media.BootRom.Span,
            eeprom.Span,
            timekeeper.Span,
            media.Disc,
            media.Ymz280bRom.Span,
            battery.Span);
        inputProfile?.ApplyTo(Machine);
    }

    /// <summary>Gets the loaded M2 media.</summary>
    public M2LoadedMedia Media { get; }

    /// <summary>Gets the booted M2 machine.</summary>
    public M2Machine Machine { get; }

    /// <summary>Gets the field timing refresh rate in hertz.</summary>
    public double RefreshRateHz => Machine.Timing.RefreshRateHz;

    /// <summary>Gets the presented frame rate in hertz (combined frames for interlaced modes).</summary>
    public double DisplayFrameRateHz => Machine.Timing.RefreshRateHz / Math.Max(1, Machine.Timing.FieldsPerFrame);

    /// <summary>Resets the machine without clearing RAM or NVRAM.</summary>
    public void Reset()
    {
        Machine.Reset();
    }

    /// <summary>Stops frame/audio callbacks and disposes the loaded media.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Machine.Vdu.FrameSink = null;
        Machine.AudioSink = null;
        Media.Dispose();
    }
}
