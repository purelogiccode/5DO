using System.Runtime.InteropServices;

namespace FiveDo.Input;


/// <summary>One state change in a scripted controller sequence.</summary>
/// <param name="Frame">First frame on which the state applies.</param>
/// <param name="State">Controller state from that frame onward.</param>
/// <param name="PointerState">Optional pointer-device state from that frame onward.</param>
/// <param name="Player">Zero-based PBUS port, 0-5. The default is player 1.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct InputScriptEntry(
    int Frame,
    ControllerState State,
    InputScriptPointer PointerState = default,
    int Player = 0);
