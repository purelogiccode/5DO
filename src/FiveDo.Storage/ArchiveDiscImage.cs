using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CHDSharp.Encoder.Models;
using FiveDo.Core;
using SharpCompress.Archives;

namespace FiveDo.Storage;

/// <summary>
/// Opens ISO, BIN, and CUE+BIN disc images stored directly inside ZIP or 7z archives.
/// </summary>
/// <remarks>
/// Archive entries are decompressed once into memory and presented through the same
/// <see cref="IDiscSource"/> API as an extracted image. CHD, CDI, NRG, MDS/MDX, and
/// CloneCD files inside an archive are rejected with extraction guidance because those
/// containers are already compressed or need their own random-access layout. Encrypted
/// and multi-volume archives are rejected rather than partially read.
/// </remarks>
public static class ArchiveDiscImage
{
    /// <summary>Opens a ZIP or 7z archive and selects its disc image.</summary>
    /// <param name="archivePath">Path to the archive.</param>
    /// <returns>The disc source. The caller owns and must dispose it.</returns>
    /// <exception cref="DiscImageException">The archive has no usable image or cannot be read.</exception>
    public static IDiscSource Open(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        if (!File.Exists(archivePath))
        {
            throw new DiscImageException($"Disc archive '{archivePath}' does not exist.");
        }

        try
        {
            var files = new ArchiveFileSystem(archivePath);
            try
            {
                IDiscSource source = files.OpenDisc();
                return source is ITrackedDiscSource tracked
                    ? new ArchiveTrackedDiscSource(source, tracked, files)
                    : new ArchiveDiscSource(source, files);
            }
            catch
            {
                files.Dispose();
                throw;
            }
        }
        catch (OutOfMemoryException exception)
        {
            throw new DiscImageException(
                $"Archive '{archivePath}' could not be opened because there is not enough "
                + "memory. Extract the disc image and open it directly.",
                exception);
        }
    }

    /// <summary>
    /// Reads the sector count and game ID by decompressing only the CUE sheet and the
    /// first two data sectors of the selected image.
    /// </summary>
    /// <param name="archivePath">Path to the ZIP or 7z archive.</param>
    /// <returns>The probed disc metadata.</returns>
    /// <exception cref="DiscImageException">
    /// The archive cannot be read, has no usable image, or needs more memory than is available.
    /// </exception>
    public static DiscProbeInfo Probe(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        if (!File.Exists(archivePath))
        {
            throw new DiscImageException($"Disc archive '{archivePath}' does not exist.");
        }

        try
        {
            using var files = new ArchiveFileSystem(archivePath);
            return files.ProbeDisc();
        }
        catch (OutOfMemoryException exception)
        {
            throw new DiscImageException(
                $"Archive '{archivePath}' could not be inspected because there is not enough "
                + "memory. Extract the disc image and open it directly.",
                exception);
        }
    }

    private sealed class ArchiveFileSystem : IDisposable
    {
        private const long MaxEntryBytes = 1_500_000_000;
        private const int MaxCueSheetBytes = 16 * 1024 * 1024;
        private readonly Dictionary<string, IArchiveEntry> _entries =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, byte[]> _cache =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly string _archivePath;
        private IArchive? _archive;

        internal ArchiveFileSystem(string archivePath)
        {
            _archivePath = archivePath;
            IArchive archive;
            try
            {
                archive = ArchiveFactory.Open(archivePath);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw new DiscImageException(
                    $"Archive '{archivePath}' could not be opened: {exception.Message}",
                    exception);
            }

            try
            {
                SharpCompress.Common.ArchiveType type = archive.Type;
                if (type is not (SharpCompress.Common.ArchiveType.Zip or SharpCompress.Common.ArchiveType.SevenZip))
                {
                    throw new DiscImageException(
                        $"Archive '{archivePath}' is {type}; only ZIP and 7z are supported.");
                }

                // SharpCompress parses the central directory lazily, and a malformed
                // archive can throw almost anything here (including index and end-of-
                // stream errors). Treat any such failure as an unreadable disc image
                // so one bad file cannot abort a library scan or the desktop shell.
                foreach (IArchiveEntry entry in archive.Entries)
                {
                    if (entry.IsDirectory)
                    {
                        continue;
                    }

                    var key = NormalizeEntry(entry.Key);
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    _entries[key] = entry;
                }

                _archive = archive;
            }
            catch (DiscImageException)
            {
                archive.Dispose();
                throw;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                archive.Dispose();
                throw new DiscImageException(
                    $"Archive '{archivePath}' has an unreadable directory: {exception.Message} "
                    + "The file may be corrupt or use an unsupported ZIP/7z variant; extract it "
                    + "and open the image directly.",
                    exception);
            }
        }

        internal IDiscSource OpenDisc()
        {
            (string? cueEntry, string? imageEntry) = SelectDiscEntries();
            return cueEntry is not null ? OpenCue(cueEntry) : OpenImage(imageEntry!);
        }

        internal DiscProbeInfo ProbeDisc()
        {
            (string? cueEntry, string? imageEntry) = SelectDiscEntries();
            return cueEntry is not null ? ProbeCue(cueEntry) : ProbeImage(imageEntry!);
        }

        private (string? CueEntry, string? ImageEntry) SelectDiscEntries()
        {
            List<string> cues = _entries.Keys
                .Where(static key => key.EndsWith(".cue", StringComparison.OrdinalIgnoreCase))
                .OrderBy(static key => key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (cues.Count > 1)
            {
                throw new DiscImageException(
                    $"Archive '{_archivePath}' contains {cues.Count} CUE sheets "
                    + $"({string.Join(", ", cues.Take(5))}); open a single-disc archive or extract the set.");
            }

            if (cues.Count == 1)
            {
                return (cues[0], null);
            }

            List<string> images = _entries.Keys
                .Where(static key => key.EndsWith(".iso", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                .OrderBy(static key => key, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (images.Count > 1)
            {
                throw new DiscImageException(
                    $"Archive '{_archivePath}' contains multiple images "
                    + $"({string.Join(", ", images.Take(5))}); add a .cue or extract the set.");
            }

            if (images.Count == 1)
            {
                return (null, images[0]);
            }

            List<string> compressed = _entries.Keys
                .Where(static key => key.EndsWith(".chd", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".cdi", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".nrg", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".mds", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(".ccd", StringComparison.OrdinalIgnoreCase))
                .Take(5)
                .ToList();
            if (compressed.Count > 0)
            {
                throw new DiscImageException(
                    $"Archive '{_archivePath}' contains {string.Join(", ", compressed)}. "
                    + "CHD, CDI, NRG, MDS/MDX, and CloneCD images must be extracted before opening; "
                    + "archive support covers ISO, BIN, and CUE+BIN.");
            }

            throw new DiscImageException(
                $"Archive '{_archivePath}' contains no .cue, .iso, or .bin disc image. "
                + $"Entries: {string.Join(", ", _entries.Keys.Take(8))}.");
        }

        private CueDiscImage OpenCue(string cueEntry)
        {
            string text = ReadCueText(cueEntry);
            var toc = VirtualCueParser.Parse(text, cueEntry, GetEntryLength);
            return CueDiscImage.OpenVirtual(
                toc,
                name => new MemoryStream(ReadEntryBytes(name), writable: false),
                $"{_archivePath}:{cueEntry}");
        }

        private DiscProbeInfo ProbeCue(string cueEntry)
        {
            string text = ReadCueText(cueEntry);
            CdToc toc = VirtualCueParser.Parse(text, cueEntry, GetEntryLength);
            var tracks = new List<(DiscTrack Track, CdTrack Info)>(toc.Tracks.Count);
            var startLba = 0;
            foreach (CdTrack info in toc.Tracks)
            {
                // Mirrors CueDiscImage.BuildTracks; virtual CUEs reject stored pregaps.
                if (info.Frames <= 0 || string.IsNullOrEmpty(info.FileName))
                {
                    continue;
                }

                int sectorSize = info.TrackType == CdTrackType.Audio
                    ? CueDiscImage.RawSectorSize
                    : info.DataSize;
                if (sectorSize <= 0)
                {
                    continue;
                }

                DiscTrack track = new(
                    info.Number,
                    info.TrackType == CdTrackType.Audio ? DiscTrackKind.Audio : DiscTrackKind.Data,
                    startLba,
                    info.Frames,
                    sectorSize,
                    CueDiscImage.GetPayloadOffset(info));
                tracks.Add((track, info));
                startLba += info.Frames;
            }

            if (tracks.Count == 0)
            {
                throw new DiscImageException("CUE sheet has no usable tracks.");
            }

            if (tracks.All(static entry => entry.Track.IsAudio))
            {
                throw new DiscImageException("CUE sheet has no data track.");
            }

            if (tracks[0].Track.IsAudio)
            {
                throw new DiscImageException(
                    $"Sector 0 of CUE sheet '{cueEntry}' belongs to an audio track and has no "
                    + "2048-byte user data.");
            }

            if (startLba < 2)
            {
                return new DiscProbeInfo(startLba, string.Empty);
            }

            var data = new byte[4096];
            for (var lba = 0; lba < 2; lba++)
            {
                (DiscTrack track, CdTrack info) = tracks.Find(entry => entry.Track.Contains(lba));
                if (track.IsAudio)
                {
                    throw new DiscImageException(
                        $"Sector {lba} of CUE sheet '{cueEntry}' belongs to an audio track and has no "
                        + "2048-byte user data.");
                }

                string fileName = info.FileName!;
                long offset = info.FileOffset
                    + ((long)(lba - track.StartLba) * (track.SectorSize + info.SubSize));
                long length = GetEntryLength(fileName);
                if (offset < 0 || offset + track.SectorSize > length)
                {
                    throw new DiscImageException(
                        $"Sector {lba} is outside CUE track {track.Number} in '{fileName}'.");
                }

                using Stream stream = OpenEntry(fileName);
                SkipBytes(stream, offset);
                ReadSectorPayload(
                    stream,
                    track.SectorSize,
                    track.PayloadOffset,
                    data.AsSpan(lba * IsoImage.SectorBytes, IsoImage.SectorBytes));
            }

            return new DiscProbeInfo(startLba, GameId.ComputeFromSectors(data));
        }

        private DiscProbeInfo ProbeImage(string entry)
        {
            long length = GetEntryLength(entry);
            if (length == 0)
            {
                return new DiscProbeInfo(0, string.Empty);
            }

            Span<byte> header = stackalloc byte[16];
            int headerLength;
            using (Stream stream = OpenEntry(entry))
            {
                headerLength = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            }

            bool isIso = entry.EndsWith(".iso", StringComparison.OrdinalIgnoreCase);
            bool raw = headerLength >= 12
                && HasCdSyncHeader(header)
                && (!isIso || length % BinImage.RawSectorBytes == 0);
            int sectorSize = raw ? BinImage.RawSectorBytes : IsoImage.SectorBytes;
            int payloadOffset = 0;
            if (raw)
            {
                payloadOffset = headerLength >= 16 && header[15] == 2 ? 24 : 16;
            }

            if (length <= 0 || length % sectorSize != 0)
            {
                throw new DiscImageException(
                    isIso
                        ? $"Archive entry '{entry}' is {length:N0} bytes, which is not a whole "
                            + $"number of 2048-byte sectors (remainder {length % IsoImage.SectorBytes:N0})."
                        : raw
                            ? $"Archive entry '{entry}' is {length:N0} bytes, which is not a whole "
                                + $"number of {BinImage.RawSectorBytes}-byte raw sectors."
                            : $"Archive entry '{entry}' has neither a CD sync header nor 2048-byte sectors.");
            }

            var sectorCount = checked((int)(length / sectorSize));
            if (sectorCount < 2)
            {
                return new DiscProbeInfo(sectorCount, string.Empty);
            }

            using Stream data = OpenEntry(entry);
            return new DiscProbeInfo(
                sectorCount,
                ReadFirstSectors(data, sectorSize, payloadOffset));
        }

        private static string ReadFirstSectors(Stream stream, int sectorSize, int payloadOffset)
        {
            var data = new byte[4096];
            for (var i = 0; i < 2; i++)
            {
                ReadSectorPayload(
                    stream,
                    sectorSize,
                    payloadOffset,
                    data.AsSpan(i * IsoImage.SectorBytes, IsoImage.SectorBytes));
            }

            return GameId.ComputeFromSectors(data);
        }

        private static void ReadSectorPayload(
            Stream stream,
            int sectorSize,
            int payloadOffset,
            Span<byte> destination)
        {
            Span<byte> sector = stackalloc byte[BinImage.RawSectorBytes];
            stream.ReadExactly(sector[..sectorSize]);
            int available = sectorSize - payloadOffset;
            if (available < IsoImage.SectorBytes)
            {
                throw new DiscImageException(
                    $"A {sectorSize}-byte sector at payload offset {payloadOffset} "
                    + "does not hold 2048 bytes of user data.");
            }

            sector.Slice(payloadOffset, IsoImage.SectorBytes).CopyTo(destination);
        }

        private static void SkipBytes(Stream stream, long count)
        {
            if (count <= 0)
            {
                return;
            }

            var buffer = new byte[81920];
            long remaining = count;
            while (remaining > 0)
            {
                int read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read == 0)
                {
                    throw new DiscImageException(
                        $"Archive entry ended before the CUE track offset ({count} bytes).");
                }

                remaining -= read;
            }
        }

        private string ReadCueText(string cueEntry)
        {
            if (GetEntryLength(cueEntry) > MaxCueSheetBytes)
            {
                throw new DiscImageException(
                    $"CUE sheet '{cueEntry}' is larger than {MaxCueSheetBytes:N0} bytes; "
                    + "extract the disc set instead.");
            }

            string text = Encoding.UTF8.GetString(ReadEntryBytes(cueEntry));
            return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
        }

        private IDiscSource OpenImage(string entry)
        {
            byte[] data = ReadEntryBytes(entry);
            if (entry.EndsWith(".iso", StringComparison.OrdinalIgnoreCase))
            {
                return OpenIso(data, entry);
            }

            if (HasCdSyncHeader(data))
            {
                int mode = data.Length >= 16 && data[15] == 2 ? 2 : 1;
                return new BinImage(
                    new MemoryStream(data, writable: false),
                    entry,
                    payloadOffset: mode == 2 ? 24 : 16);
            }

            if (data.Length % IsoImage.SectorBytes == 0)
            {
                return new IsoImage(new MemoryStream(data, writable: false), entry);
            }

            throw new DiscImageException(
                $"Archive entry '{entry}' has neither a CD sync header nor 2048-byte sectors.");
        }

        private static IDiscSource OpenIso(byte[] data, string entry)
        {
            if (data.Length % BinImage.RawSectorBytes == 0 && HasCdSyncHeader(data))
            {
                int mode = data.Length >= 16 && data[15] == 2 ? 2 : 1;
                return new BinImage(
                    new MemoryStream(data, writable: false),
                    entry,
                    payloadOffset: mode == 2 ? 24 : 16);
            }

            if (data.Length % IsoImage.SectorBytes == 0)
            {
                return new IsoImage(new MemoryStream(data, writable: false), entry);
            }

            throw new DiscImageException(
                $"Archive entry '{entry}' is {data.Length:N0} bytes, which is not a whole "
                + $"number of 2048-byte sectors (remainder {data.Length % IsoImage.SectorBytes:N0}).");
        }

        private IArchiveEntry GetEntry(string name)
        {
            if (!_entries.TryGetValue(name, out IArchiveEntry? entry))
            {
                throw new DiscImageException(
                    $"Archive '{_archivePath}' has no entry '{name}'.");
            }

            return entry;
        }

        private long GetEntryLength(string name)
        {
            IArchiveEntry entry = GetEntry(name);
            ValidateEntry(name, entry);
            return entry.Size;
        }

        private Stream OpenEntry(string name)
        {
            IArchiveEntry entry = GetEntry(name);
            ValidateEntry(name, entry);
            return entry.OpenEntryStream();
        }

        private static void ValidateEntry(string name, IArchiveEntry entry)
        {
            if (entry.IsEncrypted)
            {
                throw new DiscImageException(
                    $"Archive entry '{name}' is encrypted; decrypt or extract the archive.");
            }

            if (entry.Size < 0)
            {
                throw new DiscImageException(
                    $"Archive entry '{name}' has an invalid size in the archive directory.");
            }

            if (entry.Size > MaxEntryBytes)
            {
                throw new DiscImageException(
                    $"Archive entry '{name}' is {entry.Size:N0} bytes; the in-memory limit is "
                    + $"{MaxEntryBytes:N0}. Extract this image before opening it.");
            }
        }

        private byte[] ReadEntryBytes(string name)
        {
            if (_cache.TryGetValue(name, out byte[]? cached))
            {
                return cached;
            }

            IArchiveEntry entry = GetEntry(name);
            try
            {
                ValidateEntry(name, entry);

                byte[] bytes;
                using (Stream stream = entry.OpenEntryStream())
                {
                    bytes = entry.Size is > 0 and <= int.MaxValue
                        ? ReadDeclaredLength(stream, name, (int)entry.Size)
                        : ReadUnknownLength(stream, name);
                }

                _cache[name] = bytes;
                return bytes;
            }
            catch (DiscImageException)
            {
                throw;
            }
            catch (OutOfMemoryException exception)
            {
                // A single oversized archive must become a normal per-file error instead of
                // aborting a parallel library scan or escaping to the UI dispatcher.
                throw new DiscImageException(
                    $"Archive entry '{name}' could not be decompressed because there is not "
                    + "enough memory. Extract this image and open it directly.",
                    exception);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                throw new DiscImageException(
                    $"Archive entry '{name}' could not be read: {exception.Message}",
                    exception);
            }
        }

        private static byte[] ReadDeclaredLength(Stream stream, string name, int length)
        {
            // Read straight into one exact-size buffer. The previous MemoryStream/ToArray
            // pair held two full copies at once, which made a large image need twice its size.
            byte[] bytes = new byte[length];
            try
            {
                stream.ReadExactly(bytes);
            }
            catch (EndOfStreamException exception)
            {
                throw new DiscImageException(
                    $"Archive entry '{name}' is shorter than the {length:N0} bytes declared in "
                    + "the archive directory; the file may be corrupt or incomplete.",
                    exception);
            }

            Span<byte> extra = stackalloc byte[1];
            if (stream.Read(extra) != 0)
            {
                // The central directory under-reported the entry. Keep the original
                // copy-to-end behavior rather than silently truncating the image, but
                // bound the growth so a lying directory cannot exhaust memory.
                using var buffer = new MemoryStream(length + 1);
                buffer.Write(bytes);
                buffer.WriteByte(extra[0]);
                var chunk = new byte[81920];
                int read;
                while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (buffer.Length + read > MaxEntryBytes)
                    {
                        throw new DiscImageException(
                            $"Archive entry '{name}' is larger than {MaxEntryBytes:N0} bytes; "
                            + "extract this image before opening it.");
                    }

                    buffer.Write(chunk, 0, read);
                }

                return buffer.ToArray();
            }

            return bytes;
        }

        private static byte[] ReadUnknownLength(Stream stream, string name)
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            long total = 0;
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                total += read;
                if (total > MaxEntryBytes)
                {
                    throw new DiscImageException(
                        $"Archive entry '{name}' is larger than {MaxEntryBytes:N0} bytes; "
                        + "extract this image before opening it.");
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }

        private static string NormalizeEntry(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return string.Empty;
            }

            var normalized = key.Replace('\\', '/').Trim();
            while (normalized.StartsWith('/'))
            {
                normalized = normalized[1..];
            }

            return normalized;
        }

        private static bool HasCdSyncHeader(ReadOnlySpan<byte> data)
        {
            if (data.Length < 12)
            {
                return false;
            }

            return data[0] == 0x00
                && data[1] == 0xFF
                && data[2] == 0xFF
                && data[3] == 0xFF
                && data[4] == 0xFF
                && data[5] == 0xFF
                && data[6] == 0xFF
                && data[7] == 0xFF
                && data[8] == 0xFF
                && data[9] == 0xFF
                && data[10] == 0xFF
                && data[11] == 0x00;
        }

        public void Dispose()
        {
            IArchive? archive = _archive;
            _archive = null;
            _entries.Clear();
            _cache.Clear();
            archive?.Dispose();
        }
    }

    private sealed class ArchiveDiscSource : IDiscSource
    {
        private readonly IDiscSource _inner;
        private readonly ArchiveFileSystem _files;

        internal ArchiveDiscSource(IDiscSource inner, ArchiveFileSystem files)
        {
            _inner = inner;
            _files = files;
        }

        public int SectorCount => _inner.SectorCount;

        public int SectorSize => _inner.SectorSize;

        public void ReadSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination);
        }

        public void Dispose()
        {
            try
            {
                _inner.Dispose();
            }
            finally
            {
                _files.Dispose();
            }
        }
    }

    private sealed class ArchiveTrackedDiscSource : ITrackedDiscSource
    {
        private readonly IDiscSource _inner;
        private readonly ITrackedDiscSource _tracked;
        private readonly ArchiveFileSystem _files;

        internal ArchiveTrackedDiscSource(
            IDiscSource inner,
            ITrackedDiscSource tracked,
            ArchiveFileSystem files)
        {
            _inner = inner;
            _tracked = tracked;
            _files = files;
        }

        public int SectorCount => _inner.SectorCount;

        public int SectorSize => _inner.SectorSize;

        public IReadOnlyList<DiscTrack> Tracks => _tracked.Tracks;

        public int TotalSectorCount => _tracked.TotalSectorCount;

        public void ReadSector(int lba, Span<byte> destination)
        {
            _inner.ReadSector(lba, destination);
        }

        public int ReadTrackSector(int lba, Span<byte> destination)
        {
            return _tracked.ReadTrackSector(lba, destination);
        }

        public void Dispose()
        {
            try
            {
                _inner.Dispose();
            }
            finally
            {
                _files.Dispose();
            }
        }
    }
}
