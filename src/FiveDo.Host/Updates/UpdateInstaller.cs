using System;
using System.Diagnostics;
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;

namespace FiveDo.Host.Updates;

/// <summary>How a verified update package can be installed.</summary>
public enum UpdateInstallKind
{
    /// <summary>No automatic installer is available; direct the user to the release page.</summary>
    Manual,

    /// <summary>Windows portable ZIP: replace the application directory after exit.</summary>
    WindowsZip,

    /// <summary>Linux AppImage: replace the running AppImage after exit.</summary>
    LinuxAppImage,

    /// <summary>Linux tarball: replace the application directory after exit.</summary>
    LinuxTarGz,

    /// <summary>macOS DMG: replace the application bundle after exit.</summary>
    MacOsDmg,
}

/// <summary>Prepared staged update and the helper that applies it after the app exits.</summary>
/// <param name="Kind">Install strategy.</param>
/// <param name="TargetPath">Directory, AppImage, or app bundle to replace.</param>
/// <param name="StagingPath">Staged replacement contents.</param>
/// <param name="BackupPath">Rollback copy.</param>
/// <param name="HelperPath">Generated helper script.</param>
/// <param name="RestartPath">Executable to launch after a successful swap.</param>
/// <param name="LogPath">Helper log.</param>
/// <param name="Message">Human-readable status or fallback reason.</param>
public sealed record UpdateInstallPlan(
    UpdateInstallKind Kind,
    string TargetPath,
    string StagingPath,
    string BackupPath,
    string HelperPath,
    string RestartPath,
    string LogPath,
    string Message)
{
    /// <summary>Gets a value indicating whether the helper can apply this plan.</summary>
    public bool CanInstall => Kind != UpdateInstallKind.Manual;
}

/// <summary>
/// Stages a verified update package and launches a small helper that waits for the running
/// process to exit, copies the staged files over the installation, and restarts 5DO with
/// rollback on failure. Only files replaced by the update are backed up, so settings,
/// saves, NVRAM, and game files inside the application folder are never removed.
/// </summary>
/// <remarks>
/// The trust anchor is the release <c>SHA256SUMS.txt</c> fetched over HTTPS. The helper
/// never runs a package that failed verification. Automatic installation is intentionally
/// limited to writable portable builds: Windows ZIP, Linux AppImage/tarball, and macOS
/// DMG. Package-manager installs fall back to the release page.
/// </remarks>
public static class UpdateInstaller
{
    private const string WindowsOverlayHelper = """
        param(
            [int]$ParentPid,
            [string]$Target,
            [string]$Staging,
            [string]$Backup,
            [string]$Restart,
            [string]$Log
        )
        $ErrorActionPreference = 'Stop'
        function Write-Log([string]$Message) {
            Add-Content -LiteralPath $Log -Value ("{0:o} {1}" -f (Get-Date), $Message)
        }
        function Remove-AddedFiles {
            if (-not (Test-Path -LiteralPath $Staging)) {
                return
            }
            $root = (Resolve-Path -LiteralPath $Staging).Path.TrimEnd('\', '/')
            Get-ChildItem -LiteralPath $Staging -Recurse -File -Force | ForEach-Object {
                $relative = $_.FullName.Substring($root.Length).TrimStart('\', '/')
                if (-not (Test-Path -LiteralPath (Join-Path $Backup $relative))) {
                    $destination = Join-Path $Target $relative
                    if (Test-Path -LiteralPath $destination) {
                        Remove-Item -LiteralPath $destination -Force
                    }
                }
            }
        }
        function Restore-Backup {
            try {
                Remove-AddedFiles
                if (Test-Path -LiteralPath $Backup) {
                    Get-ChildItem -LiteralPath $Backup -Force |
                        Copy-Item -Destination $Target -Recurse -Force
                }
            }
            catch {
                Write-Log "Rollback failed: $_"
            }
        }
        try {
            Wait-Process -Id $ParentPid -Timeout 120 -ErrorAction SilentlyContinue
            if (Get-Process -Id $ParentPid -ErrorAction SilentlyContinue) {
                Write-Log "5DO did not exit; update canceled."
                exit 2
            }
            Start-Sleep -Milliseconds 700
            try {
                Get-ChildItem -LiteralPath $Staging -Force |
                    Copy-Item -Destination $Target -Recurse -Force
            }
            catch {
                Write-Log "Could not copy the staged update: $_"
                Restore-Backup
                exit 2
            }
            $process = $null
            try {
                $process = Start-Process -FilePath $Restart -PassThru
            }
            catch {
                Write-Log "New version could not start: $_"
                Restore-Backup
                try {
                    Start-Process -FilePath $Restart | Out-Null
                }
                catch {
                }
                exit 1
            }
            Start-Sleep -Seconds 6
            if ($process.HasExited -and $process.ExitCode -ne 0) {
                Write-Log "New version exited with $($process.ExitCode); rolling back."
                Restore-Backup
                Start-Process -FilePath $Restart
                exit 1
            }
            Remove-Item -LiteralPath $Staging -Recurse -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $Backup -Recurse -Force -ErrorAction SilentlyContinue
            Write-Log "Update applied."
            exit 0
        }
        catch {
            Write-Log "Update failed: $_"
            exit 2
        }
        """;

    private const string UnixOverlayHelper = """
        #!/usr/bin/env bash
        set -u
        pid="$1"
        target="$2"
        staging="$3"
        backup="$4"
        restart="$5"
        log="$6"
        exec >>"$log" 2>&1
        remove_added_files() {
            if [ ! -d "$staging" ]; then
                return
            fi
            (cd "$staging" && find . -type f -print) | while IFS= read -r relative; do
                if [ ! -e "$backup/$relative" ]; then
                    rm -f -- "$target/${relative#./}"
                fi
            done
        }
        restore_backup() {
            remove_added_files
            if [ -d "$backup" ]; then
                cp -af "$backup"/. "$target"/ || echo "rollback copy failed"
            fi
        }
        for _ in $(seq 1 240); do
            kill -0 "$pid" 2>/dev/null || break
            sleep 0.5
        done
        if kill -0 "$pid" 2>/dev/null; then
            echo "5DO did not exit; update canceled"
            exit 2
        fi
        sleep 0.7
        if ! cp -af "$staging"/. "$target"/; then
            echo "could not copy the staged update; rolled back"
            restore_backup
            exit 3
        fi
        "$restart" --no-update-check >/dev/null 2>&1 &
        new_pid=$!
        sleep 6
        if ! kill -0 "$new_pid" 2>/dev/null; then
            echo "new version exited; rolling back"
            restore_backup
            "$restart" --no-update-check >/dev/null 2>&1 &
            exit 4
        fi
        rm -rf -- "$staging" "$backup"
        echo "update applied"
        exit 0
        """;

    private const string UnixAppImageHelper = """
        #!/usr/bin/env bash
        set -u
        pid="$1"
        target="$2"
        staging="$3"
        backup="$4"
        restart="$5"
        log="$6"
        exec >>"$log" 2>&1
        for _ in $(seq 1 240); do
            kill -0 "$pid" 2>/dev/null || break
            sleep 0.5
        done
        if kill -0 "$pid" 2>/dev/null; then
            echo "5DO did not exit; update canceled"
            exit 2
        fi
        sleep 0.7
        rm -rf -- "$backup" 2>/dev/null || true
        if ! mv -- "$target" "$backup"; then
            echo "could not move the current AppImage"
            exit 2
        fi
        if ! mv -- "$staging" "$target"; then
            rm -rf -- "$target" 2>/dev/null || true
            mv -- "$backup" "$target"
            echo "could not move the staged AppImage; rolled back"
            exit 3
        fi
        "$restart" --no-update-check >/dev/null 2>&1 &
        new_pid=$!
        sleep 6
        if ! kill -0 "$new_pid" 2>/dev/null; then
            echo "new version exited; rolling back"
            rm -rf -- "$target" 2>/dev/null || true
            mv -- "$backup" "$target"
            "$restart" --no-update-check >/dev/null 2>&1 &
            exit 4
        fi
        echo "update applied"
        exit 0
        """;

    /// <summary>Stages a verified package for installation.</summary>
    /// <param name="package">Verified update package.</param>
    /// <param name="targetPath">Optional target override for tests.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The install plan, or a manual fallback with a reason.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="package"/> is null.</exception>
    /// <exception cref="FileNotFoundException">Thrown when the package is missing.</exception>
    /// <exception cref="InvalidDataException">Thrown when the package hash or archive is invalid.</exception>
    public static UpdateInstallPlan Prepare(
        UpdatePackage package,
        string? targetPath = null,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ValidatePackage(package, log);

        if (OperatingSystem.IsWindows())
        {
            return PrepareWindows(package, targetPath, log);
        }

        if (OperatingSystem.IsLinux())
        {
            var appImage = Environment.GetEnvironmentVariable("APPIMAGE");
            return string.IsNullOrWhiteSpace(appImage)
                ? PrepareLinuxTarGz(package, targetPath, log)
                : PrepareLinuxAppImage(package, appImage);
        }

        if (OperatingSystem.IsMacOS())
        {
            return PrepareMacOs(package, targetPath, log);
        }

        return Manual("Automatic installation is not supported on this platform.");
    }

    /// <summary>Stages a verified package for an explicit install strategy. Intended for tests.</summary>
    /// <param name="package">Verified update package.</param>
    /// <param name="targetPath">Optional target override.</param>
    /// <param name="kind">Install strategy to stage.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The install plan, or a manual fallback with a reason.</returns>
    internal static UpdateInstallPlan Prepare(
        UpdatePackage package,
        string? targetPath,
        UpdateInstallKind kind,
        IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Host);
        ValidatePackage(package, log);
        return kind switch
        {
            UpdateInstallKind.WindowsZip => PrepareWindows(package, targetPath, log),
            UpdateInstallKind.LinuxTarGz => PrepareLinuxTarGz(package, targetPath, log),
            UpdateInstallKind.LinuxAppImage => PrepareLinuxAppImage(
                package,
                Environment.GetEnvironmentVariable("APPIMAGE") ?? string.Empty),
            UpdateInstallKind.MacOsDmg => PrepareMacOs(package, targetPath, log),
            _ => Manual("Automatic installation is not supported on this platform."),
        };
    }

    private static void ValidatePackage(UpdatePackage package, IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!File.Exists(package.PackagePath))
        {
            throw new FileNotFoundException("The downloaded update package is missing.", package.PackagePath);
        }

        if (!HashMatches(package.PackagePath, package.Sha256))
        {
            throw new InvalidDataException("The downloaded update package failed SHA-256 verification.");
        }

        logger.Information(
            $"Staging 5DO {package.Version} update from {package.ReleasePageUrl}.");
    }

    /// <summary>Launches the detached helper for an install plan.</summary>
    /// <param name="plan">Prepared plan.</param>
    /// <returns><see langword="true"/> when the helper started.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="plan"/> is null.</exception>
    /// <exception cref="FileNotFoundException">Thrown when the helper script is missing.</exception>
    public static bool Launch(UpdateInstallPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanInstall)
        {
            return false;
        }

        if (!File.Exists(plan.HelperPath))
        {
            throw new FileNotFoundException("The update helper script is missing.", plan.HelperPath);
        }

        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(plan.HelperPath) ?? string.Empty,
            }
            : new ProcessStartInfo("/bin/bash")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(plan.HelperPath) ?? string.Empty,
            };

        if (OperatingSystem.IsWindows())
        {
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-WindowStyle");
            startInfo.ArgumentList.Add("Hidden");
            startInfo.ArgumentList.Add("-File");
        }

        startInfo.ArgumentList.Add(plan.HelperPath);
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add(plan.TargetPath);
        startInfo.ArgumentList.Add(plan.StagingPath);
        startInfo.ArgumentList.Add(plan.BackupPath);
        startInfo.ArgumentList.Add(plan.RestartPath);
        startInfo.ArgumentList.Add(plan.LogPath);

        using Process? process = Process.Start(startInfo);
        return process is not null;
    }

    private static UpdateInstallPlan PrepareWindows(
        UpdatePackage package,
        string? targetPath,
        IAppLogger logger)
    {
        var target = NormalizeDirectory(targetPath ?? AppContext.BaseDirectory);
        if (!File.Exists(Path.Combine(target, "FiveDo.exe"))
            || !File.Exists(Path.Combine(target, "FiveDo.Cli.exe")))
        {
            return Manual("The running build is not a portable 5DO ZIP directory.");
        }

        if (File.Exists(Path.Combine(target, ".5do-install")))
        {
            return Manual(
                "This copy of 5DO was installed with the Windows setup installer. Download and run the latest 5do-win-setup.exe installer to update.");
        }

        var parent = Path.GetDirectoryName(target);
        if (string.IsNullOrWhiteSpace(parent) || !IsWritableDirectory(parent))
        {
            return Manual("The 5DO folder cannot be replaced. Move the portable build to a writable folder or install it manually.");
        }

        var stamp = Timestamp();
        var staging = target + ".update-" + stamp;
        var backup = target + ".old-" + stamp;
        try
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            ZipFile.ExtractToDirectory(package.PackagePath, staging, overwriteFiles: true);
            if (!File.Exists(Path.Combine(staging, "FiveDo.exe")))
            {
                throw new InvalidDataException("The update ZIP does not contain FiveDo.exe.");
            }

            CreateBackup(staging, target, backup);
            var plan = CreatePlan(
                UpdateInstallKind.WindowsZip,
                target,
                staging,
                backup,
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.ps1"),
                Path.Combine(target, "FiveDo.exe"),
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.log"),
                "5DO will close, update the application files, and restart.");
            WriteHelper(plan.HelperPath, WindowsOverlayHelper);
            return plan;
        }
        catch
        {
            TryDeleteDirectory(staging, logger);
            TryDeleteDirectory(backup, logger);
            throw;
        }
    }

    private static UpdateInstallPlan PrepareLinuxAppImage(
        UpdatePackage package,
        string appImage)
    {
        if (!File.Exists(appImage))
        {
            return Manual("The running AppImage could not be found.");
        }

        var parent = Path.GetDirectoryName(Path.GetFullPath(appImage));
        if (string.IsNullOrWhiteSpace(parent) || !IsWritableDirectory(parent))
        {
            return Manual("The AppImage folder is not writable. Update it manually.");
        }

        try
        {
            var staging = appImage + ".update-" + Timestamp();
            File.Copy(package.PackagePath, staging, overwrite: true);
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(
                    staging,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            var stamp = Timestamp();
            var plan = CreatePlan(
                UpdateInstallKind.LinuxAppImage,
                appImage,
                staging,
                appImage + ".old-" + stamp,
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.sh"),
                appImage,
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.log"),
                "5DO will close, replace the AppImage, and restart.");
            WriteHelper(plan.HelperPath, UnixAppImageHelper);
            return plan;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Manual($"The AppImage could not be staged: {exception.Message}");
        }
    }

    private static UpdateInstallPlan PrepareLinuxTarGz(
        UpdatePackage package,
        string? targetPath,
        IAppLogger logger)
    {
        var target = NormalizeDirectory(targetPath ?? AppContext.BaseDirectory);
        if (!File.Exists(Path.Combine(target, "FiveDo"))
            || !File.Exists(Path.Combine(target, "FiveDo.Cli")))
        {
            return Manual("The running build is not a portable 5DO directory.");
        }

        var parent = Path.GetDirectoryName(target);
        if (string.IsNullOrWhiteSpace(parent) || !IsWritableDirectory(parent))
        {
            return Manual("The 5DO folder cannot be replaced. Move the portable build to a writable folder or install it manually.");
        }

        var stamp = Timestamp();
        var staging = target + ".update-" + stamp;
        var backup = target + ".old-" + stamp;
        try
        {
            ExtractTarGz(package.PackagePath, staging);
            if (!File.Exists(Path.Combine(staging, "FiveDo")))
            {
                throw new InvalidDataException("The update tarball does not contain FiveDo.");
            }

            CreateBackup(staging, target, backup);
            var plan = CreatePlan(
                UpdateInstallKind.LinuxTarGz,
                target,
                staging,
                backup,
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.sh"),
                Path.Combine(target, "FiveDo"),
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.log"),
                "5DO will close, update the application files, and restart.");
            WriteHelper(plan.HelperPath, UnixOverlayHelper);
            return plan;
        }
        catch
        {
            TryDeleteDirectory(staging, logger);
            TryDeleteDirectory(backup, logger);
            throw;
        }
    }

    private static UpdateInstallPlan PrepareMacOs(
        UpdatePackage package,
        string? targetPath,
        IAppLogger logger)
    {
        string candidate = targetPath ?? FindMacAppBundle();
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return Manual("The running build is not an installed 5DO.app bundle.");
        }

        string target;
        try
        {
            target = NormalizeDirectory(candidate);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return Manual("The running build is not an installed 5DO.app bundle.");
        }

        if (target.Length == 0
            || !Directory.Exists(Path.Combine(target, "Contents", "MacOS"))
            || !File.Exists(Path.Combine(target, "Contents", "MacOS", "FiveDo")))
        {
            return Manual("The running build is not an installed 5DO.app bundle.");
        }

        var parent = Path.GetDirectoryName(target);
        if (string.IsNullOrWhiteSpace(parent) || !IsWritableDirectory(parent))
        {
            return Manual("The Applications folder is not writable. Update 5DO.app manually.");
        }

        var stamp = Timestamp();
        var staging = target + ".update-" + stamp;
        var backup = target + ".old-" + stamp;
        var mount = Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"mount-{stamp}");
        try
        {
            Directory.CreateDirectory(mount);
            AttachDmg(package.PackagePath, mount);
            try
            {
                var source = Directory.EnumerateDirectories(mount, "*.app", SearchOption.TopDirectoryOnly)
                    .FirstOrDefault()
                    ?? throw new InvalidDataException("The update DMG does not contain a 5DO.app bundle.");
                CopyDirectory(source, staging);
                if (!File.Exists(Path.Combine(staging, "Contents", "MacOS", "FiveDo")))
                {
                    throw new InvalidDataException("The update DMG does not contain a valid 5DO executable.");
                }
            }
            finally
            {
                DetachDmg(mount, logger);
            }

            CreateBackup(staging, target, backup);
            var plan = CreatePlan(
                UpdateInstallKind.MacOsDmg,
                target,
                staging,
                backup,
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.sh"),
                Path.Combine(target, "Contents", "MacOS", "FiveDo"),
                Path.Combine(Path.GetDirectoryName(package.PackagePath)!, $"update-{stamp}.log"),
                "5DO will close, update the application bundle, and restart.");
            WriteHelper(plan.HelperPath, UnixOverlayHelper);
            return plan;
        }
        catch
        {
            TryDeleteDirectory(staging, logger);
            TryDeleteDirectory(backup, logger);
            TryDeleteDirectory(mount, logger);
            throw;
        }
    }

    private static UpdateInstallPlan CreatePlan(
        UpdateInstallKind kind,
        string target,
        string staging,
        string backup,
        string helper,
        string restart,
        string log,
        string message)
    {
        return new UpdateInstallPlan(
            kind,
            target,
            staging,
            backup,
            helper,
            restart,
            log,
            message);
    }

    private static UpdateInstallPlan Manual(string reason)
    {
        return new UpdateInstallPlan(
            UpdateInstallKind.Manual,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            reason);
    }

    private static void WriteHelper(string path, string script)
    {
        File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private static string FindMacAppBundle()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (string.Equals(directory.Extension, ".app", StringComparison.OrdinalIgnoreCase))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return string.Empty;
    }

    private static void AttachDmg(string dmg, string mount)
    {
        using Process process = Process.Start(new ProcessStartInfo("hdiutil")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            ArgumentList =
            {
                "attach",
                "-nobrowse",
                "-readonly",
                "-mountpoint",
                mount,
                dmg,
            },
        }) ?? throw new InvalidOperationException("hdiutil could not be started.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException("The update DMG could not be mounted.");
        }
    }

    private static void DetachDmg(string mount, IAppLogger logger)
    {
        try
        {
            using Process process = Process.Start(new ProcessStartInfo("hdiutil")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "detach", mount },
            })!;
            process.WaitForExit();
        }
        catch (Exception exception) when (exception is InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            logger.Debug("The update DMG could not be detached.", exception);
        }
    }

    private static void ExtractTarGz(string archive, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        using var file = File.OpenRead(archive);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        while (reader.GetNextEntry() is { } entry)
        {
            var name = entry.Name.Replace('\\', '/');
            if (name.Length == 0)
            {
                continue;
            }

            var segments = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (name.StartsWith('/') || segments.Any(static segment => string.Equals(segment, "..", StringComparison.Ordinal)))
            {
                throw new InvalidDataException(
                    $"The update tarball contains an unsafe path '{entry.Name}'.");
            }

            var path = Path.GetFullPath(Path.Combine(destination, name));
            if (!path.StartsWith(root, StringComparison.Ordinal)
                && !string.Equals(path, Path.GetFullPath(destination), StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    $"The update tarball contains an unsafe path '{entry.Name}'.");
            }

            if (entry.EntryType is TarEntryType.ExtendedAttributes
                or TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(path);
                continue;
            }

            if (entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                entry.ExtractToFile(path, overwrite: true);
                if (!OperatingSystem.IsWindows() && entry.Mode != UnixFileMode.None)
                {
                    File.SetUnixFileMode(path, entry.Mode);
                }

                continue;
            }

            throw new InvalidDataException(
                $"The update tarball contains unsupported entry '{entry.Name}' ({entry.EntryType}).");
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(target, File.GetUnixFileMode(file));
            }
        }
    }

    private static void CreateBackup(string staging, string target, string backup)
    {
        if (Directory.Exists(backup))
        {
            Directory.Delete(backup, recursive: true);
        }

        Directory.CreateDirectory(backup);
        foreach (var file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(staging, file);
            var existing = Path.Combine(target, relative);
            if (!File.Exists(existing))
            {
                continue;
            }

            var destination = Path.Combine(backup, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(existing, destination, overwrite: true);
        }
    }

    private static bool HashMatches(string path, string expected)
    {
        using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        return string.Equals(actual, expected, StringComparison.Ordinal);
    }

    private static bool IsWritableDirectory(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, ".5do-write-test-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ArgumentException)
        {
            return false;
        }
    }

    private static string NormalizeDirectory(string path)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private static string Timestamp()
    {
        return DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
    }

    private static void TryDeleteDirectory(string path, IAppLogger logger)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.Debug("The update staging directory could not be removed.", exception);
        }
    }
}
