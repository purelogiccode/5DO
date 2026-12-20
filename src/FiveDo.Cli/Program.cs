using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Cdrom;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Cpu;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Diagnostics.Statistics;
using FiveDo.Host;
using FiveDo.Host.Debugging;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Madam;
using FiveDo.Platform;
using FiveDo.Scripting;
using FiveDo.Storage;
using FiveDo.Tas;
using FiveDo.Video;

namespace FiveDo.Cli;

internal static class Program
{
    public static int Main(string[] args)
    {
        if (Array.Exists(args, arg => string.Equals(arg, "--portable", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.SetEnvironmentVariable("FIVEDO_PORTABLE", "1");
            args = Array.FindAll(args, arg => !string.Equals(arg, "--portable", StringComparison.OrdinalIgnoreCase));
        }
        if (TryTakeOption(args, "--config-profile", out var configProfile, out var configArgs))
        {
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", configProfile);
            args = configArgs;
        }

        if (TryTakeOption(args, "--locale", out var locale, out var localeArgs))
        {
            if (!Localizer.TryUse(locale))
            {
                Console.Error.WriteLine(Localizer.Format("cli.unknown_locale", locale, Localizer.Locale));
            }

            args = localeArgs;
        }
        else
        {
            _ = Localizer.TryUse(null);
        }

        var skipUpdateCheck = HasFlag(args, "--no-update-check");
        if (skipUpdateCheck)
        {
            args = Array.FindAll(args, arg => !string.Equals(arg, "--no-update-check", StringComparison.OrdinalIgnoreCase));
        }

        AppSettings privacySettings;
        try
        {
            privacySettings = AppSettingsStore.Load();
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException)
        {
            privacySettings = new AppSettings();
        }

        try
        {
            AppLogging.Initialize(new LoggingOptions
            {
                ApplicationMode = "CLI",
                // The CLI owns its stdout/stderr contract (JSON and concise errors);
                // diagnostics go to the rolling file and the bug-report sink.
                WriteToConsole = false,
                WriteToFile = true,
                EnableBugReports = privacySettings.EnableBugReports,
            });
        }
        catch (Exception exception)
        {
            // Logging must never prevent the CLI from running.
            Console.Error.WriteLine($"Logging initialization failed: {exception.Message}");
        }

        try
        {
            if (HasFlag(args, "--list-locales"))
            {
                foreach (LocalizationCatalog catalog in Localizer.Available)
                {
                    Console.WriteLine($"{catalog.Locale}\t{catalog.DisplayName}");
                }

                return 0;
            }

            if (args.Length == 0)
            {
                PrintUsage();
                return 0;
            }

            CheckForUpdatesAtStartup(args, skipUpdateCheck);

            var json = HasFlag(args, "--json");
            var logger = Serilog.Log.ForContext("SourceContext", "FiveDo.Cli.Program");
            logger.Information("CLI command {Command} starting.", args[0]);
            if (privacySettings.EnableLaunchStatistics && !IsDiagnosticCommand(args[0]))
            {
                ApplicationStatsClient.TrackLaunch();
            }
            try
            {
                return args[0] switch
                {
                    "--version" or "-v" => Version(),
                    "--help" or "-h" or "help" => Help(),
                    "run" => Run(args),
                    "trace" => TraceCommand(args),
                    "info" => Info(args),
                    "gamedb" => GameDbCommand(args),
                    "disc" => DiscCommand(args),
                    "patch" => PatchCommand(args),
                    "library" => LibraryCommand(args),
                    "covers" => CoverCommand(args),
                    "metadata" => MetadataCommand(args),
                    "settings" => SettingsCommand(args),
                    "fs" => FsCommand(args),
                    "bios" => Bios(args),
                    "cheat" => CheatCommand(args),
                    "memory" => MemoryCommand(args),
                    "nvram" => NvramCommand(args),
                    "movie" => MovieCommand(args),
                    "audio" => AudioCommand(args),
                    "diagnostics" => DiagnosticsCommand(args),
                    "doctor" => DoctorCommand.Run(args),
                    "state" => State(args),
                    "bench" => Bench(args),
                    "netplay" => NetplayCommand.Run(args),
                    "ipc" => IpcCommand.Run(args),
                    "selftest" => SelfTest(args),
                    "disasm" => Disassemble(args),
                    "update" => UpdateCommand(args),
                    "ffmpeg" => FfmpegCommand(args),
                    _ => Unknown(args[0], json),
                };
            }
            catch (Exception exception) when (exception is IOException
                or InvalidDataException
                or InvalidStateException
                or DiscImageException
                or DiscPatchException
                or RecordingCodecUnavailableException
                or UnauthorizedAccessException
                or JsonException
                or OverflowException
                or EmulationException
                or ArgumentException
                or FormatException
                or NotSupportedException
                or HttpRequestException
                or OperationCanceledException)
            {
                // Bad arguments, missing paths, and malformed input scripts are expected
                // user errors. Keep them in the log, but do not submit them as bug reports.
                logger.WithoutBugReport().Warning(exception, "CLI command {Command} failed.", args[0]);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(
                        new CliErrorResult(false, exception.Message),
                        CliJsonContext.Default.CliErrorResult));
                }
                else
                {
                    Console.Error.WriteLine($"error: {exception.Message}");
                }

                return 1;
            }
            catch (Exception exception) when (exception is TypeLoadException
                or MissingMethodException
                or MissingFieldException)
            {
                // Mixed or stale build outputs leave the 5DO assemblies out of sync. That
                // is a deployment/build problem rather than an emulator fault, so give
                // the user a clean-rebuild instruction and keep it out of bug reports.
                logger.WithoutBugReport().Error(
                    exception,
                    "CLI command {Command} could not load a required 5DO type.",
                    args[0]);
                const string guidance =
                    "The 5DO assemblies are inconsistent (usually stale build output). "
                    + "Delete bin/obj and rebuild, or re-extract the release bundle.";
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(
                        new CliErrorResult(false, guidance),
                        CliJsonContext.Default.CliErrorResult));
                }
                else
                {
                    Console.Error.WriteLine($"fatal: {guidance}");
                }

                return 1;
            }
            catch (Exception exception)
            {
                logger.Fatal(exception, "CLI command {Command} terminated unexpectedly.", args[0]);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(
                        new CliErrorResult(false, exception.Message),
                        CliJsonContext.Default.CliErrorResult));
                }
                else
                {
                    Console.Error.WriteLine($"fatal: {exception.Message}");
                }

                return 1;
            }
        }
        finally
        {
            ApplicationStatsClient.WaitForPending(TimeSpan.FromSeconds(2));
            AppLogging.Shutdown();
        }
    }

    private static bool IsDiagnosticCommand(string command)
    {
        return command is "--version" or "-v" or "--help" or "-h" or "help" or "bench" or "selftest" or "update" or "ffmpeg" or "gamedb" or "metadata" or "doctor" or "patch";
    }

    private sealed record BiosLoadResult(
        BiosImage? Image,
        string? PrimaryPath,
        string? SecondaryPath,
        BiosSelection? Selection,
        string Source);

    private static BiosLoadResult LoadBios(
        string? biosPath,
        string? bios2Path,
        string? biosAutoFolder,
        GameRecord? game,
        string? discPath,
        bool allowUnsignedDiscs)
    {
        if (biosAutoFolder is not null)
        {
            BiosLibrary library = BiosLibrary.Scan(biosAutoFolder);
            BiosSelection selection = library.SelectForGame(
                game,
                new BiosSelectionOptions(
                    DiscName: discPath,
                    AllowUnsignedDiscs: allowUnsignedDiscs));
            if (!selection.HasBios)
            {
                throw new ArgumentException(
                    $"No usable BIOS found in '{biosAutoFolder}'. {selection.Reason}",
                    nameof(biosAutoFolder));
            }

            var secondary = string.IsNullOrWhiteSpace(bios2Path) ? selection.Secondary?.Path : bios2Path;
            BiosImage image = BiosImage.Load(selection.Primary!.Path, secondary, allowUnsignedDiscs);
            return new BiosLoadResult(image, selection.Primary.Path, secondary, selection, "auto");
        }

        if (biosPath is not null)
        {
            BiosImage image = BiosImage.Load(biosPath, bios2Path, allowUnsignedDiscs);
            return new BiosLoadResult(image, biosPath, bios2Path, null, "configured");
        }

        return new BiosLoadResult(null, null, null, null, "none");
    }

    private static int Version()
    {
        Console.WriteLine($"{FiveDoVersion.ProductName} {FiveDoVersion.Version} ({FiveDoVersion.NamespacePrefix})");
        Console.WriteLine("License: FreeDO modified GNU LGPL (see LICENSE)");
        return 0;
    }

    /// <summary>
    /// Checks GitHub for a newer release on interactive command startup and offers to
    /// open the download page. Failures are logged at Debug and never block the command.
    /// </summary>
    private static void CheckForUpdatesAtStartup(string[] args, bool skipUpdateCheck)
    {
        if (skipUpdateCheck
            || args.Length == 0
            || HasFlag(args, "--json")
            || string.Equals(args[0], "update", StringComparison.OrdinalIgnoreCase)
            || IsDiagnosticCommand(args[0])
            || !UpdateChecker.IsEnabled
            || Console.IsInputRedirected
            || Console.IsOutputRedirected
            || Console.IsErrorRedirected)
        {
            return;
        }

        UpdateCheckResult result;
        try
        {
            result = UpdateChecker.CheckAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            Serilog.Log.Debug(exception, "Startup update check failed.");
            return;
        }

        if (result.Info is not { UpdateAvailable: true } info)
        {
            return;
        }

        Console.Error.WriteLine();
        Console.Error.WriteLine($"Update: {info.Summary}");
        Console.Error.WriteLine($"        {info.DownloadUrl}");
        Console.Error.Write("Open the download page now? [y/N] ");
        var answer = Console.ReadLine();
        if (answer is not null
            && (string.Equals(answer.Trim(), "y", StringComparison.OrdinalIgnoreCase)
                || string.Equals(answer.Trim(), "yes", StringComparison.OrdinalIgnoreCase)))
        {
            if (!UpdateLauncher.TryOpen(info.DownloadUrl))
            {
                Console.Error.WriteLine("Could not open a browser; open the URL above manually.");
            }
        }

        Console.Error.WriteLine();
    }

    private static int UpdateCommand(string[] args)
    {
        var json = HasFlag(args, "--json");
        var force = HasFlag(args, "--force");
        var yes = HasFlag(args, "--yes");
        var action = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "check";
        if (action is not ("check" or "download" or "install"))
        {
            throw new ArgumentException(
                "The update action must be check, download, or install.",
                nameof(args));
        }

        if (string.Equals(action, "install", StringComparison.Ordinal) && yes)
        {
            if (InstanceLock.IsBypassed)
            {
                return WritePackageFailure(
                    json,
                    "Automatic updates cannot run with FIVEDO_ALLOW_MULTIPLE=1. "
                    + "Unset it, close 5DO, and retry.");
            }

            if (!InstanceLock.TryAcquire(
                    PortablePaths.DataDirectory,
                    out InstanceLock? updateLock,
                    out var conflict))
            {
                return WritePackageFailure(
                    json,
                    "Close the running 5DO desktop before applying an update. "
                    + (conflict ?? "Another 5DO instance is using this data directory."));
            }

            using (updateLock)
            {
                return RunUpdateCore(json, force, yes, action);
            }
        }

        return RunUpdateCore(json, force, yes, action);
    }

    private static int RunUpdateCore(bool json, bool force, bool yes, string action)
    {
        UpdateCheckResult result = UpdateChecker.CheckAsync(force).GetAwaiter().GetResult();
        if (result.Info is not { } info)
        {
            return string.Equals(action, "check", StringComparison.Ordinal)
                ? WriteCheckFailure(json, result.Error ?? "The update check failed.", result.FromCache)
                : WritePackageFailure(json, result.Error ?? "The update check failed.");
        }

        if (string.Equals(action, "check", StringComparison.Ordinal))
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliUpdateResult(
                        true,
                        null,
                        info.CurrentVersion,
                        info.LatestVersion,
                        info.UpdateAvailable,
                        info.ReleaseName,
                        info.ReleasePageUrl,
                        info.DownloadUrl,
                        info.PublishedAtUtc,
                        result.FromCache,
                        info.AssetName,
                        info.ChecksumsUrl,
                        info.CanAutoUpdate),
                    CliJsonContext.Default.CliUpdateResult));
                return 0;
            }

            Console.WriteLine(info.Summary);
            Console.WriteLine($"Latest release: {info.ReleaseName}");
            Console.WriteLine($"Release page:   {info.ReleasePageUrl}");
            if (info.UpdateAvailable)
            {
                Console.WriteLine($"Download:       {info.DownloadUrl}");
                Console.WriteLine("Use 'update --force' to bypass the local cache.");
                if (info.CanAutoUpdate)
                {
                    Console.WriteLine("Run 'update download' to fetch and verify the bundle, then 'update install --yes'.");
                }
            }

            return 0;
        }

        if (!info.UpdateAvailable)
        {
            return WritePackageFailure(json, info.Summary);
        }

        if (!info.CanAutoUpdate)
        {
            return WritePackageFailure(
                json,
                "This release does not publish a verifiable bundle for this platform. "
                + $"Download it from {info.ReleasePageUrl}.");
        }

        Console.Error.WriteLine($"Downloading {info.AssetName}...");
        UpdatePackage package = UpdateDownloader
            .DownloadAsync(info, progress: null, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        Console.Error.WriteLine("SHA-256 verified.");

        if (string.Equals(action, "download", StringComparison.Ordinal))
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliUpdatePackageResult(
                        true,
                        null,
                        package.Version,
                        package.AssetName,
                        package.PackagePath,
                        package.Sha256,
                        null,
                        null,
                        false,
                        package.ReleasePageUrl),
                    CliJsonContext.Default.CliUpdatePackageResult));
            }
            else
            {
                Console.WriteLine($"Downloaded 5DO {package.Version} to {package.PackagePath}");
                Console.WriteLine($"SHA-256: {package.Sha256}");
                Console.WriteLine("Run 'update install --yes' to stage and restart automatically.");
            }

            return 0;
        }

        UpdateInstallPlan plan = UpdateInstaller.Prepare(package);
        if (!plan.CanInstall)
        {
            return WritePackageFailure(json, $"{plan.Message} Download it from {info.ReleasePageUrl}.");
        }

        var scheduled = false;
        if (yes)
        {
            scheduled = UpdateInstaller.Launch(plan);
            if (!scheduled)
            {
                return WritePackageFailure(json, "The update helper could not be started.");
            }
        }

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdatePackageResult(
                    true,
                    null,
                    package.Version,
                    package.AssetName,
                    package.PackagePath,
                    package.Sha256,
                    plan.Kind.ToString(),
                    plan.TargetPath,
                    scheduled,
                    package.ReleasePageUrl),
                CliJsonContext.Default.CliUpdatePackageResult));
        }
        else
        {
            Console.WriteLine($"Staged 5DO {package.Version} for {plan.TargetPath} ({plan.Kind}).");
            Console.WriteLine(plan.Message);
            if (scheduled)
            {
                Console.WriteLine("The update helper is running. 5DO will close and restart.");
            }
            else
            {
                Console.WriteLine("Run 'update install --yes' to close 5DO and apply it.");
            }
        }

        return 0;
    }

    private static int WriteCheckFailure(bool json, string message, bool fromCache)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdateResult(
                    false,
                    message,
                    FiveDoVersion.Version,
                    null,
                    false,
                    null,
                    null,
                    null,
                    null,
                    fromCache),
                CliJsonContext.Default.CliUpdateResult));
        }
        else
        {
            Console.Error.WriteLine($"error: {message}");
        }

        return 1;
    }

    private static int WritePackageFailure(bool json, string message)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliUpdatePackageResult(
                    false,
                    message,
                    FiveDoVersion.Version,
                    string.Empty,
                    null,
                    null,
                    null,
                    null,
                    false,
                    null),
                CliJsonContext.Default.CliUpdatePackageResult));
        }
        else
        {
            Console.Error.WriteLine($"error: {message}");
        }

        return 1;
    }

    private static int Help()
    {
        PrintUsage();
        return 0;
    }

    private static int FfmpegCommand(string[] args)
    {
        var json = HasFlag(args, "--json");
        var force = HasFlag(args, "--force");
        string action = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal)
            ? args[1].ToLowerInvariant()
            : "status";
        FfmpegDownloadSource? source = FfmpegProvisioner.CurrentSource;
        if (string.Equals(action, "status", StringComparison.Ordinal))
        {
            string? path = FfmpegProvisioner.FindInstalled();
            bool ok = path is not null && FfmpegProvisioner.VerifyExecutable(path, expectedVersion: null);
            var result = new CliFfmpegResult(
                ok,
                path,
                path is null ? null : FfmpegProvisioner.GetVersion(path),
                source?.Platform,
                source?.Url,
                source?.Sha256,
                path is null ? null : new FileInfo(path).Length,
                ok ? null : "FFmpeg is not installed or is not usable.");
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliFfmpegResult));
            }
            else if (ok)
            {
                Console.WriteLine($"FFmpeg is ready: {path}");
            }
            else
            {
                Console.Error.WriteLine("FFmpeg is not installed. Run '5do ffmpeg install'.");
            }

            return ok ? 0 : 1;
        }

        if (!string.Equals(action, "install", StringComparison.Ordinal))
        {
            throw new ArgumentException("ffmpeg expects 'status' or 'install'.", nameof(args));
        }

        try
        {
            IProgress<FfmpegInstallProgress>? progress = json
                ? null
                : new Progress<FfmpegInstallProgress>(value =>
                {
                    if (value.TotalBytes > 0)
                    {
                        Console.Error.Write(
                            $"\r{value.Stage}: {value.Percent:F0}% ({value.BytesReceived / (1024.0 * 1024.0):F1} MiB)");
                    }
                    else
                    {
                        Console.Error.Write($"\r{value.Stage}");
                    }
                });
            FfmpegInstallResult installed = FfmpegProvisioner
                .InstallAsync(progress, force, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFfmpegResult(
                        true,
                        installed.Path,
                        installed.Version,
                        source?.Platform,
                        installed.SourceUrl,
                        installed.Sha256,
                        installed.Bytes,
                        null),
                    CliJsonContext.Default.CliFfmpegResult));
            }
            else
            {
                Console.Error.WriteLine();
                Console.WriteLine($"FFmpeg {installed.Version} installed: {installed.Path}");
            }

            return 0;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFfmpegResult(
                        false,
                        null,
                        null,
                        source?.Platform,
                        source?.Url,
                        source?.Sha256,
                        null,
                        exception.Message),
                    CliJsonContext.Default.CliFfmpegResult));
            }
            else
            {
                Console.Error.WriteLine($"error: FFmpeg installation failed: {exception.Message}");
            }

            return 1;
        }
    }

    private static int Unknown(string command, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliErrorResult(false, $"Unknown command: {command}"),
                CliJsonContext.Default.CliErrorResult));
        }
        else
        {
            Console.Error.WriteLine(Localizer.Format("cli.unknown_command", command));
        }

        return 2;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToDisposedClosure",
        Justification = "Trace writers are disposed after the run loop, when no observer can fire.")]
    private static int Run(string[] args)
    {
        ParsedOptions options = Parse(args);
        var json = options.Json;
        var framesSpecified = options.Get("--frames") is not null;
        var frames = options.GetInt("--frames", 600);
        int? gdbPort = ParseGdbPort(options.Get("--gdb"));
        var movieRecordPath = options.Get("--movie-record");
        var moviePlayPath = options.Get("--movie-play");
        var movieVerify = HasFlag(args, "--movie-verify");
        var movieIncludeState = !HasFlag(args, "--movie-no-state");
        Movie? movie = null;
        var movieFrameSpan = 0;
        if (moviePlayPath is not null)
        {
            movie = MovieFile.Load(moviePlayPath);
            movieFrameSpan = movie.Header.EmulatedFrames ?? movie.FrameCount;
            if (!framesSpecified)
            {
                frames = movieFrameSpan;
            }
            else if (frames > movieFrameSpan)
            {
                throw new ArgumentException(
                    $"--frames {frames} exceeds the movie length of {movieFrameSpan}.",
                    nameof(args));
            }
        }

        if (movieRecordPath is not null && moviePlayPath is not null)
        {
            throw new ArgumentException(
                "--movie-record and --movie-play cannot be combined.",
                nameof(args));
        }

        if (movieVerify && movie is null)
        {
            throw new ArgumentException("--movie-verify requires --movie-play.", nameof(args));
        }

        if (movieVerify && frames != movieFrameSpan)
        {
            throw new ArgumentException(
                "Movie verification must play every frame; do not truncate with --frames.",
                nameof(args));
        }

        if (movie is not null && options.Get("--input-script") is not null)
        {
            throw new ArgumentException(
                "--movie-play and --input-script cannot be combined.",
                nameof(args));
        }

        if (movie is not null && options.Get("--input-lua") is not null)
        {
            throw new ArgumentException(
                "--movie-play and --input-lua cannot be combined.",
                nameof(args));
        }

        if (movie is not null && options.Get("--autopilot") is not null)
        {
            throw new ArgumentException(
                "--movie-play and --autopilot cannot be combined.",
                nameof(args));
        }
        var biosPath = options.Get("--bios");
        var bios2Path = options.Get("--bios2");
        var biosAutoFolder = options.Get("--bios-auto");
        var allowUnsignedDiscs = HasFlag(args, "--allow-unsigned-discs");
        var stateIn = options.Get("--state-in");
        var stateOut = options.Get("--state-out");
        var frameOut = options.Get("--frame-out");
        var hardwareDump = options.Get("--hardware-dump");
        var cdTrace = options.Get("--cd-trace");
        var cdTranscriptPath = options.Get("--cd-transcript");
        var cdCommandsPath = options.Get("--cd-commands");
        var cdRegisterTrace = options.Get("--cd-register-trace");
        var recordGifPath = options.Get("--record-gif");
        var recordGifFps = options.GetInt(
            "--record-gif-fps",
            options.GetInt("--record-fps", AppSettings.DefaultGifFrameRate));
        if (recordGifFps is < 1 or > 60)
        {
            throw new ArgumentException("--record-fps and --record-gif-fps must be between 1 and 60.", nameof(args));
        }
        var recordMp4Path = options.Get("--record-mp4");
        if (recordMp4Path is not null && Mp4Recorder.FindFfmpeg() is null)
        {
            throw new ArgumentException(
                "FFmpeg was not found. Run '5do ffmpeg install', install it from Configuration > Install FFmpeg, place ffmpeg beside 5DO, or set FIVEDO_FFMPEG to its executable path.",
                nameof(args));
        }

        var recordQuality = ParseVideoRecordingQuality(options.Get("--record-quality"));
        var recordBackend = ParseVideoRecordingBackend(options.Get("--record-backend"));
        var recordCodec = ParseVideoRecordingCodec(options.Get("--record-codec"));
        var recordBitrate = options.GetInt(
            "--record-bitrate",
            VideoRecordingSettings.MinBitrateKbps);
        if (recordBitrate is < VideoRecordingSettings.MinBitrateKbps
            or > VideoRecordingSettings.MaxBitrateKbps)
        {
            throw new ArgumentException(
                $"--record-bitrate must be between {VideoRecordingSettings.MinBitrateKbps} and {VideoRecordingSettings.MaxBitrateKbps} kb/s.",
                nameof(args));
        }

        var recordResolution = ParseVideoRecordingResolution(options.Get("--record-resolution"));
        var recordMp4Fps = options.GetInt(
            "--record-mp4-fps",
            VideoRecordingSettings.SourceFrameRate);
        if (recordMp4Fps is < VideoRecordingSettings.SourceFrameRate
            or > VideoRecordingSettings.MaxFrameRate)
        {
            throw new ArgumentException(
                $"--record-mp4-fps must be between {VideoRecordingSettings.SourceFrameRate} (source) and {VideoRecordingSettings.MaxFrameRate}.",
                nameof(args));
        }

        var recordingSettings = new VideoRecordingSettings
        {
            Quality = recordQuality,
            Backend = recordBackend,
            Codec = recordCodec,
            BitrateKbps = recordBitrate,
            Resolution = recordResolution,
            FrameRate = recordMp4Fps,
        };
        var clioTrace = options.Get("--clio-trace");
        var fiqTrace = options.Get("--fiq-trace");
        var kprintPath = options.Get("--kprint");
        var kprintPcPath = options.Get("--kprint-pc");
        var watchLowMem = options.Get("--watch-lowmem");
        var watchFromFrame = options.GetInt("--watch-from-frame", 0);
        var watchStart = options.GetUInt32("--watch-start", 0) ?? 0;
        var watchEnd = options.GetUInt32("--watch-end", 0x100) ?? 0x100;
        var dumpRamPath = options.Get("--dump-ram");
        var dumpRamOffset = options.GetUInt32("--dump-ram-offset", 0) ?? 0;
        var dumpRamLength = options.GetInt("--dump-ram-length", 0x1000);
        var dumpDspPrefix = options.Get("--dump-dsp");
        var inputScriptPath = options.Get("--input-script");
        var inputLuaPath = options.Get("--input-lua");
        var inputScriptBase = options.Get("--script-base");
        var inputDevices = ParseInputDevices(options.Get("--input-device"));
        PbusFormat? pbusFormat = ParsePbusFormat(options.Get("--pbus-format"));
        var autopilotMode = options.Get("--autopilot");
        var progressEvery = options.GetInt("--progress", 0);
        var celTrace = options.Get("--cel-trace");
        var celProfile = HasFlag(args, "--cel-profile");
        var clioTimerTrace = options.Get("--clio-timer-trace");
        var clioReadTrace = options.Get("--clio-read-trace");
        var clioTimerStats = HasFlag(args, "--clio-timer-stats");
        var pbusTrace = options.Get("--pbus-trace");
        var nvramPathOption = options.Get("--nvram");
        var nvramModeOption = options.Get("--nvram-mode");
        var nvramVersionOption = options.Get("--nvram-version");
        var nvramDirectoryOption = options.Get("--nvram-dir");
        var captureDir = options.Get("--capture-dir");
        var captureEvery = options.GetInt("--capture-every", 0);
        var checkpointFrames = ParseCheckpoints(options.Get("--checkpoints"));
        var captureFrames = ParseCheckpoints(options.Get("--capture-frames"));
        var stateHashEnabled = HasFlag(args, "--state-hash");
        var audioHashEnabled = HasFlag(args, "--audio-hash") || checkpointFrames.Length > 0;
        var cycleClasses = HasFlag(args, "--cycle-classes");
        var pokeSpec = options.Get("--poke");
        var cheatPath = options.Get("--cheat");
        var cheatCode = options.Get("--cheat-code");
        var cheatsDirectory = options.Get("--cheats-dir");
        var cheatAuto = HasFlag(args, "--cheat-auto");
        var realtime = HasFlag(args, "--realtime");
        if (gdbPort is not null)
        {
            if (!framesSpecified && moviePlayPath is null)
            {
                frames = int.MaxValue;
            }

            // Interactive debugging follows the emulated field cadence instead of
            // burning through the default frame count before the client can inspect it.
            realtime = true;
        }

        var patchDirectory = GamePatchStore.ResolveDirectory(options.Get("--patch-dir"));
        var adHocPatches = GetOptionValues(args, "--patch");
        var gamePatchesDisabled = HasFlag(args, "--no-game-patches");
        var patchSetHash = string.Empty;
        var discPath = options.Positional;
        var playlistOption = options.Get("--playlist");
        if (playlistOption is not null && discPath is not null)
        {
            throw new ArgumentException("Use either a positional disc or --playlist, not both.", nameof(args));
        }

        if (playlistOption is not null)
        {
            discPath = DiscPlaylist.Load(playlistOption).Current.Path;
        }
        else if (discPath is not null && IsPlaylistPath(discPath))
        {
            discPath = DiscPlaylist.Load(discPath).Current.Path;
        }

        if (movie is not null && discPath is null && !string.IsNullOrEmpty(movie.Header.DiscHash))
        {
            if (string.IsNullOrEmpty(movie.Header.DiscFile))
            {
                throw new ArgumentException(
                    "This movie was recorded with a disc. Pass --disc <path> to play or verify it.",
                    nameof(args));
            }

            var movieDirectory = Path.GetDirectoryName(Path.GetFullPath(moviePlayPath!));
            var candidates = new List<string>(2);
            if (!string.IsNullOrEmpty(movieDirectory))
            {
                candidates.Add(Path.Combine(movieDirectory, movie.Header.DiscFile));
            }

            candidates.Add(Path.Combine(Environment.CurrentDirectory, movie.Header.DiscFile));
            var resolved = candidates.FirstOrDefault(File.Exists);
            if (resolved is null)
            {
                throw new ArgumentException(
                    $"This movie was recorded with '{movie.Header.DiscFile}'. Pass --disc <path> to play or verify it.",
                    nameof(args));
            }

            discPath = resolved;
        }

        var swapAtFrame = options.GetInt("--swap-at", -1);
        var swapDiscPath = options.Get("--swap-disc");
        if (swapDiscPath is not null && swapAtFrame < 0)
        {
            throw new ArgumentException("--swap-disc requires --swap-at.", nameof(args));
        }

        if (swapDiscPath is null && swapAtFrame >= 0)
        {
            throw new ArgumentException("--swap-at requires --swap-disc.", nameof(args));
        }

        var odeRoot = options.Get("--ode-root");
        if (odeRoot is not null)
        {
            if (!Directory.Exists(odeRoot))
            {
                throw new ArgumentException("--ode-root must name an existing directory.", nameof(args));
            }

            odeRoot = Path.GetFullPath(odeRoot);
        }

        if (biosPath is not null && biosAutoFolder is not null)
        {
            throw new ArgumentException("Use either --bios or --bios-auto, not both.", nameof(args));
        }

        if (bios2Path is not null && biosPath is null && biosAutoFolder is null)
        {
            throw new ArgumentException("--bios2 requires --bios or --bios-auto.", nameof(args));
        }

        if (movie is not null
            && biosPath is null
            && biosAutoFolder is null
            && !string.IsNullOrEmpty(movie.Header.BiosMd5))
        {
            BiosProfile? match = BiosDiscovery.DiscoverDefault(recursive: true).Primaries
                .FirstOrDefault(profile => string.Equals(
                    profile.Md5,
                    movie.Header.BiosMd5,
                    StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new ArgumentException(
                    $"This movie was recorded with BIOS '{movie.Header.BiosName ?? movie.Header.BiosMd5}'. "
                    + "Pass --bios <path> or place that image in a default BIOS folder to play or verify it.",
                    nameof(args));
            }

            biosPath = match.Path;
        }

        if (biosPath is null && biosAutoFolder is null && stateIn is null && movie?.State is null)
        {
            throw new ArgumentException(
                "run needs --bios <path> or --bios-auto <folder> unless --state-in or an embedded movie state supplies the ROM state.",
                nameof(args));
        }

        if (cheatPath is not null && cheatAuto)
        {
            throw new ArgumentException("Use either --cheat or --cheat-auto, not both.", nameof(args));
        }

        if (cheatsDirectory is not null && !cheatAuto)
        {
            throw new ArgumentException("--cheats-dir requires --cheat-auto.", nameof(args));
        }

        IDiscSource? disc = null;
        string? gameId = null;
        GameRecord? gameRecord = null;
        if (discPath is not null)
        {
            if (!options.Json)
            {
                Console.Error.WriteLine($"Opening disc {discPath}...");
            }

            disc = DiscImageFactory.Open(discPath, prefetch: HasFlag(args, "--prefetch"));
            gameId = GameId.Compute(disc);
            gameRecord = GameDatabase.Default.FindByChecksum(gameId);
            if (options.Get("--input-device") is null && !string.IsNullOrWhiteSpace(gameRecord?.InputDevices))
            {
                inputDevices = ParseInputDevices(gameRecord.InputDevices);
            }

            GamePatchApplyResult? patches = ApplyGamePatchesForRun(
                disc,
                gameId,
                patchDirectory,
                gamePatchesDisabled,
                adHocPatches);
            if (patches is not null)
            {
                disc = patches.Disc;
                patchSetHash = patches.PatchSetHash;
                if (!options.Json)
                {
                    Console.Error.WriteLine(
                        $"game patches: applied {patches.Applied.Count}, set {patchSetHash}");
                }
            }
        }

        var discHash = disc is null ? string.Empty : gameId ?? string.Empty;
        if (movie is not null
            && !string.IsNullOrEmpty(movie.Header.DiscHash)
            && !string.IsNullOrEmpty(discHash)
            && !string.Equals(movie.Header.DiscHash, discHash, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine(
                $"warning: movie was recorded with disc {movie.Header.DiscHash}, current disc is {discHash}.");
        }

        if (movie is not null
            && !string.Equals(
                movie.Header.PatchSetHash ?? string.Empty,
                patchSetHash,
                StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine(
                $"warning: movie patch set {DescribePatchSet(movie.Header.PatchSetHash)} differs "
                + $"from the active patch set {DescribePatchSet(patchSetHash)}.");
        }

        NvramSelection nvramSelection = ResolveNvramSelection(
            nvramPathOption,
            nvramModeOption,
            nvramVersionOption,
            nvramDirectoryOption,
            gameId);

        BiosLoadResult biosLoad = LoadBios(biosPath, bios2Path, biosAutoFolder, gameRecord, discPath, allowUnsignedDiscs);

        GameProfile? gameProfile = LoadGameProfile(options.Get("--game-profile"));
        FixMode fixMode = ResolveFixMode(options, args, gameId, gameProfile?.FixMode);
        EmulatorTuning profileTuning = EmulationProfiles.Apply(
            ParseEmulationProfile(options.Get("--profile")));
        profileTuning = ApplyGameProfile(profileTuning, gameProfile);
        VideoRegion fallbackRegion = biosLoad.Selection?.Primary?.VideoStandard == BiosVideoStandard.Pal
            ? VideoRegion.Pal1
            : profileTuning.Region;
        var trueHighResolution =
            HasFlag(args, "--true-2x") || profileTuning.TrueHighResolution;
        if (trueHighResolution && !TrueHighResolutionCompatibility.IsValidated(gameId))
        {
            Console.Error.WriteLine(
                "warning: true 2x is not validated for this title; "
                + "use native if the game reads back VRAM or mixes 2D layers.");
        }

        EmulatorTuning tuning = new()
        {
            HighResolution = HasFlag(args, "--high-res")
                || profileTuning.HighResolution
                || trueHighResolution,
            TrueHighResolution = trueHighResolution,
            Region = ParseRegion(options.Get("--region"), fallbackRegion),
            ArmTiming = ParseArmTiming(options.Get("--arm-timing"), profileTuning.ArmTiming),
            ClioTimers = ParseClioTimers(options.Get("--clio-timers"), profileTuning.ClioTimers),
            CelTiming = ParseCelTiming(options.Get("--cel-timing"), profileTuning.CelTiming),
            CdromTiming = ParseCdromTiming(options.Get("--cd-timing"), profileTuning.CdromTiming),
            CdSpeed = ParseCdSpeed(options.Get("--cd-speed"), profileTuning.CdSpeed),
            MemoryConfiguration = ParseMemoryConfiguration(
                options.Get("--memory"),
                profileTuning.MemoryConfiguration),
            ArmClock = ParseCpuClock(options.Get("--cpu-clock"), profileTuning.ArmClock),
            OperaDipir = HasFlag(args, "--opera-dipir") || profileTuning.OperaDipir,
            OperaSoftReset = HasFlag(args, "--opera-soft-reset") || profileTuning.OperaSoftReset,
            SwiHle = HasFlag(args, "--swi-hle") || profileTuning.SwiHle,
            RandomSeed = ParseRandomSeed(options.Get("--random-seed"), profileTuning.RandomSeed),
            FixMode = fixMode,
            CpuBackend = ParseCpuBackend(options.Get("--cpu-backend"), profileTuning.CpuBackend),
        };
        var machine = GameSessionBootstrapper.CreateMachine(
            tuning,
            new GameSessionOptions(
                Deinterlace: ParseDeinterlace(
                    options.Get("--deinterlace"),
                    gameProfile?.Deinterlace ?? DeinterlaceMode.Bob)));
        if (biosLoad.Image is not null)
        {
            machine.LoadBios(biosLoad.Image.Bios1.Span, biosLoad.Image.Bios2.Span);
        }

        machine.Cpu.CycleClassTelemetryEnabled = cycleClasses;
        machine.Cpu.SwiCommentTelemetryEnabled = HasFlag(args, "--swi-comments");
        machine.Clio.TimerTelemetryEnabled = clioTimerStats;
        machine.Madam.ProfileCel = celProfile;

        using AudioOutput audio = CreateAudio(options, audioHashEnabled, HasFlag(args, "--audio-swap"));
        if (odeRoot is not null)
        {
            machine.Cdrom.OdeRoot = odeRoot;
        }

        if (disc is not null)
        {
            machine.InsertDisc(disc);
        }

        machine.Reset();
        machine.AudioSink = audio.Sink;

        if (stateIn is null)
        {
            NvramImage nvram = nvramSelection.Path is not null
                ? LoadNvramImage(nvramSelection.Path, nvramSelection.Fallbacks)
                : NvramImage.CreateFresh();
            machine.LoadNvram(nvram.Data.Span);
        }

        ScriptedPbusSource? scriptedInput = null;
        IReadOnlyList<InputScriptEntry>? scriptEntries = null;
        if (inputScriptPath is not null && inputLuaPath is not null)
        {
            throw new ArgumentException("--input-script and --input-lua cannot be combined.", nameof(args));
        }

        if (inputScriptPath is not null)
        {
            scriptEntries = InputScript.Load(inputScriptPath);
            scriptedInput = new ScriptedPbusSource(scriptEntries);
            machine.PbusSource = scriptedInput;
        }
        else if (inputLuaPath is not null)
        {
            scriptEntries = LuaInputScript.Load(inputLuaPath);
            scriptedInput = new ScriptedPbusSource(scriptEntries);
            machine.PbusSource = scriptedInput;
        }

        if (inputScriptBase is not null
            && !string.Equals(inputScriptBase, "absolute", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(inputScriptBase, "state", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Unknown script base '{inputScriptBase}'. Supported: absolute, state.", nameof(args));
        }

        if (inputScriptBase is not null && inputScriptPath is null && inputLuaPath is null)
        {
            throw new ArgumentException("--script-base requires --input-script or --input-lua.", nameof(args));
        }

        if (string.Equals(inputScriptBase, "state", StringComparison.OrdinalIgnoreCase)
            && stateIn is null)
        {
            throw new ArgumentException("--script-base state requires --state-in.", nameof(args));
        }

        RoadRashAutopilot? roadAutopilot = null;
        PbusSource? autopilotInput = null;
        if (autopilotMode is not null)
        {
            if (!string.Equals(autopilotMode, "road", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Unknown autopilot '{autopilotMode}'. Supported: road.", nameof(args));
            }

            if (scriptedInput is not null)
            {
                throw new ArgumentException("--autopilot and --input-script cannot be combined.", nameof(args));
            }

            roadAutopilot = new RoadRashAutopilot
            {
                EnableMenuAdvance = true,
                IsLoadActive = () => machine.Cdrom.LastReadFrame >= 0
                    && machine.FramesExecuted - machine.Cdrom.LastReadFrame < 30,
            };
            autopilotInput = new PbusSource();
            machine.PbusSource = autopilotInput;
        }

        // Headless runs must still report a connected player-1 pad. Some titles
        // (for example Olympic Summer Games) reject the boot when PBUS is empty.
        machine.PbusSource ??= new PbusSource();
        ApplyInputDevices(
            machine.PbusSource,
            inputDevices,
            ParseActiveDevices(options.Get("--active-devices")));
        ApplyPbusFormat(machine.PbusSource, pbusFormat);

        StreamWriter? fiqTraceWriter = null;
        if (fiqTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(fiqTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            fiqTraceWriter = new StreamWriter(fiqTrace);
            machine.FiqRequested += request =>
                fiqTraceWriter.WriteLine(
                    FormatFiqRequest(machine.FramesExecuted, machine.Cpu.ProgramCounter, request));
            machine.FiqEntered += entry =>
                fiqTraceWriter.WriteLine(FormatFiqEntry(machine.FramesExecuted, entry));
        }

        StreamWriter? clioTraceWriter = null;
        if (clioTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(clioTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            clioTraceWriter = new StreamWriter(clioTrace);
            machine.Clio.TraceWriter = clioTraceWriter;
            machine.Clio.FrameProvider = () => machine.FramesExecuted;
        }

        StreamWriter? cdTraceWriter = null;
        if (cdTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(cdTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            cdTraceWriter = new StreamWriter(cdTrace);
            machine.Cdrom.TraceWriter = cdTraceWriter;
        }

        StreamWriter? cdRegisterTraceWriter = null;
        if (cdRegisterTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(cdRegisterTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            cdRegisterTraceWriter = new StreamWriter(cdRegisterTrace) { AutoFlush = true };
            machine.Cdrom.RegisterTraceWriter = cdRegisterTraceWriter;
        }

        CdromCommandTranscript? cdTranscript = null;
        StreamWriter? cdTranscriptWriter = null;
        if (cdTranscriptPath is not null || cdCommandsPath is not null || checkpointFrames.Length > 0)
        {
            if (cdTranscriptPath is not null)
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(cdTranscriptPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                cdTranscriptWriter = new StreamWriter(cdTranscriptPath) { AutoFlush = true };
            }

            cdTranscript = new CdromCommandTranscript();
            cdTranscript.Attach(machine.Cdrom);
        }

        StreamWriter? celTraceWriter = null;
        if (celTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(celTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            celTraceWriter = new StreamWriter(celTrace) { AutoFlush = true };
            machine.Madam.CelTraceWriter = celTraceWriter;
        }

        StreamWriter? clioTimerTraceWriter = null;
        if (clioTimerTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(clioTimerTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            clioTimerTraceWriter = new StreamWriter(clioTimerTrace) { AutoFlush = true };
            machine.Clio.TimerTraceWriter = clioTimerTraceWriter;
            machine.Clio.FrameProvider = () => machine.FramesExecuted;
        }

        StreamWriter? clioReadTraceWriter = null;
        if (clioReadTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(clioReadTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            clioReadTraceWriter = new StreamWriter(clioReadTrace) { AutoFlush = true };
            machine.Clio.ReadTraceWriter = clioReadTraceWriter;
            machine.Clio.FrameProvider = () => machine.FramesExecuted;
        }

        StreamWriter? pbusTraceWriter = null;
        if (pbusTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(pbusTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            pbusTraceWriter = new StreamWriter(pbusTrace) { AutoFlush = true };
        }

        StreamWriter? kprintWriter = null;
        StreamWriter? kprintPcWriter = null;
        if (kprintPath is not null || kprintPcPath is not null)
        {
            if (kprintPath is not null)
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(kprintPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                kprintWriter = new StreamWriter(kprintPath);
            }

            if (kprintPcPath is not null)
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(kprintPcPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                kprintPcWriter = new StreamWriter(kprintPcPath);
            }

            machine.Madam.KPrint = value =>
            {
                var character = (char)(value & 0xff);
                if (kprintPcWriter is not null)
                {
                    var sp = machine.Cpu.ReadRegister(13);
                    var stack = string.Empty;
                    for (var i = 0; i < 8; i++)
                    {
                        stack += $"{machine.Memory.Ram.Read32(sp + (uint)(i * 4)):x8} ";
                    }

                    kprintPcWriter.WriteLine(
                        $"{machine.Cpu.ProgramCounter:x8} {value & 0xff:x2} "
                        + $"lr={machine.Cpu.ReadRegister(14):x8} sp={sp:x8} {stack}");
                }
                if (kprintWriter is null)
                {
                    return;
                }

                if (character is '\r' or '\n')
                {
                    kprintWriter.WriteLine();
                }
                else if (character >= ' ')
                {
                    kprintWriter.Write(character);
                }
            };
        }

        StreamWriter? watchWriter = null;
        if (watchLowMem is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(watchLowMem));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            watchWriter = new StreamWriter(watchLowMem);
            machine.Memory.RamWriteObserver = (address, value, size) =>
            {
                if (address < watchStart || address >= watchEnd || machine.FramesExecuted < watchFromFrame)
                {
                    return;
                }

                var sp = machine.Cpu.ReadRegister(13);
                var stack = new StringBuilder();
                for (var i = 0; i < 6; i++)
                {
                    stack.Append($"{machine.Memory.Ram.Read32(sp + (uint)(i * 4)):x8} ");
                }

                watchWriter.WriteLine(
                    $"f={machine.FramesExecuted} pc={machine.Cpu.ProgramCounter:x8} "
                    + $"addr={address:x8} value={value:x8} size={size} "
                    + $"r0={machine.Cpu.ReadRegister(0):x8} r1={machine.Cpu.ReadRegister(1):x8} "
                    + $"r2={machine.Cpu.ReadRegister(2):x8} r3={machine.Cpu.ReadRegister(3):x8} "
                    + $"sp={sp:x8} lr={machine.Cpu.ReadRegister(14):x8} stack={stack}"
                    + $"caller={DescribeWriter()}");
            };
        }

        if (stateIn is not null)
        {
            machine.LoadStateFromFile(stateIn, gameId, patchSetHash);
            if (scriptEntries is not null
                && string.Equals(inputScriptBase, "state", StringComparison.OrdinalIgnoreCase))
            {
                IReadOnlyList<InputScriptEntry> offsetEntries = InputScript.Offset(scriptEntries, machine.FramesExecuted);
                scriptedInput = new ScriptedPbusSource(offsetEntries);
                machine.PbusSource = scriptedInput;
            }
        }
        else if (movie?.State is not null)
        {
            using var stateStream = new MemoryStream(movie.State);
            machine.LoadState(stateStream, gameId, patchSetHash);
        }

        if (ParseOptionalUnitInterval(options.Get("--cd-volume"), "--cd-volume") is { } cdVolume)
        {
            machine.CdAudioVolume = cdVolume;
        }

        if (HasFlag(args, "--mute-cd"))
        {
            machine.CdAudioMuted = true;
        }

        if (pokeSpec is not null)
        {
            var patched = MemoryPatch.Apply(machine, pokeSpec);
            Console.Error.WriteLine($"patched {patched} RAM byte(s)");
        }

        CheatSet? cheats = null;
        string? resolvedCheatPath = null;
        if (cheatAuto)
        {
            resolvedCheatPath = CheatStore.ResolvePath(
                CheatStore.ResolveDirectory(cheatsDirectory),
                gameId);
            if (File.Exists(resolvedCheatPath))
            {
                cheats = CheatSet.FromDocument(CheatStore.Load(resolvedCheatPath, gameId));
            }
        }
        else if (cheatPath is not null)
        {
            resolvedCheatPath = Path.GetFullPath(cheatPath);
            if (!File.Exists(resolvedCheatPath))
            {
                throw new FileNotFoundException("The cheat file was not found.", resolvedCheatPath);
            }

            cheats = CheatSet.FromDocument(CheatStore.Load(resolvedCheatPath, gameId));
        }

        if (cheatCode is not null)
        {
            cheats ??= new CheatSet();
            cheats.Add("Command line", string.Empty, cheatCode, enabled: true);
        }

        if (cheats is not null)
        {
            CheatEntry? invalid = cheats.Entries.FirstOrDefault(
                entry => entry.Enabled && entry.Error.Length > 0);
            if (invalid is not null)
            {
                throw new InvalidDataException(
                    $"Cheat '{invalid.Name}' is invalid: {invalid.Error}");
            }

            CheatSet activeCheats = cheats;
            machine.BeforeFrame = () => activeCheats.Apply(machine);
            activeCheats.Apply(machine);
            if (resolvedCheatPath is not null)
            {
                Console.Error.WriteLine(
                    $"loaded {activeCheats.ActiveCount} cheat(s) from {resolvedCheatPath}");
            }
        }

        MoviePbusSource? moviePlayback = null;
        MovieRecorder? movieRecorder = null;
        byte[]? movieState = null;
        var movieStartFrame = machine.FramesExecuted;
        if (movie is not null)
        {
            moviePlayback = new MoviePbusSource(movie);
            machine.PbusSource = moviePlayback;
        }
        else if (movieRecordPath is not null)
        {
            if (movieIncludeState)
            {
                using var stateStream = new MemoryStream();
                machine.SaveState(stateStream, discHash, patchSetHash: patchSetHash);
                movieState = stateStream.ToArray();
            }

            movieRecorder = new MovieRecorder();
            machine.PbusSource = new MovieRecordingPbusSource(
                machine.PbusSource ?? new PbusSource(),
                movieRecorder);
        }

        GifRecorder? gifRecorder = null;
        FileStream? gifStream = null;
        if (recordGifPath is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(recordGifPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            gifStream = new FileStream(recordGifPath, FileMode.Create, FileAccess.Write);
            gifRecorder = new GifRecorder(
                gifStream,
                machine.FramesPerSecond,
                recordGifFps,
                options.GetInt("--record-frames", 0));
        }

        Mp4Recorder? mp4Recorder = null;
        if (recordMp4Path is not null)
        {
            mp4Recorder = Mp4Recorder.Start(
                recordMp4Path,
                machine.FramesPerSecond,
                machine.RegionProfile.FieldRateNumerator,
                machine.RegionProfile.FieldRateDenominator,
                options.GetInt("--record-frames", 0),
                recordingSettings);
            if (mp4Recorder.FallbackReason is { } fallbackReason)
            {
                Console.Error.WriteLine($"mp4: {fallbackReason} Using FFmpeg.");
            }

            machine.AudioSink = machine.AudioSink is null
                ? mp4Recorder.AudioSink
                : new TeeAudioSink(machine.AudioSink, mp4Recorder.AudioSink);
        }

        AudioFramePacer? realtimePacer = realtime ? new AudioFramePacer() : null;
        var realtimeClock = realtime ? Stopwatch.StartNew() : null;
        var realtimeNext = realtimeClock?.ElapsedTicks ?? 0.0;
        if (realtimePacer is not null)
        {
            RealtimeTimer.Begin();
        }

        var runClock = Stopwatch.StartNew();
        var checkpointResults = new List<CliCheckpointResult>(checkpointFrames.Length);
        var checkpointIndex = 0;
        var captureFrameIndex = 0;
        ArmGdbStub? gdbStub = null;
        try
        {
            if (gdbPort is not null)
            {
                gdbStub = new ArmGdbStub(machine);
                gdbStub.Start(gdbPort.Value);
                Console.Error.WriteLine(
                    $"GDB stub listening on {gdbStub.Endpoint}; waiting for gdb-multiarch...");
                _ = gdbStub.WaitForClient();
                Console.Error.WriteLine(
                    $"GDB client connected; ARM60 at 0x{machine.Cpu.ProgramCounter:x8}.");
            }

            if (scriptedInput is null
                && roadAutopilot is null
                && progressEvery <= 0
                && pbusTraceWriter is null
                && captureDir is null
                && checkpointFrames.Length == 0
                && captureFrames.Length == 0
                && !realtime
                && swapDiscPath is null
                && odeRoot is null
                && gifRecorder is null
                && mp4Recorder is null
                && gdbStub is null)
            {
                machine.RunFrames(frames);
            }
            else
            {
                if (captureDir is not null && (captureEvery > 0 || captureFrames.Length > 0))
                {
                    Directory.CreateDirectory(captureDir);
                }

                for (var i = 0; i < frames; i++)
                {
                    if (swapAtFrame >= 0 && machine.FramesExecuted >= swapAtFrame)
                    {
                        IDiscSource swapDisc = DiscImageFactory.Open(
                            swapDiscPath!,
                            prefetch: HasFlag(args, "--prefetch"));
                        machine.InsertDisc(swapDisc);
                        disc?.Dispose();
                        disc = swapDisc;
                        discHash = GameId.Compute(swapDisc);
                        Console.Error.WriteLine(
                            $"swapped disc at frame {machine.FramesExecuted}: {swapDiscPath}");
                        swapAtFrame = -1;
                    }

                    scriptedInput?.AdvanceTo(machine.FramesExecuted);
                    machine.RunFrame(false, gdbStub?.InstructionHook);
                    if (odeRoot is not null
                        && machine.Cdrom.TryConsumeOdeRestartRequest(out string odeLaunchPath))
                    {
                        long launchFrame = machine.FramesExecuted;
                        IDiscSource launched = DiscImageFactory.Open(
                            odeLaunchPath,
                            prefetch: HasFlag(args, "--prefetch"));
                        machine.InsertDisc(launched);
                        machine.Memory.ClearRam();
                        machine.Reset();
                        disc?.Dispose();
                        disc = launched;
                        gameId = GameId.Compute(launched);
                        discHash = gameId;
                        Console.Error.WriteLine(
                            $"ODE launched disc at frame {launchFrame}: {odeLaunchPath}");
                    }

                    gifRecorder?.OnFrame(machine.Frame);
                    mp4Recorder?.OnFrame(machine.Frame);
                    if (realtimePacer is not null && realtimeClock is not null)
                    {
                        realtimePacer.FrameCompleted(machine.AudioSamplesProduced);
                        realtimeNext += realtimePacer.FramePeriodTicks;
                        var spinTicks = Stopwatch.Frequency / 1000.0;
                        var remaining = realtimeNext - realtimeClock.ElapsedTicks;
                        if (remaining > spinTicks * 2)
                        {
                            var sleepMs = (int)((remaining - spinTicks) * 1000.0 / Stopwatch.Frequency);
                            if (sleepMs > 0)
                            {
                                Thread.Sleep(sleepMs);
                            }
                        }

                        while (realtimeClock.ElapsedTicks < realtimeNext)
                        {
                            Thread.SpinWait(64);
                        }

                        if (realtimeClock.ElapsedTicks - realtimeNext > Stopwatch.Frequency / 10.0)
                        {
                            realtimeNext = realtimeClock.ElapsedTicks;
                        }
                    }

                    if (roadAutopilot is not null)
                    {
                        autopilotInput![0] = roadAutopilot.Update(machine.FieldFrame, machine.FramesExecuted);
                    }

                    if (progressEvery > 0 && machine.FramesExecuted % progressEvery == 0)
                    {
                        var autopilot = roadAutopilot is null
                            ? string.Empty
                            : $" lineX={roadAutopilot.LineX:F1} cov={roadAutopilot.RoadCoverage:F2}"
                            + $" steer={roadAutopilot.Steering}"
                            + $" obst={roadAutopilot.ObstacleSteer}"
                            + $" la={roadAutopilot.LookaheadLeft:F2}/{roadAutopilot.LookaheadCentre:F2}/{roadAutopilot.LookaheadRight:F2}"
                            + (roadAutopilot.UrbanPacing ? " PACE" : string.Empty)
                            + (roadAutopilot.DetectorUpset ? " UPSET" : string.Empty)
                            + (roadAutopilot.RecoveryActive ? " RECOVERY" : string.Empty)
                            + (roadAutopilot.CrashRestart ? " RESTART" : string.Empty)
                            + (roadAutopilot.MenuAdvance ? " MENU" : string.Empty);
                        Console.Error.WriteLine(
                            $"frame {machine.FramesExecuted} pc={machine.Cpu.ProgramCounter:x8} "
                            + $"dsp={machine.Dsp.ProgramCounter:x4} run={machine.Dsp.IsRunning} sema={machine.Dsp.SemaphoreStatus:x4}/{machine.Dsp.SemaphoreData:x4} "
                            + $"audio={machine.AudioSamplesProduced}"
                            + autopilot);
                    }

                    if (pbusTraceWriter is not null)
                    {
                        pbusTraceWriter.WriteLine(
                            $"f={machine.FramesExecuted} pbus={Convert.ToHexString(machine.Madam.PbusQueue)}");
                    }

                    if (captureDir is not null
                        && captureEvery > 0
                        && machine.FramesExecuted % captureEvery == 0)
                    {
                        WriteFrame(machine, Path.Combine(captureDir, $"f{machine.FramesExecuted:D6}.png"));
                    }

                    if (captureDir is not null && captureFrames.Length > 0)
                    {
                        while (captureFrameIndex < captureFrames.Length
                            && machine.FramesExecuted >= captureFrames[captureFrameIndex])
                        {
                            if (machine.FramesExecuted == captureFrames[captureFrameIndex])
                            {
                                WriteFrame(machine, Path.Combine(captureDir, $"f{machine.FramesExecuted:D6}.png"));
                            }

                            captureFrameIndex++;
                        }
                    }

                    while (checkpointIndex < checkpointFrames.Length
                        && machine.FramesExecuted >= checkpointFrames[checkpointIndex])
                    {
                        if (machine.FramesExecuted == checkpointFrames[checkpointIndex])
                        {
                            checkpointResults.Add(CaptureCheckpoint(machine, audio, stateHashEnabled, cdTranscript));
                        }

                        checkpointIndex++;
                    }
                }
            }
        }
        catch
        {
            // The run failed, but still flush the NVRAM image, close trace files, and
            // release the disc source instead of leaking them until process exit.
            try
            {
                gifRecorder?.Complete();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                Serilog.Log.Debug(exception, "The GIF recorder could not be finalized after a failed run.");
            }

            try
            {
                mp4Recorder?.Complete();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                Serilog.Log.Debug(exception, "The MP4 recorder could not be finalized after a failed run.");
            }

            gifStream?.Dispose();
            mp4Recorder?.Dispose();
            fiqTraceWriter?.Dispose();
            clioTraceWriter?.Dispose();
            cdTraceWriter?.Dispose();
            cdRegisterTraceWriter?.Dispose();
            cdTranscriptWriter?.Dispose();
            celTraceWriter?.Dispose();
            clioTimerTraceWriter?.Dispose();
            clioReadTraceWriter?.Dispose();
            pbusTraceWriter?.Dispose();
            kprintWriter?.Dispose();
            kprintPcWriter?.Dispose();
            watchWriter?.Dispose();
            try
            {
                SaveNvramIfRequested(machine, nvramSelection);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"warning: NVRAM could not be saved after the failed run: {exception.Message}");
            }

            disc?.Dispose();
            throw;
        }
        finally
        {
            gdbStub?.Dispose();
            runClock.Stop();
            if (realtimePacer is not null)
            {
                RealtimeTimer.End();
            }
        }

        double? completedGifFps = gifRecorder?.CaptureFramesPerSecond;
        gifRecorder?.Complete();
        gifStream?.Dispose();

        string? completedMp4Path = null;
        int? completedMp4Frames = null;
        string? completedMp4Encoder = null;
        double? completedMp4Fps = null;
        int? completedMp4Bitrate = null;
        int? completedMp4Width = null;
        int? completedMp4Height = null;
        string? completedMp4Resolution = null;
        string? completedMp4Backend = null;
        string? completedMp4FallbackReason = null;
        int? completedMp4DroppedFrames = null;
        int? completedMp4MaxQueueDepth = null;
        double? completedMp4AverageSubmitMs = null;
        double? completedMp4MaxSubmitMs = null;
        double? completedMp4AverageEncodeMs = null;
        double? completedMp4MaxEncodeMs = null;
        string? completedMp4Stats = null;
        string? mp4Error = null;
        if (mp4Recorder is not null)
        {
            completedMp4Encoder = mp4Recorder.Encoder;
            completedMp4Backend = mp4Recorder.Backend.ToString();
            completedMp4FallbackReason = mp4Recorder.FallbackReason;
            completedMp4Fps = mp4Recorder.EffectiveFramesPerSecond;
            completedMp4Bitrate = mp4Recorder.Settings.BitrateKbps;
            completedMp4Resolution = mp4Recorder.Settings.Resolution.ToString();
            try
            {
                mp4Recorder.Complete();
                completedMp4Path = Path.GetFullPath(recordMp4Path!);
                completedMp4Frames = mp4Recorder.CapturedFrames;
                completedMp4Width = mp4Recorder.Width;
                completedMp4Height = mp4Recorder.Height;
                VideoRecordingStats stats = mp4Recorder.Stats;
                completedMp4DroppedFrames = stats.DroppedFrames;
                completedMp4MaxQueueDepth = stats.MaxQueueDepth;
                completedMp4AverageSubmitMs = stats.AverageSubmitMilliseconds;
                completedMp4MaxSubmitMs = stats.MaxSubmitMilliseconds;
                completedMp4AverageEncodeMs = stats.AverageEncodeMilliseconds;
                completedMp4MaxEncodeMs = stats.MaxEncodeMilliseconds;
                completedMp4Stats = mp4Recorder.DescribeStats();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                mp4Error = exception.Message;
                Console.Error.WriteLine($"mp4: {exception.Message}");
            }
            finally
            {
                mp4Recorder.Dispose();
            }
        }

        if (dumpRamPath is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(dumpRamPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var buffer = new byte[dumpRamLength];
            machine.Memory.CopyRam(dumpRamOffset, buffer);
            File.WriteAllBytes(dumpRamPath, buffer);
        }

        if (dumpDspPrefix is not null)
        {
            DumpDsp(machine, dumpDspPrefix);
        }

        fiqTraceWriter?.Dispose();
        clioTraceWriter?.Dispose();
        cdTraceWriter?.Dispose();
        cdRegisterTraceWriter?.Dispose();
        if (cdTranscriptWriter is not null)
        {
            cdTranscriptWriter.Write(cdTranscript?.ToText());
            cdTranscriptWriter.Dispose();
        }

        if (cdCommandsPath is not null && cdTranscript is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(cdCommandsPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var writer = new StreamWriter(cdCommandsPath);
            var cycles = cdTranscript.IssuedCycles;
            var programCounters = cdTranscript.IssuedProgramCounters;
            var instructions = cdTranscript.IssuedInstructions;
            for (var index = 0; index < cdTranscript.IssuedOpcodes.Count; index++)
            {
                var opcode = cdTranscript.IssuedOpcodes[index];
                var cycle = index < cycles.Count ? cycles[index] : 0;
                var pc = index < programCounters.Count ? programCounters[index] : 0;
                var executed = index < instructions.Count ? instructions[index] : 0;
                writer.WriteLine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{opcode:x2} {cycle} {pc:x8} {executed}"));
            }
        }
        celTraceWriter?.Dispose();
        clioTimerTraceWriter?.Dispose();
        clioReadTraceWriter?.Dispose();
        pbusTraceWriter?.Dispose();
        kprintWriter?.Dispose();
        kprintPcWriter?.Dispose();
        watchWriter?.Dispose();

        if (frameOut is not null)
        {
            WriteFrame(machine, frameOut);
        }

        if (hardwareDump is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(hardwareDump));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(
                hardwareDump,
                HardwareInspectorSnapshot.Capture(machine).ToJson(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            Console.Error.WriteLine($"hardware: wrote {hardwareDump}");
        }

        if (stateOut is not null)
        {
            machine.SaveStateToFile(stateOut, discHash, patchSetHash: patchSetHash);
        }

        MovieVerification? movieVerification = null;
        if (movieRecorder is not null && movieRecordPath is not null)
        {
            var movieHeader = new MovieHeader
            {
                GameName = gameRecord?.Name
                    ?? (discPath is null ? null : Path.GetFileNameWithoutExtension(discPath)),
                GameId = gameId,
                DiscHash = string.IsNullOrEmpty(discHash) ? null : discHash,
                DiscFile = discPath is null ? null : Path.GetFileName(discPath),
                PatchSetHash = string.IsNullOrEmpty(patchSetHash) ? null : patchSetHash,
                BiosMd5 = biosLoad.Image?.Md5,
                BiosName = biosLoad.Selection?.Primary?.Name
                    ?? (biosLoad.PrimaryPath is null
                        ? null
                        : Path.GetFileNameWithoutExtension(biosLoad.PrimaryPath)),
                StartFrame = movieStartFrame,
                FrameCount = movieRecorder.FrameCount,
                EmulatedFrames = (int)(machine.FramesExecuted - movieStartFrame),
                FinalFrameHash = FrameHash(machine),
                FinalProgramCounter = machine.Cpu.ProgramCounter,
                FinalStateHash = HashState(machine),
                HasState = movieState is not null,
                Options = BuildMovieOptions(machine),
            };
            MovieFile.Save(movieRecordPath, movieRecorder.Build(movieHeader, movieState));
            Console.Error.WriteLine(
                $"movie: wrote {movieRecorder.FrameCount} frame(s) to {movieRecordPath}");
        }

        if (moviePlayback is not null && movieVerify)
        {
            MovieHeader movieHeader = moviePlayback.Movie.Header;
            uint? finalStateHash = movieHeader.FinalStateHash is null ? null : HashState(machine);
            movieVerification = MovieVerifier.Verify(
                movieHeader,
                (int)(machine.FramesExecuted - movieStartFrame),
                FrameHash(machine),
                machine.Cpu.ProgramCounter,
                finalStateHash,
                patchSetHash);
            foreach (var difference in MovieVerifier.CompareOptions(movieHeader, BuildMovieOptions(machine)))
            {
                Console.Error.WriteLine($"movie option: {difference}");
            }

            Console.Error.WriteLine($"movie: {movieVerification.Summary}");
        }

        var result = new CliRunResult(
            Ok: true,
            Frames: machine.FramesExecuted,
            ElapsedSeconds: runClock.Elapsed.TotalSeconds,
            CyclesPerFrame: machine.LastFrameCycles,
            SourceWidth: machine.Frame.SourceWidth,
            SourceHeight: machine.Frame.SourceHeight,
            Region: machine.RegionProfile.Region.ToString(),
            FieldRate: machine.RegionProfile.FieldRate,
            VdlModulo: machine.Vdlp.Modulo,
            VdlMaxModulo: machine.Vdlp.MaxModulo,
            VdlWideLines: machine.Vdlp.WideLineCount,
            SportOperations: machine.Sport.Operations,
            SportHighResolutionMirrors: machine.Sport.HighResolutionMirrorOperations,
            HighResolutionVramReads: machine.Memory.HighResolutionVramReads,
            Pc: machine.Cpu.ProgramCounter,
            Instructions: machine.Cpu.InstructionsExecuted,
            FrameHash: FrameHash(machine),
            Samples: audio.SampleCount,
            DiscHash: discHash,
            GameId: gameId,
            Profile: EmulationProfiles.Detect(machine.Tuning).ToString(),
            ArmTiming: machine.Tuning.ArmTiming.ToString(),
            ClioTimers: machine.Tuning.ClioTimers.ToString(),
            CelTiming: machine.Tuning.CelTiming.ToString(),
            CelBusyCycles: machine.Madam.CelBusyCyclesRemaining,
            CdromTiming: machine.Tuning.CdromTiming.ToString(),
            CdSpeed: machine.Tuning.CdSpeed.ToString(),
            Memory: MemoryLayout.FormatCode(machine.Memory.Layout.Configuration),
            CpuClock: machine.Tuning.ArmClock,
            FixMode: (uint)machine.Compatibility.FixMode,
            OperaDipir: machine.Tuning.OperaDipir,
            OperaSoftReset: machine.Tuning.OperaSoftReset,
            SwiHle: machine.Tuning.SwiHle,
            SwiInstructions: machine.Cpu.SwiInstructions,
            SwiHleInstructions: machine.Cpu.SwiHleInstructions,
            LastSwiComment: machine.Cpu.LastSwiComment,
            CpuBackend: machine.Tuning.CpuBackend.ToString(),
            RandomSeed: machine.Tuning.RandomSeed,
            HighResolution: machine.Tuning.HighResolution,
            TrueHighResolution: machine.Tuning.TrueHighResolution,
            DspRunning: machine.Dsp.IsRunning,
            DspPc: machine.Dsp.ProgramCounter,
            DspSema: ((uint)machine.Dsp.SemaphoreStatus << 16) | machine.Dsp.SemaphoreData,
            DspSeed: machine.Dsp.Seed,
            CdStatus: machine.Cdrom.DriveStatus,
            CdPoll: machine.Cdrom.Poll,
            Autopilot: roadAutopilot is null ? null : "road",
            AutopilotLineX: roadAutopilot is null || double.IsNaN(roadAutopilot.LineX)
                ? null
                : roadAutopilot.LineX,
            AutopilotRoadCoverage: roadAutopilot is null || double.IsNaN(roadAutopilot.RoadCoverage)
                ? null
                : roadAutopilot.RoadCoverage,
            AutopilotSteering: roadAutopilot?.Steering,
            AutopilotObstacle: roadAutopilot?.ObstacleSteer,
            AutopilotRecovery: roadAutopilot?.RecoveryActive,
            AutopilotCrashRestart: roadAutopilot?.CrashRestart,
            AutopilotMenuAdvance: roadAutopilot?.MenuAdvance,
            AutopilotStaticFrames: roadAutopilot?.StaticFrames,
            AutopilotPacing: roadAutopilot?.UrbanPacing,
            AutopilotUpset: roadAutopilot?.DetectorUpset,
            AutopilotLookahead: roadAutopilot is null
                ? null
                :
                [
                    roadAutopilot.LookaheadLeft,
                    roadAutopilot.LookaheadCentre,
                    roadAutopilot.LookaheadRight,
                ],
            AudioDurationSeconds: audio.Statistics?.DurationSeconds,
            AudioPeak: audio.Statistics?.Peak,
            AudioRms: audio.Statistics?.Rms,
            AudioClippedFrames: audio.Statistics?.ClippedFrames,
            AudioSilentFrames: audio.Statistics?.SilentFrames,
            AudioDcOffsetLeft: audio.Statistics?.DcOffsetLeft,
            AudioDcOffsetRight: audio.Statistics?.DcOffsetRight,
            AudioDroppedSamples: audio.OpenAl?.SamplesDropped,
            AudioUnderrunBuffers: audio.OpenAl?.UnderrunBuffers,
            AudioQueuedBuffers: audio.OpenAl?.QueuedBuffers,
            AudioBufferedFrames: audio.OpenAl?.BufferedFrames,
            AudioLatencyMilliseconds: audio.OpenAl?.LatencyMilliseconds,
            BiosPath: biosLoad.PrimaryPath,
            Bios2Path: string.IsNullOrEmpty(biosLoad.SecondaryPath) ? null : biosLoad.SecondaryPath,
            BiosMd5: biosLoad.Image?.Md5,
            Bios2Md5: string.IsNullOrEmpty(biosLoad.Image?.Md5Bios2) ? null : biosLoad.Image.Md5Bios2,
            BiosName: biosLoad.Selection?.Primary?.Name
                ?? (biosLoad.PrimaryPath is null ? null : Path.GetFileNameWithoutExtension(biosLoad.PrimaryPath)),
            BiosRegion: biosLoad.Selection?.Primary?.RegionLabel,
            BiosSelection: biosLoad.Selection?.Reason,
            BiosSource: biosLoad.Source,
            NvramPath: nvramSelection.Path,
            NvramMode: nvramSelection.Mode,
            NvramVersion: nvramSelection.NvramVersion,
            AudioHash: audio.Hash,
            Checkpoints: checkpointResults,
            Warnings: machine.StateWarnings,
            Notes: machine.StateNotes,
            CheatCount: cheats?.ActiveCount ?? 0,
            CheatWrites: cheats?.Writes ?? 0,
            CheatPath: resolvedCheatPath,
            MoviePath: moviePlayPath ?? movieRecordPath,
            MovieFrames: moviePlayback?.Position ?? movieRecorder?.FrameCount,
            MovieVerification: movieVerification is null
                ? null
                : movieVerification.Ok ? "pass" : "fail",
            MovieFailures: movieVerification?.Failures,
            InputDevices: FormatInputDevices(inputDevices),
            GifPath: gifRecorder is null ? null : Path.GetFullPath(recordGifPath!),
            GifFrames: gifRecorder?.CapturedFrames,
            GifFrameRate: completedGifFps,
            Mp4Path: completedMp4Path,
            Mp4Frames: completedMp4Frames,
            Mp4Encoder: completedMp4Encoder,
            Mp4FrameRate: completedMp4Fps,
            Mp4BitrateKbps: completedMp4Bitrate,
            Mp4Width: completedMp4Width,
            Mp4Height: completedMp4Height,
            Mp4Resolution: completedMp4Resolution,
            Mp4Backend: completedMp4Backend,
            Mp4FallbackReason: completedMp4FallbackReason,
            Mp4DroppedFrames: completedMp4DroppedFrames,
            Mp4MaxQueueDepth: completedMp4MaxQueueDepth,
            Mp4AverageSubmitMs: completedMp4AverageSubmitMs,
            Mp4MaxSubmitMs: completedMp4MaxSubmitMs,
            Mp4AverageEncodeMs: completedMp4AverageEncodeMs,
            Mp4MaxEncodeMs: completedMp4MaxEncodeMs,
            Mp4Stats: completedMp4Stats,
            Deinterlace: machine.Deinterlace.ToString(),
            Interlaced: machine.IsWovenFrame,
            InterlaceDetected: machine.IsInterlacedFieldContent,
            Fiq: new CliFiqResult(
                machine.FiqLatency.Requests,
                machine.FiqLatency.Entries,
                machine.FiqLatency.MatchedEntries,
                machine.FiqLatency.UnmatchedEntries,
                machine.FiqLatency.CoalescedRequests,
                machine.FiqLatency.LastLatencyCycles,
                machine.FiqLatency.MaxLatencyCycles,
                machine.FiqLatency.AverageLatencyCycles),
            DspStats: new CliDspResult(
                machine.Dsp.InstructionsExecuted,
                machine.Dsp.LoopCalls,
                machine.Dsp.RunningLoops,
                machine.Dsp.SleepingLoops,
                machine.Dsp.MaxInstructionsPerLoop,
                machine.Dsp.AverageInstructionsPerLoop),
            CycleClasses: cycleClasses
                ? machine.Cpu.GetCycleClassUsage()
                    .Select(usage => new CliCycleClassResult(
                        usage.InstructionClass.ToString(),
                        usage.Instructions,
                        usage.Cycles,
                        usage.CyclesPerInstruction))
                    .ToArray()
                : null,
            TimerStats: clioTimerStats
                ? machine.Clio.GetTimerUsage()
                    .Select(usage => new CliTimerStatResult(
                        usage.Timer,
                        usage.Executions,
                        usage.Underflows,
                        usage.Reloads,
                        usage.Stops,
                        usage.Fiqs))
                    .ToArray()
                : null,
            SwiComments: machine.Cpu.SwiCommentTelemetryEnabled
                ? machine.Cpu.GetSwiCommentUsage()
                    .Select(static usage => new CliSwiCommentResult(usage.Comment, usage.Count))
                    .ToArray()
                : null,
            JitBlocksCompiled: machine.Cpu.JitBlocksCompiled,
            JitBlocksExecuted: machine.Cpu.JitBlocksExecuted,
            JitBlockCount: machine.Cpu.JitBlockCount,
            JitCompileFailed: machine.Cpu.JitCompileFailed,
            JitCompileSeconds: machine.Cpu.JitCompileTime.TotalSeconds,
            JitCompiledDataProcessing: machine.Cpu.JitCompiledDataProcessing,
            JitCompiledLoads: machine.Cpu.JitCompiledLoads,
            JitCompiledStores: machine.Cpu.JitCompiledStores,
            JitCompiledBranches: machine.Cpu.JitCompiledBranches,
            JitFallback: machine.Tuning.CpuBackend == CpuBackendKind.Jit
                && !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported,
            JitLastFailure: machine.Cpu.JitLastFailure,
            CelProfile: celProfile ? ToCliCelProfileResult(machine.Madam.GetCelProfile()) : null,
            BiosRsaPatched: biosLoad.Image?.RsaPatched ?? false,
            BiosRsaDisabled: biosLoad.Image?.RsaDisabled ?? false,
            PatchSetHash: string.IsNullOrEmpty(patchSetHash) ? null : patchSetHash);

        if (mp4Error is not null)
        {
            result = result with
            {
                Ok = false,
                Warnings = [.. result.Warnings, "mp4: " + mp4Error],
            };
        }

        SaveNvramIfRequested(machine, nvramSelection);

        disc?.Dispose();
        WriteRunResult(result, json);
        return mp4Error is not null || movieVerification is { Ok: false } ? 2 : 0;
    }

    private static int TraceCommand(string[] args)
    {
        ParsedOptions options = Parse(args);
        var biosPath = options.Get("--bios");
        var bios2Path = options.Get("--bios2");
        var biosAutoFolder = options.Get("--bios-auto");
        var allowUnsignedDiscs = HasFlag(args, "--allow-unsigned-discs");
        var stateIn = options.Get("--state-in");
        var discPath = options.Positional;
        var frames = options.GetInt("--frames", 0);
        var traceFrames = options.GetInt("--trace-frames", 1);
        var count = options.GetInt("--count", 0);
        var ringSize = options.GetInt("--ring", 4096);
        var stopPc = options.GetUInt32("--stop-pc", null);
        var stopKprint = options.Get("--stop-kprint");
        var stopCd = options.GetUInt32("--stop-cd", null);
        var stopInvalid = HasFlag(args, "--stop-invalid");
        var output = options.Get("--out");
        var dumpDspPrefix = options.Get("--dump-dsp");
        var dspTracePath = options.Get("--dsp-trace");
        var inputScriptPath = options.Get("--input-script");
        var inputDevices = ParseInputDevices(options.Get("--input-device"));
        PbusFormat? pbusFormat = ParsePbusFormat(options.Get("--pbus-format"));
        var nvramPathOption = options.Get("--nvram");
        var nvramModeOption = options.Get("--nvram-mode");
        var nvramVersionOption = options.Get("--nvram-version");
        var nvramDirectoryOption = options.Get("--nvram-dir");
        var dumpRamPath = options.Get("--dump-ram");
        var dumpRamOffset = options.GetUInt32("--dump-ram-offset", 0) ?? 0;
        var dumpRamLength = options.GetInt("--dump-ram-length", 0x1000);
        var pokeSpec = options.Get("--poke");

        if (biosPath is not null && biosAutoFolder is not null)
        {
            throw new ArgumentException("Use either --bios or --bios-auto, not both.", nameof(args));
        }

        if (bios2Path is not null && biosPath is null && biosAutoFolder is null)
        {
            throw new ArgumentException("--bios2 requires --bios or --bios-auto.", nameof(args));
        }

        if (biosPath is null && biosAutoFolder is null && stateIn is null)
        {
            throw new ArgumentException(
                "trace needs --bios <path> or --bios-auto <folder> unless --state-in supplies the ROM state.",
                nameof(args));
        }

        IDiscSource? disc = null;
        string? gameId = null;
        GameRecord? gameRecord = null;
        if (discPath is not null)
        {
            if (!options.Json)
            {
                Console.Error.WriteLine($"Opening disc {discPath}...");
            }

            disc = DiscImageFactory.Open(discPath, prefetch: HasFlag(args, "--prefetch"));
            gameId = GameId.Compute(disc);
            gameRecord = GameDatabase.Default.FindByChecksum(gameId);
            if (options.Get("--input-device") is null && !string.IsNullOrWhiteSpace(gameRecord?.InputDevices))
            {
                inputDevices = ParseInputDevices(gameRecord.InputDevices);
            }
        }

        NvramSelection nvramSelection = ResolveNvramSelection(
            nvramPathOption,
            nvramModeOption,
            nvramVersionOption,
            nvramDirectoryOption,
            gameId);

        BiosLoadResult biosLoad = LoadBios(biosPath, bios2Path, biosAutoFolder, gameRecord, discPath, allowUnsignedDiscs);

        GameProfile? gameProfile = LoadGameProfile(options.Get("--game-profile"));
        FixMode fixMode = ResolveFixMode(options, args, gameId, gameProfile?.FixMode);
        EmulatorTuning profileTuning = EmulationProfiles.Apply(
            ParseEmulationProfile(options.Get("--profile")));
        profileTuning = ApplyGameProfile(profileTuning, gameProfile);
        VideoRegion fallbackRegion = biosLoad.Selection?.Primary?.VideoStandard == BiosVideoStandard.Pal
            ? VideoRegion.Pal1
            : profileTuning.Region;
        var trueHighResolution =
            HasFlag(args, "--true-2x") || profileTuning.TrueHighResolution;
        if (trueHighResolution && !TrueHighResolutionCompatibility.IsValidated(gameId))
        {
            Console.Error.WriteLine(
                "warning: true 2x is not validated for this title; "
                + "use native if the game reads back VRAM or mixes 2D layers.");
        }

        EmulatorTuning tuning = new()
        {
            HighResolution = HasFlag(args, "--high-res")
                || profileTuning.HighResolution
                || trueHighResolution,
            TrueHighResolution = trueHighResolution,
            Region = ParseRegion(options.Get("--region"), fallbackRegion),
            ArmTiming = ParseArmTiming(options.Get("--arm-timing"), profileTuning.ArmTiming),
            ClioTimers = ParseClioTimers(options.Get("--clio-timers"), profileTuning.ClioTimers),
            CelTiming = ParseCelTiming(options.Get("--cel-timing"), profileTuning.CelTiming),
            CdromTiming = ParseCdromTiming(options.Get("--cd-timing"), profileTuning.CdromTiming),
            CdSpeed = ParseCdSpeed(options.Get("--cd-speed"), profileTuning.CdSpeed),
            MemoryConfiguration = ParseMemoryConfiguration(
                options.Get("--memory"),
                profileTuning.MemoryConfiguration),
            ArmClock = ParseCpuClock(options.Get("--cpu-clock"), profileTuning.ArmClock),
            OperaDipir = HasFlag(args, "--opera-dipir") || profileTuning.OperaDipir,
            OperaSoftReset = HasFlag(args, "--opera-soft-reset") || profileTuning.OperaSoftReset,
            SwiHle = HasFlag(args, "--swi-hle") || profileTuning.SwiHle,
            RandomSeed = ParseRandomSeed(options.Get("--random-seed"), profileTuning.RandomSeed),
            FixMode = fixMode,
            CpuBackend = ParseCpuBackend(options.Get("--cpu-backend"), profileTuning.CpuBackend),
        };
        var machine = GameSessionBootstrapper.CreateMachine(
            tuning,
            new GameSessionOptions(
                Deinterlace: ParseDeinterlace(
                    options.Get("--deinterlace"),
                    gameProfile?.Deinterlace ?? DeinterlaceMode.Bob)));
        if (biosLoad.Image is not null)
        {
            machine.LoadBios(biosLoad.Image.Bios1.Span, biosLoad.Image.Bios2.Span);
        }

        if (disc is not null)
        {
            machine.InsertDisc(disc);
        }

        machine.Reset();
        if (stateIn is not null)
        {
            machine.LoadStateFromFile(stateIn, gameId);
        }
        else
        {
            NvramImage nvram = nvramSelection.Path is not null
                ? LoadNvramImage(nvramSelection.Path, nvramSelection.Fallbacks)
                : NvramImage.CreateFresh();
            machine.LoadNvram(nvram.Data.Span);
        }

        if (pokeSpec is not null)
        {
            var patched = MemoryPatch.Apply(machine, pokeSpec);
            Console.Error.WriteLine($"patched {patched} RAM byte(s)");
        }

        ScriptedPbusSource? scriptedInput = null;
        if (inputScriptPath is not null)
        {
            scriptedInput = new ScriptedPbusSource(InputScript.Load(inputScriptPath));
            machine.PbusSource = scriptedInput;
        }

        // Match the run command: trace output should see the same player-1 pad.
        machine.PbusSource ??= new PbusSource();
        ApplyInputDevices(
            machine.PbusSource,
            inputDevices,
            ParseActiveDevices(options.Get("--active-devices")));
        ApplyPbusFormat(machine.PbusSource, pbusFormat);

        machine.RunFrames(frames);

        if (dspTracePath is not null)
        {
            machine.Dsp.ClearDspTrace();
            machine.Dsp.DspTraceEnabled = true;
        }

        TextWriter writer = Console.Out;
        StreamWriter? file = null;
        if (output is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            file = new StreamWriter(output);
            writer = file;
        }

        var ring = new Queue<(uint Pc, uint Cpsr, uint Instruction)>(Math.Max(ringSize, 1));
        var observed = 0;
        var stopped = false;

        if (stopCd is not null)
        {
            var command = (byte)(stopCd.Value & 0xff);
            // ReSharper disable once ParameterOnlyUsedForPreconditionCheck.Local
            machine.Cdrom.CommandObserver = value =>
            {
                if (value == command)
                {
                    throw new TraceStopException();
                }
            };
        }

        if (stopKprint is not null)
        {
            var text = new StringBuilder();
            machine.Madam.KPrint = value =>
            {
                var character = (char)(value & 0xff);
                if (character is '\r' or '\n')
                {
                    text.Clear();
                }
                else
                {
                    text.Append(character);
                }

                if (text.Length >= stopKprint.Length
                    && string.Equals(text.ToString(text.Length - stopKprint.Length, stopKprint.Length), stopKprint, StringComparison.Ordinal))
                {
                    throw new TraceStopException();
                }
            };
        }

        try
        {
            for (var frame = 0; frame < traceFrames; frame++)
            {
                scriptedInput?.AdvanceTo(machine.FramesExecuted);
                machine.RunFrame(false, Observe);
            }
        }
        catch (TraceStopException)
        {
            Serilog.Log.Debug("Trace stopped at the requested instruction or output limit.");
            stopped = true;
        }
        catch (TraceLimitReachedException)
        {
            Serilog.Log.Debug("Trace stopped after reaching the configured frame limit.");
            stopped = true;
        }
        finally
        {
            if (stopped)
            {
                writer.WriteLine($"# stopped at 0x{machine.Cpu.ProgramCounter:x8} after {observed} instructions");
            }

            var sp = machine.Cpu.ReadRegister(13);
            var stack = new StringBuilder();
            for (var i = 0; i < 16; i++)
            {
                stack.Append($"{machine.Memory.Ram.Read32(sp + (uint)(i * 4)):x8} ");
            }

            writer.WriteLine(
                $"# pc={machine.Cpu.ProgramCounter:x8} cpsr={machine.Cpu.Cpsr:x8} "
                + $"r0={machine.Cpu.ReadRegister(0):x8} r1={machine.Cpu.ReadRegister(1):x8} "
                + $"r2={machine.Cpu.ReadRegister(2):x8} r3={machine.Cpu.ReadRegister(3):x8} "
                + $"r4={machine.Cpu.ReadRegister(4):x8} r5={machine.Cpu.ReadRegister(5):x8} "
                + $"r6={machine.Cpu.ReadRegister(6):x8} r7={machine.Cpu.ReadRegister(7):x8} "
                + $"r8={machine.Cpu.ReadRegister(8):x8} r9={machine.Cpu.ReadRegister(9):x8} "
                + $"r10={machine.Cpu.ReadRegister(10):x8} r11={machine.Cpu.ReadRegister(11):x8} "
                + $"r12={machine.Cpu.ReadRegister(12):x8} "
                + $"sp={sp:x8} lr={machine.Cpu.ReadRegister(14):x8} "
                + $"cdStatus={machine.Cdrom.DriveStatus:x2} cdPoll={machine.Cdrom.Poll:x2} "
                + $"disc={(machine.Cdrom.Disc is null ? "no" : "yes")}");
            writer.WriteLine(
                $"# dsp running={machine.Dsp.IsRunning} pc={machine.Dsp.ProgramCounter:x4} "
                + $"sema={machine.Dsp.SemaphoreStatus:x4}/{machine.Dsp.SemaphoreData:x4} "
                + $"prld={machine.Dsp.PeriodReload} audcnt={machine.Dsp.AudioCounter} "
                + $"seed={machine.Dsp.Seed:x8}");
            writer.WriteLine($"# stack: {stack}");

            foreach ((uint Pc, uint Cpsr, uint Instruction) entry in ring)
            {
                writer.WriteLine(
                    $"{entry.Pc:x8} {entry.Cpsr:x8} {entry.Instruction:x8} "
                    + ArmDisassembler.Disassemble(entry.Instruction, entry.Pc));
            }

            if (dumpDspPrefix is not null)
            {
                DumpDsp(machine, dumpDspPrefix);
            }

            if (dspTracePath is not null)
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(dspTracePath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                using var dspWriter = new StreamWriter(dspTracePath);
                foreach (Dsp.Dsp.DspTraceEntry entry in machine.Dsp.DspTrace)
                {
                    dspWriter.WriteLine(
                        $"{entry.Pc:x4} {entry.Instruction:x4} "
                        + $"sema={entry.SemaphoreStatus:x4}/{entry.SemaphoreData:x4} next={entry.NextPc:x4}");
                }
            }

            if (dumpRamPath is not null)
            {
                var directory = Path.GetDirectoryName(Path.GetFullPath(dumpRamPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var buffer = new byte[dumpRamLength];
                machine.Memory.CopyRam(dumpRamOffset, buffer);
                File.WriteAllBytes(dumpRamPath, buffer);
            }

            SaveNvramIfRequested(machine, nvramSelection);

            file?.Dispose();
            disc?.Dispose();
        }

        return 0;

        void Observe(uint pc, uint cpsr, uint instruction)
        {
            if (count > 0 && observed >= count)
            {
                throw new TraceLimitReachedException();
            }

            ring.Enqueue((pc, cpsr, instruction));
            if (ring.Count > ringSize)
            {
                ring.Dequeue();
            }

            observed++;
            if (stopPc is not null && pc == stopPc)
            {
                throw new TraceStopException();
            }

            if (stopInvalid && pc >= 0x04000000)
            {
                throw new TraceStopException();
            }
        }
    }

    private sealed class TraceStopException : Exception
    {
        public TraceStopException()
        {
        }

        // ReSharper disable once UnusedMember.Local
        public TraceStopException(string message)
            : base(message)
        {
        }

        // ReSharper disable once UnusedMember.Local
        public TraceStopException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    private sealed class TraceLimitReachedException : Exception
    {
        public TraceLimitReachedException()
        {
        }

        // ReSharper disable once UnusedMember.Local
        public TraceLimitReachedException(string message)
            : base(message)
        {
        }

        // ReSharper disable once UnusedMember.Local
        public TraceLimitReachedException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    private static int Info(string[] args)
    {
        ParsedOptions options = Parse(args);
        var path = options.Positional ?? throw new ArgumentException("info needs a disc path.", nameof(args));
        using IDiscSource disc = DiscImageFactory.Open(path);
        bool audioCd = disc is ITrackedDiscSource { Tracks.Count: > 0 } tracked
                       && tracked.Tracks.All(static track => track.IsAudio);
        VolumeHeader? header = audioCd ? null : VolumeHeader.TryRead(disc);
        var gameId = GameId.Compute(disc);
        GameRecord? record = GameDatabase.Default.FindByChecksum(gameId);
        FixMode fixMode = GameCompatibility.ForGameId(gameId).FixMode;

        var result = new CliInfoResult(
            Ok: true,
            Path: path,
            SectorCount: disc.SectorCount,
            VolumeLabel: header?.Label ?? string.Empty,
            VolumeBlockCount: header?.BlockCount ?? 0,
            BlockSize: header?.BlockSize ?? 0,
            GameId: gameId,
            FixMode: (uint)fixMode,
            Known: record is not null,
            Name: record?.Name ?? string.Empty,
            Publisher: record?.Publisher ?? string.Empty,
            ReleaseYear: record?.ReleaseYear ?? string.Empty,
            Regions: record?.Regions ?? string.Empty,
            Revision: record?.Revision ?? string.Empty,
            DiscNumber: record?.DiscNumber,
            DiscTotal: record?.DiscTotal,
            Bios: record?.Bios ?? string.Empty,
            Bios2: record?.Bios2 ?? string.Empty,
            InputDevices: record?.InputDevices ?? string.Empty,
            Nvram: record?.Nvram ?? string.Empty,
            Cheats: record?.Cheats ?? string.Empty,
            AudioCd: audioCd,
            TrackCount: disc is ITrackedDiscSource trackedDisc ? trackedDisc.Tracks.Count : 0);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliInfoResult));
        }
        else
        {
            Console.WriteLine($"path:        {result.Path}");
            Console.WriteLine($"sectors:     {result.SectorCount}");
            Console.WriteLine($"label:       {result.VolumeLabel}");
            Console.WriteLine($"blocks:      {result.VolumeBlockCount} x {result.BlockSize}");
            if (result.AudioCd)
            {
                Console.WriteLine($"audio CD:    {result.TrackCount} track(s), no data track");
            }
            Console.WriteLine($"game id:     {result.GameId}");
            Console.WriteLine($"fix mode:    0x{result.FixMode:x8}");
            Console.WriteLine($"game:        {(result.Known ? $"{result.Name} ({result.ReleaseYear}, {result.Publisher}, {result.Regions})" : "unknown")}");
            if (result.Revision.Length > 0)
            {
                Console.WriteLine($"revision:    {result.Revision}");
            }

            if (result.DiscNumber is { } discNumber)
            {
                Console.WriteLine(result.DiscTotal is { } discTotal
                    ? $"disc:        {discNumber} of {discTotal}"
                    : $"disc:        {discNumber}");
            }

            if (result.Bios.Length > 0)
            {
                Console.WriteLine($"bios:        {result.Bios}");
            }

            if (result.Bios2.Length > 0)
            {
                Console.WriteLine($"bios2:       {result.Bios2}");
            }

            if (result.InputDevices.Length > 0)
            {
                Console.WriteLine($"inputs:      {result.InputDevices}");
            }

            if (result.Nvram.Length > 0)
            {
                Console.WriteLine($"nvram:       {result.Nvram}");
            }

            if (result.Cheats.Length > 0)
            {
                Console.WriteLine($"cheats:      {result.Cheats}");
            }
        }

        return 0;
    }

    private static int GameDbCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "gamedb needs the 'stats', 'scan', 'export', or 'merge' subcommand.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var subcommand = args[1].ToLowerInvariant();
        return subcommand switch
        {
            "stats" => GameDbStats(args, options),
            "scan" => GameDbScan(args, options),
            "export" => GameDbExport(options),
            "merge" or "import" => GameDbMerge(args, options, subcommand),
            _ => throw new ArgumentException($"Unknown gamedb subcommand '{args[1]}'.", nameof(args)),
        };
    }

    private static int GameDbStats(string[] args, ParsedOptions options)
    {
        var folder = options.Positional ?? options.Get("--folder");
        GameDatabase database = GameDatabase.Default;
        var result = new CliGameDbResult(
            Ok: true,
            Command: "stats",
            DatabaseRecords: database.Count,
            Path: folder ?? string.Empty);

        if (folder is not null)
        {
            bool recursive = !HasFlag(args, "--no-recursive");
            int maxParallelism = options.GetInt("--max-parallel", 0);
            IReadOnlyList<string> paths = GameDatabaseScanner.FindDiscs(folder, recursive);
            GameDatabaseScanResult scan = GameDatabaseScanner.Scan(paths, database, maxParallelism);
            int unique = scan.UniqueCount;
            int known = scan.KnownCount;
            result = result with
            {
                Found = paths.Count,
                FoundUnique = paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                Scanned = scan.DiscCount,
                ScannedUnique = scan.UniqueEntryPaths,
                Unique = unique,
                Known = known,
                Matched = scan.KnownImageCount,
                Missing = scan.MissingCount,
                Coverage = scan.DiscCount == 0 ? 0 : (double)scan.KnownImageCount / scan.DiscCount,
                Duplicates = scan.DuplicatePaths,
                Errors = scan.Failures,
            };
        }

        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbScan(string[] args, ParsedOptions options)
    {
        var folder = options.Positional ?? options.Get("--folder")
            ?? throw new ArgumentException("gamedb scan needs a folder.", nameof(args));
        var outPath = options.Get("--out") ?? "gamedb-scan.xml";
        int maxParallelism = options.GetInt("--max-parallel", 0);
        bool includeKnown = HasFlag(args, "--include-known");

        GameDatabase database = GameDatabase.Default;
        bool recursive = !HasFlag(args, "--no-recursive");
        IReadOnlyList<string> paths = GameDatabaseScanner.FindDiscs(folder, recursive);
        GameDatabaseScanResult scan = GameDatabaseScanner.Scan(paths, database, maxParallelism);
        List<GameRecord> records = scan.Entries
            .Where(entry => includeKnown || !entry.Known)
            .Select(entry => entry.Record)
            .ToList();
        GameDatabase output = GameDatabase.FromRecords(records);
        output.Save(outPath);

        var result = new CliGameDbResult(
            Ok: true,
            Command: "scan",
            Path: folder,
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: database.Count,
            Found: paths.Count,
            FoundUnique: paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Scanned: scan.DiscCount,
            Unique: scan.UniqueCount,
            Known: scan.KnownCount,
            Matched: scan.KnownImageCount,
            Missing: scan.MissingCount,
            Coverage: scan.DiscCount == 0 ? 0 : (double)scan.KnownImageCount / scan.DiscCount,
            Written: output.Count,
            Errors: scan.Failures);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbExport(ParsedOptions options)
    {
        var outPath = options.Get("--out") ?? "GameDatabase.xml";
        GameDatabase.Default.Save(outPath);
        var result = new CliGameDbResult(
            Ok: true,
            Command: "export",
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: GameDatabase.Default.Count,
            Written: GameDatabase.Default.Count);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static int GameDbMerge(string[] args, ParsedOptions options, string command)
    {
        var inPath = options.Positional ?? options.Get("--in")
            ?? throw new ArgumentException("gamedb merge needs an input XML file.", nameof(args));
        var outPath = options.Get("--out") ?? "GameDatabase.xml";
        bool overwrite = HasFlag(args, "--overwrite");

        GameDatabase fragment;
        using (FileStream stream = File.OpenRead(inPath))
        {
            fragment = GameDatabase.Load(stream);
        }

        GameDatabase database = GameDatabase.Default;
        int added = fragment.Records.Count(record => database.FindByChecksum(record.CheckSum) is null);
        int updated = fragment.Records.Count - added;
        GameDatabase merged = database.Merge(fragment.Records, overwrite);
        merged.Save(outPath);

        var result = new CliGameDbResult(
            Ok: true,
            Command: command,
            Path: Path.GetFullPath(inPath),
            OutPath: Path.GetFullPath(outPath),
            DatabaseRecords: database.Count,
            Added: added,
            Updated: updated,
            Written: merged.Count);
        WriteGameDbResult(result, options.Json);
        return 0;
    }

    private static void WriteGameDbResult(CliGameDbResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliGameDbResult));
            return;
        }

        if (string.Equals(result.Command, "stats", StringComparison.Ordinal))
        {
            Console.WriteLine($"database records: {result.DatabaseRecords}");
            if (result.Path.Length > 0)
            {
                Console.WriteLine($"discovered:       {result.Found}");
                Console.WriteLine($"scanned discs:    {result.Scanned}");
                Console.WriteLine($"unique checksums: {result.Unique}");
                Console.WriteLine($"known unique:     {result.Known}");
                Console.WriteLine($"matched images:   {result.Matched}");
                Console.WriteLine($"missing unique:   {result.Missing}");
                Console.WriteLine($"coverage:         {result.Coverage:P1}");
            }
        }
        else
        {
            Console.WriteLine($"database records: {result.DatabaseRecords}");
            if (result.Scanned > 0)
            {
                Console.WriteLine($"discovered:       {result.Found}");
                Console.WriteLine($"scanned discs:    {result.Scanned}");
                Console.WriteLine($"unique checksums: {result.Unique}");
                Console.WriteLine($"known unique:     {result.Known}");
                Console.WriteLine($"matched images:   {result.Matched}");
                Console.WriteLine($"missing unique:   {result.Missing}");
                Console.WriteLine($"coverage:         {result.Coverage:P1}");
            }

            if (string.Equals(result.Command, "merge", StringComparison.Ordinal)
                || string.Equals(result.Command, "import", StringComparison.Ordinal))
            {
                Console.WriteLine($"added:            {result.Added}");
                Console.WriteLine($"updated:          {result.Updated}");
            }

            if (result.OutPath.Length > 0)
            {
                Console.WriteLine($"written:          {result.Written} records to {result.OutPath}");
            }
        }

        if (result.Errors is { Count: > 0 } errors)
        {
            Console.WriteLine($"errors:           {errors.Count}");
            foreach (string error in errors.Take(20))
            {
                Console.WriteLine($"  {error}");
            }
        }
    }

    private static int SettingsCommand(string[] args)

    {
        if (args.Length < 2)
        {
            throw new ArgumentException("settings needs the 'validate' or 'migrate' subcommand.", nameof(args));
        }

        ParsedOptions options = string.Equals(args[1], "game", StringComparison.OrdinalIgnoreCase)
            ? ParseGameSettings(args, startIndex: 2)
            : Parse(args, startIndex: 2);
        if (string.Equals(args[1], "profiles", StringComparison.OrdinalIgnoreCase))
        {
            var profiles = AppSettingsStore.ListProfiles()
                .Select(name => new CliSettingsProfile(
                    name,
                    AppSettingsStore.GetProfilePath(name),
                    AppSettingsStore.Inspect(AppSettingsStore.GetProfilePath(name)).Version))
                .ToArray();
            var result = new CliSettingsProfilesResult(
                true,
                PortablePaths.ProfilesDirectory,
                profiles);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsProfilesResult));
            }
            else
            {
                Console.WriteLine($"directory: {result.Directory}");
                foreach (CliSettingsProfile profile in result.Profiles)
                {
                    Console.WriteLine($"  {profile.Name} (v{profile.Version})  {profile.Path}");
                }
            }

            return 0;
        }

        if (string.Equals(args[1], "options", StringComparison.OrdinalIgnoreCase))
        {
            var entries = MachineOptionRegistry.Options.Select(definition => new CliMachineOptionResult(
                definition.Key,
                definition.CliOption,
                definition.SettingsProperty,
                definition.ProfileProperty,
                definition.DefaultValue,
                definition.Range,
                definition.RecordedInState,
                definition.Description)).ToArray();
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    new CliMachineOptionsResult(true, entries),
                    CliJsonContext.Default.CliMachineOptionsResult));
            }
            else if (string.Equals(options.Get("--format"), "text", StringComparison.OrdinalIgnoreCase))
            {
                foreach (CliMachineOptionResult entry in entries)
                {
                    Console.WriteLine(
                        $"{entry.Key,-16} {entry.Cli,-21} {entry.Default,-22} {entry.Range}");
                }
            }
            else
            {
                Console.Write(MachineOptionRegistry.ToMarkdown());
            }

            return 0;
        }

        if (string.Equals(args[1], "game", StringComparison.OrdinalIgnoreCase))
        {
            return GameSettingsCommand(options);
        }

        var path = options.Positional ?? options.Get("--path") ?? AppSettingsStore.DefaultPath;
        if (string.Equals(args[1], "validate", StringComparison.OrdinalIgnoreCase))
        {
            SettingsFileInfo info = AppSettingsStore.Inspect(path);
            var result = new CliSettingsValidationResult(
                info.Exists && info.Valid,
                path,
                info.Exists,
                info.Valid,
                info.Version,
                info.Error);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsValidationResult));
            }
            else
            {
                Console.WriteLine($"path:    {path}");
                Console.WriteLine($"exists:  {info.Exists}");
                Console.WriteLine($"valid:   {info.Valid}");
                Console.WriteLine($"version: {info.Version}");
                if (info.Error is not null)
                {
                    Console.WriteLine($"error:   {info.Error}");
                }
            }

            return result.Ok ? 0 : 1;
        }

        if (string.Equals(args[1], "migrate", StringComparison.OrdinalIgnoreCase))
        {
            int fromVersion = AppSettingsStore.Migrate(path);
            var result = new CliSettingsMigrationResult(
                true,
                path,
                fromVersion,
                AppSettings.CurrentVersion,
                fromVersion != AppSettings.CurrentVersion);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliSettingsMigrationResult));
            }
            else
            {
                Console.WriteLine($"path:        {path}");
                Console.WriteLine($"fromVersion: {fromVersion}");
                Console.WriteLine($"toVersion:   {AppSettings.CurrentVersion}");
                Console.WriteLine($"changed:     {result.Changed}");
            }

            return 0;
        }

        throw new ArgumentException($"Unknown settings subcommand '{args[1]}'.", nameof(args));
    }

    private static readonly (string Option, string Key)[] GameSettingOptions =
    [
        ("--renderer", "renderer"),
        ("--output", "output"),
        ("--filter", "filter"),
        ("--aspect", "aspect"),
        ("--overscan", "overscan"),
        ("--custom-aspect", "custom-aspect"),
        ("--vsync", "vsync"),
        ("--audio-device", "audio-device"),
        ("--volume", "volume"),
        ("--input-devices", "input-devices"),
        ("--active-input-devices", "active-input-devices"),
        ("--region", "region"),
        ("--arm-timing", "arm-timing"),
        ("--clio-timers", "clio-timers"),
        ("--cel-timing", "cel-timing"),
        ("--cd-timing", "cd-timing"),
        ("--cd-speed", "cd-speed"),
        ("--cpu-clock", "cpu-clock"),
        ("--memory", "memory"),
        ("--cpu-backend", "cpu-backend"),
        ("--random-seed", "random-seed"),
        ("--fix-mode", "fix-mode"),
        ("--high-res", "high-res"),
        ("--true-2x", "true-2x"),
        ("--deinterlace", "deinterlace"),
        ("--opera-dipir", "opera-dipir"),
        ("--opera-soft-reset", "opera-soft-reset"),
        ("--swi-hle", "swi-hle"),
        ("--cd-volume", "cd-volume"),
        ("--cd-mute", "cd-mute"),
        ("--run-ahead", "run-ahead"),
        ("--frame-delay", "frame-delay"),
        ("--vrr", "vrr"),
        ("--audio-sync", "audio-sync"),
        ("--nvram-storage", "nvram-storage"),
        ("--nvram-version", "nvram-version"),
        ("--bios-md5", "bios"),
    ];

    private static int GameSettingsCommand(ParsedOptions options)
    {
        string subcommand = options.Positional?.ToLowerInvariant() ?? "show";
        var gameValue = options.Get("--game");
        if (string.IsNullOrWhiteSpace(gameValue))
        {
            throw new ArgumentException("settings game needs --game <gameId|disc>.", nameof(options));
        }

        string? resolvedGameId = ResolveGameIdValue(gameValue);
        if (resolvedGameId is null)
        {
            throw new ArgumentException($"Could not resolve a 3DO game ID from '{gameValue}'.", nameof(options));
        }

        string gameId = NormalizePerGameId(resolvedGameId);
        string path = options.Get("--path") ?? AppSettingsStore.DefaultPath;
        if (string.Equals(subcommand, "path", StringComparison.OrdinalIgnoreCase))
        {
            string configPath = AppSettingsStore.GetGameConfigPath(gameId, path);
            if (options.Json)
            {
                var result = new CliGameConfigPathResult(
                    true,
                    gameId,
                    path,
                    configPath,
                    File.Exists(configPath));
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliGameConfigPathResult));
            }
            else
            {
                Console.WriteLine(configPath);
            }

            return 0;
        }

        AppSettings settings = AppSettingsStore.Load(path);
        if (string.Equals(subcommand, "show", StringComparison.OrdinalIgnoreCase))
        {
            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        if (string.Equals(subcommand, "set", StringComparison.OrdinalIgnoreCase))
        {
            var changed = 0;
            foreach (var (option, key) in GameSettingOptions)
            {
                var value = options.Get(option);
                if (value is null)
                {
                    continue;
                }

                GameSettingsOverrides.Set(settings, gameId, key, value);
                changed++;
            }

            if (changed == 0)
            {
                throw new ArgumentException(
                    "settings game set needs at least one override option.",
                    nameof(options));
            }

            if (!SettingsPersistence.Save(settings, path))
            {
                throw new IOException($"The settings file '{path}' could not be saved.");
            }

            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        if (string.Equals(subcommand, "clear", StringComparison.OrdinalIgnoreCase))
        {
            bool all = options.Get("--all") is not null;
            var cleared = 0;
            foreach (var (option, key) in GameSettingOptions)
            {
                if (all || options.Get(option) is not null)
                {
                    GameSettingsOverrides.Clear(settings, gameId, key);
                    cleared++;
                }
            }

            if (!all && cleared == 0)
            {
                throw new ArgumentException(
                    "settings game clear needs --all or at least one override option.",
                    nameof(options));
            }

            if (!SettingsPersistence.Save(settings, path))
            {
                throw new IOException($"The settings file '{path}' could not be saved.");
            }

            WriteGameSettings(settings, gameId, path, options.Json);
            return 0;
        }

        throw new ArgumentException(
            $"Unknown settings game subcommand '{subcommand}'; expected show, set, clear, or path.",
            nameof(options));
    }

    private static void WriteGameSettings(
        AppSettings settings,
        string gameId,
        string path,
        bool json)
    {
        IReadOnlyList<GameSettingState> states = GameSettingsOverrides.Show(settings, gameId);
        var result = new CliGameSettingsResult(
            true,
            GameId: gameId,
            Path: path,
            Settings: states.Select(state => new CliGameSettingState(
                state.Key,
                state.GlobalValue,
                state.OverrideValue,
                state.EffectiveValue)).ToArray());
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGameSettingsResult));
            return;
        }

        Console.WriteLine($"game: {gameId}");
        Console.WriteLine($"path: {path}");
        foreach (CliGameSettingState state in result.Settings)
        {
            var overrideValue = state.Override ?? "-";
            Console.WriteLine(
                $"{state.Key,-22} global={state.Global,-20} override={overrideValue,-20} effective={state.Effective}");
        }
    }

    private static int MetadataCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "metadata needs 'lookup' or 'media'.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        return subcommand switch
        {
            "lookup" => MetadataLookup(options),
            "media" => MetadataMedia(options),
            _ => throw new ArgumentException(
                $"Unknown metadata subcommand '{args[1]}'.",
                nameof(args)),
        };
    }

    private static int MetadataLookup(ParsedOptions options)
    {
        var title = options.Positional ?? options.Get("--title");
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("metadata lookup needs a title.", nameof(options));
        }

        var gameId = options.Get("--game-id");
        var url = options.Get("--url");
        var cachePath = options.Get("--cache");
        using var client = new MetadataCatalogClient();
        MetadataLookupResult result = client
            .LookupAsync(title, gameId, url, cachePath)
            .GetAwaiter()
            .GetResult();
        var output = new CliMetadataLookupResult(
            result.Record is not null,
            title,
            gameId,
            result.FromCache,
            result.Warning,
            result.Record is null ? null : ToCliMetadata(result.Record),
            result.Matches.Select(ToCliMetadata).ToArray());
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliMetadataLookupResult));
        }
        else
        {
            if (result.Warning is not null)
            {
                Console.Error.WriteLine($"warning: {result.Warning}");
            }

            Console.WriteLine($"query:       {title}");
            Console.WriteLine($"from cache:  {result.FromCache}");
            Console.WriteLine($"matches:     {output.Matches.Count}");
            if (output.Record is { } record)
            {
                Console.WriteLine($"game id:     {record.GameId}");
                Console.WriteLine($"title:       {record.Title}");
                Console.WriteLine($"developer:   {record.Developer}");
                Console.WriteLine($"publisher:   {record.Publisher}");
                Console.WriteLine($"year:        {record.ReleaseYear}");
                Console.WriteLine($"genre:       {record.Genre}");
                Console.WriteLine($"regions:     {record.Regions}");
                Console.WriteLine($"players:     {record.Players}");
                if (record.Media.Count > 0)
                {
                    Console.WriteLine("media:");
                    foreach (var media in record.Media)
                    {
                        Console.WriteLine($"  {media}");
                    }
                }
            }
        }

        var write = options.Get("--write");
        if (write is not null && result.Record is not null)
        {
            var target = string.Equals(write, "true", StringComparison.OrdinalIgnoreCase) ? null : write;
            LibraryMetadataRecord? local = LibraryMetadataCatalog
                .Load(target)
                .Find(result.Record.GameId, result.Record.Path);
            if (local is not null)
            {
                // The external catalog does not own user attachments or the local disc
                // path; keep them when refreshing the record.
                result.Record.Media = [.. local.Media];
                if (string.IsNullOrWhiteSpace(result.Record.Path))
                {
                    result.Record.Path = local.Path;
                }
            }

            LibraryMetadataStore.Upsert(result.Record, target);
            if (!options.Json)
            {
                Console.WriteLine($"wrote:       {target ?? LibraryMetadataStore.DefaultPath}");
            }
        }

        return result.Record is not null ? 0 : 1;
    }

    private static int MetadataMedia(ParsedOptions options)
    {
        var discPath = options.Positional ?? options.Get("--disc");
        var gameId = options.Get("--game-id") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(discPath) && gameId.Length == 0)
        {
            throw new ArgumentException(
                "metadata media needs a disc path or --game-id.",
                nameof(options));
        }

        if (gameId.Length == 0)
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath!);
            gameId = GameId.Compute(disc);
        }

        var metadataPath = options.Get("--metadata");
        var add = options.Get("--add");
        var remove = options.Get("--remove");
        LibraryMetadataRecord? record;
        if (add is not null || remove is not null)
        {
            LibraryMetadata metadata = LibraryMetadataStore.Load(metadataPath);
            record = metadata.Records.FirstOrDefault(item => string.Equals(
                item.GameId.Trim(),
                gameId.Trim(),
                StringComparison.OrdinalIgnoreCase));
            if (record is null && add is not null)
            {
                record = new LibraryMetadataRecord
                {
                    GameId = gameId,
                    Path = discPath ?? string.Empty,
                };
                LibraryMetadataStore.Upsert(record, metadataPath);
            }

            if (add is not null)
            {
                record = MetadataCatalogClient.AttachMedia(
                    gameId,
                    discPath,
                    [add],
                    metadataPath);
            }

            if (remove is not null)
            {
                record = MetadataCatalogClient.DetachMedia(
                    gameId,
                    discPath,
                    [remove],
                    metadataPath);
            }
        }
        else
        {
            LibraryMetadata metadata = LibraryMetadataStore.Load(metadataPath);
            record = metadata.Records.FirstOrDefault(item => string.Equals(
                item.GameId.Trim(),
                gameId.Trim(),
                StringComparison.OrdinalIgnoreCase));
        }

        IReadOnlyList<string> media = record is null ? [] : [.. record.Media];
        var output = new CliMetadataMediaResult(
            record is not null,
            discPath ?? string.Empty,
            gameId,
            media,
            record is null ? "No metadata record exists for this game." : null);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliMetadataMediaResult));
        }
        else
        {
            Console.WriteLine($"game id: {gameId}");
            Console.WriteLine($"metadata:{metadataPath ?? LibraryMetadataStore.DefaultPath}");
            foreach (var item in media)
            {
                Console.WriteLine($"media:   {item}");
            }
        }

        return record is not null ? 0 : 1;
    }

    private static CliMetadataRecord ToCliMetadata(LibraryMetadataRecord record)
    {
        return new CliMetadataRecord(
            record.GameId,
            record.Path,
            record.Title,
            record.Developer,
            record.Publisher,
            record.ReleaseYear,
            record.Genre,
            record.Regions,
            record.Players,
            record.Description,
            [.. record.Media]);
    }

    private static int CoverCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "covers needs 'update', 'download', 'match', 'verify', or 'cache'.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        AppSettings settings = AppSettingsStore.Load();
        return subcommand switch
        {
            "update" => CoverUpdate(options, settings),
            "download" => CoverDownload(options, settings),
            "match" => CoverMatch(options, settings),
            "verify" => CoverVerify(options, settings),
            "cache" => CoverCache(options),
            _ => throw new ArgumentException(
                $"Unknown covers subcommand '{args[1]}'.",
                nameof(args)),
        };
    }

    private static int CoverUpdate(ParsedOptions options, AppSettings settings)
    {
        CoverServiceOptions coverOptions = CreateCoverOptions(options, settings);
        using var service = new CoverService(coverOptions);
        bool force = coverOptions.CatalogUri.IsFile || options.Get("--force") is not null;
        CoverCatalogRefreshResult result = service.RefreshCatalogAsync(force).GetAwaiter().GetResult();
        var output = new CliCoverUpdateResult(
            result.Success,
            coverOptions.CatalogUri.AbsoluteUri,
            service.Store.RootDirectory,
            result.PackVersion,
            result.CoverCount,
            result.FromCache,
            result.NotModified,
            result.Error);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverUpdateResult));
        }
        else
        {
            Console.WriteLine($"catalog:     {output.CatalogUrl}");
            Console.WriteLine($"cache:       {output.CacheDirectory}");
            Console.WriteLine($"pack:        {output.PackVersion}");
            Console.WriteLine($"covers:      {output.CoverCount}");
            Console.WriteLine($"from cache:  {output.FromCache}");
            Console.WriteLine($"not modified:{output.NotModified}");
            if (output.Error is not null)
            {
                Console.Error.WriteLine($"warning: {output.Error}");
            }
        }

        return result.Success ? 0 : 1;
    }

    private static int CoverDownload(ParsedOptions options, AppSettings settings)
    {
        CoverServiceOptions coverOptions = CreateCoverOptions(options, settings);
        using var service = new CoverService(coverOptions);
        IProgress<CoverDownloadProgress>? progress = CreateCoverProgress(options);
        bool downloadAll = options.Get("--all") is not null;
        if (downloadAll)
        {
            CoverCatalogRefreshResult refresh = service
                .RefreshCatalogAsync(coverOptions.CatalogUri.IsFile || options.Get("--force") is not null)
                .GetAwaiter()
                .GetResult();
            if (!refresh.Success || service.Index is null)
            {
                var failed = new CliCoverDownloadResult(
                    false,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0,
                    false,
                    [],
                    refresh.Error ?? "The cover catalog is not available.");
                WriteCoverDownloadOutput(options, failed);
                return 1;
            }

            CoverDownloadResult result = service.DownloadAllAsync(progress).GetAwaiter().GetResult();
            var allOutput = new CliCoverDownloadResult(
                result.Failed == 0,
                service.Catalog?.Covers.Count ?? 0,
                result.Downloaded,
                result.Skipped,
                0,
                result.Failed,
                result.Bytes,
                result.UsedPack,
                result.Failures.Select(failure => new CliCoverDownloadFailure(
                        failure.EntryPath,
                        failure.CoverId,
                        failure.Message))
                    .ToList(),
                null);
            WriteCoverDownloadOutput(options, allOutput);
            return result.Failed == 0 ? 0 : 1;
        }

        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(path => !string.IsNullOrWhiteSpace(path)).ToList()
            : [.. folder.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "covers download needs --folder or at least one configured library folder.",
                nameof(options));
        }

        IReadOnlyList<GameLibraryEntry> entries = GameLibraryScanner.Scan(
            folders,
            cachePath: GameLibraryScanner.DefaultCachePath,
            coverDirectory: settings.CoverDirectory,
            deduplicate: true);
        IReadOnlyList<CoverResolution> resolutions = service
            .ResolveAllAsync(entries)
            .GetAwaiter()
            .GetResult();
        var matched = resolutions.Count(resolution => resolution.HasCover);
        var pending = resolutions.Count(resolution => resolution.NeedsDownload);
        var available = matched - pending;
        if (options.Get("--dry-run") is not null)
        {
            WriteCoverDryRun(options, resolutions, matched, pending);
            return 0;
        }

        CoverDownloadResult download = service
            .DownloadMissingAsync(resolutions, progress)
            .GetAwaiter()
            .GetResult();
        var output = new CliCoverDownloadResult(
            download.Failed == 0,
            matched,
            download.Downloaded,
            download.Skipped + available,
            Math.Max(0, pending - download.Downloaded - download.Skipped - download.Failed),
            download.Failed,
            download.Bytes,
            download.UsedPack,
            download.Failures.Select(failure => new CliCoverDownloadFailure(
                    failure.EntryPath,
                    failure.CoverId,
                    failure.Message))
                .ToList(),
            null);
        WriteCoverDownloadOutput(options, output);
        return download.Failed == 0 ? 0 : 1;
    }

    private static int CoverMatch(ParsedOptions options, AppSettings settings)
    {
        var query = options.Positional ?? options.Get("--title");
        if (string.IsNullOrWhiteSpace(query))
        {
            throw new ArgumentException("covers match needs a title.", nameof(options));
        }

        CoverServiceOptions coverOptions = CreateCoverOptions(options, settings);
        using var service = new CoverService(coverOptions);
        bool force = coverOptions.CatalogUri.IsFile || options.Get("--force") is not null;
        CoverCatalogRefreshResult refresh = service.RefreshCatalogAsync(force).GetAwaiter().GetResult();
        if (!refresh.Success || service.Index is null)
        {
            var failed = new CliCoverMatchResult(
                false,
                query,
                [],
                refresh.Error ?? "The cover catalog is not available.");
            WriteCoverMatchOutput(options, failed);
            return 1;
        }

        var threshold = ParseDoubleOption(options, "--threshold", 0.70);
        var matches = new List<CliCoverMatchEntry>();
        foreach (CoverCatalogEntry entry in service.Index.Entries)
        {
            var best = 0.0;
            var bestAlias = entry.Name;
            foreach (var alias in entry.Aliases.Append(entry.Name))
            {
                double score = CoverMatcher.Score(query, alias);
                if (score > best)
                {
                    best = score;
                    bestAlias = alias;
                }
            }

            if (best >= threshold)
            {
                matches.Add(new CliCoverMatchEntry(
                    entry.Id,
                    entry.Name,
                    bestAlias,
                    best,
                    best >= 0.98,
                    [.. entry.GameIds]));
            }
        }

        matches.Sort(static (left, right) =>
        {
            var score = right.Score.CompareTo(left.Score);
            return score != 0
                ? score
                : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });
        var result = new CliCoverMatchResult(true, query, matches.Take(10).ToList(), null);
        WriteCoverMatchOutput(options, result);
        return matches.Count > 0 ? 0 : 1;
    }

    private static int CoverVerify(ParsedOptions options, AppSettings settings)
    {
        CoverServiceOptions coverOptions = CreateCoverOptions(options, settings);
        using var service = new CoverService(coverOptions);
        bool force = coverOptions.CatalogUri.IsFile || options.Get("--force") is not null;
        CoverCatalogRefreshResult refresh = service.RefreshCatalogAsync(force).GetAwaiter().GetResult();
        if (!refresh.Success || service.Catalog is null)
        {
            var failed = new CliCoverVerifyResult(
                false,
                0,
                0,
                0,
                0,
                [],
                refresh.Error ?? "The cover catalog is not available.");
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(failed, CliJsonContext.Default.CliCoverVerifyResult));
            }
            else
            {
                Console.Error.WriteLine($"error: {failed.Error}");
            }

            return 1;
        }

        bool fix = options.Get("--fix") is not null;
        var progress = options.Json
            ? null
            : new InlineProgress<CoverVerifyProgress>(value =>
                Console.Error.WriteLine($"[{value.Completed}/{value.Total}] {value.CurrentName}"));
        CoverVerifyResult verify = service.VerifyCacheAsync(fix, progress).GetAwaiter().GetResult();
        var output = new CliCoverVerifyResult(
            verify.Missing == 0 && verify.Corrupt == 0,
            verify.Ok,
            verify.Missing,
            verify.Corrupt,
            verify.Bytes,
            verify.Failures.Select(failure => new CliCoverVerifyFailure(
                    failure.CoverId,
                    failure.Path,
                    failure.Message))
                .ToList(),
            null);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverVerifyResult));
        }
        else
        {
            Console.WriteLine($"valid:       {output.Valid}");
            Console.WriteLine($"missing:     {output.Missing}");
            Console.WriteLine($"corrupt:     {output.Corrupt}");
            Console.WriteLine($"bytes:       {output.Bytes}");
            foreach (var failure in output.Failures.Take(20))
            {
                Console.Error.WriteLine($"{failure.CoverId}: {failure.Message}");
            }
        }

        return output.Ok ? 0 : 1;
    }

    private static int CoverCache(ParsedOptions options)
    {
        var action = options.Positional ?? "path";
        var store = new CoverStore(GetCoverCacheDirectory(options));
        switch (action.ToLowerInvariant())
        {
            case "path":
                {
                    CoverCacheStats stats = store.GetStats();
                    var output = new CliCoverCacheResult(
                        true,
                        "path",
                        store.RootDirectory,
                        stats.ImageCount,
                        stats.Bytes,
                        stats.CatalogPresent,
                        stats.PackPresent,
                        null);
                    WriteCoverCacheOutput(options, output);
                    return 0;
                }
            case "clear":
                {
                    CoverCacheStats before = store.GetStats();
                    store.Clear();
                    CoverCacheStats after = store.GetStats();
                    var output = new CliCoverCacheResult(
                        true,
                        "clear",
                        store.RootDirectory,
                        after.ImageCount,
                        after.Bytes,
                        after.CatalogPresent,
                        after.PackPresent,
                        null);
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverCacheResult));
                    }
                    else
                    {
                        Console.WriteLine($"cleared:     {before.ImageCount} images, {before.Bytes} bytes");
                        Console.WriteLine($"cache:       {output.Directory}");
                    }

                    return 0;
                }
            default:
                throw new ArgumentException(
                    $"Unknown covers cache action '{action}'. Use 'path' or 'clear'.",
                    nameof(options));
        }
    }

    private static CoverServiceOptions CreateCoverOptions(ParsedOptions options, AppSettings settings)
    {
        Uri catalogUri;
        var catalog = options.Get("--catalog");
        var url = options.Get("--url");
        if (!string.IsNullOrWhiteSpace(catalog))
        {
            catalogUri = Uri.TryCreate(catalog, UriKind.Absolute, out Uri? parsed)
                         && (parsed.Scheme is "http" or "https" or "file")
                ? parsed
                : new Uri(Path.GetFullPath(catalog));
        }
        else if (!string.IsNullOrWhiteSpace(url))
        {
            catalogUri = new Uri(CoverDefaults.NormalizeCatalogUrl(url));
        }
        else
        {
            catalogUri = new Uri(CoverDefaults.NormalizeCatalogUrl(settings.CoverCatalogUrl));
        }

        var threshold = ParseDoubleOption(options, "--threshold", settings.CoverFuzzyThreshold);
        return new CoverServiceOptions
        {
            CatalogUri = catalogUri,
            UseOnlineCovers = true,
            FuzzyMatching = settings.CoverFuzzyMatching,
            AnnotationStripping = settings.CoverAnnotationStripping,
            FuzzyThreshold = CoverDefaults.ClampFuzzyThreshold(threshold),
            CoverDirectory = settings.CoverDirectory,
            CacheDirectory = GetCoverCacheDirectory(options),
        };
    }

    private static string GetCoverCacheDirectory(ParsedOptions options)
    {
        return options.Get("--cache") ?? CoverStore.DefaultDirectory;
    }

    private static InlineProgress<CoverDownloadProgress>? CreateCoverProgress(ParsedOptions options)
    {
        return options.Json
            ? null
            : new InlineProgress<CoverDownloadProgress>(value =>
                Console.Error.WriteLine($"[{value.Completed}/{value.Total}] {value.CurrentName}"));
    }

    private static double ParseDoubleOption(ParsedOptions options, string name, double fallback)
    {
        var value = options.Get(name);
        if (value is null)
        {
            return fallback;
        }

        return double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed)
            ? parsed
            : throw new ArgumentException($"{name} expects a number.", nameof(options));
    }

    private static void WriteCoverDownloadOutput(ParsedOptions options, CliCoverDownloadResult output)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverDownloadResult));
            return;
        }

        Console.WriteLine($"matched:     {output.Matched}");
        Console.WriteLine($"downloaded:  {output.Downloaded}");
        Console.WriteLine($"cached:      {output.Skipped}");
        Console.WriteLine($"pending:     {output.Pending}");
        Console.WriteLine($"failed:      {output.Failed}");
        Console.WriteLine($"bytes:       {output.Bytes}");
        Console.WriteLine($"pack:        {output.UsedPack}");
        foreach (var failure in output.Failures.Take(20))
        {
            Console.Error.WriteLine($"{failure.CoverId}: {failure.Message}");
        }
    }

    private static void WriteCoverDryRun(
        ParsedOptions options,
        IReadOnlyList<CoverResolution> resolutions,
        int matched,
        int pending)
    {
        if (options.Json)
        {
            var output = new CliCoverDownloadResult(
                true,
                matched,
                0,
                matched - pending,
                pending,
                0,
                0,
                false,
                [],
                null);
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverDownloadResult));
            return;
        }

        Console.WriteLine($"matched:     {matched}");
        Console.WriteLine($"cached:      {matched - pending}");
        Console.WriteLine($"pending:     {pending}");
        foreach (CoverResolution resolution in resolutions
                     .Where(value => value.HasCover)
                     .OrderBy(value => value.EntryPath, StringComparer.OrdinalIgnoreCase)
                     .Take(30))
        {
            Console.WriteLine(
                $"{resolution.Score:0.000} {resolution.CoverSource,-18} {Path.GetFileName(resolution.EntryPath)} -> {resolution.MatchedName}");
        }
    }

    private static void WriteCoverMatchOutput(ParsedOptions options, CliCoverMatchResult output)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverMatchResult));
            return;
        }

        if (output.Error is not null)
        {
            Console.Error.WriteLine($"error: {output.Error}");
            return;
        }

        Console.WriteLine($"query: {output.Query}");
        foreach (CliCoverMatchEntry match in output.Matches)
        {
            Console.WriteLine(
                $"{match.Score:0.000}  {match.Name}  [{string.Join(',', match.GameIds)}]  "
                + $"alias='{match.MatchedAlias}'  id={match.CoverId}");
        }
    }

    private static void WriteCoverCacheOutput(ParsedOptions options, CliCoverCacheResult output)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(output, CliJsonContext.Default.CliCoverCacheResult));
            return;
        }

        Console.WriteLine($"cache:       {output.Directory}");
        Console.WriteLine($"images:      {output.ImageCount}");
        Console.WriteLine($"bytes:       {output.Bytes}");
        Console.WriteLine($"catalog:     {output.CatalogPresent}");
        Console.WriteLine($"pack:        {output.PackPresent}");
    }

    private static int LibraryCommand(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "completion", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryCompletionCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryListCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "note", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryNoteCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "data", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryDataCommand(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "clean", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryCleanCommand(args);
        }

        if (args.Length < 2 || !string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "library needs the 'list', 'verify', 'completion', 'note', 'data', or 'clean' subcommand.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(path => !string.IsNullOrWhiteSpace(path)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library verify needs --folder or at least one configured library folder.",
                nameof(args));
        }

        var datPath = options.Get("--dat") ?? settings.ResolveDiscDatPath();
        RedumpDat? dat = null;
        if (!string.IsNullOrWhiteSpace(datPath))
        {
            dat = RedumpDat.Load(datPath);
            datPath = Path.GetFullPath(datPath);
        }

        GameLibraryScanResult scan = GameLibraryScanner.BeginScan(folders, deduplicate: false);
        List<GameLibraryEntry> entries = scan.Entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Path))
            .ToList();
        if (entries.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        if (!options.Json)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
            Console.WriteLine($"dat:         {(datPath.Length > 0 ? datPath : "(none)")}");
            Console.WriteLine($"discs:       {entries.Count}");
        }

        var verified = 0;
        var mismatch = 0;
        var readErrors = 0;
        var noDat = 0;
        var progress = new InlineProgress<LibraryHealthProgress>(value =>
        {
            if (!options.Json)
            {
                Console.Error.WriteLine($"[{value.Completed}/{value.Total}] {Path.GetFileName(value.Path)}");
            }
        });
        IReadOnlyList<DiscHealthRecord> records = LibraryHealthVerifier.VerifyAll(entries, dat, progress);

        var cachePath = options.Get("--cache");
        DiscHealthCache cache = DiscHealthCacheStore.Load(cachePath);
        var results = new List<CliLibraryVerifyEntry>(records.Count);
        foreach (DiscHealthRecord record in records)
        {
            cache.Set(record);
            switch (record.Status)
            {
                case DiscHealthStatus.Verified:
                    verified++;
                    break;
                case DiscHealthStatus.Mismatch:
                    mismatch++;
                    break;
                case DiscHealthStatus.ReadError:
                    readErrors++;
                    break;
                case DiscHealthStatus.NoDat:
                    noDat++;
                    break;
            }

            results.Add(new CliLibraryVerifyEntry(
                record.Path,
                record.Status.ToString(),
                record.GameName,
                record.RomName,
                record.TrackCount,
                record.MatchedTracks,
                record.Crc32,
                record.Md5,
                record.Sha1,
                record.Detail));
        }

        cache.RemoveMissingFiles();
        DiscHealthCacheStore.Save(cache, cachePath);

        var result = new CliLibraryVerifyResult(
            readErrors == 0,
            datPath,
            records.Count,
            verified,
            mismatch,
            readErrors,
            noDat,
            results);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryVerifyResult));
        }
        else
        {
            foreach (CliLibraryVerifyEntry entry in results)
            {
                Console.WriteLine($"[{entry.Status}] {entry.Path}");
                if (entry.Detail.Length > 0)
                {
                    Console.WriteLine($"    {entry.Detail}");
                }
            }

            Console.WriteLine($"known dumps: {verified}");
            Console.WriteLine($"not in DAT:  {mismatch}");
            Console.WriteLine($"read errors: {readErrors}");
            Console.WriteLine($"no DAT:      {noDat}");
        }

        return result.Ok ? 0 : 1;
    }

    private static int LibraryListCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(path => !string.IsNullOrWhiteSpace(path)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library list needs --folder or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var showCompatibility = HasFlag(args, "--compat");
        var playable = 0;
        var unplayable = 0;
        var ungraded = 0;
        var games = new List<CliLibraryListEntry>(scanned.Count);
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = LibraryCompatibility.Apply(source);
            switch (entry.Compatibility)
            {
                case CompatibilityGrade.Playable:
                    playable++;
                    break;
                case CompatibilityGrade.Unplayable:
                    unplayable++;
                    break;
                default:
                    ungraded++;
                    break;
            }

            games.Add(new CliLibraryListEntry(
                entry.Path,
                entry.GameId,
                entry.Name,
                entry.Format,
                LibraryCompatibility.Label(entry.Compatibility),
                entry.CompatibilityGradeText));
        }

        var result = new CliLibraryListResult(
            Ok: true,
            folders.ToArray(),
            games.Count,
            playable,
            unplayable,
            ungraded,
            showCompatibility,
            games);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryListResult));
            return 0;
        }

        Console.WriteLine($"library:     {string.Join(", ", folders)}");
        Console.WriteLine($"games:       {result.Total}");
        if (showCompatibility)
        {
            Console.WriteLine($"{"compat",-10} {"grade",-13} {"name",-40} format  game id");
        }

        foreach (CliLibraryListEntry entry in result.Games)
        {
            if (showCompatibility)
            {
                Console.WriteLine(
                    $"{entry.Compatibility,-10} {entry.Grade,-13} {entry.GameName,-40} {entry.Format,-7} {entry.GameId}");
            }
            else
            {
                Console.WriteLine($"{entry.GameName,-40} {entry.Format,-7} {entry.GameId}");
            }
        }

        if (showCompatibility)
        {
            Console.WriteLine($"playable:    {result.Playable}");
            Console.WriteLine($"unplayable:  {result.Unplayable}");
            Console.WriteLine($"ungraded:    {result.Ungraded}");
        }

        return 0;
    }

    private static int LibraryCompletionCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state") ?? LibraryStateStore.DefaultPath;
        LibraryState state = LibraryStateStore.Load(statePath);
        var setText = options.Get("--set");
        var game = options.Get("--game");
        if (setText is not null)
        {
            if (string.IsNullOrWhiteSpace(game))
            {
                throw new ArgumentException(
                    "library completion --set needs --game <disc path>.",
                    nameof(args));
            }

            LibraryCompletionStatus status = ParseCompletionStatus(setText)
                ?? throw new ArgumentException(
                    $"Unknown completion status '{setText}'. Use unset, playing, completed, or abandoned.",
                    nameof(args));
            string path;
            try
            {
                path = Path.GetFullPath(game);
            }
            catch (Exception exception) when (exception is ArgumentException
                or NotSupportedException
                or PathTooLongException)
            {
                throw new ArgumentException(
                    $"library completion --game: '{game}' is not a valid path.",
                    nameof(args),
                    exception);
            }

            if (!File.Exists(path))
            {
                throw new ArgumentException($"library completion --game: '{game}' was not found.", nameof(args));
            }

            GameLibraryEntry? entry = GameLibraryScanner.Inspect(path);
            if (entry is null)
            {
                throw new ArgumentException(
                    "library completion --game needs a supported disc image.",
                    nameof(args));
            }

            LibraryCompletionStatus stored = state.SetCompletion(entry.GameId, entry.Path, status);
            LibraryStateStore.Save(state, statePath);
            GameLibraryEntry decorated = state.Apply(entry);
            var updated = new CliLibraryCompletionResult(
                Ok: true,
                statePath,
                Total: 1,
                Unset: stored == LibraryCompletionStatus.Unset ? 1 : 0,
                Playing: stored == LibraryCompletionStatus.Playing ? 1 : 0,
                Completed: stored == LibraryCompletionStatus.Completed ? 1 : 0,
                Abandoned: stored == LibraryCompletionStatus.Abandoned ? 1 : 0,
                Updated: entry.Path,
                Games: [ToCliCompletionEntry(decorated)]);
            WriteLibraryCompletionOutput(options, updated);
            return 0;
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library completion needs --folder or at least one configured library folder.",
                nameof(args));
        }

        LibraryCompletionStatus? filter = null;
        var statusText = options.Get("--status");
        if (!string.IsNullOrWhiteSpace(statusText)
            && !string.Equals(statusText, "all", StringComparison.OrdinalIgnoreCase))
        {
            filter = ParseCompletionStatus(statusText)
                ?? throw new ArgumentException(
                    $"Unknown completion status '{statusText}'. Use all, unset, playing, completed, or abandoned.",
                    nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var games = new List<CliLibraryCompletionEntry>(scanned.Count);
        var unset = 0;
        var playing = 0;
        var completed = 0;
        var abandoned = 0;
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = state.Apply(source);
            switch (entry.CompletionStatus)
            {
                case LibraryCompletionStatus.Playing:
                    playing++;
                    break;
                case LibraryCompletionStatus.Completed:
                    completed++;
                    break;
                case LibraryCompletionStatus.Abandoned:
                    abandoned++;
                    break;
                default:
                    unset++;
                    break;
            }

            if (filter is null || entry.CompletionStatus == filter)
            {
                games.Add(ToCliCompletionEntry(entry));
            }
        }

        var result = new CliLibraryCompletionResult(
            Ok: true,
            statePath,
            scanned.Count,
            unset,
            playing,
            completed,
            abandoned,
            Updated: null,
            games);
        WriteLibraryCompletionOutput(options, result, folders);
        return 0;
    }

    private static int LibraryNoteCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state") ?? LibraryStateStore.DefaultPath;
        LibraryState state = LibraryStateStore.Load(statePath);
        var setText = options.Get("--set");
        var clear = HasFlag(args, "--clear");
        var game = options.Get("--game");
        if (setText is not null && clear)
        {
            throw new ArgumentException(
                "library note accepts either --set or --clear, not both.",
                nameof(args));
        }

        if (setText is not null)
        {
            int setIndex = Array.FindIndex(
                args,
                arg => string.Equals(arg, "--set", StringComparison.OrdinalIgnoreCase));
            if (setIndex < 0
                || setIndex + 1 >= args.Length
                || args[setIndex + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "library note --set needs a note value. Use --clear to remove a note.",
                    nameof(args));
            }
        }

        if (setText is not null || clear)
        {
            if (string.IsNullOrWhiteSpace(game))
            {
                throw new ArgumentException(
                    "library note --set/--clear needs --game <disc path>.",
                    nameof(args));
            }

            string path = ResolveExistingLibraryPath(game, "library note");
            GameLibraryEntry? inspected = GameLibraryScanner.Inspect(path);
            if (inspected is null)
            {
                throw new ArgumentException(
                    "library note --game needs a supported disc image.",
                    nameof(args));
            }

            string stored = state.SetNotes(
                inspected.GameId,
                inspected.Path,
                clear ? string.Empty : setText);
            LibraryStateStore.Save(state, statePath);
            GameLibraryEntry decorated = state.Apply(inspected);
            var updated = new CliLibraryNoteResult(
                Ok: true,
                statePath,
                Total: 1,
                WithNotes: stored.Length == 0 ? 0 : 1,
                Updated: inspected.Path,
                Games: [ToCliNoteEntry(decorated)]);
            WriteLibraryNoteOutput(options, updated);
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(game))
        {
            string path = ResolveExistingLibraryPath(game, "library note");
            GameLibraryEntry? inspected = GameLibraryScanner.Inspect(path);
            if (inspected is null)
            {
                throw new ArgumentException(
                    "library note --game needs a supported disc image.",
                    nameof(args));
            }

            GameLibraryEntry decorated = state.Apply(inspected);
            var result = new CliLibraryNoteResult(
                Ok: true,
                statePath,
                Total: 1,
                WithNotes: decorated.HasNotes ? 1 : 0,
                Updated: null,
                Games: [ToCliNoteEntry(decorated)]);
            WriteLibraryNoteOutput(options, result);
            return 0;
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library note needs --game, --folder, or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException("No supported disc images were found in the library folders.", nameof(args));
        }

        var query = options.Get("--query")?.Trim() ?? string.Empty;
        var includeAll = HasFlag(args, "--all");
        var withNotes = 0;
        var games = new List<CliLibraryNoteEntry>(scanned.Count);
        foreach (GameLibraryEntry source in scanned
                     .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase))
        {
            GameLibraryEntry entry = state.Apply(source);
            if (entry.HasNotes)
            {
                withNotes++;
            }

            if ((!includeAll && !entry.HasNotes)
                || (query.Length > 0 && !entry.Notes.Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            games.Add(ToCliNoteEntry(entry));
        }

        var listed = new CliLibraryNoteResult(
            Ok: true,
            statePath,
            scanned.Count,
            withNotes,
            Updated: null,
            games);
        WriteLibraryNoteOutput(options, listed, folders);
        return 0;
    }

    private static string ResolveExistingLibraryPath(string game, string command)
    {
        string path;
        try
        {
            path = Path.GetFullPath(game);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            throw new ArgumentException(
                $"{command} --game: '{game}' is not a valid path.",
                nameof(command),
                exception);
        }

        if (!File.Exists(path))
        {
            throw new ArgumentException($"{command} --game: '{game}' was not found.", nameof(command));
        }

        return path;
    }

    private static CliLibraryNoteEntry ToCliNoteEntry(GameLibraryEntry entry)
    {
        return new CliLibraryNoteEntry(
            entry.Path,
            entry.GameId,
            entry.Name,
            entry.Notes);
    }

    private static void WriteLibraryNoteOutput(
        ParsedOptions options,
        CliLibraryNoteResult result,
        IReadOnlyList<string>? folders = null)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryNoteResult));
            return;
        }

        if (folders is not null)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
        }

        Console.WriteLine($"state:       {result.StatePath}");
        Console.WriteLine($"games:       {result.Total}");
        Console.WriteLine($"notes:       {result.WithNotes}");
        if (result.Updated is not null)
        {
            Console.WriteLine($"updated:     {result.Updated}");
        }

        foreach (CliLibraryNoteEntry entry in result.Games)
        {
            Console.WriteLine(entry.Notes.Length == 0
                ? $"{entry.GameName}: (no note) {entry.Path}"
                : $"{entry.GameName}: {entry.Notes}");
        }
    }

    private static int LibraryDataCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var game = options.Get("--game");
        if (string.IsNullOrWhiteSpace(game))
        {
            throw new ArgumentException(
                "library data needs --game <disc path>.",
                nameof(args));
        }

        string path;
        try
        {
            path = Path.GetFullPath(game);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            throw new ArgumentException(
                $"library data --game: '{game}' is not a valid path.",
                nameof(args),
                exception);
        }

        if (!File.Exists(path))
        {
            throw new ArgumentException(
                $"library data --game: '{game}' was not found.",
                nameof(args));
        }

        AppSettings settings = AppSettingsStore.Load();
        GameLibraryEntry? entry = GameLibraryScanner.Inspect(
            path,
            coverDirectory: options.Get("--covers") ?? settings.CoverDirectory);
        if (entry is null)
        {
            throw new ArgumentException(
                "library data --game needs a supported disc image.",
                nameof(args));
        }

        GameDataService service = CreateGameDataService(settings, options);
        GameDataUsage usage = service.Inspect(GameDataGame.FromEntry(entry));
        CliLibraryDataResult result = ToCliLibraryDataResult(usage);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryDataResult));
            return 0;
        }

        Console.WriteLine($"game:        {usage.Game.GameName} ({usage.Game.GameId})");
        Console.WriteLine($"disc:        {usage.Game.DiscPath}");
        Console.WriteLine($"total:       {result.TotalSize}");
        foreach (GameDataCategoryUsage category in usage.Categories)
        {
            Console.WriteLine(
                $"{category.DisplayName,-14} {category.FileCount,3} item(s) {GameDataUsage.FormatBytes(category.TotalBytes),10}");
        }

        return 0;
    }

    private static int LibraryCleanCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        bool dryRun = options.Get("--dry-run") is not null;
        bool confirm = options.Get("--confirm") is not null;
        if (!dryRun && !confirm)
        {
            throw new ArgumentException(
                "library clean needs --dry-run for a preview or --confirm to delete.",
                nameof(args));
        }

        AppSettings settings = AppSettingsStore.Load();
        var folder = options.Get("--folder");
        List<string> folders = string.IsNullOrWhiteSpace(folder)
            ? settings.LibraryFolders.Where(candidate => !string.IsNullOrWhiteSpace(candidate)).ToList()
            : [folder];
        if (folders.Count == 0)
        {
            throw new ArgumentException(
                "library clean needs --folder or at least one configured library folder.",
                nameof(args));
        }

        IReadOnlyList<GameLibraryEntry> scanned = GameLibraryScanner.Scan(
            folders,
            cachePath: options.Get("--scan-cache") ?? GameLibraryScanner.DefaultCachePath,
            deduplicate: true);
        if (scanned.Count == 0)
        {
            throw new ArgumentException(
                "No supported disc images were found; refusing to clean data without a library baseline.",
                nameof(args));
        }

        GameDataService service = CreateGameDataService(settings, options);
        GameDataOrphanScan scan = service.ScanOrphans(scanned.Select(GameDataGame.FromEntry));
        GameDataDeleteResult deletion = dryRun
            ? new GameDataDeleteResult(0, 0, [], [])
            : service.CleanOrphans(scan);
        if (service.ConsumeSettingsChanged())
        {
            SettingsPersistence.Save(settings);
        }

        CliLibraryCleanResult result = ToCliLibraryCleanResult(dryRun, scan, deletion);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryCleanResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"library:     {string.Join(", ", folders)}");
        Console.WriteLine($"orphans:     {result.Orphans} item(s) {result.Size}");
        foreach (CliLibraryCleanEntry entry in result.Entries)
        {
            var refusal = entry.CanDelete ? string.Empty : $" (refused: {entry.RefusalReason})";
            Console.WriteLine(
                $"[{entry.Category}] {entry.Path} {entry.Size} {entry.Description}{refusal}");
        }

        if (dryRun)
        {
            Console.WriteLine("dry run:     nothing was deleted.");
        }
        else
        {
            Console.WriteLine($"deleted:     {result.Deleted} item(s) {result.FreedSize}");
        }

        foreach (var error in result.Errors)
        {
            Console.Error.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    private static GameDataService CreateGameDataService(AppSettings settings, ParsedOptions options)
    {
        GameDataOptions dataOptions = GameDataOptions.FromSettings(settings);
        dataOptions.SaveDirectory = options.Get("--save") ?? dataOptions.SaveDirectory;
        dataOptions.ScreenshotDirectory = options.Get("--screenshots") ?? dataOptions.ScreenshotDirectory;
        dataOptions.CheatsDirectory = options.Get("--cheats") ?? dataOptions.CheatsDirectory;
        dataOptions.CoverDirectory = options.Get("--covers") ?? dataOptions.CoverDirectory;
        dataOptions.CoverCacheDirectory = options.Get("--cover-cache") ?? dataOptions.CoverCacheDirectory;
        dataOptions.MetadataPath = options.Get("--metadata") ?? dataOptions.MetadataPath;
        dataOptions.LibraryStatePath = options.Get("--state") ?? dataOptions.LibraryStatePath;
        return new GameDataService(dataOptions);
    }

    private static CliLibraryDataResult ToCliLibraryDataResult(GameDataUsage usage)
    {
        var categories = usage.Categories
            .Select(category => new CliGameDataCategory(
                category.Category.ToString(),
                category.DisplayName,
                category.FileCount,
                category.TotalBytes,
                GameDataUsage.FormatBytes(category.TotalBytes),
                category.Items.Select(ToCliGameDataEntry).ToArray()))
            .ToArray();
        return new CliLibraryDataResult(
            Ok: true,
            usage.Game.GameId,
            usage.Game.GameName,
            usage.Game.DiscPath,
            usage.TotalBytes,
            usage.TotalSizeText,
            categories);
    }

    private static CliGameDataEntry ToCliGameDataEntry(GameDataItem item)
    {
        return new CliGameDataEntry(
            item.Kind.ToString(),
            item.Path,
            item.Key,
            item.Size,
            GameDataUsage.FormatBytes(item.Size),
            item.Description,
            item.CanDelete,
            item.RefusalReason);
    }

    private static CliLibraryCleanResult ToCliLibraryCleanResult(
        bool dryRun,
        GameDataOrphanScan scan,
        GameDataDeleteResult deletion)
    {
        var entries = scan.Items
            .Select(item => new CliLibraryCleanEntry(
                item.Category.ToString(),
                item.Kind.ToString(),
                item.Path,
                item.Key,
                item.Size,
                GameDataUsage.FormatBytes(item.Size),
                item.Description,
                item.CanDelete,
                item.RefusalReason))
            .ToArray();
        string[] refused = dryRun
            ? scan.Items
                .Where(item => !item.CanDelete)
                .Select(item => $"{item.Path}: {item.RefusalReason}")
                .ToArray()
            : deletion.Refused.ToArray();
        return new CliLibraryCleanResult(
            deletion.Ok,
            dryRun,
            scan.Count,
            scan.TotalBytes,
            scan.TotalSizeText,
            deletion.Deleted,
            deletion.BytesFreed,
            GameDataUsage.FormatBytes(deletion.BytesFreed),
            entries,
            refused,
            deletion.Errors.ToArray());
    }

    private static CliLibraryCompletionEntry ToCliCompletionEntry(GameLibraryEntry entry)
    {
        return new CliLibraryCompletionEntry(
            entry.Path,
            entry.GameId,
            entry.Name,
            entry.CompletionStatus.ToString(),
            entry.CompletedAtUtc?.ToString("O", CultureInfo.InvariantCulture) ?? string.Empty);
    }

    private static void WriteLibraryCompletionOutput(
        ParsedOptions options,
        CliLibraryCompletionResult result,
        IReadOnlyList<string>? folders = null)
    {
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliLibraryCompletionResult));
            return;
        }

        if (folders is not null)
        {
            Console.WriteLine($"library:     {string.Join(", ", folders)}");
        }

        Console.WriteLine($"state:       {result.StatePath}");
        Console.WriteLine($"games:       {result.Total}");
        Console.WriteLine($"unset:       {result.Unset}");
        Console.WriteLine($"playing:     {result.Playing}");
        Console.WriteLine($"completed:   {result.Completed}");
        Console.WriteLine($"abandoned:   {result.Abandoned}");
        if (result.Updated is not null)
        {
            Console.WriteLine($"updated:     {result.Updated}");
        }

        foreach (CliLibraryCompletionEntry entry in result.Games)
        {
            var completedAt = entry.CompletedAtUtc.Length == 0 ? string.Empty : $" completedAt={entry.CompletedAtUtc}";
            Console.WriteLine($"[{entry.Status}] {entry.GameName}{completedAt} {entry.Path}");
        }
    }

    private static LibraryCompletionStatus? ParseCompletionStatus(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
        {
            return null;
        }

        return Enum.TryParse(normalized, ignoreCase: true, out LibraryCompletionStatus status)
               && Enum.IsDefined(status)
            ? status
            : null;
    }

    private static int PatchCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "patch needs a subcommand: list, enable, disable, import, inspect, scan, or verify.",
                nameof(args));
        }

        if (string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            var rewritten = new string[args.Length + 1];
            rewritten[0] = "disc";
            rewritten[1] = "patch";
            rewritten[2] = "inspect";
            Array.Copy(args, 2, rewritten, 3, args.Length - 2);
            return DiscPatchInspectCommand(rewritten);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        string patchDirectory = GamePatchStore.ResolveDirectory(options.Get("--patch-dir"));
        var json = options.Json;
        if (string.Equals(args[1], "list", StringComparison.OrdinalIgnoreCase))
        {
            return PatchListCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "enable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[1], "disable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[1], "remove", StringComparison.OrdinalIgnoreCase))
        {
            return PatchToggleCommand(args, options, patchDirectory, json, args[1]);
        }

        if (string.Equals(args[1], "import", StringComparison.OrdinalIgnoreCase))
        {
            return PatchImportCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "scan", StringComparison.OrdinalIgnoreCase))
        {
            return PatchScanCommand(args, options, patchDirectory, json);
        }

        if (string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            return PatchVerifyCommand(args, options, patchDirectory, json);
        }

        throw new ArgumentException($"Unknown patch subcommand '{args[1]}'.", nameof(args));
    }

    private static int PatchListCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        var entries = new List<CliGamePatchEntry>();
        var warnings = new List<string>();
        var errors = new List<string>();
        var setHash = string.Empty;
        if (gameId is not null)
        {
            GamePatchResolution resolution = GamePatchStore.Resolve(
                patchDirectory,
                gameId,
                verifyFiles: HasFlag(args, "--verify"));
            warnings.AddRange(resolution.Warnings);
            errors.AddRange(resolution.Errors);
            setHash = GamePatchStore.ComputeSetHash(resolution.Entries);
            entries.AddRange(resolution.Entries.Select(ToCliGamePatchEntry));
        }
        else
        {
            IEnumerable<string> documents = Directory.Exists(patchDirectory)
                ? Directory
                    .EnumerateFiles(patchDirectory, "*.json", SearchOption.TopDirectoryOnly)
                    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                : [];
            foreach (string documentPath in documents)
            {
                var documentGame = Path.GetFileNameWithoutExtension(documentPath);
                GamePatchDocument document = GamePatchStore.Load(patchDirectory, documentGame);
                foreach (GamePatchEntry entry in document.Patches)
                {
                    GamePatchEntry copy = entry.Clone();
                    copy.Origin = string.Equals(
                        GamePatchStore.NormalizeGameId(documentGame),
                        "global",
                        StringComparison.Ordinal)
                        ? "global"
                        : "game";
                    entries.Add(ToCliGamePatchEntry(copy));
                }
            }
        }

        var result = new CliGamePatchListResult(
            Ok: errors.Count == 0,
            GameId: gameId,
            PatchDirectory: patchDirectory,
            PatchSetHash: setHash,
            Patches: entries,
            Warnings: warnings,
            Errors: errors);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchListResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"patch directory: {patchDirectory}");
        if (gameId is not null)
        {
            Console.WriteLine($"game:            {gameId}");
            Console.WriteLine($"patch set:       {(setHash.Length == 0 ? "(none)" : setHash)}");
        }

        if (entries.Count == 0)
        {
            Console.WriteLine("No patch entries.");
        }
        else
        {
            Console.WriteLine($"{"enabled",-7} {"order",5} {"format",-8} {"origin",-6} id           name");
            foreach (CliGamePatchEntry entry in entries)
            {
                Console.WriteLine(
                    $"{(entry.Enabled ? "yes" : "no"),-7} {entry.Order,5} "
                    + $"{entry.Format,-8} {entry.Origin,-6} {entry.Id,-12} {entry.Name}");
            }
        }

        foreach (var warning in warnings)
        {
            Console.WriteLine($"warning: {warning}");
        }

        foreach (var error in errors)
        {
            Console.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    private static int PatchToggleCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json,
        string subcommand)
    {
        var entryId = options.Positional
            ?? throw new ArgumentException($"patch {subcommand} needs an entry ID.", nameof(args));
        var global = HasFlag(args, "--global");
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (!global && gameId is null)
        {
            throw new ArgumentException(
                $"patch {subcommand} needs --game <gameId|disc> or --global.",
                nameof(args));
        }

        var removed = string.Equals(subcommand, "remove", StringComparison.OrdinalIgnoreCase);
        var enabled = string.Equals(subcommand, "enable", StringComparison.OrdinalIgnoreCase);
        bool updated;
        if (removed)
        {
            updated = GamePatchStore.Remove(
                patchDirectory,
                global ? string.Empty : gameId!,
                entryId,
                global);
        }
        else
        {
            updated = GamePatchStore.SetEnabled(
                patchDirectory,
                global ? string.Empty : gameId!,
                entryId,
                enabled,
                global);
        }

        if (!updated)
        {
            throw new InvalidDataException($"Patch entry '{entryId}' was not found.");
        }

        var documentGame = global ? string.Empty : gameId!;
        string setHash = global
            ? GamePatchStore.ComputeSetHash([.. GamePatchStore.Load(patchDirectory, null).Patches])
            : GamePatchStore.ComputeSetHash(
                GamePatchStore.Resolve(patchDirectory, documentGame).Entries);
        var result = new CliGamePatchActionResult(
            Ok: true,
            GameId: global ? "global" : documentGame,
            EntryId: entryId,
            Enabled: enabled && !removed,
            Removed: removed,
            PatchSetHash: setHash);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchActionResult));
            return 0;
        }

        var action = removed ? "removed" : enabled ? "enabled" : "disabled";
        Console.WriteLine($"patch {entryId} {action} for {result.GameId}.");
        if (setHash.Length > 0)
        {
            Console.WriteLine($"patch set: {setHash}");
        }

        return 0;
    }

    private static int PatchImportCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        var patchPath = options.Positional
            ?? throw new ArgumentException("patch import needs a patch file path.", nameof(args));
        var global = HasFlag(args, "--global");
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (!global && gameId is null)
        {
            throw new ArgumentException(
                "patch import needs --game <gameId|disc> or --global.",
                nameof(options));
        }

        var games = new List<string>();
        var gamesOption = options.Get("--games");
        if (!string.IsNullOrWhiteSpace(gamesOption))
        {
            foreach (var value in gamesOption.Split(
                         [',', ';'],
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                games.Add(value);
            }
        }

        int? order = options.Get("--order") is null ? null : options.GetInt("--order", 0);
        GamePatchEntry entry = GamePatchStore.Import(
            patchDirectory,
            patchPath,
            global ? null : gameId,
            new GamePatchImportOptions
            {
                Name = options.Get("--name"),
                Group = options.Get("--group"),
                Author = options.Get("--author"),
                Notes = options.Get("--notes"),
                Enabled = HasFlag(args, "--enable"),
                Order = order,
                Games = games,
                ExpectedSha256 = options.Get("--sha256"),
            });
        entry.Origin = global ? "global" : "game";
        var detail = ToCliGamePatchEntry(entry);
        var result = new CliGamePatchImportResult(
            Ok: true,
            GameId: global ? "global" : gameId!,
            Entry: detail,
            Document: GamePatchStore.ResolveDocumentPath(patchDirectory, global ? null : gameId),
            PatchDirectory: patchDirectory);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchImportResult));
            return 0;
        }

        Console.WriteLine($"imported {detail.Name} as {detail.Id}.");
        Console.WriteLine($"file:     {detail.File}");
        Console.WriteLine($"sha256:   {detail.Sha256}");
        Console.WriteLine($"document: {result.Document}");
        Console.WriteLine(detail.Enabled ? "The patch is enabled." : "The patch is disabled.");
        return 0;
    }

    private static int PatchScanCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string directory = options.Positional is null
            ? patchDirectory
            : GamePatchStore.ResolveDirectory(options.Positional);
        IReadOnlyList<GamePatchScanItem> items = GamePatchStore.Scan(
            directory,
            recursive: !HasFlag(args, "--no-recursive"));
        if (HasFlag(args, "--import"))
        {
            var global = HasFlag(args, "--global");
            string? gameId = ResolveGameIdValue(options.Get("--game"));
            if (!global && gameId is null)
            {
                throw new ArgumentException(
                    "patch scan --import needs --game <gameId|disc> or --global.",
                    nameof(args));
            }

            foreach (GamePatchScanItem item in items)
            {
                _ = GamePatchStore.Import(
                    patchDirectory,
                    item.Path,
                    global ? null : gameId,
                    new GamePatchImportOptions
                    {
                        Enabled = HasFlag(args, "--enable"),
                    });
            }

            if (!json)
            {
                Console.WriteLine($"Imported {items.Count} patch file(s).");
            }
        }

        var result = new CliGamePatchScanResult(
            Ok: true,
            Directory: Path.GetFullPath(directory),
            Patches: items
                .Select(item => new CliGamePatchScanItem(
                    item.Path,
                    item.Format.ToString().ToLowerInvariant(),
                    item.Bytes,
                    item.Sha256))
                .ToArray());
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchScanResult));
            return 0;
        }

        Console.WriteLine($"directory: {result.Directory}");
        Console.WriteLine($"patches:   {result.Patches.Count}");
        foreach (CliGamePatchScanItem item in result.Patches)
        {
            Console.WriteLine(
                $"{item.Format,-8} {item.Bytes,12} {item.Sha256} {item.Path}");
        }

        return 0;
    }

    private static int PatchVerifyCommand(
        string[] args,
        ParsedOptions options,
        string patchDirectory,
        bool json)
    {
        string? gameId = ResolveGameIdValue(options.Get("--game"));
        if (gameId is null)
        {
            throw new ArgumentException(
                "patch verify needs --game <gameId|disc>.",
                nameof(args));
        }

        var verifyFiles = !HasFlag(args, "--no-files");
        GamePatchResolution resolution = GamePatchStore.Resolve(patchDirectory, gameId, verifyFiles);
        var errors = new List<string>(resolution.Errors);
        var warnings = new List<string>(resolution.Warnings);
        var sourcePath = options.Get("--source");
        string? sourceSha = null;
        string? targetSha = null;
        long? sourceBytes = null;
        long? targetBytes = null;
        var setHash = GamePatchStore.ComputeSetHash(resolution.Entries);
        if (!string.IsNullOrWhiteSpace(sourcePath))
        {
            using IDiscSource disc = DiscImageFactory.Open(sourcePath);
            sourceSha = DiscContentHash.Compute(disc);
            sourceBytes = (long)disc.SectorCount * disc.SectorSize;
            if (errors.Count == 0)
            {
                try
                {
                    GamePatchApplyResult? applied = GamePatchSet.Apply(
                        disc,
                        patchDirectory,
                        resolution.Entries,
                        verifyFiles);
                    if (applied is null)
                    {
                        targetSha = sourceSha;
                        targetBytes = sourceBytes;
                    }
                    else
                    {
                        setHash = applied.PatchSetHash;
                        targetSha = DiscContentHash.Compute(applied.Disc);
                        targetBytes = (long)applied.Disc.SectorCount * applied.Disc.SectorSize;
                        applied.Disc.Dispose();
                    }
                }
                catch (DiscPatchException exception)
                {
                    errors.Add(exception.Message);
                }
            }
        }

        var entryResults = resolution.Entries
            .Select(entry =>
            {
                GamePatchVerification verification = GamePatchStore.Verify(patchDirectory, entry);
                return new CliGamePatchVerificationItem(
                    verification.Entry.Id,
                    verification.Entry.Name,
                    verification.Exists,
                    verification.HashMatches,
                    verification.Path,
                    verification.Message);
            })
            .ToArray();
        var result = new CliGamePatchVerifyResult(
            Ok: errors.Count == 0,
            GameId: gameId,
            PatchDirectory: patchDirectory,
            PatchSetHash: setHash,
            Source: string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFullPath(sourcePath),
            SourceBytes: sourceBytes,
            TargetBytes: targetBytes,
            SourceSha256: sourceSha,
            TargetSha256: targetSha,
            Entries: entryResults,
            Warnings: warnings,
            Errors: errors);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliGamePatchVerifyResult));
            return result.Ok ? 0 : 1;
        }

        Console.WriteLine($"game:      {gameId}");
        Console.WriteLine($"patches:   {resolution.EnabledEntries.Count} enabled / {resolution.Entries.Count} total");
        Console.WriteLine($"patch set: {(setHash.Length == 0 ? "(none)" : setHash)}");
        foreach (CliGamePatchVerificationItem entry in entryResults)
        {
            Console.WriteLine(
                $"{(entry.HashMatches ? "ok" : "FAIL"),-4} {entry.Id,-12} {entry.Name}");
        }

        if (sourceSha is not null)
        {
            Console.WriteLine($"source:    {sourceSha}");
        }

        if (targetSha is not null)
        {
            Console.WriteLine($"target:    {targetSha}");
        }

        foreach (var warning in warnings)
        {
            Console.WriteLine($"warning: {warning}");
        }

        foreach (var error in errors)
        {
            Console.WriteLine($"error: {error}");
        }

        return result.Ok ? 0 : 1;
    }

    private static GamePatchApplyResult? ApplyGamePatchesForRun(
        IDiscSource disc,
        string gameId,
        string patchDirectory,
        bool gamePatchesDisabled,
        List<string> adHocPatches)
    {
        if (gamePatchesDisabled)
        {
            if (adHocPatches.Count == 0)
            {
                return null;
            }

            if (!DiscPatch.SupportsInMemoryPatch(disc))
            {
                Console.Error.WriteLine(
                    "warning: runtime game patches need a single-track ISO/IMG source; "
                    + "this container was opened unpatched.");
                return null;
            }

            return GamePatchSet.Apply(
                disc,
                patchDirectory,
                [],
                verifyFiles: false,
                adHocPatches);
        }

        GamePatchResolution resolution = GamePatchStore.Resolve(
            patchDirectory,
            gameId,
            verifyFiles: true);
        foreach (var warning in resolution.Warnings)
        {
            Console.Error.WriteLine($"warning: {warning}");
        }

        if (!resolution.IsValid)
        {
            Console.Error.WriteLine(
                "warning: game patches were skipped: " + string.Join(" ", resolution.Errors));
            return null;
        }

        if (resolution.EnabledEntries.Count == 0 && adHocPatches.Count == 0)
        {
            return null;
        }

        if (!DiscPatch.SupportsInMemoryPatch(disc))
        {
            Console.Error.WriteLine(
                "warning: runtime game patches need a single-track ISO/IMG source; "
                + "this container was opened unpatched.");
            return null;
        }

        return GamePatchSet.Apply(
            disc,
            patchDirectory,
            resolution.Entries,
            verifyFiles: true,
            adHocPatches);
    }

    private static string DescribePatchSet(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }

    private static string? ResolveGameIdValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (File.Exists(text))
        {
            using IDiscSource disc = DiscImageFactory.Open(text);
            if (disc.SectorCount < 2)
            {
                throw new ArgumentException(
                    $"The disc '{text}' is too small for a game ID.",
                    nameof(value));
            }

            return GameId.Compute(disc);
        }

        return GamePatchStore.NormalizeGameId(text);
    }

    private static string NormalizePerGameId(string gameId)
    {
        var normalized = gameId.Trim().ToUpperInvariant();
        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static string DescribeSlotScope(string root, SaveStateSlotInfo slot)
    {
        string? slotDirectory = Path.GetDirectoryName(Path.GetFullPath(slot.StatePath));
        if (string.IsNullOrWhiteSpace(slotDirectory))
        {
            return "root";
        }

        string relative = Path.GetRelativePath(Path.GetFullPath(root), slotDirectory);
        return string.IsNullOrWhiteSpace(relative) || string.Equals(relative, ".", StringComparison.Ordinal)
            ? "root"
            : relative.Replace('\\', '/');
    }

    private static CliGamePatchEntry ToCliGamePatchEntry(GamePatchEntry entry)
    {
        return new CliGamePatchEntry(
            Id: entry.Id,
            Name: entry.Name,
            Group: entry.Group,
            Author: entry.Author,
            Notes: entry.Notes,
            File: entry.File,
            Format: entry.Format.ToString().ToLowerInvariant(),
            Sha256: entry.Sha256,
            SourceSha256: string.IsNullOrEmpty(entry.SourceSha256) ? null : entry.SourceSha256,
            TargetSha256: string.IsNullOrEmpty(entry.TargetSha256) ? null : entry.TargetSha256,
            Enabled: entry.Enabled,
            Order: entry.Order,
            Games: [.. entry.Games],
            Origin: entry.Origin);
    }

    private static int DiscPatchCommand(string[] args)
    {
        if (args.Length >= 3
            && string.Equals(args[2], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            return DiscPatchInspectCommand(args);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var sourcePath = options.Positional
            ?? throw new ArgumentException("disc patch needs a source ISO/BIN/IMG/CHD path.", nameof(args));
        var patchPath = options.Get("--patch")
            ?? throw new ArgumentException("disc patch needs --patch <ips|bps|xdelta3>.", nameof(args));
        var outputPath = options.Get("--out")
            ?? throw new ArgumentException("disc patch needs --out <patched-image>.", nameof(args));

        DiscPatchResult result = DiscPatch.Apply(
            sourcePath,
            patchPath,
            outputPath,
            options.Get("--source-sha256"),
            options.Get("--target-sha256"),
            options.Get("--chd-parent"));
        var patchResult = new CliDiscPatchResult(
            Ok: true,
            Source: Path.GetFullPath(sourcePath),
            Patch: Path.GetFullPath(patchPath),
            Output: Path.GetFullPath(outputPath),
            Format: result.Format.ToString().ToLowerInvariant(),
            SourceBytes: result.SourceBytes,
            TargetBytes: result.TargetBytes,
            SourceSha256: result.SourceSha256,
            TargetSha256: result.TargetSha256,
            SourceCrc32: result.SourceCrc32,
            TargetCrc32: result.TargetCrc32,
            PatchCrc32: result.PatchCrc32,
            SecondaryCompressor: result.SecondaryCompressor,
            WindowCount: result.WindowCount,
            ApplicationHeader: result.ApplicationHeader,
            DeclaredSourceSha256: result.DeclaredSourceSha256,
            DeclaredTargetSha256: result.DeclaredTargetSha256,
            OutputBytes: result.OutputBytes,
            OutputSha256: result.OutputSha256);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                patchResult,
                CliJsonContext.Default.CliDiscPatchResult));
        }
        else
        {
            Console.WriteLine($"format:  {patchResult.Format}");
            Console.WriteLine($"source:  {patchResult.Source}");
            Console.WriteLine($"patch:   {patchResult.Patch}");
            Console.WriteLine($"output:  {patchResult.Output}");
            Console.WriteLine($"bytes:   {patchResult.SourceBytes} -> {patchResult.TargetBytes}");
            Console.WriteLine($"sha256:  {patchResult.SourceSha256} -> {patchResult.TargetSha256}");
            if (patchResult.OutputSha256 is { } outputSha
                && !string.Equals(outputSha, patchResult.TargetSha256, StringComparison.Ordinal))
            {
                Console.WriteLine($"output:  {patchResult.OutputBytes} bytes, sha256 {outputSha}");
            }

            if (patchResult.SourceCrc32 is { } sourceCrc && patchResult.TargetCrc32 is { } targetCrc)
            {
                Console.WriteLine($"crc32:   0x{sourceCrc:x8} -> 0x{targetCrc:x8}");
            }

            if (patchResult.PatchCrc32 is { } patchCrc)
            {
                Console.WriteLine($"patch crc32: 0x{patchCrc:x8}");
            }

            if (patchResult.SecondaryCompressor is { } secondary)
            {
                Console.WriteLine($"secondary: {secondary}");
            }

            if (patchResult.WindowCount > 0)
            {
                Console.WriteLine($"windows: {patchResult.WindowCount}");
            }

            if (!string.IsNullOrEmpty(patchResult.ApplicationHeader))
            {
                Console.WriteLine($"app header: {patchResult.ApplicationHeader}");
            }

            if (!string.IsNullOrEmpty(patchResult.DeclaredSourceSha256))
            {
                Console.WriteLine($"declared source sha256: {patchResult.DeclaredSourceSha256}");
            }

            if (!string.IsNullOrEmpty(patchResult.DeclaredTargetSha256))
            {
                Console.WriteLine($"declared target sha256: {patchResult.DeclaredTargetSha256}");
            }
        }

        return 0;
    }

    private static int DiscPatchInspectCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 3);
        var patchPath = options.Positional
            ?? throw new ArgumentException("disc patch inspect needs a patch path.", nameof(args));
        var sourcePath = options.Get("--source");
        DiscPatchInfo info = DiscPatch.Inspect(patchPath, sourcePath, options.Get("--chd-parent"));
        var result = new CliDiscPatchInfo(
            Ok: true,
            Patch: Path.GetFullPath(patchPath),
            Source: sourcePath is null ? null : Path.GetFullPath(sourcePath),
            Format: info.Format.ToString().ToLowerInvariant(),
            PatchBytes: info.PatchBytes,
            SourceBytes: info.SourceBytes,
            TargetBytes: info.TargetBytes,
            SourceCrc32: info.SourceCrc32,
            TargetCrc32: info.TargetCrc32,
            PatchCrc32: info.PatchCrc32,
            SecondaryCompressor: info.SecondaryCompressor,
            ApplicationHeader: info.ApplicationHeader,
            SourceName: info.SourceName,
            TargetName: info.TargetName,
            SourceSha256: info.SourceSha256,
            TargetSha256: info.TargetSha256,
            WindowCount: info.WindowCount,
            SourceSizeMatches: info.SourceSizeMatches,
            Note: info.Note);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliDiscPatchInfo));
            return 0;
        }

        Console.WriteLine($"format:    {result.Format}");
        Console.WriteLine($"patch:     {result.Patch}");
        Console.WriteLine($"bytes:     {result.PatchBytes}");
        if (result.Source is not null)
        {
            Console.WriteLine($"source:    {result.Source}");
        }

        if (result.SourceBytes is { } sourceBytes)
        {
            Console.WriteLine($"source bytes: {sourceBytes}");
        }

        if (result.TargetBytes is { } targetBytes)
        {
            Console.WriteLine($"target bytes: {targetBytes}");
        }

        if (result.WindowCount > 0)
        {
            Console.WriteLine($"windows:   {result.WindowCount}");
        }

        if (result.SecondaryCompressor is not null)
        {
            Console.WriteLine($"secondary: {result.SecondaryCompressor}");
        }

        if (result.SourceName is not null)
        {
            Console.WriteLine($"source name: {result.SourceName}");
        }

        if (result.TargetName is not null)
        {
            Console.WriteLine($"target name: {result.TargetName}");
        }

        if (result.SourceSha256 is not null)
        {
            Console.WriteLine($"source sha256: {result.SourceSha256}");
        }

        if (result.TargetSha256 is not null)
        {
            Console.WriteLine($"target sha256: {result.TargetSha256}");
        }

        if (result.SourceCrc32 is { } sourceCrc)
        {
            Console.WriteLine($"source crc32: 0x{sourceCrc:x8}");
        }

        if (result.TargetCrc32 is { } targetCrc)
        {
            Console.WriteLine($"target crc32: 0x{targetCrc:x8}");
        }

        if (result.PatchCrc32 is { } patchCrc)
        {
            Console.WriteLine($"patch crc32: 0x{patchCrc:x8}");
        }

        if (result.SourceSizeMatches is { } matches)
        {
            Console.WriteLine($"source matches: {(matches ? "yes" : "no")}");
        }

        if (!string.IsNullOrEmpty(result.ApplicationHeader))
        {
            Console.WriteLine($"app header: {result.ApplicationHeader}");
        }

        if (!string.IsNullOrEmpty(result.Note))
        {
            Console.WriteLine($"note:      {result.Note}");
        }

        return 0;
    }

    private static int DiscCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException("disc needs the 'patch', 'convert', 'dump', 'tracks', 'verify', or 'playlist' subcommand.", nameof(args));
        }

        if (string.Equals(args[1], "patch", StringComparison.OrdinalIgnoreCase))
        {
            return DiscPatchCommand(args);
        }

        if (string.Equals(args[1], "playlist", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var playlistPath = options.Positional
                ?? throw new ArgumentException("disc playlist needs an M3U path.", nameof(args));
            DiscPlaylist playlist = DiscPlaylist.Load(playlistPath);
            var entries = new List<CliDiscPlaylistEntry>(playlist.Count);
            for (var i = 0; i < playlist.Count; i++)
            {
                DiscPlaylistEntry entry = playlist.Entries[i];
                entries.Add(new CliDiscPlaylistEntry(i, entry.Path, entry.Title, entry.DisplayName));
            }

            var result = new CliDiscPlaylistResult(
                true,
                playlist.SourcePath,
                playlist.CurrentIndex,
                playlist.Count,
                entries);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscPlaylistResult));
            }
            else
            {
                Console.WriteLine($"path:    {playlist.SourcePath}");
                Console.WriteLine($"entries: {playlist.Count}");
                foreach (CliDiscPlaylistEntry entry in entries)
                {
                    var marker = entry.Index == playlist.CurrentIndex ? "*" : " ";
                    Console.WriteLine($"{marker} {entry.Index}: {entry.DisplayName} -> {entry.Path}");
                }
            }

            return 0;
        }

        if (string.Equals(args[1], "verify", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var verifyPath = options.Positional ?? throw new ArgumentException("disc verify needs a disc path.", nameof(args));
            if (!options.Json)
            {
                Console.Error.WriteLine($"Opening {verifyPath}...");
            }

            using IDiscSource source = DiscImageFactory.Open(verifyPath);
            int totalSectors = source is ITrackedDiscSource trackedSource
                ? trackedSource.TotalSectorCount
                : source.SectorCount;
            if (!options.Json)
            {
                Console.Error.WriteLine(
                    $"Verifying {totalSectors} sectors (data and audio). This can take several minutes on a physical disc.");
            }

            var progressClock = Stopwatch.StartNew();
            long lastProgressMs = -1000;
            Action<DiscVerificationProgress>? progress = options.Json
                ? null
                : value =>
                {
                    long now = progressClock.ElapsedMilliseconds;
                    if (value.SectorsVerified != 0
                        && value.SectorsVerified != value.TotalSectors
                        && now - lastProgressMs < 1000)
                    {
                        return;
                    }

                    lastProgressMs = now;
                    int percent = value.TotalSectors > 0
                        ? (int)Math.Min(100, ((long)value.SectorsVerified * 100) / value.TotalSectors)
                        : 0;
                    string track = value.TrackNumber > 0
                        ? $", track {value.TrackNumber}/{value.TrackCount}"
                        : string.Empty;
                    Console.Error.WriteLine(
                        $"verified {value.SectorsVerified}/{value.TotalSectors} sectors "
                        + $"({percent}%{track}, {value.BytesVerified / (1024d * 1024d):0.0} MiB)");
                };
            DiscVerificationResult verification = DiscVerifier.Verify(
                source,
                options.GetInt("--max-errors", 32),
                progress);
            var datPath = options.Get("--dat");
            CliDiscDatResult? datResult = null;
            if (datPath is not null)
            {
                RedumpDat dat = RedumpDat.Load(datPath);
                DiscDatResult match = DiscHealth.Verify(source, dat);
                datResult = new CliDiscDatResult(
                    Path.GetFullPath(datPath),
                    match.KnownDump,
                    match.GameName,
                    match.MatchedTracks,
                    match.Tracks
                        .Select(track => new CliDatTrackResult(
                            track.Track,
                            track.Size,
                            track.Crc32,
                            track.Md5,
                            track.Sha1,
                            track.Matched,
                            track.Game,
                            track.Rom))
                        .ToArray());
            }

            var result = new CliDiscVerifyResult(
                verification.Ok,
                verifyPath,
                verification.Sectors,
                verification.SectorsVerified,
                verification.Tracks,
                verification.BytesVerified,
                $"0x{verification.Hash:x16}",
                verification.Errors,
                datResult);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscVerifyResult));
            }
            else
            {
                Console.WriteLine($"path:        {result.Path}");
                Console.WriteLine($"ok:          {result.Ok}");
                Console.WriteLine($"sectors:     {result.SectorsVerified}/{result.Sectors}");
                Console.WriteLine($"tracks:      {result.Tracks}");
                Console.WriteLine($"bytes:       {result.BytesVerified}");
                Console.WriteLine($"hash:        {result.Hash}");
                foreach (var error in result.Errors)
                {
                    Console.WriteLine($"error:       {error}");
                }

                if (result.Dat is not null)
                {
                    Console.WriteLine(
                        $"dat:         {(result.Dat.KnownDump ? "match" : "no match")}"
                        + (result.Dat.GameName.Length == 0 ? string.Empty : $" {result.Dat.GameName}"));
                    Console.WriteLine($"dat tracks:  {result.Dat.MatchedTracks}/{result.Dat.Tracks.Count}");
                    foreach (CliDatTrackResult track in result.Dat.Tracks)
                    {
                        Console.WriteLine(
                            $"  track {track.Track}: {(track.Matched ? "match" : "no match")} "
                            + $"{track.Size} bytes crc={track.Crc32} md5={track.Md5} sha1={track.Sha1}");
                    }
                }
            }

            return result.Ok && (result.Dat is null || result.Dat.KnownDump) ? 0 : 1;
        }

        if (string.Equals(args[1], "convert", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var convertSourcePath = options.Positional
                ?? throw new ArgumentException("disc convert needs a source disc path.", nameof(args));
            var convertOutputPath = options.Get("--out")
                ?? throw new ArgumentException("disc convert needs --out <path>.", nameof(args));
            DiscImageFormat format;
            var formatOption = options.Get("--format");
            if (formatOption is not null)
            {
                if (!DiscImageWriter.TryParseFormat(formatOption, out format))
                {
                    throw new ArgumentException(
                        $"Unknown disc format '{formatOption}'. Supported: iso, bin, cue, chd.",
                        nameof(args));
                }
            }
            else if (!DiscImageWriter.TryInferFormat(convertOutputPath, out format))
            {
                throw new ArgumentException(
                    "disc convert needs --format iso|bin|cue|chd or a .iso/.bin/.cue/.chd output path.",
                    nameof(args));
            }

            if (format == DiscImageFormat.Cue)
            {
                string companionBin = Path.ChangeExtension(convertOutputPath, ".bin");
                if (string.Equals(
                        Path.GetFullPath(companionBin),
                        Path.GetFullPath(convertSourcePath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        "A CUE conversion would overwrite the source image with its companion BIN; choose a different output name.",
                        nameof(args));
                }
            }

            using IDiscSource convertSource = DiscImageFactory.Open(convertSourcePath);
            var sourceHash = GameId.Compute(convertSource);
            int sectors = DiscImageWriter.Write(convertSource, convertOutputPath, format);
            using IDiscSource converted = DiscImageFactory.Open(convertOutputPath);
            var outputHash = GameId.Compute(converted);
            var convertResult = new CliDiscConvertResult(
                string.Equals(sourceHash, outputHash, StringComparison.OrdinalIgnoreCase),
                convertSourcePath,
                convertOutputPath,
                format.ToString().ToLowerInvariant(),
                sectors,
                (long)sectors * IsoImage.SectorBytes,
                sourceHash,
                outputHash);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    convertResult,
                    CliJsonContext.Default.CliDiscConvertResult));
            }
            else
            {
                Console.WriteLine($"source:      {convertResult.Source}");
                Console.WriteLine($"output:      {convertResult.Output}");
                Console.WriteLine($"format:      {convertResult.Format}");
                Console.WriteLine($"sectors:     {convertResult.Sectors}");
                Console.WriteLine($"bytes:       {convertResult.Bytes}");
                Console.WriteLine($"source hash: {convertResult.SourceHash}");
                Console.WriteLine($"output hash: {convertResult.OutputHash}");
                Console.WriteLine($"ok:          {convertResult.Ok}");
            }

            return convertResult.Ok ? 0 : 1;
        }

        if (string.Equals(args[1], "tracks", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var trackPath = options.Positional ?? throw new ArgumentException("disc tracks needs a disc path.", nameof(args));
            using IDiscSource source = DiscImageFactory.Open(trackPath);
            var format = Path.GetExtension(trackPath).TrimStart('.').ToLowerInvariant();
            var tracks = new List<CliDiscTrackResult>();
            if (source is ITrackedDiscSource tracked)
            {
                foreach (DiscTrack track in tracked.Tracks)
                {
                    tracks.Add(new CliDiscTrackResult(
                        track.Number,
                        track.IsAudio ? "audio" : "data",
                        (long)track.SectorSize * track.SectorCount,
                        track.SectorCount,
                        track.StartLba,
                        track.PayloadOffset));
                }
            }
            else
            {
                tracks.Add(new CliDiscTrackResult(
                    1,
                    "data",
                    (long)source.SectorSize * source.SectorCount,
                    source.SectorCount,
                    0,
                    0));
            }

            if (options.Json)
            {
                var result = new CliDiscTracksResult(
                    true,
                    trackPath,
                    tracks);
                Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliDiscTracksResult));
                return 0;
            }

            foreach (CliDiscTrackResult track in tracks)
            {
                Console.WriteLine(
                    $"track {track.Number}: type={track.Type} format={(format.Length == 0 ? "raw" : format)} "
                    + $"dataSize={track.DataSize} frames={track.Frames} start={track.Start} payload={track.PayloadOffset}");
            }

            return 0;
        }

        if (string.Equals(args[1], "audio", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions options = Parse(args, startIndex: 2);
            var audioPath = options.Positional
                ?? throw new ArgumentException("disc audio needs a disc path.", nameof(args));
            string? trackOption = options.Get("--track");
            int? requestedTrack = string.IsNullOrWhiteSpace(trackOption)
                ? null
                : options.GetInt("--track", 1);
            var wavPath = options.Get("--out")
                ?? throw new ArgumentException("disc audio needs --out <path.wav>.", nameof(args));
            using IDiscSource source = DiscImageFactory.Open(audioPath);
            if (source is not ITrackedDiscSource tracked)
            {
                throw new ArgumentException("The disc has no native track table.", nameof(args));
            }

            DiscTrack? track = requestedTrack is { } number
                ? tracked.Tracks.FirstOrDefault(candidate => candidate.Number == number)
                : tracked.Tracks.FirstOrDefault(candidate => candidate.IsAudio);
            if (track is null && requestedTrack is { } missing)
            {
                throw new ArgumentException($"Track {missing} was not found.", nameof(args));
            }

            if (track is null)
            {
                throw new ArgumentException(
                    "The disc has no CD-DA tracks. This is a data-only disc; "
                    + "use `disc tracks` to list its tracks, or insert an audio CD or mixed-mode disc.",
                    nameof(args));
            }

            if (!track.IsAudio)
            {
                string audioTracks = string.Join(
                    ", ",
                    tracked.Tracks.Where(candidate => candidate.IsAudio).Select(candidate => candidate.Number));
                throw new ArgumentException(
                    $"Track {track.Number} is a data track, not CD-DA."
                    + (audioTracks.Length == 0
                        ? " This disc has no audio tracks."
                        : $" Audio tracks: {audioTracks}."),
                    nameof(args));
            }

            if (!options.Json)
            {
                Console.Error.WriteLine(
                    $"Extracting track {track.Number}: {track.SectorCount} sectors "
                    + $"({track.SectorCount / 75d:0.0}s) to {wavPath}...");
            }

            var audioBuffer = new byte[track.SectorSize];
            long bytes = 0;
            using (var writer = new Pcm16WavWriter(wavPath, EmulatorConstants.SoundClock))
            {
                for (var index = 0; index < track.SectorCount; index++)
                {
                    int read = tracked.ReadTrackSector(track.StartLba + index, audioBuffer);
                    if (read <= 0)
                    {
                        throw new DiscImageException(
                            $"Track {track.Number} sector {index} returned no audio data.");
                    }

                    writer.Write(MemoryMarshal.Cast<byte, short>(audioBuffer.AsSpan(0, read)));
                    bytes += read;
                }
            }

            var result = new CliDiscAudioResult(
                true,
                audioPath,
                track.Number,
                track.SectorCount,
                bytes,
                wavPath);
            if (options.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    result,
                    CliJsonContext.Default.CliDiscAudioResult));
            }
            else
            {
                Console.WriteLine(
                    $"wrote track {track.Number}: {track.SectorCount} sectors, "
                    + $"{bytes} bytes, {track.SectorCount / 75d:0.0}s to {wavPath}");
            }

            return 0;
        }

        if (!string.Equals(args[1], "dump", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("disc needs the 'audio', 'convert', 'dump', 'tracks', 'verify', or 'playlist' subcommand.", nameof(args));
        }

        ParsedOptions dumpOptions = Parse(args, startIndex: 2);
        var path = dumpOptions.Positional ?? throw new ArgumentException("disc dump needs a disc path.", nameof(args));
        var sector = dumpOptions.GetInt("--sector", 0);
        var count = dumpOptions.GetInt("--count", 1);
        var output = dumpOptions.Get("--out") ?? throw new ArgumentException("disc dump needs --out <path>.", nameof(args));
        using IDiscSource disc = DiscImageFactory.Open(path);
        var buffer = new byte[2048 * count];
        for (var i = 0; i < count; i++)
        {
            disc.ReadSector(sector + i, buffer.AsSpan(i * 2048, 2048));
        }

        File.WriteAllBytes(output, buffer);
        Console.WriteLine($"wrote {count} sector(s) from LBA {sector} to {output}");
        return 0;
    }

    private static int FsCommand(string[] args)
    {
        if (args.Length < 3)
        {
            throw new ArgumentException(
                "fs needs a subcommand and a disc path: fs list <disc> | fs extract <disc> --out <dir> [--filter <prefix>]", nameof(args));
        }

        var subcommand = args[1];
        var discPath = args[2];
        ParsedOptions options = Parse(args, startIndex: 3);
        using IDiscSource disc = DiscImageFactory.Open(discPath);
        OperaFileSystem fileSystem;
        try
        {
            fileSystem = OperaFileSystem.Mount(disc);
        }
        catch (InvalidDataException exception)
        {
            Serilog.Log.Debug(
                exception,
                "The 3DO file system in {DiscPath} could not be parsed.",
                discPath);
            throw new InvalidDataException(
                $"Cannot parse the 3DO file system in '{discPath}': {exception.Message}",
                exception);
        }

        if (string.Equals(subcommand, "list", StringComparison.OrdinalIgnoreCase))
        {
            if (options.Json)
            {
                var entries = new List<CliFsListEntry>(fileSystem.Entries.Count);
                foreach (OperaFileEntry entry in fileSystem.Entries)
                {
                    entries.Add(new CliFsListEntry(
                        Path: entry.Path,
                        Directory: entry.IsDirectory,
                        Size: entry.Size,
                        Lba: entry.Lba));
                }

                Console.WriteLine(JsonSerializer.Serialize(
                    new CliFsListResult(true, entries),
                    CliJsonContext.Default.CliFsListResult));
                return 0;
            }

            Console.WriteLine($"volume={fileSystem.Label} entries={fileSystem.Entries.Count}");
            foreach (OperaFileEntry entry in fileSystem.Entries)
            {
                var indent = new string(' ', entry.Path.Count(c => c is '\\' or '/') * 2);
                var kind = entry.IsDirectory ? "[D]" : "[F]";
                Console.WriteLine($"{indent}{kind} {entry.Name} {entry.Size} lba={entry.Lba}");
            }

            return 0;
        }

        if (!string.Equals(subcommand, "extract", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("fs needs the 'list' or 'extract' subcommand.", nameof(args));
        }

        var outputDirectory = options.Get("--out")
            ?? throw new ArgumentException("fs extract needs --out <directory>.", nameof(args));
        var filter = options.Get("--filter");
        outputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outputDirectory);
        var buffer = new byte[1 << 20];
        var extracted = 0;
        foreach (OperaFileEntry entry in fileSystem.Entries)
        {
            if (entry.IsDirectory)
            {
                continue;
            }

            var relative = entry.Path.TrimStart('\\', '/').Replace('\\', '/');
            if (filter is not null
                && !relative.StartsWith(filter.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var destination = Path.GetFullPath(Path.Combine(outputDirectory, relative));
            string normalizedOutput = outputDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            StringComparison pathComparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!destination.StartsWith(normalizedOutput + Path.DirectorySeparatorChar, pathComparison)
                && !string.Equals(destination, normalizedOutput, pathComparison))
            {
                throw new InvalidDataException($"The file entry '{entry.Path}' escapes the output directory.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using (FileStream output = File.Create(destination))
            {
                long offset = 0;
                int read;
                while ((read = fileSystem.ReadFile(entry, offset, buffer)) > 0)
                {
                    output.Write(buffer, 0, read);
                    offset += read;
                }
            }

            extracted++;
            if (!options.Json)
            {
                Console.WriteLine($"{relative} {entry.Size} bytes");
            }
        }

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliFsExtractResult(true, extracted, outputDirectory),
                CliJsonContext.Default.CliFsExtractResult));
        }

        return 0;
    }

    private static int Bios(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException("bios needs the 'info', 'list', 'scan', or 'select' subcommand.", nameof(args));
        }

        return args[1].ToLowerInvariant() switch
        {
            "info" => BiosInfo(args),
            "list" => BiosList(args),
            "scan" => BiosList(args),
            "discover" => BiosDiscover(args),
            "select" => BiosSelect(args),
            _ => throw new ArgumentException(
                $"Unknown bios subcommand '{args[1]}'. Supported: info, list, scan, discover, select.",
                nameof(args)),
        };
    }

    private static int BiosInfo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("bios info needs a path.", nameof(args));
        var bios2Path = options.Get("--bios2");
        BiosProfile profile = BiosLibrary.Describe(path);
        BiosImage? image = profile.IsPrimary ? BiosImage.Load(path, bios2Path) : null;
        var result = new CliBiosInfoResult(
            Ok: true,
            Path: path,
            Size: checked((int)profile.Size),
            Md5: profile.Md5,
            Anvil: profile.IsAnvil,
            AnvilKind: image?.AnvilKind ?? 0,
            Name: profile.Name,
            Kind: profile.Kind.ToString(),
            Territory: profile.Territory.ToString(),
            VideoStandard: profile.VideoStandard.ToString(),
            Region: profile.RegionLabel,
            Kanji: profile.IsKanji,
            Patched: profile.IsPatched,
            RsaDisabled: profile.IsRsaDisabled,
            RsaPatchSites: image?.RsaPatchSites ?? 0,
            Preference: profile.Preference,
            Notes: profile.Notes,
            Md5Bios2: image?.Md5Bios2 ?? string.Empty);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosInfoResult));
        }
        else
        {
            Console.WriteLine($"path:     {result.Path}");
            Console.WriteLine($"size:     {result.Size}");
            Console.WriteLine($"md5:      {result.Md5}");
            Console.WriteLine($"name:     {result.Name}");
            Console.WriteLine($"kind:     {result.Kind}");
            Console.WriteLine($"region:   {result.Region}");
            Console.WriteLine($"kanji:    {result.Kanji}");
            Console.WriteLine($"anvil:    {result.Anvil} (kind {result.AnvilKind})");
            Console.WriteLine($"patched:  {result.Patched}");
            Console.WriteLine($"no rsa:   {result.RsaDisabled} (patch sites {result.RsaPatchSites})");
            Console.WriteLine($"md5 bios2: {result.Md5Bios2}");
            Console.WriteLine($"notes:    {result.Notes}");
        }

        return 0;
    }

    private static int BiosList(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var folder = options.Positional ?? throw new ArgumentException("bios list/scan needs a folder.", nameof(args));
        var recursive = HasFlag(args, "--recursive");
        BiosLibrary library = BiosLibrary.Scan(folder, recursive: recursive);
        var profiles = library.Profiles.Select(CliBiosProfileResult.FromProfile).ToArray();
        var result = new CliBiosScanResult(
            Ok: true,
            Folder: Path.GetFullPath(folder),
            PrimaryCount: library.Primaries.Count,
            SecondaryCount: library.Secondaries.Count,
            ErrorCount: library.Errors.Count,
            Profiles: profiles,
            Errors: library.Errors);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosScanResult));
        }
        else
        {
            Console.WriteLine($"folder:    {result.Folder}");
            Console.WriteLine($"primary:   {result.PrimaryCount}");
            Console.WriteLine($"secondary: {result.SecondaryCount}");
            Console.WriteLine($"errors:    {result.ErrorCount}");
            foreach (CliBiosProfileResult profile in profiles)
            {
                Console.WriteLine(
                    $"{profile.Kind,-9} {profile.Md5}  {profile.Region,-18} {profile.Name}  ({profile.Path})");
                if (profile.Kanji || profile.Anvil || profile.Patched || profile.RsaDisabled)
                {
                    Console.WriteLine(
                        $"          kanji={profile.Kanji} anvil={profile.Anvil} patched={profile.Patched} noRsa={profile.RsaDisabled}");
                }
            }

            foreach (var error in library.Errors)
            {
                Console.WriteLine($"error: {error}");
            }
        }

        return 0;
    }

    private static int BiosDiscover(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var recursive = HasFlag(args, "--recursive");
        var folder = options.Get("--folder");
        BiosDiscoveryResult discovery = folder is null
            ? BiosDiscovery.DiscoverDefault(recursive)
            : BiosDiscovery.Discover(
                [new BiosDiscoveryLocation(folder, "--folder")],
                recursive);
        CliBiosDiscoveryResult result = CliBiosDiscoveryResult.From(discovery);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliBiosDiscoveryResult));
            return 0;
        }

        foreach (CliBiosDiscoveryFolder discovered in result.Folders)
        {
            if (!discovered.Exists)
            {
                Console.WriteLine($"{discovered.Path} ({discovered.Source}): missing");
                continue;
            }

            Console.WriteLine(
                $"{discovered.Path} ({discovered.Source}): {discovered.PrimaryCount} primary, {discovered.SecondaryCount} secondary");
            foreach (CliBiosProfileResult profile in discovered.Primaries)
            {
                Console.WriteLine(
                    $"  {profile.Kind,-9} {profile.Md5}  {profile.Region,-18} {profile.Name}  ({profile.Path})");
            }

            foreach (var error in discovered.Errors)
            {
                Console.WriteLine($"  error: {error}");
            }
        }

        Console.WriteLine(result.HasBios
            ? $"preferred: {result.PreferredName} ({result.PreferredRegion}) at {result.PreferredPath}"
            : "preferred: none; open File > BIOS or set FIVEDO_BIOS_DIR");
        return 0;
    }

    private static int BiosSelect(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var discPath = options.Positional ?? throw new ArgumentException("bios select needs a disc path.", nameof(args));
        var folder = options.Get("--folder")
            ?? throw new ArgumentException("bios select needs --folder <path>.", nameof(args));
        var recursive = HasFlag(args, "--recursive");
        using IDiscSource disc = DiscImageFactory.Open(discPath);
        var gameId = disc.SectorCount >= 2 ? GameId.Compute(disc) : string.Empty;
        GameRecord? record = gameId.Length == 0 ? null : GameDatabase.Default.FindByChecksum(gameId);
        BiosLibrary library = BiosLibrary.Scan(folder, recursive: recursive);
        BiosSelection selection = library.SelectForGame(
            record,
            new BiosSelectionOptions(
                AllowPatched: HasFlag(args, "--allow-patched"),
                RequireKanji: HasFlag(args, "--require-kanji"),
                PreferAnvil: HasFlag(args, "--prefer-anvil"),
                PreferredMd5: options.Get("--md5"),
                DiscName: discPath,
                AllowUnsignedDiscs: HasFlag(args, "--allow-unsigned-discs")));
        var result = new CliBiosSelectionResult(
            Ok: selection.HasBios,
            GameId: gameId,
            GameName: record?.Name ?? Path.GetFileNameWithoutExtension(discPath),
            Regions: record?.Regions ?? string.Empty,
            Reason: selection.Reason,
            Primary: selection.Primary is null ? null : CliBiosProfileResult.FromProfile(selection.Primary),
            Secondary: selection.Secondary is null ? null : CliBiosProfileResult.FromProfile(selection.Secondary),
            Warnings: library.Errors);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBiosSelectionResult));
        }
        else
        {
            Console.WriteLine($"game:    {result.GameName} ({result.GameId})");
            Console.WriteLine($"regions: {result.Regions}");
            Console.WriteLine($"reason:  {result.Reason}");
            if (result.Primary is not null)
            {
                Console.WriteLine($"primary: {result.Primary.Name} ({result.Primary.Md5})");
                Console.WriteLine($"         {result.Primary.Path}");
            }

            if (result.Secondary is not null)
            {
                Console.WriteLine($"bios2:   {result.Secondary.Name} ({result.Secondary.Md5})");
                Console.WriteLine($"         {result.Secondary.Path}");
            }

            foreach (var warning in result.Warnings)
            {
                Console.WriteLine($"warning: {warning}");
            }
        }

        return selection.HasBios ? 0 : 1;
    }

    private static int State(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "slots", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions slotOptions = Parse(args, startIndex: 2);
            var directory = slotOptions.Positional ?? throw new ArgumentException("state slots needs a directory.", nameof(args));
            var slotCount = slotOptions.GetInt("--count", 10);
            SaveStateLayout.MigrateLegacyLayout(directory);
            IReadOnlyList<SaveStateSlotInfo> slots;
            if (!string.IsNullOrWhiteSpace(slotOptions.Get("--game")))
            {
                string? gameId = ResolveGameIdValue(slotOptions.Get("--game"));
                if (gameId is null)
                {
                    throw new ArgumentException(
                        "--game must be a 3DO game ID or disc path.",
                        nameof(args));
                }

                slots = SaveStateSlotManager.ForGame(directory, gameId, slotCount).List();
            }
            else
            {
                IReadOnlyList<SaveStateSlotManager> managers = SaveStateLayout.EnumerateAllSlotManagers(
                    directory,
                    slotCount);
                slots = managers.Count == 0
                    ? new SaveStateSlotManager(directory, slotCount).List()
                    : managers.SelectMany(manager => manager.List()).ToArray();
            }

            if (slotOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    slots,
                    typeof(IReadOnlyList<SaveStateSlotInfo>),
                    CliHostJsonContext.Default));
            }
            else
            {
                bool filterByGame = !string.IsNullOrWhiteSpace(slotOptions.Get("--game"));
                foreach (SaveStateSlotInfo slot in slots)
                {
                    string scope = filterByGame ? string.Empty : $"[{DescribeSlotScope(directory, slot)}] ";
                    if (!slot.Exists)
                    {
                        Console.WriteLine($"{scope}slot {slot.Slot:D2}: empty");
                        continue;
                    }

                    var savedAt = slot.SavedAtUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "unknown";
                    var name = string.IsNullOrWhiteSpace(slot.GameName) ? "(unnamed)" : slot.GameName;
                    Console.WriteLine(
                        $"{scope}slot {slot.Slot:D2}: {name}  frames={slot.FramesExecuted}  saved={savedAt}  "
                        + $"size={slot.FileSize}{(slot.Error.Length > 0 ? $"  error={slot.Error}" : string.Empty)}");
                }
            }

            return 0;
        }

        if (args.Length >= 2 && string.Equals(args[1], "diff", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions diffOptions = Parse(args, startIndex: 2);
            string[] paths = args.Skip(2)
                .Where(arg => !arg.StartsWith('-'))
                .Take(2)
                .ToArray();
            if (paths.Length != 2)
            {
                throw new ArgumentException("state diff needs two state paths.", nameof(args));
            }

            StateDiffResult diff = StateDiff.Compare(paths[0], paths[1]);
            if (diffOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    diff,
                    CliHostJsonContext.Default.StateDiffResult));
            }
            else
            {
                Console.WriteLine($"a: v{diff.VersionA} frames={diff.FramesA} disc={diff.DiscHashA}");
                Console.WriteLine($"b: v{diff.VersionB} frames={diff.FramesB} disc={diff.DiscHashB}");
                Console.WriteLine($"changed: {diff.ChangedSections} of {diff.Sections.Count}");
                foreach (StateSectionDiff section in diff.Sections)
                {
                    if (section.IsSame)
                    {
                        Console.WriteLine(
                            $"  {section.Id:D2} {section.Name,-8} same  {section.LengthA} bytes  hash=0x{section.HashA:x8}");
                        continue;
                    }

                    var location = section.VersionA == 0
                        ? "only in b"
                        : section.VersionB == 0
                            ? "only in a"
                            : $"first={section.FirstDifference} differing={section.DifferingBytes}";
                    Console.WriteLine(
                        $"  {section.Id:D2} {section.Name,-8} DIFF  {section.LengthA}/{section.LengthB} bytes  "
                        + $"hash=0x{section.HashA:x8}/0x{section.HashB:x8}  {location}");
                }
            }

            return 0;
        }

        if (args.Length >= 2 && string.Equals(args[1], "import-4do", StringComparison.OrdinalIgnoreCase))
        {
            return StateImportFourDo(args);
        }

        if (args.Length >= 2 && string.Equals(args[1], "export-4do", StringComparison.OrdinalIgnoreCase))
        {
            return StateExportFourDo(args);
        }

        if (args.Length < 2 || !string.Equals(args[1], "inspect", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "state needs 'inspect <path>', 'diff <a> <b>', 'slots <dir>', "
                + "'import-4do <file> --bios <path>', or 'export-4do <state>'.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("state inspect needs a path.", nameof(args));
        StateInfo info = StateInspector.Read(path);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(info, CliHostJsonContext.Default.StateInfo));
        }
        else
        {
            Console.WriteLine($"version:     {info.Version}");
            Console.WriteLine($"emulator:    {info.EmulatorVersion}");
            Console.WriteLine($"arm clock:   {info.ArmClock}");
            Console.WriteLine($"fix mode:    0x{info.FixMode:x8}");
            Console.WriteLine($"bios md5:    {info.BiosHash}");
            Console.WriteLine($"disc hash:   {info.DiscHash}");
            Console.WriteLine($"frames:      {info.FramesExecuted}");
            Console.WriteLine($"stored:      {info.StoredLength} bytes{(info.Compressed ? " (compressed sections)" : string.Empty)}");
            foreach (StateSectionInfo section in info.Sections)
            {
                Console.WriteLine(
                    $"section {section.Id}: v{section.Version}, {section.PayloadLength} bytes"
                    + (section.Compressed ? $" (stored {section.StoredLength}, compressed)" : string.Empty));
            }
        }

        return 0;
    }

    private static int StateImportFourDo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var input = options.Positional
            ?? throw new ArgumentException("state import-4do needs a .4dosav path.", nameof(args));
        BiosLoadResult bios = LoadBios(
            options.Get("--bios"),
            options.Get("--bios2"),
            options.Get("--bios-auto"),
            game: null,
            discPath: null,
            allowUnsignedDiscs: options.Get("--allow-unsigned-discs") is not null);
        if (bios.Image is null)
        {
            throw new ArgumentException(
                "state import-4do needs --bios <path> or --bios-auto <folder> to build the base state.",
                nameof(args));
        }

        var machine = GameSessionBootstrapper.CreateMachine(EmulatorTuning.Default);
        machine.LoadBios(bios.Image.Bios1.Span, bios.Image.Bios2.Span);
        machine.Reset();
        using var baseState = new MemoryStream();
        machine.SaveState(baseState, compress: false);

        byte[] imported = FourDoStateConverter.Import(
            File.ReadAllBytes(input),
            baseState.ToArray(),
            out IReadOnlyList<string> warnings);
        var output = options.Get("--out") ?? Path.ChangeExtension(input, ".tdos");
        EnsureParentDirectory(output);
        File.WriteAllBytes(output, imported);
        WriteFourDoStateResult(
            new CliFourDoStateResult(true, input, output, imported.LongLength, warnings),
            options.Json);
        return 0;
    }

    private static int StateExportFourDo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var input = options.Positional
            ?? throw new ArgumentException("state export-4do needs a 5DO state path.", nameof(args));
        byte[] exported = FourDoStateConverter.Export(
            File.ReadAllBytes(input),
            out IReadOnlyList<string> warnings);
        var output = options.Get("--out") ?? Path.ChangeExtension(input, ".4dosav");
        EnsureParentDirectory(output);
        File.WriteAllBytes(output, exported);
        WriteFourDoStateResult(
            new CliFourDoStateResult(true, input, output, exported.LongLength, warnings),
            options.Json);
        return 0;
    }

    private static void EnsureParentDirectory(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static void WriteFourDoStateResult(CliFourDoStateResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliFourDoStateResult));
            return;
        }

        Console.WriteLine($"{result.InputPath} -> {result.OutputPath} ({result.Bytes} bytes)");
        foreach (var warning in result.Warnings)
        {
            Console.WriteLine($"note: {warning}");
        }
    }

    private static int CheatSearchCommand(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state")
            ?? throw new ArgumentException("cheat search needs --state <state-file>.", nameof(args));
        RamSearchSize size = ParseRamSearchSize(options.GetInt("--size", 32));
        int alignment = options.GetInt("--alignment", (int)size);
        var scanPath = options.Get("--scan");
        RamSearch search;
        if (scanPath is null)
        {
            search = new RamSearch(size, alignment);
        }
        else
        {
            RamSearchDocument document = JsonSerializer.Deserialize(
                    File.ReadAllText(scanPath),
                    CheatJsonContext.Default.RamSearchDocument)
                ?? throw new InvalidDataException("The RAM-search file is empty.");
            search = RamSearch.FromDocument(document);
        }

        var valueText = options.Get("--value");
        if (scanPath is null && valueText is null)
        {
            throw new ArgumentException("The first RAM scan needs --value <number>.", nameof(args));
        }

        uint value = valueText is null ? 0 : ParseCheatSearchValue(valueText);
        RamSearchComparison comparison = ParseRamSearchComparison(options.Get("--compare") ?? "equal");
        FiveDoMachine machine = new();
        machine.LoadStateFromFile(statePath);
        byte[] snapshot = RamSearch.Snapshot(machine.Memory.Ram, machine.Memory.RamSize);
        IReadOnlyList<RamSearchResult> results = scanPath is null
            ? search.FirstScan(snapshot, value)
            : search.NextScan(snapshot, comparison, value);
        var outputPath = options.Get("--out");
        if (outputPath is not null)
        {
            EnsureParentDirectory(outputPath);
            File.WriteAllText(
                outputPath,
                JsonSerializer.Serialize(search.ToDocument(), CheatJsonContext.Default.RamSearchDocument));
        }

        var entries = results
            .Take(1000)
            .Select(result => new CliRamSearchEntry(
                result.Address,
                result.Value,
                RamSearch.WriteCode(result, search.Size)))
            .ToArray();
        var result = new CliRamSearchResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            ScanInput: scanPath is null ? null : Path.GetFullPath(scanPath),
            ScanOutput: outputPath is null ? null : Path.GetFullPath(outputPath),
            Size: search.Size.ToString().ToLowerInvariant(),
            Alignment: search.Alignment,
            Comparison: comparison.ToString().ToLowerInvariant(),
            Count: results.Count,
            Truncated: search.Truncated,
            Results: entries);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliRamSearchResult));
        }
        else
        {
            Console.WriteLine($"state:  {result.State}");
            Console.WriteLine($"scan:   {result.Size}, alignment {result.Alignment}, {result.Count} result(s)");
            if (result.Truncated)
            {
                Console.WriteLine("note:   the first 100,000 candidates were kept; narrow the scan.");
            }

            foreach (CliRamSearchEntry entry in entries)
            {
                Console.WriteLine($"0x{entry.Address:x8} = 0x{entry.Value:x8}  {entry.WriteCode}");
            }

            if (result.ScanOutput is not null)
            {
                Console.WriteLine($"saved:  {result.ScanOutput}");
            }
        }

        return 0;
    }

    private static int MemoryCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "memory needs read or search.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        var statePath = options.Get("--state")
            ?? throw new ArgumentException("memory needs --state <state-file>.", nameof(args));
        MemoryRegion region = ParseMemoryRegion(options.Get("--region") ?? "all");
        var machine = GameSessionBootstrapper.CreateMachine(EmulatorTuning.Default);
        machine.LoadStateFromFile(statePath);
        MemoryViewerSnapshot snapshot = MemoryViewerSnapshot.Capture(
            machine.Memory.Ram,
            machine.Memory.Layout,
            machine.FramesExecuted,
            machine.Cpu.ProgramCounter);

        return subcommand switch
        {
            "read" => MemoryRead(options, snapshot, statePath, region),
            "search" => MemorySearch(options, snapshot, statePath, region),
            _ => throw new ArgumentException(
                $"Unknown memory command '{subcommand}'. Use read or search.",
                nameof(args)),
        };
    }

    private static int MemoryRead(
        ParsedOptions options,
        MemoryViewerSnapshot snapshot,
        string statePath,
        MemoryRegion region)
    {
        uint address = options.Get("--address") is { } addressText
            ? ParseCheatSearchValue(addressText)
            : 0;
        uint requestedLength = options.Get("--length") is { } lengthText
            ? ParseCheatSearchValue(lengthText)
            : 256;
        int bytesPerRow = options.GetInt("--bytes-per-row", MemoryViewerSnapshot.DefaultBytesPerRow);
        if (bytesPerRow is < 1 or > 64)
        {
            throw new ArgumentException("--bytes-per-row must be between 1 and 64.", nameof(options));
        }

        MemoryRegionInfo info = snapshot.GetRegion(region);
        if (address >= (uint)info.Length)
        {
            throw new ArgumentException(
                $"Address 0x{address:x8} is outside {info.Label} (0x00000000-0x{info.Length - 1:x8}).",
                nameof(options));
        }

        int available = info.Length - (int)address;
        int length = (int)Math.Min((uint)available, Math.Max(requestedLength, 1u));
        int rows = (length + bytesPerRow - 1) / bytesPerRow;
        string dump = snapshot.FormatDump(region, address, rows, bytesPerRow);
        var outputPath = options.Get("--out");
        if (outputPath is not null)
        {
            EnsureParentDirectory(outputPath);
            File.WriteAllText(outputPath, dump + Environment.NewLine);
        }

        var result = new CliMemoryReadResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            Region: FormatMemoryRegion(region),
            Address: address,
            Length: length,
            BytesPerRow: bytesPerRow,
            ProgramCounter: snapshot.ProgramCounter,
            Frame: snapshot.Frame,
            MemoryLayout: MemoryLayout.FormatDescription(snapshot.Layout.Configuration),
            Dump: dump,
            OutputPath: outputPath is null ? null : Path.GetFullPath(outputPath));
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliMemoryReadResult));
            return 0;
        }

        Console.WriteLine($"state:  {result.State}");
        Console.WriteLine($"region: {result.Region}  {result.MemoryLayout}  PC 0x{result.ProgramCounter:x8}  frame {result.Frame}");
        Console.WriteLine(result.Dump);
        if (result.OutputPath is not null)
        {
            Console.WriteLine($"saved:  {result.OutputPath}");
        }

        return 0;
    }

    private static int MemorySearch(
        ParsedOptions options,
        MemoryViewerSnapshot snapshot,
        string statePath,
        MemoryRegion region)
    {
        var valueText = options.Get("--value")
            ?? throw new ArgumentException("memory search needs --value <text-or-number>.", nameof(options));
        MemorySearchKind kind = ParseMemorySearchKind(options.Get("--type") ?? "string");
        bool ignoreCase = options.Get("--ignore-case") is not null;
        int limit = options.GetInt("--limit", MemoryViewerSearch.DefaultLimit);
        if (limit < 1)
        {
            throw new ArgumentException("--limit must be at least 1.", nameof(options));
        }

        IReadOnlyList<MemorySearchMatch> matches = MemoryViewerSearch.Find(
            snapshot,
            region,
            kind,
            valueText,
            ignoreCase,
            limit);
        var entries = matches
            .Select(match => new CliMemoryMatch(
                FormatMemoryRegion(match.Region),
                match.Address,
                match.AbsoluteAddress,
                match.Length,
                match.Preview))
            .ToArray();
        var result = new CliMemorySearchResult(
            Ok: true,
            State: Path.GetFullPath(statePath),
            Region: FormatMemoryRegion(region),
            Type: kind switch
            {
                MemorySearchKind.Text => "string",
                MemorySearchKind.Hex => "hex",
                MemorySearchKind.Byte => "byte",
                MemorySearchKind.Word => "word",
                _ => "dword",
            },
            Query: valueText,
            IgnoreCase: ignoreCase,
            Count: entries.Length,
            Truncated: entries.Length >= limit,
            Results: entries);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                result,
                CliJsonContext.Default.CliMemorySearchResult));
            return 0;
        }

        Console.WriteLine($"state:  {result.State}");
        Console.WriteLine(
            $"search: {result.Region} {result.Type} \"{result.Query}\"  {result.Count} match(es)");
        if (result.Truncated)
        {
            Console.WriteLine($"note:   stopped at the {limit:N0}-match limit; raise --limit to see more.");
        }

        foreach (CliMemoryMatch match in entries)
        {
            Console.WriteLine(
                $"{match.Region,-4}  0x{match.Address:x8} (abs 0x{match.AbsoluteAddress:x8})  {match.Preview}");
        }

        return 0;
    }

    private static MemoryRegion ParseMemoryRegion(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return normalized switch
        {
            "dram" => MemoryRegion.Dram,
            "vram" => MemoryRegion.Vram,
            "all" or "ram" or "cpu" or "ramvram" => MemoryRegion.All,
            _ => throw new ArgumentException(
                $"Unknown memory region '{text}'. Use dram, vram, or all.",
                nameof(text)),
        };
    }

    private static string FormatMemoryRegion(MemoryRegion region)
    {
        return region switch
        {
            MemoryRegion.Dram => "dram",
            MemoryRegion.Vram => "vram",
            _ => "all",
        };
    }

    private static MemorySearchKind ParseMemorySearchKind(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return normalized switch
        {
            "string" or "text" or "ascii" => MemorySearchKind.Text,
            "hex" or "bytes" or "bytepattern" => MemorySearchKind.Hex,
            "8" or "byte" or "u8" => MemorySearchKind.Byte,
            "16" or "word" or "u16" => MemorySearchKind.Word,
            "32" or "dword" or "u32" => MemorySearchKind.Dword,
            _ => throw new ArgumentException(
                $"Unknown memory search type '{text}'. Use string, hex, byte, word, or dword.",
                nameof(text)),
        };
    }

    private static RamSearchSize ParseRamSearchSize(int bits)
    {
        return bits switch
        {
            8 => RamSearchSize.Byte,
            16 => RamSearchSize.Word,
            32 => RamSearchSize.Dword,
            _ => throw new ArgumentException("--size must be 8, 16, or 32.", nameof(bits)),
        };
    }

    private static RamSearchComparison ParseRamSearchComparison(string text)
    {
        var normalized = text.Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        normalized = normalized switch
        {
            "eq" or "==" => nameof(RamSearchComparison.Equal).ToLowerInvariant(),
            "ne" or "!=" => nameof(RamSearchComparison.NotEqual).ToLowerInvariant(),
            "lt" or "<" => nameof(RamSearchComparison.Less).ToLowerInvariant(),
            "le" or "<=" => nameof(RamSearchComparison.LessOrEqual).ToLowerInvariant(),
            "gt" or ">" => nameof(RamSearchComparison.Greater).ToLowerInvariant(),
            "ge" or ">=" => nameof(RamSearchComparison.GreaterOrEqual).ToLowerInvariant(),
            _ => normalized,
        };
        return Enum.TryParse(normalized, ignoreCase: true, out RamSearchComparison comparison)
            && Enum.IsDefined(comparison)
            ? comparison
            : throw new ArgumentException(
                $"Unknown RAM comparison '{text}'. Use equal, not-equal, less, less-or-equal, greater, greater-or-equal, changed, unchanged, increased, or decreased.",
                nameof(text));
    }

    private static uint ParseCheatSearchValue(string text)
    {
        var value = text.Trim();
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return uint.Parse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (value.StartsWith("0d", StringComparison.OrdinalIgnoreCase))
        {
            return uint.Parse(value[2..], NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        return uint.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : uint.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static int CheatCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "cheat needs list, add, enable, disable, remove, import, or export.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        if (string.Equals(subcommand, "search", StringComparison.Ordinal))
        {
            return CheatSearchCommand(args);
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var directory = CheatStore.ResolveDirectory(options.Get("--dir"));
        var gameId = options.Get("--game");
        if (string.IsNullOrWhiteSpace(gameId) && options.Positional is not null)
        {
            using IDiscSource disc = DiscImageFactory.Open(options.Positional);
            gameId = GameId.Compute(disc);
        }

        if (string.IsNullOrWhiteSpace(gameId))
        {
            throw new ArgumentException("cheat needs --game <id> or a disc path.", nameof(args));
        }

        var path = CheatStore.ResolvePath(directory, gameId);
        switch (subcommand)
        {
            case "list":
                {
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    var entries = set.Entries
                        .Select(entry => new CliCheatEntry(
                            entry.Name,
                            entry.Description,
                            entry.Code,
                            entry.Enabled,
                            entry.Error.Length == 0 ? null : entry.Error))
                        .ToArray();
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(
                            new CliCheatListResult(true, path, CheatStore.NormalizeGameId(gameId), entries),
                            CliJsonContext.Default.CliCheatListResult));
                    }
                    else
                    {
                        Console.WriteLine($"path:  {path}");
                        Console.WriteLine($"game:  {CheatStore.NormalizeGameId(gameId)}");
                        if (entries.Length == 0)
                        {
                            Console.WriteLine("(no cheats)");
                        }

                        foreach (CliCheatEntry entry in entries)
                        {
                            var state = entry.Enabled ? "on " : "off";
                            Console.WriteLine(
                                $"{state}  {entry.Name}  {entry.Code}"
                                + (entry.Error is null ? string.Empty : $"  error={entry.Error}"));
                        }
                    }

                    return 0;
                }

            case "add":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException("cheat add needs --name <name>.", nameof(args));
                    var code = options.Get("--code")
                        ?? throw new ArgumentException("cheat add needs --code <code>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    CheatEntry entry = set.Add(
                        name,
                        options.Get("--description") ?? string.Empty,
                        code,
                        enabled: !HasFlag(args, "--disabled"));
                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, "add", path, gameId, entry.Name, set.Count);
                    return 0;
                }

            case "enable":
            case "disable":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException($"cheat {subcommand} needs --name <name>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    if (!set.SetEnabled(name, string.Equals(subcommand, "enable", StringComparison.Ordinal)))
                    {
                        throw new ArgumentException($"No cheat named '{name}' exists.", nameof(args));
                    }

                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, subcommand, path, gameId, name, set.Count);
                    return 0;
                }

            case "remove":
                {
                    var name = options.Get("--name")
                        ?? throw new ArgumentException("cheat remove needs --name <name>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatSet set = CheatSet.FromDocument(document);
                    if (!set.Remove(name))
                    {
                        throw new ArgumentException($"No cheat named '{name}' exists.", nameof(args));
                    }

                    CheatStore.Save(path, CheatDocument.FromSet(gameId, set));
                    WriteCheatActionResult(options, "remove", path, gameId, name, set.Count);
                    return 0;
                }

            case "import":
                {
                    var input = options.Get("--in")
                        ?? throw new ArgumentException("cheat import needs --in <path>.", nameof(args));
                    var inputPath = Path.GetFullPath(input);
                    if (!File.Exists(inputPath))
                    {
                        throw new FileNotFoundException("The cheat import file was not found.", inputPath);
                    }

                    CheatDocument source = CheatStore.Load(inputPath, gameId);
                    CheatDocument target = CheatStore.Load(path, gameId);
                    MergeCheats(target, source);
                    CheatStore.Save(path, target);
                    WriteCheatActionResult(options, "import", path, gameId, null, target.Cheats.Count);
                    return 0;
                }

            case "export":
                {
                    var output = options.Get("--out")
                        ?? throw new ArgumentException("cheat export needs --out <path>.", nameof(args));
                    CheatDocument document = CheatStore.Load(path, gameId);
                    CheatStore.Save(Path.GetFullPath(output), document);
                    WriteCheatActionResult(options, "export", path, gameId, null, document.Cheats.Count);
                    return 0;
                }

            default:
                throw new ArgumentException(
                    $"Unknown cheat subcommand '{subcommand}'. Use list, add, enable, disable, remove, import, or export.",
                    nameof(args));
        }
    }

    private static void MergeCheats(CheatDocument target, CheatDocument source)
    {
        foreach (CheatEntry entry in source.Cheats)
        {
            CheatEntry? existing = target.Cheats.FirstOrDefault(
                item => string.Equals(item.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                target.Cheats.Add(entry.Clone());
            }
            else
            {
                existing.Description = entry.Description;
                existing.Code = entry.Code;
                existing.Enabled = entry.Enabled;
            }
        }
    }

    private static void WriteCheatActionResult(
        ParsedOptions options,
        string action,
        string path,
        string? gameId,
        string? name,
        int count)
    {
        var result = new CliCheatActionResult(
            true,
            action,
            path,
            CheatStore.NormalizeGameId(gameId),
            name,
            count);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliCheatActionResult));
        }
        else
        {
            Console.WriteLine($"{action}: {path}");
            Console.WriteLine($"game:  {result.GameId}");
            if (name is not null)
            {
                Console.WriteLine($"name:  {name}");
            }

            Console.WriteLine($"count: {count}");
        }
    }

    private static int NvramCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "nvram needs path, list, export, import, or reset.",
                nameof(args));
        }

        var subcommand = args[1].ToLowerInvariant();
        ParsedOptions options = Parse(args, startIndex: 2);
        var directory = options.Get("--dir") ?? AppSettingsStore.DefaultDirectory;
        var mode = ParseNvramStorageMode(options.Get("--mode"));
        var version = ParseNvramVersion(options.Get("--version"));
        var discPath = options.Positional;
        string? gameId = null;
        if (discPath is not null)
        {
            using IDiscSource disc = DiscImageFactory.Open(discPath);
            gameId = GameId.Compute(disc);
        }

        switch (subcommand)
        {
            case "path":
                {
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    var exists = File.Exists(path);
                    var length = exists ? new FileInfo(path).Length : 0;
                    var result = new CliNvramPathResult(
                        Ok: true,
                        Path: path,
                        Mode: mode == NvramStorageMode.PerGame ? "per-game" : "global",
                        Version: version,
                        GameId: gameId,
                        Exists: exists,
                        Length: length);
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliNvramPathResult));
                    }
                    else
                    {
                        Console.WriteLine($"path:     {result.Path}");
                        Console.WriteLine($"mode:     {result.Mode}");
                        Console.WriteLine($"version:  {result.Version}");
                        Console.WriteLine($"game:     {result.GameId ?? "(shared)"}");
                        Console.WriteLine($"exists:   {(result.Exists ? "yes" : "no")}");
                        Console.WriteLine($"size:     {result.Length} bytes");
                    }

                    return 0;
                }

            case "list":
                {
                    IReadOnlyList<NvramFile> files = NvramLayout.Enumerate(directory);
                    var entries = files
                        .Select(file => new CliNvramEntry(
                            Path: file.Path,
                            Mode: file.Mode == NvramStorageMode.PerGame ? "per-game" : "global",
                            Version: file.Version,
                            GameId: file.GameId,
                            Length: file.Length,
                            LastWriteTimeUtc: file.LastWriteTimeUtc))
                        .ToArray();
                    if (options.Json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(
                            new CliNvramListResult(true, Path.GetFullPath(directory), entries),
                            CliJsonContext.Default.CliNvramListResult));
                    }
                    else
                    {
                        Console.WriteLine($"directory: {Path.GetFullPath(directory)}");
                        if (entries.Length == 0)
                        {
                            Console.WriteLine("(no NVRAM images)");
                        }

                        foreach (CliNvramEntry entry in entries)
                        {
                            var saved = entry.LastWriteTimeUtc?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "unknown";
                            var game = string.IsNullOrEmpty(entry.GameId) ? "shared" : entry.GameId;
                            Console.WriteLine(
                                $"{entry.Mode,-8} v{entry.Version} {game,-32} {entry.Length,8} bytes  {saved}  {entry.Path}");
                        }
                    }

                    return 0;
                }

            case "export":
                {
                    var output = options.Get("--out")
                        ?? throw new ArgumentException("nvram export needs --out <path>.", nameof(args));
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    NvramImage image = LoadNvramImage(
                        path,
                        NvramLayout.GetFallbackPaths(directory, mode, version, gameId));
                    var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(output));
                    if (!string.IsNullOrEmpty(outputDirectory))
                    {
                        Directory.CreateDirectory(outputDirectory);
                    }

                    image.Save(output);
                    WriteNvramActionResult(options, "export", output, path, image.Data.Length);
                    return 0;
                }

            case "import":
                {
                    var input = options.Get("--in")
                        ?? throw new ArgumentException("nvram import needs --in <path>.", nameof(args));
                    NvramImage image = NvramImage.Load(input);
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    using (var store = new NvramStore(path))
                    {
                        store.Save(image.Data.Span);
                    }

                    WriteNvramActionResult(options, "import", path, input, image.Data.Length);
                    return 0;
                }

            case "reset":
                {
                    var path = NvramLayout.Resolve(directory, mode, version, gameId);
                    using (var store = new NvramStore(path))
                    {
                        store.Reset();
                    }

                    WriteNvramActionResult(options, "reset", path, null, EmulatorConstants.NvramSize);
                    return 0;
                }

            default:
                throw new ArgumentException(
                    $"Unknown nvram subcommand '{subcommand}'. Use path, list, export, import, or reset.",
                    nameof(args));
        }
    }

    private static void WriteNvramActionResult(
        ParsedOptions options,
        string action,
        string path,
        string? source,
        long length)
    {
        var result = new CliNvramActionResult(true, action, path, source, length);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliNvramActionResult));
        }
        else
        {
            Console.WriteLine($"{action}: {path}");
            if (!string.IsNullOrEmpty(source))
            {
                Console.WriteLine($"source: {source}");
            }

            Console.WriteLine($"size:   {length} bytes");
        }
    }

    private static NvramSelection ResolveNvramSelection(
        string? explicitPath,
        string? modeText,
        string? versionText,
        string? directoryText,
        string? gameId)
    {
        var hasLayoutOption = modeText is not null || versionText is not null || directoryText is not null;
        if (explicitPath is not null)
        {
            if (hasLayoutOption)
            {
                throw new ArgumentException(
                    "--nvram cannot be combined with --nvram-mode, --nvram-version, or --nvram-dir.",
                    nameof(explicitPath));
            }

            return new NvramSelection(explicitPath, "explicit", NvramLayout.MinVersion, []);
        }

        if (!hasLayoutOption)
        {
            return new NvramSelection(null, "disabled", NvramLayout.MinVersion, []);
        }

        NvramStorageMode mode = ParseNvramStorageMode(modeText);
        var version = ParseNvramVersion(versionText);
        var directory = directoryText ?? AppSettingsStore.DefaultDirectory;
        if (mode == NvramStorageMode.PerGame && string.IsNullOrWhiteSpace(gameId))
        {
            throw new ArgumentException(
                "--nvram-mode per-game needs a disc so the game ID can be computed.",
                nameof(modeText));
        }

        return new NvramSelection(
            NvramLayout.Resolve(directory, mode, version, gameId),
            mode == NvramStorageMode.PerGame ? "per-game" : "global",
            version,
            NvramLayout.GetFallbackPaths(directory, mode, version, gameId));
    }

    private static NvramImage LoadNvramImage(string path, IReadOnlyList<string> fallbackPaths)
    {
        foreach (var candidate in new[] { path }.Concat(fallbackPaths))
        {
            if (File.Exists(candidate))
            {
                return NvramImage.Load(candidate);
            }
        }

        return NvramImage.CreateFresh();
    }

    private static void SaveNvramIfRequested(FiveDoMachine machine, NvramSelection selection)
    {
        if (selection.Path is null)
        {
            return;
        }

        using var store = new NvramStore(selection.Path);
        store.Save(machine.Memory.Nvram);
    }

    private static NvramStorageMode ParseNvramStorageMode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "global", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "shared", StringComparison.OrdinalIgnoreCase))
        {
            return NvramStorageMode.Global;
        }

        if (string.Equals(value, "per-game", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "pergame", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "per_game", StringComparison.OrdinalIgnoreCase))
        {
            return NvramStorageMode.PerGame;
        }

        throw new ArgumentException(
            $"Invalid NVRAM storage mode '{value}'; expected global or per-game.",
            nameof(value));
    }

    private static int ParseNvramVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return NvramLayout.MinVersion;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || version is < NvramLayout.MinVersion or > NvramLayout.MaxVersion)
        {
            throw new ArgumentException(
                $"Invalid NVRAM version '{value}'; expected 0-{NvramLayout.MaxVersion}.",
                nameof(value));
        }

        return version;
    }

    private sealed record NvramSelection(
        string? Path,
        string Mode,
        int NvramVersion,
        IReadOnlyList<string> Fallbacks);

    private static int MovieCommand(string[] args)
    {
        if (args.Length < 2)
        {
            throw new ArgumentException(
                "movie needs a subcommand: info <movie> | record <disc> --out <movie> | "
                + "play <movie> | verify <movie> | branch <movie> --frame N --out <movie> | "
                + "timeline export|set|apply ...",
                nameof(args));
        }

        return args[1].ToLowerInvariant() switch
        {
            "info" => MovieInfo(args),
            "record" => MovieRecord(args),
            "play" => MoviePlay(args, verify: false),
            "verify" => MoviePlay(args, verify: true),
            "branch" or "trim" => MovieBranch(args),
            "timeline" => MovieTimeline(args),
            _ => throw new ArgumentException(
                $"Unknown movie subcommand '{args[1]}'. Supported: info, record, play, verify, branch, trim, timeline.",
                nameof(args)),
        };
    }

    private static int MovieInfo(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional
            ?? throw new ArgumentException("movie info needs a movie path.", nameof(args));
        Movie movie = MovieFile.Load(path);
        var info = new CliMovieInfoResult(
            Ok: true,
            Path: Path.GetFullPath(path),
            FormatVersion: movie.Header.FormatVersion,
            EmulatorVersion: movie.Header.EmulatorVersion,
            CreatedUtc: movie.Header.CreatedUtc,
            GameName: movie.Header.GameName,
            GameId: movie.Header.GameId,
            DiscHash: movie.Header.DiscHash,
            DiscFile: movie.Header.DiscFile,
            PatchSetHash: movie.Header.PatchSetHash,
            BiosMd5: movie.Header.BiosMd5,
            BiosName: movie.Header.BiosName,
            StartFrame: movie.Header.StartFrame,
            FrameCount: movie.FrameCount,
            EmulatedFrames: movie.Header.EmulatedFrames,
            EndFrame: movie.Header.EndFrame,
            FinalFrameHash: movie.Header.FinalFrameHash,
            FinalProgramCounter: movie.Header.FinalProgramCounter,
            FinalStateHash: movie.Header.FinalStateHash,
            HasState: movie.HasState,
            StateBytes: movie.State?.Length ?? 0,
            FileBytes: new FileInfo(path).Length,
            Options: movie.Header.Options,
            Notes: movie.Header.Notes);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(info, CliJsonContext.Default.CliMovieInfoResult));
            return 0;
        }

        Console.WriteLine($"movie:       {info.Path}");
        Console.WriteLine($"format:      {info.FormatVersion} ({info.EmulatorVersion})");
        Console.WriteLine($"created:     {info.CreatedUtc}");
        Console.WriteLine($"game:        {info.GameName ?? "(unknown)"}");
        Console.WriteLine($"game id:     {info.GameId ?? "(unknown)"}");
        Console.WriteLine($"disc:        {info.DiscFile ?? "(none)"} {info.DiscHash}");
        if (!string.IsNullOrEmpty(info.PatchSetHash))
        {
            Console.WriteLine($"patch set:   {info.PatchSetHash}");
        }
        Console.WriteLine($"bios:        {info.BiosName ?? "(none)"} {info.BiosMd5}");
        Console.WriteLine($"frames:      {info.FrameCount} input{(info.EmulatedFrames is { } emulated && emulated != info.FrameCount ? $", {emulated} emulated" : string.Empty)} (start {info.StartFrame}, end {info.EndFrame})");
        Console.WriteLine($"state:       {(info.HasState ? $"{info.StateBytes} bytes" : "none")}");
        Console.WriteLine($"file:        {info.FileBytes} bytes");
        if (info.FinalFrameHash is { } frameHash)
        {
            Console.WriteLine($"frame hash:  0x{frameHash:x8}");
            Console.WriteLine($"final pc:    0x{info.FinalProgramCounter.GetValueOrDefault():x8}");
            if (info.FinalStateHash is { } stateHash)
            {
                Console.WriteLine($"state hash:  0x{stateHash:x8}");
            }
        }

        if (info.Options is not null)
        {
            Console.WriteLine("options:");
            foreach ((var key, var value) in info.Options)
            {
                Console.WriteLine($"  {key}: {value}");
            }
        }

        if (!string.IsNullOrWhiteSpace(info.Notes))
        {
            Console.WriteLine($"notes:       {info.Notes}");
        }

        return 0;
    }

    private static int MovieRecord(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie record needs --out <movie>.", nameof(args));
        var forwarded = new List<string> { "run" };
        var disc = options.Get("--disc");
        if (!string.IsNullOrWhiteSpace(disc))
        {
            if (options.Positional is not null)
            {
                throw new ArgumentException(
                    "Use either a positional disc or --disc, not both.",
                    nameof(args));
            }

            forwarded.Add(disc);
        }

        for (var i = 2; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--out", StringComparison.OrdinalIgnoreCase)
                || string.Equals(args[i], "--disc", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            forwarded.Add(args[i]);
        }

        forwarded.Add("--movie-record");
        forwarded.Add(output);
        return Run([.. forwarded]);
    }

    private static int MoviePlay(string[] args, bool verify)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var moviePath = options.Positional
            ?? throw new ArgumentException(
                verify ? "movie verify needs a movie path." : "movie play needs a movie path.",
                nameof(args));
        var forwarded = new List<string> { "run" };
        var disc = options.Get("--disc");
        if (!string.IsNullOrWhiteSpace(disc))
        {
            forwarded.Add(disc);
        }

        var skippedMovie = false;
        for (var i = 2; i < args.Length; i++)
        {
            if (string.Equals(args[i], "--disc", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (string.Equals(args[i], "--movie-play", StringComparison.OrdinalIgnoreCase))
            {
                i++;
                continue;
            }

            if (!skippedMovie && string.Equals(args[i], moviePath, StringComparison.Ordinal))
            {
                skippedMovie = true;
                continue;
            }

            forwarded.Add(args[i]);
        }

        forwarded.Add("--movie-play");
        forwarded.Add(moviePath);
        if (verify)
        {
            forwarded.Add("--movie-verify");
        }

        return Run([.. forwarded]);
    }

    private static int MovieBranch(string[] args)
    {
        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional
            ?? throw new ArgumentException("movie branch needs a movie path.", nameof(args));
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie branch needs --out <movie>.", nameof(args));
        var frame = options.GetInt("--frame", -1);
        if (frame < 0)
        {
            throw new ArgumentException("movie branch needs --frame N.", nameof(args));
        }

        Movie movie = MovieFile.Load(path);
        Movie branch = MovieEditor.Branch(movie, frame);
        MovieFile.Save(output, branch);
        var result = new CliMovieActionResult(
            Ok: true,
            Path: Path.GetFullPath(output),
            FrameCount: branch.FrameCount,
            Message: $"branched at frame {frame}");
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliMovieActionResult));
            return 0;
        }

        Console.WriteLine(
            $"movie: branched {Path.GetFullPath(path)} at frame {frame} -> "
            + $"{Path.GetFullPath(output)} ({branch.FrameCount} frames)");
        return 0;
    }

    private static int MovieTimeline(string[] args)
    {
        if (args.Length < 3)
        {
            throw new ArgumentException(
                "movie timeline needs a subcommand: export <movie> --out <script> [--player 1-6] | "
                + "apply <script> <movie> --out <movie> | set <script> --frame N --buttons A "
                + "[--player 1-6] [--out <script>].",
                nameof(args));
        }

        return args[2].ToLowerInvariant() switch
        {
            "export" => MovieTimelineExport(args),
            "apply" => MovieTimelineApply(args),
            "set" => MovieTimelineSet(args),
            _ => throw new ArgumentException(
                $"Unknown movie timeline subcommand '{args[2]}'. Supported: export, apply, set.",
                nameof(args)),
        };
    }

    private static int MovieTimelineExport(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("movie timeline export needs a movie path.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 4);
        Movie movie = MovieFile.Load(args[3]);
        InputTimeline timeline = InputTimeline.FromMovie(movie);
        var output = options.Get("--out") ?? Path.ChangeExtension(args[3], ".timeline.txt");
        var player = options.GetInt("--player", 0);
        if ((options.Get("--player") is not null && player <= 0)
            || player > PbusEncoder.MaxControllers)
        {
            throw new ArgumentException(
                $"--player must be 1-{PbusEncoder.MaxControllers}, or omit it to export every player.",
                nameof(args));
        }

        var playerIndex = player - 1;
        if (player > 0)
        {
            timeline.Save(output, playerIndex);
        }
        else
        {
            timeline.Save(output);
        }

        var exported = player > 0
            ? timeline.Entries.Count(entry => entry.Player == playerIndex)
            : timeline.Entries.Count;
        var playerLabel = player > 0 ? $" for player {player}" : " across every player";
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: exported,
                Message: $"exported {exported} entries{playerLabel} from {movie.FrameCount} frames"),
            options.Json);
    }

    private static int MovieTimelineApply(string[] args)
    {
        if (args.Length < 5)
        {
            throw new ArgumentException(
                "movie timeline apply needs a timeline path and a movie path.",
                nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 5);
        Movie movie = MovieFile.Load(args[4]);
        InputTimeline timeline = InputTimeline.Load(args[3], movie.FrameCount);
        Movie updated = timeline.ApplyTo(movie);
        var output = options.Get("--out")
            ?? throw new ArgumentException("movie timeline apply needs --out <movie>.", nameof(args));
        MovieFile.Save(output, updated);
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: updated.FrameCount,
                Message: $"applied {timeline.Entries.Count} timeline entries"),
            options.Json);
    }

    private static int MovieTimelineSet(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("movie timeline set needs a timeline path.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 4);
        var frame = options.GetInt("--frame", -1);
        if (frame < 0)
        {
            throw new ArgumentException("movie timeline set needs --frame N.", nameof(args));
        }

        var buttons = options.Get("--buttons") ?? "None";
        ControllerState state = InputScript.ParseButtons(buttons);
        var player = options.GetInt("--player", 1);
        if (player is < 1 or > PbusEncoder.MaxControllers)
        {
            throw new ArgumentException(
                $"--player must be 1-{PbusEncoder.MaxControllers}.",
                nameof(args));
        }

        var frameCount = options.GetInt("--frames", int.MaxValue);
        InputTimeline timeline = InputTimeline.Load(args[3], frameCount);
        InputTimeline updated = timeline.WithFrame(frame, player - 1, state);
        var output = options.Get("--out") ?? args[3];
        updated.Save(output);
        return WriteTimelineResult(
            new CliMovieActionResult(
                Ok: true,
                Path: Path.GetFullPath(output),
                FrameCount: updated.Entries.Count,
                Message: $"player {player} frame {frame} = {InputRecorder.FormatButtons(state.Buttons)}"),
            options.Json);
    }

    private static int WriteTimelineResult(CliMovieActionResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliMovieActionResult));
            return 0;
        }

        Console.WriteLine($"timeline: {result.Message}");
        Console.WriteLine($"path:     {result.Path}");
        return 0;
    }

    private static int AudioCommand(string[] args)
    {
        if (args.Length >= 2 && string.Equals(args[1], "devices", StringComparison.OrdinalIgnoreCase))
        {
            ParsedOptions deviceOptions = Parse(args, startIndex: 2);
            var devicesResult = new CliAudioDevicesResult(
                Ok: true,
                Devices: OpenAlAudioOutput.EnumerateDevices());
            if (deviceOptions.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(
                    devicesResult,
                    CliJsonContext.Default.CliAudioDevicesResult));
            }
            else
            {
                foreach (var device in devicesResult.Devices)
                {
                    Console.WriteLine(device);
                }
            }

            return 0;
        }

        if (args.Length < 2 || !string.Equals(args[1], "analyze", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("audio needs 'analyze <wav>' or 'devices'.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var path = options.Positional ?? throw new ArgumentException("audio analyze needs a WAV path.", nameof(args));
        AudioAnalysis analysis = AudioAnalyzer.Analyze(path);
        var result = new CliAudioResult(
            Ok: true,
            Path: analysis.File.Path,
            SampleRate: analysis.File.SampleRate,
            Channels: analysis.File.Channels,
            BitsPerSample: analysis.File.BitsPerSample,
            Frames: analysis.File.Frames,
            DurationSeconds: analysis.File.DurationSeconds,
            DataBytes: analysis.File.DataBytes,
            Peak: analysis.Statistics.Peak,
            Rms: analysis.Statistics.Rms,
            ClippedFrames: analysis.Statistics.ClippedFrames,
            SilentFrames: analysis.Statistics.SilentFrames,
            DcOffsetLeft: analysis.Statistics.DcOffsetLeft,
            DcOffsetRight: analysis.Statistics.DcOffsetRight);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliAudioResult));
        }
        else
        {
            Console.WriteLine($"path:        {result.Path}");
            Console.WriteLine($"format:      {result.SampleRate} Hz, {result.BitsPerSample}-bit, {result.Channels} channel(s)");
            Console.WriteLine($"frames:      {result.Frames}");
            Console.WriteLine($"duration:    {result.DurationSeconds:F3} s");
            Console.WriteLine($"peak:        {result.Peak}");
            Console.WriteLine($"rms:         {result.Rms:F1}");
            Console.WriteLine($"clipped:     {result.ClippedFrames}");
            Console.WriteLine($"silent:      {result.SilentFrames}");
            Console.WriteLine($"dc offset:   L {result.DcOffsetLeft:F2}, R {result.DcOffsetRight:F2}");
        }

        return 0;
    }

    private static int DiagnosticsCommand(string[] args)
    {
        if (args.Length < 2 || !string.Equals(args[1], "bundle", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("diagnostics needs the 'bundle' subcommand.", nameof(args));
        }

        ParsedOptions options = Parse(args, startIndex: 2);
        var outputPath = options.Get("--out")
            ?? Path.Combine(
                PortablePaths.DataDirectory,
                "diagnostics",
                $"5do-diagnostics-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.zip");
        var result = DiagnosticsBundle.Create(
            outputPath,
            new DiagnosticsBundleOptions
            {
                SettingsPath = options.Get("--settings") ?? AppSettingsStore.DefaultPath,
                LogDirectory = options.Get("--logs") ?? LogPaths.GetLogDirectory(),
                StatePath = options.Get("--state"),
                HardwareSnapshotPath = options.Get("--hardware"),
                FramePath = options.Get("--frame"),
                MoviePath = options.Get("--movie"),
                Notes = options.Get("--notes"),
            });
        var cliResult = new CliDiagnosticsBundleResult(
            Ok: true,
            Path: result.Path,
            Entries: result.Entries,
            ScrubHits: result.ScrubHits);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                cliResult,
                CliJsonContext.Default.CliDiagnosticsBundleResult));
        }
        else
        {
            Console.WriteLine($"bundle:      {cliResult.Path}");
            Console.WriteLine($"entries:     {cliResult.Entries.Count}");
            Console.WriteLine($"scrubbed:    {cliResult.ScrubHits}");
            foreach (var entry in cliResult.Entries)
            {
                Console.WriteLine($"  {entry}");
            }
        }

        return 0;
    }

    private static int Disassemble(string[] args)
    {
        ParsedOptions options = Parse(args);
        var path = options.Positional ?? throw new ArgumentException("disasm needs a binary path.", nameof(args));
        var offset = options.GetInt("--offset", 0);
        var count = options.GetInt("--count", 32);
        var baseAddress = options.GetUInt32("--base", 0) ?? 0;
        var bytes = File.ReadAllBytes(path);
        if (offset < 0 || offset >= bytes.Length)
        {
            throw new ArgumentException($"The offset 0x{offset:x} is outside the file.", nameof(args));
        }

        var words = Math.Min(count, (bytes.Length - offset) / 4);
        for (var i = 0; i < words; i++)
        {
            var address = baseAddress + (uint)(offset + (i * 4));
            var word = BitConverter.ToUInt32(bytes, offset + (i * 4));
            Console.WriteLine($"{address:x8} {word:x8} {ArmDisassembler.Disassemble(word, address)}");
        }

        return 0;
    }

    private static int Bench(string[] args)
    {
        ParsedOptions options = Parse(args);
        var frames = options.GetInt("--frames", 600);
        EmulationProfile profile = ParseEmulationProfile(options.Get("--profile"));
        EmulatorTuning profileTuning = EmulationProfiles.Apply(profile);
        EmulatorTuning tuning = profileTuning with
        {
            ArmClock = ParseCpuClock(options.Get("--cpu-clock"), profileTuning.ArmClock),
            MemoryConfiguration = ParseMemoryConfiguration(
                options.Get("--memory"),
                profileTuning.MemoryConfiguration),
            SwiHle = HasFlag(args, "--swi-hle") || profileTuning.SwiHle,
        };
        FiveDoMachine machine = CreateSyntheticMachine(tuning);
        machine.RunFrames(10);

        var stopwatch = Stopwatch.StartNew();
        machine.RunFrames(frames);
        stopwatch.Stop();

        double? snapshotCaptureMilliseconds = null;
        double? snapshotRestoreMilliseconds = null;
        int? snapshotBytes = null;
        if (HasFlag(args, "--latency"))
        {
            const int iterations = 120;
            var snapshot = new MachineStateSnapshot();
            snapshot.Capture(machine);
            var snapshotClock = Stopwatch.StartNew();
            for (var i = 0; i < iterations; i++)
            {
                snapshot.Capture(machine);
            }

            snapshotCaptureMilliseconds = snapshotClock.Elapsed.TotalMilliseconds / iterations;
            snapshotClock.Restart();
            for (var i = 0; i < iterations; i++)
            {
                snapshot.Restore(machine);
            }

            snapshotRestoreMilliseconds = snapshotClock.Elapsed.TotalMilliseconds / iterations;
            snapshotBytes = snapshot.Length;
        }

        var seconds = stopwatch.Elapsed.TotalSeconds;
        var result = new CliBenchResult(
            Ok: true,
            Frames: frames,
            Seconds: seconds,
            FramesPerSecond: seconds > 0 ? frames / seconds : 0,
            CyclesPerFrame: machine.LastFrameCycles,
            Instructions: machine.Cpu.InstructionsExecuted,
            FrameHash: FrameHash(machine),
            Profile: EmulationProfiles.Detect(machine.Tuning).ToString(),
            ArmTiming: machine.Tuning.ArmTiming.ToString(),
            ClioTimers: machine.Tuning.ClioTimers.ToString(),
            CelTiming: machine.Tuning.CelTiming.ToString(),
            CdromTiming: machine.Tuning.CdromTiming.ToString(),
            CpuClock: machine.Tuning.ArmClock,
            Memory: MemoryLayout.FormatCode(machine.Memory.Layout.Configuration),
            SwiHle: machine.Tuning.SwiHle,
            SwiHleInstructions: machine.Cpu.SwiHleInstructions,
            SnapshotCaptureMilliseconds: snapshotCaptureMilliseconds,
            SnapshotRestoreMilliseconds: snapshotRestoreMilliseconds,
            SnapshotBytes: snapshotBytes);

        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliBenchResult));
        }
        else
        {
            Console.WriteLine($"profile:     {result.Profile}");
            Console.WriteLine($"arm timing:  {result.ArmTiming}");
            Console.WriteLine($"clio timers: {result.ClioTimers}");
            Console.WriteLine($"cel timing:  {result.CelTiming}");
            Console.WriteLine($"cd timing:   {result.CdromTiming}");
            Console.WriteLine($"cpu clock:   {result.CpuClock / 1_000_000.0:0.###} MHz");
            Console.WriteLine($"memory:      {result.Memory}");
            Console.WriteLine($"swi hle:     {(result.SwiHle ? "enabled" : "disabled")} ({result.SwiHleInstructions} calls)");
            Console.WriteLine($"frames:      {result.Frames}");
            Console.WriteLine($"time:        {result.Seconds:F3}s");
            Console.WriteLine($"fps:         {result.FramesPerSecond:F1}");
            Console.WriteLine($"cycles/frm:  {result.CyclesPerFrame}");
            Console.WriteLine($"frame hash:  {result.FrameHash:x8}");
            if (result.SnapshotCaptureMilliseconds is { } captureMs)
            {
                Console.WriteLine($"snapshot:    {result.SnapshotBytes} bytes");
                Console.WriteLine($"capture:     {captureMs:F3} ms/frame");
                Console.WriteLine($"restore:     {result.SnapshotRestoreMilliseconds:F3} ms/frame");
            }
        }

        return 0;
    }

    private static int SelfTest(string[] args)
    {
        ParsedOptions options = Parse(args);
        var checks = new List<CliSelfTestCheck>();
        foreach (EmulationProfile profile in new[]
                 {
                     EmulationProfile.Compatible,
                     EmulationProfile.Accuracy,
                     EmulationProfile.Performance,
                 })
        {
            checks.AddRange(RunProfileSelfTest(profile));
        }

        var ok = checks.TrueForAll(check => check.Ok);
        if (options.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new CliSelfTestResult(ok, checks),
                CliJsonContext.Default.CliSelfTestResult));
        }
        else
        {
            foreach (CliSelfTestCheck check in checks)
            {
                Console.WriteLine($"{(check.Ok ? "PASS" : "FAIL")}  {check.Name}");
            }
        }

        return ok ? 0 : 1;
    }

    private static IReadOnlyList<CliSelfTestCheck> RunProfileSelfTest(EmulationProfile profile)
    {
        var label = profile.ToString().ToLowerInvariant();
        EmulatorTuning tuning = EmulationProfiles.Apply(profile);
        FiveDoMachine first = CreateSyntheticMachine(tuning);
        first.RunFrames(30);
        var hash1 = FrameHash(first);

        FiveDoMachine second = CreateSyntheticMachine(tuning);
        second.RunFrames(30);
        var hash2 = FrameHash(second);

        using var state = new MemoryStream();
        first.SaveState(state);
        FiveDoMachine loaded = CreateSyntheticMachine(tuning);
        state.Position = 0;
        loaded.LoadState(state);
        loaded.RunFrames(30);

        return
        [
            new($"{label} profile detected", EmulationProfiles.Detect(tuning) == profile),
            new($"{label} deterministic frame", hash1 == hash2),
            new($"{label} frame non-empty", hash1 != 0),
            new($"{label} state roundtrip", FrameHash(loaded) == FrameHash(RunThirtyMore(first))),
            new($"{label} state warnings empty", loaded.StateWarnings.Count == 0),
        ];
    }

    private static FiveDoMachine RunThirtyMore(FiveDoMachine machine)
    {
        machine.RunFrames(30);
        return machine;
    }

    private static FiveDoMachine CreateSyntheticMachine(EmulatorTuning? tuning = null)
    {
        var program = new[]
        {
            Arm.Mov(0, 0x03300000),
            Arm.Mov(1, 0xb0000),
            Arm.StrImmediate(1, 0, 0x580),
            Arm.Mov(2, 0x03200000),
            Arm.AddImmediate(2, 2, 0x2000),
            Arm.Mvn(3, 0),
            Arm.StrImmediate(3, 2, 0),
            Arm.Branch(0x0300001c, 0x03000018),
        };

        var rom = new byte[EmulatorConstants.RomBankSize];
        for (var i = 0; i < program.Length; i++)
        {
            var word = program[i];
            rom[i * 4] = (byte)(word >> 24);
            rom[(i * 4) + 1] = (byte)(word >> 16);
            rom[(i * 4) + 2] = (byte)(word >> 8);
            rom[(i * 4) + 3] = (byte)word;
        }

        var machine = GameSessionBootstrapper.CreateMachine(tuning ?? EmulatorTuning.Default);
        machine.LoadBios(rom);
        machine.Reset();
        return machine;
    }

    private static AudioOutput CreateAudio(ParsedOptions options, bool hashAudio, bool swapChannels = false)
    {
        var mode = options.Get("--audio") ?? "null";
        if (string.Equals(mode, "wav", StringComparison.OrdinalIgnoreCase))
        {
            // WAV captures keep the emulated channel order; the swap is a live-output option.
            var path = options.Get("--wav-out") ?? "audio.wav";
            return new AudioOutput(new WavAudioSink(path), null, hashAudio);
        }

        if (string.Equals(mode, "openal", StringComparison.OrdinalIgnoreCase))
        {
            var bufferMilliseconds = options.GetInt("--audio-buffer", 100);
            if (bufferMilliseconds is < 20 or > 500)
            {
                throw new ArgumentException(
                    "--audio-buffer must be between 20 and 500 milliseconds.",
                    nameof(options));
            }

            var audioSyncMilliseconds = options.GetInt("--audio-sync", 0);
            if (audioSyncMilliseconds is < AppSettings.MinAudioSyncMilliseconds
                or > AppSettings.MaxAudioSyncMilliseconds)
            {
                throw new ArgumentException(
                    $"--audio-sync must be between {AppSettings.MinAudioSyncMilliseconds} "
                    + $"and {AppSettings.MaxAudioSyncMilliseconds} milliseconds.",
                    nameof(options));
            }

            var output = OpenAlAudioOutput.TryCreateLive(
                bufferMilliseconds,
                options.Get("--audio-device"),
                audioSyncMilliseconds,
                out var openAlError);
            if (output is null)
            {
                Serilog.Log
                    .ForContext("SourceContext", "FiveDo.Cli.Program.Audio")
                    .WithoutBugReport()
                    .Warning(
                        "OpenAL is unavailable; audio is silent ({Error}).",
                        openAlError ?? "unknown error");

                return new AudioOutput(null, null, hashAudio);
            }

            var audioLogger = Serilog.Log.ForContext("SourceContext", "FiveDo.Cli.Program.Audio");
            var noticeGate = new Lock();
            var lastNoticeSequence = 0L;
            void HandleNotice(AudioDeviceNotice notice)
            {
                lock (noticeGate)
                {
                    if (notice.Sequence <= lastNoticeSequence)
                    {
                        return;
                    }

                    lastNoticeSequence = notice.Sequence;
                    if (notice.Kind is AudioDeviceNoticeKind.DeviceFallback
                        or AudioDeviceNoticeKind.DeviceLost
                        or AudioDeviceNoticeKind.DeviceWaiting)
                    {
                        audioLogger.WithoutBugReport().Warning("{Message}", notice.Message);
                    }
                    else
                    {
                        audioLogger.Information("{Message}", notice.Message);
                    }
                }
            }

            output.DeviceNotice += (_, args) => HandleNotice(args.Notice);
            if (output.LastNotice is { } initialNotice)
            {
                HandleNotice(initialNotice);
            }

            if (options.Get("--volume") is { } volumeText)
            {
                if (!float.TryParse(volumeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var volume))
                {
                    output.Dispose();
                    throw new ArgumentException($"Invalid audio volume '{volumeText}'.", nameof(options));
                }

                output.Volume = volume;
            }

            return new AudioOutput(null, output, hashAudio, swapChannels);
        }

        if (!string.Equals(mode, "null", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Unknown audio backend '{mode}'.", nameof(options));
        }

        return new AudioOutput(null, null, hashAudio);
    }

    /// <summary>Owns the CLI's optional WAV/OpenAL audio backend.</summary>
    private sealed class AudioOutput : IDisposable
    {
        private readonly WavAudioSink? _wav;
        private readonly OpenAlAudioOutput? _openAl;
        private readonly IAudioSink? _live;
        private readonly HashingAudioSink? _hashing;

        internal AudioOutput(
            WavAudioSink? wav,
            OpenAlAudioOutput? openAl,
            bool hashAudio = false,
            bool swapChannels = false)
        {
            _wav = wav;
            _openAl = openAl;
            if (openAl is not null)
            {
                _live = swapChannels ? new ChannelSwapAudioSink(openAl) : openAl;
            }

            if (hashAudio)
            {
                // Hash the raw stream: HashingAudioSink hashes the sample it receives and
                // forwards the same sample to the (optionally swapped) output.
                _hashing = new HashingAudioSink((IAudioSink?)_wav ?? _live);
            }
        }

        internal IAudioSink? Sink => (IAudioSink?)_hashing ?? (IAudioSink?)_wav ?? _live;

        internal uint? Hash => _hashing?.Hash;

        internal long SampleCount => _hashing?.SampleCount
            ?? _wav?.SampleCount
            ?? ((_openAl?.SamplesPushed ?? 0) + (_openAl?.SamplesDropped ?? 0));

        internal AudioStatistics? Statistics => _wav?.Statistics;

        internal OpenAlAudioOutput? OpenAl => _openAl;

        public void Dispose()
        {
            _wav?.Dispose();
            _openAl?.Dispose();
        }
    }

    private static void DumpDsp(FiveDoMachine machine, string prefix)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(prefix));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var instruction = new ushort[1024];
        machine.Dsp.CopyInstructionMemory(instruction);
        var data = new ushort[2048];
        machine.Dsp.CopyDataMemory(data);

        File.WriteAllBytes(prefix + ".imem.bin", ToBytes(instruction));
        File.WriteAllBytes(prefix + ".dmem.bin", ToBytes(data));
        return;

        static byte[] ToBytes(ushort[] words)
        {
            var bytes = new byte[words.Length * 2];
            for (var i = 0; i < words.Length; i++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(
                    bytes.AsSpan(i * 2, 2), words[i]);
            }

            return bytes;
        }
    }

    private static void WriteFrame(FiveDoMachine machine, string path)
    {
        var buffer = new FrameBuffer(machine.Frame.SourceWidth, machine.Frame.SourceHeight);
        FrameAssembler.Assemble(machine.Frame, buffer, buffer.Width, buffer.Height);
        if (string.Equals(Path.GetExtension(path), ".png", StringComparison.OrdinalIgnoreCase))
        {
            PngDumper.Write(buffer, path);
        }
        else
        {
            FrameDumper.WriteBmp(buffer, path);
        }
    }

    private static uint FrameHash(FiveDoMachine machine)
    {
        return FrameHasher.Hash(machine.Frame);
    }

    private static CliCelProfileResult ToCliCelProfileResult(CelProfileStats profile)
    {
        return new CliCelProfileResult(
            profile.Lists,
            profile.Commands,
            profile.PackedCommands,
            profile.LiteralCommands,
            profile.LrCommands,
            profile.ArbitraryCommands,
            profile.Pixels,
            profile.Texels,
            profile.ElapsedMilliseconds,
            profile.MaxCommandMilliseconds);
    }

    private static CliCheckpointResult CaptureCheckpoint(
        FiveDoMachine machine,
        AudioOutput audio,
        bool stateHashEnabled,
        CdromCommandTranscript? cdTranscript)
    {
        return new CliCheckpointResult(
            Frame: machine.FramesExecuted,
            Pc: machine.Cpu.ProgramCounter,
            Cpsr: machine.Cpu.Cpsr,
            Instructions: machine.Cpu.InstructionsExecuted,
            FrameHash: FrameHash(machine),
            Samples: machine.AudioSamplesProduced,
            AudioHash: audio.Hash,
            StateHash: stateHashEnabled ? HashState(machine) : null,
            CdStatus: machine.Cdrom.DriveStatus,
            CdPoll: machine.Cdrom.Poll,
            CdCommandHash: cdTranscript?.IssuedHash ?? 0,
            CdCommandCount: cdTranscript?.IssuedCount ?? 0,
            DspPc: machine.Dsp.ProgramCounter,
            DspSema: ((uint)machine.Dsp.SemaphoreStatus << 16) | machine.Dsp.SemaphoreData,
            DspSeed: machine.Dsp.Seed,
            CelBusyCycles: machine.Madam.CelBusyCyclesRemaining);
    }

    private static uint HashState(FiveDoMachine machine)
    {
        using var stream = new MemoryStream();
        machine.SaveState(stream);
        return FrameHasher.HashBytes(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    private static Dictionary<string, string> BuildMovieOptions(FiveDoMachine machine)
    {
        EmulatorTuning tuning = machine.Tuning;
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["profile"] = EmulationProfiles.Detect(tuning).ToString(),
            ["armTiming"] = tuning.ArmTiming.ToString(),
            ["clioTimers"] = tuning.ClioTimers.ToString(),
            ["celTiming"] = tuning.CelTiming.ToString(),
            ["cdromTiming"] = tuning.CdromTiming.ToString(),
            ["cdSpeed"] = tuning.CdSpeed.ToString(),
            ["memory"] = MemoryLayout.FormatCode(tuning.MemoryConfiguration),
            ["cpuClock"] = tuning.ArmClock.ToString(CultureInfo.InvariantCulture),
            ["randomSeed"] = tuning.RandomSeed?.ToString(CultureInfo.InvariantCulture) ?? "default",
            ["fixMode"] = $"0x{(uint)tuning.FixMode:x8}",
            ["highResolution"] = tuning.HighResolution.ToString(),
            ["trueHighResolution"] = tuning.TrueHighResolution.ToString(),
            ["operaDipir"] = tuning.OperaDipir.ToString(),
            ["operaSoftReset"] = tuning.OperaSoftReset.ToString(),
            ["swiHle"] = tuning.SwiHle.ToString(),
        };
    }

    internal static string FormatFiqRequest(long frame, uint programCounter, FiqRequest request)
    {
        return $"f={frame} cycle={request.Cycle} kind=request "
            + $"pc={programCounter:x8} reason1={request.ActiveReason1:x8} "
            + $"reason2={request.ActiveReason2:x8}";
    }

    internal static string FormatFiqEntry(long frame, FiqEntry entry)
    {
        return $"f={frame} cycle={entry.Cycle} kind=entry pc={entry.ReturnAddress:x8} "
            + $"reason1={entry.ActiveReason1:x8} reason2={entry.ActiveReason2:x8} "
            + $"latency={entry.LatencyCycles} matched={(entry.MatchedRequest ? 1 : 0)}";
    }

    private static void WriteRunResult(CliRunResult result, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, CliJsonContext.Default.CliRunResult));
            return;
        }

        Console.WriteLine($"frames:      {result.Frames}");
        Console.WriteLine($"elapsed:     {result.ElapsedSeconds:F3} s");
        Console.WriteLine($"cycles/frm:  {result.CyclesPerFrame}");
        Console.WriteLine($"source:      {result.SourceWidth}x{result.SourceHeight}");
        Console.WriteLine($"region:      {result.Region} ({result.FieldRate} Hz)");
        Console.WriteLine($"vdl modulo:  {result.VdlModulo}");
        if (result.TrueHighResolution)
        {
            Console.WriteLine($"vdl max:     {result.VdlMaxModulo}");
            Console.WriteLine($"wide lines:  {result.VdlWideLines}");
            Console.WriteLine(
                $"sport ops:   {result.SportOperations} "
                + $"({result.SportHighResolutionMirrors} mirrored)");
            Console.WriteLine($"vram reads:  {result.HighResolutionVramReads}");
        }
        Console.WriteLine($"pc:          0x{result.Pc:x8}");
        Console.WriteLine($"frame hash:  0x{result.FrameHash:x8}");
        Console.WriteLine($"samples:     {result.Samples}");
        if (result.Fiq is { } fiq && fiq.Requests > 0)
        {
            Console.WriteLine(
                $"fiq:         {fiq.Requests} request(s), {fiq.Entries} entries, "
                + $"max latency {fiq.MaxLatencyCycles} cycles, "
                + $"avg {fiq.AverageLatencyCycles:F1}");
        }
        if (result.DspStats is { } dspStats && dspStats.LoopCalls > 0)
        {
            Console.WriteLine(
                $"dsp:         {dspStats.Instructions} instructions over "
                + $"{dspStats.LoopCalls} tick(s), max {dspStats.MaxInstructionsPerLoop}/tick, "
                + $"avg {dspStats.AverageInstructionsPerLoop:F1}");
        }
        if (result.CycleClasses is { Count: > 0 } cycleClasses)
        {
            Console.WriteLine("arm classes:");
            foreach (CliCycleClassResult usage in cycleClasses)
            {
                Console.WriteLine(
                    $"  {usage.InstructionClass,-18} {usage.Instructions,12} insn "
                    + $"{usage.Cycles,15} cycles {usage.CyclesPerInstruction,6:F2} c/i");
            }
        }
        if (result.TimerStats is { Count: > 0 } timerStats)
        {
            Console.WriteLine("clio timers:");
            foreach (CliTimerStatResult usage in timerStats)
            {
                Console.WriteLine(
                    $"  timer {usage.Timer,2} {usage.Executions,12} tick(s) "
                    + $"{usage.Underflows,10} wrap(s) {usage.Reloads,10} reload(s) "
                    + $"{usage.Stops,8} stop(s) {usage.Fiqs,8} fiq(s)");
            }
        }
        if (result.GifPath is not null)
        {
            string rate = result.GifFrameRate is { } gifRate
                ? $", {gifRate.ToString("0.##", CultureInfo.InvariantCulture)} fps"
                : string.Empty;
            Console.WriteLine($"gif:         {result.GifPath} ({result.GifFrames} frames{rate})");
        }
        if (result.Mp4Path is not null)
        {
            Console.WriteLine($"mp4:         {result.Mp4Path} ({result.Mp4Frames} frames)");
            string size = result.Mp4Width is { } width && result.Mp4Height is { } height
                ? $"{width}x{height}"
                : result.Mp4Resolution ?? "native";
            string bitrate = result.Mp4BitrateKbps is > 0
                ? $"{result.Mp4BitrateKbps} kb/s"
                : "quality preset";
            string rate = result.Mp4FrameRate is { } mp4Rate
                ? $"{mp4Rate.ToString("0.##", CultureInfo.InvariantCulture)} fps"
                : "source fps";
            Console.WriteLine(
                $"mp4 settings: {result.Mp4Encoder}, {bitrate}, {size}, {rate}");
            if (result.Mp4Backend is not null)
            {
                string fallback = result.Mp4FallbackReason is null
                    ? string.Empty
                    : $" (fallback: {result.Mp4FallbackReason})";
                Console.WriteLine($"mp4 backend: {result.Mp4Backend}{fallback}");
            }

            if (result.Mp4Stats is not null)
            {
                Console.WriteLine($"mp4 stats: {result.Mp4Stats}");
            }
        }
        if (result.AudioHash is { } audioHash)
        {
            Console.WriteLine($"audio hash:  0x{audioHash:x8}");
        }

        if (result.Checkpoints.Count > 0)
        {
            Console.WriteLine("checkpoints:");
            foreach (var checkpoint in result.Checkpoints)
            {
                Console.WriteLine(
                    $"  f={checkpoint.Frame} pc=0x{checkpoint.Pc:x8} "
                    + $"frame=0x{checkpoint.FrameHash:x8} "
                    + $"audio=0x{checkpoint.AudioHash.GetValueOrDefault():x8} "
                    + $"samples={checkpoint.Samples}");
            }
        }
        if (result.AudioDurationSeconds is { } audioSeconds)
        {
            Console.WriteLine(
                $"audio:       {audioSeconds:F3} s, peak {result.AudioPeak}, "
                + $"RMS {result.AudioRms:F1}, clipped {result.AudioClippedFrames}, "
                + $"silent {result.AudioSilentFrames}");
        }

        if (result.AudioDroppedSamples is { } droppedSamples)
        {
            Console.WriteLine(
                $"openal:      dropped {droppedSamples}, underruns {result.AudioUnderrunBuffers}, "
                + $"queued {result.AudioQueuedBuffers}, buffered {result.AudioBufferedFrames}, "
                + $"latency {result.AudioLatencyMilliseconds:F1} ms");
        }

        Console.WriteLine($"disc hash:   {result.DiscHash}");
        Console.WriteLine($"game id:     {result.GameId}");
        if (!string.IsNullOrEmpty(result.PatchSetHash))
        {
            Console.WriteLine($"patch set:   {result.PatchSetHash}");
        }
        Console.WriteLine($"profile:     {result.Profile}");
        Console.WriteLine($"cpu backend: {result.CpuBackend}");
        if (string.Equals(result.CpuBackend, "Jit", StringComparison.Ordinal))
        {
            if (result.JitFallback)
            {
                Console.WriteLine("jit:         dynamic code unavailable; using interpreter");
            }
            else
            {
                Console.WriteLine(
                    $"jit:         {result.JitBlockCount} cached, {result.JitBlocksCompiled} compiled, "
                    + $"{result.JitBlocksExecuted} block calls, {result.JitCompileSeconds:F3} s compiling");
            }
        }

        Console.WriteLine($"arm timing:  {result.ArmTiming}");
        Console.WriteLine($"clio timers: {result.ClioTimers}");
        Console.WriteLine($"cel timing:  {result.CelTiming}");
        Console.WriteLine($"cel busy:    {result.CelBusyCycles} cycles");
        if (result.CelProfile is { } celProfile)
        {
            Console.WriteLine(
                $"cel profile: {celProfile.Commands} command(s), "
                + $"{celProfile.Pixels} pixel(s), {celProfile.Texels} texel(s), "
                + $"{celProfile.ElapsedMilliseconds:F3} ms "
                + $"(max {celProfile.MaxCommandMilliseconds:F3} ms/command)");
        }

        Console.WriteLine($"cd timing:   {result.CdromTiming}");
        Console.WriteLine($"cd speed:    {result.CdSpeed}");
        Console.WriteLine($"memory:      {result.Memory}");
        Console.WriteLine($"cpu clock:   {result.CpuClock / 1_000_000.0:0.###} MHz");
        Console.WriteLine($"fix mode:    0x{result.FixMode:x8}");
        if (result.BiosMd5 is not null)
        {
            Console.WriteLine($"bios:        {result.BiosName} ({result.BiosMd5})");
            Console.WriteLine($"bios region: {result.BiosRegion} [{result.BiosSource}]");
            if (result.BiosRsaPatched)
            {
                Console.WriteLine("bios rsa:    patched in memory for unsigned discs");
            }
            else if (result.BiosRsaDisabled)
            {
                Console.WriteLine("bios rsa:    disabled");
            }
            if (result.Bios2Md5 is not null)
            {
                Console.WriteLine($"bios2:       {result.Bios2Md5}");
            }

            if (result.BiosSelection is not null)
            {
                Console.WriteLine($"bios reason: {result.BiosSelection}");
            }
        }

        Console.WriteLine($"dsp running: {result.DspRunning}");
        Console.WriteLine($"dsp pc:      0x{result.DspPc:x4}");
        Console.WriteLine($"dsp sema:    0x{result.DspSema:x8}");
        Console.WriteLine($"dsp seed:    0x{result.DspSeed:x8}");
        if (result.MoviePath is not null)
        {
            Console.WriteLine($"movie:       {result.MoviePath}");
            Console.WriteLine($"movie frames:{result.MovieFrames}");
            if (result.MovieVerification is not null)
            {
                Console.WriteLine($"movie check: {result.MovieVerification}");
                foreach (var failure in result.MovieFailures ?? [])
                {
                    Console.WriteLine($"  {failure}");
                }
            }
        }

        if (result.Warnings.Count > 0)
        {
            Console.WriteLine("warnings:");
            foreach (var warning in result.Warnings)
            {
                Console.WriteLine($"  {warning}");
            }
        }

        if (result.Notes.Count > 0)
        {
            Console.WriteLine("notes:");
            foreach (var note in result.Notes)
            {
                Console.WriteLine($"  {note}");
            }
        }
    }

    private static string DescribeWriter()
    {
        var trace = new StackTrace(2, false);
        var parts = new List<string>();
        foreach (StackFrame frame in trace.GetFrames())
        {
            var method = DiagnosticMethodInfo.Create(frame);
            if (method is null)
            {
                continue;
            }

            var typeName = method.DeclaringTypeName;
            if (typeName.StartsWith("FiveDo.Memory.", StringComparison.Ordinal)
                || typeName.StartsWith("FiveDo.Cli.Program+", StringComparison.Ordinal))
            {
                continue;
            }

            parts.Add($"{typeName}.{method.Name}");
            if (parts.Count >= 3)
            {
                break;
            }
        }

        return string.Join(" <- ", parts);
    }

    private static FixMode ResolveFixMode(
        ParsedOptions options,
        string[] args,
        string? gameId,
        FixMode? profileFixMode = null)
    {
        var explicitMode = options.Get("--fix-mode");
        if (explicitMode is not null)
        {
            return ParseFixMode(explicitMode);
        }

        if (HasFlag(args, "--no-game-fixes"))
        {
            return FixMode.None;
        }

        return profileFixMode ?? GameCompatibility.ForGameId(gameId).FixMode;
    }

    private static GameProfile? LoadGameProfile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return GameProfileJson.Deserialize(File.ReadAllText(path));
    }

    private static EmulationProfile ParseEmulationProfile(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "compatible", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
        {
            return EmulationProfile.Compatible;
        }

        if (string.Equals(value, "accuracy", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "accurate", StringComparison.OrdinalIgnoreCase))
        {
            return EmulationProfile.Accuracy;
        }

        if (string.Equals(value, "performance", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "fast", StringComparison.OrdinalIgnoreCase))
        {
            return EmulationProfile.Performance;
        }

        if (string.Equals(value, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return EmulationProfile.Custom;
        }

        throw new ArgumentException(
            $"Invalid --profile value '{value}'; expected compatible, accuracy, performance, or custom.",
            nameof(value));
    }

    private static ArmTimingMode ParseArmTiming(
        string? value,
        ArmTimingMode fallback = ArmTimingMode.FreeDoCompatible)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "freedo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "freedo-compatible", StringComparison.OrdinalIgnoreCase))
        {
            return ArmTimingMode.FreeDoCompatible;
        }

        if (string.Equals(value, "arm60", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "datasheet", StringComparison.OrdinalIgnoreCase))
        {
            return ArmTimingMode.Arm60Datasheet;
        }

        throw new MachineOptionValidationException(
            "armTiming",
            value,
            $"Invalid --arm-timing value '{value}'; expected freedo or arm60.");
    }

    private static EmulatorTuning ApplyGameProfile(EmulatorTuning tuning, GameProfile? profile)
    {
        if (profile is null)
        {
            return tuning;
        }

        return tuning with
        {
            Region = profile.Region,
            ArmTiming = profile.ArmTiming,
            ClioTimers = profile.ClioTimers,
            CelTiming = profile.CelTiming,
            CdromTiming = profile.CdromTiming,
            CdSpeed = profile.CdSpeed,
            ArmClock = (int)Math.Round(
                EmulatorConstants.ArmClock * profile.CpuClockMultiplier,
                MidpointRounding.AwayFromZero),
            RandomSeed = profile.RandomSeed,
            HighResolution = profile.HighResolution ?? tuning.HighResolution,
            TrueHighResolution = profile.TrueHighResolution ?? tuning.TrueHighResolution,
            OperaDipir = profile.OperaDipir,
            OperaSoftReset = profile.OperaSoftReset,
            SwiHle = profile.SwiHle,
            CpuBackend = profile.CpuBackend,
        };
    }

    private static VideoRegion ParseRegion(string? value, VideoRegion fallback = VideoRegion.Ntsc)
    {
        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return fallback;
        }

        if (string.Equals(value, "ntsc", StringComparison.OrdinalIgnoreCase))
        {
            return VideoRegion.Ntsc;
        }

        if (string.Equals(value, "pal1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "pal", StringComparison.OrdinalIgnoreCase))
        {
            return VideoRegion.Pal1;
        }

        if (string.Equals(value, "pal2", StringComparison.OrdinalIgnoreCase))
        {
            return VideoRegion.Pal2;
        }

        throw new MachineOptionValidationException(
            "region",
            value,
            $"Invalid --region value '{value}'; expected auto, ntsc, pal1, or pal2.");
    }

    private static DeinterlaceMode ParseDeinterlace(
        string? value,
        DeinterlaceMode fallback = DeinterlaceMode.Bob)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
        {
            return DeinterlaceMode.Auto;
        }

        if (string.Equals(value, "bob", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
        {
            return DeinterlaceMode.Bob;
        }

        if (string.Equals(value, "weave", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "interlaced", StringComparison.OrdinalIgnoreCase))
        {
            return DeinterlaceMode.Weave;
        }

        if (string.Equals(value, "blend", StringComparison.OrdinalIgnoreCase))
        {
            return DeinterlaceMode.Blend;
        }

        throw new MachineOptionValidationException(
            "deinterlace",
            value,
            $"Invalid --deinterlace value '{value}'; expected auto, bob, weave, or blend.");
    }

    private static ClioTimerMode ParseClioTimers(
        string? value,
        ClioTimerMode fallback = ClioTimerMode.FreeDoCompatible)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "freedo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "freedo-compatible", StringComparison.OrdinalIgnoreCase))
        {
            return ClioTimerMode.FreeDoCompatible;
        }

        if (string.Equals(value, "opera", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "opera-scheduler", StringComparison.OrdinalIgnoreCase))
        {
            return ClioTimerMode.OperaScheduler;
        }

        throw new MachineOptionValidationException(
            "clioTimers",
            value,
            $"Invalid --clio-timers value '{value}'; expected freedo or opera.");
    }

    private static CelTimingMode ParseCelTiming(
        string? value,
        CelTimingMode fallback = CelTimingMode.FreeDoCompatible)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "freedo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "freedo-compatible", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "sync", StringComparison.OrdinalIgnoreCase))
        {
            return CelTimingMode.FreeDoCompatible;
        }

        if (string.Equals(value, "opera", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "opera-busy", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "busy", StringComparison.OrdinalIgnoreCase))
        {
            return CelTimingMode.OperaBusy;
        }

        throw new MachineOptionValidationException(
            "celTiming",
            value,
            $"Invalid --cel-timing value '{value}'; expected freedo or opera.");
    }

    private static CdromTimingMode ParseCdromTiming(
        string? value,
        CdromTimingMode fallback = CdromTimingMode.FreeDoCompatible)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "freedo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "freedo-compatible", StringComparison.OrdinalIgnoreCase))
        {
            return CdromTimingMode.FreeDoCompatible;
        }

        if (string.Equals(value, "opera", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "opera-cycle", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "cycle", StringComparison.OrdinalIgnoreCase))
        {
            return CdromTimingMode.OperaCycleBased;
        }

        throw new MachineOptionValidationException(
            "cdromTiming",
            value,
            $"Invalid --cd-timing value '{value}'; expected freedo or opera.");
    }

    private static CdSpeed ParseCdSpeed(string? value, CdSpeed fallback = CdSpeed.X2)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var text = value.Trim();
        if (string.Equals(text, "unbounded", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "none", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "max", StringComparison.OrdinalIgnoreCase))
        {
            return CdSpeed.Unbounded;
        }

        if (text.EndsWith('x') || text.EndsWith('X'))
        {
            text = text[..^1].Trim();
        }

        return text switch
        {
            "1" => CdSpeed.X1,
            "2" => CdSpeed.X2,
            "4" => CdSpeed.X4,
            "8" => CdSpeed.X8,
            "16" => CdSpeed.X16,
            "24" => CdSpeed.X24,
            "32" => CdSpeed.X32,
            _ => throw new MachineOptionValidationException(
                "cdSpeed",
                value,
                $"Invalid --cd-speed value '{value}'; expected unbounded or 1x, 2x, 4x, 8x, 16x, 24x, 32x."),
        };
    }

    private static MemoryConfiguration ParseMemoryConfiguration(
        string? value,
        MemoryConfiguration fallback = MemoryConfiguration.Dram2MbVram1Mb)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (MemoryLayout.TryParse(value, out MemoryConfiguration configuration))
        {
            return configuration;
        }

        throw new MachineOptionValidationException(
            "memory",
            value,
            $"Invalid --memory value '{value}'; expected 21, 22, 41, 42, 81, 82, E2, or F1 "
                + "(two-digit hexadecimal DRAM/VRAM megabytes), or a pair such as 4/2.");
    }

    private static PbusFormat? ParsePbusFormat(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "legacy" or "4do" => PbusFormat.Legacy,
            "opera" or "chain" => PbusFormat.OperaChain,
            _ => throw new ArgumentException(
                $"Invalid --pbus-format value '{value}'; expected legacy or opera.",
                nameof(value)),
        };
    }

    private static void ApplyPbusFormat(IPbusSource source, PbusFormat? format)
    {
        if (format is null)
        {
            return;
        }

        switch (source)
        {
            case PbusSource pbus:
                pbus.Format = format.Value;
                break;
            case ScriptedPbusSource scripted:
                scripted.Source.Format = format.Value;
                break;
        }
    }

    private static InputDeviceType[] ParseInputDevices(string? value)
    {
        var devices = new InputDeviceType[PbusEncoder.MaxPorts];
        Array.Fill(devices, InputDeviceType.Joypad);
        if (string.IsNullOrWhiteSpace(value))
        {
            return devices;
        }

        foreach (var item in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = item.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || separator == item.Length - 1)
            {
                throw new ArgumentException(
                    $"Invalid --input-device item '{item}'; expected <port>=<device>.",
                    nameof(value));
            }

            if (!int.TryParse(item[..separator], NumberStyles.Integer, CultureInfo.InvariantCulture, out var port)
                || port < 1
                || port > PbusEncoder.MaxPorts)
            {
                throw new ArgumentException(
                    $"Invalid --input-device port '{item[..separator]}'; expected 1-{PbusEncoder.MaxPorts}.",
                    nameof(value));
            }

            devices[port - 1] = ParseInputDevice(item[(separator + 1)..]);
        }

        return devices;
    }

    private static int? ParseActiveDevices(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            || count < 0
            || count > PbusEncoder.MaxPorts)
        {
            throw new ArgumentException(
                $"Invalid --active-devices value '{value}'; expected 0-{PbusEncoder.MaxPorts}.",
                nameof(value));
        }

        return count;
    }

    private static InputDeviceType ParseInputDevice(string value)
    {
        var text = value.Trim().Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal);
        return text.ToLowerInvariant() switch
        {
            "joypad" or "pad" or "gamepad" => InputDeviceType.Joypad,
            "flightstick" or "stick" => InputDeviceType.Flightstick,
            "mouse" => InputDeviceType.Mouse,
            "lightgun" or "gun" => InputDeviceType.Lightgun,
            "arcadelightgun" or "arcadegun" => InputDeviceType.ArcadeLightgun,
            "orbatak" or "orbataktrackball" or "trackball" => InputDeviceType.OrbatakTrackball,
            "none" or "empty" => InputDeviceType.None,
            _ => throw new ArgumentException(
                $"Invalid --input-device value '{value}'; expected joypad, flightstick, mouse, lightgun, "
                + "arcade-lightgun, orbatak-trackball, or none.",
                nameof(value)),
        };
    }

    private static string FormatInputDevices(InputDeviceType[] devices)
    {
        return string.Join(
            ',',
            devices.Select(static (device, index) => $"{index + 1}={DeviceName(device)}"));
    }

    private static string DeviceName(InputDeviceType device)
    {
        return device switch
        {
            InputDeviceType.Joypad => "joypad",
            InputDeviceType.Flightstick => "flightstick",
            InputDeviceType.Mouse => "mouse",
            InputDeviceType.Lightgun => "lightgun",
            InputDeviceType.ArcadeLightgun => "arcade-lightgun",
            InputDeviceType.OrbatakTrackball => "orbatak-trackball",
            InputDeviceType.None => "none",
            _ => device.ToString(),
        };
    }

    private static void ApplyInputDevices(
        IPbusSource source,
        InputDeviceType[] devices,
        int? activeDevices = null)
    {
        var count = 1;
        for (var i = 0; i < devices.Length; i++)
        {
            if (devices[i] is not (InputDeviceType.Joypad or InputDeviceType.None))
            {
                count = i + 1;
            }
        }

        count = activeDevices is { } active
            ? Math.Clamp(active, 0, PbusEncoder.MaxPorts)
            : count;
        switch (source)
        {
            case PbusSource pbus:
                for (var i = 0; i < devices.Length; i++)
                {
                    pbus.SetDevice(i, devices[i]);
                }

                pbus.SetControllerCount(count);
                break;
            case ScriptedPbusSource scripted:
                for (var i = 0; i < devices.Length; i++)
                {
                    scripted.Source.SetDevice(i, devices[i]);
                }

                scripted.Source.SetControllerCount(count);
                break;
            case InputManager input:
                for (var i = 0; i < devices.Length; i++)
                {
                    input.SetDevice(i, devices[i]);
                }

                input.ControllerCount = count;
                break;
        }
    }

    private static bool IsPlaylistPath(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".m3u", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    private static double? ParseOptionalUnitInterval(string? value, string option)
    {
        if (value is null)
        {
            return null;
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            || !double.IsFinite(parsed)
            || parsed is < 0 or > 1)
        {
            throw new ArgumentException($"{option} must be between 0 and 1.", option);
        }

        return parsed;
    }

    private static int ParseCpuClock(string? value, int fallback = EmulatorConstants.ArmClock)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        var text = value.Trim();
        var isMegahertz = text.EndsWith("mhz", StringComparison.OrdinalIgnoreCase);
        if (isMegahertz)
        {
            text = text[..^3].Trim();
        }
        else if (text.EndsWith('x') || text.EndsWith('X'))
        {
            text = text[..^1].Trim();
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || !double.IsFinite(number)
            || number <= 0)
        {
            throw new MachineOptionValidationException(
                "cpuClock",
                value,
                $"Invalid --cpu-clock value '{value}'; expected a multiplier such as 2x or a clock such as 25MHz.");
        }

        var clock = isMegahertz
            ? (int)Math.Round(number * 1_000_000.0)
            : (int)Math.Round(number * EmulatorConstants.ArmClock);
        if (clock < EmulatorConstants.ArmClock / 2 || clock > EmulatorConstants.ArmClock * 4)
        {
            throw new MachineOptionValidationException(
                "cpuClock",
                value,
                $"Invalid --cpu-clock value '{value}'; the clock must be between 0.5x and 4x "
                + $"({EmulatorConstants.ArmClock / 2_000_000.0:0.##}-{EmulatorConstants.ArmClock * 4 / 1_000_000.0:0.##} MHz).");
        }

        return clock;
    }

    private static VideoRecordingQuality ParseVideoRecordingQuality(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return VideoRecordingQuality.Medium;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "low" => VideoRecordingQuality.Low,
            "medium" => VideoRecordingQuality.Medium,
            "high" => VideoRecordingQuality.High,
            _ => throw new ArgumentException(
                "--record-quality must be low, medium, or high.",
                nameof(value)),
        };
    }

    private static VideoRecordingBackend ParseVideoRecordingBackend(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return VideoRecordingBackend.Ffmpeg;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "ffmpeg" or "cpu" => VideoRecordingBackend.Ffmpeg,
            "gpu" => VideoRecordingBackend.Gpu,
            _ => throw new ArgumentException(
                "--record-backend must be ffmpeg or gpu.",
                nameof(value)),
        };
    }

    private static VideoRecordingCodec ParseVideoRecordingCodec(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return VideoRecordingCodec.Auto;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "auto" => VideoRecordingCodec.Auto,
            "libx264" or "x264" => VideoRecordingCodec.LibX264,
            "nvenc" or "h264_nvenc" => VideoRecordingCodec.H264Nvenc,
            "qsv" or "h264_qsv" => VideoRecordingCodec.H264Qsv,
            "amf" or "h264_amf" => VideoRecordingCodec.H264Amf,
            "videotoolbox" or "h264_videotoolbox" => VideoRecordingCodec.H264Videotoolbox,
            "mpeg4" or "mpeg-4" => VideoRecordingCodec.Mpeg4,
            _ => throw new ArgumentException(
                "--record-codec must be auto, libx264, nvenc, qsv, amf, videotoolbox, or mpeg4.",
                nameof(value)),
        };
    }

    private static VideoRecordingResolution ParseVideoRecordingResolution(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return VideoRecordingResolution.Native;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "native" => VideoRecordingResolution.Native,
            "480p" or "640x480" => VideoRecordingResolution.Sd480,
            "720p" or "960x720" => VideoRecordingResolution.Hd720,
            "1080p" or "1440x1080" => VideoRecordingResolution.Hd1080,
            _ => throw new ArgumentException(
                "--record-resolution must be native, 480p, 720p, or 1080p.",
                nameof(value)),
        };
    }

    private static uint? ParseRandomSeed(string? value, uint? fallback = null)
    {
        if (value is null)
        {
            return fallback;
        }

        if (string.IsNullOrWhiteSpace(value)
            || string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(value, "random", StringComparison.OrdinalIgnoreCase))
        {
            return (uint)Random.Shared.NextInt64(0, (long)uint.MaxValue + 1);
        }

        var text = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        if (!uint.TryParse(
                text,
                value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? NumberStyles.HexNumber : NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var seed))
        {
            throw new MachineOptionValidationException(
                "randomSeed",
                value,
                $"Invalid --random-seed value '{value}'; expected default, random, or a 32-bit seed.");
        }

        return seed;
    }

    private static CpuBackendKind ParseCpuBackend(
        string? value,
        CpuBackendKind fallback = CpuBackendKind.Interpreter)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        if (string.Equals(value, "interpreter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "int", StringComparison.OrdinalIgnoreCase))
        {
            return CpuBackendKind.Interpreter;
        }

        if (string.Equals(value, "jit", StringComparison.OrdinalIgnoreCase))
        {
            return CpuBackendKind.Jit;
        }

        throw new MachineOptionValidationException(
            "cpuBackend",
            value,
            $"Invalid --cpu-backend value '{value}'; expected interpreter or jit.");
    }

    private static FixMode ParseFixMode(string value)
    {
        var text = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        if (!uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits))
        {
            throw new MachineOptionValidationException(
                "fixMode",
                value,
                $"Invalid --fix-mode value '{value}'; expected hexadecimal bits such as 0x20.");
        }

        return (FixMode)bits;
    }

    private static bool TryTakeOption(string[] args, string option, out string value, out string[] remaining)
    {
        var index = Array.FindIndex(args, arg => string.Equals(arg, option, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            value = string.Empty;
            remaining = args;
            return false;
        }

        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Option '{option}' requires a value.", nameof(args));
        }

        value = args[index + 1];
        remaining = args.Where((_, i) => i != index && i != index + 1).ToArray();
        return true;
    }

    private static bool HasFlag(string[] args, string flag)
    {
        foreach (var arg in args)
        {
            if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static List<string> GetOptionValues(string[] args, string option)
    {
        var values = new List<string>();
        for (var i = 0; i + 1 < args.Length; i++)
        {
            if (!string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values.Add(args[i + 1]);
                i++;
            }
        }

        return values;
    }

    private static int[] ParseCheckpoints(string? specification)
    {
        if (string.IsNullOrWhiteSpace(specification))
        {
            return [];
        }

        var frames = new SortedSet<int>();
        foreach (var part in specification.Split(
            [',', ';', ' '],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var frame)
                || frame <= 0)
            {
                throw new ArgumentException(
                    $"Invalid checkpoint frame '{part}'. Checkpoints must be positive integers.",
                    nameof(specification));
            }

            frames.Add(frame);
        }

        return [.. frames];
    }

    private static int? ParseGdbPort(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port)
            || port is < 0 or > 65535)
        {
            throw new ArgumentException("--gdb must be a localhost TCP port between 0 and 65535.", nameof(value));
        }

        return port;
    }

    private static ParsedOptions ParseGameSettings(string[] args, int startIndex = 2)
    {
        var options = new ParsedOptions();
        string subcommand = args.Length > startIndex && !args[startIndex].StartsWith("--", StringComparison.Ordinal)
            ? args[startIndex].ToLowerInvariant()
            : "show";
        bool isClear = string.Equals(subcommand, "clear", StringComparison.OrdinalIgnoreCase);
        bool isSet = string.Equals(subcommand, "set", StringComparison.OrdinalIgnoreCase);
        for (var i = startIndex; i < args.Length; i++)
        {
            string arg = args[i];
            if (string.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase))
            {
                options.Json = true;
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (string.Equals(arg, "--game", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(arg, "--path", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        options.Values[arg] = args[++i];
                        continue;
                    }

                    throw new ArgumentException($"Option '{arg}' requires a value.", nameof(args));
                }

                bool isSettingOption = Array.Exists(
                    GameSettingOptions,
                    item => string.Equals(item.Option, arg, StringComparison.OrdinalIgnoreCase));
                if (isClear)
                {
                    if (string.Equals(arg, "--all", StringComparison.OrdinalIgnoreCase) || isSettingOption)
                    {
                        options.Values[arg] = "true";
                        continue;
                    }

                    throw new ArgumentException(
                        $"Unknown option '{arg}' for settings game clear.",
                        nameof(args));
                }

                if (isSet && isSettingOption)
                {
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        options.Values[arg] = args[++i];
                        continue;
                    }

                    throw new ArgumentException($"Option '{arg}' requires a value.", nameof(args));
                }

                throw new ArgumentException(
                    $"Unknown option '{arg}' for settings game {subcommand}.",
                    nameof(args));
            }

            options.Positional ??= arg;
        }

        return options;
    }

    private static ParsedOptions Parse(string[] args, int startIndex = 1)
    {
        var options = new ParsedOptions();
        for (var i = startIndex; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--json", StringComparison.OrdinalIgnoreCase))
            {
                options.Json = true;
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (ParsedOptions.BooleanOptions.Contains(arg))
                {
                    options.Values[arg] = "true";
                    continue;
                }

                if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    options.Values[arg] = args[++i];
                }
                else if (ParsedOptions.OptionalValueOptions.Contains(arg))
                {
                    options.Values[arg] = "true";
                }
                else
                {
                    throw new ArgumentException($"Option '{arg}' requires a value.", nameof(args));
                }

                continue;
            }

            options.Positional ??= arg;
        }

        return options;
    }

    private static void PrintUsage()
    {
        Console.WriteLine($"{FiveDoVersion.ProductName} {FiveDoVersion.Version}");
        Console.WriteLine(Localizer.Translate("cli.usage"));
        Console.WriteLine();
        Console.WriteLine(Localizer.Translate("cli.commands"));
        Console.WriteLine("  run [disc] [--bios path] [--bios2 path] [--bios-auto folder] [--allow-unsigned-discs] [--frames N] [--state-in path] [--state-out path]");
        Console.WriteLine("             [--frame-out path] [--hardware-dump path] [--audio null|wav|openal] [--audio-device name] [--audio-buffer 20..500] [--audio-sync -512..512] [--audio-swap] [--wav-out path] [--volume 0..1] [--cd-volume 0..1] [--mute-cd] [--cd-trace path] [--cd-transcript path] [--cd-commands path] [--cd-register-trace path]");
        Console.WriteLine("             [--clio-trace path] [--fiq-trace path] [--kprint path] [--kprint-pc path]");
        Console.WriteLine("             [--watch-lowmem path] [--watch-from-frame N] [--watch-start N] [--watch-end N]");
        Console.WriteLine("             [--dump-ram path] [--dump-ram-offset N] [--dump-ram-length N]");
        Console.WriteLine("             [--dump-dsp prefix] [--input-script path] [--input-lua path] [--script-base absolute|state] [--autopilot road] [--progress N] [--cel-trace path] [--cel-profile] [--clio-timer-trace path] [--clio-read-trace path] [--pbus-trace path]");
        Console.WriteLine("             [--capture-dir path] [--capture-every N] [--nvram path] [--high-res] [--true-2x] [--deinterlace auto|bob|weave|blend] [--prefetch]");
        Console.WriteLine("             [--record-gif path] [--record-fps 1..60] [--record-gif-fps 1..60] [--record-frames N] [--record-mp4 path]");
        Console.WriteLine("             [--record-backend ffmpeg|gpu] [--record-quality low|medium|high] [--record-codec auto|libx264|nvenc|qsv|amf|videotoolbox|mpeg4]");
        Console.WriteLine("             [--record-bitrate 0..100000] [--record-resolution native|480p|720p|1080p] [--record-mp4-fps 0..60]");
        Console.WriteLine("             [--nvram-mode global|per-game] [--nvram-version 0-9] [--nvram-dir path]");
        Console.WriteLine("             [--profile compatible|accuracy|performance|custom]");
        Console.WriteLine("             [--game-profile path] [--region auto|ntsc|pal1|pal2] [--arm-timing freedo|arm60] [--clio-timers freedo|opera] [--cel-timing freedo|opera]");
        Console.WriteLine("             [--cd-timing freedo|opera] [--cd-speed unbounded|1x|2x|4x|8x|16x|24x|32x]");
        Console.WriteLine("             [--memory 21|22|41|42|81|82|E2|F1|DRAM/VRAM]");
        Console.WriteLine("             [--input-device 1=joypad,2=mouse,...] [--active-devices 0-8] [--pbus-format legacy|opera]");
        Console.WriteLine("             [--cpu-clock 0.5x-4x|6.25-50MHz] [--cpu-backend interpreter|jit]");
        Console.WriteLine("             [--opera-dipir] [--opera-soft-reset] [--swi-hle] [--swi-comments]");
        Console.WriteLine("             [--random-seed default|random|SEED] [--poke ADDR=HEX] [--fix-mode 0xMASK] [--no-game-fixes] [--realtime] [--gdb port] [--json]");
        Console.WriteLine("             [--cheat path] [--cheat-code code] [--cheat-auto] [--cheats-dir path]");
        Console.WriteLine("             [--patch file] [--patch-dir path] [--no-game-patches]");
        Console.WriteLine("             [--checkpoints 3000,6000,12000] [--audio-hash] [--state-hash] [--cycle-classes] [--clio-timer-stats]");
        Console.WriteLine("             [--capture-frames 3000,6000] [--capture-dir path]");
        Console.WriteLine("             [--movie-record path] [--movie-play path] [--movie-verify] [--movie-no-state]");
        Console.WriteLine("             [--playlist path] [--swap-at N --swap-disc path]");
        Console.WriteLine("             [--ode-root dir]");
        Console.WriteLine("                                       Emit deterministic checkpoint samples and optional frame images.");
        Console.WriteLine("  trace [disc] --bios path [--bios2 path] [--bios-auto folder] [--allow-unsigned-discs] [--frames N] [--trace-frames N] [--ring N]");
        Console.WriteLine("             [--stop-pc 0xADDR] [--stop-kprint text] [--stop-cd 0xCMD]");
        Console.WriteLine("             [--stop-invalid] [--count N] [--out path] [--dump-dsp prefix]");
        Console.WriteLine("             [--dsp-trace path] [--input-script path] [--nvram path] [--high-res] [--true-2x] [--deinterlace auto|bob|weave|blend] [--prefetch]");
        Console.WriteLine("             [--nvram-mode global|per-game] [--nvram-version 0-9] [--nvram-dir path]");
        Console.WriteLine("             [--profile compatible|accuracy|performance|custom]");
        Console.WriteLine("             [--game-profile path] [--region auto|ntsc|pal1|pal2] [--arm-timing freedo|arm60] [--clio-timers freedo|opera] [--cel-timing freedo|opera]");
        Console.WriteLine("             [--cd-timing freedo|opera] [--cd-speed unbounded|1x|2x|4x|8x|16x|24x|32x]");
        Console.WriteLine("             [--memory 21|22|41|42|81|82|E2|F1|DRAM/VRAM]");
        Console.WriteLine("             [--input-device 1=joypad,2=mouse,...] [--active-devices 0-8] [--pbus-format legacy|opera]");
        Console.WriteLine("             [--cpu-clock 0.5x-4x|6.25-50MHz] [--cpu-backend interpreter|jit]");
        Console.WriteLine("             [--opera-dipir] [--opera-soft-reset] [--swi-hle]");
        Console.WriteLine("             [--random-seed default|random|SEED] [--fix-mode 0xMASK] [--no-game-fixes]");
        Console.WriteLine("             [--dump-ram path] [--dump-ram-offset N] [--dump-ram-length N]");
        Console.WriteLine("             Runs the machine and records a diagnostic instruction ring buffer.");
        Console.WriteLine("  info <disc> [--json]                 Disc geometry, volume header, and game ID.");
        Console.WriteLine("  gamedb stats [folder] [--json]       Embedded game-database count and local coverage.");
        Console.WriteLine("  gamedb scan <folder> --out path      Derive XML records from disc IDs and filenames.");
        Console.WriteLine("  gamedb export --out path             Export the embedded game database.");
        Console.WriteLine("  gamedb merge <path> --out path       Merge a fragment into the embedded database.");
        Console.WriteLine("  disc patch <iso|bin|img|chd> --patch patch.ips|patch.bps|patch.xdelta --out patched.iso|patched.chd [--source-sha256 HEX] [--target-sha256 HEX] [--chd-parent PARENT]");
        Console.WriteLine("  disc patch inspect <patch> [--source iso|bin|img|chd] [--chd-parent PARENT] [--json]");
        Console.WriteLine("  patch list --game <gameId|disc> [--verify] [--patch-dir path] [--json]");
        Console.WriteLine("  patch import <patch> --game <gameId|disc>|--global [--name NAME] [--enable]");
        Console.WriteLine("                     [--group GROUP] [--author AUTHOR] [--notes TEXT] [--order N] [--games IDS]");
        Console.WriteLine("                     [--sha256 HEX] [--patch-dir path] [--json]");
        Console.WriteLine("  patch enable|disable|remove <id> --game <gameId|disc> [--global] [--patch-dir path] [--json]");
        Console.WriteLine("  patch scan [dir] [--import --game <gameId|disc>|--global] [--enable] [--no-recursive] [--json]");
        Console.WriteLine("  patch verify --game <gameId|disc> [--source image] [--no-files] [--patch-dir path] [--json]");
        Console.WriteLine("                                       Apply IPS/BPS/xdelta3 patches in memory without writing a new image.");
        Console.WriteLine("  disc convert <disc> --out path [--format iso|bin|cue|chd]");
        Console.WriteLine("                                       Convert a data-only image and verify the game ID.");
        Console.WriteLine("  disc tracks <disc> [--json]          List every ISO/BIN/CUE/CHD/CDI/NRG/MDS/CCD/ZIP/7z track.");
        Console.WriteLine("  disc playlist <m3u> [--json]        List multi-disc playlist entries.");
        Console.WriteLine("  disc audio <disc> --track N --out path.wav [--json]");
        Console.WriteLine("                                       Extract a CD-DA track to a 44.1 kHz stereo WAV.");
        Console.WriteLine("  disc dump <disc> --out path [--sector N] [--count N]");
        Console.WriteLine("                                       Write raw 2048-byte sectors for diagnostics.");
        Console.WriteLine("  library list [--folder dir] [--compat] [--scan-cache path] [--json]");
        Console.WriteLine("                                       List every library game, optionally with its compatibility grade.");
        Console.WriteLine("  library verify [--folder dir] [--dat path] [--cache path] [--json]");
        Console.WriteLine("                                       Verify every library disc and update the health cache.");
        Console.WriteLine("  library completion [--folder dir] [--status all|unset|playing|completed|abandoned] [--json]");
        Console.WriteLine("                     [--game path --set unset|playing|completed|abandoned] [--state path] [--scan-cache path]");
        Console.WriteLine("                                       List or set per-game completion state in library-state.json.");
        Console.WriteLine("  library note --game path [--set note | --clear] [--state path] [--json]");
        Console.WriteLine("               [--folder dir [--query text] [--all]] [--scan-cache path]");
        Console.WriteLine("                                       Show or edit private per-game notes in library-state.json.");
        Console.WriteLine("  library data --game path [--save dir] [--screenshots dir] [--cheats dir] [--covers dir]");
        Console.WriteLine("                     [--metadata path] [--state path] [--json]");
        Console.WriteLine("                                       Show save-state, screenshot, recording, cheat, patch, cover, and metadata usage.");
        Console.WriteLine("  library clean [--folder dir] [--dry-run] [--confirm] [--save dir] [--screenshots dir]");
        Console.WriteLine("                     [--cheats dir] [--covers dir] [--metadata path] [--state path] [--json]");
        Console.WriteLine("                                       Preview or remove data that no longer belongs to a library game.");
        Console.WriteLine("  metadata lookup <title> [--game-id ID] [--url URL] [--cache path] [--write [path]] [--json]");
        Console.WriteLine("                                       Match an external library-metadata catalog and cache it.");
        Console.WriteLine("  metadata media <disc> --add path|--remove path|--list [--metadata path] [--game-id ID] [--json]");
        Console.WriteLine("                                       Attach, detach, or list manual media files for a game.");
        Console.WriteLine("  covers update [--url URL] [--catalog path] [--cache dir] [--force] [--json]");
        Console.WriteLine("                                       Refresh the online cover catalog.");
        Console.WriteLine("  covers download [--folder dir] [--all] [--catalog path] [--cache dir] [--dry-run] [--json]");
        Console.WriteLine("                                       Resolve and download covers for the library, or the full pack.");
        Console.WriteLine("  covers match <title> [--threshold N] [--catalog path] [--json]");
        Console.WriteLine("                                       Show the best cover-catalog matches for a title.");
        Console.WriteLine("  covers verify [--catalog path] [--cache dir] [--fix] [--json]");
        Console.WriteLine("                                       Verify cached cover images against the catalog.");
        Console.WriteLine("  covers cache path|clear [--cache dir] [--json]");
        Console.WriteLine("                                       Show or clear the online cover cache.");
        Console.WriteLine("  fs list <disc> [--json]              List the 3DO (Opera FS) file tree.");
        Console.WriteLine("  fs extract <disc> --out dir [--filter prefix]");
        Console.WriteLine("                                       Extract files from a 3DO disc image.");
        Console.WriteLine("  bios info <path> [--json]            BIOS size, MD5, region, and Anvil detection.");
        Console.WriteLine("  bios list|scan <folder> [--recursive] [--json]  List and validate BIOS images.");
        Console.WriteLine("  bios discover [--folder dir] [--recursive] [--json]");
        Console.WriteLine("                                       Search the default BIOS folders and report the best image.");
        Console.WriteLine("  bios select <disc> --folder <dir> [--allow-unsigned-discs] [--json]      Auto-select a BIOS for a disc.");
        Console.WriteLine("  doctor [--json] [--strict] [--folder dir] [--recursive]");
        Console.WriteLine("                                       Host, session, library, input, and BIOS diagnostics; paste into an issue.");
        Console.WriteLine("  nvram path [disc] [--mode global|per-game] [--version 0-9] [--dir path] [--json]");
        Console.WriteLine("                                       Resolve the NVRAM image for a game.");
        Console.WriteLine("  nvram list [--dir path] [--json]    List global and per-game NVRAM images.");
        Console.WriteLine("  nvram export [disc] --out path [--mode ...] [--version N] [--dir path]");
        Console.WriteLine("  nvram import [disc] --in path [--mode ...] [--version N] [--dir path]");
        Console.WriteLine("  nvram reset [disc] [--mode ...] [--version N] [--dir path]");
        Console.WriteLine("                                       Back up, restore, or clear NVRAM data.");
        Console.WriteLine("  settings validate [path] [--path path] [--json]");
        Console.WriteLine("                                       Check settings.json syntax and schema version.");
        Console.WriteLine("  settings migrate [path] [--path path] [--json]");
        Console.WriteLine("                                       Normalize and rewrite settings at the current version.");
        Console.WriteLine("  settings game show --game <gameId|disc> [--path path] [--json]");
        Console.WriteLine("  settings game path --game <gameId|disc> [--path path] [--json]");
        Console.WriteLine("                                       Print the game's editable per-game JSON configuration path.");
        Console.WriteLine("  settings game set --game <gameId|disc> [--renderer ...] [--output ...] [--filter ...] [--aspect ...]");
        Console.WriteLine("                    [--custom-aspect N] [--overscan left,top,right,bottom] [--vsync true|false]");
        Console.WriteLine("                    [--audio-device name|default] [--volume 0..1] [--input-devices joypad,...]");
        Console.WriteLine("                    [--active-input-devices 0..8|automatic] [--region ntsc|pal1|pal2]");
        Console.WriteLine("                    [--arm-timing ...] [--clio-timers ...] [--cel-timing ...] [--cd-timing ...]");
        Console.WriteLine("                    [--cd-speed ...] [--cpu-clock 0.5..4] [--memory ...] [--cpu-backend ...]");
        Console.WriteLine("                    [--random-seed default|0xHEX] [--fix-mode 0xMASK] [--high-res true|false]");
        Console.WriteLine("                    [--true-2x true|false] [--deinterlace ...] [--opera-dipir true|false]");
        Console.WriteLine("                    [--opera-soft-reset true|false] [--swi-hle true|false] [--cd-volume 0..1]");
        Console.WriteLine("                    [--cd-mute true|false] [--run-ahead 0..2] [--frame-delay 0..8] [--vrr true|false]");
        Console.WriteLine("                    [--audio-sync -512..512] [--nvram-storage ...] [--nvram-version 0..9]");
        Console.WriteLine("                    [--bios-md5 HEX32|automatic] [--path path] [--json]");
        Console.WriteLine("  settings game clear --game <gameId|disc> [--all] [--renderer] [--output] [--filter] [--aspect]");
        Console.WriteLine("                      [--custom-aspect] [--overscan] [--vsync] [--audio-device] [--volume] [--input-devices]");
        Console.WriteLine("                      [--active-input-devices] [--region] [--arm-timing] [--clio-timers] [--cel-timing]");
        Console.WriteLine("                      [--cd-timing] [--cd-speed] [--cpu-clock] [--memory] [--cpu-backend] [--random-seed]");
        Console.WriteLine("                      [--fix-mode] [--high-res] [--true-2x] [--deinterlace] [--opera-dipir]");
        Console.WriteLine("                      [--opera-soft-reset] [--swi-hle] [--cd-volume] [--cd-mute] [--run-ahead]");
        Console.WriteLine("                      [--frame-delay] [--vrr] [--audio-sync] [--nvram-storage] [--nvram-version]");
        Console.WriteLine("                      [--bios-md5] [--path path] [--json]");
        Console.WriteLine("                                       Show, set, or clear per-game overrides.");
        Console.WriteLine("  settings profiles [--json]           List named configuration profiles under the data directory.");
        Console.WriteLine("  settings options [--format markdown|text] [--json]");
        Console.WriteLine("                                       List the validated machine-option registry.");
        Console.WriteLine("  --config-profile <name>              Use profiles/<name> for settings, NVRAM, cheats, and logs.");
        Console.WriteLine("  --locale <code>                      Use a UI locale (for example en, de, ja, or pt-br) for this command.");
        Console.WriteLine("  --list-locales                       List the embedded UI locales.");
        Console.WriteLine("  --portable                           Store settings, NVRAM, cheats, and logs beside the executable.");
        Console.WriteLine("  cheat search --state path --value N [--size 8|16|32] [--scan results.json] [--compare equal] [--out results.json] [--json]");
        Console.WriteLine("  cheat list|add|enable|disable|remove|import|export --game ID [--dir path] [--json]");
        Console.WriteLine("                                       Manage per-game cheats. add needs --name and --code;");
        Console.WriteLine("                                       import/export use --in/--out. See docs/Cheats.md.");
        Console.WriteLine("  memory read --state path [--region dram|vram|all] [--address N] [--length N] [--bytes-per-row N] [--out path] [--json]");
        Console.WriteLine("                                       Show captured DRAM/VRAM at an address from a save state.");
        Console.WriteLine("  memory search --state path [--region dram|vram|all] --type string|hex|byte|word|dword --value Q [--ignore-case] [--limit N] [--json]");
        Console.WriteLine("                                       Find text, hex bytes, or 8/16/32-bit values in captured memory.");
        Console.WriteLine("  movie info <movie> [--json]          Movie metadata without running the emulator.");
        Console.WriteLine("  movie record <disc> --out <movie> [run options]");
        Console.WriteLine("                                       Record deterministic PBUS input while running.");
        Console.WriteLine("  movie play <movie> [--disc path] [run options]");
        Console.WriteLine("  movie timeline export <movie> --out <script>");
        Console.WriteLine("  movie timeline apply <script> <movie> --out <movie>");
        Console.WriteLine("  movie timeline set <script> --frame N --buttons A,B [--out <script>]");
        Console.WriteLine("                                       Play a movie; the embedded state is optional.");
        Console.WriteLine("  movie verify <movie> [--disc path] [--json]");
        Console.WriteLine("                                       Replay a movie and compare recorded evidence.");
        Console.WriteLine("  movie branch <movie> --frame N --out <movie>");
        Console.WriteLine("                                       Keep frames before N for a new branch. See docs/Tas.md.");
        Console.WriteLine("  audio analyze <wav> [--json]         WAV format, peak, RMS, clipping, and DC offset.");
        Console.WriteLine("  state inspect <path> [--json]        Save-state header and section table.");
        Console.WriteLine("  state import-4do <file> --bios <path> [--out <state>]");
        Console.WriteLine("                                       Import a 4DO .4dosav into a 5DO state.");
        Console.WriteLine("  state export-4do <state> [--out <file>]");
        Console.WriteLine("                                       Export a 5DO state as a 4DO .4dosav.");
        Console.WriteLine("  state slots <dir> [--game <id>] [--count N] [--json]");
        Console.WriteLine("                                       List per-game numbered save slots and metadata.");
        Console.WriteLine("  disasm <file> [--offset N] [--count N] [--base 0xADDR]");
        Console.WriteLine("                                       Disassemble raw little-endian ARM words.");
        Console.WriteLine("  bench [--frames N] [--profile P] [--cpu-clock C] [--memory M] [--swi-hle] [--latency] [--json]");
        Console.WriteLine("                                       Synthetic-ROM frame benchmark.");
        Console.WriteLine("  selftest [--json]                    Determinism and state roundtrip checks for every named profile.");
        Console.WriteLine("  netplay host <disc> --bios <path> [--port N] [--delay N] [--frames N] [--auto-delay]");
        Console.WriteLine("  netplay join <host> <disc> --bios <path> [--port N] [--delay N] [--frames N] [--auto-delay]");
        Console.WriteLine("                                       Direct-IP two-player netplay over TCP control and UDP input.");
        Console.WriteLine("  netplay host <disc> --bios <path> --lobby <url> [--lobby-name N] [--auto-delay]");
        Console.WriteLine("  netplay join <code> <disc> --bios <path> --lobby <url> [--lobby-name N] [--auto-delay]");
        Console.WriteLine("                                       Lobby-assisted netplay with UDP punch and relay fallback.");
        Console.WriteLine("  ipc info [--json]                    Show the local control-socket endpoint and token file.");
        Console.WriteLine("  ipc token [--rotate] [--json]        Print the control token, optionally rotating it.");
        Console.WriteLine("  ipc status|game|frame|paused|fps [--json]");
        Console.WriteLine("                                       Query a running 5DO desktop session.");
        Console.WriteLine("  ipc start [--disc path]|stop|pause|resume [--json]");
        Console.WriteLine("                                       Control a running 5DO desktop session.");
        Console.WriteLine("  ipc save|load [--slot N] [--json]    Save or load a numbered state slot.");
        Console.WriteLine("  ipc screenshot|cheats|patches [--json]");
        Console.WriteLine("  ipc cheat <name> --enable|--disable [--json]");
        Console.WriteLine("  ipc patch <id> --enable|--disable [--json]");
        Console.WriteLine("  ipc call <json> [--json]             Send a raw protocol request object.");
        Console.WriteLine("                                       Local-only control socket for Stream Deck, OBS, and scripts.");
        Console.WriteLine("                                       See docs/IpcControl.md.");
        Console.WriteLine("  update [check|download|install] [--force] [--yes] [--json]");
        Console.WriteLine("                                       Check GitHub, download and verify the platform");
        Console.WriteLine("                                       bundle, or stage it for automatic install.");
        Console.WriteLine("  ffmpeg status|install [--force] [--json]");
        Console.WriteLine("                                       Download and verify FFmpeg for MP4 recording.");
        Console.WriteLine();
        Console.WriteLine(Localizer.Translate("cli.options"));
        Console.WriteLine(Localizer.Translate("cli.locale_option"));
        Console.WriteLine(Localizer.Translate("cli.list_locales_option"));
        Console.WriteLine("  -v, --version  Show version");
        Console.WriteLine("  -h, --help     Show help");
        Console.WriteLine("  --no-update-check  Skip the interactive startup update check.");
    }

    /// <summary>Requests 1 ms timer resolution while a real-time CLI run is active.</summary>
    private static class RealtimeTimer
    {
        private static int _depth;

        internal static void Begin()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            if (Interlocked.Increment(ref _depth) == 1)
            {
                _ = timeBeginPeriod(1);
            }
        }

        internal static void End()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            if (Interlocked.Decrement(ref _depth) == 0)
            {
                _ = timeEndPeriod(1);
            }
        }

        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint timeBeginPeriod(uint period);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint timeEndPeriod(uint period);
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class ParsedOptions
    {
        internal static readonly HashSet<string> BooleanOptions = new(StringComparer.OrdinalIgnoreCase)
        {
            "--all",
            "--allow-patched",
            "--allow-unsigned-discs",
            "--audio-hash",
            "--audio-swap",
            "--cel-profile",
            "--cheat-auto",
            "--clear",
            "--clio-timer-stats",
            "--compat",
            "--confirm",
            "--cycle-classes",
            "--disabled",
            "--dry-run",
            "--enable",
            "--fix",
            "--force",
            "--global",
            "--high-res",
            "--ignore-case",
            "--include-known",
            "--import",
            "--json",
            "--latency",
            "--list-locales",
            "--movie-no-state",
            "--movie-verify",
            "--mute-cd",
            "--no-files",
            "--no-game-fixes",
            "--no-game-patches",
            "--no-recursive",
            "--no-update-check",
            "--opera-dipir",
            "--opera-soft-reset",
            "--overwrite",
            "--prefer-anvil",
            "--prefetch",
            "--realtime",
            "--recursive",
            "--require-kanji",
            "--state-hash",
            "--stop-invalid",
            "--swi-comments",
            "--swi-hle",
            "--true-2x",
            "--verify",
            "--yes",
        };

        internal static readonly HashSet<string> OptionalValueOptions = new(StringComparer.OrdinalIgnoreCase)
        {
            "--write",
        };

        internal Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal bool Json { get; set; }

        internal string? Positional { get; set; }

        internal string? Get(string name)
        {
            return Values.TryGetValue(name, out var value) ? value : null;
        }

        internal int GetInt(string name, int fallback)
        {
            var value = Get(name);
            if (value is null)
            {
                return fallback;
            }

            return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? (int)uint.Parse(value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : int.Parse(value, CultureInfo.InvariantCulture);
        }

        internal uint? GetUInt32(string name, uint? fallback)
        {
            var value = Get(name);
            if (value is null)
            {
                return fallback;
            }

            var text = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? value[2..]
                : value;
            return uint.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
    }
}
/// <summary>Minimal ARM encoder for the CLI's synthetic-ROM self test and benchmark.</summary>
internal static class Arm
{
    private const uint Al = 14;

    internal static uint Mov(int rd, uint value)
    {
        return DpImmediate(13, rd, 0, value);
    }

    internal static uint Mvn(int rd, uint value)
    {
        return DpImmediate(15, rd, 0, value);
    }

    internal static uint AddImmediate(int rd, int rn, uint value)
    {
        return DpImmediate(4, rd, rn, value);
    }

    internal static uint StrImmediate(int rd, int rn, int offset)
    {
        return 0x04000000u | (1u << 24) | (1u << 23) | ((uint)rn << 16) | ((uint)rd << 12) | ((uint)offset & 0xfff);
    }

    internal static uint Branch(uint target, uint pc)
    {
        var offset = unchecked((target - (pc + 8)) >> 2) & 0xffffff;
        return (Al << 28) | 0x0a000000u | offset;
    }

    private static uint DpImmediate(int opcode, int rd, int rn, uint immediate)
    {
        return (Al << 28) | 0x02000000u | ((uint)opcode << 21) | ((uint)rn << 16) | ((uint)rd << 12) | EncodeImmediate(immediate);
    }

    private static uint EncodeImmediate(uint value)
    {
        for (var rotate = 0; rotate < 16; rotate++)
        {
            var candidate = RotateLeft(value, rotate * 2);
            if ((candidate & ~0xffu) == 0)
            {
                return ((uint)rotate << 8) | candidate;
            }
        }

        throw new ArgumentException($"The value 0x{value:x8} cannot be encoded as an ARM immediate.", nameof(value));
    }

    private static uint RotateLeft(uint value, int count)
    {
        count &= 31;
        return count == 0 ? value : (value << count) | (value >> (32 - count));
    }
}
