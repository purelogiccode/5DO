using System;
using System.IO;
using System.Text;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>Metadata read from a 3DO M2 state container without restoring it.</summary>
/// <param name="FormatVersion">Container format version.</param>
/// <param name="SetName">M2 board set the state belongs to.</param>
/// <param name="PayloadBytes">Machine state payload size in bytes.</param>
public sealed record M2StateInfo(int FormatVersion, string SetName, int PayloadBytes);

/// <summary>
/// Serializes a complete M2 machine state into a standalone versioned file.
/// </summary>
public static class M2StateFile
{
    /// <summary>Gets the state container format version.</summary>
    public const int FormatVersion = 1;

    private static readonly byte[] Magic = "5DOM2ST\0"u8.ToArray();

    /// <summary>Serializes a machine state to a byte array.</summary>
    /// <param name="machine">M2 machine.</param>
    /// <returns>The complete state container bytes.</returns>
    public static byte[] Serialize(M2Machine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        var writer = new StateWriter(18 * 1024 * 1024);
        machine.SaveState(writer);
        byte[] payload = writer.WrittenSpan.ToArray();
        using var stream = new MemoryStream(payload.Length + 64);
        using var binary = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        binary.Write(Magic);
        binary.Write(FormatVersion);
        binary.Write(machine.Config.SetName);
        binary.Write(payload.Length);
        binary.Write(payload);
        binary.Flush();
        return stream.ToArray();
    }

    /// <summary>Writes a machine state atomically to a file.</summary>
    /// <param name="path">Destination state file.</param>
    /// <param name="machine">M2 machine.</param>
    /// <param name="logger">Optional logger.</param>
    /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
    public static void Save(string path, M2Machine machine, IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        byte[] bytes = Serialize(machine);
        if (!AtomicFile.WriteAllBytes(path, bytes, "3DO M2 state", logger))
        {
            throw new IOException($"Could not write 3DO M2 state file: {path}");
        }
    }

    /// <summary>Reads the header metadata from a state file.</summary>
    /// <param name="path">State file path.</param>
    /// <returns>The parsed state metadata.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the state file is missing.</exception>
    /// <exception cref="InvalidDataException">Thrown when the container header is invalid.</exception>
    public static M2StateInfo ReadInfo(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"3DO M2 state file was not found: {path}", path);
        }

        using FileStream stream = File.OpenRead(path);
        using var binary = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        byte[] magic = binary.ReadBytes(Magic.Length);
        if (!magic.AsSpan().SequenceEqual(Magic))
        {
            throw new InvalidDataException($"'{path}' is not a 5DO 3DO M2 state file.");
        }

        int formatVersion = binary.ReadInt32();
        if (formatVersion != FormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported 3DO M2 state container version {formatVersion}; expected {FormatVersion}.");
        }

        string setName = binary.ReadString();
        int length = binary.ReadInt32();
        if (length < 0 || length > stream.Length - stream.Position)
        {
            throw new InvalidDataException($"3DO M2 state file '{path}' has an invalid payload length {length}.");
        }

        return new M2StateInfo(formatVersion, setName, length);
    }

    /// <summary>Loads a state file into a machine.</summary>
    /// <param name="path">State file path.</param>
    /// <param name="machine">Destination M2 machine.</param>
    /// <exception cref="FileNotFoundException">Thrown when the state file is missing.</exception>
    /// <exception cref="InvalidDataException">Thrown when the container or set name is invalid.</exception>
    public static void Load(string path, M2Machine machine)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(machine);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"3DO M2 state file was not found: {path}", path);
        }

        using FileStream stream = File.OpenRead(path);
        using var binary = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        byte[] magic = binary.ReadBytes(Magic.Length);
        if (!magic.AsSpan().SequenceEqual(Magic))
        {
            throw new InvalidDataException($"'{path}' is not a 5DO 3DO M2 state file.");
        }

        int formatVersion = binary.ReadInt32();
        if (formatVersion != FormatVersion)
        {
            throw new InvalidDataException(
                $"Unsupported 3DO M2 state container version {formatVersion}; expected {FormatVersion}.");
        }

        string setName = binary.ReadString();
        if (!string.Equals(setName, machine.Config.SetName, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"3DO M2 state was saved for set '{setName}', not '{machine.Config.SetName}'.");
        }

        int length = binary.ReadInt32();
        if (length < 0 || length > stream.Length - stream.Position)
        {
            throw new InvalidDataException($"3DO M2 state file '{path}' has an invalid payload length {length}.");
        }

        byte[] payload = binary.ReadBytes(length);
        if (payload.Length != length)
        {
            throw new InvalidDataException($"3DO M2 state file '{path}' is truncated.");
        }

        machine.LoadState(new StateReader(payload));
    }
}
