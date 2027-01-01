using System;
using System.Globalization;
using System.IO;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host;

/// <summary>
/// Writes a file through a same-directory temporary file and an atomic replace.
/// </summary>
/// <remarks>
/// Cloud-sync providers and processes that hold a file open without delete sharing can
/// reject the atomic replace even when the destination is writable. The writer then copies
/// the completed temporary file over the destination, which keeps the new contents at the
/// cost of atomicity. Failures are logged and reported to the caller instead of escaping.
/// </remarks>
internal static class AtomicFile
{
    /// <summary>Writes text to a file, preferring an atomic replace.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="contents">Complete file contents.</param>
    /// <param name="description">Short description used in log messages.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the file was written; otherwise <see langword="false"/>.</returns>
    internal static bool WriteAllText(
        string path,
        string contents,
        string description,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(contents);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);

        var temporary = CreateTemporaryPath(path);
        try
        {
            CreateDirectory(path);
            File.WriteAllText(temporary, contents);
            return Replace(temporary, path, description, log);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailure(exception, path, description, log);
            return false;
        }
        finally
        {
            TryDelete(temporary, log);
        }
    }

    /// <summary>Writes bytes to a file, preferring an atomic replace.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="contents">Complete file contents.</param>
    /// <param name="description">Short description used in log messages.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when the file was written; otherwise <see langword="false"/>.</returns>
    internal static bool WriteAllBytes(
        string path,
        ReadOnlySpan<byte> contents,
        string description,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);

        var temporary = CreateTemporaryPath(path);
        try
        {
            CreateDirectory(path);
            File.WriteAllBytes(temporary, contents);
            return Replace(temporary, path, description, log);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailure(exception, path, description, log);
            return false;
        }
        finally
        {
            TryDelete(temporary, log);
        }
    }

    /// <summary>
    /// Copies an unreadable or invalid file to a nearby backup before a caller rebuilds it.
    /// </summary>
    /// <param name="path">Source file path.</param>
    /// <param name="description">Short description used in log messages.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>
    /// <see langword="true"/> when the file is absent or a backup was preserved; otherwise
    /// <see langword="false"/> when the caller must not overwrite the original.
    /// </returns>
    internal static bool TryBackupUnreadableFile(
        string path,
        string description,
        IAppLogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        if (!File.Exists(path))
        {
            return true;
        }

        string backup = path
            + ".invalid-"
            + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)
            + "-"
            + Path.GetRandomFileName()[..4]
            + ".bak";
        try
        {
            File.Copy(path, backup, overwrite: false);
            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The invalid {description} at {path} was preserved as {backup}."));
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (!File.Exists(path))
            {
                return true;
            }

            log.WithoutBugReport().Warning(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The invalid {description} at {path} could not be backed up; overwriting is disabled."),
                exception);
            return false;
        }
    }

    private static bool Replace(
        string temporary,
        string path,
        string description,
        IAppLogger logger)
    {
        try
        {
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The destination may be a cloud-sync placeholder or be held open without
            // delete sharing. Replacing its contents directly is not atomic, but it is
            // preferable to failing the save and aborting the caller.
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Atomic replace for the {description} at {path} was denied; copying directly."));
            File.Copy(temporary, path, overwrite: true);
            return true;
        }
    }

    private static string CreateTemporaryPath(string path)
    {
        // A per-write name avoids collisions between the desktop shell and a CLI process
        // that share a data directory.
        return path + "." + Path.GetRandomFileName() + ".tmp";
    }

    private static void CreateDirectory(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static void LogFailure(
        Exception exception,
        string path,
        string description,
        IAppLogger logger)
    {
        logger.WithoutBugReport().Warning(
            string.Create(
                CultureInfo.InvariantCulture,
                $"The {description} at {path} could not be written."),
            exception);
    }

    private static void TryDelete(string path, IAppLogger logger)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The temporary file {path} could not be deleted."),
                exception);
        }
    }
}
