using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using FiveDo.Input;

namespace FiveDo.Tas;

/// <summary>
/// An editable input timeline that covers every controller port and can be exported from
/// and applied to a movie.
/// </summary>
/// <remarks>
/// The timeline stores state changes rather than one entry per frame. Entries are sorted
/// by frame and then by player, duplicate frame/player pairs keep the last value, and
/// consecutive identical states are coalesced per player. Applying the timeline rewrites
/// only the ports that have timeline entries and preserves every other controller slot
/// and the embedded starting state. Player 1 entries are written without a port token;
/// other players use the <c>@pN</c> input-script syntax.
/// </remarks>
public sealed class InputTimeline
{
    private readonly InputScriptEntry[] _entries;

    /// <summary>Initializes a timeline.</summary>
    /// <param name="entries">State changes, in any order.</param>
    /// <param name="frameCount">Number of frames the timeline covers.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// Thrown when an entry contains pointer-device state, which timelines cannot edit.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the frame count, an entry frame, or an entry player is invalid.
    /// </exception>
    public InputTimeline(IEnumerable<InputScriptEntry> entries, int frameCount)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        _entries = Normalize(entries, frameCount);
        FrameCount = frameCount;
    }

    /// <summary>Gets the timeline length in frames.</summary>
    public int FrameCount { get; }

    /// <summary>Gets the coalesced state changes, ordered by frame then player.</summary>
    public IReadOnlyList<InputScriptEntry> Entries => _entries;

    /// <summary>Extracts every player's state changes from a movie.</summary>
    /// <param name="movie">Source movie.</param>
    /// <returns>A timeline covering the movie's frames.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="movie"/> is null.</exception>
    public static InputTimeline FromMovie(Movie movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var entries = new List<InputScriptEntry>();
        var previous = new ControllerState[PbusEncoder.MaxControllers];
        for (var frame = 0; frame < movie.FrameCount; frame++)
        {
            ControllerState[] states = movie.GetControllers(frame);
            for (var player = 0; player < PbusEncoder.MaxControllers; player++)
            {
                ControllerState state = states[player];
                if (state != previous[player] || (player == 0 && frame == 0))
                {
                    entries.Add(new InputScriptEntry(frame, state, default, player));
                }

                previous[player] = state;
            }
        }

        return new InputTimeline(entries, movie.FrameCount);
    }

    /// <summary>Parses an input-script document as a timeline.</summary>
    /// <param name="text">Input-script text.</param>
    /// <param name="frameCount">Number of frames the timeline covers.</param>
    /// <returns>The parsed timeline.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    /// <exception cref="FormatException">
    /// Thrown when the script is malformed or contains pointer-device tokens.
    /// </exception>
    public static InputTimeline Parse(string text, int frameCount)
    {
        ArgumentNullException.ThrowIfNull(text);
        IReadOnlyList<InputScriptEntry> entries = InputScript.Parse(text);
        foreach (InputScriptEntry entry in entries)
        {
            if (entry.PointerState != InputScriptPointer.Empty)
            {
                throw new FormatException(
                    "Input timelines support controller buttons only; pointer device entries are not supported.");
            }
        }

        return new InputTimeline(entries, frameCount);
    }

    /// <summary>Loads an input-script document as a timeline.</summary>
    /// <param name="path">Script path.</param>
    /// <param name="frameCount">Number of frames the timeline covers.</param>
    /// <returns>The parsed timeline.</returns>
    /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
    /// <exception cref="FormatException">Thrown when the script is malformed.</exception>
    public static InputTimeline Load(string path, int frameCount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Parse(File.ReadAllText(path), frameCount);
    }

    /// <summary>Returns a copy with a player-1 state change at a frame.</summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <param name="state">Controller state active from this frame until the next change.</param>
    /// <returns>A new timeline.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the frame is outside the timeline.</exception>
    public InputTimeline WithFrame(int frame, ControllerState state)
    {
        return WithFrame(frame, player: 0, state);
    }

    /// <summary>Returns a copy with a state change for a player at a frame.</summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <param name="player">Zero-based player index, 0-5.</param>
    /// <param name="state">Controller state active from this frame until the next change.</param>
    /// <returns>A new timeline.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the frame or player is outside the timeline.
    /// </exception>
    public InputTimeline WithFrame(int frame, int player, ControllerState state)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxControllers);
        var entries = new List<InputScriptEntry>(_entries.Length + 1);
        var replaced = false;
        foreach (InputScriptEntry entry in _entries)
        {
            if (entry.Frame == frame && entry.Player == player)
            {
                entries.Add(new InputScriptEntry(frame, state, default, player));
                replaced = true;
            }
            else
            {
                entries.Add(entry);
            }
        }

        if (!replaced)
        {
            entries.Add(new InputScriptEntry(frame, state, default, player));
        }

        return new InputTimeline(entries, FrameCount);
    }

    /// <summary>Returns a copy with one button set or cleared on one frame.</summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <param name="button">Button to change.</param>
    /// <param name="pressed">Whether the button is held.</param>
    /// <returns>A new timeline.</returns>
    public InputTimeline WithButton(int frame, ControllerButton button, bool pressed)
    {
        return WithButton(frame, player: 0, button, pressed);
    }

    /// <summary>
    /// Returns a copy with one player's button set or cleared in the state change at a
    /// frame.
    /// </summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <param name="player">Zero-based player index, 0-5.</param>
    /// <param name="button">Button to change.</param>
    /// <param name="pressed">Whether the button is held.</param>
    /// <returns>A new timeline.</returns>
    public InputTimeline WithButton(
        int frame,
        int player,
        ControllerButton button,
        bool pressed)
    {
        ControllerState state = StateAt(frame, player);
        return WithFrame(frame, player, state.Set(button, pressed));
    }

    /// <summary>Returns a shortened copy.</summary>
    /// <param name="frameCount">New length, 0 through the current length.</param>
    /// <returns>A new timeline.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the count is outside the timeline.</exception>
    public InputTimeline Trim(int frameCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frameCount, FrameCount);
        return new InputTimeline(_entries, frameCount);
    }

    /// <summary>Gets the player-1 controller state active on a frame.</summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <returns>The active state, or an empty state before the first entry.</returns>
    public ControllerState StateAt(int frame)
    {
        return StateAt(frame, player: 0);
    }

    /// <summary>Gets one player's controller state active on a frame.</summary>
    /// <param name="frame">Zero-based frame.</param>
    /// <param name="player">Zero-based player index, 0-5.</param>
    /// <returns>The active state, or an empty state before the first entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when the frame is negative or the player is outside 0-5.
    /// </exception>
    public ControllerState StateAt(int frame, int player)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxControllers);
        ControllerState state = default;
        foreach (InputScriptEntry entry in _entries)
        {
            if (entry.Frame > frame)
            {
                break;
            }

            if (entry.Player == player)
            {
                state = entry.State;
            }
        }

        return state;
    }

    /// <summary>Applies the timeline to the movie's tracked players.</summary>
    /// <param name="movie">
    /// Source movie; its state, header metadata, and any untracked players are kept.
    /// </param>
    /// <returns>A movie with rewritten packets and cleared completion evidence.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="movie"/> is null.</exception>
    public Movie ApplyTo(Movie movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var tracked = new bool[PbusEncoder.MaxControllers];
        foreach (InputScriptEntry entry in _entries)
        {
            tracked[entry.Player] = true;
        }

        var current = new ControllerState[PbusEncoder.MaxControllers];
        var frames = new List<byte[]>(movie.FrameCount);
        var entryIndex = 0;
        for (var frame = 0; frame < movie.FrameCount; frame++)
        {
            while (entryIndex < _entries.Length && _entries[entryIndex].Frame <= frame)
            {
                InputScriptEntry entry = _entries[entryIndex];
                current[entry.Player] = entry.State;
                entryIndex++;
            }

            frames.Add(PbusPacketEditor.SetTrackedControllers(
                movie.Frames[frame],
                current,
                tracked));
        }

        MovieHeader header = movie.Header with
        {
            FrameCount = frames.Count,
            EmulatedFrames = null,
            FinalFrameHash = null,
            FinalProgramCounter = null,
            FinalStateHash = null,
            HasState = movie.HasState,
        };
        return new Movie(header, frames, movie.State);
    }

    /// <summary>Formats every player's changes as an input-script document.</summary>
    /// <returns>A UTF-8 text document using the normal frame/buttons syntax.</returns>
    public string ToScript()
    {
        return ToScript(player: null);
    }

    /// <summary>Formats one player's changes as an input-script document.</summary>
    /// <param name="player">Zero-based player index, 0-5.</param>
    /// <returns>A UTF-8 text document for that player.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the player is outside 0-5.</exception>
    public string ToScript(int player)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxControllers);
        return ToScript((int?)player);
    }

    /// <summary>Writes every player's changes to a script file, creating its directory when needed.</summary>
    /// <param name="path">Destination path.</param>
    /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
    public void Save(string path)
    {
        Save(path, player: null);
    }

    /// <summary>Writes one player's changes to a script file.</summary>
    /// <param name="path">Destination path.</param>
    /// <param name="player">Zero-based player index, 0-5.</param>
    /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the player is outside 0-5.</exception>
    public void Save(string path, int player)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(player);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(player, PbusEncoder.MaxControllers);
        Save(path, (int?)player);
    }

    private string ToScript(int? player)
    {
        var text = new StringBuilder();
        text.AppendLine("# 5DO input timeline");
        text.AppendLine("# frame [@pN] buttons");
        foreach (InputScriptEntry entry in _entries)
        {
            if (player is { } selected && entry.Player != selected)
            {
                continue;
            }

            text.Append(entry.Frame.ToString(CultureInfo.InvariantCulture));
            text.Append(' ');
            if (entry.Player > 0)
            {
                text.Append("@p");
                text.Append((entry.Player + 1).ToString(CultureInfo.InvariantCulture));
                text.Append(' ');
            }

            text.AppendLine(InputRecorder.FormatButtons(entry.State.Buttons));
        }

        return text.ToString();
    }

    private void Save(string path, int? player)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, ToScript(player));
    }

    private static InputScriptEntry[] Normalize(IEnumerable<InputScriptEntry> entries, int frameCount)
    {
        var byKey = new SortedDictionary<(int Frame, int Player), ControllerState>();
        foreach (InputScriptEntry entry in entries)
        {
            if (entry.PointerState != InputScriptPointer.Empty)
            {
                throw new ArgumentException(
                    "Input timelines support controller buttons only; pointer device entries are not supported.",
                    nameof(entries));
            }

            if (entry.Frame < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(entries),
                    entry.Frame,
                    "A timeline entry frame cannot be negative.");
            }

            if (entry.Player is < 0 or >= PbusEncoder.MaxControllers)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(entries),
                    entry.Player,
                    $"A timeline player must be 0-{PbusEncoder.MaxControllers - 1}.");
            }

            if (entry.Frame >= frameCount)
            {
                continue;
            }

            byKey[(entry.Frame, entry.Player)] = entry.State;
        }

        var previous = new ControllerState[PbusEncoder.MaxControllers];
        var seen = new bool[PbusEncoder.MaxControllers];
        var result = new List<InputScriptEntry>(byKey.Count);
        foreach (KeyValuePair<(int Frame, int Player), ControllerState> pair in byKey)
        {
            var player = pair.Key.Player;
            if (seen[player] && pair.Value == previous[player])
            {
                continue;
            }

            result.Add(new InputScriptEntry(pair.Key.Frame, pair.Value, default, player));
            previous[player] = pair.Value;
            seen[player] = true;
        }

        return [.. result];
    }
}
