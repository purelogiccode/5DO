using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace FiveDo.Platform;

/// <summary>
/// Resolves the directory that owns settings, NVRAM, logs, cheats, and library state.
/// </summary>
/// <remarks>
/// By default the directory is the per-user application-data folder. A
/// <c>portable.flag</c> file next to the executable (or <c>--portable</c>, which sets
/// <c>FIVEDO_PORTABLE=1</c>) keeps everything beside the executable instead. Setting
/// <c>FIVEDO_DATA_DIR</c> overrides both, and <c>FIVEDO_PROFILE</c> selects a named
/// profile directory under <c>profiles/</c>.
/// </remarks>
public static class PortablePaths
{
    /// <summary>The flag file name that enables portable mode.</summary>
    public const string PortableFlagName = "portable.flag";

    /// <summary>The file that stores the default named profile for the next launch.</summary>
    public const string DefaultProfileFileName = "default-profile.txt";

    private static readonly Lock ProfileGate = new();
    private static bool _activeDefaultProfileLoaded;
    private static string? _activeDefaultProfile;

    /// <summary>Gets the directory containing the running executable.</summary>
    public static string ApplicationDirectory => AppContext.BaseDirectory;

    /// <summary>Gets the explicit data-directory override, if one is configured.</summary>
    public static string? DataDirectoryOverride
    {
        get
        {
            var value = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR");
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
    }

    /// <summary>Gets the normalized named configuration profile, if one is configured.</summary>
    /// <remarks>
    /// <c>FIVEDO_PROFILE</c> takes precedence; otherwise the <c>default-profile.txt</c>
    /// file in the base data directory selects the profile for the next launch.
    /// </remarks>
    public static string? ProfileName
    {
        get
        {
            var value = Environment.GetEnvironmentVariable("FIVEDO_PROFILE");
            if (!string.IsNullOrWhiteSpace(value) && TryNormalizeProfileName(value, out string normalized))
            {
                return normalized;
            }

            return ActiveDefaultProfileName();
        }
    }

    private static string? ActiveDefaultProfileName()
    {
        lock (ProfileGate)
        {
            if (!_activeDefaultProfileLoaded)
            {
                _activeDefaultProfile = GetDefaultProfile(BaseDataDirectory);
                _activeDefaultProfileLoaded = true;
            }

            return _activeDefaultProfile;
        }
    }

    internal static void ResetActiveProfileCacheForTests()
    {
        lock (ProfileGate)
        {
            _activeDefaultProfileLoaded = false;
            _activeDefaultProfile = null;
        }
    }

    /// <summary>Gets a value indicating whether portable mode is active.</summary>
    public static bool IsPortable =>
        string.Equals(Environment.GetEnvironmentVariable("FIVEDO_PORTABLE"), "1", StringComparison.Ordinal)
        || File.Exists(Path.Combine(ApplicationDirectory, PortableFlagName));

    /// <summary>
    /// Gets a value indicating whether a data-directory override or named profile is active.
    /// </summary>
    public static bool IsCustomDataDirectory => DataDirectoryOverride is not null || ProfileName is not null;

    /// <summary>Gets the data directory without applying a named profile.</summary>
    public static string BaseDataDirectory =>
        ResolveDataDirectory(ApplicationDirectory, IsPortable, DataDirectoryOverride);

    /// <summary>Gets the directory that holds named configuration profiles.</summary>
    public static string ProfilesDirectory => Path.Combine(BaseDataDirectory, "profiles");

    /// <summary>Gets the effective data directory.</summary>
    public static string DataDirectory =>
        ResolveDataDirectory(ApplicationDirectory, IsPortable, DataDirectoryOverride, ProfileName);

    /// <summary>Resolves a data directory from explicit inputs.</summary>
    /// <param name="applicationDirectory">Directory containing the executable.</param>
    /// <param name="portable">Whether portable mode is active.</param>
    /// <param name="overrideDirectory">Optional <c>FIVEDO_DATA_DIR</c> value.</param>
    /// <param name="profileName">Optional named configuration profile.</param>
    /// <returns>The absolute data directory.</returns>
    public static string ResolveDataDirectory(
        string applicationDirectory,
        bool portable,
        string? overrideDirectory,
        string? profileName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationDirectory);
        var baseDirectory = ResolveBaseDataDirectory(applicationDirectory, portable, overrideDirectory);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            return baseDirectory;
        }

        return Path.Combine(baseDirectory, "profiles", NormalizeProfileName(profileName));
    }

    /// <summary>Normalizes a profile name into a safe directory name.</summary>
    /// <param name="name">Raw profile name.</param>
    /// <returns>A non-empty name containing only letters, digits, dash, underscore, and dot.</returns>
    /// <exception cref="ArgumentException">Thrown when the name has no usable characters.</exception>
    public static string NormalizeProfileName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!TryNormalizeProfileName(name, out string normalized))
        {
            throw new ArgumentException("The profile name has no usable characters.", nameof(name));
        }

        return normalized;
    }

    /// <summary>Tries to normalize a profile name into a safe directory name.</summary>
    /// <param name="name">Raw profile name.</param>
    /// <param name="normalized">Receives the normalized name when valid.</param>
    /// <returns><see langword="true"/> when the name is usable as a profile directory.</returns>
    public static bool TryNormalizeProfileName(string? name, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var candidate = new string(
            name.Trim()
                .Select(character =>
                    char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                        ? character
                        : '_')
                .ToArray());
        if (candidate.Length == 0 || candidate is "." or "..")
        {
            return false;
        }

        normalized = candidate;
        return true;
    }

    /// <summary>Reads the default profile stored in a base data directory.</summary>
    /// <param name="baseDirectory">Base data directory.</param>
    /// <returns>The normalized profile name, or <see langword="null"/> when none is set.</returns>
    public static string? GetDefaultProfile(string baseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseDirectory);
        try
        {
            var path = Path.Combine(baseDirectory, DefaultProfileFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            var value = File.ReadAllText(path).Trim();
            return TryNormalizeProfileName(value, out string normalized) ? normalized : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Sets or clears the default profile for the next launch.</summary>
    /// <param name="profileName">Profile name, or <see langword="null"/> to clear it.</param>
    /// <param name="baseDirectory">Base data directory; defaults to <see cref="BaseDataDirectory"/>.</param>
    /// <returns>The normalized profile name, or <see langword="null"/> when cleared.</returns>
    public static string? SetDefaultProfile(string? profileName, string? baseDirectory = null)
    {
        var directory = Path.GetFullPath(baseDirectory ?? BaseDataDirectory);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, DefaultProfileFileName);
        if (string.IsNullOrWhiteSpace(profileName))
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            return null;
        }

        var normalized = NormalizeProfileName(profileName);
        File.WriteAllText(path, normalized);
        return normalized;
    }

    private static string ResolveBaseDataDirectory(
        string applicationDirectory,
        bool portable,
        string? overrideDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.GetFullPath(overrideDirectory);
        }

        if (portable)
        {
            return Path.GetFullPath(applicationDirectory);
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "5DO");
    }
}
