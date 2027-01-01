using System;
using System.Collections.Generic;
using System.IO;
using FiveDo.Core;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Host.Netplay;

/// <summary>
/// Captures and applies the compressed machine state used for join and reconnect.
/// </summary>
public static class NetplayStateTransfer
{
    /// <summary>Captures a compressed state and the hash of its last assembled frame.</summary>
    /// <param name="machine">Machine to snapshot. The caller must pause it first.</param>
    /// <param name="discHash">Disc identity stored in and checked against the state.</param>
    /// <returns>The state payload.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="machine"/> is null.</exception>
    public static NetplayStateMessage Capture(FiveDoMachine machine, string? discHash)
    {
        ArgumentNullException.ThrowIfNull(machine);
        using var stream = new MemoryStream();
        machine.SaveState(stream, discHash, compress: true);
        return new NetplayStateMessage(
            machine.FramesExecuted,
            FrameHasher.Hash(machine.Frame),
            stream.ToArray());
    }

    /// <summary>Loads a state and validates its frame, frame hash, and warnings.</summary>
    /// <param name="machine">Target machine. The caller must pause it first.</param>
    /// <param name="message">State payload from the host.</param>
    /// <param name="discHash">Expected disc identity.</param>
    /// <param name="error">Failure detail, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the state loaded and matched.</returns>
    public static bool TryApply(
        FiveDoMachine machine,
        NetplayStateMessage message,
        string? discHash,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(message);
        error = null;
        byte[] previousState;
        try
        {
            using var snapshot = new MemoryStream();
            machine.SaveState(snapshot, compress: true);
            previousState = snapshot.ToArray();
        }
        catch (Exception exception) when (
            exception is InvalidDataException
                or IOException
                or ArgumentException
                or InvalidOperationException
                or EmulationException)
        {
            error = $"The current machine state could not be captured before applying the transfer: {exception.Message}";
            return false;
        }

        try
        {
            machine.LoadState(message.Data, discHash);
        }
        catch (Exception exception) when (
            exception is InvalidDataException
                or IOException
                or ArgumentException
                or InvalidOperationException
                or EmulationException)
        {
            return Rollback(
                machine,
                previousState,
                $"The transferred state could not be loaded: {exception.Message}",
                out error);
        }

        if (machine.FramesExecuted != message.StartFrame)
        {
            return Rollback(
                machine,
                previousState,
                $"The transferred state starts at frame {machine.FramesExecuted}, "
                + $"but the host announced {message.StartFrame}.",
                out error);
        }

        var frameHash = FrameHasher.Hash(machine.Frame);
        if (frameHash != message.FrameHash)
        {
            return Rollback(
                machine,
                previousState,
                $"The transferred state frame hash is 0x{frameHash:X8}, "
                + $"but the host announced 0x{message.FrameHash:X8}.",
                out error);
        }

        if (machine.StateWarnings.Count > 0)
        {
            var warnings = new List<string>(machine.StateWarnings);
            return Rollback(
                machine,
                previousState,
                "The transferred state reported warnings: " + string.Join("; ", warnings),
                out error);
        }

        return true;
    }

    private static bool Rollback(
        FiveDoMachine machine,
        byte[] previousState,
        string message,
        out string? error)
    {
        try
        {
            machine.LoadState(previousState);
            error = message;
        }
        catch (Exception exception) when (
            exception is InvalidDataException
                or IOException
                or ArgumentException
                or InvalidOperationException
                or EmulationException)
        {
            error = message + $" The previous state could not be restored: {exception.Message}";
        }

        return false;
    }
}
