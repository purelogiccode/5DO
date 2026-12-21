using System.Runtime.InteropServices;

namespace FiveDo.M2;

/// <summary>
/// Visible rectangle within an M2 raw frame.
/// </summary>
/// <param name="X">Left coordinate of the visible rectangle in pixels.</param>
/// <param name="Y">Top coordinate of the visible rectangle in pixels.</param>
/// <param name="Width">Visible width in pixels.</param>
/// <param name="Height">Visible height in pixels.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct M2FrameCrop(int X, int Y, int Width, int Height);
