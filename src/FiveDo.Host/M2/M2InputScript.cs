using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FiveDo.Input;
using FiveDo.M2;

namespace FiveDo.Host.M2;

/// <summary>One state change in a scripted 3DO M2 input sequence.</summary>
/// <param name="Frame">Zero-based rendered frame index from which the state applies.</param>
/// <param name="State">Complete M2 input snapshot from that frame onward.</param>
public readonly record struct M2InputScriptEntry(int Frame, M2InputState State);

/// <summary>
/// Parses 3DO M2 input scripts for headless runs.
/// </summary>
/// <remarks>
/// <para>Each non-comment line is <c>frame [actions] [pointer tokens]</c>, for example:</para>
/// <code>
/// # frame [actions] [@lightgun x y [trigger,reload,aimup]] [@mouse dx dy [left,middle,right,shift]]
/// 0        None
/// 120      Start
/// 180      Start,A
/// 240      None @lightgun 320 120 trigger
/// 300      @stick 512 256 512 fire
/// </code>
/// <para>
/// Frames may be decimal or <c>0x</c>-prefixed. Action names are case-insensitive and
/// separated by commas, plus signs, or vertical bars; aliases are <c>Up/Down/Left/Right</c>
/// for stick directions, <c>Fire</c> for <c>Trigger</c>, and <c>Select</c> for
/// <c>Coin</c>. <c>None</c> (or an empty action list) releases every action. Each entry
/// replaces the complete input snapshot from its frame until the next entry, so pad and
/// pointer state persist exactly like the 3DO input script format.
/// </para>
/// <para>
/// Pointer tokens may be combined: <c>@lightgun x y [flags]</c> sets the player light-gun
/// coordinates and optional <c>trigger,reload,aimup</c> flags; <c>@mouse dx dy [flags]</c>
/// sets deltas and optional <c>left,middle,right,shift</c> buttons; <c>@stick x y z
/// [flags]</c> and <c>@wheel x y z [flags]</c> set ten-bit axes and optional
/// <c>fire,a,b,c,up,down,left,right,play,stop,leftshift,rightshift</c> buttons.
/// </para>
/// </remarks>
public static class M2InputScript
{
    private static readonly Dictionary<string, M2InputAction> ActionAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["StickUp"] = M2InputAction.StickUp,
            ["Up"] = M2InputAction.StickUp,
            ["StickDown"] = M2InputAction.StickDown,
            ["Down"] = M2InputAction.StickDown,
            ["StickLeft"] = M2InputAction.StickLeft,
            ["Left"] = M2InputAction.StickLeft,
            ["StickRight"] = M2InputAction.StickRight,
            ["Right"] = M2InputAction.StickRight,
            ["A"] = M2InputAction.A,
            ["B"] = M2InputAction.B,
            ["C"] = M2InputAction.C,
            ["D"] = M2InputAction.D,
            ["E"] = M2InputAction.E,
            ["F"] = M2InputAction.F,
            ["Trigger"] = M2InputAction.Trigger,
            ["Fire"] = M2InputAction.Trigger,
            ["Start"] = M2InputAction.Start,
            ["Coin"] = M2InputAction.Coin,
            ["Select"] = M2InputAction.Coin,
            ["Service"] = M2InputAction.Service,
            ["Service2"] = M2InputAction.Service2,
            ["Service3"] = M2InputAction.Service3,
            ["AimUp"] = M2InputAction.AimUp,
            ["Aim"] = M2InputAction.AimUp,
            ["Reload"] = M2InputAction.Reload,
        };

    /// <summary>Parses script text into frame-ordered entries.</summary>
    /// <param name="text">Script text.</param>
    /// <returns>Entries sorted by frame; duplicate frames keep the last entry.</returns>
    /// <exception cref="FormatException">Thrown when a line is malformed.</exception>
    public static IReadOnlyList<M2InputScriptEntry> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var entries = new List<M2InputScriptEntry>();
        int lineNumber = 0;
        foreach (string rawLine in text.Split('\n'))
        {
            lineNumber++;
            string line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                continue;
            }

            if (!TryParseFrame(tokens[0], out int frame))
            {
                throw new FormatException($"Line {lineNumber}: invalid frame '{tokens[0]}'.");
            }

            int pointerIndex = FindPointerToken(tokens);
            int actionEnd = pointerIndex < 0 ? tokens.Length : pointerIndex;
            M2InputState state = ParseActions(tokens, 1, actionEnd, lineNumber);
            if (pointerIndex >= 0)
            {
                state = ParsePointers(tokens, pointerIndex, state, lineNumber);
            }

            entries.Add(new M2InputScriptEntry(frame, state));
        }

        entries.Sort(static (left, right) => left.Frame.CompareTo(right.Frame));
        return Coalesce(entries);
    }

    /// <summary>Loads and parses a script file.</summary>
    /// <param name="path">Script path.</param>
    /// <returns>Entries sorted by frame.</returns>
    public static IReadOnlyList<M2InputScriptEntry> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path));
    }

    /// <summary>Shifts script frame numbers by a base frame.</summary>
    /// <param name="entries">Source entries.</param>
    /// <param name="baseFrame">Frame index at the start of the run.</param>
    /// <returns>A new frame-ordered entry list.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="baseFrame"/> is negative.</exception>
    public static IReadOnlyList<M2InputScriptEntry> Offset(
        IReadOnlyList<M2InputScriptEntry> entries,
        long baseFrame)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(baseFrame);
        var result = new M2InputScriptEntry[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            int frame = checked((int)(entries[i].Frame + baseFrame));
            result[i] = new M2InputScriptEntry(frame, entries[i].State);
        }

        return result;
    }

    /// <summary>Evaluates the active input snapshot for a rendered frame.</summary>
    /// <param name="entries">Frame-ordered script entries.</param>
    /// <param name="frame">Zero-based rendered frame index.</param>
    /// <param name="dipSwitches">Board DIP switch byte applied to every snapshot.</param>
    /// <returns>The active input state, or an idle state before the first entry.</returns>
    public static M2InputState Evaluate(
        IReadOnlyList<M2InputScriptEntry> entries,
        long frame,
        byte dipSwitches)
    {
        ArgumentNullException.ThrowIfNull(entries);
        int low = 0;
        int high = entries.Count - 1;
        int found = -1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (entries[middle].Frame <= frame)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        M2InputState state = found >= 0 ? entries[found].State : M2InputState.Empty;
        return state with { DipSwitches = dipSwitches };
    }

    private static int FindPointerToken(string[] tokens)
    {
        for (int i = 1; i < tokens.Length; i++)
        {
            if (tokens[i].StartsWith('@'))
            {
                return i;
            }
        }

        return -1;
    }

    private static M2InputState ParseActions(string[] tokens, int start, int end, int lineNumber)
    {
        var actions = new HashSet<M2InputAction>();
        for (int i = start; i < end; i++)
        {
            string[] names = tokens[i].Split([',', '+', '|'], StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in names)
            {
                string name = raw.Trim();
                if (string.Equals(name, "None", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!ActionAliases.TryGetValue(name, out M2InputAction action))
                {
                    throw new FormatException($"Line {lineNumber}: unknown M2 input action '{raw}'.");
                }

                actions.Add(action);
            }
        }

        int stickX = (actions.Contains(M2InputAction.StickRight) ? 1 : 0)
            - (actions.Contains(M2InputAction.StickLeft) ? 1 : 0);
        int stickY = (actions.Contains(M2InputAction.StickDown) ? 1 : 0)
            - (actions.Contains(M2InputAction.StickUp) ? 1 : 0);
        ushort buttons = 0;
        if (actions.Contains(M2InputAction.A))
        {
            buttons |= 1 << 0;
        }

        if (actions.Contains(M2InputAction.B))
        {
            buttons |= 1 << 1;
        }

        if (actions.Contains(M2InputAction.C))
        {
            buttons |= 1 << 2;
        }

        if (actions.Contains(M2InputAction.D))
        {
            buttons |= 1 << 3;
        }

        if (actions.Contains(M2InputAction.E))
        {
            buttons |= 1 << 4;
        }

        if (actions.Contains(M2InputAction.F))
        {
            buttons |= 1 << 5;
        }

        bool trigger = actions.Contains(M2InputAction.Trigger);
        if (trigger)
        {
            buttons |= 1 << 6;
        }

        return new M2InputState
        {
            Service = actions.Contains(M2InputAction.Service),
            Service2 = actions.Contains(M2InputAction.Service2),
            Service3 = actions.Contains(M2InputAction.Service3),
            CoinMask = actions.Contains(M2InputAction.Coin) ? (byte)0x01 : (byte)0x00,
            StartMask = actions.Contains(M2InputAction.Start) ? (byte)0x01 : (byte)0x00,
            Player1 = new M2PlayerInput
            {
                StickX = (sbyte)stickX,
                StickY = (sbyte)stickY,
                Buttons = buttons,
                Trigger = trigger,
                Reload = actions.Contains(M2InputAction.Reload),
                AimUp = actions.Contains(M2InputAction.AimUp),
            },
        };
    }

    private static M2InputState ParsePointers(string[] tokens, int start, M2InputState state, int lineNumber)
    {
        int index = start;
        while (index < tokens.Length)
        {
            string kind = tokens[index];
            if (!kind.StartsWith('@'))
            {
                throw new FormatException($"Line {lineNumber}: unexpected token '{kind}' after pointer state.");
            }

            string name = kind[1..].ToLowerInvariant();
            switch (name)
            {
                case "lightgun":
                case "gun":
                    {
                        (int x, int y) = ReadInts(tokens, index + 1, 2, lineNumber);
                        index += 3;
                        string? flags = PeekFlags(tokens, index);
                        if (flags is not null)
                        {
                            index++;
                        }

                        bool trigger = state.Player1.Trigger || HasFlag(flags, "trigger") || HasFlag(flags, "fire");
                        bool reload = state.Player1.Reload || HasFlag(flags, "reload");
                        bool aimUp = state.Player1.AimUp || HasFlag(flags, "aimup");
                        ushort buttons = state.Player1.Buttons;
                        if (trigger)
                        {
                            buttons |= 1 << 6;
                        }

                        state = state with
                        {
                            Player1 = state.Player1 with
                            {
                                GunX = (ushort)Math.Clamp(x, 0, ushort.MaxValue),
                                GunY = (ushort)Math.Clamp(y, 0, ushort.MaxValue),
                                Trigger = trigger,
                                Reload = reload,
                                AimUp = aimUp,
                                Buttons = buttons,
                            },
                            LightGun = new M2LightGunInput
                            {
                                Buttons = trigger ? M2LightGunInput.ButtonTrigger : 0u,
                                Counter = PbusChainEncoder.LightgunCounter(x, y) & 0x000F_FFFFu,
                                LinePulseCount = trigger ? (byte)1 : (byte)0,
                            },
                        };
                        break;
                    }

                case "mouse":
                    {
                        (int dx, int dy) = ReadInts(tokens, index + 1, 2, lineNumber);
                        index += 3;
                        string? flags = PeekFlags(tokens, index);
                        if (flags is not null)
                        {
                            index++;
                        }

                        byte buttons = 0;
                        if (HasFlag(flags, "left"))
                        {
                            buttons |= M2MouseInput.ButtonLeft;
                        }

                        if (HasFlag(flags, "middle"))
                        {
                            buttons |= M2MouseInput.ButtonMiddle;
                        }

                        if (HasFlag(flags, "right"))
                        {
                            buttons |= M2MouseInput.ButtonRight;
                        }

                        if (HasFlag(flags, "shift"))
                        {
                            buttons |= M2MouseInput.ButtonShift;
                        }

                        state = state with
                        {
                            Mouse = new M2MouseInput
                            {
                                DeltaX = (short)Math.Clamp(dx, -512, 511),
                                DeltaY = (short)Math.Clamp(dy, -512, 511),
                                Buttons = buttons,
                            },
                        };
                        break;
                    }

                case "stick":
                case "wheel":
                    {
                        (int x, int y, int z) = ReadThreeInts(tokens, index + 1, lineNumber);
                        index += 4;
                        string? flags = PeekFlags(tokens, index);
                        if (flags is not null)
                        {
                            index++;
                        }

                        var stick = new M2StickInput
                        {
                            X = (ushort)Math.Clamp(x, 0, 1023),
                            Y = (ushort)Math.Clamp(y, 0, 1023),
                            Z = (ushort)Math.Clamp(z, 0, 1023),
                            Buttons = ParseStickButtons(flags),
                        };
                        state = string.Equals(name, "stick", StringComparison.Ordinal)
                            ? state with { AnalogStick = stick }
                            : state with { SteeringWheel = stick };
                        break;
                    }

                default:
                    throw new FormatException($"Line {lineNumber}: unknown M2 pointer token '{kind}'.");
            }
        }

        return state;
    }

    private static string? PeekFlags(string[] tokens, int index)
    {
        return index < tokens.Length && !tokens[index].StartsWith('@') ? tokens[index] : null;
    }

    private static bool HasFlag(string? flags, string name)
    {
        if (string.IsNullOrWhiteSpace(flags))
        {
            return false;
        }

        foreach (string raw in flags.Split([',', '+', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(raw.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static uint ParseStickButtons(string? flags)
    {
        uint buttons = 0;
        if (string.IsNullOrWhiteSpace(flags))
        {
            return buttons;
        }

        foreach (string raw in flags.Split([',', '+', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            string name = raw.Trim();
            if (string.Equals(name, "None", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.Equals(name, "fire", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonFire;
            }
            else if (string.Equals(name, "a", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonA;
            }
            else if (string.Equals(name, "b", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonB;
            }
            else if (string.Equals(name, "c", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonC;
            }
            else if (string.Equals(name, "up", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonUp;
            }
            else if (string.Equals(name, "down", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonDown;
            }
            else if (string.Equals(name, "left", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonLeft;
            }
            else if (string.Equals(name, "right", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonRight;
            }
            else if (string.Equals(name, "play", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonPlay;
            }
            else if (string.Equals(name, "stop", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonStop;
            }
            else if (string.Equals(name, "leftshift", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonLeftShift;
            }
            else if (string.Equals(name, "rightshift", StringComparison.OrdinalIgnoreCase))
            {
                buttons |= M2StickInput.ButtonRightShift;
            }
        }

        return buttons;
    }

    private static (int X, int Y) ReadInts(string[] tokens, int start, int count, int lineNumber)
    {
        if (start + count > tokens.Length)
        {
            throw new FormatException($"Line {lineNumber}: pointer token needs {count} coordinates.");
        }

        return (ParseCoordinate(tokens[start], lineNumber), ParseCoordinate(tokens[start + 1], lineNumber));
    }

    private static (int X, int Y, int Z) ReadThreeInts(string[] tokens, int start, int lineNumber)
    {
        if (start + 3 > tokens.Length)
        {
            throw new FormatException($"Line {lineNumber}: stick/wheel token needs x, y, and z axes.");
        }

        return (
            ParseCoordinate(tokens[start], lineNumber),
            ParseCoordinate(tokens[start + 1], lineNumber),
            ParseCoordinate(tokens[start + 2], lineNumber));
    }

    private static int ParseCoordinate(string token, int lineNumber)
    {
        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            throw new FormatException($"Line {lineNumber}: invalid coordinate '{token}'.");
        }

        return value;
    }

    private static bool TryParseFrame(string token, out int frame)
    {
        if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(
                token[2..],
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out frame);
        }

        return int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out frame);
    }

    private static List<M2InputScriptEntry> Coalesce(List<M2InputScriptEntry> entries)
    {
        var result = new List<M2InputScriptEntry>(entries.Count);
        foreach (M2InputScriptEntry entry in entries)
        {
            if (entry.Frame < 0)
            {
                throw new FormatException("M2 input script frames must not be negative.");
            }

            if (result.Count > 0 && result[^1].Frame == entry.Frame)
            {
                result[^1] = entry;
            }
            else
            {
                result.Add(entry);
            }
        }

        return result;
    }
}
