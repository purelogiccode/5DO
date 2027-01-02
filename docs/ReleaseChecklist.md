# Release Checklist

**Adopted:** 2026-10-26
**Release timing:** **v1.28.3 is the current release (tagged 2026-12-27; CI and native
release workflow run from the tagged commit)**; five bundles (Windows/Linux x64+arm64 and macOS arm64), the unsigned Windows
x64/arm64 setup installers, and Linux packages are built from the same gates used for
v1.0.0, v1.1.0, and v1.2.x. macOS is published as a DMG. v1.28.3 is the crash-report and
dependency maintenance release on top of v1.28.2. v1.28.2 is the Windows ReShade
overlay mouse-input fix release on top of v1.28.1. v1.28.1 is the three-step Escape
and crash-report maintenance release on top of v1.28.0. v1.28.0 is the Windows OpenGL
presentation, pacing, and maintenance release on top of v1.27.0. v1.27.0 is the per-game
configuration, per-game save-state, and audio-sync release on top of v1.26.0. v1.26.0
was the four-player encrypted netplay, ARM60 GDB stub, GPU hardware-encoder recording,
and TAS-quality release on top of v1.25.1. v1.25.1 was the
deep-review bug-fix and packaging release on top of v1.25.0: it fixed data-safety,
emulation, audio, frontend lifecycle, input, networking, IPC, RetroAchievements, CLI, and
installer/updater defects, published the setup installers with association backup/restore
and setup-update fallback, and included per-game overscan crop overrides and right-click
library settings menus. v1.25.0 was the
per-device controller mapping, live audio recovery, and compatibility/performance
release: stable backend-scoped gamepad profiles with player assignment, hot-plug
preservation, global fallback, and the Detect and map wizard (schema 16); OpenAL
default-endpoint/Bluetooth reconnect recovery with fallback and OSD/log notices; curated
AutoBahn Tokio and Eye of Typhoon timing/overscan recommendations; the arbitrary-CEL fast
path; older-Windows Direct3D 11 shader compatibility; and unique same-frame screenshot
names. v1.24.0 was the automatic-update,
hardware-inspector, visual-patch-creator, and per-game-settings release. v1.23.0 was the
runtime-patch, recording, notes, IPC, and CEL-profiling release. v1.22.0 was the VRR and
paged-library release:
adaptive-sync presentation follows the emulated field rate, the game library opens with
30 rows plus on-demand 100-row pages and a cache-first first page, and the welcome-guide
folder/cache bug reports are fixed. v1.21.3 was the disc-browser and presentation
maintenance release: the Opera parser keeps the grouping slashes that retail discs store
inside file names, accepts fully filled directory blocks without an end marker, keeps
repeated names in one directory instead of rejecting the disc, and recovers a lost OpenGL
context in place. v1.21.2 was the archive-scan maintenance release:
the library probes ZIP/7z metadata without decompressing the whole image, full entries
use one exact-size buffer, and allocation failures report extraction guidance instead of
an unhandled OOM (#70764-#70770). v1.21.1 was the desktop maintenance release:
DirectInput gamepads, staged large-library startup, actionable lobby errors,
high-resolution enabled for new desktop settings, the status-bar health badge removed,
and the shared server moved to GameLobby. v1.21.0 added desktop lobby netplay to **Netplay >
Host/Join Session** with room codes, automatic punching/relay fallback, forced relay or
direct-only transport, room close on stop, and reconnect. v1.20.0 added the
emulator-agnostic VPS lobby
prototype with room/join codes, WebSocket signaling, TCP control relay, UDP punch/relay,
the `5do netplay --lobby` CLI, and `FiveDo.LobbyProbe`. v1.19.0 added direct-IP two-player
netplay with TCP state transfer, UDP lockstep, reconnect, the desktop dialog, and the
5do netplay CLI. v1.18.1 added one-click FFmpeg installation for MP4 recording. v1.18.0 added Alcohol MDS/MDX and CloneCD
CCD/IMG/SUB images, optional FFmpeg H.264/AAC MP4 recording with quality presets,
high-refresh frame interpolation, patterned GPU void bars, and live CPU-clock changes.
v1.17.1 fixed the malformed-ZIP library refresh, unobserved OpenGL framebuffer fallback,
and slow stop reporting, and removed Linux GPG signing in favor of `SHA256SUMS` only.
v1.16.1 added `disc audio` CD-DA extraction and `disc verify` progress/mixed-mode totals,
and recorded the optical collection/BIOS sweep. v1.16.0 added physical CD-DA playback from a host optical drive
and reports failed disc
reads to the guest instead of faulting the core, with guarded screenshot and save-slot
thumbnail writes. v1.15.0 added Steam Deck/SteamOS
first-run setup and the Arcade CRT filter, and fixed physical optical-drive discovery, a
JIT soft-reset state overwrite, and single-pad PBUS input. v1.14.2 was the packaging and
diagnostics bug-fix release for the Windows app-local MSVC runtime, AppImage update
metadata, cover-catalog HTTP fallback, and expected-condition reporting. v1.14.1 was the
deep-review bug-fix release for CHD Mode 2 native sectors, stale crop dimensions, atomic
persistence, malformed-data recovery, and shutdown/device-loss handling.
**Release definition:** v1.0 is a **documented-compatibility release**, not a
full-compatibility one. v1.1.0 was a maintenance update; v1.2.0 added features,
accuracy telemetry, and broader disc support; v1.2.1 added arm64 bundles; v1.2.2 added
interpreter/high-res/rewind performance, the opt-in managed JIT, library health and
database work, memory capacity options, and eight PBUS ports; v1.3.0 adds
480i/240p detection, deinterlacing, and field blending; v1.4.0 adds online cover art,
latency controls, unsigned-disc support, and the exact NTSC field clock; v1.5.0 adds
GPU HQx, the 24-bit VDL background, reference field-boundary timing, and CD parity.
v1.6.0 completes the 378-title compatibility matrix, tightens CD poll/speed/session
behavior, and hardens settings/NVRAM persistence. v1.7.0 adds CD subcode/Q, disc
conversion, focus-loss pausing, void patterns, pointer input scripts, macOS HID gamepads,
native macOS/arm64 runtime smoke, and DMG distribution for macOS. v1.7.1 removes the CHD
startup prefetch stall and audio underruns and refreshes the desktop/CLI/test
dependencies. v1.8.0 adds MMPX 2x and Catmull-Rom bicubic filtering, 5:4/16:9/16:10/21:9
aspect presets, and the .NET 11 / C# 15 toolchain.
v1.9.0 adds English/German localization, external metadata and media, physical
optical-drive boot, Windows DirectInput/HID gamepads, the controller preview, auto-crop,
display-sleep inhibition, Lua input scripting, the input timeline, and best-effort 4DO
`.4dosav` import/export. v1.9.1 adds seven UI languages, reversible locale switching, and
the two-step Escape pause/quit shortcut. v1.10.0 adds RetroAchievements with a managed
rcheevos engine, 3DO hashing, hardcore rules, a durable offline unlock queue,
hardcore-only leaderboard submission, rich presence, OSD notifications, and an
achievement window. v1.10.1 adds RetroAchievements save-state progress persistence, renames
the desktop apphost to `FiveDo`, and cuts time to the first window with deferred startup
work and ReadyToRun release bundles. It also adds the fullscreen pause/Escape flow, a localized loading overlay, and absolute release-note links. v1.10.2 adds CDI/NRG disc images and fixes the Windows bundle's OpenAL runtime loader name.
Ship the platforms and titles that are validated, publish an honest per-title matrix
and known issues, and move everything else to the post-1.0 backlog.

This checklist is the release gate. A checked box must have evidence (a command, CI
run, screenshot, or recorded hash), not just an intention. Update `docs/Status.md`,
`docs/Compatibility.md`, `docs/KnownIssues.md`, and `CHANGELOG.md` as items complete.

---

## 3DO M2 integration gate (unreleased, 2027-01-01)

- [x] Pure C# `FiveDo.M2` core embedded in both CLI and desktop apphosts; no native
      sidecar, MAME binary/source tree, ROMs, BIOS images, CHDs, or captures are
      tracked or bundled.
- [x] MAME BSD-3-Clause attribution, license text, and MiSTer/Portfolio
      behavioral-reference boundaries recorded in `docs/M2-Notices.md`, referenced
      from `THIRD-PARTY-NOTICES.md`/`docs/Licensing.md`/`docs/ReleaseLegalReview.md`,
      and copied into every bundle by `packaging/package-bundle.ps1`.
- [x] `FiveDo.Cli selftest` includes six media-free `m2 ...` checks; bundle workflows
      (Windows CLI, Linux CLI, Windows installed CLI) require all of them to pass.
- [x] Desktop CLI/library/input/manager/diagnostics bundle M2 tests and frontend
      `--smoke-test` pass; M2 media-gated tests skip cleanly when user media is absent.
- [x] Local 2027-01-01 bundle smoke: win-x64 ZIP (CLI `selftest` 6/6 M2 checks,
      frontend `--smoke-test`, `docs/M2-Notices.md`, no PDB/XML) and linux-x64 tar.gz
      under WSL Ubuntu (CLI `selftest` 6/6 M2 checks, `docs/M2-Notices.md`, no
      PDB/XML) passed; trimmed win-x64 CLI publish also passed all M2 selftest checks.
- [ ] Run the full five-bundle release build (`win-x64`, `win-arm64`, `linux-x64`,
      `linux-arm64`, `osx-arm64` DMG) and record the cross-platform M2 self-test bundle
      evidence for the release tag (tracked as `M2-D` in
      [ImplementationPlan.md](ImplementationPlan.md) §2.9).
- [ ] Record cross-platform M2 performance/pacing evidence (`win-arm64`, `linux-x64`,
      `linux-arm64`, and `osx-arm64` if reachable): M2 benchmark synthetic workloads plus
      at least one 950-frame attract scenario, and a desktop `M2SessionRunner` pacing
      check, recorded in Compatibility §10.41 and KnownIssues. `M2-B` measured only
      win-x64 on the reference host and the tightest gated scenarios have ~1.33x headroom.
- [ ] Run a real-device desktop M2 audio soak (`M2SessionRunner` + live OpenAL playback
      endpoint) and record fields/s, audio frames/s, dropped samples, and underruns; the
      2027-01-02 pacing check used OpenAL Soft's null device only.

## 3DO M2 performance gate (M2-B, 2027-01-02)

- [x] Final five-run acceptance sweep at commit `ca654750` on the reference host (Ryzen 9
      7900, 31 GB visible RAM, Windows 11 build 26300, .NET 11.0.1, High performance):
      all 13 gated §5 scenarios at **1.3176x-2.6372x** median real time (worst single run
      **1.3056x**), cold boot-to-window passes at 1.7579x-2.3840x, every frame hash and
      checksum unchanged (`artifacts/m2-bench/phase5/final-sweep/`).
- [x] Commit final baseline `benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json`
      (synthetic + six local 950-frame attract workloads); `--baseline --threshold 0.15`
      passes.
- [x] Debug and Release solution builds 0 warnings/0 errors; full Debug and Release suites
      **4,193/4,193** (M2 268/268); `dotnet format --verify-no-changes` clean;
      `jb inspectcode --severity=WARNING` 0 results; state version 31 and save/resume
      bytes unchanged.
- [x] M2 media-free selftests: `FiveDo.Cli selftest --json` 21/21 including 6/6 M2 checks;
      `m2 smoke --frames 30 --json` save/resume match on all six sets.
- [x] Bundle smoke from commit `ca654750`: win-x64 ZIP (extracted CLI selftest 21/21, 6/6
      M2; frontend `FRONTEND SMOKE OK 1.28.3`) and linux-x64 tar.gz under WSL Ubuntu 24.04
      + Xvfb (CLI selftest 21/21, 6/6 M2; frontend `FRONTEND SMOKE OK 1.28.3`); both contain
      `docs/M2-Notices.md` and no PDB/non-packaging XML.
- [x] Desktop runner/audio pacing: `M2SessionRunner` + `M2CoreAudioSink` with OpenAL Soft
      null device (automated Windows session has no default playback endpoint), 4 s
      warmup + 10 s measurement: Polystars 59.373 fields/s (1.0002x), 44,105.5 audio
      frames/s; Total Vice 58.885 fields/s (0.9920x), 43,691.7 audio frames/s; both 0
      dropped samples/0 underruns/0 AL errors. A real-device desktop M2 audio soak was not
      run.
- [x] Post-Phase-5 optimization passes at `5e634b85` and `d153ff87` improved 12/13 gated
      scenarios to **1.3564x-2.9034x** median real time (worst single run **1.3318x**)
      with synthetic medians CPU 53.73 ms (~169.2 MIPS), solid TE 9.70 ms, textured
      point TE 5.25 ms, and machine 538.00 ms / 5.636x; frame hashes/checksums and state
      version 31 unchanged, 15% baseline gate passing. The committed baseline JSON stays
      the Phase-5 `ca654750` capture used for regression gating.
- [x] Third post-Phase-5 pass (`488dc39b`/`29f4870d`): generic `WalkEdgesCore` span
      dispatch, zero-length span skip, point PerspectiveZ blend 1/3 kernels,
      depth-specialized bilinear readers, compressed TEXLOAD full-word constant runs,
      DSPP inline data-RAM paths, and interpreter normal-instruction abort-poll removal.
      Paired TC0 gameplay-window medians -3.2% to -5.9% with unchanged checksums and
      byte-identical save states; the five-run absolute sweep ran under concurrent external
      host load (raw 1.26x-2.68x; synthetic CPU 59.17 ms vs 53.73 ms quiet), documented in
      the benchmark README. Full Debug/Release suites 4,193/4,193, M2 268/268,
      format/InspectCode clean, state version 31, 15% baseline gate passes for synthetic
      and isolated local attract runs.
- [x] Update benchmark README, Compatibility §10.41, KnownIssues, Status,
      ImplementationPlan M2-B, and README status table; residual gaps are outside M2-B
      (`M2-A`/`M2-C`/`M2-D`/`M2-E`, optional cross-block linking). Cross-platform
      perf/pacing evidence and the real-device audio soak are open `M2-D` items above.

## 1.28.3 crash-report and dependency maintenance gate

- [x] Fix the desktop DirectInput enumeration-worker shutdown crash (#71391): store the
      worker only after `Thread.Start()` succeeds, reset enumeration state on any start
      failure, treat an unstarted thread as stopped instead of calling `Thread.Join`, and
      keep native DirectInput state alive if disposal runs on the worker itself.
- [x] Fix the CLI `--hardware-dump` crash with trace writers (#71386): detach CLIO,
      CD-ROM, MADAM/CEL, KPRINT, RAM-watch, and FIQ trace observers before disposing trace
      streams on both success and failure paths, so `HardwareInspectorSnapshot.Capture`
      cannot write CLIO reads to a closed `StreamWriter`; cover the combined trace
      writers and hardware dump with a CLI regression test.
- [x] Harden the secure-token process drain helper/test (10-second completion window,
      1,000-line fixture), and update CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and
      Roslynator.Analyzers 5.1.1 with refreshed RID-agnostic lock files.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, lock files, README, release
      notes, AppStream metadata, MkDocs navigation, changelog, what's-new, wiki, and
      active docs to 1.28.3.
- [x] Full Debug and Release suites **3,797/3,797** each; Debug/Release build
      0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
      `jb inspectcode --severity=WARNING` 0 results, `mkdocs build --strict` and
      compatibility-site data check success, and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.28.3`) clean.
- [x] CI, docs, CodeQL, Scorecard, and platform runtime workflows green on `master` before
      tagging: CI [`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491),
      Docs [`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489),
      CodeQL [`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361),
      Scorecard [`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358),
      and Platform runtime [`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377)
      passed on `d6c6a616`.
- [x] Tag `v1.28.3`; release workflow
      [`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428)
      (attempt 2 after a macOS runner queue cancellation) published 19 assets: five
      bundles, macOS DMG, both Windows setup installers, Linux
      `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak packages, and both checksum manifests.
- [x] Download and verify every published asset/checksum: **17/17** `SHA256SUMS.txt` and
      **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64
      bundle reports `5DO 1.28.3`, passes `selftest` (`ok=true`) and
      `FRONTEND SMOKE OK 1.28.3`, and contains 0 PDB/XML files; results recorded in
      [Compatibility.md](Compatibility.md) §10.40 and [Status.md](Status.md).
- [x] Update the AUR `PKGBUILD` checksums from the published Linux tarballs
      (`2aaec119...` x64, `21b10dc2...` arm64) and refresh
      [LinuxDistribution.md](LinuxDistribution.md).

## 1.28.2 Windows ReShade overlay mouse-input fix gate

- [x] Fix ReShade overlay mouse input on the default DXGI flip-model OpenGL path (#34):
      keep the local `opengl32.dll` proxy's WGL drawable as a visible child of the
      Avalonia top-level at the game-surface bounds immediately behind the flip-model
      present window, so ReShade resolves its render HWND with `EnumChildWindows` and
      maps cursor coordinates with `ScreenToClient`; use `DefWindowProcW` for Unicode
      window captions.
- [x] Validate the Windows ReShade proxy path: `--gl-probe` with ReShade 6.9.0 as the
      local `opengl32.dll` reports `ok=true` on `DXGI flip-model + WGL swap hook`; child
      window enumeration shows the WGL drawable as a visible child of the Avalonia
      top-level at the same bounds as the present child and behind it in Z-order; the
      overlay input router's child lookup and coordinate conversion resolve correctly.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, lock files, README, release
      notes, AppStream metadata, MkDocs navigation, changelog, what's-new, wiki, and
      active docs to 1.28.2.
- [x] Full Debug and Release suites **3,792/3,792** each; Debug/Release build
      0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
      `jb inspectcode --severity=WARNING` 0 results, `mkdocs build --strict` and
      compatibility-site data check success, and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.28.2`) clean.
- [ ] CI, docs, CodeQL, Scorecard, and platform runtime workflows green on `master` before
      tagging (Docs [`51157729628`](https://github.com/purelogiccode/5DO/actions/runs/51157729628),
      CodeQL [`51157729999`](https://github.com/purelogiccode/5DO/actions/runs/51157729999),
      Scorecard [`51157729436`](https://github.com/purelogiccode/5DO/actions/runs/51157729436),
      and Platform runtime [`51157729208`](https://github.com/purelogiccode/5DO/actions/runs/51157729208)
      passed on `527f8e42`; CI [`51157731256`](https://github.com/purelogiccode/5DO/actions/runs/51157731256)
      macOS job queued).
- [x] Tag `v1.28.2`; release workflow
      [`51157736171`](https://github.com/purelogiccode/5DO/actions/runs/51157736171)
      published 19 assets: five bundles, macOS DMG, both Windows setup installers, Linux
      `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak packages, and both checksum manifests.
- [x] Download and verify every published asset/checksum: **17/17** `SHA256SUMS.txt` and
      **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64
      bundle reports `5DO 1.28.2`, passes `selftest` (`ok=true`) and
      `FRONTEND SMOKE OK 1.28.2`, and contains 0 PDB/XML files; results recorded in
      [Compatibility.md](Compatibility.md) §10.39 and [Status.md](Status.md).
- [x] Update the AUR `PKGBUILD` checksums from the published Linux tarballs
      (`7d82589b...` x64, `7e3f527b...` arm64) and refresh
      [LinuxDistribution.md](LinuxDistribution.md).

## 1.28.1 three-step Escape and crash-report maintenance gate

- [x] Implement the three-step Escape shortcut: first press exits fullscreen and pauses
      the game, second stops the game and opens the library, third closes 5DO; reset on
      resume/non-Escape stop/quick-menu/focus loss, with library Escape inert without the
      sequence. Updated `EscapeQuitPolicy` and regression tests.
- [x] Fix save/load while the core is stopping (#71232) in save-state, save-slots dialog,
      and IPC save/load paths by catching `InvalidOperationException` and reporting the
      failure in status/OSD.
- [x] Fix corrupt-disc errors during netplay joins (#71195) with `NetplayDiscIdentity`
      catching CHD/sector read failures and showing a Netplay error dialog;
      `NetplayDiscIdentityTests` covers readable and failing discs.
- [x] Confirm the OpenAL fill-thread shutdown warning (#71231) is routed through
      `WithoutBugReport()` since v1.26.0; shutdown guard unchanged.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, lock files, README, release
      notes, AppStream metadata, MkDocs navigation, changelog, what's-new, wiki, and
      active docs to 1.28.1.
- [x] Full Debug and Release suites **3,792/3,792** each; Debug/Release build
      0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
      `jb inspectcode --severity=WARNING` 0 results, `mkdocs build --strict` and
      compatibility-site data check success, and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.28.1`) clean.
- [x] CI, docs, CodeQL, Scorecard, and platform runtime workflows green on `master` before
      tagging: CI [`51139525478`](https://github.com/purelogiccode/5DO/actions/runs/51139525478),
      Docs [`51139525509`](https://github.com/purelogiccode/5DO/actions/runs/51139525509),
      CodeQL [`51139525349`](https://github.com/purelogiccode/5DO/actions/runs/51139525349),
      Scorecard [`51139525179`](https://github.com/purelogiccode/5DO/actions/runs/51139525179),
      Platform runtime [`51139525213`](https://github.com/purelogiccode/5DO/actions/runs/51139525213)
      passed on `740da42b`.
- [x] Tag `v1.28.1`; release workflow
      [`51139531773`](https://github.com/purelogiccode/5DO/actions/runs/51139531773)
      published 19 assets: five bundles, macOS DMG, both Windows setup installers, Linux
      `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak packages, and both checksum manifests.
- [x] Download and verify every published asset/checksum: **17/17** `SHA256SUMS.txt` and
      **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64
      bundle reports `5DO 1.28.1`, passes `selftest` (`ok=true`) and
      `FRONTEND SMOKE OK 1.28.1`, and contains 0 PDB/XML files; results recorded in
      [Compatibility.md](Compatibility.md) §10.38 and [Status.md](Status.md).
- [x] AUR `PKGBUILD` checksums refreshed in the follow-up 1.28.2 release; the published
      1.28.1 Linux tarball checksums are recorded in
      [Compatibility.md](Compatibility.md) §10.38.

## 1.28.0 Windows OpenGL presentation, pacing, and maintenance gate

- [x] Implement the Windows native OpenGL child surface with DXGI flip-model presentation
      (`WGL_NV_DX_interop` with WGL `SwapBuffers` fallback, local `opengl32.dll` proxy
      swap-hook path, ANGLE UI isolation, `FIVEDO_GL_PRESENT` override), the `--library`
      launch flag, frame submission before rewind/host capture work on normal and
      run-ahead paths, and background DirectInput hot-plug enumeration (issue #33).
- [x] Deep-review fixes: IPC response framing up to 1 MiB, 32-character orphan cheat file
      detection, secure-token stdout/stderr drain and timeout, macOS Keychain Security
      framework access without token argv, `soak-to-docs.py` empty image links,
      `true2x-sweep.py` mode-aware resume, native OpenGL resize/hidden/ANGLE-fallback
      lifecycle, ODE run-ahead/rewind startup, GPU renderer/Vulkan/MP4 lifecycle fixes,
      MARIA packed-scale repeats, prefetched game patches and patch precedence/validation,
      disc-cache cleanup, archive CUE probing, OpenAL fallback/ring reset, WAV tap
      overflow, diagnostics scrubbing, and macOS packaging errors; regression tests cover
      the new run-ahead, IPC, orphan cheat, secure-token, ODE, patch, audio, diagnostics,
      and archive-probe fixes.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, release notes,
      AppStream metadata, MkDocs navigation, changelog, what's-new, and active docs to
      1.28.0; update dependency notices and lock files.
- [x] Full Debug and Release suites **3,788/3,788** each; Debug/Release build
      0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
      `jb inspectcode --severity=WARNING` 0 results (2026.3.1 with `--no-swea`),
      `mkdocs build --strict` and compatibility-site data check success, Windows
      `--gl-probe` parity for DXGI/WGL/proxy/ANGLE paths, and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.28.0`) clean.
- [x] CI, docs, CodeQL, Scorecard, and platform runtime workflows green on `master` before
      tagging: CI [`51083743737`](https://github.com/purelogiccode/5DO/actions/runs/51083743737),
      Docs [`51083743248`](https://github.com/purelogiccode/5DO/actions/runs/51083743248),
      CodeQL [`51083743109`](https://github.com/purelogiccode/5DO/actions/runs/51083743109),
      Scorecard [`51083743220`](https://github.com/purelogiccode/5DO/actions/runs/51083743220),
      Platform runtime [`51083743512`](https://github.com/purelogiccode/5DO/actions/runs/51083743512)
      passed on `a3be3ce5`.
- [x] Tag `v1.28.0`; release workflow
      [`51091341962`](https://github.com/purelogiccode/5DO/actions/runs/51091341962)
      published 19 assets: five bundles, macOS DMG, both Windows setup installers, Linux
      `.deb`/`.rpm`/AppImage+`.zsync`/Flatpak packages, and both checksum manifests.
- [x] Download and verify every published asset/checksum: **17/17** `SHA256SUMS.txt` and
      **8/8** `SHA256SUMS-linux.txt` entries verified with 0 mismatches; extracted win-x64
      bundle reports `5DO 1.28.0`, passes `selftest` and `FRONTEND SMOKE OK 1.28.0`, and
      contains 0 PDB/XML files; results recorded in
      [Compatibility.md](Compatibility.md) §10.37 and [Status.md](Status.md).
- [x] Update the AUR `PKGBUILD` checksums from the published Linux tarballs
      (`288485f5...` x64, `a8362ea4...` arm64) and refresh
      [LinuxDistribution.md](LinuxDistribution.md).

## 1.27.0 per-game configuration, save states, and audio-sync gate

- [x] Implement user-editable per-game config JSON files, loose release seeds, seed
      revision/hash updates, per-game save-state/autosave directories with migration,
      expanded per-game emulation overrides, -512..512 ms audio sync, Street Fighter II
      overscan, and the config-folder/per-game-file/CLI path shortcuts.
- [x] Added a third coverless library layout (`LibraryViewMode`: `Grid`, `List`,
      `CoverlessList`, schema 19 with legacy `LibraryGridView` migration): toolbar
      **No Covers**, **View > Coverless List Mode**, nine-locale view strings, no cover
      binding in the coverless template, and `AppSettingsStoreTests`/`LibraryViewModesTests`
      regression coverage.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, release notes,
      AppStream metadata, MkDocs navigation, changelog, what's-new, and active docs to
      1.27.0; document the seed maintenance workflow in `DeveloperGuide.md`.
- [x] Post-v1.26.0 deep review fixed per-game config persistence/external edits,
      portable seed markers, newer-schema/duplicate config handling, legacy override
      sync, self-contained profile export/import, Compatibility panel configured
      recommendations, legacy save-state exact loading and CLI migration, and the
      deterministic encrypted netplay test; regression tests cover each fix.
- [x] Corrected The Eye of Typhoon snow-stage overscan after the frame-3210 capture
      showed the stale strip through native column 311; seed revision 3 uses `4,0,9,6`
      and narrow migration upgrades untouched unmarked pre-release seed copies while
      preserving custom files, unknown fields, and user sections. Added the 250 ms
      per-game audio playback sync override to all five Street Fighter II seeds (seed
      revision 2) and made seed revision increases merge newly seeded override fields
      once into existing user files without replacing user-set values.
- [x] Full Debug and Release suites **3,755/3,755** each; Debug/Release `dotnet build`
      0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
      `jb inspectcode --severity=WARNING` (**0 results** with JetBrains Inspect Code
      2026.3.2), `mkdocs build --strict` and compatibility-site data check success, and
      desktop `--smoke-test` (`FRONTEND SMOKE OK 1.27.0`) clean.
- [x] Architecture hardening and final deep review: extracted CLI command classes and
      MainWindow domain controllers, injected logging with lazy process-logger resolution
      and Fatal severity, presentation/session/persistence boundaries, and the review
      fixes for per-game configs, save states, covers, capture, library paging, logging,
      and machine tuning; regression tests cover each fix (suite **3,755/3,755**).
- [x] Build all five local RID bundles (win-x64, win-arm64, linux-x64, linux-arm64,
      osx-arm64) and verify loose `game-configs/*.json` files, first-run seeding, edited
      config persistence, and legacy migration in the extracted bundles. All five
      archives contain `PACKAGE.txt` 1.27.0, required docs/licenses, no stray PDB/XML
      files, and ten loose `game-configs/*.json` files whose SHA-256 hashes match
      `src/FiveDo.Host/GameConfigs/`. PE/ELF/Mach-O architecture checks passed;
      win-arm64 app-local runtime DLLs and the macOS MoltenVK/Vulkan loader are present.
      The extracted win-x64 bundle reports `5DO 1.27.0`, passes `selftest` 15/15 and
      `FRONTEND SMOKE OK 1.27.0`, and passed fresh-data seeding, edited
      recommendation/override persistence, seed-revision updates, and legacy
      `settings.json` migration. Rebuilt from coverless-view commit `bf78635b` after the
      coverless library list view change and reverified with the same archive checks plus
      source-tree smoke with persisted `LibraryViewMode=CoverlessList` and all five
      SHA-256 hashes (`7414488b...` win-x64, `a7372fa4...` win-arm64, `5f460ad7...`
      linux-x64, `a6c50d6f...` linux-arm64, `f5745dd2...` osx-arm64). Local copies are
      under `src/FiveDo.Frontend.Avalonia/bin/Release`; the macOS archive is the tar.gz
      intermediate pending the native DMG workflow.
- [x] CI, docs, and platform runtime workflows green on `master` before tagging:
      CI <https://github.com/purelogiccode/5DO/actions/runs/50657689333>, Docs
      <https://github.com/purelogiccode/5DO/actions/runs/50657689175>, Platform
      runtime validation <https://github.com/purelogiccode/5DO/actions/runs/50657689161>,
      CodeQL <https://github.com/purelogiccode/5DO/actions/runs/50657689172>, and
      Scorecard <https://github.com/purelogiccode/5DO/actions/runs/50657689121> passed
      on `bf78635b`.
- [ ] Tag `v1.27.0`; release workflow publishes bundles, Windows setup installers, Linux
      packages, `.zsync` files, and checksum manifests.
- [ ] Download and verify every published asset/checksum; record results in
      [Compatibility.md](Compatibility.md) and [Status.md](Status.md).
- [ ] Update the AUR `PKGBUILD` checksums from the published Linux tarballs, refresh
      [LinuxDistribution.md](LinuxDistribution.md), and copy the five published bundles
      under `src/FiveDo.Frontend.Avalonia/bin/Release`.

## 1.26.0 netplay, GDB, GPU-recording, and TAS-quality gate

- [x] Review every commit after `v1.25.1` and fix introduced and discovered bugs across
      netplay/security, GDB/core lifecycle, VID-23 GPU recording, TAS editing/playback,
      and logging; add regression tests for each fix.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, status, release
      notes, AppStream metadata, MkDocs navigation, changelog, and what's-new to 1.26.0;
      regenerate RID-agnostic package lock files and refresh the CHDSharp 1.7.7 content
      hash from the published nuget.org package.
- [x] Full Debug and Release suites **3,460/3,460**; `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), `mkdocs build --strict`,
      compatibility-site data check, and desktop `--smoke-test` clean.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/50235084036>, docs run
      <https://github.com/purelogiccode/5DO/actions/runs/50233980686> (docs content
      unchanged by the lockfile follow-up), and platform runtime run
      <https://github.com/purelogiccode/5DO/actions/runs/50235083756> green on
      `master` before tagging.
- [x] Tag `v1.26.0`; release run
      <https://github.com/purelogiccode/5DO/actions/runs/50236894665> published **19
      assets** including both `5do-1.26.0-win-x64-setup.exe` and
      `5do-1.26.0-win-arm64-setup.exe`, the five bundles, Linux packages, both `.zsync`
      files, and both checksum manifests.
- [x] Download and verify every published asset/checksum (**17/17** in `SHA256SUMS.txt`
      and **8/8** in `SHA256SUMS-linux.txt`, 0 mismatches); published win-x64 and
      linux-x64 bundles report 1.26.0, pass `selftest` 15/15, and write
      `FRONTEND SMOKE OK 1.26.0` (Linux under WSL Ubuntu 22.04 + Xvfb); results
      recorded in [Compatibility.md](Compatibility.md) and [Status.md](Status.md).
- [x] Updated the AUR `PKGBUILD` `pkgver` to `1.26.0` and checksums from the published
      Linux tarballs (`3db3ce3d...`, `2a6f52af...`), refreshed
      [LinuxDistribution.md](LinuxDistribution.md), and copied the five published bundles
      under `src/FiveDo.Frontend.Avalonia/bin/Release`.

## 1.25.1 deep-review bug-fix and Windows setup-installer gate

- [x] Review every commit after `v1.25.0` and fix high-confidence data-safety, emulation,
      audio, frontend lifecycle, input, networking, IPC, RetroAchievements, CLI, storage,
      and packaging bugs; add regression tests for each fix.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, status, release
      notes, AppStream metadata, MkDocs navigation, changelog, and what's-new to 1.25.1;
      keep historical 1.25.0 notes truthful (left/bottom crop only; no setup assets).
- [x] Publish unsigned Windows x64 and arm64 setup installers with pre-existing disc/
      playlist association backup and ownership-checked restore on uninstall, surgical
      `Applications\FiveDo.exe` cleanup, and a `.5do-install` marker for the updater's
      setup-installer fallback; require PowerShell 7 and Inno Setup 6.3+; include
      AppImage `.zsync` files in `SHA256SUMS.txt` and self-verify the manifest.
- [x] Full Debug and Release suites **3,396/3,396**; `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), `mkdocs build --strict`,
      compatibility-site data check, and desktop `--smoke-test` clean.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/49740508797>, docs run
      <https://github.com/purelogiccode/5DO/actions/runs/49740508621>, and platform runtime
      run <https://github.com/purelogiccode/5DO/actions/runs/49740508599> green on
      `master` before tagging.
- [x] Tag `v1.25.1`; release run
      <https://github.com/purelogiccode/5DO/actions/runs/49742989653> published **19
      assets** including both `5do-1.25.1-win-x64-setup.exe` and
      `5do-1.25.1-win-arm64-setup.exe`, the five bundles, Linux packages, both `.zsync`
      files, and both checksum manifests.
- [x] Download and verify every published asset/checksum (**17/17** in `SHA256SUMS.txt`
      and **8/8** in `SHA256SUMS-linux.txt`, 0 mismatches); win-x64, win-arm64, and
      linux-x64 bundles plus x64 setup install/uninstall validated; results recorded in
      [Compatibility.md](Compatibility.md) and [Status.md](Status.md).
- [x] Updated the AUR `PKGBUILD` `pkgver` to `1.25.1` and checksums from the published
      Linux tarballs (`ab7ed1d3...`, `6bab9fad...`), refreshed
      [LinuxDistribution.md](LinuxDistribution.md), and copied the five published bundles
      under `src/FiveDo.Frontend.Avalonia/bin/Release`.

## 1.25.0 per-device input and audio-recovery gate

- [x] Add stable per-device controller identities and per-device profiles with player
      assignment, hot-plug preservation, global fallback, per-device overrides, the Detect
      and map wizard, named/exported/per-game roundtrip, and schema-16 migration.
- [x] Add live OpenAL endpoint hot-plug, Windows default-endpoint change, disconnect, and
      fill-loop recovery without resetting emulation; wait for missing devices, fall back
      from unavailable configured devices with retry, and surface OSD/log notices.
- [x] Add curated AutoBahn Tokio and Eye of Typhoon timing/overscan recommendations,
      cold-start tuning retune, and high-resolution overscan scaling.
- [x] Add the arbitrary-CEL fast path and no per-CEL allocation, fix Direct3D 11 explicit
      LOD shader sampling, suppress bug reports for handled D3D/disc-read errors, and
      make repeated screenshot names unique.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, status, release notes,
      AppStream metadata, MkDocs navigation, and whats-new to 1.25.0.
- [x] Full suite **3,372/3,372**; `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), and `mkdocs build --strict`
      clean; desktop `--smoke-test` passes.
- [x] Windows x64 and Linux x64 bundles pass `--version`, `selftest` 15/15, and the
      frontend smoke (`FRONTEND SMOKE OK 1.25.0`); the arm64 and macOS bundles were built
      by the tag workflow.
- [x] Push `master`, tag `v1.25.0`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests (CI run `49706942622`, release
      run `49711504018`, 17 assets).
- [x] Download the published bundles, verify every checksum entry (**13/13** in
      `SHA256SUMS.txt`, **8/8** in `SHA256SUMS-linux.txt`, 0 mismatches), and record the
      release run, hashes, and platform results in [Compatibility.md](Compatibility.md)
      and [Status.md](Status.md).
- [x] Update the AUR `PKGBUILD` `pkgver` and architecture checksums from the published
      Linux tarballs.

## 1.24.0 automatic-update and inspector gate

- [x] Add the unsigned automatic-update flow: HTTPS bundle and `SHA256SUMS.txt` download,
      SHA-256 verification, Windows ZIP/Linux AppImage+tarball/macOS DMG staging, detached
      helper restart, rollback, instance-lock refusal while the desktop is running, and CLI
      `update check|download|install --yes`; update `docs/Updates.md`, privacy, CLI, and
      user docs.
- [x] Add the read-only hardware inspector for ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and
      the memory map, with pause/step, JSON/PNG snapshots, diagnostics attachment, and CLI
      `run --hardware-dump` / `diagnostics bundle --hardware`.
- [x] Add the visual patch creator, safe per-game settings page and schema 15, reorganized
      menus, and the macOS Vulkan/App Nap plus save-slot/startup hardening.
- [x] Remove the explicit `Microsoft.NET.ILLink.Tasks` 11.0.1 pin re-added by the patch
      creator (it failed trimmed/bundle/NativeAOT restores with NU1009) and make the update
      checker/installer tests select or stage a platform explicitly so Linux and macOS CI
      no longer fail on Windows assumptions.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, status, release notes,
      AppStream metadata, and MkDocs navigation to 1.24.0.
- [x] Full suite **3,325/3,325**; `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), and `mkdocs build --strict`
      clean; desktop `--smoke-test` passes.
- [x] Windows x64 and Linux x64 bundles pass `--version`, `selftest` 15/15, the frontend
      smoke, and the update acceptance path; the arm64 and macOS bundles were built by the
      tag workflow and follow their platform gates.
- [x] Push `master`, tag `v1.24.0`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests (run `49188012882`, 17 assets).
- [x] Download the published bundles, verify every checksum entry (**13/13** in
      `SHA256SUMS.txt`, **8/8** in `SHA256SUMS-linux.txt`, 0 mismatches), and record the
      release run, hashes, and platform results in [Compatibility.md](Compatibility.md)
      and [Status.md](Status.md).
- [x] Update the AUR `PKGBUILD` `pkgver` and architecture checksums from the published
      Linux tarballs.

## 1.23.0 runtime-patch and IPC gate

- [x] Wire the IPC `patches`/`patch` commands to the UX-51 patch manager through
      `IpcPatchController`, with per-game precedence and persisted toggles; add
      `IpcPatchControllerTests` and update the protocol, CLI, compatibility, and known-issue
      docs.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.23.0.md` to 1.23.0.
- [x] Full Debug and Release suites **3,247/3,247**; `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), and `mkdocs build --strict`
      clean.
- [x] Windows x64 bundle: `--version` 1.23.0, `selftest` 15/15, 600-frame hash
      `0x110E7DC5` / PC `0x00059960`, live IPC patch toggle, and
      `FRONTEND SMOKE OK 1.23.0`. Linux x64 bundle: `--version`, `selftest` 15/15, and
      Xvfb frontend smoke. Linux arm64 bundle: AArch64 ELF apphosts and clean contents.
- [x] Push `master`, tag `v1.23.0`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests. Run
      <https://github.com/purelogiccode/5DO/actions/runs/49046736995> published 17
      assets.
- [x] Download the published bundles, verify the five `SHA256SUMS.txt` entries and all
      eight `SHA256SUMS-linux.txt` entries (0 mismatches), and record the release run and
      validation in [Compatibility.md](Compatibility.md) §10.27 and [Status.md](Status.md).
      The published win-x64 bundle reports 1.23.0, passes `selftest` 15/15, writes
      `FRONTEND SMOKE OK 1.23.0`, and reproduces hash `0x110E7DC5` at PC `0x00059960`;
      the win-arm64 PE apphosts and libraries are ARM64.
- [x] Fill the AUR `PKGBUILD` `sha256sums_x86_64`/`sha256sums_aarch64` from the published
      1.23.0 Linux tarballs and keep local copies of the five bundles under
      `src/FiveDo.Frontend.Avalonia/bin/Release`.

## 1.17.1 bug-fix gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status, MkDocs
      navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, and release notes to
      `1.17.1`; restore refreshes the project-version entries in every
      `packages.lock.json`.
- [x] Fix the malformed-ZIP library refresh (#70180), unobserved `OpenGL FBO` fallback
      (#70015, #70377), and slow stop reporting (#70299, #70300); add regression tests.
- [x] Remove Linux GPG signing/keyring publication and make `SHA256SUMS.txt` /
      `SHA256SUMS-linux.txt` the only release validation files.
- [x] Full Release suite **2,602/2,602**; `dotnet build`, `dotnet format`, `jb
      inspectcode --severity=WARNING`, and `mkdocs build --strict` clean.
- [x] Cross-platform release-bundle check on Windows x64/arm64, Linux x64/arm64, and
      macOS arm64: identical Wolfenstein 3D 600-frame hash `0x110E7DC5`, PC `366944`,
      and PNG SHA-256; `selftest` 15/15 and the frontend smoke on every target (the
      pre-release bundles carry the 1.17.0 string; release CI verifies 1.17.1).
      Evidence in [Compatibility.md](Compatibility.md) §10.10.
- [x] Push `master`, tag `v1.17.1`, and verify the release workflow publishes the five
      bundles, Linux packages, both checksum manifests, and no signature assets. Release
      run <https://github.com/purelogiccode/5DO/actions/runs/45690464736> succeeded; all
      17 assets downloaded and both manifests verify with 0 mismatches. The published
      win-x64 bundle reports 1.17.1, `selftest` 15/15, the same 600-frame hash/PC, and
      `FRONTEND SMOKE OK 1.17.1`.

## 1.18.0 feature gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.18.0.md` to `1.18.0`.
- [x] Review every commit after `v1.17.1` for regressions; fix confirmed bugs and record
      any intentional behavior changes. The fixes cover MDS/CCD paths/pregaps/cache,
      MP4 frame-skip/cleanup/atomic mux/aspect/region changes, interpolation
      invalidation, the Vulkan void flip, the OpenGL program leak, and live-clock rewind.
- [x] Full Release suite **2,644/2,644**, `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), and `mkdocs build --strict`
      clean.
- [x] Windows x64 bundle: `--version`, `selftest`, 600-frame hash/PC, MP4, and frontend
      smoke. Published bundle reports 1.18.0, `selftest` 15/15, hash `0x110E7DC5` / PC
      `0x00059960`, a 10.010 s H.264/AAC MP4 with DAR 4:3, and
      `FRONTEND SMOKE OK 1.18.0`.
- [x] Push `master`, tag `v1.18.0`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/45855166556> succeeded with all
      17 assets.
- [x] Download the published assets, verify both manifests (0 mismatches), and record the
      release run and validation result in [Compatibility.md](Compatibility.md) and
      [Status.md](Status.md).
- [x] Keep local bundle copies under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.18.0-win-x64.zip`).

## 1.22.0 VRR and paged-library gate

- [x] Review every commit after `v1.21.3`; record confirmed regressions and fixes.
      The review covered #70847 expected-disc reporting, VRR source pacing, the paged
      library/cache-first path, the dependency refresh, and the #70891/#70885 fixes.
      No further regression was found after those fixes.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.22.0.md` to 1.22.0.
- [x] Full Debug and Release suites **2,740/2,740**; `dotnet build 5DO.sln -c Debug`
      0 warnings/0 errors.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Release frontend on the real 1,366-image corpus: first page 30 of 1,366 in 6 ms;
      cold metadata 46.46 s; warm listing 248 ms; all 653 rows in 76 ms of page work.
- [x] Release fullscreen WGL VRR: 59.73 Hz, p99 21.90 ms; VRR off 59.76 Hz,
      p99 22.89 ms.
- [x] Linux `linuxgpu`: Release smoke on OpenGL 4.2; real-CHD first page and `Load more`
      functional pass.
- [x] Push `master`, wait for CI, CodeQL, docs deploy, platform runtime, and Scorecard.
      CI <https://github.com/purelogiccode/5DO/actions/runs/47483827451>, Docs
      <https://github.com/purelogiccode/5DO/actions/runs/47483827454>, CodeQL
      <https://github.com/purelogiccode/5DO/actions/runs/47483827414>, Platform runtime
      validation <https://github.com/purelogiccode/5DO/actions/runs/47483827456>, and
      Scorecard <https://github.com/purelogiccode/5DO/actions/runs/47483827398> passed.
- [x] Tag `v1.22.0` and publish the release from CI; verify all assets and checksums.
      Run <https://github.com/purelogiccode/5DO/actions/runs/47485015465> published 17
      assets; 13/13 and 8/8 manifest entries verify with 0 mismatches, and the win-x64
      bundle reports 1.22.0, passes `selftest` 15/15, writes `FRONTEND SMOKE OK 1.22.0`,
      and reproduces hash `0x110E7DC5` at PC `0x00059960`.
- [x] Fill the AUR checksums from the published 1.22.0 Linux tarballs and keep the local
      bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.22.0-win-x64.zip`).

## 1.21.3 disc-browser gate

- [x] Review every commit after `v1.21.2`; the OpenGL recovery and Opera parser changes
      are correct, and the AUR checksums in `6f0fc70` match the published 1.21.2 tarballs.
      The review found one remaining disc-browser defect: discs that repeat a file name in
      one directory (The Little House, World Cup Golf, Doraemons) aborted with "appears
      more than once". Later copies now get a ` (2)`, ` (3)` suffix before the extension.
- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.21.3.md` to 1.21.3.
- [x] Full Debug suite **2,719/2,719**; `dotnet build` 0 warnings.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Disc browser corpus review: the reported Onee-san to Issho! Kise Kae Paradise,
      3DO Interactive Sampler CD 4, 3DO Magazine 06/09, and 3DO Game Guru/BladeForce
      images open and extract; a random 200-image sample has no parser/browser failure.
- [x] Push `master` and wait for CI, CodeQL, and the documentation deploy. CI
      <https://github.com/purelogiccode/5DO/actions/runs/47034167893>, Docs
      <https://github.com/purelogiccode/5DO/actions/runs/47034167849>, CodeQL
      <https://github.com/purelogiccode/5DO/actions/runs/47034167810>, Platform runtime
      validation <https://github.com/purelogiccode/5DO/actions/runs/47034167780>, and
      Scorecard <https://github.com/purelogiccode/5DO/actions/runs/47034168041> passed.
- [x] Tag `v1.21.3` and publish the release from CI. Run
      <https://github.com/purelogiccode/5DO/actions/runs/47036098062> published 17 assets.
- [x] Verify all published assets: 13/13 entries in `SHA256SUMS.txt` and 8/8 entries in
      `SHA256SUMS-linux.txt` with 0 mismatches; the win-x64 bundle reports 1.21.3,
      `selftest` passes 15/15, the 600-frame hash is `0x110E7DC5` at PC `0x00059960`, and
      the frontend smoke writes `FRONTEND SMOKE OK 1.21.3`. Recorded in
      [Compatibility.md](Compatibility.md) §10.24.
- [x] Fill the AUR `PKGBUILD` `sha256sums_x86_64`/`sha256sums_aarch64` from the
      published 1.21.3 Linux tarballs.
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.21.3-win-x64.zip`).

## 1.21.2 archive-scan gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.21.2.md` to 1.21.2.
- [x] Review every commit after `v1.21.1`; harden the new archive reader's
      declared-size fallback and keep the OOM-to-extraction-error path.
- [x] Full Debug suite **2,714/2,714**; `dotnet build` 0 warnings.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Push `master` and wait for CI, CodeQL, and the documentation deploy. CI passed
      after rerunning one flaky netplay timing test; Platform runtime validation passed.
- [x] Tag `v1.21.2` and publish the release from CI. Run
      <https://github.com/purelogiccode/5DO/actions/runs/46500454083> published 17 assets
      after a rerun of the cancelled macOS bundle job.
- [x] Verify all published assets: 13/13 entries in `SHA256SUMS.txt` and 8/8 entries in
      `SHA256SUMS-linux.txt` with 0 mismatches; the win-x64 bundle reports 1.21.2,
      `selftest` passes, and the frontend smoke writes `FRONTEND SMOKE OK 1.21.2`.
      Recorded in [Compatibility.md](Compatibility.md) §10.23 and [Status.md](Status.md).
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.21.2-win-x64.zip`).

## 1.21.1 maintenance gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, what's new, and
      `ReleaseNotes-1.21.1.md` to 1.21.1.
- [x] DirectInput gamepad, staged library, lobby-error, high-resolution-default, and
      status-bar changes are in the release commit.
- [x] Full Release suite **2,710/2,710**; `dotnet build` 0 warnings.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Push `master`, tag `v1.21.1`, and publish the release from CI. Run
      <https://github.com/purelogiccode/5DO/actions/runs/46331272809> published 17 assets.
- [x] Verify all published assets: 13 entries in `SHA256SUMS.txt` and 8 entries in
      `SHA256SUMS-linux.txt` with 0 mismatches; run the published bundle `selftest` and
      `FRONTEND SMOKE OK 1.21.1`, and record the result in [Compatibility.md](Compatibility.md)
      10.22 and [Status.md](Status.md).
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.21.1-win-x64.zip`).

## 1.21.0 feature gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.21.0.md` to 1.21.0.
- [x] Add the desktop lobby host/join flow, room close on stop, reconnect, transport
      selection, and automation flags.
- [x] Full Release suite **2,694/2,694**; `dotnet build` 0 warnings.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Desktop host + CLI join and CLI host + desktop join each completed 600 frames
      through the public service with `ok=true`, direct transport, and matching hashes.
- [x] Packaged Windows x64 bundle hosted room `YAZ5DP` and joined it with the bundled
      CLI: 600 frames, `ok=true`, direct transport.
- [x] Push `master`, tag `v1.21.0`, and publish the release. Run
      <https://github.com/purelogiccode/5DO/actions/runs/46115932046> published 17 assets.
- [x] Download the published assets, verify both manifests with 0 mismatches, and record
      the run and validation in [Compatibility.md](Compatibility.md) 10.18 and
      [Status.md](Status.md). The published win-x64 bundle reports 1.21.0, passes
      `selftest` 15/15 and `FRONTEND SMOKE OK 1.21.0`, and hosted room `3UTU8Z` for a
      600-frame join with the bundled CLI.
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.21.0-win-x64.zip`).
- [x] Fill the AUR `PKGBUILD` `sha256sums_x86_64`/`sha256sums_aarch64` from the
      published 1.21.0 Linux tarballs.

## 1.20.0 feature gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.20.0.md` to 1.20.0.
- [x] Add the emulator-agnostic lobby service, protocol client, CLI `--lobby` options,
      probe, IIS/Cloudflare deployment scripts, and `Lobby.md`.
- [x] Full Release suite **2,688/2,688**; `dotnet build` 0 warnings.
- [x] `dotnet format 5DO.sln --verify-no-changes`, `jb inspectcode --severity=WARNING`
      (0 results), and `mkdocs build --strict` clean.
- [x] Production lobby validation: room create/join/delete, WebSocket `101`, TCP relay
      pairing, UDP relay 7/8, cache bypass, and origin lock; evidence in
      [Lobby.md](Lobby.md) §7.4.
- [x] Windows x64 bundle: release run 46108633103 built it; the published bundle reports
      1.20.0, passes `selftest` 15/15, reproduces the 600-frame hash `0x110E7DC5` / PC
      `0x00059960`, and reports `FRONTEND SMOKE OK 1.20.0`.
- [x] Push `master`, tag `v1.20.0`, and publish the release. Run
      <https://github.com/purelogiccode/5DO/actions/runs/46108633103> published 17 assets.
- [x] Download the published assets, verify both manifests (win-x64 hash matches; Linux
      manifest validated by CI), and record the run and validation in
      [Compatibility.md](Compatibility.md) §10.17 and [Status.md](Status.md).
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.20.0-win-x64.zip`).
- [x] Fill the AUR `PKGBUILD` `sha256sums_x86_64`/`sha256sums_aarch64` from the
      published 1.20.0 Linux tarballs.

## 1.19.0 feature gate

- [x] Bump FiveDoVersion.Version, Directory.Build.props, README, docs status,
      MkDocs navigation, AppStream <release>, AUR PKGBUILD, changelog, what's new,
      and ReleaseNotes-1.19.0.md to 1.19.0.
- [x] Add direct-IP netplay: TCP state sync, UDP lockstep, reconnect, CLI host/join,
      desktop dialog, startup acceptance automation, and the BeforeFrame session step.
- [x] Full Release suite **2,677/2,677**, dotnet build, dotnet format,
      jb inspectcode --severity=WARNING (**0 results**), mkdocs build --strict, and
      frontend --smoke-test clean.
- [x] Windows x64 bundle: `--version` reports 1.19.0, `selftest` 15/15, the 600-frame run
      reproduces hash `0x110E7DC5` / PC `0x00059960`, the bundle netplay host/join
      completes 600 frames with matching frame/audio hashes
      (`0x110E7DC5` / `0x035F6315`), the 600-frame MP4 is 10.010 s H.264/AAC with DAR
      4:3, and `FRONTEND SMOKE OK 1.19.0` passes. The published bundle repeats the same
      checks.
- [x] Push `master`, tag `v1.19.0`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/45960321450> succeeded with all
      17 assets.
- [x] Download the published assets, verify both manifests (0 mismatches), and record the
      release run and validation result in [Compatibility.md](Compatibility.md) and
      [Status.md](Status.md).
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.19.0-win-x64.zip`).

## 1.18.1 patch gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, what's new,
      and `ReleaseNotes-1.18.1.md` to `1.18.1`.
- [x] Add the pinned FFmpeg downloader, desktop prompt/menu, CLI command, tests, and
      documentation.
- [x] Full Release suite **2,651/2,651**, `dotnet build`, `dotnet format`,
      `jb inspectcode --severity=WARNING` (**0 results**), and `mkdocs build --strict`
      clean.
- [x] Windows x64 bundle: `--version`, `selftest`, 600-frame hash/PC, MP4, and frontend
      smoke. Published bundle reports 1.18.1, `selftest` 15/15, hash `0x110E7DC5` / PC
      `0x00059960`, `FRONTEND SMOKE OK 1.18.1`, and installed FFmpeg 6.1.1 beside the
      CLI; its 600-frame MP4 is 10.010 s H.264/AAC with DAR 4:3.
- [x] Push `master`, tag `v1.18.1`, and verify the release workflow publishes the five
      bundles, Linux packages, and both checksum manifests. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/45916148140> succeeded with all
      17 assets.
- [x] Download the published assets, verify both manifests (0 mismatches), and record the
      release run and validation result in [Compatibility.md](Compatibility.md) and
      [Status.md](Status.md).
- [x] Keep the local bundle copy under `src/FiveDo.Frontend.Avalonia/bin/Release`
      (`5do-1.18.1-win-x64.zip`).

## Post-1.17.1 compliance, evidence, and documentation gate

- [x] `REL-13`: recorded the 2026-11-25 decision to retain the FreeDO modified GNU
      LGPL as non-commercial donationware; resolved the 4DO game database as a separate
      GPL-2.0 data component with `docs/GPL-2.0.txt` in every bundle; and stated the
      Linux-distribution/Flathub position as not eligible. `LICENSE`,
      `THIRD-PARTY-NOTICES.md`, `docs/Licensing.md`, `docs/ReleaseLegalReview.md`, and
      the root database header agree.
- [x] `REL-12`: rechecked `README.md`, `docs/FAQ.md`, `docs/Roadmap.md`,
      `docs/Compatibility.md`, `docs/KnownIssues.md`, `docs/ReleaseLegalReview.md`,
      `docs/Licensing.md`, `docs/Installation.md`, `docs/Installers.md`,
      `docs/BuildAndTest.md`, `docs/UserGuide.md`, `docs/Performance.md`,
      `docs/OpenALSoft.md`, `wiki/Legal.md`, and `THIRD-PARTY-NOTICES.md` for version,
      platform, license, installer, signing, and feature claims after the `REL-13`
      decision; `mkdocs build --strict` passes.
- [ ] `REL-14`: record the RetroAchievements hardcore approval and flip
      `RetroAchievementsCompliance.IsHardcoreApproved()` after the external review.
- [x] `TEST-09`: the 414 unique titles completed at 30,000 frames (one reduced cap) and
      the baseline/results are committed. The 1,371-image 10,000-frame tier is deferred
      by owner decision (2026-11-29).
- [x] `SYS-28`: repeated the physical-drive CD-R boot and `disc verify` (157,996/157,996
      sectors, hash `0x84b2bef01d157a9f`, 0 errors) with no warnings, read errors, or core
      stop over more than 3,000 frames; the Red Book audio CD extracted without a core
      stop. No bounded read-ahead is needed.
- `PLAT-19` is deferred until Avalonia officially supports Wayland; see plan §4.
- [ ] `SYS-29`: validate representative real 3DO MDS/MDF and CCD/IMG/SUB images
      against the equivalent BIN/CUE; the readers, synthetic tests, and malformed-input
      handling are complete.
- [x] `UX-38`: MP4 recording with Low/Medium/High quality is validated on Windows
      desktop/CLI, Linux CLI, and macOS CLI using an external FFmpeg; see
      [TestCorpus.md](TestCorpus.md) 1.1cx.
- [x] `VID-22`: high-refresh interpolation validated on the RTX 4070 / 164 Hz host
      (OpenGL, Vulkan, Direct3D 11; toggle on/off; audio and hash evidence); see
      [Performance.md](Performance.md) §8.9 and [TestCorpus.md](TestCorpus.md) 1.1cv.
- [x] `UX-33`: patterned GPU void bars verified on OpenGL, Direct3D 11, and Vulkan
      (Checker on all three, FourDO on OpenGL, Solid base color, shader/SPIR-V tests);
      see [TestCorpus.md](TestCorpus.md) 1.1cw.
- [x] `SYS-25`: live CPU-clock changes apply at the next frame boundary; six
      `LiveClockTests` cover state determinism and unchanged stock runs; see
      [TestCorpus.md](TestCorpus.md) 1.1cw.
- [ ] `UX-16`: publish signed Windows/macOS artifacts when the certificate and Apple
      account are available.

## 1.17.0 autosave and archive-container gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, AUR `PKGBUILD`, changelog, and release
      notes to `1.17.0`; restore to refresh the project-version entries in every
      `packages.lock.json`.
- [x] UX-37 desktop acceptance on Windows x64 (Theme Park, FZ-1 BIOS): clean exit wrote
      frame 792; relaunch restored 792 and continued to 1532; disabled mode left the file
      unchanged; a modified disc (`48b76311` vs `33e5afe4`) and a different BIOS
      (`51f2f43a` vs `f47264dd`) were refused; a 60-second interval wrote frame 3655.
- [x] SYS-27 archive parity: Theme Park extracted, zipped ISO, and 7z CUE+BIN all
      produced frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256.
- [x] Suite green (**2,595 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and `mkdocs build --strict`.
- [x] Local win-x64 release-candidate bundle reports 1.17.0, passes `selftest` 15/15,
      writes `FRONTEND SMOKE OK 1.17.0`, opens a ZIP/7z disc, and contains the
      SharpCompress notice with no PDB/XML files. Bundle SHA-256
      `d056dacd9a02860fe2cff3494570038392aadcdc744afa1c07ddf08d7d8599f1`;
      extracted/ZIP/7z Theme Park runs all matched `0x110E7DC5` at PC `0x0000596C`.
      A synthetic 7z CUE+BIN verified 4/4 sectors with hash `0x1b0986aeb7092e20`.
- [x] Tagged release publishes the five bundles, both AppImages/`.zsync`, both Flatpaks,
      and the signed Linux assets; the five bundles match `SHA256SUMS.txt`, and the
      win-x64 CLI `selftest` and frontend smoke report `FRONTEND SMOKE OK 1.17.0`.
      Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.17.0>; release
      run <https://github.com/purelogiccode/5DO/actions/runs/44982714233>. The published
      win-x64 bundle reports 1.17.0, `selftest` 15/15, writes
      `FRONTEND SMOKE OK 1.17.0`, and verifies a 7z CUE+BIN image.
- [x] The published x64 AppImage runs through FUSE and `--appimage-extract-and-run`,
      passes the frontend smoke, resolves the 1.17.0 `.zsync`, and its detached `.asc`
      verifies with the release key. The Linux x64 tarball CLI reports 1.17.0, passes
      `selftest`, and verifies the 7z CUE+BIN image.

## 1.16.1 optical verification and CD-DA diagnostics gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.16.1`.
- [x] `disc audio <disc> --track N --out trackN.wav` extracts a CD-DA track to a 44.1 kHz
      stereo WAV from a CUE/CHD image or a host drive. Omitting `--track` selects the
      first audio track; data-only discs explain that they have no CD-DA. `CliProcessTests`
      covers both the audio extraction and the data-only message.
- [x] Non-JSON `disc verify` prints opening/progress lines; `--json` stays clean. The
      verifier uses `ITrackedDiscSource.TotalSectorCount` for mixed-mode discs.
- [x] Optical collection sweep: 1,366 CHDs opened and track-probed, 496 unique-title
      representatives fully sector-verified with 0 errors, and a 26-case BIOS matrix at
      3,000 frames.
- [x] Issue #8 physical CD-R: `disc verify E:` read 157,996/157,996 sectors, hash
      `0x84b2bef01d157a9f`, matching the CHD. The burn is data-only; `disc audio` correctly
      reports no CD-DA tracks.
- [x] Issue #8 physical Red Book CD: `disc tracks E:` listed six audio tracks and
      `disc audio E:` extracted track 1 (12,321 sectors, 164.28 s), with `audio analyze`
      reporting peak 31659 and RMS 7248.66 (0 clipped). This is the hardware CD-DA pass.
      All 672 Redump 3DO cue sheets are single-track MODE1, so no retail 3DO game has a
      CD-DA track; a music CD is the correct test disc.
- [x] Full suite green (**2,579 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and `mkdocs build --strict`.
- [x] Tagged release publishes the five bundles, both AppImages/`.zsync`, both Flatpaks,
      and the signed Linux assets; the five bundles match `SHA256SUMS.txt`, and the
      win-x64 CLI `selftest` and frontend smoke report `FRONTEND SMOKE OK 1.16.1`.
      Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.16.1>; release
      run <https://github.com/purelogiccode/5DO/actions/runs/44962202917>.
- [x] The published x64 AppImage runs through FUSE and `--appimage-extract-and-run`,
      passes the frontend smoke, resolves the 1.16.1 `.zsync`, and its detached `.asc`
      verifies with the release key. FUSE reports 1.16.1 and writes
      `FRONTEND SMOKE OK 1.16.1`; the `.upd_info` uses `gh-releases-zsync` and the
      `.zsync` URL points at the versioned 1.16.1 AppImage.

## 1.16.0 physical CD-DA and disc read-error gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.16.0`.
- [x] `PhysicalDiscSource` implements `ITrackedDiscSource`; the Windows TOC parse and
      cooked reads were validated on a mounted virtual optical drive, and
      `PhysicalDiscTocTests` covers TOC parsing, track coverage, and MSF conversion.
- [x] Raw CDDA reads use `IOCTL_CDROM_RAW_READ` on Windows and `CDROMREADAUDIO` on
      Linux; a drive that rejects the request reports a read error instead of faulting.
- [x] CD-DA end addressing follows the physical track table, so a mixed-mode disc whose
      volume header declares only the data volume still plays its audio tracks
      (`PlayAudioTrackUsesThePhysicalDiscEndBeyondTheVolumeHeader`).
- [x] A failed host sector read is zero-filled, reported as MEI receive-ECC, and logged
      while the transfer continues; `CdromReadErrorTests` covers the failed sector,
      continued transfer, and boot-probe fallback.
- [x] Screenshot and save-slot thumbnail write failures are caught and reported as an
      OSD warning instead of faulting the UI thread.
- [x] Full suite green (**2,576 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and
      `mkdocs build --strict`.
- [x] Tagged release publishes the five bundles, both AppImages/`.zsync`, both Flatpaks,
      and the signed Linux assets; the five bundles match `SHA256SUMS.txt`, and the
      win-x64 CLI `selftest` and frontend smoke report `FRONTEND SMOKE OK 1.16.0`.
      Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.16.0>; release
      run <https://github.com/purelogiccode/5DO/actions/runs/44917920441>. Master CI
      <https://github.com/purelogiccode/5DO/actions/runs/44917916785>, Docs
      <https://github.com/purelogiccode/5DO/actions/runs/44917916755>, and Platform
      runtime validation <https://github.com/purelogiccode/5DO/actions/runs/44917916784>
      passed.
- [x] The release workflow built both AppImages and their `.zsync` files, verified the
      embedded update information and the `.zsync` target URL, and signed every Linux
      asset. A local `appimageupdatetool` update pass was not run for this follow-up
      release.
- [x] Downloaded the five bundles to `src/FiveDo.Frontend.Avalonia/bin/Release`; all
      SHA-256 values match `SHA256SUMS.txt`. The win-x64 bundle reports `5DO 1.16.0`,
      `selftest --json` reports `ok: true` for all 15 checks, and the desktop smoke
      writes `FRONTEND SMOKE OK 1.16.0`. The Linux x64 CLI/frontend smoke and the
      `.deb`/`.rpm` installs passed in the release workflow.
- [x] A physical CD-DA drive test is recorded: the 1.16.1 Red Book audio CD pass (six
      audio tracks; track 1 164.28 s, peak 31659, RMS 7248.66, 0 clipped). The collection
      has no mixed-mode game image, and all 672 Redump 3DO cue sheets are single-track
      `MODE1/2352`, so a music CD is the correct hardware test.

---

## 1.15.0 Steam Deck, Arcade CRT, and optical-drive gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.15.0`.
- [x] Steam Deck/SteamOS/gamescope first-run layout with 960x680 sizing, 54 px buttons,
      the BIOS folder, **Scan**, and **Open Folder**; `DeckModeTests` covers detection
      and layout, and [Installation.md](Installation.md#steam-deck-and-steamos) documents
      the non-Steam-game flow. The upstream EmuDeck/RetroDeck entry remains external.
- [x] `ArcadeCrt` is implemented on OpenGL/GLES, Vulkan, Direct3D 11, and the software
      fallback; probe aliases `arcade-crt`/`old-crt` pass with `filterFallback: false`,
      captured frames show the effect on all three GPU paths, and `FrameScalerTests`
      covers the software scanline pass.
- [x] Physical optical-drive discovery probes the device with
      `IOCTL_STORAGE_CHECK_VERIFY2`, falls back to the CD-ROM geometry request and
      `\\.\CdRomN`, and is accepted by the picker, CLI, startup path, and `doctor`.
      A virtual optical drive with its letter removed reported `\\.\CdRom0` and read all
      22 sectors; the issue #8 reporter booted burned CD-R games and reached their FMV
      intros, closing SYS-21.
- [x] JIT soft reset preserves the reset PC/CPSR/R14_svc across a compiled block;
      `ArmJitSoftResetTests` fails without the fix and passes with it.
- [x] One active joypad with inactive `None` ports uses the legacy 16-byte PBUS packet;
      automatic port counting ignores `None`; `InputManagerTests`,
      `PbusEncoderTests`, and `InputDeviceSettingsTests` cover the cases.
- [x] The welcome guide is centered on screen and grows for the discovered-BIOS panel;
      the Direct3D 11 Arcade CRT scanline/mask clamps match OpenGL and Vulkan.
- [x] Full suite green (**2,561 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and `mkdocs build --strict`.
- [x] Tagged release publishes the five bundles, both AppImages/`.zsync`, both Flatpaks,
      and the signed Linux assets; the five bundles match `SHA256SUMS.txt`, and the
      win-x64 CLI `selftest` and frontend smoke report `FRONTEND SMOKE OK 1.15.0`.
      Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.15.0>; release
      run <https://github.com/purelogiccode/5DO/actions/runs/44905930950>.
- [x] The published x64 AppImage runs through FUSE and
      `--appimage-extract-and-run`, passes the frontend smoke, resolves the 1.15.0
      `.zsync`, and its detached `.asc` verifies with the release key.
      `appimageupdatetool -j` reports "AppImage already up to date"; `-d` verified the
      1.15.0 target checksum. The embedded `.upd_info` points at
      `gh-releases-zsync|purelogiccode|5DO|latest|5do-*-linux-x86_64.AppImage.zsync`,
      and the `.zsync` URL points at the versioned 1.15.0 AppImage. Updating the
      published 1.14.2 image reported "Update available"; `-d` fetched 52,845,048
      bytes, the resulting 1.15.0 image hash matches `SHA256SUMS.txt`, and it passed
      the 1.15.0 frontend smoke.

## 1.14.2 packaging and diagnostics gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.14.2`.
- [x] Windows bundles stage `vcruntime140.dll` and `msvcp140.dll` (plus
      `vcruntime140_1.dll` on x64) beside `OpenAL32.dll`; `package-bundle.ps1` and
      `build-bundle.yml` reject missing or wrong-architecture files. A clean Windows
      ARM64 image without the VC++ redistributable loads OpenAL, passes `selftest`, and
      matches the Windows x64 600-frame hash `0x110E7DC5` / PC `22892`.
- [x] AppImage update information uses `gh-releases-zsync` and the `.zsync` target
      points at the versioned AppImage; `build-appimage.sh` validates both. A local
      zsync pass fetched the changed blocks and matched the target hash.
- [x] Transient cover-catalog HTTP failures fall back to the cached catalog, and
      expected state/experimental/deployment warnings no longer file bug reports.
- [x] Full suite green (**2,535 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and `mkdocs build --strict`.- [x] Tagged release publishes the five bundles and the signed Linux assets; the five
      bundles match `SHA256SUMS.txt`, and the win-x64 CLI `selftest` and frontend smoke
      report `FRONTEND SMOKE OK 1.14.2`. Published at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.14.2>; release run
      <https://github.com/purelogiccode/5DO/actions/runs/44861080545>; post-release CI
      run <https://github.com/purelogiccode/5DO/actions/runs/44863848266> passed.
- [x] The published x64 AppImage resolves the latest release, reports
      `FRONTEND SMOKE OK 1.14.2`, and its detached `.asc` verifies with the release key.
      `appimageupdatetool -d` resolved the 1.14.2 `.zsync`, `-j` reported no update, and
      a local 1.14.2-to-test-1.14.3 pass fetched 2,570 bytes and matched the target hash.
      CI publishes detached `.asc` signatures rather than embedding one, so
      `--appimage-signature` is not used.

## 1.14.1 deep-review bug-fix gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.14.1`.
- [x] CHD Mode 2 native track sectors start at frame offset zero; a 2336-byte CUE/CHD
      round trip compares both the native track sector and the 2048-byte user data.
- [x] Clearing auto-crop or a manual crop drops the cached cropped frame, so CPU
      presentation, screenshot metadata, and pointer mapping use the live frame size.
- [x] Save slots, screenshots, NVRAM, BIOS, movies, caches, cover metadata, update
      checks, diagnostics, and achievement queues use unique temporary files and clean
      up after failure.
- [x] Malformed settings/caches, invalid state/CD-ROM records, and null collections no
      longer crash callers.
- [x] Full suite green (**2,534 tests**), `dotnet build` 0 warnings/0 errors,
      `dotnet format --verify-no-changes`, `jb inspectcode`, and `mkdocs build --strict`.
- [x] CI passes on Windows, Linux, and macOS: run
      <https://github.com/purelogiccode/5DO/actions/runs/44827374563>, docs run
      <https://github.com/purelogiccode/5DO/actions/runs/44827374615>, and platform
      runtime validation <https://github.com/purelogiccode/5DO/actions/runs/44827374731>
      (the Windows arm64 job was rerun after a runner-level PowerShell CLR crash).
- [x] Tagged release publishes the five bundles and the signed Linux assets: run
      <https://github.com/purelogiccode/5DO/actions/runs/44829339302>,
      <https://github.com/purelogiccode/5DO/releases/tag/v1.14.1>. The five bundles
      match `SHA256SUMS.txt`; the win-x64 CLI `selftest` and frontend smoke report
      `FRONTEND SMOKE OK 1.14.1`.

## 1.14.0 high-resolution and input gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.14.0`.
- [x] `--high-res` is presentation-only: a 300-frame Road Rash frame is a 0-pixel
      difference from a 2x nearest upscale of the native frame.
- [x] OpenGL uploads the two-word line parameters as `RG32UI`; the 480-line rainbow
      background rows are gone.
- [x] Retail ALG Gamegun titles keep a joypad on port 1; Demolition Man starts with the
      pad and connects the gun with F1; full-checksum database input lookup works.
- [x] The legacy gun-only override migration runs once and preserves a later explicit
      override.
- [x] Full suite green (**2,475 tests**), `dotnet format`, `jb inspectcode`, and
      `mkdocs build --strict`.
- [x] Tagged release publishes the five bundles and the signed Linux assets at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.14.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/44781829378> passed all five
      bundle jobs, both Linux package jobs, signing, and the publish job.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/44774987267> passed
      every job after a runner-level rerun of the Linux x64 package job; docs run
      <https://github.com/purelogiccode/5DO/actions/runs/44774985985> deployed Pages
      and published the wiki.
- [x] Downloaded the five bundles to `src/FiveDo.Frontend.Avalonia/bin/Release`; all
      SHA-256 values match `SHA256SUMS.txt`, and the win-x64 CLI `selftest` and
      frontend smoke report `FRONTEND SMOKE OK 1.14.0`.

## 1.13.2 bug-fix gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.13.2`.
- [x] `SYS-26`: movie verification uses the recorded emulated frame span, resolves the
      recorded disc and BIOS, and both a 600-frame disc movie and a 300-frame
      `--state-in` branch verify with exit 0.
- [x] `UX-36`: a partial extraction shows the "5DO cannot start" message with the missing
      file names and exits without a fatal crash or bug report; a complete folder still
      passes the smoke test.
- [x] CHDSharp 1.7.1 with every lock file refreshed; `dotnet restore --locked-mode`
      passes.
- [x] Full suite green (**2,449 tests**), `dotnet format`, `jb inspectcode`, and
      `mkdocs build --strict`.
- [x] Tagged release publishes the five bundles and the signed Linux assets; the
      download verification in [LinuxDistribution.md](LinuxDistribution.md) §3 passes
      from a clean download.

## 1.13.0 native Metal and signed Linux gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs status,
      MkDocs navigation, AppStream `<release>`, changelog, and release notes to `1.13.0`.
- [x] macOS: native `CAMetalLayer` presentation, windowed/resize/fullscreen, 320x240
      capture parity, and 3840x2160 offscreen output recorded in
      [Performance.md](Performance.md) §8.8 and [TestCorpus.md](TestCorpus.md) §1.1ct.
- [ ] macOS Retina 2x: unvalidated, blocked by the 1x-only NoMac display
      ([ImplementationPlan.md](ImplementationPlan.md) §4).
- [x] Presentation options: audio channel swap, named void patterns, GPU void color, and
      the emulation-health badge, each with settings round-trip tests.
- [x] Release key configured (`LINUX_GPG_PRIVATE_KEY`/`LINUX_GPG_KEY_ID`), fingerprint
      recorded in [LinuxDistribution.md](LinuxDistribution.md) §4.
- [x] CI signs every push, installs the `.deb`/`.rpm`, runs the sandboxed Flatpak
      `selftest`, and verifies the signed APT/RPM mirror trees.
- [x] Full suite green (2,439 tests), `dotnet format`, `jb inspectcode`, and
      `mkdocs build --strict`.
- [x] Tagged release publishes the bundles and the signed Linux assets, and the download
      verification in [LinuxDistribution.md](LinuxDistribution.md) §3 passes from a clean
      machine (v1.13.0: keyring imported to `E69F…4075`, good signatures on the manifest
      and the `.deb`, manifest hash matched).

## 1.12.0 macOS GPU gate

- [x] Bump `FiveDoVersion.Version`, `Directory.Build.props`, README, docs index, wiki,
      MkDocs navigation, changelog, and release notes to `1.12.0`.
- [x] Build with only the .NET 11 SDK on Windows (no `DOTNET_ROLL_FORWARD` environment
      override); the shader target rolls the net8.0 tool forward automatically.
- [x] macOS arm64: full suite **2,394/2,394**, CLI `selftest`, frontend `--smoke-test`,
      all eight Vulkan filter probes, and a 600-frame Wolfenstein 3D boot.
- [x] macOS arm64: packaged `.dmg`/`.pkg`/`.tar.gz`; CLI and frontend smoke pass from the
      tarball and the mounted DMG; SHA-256 checksums verify.
- [x] macOS evidence and limits recorded in `Compatibility.md` §10.4, `KnownIssues.md`,
      `Video.md`, `Vulkan.md`, and `ImplementationPlan.md` §4.6.
- [x] Release apphosts switched to **self-contained** single files
      (`--self-contained true -p:PublishSingleFile=true`); the .NET 11 runtime is
      embedded and no runtime folder is staged.
- [x] Release workflow builds and publishes all five bundles and `SHA256SUMS.txt`;
      every checksum verified after download. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/44141799807>; CI run
      <https://github.com/purelogiccode/5DO/actions/runs/44144837632> and platform
      runtime run <https://github.com/purelogiccode/5DO/actions/runs/44141793058> passed.
- [x] Record the release run links and the current suite count in `Status.md`/`README.md`.

---

## Linux distribution gate (v1.12.0, historical)

The Linux packaging scripts are in `packaging/linux/` and run from
`.github/workflows/linux-packages.yml`. This gate turns them into release evidence; the
runbook and verification commands are in
[LinuxDistribution.md](LinuxDistribution.md). Release assets are validated with
`SHA256SUMS` only; no GPG signatures or keyring are published.

- [ ] `linux-packages.yml` builds `.deb`, `.rpm`, AppImage, and Flatpak for x64 and
      arm64 from the release bundles.
- [ ] The Linux bundle contains the packager files under `packaging/` and the
      `5do.desktop` fullscreen action validates.
- [ ] `5do-cli doctor --strict` and `5do-cli bios discover --json` behave on the target host
      (the first-run guide offers the discovered BIOS when one exists).
- [ ] `desktop-file-validate`, `appstreamcli validate --no-net`, and
      `update-mime-database` pass on the shipped desktop/MIME/metainfo files.
- [ ] The AppStream `<release version="...">` entry matches `Directory.Build.props`
      and the screenshots resolve on the published docs site.
- [ ] `dpkg-deb -f` shows no `dotnet-runtime` dependency and the expected
      X11/fontconfig/freetype/GL dependency list.
- [ ] `sudo apt install ./5do_<version>_amd64.deb` succeeds on a stock Debian/Ubuntu
      host (the dependency list resolves), `5do --version` runs, and `sudo apt remove 5do`
      removes the symlinks.
- [ ] `sha256sum -c SHA256SUMS-linux.txt` passes from a clean download, and
      `sha256sum -c SHA256SUMS.txt` passes for the five bundles and the Linux packages.
- [ ] `sudo dnf install ./5do-<version>-1.x86_64.rpm` succeeds on Fedora; the release
      RPMs are not header-signed.
- [ ] `flatpak install --user ./5do-<arch>.flatpak` succeeds and
      `flatpak run --command=5do-cli io.github.purelogiccode.FiveDO selftest --json`
      passes inside the sandbox on a matching host.
- [ ] The release page lists the `.deb`/`.rpm` files, both AppImages (+ `.zsync`), both
      Flatpak bundles, and both checksum manifests, with no signature or keyring assets;
      no repository is hosted or required.
- [ ] Each AppImage's `--appimage-updateinfo` reports
      `gh-releases-zsync|purelogiccode|5DO|latest|5do-*-linux-<arch>.AppImage.zsync`, the
      `.zsync` `URL:` points at the versioned AppImage, and `AppImageUpdate` finds the
      next release through the published `.zsync`.
- [ ] The run links and install commands are recorded in
      [Installers.md](Installers.md), [TestCorpus.md](TestCorpus.md), and the release
      notes.

---

## 1.1.0 maintenance gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.1.0`.
- [x] Move the OpenAL Soft license text to `docs/OpenAL-Soft-COPYING.txt` and remove
      the nested `docs/licenses/` folder.
- [x] Every bundle copies the license to `docs/OpenAL-Soft-COPYING.txt`.
- [x] Game library deduplicates copies of the same game by 3DO game ID.
- [x] Desktop status bar no longer shows the `frame ... PC ... cyc` counter.
- [x] CLI and desktop logging route through Serilog; warning-and-higher events reach
      the bug-report API with environment, error, and exception blocks.
- [x] CLI and desktop launch statistics call the ApplicationStats endpoint.
- [x] Full suite **1,475/1,475**, `dotnet format --verify-no-changes`, and
      `jb inspectcode --severity=WARNING` are clean.
- [x] CI cross-publishes the macOS x64 bundle on Linux and validates its Mach-O
      architecture, avoiding the unavailable hosted macOS runner.
- [x] Build the three bundles. Windows and Linux bundles passed CLI `selftest` and
      desktop `--smoke-test`; the macOS x64 bundle is cross-published on Linux and
      validated as Mach-O x86_64, matching the v1.0.0 runtime-validation scope.
- [x] Publish `v1.1.0` and verify `SHA256SUMS.txt`.

---

## 1.3.0 field-handling gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.3.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.3.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Update the MkDocs navigation and the curated wiki sidebar with the 1.3.0 pages.
- [x] Full suite **1,833/1,833** passes in Debug and Release;
      `dotnet format --verify-no-changes` is clean.
- [x] Verify VID-04: bob/weave/blend, auto detection, PAL 288→576, high-res fallback,
      aspect-aware viewports, per-game/CLI selection, and screenshot/GIF behavior.
- [x] Verify 240p hashes are unchanged: 3,000-frame bob-vs-auto runs of Road Rash,
      Space Ace, and Alone in the Dark, plus 300-frame Wolfenstein 3D and Lemmings.
- [x] Build all six framework-dependent single-file bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`; verify arm64 apphost
      machine types.
- [x] Create and push tag `v1.3.0`; the release workflow published six versioned
      bundles and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.3.0>. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42235476257> passed all six
      bundle jobs and the publish job; all six checksums verify. Local bundles are in
      `src/FiveDo.Frontend.Avalonia/bin/Release`; every historical release asset is
      archived under `github-releases/` there.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42235456021> passed; the
      1.3.0 release page, What's New, release notes, and wiki page return HTTP 200.

---

## 1.4.0 feature and accuracy gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.4.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.4.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Update the MkDocs navigation and the curated wiki sidebar with the 1.4.0 pages.
- [x] Full suite **1,905/1,905** passes in Debug and Release;
      `dotnet format --verify-no-changes` is clean;
      `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Verify UX-26 cover catalog, SYS-06 unsigned-disc patching, VID-12 latency controls,
      the exact NTSC clock, VDLP blanking/background, and the OpenAL switching/test-tone
      fixes are documented and covered by tests.
- [x] Build all six framework-dependent single-file bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
      Local bundles: `5do-1.4.0-{win-x64,win-arm64}.zip` and
      `5do-1.4.0-{linux-x64,linux-arm64,osx-x64,osx-arm64}.tar.gz`.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.4.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test` (`FRONTEND SMOKE OK 1.4.0`);
      CI verifies the arm64 apphost machine types.
- [x] Create and push tag `v1.4.0`; the release workflow published six versioned bundles
      and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.4.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42399055155> passed all six
      bundle jobs and the publish job; all six checksums verify locally. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42398646569> passed every
      required job. Local bundles are in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.4.0 release page, What's New, release notes, and wiki page. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42399572702> passed build,
      Pages deploy, and wiki publish; the 1.4.0 What's New and wiki release page are
      live.

---

## 1.5.0 accuracy and GPU-HQx gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.5.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.5.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Update the MkDocs navigation and the curated wiki sidebar with the 1.5.0 pages.
- [x] Full suite **1,939/1,939** passes in Debug;
      `dotnet format --verify-no-changes` is clean;
      `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Verify GPU HQx 2x/3x/4x rule-table parity in Direct3D 11 and Vulkan, plus the
      WGL/ANGLE GL probe path.
- [x] Verify the 24-bit VDL background, zero-entry stop, field-boundary `RunFrame`,
      CD poll/FIQ/READ_DATA parity, and the differential harness reports are documented
      and covered by tests.
- [x] Build all six framework-dependent single-file bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
      Local bundles: `5do-1.5.0-{win-x64,win-arm64}.zip` and
      `5do-1.5.0-{linux-x64,linux-arm64,osx-x64,osx-arm64}.tar.gz`; all six SHA-256
      checksums verify.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.5.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files. CI verifies every bundle tree; local
      extraction of `5do-1.5.0-win-x64.zip` confirms the same contents.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.5.0`, `windowState=Normal` and `windowState=FullScreen`);
      CI verifies the arm64 apphost machine types.
- [x] Create and push tag `v1.5.0`; the release workflow published six versioned
      bundles and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.5.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42445302517> passed all six
      bundle jobs and the publish job. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42445297515> passed every
      required job.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.5.0 release page, What's New, release notes, and wiki page. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42445297539> passed build,
      Pages deploy, and wiki publish; `WhatsNew.html`, `ReleaseNotes-1.5.0.html`, and
      `wiki/Release-1.5.0` return HTTP 200.

---

## 1.6.0 compatibility-completion gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.6.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.6.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Update the MkDocs navigation and the curated wiki sidebar with the 1.6.0 pages.
- [x] Full suite **2,061/2,061** passes in Debug;
      `dotnet format --verify-no-changes` is clean;
      `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Verify the CD poll reset, guest drive speed, SESSION INFO, TOC Q-position,
      volume-header readable-disc limit, FIQ source tracing, and CD-ROM state v5 are
      documented and covered by tests.
- [x] Verify the 378-title ledger and comparison outputs:
      `tools/verify-beyond-title-ledger.py` passes with 375 Playable, 0 Behind/Regression,
      and a strict peer superset; `tools/generate-compat-comparison.py --check` reports
      the committed outputs are current.
- [x] Verify settings/NVRAM persistence fallback, newer-schema backup, and input
      normalization with unit tests and the locked-settings desktop reproduction.
- [x] Build all six framework-dependent single-file bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
      Local bundles: `5do-1.6.0-{win-x64,win-arm64}.zip` and
      `5do-1.6.0-{linux-x64,linux-arm64,osx-x64,osx-arm64}.tar.gz`; all six
      `SHA256SUMS-1.6.0.txt` entries verify.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.6.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.6.0`); CI verifies the arm64/macOS apphost machine types.
- [x] Create and push tag `v1.6.0`; the release workflow published six versioned
      bundles and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.6.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42552318341> passed all six
      bundle jobs and the publish job. All six published `SHA256SUMS.txt` entries verify
      locally. Local bundles are in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.6.0 release page, What's New, release notes, and wiki page. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42552303805> passed build,
      Pages deploy, and wiki publish; `ReleaseNotes-1.6.0.html`, `WhatsNew.html`, and
      `wiki/Release-1.6.0` return HTTP 200.

---

## 1.7.0 platform and media-polish gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.7.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.7.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`, and
      `docs/Installers.md`.
- [x] Full suite **2,124/2,124** passes in Debug;
      `dotnet format --verify-no-changes` is clean;
      `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Verify CD subcode/Q, the 2449-byte wire size, CD-ROM state v6 with v5
      compatibility, `disc convert`, focus-loss pausing, void patterns, VDLP pixel
      formats, pointer input scripts, and the macOS HID mapper are covered by tests.
- [x] Verify the extraction bug fixes: CHD conversion preserves a same-stem BIN and a CUE
      output cannot overwrite the source BIN.
- [x] Build all six framework-dependent bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
      Local copies: `5do-1.7.0-{win-x64,win-arm64}.zip`,
      `5do-1.7.0-{linux-x64,linux-arm64}.tar.gz`, and
      `5do-1.7.0-{osx-x64,osx-arm64}.dmg`. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42877150967> passed every
      required job, including both native macOS DMG builds.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.7.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files. CI and the local PE/ELF checks passed.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.7.0`); CI verifies the arm64/macOS apphost machine types and
      publishes the macOS DMG. Native runtime smoke run
      <https://github.com/purelogiccode/5DO/actions/runs/42876332881> passed macOS
      x64/arm64, Linux arm64, and Windows arm64.
- [x] Create and push tag `v1.7.0`; the release workflow published six versioned bundles
      (macOS as DMG) and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.7.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42878260384> passed all six
      bundle jobs and the publish job. All six published checksums verify locally, and
      the release assets were copied into
      `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.7.0 release page, What's New, release notes, and wiki page. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42878398641> passed build,
      Pages deploy, and wiki publish.

---

## 1.7.1 desktop-startup and dependency gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.7.1`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.7.1.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Include the dependency updates: Avalonia 12.1.6, System.CommandLine 3.0.0, and
      Microsoft.NET.Test.Sdk 18.11.1.
- [x] Route CHD readers directly to CHDSharp read-ahead and keep the sector prefetcher
      below normal priority with a yield between sectors.
- [x] Full suite **2,125/2,125** passes in Debug; `dotnet format --verify-no-changes`
      is clean; `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Verify desktop Road Rash, Lemmings, and Space Ace runs report no sustained audio
      underruns and no skipped frames after startup.
- [x] Build all six framework-dependent bundles from the `v1.7.1` tag and keep local
      copies in `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older
      artifacts.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.7.1 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Create and push tag `v1.7.1`; the release workflow publishes six versioned bundles
      and `SHA256SUMS.txt`. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42898378598> passed all six
      bundle jobs and the publish job at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.7.1>; all six checksums
      verify and the assets were copied into
      `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.7.1 release. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42897688864> passed build,
      Pages deploy, and wiki publish; `WhatsNew.html`, `ReleaseNotes-1.7.1.html`, and
      `wiki/Release-1.7.1` return HTTP 200.

## 1.8.0 filters and toolchain gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.8.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.8.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`,
      `docs/ImplementationPlan.md`, `docs/KnownIssues.md`, `docs/Roadmap.md`, and the wiki.
- [x] Move the SDK pin to `11.0.100`, target `net11.0`, use C# 15, and update all
      workflows, tools, and build paths from `net10.0` to `net11.0`.
- [x] Add MMPX 2x and Catmull-Rom bicubic filtering in OpenGL/GLES, Direct3D 11, Vulkan,
      and the CPU fallback; add 5:4/16:9/16:10/21:9 aspect presets.
- [x] Fix the invalid `global.json` version, the MMPX luma tie-break/triangle-tip rules,
      and the OpenGL MMPX finishing sampler.
- [x] Full suite **2,158/2,158** passes in Debug; `dotnet format --verify-no-changes`
      is clean; `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Local win-x64 framework-dependent bundle verified: CLI `--version`/`selftest`,
      frontend `FRONTEND SMOKE OK 1.8.0`, `whatsnew.md`/release notes present, and no
      runtime, PDB, or XML files.
- [x] Build all six framework-dependent bundles from the `v1.8.0` tag and keep local
      copies in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.8.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Create and push tag `v1.8.0`; the release workflow published six versioned bundles
      and `SHA256SUMS.txt` at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.8.0>. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/42959751665> passed all six
      bundle jobs and the publish job; all six checksums verify and the assets are kept
      in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/42958451196> passed
      every required job: build/test on Windows/Linux/macOS, trimmed CLI/frontend,
      both NativeAOT apphosts, the six bundle jobs, and the aggregate gate. Platform
      runtime run
      <https://github.com/purelogiccode/5DO/actions/runs/42958451118> passed macOS
      x64/arm64, Linux arm64, and Windows arm64.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.8.0 release, including `WhatsNew.html`, `ReleaseNotes-1.8.0.html`, and
      `wiki/Release-1.8.0`. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/42957782832> passed build,
      Pages deploy, and wiki publish.

---

## 1.9.0 feature and interoperability gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.9.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.9.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`,
      `docs/ImplementationPlan.md`, `docs/KnownIssues.md`, `docs/Roadmap.md`, the MkDocs
      navigation, and the wiki.
- [x] Add English/German localization, `--locale`/`--list-locales`, Settings > General >
      UI language, and the translated smoke marker.
- [x] Add external metadata lookup, the deterministic cache, and manual media
      attachments in the CLI and Game Metadata window.
- [x] Add physical optical-drive boot, the Windows DirectInput/HID gamepad backend,
      controller preview, auto-crop, and display-sleep inhibition.
- [x] Add Lua input scripting, the input timeline, and best-effort 4DO `.4dosav`
      import/export.
- [x] Fix the invalid FILETIME scan abort, the OpenGL FBO fallback, and the metadata,
      optical-handle, and DirectInput lifetime defects found in review.
- [x] Full suite **2,252/2,252** passes in Debug; `dotnet restore --locked-mode`,
      `dotnet build`, and `dotnet format --verify-no-changes` are clean; a clean-cache
      `jb inspectcode --severity=WARNING` reports 0 results.
- [x] Local win-x64 framework-dependent bundle verified: CLI `--version`/`selftest`,
      frontend `FRONTEND SMOKE OK 1.9.0`, `whatsnew.md`/release notes present, and no
      runtime, PDB, or XML files.
- [x] Build all six framework-dependent bundles from the `v1.9.0` tag and keep local
      copies in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the 1.9.0 release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Create and push tag `v1.9.0`; release run
      <https://github.com/purelogiccode/5DO/actions/runs/43558324543> built and
      published six versioned bundles and `SHA256SUMS.txt` at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.9.0>. All six checksums
      verify and the assets are kept in `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/43558322127> passed
      every required job: build/test on Windows/Linux/macOS, the RID-agnostic lock
      check, format, benchmark gates, trimmed CLI/frontend, both NativeAOT apphosts,
      the six bundle jobs, and the aggregate gate.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for the
      1.9.0 release. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/43557896567> passed;
      `WhatsNew.html`, `ReleaseNotes-1.9.0.html`, and `wiki/Release-1.9.0` return
      HTTP 200.

---

## 1.9.1 localization and quality-of-life gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.9.1`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.9.1.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`, the
      MkDocs navigation, and the curated wiki pages.
- [x] Add Brazilian Portuguese, French, Spanish, Italian, Japanese, Korean, and
      Simplified Chinese catalogs; every translated catalog covers every non-tooltip
      key and the core shell tooltips (591 keys each).
- [x] Fix the language-switch regression so selecting English after German restores the
      labels in the same session, including when `--locale` was used for the launch.
- [x] Implement the two-step Escape shortcut: first press pauses, second press closes
      5DO; fullscreen, quick-menu, library, text entry, resume/stop, and focus changes
      keep priority. `EscapeQuitPolicyTests` cover the sequence.
- [x] Full suite **2,259/2,259** passes in Debug and Release;
      `dotnet restore --locked-mode`, `dotnet build`,
      `dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING`
      report no warnings or errors.
- [x] Build all six framework-dependent bundles from the `v1.9.1` tag, verify contents
      and apphost architectures, and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release`. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/43566963957> built and
      published them.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.9.1`) and translated smoke markers
      (`locale=fr`, `firstMenuHeader=Fichier`; `locale=ja`,
      `firstMenuHeader=ファイル`).
- [x] Create and push tag `v1.9.1`; the release workflow published six versioned bundles
      and `SHA256SUMS.txt` at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.9.1>. All six checksums
      verify locally.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/43565870407> passed
      every required job after one Windows ILLink rerun: Windows/Linux/macOS build-test,
      the RID-agnostic lock check, format, benchmark gates, trimmed CLI/frontend, both
      NativeAOT apphosts, the six bundle jobs, and the aggregate gate.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki for
      `WhatsNew.html`, `ReleaseNotes-1.9.1.html`, and `wiki/Release-1.9.1`. Docs run
      <https://github.com/purelogiccode/5DO/actions/runs/43565870395> passed.

---

## 1.10.2 CDI/NRG and Windows OpenAL patch gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.10.2`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.10.2.md`,
      `README.md`, `docs/index.md`, `docs/Installation.md`, `docs/FAQ.md`,
      `docs/Roadmap.md`, `docs/Status.md`, `docs/KnownIssues.md`,
      `docs/Installers.md`, `docs/TestCorpus.md`, `docs/ImplementationPlan.md`, and the
      MkDocs navigation.
- [x] Full suite **2,365/2,365**; build, locked restore, format, and InspectCode clean.
- [x] Publish win-x64 CLI and frontend; verify `OpenAL32.dll` and `soft_oal.dll` are
      beside `FiveDo.Cli.exe` and `FiveDo.exe`.
- [x] Run the published CLI with `ALSOFT_LOGLEVEL=3`; the log reports OpenAL Soft
      `1.23.1`, and `audio devices --json` lists the `OpenAL Soft on ...` endpoints.
- [x] Verify `package-bundle.ps1` rejects a publish tree without `OpenAL32.dll` and
      includes both DLLs in the local `5do-1.10.2-win-x64.zip`.
- [x] Run the published frontend `--smoke-test`; the marker reports
      `FRONTEND SMOKE OK 1.10.2`.
- [x] Push tag `v1.10.2`; release run
      <https://github.com/purelogiccode/5DO/actions/runs/43776600683> built and
      published the six bundles and `SHA256SUMS.txt`. All six published hashes verify,
      and the assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/43776600895> passed
      after the transient win-x64 artifact-upload retry.
- [x] Docs run <https://github.com/purelogiccode/5DO/actions/runs/43778248201>
      deployed the Pages site and wiki. `WhatsNew.html`,
      `ReleaseNotes-1.10.2.html`, and `wiki/Release-1.10.2` return HTTP 200.

## 1.10.1 RetroAchievements continuity and startup gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.10.1`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.10.1.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`,
      `docs/KnownIssues.md`, `docs/BuildAndTest.md`, `docs/FAQ.md`,
      `docs/ImplementationPlan.md`, `docs/Roadmap.md`,
      `docs/RetroAchievementsCompliance.md`, and the MkDocs navigation.
- [x] Persist achievement hit counts, trigger state, measured values, delta/prior memref
      values, and leaderboard attempts in a dedicated `RetroAchievements` `.tdos`
      section; validate the game hash, IDs, and definition hashes before applying it.
- [x] Wire slot saves, quick saves, and slot loads through
      `ExportProgress`/`ImportProgress`, and reset the runtime when the section is
      missing or incompatible.
- [x] Rename the frontend apphost to `FiveDo`, and update the Windows installer, Linux
      desktop entry/DEB/RPM scripts, macOS app bundle, packaging, CI smoke commands,
      probe tests, and documentation.
- [x] Defer audio initialization, BIOS/disc loading, and metadata/disc-health caches;
      background the application-stats request.
- [x] Enable ReadyToRun for single-file, untrimmed frontend publishes and verify
      win-x64, win-arm64, and linux-x64 builds.
- [x] Make Escape leave fullscreen and pause a running game in one step; the next
      Escape closes 5DO. Keep F11 and Alt+Enter as the independent fullscreen toggles.
- [x] Show a localized **Loading game... / Please wait...** overlay from a fresh game
      start until the first visible frame is presented, with a 30-second safety timeout.
- [x] Convert every release-note Markdown link to an absolute GitHub URL and update the live v1.10.0 release body.
- [x] Full suite **2,344/2,344** passes in Debug; `dotnet build`,
      `dotnet format --verify-no-changes`, and
      `jb inspectcode --severity=WARNING` report no warnings or errors.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.10.1`) from the built bundle, and confirm the renamed
      `FiveDo.exe` apphost.
- [x] Build all six framework-dependent bundles from the `v1.10.1` tag, verify contents
      and apphost architectures, and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release`. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/43760492909> built and
      published them.
- [x] Create and push tag `v1.10.1`; the release workflow published six versioned
      bundles and `SHA256SUMS.txt` at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.10.1>. All six checksums
      verify locally.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/43760004443> passed
      every required job: Windows/Linux/macOS build-test, the RID-agnostic lock check,
      format, benchmark gates, trimmed CLI/frontend, both NativeAOT apphosts, the six
      bundle jobs, and the aggregate gate. Platform runtime validation run
      <https://github.com/purelogiccode/5DO/actions/runs/43760004576> passed.
- [x] Docs run <https://github.com/purelogiccode/5DO/actions/runs/43760004392> deployed
      the Pages site and published the wiki. `WhatsNew.html`,
      `ReleaseNotes-1.10.1.html`, and `wiki/Release-1.10.1` return HTTP 200.
- [ ] RetroAchievements hardcore review: request submitted; awaiting external review
      (`REL-14`). After approval, make `RetroAchievementsCompliance.IsHardcoreApproved()`
      return `true`, remove the pending wording, and run a live hardcore award check.

---

## 1.10.0 RetroAchievements gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.10.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.10.0.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, `docs/Installation.md`,
      `docs/KnownIssues.md`, `docs/Privacy.md`, `docs/Configuration.md`,
      `docs/RetroAchievements.md`, `docs/RetroAchievementsCompliance.md`, and the
      MkDocs navigation.
- [x] Implement the managed rcheevos engine, 3DO `rc_hash_3do` hashing, Web API client,
      per-frame evaluation, OSD notifications, rich presence, leaderboards, hardcore
      rules, and the durable offline unlock queue.
- [x] Verify the 3DO hash byte-for-byte against RAHasher 1.8.3 on real CHD images.
- [x] Enforce hardcore rules: block save-state loading, rewind, frame advance, cheats,
      TAS/movie playback and recording, input recording, the movie editor, and the input
      timeline; allow fast-forward and creating save states; reset the game before a
      casual-to-hardcore session starts.
- [x] Submit leaderboard entries only from hardcore sessions and keep casual-only
      achievement unlocks active in hardcore.
- [x] Isolate achievement, notification, and frame-callback failures from the emulation
      loop.
- [x] Full suite **2,338/2,338** passes in Debug; `dotnet build`,
      `dotnet format --verify-no-changes`, and
      `jb inspectcode --severity=WARNING` report no warnings or errors.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`
      (`FRONTEND SMOKE OK 1.10.0`).
- [x] Build all six framework-dependent bundles from the `v1.10.0` tag, verify contents
      and apphost architectures, and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release`. Release run
      <https://github.com/purelogiccode/5DO/actions/runs/43733549470> and packaging
      refresh run <https://github.com/purelogiccode/5DO/actions/runs/43735694120> built
      and published them.
- [x] Create and push tag `v1.10.0`; the release workflow published six versioned bundles
      and `SHA256SUMS.txt` at
      <https://github.com/purelogiccode/5DO/releases/tag/v1.10.0>. All six checksums
      verify locally.
- [x] CI run <https://github.com/purelogiccode/5DO/actions/runs/43735222579> passed
      every required job: Windows/Linux/macOS build-test, the RID-agnostic lock check,
      format, benchmark gates, trimmed CLI/frontend, both NativeAOT apphosts, the six
      bundle jobs, and the aggregate gate. The final docs-only commit also passed CI run
      <https://github.com/purelogiccode/5DO/actions/runs/43736567771>.
- [x] Docs run <https://github.com/purelogiccode/5DO/actions/runs/43736567863> deployed
      the Pages site and published the wiki. `WhatsNew.html`, `ReleaseNotes-1.10.0.html`,
      and `wiki/Release-1.10.0` return HTTP 200.
- [ ] RetroAchievements hardcore review: request submitted; awaiting external review
      (`REL-14`). After approval, make `RetroAchievementsCompliance.IsHardcoreApproved()`
      return `true`, remove the pending wording, and run a live hardcore award check.

---

## Cover-art hosting gate

- [ ] Run `packaging/package-covers.ps1`; review `artifacts/covers/v1/report.json`.
- [ ] Confirm every catalog image reloads and hashes correctly, and every game ID is
      mapped at most once (the packager verifies this automatically).
- [ ] Upload `artifacts/covers/v1` with `packaging/publish-covers.ps1`; verify
      `https://assets.purelogiccode.com/5do/v1/catalog.json`
      returns the expected `packVersion` and cover count.
- [ ] Test a clean cache on Windows and Linux: catalog refresh, on-demand download,
      bulk-pack download, `covers verify`, and offline fallback to cached/local covers.
- [ ] Confirm the catalog and images are **not** inside any release bundle.
- [ ] Confirm the rights/takedown notice is present in `docs/CoverArt.md` and linked from
      Settings > Covers.

---

## 1.2.2 performance and library gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.2.2`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.2.2.md`,
      `README.md`, `docs/Status.md`, `docs/index.md`, and `docs/Installation.md`.
- [x] Update the MkDocs navigation and the curated wiki sidebar with the 1.2.2 pages.
- [x] Full suite **1,815/1,815** passes; `dotnet format --verify-no-changes` is clean.
- [x] Benchmark gate passes with 0 bytes/frame and p99 within budget.
- [x] Build all six framework-dependent single-file bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release` without deleting older artifacts.
- [x] Verify each bundle contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`,
      `whatsnew.md`, the release notes, and the legal notices, and contains no
      `runtime/`, `*.pdb`, or `*.xml` files.
- [x] Verify the x64 CLI `selftest` and desktop `--smoke-test`; verify arm64 apphost
      machine types. CI ran the x64 runtime smoke tests; the local and CI bundle checks
      verified PE x64/ARM64, ELF x86-64/aarch64, and Mach-O x86_64/arm64.
- [x] Audit every commit after `v1.2.1` and fix the eight concrete bugs found:
      JIT register-shift PC delta; stale ROM-bank blocks; stale soft-reset blocks;
      FIQ entry telemetry; prefetch track-sector length; legacy PBUS slots 7-8;
      pointer-exit port bound; ARM clock range.
- [x] Create and push tag `v1.2.2`; the release workflow published six versioned bundles
      and `SHA256SUMS.txt`:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.2.2>. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42169040644> passed all six
      bundle jobs and the publish job; all six checksums verify.
- [x] Confirm the docs workflow deploys the Pages site and publishes the wiki. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/42169037958> passed; the
      1.2.2 release page and wiki page return HTTP 200.

---

## 1.2.1 arm64 packaging gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.2.1`.
- [x] Add `win-arm64`, `linux-arm64`, and `osx-arm64` to the bundle script and CI matrix.
- [x] Verify PE ARM64, ELF aarch64, and Mach-O arm64 apphosts.
- [x] Full suite **1,597/1,597** passes; format and inspectcode are clean.
- [x] Build all six bundles and keep local copies in
      `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Create and push tag `v1.2.1`; the release workflow published six versioned
      bundles and checksums:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.2.1>. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/41583317988> passed all six
      bundle jobs and the publish job; all six `SHA256SUMS.txt` entries verify.

---

## 1.2.0 feature gate

- [x] Bump `FiveDoVersion.Version` and `Directory.Build.props` to `1.2.0`.
- [x] Update `CHANGELOG.md`, `docs/WhatsNew.md`, `docs/ReleaseNotes-1.2.0.md`,
      `README.md`, `docs/Status.md`, and `docs/index.md`.
- [x] Verify the Direct3D 11 backend, startup release checks, fuzz harness,
      per-edge overscan/void border, screenshot gallery, refresh-rate setting, flat
      CHD/raw ISO support, and FIQ/DMA/DSP audit changes are documented.
- [x] Full suite **1,597/1,597** passes; `dotnet format --verify-no-changes` is clean.
- [x] `jb inspectcode --severity=WARNING` reports 0 results before producing bundles.
- [x] Build the Windows, Linux, and macOS x64 bundles.
- [x] Windows/Linux bundle CLI `selftest` and desktop `--smoke-test` pass; the macOS
      bundle is validated as Mach-O x86_64. CI run
      <https://github.com/purelogiccode/5DO/actions/runs/41581528432> passed all three
      bundle jobs and the publish job.
- [x] Keep local bundle copies under `src/FiveDo.Frontend.Avalonia/bin/Release`.
- [x] Create and push tag `v1.2.0`; the release workflow published the bundles,
      checksums, and release notes:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.2.0>. All three
      `SHA256SUMS.txt` entries verify.

---

## 0. Recommended v1 scope

These are recommendations; the release owner confirms or changes them in section 1.
The important rule is: **do not claim a platform or a playable title that has not
been validated.**

| Item | Recommended v1 scope | Notes |
|---|---|---|
| Validated desktop platform | **Windows x64 and Linux x64** | Windows WGL/ANGLE/GLES and Linux hardware OpenGL/Vulkan X11 validated; CPU fallback works |
| Secondary desktop builds | **macOS arm64** (Vulkan/MoltenVK); **Windows arm64** and **Linux arm64** native runtime smoke | GLES 3.1, Tier B timing, Retina 2x, and DPI are unvalidated; Raspberry Pi is out of scope |
| Compatibility set | **414 unique titles / 378 game-test-set titles**; 375 playable under the binary beyond-title rule | Per-title status must stay honest and evidenced; `TEST-09` adds the longer full-library soak |
| Disc formats | ISO, BIN, CUE+BIN, CHD, CDI, NRG, Alcohol MDS/MDX, CloneCD CCD/IMG/SUB, ZIP/7z | Implemented and tested; real MDS/CCD boot-hash parity remains `SYS-29` |
| Renderer | OpenGL default, optional Vulkan/Direct3D 11, CPU fallback | Filter family is complete; high-refresh frame interpolation is implemented (`VID-22`) |
| Packages | One bundle per system and architecture | `5do-<version>-win-x64.zip`, `5do-<version>-win-arm64.zip`, `5do-<version>-linux-x64.tar.gz`, `5do-<version>-linux-arm64.tar.gz`, `5do-<version>-osx-arm64.dmg`; each contains the CLI, desktop app, README/license/notices/whatsnew. The .NET 11 runtime is embedded. Windows also ships unsigned `5do-<version>-win-x64-setup.exe` / `win-arm64-setup.exe` installers; Linux ships `.deb`/`.rpm`/AppImage/Flatpak |
| Distribution model | **Donationware** | Non-commercial, source-available; voluntary donations only, no sales. The 2026-11-25 `REL-13` decision retains the FreeDO modified GNU LGPL; the 4DO game database is GPL-2.0 |
| Version | **`v1.28.3`** | Bump `FiveDoVersion.Version` and `Directory.Build.props`; earlier releases are historical |
| Release timing | **Tagged and released (2026-12-27)** | Local Debug/Release gate, docs checks, and smoke passed; the v1.28.3 tag runs the native release workflow to publish bundles, DMG, installers, Linux packages, and checksums; CI/docs/platform workflows run on the tagged commit |

---

## 1. Scope and decisions

- [x] Confirm supported RIDs and which one is the **validated** target:
      **Windows x64** is the validated target for 1.0.0; Linux x64 full suite and CLI/frontend smoke
      passed and GPU presentation is preview/best-effort. The other RIDs are build
      artifacts only unless separately smoke-tested.
- [x] Confirm the supported title list and each title's status:
      **Playable**, **Boots/menus**, or **Known issues** (12 documented titles; five
      showcase titles with scripted gameplay evidence).
- [x] Confirm the release version: **1.0.0**; legal/distribution sign-off is recorded.
- [x] Confirm the distribution model and license in `docs/Licensing.md`:
      FreeDO modified GNU LGPL, **donationware** (non-commercial/source-available;
      voluntary donations, no sales), recorded in the root `LICENSE`.
- [x] Confirm installers/signing/notarization are **out of scope** for 1.0.0.
- [x] Record the decisions in this file and in `docs/Status.md`.

Recommended title statuses:

| Title | v1 status to document |
|---|---|
| Wolfenstein 3D | Playable: fresh game, movement/fire, save/load; known long load |
| Lemmings | Playable: passcode path, gameplay start, save/load |
| Road Rash | Playable race, not full-race completion; document the known wreck/end state |
| Alone in the Dark | Playable room/menu/intro; inventory not scripted |
| Space Ace | Playable interactive scene start; longer decisions unvalidated |
| Gex | Boots/attract scene; input not scripted |
| Need for Speed | Boots/menus; input not scripted |
| Super Street Fighter II Turbo | Boots/attract match; input not scripted |
| Total Eclipse | Boots/attract gameplay; input not scripted |
| Killing Time | Boots/title menu; input not scripted |
| Theme Park | Boots/title menu; captured menu audio is silent |
| Return Fire | Boots/menu; input not scripted |

---

## 2. Legal and attribution (hard gate)

- [x] Distribution/license decision recorded in `docs/Licensing.md` and the root
      `LICENSE`.
- [x] `THIRD-PARTY-NOTICES.md` covers FreeDO/4DO, Opera/libopera, CHDSharp, Avalonia,
      Silk.NET, Serilog and its console/file sinks, the bundled OpenAL Soft 1.23.1
      runtime, and other NuGet dependencies. See
      [`ReleaseLegalReview.md`](ReleaseLegalReview.md).
- [x] OpenAL Soft LGPL-2.0-or-later obligations (notice, corresponding source
      offer, relinking rights) are included in the release decision. The runtime is
      bundled in the Windows/Linux/macOS x64 bundles. Evidence: `docs/OpenALSoft.md`
      records the notice, the exact upstream 1.23.1 source, the three-year written
      source offer, and relinking instructions; `docs/OpenAL-Soft-COPYING.txt`
      contains the complete LGPL-2.0 text; `packaging/package-bundle.ps1` copies both
      into every bundle, and the win-x64 bundle was inspected after packaging.
- [x] 4DO game database GPL-2.0 obligations: `docs/GPL-2.0.txt` contains the complete
      text, the XML carries the copyright/license header, and
      `packaging/package-bundle.ps1` copies the text into every bundle.
- [x] MDSSharp 1.3.0 and CCDSharp 1.0.3 are MIT-licensed managed libraries; their
      notices are recorded in `THIRD-PARTY-NOTICES.md` and no native runtime is bundled.
- [x] About dialog and CLI `--version`/license output are current.
- [x] No BIOS ROM, disc image, extracted asset, WAV capture, or copyrighted game
      content is tracked in the repository; packaging uses only publish output plus
      README/notices/licensing.
- [x] Release owner/legal sign-off recorded in section 6: project owner retained
      distribution under the FreeDO modified GNU LGPL as free, open-source
      donationware (non-commercial; voluntary donations only), and resolved the 4DO
      game database as GPL-2.0, 2026-11-25.

This is the only item that can block the release independently of engineering. Start
it first. The engineering audit and the remaining owner/legal decisions are recorded
in [`ReleaseLegalReview.md`](ReleaseLegalReview.md).

---

## 3. Build, test, and CI

- [x] `dotnet build 5DO.sln -c Release` passes with 0 warnings and 0 errors
      (1.0.0).
- [x] `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release` passes:
      **1,815/1,815** with the current tree.
- [x] `dotnet format 5DO.sln --verify-no-changes` passes.
- [x] `jb inspectcode 5DO.sln --severity=WARNING` reports 0 warnings and 0 errors
      (2026-11-02).
- [x] CI is green on the supported runners (2026-11-02): Windows, Linux, macOS,
      NativeAOT CLI/frontend, unified bundle builds, CodeQL, docs, and dependency review.
- [x] Synthetic benchmark `--gate` passes: 2.28 ms/frame core mean, 4.03 ms core
      p99, 4.66 ms total p99, 0 bytes/frame.
- [x] Bundle CLI smoke test passes: `--version`, `selftest --json`,
      `bench --frames 2 --json`, `info`, and a 300-frame disc run.
- [x] Bundle frontend smoke test passes (`--smoke-test`).
- [x] Linux x64 smoke test passes (2026-11-02): the full test suite **1,473/1,473**,
      CLI `selftest`, `bench`, `info`, `bios info`, a 3,000-frame Wolfenstein boot,
      non-silent audio, and the frontend `--smoke-test` on Linux Mint 22.3. The GL probe
      timed out under llvmpipe, so Linux GPU presentation is preview/best-effort; see
      [`Compatibility.md`](Compatibility.md) §10.3.
- [x] NativeAOT CLI/frontend smoke tests are not shipped in 1.0.0; the
      framework-dependent single-file bundles are the release artifacts.
- [x] Native platform runtime smoke passes on macOS x64/arm64, Linux arm64, and
      Windows arm64 (2026-11-10, run 42770783778): CLI `selftest` and frontend
      `--smoke-test` on each runner.

Suggested commands:

```powershell
dotnet build 5DO.sln -c Release
dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release
dotnet format 5DO.sln --verify-no-changes
jb inspectcode 5DO.sln --severity=WARNING --no-build
dotnet run -c Release --project benchmarks/FiveDo.Benchmarks -- --frames 600 --gate
gh workflow run platform-runtime.yml
```

---

## 4. Stability and compatibility

Run a **10-minute soak** (36,000 frames at 60 Hz) on each showcase title, and at least
a boot/menu soak on the remaining supported titles. Record final PC and frame hash;
compare against `docs/TestCorpus.md` where a baseline exists.

Use `tools/release-soak.ps1` for the per-machine run. The corpus differs between the
two development machines, so a `Missing on this machine` row is expected and is not a
failure. The script uses archived 12k states for absent discs when available and
writes `summary.md`/`summary.json` for the release evidence.

### 4.1 Full-collection compatibility sweep (M13)

The v1.0 release uses the full local collection's recorded loadability status; the
post-1.0 visual review continues from it. See [`CompatibilitySweep.md`](CompatibilitySweep.md)
and [`GameCompatibilityList.md`](GameCompatibilityList.md).

- [x] Run the 3,000-frame loadability sweep over `J:\Panasonic 3DO` (589 CHDs) and
      `G:\MAME\MAME Software List CHDs\3do` (5 CHDs): 594 tested, 593 render,
      1 known boot failure (`Crash 'n Burn` Japan), 0 not loadable.
- [x] Every image has a loadability status and an evidence path.
- [x] Every `Not Loadable` result has a triage note and reproduction command (none remain).
- [ ] Rendered titles have a screenshot and a short input smoke test (post-1.0 visual review).
- [ ] The high-resolution pass has a per-title result (post-1.0).
- [x] Linux x64 build/test/smoke results are recorded (2026-11-02): the full test
      suite **1,473/1,473**, CLI `selftest`/`bench`/`info`, a 3,000-frame Wolfenstein
      boot, non-silent audio, and the frontend `--smoke-test` passed on Linux Mint
      22.3. The GL probe timed out under llvmpipe, so GPU presentation is
      preview/best-effort.

M13.5/M13.6 (in-game/visual and high-resolution review) are **post-1.0** and do not
block v1.0. Linux x64 full suite and CLI/frontend smoke passed; the unified bundles are
built and published by CI. Linux GPU presentation remains preview/best-effort.

### 4.2 High-resolution CEL decision (M14 — post-1.0 research)

M14 is **not a v1.0 gate**. The current `--high-res` mode remains opt-in; the default
stays 320x240 + output filtering. Track the research in
[`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).

- [ ] Current `--high-res` mode is measured per tested title (post-1.0).
- [x] True 640x480 prototype is validated or rejected with evidence (post-1.0).
  VID-19 delivered the opt-in `--true-2x` CEL path on 2026-11-16; see
  [`TestCorpus.md`](TestCorpus.md) 1.1cl.
- [ ] 2x supersampling prototype has frame-time/allocations data (post-1.0).
- [ ] GPU CEL feasibility note has a parity/performance estimate (post-1.0).
- [ ] The default remains compatibility-safe 320x240 + output filtering unless a title
      is explicitly validated.

### 4.3 Existing soak evidence (12-title set)

- [x] Wolfenstein 3D soak: 36,000 frames, exit 0; `0x0814F039`.
- [x] Lemmings soak: 36,000 frames, exit 0; `0x9939D345`.
- [x] Road Rash soak: 36,000 frames, exit 0; `0xBDC2DBEA`.
- [x] Alone in the Dark soak: 36,000 frames, exit 0; `0xBA7F2C8C`.
- [x] Space Ace soak: 36,000 frames, exit 0; `0xFD0F5B72`.
- [x] Gex, Need for Speed, SSF2 Turbo, Total Eclipse, Killing Time, Theme Park,
      and Return Fire: 36,000-frame state soak from the archived 12k states on
      1.0.0 candidate; all exit 0. The source discs for these seven are not present on
      this machine, so this is a continuation soak, not a fresh boot.
- [x] Save/load roundtrip on each showcase title: zero-frame hash matches and two
      120-frame continuations are identical (see `Compatibility.md` §10.2).
- [x] Audio is non-silent 44.1 kHz stereo on the showcase titles and uses the exact
      44,100-sample clock (10.000 s per 600 frames). Road Rash's race mix clips
      (2,036 frames in a 92k-state capture), the 36k Lemmings gameplay state happened
      to be silent while its 23k state is non-silent, and Theme Park's menu is silent;
      all are documented in `TestCorpus.md` 1.5a2. Live OpenAL output, audio-driven
      pacing, WAV analysis, and AOT CLI audio are validated. The 2026-10-28 pass
      fixed the remaining live-output crackle (buffer ownership) and validated it
      with the PCM tap: 0 OpenAL errors, 0 underruns, and 0 discontinuities across
      2,345 buffer boundaries.
- [x] Keyboard input works on the showcase titles through the scripted runs; gamepad
      mapping and merge behavior are covered by unit tests, with hardware validation
      still platform-specific.
- [x] Screenshots and save slots are covered by unit tests and the frontend smoke
      path; a manual click-through was not repeated in this session.
- [x] OpenGL path works (WGL and ANGLE/GLES Accurate parity, 0 different pixels);
      CPU fallback is covered by the existing tests and smoke path.
- [x] `docs/Compatibility.md` updated with the release matrix and §10.2 soak evidence.
- [x] `docs/KnownIssues.md` updated with the Space Ace long no-input wait and the
      remaining platform/gameplay limitations.

Suggested soak command:

```powershell
$env:FIVEDO_GAMES = "J:\Panasonic 3DO"
$env:FIVEDO_DISC  = "$env:FIVEDO_GAMES\Wolfenstein 3D (USA).chd"

dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_DISC" --bios bios/panafz1.bin --frames 36000 `
  --nvram artifacts/soak-w3d.ram --frame-out artifacts/soak-w3d.png --json
```

A known hang at a documented frame is acceptable for v1.0 if `KnownIssues.md` says so.
A new crash, silent corruption, or save-state regression is not.

---

## 5. Packaging and artifacts

**Hard gate:** a release must **produce and publish runnable bundles/binaries**. A
source-only tag or GitHub release is not a complete release.

- [x] Publish the CLI and desktop app as framework-dependent single-file apphosts
      (`PublishSingleFile=true`, `PublishTrimmed=false`).
- [x] Do **not** copy the .NET runtime into the bundle. Users must install the .NET 11
      runtime on their machine; `PACKAGE.txt` and the README record the requirement.
- [x] Build one bundle per system with `packaging/package-bundle.ps1`:
      `5do-<version>-win-x64.zip`, `5do-<version>-linux-x64.tar.gz`,
      `5do-<version>-osx-x64.tar.gz`.
- [x] Each bundle contains both executables, `README.md`, `LICENSE`,
      `THIRD-PARTY-NOTICES.md`, `whatsnew.md`, `docs/Licensing.md`,
      `docs/ReleaseLegalReview.md`, `docs/OpenALSoft.md`,
      `docs/OpenAL-Soft-COPYING.txt`, `docs/GPL-2.0.txt`, the release notes, and
      `PACKAGE.txt`.
- [x] Remove PDB and XML documentation files; they are build outputs, not runtime
      dependencies.
- [x] Keep the native OpenAL Soft/Skia/ANGLE libraries beside the apphosts so the
      LGPL replacement rights remain practical.
- [x] `PACKAGE.txt` records component `bundle`, RID, version, commit, UTC build time,
      the .NET 11 runtime requirement, launch commands, and the no-BIOS/no-disc notice.
- [x] No runtime folder, PDBs, XML docs, or copyrighted content in release bundles.
- [x] Extract each bundle to a clean folder and run the CLI/frontend smoke test.
- [x] SHA-256 checksums generated for every bundle.
- [x] CI builds the Windows/Linux bundles on their native runners, cross-publishes the
      macOS x64 bundle on Linux, verifies that no runtime or XML files are present, and
      publishes them with the checksums; the docs workflow updates GitHub Pages and the
      wiki.
- [x] Local copies are written to `src/FiveDo.Frontend.Avalonia/bin/Release`.

### 5.1 Single-file decision (changed in 1.12.0)

The v1.0.0 distribution model was framework-dependent: users installed the .NET 11
runtime separately. **As of 1.12.0 the release uses self-contained single-file
apphosts.** Each app embeds the .NET 11 runtime (roughly 70-100 MB before compression),
so a download runs without a separate runtime install. The bundle still contains no
`runtime/` folder because the runtime is inside the single-file executable. This is the
required distribution model for 1.12.0 and later.

---

## 6. Release mechanics and sign-off

- [x] Bump `FiveDoVersion.Version` in `src/FiveDo.Core/FiveDoVersion.cs` to
      `1.0.0` (and `Directory.Build.props`).
- [x] Move the `CHANGELOG.md` `[Unreleased]` section to `1.0.0` and date it.
- [x] Write release notes: feature summary, supported platforms, supported titles,
      known issues, BIOS/disc requirements, license.
- [x] Tag the release (`v1.0.0`).
- [x] Attach the unified bundles and checksums to the release (published on GitHub:
      <https://github.com/purelogiccode/5DO/releases/tag/v1.0.0>).
- [x] CI release workflow builds the bundles, writes `SHA256SUMS.txt`, updates the
      release, and removes obsolete per-component assets.
- [x] Update README, `docs/Status.md`, `docs/Compatibility.md`,
      `docs/KnownIssues.md`, `docs/WhatsNew.md`, and the release docs.
- [x] Record the post-1.0 backlog in `docs/ImplementationPlan.md`.

| Sign-off | Name | Date |
|---|---|---|
| Release owner | Project owner (purelogiccode) | 2026-11-02 |
| Legal / distribution | Approved: FreeDO modified GNU LGPL, donationware | 2026-11-02 |
| License review | Retained FreeDO modified GNU LGPL; 4DO database GPL-2.0; distro/Flathub not eligible | 2026-11-25 |
| Compatibility / QA | Documented-compatibility scope: 593/594 render, 12-title matrix; Linux x64 full suite | 2026-11-02 |
| Packaging / CI | Unified framework-dependent bundles, no bundled runtime, release workflow | 2026-11-02 |

---

## 7. Post-1.0 backlog (explicitly not release gates)

- Finish a full Road Rash race and script Alone's inventory/exploration.
- Add input/gameplay scripts for Gex, Need for Speed, SSF2 Turbo, Total Eclipse,
  Killing Time, Theme Park, and Return Fire.
- M13.5 in-game/visual review and M13.6 high-resolution pass.
- M14 high-resolution CEL research (true 640x480, supersampling, GPU CEL feasibility).
- Continue CD/CLIO/MADAM/ARM timing triage with the Opera differential harness.
- GLES 3.1, desktop arm64 hardware, 100/150/200% DPI, and Linux/macOS
  launch validation if not claimed for v1. Raspberry Pi, Android/iOS, and WebAssembly
  are out of scope.
- Tier B 1080p60 timing, 3D CEL profiling, hot-path optimization, and the
  same-machine relative benchmark gate on stable CI hardware.
- Signed/notarized installers remain conditional on certificates/accounts. Unsigned
  Windows (Inno Setup), Linux (`.deb`/`.rpm` + desktop/MIME), and macOS
  (`.app`/`.dmg`/`.pkg`) packaging scaffolding is in `packaging/`; the Windows
  installer and Linux package metadata were validated on 2026-11-10. See
  [`Installers.md`](Installers.md). Frontend NativeAOT audio is covered by the
  2026-11-10 soak; the CLI AOT path remains validated.
- ViewModel tests and UI polish.
- Optional M12 managed ARM JIT (profile first; not needed for v1).

---

## 8. Definition of done

v1.0 is done when sections 1-6 are complete and signed off, the supported set has been
soaked, the compatibility matrix and known issues are honest, and the release artifacts
can be extracted and started on every claimed platform. Full compatibility is **not**
part of this definition. M13.5/M13.6 visual/high-resolution review and M14 research are
post-1.0.
