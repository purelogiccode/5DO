using System;
using FiveDo.Core;

namespace FiveDo.Host.M2;

/// <summary>
/// Resolved 3DO M2 media: board configuration, ROM ZIP entries, and optional tracked disc.
/// </summary>
public sealed class M2LoadedMedia : IDisposable
{
    private bool _disposed;

    internal M2LoadedMedia(
        M2BoardDescriptor board,
        byte[] bootRom,
        byte[] eepromImage,
        byte[] timekeeperImage,
        byte[] ymz280bRom,
        ITrackedDiscSource? disc,
        string romZipPath,
        string? discPath)
    {
        Board = board;
        BootRom = bootRom;
        EepromImage = eepromImage;
        TimekeeperImage = timekeeperImage;
        Ymz280bRom = ymz280bRom;
        Disc = disc;
        RomZipPath = romZipPath;
        DiscPath = discPath;
    }

    /// <summary>Gets the resolved board descriptor.</summary>
    public M2BoardDescriptor Board { get; }

    /// <summary>Gets the boot ROM image loaded from the ROM ZIP.</summary>
    public ReadOnlyMemory<byte> BootRom { get; }

    /// <summary>Gets the optional 93C46 EEPROM image, or empty when absent.</summary>
    public ReadOnlyMemory<byte> EepromImage { get; }

    /// <summary>Gets the optional timekeeper image, or empty when absent.</summary>
    public ReadOnlyMemory<byte> TimekeeperImage { get; }

    /// <summary>Gets the optional YMZ280B sample ROM, or empty when absent.</summary>
    public ReadOnlyMemory<byte> Ymz280bRom { get; }

    /// <summary>Gets the tracked disc image attached to the machine, when provided.</summary>
    public ITrackedDiscSource? Disc { get; }

    /// <summary>Gets the ROM ZIP path used to load the boot and device ROMs.</summary>
    public string RomZipPath { get; }

    /// <summary>Gets the disc image path, or <see langword="null"/> when no disc was supplied.</summary>
    public string? DiscPath { get; }

    /// <summary>Disposes the tracked disc image.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Disc?.Dispose();
    }
}
