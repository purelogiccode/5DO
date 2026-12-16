using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using FiveDo.Core;
using Silk.NET.OpenAL;

namespace FiveDo.Audio;

/// <summary>Creates and enumerates live OpenAL playback sessions.</summary>
internal interface IOpenAlBackendFactory
{
    /// <summary>Checks that the native OpenAL runtime can be loaded.</summary>
    /// <param name="error">Receives a diagnostic when the runtime is unavailable.</param>
    /// <returns><see langword="true"/> when the runtime is usable.</returns>
    bool HasRuntime(out string? error);

    /// <summary>Tries to open a playback session.</summary>
    /// <param name="requestedDeviceName">Device name, or empty for the current default device.</param>
    /// <param name="bufferCount">Number of buffers the session must allocate.</param>
    /// <param name="error">Receives a diagnostic when opening fails.</param>
    /// <returns>A session, or <see langword="null"/> when no matching device can be opened.</returns>
    IOpenAlBackendSession? TryOpen(
        string requestedDeviceName,
        int bufferCount,
        out string? error);

    /// <summary>Enumerates playback devices visible to the process.</summary>
    /// <returns>Device names; may contain a single fallback name.</returns>
    IReadOnlyList<string> EnumerateDevices();
}

/// <summary>One live OpenAL playback session owned by a fill thread.</summary>
internal interface IOpenAlBackendSession : IDisposable
{
    /// <summary>Gets the resolved extended device name, when the runtime reports one.</summary>
    string? DeviceName { get; }

    /// <summary>Gets the OpenAL source name.</summary>
    uint Source { get; }

    /// <summary>Gets the OpenAL buffer names owned by this session.</summary>
    uint[] Buffers { get; }

    /// <summary>Gets a value indicating whether the device is still connected.</summary>
    bool IsConnected { get; }

    /// <summary>Makes this session's context current on the calling thread.</summary>
    /// <returns><see langword="true"/> when the context is current.</returns>
    bool MakeCurrent();

    /// <summary>Gets the current system default extended device name, when supported.</summary>
    /// <returns>The default device specifier, or <see langword="null"/> when unsupported.</returns>
    string? GetDefaultDeviceName();

    /// <summary>Uploads PCM into a buffer.</summary>
    /// <param name="buffer">OpenAL buffer name.</param>
    /// <param name="samples">Interleaved stereo samples.</param>
    /// <param name="frames">Number of stereo frames to upload.</param>
    void BufferData(uint buffer, short[] samples, int frames);

    /// <summary>Queues a buffer on the session source.</summary>
    /// <param name="buffer">OpenAL buffer name.</param>
    /// <param name="error">Receives an OpenAL error string when queueing fails.</param>
    /// <returns><see langword="true"/> when the buffer was queued.</returns>
    bool TryQueueBuffer(uint buffer, out string? error);

    /// <summary>Queries how many queued buffers the source has released.</summary>
    /// <param name="processed">Receives the processed buffer count.</param>
    /// <param name="error">Receives an OpenAL error string when the query fails.</param>
    /// <returns><see langword="true"/> when the query succeeded.</returns>
    bool TryGetProcessedBuffers(out int processed, out string? error);

    /// <summary>Unqueues processed buffers from the source.</summary>
    /// <param name="count">Number of buffers to unqueue.</param>
    /// <param name="destination">Destination array for the unqueued buffer names.</param>
    /// <param name="error">Receives an OpenAL error string when unqueueing fails.</param>
    /// <returns><see langword="true"/> when the buffers were unqueued.</returns>
    bool TryUnqueueBuffers(int count, uint[] destination, out string? error);

    /// <summary>Queries whether the source is currently playing.</summary>
    /// <param name="playing">Receives <see langword="true"/> when the source is in the playing state.</param>
    /// <param name="error">Receives an OpenAL error string when the query fails.</param>
    /// <returns><see langword="true"/> when the query succeeded.</returns>
    bool TryGetSourcePlaying(out bool playing, out string? error);

    /// <summary>Starts or restarts playback on the source.</summary>
    /// <param name="error">Receives an OpenAL error string when playback cannot start.</param>
    /// <returns><see langword="true"/> when playback started.</returns>
    bool TrySourcePlay(out string? error);

    /// <summary>Stops the source.</summary>
    void SourceStop();
}

/// <summary>
/// OpenAL Soft implementation of the live audio backend. Shared contexts are reference
/// counted per requested device so overlapping outputs never destroy each other's sources.
/// </summary>
internal sealed unsafe class OpenAlSoftBackend : IOpenAlBackendFactory
{
    internal static readonly OpenAlSoftBackend Instance = new();

    private const int AlcConnected = 0x313;
    private const int AlcDefaultAllDevicesSpecifier = 0x1012;
    private const int AlcAllDevicesSpecifier = 0x1013;

    private static readonly Lock SharedLock = new();
    private static readonly Dictionary<string, SharedOutputContext> SharedContexts = new(StringComparer.Ordinal);

    private sealed class SharedOutputContext
    {
        public SharedOutputContext(
            ALContext alc,
            AL al,
            Device* device,
            Context* context,
            delegate* unmanaged<Context*, byte> setThreadContext,
            delegate* unmanaged<Device*, int, byte*> getString,
            delegate* unmanaged<Device*, int, int, int*, void> getInteger,
            bool hasEnumerateAll,
            bool hasDisconnect)
        {
            Alc = alc;
            Al = al;
            Device = device;
            Context = context;
            SetThreadContext = setThreadContext;
            GetString = getString;
            GetInteger = getInteger;
            HasEnumerateAll = hasEnumerateAll;
            HasDisconnect = hasDisconnect;
        }

        public ALContext Alc { get; }

        public AL Al { get; }

        public Device* Device { get; }

        public Context* Context { get; }

        public delegate* unmanaged<Context*, byte> SetThreadContext { get; }

        public delegate* unmanaged<Device*, int, byte*> GetString { get; }

        public delegate* unmanaged<Device*, int, int, int*, void> GetInteger { get; }

        public bool HasEnumerateAll { get; }

        public bool HasDisconnect { get; }

        public int ReferenceCount { get; set; }
    }

    /// <inheritdoc />
    public bool HasRuntime(out string? error)
    {
        error = null;
        try
        {
            ALContext alc = ALContext.GetApi();
            alc.Dispose();
            AL al = AL.GetApi();
            al.Dispose();
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <inheritdoc />
    public IOpenAlBackendSession? TryOpen(
        string requestedDeviceName,
        int bufferCount,
        out string? error)
    {
        error = null;
        string key = string.IsNullOrWhiteSpace(requestedDeviceName)
            ? string.Empty
            : requestedDeviceName;
        SharedOutputContext? shared = null;
        var acquired = false;
        try
        {
            lock (SharedLock)
            {
                if (!SharedContexts.TryGetValue(key, out shared))
                {
                    shared = CreateSharedContext(key);
                    SharedContexts.Add(key, shared);
                }

                shared.ReferenceCount++;
                acquired = true;
            }

            return new OpenAlSoftSession(shared, key, bufferCount);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (acquired && shared is not null)
            {
                ReleaseShared(key, shared);
            }

            error = exception.Message;

            // Audio availability is host state, not an application defect: headless
            // runs, disconnected endpoints, and replaced OpenAL builds all reach this
            // path. Keep the exception detail at Debug and let the CLI/frontend log
            // their own user-facing warning without submitting a bug report.
            Serilog.Log.Debug(
                exception,
                "OpenAL audio output could not be created: {Error}.",
                exception.Message);
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string> EnumerateDevices()
    {
        var devices = new List<string>();
        ALContext? alc = null;
        try
        {
            alc = ALContext.GetApi();
            if (alc.IsExtensionPresent(null, "ALC_ENUMERATE_ALL_EXT"))
            {
                void* address = alc.GetProcAddress(null, "alcGetString");
                if (address is not null)
                {
                    var getString = (delegate* unmanaged<Device*, int, byte*>)address;
                    byte* cursor = getString(null, AlcAllDevicesSpecifier);
                    while (cursor is not null && *cursor != 0)
                    {
                        var start = cursor;
                        while (*cursor != 0)
                        {
                            cursor++;
                        }

                        var name = Marshal.PtrToStringAnsi((IntPtr)start);
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            devices.Add(name);
                        }

                        cursor++;
                    }
                }
            }

            if (devices.Count == 0)
            {
                var name = alc.GetContextProperty(null, GetContextString.DeviceSpecifier);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    devices.Add(name);
                }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Serilog.Log.Debug(exception, "OpenAL device enumeration failed.");
        }
        finally
        {
            alc?.Dispose();
        }

        return devices;
    }

    private static SharedOutputContext CreateSharedContext(string key)
    {
        ALContext alc = ALContext.GetApi();
        AL al = AL.GetApi();
        Device* device = null;
        Context* context = null;
        try
        {
            device = alc.OpenDevice(key);
            if (device is null)
            {
                throw new InvalidOperationException("No OpenAL playback device was found.");
            }

            context = alc.CreateContext(device, null);
            if (context is null)
            {
                throw new InvalidOperationException("The OpenAL context could not be created.");
            }

            // One context is shared by every output on this device. Separate contexts on
            // the same OpenAL Soft device invalidate each other's sources when one is
            // destroyed, which breaks live device switching.
            delegate* unmanaged<Context*, byte> setThreadContext = GetSetThreadContext(alc, device);
            delegate* unmanaged<Device*, int, byte*> getString =
                (delegate* unmanaged<Device*, int, byte*>)alc.GetProcAddress(device, "alcGetString");
            bool hasDisconnect = alc.IsExtensionPresent(device, "ALC_EXT_disconnect");
            delegate* unmanaged<Device*, int, int, int*, void> getInteger =
                hasDisconnect
                    ? (delegate* unmanaged<Device*, int, int, int*, void>)alc.GetProcAddress(
                        device,
                        "alcGetIntegerv")
                    : null;
            bool hasEnumerateAll = alc.IsExtensionPresent(null, "ALC_ENUMERATE_ALL_EXT");
            return new SharedOutputContext(
                alc,
                al,
                device,
                context,
                setThreadContext,
                getString,
                getInteger,
                hasEnumerateAll,
                hasDisconnect);
        }
        catch
        {
            if (context is not null)
            {
                alc.DestroyContext(context);
            }

            if (device is not null)
            {
                alc.CloseDevice(device);
            }

            al.Dispose();
            alc.Dispose();
            throw;
        }
    }

    private static void ReleaseShared(string key, SharedOutputContext shared)
    {
        bool last;
        lock (SharedLock)
        {
            shared.ReferenceCount--;
            last = shared.ReferenceCount <= 0;
            if (last)
            {
                SharedContexts.Remove(key);
            }
        }

        if (!last)
        {
            return;
        }

        shared.Alc.MakeContextCurrent(null);
        shared.Alc.DestroyContext(shared.Context);
        shared.Alc.CloseDevice(shared.Device);
        shared.Al.Dispose();
        shared.Alc.Dispose();
    }

    private static delegate* unmanaged<Context*, byte> GetSetThreadContext(
        ALContext alc,
        Device* device)
    {
        if (!alc.IsExtensionPresent(device, "ALC_EXT_thread_local_context"))
        {
            return null;
        }

        void* address = alc.GetProcAddress(device, "alcSetThreadContext");
        return address is null
            ? null
            : (delegate* unmanaged<Context*, byte>)address;
    }

    private static bool MakeContextCurrent(SharedOutputContext shared)
    {
        return shared.SetThreadContext is not null
            ? shared.SetThreadContext(shared.Context) != 0
            : shared.Alc.MakeContextCurrent(shared.Context);
    }

    private sealed class OpenAlSoftSession : IOpenAlBackendSession
    {
        private readonly SharedOutputContext _shared;
        private readonly string _key;
        private readonly string? _deviceName;
        private uint _source;
        private uint[] _buffers = [];
        private int _disposed;

        public OpenAlSoftSession(SharedOutputContext shared, string key, int bufferCount)
        {
            _shared = shared;
            _key = key;
            if (!MakeContextCurrent(shared))
            {
                ContextError openAlError = shared.Alc.GetError(null);
                string path = shared.SetThreadContext is not null
                    ? "ALC_EXT_thread_local_context"
                    : "alcMakeContextCurrent";
                throw new InvalidOperationException(
                    $"The OpenAL context could not be made current through {path} "
                    + $"(ALC error: {openAlError}).");
            }

            uint source = 0;
            var buffers = new uint[bufferCount];
            var generated = 0;
            try
            {
                source = shared.Al.GenSource();
                for (var i = 0; i < buffers.Length; i++)
                {
                    buffers[i] = shared.Al.GenBuffer();
                    if (buffers[i] == 0)
                    {
                        break;
                    }

                    generated++;
                }

                AudioError error = shared.Al.GetError();
                if (source == 0 || generated != buffers.Length || error != AudioError.NoError)
                {
                    throw new InvalidOperationException(
                        $"The OpenAL source or buffers could not be created (AL error: {error}).");
                }

                shared.Al.SetSourceProperty(source, SourceFloat.Gain, 1f);
                error = shared.Al.GetError();
                if (error != AudioError.NoError)
                {
                    throw new InvalidOperationException(
                        $"The OpenAL source gain could not be set (AL error: {error}).");
                }

                _source = source;
                _buffers = buffers;
                _deviceName = ReadDeviceName();
            }
            catch
            {
                CleanupObjects(source, buffers, generated);
                throw;
            }
            finally
            {
                if (shared.SetThreadContext is not null)
                {
                    // The fill thread makes the context current when it uses the session;
                    // leaving it current on the opening thread would keep a stale
                    // thread-local pointer after the shared context is destroyed.
                    _ = shared.SetThreadContext(null);
                }
            }
        }

        public string? DeviceName => _deviceName;

        public uint Source => _source;

        public uint[] Buffers => _buffers;

        public bool IsConnected
        {
            get
            {
                if (!_shared.HasDisconnect || _shared.GetInteger is null)
                {
                    return true;
                }

                int connected = 1;
                _shared.GetInteger(_shared.Device, AlcConnected, 1, &connected);
                return connected != 0;
            }
        }

        public bool MakeCurrent() => OpenAlSoftBackend.MakeContextCurrent(_shared);

        public string? GetDefaultDeviceName()
        {
            // OpenAL Soft 1.23.1 caches its default-device string after first use on
            // Windows, so it does not report a later OS default endpoint change. Query
            // Core Audio directly on Windows; other platforms fall back to the OpenAL
            // extended default specifier.
            if (OperatingSystem.IsWindows()
                && _deviceName is not null
                && _deviceName.StartsWith("OpenAL Soft on ", StringComparison.Ordinal)
                && WindowsAudioEndpoint.TryGetDefaultPlaybackName(out string? friendlyName)
                && !string.IsNullOrWhiteSpace(friendlyName))
            {
                return "OpenAL Soft on " + friendlyName;
            }

            if (!_shared.HasEnumerateAll || _shared.GetString is null)
            {
                return null;
            }

            byte* pointer = _shared.GetString(null, AlcDefaultAllDevicesSpecifier);
            if (pointer is null)
            {
                return null;
            }

            string? name = Marshal.PtrToStringAnsi((IntPtr)pointer);
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }

        public void BufferData(uint buffer, short[] samples, int frames)
        {
            fixed (short* pointer = samples)
            {
                _shared.Al.BufferData(
                    buffer,
                    BufferFormat.Stereo16,
                    pointer,
                    frames * 2 * sizeof(short),
                    EmulatorConstants.SoundClock);
            }
        }

        public bool TryQueueBuffer(uint buffer, out string? error)
        {
            _shared.Al.SourceQueueBuffers(_source, [buffer]);
            AudioError openAlError = _shared.Al.GetError();
            if (openAlError != AudioError.NoError)
            {
                error = openAlError.ToString();
                return false;
            }

            error = null;
            return true;
        }

        public bool TryGetProcessedBuffers(out int processed, out string? error)
        {
            _shared.Al.GetSourceProperty(
                _source,
                GetSourceInteger.BuffersProcessed,
                out processed);
            AudioError openAlError = _shared.Al.GetError();
            if (openAlError != AudioError.NoError)
            {
                error = openAlError.ToString();
                processed = 0;
                return false;
            }

            error = null;
            return true;
        }

        public bool TryUnqueueBuffers(int count, uint[] destination, out string? error)
        {
            fixed (uint* names = destination)
            {
                _shared.Al.SourceUnqueueBuffers(_source, count, names);
            }

            AudioError openAlError = _shared.Al.GetError();
            if (openAlError != AudioError.NoError)
            {
                error = openAlError.ToString();
                return false;
            }

            error = null;
            return true;
        }

        public bool TryGetSourcePlaying(out bool playing, out string? error)
        {
            _shared.Al.GetSourceProperty(
                _source,
                GetSourceInteger.SourceState,
                out int state);
            AudioError openAlError = _shared.Al.GetError();
            if (openAlError != AudioError.NoError)
            {
                error = openAlError.ToString();
                playing = false;
                return false;
            }

            playing = state == (int)SourceState.Playing;
            error = null;
            return true;
        }

        public bool TrySourcePlay(out string? error)
        {
            _shared.Al.SourcePlay(_source);
            AudioError openAlError = _shared.Al.GetError();
            if (openAlError != AudioError.NoError)
            {
                error = openAlError.ToString();
                return false;
            }

            error = null;
            return true;
        }

        public void SourceStop()
        {
            _shared.Al.SourceStop(_source);
            _ = _shared.Al.GetError();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                if (MakeCurrent())
                {
                    uint source = _source;
                    _shared.Al.SourceStop(source);
                    _shared.Al.DeleteSource(source);
                    if (_buffers.Length > 0)
                    {
                        fixed (uint* names = _buffers)
                        {
                            _shared.Al.DeleteBuffers(_buffers.Length, names);
                        }
                    }

                    _ = _shared.Al.GetError();
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Serilog.Log.Debug(exception, "OpenAL session objects could not be deleted.");
            }
            finally
            {
                if (_shared.SetThreadContext is not null)
                {
                    // Clear this fill thread's thread-local context so a destroyed shared
                    // context is not left current on a thread that is about to exit.
                    _shared.SetThreadContext(null);
                }

                ReleaseShared(_key, _shared);
            }
        }

        private string? ReadDeviceName()
        {
            if (_shared.HasEnumerateAll && _shared.GetString is not null)
            {
                byte* pointer = _shared.GetString(_shared.Device, AlcAllDevicesSpecifier);
                if (pointer is not null)
                {
                    string? name = Marshal.PtrToStringAnsi((IntPtr)pointer);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        return name;
                    }
                }
            }

            string? specifier = _shared.Alc.GetContextProperty(
                _shared.Device,
                GetContextString.DeviceSpecifier);
            return string.IsNullOrWhiteSpace(specifier) ? null : specifier;
        }

        private void CleanupObjects(uint source, uint[] buffers, int generated)
        {
            try
            {
                if (source != 0)
                {
                    _shared.Al.DeleteSource(source);
                }

                if (generated > 0)
                {
                    fixed (uint* names = buffers)
                    {
                        _shared.Al.DeleteBuffers(generated, names);
                    }
                }

                _ = _shared.Al.GetError();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                Serilog.Log.Debug(exception, "OpenAL session cleanup failed.");
            }
        }
    }
}
