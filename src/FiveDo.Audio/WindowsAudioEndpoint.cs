using System;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.Audio;

/// <summary>
/// Queries the Windows Core Audio default playback endpoint without COM interop metadata,
/// so it works with trimmed and NativeAOT publishes.
/// </summary>
internal static unsafe class WindowsAudioEndpoint
{
    private const int CoInitMultithreaded = 0x0;
    private const int ClsCtxAll = 23;
    private const int RenderDataFlow = 0;
    private const int ConsoleRole = 0;
    private const int StorageModeRead = 0;
    private const ushort VarTypeLpWStr = 31;
    private const int DefaultAudioEndpointSlot = 4;
    private const int OpenPropertyStoreSlot = 4;
    private const int GetValueSlot = 5;
    private const int ReleaseSlot = 2;

    private static readonly Guid MmDeviceEnumeratorClassId =
        new("bcde0395-e52f-467c-8e3d-c4579291692e");

    private static readonly Guid ImmDeviceEnumeratorId =
        new("a95664d2-9614-4f35-a746-de8db63617e6");

    private static readonly PropertyKey DeviceFriendlyNameKey = new()
    {
        FormatId = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"),
        PropertyId = 14,
    };

    /// <summary>Gets the friendly name of the current default playback endpoint.</summary>
    /// <param name="friendlyName">Receives the endpoint friendly name (for example, "Headphones (JBL DUET NC)").</param>
    /// <param name="logger">Optional logger; defaults to the process host logger.</param>
    /// <returns><see langword="true"/> when a default endpoint name was read.</returns>
    internal static bool TryGetDefaultPlaybackName(out string? friendlyName, IAppLogger? logger = null)
    {
        friendlyName = null;
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        IAppLogger log = logger ?? NullAppLogger.Instance;

        int initResult = CoInitializeEx(0, CoInitMultithreaded);
        bool uninitialize = initResult >= 0;
        nint enumerator = 0;
        nint device = 0;
        nint store = 0;
        try
        {
            Guid classId = MmDeviceEnumeratorClassId;
            Guid interfaceId = ImmDeviceEnumeratorId;
            int hr = CoCreateInstance(
                ref classId,
                0,
                ClsCtxAll,
                ref interfaceId,
                out enumerator);
            if (hr < 0 || enumerator == 0)
            {
                return false;
            }

            nint* enumeratorVtable = *(nint**)enumerator;
            var getDefaultEndpoint =
                (delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)enumeratorVtable[DefaultAudioEndpointSlot];
            hr = getDefaultEndpoint(enumerator, RenderDataFlow, ConsoleRole, &device);
            if (hr < 0 || device == 0)
            {
                return false;
            }

            nint* deviceVtable = *(nint**)device;
            var openPropertyStore =
                (delegate* unmanaged[Stdcall]<nint, int, nint*, int>)deviceVtable[OpenPropertyStoreSlot];
            hr = openPropertyStore(device, StorageModeRead, &store);
            if (hr < 0 || store == 0)
            {
                return false;
            }

            nint* storeVtable = *(nint**)store;
            var getValue =
                (delegate* unmanaged[Stdcall]<nint, PropertyKey*, byte*, int>)storeVtable[GetValueSlot];
            PropertyKey key = DeviceFriendlyNameKey;
            byte* variant = stackalloc byte[32];
            new Span<byte>(variant, 32).Clear();
            hr = getValue(store, &key, variant);
            if (hr < 0)
            {
                return false;
            }

            try
            {
                ushort variantType = *(ushort*)variant;
                if (variantType != VarTypeLpWStr)
                {
                    return false;
                }

                nint text = *(nint*)(variant + 8);
                if (text == 0)
                {
                    return false;
                }

                string? name = Marshal.PtrToStringUni(text);
                if (string.IsNullOrWhiteSpace(name))
                {
                    return false;
                }

                friendlyName = name;
                return true;
            }
            finally
            {
                _ = PropVariantClear(variant);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            log.Debug("The Windows default audio endpoint could not be queried.", exception);
            return false;
        }
        finally
        {
            ReleaseCom(store, log);
            ReleaseCom(device, log);
            ReleaseCom(enumerator, log);
            if (uninitialize)
            {
                CoUninitialize();
            }
        }
    }

    private static void ReleaseCom(nint unknown, IAppLogger logger)
    {
        if (unknown == 0)
        {
            return;
        }

        try
        {
            nint* vtable = *(nint**)unknown;
            var release = (delegate* unmanaged[Stdcall]<nint, uint>)vtable[ReleaseSlot];
            _ = release(unknown);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            logger.Debug("A Core Audio COM object could not be released.", exception);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, int coInit);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        ref Guid classId,
        nint outerUnknown,
        int classContext,
        ref Guid interfaceId,
        out nint instance);

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(byte* variant);
}
