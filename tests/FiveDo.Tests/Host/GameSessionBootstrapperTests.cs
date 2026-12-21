using System;
using System.IO;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Session;
using FiveDo.Machine;
using FiveDo.Video;

namespace FiveDo.Tests.Host;

public sealed class GameSessionBootstrapperTests
{
    [Fact]
    public void Create_FromSettings_AppliesPerGameTuningAndHostOptions()
    {
        var settings = new AppSettings
        {
            HighResolution = true,
            Deinterlace = DeinterlaceMode.Weave,
            CdAudioVolume = 0.5f,
            CdAudioMuted = true,
            CpuClockMultiplier = 1.5,
        };

        EmulationSession session = GameSessionBootstrapper.Create(settings, "ABC123");

        Assert.Equal(1.5, session.Tuning.ArmClock / (double)EmulatorConstants.ArmClock);
        Assert.True(session.Machine.Tuning.HighResolution);
        Assert.Equal(DeinterlaceMode.Weave, session.Machine.Deinterlace);
        Assert.Equal(0.5f, session.Machine.CdAudioVolume);
        Assert.True(session.Machine.CdAudioMuted);
        Assert.Equal(session.Machine.Tuning.FixMode, session.Tuning.FixMode);
        Assert.Equal("ABC123", session.GameId);
        Assert.Equal(1.5, session.EffectiveSettings.CpuClockMultiplier);
        Assert.True(GameSessionBootstrapper.MatchesTuning(session.Machine, settings, "ABC123"));
    }

    [Fact]
    public void Create_WithExistingOdeRoot_ConfiguresVirtualDiscAndSession()
    {
        using var temp = new TemporaryDirectory();
        var settings = new AppSettings { OdeRoot = temp.Path };

        EmulationSession session = GameSessionBootstrapper.Create(settings, gameId: null);

        Assert.Equal(Path.GetFullPath(temp.Path), session.OdeRoot);
        Assert.False(session.OdeRootConfigured);
        Assert.Equal(Path.GetFullPath(temp.Path), session.Machine.Cdrom.OdeRoot);
    }

    [Fact]
    public void Create_WithMissingOdeRoot_ReportsConfiguredButUnavailable()
    {
        var settings = new AppSettings
        {
            OdeRoot = Path.Combine(Path.GetTempPath(), "5do-missing-ode-" + Guid.NewGuid().ToString("N")),
        };

        EmulationSession session = GameSessionBootstrapper.Create(settings, gameId: null);

        Assert.Null(session.OdeRoot);
        Assert.True(session.OdeRootConfigured);
        Assert.Null(session.Machine.Cdrom.OdeRoot);
    }

    [Fact]
    public void CreateMachine_AppliesOptions()
    {
        var tuning = new EmulatorTuning { Region = VideoRegion.Ntsc };
        var options = new GameSessionOptions(
            Deinterlace: DeinterlaceMode.Blend,
            CdAudioVolume: 0.25f,
            CdAudioMuted: true);

        FiveDoMachine machine = GameSessionBootstrapper.CreateMachine(tuning, options);

        Assert.Equal(DeinterlaceMode.Blend, machine.Deinterlace);
        Assert.Equal(0.25f, machine.CdAudioVolume);
        Assert.True(machine.CdAudioMuted);
    }
    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "5do-arch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
