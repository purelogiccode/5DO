using System;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Input;

/// <summary>
/// A raw platform gamepad source. Implementations translate native devices into
/// <see cref="GamepadState"/> samples and are polled once per emulated frame.
/// </summary>
internal interface IRawGamepadSource : IDisposable
{
    /// <summary>Gets the number of connected controllers.</summary>
    int Count { get; }

    /// <summary>Polls the platform for new input.</summary>
    void Poll();

    /// <summary>Reads a controller sample by compact index.</summary>
    /// <param name="index">Zero-based connected-controller index.</param>
    /// <returns>The current sample, or <see cref="GamepadState.Empty"/>.</returns>
    GamepadState Read(int index);

    /// <summary>Gets stable identity metadata for a connected controller.</summary>
    /// <param name="index">Zero-based connected-controller index.</param>
    /// <returns>The device identity, or a synthetic fallback when the backend has no details.</returns>
    GamepadDeviceInfo GetDeviceInfo(int index)
    {
        return new GamepadDeviceInfo(
            $"device:{index}",
            GamepadBackendKind.Unknown,
            $"Controller {index + 1}");
    }

    /// <summary>Gets a value indicating whether the source can drive controller rumble.</summary>
    bool SupportsRumble => false;

    /// <summary>Sets the low- and high-frequency rumble motors on a controller.</summary>
    /// <param name="index">Zero-based connected-controller index.</param>
    /// <param name="low">Low-frequency strength, 0-1.</param>
    /// <param name="high">High-frequency strength, 0-1.</param>
    void SetRumble(int index, float low, float high)
    {
    }
}
