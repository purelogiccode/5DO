using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Diagnostics.Statistics;
using FiveDo.Frontend.Avalonia.Audio;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Localization;
using FiveDo.Storage;

namespace FiveDo.Frontend.Avalonia;

[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "ReSharper",
    "UnusedAutoPropertyAccessor.Global",
    Justification = "Read by the Avalonia main window.")]
internal static class Program
{
    private static IAppLogger _logger = NullAppLogger.Instance;

    internal static IAppLogger Logger => _logger;

    internal static readonly System.Diagnostics.Stopwatch StartupClock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>
    /// Gets the disc path passed on the command line, if any. File associations use
    /// this to open a disc when the desktop launches the application with a path.
    /// </summary>
    internal static string? StartupDiscPath { get; private set; }

    /// <summary>
    /// Gets the optional `--bios` path used for this launch. External frontends can
    /// provide the BIOS without changing the saved desktop configuration.
    /// </summary>
    internal static string? StartupBiosPath { get; private set; }

    /// <summary>Gets whether this launch should automatically host a netplay session.</summary>
    internal static bool NetplayHostMode { get; private set; }

    /// <summary>Gets the host address or lobby join code for an automatic netplay join, if any.</summary>
    internal static string? NetplayJoinAddress { get; private set; }

    /// <summary>Gets whether the automated netplay run should use the online lobby.</summary>
    internal static bool NetplayUseLobby { get; private set; }

    /// <summary>Gets the lobby URL for an automated netplay run.</summary>
    internal static string? NetplayLobbyUrl { get; private set; }

    /// <summary>Gets the path that receives the host's join code during automation.</summary>
    internal static string? NetplayCodeOutputPath { get; private set; }

    /// <summary>Gets the path that receives the attached-session result during automation.</summary>
    internal static string? NetplayResultPath { get; private set; }

    /// <summary>Gets the automatic netplay TCP/UDP port.</summary>
    internal static int NetplayPort { get; private set; } = 5600;

    /// <summary>Gets the automatic netplay input delay in frames.</summary>
    internal static byte NetplayDelay { get; private set; } = 4;

    /// <summary>
    /// Gets a value indicating whether this launch should open the library instead of
    /// auto-resuming the configured last disc. Set by <c>--library</c>.
    /// </summary>
    internal static bool StartInLibrary { get; private set; }

    /// <summary>
    /// Gets a value indicating whether `--fullscreen`, `-fullscreen`, or `-f` requested
    /// a fullscreen launch. Used by launchers and emulator frontends.
    /// </summary>
    internal static bool StartFullscreen { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the process was started by the packaged
    /// frontend smoke test. The shell skips the welcome/config load and exits after
    /// the first frame so CI can validate a trimmed publish without a user session.
    /// </summary>
    internal static bool SmokeTest { get; private set; }

    /// <summary>
    /// Gets the optional path that receives the smoke-test result marker.
    /// </summary>
    internal static string? SmokeOutputPath { get; private set; }

    /// <summary>
    /// Gets the <c>--ipc</c>/<c>--no-ipc</c> override for the local control socket, or
    /// <see langword="null"/> to use the saved setting.
    /// </summary>
    internal static bool? IpcControlOverride { get; private set; }

    /// <summary>Writes the host's join code for the desktop lobby automation.</summary>
    /// <param name="code">Join code to write.</param>
    internal static void ReportNetplayJoinCode(string code)
    {
        WriteNetplayAutomationFile(NetplayCodeOutputPath, code);
    }

    /// <summary>Writes the attached netplay session result for automation.</summary>
    /// <param name="result">Result text to write.</param>
    internal static void ReportNetplayResult(string result)
    {
        WriteNetplayAutomationFile(NetplayResultPath, result);
    }

    private static void WriteNetplayAutomationFile(string? path, string value)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.WriteAllText(path, value);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.WithoutBugReport().Warning(
                string.Create(CultureInfo.InvariantCulture, $"Could not write netplay automation file {path}."),
                exception);
        }
    }

    /// <summary>
    /// Gets the GPU presentation probe request, or <see langword="null"/> during normal
    /// startup. The probe opens the real OpenGL surface, presents synthetic frames, and
    /// writes timing JSON without loading a BIOS or disc.
    /// </summary>
    internal static GlProbeOptions? GlProbe { get; private set; }

    /// <summary>
    /// Gets the optional Vulkan probe request. When set, the process runs the offscreen
    /// pipeline (or the native Win32/X11/Metal swapchain for <c>--vk-window-probe</c>) and
    /// exits without initializing Avalonia.
    /// </summary>
    internal static VkProbeOptions? VkProbe { get; private set; }

    /// <summary>
    /// Gets the optional Direct3D 11 probe request. When set, the process runs the
    /// offscreen pipeline (or the native Win32 swapchain for <c>--d3d-window-probe</c>)
    /// and exits without initializing Avalonia.
    /// </summary>
    internal static D3dProbeOptions? D3dProbe { get; private set; }

    /// <summary>
    /// Gets the renderer backend requested with <c>--gl-backend</c> (or the probe alias
    /// <c>--gl-probe-backend</c>). The default is <see cref="GlBackend.Auto"/>.
    /// </summary>
    internal static GlBackend RequestedGlBackend { get; private set; } = GlBackend.Auto;

    /// <summary>
    /// Gets a value indicating whether the startup GitHub update check was disabled with
    /// <c>--no-update-check</c>.
    /// </summary>
    internal static bool SkipUpdateCheck { get; private set; }

    /// <summary>
    /// Gets the locale requested with <c>--locale</c>. When set it overrides the saved
    /// desktop setting for this launch only.
    /// </summary>
    internal static string? LocaleOverride { get; private set; }

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // The frontend is a Windows-subsystem executable, so it does not inherit the
        // console code page when it prints --list-locales or --help. Use UTF-8 so the
        // native locale names survive a redirected or terminal output stream.
        try
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        }
        catch (IOException)
        {
        }
        catch (PlatformNotSupportedException)
        {
        }

        if (Array.Exists(args, arg => string.Equals(arg, "--portable", StringComparison.OrdinalIgnoreCase)))
        {
            Environment.SetEnvironmentVariable("FIVEDO_PORTABLE", "1");
            args = Array.FindAll(args, arg => !string.Equals(arg, "--portable", StringComparison.OrdinalIgnoreCase));
        }
        var profileIndex = Array.FindIndex(
            args,
            arg => string.Equals(arg, "--config-profile", StringComparison.OrdinalIgnoreCase));
        if (profileIndex >= 0 && profileIndex + 1 < args.Length)
        {
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", args[profileIndex + 1]);
            args = args.Where((_, index) => index != profileIndex && index != profileIndex + 1).ToArray();
        }

        var localeIndex = Array.FindIndex(
            args,
            arg => string.Equals(arg, "--locale", StringComparison.OrdinalIgnoreCase));
        if (localeIndex >= 0)
        {
            if (localeIndex + 1 < args.Length
                && !args[localeIndex + 1].StartsWith('-'))
            {
                LocaleOverride = args[localeIndex + 1];
            }

            var removeCount = localeIndex + 1 < args.Length
                && !args[localeIndex + 1].StartsWith('-')
                ? 2
                : 1;
            args = args.Where((_, index) => index < localeIndex || index >= localeIndex + removeCount).ToArray();
        }

        if (LocaleOverride is not null && !Localizer.TryUse(LocaleOverride))
        {
            Console.Error.WriteLine(
                $"warning: unknown locale '{LocaleOverride}'; using {Localizer.Locale}.");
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
                ApplicationMode = "Desktop",
                WriteToConsole = true,
                WriteToFile = true,
                // Automated smoke/probe runs must never create bug reports; they run
                // without a user session and their environment warnings are expected.
                EnableBugReports = privacySettings.EnableBugReports && !IsAutomatedRun(args),
            });
        }
        catch (Exception exception)
        {
            // Logging must never prevent the application from starting.
            Console.Error.WriteLine($"Logging initialization failed: {exception.Message}");
        }

        _logger = SerilogAppLogger.Create(LogCategory.Host);
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            if (eventArgs.ExceptionObject is Exception exception)
            {
                _logger.Fatal("Unhandled application exception.", exception);
            }
            else
            {
                _logger.Fatal(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unhandled application exception: {eventArgs.ExceptionObject}."));
            }
        };
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            // Avalonia's compositor can raise the framebuffer failure from a render task
            // whose exception is never observed. Route it to the same CPU-presenter
            // fallback instead of filing a bug report for a handled driver limitation.
            if (App.TryHandleUnobservedOpenGlSurfaceFailure(eventArgs.Exception))
            {
                _logger.Debug(
                    "The compositor reported an OpenGL framebuffer failure from an unobserved task.",
                    eventArgs.Exception);
                eventArgs.SetObserved();
                return;
            }

            _logger.Error("Unobserved task exception.", eventArgs.Exception);
            eventArgs.SetObserved();
        };

        try
        {
            _logger.Information(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Desktop frontend starting ({FiveDoVersion.Version}); {args.Length} argument(s)."));

            if (HasFlag(args, "--version"))
            {
                Console.WriteLine(FiveDoVersion.Version);
                return;
            }

            if (HasFlag(args, "--list-locales"))
            {
                PrintLocales();
                return;
            }

            if (HasFlag(args, "--help") || HasFlag(args, "-h") || HasFlag(args, "help"))
            {
                PrintUsage();
                return;
            }

            var backendText = FindOptionValue(args, "--gl-backend")
                ?? FindOptionValue(args, "--gl-probe-backend");
            SkipUpdateCheck = HasFlag(args, "--no-update-check");
            if (!GlBackendOption.TryParse(backendText, out GlBackend backend))
            {
                _logger.WithoutBugReport().Warning(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Unrecognized --gl-backend value {backendText}; use auto, wgl, angle, software, vulkan, or d3d11."));
                Environment.ExitCode = 1;
                return;
            }

            RequestedGlBackend = backend;

            if (HasFlag(args, "--vk-window-probe"))
            {
                if (!VkProbeOptions.TryParseWindow(args, out VkProbeOptions? windowProbe, out var windowProbeError))
                {
                    _logger.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid Vulkan window probe options: {windowProbeError}."));
                    Environment.ExitCode = 1;
                    return;
                }

                VkProbe = windowProbe;
                Environment.ExitCode = VkProbeRunner.Run(windowProbe!);
                return;
            }

            if (HasFlag(args, "--vk-probe"))
            {
                if (!VkProbeOptions.TryParse(args, out VkProbeOptions? vkProbe, out var vkProbeError))
                {
                    _logger.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid Vulkan probe options: {vkProbeError}."));
                    Environment.ExitCode = 1;
                    return;
                }

                VkProbe = vkProbe;
                Environment.ExitCode = VkProbeRunner.Run(vkProbe!);
                return;
            }

            if (HasFlag(args, "--d3d-window-probe"))
            {
                if (!D3dProbeOptions.TryParseWindow(args, out D3dProbeOptions? windowProbe, out var windowProbeError))
                {
                    _logger.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid Direct3D window probe options: {windowProbeError}."));
                    Environment.ExitCode = 1;
                    return;
                }

                D3dProbe = windowProbe;
                Environment.ExitCode = D3dProbeRunner.Run(windowProbe!);
                return;
            }

            if (HasFlag(args, "--d3d-probe"))
            {
                if (!D3dProbeOptions.TryParse(args, out D3dProbeOptions? d3dProbe, out var d3dProbeError))
                {
                    _logger.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid Direct3D probe options: {d3dProbeError}."));
                    Environment.ExitCode = 1;
                    return;
                }

                D3dProbe = d3dProbe;
                Environment.ExitCode = D3dProbeRunner.Run(d3dProbe!);
                return;
            }

            if (HasFlag(args, "--gamepad-probe"))
            {
                Environment.ExitCode = RunGamepadProbe();
                return;
            }

            SmokeTest = HasFlag(args, "--smoke-test");
            SmokeOutputPath = FindOptionValue(args, "--smoke-output");
            IpcControlOverride = HasFlag(args, "--ipc")
                ? true
                : HasFlag(args, "--no-ipc")
                    ? false
                    : null;
            if (HasFlag(args, "--gl-probe"))
            {
                if (!GlProbeOptions.TryParse(args, out GlProbeOptions? probe, out var probeError))
                {
                    _logger.WithoutBugReport().Warning(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Invalid GPU probe options: {probeError}."));
                    Environment.ExitCode = 1;
                    return;
                }

                GlProbe = probe;
            }

            StartupDiscPath = FindDiscPath(args);
            StartupBiosPath = FindBiosPath(args);
            NetplayHostMode = HasFlag(args, "--netplay-host");
            NetplayJoinAddress = FindOptionValue(args, "--netplay-join");
            NetplayLobbyUrl = FindOptionValue(args, "--netplay-lobby");
            NetplayUseLobby = NetplayLobbyUrl is not null;
            NetplayCodeOutputPath = FindOptionValue(args, "--netplay-code-out");
            NetplayResultPath = FindOptionValue(args, "--netplay-result");
            var netplayPort = FindOptionValue(args, "--netplay-port");
            if (netplayPort is not null
                && int.TryParse(netplayPort, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPort)
                && parsedPort is >= 1 and <= 65535)
            {
                NetplayPort = parsedPort;
            }

            var netplayDelay = FindOptionValue(args, "--netplay-delay");
            if (netplayDelay is not null
                && byte.TryParse(netplayDelay, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDelay)
                && parsedDelay <= 30)
            {
                NetplayDelay = parsedDelay;
            }

            StartFullscreen = IsFullscreenRequested(args);
            StartInLibrary = IsLibraryRequested(args);
            var biosOption = FindOptionValue(args, "--bios");
            if (biosOption is not null && StartupBiosPath is null)
            {
                Console.Error.WriteLine($"BIOS image not found: {biosOption}");
                Environment.ExitCode = 1;
                return;
            }

            if (FrontendAudioSoak.TryParse(args, out FrontendAudioSoakOptions? audioSoak, out var soakError))
            {
                if (soakError is not null || audioSoak is null)
                {
                    Console.Error.WriteLine(soakError ?? "Invalid audio-soak options.");
                    Environment.ExitCode = 1;
                    return;
                }

                Environment.ExitCode = FrontendAudioSoak.Run(audioSoak, _logger);
                return;
            }

            if (privacySettings.EnableLaunchStatistics
                && GlProbe is null
                && VkProbe is null
                && D3dProbe is null
                && !SmokeTest)
            {
                _ = Task.Run(() => ApplicationStatsClient.TrackLaunch(_logger));
            }

            if (NativeRuntimeCheck.IsSelfContainedApphost())
            {
                NativeRuntimePlatform nativePlatform = NativeRuntimeCheck.DetectPlatform();
                IReadOnlyList<string> missingNatives = NativeRuntimeCheck.FindMissing(
                    AppContext.BaseDirectory,
                    nativePlatform);
                if (missingNatives.Count > 0)
                {
                    var nativeMessage = NativeRuntimeCheck.BuildStartupMessage(
                        AppContext.BaseDirectory,
                        missingNatives,
                        nativePlatform);
                    Console.Error.WriteLine(nativeMessage);
                    // A partial extraction is an expected deployment error: report it in
                    // the log and on screen, but never file it as an application bug.
                    _logger.WithoutBugReport().Error(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Missing native runtime files: {string.Join(", ", missingNatives)}. Folder: {AppContext.BaseDirectory}"));
                    if (!IsAutomatedRun(args) && OperatingSystem.IsWindows())
                    {
                        ShowStartupError(nativeMessage);
                    }

                    Environment.ExitCode = 1;
                    return;
                }
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception exception)
        {
            var startupFailure = DescribeStartupFailure(exception);
            if (startupFailure is not null)
            {
                Console.Error.WriteLine(startupFailure);
                // A stale native library or a missing display is an environment or
                // deployment problem, not an application crash. Keep it out of bug reports.
                _logger.WithoutBugReport().Error(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Startup environment/deployment failure: {exception.Message}"));
                if (!IsAutomatedRun(args) && OperatingSystem.IsWindows())
                {
                    ShowStartupError(startupFailure);
                }

                Environment.ExitCode = 1;
                return;
            }

            _logger.Fatal("Desktop frontend terminated unexpectedly.", exception);
            Environment.ExitCode = 1;
        }
        finally
        {
            ApplicationStatsClient.WaitForPending(TimeSpan.FromSeconds(2));
            AppLogging.Shutdown();
        }
    }

    /// <summary>
    /// Writes the smoke-test marker, if one was requested. Called from the UI thread
    /// once the main window has opened.
    /// </summary>
    /// <param name="windowState">
    /// The window state at smoke completion. Recorded so the launch-mode argument
    /// (for example <c>--fullscreen</c>) has end-to-end evidence.
    /// </param>
    /// <param name="firstMenuHeader">
    /// The first menu header read from the realized window. A translated value proves the
    /// locale pass reached the logical tree rather than only the catalog.
    /// </param>
    internal static void CompleteSmokeTest(string? windowState = null, string? firstMenuHeader = null)
    {
        if (!SmokeTest || string.IsNullOrWhiteSpace(SmokeOutputPath))
        {
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(SmokeOutputPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var marker = $"FRONTEND SMOKE OK {FiveDoVersion.Version}{Environment.NewLine}";
            marker += $"locale={Localizer.Locale}{Environment.NewLine}";
            if (!string.IsNullOrWhiteSpace(firstMenuHeader))
            {
                marker += $"firstMenuHeader={firstMenuHeader}{Environment.NewLine}";
            }

            if (!string.IsNullOrWhiteSpace(windowState))
            {
                marker += $"windowState={windowState}{Environment.NewLine}";
            }

            File.WriteAllText(SmokeOutputPath, marker);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A failed marker write must not turn a successful window launch into a
            // crash; the process exit code remains the authoritative smoke result.
            _logger.WithoutBugReport().Error("Smoke marker write failed.", exception);
        }
    }

    private static int RunGamepadProbe()
    {
        using PlatformGamepadBackend? backend = PlatformGamepadBackend.TryCreate(
            InputProfile.CreateDefault());
        if (backend is null)
        {
            Console.WriteLine("No gamepad backend is available.");
            return 1;
        }

        Console.WriteLine($"source={backend.SourceName}");

        // A single poll misses a press that happens just after the device opens. Sample
        // for two seconds and report the merged peak so a hardware check can press a
        // button and see it.
        var peak = new GamepadState[PbusEncoder.MaxControllers];
        var deadline = System.Diagnostics.Stopwatch.GetTimestamp()
            + (System.Diagnostics.Stopwatch.Frequency * 2);
        while (System.Diagnostics.Stopwatch.GetTimestamp() < deadline)
        {
            backend.Poll();
            for (var index = 0; index < backend.ConnectedControllers && index < peak.Length; index++)
            {
                peak[index] = Merge(peak[index], backend.GetRawState(index));
            }

            Thread.Sleep(10);
        }

        Console.WriteLine($"connected={backend.ConnectedControllers}");
        for (var index = 0; index < backend.ConnectedControllers && index < peak.Length; index++)
        {
            GamepadState state = peak[index];
            Console.WriteLine(
                $"pad{index}: buttons={state.Buttons} lx={state.LeftStickX:0.###} ly={state.LeftStickY:0.###} "
                + $"rx={state.RightStickX:0.###} ry={state.RightStickY:0.###} lt={state.LeftTrigger:0.###} "
                + $"rt={state.RightTrigger:0.###}");
        }

        return 0;
    }

    private static GamepadState Merge(GamepadState held, GamepadState sample)
    {
        return new GamepadState(
            held.Buttons | sample.Buttons,
            Farthest(held.LeftStickX, sample.LeftStickX),
            Farthest(held.LeftStickY, sample.LeftStickY),
            Farthest(held.RightStickX, sample.RightStickX),
            Farthest(held.RightStickY, sample.RightStickY),
            MathF.Max(held.LeftTrigger, sample.LeftTrigger),
            MathF.Max(held.RightTrigger, sample.RightTrigger));
    }

    private static float Farthest(float held, float sample)
    {
        return MathF.Abs(sample) > MathF.Abs(held) ? sample : held;
    }

    private static void PrintLocales()
    {
        foreach (LocalizationCatalog catalog in Localizer.Available)
        {
            Console.WriteLine($"{catalog.Locale}\t{catalog.DisplayName}");
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("5DO desktop frontend");
        Console.WriteLine("Usage: FiveDo [disc-path] [options]");
        Console.WriteLine();
        Console.WriteLine("  <disc-path>             Open and auto-start a disc image (ISO, BIN, CUE, CHD, CDI, NRG, MDS, CCD).");
        Console.WriteLine("  --disc <path>           Same as the positional disc path.");
        Console.WriteLine("  --bios <path>           Use this BIOS image for this launch.");
        Console.WriteLine("  -f, -fullscreen, --fullscreen  Start in fullscreen.");
        Console.WriteLine("  --library               Open the game library instead of auto-resuming the last disc.");
        Console.WriteLine("  --portable              Store settings, NVRAM, cheats, and logs beside the executable.");
        Console.WriteLine("  --config-profile <name> Use profiles/<name> for settings, NVRAM, cheats, and logs.");
        Console.WriteLine("  --locale <code>         UI locale (for example en, de, ja, or pt-br); overrides the saved setting.");
        Console.WriteLine("  --list-locales          List the embedded UI locales and exit.");
        Console.WriteLine("  --gl-backend <backend>  auto (default), wgl, angle, software, vulkan, or d3d11.");
        Console.WriteLine("  --no-update-check       Skip the startup GitHub release check.");
        Console.WriteLine("  --version               Print the version and exit.");
        Console.WriteLine("  -h, --help              Show this help and exit.");
        Console.WriteLine();
        Console.WriteLine("Developer GPU probes (see docs/Performance.md):");
        Console.WriteLine("  --gl-probe <json> [--gl-probe-size WxH] [--gl-probe-frames N] ...");
        Console.WriteLine("  --vk-probe <json> | --vk-window-probe <json> ...");
        Console.WriteLine("  --d3d-probe <json> | --d3d-window-probe <json> ...");
        Console.WriteLine("  --smoke-test [--smoke-output <path>]");
        Console.WriteLine("  --gamepad-probe         List the active gamepad source and sample raw input for two seconds.");
        Console.WriteLine("  --audio-soak <seconds> [--audio-soak-output <json>] [--audio-device <name>]");
        Console.WriteLine("                         [--audio-buffer 20..500] [--audio-sync -512..512] [--region auto|ntsc|pal1|pal2]");
        Console.WriteLine("  --netplay-host | --netplay-join <host-or-code> [--netplay-port N] [--netplay-delay N]");
        Console.WriteLine("      [--netplay-lobby <url> [--netplay-code-out <path>] [--netplay-result <path>]]");
        Console.WriteLine("                         Start the desktop host/join flow automatically for acceptance runs.");
    }

    internal static bool HasFlag(string[] args, string flag)
    {
        foreach (var argument in args)
        {
            if (string.Equals(argument, flag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets a value indicating whether the process is an automated smoke or probe run.
    /// These runs disable bug reporting and launch statistics.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns><see langword="true"/> for smoke, OpenGL probe, or Vulkan probe runs.</returns>
    internal static bool IsAutomatedRun(string[] args)
    {
        return HasFlag(args, "--smoke-test")
               || HasFlag(args, "--gamepad-probe")
               || HasFlag(args, "--audio-soak")
               || HasFlag(args, "--gl-probe")
               || HasFlag(args, "--vk-probe")
               || HasFlag(args, "--vk-window-probe")
               || HasFlag(args, "--d3d-probe")
               || HasFlag(args, "--d3d-window-probe")
               || HasFlag(args, "--netplay-host")
               || FindOptionValue(args, "--netplay-join") is not null;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Style",
        "IDE1006:Naming Styles",
        Justification = "MessageBoxW keeps the documented Win32 export name.")]
    [System.Runtime.InteropServices.DllImport(
        "user32.dll",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);

    /// <summary>
    /// Describes a startup failure that is caused by the deployment folder or the
    /// environment rather than by an application defect.
    /// </summary>
    /// <param name="exception">Exception raised while starting the desktop shell.</param>
    /// <returns>An actionable message, or <see langword="null"/> for a real crash.</returns>
    internal static string? DescribeStartupFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (ContainsFailure(exception, "libSkiaSharp")
            || ContainsFailure(exception, "SkiaSharp.SKImageInfo"))
        {
            return "5DO cannot start because the native libSkiaSharp library in its folder is from a different release."
                + Environment.NewLine
                + "The native library does not match this build."
                + Environment.NewLine
                + Environment.NewLine
                + "Extract the complete 5DO release ZIP into a clean folder and run FiveDo.exe from there. "
                + "Do not copy only FiveDo.exe over an older installation."
                + Environment.NewLine
                + Environment.NewLine
                + "Folder: "
                + AppContext.BaseDirectory;
        }

        if (ContainsFailure(exception, "XOpenDisplay failed")
            || ContainsFailure(exception, "Could not open X display")
            || ContainsFailure(exception, "Unable to open X display"))
        {
            return "5DO cannot start because it could not open an X11 display."
                + Environment.NewLine
                + "Run it from a graphical desktop session, or set DISPLAY to a reachable X server."
                + Environment.NewLine
                + Environment.NewLine
                + "Folder: "
                + AppContext.BaseDirectory;
        }

        return null;
    }

    private static bool ContainsFailure(Exception exception, string fragment)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void ShowStartupError(string message)
    {
        const uint IconError = 0x00000010;
        try
        {
            _ = MessageBoxW(IntPtr.Zero, message, "5DO cannot start", IconError);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // The dialog is best effort; stderr already carries the same message.
        }
    }

    /// <summary>
    /// Gets a value indicating whether the arguments request a fullscreen launch.
    /// <c>--fullscreen</c>, <c>-fullscreen</c>, and <c>-f</c> are equivalent.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns><see langword="true"/> when a fullscreen spelling is present.</returns>
    internal static bool IsFullscreenRequested(string[] args)
    {
        return HasFlag(args, "--fullscreen")
               || HasFlag(args, "-fullscreen")
               || HasFlag(args, "-f");
    }

    /// <summary>
    /// Gets a value indicating whether the arguments request opening the library instead of
    /// auto-resuming the configured last disc.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns><see langword="true"/> when <c>--library</c> is present.</returns>
    internal static bool IsLibraryRequested(string[] args)
    {
        return HasFlag(args, "--library");
    }

    internal static string? FindOptionValue(string[] args, string option)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], option, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    /// <summary>
    /// Finds an existing `--bios` path and returns its absolute path.
    /// </summary>
    /// <param name="args">Command-line arguments.</param>
    /// <returns>The absolute BIOS path, or <see langword="null"/> when absent or missing.</returns>
    internal static string? FindBiosPath(string[] args)
    {
        var path = FindOptionValue(args, "--bios");
        return !string.IsNullOrWhiteSpace(path) && File.Exists(path)
            ? Path.GetFullPath(path)
            : null;
    }

    internal static string? FindDiscPath(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var argument = args[i];
            if (string.Equals(argument, "--disc", StringComparison.OrdinalIgnoreCase)
                && i + 1 < args.Length
                && File.Exists(args[i + 1]))
            {
                return Path.GetFullPath(args[i + 1]);
            }

            if (argument.StartsWith('-') || IsOptionValue(args, i))
            {
                continue;
            }

            if (PhysicalDiscSource.IsOpticalDrivePath(argument))
            {
                return argument;
            }

            if (File.Exists(argument))
            {
                return Path.GetFullPath(argument);
            }
        }

        return null;
    }

    private static bool IsOptionValue(string[] args, int index)
    {
        if (index == 0)
        {
            return false;
        }

        var previous = args[index - 1];
        return string.Equals(previous, "--disc", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--locale", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--bios", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--smoke-output", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-join", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-lobby", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-code-out", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-result", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-port", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--netplay-delay", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--audio-soak", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--audio-soak-output", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--audio-device", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--audio-buffer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--audio-sync", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--region", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-backend", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-backend", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-size", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-frames", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-warmup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-filter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--gl-probe-timeout", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-size", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-frames", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-warmup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-filter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-probe-timeout", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-size", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-frames", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-warmup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-filter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--vk-window-probe-timeout", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-size", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-frames", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-warmup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-filter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-probe-timeout", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-capture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-size", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-frames", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-warmup", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-filter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(previous, "--d3d-window-probe-timeout", StringComparison.OrdinalIgnoreCase);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
    {
        var nativeOpenGlSupported = Controls.WindowsOpenGlPresenter.IsNativeSurfaceSupported;
        var isolateUi = OperatingSystem.IsWindows()
            && RequestedGlBackend is (GlBackend.Auto or GlBackend.Wgl)
            && Controls.GlPresentationOptions.HasLocalOpenGlProxy(AppContext.BaseDirectory);
        var preferAngle = isolateUi
            || (RequestedGlBackend == GlBackend.Auto && !nativeOpenGlSupported);
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                // Desktop WGL is the primary path; ANGLE is the GLES fallback. The
                // --gl-backend option forces a single backend for validation. When a
                // local opengl32.dll injector is present, or when native desktop WGL
                // is unavailable for the game surface, the UI prefers ANGLE.
                RenderingMode = GlBackendOption.ToRenderingModes(RequestedGlBackend, preferAngle),
            })
            .WithInterFont()
            .LogToTrace();
    }
}
