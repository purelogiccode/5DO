using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FiveDo.Core;
using FiveDo.Platform;

namespace FiveDo.Input;

/// <summary>
/// Stores named input profiles as JSON files under the 5DO data directory.
/// </summary>
/// <remarks>
/// Names are normalized with <see cref="PortablePaths.NormalizeProfileName"/> so a
/// profile can never escape the profile directory. The on-disk format is exactly the
/// same as <see cref="InputProfileStore"/>, so a named profile can be copied in or out
/// with the Import and Export actions.
/// </remarks>
public static class NamedInputProfileStore
{
    /// <summary>Gets the file extension used by input profiles.</summary>
    public const string Extension = ".json";

    /// <summary>Gets the default directory for named input profiles.</summary>
    public static string DefaultDirectory => Path.Combine(PortablePaths.DataDirectory, "input-profiles");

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
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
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

    /// <summary>Loads a named profile.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized profile.</returns>
    /// <exception cref="FileNotFoundException">Thrown when the profile does not exist.</exception>
    /// <exception cref="InvalidDataException">Thrown when the file is not a valid input profile.</exception>
    public static InputProfile Load(string name, string? directory = null)
    {
        var path = ResolveExistingPath(name, directory);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Input profile '{name}' does not exist.", path);
        }

        return InputProfileStore.Load(path);
    }

    /// <summary>Saves a profile under a name, overwriting an existing file.</summary>
    /// <param name="name">Profile name.</param>
    /// <param name="profile">Profile to save.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized profile name.</returns>
    /// <exception cref="ArgumentException">Thrown when the name has no usable characters.</exception>
    public static string Save(string name, InputProfile profile, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalized = PortablePaths.NormalizeProfileName(name);
        var path = ResolveExistingPath(normalized, directory);
        InputProfileStore.Save(path, profile);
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

    /// <summary>Imports an input profile file into the named profile directory.</summary>
    /// <param name="sourcePath">Source profile path.</param>
    /// <param name="name">Optional destination name; the source file stem is used when empty.</param>
    /// <param name="directory">Directory override, or <see langword="null"/> for the default.</param>
    /// <returns>The normalized destination profile name.</returns>
    /// <exception cref="InvalidDataException">Thrown when the source is not a valid input profile.</exception>
    public static string Import(string sourcePath, string? name = null, string? directory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The input profile to import does not exist.", sourcePath);
        }

        InputProfile profile = InputProfileStore.Load(sourcePath);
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
        InputProfile profile = Load(name, directory);
        var target = Path.GetFullPath(destinationPath);
        InputProfileStore.Save(target, profile);
        return target;
    }
}
