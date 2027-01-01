using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using FiveDo.Audio;
using FiveDo.Cdrom;
using FiveDo.Cheats;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Debugging;
using FiveDo.Host.Session;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Scripting;
using FiveDo.Storage;
using FiveDo.Tas;
using FiveDo.Video;
using static FiveDo.Cli.Program;

namespace FiveDo.Cli;

internal static class RunCommand
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "ReSharper",
        "AccessToDisposedClosure",
        Justification = "Trace writers are disposed after the run loop, when no observer can fire.")]
    public static int Run(string[] args)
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

            disc = DiscImageFactory.Open(discPath, prefetch: HasFlag(args, "--prefetch"), logger: Logger);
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
                adHocPatches,
                out patchSetHash);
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

        Action<FiqRequest>? fiqRequestedHandler = null;
        Action<FiqEntry>? fiqEnteredHandler = null;
        StreamWriter? fiqTraceWriter = null;
        if (fiqTrace is not null)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(fiqTrace));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            fiqTraceWriter = new StreamWriter(fiqTrace);
            fiqRequestedHandler = request =>
                fiqTraceWriter.WriteLine(
                    FormatFiqRequest(machine.FramesExecuted, machine.Cpu.ProgramCounter, request));
            fiqEnteredHandler = entry =>
                fiqTraceWriter.WriteLine(FormatFiqEntry(machine.FramesExecuted, entry));
            machine.FiqRequested += fiqRequestedHandler;
            machine.FiqEntered += fiqEnteredHandler;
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
                recordingSettings,
                logger: Logger.ForCategory(LogCategory.Video));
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
                            prefetch: HasFlag(args, "--prefetch"),
                            logger: Logger);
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
                            prefetch: HasFlag(args, "--prefetch"),
                            logger: Logger);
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
                Logger.Debug("The GIF recorder could not be finalized after a failed run.", exception);
            }

            try
            {
                mp4Recorder?.Complete();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                Logger.Debug("The MP4 recorder could not be finalized after a failed run.", exception);
            }

            gifStream?.Dispose();
            mp4Recorder?.Dispose();
            DetachTraceObservers(machine, fiqRequestedHandler, fiqEnteredHandler);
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

        DetachTraceObservers(machine, fiqRequestedHandler, fiqEnteredHandler);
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

    private static void DetachTraceObservers(
        FiveDoMachine machine,
        Action<FiqRequest>? fiqRequested,
        Action<FiqEntry>? fiqEntered)
    {
        if (fiqRequested is not null)
        {
            machine.FiqRequested -= fiqRequested;
        }

        if (fiqEntered is not null)
        {
            machine.FiqEntered -= fiqEntered;
        }

        machine.Clio.TraceWriter = null;
        machine.Clio.ReadTraceWriter = null;
        machine.Clio.TimerTraceWriter = null;
        machine.Cdrom.TraceWriter = null;
        machine.Cdrom.RegisterTraceWriter = null;
        machine.Madam.CelTraceWriter = null;
        machine.Madam.KPrint = null;
        machine.Memory.RamWriteObserver = null;
    }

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
