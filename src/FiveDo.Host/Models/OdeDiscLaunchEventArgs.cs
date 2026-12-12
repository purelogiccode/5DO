using System;

namespace FiveDo.Host;

/// <summary>
/// Carries the disc image selected by an ODE-aware guest through the CD playlist API.
/// </summary>
public sealed class OdeDiscLaunchEventArgs : EventArgs
{
    /// <summary>Initializes a new instance of the <see cref="OdeDiscLaunchEventArgs"/> class.</summary>
    /// <param name="path">Absolute host path of the disc image the guest launched.</param>
    public OdeDiscLaunchEventArgs(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Path = path;
    }

    /// <summary>Gets the absolute host path of the disc image the guest launched.</summary>
    public string Path { get; }
}
