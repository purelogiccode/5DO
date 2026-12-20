using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Input;

/// <summary>
/// The platform gamepad backend used by the desktop shell. It owns the native source and
/// applies the current eight-player input profile.
/// </summary>
public sealed class PlatformGamepadBackend : IGamepadBackend, IDisposable
{
    private readonly IRawGamepadSource _source;
    private readonly Lock _gate = new();
    private readonly ControllerState[] _states = new ControllerState[PbusEncoder.MaxPorts];
    private readonly GamepadState[] _rawStates = new GamepadState[PbusEncoder.MaxControllers];
    private readonly GamepadDeviceInfo[] _deviceInfos = new GamepadDeviceInfo[PbusEncoder.MaxControllers];
    private InputProfile _profile;
    private int _count;
    private int _emulatedPortCount;
    private bool _menuChordHeld;
    private int _quickMenuToggle;
    private int _gamepadHotkeyHeld;
    private int _pendingGamepadHotkeyPresses;
    private int _pendingGamepadHotkeyReleases;
    private long _rumbleUntil;
    private float _rumbleStrength;
    private bool _rumbleActive;
    private bool _disposed;

    internal PlatformGamepadBackend(IRawGamepadSource source, InputProfile profile)
    {
        _source = source;
        _profile = profile;
    }

    /// <summary>Creates the backend for the current platform.</summary>
    /// <param name="profile">Initial input profile.</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns>The backend, or <see langword="null"/> when platform initialization failed.</returns>
    public static PlatformGamepadBackend? TryCreate(InputProfile profile, IAppLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Input);
        try
        {
            return new PlatformGamepadBackend(PlatformRawGamepadSource.Create(log), profile);
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException
            or InvalidOperationException
            or PlatformNotSupportedException)
        {
            log.Debug("No platform gamepad backend is available.", exception);
            return null;
        }
    }

    /// <inheritdoc />
    public int ControllerCount => Volatile.Read(ref _emulatedPortCount);

    /// <summary>Gets the number of connected physical controllers.</summary>
    public int ConnectedControllers
    {
        get
        {
            lock (_gate)
            {
                return _source.Count;
            }
        }
    }

    /// <summary>Gets the platform source name for diagnostics.</summary>
    public string SourceName => _source.GetType().Name;

    /// <summary>Gets a value indicating whether host rumble is available.</summary>
    public bool IsRumbleSupported => _source.SupportsRumble;

    /// <summary>Pulses the first controller's rumble motors for host feedback.</summary>
    /// <param name="strength">Motor strength, 0-1.</param>
    /// <param name="milliseconds">Pulse length in milliseconds.</param>
    public void PulseRumble(float strength, int milliseconds)
    {
        if (!_source.SupportsRumble || _disposed)
        {
            return;
        }

        Volatile.Write(ref _rumbleStrength, Math.Clamp(strength, 0f, 1f));
        Volatile.Write(
            ref _rumbleUntil,
            Environment.TickCount64 + Math.Max(1, milliseconds));
    }

    /// <summary>Replaces the profile used to map physical inputs.</summary>
    /// <param name="profile">New profile. The backend does not take ownership.</param>
    public void UpdateProfile(InputProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        Volatile.Write(ref _profile, profile);
    }

    /// <inheritdoc />
    public void Poll()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _source.Poll();
            UpdateRumble();

            // Select+Start is the desktop quick-menu chord. Track the edge here so the
            // UI thread only sees one toggle per press, and leave the individual buttons
            // in the normal mapping for the emulated pad.
            var menuChord = _source.Count > 0 && GamepadMenuChord.IsPressed(_source.Read(0));
            if (menuChord && !_menuChordHeld)
            {
                Interlocked.Exchange(ref _quickMenuToggle, 1);
            }

            _menuChordHeld = menuChord;

            InputProfile profile = Volatile.Read(ref _profile);
            var available = Math.Min(_source.Count, _rawStates.Length);
            Array.Clear(_states);
            var portCount = available;
            for (var index = 0; index < _rawStates.Length; index++)
            {
                if (index >= available)
                {
                    _rawStates[index] = GamepadState.Empty;
                    _deviceInfos[index] = default;
                    continue;
                }

                GamepadState raw = _source.Read(index);
                GamepadDeviceInfo info = _source.GetDeviceInfo(index);
                _rawStates[index] = raw;
                _deviceInfos[index] = info;
                GamepadDeviceRoute route = GamepadDeviceRouter.Resolve(profile, info, index);
                ControllerState mapped = GamepadDeviceRouter.Map(
                    profile,
                    route,
                    raw,
                    profile.GamepadDeadZone,
                    profile.GamepadTriggerThreshold,
                    profile.GamepadStickCurve);
                _states[route.PlayerIndex] = new ControllerState(
                    _states[route.PlayerIndex].Buttons | mapped.Buttons);
                portCount = Math.Max(portCount, route.PlayerIndex + 1);
            }

            _count = available;
            Volatile.Write(ref _emulatedPortCount, Math.Clamp(portCount, 0, PbusEncoder.MaxPorts));

            // Resolve opt-in console hotkeys from the first controller and publish only the
            // button edges. The UI thread drains them from OnCoreStatus.
            int hotkeyMask = available > 0
                ? GamepadHotkeyRouter.ResolveMask(
                    profile,
                    _rawStates[0],
                    profile.GamepadDeadZone,
                    profile.GamepadTriggerThreshold,
                    profile.GamepadStickCurve)
                : 0;
            int pressed = hotkeyMask & ~_gamepadHotkeyHeld;
            int released = _gamepadHotkeyHeld & ~hotkeyMask;
            if (pressed != 0)
            {
                Interlocked.Or(ref _pendingGamepadHotkeyPresses, pressed);
            }

            if (released != 0)
            {
                Interlocked.Or(ref _pendingGamepadHotkeyReleases, released);
            }

            _gamepadHotkeyHeld = hotkeyMask;
        }
    }

    /// <summary>
    /// Takes a pending Select+Start quick-menu toggle.
    /// </summary>
    /// <returns><see langword="true"/> once for each press of the chord.</returns>
    public bool ConsumeQuickMenuToggle()
    {
        return Interlocked.Exchange(ref _quickMenuToggle, 0) != 0;
    }

    /// <summary>Takes the gamepad hotkeys that were pressed since the last call.</summary>
    /// <returns>A bit mask where bit <c>(int)action</c> is set for each pressed action.</returns>
    public int ConsumeGamepadHotkeyPresses()
    {
        return Interlocked.Exchange(ref _pendingGamepadHotkeyPresses, 0);
    }

    /// <summary>Takes the gamepad hotkeys that were released since the last call.</summary>
    /// <returns>A bit mask where bit <c>(int)action</c> is set for each released action.</returns>
    public int ConsumeGamepadHotkeyReleases()
    {
        return Interlocked.Exchange(ref _pendingGamepadHotkeyReleases, 0);
    }

    /// <summary>Clears pending and held gamepad hotkey edges across a session boundary.</summary>
    public void ResetHotkeyState()
    {
        lock (_gate)
        {
            _gamepadHotkeyHeld = 0;
        }

        Interlocked.Exchange(ref _pendingGamepadHotkeyPresses, 0);
        Interlocked.Exchange(ref _pendingGamepadHotkeyReleases, 0);
    }

    /// <inheritdoc />
    public ControllerState GetState(int player)
    {
        lock (_gate)
        {
            return player >= 0 && player < _states.Length ? _states[player] : ControllerState.Empty;
        }
    }

    /// <summary>
    /// Gets the raw platform sample from the last <see cref="Poll"/> for a controller.
    /// </summary>
    /// <remarks>
    /// Intended for UI previews that apply their own (possibly unsaved) bindings.
    /// </remarks>
    /// <param name="player">Zero-based controller index.</param>
    /// <returns>The last raw sample, or <see cref="GamepadState.Empty"/>.</returns>
    public GamepadState GetRawState(int player)
    {
        lock (_gate)
        {
            return player >= 0 && player < _rawStates.Length ? _rawStates[player] : GamepadState.Empty;
        }
    }

    /// <summary>Gets stable identity metadata for a connected controller by compact index.</summary>
    /// <param name="index">Zero-based connected-controller index.</param>
    /// <returns>The last polled identity, or a default value when disconnected.</returns>
    public GamepadDeviceInfo GetDeviceInfo(int index)
    {
        lock (_gate)
        {
            return index >= 0 && index < _count && index < _deviceInfos.Length
                ? _deviceInfos[index]
                : default;
        }
    }

    /// <summary>Gets the one-based 3DO player port assigned to a connected controller index.</summary>
    /// <param name="compactIndex">Zero-based connected-controller index.</param>
    /// <returns>The assigned one-based player port, or 0 when the index is disconnected.</returns>
    public int GetAssignedPlayer(int compactIndex)
    {
        lock (_gate)
        {
            if (compactIndex < 0 || compactIndex >= _count || compactIndex >= _deviceInfos.Length)
            {
                return 0;
            }

            InputProfile profile = Volatile.Read(ref _profile);
            GamepadDeviceRoute route = GamepadDeviceRouter.Resolve(profile, _deviceInfos[compactIndex], compactIndex);
            return route.PlayerIndex + 1;
        }
    }

    /// <summary>Gets a best-effort snapshot of connected devices and their latest raw samples.</summary>
    /// <returns>One entry per connected controller in compact index order.</returns>
    public IReadOnlyList<GamepadDeviceSnapshot> GetDevices()
    {
        lock (_gate)
        {
            var count = Math.Min(_count, _deviceInfos.Length);
            var devices = new List<GamepadDeviceSnapshot>(count);
            for (var index = 0; index < count; index++)
            {
                devices.Add(new GamepadDeviceSnapshot(_deviceInfos[index], _rawStates[index]));
            }

            return devices;
        }
    }

    private void UpdateRumble()
    {
        bool active = Environment.TickCount64 < Volatile.Read(ref _rumbleUntil);
        if (active)
        {
            float strength = Volatile.Read(ref _rumbleStrength);
            _source.SetRumble(0, strength, strength);
            _rumbleActive = true;
        }
        else if (_rumbleActive)
        {
            _source.SetRumble(0, 0f, 0f);
            _rumbleActive = false;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_source.SupportsRumble)
            {
                _source.SetRumble(0, 0f, 0f);
            }

            _source.Dispose();
        }
    }
}

/// <summary>Selects the native gamepad source for the current operating system.</summary>
internal static class PlatformRawGamepadSource
{
    internal static IRawGamepadSource Create(IAppLogger? logger = null)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsGamepadSource.TryCreate(logger) ?? (IRawGamepadSource)NullRawGamepadSource.Instance;
        }

        if (OperatingSystem.IsLinux())
        {
            return EvdevGamepadSource.TryCreate(logger) ?? (IRawGamepadSource)NullRawGamepadSource.Instance;
        }

        if (OperatingSystem.IsMacOS())
        {
            return MacOsGamepadSource.TryCreate(logger) ?? (IRawGamepadSource)NullRawGamepadSource.Instance;
        }

        return NullRawGamepadSource.Instance;
    }
}

/// <summary>
/// Combines legacy DirectInput/HID pads with XInput slots on Windows.
/// </summary>
/// <remarks>
/// DirectInput devices are listed first so a DirectInput-only pad works without any
/// configuration; XInput remains the fallback for Xbox-compatible controllers. XInput
/// devices are filtered out of the DirectInput list so a pad is never exposed twice.
/// </remarks>
internal sealed class WindowsGamepadSource : IRawGamepadSource
{
    private readonly DirectInputGamepadSource? _directInput;
    private readonly XInputGamepadSource? _xinput;
    private int _count;

    private WindowsGamepadSource(DirectInputGamepadSource? directInput, XInputGamepadSource? xinput)
    {
        _directInput = directInput;
        _xinput = xinput;
    }

    /// <inheritdoc />
    public int Count => _count;

    /// <summary>Creates the Windows source.</summary>
    /// <returns>The source, or <see langword="null"/> when neither backend is available.</returns>
    internal static WindowsGamepadSource? TryCreate(IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Input);
        DirectInputGamepadSource? directInput = DirectInputGamepadSource.TryCreate(log);
        XInputGamepadSource? xinput = XInputGamepadSource.TryCreate();
        if (directInput is null && xinput is null)
        {
            return null;
        }

        log.Information(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Windows gamepad backend ready (DirectInput {directInput?.DeviceCount ?? 0} device(s), XInput fallback active)."));
        return new WindowsGamepadSource(directInput, xinput);
    }

    /// <inheritdoc />
    public void Poll()
    {
        _directInput?.Poll();
        _xinput?.Poll();
        _count = (_directInput?.Count ?? 0) + (_xinput?.Count ?? 0);
    }

    /// <inheritdoc />
    public GamepadState Read(int index)
    {
        int directInputCount = _directInput?.Count ?? 0;
        if (index >= 0 && index < directInputCount)
        {
            return _directInput!.Read(index);
        }

        return _xinput?.Read(index - directInputCount) ?? GamepadState.Empty;
    }

    /// <inheritdoc />
    public GamepadDeviceInfo GetDeviceInfo(int index)
    {
        int directInputCount = _directInput?.Count ?? 0;
        if (index >= 0 && index < directInputCount)
        {
            return _directInput!.GetDeviceInfo(index);
        }

        return _xinput?.GetDeviceInfo(index - directInputCount) ?? default;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _directInput?.Dispose();
        _xinput?.Dispose();
    }
}

/// <summary>A source with no connected devices.</summary>
internal sealed class NullRawGamepadSource : IRawGamepadSource
{
    internal static NullRawGamepadSource Instance { get; } = new();

    public int Count => 0;

    public void Poll()
    {
    }

    public GamepadState Read(int index)
    {
        return GamepadState.Empty;
    }

    public GamepadDeviceInfo GetDeviceInfo(int index)
    {
        return new GamepadDeviceInfo(string.Empty, GamepadBackendKind.Unknown, string.Empty);
    }

    public void Dispose()
    {
    }
}
