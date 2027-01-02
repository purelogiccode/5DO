# What's new in 5DO

## Unreleased - Deep review and packaging hardening (2027-01-02)

A full-codebase review after the 3DO M2 integration and performance passes fixed
correctness, lifecycle, counting, persistence, and packaging defects without changing
save-state formats, MAME-pinned frame hashes, or recorded compatibility baselines.

- **3DO M2:** CDE DMA validation/reset rollback, MPEG 16bpp bounds, Triangle Engine
  text-mode/flat-W/16bpp-blend/alpha-before-clip fixes, and RAM-end wrap for
  texture/PIP/MMDMA reads and copies.
- **Graphical/save-state/input/audio paths:** CEL pointer latching for skipped and
  invalid CCBs, CD-DA state bounds, unknown-section version policy, invalid `FixMode`
  rejection, rewind/PAL/presented-frame fixes, run-ahead auto-disable, MP4 decimation
  and completion/cancellation handling, OpenAL silence-prefix queueing, DirectInput
  trigger/axis fixes, high-resolution crop validation, and state-load UI resets.
- **Netplay and IPC:** lobby room cleanup on all host paths, IPv4-only resolution,
  complete 3/4-player/spectator delay-profile distribution (new delay-profile control
  message), byte-count symmetry, oversized IPC request rejection, cancellation faults,
  and Unix socket bind/dedicated-temp-directory hardening.
- **Data and services:** strict RetroAchievements queue validation and upstream-matched
  float/recall behavior, cheat-name disambiguation, overflow-safe RAM search,
  BIOS/disc file-name sanitization and collision-safe extraction, big-endian physical
  TOC parsing, game-patch ID enforcement and no per-game mutation of `global.json`,
  invariant NVRAM timestamps, newest-first release-year sorting, accurate `gamedb merge`
  counts, and additional diagnostics scrubbing.
- **Packaging and CI:** release tag/version validation, Linux package version checks,
  macOS installer signing/notarization requirements, deterministic bundle/tarball
  timestamps, MDS/MDX/CCD macOS associations, beyond-title docs checks, and missing
  NuGet lock files for `FiveDo.Achievements` and `FiveDo.M2.Benchmarks`.

Validation: **4,248/4,248 tests** in both Debug and Release (includes **276 M2 tests**),
Debug and Release builds 0 warnings/0 errors, `dotnet restore 5DO.sln --locked-mode` with clean lock files,
`dotnet format --verify-no-changes`, `jb inspectcode --severity=WARNING` (0 results),
compatibility-site/beyond-title data checks, and `mkdocs build --strict` pass.

## Unreleased - 3DO M2 sibling core integration

The pure C# `FiveDo.M2` 3DO M2 sibling core is now part of the desktop and CLI
products and is embedded in every self-contained release bundle. User-supplied MAME
ROM ZIPs, FZ-35S BIOS, and CHD/ISO media are required; no copyrighted media is
included.

- **Desktop:** **File > Boot 3DO M2 Set...** boots Konami M2 arcade sets and the home
  FZ-35S/prototype track in the unified emulation view with BGRA frame presentation,
  live audio, keyboard/mouse light-gun/first-controller gamepad input, Escape
  pause/stop, screenshots, ten save slots, and automatic EEPROM/timekeeper/battery
  NVRAM persistence. The library scanner pairs M2 ROM ZIPs with set disc folders
  (including parent-ZIP clone fallback and known home prototypes), shows a **3DO M2**
  badge, and launches entries directly.
- **M2 input and manager:** **Emulation > 3DO M2 Input...** edits and saves remappable
  `M2InputConfig` keyboard/gamepad profiles (named profile store, import/export,
  presets, home control-port pad/pod configuration, optional DIP override);
  **Emulation > 3DO M2 Manager...** lists ten save slots with save/load/delete and
  shows/resets persisted NVRAM with live default restoration.
- **CLI:** `m2 info|verify|run|smoke|slots|nvram|autosave|diagnostics|state inspect`
  with state/frame/WAV/NVRAM/save-root options, M2 action/pointer `--input-script`
  replay, rolling `autosave.m2state` (`--autosave-in`/`--autosave-out`), and
  `m2 diagnostics [--out report.json]`. `diagnostics bundle` and the desktop support
  bundle include `m2.json` and `m2-state.bin` (plus the M2 frame). `selftest` adds
  headless M2 checks that require no media.
- **Licensing and bundles:** `docs/M2-Notices.md` records the MAME BSD-3-Clause
  attribution and license text and the MiSTer/Portfolio behavioral-reference
  boundaries; every bundle ships it, and bundle workflows verify the M2 self-test
  checks and required documentation.
- **Performance and resilience:** the `M2-B` performance gate is closed on the reference
  host and subsequent TE/DSPP/CPU optimization passes improved gated scenarios to
  1.3564x-2.9034x median real time; the accompanying deep-review fixes and packaging
  hardening are listed above.

## 1.28.3 - 2026-12-27

**Released:** 2026-12-27

5DO 1.28.3 is a crash-report and dependency maintenance release on top of 1.28.2.
Save-state formats and recorded compatibility baselines are unchanged.

- **DirectInput shutdown crash (#71391).** The Windows DirectInput gamepad source now
  records its background enumeration worker only after the thread has started, resets its
  enumeration state if a start fails, and treats an unstarted worker as stopped when the
  desktop shell shuts down. A worker that is the current thread still counts as running
  so native DirectInput state is kept alive.
- **CLI hardware dump with trace writers (#71386).** `run --hardware-dump` now detaches
  every machine trace observer (CLIO read/timer/trace writers, CD and register traces, CEL
  trace, FIQ trace handlers, KPRINT, and the RAM watch observer) before closing the trace
  files, so the hardware snapshot can read CLIO registers without writing to a disposed
  stream. The combined trace-writer and hardware-dump case is covered by a CLI regression
  test.
- **Secure-token process drain stability.** The secure-token helper allows 10 seconds for
  a child process to finish while draining stdout and stderr concurrently, and its
  regression fixture emits fewer lines to avoid slow-runner timeouts.
- **Dependencies.** CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and
  Roslynator.Analyzers 5.1.1, with refreshed RID-agnostic lock files.
- **1.28.2 fixes remain included.** The ReShade overlay mouse-input fix on the default
  Windows DXGI flip-model OpenGL path (#34), the 1.28.1 three-step Escape flow and
  crash-report fixes (#71232, #71195, #71231), and earlier 1.28.0/1.27.0 features carry
  forward.

Validation: **3,797/3,797 tests** in both Debug and Release, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode (0 results),
`mkdocs --strict` plus the compatibility-site data check, and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.28.3`). CI ([`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491)),
Docs ([`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489)),
CodeQL ([`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361)),
Scorecard ([`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358)),
and Platform runtime ([`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377))
passed on `d6c6a616`; the v1.28.3 tag release workflow
([`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428))
published 19 assets including the five bundles, macOS DMG, Windows setup installers,
Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
`SHA256SUMS-linux.txt` verified).

## 1.28.2 - 2026-12-22

**Released:** 2026-12-22

5DO 1.28.2 is a maintenance release on top of 1.28.1. Save-state formats and recorded
compatibility baselines are unchanged.

- **ReShade overlay mouse input on the DXGI flip-model OpenGL path (#34).** The WGL
  drawable used by a local `opengl32.dll` proxy is now a visible child of the Avalonia
  top-level window at the game-surface bounds, immediately behind the DXGI flip-model
  present window. ReShade finds its render HWND among the top-level children with
  `EnumChildWindows` and maps cursor coordinates with `ScreenToClient`, so moving the
  mouse, drawing the overlay cursor, and clicking tabs or settings now work on the default
  DXGI path as they do with `FIVEDO_GL_PRESENT=wgl`. The custom window procedure also uses
  the Unicode `DefWindowProcW` entry point.
- **Escape and crash-report fixes from 1.28.1 remain included.** The three-step Escape
  flow, stopping-core save/load handling (#71232), and Netplay corrupt-disc error dialog
  (#71195) carry forward, as does the OpenAL shutdown-warning classification (#71231).

Validation: **3,792/3,792 tests** in both Debug and Release, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode (0 results),
`mkdocs --strict` plus the compatibility-site data check, Windows `--gl-probe` with the
local ReShade `opengl32.dll` proxy (`ok=true` on the DXGI flip-model + WGL swap-hook
path), and desktop `--smoke-test` (`FRONTEND SMOKE OK 1.28.2`). Docs, CodeQL, Scorecard,
and Platform runtime workflows passed on the release commit, and the CI run's macOS job
was queued on GitHub-hosted runner capacity while all other CI jobs passed; the v1.28.2
tag triggers the native release workflow that publishes the five bundles, macOS DMG,
Windows setup installers, Linux packages, and checksum manifests.

## 1.28.1 - 2026-12-22

**Released:** 2026-12-22

5DO 1.28.1 is a maintenance release on top of 1.28.0. Save-state formats and recorded
compatibility baselines are unchanged.

- **Three-step Escape shortcut.** The first press exits fullscreen (when active) and
  pauses the game; the second stops the game and opens the game library; the third closes
  5DO. The sequence resets on resume, a non-Escape stop, opening the quick menu, or
  losing focus, and Escape in the library without the sequence still does nothing.
- **Save/load while the core is stopping (#71232).** F5 save state, load state, the
  save-slots dialog, and IPC save/load now catch `InvalidOperationException` from the
  stopping core runner and report the failure in the status line/OSD instead of raising
  an unhandled UI exception.
- **Netplay disc hashing failures (#71195).** A CHD/sector read error while computing
  netplay identity or content hash now shows a Netplay error dialog instead of escaping
  the join handler as an unhandled exception. `NetplayDiscIdentity` covers readable and
  failing discs with regression tests.
- **OpenAL shutdown warning (#71231).** Already handled since v1.26.0: the one-second
  fill-thread shutdown guard logs locally with `WithoutBugReport()` and no longer files a
  crash report.

Validation: **3,792/3,792 tests** in both Debug and Release, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode (0 results),
`mkdocs --strict` plus the compatibility-site data check, and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.28.1`). CI, Docs, CodeQL, Scorecard, and Platform runtime workflows
pass on the release commit; the v1.28.1 tag triggers the native release workflow that
publishes the five bundles, macOS DMG, Windows setup installers, Linux packages, and
checksum manifests.

## 1.28.0 - 2026-12-22

**Released:** 2026-12-22

5DO 1.28.0 is the Windows OpenGL presentation, pacing, and maintenance release on top of
1.27.0. Save-state formats and recorded compatibility baselines are unchanged.

- **Native Windows OpenGL child surface and DXGI flip-model presentation (issue #33).**
  The Windows WGL renderer now owns a click-through native child HWND and its own WGL
  3.3 context instead of sharing Avalonia's library window swapchain. When
  `WGL_NV_DX_interop` is available, frames are copied into a shared Direct3D 11 texture
  and presented through a `DXGI_SWAP_EFFECT_FLIP_DISCARD` swapchain (tearing enabled when
  vsync is off, with a full-screen D3D11 blit that flips the bottom-up WGL framebuffer);
  otherwise presentation falls back to WGL `SwapBuffers` on the child window. Local
  `opengl32.dll` injectors such as ReShade keep their WGL swap hook through an off-screen
  visible drawable while the processed frame is copied into the flip swapchain, and the
  library UI prefers ANGLE when a local proxy is present so the effect only targets the
  game surface. `FIVEDO_GL_PRESENT=auto|wgl|dxgi` overrides the path; `--gl-backend angle`
  keeps the Avalonia ANGLE control.
- **`--library` launch flag.** Opens the game library without auto-resuming the configured
  last disc when no explicit disc argument is supplied; an explicit positional or
  `--disc` path still opens and starts that disc.
- **Presentation cadence and periodic input stalls.** `CoreRunner` submits each completed
  frame before rewind-history/keyframe capture and `FrameCompleted` callbacks on both
  normal and run-ahead paths. Windows DirectInput hot-plug re-enumeration every 10 seconds
  now runs on a background worker and is applied on the next poll instead of blocking
  `GetPbusData` on the emulation thread, removing the periodic ~45-50 ms long frame
  without changing emulation, input state, or frame hashes.
- **Deep-review fixes.** The IPC client accepts responses up to the 1 MiB response limit
  instead of applying the 64 KiB request limit; orphan cheat cleanup recognizes the
  32-character MD5 game-ID filenames the application writes; the secure-token helper
  drains stdout and stderr concurrently with an effective timeout, and macOS Keychain
  operations use the Security framework directly so the token is not exposed in process
  arguments (with CLI fallback retained); `soak-to-docs.py` omits empty image links; and
  `true2x-sweep.py` records the run mode and requires the requested captures when
  resuming. Additional review fixes cover native OpenGL resize/visibility/ANGLE-fallback
  lifecycle, ODE run-ahead/rewind startup, GPU renderer re-init/resize/Vulkan surface-loss
  and GPU MP4 lifecycle races, MARIA packed-scale repeats, prefetched game patches and
  patch precedence/validation, disc-cache cleanup, archive CUE probing, OpenAL fallback
  switching and ring-reset synchronization, WAV tap overflow handling, diagnostics path
  scrubbing, and macOS packaging Homebrew errors.
- **Dependencies.** XenoAtom.ShaderCompiler.Build 2.0.0 (BSD-2-Clause), CHDSharp 1.7.9,
  mkdocs-material 9.8.3, and pinned GitHub Actions updates (`github/codeql-action`
  4.39.7, `actions/upload-pages-artifact` 5.0.1), with refreshed RID-agnostic package lock
  files for 1.28.0.

Validation: **3,788/3,788 tests** in both Debug and Release, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode (0 results),
`mkdocs --strict` plus the compatibility-site data check, Windows `--gl-probe` parity for
the DXGI flip-model, WGL fallback, local `opengl32.dll` proxy, and ANGLE paths, and
desktop `--smoke-test` (`FRONTEND SMOKE OK 1.28.0`). CI, Docs, CodeQL, Scorecard, and
Platform runtime workflows pass on the release commit; the v1.28.0 tag triggers the native
release workflow that publishes the five bundles, macOS DMG, Windows setup installers,
Linux packages, and checksum manifests.

## 1.27.0 - 2026-12-20

**Released:** 2026-12-20

5DO 1.27.0 is the per-game configuration, per-game save-state, and audio-sync release on
top of 1.26.0. Save-state formats and recorded compatibility baselines are unchanged.

- **User-editable per-game config files and loose release seeds.** Per-game settings now
  live at `<data-directory>/game-configs/<GAMEID>.json` instead of inside `settings.json`.
  Each file stores optional `recommended` settings, user `overrides`, an optional saved
  `profile`, an optional per-game `inputProfile`, and an optional `discPatchProfile`.
  Release bundles ship loose `game-configs/*.json` seeds only for games that need special
  configuration and copy missing seeds into the user settings folder without overwriting
  edits. `seedRevision` and `seedRecommendationHash` let future releases update untouched
  recommendations while preserving edited recommendations and all other user sections.
  **Settings > Paths > Game configs** shows the current game's path and opens the folder;
  Per-Game Settings adds **Open config file**; CLI adds `settings game path --game <id>`.
- **Per-game save states and autosaves.** Slots and the rolling autosave now live under
  `<save directory>/<GAMEID>/slot-NN.*` and
  `<save directory>/<GAMEID>/autosave/slot-00.*`. Operations are scoped to the current
  game, loads reject states from another game, and legacy flat slots/autosaves migrate
  without overwriting. CLI `state slots` supports per-game filtering with `--game`.
- **Expanded per-game emulation overrides and audio sync.** **Disc > Per-Game Settings...**
  and `settings game show|set|clear` expose every emulation/presentation override,
  including ARM/CLIO/CEL/CD timing, CPU clock, memory layout, CPU backend, random seed,
  fix mode, high-resolution/true 2x, deinterlace, Opera DIPIR/soft reset, SWI HLE, CD-DA
  volume/mute, run-ahead, frame delay, VRR, audio sync, active input devices, NVRAM
  storage/version, and BIOS MD5. Audio playback sync spans -512..512 ms everywhere.
- **Curated special-game configuration.** AutoBahn Tokio, The Eye of Typhoon, and the
  Super Street Fighter II Turbo/X family apply their timing/overscan recommendations from
  the editable per-game files when **AutoGameFixes** is enabled (on by default). Street
  Fighter II gets a `16,8,16,8` native-pixel overscan crop hiding the 320x240 borders
  around its 288x224 active image, Street Fighter II seeds a 250 ms per-game audio
  playback sync override, and The Eye of Typhoon gets `4,0,9,6` to hide its snow-stage
  stale right/bottom strips; **AutoGameFixes** remains changeable in Settings > Emulation.
- **Library, input, cover, and settings fixes.** Infinite-scroll library with persisted
  grid, list, and coverless-list layouts (`LibraryViewMode`); **Settings > Open Settings
  Folder**; default Enter/Backspace key names
  and legacy profile migration fix Street Fighter II's 3DO **P**/**X** controls; local
  cover images always beat downloaded covers and cover cache stays with the active
  settings profile; Per-Game Settings opens for the selected library game; auto-crop
  remains opt-in and off by default.
- **Review hardening for per-game configs and save states.** Per-game config files
  preserve unknown fields such as `notes`/`titleMatches`, external edits survive unrelated
  global saves, newer-schema files are backed up instead of rewritten, duplicate files
  prefer the canonical filename, and legacy override setters stay synchronized with the
  per-game JSON document. The Eye of Typhoon's snow-stage right-edge overscan was widened
  from 4 to 9 native pixels with seed revision 2 and a narrow migration for untouched
  pre-release seed copies. **Open config file** creates a file for unseeded games,
  settings export/import is self-contained and no longer touches a sibling
  `game-configs` folder, the Compatibility panel uses the configured `recommended`
  section, the Continue shelf and all-games Save Slots view load the exact advertised
  state, portable seed markers and malformed user configs are handled safely, and legacy
  `state slots --game` runs the migration before listing. CLI `settings game` rejects
  unknown options and requires `--all` or a named flag for `clear`, normalizes `gameId`
  in JSON output, `state slots` text output prefixes the game directory when listing
  all games, and Enter/Backspace aliases normalize in preview and conflict checks.
- **Architecture hardening and final review.** The desktop shell is split into cohesive
  domain partials with extracted `DisplayRefreshController`, `LibraryController`,
  `SaveStateController`, `GameSessionController`, `CaptureController`,
  `OverlayController`, `InputController`, `AudioOutputController`, and
  `ViewerSnapshotBroker`; CLI commands are separate command classes; and services accept
  injected `IAppLogger` instances through a lazy process-logger adapter. The post-
  hardening review fixed presentation high-resolution/geometry refresh after state loads,
  machine retuning when reopening or swapping discs, per-game override precedence over
  stored profiles, true-2x flag reconciliation, settings persistence partial-save and
  secret-order behavior, profile import validation/stale-config pruning, exported config
  normalization, legacy seed/override precedence, cleared-override persistence, newer-
  schema preservation, autosave game validation, normalized game IDs, local-cover cache
  invalidation, per-game settings rollback on save failure, legacy BIOS override
  preservation, lazy/fatal logging behavior, GPU renderer/MP4/RetroAchievements/CLI
  logger wiring, capture await-state validation, and library paging reentrancy guards.

Validation: **3,755/3,755 tests** in both Debug and Release, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode 2026.3.2
(0 results), `mkdocs --strict` plus the compatibility-site data check, and desktop
`--smoke-test` (`FRONTEND SMOKE OK 1.27.0`) passed. The five-RID bundle verification
from `bf78635b` (loose `game-configs/*.json` hashes, bundle CLI selftest 15/15, first-run
seeding with SF2 250 ms audio sync, external-edit/seed-revision persistence, Eye of
Typhoon legacy unmarked seed migration to `4,0,9,6`, CLI validation, and legacy
migration) carries forward; the tagged v1.27.0 release workflow publishes the five
bundles, macOS DMG, Windows setup installers, Linux packages, and checksum manifests.

## 1.26.0 - 2026-12-18

**Released:** 2026-12-18

5DO 1.26.0 is the netplay, homebrew-debugging, GPU-recording, and TAS-quality release on
top of 1.25.1. Save-state formats and recorded compatibility baselines are unchanged.

- **Four-player netplay, read-only spectators, and encrypted transport.** Lockstep now
  supports 2-4 players with a host-relayed star, per-player input delays, PBUS slot
  assignment, read-only spectator slots, and host-state re-sync on reconnect. Lobby
  protocol v2 adds host-star rendezvous/relay routing, signed/replay-protected UDP
  control datagrams, and one-time challenge-response TCP relay authentication. Control,
  state, input, hash, and chat traffic use ephemeral P-256 ECDH + HKDF + AES-256-GCM,
  authenticated by the TLS-issued room secret in lobby sessions or a `--netkey <64-hex>`
  pre-shared key for direct-IP sessions; HTTPS/WSS and redirect checks are enforced
  unless `--allow-insecure-lobby` is explicit, and `--plaintext-lan` is the explicit
  encryption opt-out. CLI adds `--players`, `--spectators`, `--spectator`, `--netkey`,
  `--allow-insecure-lobby`, and `--plaintext-lan`. The desktop Netplay dialog remains the
  two-player default path.
- **ARM60 GDB remote stub.** `5do run --gdb <port>` and Settings > Automation host an
  opt-in loopback `gdb-multiarch` Remote Serial Protocol server with ARM60 registers
  (`r0`-`r15`, `cpsr`), CPU-visible memory, execution breakpoints, stepping, continue,
  Ctrl-C interrupt, detach, and a standard `org.gnu.gdb.arm.core` description. While
  attached, run-ahead is disabled and the interpreter path prevents JIT blocks from
  skipping breakpoints. Settings schema 17 adds the stub switch and port.
- **GPU zero-copy MP4 recording.** Windows Direct3D 11 can render offscreen frames into
  a six-slot GPU texture ring and submit DXGI surfaces to a Media Foundation hardware
  H.264 encoder (NVENC/QSV/AMF) with no per-frame CPU readback or raw-video pipe. Opt in
  with `--record-backend gpu` or Settings > Video > Recording > MP4 backend (schema 18);
  software codecs, unavailable encoders, and non-Windows hosts fall back automatically to
  FFmpeg, and FFmpeg remains required for AAC muxing. Per-recording submit/encode/drop
  and queue statistics appear in logs and CLI text/JSON.
- **TAS movie quality pass.** Movie and timeline edits patch only the button bytes of
  existing controller records, preserving PBUS chain packets and peripheral records,
  and reject non-empty edits to slots without a controller record. Pointer-device
  timeline entries are rejected explicitly. Desktop playback verifies at the exact
  recorded frame boundary, reports missing completion evidence, and warns on mismatched
  disc/BIOS metadata.
- **Netplay and logging hardening.** Join frame accounting after reconnect now rebases on
  the host state frame, multi-player chat is re-sequenced by the host to avoid leaf
  sequence collisions, malformed read-only spectator traffic cannot terminate the
  players' session, unauthenticated lobby punch datagrams cannot create or replace peer
  mappings, and control-channel state exchange is bounded by the reconnect timeout.
  Handled fallback/environmental warnings across the host, desktop, and CLI no longer
  file bug reports while remaining in local logs.

Validation: **3,460/3,460 tests**, Release build, format, InspectCode clean,
`mkdocs --strict`, desktop smoke, and the CI/release workflows passed.

## 1.25.1 - 2026-12-16

**Released:** 2026-12-16

5DO 1.25.1 is a deep-review bug-fix and packaging release on top of 1.25.0.
Save-state formats and the recorded compatibility baselines are unchanged; it fixes data
safety, emulation, audio, frontend lifecycle, input, networking, and packaging defects
found in a full codebase review.

- **Windows setup installers are now published.** Unsigned Inno Setup installers for x64
  and arm64 (`5do-1.25.1-win-x64-setup.exe`, `5do-1.25.1-win-arm64-setup.exe`) join the
  portable ZIPs and Linux packages on the release page. The installer backs up existing
  `.iso`/`.cue`/`.chd`/`.bin`/`.m3u` associations and restores them on uninstall only when
  5DO still owns them. Installed copies carry a `.5do-install` marker, so the in-app
  updater downloads the latest setup installer instead of overwriting an Inno-managed
  directory like a portable ZIP. Setup builds now require PowerShell 7 and Inno Setup
  6.3+, derive their version from `PACKAGE.txt`, and the Windows CI smoke test seeds and
  verifies association restoration.
- **Data-safety fixes.** Orphan/per-game cleanup only removes files with clear 5DO
  provenance, so unrelated personal files in shared folders such as Pictures are never
  deleted. Corrupt or unreadable settings files no longer clear stored secure
  RetroAchievements tokens/API keys on the next save, JSON `null` roots and malformed game
  profiles are rejected consistently, case-insensitive duplicate library-state keys load
  without throwing, and the ODE virtual-disc root rejects symlink/reparse-point escapes.
- **Emulation correctness.** Fixed VDLP high-resolution VRAM address wrapping and
  out-of-bounds reads; arbitrary CEL read modulo; CEL cycle bounds and retained-state reset;
  JIT high-resolution mirroring bypass and soft-reset CPSR synchronization; RAM write
  observer ordering/duplication; CD-DA save-state sector reload and range validation;
  state-inspector length overflow and memory-state size checks; BIOS size pre-checks;
  archived CUE BOM/MSF handling; rcheevos fixed-point/legacy parsing; OpenGL FSR texture
  limits and initialization cleanup; and OpenAL buffer upload/queue error handling.
- **Networking, IPC, and CLI.** Lobby/direct UDP transports validate packet sources and
  clean up failed binds; RetroAchievements handles non-object JSON, exact leaderboard
  score removal, and queue persistence failures; IPC handles null commands, faults
  desynchronized client connections after timeouts, and uses unique atomic token temp
  files; CLI missing option values and `fs extract` containment are hardened.
- **Frontend reliability.** Fixed the hosted-netplay stop UI deadlock, netplay pause
  recovery, audio wrapper application/device-disable races, effective per-game input
  devices, transactional per-game settings validation and override clearing, profile
  override shadowing, settings global-input overwrite, IPC token rotation during
  validation, per-game NVRAM/region resolution, patch-set hash preservation on save/load,
  CPU fallback presentation/cadence, OpenGL surface reattachment, renderer resizing and
  invalidation, update/FFmpeg dialog cancellation, save-slot error reporting, and bound
  tooltip localization.
- **Included post-1.25.0 features.** Per-game overscan crop overrides, right-click
  **Per-Game Settings...** / **Game Details...** library menus, and the left/right/bottom
  Eye of Typhoon overscan recommendation remain included.

Validation: **3,396/3,396 tests**, Release build, format, InspectCode clean,
`mkdocs --strict`, desktop smoke, and local Windows setup install/association
restore/uninstall checks.

## 1.25.0 - 2026-12-15

**Released:** 2026-12-15

5DO 1.25.0 adds stable per-device controller mapping with a guided Detect and map
wizard, live OpenAL endpoint hot-plug and Bluetooth reconnect recovery, curated
per-game compatibility recommendations, an arbitrary-CEL performance fast path, and
older-Windows Direct3D 11 shader compatibility. Deterministic emulation, save states,
and frame/audio hashes stay unchanged.

- **Per-device controller mapping.** **Settings > Input Bindings > Gamepad** now has a
  Device selector, player assignment, per-device binding overrides, and a
  **Detect and map...** wizard with Skip/cancel and Remove profile actions. Device IDs
  are stable and backend-scoped (`xinput:slotN`, `dinput:<guid>`,
  `evdev:bus:vendor:product:version:discriminator`, `iokit:...`), so a pad keeps its
  3DO port and mapping when hot-plug order changes. Devices without a profile use the
  global player bindings; a device profile can inherit, override, or clear its map.
  Profiles round-trip through global, named, exported, and per-game input profiles;
  settings schema 16 migrates older files with an empty device map.
- **Live audio endpoint recovery.** Live OpenAL output detects endpoint disconnects
  (`ALC_EXT_disconnect`), Windows default playback changes (Core Audio endpoint query),
  and queue/source failures, then reopens the device in place without resetting the
  machine, DSP state, save states, recordings, or frame/audio hashes. Missing endpoints
  wait and start when they appear; an explicit `--audio-device`/Settings selection falls
  back to the system default with an OSD/log notice and returns when available. Windows
  x64 validation moved audio between JBL DUET NC Bluetooth headphones and NVIDIA HDMI
  with 0 drops/underruns, recovered an audio-service disconnect in ~0.54 s, and matched
  null-audio hashes across the change.
- **Curated compatibility recommendations.** AutoBahn Tokio (retail and demo) now
  recommends ARM60 datasheet timing plus CEL Opera busy timing, and The Eye of Typhoon
  variants recommend a 4-pixel left/bottom overscan crop. Recommendations apply
  automatically when automatic game fixes are on and no per-game profile exists; cold
  starts retune once the disc game ID is known, and high-resolution presentation scales
  the crop correctly. **Disc > Compatibility...** shows and persists them.
- **Faster CEL-heavy scenes.** Minified arbitrary CELs predecode their raw pixels once
  and skip degenerate subpixel quads without changing frame hashes; per-CEL temporary
  allocation is removed from the fast path. The AutoBahn Tokio 160-frame headless segment
  drops from ~7.40 s to ~6.05-6.35 s and the desktop attract scene rises from ~15-20 fps
  to ~23-26 fps on the test host.
- **Older Windows Direct3D 11 support.** Pixel shaders use explicit-LOD
  `SampleLevel(..., 0.0)` sampling so older D3DCompiler builds compile `Scale.frag`
  instead of failing with X4014 and falling back to OpenGL. Handled Direct3D 11
  fallback and disc-read warnings no longer file bug reports.
- **Screenshot and ODE hardening.** Repeated screenshots at the same frame use
  millisecond timestamps plus a collision suffix instead of overwriting earlier files.
  The ODE virtual-disc homebrew browse/launch acceptance (`SYS-31`) is complete with the
  status-only `PollStatus` fix and CLI cold-reset DRAM clearing.
- **Dependencies.** Avalonia 12.2.2, Vortice 3.9.0, CHDSharp 1.7.5, MDSSharp 1.3.2, and
  Meziantou.Analyzer 3.0.357.

Validation on the merged master: **3,372/3,372 tests**, Release build, format,
InspectCode clean, `mkdocs --strict`, and the desktop smoke marker.

## 1.24.0 - 2026-12-13

**Released:** 2026-12-13

5DO 1.24.0 adds verified unsigned automatic updates with rollback, the read-only hardware
inspector and diagnostics attachment, the visual patch creator, safe per-game settings,
the reorganized desktop menus, and macOS Vulkan/App Nap plus save-slot/startup hardening.
The 1.23.0 runtime patches, recording controls, per-game notes, IPC socket, and CEL
profiling remain included.

- **Hardware inspector.** **Tools > Hardware Inspector...** shows the live ARM60 registers,
  CPSR/mode, CLIO timers and FIQ reasons, MADAM CEL/DMA/PLUT/PBUS, SPORT, DSP, CD-ROM, and
  memory map without writing machine state. Pause/resume, frame-step, JSON plus frame-PNG
  snapshots, and a diagnostics bundle that includes `hardware.json` are available.
  `run --hardware-dump` and `diagnostics bundle --hardware` provide the headless path.
- **Automatic updates.** The update dialog can download the matching platform bundle
  over HTTPS, verify it against the release `SHA256SUMS.txt`, close and update the build files,
  restart, and roll back if the new process fails. Windows portable ZIP, Linux
  AppImage/tarball, and macOS DMG are covered; package-manager and read-only installs fall
  back to the release page. CLI `update download` and `update install --yes` provide the
  same flow. See [`Updates.md`](Updates.md).
- **Desktop menus reorganized.** The menu bar is now **File**, **Disc**, **Emulation**,
  **Netplay**, **Tools**, **View**, **Settings**, and **Help**. File keeps the boot, BIOS,
  folder, and exit actions; disc inspection and patching live under **Disc**; cheat,
  memory, screenshot, recording, and movie tools live under **Tools**; BIOS/NVRAM
  management lives under **Settings > System**; and display options live under **View**.
  Existing actions and shortcuts are unchanged.
- **Visual patch creator.** The Game Patches window adds **New Patch...**, **Edit...**,
  **Validate**, **Export...**, and **Import...**. Create a disc patch from an IPS/BPS/
  xdelta3 file or a RAM code (`address=hexbytes`); RAM entries are written once after the
  BIOS/disc load and are included in the patch-set hash.
- **Per-game settings page.** **Disc > Per-Game Settings...** overrides renderer, output
  resolution, filter, aspect, vsync, audio device, volume, and input devices without
  changing global settings. Clearing restores the global value; settings schema 15 stores
  `GameOverrides`. The same fields are available through
  `5do settings game show|set|clear`.

## 1.23.0 — 2026-12-12

**Released:** 2026-12-12

5DO 1.23.0 adds runtime game patches, configurable MP4/GIF recording, private per-game
notes, the opt-in local IPC control socket, and CEL profiling with a documented GPU CEL
deferral. The merged 1.22.0 maintenance set remains included.

- **CEL profiling and the GPU CEL deferral.** `run --cel-profile` reports CEL command
  counts and rasterizer time in text or JSON. The `VID-21` probe measured a title-dependent
  0.25-34% CPU CEL share (Road Rash gameplay is the high case) and deferred full GPU CEL
  rasterization for the current architecture; the software rasterizer stays the accuracy
  oracle.
- **Local IPC control socket.** An opt-in named-pipe/Unix-socket server lets Stream Deck,
  OBS, and scripts query status, game, frame, fps, and paused state, and control
  start/stop/pause/resume, save/load slots, screenshots, and cheat toggles. Requests use
  newline-delimited JSON and a 256-bit token in `ipc/control.token`; there is no TCP
  listener. **Settings > Automation** enables the socket and rotates the token, and
  `5do ipc` adds the client plus `info`, `token`, and `call`. Patch commands list and
  toggle the game-patch documents; a toggle applies on the next disc boot.
- **Runtime game patches.** **File > Game Patches...** imports IPS, BPS, and xdelta3
  files into a per-game `patches/<gameId>.json` document and applies them in memory at
  boot, keeping one clean image. Entries support groups, authors, notes, ordering, and
  SHA-256 verification; a **Patched** library badge and Game Details row show the state.
  The CLI adds `patch list|enable|disable|remove|import|inspect|scan|verify` and
  `run --patch`. The stable patch-set hash is recorded in save states (format v4) and
  movie headers, included in the netplay content fingerprint, and suspends
  RetroAchievements hardcore for the session. Current runtime sources are single-track
  ISO/IMG; other containers need conversion first.
- **Recording settings.** Settings > Video > Recording chooses the MP4 encoder (Auto,
  libx264, NVENC, Quick Sync, AMF, VideoToolbox, MPEG-4), an optional average bitrate,
  the output size (native, 640x480, 960x720, or 1440x1080), and the capture frame rate
  (source or 10-60 fps), plus the GIF frame rate. Encoder selection reads FFmpeg's
  capability list and rejects a missing explicit codec with a typed error. Settings
  persist in schema 14, and `5do run` adds `--record-codec`, `--record-bitrate`,
  `--record-resolution`, `--record-mp4-fps`, and `--record-gif-fps` with effective values
  in text and JSON.
- **Per-game data cleanup and disk usage.** **Manage Game Data...** shows the size of
  save states, screenshots, recordings, cheats, patch files/profile, cover, and metadata,
  with scoped deletion, open-folder actions, and a dry-run-first orphan scan. The CLI adds
  `library data --game` and `library clean --dry-run/--confirm`; user-owned files outside
  the managed folders and the shared cover cache are refused.
- **Private per-game notes.** Game Details and Game Metadata add a private `Notes` field
  stored in `library-state.json` version 3, with an in-place upgrade from versions 1 and 2.
  Notes appear in the library tooltip, are matched by library search, and are editable
  from the CLI with `library note --set/--clear/--query`. Provider/offline metadata and
  user notes stay separate.
- **Library completion and the Continue shelf.** A per-game completion state
  (`Unset`, `Playing`, `Completed`, `Abandoned`) and completion date live in
  `library-state.json` version 2, with an in-place version 1 upgrade. The library adds
  completion badges, filters, and a Completion sort; Game Details edits the state; and
  the **Continue** shelf boots the most recently played game with its newest manual slot
  or the rolling autosave. `5do library completion` lists and sets the same state.
- **Library compatibility badges.** The embedded catalog grade is projected into the
  library as Playable, Unplayable, or ungraded, with a badge, filter, sort, search match,
  and `5do library list --compat`. It is display-only and never changes fixes or boot
  behavior.
- **True 2x production completeness.** `--true-2x` samples native-width bitmap/SPORT
  content as an exact 2x view and treats 384/512/640/1024-wide VDL modes as native wide
  fields with vertical line doubling. CPU framebuffer reads return the even-column native
  view. The 377/378 Linux x64 corpus and 50/50 panel preserve native hashes, PC, and
  audio; residual per-title guidance is in `KnownIssues.md`.
- **Turbo/autofire and macros.** Input Bindings gains per-player, per-button turbo
  (2-30 Hz, Hold/Toggle) and macros compiled from frame-stamped recorder scripts. Assists
  persist in global, named, and per-game profiles, are captured by recorded input and
  netplay, and are suppressed in RetroAchievements hardcore mode.
- **ODE virtual-disc desktop root.** Settings > Paths exposes the Opera ODE CD command
  set to the desktop and stores the sandboxed root as `OdeRoot`. A guest `0xC5` launch
  opens the selected ISO/CUE through the normal disc-open path and cold-resets;
  Emulation > Reset ODE session clears the save-state block.
- **xdelta3/VCDIFF and CHD disc patches.** `disc patch` applies IPS, BPS, and xdelta3
  patches with source/target checks and supports CHD sources and outputs through
  extract-patch-re-encode.
- **Pitch-preserving time stretch.** Fast-forward and 0.5x slow motion keep audio
  intelligible through a live WSOLA stage, with a configurable mute threshold; capture,
  emulated PCM, and hashes keep their original samples.
- **Memory viewer and performance overlay.** Emulation > Memory Viewer adds a read-only
  DRAM/VRAM viewer with paging, follow-PC, search, copy, and freeze-as-cheat; the FPS
  overlay adds a rolling frame-time graph and p50/p95/p99/max/dropped statistics. The CLI
  adds `memory read|search`.
- **Netplay QoL and hardening.** In-session chat, fresh-session and reconnect automatic
  delay tuning, a completion handshake that fixes the reconnect finish race, and
  best-effort handling of hard UDP cuts.
- **Flatpak distribution and diagnostics.** Self-hosted OSTree repository export,
  `.flatpakrepo`/`.flatpakref` descriptors, optional signing, a native display-sleep
  helper, and `doctor` sandbox permission reporting.
- **Theme switching fixed.** The dark, light, and high-contrast palettes are selected by
  unique marker keys, the light theme also switches the Fluent control templates, and the
  theme names refresh from the active locale when Settings opens.
- **Post-tag stability fixes.** Netplay now fingerprints the full disc data, maps a user
  Stop Session to a clean stop, and completes the final frame when the completion notice
  arrives first. PAL2 true-2x clipping, memory-viewer range checks, mixed-width CPU frame
  tails, focus-loss turbo toggles, and save-directory/Continue-shelf synchronization are
  fixed as well.

Validation on the merged master: **3,247/3,247 tests**, Release build, format, and
InspectCode clean, `mkdocs --strict`, and the desktop smoke marker.

## 1.22.0 — 2026-12-05

**Released:** 2026-12-05

5DO 1.22.0 is a presentation, library-startup, and maintenance release. VRR presentation
now follows the emulated field rate instead of re-presenting at the monitor's maximum
refresh, the game library opens as a paged grid with a cache-first first page, and two
reported desktop faults are fixed. Emulation behavior and frame hashes are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.22.0-win-x64.zip` |
| Windows on ARM | `5do-1.22.0-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.22.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.22.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.22.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.22.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.22.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.22.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.22.0).

## Highlights

- **VRR follows the emulated field rate.** Adaptive-sync presentation no longer starts a
  compositor animation-frame loop that re-presents the latest frame at the monitor's
  maximum refresh. Each new emulated field is presented once; Vulkan prefers immediate
  presentation over the refresh-locked mailbox mode. A Release fullscreen WGL run
  measured **59.73 Hz** with a 21.90 ms p99 present interval and 2.7 ms mean
  input-to-submit time. Actual VRR engagement still depends on the monitor, driver, and
  desktop, and the OpenGL/Avalonia path remains best-effort.
- **The game library opens as a paged grid.** The first **30** games are shown
  immediately and `Load more` appends up to **100** rows on demand. Cached library
  entries are painted before the folder walk, so later launches show a usable first page
  while the authoritative scan runs. On the real 1,366-image corpus the first page took
  **6 ms**; all 653 deduplicated games loaded through manual pages in **76 ms of page
  work** on a warm cache.
- **BIOS folder opening no longer crashes the welcome guide.** Folder actions now use
  Explorer/open/xdg-open explicitly and report a missing or restricted folder instead of
  raising an unhandled `Win32Exception` (#70891). The BIOS/NVRAM manager, disc browser,
  and profiles folder use the same path.
- **Clearing the cover cache is safe during an active download.** A locked temporary
  `.part` file no longer produces a warning-level bug report; the clear removes what it
  can and leaves the in-use entry for the next attempt (#70885).
- **Expected non-3DO disc errors stay out of bug reports.** Disc Info and Disc Browser
  still explain why an image was rejected, but a normal user-supplied non-3DO image no
  longer files an error report (#70847).
- **Dependency refresh.** Serilog 4.4.2, Serilog.Sinks.Console 6.1.2,
  Serilog.Sinks.File 8.0.0, and xunit.runner.visualstudio 4.0.2, with all lock files
  regenerated.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50
differential oracle panel, and the 375/378 beyond-title playability result are unchanged.

## Validation

- Full Debug and Release suites: **2,740/2,740**.
- `dotnet build 5DO.sln -c Debug`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict`: success.
- Release frontend on the real 1,366-image corpus: first page 30 of 1,366 in 6 ms;
  cold metadata inspection 46.46 s; warm listing 248 ms; all 653 rows in 76 ms of page
  work.
- Release VRR fullscreen WGL: 59.73 Hz, p99 21.90 ms; VRR off: 59.76 Hz, p99 22.89 ms.
- Linux `linuxgpu`: Release `--smoke-test` passed on OpenGL 4.2; a real-CHD functional
  run with 150 linked images completed the first page and `Load more` without errors.
- The tag workflow published 17 assets; all 13 `SHA256SUMS.txt` and 8
  `SHA256SUMS-linux.txt` entries verify with 0 mismatches, and the win-x64 bundle passes
  `selftest` 15/15 and writes `FRONTEND SMOKE OK 1.22.0`.

## Known issues

The 1.21.3 known issues remain; see [KnownIssues.md](KnownIssues.md). The first-ever
library scan still has to inspect every image because no cache exists yet; the cached
first page helps later launches.
