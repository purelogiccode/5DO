# 5DO User Guide

This guide covers the desktop application and the headless CLI. The emulator does not
include a BIOS ROM or any game images; you must supply legally obtained files.

For the complete documentation map, see the [documentation index](index.md). For every CLI option,
see [`CliReference.md`](CliReference.md); for settings and paths, see
[`Configuration.md`](Configuration.md); for save-state details, see
[`SaveStates.md`](SaveStates.md); for symptom-driven fixes, see
[`Troubleshooting.md`](Troubleshooting.md).

## Quick start

1. Install the .NET 11 runtime from <https://dotnet.microsoft.com/download/dotnet/11.0>.
   The release bundles do not include it.
2. Start the desktop app:

   ```powershell
   dotnet run -c Release --project src/FiveDo.Frontend.Avalonia
   # or open a disc directly (also used by file associations):
   dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- "game.chd"
   ```

3. On first run, choose **Open BIOS** and select a 3DO BIOS such as `panafz1.bin`.
4. Choose **Open Disc** and select an ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS/MDX,
   CloneCD CCD, ZIP/7z, or M3U image. A ZIP/7z may contain one ISO/BIN or one CUE+BIN
   set; CHD/CDI/NRG/MDS/CCD must be extracted first, and encrypted or multi-volume
   archives are refused with guidance.
5. Press **Play**. The status line shows the frame count, PC, cycles, and FPS. While the
   BIOS, disc, and renderer initialize, a **Loading game... / Please wait...** overlay
   covers the video area and disappears as soon as the first visible frame is presented.

If you choose **Open Disc** before a BIOS is loaded, 5DO asks for the BIOS first and then
continues to the disc picker. The first-run guide is shown only once. **About** always
shows the current BIOS, disc, renderer, machine state, and paths.

On a Steam Deck/gamescope session the first-run guide uses a larger layout with 54 px
buttons, the detected BIOS folder, and **Scan** / **Open Folder** actions. See
[Installation.md](Installation.md#steam-deck-and-steamos) for the non-Steam-game setup.

### BIOS manager and automatic selection

Settings > Paths now edits a BIOS folder, a primary BIOS, an optional BIOS2/Kanji font,
and the **Auto-select BIOS** option. **Scan BIOS folder** validates every `.bin`/`.rom`
file and reports primary/secondary/error counts. The scanner recognizes the common
Panasonic FZ-1/FZ-10/FZ-10E/FZ-10JA, GoldStar, Sanyo, No-RSA FZ-1J/FZ-10/FZ-10E,
Kanji font, and arcade support ROM hashes; unknown images are accepted with
file-name-derived metadata.

**Allow unsigned discs** (Settings > Paths) is an explicit opt-in for unsigned, homebrew,
and arcade discs. A recognized No-RSA BIOS is preferred when auto-selection is on;
otherwise 5DO patches the documented two media-RSA check sites in the selected retail
1 MB BIOS in memory. The BIOS file is never modified. The status line reports the
effective BIOS hash, and save states record that hash, so loading a state with a
patched/unpatched BIOS mismatch produces the usual warning. From the CLI, add
`--allow-unsigned-discs` to `run` or `trace`; `bios select --allow-unsigned-discs`
prefers a No-RSA image.

When a BIOS folder is set and auto-selection is enabled, 5DO chooses a BIOS from the
disc's game database region, known title requirements, and the image's Kanji/Anvil/patch
metadata. The configured primary BIOS remains the fallback. Use
**Settings > System > Assign BIOS to Current Game...** to pin a specific image to the current
game, or **Clear Game BIOS Assignment** to return it to automatic selection. The status
line and log show which BIOS was selected and why.

Japanese font ROMs are BIOS2 images, not bootable BIOSes. The scanner detects the 3DO
volume-header signature and classifies 1 MB Kanji fonts as secondary, so a font can no
longer be selected as the primary BIOS. Auto-selection pairs the matching FZ-1/FZ-10
font with the primary; for example, WorldCup Super Stadium uses the FZ-10J BIOS plus the
FZ-10JA Kanji font ROM.

From the CLI, `--bios-auto <folder>` performs the same selection for `run`/`trace`, and
`bios list`, `bios scan`, and `bios select` expose the catalog directly. `--bios2` loads
an explicit secondary ROM.

**Settings > System > BIOS / NVRAM Manager...** opens a two-tab manager for the same data. The
**BIOS images** tab scans a folder, shows each image's kind, region, MD5, size, and
Kanji/Anvil/patch flags, and imports a validated `.bin`/`.rom` without overwriting a
different image. **Use as BIOS1** and **Use as BIOS2 / font** set the primary and
secondary paths; **Assign to Current Game** pins the selected image's MD5 to the
loaded disc, and **Clear Game Assignment** restores automatic selection. The
**NVRAM images** tab lists shared and per-game images with their version, game title,
size, modification time, and validation state. It backs up one image or the whole
layout, imports a validated 32 KB image over the selected file, resets an image to a
fresh volume, and deletes an image. Reset, delete, and import-overwrite require a
second click on the same button, so a single accidental click cannot destroy data.

## On-screen notifications and quick menu

The game view shows short colour-coded notifications for state saves and loads, slot
changes, rewind, fast-forward, screenshots, resets, and settings changes. Blue is
informational, green is success, amber is a warning, and red is an error. Settings >
Video controls whether notifications are shown, their corner position, opacity, and
duration (500-10000 ms).

Press **F4** (the default Quick Menu hotkey) or hold **Select+Start** on a gamepad to
open the quick menu. It pauses the game and offers Resume/Pause, Save State, Load
State, Rewind 1 Second, Fast-Forward, Slow Motion, Connect/Disconnect Gamegun, Screenshot,
Reset, Cheats..., Settings..., Stop Game, and Close. Use Up/Down/Home/End to move, Enter or
Space to activate, and F4 or
Escape to close. A gamepad can use the D-pad to move, South to activate, and East or
Start to close. Closing the menu resumes the game only if it was running when the
menu opened. Settings > Video can disable the quick menu.

## Command-line launch (frontends and file associations)

The desktop executable accepts the following arguments. A positional disc path or
`--disc` opens and auto-starts the game, so no extra Play action is needed. This is the
form used by file associations and external emulator frontends:

```powershell
FiveDo.exe "D:\Games\Road Rash (USA).chd" `
  --bios "D:\BIOS\panafz1.bin" --fullscreen
```

| Argument | Meaning |
|---|---|
| `"<disc>"` | Positional disc path (ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS/MDX, CloneCD CCD, ZIP, or 7z); opens and auto-starts it. |
| `--disc <path>` | Explicit disc path; same behavior as the positional form. |
| `--bios <path>` | BIOS image for this launch; overrides the saved BIOS path. A missing file prints an error and exits with code 1. |
| `-f`, `-fullscreen`, `--fullscreen` | Start in fullscreen. Works with a disc or with the library view. F11 toggles fullscreen; Escape exits fullscreen and pauses a running game. |
| `--library` | Open the game library without auto-resuming the configured last disc when no disc argument is given. An explicit disc argument still opens and starts that disc. |
| `--gl-backend <mode>` | `auto` (default), `wgl`, `angle`, `software`, `vulkan`, or `d3d11`. Direct3D is Windows-only. |
| `--gl-probe-backend <mode>` | Alias for `--gl-backend` retained for the GPU probe. |
| `--no-update-check` | Skip the startup GitHub release check for this launch. |
| `--ipc` / `--no-ipc` | Force the local IPC control socket on or off for this launch, overriding `IpcControlEnabled` in `settings.json`. See [Local IPC control](IpcControl.md). |
| `--version` | Print the version and exit. |
| `-h`, `--help` | Print frontend usage and exit. |

Launcher command template:

```text
FiveDo.exe "{rom}" --bios "{bios}" --fullscreen
```

## Automation with the local control socket

The desktop can expose an opt-in control socket for Stream Deck, OBS, and scripts. Turn on
**Settings > Automation > Enable local IPC control socket** (or launch with `--ipc`), then
use the built-in client:

```powershell
5do ipc status
5do ipc pause
5do ipc save --slot 2
5do ipc screenshot --json
```

The socket is a Windows named pipe or a Unix domain socket. It has no network address, and
every request needs the 256-bit token stored in `ipc/control.token` inside the 5DO data
folder, so a remote machine cannot connect. `5do ipc info` prints the exact endpoint and
token path, and **Rotate token** invalidates existing clients. The complete protocol and
integration recipes are in [Local IPC control](IpcControl.md).

Developer/CI options already supported by the frontend:

| Argument | Meaning |
|---|---|
| `--gl-probe <json>` | OpenGL presentation probe with `--gl-probe-size`, `--gl-probe-frames`, `--gl-probe-warmup`, `--gl-probe-filter`, `--gl-probe-vsync`, `--gl-probe-offscreen`, `--gl-probe-capture`, and `--gl-probe-timeout`. |
| `--vk-probe <json>` | Headless Vulkan probe with `--vk-probe-size`, `--vk-probe-frames`, `--vk-probe-warmup`, `--vk-probe-filter`, `--vk-probe-capture`, and `--vk-probe-timeout`. |
| `--vk-window-probe <json>` | Native Vulkan swapchain probe (Win32, or Linux/X11 with `DISPLAY` set) with the matching `--vk-window-probe-*` options. |
| `--d3d-probe <json>` | Headless Direct3D 11 probe with `--d3d-probe-size`, `--d3d-probe-frames`, `--d3d-probe-warmup`, `--d3d-probe-filter`, `--d3d-probe-capture`, and `--d3d-probe-timeout`. Windows only. |
| `--d3d-window-probe <json>` | Native Win32 Direct3D 11 swapchain probe with the matching `--d3d-window-probe-*` options. Windows only. |
| `--smoke-test [--smoke-output <path>]` | Startup smoke test used by CI; exits after the first UI pass. |

See [`Performance.md`](Performance.md), [`Vulkan.md`](Vulkan.md),
[`Direct3D.md`](Direct3D.md), and
[`BuildAndTest.md`](BuildAndTest.md) for the probe reports and commands.

## Controls

Default player 1 keyboard bindings:

| 3DO button | Key |
|---|---|
| D-pad | Arrow keys |
| A | Z |
| B | X |
| C | C |
| L | A |
| R | S |
| P (play/pause) | Enter |
| X (stop) | Backspace |

Games that display **"Press P to start"** mean the 3DO **P** button, which is
**Enter** by default. The keyboard **P** key is the emulator **Pause** hotkey, so it
toggles pause/resume instead of reaching the game. Gamepad **Start** also maps to P.
Some titles use the 3DO **X** button instead: for example, *Super Street Fighter II
Turbo/X* uses **X** to bypass the attract demo and confirm menu selections while **P**
pauses during a match. The default 3DO **X** binding is **Backspace** (or gamepad
**Select**). Profiles store Enter as `Return` and Backspace as `Back`, matching the
desktop key names; older `Enter`/`Backspace` profiles migrate automatically.

**Input** opens the binding editor. Keyboard bindings can be captured for all six
players. The **Gamepad** tab maps physical controls to 3DO buttons; left-stick
directions fall back to the D-pad, and analog triggers fall back to the matching
shoulder button when no explicit binding exists. The same tab sets the stick **dead
zone** and **trigger threshold** (0-1, default 0.50) plus the **stick response** curve
(0.5-2, default 1.00). The response exponent shapes stick travel before the dead zone:
lower values register with less movement, higher values require a longer push. All
three are saved in the input
profile and used by the live preview and gameplay. The controller preview draws a 3DO
pad beside the tabs: blue outlines mark mapped buttons, amber marks the selected row,
and a held key or gamepad control lights its mapped button green.

Use the **Profile** row above the tabs to save the current mappings under a name, load a
stored profile, delete one (click Delete twice to confirm), or import/export the same
JSON format. Named profiles live in the 5DO data folder under `input-profiles/`, and
names are normalized so a profile cannot escape that folder. Choosing **OK** still
applies the edited bindings to the active configuration.

The **Use for this game** checkbox saves the edited profile as that game's
`inputProfile` in `<data-directory>/game-configs/<GAMEID>.json` instead of changing the
global profile. Opening that disc then uses its per-game keyboard, gamepad, device, and
hotkey bindings; unchecking it restores the global profile. The keyboard tab's **Set All** starts at the first unbound button and
advances through the remaining buttons as you press keys; **Clear All** removes every
keyboard binding for the current player. The Gamepad tab has its own **Clear All**.
**Rumble on gamepad hotkeys** is an opt-in pulse for XInput controllers when a gamepad
hotkey fires; 3DO software has no rumble protocol, so this is host feedback only.

The Gamepad tab's **Device** selector keeps a separate mapping profile per physical
gamepad using a stable backend device ID (XInput slot, DirectInput instance GUID, evdev
vendor/product/physical identity, or IOKit vendor/product/location/serial). **Global
(all other gamepads)** keeps the existing per-player bindings; selecting a device edits
its own mapping and **Assigned player** chooses which 3DO port it drives.
**Detect and map...** walks through the 3DO buttons in order and captures the next newly
pressed physical control, with **Skip** to leave a button unchanged and a cancel action;
**Remove profile** returns the device to the global player bindings. Devices without a
profile fall back to the global profile. A device profile keeps its player assignment
across hot-plug order changes, so two different gamepads can use different mappings in
the same session. Device profiles are saved in `settings.json` schema 16 and are
preserved by named, imported/exported, and per-game input profiles.

Supported gamepad backends:

- Windows: DirectInput 8 with XInput fallback (`xinput1_4`, `xinput1_3`, or
  `xinput9_1_0`).
- Linux: evdev (`/dev/input/event*`; the user normally needs the `input` group).
- macOS: IOKit HID (Generic Desktop Joystick, Gamepad, or Multi-axis Controller).
  macOS may request Input Monitoring permission; without it the frontend falls back
  to the keyboard.

Windows/Linux backends hot-plug controllers. The **About** dialog reports the number
of connected controllers.

The library and dialogs also accept the controller without a keyboard or mouse. The
D-pad or left stick moves focus, **South** (A on an Xbox pad) accepts, **East** (B)
cancels or returns from the search field, and **Start** opens the File menu. A held
direction repeats after a short delay, and the left stick uses the same 0.55 dead zone
for navigation. This desktop navigation is disabled while a game is running and no
dialog is focused, so the controller keeps driving the emulated pad.

### Input devices

**Settings > Emulation > Input devices** selects the PBUS device on each of the eight
ports: joypad, flightstick, mouse, lightgun, arcade lightgun, Orbatak trackball, or
none. Joypads remain the default and keep the historical packet. Selecting an active
peripheral, or enabling ports 7-8, switches to the 3DO daisy-chain packet used by Opera;
a disabled port left at `None` does not. **Override input
devices for this game** stores the eight choices by game ID; known lightgun and Orbatak
titles are seeded automatically when `AutoInputDevices` is on, and an explicit override
always wins.

**Pointer port** selects which controller receives the host mouse/lightgun pointer, or
**All pointer devices** to drive every pointer. **Pointer calibration** applies a
0.5-2.0 scale plus X/Y offsets in native pixels; use it for bezels, overscan, or a
window that is not perfectly aligned.

In the game view, the pointer drives every mouse, lightgun, arcade lightgun, or Orbatak
trackball port, or only the selected **Pointer port**. Mouse and trackball motion is
relative; lightguns use the absolute pointer position and show a crosshair. Left/right/middle pointer buttons map
to the primary, option/coin, and reload/start buttons for the selected device. Changing
the device list while a game is running applies on the next frame and clears rewind
history. The CLI
exposes the same selection with `--input-device 1=mouse,3=lightgun` and can force the
chain layout with `--pbus-format opera`.

**Point-and-shoot titles.** For a title that uses the 3DO Gamegun, select
**Lightgun**, not **Mouse**: the 3DO mouse is a separate point-and-click device, and
some titles (including Demolition Man) do not recognize it. The host mouse then aims
the gun; left click fires, right click is the Gamegun option/start/calibrate button,
and middle click reloads. Retail American Laser Games titles (Crime Patrol, Drug Wars,
Mad Dog McCree, Mad Dog II, Space Pirates, The Last Bounty Hunter, Who Shot Johnny
Rock, and Corpse Killer) use a joypad on port 1 and a Gamegun on port 2, so the pad
still drives menus and non-lightgun sections while the mouse handles shooting. The
arcade CD-ROM variants keep the arcade lightgun. **Demolition Man is different:** its
database profile is `1=joypad`, because it ignores pad Start/A while a Gamegun is
attached during boot, so it starts with the pad only.
Press **F1** or use **Quick Menu > Connect Gamegun** after the game is running, then
select the lightgun control scheme in the game's OPTIONS > CONTROLS screen if needed.
The same manual layout is available from the CLI with
`--input-device 1=joypad,2=lightgun`. There is no separate mouse-mode toggle: selecting
**Lightgun** on a port is the switch that makes the host mouse drive the Gamegun.

The current MADAM PBUS DMA window is 20 bytes, so a chain longer than that is
truncated cleanly at the DMA boundary. One peripheral plus joypads fits; avoid
stacking several large devices (for example three flightsticks) until the DMA length
is widened.

### Keyboard shortcuts

- **F5** saves the current state to the selected slot.
- **F8** loads the selected slot.
- **F6** / **F7** select the previous / next save-state slot.
- **F9** advances the paused machine by one frame.
- **Shift+F9** rewinds one frame.
- **R** rewinds one second.
- **P** pauses or resumes emulation.
- **Tab** holds fast-forward; release it to return to normal speed.
- **Space** toggles fast-forward on or off, matching RetroArch's toggle behavior.
- **T** cycles slow motion off, half speed (0.5x), and quarter speed (0.25x).
- **F1** connects or disconnects the emulated 3DO Gamegun on the game's lightgun port.
- **F10** resets the machine.
- **F11** toggles fullscreen.
- **Alt+Enter** also toggles fullscreen, including from the library and the quick menu.
- **F12** captures a screenshot.
- **F3** swaps to the next disc in an M3U playlist or opens a disc picker; see
  **Disc > Swap Disc**.
- **F2** toggles the input display (frame, lag, skip counters, and the selected
  controller's buttons) or use **View > Input Display**. Choose the controller port in
  **Settings > Video > Input display player**.
- **Escape** is a three-step system shortcut: the first press leaves fullscreen (when
  active) and pauses the game; the second stops the game and opens the game library; the
  third closes 5DO. Resuming or stopping emulation through another action, opening the
  quick menu, or switching away from the window restarts the sequence.
- **Save State**, **Load State**, **Screenshot**, **Reset**, **Slow Motion**, slot
  changes, and fullscreen are also available from the toolbar and the **Emulation** menu.

The hotkey map is part of the input profile. Open **Settings > Input Bindings...**
and select the **Hotkeys** tab to rebind, clear, or reset console hotkeys; the dialog
reports duplicate hotkeys, keys that collide with a player binding, and gamepad controls
that are also mapped to a 3DO button. Each action can also have an optional gamepad
control, so couch players can save, load, screenshot, pause, or open the quick menu
without the keyboard. Gamepad hotkeys are opt-in and edge-triggered; they also work
while emulation is paused, and holding a control bound to **Fast forward** starts it
while releasing stops it. Custom key assignments are
resolved case-insensitively; an unbound key falls through to the emulated pad. **P** is
the default Pause binding. **Escape** remains a system shortcut: it pauses, then stops
the game and opens the library, then closes 5DO, independent of the configured Pause key.

**Turbo and macros.** **Settings > Input Bindings... > Turbo & Macros** adds
per-button autofire and recorded button macros for the player selected at the top of the
dialog. A turbo binding pulses one 3DO button at 2-30 Hz using a 50% duty cycle.
**Hold** pulses while the button is down; **Toggle** starts on the first press and stops
on the next. A turbo-bound button does not also send its normal held state. The pulse is
computed from the emulated frame number, so it is identical across runs and is what
recorded input, movies, and netplay peers see.

A macro is created by importing a frame-stamped input script recorded with
**Tools > Record Input** (for example `Road Rash-20261211-120000-input.txt`). Choose
the player, trigger button, and optional name, then **Import...**: the script's entries
for that player are rebased to frame zero and a final release is added when the recording
ends while a button is still held. Playback starts on the trigger's rising edge and runs
at frame boundaries; the steps own only the buttons they name, so movement and other
buttons keep working, and the trigger itself is suppressed unless a step uses it. The
duration is the recorded frame count, and the last state holds until it ends.
**Export...** writes the selected macro back to the same script format. Macros are one
shot; press the trigger again after the sequence finishes to replay it.

Both features are stored in the currently edited input profile, so named profiles,
per-game profiles, import/export, and settings JSON keep them together with the key and
gamepad bindings. Turbo/macro runtime state is host input, not save-state data: rewinding
or loading a state restarts pulses and aborts a running macro at the new frame. Because
assisted input could give an advantage, **RetroAchievements hardcore mode disables turbo
and macros** and shows a warning; recorded movies replay the effective input captured
when they were made. Run-ahead is disabled while any turbo or macro binding exists,
because a speculative frame cannot restore the host pulse/toggle/macro state.

### Rewind, fast-forward, and slow motion

Rewind is on by default. 5DO keeps compressed keyframes and the exact per-frame
controller packet for the configured window (60 seconds by default, 30-300 seconds in
**Settings > Emulation**). Press **R** to step back one second or **Shift+F9** to step
back one frame. The **Emulation** menu also exposes **Rewind 1 Second** and **Rewind 1
Frame**. Rewinding restores the full machine state and replays the recorded input, so
resuming is deterministic. The history is cleared when a state is loaded, the machine is
reset, or a different disc starts.

Hold **Tab** to fast-forward, or tap **Space** to toggle it on and tap **Space** again
to return to normal speed. The default multiplier is 4x and is configurable from 2x to
10x in **Settings > Emulation**. The **Emulation > Fast-Forward** menu item toggles the
same mode for pointer-only use. Intermediate frames skip presentation; emulation and
input are unchanged. Audio is muted unless **Settings > Audio > Time-stretch
fast-forward and slow-motion audio** is enabled, in which case speeds up to the selected
threshold keep their pitch. Speeds above that threshold stay muted. Releasing **Tab**,
pausing, stopping, or resetting returns to normal speed.

Press **T**, or use **Emulation > Slow Motion**, to cycle slow motion off, half speed
(0.5x), and quarter speed (0.25x). Slow motion presents each emulated frame for two or
four display ticks, so the emulated frames, input packets, and save states are the same
as at normal speed; only presentation pacing changes. With time-stretch enabled, 0.5x
audio is pitch-corrected; 0.25x remains muted. Fast-forward and slow motion are mutually
exclusive. RetroAchievements hardcore mode blocks slow motion and clears it when hardcore
starts; casual mode leaves it available.

The default memory cap for compressed keyframes is 256 MB. Older keyframes are dropped
first, and at least one keyframe is always retained. Keyframes are compressed on the
emulation thread, so a very slow machine may see a brief hitch when one is captured
(every 120 frames by default).

### Focus behavior

Every time the desktop window loses focus, 5DO releases all held keyboard and PBUS
input so a direction or action cannot stay latched in the guest. **Settings >
Emulation > Pause when the window loses focus** additionally pauses a running machine;
returning focus resumes it only when the pause was automatic. A manual pause, start,
or stop clears that state, so the setting never overrides a deliberate choice.

### Cheats

**Tools > Cheats...** opens the per-game cheat manager. Each game has a JSON file
named after its 4DO ID in the cheat directory (**Settings > Paths > Cheats**). The
manager lists every entry with an enable checkbox; select one to edit its name,
description, or code, or use **Add**, **Update**, and **Delete**. Changes are saved
immediately, invalid code is shown in red and is not applied, and the running game picks
up the new set without a restart.

When a code is not known, **RAM Search** in the same window finds a value in guest RAM.
Choose a value and width, scan, change the value in the game, then filter by
equal/less/greater/changed until one address remains. **Copy Code** shows the generated
`write` statement, **Add** creates a disabled entry, and **Freeze** creates an enabled
entry that runs every frame.

Cheats are applied before every emulated frame, so they survive save-state loads, rewind,
and fast-forward. The engine supports raw byte writes, typed `write8`/`write16`/`write32`
writes, memory conditions, button conditions, and `and`/`or`/`not` combinations. Numbers
are hexadecimal by default. See [`Cheats.md`](Cheats.md) for the complete syntax and
CLI commands.

### Memory viewer

**Tools > Memory Viewer...** opens a read-only hex/ASCII view of captured DRAM and
VRAM. The snapshot is taken between frames on the emulation thread, so the game keeps
running without a pause or a torn read. Choose **DRAM**, **VRAM**, or **CPU RAM**, type
an address (decimal, `0x` hex, or `dram:`/`vram:`/`ram:`), and use **Page Up**/**Page
Down** or **Follow PC** to navigate. **Search** finds text, separated hex bytes, or an
aligned 8/16/32-bit value; double-click a result to jump to it. **Copy Dump** copies the
visible rows.

**Add Cheat** creates a disabled `write` entry from the current value, while **Freeze
Value** creates an enabled entry that is reapplied every frame. Both use the same raw
RAM/VRAM offsets and little-endian order as RAM Search and the normal cheat codes. The
CLI exposes the same view from a save state with `memory read` and `memory search`; see
[`Cheats.md`](Cheats.md) and [`CliReference.md`](CliReference.md#83-memory-commands).

### Hardware inspector

**Tools > Hardware Inspector...** opens a live, read-only view of the machine. Tabs show
ARM60 registers, CPSR/SPSR, mode and flags; CLIO timers, FIQ reasons, and registers;
MADAM CEL state, DMA registers, PLUT, and the PBUS queue; SPORT fill/copy registers;
DSP execution, semaphore, and memory hashes; CD-ROM tray/disc, poll, command/status bytes,
and read errors; and the memory geometry plus the CPU-visible address map.

The snapshot is captured on the emulation thread and the window never writes registers or
memory. **Pause**/**Resume** controls emulation, **Step Frame** pauses and advances exactly
one frame, and **Refresh** requests a new snapshot. **Save Snapshot...** writes a
`hardware.json` and a `frame.png` of the current frame. **Diagnostics...** saves the normal
privacy-scrubbed support bundle with `hardware.json` attached. The same snapshot is
available headlessly with `run --hardware-dump <path>`, and the CLI diagnostics bundle
accepts `--hardware <path>`.

### Recording input

**Tools > Record Input** starts capturing every active controller port while the
game runs. Selecting it again stops recording and writes
`<game>-<timestamp>-input.txt` to the configured save-state directory (or the default
5DO directory). Player 1 uses the normal `frame buttons` lines; players 2-6 use the
`frame @pN buttons` syntax. Unchanged frames are coalesced per port into one line per
button change, and the file uses the same format as `--input-script`:

```text
# frame [@pN] buttons
0 None
120 A
180 A,Down
240 None
0 @p2 B
60 @p2 None
```

Replay a recording headlessly with:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 1000 --input-script "path/to/game-20261029-120000-input.txt"
```

If the recording started after a save state was loaded, add `--script-base state` so
the script's frame numbers are shifted by the loaded frame count.

Input recordings capture the player-1 pad only. To drive a mouse, lightgun, arcade
lightgun, or Orbatak trackball in a script, add a pointer token to a line manually:
`@mouse dx dy [left,middle,right,shift]`, `@lightgun x y [trigger,option,reload,offscreen]`,
`@arcadegun x y [trigger,service,coins,start,holster,offscreen]`, or
`@trackball dx dy [start1,start2,coin1,coin2,service]`. Select the same device with
`--input-device <port>=<device>`; see [`CliReference.md`](CliReference.md#input-and-automation-options).

### TAS movies

**Tools > Record Movie...** captures a deterministic `.5domovie` file: the exact
PBUS packet for every frame, a starting save state, and a metadata header with the
game, BIOS, disc, timing options, and final evidence. **Tools > Play Movie...**
restores the embedded state and replays the movie; the status bar shows the current
frame and player-1 buttons, and playback pauses at the end. **Tools > Stop Movie**
finishes a recording or detaches playback. Stopping emulation or closing the window
also saves an active recording.

**Disc > Game Metadata...** edits the current disc's offline library metadata
(title, developer, publisher, year, genre, regions, players, description) and its
manual media attachments. Saving upserts the record in `library-metadata.json`;
**Clear Metadata** removes it. The editor's **Catalog URL or path** field accepts an
HTTP(S) URL or local catalog JSON; **Browse...** picks a file and **Look up** fills the
fields from the best match, preserving media attachments and reporting cache/offline
warnings.
**Tools > Movie Editor...** opens a `.5domovie` and lists every frame with the selected
player's buttons (players 1-6). Select a frame, toggle buttons, and Apply; Insert copy
after, Delete frame, and Trim after frame edit the timeline, then Save As writes a new
movie. Edits preserve the frame's PBUS packet layout and any peripheral records (mouse,
lightgun, flightstick, trackball), but only controller buttons are editable. The CLI
equivalents are `movie record`, `movie play`, `movie verify`, `movie info`,
and `movie branch`. Verification replays every frame and compares the recorded frame
hash, ARM PC, and state hash; it exits with code 2 on a mismatch, and a branched or trimmed
movie without completion evidence must be re-recorded before it can verify. Desktop
playback pauses after the recorded emulated frame span and verifies recorded evidence on
finish (warning on a different disc, BIOS, or patch set). Branching keeps a prefix so a
new attempt can be recorded from a checkpoint. Movies contain input and a save state, not
BIOS or disc content. See [`Tas.md`](Tas.md) for the container layout and the full command
set.

**Lua input scripting and the input timeline.** `run` and `movie record` accept
`--input-lua <file.lua>`; the hard-sandboxed script calls `frame`, `hold`, `press`, and
`release` (also under `input.*`) to emit frame-stamped buttons. **Tools > Input
Timeline...** loads a `.5domovie`, draws one row per pad button with a playhead and a
player selector (1-6), and lets you edit a frame or save the timeline as a plain script.
A timeline frame is a state change: the edited buttons hold from that frame until the next
timeline entry for the same player, so add a later entry to release them. Timeline
documents edit controller buttons only and reject pointer-device tokens; applying a
timeline rewrites only the players that have timeline entries, preserves peripheral
records and packet layout, and clears the recorded final evidence and emulated-frame span,
so re-verify the new movie. The CLI equivalents are `movie timeline export`, `movie
timeline set`, and `movie timeline apply`; `export` and `set` accept `--player 1-6`.
`state import-4do` and `state export-4do` convert best-effort 4DO `.4dosav`
states; unsupported fields are reported as warnings.

### Multi-disc playlists

Open an `.m3u`/`.m3u8` playlist from **File > Boot Disc...** (or pass it on the command
line) to start its first entry. Blank lines and `#` comments are ignored;
`#EXTINF:duration,title` sets the display title, and relative paths resolve against the
playlist. **Disc > Swap Disc** or **F3** advances to the next entry without resetting the
machine, wrapping at the end. Without a playlist, the same action opens a file picker.
The current disc's hash is used for save-state metadata while BIOS, NVRAM, fixes, and
cheats stay keyed to the session's original game ID.

**Disc > Playlist Editor...** adds, removes, and reorders entries and saves an extended
M3U file. Drag one or more disc images or playlists onto the window to import them. When
a game ejects the disc, 5DO advances to the next playlist entry automatically by default
(ODE-style), or shows an on-screen prompt when no playlist is loaded. Change this with
**Settings > Audio > Insert the next playlist disc when a game ejects**.

`5do disc verify game.chd` reads every native sector and reports the first read errors,
the verified sector count, and a content hash; use it to distinguish a bad dump from an
emulator issue. Add `--dat path/to/redump.dat` to match the native track CRC-32/MD5/SHA-1
against a Redump/No-Intro DAT; a matching dump reports the game/ROM and a mismatch exits 1.
`5do disc convert game.chd --out game.iso` converts a data-only image to ISO, BIN, CUE,
or a flat CHD and verifies the game ID; see
[`CliReference.md`](CliReference.md#6-disc). The CLI can list a playlist with
`disc playlist game.m3u`, open its first entry with
`run --playlist game.m3u`, and test a swap with
`run game.chd --swap-at 1200 --swap-disc disc2.chd`.

### ODE virtual disc root

**Settings > Paths > ODE virtual disc root** selects a host folder that ODE-aware 3DO
homebrew sees as a virtual disc drive. 5DO implements Opera's ODE CD command set
(`0x93`, `0xC0`-`0xC5`, `0xD1`, `0xE0`-`0xE8`, and `0xF0`), so a compatible launcher can
list `.iso` and `.cue` images in that folder and its subfolders, read and write files
there, and launch a selected image. The guest never receives a host path: every name is
resolved and checked against the configured root before the host file system is touched,
and disc images are opened read-only. Leave the field empty to disable ODE; the legacy
`0x93` response and the standard CD commands are unchanged.

When the guest launches an image, 5DO pauses, opens the image as a fresh session with a
cold reset, and resumes emulation. The CLI exposes the same mode with
`run --ode-root <dir>`. Once the guest issues an ODE command, save states are unavailable
because the guest can hold host file handles and a TOC/playlist session that the machine
snapshot does not contain. The rewind timeline is dropped for the same reason;
**Emulation > Reset ODE session** (or loading a state) starts a fresh session, releases
the guest file handles, and makes save states available again. The desktop setting
applies immediately to a running machine, and the image swap keeps
NVRAM, achievements, and the library in sync with the normal disc-open path.

## Netplay (direct IP and online lobby) {#netplay-direct-ip}

> **Status:** the desktop direct-IP and online-lobby host/join flows (two-player
> default), the multi-player/spectator CLI, in-session chat, and the public lobby
> service are implemented and validated with protocol v2 encryption/authentication.
> XGrid has its own netplay client in its repository; recorded cross-emulator sessions
> and matchmaking remain. Reconnect state re-sync is covered by tests; a fresh physical
> two-NAT reconnect run is still tracked by `NET-02`.

Netplay connects 5DO instances directly or through the public lobby. The host is player
1 (slot 0); joining players own slots 1-3. Both players must use the same 5DO build,
BIOS, disc, and behavior-affecting emulation settings. The host transfers a compressed
machine state to each joining peer, so all peers start from the same frame and
deterministic state. The CLI can host three/four players and up to two read-only
spectators; the host relays inputs/hashes to leaves and spectators receive the same
frame stream without sending input.

**Host**

1. Open the disc and BIOS, then start the game.
2. Choose **Netplay > Host Session...**.
3. For a direct connection, set the TCP/UDP port (default `5600`), select **Start
   hosting**, and share the host address and port. For the online lobby, select **Use the
   online lobby**, leave the lobby URL at `https://lobby.purelogiccode.com`, and select
   **Create lobby room**; share the six-character room code or use **Copy invite** to copy
   a full invite link. The joining player can paste either into the join field.
4. Set the input delay (default 4 frames) and wait timeout. **Transport** selects
   automatic punching with relay fallback, forced relay, or direct only.
5. The session starts when player 2 connects and validates the transferred state. The
   host closes the lobby room on **Stop Session**.

**Join**

1. Open the same disc and BIOS. Do not start a different game.
2. Choose **Netplay > Join Session...**.
3. For a direct connection, enter the host address and port and select **Join session**.
   For the online lobby, select **Use the online lobby**, enter the room code or paste a
   lobby invite link, and select **Join lobby room**.
4. The host state is loaded and validated before the first input is applied.

A desktop peer uses its saved emulation settings. A CLI peer must match them; for example,
add `--high-res` when the desktop has **High resolution** enabled (new desktop settings
enable it by default), or pass the same `--profile`.

The host sets the input delay; the join uses the host's value. Use 2-4 frames on a LAN
and 6-10 frames when one-way latency is around 50-100 ms. **Netplay > Stop Session** ends
the session and restores local input. While it runs, the status bar shows a
**Good/Fair/Poor** quality band with the maximum input wait and resend count. The joining
peer also sees its measured join handshake RTT; hosts do not send a join request, so they
show no RTT value. The status line also shows the host-owned input delay and an advisory
delay recommendation derived from the RTT. With **Auto-tune input delay** enabled (the
join default), a fresh join measures the control-channel round trip after the host accepts
the request and asks for the higher recommended delay before the state transfer; the host
accepts it up to 30 frames. The same setting re-negotiates the delay on every reconnect.
If the link drops, 5DO offers a reconnect: the host sends its current state, and the join
resumes from that state (the join's last confirmed frame is included in the request).

**During a session**

- Pause, reset, load state, rewind, fast-forward, and slow motion are disabled; frame
  skip and run-ahead are forced off so every peer executes every frame.
- P1 and P2 use the existing player 1/player 2 keyboard and gamepad bindings.
- **Netplay > Chat...** opens a modeless chat window. The emulator keeps running while a
  player types; incoming lines also appear as a short on-screen message. Chat uses the
  same best-effort encrypted UDP path as input, so it works for direct-IP and lobby
  sessions and can still lose a line. Control characters and escape sequences are
  stripped from both directions.
- The menu shows **Stop Session**; the status bar shows the role.
- Traffic is encrypted by default: lobby HTTP/WebSocket requires HTTPS/WSS (the LAN-debug
  HTTP opt-in is explicit), lobby control/state and UDP inputs/hashes/chat use
  ECDH+AES-GCM authenticated by the TLS-issued room secret, and direct-IP uses ECDH
  (use matching `--netkey` on both CLI peers for pre-shared authentication). The
  explicit plaintext debugging opt-out is `--plaintext-lan`; do not use it on untrusted
  networks.
- Two players are the default/fast path and the desktop dialog's current UI. The CLI and
  protocol v2 support 3-4 players and read-only spectators; only digital controller
  states cross the wire, pointer/peripheral payloads are not transmitted, and state
  transfer/load restrictions remain as described in [Lobby.md](Lobby.md) §7. Matchmaking,
  room persistence, and recorded cross-emulator sessions remain out of scope.

The CLI exposes the same core for automation and evidence:

```powershell
5do netplay host game.chd --bios bios/panafz1.bin --port 5600 --frames 3600
5do netplay join 192.168.1.20 game.chd --bios bios/panafz1.bin --port 5600 --frames 3600
```

Both commands accept `--input-script <path>` for the local player, `--delay <frames>`,
`--auto-delay`/`--no-auto-delay`, `--reconnect-timeout <seconds>`, and `--json`. In an
interactive terminal, typing a line while the session runs sends it as encrypted chat.
See [CliReference.md](CliReference.md#12c-netplay) and [NetplayProbe.md](NetplayProbe.md)
for the protocol and measured evidence.

**Lobby-assisted (CLI)**

```powershell
5do netplay host game.chd --bios bios/panafz1.bin --players 4 --spectators 1 `
    --lobby https://lobby.purelogiccode.com
5do netplay join X7JTX4 game.chd --bios bios/panafz1.bin `
    --lobby https://lobby.purelogiccode.com
5do netplay join X7JTX4 game.chd --bios bios/panafz1.bin --spectator `
    --lobby https://lobby.purelogiccode.com
```

The host creates a room and prints a join code. The lobby coordinates UDP NAT punching
for a host star and falls back to an opaque relay when direct traffic is blocked.
`--lobby-relay` forces the relay, `--lobby-direct` requires punching, and
`--lobby-timeout` sets the fallback deadline. Plain `http://` or `ws://` requires
`--allow-insecure-lobby` (LAN debugging only). `--netkey <64-hex>` adds direct-IP
pre-shared authentication; `--plaintext-lan` is the explicit encryption opt-out. See
[Lobby.md](Lobby.md) for the service, protocol v2 wire contract, threat model, and the
shared XGrid contract.

Desktop acceptance automation adds `--netplay-lobby <url>`, `--netplay-code-out <path>`,
and `--netplay-result <path>` to `--netplay-host`/`--netplay-join`.

## Display

The desktop renderer expands the 3DO palette at native resolution and scales on the
GPU. **Settings > Emulation > Video region** selects NTSC (320x240 at 60 Hz), PAL1
(320x288 at 50 Hz), or PAL2 (384x288 at 50 Hz). PAL needs a European BIOS and applies
the next time the machine is created. **Choose PAL/NTSC automatically from the BIOS**
is on by default and switches the running machine when a newly resolved BIOS changes the
video standard; the CLI defaults to `--region auto`, which picks PAL1 when the selected
BIOS is a PAL image. **Region override** in Settings > Emulation pins the current disc
to a specific mode, and loading a save state follows the region recorded in that state.
Available filters:

- **Accurate**: nearest-neighbor, pixel-perfect; the reference for the CPU assembler.
- **Nearest**: nearest-neighbor with arbitrary scale/letterboxing.
- **SharpBilinear**: the default enhanced mode.
- **Bicubic**: Catmull-Rom 4x4 sampling for smooth 3D and full-motion content. It is
  opt-in and costs 16 texture taps per output pixel.
- **CRT**: scanlines, aperture mask, curvature, vignette, and a configurable bloom
  glow (Settings -> Video -> CRT bloom).
- **ArcadeCrt**: a stronger old-television/arcade-monitor look with thicker scanlines,
  an RGB triad mask, slight phosphor fringing, warm halation, more curvature, and a
  heavier vignette. It uses the same CRT bloom control.
- **Xbr**: Hyllian's xBR-lv2 edge-directed 4x pass, followed by a sharp-bilinear finish.
  This is an opt-in filter and costs more GPU time at 4K.
- **Hqx / Hqx3x / Hqx4x**: HQx 2x/3x/4x pixel-art smoothing as a GPU rule-table pass over the
  frame, followed by a sharp-bilinear finish. They are opt-in and add a
  `source * scale` GPU target; 3x/4x have larger targets but are no longer CPU-bound.
- **Mmpx**: MMPX 2x style-preserving pixel-art magnification, followed by a
  sharp-bilinear finish. It is opt-in and adds a 2x GPU target.
- **FSR**: AMD FidelityFX Super Resolution 1.0 (EASU upscale + RCAS sharpening) at the
  output resolution. It is opt-in and has a **FSR sharpness** slider in
  Settings > Video (0 = soft, 1 = maximum). It costs two GPU passes and is not
  recommended at 4K on weak GPUs.

The Settings dialog's **Emulation** page can override the filter for the current
game. **Automatic** uses the global filter; an explicit choice is stored by game ID
in `settings.json`.

**480i handling** (Settings > Video) controls how the two fields of an interlaced title
are combined. **Auto** (the desktop default) detects complementary 480i fields and
weaves them into one 480-line image while leaving 240p titles byte-identical to **Bob**.
**Bob** presents each field as-is, **Weave** always combines two fields, and **Blend**
averages them into a flicker-free 240-line frame. The mode is presentation-only and is
stored in per-game profiles; the CLI defaults to `bob` so diagnostic frame hashes stay
reference-compatible and accepts `--deinterlace auto|bob|weave|blend`.

Aspect presets (4:3, 5:4, 16:9, 16:10, and 21:9), custom aspect ratio, integer scaling,
vsync preference (applied through WGL/GLX/EGL where the platform exposes a swap-interval
extension), CRT bloom, FSR sharpness, fullscreen
(F11/Escape; the cursor is hidden while fullscreen), and the performance overlay are in
**Settings > Video**. **View > Performance Overlay** toggles the overlay without opening
Settings. It shows the FPS/status line, a rolling frame-time graph, p50/p95/p99 and
maximum frame times, a late-frame count, and optional per-stage core/GPU/present/audio
timing. Drag the overlay to move it, hold **Ctrl** and scroll to resize it, and hold
**Shift** and scroll to change its opacity; the position, scale, and opacity persist in
`settings.json`. The overlay is presentation-only: screenshots, GIF/MP4 recordings,
movies, `--frame-out`, and frame hashes never include it. **Settings > General > Window**
remembers the normal window size and
position, can start in fullscreen, and chooses the fullscreen monitor; an off-screen saved
position is ignored and the window is centered. **Frame skip** controls presentation
catch-up: **Auto** is the
default and only drops presentation frames when the host misses its deadline; fixed
modes present one of every 2/3/4/5 frames. Emulation, input, audio, and save states still
run at full speed in every mode, so this is not fast-forward. Use Auto for normal play;
a fixed mode is useful on a slow GPU or when recording. The status overlay shows both
the emulated and presented rates. **Display refresh** (Settings > Video, default **60 Hz**)
selects the rate used to present the latest frame. **60 Hz** keeps render-on-demand;
higher values (75/90/120/144/165/240 Hz) re-present the latest frame at that rate, and
**Match display** follows the compositor. The 3DO outputs 60 fields per second (50 for
PAL), so a higher rate reduces presentation latency but does not create extra motion;
emulation speed, audio, and save states are unchanged. **Frame interpolation** (off by
default) blends the two most recent completed frames for smoother motion. It requires a
fixed display rate above 60 Hz and is disabled with VRR; the status bar adds `interp`
while it is active. It keeps the emulated machine, input sampling, audio clock, and
hashes at the native rate, but the visible output lags the newest field by up to one field
period, and Bob-deinterlaced 480i content can ghost; use Auto/Weave or turn it off for
those titles.

The **Graphics API** list selects
**OpenGL**, **DirectX 11** (Windows only), **Vulkan**, or **Software (CPU)**; changing it
recreates the presenter without restarting
emulation. **Output resolution** selects the final presentation size: match the window,
native 320x240, 2x/3x/4x, 720p, 1080p, 1440p, or 4K. This is output upscaling, not
internal CEL rendering. **Overscan crop L/T/R/B** (Settings > Video) hides 0-32 native
pixels from each edge for TVs and captures that show the outer frame; native screenshots
use the same crop, per-game profiles can store their own crop, and curated titles such as
The Eye of Typhoon receive a recommended crop automatically when no profile exists.
Values stay in native pixels and are doubled for 640x480 high-resolution presentation.
**Auto-crop borders**
detects blank edges on the presented frame (up to 25% per edge, matching 4DO), waits
one second before accepting a larger crop, and is disabled by any manual or per-game
crop. **Void border** draws a
0-64 pixel border in the selected `#RRGGBB`/`#AARRGGBB` color around the presented image.
The same color fills the letterbox and pillarbox bars inside the OpenGL, GLES, Vulkan, and
Direct3D 11 presenters, so a wide or tall window shows the backdrop instead of black. The
adjacent **pattern** selector draws solid, checkerboard, grid, scanline, a 4DO-style blue
diagonal gradient, soft bumps, or brushed-metal fills in the same color. The pattern now
renders inside the GPU letterbox and pillarbox bars on OpenGL, Vulkan, and Direct3D 11 as
well as in the shell border and behind the software presenter; **Solid** keeps the plain
configured color. Crop, border, and auto-crop options change presentation only, not
emulation, input, audio, or save states. The renderer falls back
to the CPU `WriteableBitmap` presenter
when OpenGL initialization or context recovery fails; the status line and **Logs** report
the reason.

While a game is running and unpaused, 5DO keeps the display and system awake on
Windows. Pausing, stopping, a core fault, or exiting releases the request. Linux and
macOS compositors may still blank the display during play; that path is best-effort.

**Settings > General > UI language** selects the shell language: **System default**
follows the host locale when an embedded catalog matches, while **Deutsch**, **English**,
**Español**, **Français**, **Italiano**, **日本語**, **한국어**, **Português (Brasil)**,
and **简体中文** select a catalog explicitly. The pass translates window titles, menus,
labels, tabs, placeholders, and tooltips; data-bound values and dynamic status text are
left alone. Changing the language updates the main window immediately, including when
switching back to English. Passing `--locale <code>` to the desktop app overrides the
saved setting for one launch, and `--list-locales` prints the embedded catalogs. The CLI
accepts the same two options; JSON output stays in English.

**Settings > General > UI theme** switches between **Dark**, **Light**, and **High
contrast**. The change applies immediately, is stored in `settings.json`, and only
changes presentation colors; emulation, input, audio, save states, and frame hashes are
unchanged. The light theme also switches the Fluent control templates, so combo boxes,
scroll bars, menus, and tooltips match the light palette; high contrast keeps the dark
templates and uses the high-contrast palette.

**Screen readers.** Each desktop window fills missing automation names from its visible
labels and tooltips after localization, so icon-only buttons, search, sliders, and
dialogs are announced. A control with an explicit `AutomationProperties.Name` or
`HelpText` keeps it. The library lists and game video have localized names, and the
status bar and on-screen notifications are polite live regions.

**Interface scale.** **Settings > General > Interface scale** offers 100%, 125%, 150%,
175%, and 200%. The chosen scale is stored in `settings.json` and applies after
restarting 5DO. Menus, toolbar, library, status bar, dialogs, and the quick menu scale
together; the emulated video surface keeps its native resolution. Steam Deck and
gamescope sessions also use larger menu, toolbar, heading, and status text with a larger
default library card.

**Latency** (Settings > Video) adds run-ahead, frame delay, and adaptive sync controls.
**Run-ahead** (0-2 frames, default 0) saves and restores the machine each displayed frame so
the latest input reaches the screen sooner; it costs extra CPU and disables rewind and
deterministic movies while active. **Frame delay** (0-8 frames, default 0) deliberately
holds the image behind the core, which is useful for matching a high-latency audio path.
**Adaptive sync (VRR)** disables the blocking swap interval and presents each new emulated
field without a compositor re-presentation loop, so a VRR display can follow the 3DO field
rate instead of staying at its maximum refresh. The monitor, GPU driver, and desktop must
already support VRR. The FPS overlay shows the
software input-poll-to-frame-submit time as `in mean/max ms` and the active `raN`/`fdN`
settings. **Audio sync** (Settings > Emulation and Settings > Audio, -512 to 512 ms) shifts
the host audio stream against video; positive values delay audio and negative values
advance it without changing emulated state. Set a per-game correction in **Disc > Per-Game
Settings... > Audio playback sync (ms)** when only one title drifts, such as a small audio
delay in *Street Fighter II*.

The fresh-install defaults are tuned for 60 fps without lowering quality: OpenGL,
match-window output, **SharpBilinear**, vsync on, integer scaling, and **Auto** frame
skip. If a title still misses 60 fps, use `Nearest`, a lower output resolution, or turn
off expensive filters first. The emulation core is also optimized in Debug builds, so
starting the app from the IDE should stay near Release speed.

On Windows, the frontend accepts `--gl-backend auto|wgl|angle|software|vulkan|d3d11` to
force a renderer backend for troubleshooting or validation. `auto` is the default
(desktop WGL, then ANGLE/GLES, then software). The default Windows OpenGL path hosts a
native WGL child surface with its own swapchain and uses a DXGI flip-model presentation
when `WGL_NV_DX_interop` is available (with child-window WGL `SwapBuffers` fallback and
an off-screen WGL swap hook for local `opengl32.dll` injectors such as ReShade;
`FIVEDO_GL_PRESENT=wgl|dxgi` selects the path). The developer probes use the same option
and can capture a 1:1 Accurate frame for CPU/GPU parity; see
[`Performance.md`](Performance.md).

5DO checks GitHub's public release feed once at startup (at most every few hours). If a
newer version exists, the desktop shell opens a dialog with **Download and Install**,
**Release Page**, and **Later**. **Download and Install** downloads the platform bundle
over HTTPS, verifies it against the release `SHA256SUMS.txt`, closes 5DO, updates the
build files, and restarts it; a failed start restores the replaced files. Package-manager
installs and read-only folders fall back to the release page. See
[`Updates.md`](Updates.md) for the trust model and platform details.
The CLI prints the download URL and asks before opening a browser; `5do update download`
and `5do update install --yes` provide the same verified flow for scripts. Close 5DO
before running `update install --yes`; the command refuses while a desktop instance is
running. The check sends
no personal data. Turn it off with **Settings > Video > Check for updates when 5DO
starts**, `--no-update-check`, or `FIVEDO_UPDATE_CHECK=0`.

**Hi-Res** is the safe 640x480 presentation mode and is on by default for new desktop
settings; it enlarges the presented frame without changing the emulated machine. The
opt-in **True 2×** mode is the experimental path that renders independent 480-line CEL
fields and restarts the machine when toggled.

## Save states and screenshots

The shell exposes ten numbered slots **per game**. **Save State** and **Load State** use
the selected slot in the current game's directory; **<** and **>** change slots.
**Slots** lists, saves, loads, and deletes only that game's states. Saving or loading one
title never overwrites or selects another title's slot files. Each slot writes
`states/<GAMEID>/slot-NN.tdos`, a JSON sidecar, and a PNG thumbnail, where `GAMEID` is
the normalized uppercase first eight characters of the 3DO game ID. Writes are atomic.
Legacy flat `states/slot-NN.*` and `states/autosave/slot-00.*` files are moved into the
matching per-game directory on startup without overwriting existing files. Large
sections are Brotli-compressed, so a state is typically 0.6-2.0 MB on disk (the
uncompressed payload is ~10 MB for the stock layout). Version-1 states still load; see
[`SaveStates.md`](SaveStates.md) for the format and limits.

**Autosave and resume.** The shell also keeps one rolling autosave per game under
`states/<GAMEID>/autosave/`. It is written when emulation pauses, when the app exits
cleanly, and every five minutes while a game is running. Numbered manual slots and other
games' autosaves are never touched. **Settings > Emulation > Autosave** enables or
disables writing, sets the interval (1-60 minutes), and controls **Resume the newest
autosave at startup**. On launch, the last disc is reopened and its autosave is restored
only when its disc game ID and effective BIOS MD5 match; a renamed, re-burned, or
different disc is refused with an actionable message instead of loading the wrong save.
**Emulation > Resume Autosave** loads the current game's autosave on demand, and
**Emulation > Delete Autosave** removes only that game's autosave files.
The slot manager also stores an optional **Name** and **Notes** next to each slot:
select a slot, edit the fields below the thumbnail, and choose **Save Details**. Saving
over a slot keeps its custom name and notes unless you change them. The slot window
lists the current game's slots, searches by name/game/notes/ID/slot number, and sorts by
slot, name, newest save, or frame count. **Settings > Emulation > Load the newest manual
slot when a game opens** is an opt-in startup convenience; it runs once per disc open and
skips hardcore, netplay, movie, and automated test sessions.
RetroAchievements hardcore mode suppresses both autosave writes and restores.

**Screenshot** writes an image named `<game>-<timestamp>-f<frames>.<ext>` plus a
`<image>.json` sidecar with the renderer, filter, region, crop, border, field handling,
and timing profile used for the capture. **Settings > Video > Screenshot format** chooses
lossless PNG or smaller JPEG/WebP; **Also save the native CPU frame** writes a matching
`-native` image. **Tools > Screenshot Gallery...** lists
captures with thumbnails,
filters by game text and date, and supports open, copy path, copy file, export,
side-by-side compare
(select exactly two), refresh, and delete (the first Delete click asks for confirmation).
Select one capture to edit its optional **Tags** and **Notes** below the list and choose
**Save Details**; both are stored in the sidecar. The selected capture's sidecar summary
appears in the status line. **Tools > Record GIF...** records
emulated frames to an animated GIF and asks for a destination; click it again (or stop
emulation) to finish the file. The GIF rate defaults to 30 fps and is chosen under
**Settings > Video > GIF frame rate** (1-50 fps). **Tools > Record MP4...** records the
presented frame and the DSP/CD audio mix as H.264/AAC MP4 at the native 59.94/50 Hz rate
by default; click it again to stop and finalize. MP4 recording uses an external FFmpeg:
when it is missing, 5DO offers to download a pinned, SHA-256-verified FFmpeg build and
save it beside 5DO (or in the user data `tools/` folder when the app folder is
read-only). You can also run **Settings > Install FFmpeg**, install it on `PATH`,
set `FIVEDO_FFMPEG`, or place `ffmpeg`/`ffmpeg.exe` beside 5DO. The recorder reads
FFmpeg's encoder list and prefers `libx264`, then a platform H.264 encoder, and falls
back to FFmpeg's `mpeg4` encoder; audio is 44.1 kHz stereo AAC at 192 kb/s. Under
**Settings > Video > Recording** choose the MP4 backend (FFmpeg or GPU), the quality
preset (Low, Medium, or High), codec (Auto, libx264, NVENC, Quick Sync, AMF,
VideoToolbox, or MPEG-4), an optional average bitrate, the output resolution (native,
640x480, 960x720, or 1440x1080), and the capture frame rate (source or 10-60 fps).
Lower frame rates decimate captured frames after presentation; emulation, audio, and
save states still run at full speed. The default FFmpeg backend assembles CPU frames and
streams them to FFmpeg; a hardware codec that the installed FFmpeg lacks fails with a
typed error instead of silently falling back. The opt-in **GPU** backend (Windows)
renders on Direct3D 11 and submits the output texture directly to a Media Foundation
hardware H.264 encoder (NVENC, QSV, or AMF), with no CPU frame pipe; it supports
hardware H.264 only and silently falls back to FFmpeg with a visible notice/reason when
no matching encoder or driver is available or when a software codec is selected. Low,
Medium, and High map to 2/4/8 Mb/s on the GPU backend unless an average bitrate is set.
The CLI equivalents are `--record-backend ffmpeg|gpu`, `--record-quality`,
`--record-codec`, `--record-bitrate`, `--record-resolution`, `--record-mp4-fps`, and
`--record-gif-fps`, and `run --json` reports the effective backend/fallback, encoder,
rate, size, bitrate, dropped frames, queue depth, and submit/encode timings. Pause
suspends capture (the gap is omitted), while fast-forward and rewind stop the recording
so audio and video never desynchronize. A disc swap keeps recording only when the
region/field rate is unchanged; a PAL/NTSC change stops it.
Saving Settings during a recording keeps frame skip off. MKV output is not exposed yet. The gallery writes from the OpenGL
output (or the CPU frame when GL is unavailable). Enable **Also save the native CPU
frame with screenshots** in **Settings > Video** to write a second `-native.png`
image from the CPU frame assembler. The default directory is your Pictures folder;
change it in **Settings > Paths**.

## Library and settings

**Library** scans the folders configured in **Settings > Paths > Game folders** for
ISO/BIN/CUE/CHD/CDI/NRG/MDS/CCD files plus ZIP/7z containers and resolves titles through the
embedded 4DO game database. A ZIP/7z entry is decompressed in memory (1.5 GB per-entry
limit); choose one image or a CUE+BIN set per archive. Encrypted and multi-volume
archives are refused with an actionable message.
Type or paste a folder path and click **Add** (or press Enter), or use **Browse...**.
Multiple paths can be pasted at once when separated by semicolons. **Remove** stops
scanning the selected folder. The same folders can be added from **File > Add Game
Folder...**. Select a title to open it. A sibling image with the same base name (for
example `game.png` beside `game.chd`) is shown as cover art. Scanning is recursive to
depth 4. Discs are listed immediately; game IDs and database titles are resolved in the
background. Later scans reuse `library-cache.json` and only reopen files whose size or
timestamp changed. Cover images are indexed once per folder instead of being probed for
every disc, so the list appears quickly even with a large cover collection.

**Settings > Covers** enables the optional online cover catalog. Known discs use a
precomputed 4DO game-ID lookup; other titles use exact, annotation-stripped, token,
subtitle, and Jaro-Winkler matching. The default threshold is 0.85. Covers download in
the background after a scan and are cached under `%LOCALAPPDATA%\5DO\covers` — in portable
mode beside the executable, and for named profiles inside the profile's `covers/`
directory alongside `settings.json`. **Settings > Cover Art** can refresh the catalog,
download missing covers, download the full ~27 MB pack, or clear the cache. Local sibling
images and matches from the configured **Settings > Paths > Game covers** folder always
take precedence over downloaded covers, including local fuzzy matches; the library works
offline with cached covers.
See [`CoverArt.md`](CoverArt.md) for hosting, the catalog format, and the takedown policy.

Each disc is identified by a **game ID**: the MD5 of its first two 2048-byte data sectors,
the same identifier used by 4DO's game database. Renaming a disc or keeping GoodTools and
Redump/No-Intro copies of the same release does not create a second game, because the ID
comes from the disc contents. The library shows one entry per game ID by default and
displays the image count, for example `653 games · 1,366 images`. To list every file
instead, enable **Settings > Paths > Show duplicate disc images**.

Use the star button on a card or list row to mark a favorite. The filter selector
switches between **All games**, **Favorites**, **Playing**, **Completed**, **Abandoned**,
**Played**, **Unplayed**, **Hidden**, **Playable**, **Unplayable**, and **No grade**; the
sort selector orders by title, recently played, most played, completion, compatibility,
release year, or publisher.
The grid card shows a **Playable** or **Unplayable** badge when the embedded compatibility
catalog has a definite grade for the title; ungraded titles show no badge. List mode adds
the same grade as a column. The **Playable**/**Unplayable**/**No grade** filters and the
**Compatibility** sort (playable first, then ungraded, then unplayable) use the same grade
that **Disc > Compatibility...** displays; they never change game fixes or boot behavior.
The grid opens with the first **30** games and loads additional batches of up to **100**
games automatically as you scroll near the bottom; there is no **Load more** button.
Loading more never changes the search, filter, or sort order. Cached entries are shown
before the background folder scan completes, so a large or remote library does not leave
the window blank while it is enumerated. The **Icon size** slider resizes the cover cards
from 128 to 384 pixels. The grid, list, and coverless list layout choice and the icon
size are remembered between sessions; **View > Grid Mode**, **View > List Mode**, and
**View > Coverless List Mode** (and the toolbar **List**, **Grid**, and **No Covers**
buttons) also switch layouts and save the choice immediately. The coverless list shows
the same rows without cover thumbnails, so no cover images are displayed in that view.

The **Continue** shelf above the list shows the five most recently played games that have
a save state. Choosing one boots the disc and loads its newest manual slot or the rolling
autosave in a single action; an explicit manual slot wins when both were written at the
same time. Mark a game **Playing**, **Completed**, or **Abandoned** in
**Details > Library > Completion**. The library shows a completion badge, and a completed
game keeps its completion date so the **Completion** sort can list the newest finishes
first.
**Details > Notes** stores a private note for the game; **Save Notes** or **Clear Notes**
applies it. The same note can be edited under **Edit Metadata... > Notes**, appears in the
library tooltip, and is matched by the library search box along with titles, IDs, and
metadata.
The library records play time while emulation is running and flushes it every minute
to `library-state.json`, so a crash loses at most about a minute. Launch counts and
last-played timestamps are stored in the same file.

The 4DO database supplies title, release year, publisher, and region. For additional
facts, point **Settings > Paths > Library metadata** at a JSON file (default
`library-metadata.json` in the 5DO settings folder). Records can match by `GameId`,
by full `Path`, or both and may set `Title`, `Developer`, `Publisher`, `ReleaseYear`,
`Genre`, `Regions`, `Players`, and `Description`. The file is read at library refresh
time and works completely offline; see [`Configuration.md`](Configuration.md) for the
schema.

Select a game and choose **Details** to open its library pane. It shows the cover,
format, game ID, size, path, offline metadata, private notes, play time, last played,
launch count, screenshot count, compatibility grade/notes/known issues, matching save
slots, and manual media. **Play** boots the game, **Screenshots** opens the gallery
pre-filtered to this game, **Edit Metadata...** opens the metadata editor, **Open Folder**
reveals the disc
image, and **Open** launches a selected media attachment. When sibling discs share a base
title, a **Disc Set** selector appears; **Play Selected** boots one disc and **Play Set**
boots the selected disc with the full set as the active playlist, so **F3** and automatic
eject swapping work without writing an M3U file. The **RetroAchievements** section can
fetch achievement and point totals for the selected disc without starting it; sign in
under **Settings > RetroAchievements** first. The achievements window shows each
achievement's locked or unlocked badge beside its title, and its **Leaderboards** tab
lists the current disc's boards with format, direction, local value, and status.
**View entries** loads the official top entries when a web API key is saved, and
**Open leaderboard page** launches the full official page. Unlock toasts show the earned
badge, and an unlock also shows a larger four-second in-game overlay with the badge,
title, and points. The **Include unofficial** option activates unofficial achievements
locally without adding them to official totals or awards.

**Manage Game Data...** (in Game Details or **Disc > Manage Game Data...**) shows the
disk usage of this game's save states (including its per-game autosave), screenshots,
recordings, cheats, patch files and profile, cover, offline metadata, and library-state
record. Each category has **Open** to
reveal its folder and **Delete...** to remove only this game's items after a second
confirmation click. Files inside the managed save, screenshot, cheat, and cover folders
are deleted directly; patch files, patched images, and covers outside those folders are
listed but refused. Deleting **Metadata** also clears the game's favorite, play-time,
completion, and private-note record, so use it when you want a clean slate for a removed
game.

**Disc > Per-Game Settings...** opens the per-game override page for the game selected
in the library, or for the current disc when no library game is selected. Right-click a
game card in the library (grid or list), a Continue-shelf game button, or use the
**Per-Game Settings...** button in Game Details to open it directly for that game.
Renderer, output resolution, filter, aspect, custom aspect, overscan crop (L/T/R/B native
pixels), vsync, output device, volume, input devices, active input devices, CD-DA volume
and mute, and the emulation core controls each have a **Use global** choice: video region,
ARM timing, CLIO timers, CEL timing, CD timing, CD speed, CPU clock multiplier, memory
layout, CPU backend, random seed, fix-mode override, high-resolution and true 2x CEL
modes, deinterlace mode, Opera DIPIR, Opera soft reset, SWI HLE, run-ahead, frame delay,
VRR, audio playback sync (ms; negative advances audio, positive delays it), NVRAM
storage/version, and BIOS override (MD5). Selecting another value writes an override for
this game only and leaves the global settings untouched. Overrides take precedence over
global settings, stored game profiles, and automatic recommendations; fields left on
**Use global** keep following those sources. Leave all four overscan crop fields empty to
use the global or recommended crop, or enter any value (including 0) to set an explicit
per-game crop. **Reset All** removes every per-game override but keeps stored game
profiles. The values are saved to `settings.json` and apply at the next disc boot. The
CLI exposes the same page:

```powershell
5do settings game show --game game.chd
5do settings game set --game game.chd --renderer Vulkan --output Hd720 --volume 0.4
5do settings game set --game game.chd --arm-timing Arm60Datasheet --cel-timing OperaBusy --cpu-clock 1.5
5do settings game set --game game.chd --audio-sync -20
5do settings game set --game F172CAB6 --overscan 4,0,9,6
5do settings game clear --game game.chd --all
```

The same window can **Scan for Orphans**: it lists save states, screenshots, recordings,
cheats, patch profiles, metadata records, and library-state records that no longer match
a game in the library. The scan is always a dry run; **Delete Orphans...** asks for a
second confirmation before removing the listed items. The online cover cache is
not touched by orphan cleanup; clear it separately under **Settings > Cover Art**.
Recordings are the GIF, MP4, and WAV files in the configured screenshot folder; a
recording saved to another folder is not counted. Pause or stop the game before deleting
save states, and keep backups of user-supplied patch files.

**Filters** opens a dialog for genre, publisher, release year, region, player count, and
custom collection. The selected facets combine with the search text, collection filter,
and sort order; the button shows the active count, and **Clear** removes every facet.

**Collections** opens an organizer for the selected game. Check every custom collection
that should contain it, type a name and choose **Add** to create one, and optionally
**Hide from library**. Hidden games leave the All/Favorites/Played/Unplayed views but
remain available through the **Hidden** library filter. **View > Random Game** opens the
details for a random game from the current filtered library.

**File > Verify Library Discs...** reads every library image and checks it against a
Redump/No-Intro DAT. If no DAT is configured, the command asks for one; cancel to check
readability only. A **Known dump** badge means every track matched, **Not in DAT** means
the image is readable but did not match, and **Read error** means at least one sector or
track could not be read. Results are cached in `library-health.json` and invalidated
automatically when an image's size or timestamp changes. The Game Library window exposes
the same check as **Verify Health** and **DAT...**.

**Disc > Disc Browser...** mounts the current disc's Opera file system without
stopping emulation. The list is sorted directories-first and shows each entry's
depth, size, and LBA. **Extract Selected...** writes a file or directory,
**Extract All...** writes the whole disc, and **Open Folder** opens the last
destination. Names with a grouping slash (`hot/cold.cel`) are shown as recorded and
become `hot_cold.cel` on disk; a name repeated in one directory gets a ` (2)`, ` (3)`
suffix before the extension so both entries are kept. Extraction sanitizes names for
Windows/Linux/macOS and refuses to
write outside the chosen folder. **Disc > Disc Info...** shows the volume label
and comment, full two-sector MD5, sector count, file/directory totals, the 4DO
database title/region/publisher/year, and the automatic fix mask. The browser
is read-only; it never modifies the image.

**Disc > Apply Disc Patch...** applies a user-supplied IPS, BPS, or xdelta3 patch to the
current ISO/BIN/IMG/CHD image and writes a new patched image. The source stays untouched;
BPS patches verify their embedded CRCs, and xdelta3 patches verify each window's Adler-32
plus any source/target SHA-256 embedded in the application header. A CHD source is patched
through its extracted 2048-byte data track; a `.chd` output is re-encoded as a flat CHD.
The last patch settings are remembered per game. The CLI equivalent is `disc patch`; use
`disc patch inspect` to read a patch's format, sizes, hashes, and window count without
applying it. CUE/CDI/NRG/MDS/CCD images must be converted or extracted first. See
[`DiscPatches.md`](DiscPatches.md).

**Disc > Game Patches...** manages in-memory patches for the current game. The clean image
is never modified: enabled IPS, BPS, and xdelta3 entries are applied in order when the disc
boots and the patch files stay in `patches/files/`. The window imports patches, enables or
disables entries, changes the order, removes entries, and verifies every file's SHA-256.
The library shows a **Patched** badge and Game Details shows the active status. The patch
set is recorded in save states, movies, and the netplay content fingerprint; a different
set warns on state load, fails movie verification, and rejects a netplay join. Hardcore
RetroAchievements is suspended for a patched session. Runtime patches currently require a
single-track ISO/IMG; convert BIN/CUE, CHD, CDI, NRG, MDS, or CCD first. CLI:
`patch import|list|enable|disable|remove|verify|scan|inspect` and `run --patch`. See
[`GamePatches.md`](GamePatches.md).

**Disc > Compatibility...** shows the embedded compatibility grade, playability notes,
known issues, and recommended BIOS, region, input devices, ARM and CEL timing, overscan
crop, and fix mode for the current game. **Apply Recommended Settings** writes only
per-game overrides and keeps any explicit region, BIOS, input, fix, timing, or overscan
override you already set. With **Apply built-in per-game fixes and configuration
automatically** enabled (the default), curated per-game timing and overscan
recommendations from the editable files in `<data-directory>/game-configs/<GAMEID>.json`
are also applied at game start when the title has no per-game profile and are what the
panel displays for configured games; explicit overrides and profiles always win and are
reported as kept. The release bundle ships loose seed files under
`game-configs/` for only the games that need special configuration, and missing seeds
are copied into your settings directory on startup without overwriting your edits.
Restart the game after applying saved settings; the panel never modifies the source
compatibility data. See
[`Compatibility.md`](Compatibility.md) §5.1.

Settings persist under the user local application data folder:

- Windows: `%LOCALAPPDATA%\5DO\settings.json`
- Linux/macOS: the equivalent local application data directory.
- Library metadata cache: `%LOCALAPPDATA%\5DO\library-cache.json`.
- Library disc-health cache: `%LOCALAPPDATA%\5DO\library-health.json`.

**Settings > Open Settings Folder** opens the active data directory (the folder holding
`settings.json`) in the system file manager. Subfolders such as `game-configs/`,
`states/`, `cheats/`, `patches/`, `nvram/`, and `covers/` live below that folder by
default; individual directories can be redirected in **Settings > Paths**, and
screenshots default to the user's Pictures folder. Per-game settings, profiles,
controller bindings, and disc-patch records are stored as one editable `<GAMEID>.json`
file per game under `game-configs/`; older `settings.json` per-game entries migrate
into that folder automatically. Each seeded file records `seedRevision` and
`seedRecommendationHash` so later releases can update untouched recommendations and merge
newly seeded default overrides once into unset fields without overwriting your edits.
Street Fighter II seed files ship a 250 ms per-game audio playback sync override. **Settings > Paths > Game configs** shows the current game's exact
JSON path and has an **Open folder** shortcut; **Disc > Per-Game Settings...** also shows
the path and has an **Open config file** button; the button creates the file for an
unseeded game if it does not exist yet. Config files keep unknown fields and external
edits are not overwritten by unrelated global saves; a newer-schema file is backed up as
`<GAMEID>.json.v<version>.bak`. **Settings > Save Slots...** before a disc is open shows
all games' existing slots, and legacy flat slots can be migrated from the CLI with
`state slots <dir> --game <id>`.

For a USB stick or self-contained folder, place an empty `portable.flag` next to the
executable or start with `--portable`. Settings, NVRAM, save states, cheats, library
state, and logs then stay beside the executable. `FIVEDO_DATA_DIR` selects an explicit
data folder for separate instances. `--config-profile <name>` (or `FIVEDO_PROFILE`)
uses `profiles/<name>/` under the data directory for an isolated named configuration;
`5do settings profiles` lists them. **Settings > Paths** selects a profile, sets it as
the next-launch default (`default-profile.txt`), creates a profile from the current
settings, opens the profiles folder, and imports/exports a self-contained settings JSON
that embeds per-game maps without reading or writing sibling config folders. The desktop takes an exclusive lock on the data
directory, so a second window using the same profile reports the owning process and
exits; start it with `--config-profile` or `FIVEDO_DATA_DIR` for an isolated second
instance. `FIVEDO_ALLOW_MULTIPLE=1` bypasses the lock for automation.
- Library favorites/play time/private notes: `%LOCALAPPDATA%\5DO\library-state.json`.
- Optional offline library metadata: `%LOCALAPPDATA%\5DO\library-metadata.json`.

**Settings > Emulation > Game profile** saves the current timing, CPU clock, region,
CD-DA, BIOS, fix, filter, high-resolution, input-device, and NVRAM choices for the disc,
or imports/exports the profile as JSON. A stored profile is applied the next time the
machine is created; the dialog states when a restart is required. Changing the **CPU
clock** multiplier for the running machine applies at the next frame boundary without
recreating it; a post-switch save state is deterministic and stock-speed runs are
unchanged. Per-game fix-mode overrides, automatic built-in per-game fixes and
configuration, audio enable/volume, high-resolution
mode, the timing profile, ARM/CLIO/CEL/CD timing, CD speed, NVRAM storage/version,
save/screenshot paths, input bindings, the library view mode, and the current slot are stored there.
NVRAM defaults to `nvram.ram` in the same directory. Choose **Settings > Emulation >
NVRAM storage > Per game** to keep each title's save data in
`nvram/per-game/<gameId>.<version>.ram`, or pick a version 0-9 for independent save
slots. The first per-game save copies the shared image so existing data is not lost.
**Settings > System > Export NVRAM...**, **Import NVRAM...**, and **Reset NVRAM** manage the current
image from the desktop shell; **Settings > System > BIOS / NVRAM Manager...** adds a layout-wide
list, per-image backup, import, reset, and delete, and a **Backup All...** action that
preserves the shared/per-game folder structure. The CLI can list, export, import, and
reset images with `nvram path|list|export|import|reset`.
The full `settings.json` schema, per-game override keys, input profile format, and
precedence rules are in [`Configuration.md`](Configuration.md).

The game library also shows a compact donation banner. **Donate** opens
[the 5DO donation page](https://www.purelogiccode.com/donate?app=5do), and
**I already donated** asks for the email used on the website and checks it through the
donation API. The email is stored only in the local settings file and is sent only when
checking a donation. A confirmed donation hides the banner; the close button hides it
until the next launch. The same actions are available under **Help > Donation Status...**
and **Help > Support 5DO...**.

## Support bundles

**Help > Save Diagnostics Bundle...** writes a zip with the current save state, frame,
logs, sanitized settings, and environment details. Use it when reporting a bug; paths
and the account name are replaced with placeholders. The CLI equivalent is
`5do diagnostics bundle --out support.zip`.

## Audio

The desktop app ships the OpenAL Soft 1.23.1 runtime, so live stereo output works
without a system OpenAL installation. Use Settings > Audio to enable/disable audio,
choose the output device, set a 20-500 ms buffer target, set the output volume, set the
CD-DA mix level, mute CD-DA, swap the left and right channels, and play a 1 s 440 Hz test
tone; the test reports the OpenAL error when no playback device is available. **Swap left
and right audio channels** exchanges the channels of the live output only: audio
recordings, the audio hash, frame hashes, and save states keep the emulated channel
order, and the setting applies while a game is running. Device and buffer changes
recreate only the host audio output, so the game keeps running. If no device is present,
the app logs/shows a waiting notice and starts playback when one appears; OS default
device changes, disconnects, and reconnects also recover in place with OSD/log notices.
An explicitly selected device that is unavailable falls back to the system default and
returns when it reappears. The emulated DSP still runs so games do not stall. **Refresh**
rescans devices after plugging in a headset.

CD-DA applies only while the disc is playing an audio track through PLAY_AUDIO. Most
3DO software reads audio sectors through READ_DATA and feeds the DSP itself. The volume
and mute values are stored in `settings.json` and in the CD save-state section.

The core produces exactly 44,100 stereo samples per emulated second, and the
dedicated core thread paces frames against that clock (falling back to 60 Hz when
no samples are available). The optional FPS overlay shows measured/target fps.

**Tools > Record Audio...** records the same 44.1 kHz DSP and CD-DA mix to a WAV file
while live output continues; click it again (or stop emulation) to finalize the file.
The CLI can write WAV files with `--audio wav --wav-out <path>` or play live with
`--audio openal --volume 0.5 --audio-device "<name>" --audio-buffer 50`.
`5do audio devices` lists the OpenAL playback devices. Add `--realtime` to pace a CLI run at the audio
clock; without it, the CLI runs as fast as possible and live audio is a short
burst. Use `--cd-volume 0..1` and `--mute-cd` to control the CD-DA mix independently.

To inspect a capture:

```powershell
dotnet run --project src/FiveDo.Cli -- audio analyze capture.wav --json
```

The report includes sample rate, channels, duration, peak, RMS, clipped/silent
frames, and DC offset. `run --json` includes the same statistics for WAV captures
and OpenAL dropped/underrun/queued/buffered counters plus estimated latency.

### Audio diagnostics tap

Set `FIVEDO_AUDIO_TAP` to a path prefix before launching the CLI with `--audio openal`
or the desktop app (which uses OpenAL when audio is enabled) to record the exact PCM
handed to OpenAL and a per-buffer timing log:

```powershell
$env:FIVEDO_AUDIO_TAP = "$PWD\artifacts\tap"
dotnet run --project src/FiveDo.Frontend.Avalonia
```

This writes `tap.wav` (the signal the emulator queued, before the driver and any
Bluetooth link) and `tap.csv` (elapsed time, buffer size, ring/queue depth,
underrun flag, peak, and OpenAL error per buffer). Comparing `tap.wav` with a
loopback recording of the output device separates emulator defects from driver,
Bluetooth, and speaker problems. The status overlay also shows a live peak meter
and the ring/queue/underrun/drop counters.

## Logs

**Logs** shows the in-memory Serilog log with level, category, search, auto-refresh,
and clear controls. The log records BIOS/disc loads, renderer initialization and
fallback, save/load, screenshots, input changes, and emulation faults.

Both apps also write rolling daily files (seven retained):

- Windows: `%LOCALAPPDATA%\5DO\logs\5do-YYYYMMDD.log`
- macOS: `~/Library/Logs/5DO/`
- Linux: `$XDG_STATE_HOME/5DO/logs` or `~/.local/state/5DO/logs`

Set `FIVEDO_LOG_DIR` to redirect the files. Warning-or-higher events are also sent
asynchronously to the bug-report service with environment, error, and exception
details; submissions are deduplicated for five minutes and capped at ten per minute.
Set `FIVEDO_BUG_REPORTS=0` or turn off **Settings > Privacy > Send automatic bug
reports** to disable submission; the setting is read at startup. CI and test runs disable
it automatically, and the CLI keeps JSON on stdout with concise errors on stderr.

### Usage statistics

On launch, 5DO sends the application id (`5do`) and version to the
ApplicationStats service so the project can track usage. No user, machine, or game
data is sent. Set `FIVEDO_STATS=0` or turn off **Settings > Privacy > Send launch
statistics** to opt out; the setting is read at startup. CI and test runs are disabled
automatically. Override the endpoint, key, or id with `FIVEDO_STATS_ENDPOINT`,
`FIVEDO_STATS_API_KEY`, and `FIVEDO_STATS_APPLICATION_ID`. **Settings > Privacy > Clear
saved token** removes the stored RetroAchievements token when you choose OK. The token
itself is kept in Windows DPAPI, the macOS Keychain, or libsecret rather than
`settings.json`; the Privacy page shows the active backend.

**Settings > Privacy > What is sent** expands a read-only preview of both POST bodies,
generated from the current build and machine. The bug-report preview shows the real
environment block with a labelled example warning and exception; the launch-statistics
preview contains only the application id and version. The API keys and
RetroAchievements token are not part of either body. The bug-report environment block
does include the application base directory and temp path. Opening the preview does not
send a request.

## 3DO M2

The pure C# `FiveDo.M2` sibling core boots Konami M2 arcade sets and the home
FZ-35S/prototype track. Open **File > Boot 3DO M2 Set...** to choose a ROM ZIP and
optional CHD/ISO disc, or let the library scanner pair an M2 ROM ZIP with its set disc
folder (the entry shows a **3DO M2** badge). M2 runs in the unified main emulation view
with header pause/stop, ten save slots, screenshots, Escape pause/stop, live audio, and
automatic EEPROM/timekeeper/battery NVRAM persistence.

Default M2 input maps the arrow keys, `Z`/`X`/`C`/`A`/`S`/`D` buttons, `F`/`Space`
trigger, `Enter`/`D1`/`NumPad1` start, `D5` coin, `D6`-`D8` service buttons, `Q` aim up,
`E` reload, the mouse for light-gun aiming/trigger, and the first controller for pad
buttons/stick/start/select/aim/reload. Choose **Emulation > 3DO M2 Input...** to remap
keyboard keys and gamepad controls per action, configure the home control-port pad
count (1-4) and pods (mouse, stereo glasses, analog stick, steering wheel, light gun,
keyboard, splitter), and optionally override the board DIP switch byte. The dialog can
apply built-in presets and load, save, delete, import, or export named profiles
(`<data>/m2-input-profiles`); changes apply to a running session immediately and are
stored in `settings.json` under `M2Input`.

**Emulation > 3DO M2 Manager...** lists the ten per-set save slots with file and payload
metadata. With a running session for the selected set it can save the current state to a
slot or load a slot; slots can also be deleted (two-click confirm). The dialog shows the
persisted `eeprom.bin`, `timekeeper.bin`, and `battery.bin` files and resets NVRAM to
board defaults, restoring the live devices when that set is running. The CLI exposes the
same facilities through
`5do m2 info|verify|run|smoke|slots|nvram|autosave|diagnostics|state inspect`, including
M2 input scripts (`--input-script`), rolling autosave load/save (`--autosave-in`/
`--autosave-out`) with `m2 autosave path|reset`, and JSON diagnostic reports; see
[CliReference.md](CliReference.md) for the script format, options, and JSON output.
`5do selftest` includes headless M2 catalog, input-mapping, input-script,
storage-path, and state round-trip checks so a release bundle verifies the M2 core
without user-supplied media. **Help > Save Diagnostics Bundle...** during an M2
session includes `m2.json`, `m2-state.bin`, and `frame.png` for support reports.

## CLI

Common commands:

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin --frames 600 --frame-out frame.png
dotnet run -c Release --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin --frames 600 --prefetch --high-res
dotnet run -c Release --project src/FiveDo.Cli -- info game.chd --json
dotnet run -c Release --project src/FiveDo.Cli -- bios info panafz1.bin
dotnet run -c Release --project src/FiveDo.Cli -- bios scan bios --json
dotnet run -c Release --project src/FiveDo.Cli -- run game.chd --bios-auto bios --frames 600
dotnet run -c Release --project src/FiveDo.Cli -- state inspect quick.tdos
dotnet run -c Release --project src/FiveDo.Cli -- bench --frames 600
dotnet run -c Release --project src/FiveDo.Cli -- selftest
```

Audio backends: `--audio null|wav|openal`, `--wav-out`, `--volume`, `--realtime`.
Diagnostics: `--watch-lowmem`, `--dump-ram`, `--dump-dsp`, `--trace-frames`, `--poke`,
`--capture-dir`, `--capture-every`, `--input-script`, and `--autopilot road`. See
[`CliReference.md`](CliReference.md) for the full command/option/JSON reference and
[`Diagnostics.md`](Diagnostics.md) for trace formats; [`TestCorpus.md`](TestCorpus.md)
has the local corpus commands and script format.

Input scripts use **absolute emulated frame numbers** by default. When a run starts
from `--state-in`, the first executed frame is the state's saved frame count, so a
script that starts at `0` applies its last entry immediately. Add
`--script-base state` to shift the whole script by the loaded state's frame count;
for example, `0 A` then applies on the first frame after the state loads. `run
--json` reports `cdStatus` and `cdPoll`; a static READ_ID-only wait shows
`cdStatus=0xE1` and `cdPoll=0x0C`.

## Troubleshooting

- **"Load a BIOS first"**: open a BIOS before pressing Play, or set a BIOS folder with
  auto-selection enabled. Check the scan result if the folder contains renamed dumps.
- **Disc error**: verify the image is a 3DO disc and that the BIOS is compatible. CHD
  must be a CD image, not a DVD/HDD/raw image.
- **OpenGL unavailable**: update the GPU driver. The CPU fallback still runs; check
  **Logs** for the exact initialization error.
- **No gamepad input**: check that the controller is connected before starting the
  emulator, and review the **Gamepad** tab in **Input**. Linux users may need the
  `input` group.
- **Save state rejected**: states are tied to a BIOS/disc hash; the loader warns on a
  BIOS or emulator-version mismatch but still loads when possible. A different disc is
  recorded in the header but not rejected, so verify the slot metadata. See
  [`SaveStates.md`](SaveStates.md).
- **xBR/HQx/MMPX/FSR is slow**: use SharpBilinear or Accurate at 4K, or lower the output
  resolution. HQx is a GPU pass now; FSR and the larger HQx targets are the most
  expensive opt-in modes on weak GPUs.

For a full symptom-by-symptom guide, see [`Troubleshooting.md`](Troubleshooting.md).
For traces, dumps, and probes, see [`Diagnostics.md`](Diagnostics.md).

## Legal

5DO is distributed under the FreeDO modified GNU LGPL; see [`LICENSE`](https://github.com/purelogiccode/5DO/blob/master/LICENSE).
FreeDO/4DO are not standard OSI-licensed projects. Read
[`THIRD-PARTY-NOTICES.md`](https://github.com/purelogiccode/5DO/blob/master/THIRD-PARTY-NOTICES.md) and
[`Licensing.md`](Licensing.md) before distributing builds. "3DO" and "Panasonic" are
trademarks of their respective owners; this project is not affiliated with or endorsed
by them.
