using System;
using FiveDo.Core;

namespace FiveDo.Storage;

/// <summary>
/// A disc source that presents a clean image with a sparse in-memory patch overlay.
/// </summary>
/// <remarks>
/// The source image is never modified. Only changed byte ranges are held in memory,
/// so a translation or bug-fix patch can be enabled without writing a new disc image.
/// The source is owned by this instance and is disposed with it.
/// </remarks>
public sealed class PatchedDiscSource : IDiscSource
{
    private readonly IDiscSource _source;
    private readonly PatchOverlay _overlay;
    private readonly DiscSourceStream _baseline;

    /// <summary>Initializes a patched view over a clean disc source.</summary>
    /// <param name="source">Clean source image. Ownership transfers to this instance.</param>
    /// <param name="overlay">Sparse changed-byte overlay.</param>
    /// <param name="patchSetHash">
    /// Stable hash of the enabled patch set, or an empty string for an ad-hoc patch.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when the overlay is not a whole number of sectors.</exception>
    public PatchedDiscSource(IDiscSource source, PatchOverlay overlay, string patchSetHash = "")
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(overlay);
        if (overlay.Length % DiscSourceStream.SectorBytes != 0)
        {
            throw new ArgumentException(
                "A patched 3DO image must be a whole number of 2048-byte sectors.",
                nameof(overlay));
        }

        _source = source;
        _overlay = overlay;
        _baseline = new DiscSourceStream(source);
        PatchSetHash = patchSetHash;
    }

    /// <summary>Gets the clean source that this view wraps.</summary>
    public IDiscSource Source => _source;

    /// <summary>Gets the sparse overlay metadata.</summary>
    public PatchOverlay Overlay => _overlay;

    /// <summary>Gets or sets the stable hash of the enabled patch set.</summary>
    public string PatchSetHash { get; internal set; }

    /// <inheritdoc />
    public int SectorCount => checked((int)(_overlay.Length / DiscSourceStream.SectorBytes));

    /// <inheritdoc />
    public int SectorSize => DiscSourceStream.SectorBytes;

    /// <inheritdoc />
    public void ReadSector(int lba, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lba);
        if (lba >= SectorCount)
        {
            throw new DiscImageException($"Sector {lba} is outside the patched image ({SectorCount} sectors).");
        }

        if (destination.Length >= DiscSourceStream.SectorBytes)
        {
            _overlay.Read(
                (long)lba * DiscSourceStream.SectorBytes,
                destination[..DiscSourceStream.SectorBytes],
                _baseline);
            return;
        }

        Span<byte> sector = stackalloc byte[DiscSourceStream.SectorBytes];
        _overlay.Read((long)lba * DiscSourceStream.SectorBytes, sector, _baseline);
        sector[..destination.Length].CopyTo(destination);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _baseline.Dispose();
        _source.Dispose();
    }

    internal void ReleaseOverlaysWithoutSource()
    {
        _baseline.Dispose();
        if (_source is PatchedDiscSource inner)
        {
            inner.ReleaseOverlaysWithoutSource();
        }
    }
}
