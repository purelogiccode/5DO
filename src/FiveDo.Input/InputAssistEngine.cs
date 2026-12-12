using System;
using System.Collections.Generic;
using System.Threading;

namespace FiveDo.Input;

/// <summary>
/// Applies deterministic per-button turbo and recorded macros to live controller states.
/// </summary>
/// <remarks>
/// <para>
/// The engine runs on the emulation thread inside <see cref="InputManager.Update"/>. It
/// computes one effective state per player per emulated frame and caches it, so the
/// multiple PBUS polls inside a frame cannot advance a pulse or a macro. Frame numbers
/// come from the host; a frame that moves backwards (state load or rewind) clears all
/// runtime state.
/// </para>
/// <para>
/// When no bindings are configured the engine copies the live states unchanged, keeping
/// existing input, recordings, movies, save states, and frame hashes bit-identical.
/// </para>
/// </remarks>
public sealed class InputAssistEngine
{
    private const int FramesPerSecond = 60;
    private const int ButtonSlots = 11;

    private readonly Lock _gate = new();
    private readonly TurboRuntime[] _turbo;
    private readonly MacroRuntime[] _macros;
    private readonly ControllerState[] _previousBase = new ControllerState[PbusEncoder.MaxPorts];
    private readonly ControllerState[] _effective = new ControllerState[PbusEncoder.MaxPorts];
    private readonly uint[] _turboToggle = new uint[PbusEncoder.MaxPorts];
    private readonly long[] _turboStart = new long[PbusEncoder.MaxPorts * ButtonSlots];
    private readonly long[] _macroStart;
    private long _lastFrame = -1;
    private bool _hasResult;

    /// <summary>Initializes a new instance of the <see cref="InputAssistEngine"/> class.</summary>
    /// <param name="turboBindings">Turbo bindings from the active input profile.</param>
    /// <param name="macros">Macros from the active input profile.</param>
    public InputAssistEngine(
        IEnumerable<TurboBinding>? turboBindings,
        IEnumerable<MacroBinding>? macros)
    {
        ArgumentNullException.ThrowIfNull(turboBindings);
        ArgumentNullException.ThrowIfNull(macros);
        var turbo = new List<TurboRuntime>();
        foreach (TurboBinding source in turboBindings)
        {
            TurboBinding binding = source.Clone();
            binding.Normalize();
            if (binding.Button == ControllerButton.None)
            {
                continue;
            }

            turbo.Add(new TurboRuntime(binding));
        }

        var macroRuntimes = new List<MacroRuntime>();
        foreach (MacroBinding source in macros)
        {
            MacroBinding macro = source.Clone();
            macro.Normalize();
            if (macro.Trigger == ControllerButton.None || macro.Steps.Count == 0)
            {
                continue;
            }

            macroRuntimes.Add(new MacroRuntime(macro));
        }

        _turbo = [.. turbo];
        _macros = [.. macroRuntimes];
        _macroStart = new long[_macros.Length];
        Array.Fill(_macroStart, -1);
        Array.Fill(_turboStart, -1);
    }

    /// <summary>Gets a value indicating whether any turbo or macro binding is active.</summary>
    public bool HasBindings => _turbo.Length > 0 || _macros.Length > 0;

    /// <summary>
    /// Computes the effective controller states for one emulated frame.
    /// </summary>
    /// <param name="frame">Current emulated frame number.</param>
    /// <param name="baseStates">Live keyboard and gamepad states by player.</param>
    /// <param name="effectiveStates">
    /// Destination for the effective states. It must be at least as long as
    /// <paramref name="baseStates"/>.
    /// </param>
    public void Apply(
        long frame,
        ReadOnlySpan<ControllerState> baseStates,
        Span<ControllerState> effectiveStates)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        int players = Math.Min(baseStates.Length, PbusEncoder.MaxPorts);
        if (effectiveStates.Length < players)
        {
            throw new ArgumentException(
                "The effective-state buffer is shorter than the base-state span.",
                nameof(effectiveStates));
        }

        lock (_gate)
        {
            if (!HasBindings)
            {
                baseStates[..players].CopyTo(effectiveStates);
                return;
            }

            if (frame < _lastFrame)
            {
                ResetStateCore();
            }

            if (frame == _lastFrame && _hasResult)
            {
                _effective.AsSpan(0, players).CopyTo(effectiveStates);
                return;
            }

            for (var player = 0; player < players; player++)
            {
                ControllerState state = ApplyTurbo(player, frame, baseStates[player]);
                state = ApplyMacros(player, frame, state, baseStates[player]);
                _effective[player] = state;
                effectiveStates[player] = state;
            }

            baseStates[..players].CopyTo(_previousBase);
            _lastFrame = frame;
            _hasResult = true;
        }
    }

    /// <summary>Clears toggle, pulse, and macro runtime state.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            ResetStateCore();
        }
    }

    private void ResetStateCore()
    {
        Array.Clear(_turboToggle);
        Array.Fill(_turboStart, -1);
        Array.Fill(_macroStart, -1);
        Array.Clear(_previousBase);
        Array.Clear(_effective);
        _lastFrame = -1;
        _hasResult = false;
    }

    private ControllerState ApplyTurbo(int player, long frame, ControllerState baseState)
    {
        ControllerState state = baseState;
        foreach (TurboRuntime runtime in _turbo)
        {
            if (runtime.Player != player)
            {
                continue;
            }

            int slot = runtime.ButtonSlot;
            int index = (player * ButtonSlots) + slot;
            bool pressed = baseState.IsDown(runtime.Button);
            if (runtime.Mode == TurboMode.Hold)
            {
                if (pressed)
                {
                    if (_turboStart[index] < 0)
                    {
                        _turboStart[index] = frame;
                    }
                }
                else
                {
                    _turboStart[index] = -1;
                }
            }
            else
            {
                bool wasPressed = _previousBase[player].IsDown(runtime.Button);
                if (pressed && !wasPressed)
                {
                    uint mask = 1u << slot;
                    _turboToggle[player] ^= mask;
                    _turboStart[index] = (_turboToggle[player] & mask) != 0 ? frame : -1;
                }
            }

            long start = _turboStart[index];
            state = start < 0
                ? state.Set(runtime.Button, false)
                : state.Set(runtime.Button, IsPulseOn(frame - start, runtime.RateHz));
        }

        return state;
    }

    private ControllerState ApplyMacros(
        int player,
        long frame,
        ControllerState state,
        ControllerState baseState)
    {
        for (var macroIndex = 0; macroIndex < _macros.Length; macroIndex++)
        {
            MacroRuntime macro = _macros[macroIndex];
            if (macro.Player != player)
            {
                continue;
            }

            bool pressed = baseState.IsDown(macro.Trigger);
            bool wasPressed = _previousBase[player].IsDown(macro.Trigger);
            if (_macroStart[macroIndex] < 0)
            {
                if (pressed && !wasPressed)
                {
                    _macroStart[macroIndex] = frame;
                }
                else
                {
                    continue;
                }
            }

            long elapsed = frame - _macroStart[macroIndex];
            if (elapsed < 0 || elapsed >= macro.DurationFrames)
            {
                _macroStart[macroIndex] = -1;
                continue;
            }

            // The trigger itself never reaches the pad during playback; a step can
            // explicitly re-add it when the macro uses the same button.
            state = state.Without(macro.Mask | macro.Trigger);
            state = state.With(macro.ButtonsAt(elapsed) & macro.Mask);
        }

        return state;
    }

    private static bool IsPulseOn(long elapsedFrames, int rateHz)
    {
        // A 50% duty cycle measured against the 60 Hz field clock. Integer math keeps
        // the same frame pattern across runs and platforms.
        long phase = (elapsedFrames * rateHz) / FramesPerSecond;
        return (phase & 1) == 0;
    }

    private sealed class TurboRuntime
    {
        internal TurboRuntime(TurboBinding binding)
        {
            Player = binding.Player;
            Button = binding.Button;
            RateHz = binding.RateHz;
            Mode = binding.Mode;
            ButtonSlot = ButtonSlotOf(binding.Button);
        }

        internal int Player { get; }

        internal ControllerButton Button { get; }

        internal int RateHz { get; }

        internal TurboMode Mode { get; }

        internal int ButtonSlot { get; }
    }

    private sealed class MacroRuntime
    {
        private readonly int[] _frames;
        private readonly ControllerButton[] _buttons;

        internal MacroRuntime(MacroBinding macro)
        {
            Player = macro.Player;
            Trigger = macro.Trigger;
            DurationFrames = macro.DurationFrames;
            Mask = macro.GetButtonMask();
            _frames = new int[macro.Steps.Count];
            _buttons = new ControllerButton[macro.Steps.Count];
            for (var i = 0; i < macro.Steps.Count; i++)
            {
                _frames[i] = macro.Steps[i].Frame;
                _buttons[i] = macro.Steps[i].Buttons;
            }
        }

        internal int Player { get; }

        internal ControllerButton Trigger { get; }

        internal int DurationFrames { get; }

        internal ControllerButton Mask { get; }

        internal ControllerButton ButtonsAt(long elapsedFrames)
        {
            var low = 0;
            var high = _frames.Length - 1;
            var found = -1;
            while (low <= high)
            {
                int middle = low + ((high - low) / 2);
                if (_frames[middle] <= elapsedFrames)
                {
                    found = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return found < 0 ? ControllerButton.None : _buttons[found];
        }
    }

    private static int ButtonSlotOf(ControllerButton button)
    {
        return button switch
        {
            ControllerButton.A => 0,
            ControllerButton.B => 1,
            ControllerButton.C => 2,
            ControllerButton.P => 3,
            ControllerButton.X => 4,
            ControllerButton.L => 5,
            ControllerButton.R => 6,
            ControllerButton.Up => 7,
            ControllerButton.Down => 8,
            ControllerButton.Left => 9,
            ControllerButton.Right => 10,
            _ => 0,
        };
    }
}
