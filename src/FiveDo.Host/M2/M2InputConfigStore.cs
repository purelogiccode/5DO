using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FiveDo.Platform;

namespace FiveDo.Host.M2;

/// <summary>
/// Stores named 3DO M2 input profiles as JSON files under the 5DO data directory.
/// </summary>
/// <remarks>
/// Names are normalized with <see cref="PortablePaths.NormalizeProfileName"/> so a
/// profile can never escape the profile directory. The on-disk JSON is the same shape
/// used by <see cref="AppSettings.M2Input"/>.
/// </remarks>
public static class M2InputConfigStore
{
    /// <summary>Gets the file extension used by M2 input profiles.</summary>
    public const string Extension = ".json";

    /// <summary>Gets the default directory for named M2 input profiles.</summary>
    public static string DefaultDirectory => Path.Combine(PortablePaths.DataDirectory, "m2-input-profiles");

    /// <summary>Resolves an optional profile directory.</summary>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The absolute profile directory.</returns>
    public static string ResolveDirectory(string? directory = null)
    {
        return string.IsNullOrWhiteSpace(directory)
            ? DefaultDirectory
            : Path.GetFullPath(directory);
    }

    /// <summary>Lists the named profiles in a directory, case-insensitively sorted.</summary>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>Profile names without the JSON extension; empty when the directory is absent.</returns>
    public static IReadOnlyList<string> List(string? directory = null)
    {
        var resolved = ResolveDirectory(directory);
        if (!Directory.Exists(resolved))
        {
            return [];
        }

        return Directory.EnumerateFiles(resolved, "*" + Extension)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray()!;
    }

    /// <summary>Gets the path of a named profile.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The absolute profile path.</returns>
    /// <exception cref="ArgumentException">Thrown when the name has no usable characters.</exception>
    public static string GetPath(string name, string? directory = null)
    {
        var normalized = PortablePaths.NormalizeProfileName(name);
        return Path.Combine(ResolveDirectory(directory), normalized + Extension);
    }

    /// <summary>Loads a named profile.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized profile.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the profile does not exist.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not a valid M2 input profile.</exception>
    public static M2InputConfig Load(string name, string? directory = null)
    {
        var path = ResolveExistingPath(name, directory);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"M2 input profile '{name}' does not exist.", path);
        }

        return LoadFile(path);
    }

    /// <summary>Saves a profile under a name, overwriting an existing file.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="profile">Profile to save.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized profile name.</returns>
    /// <exception cref="ArgumentException">Thrown when the name has no usable characters.</exception>
    public static string Save(string name, M2InputConfig profile, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalized = PortablePaths.NormalizeProfileName(name);
        var path = ResolveExistingPath(normalized, directory);
        SaveFile(path, profile);
        return Path.GetFileNameWithoutExtension(path);
    }

    /// <summary>Deletes a named profile.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns><see langword="true"/> when the file was deleted; <see langword="false"/> when it was absent.</returns>
    public static bool Delete(string name, string? directory = null)
    {
        var path = ResolveExistingPath(name, directory);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    /// <summary>Loads an M2 input profile file from an explicit path.</summary>
    /// <param name="path">Profile file path.</param>
    /// <returns>The normalized profile.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the file does not exist.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not a valid M2 input profile.</exception>
    public static M2InputConfig LoadProfile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"M2 input profile was not found: {path}", path);
        }

        return LoadFile(path);
    }

    /// <summary>Saves an M2 input profile to an explicit path.</summary>
    /// <param name="path">Destination profile path.</param>
    /// <param name="profile">Profile to save.</param>
    public static void SaveProfile(string path, M2InputConfig profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(profile);
        SaveFile(path, profile);
    }

    /// <summary>Imports an M2 input profile file into the named profile directory.</summary>
    /// <param name="sourcePath">Source profile path.</param>
    /// <param name="name">Optional destination name; the source file stem is used when empty.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized destination profile name.</returns>
    /// <exception cref="InvalidDataException">Thrown when the source is not a valid M2 input profile.</exception>
    public static string Import(string sourcePath, string? name = null, string? directory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The M2 input profile to import does not exist.", sourcePath);
        }

        M2InputConfig profile = LoadFile(sourcePath);
        var candidate = string.IsNullOrWhiteSpace(name)
            ? Path.GetFileNameWithoutExtension(sourcePath)
            : name;
        return Save(candidate, profile, directory);
    }

    /// <summary>Exports a named profile to a destination file.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="destinationPath">Destination path.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The absolute destination path.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the named profile does not exist.</exception>
    public static string Export(string name, string destinationPath, string? directory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        M2InputConfig profile = Load(name, directory);
        var target = Path.GetFullPath(destinationPath);
        SaveFile(target, profile);
        return target;
    }

    private static string ResolveExistingPath(string name, string? directory)
    {
        var path = GetPath(name, directory);
        var resolved = ResolveDirectory(directory);
        if (!Directory.Exists(resolved))
        {
            return path;
        }

        var fileName = Path.GetFileName(path);
        var files = Directory.EnumerateFiles(resolved, "*" + Extension).ToArray();
        var exact = files.FirstOrDefault(candidate => string.Equals(
            Path.GetFileName(candidate),
            fileName,
            StringComparison.Ordinal));
        return exact ?? files.FirstOrDefault(candidate => string.Equals(
            Path.GetFileName(candidate),
            fileName,
            StringComparison.OrdinalIgnoreCase)) ?? path;
    }

    private static M2InputConfig LoadFile(string path)
    {
        try
        {
            M2InputConfig? profile = JsonSerializer.Deserialize(
                File.ReadAllText(path),
                AppSettingsJsonContext.Default.M2InputConfig);
            if (profile is null)
            {
                throw new InvalidDataException($"M2 input profile '{path}' is empty.");
            }

            profile.Normalize();
            return profile;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"M2 input profile '{path}' is not valid JSON.", exception);
        }
    }

    private static void SaveFile(string path, M2InputConfig profile)
    {
        profile.Normalize();
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(
                temporary,
                JsonSerializer.Serialize(profile, AppSettingsJsonContext.Default.M2InputConfig));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }
}
