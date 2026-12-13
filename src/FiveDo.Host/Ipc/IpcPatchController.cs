using System;
using System.Linq;
using FiveDo.Storage;

namespace FiveDo.Host.Ipc;

/// <summary>
/// Maps the runtime game-patch documents onto the IPC request surface.
/// </summary>
/// <remarks>
/// A toggle updates the stored document only. The running machine keeps the patch set
/// that was resolved when the disc opened, so the caller applies the change on the next
/// boot. Per-game entries take precedence when the same identifier exists in both the
/// per-game and shared <c>global.json</c> documents.
/// </remarks>
public static class IpcPatchController
{
    /// <summary>Lists the resolved patch entries for a game.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID whose patches are listed.</param>
    /// <returns>The resolved entries in apply order.</returns>
    /// <exception cref="IpcCommandException">No game is loaded or the document is invalid.</exception>
    public static IpcPatchResult[] List(string directory, string gameId)
    {
        string normalized = RequireGameId(gameId);
        GamePatchResolution resolution = GamePatchStore.Resolve(directory, normalized);
        return [.. resolution.Entries.Select(ToResult)];
    }

    /// <summary>Enables or disables one resolved patch entry.</summary>
    /// <param name="directory">Patch directory.</param>
    /// <param name="gameId">Game ID whose patches are managed.</param>
    /// <param name="id">Stable patch identifier.</param>
    /// <param name="enabled">Requested state.</param>
    /// <returns>The updated entry.</returns>
    /// <exception cref="IpcCommandException">The game, patch, or document is unavailable.</exception>
    public static IpcPatchResult Set(string directory, string gameId, string id, bool enabled)
    {
        string normalized = RequireGameId(gameId);
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new IpcCommandException(
                IpcErrorCodes.InvalidArgument,
                "A patch identifier is required.");
        }

        GamePatchResolution before = GamePatchStore.Resolve(directory, normalized);
        GamePatchEntry? target = before.Entries.FirstOrDefault(
                entry => string.Equals(entry.Origin, "game", StringComparison.Ordinal)
                    && string.Equals(entry.Id, id, StringComparison.Ordinal))
            ?? before.Entries.FirstOrDefault(
                entry => string.Equals(entry.Origin, "global", StringComparison.Ordinal)
                    && string.Equals(entry.Id, id, StringComparison.Ordinal));
        if (target is null)
        {
            throw new IpcCommandException(
                IpcErrorCodes.TargetNotFound,
                $"The patch '{id}' was not found.");
        }

        bool global = string.Equals(target.Origin, "global", StringComparison.Ordinal);
        if (!GamePatchStore.SetEnabled(
                directory,
                global ? string.Empty : normalized,
                id,
                enabled,
                global))
        {
            throw new IpcCommandException(
                IpcErrorCodes.TargetNotFound,
                $"The patch '{id}' could not be updated.");
        }

        GamePatchResolution after = GamePatchStore.Resolve(directory, normalized);
        GamePatchEntry? updated = after.Entries.FirstOrDefault(
            entry => string.Equals(entry.Origin, target.Origin, StringComparison.Ordinal)
                && string.Equals(entry.Id, id, StringComparison.Ordinal));
        if (updated is null)
        {
            throw new IpcCommandException(
                IpcErrorCodes.InternalError,
                $"The patch '{id}' disappeared after it was updated.");
        }

        return ToResult(updated);
    }

    private static string RequireGameId(string gameId)
    {
        string normalized = GamePatchStore.NormalizeGameId(gameId);
        if (normalized.Length == 0 || string.Equals(normalized, "global", StringComparison.Ordinal))
        {
            throw new IpcCommandException(
                IpcErrorCodes.SessionNotRunning,
                "No game is loaded, so its patches cannot be managed.");
        }

        return normalized;
    }

    private static IpcPatchResult ToResult(GamePatchEntry entry)
    {
        string? description = string.IsNullOrWhiteSpace(entry.Author)
            ? NullIfEmpty(entry.Notes)
            : entry.Author.Trim();
        return new IpcPatchResult(
            entry.Id,
            entry.Name,
            description,
            NullIfEmpty(entry.Group),
            entry.Enabled);
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
