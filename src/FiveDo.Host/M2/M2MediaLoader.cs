using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using FiveDo.Core;
using FiveDo.Storage;

namespace FiveDo.Host.M2;

/// <summary>
/// Loads a 3DO M2 set from a MAME ROM ZIP and optional disc image.
/// </summary>
public static class M2MediaLoader
{
    /// <summary>
    /// Loads the board ROM entries from <paramref name="romZipPath"/> and optionally opens
    /// <paramref name="discPath"/>.
    /// </summary>
    /// <param name="romZipPath">MAME set ROM ZIP (for example <c>polystar.zip</c>).</param>
    /// <param name="discPath">Optional CHD/ISO/CUE/BIN disc image.</param>
    /// <param name="boardName">Optional board set name; inferred from the ZIP name when omitted.</param>
    /// <returns>The loaded media, which owns the disc image.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="boardName"/> is not a known set.</exception>
    /// <exception cref="FileNotFoundException">Thrown when a supplied media file does not exist.</exception>
    /// <exception cref="InvalidDataException">Thrown when the ROM ZIP lacks the required boot ROM.</exception>
    /// <exception cref="NotSupportedException">Thrown when the disc image has no track metadata.</exception>
    public static M2LoadedMedia Load(string romZipPath, string? discPath = null, string? boardName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(romZipPath);
        if (!File.Exists(romZipPath))
        {
            throw new FileNotFoundException($"3DO M2 ROM ZIP was not found: {romZipPath}", romZipPath);
        }

        M2BoardDescriptor board;
        if (!string.IsNullOrWhiteSpace(boardName))
        {
            if (!M2BoardCatalog.TryResolve(boardName, out board))
            {
                throw new ArgumentException(
                    $"Unknown 3DO M2 board/set '{boardName}'. Known sets: {string.Join(", ", M2BoardCatalog.Boards.Select(static item => item.SetName))}.",
                    nameof(boardName));
            }
        }
        else if (!M2BoardCatalog.TryResolve(romZipPath, out board))
        {
            throw new InvalidDataException(
                $"Unknown 3DO M2 board/set '{Path.GetFileName(romZipPath)}'. "
                + $"Known sets: {string.Join(", ", M2BoardCatalog.Boards.Select(static item => item.SetName))}.");
        }

        byte[] bootRom = ReadEntry(romZipPath, board, board.BootRomEntry)
            ?? throw new InvalidDataException(
                $"3DO M2 ROM ZIP '{Path.GetFileName(romZipPath)}' does not contain required boot ROM '{board.BootRomEntry}'.");
        byte[] eepromImage = ReadOptionalEntry(romZipPath, board, board.EepromEntry);
        byte[] timekeeperImage = ReadOptionalEntry(romZipPath, board, board.TimekeeperEntry);
        byte[] ymz280bRom = ReadOptionalEntry(romZipPath, board, board.Ymz280bEntry);

        ITrackedDiscSource? disc = null;
        string? normalizedDiscPath = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(discPath))
            {
                normalizedDiscPath = Path.GetFullPath(discPath);
                if (!File.Exists(normalizedDiscPath))
                {
                    throw new FileNotFoundException($"3DO M2 disc image was not found: {normalizedDiscPath}", normalizedDiscPath);
                }

                IDiscSource source = DiscImageFactory.Open(normalizedDiscPath);
                if (source is not ITrackedDiscSource tracked)
                {
                    source.Dispose();
                    throw new NotSupportedException(
                        $"The 3DO M2 core requires a disc image with track metadata: {normalizedDiscPath}");
                }

                disc = tracked;
            }

            return new M2LoadedMedia(
                board,
                bootRom,
                eepromImage,
                timekeeperImage,
                ymz280bRom,
                disc,
                Path.GetFullPath(romZipPath),
                normalizedDiscPath);
        }
        catch
        {
            disc?.Dispose();
            throw;
        }
    }

    private static byte[] ReadOptionalEntry(string romZipPath, M2BoardDescriptor board, string? entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName))
        {
            return [];
        }

        return ReadEntry(romZipPath, board, entryName) ?? [];
    }

    private static byte[]? ReadEntry(string romZipPath, M2BoardDescriptor board, string entryName)
    {
        byte[]? data = TryReadZipEntry(romZipPath, entryName);
        if (data is not null)
        {
            return data;
        }

        if (string.IsNullOrWhiteSpace(board.ParentSetName))
        {
            return null;
        }

        string? directory = Path.GetDirectoryName(romZipPath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        string parentZip = Path.Combine(directory, board.ParentSetName + ".zip");
        return File.Exists(parentZip) ? TryReadZipEntry(parentZip, entryName) : null;
    }

    private static byte[]? TryReadZipEntry(string zipPath, string entryName)
    {
        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        ZipArchiveEntry? entry = archive.GetEntry(entryName);
        if (entry is null)
        {
            return null;
        }

        using Stream stream = entry.Open();
        using var memory = new MemoryStream(checked((int)Math.Min(entry.Length, int.MaxValue)));
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
