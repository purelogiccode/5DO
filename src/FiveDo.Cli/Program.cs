using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Cdrom;
using FiveDo.Core;
using FiveDo.Diagnostics;
using FiveDo.Diagnostics.Logging;
using FiveDo.Diagnostics.Statistics;
using FiveDo.Host;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Machine;
using FiveDo.Madam;
using FiveDo.Storage;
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
                    "run" => RunCommand.Run(args),
                    "m2" => M2Command.Run(args),
                    "trace" => TraceCommand.Run(args),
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
                logger.Fatal(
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

    internal static void EnsureParentDirectory(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    internal static NvramSelection ResolveNvramSelection(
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

    internal static void SaveNvramIfRequested(FiveDoMachine machine, NvramSelection selection)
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

    internal sealed record NvramSelection(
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

    internal static AudioOutput CreateAudio(ParsedOptions options, bool hashAudio, bool swapChannels = false)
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
    internal sealed class AudioOutput : IDisposable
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

    internal static void DumpDsp(FiveDoMachine machine, string prefix)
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

    internal static void WriteFrame(FiveDoMachine machine, string path)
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

    internal static CliCelProfileResult ToCliCelProfileResult(CelProfileStats profile)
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

    internal static CliCheckpointResult CaptureCheckpoint(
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

    internal static uint HashState(FiveDoMachine machine)
    {
        using var stream = new MemoryStream();
        machine.SaveState(stream);
        return FrameHasher.HashBytes(stream.GetBuffer().AsSpan(0, checked((int)stream.Length)));
    }

    internal static Dictionary<string, string> BuildMovieOptions(FiveDoMachine machine)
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

    internal static void WriteRunResult(CliRunResult result, bool json)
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

    internal static string DescribeWriter()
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

    internal static FixMode ResolveFixMode(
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

    internal static GameProfile? LoadGameProfile(string? path)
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

    internal static ArmTimingMode ParseArmTiming(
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

    internal static EmulatorTuning ApplyGameProfile(EmulatorTuning tuning, GameProfile? profile)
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

    internal static VideoRegion ParseRegion(string? value, VideoRegion fallback = VideoRegion.Ntsc)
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

    internal static DeinterlaceMode ParseDeinterlace(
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

    internal static ClioTimerMode ParseClioTimers(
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

    internal static CelTimingMode ParseCelTiming(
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

    internal static CdromTimingMode ParseCdromTiming(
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

    internal static CdSpeed ParseCdSpeed(string? value, CdSpeed fallback = CdSpeed.X2)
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

    internal static PbusFormat? ParsePbusFormat(string? value)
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

    internal static void ApplyPbusFormat(IPbusSource source, PbusFormat? format)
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

    internal static InputDeviceType[] ParseInputDevices(string? value)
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

    internal static int? ParseActiveDevices(string? value)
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

    internal static string FormatInputDevices(InputDeviceType[] devices)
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

    internal static void ApplyInputDevices(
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

    internal static bool IsPlaylistPath(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".m3u", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    internal static double? ParseOptionalUnitInterval(string? value, string option)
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

    internal static VideoRecordingQuality ParseVideoRecordingQuality(string? value)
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

    internal static VideoRecordingBackend ParseVideoRecordingBackend(string? value)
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

    internal static VideoRecordingCodec ParseVideoRecordingCodec(string? value)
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

    internal static VideoRecordingResolution ParseVideoRecordingResolution(string? value)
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

    internal static uint? ParseRandomSeed(string? value, uint? fallback = null)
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

    internal static CpuBackendKind ParseCpuBackend(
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

    internal static List<string> GetOptionValues(string[] args, string option)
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

    internal static int[] ParseCheckpoints(string? specification)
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

    internal static int? ParseGdbPort(string? value)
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
        Console.WriteLine("  m2 info <romzip> [--disc path] [--set name] [--json]");
        Console.WriteLine("                                       Show a 3DO M2 set's board, ROM entries, and optional disc.");
        Console.WriteLine("  m2 verify <romzip> [--disc path] [--set name] [--json]");
        Console.WriteLine("                                       Validate a 3DO M2 ROM ZIP and optional disc image.");
        Console.WriteLine("  m2 state inspect <path> [--json]     Show a 3DO M2 state container's set and payload size.");
        Console.WriteLine("  m2 slots <romzip> [--save-dir dir] [--json]  List M2 save-state slots for the set.");
        Console.WriteLine("  m2 nvram path|reset <romzip> [--nvram-dir dir] [--yes] [--json]");
        Console.WriteLine("                                       Show or clear persisted M2 NVRAM files.");
        Console.WriteLine("  m2 autosave path|reset <romzip> [--save-dir dir] [--yes] [--json]");
        Console.WriteLine("                                       Show or clear the rolling M2 autosave file.");
        Console.WriteLine("  m2 diagnostics <romzip> [--disc path] [--set name] [--out path] [--json]");
        Console.WriteLine("                                       Report M2 media, storage, NVRAM, and input configuration.");
        Console.WriteLine("  m2 smoke <romzip> [--disc path] [--set name] [--frames N] [--input-script path] [--json]");
        Console.WriteLine("                                       Verify deterministic frame/state round-trip parity.");
        Console.WriteLine("  m2 run <romzip> [--disc path] [--set name] [--frames N] [--state-in path] [--state-out path]");
        Console.WriteLine("                   [--frame-out path.png] [--wav-out path.wav] [--nvram-dir dir] [--save-dir dir]");
        Console.WriteLine("                   [--input-script path] [--autosave-in] [--autosave-out] [--json]");
        Console.WriteLine("                                       Run the pure C# 3DO M2 core headless and save state/frame/audio/NVRAM.");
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
