namespace FiveDo.Frontend.Avalonia;

/// <summary>The action selected by an Escape press in the desktop shell.</summary>
internal enum EscapeAction
{
    /// <summary>The press has no action in the current state.</summary>
    None,

    /// <summary>Exit fullscreen (when active) and pause the running game.</summary>
    PauseGame,

    /// <summary>Stop the paused game and return to the game library.</summary>
    StopGameAndShowLibrary,

    /// <summary>Close the application.</summary>
    QuitApplication,
}

/// <summary>
/// Tracks the three-step Escape shortcut used by the desktop shell: the first press
/// pauses emulation, the second stops the game and opens the library, and the third
/// closes the application.
/// </summary>
/// <remarks>
/// The policy is disarmed whenever emulation resumes, emulation stops through a
/// non-Escape action, or the window loses focus so a later Escape always starts the
/// sequence again instead of closing the shell by surprise.
/// </remarks>
internal sealed class EscapeQuitPolicy
{
    private int _step;

    /// <summary>Gets a value indicating whether an Escape sequence is in progress.</summary>
    public bool IsArmed => _step > 0;

    /// <summary>Clears the armed state so the next Escape starts the sequence again.</summary>
    internal void Disarm()
    {
        _step = 0;
    }

    /// <summary>Applies an Escape press to the three-step pause/stop/quit sequence.</summary>
    /// <param name="running">Whether emulation is currently running.</param>
    /// <param name="libraryVisible">Whether the game library view is currently shown.</param>
    /// <returns>The action to perform for this press.</returns>
    internal EscapeAction Next(bool running, bool libraryVisible)
    {
        if (libraryVisible)
        {
            if (_step == 2)
            {
                _step = 0;
                return EscapeAction.QuitApplication;
            }

            return EscapeAction.None;
        }

        if (running)
        {
            _step = 1;
            return EscapeAction.PauseGame;
        }

        switch (_step)
        {
            case 1:
                _step = 2;
                return EscapeAction.StopGameAndShowLibrary;
            case 2:
                // The stop request is still running; do not quit before the library opens.
                return EscapeAction.None;
            default:
                _step = 1;
                return EscapeAction.PauseGame;
        }
    }
}
