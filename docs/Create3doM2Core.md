# Creating a 3DO M2 core for 5DO

**Status:** research/design document — not implemented  
**Date:** 2026-11-30  
**Scope:** Konami M2 arcade support first; home-console M2 as a separate research track  
**Related:** [ImplementationPlan.md](ImplementationPlan.md), `References/3DO-M2/`

> This document records the research, the verified facts, the licensing constraints,
> and the recommended architecture. It does not change 5DO's scope or license, and it
> does not contain ROMs, BIOS images, or game data.

---

## Contents

1. [Executive summary](#1-executive-summary)
2. [What the 3DO M2 actually is](#2-what-the-3do-m2-actually-is)
3. [Public emulation status](#3-public-emulation-status)
4. [Full MAME Konami M2 set list](#4-full-mame-konami-m2-set-list)
5. [What MAME does not cover](#5-what-mame-does-not-cover)
6. [Architecture options](#6-architecture-options)
7. [Recommended design: a sidecar `m2core`](#7-recommended-design-a-sidecar-m2core)
8. [Integrating with 5DO](#8-integrating-with-5do)
9. [Bridge protocol](#9-bridge-protocol)
10. [Licensing and distribution](#10-licensing-and-distribution)
11. [Roadmap and effort](#11-roadmap-and-effort)
12. [Testing plan](#12-testing-plan)
13. [Media, ROMs, and legal sourcing](#13-media-roms-and-legal-sourcing)
14. [Risks and open questions](#14-risks-and-open-questions)
15. [Reference inventory](#15-reference-inventory)
16. [Suggested reply to the feature request](#16-suggested-reply-to-the-feature-request)
17. [Appendix A — MAME source facts](#appendix-a--mame-source-facts)
18. [Appendix B — Glossary](#appendix-b--glossary)
19. [Appendix C — Decision log](#appendix-c--decision-log)

---

## 1. Executive summary

The 3DO M2 is **not** an incremental upgrade to the original 3DO. It shares the brand
and the Portfolio OS lineage, but it uses a different CPU architecture, different
graphics hardware, different audio hardware, a different CD path, and a different boot
process. M2 support cannot be added to 5DO's ARM60/CEL core; it requires a **sibling
emulation core** behind the same frontend.

As of 2026-11-30:

- **MAME** emulates the **Konami M2 arcade board**. MAME 0.289 (2026-07-30) brought
  major speedups, but several sets are still flagged **not working**.
- **The Konami M2 MiSTer core** (2026-11-21) runs six Konami M2 games on FPGA (Tobe!
  Polystars, Total Vice EBA, Battle Tryst, Evil Night, Hell Night, and Heat of Eleven
  '98), including Battle Tryst and Heat of Eleven, which MAME still flags. It is not a
  software emulator and does not target the home console.
- **The IMSA recomp** is a single-game static recompilation of an unreleased prototype.
  It is not a general M2 emulator.
- **No general-purpose 3DO M2 home-console emulator exists publicly.** MAME's `3do_m2`
  entry is commented out and has no working machine configuration.

The recommended engineering path is:

1. Build a **minimal MAME-derived C++ core** containing only the `konamim2` driver and
   its dependency closure.
2. Run it as a **separate process** (`m2core`) and connect it to 5DO through shared
   memory and a small command/input protocol.
3. Add a generic core-runner/frame-sink abstraction to 5DO so the existing 3DO core and
   the M2 sidecar can coexist.
4. Keep 5DO under its current license. Do **not** link MAME-derived GPL code into 5DO,
   and do **not** attempt to relicense 5DO without the upstream rights holders.

This gets the five Konami arcade titles running in weeks rather than the many months a
C# port would take. It does **not** get the unreleased home-console prototypes from the
feature request (IMSA, Ironblood, ClayFighter Extreme, D2 demos, FZ-21S/FZ-35S kiosk
discs). Those require a separate home-console boot/I/O track.

---

## 2. What the 3DO M2 actually is

### 2.1 Hardware overview

| Block | Details |
|---|---|
| CPU | 2 × PowerPC 602, 66.6667 MHz, single-precision FPU, 4 KB I-cache + 4 KB D-cache |
| Bus | 33.33 MHz, 64-bit, big-endian |
| RAM | Two banks; 8 MB each on most Konami games, 4 MB each on Tobe! Polystars |
| Boot ROM | 2 MB, mapped at `0x20000000` and `0xfff00000` |
| BDA | Bulldog ASIC: PowerBus interrupts, memory controller, VDU, control ports, MPEG, CDE |
| TE | Bulldog Triangle Engine: command-list parser, setup engine, edge walker, texture mapper, destination blender |
| TRAM | 16 KB on-chip texture RAM; 256-entry (1 KB) PIP palette RAM |
| Framebuffer | 16-bit RGB555 or 32-bit, with a 16-bit Z-buffer |
| Video | VDU display lists in RAM; 768×262 at 59.36 Hz; 640×240 visible on the arcade board |
| Audio | DSPP ("Bulldog DSP"); Konami boards add a YMZ280B and CD-DA on some titles |
| CD | CDE ASIC + Panasonic CR589 ATAPI drive |
| MPEG | Dedicated MPEG decoder; Battle Tryst uses it for FMV |
| OS | Portfolio OS v3.0 (Items, Folios, tasks, message ports, IOReq device model) |

The TE is **not** PowerVR-derived. It is 3DO's own fixed-function rasterizer; the public
patent is `WO1996036011A1`. The "PowerVR-era texturing" description that circulates in
forum posts is inaccurate.

### 2.2 Why it cannot be built "on top of" the 3DO core

| Component | Original 3DO (1993) | 3DO M2 / Konami M2 (1997) |
|---|---|---|
| CPU | ARM60 @ 12.5 MHz | 2 × PowerPC 602 @ 66.67 MHz |
| Graphics | CEL engine (quads/sprites) | Bulldog TE (triangles) |
| Audio | Clio/Madam custom DSP | DSPP + optional YMZ280B + CD-DA |
| OS | Portfolio 2.x | Portfolio 3.0 |
| Media | 3DO CD format | CDE/CR589, CHD images in MAME |

There is no shared instruction set, memory map, graphics command format, audio format,
or boot path. The correct shape is a **sibling core**, not a new device inside
`FiveDoMachine`.

### 2.3 Konami arcade board vs home console

The Konami M2 arcade board uses the same core silicon (PPC602, BDA, TE, DSPP, CDE) but
adds:

- JAMMA I/O and Konami-specific I/O boards.
- Konami EEPROM and Dallas/M48T58 timekeeper NVRAM.
- A YMZ280B sample chip on some titles.
- Light-gun inputs.
- A CR589 ATAPI CD drive.
- Arcade boot ROMs (`623b01.8q`, `636a01.8q`).

The cancelled Panasonic home console/kiosk units (FZ-21S, FZ-35S) use a different boot
ROM, controller I/O, and CD interface. MAME does not implement them. The commented-out
`3do_m2` entry references `fz35_jpn.bin`, but it has no working machine config.

---

## 3. Public emulation status

### 3.1 MAME

- MAME 0.289 released **2026-07-30** with major Konami M2 speed improvements.
- Current master at the time of writing: `a914b3e285d65bfc84b7530b8917c24efe9dfa08`
  (2026-11-30).
- The driver is `src/mame/konami/konamim2.cpp`; the devices are in
  `src/mame/konami/3dom2.cpp` and `3dom2_te.cpp`.
- MAME 0.289 does **not** flag all five titles as working. See the table in §4.

Open driver TODOs in `konamim2.cpp`:

- Heat of Eleven '98 soft-lock when selecting Japan as a team.
- Incorrect speed in Tobe! Polystars.
- Texture compression.
- CD images.
- PowerPC 602 "Protection Only" mode handling.

Open TE TODOs in `3dom2_te.cpp`:

- Long-vertex and point command formats call `fatalerror`.
- "Regular texture not supported."
- Several texture filters are stubs.
- Compressed texture loading is unfinished.
- The TE runs a command list synchronously inside the CPU write that starts it, so no
  TE time passes. MAME is a behavioral reference, not a complete hardware model.

### 3.2 Konami M2 MiSTer core

- Repository: `decoryah/Arcade-KonamiM2_MiSTer`, pinned at
  `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea` (2026-11-21).
- Reports all six Konami M2 games it targets supported, tested, and working on real
  MiSTer hardware, with music and sound effects.
- Tobe! Polystars runs at full speed (measured 154.8 s vs 173.6 s on the real board for
  stage 3 — 112%).
- Battle Tryst's MPEG movies require the `m2mpegd` helper on the MiSTer ARM.
- Total Vice JAD/AAB/UAC are not supported, matching MAME's flags.
- Written from MAME 0.289 as the reference, with MAME's gaps filled in from hardware
  testing.
- License: **GPL-3.0**. Use it as a behavioral reference and test oracle; do not
  translate its RTL/C++ into an LGPL codebase.

### 3.3 IMSA static recompilation

- Repository: `rsantos722/imsa-wcr-m2-recomp`, pinned at
  `6147f7659acb1ca5f73b7e934f8e336c9e85c292` (2026-11-22).
- Static recompilation of the unreleased *IMSA World Championship Racing* and its
  companion *shooter2d*.
- MIT-licensed code and documentation.
- Not an emulator; it executes recompiled guest code with a Portfolio OS shim layer.
- Its `docs/m2/` write-ups are the most detailed public notes on PPC602, the TE/CLT,
  DSPP audio, Portfolio OS, IFF, MPEG, and OperaFS.

### 3.4 Common claims that need correction

| Claim | Reality |
|---|---|
| "MAME 0.289 runs all five M2 games at full speed." | MAME 0.289 greatly improved speed, but the driver still flags Battle Tryst, Heat of Eleven, and Total Vice JAD/AAB/UAC as not working. The MiSTer core is what reports all six games working (Total Vice in its EBA version). |
| "MAME's `konamim2` is a shared BIOS set." | `konamim2.cpp` is the driver source file. There is no `konamim2` MAME set. Boot ROMs are `623b01.8q` and `636a01.8q`, loaded per game. |
| "The M2 uses PowerVR-era texturing." | No. The TE is 3DO's own fixed-function rasterizer (TRAM, PIP palette, destination blender). |
| "MAME emulates the M2 home console." | No. The `3do_m2` entry is commented out and references an unsupported `fz35_jpn.bin`; there is no working machine config. |
| "M2 support can be added to the 3DO core." | No. It is a different CPU, bus, graphics pipeline, audio path, and OS. It needs a sibling core. |

---

## 4. Full MAME Konami M2 set list

Verified from `konamim2.cpp` at MAME master `a914b3e` (2026-11-30). There are **5
titles, 9 active sets** (5 parents + 4 active clones), plus 2 disabled clones and a
disabled home-console stub.

### 4.1 Active sets

| MAME set | Parent / clone | Title (MAME description) | Version | Boot ROM | Other files in the ZIP | CHD | MAME flags |
|---|---|---|---|---|---|---|---|
| `polystar` | parent | Tobe! Polystars (ver JAA) | Japan | `623b01.8q` | `93c46.7k` EEPROM | `623jaa02` * | imperfect timing, imperfect sound |
| `totlvice` | parent | Total Vice (ver EBA) | Europe | `623b01.8q` | `93c46.7k` EEPROM, `639jaa02.bin` YMZ280B | `639eba01` * | imperfect timing |
| `totlvicu` | clone of `totlvice` | Total Vice (ver UAC) | USA | `623b01.8q` | `639jaa02.bin` YMZ280B | `639uac01` * | not working, imperfect timing |
| `totlvica` | clone of `totlvice` | Total Vice (ver AAB) | Asia | `623b01.8q` | `639jaa02.bin` YMZ280B | `639aab01` | not working, imperfect timing |
| `totlvicj` | clone of `totlvice` | Total Vice (ver JAD) | Japan | `623b01.8q` | `639jaa02.bin` YMZ280B | `639jad01` * | not working, imperfect timing |
| `btltryst` | parent | Battle Tryst (ver JAC) | Japan | `636a01.8q` | `93c46.7k` EEPROM, `m48t58` timekeeper | `636jac02` | not working, imperfect timing, imperfect graphics |
| `heatof11` | parent | Heat of Eleven '98 (ver EAA) | Europe | `636a01.8q` | `93c46.7k` EEPROM, `dallas.5e` timekeeper | `703eaa02` | not working, imperfect timing, imperfect graphics |
| `evilngt` | parent | Evil Night (ver UBA) | USA | `636a01.8q` | `93c46.7k` EEPROM, `m48t58y.9n` timekeeper, `810a03.16h` YMZ280B | `810uba02` | imperfect timing |
| `hellngt` | clone of `evilngt` | Hell Night (ver EAA) | Europe | `636a01.8q` | `93c46.7k` EEPROM, `m48t58y.9n` timekeeper, `810a03.16h` YMZ280B | `810eaa02` | imperfect timing |

`*` = CHD marked `BAD_DUMP`.

Notes:

- The two boot ROMs are shared across titles: `623b01.8q` for Polystars and the Total
  Vice family, `636a01.8q` for Battle Tryst, Heat of Eleven, Evil Night, and Hell Night.
- Region letters are the Konami version-code convention (J/E/U/A) in the disc serial;
  MAME's descriptions only give the version code.
- Every active set needs the ROM ZIP **and** its CHD. The ZIP has the boot ROM plus
  board-specific EEPROM/timekeeper/sound ROMs; the CHD is the game disc.
- `polystar`, `totlvice`, `totlvicu`, and `totlvicj` have `BAD_DUMP` CHDs.

### 4.2 Defined but disabled

| MAME set | Parent | Title | Why disabled |
|---|---|---|---|
| `totlvicd` | clone of `totlvice` | Total Vice (ver EAD) | `#if 0` ROM block; dumped but not converted to CHD; GAME line commented out |
| `btltrysta` | clone of `btltryst` | Battle Tryst (ver JAA) | `#if 0` ROM block; GAME line commented out |
| `3do_m2` | — | 3DO M2 / Panasonic FZ-35S | `#if 0` ROM block; `CONS` line commented out with `NOT_WORKING \| IMPERFECT_TIMING \| NO_SOUND`; references `fz35_jpn.bin` |

The `3do_m2` stub is the only home-console entry in the file. It has no working machine
config, no controller/CD implementation, and its BIOS is not a supported dump. Do not
treat it as home-console support.

### 4.3 What "5 games" means

The five commercial titles are:

1. Tobe! Polystars
2. Total Vice
3. Battle Tryst
4. Evil Night
5. Heat of Eleven '98

Hell Night is the European version of Evil Night and is a clone set, not a sixth title.
Total Vice has multiple regional revisions (`totlvicu`, `totlvica`, `totlvicj`, plus
disabled `totlvicd`). Counting regional variants, MAME has nine active sets; the MiSTer
core supports six sets (the five titles plus Hell Night, with Total Vice in its EBA
version).

---

## 5. What MAME does not cover

MAME's Konami driver is arcade-specific:

- JAMMA I/O, Konami I/O boards, light guns.
- Konami EEPROM and M48T58/Dallas timekeeper.
- CR589 ATAPI CD drive.
- YMZ280B on some titles.
- Arcade boot ROMs.

It does **not** cover:

- Cancelled Panasonic home console units (FZ-21S, FZ-35S).
- Kiosk/Tarantula developer hardware.
- Prototype discs such as *IMSA World Championship Racing*, *Ironblood*,
  *ClayFighter Extreme*, and the *D2* tech demos.

Those need:

- The home-console boot ROM and boot sequence.
- The home-console controller/input path.
- The home-console CD interface and media format.
- The Portfolio OS v3.0 boot modules and device drivers.

The IMSA recomp documentation and the leaked Portfolio OS source are the best public
starting points for that track, but it remains a research project.

---

## 6. Architecture options

### 6.1 Why not extend `FiveDoMachine`

`FiveDoMachine` is an ARM60/CEL machine. Its buses, CPU backend, Clio/Madam devices,
VdlFrame pipeline, and state format are 3DO-specific. Adding M2 devices to it would
create a second, incompatible machine inside the same type and complicate every
subsystem. The M2 core must be a sibling implementation behind the frontend.

### 6.2 Options compared

| Option | Effort | Performance | License | Maintainability |
|---|---|---|---|---|
| **A. Minimal MAME executable + IPC/shared memory** | Medium | Best (MAME DRC) | Separate GPL/BSD process; clean | Fork pinned; rebase occasionally |
| **B. libretro-mame + libretro host** | Low–medium | Best | GPLv2+; separate process recommended | Tracks upstream; large binary |
| **C. Fork MAME with a custom OSD** | Medium–high | Best | GPLv2+; separate process if bridged | You maintain the OSD/fork |
| **D. Extract BSD-3-Clause M2/PPC/DSPP into your own C++ HAL** | High | Good | BSD-3-Clause subset (audit) | Clean long-term, small |
| **E. Port to C#** | Very high | Poor unless JIT | 5DO-native | Most integrated, most work |

### 6.3 Why C++ reuse is the right first move

MAME already has:

- A working dual-PPC602 configuration.
- A dynamic recompiler (`ppcdrc.cpp`) that makes 66 MHz PowerPC practical.
- The Bulldog BDA/TE/CDE/VDU/MPEG devices.
- The DSPP audio CPU.
- CR589/CHD and Konami I/O.

Reimplementing all of that in C# before running a single game is a multi-month project
with a high risk of being too slow. Reusing the C++ core as a separate process gets
playable results first; a native extraction can follow if needed.

---

## 7. Recommended design: a sidecar `m2core`

### 7.1 Process model

```
┌──────────────────────────────┐        ┌──────────────────────────────┐
│ 5DO frontend (C#/Avalonia)   │        │ m2core (C++ / MAME-derived)  │
│                              │        │                              │
│  M2CoreRunner                │  cmd   │  MAME core                   │
│    ├─ command channel ───────┼───────▶│  konamim2 driver             │
│    ├─ input block ───────────┼───────▶│  PPC602 DRC                  │
│    ├─ video ring ◀───────────┼────────│  BDA / TE / VDU / DSPP       │
│    └─ audio ring ◀───────────┼────────│  CDE / CR589 / CHD           │
│                              │        │                              │
│  existing FiveDoMachine      │        │  no 3DO ARM60 code           │
└──────────────────────────────┘        └──────────────────────────────┘
```

The two processes communicate through:

- A control channel (stdin/stdout JSON lines, or a local socket).
- Shared memory for video frames and audio samples.
- A fixed-size input block written by 5DO and read by the core each frame.

This keeps 5DO's license and crash domain separate from the GPL/BSD core.

### 7.2 Building the minimal core

MAME supports driver-only builds:

```sh
make SUBTARGET=m2 SOURCES=src/mame/konami/konamim2.cpp REGENIE=1
```

This resolves the driver's dependency closure and produces an executable named for the
subtarget. It still links the full MAME framework: the tree has 237 source files in
`src/emu`, 829 in `src/lib`, and 374 in `src/osd` (the build compiles the dependency
closure, not all of them), plus the device dependencies. It excludes the other drivers,
but expect a binary of tens of MB, not a tiny library.

For a first smoke test:

```sh
m2 -rompath <roms> -verifyroms polystar
m2 polystar -rompath <roms>
```

On Windows, use MAME's MSVC or MinGW build flow; the exact make target depends on the
toolchain. Pin the MAME commit and record it in the build script.

### 7.3 What "minimal" does and does not mean

It means:

- Only the `konamim2` driver (and its dependencies) is compiled.
- No MESS systems, no UI, no debugger unless needed.
- A smaller binary and faster build than full MAME.

It does not mean:

- A reusable library. MAME is an executable with global state.
- A stable C API.
- A small amount of code. The framework is the bulk.

If you need a true library, use `libretro-mame` or extract the BSD-3-Clause device code
into your own HAL (Option D).

---

## 8. Integrating with 5DO

### 8.1 Current coupling

- `FiveDo.Host/CoreRunner.cs` constructs and runs a `FiveDoMachine`; its constructor
  takes `FiveDoMachine` directly.
- `FiveDo.Frontend.Avalonia/Views/MainWindow.axaml.cs` creates `FiveDoMachine` and
  `CoreRunner` directly when a game starts.
- `FiveDo.Core/Interfaces/IFrameSink.cs` receives a 3DO-specific `VdlFrame`.
- `FiveDo.Core/Interfaces/IAudioSink.cs` receives packed 32-bit stereo samples.
- The 5DO state format (`StateFormat`, `StateWriter`, `StateReader`) is 3DO-specific.

There is no `IEmulatorCore` abstraction today. Adding one is a refactor, not a rewrite.

### 8.2 Suggested abstraction

Introduce a minimal runner interface, for example:

```csharp
public interface ICoreRunner : IDisposable
{
    void Start();
    void Pause();
    void Resume();
    void Reset();
    void Stop();

    void SetInput(InputState state);
    void RunFrame();

    event Action<CoreFrame> FrameReady;
    event Action<AudioBuffer> AudioReady;
    event Action<CoreStatus> StatusChanged;
}
```

`CoreFrame` should be format-agnostic:

```csharp
public readonly record struct CoreFrame(
    int Width,
    int Height,
    int Stride,
    PixelFormat Format,   // Rgb565, Rgb555, Bgra8888, ...
    ReadOnlyMemory<byte> Pixels,
    long Sequence);
```

Then:

- Keep `CoreRunner` as the 3DO implementation.
- Add `M2CoreRunner` as the sidecar implementation.
- Adapt `VdlFrame` to `CoreFrame` for the existing path.
- Adapt the M2 video ring to `CoreFrame` for the new path.

### 8.3 Video

- M2 arcade output is 640×240 visible (768×262 total), 16-bit RGB555 or 32-bit.
- Present the latest completed frame; the core may produce frames at 59.36 Hz.
- Use a triple-buffered shared-memory ring with a sequence number and a "written"
  flag. 5DO copies/upload only when the sequence changes.
- Reuse 5DO's OpenGL/Vulkan/D3D presentation path; avoid letting the core open its own
  window in the final design. Window embedding is acceptable for a prototype only.

### 8.4 Audio

- DSPP output is stereo; resample to 5DO's output rate (typically 48 kHz) if needed.
- Use a shared-memory ring of interleaved `short` samples with read/write indices.
- Let the audio clock and video clock drift-correct; do not block the core on the
  frontend.
- MAME's `-sound none` is useful for a video-only bring-up, but not for the final
  integration.

### 8.5 Input

- Map arcade controls to 5DO's keyboard/gamepad abstraction.
- Light guns need absolute coordinates and trigger/ pedal states; map mouse position
  and buttons.
- Define a per-core input descriptor so the UI can show the right labels.
- Send a fixed-size input block once per frame, before `RunFrame`.

### 8.6 Media and library

- A M2 game is a **set**: a ROM ZIP plus a CHD. The ZIP contains the boot ROM and board
  ROMs; the CHD contains the disc.
- Add a "Konami M2 (arcade)" platform to the library scanner.
- Store the set name (`polystar`, `evilngt`, ...) and the CHD path.
- Pass MAME a `rompath` containing the ZIP and the CHD directory.
- Do not try to feed MAME a raw ISO/CUE; its CR589 path expects a CHD. `chdman` can
  create/verify CHDs.
- For the home-console track, the media model is different (ISO/CUE/OperaFS).

### 8.7 Save states

- MAME has its own save-state mechanism; 5DO's format is not compatible.
- For the MVP, use core-owned sidecar states (one file per set/slot) and expose
  save/load through the bridge.
- Later, either map MAME states into 5DO's state container or keep them separate.
- Do not promise cross-core state compatibility.

### 8.8 Packaging

- Ship `m2core` as a separate executable with its own license and source offer.
- Keep the 5DO binary and the M2 core in separate directories.
- Include MAME's GPL-2.0+ notice, the BSD-3-Clause notices for the M2/PPC/DSPP files,
  and the exact source commit.
- Provide the corresponding source for the M2 core (GPL obligation).
- Do not describe the combined package as a single GPL-licensed work unless the
  licensing review says so.

---

## 9. Bridge protocol

### 9.1 Control channel

Use JSON lines over stdin/stdout or a local socket. Minimum commands:

```json
{"cmd":"load","set":"polystar","rompath":"...","chd":"..."}
{"cmd":"reset"}
{"cmd":"pause"}
{"cmd":"resume"}
{"cmd":"run_frame"}
{"cmd":"save_state","path":"..."}
{"cmd":"load_state","path":"..."}
{"cmd":"set_input","port":1,"buttons":123,"gun_x":320,"gun_y":120}
{"cmd":"quit"}
```

The core replies with:

```json
{"ok":true}
{"event":"ready","width":640,"height":240,"format":"rgb555","fps":59.36}
{"event":"error","message":"..."}
```

### 9.2 Video ring

Suggested shared-memory layout:

```
Header:
  magic, version
  width, height, stride, format
  write_index, read_index
  frame_sequence[3]
  frame_ready[3]
Buffers:
  3 × (stride × height) bytes
```

The core writes a completed frame into the next free buffer, updates the sequence, then
publishes the index. 5DO reads the latest published buffer and copies/uploads it.

### 9.3 Audio ring

```
Header:
  magic, version
  sample_rate, channels, sample_format
  write_index, read_index
  capacity_samples
Buffer:
  interleaved int16 samples
```

The core writes; 5DO reads. Handle wraparound and underruns explicitly. Do not use a
blocking pipe for audio.

### 9.4 Input block

```
u32 version
u32 player_count
per player:
  u32 buttons
  i16 gun_x, gun_y
  u8  gun_trigger
  u8  reserved
```

Write the block atomically (double-buffer or seqlock) before `run_frame`.

### 9.5 Timing and pacing

- The core owns emulation timing; 5DO requests frames or lets the core run freely.
- If 5DO requests one frame at a time, the core must be able to run the MAME scheduler
  for exactly one frame. MAME's `video_manager` is designed around its own loop; a
  custom OSD or a small modification is needed. This is the main integration risk.
- Alternative: let the core run continuously and stream frames; 5DO drops stale frames
  when it is behind. This is how libretro works and is simpler to make robust.
- Start with continuous streaming; add frame stepping later for debugging/TAS.

---

## 10. Licensing and distribution

> This is an engineering note, not legal advice. The FreeDO terms are restrictive;
> consult a lawyer before distributing a combined package.

### 10.1 5DO's license

5DO is **not** under a standard OSI license. The root `LICENSE` is the **FreeDO modified
GNU LGPL**:

- The FreeDO authors reserve the right to develop closed-source derivatives.
- Non-commercial use must include full credits.
- Commercial use is forbidden without the owners' approval.
- These terms take precedence over the GNU LGPL where they conflict.

`docs/Licensing.md` records the 2026-11-25 `REL-13` review:

- The project **retained** the FreeDO modified GNU LGPL.
- Written rights-holder permission has not been obtained.
- A clean-room replacement has not been performed.
- The project license "cannot be more permissive than the upstream terms allow."
- Official Debian/Ubuntu/Fedora/openSUSE/Flathub channels remain not eligible.

**Consequence:** "we can change the license" is not a unilateral project decision. The
FreeDO-derived core cannot be relicensed to GPL-2.0+ without the upstream rights
holders' permission. The 5DO-authored code could be relicensed with contributor
consent, but that does not free the FreeDO-derived portions.

### 10.2 MAME's license

- MAME **as a whole** is GPL-2.0+ because it contains files under multiple
  GPL-compatible licenses.
- Over 90% of files, including core files, are BSD-3-Clause.
- The M2 driver, PPC602 core, and DSPP files in `References/3DO-M2/MAME` carry
  `// license:BSD-3-Clause` headers.
- A MAME-derived executable must be distributed under GPL-2.0+ with source and notices.
- If you extract only BSD-3-Clause files, you may use them under BSD-3-Clause with the
  copyright notices, but you must audit the full dependency closure: some MAME files and
  third-party libraries are GPL-2.0+ or have other terms.

### 10.3 Can the M2 core be linked into 5DO?

Legally risky:

- The combined work would have to satisfy GPL-2.0+ **and** the FreeDO non-commercial
  terms.
- GPL-2.0 forbids additional restrictions; the FreeDO non-commercial restriction is an
  additional restriction.
- Without permission from both rights-holder groups, do not link them into one binary.

The clean pattern is the same one 5DO already uses for the 4DO game database: keep the
GPL-2.0 component separate (separate process or separate data file), document the
licenses, and ship the corresponding source.

### 10.4 Other licenses

| Component | License | Use |
|---|---|---|
| MAME M2/PPC/DSPP files | BSD-3-Clause | Safe to port with notices |
| MAME build as a whole | GPL-2.0+ | Separate executable, source offer |
| MiSTer core | GPL-3.0 | Behavioral reference only; do not copy into LGPL code |
| IMSA recomp docs | MIT | Reference; retain notice |
| Portfolio OS snapshot | proprietary/leaked | Reference only; do not redistribute |
| PowerPC 602 manual, M2 SDK PDFs | public documents | Reference; check archive terms |
| M2 BIOS/ROMs/CHDs/ISOs | copyrighted | User-supplied only |

---

## 11. Roadmap and effort

Estimates are rough, for one experienced developer, Windows first.

### Phase 0 — Core smoke test (1–3 days)

- Pin MAME commit.
- Build `SUBTARGET=m2`.
- Run `polystar` with a verified ZIP + CHD.
- Confirm video/audio/input in the standalone build.

Exit criteria: the game boots and plays in the minimal MAME build.

### Phase 1 — Sidecar skeleton (1–2 weeks)

- Add `m2core` process wrapper.
- Control channel: load/reset/pause/run/quit.
- Shared-memory video ring.
- 5DO test harness that displays frames.

Exit criteria: 5DO shows live M2 video.

### Phase 2 — Audio and input (1–2 weeks)

- Audio ring and resampling.
- Input block and mapping.
- Pause/reset/volume.

Exit criteria: playable with sound and controls.

### Phase 3 — Library and packaging (1–3 weeks)

- "Konami M2 (arcade)" platform.
- ZIP+CHD pairing and validation.
- Separate binary packaging and license notices.
- Error reporting and logs.

Exit criteria: install, scan, launch, play from the 5DO UI.

### Phase 4 — Polish (2–6 weeks)

- Save states.
- Light guns.
- Per-game input profiles.
- Frame pacing, fast-forward, screenshots.
- All active sets; document which are flagged not working.

Exit criteria: release-quality arcade M2 support.

### Phase 5 — Optional native C++ core (3–6 months)

- Extract the BSD-3-Clause M2/PPC/DSPP code from MAME.
- Replace MAME's device/memory/scheduler/OSD layer with a small HAL.
- Keep MAME as the behavioral oracle.
- This is the path to a small, dependency-free core, but it is a major project.

### Phase 6 — Home console (research, unknown)

- Obtain a legal FZ-35S/FZ-21S BIOS dump and hardware documentation.
- Implement the home-console boot path, controller I/O, and CD interface.
- Use Portfolio OS drivers and IMSA docs as references.
- Do not promise a timeline.

### Overall

- Arcade MVP: **weeks**.
- Arcade polish: **1–3 months**.
- Native core: **months**.
- C# port: **6–12+ months**.
- Home console: **research project**.

---

## 12. Testing plan

### 12.1 Set verification

```sh
m2 -rompath <roms> -verifyroms polystar
m2 -rompath <roms> -verifyroms evilngt
m2 -rompath <roms> -verifyroms totlvice
```

Record the MAME version/commit and the set/CHD versions. Do not mix ROM sets from
different MAME versions.

### 12.2 Bring-up order

1. `polystar` — simplest dependency set (no YMZ280B, no timekeeper), DSPP + CD audio.
2. `evilngt` — YMZ280B, light guns, timekeeper.
3. `totlvice` — YMZ280B, light guns, multiple regional sets.
4. `hellngt` — clone of Evil Night.
5. `btltryst` — MPEG FMV; MAME flags it not working.
6. `heatof11` — MAME flags it not working.

Do not claim Battle Tryst or Heat of Eleven support until they actually play; MAME's
own flags are a warning.

### 12.3 Comparison criteria

- Boot to title screen.
- Attract mode / demo loop.
- In-game rendering: geometry, textures, blending, Z-buffer.
- Audio: DSPP music/SFX, CD-DA, YMZ280B.
- Input: joystick/buttons, light guns.
- Performance: frame rate and audio underrun at 1× speed.
- Save/load if implemented.

### 12.4 Reference evidence

- MAME standalone screenshots and logs.
- MiSTer screenshots/release notes (behavioral reference; GPL-3.0).
- IMSA docs for TE/CLT register semantics.
- Real hardware footage where available.

---

## 13. Media, ROMs, and legal sourcing

This section lists what a user must supply. It does **not** provide download links.

### 13.1 Konami M2 arcade

- MAME 0.289 sets: `polystar`, `evilngt`, `hellngt`, `totlvice` (plus regional
  clones), `btltryst`, `heatof11`.
- CHDs named in §4.1.
- Boot ROMs `623b01.8q` and `636a01.8q` are inside the sets.
- Polystars' CHD is a bad dump with brief silences in the music; the MiSTer project
  documents a repair, but MAME marks it `BAD_DUMP`.

### 13.2 Home-console prototypes and SDK

- IMSA World Championship Racing, Ironblood, ClayFighter Extreme, D2 demos, kiosk
  discs: preservation archives such as Hidden Palace and the Internet Archive.
- Portfolio OS v3.0 source snapshot: `trapexit/portfolio_os_m2` on GitHub.
- M2 SDK documentation: 3dodev.com's M2 v2.7 release docs (release notes, Mercury
  Programmer's Guide, Command List Toolkit, Link/Dump guide).
- PowerPC 602 User's Manual: public CPU documentation.

### 13.3 Legal notes

- BIOS, ROMs, CHDs, and ISOs are copyrighted. Do not commit them, bundle them, or link
  to unauthorized copies.
- The 5DO repository and release artifacts must not include them.
- The M2 SDK/Portfolio OS snapshot is proprietary; use it as reference, do not
  redistribute it.
- MAME's ROM/CHD checksums are identification data, not a license to distribute the
  content.

---

## 14. Risks and open questions

### Technical risks

1. **MAME's M2 driver is incomplete.** Texture compression, long/point vertex formats,
   regular textures, TE timing, and PPC602 protection mode are open. Battle Tryst and
   Heat of Eleven are flagged not working.
2. **MAME is not cycle-accurate on the TE.** It executes command lists synchronously;
   timing-sensitive games may behave differently from hardware.
3. **Two-process integration.** Frame pacing, audio latency, and input latency need
   careful design. The MAME scheduler is not designed for external frame stepping.
4. **Host architecture.** MAME's DRC must support the target CPU (x64, ARM64). Verify
   Windows ARM64 and Linux ARM64 early if those are release targets.
5. **Media management.** CHD handling, ROM paths, and per-set validation add UI work.
6. **Upstream drift.** MAME changes; pin a commit and keep a small patch queue.
7. **Frontend coupling.** 5DO's `CoreRunner`/`VdlFrame` are 3DO-specific; the
   abstraction is a real refactor, not just a new class.

### Licensing risks

1. **Relicensing 5DO.** Blocked by the FreeDO modified LGPL without rights-holder
   permission.
2. **Linking GPL code.** Conflicts with the FreeDO non-commercial terms.
3. **MiSTer GPL-3.0 code.** Cannot be copied into an LGPL-2.1-only codebase; reference
   only.
4. **BSD-only extraction.** Requires a full dependency audit; do not assume the MAME
   build is BSD.

### Product/scope risks

1. **The feature request is about home-console prototypes.** A Konami arcade core does
   not satisfy it. Be explicit with the requester.
2. **ROM availability.** Users must supply their own sets; support burden is higher.
3. **Expectation management.** MAME's "not working" flags mean some titles may not be
   playable even after integration.

### Open questions

- Sidecar process or libretro host? (Recommendation: sidecar with a custom bridge; use
  libretro only if speed of integration matters more than control.)
- Should the MVP support all active sets, or only Polystars/Evil Night/Total Vice?
- Do we need save states in the first release?
- Is Windows-only acceptable for the first milestone?
- Do we want to pursue home-console support in parallel, or explicitly defer it?

---

## 15. Reference inventory

All downloaded files are in `References/3DO-M2/` (gitignored; not part of the build).

| Path | Contents |
|---|---|
| `MAME/` | M2 driver, BDA/TE/CDE/VDU/MPEG, PPC602 core, DSPP, CR589, YMZ280B — pinned to `mamedev/mame@a914b3e` (2026-11-30) |
| `KonamiM2_MiSTer/` | FPGA RTL, hardware/design docs, testbenches, `ppc602.cpp`, MPEG helper — pinned to `5e98343` (2026-11-21), GPL-3.0 |
| `imsa-wcr-m2-recomp/` | MIT docs for PPC602, TE/CLT, DSPP, Portfolio OS, IFF, MPEG, OperaFS — pinned to `6147f76` (2026-11-22) |
| `portfolio_os_m2/` | CLT headers and `rsqrtf*.S` from the leaked Portfolio OS v3.0 snapshot — proprietary, reference only |
| `Datasheets/` | PowerPC 602 manual, M2 v2.7 SDK PDFs, Triangle Engine patent |
| `README.md` | Index, provenance, licenses, refresh instructions |
| `STATUS.md` | Verified emulation status and corrections |
| `MAME-SETS.md` | Full set/ROM table |
| `SHA256SUMS.txt` | Hashes of all reference files |

### Source URLs

- MAME: <https://github.com/mamedev/mame>
- Konami M2 MiSTer core: <https://github.com/decoryah/Arcade-KonamiM2_MiSTer>
- IMSA recomp: <https://github.com/rsantos722/imsa-wcr-m2-recomp>
- Portfolio OS v3.0 snapshot: <https://github.com/trapexit/portfolio_os_m2>
- M2 v2.7 release docs: <https://3dodev.com/documentation/development/m2/m2_releases>
- Triangle Engine patent: <https://patents.google.com/patent/WO1996036011A1/en>
- PowerPC 602 User's Manual:
  <https://zxgit.org/RomanRom2/awesome-cpus/raw/commit/8115b6c97d547c13037b0cfcb0125d09a3e90543/PowerPC/PowerPC_602/manual.pdf>

### Key MAME files:

- `MAME/src/mame/konami/konamim2.cpp` — board driver, ROM/CHD definitions, inputs.
- `MAME/src/mame/konami/3dom2.cpp` / `.h` — BDA, VDU, CDE, MPEG.
- `MAME/src/mame/konami/3dom2_te.cpp` / `.h` — Triangle Engine.
- `MAME/src/devices/cpu/powerpc/` — PPC602 core and DRC.
- `MAME/src/devices/cpu/dspp/` — DSPP audio CPU.
- `MAME/src/devices/bus/ata/cr589.*` — CD drive.
- `MAME/src/devices/sound/ymz280b.*` — arcade sound chip.

Key 5DO files for integration:

- `src/FiveDo.Host/CoreRunner.cs`
- `src/FiveDo.Frontend.Avalonia/Views/MainWindow.axaml.cs`
- `src/FiveDo.Core/Interfaces/IFrameSink.cs`
- `src/FiveDo.Core/Interfaces/IAudioSink.cs`
- `src/FiveDo.Machine/FiveDoMachine.cs`
- `src/FiveDo.Core/StateFormat.cs` and related state files
- `docs/Licensing.md`, root `LICENSE`

---

## 16. Suggested reply to the feature request

> Thanks for the suggestion. The 3DO M2 is a different machine, not an upgraded 3DO:
> dual PowerPC 602, the Bulldog/Triangle Engine, DSPP audio, and Portfolio OS 3.0. It
> can't be folded into the ARM60/CEL core; it would be a separate sibling core.
>
> MAME covers the Konami M2 arcade board (Tobe! Polystars, Total Vice, Battle Tryst,
> Evil Night/Hell Night, Heat of Eleven '98), and a MiSTer FPGA core now runs all six
> games (Total Vice in its EBA version). There is still no general-purpose emulator for the cancelled home
> console or the prototype discs (IMSA, Ironblood, ClayFighter Extreme, D2 demos,
> FZ-21S/FZ-35S kiosk discs). MAME's `3do_m2` entry is a disabled stub.
>
> We're tracking this as a possible separate C++ sidecar core rather than a change to
> the 3DO core. It would cover the Konami arcade library, not the home-console
> prototypes. We can't link or bundle ROMs, BIOS images, CHDs, or ISOs; users must
> supply their own dumps.

---

## Appendix A — MAME source facts

At MAME master `a914b3e` (2026-11-30):

- `konamim2.cpp` defines `M2_CLOCK` as `XTAL(66'666'700)`.
- Both PPC602s run at `M2_CLOCK`; the bus runs at `M2_CLOCK / 2`.
- `m_ppc1` is required; `m_ppc2` is optional.
- RAM is `RAM_8MB` per bank for most games, `RAM_4MB` for Polystars.
- The `GAME` entries around lines 1686–1698 carry the flags listed in §4.1.
- `totlvicd`, `btltrysta`, and `3do_m2` are disabled (`#if 0` / commented lines).
- `3dom2_te.cpp` calls `fatalerror("Long format unimplemented")`,
  `fatalerror("Point format unimplemented")`, and
  `fatalerror("REGULAR TEXTURE NOT SUPPORTED")` in the relevant paths.
- The driver TODO list includes Heat of Eleven soft-lock, Polystars speed, texture
  compression, CD images, and PPC602 protection-only mode.

## Appendix B — Glossary

| Term | Meaning |
|---|---|
| **BDA** | Bulldog ASIC; the M2's system/memory/video/CD bridge |
| **TE** | Triangle Engine; the M2's 3D rasterizer |
| **TRAM** | 16 KB on-chip texture RAM |
| **PIP** | Pen Index Palette; 256-entry palette RAM |
| **DSPP** | The M2's Bulldog audio DSP |
| **CDE** | CD Engine ASIC; connects the CD drive |
| **VDU** | Video Display Unit; reads display lists and scans out |
| **CLT** | Command List Toolkit; the TE command-list format |
| **Portfolio** | 3DO's message-passing OS; v3.0 on M2 |
| **Folio** | Portfolio shared library / API vector table |
| **Item** | Portfolio handle for a kernel-managed resource |
| **CHD** | MAME's compressed disc image format |
| **DRC** | Dynamic recompiler (MAME's PPC602 JIT) |
| **OperaFS** | 3DO/M2 CD filesystem |
| **FZ-21S / FZ-35S** | Panasonic M2 kiosk/home-console units |

## Appendix C — Decision log

| Decision | Rationale |
|---|---|
| Do not extend `FiveDoMachine` for M2 | Different CPU, bus, graphics, audio, OS, and state format |
| Prefer a C++ MAME-derived core over a C# port | MAME's PPC602 DRC is the practical route to playable speed |
| Run the M2 core as a separate process | Avoids linking GPL code into the FreeDO-licensed 5DO binary, isolates crashes, keeps the core replaceable |
| Do not relicense 5DO | The FreeDO modified LGPL and the 2026-11-25 REL-13 review prohibit unilateral relicensing; upstream permission is required |
| Keep MiSTer code as reference only | GPL-3.0 is incompatible with an LGPL-2.1-only linked work; use it for behavior/tests |
| Target Konami arcade first | MAME/MiSTer have working references; home console has no working boot/I/O model |
| Treat home console as a separate track | Requires BIOS, boot path, controller/CD I/O, and prototype media; not solved by the arcade core |

---

*End of document.*
