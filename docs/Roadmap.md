# Roadmap

This is the short public roadmap. The authoritative active plan is
[ImplementationPlan.md](ImplementationPlan.md), and the current position is
[Status.md](Status.md).

## Current phase

The project is at **v1.28.3** (the crash-report and dependency maintenance release on top
of v1.28.2, the Windows ReShade overlay mouse-input fix release, which follows v1.28.1,
the three-step Escape and crash-report maintenance release, which follows v1.28.0, the
Windows OpenGL presentation, pacing, and maintenance release, which follows v1.27.0, the
per-game configuration, per-game save-state, and audio-sync release).
Windows x64 and Linux x64 are the validated desktop targets; macOS arm64 renders through
Vulkan/MoltenVK; Linux arm64 and Windows arm64 pass native CLI/frontend runtime smoke.
The compatibility program is complete on the current corpus:

- **378 game-test-set titles** are classified beyond the title screen with dated evidence.
- **375 are playable**; the other three are non-retail/add-on images with documented root
  causes. The comparison has **0 `Behind` and 0 `Regression` rows**.
- 5DO is a strict superset of the **252-title peer union**, ahead of 4DO's **167** and
  Phoenix's **233** playable titles.
- Five self-contained bundles are published (Windows/Linux x64+arm64 and macOS arm64);
  Linux also has `.deb`, `.rpm`, AppImage, and Flatpak assets. The .NET 11 runtime is
  embedded, so no separate runtime is required. Intel macOS is unsupported.
- v1.28.3 fixes the Windows desktop DirectInput enumeration-worker shutdown crash
  (#71391) and the CLI `--hardware-dump` crash with closed trace writers (#71386),
  hardens the secure-token process drain test, and updates CHDSharp 1.7.10 with
  Meziantou.Analyzer 3.0.365 and Roslynator.Analyzers 5.1.1.
- v1.28.2 fixes ReShade overlay mouse input on the default Windows DXGI flip-model
  OpenGL path (#34) by keeping the local `opengl32.dll` proxy's WGL drawable as a visible
  child of the Avalonia top-level at the game-surface bounds behind the flip-model
  present window, so ReShade resolves its render HWND and mouse coordinates; the window
  procedure also uses `DefWindowProcW`.
- v1.28.1 changes Escape to a three-step shortcut (exit fullscreen and pause, stop the
  game and open the library, then close 5DO), fixes save/load while the core thread is
  stopping (#71232) across save-state/dialog/IPC paths, catches CHD/sector read failures
  during netplay disc hashing (#71195) with a Netplay error dialog, and confirms the
  OpenAL shutdown warning (#71231) is routed through `WithoutBugReport()`.
- v1.28.0 adds the native Windows OpenGL child surface with DXGI flip-model presentation
  (`WGL_NV_DX_interop`, WGL `SwapBuffers` fallback, local ReShade-style `opengl32.dll`
  proxy support, and UI ANGLE isolation), the `--library` launch flag, frame submission
  before rewind/host capture work on normal and run-ahead paths, background DirectInput
  hot-plug enumeration, and review fixes for IPC framing, orphan cheat cleanup,
  secure-token process handling, and soak/true-2x tooling. It also updates
  XenoAtom.ShaderCompiler.Build 2.0.0, CHDSharp 1.7.9, and mkdocs-material 9.8.3.
- v1.27.0 moves per-game settings to editable `game-configs/<GAMEID>.json` files with
  loose release seeds and seed-revision updates, stores save slots and autosaves under
  per-game directories with legacy migration, expands per-game emulation overrides, and
  widens audio playback sync to -512..512 ms. It also adds `settings game path`,
  **Settings > Paths > Game configs**, **Open config file** in Per-Game Settings,
  infinite-scroll library loading, and the Street Fighter II `16,8,16,8` overscan
  recommendation.
- v1.26.0 adds four-player netplay with read-only spectator slots and encrypted
  ECDH/AES-GCM transport (lobby protocol v2, signed UDP control, challenge-response relay
  auth, and optional `--netkey` direct-IP authentication), an opt-in loopback ARM60 GDB
  stub, Windows Direct3D 11 GPU zero-copy MP4 recording through Media Foundation hardware
  H.264 encoders with FFmpeg fallback, and hardened TAS movie editing, verification, and
  desktop playback. It also fixes join reconnect frame accounting and hardens
  multi-player chat, spectator traffic, lobby punch handling, and control timeouts.
- v1.25.1 is the deep-review maintenance release that fixes data-safety, emulation,
  audio, frontend, input, networking, IPC, RetroAchievements, CLI, and installer/updater
  defects; publishes the unsigned Windows x64/arm64 setup installers with association
  backup/restore and setup-update fallback; and includes per-game overscan crop overrides
  and right-click library settings menus. The 1.25.0 features remain included.
- v1.25.0 added stable per-device controller mapping profiles with player assignment,
  hot-plug preservation, global fallback, and a **Detect and map...** wizard (schema 16);
  live audio endpoint hot-plug/Bluetooth reconnect recovery with default-device fallback
  and OSD/log notices; curated AutoBahn Tokio and Eye of Typhoon timing/overscan
  recommendations; the arbitrary-CEL fast path; older-Windows Direct3D 11 shader
  compilation; and unique same-frame screenshot names. The ODE virtual-disc homebrew
  browse/launch acceptance (`SYS-31`) is complete.
- v1.24.0 adds verified automatic updates with rollback, a read-only live hardware
  inspector with JSON/PNG snapshots and diagnostics attachment, a visual patch creator for
  disc and RAM entries, safe per-game presentation/audio overrides, and the reorganized
  File/Disc/Emulation/Netplay/Tools/View/Settings/Help menus. It also hardens macOS
  Vulkan presentation/App Nap handling and the save-slot and startup-error paths.
- v1.23.0 adds in-memory runtime game patches, configurable MP4/GIF recording, private
  per-game notes, the local IPC control socket, and CEL profiling with a documented GPU
  CEL deferral.
- v1.22.0 adds source-paced VRR presentation, a paged 30/100 game library with
  cache-first startup, display-cadence/input-latency telemetry, and fixes for the
  welcome-guide BIOS folder crash (#70891) and cover-cache clear warning (#70885).
- v1.21.3 fixes the disc browser: names that store a grouping slash (`hot/cold.cel`,
  `02_mainMenu/100`) parse, fully filled directory blocks without an end marker are
  accepted, repeated names in one directory are kept with a ` (2)` suffix, and a lost
  OpenGL context recovers in place instead of filing a bug report.
- v1.21.2 fixed archive library scans: metadata comes from the ZIP/7z directory, the
  CUE sheet, and the first two data sectors, full entries use one exact-size buffer, and
  allocation failures report extraction guidance instead of an unhandled OOM
  (#70764-#70770).
- v1.21.1 was the desktop maintenance release: DirectInput gamepads, staged large-library
  startup, actionable lobby errors, high-resolution on for new desktop settings, the
  status-bar health badge removed, and the lobby server moved to GameLobby.
- v1.21.0 added desktop lobby netplay: **Netplay > Host/Join Session** offers the online
  lobby, room codes, automatic punching/relay fallback, forced relay or direct-only
  transport, room close on stop, and reconnect.
- v1.20.0 added the emulator-agnostic VPS lobby prototype: `5do netplay host|join --lobby`,
  room/join codes, WebSocket signaling, TCP control relay, UDP punch/relay, and the
  public `https://lobby.purelogiccode.com` service. The desktop lobby UI followed in
  1.21.0; XGrid has its own client, and a recorded cross-emulator session remains.
- v1.19.0 added direct-IP two-player netplay: desktop **Netplay > Host/Join Session**,
  `5do netplay host|join`, TCP compressed-state transfer, UDP delay-based lockstep, and
  reconnect from the host's current state. It retains the 1.18.x one-click FFmpeg
  installation, read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB images, optional
  FFmpeg-based H.264/AAC MP4 recording with Low/Medium/High quality, high-refresh frame
  interpolation, patterned GPU void bars, and live CPU-clock changes.
- The current release retains rolling autosave/auto-resume, ZIP/7z ISO/BIN/CUE+BIN
  containers, physical CD-DA and read-error recovery, the Steam Deck first-run layout,
  Arcade CRT, RetroAchievements, TAS movies, rewind/run-ahead, cheats, and the library.

## Next (post-1.28.3)

The full ordered backlog is in [ImplementationPlan.md](ImplementationPlan.md). The
short version:

**Compliance and evidence**

- The 2026-11-25 `REL-13` decision retains the FreeDO modified GNU LGPL as
  non-commercial donationware; the 4DO game database is a separate GPL-2.0 data
  component. `REL-12` documentation/claims consistency is complete. Official
  Debian/Ubuntu/Fedora/openSUSE archives and Flathub are not eligible under those terms.
- `REL-14` RetroAchievements hardcore client approval (request submitted; awaiting
  external review).
- `TEST-09` unique-title soak: all 414 unique titles at 30,000 frames completed. The
  1,371-image 10,000-frame tier is deferred by owner decision (2026-11-29).

**Platform and distribution**

- `PLAT-06` GLES 3.1/DPI/Tier B validation; `PLAT-17` Retina 2x and `PLAT-05` macOS
  gamepad hardware evidence. `PLAT-19` native Wayland Vulkan is blocked until Avalonia
  officially supports Wayland.
- `REL-08` AUR/AppImageHub/itch.io listings and `REL-10` EmuDeck/RetroDeck integration;
  `REL-09` Flatpak repository/sandbox diagnostics are shipped, with physical
  gamepad/audio/display-sleep acceptance remaining.
- `UX-16` signed Windows/macOS artifacts (deferred by owner decision 2026-12-17 until the
  certificate and Apple account are available).

**Product and UX**

- Landed in 1.28.3: DirectInput enumeration-worker shutdown crash fix (#71391), CLI
  trace-observer detachment before hardware dump (#71386), secure-token drain-test
  hardening, and CHDSharp 1.7.10 plus analyzer package updates.
- Landed in 1.28.2: Windows ReShade overlay mouse-input fix on the DXGI flip-model OpenGL
  path (#34), with the WGL drawable positioned as a surface-sized child behind the
  present window and `DefWindowProcW` for Unicode captions.
- Landed in 1.28.1: three-step Escape shortcut, stopping-core save/load handling
  (#71232), netplay corrupt-disc error dialog (#71195), and confirmation that the OpenAL
  shutdown warning no longer files a crash report (#71231).
- Landed in 1.28.0: native Windows OpenGL child surface with DXGI flip-model
  presentation, `--library`, presentation/input pacing fixes, and deep-review fixes for
  IPC framing, orphan cheat cleanup, secure-token process handling, and soak/true-2x
  tooling.
- Landed in 1.27.0: editable per-game config JSON files with loose release seeds and
  seed-revision updates, per-game save-state/autosave directories, expanded per-game
  emulation overrides, -512..512 ms audio sync, and Street Fighter II overscan.
- Landed in 1.26.0: four-player netplay/spectators and encrypted transport, ARM60 GDB
  stub, Windows D3D11 GPU hardware-encoder MP4 recording, TAS movie quality pass, and
  netplay reconnect/hardening fixes.
- Landed in 1.25.1: deep-review safety/correctness fixes, published Windows setup
  installers, per-game overscan crop overrides, and right-click library settings menus.
- Landed in 1.25.0: per-device controller mapping with Detect and map, live audio
  endpoint hot-plug/reconnect recovery, curated compatibility recommendations,
  arbitrary-CEL performance fast path, older-Windows D3D11 shader support, and unique
  screenshot names.
- Landed in 1.24.0: verified automatic updates with rollback, the read-only hardware
  inspector and diagnostics attachment, the visual patch creator, safe per-game settings,
  the reorganized menu bar, and the macOS Vulkan/App Nap and save-slot/startup fixes.
- Landed in 1.23.0: keyboard hotkey remapping UI and optional direct gamepad
  hotkeys, with a **Hotkeys** tab, conflict detection, persistent clear/reset,
  edge-triggered presses, and configurable dead zone/trigger threshold; save slots also
  support user names, notes, per-game filtering,
  search, sorting, and an opt-in newest-manual-slot load on game open; window geometry,
  start-fullscreen, and fullscreen-monitor selection are remembered; Privacy settings
  control automatic bug reports/statistics and can clear the saved RA token.
- `UX-40` in-app compatibility and recommended-settings panel: grade, notes, known
  issues, recommended BIOS/region/input/CEL timing, and **Apply recommended settings**.
- `UX-41` input polish: per-game bindings, optional haptics, and Set All/Clear All.
  Keyboard/gamepad hotkeys, configurable dead zone/trigger threshold, the stick response
  curve, and named input profiles with import/export are in the current build.
- `UX-43` privacy/trust: OS-keychain RetroAchievements token storage. The Settings >
  Privacy toggles, token clear, and live "What is sent" payload preview are in the
  current build.
- `UX-50` multi-player input recording/timeline. Screenshot tags/notes,
  PNG/JPEG/WebP capture, file clipboard copy, slow motion, and the all-player TAS movie
  editor are in the current build.
- `UX-39` Library 2.0: in-app metadata lookup, rich details, statistics, achievement
  progress, facets/collections, and multi-disc grouping.
- `UX-44` accessibility and couch UI: UI scale, light/high-contrast themes, screen-reader
  labels, and controller-only navigation.
- `UX-42` RetroAchievements 2.0: badge overlay, leaderboard browser, bonus sets,
  screenshot-on-unlock, and offline leaderboard queue.
- `NET-03` netplay social QoL (complete): in-session chat, ping/quality display, invite
  links, and automatic fresh-session and reconnect delay tuning. `NET-02` also fixes the
  reconnect finish race and makes a hard UDP cut end the session cleanly instead of
  aborting emulation.

**Rendering and preservation**

- `SYS-29` representative real 3DO MDS/MDF and CloneCD CCD/IMG/SUB validation is
  deferred by owner decision (2026-12-17); the readers and synthetic data/audio tests are
  complete.
- `SYS-30` user-supplied IPS/BPS disc patches for translations and bug fixes.
- `SYS-31` Opera-style ODE virtual-disc guest API (shipped in the device, CLI, and
  desktop; validated with the 3DO ODE Menu homebrew browsing and launching a disc).
- `SYS-32` xdelta3/VCDIFF patch support with LZMA/DJW secondary compression,
  `disc patch inspect`, and CHD extract-patch-re-encode.
- `VID-20` true-2x production completeness is shipped; the `VID-21` GPU CEL probe is
  deferred. `UX-53` CEL/VRAM inspection and `UX-70` capture/replay are deferred by owner
  decision (2026-12-12 and 2026-12-17).
- `VID-23` GPU zero-copy hardware-encoder recording is shipped for Windows Direct3D 11 +
  Media Foundation hardware H.264 (NVENC/QSV/AMF) with FFmpeg fallback; OpenGL/Vulkan
  interop, Linux VAAPI, and macOS VideoToolbox zero-copy backends remain tracked
  follow-ups.
- `REL-15` in-app updater signed/silent phase deferred with `UX-16` (2026-12-17);
  unsigned download/verify/stage/restart is shipped.

**Accuracy residuals (not release blockers)**

- Road Rash's long-run frame divergence from the reference core.
- Jurassic Park Interactive's default FreeDO CEL model runs the Raptor Maze ahead of the
  reference; the Opera-busy model matches the reference frame hash. Set the per-game CEL
  timing to **Opera busy** for reference pacing.
- CD command-cadence residual and audio-only BIOS CD-player transport (the TOC lists;
  playback remains a documented BIOS limitation).
- Crash 'n Burn (Japan) BIOS/dump boot limitation.

## Out of scope for 1.x

Direct-IP two-player netplay is complete (`NET-01`). The lobby/NAT-traversal service
(`NET-02`) adds room codes, UDP punching, relay fallback, and the desktop lobby UI.
Protocol v2 (`UX-66`, `UX-69`) adds three/four-player host-relayed sessions, read-only
spectators, TLS enforcement, authenticated single-use relay/UDP tokens, and end-to-end
netplay encryption. Matchmaking, pointer/peripheral-device streaming, and recorded
cross-emulator sessions remain out of scope. The following are explicitly out of scope
unless the product scope changes:

- a full debugger UI;
- official Debian/Ubuntu/Fedora/openSUSE archives and Flathub under the retained
  non-commercial FreeDO terms;
- BIOS-less/embedded boot ROM or Opera-style HLE boot (5DO requires a real BIOS);
- a custom shader pipeline;
- Discord Rich Presence;
- cloud saves;
- Android, iOS, WebAssembly, a libretro core, or Raspberry Pi;
- 4K *internal* CEL rendering (4K output upscaling is supported).

## How to help

Compatibility reports with exact BIOS/disc hashes, frame counts, and privacy-scrubbed
diagnostics are the most useful contribution right now. See
[Contributing](https://github.com/purelogiccode/5DO/blob/master/CONTRIBUTING.md) and
[Compatibility](Compatibility.md).
