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
    private static IAppLogger _logger = NullAppLogger.Instance;

    internal static IAppLogger Logger => _logger;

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

        _logger = SerilogAppLogger.Create(LogCategory.Host);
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
            IAppLogger logger = _logger;
            logger.Information(string.Create(CultureInfo.InvariantCulture, $"CLI command {args[0]} starting."));
            if (privacySettings.EnableLaunchStatistics && !IsDiagnosticCommand(args[0]))
            {
                ApplicationStatsClient.TrackLaunch(_logger);
            }
            try
            {
                return args[0] switch
                {
                    "--version" or "-v" => Version(),
                    "--help" or "-h" or "help" => Help(),
                    "run" => Run(args),
                    "trace" => TraceCommand(args),
                    "info" => InfoCommand.Run(args),
                    "gamedb" => GameDbCommand.Run(args),
                    "disc" => DiscCommand.Run(args),
                    "patch" => PatchCommand.Run(args),
                    "library" => LibraryCommand.Run(args),
                    "covers" => CoverCommand.Run(args),
                    "metadata" => MetadataCommand.Run(args),
                    "settings" => SettingsCommand.Run(args),
                    "fs" => FsCommand.Run(args),
                    "bios" => BiosCommand.Run(args),
                    "cheat" => CheatCommand.Run(args),
                    "memory" => MemoryCommand.Run(args),
                    "nvram" => NvramCommand.Run(args),
                    "movie" => MovieCommand.Run(args),
                    "audio" => AudioCommand.Run(args),
                    "diagnostics" => DiagnosticsCommand.Run(args),
                    "doctor" => DoctorCommand.Run(args),
                    "state" => StateCommand.Run(args),
                    "bench" => BenchCommand.Run(args),
                    "netplay" => NetplayCommand.Run(args),
                    "ipc" => IpcCommand.Run(args),
                    "selftest" => SelfTestCommand.Run(args),
                    "disasm" => DisassembleCommand.Run(args),
                    "update" => UpdateCommand.Run(args),
                    "ffmpeg" => FfmpegCommand.Run(args),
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
                logger.WithoutBugReport().Warning(
                    string.Create(CultureInfo.InvariantCulture, $"CLI command {args[0]} failed."),
                    exception);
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
                    string.Create(CultureInfo.InvariantCulture, $"CLI command {args[0]} could not load a required 5DO type."),
                    exception);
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
                logger.Error(
                    string.Create(CultureInfo.InvariantCulture, $"CLI command {args[0]} terminated unexpectedly."),
                    exception);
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

    internal sealed record BiosLoadResult(
        BiosImage? Image,
        string? PrimaryPath,
        string? SecondaryPath,
        BiosSelection? Selection,
        string Source);

    internal static BiosLoadResult LoadBios(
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
            _logger.Debug("Startup update check failed.", exception);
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


    private static int Help()
    {
        PrintUsage();
        return 0;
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
    internal static int Run(string[] args)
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

            disc = DiscImageFactory.Open(discPath, prefetch: HasFlag(args, "--prefetch"), logger: _logger);
            gameId = GameId.Compute(disc);
            gameRecord = GameDatabase.Default.FindByChecksum(gameId);
            if (options.Get("--input-device") is null && !string.IsNullOrWhiteSpace(gameRecord?.InputDevices))
            {
                inputDevices = ParseInputDevices(gameRecord.InputDevices);
            }

            GamePatchApplyResult? patches = PatchCommand.ApplyGamePatchesForRun(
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
                $"warning: movie patch set {PatchCommand.DescribePatchSet(movie.Header.PatchSetHash)} differs "
                + $"from the active patch set {PatchCommand.DescribePatchSet(patchSetHash)}.");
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
                _logger.Debug("The GIF recorder could not be finalized after a failed run.", exception);
            }

            try
            {
                mp4Recorder?.Complete();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                _logger.Debug("The MP4 recorder could not be finalized after a failed run.", exception);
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

            disc = DiscImageFactory.Open(discPath, prefetch: HasFlag(args, "--prefetch"), logger: _logger);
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
            _logger.Debug("Trace stopped at the requested instruction or output limit.");
            stopped = true;
        }
        catch (TraceLimitReachedException)
        {
            _logger.Debug("Trace stopped after reaching the configured frame limit.");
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












    internal static void EnsureParentDirectory(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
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

    internal static NvramImage LoadNvramImage(string path, IReadOnlyList<string> fallbackPaths)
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

    internal static NvramStorageMode ParseNvramStorageMode(string? value)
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

    internal static int ParseNvramVersion(string? value)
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







    internal static FiveDoMachine CreateSyntheticMachine(EmulatorTuning? tuning = null)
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
                out var openAlError,
                _logger);
            if (output is null)
            {
                _logger.ForCategory(LogCategory.Audio)
                    .WithoutBugReport()
                    .Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"OpenAL is unavailable; audio is silent ({openAlError ?? "unknown error"})."));

                return new AudioOutput(null, null, hashAudio);
            }

            IAppLogger audioLogger = _logger.ForCategory(LogCategory.Audio);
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
                        audioLogger.WithoutBugReport().Warning(notice.Message);
                    }
                    else
                    {
                        audioLogger.Information(notice.Message);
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

    internal static uint FrameHash(FiveDoMachine machine)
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

    internal static EmulationProfile ParseEmulationProfile(string? value)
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

    internal static MemoryConfiguration ParseMemoryConfiguration(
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

    internal static int ParseCpuClock(string? value, int fallback = EmulatorConstants.ArmClock)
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

    internal static bool HasFlag(string[] args, string flag)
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

    internal static ParsedOptions Parse(string[] args, int startIndex = 1)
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
