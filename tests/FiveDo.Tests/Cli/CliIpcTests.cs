using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FiveDo.Host.Ipc;

namespace FiveDo.Tests.Cli;

[Collection("Console")]
public sealed class CliIpcTests
{
    [Fact]
    public void Ipc_Status_PrintsSessionSummary()
    {
        using var scope = new IpcTestScope();
        scope.StartServer(new FakeSession
        {
            Status = new IpcStatusResult(
                Running: true,
                Paused: false,
                Faulted: false,
                Game: "Crash 'n Burn",
                Disc: "/games/cnb.iso",
                Frame: 1234,
                PresentedFrames: 1200,
                Fps: 59.94,
                TargetFps: 60.0,
                PresentedFps: 59.5,
                Speed: 2,
                SaveSlot: 3,
                SaveSlotCount: 10),
        });

        CliResult result = scope.Invoke("ipc", "status");

        Assert.Equal(0, result.Code);
        Assert.Contains("running: true", result.Output, StringComparison.Ordinal);
        Assert.Contains("paused: false", result.Output, StringComparison.Ordinal);
        Assert.Contains("game: Crash 'n Burn", result.Output, StringComparison.Ordinal);
        Assert.Contains("frame: 1234", result.Output, StringComparison.Ordinal);
        Assert.Contains("slot: 4/10", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_Save_ForwardsSlot()
    {
        using var scope = new IpcTestScope();
        var session = new FakeSession();
        scope.StartServer(session);

        CliResult result = scope.Invoke("ipc", "save", "--slot", "4");

        Assert.Equal(0, result.Code);
        Assert.Contains("slot: 5", result.Output, StringComparison.Ordinal);
        Assert.Contains("save:4", session.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public void Ipc_TypedError_PrintsCodeAndFails()
    {
        using var scope = new IpcTestScope();
        scope.StartServer(new FakeSession
        {
            SaveError = new IpcCommandException(
                IpcErrorCodes.SlotUnavailable,
                "Slot 7 is empty."),
        });

        CliResult result = scope.Invoke("ipc", "save", "--slot", "6");

        Assert.Equal(1, result.Code);
        Assert.Contains(IpcErrorCodes.SlotUnavailable, result.Error, StringComparison.Ordinal);
        Assert.Contains("Slot 7 is empty.", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_Json_EmitsResponseEnvelope()
    {
        using var scope = new IpcTestScope();
        scope.StartServer(new FakeSession());

        CliResult result = scope.Invoke("ipc", "ping", "--json");

        Assert.Equal(0, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(
            IpcProtocol.Version,
            document.RootElement.GetProperty("result").GetProperty("protocol").GetInt32());
    }

    [Fact]
    public void Ipc_Info_PrintsEndpointAndTokenFile()
    {
        using var scope = new IpcTestScope(createToken: true);

        CliResult result = scope.Invoke("ipc", "info");

        Assert.Equal(0, result.Code);
        Assert.Contains("endpoint:", result.Output, StringComparison.Ordinal);
        Assert.Contains("token-file:", result.Output, StringComparison.Ordinal);
        Assert.Contains("present", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_Token_Rotate_WritesNewToken()
    {
        using var scope = new IpcTestScope(createToken: true);
        string before = IpcTokenStore.TryReadToken(scope.DataDirectory)!;

        CliResult result = scope.Invoke("ipc", "token", "--rotate");

        Assert.Equal(0, result.Code);
        string after = result.Output.Trim();
        Assert.NotEqual(before, after, StringComparer.Ordinal);
        Assert.Equal(after, IpcTokenStore.TryReadToken(scope.DataDirectory), StringComparer.Ordinal);
    }

    [Fact]
    public void Ipc_UnknownCommand_Json_EmitsErrorEnvelope()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "frobnicate", "--json");

        Assert.Equal(2, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("unknown command", document.RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_WithoutToken_Json_EmitsErrorEnvelope()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "status", "--json");

        Assert.Equal(1, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("no control token", document.RootElement.GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Ipc_ParseError_Json_EmitsErrorEnvelope()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "status", "--timeout", "0", "--JSON");

        Assert.Equal(1, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.False(document.RootElement.GetProperty("ok").GetBoolean());
        Assert.Contains("timeout", document.RootElement.GetProperty("error").GetString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Ipc_JsonOption_IsCaseInsensitive()
    {
        using var scope = new IpcTestScope();
        scope.StartServer(new FakeSession());

        CliResult result = scope.Invoke("ipc", "ping", "--JSON");

        Assert.Equal(0, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        Assert.True(document.RootElement.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Ipc_UnknownCommand_ReturnsTwo()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "frobnicate");

        Assert.Equal(2, result.Code);
        Assert.Contains("unknown command", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_Cheat_RequiresEnableOrDisable()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "cheat", "Infinite Cash");

        Assert.Equal(1, result.Code);
        Assert.Contains("--enable", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Ipc_WithoutToken_ReportsFriendlyError()
    {
        using var scope = new IpcTestScope();

        CliResult result = scope.Invoke("ipc", "status");

        Assert.Equal(1, result.Code);
        Assert.Contains("no control token", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class IpcTestScope : IDisposable
    {
        private readonly string? _previousDataDirectory;
        private readonly string? _previousProfile;
        private readonly string? _previousPortable;
        private IpcControlServer? _server;

        public IpcTestScope(bool createToken = false)
        {
            DataDirectory = Path.Combine(
                Path.GetTempPath(),
                "5do-cli-ipc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(DataDirectory);
            _previousDataDirectory = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR");
            _previousProfile = Environment.GetEnvironmentVariable("FIVEDO_PROFILE");
            _previousPortable = Environment.GetEnvironmentVariable("FIVEDO_PORTABLE");
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", DataDirectory);
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", null);
            Environment.SetEnvironmentVariable("FIVEDO_PORTABLE", null);
            if (createToken)
            {
                _ = IpcTokenStore.EnsureToken(DataDirectory);
            }
        }

        public string DataDirectory { get; }

        public void StartServer(IIpcSessionControl session)
        {
            string token = IpcTokenStore.EnsureToken(DataDirectory);
            _server = new IpcControlServer(
                session,
                IpcEndpoint.Resolve(DataDirectory),
                token);
            _server.Start();
        }

        public CliResult Invoke(params string[] args)
        {
            TextWriter previousOut = Console.Out;
            TextWriter previousError = Console.Error;
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            using var error = new StringWriter(CultureInfo.InvariantCulture);
            try
            {
                Console.SetOut(output);
                Console.SetError(error);
                var code = global::FiveDo.Cli.Program.Main(args);
                return new CliResult(code, output.ToString(), error.ToString());
            }
            finally
            {
                Console.SetOut(previousOut);
                Console.SetError(previousError);
            }
        }

        public void Dispose()
        {
            if (_server is not null)
            {
                _server.Stop();
                _server.DisposeAsync().AsTask().GetAwaiter().GetResult();
                _server = null;
            }

            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", _previousDataDirectory);
            Environment.SetEnvironmentVariable("FIVEDO_PROFILE", _previousProfile);
            Environment.SetEnvironmentVariable("FIVEDO_PORTABLE", _previousPortable);
            try
            {
                Directory.Delete(DataDirectory, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed record CliResult(int Code, string Output, string Error);

    private sealed class FakeSession : IIpcSessionControl
    {
        public IpcStatusResult Status { get; set; } = new(
            Running: false,
            Paused: false,
            Faulted: false,
            Game: null,
            Disc: null,
            Frame: 0,
            PresentedFrames: 0,
            Fps: 0,
            TargetFps: 0,
            PresentedFps: 0,
            Speed: 1,
            SaveSlot: 0,
            SaveSlotCount: 10);

        public List<string> Calls { get; } = [];

        public IpcCommandException? SaveError { get; set; }

        public ValueTask<IpcStatusResult> GetStatusAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(Status);
        }

        public ValueTask<IpcGameResult> GetGameAsync(CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(new IpcGameResult(
                Status.Game,
                Status.Disc,
                "cnb",
                "NTSC",
                Status.Running,
                Status.Paused,
                Status.Frame));
        }

        public ValueTask<IpcActionResult> StartAsync(string? discPath, CancellationToken cancellationToken)
        {
            Calls.Add("start:" + (discPath ?? "<current>"));
            return ValueTask.FromResult(new IpcActionResult(Running: true, Paused: false));
        }

        public ValueTask<IpcActionResult> StopAsync(CancellationToken cancellationToken)
        {
            Calls.Add("stop");
            return ValueTask.FromResult(new IpcActionResult(Running: false, Paused: false));
        }

        public ValueTask<IpcActionResult> PauseAsync(CancellationToken cancellationToken)
        {
            Calls.Add("pause");
            return ValueTask.FromResult(new IpcActionResult(Running: false, Paused: true));
        }

        public ValueTask<IpcActionResult> ResumeAsync(CancellationToken cancellationToken)
        {
            Calls.Add("resume");
            return ValueTask.FromResult(new IpcActionResult(Running: true, Paused: false));
        }

        public ValueTask<IpcSlotResult> SaveAsync(int? slot, CancellationToken cancellationToken)
        {
            Calls.Add(
                "save:" + (slot?.ToString(CultureInfo.InvariantCulture) ?? "current"));
            if (SaveError is not null)
            {
                throw SaveError;
            }

            return ValueTask.FromResult(new IpcSlotResult(slot ?? 0, "/saves/slot.tdos", 100));
        }

        public ValueTask<IpcSlotResult> LoadAsync(int? slot, CancellationToken cancellationToken)
        {
            Calls.Add(
                "load:" + (slot?.ToString(CultureInfo.InvariantCulture) ?? "current"));
            return ValueTask.FromResult(new IpcSlotResult(slot ?? 0, "/saves/slot.tdos", 100));
        }

        public ValueTask<IpcScreenshotResult> ScreenshotAsync(CancellationToken cancellationToken)
        {
            Calls.Add("screenshot");
            return ValueTask.FromResult(new IpcScreenshotResult("/shots/shot.png", 320, 240));
        }

        public ValueTask<IpcCheatResult[]> ListCheatsAsync(CancellationToken cancellationToken)
        {
            Calls.Add("cheats");
            return ValueTask.FromResult<IpcCheatResult[]>([]);
        }

        public ValueTask<IpcCheatResult> SetCheatAsync(
            string id,
            bool enabled,
            CancellationToken cancellationToken)
        {
            Calls.Add($"cheat:{id}:{enabled}");
            return ValueTask.FromResult(new IpcCheatResult(id, id, null, enabled));
        }

        public ValueTask<IpcPatchResult[]> ListPatchesAsync(CancellationToken cancellationToken)
        {
            Calls.Add("patches");
            return ValueTask.FromResult<IpcPatchResult[]>([]);
        }

        public ValueTask<IpcPatchResult> SetPatchAsync(
            string id,
            bool enabled,
            CancellationToken cancellationToken)
        {
            Calls.Add($"patch:{id}:{enabled}");
            return ValueTask.FromResult(new IpcPatchResult(id, id, null, null, enabled));
        }
    }
}
