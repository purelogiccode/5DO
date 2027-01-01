using System.Collections.Generic;
using Avalonia;
using Avalonia.Input;
using FiveDo.Frontend.Avalonia.Input;
using FiveDo.Input;

namespace FiveDo.Frontend.Avalonia.Views;

/// <summary>Resolved normalized key name and bound hotkey action.</summary>
/// <param name="KeyName">Normalized platform key name.</param>
/// <param name="Action">Bound hotkey action, or <see cref="HotkeyAction.None"/>.</param>
internal readonly record struct ResolvedHotkey(string KeyName, HotkeyAction Action);

/// <summary>Library control that should receive controller focus.</summary>
internal enum LibraryFocusTarget
{
    /// <summary>The card grid.</summary>
    Grid,

    /// <summary>The compact list.</summary>
    List,

    /// <summary>The coverless list.</summary>
    CoverlessList,

    /// <summary>The library search box.</summary>
    SearchBox,
}

/// <summary>
/// Owns pointer buttons/position, held toggle-key state, fast-forward-held state,
/// hotkey resolution, and desktop gamepad navigation/focus routing.
/// </summary>
/// <remarks>
/// Avalonia event handlers remain in <c>MainWindow</c>; this controller owns the state
/// those handlers and the gamepad navigation timer share.
/// </remarks>
internal sealed class InputController
{
    private readonly DesktopGamepadNavigator _desktopGamepad = new();
    private readonly HashSet<Key> _heldToggleKeys = [];
    private bool _fastForwardHeld;
    private Point? _lastPointerPosition;
    private bool _pointerLeftDown;
    private bool _pointerMiddleDown;
    private bool _pointerRightDown;

    /// <summary>Gets a value indicating whether fast-forward was latched by a held key.</summary>
    public bool IsFastForwardHeld => _fastForwardHeld;

    /// <summary>Gets the last pointer position in video-host coordinates.</summary>
    public Point? LastPointerPosition => _lastPointerPosition;

    /// <summary>Gets a value indicating whether the left pointer button is down.</summary>
    public bool PointerLeftDown => _pointerLeftDown;

    /// <summary>Gets a value indicating whether the middle pointer button is down.</summary>
    public bool PointerMiddleDown => _pointerMiddleDown;

    /// <summary>Gets a value indicating whether the right pointer button is down.</summary>
    public bool PointerRightDown => _pointerRightDown;

    /// <summary>Records the current pointer button states.</summary>
    /// <param name="left">Left button state.</param>
    /// <param name="middle">Middle button state.</param>
    /// <param name="right">Right button state.</param>
    public void SetPointerButtons(bool left, bool middle, bool right)
    {
        _pointerLeftDown = left;
        _pointerMiddleDown = middle;
        _pointerRightDown = right;
    }

    /// <summary>Records the last pointer position.</summary>
    /// <param name="position">Pointer position in video-host coordinates, or null when left.</param>
    public void SetLastPointerPosition(Point? position)
    {
        _lastPointerPosition = position;
    }

    /// <summary>Clears the pointer position and all pointer button states.</summary>
    public void ClearPointerState()
    {
        _lastPointerPosition = null;
        _pointerLeftDown = false;
        _pointerMiddleDown = false;
        _pointerRightDown = false;
    }

    /// <summary>Marks fast-forward as held without starting it again.</summary>
    public void MarkFastForwardHeld()
    {
        _fastForwardHeld = true;
    }

    /// <summary>Clears the fast-forward-held latch.</summary>
    public void ClearFastForwardHeld()
    {
        _fastForwardHeld = false;
    }

    /// <summary>
    /// Accepts a key-down toggle hotkey unless the same key is already held for auto-repeat.
    /// </summary>
    /// <param name="action">Resolved hotkey action.</param>
    /// <param name="key">Pressed key.</param>
    /// <returns><see langword="true"/> when the action should run immediately.</returns>
    public bool AcceptToggleHotkey(HotkeyAction action, Key key)
    {
        if (action is HotkeyAction.Pause
            or HotkeyAction.ToggleFastForward
            or HotkeyAction.SlowMotion
            or HotkeyAction.ToggleGamegun)
        {
            return _heldToggleKeys.Add(key);
        }

        return true;
    }

    /// <summary>Releases one held toggle key.</summary>
    /// <param name="key">Released key.</param>
    public void ReleaseToggleKey(Key key)
    {
        _heldToggleKeys.Remove(key);
    }

    /// <summary>Clears all held toggle keys after focus loss.</summary>
    public void ClearHeldToggleKeys()
    {
        _heldToggleKeys.Clear();
    }

    /// <summary>Checks whether a toggle key is currently held.</summary>
    /// <param name="key">Key to query.</param>
    /// <returns><see langword="true"/> when the key is in the held-toggle set.</returns>
    public bool IsToggleKeyHeld(Key key)
    {
        return _heldToggleKeys.Contains(key);
    }

    /// <summary>Normalizes a key and resolves its bound hotkey action.</summary>
    /// <param name="profile">Input profile with hotkey bindings.</param>
    /// <param name="key">Pressed or released key.</param>
    /// <returns>The normalized key name and bound action.</returns>
    public static ResolvedHotkey ResolveKey(InputProfile profile, Key key)
    {
        string keyName = KeyNames.Normalize(key.ToString());
        return new ResolvedHotkey(keyName, HotkeyRouter.Resolve(profile, keyName));
    }

    /// <summary>
    /// Returns whether desktop gamepad navigation owns input instead of emulated pad
    /// hotkeys.
    /// </summary>
    /// <param name="hasMachine">Whether a machine is loaded.</param>
    /// <param name="quickMenuOpen">Whether the quick menu is open.</param>
    /// <param name="libraryVisible">Whether the library view is visible.</param>
    /// <param name="otherWindowActive">Whether a different desktop window is active.</param>
    /// <returns><see langword="true"/> when desktop navigation should run.</returns>
    public static bool ShouldUseDesktopGamepadNavigation(
        bool hasMachine,
        bool quickMenuOpen,
        bool libraryVisible,
        bool otherWindowActive)
    {
        return !hasMachine || quickMenuOpen || libraryVisible || otherWindowActive;
    }

    /// <summary>
    /// Returns whether a desktop gamepad action should be routed to the quick menu.
    /// </summary>
    /// <param name="quickMenuOpen">Whether the quick menu is open.</param>
    /// <param name="activeWindowIsMainWindow">Whether the main window is active.</param>
    /// <returns><see langword="true"/> when the quick menu owns the action.</returns>
    public static bool ShouldHandleQuickMenuGamepadAction(
        bool quickMenuOpen,
        bool activeWindowIsMainWindow)
    {
        return quickMenuOpen && activeWindowIsMainWindow;
    }

    /// <summary>Resolves which library control receives controller focus.</summary>
    /// <param name="gridVisible">Whether the card grid is visible.</param>
    /// <param name="listVisible">Whether the compact list is visible.</param>
    /// <param name="coverlessVisible">Whether the coverless list is visible.</param>
    /// <returns>The focus target.</returns>
    public static LibraryFocusTarget ResolveLibraryFocusTarget(
        bool gridVisible,
        bool listVisible,
        bool coverlessVisible)
    {
        return gridVisible
            ? LibraryFocusTarget.Grid
            : listVisible
                ? LibraryFocusTarget.List
                : coverlessVisible
                    ? LibraryFocusTarget.CoverlessList
                    : LibraryFocusTarget.SearchBox;
    }

    /// <summary>Processes one raw gamepad sample for desktop navigation.</summary>
    /// <param name="state">Raw platform gamepad sample.</param>
    /// <param name="timestampMilliseconds">Monotonic timestamp used for repeat timing.</param>
    /// <returns>The edge-triggered desktop action.</returns>
    public DesktopGamepadAction UpdateDesktopGamepad(
        GamepadState state,
        long timestampMilliseconds)
    {
        return _desktopGamepad.Update(state, timestampMilliseconds);
    }

    /// <summary>Clears desktop gamepad edge/repeat state.</summary>
    public void ResetDesktopGamepad()
    {
        _desktopGamepad.Reset();
    }
}
