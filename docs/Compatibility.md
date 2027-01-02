# Compatibility Notes

This document tracks what the emulator intends to support, what it deliberately does not support yet, and the game/BIOS quirks inherited from FreeDOCore/4DO. New compatibility work uses `References/opera-libretro-master/libopera` as the primary behavioral reference; see [`ReferenceStrategy.md`](ReferenceStrategy.md).

**Current release (2026-12-27):** v1.28.3 is a crash-report and dependency maintenance
release on top of v1.28.2. It fixes the Windows desktop DirectInput enumeration-worker
shutdown `ThreadStateException` (#71391) and the CLI `--hardware-dump`
`ObjectDisposedException` when trace writers were already closed (#71386), hardens the
secure-token process drain test, and updates CHDSharp 1.7.10 plus the analyzer packages.
No save-state format or recorded compatibility baseline changed; the 414-title unique
baseline, 50/50 differential panel, and 375/378 beyond-title result carry forward. The
1.28.2 ReShade overlay mouse-input fix and 1.28.1 three-step Escape and crash-report
fixes remain included. See §10.40 and [ReleaseNotes-1.28.3.md](ReleaseNotes-1.28.3.md).

**3DO M2 sibling core (merged into `master`, 2027-01-01):** the pure C# `FiveDo.M2`
core is merged into `master` (the `research/3do-m2-core` branch was merged and deleted)
and integrated into the 5DO desktop UI, CLI, library scanner, diagnostics, and all five
release-bundle workflows. It is on `master` for the next release and is not part of the
already-published v1.28.3 bundles. Six Konami M2 arcade sets reach attract/gameplay
checkpoints with save/resume parity and the FZ-35S/prototype track boots signed home
media; the `M2-B` performance gate closed on 2027-01-02 with every gated scenario at
≥1.31x median real time (276 M2 tests, 4,248 solution tests, state version 31), while
deeper title/media work remains under `M2-A`/`M2-C`/`M2-D`/`M2-E`; see §10.41, §10.42,
and [Create3doM2Core.md](Create3doM2Core.md).

**Previous release (2026-12-22):** v1.28.2 fixes ReShade overlay mouse input on the
default Windows DXGI flip-model OpenGL path (#34). The local `opengl32.dll` proxy's WGL
drawable is now a visible child of the Avalonia top-level at the game-surface bounds
immediately behind the DXGI present window, so ReShade resolves its render HWND with
`EnumChildWindows` and maps cursor coordinates with `ScreenToClient`; overlay mouse
movement, cursor drawing, and clicks work on the default path as they do with
`FIVEDO_GL_PRESENT=wgl`. The window procedure also uses `DefWindowProcW`. The 1.28.1
three-step Escape flow and crash-report fixes remain included. No save-state format or
recorded compatibility baseline changed; the 414-title unique baseline, 50/50
differential panel, and 375/378 beyond-title result carry forward. See §10.39 and
[ReleaseNotes-1.28.2.md](ReleaseNotes-1.28.2.md).

**Earlier release (2026-12-22):** v1.28.1 is a maintenance release on top of v1.28.0.
It changes Escape to a three-step shortcut (exit fullscreen and pause, stop the game and
open the library, then close 5DO), fixes save/load while the core thread is stopping
(#71232) across save-state, save-slots dialog, and IPC paths, and handles CHD/sector read
errors during netplay disc hashing (#71195) with a Netplay error dialog; the OpenAL
shutdown warning (#71231) is confirmed routed through `WithoutBugReport()` since v1.26.0.
No save-state format or recorded compatibility baseline changed; the 414-title unique
baseline, 50/50 differential panel, and 375/378 beyond-title result carry forward. See
§10.38 and [ReleaseNotes-1.28.1.md](ReleaseNotes-1.28.1.md).

**Earlier release (2026-12-22):** v1.28.0 is the Windows OpenGL presentation, pacing,
and maintenance release on top of v1.27.0. It adds a native click-through WGL child
surface and DXGI flip-model presentation (`WGL_NV_DX_interop`, with WGL `SwapBuffers`
fallback and local ReShade-style `opengl32.dll` proxy support), the `--library` launch
flag, frame submission before rewind/host capture work, background DirectInput hot-plug
enumeration, and review fixes for IPC framing, orphan cheat cleanup, secure-token
process handling, and soak/true-2x tooling. No save-state format or recorded
compatibility baseline changed; the 414-title unique baseline, 50/50 differential panel,
and 375/378 beyond-title result carry forward. See §10.36, §10.37, and
[ReleaseNotes-1.28.0.md](ReleaseNotes-1.28.0.md).

**Previous release (2026-12-20):** v1.27.0 is the per-game configuration, per-game
save-state, and audio-sync release on top of v1.26.0. It adds editable
`game-configs/<GAMEID>.json` files with loose release seeds and seed-revision update
tracking, per-game save-state/autosave directories with legacy migration, expanded
per-game emulation overrides, -512..512 ms audio sync, and the Street Fighter II
`16,8,16,8` overscan recommendation. No save-state format or recorded compatibility
baseline changed; the 414-title unique baseline, 50/50 differential panel, and 375/378
beyond-title result carry forward. See §10.35 and
[ReleaseNotes-1.27.0.md](ReleaseNotes-1.27.0.md).

**Previous release (2026-12-18):** v1.26.0 is the four-player encrypted netplay, ARM60
GDB stub, Windows Direct3D 11 GPU hardware-encoder recording, and TAS-quality release on
top of v1.25.1. It adds lobby protocol v2 multi-player/spectator sessions, end-to-end
ECDH/AES-GCM transport, the loopback GDB stub, the opt-in GPU MP4 backend with FFmpeg
fallback, and hardened movie editing/verification/playback, along with reconnect
accounting and netplay hardening. No save-state format changed; the 414-title unique
baseline, 50/50 differential panel, and 375/378 beyond-title result are unchanged. See
§10.34 and [ReleaseNotes-1.26.0.md](ReleaseNotes-1.26.0.md).

**Earlier release (2026-12-16):** v1.25.1 is a deep-review bug-fix and packaging
maintenance release on top of v1.25.0. It fixes data-safety, emulation, audio, frontend
lifecycle, input, networking, IPC, RetroAchievements, CLI, and installer/updater defects,
publishes the unsigned Windows x64/arm64 setup installers with association backup/restore
and setup-update marker behavior, and includes per-game overscan crop overrides and
right-click library settings menus. No save-state format changed; the emulation fixes
target edge-case bounds, overflow, and lifecycle defects rather than compatibility
behavior.

**Earlier release (2026-12-15):** v1.25.0 added stable per-device controller mapping
profiles with player assignment, hot-plug preservation, global fallback, and a Detect and
map wizard (schema 16); live OpenAL endpoint hot-plug/Bluetooth reconnect recovery with
default-device fallback and OSD/log notices; curated AutoBahn Tokio and Eye of Typhoon
timing/overscan recommendations; the arbitrary-CEL performance fast path; older-Windows
Direct3D 11 shader compatibility; and unique same-frame screenshot names.

**Earlier release (2026-12-13):** v1.24.0 added verified automatic updates with
rollback, a read-only live hardware inspector with JSON/PNG snapshots and diagnostics
attachment, the visual patch creator for disc and RAM entries, safe per-game
presentation/audio overrides, and the reorganized desktop menus. It also accepts
`VK_SUBOPTIMAL_KHR` on macOS, holds an App Nap assertion, and hardens save-slot and
startup-error handling.

**Earlier release (2026-12-12):** v1.23.0 added in-memory IPS/BPS/xdelta3 runtime game
patches, configurable MP4/GIF recording, private per-game notes, the opt-in local IPC
control socket, and CEL profiling with a documented GPU CEL deferral.

**Earlier release (2026-12-03):** v1.21.3 was a disc-browser and presentation maintenance
release. The Opera file-system parser keeps the grouping slashes that 3DO mastering tools
store inside file names (`hot/cold.cel`, `02_mainMenu/100`), accepts fully filled directory
blocks that omit the end-of-block marker, skips deleted type-0 records, and gives repeated
names in one directory a ` (2)` suffix, so the discs reported as unbrowsable now open and
extract. A lost OpenGL context recovers in place instead of filing a bug report. The
1.21.2 archive-scan change, the 1.21.0 desktop lobby netplay, the 1.20.0 lobby service,
protocol client, `--lobby` CLI, and `FiveDo.LobbyProbe` remain; the
public service at `https://lobby.purelogiccode.com` was validated end to end on
2026-11-27; see
[Lobby.md](Lobby.md) §7.4. The 1.19.0 direct-IP netplay and the 1.18.x feature set remain:
read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB images, optional H.264/AAC MP4 recording
with Low/Medium/High quality, one-click FFmpeg installation, high-refresh frame
interpolation, patterned GPU void bars, and live CPU-clock changes. It retains the 1.17.x
rolling autosave with validated startup resume (UX-37), direct ZIP/7z ISO, BIN, and
CUE+BIN containers (SYS-27), the `disc audio`/`disc verify` diagnostics, physical CD-DA and
read-error recovery, and the Steam Deck first-run setup. The default 320x240 compatibility
path and the documented title matrix are unchanged.

**Earlier position (2026-10-29, twenty-first pass):** all five golden-corpus titles boot,
load their own OS, render real frames, and produce non-silent DSP audio. Seven
additional titles were validated on 2026-10-26 (Gex, Need for Speed, Super Street
Fighter II Turbo, Total Eclipse, Killing Time, Theme Park, and Return Fire): each
boots, renders, and save-state roundtrips deterministically; six produce non-silent
44.1 kHz stereo audio, while Theme Park's captured menu is silent. The 2026-10-28 pass
fixed live OpenAL crackle, added the PCM tap and FSR 1.0; compatibility status is
unchanged. Road Rash's 3D race
renders correctly and the attract race continues past 60,000 frames with no allocator
error; Wolfenstein 3D starts a fresh game (FLOOR 1-1), walks/turns/fires, and its save
states roundtrip; Alone in the Dark's in-game character renders upright at the
staircase, and its Begin/Resume menu and intro are reachable; Lemmings reaches its
title menu and passcode screen, its 640x480 high-resolution title matches the
reference, and its Fun 4 passcode now starts gameplay with a save/load roundtrip after
being typed entirely with the D-pad; Space Ace plays its animated demo and starts its
interactive scene (`X` menu, `A` play) with a save/load roundtrip. The fifteenth pass
also added the `--gl-backend` selector and validated Windows ANGLE/GLES 3.0 with
pixel-identical CPU/GPU output. The tenth pass added CRT bloom and committed the D-pad
passcode script. The eighth pass fixed the GPU palette shader so real frames use
independent R/G/B CLUT indices and added the opt-in xBR-lv2 filter. The 2026-10-29
twenty-first pass added the optional Vulkan xBR/FSR GPU filters and HQx CPU path and
removed the CPU palette-upload workaround from the OpenGL xBR path; compatibility
status is unchanged.

> **Full-collection matrix (2026-10-30):** the curated evidence below is being
> expanded into [`GameCompatibilityList.md`](GameCompatibilityList.md), which contains
> the 241-title 4DO reference list, local filename matches from `J:\Panasonic 3DO` and
> `G:\MAME\MAME Software List CHDs\3do`, and empty 5DO status columns. The sweep
> procedure and status definitions are in
> [`CompatibilitySweep.md`](CompatibilitySweep.md). The high-resolution research plan is
> in [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).

The ninth pass captured per-title save-state, PNG, and WAV evidence (see
`TestCorpus.md` 1.5a) and fixed the old Road Rash ~42,000/~92,000 stops. They were a
static game-side wait (only READ_ID polls, all input ignored), not wall/rider pins.
A CD media-access pulse now advances those screens to `BUSTED`, race select, and a
new race; the autopilot then cycles race -> wreck -> menu -> new race to 100k. The
Wolfenstein fresh-game walk, Lemmings passcode, Space Ace interactive scene, and
Alone movement loop are verified. The open Road Rash work is finishing a full race
without wrecking, not the old CD wait.

The CD wait fix is a media-access pulse: two consecutive READ_ID commands with
no intervening command and at least 50 frames between them set poll bit `0x40`.
Portfolio uses that event to finish the post-race/post-load transition. The fix
advances Road Rash's ~42k/~92k/100k screens to `BUSTED`, race select, and a new
race. The five 3,000-frame corpus hashes were unchanged by that fix at the time;
the exact DSP audio clock later re-baselined them (current keys in
[`TestCorpus.md`](TestCorpus.md) 1.1).

The 2026-10-24 sessions found four root causes:

- **DSP immediate operands.** The loader shifted un-justified immediates left by two
  instead of zero. The AudioFolio tail program tests `Sema4Status & 8`; the extra
  shift turned the mask into `0x20`, so the DSP always skipped the ARM command and
  SAudio `AllocInstrument` timed out. The fix uses `IMMEDIATE << (JUSTIFY & 3)`.
  The DSP now runs instrument code and acknowledges the ARM.
- **CCB field order.** The CCB parser read `PRE0`/`PRE1` before the position, size,
  perspective, and pixel-processor fields, but FreeDO reads the geometry first and
  the preamble last. Every 3D CEL was decoded from the wrong offsets. Road Rash's
  race produced a bogus 1987x583 literal CEL whose arbitrary quads took minutes to
  rasterize; with the correct order the race renders at normal speed. The fix also
  corrects the CCB fields for all 3D titles.
- **NVRAM initialization.** The CLI never loaded an NVRAM image, so games that check
  the NVRAM volume for save space saw a zero-filled device. Alone in the Dark
  interpreted that as zero free slots, showed its "not enough space to save" warning,
  and shut down. The CLI now loads a fresh 32 KB volume by default and accepts
  `--nvram <path>` to persist it. Alone reaches its in-game room/inventory scene.
- **Arbitrary-CEL X/Y transposition.** The new rasterizer helpers take `(x, y)`, but
  the arbitrary-quad fill passed `(i, j)` (row, column), following FreeDO's
  `readPIX(src, i, j)` parameter order. Every asymmetric quad was written transposed.
  Road Rash's race CELs wrote texels into the top of VRAM where the OS keeps its VRAM
  free list, producing `AllocMem error, bad node address` and a frozen race; Alone in
  the Dark drew its character horizontally. Passing `(j, i)` fixes both. The same pass
  fixed the VDLP bitmap copy to use the modulo-derived line width instead of a fixed
  320 pixels, so 384/512/640-wide modes are no longer cropped, and made save-state
  loads restore the VDL pixel buffers immediately.

The 2026-10-25 eighth pass fixed a renderer-only issue: the GPU palette shader used
the low five bits of each pixel as one CLUT index for all three channels, so real
content appeared grayscale even though the CPU oracle was correct. The shader now
uses the red, green, and blue indices independently. Lemmings gameplay was captured
through sharp-bilinear and xBR with correct colors. The 2026-10-29 pass removed the
former CPU-expanded xBR source; xBR now samples the GPU palette texture directly and
the 320x240 WGL/ANGLE captures remain top-down and visually correct.

Space Ace's former frame-681 runaway was a downstream consequence of the DSP
failure: the ReadySoft player's audio task copied a decoded buffer to a null
`[audioState+0x9C]` pointer, wiping the ARM exception vectors. With the handshake
working the copy no longer starts at address 0, and the title runs past 10,000
frames.

See [`Status.md`](Status.md) and [`ImplementationPlan.md`](ImplementationPlan.md).

---

## 1. BIOS ROMs

The 3DO boot ROM is **1 MB**. 4DO also accepts an optional second 1 MB ROM (BIOS2); if absent, the second bank is zero-filled.

| Item | Support |
|---|---|
| 1 MB BIOS1 | Required |
| Optional 1 MB BIOS2 | Supported |
| BIOS shorter than 1 MB | Rejected |
| BIOS larger than 1 MB | Rejected |
| Anvil BIOS detection (`byte[28] == 234`) | Supported; applies the FreeDO PC-skip workaround |
| Unsigned-disc / No-RSA boot | Opt-in `--allow-unsigned-discs` / Settings > Paths; a known No-RSA BIOS is preferred, otherwise the documented two media-RSA check sites are patched in memory. The BIOS file is never modified. |
| Region-specific BIOS files | Loaded as-is; no region lock emulation |
| BIOS distribution | Not included; user must provide |

The BIOS manager scans a folder, reports file name, size, MD5, region, video standard, Kanji, Anvil, patch state, and No-RSA state, and stores the selected primary/secondary paths. Auto-selection uses the game database region, known title requirements, and per-game MD5 overrides; the configured BIOS remains the fallback. A missing/invalid BIOS prevents starting a session with a clear error. With unsigned-disc support enabled, auto-selection prefers a No-RSA image and otherwise patches a compatible retail image in memory. See [`UserGuide.md`](UserGuide.md) and [`Configuration.md`](Configuration.md).

---

## 2. Disc images

| Format | Status | Notes |
|---|---|---|
| ISO, 2048-byte sectors | v1 | Most common 3DO image format |
| BIN, 2352-byte sectors | v1 | Payload starts at offset `0x10` |
| CUE + BIN | v1 | Multi-file/multi-track CUE, MODE1/2048, MODE1/2352, audio tracks, `INDEX`/`PREGAP`/`POSTGAP` |
| **CHD** | **v1** | **MAME CHD via pure C# CHDSharp; CD/GD-ROM track table incl. audio; flat 2048-byte ISO CHDs; parent/child supported** |
| **DiscJuggler CDI** | **Current (2026-11-15)** | `CDISharp` parses the trailing descriptor, session/track table, and 2048/2336/2352-byte layouts, including 16-byte PQ and 96-byte P-W subchannel strides (2368/2448). The 150-sector lead-in is skipped when present. |
| **Nero NRG** | **Current (2026-11-15)** | `NRGSharp` parses NERO/NER5 footers, DAOI/DAOX and TINF/ETNF/ETN2 chunks, and per-track sector sizes 2048, 2324, 2336, 2352, 2353, 2368, 2448, and 2449. The extra error byte and subchannel tails are ignored when extracting user data. |
| **Alcohol MDS/MDF/MDX** | **Current (2026-11-26)** | `MDSSharp` parses the Alcohol descriptor, v2/MDX containers, split volumes, per-track pregaps, and compressed/encrypted track data (password-protected images require the password). The adapter prepares a CUE and opens it through `CueDiscImage`; plain raw/cooked images are referenced in place. |
| **CloneCD CCD/IMG/SUB** | **Current (2026-11-26)** | `CCDSharp` parses `[CloneCD]`, `[Disc]`, `[Track]`, and TOC-only descriptors, including INDEX 00/02+, FLAGS, ISRC, and catalog data. The raw `.img` is referenced by a generated CUE and opened through `CueDiscImage`; the `.sub` file is optional and ignored because the 3DO CD-ROM device does not need subcode. Scrambled data tracks are rejected. |
| Multi-track / CD-DA | Partial (2026-11-22) | Track table, raw CD-DA sectors, PLAY_AUDIO position, DSP mixing, persisted volume/mute, READ_DATA subcode/Q packing, M3U multi-disc swap, and physical-drive TOC/raw CDDA (v1.16.0) are implemented; the raw CDDA path is verified on real hardware (v1.16.1), and only the FZ-10 audio-only BIOS transport remains (SYS-01) |
| **ZIP/7z (ISO, BIN, CUE+BIN)** | **Current (2026-11-21)** | `ArchiveDiscImage` opens one ISO/BIN or one CUE+BIN set directly from a ZIP or 7z entry; entries are decompressed in memory (1.5 GB per-entry limit) through SharpCompress. CHD/CDI/NRG/MDS/CCD must be extracted; encrypted or multi-volume archives are rejected with guidance. |

Sector count is read from the 3DO volume header at sector 0 (big-endian `blockCount` at byte offset 80). If the header is invalid, fall back to `fileSize / sectorSize` for ISO/BIN, the CHD data track's frame count, or the CDI/NRG/MDS/CCD track table.

CHD specifics:

- CHDSharp's `ReadSector(lba)` returns the first 2352 bytes of the 2448-byte CD frame. `ChdDiscImage` extracts 2048 user-data bytes from each track using its native layout:
  - cooked Mode1/2048 -> offset 0
  - raw Mode1/2352 -> offset 16
  - raw Mode2/Form1 -> offset 24
  - audio/2352 -> raw sector bytes (byte-swapped from CHD's Red Book order)
- Standalone and parent/child CHDs are supported; an optional parent path can be configured.
- Flat CHDs with 2048-byte units are also supported and exposed as one data track. This covers
  cooked ISOs converted with `chdman createdvd` (or `createhd` with 2048-byte units), which
  have no CD track table. CD audio is unavailable for these data-only images.
- DVD/HDD/raw CHDs with other unit sizes are rejected. Audio-only CHDs open with a
  TOC-derived ID and a track table but no 3DO data track; 3DO software is CD-ROM based.
- Read-ahead is enabled by default (4 hunks) for sequential streaming.

ZIP/7z specifics (2026-11-21, revised 2026-11-30):

- `ArchiveDiscImage` reads ZIP and 7z entries through SharpCompress, caches each
  uncompressed entry in memory, and presents it as an `IDiscSource`/`ITrackedDiscSource`.
  The per-entry limit is 1.5 GB; larger images must be extracted. Entries are read into
  one exact-size buffer rather than a `MemoryStream` plus `ToArray()` copy, halving the
  peak allocation. A failed allocation becomes a per-file `DiscImageException` with
  extraction guidance instead of escaping as an unhandled `OutOfMemoryException`.
- The desktop library probes an archive without decompressing the payload:
  `ArchiveDiscImage.Probe` parses the CUE (or entry size) from the archive directory and
  reads only the first two data sectors for the game ID. This keeps a parallel library
  scan from loading several full images into memory at once; the complete image is
  decompressed only when the disc is opened for play.
- The archive may contain one `.iso`, one `.bin`, or one `.cue` with its BIN files. A CUE
  resolves `FILE` entries relative to the CUE entry, including subfolders. Multiple CUEs
  or multiple images without a CUE are rejected as ambiguous.
- CHD, CDI, and NRG entries are rejected with extraction guidance because those
  containers already have their own compression/random-access layout.
- Encrypted entries/archives and multi-volume archives fail with an actionable message;
  they are never partially read.
- The desktop library, drag/drop, recent discs, file picker, playlist editor, and CLI
  (`run`, `info`, `disc ...`, `fs ...`) accept the archive path directly.
- Parity evidence: Theme Park (`33e5afe454a7c4da20b419a09e2045e2`) produced the same
  600-frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256 when run from
  the extracted ISO, a ZIP containing that ISO, and a 7z CUE+BIN set.
- `ArchiveDiscImageTests` covers ZIP ISO reads, 7z CUE+BIN data/audio tracks, nested CUE
  paths, multiple-image and CHD rejection, PREGAP rejection, encrypted archives, and
  unrelated entries. `GameLibraryScannerTests` covers library discovery.

Game ID is the MD5 of the first two 2048-byte sectors (4096 bytes), matching 4DO. This ID keys save states, screenshots, and optional per-game settings. It must never change, or existing save data will be orphaned.

---

## 3. NVRAM

- 32 KB, persisted as `NVRAM_SaveData.ram` (v1 global file) in the saves directory.
- Writes are debounced (250 ms, ported from 4DO) and written atomically (temp file + replace).
- The NVRAM address mapping has a FreeDO quirk: one byte per 32-bit word address. Do not "fix" it.
- A fresh NVRAM image is initialized with the 3DO volume header (record type 1, `ZZZZZ` sync, label `nvram`, 32768 blocks, root directory copy at `0x84`), matching 4DO.
- Per-game NVRAM is supported: Settings > Paths exposes shared/per-game storage and versions 0-9, with list/backup/import/reset/delete and a layout-preserving backup-all action.

---

## 4. Controllers

The 3DO pad has: **A, B, C, P, X, L, R**, plus D-pad directions. P is the pause button. There is no separate Start/Select in the standard pad protocol used by 4DO.

| Item | Support |
|---|---|
| 1-8 controllers | v1 (six in the legacy packet; eight in the Opera chain) |
| Keyboard mapping | v1 |
| Gamepad mapping | Windows DirectInput + XInput fallback, Linux evdev, macOS IOKit HID; per-device stable-ID profiles with Detect and map wizard and global fallback |
| PBUS packet | Legacy 16-byte 4DO layout (device order 1,3,2,5,4,6) for all-joypad configurations on ports 1-6; Opera daisy-chain records when a peripheral is selected or ports 7-8 are active |
| Input devices | Joypad, flightstick, mouse, lightgun, arcade lightgun, Orbatak trackball, and none |
| Console hotkeys | Save/load state, slot next/previous, fullscreen, screenshot, pause, frame advance, reset |

PBUS encoding is documented in `docs/Architecture.md`. The legacy packet is ported
from 4DO's `JohnnyInputPlugin`; the device records follow `libopera/opera_pbus.c`.

Portfolio OS fixed-point math SWIs (`0x50000`-`0x50012`) can be handled on the host with
`--swi-hle` or Settings > Emulation > **Portfolio OS SWI HLE**. This is an opt-in
performance mode: the host routines match `opera_fixedpoint_math.c`, but HLE skips the
guest handler's cycles and register clobbers. Titles that poll cycle-sensitive hardware
around matrix calls can therefore change behavior; `AutoBahn Tokio` and `Ballz` boot and
run with HLE but produce different frame hashes. Leave it off for compatibility, or use a
per-game profile when a specific title benefits. See `docs/Performance.md` §8.2.

---

## 5. Game-specific fixes

FreeDOCore carries a `fixmode` bitmask for per-game compatibility fixes. 5DO maps game IDs to flags through the bundled database, `GameCompatibility`, and the built-in per-game config files; the original 4DO flag names and behavior are retained.

| Flag | Value | Used for | Behavior |
|---|---:|---|---|
| `FIX_BIT_TIMING_1` | `0x00000001` | Crash 'n Burn (JP/US) | LDM value/PC timing fixes at `0x94D60` and `0xF1000`/`0xEFE54` |
| `FIX_BIT_TIMING_2` | `0x00000002` | Street Fighter II (intro sync in 4DO DB) | Reserved in this FreeDOCore revision; keep the flag |
| `FIX_BIT_TIMING_3` | `0x00000004` | Dinopark Tycoon | `TexelDraw_Scale` multiplies Y by 5 |
| `FIX_BIT_TIMING_4` | `0x00000008` | Reserved | No core use |
| `FIX_BIT_TIMING_5` | `0x00000010` | Microcosm | VDLP current/previous bitmap offsets swapped |
| `FIX_BIT_TIMING_6` | `0x00000020` | Legacy mapping (no longer assigned) | Retained for old save states; generic CEL models cover the old cases |
| `FIX_BIT_TIMING_7` | `0x00000040` | Reserved | No core use |
| `FIX_BIT_GRAPHICS_STEP_Y` | `0x00080000` | Legacy mapping (no longer assigned) | Retained for old save states; generic CEL models cover the old cases |

The active fix masks are stored on `fixMode` records in `GameDatabase.xml` and mirrored
by `GameCompatibility.ForGameId` as a fallback when a record does not carry the field.
Section 5.1.2 lists every active per-ID mapping. Older `FIX_BIT_TIMING_6` and
`FIX_BIT_GRAPHICS_STEP_Y` assignments are no longer applied.

The game database is derived with attribution from the 4DO project and is distributed as a separate GPL-2.0 data component; the complete text is in [`GPL-2.0.txt`](GPL-2.0.txt). Unknown game IDs get the first 8 hex characters of the MD5, with collision avoidance, matching 4DO. `GameCompatibility` applies the mapping automatically when the CLI or desktop shell opens a disc; `--fix-mode`/`--no-game-fixes` and the per-game override in Settings provide explicit control. The 3,000-frame Alone boot hash is unchanged with `FIX_BIT_TIMING_6` applied.

The database grew from 518 to 653 records in SYS-17. Record-level `fixMode`, `bios`,
`bios2`, and `inputDevices` fields now feed `GameCompatibility`, `BiosLibrary`, and
`GameControlDefaults`; `revision`, `discNumber`/`discTotal`, `nvram`, and `cheats` are
carried for profile seeding and diagnostics. On the local 1,366-image collection,
`gamedb stats --folder "J:\Panasonic 3DO"` reports 1,366 readable images and 100%
metadata coverage of those images. The three exceptions are audio-only `[CD-Audio]`
bonus discs with no data track, not game images. See
[`GameDatabase.md`](GameDatabase.md) for the schema and the `gamedb` contribution
workflow.

### 5.1 Built-in per-game overrides

5DO ships a small, curated set of per-game settings overrides. This section is the
authoritative inventory of settings that ship with the application; user-created
`GameProfiles` and `GameOverrides` are not listed here. For settings that support every
layer, precedence is an explicit per-game override, then a stored game profile, then a
built-in automatic override or recommendation, then the global setting.

#### 5.1.1 Curated timing and presentation recommendations

Release bundles ship loose seed files under `game-configs/` for only the titles that
need special configuration: one `<GAMEID>.json` per covered game ID. Source seed files
live in `src/FiveDo.Host/GameConfigs/` and are not embedded in the executable. On
startup 5DO copies each missing seed to
`<data-directory>/game-configs/<GAMEID>.json` without overwriting existing user files.
The user file is the editable source of truth for that game and contains `schemaVersion`,
`gameId`, optional `title`, optional seed tracking (`seedRevision` and
`seedRecommendationHash`), `recommended` (the built-in timing/overscan recommendation),
`overrides` (per-game settings UI/CLI preferences, which may also carry seeded defaults
such as Street Fighter II's 250 ms audio sync), and optional `profile`, `inputProfile`,
and `discPatchProfile` sections. Editing `recommended` changes the automatic
recommendation for that game; removing it disables the bundled default for that game.
When a later release increments `seedRevision`, startup updates `recommended` only if it
still matches the stored seed hash and merges newly seeded `overrides` fields into any
currently unset override slots. Existing user-set override values, `profile`,
`inputProfile`, `discPatchProfile`, and unknown fields are preserved. The override merge
runs once per seed revision, so clearing an applied override later is not undone until a
future revision ships. Older unmarked user files are left untouched unless they exactly
match a known pre-release seed recommendation or the current seed recommendation; such
untouched copies are upgraded to the current revision and receive new seeded overrides
once while preserving unknown fields and all user sections.

`GameTuningRecommendations` loads the bundled seed files at startup for the
Compatibility catalog and title matching. The runtime applies the loaded `<data>` file's
`recommended` section when **AutoGameFixes** is enabled and the game has no stored
`profile`; **AutoGameFixes** is on by default and can be changed in **Settings >
Emulation > Apply built-in per-game fixes and configuration automatically**. The
Compatibility panel shows and can persist the same values. A per-game `overrides` field,
a stored profile, or disabling **AutoGameFixes** opts out; live settings are never
mutated by the automatic path.

| Title | 4DO game ID(s) | Built-in setting |
|---|---|---|
| AutoBahn Tokio | `7DF1AD3E`, `634269C2` (demo) | ARM timing `Arm60Datasheet`; CEL timing `OperaBusy`; other timings default |
| Eye of Typhoon, The | `F172CAB6`, `52B81082`, `11E49BBD` | Overscan `Left=4, Top=0, Right=9, Bottom=6` native pixels (the snow-stage stale strip reaches native column 311 on the right and extends to 6 bottom rows) |
| Super Street Fighter II Turbo/X | `07C32F10`, `5282889F`, `CE57F905`, `DBB419FA`, `7340307E` | CEL timing `FreeDoCompatible` (keeps the character/title intro synced with its audio even under the Accuracy profile); Overscan `Left=16, Top=8, Right=16, Bottom=8` native pixels (hides the 320x240 frame borders around the 288x224 active game image); seeded per-game override `audioSyncMilliseconds=250` (delays host audio playback by 250 ms) |

#### 5.1.2 Compatibility fix masks

`GameDatabase.xml` carries `fixMode` on these records, and `GameCompatibility` mirrors
the same IDs in its fallback table. Flag behavior is defined in the table at the top of
section 5.

| Title | 4DO game ID(s) | Fix mode |
|---|---|---|
| Crash 'n Burn | `F3AF1B13` (JP), `217344B0` (US) | `BitTiming1` (`0x00000001`) |
| Super Street Fighter II Turbo | `07C32F10` (US), `5282889F` (EU), `DBB419FA` (CA-US) | `BitTiming2` (`0x00000002`) |
| Super Street Fighter II X - Grand Master Challenge | `7340307E` (JP) | `BitTiming2` (`0x00000002`) |
| DinoPark Tycoon | `CB8EE795` (US) | `BitTiming3` (`0x00000004`) |
| Microcosm | `1A370EBA` (JP), `B35C911D` (US) | `BitTiming5` (`0x00000010`) |

#### 5.1.3 Input-device overrides

`GameDatabase.xml` `inputDevices` values replace the default eight-joypad layout.
Omitted ports remain joypads, and the layout is one-based (`1=...` is controller port 1).
`GameControlDefaults` parses these specs and applies them before the global input layout.

| Title | 4DO game ID(s) | Port layout |
|---|---|---|
| Corpse Killer | `4A39F30D` (US), `F47EE24A` (JP) | `1=joypad,2=lightgun` |
| Crime Patrol | `E8FBE61C` (US) | `1=joypad,2=lightgun` |
| Crime Patrol Arcade CD-ROM | `D49FDCB0` (US) | `1=arcade-lightgun` |
| Demolition Man | `C50DEBA2` (JP), `CF43E695` (US) | `1=joypad` |
| Drug Wars | `F3BB8F83` (US) | `1=joypad,2=lightgun` |
| Last Bounty Hunter, The | `F59975A5` (US) | `1=joypad,2=lightgun` |
| Mad Dog II - the Lost Gold | `A9444052`, `EB5821D5` (US) | `1=joypad,2=lightgun` |
| Mad Dog II - the Lost Gold (Arcade) | `DAF9F54F` (US) | `1=arcade-lightgun` |
| Mad Dog McCree | `9B55D282` (US) | `1=joypad,2=lightgun` |
| Orbatak (Arcade) | `B6B3F5B2` (US) | `1=orbatak-trackball` |
| Shootout at Old Tucson (Arcade) | `EA068273` (US) | `1=arcade-lightgun` |
| Shootout at Old Tucson Arcade CD-ROM | `1E239D63` (US) | `1=arcade-lightgun` |
| Space Pirates | `07D402D1` (US) | `1=joypad,2=lightgun` |
| Who Shot Johnny Rock | `98440C80` (US) | `1=joypad,2=lightgun` |

`GameControlDefaults` also has title-prefix fallbacks for alternate library titles that
do not resolve to a database record: **Crime Patrol 2** uses
`1=joypad,2=lightgun`, **Orbatak** uses an Orbatak trackball on port 1, and **The Last
Bounty Hunter** uses `1=joypad,2=lightgun`. The other known prefixes mirror the database
layouts above.

#### 5.1.4 BIOS overrides

A user BIOS override wins first. Otherwise `BiosLibrary.SelectForGame` uses the database
`bios`/`bios2` fields, then the filename-based `BiosGameRequirements` rules. The table
below lists every explicit title override.

| Game | Match | BIOS |
|---|---|---|
| Powers Kingdom (Europe) | Database `bios` on `14F7638D` | Panasonic FZ-10E (Anvil) — `a48e6746bd7edec0f40cff078f0bb19f` |
| Powers Kingdom (Europe) | Filename fallback | Same Panasonic FZ-10E (Anvil) BIOS |
| Worldcup Super Stadium | Database `bios`/`bios2` on `56927592` | Panasonic FZ-10J — `20706f726c22d79d3c385e215d7428e2`; BIOS2 Panasonic FZ-1J Kanji font — `c23fb5d5e6bb1c240d02cf968972be37` |
| Slayer (Europe) | Filename fallback | Panasonic FZ-1 — `f47264dd47fe30f73ab3c010015c155b` |
| Slayer (USA) | Filename fallback | Panasonic FZ-10 — `51f2f43ae2f3508a14d9f56597e2d3ce` |

Separately, titles whose database name or filename contains `Arcade` are eligible for
patched/No-RSA arcade BIOS images during automatic selection.

#### 5.1.5 Compatibility-panel-only recommendations

The compatibility catalog (`docs/data/compatibility.json`) can show additional
recommendations that are not automatic startup overrides. They are applied only when the
user chooses **Apply Recommended Settings** in **Disc > Compatibility...**.

- **Jurassic Park Interactive** — CEL timing `OperaBusy`.
- **PAL1 region** — all-European catalog titles *Immercenary*, *John Madden NFL
  Football*, *Remute 3D*, *Striker - World Cup Special*, *True Golf Classics - Pebble
  Beach Golf Links*, and *We Got It*.
- **Unanimous-evidence BIOS** — *Ishida Yoshio Kudan no Igo Seiha*, *Konpeki no Kantai*,
  *Mirai Shounen Conan - Digital Library*, *Olympic Summer Games*, *Orbatak*, and
  *Slayer* recommend Panasonic FZ-10 (`panafz10`); *Worldcup Super Stadium* recommends
  Panasonic FZ-10J (`panafz10j.bin`).
- **Catalog-note input inference** — *Crime Patrol*, *Mad Dog II - the Lost Gold*,
  *Orbatak*, and *Shootout at Old Tucson*. The automatic database layouts in §5.1.3 are
  more specific where both exist.

### 5.2 In-app compatibility panel (UX-40)

**Disc > Compatibility...** opens the panel for the current game. The data comes from the
embedded copy of `docs/data/compatibility.json`, which carries the playability-ledger
grade/notes and the sweep evidence; the panel shows the manual grade, sweep status,
playability notes, reference known issues, and the recommended BIOS, region, input
devices, ARM timing, CEL timing, overscan crop, and automatic fix mask. Matching is by
normalized database title or by a variant disc name, so titles such as
`Crash 'n Burn (USA) (Not for Resale)` resolve to the same entry.

The same catalog grade is available in the game library without opening the panel. A
card shows a **Playable** or **Unplayable** badge when the grade is definite, list mode
adds a grade column, the filter selector gains **Playable**, **Unplayable**, and
**No grade** entries, and the **Compatibility** sort orders playable titles first, then
ungraded, then unplayable. The mapping is a display projection only: `No data`,
`Untested`, and titles absent from the catalog are ungraded, `Playable`/`Good` are
playable, and `Unplayable`/`Not Loadable` are unplayable. It never edits the embedded
data, the 4DO known/unknown badge, or the game-fix mapping. `5do library list --compat`
prints the same category and grade from the CLI.

The recommendation is deliberately conservative:

- **BIOS** is applied only when every evidence variant names the same image. Titles with
  region-specific or mixed BIOS evidence stay on automatic region matching.
- **Region** is PAL1 only when every known region is European; mixed or NTSC evidence
  stays on NTSC.
- **Input** is inferred only from explicit lightgun, arcade-lightgun, mouse, flightstick,
  or trackball notes.
- **CEL** is `OperaBusy` for Jurassic Park Interactive and for AutoBahn Tokio (with
  `Arm60Datasheet`), matching [KnownIssues.md](KnownIssues.md); the Super Street Fighter
  II Turbo/X family uses `FreeDoCompatible` (§5.1.1).
- **ARM timing** is `Arm60Datasheet` only for AutoBahn Tokio; all other titles keep the
  FreeDO-compatible default.
- **Overscan** is a 4-pixel left, 9-pixel right, and 6-pixel bottom native-pixel crop for
  The Eye of Typhoon variants (game IDs `F172CAB6`, `52B81082`, and `11E49BBD`), hiding
  the game's CRT overscan edge pixels (including the snow-stage stale strip across native
  columns 311-319 and the bottom rows) without changing emulation. The Super Street
  Fighter II Turbo/X family uses a 16-pixel left, 8-pixel top, 16-pixel right, and
  8-pixel bottom crop, removing the black borders around the 288x224 active image.
- **Audio playback sync** is seeded as a per-game override of `250` ms for the Super
  Street Fighter II Turbo/X family (`07C32F10`, `5282889F`, `CE57F905`, `DBB419FA`,
  `7340307E`); positive values delay host audio playback.
- **Fix mode** comes from the existing game-ID database mapping.

**Curated per-game recommendations** are loaded from the editable per-game JSON files in
`<data-directory>/game-configs/<GAMEID>.json` (seeded from the loose bundled
`game-configs/` folder) and applied by game ID; §5.1.1 lists every entry. When
**AutoGameFixes** is enabled, these recommendations are applied at game start if the
title has no per-game profile; explicit overrides and profiles always win. The
Compatibility panel shows the same values.

**Apply Recommended Settings** writes only per-game overrides/profile fields. An explicit
user region, BIOS, input-device, fix-mode, timing, or overscan override is kept and
reported as skipped. The action does not hot-swap a running machine; restart the game to
use persisted values. The panel never edits the source compatibility data.

---

## 6. Video

| Feature | v1 | Later |
|---|---|---|
| 320x240 NTSC | Yes | |
| **OpenGL/GLES renderer** | **Required desktop path** | |
| Optional Vulkan renderer | Native Win32/X11/Metal swapchain for the shell and `--vk-window-probe`, offscreen `--vk-probe`; accurate/nearest/sharp-bilinear/bicubic/CRT/xBR/FSR/HQx/MMPX; FIFO vsync | Mailbox/immediate as a user setting |
| GPU palette expansion | Yes (exact CPU parity in Accurate mode) | |
| 4:3 aspect ratio, letterbox | Yes | |
| Nearest / integer scaling | Yes | |
| Sharp-bilinear | Yes (default enhanced) | |
| CRT filter | Yes (opt-in) | |
| xBR 4x / HQx 2x/3x/4x filters | Yes (opt-in; all GPU passes) | |
| 1080p/1440p/4K output | Yes (GPU scaling); 4K60 on Tier A hardware | |
| Fullscreen | Yes | |
| 384/512/640/1024-wide VDLP modes | Parsed, may crop | Full presentation |
| High-resolution output | Desktop default since the next release; `--high-res` remains the CLI opt-in (presentation-only 2x nearest upscale to 640x480). `--true-2x` is the experimental independent 480-line CEL path. | Bitmap/SPORT high-resolution sampling and full-collection validation remain VID-01 research |
| PAL | Yes: PAL1 320x288 and PAL2 384x288 at 50 Hz, with per-game BIOS selection | |
| CPU fallback renderer | Yes (no GL context) | |
| Screenshots | Yes (GL readback or CPU frame) | |
| Frame advance | Yes | |

**GPU HQx (2026-11-07).** HQx 2x/3x/4x now run as GPU rule-table passes in OpenGL,
Direct3D 11, and Vulkan; the CPU `HqxFilter` remains the reference oracle. On the RTX
4070 the 4K WGL probe measured 0.23/0.32/0.25 ms present and 0.11/0.13/0.16 ms GPU for
2x/3x/4x, with 0 managed bytes/frame. WGL, ANGLE/GLES, Vulkan, and Direct3D 11 640x480
HQx captures are byte-identical to the CPU `HqxFilter` expansion. The opt-in
D3D/Vulkan tests compare all three scales with `HqxFilter.Expand` and match with 0
differing pixels. The GPU pattern uses `float` YUV while the CPU reference uses
`double`; a tiny fraction of colors can classify differently by one LSB, but the
synthetic probe frame and parity tests match exactly.

### 6.1 High-resolution mode

The 640x480 **presentation** mode is enabled by default for new desktop settings;
`EmulatorTuning.HighResolution` and the CLI `--high-res` flag remain the explicit switch.
The guest machine remains byte-identical to native 320x240: CEL coordinates,
VRAM layout, CPU-visible bitmap reads, and SPORT behavior do not change. When each
frame is assembled, `Vdlp` samples each native line to the region's double-width
frame (640 pixels for NTSC/PAL1, 768 for PAL2) and emits it twice, so the presented
frame is a clean 2x nearest-neighbor enlargement for native-width modes. Wider VDLP
modes (384/512/640/1024) are resampled into that frame instead of being cropped.

This makes the mode safe for every title: 2D bitmaps, bitmap video, packed CELs, and
3D arbitrary CELs all follow the native path. The earlier FreeDO-style implementation
changed the guest-visible VRAM/CEL/SPORT layout and could crop 2D CEL content to the
left half, leave stale planes on video lines, or hang titles when gameplay started; it
is no longer used by `--high-res`. A pixel-perfect comparison on 20th Century Video
Almanac, Road Rash, Dragon's Lair, and the Alone in the Dark demo shows a 0-pixel
difference between the 640x480 high-resolution frame and a 2x nearest upscale of the
native frame at the same emulated PC. The OpenGL presenter also uploads the two-word
per-line parameter texture as `RG32UI` now; the old `RGBA32UI` upload overran the
480-line array and produced the bottom rainbow rows.

**Important limitation:** the legacy `--high-res` path is an output enlargement, not
true internal 640x480 rendering. Vertical detail is still 240 lines. For experimental
guest-visible 640x480 CEL fields, see the opt-in **`--true-2x`** path below.

The opt-in **`--true-2x`** path (`EmulatorTuning.TrueHighResolution`, Settings >
Emulation > **True 2x CEL fields**, and per-game **TrueHighResolution**) is the
experimental internal path. It keeps the four-plane layout but writes even output lines
to planes 0/1 and odd output lines to planes 2/3. Arbitrary CEL geometry evaluates at
640x480 and packed/scaled 2D CELs expand to 2x2 blocks, so the VDLP presents independent
480-line CEL fields. Native-width bitmap and SPORT content is an exact 2x view; wide VDL
modes use native coordinates and vertical line doubling. The mode is validated on Jurassic
Park Interactive's Raptor Maze (38.41% of pixels differ from a 2x nearest upscale), Family
Feud (0.00% difference, a clean 2x scale), and Road Rash gameplay, with paired
corpus/panel evidence in [`TestCorpus.md`](TestCorpus.md). Native output and the
presentation-only legacy mode are unchanged. True 2× costs about 30% more emulation
time on the Raptor Maze and remains opt-in.
See [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md) for the design and
validation record.

Evidence: from a fresh Lemmings boot, the 640x480 title screen shows all four buttons
and the full logo and matches the reference screenshot; the five 3,000-frame low-res
corpus hashes were unchanged by high-res mode (the current keys are in
[`TestCorpus.md`](TestCorpus.md) 1.1). New desktop settings enable it by default; existing
settings keep their saved value, and the CLI remains opt-in via `--high-res`. A 320x240
title still does not switch its internal CEL coordinates. The Lemmings passcode
screen is a 320-wide UI scaled 2x; its five visible keyboard columns are the game's own
window, not a framebuffer crop, so it does not need a separate high-resolution input
path.

---

## 7. Audio

| Feature | v1 | Later |
|---|---|---|
| DSP emulation | Yes | |
| 44.1 kHz stereo | Yes; exact rational sample clock (44,100 samples per ARM second) | |
| Null/WAV sink | Yes; streaming peak/RMS/clipping/DC statistics | |
| Desktop audio backend | OpenAL Soft 1.23.1 via Silk.NET, bundled in the x64 release bundles | Platform-specific backends possible |
| Live CLI audio | `--audio openal --volume`, `--realtime` pacing; trimmed win-x64 and linux-x64 validated with the null backend | |
| Volume/mute | Yes (output and CD-DA) | |
| Audio-driven frame pacing | Yes (audio clock with a 60 Hz fallback) | |
| Audio analysis | `audio analyze <wav> --json` | Spectrum/loudness comparison with Opera remains a manual check |
| AOT live audio | Validated for the win-x64 NativeAOT CLI and frontend with the bundled runtime; frontend null/real soaks report 0 drops/0 underruns | Linux/macOS AOT audio is not claimed |
| CD-DA | Partial | Raw 2352-byte audio sectors from images and host drives, PLAY_AUDIO position, 44.1 kHz DSP mixing, persisted volume/mute, READ_DATA subcode/Q packing, and Settings/CLI controls; audio-only BIOS playback remains blocked by the guest player |
| Multi-disc | Partial | M3U/M3U8 playlist, F3/UI/CLI swap, guest inject, per-disc hash, and the ODE virtual-disc guest API with desktop and CLI roots (real 3DO ODE Menu v2026-11-07 browse/launch of `Controller Test.iso` verified); a known multi-disc title remains |

---

## 8. Save states

- Native C# format, versioned, explicit little-endian, CRC-protected.
- Includes CPU, the live RAM/VRAM backing range (stock 2 MB DRAM + four 1 MB VRAM planes;
  the largest layout is 14 MB DRAM + four 2 MB VRAM planes), ROM, NVRAM, MADAM, CLIO, DSP,
  SPORT, VDLP, XBUS, CD, Quartz, compatibility flags, and the parsed VDL frame. Large
  sections are Brotli-compressed; a typical state is 0.6-2.0 MB on disk (the uncompressed
  payload is ~10 MB for the stock layout and ~26 MB for the largest). Version-1 states
  still load.
- Does not include disc contents or input state.
- Includes the parsed VDL frame lines, so a zero-frame load is pixel-identical to the
  saved frame even in high-resolution mode.
- Stores BIOS and disc hashes. A BIOS or emulator-version mismatch produces a warning
  but the load continues; a differing expected disc hash adds a warning but still
  loads.
- 4DO `.4dosav` import/export is **best-effort** and implemented through
  `state import-4do` and `state export-4do`. The native `.tdos` format remains the
  supported format; native 4DO state compatibility is not guaranteed. See
  [`SaveStates.md`](SaveStates.md) §9.

---

## 9. Known limitations / out of scope for v1

- Netplay is in progress (`NET-01`): the loopback probe passed, but no network mode
  ships yet.
- Rewind, fast-forward, cheats, TAS movies, OSD/quick menu, multi-track/CD-DA
  sectors, CD-DA volume/mute, READ_DATA subcode/Q packing, and multi-disc playlists
  are implemented; audio-only BIOS playback and known-title disc audio evidence remain.
- PAL1/PAL2 are implemented and the Europe-only matrix titles have dated captures in
  [PalValidation.md](PalValidation.md).
- High-resolution output is enabled by default for new desktop settings; the legacy
  `--high-res`/`EmulatorTuning.HighResolution` path remains opt-in for the CLI and existing
  settings. It is a presentation-only
  2x nearest upscale and is validated for 2D, video, and 3D titles; `--true-2x` adds
  independent 480-line CEL fields and is validated on Jurassic Park Interactive's Raptor
  Maze and Family Feud. Bitmap/SPORT content remains line-doubled in true 2×. Output
  upscaling via OpenGL is supported separately. See
  [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).
- No GPU CEL compositing. CEL rendering remains software, matching FreeDO. The `VID-21`
  probe is deferred; the OpenGL renderer accelerates presentation, palette
  expansion, scaling, and filters. See [`GpuCelFeasibility.md`](GpuCelFeasibility.md).
- Mouse, light gun, arcade light gun, flightstick, and Orbatak trackball devices are
  implemented on the eight PBUS ports with an active-device cap of 0-8 and a 256-byte
  chain buffer; per-device calibration and scripted gameplay validation remain.
- No 3DO modem/network emulation.
- The ARM bus model keeps FreeDOCore's `Ncycle = 4`; Opera uses `Ncycle = 2` with
  datasheet references. `CORE-01` closed that comparison after the panel showed a
  frame-boundary phase difference rather than a game-visible cycle-model gap. Do not
  change the default without a new differential test.
- No guarantee of 4DO save-state compatibility.
- The primary renderer requires desktop OpenGL 3.3 or OpenGL ES 3.0/3.1 (see `docs/Performance.md`); systems without either use the CPU fallback.
- CHD is supported for CD/GD-ROM images and for flat 2048-byte-unit CHDs made from cooked ISOs; DVD/HDD/raw CHDs with other unit sizes are not 3DO discs.
- CHD decompression is pure managed code and may be slower than ISO on low-end arm64 devices; read-ahead/cache mitigates this.
- CDI images are accepted only when the trailing descriptor passes the DiscJuggler signature checks; NRG images require a valid NERO/NER5 footer and a known first metadata chunk. MDS/MDX images are parsed by MDSSharp and CloneCD descriptors by CCDSharp. All four readers are format parsers, not burners, and do not write CDI/NRG/MDS/CCD output.
- MDS images with encrypted track data need the image password when they were not encrypted password-less; 5DO reports the preparation failure with the MDSSharp reason. CloneCD scrambled data tracks are rejected with a descramble message. The `.sub` subchannel file is optional and ignored.
- Audio-only CDI/NRG/MDS/CCD images open at the library layer but are rejected for 3DO boot, matching the CUE/CHD data-track requirement.

---

## 10. Curated compatibility matrix

This is the validated showcase set. The full 241-title 4DO reference list and the
local collection matrix are in [`GameCompatibilityList.md`](GameCompatibilityList.md);
the unique-title 5DO/4DO/Phoenix comparison is in
[`CompatibilityComparison.md`](CompatibilityComparison.md).
Use this table when testing real discs. Record the disc hash/ID, BIOS, build, and result.

| Game | Region | Disc ID | BIOS | Build | Boot | In-game | Audio | Input | Notes | Opera reference |
|---|---|---|---|---|---|---|---|---|---|---|
| Lemmings | USA | `0be38b22` | `panafz1` | 0.0.0 | **Pass** | **Fun 4 gameplay via pure D-pad passcode (`HNLHCIOECW`) with save/load roundtrip** | Non-silent DSP output | **Works**: A types, B confirms, ten letters auto-confirm, D-pad moves the selection; entry is permuted across `0x96574-7B,7E-7F`; `docs/scripts/lem-fun4-dpad.txt` types the full code with only D-pad/A | Passcode `HNLHCIOECW` accepted (`Fun 4 / Level 1 / Save the Lemmings`); with the exact audio clock, gameplay at 23,000 frames is `PC 0x00083FE8`, hash `0x63C02DED`, and roundtrips (`PC 0x000230A4`, `0x4CA339CD` twice); 640x480 high-res title matches the reference | Not re-tested this pass |
| Space Ace | USA | `112b53d0` | `panafz1` | 0.0.0 | **Pass** | **Animated demo and interactive scene; X -> menu, A -> play; 15,000-frame save/load roundtrip** | Non-silent DSP output; 10 s peak 4096, RMS ~1.8k (mono duplicated) | **Works**: X returns to the title/menu, A starts the scene; P also changes state | Former frame-681 null-buffer runaway is gone; the 15,000 state roundtrips (`0x7E780D93` -> two 120-frame continuations at `PC 0x000284EC`, `0x70B16422`) | Demo intro 60 s, no runaway |
| Road Rash | EU-US | `d7672550` | `panafz1` | 0.0.0 | **Pass** | **3D race renders and runs past 60,000 frames; CD media-access pulse unblocks the old ~42k/~92k wait and reaches `BUSTED` -> race select -> new race; autopilot cycles race/wreck/menu to 100k** | Non-silent DSP output; 10 s peak 32768, RMS ~9.6k/8.8k, 378 clipped | **B accelerates, A brakes, D-pad steers, C attacks, P pauses**; `--autopilot road` adds close-traffic coast/steer, urgent preemption, emergency-brake steer hold, a throttle-only wreck/rider-run restart, and A pulses for post-race/start-line screens (`autopilotMenuAdvance`) | The CEL transposition fix removed the VRAM `AllocMem` error; the earlier "wall pin" was the race-over `BUSTED` screen. The old ~42k/~92k READ_ID-only wait is fixed; the remaining autopilot issue is finishing a full race without wrecking | Intro FMV, then a race |
| Wolfenstein 3D | USA | `3dfcdbbf` | `panafz1` | 0.0.0 | **Pass** | **Fresh game (FLOOR 1-1) and save/load roundtrip; A pulses pass the long fresh-game load** | Non-silent DSP output; 10 s peak 30743, RMS ~5.5k | **Works**: A opens the menu, D-pad/A navigate and fire; A every 300 frames passes character select | From a 12,000-frame demo state, A opens the preview menu; selecting a level starts a fresh game. `w3d-loadlong.state` + A reaches FLOOR 1-1 at 64,000 (hash `0x2F5B9864`) | Intro 60 s |
| Alone in the Dark | USA | `9f7d72bc` | `panafz1` | 0.0.0 | **Pass** | **In-game staircase/room with an upright character; Begin/Resume menu and intro; A pulses leave the intro wait; scripted room movement with save/load roundtrip** | Non-silent DSP output; 10 s peak 20617, RMS ~1.9k | **Works**: D-pad/A change the scene; `Up, Left, A, Down` reaches the menu, A starts the intro; A every 300 frames advances the cutscene; `Up, Left, A, Down, Right` moves the character in the room | The CEL transposition fix restored the character's upright orientation. The media pulse alone does not advance the intro; A input does. The 39,800 movement state roundtrips (`0x44C7576B` -> `0xE490C8C7` twice) | Intro/loading 60 s |
| Gex | USA/EU | `f73f7d08` | `panafz1` | 0.0.0 | **Pass** | **Attract/level renders at 12,000 frames (3D platform scene with HUD)** | Non-silent DSP output; 10 s peak 29733, RMS ~3.0k/3.1k, 0 clipped | Not yet scripted | 12,000-frame hash `0x6B8760C9`, `PC 0x000876E8`; 0/120-frame save-state roundtrips are deterministic | Not tested |
| Need for Speed | USA/EU | `9ec810c5` | `panafz1` | 0.0.0 | **Pass** | **Attract/menu renders at 12,000 frames (car FMV and menu)** | Non-silent DSP output; 10 s peak 29951, RMS ~5.3k/5.0k, 0 clipped | Not yet scripted | 12,000-frame hash `0x95730015`, `PC 0x0001055C`; roundtrips deterministic | Not tested |
| Super Street Fighter II Turbo | USA/EU/JP | `07c32f10`, `5282889f`, `ce57f905`, `dbb419fa`, `7340307e` | `panafz1` | 0.0.0 | **Pass** | **Attract demo plays a CPU match (title, character intro, fight, ending) at 2,000-10,000 frames; scripted X/A/D-pad menu sequence reaches Super Battle Round 1** | Non-silent DSP output; 10 s peak 21248, RMS ~1.6k/1.5k, 0 clipped | **Works**: X opens/bypasses the demo and confirms menus, A selects speed/characters, D-pad moves; `docs/scripts/ssf2x-super-battle.txt` reaches Round 1 at 4,080 frames | 12,000-frame transition hash `0x110E7DC5`, `PC 0x00010548`; the compatibility fix mask is `0x2`; curated recommendation keeps FreeDo CEL timing so the intro stays synced with audio under the Accuracy profile and applies the `16,8,16,8` native-pixel overscan crop around the 288x224 active image; roundtrips deterministic | Not tested |
| Total Eclipse | USA | `09c0efb1` | `panafz1` | 0.0.0 | **Pass** | **Intro/gameplay renders at 12,000 frames (spaceship over terrain)** | Non-silent DSP output; 10 s peak 16382, RMS ~2.8k (mono duplicated), 0 clipped | Not yet scripted | 12,000-frame hash `0x280E8346`, `PC 0x000106A4`; roundtrips deterministic | Not tested |
| Killing Time | USA (RE1) | `2ddbb4aa` | `panafz1` | 0.0.0 | **Pass** | **Title menu (START/OPTIONS/LOAD GAME) renders at 12,000 frames** | Non-silent DSP output; 10 s peak 32333, RMS ~5.6k/6.4k, 0 clipped | Not yet scripted | 12,000-frame hash `0xF23DE48C`, `PC 0x000A4128`; static menu; roundtrips deterministic | Not tested |
| Theme Park | USA | `33e5afe4` | `panafz1` | 0.0.0 | **Pass** | **Title/menu screen renders at 12,000 frames** | DSP runs, but the captured 10 s menu is silent (peak 0) | Not yet scripted | 12,000-frame hash `0x55B0AC11`, `PC 0x0002063C`; static menu; roundtrips deterministic | Not tested |
| Return Fire | USA | `076c742f` | `panafz1` | 0.0.0 | **Pass** | **Menu screen (controller/map panels) renders at 12,000 frames** | Non-silent DSP output; 10 s peak 29765, RMS ~2.6k (mono duplicated), 0 clipped | Not yet scripted | 12,000-frame hash `0xD57E56D7`, `PC 0x000284F4`; static menu; roundtrips deterministic | Not tested |

`Pass` means a real game frame was rendered and verified visually. The Opera reference
column is the bundled Windows OperaCore with the same BIOS and an ISO extracted from
the same CHD; it verifies game progress, not audio output. The DSP/CCB/NVRAM and CEL
transposition fixes are described above; input results come from `--input-script` runs.

### 10.1 Input validation (2026-10-24)

- **Alone in the Dark:** from the 16,000-frame in-game state, `Up`/`Down` and
  `Left`/`Right`/`A`/`B`/`C` produce different hashes and PCs; the D-pad/A sequence
  reached the Begin/Resume main menu. The control run walks the character through the
  room, so the in-game scene is live without input. From the intro, A every 300
  frames leaves the static wait and reaches the room/mansion/title scenes (29,200
  frames, `PC 0x00020640`, hash `0x62304BCF`). From `alone-intro-A2.state`
  (39,200), `Up, Left, A, Down, Right` moves the character in the room; 39,800
  is `PC 0x0008D0EC`, hash `0x44C7576B`, and the state roundtrips
  (`0x44C7576B` -> two 120-frame continuations at `PC 0x0008BF00`,
  `0xE490C8C7`).
- **Lemmings:** the title screen shows Play/New Game, but `A`/`Left`/`Right`/`P`/`X`
  do not leave the attract loop. `Down` + `A` opens the passcode screen ("Enter the
  access code"). The keyboard is a 9-column grid of which five columns are visible;
  `A` types the selected letter, `B` confirms early, and ten letters auto-confirm.
  A 15-frame D-pad hold moves the selection one key. A wrong code shows "Incorrect"
  and returns to the title. The 10-letter entry is permuted across RAM
  `0x96574-0x9657B` + `0x9657E-0x9657F` (display order `77,76,75,74,7B,7A,79,78,
  7F,7E`; `0x96576` is the preview slot refreshed from the selection). From the
  `N`-selected state, poking the other nine bytes of `HNLHCIOECW` (Fun 4) and
  pressing `B` is accepted (`Code for 1` / `Rating = Fun`), then `A` shows the
  briefing and `A` starts gameplay (21,640 frames, `PC 0x83FEC`, hash `0x18F38B4D`;
  zero-frame load roundtrips, two 120-frame continuations both `0x8D628FBD`). A
  sequential poke at `0x96574` alone renders scrambled and reports `Incorrect`.
- **Road Rash:** the attract race renders correctly from ~17,000 frames. The 3DO
  controls are B accelerate, A brake, D-pad left/right steer, C attack, and P pause.
  Holding B starts a player race; a hard left around frame 31,000 clears the first
  oncoming taxi. `--autopilot road` v9 steered to the road centre measured low
  (rows 190-214) with lookahead obstacle steering, closing-side crossover,
  sharp-bend braking, wall avoidance, emergency braking, urban throttle pacing, a
  coast floor, and stuck recovery. The previously reported terminal wall pin at
  ~34,000 frames is the race-over **`BUSTED`** screen: from `rr-auto-v8.state`,
  no-input plus a `B` proves the plainclothes-cop screen, and no input resumes a
  lost race. v10 adds a close-traffic coast/steer rule (the 33,820 racer filled
  the centre while every old rule required a 0.6-wide escape), urgent preemption
  only for close traffic (applying every obstacle bias immediately oversteered
  into a taxi at ~32,000), an emergency-brake steer hold (the old path chased a
  lineX jump into the 33,890 tree), and a stopped/wreck restart that holds B with
  straight bars for 180 frames based on a left-scenery + speed-readout signature.
  The restart recovers the rider-running phase (34,500/80,000 -> 52 mph) and wall
  stops, but a cyclic right/left search was tried and drove the 83,000 run into
  `BUSTED` (`0x9F44FAA2`), so throttle-only is the proven policy. Best evidence:
  91,000 live frames (`PC 0x00085F48`, hash `0x02ABE78E`, `cov=0.93`), zero-frame
  `0x02ABE78E`, two 120-frame continuations both `PC 0x000973EC` / `0x3F27B3D6`.
  The ninth pass fixed the old ~92,000/~42,000 stop: the CD device raises a
  media-access event (`0x40`) after two consecutive READ_ID polls with an idle
  gap. The game advances to `BUSTED`, the race-select menu, and a new race
  (`PC 0x0007DCBC`, hash `0x277CCED7` at 113,000). The five 3,000-frame keys
  were later re-baselined by the exact DSP clock; see
  [`TestCorpus.md`](TestCorpus.md) 1.1. The autopilot pulses A/releases throttle during long-static,
  low-coverage, CD-load, and 180-frame restart-stuck states
  (`autopilotMenuAdvance`). From the 60k state it starts a new race at 80,000
  (`PC 0x00092FF8`, hash `0x1074EF3F`) and cycles race/wreck/menu to 100,000
  (`PC 0x0008214C`, hash `0x0D46CF56`). The remaining work is finishing a full
  race without wrecking, not the old CD wait or another side search.
- **Wolfenstein 3D:** from the 12,000-frame demo state, `A` opens the Select Previews
  menu; D-pad/A navigate to Select a Level and start a fresh game at FLOOR 1-1 with
  `SCORE 0000000`. From a live 60-frame state, two independent 120-frame continuations
  both end at hash `0x370158AC`, and a zero-frame load reproduces the saved hash
  `0xC9989182`. The long fresh-game load (`w3d-loadlong.state`) stays static with no
  input, but A every 300 frames reaches character select and FLOOR 1-1 at 64,000
  (`PC 0x00069F3C`, hash `0x2F5B9864`).
- **Space Ace:** from a 12,000-frame state, `X` at 12,000 returns to the title/menu
  (`PC 0x0000E12C`, hash `0x596B6A81`); `A` at 12,200 starts the interactive scene.
  The run reaches 15,000 frames (`PC 0x000765F0`, hash `0x7E780D93`), the state
  roundtrips, and two independent 120-frame continuations both end at
  `PC 0x000284EC`, hash `0x70B16422`. `P` also changes state; `A`/`B`/`C` and the
  D-pad do not change the demo by themselves.

### 10.2 Renderer fixes and validation (2026-10-24)

- **Arbitrary CEL transposition.** `TexelDrawArbitrary` passed `(i, j)` to the
  `(x, y)` read/write helpers. FreeDO's `readPIX(src, i, j)` treats `i` as the row, so
  the port's renamed helpers inverted every texel. Asymmetric quads were written
  transposed. Road Rash's race CELs landed in the VRAM allocator's free list at
  `0x2FC000`, producing `AllocMem error, bad node address` and a frozen frame; Alone in
  the Dark drew its character horizontally. The fix passes `(j, i)`.
- **VDLP line width.** The bitmap copy always read 320 pixels, so 384/512/640-wide
  modes were cropped. It now uses the modulo parsed from the VDL control word, and
  the machine derives `SourceWidth` from the widest rendered line. The 320-wide corpus
  output is unchanged.
- **Save-state pixels.** Loading a state now restores the VDL pixel buffers instead of
  discarding them. A zero-frame load reproduces the saved frame hash exactly.
- **Audio measurements.** 600-frame WAV captures: Road Rash 44.1 kHz stereo, 10.03 s,
  peak 32768, RMS 9051/9146, 191 clipped samples; Wolfenstein 44.1 kHz stereo, 10.02 s,
  peak 30743, RMS 5620/5457, no clipping. Both run at ~737 samples/frame.

The 2026-10-23 CD fix is significant: `CdromDevice.InitCd` used FreeDO's
double-add of the 150-frame lead-in, so the disc end reported to the CD DIPIR was
150 frames larger than the real disc. The DIPIR rejects a disc when the reported
end exceeds the volume block count by more than 512 frames. Lemmings had enough
padding to pass; Road Rash, Space Ace, and Wolfenstein did not, and were
misidentified as non-3DO discs. Reporting the real end fixed all three.

Space Ace's former runaway is now explained. At frame ~681 the ReadySoft player's
audio task copies a decoded audio chunk to the pointer at `audioState+0x9C`. That
pointer was zero because the player's mixer/instrument setup failed
(`AllocInstrument` returned `d52bf113`). The 27,538-byte `memcpy` started at address
0, wiped the ARM exception vectors, and a timer FIQ then vectored through the zeroed
table. After the DSP handshake fix the pointer is valid, the copy no longer starts at
0, and Space Ace runs past 10,000 frames.

The DSP failure was an operand-decoding bug, not a resource-map or microcode issue.
The AudioFolio tail program uses `Sema4Status & 8` to detect an ARM command. The
port's immediate loader shifted by two when the one-bit `JUSTIFY` field was zero,
so the constant 8 became 0x20 and the AND always produced zero. The DSP therefore
took the "no command" branch, skipped `Sema4Data`, and went back to sleep without
writing the ACK. FreeDO and Opera both use `IMMEDIATE << (JUSTIFY & 3)`. A second
multiplier-rounding difference was fixed in the same pass
(`(MULT1 * (Y >> 15)) & ~1`, not `MULT1 * ((Y >> 15) & ~1)`).

The second root cause was in the CEL control-block parser. FreeDO reads the CCB
body in this order: next pointer, source pointer, PLUT pointer, position, size,
perspective, pixel-processor control, then the `DSPP` preamble. The port read the
preamble immediately after the pointers and then read the geometry from the
following words. Every 3D CEL was therefore built from shifted fields. Road Rash's
race scene decoded a 1987x583 literal CEL with a perspective delta of 560 pixels
per row; its arbitrary quads were pathological and the run appeared to hang.
Parsing the fields in the reference order fixed the race and also changed Space
Ace's 3,000-frame hash. The rasterizer's `cnt_cross > 2` x-point sort was also
missing; it is now ported from the reference.

The third root cause was the CLI's NVRAM. A zero-filled NVRAM has no valid volume
header, so Alone in the Dark's save-space check saw zero free slots and displayed
its "There is only enough space on your 3DO system to save X games" warning. After
a timeout it entered its shutdown routine and spun on `VCNT`. Loading a fresh
32 KB NVRAM volume (the same image the desktop frontend already uses) removes the
warning and the game reaches its in-game scene. The CLI also gained `--nvram` to
persist the image.

**Opera plays the same titles past these points**, and the C# port now does too.
The next compatibility step is input-driven gameplay validation, not another DSP or
CD rewrite.

### 10.2 Release soak (1.0.0-rc.1, 2026-10-26)

Fresh 36,000-frame runs (10 minutes of emulated time) with `panafz1.bin`, Release
build, and no input; all exited 0 with the DSP running:

| Title | PC | Frame hash |
|---|---|---|
| Wolfenstein 3D | `0x0007C9C4` | `0x0814F039` |
| Lemmings | `0x0012DA2C` | `0x9939D345` |
| Road Rash | `0x00086A84` | `0xBDC2DBEA` |
| Space Ace | `0x00076560` | `0xFD0F5B72` |
| Alone in the Dark | `0x00020640` | `0xBA7F2C8C` |
| Theme Park (ISO) | `0x00048CF8` | `0x55B0AC11` |

The seven additional titles' source discs are not present on this machine, so the
release soak continued their archived 12,000-frame states to 36,000. All exited 0:

| Title | PC | Frame hash |
|---|---|---|
| Gex | `0x0004879C` | `0xDCE31DC5` |
| Need for Speed | `0x000189F4` | `0x0B4A8885` |
| Super Street Fighter II Turbo | `0x00020640` | `0x110E7DC5` |
| Total Eclipse | `0x000C5E68` | `0xC2C0E8D2` |
| Killing Time | `0x0009967C` | `0xF23DE48C` |
| Theme Park | `0x00048CF8` | `0x55B0AC11` |
| Return Fire | `0x000284F4` | `0xD57E56D7` |

Save/load is deterministic at the 36,000-frame states: the zero-frame load
reproduces the live hash, and two independent 120-frame continuations match.
Showcase examples: Wolfenstein `0x0814F039` -> `0x2853ADC5` twice,
Lemmings `0x9939D345` -> `0xB069CA91` twice, Road Rash `0xBDC2DBEA` ->
`0xA41DD4CD` twice, Space Ace `0xFD0F5B72` -> `0x2A9967FA` twice, and Alone
`0xBA7F2C8C` -> `0x666EEDB7` twice. The 600-frame WAV captures are 44.1 kHz
stereo and non-silent (Road Rash clips 74 samples in 10 s; Wolfenstein and
Lemmings do not clip).

Scripted gameplay evidence: Wolfenstein's fresh-boot path reaches FLOOR 1-1
(`0xF568EBCA` at 36,000 after the documented input scripts), Lemmings' archived
23,000-frame gameplay state runs to 36,000 (`0xD3961D3D`), and Road Rash's
60,000-frame race state runs to 80,000 with `--autopilot road`. Space Ace's
15,000-frame interactive state renders the scene; a long no-input continuation
reaches a black wait screen, which is documented in
[`KnownIssues.md`](KnownIssues.md).

### 10.3 Linux x64 validation (2026-11-02)

Validated on the local Hyper-V `LinuxMint` VM: Linux Mint 22.3, x86_64, kernel
`7.0.0-34-generic`, Mesa 25.2.8 `llvmpipe`, OpenGL 4.5 core / GLES 3.2, 1920x1080.
The guest has no .NET SDK; the self-contained `linux-x64` publish was copied into the
VM and run from `/home/vm/linux-smoke`.

| Check | Result |
|---|---|
| `5do --version` | `5DO 1.0.0-rc.1` |
| Full test suite | `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release`: **1,473/1,473 passed** on Linux Mint 22.3 with .NET SDK 10.0.301 (plus the .NET 8 runtime required by the shader compiler) |
| `selftest --json` | 4/4 checks true (deterministic frame, non-empty frame, state roundtrip, no state warnings) |
| `bench --frames 120` | 466 fps, frame hash `0x6CDFBDC5` |
| `info "Wolfenstein 3D (USA).chd"` | 56,702 sectors, game ID `3dfcdbbff14ffb59e157e27f18d9df7b`, known, Interplay 1994 US |
| `bios info panafz1.bin` | MD5 `f47264dd47fe30f73ab3c010015c155b`, Panasonic FZ-1, USA NTSC |
| 3,000-frame run | 6.21 s, 320x240, PC `0x00028190`, frame hash `0x9A3B5131`, 2,205,093 samples |
| Audio | 50.0 s WAV, peak 29,951, RMS 4,808, 0 clipped frames, DSP running |
| Frontend `--smoke-test` | `FRONTEND SMOKE OK 1.0.0-rc.1`; OpenAL ready (44.1 kHz stereo) |
| GL probe | Timed out (backend null, 0 frames) under the VM's SSH/llvmpipe session; Windows WGL/ANGLE remains the validated GL path |

The 3,000-frame Wolfenstein capture shows the Interplay logo (non-black), confirming
disc boot and rendering on Linux x64. The full test suite also passes. Linux x64 is
shipped as a **preview/best-effort** build: the CLI, frontend launch, and audio path are
validated, while GPU presentation should be re-tested on a hardware-accelerated Linux
desktop before claiming full GL support. See [`KnownIssues.md`](KnownIssues.md).

**2026-11-13 UX-29/UX-30 Linux rerun:** the self-contained `linux-x64` 1.8.0 publish
was copied to `~/5do-linux-ux29` on the same Linux Mint 22.3 VM. `FiveDo.Cli --version`
reported `5DO 1.8.0`, `selftest --json` passed, a Lua-authored 2-frame movie recorded
and verified (`movieVerification: pass`), `state export-4do` produced a 5,620,420-byte
container, and `state import-4do` produced an 8,897-byte native state that
`state inspect` accepted. The frontend smoke under `xvfb-run` wrote:

```text
FRONTEND SMOKE OK 1.8.0
locale=en
firstMenuHeader=File
windowState=Normal
```

The self-contained frontend then aborted during Avalonia/OpenAL teardown **after** the
marker; the 1.7.1 bundle reproduces the same teardown abort on this VM, so it is not
introduced by UX-29/UX-30. Linux GPU presentation remains preview/best-effort.

**2026-11-15 v1.10.1 Linux CI:** CI run
<https://github.com/purelogiccode/5DO/actions/runs/43760004443> built both Linux
bundles, verified the ELF architecture and bundle contents (`PACKAGE.txt`, exact
release notes, no runtime/PDB/XML), and passed CLI `selftest` plus the Xvfb frontend
smoke with the renamed `FiveDo` apphost. Platform runtime validation run
<https://github.com/purelogiccode/5DO/actions/runs/43760004576> also passed. GPU
presentation under llvmpipe remains preview/best-effort.

**2026-11-14 v1.9.0 Linux CI rerun:** the `linux-x64` bundle job in CI run
<https://github.com/purelogiccode/5DO/actions/runs/43558322127> built the single-file
CLI/frontend, verified the ELF architecture and bundle contents, and passed CLI
`selftest` plus the Xvfb frontend smoke. The platform runtime validation run
<https://github.com/purelogiccode/5DO/actions/runs/43558322082> also passed. GPU
presentation under llvmpipe remains preview/best-effort.

**2026-11-08 compatibility-pass note:** the Windows x64 1.5.0 bundle extracted and
passed both `FiveDo.Cli.exe --help` and `FiveDo.exe --smoke-test`
(OpenGL 4.0 + OpenAL ready). The Linux rerun could not start the local 8 GB `LinuxMint`
VM because the host could not allocate the memory; no runtime code changed in the
compatibility pass, so the 2026-11-02 Linux x64 gate above remains the current Linux
evidence. Re-run the Linux gate on a host with enough free memory before a new release.
macOS is runtime-validated for the CLI/frontend on both architectures. GPU presentation
is validated on arm64 through Vulkan/MoltenVK (§10.4); accelerated OpenGL is not
available and physical gamepad detection remains best-effort.

**2026-11-08 1.6.0 release note:** the six framework-dependent 1.6.0 bundles were built
locally and verified. The Windows x64 bundle passed `FiveDo.Cli.exe --version` (1.6.0),
`selftest --json` (all checks `ok: true`), and `FiveDo.exe
--smoke-test` (`FRONTEND SMOKE OK 1.6.0`, OpenGL 4.0 + OpenAL ready). The bundle tree has
no runtime folder, PDB, or XML files, and all six `SHA256SUMS.txt` entries verify. Local
PE/ELF/Mach-O inspection confirms `win-x64`/`win-arm64`, `linux-x64`/`linux-arm64`, and
`osx-x64`/`osx-arm64` apphosts. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42552318341> repeated the Linux x64
smoke under xvfb, validated every bundle tree and apphost architecture, and published
all six bundles with `SHA256SUMS.txt`; all published checksums verify.

**2026-11-10 platform/packaging note:** the macOS gamepad source now uses IOKit HID
and its mapping layer is covered by 21 tests; physical detection still needs a macOS
host. The frontend NativeAOT audio soak reports 0 drops/0 underruns for the null and
real Windows devices ([Audio.md](Audio.md) §9). The unsigned Windows installer and
Linux `.deb`/`.rpm` packages were built and validated, including `.iso`/`.cue`/`.chd`
associations and the Linux MIME/desktop entry ([Installers.md](Installers.md)). Full
PAL evidence is in [PalValidation.md](PalValidation.md).

**2026-11-10 native runtime smoke:** `.github/workflows/platform-runtime.yml` ran the
framework-dependent CLI and frontend on native macOS x64 (`macos-15-intel`), macOS arm64
(`macos-latest`), Linux arm64 (`ubuntu-24.04-arm`), and Windows arm64
(`windows-11-arm`). Every target reported `5DO 1.6.0`, `selftest ok: true`, and
`FRONTEND SMOKE OK 1.6.0` (Linux under Xvfb). Run
<https://github.com/purelogiccode/5DO/actions/runs/42770783778> passed all four jobs.
The smoke hides the GL surface, so GPU presentation on macOS/Linux remains
preview/best-effort; Windows WGL/ANGLE remains the validated GL path.

**2026-11-10 1.7.0 release note:** the release adds CD subcode/Q, `disc convert`,
focus-loss pausing, void patterns, pointer input scripts, macOS IOKit HID gamepads, and
native macOS/arm64 runtime smoke. The six framework-dependent bundles are published with
macOS as a drag-to-Applications DMG; the internal `5do-1.7.0-osx-*.tar.gz` is only the CI
extraction/smoke intermediate. The Windows x64 bundle passes `FiveDo.Cli.exe --version`
(1.7.0), `selftest --json`, and the frontend `--smoke-test` (`FRONTEND SMOKE OK 1.7.0`).
The bundle tree has no runtime, PDB, or XML files, and the published `SHA256SUMS.txt`
entries verify. CI run <https://github.com/purelogiccode/5DO/actions/runs/42877150967>
passed every required job, including the six bundle jobs and both native macOS DMG
builds; platform runtime smoke run
<https://github.com/purelogiccode/5DO/actions/runs/42876332881> passed macOS x64/arm64,
Linux arm64, and Windows arm64. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42878260384> published the six assets
at <https://github.com/purelogiccode/5DO/releases/tag/v1.7.0>; the published
`SHA256SUMS.txt` entries verify. Release and docs run links are recorded in the release
checklist.

**2026-11-16 bare-metal Linux GPU validation (`PLAT-02`):** a physical Linux Mint 22.3
machine (Intel Core i7-3615QM, Intel HD 4000 / Ivy Bridge, Mesa 25.2.8, kernel
`7.0.0-43-generic`) replaces the llvmpipe-only VM for platform work. It runs a live
X11/Cinnamon session at 1920x1080 with hardware OpenGL 4.2 core
(`Mesa Intel(R) HD Graphics 4000 (IVB GT2)`, crocus). The self-contained `linux-x64`
1.10.2 frontend passed `--smoke-test` (`FRONTEND SMOKE OK 1.10.2`, `locale=en`,
`firstMenuHeader=File`, `windowState=Normal`) and logged `OpenGL renderer ready:
OpenGL 4.2 (OpenGl), max texture 16384`. The GL probe at 1920x1080 sharp-bilinear
(120 frames, 30 warm-up) reports `ok: true`, 61.6 fps, present mean 2.528 ms
(p99 8.688), GPU mean 1.300 ms (p99 1.703), `filterFallback: false`, and zero renderer
allocations per frame; a 1280x720 accurate run with `--gl-probe-vsync` reports
`vsyncActive: true` at 61.8 fps (62.3 fps and `vsyncBackend: "GLX_EXT_swap_control"`
after the 2026-11-16 swap-interval fix). This is the first hardware-accelerated Linux
GPU presentation result, so **Linux GL presentation is validated on this device**
instead of llvmpipe-only preview. Vulkan 1.2 is available through `hasvk` (Mesa warns that Ivy
Bridge Vulkan support is incomplete): the offscreen probe reaches the Intel device with
`ok: true` and `filterFallback: false` for accurate, xBR, FSR, CRT, HQx 2x, and MMPX at
1080p (46-103 fps), but only when the Intel ICD is forced with `VK_ICD_FILENAMES`; the
default selection picked llvmpipe before the fix. The same build adds the X11 Vulkan
surface: `--vk-window-probe` presents through `VK_KHR_xlib_surface` at 1920x1080 FIFO
(60.1 fps, 16.405 ms present, 6.287 ms GPU, 0 renderer bytes/frame) and a 320x240
accurate capture matches the CPU oracle with **0 different pixels** (`0x5DD1D7C5`);
device selection now ranks discrete > integrated > virtual > other > CPU, so the Intel
device wins without `VK_ICD_FILENAMES`. The desktop shell also presents through a Linux
X11 child window: `--gl-backend vulkan` logs `swapchain 1060x466, output 1060x466,
viewport 370,113 320x240`, displays the Joypad Test card centered in the video area,
and rescales when the window is resized to 1400x820. Wayland-only sessions have no X11
surface and use the OpenGL presenter (native Wayland Vulkan is documented unsupported). Linux also holds an
`org.freedesktop.ScreenSaver` display-sleep inhibitor for the duration of play through
a `python3-dbus` helper; acquire and release were traced with matching cookies
(`1965464518`, `1192968952`, `307216972`). A desktop exit segfault (`PLAT-13`) found in
the same pass was traced to the bundled OpenAL Soft 1.23.1 PipeWire backend being
unloaded by Silk.NET before its `atexit` handler ran; `OpenAlAudioOutput` now pins the
library on Linux, and software, OpenGL, and Vulkan sessions close with exit code 0
(2026-11-17). The same pass fixed the evdev ioctl encoding, so the Linux gamepad backend
now detects a virtual uinput pad (`connected=1`, `buttons=South`) and the two-second
`--gamepad-probe`; the 600 s real-device audio soak reports 0 dropped samples and 0
underruns on the default PipeWire endpoint. The full acceptance pass (`PLAT-10`) also
passed on 2026-11-17: boot on software/OpenGL/Vulkan, `F11` fullscreen round-trip,
`F5`/`F8` slot save/load, `Escape` pause, `F12` 320x240 screenshots, a virtual evdev pad
driving the 3DO, display-sleep acquire/release, library listing, and exit code 0. The
pass found and fixed a screenshot bug where software/Vulkan sessions took the OpenGL
capture branch and wrote a 1x1 PNG. Optical-drive boot is N/A on this host (no
`/dev/sr*`); the DPI matrix remains `PLAT-06`. Reproducible commands and numbers are in
[TestCorpus.md](TestCorpus.md) 1.1cm.

### 10.4 macOS arm64 validation (2026-11-17/18)

Validated on a NoMac cloud Mac: Apple M5 Pro (Virtual), macOS 26.6.2 (build 25G83),
arm64, Apple Paravirtual GPU with unified memory and 16 GB reported VRAM. The host is
Metal-only for acceleration; its OpenGL implementation is Apple Software Renderer 4.1
and rejects an accelerated CGL pixel format. The .NET 11.0.100 SDK was installed into
`~/.dotnet`; the XenoAtom shader compiler is rolled forward, so the .NET 8 runtime is
optional. The repository was cloned from GitHub; the BIOS folder and Wolfenstein 3D
CHD were uploaded over SSH.

| Check | Result |
|---|---|
| Full test suite | `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release`: **2,403/2,403 passed** in 11 s (native-surface build, 2026-11-18) |
| CLI version / self-test | `5DO 1.12.0 (FiveDo)`; `selftest --json` reports `ok: true` |
| 600-frame Wolfenstein boot | 0.888 s (~676 fps), 320x240, non-black final frame written to `artifacts/macos/wolf-frame.png` |
| Frontend `--smoke-test` | `FRONTEND SMOKE OK 1.12.0`; real Avalonia window opened and shut down cleanly |
| OpenGL | Avalonia's macOS backend has no `OpenGlControlBase`; `--gl-probe` now fails immediately with that explanation. CGL reports `4.1 APPLE-23.1.1 / Apple Software Renderer`; accelerated GL is unavailable |
| Metal | `MTLCreateSystemDefaultDevice()` returns `Apple Paravirtual device`, unified memory, 1024x1024x1024 max threadgroup |
| Vulkan / MoltenVK | Homebrew `vulkan-loader` 1.4.363 + MoltenVK 1.4; `--vk-probe` reports `ok: true`, `Apple Paravirtual device`, Vulkan 1.0, max texture 16,384, 0 managed bytes/frame |
| Vulkan filters | `Accurate`, `Nearest`, `SharpBilinear`, `Bicubic`, `xBR`, `HQx`, `MMPX`, and `FSR` all pass with `filterFallback: false` at 640x480 (529-975 fps offscreen) |
| Native Metal surface | `--vk-window-probe` at 1920x1080, 60 measured frames after 10 warm-up: `ok: true`, `offscreen: false`, `Apple Paravirtual device`, **60.1 fps**, `vsyncActive: true` (`fifo`), **0 renderer bytes/frame** |
| Native surface parity | 320x240 Accurate window-probe capture: `matches: true`, `differentPixels: 0`, CPU and GPU hash `4167670981` |
| Desktop presentation | `--gl-backend vulkan` runs the shell through the native `CAMetalLayer` (`VK_EXT_metal_surface`); the status bar reports `Vulkan · SharpBilinear · 59.9 fps (auto)` and gameplay renders in the window |
| Resize / fullscreen | Live resize 1060x466 → 900x438 → 1250x524 recreated the swapchain each time (`Vulkan surface resized` log) with the 4:3 viewport recomputed; `Emulation > Fullscreen` moved the swapchain to 1440x900 with a 960x720 viewport and the title screen rendered full-screen |
| Bundle / DMG | `5do-1.12.0-osx-arm64.dmg`, `.pkg`, and `.tar.gz` built on the Mac; the 104 MB tarball is self-contained, contains `libvulkan.1.dylib`, `libMoltenVK.dylib`, `MoltenVK_icd.json`, and both Apache-2.0 notices; CLI `selftest` and frontend `--smoke-test` pass without `DOTNET_ROOT` from the tarball **and** the mounted DMG; SHA-256 verifies |
| Bundled Vulkan | With no `DYLD_LIBRARY_PATH`, `DYLD_PRINT_LIBRARIES=1` loads `/tmp/5do-self2/libvulkan.1.dylib` and `/tmp/5do-self2/libMoltenVK.dylib`; `--vk-probe` returns `ok: true` with `Apple Paravirtual device` |
| Audio | All three `FIVEDO_AUDIO_TESTS=1` cases pass, including live output replacement: outputs share one OpenAL context per device because macOS lacks `ALC_EXT_thread_local_context`; Windows audio tests also pass |

The macOS-specific renderer changes are:

- Vulkan instances on macOS enable `VK_KHR_portability_enumeration` with
  `InstanceCreateFlags.EnumeratePortabilityBitKhr`; without it MoltenVK is not
  enumerated and `vkCreateInstance` returns `ErrorIncompatibleDriver`. Device creation
  also enables `VK_KHR_portability_subset` whenever MoltenVK advertises it.
- Silk.NET prefers the bundled `libvulkan.1.dylib`/`libMoltenVK.dylib`; the
  `MoltenVK_icd.json` path is installed from the renderer's static constructor so the
  loader never falls back to Homebrew. `DYLD_LIBRARY_PATH` is not required.
- The desktop shell presents through a native `CAMetalLayer` view
  (`VK_EXT_metal_surface`) added above Avalonia's content view; the view is click-through
  (`hitTest:` returns `nil`), tracks the video rectangle in points, and sizes its drawable
  from the backing scale. The swapchain is recreated on resize and `OUT_OF_DATE`.
- The offscreen `VulkanOffscreenRenderer` (`CaptureToFrame=true`) and the CPU presenter
  remain as fallbacks when the native surface cannot start.
- `--gl-probe` fails fast on macOS instead of waiting for the 30 s timeout. OpenGL is
  therefore **not** a macOS presentation path in this release; the validated macOS GPU
  path is Vulkan over MoltenVK/Metal.

The `.dmg` remains unsigned (no Developer ID identity was supplied); this is the same
unsigned drag-to-Applications DMG shape used by the release workflow. The release run
<https://github.com/purelogiccode/5DO/actions/runs/44141799807> built all five
self-contained bundles; the macOS job verified the bundled Vulkan/MoltenVK files, and
every published checksum verified after download. `PLAT-15`, `PLAT-16`, and `PLAT-18`
are closed by this pass, and so is the native Metal/Vulkan surface (`PLAT-14`).
Retina/DPI (`PLAT-17`) is validated at 1x — windowed, resize, fullscreen, the 320x240
capture, and 4K offscreen output — and keeps only its 2x row open because the rented
host's display advertises 1x modes only (2026-11-18).

### 10.5 Linux arm64 validation (2026-11-19)

Validated on a real ARM64 Azure VM: `Standard_D2ps_v6` (Neoverse-N2, 2 vCPU, 7 GiB),
Ubuntu 24.04.5 LTS, kernel `7.0.0-1020-azure`, aarch64, and no GPU. Mesa exposes only
`llvmpipe` for OpenGL and `lavapipe` (Vulkan 1.4, LLVM 20.1.2) for Vulkan. The desktop
session was Xvfb at 1920x1080 with XFCE and xrdp. The .NET 11.0.100 SDK was installed
into `~/.dotnet`, and the `v1.13.1` tag was cloned from GitHub.

The tested artifact is the published `5do-1.13.1-linux-arm64.tar.gz`
(SHA-256 `f44d2e629c0374c14d3b1780a52ac6fec9e4aac1214d53ab604a29b05afc234c`, matching
`SHA256SUMS.txt`). Both apphosts are stripped aarch64 ELF binaries, and the bundle
contains no PDB or XML documentation files.

| Check | Result |
|---|---|
| Full test suite | `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release`: **2,439/2,439 passed** in 30 s |
| `selftest --json` | `ok: true`; 15/15 checks (five for each compatible/accuracy/performance profile) |
| `bench --frames 120` | 240.3 fps, frame hash `0x76175DC5` |
| `bench --frames 600 --profile accuracy` | 325.9 fps |
| `bench --frames 120 --latency` | 260.0 fps; snapshot 9,348,653 bytes; capture 1.152 ms/frame; restore 1.142 ms/frame |
| `bios info panafz1.bin` | MD5 `f47264dd47fe30f73ab3c010015c155b`, Panasonic FZ-1, USA NTSC |
| `info "themepark.iso"` | 96,706 sectors, game ID `33e5afe454a7c4da20b419a09e2045e2`, known (Theme Park, Electronic Arts 1994) |
| 3,000-frame boot | 7.67 s, 320x240, PC `0x0007AEF8`, frame hash `0xAD4F370C`, 2,207,205 samples, DSP running, no warnings |
| Cross-architecture parity | the 600-frame hash `0x110E7DC5` and the 3,000-frame hash/PC are **identical** to Windows x64 for the same disc and BIOS |
| Audio capture | 50.05 s WAV, peak 4,809, RMS 321, 0 clipped frames; `audio analyze` reports the DSP running |
| OpenAL | `--audio-soak` with `ALSOFT_DRIVERS=null`: 0 dropped samples, 0 underruns, 66.7 ms latency. The PulseAudio software sink reports 428 ms latency and drops 58,661 of 441,441 samples |
| Frontend `--smoke-test` | `FRONTEND SMOKE OK 1.13.1`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal`; `de`, `pt-br`, and `ja` report `Datei`, `Arquivo`, and `ファイル` |
| Desktop shell | the XFCE window renders the toolbar, game list, and status bar; the software presenter runs the Theme Park intro at 59.9 fps; `--fullscreen` covers 1920x1080 |
| Vulkan presentation | `--vk-probe` 52.0 fps offscreen and `--vk-window-probe` 30.8 fps with `fifo` vsync on lavapipe; `--gl-backend vulkan` presents the game in a 1060x466 swapchain at 59.9 fps |
| OpenGL | `--gl-probe` times out after 30 s (backend null, 0 frames) under llvmpipe, matching the Linux x64 result; see [KnownIssues.md](KnownIssues.md) |
| Autopilot | Road Rash, 20,000 frames in 102.9 s (~194 fps), crash restart/menu advance/pacing active, no warnings, frame hash `0x898FAD6E` |
| Disc convert | Theme Park ISO to CHD in 4.53 s; source and output game ID match |
| 4DO state roundtrip | `state export-4do` writes 5,620,484 bytes and `state import-4do` writes 813,275 bytes; `state inspect` accepts the result |
| Packages | the AppImage (FUSE and `--appimage-extract-and-run`) reports 1.13.1 and passes the frontend smoke; `5do_1.13.1_arm64.deb` installs `/usr/bin/5do` and `/usr/bin/5do-cli` and passes CLI `selftest` plus the smoke; the `aarch64.rpm` metadata and file list are correct; the Flatpak installs its 26.08 runtime, runs the CLI `selftest`, and renders the game at 59.9 fps |

The renderer, audio, and TAS findings from this host are:

- Linux arm64 has no validated GPU: every frame came from llvmpipe/lavapipe. Hardware
  GPU presentation remains validated on the bare-metal Intel HD 4000 host (§10.3), not
  here. The auto backend selects the OpenGL video presenter, which leaves a 1x1 black
  surface under llvmpipe; `--gl-backend software` (CPU) and `--gl-backend vulkan`
  (lavapipe) both present correctly, so the VM needs one of those explicit backends.
- Vulkan video presentation honours `RendererSettings.IntegerScale`, so the 320x240
  source is shown 1:1 in a pane too short for a 2x scale. That is the documented default
  rather than a regression; the CPU and fullscreen paths scale to fit.
- The VM has no sound card. OpenAL runs through a PulseAudio null sink, so the 428 ms
  latency and dropped samples belong to the software sink; the OpenAL null backend
  produces 0 drops. Real-device audio remains validated on the bare-metal host.
- `movie verify` reported a one-frame shortfall (`frames 598 != 599`) and matching
  hash/PC/state mismatches for both disc and `--state-in` recordings in 1.13.1. The same
  numbers reproduced on Windows x64, so the defect was platform-neutral; `SYS-26` fixed
  it in 1.13.2 by recording the emulated frame span and resolving the recorded
  disc and BIOS.

### 10.5A UX-61 completion tracking and Continue shelf (2026-12-11)

Validated on the same `linuxarm-test` VM (Ubuntu 24.04.5 aarch64, `Standard_D2ps_v6`,
no GPU) from a `git archive` of the UX-61 branch, built with .NET 11.0.100 in
`~/.dotnet`. The desktop ran under Xvfb 1440x900 with `--gl-backend software`.

| Check | Result |
|---|---|
| Full test suite | `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release`: **3,104/3,104 passed** |
| `library completion` list | 2 discs: `[Unset] Road Rash`, `[Playing] Theme Park`; state path resolved from `FIVEDO_DATA_DIR` |
| `library completion --set` | `--game themepark.iso --set completed` reported `Completed` and `completedAt`; the state file kept `Favorite`, `PlaytimeSeconds 900`, and `LaunchCount 2` |
| `library completion --status` | `--status completed --json` returned `total 2`, `completed 1`, and one matching entry with its game ID and completion timestamp |
| Version 1 migration | a seeded `Version: 1` record loaded with favorites, play time, and launch history intact and status `Unset` |
| Desktop badges | the Theme Park card showed the completed badge over the cover art, the filled favorite star, and `29m` play time |
| Continue shelf | the **Continue** row listed Theme Park; one click booted the disc and resumed its newest state, the status line reported `Resumed autosave at frame 36601`, and the header showed `Slot 1/10`. The rolling autosave (frame 36,601) was newer than manual slot 1 (frame 300), so the documented precedence picked the autosave |
| Continue precedence | host tests cover newest manual slot vs autosave, manual-on-tie, other-game autosave rejection, ordering, and the five-entry cap |
| CLI set/list | `--set abandoned` reported `[Abandoned] Theme Park`; `--status abandoned --json` returned `total 2`, `abandoned 1`, and the matching entry |
| Frontend smoke | `FRONTEND SMOKE OK 1.22.0`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal` |

This acceptance ran on the UX-61 branch before integration with `SYS-31`, `UX-63`,
`VID-20`, and the theme fix. The post-integration suite passed **3,132/3,132**; the
current `master` suite is **3,247/3,247** after `UX-51`, `UX-54`, `UX-55`, `UX-62`, and `VID-21`.

The acceptance run also found and fixed a pre-existing decoration bug: cover
resolution ran on raw scanner entries and then called `LibraryItem.Update(entry)`, which
dropped favorites, play time, collections, and completion badges from the visible cards
after the online cover catalog resolved. The in-place update now reapplies
`DecorateEntry`, and `LibraryItemTests` covers the completion notification surface.

### 10.5B UX-62 per-game data cleanup (2026-12-12)

Validated on Windows x64 with the same synthetic fixture used by the host and CLI tests.
No emulation code changed, so frame hashes, PC, audio, and save-state formats are
unaffected.

| Check | Result |
|---|---|
| Full suite | `dotnet test 5DO.sln -c Debug` and `-c Release`: **3,169/3,169 passed** at UX-62 time |
| Category sizes | `GameDataUsageTests` creates state/autosave, screenshot/sidecar, recording, cheat, patch/profile, cover, metadata, and library-state data; every file item equals its on-disk length and every category total equals the sum of its items |
| Scoped deletion | deleting Screenshots removes only that game's image and sidecar; another game's screenshot, the recording, and the cheat remain |
| Refusals | a patch file, patched image, and cached/shared cover outside the managed folders report `CanDelete: false`; the patch profile is removed but the user files remain |
| Migration | a path-keyed `library-state.json` record is found for a game whose ID is now known and is removed by the metadata category |
| Orphan dry run | `library clean --dry-run` reports the orphaned state, screenshot, recording, cheat, metadata, and library-state records while leaving every file in place; `--confirm` removes only those items and keeps the library game's data |
| CLI JSON | `library data --json` reports all seven categories and their byte totals; `library clean --dry-run/--confirm --json` reports `dryRun`, `orphans`, `deleted`, `freedBytes`, `entries`, `refused`, and `errors` |
| Frontend smoke | `FRONTEND SMOKE OK 1.22.0`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal` |

### 10.5C UX-55 per-game notes (2026-12-12)

Validated on Windows x64 with synthetic ISO fixtures. No emulation code changed, so
frame hashes, PC, audio, and save-state formats are unaffected.

| Check | Result |
|---|---|
| Schema migration | version 1 and 2 `library-state.json` files load in place and become version 3; existing favorites, play time, launch history, collections, and completion state survive |
| Persistence and clearing | setting a note round-trips through `LibraryStateStore`; whitespace is trimmed; clearing removes the note text and keeps the other user data; clearing a game with no state record does not create one |
| Search and presentation | note text matches `LibraryQuery`; the decorated library entry exposes the note in `DetailText` and `LibraryItem.Tip`; the metadata overlay never overwrites it |
| CLI | `library note --game --set`, `--game`, `--folder`, `--query`, `--all`, and `--clear` report the expected note and counts in text and JSON; `--set` without a value, a missing game path, and `--set`/`--clear` together are rejected |
| Tests | `LibraryNotesTests`, `CliLibraryNoteTests`, and the extended `LibraryItemTests` pass in the full **3,247/3,247** suite |
| Frontend smoke | `FRONTEND SMOKE OK 1.22.0` after constructing the updated Game Details and Game Metadata windows |

### 10.5D VID-21 GPU CEL feasibility (2026-12-12)

Validated on Windows x64 with the local `J:\Panasonic 3DO` corpus and
`bios/panafz1.bin`. The probe added opt-in `Madam.ProfileCel`/`CelProfileStats` counters
and `run --cel-profile`; normal runs do not change frame hashes. The CEL time is the time
spent inside `CelRasterizer` calls, not the whole frame.

| Title | Frames | Run time | CEL time | CEL share | Commands | Pixels |
|---|---:|---:|---:|---:|---:|---:|
| Jurassic Park Interactive | 6,000 | 19.41 s | 1,777.28 ms | 9.16% | 1,062 | 21,507,963 |
| BladeForce (menu) | 6,000 | 19.67 s | 49.69 ms | 0.25% | 7 | 309,714 |
| Off-world Interceptor | 8,000 | 22.87 s | 1,408.28 ms | 6.16% | 43,424 | 29,427,315 |
| Road Rash (autopilot) | 6,000 | 47.07 s | 15,999.61 ms | 34.0% | 449,203 | 232,453,460 |

A second Jurassic Park run at 3,000 frames reported 1,119.43 ms in 9.07 s (12.3%). The
probe did not find arbitrary-quad CELs in the Jurassic Park, BladeForce, or Off-world
captures; Road Rash recorded 315,515 arbitrary-quad commands. The same 3,000-frame
Jurassic Park run produced hash `0x771B20AC` and PC `0x00020600` with and without
`--cel-profile`, so the instrumentation is measurement-only. The share is title-dependent,
and Road Rash's 34% is the strongest reason to revisit a title-specific prototype later;
the probe is deferred for this pass with the architecture and effort analysis in
[`GpuCelFeasibility.md`](GpuCelFeasibility.md). `CelRasterizerTests` covers the counters,
including reset and the packed-command/pixel path. The current Debug and Release suites
pass **3,247/3,247**.

### 10.6 Windows arm64 validation (2026-11-19)

Validated on an Azure `Standard_D2ps_v6` (Cobalt 100, 2 vCPU / 8 GB) running Windows 11
Pro 25H2 build 26200, ARM64, with the Microsoft Basic Render Driver and no audio
endpoint. The .NET 11.0.100 SDK was installed into `C:\Users\azureuser\dotnet`; the
`v1.13.1` tag was uploaded as a `git archive` ZIP because the image has no `git`.

The tested artifact is the published `5do-1.13.1-win-arm64.zip`
(SHA-256 `c9925bfb6efc2d0e125fecf6e485ac1cbe9395b04a121d16022d21516d7c9e0a`, matching
`SHA256SUMS.txt`). `FiveDo.exe`, `FiveDo.Cli.exe`, `libSkiaSharp.dll`,
`libHarfBuzzSharp.dll`, `OpenAL32.dll`, `soft_oal.dll`, and `av_libglesv2.dll` all
report the ARM64 PE machine type, and the bundle contains no PDB or XML files.

| Check | Result |
|---|---|
| Full test suite | `dotnet test tests\FiveDo.Tests\FiveDo.Tests.csproj -c Release`: **2,439/2,439 passed** in 51 s |
| `selftest --json` | `ok: true`; 15/15 checks across compatible, accuracy, and performance |
| `bench --frames 120` | 297.0 fps, frame hash `0x76175DC5` |
| `bench --frames 600 --profile accuracy` | 332.1 fps |
| `bios info panafz1.bin` | MD5 `f47264dd47fe30f73ab3c010015c155b`, Panasonic FZ-1, USA NTSC |
| `info "themepark.iso"` | 96,706 sectors, game ID `33e5afe454a7c4da20b419a09e2045e2`, known |
| 3,000-frame boot | 7.43 s, 320x240, PC `0x0007AEF8`, frame hash `0xAD4F370C`, no warnings |
| Cross-architecture parity | 600-frame hash `0x110E7DC5` and 3,000-frame hash/PC identical to Windows x64 and Linux arm64 |
| Audio capture | 50.05 s WAV, peak 4,809, RMS 321.45, 0 clipped frames |
| Frontend `--smoke-test` | `FRONTEND SMOKE OK 1.13.1`; `locale=pt-br` reports `firstMenuHeader=Arquivo` |
| Desktop shell | windowed Theme Park at 61.5 fps through ANGLE (`OpenGL ES 3.0`, Microsoft Basic Render Driver); `--fullscreen --gl-backend software` fills 1024x768 |
| Probes | `--gl-probe` ok at 17.9 fps (640x480, 30 frames); `--d3d-probe` ok at 17.1 fps; `--vk-probe` fails with `vkCreateInstance ErrorIncompatibleDriver` (no driver) |
| Autopilot | Road Rash, 20,000 frames in 215.6 s, frame hash `0x898FAD6E`, PC `521772`, no warnings — identical to Linux arm64 |
| Disc convert | Theme Park ISO to CHD in 9.08 s; source and output game ID match |
| TAS | state save/inspect/resume, `movie record` and `movie play` (300 frames) pass; `movie verify` reproduced the 1.13.1 one-frame shortfall, fixed in 1.13.2 by `SYS-26` |
| Packages / CLI | the ZIP is the only Windows arm64 asset; portable mode writes `nvram.ram` beside the apphost, and `update --json` selects `5do-1.13.1-win-arm64.zip` |
| Doctor | OpenGL, the Vulkan loader, and OpenAL load; the BIOS warning is expected because the folder contained only discs |

The Windows-specific findings are:

- **The bundled OpenAL Soft runtime now loads on a clean image.** The 1.13.x bundle
  needed the Visual C++ 2015-2022 ARM64 redistributable: without it, OpenAL reported
  `Could not load from any of the possible library names` and the emulator ran silently.
  The current Windows bundles ship the app-local MSVC runtime (`vcruntime140.dll` and
  `msvcp140.dll`, plus `vcruntime140_1.dll` on x64) beside `OpenAL32.dll`. On a clean
  Windows 11 ARM64 image with the redistributable uninstalled, the old bundle reported
  `OpenAL: not found (OpenAL32.dll)` while the published 1.14.2 ARM64 bundle reported
  `OpenAL: loaded OpenAL32.dll`; the x64 bundle also loaded its app-local runtime under
  x64 emulation. A 600-frame Theme Park run on the clean ARM64 image produced frame hash
  `0x110E7DC5` and PC `22892`, identical to Windows x64, and `selftest --json` passed
  all 15 checks. A 60-frame `--audio openal` run with `ALSOFT_DRIVERS=null` exited 0
  and produced 44,144 samples, and the desktop `--smoke-test` reported
  `FRONTEND SMOKE OK 1.14.2` with a clean shell shutdown. The VM still has no audio
  endpoint, so real-device playback remains unvalidated; `ALSOFT_DRIVERS=null` is still
  required for audio-path tests.
- **The VM has no Vulkan driver.** `--vk-probe` fails with `ErrorIncompatibleDriver`;
  the validated presentation paths are ANGLE/GL ES 3.0 and Direct3D 11 on the Basic
  Render Driver. Hardware GPU evidence remains the Windows x64 desktop.
- **GUI automation needs an interactive session.** SSH lands in session 0 with no
  desktop; the shell was exercised through autologon plus `schtasks /IT`, and the
  fullscreen D3D surface blocks GDI capture, so the fullscreen evidence uses the
  software presenter.

### 10.7 Windows x64 physical optical drive (2026-11-21, issue #8)

Validated with the v1.15.0 optical-drive work (commit `57c8c20`) on the issue reporter's Windows 11 x64
machine and a Pioneer BD-RW BDR-S13JX. The drive has a 3DO disc's custom filesystem, so
Windows does not expose a mounted volume and may not assign a drive letter; the old
`DriveInfo.IsReady` filter reported "No optical drive with media was found."

| Check | Result |
|---|---|
| Drive discovery | `\\.\CdRomN` device probe with `IOCTL_STORAGE_CHECK_VERIFY2`; lettered drives keep their letter |
| Virtual letterless drive | `doctor` reported `\\.\CdRom0`; `info \\.\CdRom0` read all 22 sectors |
| Burned CD-R boot | Reporter confirmed the games boot and reach their FMV intro sequences |
| Physical CD-DA | v1.16.0: the drive TOC is exposed through `ITrackedDiscSource`, and raw 2352-byte frames use `IOCTL_CDROM_RAW_READ` (CDDA) or Linux `CDROMREADAUDIO`. v1.16.1: `disc tracks E:` lists all six tracks of the reporter's Red Book audio CD and `disc audio E:` extracts track 1 (164.28 s, peak 31659, RMS 7248.66, 0 clipped); the FZ-10 player transport remains inert (SYS-01) |
| Host read errors | v1.16.0 confirmed on the reporter's machine: the sector-103777 CRC is a Warning, emulation continues, and the FMV resumes after the drive's recovery pause |
| Follow-up: JIT soft reset | Reset PC/CPSR/R14_svc survive the compiled-block boundary (`ArmJitSoftResetTests`) |
| Follow-up: input | One active joypad with disabled `None` ports uses the legacy 16-byte PBUS packet (`InputManagerTests`) |
| Full suite | **2,576/2,576** in Debug, build 0 warnings/0 errors |

The reporter's CD-R boot closes the SYS-21 `Done when` line. Physical CD-DA is
implemented from the drive TOC and raw-audio requests; the Windows TOC and cooked read
paths were validated on a mounted virtual optical drive during 1.15.0, and the reporter's
real Red Book audio CD exercised the raw CDDA path on hardware during 1.16.1 (see §10.8).
The v1.16.0 release workflow repeated the Windows x64 (CLI + desktop smoke) and Linux x64
(CLI + desktop smoke, `.deb`/`.rpm` install) checks; all passed.

### 10.8 3DO collection optical sweep (2026-11-21, Windows x64)

The local `J:\Panasonic 3DO` collection has **1,366 CHD images** and **496 unique game
IDs**. Every image opened and every track's first, middle, and last native sector read
successfully. One representative per unique game ID, including all three audio-only
discs, was fully sector-verified:

| Check | Result |
|---|---|
| Images opened / track TOC parsed | **1,366/1,366**, 0 errors |
| Unique game IDs | **496**, all database-known |
| Track layouts | 1,363 single-data; 3 audio-only (4, 14, and 99 tracks); no mixed-mode images |
| First/middle/last native-sector probe | **0 errors** across every track |
| Full native-sector verification | **496/496 unique-title representatives**, 0 read errors |
| Audio-only full verification | A&M 102,265; Oyaji 55,745; D's Diner 96,962 sectors, all verified |
| BIOS boot matrix | **26/26 cases** at 3,000 frames, `ok: true`, no errors |
| US BIOSes | FZ-1, FZ-10, GoldStar, Sanyo; auto selected FZ-10 |
| Arcade BIOSes | patched FZ-10 + `3do_arcade_saot`; Crime Patrol auto-selected patched |
| Japan BIOSes | FZ-10J; WorldCup Super Stadium and Shiru Miru also loaded the Kanji BIOS2 |
| PAL BIOSes | FZ-10E Anvil; auto selected Anvil |
| Audio-only player | TOC lists tracks, transport remains STOP (SYS-01; 4DO has the same BIOS limitation) |

Non-JSON `disc verify` now prints opening/progress lines to stderr; `--json` stays a
single document. The verifier uses the native track total for mixed-mode discs, so audio
tracks after the data volume do not make a healthy disc look short. The new
`disc audio <disc> --track N --out trackN.wav` command extracts a CD-DA track to a
44.1 kHz WAV from an image or a physical drive; a synthetic data+audio CUE is covered by
`CliProcessTests`. Full suite **2,579/2,579**, build/format/InspectCode clean.

The issue #8 reporter's Way of the Warrior CD-R produced one data track at 157,996
frames and `disc verify E:` read **157,996/157,996 sectors**, 0 errors, hash
`0x84b2bef01d157a9f`, matching the CHD full-verification hash exactly. That confirms the
physical drive input path. The burn has no CD-DA track (`disc audio --track 1` correctly
reports data); the physical CD-DA test used a Red Book audio CD instead (§10.9), and the
`A&M Music Sampler` image track produced a non-silent 112.33 s WAV.

### 10.9 Physical Red Book CD-DA (2026-11-22, Windows x64)

The issue #8 reporter inserted a Red Book audio CD into the same `E:` drive and ran the
1.16.1 CLI:

| Check | Result |
|---|---|
| `disc tracks E:` | 6 tracks, all `type=audio format=raw`; no data track |
| Track 1 geometry | 12,321 frames, 28,978,992 bytes, start 0 |
| `disc audio E: --out track1.wav` | wrote 12,321 sectors (164.3 s) |
| `audio analyze track1.wav --json` | 44.1 kHz, stereo, 16-bit, 164.28 s, **peak 31659**, **RMS 7248.66**, 0 clipped frames |

The non-silent peak/RMS confirms the Windows `IOCTL_CDROM_RAW_READ` CDDA path works on a
real drive and that the WAV is real music, not zero-filled sectors. The direct
`disc audio` path is the definitive hardware CD-DA test because the FZ-10 BIOS player
still shows STOP (SYS-01).

**No known 3DO game uses CD-DA tracks.** All **672** cue sheets in the Redump Panasonic
3DO set (<http://redump.org/cues/3do/>, downloaded 2026-11-22) contain only
`TRACK 01 MODE1/2352`; zero contain a `TRACK nn AUDIO` entry. The
local collection agrees: 1,363 single-data images and 3 audio-only images, with no
mixed-mode game. Retail 3DO titles stream music as data-track audio (ADPCM/Cinepak), so
there is no game disc to use for an in-game CD-DA test; a normal music CD is the correct
test disc, and the reporter's result above is that test.

### 10.10 Cross-platform 1.17.1 release-bundle validation (2026-11-25)

The release bundles built from commit `9003dea` (CI run 45662940544) were exercised on
all five targets with **Wolfenstein 3D (USA).chd**, **panafz1.bin**, 600 frames, and
`--audio null`. Every host produced frame hash `0x110E7DC5` (decimal `286162373`),
PC `366944`, game ID `3dfcdbbff14ffb59e157e27f18d9df7b`, and the same 600-frame PNG
SHA-256 `57580743a08a3f4ebdf57240cbcc997002ef63b7234531f946127f1495973f43`.
`selftest` reported 15/15 and the frontend smoke passed on every target
(`FRONTEND SMOKE OK 1.17.0` for these pre-release bundles).

| Target | Host | Full suite | Probes / notes |
|---|---|---|---|
| Windows x64 | PETERSONPC (Ryzen 9 7900, Radeon RX 580) | 2,602/2,602 | OpenGL and Direct3D 11 probes passed |
| Windows arm64 | Azure `winarm-test` (Cobalt 100) | 2,602/2,602 | GL/ANGLE and Direct3D 11 probes passed; both apphosts and bundled native DLLs are PE `0xAA64` |
| Linux x64 | Hyper-V `LinuxMint` (x86_64) | 2,602/2,602 | CPU bundle and X11 smoke |
| Linux arm64 | Azure `linuxarm-test` (Neoverse-N2) | 2,602/2,602 | `xvfb-run` smoke; no GPU |
| macOS arm64 | NoMac Apple M5 Pro (virtual) | 2,602/2,602 | CLI and smoke run from the mounted DMG |

The five bundle SHA-256 values were recorded locally:

| Bundle | SHA-256 |
|---|---|
| `5do-1.17.0-win-x64.zip` | `7B505721BAD095BC4FBC2F12B1A3AAEDCBA30363E61704BE241B079217A5586D` |
| `5do-1.17.0-win-arm64.zip` | `E4AFC7A047452107540A6CF9F2C3E10F230E24353A1F95039FFFC6197AF2799F` |
| `5do-1.17.0-linux-x64.tar.gz` | `C9E0F0C1D7D394D861C9D772479B0A5806164D3166039E2B46917A8F66053712` |
| `5do-1.17.0-linux-arm64.tar.gz` | `ADE0798EBA2F7692B8A4A06B653A9E99B4910AD47AACE0A6F97D6975450BA29B` |
| `5do-1.17.0-osx-arm64.dmg` | `74730B804BF5363226CA081194A3D6F569DD2071B2F136C913EE6E85AA9B3E9E` |

The run used the 1.17.0 version string because it validated the post-1.17.0 master
before the 1.17.1 version bump; the release workflow rebuilds the same sources as
1.17.1. The published v1.17.1 release (run
<https://github.com/purelogiccode/5DO/actions/runs/45690464736>) contains 17 assets; both
checksum manifests verify, and no signature or keyring assets are present.

### 10.11 Physical CD-R re-burn, Way of the Warrior (2026-11-25, Windows x64)

The issue #8 reporter burned a second copy of **Way of the Warrior** and retested on the
published 1.17.0 Windows x64 build (the read-error handler has been in place since 1.16.0):

| Observation | Result |
|---|---|
| Boot from the burned CD-R | Boots; FMV intro sequence plays |
| Sector-103777 fault | **Does not recur**; no "Emulation fault" / core stop |
| FMV behavior | First re-test: brief pause under one second. Repeat run on 1.17.0: no pause, no warning, FMV completed |
| Gameplay after the FMV | Reaches the first match with no further errors |
| `disc verify E: --max-errors 8` | 157,996/157,996 sectors, 0 errors, hash `0x84b2bef01d157a9f` |

The re-burned disc produces **the same hash as the first burn**, so the two copies are
byte-identical. The earlier core stop was therefore intermittent read reliability at
sector 103777, not corrupt disc data. The first burn reproduced a recoverable CRC at that
sector and, on 1.15.0/1.16.0, either stopped the core or forced a warning-level retry; the
second copy does not fault.

The final log from the 1.17.0 run contains **no warnings, no read errors, and no
sector retries**, and the FMV played through to the pause. That confirms the remaining
sub-second pause is intermittent host read latency (a slow drive read on a marginal
spot), not an emulator fault; `PhysicalDiscSource` reads a drive synchronously on the
emulation thread and deliberately skips the sector prefetcher so media errors surface at
the offending sector. No image or CHD shows it, and it did not reproduce on the final run.

### 10.12 High-refresh frame interpolation (2026-11-26, Windows x64)

Windows 11, NVIDIA RTX 4070, 3440x1440 at 164 Hz, Road Rash (EU) with `panafz1.bin`,
640x480 CRT output. The **Settings > Video > Frame interpolation** toggle requires a
fixed rate above 60 Hz and is disabled with VRR:

| Renderer | Emulated | Presentation | Notes |
|---|---:|---:|---|
| OpenGL 4.0 | 59.5-60.4 fps | 148-167 Hz | 164-165 Hz typical; `gpu 0.14-0.18 ms`, `present 0.41-2.76 ms` |
| Vulkan 1.2 (RTX 4070) | 59.8 fps | 132 Hz | swapchain 1590x697, live-resized to 1978x751 |
| Direct3D 11 | 60.0 fps | 83 Hz | 640x480 child surface |

The status bar showed `interp`, the overlay reported `audio ... u0 d0` (no underruns or
dropped samples), and input-to-submit telemetry stayed near 3.0-3.4 ms mean. The
toggle-off run presented at 167 Hz with no `interp` marker and no interpolation log.
The emulated machine, input sampling, audio clock, frame/state/audio hashes, and save
states are unchanged: the 36,000-frame headless run kept `0x8929E80A` / PC `0x0006826C`,
and two independent 600-frame runs matched at `0x76175DC5` / PC `0x00001BD0`. Blended
frames use the 15-bit direct-color path, and the visible output lags the newest field by
up to one field period; see [Performance.md](Performance.md) §8.9 and
[TestCorpus.md](TestCorpus.md) 1.1cv for the full evidence and limits.

### 10.13 Patterned GPU bars and live CPU clock (2026-11-26, Windows x64)

Windows 11, RTX 4070, 1612x986 window. The Settings > Video void pattern now renders in
the GPU bars: Checker was verified on OpenGL (direct and fixed-output blit paths),
Direct3D 11, and Vulkan; FourDO was verified on OpenGL; Solid kept the configured
`#FF101010` base. The pattern is presentation-only and the settings round-trip through
`RendererSettings.VoidPattern`. The CPU clock multiplier now applies at the next frame
boundary without recreating the machine; six `LiveClockTests` prove the live switch
matches a clock override of the same pre-switch state, a post-switch save state is
deterministic, stock-speed runs are unchanged, and every component clock follows the
machine. Full suite **2,638/2,638**; build and `dotnet format` clean. See
[TestCorpus.md](TestCorpus.md) 1.1cw and [Video.md](Video.md) "Void patterns".

### 10.14 MP4 video recording (2026-11-26, Windows x64 / Linux x64 / macOS arm64)

Windows 11, RTX 4070, FFmpeg 8.1.1 with libx264/h264_nvenc/AAC. `--record-mp4` on a
3,600-frame Road Rash run produced a 3,724,569-byte 60.060 s MP4 (H.264 320x240 at
60000/1001, AAC 44.1 kHz stereo; decoded audio peak 15,551 / RMS 1,860.2, 0 clipped).
The desktop **File > Record MP4...** path produced a 17.601 s 640x480 MP4 with 1,056
frames and non-silent AAC (peak 29,702 / RMS 4,267.8). A UI-automation pass selected High
in Settings > Video > MP4 quality, pressed OK, and persisted `"Mp4Quality": "High"` to an
isolated settings file.

Linux x64 (Ubuntu 24.04, FFmpeg 6.1.1) ran the same Road Rash source at 3,600 frames:
a 3,728,689-byte 60.060 s H.264/AAC MP4, and decoded audio peak 15,491 / RMS 1,787.9 on
the 3,000-frame high test. Three 3,000-frame runs measured **Low 1,720,357 / Medium
2,967,726 / High 5,190,590 bytes**. The frontend `--smoke-test` passed with OpenGL 4.2.

macOS arm64 (macOS 26.6.2, FFmpeg 9.0.2 with libx264/h264_videotoolbox/AAC) recorded
Wolfenstein 3D at 3,600 frames: a 4,123,123-byte 60.060 s H.264/AAC MP4 with decoded
audio peak 32,400 / RMS 5,066.3 and 0 clipped. `Mp4RecorderTests` passed on both hosts,
and the macOS `--smoke-test` reported `FRONTEND SMOKE OK 1.17.1`.

All runs used an external FFmpeg; 5DO does not bundle an encoder. Fast-forward and rewind
stop the recording and pause omits the gap. The desktop menu was exercised on Windows;
Linux and macOS ran the frontend smoke and the same validated `Mp4Recorder` CLI path.
See [TestCorpus.md](TestCorpus.md) 1.1cx.

### 10.15 v1.18.0 release validation (2026-11-26)

The 1.18.0 source gate passed the full Release suite **2,644/2,644**, build,
`dotnet format`, `jb inspectcode --severity=WARNING`, and `mkdocs build --strict`. The
release adds read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB readers with synthetic
data/audio, malformed-input, factory, library, and database tests; representative
real-image parity remains `SYS-29`. The review fixed relative descriptor paths, stored
first-track pregaps, split-volume truncation, cache identity, and cache publication, and
added regression tests for relative paths and pregaps.

A post-fix 600-frame Road Rash CLI recording produced a 10.010 s H.264/AAC MP4 with a
4:3 display aspect (320x240, SAR 1:1, 60000/1001). MP4 finalization now uses a sibling
temp file, failed recordings remove their temp WAV/video, and `--record-frames` caps the
WAV. Interpolation resets after pause/step/rewind/state load/disc change; the Vulkan void
pattern is no longer vertically mirrored; the OpenGL void program is released; and a live
clock change clears rewind history and rescales the Quartz/Clio accumulators.

The published Windows x64 bundle reports 1.18.0, passes `selftest` 15/15, reproduces the
600-frame Wolfenstein 3D hash `0x110E7DC5` / PC `0x00059960`, writes a 10.010 s H.264/AAC
MP4 with DAR 4:3, and reports `FRONTEND SMOKE OK 1.18.0`. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45855166556> built all five bundles and
the Linux packages and published 17 assets. Both `SHA256SUMS.txt` and
`SHA256SUMS-linux.txt` verified with **0 mismatches**. The local copy is
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.18.0-win-x64.zip`.

### 10.16 Automatic FFmpeg installation (2026-11-26)

`FfmpegProvisioner` pins FFmpeg 6.1.1 Windows, 7.0.2 Linux, and 6.0 macOS builds for
Windows x64/arm64, Linux x64/arm64, and macOS arm64. A download is explicit
(**Settings > Install FFmpeg**, the MP4 prompt,
or `5do ffmpeg install`), HTTPS-only, size-limited, streamed to a temporary file, and
verified against the pinned SHA-256 before it is moved into place. The installer then
runs `-version` and `-encoders` and requires libx264 (or a platform H.264 encoder) plus
AAC.

On Windows x64 the CLI installed 82,797,568 bytes with SHA-256
`04e1307997530f9cf2fe35cba2ca7e8875ca91da02f89d6c7243df819c94ad00`, version
`6.1.1-essentials_build-www.gyan.dev`, beside `FiveDo.Cli.exe`; `ffmpeg status --json`
reported it ready, and a 600-frame run produced a 10.010 s H.264/AAC MP4 with DAR 4:3.
Linux x64 installed the 7.0.2 build (`e7e7fb…3eb99`) beside the CLI and marked it
executable. macOS arm64 installed the 6.0 build (`a90e3d…6584`) into
`~/Library/Application Support/5DO/tools/ffmpeg`, the intended read-only-app-bundle
fallback. `FfmpegProvisionerTests` covers the five platform entries and checksum
rejection.

The v1.18.1 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45916148140> built all five bundles and
the Linux packages and published 17 assets. Both `SHA256SUMS.txt` and
`SHA256SUMS-linux.txt` verified with **0 mismatches**. The published win-x64 bundle
reports 1.18.1, passes `selftest`, reproduces hash `0x110E7DC5` / PC `0x00059960`,
reports `FRONTEND SMOKE OK 1.18.1`, and installed FFmpeg 6.1.1 beside the CLI; its
600-frame MP4 is 10.010 s H.264/AAC with DAR 4:3. The local copy is
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.18.1-win-x64.zip`.

The v1.19.0 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45960321450> built all five bundles and
the Linux packages and published 17 assets. Both `SHA256SUMS.txt` and
`SHA256SUMS-linux.txt` verified with **0 mismatches**. The published win-x64 bundle
reports 1.19.0, passes `selftest` 15/15, reproduces hash `0x110E7DC5` / PC `0x00059960`,
reports `FRONTEND SMOKE OK 1.19.0`, and completes a 600-frame netplay host/join with
matching frame/audio hashes (`0x110E7DC5` / `0x035F6315`); its 600-frame MP4 is 10.010 s
H.264/AAC with DAR 4:3. The local copy is
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.19.0-win-x64.zip`. Raw reports:
[host](data/netplay-release-host-600.json), [join](data/netplay-release-join-600.json).

### 10.17 v1.20.0 lobby prototype and release bundles (2026-11-28)

The v1.20.0 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46108633103> built the five bundles and
Linux packages and published 17 assets. Both `SHA256SUMS.txt` and `SHA256SUMS-linux.txt`
verified with **0 mismatches** (the win-x64 hash was rechecked locally). The published
win-x64 bundle reports 1.20.0, passes `selftest` 15/15, reproduces the 600-frame hash
`0x110E7DC5` / PC `0x00059960`, and reports `FRONTEND SMOKE OK 1.20.0`. The local copy is
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.20.0-win-x64.zip`. The lobby service at
`https://lobby.purelogiccode.com` completed room create/join/delete, WebSocket signaling,
TCP relay pairing, and a UDP relay probe (7/8 replies) on 2026-11-27; see
[Lobby.md](Lobby.md) §7.4.

### 10.18 v1.21.0 desktop lobby and release bundles (2026-11-28)

The desktop **Netplay > Host Session...** and **Join Session...** dialogs add **Use the
online lobby** with room codes, automatic punching with relay fallback, forced relay or
direct-only transport, room close on **Stop Session**, and reconnect through the stored
room token. `LobbyNetplaySession` parses the room id and bearer token for both roles, and
malformed tokens surface as a dialog error. The desktop host and join were validated
against a CLI peer through `https://lobby.purelogiccode.com`:

| Direction | Room | Frames | Result | Transport | Frame hash | Audio hash |
|---|---|---|---|---|---|---|
| Desktop host + CLI join | `F9EH4J` | 600 | `ok=true` | direct | `820256197` | `56582933` |
| CLI host + desktop join | `B5K46B` | 600 | `ok=true` | direct | `820256197` | `56582933` |

The desktop host used `HighResolution=True`; the CLI peer matched it with `--high-res`.
A self-contained win-x64 bundle built from master hosted room `YAZ5DP` and joined it with
the bundled CLI: 600 frames, `ok=true`, direct transport, frame hash `820256197`, audio
`56582933`. Full suite **2,694/2,694**.

The v1.21.0 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46115932046> built the five bundles and
Linux packages and published 17 assets. Both `SHA256SUMS.txt` and `SHA256SUMS-linux.txt`
verified with **0 mismatches**. The published win-x64 bundle reports 1.21.0, passes
`selftest` 15/15, reports `FRONTEND SMOKE OK 1.21.0`, and hosted room `3UTU8Z` for a
600-frame join with the bundled CLI (`ok=true`, direct transport, frame hash `820256197`,
audio `56582933`). The local copy is
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.21.0-win-x64.zip`.

### 10.19 Windows DirectInput gamepad (2026-11-28, Windows x64)

A USB DualSense (`VID_054C&PID_0CE6`) validated the DirectInput backend on Windows 11
x64. The pass found and fixed three real defects: `dinput8.dll` does not export
`c_dfDIJoystick2`, so the source never initialized; the HID axes report 0-65535 rather
than -10000..10000; and the PlayStation axis/button order differs from the classic Xbox
order. The probe reported `connected=1`, `layout=PlayStation`, all four face buttons
(South/East/North/West), Create/Options (Select/Start), L3/R3
(LeftStick/RightStick), both sticks, D-pad Up/Down, and analog L2/R2. All 17 DirectInput
tests pass. Evidence: [TestCorpus.md](TestCorpus.md) 1.1dd and
[Configuration.md](Configuration.md) §3.1.

### 10.20 Unique-title render soak (2026-11-29, Linux x64)

The 5DO 1.21.0 Linux x64 CLI ran all **414 unique titles** on the bare-metal `linuxgpu`
host (Linux Mint 22.3, i7-3615QM) from the read-only SMB corpus, with automatic BIOS
selection and the `tierb-10min.txt` input script. Each title ran **30,000 frames**
(**60,000** for the known-slow set; **Policenauts - Pilot Disk** was capped at 10,000
after its 30,000-frame run stalled beyond 10,000), with captures at 120, 600, 1,200,
2,400, 3,600, 6,000, 10,000, and 20,000 frames plus the final frame.

| Result | Count |
|---|---:|
| Titles | 414 |
| Runs ok | 414 |
| Timeouts | 0 |
| Rendered | 412 |
| Minimal render | 1 |
| No render | 1 |

- **Policenauts - Pilot Disk** completed at 10,000 frames (`0xF95C7B2D`); its 30,000-frame
  runs stall after roughly 10,000 frames, so the reduced cap is the recorded evidence.
- **LameNES Emulator** shows its `HELLO, WORLD!` homebrew screen; classified **minimal**.
- **3DO Interactive Sampler CD, The** stayed black at every checkpoint (media title).
- **San Diego Zoo Presents... The Animals!** renders at frame 2,400 and returns to black;
  the expanded capture set classifies it correctly.

The full per-title table, hashes, and screenshot links are in
[RenderCapabilities.md](RenderCapabilities.md) and
[`docs/data/unique-soak.csv`](data/unique-soak.csv); 11 contact sheets are under
`docs/assets/soak/contact-sheets/`.

### 10.21 GameLobby migration and netplay validation (2026-11-29)

The 5DO 1.21.0 client was tested against the deployed **GameLobby** server at
`https://lobby.purelogiccode.com` without client changes. All runs used Road Rash
(Electronic Arts, EU-US; game id `D76725503D3AE78EDDFA76704EF69926`) and
`panafz1.bin`; the content fingerprint was `0x91EFD374103B6133`.

| Peers | Room | Frames | Transport | Reconnects | Result | Frame/audio hash |
|---|---|---|---:|---|---|---|
| Windows x64 host → linuxgpu x64 join | `NJFNY5` | 600 | direct | 0 | `ok=true` | `0x76175DC5` / `0x035F6315` |
| linuxgpu x64 host → Windows x64 join | `DH8WXT` | 600 | direct | 0 | `ok=true` | `0x76175DC5` / `0x035F6315` |
| Windows x64 host → linuxgpu x64 join, forced relay | `F44GRD` | 600 | relay | 0 | `ok=true` | `0x76175DC5` / `0x035F6315` |
| Windows x64 host → Azure linux-arm64 join (cross-NAT) | `FY6K84` | 600 | direct | 0 | `ok=true` | `0x76175DC5` / `0x035F6315` |
| Windows x64 host → Azure linux-arm64 join (cross-NAT) | `5W4C3N` | 600 | relay | 0 | `ok=true` | `0x76175DC5` / `0x035F6315` |
| Windows desktop host ↔ linuxgpu desktop join | `W4QRUH` | running at 5,400 | direct | 0 | stopped after capture | matching 60-frame checkpoints |
| Windows x64 host → linuxgpu x64 join, paused 12 s | `WNHNXL` | 2,999 / 3,000 | direct | 2 / 1 | host `ok=false` | host `0x5E9EE515` / join `0x80289AAA` |

**Desktop UI:** the Windows desktop and the Linux X11 desktop both opened
**Netplay > Host/Join Session** with the online lobby, joined room `W4QRUH`, and rendered
Road Rash at 60 fps with `Netplay: joined room W4QRUH as player 2.` The peers required the
same **High resolution** setting because it is part of the content fingerprint; the
desktop UI itself was otherwise unchanged. The session was stopped after the capture at
frame 5,400, so no final JSON was written.

**Reconnect finding:** pausing the Linux peer for 12 seconds made the host reconnect at
frame 1716→1717 and resume, but the join finished all 3,000 frames while the host stopped
at 2,999 and ended with `Timed out waiting for a joining peer.` The resume path works; the
finish race remained open. A hard all-UDP blackhole on the desktop also produced a
`SocketException (13)` and ended the Linux emulation.

**2026-12-10 follow-up (code, not a new run):** a normal bye no longer terminates a
pending final-frame wait. The finishing peer stays in `LockstepSession.Complete` for two
seconds to answer resend requests, the other peer keeps pumping until it applies that
frame, and only then completes. `NetplaySessionTests` exercises the exact
bye-before-final-input order and fails against the old handler. `UdpNetplayTransport` and
`LobbyNetplayTransport` now treat socket send/poll/receive rejection as packet loss, so a
hard cut reaches the normal step timeout and the desktop reconnect flow instead of
throwing through the emulation thread.

**2026-12-18 production cross-NAT reconnect acceptance (`NET-02`):** GameLobby protocol
v2 was deployed to the production IIS site with protocol bounds 2, and the
`lobby.purelogiccode.com` origin certificate moved to CertifyTheWeb-managed Let's
Encrypt auto-renewal (HTTP-01 through Cloudflare with automatic IIS SNI rebinding;
certificate `C12B0561169D505CD0D202B30C6DDA74DB11E273`, valid to 2027-03-17). A
Windows x64 host and Azure `linuxarm-test` join (Road Rash USA, `panafz1.bin`, content
hash `0x8B456A2A1D30E0BB`) completed 3,000 frames after a 12-second join pause
(SIGSTOP/SIGCONT) and reconnect:

| Room | Path | Frames | Reconnects | Rebase | Final frame hash | Final audio hash |
|---|---|---:|---:|---|---|---|
| `9NJVEE` | direct | 3,000 / 3,000 | 1 / 1 | host state frame 203 | `0x83C07082` | `0x47FB8350` |
| `K4T9L5` | relay | 3,000 / 3,000 | 1 / 1 | host state frame 170 | `0x83C07082` | `0x5CF4C9D0` |
| `VQVLK5` | relay, router-level UDP blackhole | 3,000 / 3,000 | 1 / 1 | host state frame 189 | `0x83C07082` | `0x8E757320` |

Both peers reported `ok=true` and identical frame/audio hashes within each run. The
fresh run caught a join-side reconnect accounting bug: the join accumulated pre-reconnect
executed frames (running ahead by the input delay) and stopped 9 frames early (host 2,999
vs join 3,000 with mismatched hashes) until the join reset progress from the rebased host
state frame (`completedBeforeRun = state.StartFrame - initialStartFrame`). The fix is in
`NetplayCommand` with `NetplayReconnectAccountingTests` (netplay filter 95/95).
`FiveDo.LobbyProbe --lobby https://lobby.purelogiccode.com --emulator xgrid --content
probe-test --relay` completed room `YXH79Y` on `path=Relay` with both processes exiting
0. A full UDP blackhole that also blocks DNS resolution can still fail the CLI reconnect
attempt with a connection error (tracked in `KnownIssues.md`).

**Server:** `/healthz` reported `status: ok` throughout, and the new GameLobby admin
login page was present. No 5DO client source changes were required for the server move.

### 10.22 v1.21.1 release bundles (2026-11-29)

The v1.21.1 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46331272809> built the five bundles and
Linux packages and published **17 assets**. Both manifests were re-downloaded and checked
against every asset: **13/13** entries in `SHA256SUMS.txt` and **8/8** entries in
`SHA256SUMS-linux.txt`, **0 mismatches**. `5do-1.21.1-win-x64.zip` reports **5DO 1.21.1**,
passes `selftest --json` with exit 0, and writes `FRONTEND SMOKE OK 1.21.1` with
`locale=en`, `firstMenuHeader=File`, and `windowState=Normal`. The Linux package job
installed and smoke-tested the `.deb` and `.rpm`; the portable and Flatpak builds
completed. Local bundle copy:
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.21.1-win-x64.zip`.

### 10.23 v1.21.2 release bundles (2026-11-30)

The v1.21.2 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46500454083> built the five bundles
and Linux packages and published **17 assets**. The first attempt was rerun after the
macOS arm64 runner cancelled its bundle job; the rerun passed. Both manifests were
re-downloaded and checked against every asset: **13/13** entries in `SHA256SUMS.txt` and
**8/8** entries in `SHA256SUMS-linux.txt`, **0 mismatches**. `5do-1.21.2-win-x64.zip`
reports **5DO 1.21.2**, passes `selftest --json` with exit 0, and writes
`FRONTEND SMOKE OK 1.21.2` with `locale=en`, `firstMenuHeader=File`, and
`windowState=Normal`. The Linux package job installed and smoke-tested the `.deb` and
`.rpm`; the portable and Flatpak builds completed. AUR checksums for the published Linux
tarballs are recorded in `packaging/linux/aur/PKGBUILD`. Local bundle copy:
`src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.21.2-win-x64.zip`.

### 10.24 v1.21.3 disc-browser release (2026-12-03)

The v1.21.3 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/47036098062> built the five bundles
and Linux packages and published **17 assets**. Master CI
<https://github.com/purelogiccode/5DO/actions/runs/47034167893>, Docs
<https://github.com/purelogiccode/5DO/actions/runs/47034167849>, CodeQL
<https://github.com/purelogiccode/5DO/actions/runs/47034167810>, Platform runtime
validation <https://github.com/purelogiccode/5DO/actions/runs/47034167780>, and Scorecard
<https://github.com/purelogiccode/5DO/actions/runs/47034168041> passed. All 17 assets were
re-downloaded and checked: **13/13** entries in `SHA256SUMS.txt` and **8/8** entries in
`SHA256SUMS-linux.txt`, **0 mismatches**. `5do-1.21.3-win-x64.zip` reports **5DO 1.21.3**,
passes `selftest --json` with 15/15 checks, writes `FRONTEND SMOKE OK 1.21.3` with
`locale=en`, `firstMenuHeader=File`, and `windowState=Normal`, and its 600-frame Wolfenstein
3D run reproduces hash `0x110E7DC5` at PC `0x00059960`. The bundle contains no PDB/XML
files and ships `whatsnew.md` plus `docs/ReleaseNotes-1.21.3.md`. AUR checksums for the
published Linux tarballs are recorded in `packaging/linux/aur/PKGBUILD`. Local bundle
copy: `src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.21.3-win-x64.zip`.

Local validation before tagging:

- Full Debug suite **2,719/2,719**; `dotnet build 5DO.sln -c Debug` 0 warnings/0 errors;
  `dotnet format --verify-no-changes` and `jb inspectcode --severity=WARNING` report
  0 results.
- The disc browser opens Onee-san to Issho! Kise Kae Paradise, 3DO Interactive Sampler
  CD 4, 3DO Magazine 06/09, The Little House, World Cup Golf, Doraemons, and the
  3DO Game Guru/BladeForce hybrids. Extracting Kisekae wrote **1,158 files /
  530,910,406 bytes** with `02_mainMenu/100` stored as `02_mainMenu_100`.
- A random **200-image** corpus sample opened through `DiscBrowser` without a parser or
  browser failure. The only rejection was an audio-only CD
  (`LBA 0 is not a data track sector`), which is not a 3DO data volume.
- Windows x64 desktop `--smoke-test --smoke-output` exited 0 and wrote the marker;
  `--gl-probe` passed on the RTX 4070 host (OpenGL 4.0, `WGL_EXT_swap_control`,
  `ok: true`).

### 10.25 v1.22.0 VRR and paged-library release (2026-12-05)

The v1.22.0 release adds source-paced VRR presentation, a paged game library with a
cache-first first page, display-cadence/input-latency logging, and the #70847, #70885,
and #70891 fixes. No emulation behavior or frame-hash baseline changed.

Local validation before tagging:

- Full Debug and Release suites **2,740/2,740**; `dotnet build 5DO.sln -c Debug` reports
  0 warnings/0 errors; `dotnet format --verify-no-changes` and
  `jb inspectcode --severity=WARNING` report 0 results.
- Release frontend on the real 1,366-image corpus: first page 30 of 1,366 in **6 ms**;
  cold metadata inspection **46.46 s**; warm cache listing **248 ms**; all 653
  deduplicated rows in **76 ms of page work**.
- Release fullscreen WGL VRR: **59.73 Hz**, mean 16.74 ms, p99 21.90 ms, input-to-submit
  2.7/46.9 ms; VRR off: 59.76 Hz, p99 22.89 ms.
- Linux `linuxgpu`: Release frontend `--smoke-test` passed on OpenGL 4.2; a real-CHD
  functional run with 150 linked images completed the first page and `Load more` without
  errors. The host was under an unrelated CI load, so those timings are functional
  evidence only.

The v1.22.0 tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/47485015465> built the five bundles
and Linux packages and published **17 assets**. Master CI
<https://github.com/purelogiccode/5DO/actions/runs/47483827451>, Docs
<https://github.com/purelogiccode/5DO/actions/runs/47483827454>, CodeQL
<https://github.com/purelogiccode/5DO/actions/runs/47483827414>, Platform runtime
validation <https://github.com/purelogiccode/5DO/actions/runs/47483827456>, and Scorecard
<https://github.com/purelogiccode/5DO/actions/runs/47483827398> passed. All 17 assets were
re-downloaded and checked: **13/13** entries in `SHA256SUMS.txt` and **8/8** entries in
`SHA256SUMS-linux.txt`, **0 mismatches**. `5do-1.22.0-win-x64.zip` reports **5DO 1.22.0**,
passes `selftest --json` with 15/15 checks, writes `FRONTEND SMOKE OK 1.22.0` with
`locale=en`, `firstMenuHeader=File`, and `windowState=Normal`, and its 600-frame
Wolfenstein 3D run reproduces hash `0x110E7DC5` at PC `0x00059960`. The bundle contains no
PDB/XML files and ships `whatsnew.md` plus `docs/ReleaseNotes-1.22.0.md`. AUR checksums for
the published Linux tarballs are recorded in `packaging/linux/aur/PKGBUILD`. Local bundle
copy: `src/FiveDo.Frontend.Avalonia/bin/Release/5do-1.22.0-win-x64.zip`.

### 10.26 UX-65 local IPC control (2026-12-12)

**Windows x64:** the full Debug suite passes **3,195/3,195**. A real desktop acceptance run
used a temporary `FIVEDO_DATA_DIR`, `FiveDo.exe "3D Atlas (USA).chd" --bios panafz1.bin
--ipc`, and the built `FiveDo.Cli.exe`:

| Check | Result |
|---|---|
| `5do ipc hello` | Connected to `\\.\pipe\5do-control-e1bffa9e2a5d3acf`; `5DO 1.22.0`, game `3D Atlas` |
| `5do ipc status` | Running, frame 283, 53.3 fps / 59.94 target, slot 0/10 |
| `5do ipc pause` / `resume` | `paused: true`, then `running: true` |
| `5do ipc save --slot 3` / `load` | `states\slot-03.tdos`, saved at frame 612, loaded at frame 611 |
| `5do ipc screenshot` | `1590x697` PNG, 5,854 bytes, path returned |
| `5do ipc cheats` | Two entries listed; `--enable`/`--disable` persisted to the cheat file; missing name returned `target.not_found` |
| `5do ipc patches` | Live 1.23.0 run listed `IPC Demo Patch`; `--disable`/`--enable` persisted and returned the updated entry |
| Wrong token | Typed `unauthorized`; exit code 1 |

**Linux x64 (WSL Ubuntu, x86_64, .NET SDK 11.0.100, source build):** the 16
`IpcControlSocketTests` and 9 `CliIpcTests` pass **25/25** on Unix domain sockets,
including an owner-only socket/permission check. The full suite reports
**3,193/3,195**: `LoggingInfrastructureTests.LoggingSetup_WritesTheRollingFileSink` did
not observe the flushed log file (unchanged logging code), and
`LatencyTests.RunAhead_PresentsTheNextFramesAndAdvancesOneLogicalFramePerDisplay` failed
under load and passed on a filtered rerun. The Linux run found a real portability bug:
`Socket.NoDelay` fails with `EOPNOTSUPP` on `AF_UNIX`, so accepted connections were never
served; the accept path now skips it, and the IPC tests pass. This is a source-build
socket test, not a GPU or release-bundle validation; hardware Linux presentation evidence
remains in §10.3.

### 10.27 v1.23.0 runtime-patch and IPC release (2026-12-12)

**Windows x64:** the merged tree adds runtime game patches, recording settings, private
per-game notes, the local IPC control socket (including patch list/toggle), and CEL
profiling. The full Debug and Release suites pass **3,247/3,247**.
`IpcPatchControllerTests` covers
listing, per-game and global toggles, duplicate-ID precedence, missing games, and unknown
patch IDs.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results |
| `mkdocs build --strict` | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.23.0`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal` |
| CLI `--version` / `selftest --json` | `5DO 1.23.0`; 15/15 checks pass |
| CLI `bios info bios/panafz1.bin` | Panasonic FZ-1, MD5 `f47264dd47fe30f73ab3c010015c155b` |
| CLI `info` on Wolfenstein 3D (USA) | 56,702 sectors, game ID `3dfcdbbff14ffb59e157e27f18d9df7b` |
| 60-frame boot | hash `0x110E7DC5`, PC `0x00005954` |
| 600-frame boot | hash `0x110E7DC5`, PC `0x00059960` |
| Live IPC patch toggle | `5do ipc patches` listed `IPC Demo Patch`; `ipc patch 50f16c2cddd8 --disable/--enable` persisted and returned the updated entry |
| win-x64 bundle | `5DO 1.23.0`; `selftest` 15/15; 600-frame hash `0x110E7DC5` at PC `0x00059960`; `FRONTEND SMOKE OK 1.23.0`; bundled IPC patch toggle passed |
| linux-x64 bundle (WSL) | `5DO 1.23.0`; `selftest` 15/15; `FRONTEND SMOKE OK 1.23.0` under Xvfb |
| linux-arm64 bundle | AArch64 ELF apphosts; no PDB/XML files; release-workflow smoke pending |
| Published checksums | Five bundle entries in `SHA256SUMS.txt` and all eight Linux entries in `SHA256SUMS-linux.txt` verify with 0 mismatches |

The tag workflow <https://github.com/purelogiccode/5DO/actions/runs/49046736995>
published **17 assets**: the five bundles, both Linux packages, both AppImages with
`.zsync`, both Flatpaks, and `SHA256SUMS.txt`/`SHA256SUMS-linux.txt`. The five bundle
entries in `SHA256SUMS.txt` and all eight Linux entries in `SHA256SUMS-linux.txt` verify
with 0 mismatches. The published `5do-1.23.0-win-x64.zip` reports 1.23.0, passes
`selftest` 15/15, writes `FRONTEND SMOKE OK 1.23.0`, and reproduces the 600-frame hash
`0x110E7DC5` at PC `0x00059960`. The published win-arm64 PE apphosts and native libraries
are all ARM64 (`0xAA64`). The AUR `PKGBUILD` checksums were filled from the published
Linux tarballs, and local copies of the five bundles are under
`src/FiveDo.Frontend.Avalonia/bin/Release`.

### 10.28 v1.24.0 automatic-update, inspector, and patch-creator release (2026-12-13)

**Windows x64 and Linux x64:** the release adds verified unsigned automatic updates with
rollback, the read-only hardware inspector, the visual patch creator, safe per-game
settings, reorganized menus, and macOS Vulkan/App Nap plus save-slot/startup hardening.
The full Debug and Release suites pass **3,325/3,325**. The pre-tag CI run caught two
regressions introduced after 1.23.0 and both were fixed before the tag: the visual-patch
commit re-added the explicit `Microsoft.NET.ILLink.Tasks` 11.0.1 pin, which failed every
trimmed, bundle, and NativeAOT restore with NU1009; and the new update tests assumed
Windows asset selection and staging on Linux/macOS. The SDK ILLink reference is restored
and the update tests select or stage a platform explicitly.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug/Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results |
| `mkdocs build --strict` | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.24.0`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal` |
| Published win-x64 bundle | `5DO 1.24.0`; `selftest` 15/15; `FRONTEND SMOKE OK 1.24.0` |
| Published linux-x64 bundle (Linux Mint 22.3, X11, OpenGL 4.2) | `5DO 1.24.0`; `selftest` 15/15; `FRONTEND SMOKE OK 1.24.0` |
| Windows update acceptance | local 1.23.9 build updated to the published 1.24.0 ZIP; portable flag, settings, save, and game file preserved; helper logged `Update applied.`; no staging/backup remained |
| Linux update acceptance | local 1.23.9 build updated to the published 1.24.0 tarball; portable flag, save, and game file preserved; helper logged `update applied`; no staging/backup remained |
| Published checksums | **13/13** entries in `SHA256SUMS.txt` and **8/8** entries in `SHA256SUMS-linux.txt` verify with 0 mismatches |

The tag workflow <https://github.com/purelogiccode/5DO/actions/runs/49188012882>
published **17 assets**: the five bundles, both Linux packages, both AppImages with
`.zsync`, both Flatpaks, and `SHA256SUMS.txt`/`SHA256SUMS-linux.txt`. The AUR `PKGBUILD`
checksums were filled from the published Linux tarballs. Arm64 and macOS bundles follow
the platform gates; this release records the Windows x64 and Linux x64 runs above.

### 10.29 ODE virtual-disc homebrew acceptance (2026-12-15, SYS-31)

**Windows x64:** the real ODE-aware homebrew 3DO ODE Menu (`v2026-11-07`, `boot.iso`
SHA-256 `426AEDA4903D91AA769B1C110199F99CE180285CD2BB44B60A4EBA238BEBA1DF`) ran under
`5do run --bios bios/panafz10.bin --ode-root <root>`. The root contained `boot.iso` and
`Homebrew/` with `biofury.iso`, `Controller Test.iso`, and `jdef.iso` from the local
homebrew collection. A scripted pad sequence dismissed the first-run scan prompt, opened
`/Homebrew/`, selected `Controller Test.iso`, and chose START GAME. The CD transcript
records `0x93` (frame 434), `0xC0` folder change (frame 1400), `0xD1` TOC list, guest
file writes `0xE1`/`0xE4`/`0xE5`/`0xE6` (the menu created `_odemenu.idx` and
`_odemenu.opt` in the root and `_odemenu.idx` in `Homebrew/`), and `0xC3`/`0xC4`/`0xC5`
at frame 2290. 5DO opened `Homebrew/Controller Test.iso` and cold-reset at frame 2291.

| Check | Result |
|---|---|
| ODE-aware homebrew browse | virtual root listed `HOMEBREW`; `/Homebrew/` listed `BIOFURY`, `CONTROLLER TEST`, `JDEF` |
| ODE-aware launch | `0xC4` returned `01 01`; `0xC5` drained and requested `Homebrew/Controller Test.iso` |
| Launched title baseline | post-reset 709 frames matched standalone Controller Test: hash `0x136A580F`, PC `0x000284EC`, gameId `b213fdb26f579f453d02235afd447817`, frame PNG SHA-256 `35CF526445B4E755C64DFC0FE289992D98755D4017FBE7B77B6BC2C7D2BAFECB` |
| Save-state blocking | `FiveDoMachine.SaveState` rejects while `OdeSaveStateBlocked`; assigning `OdeRoot` or loading a state clears the block |
| Sandboxing | `CdromOdeTests` rejects `../` and absolute paths; `--ode-root` lists only `.iso`/`.cue` files and subdirectories |

Two defects found by the real run were fixed: status-only ODE responses now set the
`PollStatus` event until the status drains (required by the real ODE driver), and the CLI
`0xC5` launch path clears DRAM before the cold reset (the desktop path already did).
`CdromOdeTests` is now 12 tests (added
`StatusOnlyResponses_RaisePollStatusUntilTheStatusDrains`); the full Debug suite passes
**3,341/3,341**.

### 10.30 Per-device controller mapping (2026-12-15, UX-71)

**Windows x64 (unit, backend, and settings validation):** `InputProfile.DeviceProfiles`
stores backend-scoped device profiles (`XInput`, `DirectInput`, `Evdev`, `IOKit`) with
optional player assignment and mapping overrides; device profiles live inside the input
profile so named, imported/exported, per-game, and global profiles keep them. The full
Debug suite passes **3,358/3,358**, build, format, and strict docs pass.

| Check | Result |
|---|---|
| Source identities | XInput slot, DirectInput instance GUID + product name, evdev bus/vendor/product/version with uniq/phys/name discriminator, IOKit vendor/product/location + optional serial are covered by `GamepadDeviceIdentityTests` |
| Same-session routing | `GamepadDeviceRoutingTests` and `GamepadDeviceProfileTests` connect two pads with different mappings and assigned players; both map independently |
| Hot-plug preservation | Removing and reordering pads keeps each stable device profile on its assigned player and binding; backend raw-source test covers unplug/replug |
| Fallback and overrides | Devices without a profile use the global player bindings; a `null` device mapping inherits its assigned player's global map; an empty map clears the device; two devices on one player merge with OR |
| Detect and map | `GamepadDeviceMappingWizard` captures newly pressed physical controls edge-by-edge, skips targets, rejects unknown controls, and saves the device profile |
| Persistence/migration | `AppSettingsStoreTests.DeviceProfiles_RoundtripInPerGameInputProfilesAndMigrateSchema15` roundtrips schema 16, preserves device profiles in per-game input profiles, and migrates a schema-15 file with an empty map and intact player bindings |

The Input Bindings **Gamepad** tab exposes the Device selector, Assigned player,
**Detect and map...**, Skip/cancel, and Remove profile actions; UI wiring is covered by
build, localization/tooltip checks, and desktop smoke. Physical two-pad hardware
acceptance remains unrecorded on this host (see `KnownIssues.md`).

### 10.31 v1.25.0 per-device input and audio-recovery release (2026-12-15)

**Windows x64 and Linux x64:** the release adds stable per-device controller mapping
profiles and the Detect and map wizard (schema 16), live OpenAL endpoint hot-plug and
Bluetooth reconnect recovery with default-device fallback and OSD/log notices, curated
AutoBahn Tokio and Eye of Typhoon timing/overscan recommendations, the arbitrary-CEL
fast path, older-Windows Direct3D 11 shader compatibility, and unique same-frame
screenshot names. The full Debug and Release suites pass **3,372/3,372**. Review fixes
before the tag covered screenshot parsing of the new millisecond/label/collision names,
overscan recommendation preservation, automatic PBUS port growth for assigned players,
input-bindings hot-plug refresh and conflict scans, gamepad snapshot synchronization,
and AUD-03 health-error counting, shared default-context identity, thread-context
restore, UTF-8 device names, default-to-default change tracking, publish ordering, and
ordered CLI notice logging. The pre-tag CI run
<https://github.com/purelogiccode/5DO/actions/runs/49706942622> passed every required
job on rerun after GitHub's hosted macOS arm64 runner capacity canceled the first
attempt; docs run <https://github.com/purelogiccode/5DO/actions/runs/49706942574>
deployed the Pages site and wiki.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug/Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results |
| `mkdocs build --strict` | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.25.0`; `locale=en`, `firstMenuHeader=File`, `windowState=Normal` |
| Published win-x64 bundle (`5do-1.25.0-win-x64.zip`, SHA-256 `1f470b8fbdbd12e7099e26eb44cdad7d485554ca0ad25e7dc05d5dcf6d494755`) | `5DO 1.25.0`; `selftest` 15/15; `FRONTEND SMOKE OK 1.25.0` |
| Published linux-x64 bundle (`5do-1.25.0-linux-x64.tar.gz`, SHA-256 `bb66b4a0d43c5a711acc49a49677369f2d98b6eaf00f9826b3f20f4bf308c5fe`) | WSL Ubuntu 24.04: `5DO 1.25.0`; `selftest` 15/15; `FRONTEND SMOKE OK 1.25.0` under Xvfb |
| Published checksums | **13/13** entries in `SHA256SUMS.txt` and **8/8** entries in `SHA256SUMS-linux.txt` verify with 0 mismatches |

The tag workflow <https://github.com/purelogiccode/5DO/actions/runs/49711504018>
published **17 assets**: the five bundles, both Linux packages, both AppImages with
`.zsync`, both Flatpaks, and `SHA256SUMS.txt`/`SHA256SUMS-linux.txt`. The AUR `PKGBUILD`
checksums were filled from the published Linux x64 (`bb66b4a0...`) and arm64
(`8efecdff...`) tarballs (`pkgver=1.25.0`). Arm64 and macOS bundles follow the platform
gates (bundle verification and platform smoke in the tag workflow); this release
records the Windows x64 and Linux x64 runs above.

### 10.32 Per-game overscan, right-click settings, and Windows setup installers (2026-12-16)

The post-1.25.0 master changes keep emulation timing and frame hashes unchanged while
improving presentation configuration and Windows packaging:

- **Eye of Typhoon crop:** The curated recommendation for game IDs `F172CAB6`,
  `52B81082`, and `11E49BBD` is now overscan `Left=4, Top=0, Right=4, Bottom=4` native
  pixels, covering the right-edge strip as well as the left and bottom edges (the
  right-edge crop was widened to 9 in v1.27.0; see §10.35).
- **Per-game settings:** `GameSettingsOverride.Overscan` adds L/T/R/B overscan fields to
  the per-game settings window and `settings game set|clear --overscan` to the CLI.
  Precedence is per-game override > stored profile > curated recommendation > global;
  an explicit `0,0,0,0` disables the crop. Per-game renderer output selection also
  drives the desktop renderer and output-resolution paths. Right-click menus on library
  cards (grid, list, and coverless list) and Continue-shelf buttons open **Per-Game Settings...** or **Game
  Details...**, and Game Details has a direct **Per-Game Settings...** button.
- **Windows setup installers:** `packaging/windows/build-installer.ps1` validates bundle
  PE machine types and `PACKAGE.txt` rid/version before compiling with Inno Setup 6.7.1;
  `build-bundle.yml` builds unsigned x64 and arm64 setup executables and smoke-tests the
  x64 silent per-user installation, CLI/frontend smoke, HKCU associations, and clean
  uninstall. `release.yml` includes `5do-*-setup.exe` in `SHA256SUMS.txt` and release
  assets. Local x64/arm64 1.25.0 setup builds: x64 SHA-256
  `13400c68b98527015eb094146ac2e4fe1f9d9153b48df596456627ecb4ef73bd`, arm64 SHA-256
  `742201648165d699622a25078b92a6b48dd669e45c398ab632c8b5f8cdda2647`. The v1.25.1 release
  is the first release to publish both setup executables and includes the association
  restore and updater-marker fixes described in section 10.33.
- **Validation:** full Debug and Release suites **3,374/3,374**; Debug/Release build 0
  warnings/0 errors; `dotnet format --verify-no-changes` clean; `jb inspectcode
  --severity=WARNING` 0 results; `mkdocs build --strict` success; compatibility-site data
  check up to date; local CLI `--overscan` set/show round-trip verified.

### 10.33 v1.25.1 deep-review bug-fix and Windows setup-installer release (2026-12-16)

**Windows x64 and Linux x64:** v1.25.1 is the deep-review maintenance release on top of
v1.25.0. It fixes data-safety, emulation, audio, frontend lifecycle, input, netplay, IPC,
RetroAchievements, CLI, and packaging defects (details in
[ReleaseNotes-1.25.1.md](ReleaseNotes-1.25.1.md)); publishes the unsigned Windows
x64/arm64 setup installers; restores pre-existing disc/playlist associations on uninstall
only when 5DO still owns them; and marks Inno-installed directories with `.5do-install`
so the in-app updater falls back to the next setup executable instead of applying a
portable ZIP overlay. No save-state format changed; the emulation fixes target edge-case
bounds, overflow, and lifecycle defects.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug/Release` | 0 warnings, 0 errors |
| Full Debug and Release suites | **3,396/3,396** each |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results |
| `mkdocs build --strict` and compatibility-site data check | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.25.1`; marker written only with `--smoke-output` |
| Local Windows Inno Setup 6.7.1 build | x64 and arm64 setup executables build from validated bundles; x64 install/CLI/frontend smoke, seeded `.iso`/`.m3u`/`.chd` association restoration, and clean uninstall pass |
| Published win-x64 bundle (`5do-1.25.1-win-x64.zip`, SHA-256 `b7ed192127191a9b75fd67dc5538255899952ec19ee599af6500e28bd0393d1e`) | `5DO 1.25.1`; `selftest` 15/15; `FRONTEND SMOKE OK 1.25.1`; no PDB/XML; release notes present |
| Published win-arm64 bundle (`5do-1.25.1-win-arm64.zip`, SHA-256 `4968d08b8b2cf36ccb6e0a71fc51ce8cf72604e650791d00dcbeefedb0826101`) | apphosts and bundled native DLLs are ARM64 PE (`0xAA64`); no PDB/XML; release notes present |
| Published linux-x64 bundle (`5do-1.25.1-linux-x64.tar.gz`, SHA-256 `ab7ed1d3c5cd32919e035811e0e4c692f6860a5bb27258c2c5c3c41a12621cd0`) | WSL Ubuntu 22.04 + Xvfb: `5DO 1.25.1`; `selftest` 15/15; `FRONTEND SMOKE OK 1.25.1` |
| Published Windows setup installers | x64 `bf6ec30f658e2ab1a5800ace030a93e387e24786cfebae0339b0be0c4fd59c02`; arm64 `3ef95fa7b765b88c97620effc462ca109550ef7814535a86a99ea6cf0b0b4a4f`; x64 silent install/uninstall verified with `.5do-install` marker created then removed |
| Published checksums | **17/17** entries in `SHA256SUMS.txt` and **8/8** in `SHA256SUMS-linux.txt` verify with 0 mismatches |

The tag workflow <https://github.com/purelogiccode/5DO/actions/runs/49742989653>
published **19 assets**: the five bundles, both unsigned Windows setup executables, both
`.deb`/`.rpm`, both AppImages plus their `.zsync` files, both Flatpaks, and both checksum
manifests. The pre-tag CI run
<https://github.com/purelogiccode/5DO/actions/runs/49740508797>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/49740508621>, and platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/49740508599> passed. The AUR `PKGBUILD`
checksums were filled from the published Linux x64 (`ab7ed1d3...`) and arm64
(`6bab9fad...`) tarballs (`pkgver=1.25.1`). The arm64 and macOS bundles passed bundle
architecture verification in the release workflow, and the pre-tag platform-runtime run
<https://github.com/purelogiccode/5DO/actions/runs/49740508599> passed native CLI/frontend
smoke on Windows arm64, Linux arm64, and macOS arm64 for the same commit; this release
records the published Windows x64 and Linux x64 runs above.

### 10.34 v1.26.0 four-player encrypted netplay, GDB stub, GPU recording, and TAS quality (2026-12-18)

**Windows x64 and Linux x64:** v1.26.0 adds 2-4 player lockstep with read-only spectator
slots, host-relayed inputs/hashes, per-player delays, lobby protocol v2 rendezvous/relay
control with signed/replay-protected UDP and challenge-response TCP relay auth, and
end-to-end P-256 ECDH + AES-256-GCM transport (TLS room secret in lobby sessions or
`--netkey` direct-IP pre-shared authentication; explicit `--plaintext-lan` opt-out). It
adds the opt-in loopback ARM60 GDB stub (`run --gdb`, Settings schema 17), the Windows
Direct3D 11 GPU zero-copy hardware H.264 MP4 backend with FFmpeg fallback and per-frame
statistics (`--record-backend gpu`, schema 18), and the TAS movie editing/verification/
desktop-playback quality pass. The reconnect-accounting fix rebases join progress onto the
host state frame; chat re-sequencing, spectator malformed-traffic isolation, lobby punch
mapping checks, control-handshake timeouts, GPU encoder resource handling, and GDB
host-operation deadlock avoidance are covered by regression tests. No save-state format
changed; the 414-title unique baseline, 50/50 differential panel, and 375/378
beyond-title result carry forward.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug/Release` | 0 warnings, 0 errors |
| Full Debug and Release suites | **3,460/3,460** each |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results |
| `mkdocs build --strict` and compatibility-site data check | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.26.0`; marker written only with `--smoke-output` |
| CI run | <https://github.com/purelogiccode/5DO/actions/runs/50235084036> passed on `84cdca51` |
| Docs run | <https://github.com/purelogiccode/5DO/actions/runs/50233980686> passed on `b4a7518a` (docs content unchanged by the lockfile follow-up) |
| Platform runtime run | <https://github.com/purelogiccode/5DO/actions/runs/50235083756> passed on `84cdca51` |
| Release run | <https://github.com/purelogiccode/5DO/actions/runs/50236894665> published **19 assets** |
| Published checksums | **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries verify from a clean download (0 mismatches) |
| Published bundles | `5do-1.26.0-win-x64.zip` and `5do-1.26.0-linux-x64.tar.gz` report `5DO 1.26.0`, pass `selftest` 15/15, and write `FRONTEND SMOKE OK 1.26.0` (Windows x64; WSL Ubuntu 22.04 + Xvfb) |

The `5do-1.26.0-win-x64.zip` SHA-256 is
`8bbc57c1720c9f168522e37115a18b0c2a888d0e72ed2c61d37db2f70153bfa7` and the
Linux bundles are `3db3ce3d...` (`linux-x64`) / `2a6f52af...` (`linux-arm64`). The
release workflow's architecture and documentation checks covered win-x64, win-arm64,
linux-x64, linux-arm64, and osx-arm64; Linux package builds and smoke tests covered both
architectures. The AUR `PKGBUILD` carries `pkgver=1.26.0` with the published Linux
tarball checksums.

### 10.35 v1.27.0 per-game configuration, save states, and audio sync (2026-12-20)

**Pre-tag validation:** v1.27.0 moves per-game settings to
`<data-directory>/game-configs/<GAMEID>.json` with loose `game-configs/*.json` release
seeds, seed-revision/hash updates that preserve user edits, and migration from older
`settings.json` per-game maps, input profiles, and disc-patch profiles. Save slots and
autosaves now live under `<save directory>/<GAMEID>/` with legacy migration. Per-game
emulation overrides are expanded, audio playback sync spans -512..512 ms, and the
Street Fighter II Turbo/X family gets a `16,8,16,8` overscan crop matched by captures of
all five releases. A post-v1.26.0 deep review hardened per-game config persistence
(external edits and unknown fields preserved, portable seeding, newer-schema backups,
duplicate handling), synchronized legacy override setters with the per-game JSON model,
made profile export/import self-contained, and made the Compatibility panel honor the
loaded `recommended` section and explicit overrides. A follow-up frame-capture pass
widened The Eye of Typhoon's right-edge crop from 4 to 9 native pixels after the
snow-stage snow-fight capture at frame 3210 showed stale content through native column
311; the bottom crop was subsequently adjusted to 6 (seed revision 3), and unmarked
pre-release seed copies matching earlier `4,0,4,4`/`4,0,9,4` or current recommendations
migrate automatically. The five Street Fighter II seeds also ship a 250 ms per-game
audio playback sync override (seed revision 2). Seed revision increases now merge newly
seeded override fields into existing user configs once, filling only unset fields while
preserving user-set overrides and all other sections. The v1.27.0 tag is created and the release workflow publishes the release assets.

| Check | Result |
|---|---|
| `dotnet build 5DO.sln -c Debug/Release` | 0 warnings, 0 errors |
| Full Debug and Release suites | **3,755/3,755** each |
| `dotnet format --verify-no-changes` | clean |
| `jb inspectcode --severity=WARNING` | 0 results (JetBrains Inspect Code 2026.3.2) |
| `mkdocs build --strict` and compatibility-site data check | success |
| Desktop `--smoke-test` | `FRONTEND SMOKE OK 1.27.0` (source tree with default and persisted `CoverlessList` settings, and extracted win-x64 bundle) |
| CI and repository workflows | green on `bf78635b`: CI run <https://github.com/purelogiccode/5DO/actions/runs/50657689333>, Docs <https://github.com/purelogiccode/5DO/actions/runs/50657689175>, CodeQL <https://github.com/purelogiccode/5DO/actions/runs/50657689172>, Scorecard <https://github.com/purelogiccode/5DO/actions/runs/50657689121>, Platform runtime validation <https://github.com/purelogiccode/5DO/actions/runs/50657689161> |
| Local bundle archives | five RID archives (win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64) rebuilt from `bf78635b`; `PACKAGE.txt` 1.27.0/`bf78635b`, required docs/licenses, no stray PDB/XML, PE/ELF/Mach-O architectures, win-arm64 app-local runtime, and macOS MoltenVK/Vulkan loader verified; all ten loose `game-configs/*.json` hashes match in every archive; `SHA256SUMS.txt` verified |
| Extracted win-x64 bundle | CLI reports `5DO 1.27.0`, passes `selftest` 15/15 and `FRONTEND SMOKE OK 1.27.0`, and passed fresh-data seeding (10 files) with the SF2 250 ms audio-sync override, external-edit/unknown-field preservation, seed-revision updates with one-time seed override merge, the Eye of Typhoon legacy unmarked seed migration to `4,0,9,6`, final-binary CLI validation, and legacy `settings.json` migration; `settings game path --json` resolves the existing/migrated config |
| Native release assets | `v1.27.0` tag release workflow: macOS DMG, Windows setup installers, Linux packages, `.zsync`, checksum manifests, and published-asset verification |

The five rebuilt bundle SHA-256 hashes are `7414488bf36618c4950168e84a41a63a814c1eb6091c8f51048b41742983a4ca`
(win-x64), `a7372fa482cc827e2c7d126bad9a5ec38c0533c4e22455da8487d4eb5f6d0631` (win-arm64),
`5f460ad721b918c56a30731efac5ad639eab8aa05b0ae35f0dfdd8ddb8e6696d` (linux-x64),
`a6c50d6f2d23f7b5a6c58249e36e4002041973471a9589b04912c5d1316f0023` (linux-arm64), and
`f5745dd2abfe7ee7d7ff716b488c17b1c4839a91e800fac4a209a8d53b1dbcf8` (osx-arm64).

### 10.36 Windows native OpenGL child surface and flip-model presentation (2026-12-22, issue #33)

**Host:** Windows 11 Pro (build 26300), Ryzen 9 7900, NVIDIA RTX 4070 (driver 621.47,
OpenGL 3.3 core context from `WGL_ARB_create_context`, 165 Hz display), 2026-12-22.

The issue #33 reproduction had two WGL consumers inside one Avalonia window: the
library UI and the emulated picture shared Avalonia's single WGL swapchain, so an
injected `opengl32.dll` (ReShade-style) post-processed the library, and fullscreen
present was GDI-composed. The Windows OpenGL presenter now owns a native click-through
child HWND and WGL context. When `WGL_NV_DX_interop` is available (verified
`WGL_NV_DX_interop2` on the RTX 4070), the frame is copied into a shared Direct3D 11
texture and presented through `DXGI_SWAP_EFFECT_FLIP_DISCARD` (`vsync` uses sync
interval 1; VRR/`Vsync=false` uses interval 0 with `AllowTearing`). The WGL
`SwapBuffers` child-window and off-screen injector-hook paths remain as fallbacks; a
local `opengl32.dll` proxy keeps its WGL swap hook, and the UI prefers Avalonia ANGLE
in that case.

| Check | Result |
|---|---|
| `--gl-probe` 320x240 Accurate, default Windows path | `ok=true`, `DXGI flip-model`, 0 different pixels, CPU/GPU hash `0xF84185C5` (`4165043653`), no vertical flip in the GL capture, present mean 0.45-0.51 ms, 0 renderer bytes/frame |
| `--gl-probe` 320x240 Accurate, `FIVEDO_GL_PRESENT=wgl` | `ok=true`, `WGL_EXT_swap_control`, child-window `SwapBuffers`, 0 different pixels, hash `0xF84185C5`, present mean 0.26-0.29 ms, 0 renderer bytes/frame |
| `--gl-probe` 320x240 Accurate, local `opengl32.dll` proxy present | `ok=true`, `DXGI flip-model + WGL swap hook`, 0 different pixels, 0 renderer bytes/frame |
| `--gl-probe` 320x240 Accurate, `--gl-backend angle` | `ok=true`, OpenGL ES 3.0, `EGL_KHR_swap_interval`, 0 different pixels, hash `0xF84185C5`, present mean 0.19-0.22 ms, 0 renderer bytes/frame |
| `--gl-probe` 3840x2160 sharp-bilinear, offscreen | `ok=true`, present mean 0.087-0.126 ms / p99 0.128-0.322 ms, GPU mean 0.142-0.145 ms / p99 0.147 ms, 0 renderer bytes/frame |
| `--gl-probe` 640x480 sharp-bilinear, on-screen flip-model | `ok=true`, present mean 0.42-0.87 ms (includes the WGL/WGL-DXGI/d3d11 copy and Present), p99 0.55 ms, 0 renderer bytes/frame |
| Theme Park (US ISO, `panafz1.bin`), fullscreen desktop runs, clean host | Child surface starts (`DXGI flip-model`, `WGL_DX_interop True`), game renders upright in an OS-level fullscreen capture (`theme PARK` logo readable), live window resize, `--fullscreen`, and `--library` runs complete without presenter failure; display cadence 59.91-59.95 Hz across consecutive 300-present windows, p50 16.56-16.73 ms, p95 17.40-19.34 ms, p99 18.04-21.44 ms; no long frame at the 10 s DirectInput re-enumeration |
| PresentMon 2.6.1, Theme Park `--fullscreen`, vsync (12 s) | 713/716 presents `Hardware Composed: Independent Flip`, 3 startup `Composed: Flip`; `SyncInterval=1`, `PresentFlags=0`, `AllowsTearing=0`; `MsBetweenPresents` mean 16.68 ms, std 1.84, p99 20.16; `MsBetweenDisplayChange` p50 18.19 ms (18.2/12.1 ms snapping); `MsUntilDisplayed` p50 4.77 ms |
| PresentMon 2.6.1, Theme Park `--fullscreen`, VRR (12 s) | 717/717 presents `Hardware: Independent Flip`, `SyncInterval=0`, `PresentFlags=512`, `AllowsTearing=1`; `MsBetweenPresents` mean 16.69 ms, std 1.23, p99 19.39; `MsBetweenDisplayChange` mean 16.69 ms, p50 16.64, p95 19.18, p99 20.58 (smooth, no 18.2/12.1 ms snapping); `MsUntilDisplayed` p50 3.59 ms |
| `--library` with `DiscPath` configured | library opens with no `Disc opened`/`Emulation started` lines; an explicit disc argument still starts |

The native OpenGL surface retries an intermittent NVidia `wglMakeCurrent` failure once
before rebuilding the context, and a geometry/visibility update that fails triggers the
existing OpenGL recovery path (watchdog/CPU fallback). The child surface is outside
Avalonia's compositor, so overlays drawn over the video rectangle are obscured (same
limitation as the native Direct3D 11 and Vulkan child surfaces). The `--gl-probe`
off-screen path intentionally skips presentation so its present statistic measures the
renderer pass.

The Theme Park pacing pass also removed two host-side stalls without touching emulation:
`CoreRunner` submits the completed frame before rewind-history capture and
`FrameCompleted` callbacks, and the Windows DirectInput source performs its 10 s hot-plug
re-enumeration on a background worker. Per-frame diagnostics before the input change
measured a 44.4 ms `PbusSource.GetPbusData` call on the 10 s boundary (the synchronous
`IDirectInput8::EnumDevices` call); after the change, clean fullscreen runs show no
corresponding frame spike. Debug/Release builds complete with 0 warnings, the full suite
passes 3,777/3,777 in both configurations, `dotnet format --verify-no-changes` is clean,
and `jb inspectcode --severity=WARNING` reports 0 findings.

The first DXGI bridge revision used `CopyResource` from the interop texture into the
flip-model back buffer. Because the WGL default framebuffer is bottom-up while the DXGI
back buffer is top-down, that displayed the picture upside down even though the GL
readback parity probe reported `verticalFlip: false` (the probe read the GL framebuffer,
not the DXGI back buffer). `PresentFlipSwapchain` now runs a point-sampled full-screen
D3D11 blit with flipped V into the back buffer before `Present`; an OS-level fullscreen
screen capture of Theme Park after the change shows the intro upright, presentation stays
on the DXGI flip-model path, and the 320x240 GL parity capture remains pixel-identical
(`0xF84185C5`). The PresentMon 2.6.1 rows above were recorded on the same flip-model
swapchain and `Present` parameters before the blit change; the blit only replaces the
back-buffer copy, and post-change cadence logs match the same ~59.9 Hz / p99 18-20 ms
pacing. Window resize regenerates the interop texture, shader resource view, and back
buffer render target view without a presenter failure.

### 10.37 v1.28.0 release validation (2026-12-22)

**Pre-tag validation:** v1.28.0 ships the Windows native OpenGL child surface and DXGI
flip-model presentation (issue #33), `--library`, frame-submission and DirectInput
pacing fixes, dependency updates, and the post-v1.27.0 deep-review fixes. No save-state
format or recorded compatibility baseline changed; the 414-title unique baseline, 50/50
differential panel, and 375/378 beyond-title result carry forward.

| Check | Result |
|---|---|
| Debug/Release build | 0 warnings, 0 errors |
| Unit/integration suites | **3,788/3,788** in Debug and **3,788/3,788** in Release |
| Formatting | `dotnet format 5DO.sln --verify-no-changes` clean |
| Inspect Code | `jb inspectcode 5DO.sln --severity=WARNING` 0 findings |
| Docs | `mkdocs build --strict` and `python tools/generate-compat-site.py --check` success |
| Windows `--gl-probe` | default DXGI flip-model, `FIVEDO_GL_PRESENT=wgl`, local `opengl32.dll` proxy, and `--gl-backend angle` paths all `ok=true`, zero different pixels against the CPU oracle |
| Desktop smoke | `FRONTEND SMOKE OK 1.28.0` |
| CI/docs/CodeQL/Scorecard | CI run [`51083743737`](https://github.com/purelogiccode/5DO/actions/runs/51083743737), Docs [`51083743248`](https://github.com/purelogiccode/5DO/actions/runs/51083743248), CodeQL [`51083743109`](https://github.com/purelogiccode/5DO/actions/runs/51083743109), and Scorecard [`51083743220`](https://github.com/purelogiccode/5DO/actions/runs/51083743220) passed on `a3be3ce5` |
| Platform runtime | [`51083743512`](https://github.com/purelogiccode/5DO/actions/runs/51083743512) passed on `a3be3ce5` (Linux arm64, Windows arm64, macOS arm64) |
| Release assets | [`v1.28.0`](https://github.com/purelogiccode/5DO/releases/tag/v1.28.0) release workflow [`51091341962`](https://github.com/purelogiccode/5DO/actions/runs/51091341962) published 19 assets (five bundles, macOS DMG, both Windows setup installers, Linux `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak, both checksum manifests); **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64 bundle reports `5DO 1.28.0`, passes `selftest` (`ok=true`) and `FRONTEND SMOKE OK 1.28.0`, and contains 0 PDB/XML files; AUR `PKGBUILD` updated to 1.28.0 checksums (`288485f5...` x64, `a8362ea4...` arm64) |

### 10.38 v1.28.1 release validation (2026-12-22)

**Pre-tag validation:** v1.28.1 is a maintenance release on top of v1.28.0. It changes
Escape to a three-step shortcut, fixes save/load while the core thread is stopping
(#71232) and corrupt-disc errors during netplay joins (#71195), and confirms the OpenAL
shutdown warning (#71231) is routed through `WithoutBugReport()`. No save-state format or
recorded compatibility baseline changed; the 414-title unique baseline, 50/50
differential panel, and 375/378 beyond-title result carry forward.

| Check | Result |
|---|---|
| Debug/Release build | 0 warnings, 0 errors |
| Unit/integration suites | **3,792/3,792** in Debug and **3,792/3,792** in Release |
| Formatting | `dotnet format 5DO.sln --verify-no-changes` clean |
| Inspect Code | `jb inspectcode 5DO.sln --severity=WARNING` 0 findings |
| Docs | `mkdocs build --strict` and `python tools/generate-compat-site.py --check` success |
| Desktop smoke | `FRONTEND SMOKE OK 1.28.1` |
| CI/docs/CodeQL/Scorecard | CI run [`51139525478`](https://github.com/purelogiccode/5DO/actions/runs/51139525478), Docs [`51139525509`](https://github.com/purelogiccode/5DO/actions/runs/51139525509), CodeQL [`51139525349`](https://github.com/purelogiccode/5DO/actions/runs/51139525349), and Scorecard [`51139525179`](https://github.com/purelogiccode/5DO/actions/runs/51139525179) passed on `740da42b` |
| Platform runtime | [`51139525213`](https://github.com/purelogiccode/5DO/actions/runs/51139525213) passed on `740da42b` (Linux arm64, Windows arm64, macOS arm64) |
| Release assets | [`v1.28.1`](https://github.com/purelogiccode/5DO/releases/tag/v1.28.1) release workflow [`51139531773`](https://github.com/purelogiccode/5DO/actions/runs/51139531773) published 19 assets (five bundles, macOS DMG, both Windows setup installers, Linux `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak, both checksum manifests); **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64 bundle reports `5DO 1.28.1`, passes `selftest` (`ok=true`) and `FRONTEND SMOKE OK 1.28.1`, and contains 0 PDB/XML files |

The published 1.28.1 Linux tarball SHA-256 values are
`2fae95c2cc87b888770f1487525ed1fcf5b4b5eeaf1714e489b5b413fa4878fc` (linux-x64) and
`5da5182261e4ee4b57159ff30ab47735f3d5964db979ee56d8e8494bbfec12ff` (linux-arm64).

### 10.39 v1.28.2 release validation (2026-12-22)

**Pre-tag validation:** v1.28.2 fixes ReShade overlay mouse input on the default Windows
DXGI flip-model OpenGL path (#34). The local `opengl32.dll` proxy's WGL drawable is now
a visible child of the Avalonia top-level at the game-surface bounds immediately behind
the DXGI present window, so ReShade resolves its render HWND with `EnumChildWindows` and
maps cursor coordinates with `ScreenToClient`; the custom window procedure also uses
`DefWindowProcW`. No save-state format or recorded compatibility baseline changed; the
414-title unique baseline, 50/50 differential panel, and 375/378 beyond-title result
carry forward.

| Check | Result |
|---|---|
| Debug/Release build | 0 warnings, 0 errors |
| Unit/integration suites | **3,792/3,792** in Debug and **3,792/3,792** in Release |
| Formatting | `dotnet format 5DO.sln --verify-no-changes` clean |
| Inspect Code | `jb inspectcode 5DO.sln --severity=WARNING` 0 findings |
| Docs | `mkdocs build --strict` and `python tools/generate-compat-site.py --check` success |
| Windows ReShade proxy probe | `--gl-probe` with ReShade 6.9.0 as local `opengl32.dll`: `ok=true`, `DXGI flip-model + WGL swap hook`, 0 renderer bytes/frame; the WGL drawable is a visible child of the Avalonia top-level at the same bounds as the present child and behind it in Z-order |
| Desktop smoke | `FRONTEND SMOKE OK 1.28.2` |
| CI/docs/CodeQL/Scorecard | Docs [`51157729628`](https://github.com/purelogiccode/5DO/actions/runs/51157729628), CodeQL [`51157729999`](https://github.com/purelogiccode/5DO/actions/runs/51157729999), and Scorecard [`51157729436`](https://github.com/purelogiccode/5DO/actions/runs/51157729436) passed on `527f8e42`; CI [`51157731256`](https://github.com/purelogiccode/5DO/actions/runs/51157731256) has all non-macOS jobs passed with the macOS `Build and test` job queued on GitHub-hosted runner capacity at publication |
| Platform runtime | [`51157729208`](https://github.com/purelogiccode/5DO/actions/runs/51157729208) passed on `527f8e42` (Linux arm64, Windows arm64, macOS arm64) |
| Release assets | [`v1.28.2`](https://github.com/purelogiccode/5DO/releases/tag/v1.28.2) release workflow [`51157736171`](https://github.com/purelogiccode/5DO/actions/runs/51157736171) published 19 assets (five bundles, macOS DMG, both Windows setup installers, Linux `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak, both checksum manifests); **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64 bundle reports `5DO 1.28.2`, passes `selftest` (`ok=true`) and `FRONTEND SMOKE OK 1.28.2`, and contains 0 PDB/XML files; AUR `PKGBUILD` updated to 1.28.2 checksums (`7d82589b...` x64, `7e3f527b...` arm64) |

### 10.40 v1.28.3 release validation (2026-12-27)

**Pre-tag validation:** v1.28.3 is a crash-report and dependency maintenance release on
top of v1.28.2. It fixes the Windows desktop DirectInput enumeration-worker shutdown
`ThreadStateException` (#71391) and the CLI `--hardware-dump` `ObjectDisposedException`
when trace writers were already closed (#71386), hardens the secure-token process drain
for slow runners, and updates CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and
Roslynator.Analyzers 5.1.1. No save-state format or recorded compatibility baseline
changed; the 414-title unique baseline, 50/50 differential panel, and 375/378
beyond-title result carry forward.

| Check | Result |
|---|---|
| Debug/Release build | 0 warnings, 0 errors |
| Unit/integration suites | **3,797/3,797** in Debug and **3,797/3,797** in Release |
| Formatting | `dotnet format 5DO.sln --verify-no-changes` clean |
| Inspect Code | `jb inspectcode 5DO.sln --severity=WARNING` 0 findings |
| Docs | `mkdocs build --strict` and `python tools/generate-compat-site.py --check` success |
| Desktop smoke | `FRONTEND SMOKE OK 1.28.3` |
| CI/docs/CodeQL/Scorecard | CI [`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491), Docs [`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489), CodeQL [`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361), and Scorecard [`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358) passed on `d6c6a616` |
| Platform runtime | [`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377) passed on `d6c6a616` (Linux arm64, Windows arm64, macOS arm64) |
| Release assets | [`v1.28.3`](https://github.com/purelogiccode/5DO/releases/tag/v1.28.3) release workflow [`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428) (attempt 2 after a macOS runner queue cancellation) published 19 assets (five bundles, macOS DMG, both Windows setup installers, Linux `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak, both checksum manifests); **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64 bundle reports `5DO 1.28.3`, passes `selftest` (`ok=true`) and `FRONTEND SMOKE OK 1.28.3`, and contains 0 PDB/XML files; AUR `PKGBUILD` updated to 1.28.3 checksums (`2aaec119...` x64, `21b10dc2...` arm64) |

The published 1.28.3 Linux tarball SHA-256 values are
`2aaec11940f04f560c9480959e2980a9b07d86465b2b71fff8d75ebcb3d4526e` (linux-x64) and
`21b10dc2788607c22f592fb14a494614e17de47d2ec1b9c8130e25dbf5ac4dac` (linux-arm64).

### 10.41 3DO M2 sibling core (merged into `master`, 2027-01-01)

The pure C# `FiveDo.M2` sibling core is merged into `master` (branch
`research/3do-m2-core` merged and deleted; integration/CI commit `c7bb66fb`; 246 M2
tests, 4,090 solution tests, machine state version 30 at merge; current `master` has 276
M2 tests, 4,248 solution tests, and state version 31) and is validated with local
user-supplied MAME sets/CHDs, home BIOS, and prototype media; no copyrighted media is
committed and media-gated tests skip cleanly when absent. Desktop integration is
shipped on `master`: **File > Boot 3DO M2 Set...** loads a ROM ZIP
and optional disc through the host M2 loader/session runner and runs inside the unified
`MainWindow` emulation view with raw-frame presentation, remappable keyboard/mouse
light-gun/first-controller gamepad input (`M2InputConfig` profiles with home pod
configuration and DIP override), audio, 10-slot Save/Load State, screenshots, Escape
pause/stop, automatic NVRAM persistence, and **Emulation > 3DO M2 Manager...** for
save-slot and NVRAM management.
The CLI exposes `m2 info|verify|run|smoke|slots|nvram|autosave|diagnostics|state inspect`
with state/frame/audio/NVRAM outputs, M2 input scripts, rolling autosave states, and
diagnostics reports. The library scanner recognizes paired M2 ROM ZIP + set disc folders
(parent ZIP fallback for clones, known home prototypes with `3do_m2.zip`), shows a
**3DO M2** badge, and launches them from the library. **Emulation > 3DO M2 Input...**
edits, saves, imports/exports, and presets `M2InputConfig` profiles (keyboard/gamepad
bindings, home pad/pod configuration, optional DIP override), and **Emulation > 3DO M2
Manager...** manages save slots and persisted NVRAM including reset-to-default. M2
diagnostics reports (`m2 diagnostics`), diagnostics-bundle `m2.json`/`m2-state.bin`
evidence (including the desktop support bundle), and M2 input scripting (`--input-script`)
plus rolling autosave CLI states are shipped. Every release bundle embeds the M2 core,
ships `docs/M2-Notices.md` (MAME BSD-3-Clause attribution/license and
MiSTer/Portfolio behavioral-reference boundary), and requires the six media-free M2
`selftest` checks in its bundle smoke gate; local 2027-01-01 win-x64 and linux-x64
bundle smoke passed. CI run
[`53161696145`](https://github.com/purelogiccode/5DO/actions/runs/53161696145) passed on
`c7bb66fb` with all five bundle builds (including `docs/M2-Notices.md` validation and
the M2 selftest checks in the Windows/Linux bundle gates), Linux packages, NativeAOT,
and platform runtime validation. Tagged release publication and final five-bundle
release evidence remain open (`M2-D` in [ImplementationPlan.md](ImplementationPlan.md)
§2.9). MAME 0.289 is the behavioral oracle; MiSTer GPL-3 and Portfolio OS material are
behavioral references only.

| Konami M2 set | Validated on the C# core | Remaining |
|---|---|---|
| `polystar` - Tobe! Polystars | Boot/attract through 15 s pixel-identical to MAME; coin/start/stage 1 gameplay; save/resume and audio checkpoints; 2027-01-02 M2-B A 2.25x / B 1.94x | Deeper gameplay/NVRAM persistence |
| `totlvice` - Total Vice (EBA) | Attract, level select, STORE ROBBERY gameplay and YMZ/DSPP/CD-DA audio through 40 s with MAME parity; regional AAB/JAD/UAC/AAC/EAC shared stop points and save/resume; 2027-01-02 M2-B A 2.18x / B 1.95x | Regional dumps/protection and long-run gameplay/audio transitions; deeper NVRAM |
| `btltryst` — Battle Tryst | Attract/gameplay; MPEG-1 FMV from ~15.2 s (~30 pictures/s, zero decode errors) and FMV checkpoints; character select/VS/Stage 1 gameplay; service-menu BOOKKEEPING clock; 15–18 s opening audio; 2027-01-02 M2-B A 1.98x / B 1.32x | Remaining service pages, longer audio, deeper gameplay, NVRAM persistence |
| `heatof11` — Heat of Eleven '98 | Attract; Brazil and Japan team-select paths through match kickoff (dual-CPU interleave fix); service-menu SYSTEM CLOCK; 40–65 s audio hashes; 2027-01-02 M2-B A 2.00x / B 1.64x / C 1.33x | Moving-gameplay MAME audio parity once input-frame injection is exact; remaining service pages/longer gameplay |
| `evilngt` / `hellngt` — Evil Night / Hell Night | Attract; coin/start, Course Select, Chapter 1, light-gun gameplay/reload/continue/game-over (through 80 s / 104 s); service-menu SYSTEM CLOCK; 40–65 s audio captures (Evil aligned ~0.99; Hell no-trigger exact through 55–57.5 s); 2027-01-02 M2-B Evil 2.64x/1.84x, Hell 2.10x/1.71x | Richer aim/P2 reload behavior, 512x384 ArcRes gameplay checks, longer audio windows |
| `World Soccer Championship JAA` | Raw cue/bin with Heat board config pins DEVICE CHECK (`VER.: JAA`) and black-screen checkpoints at 5/10/12 s | Matching boot/protection media or shared stopping-point confirmation |

Home FZ-35S / prototype track: the verified FZ-35S BIOS boots through DIPIR, OperaFS,
and `System.m2`; signed `ponponland` reaches 640x480 interlaced banner/attract/Start+A
menu checkpoints with save/resume parity; LCCD CD data/audio/subcode/speed-pitch,
SplitterJr RTC/NVRAM, MicroSlot/PCMCIA, CDE DMA/GPIO/unique-ID, control-port pods
(1–4 M2 pads, mouse, glasses, analog stick, steering wheel, light gun, splitter,
keyboard), and TE compressed/regular `TEXLOAD` are implemented. Oldsmobile disc 2 boots
partially; unsigned `multimega`/`poly-wip4`/`shootr2d` stop at the retail-RSA `Please
Wait` screen; `imsa racing.chd` is a 16-byte-shifted dump and Oldsmobile disc 1 is
missing/nodump. Physical/signed MicroCard/PCMCIA media validation, host-side pad audio
routing, PAL/vertical interpolation, and EEPROM/NVRAM behavior remain open.

Performance (2027-01-02 `M2-B` closed): the final five-run acceptance sweep on the
reference host (Ryzen 9 7900, 31 GB visible RAM, Windows 11 build 26300, .NET 11.0.1,
High performance) puts every gated scenario at **1.3176x-2.6372x** median real time,
with the worst single run at **1.3056x**: Polystars A 2.2465x / B 1.9367x, Total Vice A
2.1820x / B 1.9476x, Battle Tryst A 1.9790x / B 1.3176x, Heat of Eleven A 1.9971x / B
1.6447x / C 1.3287x, Evil Night attract 2.6372x / gameplay 1.8434x, Hell Night attract
2.0975x / gameplay 1.7091x. Cold boot-to-window passes are 1.7579x-2.3840x with unchanged
frame hashes/checksums. Synthetic five-run medians are CPU 53.80 ms (~169.0 MIPS; clean
best 53.47 ms / ~170.0 MIPS), solid TE 26.39 ms (best 25.52 ms), textured TE 9.28 ms
(best 8.83 ms), and machine 533.10 ms / 5.69x (best 527.89 ms / 5.74x). Full Debug and
Release suites pass 4,193/4,193 (M2 268/268), format/InspectCode are clean, state version
31 and save/resume bytes are unchanged, CLI `selftest` passes 21/21 (6/6 M2 checks),
`m2 smoke` save/resume matches on all six sets, win-x64/linux-x64 bundles pass CLI and
frontend smoke, and the desktop `M2SessionRunner`/audio bridge kept 1.0002x (Polystars)
and 0.9920x (Total Vice) pacing with 0 dropped samples and 0 underruns on OpenAL Soft's
null device. The final regression baseline is
`benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json`; the earlier
2027-01-01 snapshot figures (0.48x/0.52x) are superseded. Remaining gaps are outside
`M2-B`: `M2-A` deeper title/NVRAM and World Soccer JAA DEVICE CHECK media, `M2-C`
decision-gated TE/CDE/VDU hardware extensions, `M2-D` release-tag five-bundle evidence,
`M2-E` home card-media/PAL edges, deferred cross-block superblock/direct-call linking,
and no real-device desktop M2 audio soak. A post-Phase-5 optimization pass at commit
`5e634b85` (span-level generic destination writers with dedicated 32bpp fast writers,
inlined/hoisted bilinear sampling with an SSB table, depth-specialized point samplers,
branchless `TexCoordGen` shift clamp, and DSPP precomputed static operand templates)
improved 12 of 13 gated scenarios by 0.5-6.4% over those medians (1.3408x-2.7817x
median; Totlvice B 2.0805x, Hell Night gameplay 1.7976x, Evil Night gameplay 1.9322x;
Polystars B within noise) and cut synthetic solid TE from 26.39 ms to 10.32 ms and
textured point TE from 9.28 ms to 5.35 ms with unchanged checksums. A second pass at
commit `d153ff87` (unsigned `RangeWithin` endpoints, solid-Z span specialization,
per-span destination-writer dispatch for point/blend 7 and bilinear/blend 3/7
PerspectiveZ spans, inlined cached DSPP operand templates, scheduler abort early-out)
improved 12 of 13 scenarios by 0.4-7.8% further (latest 1.3564x-2.9034x median; worst
single run 1.3318x) and lowered synthetic medians to CPU 53.73 ms (~169.2 MIPS), solid TE
9.70 ms, textured point TE 5.25 ms, and machine 538.00 ms / 5.636x with unchanged
checksums. A third pass at commits `488dc39b`/`29f4870d` (per-triangle destination
dispatch in a generic `WalkEdgesCore`, zero-length span skip, point perspective blend 1/3
kernels, depth-specialized bilinear readers, compressed TEXLOAD word runs, DSPP inline
data-RAM paths, and removal of the redundant interpreter normal-instruction abort poll)
measured paired TC0 gains of 3.2-5.9% across the gameplay windows, byte-identical save
states, and unchanged checksums; its absolute five-run sweep ran under an unrelated host
batch (raw 1.26x-2.68x, synthetic CPU 59.17 ms / ~153.7 MIPS) and is documented with the
host-load caveat in the benchmark README. Full evidence,
hashes, oracle commands, and gaps: [Create3doM2Core.md](Create3doM2Core.md),
[M2MpegDesign.md](M2MpegDesign.md), `benchmarks/FiveDo.M2.Benchmarks/README.md`,
`tools/m2-oracle/README.md`, and `tests/FiveDo.Tests/M2/`.

### 10.42 Post-v1.28.3 deep review (2027-01-02, unreleased on `master`)

A full-codebase review covered the 3DO core/CPU/MADAM/DSP, the M2 sibling core, host,
storage, CLI, netplay, frontend, achievements, diagnostics, tools, and
packaging/workflows. The fixes preserve save-state formats, determinism, MAME-pinned
M2 frame hashes, and recorded compatibility baselines; no release tag was created for
this pass. Major areas:

- **M2/core/state:** M2 CDE DMA validation and rollback, MPEG-16bpp bounds, TE
  text-mode/flat-W/16bpp-blend/alpha-before-clip and RAM-end wraparound, CEL pointer
  latching, CD-DA state bounds, unknown-section policy, and `FixMode` validation.
- **Host/audio/input/frontend:** rewind/PAL/presented-frame/run-ahead and MP4 lifecycle
  fixes, OpenAL silence-prefix queueing, DirectInput trigger/axis mapping, crop
  clamping/validation, save-slot/load error reporting and state resets, and Unix
  instance-lock/IPC socket hardening.
- **Netplay/IPC/storage/services:** lobby cleanup and IPv4-only resolution, complete
  per-player delay-profile distribution, byte accounting, IPC request/cancel/dispose
  fixes, big-endian physical TOC parsing, BIOS/disc sanitization and collision-safe
  extraction, game-patch ID enforcement/no global mutation fallback, library year sort,
  accurate `gamedb merge` counts, diagnostics scrub/bounds, and RetroAchievements
  queue/comparison/cancellation fixes.
- **Packaging/workflows/tools:** release tag/version validation, Linux package version
  checks, macOS installer signing/notarization enforcement, deterministic bundle/tarball
  timestamps, macOS MDS/MDX/CCD associations, beyond-title docs checks, differential
  stale-artifact cleanup, and generated NuGet lock files for `FiveDo.Achievements` and
  `FiveDo.M2.Benchmarks`.

Validation: Debug and Release suites **4,248/4,248** each (includes **276 M2 tests**),
Debug/Release builds 0 warnings/0 errors, `dotnet restore 5DO.sln --locked-mode` with clean lock files,
`dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode 5DO.sln
--severity=WARNING` (0 results), compatibility-site/beyond-title data checks,
`mkdocs build --strict`, and CI on the review commit. No compatibility matrix rows or
recorded soak/differential baselines changed.

## 11. Reference comparison (2026-10-23, updated 2026-10-24)

The data track of each CHD was extracted to ISO with `5do disc dump`, then run with
the bundled Windows OperaCore (`References/CPP_SimpleGui`) and the same
`panafz1.bin` BIOS. Opera rendered Road Rash, Wolfenstein, Alone, and Space Ace for
60 s. After the 2026-10-24 DSP fixes the C# port also renders all five titles and
produces non-silent audio. The comparison method and commands are in
[`ReferenceStrategy.md`](ReferenceStrategy.md); the compatibility completion plan and next actions are in
[`ImplementationPlan.md`](ImplementationPlan.md).

The 2026-10-24 pass added the diagnostics needed to make the comparison mechanical:
`--watch-lowmem`, `--dump-ram`, `--dump-dsp`, `--dsp-trace`, the `disasm` command,
frame-stamped CLIO traces, DSP state in the run JSON, and `--input-script` for
repeatable controller taps. The DSP trace and memory dumps identified the exact
`Sema4Status & 8` test that was being mis-decoded.

**2026-11-06 differential oracle.** `FiveDo.DiffHarness` now applies a fixed seed
to both engines and compares ARM PC/CPSR and the CD command sequence, not just
frame hashes. The five-title panel is deterministic across runs. At 3,000 frames
Lemmings matches the reference frame hash at 60/300/1000/3000; Road Rash and
Space Ace still show different intro animation frames/scenes, and a ±60-frame
window finds no matching neighboring frame. The first command-sequence divergence
is a READ_DATA (`0x10`) versus READ_ID (`0x83`) transition (Lemmings command 105,
Road Rash 559, Wolfenstein 389). These are tracked as `CORE-04`, `CORE-07`, and
`CORE-13` in [`ImplementationPlan.md`](ImplementationPlan.md); details are in
[`DifferentialHarness.md`](DifferentialHarness.md) §8 and
[`TestCorpus.md`](TestCorpus.md) 1.1aw.

Local corpus (user-provided, not distributed; see [`TestCorpus.md`](TestCorpus.md)):

- BIOS-only boot and menu navigation: `panafz1.bin`.
- `Alone in the Dark (USA).chd` — exercises `FIX_BIT_TIMING_6` and literal CELs.
- `Lemmings (USA).chd` — 2D-heavy CEL/packed-sprite workload.
- `Road Rash (USA).chd` — 3D/matrix and streaming workload.
- `Space Ace (USA).chd` — FMV/streaming workload.
- `Wolfenstein 3D (USA).chd` — first-person 3D/matrix workload.
- Alternate BIOS variants (`goldstar.bin`, `panafz10.bin`, Anvil) for region/fix paths.

Suggested additional coverage:

- A CD-streaming title with FMV/audio.
- A title with a known fix flag not represented above.
- A homebrew/test disc if available.

---

## 12. Reporting a compatibility issue

Include:

- Emulator version/commit.
- BIOS MD5 and region.
- Disc ID (first 8 hex of the 2-sector MD5) and format (ISO/BIN/CUE/CHD/CDI/NRG/MDS/CCD).
- Fix mode flags and settings.
- Steps to reproduce.
- Save state and a short input recording if possible.
- Log output with the `Emulation` and `Cdrom` categories enabled.

---

## 13. Full-collection sweep (2026-10-30)

The local collection is:

- `J:\Panasonic 3DO` — 589 CHD images.
- `G:\MAME\MAME Software List CHDs\3do` — 5 CHD images.

The sweep is automated by `tools/compat-sweep.ps1`; the reference table is
[`GameCompatibilityList.md`](GameCompatibilityList.md), and the procedure/status
definitions are in [`CompatibilitySweep.md`](CompatibilitySweep.md).

Automated labels:

- `Not Loadable` — CLI error, timeout, invalid JSON, or a short frame count.
- `Loadable/No video` — completed the frame count but the final frame is black/blank.
- `Loadable/Rendered` — completed and the final frame is non-black with several colors.

Final labels (after visual/input review): `No data`, `Not Loadable`, `Unplayable`,
`Playable`, `Good`.

This sweep is the current compatibility gate. It is deliberately broader than the
12-title matrix above and does not require full gameplay completion. The 4DO list is
used to prioritize known problem titles, not to assume that a filename match is the
same disc revision.

### 13.1 First sweep results

The first 594-disc pass completed on 2026-10-30 and found 576 rendered, 13
black/blank, and 5 not loadable. The 2026-11-01 extended-boot retry reran all 18
non-rendered rows; the table below reflects the retried counts:

| Result | Count |
|---|---:|
| `Loadable/Rendered` | **593** |
| `Loadable/No video` | **1** |
| `Not Loadable` | **0** |

The per-disc table is [`GameCompatibilityResults.md`](GameCompatibilityResults.md).

### 13.2 Triage results (2026-10-30, extended 2026-11-01)

The baseline used `panafz1.bin`. Reruns with the other local BIOS images show that
several failures are BIOS-selection problems rather than emulator defects:

| Disc | `panafz1` | `panafz10-patched` | Anvil BIOS | Result |
|---|---|---|---|---|
| Crime Patrol (Arcade CD-ROM) | starfield / no game | 3,000 frames, live-action | not needed | Loadable with `panafz10-patched` |
| Mad Dog II (Arcade CD-ROM) | starfield / no game | 3,000 frames, live-action | not needed | Loadable with `panafz10-patched` |
| Orbatak (Arcade CD-ROM) | starfield / no game | 3,000 frames, gameplay | not needed | Loadable with `panafz10-patched` |
| Shootout at Old Tucson RE3 | starfield / no game | 3,000 frames, text screen | not needed | Loadable with `panafz10-patched` |
| Mirai Shounen Conan | transient CHD read error; 3,000 frames now stable | not tested | not tested | Loadable with `panafz1` |
| Crash 'n Burn (Japan) | invalid PC / black | invalid PC / black | purple boot screen, still stuck at 65,000 | Japan revision stuck; USA/Korea revisions render with `panafz1` |
| Powers Kingdom (Europe) | solid blue | solid blue | live-action intro by 65,000 | Anvil BIOS required, matching the 4DO note |
| Battle Chess (Europe) | "This is not a PAL TV system!" | same message | title screen at 6,000, board at 30,000 | European BIOS required; USA/Japan discs use `panafz10` |
| Slayer (USA) | black | title menu at 60,000 | black | `panafz10`/GoldStar/Sanyo required |
| WorldCup Super Stadium (Japan) | solid blue | solid blue | renders the "Story of the World Cup" screen with `panafz10j` + Kanji font (BIOS2) | Needs the Kanji font ROM as BIOS2; the library now classifies 1 MB Kanji images as secondary |
| Olympic Summer Games (USA) | "Insert a controller" | not tested | not tested | Fixed by the default headless pad; high-jump screen and A/P input reach the credits |

The Arcade CD-ROM rows need the **patched** BIOS; unpatched `panafz10` reaches the
3DO storage-manager shell instead of the game. The default pad alone does not fix
them, and the patched BIOS alone is not enough either: the headless PBUS fix is what
lets their boot code proceed past the controller probe.

Slayer has the opposite regional split: the Europe disc renders its credits with
`panafz1` by 12,000 frames, while the USA disc stays black with `panafz1` and needs
`panafz10` to reach the title menu at 60,000 frames.

Battle Chess (Europe) is the first confirmed disc that rejects the NTSC system
software outright. It prints "This is not a PAL TV system!" and halts at
`PC 0x00088EDC` with `panafz1`, `panafz10`, and the GoldStar/Sanyo BIOSes. The
European Anvil BIOS (`panafz10e-anvil.bin`) satisfies the region check: the title
screen appears at 6,000 frames and the board at 30,000 frames. 5DO still emits NTSC
320x240 timing, so this is a region/OS check, not proof of PAL 50 Hz emulation. The
USA and Japan discs boot with `panafz10`.

The 2026-11-01 retry reran all 18 non-rendered rows. At 20,000 frames with `panafz10`,
Ishida Yoshio Kudan no Igo Seiha, both Konpeki no Kantai discs, all three Myst discs,
Olympic Summer Games, all three Slayer discs, the four Arcade CD-ROM titles, and Mirai
Shounen Conan render. Powers Kingdom (Europe) renders its live-action intro at 65,000
frames with `panafz10e-anvil`. Only `Crash 'n Burn (Japan)` and `WorldCup Super
Stadium (Japan)` remain on the Anvil boot screen at 65,000 frames. The final counts
are 593 rendered and 1 known failure (Crash 'n Burn Japan); WorldCup Super Stadium
renders with the FZ-10J BIOS and its Kanji font ROM, and no title is `Not Loadable`.

Consequences for the sweep:

- The four Arcade CD-ROM rows are not timeouts. They are loadable with the patched
  BIOS plus the default headless pad, and should be recorded with that BIOS in their
  notes.
- The `Loadable/No video` set is not a stable failure class. Some titles need 20,000
  frames, and some need a different BIOS. The retry used `-RetryFrames 20000` in
  `tools/compat-sweep.ps1`; do not convert a row to `Unplayable` without a
  BIOS-aware extended-boot rerun.
- The final 5DO status must record the BIOS used, because a result is only meaningful
  for the BIOS that was tested.

The SYS-04 BIOS selector encodes the actionable part of this triage: arcade discs get
the patched FZ-10 image, European games prefer the FZ-10E Anvil image, Japanese games
prefer the FZ-10JA/Kanji image, and Slayer Europe/USA plus Powers Kingdom Europe have
explicit known requirements. `bios select` prints the reason for each choice, and
`run --json` records it in `biosSelection`. The full BIOS-aware sweep is still the
acceptance step; the selector does not claim a title is compatible merely because a
BIOS was chosen.

### 13.3 Beyond-title completion (2026-11-08)

The compatibility plan replaced the old quality-rank comparison with a binary
beyond-title rule. A title is Playable when it reaches a distinct menu, options,
character-select, gameplay, or FMV/content screen; a title/attract loop that never
leaves is not Playable. `tools/beyond-title-sweep.py` runs each canonical disc with
auto BIOS selection, a generic input script, capture checkpoints, and a no-input control
run. Exact checkpoint frame hashes prove whether scripted input changed the machine.

The full 378-game test set and the 147-title peer gap were run on 2026-11-08. The
per-title BIOS, disc hash, capture frame, screenshot, and failure reason are in
[`BeyondTitleEvidence.md`](BeyondTitleEvidence.md) and
`docs/data/beyond-title-results.csv`. The 5DO/4DO/Phoenix matrix in
[`CompatibilityComparison.md`](CompatibilityComparison.md) is generated from that
ledger. The machine-readable regression gate is
`docs/data/beyond-title-baseline.json`; `tools/run-beyond-title-gate.ps1` runs the full
pass and fails on a Playable regression.

Format checks: Night Trap Disc 1 was swapped to Disc 2 at frame 3,600 and completed
7,200 frames with the Disc 2 hash; the final capture is live-action video. Audio-only
CD-DA images now reach the FZ-10 BIOS CD player and list track 1 (the 2352+96 subcode
mode is accepted), but the transport controls remain inert and the WAV capture is
silent; this is the documented SYS-01 audio-only BIOS-player residual, not a
beyond-title blocker.
