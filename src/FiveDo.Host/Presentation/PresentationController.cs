using System;
using System.Threading;
using FiveDo.Video;

namespace FiveDo.Host.Presentation;

/// <summary>
/// Thread-safe presentation state: selected renderer, active presenter flags, and the
/// frame crop pipeline.
/// </summary>
/// <remarks>
/// UI code updates renderer selection on the UI thread; the core thread reads the active
/// presenter dispatch flags and submits frames through <see cref="Frames"/>. Keeping the
/// state here removes the ad-hoc volatile booleans and renderer flags from the window.
/// </remarks>
public sealed class PresentationController
{
    private readonly Lock _gate = new();

    /// <summary>Initializes a new presentation controller.</summary>
    /// <param name="highResolutionProvider">
    /// Optional live query for high-resolution presentation state used by the frame crop pipeline.
    /// </param>
    public PresentationController(Func<bool>? highResolutionProvider = null)
    {
        Frames = new PresentationFramePipeline(highResolutionProvider);
    }

    private VideoRendererKind _rendererKind = VideoRendererKind.OpenGl;
    private bool _openGlDisabled;
    private bool _vulkanPresenter;
    private bool _direct3DPresenter;
    private string _rendererLabel = string.Empty;
    private ICpuFrameRenderer? _cpuRenderer;

    /// <summary>Gets the frame crop pipeline.</summary>
    public PresentationFramePipeline Frames { get; }

    /// <summary>Gets or sets the selected renderer kind.</summary>
    public VideoRendererKind RendererKind
    {
        get
        {
            lock (_gate)
            {
                return _rendererKind;
            }
        }

        set
        {
            lock (_gate)
            {
                _rendererKind = value;
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the OpenGL presenter is disabled.</summary>
    public bool OpenGlDisabled
    {
        get
        {
            lock (_gate)
            {
                return _openGlDisabled;
            }
        }

        set
        {
            lock (_gate)
            {
                _openGlDisabled = value;
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the Vulkan surface is presenting.</summary>
    public bool VulkanPresenter
    {
        get
        {
            lock (_gate)
            {
                return _vulkanPresenter;
            }
        }

        set
        {
            lock (_gate)
            {
                _vulkanPresenter = value;
            }
        }
    }

    /// <summary>Gets or sets a value indicating whether the Direct3D 11 surface is presenting.</summary>
    public bool Direct3DPresenter
    {
        get
        {
            lock (_gate)
            {
                return _direct3DPresenter;
            }
        }

        set
        {
            lock (_gate)
            {
                _direct3DPresenter = value;
            }
        }
    }

    /// <summary>Gets or sets the human-readable label for the active renderer.</summary>
    public string RendererLabel
    {
        get
        {
            lock (_gate)
            {
                return _rendererLabel;
            }
        }

        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_gate)
            {
                _rendererLabel = value;
            }
        }
    }

    /// <summary>Gets or sets the CPU or offscreen GPU presenter, if one is active.</summary>
    public ICpuFrameRenderer? CpuRenderer
    {
        get
        {
            lock (_gate)
            {
                return _cpuRenderer;
            }
        }

        set
        {
            lock (_gate)
            {
                _cpuRenderer = value;
            }
        }
    }

    /// <summary>Gets a value indicating whether a CPU or offscreen presenter is active.</summary>
    public bool HasCpuPresenter
    {
        get
        {
            lock (_gate)
            {
                return _cpuRenderer is not null || _vulkanPresenter || _direct3DPresenter;
            }
        }
    }

    /// <summary>Clears the active surface presenter flags and CPU renderer reference.</summary>
    public void ClearPresenters()
    {
        lock (_gate)
        {
            _vulkanPresenter = false;
            _direct3DPresenter = false;
            _cpuRenderer = null;
        }
    }
}
