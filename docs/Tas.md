# TAS Movies

5DO movies (`.5domovie`) are deterministic input recordings for tool-assisted
speedruns, regression evidence, and bug reports. A movie stores the exact PBUS
packet sampled for every emulated frame plus an optional starting save state and a
JSON metadata header.

This is the TAS increment (UX-06), with the UX-29 scripting and timeline increment. It
covers the movie container, record/replay/verify, branching, CLI commands, desktop shell
controls, a per-frame movie editor, deterministic Lua input authoring, and an editable
input timeline (CLI and desktop). Input display is shown in the status bar while a movie
plays. A separate lag counter remains inapplicable because 3DO input is sampled every
frame.

## 1. Why per-frame PBUS packets

The 3DO polls the controller chain once per frame at the V1 line. Recording the raw
PBUS bytes instead of decoded buttons means the format works unchanged for joypads,
flightsticks, mice, lightguns, and the Orbatak trackball when those devices land.
It also avoids any lossy interpretation: playback returns exactly what the machine
saw.

`FiveDo.Tas.Movie` exposes decoded player states through
`FiveDo.Input.PbusDecoder` for the status bar and tools. Disconnected slots decode as
empty states.

## 2. File format

The container is versioned and checksummed. All integers are little-endian.

| Offset | Size | Field |
|---:|---:|---|
| 0 | 8 | magic `5DOMOVIE` |
| 8 | 4 | format version (`1`) |
| 12 | 4 | JSON header length |
| 16 | 8 | compressed input payload length |
| 24 | 8 | uncompressed input payload length |
| 32 | 8 | embedded state length (0 when absent) |
| 40 | 4 | header CRC-32 |
| 44 | 4 | compressed payload CRC-32 |
| 48 | 4 | state CRC-32 |
| 52 | ... | UTF-8 JSON header |
| ... | ... | Brotli-compressed input payload |
| ... | ... | optional raw save state |

The input payload is:

```
int32  frame count
repeat frame count times:
  uint16 packet length
  byte[] packet bytes
```

The JSON header records:

- `formatVersion`, `emulatorVersion`, and `createdUtc`
- `gameName`, `gameId`, `discHash`, `patchSetHash`, and the disc file name only
- primary BIOS MD5 and display name
- `startFrame`, `frameCount`, and `endFrame`
- final frame hash, final ARM program counter, and final state hash
- `hasState` and the emulation options active during recording

A movie is rejected when its magic, version, CRC, lengths, frame count, or trailing
data are inconsistent. Version 1 is the only format this build writes; older
versions remain readable through `MovieFormat.MinSupportedVersion`.

The embedded state is optional. A movie with a state can be replayed without a BIOS
as long as the game's CD data is not required. A movie without a state needs the
same BIOS and disc used for recording. The header's `discHash`/`biosMd5` are
compared and reported when they differ, and a recorded `patchSetHash` must match the
active in-memory patch set in `movie verify`; verification ultimately relies on the
recorded frame/PC/state evidence.

## 3. Determinism contract

A movie verifies only when all of these match the recorded header and at least one
completion checkpoint is present:

- the number of played frames
- the final assembled frame hash (`FiveDo.Video.FrameHasher`)
- the final ARM program counter
- the final deterministic state hash, when one was recorded

A movie without any recorded completion evidence (for example a branch or trim result
that has not been re-recorded yet) fails verification with `movie has no recorded
completion evidence` instead of reporting a false pass.

The state hash uses the same FNV-1a contract as the CLI checkpoint/state hash. State
hashes include the PBUS queue, so a tampered input frame changes the evidence even
when a synthetic test program does not read input.

Movies are sensitive to the same settings as save states: ARM timing, CLIO timer
mode, CEL timing, CD timing/speed, CPU clock, fix mask, random seed, high-resolution
mode, and any per-game overrides. The header records these options and
`movie verify` prints differences as warnings. For bit-identical verification, use
the same BIOS, disc, 5DO version, and options.

3DO hardware polls input every frame; there is no input-lag window to count. A
separate lag counter is therefore not meaningful for this console, and the status
bar shows the current frame and player-1 buttons instead.

## 4. CLI

### Record

```powershell
5do movie record "game.chd" --bios bios/panafz1.bin --frames 6000 --out run.5domovie
```

`movie record` forwards every normal `run` option, including `--input-script`,
`--state-in`, `--profile`, `--cd-speed`, and `--cheats`. The disc path may be positional
or `--disc`. The starting state is embedded unless `--movie-no-state` is supplied. To
record a branch from a save state, pass the disc (and BIOS) the state was saved with:

```powershell
5do movie record "game.chd" --state-in run.state --bios bios/panafz1.bin `
    --frames 1200 --out branch.5domovie
```

A state saved from a disc session needs that disc again; without it the recording runs
against an empty drive and will not verify.

### Play

```powershell
5do movie play run.5domovie
5do movie play run.5domovie --disc "game.chd" --bios bios/panafz1.bin
```

If the movie has an embedded state, it is loaded before playback. If `--frames` is
omitted, the whole movie plays; a shorter `--frames` plays a prefix. A movie recorded
from a disc needs that image again: playback looks for the recorded file name next to
the movie and in the current directory, then asks for `--disc`. The recorded BIOS is
matched by MD5 in the default BIOS folders, so `--bios` is only needed when the image
is elsewhere.

### Verify

```powershell
5do movie verify run.5domovie --json
5do movie verify run.5domovie --disc "game.chd" --bios bios/panafz1.bin --json
```

Verification replays every frame and exits with code `2` when the recorded evidence
does not match. The movie stores the emulated frame span, so a frame boundary without a
V1 input sample no longer shifts the frame count by one. `run --json` reports
`moviePath`, `movieFrames`, `movieVerification` (`pass`/`fail`), and `movieFailures`.

### Inspect

```powershell
5do movie info run.5domovie
5do movie info run.5domovie --json
```

`info` loads and validates the movie file without starting the emulator. It reports the
format, game/disc/BIOS metadata, frame range, hashes, state size, options, and file size.

### Branch and trim

```powershell
5do movie branch run.5domovie --frame 1200 --out branch.5domovie
```

`branch` keeps frames before the requested frame, clears the old completion
evidence and emulated-frame span, and preserves the starting state. The result can be
extended with a new recording and then verified; verifying an unextended branch fails
with the missing-evidence message above. `trim` is an alias.

### Direct `run` options

The same features are available on `run` for scripted experiments:

```powershell
5do run "game.chd" --bios bios/panafz1.bin --movie-record out.5domovie
5do run --movie-play out.5domovie --movie-verify --json
```

`--movie-play` cannot be combined with `--input-script` or `--autopilot`.

## 5. Desktop shell

**Tools > Record Movie...** asks for a destination, captures the current
machine state, and records from the next frame. The saved header includes the emulated
frame span as well as the packet count, and stopping before any frame is recorded cancels
the recording instead of writing an empty movie. **Tools > Play Movie...** loads a movie,
restores its embedded state when present, and starts playback. It warns when the movie was
recorded for a different disc/game, BIOS, or patch set. **Tools > Stop Movie** finishes a
recording or detaches playback. Stopping emulation or closing the window also finalizes an
active recording; detaching and completion evidence capture happen in one paused core
transaction so the evidence matches the last recorded frame.

While a movie plays, the status bar shows `Movie <played>/<span>` and the current
player-1 buttons. Playback pauses automatically after the recorded emulated frame span
(not just the packet count). When completion evidence is present, the desktop verifies the
final frame hash, ARM PC, state hash, and patch set on finish and reports verified or a
mismatch; branch movies without evidence finish as unverified.

## 6. Legal and preservation notes

Movies contain input data, a save state, and metadata. They do not contain BIOS
ROMs, disc images, or copyrighted game assets. A save state can contain guest RAM
and VRAM from the user's own session; treat movies as user data and do not publish
them without the same care as screenshots or save states.

## 7. Current limits

- Lua input scripts emit player-1 button entries; multi-player authoring uses the
  `@pN` input-script token, the input recorder, or the timeline editor.
- The per-frame movie editor and the Input Timeline window support every controller
  slot stored by the movie format (players 1-6). A player selector switches the button
  grid, and edits write only the selected player's controller state. Both edit existing
  PBUS controller records in place: legacy 16-byte packets keep their other slots, and
  Opera chain packets keep their format, padding, and peripheral records (mouse, lightgun,
  flightstick, Orbatak trackball), including ports 7-8. Pointer-device motion/buttons and
  slots without a controller record are not editable; the UI reports an error and the CLI
  throws `NotSupportedException` when a non-empty edit targets a missing controller slot.
  Timeline scripts reject pointer-device tokens instead of silently dropping them.
  Inserted frames reuse the neighbouring frame's packet layout and peripheral bytes. The
  recorder captures every active PBUS port, so its script can be replayed directly.
- No multi-player input display beyond the decoded packet; the movie itself records
  all six slots and future devices.
- A separate lag counter is not applicable because 3DO input is sampled every
  frame.
- Movie verification is deterministic only when the same BIOS, disc, options, and
  5DO version are used.

---

## 8. Lua input scripting (UX-29)

`FiveDo.Scripting` compiles a sandboxed Lua script into ordinary
`InputScriptEntry` values. The script runs once at authoring time; replay uses the
normal movie or scripted-PBUS path, so determinism comes from the recorded movie rather
than from the Lua runtime.

```lua
-- A short scripted opening
local holdFrames = 12
frame(0, "A")
press(30, "P", 2)
hold(60, 60 + holdFrames, "Down,A")
release(120)
```

The global functions are:

| Function | Meaning |
|---|---|
| `frame(n, buttons)` | Set player 1's buttons at frame `n`. |
| `hold(from, to, buttons)` | Hold buttons from `from` through `to`, then release at `to + 1`. |
| `press(n, buttons, count)` | Hold buttons for `count` frames starting at `n`. |
| `release(n)` | Release every player-1 button at frame `n`. |

The same functions are available as `input.frame`, `input.hold`, `input.press`, and
`input.release`. Buttons use the normal names and `,`/`+`/`|` separators; `None` or an
empty string releases. Consecutive identical states are coalesced, so the entry list
contains only real changes.

Use it through the normal run/movie options:

```powershell
5do run "game.chd" --bios bios/panafz1.bin --input-lua opening.lua --frames 3600
5do movie record "game.chd" --bios bios/panafz1.bin --input-lua opening.lua `
  --frames 3600 --out opening.5domovie
```

`--input-lua` cannot be combined with `--input-script`, `--autopilot`, or
`--movie-play`. `--script-base state` also applies to Lua entries when `--state-in` is
used.

The sandbox uses MoonSharp's hard preset: no file, process, clock, network, or dynamic
loading APIs. Scripts may use `math`, `string`, `table`, loops, locals, and functions.
Frame numbers must be non-negative and at most 10,000,000.

## 9. Input timeline (UX-29)

`InputTimeline` stores state changes for every controller slot and can be built from a
movie, saved as an input-script document, edited, and applied back to a movie. Editing a
frame sets that player's state from the selected frame until the next timeline entry for
that player (a hold), not just for one frame; add a later entry to release or change it.
Applying a timeline rewrites only the players that have timeline entries while preserving
every other controller slot, peripheral device records, the packet layout, the embedded
starting state, and the header metadata; completion evidence and the emulated-frame span
are cleared because the input changed.

```powershell
# Export every player's changes (player 1 uses plain lines, players 2-6 use @pN)
5do movie timeline export run.5domovie --out run.timeline.txt

# Export only player 2, change one frame, and apply the edited timeline
5do movie timeline export run.5domovie --out player2.timeline.txt --player 2
5do movie timeline set player2.timeline.txt --frame 300 --buttons Down,A `
  --player 2 --out player2-edited.timeline.txt
5do movie timeline apply player2-edited.timeline.txt run.5domovie --out run-edited.5domovie
```

The `@pN` token selects a port on one line (`@p1` through `@p6`; omitted means player 1)
and the state persists per port. The input recorder writes this syntax automatically
when more than one controller port is active.

The desktop shell exposes the same model through **Tools > Input Timeline...**.
The window draws one row per 3DO button, a one-second grid, and a playhead. A player
selector switches the strip and button grid between players 1-6. Clicking the strip or
dragging the frame slider selects a frame; the checkboxes edit the selected player's
buttons on that frame. **Apply to Movie...** writes a new movie with the timeline input.
The per-frame Movie Editor separately supports all recorded players through its player
selector.

Timeline scripts are plain input-script text, so they can also be edited by hand or
generated by a Lua script. Lua authoring remains player-1 only.
