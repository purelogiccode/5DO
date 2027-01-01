# 5DO Documentation

<p align="center">
  <img src="assets/logo.png" alt="5DO — 3DO Emulator" width="640">
</p>

<p align="center">
  <strong>A modern, source-available C# 15/.NET 11 emulator for the 3DO Interactive Multiplayer.</strong>
</p>

<p align="center">
  <a href="https://github.com/purelogiccode/5DO/actions/workflows/ci.yml"><img src="https://github.com/purelogiccode/5DO/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI status"></a>
  <a href="https://github.com/purelogiccode/5DO/actions/workflows/docs.yml"><img src="https://github.com/purelogiccode/5DO/actions/workflows/docs.yml/badge.svg?branch=master" alt="Documentation build"></a>
  <a href="https://github.com/purelogiccode/5DO"><img src="https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet&amp;logoColor=white" alt=".NET 11"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey" alt="Windows, Linux, and macOS">
  <a href="https://github.com/purelogiccode/5DO/blob/master/LICENSE"><img src="https://img.shields.io/badge/license-FreeDO%20modified%20LGPL-blue" alt="License"></a>
</p>

!!! important "v1.28.3 crash-report maintenance release"
    5DO is at v1.28.3. It fixes the Windows desktop DirectInput enumeration-worker
    shutdown crash (#71391) and the CLI `--hardware-dump` crash when trace writers were
    already closed (#71386), refreshes CHDSharp 1.7.10 and the analyzer packages, and
    keeps the 1.28.2 ReShade overlay mouse-input fix on the default Windows DXGI
    flip-model OpenGL path (#34), the 1.28.1 three-step Escape shortcut (fullscreen exit
    and pause, stop the game and open the library, close 5DO) and crash-report fixes
    (#71232, #71195, #71231), the 1.28.0 Windows native OpenGL child surface with DXGI
    flip-model presentation (WGL fallback and local `opengl32.dll` proxy support),
    `--library`, pacing fixes, deep-review fixes, and the 1.27.0 editable per-game config
    files and save-state directories, 1.26.0 encrypted four-player netplay, ARM60 GDB
    stub, GPU recording, TAS quality pass, unsigned Windows x64/arm64 setup installers,
    and earlier per-device controller mapping and live audio recovery.
    **Windows x64, Linux x64, and macOS arm64** are validated targets; Linux arm64 and
    Windows arm64 pass the native runtime smoke. No BIOS ROMs, game images, or extracted
    game assets are distributed here; supply legally obtained files.

## Start here

<div class="grid cards" markdown>

-   :material-download: **Install and run**

    ---

    Platform requirements, BIOS and disc setup, first run, and data locations.

    [:octicons-arrow-right-24: Installation](Installation.md)

-   :material-gamepad-variant: **User guide**

    ---

    Controls, display filters, save states, rewind, library, recording, cheats, and
    the desktop shell.

    [:octicons-arrow-right-24: User guide](UserGuide.md)

-   :material-help-circle: **FAQ**

    ---

    BIOS, disc formats, releases, performance, platforms, saves, and licensing.

    [:octicons-arrow-right-24: Frequently asked questions](FAQ.md)

-   :material-check-decagram: **Compatibility**

    ---

    Browse the 594-disc loadability sweep, filter by status and region, and open
    per-disc evidence.

    [:octicons-arrow-right-24: Compatibility browser](CompatibilityBrowser.md)
    · [:octicons-arrow-right-24: Compatibility notes](Compatibility.md)

</div>

## Choose a path

| I want to... | Read |
|---|---|
| Play games on the desktop app | [Installation](Installation.md), [User guide](UserGuide.md), [FAQ](FAQ.md) |
| Use the headless emulator or automate tests | [CLI reference](CliReference.md), [Diagnostics](Diagnostics.md) |
| Configure settings, profiles, or controllers | [Configuration](Configuration.md), [User guide](UserGuide.md) |
| Understand save states, cheats, disc patches, or TAS movies | [Save states](SaveStates.md), [Cheats](Cheats.md), [Disc patches](DiscPatches.md), [Runtime game patches](GamePatches.md), [TAS movies](Tas.md) |
| Control a running desktop session from a script | [Local IPC control](IpcControl.md) |
| Diagnose a problem | [Troubleshooting](Troubleshooting.md), [Known issues](KnownIssues.md) |
| Explore the 3DO M2 sibling core | [3DO M2 core](Create3doM2Core.md), [Implementation plan](ImplementationPlan.md) |
| Build, test, or publish 5DO | [Build and test](BuildAndTest.md), [Test strategy](TestStrategy.md) |
| Contribute code or documentation | [Contributing](https://github.com/purelogiccode/5DO/blob/master/CONTRIBUTING.md), [Developer guide](DeveloperGuide.md), [Documentation guide](Documentation.md) |
| Check the current project position | [Status](Status.md), [Roadmap](Roadmap.md), [Release notes](ReleaseNotes-1.28.3.md) |
| Read the license and attribution rules | [Licensing](Licensing.md), [project license](https://github.com/purelogiccode/5DO/blob/master/LICENSE), [third-party notices](https://github.com/purelogiccode/5DO/blob/master/THIRD-PARTY-NOTICES.md) |

## Current snapshot

**2027-01-01, 3DO M2 sibling core merged into `master`.** The pure C# `FiveDo.M2` core
is merged into `master` (branch `research/3do-m2-core` merged and deleted) with 246 M2
tests, 4,090 solution tests, and state version 30: all six Konami M2 arcade sets reach
MAME-aligned attract/gameplay checkpoints, Battle Tryst decodes live MPEG-1 FMV, and the
FZ-35S/prototype track boots signed home media to 480i banner/attract frames with home
control-port/storage devices. It is integrated into the 5DO desktop UI, CLI, library
scanner, diagnostics, and all five release-bundle workflows; CI run
[`53161696145`](https://github.com/purelogiccode/5DO/actions/runs/53161696145) passed on
`c7bb66fb` with the five bundle builds, M2 selftest checks, and Linux packages. Deeper
title/performance work and release-tag five-bundle evidence remain open. See
[Implementation plan](ImplementationPlan.md) §2.9/§4.8 and
[3DO M2 core](Create3doM2Core.md).

**2026-12-27, v1.28.3 crash-report maintenance release.** The Windows desktop DirectInput
source stores its background enumeration worker only after the thread starts and treats
an unstarted worker as stopped during shutdown, fixing the fatal `ThreadStateException`
reported on desktop exit (#71391). The CLI `run` command now detaches every machine trace
observer before closing trace streams, so `--hardware-dump` can capture the hardware
snapshot without writing CLIO reads to a disposed writer (#71386). The release also
updates CHDSharp to 1.7.10 and Meziantou.Analyzer/Roslynator.Analyzers to 3.0.365/5.1.1.
The v1.28.3 tag triggers the native release workflow that publishes the five bundles,
macOS DMG, Windows setup installers, Linux packages, and checksum manifests.

**2026-12-22, v1.28.2 Windows ReShade overlay mouse-input fix.** The Windows OpenGL
presenter keeps the local `opengl32.dll` proxy's WGL drawable as a visible child of the
Avalonia top-level at the game-surface bounds, immediately behind the DXGI flip-model
present window, so ReShade's input router finds its render HWND via `EnumChildWindows`
and maps cursor coordinates via `ScreenToClient`; overlay mouse movement, cursor
drawing, and clicks now work on the default DXGI path as well as
`FIVEDO_GL_PRESENT=wgl` (#34). The custom window procedure also uses `DefWindowProcW`.
The v1.28.2 tag triggers the native release workflow that publishes the five bundles,
macOS DMG, Windows setup installers, Linux packages, and checksum manifests.

**2026-12-22, v1.28.1 three-step Escape and crash-report maintenance release.**
Escape exits fullscreen and pauses on the first press, stops the game and opens the
library on the second, and closes 5DO on the third, resetting on resume, a non-Escape
stop, quick-menu open, or focus loss. Save/load state paths, the save-slots dialog, and
IPC save/load handle a stopping core thread cleanly (#71232); netplay disc identity and
content hashing report CHD/sector read errors through a Netplay error dialog (#71195);
and the OpenAL shutdown warning (#71231) is confirmed routed through `WithoutBugReport()`
since v1.26.0. The v1.28.1 tag triggers the native release workflow that publishes the
five bundles, macOS DMG, Windows setup installers, Linux packages, and checksum
manifests.

**2026-12-22, v1.28.0 Windows OpenGL presentation, pacing, and maintenance release.**
The Windows OpenGL renderer hosts a native click-through WGL child surface with a DXGI
flip-model swapchain (`WGL_NV_DX_interop`, with WGL `SwapBuffers` fallback) so the game
has its own swapchain, ReShade-style local `opengl32.dll` proxies stay on the game
surface while the UI prefers ANGLE, and fullscreen presentation can use Independent
Flip/VRR. The release adds `--library`, submits frames before rewind/host capture work
on normal and run-ahead paths, moves Windows DirectInput hot-plug enumeration to a
background worker, fixes IPC response framing above 64 KiB, 32-character orphan cheat
file detection, secure-token process pipe draining/timeouts, and soak/true-2x resume
tooling, and updates XenoAtom.ShaderCompiler.Build 2.0.0, CHDSharp 1.7.9,
mkdocs-material 9.8.3, and the pinned GitHub Actions. The v1.28.0 tag triggers the native
release workflow that publishes the five bundles, macOS DMG, Windows setup installers,
Linux packages, and checksum manifests.

**2026-12-20, v1.27.0 per-game configuration, save states, and audio-sync release.**
Editable `game-configs/<GAMEID>.json` files with loose release seeds; per-game save
state and autosave directories with legacy migration; expanded per-game emulation
overrides; -512..512 ms audio sync; Street Fighter II `16,8,16,8` overscan; and the
supporting settings, input, cover, and library fixes, plus the completed architecture
hardening and final deep-review fixes. The v1.27.0 tag is created and the native release
workflow publishes the release assets.

**2026-12-18, v1.26.0 netplay, debugging, GPU-recording, and TAS-quality release.**
Four-player encrypted netplay with read-only spectators, lobby protocol v2, the ARM60
GDB remote stub, Windows Direct3D 11 GPU hardware-encoder MP4 recording with FFmpeg
fallback, and the TAS movie editing/verification/playback quality pass ship alongside
reconnect-accounting and netplay hardening fixes. The 1.25.1 deep-review fixes and
unsigned Windows setup installers remain included.

**2026-12-16, v1.25.1 deep-review bug-fix and Windows setup-installer release.**
The release fixes orphan-cleanup provenance, settings secure-token preservation, profile
normalization, ODE symlink containment, VDLP/CEL/JIT high-resolution and state-loading
defects, CD-DA save/load, audio queue handling, netplay UDP source validation, IPC
timeout faulting, RetroAchievements JSON/queue persistence, CLI option validation, and
frontend netplay/audio/settings/lifecycle races. Unsigned Windows x64/arm64 setup
installers are published with association backup/restore and immutable setup-update
marker behavior, and `SHA256SUMS.txt` covers all release assets including AppImage
`.zsync` files. The 1.25.0 per-device controller mapping, live audio recovery, curated
recommendations, CEL fast path, per-game overscan crop, and right-click library settings
remain included.

**2026-12-13, v1.24.0 automatic-update, inspector, and patch-creator release.** The release
adds verified unsigned updates with rollback, the read-only hardware inspector and
diagnostics attachment, the visual patch creator, safe per-game settings, the reorganized
menus, and macOS Vulkan/App Nap plus save-slot/startup hardening. The 1.23.0 runtime
patches, recording controls, notes, IPC socket, and CEL profiling remain included.

**2026-12-12, v1.23.0 runtime-patch and IPC release.** The release adds in-memory runtime
game patches, configurable MP4/GIF recording, private per-game notes, the local IPC
control socket, and CEL profiling with the GPU CEL deferral. It also includes the
post-1.22.0 work: library completion and the Continue shelf, compatibility
badges/filter/sort, true-2x production completeness, turbo/autofire and macros, the ODE
virtual-disc desktop root, xdelta3/VCDIFF and CHD disc patches, the memory viewer and
frame-time overlay, pitch-preserving time stretch, netplay chat/delay hardening, Flatpak
repository/sandbox diagnostics, and the theme-switch fix. The post-tag audit fixed the
netplay completion/content fingerprint and stop paths, PAL2 true-2x clipping,
memory-viewer region bounds, mixed-width CPU frame tails, focus-loss turbo toggles, and
save-directory synchronization. The suite is **3,247/3,247**; Release build, format,
InspectCode, strict docs, and the desktop smoke are clean.

**2026-12-05, v1.22.0 VRR and paged-library release.** Adaptive sync now presents each
emulated field instead of re-presenting at the monitor's maximum refresh; the game
library opens with the first 30 games, on-demand `Load more` pages, and a cache-first
first page. The release also fixes the welcome-guide BIOS folder crash (#70891), the
cover-cache clear warning during an active download (#70885), and expected non-3DO disc
errors in bug reports (#70847). The suite is **2,740/2,740**; build, format, and
InspectCode are clean. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/47485015465> published 17 assets; all
13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries verify with 0 mismatches, and the
win-x64 bundle passes `selftest` 15/15, writes `FRONTEND SMOKE OK 1.23.0`, and reproduces
hash `0x110E7DC5` at PC `0x00059960`. See [Release notes](ReleaseNotes-1.23.0.md) and
[Compatibility](Compatibility.md) §10.25.

**2026-12-03, v1.21.3 disc-browser maintenance release.** The Opera file-system parser
keeps the grouping slashes that 3DO mastering tools store inside file names
(`hot/cold.cel`, `02_mainMenu/100`), accepts fully filled directory blocks without an
end-of-block marker, skips deleted records, and suffixes repeated names
(`F.IS.602 (2).cel`) so every entry is browsable and extractable. Onee-san to Issho!
Kise Kae Paradise,
3DO Interactive Sampler CD 4, 3DO Magazine, The Little House, World Cup Golf, Doraemons,
and the Game Guru/BladeForce discs now open in the disc browser. A lost OpenGL context
recovers in place instead of filing a bug report. The suite is **2,719/2,719**; build,
format, and InspectCode are clean. The tag workflow published 17 assets, both checksum
manifests verify with 0 mismatches, the win-x64 bundle reports 1.21.3 and writes
`FRONTEND SMOKE OK 1.21.3`, and its 600-frame hash is `0x110E7DC5` at PC `0x00059960`.
See [Release notes](ReleaseNotes-1.21.3.md) and
[Compatibility](Compatibility.md) §10.24.

**2026-11-30, v1.21.2 archive-scan maintenance release.** The library no longer
decompresses a whole ZIP/7z disc image to read its game ID, so scanning several large
archives no longer exhausts memory. Full entries use one exact-size buffer, and an
archive that cannot fit reports extraction guidance instead of an unhandled
`OutOfMemoryException`. The suite is **2,714/2,714**; the tag workflow published 17
assets, both checksum manifests verify with 0 mismatches, and the win-x64 bundle reports
`FRONTEND SMOKE OK 1.21.2`. See [Release notes](ReleaseNotes-1.21.2.md) and
[Compatibility](Compatibility.md) §10.23.

**2026-11-29, v1.21.1 maintenance release.** Windows DirectInput gamepads are detected
and mapped, large libraries show their first 100 games immediately and append the rest in
batches, expected lobby join failures are actionable and no longer create bug reports,
new desktop settings enable 640x480 presentation, and the status bar no longer carries the
emulation-health badge. The shared server moved to GameLobby. The suite is
**2,710/2,710**. Netplay was revalidated on LAN and cross-NAT direct and relay paths, and a
desktop host/join ran past 5,400 frames. See
[Release notes](ReleaseNotes-1.21.1.md), [Lobby service](Lobby.md), and
[Compatibility](Compatibility.md) §10.21.

**2026-11-28, v1.21.0 feature release.** **Netplay > Host Session**
and **Join Session** now offer **Use the online lobby**: create a room at
`https://lobby.purelogiccode.com`, share the six-character code, or join by code, with
automatic punching/relay fallback, forced relay, or direct only. The host closes the room
on **Stop Session**, and the dialog reconnects through the stored room token. Desktop
host + CLI join and CLI host + desktop join each completed 600 frames through the public
service. The suite is **2,694/2,694**. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46115932046> published 17 assets; both
checksum manifests verify with 0 mismatches, and the published win-x64 bundle completes a
600-frame lobby join. See [Lobby service](Lobby.md) and
[User guide](UserGuide.md#netplay-direct-ip).

**2026-11-28, v1.20.0 feature release.** An emulator-agnostic
ASP.NET Core 11 lobby service now provides room codes, WebSocket signaling, TCP control
relay, UDP NAT punching, and UDP relay fallback for 5DO and XGrid. The 5DO CLI uses it
with `--lobby`; `FiveDo.LobbyProbe` exercises the same control plane without a disc. The
public service at `https://lobby.purelogiccode.com` was validated end to end: room
create/join/delete, WebSocket signaling, TCP relay pairing, and UDP relay traffic. The
suite is **2,688/2,688**. See [Lobby service](Lobby.md) and
[ReleaseNotes-1.20.0.md](ReleaseNotes-1.20.0.md).

**2026-11-27, v1.19.0 feature release (GitHub Releases).** Direct-IP two-player netplay
is available in the desktop and CLI: host/join, TCP state transfer, UDP delay-based
lockstep, reconnect, and port/input-delay settings. A 36,000-frame two-process run with
different P1/P2 scripts matched the single-machine reference; desktop host and join were
each validated against a CLI peer. The suite is **2,677/2,677**. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45960321450> published 17 assets; both
checksum manifests verify with 0 mismatches, and the published win-x64 bundle reproduces
`0x110E7DC5` / PC `0x00059960` with `FRONTEND SMOKE OK 1.19.0`.

**2026-11-26, v1.18.1 patch release (GitHub Releases).** MP4 recording no longer requires
a manual FFmpeg setup. **Settings > Install FFmpeg**, the missing-FFmpeg MP4 prompt,
and `5do ffmpeg install` download a pinned FFmpeg build (6.1.1 Windows, 7.0.2 Linux, 6.0
macOS), verify its SHA-256, test H.264/AAC support, and install it beside 5DO when
writable (otherwise in the user data `tools/` folder). FFmpeg is still not bundled. The
installer was validated on Windows x64, Linux x64, and macOS arm64. The 1.18.1 test
assembly had **2,651 tests**.

**2026-11-26, v1.18.0 feature release (GitHub Releases).** Read-only Alcohol MDS/MDX and
CloneCD CCD/IMG/SUB images are now supported, and optional H.264/AAC MP4 recording uses
an external FFmpeg (`FIVEDO_FFMPEG`, apphost, or `PATH`) with Low/Medium/High quality.
High-refresh frame interpolation blends the two most recent completed fields at the
presentation rate; patterned void bars render on OpenGL, Direct3D 11, and Vulkan; and
CPU-clock changes apply at the next frame boundary without recreating the machine. The
release is validated on Windows desktop/CLI, Linux x64 CLI, and macOS arm64 CLI. The
active plan tracks **13 open items** and the test assembly has **2,644 tests**; see
[Status](Status.md), [Performance](Performance.md) §8.9, and [Video](Video.md).

**2026-11-26, post-1.17.1 update.** Patterned GPU void bars (`UX-33`), live CPU-clock
changes (`SYS-25`), and `UX-38` MP4 recording with Low/Medium/High quality were completed
and validated before the 1.18.0 release; native Wayland Vulkan remains deferred until
Avalonia officially supports Wayland.

**2026-11-25, v1.17.1 bug-fix release (GitHub Releases).**

- **2,610 tests** were present at the 1.17.1 release.
- **Library and renderer fixes:** a malformed ZIP now appears as an error entry instead
  of faulting the parallel library refresh; Avalonia `OpenGL FBO` failures that arrive
  through an unobserved task now switch to the CPU presenter; the core stop window is
  five seconds and reports one timeout instead of two.
- **Linux release integrity:** `SHA256SUMS-linux.txt` covers the `.deb`/`.rpm`/AppImage/
  Flatpak artifacts and `SHA256SUMS.txt` covers all five bundles and the Linux packages.
  Detached `.asc` signatures and the keyring are no longer published.
- **Rolling autosave with startup resume (1.17.0, UX-37):** one autosave under
  `<save directory>/autosave/` is written on pause, clean exit, and a configurable
  1-60 minute interval without touching manual slots. The last disc reopens at startup
  and restores the autosave only when its disc game ID and effective BIOS MD5 match;
  mismatches are refused with an actionable message.
- **ZIP/7z disc containers (1.17.0, SYS-27):** one ISO/BIN or one CUE+BIN set can be
  opened directly from a ZIP or 7z archive, with relative CUE paths and in-memory
  decompression. CHD/CDI/NRG, encrypted, multi-volume, and unsupported CUE layouts are
  refused with extraction/decryption guidance.
- **Cross-platform release check:** Windows x64, Windows arm64, Linux x64, Linux arm64,
  and macOS arm64 ran the same Wolfenstein 3D bundle test with identical 600-frame hash
  `0x110E7DC5`, PC `366944`, and PNG SHA-256; `selftest` 15/15 and the frontend smoke
  passed on every target.
- **Windows x64, Linux x64, and macOS arm64 are validated GPU targets.** Linux passes
  hardware OpenGL 4.2, Vulkan 1.2 through X11, a 600 s real-device audio soak with 0
  drops/underruns, evdev gamepads, display sleep, and the full acceptance pass on
  bare-metal hardware. macOS arm64 passes the Vulkan/MoltenVK presenter, all eight
  filters, the full suite, and a 60 fps packaged game. Linux arm64 and Windows arm64
  run the native runtime smoke.
- v1.17.1 is published on [GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.17.1)
  as one bundle per system and architecture (Windows/Linux, x64 and arm64; macOS arm64),
  each with the CLI, desktop app, and SHA-256 checksums; macOS is distributed as a DMG.
  The .NET 11 runtime is embedded in the self-contained apphosts. See
  [What's new](WhatsNew.md).

See [Status](Status.md) and [Known issues](KnownIssues.md) for the current position and
the remaining work.
## Documentation map

### Using 5DO

- [Installation](Installation.md) — source builds, CI artifacts, platform notes, data folders.
- [User guide](UserGuide.md) — desktop shell, controls, filters, saves, library, audio, logs.
- [FAQ](FAQ.md) — common questions and short answers.
- [Compatibility browser](CompatibilityBrowser.md) — filterable per-game sweep results with screenshots and evidence.
- [Compatibility notes](Compatibility.md) — BIOS, disc, input, and game-fix compatibility.
- [Game compatibility list](GameCompatibilityList.md) - 241-title 4DO reference and 5DO status.
- [5DO vs 4DO vs Phoenix](CompatibilityComparison.md) - unique-title comparison across all three emulators.
- [Game compatibility results](GameCompatibilityResults.md) - per-disc sweep evidence.
- [Known issues](KnownIssues.md) — current game, renderer, platform, and packaging limits.
- [Troubleshooting](Troubleshooting.md) — symptom-driven diagnosis.
- [Glossary](Glossary.md) — hardware, emulator, renderer, audio, and release terms.

### Reference

- [CLI reference](CliReference.md) — commands, options, exit codes, JSON, and file formats.
- [Configuration](Configuration.md) — `settings.json`, profiles, paths, input, NVRAM, environment.
- [Cover art](CoverArt.md) — online catalog, WebP pack, matching, R2 hosting, and takedown.
- [Save states](SaveStates.md) — `.tdos` v4 layout, validation, slots, and diffing.
- [Cheats](Cheats.md) - per-game code syntax, RAM search, desktop manager, and CLI.
- [Disc patches](DiscPatches.md) - IPS/BPS/xdelta3 application, verification, desktop/CLI flows, and per-game profiles.
- [Runtime game patches](GamePatches.md) - in-memory patch documents, the Game Patches window, patch-set hashes, and CLI flows.
- [Local IPC control](IpcControl.md) - opt-in named-pipe/Unix-socket protocol for Stream Deck, OBS, and scripts.
- [TAS movies](Tas.md) — `.5domovie` recording, replay, verification, branching, and editing.
- [Audio](Audio.md) — DSP clock, OpenAL output, WAV capture, tap, analysis, and pacing.
- [Video](Video.md) — VDLP, frame assembly, OpenGL/GLES pipeline, filters, and probes.
- [Vulkan](Vulkan.md) — optional Vulkan backend, SPIR-V pipeline, measurements, and limits.
- [Diagnostics](Diagnostics.md) — logs, traces, watchpoints, dumps, probes, and bundles.

### Development and maintenance

- [Architecture](Architecture.md) — dependency rules, runtime composition, and state ownership.
- [Developer guide](DeveloperGuide.md) — source map, invariants, extension points, and conventions.
- [Build and test](BuildAndTest.md) - prerequisites, build/test/format, benchmarks, publish, CI.
- [Installers and file associations](Installers.md) - Windows/Linux/macOS packages, signing, and MIME/registry hooks.
- [Test strategy](TestStrategy.md) — unit, integration, golden, differential, fuzz, and performance testing.
- [Porting notes](PortingNotes.md) — C++ to C# rules and reference quirks.
- [Reference strategy](ReferenceStrategy.md) — Opera/libopera hierarchy and differential procedure.
- [Differential harness](DifferentialHarness.md) — manifests, checkpoint hashes, reports, and allowlists.
- [Trimming](Trimming.md) — trim-safe JSON, trimmed publishes, and NativeAOT notes.
- [Documentation guide](Documentation.md) — build the site, preview locally, and publish the wiki.
- [Status](Status.md) — current position, completion estimate, and next steps.
- [Roadmap](Roadmap.md) — concise milestone summary.
- [Implementation plan](ImplementationPlan.md) - single checkbox plan: open work, completed features, blocked/residual decisions, execution order, and evidence index.
- [Release checklist](ReleaseChecklist.md) - v1.1 scope and gates.
- [Release legal review](ReleaseLegalReview.md) — attribution and distribution decisions.
- [OpenAL Soft notice](OpenALSoft.md) — LGPL notice, source offer, and relinking rights.
- [Test corpus](TestCorpus.md) - machine-specific BIOS/disc evidence commands (not committed assets).
- [PAL library validation](PalValidation.md) - Europe-only matrix captures with the documented PAL BIOS.
- [Documentation source guide](DocumentationSource.md) — conventions for editing this documentation set.

## Project links

- [Repository](https://github.com/purelogiccode/5DO)
- [Wiki](https://github.com/purelogiccode/5DO/wiki)
- [Discussions](https://github.com/purelogiccode/5DO/discussions)
- [Issues](https://github.com/purelogiccode/5DO/issues)
- [Contributing](https://github.com/purelogiccode/5DO/blob/master/CONTRIBUTING.md)
- [Code of conduct](https://github.com/purelogiccode/5DO/blob/master/CODE_OF_CONDUCT.md)
- [Security policy](https://github.com/purelogiccode/5DO/blob/master/SECURITY.md)
- [Changelog](https://github.com/purelogiccode/5DO/blob/master/CHANGELOG.md)

---

5DO is **donationware**: non-commercial, source-available software distributed under
the FreeDO modified GNU LGPL. The 4DO game database is a separate GPL-2.0 data
component. "3DO" and "Panasonic" are trademarks of their respective owners. 5DO is not
affiliated with or endorsed by them.
