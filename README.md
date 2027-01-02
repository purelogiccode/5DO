<p align="center">
  <a href="https://github.com/purelogiccode/5DO/actions/workflows/ci.yml"><img src="https://github.com/purelogiccode/5DO/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI status"></a>
  <a href="https://github.com/purelogiccode/5DO/actions/workflows/docs.yml"><img src="https://github.com/purelogiccode/5DO/actions/workflows/docs.yml/badge.svg?branch=master" alt="Documentation build"></a>
  <a href="https://github.com/purelogiccode/5DO/actions/workflows/codeql.yml"><img src="https://github.com/purelogiccode/5DO/actions/workflows/codeql.yml/badge.svg?branch=master" alt="CodeQL"></a>
  <a href="https://securityscorecards.dev/viewer/?uri=github.com/purelogiccode/5DO"><img src="https://api.securityscorecards.dev/projects/github.com/purelogiccode/5DO/badge" alt="OpenSSF Scorecard"></a>
  <a href="https://purelogiccode.github.io/5DO/"><img src="https://img.shields.io/badge/docs-5DO%20documentation-2ea44f" alt="Documentation"></a>
  <a href="https://purelogiccode.github.io/5DO/CompatibilityComparison.html"><img src="https://img.shields.io/badge/compatibility-375%2F378%20playable-2ea44f" alt="Compatibility: 375/378 playable"></a>
  <a href="https://github.com/purelogiccode/5DO/wiki"><img src="https://img.shields.io/badge/wiki-community%20guides-0366d6" alt="Wiki"></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 11">
  <img src="https://img.shields.io/badge/UI-Avalonia-8B44AC" alt="Avalonia">
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey" alt="Windows, Linux, and macOS">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-FreeDO%20modified%20LGPL-blue" alt="License: FreeDO modified LGPL"></a>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/version-1.28.3-orange" alt="Version 1.28.3"></a>
</p>

<p align="center">
  <img src="assets/newlogo2.png" alt="5DO — 3DO Emulator" width="720">
</p>

<h1 align="center">5DO</h1>

<p align="center">
  A modern, source-available <strong>C# 15 / .NET 11</strong> emulator for the
  <strong>3DO Interactive Multiplayer</strong>.
</p>

<p align="center">
  <strong>375/378</strong> game/homebrew titles Playable &middot;
  <strong>0</strong> <code>Behind</code>/<code>Regression</code> rows &middot;
  strict superset of the <strong>252-title</strong> 4DO/Phoenix peer union &middot;
  <a href="https://purelogiccode.github.io/5DO/CompatibilityComparison.html">see the compatibility table</a>
</p>

> [!IMPORTANT]
> 5DO is at **v1.28.3**, the crash-report maintenance release on top of v1.28.2. It fixes
> the Windows desktop DirectInput enumeration-worker shutdown crash (#71391) and the CLI
> `--hardware-dump` crash when trace writers were already closed (#71386), refreshes
> CHDSharp 1.7.10 and the analyzer packages, and keeps the 1.28.2 ReShade overlay mouse
> input fix on the default Windows DXGI flip-model OpenGL path (#34). The 1.28.2 fix
> keeps the local `opengl32.dll` proxy's WGL drawable as a visible child of the Avalonia
> top-level at the game-surface bounds behind the flip-model present window, so ReShade
> resolves its render window and receives mouse movement, cursor drawing, and clicks
> (`FIVEDO_GL_PRESENT=wgl` also remains available). The 1.28.1 three-step Escape shortcut
> (exit fullscreen and pause, stop the game and open the library, close 5DO) and
> crash-report fixes (#71232, #71195, #71231) remain included. The 1.28.0 Windows native
> OpenGL child surface with DXGI flip-model presentation (WGL fallback and local
> ReShade-style `opengl32.dll` proxy support), `--library`, frame-submission/DirectInput
> pacing fixes, and post-v1.27.0 deep-review fixes remain included. The 1.27.0 per-game
> configuration files and save-state directories, 1.26.0 encrypted four-player netplay,
> ARM60 GDB stub, Windows GPU recording, TAS quality pass, unsigned Windows setup
> installers, and earlier per-device mapping/live-audio features remain included.
> **Windows x64, Linux x64, and macOS arm64** are validated targets; Linux arm64 and
> Windows arm64 pass the native runtime smoke. No BIOS ROMs, game images, or extracted
> game assets are distributed here; supply legally obtained files.
> **`master` after v1.28.3 (unreleased, not yet tagged):** includes the 3DO M2 sibling
> core integration and performance passes plus the 2027-01-02 full-codebase deep review
> (4,248 tests, 276 M2 tests), covering M2/CEL/state/audio/input/netplay/IPC/patches/
> diagnostics/packaging fixes. Save-state formats and recorded compatibility baselines
> are unchanged.
> **Netplay > Host/Join Session** offers the online lobby with room codes, automatic
> punching/relay fallback, forced relay or direct-only transport, encrypted transport,
> and reconnect; the CLI adds 2-4 player and read-only spectator sessions.
> **Settings > Install FFmpeg** downloads a pinned, SHA-256-verified build when
> FFmpeg is missing; the CLI equivalent is `5do ffmpeg install`. The desktop keeps a
> rolling autosave written on pause, clean exit, and a configurable interval, and restores
> it at startup only when the disc game ID and effective BIOS MD5 match. ISO, BIN, and
> CUE+BIN images can also be opened directly from ZIP and 7z archives.
> macOS arm64 uses the bundled Vulkan loader and MoltenVK; Intel macOS is no longer
> supported. The build works with only the .NET 11 SDK: the shader compiler rolls
> forward instead of requiring the .NET 8 runtime.
> Linux release downloads are validated with `SHA256SUMS.txt`/`SHA256SUMS-linux.txt`
> only; no GPG signatures or keyring are published. The release remains under the FreeDO
> modified GNU LGPL as non-commercial donationware; the 4DO game database is a separate
> GPL-2.0 data component.

> [!NOTE]
> v1.28.3 retains the 1.28.2 ReShade overlay mouse-input fix and the 1.28.1 three-step
> Escape and crash-report fixes, the 1.28.0 native Windows OpenGL child surface with DXGI
> flip-model presentation and deep-review fixes, the 1.27.0 per-game config JSON files
> and per-game save-state directories, and audio-sync features; the 1.26.0 encrypted
> netplay, GDB stub, GPU recording, and TAS
> quality pass; the 1.25.1 setup installers and deep-review fixes; the 1.25.0 per-device
> controller mapping, live audio recovery, curated compatibility recommendations, and
> CEL fast path; and the 1.24.0 automatic updates, hardware inspector, patch creator,
> safe per-game settings, and reorganized menus. Auto-crop remains opt-in and off by
> default.

**5DO** is an accuracy-focused C# port of the FreeDO 3DO emulation core, with
[Opera/libopera](https://github.com/libretro/opera-libretro) as the primary behavioral
reference for new compatibility work. It combines a deterministic managed emulation
core with a cross-platform **Avalonia** desktop frontend, a headless **CLI**, and a
test harness designed for reproducible compatibility evidence. A pure C# **3DO M2
sibling core** (`FiveDo.M2`) is integrated into the desktop/CLI products and release
bundles; see [Create3doM2Core.md](docs/Create3doM2Core.md) and
[M2-Notices.md](docs/M2-Notices.md).

## Why 5DO?

- **Managed from top to bottom.** The ARM60 CPU, CLIO, MADAM/CEL, DSP, SPORT, VDLP,
  XBUS, CD-ROM, storage, audio, and input paths are pure C#. No native emulator DLL,
  no C++/CLI, and no P/Invoke into FreeDOCore.
- **3DO M2 sibling core.** `FiveDo.M2` is a pure C# sibling core for
  the Konami M2 arcade board and the home FZ-35S/prototype track: PowerPC 602
  interpreter/JIT/MMU, BDA/VDU/Triangle Engine, DSPP/YMZ280B/CD-DA audio, MPEG-1 video
  and Layer II audio decoders, CDE/LCCD/ATAPI and home storage/control-port devices. All
  six Konami sets boot to attract with MAME-aligned checkpoints, several reach gameplay
  with save/resume parity, and signed home prototypes boot to 480i banner/attract
  frames. **File > Boot 3DO M2 Set...** runs M2 inside the unified main emulation view
  with raw-frame presentation, remappable
  keyboard/mouse/gamepad input and M2 input profiles (**Emulation > 3DO M2 Input...**),
  audio, 10-slot Save/Load State, screenshots, NVRAM persistence, and an M2 save-slot/
  NVRAM manager (**Emulation > 3DO M2 Manager...**); the CLI adds
  `m2 info|verify|run|smoke|slots|nvram|autosave|diagnostics|state inspect` with M2
  input scripts and rolling autosave states. M2 sets also appear in the
  library when a matched M2 ROM ZIP and set disc folder are present in a game folder,
  with a **3DO M2** badge and direct launch. See
  [ImplementationPlan.md](docs/ImplementationPlan.md) §2.9/§4.8,
  [M2-Notices.md](docs/M2-Notices.md), and
  [Create3doM2Core.md](docs/Create3doM2Core.md).
- **Built for determinism.** Fixed timesteps, explicit state serialization, seeded
  options, and per-frame PBUS recording make frames, audio, save states, and TAS
  movies reproducible.
- **A real desktop emulator.** Avalonia shell with a game library, cover art, BIOS and
  NVRAM managers, save slots with thumbnails, rewind/fast-forward, cheats, TAS
  recording, screenshots, GIF/WAV capture, a disc browser, controller mapping, a loading overlay,
  a hardware inspector, RetroAchievements, and a diagnostics bundle.
- **Stable per-device controller mapping.** **Settings > Input Bindings > Gamepad**
  shows a Device selector with player assignment, per-device overrides, global fallback,
  and a **Detect and map...** wizard; profiles survive hot-plug order changes and
  round-trip through global, named, exported, and per-game input profiles.
- **Live audio recovery.** Default endpoint changes, Bluetooth reconnects, and device
  loss recover in place without restarting the game; missing endpoints wait and start,
  explicit devices fall back to the system default with an OSD/log notice, and
  emulation, hashes, save states, and recordings are untouched.
- **Encrypted 2-4 player netplay and read-only spectators.** **Netplay > Host Session**
  and **Join Session** transfer a compressed machine state over TCP, then exchange
  per-frame input and frame/audio hashes over UDP. The CLI exposes the same core with
  `5do netplay host|join`, including `--players 2-4`, `--spectators 0-2`, and
  `--spectator`; host state re-sync handles reconnects. Lobby protocol v2 adds
  host-star rendezvous/relay routing, signed UDP control datagrams, one-time
  challenge-response relay auth, and end-to-end P-256 ECDH + AES-256-GCM transport
  authenticated by the TLS-issued room secret (or `--netkey` for direct-IP sessions).
  The `--lobby` option uses the public `https://lobby.purelogiccode.com` service;
  HTTPS/WSS are required unless `--allow-insecure-lobby` is explicit, and
  `--plaintext-lan` is the explicit encryption opt-out. The desktop **Netplay** dialog
  keeps the two-player default path; three/four-player and spectator selection are CLI
  and protocol features.
- **GPU hardware-encoder recording.** Windows Direct3D 11 can record MP4 video through
  Media Foundation hardware H.264 encoders (NVENC/QSV/AMF) with a bounded six-slot GPU
  texture ring, no per-frame CPU readback, automatic FFmpeg fallback, and per-recording
  submit/encode/drop statistics. The CPU FFmpeg path remains the universal default.
- **Homebrew debugging.** An opt-in loopback GDB Remote Serial Protocol stub
  (`run --gdb <port>` or Settings > Automation) exposes ARM60 registers, memory,
  breakpoints, stepping, interrupts, and detach to `gdb-multiarch`, using the
  interpreter path while attached so JIT blocks cannot skip breakpoints.
- **Modern presentation.** Two-stage OpenGL/GLES presenter with accurate, nearest,
  sharp-bilinear, bicubic, CRT, arcade CRT, xBR-lv2, FSR 1.0, GPU rule-table HQx 2x/3x/4x, and
  MMPX 2x filters, plus
  480i/240p field handling (auto detection, bob, weave, and blend). Optional Vulkan 1.0
  and Direct3D 11 backends mirror the pipeline for desktop and headless probes.
- **Powerful automation.** Headless `run`, `trace`, `bench`, `selftest`, disc/BIOS/
  NVRAM/cheat/movie/state commands, JSON output, watchpoints, dumps, and differential
  harnesses. `5do-cli doctor` reports the host, session, native libraries, input devices,
  and BIOS discovery in one read-only pass. The opt-in **Settings > Automation** socket
  lets Stream Deck, OBS, and scripts drive a running desktop session through `5do ipc`
  (named pipe or Unix domain socket, token-authenticated, no TCP port). Startup and
  `5do update` check the public GitHub release feed.
- **One bundle per supported system and architecture.** Windows and Linux x64/arm64 and
  macOS arm64 contain both the self-contained single-file CLI and desktop app, plus
  the docs/notices. macOS ships as a drag-to-Applications `.dmg`. The .NET 11 runtime is
  embedded and the Windows bundles include the app-local MSVC runtime that OpenAL Soft
  needs, so no separate runtime install is required. Optional NativeAOT CLI builds remain available
  for developers. Unsigned Windows setup installers (built by the release workflow)
  register `.iso`/`.cue`/`.chd`/`.bin`/`.cdi`/`.nrg`/`.mds`/`.mdx`/`.ccd` and `.m3u`
  associations, backing up and restoring pre-existing associations on uninstall; Linux
  also builds `.deb`, `.rpm`, AppImage, and Flatpak artifacts with an AppStream listing.
  Linux release assets are validated
  with SHA256SUMS only. The Linux packages install straight from the release page;
  no repository is hosted. Signing/notarization on Windows/macOS stays conditional on
  certificates; see the
  [Linux distribution guide](https://purelogiccode.github.io/5DO/LinuxDistribution.html).

## Status at a glance

| Area | Current state |
|---|---|
| Version | `1.28.3` (released 2026-12-27) |
| Validated platform | **Windows x64, Linux x64, and macOS arm64 GPU**; Linux arm64 and Windows arm64 pass runtime smoke |
| Build/publish targets | Windows/Linux x64+arm64 and macOS arm64 (DMG); Intel macOS is unsupported |
| Automated tests | **4,248 tests** on `master` (includes **276 M2 tests**) |
| 3DO M2 sibling core | Merged into `master`: pure C# `FiveDo.M2` (state version 31), all six Konami arcade sets at attract/gameplay checkpoints, Battle Tryst FMV, home FZ-35S prototype boot; integrated into desktop UI, CLI, library, diagnostics, and the five-bundle release workflows; `M2-B` performance gate closed 2027-01-02, then post-Phase-5 TE/DSPP/CPU passes reached **1.3564x-2.9034x** median real time across all gated scenarios (synthetic solid TE 9.70 ms, textured TE 5.25 ms), with a third span/texture/DSPP pass adding a paired 3.2-5.9% gain; deeper title/media work remains under `M2-A`/`M2-C`/`M2-D`/`M2-E` |
| Optical media | 1,366 local CHDs opened and track-probed; **496 unique titles fully sector-verified**; 26-case BIOS matrix; 3 audio-only CHDs; `disc audio` exports CD-DA to WAV; physical Red Book CD-DA verified on a real drive |
| Disc containers | ISO, BIN, CUE+BIN, CHD (parent/child), CDI, NRG, Alcohol MDS/MDX, CloneCD CCD/IMG/SUB, and ISO/BIN/CUE+BIN inside ZIP/7z |
| Save states | Per-game `<save>/<GAMEID>/slot-NN.*` directories with legacy migration, ten numbered slots plus a rolling autosave with validated startup resume; manual slots are never overwritten |
| macOS GPU runtime | Vulkan/MoltenVK bundled in the macOS arm64 DMG (CPU fallback if the bundled runtime is unavailable) |
| Differential oracle | 50-title panel: **50/50 frame hashes** at frames 60/120/300; only CD cadence remains |
| Library | **414 unique titles** across **1,371 images**; 3 audio-only CHDs catalogued |
| Playability | **375/378** game-test-set titles playable under the binary beyond-title rule; 0 `Behind`, 0 `Regression` |
| Loadability sweep | **594 disc images** tested; after triage **593 loadable/rendered**, 1 known no-video case, 0 not loadable |
| First pass | 576 rendered, 13 black/blank, 5 not loadable; triage resolved the failures and the blank/black set |
| Desktop presentation | Windows: native OpenGL child surface with DXGI flip model (or WGL fallback), optional Vulkan/Direct3D 11; Linux: OpenGL/GLES or optional Vulkan/Direct3D 11; macOS arm64: Vulkan/MoltenVK; CPU fallback available |
| Audio | Exact 44.1 kHz DSP clock; bundled OpenAL Soft 1.23.1 |

The full compatibility picture, per-title evidence, and remaining limitations live in
the [compatibility documentation](https://purelogiccode.github.io/5DO/Compatibility.html),
[game compatibility list](https://purelogiccode.github.io/5DO/GameCompatibilityList.html),
[5DO vs 4DO vs Phoenix comparison](https://purelogiccode.github.io/5DO/CompatibilityComparison.html),
and [known issues](https://purelogiccode.github.io/5DO/KnownIssues.html).

## Download

One bundle per system and architecture, each containing both the desktop app and the CLI:

| System | Bundle / installer |
|---|---|
| Windows x64 | [`5do-1.28.3-win-x64-setup.exe`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-win-x64-setup.exe) (unsigned installer) or [`5do-1.28.3-win-x64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-win-x64.zip) |
| Windows arm64 | [`5do-1.28.3-win-arm64-setup.exe`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-win-arm64-setup.exe) (unsigned installer) or [`5do-1.28.3-win-arm64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-win-arm64.zip) |
| Linux x64 | [`5do-1.28.3-linux-x64.tar.gz`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-linux-x64.tar.gz) |
| Linux arm64 | [`5do-1.28.3-linux-arm64.tar.gz`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-linux-arm64.tar.gz) |
| macOS arm64 | [`5do-1.28.3-osx-arm64.dmg`](https://github.com/purelogiccode/5DO/releases/download/v1.28.3/5do-1.28.3-osx-arm64.dmg) |

The Windows bundles contain both `OpenAL32.dll` and `soft_oal.dll`, so the bundled
OpenAL Soft 1.23.1 runtime is loaded instead of a system copy. The Linux bundles ship
the same OpenAL Soft runtime and do not require a system OpenAL install.

The apps are **self-contained single-file executables**: the .NET 11 runtime is
embedded, so no separate runtime install is required. See the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.28.3)
for `SHA256SUMS.txt` and [what's new](https://purelogiccode.github.io/5DO/WhatsNew.html).

Linux users can also install the `.deb`/`.rpm` packages, run the portable AppImage, or
install the single-file Flatpak bundle; all four are built for x64 and arm64 from the
same bundles. The Linux files carry the platform and version in their names, for example
`5do_1.28.3_amd64.deb`, `5do-1.28.3-1.linux.x86_64.rpm`,
`5do-1.28.3-linux-x86_64.AppImage`, and `5do-1.28.3-linux-x86_64.flatpak`; the release
page opens with a table that maps each system to the one file it needs. Verification
commands, the checksum policy, and the optional mirror setup are in the
[Linux distribution guide](https://purelogiccode.github.io/5DO/LinuxDistribution.html).

Bundles are versioned and published for x64 and arm64, for example `5do-1.28.3-win-arm64.zip`
or `5do-1.28.3-osx-arm64.dmg`.

Extract a bundle to a folder before running it. The apphosts load `libSkiaSharp`,
`libHarfBuzzSharp`, OpenAL, and (on Windows) ANGLE from the same folder, so running
`FiveDo.exe` from inside the ZIP or copying only the executable cannot start the desktop
app; it now reports the missing files by name instead of crashing inside Skia.

## Features

### Emulation core

- ARM60 interpreter with deterministic timing, banked registers, and a disassembler.
- Exact NTSC 60000/1001 (59.94 Hz) field clock and rational VDL accumulator, so audio and
  scanline timing do not drift against the reference core.
- Configurable 2-15 MB DRAM / 1-2 MB VRAM (stock 2 MB/1 MB), 2 MB ROM, NVRAM, high-resolution VRAM planes, and word-swapped storage.
- Opt-in unsigned-disc support patches the BIOS media RSA check in memory only; the BIOS
  file is never modified, and known No-RSA images are preferred when available.
- CLIO timers, interrupts, FIFOs, DMA, XBUS, and diagnostic port.
- MADAM CEL engine, matrix engine, pixel bus, CCB parsing, and pixel decoding.
- 3DO DSP with exact 44.1 kHz output, CD-DA mixing, and WAV analysis.
- SPORT VRAM fill/copy, VDLP display-list parsing, and CPU frame assembly.
- Mitsumi/MEI CD-ROM state machine with TOC, Sub-Q, CD-DA, READ_DATA subcode/Q
  packing, multi-track CUE/CHD, M3U playlists, and ODE-style disc swapping.
- Optional true-2x CEL fields and native-width bitmap/SPORT sampling for 384-1024-wide
  VDL modes, with CPU-even-column reads and deterministic native hashes.
- ODE virtual-disc guest API with a sandboxed host root, playlist launch, guest file
  commands, and desktop/CLI launch and reset flows.
- ISO, BIN, CUE+BIN, CHD, DiscJuggler CDI, Nero NRG, Alcohol MDS/MDX, and CloneCD
  CCD/IMG/SUB images, plus ISO/BIN/CUE+BIN inside ZIP and 7z containers, including
  parent/child CHDs, bounded read-ahead prefetch, and `disc convert` between
  ISO/BIN/CUE/flat CHD.
- IPS, BPS, and xdelta3/VCDIFF disc patches with CRC/SHA-256 checks, atomic output,
  `disc patch inspect`, and CHD extract-patch-re-encode.
- 3DO M2 sibling core (merged into `master`): pure C# PowerPC 602
  interpreter/JIT/protection-only TLB, BDA/VDU/Triangle Engine with compressed and regular
  `TEXLOAD`, DSPP/YMZ280B/CD-DA audio with MAME-compatible lofi resampling, MPEG-1 video
  and Layer II audio decoders, CDE/LCCD/CR589/ATAPI, EEPROM/timekeeper/Konami I/O, home
  FZ-35S control-port pods and storage devices, and deterministic state version 30.

### Desktop experience

- Avalonia game library with local and online covers, favorites, play time, private
  per-game notes, metadata filters, and sorts. The online catalog uses precomputed 4DO
  game IDs plus annotation-stripped Jaro-Winkler fallback and an optional bulk pack for
  offline use.
- External library-metadata lookup with a deterministic offline cache and manual media
  attachments, plus nine embedded UI catalogs (`--locale`, Settings > General) that
  switch back to English without a restart.
- Three-step **Escape** shortcut: the first press exits fullscreen and pauses the game,
  the second stops the game and opens the library, and the third closes 5DO. The quick
  menu, text entry, resume/stop, and focus changes keep the shortcut from closing the
  app by surprise.
- BIOS manager with region/Kanji/Anvil/patch detection, auto-selection, and per-game
  overrides.
- Shared and per-game NVRAM with backup, import, reset, and delete.
- Ten per-game save slots with PNG thumbnails, state inspection, state diffing, and format v3; legacy flat slots migrate automatically to per-game directories.
- Library completion state with badges, filters, a Completion sort, and a **Continue**
  shelf that resumes the latest game from its newest manual slot or autosave; the
  embedded compatibility grade is also available as a badge, filter, and sort.
- Turbo/autofire and recorded input macros in Input Bindings, persisted with global,
  named, and per-game profiles.
- Read-only DRAM/VRAM memory viewer with search/freeze-as-cheat and a rolling
  frame-time performance overlay.
- Compressed rewind history (30–300 seconds), 2×–10× fast-forward, and 0.5×/0.25× slow
  motion; hold `Tab`, toggle with `Space`, or cycle slow motion with `T`.
- Pitch-preserving audio time stretch for fast-forward and 0.5x slow motion, with a
  configurable mute threshold; WAV/MP4 capture and hashes keep the emulated samples.
- Latency controls: 0-2 frame run-ahead, 0-8 frame presentation delay, VRR/adaptive-sync
  presentation, a -512..512 ms audio sync offset, and software input-to-present telemetry.
- Per-game cheats with raw/typed/conditional/button codes and a desktop manager.
- RetroAchievements: managed rcheevos-compatible achievement evaluation, 3DO disc
  identification, measured progress, a durable offline unlock queue, hardcore rules,
  rich presence, hardcore-only leaderboard submission, OSD notifications, and an
  achievement progress window. Fast-forward and creating save states remain available in
  hardcore; loading states, rewind, frame advance, cheats, slow motion, and TAS are blocked. Hardcore
  credit is pending RetroAchievements client approval. See
  [RetroAchievements](docs/RetroAchievements.md) and
  [the compliance package](docs/RetroAchievementsCompliance.md).
- Deterministic `.5domovie` TAS recording, replay, verification, branching, and a
  per-frame movie editor. Chain packets with peripherals remain editable for their
  joypad records; editing and timeline operations preserve packet layout and reject
  pointer entries. Desktop playback verifies at the exact recorded frame boundary and
  reports missing completion evidence. Lua input scripts (`--input-lua`) and
  **Emulation > Input Timeline...** add scripted and editable timeline authoring.
- Disc browser with file/directory extraction, disc info, track listing, and integrity
  verification. Data discs can boot from a host CD/DVD drive (no image file required).
- Best-effort 4DO `.4dosav` import/export (`state import-4do` / `state export-4do`).
- Screenshots (PNG/JPEG/WebP with tags and notes), screenshot gallery, GIF recording,
  MP4 recording with CPU FFmpeg and Windows Direct3D 11 GPU hardware-encoder backends
  plus codec/bitrate/resolution/frame-rate controls and drop/queue statistics, WAV
  recording, and a live FPS/input overlay.
- Eight-player keyboard and gamepad mapping; DirectInput/HID plus XInput on Windows,
  evdev on Linux, and IOKit HID on macOS; joypad, flightstick, mouse, lightgun, arcade
  lightgun, and Orbatak trackball devices. Console hotkeys are remappable on keyboard or
  gamepad; input scripts can drive pointer devices.
- Opt-in focus-loss pausing with automatic resume, display-sleep inhibition while a game
  is running, automatic blank-border crop, and solid/checker/grid/scanline void-area
  patterns recorded in screenshot sidecars.
- Portable mode, named configuration profiles, per-game profiles, and an instance lock.
- Read-only live hardware inspector for ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and the
  memory map, with JSON/PNG snapshots and diagnostics-bundle attachment.
- Privacy-scrubbed diagnostics bundles and an in-app log viewer.

### Presentation

- OpenGL 3.3 desktop and OpenGL ES 3.0/3.1 paths, including ANGLE on Windows.
- Accurate pixel-for-pixel mode matching the CPU frame assembler.
- Nearest, sharp-bilinear, bicubic, CRT (scanlines, aperture mask, curvature, vignette, bloom),
  arcade CRT (thicker scanlines, RGB triad mask, halation, stronger vignette), xBR-lv2 4x,
  FSR 1.0 (EASU + RCAS), HQx 2x/3x/4x, and MMPX 2x.
- Integer scaling, custom aspect ratios, fullscreen, vsync, and 4K output.
- Optional Vulkan 1.0 backend with build-time SPIR-V shaders and a native Win32
  swapchain path.

## Platform support

| Platform | Desktop | CLI | Status |
|---|:---:|:---:|---|
| Windows x64 | ✅ | ✅ | **Validated target** |
| Windows arm64 | ✅ | ✅ | Native CLI/frontend smoke passed (2026-11-10) |
| Linux x64 | ✅ | ✅ | **Validated target**: hardware GL/Vulkan, audio, gamepads, display sleep, acceptance (2026-11-17) |
| Linux arm64 | ✅ | ✅ | Native CLI/frontend smoke passed (2026-11-10) |
| macOS arm64 | ✅ | ✅ | Vulkan/MoltenVK GPU, CLI/frontend smoke, and packaged DMG validated (2026-11-17); Intel macOS unsupported |
| Raspberry Pi 4/5 (GLES 3.1) | — | — | Post-1.0 target |

## Quick start

### Requirements

- **.NET SDK 11.0.100** (pinned by `global.json`).
- A legally obtained 3DO BIOS ROM (1 MB; an optional second ROM for BIOS2/Kanji).
- Legally obtained 3DO disc images in ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS/MDX,
  CloneCD CCD, or ZIP/7z (ISO/BIN/CUE+BIN) format.
- For the desktop app: Windows 10+, a current Linux desktop, or macOS 12+.
- OpenGL 3.3 or OpenGL ES 3.0/3.1 for GPU presentation; the CPU fallback needs no GPU.
- No system OpenAL installation is required; the build bundles OpenAL Soft 1.23.1.

> [!NOTE]
> v1.28.3 is prepared as five bundles (Windows/Linux x64+arm64 and macOS arm64), plus
> unsigned Windows x64/arm64 setup installers and Linux packages, with SHA-256 checksums
> when the release is tagged. The .NET 11 runtime is embedded in each self-contained
> single-file apphost, so no separate runtime install is required. Build from source below
> if you prefer.
> BIOS and game files are never distributed by this repository.

### Build and test

```powershell
git clone https://github.com/purelogiccode/5DO.git
cd 5DO
dotnet build 5DO.sln
dotnet test 5DO.sln
```

### Run the desktop app

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia

# Open a disc directly (also used by file associations)
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- "game.chd"

# Override the BIOS and start fullscreen
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  "game.chd" --bios "bios/panafz1.bin" --fullscreen
```

On first run, choose **Open BIOS**, select a BIOS such as `panafz1.bin`, choose
**Open Disc**, and press **Play**. See the [installation guide](https://purelogiccode.github.io/5DO/Installation.html)
for platform notes and data locations.

### Run headless

```powershell
# Render 600 frames and write a PNG
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --frame-out frame.png

# Capture 10 seconds of 44.1 kHz audio
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --audio wav --wav-out capture.wav

# Inspect a disc and verify every sector
dotnet run --project src/FiveDo.Cli -- info game.chd --json
dotnet run --project src/FiveDo.Cli -- disc verify game.chd --json

# Run the deterministic benchmark and self-test
dotnet run --project src/FiveDo.Cli -- bench --frames 600
dotnet run --project src/FiveDo.Cli -- selftest
```

The complete command surface is documented in the [CLI reference](https://purelogiccode.github.io/5DO/CliReference.html).

## Default controls

| 3DO button | Player 1 keyboard |
|---|---|
| D-pad | Arrow keys |
| A | `Z` |
| B | `X` |
| C | `C` |
| L | `A` |
| R | `S` |
| P (play/pause) | `Enter` |
| X (stop) | `Backspace` |

Useful desktop shortcuts: `F5` save state, `F8` load state, `F6`/`F7` change slots,
`F9` advance one frame while paused, `Shift+F9` rewind one frame, `R` rewind one
second, `P` pause or resume, hold `Tab` to fast-forward or tap `Space` to toggle it,
`T` to cycle slow motion,
`F1` connect/disconnect the Gamegun, `F10` reset, `F11` or `Alt+Enter` fullscreen,
`F12` screenshot, `F3` swap disc, and `F4` open the quick menu. Bindings are
configurable for eight players in **Input**.

## Documentation

| Start here | What it covers |
|---|---|
| [Documentation site](https://purelogiccode.github.io/5DO/) | Complete user, reference, developer, and maintainer documentation |
| [User guide](https://purelogiccode.github.io/5DO/UserGuide.html) | Install, controls, settings, saves, library, recording, cheats, and CLI overview |
| [Installation](https://purelogiccode.github.io/5DO/Installation.html) | Platform setup, BIOS/disc placement, data folders, portable mode |
| [FAQ](https://purelogiccode.github.io/5DO/FAQ.html) | BIOS, discs, releases, performance, platforms, saves, and licensing |
| [CLI reference](https://purelogiccode.github.io/5DO/CliReference.html) | Every command, option, exit code, and JSON response |
| [Local IPC control](https://purelogiccode.github.io/5DO/IpcControl.html) | Named-pipe/Unix-socket protocol for Stream Deck, OBS, and scripts |
| [Configuration](https://purelogiccode.github.io/5DO/Configuration.html) | `settings.json`, profiles, paths, input, NVRAM, environment variables |
| [RetroAchievements](https://purelogiccode.github.io/5DO/RetroAchievements.html) | Sign-in, 3DO hashing, achievements, hardcore, leaderboards, rich presence |
| [Localization](https://purelogiccode.github.io/5DO/Localization.html) | UI catalogs, `--locale`, translated smoke evidence, adding a locale |
| [Library metadata](https://purelogiccode.github.io/5DO/Metadata.html) | External metadata lookup, deterministic cache, manual media |
| [Cover art](https://purelogiccode.github.io/5DO/CoverArt.html) | Online catalog, WebP pack, matching, R2 hosting, and takedown |
| [Compatibility](https://purelogiccode.github.io/5DO/Compatibility.html) | BIOS/disc compatibility, per-title status, and sweep evidence |
| [5DO vs 4DO vs Phoenix](https://purelogiccode.github.io/5DO/CompatibilityComparison.html) | Unique-title compatibility matrix, verdicts, regressions, and evidence |
| [Troubleshooting](https://purelogiccode.github.io/5DO/Troubleshooting.html) | Symptom-driven diagnosis and fixes |
| [Developer guide](https://purelogiccode.github.io/5DO/DeveloperGuide.html) | Source map, invariants, extension points, and conventions |
| [3DO M2 core](https://purelogiccode.github.io/5DO/Create3doM2Core.html) | M2 hardware model, implementation status, per-title evidence, and known gaps |
| [Implementation plan](https://purelogiccode.github.io/5DO/ImplementationPlan.html) | Single checklist plan covering the 3DO baseline and the 3DO M2 sibling core |
| [Wiki](https://github.com/purelogiccode/5DO/wiki) | Concise community guides and links into the full documentation |

The documentation source lives in [`docs/`](docs/), and the site is built with
MkDocs Material. See [`docs/Documentation.md`](docs/Documentation.md) if you want to
build it locally or publish the wiki.

## Compatibility snapshot

The compatibility-completion pass covers **1,371 images and 414 unique titles**, with a
**378-title game/homebrew test set**:

- **375 of 378** titles are Playable under the documented binary beyond-title rule.
- **0 `Behind` and 0 `Regression` rows**; the playable set is a strict superset of the
  **252-title 4DO/Phoenix peer union**.
- The 2026-11-29 unique-title render soak covers all **414 unique titles**: **412
  rendered**, **1 minimal**, **1 no-render**, all 414 completed, with Policenauts -
  Pilot Disk capped at 10,000 frames after its post-10k stall; see the
  [render capabilities table](https://purelogiccode.github.io/5DO/RenderCapabilities.html).
- The remaining rows are three non-retail/add-on images: two Title-only captures and one
  No-video homebrew emulator.

The earlier first full-collection loadability sweep covered **594 disc images**:

- **576** loaded and rendered on the first pass.
- **13** loaded but produced a black/blank first frame.
- **5** were not loadable on the first pass.

After triage, **593 are loadable/rendered** with **one known no-video case**
(`Crash 'n Burn` Japan), and **zero not-loadable rows** remain. The four Arcade CD-ROM
titles require `panafz10`-class BIOS behavior; the remaining blank/black titles render
by 6,000–9,000 frames or with the correct BIOS/region.

The per-title evidence, Tier B grades, and honest limitations are in the
[compatibility documentation](https://purelogiccode.github.io/5DO/Compatibility.html),
[game compatibility list](https://purelogiccode.github.io/5DO/GameCompatibilityList.html),
and [results table](https://purelogiccode.github.io/5DO/GameCompatibilityResults.html).
The unique-title comparison against 4DO and Phoenix is in the
[5DO vs 4DO vs Phoenix matrix](https://purelogiccode.github.io/5DO/CompatibilityComparison.html).
Full compatibility with the entire 3DO library is **not** claimed.

## Performance

The core is designed for 60 fps at 4K output with presentation-only scaling:

- Native 320×240 emulation; 4K is **output upscaling**, not internal CEL resolution.
- Road Rash's 3D race measures **4.20 ms/frame total (p99 7.40 ms)** on the reference
  machine after the 2026-10-31 performance pass, with an unchanged frame hash.
- 4K sharp-bilinear measures **GPU p99 0.089 ms** and **present p99 0.208 ms** on an
  RTX 4070 through the OpenGL path, with zero renderer/mailbox allocations per frame
  after warm-up.
- The synthetic benchmark gate enforces zero managed bytes/frame, core p99 ≤ 8 ms,
  total mean ≤ 8 ms, and total p99 ≤ 16.667 ms in CI.
- Presentation-only frame skipping (`Off`, `Auto`, `OneInTwo`–`OneInFive`) is
  available; `Auto` is the default.

See [Performance](https://purelogiccode.github.io/5DO/Performance.html) and
[Vulkan](https://purelogiccode.github.io/5DO/Vulkan.html) for the full measurements.

## Architecture

5DO keeps one console subsystem per assembly and a strict downward dependency rule:

```text
Frontends        FiveDo                          FiveDo.Cli
                        │                            │
Host             FiveDo.Host (settings, library, save slots, profiles, diagnostics)
                        │
Machine          FiveDo.Machine (composition, Quartz scheduler, frame loop)
                        │
Chips            CPU · Memory · MADAM · CLIO · DSP · SPORT · VDLP · XBUS · CD-ROM
                        │
Contracts        FiveDo.Core (interfaces, value types, state contracts, constants)
```

The core is platform-neutral and deterministic. The host owns files, devices, windows,
and settings. The Avalonia frontend and CLI are replaceable consumers of the same host
layer. `FiveDo.Localization` is a dependency-free support assembly embedded in both
frontends for the UI catalogs. The 3DO M2 core is a separate `FiveDo.M2` sibling assembly
with its own machine, CPUs, bus, devices, and state format; it shares storage/audio/test
infrastructure and does not extend `FiveDoMachine` or reuse 3DO ARM/CEL types. See
[Architecture](https://purelogiccode.github.io/5DO/Architecture.html) and
[Developer Guide](https://purelogiccode.github.io/5DO/DeveloperGuide.html).

## Build, test, and publish

```powershell
# Full solution
dotnet build 5DO.sln -c Release
dotnet test 5DO.sln -c Release

# Formatting
dotnet format 5DO.sln --verify-no-changes

# Trimmed, self-contained CLI for a target runtime
dotnet publish src/FiveDo.Cli/FiveDo.Cli.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true -p:PublishTrimmed=true

# Trimmed desktop frontend
dotnet publish src/FiveDo.Frontend.Avalonia/FiveDo.Frontend.Avalonia.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:PublishTrimmed=true

# Optional NativeAOT CLI
dotnet publish src/FiveDo.Cli/FiveDo.Cli.csproj -c Release -r win-x64 `
  --self-contained true -p:FiveDoNativeAot=true -p:PublishSingleFile=true
```

CI runs build/test on Windows, Linux, and macOS, format checks, benchmark budget gates,
NativeAOT smoke tests, unified bundle builds, and the release/wiki/docs deployment.
See [Build and Test](https://purelogiccode.github.io/5DO/BuildAndTest.html)
and [`packaging/README.md`](packaging/README.md).

## Contributing

Contributions are welcome. Start with [`CONTRIBUTING.md`](CONTRIBUTING.md), then read
the [Developer Guide](https://purelogiccode.github.io/5DO/DeveloperGuide.html),
[Test Strategy](https://purelogiccode.github.io/5DO/TestStrategy.html), and
[Build and Test](https://purelogiccode.github.io/5DO/BuildAndTest.html).

- Use [GitHub Discussions](https://github.com/purelogiccode/5DO/discussions) for
  questions and ideas, and [SUPPORT.md](SUPPORT.md) for the support map.
- Use the issue forms for reproducible bugs, feature requests, and compatibility
  reports.
- Follow the [Code of Conduct](CODE_OF_CONDUCT.md).
- Report security vulnerabilities privately through the
  [security policy](SECURITY.md); do not open a public issue.
- Do not include BIOS ROMs, game images, or extracted copyrighted assets in issues,
  pull requests, or test fixtures.

## Legal and attribution

5DO is **donationware**: non-commercial, source-available software funded by voluntary
donations rather than sales. It is distributed under the **FreeDO modified GNU LGPL**;
the FreeDO additional terms take precedence where they conflict with the LGPL. The 4DO
game database is a separate **GPL-2.0** data component; its complete license text is in
[`docs/GPL-2.0.txt`](docs/GPL-2.0.txt). See
[`LICENSE`](LICENSE), [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md), and
[`docs/Licensing.md`](docs/Licensing.md).

FreeDO, 4DO, and Opera/libopera are upstream projects with their own copyright notices
and terms. This repository does not include BIOS ROMs, game images, or extracted game
assets. Donations do not grant commercial rights. Official Debian/Ubuntu/Fedora/openSUSE
archives and Flathub are not eligible under the retained non-commercial terms.

"3DO" and "Panasonic" are trademarks of their respective owners. 5DO is not affiliated
with or endorsed by Panasonic, The 3DO Company, or any rights holder.

## Credits and acknowledgements

5DO is a C# port of the FreeDO 3DO emulation core. 4DO carried that core forward and is
the source of the game database, and Opera/libopera is the behavioral reference for newer
compatibility work. Thank you to everyone who built and maintained those projects.

### FreeDO

The original 3DO emulator and the project authors listed in its source headers:

- Alexander Troosh
- Maxim Grishin
- Allen Wright
- John Sammons
- Felix Lazarev

### 4DO

The Windows 3DO emulator that continued FreeDO and produced the game database:

- **JohnnyDude** — founder and lead developer
- **Viktor** — 3DOPlay founder; core compatibility fixes and the 3DOPlay merge
- **hankystyles** — original HLE work
- **Blake** — HLE approach
- **instazx2** — 4DO source contributor
- **BryWI** — testing, feedback, and community support
- **Enio Marconcini**, **Benjamin Siskoo**, **"money"**,
  **Antonio "Bloodbat" Ramirez**, and **Sedabi** — translations

### Opera / libopera

The maintained 4DO fork used as 5DO's behavioral reference. The core is credited to
**trapexit** (maintainer), **JohnnyDude**, and the **FreeDO team**. The broader
`opera-libretro` commit history also includes:

inactive123, LibretroAdmin, heuripedes, Brad Parker, clobber, fcatrin, pstef,
kwyxz, natinusala, jdgleaver, alegag, GregorR, yoshisuga, StormedBubbles, rtissera,
MrHuu, warmenhoven, Emery Hemingway, webgeek1234, tokumeiwokiboushimasu, paradadf,
orbea, liberodark, geysonazevedo27, gameblabla, Zarh, T. Joseph Carter, BananaRama203,
rtomasa, lubosz, cscd98, and Sir-Walrus.

These lists are compiled from the FreeDO source headers, 4DO's About box and public
contributor page, and the `opera-libretro` commit history in the `References/` snapshots.
If someone is missing, please open an issue or pull request so we can add them.

### Libraries and community

- **Avalonia**, **Silk.NET**, **CHDSharp**, **SharpCompress**, **Serilog**, and **OpenAL Soft**
  for the platform, presentation, storage, diagnostics, and audio foundations. The complete
  dependency and license list is in [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md).
- Every contributor who has recorded a frame hash, a save-state roundtrip,
  compatibility result, translation, or bug report for 5DO.

---

<p align="center">
  <sub>Made with C# and .NET 11. Bring your own BIOS and discs.</sub>
</p>
