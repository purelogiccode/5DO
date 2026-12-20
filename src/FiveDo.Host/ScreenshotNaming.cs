using System;
using System.IO;

namespace FiveDo.Host;

/// <summary>File-name and uniqueness rules shared by screenshot and recording capture paths.</summary>
public static class ScreenshotNaming
{
    /// <summary>Resolves a screenshot path that does not overwrite an existing capture.</summary>
    /// <param name="directory">Destination directory.</param>
    /// <param name="baseName">Base file name without extension.</param>
    /// <param name="extension">File extension, including the leading dot.</param>
    /// <returns>A unique path that also avoids colliding with the native-frame sibling.</returns>
    public static string ResolveUniquePath(string directory, string baseName, string extension)
    {
        var path = Path.Combine(directory, baseName + extension);
        for (var suffix = 2; File.Exists(path) || File.Exists(GetNativeSibling(path)); suffix++)
        {
            path = Path.Combine(directory, $"{baseName}-{suffix}{extension}");
        }

        return path;
    }

    /// <summary>Gets the path of the native-resolution sibling for a screenshot.</summary>
    /// <param name="path">Screenshot path.</param>
    /// <returns>The native sibling path.</returns>
    public static string GetNativeSibling(string path)
    {
        return Path.Combine(
            Path.GetDirectoryName(path) ?? string.Empty,
            Path.GetFileNameWithoutExtension(path) + "-native" + Path.GetExtension(path));
    }

    /// <summary>Replaces invalid file-name characters with dashes.</summary>
    /// <param name="value">Raw title or label.</param>
    /// <returns>The sanitized name, trimmed.</returns>
    public static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var buffer = value.ToCharArray();
        for (var i = 0; i < buffer.Length; i++)
        {
            if (Array.IndexOf(invalid, buffer[i]) >= 0)
            {
                buffer[i] = '-';
            }
        }

        return new string(buffer).Trim();
    }
}
