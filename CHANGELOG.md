# Changelog

All notable changes are recorded here. The project is at v1.28.3, the crash-report
maintenance release on top of v1.28.2, the Windows ReShade overlay mouse-input fix
release, which follows v1.28.1, the three-step Escape and crash-report maintenance
release, which follows v1.28.0, the Windows OpenGL presentation, pacing, and maintenance
release, which follows v1.27.0, the per-game configuration, per-game save states, and
audio-sync release, which follows v1.26.0, the four-player encrypted netplay, ARM60 GDB
stub, GPU hardware-encoder recording, and TAS-quality release, which follows v1.25.1,
the deep-review bug-fix and packaging release on top of v1.25.0, the per-device
controller mapping, live audio recovery, and compatibility/performance release, which
follows the v1.24.0 automatic-update, hardware-inspector, visual-patch-creator, and
per-game-settings release, the v1.23.0 runtime-patch, recording, notes, IPC, and
CEL-profiling release, the v1.22.0 VRR and paged library release, the 1.21.3
disc-browser maintenance release, the 1.21.2 archive-scan release, the 1.21.1 desktop
maintenance release, the 1.21.0 desktop lobby, the 1.20.0 VPS/CLI lobby, the 1.19.0
direct-IP netplay, and the 1.18.x MDS/CCD, MP4, interpolation, void-bar, and live-clock
features.

## [Unreleased] - 2027-01-02

Post-v1.28.3 work on `master`: 3DO M2 sibling-core integration and performance
passes, followed by a full-codebase deep review. No release tag has been created for
this section yet; save-state formats and recorded compatibility baselines are unchanged.

### Fixed

- **3DO M2 core deep review.** CDE DMA reset now suppresses a simultaneous start and
  `StartDma` validates/rolls back control, timer, and interrupt state on rejected
  transfers; MPEG-16bpp picture formatting uses two bytes per pixel; Triangle Engine
  text mode reads the master-mode disable bit, constant-W perspective paths require the
  supported range, 16-bit source destination-blend sets the one-bit flag, destination
  alpha state updates before framebuffer clipping, and texture/PIP/MMDMA reads and copies
  wrap at the end of RAM instead of indexing past it.
- **3DO machine/CEL state parsing.** Unknown state sections now obey the
  `Warn`/`Reject` policy independently of their version; unknown `FixMode` bits are
  rejected; CEL pointer registers latch on skipped and invalid CCBs and invalid PLUT
  pointers latch without loading; CD-DA state loading validates against the physical
  audio sector limit.
- **Core runner, rewind, recording, and IPC lifecycle.** `ReplacePbusSource` always
  keeps the latency timestamp wrapper; rewind clamps `PresentedFrames` and targets the
  oldest retained frame for non-positive counts; PAL rewind capacity uses the machine
  frame rate; run-ahead disables itself after a rejected snapshot fallback; MP4
  decimation keeps the first frame and normalizes completion failures while cancellation
  only abandons the wait; IPC request size is checked client-side, cancellation faults
  the connection, disposal no longer races the send semaphore, connect timeouts map to
  `IpcClientException`, and server handler registration cannot race connection cleanup.
- **Netplay and lobby.** Lobby rooms are closed on host failure/exception paths and
  invalid room data; host/join address resolution requires IPv4; the join packet is
  included in host `bytesReceived`, rejection/NACK/delay sends are counted; 3/4-player
  and spectator sessions receive the complete negotiated per-player delay profile before
  the state transfer; high delays (>7 frames) still include the current frame in input
  packets; zero-frame runs keep their previous hashes; the CLI reports its own local
  delay; the desktop join path rejects IPv6 and cleans up failed host lobbies.
- **Storage, BIOS, patches, library, and diagnostics.** Physical Windows TOC parsing
  reads the big-endian SCSI length and ignores trailing bytes; disc extraction
  disambiguates sanitized name collisions and treats reserved base names before the
  first dot; BIOS file sanitization applies the same cross-platform rules plus reserved
  COM/LPT0-9 names and length trimming; BIOS discovery deduplicates trailing separators;
  NVRAM backup names use invariant timestamps; memory patches reject out-of-range RAM
  spans; game patch documents force their stored ID to the file ID and per-game
  enable/remove operations no longer mutate `global.json`; library release-year sorting
  is newest-first with missing years last; `gamedb merge` counts only valid, deduplicated
  inserts/overwrites; diagnostics scrub additional path/credential settings, reject
  non-finite benchmark values, limit case-insensitive searches to text, and validate PNG
  buffer bounds.
- **Achievements, cheats, input, audio, presentation, and platform.** RetroAchievements
  queues validate timestamps and identities, float/recall comparisons match upstream
  semantics (including NaN and negative conversions), escaped rich-presence text,
  cancellation/auth handling, cloned settings, stale-load guarding, queued-versus-
  rejected award reporting, and dirty-state raises were corrected; duplicate cheat names
  are disambiguated and `RamSearch` overflow/empty-scan handling is safe; OpenAL queues
  the full sync silence prefix; DirectInput trigger normalization and axis GUID mapping
  are fixed; manual overscan is clamped and high-resolution crops validate actual scaled
  geometry; state loads reset input/interpolation/crop state and save-slot errors are
  reported; Unix instance locks unlink while still held; IPC Unix bind failures map to
  `IpcEndpointUnavailableException` and fall back to a dedicated owner-only temp
  directory instead of the shared temp root; localization normalizes locale codes once;
  Vulkan FSR updates the reported viewport.
- **Packaging, workflows, and tools.** `release.yml` validates that the tag matches
  `Directory.Build.props` and passes the resolved version to all release jobs; Linux
  packages verify the bundle `PACKAGE.txt` version and use quoted RPM paths; macOS
  packaging adds `--installer-sign-identity`/`MACOS_INSTALLER_SIGN_IDENTITY`, signs the
  `.pkg` with `pkgbuild --sign`, and requires an installer identity for notarization;
  bundle manifests and tarballs use deterministic commit/`SOURCE_DATE_EPOCH` timestamps;
  macOS `Info.plist` declares MDS/MDX/CCD associations; the docs workflow checks
  beyond-title evidence/baselines, the compatibility sweep includes unique-sweep data,
  the differential harness clears stale artifacts before running, and the M2 performance
  plan is in the docs navigation. Generated missing NuGet lock files for
  `FiveDo.Achievements` and `FiveDo.M2.Benchmarks`.

Validation: **4,248/4,248 tests** in both Debug and Release (includes 276 M2 tests),
Debug/Release builds 0 warnings/0 errors, `dotnet restore 5DO.sln --locked-mode` with
clean lock files, `dotnet format --verify-no-changes`, `jb inspectcode --severity=WARNING`
(0 results), compatibility-site/beyond-title data checks, and `mkdocs build --strict`.

## [1.28.3] - 2026-12-27

### Fixed

- **Desktop DirectInput shutdown crash (#71391).** `DirectInputGamepadSource` now stores
  its background enumeration worker only after `Thread.Start()` succeeds, resets the
  running flag on any start failure, and treats an unstarted thread as stopped during
  `Dispose()` instead of calling `Thread.Join` and throwing `ThreadStateException`. A
  worker that is the current thread is still considered running so the native DirectInput
  state stays alive. Added `DirectInputGamepadSourceTests`.
- **CLI hardware dump with trace writers (#71386).** `RunCommand` now detaches all machine
  trace observers (CLIO trace/read/timer writers, CD/register trace, CEL trace, FIQ
  handlers, KPRINT, and the RAM write observer) before closing the trace streams, so
  `--hardware-dump` can read CLIO registers through `HardwareInspectorSnapshot.Capture`
  without writing to a disposed `StreamWriter`. Added a CLI regression test covering the
  combined trace writers and hardware dump.
- **Secure-token process drain stability.** The helper now allows 10 seconds for a child
  process to finish while draining stdout/stderr concurrently, and the regression fixture
  emits fewer lines, avoiding slow-runner timeouts.

### Changed

- **Dependencies.** CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and Roslynator.Analyzers
  5.1.1, with refreshed RID-agnostic lock files.

## [1.28.2] - 2026-12-22

### Fixed

- **ReShade overlay mouse input on the Windows DXGI flip-model OpenGL path (#34).** The
  separate WGL drawable used by a local `opengl32.dll` proxy is now a visible child of
  the Avalonia top-level window, positioned at the game-surface bounds immediately behind
  the DXGI flip-model present window. ReShade routes input by locating its render HWND
  among the top-level window's children with `EnumChildWindows` and converting cursor
  coordinates with `ScreenToClient(renderHwnd)`, so the drawable now covers the real
  surface instead of hiding at `-32000,-32000`; overlay mouse movement, cursor drawing,
  and clicks now work on the default DXGI path as well as `FIVEDO_GL_PRESENT=wgl`. The
  window procedure also uses `DefWindowProcW`, fixing the Unicode caption query.

## [1.28.1] - 2026-12-22

### Changed

- **Three-step Escape shortcut.** The first Escape press exits fullscreen (when active)
  and pauses the game; the second press stops the emulation session and opens the game
  library; the third press closes 5DO. The sequence resets when emulation resumes or
  stops through another action, the quick menu opens, or the window loses focus; Escape
  in the library without the sequence remains inert. README, UserGuide, Configuration,
  DeveloperGuide, and TestCorpus were updated.

### Fixed

- **Save or load state while the core is stopping (#71232).** `SaveStateToCurrentSlot`
  and `LoadSaveSlot` now catch `InvalidOperationException` from `CoreRunner.Invoke` and
  report the failure in the status line and OSD instead of raising an unhandled UI
  exception. The save-slots dialog and IPC save/load paths handle the same condition.
- **Netplay disc hashing failures (#71195).** Netplay disc identity and content
  fingerprint calculation now run through `NetplayDiscIdentity.TryCompute`, which catches
  CHD/sector read errors and shows a Netplay error dialog instead of letting an
  `IOException` escape the join handler.
- **OpenAL fill-thread shutdown warning (#71231).** Confirmed already handled since
  v1.26.0: the defensive warning when the fill thread cannot stop within one second is
  routed through `WithoutBugReport()` and no longer files a crash report; the shutdown
  guard itself is unchanged.

## [1.28.0] - 2026-12-22

### Added

- **Windows native OpenGL child surface and DXGI flip-model presentation (issue #33).**
  The Windows WGL presenter now owns a click-through native child HWND and WGL 3.3
  context instead of rendering inside Avalonia's library window swapchain. When
  `WGL_NV_DX_interop` is available, frames are copied into a shared Direct3D 11 texture
  and presented through a `DXGI_SWAP_EFFECT_FLIP_DISCARD` swapchain (tearing enabled when
  vsync is off, with a point-sampled full-screen D3D11 blit flipping the shared texture
  into the back buffer because the WGL framebuffer is bottom-up); otherwise presentation
  falls back to WGL `SwapBuffers` on the child window. Local `opengl32.dll` injectors
  such as ReShade keep their WGL swap hook via an off-screen visible drawable while the
  processed frame is copied into the flip swapchain, and the library UI prefers ANGLE
  when a local proxy is present. Set
  `FIVEDO_GL_PRESENT=auto|wgl|dxgi` to override the path. `--gl-backend angle` keeps the
  Avalonia ANGLE control. New `GlPresentationOptions`, `WindowsOpenGlPresenter` and the
  related frontend tests cover path selection, proxy detection, and the `--library`
  launch flag; GPU probes and OS-level captures cover parity, resize, fullscreen, and
  DXGI flip-model presentation.
- **`--library` launch flag.** Opens the game library without auto-resuming the configured
  last disc when no explicit disc argument is supplied; an explicit disc argument still
  opens and starts that disc.

### Fixed

- **Presentation cadence and periodic input stalls (issue #33).** `CoreRunner` now submits
  each completed frame before rewind-history/keyframe capture and `FrameCompleted` host
  callbacks on both the normal and run-ahead paths, so variable capture work no longer
  stretches the presentation interval between frames. DirectInput hot-plug re-enumeration
  (every 10 s on Windows) now runs on a background worker and is applied on the next poll
  instead of blocking `GetPbusData` on the emulation thread; this removes the periodic
  ~45-50 ms long frame without changing emulation, input state, or frame hashes.
- **IPC response framing.** The IPC client now reads responses up to the 1 MiB
  `IpcProtocol.MaxResponseBytes` limit instead of applying the 64 KiB request-line limit,
  so valid large responses such as full cheat lists no longer fault the connection.
- **Orphan cheat cleanup.** `library clean` and the data manager now recognize the
  32-character MD5 game-ID cheat filenames written by the application (as well as legacy
  8-character IDs), so stale per-game cheat files are reported and removed.
- **Secure-token process handling.** The external secure-store helper now drains stdout
  and stderr concurrently and enforces its timeout even when the child never closes a
  pipe, avoiding a potential deadlock during token load/save. macOS Keychain load/save/clear
  now use the Security framework directly so the RetroAchievements token is no longer
  placed in `security` process arguments (the CLI fallback remains for hosts where the
  framework binding is unavailable).
- **Tooling resume checks.** `soak-to-docs.py` no longer emits broken image links for
  rows without evidence, and `true2x-sweep.py` records the run mode and requires the
  requested mode's captures before skipping a resumed title.
- **Native OpenGL surface lifecycle.** The Windows OpenGL surface now redraws the latest
  frame after resize, DPI, or fullscreen changes while paused; skips presentation while
  the emulation view is hidden (screenshots still render); validates the WGL context
  version before initializing the renderer; and falls back to Avalonia ANGLE/GLES when
  desktop WGL 3.3 is unavailable under `--gl-backend auto` instead of dropping to the CPU
  presenter. Non-OpenGL backends no longer enter the native WGL surface.
- **Run-ahead, rewind, and core lifecycle.** Run-ahead falls back to the normal frame
  path when an ODE session blocks state capture, `RewindBuffer.ResetHistory` no longer
  throws at startup for ODE sessions, `CoreRunner.Dispose` retries rewind cleanup after
  a timed-out stop, and DirectInput enumeration startup/shutdown and DirectInput object
  access are guarded.
- **GPU renderer robustness.** OpenGL clears its initialized state before re-init; the
  OpenGL, Direct3D 11, and Vulkan renderers preserve a `Resize` made before lazy
  initialization; Vulkan clears destroyed image/buffer handles, destroys the MMPX
  pipeline, releases instance/surface resources on failed initialization, and recreates
  the swapchain/surface on `VK_ERROR_SURFACE_LOST_KHR`; and the Direct3D 11 GPU MP4
  encoder serializes `Complete`/`Dispose` with `Present`.
- **CEL, storage, audio, diagnostics, and packaging review fixes.** MARIA packed-scale
  repeat runs draw every repeated texel; prefetched ISO/IMG sources support in-memory
  game patches; per-game patch entries override duplicate global IDs and a `global`
  target loads its document once; malformed patch entries report verification errors
  instead of throwing; disc preparation cache cleanup never deletes the directory it
  returns; archive CUE probing rejects audio-only layouts and audio sectors in the game-ID
  window; OpenAL failed device switches preserve the fallback session and ring resets are
  synchronized with the producer; the WAV audio tap uses unsigned RIFF sizes and cannot
  stop the audio fill thread; diagnostics settings read failures are fully scrubbed; and
  macOS bundle packaging reports missing Homebrew Vulkan packages cleanly.

### Changed

- **Dependencies.** Updated XenoAtom.ShaderCompiler.Build 1.2.2 to 2.0.0 (BSD-2-Clause),
  CHDSharp 1.7.7 to 1.7.9, mkdocs-material 9.8.2 to 9.8.3, and the pinned GitHub Actions
  (`github/codeql-action` 4.39.7, `actions/upload-pages-artifact` 5.0.1). Refreshed the
  RID-agnostic package lock files for 1.28.0 and removed stale project dependency entries.

## [1.27.0] - 2026-12-20

### Added

- **User-editable per-game config files and loose release seeds.** Per-game settings
  now live as individual JSON files at `<data-directory>/game-configs/<GAMEID>.json`
  instead of inside `settings.json`. Each file holds the game's optional `recommended`
  settings, user `overrides` from **Disc > Per-Game Settings...**/the CLI, an optional
  saved `profile`, an optional per-game `inputProfile` from **Settings > Input
  Bindings...**, and an optional `discPatchProfile`; older `settings.json` per-game maps,
  input profiles, and disc-patch profiles migrate into these files. **Settings > Paths >
  Game configs** shows the current game's file path and opens the folder;
  **Disc > Per-Game Settings...** adds an **Open config file** action, and
  `settings game path --game <id>` prints the resolved path.
  Release bundles ship loose `game-configs/*.json` seed files only for games that need
  special configuration (source: `src/FiveDo.Host/GameConfigs/`) and copy missing seeds
  into the user settings folder on startup without overwriting user edits. Seed files
  and user files carry `seedRevision` plus a recommendation hash so a later release can
  update an untouched bundled recommendation while preserving any user-modified
  recommendation and all other user sections.
  `GameTuningRecommendations` applies the loaded file's `recommended` section when
  **AutoGameFixes** is enabled and the game has no stored profile; overrides and profiles
  always win. The Super Street Fighter II Turbo/X family (`07C32F10`, `5282889F`,
  `CE57F905`, `DBB419FA`, `7340307E`) now also gets an overscan crop of `16,8,16,8`
  native pixels, hiding the black borders around its centered 288x224 active image while
  keeping the synced `FreeDoCompatible` CEL timing.

- **Per-game save states and autosaves.** Numbered save slots and the rolling autosave
  now live under `<save directory>/<GAMEID>/` using the normalized first eight
  characters of the 3DO game ID. Saving, loading, deleting, auto-loading, and slot
  selection are scoped to the current game, and a game's load refuses a state whose
  header belongs to another game. The Continue shelf and Game Details inspect each
  game's directory; the slot window lists only the current game. Legacy flat root slots
  and `autosave/slot-00.*` files are migrated into the matching game directory at startup
  without overwriting existing files. CLI `state slots` lists per-game directories or
  accepts `--game <id>` for one game.

- **Per-game emulation overrides.** **Disc > Per-Game Settings...** and
  `5do settings game show|set|clear` now expose the emulation core and related per-game
  controls in addition to presentation/audio: ARM timing, CLIO timers, CEL timing, CD
  timing, CD speed, CPU clock, video region, memory layout, CPU backend, random seed,
  fix mode, high-resolution/true 2x CEL, deinterlace, Opera DIPIR/soft reset, SWI HLE,
  CD-DA volume/mute, run-ahead, frame delay, VRR, audio sync, active input devices,
  NVRAM storage/version, and BIOS MD5. Explicit overrides win over stored `GameProfiles`
  and recommendations; clearing a field restores the underlying value. Settings JSON
  normalization rejects/repairs invalid emulation values and preserves combined known
  fix masks.

- **Audio playback sync in Emulation settings and per-game overrides.** **Settings >
  Emulation** now exposes the -512..512 ms audio sync control alongside **Settings >
  Audio** (both stay in sync). **Disc > Per-Game Settings...** and `settings game
  set --audio-sync` can apply `AudioSyncMilliseconds` per title above the global default
  and stored `GameProfiles` snapshot: positive values delay audio, negative values advance
  it, and clearing restores the default. Use small values to correct title-specific
  audio/video offsets such as the slight delay in *Street Fighter II*.

- **Infinite-scroll game library and persisted view mode.** The **Load more** footer is
  removed; the library loads the next batch of games automatically as the active grid or
  list scrolls near the bottom. Grid, list, and coverless-list layouts are available, and
  the chosen layout is stored in `settings.json` (`LibraryViewMode`, schema 19, with
  legacy `LibraryGridView` migration) and restored on the next launch. The coverless list
  omits cover thumbnails.
- **Open Settings Folder menu item.** **Settings > Open Settings Folder** opens the active
  5DO data directory (the folder containing `settings.json`) in the system file manager.

### Fixed

- **Deep review fixes after v1.26.0.** Per-game config persistence now tracks loaded
  baselines so ordinary global saves do not overwrite external config edits, preserves
  unknown fields (`notes`, `titleMatches`, future fields), skips malformed files without
  poisoning the recommendation loader in portable mode, stamps portable seed markers,
  backs up and leaves newer-schema files untouched, and prefers the canonical file on
  duplicate game IDs. Legacy override setters (Settings, BIOS manager, compatibility
  apply) update the per-game JSON model instead of being shadowed by stale `GameOverrides`.
  **Open config file** creates a config for unseeded games, profile export/import is
  self-contained, the Compatibility panel honors edited `recommended` sections and
  explicit overrides, legacy migration merges partial overrides and preserves companion
  files, CLI `state slots --game` migrates legacy root slots, and the Save Slots dialog
  can list all games before a disc is opened. Save/autosave checks normalize short/full
  game IDs, per-game saves reject mismatched IDs, and the encrypted multi-peer netplay
  test completes its handshakes deterministically. CLI `settings game` rejects unknown
  options and requires `--all` or a named flag for `clear`, normalizes `gameId` in JSON
  output, `state slots` text output includes the game-scope prefix when listing all
  games, and Enter/Backspace preview/conflict paths normalize key aliases.
- **Built-in per-game configuration wording.** The Emulation setting now reads
  **Apply built-in per-game fixes and configuration automatically**, reflecting 5DO's
  own bundled per-game config files and fix mapping rather than attributing them to 4DO.

- **Default Enter/Backspace keyboard bindings (issue #26).** Player 1's default 3DO
  **P** and **X** bindings stored `Enter` and `Backspace`, but the Avalonia desktop
  shell reports those physical keys as `Return` and `Back`, so the default bindings
  never reached games. Defaults now use the desktop key names, legacy
  `Enter`/`Backspace` profiles and hotkeys migrate on load, and the binding editor
  still displays the friendly `Enter`/`Backspace` labels. *Super Street Fighter
  II Turbo/X* title menus use 3DO **X**, not **P**.
- **Street Fighter II intro audio/video sync.** Curated per-game recommendations now
  select `FreeDoCompatible` CEL timing for `07C32F10`, `5282889F`, `CE57F905`,
  `DBB419FA`, and `7340307E`, preventing `OperaBusy` CEL timing from stretching the
  character intro and title-logo transitions under the Accuracy profile.
- **Local cover images always take priority over downloaded covers.** The configured
  **Settings > Paths > Game covers** folder (exact and fuzzy local matches) and sibling
  images beside a disc are now resolved before any online catalog/database match, and a
  cached download path no longer shadows a local cover. Local cover-directory fuzzy
  matches now beat catalog game-ID/exact matches.
- **Per-profile cover cache.** Downloaded cover images now live under
  `<data-directory>/covers` - the same folder as `settings.json`, including inside a named
  profile - so settings, library state, and cover thumbnails stay together.
- **Per-Game Settings uses the selected library game.** **Disc > Per-Game Settings...**
  now opens for the game selected in the library, falling back to the current disc only
  when no library game is selected.
- **Architecture hardening and post-hardening review.** The desktop shell was split into
  domain partials with extracted display, library, save-state, session, capture, overlay,
  input, audio, and viewer controllers; CLI commands were extracted into dedicated
  command classes; and logging was injected through `IAppLogger` with lazy resolution of
  the configured process logger and Fatal crash severity. The final review fixed
  presentation high-resolution/geometry refresh after state loads, machine retuning on
  disc reopen/swap, per-game override precedence over stored profiles, true-2x flag
  reconciliation, settings persistence partial saves/secret ordering/stale profile
  pruning, profile import validation, exported config normalization, legacy seed/override
  precedence, cleared-override persistence, newer-schema preservation, autosave game-ID
  validation, normalized game IDs, local-cover cache invalidation, per-game settings
  rollback on save failure, legacy BIOS override preservation, GPU/MP4/RetroAchievements/
  CLI logger wiring, capture await-state validation, and library paging reentrancy.

## [1.26.0] - 2026-12-18

### Added

- **GPU zero-copy hardware-encoder recording (`VID-23`).** Windows Direct3D 11 MP4
  recording gains an opt-in GPU backend (`--record-backend gpu`, Settings > Video >
  Recording > MP4 backend, schema 18 `Mp4Backend`). `Direct3D11GpuMp4Encoder` renders
  VDL frames into an offscreen D3D11 texture and submits DXGI surface samples through a
  bounded six-slot ring and worker thread to a Media Foundation hardware H.264 encoder
  (NVENC/QSV/AMF), with no per-frame CPU BGRA assembly or raw-video pipe. The CPU FFmpeg
  path remains the default and automatic fallback; FFmpeg still muxes AAC. Per-recording
  submit/encode/drop/queue statistics are reported in desktop logs/status and CLI
  text/JSON. Windows x64 acceptance matched FFmpeg frame hashes/PCs with 0 drops,
  600-frame native and 300-frame 1440x1080/30 fps runs, submit avg 0.17-0.20 ms, encode
  avg 0.018-0.022 ms, and 62.2 dB average decoded PSNR.
- **TAS movie editing and verification hardening (`UX-50` quality pass).** Movie and
  timeline edits patch only the button bytes of existing controller records, preserving
  PBUS chain packets and peripheral records and rejecting non-empty edits to slots with
  no controller record. Pointer-device timeline entries are rejected, movie completion
  evidence is required for verification, and desktop playback verifies the recorded
  final frame hash/PC/state at the exact frame boundary.

- **Four-player netplay, read-only spectator mode, and encrypted transport (`UX-66`,
  `UX-69`).** Lockstep now supports 2-4 players with a host-relayed star, per-player
  input delays, PBUS slot assignment, spectator streams without input, and host-state
  re-sync on reconnect while keeping two players as the default/fast path. Lobby protocol
  v2 adds player slots 0-3, spectator slots 128-129, host-star UDP rendezvous/relay
  routing, HMAC-signed/replay-protected UDP control datagrams, and one-time
  challenge-response TCP relay authentication (tokens never cross the relay). Netplay
  control/state/input/hash/chat traffic is encrypted end-to-end with P-256 ECDH, HKDF,
  and AES-256-GCM, authenticated by the TLS-issued room secret in lobby sessions or
  optional `--netkey` for direct sessions. Lobby HTTP/WebSocket clients require
  HTTPS/WSS unless `--allow-insecure-lobby` is explicit; `--plaintext-lan` is the
  explicit encryption opt-out. CLI adds `--players`, `--spectators`, `--spectator`,
  `--allow-insecure-lobby`, `--netkey`, and `--plaintext-lan`. Local GameLobby v2
  validation completed a 4-player + spectator Wolfenstein 3D session on direct and
  forced-relay paths with matching hashes; 5DO suite 3,430/3,430 and GameLobby 29/29.
  See [Lobby.md](docs/Lobby.md), [CliReference.md](docs/CliReference.md), and
  [Status.md](docs/Status.md).

- **ARM60 GDB remote stub (`UX-68`).** 5DO can host an opt-in loopback
  (`127.0.0.1`) GDB Remote Serial Protocol server for homebrew development:
  `run --gdb <port>` or **Settings > Automation > Enable local GDB stub (ARM60)**.
  `gdb-multiarch` can inspect/set `r0`-`r15` and `cpsr`, read/write CPU-visible memory,
  set/clear execution breakpoints, single-step, continue, interrupt with Ctrl-C, and
  detach. The stub reports stop reasons, exposes a standard `org.gnu.gdb.arm.core`
  target description for the big-endian ARM60, and falls back to the interpreter / clears
  JIT blocks while breakpoints are active. Settings schema 17 adds `GdbStubEnabled` and
  `GdbStubPort` (default `1234`). Tests: `ArmGdbStubTests`, new
  `AppSettingsStoreTests` coverage, and real `gdb-multiarch` 12.1 acceptance on Jingles
  Defense homebrew with `panafz1.bin`. See [GdbStub.md](GdbStub.md).

### Fixed

- **Run-ahead auto-disable no longer files a bug report.** The automatic fallback after
  repeated frame overruns is a handled performance condition shown in the status/OSD, so
  its warning is logged with `WithoutBugReport()` (issues #71177).
- **Handled fallback and environmental warnings no longer file bug reports.** Run-ahead
  snapshot rejection, invalid fallback NVRAM images, secure-token save failures, audio
  tap/device/shutdown failures, RetroAchievements queue and server conditions, donation
  verification API failures, renderer/device fallbacks, user file/settings/cheat/movie/
  recording/export failures across the desktop shell, and invalid frontend CLI options now
  log with `WithoutBugReport()` while remaining in local logs and UI messages.
- **Netplay reconnect accounting and hardening (`NET-02`).** Join frame accounting now
  rebases onto the authoritative host state frame after reconnect instead of accumulating
  pre-reconnect frames. Multi-player chat is re-sequenced by the host, malformed
  read-only spectator packets cannot fail the players' session, lobby punch datagrams
  cannot create or replace rendezvous-assigned peer mappings, control-channel handshakes
  and state exchange honor the reconnect timeout (including `--reconnect-timeout 0`),
  and CLI `--netkey` direct-IP pre-shared authentication is now implemented and
  validated.

## [1.25.1] - 2026-12-16

### Added

- **Windows setup installers are published.** The unsigned Inno Setup installers for
  Windows x64 and arm64 (`5do-1.25.1-win-x64-setup.exe` and
  `5do-1.25.1-win-arm64-setup.exe`) are built by the release workflow, included in
  `SHA256SUMS.txt` and the release assets, and smoke-tested on Windows x64. The installer
  backs up pre-existing disc/playlist associations and restores them on uninstall only
  when 5DO still owns them; a `.5do-install` marker makes the in-app updater download the
  setup installer instead of applying a portable ZIP overlay to an Inno-managed install.
- **Post-1.25.0 per-game settings and bug fixes.** Per-game overscan crop overrides
  (`GameSettingsOverride.Overscan`, `settings game set|clear --overscan`), right-click
  **Per-Game Settings...** / **Game Details...** library menus, and the left/right/bottom
  Eye of Typhoon crop recommendation are included.

### Changed

- **Packaging and release hardening.** `build-installer.ps1` derives the version from
  `PACKAGE.txt` when `-Version` is omitted, requires `PACKAGE.txt`, searches
  `%LOCALAPPDATA%` for Inno Setup, and packaging scripts declare PowerShell 7.
  `packaging/README.md` now documents self-contained publishing, Inno Setup 6.3+, and
  the setup-installer/updater behavior. `release.yml` includes AppImage `.zsync` files in
  `SHA256SUMS.txt` and self-verifies the generated manifest. The Windows smoke test
  seeds `.iso`/`.m3u` associations and verifies restoration after uninstall.

### Fixed

- **Data safety.** Orphan and per-game cleanup now removes only files with 5DO
  provenance (generated screenshot names/sidecars, timestamped recordings, and 8-hex
  game-ID cheat files), leaving unrelated personal files in shared folders untouched.
  Settings load preserves secure RetroAchievements token/API-key storage when the JSON is
  corrupt or unreadable, rejects `null` roots and invalid profiles through a shared
  `GameProfile.Normalize()`, keeps secure files on save failures where possible, and
  tolerates case-insensitive duplicate library-state keys. The ODE virtual-disc root
  rejects reparse-point/symlink escapes; game patch imports reject malformed expected
  hashes and failed multi-patch applies no longer dispose the caller's clean source.
- **Emulation core.** VDLP high-resolution/scaled/wide line paths wrap VRAM addresses
  correctly and no longer read out of bounds; arbitrary-span CEL reads use the read
  modulo independently from the write modulo; the CEL walker bounds cyclic CCB chains and
  MADAM resets/clears its retained CEL engine on reset/state load; the JIT disables its
  fast RAM path when high-resolution mirroring is active and synchronizes CPSR around
  soft-resetting MMIO stores; RAM write observers run after the store and once per
  access; memory states validate their stored size; CD-DA state load reloads its sector
  buffer and validates offsets/ranges; state inspection rejects overflowing section
  lengths and header allocations; BIOS files are size-checked before reading; archived CUE
  sheets strip UTF-8 BOMs and reject MSF overflow; rcheevos negative fixed formatting and
  legacy value-length checks are corrected; OpenGL FSR checks texture limits and failed
  initialization frees resources; Quartz rejects invalid legacy VDL fractions.
- **Audio, input, and scripting.** OpenAL buffer upload errors and stale `alGetError`
  states no longer corrupt the buffer pool; switching back to a configured device
  validates the candidate before disposing the fallback; audio ring capacity validation
  prevents overflow loops; WAV dispose always closes its stream; input scripts reject
  overflowing hex frames; Lua button parse errors include script context; input profiles
  save through unique temporary files with cleanup.
- **Netplay, IPC, RetroAchievements, and CLI.** Lobby and direct UDP transports validate
  datagram sources and close sockets on bind failure; RA JSON helpers handle non-object
  roots, queue loads quarantine non-object payloads, exact leaderboard score removal is
  used, and queue persistence failures roll back and report false; IPC handles null
  commands, faults poisoned client connections after timeouts/ID mismatches, and uses
  unique token temp files; CLI missing option values fail cleanly and `fs extract`
  containment respects platform comparison and separators; `BiosLibrary.Describe`
  validates sizes before reading.
- **Frontend.** Stopping a hosted netplay session no longer deadlocks the UI thread;
  failed netplay starts resume the runner; audio wrappers are applied on machine creation
  and netplay restore, and disabling audio detaches the sink before disposing the output;
  per-game input devices are applied through the effective settings. Per-game settings
  validate all rows transactionally, load and clear live filter/input override maps, and
  game profiles no longer clear newer explicit overrides. Settings preserve global input
  devices when the per-game checkbox is off, capture current profile controls, and rotate
  the IPC token once only on OK. NVRAM mode/version and region resolution honor per-game
  profiles; patch-set hashes are preserved across all save/load paths; CPU fallback updates
  presentation/cadence and hides the loading overlay; detached OpenGL surfaces reattach;
  Direct3D/Vulkan/OpenGL settings resize/invalidate correctly; update and FFmpeg dialogs
  cancel background work when closed; save-slot callbacks report errors; bound tooltips
  are preserved by localization.

## [1.25.0] - 2026-12-15

### Added

- **Per-device controller mapping (`UX-71`).** Gamepads now have stable backend-scoped
  identities (`xinput:slotN`, `dinput:<guid>`,
  `evdev:<bus>:<vendor>:<product>:<version>:<discriminator>`, `iokit:...`) and
  `InputProfile.DeviceProfiles` stores per-device player assignment and binding
  overrides. Devices without a profile use global player bindings; a profile keeps its
  player and mapping across hot-plug order changes; named, exported, and per-game input
  profiles round-trip device profiles; settings schema 16 migrates older files with an
  empty map. The Input Bindings Gamepad tab adds a Device selector, assigned player,
  **Detect and map...** guided capture with Skip/cancel, and Remove profile.
- **ODE virtual-disc homebrew acceptance (`SYS-31`).** The real 3DO ODE Menu browsed
  and launched a homebrew disc through the guest ODE commands; status-only ODE responses
  now signal `PollStatus` until drained and the CLI launch path clears DRAM before the
  cold reset.

### Changed

- **Dependencies.** Avalonia 12.2.2, Vortice 3.9.0, CHDSharp 1.7.5, MDSSharp 1.3.2, and
  Meziantou.Analyzer 3.0.357, with refreshed lock files.

### Performance

- **Arbitrary-CEL rasterization fast path.** Minified arbitrary CELs now predecode
  bpp 1-8 texels once per CEL and skip degenerate subpixel quads without a PLUT decode
  or quad setup, while preserving the literal SpeedFixes latch from a raw-pixel table.
  The AutoBahn Tokio 160-frame slot-00 segment drops from ~7.40 s to ~6.05-6.35 s
  headless, and the desktop attract scene from ~15-20 fps to ~23-26 fps on the test
  host. Frame hashes are unchanged; the 12,000-frame AutoBahn hash remains
  `0x6166452E` and Wolfenstein 3D's 600-frame hash remains `0x110E7DC5`.
  [KnownIssues.md](docs/KnownIssues.md) records the remaining CPU CEL cost and `VID-21`.

### Fixed

- **Live audio endpoint hot-plug and Bluetooth reconnect recovery (`AUD-03`).** Live
  OpenAL output now detects endpoint disconnects (`ALC_EXT_disconnect`), Windows default
  playback changes (Core Audio endpoint query), and queue/source failures while a game
  runs, then reopens the device without resetting emulation, DSP state, save states,
  recordings, or frame/audio hashes. Missing endpoints wait and start when they appear;
  an explicit `--audio-device`/Settings selection falls back to the default device with
  a notice and switches back when it returns; the desktop shows OSD notices and the CLI
  logs them. See `docs/Audio.md` for the policy and Windows Bluetooth validation.
- **Direct3D 11 shader compilation on older Windows.** `Scale.frag` now uses
  `SampleLevel(..., 0.0)` for its single-mip textures instead of implicit-gradient
  `Sample` calls inside flow control, so Direct3D 11 initializes on Windows 8.1's
  D3DCompiler instead of failing with X4014 and falling back to OpenGL. Handled
  Direct3D 11 fallback warnings are logged without filing bug reports.
- **Disc read errors are handled without bug reports.** Unreadable disc sectors are
  already returned to the guest as drive errors; the warning is now logged with
  `WithoutBugReport` so a damaged or unreadable image does not file a defect.
- **Curated per-game compatibility recommendations.** AutoBahn Tokio (`7DF1AD3E`,
  demo `634269C2`) now recommends ARM60 datasheet timing + CEL Opera busy timing, and
  The Eye of Typhoon (`F172CAB6`, `52B81082`, `11E49BBD`) recommends a 4-left/4-bottom
  native overscan crop. Both apply automatically when `AutoGameFixes` is enabled and
  the title has no per-game profile; **Disc > Compatibility...** shows and persists them.
  Manual and recommended overscan crops are scaled correctly in 640x480 high-resolution
  presentation, and cold starts retune the machine once the disc game ID is known so
  per-game timing reaches the first boot.
- **Repeated screenshots at the same frame.** Screenshot names now include
  millisecond precision and a collision suffix, so pressing the screenshot hotkey or
  toolbar button several times while paused (or after reloading the same save slot) no
  longer overwrites the earlier capture. Use **F12** or the **Shot** toolbar button for
  screenshots; **F8** is **Load State**.

## [1.24.0] - 2026-12-13

### Added

- **Live hardware inspector (`UX-67`).** **Tools > Hardware Inspector...** adds a
  read-only view of ARM60 registers/CPSR/mode, CLIO timers/FIQ reasons/registers, MADAM
  CEL/DMA/PLUT/PBUS state, SPORT, DSP execution and memory hashes, CD-ROM tray/poll/command
  state, and the CPU-visible memory map. Pause/resume and frame-step are available without
  writes or breakpoints; **Save Snapshot...** writes JSON plus a frame PNG, and the normal
  diagnostics bundle now attaches `hardware.json`. CLI `run --hardware-dump` and
  `diagnostics bundle --hardware` expose the same snapshot.
- **Automatic updates (`REL-15`, unsigned phase).** The update dialog can now download
  the matching platform bundle over HTTPS, verify it against the release
  `SHA256SUMS.txt`, stage it, close 5DO, update the build files with a detached helper, restart,
  and roll back if the new process fails to start. Covered: Windows portable ZIP, Linux
  AppImage/tarball, and macOS DMG. Read-only folders and package-manager installs fall
  back to the release page. CLI `update download` and `update install --yes` expose the
  same flow; `update check` remains the default. See `docs/Updates.md` for the trust model.
  Signed manifests and silent/background apply remain behind `UX-16`.

### Fixed

- **Trimmed, bundle, and NativeAOT publishing.** The explicit
  `Microsoft.NET.ILLink.Tasks` 11.0.1 pin re-added with the patch creator overrode the
  SDK-provided 11.0.0 reference and failed every trimmed publish, bundle, and NativeAOT
  restore with NU1009. The SDK reference is restored, so all publish jobs build.
- **Cross-platform update tests.** The update checker accepts an internal platform
  token/extension for deterministic selection, and the installer can stage an explicit
  install strategy, so the update suite no longer assumes Windows on Linux and macOS CI.
- **Per-game aspect, output, and vsync overrides.** `ToRendererSettings` now builds the
  renderer settings from the effective per-game snapshot, so a **Disc > Per-Game
  Settings...** override of aspect, custom aspect, output resolution, or vsync reaches the
  renderer instead of silently using the global value.
- **Malformed per-game and patch documents.** Null `GameOverrides` maps, null override
  values, null patch entries, and null `Games`/`InputDevices` lists are normalized on load
  instead of throwing. Editing a patch entry that already uses order 0 keeps it at the
  front; only new entries receive the next free order.
- **Save Slots initialization crash.** The filter and sort combo boxes can raise
  `SelectionChanged` while `SaveSlotsWindow` is still loading its XAML, before the slot
  manager and named controls are assigned. Refresh and thumbnail updates now wait for
  initialization, so opening **File > Save Slots...** no longer throws a
  `NullReferenceException`.
- **Startup errors for stale native libraries and missing displays.** A mismatched
  `libSkiaSharp` left over from an older extraction and an unreachable X11 display now
  produce an actionable message instead of a fatal crash report. The startup folder is
  included, and the Skia message explains that the complete release archive must be
  extracted into a clean folder.
- **CLI automatic-update safety.** `5do update install --yes` now holds the
  data-directory instance lock and refuses while a 5DO desktop is running, or when
  `FIVEDO_ALLOW_MULTIPLE=1` is set. The helper can no longer copy over a live
  installation; close 5DO and rerun the command.
- **macOS native Vulkan presentation.** `VK_SUBOPTIMAL_KHR` from
  `vkAcquireNextImageKHR` is now accepted as a valid acquire: the frame is presented and
  the swapchain is rebuilt on the next pass instead of failing the native surface and
  falling back to the offscreen presenter. `VK_NOT_READY` skips the frame cleanly.
- **macOS App Nap and core-thread stop timeouts.** The desktop shell holds an
  `NSProcessInfo` activity assertion (`UserInitiatedAllowingIdleSystemSleep |
  LatencyCritical`) while open, so App Nap cannot starve the core thread during reset,
  stop, or shutdown. A stop timeout caused by a blocked disc/audio call is handled
  without filing a bug report.
- **Recording codec errors.** A requested MP4 encoder that the installed FFmpeg does not
  provide is reported as a normal CLI/desktop error; the CLI does not file it as a fatal
  bug report.

### Changed

- Reorganized the desktop menus into **File**, **Disc**, **Emulation**, **Netplay**,
  **Tools**, **View**, **Settings**, and **Help**. File now holds only boot, BIOS,
  folder, and exit actions; disc inspection/patching moved to **Disc**; cheat, memory,
  screenshot, recording, and movie tools moved to **Tools**; BIOS/NVRAM management moved
  under **Settings > System**; and high-resolution/fullscreen display options moved to
  **View**. Every action and shortcut is unchanged.
- **Visual patch creator.** The Game Patches window adds **New Patch...**, **Edit...**,
  **Validate**, **Export...**, and **Import...**. Disc-file entries copy the selected
  IPS/BPS/xdelta3 file into the patch directory; RAM-code entries use
  `address=hexbytes` syntax and are written once after the BIOS/disc load. The patch-set
  hash includes RAM entries while disc-only hashes stay unchanged. The editor validates
  file hashes and source/target hashes against the clean image.
- **Per-game settings page.** **Disc > Per-Game Settings...** and
  `settings game show|set|clear` override renderer, output resolution, filter, aspect,
  vsync, audio device, volume, and input devices without changing global settings.
  Settings schema 15 stores the `GameOverrides` map; clearing restores the global values.

## [1.23.0] - 2026-12-12

### Added

- **CEL profiling and the GPU CEL deferral.** `run --cel-profile` records CEL
  lists, command counts, packed/literal/LR/arbitrary paths, pixels, texels, rasterizer
  time, and the slowest command in text or JSON. The `VID-21` probe used it to measure a
  title-dependent 0.25-34% CPU CEL share (Road Rash gameplay is the high case) and
  deferred GPU CEL rasterization for the current architecture; the software rasterizer
  remains the accuracy oracle. See `docs/GpuCelFeasibility.md`.
- **Runtime game patches.** **File > Game Patches...** imports IPS, BPS, and xdelta3
  files into `patches/<gameId>.json` (plus `global.json`) and applies them in memory at
  boot through a sparse overlay, leaving the clean image untouched. Entries support
  groups, authors, notes, ordering, SHA-256 verification, and source/target chain checks;
  the library and Game Details show a **Patched** badge. CLI `patch
  list|enable|disable|remove|import|inspect|scan|verify` and repeatable `run --patch`
  expose the same documents. Save-state format v4 and movie headers record the stable
  patch-set hash, which is also part of the netplay content fingerprint; a mismatch
  warns on state load, fails movie verification, and rejects netplay. RetroAchievements
  hardcore is suspended for patched sessions. Runtime sources are currently single-track
  ISO/IMG; other containers boot unpatched with a warning. Settings schema 14 adds
  `PatchesDirectory`.
- **Local IPC control socket.** The desktop hosts an opt-in newline-delimited JSON control
  server over a Windows named pipe or a Unix domain socket scoped to the data directory.
  `status`, `game`, `frame`, `fps`, `paused`, `start`/`stop`/`pause`/`resume`,
  `save`/`load`, `screenshot`, `cheats`/`cheat`, and `patches`/`patch` are authenticated
  with a 256-bit `ipc/control.token` compared in constant time. Frames are capped at
  64 KiB in and 1 MiB out, connections close after three failed tokens, and no TCP port is
  opened. **Settings > Automation** enables the socket and rotates the token; desktop
  `--ipc`/`--no-ipc` override the setting for one launch; `5do ipc` provides the client
  plus `info`, `token`, and `call`. Patch commands list and toggle the UX-51 patch
  documents; a toggle applies on the next disc boot. Settings schema 14 adds
  `IpcControlEnabled`.
  Framing, authentication, concurrency, typed-error, and CLI tests pass, and the protocol
  is documented in `docs/IpcControl.md` for Stream Deck/OBS/scripts.
- **Per-game data cleanup and disk usage.** **Manage Game Data...** in Game Details and
  **File** shows the size of a game's save states, screenshots, recordings, cheats, patch
  files/profile, cover, and metadata, with scoped deletion, open-folder actions, and a
  dry-run-first orphan scan. `5do library data --game` and `5do library clean
  --dry-run/--confirm` expose the same inventory. Patch files, patched images, and covers
  outside the managed folders are refused, and the shared online cover cache is never
  treated as one game's orphan.
- **Private per-game notes.** `library-state.json` version 3 stores a trimmed user note
  per game, editable in **Game Details > Notes** and **Game Metadata > Notes**, visible in
  the library tooltip, matched by library search, and exposed through `5do library note`
  (`--set`, `--clear`, `--query`, `--state`). Versions 1 and 2 upgrade in place; provider
  metadata and user notes stay separate.
- **Completion tracking and the Continue shelf.** `library-state.json` records a
  per-game completion status (`Unset`, `Playing`, `Completed`, `Abandoned`) and the
  completion date, with an in-place upgrade from version 1 and a safe fallback for
  unknown values. The library adds completion badges, Playing/Completed/Abandoned
  filters, and a Completion sort; **Game Details > Library > Completion** edits the
  status. The **Continue** shelf boots the most recently played game with its newest
  manual slot or the rolling autosave in one action. `5do library completion` lists or
  sets the same state, including `--json`.
- **True 2x production completeness.** `--true-2x` now samples native-width bitmap/SPORT
  content as an exact 2x view and treats 384/512/640/1024-wide VDL modes as native wide
  fields with vertical line doubling, removing the old 1280-wide left-half crop. CPU
  framebuffer reads return the even-column native view, and the CLI reports VDL/Sport/VRAM
  diagnostics. Paired native/true-2x evidence covers the 378-title corpus and 50-title
  panel; native hashes/PC/audio are unchanged.
- **ODE virtual-disc desktop root.** **Settings > Paths > ODE virtual disc root** exposes
  the Opera ODE CD command set to the desktop and stores the folder as `OdeRoot` (settings
  schema 13). A guest `0xC5` launch pauses, opens the selected ISO/CUE through the normal
  disc-open path with a cold reset, and resumes; **Emulation > Reset ODE session** clears
  the Opera-style save-state block. Paths are sandboxed to the configured tree.
- **Turbo/autofire and macros.** Input Bindings gains per-player, per-button turbo
  (2-30 Hz, Hold/Toggle) and macros compiled from frame-stamped recorder scripts and
  replayed on the trigger's rising edge at frame boundaries. Bindings persist in global,
  named, and per-game profiles; rewinding or loading a state clears host pulse/toggle/macro
  state, RetroAchievements hardcore suppresses assists, and run-ahead is disabled while
  assist bindings exist.
- **Recording settings.** Settings > Video > Recording now selects the MP4 encoder
  (Auto, libx264, NVENC, Quick Sync, AMF, VideoToolbox, or MPEG-4), an optional average
  bitrate, the output size (native, 640x480, 960x720, or 1440x1080), and the capture frame
  rate (source or 10-60 fps), plus the GIF frame rate. The recorder reads FFmpeg's
  `-encoders` list at start and fails with a typed error when an explicitly requested
  codec is unavailable. Values persist in settings schema 14. `5do run` adds
  `--record-codec`, `--record-bitrate`, `--record-resolution`, `--record-mp4-fps`, and
  `--record-gif-fps`, and both text and JSON report the effective encoder, rate, size, and
  bitrate.
- **RetroAchievements 2.0 complete.** The desktop client now covers badges, the in-game
  unlock overlay, remote leaderboard entries and official page links, opt-in unofficial
  achievements, screenshot-on-unlock, and durable offline unlock/leaderboard queues.
  Bonus/specialty/exclusive subset selection remains blocked by the RetroAchievements API;
  hardcore approval remains external.
- **Reconnect-time automatic delay tuning.** Reconnects reuse the previous handshake RTT
  and can ask for the latency-derived recommendation; the host accepts a higher request up
  to 30 frames. The desktop option is now **Auto-tune input delay**.
- **Fresh-session automatic delay selection.** With auto-tune enabled (the join default),
  the host answers the join request before capturing state, the join measures the
  control-channel RTT, and a `DelayRequest`/`DelayResponse` exchange sets the final input
  lead before the first state transfer. The CLI adds `--auto-delay`/`--no-auto-delay` and
  reports `inputDelay` in JSON.
- **In-session netplay chat.** **Netplay > Chat...** opens a modeless chat window while a
  session runs; incoming lines also appear as OSD toasts. Lines are stripped of control
  characters, capped at 200 UTF-8 bytes, repeated on the UDP path with sequence-based
  duplicate suppression, and bounded on receive. The CLI relays interactive stdin lines
  and prints `[chat]` lines on stderr.
- **Self-hosted Flatpak repository.** `packaging/linux/build-flatpak-repo.sh` exports a
  static OSTree repository, the `.flatpak` bundle, `.flatpakrepo`/`.flatpakref`
  descriptors, and a hosting README. Signing with a GPG key is supported; CI validates
  the exported repository on both architectures.
- **Flatpak sandbox diagnostics.** `5do-cli doctor` reports a **Flatpak sandbox** row with
  network, X11/Wayland, PulseAudio, `devices=all`, home filesystem, and display-sleep
  permissions, plus the display-sleep backend status. CI checks the sandbox permissions
  and runs `doctor --json` inside the installed Flatpak. The Flatpak builds a native
  `libdbus` display-sleep helper, so inhibit does not depend on runtime Python.
- **Latency-aware netplay delay recommendation.** The join handshake RTT now produces
  an advisory input-delay value (`ceil(one-way / field time) + 2`, clamped to 2–30
  frames). The status line shows the negotiated delay and the recommendation, so a
  high-latency session is visible without changing the host-owned delay automatically.
- **In-client leaderboard entries.** The Leaderboards tab now has **View entries**, which
  loads the official top 50 entries with rank, player, formatted score, and submission
  date. Remote entries use a separate securely stored RetroAchievements web API key;
  without one, the dialog explains how to add it.
- **Open official leaderboard pages.** The local Leaderboards tab now has **Open
  leaderboard page**, which launches the selected board's official RetroAchievements
  entry page in the default browser. It uses the configured RetroAchievements host and
  validates the HTTP/HTTPS scheme.
- **Netplay handshake RTT.** The joining peer times the join request/response round trip
  and the status bar shows it as `RTT <n> ms` alongside the quality band, maximum input
  wait, and resend count. Hosts show no RTT value because they do not send a join request.
- **In-game achievement badge overlay.** Unlock notifications now show a larger
  bottom-left overlay with the earned badge, achievement title, and points for four
  seconds instead of only the compact OSD toast. The overlay respects the unlock-toast
  setting and hides when the emulation view is not active.
- **Lobby invite links.** A hosted lobby room now has a **Copy invite** action that
  copies the lobby URL with a `join=CODE` query parameter. The join field accepts either
  the six-character code or the full invite link, adopting the link's lobby URL when it
  differs. Other query parameters are preserved.
- **Netplay quality display.** While a netplay session is active, the status bar shows a
  Good/Fair/Poor band derived from the lockstep maximum input wait and input-resend
  counters, with the max wait and resend count. It hides when the session stops.
- **Optional unofficial achievements.** RetroAchievements settings gain an **Include
  unofficial** option. When enabled, unofficial definitions are activated locally and
  can unlock in the achievements list, but they never enter official totals or the online
  award queue.
- **RetroAchievements leaderboard browser.** The achievements window gains an
  Achievements/Leaderboards tab switch. The Leaderboards tab lists each board for the
  current disc with its description, value format, lower-is-better direction, current
  local attempt value, active/idle/hidden status, and an empty-state message.
- **Offline leaderboard scores.** Hardcore leaderboard submissions that fail with a
  transient error are written to a checksummed, atomic
  `retroachievements-leaderboard-pending.json` queue and retried every 30 seconds, after
  login, and when a direct submission succeeds. The queued score keeps its completion age
  (`o` request parameter), expires after 30 days, and is capped at 500 entries. Pending
  unlock and score counts both appear in the status bar and achievements window.
- **RetroAchievements badge images.** Unlock toasts and the achievements window now show
  the achievement's badge. Images load asynchronously, are cached in memory for the
  process, reject non-HTTP URLs, and stay empty on failure or oversized responses instead
  of interrupting the UI.
- **Screenshot on achievement unlock.** The RetroAchievements window adds an option to
  write a tagged screenshot when an achievement unlocks. The capture uses the active
  presenter, the configured screenshot format, and the normal sidecar metadata, and it
  stays quiet on the OSD so it does not stack extra toasts under the unlock.
- **Interface scale and Deck layout.** Settings > General > Appearance adds a 100–200%
  interface scale. The library, menus, toolbar, status bar, dialogs, and quick menu scale
  together; the emulated video surface stays at native presentation resolution. The scale
  is stored in `settings.json` and applies after restarting 5DO. Steam Deck/gamescope
  sessions also get larger menu, toolbar, chrome, heading, and status text plus a larger
  default library card, beyond the first-run guide.
- **Screen-reader labels and live status.** Every window fills missing automation names
  and help text from its translated labels and tooltips while keeping explicit
  `AutomationProperties` overrides. The library lists and game video expose localized
  names, and the status bar and on-screen notifications are polite live regions, so a
  screen reader announces state changes without stealing focus.
- **Controller-only desktop navigation.** In the library and in dialogs, the gamepad
  D-pad or left stick moves focus, **South** accepts, **East** cancels, and **Start**
  opens the menu. The navigator uses a 0.55 dead zone with an initial repeat delay,
  routes focus to the active modal dialog, and drains emulation hotkeys so a controller
  cannot save, load, or fast-forward while a dialog is focused.
- **Light and high-contrast themes.** Settings > General > Appearance switches between
  the dark default, a light palette, and a high-contrast palette. The change applies
  immediately without restarting and only affects presentation colors; emulation, input,
  audio, save states, and frame hashes are unchanged. The selected theme is stored in
  `settings.json`.
- **RetroAchievements progress in library details.** The details pane can compute the
  3DO hash from the disc image, resolve the RetroAchievements game, and fetch achievement
  and point totals without starting the game or opening a session. It uses the signed-in
  account, respects the hardcore setting, and reports disabled/signed-out/offline states
  inline.
- **Multi-disc set grouping.** The details pane detects sibling discs with matching
  base titles (`Disc 1`, `CD2`, `Disk 3`, `(Disc 1 of 2)`), shows a **Disc Set** selector,
  and can boot either the selected disc or the whole set as an in-memory playlist. The
  existing F3/swap-disc flow then works without writing an M3U file.
- **Game-scoped screenshot gallery.** The library details pane gains **Screenshots**,
  which opens the existing gallery pre-filtered to the selected game. Closing the gallery
  refreshes the screenshot count shown in details.
- **In-app metadata lookup.** The Game Metadata editor gains a catalog URL/path field,
  **Browse...**, and **Look up**. The action searches the existing external metadata
  client/cache, fills the editor fields from the best match, preserves manual media
  attachments, and reports cache/offline warnings without blocking the library.
- **Library collections, hidden games, and random selection.** The game details pane
  gains **Collections**, which opens an organizer for custom collection membership,
  creating collections, and hiding a game from the All/Favorites/Played/Unplayed views.
  A **Hidden** library filter shows hidden games again, collection membership is available
  as a library facet, and **View > Random Game** opens a random game from the current
  filtered library.
- **Library metadata facets.** The library now has a **Filters** dialog for genre,
  publisher, release year, region, and player count. Facets combine with the existing
  search text, favorites/played collection, and sort order; **Clear** removes all facets,
  and the Filters button shows the active count.
- **Library game details.** Selecting a library game and choosing **Details** opens a
  rich pane with cover art, format, game ID, sector count, file size, path, offline
  metadata, play time, last played, launch count, screenshot count, compatibility
  grade/notes/known issues, matching save slots, and manual media. **Play** boots the
  game, **Edit Metadata...** opens the existing editor, **Open Folder** reveals the
  image, and **Open** launches a selected media attachment.
- **Keyboard hotkey remapping UI.** **Configuration > Input Bindings...** now has a
  **Hotkeys** tab that lists every console action (save/load, slots, frame advance,
  rewind, fast-forward, slow motion, pause, reset, fullscreen, screenshot, quick menu,
  disc swap, Gamegun, input display), supports rebind/clear/reset, and reports duplicate
  hotkeys or
  keys that collide with a player binding. Cleared actions are stored as empty keys so
  defaults are not re-added on the next launch. The new non-tooltip labels are localized
  in all nine catalogs.
- **Optional direct gamepad hotkeys.** Each console action can also be bound to a
  physical gamepad control. The backend resolves press/release edges on the emulation
  thread, a hold-style **Fast forward** binding stops on release, and the editor warns
  when a control is already mapped to a player button or another hotkey.
- **Save-slot names and notes.** The slot manager sidecar now stores an optional
  `Name` and `Notes`; the Save Slots window edits both below the thumbnail and prefers
  the custom name in the list. Saving over a slot keeps its details unless changed.
- **Save-slot filtering, search, and sorting.** The Save Slots window can show all
  slots or only the current game's slots, search by slot/game/notes/ID, and sort by
  slot, name, newest save, or frame count.
- **Opt-in newest-manual-slot load on game open.** `AutoLoadLastManualSlot` loads the
  newest manual save whose game ID matches when a disc opens, then suppresses the
  autosave restore for that open. It is off by default and skips hardcore, netplay,
  movie, and automated smoke runs.
- **Window and display quality of life.** The shell remembers the normal window size,
  position, and maximized state, can start in fullscreen, and can pin fullscreen to a
  monitor. Off-screen saved positions are ignored and centered.
- **Privacy settings.** Settings > Privacy controls automatic bug reports and launch
  statistics (read at startup; environment variables and automated runs still override
  them) and can clear the saved RetroAchievements token. Privacy.md and UserGuide now
  document the exact payloads and recipients.
- **Gamepad dead zone, trigger threshold, and stick response.** The Input Bindings
  Gamepad tab can tune the analog stick dead zone, trigger press threshold, and stick
  response exponent. All three are persisted in the input profile and honored by the
  mapper, hotkey router, and live preview.
- **Screenshot tags and notes.** The screenshot sidecar stores optional `Tags` and
  `Notes`; the gallery edits both for one selected screenshot and preserves them when
  exporting the image.
- **Screenshot format and file copy.** New captures can be saved as lossless PNG or as
  smaller JPEG/WebP images. The gallery can copy a screenshot file for pasting into
  Explorer or another app, and export keeps the image's extension.
- **TAS movie editor for every player.** A player selector switches the button grid,
  the frame list shows which players are pressed, and applying an edit writes only the
  selected player's controller state.
- **Multi-player input recording and timeline.** The input recorder captures every
  active PBUS port and writes players 2-6 with the new `@pN` script token. The Input
  Timeline window and `movie timeline export|set` gain a player selector (`--player
  1-6`), applying a timeline rewrites only the players it contains, and single-player,
  script, and movie behavior is unchanged.
- **Per-game input profiles and binding polish.** The Input Bindings dialog gains
  **Use for this game** to store a per-game keyboard/gamepad/hotkey profile in
  `InputProfiles`, **Set All** and **Clear All** for keyboard bindings, **Clear All** for
  gamepad mappings, and an opt-in **Rumble on gamepad hotkeys** pulse for XInput
  controllers. Opening a disc resolves its per-game profile, and unchecking the scope
  restores the global bindings.
- **Secure RetroAchievements token storage.** The API token is stored through Windows
  DPAPI, the macOS login Keychain, or libsecret instead of plaintext `settings.json`.
  Legacy plaintext tokens are migrated on load and removed from the file; systems without
  a secure backend keep the token in memory only. The Privacy page reports the active
  backend, and **Clear saved token** removes the secure value.
- **In-app compatibility panel.** **File > Compatibility...** shows the embedded
  compatibility grade, playability notes, known issues, and recommended BIOS, region,
  input devices, CEL timing, and fix mode for the current game. **Apply Recommended
  Settings** writes only per-game overrides and keeps explicit user overrides; the data
  is matched by title or disc name and never modifies the source compatibility files.
- **RAM search and freeze.** The Cheats window has a **RAM Search** action and the CLI
  has `cheat search`: a first scan finds an exact 8/16/32-bit value in CPU-visible RAM,
  follow-up scans filter by equal/not-equal/less/greater/changed/unchanged/increased/
  decreased, and a candidate can be copied, added as a normal cheat, or frozen as an
  enabled `write8`/`write16`/`write32` entry. Scan results can be saved with `--out` and
  resumed with `--scan`, and the engine is documented in `docs/Cheats.md`.
- **Disc patch manager.** `disc patch` and **File > Apply Disc Patch...** apply
  user-supplied IPS, BPS, or xdelta3/VCDIFF patches to a new ISO/BIN/IMG image. The source
  is never modified, BPS source/target/patch CRC-32 values are always checked, optional
  SHA-256 source/target checks are available, and the last patch settings are remembered
  per game. xdelta3 supports LZMA/DJW secondary compression and per-window Adler-32;
  `disc patch inspect` reports the format and match status, and CHD sources/outputs use
  extract-patch-re-encode. CRCs, hashes, format limits, and the desktop/CLI flows are
  documented in `docs/DiscPatches.md`.
- **Memory viewer and performance overlay.** **Emulation > Memory Viewer...** adds a
  read-only DRAM/VRAM hex/ASCII viewer with paging, follow-PC, region-relative addresses,
  text/hex/8/16/32-bit search, copy, and add/freeze-as-cheat, plus CLI `memory
  read|search`. The FPS overlay adds a rolling frame-time graph and p50/p95/p99/max/dropped
  statistics, with optional core/GPU/present/audio lines and a zero-allocation steady
  path.
- **Pitch-preserving time stretch.** Fast-forward and 0.5x slow motion keep audio
  intelligible through a live WSOLA stage with a configurable mute threshold. WAV/MP4
  capture, emulated PCM, audio hashes, frame hashes, and save states keep the original
  samples.
- **Library compatibility badges.** The embedded compatibility grade is projected into
  the library as Playable, Unplayable, or ungraded, with a badge, filter, sort, search
  match, and `5do library list --compat`. It is display-only and never changes the game
  database, fixes, or boot behavior.
- **Slow motion.** `T`, **Emulation > Slow Motion**, or the quick menu cycles 0.5x and
  0.25x playback. The core holds each emulated frame across two or four pacer ticks, so
  frames, input packets, save states, and hashes are unchanged. Audio is muted, fast
  forward and slow motion are mutually exclusive, and RetroAchievements hardcore blocks
  slow motion.
- **Privacy payload preview.** Settings > Privacy > **What is sent** expands a
  read-only box with the exact bug-report and launch-statistics POST bodies generated
  from the current build and machine. The bug-report example uses the real environment
  block with a labelled sample warning and exception; the statistics body contains only
  the application id and version.
- **Named input profiles with import/export.** The Input Bindings dialog can save the
  current bindings under a name, load a stored profile, delete one with a two-click
  confirmation, and import/export the same JSON format. Profiles live in
  `<data>/input-profiles`, and names are normalized so a profile cannot escape that
  folder.

### Fixed

- **Netplay final-frame completion.** A peer that receives the remote peer's normal
  completion after applying its final frame now sends its own normal bye. That releases
  the final input and prevents the completion-notice-first race from finishing one frame
  short, including when the held packet is still queued behind the bye.
- **Netplay Stop Session.** A user stop now sends `PeerStopped`, which the remote maps to
  a clean `Completed` state instead of a failure that opened the reconnect flow.
- **Netplay disc fingerprint.** The handshake now includes a full data-sector SHA-256, so
  two patched images that share the first-two-sector game ID are rejected before the
  first differing read instead of desynchronizing mid-session.
- **PAL2 true-2x clip.** A 320-wide field in PAL2 now caps the CEL clip at the active line
  width instead of the 384-pixel region width, preventing writes from wrapping into the
  next scanline pair.
- **Memory viewer ranges.** 16/32-bit reads and freeze-as-cheat refuse a value that
  crosses the end of DRAM into VRAM.
- **Mixed-width CPU frames.** Frame assembly uses each line's width and fills the tail
  with background pixel zero, matching the GPU uploader for screenshots and hashes.
- **Turbo toggles survive focus loss.** Releasing held keys on window deactivation no
  longer clears toggle turbo or aborts a running macro; a full stop or state load still
  resets the runtime assists.
- **Save-directory changes.** Changing the save-state directory recreates the slot and
  autosave managers so quick save/load, Game Details, and the Continue shelf agree; the
  shelf also refreshes after an autosave write.
- **Theme labels.** Theme names are rebuilt from the active locale when Settings opens,
  instead of being frozen at type initialization.
- **Theme switching.** Avalonia materializes the palette `ResourceInclude` entries as
  loaded `ResourceDictionary` objects. `ThemeManager` now identifies them by unique marker
  keys and selects the Fluent Light variant for the light palette, fixing the switch being
  stuck on high contrast.
- **Trimmed frontend startup.** Release bundles use statically referenced dark, light,
  and high-contrast palette dictionaries; `ThemeManager` reorders those existing includes
  instead of creating `ResourceInclude` objects at runtime. The trimmed single-file
  frontend now starts and the smoke marker passes for dark, light, and high-contrast
  settings.
- **Locked CI restores match the pinned SDK.** `global.json` now pins SDK 11.0.100 exactly
  (`rollForward: disable`), and the lock files no longer contain the host-RID or
  `Microsoft.NET.ILLink.Tasks` entries left by local trimmed publishes. Locked restores
  on Windows, Linux, and macOS use the same ILLink version as the build.
- **Linux frontend starts with matching SkiaSharp native assets.** The desktop package now
  references `SkiaSharp.NativeAssets.Linux` 4.159.0, so the bundled `libSkiaSharp.so`
  matches managed SkiaSharp. Avalonia's transitive 3.119.4 Linux asset no longer causes
  the native-version mismatch that stopped the Linux bundle and arm64 runtime smokes.
- **Compatibility catalog accepts Windows paths on Unix.** Disc paths are split on both
  slash styles before the file name is normalized, so compatibility recommendations
  resolve when a Windows-style path is used on Linux or macOS.
- **Named input profiles are case-insensitive on Linux.** Loading, saving, or deleting
  `arcade` now resolves the existing `Arcade.json` instead of reporting it missing or
  creating a duplicate. Save returns the on-disk profile name.
- **Netplay reconnect finish race.** A normal close no longer ends a pending final-frame
  wait. The finishing peer keeps answering resend requests for two seconds, and the other
  peer applies the recovered final frame before completing. Both peers finish the same
  frame count after a reconnect.
- **Netplay hard-cut handling.** UDP send, poll, and receive socket errors are treated as
  packet loss instead of escaping the emulation thread, so the lockstep timeout reaches
  the desktop reconnect flow cleanly.

## [1.22.0] - 2026-12-05

### Changed

- **VRR presentation follows the emulated field rate.** Adaptive sync mode no longer
  starts the compositor animation-frame loop or re-presents the latest frame at the
  monitor's maximum refresh. Each new emulated field is presented once, Vulkan prefers
  immediate presentation over the refresh-locked mailbox mode, and the shell logs a
  measured display cadence plus input-to-submit latency every ten seconds.
- **The game library opens as a paged grid.** The first 30 entries appear immediately,
  `Load more` appends up to 100 rows on demand, and cached entries are painted before the
  background folder walk so large or remote libraries do not leave the window blank.
  The old automatic 100-item background fill is removed.
- **Dependency refresh.** Serilog 4.4.2, Serilog.Sinks.Console 6.1.2,
  Serilog.Sinks.File 8.0.0, and xunit.runner.visualstudio 4.0.2, with every runtime lock
  file regenerated.

### Fixed

- **Welcome guide BIOS folder no longer faults the UI thread.** The Open Folder button
  now starts Explorer/open/xdg-open explicitly and handles a missing or restricted folder
  as a logged, non-fatal error instead of an unhandled `Win32Exception` (#70891).
- **Clearing the cover cache no longer reports a warning while a download is active.**
  The cache clear is best-effort when a temporary `.part` file is locked; it removes what
  it can, leaves the in-use entry for the next clear, and logs the partial result at debug
  level (#70885).
- **Non-3DO images no longer file a bug report from Disc Info or Disc Browser.**
  Selecting a Mega CD/Sega CD ISO or another image without an Opera volume left the
  action with the expected "does not contain a formatted 3DO volume" message but also
  submitted an Error-level bug report (#70847). The message still appears in the status
  line and the local log, and the expected condition is now marked
  `WithoutBugReport()`.

## [1.21.3] - 2026-12-03

### Fixed

- **Disc names with a forward slash parse and browse.** 3DO mastering tools store
  grouping separators inside the 32-byte name field (`hot/cold.cel`,
  `02_mainMenu/100`); these are ordinary files, not directory records. The parser
  rejected every name containing `/` or `\` with "has an invalid name", which made
  Onee-san to Issho! Kise Kae Paradise, 3DO Interactive Sampler CD 4, and the 3DO
  Magazine discs unbrowsable. The slash is kept for display and is sanitized to `_`
  only when extracting to the host file system.
- **Fully filled directory blocks without an end-of-block marker.** A block that ends
  exactly at its unused-offset boundary has no room for the marker; the relative
  next-block link now ends the directory. This blocked the 3DO Game Guru/BladeForce
  hybrids at LBA 4695.
- **Repeated names in one directory are kept.** The Little House, World Cup Golf, and
  Doraemons discs store two records with the same name and different data blocks. The
  browser aborted with "appears more than once"; later copies now get a ` (2)`, ` (3)`
  suffix before the extension, and extraction writes both files instead of overwriting
  one.
- **Deleted directory records are skipped.** Type-0 records no longer abort a mount when
  their name field is empty or misaligned.
- **A lost OpenGL context recovers in place.** A compositor- or driver-initiated context
  loss switched the session to the CPU presenter on the next frame and submitted a bug
  report each time. The surface now stays attached, Avalonia re-creates the context, and
  a two-second watchdog falls back to the CPU presenter only if the context does not
  return. `--gl-probe` fails explicitly if the probe loses its context.

### Changed

- **Dependency refresh.** Avalonia 12.2.1, SkiaSharp 4.159.0, and
  Meziantou.Analyzer 3.0.344.
- Added regression coverage for slash-containing names, full blocks without end
  markers, unknown record types, duplicate names, and duplicate-name extraction.

## [1.21.2] - 2026-11-30

### Fixed

- **Large ZIP/7z disc images no longer exhaust memory during a library scan.** The
  scanner previously opened every archive and decompressed the whole ISO/BIN/CUE+BIN
  payload just to read the game ID. `ArchiveDiscImage.Probe` now reads the sector count
  and game ID from the archive directory, the CUE sheet, and the first two data sectors;
  the full image is decompressed only when the disc is opened for play (#70764-#70770).
- **Archive memory failures are per-file errors.** Full entry reads allocate one
  exact-size buffer instead of a `MemoryStream` plus `ToArray()` copy, and an allocation
  failure becomes an actionable extraction-guidance `DiscImageException` instead of an
  unhandled `OutOfMemoryException` that aborted the scan or the desktop UI.
- **Truncated archive entries are reported clearly.** A declared-size mismatch or a
  short read now names the entry and recommends extracting the image.

### Changed

- Updated the CodeQL Action to 4.39.5 and
  `mkdocs-git-revision-date-localized-plugin` to 1.7.2.
- Added regression coverage for archive metadata probing, probe/open parity for ZIP ISO,
  ZIP CUE+BIN, and 7z CUE+BIN, and proof that probing does not read the whole image.

## [1.21.1] - 2026-11-29

### Fixed

- **Windows DirectInput gamepads.** The DirectInput source looked for the
  `c_dfDIJoystick2` export in `dinput8.dll`, but the DLL exports only
  `DirectInput8Create`, so the backend always fell back to XInput and a DualSense was
  invisible. The source now builds the data format in managed code, sets each axis to
  the -10000..10000 logical range, and detects the classic Xbox or PlayStation axis and
  button order from the rest positions. A USB DualSense was detected and mapped through
  all four face buttons, Create/Options, L3/R3, both sticks, the D-pad, and analog L2/R2.
- **Expected lobby join errors.** Room-not-found, expired, full, content/protocol/
  emulator mismatch, unauthorized, and quota rejections now show actionable desktop
  messages and log at Information instead of creating a bug report (#70741).
- **Large-library selection while loading.** The selected game is restored even when
  it is not in the first 100-item page.

### Changed

- **High-resolution presentation is the desktop default.** New settings enable the
  safe 2x nearest-neighbor 640x480 presentation mode. Existing saved settings keep
  their value, and the CLI remains opt-in through `--high-res`.
- **The emulation-health badge was removed from the status bar.** The status message,
  RetroAchievements, renderer, and FPS labels remain.
- **The lobby server moved to the GameLobby solution.** 5DO keeps its client protocol
  and `FiveDo.LobbyProbe`; the shared server, relays, and admin dashboard now live in
  the separate repository.
- **Faster library startup with large collections.** The first 100 games appear
  immediately, the remaining games are added in 100-item batches, and cover-resolution
  updates items in place instead of rebuilding the whole collection. Measured with 1,366
  images: the first page applies in 10 ms and the full staged list completes in about
  5.7 s, replacing the previous 1,442 ms full-list rebuild.
- Updated Meziantou.Analyzer to 3.0.343 and Serilog to 4.4.1.

## [1.21.0] - 2026-11-28

### Added

- **Desktop lobby netplay.** **Netplay > Host Session...** and **Join Session...** now
  offer **Use the online lobby**. The host creates a room at
  `https://lobby.purelogiccode.com` (or another service), shares the six-character code,
  and chooses automatic punching with relay fallback, forced relay, or direct only. The
  join enters the code. The host closes the room on **Stop Session**, and the dialog
  reconnects through the stored room token after a drop. Desktop automation adds
  `--netplay-lobby <url>`, `--netplay-code-out <path>`, and `--netplay-result <path>`.
- **Lobby session tests.** `LobbyNetplaySession` covers room-id/token parsing for host
  and join and rejects malformed room ids, tokens, and slots; the desktop host and join
  flows were validated against a CLI peer through the public service.

### Fixed

- Malformed lobby room ids, tokens, and slots now surface as a dialog error instead of an
  unhandled exception; closing a host room times out after five seconds when the lobby is
  unreachable.
- macOS bundle hashing retries while the disk image closes, avoiding a rare release
  pipeline failure.

### Tests

- Added regression coverage for the library scan's out-of-range Win32 timestamp path
  (#70641-#70644). The missing-native startup check (#70645, #70646) and the OpenGL FBO
  compositor fallback (#70639) were already present and remain covered.

## [1.20.0] - 2026-11-28

### Added

- **Emulator-agnostic VPS lobby prototype (NET-02).** `src/FiveDo.Lobby` is an
  ASP.NET Core 11 service with room/join codes, WebSocket signaling, per-room TCP control
  relays, UDP rendezvous and NAT punch coordination, and opaque UDP relay fallback.
  `src/FiveDo.Lobby.Protocol` defines the shared contract; `tools/FiveDo.LobbyProbe`
  exercises rooms without an emulator. The 5DO CLI adds `netplay host|join --lobby
  <url>`, `--lobby-relay`, `--lobby-direct`, and `--lobby-timeout`. Windows VPS service
  install/uninstall scripts and the protocol/deployment guide are in `packaging/windows`
  and `docs/Lobby.md`. The public service adds per-IP HTTP rate limits, live-room quotas,
  UDP/TCP relay resource caps, Cloudflare client-IP support and origin-secret locking,
  security headers, request size limits, and a health probe. The public service at
  `https://lobby.purelogiccode.com` was validated end to end on 2026-11-27 (room
  create/join/delete, WebSocket signaling, TCP control relay, and UDP relay); the full
  suite is 2,688/2,688. XGrid integration is documented but intentionally not edited in
  this repository.

## [1.19.0] - 2026-11-27

### Added

- **Direct-IP two-player netplay (NET-01).** **Netplay > Host Session...** and **Join
  Session...** connect two instances without a lobby. The host sends a compressed machine
  state (about 650 KB) and frame hash over TCP; both peers then exchange per-frame PBUS
  input, frame hashes, and cumulative audio hashes over UDP with an eight-entry redundant
  input window and explicit input requests. Reconnect resumes from the host's current
  state. The CLI exposes `5do netplay host|join` with `--port`, `--delay`,
  `--input-script`, `--reconnect-timeout`, and `--json`. A 36,000-frame two-process run
  with different P1/P2 scripts matched the single-machine reference at `0x342EA767`; a
  1,200-frame reconnect test finished with matching `0xA328CCCC` host/join hashes.
  Desktop host and join were each validated against a CLI peer, including a desktop-host
  reconnect at frame 7367; the desktop session step runs from `BeforeFrame` so a skipped
  V1 PBUS read cannot leave the session one frame behind. Pause,
  rewind, fast-forward, state load, frame skip, and run-ahead are disabled during a
  session. There is no authentication, encryption, NAT traversal, or more than two
  players. See `docs/NetplayProbe.md`, `docs/UserGuide.md` §Netplay, and
  `docs/CliReference.md` §12c.

## [1.18.1] - 2026-11-26

### Added

- **Automatic FFmpeg installation.** **Configuration > Install FFmpeg** and
  `5do ffmpeg install` download pinned FFmpeg builds (6.1.1 Windows, 7.0.2 Linux, 6.0
  macOS), verify their SHA-256, mark them executable, test H.264/AAC support, and save
  them beside 5DO when writable (otherwise in the user data `tools/` folder). The MP4
  dialog offers the same download when FFmpeg is missing. FFmpeg is still not bundled or
  redistributed.

## [1.18.0] - 2026-11-26

### Added

- **Alcohol MDS/MDX and CloneCD CCD/IMG/SUB disc images (SYS-29, readers).** The desktop,
  CLI, library, and game database open read-only MDS/MDF/MDX and CCD/IMG/SUB images.
  MDS images that are split, subchannel-bearing, pregap-padded, compressed, or encrypted
  are prepared into a temp CUE cache; malformed descriptors fail with typed errors.
  Synthetic data/audio and malformed-input tests are included. Representative real-image
  boot-hash parity remains open in the plan.
- **MP4 recording through an external FFmpeg (UX-38).** Desktop **File > Record MP4...**
  and CLI `--record-mp4` capture the presented frame and DSP/CD audio mix as H.264/AAC
  with `+faststart`. Low/Medium/High quality is available through `--record-quality` and
  Settings > Video > MP4 quality. FFmpeg is auto-detected from `FIVEDO_FFMPEG`, the
  apphost folder, or `PATH`; it is not bundled. Pause omits the gap, and fast-forward or
  rewind stops the recording before the timelines diverge.
- **High-refresh frame interpolation (VID-22).** Settings > Video blends the two most
  recent completed fields at presentation rates above 60 Hz. It requires a fixed rate
  and is disabled with VRR; endpoint frames, gameplay, audio, save states, and frame
  hashes are unchanged.
- **Patterned GPU void bars (UX-33).** Solid, Checker, Grid, Scanline, FourDO, Bumps, and
  Metal patterns render in the letterbox/pillarbox area on OpenGL, Direct3D 11, and
  Vulkan.
- **Live CPU-clock changes (SYS-25).** `FiveDoMachine.SetArmClock` updates the machine and
  component clocks at the next frame boundary without recreating the machine; save states
  record the active clock.

### Changed

- **License and database record.** The FreeDO modified GNU LGPL is retained as
  non-commercial donationware. The 4DO game database is recorded as a separate GPL-2.0
  data component with the complete text in `docs/GPL-2.0.txt`; official distribution
  channels and Flathub remain not eligible.
- README, installation, status, compatibility, known-issues, release, and wiki documents
  now describe 1.18.0 and the new formats and features.

### Reliability

- MDS/CCD relative paths, stored first-track pregaps, split MDS volumes, companion-data
  cache invalidation, and case-insensitive `.img` lookups are handled correctly.
- MP4 recording keeps frame skip off while saving Settings, starts the encoder inside
  the guarded path, muxes through a sibling temp file, cleans temp files on failure,
  caps the WAV with `--record-frames`, stops on a region change, and treats a zero-frame
  desktop stop as a cancellation.
- Vulkan void patterns are no longer vertically mirrored; the OpenGL void program is
  released; interpolation resets on pause, step, rewind, state load, and disc change;
  outlier submit gaps reset the interval.
- A live CPU-clock change clears rewind history and rescales the Quartz/Clio cycle
  accumulators.

## [1.17.1] - 2026-11-25

### Changed

- **Linux releases no longer publish GPG signatures or a keyring.** The release
  pipeline writes `SHA256SUMS-linux.txt` and `SHA256SUMS.txt` only; detached `.asc`
  files, `5do-archive-keyring.gpg`, the signing secrets, and the AppImage/RPM signing
  options were removed. Release validation is now `sha256sum -c` on the manifests.
  Optional mirror tooling can still sign an operator-owned repository separately.

### Fixed

- **A malformed ZIP no longer aborts the game-library refresh (#70180).**
  SharpCompress can throw `IndexOutOfRangeException` while enumerating a corrupt
  central directory (upstream issue #772). `ArchiveDiscImage` now translates every
  archive parser failure into a `DiscImageException`, and the scanner keeps the file
  as an error entry instead of faulting the parallel refresh.
- **Compositor OpenGL framebuffer failures now fall back to the CPU presenter when
  they surface as unobserved tasks (#70015, #70377).** Avalonia can raise
  `Unable to configure OpenGL FBO` from a render task whose exception is never
  observed. The unobserved-task handler now routes it through the same presenter
  fallback and no longer files a bug report for a handled driver limitation.
- **Stopping emulation waits five seconds and files one report, not two
  (#70299, #70300).** A blocking disc read or audio-driver callback on a slow machine
  can outlast the previous two-second join window. The core runner now logs the
  timeout at Debug and lets the desktop shell report the user-visible failure once.
- **Release review hardening.** The presenter fallback now reports an unhandled
  failure when no desktop app exists, option changes no longer dispose the machine or
  disc while a timed-out core thread can still use them, the library image count only
  counts files that were actually listed, and archive disposal releases its state
  before closing the archive.

## [1.17.0] - 2026-11-22

### Added

- **Rolling autosave and startup resume (UX-37).** The desktop keeps one autosave under
  `<save directory>/autosave/`, written on pause, clean exit, and a configurable interval
  (1-60 minutes, default 5). Numbered manual slots are never touched. On startup the last
  disc reopens and the autosave is restored only when its disc game ID and effective BIOS
  MD5 match; a mismatch is refused with an actionable message. **Emulation > Resume
  Autosave** and **Delete Autosave** expose the same file on demand, and
  `AutoSaveEnabled`/`AutoResumeEnabled` control writing and loading separately.
  RetroAchievements hardcore mode suppresses both. Settings schema version 11 adds
  `AutoSaveEnabled`, `AutoSaveIntervalSeconds`, and `AutoResumeEnabled`.
- **ZIP/7z disc containers (SYS-27).** `ArchiveDiscImage` opens a ZIP or 7z archive that
  contains one ISO/BIN or one CUE+BIN set, with relative CUE file paths and in-memory
  decompression through SharpCompress (1.5 GB per-entry limit). CHD/CDI/NRG, encrypted,
  and multi-volume archives are refused with extraction/decryption guidance. The
  library, drag/drop, recent discs, playlist editor, file pickers, and CLI accept the
  archive path directly. Theme Park from the extracted ISO, a zipped ISO, and a 7z
  CUE+BIN set matched the 600-frame hash `0x110E7DC5` and PC `0x0000596C` byte-for-byte.

## [1.16.1] - 2026-11-21

### Added

- **`disc audio` extracts CD-DA tracks to WAV.** `5do disc audio <disc> --track N
  --out trackN.wav` writes a 44.1 kHz, 16-bit stereo WAV through
  `ITrackedDiscSource.ReadTrackSector`, so a CUE/CHD audio track or a physical optical
  drive can be checked without depending on the FZ-10 BIOS player transport (SYS-01).
  Without `--track`, the first audio track is selected; a data-only disc explains that
  it has no CD-DA tracks.

### Fixed

- **`disc verify` shows progress and handles mixed-mode audio correctly.** A non-JSON
  verification prints the opening path, total sectors, and periodic track/sector/MiB
  progress to stderr, so a slow physical drive no longer looks hung. The verifier now
  compares against `ITrackedDiscSource.TotalSectorCount`, so audio tracks after a data
  volume do not make a healthy disc report short. The local collection's 1,366 CHDs were
  opened and track-probed; 496 unique-title representatives, including all three
  audio-only discs, were fully sector-verified with 0 errors.

### Verified

- **Physical CD-DA on a real drive.** The issue #8 reporter's Red Book audio CD lists
  six audio tracks; `disc audio E:` extracted track 1 as a 164.28 s WAV with peak 31659
  and RMS 7248.66 (0 clipped), confirming the Windows raw-CDDA path. All 672 Redump 3DO
  cue sheets are single-track `MODE1/2352`, so no known retail 3DO game has a CD-DA
  track; a music CD is the correct hardware test.

## [1.16.0] - 2026-11-21

### Added

- **Physical CD-DA.** A host optical drive's table of contents is exposed through
  `ITrackedDiscSource`, so the 3DO CD player and games can list and play Red Book audio
  tracks from a burned mixed-mode CD. Audio frames use `IOCTL_CDROM_RAW_READ` in CDDA
  mode on Windows and `CDROMREADAUDIO` on Linux. `disc tracks` and `disc verify` cover
  the audio tracks too, and a TOC that reports a short lead-out is extended to the
  drive's addressable data length.

### Fixed

- **A host disc read error no longer stops emulation.** Issue #8's CRC report
  (`DiscImageException` at sector 103777) propagated out of the CD-ROM device and faulted
  the core thread with "Emulation fault" and "Core thread stopped". A failed sector is
  now zero-filled, recorded as MEI receive-ECC for the guest's READ_ERROR command, and
  logged (rate-limited per sector), and the transfer continues with the next sector. The
  boot-time volume-header probe is guarded the same way.
- **A failed screenshot write no longer crashes the UI thread.** A `FileNotFoundException`
  from the Pictures path, such as a redirected or unavailable cloud folder, is caught
  and reported as an OSD warning. Native screenshots and save-slot thumbnails share the
  guard.
- **`disc tracks` no longer overflows `dataSize` for large discs.** The byte count is a
  64-bit value, so physical discs and multi-gigabyte images report correctly.

## [1.15.0] - 2026-11-21

### Fixed

- **Physical optical drives are found when Windows cannot mount the disc.** A 3DO disc
  uses a custom filesystem, so Windows may leave the drive without a ready volume or a
  drive letter even though the media is present. **File > Boot Optical Drive...** now
  probes the optical device with `IOCTL_STORAGE_CHECK_VERIFY2` (with a CD-ROM geometry
  fallback), enumerates `\\.\CdRomN` for letterless drives, and accepts the fallback path
  on the command line and in `doctor`. Fixes issue #8.
- **A JIT soft reset no longer loses the reset state.** When a guest store triggered the
  CLIO CSTAT soft-reset path, the JIT block flushed its interrupted PC/CPSR over the
  reset, leaving the CPU at an invalid address. The reset PC/CPSR and `R14_svc` now
  survive the block boundary, and the next instruction executes from address zero.
- **One active joypad no longer forces the daisy-chain PBUS packet.** Disabled ports
  7-8 left at `None` were counted as peripherals, so a single-pad configuration emitted
  the Opera chain instead of the legacy 16-byte packet. The chain is now selected only
  by active ports, and automatic port-count selection ignores trailing `None` slots,
  restoring keyboard and gamepad input in that configuration.
- **The welcome guide is centered and sized for its content.** It now opens on the
  screen instead of centering on a possibly oversized owner, and grows when a discovered
  BIOS adds the extra panel so the BIOS folder is not clipped on a smaller desktop.
- **Arcade CRT Direct3D parity.** The Direct3D 11 scanline and mask strengths now use
  the same clamps as the OpenGL and Vulkan shaders.

### Added

- **Arcade CRT filter.** A stronger old-television/arcade-monitor preset adds thicker
  scanlines, an RGB triad mask, slight phosphor fringing, warm halation, more curvature,
  and a heavier vignette. It is available on OpenGL/GLES, Vulkan, and Direct3D 11, with
  a scanline/mask/vignette fallback in the software presenter. The existing `Crt` filter
  remains the lighter option.
- **Steam Deck first-run BIOS offer and non-Steam setup.** The welcome guide detects
  `SteamDeck`/`SteamOS`/`SteamGamepadUI`/gamescope, switches to a 960x680 layout with
  large buttons, shows the BIOS folder, and offers **Scan** and **Open Folder**.
  [Installation.md](Installation.md) documents Desktop Mode, the BIOS folder, adding the
  AppImage/Flatpak as a non-Steam game, `--fullscreen`, and a trackpad controller layout
  (REL-10).

## [1.14.2] - 2026-11-21

### Fixed

- **AppImage update metadata now targets the next release.** `build-appimage.sh`
  separates the embedded update information from the `.zsync` target URL and validates
  both; CI embeds `gh-releases-zsync|purelogiccode|5DO|latest|5do-*-linux-<arch>.AppImage.zsync`
  and the `.zsync` now points at the versioned AppImage. A local zsync pass from the
  rebuilt 1.14.1 image to a test 1.14.2 image fetched 27 KB over an HTTP Range server and
  matched the target hash (REL-07).
- **Windows bundles now include the MSVC runtime required by OpenAL Soft.**
  `vcruntime140.dll` and `msvcp140.dll` (plus `vcruntime140_1.dll` on x64) are staged
  beside `OpenAL32.dll`, so a clean Windows image no longer needs the Visual C++
  redistributable. `package-bundle.ps1` resolves the target-architecture files and
  rejects missing or wrong-architecture DLLs; `build-bundle.yml` verifies the bundle
  (REL-11).
- **Cover catalog server errors are handled as a failed refresh, not an application
  crash.** Transient HTTP responses now remain `CoverHttpException` subclasses, so the
  retry loop's final failure falls back to the cached catalog (or local covers) instead
  of escaping as "Cover resolution failed unexpectedly" (issues #69954).
- **Expected user conditions no longer file bug reports.** Loading a save state written
  with a different BIOS, disc, machine option, or clock, opting into the experimental
  true 2x CEL mode, and running a partially extracted bundle now log with
  `WithoutBugReport()`. The missing-native startup message also names the application
  folder. The input-device trace is informational (issues #69944-#69950).

### Changed

- **Linux AppImage signatures remain detached.** The release publishes
  `5do-<version>-linux-<arch>.AppImage.asc` and the signed `SHA256SUMS-linux.txt`; CI
  does not embed an AppImage signature, so `--appimage-signature` is not used. The
  corresponding-source, relinking, and replacement notices are unchanged.

## [1.14.1] - 2026-11-20

### Fixed

- **CHD Mode 2 native track sectors are aligned correctly.** `ChdDiscImage.ReadTrackSector`
  now returns the frame from offset zero for 2336-byte Mode 2 and 2324-byte Form 2
  tracks. `ReadSector` still applies the subheader offset to reach the 2048-byte user
  data. This fixes raw-sector consumers, disc-health/DAT hashing, and multi-track audio
  handling for CHD images.
- **Clearing auto-crop no longer leaves stale frame dimensions.** When auto-crop stopped
  cropping or a manual crop was cleared, the cached cropped frame kept its old size and
  could mis-size CPU presentation, screenshot metadata, and mouse pointer mapping. The
  cache is now dropped so those paths follow the live frame dimensions.
- **Malformed persisted data is rejected or normalized instead of crashing.** Settings
  with null collections, invalid enums, or out-of-range presentation values; library,
  disc-health, and update caches with null entries; null BIOS overrides; and null state
  document values are repaired or ignored. Invalid CD-ROM FIFO and track ranges, MADAM
  FSM states, and truncated state sections now raise a clear `InvalidStateException`.
- **Disc and container parsing is stricter.** CDI signatures require at least one track
  and the parser reads exactly the declared session count; NRG ETN2 entries use the
  28-byte layout; CUE/CHD Mode 2 Form Mix tracks use the 2336-byte subheader layout;
  standalone BIN images expose a data track; and the game database accepts `.bin`
  images and single-letter GoodTools region tags.
- **Shutdown and device-loss paths no longer race with live workers.** The OpenAL fill
  thread, RetroAchievements unlock queue, bug-report sink, core thread, and audio
  recorder handoff are left intact when they cannot stop in time instead of disposing
  objects they may still use. Vulkan surface acquisition has a bounded timeout and safe
  resize waits, and Direct3D rejects only device-removal/hang/reset failures.
- **CD-DA keeps advancing while muted.** The CD audio cursor is consumed even at zero
  volume or when muted, so unmuting no longer replays the muted interval or cuts off
  the tail of the track.
- **DirectInput Y axes match the frontend convention.** Left and right stick Y values
  are inverted into the positive-up `GamepadState` axes, and the eight-device PBUS chain
  packet grows to 80 bytes so eight flightsticks fit.

### Changed

- **Persistence writes use unique temporary names and clean up after failures.**
  Settings, save slots, save-slot metadata, screenshots, NVRAM, BIOS, movies, library
  caches, cover metadata, update cache, diagnostics bundles, and achievement queues no
  longer share a fixed `.tmp` name. The final file is replaced atomically and the
  temporary file is removed on both success and failure.
- **The last non-Serilog debug output is gone.** `DisplaySleep` writes its screen-saver
  and PATH fallbacks through Serilog, and previously silent fallback catches in Host,
  Storage, Achievements, Diagnostics, and the frontend now log at `Debug` with the
  exception detail. `FiveDo.Video.Vulkan` references Serilog for the runtime-probe
  fallback.
- **Tooltip coverage now includes content elements, not only controls.**
  `FrontendToolTipTests` parses every `Views/*.axaml` and requires a `ToolTip.Tip` on
  each interactive control plus every `TextBlock` and `Image`, either directly or on an
  ancestor. The remaining input-timeline, health-summary, and RetroAchievements labels
  and headers now carry tooltips, and the English catalog contains the new strings.
- **Visibility is consistent with containing types.** Every `public` method declared by
  an `internal` type that is not an interface implementation, override, or framework
  entry point is now `internal` (128 methods across the Rcheevos port, Host state/cache
  helpers, Storage, and the Avalonia helpers). `Program.BuildAvaloniaApp` remains public
  for the Avalonia designer convention.
- **Presentation and CLI polish.** OpenGL allocates GL 3.3/GLES 3.0-compatible texture
  storage with `TexImage2D`, Direct3D/Vulkan honor fixed output resolutions, Vulkan
  maps bicubic to its shader path, the GPU void color is used for letterboxing, and the
  CLI treats boolean options as flags, reports disc warnings/notes, and releases discs
  and trace writers after a failed run. Language selection honors the first supported
  locale in a `LANGUAGE` priority list.

### Added

- **Bug-report contract tests.** The required environment, error, and exception field
  names and blocks are asserted for every payload, and the sink is covered for rejected
  HTTP responses and transport failures. The suite also covers atomic file writes, 5DO
  state documents, library caches, local cover indexing, and update-cache fallbacks.
- **Regression coverage for native CHD Mode 2 sectors**, including a 2336-byte CUE/CHD
  round trip that compares both the native track sector and the 2048-byte user data.

### Validation

- Full suite **2,534/2,534** passes in Debug; `dotnet build` reports 0 warnings and
  0 errors, `dotnet format --verify-no-changes` passes, `jb inspectcode` at warning
  severity reports no findings, and `dotnet restore --locked-mode` succeeds.
- CI passes on Windows, Linux, and macOS, and the tagged release publishes the five
  bundles plus the signed Linux packages.

## [1.14.0] - 2026-11-20

### Fixed

- **Database input-device defaults now apply in the desktop shell.** The shell passes
  the full 32-character disc MD5, but `ResolveInputDevices` looked it up only as an
  eight-character 4DO ID, so curated `inputDevices` entries were ignored and every port
  stayed a joypad. The lookup now accepts either form. This is what prevented the
  automatic Gamegun profile from reaching the frontend mouse.
- **The legacy gun-only override migration runs once.** Earlier 1.14 builds removed the
  old automatic `1=lightgun` seed on every settings load, which also deleted a gun-only
  layout the user chose deliberately. The migration is now recorded in settings and runs
  only for files that predate it.
- **High-resolution mode no longer corrupts or hangs games.** The legacy `--high-res`
  option is now presentation-only: the guest machine stays at native 320x240 (CEL
  coordinates, VRAM, CPU bitmap reads, and SPORT are unchanged) and the 640x480 frame
  is produced by sampling each native line into a 640-wide line and emitting it twice.
  For 320-wide modes this is a pixel-perfect 2x nearest upscale. It removes the
  left-half 2D CEL cropping, stale bitmap/video planes, bottom-edge rainbow rows, and
  the Road Rash gameplay hang caused by the old FreeDO-style four-plane layout. The
  opt-in `--true-2x` path remains experimental and is available for every title, with
  Jurassic Park Interactive and Family Feud as the visually validated references.
  Verified with 0-pixel differences against 2x native upscales on 20th Century Video
  Almanac, Road Rash, Dragon's Lair, and the Alone in the Dark demo.
- **OpenGL no longer draws rainbow background rows on 480-line frames.** The
  line-parameter texture was allocated and uploaded as four-component `RGBA32UI` while
  `VdlFrameUploader` packs two words per line (`background`, `out-control`). Native
  240-line uploads stayed inside the backing array, but 480-line high-resolution uploads
  read past it, so the bottom rows and every `pixel == 0` background used uninitialized
  memory. The texture is now `RG32UI` with an `RGInteger` upload, matching the two-word
  contract already used by Vulkan (`R32G32_UINT`) and Direct3D (`uint2`). Verified in the
  desktop OpenGL frontend with FSR at 640x480; the bottom bars are black again.

### Changed

- **P pauses and resumes; Space toggles fast-forward.** **P** is now the default Pause
  hotkey, while **Escape** keeps its system pause/quit behavior. **Space** toggles
  fast-forward on or off like RetroArch; **Tab** still holds fast-forward and returns to
  normal speed on release.
- **Retail American Laser Games Gamegun titles keep a joypad on port 1.** Crime Patrol,
  Drug Wars, Mad Dog McCree, Mad Dog II, Space Pirates, The Last Bounty Hunter, Who Shot
  Johnny Rock, and Corpse Killer use `1=joypad,2=lightgun`, so the keyboard/gamepad
  still drive menus and non-lightgun sections while the host mouse aims the Gamegun for
  the shooting galleries. Old auto-seeded gun-only overrides are removed once on upgrade.
  Left click fires, right click is the Gamegun option/start/calibrate button, and middle
  click reloads.
- **Demolition Man starts with the pad, then connects the Gamegun on demand.**
  Demolition Man ignores pad Start/A while a Gamegun is attached during boot and stays
  in its lightgun attract demo. Its default profile is now `1=joypad`; press **F1** or
  use **Quick Menu > Connect Gamegun** after the game is running to attach the Gamegun
  for the shooting-gallery sections. The Quick Menu label reflects whether the gun is
  connected.
- **`Alt+Enter` toggles fullscreen** in addition to `F11`. It is handled before quick-menu
  Enter routing and emulated-pad bindings, and leaves fullscreen on the same shortcut.
- **True 2x CEL mode is unlocked for every title (experimental).** The CLI `--true-2x`
  option, the Settings checkbox, and per-game `TrueHighResolution` no longer fall back
  to native for unvalidated game IDs. Jurassic Park Interactive and Family Feud remain
  the visually validated references; other titles log an experimental warning and may
  misrender bitmap/SPORT or framebuffer-read content. The legacy presentation-only
  `--high-res` mode remains the safe option.

## [1.13.2] - 2026-11-19

### Fixed

- **Movie verification no longer stops one frame early (`SYS-26`).** A frame boundary
  without a V1 input sample made a 600-frame recording store 599 packets, so `movie
  verify` reported `frames 598 != 599` and mismatched hashes. The movie header now
  records the emulated frame span (absent on older movies, which keep the old
  behaviour), playback runs that span, and verification compares it. Playback and
  verification resolve the recorded disc (beside the movie or in the working directory)
  and the BIOS (by MD5 in the default folders), failing with an actionable message
  instead of replaying without them; `movie record --disc` now matches `movie play
  --disc`. A 600-frame disc movie and a 300-frame `--state-in` branch verify with exit
  0.
- **Partial extractions explain themselves (`UX-36`).** The desktop frontend checks for
  `libSkiaSharp` and `libHarfBuzzSharp` before Avalonia starts, then shows a "5DO cannot
  start" message naming the missing files and the extraction steps and exits without a
  fatal crash or a bug report. Issues #69923/#69924 (`SkiaSharp.SKImageInfo` /
  `Dll was not found`) reproduce it and now receive the actionable message.

### Changed

- **CHDSharp 1.7.1** replaces 1.7.0; the central package version and every lock file
  were refreshed, and `dotnet restore --locked-mode` passes.

### Documentation

- ARM64 validation results for the published 1.13.1 assets are recorded in
  [Compatibility.md](docs/Compatibility.md) §10.5–§10.6, with the remaining limits in
  [KnownIssues.md](docs/KnownIssues.md).
- The TAS guide now documents disc/BIOS resolution for playback and verification, and
  the bundle README/troubleshooting explain how to extract the archive.

## [1.13.1] - 2026-11-18

### Changed

- **Linux artifacts say what they are.** The RPM, AppImage, and Flatpak files now carry
  the version and the platform in their names — `5do-1.13.1-1.linux.x86_64.rpm`,
  `5do-1.13.1-linux-x86_64.AppImage`, `5do-1.13.1-linux-x86_64.flatpak` — instead of
  names like `5do-1.13.0-1.x86_64.rpm` and `5do-x86_64.flatpak`. The `.deb` keeps the
  Debian `package_version_arch.deb` convention, and every `.asc`/`.zsync` follows its
  artifact.
- **The release page starts with a download table.** [ReleaseNotes-1.13.1.md](docs/ReleaseNotes-1.13.1.md)
  maps each platform to the one file it needs and marks the `.asc`, `.zsync`, and
  `SHA256SUMS` files as verification support rather than downloads.

### Fixed

- **Linux discovery tested two non-nullable folder paths for null**, kept an unused
  OpenAL device pointer, and passed a redundant alpha argument to the Direct3D clears;
  `jb inspectcode` is clean again.

## [1.13.0] - 2026-11-18

### Added

- **Native macOS Metal surface.** macOS arm64 presents through an `NSView` +
  `CAMetalLayer` surface (`VK_EXT_metal_surface`) instead of reading every frame back.
  The window probe reports 60.1 fps at 1080p FIFO with 0 renderer bytes/frame, live
  resize and fullscreen keep a 4:3 viewport, and a 320x240 Accurate capture matches the
  CPU oracle with 0 different pixels. The 1x presentation matrix (windowed, resize,
  fullscreen, 320x240 capture, 4K offscreen) is validated on a NoMac host; Retina 2x
  stays open because that host only advertises 1:1 display modes.
- **Presentation options from Phoenix and 4DO.** Audio channel swap (live output only,
  also `--audio-swap`), named void patterns 4DO/Bumps/Metal, the void color on the GPU
  presenters, and an emulation-health badge in the status bar. All four are
  presentation-only: frame hashes, audio hashes, and save states are unchanged.
- **Signed Linux releases.** The ed25519 release key (`Pure Logic Code (5DO releases)`,
  fingerprint `E69FF266D1FB01D3411578775C4C1E8EAFD44075`, expires 2029-11-18) signs
  every `.deb`, `.rpm`, AppImage, Flatpak, and portable tarball, plus
  `SHA256SUMS-linux.txt` and the published `5do-archive-keyring.gpg`. CI signs on every
  push so the chain stays covered; `release.yml` publishes it with the tag.
- **Linux arm64 AppImage and x64/arm64 Flatpak bundles.** `linux-packages.yml` now builds
  `5do-aarch64.AppImage` next to the x64 image on the native ARM runner, and
  `build-flatpak.sh` plus `io.github.purelogiccode.FiveDO.yml` produce
  `5do-x86_64.flatpak` and `5do-aarch64.flatpak` from the published self-contained
  apphosts. The Flatpak keeps stripping disabled, exports the desktop entry, MIME type,
  icons, and AppStream metainfo under the app ID, and CI installs each bundle and runs
  `5do-cli selftest --json` inside the sandbox. Every architecture now has the same set
  of Linux artifacts: tarball, `.deb`, `.rpm`, AppImage, and Flatpak.
- **Linux distribution artifacts and signing.** `packaging/linux/` now builds `.deb`
  and `.rpm` packages with AppStream metadata, 256 px icons, translated desktop
  entries, and a corrected self-contained dependency list, plus a portable AppImage
  with zsync update information. `sign-artifacts.sh`, `build-apt-repo.sh`, and
  `build-rpm-repo.sh` add GPG signatures, signed APT `InRelease`/`Release.gpg`, and
  signed RPM `repomd.xml` metadata. `.github/workflows/linux-packages.yml` runs the
  whole set from `release.yml` and validates it with `apt-get update` and
  `apt-get install --download-only 5do`.
- **`docs/LinuxDistribution.md`.** Signing model, key runbook, repository hosting,
  verification commands, the announcement playbook, and the Linux adoption backlog.
- **BIOS auto-discovery.** `bios discover` and the first-run guide now search
  `FIVEDO_BIOS_DIR`, `<data>/bios`, `bios` next to the executable, `~/BIOS`, and
  `<Documents>/BIOS`, classify every image with the existing catalog, and offer the
  best primary with a one-click **Use this BIOS** button. 5DO never downloads a ROM.
- **`5do-cli doctor`.** A read-only host report covering the OS/session (including
  Wayland-only detection), data-folder write access, disk space, OpenGL/Vulkan/OpenAL
  loading, evdev and optical devices, settings access, and BIOS discovery. Supports
  `--json`, `--strict`, and `--folder`.
- **Packager files in the Linux bundle.** The portable tarball now carries
  `packaging/` with the installed desktop entry, MIME definition, AppStream metainfo,
  and both icons, and the bundle gate verifies them. The desktop entry also gains a
  **Play in fullscreen** action for launchers and Steam Deck shortcuts.
- **Automated Linux release packaging.** `linux-packages.yml` builds the `.deb`,
  `.rpm`, and AppImage artifacts, signs them, installs the `.deb` in CI to verify the
  symlinks and desktop integration, runs the CLI self-test and `doctor`, and publishes
  the set as GitHub release assets. Users install the downloaded file directly; no
  package repository is hosted.

### Fixed

- **Linux packages no longer declare a `dotnet-runtime` dependency.** The release
  bundles are self-contained, so the old `dotnet-runtime-11.0` dependency made the
  `.deb`/`.rpm` uninstallable on stock distros. They now require only the X11,
  fontconfig, freetype, glib, and GL libraries the app loads at run time.
- **`application/x-3do-disc` no longer claims every ISO 9660 image.** The MIME magic
  rule matched the shared `CD001` signature at offset 32769 and retyped all ISOs; the
  type is now a subclass of `application/x-cd-image` with extension globs only.
- **The Flatpak manifest failed at `flatpak build-finish`.** `finish-args` rejected the
  `--filesystem=removable-media` nickname, which only exists for `flatpak override`; the
  manifest now grants `/media` and `/run/media`.
- **`flatpak build-bundle` could not find the app ref.** `flatpak-builder` exports to
  `master` by default while the script requested `stable`; the build now passes
  `--default-branch` so both agree.
- **The arm64 AppImage could silently disappear from a release.** The `appimagetool`
  download intermittently fails on the ARM runner and the step exited successfully; it
  now retries five times before warning.
- **The publish job failed before verifying the mirror trees.** It runs on a fresh
  runner and never installed `dpkg-dev`, `apt-utils`, `createrepo-c`, or `rpm`; it does
  now.
- **The documentation build failed on the new screenshots.** Three links used
  `../assets/...`, which escapes `docs_dir`; they are relative to `docs/` now.

### Known limits

- macOS Retina 2x presentation is unvalidated; the NoMac host advertises only 1:1 modes.
- The Linux arm64 AppImage is built and smoke-tested in CI but not run on arm64 Linux
  hardware.
- 5DO publishes GitHub release assets and optional signed mirror tooling; it does not
  host a package repository or a Flathub listing yet.
- The release key is a single sign key stored only as a repository secret; rotation
  publishes a new key and keeps the old keyring available.
- Intel macOS remains unsupported.

## [1.12.0] - 2026-11-17

### Added

- **Self-contained release bundles.** The CLI and desktop apphosts now embed the .NET 11
  runtime; users no longer install a separate runtime. The macOS arm64 bundle also
  bundles the Vulkan loader, MoltenVK, and their Apache-2.0 notices.
- **macOS arm64 GPU presentation through Vulkan/MoltenVK.** The desktop shell maps
  OpenGL/Vulkan/Direct3D selections to the offscreen Vulkan renderer, copies the
  readback into the existing bitmap presenter, and reports `Vulkan (Metal)`. A packaged
  Wolfenstein 3D session ran at 59.8-60.1 fps; all eight filters pass the Vulkan probe
  without fallback; 2,394/2,394 tests pass on macOS arm64.
- **Vulkan portability enumeration and Homebrew loader discovery.** macOS instances
  enable `VK_KHR_portability_enumeration`, and Silk.NET loads
  `/opt/homebrew/lib/libvulkan.1.dylib` when present.
- **macOS validation evidence.** `Compatibility.md` §10.4 records the NoMac host,
  test suite, CLI/frontend smoke, real-game boot, filter matrix, and DMG/PKG/tar.gz
  checks. `ImplementationPlan.md` adds the macOS full-support workstream
  (`PLAT-14`..`PLAT-18`).

### Fixed

- **The OpenGL probe hung on macOS.** Avalonia's macOS backend has no
  `OpenGlControlBase`; the probe now fails immediately and points at `--vk-probe`.
- **macOS selected an unusable OpenGL surface.** OpenGL/Vulkan/Direct3D selections now
  use the offscreen Vulkan presenter, with the CPU presenter as the fallback when
  MoltenVK is absent.
- **The macOS status bar said `(CPU)` for GPU filtering.** It now reports `(GPU)` for
  the Vulkan readback path.
- **Windows builds required the .NET 8 runtime.** `Directory.Build.targets` sets
  `DOTNET_ROLL_FORWARD=Major` for `XenoAtom.ShaderCompiler.Build`, so the .NET 11 SDK
  alone builds the Vulkan shaders; .NET 8 is still preferred when installed.
- **macOS live audio replacement invalidated the new source.** macOS has no
  `ALC_EXT_thread_local_context`; clearing the global context broke a concurrently open
  output. Outputs now share one context per device and clear/destroy it only after the
  last output. All three `FIVEDO_AUDIO_TESTS=1` cases pass on macOS.

### Changed

- **Intel macOS support was dropped.** The release matrix is Windows/Linux x64+arm64
  and macOS arm64; the Intel macOS host used for earlier smoke tests was retired.

### Known limits

- Native Metal surface (`PLAT-14`), Retina/DPI (`PLAT-17`), physical gamepad detection,
  and signing/notarization remain open. The unsigned DMG may require a Gatekeeper
  exception until signing is available.

## [1.11.0] - 2026-11-17

### Added

- **Linux x64 is validated on bare-metal hardware.** OpenGL 4.2 presentation (61 fps at
  1080p), Vulkan 1.2 through `VK_KHR_xlib_surface` in the window probe and the desktop
  shell (0 different pixels at 320x240, no per-frame readback, resize supported),
  600 s real-device audio (0 dropped, 0 underruns), evdev gamepads, display-sleep
  inhibition, fullscreen, save/load, screenshots, and clean exit on software, OpenGL,
  and Vulkan.
- **True 2x CEL path (opt-in).** `--true-2x` renders independent 480-line CEL fields for
  Jurassic Park Interactive and Family Feud; other titles fall back to native 320x240.
  Native frame hashes are unchanged.
- **Save-state notes.** `FiveDoMachine.StateNotes` records benign version drift; the CLI
  `run` JSON adds a `notes` array.

### Fixed

- **Linux evdev gamepads were inert.** `EventIoctl` encoded the ioctl type and request
  number in the wrong bit positions, so no device passed the capability check.
  `--gamepad-probe` also samples for two seconds now.
- **Linux exit segfault.** The bundled OpenAL Soft 1.23.1 PipeWire backend's `atexit`
  handler ran after Silk.NET unloaded `libopenal.so`; the library is now pinned for the
  process lifetime on Linux.
- **Software and Vulkan screenshots were 1x1 pixels.** `F12` used the OpenGL capture
  path when the OpenGL presenter was inactive; the capture now requires it.
- **Old save states no longer raise warnings.** Version drift is informational; warnings
  stay for BIOS/disc/option mismatches and unknown sections.
- **macOS Vulkan fell back to the CPU presenter.** Vulkan requests map to OpenGL on
  macOS, and Vulkan presentation failures try OpenGL before the CPU presenter.
- **Linux GL swap-interval reported WGL.** The probe now reports
  `GLX_EXT_swap_control`.

### Changed

- Dependencies: coverlet.collector 10.1.1, mkdocs-material 9.8.1, and
  mkdocs-git-revision-date-localized-plugin 1.7.0.

## [1.10.2] - 2026-11-15

### Added

- **DiscJuggler `.cdi` and Nero `.nrg` disc images.** New standalone `CDISharp` and
  `NRGSharp` readers parse the trailing CDI descriptor and the NERO/NER5 chunk chain.
  `CdiDiscImage` and `NrgDiscImage` normalize cooked 2048-byte, 2324/2336-byte Mode 2,
  raw 2352-byte, and the 2353/2368/2448/2449-byte variants to `ITrackedDiscSource`.
  The game library, File > Open Disc, the CLI, and installer associations accept both
  formats. Malformed images fail with typed errors.

### Fixed

- **Windows bundles now contain the OpenAL Soft runtime under the name the loader
  opens.** Publish copied only `soft_oal.dll`; the `OpenAL32.dll` copy existed in build
  output but not in `dotnet publish` output, because `Content` `Link` metadata does not
  rename the published file. Silk.NET.OpenAL loads `OpenAL32.dll`, so installed copies
  could silently fall back to a system OpenAL build and fail with *The OpenAL context
  could not be made current* (bug reports 69885-69891). `FiveDoPublishOpenAlSoft` now
  copies both names after publish, `package-bundle.ps1` and the bundle workflow verify
  the loader-named native library for every RID, and `OpenAlAudioOutput.TryCreate`
  reports the failing path and ALC error at Debug instead of submitting an expected
  host-audio failure as a bug report. Existing 1.9.x and 1.10.0/1.10.1 installations can work
  around the issue by copying `soft_oal.dll` to `OpenAL32.dll` beside the apphosts.

## [1.10.1] - 2026-11-15

### Added

- **RetroAchievements save-state hit persistence.** Achievement hit counts, trigger state,
  measured values, delta/prior memory-reference values, and active leaderboard attempts
  are serialized into a dedicated `RetroAchievements` section of the normal `.tdos` save
  state. Loading a state restores the progress instead of resetting the runtime. The
  payload is validated against the game hash, achievement/leaderboard IDs, and definition
  hashes; incompatible or stale state is discarded and the runtime resets normally.
  Save slots, quick save/load, and the slot manager share the same path.
- New `RcProgressCodec` format and `RetroAchievementsService.ExportProgress`/
  `ImportProgress` APIs, `StateSectionIds.RetroAchievements` (section 13), and
  `FiveDoStateDocument.Remove`.
- Tests for hit-count and leaderboard-attempt round-trips, wrong-game rejection, the
  optional slot section, and service export/import.
- A **Loading game... / Please wait...** overlay appears from a fresh game start until
  the first visible frame is presented. It prevents a blank window while the BIOS, disc,
  and renderer initialize, has a 30-second safety timeout, and is localized in all nine
  UI catalogs.

### Changed

- **The desktop apphost is now `FiveDo`.** Windows bundles run `FiveDo.exe`; Linux and
  macOS bundles run `FiveDo`. The CLI remains `FiveDo.Cli.exe`/`FiveDo.Cli`. Windows
  shortcuts, file associations, the Linux desktop entry, Debian/RPM packaging, the macOS
  app bundle, `PACKAGE.txt`, CI smoke commands, and the documentation use the new name.
- **Faster time to the main window.** Audio initialization is lazy and opens the OpenAL
  device when a machine starts or settings are applied. The remembered BIOS/disc load
  after the shell paints, and library metadata/disc-health caches load inside the
  background scan. The application-stats request is explicitly backgrounded.
- Release frontend publishes are **ReadyToRun** precompiled for each RID when
  `PublishSingleFile=true` and `PublishTrimmed=false`. The validation host reached the
  first window in about **0.62 s** with the ReadyToRun bundle versus **1.09 s** with the
  debug build.
- Loading an older save state no longer clears an achievement that was already unlocked;
  trigger state restored as `Triggered` still promotes the local entry.
- Pressing Escape while a game is running in fullscreen now leaves fullscreen and pauses
  emulation in one step. The next Escape closes 5DO, matching the windowed two-step
  behavior. F11 still toggles fullscreen independently.

## [1.10.0] - 2026-11-15

### Added

- **RetroAchievements (managed port).** A new `FiveDo.Achievements` project ports the
  MIT rcheevos evaluation engine (conditions, triggers, values, leaderboards, rich
  presence, formatting, and runtime containers) to C#. It identifies 3DO discs with the
  `rc_hash_3do` algorithm, logs in and starts sessions, loads achievements and
  leaderboards, evaluates them on the core thread once per emulated frame, shows OSD
  unlock/progress/leaderboard messages, submits awards and leaderboard scores, and pings
  rich presence. A new **Configuration > RetroAchievements...** window provides sign-in,
  hardcore mode, notification options, progress, and the disc hash. Hardcore mode blocks
  save-state loads, rewind, frame advance, cheats, TAS/movie playback, input recording,
  the movie editor, and the input timeline; fast-forward and creating save states remain
  available. Switching casual to hardcore
  resets the game before the hardcore session starts, rich presence stays enabled, and
  leaderboard entries are submitted only in hardcore. Casual-only unlocks stay active in
  hardcore so they can be earned again for hardcore credit. See
  `docs/RetroAchievements.md` and `docs/RetroAchievementsCompliance.md`.
- **Durable offline achievement queue.** Unlocks created while the server is unavailable
  are checksummed, written atomically to `retroachievements-pending.json`, and retried
  every 30 seconds, after login, and when the matching game session starts. The queue
  stores no API token and keeps entries for up to 30 days.
- The 3DO hash was verified byte-for-byte against RAHasher 1.8.3 on real CHD images.
- Live validation passed for login, game data, session start, rich-presence ping, a
  hardcore session, and a real softcore award on Gex (achievement 579967).

### Changed

- `CoreRunner` raises a `FrameCompleted` callback for each emulated frame (excluding
  speculative run-ahead frames) so frame-accurate consumers can evaluate state on the
  core thread. Consumer failures are isolated from the emulation loop.
- Save-state loads, rewind, and movie state restoration reset achievement hit counts and
  measured progress in casual mode.
- Release bundles now include the exact `docs/ReleaseNotes-<version>.md` for the build
  version instead of selecting the lexicographically latest release-notes file.
- Settings, localization catalogs, privacy notes, and third-party notices include the
  RetroAchievements feature and rcheevos attribution.

## [1.9.1] - 2026-11-14

### Added

- **Additional UI languages.** Embedded catalogs for Brazilian Portuguese (`pt-br`),
  French (`fr`), Spanish (`es`), Italian (`it`), Japanese (`ja`), Korean (`ko`), and
  Simplified Chinese (`zh`), alongside English and German. Each catalog covers every
  non-tooltip shell/dialog/CLI string and the core shell tooltips; missing secondary
  tooltips fall back to English. Language-only codes such as `pt` resolve to their
  regional catalog (`pt-br`), and `zh-CN` resolves to `zh`.
- **Two-step Escape.** While a game is running, the first Escape press pauses it and the
  next press closes 5DO. Fullscreen exit, the quick menu, and text entry keep priority;
  resuming, stopping, opening the quick menu, or losing window focus disarms the quit
  step. See `UserGuide.md`.

### Fixed

- Switching the UI language back to English now restores the English labels immediately
  instead of leaving the previous language in place until the application restarted. The
  localization pass remembers the original text for each control and retranslates from
  that source when the locale changes. This also works when the launch used `--locale`.
- The desktop `--list-locales` output is written as UTF-8 so the native names are not
  corrupted in a terminal or redirected log.
- The three analysis-only `GameLibraryWindow` symbol errors from
  `jb inspectcode --severity=WARNING` are resolved with an explicit type alias, so the
  warning gate is clean.

## [1.9.0] - 2026-11-14

### Added

- **Localization (UX-09).** Embedded English and German catalogs in
  `FiveDo.Localization`, a runtime pass for window titles, labels, tabs, placeholders,
  and tooltips, Settings > General > UI language, and `--locale`/`--list-locales` in both
  executables. CLI usage and error text are localized; JSON output and diagnostics stay
  in English. The translated smoke test records `locale=de` and `firstMenuHeader=Datei`.
  See `Localization.md`.
- **External metadata and manual media (UX-28).** `metadata lookup` downloads a
  versioned catalog from HTTP(S) or `file:`, validates it, writes a deterministic atomic
  cache, and searches by game ID, title, or normalized containment. `metadata media` and
  the Game Metadata window attach, remove, open, and list media paths without copying the
  files. See `Metadata.md`.
- **Physical optical drive boot (SYS-21).** File > Boot Optical Drive... and drive-root
  CLI paths (`D:`, `\\.\D:`, `/dev/sr0`) read the host's cooked 2048-byte sectors.
  Windows and Linux drive paths are implemented and unit-tested; CD-DA from a physical
  drive remains unavailable. See `KnownIssues.md`.
- **Windows DirectInput/HID gamepads (SYS-23).** DirectInput 8 enumeration adds axes,
  POV hats, and calibrated triggers alongside XInput, with duplicate Xbox pads filtered
  out and XInput as the fallback. `--gamepad-probe` reports the active source and raw
  samples.

- **Lua input scripting and input timeline (UX-29).** `FiveDo.Scripting` uses a hard
  MoonSharp sandbox and exposes `frame`, `hold`, `press`, and `release` (also under
  `input.*`). `run`/`movie record` accept `--input-lua`. `InputTimeline` coalesces
  player-1 state changes, exports a plain input script, edits frames, and applies back
  to a movie while preserving the embedded state and other slots. CLI:
  `movie timeline export|set|apply`; shell: **Emulation > Input Timeline...** draws one
  row per pad button with a playhead and lets the user edit a frame or write the result
  to a new movie. `LuaTimelineTests` and the CLI timeline tests cover deterministic
  Lua-authored movie replay and the export/edit/apply round-trip. See `Tas.md` §8-9.
- **4DO `.4dosav` import/export (UX-30, best-effort).** `state import-4do` maps a
  FreeDOCore state into a native `.tdos` state using a freshly reset machine as the base,
  and `state export-4do` writes the 32-bit 4DO container. The converter maps ARM banks,
  memory (including the stock high-resolution mirrors), MADAM, CLIO, DSP, SPORT, VDLP,
  Quartz, and XBUS; unsupported fields are reported as `warnings`. `FourDoStateTests`
  and the CLI round-trip test cover validation, pointer-layout detection, field mapping,
  and re-import. See `SaveStates.md` §9.
- **Controller preview (UX-31).** Input Bindings draws a 3DO pad using Avalonia
  primitives. Buttons with a keyboard or gamepad binding are outlined, the hovered or
  focused binding row is highlighted, and a held key or gamepad control lights its
  mapped button. The layout follows the 4DO JohnnyInput controller picture, so no image
  assets are bundled. `ControllerPreviewTests` cover button-bit precedence, key and
  gamepad lookup, the input mapper, and the edited-profile round-trip.
- **Automatic blank-border crop (VID-18).** Settings > Video > Overscan now has an
  **Auto-crop borders** option. It ports 4DO's 25% border detector and one-second
  hysteresis, applies to the presented frame and native screenshots, and is overridden
  by any manual or per-game crop. `AutoCropTests` cover detection, the threshold, PAL
  dimensions, the hysteresis window, and the manual override.
- **Display-sleep inhibition (UX-32).** A running, unpaused game keeps the Windows
  display and system awake through `SetThreadExecutionState`; pause, stop, fault, and
  exit release the request. `DisplaySleepPolicyTests` cover the transitions, duplicate
  states, unsupported platforms, and acquire failures. Linux/macOS remain best-effort
  because their compositors can still blank the display.

### Fixed

- **Invalid disc-image timestamps.** Library refresh and cover downloads no longer fail
  with `Not a valid Win32 FileTime` when a removable or network file system reports a
  FILETIME outside the `DateTime` range. Those images stay in the library, and the
  metadata cache stores an unknown stamp so they are not reopened and hashed on every
  scan. The disc-health cache uses the same safe stamp.
- **OpenGL framebuffer allocation failures.** When Avalonia's compositor cannot create
  the OpenGL control's framebuffer (`Unable to configure OpenGL FBO`), the UI thread
  guard now tolerates a transient resize failure, then detaches the GL surface and
  switches the game view to the CPU presenter instead of reporting an unhandled UI
  exception every frame.
- **Metadata matching and data loss.** External records with a null title/path no longer
  match every query, null records are dropped when a document loads, the CLI does not
  create an empty record for `metadata media --remove`, and `metadata lookup --write`
  preserves existing user media attachments and the local disc path.
- **Optical-drive handle leak.** An empty or unreadable drive now disposes its device
  handle before the domain error is reported.
- **DirectInput callback lifetime.** The enumeration callback stays rooted for the
  native `EnumDevices` call.
- **4DO XBUS record layout.** `state export-4do` now writes the 64-byte device-offset
  table that follows the 268-byte XBUS structure, so FreeDOCore's loader can read the
  record without running past its end.

### Changed

- Updated Meziantou.Analyzer 3.0.340, CHDSharp 1.7.0, SkiaSharp 4.156.0, and
  Microsoft.NET.Test.Sdk 18.12.0. Added MoonSharp 2.0.0 for Lua input scripting and
  refreshed all RID-agnostic lock files.
- The desktop video view now detaches Avalonia's GL surface after persistent
  framebuffer-allocation failures and switches to the CPU presenter. The Vulkan surface
  turns resize failures into a clean presenter fallback.

## [1.8.0] - 2026-11-11

### Added

- **MMPX 2x pixel-art filter.** The style-preserving McGuire/Gagiu filter runs as a GPU
  rule pass in OpenGL/GLES, Direct3D 11, and Vulkan, finishes with sharp-bilinear
  scaling, and is available in the CPU fallback. `MmpxFilter` is the reference oracle
  and the opt-in GPU parity tests compare the full 2x expansion.
- **Bicubic filter.** Catmull-Rom 4x4 sampling with clamped edges runs as a single GPU
  scale pass in OpenGL/GLES, Direct3D 11, and Vulkan, and in the CPU `FrameScaler`.
  It does not allocate an intermediate target.
- **Aspect-ratio presets.** Settings > Video > Aspect now offers 4:3, 5:4, 16:9,
  16:10, and 21:9 targets alongside `Integer`, `Stretch`, and `Custom`. The presets
  letterbox or pillarbox the source and do not change emulated resolution.
- **Filter names in probes.** `--gl-probe-filter`, `--vk-probe-filter`, and
  `--d3d-probe-filter` accept `bicubic`/`catmull-rom` and `mmpx`/`mmpx2x`.

### Changed

- **.NET 11 and C# 15.** The SDK is pinned to `11.0.100`, all projects target
  `net11.0`, and the CLI/frontend explicitly use C# 15. Microsoft.Extensions
  DependencyInjection moves to 11.0.0.
- Updated Meziantou.Analyzer to 3.0.324. The .NET 11 SDK supplies the implicit
  `Microsoft.NET.ILLink.Tasks` 11.0.0 reference, and the obsolete .NET 10 ILCompiler
  pin is removed.
- The status bar now shows the active renderer and resolved video filter together.

### Fixed

- **Invalid SDK pin.** `global.json` used `11.0.0`, which is not a valid SDK feature
  band; the pin is now `11.0.100` with `rollForward: latestFeature`.
- **MMPX luma tie-breaks.** The CPU and all three shader implementations used a zero
  luma term for opaque frames, disabling the reference triangle-tip and luminance
  tie-break rules. They now use the reference `r + g + b + 1` term for opaque VDL
  frames, and a regression test covers the triangle-tip rule.
- **OpenGL MMPX finishing.** The MMPX intermediate was sampled with nearest filtering
  while sharp-bilinear finishing expected linear filtering; OpenGL now matches the
  Direct3D 11 and Vulkan paths.

### Validation

- Full suite **2,158/2,158** passes in Debug with .NET SDK 11.0.100.
- `dotnet build`, `dotnet format --verify-no-changes`, and
  `jb inspectcode --severity=WARNING` are clean.
- CI run <https://github.com/purelogiccode/5DO/actions/runs/42958451196> passed every
  required job; platform runtime run
  <https://github.com/purelogiccode/5DO/actions/runs/42958451118> passed macOS
  x64/arm64, Linux arm64, and Windows arm64.
- Six framework-dependent bundles are published at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.8.0> with `README.md`,
  `LICENSE`, `THIRD-PARTY-NOTICES.md`, `whatsnew.md`, the release/legal docs, no
  runtime, and no PDB or XML files. All six `SHA256SUMS.txt` entries verify.

## [1.7.1] - 2026-11-10

### Changed

- Updated Avalonia to 12.1.6, System.CommandLine to 3.0.0, and
  Microsoft.NET.Test.Sdk to 18.11.1 in the frontend, CLI, and test builds.

### Fixed

- **Desktop startup stutter and audio underruns.** CHD images no longer go through the
  host-sector prefetcher, which wrapped CHDSharp's own read-ahead and let a background
  read hold the disc-reader lock while the emulation thread waited. The remaining
  prefetch worker runs below normal priority and yields between sectors.
  A 20-second desktop Road Rash run reports 0 audio underruns and no skipped frames.

### Validation

- Full suite **2,125/2,125** passes in Debug.
- `dotnet build`, `dotnet format --verify-no-changes`, and
  `jb inspectcode --severity=WARNING` are clean.
- Fresh Windows/Linux/macOS x64/arm64 bundles are built from this commit.

## [1.7.0] - 2026-11-10

### Added

- **CD-ROM subcode/Q support.** The CD wire accepts Opera's 2449-byte maximum, READ_DATA
  returns the 96-byte subcode block with the Q payload, and READ SUB-Q shares the same
  control/track/index/MSF/CRC builder.
- **`disc convert`.** Data-only ISO, BIN, CUE+BIN, and flat CHD conversion verifies the
  output game ID.
- **Focus-loss pausing.** Settings > Emulation can pause on deactivation and resume only
  an automatic pause when focus returns; input is released on focus loss.
- **Void-area patterns.** Solid, checkerboard, grid, and scanline patterns are selectable
  and recorded in screenshot metadata.
- **Pixel-format helpers.** The frame assembler emits packed 0RGB1555, RGB565, and
  XRGB8888 frames.
- **Pointer input scripts.** `@mouse`, `@lightgun`, `@arcadegun`, and `@trackball` tokens
  support one-frame motion and persistent buttons.
- **macOS IOKit HID gamepad source.** Generic Desktop joystick/gamepad/multi-axis devices
  map through the existing eight-player profile; the mapper is unit-tested.
- **Installer/package scaffolding.** Unsigned Windows Inno Setup, Linux `.deb`/`.rpm`,
  and macOS `.app`/`.dmg`/`.pkg` scripts register disc-file associations.
- **Native platform runtime smoke.** macOS x64/arm64, Linux arm64, and Windows arm64 run
  the CLI `selftest` and frontend `--smoke-test` in CI.
- **PAL validation.** Eight PAL-sensitive titles and a PAL2 presentation probe are
  recorded in `docs/PalValidation.md`.

### Changed

- macOS release bundles are published as `5do-<version>-osx-<arch>.dmg` instead of
  tarballs. `package-bundle.ps1` builds the DMG on macOS; the release workflow uploads it.
- The CD-ROM save-state section is version 6. Version 1-5 states still load with the
  historical 2352-byte data buffer and a zeroed subcode tail.
- The frontend audio soak resolves `--region auto` from the loaded BIOS.

### Fixed

- CHD conversion uses a unique temporary BIN, so `game.bin` -> `game.chd` no longer
  overwrites or deletes the source image.
- A CUE conversion whose companion BIN would overwrite the source is rejected.
- READ_DATA and READ SUB-Q no longer duplicate the Q builder or diverge on CRC/MSF values.

### Validation

- Full suite **2,124/2,124** passes in Debug; the 1.6.0-era CD-ROM v5 state regression test
  passes.
- `dotnet build`, `dotnet format --verify-no-changes`, and
  `jb inspectcode --severity=WARNING` are clean.
- ISO/BIN/CUE/CHD conversion round-trips every data sector.
- Native runtime smoke passes on macOS x64/arm64, Linux arm64, and Windows arm64.
- Six framework-dependent bundles are published with `README.md`, `LICENSE`,
  `THIRD-PARTY-NOTICES.md`, `whatsnew.md`, the release/legal docs, no runtime, and no PDB
  or XML files.

## [1.6.0] - 2026-11-08

### Added

- **Compatibility completion pass.** The unique-title corpus now covers **1,371 images /
  414 unique titles / 378 game-test-set titles**. Under the documented binary
  beyond-title rule, **375 of 378** are Playable, with **0 `Behind` and 0 `Regression`**
  rows and a strict superset of the **252-title peer union**. The two Title-only rows and
  one No-video row are non-retail/add-on images documented in `BeyondTitleEvidence.md`.
- **5DO vs 4DO vs Phoenix comparison.** `CompatibilityComparison.md` and
  `docs/data/compatibility-comparison.json` provide the authoritative per-title matrix,
  peer verdicts, and evidence; `tools/generate-compat-comparison.py --check` keeps the
  outputs current.
- **Weekly compatibility baseline.** `compat-baseline.yml` runs the full beyond-title gate
  on the self-hosted 3DO runner and uploads the ledger/baseline evidence.
- **Differential panel audio gating and scripted input.** The harness can gate audio,
  replay input scripts, and compare a fresh run against the checked-in
  `benchmarks/diff/baseline/showcase-report.json`; a capture error now fails the job.
- **FIQ source tracing.** `--fiq-trace` and the timer trace now record the XBUS source,
  FIQ enable/acknowledge writes, and level-held raise transitions (`xbusfiq`, `fiqgen`,
  `fiqwrite`, `xbussel`, `xbuspoll`).
- **Tooltip coverage.** Every interactive control in the Avalonia windows has a
  `ToolTip.Tip`, enforced by `FrontendToolTipTests`; fallback and cleanup paths now log
  their expected exceptions.

### Changed

- **CD-ROM parity.** `POLREMASK` is a one-shot FIFO reset instead of a persistent gate;
  only the three interrupt enables persist in the low poll nibble, and `POLRE` is
  write-one-to-clear. This matches Opera's poll reset semantics and removes the stale
  command/status/data gate.
- **Guest drive speed.** MODE SELECT page 3 stores the Opera `MEI_CDROM_DOUBLE_SPEED`
  byte (`0x80`), sets the XBUS 2x status bit, and caps a configured multi-speed drive at
  1x when the guest selects single speed. `CdSpeed.Unbounded` remains a host override.
- **Readable-disc limit and TOC metadata.** The CD device reports the volume header's
  big-endian `volume_block_count` (sector 0, offset `0x50`) as the readable limit and
  sets the TOC Q-position control bit. SESSION INFO returns the single-session payload.
- **CD-ROM save-state section is version 5.** It stores the guest drive-speed byte and
  the resolved sector count; version 3/4 states recover the speed byte from the XBUS
  status, and older states remain loadable.
- `FiveDo.Cli` and `FiveDo.Frontend.Avalonia` now generate XML documentation; internal
  `Program` members and `AsyncEvent.Run` use internal visibility, and the two production
  async methods without an `Async` suffix were renamed.

### Fixed

- **Settings persistence no longer aborts the desktop shell** when the data folder denies
  an atomic replace (a cloud-synced placeholder, a read-only file, or a file held open
  without delete sharing). The store copies the completed temporary file over the
  destination, falls back to a logged warning if that also fails, and startup continues.
- **NVRAM writes** use the same fallback and keep the image dirty for a later retry
  instead of throwing during pause or shutdown.
- **Newer-schema settings** are copied to `settings.json.v<version>.bak` before an older
  build rewrites them. Expected schema/invalid-file warnings no longer create bug reports.
- **Input settings** with a null or short `Players` array are normalized to eight
  non-null profiles with safe binding dictionaries.
- **Disc-open and BIOS errors** caused by unreadable files or paths are shown in the UI
  without filing a bug report; startup configured paths are guarded.
- **Documentation and evidence counts** were refreshed for the 414-title corpus, the
  378-title test set, and the final test count.

### Validation

- Full suite **2,061/2,061** passes in Debug; `dotnet build` reports **0 warnings and
  0 errors**; `dotnet format --verify-no-changes` and
  `jb inspectcode --severity=WARNING` are clean.
- `tools/verify-beyond-title-ledger.py` passes: 378 ledger rows, **375 Playable**, 2
  Title-only, 1 No-video, 0 Not-loadable, **0 Behind/Regression**, strict peer superset.
- `tools/generate-compat-comparison.py --check` reports the committed comparison outputs
  are current.
- Road Rash boots for 600 frames in both the compatible and accuracy profiles after the
  CD/volume-header changes; the 50-title differential panel remains **50/50 frame
  hashes** at frames 60/120/300 with **0 errors**.
- Six framework-dependent bundles are published with `README.md`, `LICENSE`,
  `THIRD-PARTY-NOTICES.md`, `whatsnew.md`, the release/legal docs, no runtime, and no
  PDB/XML files; `SHA256SUMS.txt` verifies.

## [1.5.0] - 2026-11-08

### Added

- GPU HQx 2x/3x/4x. HQx is now a shared rule-table GPU pass in OpenGL/GLES,
  Direct3D 11, and Vulkan instead of a CPU switch expansion. The CPU
  `HqxFilter` remains the reference oracle, and rule-table plus synthetic-probe
  tests cover all three scales. The 4K RTX 4070 measurement is 0.14-0.34 ms
  present and 0.09-0.17 ms GPU, down from 6.82/10.93 ms CPU-bound.
- Reference field-boundary termination. `FiveDoMachine.RunFrame` ends a field
  when the 263/312-line VDL counter crosses the region boundary instead of
  stopping on a rounded ARM-cycle budget. This removes the accumulated
  per-field instruction-phase drift.
- CD register, CLIO read, and timer tracing. The CLI adds
  `--cd-register-trace` and `--clio-read-trace`; the differential harness adds
  `--timer-trace` and per-command PC/retired-instruction stamps.
- Differential instruction-phase and CD-cadence reports. `pcPhaseFrame`,
  `pcPhaseInstructionDelta`, `cdCadence`, and the largest cumulative cycle step
  are written to JSON, Markdown, and HTML reports.
- Desktop `-fullscreen` launch alias. The smoke-test marker records
  `windowState=FullScreen` when the launch mode was applied.

### Fixed

- VDL background precision. The 3DO background register is 24-bit RGB; 5DO
  narrowed it to five bits and expanded it again, turning the reference's
  near-black `(1,1,1)` into `(0,0,0)`. The CPU frame assembler, `GpuPalette`, the
  OpenGL, Direct3D, and Vulkan palette shaders now keep all eight bits per
  channel, and VDLP save-state section v4 plus Machine section v3 convert
  version 1-3 packed backgrounds on load.
- VDL display-list stop. A zero display-list word is a stop that retains the
  previous bitmap and control word, matching `opera_vdlp.c`; 5DO treated it as
  an entry and blanked the last visible scanline.
- CD poll reset and FIQ level. The Opera poll reset keeps the three interrupt
  enables and the POLRE media latch, and the XBUS CD FIQ is level-held each clock
  batch so READ_ID/READ_ERROR completions are visible to the guest.
- READ_DATA validation and transfer cadence. Invalid MSF and past-end requests
  return address/end-address errors, a new read aborts stale read-ahead,
  status is published with the first queued sector, and sector deadlines
  accumulate from the previous deadline like `cdrom_data_schedule_next`.
- Differential harness checkpoint sampling now captures Opera ARM/CD state in
  the checkpoint's own video callback, and ISO staging is atomic with one
  transient-CHD retry. A per-title capture exception is reported as an `Error`
  instead of aborting the run.
- Removed the retired READ_ID idle heuristic that raised a false POLMA FIQ after
  two widely spaced polls.

### Validation

- The 50-title panel matches **50/50 frame hashes** at frames 60/120/300 (up
  from 32/50) with **0 errors**. The same-frame retired-instruction delta is
  11-20 at frame 60 and 23-2,223 at frame 120; the remaining behavioral
  divergence is CD command cadence.
- The command-50 boot handoff fell from **+207,707 cycles / +86,511
  instructions** to **-818 / -376**.
- The 5-title panel matches **5/5** frame hashes at 300 frames; the 3,000-frame
  panel matches 4/5 (Road Rash still diverges).
- Full suite **1,939/1,939** passes in Debug; build reports 0 warnings and
  0 errors; format and InspectCode are clean.

## [1.4.0] - 2026-11-07

### Added

- UX-26 online cover art. A content-addressed WebP catalog (473 unique covers, 645/653
  game IDs mapped) is hosted at `https://assets.purelogiccode.com/5do/v1`. 5DO downloads
  the catalog and only the covers it needs, with a local cache and an optional ~27 MB
  bulk pack. Matching uses exact game IDs, annotation stripping, token/no-space/subtitle
  aliases, Jaro-Winkler fallback, and sequel-number guards. Settings > Covers exposes the
  catalog URL, fuzzy threshold, cache actions, and the rights notice; the CLI adds
  `covers update/download/match/verify/cache`. See `docs/CoverArt.md`.
- VID-12 latency controls. Settings > Video exposes 0-2 frame run-ahead, a 0-8 frame
  presentation delay, and VRR/adaptive-sync presentation; Settings > Audio and
  `--audio-sync -250..250` add a host A/V offset. Per-game profiles store all four values,
  the FPS overlay reports software input-poll-to-frame-submit telemetry, and run-ahead
  auto-disables after repeated frame-budget overruns.
- `CoreRunner` run-ahead uses a reusable uncompressed `MachineStateSnapshot`. Machine state
  section v2 stores only visible lines and copies pixels as blocks; the RAM loader clears
  only the previously addressable tail. `bench --latency` reports snapshot size, capture,
  and restore cost (Release: ~9.3 MB, ~3.6 ms, ~2.0 ms).
- PERF-02/BAK-08 AOT and trimming evidence: CLI/frontend AOT and trimmed win-x64
  publishes, real-game OpenAL validation, startup/size measurements, and four opt-in
  `.pubxml` profiles. See `docs/Trimming.md`.
- SYS-06 unsigned-disc support. Settings > Paths and `--allow-unsigned-discs` disable the
  BIOS media RSA check in memory; the BIOS file is never modified. Known No-RSA images are
  preferred, already-patched images and No-RSA file names are accepted, and a compatible
  retail image is patched with the documented two-site bypass.
- Exact NTSC 60000/1001 field clock and rational VDL accumulator. NTSC now uses 208,541
  cycles per field at 12.5 MHz instead of 208,333, and `Quartz` state is version 4 with
  conversion from the historical 8.24 VDL fraction. See `docs/PortingNotes.md` §12.35.
- Differential harness first-divergence reporting, CD command counts/opcode hashes, full
  CD command sequences, per-command cycle stamps, CPSR/instruction fields, and the
  50-title panel. See `docs/DifferentialHarness.md` and `docs/TestCorpus.md`.

### Fixed

- VDLP disabled bitmap DMA now clears the line to black and no longer retains the previous
  field's pixels or background; the background command is converted from 8-bit RGB to the
  expected 5-bit format instead of byte-swapping red/blue and corrupting green.
- Live OpenAL device switching no longer leaves the replacement output without a valid
  context; the Settings test tone queues the full second so Windows sleep granularity does
  not insert silent gaps.
- Machine save-state section v2 now preserves frame dimensions and pixel aspect across
  load/restore, so high-resolution and woven frames survive rewind and run-ahead.
- Run-ahead invalidates its snapshot after external machine actions (disc swap, state load,
  BIOS/NVRAM change) even when the frame counter does not move.
- `LatencyTelemetry.MaxMilliseconds` now describes the rolling window instead of the maximum
  ever observed.
- `covers download --all` and `covers verify` now fail with a clear error when the catalog
  is unavailable instead of reporting an empty success.

## [1.3.0] - 2026-11-06

### Added

- VID-04 480i/240p field handling. `InterlaceProcessor` supports **Auto**, **Bob**,
  **Weave**, and **Blend** modes. Auto detects complementary fields with a 12-field
  confirm / 30-field release hysteresis and weaves them into a 480-line (PAL 576-line)
  frame; Bob presents each field unchanged; Blend averages consecutive fields into one
  frame using RGB555 direct color. Settings > Video, per-game profiles, and
  `--deinterlace auto|bob|weave|blend` expose the mode. The CLI defaults to bob for
  reference-compatible frame hashes; the desktop defaults to auto.
- `VdlFrame.PixelAspect` and interlace-aware viewport scaling. Woven frames carry a
  half-height pixel aspect so OpenGL, Vulkan, Direct3D 11, and the CPU presenter keep the
  source display geometry and integer scaling works in display space.
- `run --json` reports `deinterlace`, `interlaced` (the presented frame was woven), and
  `interlaceDetected` (the detector verdict).
- Screenshot sidecars record `deinterlace` and `interlaced`. Screenshots and GIFs capture
  the presented frame, and the GIF recorder rescales a mid-recording 240↔480 change
  instead of dropping frames.

### Validation

- Full suite **1,833/1,833** passes in Debug and Release; `dotnet format
  --verify-no-changes` is clean; the frontend `--smoke-test` passes.
- 3,000-frame bob-vs-auto hashes are identical on Road Rash, Space Ace, and Alone in the
  Dark; 300-frame hashes are identical on Wolfenstein 3D and Lemmings. Forced weave
  produced a 320x480 frame, forced blend stayed at 320x240, and high-resolution Lemmings
  stayed at 640x480.

## [1.2.2] - 2026-11-06

### Added

- Settings > Paths now edits the game library folders directly. Type or paste one or
  more folder paths (semicolon separated), press Enter or click **Add**, or use
  **Browse...**; select a folder and click **Remove** to stop scanning it. The list is
  saved to `LibraryFolders` and refreshes the library when it changes. The scanner now
  indexes cover images once per folder instead of probing every cover extension for every
  disc, and the library decodes covers on bounded background tasks at 256 px instead of
  blocking the list. On a 2,732-image local collection the cached listing fell from 2.8 s
  to 0.33 s, and a cold listing shows all entries in 17 ms before game IDs, titles, and
  cover art are resolved in the background.
- Library duplicate visibility: the library identifies discs by the MD5 of their first two
  2048-byte data sectors (the 4DO game ID), so renamed copies and GoodTools/Redump/No-Intro
  variants of one release collapse to a single entry. The library header now reports both
  counts, for example `653 games · 1,366 images`, and **Settings > Paths > Show duplicate
  disc images** lists every file when needed. `5do library verify` checks every image,
  including duplicate copies.
- SYS-07 memory capacity options: all eight Opera DRAM/VRAM layouts (2/4/8/14/15 MB
  DRAM and 1/2 MB VRAM) are selectable with `--memory`, Settings > Emulation > Memory,
  per-game profiles, and save states. VRAM is decoded directly above DRAM, VDLP/SPORT/CEL
  use the live layout, and MADAM RED SYSBITS reports the capacity to the BIOS. The stock
  2 MB DRAM / 1 MB VRAM default and its frame hashes are unchanged; expanded memory is
  documented as homebrew-only.
- `bench --cpu-clock` and `bench --memory` measure the CPU clock matrix and memory
  capacity. The 0.5x-4x matrix is recorded in `Performance.md` §8.1.
- Settings > Emulation > **Hide the lightgun crosshair** hides the desktop reticle while
  the emulated lightgun keeps receiving the pointer. It is a presentation-only option and
  is stored in `settings.json`.
- Input devices now support eight PBUS ports. Ports 7-8 use the Opera daisy-chain
  packet; ports 1-6 keep the legacy 4DO packet when all are joypads. `--active-devices`
  and Settings > Emulation > **Active input devices** cap the polled ports at 0-8
  (automatic by default). The MADAM PBUS queue grew from 20 to 256 bytes so long chains
  are not truncated; MADAM state section v4 records it and v1-v3 states still load.
- Portfolio OS fixed-point math SWI HLE: `--swi-hle`, Settings > Emulation >
  **Portfolio OS SWI HLE**, per-game profiles, and save-state Options v9 handle Opera's
  14 math SWIs (`0x50000`-`0x50012`) on the host. `--swi-comments` reports which SWIs a
  title calls. It is an opt-in performance mode; default-off hashes are unchanged, and
  titles that poll cycle-sensitive hardware around matrix calls can change behavior.
- SYS-17 game database expansion: the embedded database grew from 518 to 653 records.
  New `revision`, `discNumber`/`discTotal`, `bios`/`bios2`, `fixMode`, `inputDevices`,
  `nvram`, and `cheats` fields are parsed and written; fix, BIOS, and input values are
  consumed by the runtime. `5do gamedb stats|scan|export|merge` provide a repeatable
  import/export workflow, and `docs/GameDatabase.md` documents the schema and
  contribution process. On the local 1,366-image collection, all 1,366 images now have
  metadata, including the three audio-only `[CD-Audio]` discs.
- Audio-only CHD support: `ChdDiscImage` now opens a CHD with no data track, `GameId`
  derives a stable TOC-based ID for it, and `info` reports `audioCd`/`trackCount`. This
  catalogues the local `[CD-Audio]` bonus discs; in-emulator CD-DA playback still needs a
  data-track boot path (SYS-01).
- SYS-08 per-title CPU clock evidence: `Performance.md` §8.3 records a five-title
  0.5x/1x/2x/4x A/B. Every non-stock clock changed the frame hash, so the stock 12.5 MHz
  default remains the only supported compatibility clock and no per-title clock override
  ships in the database.
- PERF-04 prefetch increment: PrefetchingDiscSource pools evicted sector buffers and reuses the worker data/audio read buffers, so cache hits do not allocate per read and full-cache eviction reuses arrays instead of allocating. A 1,000-read allocation test covers the hit path.
- PERF-08 managed IL JIT (partial): `--cpu-backend jit` compiles hot straight-line blocks into `DynamicMethod` IL for data-processing, load/store, and branch instructions. The JIT verifies each instruction against current memory, stops at the 16-cycle frame-loop batch boundary, returns at stores/branches, and falls back for unsupported instructions, self-modifying code, SWIs, mode changes, and runtimes without dynamic code. It is bit-identical in 100M-instruction lockstep and on 3,000-frame Lemmings plus 1,000-frame Road Rash/Powers Kingdom hashes. Per-class microbenchmarks are 1.9-3.3x faster, but end-to-end boot is 1.17-1.85x slower, so the interpreter remains the default and PERF-08 stays Partial.
- SYS-18 auto per-game profiles: database `inputDevices` now drive the input manager and
  CLI `run`/`trace` when `--input-device` is omitted. Profiles apply through one effective
  snapshot; input, filter, and high-resolution changes apply live, while BIOS/NVRAM/fix/
  timing changes restart the machine. `GameProfile` carries a `CheatBundle` and can be
  cloned independently. With `--bios-auto` and no manual overrides, WorldCup Super
  Stadium (JP) selected FZ-10J + Kanji, Powers Kingdom Europe selected Anvil/PAL1,
  Crash 'n Burn USA applied its fix bit, and Crime Patrol selected the lightgun.

- The differential harness accepts `--arm-timing`, `--cel-timing`, and `--cd-timing`
  overrides for every 5DO capture, completing the timing A/B surface alongside
  `--clio-timers` and `--profile`. The selected overrides are recorded in the report
  provenance and in the Markdown/HTML headers.

- `bench --profile` applies a timing profile to the synthetic benchmark and reports the
  derived profile, ARM/CLIO/CEL/CD timing modes, and CPU clock in text and JSON, so the
  Accuracy and Performance profiles can be measured with one command. `selftest` now
  validates determinism, non-empty output, state round-trip, and empty state warnings for
  every named profile. The differential harness accepts a `--profile` override
  (`compatible`, `accuracy`, `performance`, or `custom`) for a full-collection A/B run.

- `run --clio-timer-stats` reports a per-timer CLIO ledger (`timerStats` in `run --json`)
  with executions, wraps, reloads, stops, and odd-timer FIQs, and
  `run --clio-timer-trace <path>` writes a bounded trace of state-changing timer
  events. The differential harness accepts `--clio-timers freedo|opera` so one manifest
  can drive both sides of a timer A/B run.

- `run --cycle-classes` reports a per-instruction-class ARM instruction and cycle ledger
  in text and in `run --json` (`cycleClasses`). The exact ARM60 N=2 and FreeDO N=4 class
  costs are documented and regression-tested for every instruction class.

- Library disc-health checks: **File > Verify Library Discs...** reads every library image,
  matches it against a Redump/No-Intro DAT, and shows known-dump, not-in-DAT, or read-error
  badges with a status summary. `5do library verify` runs the same check headlessly. Results
  are cached in `library-health.json` and invalidated when an image changes.

### Performance

- ENG-02 interpreter hot paths: direct DRAM/ROM instruction fetch, inline LSL#0 and
  rotated-immediate operands, a flag-preserving ALU dispatch, and
  `BitOperations.PopCount`/`TrailingZeroCount` LDM/STM iteration. Interleaved A/B:
  synthetic **1.58 → 1.33 ms/frame**, Lemmings (USA) **1.43 → 1.13 ms/frame**, with
  unchanged hashes.
- PERF-05 high-resolution VDLP: scanline DMA reads the raw VRAM word span instead of four
  `IRam.Read16` calls per pixel. Lemmings high-res **2.42-2.47 → 1.30-1.43 ms/frame**
  with an identical high-res hash.
- PERF-08 managed JIT second/third pass: exact RAM-write invalidation, block-local
  PC/CPSR/cycle state shared through `ref` parameters, register-specified shifts, and a
  direct-mapped compile-hit cache. The JIT is ~20% faster than the first 1.2.x JIT but
  still ~1.25x slower than the interpreter on Lemmings boot, so it remains opt-in and
  Partial.
- Rewind capture: fast compression, unchecked transient CRCs, a live-range memory
  section, and pooled capture buffers cut the worst Lemmings keyframe from **139.3 ms**
  to **7.4-9.2 ms**, allocations from ~1.5 GB to **16 MB per 1,200 frames**, and a
  stock state from ~26 MB to **~10 MB**.

### Changed

- Avalonia **12.1.5**, CHDSharp **1.6.3**, and Meziantou.Analyzer **3.0.321**.
- The documentation site and wiki side menus now list the 1.2.2 release notes and the
  current project pages.

### Fixed

- The Opera CLIO timer scheduler now masks the timer counter/reload registers
  (`0x100..0x17C`, including timer 4's `0x120`) to 16 bits on read and write, matching
  `opera_clio.c`. The FreeDO-compatible default keeps the historical raw-register and
  `TIMER_VAL` behavior.
- CEL busy timing now counts pixels written by the 320x240 literal-line and
  packed-repeat rasterizer paths. Those paths bypass the shared `WritePixel`
  helper, so the Accuracy profile previously underestimated Opera's
  `g_CEL_PIXELS_DRAWN` workload and expired the CEL busy deadline too early.
  The default FreeDO timing path is unchanged.
- Opening a disc before a BIOS is configured now asks for the BIOS first instead of
  reporting a disc-open failure. The missing-BIOS message points to **File > Open BIOS**
  and **Settings > Paths**, and expected BIOS selection warnings no longer create bug
  reports.
- The CLI now explains that a `TypeLoadException`/missing-member failure usually means
  stale or mixed build output and prints the clean-rebuild instruction instead of a
  generic fatal error.
- Desktop `async void` event handlers (screenshot export and compare) now catch every
  exception instead of letting it escape the dispatcher, and unhandled UI-thread
  exceptions are logged and handled rather than terminating the process.

## [1.2.1] - 2026-11-03

### Added

- Windows arm64 (`win-arm64`), Linux arm64 (`linux-arm64`), and macOS arm64 (`osx-arm64`)
  framework-dependent single-file bundles. Each contains the same CLI, desktop app,
  docs, and native OpenAL/Skia/HarfBuzz assets as the x64 bundles.
- The release workflow now builds all six RIDs and verifies PE, ELF, and Mach-O machine
  types for the arm64 bundles. x64 bundles keep their runtime smoke tests; arm64 bundles
  are architecture-validated build artifacts because no arm64 runner is available.

### Changed

- Release bundles are now six versioned archives plus `SHA256SUMS.txt`.

## [1.2.0] - 2026-11-03

### Added

- Startup GitHub release checks in the CLI and desktop app. A newer release prints a
  console notice or opens a message box with the download page; `5do update` checks on
  demand and `--json` is available for scripts.
- Optional Direct3D 11 presenter (`FiveDo.Video.Direct3D`) for Windows with runtime HLSL
  palette/filter passes, DXGI flip-model swapchain, `--gl-backend d3d11`, Settings
  selection, and `--d3d-probe`/`--d3d-window-probe`. OpenGL remains the default.
- Startup update checks can be disabled with **Settings > Video**,
  `--no-update-check`, or `FIVEDO_UPDATE_CHECK=0`.
- Release bundle filenames now include the product version, for example
  `5do-1.2.0-win-x64.zip`, `5do-1.2.0-linux-x64.tar.gz`, and
  `5do-1.2.0-osx-x64.tar.gz`.
- `tools/FiveDo.Fuzz` provides deterministic state, disc, CUE, Opera-FS, CD
  command-stream, and ARM60 fuzz targets with reproduction artifacts; a nightly
  workflow runs the longer sweep.
- Per-edge overscan (0-32 px on each edge), per-game crop profiles, and a configurable
  0-64 px void/gray border with `#RRGGBB`/`#AARRGGBB` color.
- The screenshot gallery adds game/date filters, side-by-side compare, export, and a
  settings sidecar written beside every capture.
- FIQ request-to-vector latency telemetry: `FiqLatencyTracker`, `--fiq-trace`
  request/entry lines with cycle and latency fields, and `fiq` statistics in
  `run --json`.
- DSP per-tick timing metrics (`dspStats`): loop calls, running/sleeping ticks, and
  peak/mean instructions per tick.
- Flat CHDs with 2048-byte cooked-ISO units are accepted as a single data track, and
  raw 2352-byte disc images named `.iso` are detected by their CD sync header.
- A configurable **Display refresh** setting (30-480 Hz, or match display) re-presents
  the latest frame above 60 Hz. Presentation-only: emulation speed, audio, and save
  states are unchanged. Settings schema version 3 validates and clamps the value.

### Changed

- Closed the CORE-06 DMA/FIFO audit gaps: output-FIFO reload now requires the `0x304`
  channel request bit, DIPIR-protected XBUS DMA stays enabled without progress, MADAM
  persists the MCTL-written gate (state version 3), and XBUS device-15 Opera semantics
  expose the pending poll bits and use Opera's status layout.
- CLIO DMA tracing now reports `dma-blocked` and `dma-done` with the final target.
- MADAM state version 3 and CLIO/FIQ state-load behavior preserve the interrupt level
  without synthesizing a request; XBUS state load rejects mismatched device slots.
- Scope was reduced: WebAssembly/browser, Android/iOS, and Raspberry Pi are out of
  scope. Tier B performance targets now refer to desktop hardware.

### Fixed

- XBUS state loading no longer silently misaligns the stream when a saved device slot
  is missing.
- The MADAM CLUT/video DMA gates no longer flip after cold reset or state load.
- FIQ telemetry is reset on state load and no longer reports stale pending requests.

## [1.1.0] - 2026-11-02

### Added

- Application launch statistics: the CLI and desktop app record the application id and
  version with the ApplicationStats service at launch. CI/test runs and
  `FIVEDO_STATS=0` disable it.
- Serilog is the single logging pipeline for both hosts. Warning-and-higher events are
  forwarded to the bug-report API with the required environment, error, and exception
  blocks; expected user errors are marked so they do not create reports.

### Changed

- Moved the OpenAL Soft license text to `docs/OpenAL-Soft-COPYING.txt` (the nested
  `docs/licenses/` folder is gone) and updated every bundle and documentation link.
- Removed the frame/PC/cycle counter from the desktop status bar. The in-game overlay
  still exposes the detailed counters when enabled.
- Added Serilog logging to the remaining CLI/frontend catch blocks and to the
  top-level host entry points.
- Replaced the per-component CLI/frontend archives with one bundle per system:
  `5do-win-x64.zip`, `5do-linux-x64.tar.gz`, and `5do-osx-x64.tar.gz`.
- The CLI and desktop app publish as framework-dependent single-file apphosts. The
  .NET 10 runtime is a documented prerequisite and is **not** bundled; users install it
  on their machine.
- Bundles omit PDB and XML documentation files, which are build outputs rather than
  runtime dependencies.
- Added `packaging/package-bundle.ps1` and `packaging/make-tar.py`, a reusable
  `build-bundle.yml` CI workflow, and a `release.yml` workflow that publishes the
  bundles and removes obsolete per-component assets.
- The docs workflow now publishes the curated wiki alongside GitHub Pages.
- Fixed the CI `--locked-mode` restore by regenerating RID-agnostic
  `packages.lock.json` files.

### Fixed

- The game library no longer lists the same game twice when the same disc exists in
  more than one scanned folder. Duplicate copies are collapsed by their 3DO game ID,
  preferring a readable copy and keeping the deterministic first path.
- The desktop status bar no longer shows the `frame ... PC ... cyc` counter.

## [1.0.0] - 2026-11-02

### Release

- Finalized the **v1.0 documented-compatibility** scope: 593 of 594 local discs render,
  1 known boot failure (`Crash 'n Burn` Japan), 0 not-loadable rows. M13.5/M13.6
  visual/high-resolution review and M14 high-resolution CEL research are post-1.0.
- Recorded project-owner legal/attribution sign-off under the FreeDO modified GNU LGPL
  as free, open-source donationware (non-commercial; voluntary donations only).
- Published the `v1.0.0` GitHub release with portable win-x64/linux-x64 archives and
  SHA-256 checksums: <https://github.com/purelogiccode/5DO/releases/tag/v1.0.0>.
- Linux x64 validation (2026-11-02): full test suite **1,473/1,473**, CLI smoke,
  a 3,000-frame Wolfenstein boot, non-silent audio, and the frontend `--smoke-test`
  on Linux Mint 22.3. The GL probe timed out under llvmpipe, so Linux GPU presentation
  is preview/best-effort.

### Documentation

- Added the MkDocs Material documentation site at
  <https://purelogiccode.github.io/5DO/> with a dark theme, left navigation, search,
  strict link validation, and GitHub Pages deployment.
- Added the curated [5DO wiki](https://github.com/purelogiccode/5DO/wiki) with
  installation, quick-start, FAQ, troubleshooting, compatibility, build, contributing,
  and legal pages.
- Added installation, FAQ, privacy, roadmap, and documentation-maintainer guides.
- Added a filterable compatibility browser with per-game grouping, status, region,
  category, and A–Z filters, final-frame screenshots, per-disc evidence, and manual
  grade badges. The page data is generated from the committed compatibility Markdown
  by `tools/generate-compat-site.py`, and the docs CI job checks that it is current.
- Rewrote the README with badges, a feature overview, platform support, quick start,
  compatibility/performance snapshots, documentation links, and legal notes.
- Added `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SUPPORT.md`, issue forms, and a pull
  request template.

### Build and CI

- Fixed the missing embedded game database in CI by tracking
  `src/FiveDo.Storage/Data/GameDatabase.xml` and anchoring user-data ignore rules.
- Fixed trimming warnings in the diagnostics bundle.
- Fixed cross-platform instance locking on Linux and macOS.
- Adjusted the diagnostics bundle test to skip user-name assertions when
  `Environment.UserName` is shorter than three characters; the scrubber intentionally
  ignores short names to avoid replacing common substrings. This lets the full suite
  pass on the Linux `vm` test account (1,473/1,473).
- Pinned the .NET SDK to 10.0.301 and added NuGet lock files with locked-mode restore.
- Added a CI aggregate gate, CodeQL, dependency review, docs deployment, and
  OpenSSF Scorecard publishing.
- Enabled secret scanning with push protection, private vulnerability reporting, and
  branch protection on `master`.

### Added

- SYS-01 multi-track discs and CD-DA: `ITrackedDiscSource` exposes the CUE/CHD
  track table and native 2048/2336/2352-byte sectors. `CueDiscImage` uses the
  MAME-compatible CHDSharp parser for multi-file/multi-track `INDEX`/`PREGAP`/`POSTGAP`
  layouts; `ChdDiscImage` exposes CHD audio tracks and byte-swaps Red Book samples back
  to little-endian. `CdromDevice` now builds a multi-track TOC and implements READ TOC
  (track and `0xAA` lead-out), READ SUB-Q, MODE SET/MODE SENSE block pages, 24-bit
  READ_DATA counts, PLAY_AUDIO_MSF/TRACK position tracking, and 2352-byte digital-audio
  reads. `disc tracks` reports every CUE/CHD track in text and `--json`. New tests cover
  multi-track CUE, CHD audio, TOC/lead-out, MODE SET, raw audio reads, Sub-Q, and
  playback position.
- AUD-05 CD-DA mixing and volume: CD-DA is mixed into the 44.1 kHz DSP output through
  `CdAudioVolume` with `CdAudioMuted`; the CD save-state section is version 4 and records
  the mode, position, volume, and mute. Settings > Audio adds a CD-DA slider and mute
  check, and `run --cd-volume`/`--mute-cd` expose the same controls headlessly. Tests
  verify mix level/mute output, settings validation, and state roundtrip.
- SYS-02 multi-disc playlist and live swap: `DiscPlaylist` loads M3U/M3U8 playlists with
  `#EXTINF` titles and relative paths. File > Swap Disc and **F3** advance the playlist
  without resetting the machine, or open a one-off disc. The guest inject command
  (`0x07`) restores the Opera tray/disc/spin/ready bits and media-access poll. CLI adds
  `disc playlist`, `run --playlist`, `--swap-at N`, and `--swap-disc`.
- SYS-02 ODE eject handling and playlist editing: `CdromDevice` exposes
  `GuestEjectCount`, `TrayOpen`, and `DiscPresent`; `CoreRunner` raises
  `GuestDiscEjected` on the core thread. With `AutoSwapOnEject` enabled (default), a
  guest eject advances to the next playlist entry like an ODE; without a playlist the
  frontend prompts for **F3**. **File > Playlist Editor...** adds, removes, reorders,
  imports, and saves extended M3U files, and disc images or playlists can be dropped on
  the window. `DiscPlaylist` gains `Create`, `Add`, `RemoveAt`, move, and save methods.
  A two-disc `D (USA, Europe)` run swapped at frame 300 and continued to frame 600, and
  a post-swap save-state roundtrip is covered by tests.
- SYS-03 PAL/NTSC region modes: `VideoRegion`/`VideoRegionProfile` add NTSC
  320x240@60, PAL1 320x288@50, and PAL2 384x288@50. `Quartz` uses the region's
  312-line field and 15,600 VDL events/second for PAL, `Vdlp` maps visible lines from
  scanline 21/22, and `FiveDoMachine` runs 250,000-cycle fields with region-sized
  output. `CoreRunner` paces PAL audio at 50 Hz. Settings > Emulation > Video region,
  `AppSettings.Region`, and CLI `--region auto|ntsc|pal1|pal2` select the mode; the CLI
  auto-picks PAL1 from a PAL BIOS. Save-state options v6 records the region and warns
  on mismatch. `AutoRegion` (default on) follows the resolved BIOS and switches a
  running machine between frames, so opening a PAL title does not require a manual
  region change. `FiveDoMachine.SetVideoRegion`/`Quartz.SetRegion` make the switch
  without recreating the machine. A per-game `RegionOverrides` map and Settings >
  Emulation > Region override pin a disc to NTSC/PAL1/PAL2, and loading a state written
  under another region switches the machine to that region. Battle Chess Europe renders
  320x288 at 50 Hz, and a 300-frame capture is exactly 6.000 seconds of 44.1 kHz audio.
- FND-02 settings schema versioning: `AppSettings.SettingsVersion` / `CurrentVersion = 2`
  are written on save; unversioned and v1 files are normalized on load. Malformed
  settings are copied to `settings.json.invalid-<timestamp>.bak` before defaults are
  used, and renderer/timing/NVRAM/OSD/clock/CD-DA values are validated. `GameProfiles`
  stores per-game timing/CD-DA snapshots keyed by game ID. CLI `settings validate` and
  `settings migrate` inspect or normalize the file. Atomic writes are unchanged.
- UX-15 portable mode: `PortablePaths` resolves the data directory from `portable.flag`,
  `--portable`, or `FIVEDO_DATA_DIR`. A portable run keeps settings, NVRAM, states,
  cheats, library state, and logs beside the executable; the explicit data directory
  enables separate instances. Named profiles use `--config-profile <name>` /
  `FIVEDO_PROFILE` and live under `profiles/<name>/`; `settings profiles` lists them.
  `InstanceLock` opens `<data>/5do.instance.lock` exclusively so a second desktop
  process reports the owner and exits instead of racing settings/NVRAM writes;
  `FIVEDO_ALLOW_MULTIPLE=1` bypasses the check. A profile selector/import-export UI
  remains pending.
  - CORE-04 CD command transcripts: `CdromCommandTranscript` captures each command's
  opcode, parameters, status bytes, poll, drive status, and frame; `run --cd-transcript
  <path>` writes the transcript. Unsupported/unknown commands now return the Opera
  illegal-request status instead of silently doing nothing, the guest RESET command
  restores the default transfer state and sector size, and `PrefetchingDiscSource`
  read-aheads native track sectors so CD-DA does not decompress on the sample clock.
- SYS-18/UX-20 full per-game profile: `GameProfile` now carries BIOS MD5, fix mask,
  video filter, high-resolution mode, six PBUS devices, and NVRAM mode/version in
  addition to timing/region/CD-DA. `CreateEffectiveForGame` deep-copies the override
  maps so applying a profile cannot mutate live settings; the desktop uses the effective
  BIOS/fix/input/filter/high-resolution/NVRAM values and the CLI applies profile
  fix/high-resolution. Cheat fields, inherit/reset, and live application remain.
- SYS-20 Redump DAT matching: `RedumpDat` parses the Redump/No-Intro XML
  `<datafile><game><rom>` format and normalizes/validates CRC-32, MD5, and SHA-1.
  `DiscHealth` hashes each native track and requires size plus every supplied DAT hash.
  `disc verify --dat <path>` adds `dat.knownDump`/`dat.gameName`/per-track hashes to the
  JSON result and exits 1 on a mismatch. A synthetic ISO/DAT match and a one-byte
  mismatch were verified.
- CORE-09 fix parity audit: [`docs/FixParity.md`](docs/FixParity.md) inventories every
  4DO `FIX_BIT_*`, its IDs, and the 5DO mapping. Timing-6 (Alone in the Dark) and
  GraphicsStepY (Samurai Shodown) are explicitly retired in favor of the generic CEL
  models, with byte-identical forced-bit evidence; DinoPark, Microcosm, and Super Street
  Fighter II Turbo retain their mappings. `GameCompatibilityTests` locks every ID.
- VID-06 overscan crop: `AppSettings.OverscanPixels` (0-32) crops every edge before
  presentation and native screenshots. `VdlFrame.CopyCroppedFrom` preserves each line's
  palette, background, output-control word, and DMA flag. Settings > Video > **Overscan
  crop** offers None/4/8/12/16/24 px. The crop is presentation-only: frame hashes,
  input, audio, and save states are unchanged. Per-game presets and void patterns remain.
- SYS-04/CORE-13 Japanese BIOS and Kanji font classification: `BiosLibrary` now
  recognizes 1 MB Kanji font ROMs by their 3DO volume-header signature and classifies
  them as secondary BIOS2 images, so a font can no longer be selected as a primary
  BIOS. `BiosCatalog` adds the FZ-1J, FZ-1J (no RSA), FZ-10J, and FZ-1J Kanji font
  hashes, and secondary selection prefers the matching FZ-1/FZ-10 family. WorldCup
  Super Stadium now renders with the FZ-10J BIOS plus its Kanji font ROM; Crash 'n Burn
  (Japan) remains the only known boot failure.
- SYS-20 disc integrity verifier: `DiscVerifier` reads every native data/audio sector,
  reports the first LBA errors, verifies the sector count, and computes an FNV-1a
  content hash. CLI `disc verify <path> [--json]` exits 1 on failure. Redump DAT
  matching and a UI badge remain.
- UX-15 profile selector: `PortablePaths.ProfileName` falls back to
  `<base>/default-profile.txt`, and Settings > Paths selects a profile, sets the
  next-launch default, creates a profile from current settings, opens the profiles
  folder, and imports/exports settings JSON. UX-15 is complete; installer integration
  remains under UX-16.
- UX-13 game metadata editor: `LibraryMetadataStore.Upsert` and `Remove` manage offline
  records by game ID or path, and **File > Game Metadata...** edits title, developer,
  publisher, year, genre, regions, players, and description for the current disc. Saving
  refreshes the library; Clear Metadata removes the record. External providers and
  media attachments remain.
- UX-06 movie frame editor: `MovieEditor` gains `SetFrame`, `SetButton`, `InsertFrame`,
  and `RemoveFrame`. **File > Movie Editor...** lists frames with player-1 buttons and
  supports apply, insert-copy-after, delete, trim-after, and Save As. Lua, an input
  timeline, and multiplayer display remain.
- CORE-12 parser fuzzing: deterministic mutation tests cover save states, random ISO/CHD
  headers, and CUE text. Mutated states report `InvalidStateException`; random disc
  headers report `DiscImageException` or another documented typed error. A dedicated
  fuzz project and nightly corpus remain.
- SYS-18/UX-20 per-game profile editor: `GameProfileJson` exports/imports timing,
  region, CD speed, CPU multiplier, and CD-DA settings with value normalization.
  Settings > Emulation saves, deletes, imports, and exports the current disc's profile;
  `AppSettings.CreateEffectiveForGame` applies it at machine creation without changing
  live settings, and `run/trace --game-profile` applies one headlessly. BIOS/fix/filter/
  high-resolution fields and inherit/reset remain.
- AUD-02 desktop WAV recording: `TeeAudioSink` mirrors the DSP stream to live output
  and a WAV writer. **File > Record Audio...** starts/stops a capture without pausing
  emulation, keeps recording across audio-device changes, and finalizes the WAV header
  on stop. Per-channel mixing and spectrum analysis remain.
- VID-09 GIF recording: `GifRecorder` writes GIF89a animations with a fixed 3-3-2
  palette, NETSCAPE looping, and a 2-50 fps capture accumulator. CLI
  `run --record-gif/--record-fps/--record-frames` adds `gifPath`/`gifFrames` to JSON, and
  **File > Record GIF...** starts/stops a live capture while temporarily disabling
  presentation frame skip. MP4/WebM, audio, and the replay buffer remain.
- VID-14 screenshot gallery: `ScreenshotLibrary` parses game/frame/time/native metadata
  from capture file names, lists them newest first, and deletes captures.
  **File > Screenshot Gallery...** shows thumbnails and supports open, copy path,
  refresh, and two-click delete. Filters, compare, and export remain.
- CORE-15 state diff: `StateDiff` compares two states section by section with
  presence, version, uncompressed length, FNV-1a hash, first differing offset, and
  differing-byte count. CLI `state diff <a> <b> [--json]` prints the report without
  loading either state into a machine.
- FND-03/CORE-14 save-state format v3: the header now declares feature flags and an
  up-front section table (id, version, flags), with duplicate/version/entry validation.
  `FiveDoMachine.UnknownSectionPolicy` selects warn-and-skip or reject for unknown
  sections. v1 and v2 states remain readable, and the options section records the live
  video region. The inspector understands both legacy and v3 headers.
- FND-08/UX-17 diagnostics bundle: `DiagnosticsBundle` writes a privacy-scrubbed zip
  with a versioned manifest, environment, sanitized settings, recent logs, and optional
  state/frame/replay evidence. **Help > Save Diagnostics Bundle...** captures the live
  state and frame; `diagnostics bundle` exposes the same archive with `--out`, `--state`,
  `--frame`, `--movie`, `--settings`, `--logs`, and `--notes`. Home/app/temp paths, the
  account name, and path-valued settings keys are removed. Typed error codes and the
  compatibility-report form/upload remain.
- AUD-01 audio device and buffer latency: `OpenAlAudioOutput` enumerates OpenAL Soft
  playback devices, accepts a selected device name and a 20-500 ms buffer target, and
  derives buffer count, prefill, and ring capacity from that target. Settings > Audio
  adds the device combo, **Refresh**, and latency box; changing either recreates only the
  host output while emulation continues. CLI adds `--audio-device`, `--audio-buffer`,
  and `audio devices`. The status bar and run JSON report estimated latency.
- SYS-18/UX-07 per-game input devices: `InputDeviceOverrides` stores a six-device PBUS
  list per game, `ResolveInputDevices`/`ApplyInputDevices(input, gameId)` honor it, and
  Settings > Emulation can save or clear the override for the current disc.
  `GameControlDefaults` seeds lightgun profiles for Crime Patrol, Mad Dog II, Who Shot
  Johnny Rock, The Last Bounty Hunter, Shootout at Old Tucson, Space Pirates, and Drug
  Wars, plus an Orbatak trackball profile, when `AutoInputDevices` is enabled. Existing
  user overrides are never replaced.
- SYS-15 pointer routing and calibration: `PointerPort` routes host mouse/lightgun input
  to all pointer devices or one controller port, and `PointerScale`/`PointerOffsetX`/Y
  apply a native-pixel calibration with a reset control in Settings > Emulation. This
  gives multiplayer lightgun sessions independent aim points and handles bezels/overscan.
- UX-23 input display: the game view shows a bottom-left frame, lag, and skip counter
  plus the selected controller's buttons decoded from the current PBUS packet. A lag
  frame is one without a guest PBUS DMA read. **F2** or **View > Input Display** toggles
  it; `ShowInputDisplay` and `InputDisplayPlayer` (ports 1-6) persist, and the running
  core picks up a player change immediately.
- UX-13 library metadata, favorites, and playtime: `LibraryState`/`LibraryStateStore`
  persist favorites, launch counts, last-played timestamps, and play time in
  `library-state.json`; path-keyed records migrate to game-ID keys. `LibraryPlaytimeTracker`
  measures running emulation only and flushes every 60 seconds. `LibraryMetadata`/
  `LibraryMetadataStore` read an optional offline `library-metadata.json` overlay
  (title, developer, publisher, year, genre, region, players, description) keyed by
  game ID or path; Settings > Paths chooses the file. The scanner now carries the 4DO
  database's year/publisher/region. `LibraryQuery` adds All/Favorites/Played/Unplayed
  filters and Title/Recently played/Most played/Release year/Publisher sorts. The game
  list adds star toggles, metadata/play-time text, and the filter/sort controls. 13 new
  tests cover state, migration, pruning, store corruption, tracker timing, metadata,
  filters, search, and sorts.
- UX-19 OSD notifications and the in-game quick menu: `FiveDo.Host.Osd` provides a
  bounded, time-expiring notification list with validated position/opacity/duration
  options. The game view shows colour-coded toasts for save/load, slot changes, rewind,
  fast-forward, screenshots, reset, and settings. `F4` or the gamepad Select+Start
  chord opens a quick menu that pauses the game and offers resume/pause, save/load,
  rewind, fast-forward, screenshot, reset, cheats, settings, stop, and close; Up/Down/
  Home/End and Enter navigate, and closing resumes only when the game was running.
  Settings > Video edits OSD enable, position, opacity, duration, and the quick-menu
  toggle.
- UX-12 BIOS/NVRAM manager: **File > BIOS / NVRAM Manager...** opens a two-tab window
  that lists and classifies BIOS images, imports validated `.bin`/`.rom` files without
  overwriting different images, sets BIOS1/BIOS2, pins or clears a per-game BIOS
  assignment, and lists shared/per-game NVRAM images with validation, game metadata,
  version, size, and modification time. The NVRAM tab backs up one image or the whole
  layout, imports a validated 32 KB image, resets an image to a fresh volume, and
  deletes an image; destructive actions require a second confirming click.
  `BiosInventory` and `NvramInventory` keep the file operations testable and use
  atomic writes for NVRAM changes.
- SYS-15 input devices: six PBUS ports can each select a joypad, flightstick, mouse,
  lightgun, arcade lightgun, Orbatak trackball, or no device. `PbusChainEncoder` emits
  Opera's exact daisy-chain records (joypad, flightstick, mouse, lightgun, arcade
  lightgun, Orbatak trackball/buttons) and pads them with `0xFF`; the legacy 4DO packet
  remains the default while every port is a joypad. Settings > Emulation > Input
  devices and the CLI `--input-device`/`--pbus-format` expose the selection, the
  desktop pointer drives the first mouse/lightgun/trackball port with a lightgun
  crosshair, and `run --json` reports `inputDevices`. `PbusDecoder` now detects chain
  packets for TAS input display.

### Fixed

- Opera parity batch 1 and OP-14: VDLP now keeps the retained head separate from the
  active successor cursor, follows zero entries, processes a zero-persist successor on
  the same line, and saves/migrates state version 3; ARM immediate rotates update the
  shifter carry; DSP CPU-supplied high FIFO reads return instruction memory instead of
  PRNG noise; MADAM uses the inclusive arbitrary span endpoint, stops MARIA
  scale/arbitrary work after the first pixel, treats BPP 0 as 1 bpp, honors packed
  SKIPX, reads literal LRFORM row pairs, applies blue-LSB substitution while preserving
  raw VH bits, gates CLUT/video DMA on MCTL, handles exhausted literal SKIPX, advances
  CEL origins through the XYPOSH/XYPOSL model, decodes REGCTL stride with Opera's byte
  groups, and uses decoded PIXC multiplier bits for `PDC_MFONLY`. The automatic
  `GraphicsStepY`/`BitTiming6` mappings are retired; the literal-CEL path reads the
  actual source row, and the enum values remain loadable for old states. CLIO input
  FIFOs complete before the end address is observed, reload only when the channel is
  enabled, and reset the pointer on a new start address. The Lemmings 300-frame
  differential still matches; the five-title showcase hashes are unchanged. See
  `docs/ImplementationPlan.md` Part III §13.11/§13.12 and `docs/TestCorpus.md` 1.1g.

- CD-ROM accuracy mode now models Opera's poll register: `POLREMASK` local reset,
  `POLRE` write-one-to-clear media access, reset gating for commands/status/data,
  media-access FIQ, Opera-style eject status, and state-load local reset. The default
  FreeDO-compatible mode is unchanged. CD-DA read-ahead and the READ_ID heuristic
  remain for SYS-01.
- The memory bus now models the low-ROM overlay: low reads return the active BIOS
  until the first CPU write to DRAM, VRAM writes do not clear it, reset reasserts it,
  and memory state version 2 saves/migrates the flag.
- CLIO now implements DIPIR1/DIPIR2 latches, before-reset conversion, the DIPIR FIQ,
  and XBUS access-abort rules. XBUS exposes the selected-device address, Opera mode
  returns the full poll high nibble, and poll/command writes can latch CD media
  access. The DIPIR/abort path is opt-in via `EmulatorTuning.OperaDipir`.
- CSTAT soft reset now implements Opera's reset/clear-on-zero/DIPIR-reset bits and a
  machine handler that performs an ARM soft reset (SPSR_svc/R14_svc preserved, PC=0,
  ROM overlay reasserted), MADAM/DSP soft resets, and optional XBUS/DIPIR clearing.
  The path is opt-in via `EmulatorTuning.OperaSoftReset` pending boot-transcript
  validation.
- CLIO now has its own splitmix32 PRNG for register `0x17F0` instead of borrowing the
  DSP LCG. The state is seeded from `EmulatorTuning.RandomSeed` when provided and saved
  in CLIO state version 3 with v1/v2 migration; the DSP LCG remains separate.
- Verified CHDSharp 1.6.0's Zstd support (`ChdCodec.Zstd`/`Cdzstd`, `VendoredZSTD.dll`).
  All 589 local CHDs use CDLZMA/CDZLIB/CDFLAC; no zstd fixture is present, so no code
  change or native dependency was needed.

### Added

- Disc browser and disc info (UX-11). `FiveDo.Host.DiscBrowser` mounts the Opera
  file system from any ISO, BIN, CUE, or CHD without starting the emulator, builds
  a sorted directories-first tree with sizes and LBAs, and extracts a file,
  directory, or the whole disc with cross-platform name sanitization and
  destination-root containment. `DiscInfo` reports the volume label/comment, full
  two-sector MD5, sector count, file/directory totals, 4DO database title, region,
  publisher, release year, and automatic fix mask. The desktop shell adds File >
  Disc Browser... (extract selected/all, open folder) and File > Disc Info...
  Tests cover synthetic trees, extraction, sanitization, real ISO opening, and
  missing images. See `docs/ImplementationPlan.md` Part III §13.23.

- TAS movies (UX-06). The new `FiveDo.Tas` project writes versioned `.5domovie`
  containers with one raw PBUS packet per frame, an optional starting save state, a
  JSON metadata header, CRC-32 checksums, and Brotli-compressed input. Recording wraps
  live/scripted input; playback restores the embedded state and replays packets
  deterministically. `MovieVerifier` compares frame count, final frame hash, ARM PC,
  and state hash. The CLI adds `movie info|record|play|verify|branch` and
  `run --movie-record/--movie-play/--movie-verify/--movie-no-state` (verification
  failure exits 2). The desktop shell adds **Emulation > Record Movie.../Play
  Movie.../Stop Movie**, a player-1 input display, and automatic pause at the end.
  `PbusDecoder` exposes decoded controller states. See `docs/Tas.md`.
- Per-game cheat engine (UX-04). The new `FiveDo.Cheats` project parses raw byte writes,
  typed `write8`/`write16`/`write32` writes, memory conditions, player-1 button
  conditions, and `and`/`or`/`not` combinations. `CheatStore` reads/writes atomic
  `<gameId>.json` documents (or `global.json`) and preserves invalid codes with an
  error. `FiveDoMachine.BeforeFrame` applies enabled cheats every frame, including
  fast-forward and rewind replay, and state loads keep them attached. The desktop shell
  adds **Emulation > Cheats...** and **Settings > Paths > Cheats**; the CLI adds
  `--cheat`, `--cheat-code`, `--cheat-auto`, `--cheats-dir`, and
  `cheat list|add|enable|disable|remove|import|export`. `run --json` reports
  `cheatCount`, `cheatWrites`, and `cheatPath`. See `docs/Cheats.md`.

- Rewind and fast-forward (UX-01/UX-02). `RewindBuffer` keeps compressed keyframes plus
  the exact per-frame PBUS packet, replays input deterministically after the nearest
  keyframe, clears on timeline jumps, and enforces a 256 MB default cap; the shell binds
  `R` to a one-second rewind and `Shift+F9` to a one-frame rewind. `CoreRunner` gains a
  1x-10x `SpeedMultiplier` that runs extra emulated frames per presentation tick, skips
  intermediate rendering, and mutes/reset the audio queue while active; hold `Tab` to
  fast-forward. Settings > Emulation configures the rewind window (30-300 s) and the
  fast-forward multiplier (2-10x).

- Differential harness (FND-05/CORE-11/CORE-16). `run` adds `--checkpoints`,
  `--audio-hash`, and `--state-hash`; each checkpoint records frame hash, PC,
  instruction count, sample count, audio hash, state hash, CD status/poll, DSP
  state, and CEL busy cycles. `tools/FiveDo.DiffHarness` stages the bundled
  OperaCore reference and BIOS, extracts/caches a data ISO from CHD, runs both
  engines with identical options, compares normalized frame hashes, applies
  manifest allowances, and writes JSON/Markdown/HTML reports.
  `FiveDo.DiffHarness baseline` gates changed 5DO fields. The Lemmings (USA)
  300-frame smoke matches at frame 300 (`0x110E7DC5`); see
  `docs/DifferentialHarness.md` and `docs/TestCorpus.md` 1.1g.
- Per-game NVRAM and NVRAM versions (SYS-14). `NvramStorageMode` (`Global`, `PerGame`),
  `NvramVersion` (0-9), and `NvramDirectory` select the layout: shared version 0 keeps
  the legacy `nvram.ram`, shared versions 1-9 use `nvram.<version>.ram`, and per-game
  images use `nvram/per-game/<gameId>.<version>.ram`. `NvramStore` reads migration
  fallbacks (per-game version 0, shared version, legacy) without copying, writes
  atomically, and backs up a corrupt primary instead of silently loading an older image.
  Settings > Emulation exposes the storage mode and version and restarts the machine
  safely when they change; File > Export NVRAM..., Import NVRAM..., and Reset NVRAM
  manage the current image. The CLI adds `--nvram-mode`, `--nvram-version`, and
  `--nvram-dir` to `run`/`trace`, reports `nvramPath`/`nvramMode`/`nvramVersion` in
  `run --json`, and adds `nvram path|list|export|import|reset`. Documentation is in
  `docs/Configuration.md`, `docs/CliReference.md`, and `docs/UserGuide.md`.
- BIOS manager and automatic selection (SYS-04). `BiosCatalog` recognizes the common
  Panasonic FZ-1/FZ-10/FZ-10E/FZ-10JA, GoldStar, Sanyo, patched arcade, Kanji font, and
  arcade support MD5s. `BiosLibrary.Scan` validates a folder, classifies primary and
  secondary images, detects Anvil from the ROM and Kanji/patch state from metadata or
  the file name, and reports bad files. `SelectForGame` combines game-database regions,
  known title requirements (Slayer Europe/USA, Powers Kingdom Europe, Arcade CD-ROM),
  and per-game MD5 overrides. New CLI surface: `--bios2`, `--bios-auto <folder>`, and
  `bios list|scan|select`; `run --json` reports the selected BIOS path, MD5, name,
  region, reason, and source. Settings > Paths adds the BIOS folder, primary/secondary
  paths, auto-select, and scan; Settings > Emulation adds a per-game override; File adds
  assign/clear actions. The configured BIOS remains the fallback when no folder is set.
  The five-title 3,000-frame and four known-requirement 12,000-frame smoke runs are in
  `docs/TestCorpus.md` 1.1f.
- Timing profiles (`EmulationProfile`). **Compatible** keeps the FreeDO timing
  baseline, **Accuracy** enables ARM60 N=2, the Opera CLIO timer scheduler, CEL busy
  timing, cycle-based CD reads, and the stock 2x drive, and **Performance** uses a
  1.5x CPU clock with FreeDO timing. **Custom** keeps the individual options.
  Profiles never change per-game fixes, high-resolution rendering, or the random seed.
  They are available as `--profile compatible|accuracy|performance|custom` on `run` and
  `trace`, as Settings > Emulation > Timing profile, and as `run --json` `profile`
  (derived from the actual options, so an explicit override reports `Custom`). The
  individual options remain authoritative and are recorded in save states.
- CD-ROM speed control (`CdSpeed`). The default `X2` preserves the stock drive timing;
  `--cd-speed unbounded|1x|2x|4x|8x|16x|24x|32x` (or Settings > Emulation > CD speed)
  changes the effective read speed for the cycle-based `--cd-timing opera` model.
  Sector times follow Opera's per-speed overhead table, `unbounded` publishes sectors
  immediately, and the default FreeDO timing path is unchanged. `run --json` reports
  `cdSpeed`; save states record the speed in the `Options` section (version 5) and warn
  when a state was written with a different speed.
- CD-ROM cycle-based data timing option (`CdromTimingMode`). The default
  `FreeDoCompatible` mode keeps the immediate transfer. The opt-in `OperaCycleBased`
  mode schedules each 2048-byte data sector at the stock 2x drive speed (81,246 ARM
  cycles at 12.5 MHz after Opera's overhead compensation), keeps the data and status
  poll bits clear while the drive is busy, publishes the read-data status after the
  transfer drains, and raises the XBUS CD FIQ when delayed data or status becomes
  ready. It is available as `--cd-timing freedo|opera` on `run`/`trace` and in
  Settings > Emulation, and `run --json` reports the selected mode. Save states record
  the mode in the `Options` section (version 4) and the drive clock, next-ready cycle,
  and pending status in the CD-ROM section (version 2); older states still load. The
  default path is unchanged; the smoke differential is in `docs/TestCorpus.md` 1.1d.
- MADAM CEL busy timing option (`CelTimingMode`). The default `FreeDoCompatible` mode
  keeps the synchronous draw. The opt-in `OperaBusy` mode follows `opera_madam.c`:
  the list is drawn at the next CPU tick, the status register stays busy, and the
  deadline is estimated from rendered pixels, walked texels, and list entries (nine
  million pixels per second plus 64 setup cycles per entry). It is available as
  `--cel-timing freedo|opera` on `run`/`trace` and in Settings > Emulation, and
  `run --json` reports the selected mode and remaining busy cycles. Save states record
  the mode in the `Options` section (version 3) and the pending/busy fields in the
  Madam section (version 2); older states still load. The default path is unchanged;
  the 3,000-frame differential is in `docs/TestCorpus.md` 1.1c.
- CLIO timer scheduler option (`ClioTimerMode`). The default `FreeDoCompatible` mode
  keeps the original all-sixteen-timer scan. The opt-in `OperaScheduler` mode follows
  `opera_clock.c`/`opera_clio.c`: one timer slot per four 25 MHz ticks, the `0x220`
  slack gap after slot 15, and an explicit cascade carry. It is available as
  `--clio-timers freedo|opera` on `run`/`trace` and in Settings > Emulation, and
  `run --json` reports the selected mode. Save states record the mode in the `Options`
  section and add a warning on mismatch. Quartz section version 3 stores the Opera
  slot/accumulator and Clio section version 2 stores the carry; older states still
  load. The default path is unchanged; the 3,000-frame differential is in
  `docs/TestCorpus.md` 1.1b.
- ARM60 cycle-class timing option (`ArmTimingMode`). The default
  `FreeDoCompatible` mode keeps the original N=4 timing; the opt-in
  `Arm60Datasheet` mode uses N=2 from the ARM60 datasheet/SDK and Opera. It is
  available as `--arm-timing freedo|arm60` on `run`/`trace` and in Settings >
  Emulation, and `run --json` reports the selected mode. Save states record the mode
  in an optional `Options` section; loading a state written with another mode adds a
  warning instead of rejecting the state.
- CPU clock control for the CLI and desktop: `--cpu-clock 0.5x-4x` (or an absolute
  `6.25-50MHz` value) and Settings > Emulation > CPU clock. The stock 12.5 MHz default
  is unchanged, the existing save-state ARM-clock warning still applies, and `run --json`
  reports the active clock in hertz.
- Random-seed control for the DSP PRNG: `--random-seed default|random|SEED` and
  Settings > Emulation > Random seed. The default preserves FreeDO's `0xa5a5a5a5`
  seed; a fixed value makes fresh runs reproducible.
- Frontend command-line launch options for file associations and external emulator
  frontends: positional disc / `--disc <path>`, `--bios <path>`, `-f`/`--fullscreen`,
  `--gl-backend`, `--version`, and `-h`/`--help`. A missing explicit BIOS path exits
  with code 1. Frontend usage is documented in `README.md`, `docs/UserGuide.md`, and
  `docs/Configuration.md`.
- Presentation frame skipping (`FrameSkipMode`): **Auto** (default) plus fixed
  one-in-two through one-in-five cadences. Only VDLP rendering and host presentation
  are skipped; every emulated frame still runs the CPU, CEL, DSP, timers, CD-ROM, and
  input, so game speed, audio, and save states are unchanged. Settings > Video exposes
  the policy and its tooltip explains that it is not fast-forward. Auto uses measured
  per-presented-frame work and recovers after 120 good frames.
- Optional donation banner in the game library. It links to the 5DO donation page,
  can check a saved email through the PureLogicCode donation API, hides after a
  completed donation is confirmed, and can be dismissed until the next launch.
- Configurable shared cover-art directory for the game library. Covers are matched by
  the disc file's base name (for example `Battle Chess (Europe).png`) and can live
  either beside the disc or in a folder selected under **Configuration > Settings...
  > Paths > Game covers**. Images are decoded once per file at a bounded height and
  shared by path, so duplicate discs in different library folders reuse one bitmap.
- Full-collection compatibility tooling: `tools/compat-sweep.ps1` boots every local
  disc in a fresh CLI process, records JSON/PNG/timeout evidence, and writes
  `summary.csv`/`summary.md`; `tools/generate-compat-list.py` parses the saved 4DO
  compatibility wiki into a 241-title reference and matches it against the local
  collections; `tools/generate-compat-results.py` turns a sweep CSV into
  `docs/GameCompatibilityResults.md`.
- `docs/GameCompatibilityList.md`, `docs/CompatibilitySweep.md`, and
  `docs/HighResolutionCelResearch.md` document the compatibility status scale, the
  loadability/in-game sweep, the Linux VM validation procedure, and the true
  high-resolution CEL research options.
- The first full-collection loadability sweep completed: 594 discs tested, 576
  `Loadable/Rendered`, 13 `Loadable/No video`, and 5 `Not Loadable`. The per-disc
  results are in `docs/GameCompatibilityResults.md`.
- BIOS-aware compatibility tooling: `tools/bios-probe.ps1` retries the sweep's
  failures with `panafz10-patched`, the Anvil BIOS, or any other supplied image and
  records the BIOS that produced the best result. The sweep and probe now reject the
  3DO boot starfield by requiring at least 3% non-black sampled pixels and 8 distinct
  colors, and the compatibility-list generator preserves manually reviewed 5DO
  statuses across regeneration.
- Embedded Win32 Vulkan video surface for the desktop shell. `VulkanVideoSurface`
  hosts a click-through child HWND inside the Avalonia window and presents through
  the existing FIFO swapchain, eliminating the per-frame GPU-to-CPU readback and
  `WriteableBitmap` upload for `--gl-backend vulkan`. The child surface is
  Windows-only; non-Windows platforms keep the offscreen/readback fallback.
- `fs list`/`fs extract` now read the 3DO Opera file system from ISO, BIN, CUE+BIN,
  and CHD images through the first-party `FiveDo.Storage.OperaFileSystem` parser. It
  follows multi-block directory chains and `burst`/`gap` file layouts. The Lemmings
  ISO/CHD pair produces 482 identical entries and 461 byte-identical extracted files.
- Native Win32 Vulkan swapchain presentation and `--vk-window-probe`. The optional
  Vulkan backend now enables `VK_KHR_surface`/`VK_KHR_win32_surface`/`VK_KHR_swapchain`
  for a real window, blits its rendered output into the acquired swapchain image, and
  presents with FIFO vsync. The probe writes the same timing/parity JSON as `--vk-probe`
  with `offscreen: false`, `vsyncActive`, and `vsyncBackend`. On Windows 11 / RTX 4070,
  4K sharp-bilinear measures 5.96 ms mean / 6.53 ms p99 present (including the 165 Hz
  FIFO wait) and 0.077/0.088 ms GPU with 0 managed bytes/frame; a 320x240 Accurate
  capture still matches the CPU oracle with 0 different pixels. See
  [`docs/Vulkan.md`](docs/Vulkan.md).
- `AppSettings.PreferOpenGl` is now honored: unchecking "Use the OpenGL renderer" in
  Settings starts the CPU presenter without attempting a GL context, and re-enabling
  it restores OpenGL. The status line and log identify the explicit CPU mode.
- Custom aspect ratio editing in Settings (`CustomAspect`, a positive width/height
  field) alongside the existing presets.
- Save-state format version 2 with per-section Brotli compression. Large sections
  (4 KiB and up) are compressed when the result is smaller; the section CRC remains
  over the uncompressed payload, and version-1 states still load. A 24.9 MB local
  state becomes 647,647 bytes at 300 frames and 2,001,229 bytes at 14,900 frames.
  `state inspect` reports the stored file size and marks compressed sections with
  their stored size; `StateInfo`/`StateSectionInfo` expose `Compressed` and
  `StoredLength`.
- Optional Vulkan 1.0 offscreen backend (`FiveDo.Video.Vulkan`): a two-stage
  palette/scale pipeline with build-time SPIR-V shaders, accurate/nearest/
  sharp-bilinear/CRT filters, GPU timestamp queries, and host readback. `--vk-probe`
  writes the shared GPU probe JSON and PNG captures; `--gl-backend vulkan` selects
  the optional desktop offscreen/readback path. A 320x240 Accurate probe matches the
  CPU oracle (`0xD6BD89C5`, 0 different pixels); 4K sharp-bilinear measures 0.24 ms
  mean / 1.06 ms p99 present and 0.075/0.091 ms GPU with 0 managed bytes/frame on the
  RTX 4070. See
  [`docs/Vulkan.md`](docs/Vulkan.md).
- Vulkan xBR-lv2, FSR 1.0 (EASU + RCAS), and HQx 2x/3x/4x filters. xBR runs as a
  4x pass over the GPU-expanded native frame and FSR runs EASU plus RCAS; HQx uses
  the shared CPU `FrameAssembler` + `HqxFilter` expansion and a reusable upload path.
  All three preserve top-down orientation and report `filterFallback: false`. 4K xBR
  measures 0.32 ms mean / 0.80 ms p99 present and 0.13/0.14 ms GPU, 4K FSR 0.60/1.30 ms
  present and 0.40/0.42 ms GPU, and 4K HQx 2x 6.82/10.93 ms (CPU-bound), with 0 managed
  bytes/frame on the RTX 4070.
- The required OpenGL xBR path now samples the GPU-expanded palette texture directly
  instead of uploading a CPU `FrameAssembler` copy; the 4K WGL xBR probe measures
  present 0.28 ms mean / 1.47 ms p99 with 0 renderer allocations.
- Vulkan tests: generated SPIR-V module checks for all six shaders, probe option
  parsing, split-frame xBR/FSR orientation at 320x240 and 640x480, and opt-in
  `FIVEDO_VULKAN_TESTS=1` CPU-parity/source-size-change and 4K/xBR/FSR probe
  integration tests.
- Input recording: **Emulation > Record Input** captures player-1 input to a
  frame-ordered script while a game runs and saves it to the configured save-state
  directory (or the default 5DO directory) as `<game>-<timestamp>-input.txt`. The
  recording coalesces unchanged frames and is directly replayable with the CLI's
  `--input-script` option.
- Save-state disc identity check: loading a state now reports a warning when the
  disc/game hash stored in the state header differs from the disc currently
  inserted. The state still loads; the CLI `run`/`trace` commands, the desktop
  Load State action, and the slot manager all pass the current game ID through.
- Console hotkeys: the desktop shell now dispatches the `InputProfile.Hotkeys`
  bindings (default F5 save, F8 load, F6/F7 previous/next slot, F9 frame advance,
  F10 reset, F11 fullscreen, F12 screenshot, Escape pause) before forwarding a key
  to the emulated pad. F9 uses `CoreRunner.StepFrame` to run exactly one frame and
  leaves emulation paused. `HotkeyRouter` resolves the bindings case-insensitively
  and is unit-tested.
- `disc tracks` now reports ISO, BIN, and CUE images as a single 2048-byte
  user-data track in addition to the existing CHD track list, so the command no
  longer requires a CHD container.
- OpenAL Soft LGPL compliance: `docs/OpenALSoft.md` records the notice, exact
  upstream 1.23.1 source, three-year written source offer, and relinking/
  replacement instructions; `docs/OpenAL-Soft-COPYING.txt` contains the
  complete LGPL-2.0 text. `packaging/package.ps1` copies both into every portable
  archive and lists them in `PACKAGE.txt`.
- Root `LICENSE`: the project is now distributed under the FreeDO modified GNU LGPL,
  with the FreeDO notice reproduced verbatim, the GNU LGPL 2.1 text, and the additional
  non-commercial/attribution terms. `LICENSE` is included in portable archives.
- Application usage statistics: the CLI and desktop hosts POST the application id
  (`5do`) and version to the ApplicationStats service at launch. Only those two
  fields are sent. CI/test runs and `FIVEDO_STATS=0` disable it; override the
  endpoint, key, or id with `FIVEDO_STATS_ENDPOINT`, `FIVEDO_STATS_API_KEY`, and
  `FIVEDO_STATS_APPLICATION_ID`.
- Serilog logging across the CLI and desktop hosts: rolling daily files, stderr
  console output (desktop), the in-memory **Log Viewer**, and an asynchronous
  bug-report sink that forwards `Warning`-or-higher events with environment,
  error, and exception details. Submissions are deduplicated for five minutes and
  capped at ten per minute. `FIVEDO_BUG_REPORTS=0` disables submission,
  `FIVEDO_LOG_DIR` redirects log files, and CI/test runs disable submission.
- Audio tap diagnostics: set `FIVEDO_AUDIO_TAP=<prefix>` to record the exact PCM
  queued to OpenAL (`<prefix>.wav`) plus a per-buffer CSV (`<prefix>.csv`) with
  elapsed time, frames, ring/queue depth, underruns, peak, and OpenAL errors. The
  status overlay now shows a live peak meter beside the audio counters.
- AMD FSR 1.0 (`VideoFilter.Fsr`): opt-in EASU upscaling plus RCAS sharpening in
  the OpenGL presenter, with a Settings > Video sharpness slider and MIT
  attribution in `THIRD-PARTY-NOTICES.md`.
- `tools/release-soak.ps1`: discovers the discs present on the current machine, runs
  the 36,000-frame release soak, reports absent titles as missing instead of failing,
  and can continue archived 12k states for machine-specific corpus gaps.
- Audio diagnostics: `audio analyze <wav> --json` reports format, duration, peak,
  RMS, clipping, silent frames, and DC offset. `run --json` includes the same
  statistics for `--audio wav`, plus dropped/underrun/queued/buffered counters and
  estimated latency for `--audio openal`.
- Live audio from the CLI: `--audio openal` and `--volume 0..1`. `--realtime`
  paces a `run` against the audio clock for listening and glitch tests.
- Settings > Audio has a 1 s 440 Hz OpenAL test tone and reports the device error
  when no playback endpoint is available.
- Audio-driven frame pacing in `CoreRunner`: the frame period follows the DSP
  sample count (44.1 kHz), with a rolling average, clamping, and a 60 Hz fallback.
  The status overlay shows measured/target fps.
- Bundled OpenAL Soft 1.23.1 native runtime (`Silk.NET.OpenAL.Soft.Native`) for
  all six RIDs, copied as `OpenAL32.dll` on Windows beside the CLI/frontend
  executables and included in portable archives.
- Audio regression tests: exact 44,100-sample clock across batch patterns, Quartz
  state-v1 conversion, audio statistics/WAV analyzer roundtrips, frame-pacer
  behavior, reset/state-load audio flushing, CLI JSON contracts, and an opt-in
  `FIVEDO_AUDIO_TESTS=1` OpenAL tone.
- `IAudioSink.Reset`: live backends drop their ring/queue on machine reset or state
  load so the next timeline does not replay up to ~180 ms of the old one.

### Fixed

- **Input-script button aliases.** `Start`, `Play`, and `Pause` are now accepted as
  aliases for the 3DO `P` button, and `Stop` for `X`. Scripts that used the common
  `Start` name no longer fail with `unknown button 'Start'`.
- **CLI user errors no longer file bug reports.** Expected command-line errors
  (bad arguments, missing paths, offsets outside a file, and malformed input scripts)
  are still logged and printed to stderr, but are marked as expected so the bug-report
  sink ignores them. Unexpected exceptions still report at `Fatal`.
- **Desktop Stop button.** The toolbar, menu, and in-game Stop actions called
  `PauseEmulation`, so the core thread stayed paused with the previous machine state;
  a later Start reused that state and the game could fail to resume. Stop now joins
  the core thread, flushes NVRAM, clears RAM, resets the machine, and returns to the
  library. Start or selecting a game boots from a clean state; clearing the previous
  game's RAM prevents the next boot from sticking at the BIOS wait at `PC 0x1658`.
  Returning from the library also focuses the window again, so a hidden search box
  cannot swallow game keys.
- **BIOS switch cold boot.** Loading a different BIOS while a game was resident left
  the previous game's RAM in place, so the new BIOS could stall at `PC 0x1658`.
  `OpenBiosPath` now clears CPU RAM before resetting. Verified in the desktop shell
  with Battle Chess (Europe): the NTSC BIOS shows the game's "This is not a PAL TV
  system!" screen, and `panafz10e-anvil.bin` boots to the title screen.
- **Headless controller detection.** `run` and `trace` left PBUS empty unless
  `--input-script` or `--autopilot` was supplied, so games that check the controller
  ports saw no pad. Both commands now attach a default player-1 `PbusSource`, matching
  the desktop shell. Olympic Summer Games no longer stops at the "Insert a controller
  into controller port!" screen; input-sensitive 3,000-frame hashes were re-baselined
  in `docs/TestCorpus.md`.
- **Vulkan startup fallback.** `VulkanVideoSurface.Start()` threw
  "The Vulkan surface is not attached to a window." when the shell selected Vulkan
  before the control was attached. It now records a pending start and initializes on
  attachment, so the Vulkan presenter starts normally or reports a failure through
  the CPU-fallback path instead of failing startup.
- **CHD read-ahead shutdown race.** CHDSharp 1.6.0 defers read-ahead teardown until
  in-flight hunk decompression finishes, so closing a CHD no longer produces an
  unobserved `ObjectDisposedException` from `SemaphoreSlim.Release` on the finalizer
  thread.
- **Stop/start race in the core runner.** `CoreRunner.Pause`/`Resume`/`Invoke` used
  a manual-reset event pair that could return from `Pause` before the core thread had
  actually stopped, letting the UI reset or replace the machine while the core thread
  was still running. The handshake now uses a monitor with an explicit paused state,
  and `Invoke` cannot run concurrently with `RunFrame`. Rapid stop/start cycles now
  restart games reliably; a stress test covers 50 pause/invoke/resume cycles.
- **Vulkan readback cost.** The Vulkan renderer copied the full output image to a
  host-visible buffer every frame, even when no caller read it, and the GPU timestamp
  bracketed that transfer. The readback is now recorded only when `CaptureToFrame` is
  enabled; probes and screenshots use a one-shot copy, and the GPU timestamp covers the
  render passes only. On the RTX 4070, 4K sharp-bilinear GPU time drops from 1.34 ms to
  0.075 ms and present from 1.51 ms to 0.24 ms; 4K FSR GPU/present drops from
  1.69/1.87 ms to 0.40/0.60 ms. The desktop fallback also writes the captured frame
  directly into the locked `WriteableBitmap` instead of through two intermediate
  full-frame copies, and the swapchain blit no longer stalls the queue with
  `vkQueueWaitIdle`.
- Expected environmental warnings are no longer filed as bug reports. The
  "OpenAL audio is unavailable" fallback is marked with the new
  `WithoutBugReport()` context and is ignored by `BugReportSink`; `--smoke-test`,
  `--gl-probe`, `--vk-probe`, and `--vk-window-probe` disable bug reporting entirely.
  The bug-report sink still forwards actionable warnings and errors, including
  unexpected audio failures.
- **Live OpenAL crackle.** The fill loop chose the next buffer with
  `_buffers[queued]`. After OpenAL unqueues the oldest buffers, that index pointed
  at buffers still attached to the playing source; rewriting them corrupted audio
  that was about to play, which was heard as constant cracking even though the
  underrun and dropped-sample counters stayed at zero. The loop now rents only
  released buffers from a free-buffer pool, tracks queued frames exactly, checks
  `alGetError` after every queue, and queues variable-size blocks instead of
  padding to fixed 512-frame buffers.
- **Black game canvas.** Restoring the `(float)` casts on the `glUniform2/4`
  calls prevents Silk.NET from selecting the integer overloads, which left the
  presenter's float uniforms at zero and collapsed the quad to black.
- **DSP sample cadence.** The FreeDO 8.24 scheduler over-produced samples by
  ~0.7% (444,097 instead of 441,015 for a 600-frame Lemmings boot), making audio
  sharp and constantly overfilling the live ring. `Quartz` now uses an exact
  rational DSP clock (44,100 samples per ARM second) while keeping the reference
  VDL/timer accumulators. The 600-frame captures are now 10.000 s; Opera's
  reference is 10.010 s at 59.94 Hz and the spectral peaks are unchanged.
- **Live OpenAL output.** The OpenAL context is now made current on the audio
  thread (OpenAL's current context is thread-local) and the native runtime is
  shipped. Previously `TryCreate` returned null on Windows without a system
  OpenAL installation, so the desktop shell was silent even when audio was
  enabled.
- The WAV sink buffers PCM writes instead of one file write per stereo frame,
  and it records peak/RMS/clipping during capture.
- VDLP bitmap copies now advance four bytes per pixel, matching FreeDOCore's
  `unsigned int*` source increment. The 16-bit pixel occupies one halfword of a
  32-bit VRAM word and the two halves belong to adjacent scanlines; reading
  consecutive halfwords mixed two lines, halved the horizontal resolution, and
  shifted the picture right (Alone in the Dark's intro and menu were cut off).

### Changed

- Performance hot-path pass: Road Rash's 100k-state 3D race now measures **4.20
  ms/frame total** (p99 7.40 ms) instead of 5.46 ms (p99 13.14 ms), with the frame hash
  unchanged and zero allocations. The CEL rasterizer caches per-CCB registers, uses
  row-span address counters, and skips the per-texel PLUT length check; the DSP resolves
  its instruction-memory windows before the special-register switch.
- Debug builds now compile the emulator core projects with JIT optimizations. The same
  Road Rash race measured 24.98 ms/frame (about 40 fps) in Debug before this change and
  4.30 ms/frame after it. Frontend/UI projects remain unoptimized for normal XAML
  debugging; pass `-p:FiveDoOptimizeDebug=false` to opt out.
- The Avalonia video surface coalesces core-thread render requests, so a slow UI thread
  cannot accumulate a dispatcher backlog while the mailbox keeps the latest frame.
- Fresh settings default to the optimized video/output configuration: OpenGL,
  match-window output, sharp-bilinear filtering, vsync on, integer scaling, and Auto
  frame skip.
- Recorded the distribution model as **donationware**: non-commercial,
  source-available, voluntary donations only. The v1.0 release was deferred at that
  time (superseded 2026-11-02: M14 is post-1.0 research and the documented-compatibility
  release is ready pending final release mechanics; Linux x64 full suite passed
  and GPU presentation is preview/best-effort).
- Removed the `VideoGameFileSystemParser` dependency. The `5do fs` command now uses
  the first-party `FiveDo.Storage.OperaFileSystem` reader for every container, so
  ISO, BIN, CUE+BIN, and CHD share one parser and one output contract. `fs list`
  reports the on-disc volume label (the corpus images use `CD-ROM`) rather than the
  CHD file base name.
- Tightened method visibility: `StateCrc32.Compute`, `GlBackendOption.TryParse`,
  `GlProbeOptions.TryParse`, and the `GlProbeWindow` constructor are now `internal`
  to match their internal containing types. Interface implementations, entry
  points, and the Avalonia designer hook remain public as required.
- Reorganized the production projects: domain models and enums now live in each
  project's `Models/` folder and interfaces in `Interfaces/`. Nested implementation
  details and interop structs stay with their owning types; namespaces are unchanged.
- Renamed every `async`/`Task`-returning method to the `Async` suffix, including
  Avalonia event handlers and their XAML bindings, for consistent async naming.
- Replaced the custom `Log`/`ILogSink`/`ConsoleLogSink`/`InMemoryLogSink`/`NullLogSink`
  facade with Serilog. `LogCategory` remains as the structured category property,
  and the desktop log viewer is fed by `InMemorySerilogSink`. Host entry points and
  existing catch blocks now log through Serilog; the CLI keeps JSON on stdout and
  concise errors on stderr while diagnostics go to the file and bug-report sinks.
- The Windows audio fill thread is registered as a "Pro Audio" multimedia thread
  (`AvSetMmThreadCharacteristics`) and runs above normal priority so UI and
  rendering work cannot starve it.
- Quartz save-state sections are version 2 (exact DSP cycle remainder). Version 1
  sections are still accepted and convert the legacy 8.24 sample fraction.
- The 3,000-frame boot hashes changed where the FMV/loading timing depends on the
  audio clock; the current keys and comparisons are in
  [`docs/TestCorpus.md`](docs/TestCorpus.md) 1.1 and 1.5a2.

## [1.0.0-rc.1] - 2026-10-26

Release candidate for the documented-compatibility v1.0 scope. Legal/attribution
sign-off is pending; see [`docs/ReleaseLegalReview.md`](docs/ReleaseLegalReview.md).

### Added

- Lemmings Fun 4 passcode `HNLHCIOECW` is now typed entirely with the D-pad/A
  (`docs/scripts/lem-fun4-dpad.txt`). The game shows the Fun 4 briefing at 22,600
  and starts gameplay at 23,000 (`PC 0x00083FD8`, hash `0xB7846C2D`); the state
  roundtrips (`0xEDEB1B9D` twice).
- CRT bloom in the OpenGL presenter: a 3x3 native-resolution glow around bright
  areas, controlled by `RendererSettings.Bloom`/`BloomThreshold` and a Settings
  slider.
- HQx 2x filter (`VideoFilter.Hqx`): a port of Maxim Stepin/Cameron Zemek's hq2x
  running on the CPU-expanded frame, with a C++ reference hash test.
- HQx 3x/4x filters (`VideoFilter.Hqx3x`/`Hqx4x`): generated from the 4DO hq3x/hq4x
  sources and verified against the C++ reference hashes. They are opt-in and cost
  more CPU time than HQx 2x.
- Benchmark budget gate: `FiveDo.Benchmarks --gate` and the CI job enforce
  0 bytes/frame, core p99 <= 8 ms, total mean <= 8 ms, and total p99 <= 16.667 ms.
- Optional native CPU-frame screenshot (`-native.png`) alongside the filtered GL
  screenshot, controlled from Settings > Video.
- Game-library cover art: a sibling image with the same base name as a disc
  (`game.png`/`.jpg`/`.jpeg`/`.webp` beside `game.iso`) is previewed in the
  Library window.
- Per-game filter overrides in `AppSettings.FilterOverrides`, edited on the Settings
  dialog's Emulation page and applied when a disc opens.
- Shader-source and settings tests for the CRT bloom uniforms.
- Trim-safe JSON: `AppSettings`, `InputProfile`, save-slot metadata, and every CLI
  `--json` response now use source-generated `JsonSerializerContext` metadata.
  The CLI result types are named records (`CliJsonModels.cs`) and no longer use
  anonymous-type reflection.
- Trimmed CLI publishes: `FiveDo.Cli` uses `PublishTrimmed=true` (`TrimMode=full`)
  for self-contained single-file builds, with a Windows CI smoke test. The win-x64
  audit covers `--version`, `selftest`, `bench`, `info`, `state inspect`,
  `state slots`, `fs list`, CHD boot/run, and a save-state roundtrip. See
  [`docs/Trimming.md`](docs/Trimming.md).
- `DiagnosticMethodInfo`-based RAM-write watchpoint descriptions (replaces
  `StackFrame.GetMethod`, which is trim-unsafe).
- `BenchmarkComparison` and benchmark `--baseline`/`--baseline-threshold` options:
  a same-machine relative check across core p99, total mean, and total p99 (default
  10%, exit code 4). Improvements pass; missing baseline metrics are ignored.
- Portable release archives: `packaging/package.ps1` builds
  `5do-<component>-<rid>.zip` for Windows and `.tar.gz` for Linux/macOS,
  including README/notices/licensing, a generated `PACKAGE.txt`, and the Linux
  desktop entry. CI publishes both raw folders and archives for all six RIDs.
- Trimmed Avalonia frontend: `FiveDo.Frontend.Avalonia` publishes with
  `PublishTrimmed=true` (`TrimMode=full`) for all six RIDs. The reflection-based
  `ViewLocator` was removed, every window is constructed explicitly, and all XAML
  bindings are compiled. The win-x64 single-file executable is 26.3 MB trimmed vs
  91.3 MB untrimmed.
- Frontend startup smoke test: `--smoke-test --smoke-output <path>` opens the real
  main window, constructs the settings dialog, runs one UI pass (GL hidden for
  headless CI), writes a `FRONTEND SMOKE OK` marker, and exits 0. `--version` exits before Avalonia
  initializes. CI runs the trimmed win-x64 frontend smoke test on Windows.
- Platform swap-interval support: `SwapInterval.TryCreate` resolves
  `WGL_EXT_swap_control`, GLX EXT/MESA/SGI, or `EGL_KHR_swap_interval`, and the
  renderer applies `RendererSettings.Vsync` with honest `SupportsVsync`/
  `VsyncActive`/backend reporting.
- `--gl-probe` GPU presentation probe: presents synthetic 320x240 frames through the
  real Avalonia OpenGL surface, supports a true 4K offscreen FBO, warm-up frames,
  per-stage allocation counters, and source-generated JSON. On Windows 11 with an
  RTX 4070, 4K sharp-bilinear measures GPU p99 0.089 ms and present p99 0.208 ms
  with zero renderer/mailbox allocations per frame after warm-up.
- `--gl-backend auto|wgl|angle|software` (alias `--gl-probe-backend`) selects the
  Windows renderer backend. `auto` keeps the previous WGL -> ANGLE -> software order.
- GPU-probe capture and parity: `--gl-probe-capture <path>` writes the presented
  frame as a PNG, and a 320x240 Accurate capture is compared with the CPU
  `FrameAssembler` oracle. WGL (OpenGL 4.0/GLSL 330) and ANGLE (OpenGL ES 3.0/
  GLSL ES 300) both match pixel-for-pixel (`0xD6BD89C5`), and ANGLE runs every
  filter with zero renderer allocations per frame.
- Seven additional real discs were validated for boot/render/save-state/audio:
  Gex, Need for Speed, Super Street Fighter II Turbo, Total Eclipse, Killing Time,
  Theme Park, and Return Fire. Gex, Total Eclipse, and Super Street Fighter II
  Turbo show gameplay/attract scenes; six produce non-silent 44.1 kHz stereo audio
  (Theme Park's menu is silent). Hashes and commands are in `TestCorpus.md` 1.7 and
  the matrix in `Compatibility.md` §10.
- Opt-in GPU integration test (`FIVEDO_GPU_TESTS=1`): runs the built frontend probe
  for WGL and ANGLE, checks Accurate parity and a short 4K pass. It found a
  synchronous-dispose crash when the capture consumer finished the probe while
  `OnOpenGlRender` was still running; the render path now returns safely after the
  capture callback.
- Opt-in NativeAOT publishes (`-p:FiveDoNativeAot=true`): the win-x64 CLI single
  file is 9.97 MB and passes the CLI smoke suite, `info`, `fs list`, and a 3,000-frame
  Lemmings boot matching the golden hash. The frontend publishes as a 28.8 MB
  single-file native executable plus native Skia/HarfBuzz/ANGLE assets and passes
  `--smoke-test` plus the WGL and ANGLE parity probes. Silk.NET.Core loader warnings
  remain and AOT audio is not yet validated. CI publishes and smoke-tests both AOT
  builds on Windows.

### Changed

- Adopted a documented-compatibility v1.0 release scope: supported platforms and
  titles are validated and documented, while full-compatibility work (Road Rash race
  completion, extra title scripts, Pi/arm64, installers, optional JIT) moved to the
  post-1.0 backlog. See [`docs/ReleaseChecklist.md`](docs/ReleaseChecklist.md).

- Windows ANGLE/GLES 3.0 is validated on the RTX 4070: 4K sharp-bilinear presents
  in 0.14 ms mean / 0.47 ms p99, 1080p in 0.13/0.40 ms, and HQx 4x is CPU-bound at
  10.44/14.22 ms. Raspberry Pi/GLES 3.1 and DPI validation remain.

- The CLI and the Avalonia frontend are both published trimmed for all six RIDs.
- CI runs a trimmed-CLI smoke test and a trimmed-frontend startup smoke test on
  Windows in addition to the benchmark gate.
- The Settings video page now exposes a CRT bloom slider and lists the HQx
  2x/3x/4x filter modes.
- CI runs the benchmark budget gate instead of only checking allocations.
- Docs record the tenth-pass Lemmings evidence, the HQx 3x/4x hashes, and the
  remaining work.

## [1.10.0] - 2026-11-15 - 2026-10-25

### Added

- `run --json` now reports `cdStatus` and `cdPoll`, making the static
  READ_ID-only wait state visible without a CD trace.
- `run --script-base state` shifts an input script by the loaded save state's
  frame count, so scripts can be written from frame 0 after `--state-in`.
- Per-title save-state, PNG, and WAV evidence for the five-title corpus, recorded
  in `docs/TestCorpus.md` 1.5a. Zero-frame loads, 120-frame continuations, and
  roundtrips are deterministic for every title.
- Space Ace interactive path: `X` returns to the title/menu and `A` starts the
  scene; the 15,000-frame state roundtrips and a gameplay WAV was captured.
- Alone in the Dark Begin/Resume menu and intro path; the intro is a static
  READ_ID-only wait.
- A `ScriptedPbusSource` test covering `B+Left` as two button bytes.
- `--autopilot road` pulses A/releases throttle through long-static,
  low-coverage, CD-load, and 180-frame restart-stuck states and reports
  `autopilotMenuAdvance` in `run --json`. This gets through `GAME LOADING`/`Get
  ready`, starts a new race at 80k, and cycles race/wreck/menu to 100k.
- `CdromDevice.LastReadFrame` for host load probes.

- Desktop gamepad backend: Windows XInput and Linux evdev, with hot-plugging,
  six-player mapping, analog-stick D-pad fallback, and trigger-to-shoulder fallback.
- Gamepad binding tab in the input editor.
- In-app diagnostic log viewer with level, category, search, auto-refresh, and clear.
- First-run welcome guide and error dialogs for BIOS, disc, and emulation failures.
- Save-state PNG thumbnails, shown in the Slots window.
- xBR-lv2 edge-directed 4x filter (opt-in), with sharp-bilinear finishing.
- Desktop GL GPU timer query and CPU-present timing in the FPS overlay.
- Shader source tests for the palette, scale, and xBR programs.

### Fixed

- **CD media-access wait.** Road Rash's old ~42,000 and ~92,000/100,000 stops were a
  static READ_ID-only wait, not wall pins. The CD device now raises the Portfolio
  media-access event (`0x40`) after two consecutive READ_ID polls with an idle gap;
  the game advances to `BUSTED`, race select, and a new race. The five 3,000-frame
  corpus hashes are unchanged.
- **GPU palette expansion used one CLUT index for all three channels.** Real-content
  frames appeared grayscale because the shader fetched `(R,G,B)` from the low five bits
  only. The shader now uses the red, green, and blue indices independently, matching
  `FrameAssembler` and `GpuPalette`.
- **GL screenshot readback was black** after the palette shader error; the scale pass
  also had a `vec2` uniform type mismatch that produced `GL_INVALID_OPERATION`.
- xBR now uses a CPU-expanded native-resolution source texture. This avoids a driver
  readback issue with the FBO-attached palette texture and keeps palette expansion
  pixel-identical to the CPU oracle in xBR mode.

### Changed

- Settings expose the xBR filter again.
- `AppSettings` records whether the first-run guide has been shown.
- The About dialog reports connected gamepads.
- Corrected and fixed the Road Rash diagnosis: the ~42,000 and ~92,000 stops were
  a static READ_ID-only game-side wait, not wall/rider pins. The CD media-access
  pulse advances them to `BUSTED`, race select, and a new race.
- The deferred CD read-status experiments were reverted because they changed the
  golden boot hashes; the media-access pulse keeps all five 3,000-frame hashes
  unchanged.
- Alone in the Dark's intro no longer stays static forever: A every 300 frames
  advances the man-at-desk cutscene to the room/mansion/title scenes. The media
  pulse alone does not advance the intro.
- Wolfenstein's long fresh-game load advances with A every 300 frames through
  character select to FLOOR 1-1 at 64,000 frames.
- Alone in the Dark has a scripted room movement loop with a save/load roundtrip
  (`0x44C7576B` -> two 120-frame continuations at `PC 0x0008BF00`,
  `0xE490C8C7`).

## Earlier work

See [`docs/ImplementationPlan.md`](docs/ImplementationPlan.md) for the milestone history
and [`docs/Status.md`](docs/Status.md) for the current compatibility and performance
snapshot.
