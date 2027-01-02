using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using FiveDo.Core;
using FiveDo.Diagnostics.Logging;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Input;

/// <summary>
/// Translates a DirectInput joystick state into the vendor-neutral gamepad sample.
/// </summary>
/// <remarks>
/// The translation is separated from the COM enumeration so it can be tested without a
/// physical device. Axes use the DirectInput logical range of -10000 to 10000; POV values
/// are hundredths of a degree with <c>-1</c> (0xFFFFFFFF) meaning centered.
/// </remarks>
internal static class DirectInputStateTranslator
{
    internal const int AxisCount = 8;
    internal const int PovCount = 4;
    internal const int ButtonCount = 128;

    /// <summary>Translates one raw DirectInput sample.</summary>
    /// <param name="axes">X, Y, Z, Rx, Ry, Rz, slider 0, and slider 1.</param>
    /// <param name="pov">Four POV hat values.</param>
    /// <param name="buttons">128 DirectInput button bytes.</param>
    /// <param name="leftTrigger">Calibrated left trigger value in the range 0-1.</param>
    /// <param name="rightTrigger">Calibrated right trigger value in the range 0-1.</param>
    /// <param name="layout">Button order reported by the device.</param>
    /// <returns>The translated sample.</returns>
    internal static GamepadState Translate(
        ReadOnlySpan<int> axes,
        ReadOnlySpan<uint> pov,
        ReadOnlySpan<byte> buttons,
        float leftTrigger,
        float rightTrigger,
        DirectInputLayout layout = DirectInputLayout.Classic)
    {
        GamepadButtons result = layout == DirectInputLayout.PlayStation
            ? MapPlayStationButtons(buttons)
            : MapClassicButtons(buttons);

        leftTrigger = Math.Clamp(leftTrigger, 0f, 1f);
        rightTrigger = Math.Clamp(rightTrigger, 0f, 1f);

        if (pov.Length > 0)
        {
            ApplyPov(pov[0], ref result);
        }

        return new GamepadState(
            result,
            NormalizeAxis(GetAxis(axes, 0)),
            NormalizeAxis(-GetAxis(axes, 1)),
            NormalizeAxis(GetAxis(axes, 3)),
            NormalizeAxis(-GetAxis(axes, 4)),
            leftTrigger,
            rightTrigger);
    }

    private static GamepadButtons MapClassicButtons(ReadOnlySpan<byte> buttons)
    {
        GamepadButtons result = GamepadButtons.None;
        if (IsPressed(buttons, 0))
        {
            result |= GamepadButtons.South;
        }

        if (IsPressed(buttons, 1))
        {
            result |= GamepadButtons.East;
        }

        if (IsPressed(buttons, 2))
        {
            result |= GamepadButtons.West;
        }

        if (IsPressed(buttons, 3))
        {
            result |= GamepadButtons.North;
        }

        if (IsPressed(buttons, 4))
        {
            result |= GamepadButtons.LeftShoulder;
        }

        if (IsPressed(buttons, 5))
        {
            result |= GamepadButtons.RightShoulder;
        }

        if (IsPressed(buttons, 6))
        {
            result |= GamepadButtons.Select;
        }

        if (IsPressed(buttons, 7))
        {
            result |= GamepadButtons.Start;
        }

        if (IsPressed(buttons, 8))
        {
            result |= GamepadButtons.LeftStick;
        }

        if (IsPressed(buttons, 9))
        {
            result |= GamepadButtons.RightStick;
        }

        return result;
    }

    private static GamepadButtons MapPlayStationButtons(ReadOnlySpan<byte> buttons)
    {
        GamepadButtons result = GamepadButtons.None;
        if (IsPressed(buttons, 0))
        {
            result |= GamepadButtons.West; // Square
        }

        if (IsPressed(buttons, 1))
        {
            result |= GamepadButtons.South; // Cross
        }

        if (IsPressed(buttons, 2))
        {
            result |= GamepadButtons.East; // Circle
        }

        if (IsPressed(buttons, 3))
        {
            result |= GamepadButtons.North; // Triangle
        }

        if (IsPressed(buttons, 4))
        {
            result |= GamepadButtons.LeftShoulder;
        }

        if (IsPressed(buttons, 5))
        {
            result |= GamepadButtons.RightShoulder;
        }

        // Buttons 6 and 7 are the digital L2/R2 contacts; mirror them so a trigger still
        // reports when the analog axis is unavailable.
        if (IsPressed(buttons, 6))
        {
            result |= GamepadButtons.LeftTrigger;
        }

        if (IsPressed(buttons, 7))
        {
            result |= GamepadButtons.RightTrigger;
        }

        if (IsPressed(buttons, 8))
        {
            result |= GamepadButtons.Select; // Create
        }

        if (IsPressed(buttons, 9))
        {
            result |= GamepadButtons.Start; // Options
        }

        if (IsPressed(buttons, 10))
        {
            result |= GamepadButtons.LeftStick; // L3
        }

        if (IsPressed(buttons, 11))
        {
            result |= GamepadButtons.RightStick; // R3
        }

        return result;
    }

    /// <summary>Normalizes a DirectInput axis value to -1 through +1.</summary>
    /// <param name="value">Raw axis value.</param>
    /// <returns>The normalized axis.</returns>
    internal static float NormalizeAxis(int value)
    {
        return Math.Clamp(value / 10000f, -1f, 1f);
    }

    /// <summary>Normalizes a trigger axis from its rest position toward its travel limit.</summary>
    /// <param name="value">Raw axis value.</param>
    /// <param name="rest">Calibrated rest value.</param>
    /// <param name="limit">Full-travel value.</param>
    /// <returns>The normalized trigger value in the range 0-1.</returns>
    internal static float NormalizeTrigger(int value, int rest, int limit)
    {
        int span = limit - rest;
        return span == 0 ? 0f : Math.Clamp((value - rest) / (float)span, 0f, 1f);
    }

    /// <summary>Maps a POV hat angle to the four D-pad directions.</summary>
    /// <param name="value">POV value in hundredths of a degree, or <c>0xFFFFFFFF</c>.</param>
    /// <param name="buttons">Buttons to update.</param>
    internal static void ApplyPov(uint value, ref GamepadButtons buttons)
    {
        if (value is 0xFFFFFFFFu or > 35999u)
        {
            return;
        }

        var angle = (int)value;
        if (angle <= 4500 || angle >= 31500)
        {
            buttons |= GamepadButtons.DpadUp;
        }

        if (angle is >= 4500 and <= 13500)
        {
            buttons |= GamepadButtons.DpadRight;
        }

        if (angle is >= 13500 and <= 22500)
        {
            buttons |= GamepadButtons.DpadDown;
        }

        if (angle is >= 22500 and <= 31500)
        {
            buttons |= GamepadButtons.DpadLeft;
        }
    }

    private static bool IsPressed(ReadOnlySpan<byte> buttons, int index)
    {
        return index < buttons.Length && buttons[index] != 0;
    }

    private static int GetAxis(ReadOnlySpan<int> axes, int index)
    {
        return index < axes.Length ? axes[index] : 0;
    }
}

/// <summary>
/// Owns the managed DirectInput joystick data format.
/// </summary>
/// <remarks>
/// DirectInput 8 exports <c>DirectInput8Create</c> from dinput8.dll but not the
/// <c>c_dfDIJoystick2</c> data symbol; that symbol comes from the static import library.
/// The format is rebuilt here with the same DIDATAFORMAT/DIJOYSTATE2 layout the reader
/// below uses: eight axes, four POV hats, and 128 buttons.
/// </remarks>
internal sealed class DirectInputDataFormat : IDisposable
{
    internal const int AxisCount = 8;
    internal const int PovCount = 4;
    internal const int ButtonCount = 128;
    internal const int ObjectCount = AxisCount + PovCount + ButtonCount;
    internal const int DataSize = 272;
    internal const int AxisOffset = 0;
    internal const int PovOffset = 32;
    internal const int ButtonOffset = 48;

    private const uint AbsAxisFlag = 0x00000001;
    private const uint AxisType = 0x00000003;
    private const uint ButtonType = 0x0000000C;
    private const uint PovType = 0x00000010;
    private const uint AnyInstance = 0x00FFFF00;
    private const uint OptionalFlag = 0x80000000;
    private const uint AspectPosition = 0x00000100;

    private static readonly Guid[] GuidTable =
    [
        new("A36D02E0-C9F3-11CF-BFC7-444553540000"), // X
        new("A36D02E1-C9F3-11CF-BFC7-444553540000"), // Y
        new("A36D02E2-C9F3-11CF-BFC7-444553540000"), // Z
        new("A36D02F4-C9F3-11CF-BFC7-444553540000"), // Rx
        new("A36D02F5-C9F3-11CF-BFC7-444553540000"), // Ry
        new("A36D02E3-C9F3-11CF-BFC7-444553540000"), // Rz
        new("A36D02E4-C9F3-11CF-BFC7-444553540000"), // Slider
        new("A36D02F2-C9F3-11CF-BFC7-444553540000"), // POV
    ];

    private IntPtr _header;
    private IntPtr _objects;
    private IntPtr _guids;
    private bool _disposed;

    private DirectInputDataFormat()
    {
    }

    /// <summary>Gets the native DIDATAFORMAT pointer passed to SetDataFormat.</summary>
    internal IntPtr Pointer => _header;

    /// <summary>Creates the data format.</summary>
    /// <returns>The owning format instance.</returns>
    internal static DirectInputDataFormat Create()
    {
        var format = new DirectInputDataFormat();
        int guidSize = Marshal.SizeOf<Guid>();
        format._guids = Marshal.AllocHGlobal(guidSize * GuidTable.Length);
        for (var index = 0; index < GuidTable.Length; index++)
        {
            Marshal.StructureToPtr(GuidTable[index], IntPtr.Add(format._guids, index * guidSize), false);
        }

        int objectSize = Marshal.SizeOf<DidObjectDataFormat>();
        format._objects = Marshal.AllocHGlobal(objectSize * ObjectCount);
        var slot = 0;
        for (var axis = 0; axis < AxisCount; axis++)
        {
            int guidIndex = axis >= 6 ? 6 : axis;
            format.WriteObject(slot++, guidIndex, (uint)(axis * sizeof(int)), AxisType, AspectPosition);
        }

        for (var pov = 0; pov < PovCount; pov++)
        {
            format.WriteObject(slot++, 7, (uint)(PovOffset + (pov * sizeof(int))), PovType);
        }

        for (var button = 0; button < ButtonCount; button++)
        {
            format.WriteObject(slot++, -1, (uint)(ButtonOffset + button), ButtonType);
        }

        var header = new DidDataFormat
        {
            Size = (uint)Marshal.SizeOf<DidDataFormat>(),
            ObjectSize = (uint)objectSize,
            Flags = AbsAxisFlag,
            DataSize = DataSize,
            ObjectCount = ObjectCount,
            Objects = format._objects,
        };
        format._header = Marshal.AllocHGlobal(Marshal.SizeOf<DidDataFormat>());
        Marshal.StructureToPtr(header, format._header, false);
        return format;
    }

    /// <summary>Reads the native header for diagnostics and tests.</summary>
    /// <returns>The DIDATAFORMAT header.</returns>
    internal DidDataFormat ReadHeader()
    {
        return Marshal.PtrToStructure<DidDataFormat>(_header);
    }

    /// <summary>Reads one native object entry for diagnostics and tests.</summary>
    /// <param name="index">Object index.</param>
    /// <returns>The DIOBJECTDATAFORMAT entry.</returns>
    internal DidObjectDataFormat ReadObject(int index)
    {
        return Marshal.PtrToStructure<DidObjectDataFormat>(
            IntPtr.Add(_objects, index * Marshal.SizeOf<DidObjectDataFormat>()));
    }

    /// <summary>Reads one GUID from the format table for diagnostics and tests.</summary>
    /// <param name="index">GUID index.</param>
    /// <returns>The GUID.</returns>
    internal Guid ReadGuid(int index)
    {
        return Marshal.PtrToStructure<Guid>(IntPtr.Add(_guids, index * Marshal.SizeOf<Guid>()));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (IntPtr pointer in new[] { _header, _objects, _guids })
        {
            if (pointer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(pointer);
            }
        }

        _header = IntPtr.Zero;
        _objects = IntPtr.Zero;
        _guids = IntPtr.Zero;
    }

    private void WriteObject(int index, int guidIndex, uint offset, uint type, uint flags = 0)
    {
        var entry = new DidObjectDataFormat
        {
            Guid = guidIndex < 0
                ? IntPtr.Zero
                : IntPtr.Add(_guids, guidIndex * Marshal.SizeOf<Guid>()),
            Offset = offset,
            Type = type | AnyInstance | OptionalFlag,
            Flags = flags,
        };
        Marshal.StructureToPtr(
            entry,
            IntPtr.Add(_objects, index * Marshal.SizeOf<DidObjectDataFormat>()),
            false);
    }
}

/// <summary>The native DIDATAFORMAT header.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DidDataFormat
{
    internal uint Size;
    internal uint ObjectSize;
    internal uint Flags;
    internal uint DataSize;
    internal uint ObjectCount;
    internal IntPtr Objects;
}

/// <summary>The native DIOBJECTDATAFORMAT entry.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DidObjectDataFormat
{
    internal IntPtr Guid;
    internal uint Offset;
    internal uint Type;
    internal uint Flags;
}

/// <summary>The native DIPROPRANGE request used to set the axis logical range.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DidPropertyRange
{
    internal uint Size;
    internal uint HeaderSize;
    internal uint Object;
    internal uint How;
    internal int Minimum;
    internal int Maximum;
}

/// <summary>The DirectInput axis and button order used by the connected pad.</summary>
internal enum DirectInputLayout
{
    /// <summary>X/Y sticks, Rx/Ry right stick, Z/Rz triggers (classic joystick).</summary>
    Classic,

    /// <summary>X/Y sticks, Z/Rz right stick, Rx/Ry triggers (PlayStation HID).</summary>
    PlayStation,
}

/// <summary>Maps the raw DirectInput axis order to the classic X/Y/Rx/Ry/Z/Rz layout.</summary>
internal static class DirectInputAxisMapping
{
    private const int LayoutMargin = 4000;

    /// <summary>Detects the axis order from the rest positions of the stick and trigger pairs.</summary>
    /// <param name="axes">Raw axes in DirectInput order.</param>
    /// <returns>The detected layout, or <see langword="null"/> when both pairs are deflected.</returns>
    internal static DirectInputLayout? TryDetect(ReadOnlySpan<int> axes)
    {
        int zPair = Math.Abs(axes[2]) + Math.Abs(axes[5]);
        int rPair = Math.Abs(axes[3]) + Math.Abs(axes[4]);
        if (zPair + LayoutMargin < rPair)
        {
            return DirectInputLayout.PlayStation;
        }

        return rPair + LayoutMargin < zPair ? DirectInputLayout.Classic : null;
    }

    /// <summary>Detects the axis order, falling back to the classic layout when ambiguous.</summary>
    /// <param name="axes">Raw axes in DirectInput order.</param>
    /// <returns>The detected layout.</returns>
    internal static DirectInputLayout Detect(ReadOnlySpan<int> axes)
    {
        return TryDetect(axes) ?? DirectInputLayout.Classic;
    }

    /// <summary>Copies the raw axes into the classic order used by the translator.</summary>
    /// <param name="axes">Raw axes in DirectInput order.</param>
    /// <param name="layout">Detected axis layout.</param>
    /// <param name="destination">Destination with room for eight axes.</param>
    internal static void Normalize(
        ReadOnlySpan<int> axes,
        DirectInputLayout layout,
        Span<int> destination)
    {
        axes.CopyTo(destination);
        if (layout == DirectInputLayout.PlayStation)
        {
            destination[2] = axes[3];
            destination[3] = axes[2];
            destination[4] = axes[5];
            destination[5] = axes[4];
        }
    }
}

/// <summary>A Windows gamepad source that combines legacy DirectInput/HID devices with XInput.
/// </summary>
/// <remarks>
/// DirectInput 8 enumerates legacy HID pads (including axes, POV hats, and triggers) that
/// the XInput API cannot see. XInput slots are appended as the fallback for Xbox-compatible
/// controllers. The source re-enumerates every ten seconds so hot-plugging works; devices
/// missing from the new list are released.
/// </remarks>
internal sealed class DirectInputGamepadSource : IRawGamepadSource
{
    private const uint DirectInputVersion = 0x0800;
    private const uint Di8DevClassGameControl = 0x0004;
    private const uint DiEDflAttachedOnly = 0x0001;
    private const uint DisclNonExclusive = 0x00000002;
    private const uint DisclBackground = 0x00000008;
    private const int DipropRange = 4;
    private const uint DipHowByOffset = 1;
    private const int ReenumerationMilliseconds = 10_000;
    private const int DiInputLost = unchecked((int)0x8007001E);
    private const int DiNotAcquired = unchecked((int)0x8007000C);

    private static readonly Guid DirectInput8W = new("BF798031-483A-4DA2-AA99-5D64ED369700");

    private readonly IAppLogger _logger;
    private readonly IntPtr _library;
    private readonly IntPtr _directInput;
    private readonly DirectInputDataFormat _dataFormat;
    private readonly IntPtr _window;
    private readonly Dictionary<Guid, Device> _devices = [];
    private readonly List<GamepadState> _samples = [];
    private readonly List<GamepadDeviceInfo> _sampleInfos = [];
    private readonly long _reenumerationTicks = Stopwatch.Frequency * ReenumerationMilliseconds / 1000;
    private readonly Lock _enumerationGate = new();
    private readonly Lock _directInputGate = new();
    private List<(Guid Id, string InstanceName, string ProductName)>? _pendingDiscovery;
    private Thread? _enumerationThread;
    private bool _enumerationRunning;
    private bool _disposed;
    private long _lastEnumeration;
    private int _count;

    private DirectInputGamepadSource(
        IntPtr library,
        IntPtr directInput,
        DirectInputDataFormat dataFormat,
        IAppLogger logger)
    {
        _logger = logger;
        _library = library;
        _directInput = directInput;
        _dataFormat = dataFormat;
        _window = NativeMethods.GetDesktopWindow();
        Enumerate();
    }

    /// <inheritdoc />
    public int Count => _count;

    /// <summary>Gets the number of currently enumerated DirectInput devices.</summary>
    internal int DeviceCount => _devices.Count;

    /// <summary>Loads DirectInput 8 and creates the source.</summary>
    /// <returns>The source, or <see langword="null"/> when DirectInput is unavailable.</returns>
    internal static DirectInputGamepadSource? TryCreate(IAppLogger? logger = null)
    {
        IAppLogger log = logger ?? SerilogAppLogger.Create(LogCategory.Input);
        if (!OperatingSystem.IsWindows()
            || !NativeLibrary.TryLoad("dinput8.dll", out var library))
        {
            return null;
        }

        if (!NativeLibrary.TryGetExport(library, "DirectInput8Create", out var createAddress))
        {
            NativeLibrary.Free(library);
            return null;
        }

        DirectInputDataFormat? dataFormat = null;
        IntPtr directInput = IntPtr.Zero;
        try
        {
            dataFormat = DirectInputDataFormat.Create();
            var create = Marshal.GetDelegateForFunctionPointer<NativeMethods.CreateDelegate>(createAddress);
            IntPtr module = NativeMethods.GetModuleHandleW(null);
            Guid interfaceId = DirectInput8W;
            int result = create(
                module,
                DirectInputVersion,
                ref interfaceId,
                out directInput,
                IntPtr.Zero);
            if (result < 0 || directInput == IntPtr.Zero)
            {
                NativeLibrary.Free(library);
                dataFormat.Dispose();
                return null;
            }

            return new DirectInputGamepadSource(library, directInput, dataFormat, log);
        }
        catch (Exception exception) when (exception is DllNotFoundException
            or EntryPointNotFoundException
            or InvalidOperationException
            or ArgumentException)
        {
            log.Debug("DirectInput gamepad initialization failed.", exception);
            if (directInput != IntPtr.Zero)
            {
                Release(directInput);
            }

            dataFormat?.Dispose();
            NativeLibrary.Free(library);
            return null;
        }
    }

    /// <inheritdoc />
    public void Poll()
    {
        if (_disposed)
        {
            return;
        }

        List<(Guid Id, string InstanceName, string ProductName)>? discovered = null;
        lock (_enumerationGate)
        {
            if (_pendingDiscovery is not null)
            {
                discovered = _pendingDiscovery;
                _pendingDiscovery = null;
            }
        }

        if (discovered is not null)
        {
            ApplyDiscovery(discovered);
        }

        _samples.Clear();
        _sampleInfos.Clear();
        var now = Stopwatch.GetTimestamp();
        if (now - _lastEnumeration >= _reenumerationTicks)
        {
            // IDirectInput8::EnumDevices can take tens of milliseconds on some
            // systems (notably with no pads attached). Run it on a worker so the
            // emulation thread never stalls a presentation frame; the result is
            // applied on the next poll.
            _lastEnumeration = now;
            StartDiscovery();
        }

        var stale = new List<Guid>();
        foreach ((Guid id, Device device) in _devices)
        {
            if (!PollDevice(device))
            {
                stale.Add(id);
                continue;
            }

            _samples.Add(ReadDevice(device));
            _sampleInfos.Add(device.Info);
        }

        foreach (Guid id in stale)
        {
            _devices[id].Dispose();
            _devices.Remove(id);
        }

        _count = _samples.Count;
    }

    private void StartDiscovery()
    {
        lock (_enumerationGate)
        {
            if (_enumerationRunning || _disposed)
            {
                return;
            }

            _enumerationRunning = true;
            var thread = new Thread(DiscoverOnWorker)
            {
                IsBackground = true,
                Name = "5DO DirectInput enumeration",
            };
            try
            {
                thread.Start();

                // Only store a started thread: Dispose joins this reference, and Join
                // throws ThreadStateException for a thread whose Start never ran.
                _enumerationThread = thread;
            }
            catch (Exception exception)
            {
                _enumerationRunning = false;
                if (exception is OutOfMemoryException)
                {
                    throw;
                }

                _logger.Debug("DirectInput background enumeration could not start.", exception);
            }
        }
    }

    private void DiscoverOnWorker()
    {
        try
        {
            List<(Guid Id, string InstanceName, string ProductName)>? discovered = DiscoverDevices();
            lock (_enumerationGate)
            {
                if (!_disposed)
                {
                    _pendingDiscovery = discovered;
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _logger.Debug("DirectInput background enumeration failed.", exception);
        }
        finally
        {
            lock (_enumerationGate)
            {
                _enumerationRunning = false;
            }
        }
    }

    /// <inheritdoc />
    public GamepadState Read(int index)
    {
        return index >= 0 && index < _samples.Count ? _samples[index] : GamepadState.Empty;
    }

    /// <inheritdoc />
    public GamepadDeviceInfo GetDeviceInfo(int index)
    {
        return index >= 0 && index < _sampleInfos.Count ? _sampleInfos[index] : default;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Thread? worker;
        lock (_enumerationGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _pendingDiscovery = null;
            worker = _enumerationThread;
        }

        // Do not release DirectInput while the worker is still using it.
        var workerStopped = TryJoinWorker(worker);
        if (!workerStopped)
        {
            _logger.WithoutBugReport().Warning(
                "The DirectInput enumeration worker did not stop within the shutdown timeout; keeping its native state alive.");
        }

        foreach (Device device in _devices.Values)
        {
            device.Dispose();
        }

        _devices.Clear();
        _samples.Clear();
        _sampleInfos.Clear();
        _count = 0;
        if (workerStopped)
        {
            Release(_directInput);
            if (_library != IntPtr.Zero)
            {
                NativeLibrary.Free(_library);
            }

            _dataFormat.Dispose();
        }
    }

    /// <summary>Waits briefly for the enumeration worker without failing on an unstarted thread.</summary>
    /// <param name="worker">The worker thread, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the worker is not running.</returns>
    internal static bool TryJoinWorker(Thread? worker)
    {
        if (worker is null)
        {
            return true;
        }

        if (worker == Thread.CurrentThread)
        {
            return false;
        }

        try
        {
            return worker.Join(TimeSpan.FromSeconds(2));
        }
        catch (ThreadStateException)
        {
            // A worker whose Start failed was never scheduled, so there is nothing to wait for.
            return true;
        }
    }

    private void Enumerate()
    {
        _lastEnumeration = Stopwatch.GetTimestamp();
        List<(Guid Id, string InstanceName, string ProductName)>? discovered = DiscoverDevices();
        if (discovered is not null)
        {
            ApplyDiscovery(discovered);
        }
    }

    private List<(Guid Id, string InstanceName, string ProductName)>? DiscoverDevices()
    {
        var found = new List<(Guid Id, string InstanceName, string ProductName)>();
        NativeMethods.EnumCallbackDelegate callback = (instance, _) =>
        {
            DidDeviceInstance device = Marshal.PtrToStructure<DidDeviceInstance>(instance);
            bool filtered = IsXInputDevice(device.ProductName) || IsXInputDevice(device.InstanceName);
            _logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"DirectInput device {device.InstanceName} ({device.ProductName}) filtered={filtered}."));
            if (!filtered)
            {
                found.Add((device.Instance, device.InstanceName ?? string.Empty, device.ProductName ?? string.Empty));
            }

            return 1;
        };

        int result;
        lock (_directInputGate)
        {
            result = GetDelegate<NativeMethods.EnumDevicesDelegate>(_directInput, 4)(
                _directInput,
                Di8DevClassGameControl,
                Marshal.GetFunctionPointerForDelegate(callback),
                IntPtr.Zero,
                DiEDflAttachedOnly);
        }

        // The native enumerator calls through a function pointer that the GC cannot
        // see. Keep the delegate rooted until EnumDevices returns.
        GC.KeepAlive(callback);
        _logger.Debug(
            string.Create(
                CultureInfo.InvariantCulture,
                $"DirectInput enumeration returned 0x{result:X8} with {found.Count} device(s)."));
        return result < 0 ? null : found;
    }

    private void ApplyDiscovery(List<(Guid Id, string InstanceName, string ProductName)> found)
    {
        foreach ((Guid id, string instanceName, string productName) in found)
        {
            if (!_devices.ContainsKey(id)
                && TryCreateDevice(id, BuildDeviceInfo(id, instanceName, productName), out Device? device)
                && device is not null)
            {
                _devices.Add(id, device);
            }
        }

        var removed = new List<Guid>();
        foreach (Guid id in _devices.Keys)
        {
            if (!found.Exists(item => item.Id == id))
            {
                removed.Add(id);
            }
        }

        foreach (Guid id in removed)
        {
            _devices[id].Dispose();
            _devices.Remove(id);
        }
    }

    internal static GamepadDeviceInfo BuildDeviceInfo(Guid id, string? instanceName, string? productName)
    {
        string name = !string.IsNullOrWhiteSpace(productName)
            ? productName.Trim()
            : !string.IsNullOrWhiteSpace(instanceName)
                ? instanceName.Trim()
                : $"DirectInput controller {id:D}";
        return new GamepadDeviceInfo(
            $"dinput:{id:D}",
            GamepadBackendKind.DirectInput,
            name);
    }

    private bool TryCreateDevice(Guid id, GamepadDeviceInfo info, out Device? device)
    {
        device = null;
        IntPtr handle;
        int result;
        lock (_directInputGate)
        {
            result = GetDelegate<NativeMethods.CreateDeviceDelegate>(_directInput, 3)(
                _directInput,
                ref id,
                out handle,
                IntPtr.Zero);
        }
        if (result < 0 || handle == IntPtr.Zero)
        {
            _logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"DirectInput CreateDevice returned 0x{result:X8} (handle={handle})."));
            return false;
        }

        try
        {
            result = GetDelegate<NativeMethods.SetDataFormatDelegate>(handle, 11)(handle, _dataFormat.Pointer);
            if (result < 0)
            {
                _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"DirectInput SetDataFormat returned 0x{result:X8}."));
                Release(handle);
                return false;
            }

            result = GetDelegate<NativeMethods.SetCooperativeLevelDelegate>(handle, 13)(
                handle,
                _window,
                DisclBackground | DisclNonExclusive);
            if (result < 0)
            {
                _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"DirectInput SetCooperativeLevel returned 0x{result:X8}."));
                Release(handle);
                return false;
            }

            SetAxisRange(handle);
            result = GetDelegate<NativeMethods.AcquireDelegate>(handle, 7)(handle);
            if (result < 0)
            {
                _logger.Debug(string.Create(CultureInfo.InvariantCulture, $"DirectInput Acquire returned 0x{result:X8}."));
            }

            device = new Device(handle, Marshal.AllocHGlobal(DirectInputDataFormat.DataSize), info);
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
        {
            _logger.Debug("DirectInput device setup failed.", exception);
            Release(handle);
            return false;
        }
    }

    private void SetAxisRange(IntPtr handle)
    {
        var setProperty = GetDelegate<NativeMethods.SetPropertyDelegate>(handle, 6);
        int size = Marshal.SizeOf<DidPropertyRange>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            for (var axis = 0; axis < DirectInputDataFormat.AxisCount; axis++)
            {
                var range = new DidPropertyRange
                {
                    Size = (uint)size,
                    HeaderSize = 16,
                    Object = (uint)(axis * sizeof(int)),
                    How = DipHowByOffset,
                    Minimum = -10000,
                    Maximum = 10000,
                };
                Marshal.StructureToPtr(range, buffer, false);
                int result = setProperty(handle, DipropRange, buffer);
                if (result < 0 && axis < 6)
                {
                    _logger.Debug(
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"DirectInput DIPROP_RANGE for axis {axis} returned 0x{result:X8}."));
                }
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool PollDevice(Device device)
    {
        int result = device.Poll(device.Handle);
        if (result >= 0)
        {
            return true;
        }

        if (result is DiInputLost or DiNotAcquired)
        {
            int acquireResult = device.Acquire(device.Handle);
            return ShouldRetainAfterPoll(result, acquireResult);
        }

        return true;
    }

    internal static bool ShouldRetainAfterPoll(int pollResult, int acquireResult)
    {
        return pollResult != DiInputLost || acquireResult >= 0;
    }

    private GamepadState ReadDevice(Device device)
    {
        int result = device.GetState(device.Handle, DirectInputDataFormat.DataSize, device.State);
        if (result == DiNotAcquired)
        {
            _ = device.Acquire(device.Handle);
            return GamepadState.Empty;
        }

        if (result < 0)
        {
            return GamepadState.Empty;
        }

        Span<int> axes = stackalloc int[DirectInputStateTranslator.AxisCount];
        for (var i = 0; i < axes.Length; i++)
        {
            axes[i] = Marshal.ReadInt32(device.State, DirectInputDataFormat.AxisOffset + (i * sizeof(int)));
        }

        Span<uint> pov = stackalloc uint[DirectInputStateTranslator.PovCount];
        for (var i = 0; i < pov.Length; i++)
        {
            pov[i] = unchecked((uint)Marshal.ReadInt32(
                device.State,
                DirectInputDataFormat.PovOffset + (i * sizeof(int))));
        }

        Span<byte> buttons = stackalloc byte[DirectInputStateTranslator.ButtonCount];
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i] = Marshal.ReadByte(device.State, DirectInputDataFormat.ButtonOffset + i);
        }

        if (IsEmptySample(axes, pov, buttons))
        {
            return GamepadState.Empty;
        }

        device.DetectLayout(axes);
        Span<int> normalized = stackalloc int[DirectInputStateTranslator.AxisCount];
        DirectInputAxisMapping.Normalize(axes, device.Layout ?? DirectInputLayout.Classic, normalized);

        if (device.ShouldReportRaw(buttons))
        {
            _logger.Debug(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"DirectInput raw sample: axes={string.Join(',', axes.ToArray())} pov={string.Join(',', pov.ToArray())} pressed=[{PressedIndices(buttons)}] layout={device.Layout}."));
        }

        device.CalibrateTriggers(normalized);
        (float left, float right) = device.ReadTriggers(normalized);
        return DirectInputStateTranslator.Translate(
            normalized,
            pov,
            buttons,
            left,
            right,
            device.Layout ?? DirectInputLayout.Classic);
    }

    internal static bool IsEmptySample(ReadOnlySpan<int> axes, ReadOnlySpan<uint> pov, ReadOnlySpan<byte> buttons)
    {
        if (CountPressed(buttons) != 0)
        {
            return false;
        }

        foreach (uint value in pov)
        {
            if (value is not 0xFFFFFFFFu and <= 35999u)
            {
                return false;
            }
        }

        foreach (int axis in axes)
        {
            if (axis != 0)
            {
                return false;
            }
        }

        return true;
    }

    private static int CountPressed(ReadOnlySpan<byte> buttons)
    {
        var count = 0;
        foreach (byte button in buttons)
        {
            if (button != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static string PressedIndices(ReadOnlySpan<byte> buttons)
    {
        var indices = new List<int>();
        for (var index = 0; index < buttons.Length; index++)
        {
            if (buttons[index] != 0)
            {
                indices.Add(index);
            }
        }

        return string.Join(',', indices);
    }

    private static bool IsXInputDevice(string name)
    {
        return name.Contains("Xbox", StringComparison.OrdinalIgnoreCase)
            || name.Contains("XInput", StringComparison.OrdinalIgnoreCase)
            || name.Contains("XBOX", StringComparison.Ordinal);
    }

    private static void Release(IntPtr comObject)
    {
        if (comObject == IntPtr.Zero)
        {
            return;
        }

        _ = Marshal.GetDelegateForFunctionPointer<NativeMethods.ReleaseDelegate>(
            Marshal.ReadIntPtr(Marshal.ReadIntPtr(comObject), 2 * IntPtr.Size))(comObject);
    }

    private static T GetDelegate<T>(IntPtr comObject, int index)
        where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comObject);
        IntPtr method = Marshal.ReadIntPtr(vtable, index * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(method);
    }

    private sealed class Device : IDisposable
    {
        private bool _hasCalibration;
        private bool _hasReportedRaw;
        private ulong _buttonMaskLow;
        private ulong _buttonMaskHigh;
        private DirectInputLayout? _layout;
        private int _zRest;
        private int _rzRest;

        public Device(IntPtr handle, IntPtr state, GamepadDeviceInfo info)
        {
            Handle = handle;
            State = state;
            Info = info;
            Poll = GetDelegate<NativeMethods.PollDelegate>(handle, 25);
            Acquire = GetDelegate<NativeMethods.AcquireDelegate>(handle, 7);
            GetState = GetDelegate<NativeMethods.GetDeviceStateDelegate>(handle, 9);
        }

        public GamepadDeviceInfo Info { get; }

        public IntPtr Handle { get; }

        public IntPtr State { get; }

        public NativeMethods.PollDelegate Poll { get; }

        public NativeMethods.AcquireDelegate Acquire { get; }

        public NativeMethods.GetDeviceStateDelegate GetState { get; }

        /// <summary>Gets the detected axis layout, or <see langword="null"/> before the first sample.</summary>
        public DirectInputLayout? Layout => _layout;

        /// <summary>Detects the axis order from the rest positions of the stick and trigger pairs.</summary>
        /// <param name="axes">Raw axes in DirectInput order.</param>
        public void DetectLayout(ReadOnlySpan<int> axes)
        {
            _layout ??= DirectInputAxisMapping.TryDetect(axes);
        }

        public void CalibrateTriggers(ReadOnlySpan<int> axes)
        {
            if (_hasCalibration)
            {
                return;
            }

            _zRest = axes[2];
            _rzRest = axes[5];
            _hasCalibration = true;
        }

        /// <summary>Reports whether the raw button sample changed since the last log.</summary>
        /// <param name="buttons">Current button bytes.</param>
        /// <returns><see langword="true"/> for the first sample or a changed button set.</returns>
        public bool ShouldReportRaw(ReadOnlySpan<byte> buttons)
        {
            ulong low = 0;
            ulong high = 0;
            for (var index = 0; index < buttons.Length && index < 64; index++)
            {
                if (buttons[index] != 0)
                {
                    low |= 1UL << index;
                }
            }

            for (var index = 64; index < buttons.Length && index < 128; index++)
            {
                if (buttons[index] != 0)
                {
                    high |= 1UL << (index - 64);
                }
            }

            if (_hasReportedRaw && low == _buttonMaskLow && high == _buttonMaskHigh)
            {
                return false;
            }

            _hasReportedRaw = true;
            _buttonMaskLow = low;
            _buttonMaskHigh = high;
            return true;
        }

        public (float Left, float Right) ReadTriggers(ReadOnlySpan<int> axes)
        {
            var left = 0f;
            var right = 0f;
            int z = axes[2];
            if (_zRest < -2000)
            {
                left = DirectInputStateTranslator.NormalizeTrigger(z, _zRest, 10000);
            }
            else if (_zRest > 2000)
            {
                left = DirectInputStateTranslator.NormalizeTrigger(z, _zRest, -10000);
            }
            else
            {
                int delta = z - _zRest;
                if (delta < 0)
                {
                    left = Math.Clamp(-delta / 10000f, 0f, 1f);
                }
                else
                {
                    right = Math.Clamp(delta / 10000f, 0f, 1f);
                }
            }

            int rz = axes[5];
            if (_rzRest < -2000)
            {
                right = Math.Max(right, DirectInputStateTranslator.NormalizeTrigger(rz, _rzRest, 10000));
            }
            else if (_rzRest > 2000)
            {
                right = Math.Max(right, DirectInputStateTranslator.NormalizeTrigger(rz, _rzRest, -10000));
            }
            else if (rz != _rzRest)
            {
                right = Math.Max(right, Math.Clamp(Math.Abs(rz - _rzRest) / 10000f, 0f, 1f));
            }

            return (left, right);
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                Release(Handle);
            }

            if (State != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(State);
            }
        }

    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DidDeviceInstance
    {
        internal int Size;
        internal Guid Instance;
        internal Guid Product;
        internal int DeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        internal string InstanceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        internal string ProductName;
        internal Guid ForceFeedbackDriver;
        internal ushort UsagePage;
        internal ushort Usage;
    }

    private static class NativeMethods
    {
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int CreateDelegate(
            IntPtr instance,
            uint version,
            ref Guid interfaceId,
            out IntPtr directInput,
            IntPtr outer);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int EnumCallbackDelegate(IntPtr instance, IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int CreateDeviceDelegate(
            IntPtr self,
            ref Guid instance,
            out IntPtr device,
            IntPtr outer);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int EnumDevicesDelegate(
            IntPtr self,
            uint deviceType,
            IntPtr callback,
            IntPtr context,
            uint flags);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int SetDataFormatDelegate(IntPtr self, IntPtr dataFormat);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int SetPropertyDelegate(IntPtr self, IntPtr property, IntPtr header);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int SetCooperativeLevelDelegate(IntPtr self, IntPtr window, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int AcquireDelegate(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int PollDelegate(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate int GetDeviceStateDelegate(IntPtr self, int size, IntPtr data);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        internal delegate uint ReleaseDelegate(IntPtr self);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetDesktopWindow();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr GetModuleHandleW(string? moduleName);
    }
}
