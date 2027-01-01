using System;
using System.IO;

namespace FiveDo.Frontend.Avalonia.Controls;

/// <summary>
/// Selects how the Windows OpenGL child surface presents its frame.
/// </summary>
public enum GlPresentationMode
{
    /// <summary>
    /// Use the DXGI flip-model bridge when WGL/DXGI interop is available; otherwise
    /// present with WGL <c>SwapBuffers</c> on the native child window.
    /// </summary>
    Auto,

    /// <summary>Present with WGL <c>SwapBuffers</c> on the native child window.</summary>
    WglSwap,

    /// <summary>Require the DXGI flip-model bridge; fall back when interop is unavailable.</summary>
    DxgiFlip,
}

/// <summary>
/// Resolves the Windows OpenGL presentation path and detects OpenGL injector proxies.
/// </summary>
/// <remarks>
/// The native Windows OpenGL surface can present through a DXGI flip-model swapchain
/// using <c>WGL_NV_DX_interop</c>, or through WGL <c>SwapBuffers</c> on its own child
/// window. ReShade-style injectors loaded as a local <c>opengl32.dll</c> hook the WGL
/// swap call, so the flip-model path keeps a WGL swap in the loop when a proxy is
/// loaded; the UI can also avoid WGL so the injected effect only sees the game context.
/// </remarks>
internal static class GlPresentationOptions
{
    /// <summary>Environment variable overriding the presentation path.</summary>
    internal const string EnvironmentVariable = "FIVEDO_GL_PRESENT";

    /// <summary>Parses a presentation mode name.</summary>
    /// <param name="text">Mode name, or <see langword="null"/> for <see cref="GlPresentationMode.Auto"/>.</param>
    /// <param name="mode">Parsed mode.</param>
    /// <returns><see langword="true"/> when the value is recognized.</returns>
    internal static bool TryParse(string? text, out GlPresentationMode mode)
    {
        mode = GlPresentationMode.Auto;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        switch (text.Trim().ToUpperInvariant())
        {
            case "AUTO":
            case "DEFAULT":
                mode = GlPresentationMode.Auto;
                return true;
            case "WGL":
            case "SWAP":
            case "SWAPBUFFERS":
                mode = GlPresentationMode.WglSwap;
                return true;
            case "DXGI":
            case "FLIP":
            case "DXGI-FLIP":
            case "DXGIFLIP":
                mode = GlPresentationMode.DxgiFlip;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Resolves whether the DXGI flip-model bridge should be used.</summary>
    /// <param name="requested">Requested mode.</param>
    /// <param name="interopAvailable">Whether WGL/DXGI interop is available.</param>
    /// <returns><see langword="true"/> when the flip-model bridge should be attempted.</returns>
    internal static bool ShouldUseDxgiFlip(GlPresentationMode requested, bool interopAvailable)
    {
        return requested != GlPresentationMode.WglSwap && interopAvailable;
    }

    /// <summary>
    /// Returns whether a ReShade-style OpenGL proxy is loaded from outside the Windows
    /// system directory.
    /// </summary>
    /// <param name="loadedModulePath">Full path of the loaded <c>opengl32.dll</c>.</param>
    /// <param name="systemDirectory">The Windows system directory.</param>
    /// <returns><see langword="true"/> when the module is a local proxy.</returns>
    internal static bool IsLocalOpenGlProxyPath(string? loadedModulePath, string? systemDirectory)
    {
        if (string.IsNullOrWhiteSpace(loadedModulePath) || string.IsNullOrWhiteSpace(systemDirectory))
        {
            return false;
        }

        try
        {
            var systemPath = Path.GetFullPath(Path.Combine(systemDirectory, "opengl32.dll"));
            return !string.Equals(Path.GetFullPath(loadedModulePath), systemPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException
            or System.Security.SecurityException)
        {
            return false;
        }
    }

    /// <summary>
    /// Detects an application-local <c>opengl32.dll</c> before the GL module is loaded.
    /// </summary>
    /// <param name="baseDirectory">Application base directory.</param>
    /// <returns><see langword="true"/> when a local proxy DLL is present.</returns>
    internal static bool HasLocalOpenGlProxy(string baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            return false;
        }

        try
        {
            return File.Exists(Path.Combine(baseDirectory, "opengl32.dll"));
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException
            or System.Security.SecurityException)
        {
            return false;
        }
    }
}
