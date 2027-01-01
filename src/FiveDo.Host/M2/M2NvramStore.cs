using System;
using System.IO;
using FiveDo.Core;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>
/// Optional persisted M2 EEPROM, timekeeper, and home battery images.
/// </summary>
public sealed class M2NvramImages
{
    /// <summary>Gets an empty set of NVRAM images.</summary>
    public static M2NvramImages Empty { get; } = new();

    /// <summary>Gets the optional 128-byte 93C46 EEPROM image.</summary>
    public ReadOnlyMemory<byte> EepromImage { get; init; }

    /// <summary>Gets the optional 8 KB M48T58/Dallas timekeeper image.</summary>
    public ReadOnlyMemory<byte> TimekeeperImage { get; init; }

    /// <summary>Gets the optional 15-byte SplitterJr battery image.</summary>
    public ReadOnlyMemory<byte> BatteryImage { get; init; }
}

/// <summary>
/// Loads and saves M2 persistent NVRAM devices (EEPROM, timekeeper, home battery)
/// in a per-set directory.
/// </summary>
public static class M2NvramStore
{
    /// <summary>Gets the EEPROM file name.</summary>
    public const string EepromFileName = "eeprom.bin";

    /// <summary>Gets the timekeeper file name.</summary>
    public const string TimekeeperFileName = "timekeeper.bin";

    /// <summary>Gets the home battery file name.</summary>
    public const string BatteryFileName = "battery.bin";

    /// <summary>Loads persisted NVRAM images from a directory; missing files are empty.</summary>
    /// <param name="directory">Per-set NVRAM directory.</param>
    /// <returns>The loaded images.</returns>
    /// <exception cref="InvalidDataException">Thrown when a file has an invalid size.</exception>
    public static M2NvramImages Load(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return M2NvramImages.Empty;
        }

        return new M2NvramImages
        {
            EepromImage = ReadOptional(Path.Combine(directory, EepromFileName), 128),
            TimekeeperImage = ReadOptional(Path.Combine(directory, TimekeeperFileName), 8192),
            BatteryImage = ReadOptional(Path.Combine(directory, BatteryFileName), 15),
        };
    }

    /// <summary>Saves all present NVRAM devices from a machine to a directory.</summary>
    /// <param name="directory">Per-set NVRAM directory.</param>
    /// <param name="machine">M2 machine to read devices from.</param>
    /// <param name="logger">Optional logger.</param>
    /// <exception cref="IOException">Thrown when a file cannot be written.</exception>
    public static void Save(string directory, M2Machine machine, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(machine);
        Directory.CreateDirectory(directory);

        byte[] eeprom = new byte[128];
        machine.Eeprom.ExportImage(eeprom);
        Write(directory, EepromFileName, eeprom, logger);
        if (machine.Timekeeper is { } timekeeper)
        {
            Write(directory, TimekeeperFileName, timekeeper.Span.ToArray(), logger);
        }

        if (machine.SplitterJr is { } splitter)
        {
            Write(directory, BatteryFileName, splitter.BatteryImage.ToArray(), logger);
        }
    }

    /// <summary>Deletes all persisted NVRAM files from a directory.</summary>
    /// <param name="directory">Per-set NVRAM directory.</param>
    /// <returns><see langword="true"/> when at least one file was deleted.</returns>
    public static bool Reset(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return false;
        }

        var removed = false;
        string[] names = [EepromFileName, TimekeeperFileName, BatteryFileName];
        foreach (string name in names)
        {
            string path = Path.Combine(directory, name);
            if (!File.Exists(path))
            {
                continue;
            }

            File.Delete(path);
            removed = true;
        }

        return removed;
    }

    private static ReadOnlyMemory<byte> ReadOptional(string path, int expectedLength)
    {
        if (!File.Exists(path))
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length != expectedLength)
        {
            throw new InvalidDataException(
                $"M2 NVRAM file '{path}' has {bytes.Length} bytes; {expectedLength} bytes were expected.");
        }

        return bytes;
    }

    private static void Write(string directory, string fileName, byte[] contents, IAppLogger? logger)
    {
        string path = Path.Combine(directory, fileName);
        if (!AtomicFile.WriteAllBytes(path, contents, "3DO M2 NVRAM", logger))
        {
            throw new IOException($"Could not write 3DO M2 NVRAM file: {path}");
        }
    }
}
