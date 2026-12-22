namespace FiveDo.Frontend.Avalonia;

/// <summary>
/// Parses the <c>--gl-backend</c> command-line option.
/// </summary>
internal static class GlBackendOption
{
    /// <summary>Parses a backend name. A missing value means <see cref="GlBackend.Auto"/>.</summary>
    /// <param name="text">Option value, or <see langword="null"/> when not supplied.</param>
    /// <param name="backend">Parsed backend.</param>
    /// <returns><see langword="true"/> when the value is recognized.</returns>
    internal static bool TryParse(string? text, out GlBackend backend)
    {
        backend = GlBackend.Auto;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        switch (text.Trim().ToUpperInvariant())
        {
            case "AUTO":
            case "DEFAULT":
                backend = GlBackend.Auto;
                return true;
            case "WGL":
            case "DESKTOP":
            case "GL":
                backend = GlBackend.Wgl;
                return true;
            case "ANGLE":
            case "ANGLEEGL":
            case "EGL":
            case "GLES":
                backend = GlBackend.Angle;
                return true;
            case "SOFTWARE":
            case "CPU":
                backend = GlBackend.Software;
                return true;
            case "VULKAN":
            case "VK":
                backend = GlBackend.Vulkan;
                return true;
            case "D3D11":
            case "DX11":
            case "DIRECTX":
            case "D3D":
                backend = GlBackend.Direct3D11;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Gets the Avalonia rendering-mode preference list for a backend.</summary>
    /// <param name="backend">Requested backend.</param>
    /// <returns>The ordered rendering modes.</returns>
    internal static global::Avalonia.Win32RenderingMode[] ToRenderingModes(GlBackend backend)
    {
        return backend switch
        {
            GlBackend.Wgl => [global::Avalonia.Win32RenderingMode.Wgl],
            GlBackend.Angle => [global::Avalonia.Win32RenderingMode.AngleEgl],
            GlBackend.Software => [global::Avalonia.Win32RenderingMode.Software],
            GlBackend.Vulkan => [global::Avalonia.Win32RenderingMode.Software],
            GlBackend.Direct3D11 => [global::Avalonia.Win32RenderingMode.Software],
            _ => [global::Avalonia.Win32RenderingMode.Wgl, global::Avalonia.Win32RenderingMode.AngleEgl, global::Avalonia.Win32RenderingMode.Software],
        };
    }

    /// <summary>
    /// Gets the Avalonia UI rendering-mode preference list, optionally avoiding WGL for
    /// the library UI when a local OpenGL proxy (such as ReShade's <c>opengl32.dll</c>)
    /// is present next to the executable.
    /// </summary>
    /// <param name="backend">Requested game backend.</param>
    /// <param name="isolateUiFromOpenGlInjector">Whether the UI should avoid WGL first.</param>
    /// <returns>The ordered UI rendering modes.</returns>
    internal static global::Avalonia.Win32RenderingMode[] ToRenderingModes(
        GlBackend backend,
        bool isolateUiFromOpenGlInjector)
    {
        if (!isolateUiFromOpenGlInjector)
        {
            return ToRenderingModes(backend);
        }

        return backend switch
        {
            GlBackend.Wgl or GlBackend.Auto =>
            [
                global::Avalonia.Win32RenderingMode.AngleEgl,
                global::Avalonia.Win32RenderingMode.Wgl,
                global::Avalonia.Win32RenderingMode.Software,
            ],
            _ => ToRenderingModes(backend),
        };
    }
}
