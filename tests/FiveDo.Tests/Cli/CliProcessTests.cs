using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using FiveDo.Audio;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Input;
using FiveDo.Machine;
using FiveDo.Storage;
using FiveDo.Tests.Storage;

namespace FiveDo.Tests.Cli;

[CollectionDefinition("Console", DisableParallelization = true)]
public sealed class CliConsoleGroup;

[Collection("Console")]
public sealed class CliProcessTests
{
    [Fact]
    public void Version_ReturnsZeroAndPrintsProductName()
    {
        CliResult result = Invoke("--version");

        Assert.Equal(0, result.Code);
        Assert.Contains("5DO", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void NoArguments_PrintsUsage()
    {
        CliResult result = Invoke();

        Assert.Equal(0, result.Code);
        Assert.Contains("Usage: 5do", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void CliRuntimeConfig_EnablesReflectionJsonFallback()
    {
        string configPath = Path.Combine(AppContext.BaseDirectory, "FiveDo.Cli.runtimeconfig.json");
        Assert.True(File.Exists(configPath), $"Missing CLI runtime config at {configPath}.");
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(configPath));
        JsonElement properties = document.RootElement
            .GetProperty("runtimeOptions")
            .GetProperty("configProperties");

        Assert.True(
            properties.TryGetProperty(
                "System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault",
                out JsonElement reflection),
            "The CLI runtime config must enable the reflection JSON fallback.");
        Assert.True(reflection.GetBoolean());
    }

    [Fact]
    public void UnknownCommand_ReturnsTwo()
    {
        CliResult result = Invoke("not-a-command");

        Assert.Equal(2, result.Code);
        Assert.Contains("Unknown command", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownCommand_JsonReturnsStructuredError()
    {
        CliResult result = Invoke("not-a-command", "--json");

        Assert.Equal(2, result.Code);
        Assert.Contains("\"ok\": false", result.Output, StringComparison.Ordinal);
        Assert.Contains("Unknown command", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void UpdateInstallYes_RefusesWhenTheDesktopHoldsTheInstanceLock()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-update-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string previousData = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR") ?? string.Empty;
        string? previousMultiple = Environment.GetEnvironmentVariable(
            InstanceLock.BypassEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", directory);
            Environment.SetEnvironmentVariable(InstanceLock.BypassEnvironmentVariable, null);
            Assert.True(InstanceLock.TryAcquire(directory, out InstanceLock? desktopLock, out _));
            using (desktopLock)
            {
                CliResult result = Invoke("update", "install", "--yes", "--json");

                Assert.Equal(1, result.Code);
                Assert.Contains("Close the running 5DO desktop", result.Output, StringComparison.Ordinal);
                Assert.Contains("\"ok\": false", result.Output, StringComparison.Ordinal);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                "FIVEDO_DATA_DIR",
                previousData.Length == 0 ? null : previousData);
            Environment.SetEnvironmentVariable(
                InstanceLock.BypassEnvironmentVariable,
                previousMultiple);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void UpdateInstallYes_RefusesWhenMultipleInstancesAreAllowed()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-update-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string previousData = Environment.GetEnvironmentVariable("FIVEDO_DATA_DIR") ?? string.Empty;
        string? previousMultiple = Environment.GetEnvironmentVariable(
            InstanceLock.BypassEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable("FIVEDO_DATA_DIR", directory);
            Environment.SetEnvironmentVariable(InstanceLock.BypassEnvironmentVariable, "1");
            CliResult result = Invoke("update", "install", "--yes");

            Assert.Equal(1, result.Code);
            Assert.Contains("FIVEDO_ALLOW_MULTIPLE=1", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                "FIVEDO_DATA_DIR",
                previousData.Length == 0 ? null : previousData);
            Environment.SetEnvironmentVariable(
                InstanceLock.BypassEnvironmentVariable,
                previousMultiple);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void RunWithoutBios_ReturnsOne()
    {
        CliResult result = Invoke("run");

        Assert.Equal(1, result.Code);
        Assert.Contains("--bios", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_HardwareDump_WritesTheInspectorSnapshot()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-hardware-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var biosPath = Path.Combine(directory, "bios.bin");
            var hardwarePath = Path.Combine(directory, "hardware.json");
            File.WriteAllBytes(biosPath, new byte[1_048_576]);

            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--hardware-dump",
                hardwarePath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.True(File.Exists(hardwarePath));
            var json = File.ReadAllText(hardwarePath);
            Assert.Contains("\"arm\"", json, StringComparison.Ordinal);
            Assert.Contains("\"clio\"", json, StringComparison.Ordinal);
            Assert.Contains("\"madam\"", json, StringComparison.Ordinal);
            Assert.Contains("\"sport\"", json, StringComparison.Ordinal);
            Assert.Contains("\"dsp\"", json, StringComparison.Ordinal);
            Assert.Contains("\"cdrom\"", json, StringComparison.Ordinal);
            Assert.Contains("\"memory\"", json, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Run_HardwareDumpWithTraceWriters_WritesBothOutputs()
    {
        string directory = Path.Combine(
            Path.GetTempPath(),
            "fivedo-cli-hardware-trace-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var biosPath = Path.Combine(directory, "bios.bin");
            var hardwarePath = Path.Combine(directory, "hardware.json");
            var clioReadTracePath = Path.Combine(directory, "clio-read.txt");
            var clioTracePath = Path.Combine(directory, "clio.txt");
            var clioTimerTracePath = Path.Combine(directory, "clio-timer.txt");
            var fiqTracePath = Path.Combine(directory, "fiq.txt");
            var cdTracePath = Path.Combine(directory, "cd.txt");
            var cdRegisterTracePath = Path.Combine(directory, "cd-register.txt");
            var celTracePath = Path.Combine(directory, "cel.txt");
            var kprintPath = Path.Combine(directory, "kprint.txt");
            var watchLowMemPath = Path.Combine(directory, "watch.txt");
            File.WriteAllBytes(biosPath, new byte[1_048_576]);

            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--clio-read-trace",
                clioReadTracePath,
                "--clio-trace",
                clioTracePath,
                "--clio-timer-trace",
                clioTimerTracePath,
                "--fiq-trace",
                fiqTracePath,
                "--cd-trace",
                cdTracePath,
                "--cd-register-trace",
                cdRegisterTracePath,
                "--cel-trace",
                celTracePath,
                "--kprint",
                kprintPath,
                "--watch-lowmem",
                watchLowMemPath,
                "--hardware-dump",
                hardwarePath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.True(File.Exists(hardwarePath));
            Assert.Contains("\"clio\"", File.ReadAllText(hardwarePath), StringComparison.Ordinal);
            Assert.True(File.Exists(clioReadTracePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Run_ArmTimingOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--arm-timing",
                "arm60",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"armTiming\": \"Arm60Datasheet\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CelProfile_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cel-profile",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"celProfile\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"commands\": 0", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_MemoryOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--memory",
                "42",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"memory\": \"42\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidMemoryOption_ReturnsTwo()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--memory",
                "31");

            Assert.Equal(1, result.Code);
            Assert.Contains("--memory", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CycleClassesOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cycle-classes",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"cycleClasses\": [", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"instructionClass\": \"Multiply\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_WithoutCycleClassesOption_OmitsTheField()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.DoesNotContain("\"cycleClasses\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_ClioTimerStatsOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--clio-timer-stats",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"timerStats\": []", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_WithoutClioTimerStatsOption_OmitsTheField()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.DoesNotContain("\"timerStats\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_ClioTimersOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--clio-timers",
                "opera",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"clioTimers\": \"OperaScheduler\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CelTimingOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cel-timing",
                "opera",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"celTiming\": \"OperaBusy\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidCelTiming_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cel-timing",
                "bogus");

            Assert.Equal(1, result.Code);
            Assert.Contains("--cel-timing", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CdromTimingOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cd-timing",
                "opera",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"cdromTiming\": \"OperaCycleBased\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidCdromTiming_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cd-timing",
                "bogus");

            Assert.Equal(1, result.Code);
            Assert.Contains("--cd-timing", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CdSpeedOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cd-timing",
                "opera",
                "--cd-speed",
                "8x",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"cdSpeed\": \"X8\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidCdSpeed_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cd-speed",
                "3x");

            Assert.Equal(1, result.Code);
            Assert.Contains("--cd-speed", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InputDevices_AreReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--input-device",
                "1=mouse,3=lightgun,4=arcade-lightgun,5=flightstick,6=orbatak-trackball",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains(
                "\"inputDevices\": \"1=mouse,2=joypad,3=lightgun,4=arcade-lightgun,5=flightstick,6=orbatak-trackball,7=joypad,8=joypad\"",
                result.Output,
                StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_EightPortInputDeviceAndActiveCount_AreAccepted()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--input-device",
                "8=lightgun",
                "--active-devices",
                "8",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"inputDevices\":", result.Output, StringComparison.Ordinal);
            Assert.Contains("8=lightgun", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidActiveDevices_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--active-devices",
                "9");

            Assert.Equal(1, result.Code);
            Assert.Contains("--active-devices", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidInputDevice_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--input-device",
                "1=banana");

            Assert.Equal(1, result.Code);
            Assert.Contains("--input-device", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidPbusFormat_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--pbus-format",
                "banana");

            Assert.Equal(1, result.Code);
            Assert.Contains("--pbus-format", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_AccuracyProfile_IsReportedAndSetsTheTimingOptions()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--profile",
                "accuracy",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"profile\": \"Accuracy\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"armTiming\": \"Arm60Datasheet\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"clioTimers\": \"OperaScheduler\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"celTiming\": \"OperaBusy\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"cdromTiming\": \"OperaCycleBased\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_ExplicitTimingOverridesTheProfile()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--profile",
                "accuracy",
                "--arm-timing",
                "freedo",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"profile\": \"Custom\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"armTiming\": \"FreeDoCompatible\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidProfile_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--profile",
                "turbo");

            Assert.Equal(1, result.Code);
            Assert.Contains("--profile", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidClioTimers_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--clio-timers",
                "bogus");

            Assert.Equal(1, result.Code);
            Assert.Contains("--clio-timers", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CpuClockOption_IsReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cpu-clock",
                "2x",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"cpuClock\": 25000000", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_OperaAccuracyOptions_AreReportedInJson()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--opera-dipir",
                "--opera-soft-reset",
                "--swi-hle",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"operaDipir\": true", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"operaSoftReset\": true", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"swiHle\": true", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_CpuBackendJit_MatchesInterpreterHash()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult interpreter = Invoke(
                "run", "--bios", biosPath, "--frames", "10", "--cpu-backend", "interpreter", "--json");
            CliResult jit = Invoke(
                "run", "--bios", biosPath, "--frames", "10", "--cpu-backend", "jit", "--json");

            Assert.Equal(0, interpreter.Code);
            Assert.Equal(0, jit.Code);
            using JsonDocument interpreterJson = JsonDocument.Parse(interpreter.Output);
            using JsonDocument jitJson = JsonDocument.Parse(jit.Output);
            Assert.Equal(
                interpreterJson.RootElement.GetProperty("frameHash").GetUInt32(),
                jitJson.RootElement.GetProperty("frameHash").GetUInt32());
            Assert.Equal(
                interpreterJson.RootElement.GetProperty("instructions").GetInt64(),
                jitJson.RootElement.GetProperty("instructions").GetInt64());
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidCpuBackend_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cpu-backend",
                "banana");

            Assert.Equal(1, result.Code);
            Assert.Contains("--cpu-backend", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void SettingsOptions_PrintsTheMachineOptionRegistry()
    {
        CliResult markdown = Invoke("settings", "options");
        CliResult json = Invoke("settings", "options", "--json");

        Assert.Equal(0, markdown.Code);
        Assert.Contains("| armTiming | --arm-timing |", markdown.Output, StringComparison.Ordinal);
        Assert.Contains("| operaDipir | --opera-dipir |", markdown.Output, StringComparison.Ordinal);
        Assert.Equal(0, json.Code);
        Assert.Contains("\"key\": \"cpuClock\"", json.Output, StringComparison.Ordinal);
        Assert.Contains("\"key\": \"operaSoftReset\"", json.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_GameProfileOption_AppliesTimingAndRegion()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        var profilePath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-profile-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            File.WriteAllText(
                profilePath,
                """
                {
                  "Profile": "Accuracy",
                  "Region": "Pal1",
                  "ArmTiming": "Arm60Datasheet",
                  "ClioTimers": "OperaScheduler",
                  "CelTiming": "OperaBusy",
                  "CdromTiming": "OperaCycleBased",
                  "CdSpeed": "X8",
                  "CpuClockMultiplier": 1.5,
                  "CdAudioVolume": 0.8,
                  "CdAudioMuted": false,
                  "FixMode": "BitTiming5",
                  "HighResolution": true
                }
                """);

            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "1",
                "--game-profile",
                profilePath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"armTiming\": \"Arm60Datasheet\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"clioTimers\": \"OperaScheduler\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"cdSpeed\": \"X8\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"cpuClock\": 18750000", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"region\": \"Pal1\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"fixMode\": 16", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"sourceHeight\": 576", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
            File.Delete(profilePath);
        }
    }

    [Fact]
    public void Run_RandomSeedOption_IsAppliedToTheDsp()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--random-seed",
                "0x1234",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"dspSeed\": 4660", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidRandomSeed_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--random-seed",
                "not-a-seed");

            Assert.Equal(1, result.Code);
            Assert.Contains("--random-seed", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidCpuClock_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--cpu-clock",
                "8x");

            Assert.Equal(1, result.Code);
            Assert.Contains("--cpu-clock", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Run_InvalidArmTiming_ReturnsOne()
    {
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--arm-timing",
                "bogus");

            Assert.Equal(1, result.Code);
            Assert.Contains("--arm-timing", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void StateInspectMissingFile_ReturnsOne()
    {
        CliResult result = Invoke("state", "inspect", Path.Combine(Path.GetTempPath(), "missing-fivedo-state.tdos"));

        Assert.Equal(1, result.Code);
        Assert.Contains("error:", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void AudioAnalyze_ReportsPcmStatistics()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-audio-{Guid.NewGuid():N}.wav");
        try
        {
            using (var sink = new WavAudioSink(path))
            {
                sink.PushSample(new AudioSample(100, -100).Packed);
                sink.PushSample(new AudioSample(0, 0).Packed);
            }

            CliResult result = Invoke("audio", "analyze", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"frames\": 2", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"peak\": 100", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"silentFrames\": 1", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Bench_ReturnsZero()
    {
        CliResult result = Invoke("bench", "--frames", "2");

        Assert.Equal(0, result.Code);
        Assert.Contains("frames:", result.Output, StringComparison.Ordinal);
        Assert.Contains("fps:", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Bench_ProfileOptionReportsTiming()
    {
        CliResult result = Invoke("bench", "--frames", "2", "--profile", "accuracy", "--json");

        Assert.Equal(0, result.Code);
        Assert.Contains("\"profile\": \"Accuracy\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"armTiming\": \"Arm60Datasheet\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"clioTimers\": \"OperaScheduler\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"celTiming\": \"OperaBusy\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"cdromTiming\": \"OperaCycleBased\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"cpuClock\": 12500000", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Bench_CpuClockAndMemoryOptionsAreReported()
    {
        CliResult result = Invoke(
            "bench",
            "--frames",
            "2",
            "--cpu-clock",
            "2x",
            "--memory",
            "42",
            "--json");

        Assert.Equal(0, result.Code);
        Assert.Contains("\"cpuClock\": 25000000", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"memory\": \"42\"", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void SelfTest_CoversEveryNamedProfile()
    {
        CliResult result = Invoke("selftest", "--json");

        Assert.Equal(0, result.Code);
        Assert.Contains("compatible profile detected", result.Output, StringComparison.Ordinal);
        Assert.Contains("compatible state roundtrip", result.Output, StringComparison.Ordinal);
        Assert.Contains("accuracy profile detected", result.Output, StringComparison.Ordinal);
        Assert.Contains("accuracy state roundtrip", result.Output, StringComparison.Ordinal);
        Assert.Contains("performance profile detected", result.Output, StringComparison.Ordinal);
        Assert.Contains("performance state roundtrip", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 board catalog resolves", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 state roundtrip", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 container roundtrip", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 input profile mapping", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 input script parse", result.Output, StringComparison.Ordinal);
        Assert.Contains("m2 storage paths", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void DiscPlaylist_ListsEntriesInOrder()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-playlist-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var playlist = Path.Combine(directory, "game.m3u");
            File.WriteAllText(
                playlist,
                "#EXTM3U\n#EXTINF:0,First Disc\ndisc1.chd\n# comment\n#EXTINF:0,Second Disc\ndisc2.chd\n");

            CliResult result = Invoke("disc", "playlist", playlist, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"count\": 2", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"displayName\": \"First Disc\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"displayName\": \"Second Disc\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("disc2.chd", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscTracks_ReportsAnIsoImage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-{Guid.NewGuid():N}.iso");
        try
        {
            File.WriteAllBytes(path, new byte[3 * 2048]);

            CliResult result = Invoke("disc", "tracks", path);

            Assert.Equal(0, result.Code);
            Assert.Contains("track 1:", result.Output, StringComparison.Ordinal);
            Assert.Contains("format=iso", result.Output, StringComparison.Ordinal);
            Assert.Contains("dataSize=6144", result.Output, StringComparison.Ordinal);
            Assert.Contains("frames=3", result.Output, StringComparison.Ordinal);

            CliResult json = Invoke("disc", "tracks", path, "--json");
            Assert.Equal(0, json.Code);
            Assert.Contains("\"tracks\"", json.Output, StringComparison.Ordinal);
            Assert.Contains("\"dataSize\": 6144", json.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FsListAndExtract_ReadAnIsoImage()
    {
        var discPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-fs-{Guid.NewGuid():N}.iso");
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-fs-out-{Guid.NewGuid():N}");
        try
        {
            var image = SyntheticOperaDisc.Build(
                [
                    new SyntheticOperaDisc.EntrySpec("HELLO.TXT", IsDirectory: false, Lba: 2, LengthBytes: 5),
                    new SyntheticOperaDisc.EntrySpec("SUB", IsDirectory: true, Lba: 3, LengthBytes: 2048),
                ],
                blockCount: 5,
                label: "TESTDISC",
                directories: new Dictionary<uint, IReadOnlyList<SyntheticOperaDisc.EntrySpec>>
                {
                    [3] = [new SyntheticOperaDisc.EntrySpec("NESTED.BIN", IsDirectory: false, Lba: 4, LengthBytes: 4)],
                });
            SyntheticOperaDisc.WriteFile(image, 2, "hello"u8);
            SyntheticOperaDisc.WriteFile(image, 4, "nest"u8);
            File.WriteAllBytes(discPath, image);

            CliResult list = Invoke("fs", "list", discPath);
            Assert.Equal(0, list.Code);
            Assert.Contains("volume=TESTDISC entries=4", list.Output, StringComparison.Ordinal);
            Assert.Contains("[F] HELLO.TXT 5 lba=2", list.Output, StringComparison.Ordinal);
            Assert.Contains("[D] SUB 2048 lba=3", list.Output, StringComparison.Ordinal);

            CliResult json = Invoke("fs", "list", discPath, "--json");
            Assert.Equal(0, json.Code);
            Assert.Contains("\"ok\": true", json.Output, StringComparison.Ordinal);
            Assert.Contains("\"path\": \"\\\\HELLO.TXT\"", json.Output, StringComparison.Ordinal);

            CliResult extract = Invoke("fs", "extract", discPath, "--out", outputDirectory, "--json");
            Assert.Equal(0, extract.Code);
            Assert.Contains("\"extracted\": 2", extract.Output, StringComparison.Ordinal);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(outputDirectory, "HELLO.TXT")));
            Assert.Equal("nest", File.ReadAllText(Path.Combine(outputDirectory, "SUB", "NESTED.BIN")));
        }
        finally
        {
            File.Delete(discPath);
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public void FsList_ReadsRawBinAndCueImages()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-fs-bin-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var image = SyntheticOperaDisc.Build(
                [new SyntheticOperaDisc.EntrySpec("HELLO.TXT", IsDirectory: false, Lba: 2, LengthBytes: 5)],
                blockCount: 3);
            SyntheticOperaDisc.WriteFile(image, 2, "hello"u8);
            var binPath = Path.Combine(directory, "disc.bin");
            var cuePath = Path.Combine(directory, "disc.cue");
            File.WriteAllBytes(binPath, ToRawBin(image));
            File.WriteAllText(
                cuePath,
                $"FILE \"{Path.GetFileName(binPath)}\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n");

            CliResult bin = Invoke("fs", "list", binPath);
            Assert.Equal(0, bin.Code);
            Assert.Contains("entries=2", bin.Output, StringComparison.Ordinal);

            CliResult cue = Invoke("fs", "list", cuePath);
            Assert.Equal(0, cue.Code);
            Assert.Contains("entries=2", cue.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscAudio_ExtractsACddaTrackToWav()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-cdda-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var dataPath = Path.Combine(directory, "data.bin");
            var audioPath = Path.Combine(directory, "audio.bin");
            var cuePath = Path.Combine(directory, "disc.cue");
            var wavPath = Path.Combine(directory, "track2.wav");
            File.WriteAllBytes(dataPath, new byte[2 * 2048]);
            var audio = new byte[2 * 2352];
            for (var i = 0; i < audio.Length; i += 4)
            {
                audio[i] = 0x11;
                audio[i + 1] = 0x22;
                audio[i + 2] = 0x33;
                audio[i + 3] = 0x44;
            }

            File.WriteAllBytes(audioPath, audio);
            File.WriteAllText(
                cuePath,
                "FILE \"data.bin\" BINARY\n"
                + "  TRACK 01 MODE1/2048\n"
                + "    INDEX 01 00:00:00\n"
                + "FILE \"audio.bin\" BINARY\n"
                + "  TRACK 02 AUDIO\n"
                + "    INDEX 01 00:00:00\n");

            CliResult result = Invoke(
                "disc", "audio", cuePath,
                "--track", "2",
                "--out", wavPath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Equal(string.Empty, result.Error);
            Assert.Contains("\"track\": 2", result.Output, StringComparison.Ordinal);
            byte[] wav = File.ReadAllBytes(wavPath);
            Assert.True(wav.Length > 44);
            Assert.Equal("RIFF"u8.ToArray(), wav[..4]);
            Assert.Equal("WAVE"u8.ToArray(), wav[8..12]);
            Assert.Equal(audio.AsSpan(0, 64).ToArray(), wav.AsSpan(44, 64).ToArray());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscAudio_ExplainsADataOnlyDiscHasNoCddaTracks()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-cdda-data-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var dataPath = Path.Combine(directory, "data.bin");
            var cuePath = Path.Combine(directory, "disc.cue");
            var wavPath = Path.Combine(directory, "track.wav");
            File.WriteAllBytes(dataPath, new byte[2 * 2048]);
            File.WriteAllText(
                cuePath,
                "FILE \"data.bin\" BINARY\n"
                + "  TRACK 01 MODE1/2048\n"
                + "    INDEX 01 00:00:00\n");

            CliResult result = Invoke("disc", "audio", cuePath, "--out", wavPath);

            Assert.Equal(1, result.Code);
            Assert.Contains("no CD-DA tracks", result.Error, StringComparison.Ordinal);
            Assert.False(File.Exists(wavPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscTracks_ReportsARawBinImage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-{Guid.NewGuid():N}.bin");
        try
        {
            var image = new byte[2 * 2352];
            image[0] = 0x00;
            for (var i = 1; i <= 10; i++)
            {
                image[i] = 0xFF;
            }

            image[11] = 0x00;
            image[15] = 1;
            File.WriteAllBytes(path, image);

            CliResult result = Invoke("disc", "tracks", path);

            Assert.Equal(0, result.Code);
            Assert.Contains("format=bin", result.Output, StringComparison.Ordinal);
            Assert.Contains("frames=2", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] ToRawBin(byte[] iso)
    {
        const int rawSectorSize = 2352;
        var raw = new byte[(iso.Length / 2048) * rawSectorSize];
        for (var sector = 0; sector < iso.Length / 2048; sector++)
        {
            var offset = sector * rawSectorSize;
            raw[offset] = 0;
            for (var i = 1; i <= 10; i++)
            {
                raw[offset + i] = 0xFF;
            }

            raw[offset + 11] = 0;
            raw[offset + 15] = 1;
            iso.AsSpan(sector * 2048, 2048).CopyTo(raw.AsSpan(offset + 16));
        }

        return raw;
    }

    [Fact]
    public void BiosScan_ReportsPrimarySecondaryAndErrors()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-scan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "fz1.bin"), new byte[1_048_576]);
            File.WriteAllBytes(Path.Combine(folder, "kanji.bin"), new byte[512]);
            File.WriteAllBytes(Path.Combine(folder, "bad.bin"), new byte[1_048_577]);

            CliResult result = Invoke("bios", "scan", folder, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"primaryCount\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"secondaryCount\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"errorCount\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"kind\": \"Primary\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void BiosInfo_ReportsRegionMetadata()
    {
        var path = Path.Combine(Path.GetTempPath(), $"panafz1-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, new byte[1_048_576]);

            CliResult result = Invoke("bios", "info", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"kind\": \"Primary\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"territory\": \"Usa\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"region\": \"USA (NTSC)\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Run_BiosAuto_SelectsFromFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-auto-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "panafz1.bin"), new byte[1_048_576]);

            CliResult result = Invoke(
                "run",
                "--bios-auto",
                folder,
                "--frames",
                "0",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"biosSource\": \"auto\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"biosName\": \"panafz1\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Run_Bios2_ReportsTheSecondaryHash()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios2-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var primary = new byte[1_048_576];
            var secondary = new byte[512];
            var primaryPath = Path.Combine(folder, "panafz1.bin");
            var secondaryPath = Path.Combine(folder, "kanji.bin");
            File.WriteAllBytes(primaryPath, primary);
            File.WriteAllBytes(secondaryPath, secondary);
            var expected = BiosImage.FromBytes(primary, secondary).Md5Bios2;

            CliResult result = Invoke(
                "run",
                "--bios",
                primaryPath,
                "--bios2",
                secondaryPath,
                "--frames",
                "0",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains($"\"bios2Md5\": \"{expected}\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Run_AllowUnsignedDiscsPatchesTheBiosInMemory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-rsa-{Guid.NewGuid():N}.bin");
        try
        {
            byte[] retail = CreateBiosWithRsaSites();
            File.WriteAllBytes(path, retail);
            var expected = BiosImage.FromBytes(retail, allowUnsignedDiscs: true).Md5;

            CliResult result = Invoke(
                "run",
                "--bios",
                path,
                "--allow-unsigned-discs",
                "--frames",
                "0",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"biosRsaPatched\": true", result.Output, StringComparison.Ordinal);
            Assert.Contains($"\"biosMd5\": \"{expected}\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Run_AllowUnsignedDiscsWithoutAPatchSite_ReturnsOne()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-rsa-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, new byte[1_048_576]);

            CliResult result = Invoke(
                "run",
                "--bios",
                path,
                "--allow-unsigned-discs",
                "--frames",
                "0");

            Assert.Equal(1, result.Code);
            Assert.Contains("RSA check patch site", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BiosInfo_ReportsRsaPatchSites()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-rsa-{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllBytes(path, CreateBiosWithRsaSites());

            CliResult result = Invoke("bios", "info", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"rsaPatchSites\": 2", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"rsaDisabled\": false", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] CreateBiosWithRsaSites()
    {
        byte[] search = [0x00, 0x03, 0x13, 0xA0, 0x00, 0x01, 0x11, 0xA0];
        var bios = new byte[1_048_576];
        search.CopyTo(bios, 0x100);
        search.CopyTo(bios, 0x200);
        return bios;
    }

    [Fact]
    public void Run_BiosAndBiosAuto_ReturnsOne()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-conflict-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "panafz1.bin");
            File.WriteAllBytes(path, new byte[1_048_576]);

            CliResult result = Invoke("run", "--bios", path, "--bios-auto", folder, "--frames", "0");

            Assert.Equal(1, result.Code);
            Assert.Contains("--bios", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void BiosSelect_ChoosesAnImageForASyntheticDisc()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-select-{Guid.NewGuid():N}");
        var discPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-select-{Guid.NewGuid():N}.iso");
        Directory.CreateDirectory(folder);
        try
        {
            var primary = new byte[1_048_576];
            var europe = new byte[1_048_576];
            europe[28] = 234;
            File.WriteAllBytes(Path.Combine(folder, "panafz1.bin"), primary);
            File.WriteAllBytes(Path.Combine(folder, "panafz10e-anvil.bin"), europe);
            File.WriteAllBytes(discPath, new byte[4096]);
            var expected = BiosImage.FromBytes(europe).Md5;

            CliResult result = Invoke(
                "bios",
                "select",
                discPath,
                "--folder",
                folder,
                "--md5",
                expected,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"ok\": true", result.Output, StringComparison.Ordinal);
            Assert.Contains($"\"md5\": \"{expected}\"", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
            File.Delete(discPath);
        }
    }

    [Fact]
    public void NvramPath_GlobalWithoutDiscResolvesTheLegacyFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            CliResult result = Invoke("nvram", "path", "--dir", directory, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"mode\": \"global\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("nvram.ram", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"exists\": false", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void NvramPath_PerGameUsesTheDiscGameIdAndVersion()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}");
        var discPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.iso");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(discPath, new byte[4096]);
            CliResult result = Invoke(
                "nvram",
                "path",
                discPath,
                "--mode",
                "per-game",
                "--version",
                "2",
                "--dir",
                directory,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"mode\": \"per-game\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"version\": 2", result.Output, StringComparison.Ordinal);
            Assert.Contains("per-game", result.Output, StringComparison.Ordinal);
            Assert.Contains(".2.ram", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            File.Delete(discPath);
        }
    }

    [Fact]
    public void NvramImportExportAndResetRoundtripA32KImage()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}");
        var input = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.ram");
        var output = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.ram");
        Directory.CreateDirectory(directory);
        try
        {
            var bytes = NvramImage.CreateFresh().ToArray();
            bytes[321] = 0x5A;
            File.WriteAllBytes(input, bytes);

            CliResult import = Invoke("nvram", "import", "--in", input, "--dir", directory, "--json");
            Assert.Equal(0, import.Code);
            Assert.Contains("\"action\": \"import\"", import.Output, StringComparison.Ordinal);

            CliResult list = Invoke("nvram", "list", "--dir", directory, "--json");
            Assert.Equal(0, list.Code);
            Assert.Contains("nvram.ram", list.Output, StringComparison.Ordinal);

            CliResult export = Invoke("nvram", "export", "--out", output, "--dir", directory, "--json");
            Assert.Equal(0, export.Code);
            Assert.Equal(bytes, File.ReadAllBytes(output));

            CliResult reset = Invoke("nvram", "reset", "--dir", directory, "--json");
            Assert.Equal(0, reset.Code);
            var resetBytes = File.ReadAllBytes(Path.Combine(directory, "nvram.ram"));
            Assert.Equal(EmulatorConstants.NvramSize, resetBytes.Length);
            Assert.Equal(0, resetBytes[321]);
            Assert.Equal((byte)'n', resetBytes[40]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            File.Delete(input);
            File.Delete(output);
        }
    }

    [Fact]
    public void NvramPerGameImportExportUsesTheGameIdPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}");
        var discPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.iso");
        var input = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.ram");
        var output = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}.ram");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(discPath, new byte[4096]);
            var bytes = NvramImage.CreateFresh().ToArray();
            bytes[456] = 0x33;
            File.WriteAllBytes(input, bytes);

            CliResult import = Invoke(
                "nvram",
                "import",
                discPath,
                "--in",
                input,
                "--mode",
                "per-game",
                "--version",
                "1",
                "--dir",
                directory,
                "--json");
            Assert.Equal(0, import.Code);

            var files = Directory.GetFiles(directory, "*.1.ram", SearchOption.AllDirectories);
            Assert.Single(files);
            Assert.Contains("per-game", files[0], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(bytes, File.ReadAllBytes(files[0]));

            CliResult export = Invoke(
                "nvram",
                "export",
                discPath,
                "--out",
                output,
                "--mode",
                "per-game",
                "--version",
                "1",
                "--dir",
                directory,
                "--json");
            Assert.Equal(0, export.Code);
            Assert.Equal(bytes, File.ReadAllBytes(output));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            File.Delete(discPath);
            File.Delete(input);
            File.Delete(output);
        }
    }

    [Fact]
    public void Run_PerGameNvramWithoutDiscReturnsOne()
    {
        CliResult result = Invoke("run", "--bios", "unused.bin", "--frames", "0", "--nvram-mode", "per-game");

        Assert.Equal(1, result.Code);
        Assert.Contains("per-game", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_NvramLayoutOptionsCannotBeCombinedWithExplicitPath()
    {
        CliResult result = Invoke(
            "run",
            "--bios",
            "unused.bin",
            "--frames",
            "0",
            "--nvram",
            "custom.ram",
            "--nvram-version",
            "1");

        Assert.Equal(1, result.Code);
        Assert.Contains("--nvram", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_GlobalNvramVersionIsReportedAndSaved()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-nvram-{Guid.NewGuid():N}");
        var biosPath = Path.Combine(Path.GetTempPath(), $"fivedo-cli-bios-{Guid.NewGuid():N}.bin");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--nvram-mode",
                "global",
                "--nvram-version",
                "3",
                "--nvram-dir",
                directory,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"nvramMode\": \"global\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"nvramVersion\": 3", result.Output, StringComparison.Ordinal);
            Assert.Contains("nvram.3.ram", result.Output, StringComparison.Ordinal);
            var path = Path.Combine(directory, "nvram.3.ram");
            Assert.True(File.Exists(path));
            Assert.Equal(EmulatorConstants.NvramSize, new FileInfo(path).Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
            File.Delete(biosPath);
        }
    }

    [Fact]
    public void Nvram_InvalidVersionReturnsOne()
    {
        CliResult result = Invoke("nvram", "path", "--version", "10");

        Assert.Equal(1, result.Code);
        Assert.Contains("NVRAM version", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Cheat_AddListDisableRemove_Roundtrips()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-cheats-{Guid.NewGuid():N}");
        try
        {
            CliResult add = Invoke(
                "cheat",
                "add",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--name",
                "Infinite Health",
                "--code",
                "write8 0x2000 = 0x64",
                "--json");
            Assert.Equal(0, add.Code);
            Assert.Contains("\"ok\": true", add.Output, StringComparison.Ordinal);
            Assert.Contains("\"name\": \"Infinite Health\"", add.Output, StringComparison.Ordinal);

            CliResult list = Invoke(
                "cheat",
                "list",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--json");
            Assert.Equal(0, list.Code);
            Assert.Contains("\"name\": \"Infinite Health\"", list.Output, StringComparison.Ordinal);
            Assert.Contains("\"enabled\": true", list.Output, StringComparison.Ordinal);

            CliResult disable = Invoke(
                "cheat",
                "disable",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--name",
                "Infinite Health",
                "--json");
            Assert.Equal(0, disable.Code);

            CliResult afterDisable = Invoke(
                "cheat",
                "list",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--json");
            Assert.Contains("\"enabled\": false", afterDisable.Output, StringComparison.Ordinal);

            CliResult remove = Invoke(
                "cheat",
                "remove",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--name",
                "Infinite Health",
                "--json");
            Assert.Equal(0, remove.Code);
            Assert.Contains("\"count\": 0", remove.Output, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Cheat_AddMalformedCode_ReturnsOne()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-cheats-{Guid.NewGuid():N}");
        try
        {
            CliResult result = Invoke(
                "cheat",
                "add",
                "--game",
                "ABCD1234",
                "--dir",
                directory,
                "--name",
                "Broken",
                "--code",
                "write8 0x2000 =");

            Assert.Equal(1, result.Code);
            Assert.Contains("Expected", result.Error, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void MovieInfo_ReportsHeaderFields()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            var movie = new FiveDo.Tas.Movie(
                new FiveDo.Tas.MovieHeader
                {
                    GameName = "CLI Movie",
                    GameId = "ABCD1234",
                    StartFrame = 12,
                },
                [[0x00, 0x48, 0x01, 0x80]]);
            FiveDo.Tas.MovieFile.Save(path, movie);

            CliResult result = Invoke("movie", "info", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"gameName\": \"CLI Movie\"", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"frameCount\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"startFrame\": 12", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MovieVerify_WithoutTheRecordedDisc_FailsWithAnActionableMessage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}.5domovie");
        try
        {
            var movie = new FiveDo.Tas.Movie(
                new FiveDo.Tas.MovieHeader
                {
                    DiscHash = "33e5afe454a7c4da20b419a09e2045e2",
                    DiscFile = "missing-disc.iso",
                },
                [[0x00, 0x48]]);
            FiveDo.Tas.MovieFile.Save(path, movie);

            CliResult result = Invoke("movie", "verify", path);

            Assert.Equal(1, result.Code);
            Assert.Contains("Pass --disc", result.Error, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MovieRecordAndVerify_RoundtripFromState()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var biosPath = Path.Combine(directory, "bios.bin");
        var statePath = Path.Combine(directory, "start.state");
        var moviePath = Path.Combine(directory, "recorded.5domovie");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult start = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "2",
                "--state-out",
                statePath,
                "--json");
            Assert.Equal(0, start.Code);
            Assert.True(File.Exists(statePath));

            CliResult record = Invoke(
                "movie",
                "record",
                "--state-in",
                statePath,
                "--frames",
                "3",
                "--out",
                moviePath,
                "--json");
            Assert.Equal(0, record.Code);
            Assert.True(File.Exists(moviePath));

            CliResult verify = Invoke("movie", "verify", moviePath, "--json");
            Assert.Equal(0, verify.Code);
            Assert.Contains("\"movieVerification\": \"pass\"", verify.Output, StringComparison.Ordinal);
            Assert.Contains("\"movieFrames\": 3", verify.Output, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void MovieBranch_KeepsThePrefix()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.5domovie");
        var branchPath = Path.Combine(directory, "branch.5domovie");
        try
        {
            var movie = new FiveDo.Tas.Movie(
                new FiveDo.Tas.MovieHeader { GameName = "Branch" },
                [
                    new byte[] { 0x01 },
                    new byte[] { 0x02 },
                    new byte[] { 0x03 },
                ]);
            FiveDo.Tas.MovieFile.Save(sourcePath, movie);

            CliResult result = Invoke(
                "movie",
                "branch",
                sourcePath,
                "--frame",
                "2",
                "--out",
                branchPath,
                "--json");

            Assert.Equal(0, result.Code);
            FiveDo.Tas.Movie branch = FiveDo.Tas.MovieFile.Load(branchPath);
            Assert.Equal(2, branch.FrameCount);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void MovieTimeline_ExportsAndEditsASelectedPlayer()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.5domovie");
        var exportedPath = Path.Combine(directory, "player2.timeline.txt");
        var editedPath = Path.Combine(directory, "player2-edited.timeline.txt");
        try
        {
            var movie = new FiveDo.Tas.Movie(
                new FiveDo.Tas.MovieHeader { GameName = "Timeline" },
                [
                    Packet(new ControllerState(ControllerButton.A), new ControllerState(ControllerButton.B)),
                    Packet(new ControllerState(ControllerButton.A), new ControllerState(ControllerButton.B)),
                    Packet(ControllerState.Empty, ControllerState.Empty),
                ]);
            FiveDo.Tas.MovieFile.Save(sourcePath, movie);

            CliResult export = Invoke(
                "movie",
                "timeline",
                "export",
                sourcePath,
                "--out",
                exportedPath,
                "--player",
                "2",
                "--json");

            Assert.Equal(0, export.Code);
            Assert.Contains("@p2", File.ReadAllText(exportedPath), StringComparison.Ordinal);

            CliResult set = Invoke(
                "movie",
                "timeline",
                "set",
                exportedPath,
                "--frame",
                "1",
                "--buttons",
                "C,Down",
                "--player",
                "2",
                "--out",
                editedPath,
                "--json");

            Assert.Equal(0, set.Code);
            FiveDo.Tas.InputTimeline timeline = FiveDo.Tas.InputTimeline.Load(editedPath, 3);
            Assert.Equal(
                ControllerButton.C | ControllerButton.Down,
                timeline.StateAt(1, 1).Buttons);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private static byte[] Packet(ControllerState player1, ControllerState player2)
    {
        var packet = new byte[PbusEncoder.PacketSize];
        PbusEncoder.Encode([player1, player2], packet);
        return packet;
    }

    [Fact]
    public void MovieVerify_MismatchedEvidence_ReturnsTwo()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-movie-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var biosPath = Path.Combine(directory, "bios.bin");
        var statePath = Path.Combine(directory, "start.state");
        var moviePath = Path.Combine(directory, "bad.5domovie");
        try
        {
            File.WriteAllBytes(biosPath, new byte[1_048_576]);
            CliResult start = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "1",
                "--state-out",
                statePath,
                "--json");
            Assert.Equal(0, start.Code);

            var movie = new FiveDo.Tas.Movie(
                new FiveDo.Tas.MovieHeader
                {
                    GameName = "Bad Evidence",
                    StartFrame = 1,
                    FinalFrameHash = 0x12345678,
                    FinalProgramCounter = 0,
                },
                [
                    new byte[16],
                    new byte[16],
                ],
                File.ReadAllBytes(statePath));
            FiveDo.Tas.MovieFile.Save(moviePath, movie);

            CliResult verify = Invoke("movie", "verify", moviePath, "--json");

            Assert.Equal(2, verify.Code);
            Assert.Contains("\"movieVerification\": \"fail\"", verify.Output, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void SettingsValidateAndMigrate_ReportTheSchemaVersion()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"PreferOpenGl":false}""");

            CliResult validate = Invoke("settings", "validate", path, "--json");
            Assert.Equal(0, validate.Code);
            Assert.Contains("\"valid\": true", validate.Output, StringComparison.Ordinal);
            Assert.Contains("\"version\": 0", validate.Output, StringComparison.Ordinal);

            CliResult migrate = Invoke("settings", "migrate", path);
            Assert.Equal(0, migrate.Code);
            Assert.Contains($"toVersion:   {AppSettings.CurrentVersion}", migrate.Output, StringComparison.Ordinal);

            CliResult after = Invoke("settings", "validate", path);
            Assert.Equal(0, after.Code);
            Assert.Contains($"version: {AppSettings.CurrentVersion}", after.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SettingsValidate_ReturnsOneForMalformedJson()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ broken");
            CliResult result = Invoke("settings", "validate", path, "--json");
            Assert.Equal(1, result.Code);
            Assert.Contains("\"valid\": false", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("FourThree")]
    [InlineData("FiveFour")]
    [InlineData("SixteenNine")]
    [InlineData("SixteenTen")]
    [InlineData("TwentyOneNine")]
    public void SettingsValidate_AcceptsPresetAspectModes(string aspect)
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-settings-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, $$"""{"Aspect":"{{aspect}}"}""");

            CliResult result = Invoke("settings", "validate", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"valid\": true", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Run_SwapsDiscsAtTheRequestedFrame()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-cli-swap-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var first = Path.Combine(directory, "first.iso");
            var second = Path.Combine(directory, "second.iso");
            var bios = Path.Combine(directory, "bios.bin");
            File.WriteAllBytes(
                first,
                SyntheticOperaDisc.Build(
                    [new SyntheticOperaDisc.EntrySpec("A.TXT", IsDirectory: false, Lba: 2, LengthBytes: 1)],
                    blockCount: 4,
                    label: "FIRST"));
            File.WriteAllBytes(
                second,
                SyntheticOperaDisc.Build(
                    [new SyntheticOperaDisc.EntrySpec("B.TXT", IsDirectory: false, Lba: 2, LengthBytes: 1)],
                    blockCount: 4,
                    label: "SECOND"));
            File.WriteAllBytes(bios, new byte[1_048_576]);

            CliResult result = Invoke(
                "run",
                first,
                "--bios",
                bios,
                "--frames",
                "2",
                "--swap-at",
                "0",
                "--swap-disc",
                second,
                "--audio",
                "null",
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("swapped disc at frame 0", result.Error, StringComparison.Ordinal);
            Assert.Contains("\"ok\": true", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscVerify_DatMatchReportsTheGameAndMismatchReturnsOne()
    {
        var isoPath = Path.Combine(Path.GetTempPath(), $"fivedo-dat-{Guid.NewGuid():N}.iso");
        var datPath = Path.Combine(Path.GetTempPath(), $"fivedo-dat-{Guid.NewGuid():N}.dat");
        try
        {
            var data = new byte[4096];
            for (var sector = 0; sector < 2; sector++)
            {
                for (var i = 0; i < 2048; i++)
                {
                    data[(sector * 2048) + i] = (byte)((sector * 31) + (i * 7));
                }
            }

            File.WriteAllBytes(isoPath, data);
            File.WriteAllText(
                datPath,
                """
                <?xml version="1.0"?>
                <datafile>
                  <game name="DAT Test Game">
                    <description>Synthetic CLI test</description>
                    <rom name="dat-test.iso" size="4096" crc="013C6AE4" md5="3224F6D33D1FB002DEAE06DD6BEBA153" sha1="4EA34675DFFF1D66C21EC9052B387A3C82AAF7BE"/>
                  </game>
                </datafile>
                """);

            CliResult match = Invoke(
                "disc", "verify", isoPath, "--dat", datPath, "--json");

            Assert.Equal(0, match.Code);
            Assert.Contains("\"knownDump\": true", match.Output, StringComparison.Ordinal);
            Assert.Contains("DAT Test Game", match.Output, StringComparison.Ordinal);

            data[100] ^= 0xFF;
            File.WriteAllBytes(isoPath, data);
            CliResult mismatch = Invoke(
                "disc", "verify", isoPath, "--dat", datPath, "--json");

            Assert.Equal(1, mismatch.Code);
            Assert.Contains("\"knownDump\": false", mismatch.Output, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(isoPath);
            File.Delete(datPath);
        }
    }

    [Fact]
    public void GameDbStats_ReportsTheEmbeddedDatabase()
    {
        CliResult result = Invoke("gamedb", "stats", "--json");

        Assert.Equal(0, result.Code);
        Assert.Contains("\"command\": \"stats\"", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"databaseRecords\":", result.Output, StringComparison.Ordinal);
        Assert.Contains("\"coverage\": 0", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void GameDbScan_WritesDerivedRecords()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-gamedb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var isoPath = Path.Combine(directory, "My Test Game (USA).iso");
        var outPath = Path.Combine(directory, "scan.xml");
        try
        {
            var data = new byte[2048 * 4];
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = (byte)(0x5A ^ (i & 0xFF));
            }

            File.WriteAllBytes(isoPath, data);

            CliResult result = Invoke(
                "gamedb", "scan", directory, "--out", outPath, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"scanned\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("\"written\": 1", result.Output, StringComparison.Ordinal);
            Assert.True(File.Exists(outPath));
            string xml = File.ReadAllText(outPath);
            Assert.Contains("<name>My Test Game</name>", xml, StringComparison.Ordinal);
            Assert.Contains("<regions>US</regions>", xml, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void GameDbExport_WritesAFullDatabase()
    {
        var path = Path.Combine(Path.GetTempPath(), $"fivedo-gamedb-{Guid.NewGuid():N}.xml");
        try
        {
            CliResult result = Invoke("gamedb", "export", "--out", path, "--json");

            Assert.Equal(0, result.Code);
            Assert.True(File.Exists(path));
            Assert.Contains("<database>", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void GameDbMerge_AddsTheFragment()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"fivedo-gamedb-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var fragment = Path.Combine(directory, "fragment.xml");
        var output = Path.Combine(directory, "merged.xml");
        try
        {
            File.WriteAllText(
                fragment,
                """
                <?xml version="1.0"?>
                <database>
                  <game>
                    <id>FEEDFACE</id>
                    <checkSum>FEEDFACE000000000000000000000000</checkSum>
                    <name>Fragment Game</name>
                  </game>
                </database>
                """);

            CliResult result = Invoke(
                "gamedb", "merge", fragment, "--out", output, "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"added\": 1", result.Output, StringComparison.Ordinal);
            Assert.Contains("Fragment Game", File.ReadAllText(output), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscConvert_RoundTripsIsoAndReportsJson()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourcePath = Path.Combine(directory, "source.iso");
            string outputPath = Path.Combine(directory, "output.chd");
            var sectors = new byte[4 * IsoImage.SectorBytes];
            for (var i = 0; i < sectors.Length; i++)
            {
                sectors[i] = (byte)(i * 11);
            }

            File.WriteAllBytes(sourcePath, sectors);

            CliResult result = Invoke(
                "disc",
                "convert",
                sourcePath,
                "--out",
                outputPath,
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement root = document.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("chd", root.GetProperty("format").GetString());
            Assert.Equal(4, root.GetProperty("sectors").GetInt32());
            Assert.Equal(
                root.GetProperty("sourceHash").GetString(),
                root.GetProperty("outputHash").GetString());
            Assert.True(File.Exists(outputPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscConvert_RejectsACueOutputThatWouldOverwriteTheSourceBin()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-convert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourcePath = Path.Combine(directory, "game.bin");
            var sectors = new byte[4 * IsoImage.SectorBytes];
            for (var i = 0; i < sectors.Length; i++)
            {
                sectors[i] = (byte)(i * 13);
            }

            File.WriteAllBytes(sourcePath, sectors);
            byte[] original = File.ReadAllBytes(sourcePath);

            CliResult result = Invoke(
                "disc",
                "convert",
                sourcePath,
                "--out",
                Path.Combine(directory, "game.cue"));

            Assert.NotEqual(0, result.Code);
            Assert.Contains("overwrite", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(original, File.ReadAllBytes(sourcePath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscPatch_AppliesIpsAndReportsJson()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-patch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourcePath = Path.Combine(directory, "source.iso");
            string patchPath = Path.Combine(directory, "translation.ips");
            string outputPath = Path.Combine(directory, "patched.iso");
            byte[] source = [1, 2, 3, 4, 5, 6, 7, 8];
            File.WriteAllBytes(sourcePath, source);
            var patch = new List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            patch.AddRange([0, 0, 2, 0, 2, 0xAA, 0xBB]);
            patch.AddRange([0x45, 0x4F, 0x46]);
            File.WriteAllBytes(patchPath, patch.ToArray());

            CliResult result = Invoke(
                "disc",
                "patch",
                sourcePath,
                "--patch",
                patchPath,
                "--out",
                outputPath,
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement root = document.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("ips", root.GetProperty("format").GetString());
            Assert.Equal(8, root.GetProperty("targetBytes").GetInt64());
            Assert.Equal(8, root.GetProperty("outputBytes").GetInt64());
            Assert.Equal(64, root.GetProperty("sourceSha256").GetString()!.Length);
            Assert.Equal(64, root.GetProperty("targetSha256").GetString()!.Length);
            Assert.Equal(64, root.GetProperty("outputSha256").GetString()!.Length);
            Assert.Equal(source, File.ReadAllBytes(sourcePath));
            Assert.Equal([1, 2, 0xAA, 0xBB, 5, 6, 7, 8], File.ReadAllBytes(outputPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscPatch_InspectsXdeltaFixture()
    {
        string patchPath = Path.Combine(
            AppContext.BaseDirectory,
            "TestData",
            "DiscPatch",
            "xdelta-lzma.patch");
        Assert.True(File.Exists(patchPath), $"Missing xdelta3 fixture: {patchPath}");

        CliResult result = Invoke("disc", "patch", "inspect", patchPath, "--json");

        Assert.Equal(0, result.Code);
        using JsonDocument document = JsonDocument.Parse(result.Output);
        JsonElement root = document.RootElement;
        Assert.True(root.GetProperty("ok").GetBoolean());
        Assert.Equal("xdelta3", root.GetProperty("format").GetString());
        Assert.Equal("lzma", root.GetProperty("secondaryCompressor").GetString());
        Assert.True(root.GetProperty("windowCount").GetInt32() >= 1);
        Assert.True(root.GetProperty("targetBytes").GetInt64() > 0);
    }

    [Fact]
    public void DiscPatch_AppliesXdeltaFixture()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-xdelta-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourcePath = Path.Combine(directory, "source.bin");
            string patchPath = Path.Combine(
                AppContext.BaseDirectory,
                "TestData",
                "DiscPatch",
                "xdelta-none.patch");
            string outputPath = Path.Combine(directory, "target.bin");
            Assert.True(File.Exists(patchPath), $"Missing xdelta3 fixture: {patchPath}");
            File.WriteAllBytes(sourcePath, XdeltaFixtureData.Source);

            CliResult result = Invoke(
                "disc",
                "patch",
                sourcePath,
                "--patch",
                patchPath,
                "--out",
                outputPath,
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement root = document.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("xdelta3", root.GetProperty("format").GetString());
            Assert.Equal("none", root.GetProperty("secondaryCompressor").GetString());
            Assert.Equal(XdeltaFixtureData.Target.Length, root.GetProperty("targetBytes").GetInt64());
            Assert.Equal(XdeltaFixtureData.Source, File.ReadAllBytes(sourcePath));
            Assert.Equal(XdeltaFixtureData.Target, File.ReadAllBytes(outputPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void DiscPatch_AcceptsChdSourceAndWritesChd()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-patch-chd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sourceIso = Path.Combine(directory, "source.iso");
            string sourceChd = Path.Combine(directory, "source.chd");
            string patchPath = Path.Combine(directory, "translation.ips");
            string outputPath = Path.Combine(directory, "patched.chd");
            var source = new byte[8 * IsoImage.SectorBytes];
            for (var i = 0; i < source.Length; i++)
            {
                source[i] = (byte)((i * 17) + 3);
            }

            File.WriteAllBytes(sourceIso, source);
            using (IDiscSource disc = DiscImageFactory.Open(sourceIso))
            {
                DiscImageWriter.Write(disc, sourceChd, DiscImageFormat.Chd);
            }

            var patch = new List<byte>();
            patch.AddRange("PATCH"u8.ToArray());
            patch.AddRange([0x00, 0x08, 0x00, 0x00, 0x02, 0xAA, 0xBB]);
            patch.AddRange([0x45, 0x4F, 0x46]);
            File.WriteAllBytes(patchPath, patch.ToArray());

            CliResult result = Invoke(
                "disc",
                "patch",
                sourceChd,
                "--patch",
                patchPath,
                "--out",
                outputPath,
                "--json");

            Assert.Equal(0, result.Code);
            using JsonDocument document = JsonDocument.Parse(result.Output);
            JsonElement root = document.RootElement;
            Assert.True(root.GetProperty("ok").GetBoolean());
            Assert.Equal("ips", root.GetProperty("format").GetString());
            Assert.Equal(source.Length, root.GetProperty("sourceBytes").GetInt64());
            Assert.Equal(source.Length, root.GetProperty("targetBytes").GetInt64());
            Assert.True(root.GetProperty("outputBytes").GetInt64() > 0);
            Assert.Equal(64, root.GetProperty("outputSha256").GetString()!.Length);
            using IDiscSource patched = DiscImageFactory.Open(outputPath);
            Assert.Equal(8, patched.SectorCount);
            var sector = new byte[IsoImage.SectorBytes];
            patched.ReadSector(1, sector);
            Assert.Equal(0xAA, sector[0]);
            Assert.Equal(0xBB, sector[1]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void StateFourDo_ImportAndExportRoundTrip()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-4do-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            FiveDoMachine machine = new();
            machine.RunFrames(1);
            using var state = new MemoryStream();
            machine.SaveState(state);
            byte[] fourDo = FourDoStateConverter.Export(state.ToArray(), out _);
            string fourDoPath = Path.Combine(directory, "run.4dosav");
            File.WriteAllBytes(fourDoPath, fourDo);

            string biosPath = Path.Combine(directory, "bios.bin");
            File.WriteAllBytes(biosPath, new byte[EmulatorConstants.RomBankSize]);
            string statePath = Path.Combine(directory, "run.state");

            CliResult import = Invoke(
                "state",
                "import-4do",
                fourDoPath,
                "--bios",
                biosPath,
                "--out",
                statePath,
                "--json");

            Assert.Equal(0, import.Code);
            Assert.Contains("\"ok\": true", import.Output, StringComparison.Ordinal);
            Assert.True(File.Exists(statePath));

            string exportedPath = Path.Combine(directory, "roundtrip.4dosav");
            CliResult export = Invoke(
                "state",
                "export-4do",
                statePath,
                "--out",
                exportedPath,
                "--json");

            Assert.Equal(0, export.Code);
            Assert.Contains("\"ok\": true", export.Output, StringComparison.Ordinal);
            FourDoSaveState parsed = FourDoSaveState.Parse(File.ReadAllBytes(exportedPath));
            Assert.Equal(12, parsed.PointerSize);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Run_InputLuaOptionLoadsAScript()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-lua-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string biosPath = Path.Combine(directory, "bios.bin");
            File.WriteAllBytes(biosPath, new byte[EmulatorConstants.RomBankSize]);
            string scriptPath = Path.Combine(directory, "input.lua");
            File.WriteAllText(
                scriptPath,
                """
                frame(0, "A")
                frame(2, "B")
                release(4)
                """);

            CliResult result = Invoke(
                "run",
                "--bios",
                biosPath,
                "--frames",
                "0",
                "--input-lua",
                scriptPath,
                "--json");

            Assert.Equal(0, result.Code);
            Assert.Contains("\"ok\": true", result.Output, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void MovieTimeline_ExportSetApplyRoundTrip()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fivedo-cli-timeline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var recorder = new FiveDo.Tas.MovieRecorder();

            for (var frame = 0; frame < 8; frame++)
            {
                ControllerState state = frame switch
                {
                    0 => new ControllerState(ControllerButton.A),
                    2 => new ControllerState(ControllerButton.B),
                    5 => ControllerState.Empty,
                    _ => frame < 2 ? new ControllerState(ControllerButton.A) : ControllerState.Empty,
                };
                var packet = new byte[PbusEncoder.PacketSize];
                PbusEncoder.Encode([state], packet);
                recorder.Record(packet);
            }

            FiveDo.Tas.Movie movie = recorder.Build(
                new FiveDo.Tas.MovieHeader { GameName = "timeline", FrameCount = 8 });
            string moviePath = Path.Combine(directory, "input.5domovie");
            FiveDo.Tas.MovieFile.Save(moviePath, movie);

            string scriptPath = Path.Combine(directory, "input.timeline.txt");
            CliResult export = Invoke(
                "movie", "timeline", "export", moviePath, "--out", scriptPath, "--json");
            Assert.Equal(0, export.Code);
            Assert.True(File.Exists(scriptPath));

            string editedPath = Path.Combine(directory, "edited.timeline.txt");
            CliResult set = Invoke(
                "movie", "timeline", "set", scriptPath,
                "--frame", "3", "--buttons", "Up,Down", "--out", editedPath, "--json");
            Assert.Equal(0, set.Code);
            Assert.True(File.Exists(editedPath));

            string appliedPath = Path.Combine(directory, "applied.5domovie");
            CliResult apply = Invoke(
                "movie", "timeline", "apply", editedPath, moviePath,
                "--out", appliedPath, "--json");
            Assert.Equal(0, apply.Code);
            FiveDo.Tas.Movie applied = FiveDo.Tas.MovieFile.Load(appliedPath);
            ControllerState[] controllers = applied.GetControllers(3);
            Assert.True(controllers[0].IsDown(ControllerButton.Up));
            Assert.True(controllers[0].IsDown(ControllerButton.Down));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static CliResult Invoke(params string[] args)
    {
        TextWriter previousOut = Console.Out;
        TextWriter previousError = Console.Error;
        using var output = new StringWriter();
        using var error = new StringWriter();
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

    private readonly record struct CliResult(int Code, string Output, string Error);
}
