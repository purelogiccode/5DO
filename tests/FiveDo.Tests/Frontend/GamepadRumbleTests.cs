using System.Threading;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Input;

namespace FiveDo.Tests.Frontend;

/// <summary>Covers opt-in host rumble on the platform gamepad backend.</summary>
public sealed class GamepadRumbleTests
{
    [Fact]
    public void PulseRumble_DrivesAndStopsTheFirstController()
    {
        var source = new RecordingRumbleSource { SupportsRumbleValue = true };
        using var backend = new PlatformGamepadBackend(source, InputProfile.CreateDefault());

        backend.PulseRumble(0.5f, 200);
        backend.Poll();

        Assert.True(source.LastLow > 0f);
        Assert.True(source.LastHigh > 0f);

        backend.PulseRumble(0.5f, 1);
        Thread.Sleep(10);
        backend.Poll();

        Assert.Equal(0f, source.LastLow);
        Assert.Equal(0f, source.LastHigh);
    }

    [Fact]
    public void PulseRumble_IsIgnoredWithoutASupportedSource()
    {
        var source = new RecordingRumbleSource { SupportsRumbleValue = false };
        using var backend = new PlatformGamepadBackend(source, InputProfile.CreateDefault());

        backend.PulseRumble(1f, 200);
        backend.Poll();

        Assert.Equal(0, source.SetCalls);
        Assert.False(backend.IsRumbleSupported);
    }

    private sealed class RecordingRumbleSource : IRawGamepadSource
    {
        public bool SupportsRumbleValue { get; init; }

        public int SetCalls { get; private set; }

        public float LastLow { get; private set; }

        public float LastHigh { get; private set; }

        public int Count => 1;

        public bool SupportsRumble => SupportsRumbleValue;

        public void Poll()
        {
        }

        public GamepadState Read(int index) => GamepadState.Empty;

        public void SetRumble(int index, float low, float high)
        {
            SetCalls++;
            LastLow = low;
            LastHigh = high;
        }

        public void Dispose()
        {
        }
    }
}
