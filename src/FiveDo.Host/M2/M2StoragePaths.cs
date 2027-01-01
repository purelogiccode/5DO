using System;
using System.IO;
using System.Text;

namespace FiveDo.Host.M2;

/// <summary>
/// Resolves portable-mode M2 save-state and NVRAM paths.
/// </summary>
public static class M2StoragePaths
{
    /// <summary>Gets the synthetic per-game ID used for M2 storage.</summary>
    /// <param name="setName">M2 set name.</param>
    /// <returns>An uppercase ID beginning with <c>M2_</c>.</returns>
    public static string GetGameId(string setName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setName);
        var builder = new StringBuilder("M2_");
        foreach (char character in setName.Trim().ToUpperInvariant())
        {
            builder.Append(char.IsAsciiLetterOrDigit(character) || character is '-' or '_'
                ? character
                : '_');
        }

        return builder.ToString();
    }

    /// <summary>Resolves the per-set M2 manual save-state directory.</summary>
    /// <param name="settings">Application settings.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The state directory used by host and desktop saves.</returns>
    public static string ResolveStateDirectory(AppSettings settings, string setName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ResolveStateDirectory(settings.ResolveSaveDirectory(), setName);
    }

    /// <summary>Resolves the per-set M2 save-state directory below an explicit states root.</summary>
    /// <param name="saveRoot">Root save-state directory.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The state directory.</returns>
    public static string ResolveStateDirectory(string saveRoot, string setName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveRoot);
        return Path.Combine(Path.GetFullPath(saveRoot), GetGameId(setName));
    }

    /// <summary>Resolves one M2 save-state slot path.</summary>
    /// <param name="settings">Application settings.</param>
    /// <param name="setName">M2 set name.</param>
    /// <param name="slot">Zero-based slot index (0-9).</param>
    /// <returns>The full state file path.</returns>
    public static string ResolveStateFile(AppSettings settings, string setName, int slot = 0)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ResolveStateFile(settings.ResolveSaveDirectory(), setName, slot);
    }

    /// <summary>Resolves one M2 save-state slot path below an explicit states root.</summary>
    /// <param name="saveRoot">Root save-state directory.</param>
    /// <param name="setName">M2 set name.</param>
    /// <param name="slot">Zero-based slot index (0-9).</param>
    /// <returns>The full state file path.</returns>
    public static string ResolveStateFile(string saveRoot, string setName, int slot = 0)
    {
        if (slot is < 0 or > 9)
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "M2 save slots must be 0-9.");
        }

        return Path.Combine(ResolveStateDirectory(saveRoot, setName), $"slot-{slot:00}.m2state");
    }

    /// <summary>Resolves the per-set rolling autosave state file below an explicit states root.</summary>
    /// <param name="saveRoot">Root save-state directory.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The autosave state file path.</returns>
    public static string ResolveAutoSaveFile(string saveRoot, string setName)
    {
        return Path.Combine(ResolveStateDirectory(saveRoot, setName), "autosave.m2state");
    }

    /// <summary>Resolves the per-set rolling autosave state file below the configured save root.</summary>
    /// <param name="settings">Application settings.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The autosave state file path.</returns>
    public static string ResolveAutoSaveFile(AppSettings settings, string setName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ResolveAutoSaveFile(settings.ResolveSaveDirectory(), setName);
    }

    /// <summary>Resolves the per-set M2 NVRAM directory below the configured NVRAM root.</summary>
    /// <param name="settings">Application settings.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The NVRAM directory.</returns>
    public static string ResolveNvramDirectory(AppSettings settings, string setName)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ResolveNvramDirectory(settings.ResolveNvramDirectory(), setName);
    }

    /// <summary>Resolves the per-set M2 NVRAM directory below an explicit NVRAM root.</summary>
    /// <param name="nvramRoot">Root NVRAM directory.</param>
    /// <param name="setName">M2 set name.</param>
    /// <returns>The NVRAM directory.</returns>
    public static string ResolveNvramDirectory(string nvramRoot, string setName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nvramRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(setName);
        return Path.Combine(Path.GetFullPath(nvramRoot), "M2", GetGameId(setName));
    }
}
