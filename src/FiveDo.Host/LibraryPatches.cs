using System;
using System.IO;
using FiveDo.Storage;

namespace FiveDo.Host;

/// <summary>
/// Decorates library entries with the enabled in-memory game-patch badge.
/// </summary>
/// <remarks>
/// The decorator only reads patch documents; it never applies a patch. A game is marked
/// patched when at least one entry in its resolved patch set is enabled.
/// </remarks>
public static class LibraryPatches
{
    /// <summary>Applies the patch badge to one library entry.</summary>
    /// <param name="entry">Library entry to decorate.</param>
    /// <param name="settings">Application settings that own the patch directory.</param>
    /// <returns>A decorated entry.</returns>
    public static GameLibraryEntry Apply(GameLibraryEntry entry, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(entry.GameId))
        {
            return entry;
        }

        string directory = settings.ResolvePatchesDirectory();
        try
        {
            GamePatchResolution resolution = GamePatchStore.Resolve(directory, entry.GameId);
            if (!resolution.IsValid)
            {
                return entry;
            }

            int enabled = resolution.EnabledEntries.Count;
            if (enabled == 0)
            {
                return entry;
            }

            return entry with
            {
                HasGamePatches = true,
                GamePatchBadge = "Patched",
                GamePatchTip =
                    $"{enabled} in-memory patch(es) enabled. Open File > Game Patches... to manage them.",
            };
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException)
        {
            return entry;
        }
    }
}
