# Project Status and Next Steps

**2027-01-02, post-v1.28.3 full-codebase deep review (unreleased on `master`):**
Reviewed the core, M2, host, storage, CLI, netplay, frontend, achievements,
diagnostics, tools, and packaging/workflows, and fixed the verified defects without
changing save-state formats, MAME-pinned frame hashes, or recorded compatibility
baselines. Highlights: M2 CDE DMA validation/rollback, MPEG 16bpp bounds, TE
text-mode/flat-W/16bpp-blend/alpha-before-clip and RAM-end wraps; CEL pointer latching,
CD-DA state bounds, unknown-section policy, `FixMode` validation; rewind/PAL/
presented-frame/run-ahead/MP4/IPC lifecycle fixes; netplay lobby cleanup, IPv4-only
resolution, 3/4-player delay-profile distribution and byte accounting; storage/BIOS/
disc/patch/gamedb/library/diagnostics fixes; RetroAchievements queue/comparison/
cancellation fixes; crop/input/audio/instance-lock/IPC Unix socket hardening; release
tag/version validation, macOS installer signing/notarization requirements, deterministic
bundle timestamps, docs-workflow beyond-title checks, and missing lock files for
`FiveDo.Achievements` and `FiveDo.M2.Benchmarks`. Validation: Debug and Release suites
**4,248/4,248** each (includes **276 M2 tests**), Debug/Release builds 0 warnings/0 errors,
`dotnet restore 5DO.sln --locked-mode` with clean lock files, `dotnet format
5DO.sln --verify-no-changes`, `jb inspectcode 5DO.sln --severity=WARNING` (0 results),
compatibility-site/beyond-title data checks, `mkdocs build --strict`, and CI on the
review commit. Details: [`CHANGELOG.md`](https://github.com/purelogiccode/5DO/blob/master/CHANGELOG.md), [WhatsNew.md](WhatsNew.md),
[Compatibility.md](Compatibility.md) §10.42, and
[ImplementationPlan.md](ImplementationPlan.md) §4.9.

**2027-01-02, 3DO M2 third post-Phase-5 optimization pass (commits `488dc39b` / `29f4870d`):**
Per-triangle destination-writer dispatch into a generic `WalkEdgesCore<TWriter>` scanline
loop, zero-length span skip, point PerspectiveZ blend 1/3 span kernels, depth-specialized
bilinear texel readers selected once per span, compressed TEXLOAD full-word constant runs
and bulk MMDMA texture copies, DSPP inline data-RAM fast paths/local operand index/unrolled
exact static-operand copy, and removal of the redundant interpreter `Normal` abort poll.
Paired TC0 A/B medians against `1fb32fce`: polystar-B -3.2%, totlvice-B -5.9%, btltryst-B
-4.1%, heatof11-C -3.8%, evilngt-B -3.5%, hellngt-B -3.6%; default-runtime paired B runs
showed -2.8% to -6.3% on polystar/totlvice/evilngt/hellngt. The five-run absolute sweep ran
during an active unrelated host batch (`XGrid` core-select plus builds), depressing raw
medians ~5-10% (raw 1.26x-2.68x, synthetic CPU 59.17 ms / ~153.7 MIPS vs 53.73 ms /
~169.2 MIPS quiet); all checksums unchanged. Full Debug/Release suites pass 4,193/4,193
(M2 268/268), format/InspectCode clean, state version 31, save states byte-identical to
the pre-pass commit on all six sets at 500 ms, and the 15% baseline gate passes for
synthetic and isolated local attract runs.

**2027-01-02, 3DO M2 second post-Phase-5 optimization pass (commit `d153ff87`):**
Unsigned endpoint range check in TE spans, solid-shaded Z-blend span specialization,
per-span destination-writer dispatch for point/blend 7 and bilinear/blend 3/7
PerspectiveZ spans, inlined cached static-operand templates (`ParseOperandsFast`) for
DSPP arithmetic and single-operand load/store instructions, and a scheduler abort-check
early-out. Five-run medians improved on 12 of 13 scenarios by 0.4-7.8% over the
`5e634b85` sweep (Polystars A 2.3457x / B 1.9073x, Total Vice A 2.3321x / B 2.1440x,
Battle Tryst A 2.0483x / B 1.3689x, Heat of Eleven A 2.1354x / B 1.7297x / C 1.3564x,
Evil Night attract 2.9034x / gameplay 2.0396x, Hell Night attract 2.4152x / gameplay
1.8999x); Polystars B was +0.3% within run-to-run noise, and the worst single run was
1.3318x. Synthetic medians: CPU 53.73 ms (~169.2 MIPS), solid TE 9.70 ms, textured point
TE 5.25 ms, machine 538.00 ms / 5.636x. Full Debug and Release suites pass 4,193/4,193
(M2 268/268), format/InspectCode clean, state version 31 and all checksums/frame hashes
unchanged, and the 15% baseline gate passes for synthetic and all six local 950-frame
attract modes.

**2027-01-02, 3DO M2 post-Phase-5 TE/DSPP optimization pass (commit `5e634b85`):**
Span-level generic destination writers and dedicated 32bpp fast destination writers,
inlined/hoisted bilinear simple-pip sampling with an SSB lookup table, depth-specialized
point samplers, branchless `TexCoordGen` shift clamping, and DSPP precomputed static
operand templates. Five-run medians improved on 12 of 13 scenarios by 0.5-6.4% over the
Phase 5 sweep (Polystars A 2.2831x / B 1.9124x, Total Vice A 2.2248x / B 2.0805x, Battle
Tryst A 1.9885x / B 1.3512x, Heat of Eleven A 2.1271x / B 1.7008x / C 1.3408x, Evil
Night attract 2.7817x / gameplay 1.9322x, Hell Night attract 2.2258x / gameplay 1.7976x);
Polystars B was within run-to-run noise. Synthetic solid TE fell 26.39 -> 10.32 ms and
textured point TE 9.28 -> 5.35 ms; CPU/machine medians were flat. Full Debug and Release
suites pass 4,193/4,193 (M2 268/268), format/InspectCode clean, state version 31 and all
checksums/frame hashes unchanged.

**2027-01-02, 3DO M2 `M2-B` performance gate closed:**
The final five-run acceptance sweep at commit `ca654750` on the reference host (Ryzen 9
7900, 31 GB visible RAM, Windows 11 build 26300, .NET 11.0.1, High performance) put all 13
gated scenarios at **1.3176x-2.6372x** median real time, with the worst single run at
**1.3056x**: Polystars A 2.2465x / B 1.9367x, Total Vice A 2.1820x / B 1.9476x, Battle
Tryst A 1.9790x / B 1.3176x, Heat of Eleven A 1.9971x / B 1.6447x / C 1.3287x, Evil
Night attract 2.6372x / gameplay 1.8434x, and Hell Night attract 2.0975x / gameplay
1.7091x. Cold boot-to-window passes are 1.7579x-2.3840x with every frame hash/checksum
unchanged. Synthetic five-run medians are CPU 53.80 ms (~169.0 MIPS; clean best 53.47 ms /
~170.0 MIPS), solid TE 26.39 ms (best 25.52 ms), textured TE 9.28 ms (best 8.83 ms), and
machine 533.10 ms / 5.69x (best 527.89 ms / 5.74x). The final regression baseline is
`benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json` (the
2027-01-01 baseline remains for history). Validation: Debug and Release builds 0
warnings/0 errors, Debug and Release suites **4,193/4,193** (M2 268/268), `dotnet format`
clean, `jb inspectcode --severity=WARNING` 0 results, state version 31 unchanged, CLI
`selftest` 21/21 (6/6 M2 checks), `m2 smoke` save/resume match on all six sets,
win-x64/linux-x64 bundle smoke (CLI selftest 6/6 M2, frontend `FRONTEND SMOKE OK 1.28.3`,
`docs/M2-Notices.md`, no PDB/XML), and desktop `M2SessionRunner`/audio pacing of 1.0002x
(Polystars) and 0.9920x (Total Vice) with 0 dropped samples/0 underruns/0 AL errors on
OpenAL Soft's null device (no default playback endpoint in the automated session).
Remaining work is outside `M2-B`: `M2-A` deeper title/NVRAM and World Soccer JAA media,
`M2-C` decision-gated hardware extensions, `M2-D` release-tag five-bundle evidence, and
`M2-E` home card-media/PAL edges; optional cross-block superblock/direct-call linking is
deferred and a real-device desktop M2 audio soak was not run.

**2027-01-01, 3DO M2 sibling core merged into `master`:**
The pure C# `FiveDo.M2` sibling core is merged into `master` (branch
`research/3do-m2-core` merged and deleted; integration/CI commit `c7bb66fb`) with
**246 M2 tests** and **4,090 solution tests** passing (machine state version 30). All six
Konami M2 arcade sets (`polystar`, `totlvice`, `btltryst`, `heatof11`, `evilngt`,
`hellngt`) boot to MAME-aligned attract checkpoints; Polystars and Total Vice have
gameplay/save-resume coverage, Battle Tryst decodes live MPEG-1 FMV and pins
character-select/Stage 1 gameplay, opens its service-menu BOOKKEEPING page and pinned
15–18 s opening audio, Evil Night and Hell Night reach light-gun gameplay/reload/
continue/game-over with 40–65 s audio captures, Heat of Eleven '98 reaches Brazil and
Japan match kickoff paths with service-menu clock and 40–65 s audio checkpoints, Total
Vice regional sets pin the shared stop points, and World Soccer JAA pins its DEVICE CHECK
checkpoints. The home FZ-35S/prototype track boots the verified BIOS through
DIPIR/OperaFS/`System.m2` into signed `ponponland` banner/attract/Start+A progression
with 480i frames, control-port pods (pads, mouse, glasses, stick, wheel, light gun,
splitter, keyboard), SplitterJr RTC/NVRAM, MicroSlot/PCMCIA, CDE DMA/GPIO/unique-ID,
LCCD subcode/speed-pitch, and prototype media checkpoints. The core remains a sibling
assembly (`FiveDo.M2`) with desktop/CLI/library/diagnostics/bundle integration shipped;
remaining work is **release-tag five-bundle evidence (`M2-D`), deeper per-title/NVRAM
validation (`M2-A`), broader real-time performance (`M2-B`), home card-media/PAL edges
(`M2-E`), and decision-gated hardware extensions (`M2-C`)**. Details:
[ImplementationPlan.md](ImplementationPlan.md) §2.9/§4.8,
[Create3doM2Core.md](Create3doM2Core.md), [M2MpegDesign.md](M2MpegDesign.md), and
`tests/FiveDo.Tests/M2/`. Desktop integration is shipped on `master`: **File > Boot 3DO
M2 Set...** loads a selected M2 ROM ZIP plus optional CHD/ISO through the host
`M2MediaLoader`/`M2SessionRunner` and runs the core inside the unified `MainWindow`
emulation view (BGRA `M2Video` presenter) with keyboard, mouse light-gun, and
first-controller gamepad input, audio, header Save/Load State across 10 slots,
screenshots, Escape pause/stop, and automatic NVRAM persistence (`tests/FiveDo.Tests/Host/M2HostIntegrationTests.cs`). The CLI adds
`m2 info|verify|run|smoke|slots|nvram|state inspect` with `--state-in`/`--state-out`/
`--frame-out`/`--wav-out`/`--nvram-dir` (`tests/FiveDo.Tests/Cli/CliM2Tests.cs`). The
library scanner now pairs M2 ROM ZIPs with set disc folders (parent ZIP fallback for
clones and known home prototypes), marks them `GamePlatform.M2` with a **3DO M2** badge,
and launches them from the library
(`tests/FiveDo.Tests/Host/GameLibraryScannerTests.cs`). **Emulation > 3DO M2 Input...**
edits, saves, imports/exports, and presets `M2InputConfig` profiles with remappable
keyboard/gamepad bindings, home control-port pad counts and pods (mouse, stereo glasses,
analog stick, steering wheel, light gun, keyboard, splitter), and an optional DIP
override; **Emulation > 3DO M2 Manager...** lists the ten slots with save/load/delete
and shows/resets persisted NVRAM with live default restoration
(`tests/FiveDo.Tests/Host/M2InputTests.cs`). The CLI adds `m2 autosave path|reset`,
`m2 diagnostics [--out report.json]`, `--input-script` M2 action/pointer scripts,
rolling `--autosave-in`/`--autosave-out` states, and `m2 run`/`smoke` state round-trip
script parity (`tests/FiveDo.Tests/Host/M2InputScriptTests.cs`). Diagnostics bundles
include `m2.json` and `m2-state.bin`, and the desktop support bundle captures the
active M2 state, report, and frame (`tests/FiveDo.Tests/Diagnostics/DiagnosticsBundleTests.cs`).
M2 release integration is wired: `docs/M2-Notices.md` carries the MAME BSD-3-Clause
attribution/license text and the MiSTer/Portfolio behavioral-reference boundary and is
copied into every bundle; `FiveDo.Cli selftest` adds six media-free M2 checks
(catalog, machine/container state round-trips, input mapping, input-script parsing,
autosave paths) that the bundle workflows require; local 2027-01-01 win-x64 and
linux-x64 bundle smoke runs passed the M2 selftest checks and frontend smoke. CI run
[`53161696145`](https://github.com/purelogiccode/5DO/actions/runs/53161696145) passed on
`c7bb66fb`, including all five bundle builds (with M2 selftest checks in the
Windows/Linux bundle gates and `docs/M2-Notices.md` validation), Linux packages,
NativeAOT, and platform runtime validation. Full release-tag five-bundle publication
evidence remains open under `M2-D`, and M2 performance work remains open under `M2-B`.
A 2027-01-01 `M2-B` pass optimized code-page validation,
window-local block dispatch links, PO/TLB fast paths, main-RAM stores, bus region
lookups, tight self-loop JIT emission, and scheduler offset updates: synthetic machine
180 frames 2.61 s → 2.10 s (`1.44x` real time), Polystars 950 frames 40.44 s → 33.59 s
(`0.476x`, frame hash `1DBCA925`), Total Vice 950 frames 30.49 s (`0.525x`), and
save/resume state remains byte-identical (1,000+ core/M2/host/CLI tests green).
All arcade titles remain below real time on the dev host, so longer real-time and
idle-loop performance work remains under `M2-B`.

**2026-12-27, v1.28.3 crash-report maintenance release:**
5DO 1.28.3 fixes the Windows desktop DirectInput enumeration-worker shutdown crash
(#71391) and the CLI `--hardware-dump` crash when trace writers were already closed
(#71386). The DirectInput source now stores its background worker only after
`Thread.Start()` succeeds, resets its running flag on any start failure, treats an
unstarted worker as stopped during shutdown, and keeps native state alive if disposal
runs on the worker itself. `RunCommand` detaches every machine trace observer (CLIO,
CD, CEL, FIQ, KPRINT, and RAM watch) before closing trace streams, so
`HardwareInspectorSnapshot.Capture` can read CLIO registers without writing to a disposed
`StreamWriter`. The release also hardens the secure-token process drain timeout/fixture
and updates CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and Roslynator.Analyzers 5.1.1.
Local validation: Debug and Release suites **3,797/3,797** each, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, `jb inspectcode
--severity=WARNING` (0 results), `mkdocs build --strict` and compatibility-site data
check, and desktop `--smoke-test` (`FRONTEND SMOKE OK 1.28.3`). Docs
([`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489)), CodeQL
([`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361)),
Scorecard ([`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358)),
and Platform runtime
([`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377)) passed on
`d6c6a616`, and CI
([`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491)) passed
all jobs including macOS and Linux packages. Release workflow
[`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428) (attempt 2
after a macOS runner queue cancellation) published 19 assets with **17/17**
`SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` verified; the extracted win-x64
bundle reports `5DO 1.28.3`, passes `selftest` (`ok=true`) and
`FRONTEND SMOKE OK 1.28.3`, and contains 0 PDB/XML files. The AUR `PKGBUILD` carries the
published Linux tarball checksums (`2aaec119...` x64, `21b10dc2...` arm64). Details:
[ReleaseNotes-1.28.3.md](ReleaseNotes-1.28.3.md),
[Compatibility.md](Compatibility.md) §10.40, [TestCorpus.md](TestCorpus.md),
[ImplementationPlan.md](ImplementationPlan.md), and
[ReleaseChecklist.md](ReleaseChecklist.md).

**2026-12-22, v1.28.2 Windows ReShade overlay mouse-input fix:**
5DO 1.28.2 fixes ReShade overlay mouse input on the default Windows DXGI flip-model
OpenGL path (#34). The local `opengl32.dll` proxy's WGL drawable is now a visible child
of the Avalonia top-level window, positioned at the game-surface bounds immediately
behind the DXGI flip-model present window, so ReShade locates its render HWND with
`EnumChildWindows` and converts cursor coordinates with `ScreenToClient`; movement,
cursor drawing, and clicks work on the default path as they do with
`FIVEDO_GL_PRESENT=wgl`. The custom window procedure also uses `DefWindowProcW`. Local
validation: Debug and Release suites **3,792/3,792** each, Debug/Release build
0 warnings/0 errors, `dotnet format --verify-no-changes`, `jb inspectcode
--severity=WARNING` (0 results), `mkdocs build --strict` and compatibility-site data
check, Windows `--gl-probe` with the local ReShade 6.9.0 `opengl32.dll` proxy
(`ok=true`, `DXGI flip-model + WGL swap hook`), and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.28.2`). Docs
([`51157729628`](https://github.com/purelogiccode/5DO/actions/runs/51157729628)), CodeQL
([`51157729999`](https://github.com/purelogiccode/5DO/actions/runs/51157729999)), and
Scorecard ([`51157729436`](https://github.com/purelogiccode/5DO/actions/runs/51157729436))
passed on `527f8e42`, and Platform runtime
([`51157729208`](https://github.com/purelogiccode/5DO/actions/runs/51157729208)) passed;
CI run [`51157731256`](https://github.com/purelogiccode/5DO/actions/runs/51157731256) has
all non-macOS jobs passed with the macOS `Build and test` job queued on GitHub-hosted
runner capacity at publication. Release workflow
[`51157736171`](https://github.com/purelogiccode/5DO/actions/runs/51157736171) published
19 assets with **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` verified,
and the extracted win-x64 bundle reports `5DO 1.28.2`, passes `selftest` (`ok=true`) and
`FRONTEND SMOKE OK 1.28.2`, and contains 0 PDB/XML files. The AUR `PKGBUILD` carries the
published Linux tarball checksums (`7d82589b...` x64, `7e3f527b...` arm64). Details:
[ReleaseNotes-1.28.2.md](ReleaseNotes-1.28.2.md),
[Compatibility.md](Compatibility.md) §10.39, [TestCorpus.md](TestCorpus.md),
[ImplementationPlan.md](ImplementationPlan.md), and
[ReleaseChecklist.md](ReleaseChecklist.md).

**2026-12-22, v1.28.1 three-step Escape and crash-report maintenance release:**
5DO 1.28.1 changes Escape to a three-step system shortcut: the first press exits
fullscreen (when active) and pauses the game, the second stops the game and opens the
library, and the third closes 5DO; resuming, a non-Escape stop, opening the quick menu,
or losing focus resets the sequence. It fixes save/load while the core thread is stopping
(#71232) in save-state, save-slots dialog, and IPC paths, and catches CHD/sector read
failures during netplay disc identity/content hashing with a Netplay error dialog
(#71195). The OpenAL fill-thread shutdown warning (#71231) is confirmed routed through
`WithoutBugReport()` since v1.26.0. Local validation: Debug and Release suites
**3,792/3,792** each, Debug/Release build 0 warnings/0 errors,
`dotnet format --verify-no-changes`, `jb inspectcode --severity=WARNING` (0 results),
`mkdocs build --strict` and compatibility-site data check, and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.28.1`). CI
([`51139525478`](https://github.com/purelogiccode/5DO/actions/runs/51139525478)), Docs
([`51139525509`](https://github.com/purelogiccode/5DO/actions/runs/51139525509)), CodeQL
([`51139525349`](https://github.com/purelogiccode/5DO/actions/runs/51139525349)),
Scorecard ([`51139525179`](https://github.com/purelogiccode/5DO/actions/runs/51139525179)),
and Platform runtime ([`51139525213`](https://github.com/purelogiccode/5DO/actions/runs/51139525213))
passed on `740da42b`; release workflow
[`51139531773`](https://github.com/purelogiccode/5DO/actions/runs/51139531773) published
19 assets with **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` verified,
and the extracted win-x64 bundle reports `5DO 1.28.1`, passes `selftest` (`ok=true`) and
`FRONTEND SMOKE OK 1.28.1`, and contains 0 PDB/XML files. Details:
[ReleaseNotes-1.28.1.md](ReleaseNotes-1.28.1.md),
[Compatibility.md](Compatibility.md) §10.38, [TestCorpus.md](TestCorpus.md),
[ImplementationPlan.md](ImplementationPlan.md), and
[ReleaseChecklist.md](ReleaseChecklist.md).

**2026-12-22, v1.28.0 Windows OpenGL presentation, pacing, and maintenance release:**
5DO 1.28.0 gives the Windows OpenGL renderer its own native click-through WGL child
surface and DXGI flip-model presentation (with WGL `SwapBuffers` fallback, local
ReShade-style `opengl32.dll` proxy support, and UI ANGLE isolation), adds the `--library`
launch flag, submits frames before rewind/host capture work on normal and run-ahead
paths, and moves Windows DirectInput hot-plug enumeration off the emulation thread.
The post-v1.27.0 deep review fixed IPC responses above 64 KiB, 32-character orphan cheat
file detection, secure-token process pipe draining/timeouts, macOS Keychain token argv
exposure, native OpenGL resize/hidden/ANGLE-fallback lifecycle, ODE run-ahead/rewind
startup, GPU renderer re-init/resize/Vulkan surface-loss/GPU MP4 lifecycle races, MARIA
packed-scale repeats, prefetched ISO/IMG game patches and patch precedence/validation,
disc preparation cache cleanup, archive CUE probing, OpenAL failed-switch fallback and
ring-reset synchronization, WAV tap overflow handling, diagnostics path scrubbing, and
soak/true-2x tooling and macOS packaging errors. Dependency updates: XenoAtom
ShaderCompiler.Build 2.0.0, CHDSharp 1.7.9, mkdocs-material 9.8.3, and pinned GitHub
Actions updates. Local validation: Debug and Release suites **3,788/3,788** each,
Debug/Release build 0 warnings/0 errors, `dotnet format --verify-no-changes`,
`jb inspectcode --severity=WARNING` (0 results), `mkdocs build --strict` and
compatibility-site data check, Windows `--gl-probe` parity for the DXGI flip-model, WGL
fallback, local `opengl32.dll` proxy, and ANGLE paths, and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.28.0`). CI ([`51083743737`](https://github.com/purelogiccode/5DO/actions/runs/51083743737)), Docs
([`51083743248`](https://github.com/purelogiccode/5DO/actions/runs/51083743248)), CodeQL
([`51083743109`](https://github.com/purelogiccode/5DO/actions/runs/51083743109)), and
Scorecard ([`51083743220`](https://github.com/purelogiccode/5DO/actions/runs/51083743220)),
and Platform runtime ([`51083743512`](https://github.com/purelogiccode/5DO/actions/runs/51083743512))
passed on `a3be3ce5`; release workflow
[`51091341962`](https://github.com/purelogiccode/5DO/actions/runs/51091341962) published
19 assets with 17/17 `SHA256SUMS.txt` and 8/8 `SHA256SUMS-linux.txt` verified and the
extracted win-x64 bundle passing `selftest` and `FRONTEND SMOKE OK 1.28.0`. The AUR
`PKGBUILD` carries the published Linux tarball checksums (`288485f5...` x64,
`a8362ea4...` arm64). Details: [ReleaseNotes-1.28.0.md](ReleaseNotes-1.28.0.md),
[Compatibility.md](Compatibility.md) §10.36/§10.37, [KnownIssues.md](KnownIssues.md),
[ImplementationPlan.md](ImplementationPlan.md), and [ReleaseChecklist.md](ReleaseChecklist.md).

**2026-12-20, v1.27.0 per-game configuration, save states, audio-sync, and architecture-hardening release:**
5DO 1.27.0 moves per-game settings into editable
`<data-directory>/game-configs/<GAMEID>.json` files with loose `game-configs/*.json`
release seeds, seed-revision/hash updates that preserve user edits, and migration from
older `settings.json` per-game maps, input profiles, and disc-patch profiles. Save slots
and autosaves move to `<save directory>/<GAMEID>/` with legacy migration. The release
also expands per-game emulation overrides, widens audio playback sync to -512..512 ms,
adds the Street Fighter II `16,8,16,8` overscan recommendation, and adds `settings game
path`, **Settings > Paths > Game configs**, and **Open config file** in Per-Game
Settings. A post-v1.26.0 deep review hardened per-game config persistence, external
edits, portable seeding, newer-schema backups, legacy override sync, self-contained
export/import, Compatibility configured recommendations, and legacy save-state loading.
A follow-up frame-capture fix widened The Eye of Typhoon's right-edge overscan crop to
9 native pixels and adjusted the bottom crop to 6 (seed revision 3, with narrow legacy
unmarked seed migration); the five Street Fighter II seeds also carry a 250 ms per-game
audio playback sync override (seed revision 2), and seed revision increases merge newly
seeded override fields once into existing user files without replacing user-set values.
The infinite-scroll library persists a third coverless list layout alongside the grid
and thumbnail list (`LibraryViewMode`, schema 19, with legacy `LibraryGridView`
migration). The architecture-hardening pass extracted the desktop controllers, CLI
command classes, and injected logging, and a final deep review fixed presentation
state-load refresh, disc reopen/swap tuning, per-game override precedence, true-2x
reconciliation, settings persistence partial-save/secret ordering/pruning, profile
import validation, exported config normalization, legacy seed precedence, cleared
overrides, newer-schema preservation, autosave validation, game-ID normalization, local
cover cache refresh, settings rollback, legacy BIOS preservation, logger wiring, capture
await-state validation, and library paging reentrancy. The release gate passed: full
Debug and Release suites **3,755/3,755** each,
Debug/Release build 0 warnings/0 errors, `dotnet format --verify-no-changes`, `jb
inspectcode --severity=WARNING` (0 results with Inspect Code 2026.3.2), `mkdocs build
--strict` plus the compatibility-site data check, and desktop `--smoke-test`
(`FRONTEND SMOKE OK 1.27.0`).
All five local RID archives (win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64)
were rebuilt from coverless-view commit `bf78635b` and verified: `PACKAGE.txt`
1.27.0/`bf78635b`, required docs/licenses, no stray PDB/XML files, PE/ELF/Mach-O
architectures, win-arm64 app-local runtime DLLs, macOS MoltenVK/Vulkan loader, and ten
loose `game-configs/*.json` files matching the source hashes in every archive. The
extracted win-x64 bundle CLI reports `5DO 1.27.0`, passes `selftest` 15/15 and
`FRONTEND SMOKE OK 1.27.0`, and passed fresh-data seeding with the SF2 250 ms audio-sync
override, external-edit/unknown-field persistence, seed-revision updates, the Eye of
Typhoon legacy unmarked seed migration to `4,0,9,6`, final-binary CLI validation, and
legacy `settings.json` migration; the source-tree smoke also passed with persisted
`LibraryViewMode=CoverlessList`. Local copies and `SHA256SUMS.txt` are under
`src/FiveDo.Frontend.Avalonia/bin/Release` (the macOS archive is the tar.gz intermediate
pending the native DMG workflow). CI (run `50657689333`), Docs (`50657689175`), CodeQL
(`50657689172`), Scorecard (`50657689121`), and Platform runtime validation
(`50657689161`) passed on `bf78635b`. The v1.27.0 tag is created and the native
release workflow publishes the five bundles, macOS DMG, Windows setup installers, Linux
packages, and checksum manifests from the tagged commit. Details:
[ReleaseNotes-1.27.0.md](ReleaseNotes-1.27.0.md),
[ImplementationPlan.md](ImplementationPlan.md), [TestCorpus.md](TestCorpus.md),
[Compatibility.md](Compatibility.md) §10.35, and [KnownIssues.md](KnownIssues.md).

**2026-12-18, v1.26.0 netplay/debug/GPU-recording/TAS-quality release:** 5DO 1.26.0
ships four-player netplay with read-only spectator slots and encrypted ECDH/AES-GCM
transport (lobby protocol v2, signed UDP control datagrams, challenge-response TCP relay
authentication, and `--netkey` direct-IP pre-shared authentication), the opt-in loopback
ARM60 GDB stub (`run --gdb`, Settings schema 17), Windows Direct3D 11 GPU zero-copy MP4
recording through Media Foundation hardware H.264 encoders with FFmpeg fallback and
statistics (`--record-backend gpu`, schema 18), and the TAS movie editing/verification/
desktop-playback quality pass. The review pass fixed join frame accounting after
reconnect, multi-player chat sequence collisions, malformed spectator traffic, lobby
punch endpoint poisoning, control-channel timeouts (including `--reconnect-timeout 0`),
GPU encoder constructor/worker resource handling, GDB host-operation deadlocks, and
desktop movie verification sampling after the recorded boundary. Suite **3,460/3,460**;
Release build, format, InspectCode, `mkdocs --strict`, and desktop smoke passed. CI run
<https://github.com/purelogiccode/5DO/actions/runs/50235084036>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/50233980686> (docs content unchanged
by the lockfile follow-up), and platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/50235083756> passed. Tag release run
<https://github.com/purelogiccode/5DO/actions/runs/50236894665> published **19 assets**:
the five bundles, both unsigned Windows setup installers, both `.deb`, both `.rpm`, both
AppImages with `.zsync`, both Flatpaks, and both checksum manifests. All **17/17**
`SHA256SUMS.txt` entries and **8/8** `SHA256SUMS-linux.txt` entries verify with 0
mismatches. The published `5do-1.26.0-win-x64.zip` reports `5DO 1.26.0`, passes
`selftest` 15/15, and writes `FRONTEND SMOKE OK 1.26.0`; the published
`5do-1.26.0-linux-x64.tar.gz` reports `5DO 1.26.0`, passes `selftest` 15/15, and writes
`FRONTEND SMOKE OK 1.26.0` under WSL Ubuntu 22.04 + Xvfb. The AUR `PKGBUILD` carries
`pkgver=1.26.0` with the published Linux tarball checksums (`3db3ce3d...` x64,
`2a6f52af...` arm64), and the five published bundles are copied under
`src/FiveDo.Frontend.Avalonia/bin/Release`. Details: [ReleaseNotes-1.26.0.md](ReleaseNotes-1.26.0.md),
[ImplementationPlan.md](ImplementationPlan.md), [TestCorpus.md](TestCorpus.md),
[Compatibility.md](Compatibility.md) §10.34, and [KnownIssues.md](KnownIssues.md).

**2026-12-18, lobby/NAT closure (`NET-02`):** GameLobby protocol v2 is live on the
production VPS (updated in place with `update-lobby-iis.ps1`; emulator policy bounds
raised to 2; v2 room create/delete `201`/`204`; v1 rejected with
`400 unsupported_protocol`). The `lobby.purelogiccode.com` origin certificate is now a
CertifyTheWeb-managed Let's Encrypt certificate renewed automatically over HTTP-01 with
automatic IIS SNI rebinding (`enable-lobby-certificate-renewal.ps1` in GameLobby;
thumbprint `C12B0561169D505CD0D202B30C6DDA74DB11E273`, valid to 2027-03-17; forced
renewal rotated the thumbprint while `/healthz` stayed healthy; `certify diag` reports all
four sites OK). Fresh cross-NAT Windows x64 host / Azure `linuxarm-test` Road Rash
sessions completed 3,000 frames after a 12-second join pause and reconnect on both the
direct path (room `9NJVEE`) and forced-relay path (room `K4T9L5`), both peers
`ok=true`, `reconnects=1`, frame hash `0x83C07082`; a targeted router-level UDP
blackhole also reconnected (room `VQVLK5`, 3,000 frames, same hash). The run exposed and
fixed join frame accounting after reconnect rebase (`NetplayCommand`,
`NetplayReconnectAccountingTests`, netplay filter **95/95**); `FiveDo.LobbyProbe
--emulator xgrid --relay` completed production room `YXH79Y` on `path=Relay`. Details:
[ImplementationPlan.md](ImplementationPlan.md) §4.5, [Lobby.md](Lobby.md),
[Compatibility.md](Compatibility.md) §10.21, [TestCorpus.md](TestCorpus.md) 1.1dr,
[KnownIssues.md](KnownIssues.md).

**2026-12-17, GPU zero-copy hardware-encoder recording (`VID-23`):** MP4 recording now has
an opt-in Windows Direct3D 11 GPU backend (`--record-backend gpu`, Settings > Video >
Recording > MP4 backend, schema 18 `Mp4Backend`). `Direct3D11GpuMp4Encoder` renders the VDL
frame to an offscreen D3D11 output texture and submits DXGI surface samples through a
six-slot bounded ring and worker thread to a Media Foundation hardware H.264 encoder MFT
(NVENC/QSV/AMF selected by the active adapter and requested vendor), with no per-frame CPU
BGRA assembly or raw-video pipe. The existing CPU `FrameAssembler` + FFmpeg recorder stays
the default and falls back automatically (visible `FallbackReason`) for software codecs,
unavailable/mismatched encoders, or non-Windows hosts; FFmpeg remains required for the AAC
mux. Per-frame submit/encode/drop/queue measurements are reported in `VideoRecordingStats`,
desktop logs/status, and CLI text/JSON. Windows x64 acceptance on the RTX 4070 host:
600-frame Lemmings (USA) and Road Rash (USA) GPU runs matched the FFmpeg-path frame
hash/PC (`0x28402075` / `0x00012C08` and `0x76175DC5` / `0x00001BD0`), 0 drops, 600 frames
at native size and 300 frames at 1440x1080/30 fps, submit avg 0.17-0.20 ms, encode avg
0.018-0.022 ms; GPU vs CPU decoded PSNR 62.2 dB average. OpenGL/Vulkan interop, Linux
VAAPI, and macOS VideoToolbox follow-ups are tracked. Suite **3,436/3,436**. Details:
[ImplementationPlan.md](ImplementationPlan.md), [TestCorpus.md](TestCorpus.md),
[Video.md](Video.md) §8, [Performance.md](Performance.md) §8.13,
[CliReference.md](CliReference.md), [Configuration.md](Configuration.md),
[UserGuide.md](UserGuide.md), [KnownIssues.md](KnownIssues.md).

**2026-12-17, Four-player netplay/spectator and encrypted transport (`UX-66`, `UX-69`):**
5DO's lockstep and lobby contract now support 2-4 players plus up to two read-only
spectators while keeping two players as the default/fast path. The host relays inputs
and hashes in a star; the new lobby protocol v2 adds player slots 0-3, spectator slots
128-129, host-star rendezvous, signed/replay-protected UDP control datagrams, and
challenge-response HMAC authentication on the TCP relay (bearer tokens never cross the
relay/UDP control path). 5DO's direct and lobby control/state/input/hash/chat traffic is
encrypted with ephemeral P-256 ECDH + HKDF + AES-256-GCM; lobby sessions authenticate
the handshake with the TLS-issued 256-bit room secret, while direct sessions support
`--netkey` or explicit `--plaintext-lan`. Lobby HTTP/WebSocket clients require HTTPS/WSS
and refuse insecure redirects unless `--allow-insecure-lobby` is explicitly passed; the
GameLobby server adds `Lobby:RequireHttps` (`426`). New tests cover four-player/spectator
determinism, per-player PBUS slot assignment and delays, multi-player state re-sync,
encrypted direct UDP sessions, tamper/replay/wrong-key/plaintext refusal, TLS policy,
signed UDP, relay challenge/replay refusal, and 4-player/spectator rendezvous. Local
GameLobby v2 validation completed a 4-player + spectator Wolfenstein 3D session on both
direct and forced-relay paths with matching hashes (120-frame relay:
`0x76175DC5` / audio `0xBC2453C5`; 90-frame direct: `0x110E7DC5` / audio `0x62608645`).
Release gates: 5DO suite **3,430/3,430**, GameLobby suite **29/29**, builds and format
clean. Details are recorded in [ImplementationPlan.md](ImplementationPlan.md),
[Lobby.md](Lobby.md), [TestCorpus.md](TestCorpus.md), and [KnownIssues.md](KnownIssues.md).
Production VPS was not redeployed and no tag was created.

**2026-12-17, ARM60 GDB remote stub (`UX-68`):** 5DO now hosts an opt-in loopback GDB
Remote Serial Protocol server for homebrew development. `run --gdb <port>` waits for the
first `gdb-multiarch` connection before running frames (and defaults to real-time pacing
and an unbounded frame count when `--frames` is omitted); **Settings > Automation** adds
`GdbStubEnabled` and `GdbStubPort` (schema 17, default off/1234). The stub exposes the
ARM60 `r0`-`r15` and `cpsr` registers, CPU-visible memory read/write, execution
breakpoints, single-step/continue, Ctrl-C interrupt, detach, and stop replies (`S05`/
`S02`), with a standard `org.gnu.gdb.arm.core` target description for the big-endian
ARM60. While installed, `CoreRunner` and the CLI pass the per-instruction hook to
`RunFrame` so the interpreter path is used and JIT blocks cannot skip breakpoints; changes
also clear compiled JIT blocks and disable run-ahead. `ArmGdbStubTests` (8) covers packet
framing/escaping, feature XML, big-endian registers and memory, breakpoints, step/continue
on interpreter- and JIT-configured machines, Ctrl-C, detach, and `CoreRunner` stop
unblocking; `AppSettingsStoreTests` covers the schema-17 settings roundtrip/fallback.
Real-client acceptance also passed under WSL2 Ubuntu 22.04 with GNU `gdb-multiarch` 12.1
against Jingles Defense homebrew (`jdef.iso`, disc hash
`9ebf124fb4c17ee161e43b33d9d96c79`) and `panafz1.bin`: attach (`set architecture arm`,
`set endian big`, `target remote 127.0.0.1:1234`), `info registers`, disassembly/memory
reads, `$r0`/RAM writes, `stepi`, breakpoint + `continue`, second `stepi`, `detach`, and
the resumed 300-frame CLI run all passed (`pc=0x0000072C`, frame hash `0xACE174D4`, exit
0). Suite **3,410/3,410**, build and format pass. See
[`GdbStub.md`](GdbStub.md), [`TestCorpus.md`](TestCorpus.md),
[`CliReference.md`](CliReference.md), [`Configuration.md`](Configuration.md), and
[`ImplementationPlan.md`](ImplementationPlan.md).

**2026-12-16, v1.25.1 deep-review bug-fix, per-game overscan, right-click settings, and
Windows setup-installer release:** v1.25.1 fixes high-confidence data-safety, emulation,
audio, frontend lifecycle, input, networking, IPC, RetroAchievements, CLI, and packaging
defects found in a full codebase review. Installer/updater fixes back up and restore
pre-existing file associations, remove only 5DO-created `Applications\FiveDo.exe` values,
and mark installed copies with `.5do-install` so the in-app updater falls back to the
setup installer. Orphan cleanup now deletes only clearly 5DO-owned files; corrupt
settings preserve secure tokens; VDLP/CEL/JIT high-resolution and state-loading defects,
CD-DA save/load, audio queue handling, netplay UDP source validation, IPC timeout
faulting, RA JSON/queue persistence, and frontend netplay/audio/settings races are fixed.
The Eye of Typhoon recommendation crops 4 native pixels from the left, right, and bottom
edges; per-game settings gained an overscan crop override (L/T/R/B, CLI
`--overscan left,top,right,bottom`, precedence per-game override > stored profile >
curated recommendation > global, explicit `0,0,0,0` opt-out); library cards and
Continue-shelf buttons have right-click **Per-Game Settings...**/**Game Details...**
menus. Unsigned Windows x64/arm64 Inno Setup setup installers are built by
`build-bundle.yml` and published with v1.25.1 in `SHA256SUMS.txt` and the release assets;
the Windows x64 smoke test seeds pre-existing `.iso`/`.m3u`/`.chd` associations, installs,
runs CLI/frontend smoke, uninstalls, and verifies restoration. Local Inno Setup 6.7.1
rebuilds validate both setup architectures; the x64 post-hardening installer passes a
silent install, CLI/frontend smoke, seeded association restoration, and clean uninstall.
Validation: full Debug and Release suites **3,396/3,396**,
Debug/Release build 0 warnings/0 errors, `dotnet format --verify-no-changes` clean,
`jb inspectcode --severity=WARNING` 0 results, `mkdocs build --strict` success, and
compatibility-site data check pass. CI run
<https://github.com/purelogiccode/5DO/actions/runs/49740508797>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/49740508621>, and platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/49740508599> passed. Tag release run
<https://github.com/purelogiccode/5DO/actions/runs/49742989653> published **19 assets**:
the five bundles, both setup executables, both `.deb`/`.rpm`, both AppImages with
`.zsync`, both Flatpaks, and both checksum manifests. All **17/17** `SHA256SUMS.txt` and
**8/8** `SHA256SUMS-linux.txt` entries verify with 0 mismatches. The published win-x64
bundle (`b7ed1921...`) reports `5DO 1.25.1`, passes `selftest` 15/15, writes
`FRONTEND SMOKE OK 1.25.1`, and contains no PDB/XML; the published win-arm64 bundle
(`4968d08b...`) has ARM64 PE apphosts/native DLLs; the published linux-x64 tarball
(`ab7ed1d3...`) reports `5DO 1.25.1`, passes `selftest` 15/15, and writes
`FRONTEND SMOKE OK 1.25.1` under WSL Ubuntu 22.04 + Xvfb; the pre-tag platform-runtime
run passed native smoke on Windows arm64, Linux arm64, and macOS arm64. Setup executables published as
x64 `bf6ec30f...` and arm64 `3ef95fa7...`; the x64 setup passed the workflow silent
install/smoke/association/uninstall gate and a local install/uninstall check confirmed
`.5do-install` marker lifecycle. The AUR `PKGBUILD` carries `pkgver=1.25.1` and the
published Linux tarball checksums.

**2026-12-15, v1.25.0 release:** the per-device controller mapping, live audio recovery,
and compatibility/performance release. Gamepads have stable backend-scoped identities and
per-device mapping profiles with player assignment, hot-plug preservation, global
fallback, and the Detect and map wizard (schema 16). Live OpenAL output recovers from
default endpoint changes, Bluetooth reconnects, and device loss in place with fallback
and OSD/log notices. Curated AutoBahn Tokio and Eye of Typhoon timing/overscan
recommendations apply with automatic fixes, the arbitrary-CEL fast path improves
CEL-heavy scenes without changing hashes, Direct3D 11 shaders compile on older Windows
D3DCompiler builds, and repeated screenshots use unique names. Suite **3,372/3,372**,
build, format, InspectCode, strict docs, and the desktop smoke pass. CI run
<https://github.com/purelogiccode/5DO/actions/runs/49706942622> and docs run
<https://github.com/purelogiccode/5DO/actions/runs/49706942574> passed. Release run
<https://github.com/purelogiccode/5DO/actions/runs/49711504018> published **17 assets**.
Both checksum manifests verify with 0 mismatches (**13/13** entries in
`SHA256SUMS.txt` and **8/8** in `SHA256SUMS-linux.txt`). The published win-x64 and
linux-x64 bundles report 1.25.0, pass `selftest` 15/15, and write
`FRONTEND SMOKE OK 1.25.0` (Linux x64 under WSL Ubuntu 24.04 + Xvfb). The AUR
`PKGBUILD` carries `pkgver=1.25.0` and the published Linux tarball checksums. See
[`Compatibility.md`](Compatibility.md#1031-v1250-per-device-input-and-audio-recovery-release-2026-12-15).

**2026-12-15, live audio endpoint hot-plug recovery (`AUD-03`):** live OpenAL output now
detects endpoint loss (`ALC_EXT_disconnect`), Windows default playback changes (Core
Audio default endpoint query) and fill-loop/queue failures, then reopens the device in
place without resetting the machine, DSP state, save states, recordings, or frame/audio
hashes. A missing endpoint waits and starts when it appears; an explicit
`--audio-device`/Settings selection falls back to the default device with a notice and
returns when available; the desktop shows OSD notices and the CLI logs them. New
`OpenAlAudioOutputRecoveryTests` (11) cover default switching, disconnect/reconnect,
missing-device wait, explicit fallback/return, strict creation, exception/queue-error
recovery, persistent unqueue/source-state failure recovery, default-name mismatch
tracking, and zero session/source/buffer leaks. Windows x64 hardware validation moved
live audio between the JBL DUET NC Bluetooth headphones and NVIDIA HDMI with 0
drops/underruns, recovered an audio-service disconnect in ~0.54 s, and matched null-audio
frame/PC/audio hashes (`0x4368642D`, `0x000B9E24`, `0xE8041A58`) across a mid-run switch
and restart. Suite **3,372/3,372**, build, format, and strict docs pass. See
[`Audio.md`](Audio.md) and [`KnownIssues.md`](KnownIssues.md).

**2026-12-15, per-device controller mapping (`UX-71`):** gamepads now have stable
backend-scoped identities (`xinput:slotN`, `dinput:<guid>`, evdev
bus/vendor/product/version plus `uniq`/`phys`/name, IOKit vendor/product/location plus
optional serial) and `InputProfile.DeviceProfiles` stores an optional player assignment
and gamepad override per device. Devices without a profile fall back to the global
player bindings; a profile keeps its assigned player and mapping across hot-plug order
changes, and two devices can use different mappings in the same session. The Input
Bindings Gamepad tab adds a Device selector, Assigned player, **Detect and map...**
guided capture with Skip/cancel, and Remove profile; device profiles round-trip through
named, exported, and per-game input profiles. Settings schema **16** preserves older
files with an empty map and intact bindings. Tests: `GamepadDeviceProfileTests` (9),
`GamepadDeviceIdentityTests` (5), `GamepadDeviceRoutingTests` (2), and
`AppSettingsStoreTests` migration/roundtrip. Suite **3,358/3,358**, build, format,
desktop smoke, and strict docs pass. See [`Compatibility.md`](Compatibility.md#1030-per-device-controller-mapping-2026-12-15-ux-71)
and [`Configuration.md`](Configuration.md) §3.

**2026-12-15, ODE virtual-disc homebrew acceptance (`SYS-31` complete):** the real 3DO
ODE Menu (`v2026-11-07`) browsed and launched a disc from a `--ode-root` virtual root.
With `boot.iso` and `Homebrew/` (`biofury.iso`, `Controller Test.iso`, `jdef.iso`) in
the root, the menu listed the folder, entered `/Homebrew/`, wrote its `_odemenu`
index/settings through guest file commands, and launched `Controller Test.iso` via
`0xC3`/`0xC4`/`0xC5` at frame 2290; 5DO opened the image and cold-reset at frame 2291.
After 709 frames the launched title matched the standalone Controller Test run (hash
`0x136A580F`, PC `0x000284EC`, gameId `b213fdb26f579f453d02235afd447817`, title PNG
SHA-256 `35CF526445B4E755C64DFC0FE289992D98755D4017FBE7B77B6BC2C7D2BAFECB`). The real
driver exposed two defects, both fixed: status-only ODE responses now signal
`PollStatus` until drained, and the CLI launch path clears DRAM before the cold reset
(the desktop path already did). `CdromOdeTests` adds
`StatusOnlyResponses_RaisePollStatusUntilTheStatusDrains`. Suite **3,341/3,341**, build,
format, and strict docs pass. See
[`Compatibility.md`](Compatibility.md#1029-ode-virtual-disc-homebrew-acceptance-2026-12-15-sys-31)
and [`TestCorpus.md`](TestCorpus.md) 1.1dh.

**2026-12-15, 5DO bug-report cleanup:** the three unresolved 5DO reports are fixed.
`Scale.frag` now uses explicit-LOD `SampleLevel(..., 0.0)` sampling so Direct3D 11
shaders compile on older Windows D3DCompiler builds instead of failing with X4014 and
falling back to OpenGL, and handled Direct3D 11 fallback warnings are logged without
filing bug reports. Optical disc read errors returned to the guest are likewise logged
with `WithoutBugReport`. Suite **3,340/3,340**, build, format, and strict docs pass.

**2026-12-13, v1.24.0 release:** the automatic-update, hardware-inspector, visual-patch-
creator, and per-game-settings release. Verified unsigned updates download the platform
bundle over HTTPS, check `SHA256SUMS.txt`, stage, restart, and roll back; the read-only
hardware inspector covers ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and the memory map with
JSON/PNG snapshots and diagnostics attachment. The patch creator adds disc and RAM entries,
per-game settings schema 15 stores safe presentation/audio overrides, the menus are
reorganized, and macOS Vulkan/App Nap plus save-slot/startup errors are hardened. Suite
**3,325/3,325**, build, format, InspectCode, strict docs, and the desktop smoke pass.
Release run <https://github.com/purelogiccode/5DO/actions/runs/49188012882> published
17 assets. Both checksum manifests verify with 0 mismatches (**13/13** entries in
`SHA256SUMS.txt` and **8/8** in `SHA256SUMS-linux.txt`). The published win-x64 and
linux-x64 bundles report 1.24.0, pass `selftest` 15/15, and write
`FRONTEND SMOKE OK 1.24.0`; local 1.23.9 builds updated to the published 1.24.0 assets on
both Windows x64 and Linux x64 with portable settings, saves, and game files preserved.
See [`Compatibility.md`](Compatibility.md#1028-v1240-automatic-update-inspector-and-patch-creator-release-2026-12-13)
and [`Updates.md`](Updates.md#validation).

**2026-12-13, 5DO bug-report cleanup:** the twelve unresolved 5DO reports are fixed or
verified. **File > Save Slots...** no longer throws during XAML initialization when the
filter/sort defaults raise `SelectionChanged` before the manager is assigned. A stale
native `libSkiaSharp` from an older extraction and a missing X11 display now produce an
actionable startup message and are not filed as fatal crash reports. Suite
**3,316/3,316**, build, format, strict docs, and the desktop smoke pass.

**2026-12-13, hardware inspector (`UX-67`):** **Tools > Hardware Inspector...** adds a
live read-only view of ARM60 registers/CPSR/mode, CLIO timers/FIQ/registers, MADAM
CEL/DMA/PLUT/PBUS, SPORT, DSP, CD-ROM, and the memory map. Pause/resume and frame-step
do not write machine state; Save Snapshot writes JSON plus a frame PNG, diagnostics
bundles attach `hardware.json`, and CLI `run --hardware-dump` / `diagnostics bundle
--hardware` expose the same snapshot. Suite **3,313/3,313**, build, format, strict docs,
and the desktop smoke pass.

**2026-12-13, automatic-update hardening and acceptance:** `5do update install --yes` now
holds the data-directory instance lock and refuses while the desktop is running or
`FIVEDO_ALLOW_MULTIPLE=1` is set, so the helper cannot copy over a live installation. Real
1.22.9-to-published-1.23.0 acceptance passed on Windows x64 and Linux x64 with portable
settings, saves, and game files preserved; a forced new-process failure rolled back to
1.22.9 on both platforms. Suite **3,305/3,305**, build, format, InspectCode, strict docs,
and the desktop smoke pass. See [`Updates.md`](Updates.md#validation).

**2026-12-13, automatic updates (`REL-15`):** the unsigned update path now downloads the
matching platform bundle over HTTPS, verifies it against the release `SHA256SUMS.txt`,
stages it, closes 5DO, updates the build files with a detached helper, restarts, and rolls back if
the new process exits with an error. It covers Windows portable ZIP, Linux
AppImage/tarball, and macOS DMG; read-only folders and package-manager installs fall back
to the release page. CLI `update download` and `update install --yes` expose the same
flow. Signed manifests and silent/background apply remain behind `UX-16`. Suite
**3,303/3,303**, build, format, InspectCode, strict docs, and the desktop smoke pass.

**2026-12-13, 5DO bug-report cleanup:** the unresolved 5DO reports are fixed or verified.
The macOS native Vulkan presenter now accepts `VK_SUBOPTIMAL_KHR` instead of failing to
the offscreen fallback; the shell holds an `NSProcessInfo` activity assertion so App Nap
cannot starve the core thread during reset, stop, or shutdown; stop timeouts caused by a
blocked disc/audio call are handled without filing a bug report; and the CLI reports a
missing requested FFmpeg encoder as a normal error (already handled in 1.23.0). Suite
**3,271/3,271**, build, format, InspectCode, strict docs, and the desktop smoke pass.

**2026-12-12, visual patch creator and per-game settings:** `UX-59` adds a visual patch
editor to the Game Patches window: create disc-file or RAM-code entries, edit metadata,
order, kind, validate against the clean image, and import/export patch documents. RAM
entries are validated with the `--poke` parser, written once after the BIOS/disc load,
and included in the patch-set hash. `UX-57` adds **Disc > Per-Game Settings...** and
`settings game show|set|clear` for renderer, output resolution, filter, aspect, vsync,
audio device, volume, and input devices. Settings schema 15 stores the safe override map;
clearing an override restores the global value. Suite **3,258/3,258**, build, format,
InspectCode, strict docs, and the desktop smoke pass.

**2026-12-12, desktop menu organization:** the menu bar is now **File**, **Disc**,
**Emulation**, **Netplay**, **Tools**, **View**, **Settings**, and **Help**. File keeps
boot/BIOS/folder/exit actions; disc inspection, patching, metadata, and game-data management
moved to Disc; cheat, memory, screenshot, recording, and movie tools moved to Tools;
BIOS/NVRAM management moved under **Settings > System**; and high-resolution/fullscreen
display options moved to View. The **General** item opens the main settings window. No
handlers or shortcuts changed. `Disc`, `Tools`, and `System` are translated in all nine
catalogs. Suite **3,247/3,247**, build, localization coverage, and the desktop smoke pass.

**2026-12-12, v1.23.0 release:** runtime game patches, configurable MP4/GIF recording,
private per-game notes, the local IPC control socket (including patch list/toggle), and
CEL profiling with the GPU CEL deferral. The release also includes the post-1.22.0
library, input, netplay, and presentation work. Debug and Release suites
**3,247/3,247**, build, format, InspectCode, strict docs, and the desktop smoke are clean.
The 600-frame Wolfenstein 3D reference remains hash `0x110E7DC5` at PC `0x00059960`.
Local win-x64, linux-x64, and linux-arm64 bundles pass `--version`, `selftest`, and the
available frontend smoke; the win-x64 bundle reproduces the 600-frame hash and its IPC
patch toggle. Release run <https://github.com/purelogiccode/5DO/actions/runs/49046736995>
published 17 assets. The five `SHA256SUMS.txt` bundle entries and all eight
`SHA256SUMS-linux.txt` entries verify with 0 mismatches; the published win-x64 bundle
repeats 1.23.0, `selftest` 15/15, `FRONTEND SMOKE OK 1.23.0`, and hash `0x110E7DC5` at PC
`0x00059960`. The win-arm64 PE apphosts and libraries are ARM64. AUR checksums were filled
from the published Linux tarballs.

**2026-12-12, GPU CEL feasibility (`VID-21`):** deferred. Added opt-in
`Madam.ProfileCel`/`CelProfileStats` counters and `5do run --cel-profile`. Four 3D
captures measured a **0.25-34%** CPU CEL share (Road Rash gameplay 34%, Jurassic Park
9.16%, Off-world Interceptor 6.16%, BladeForce menu 0.25%). The probe documented the
command-stream capture, fixed-point fill-rule, guest-VRAM readback, SPORT, and
three-backend parity blockers; the full path is a 3-9 engineer-month renderer project,
not a bounded optimization. The CPU
rasterizer remains the accuracy oracle. See [`GpuCelFeasibility.md`](GpuCelFeasibility.md).

**2026-12-12, local IPC control socket (`UX-65`):** the desktop can now host an opt-in
local control socket for Stream Deck, OBS, and scripts. `IpcControlServer` speaks
newline-delimited JSON over a Windows named pipe or a Unix domain socket scoped to the data
directory, requires the 256-bit token in `ipc/control.token`, compares it in constant time,
caps request/response frames, and returns typed errors. The desktop implements
`IIpcSessionControl` for status, game, frame, fps, paused, start/stop/pause/resume,
save/load slot, screenshot, cheat list/toggle, and patch list/toggle; **Settings >
Automation** enables the socket and rotates the token. `5do ipc` adds the client, `info`,
`token`, and `call`. Patch toggles persist to the UX-51 documents and apply on the next
disc boot. There is no TCP listener, so remote access is impossible by construction.
Evidence: `IpcControlSocketTests` (16), `CliIpcTests` (9),
`IpcPatchControllerTests`, `AppSettingsStoreTests`, [IpcControl.md](IpcControl.md),
[CliReference.md](CliReference.md).

**2026-12-12, runtime game patches (`UX-51`):** **File > Game Patches...** now imports
IPS, BPS, and xdelta3 files into `patches/<gameId>.json` (plus `global.json`) and applies
them in memory at boot through a sparse overlay, leaving the clean ISO/IMG untouched.
Entries support groups, authors, notes, ordering, SHA-256 verification, and source/target
chain checks; the library and Game Details show a **Patched** state. CLI `patch
list|enable|disable|remove|import|inspect|scan|verify` and repeatable `run --patch`
expose the same documents. Save-state format v4 and movie headers record the stable
patch-set hash, which is also part of the netplay content fingerprint; a mismatch warns
on state load, fails movie verification, and rejects netplay. RetroAchievements hardcore
is suspended for patched sessions. A real 600-frame boot of a patched ISO left the source
SHA-256 unchanged and produced identical patched frame/PC/patch-set results across runs.
Tests: `GamePatchTests`, `CliGamePatchTests`, `LibraryPatchesTests`, the save-state,
movie, netplay, and localization suites. Suite **3,190/3,190**, build, format, and
InspectCode clean. Runtime patches currently require single-track ISO/IMG; BIN/CUE, CHD,
CDI, NRG, MDS, and CCD sources boot unpatched with a warning.

**2026-12-12, recording settings (`UX-54`):** Settings > Video > Recording now controls
the MP4 quality preset, encoder (Auto, libx264, NVENC, Quick Sync, AMF, VideoToolbox, or
MPEG-4), average bitrate, output size (native, 640x480, 960x720, or 1440x1080), and
capture frame rate (source or 10-60 fps), plus the GIF frame rate. The recorder reads
FFmpeg's `-encoders` list at start and fails with `RecordingCodecUnavailableException`
when an explicit codec is missing; Auto keeps the libx264 -> hardware H.264 -> mpeg4
preference. A fixed bitrate emits `-b:v` (with `-maxrate`/`-bufsize` for libx264) instead
of the CRF preset, lower MP4 rates decimate captured frames without slowing emulation or
audio, and fixed sizes are nearest-neighbor scaled. Values persist in settings schema 14
with normalization for invalid codecs, resolutions, bitrates, and rates. CLI `run` adds
`--record-codec`, `--record-bitrate`, `--record-resolution`, `--record-mp4-fps`, and
`--record-gif-fps`; text and JSON report the effective encoder, frame rate, bitrate, and
size. Tests cover persistence/fallbacks, capture/output resolution and decimation, encoder
selection and argument construction, and CLI validation. Suite **3,184/3,184**, build,
`dotnet format`, and desktop smoke clean.

**2026-12-12, private per-game notes (`UX-55`):** the library now stores a trimmed
private `Notes` value per game in `library-state.json` (version 3). Versions 1 and 2 load
in place and keep their records. **Game Details > Notes** and **Game Metadata > Notes**
edit the note; library search matches note text; the library tooltip includes it; and
notes stay separate from the offline metadata overlay and provider data. CLI
`library note` shows, sets (`--set`), clears (`--clear`), lists, and searches
(`--query`) notes with `--state` for portable profiles and `--json` for automation.
Tests cover the store roundtrip and clearing, version 2 migration and whitespace
normalization, search and tooltip exposure, metadata separation, the 4,000-character
limit, and the CLI set/show/list/query/clear paths. The smoke pass now also constructs
the Game Metadata window; `LibraryMetadataCatalog.Find` skips an empty path so that
preview does not log a handled `ArgumentException`. Suite **3,177/3,177**; Debug and
Release builds, format, InspectCode, and the frontend smoke are clean.

**2026-12-12, per-game data cleanup (`UX-62`):** Game Details and
**File > Manage Game Data...** now show the disk usage of a game's save states,
screenshots, recordings, cheats, patch files/profile, cover, and metadata. Deletion is
scoped to the game and confirmed twice; patch files, patched images, and covers outside
the managed save/screenshot/cheat/cover folders are refused. The same window scans for
orphans as a dry run and only deletes after a second confirmation. CLI `library data
--game` and `library clean --dry-run/--confirm` expose the inventory and cleanup. Path,
refusal, and path-keyed library-state migration cases are covered by
`GameDataUsageTests` and `CliLibraryDataTests`.

**2026-12-12, post-tag audit and fixes:** reviewed all 47 commits after the v1.22.0 tag.
Fixed the confirmed regressions:

- **Netplay completion:** a peer that applied the remote's final frame now sends its own
  normal bye, releasing the held final input instead of finishing at frame N-1; the
  completion-notice-first test passes 20/20 repeated runs.
- **Netplay stop:** user-initiated Stop Session now sends a clean peer stop, and the
  remote maps it to `Completed` instead of routing it through the reconnect flow.
- **Netplay content:** the handshake now includes a full data-sector SHA-256
  (`DiscContentHash`), so patched images that share the 4DO game ID are rejected.
- **True 2x:** PAL2 320-wide fields use the active line modulo for the CEL clip instead
  of the 384-pixel region width.
- **Memory viewer:** 16/32-bit reads and freezes cannot cross the end of a region into
  VRAM; `AddCheat` refuses the invalid range.
- **CPU frame assembly:** mixed-width fields use each line's `Width` and fill the tail
  with background pixel zero, matching the GPU uploader.
- **Input:** focus loss releases keys without clearing toggle turbo or a running macro.
- **Save paths:** changing the save-state directory recreates the slot and autosave
  managers; the Continue shelf refreshes after an autosave write.
- **Theme labels:** the theme names are rebuilt from the active locale when Settings
  opens, instead of being frozen at type initialization.

Also corrected the `LibraryState.SetCompletion` XML note, added a null-completion load
test, and refreshed `README.md`, `docs/WhatsNew.md`, `CHANGELOG.md`, and the landing page.
Suite **3,171/3,171**, build, format, InspectCode, docs, and desktop smoke clean.

**2026-12-12, library compatibility badges, filters, and sort (`UX-58`):** the game
library now shows the embedded compatibility grade without opening **File >
Compatibility...**. A new `CompatibilityGrade` (`Unknown`, `Playable`, `Unplayable`)
projects the catalog grade: `Playable`/`Good` are playable, `Unplayable`/`Not Loadable`
are unplayable, and `No data`, `Untested`, or an absent catalog entry stays ungraded.
Grid cards show a **Playable** or **Unplayable** badge over the cover, list mode adds a
grade column, the filter selector adds **Playable**, **Unplayable**, and **No grade**, and
the **Compatibility** sort orders playable, ungraded, then unplayable with a title
tie-break. Search text matches the badge and raw grade, the view model notifies the new
bindings on entry updates, and the three new labels are translated in all nine catalogs.
`5do library list --compat` prints the same category, raw grade, and
`playable`/`unplayable`/`ungraded` counts. The projection is display-only: the embedded
catalog, the 4DO known/unknown badge, and the `GameCompatibility` fix mapping are
unchanged. Tests: `LibraryCompatibilityTests`, `LibraryItemTests`, `CliLibraryListTests`,
and the localization coverage guard. A manual run over three synthetic ISO images reported
`Playable`/`Good` for `Battle Chess (Europe)` and `Crash 'n Burn (USA)` and `Unknown` for
an unmatched image. Suite **3,153/3,153**, build, format, and InspectCode clean.

**2026-12-12, branch integration:** merged `feature/ux-61-library-completion` and
`feature/vid-20-true-2x-completeness` into `master` after `SYS-31`, `UX-63`, and the
theme-switch fix. The only conflicts were the shared changelog and plan/status/test
records; both feature histories are preserved. `UX-61` added completion tracking and the
Continue shelf; `VID-20` moved the true-2x path to production completeness with the
377/378 Linux x64 corpus and 50/50 panel evidence. Suite **3,132/3,132**, build, format,
InspectCode, docs, and desktop smoke clean.

**2026-12-11, completion tracking and Continue shelf (`UX-61`):** the library now stores
a per-game `CompletionStatus` (`Unset`, `Playing`, `Completed`, `Abandoned`) and
`CompletedAtUtc` in `library-state.json` (version 2). Version 1 files upgrade in place and
keep favorites, play time, launch history, and collections; an unknown or inconsistent
status loads as `Unset` instead of discarding the record. The library shows a completion
badge, offers Playing/Completed/Abandoned filters, and adds a Completion sort that groups
playing first and newest completions next. Game Details edits the status inline and shows
the completion date. The **Continue** shelf above the library lists the five most recently
played games with a save state and boots a game plus its newest manual slot or the rolling
autosave in one action (an explicit manual slot wins a tie). `5do library completion` lists
or sets the same state, with `--status`, `--game`/`--set`, `--state`, and `--json`. Tests
cover the store roundtrip and migration, unknown-status fallback, filters and sort,
save-slot precedence (manual vs autosave, other-game autosave ignored, ordering and cap),
Game Details exposure, and the CLI. Suite **3,104/3,104**, format and build clean.

**2026-12-11, theme switch fix:** the desktop theme selection was stuck on the
high-contrast palette. Avalonia materializes the three `ResourceInclude` entries from
`App.axaml` as loaded `ResourceDictionary` objects, but `ThemeManager` searched the merged
list for `ResourceInclude` providers, found none, and returned before removing the other
palettes; high contrast was last in the list and won every lookup. Each palette now
carries a unique marker key (`ThemeMarkerDark`, `ThemeMarkerLight`,
`ThemeMarkerHighContrast`), `ResolvePalettes` identifies the loaded dictionaries by those
keys, and `Apply` removes/inserts the selected palette as intended. `Apply` also sets
`Application.RequestedThemeVariant` to `Light` for the light palette so Fluent combo
boxes, scroll bars, menus, and tooltips match; dark and high contrast keep the dark
templates. UI automation switched Dark -> Light -> High contrast -> Dark -> Light and
sampled the toolbar as `32,34,38` -> `228,232,237` -> `0,0,0` -> `32,34,38` ->
`228,232,237`; the two light captures are byte-identical. Tests:
`ThemeManagerTests` marker resolution and variant mapping. Suite **3,107/3,107**, build,
format, and InspectCode clean.

**2026-12-11, turbo/autofire and macros (`UX-63`):** **Configuration > Input Bindings...
> Turbo & Macros** now edits per-player, per-button autofire and recorded button macros.
Turbo runs at 2-30 Hz with a 50% duty cycle in Hold or Toggle mode; a turbo-bound button
does not also send its normal held state. Macros import the frame-stamped `.txt` scripts
written by **Emulation > Record Input** for the selected player, rebase them to frame
zero, add a final release when needed, and replay them on the trigger's rising edge at
emulated frame boundaries. The trigger is suppressed during playback unless a step uses
it, other buttons pass through, and the last state holds to the duration. Both features
live in the input profile, so named/per-game profiles and JSON import/export keep them
with the key and gamepad bindings. Exported macros use the same script format. Runtime
pulses and macro starts use the machine frame counter, so recorded input, TAS movies, and
netplay peers capture the effective state; rewinding or loading a state clears the host
pulse/toggle/macro state. RetroAchievements hardcore suppresses assists with a warning,
and run-ahead is disabled while assist bindings exist. Tests: `InputAssistEngineTests`
(15) plus the full suite; suite **3,102/3,102**, format and build clean. A desktop
automation run opened Input Bindings, added an A/10 Hz/Hold turbo binding, chose OK, and
confirmed the entry in `settings.json`.

**2026-12-11, ODE desktop root and launch path (`SYS-31`):** **Settings > Paths > ODE
virtual disc root** now exposes the ODE virtual disc API to the desktop shell, so
ODE-aware homebrew can browse and launch `.iso`/`.cue` images with the same command set
the CLI already supports. The path is persisted as `OdeRoot` (settings schema 13), the
settings dialog rejects a missing folder, and the root applies immediately to a running
machine. `CoreRunner` raises `OdeDiscLaunchRequested` after the frame that drains a
`0xC5` launch; the desktop pauses, opens the selected image through the normal disc-open
path (cold reset, NVRAM, achievements, library, and recent-list updates), and resumes.
Netplay refuses the swap. Save states and rewind remain blocked after a guest ODE
command, as Opera does, until **Emulation > Reset ODE session** starts a fresh session
or a state is loaded. Remaining: a real ODE-aware homebrew acceptance run. Tests:
`CoreRunnerTests` and `AppSettingsStoreTests` additions; suite **3,087/3,087**, format
and build clean. The `3,044` figures in the merged 1.22.0 notes below were pre-merge
counts; the verified current baseline is **3,084** before this change.

**2026-12-11, pitch-preserving live audio (`UX-64`):** fast-forward and 0.5x slow motion
can now keep audio intelligible instead of muting it. A streaming WSOLA stage on the live
OpenAL branch supports 0.5x, 2x, and 4x, with a configurable mute threshold (default 4x;
0.25x slow motion and higher speeds stay muted). The stage is allocation-free after
construction and is isolated behind a `LiveCaptureAudioSink` that suppresses WAV/MP4
capture while stretching, so recordings, the audio hash, emulated PCM, frame hashes, and
save states keep their original samples. Settings > Audio exposes the enable flag and
threshold. Tests cover duration at 0.5x/2x/4x, pitch energy via Goertzel, stereo
separation, live/capture isolation, CoreRunner ratio handoff, and settings clamping. The
opt-in OpenAL null-driver test queued a 2x stretched stream at the normal 44.1 kHz output
rate without device failure. Suite **3,044/3,044**, format and build clean.

**2026-12-11, xdelta3/VCDIFF patch support (`SYS-32`):** `DiscPatch` now applies
IPS, BPS, and xdelta3 patches. The xdelta3 decoder implements the RFC 3284 default
instruction table, source and target copies, multiple target windows, the near/same
address cache, per-window Adler-32 checks, LZMA and DJW secondary compression, and
application-header source/target SHA-256 checks. `disc patch inspect` reports the
format, sizes, CRC-32/SHA-256 values, secondary compressor, window count, and source
match status without applying. The desktop picker accepts `.ips`, `.bps`, `.xdelta`,
and `.xdelta3`. Real xdelta3 3.0.11 fixtures cover no secondary, LZMA, DJW, a 17-window
LZMA patch, application-header hashes, and FGK rejection; the local collection patches
were inspected. CHD sources are patched through an extracted 2048-byte data track, and a
`.chd` output is re-encoded as a flat CHD; CHDSharp has no in-place hunk-write API.
Suite **3,044/3,044**, format and build clean.

**2026-12-11, memory viewer and performance overlay (`UX-52`/`UX-56`):** **Emulation >
Memory Viewer...** adds a read-only DRAM/VRAM hex/ASCII viewer with region-relative
addresses, paging, follow-PC, text/hex/8/16/32-bit search, copy, and add/freeze-as-cheat.
Snapshots are requested by the window and copied on the emulation thread from
`FrameCompleted`, so the game keeps running without a pause or a torn read. The CLI adds
`memory read|search`, which inspects a save state and reports the matching region and
absolute address for a normal cheat. The FPS overlay now adds a rolling frame-time graph,
p50/p95/p99/max/dropped statistics, optional core/GPU/present/audio lines, and persisted
position/opacity/scale; the monitor's steady-state snapshot path allocates zero bytes. A
600-frame Road Rash run is unchanged at hash `0x76175DC5`, PC `0x00001BD0`, 208,561
cycles/frame. Suite **3,044/3,044**, format and build clean.

**2026-12-11, ODE virtual-disc guest API (`SYS-31` partial):** `CdromDevice` now
implements Opera's FCare/Fixel ODE command set: extended id (`0x93`), TOC
change/window/description (`0xC0`-`0xC2`), playlist clear/add/launch (`0xC3`-`0xC5`),
TOC list (`0xD1`), guest file create/open/seek/read/write/close and buffer commands
(`0xE0`-`0xE8`), and start-update (`0xF0`). The virtual root is sandboxed to a host
directory (`.iso`/`.cue` and subdirectories only); a `0xC5` launch opens the selected
image and cold-resets the machine, and any ODE command blocks save states until the
session resets. The CLI enables it with `run --ode-root <dir>`. The legacy `0x93`
response is unchanged when no root is configured. Remaining at that point: desktop
root/settings wiring and a real ODE-aware homebrew acceptance run; the desktop root
shipped in the entry above, and the homebrew acceptance run remains. Tests:
`CdromOdeTests` (11) plus a 600-frame Road Rash no-regression run, pixel-identical with
and without the root; suite **3,024/3,024**, format and build clean.

**2026-12-10, netplay completion, chat, and auto delay (unreleased):** the reconnect
finish race is fixed with a two-second completion handshake: the finishing peer keeps
answering resend requests, and the other peer applies the final frame before completing.
A hard UDP cut now behaves as packet loss instead of throwing `SocketException` through
the emulation thread, so the session reaches its timeout and the desktop reconnect flow.
`NET-03` is complete: **Netplay > Chat...** adds modeless in-session chat over the
redundant UDP path (OSD toasts, control-character stripping, CLI stdin relay), and a
fresh join now measures the control-channel RTT and negotiates an automatic input delay
before the first state transfer; reconnects reuse the same exchange. The desktop enables
**Auto-tune input delay** for joins and the CLI adds `--auto-delay`/`--no-auto-delay` and
reports `inputDelay`. `NET-02` still tracks automated origin-certificate renewal in
GameLobby and a fresh two-NAT reconnect acceptance run. Suite **3,013/3,013**; build,
format, and InspectCode are clean.

**2026-12-10, plan re-baseline and reference audit:** the active
[ImplementationPlan.md](ImplementationPlan.md) now contains only missing work. The
completed v1.22.0 baseline and the 4DO/FreeDO/opera-libretro audit moved to
[ImplementationPlan.md](ImplementationPlan.md) §3-§5. The audit confirmed
that 4DO-master and fourdo-code-r389-trunk are byte-identical 4DO 1.3.2.4 trees, FreeDO is
a shell-less core, and opera-libretro's 18 core options are covered by 5DO; the only
reference behavior not modeled is the ODE virtual-disc guest API. The new product backlog
covers compatibility/recommended settings, hotkey and controller polish, privacy
controls, Library 2.0, RetroAchievements 2.0, accessibility/couch UI, window/display QoL,
save-state QoL, slow motion, screenshot extras, netplay social QoL, disc patches, ODE,
and the in-app updater. See `ImplementationPlan.md` §3.4-§3.6.
The first product features are also in: the Input Bindings dialog now has a **Hotkeys**
tab with keyboard rebind/clear/reset, optional direct gamepad hotkeys, edge-triggered
Fast forward, configurable dead zone/trigger threshold, and conflict detection; save
slots now support user names, notes, per-game
filtering, search, sorting, and an opt-in newest-manual-slot load on game open; window
geometry, start-fullscreen, and fullscreen-monitor selection are remembered; Settings >
Privacy controls automatic bug reports/statistics and can clear the saved RA token;
screenshots support tags and notes and can be saved as PNG, JPEG, or WebP; the TAS movie
editor edits every recorded player, the input recorder captures every active PBUS port
with the `@pN` script token, and the Input Timeline window/CLI edit players 1-6
(`UX-50` complete); slow motion adds 0.5x/0.25x presentation with a hotkey, menu, and
quick-menu button; the gamepad tab adds a configurable stick response curve; input
bindings can load, save, import, and export named profiles; Settings > Privacy shows the
exact bug-report and launch-statistics payloads; `disc patch` and **File > Apply Disc
Patch...** apply IPS/BPS/xdelta3 patches with CRC/Adler/SHA verification and per-game
profiles (`SYS-30` and `SYS-32` complete); **File > Compatibility...** shows the
embedded compatibility grade,
notes, known issues, and recommended settings and applies them without replacing
explicit overrides (`UX-40` complete); the RetroAchievements token is stored through
Windows DPAPI, the macOS Keychain, or libsecret and legacy plaintext tokens are migrated
and removed (`UX-43` complete); the input bindings dialog supports per-game profiles,
Set All/Clear All, and opt-in XInput rumble feedback (`UX-41` complete); the Cheats window
has a **RAM Search** dialog and `cheat search` persists/resumes scans and generates write
codes (`UX-48` complete); the library's **Details** pane shows offline metadata, activity,
compatibility, matching save slots, screenshot count, and manual media; genre, publisher,
release year, region, and player-count facets filter the library; custom collections,
hidden games, **View > Random Game**, an in-app metadata catalog lookup, a game-scoped
screenshot gallery, multi-disc set grouping/playlist launch, RetroAchievements progress
without starting the game (`UX-39` complete), the full accessibility/couch UI set —
dark/light/high-contrast themes, 100–200% interface scale, screen-reader labels/live
status, controller-only focus navigation, and a larger Deck layout (`UX-44` complete) —
and screenshot-on-achievement-unlock, badge images in unlock toasts and the
achievements window, the local leaderboard browser, opt-in unofficial achievements, the
offline leaderboard-score queue (`UX-42` complete), a netplay quality display,
measured handshake RTT, an advisory delay recommendation, fresh-session automatic delay
selection, reconnect-time automatic delay negotiation, shareable lobby invite links, and
in-session chat (`NET-03` complete), the netplay
reconnect finish-race/transport-failure handling (`NET-02` partial), and the Flatpak
sandbox report/self-hosted repository builder (`REL-09` partial) are available.
Suite **3,013/3,013**; build, format, and InspectCode
are clean; the frontend smoke marker passes.

**2026-12-05, v1.22.0 VRR and paged-library release:** adaptive-sync presentation now
presents each emulated field once instead of starting a compositor re-presentation loop
at the monitor's maximum refresh. Vulkan prefers immediate presentation, and the shell
logs measured display cadence plus input-to-submit latency every ten seconds. The game
library opens with 30 rows, adds 100-row `Load more` pages on demand, and paints cached
entries before the folder scan. The welcome-guide BIOS folder crash (#70891) and the
cover-cache clear warning during an active download (#70885) are fixed, and expected
non-3DO disc errors no longer file bug reports (#70847). Full Debug and Release suites
are **2,740/2,740**; build, format, and InspectCode are clean. Release validation used the
real 1,366-image corpus (first page 6 ms, all 653 rows in 76 ms of page work warm) and a
fullscreen WGL VRR run (59.73 Hz, p99 21.90 ms). The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/47485015465> published 17 assets; all
13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries verify with 0 mismatches, and the
win-x64 bundle passes `selftest` 15/15, writes `FRONTEND SMOKE OK 1.22.0`, and reproduces
hash `0x110E7DC5` at PC `0x00059960`. See
[ReleaseNotes-1.22.0.md](ReleaseNotes-1.22.0.md) and
[Compatibility.md](Compatibility.md) §10.25.

**2026-12-03, v1.21.3 disc-browser maintenance release:** the Opera file-system parser
keeps the grouping slashes that 3DO mastering tools store inside file names
(`hot/cold.cel`, `02_mainMenu/100`), accepts fully filled directory blocks that omit the
end-of-block marker, skips deleted type-0 records, and gives repeated names in one
directory a ` (2)`, ` (3)` suffix so both entries browse and extract. Onee-san to Issho!
Kise Kae Paradise, 3DO Interactive Sampler CD 4, 3DO Magazine, The Little House, World
Cup Golf, Doraemons, and the Game Guru/BladeForce discs now open in the disc browser. A
lost OpenGL context recovers in place, with a two-second CPU-fallback watchdog, instead
of filing a bug report. The suite is **2,719/2,719**; build, format, and InspectCode are
clean. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/47036098062> published 17 assets; all
13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries match, the win-x64 bundle
reports 1.21.3, passes `selftest` 15/15 and the 600-frame hash `0x110E7DC5` at PC
`0x00059960`, and writes `FRONTEND SMOKE OK 1.21.3`. See
[ReleaseNotes-1.21.3.md](ReleaseNotes-1.21.3.md) and
[Compatibility.md](Compatibility.md) §10.24.

**2026-11-30, v1.21.2 archive-scan maintenance release:** the desktop library no longer
decompresses a whole ZIP/7z disc image to read its game ID. `ArchiveDiscImage.Probe`
uses the archive directory, the CUE sheet, and the first two data sectors; full entry
reads allocate one exact-size buffer, and allocation failures become extraction-guidance
disc errors instead of an unhandled `OutOfMemoryException` (#70764-#70770). The suite is
**2,714/2,714**; build, format, and InspectCode are clean. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46500454083> published 17 assets; all
13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries match, the win-x64 bundle
reports 1.21.2, `selftest` passes, and the frontend smoke writes
`FRONTEND SMOKE OK 1.21.2`. See [ReleaseNotes-1.21.2.md](ReleaseNotes-1.21.2.md) and
[Compatibility.md](Compatibility.md) §10.23.

**2026-11-29, v1.21.1 maintenance release:** Windows DirectInput gamepads are detected
and mapped, large libraries stage their first 100 games before appending the rest,
expected lobby join failures are actionable without creating bug reports, new desktop
settings enable the safe 640x480 presentation mode, and the emulation-health badge was
removed from the status bar. The shared lobby server moved to the separate **GameLobby**
repository; 5DO keeps `FiveDo.Lobby.Protocol` and `FiveDo.LobbyProbe`. Netplay was
revalidated on LAN and cross-NAT direct and relay paths, and a desktop host/join ran past
5,400 frames. The suite is **2,710/2,710**; build, format, and InspectCode are clean. The
tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46331272809> published 17 assets; all
13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries match, the win-x64 bundle
`selftest` passes, and it reports `FRONTEND SMOKE OK 1.21.1`. The 3,000-frame reconnect run resumed at frame 1717 but the
host stopped at 2,999 when the join exited, so the finish race remains open. See
[ReleaseNotes-1.21.1.md](ReleaseNotes-1.21.1.md) and
[Compatibility.md](Compatibility.md) §10.22.

**2026-11-29, unique-title render soak:** all **414 unique titles** ran on the
bare-metal Linux `linuxgpu` host from the read-only SMB corpus at 30,000 frames
(60,000 for known-slow titles). Result: **414 ok**, **0 timeouts**, **412 rendered**,
**1 minimal**, **1 no-render**, 0 crashes, 9 h 41 m total. Bonogurashi completed 60,000
frames on retry (`0xF747F603`); Policenauts - Pilot Disk completed at 10,000 frames
(`0xF95C7B2D`) because its 30,000-frame run stalls after roughly 10,000. LameNES is
minimal and the 3DO Interactive Sampler CD stayed black. The full table is
[RenderCapabilities.md](RenderCapabilities.md), the data is
`docs/data/unique-soak.csv`, and 11 contact sheets plus one best-render PNG per title
are under `docs/assets/soak/`. The unique-title tier of TEST-09 has completed all 414
titles (one reduced frame cap); the 1,371-image 10,000-frame tier is deferred by owner
decision (2026-11-29).

**2026-11-28, SYS-23 Windows DirectInput validation:** a USB DualSense
(`VID_054C&PID_0CE6`) validated the DirectInput backend and found three real defects:
`dinput8.dll` does not export `c_dfDIJoystick2`, so the source never initialized; the HID
axes report 0-65535 instead of -10000..10000; and the pad uses the PlayStation axis and
button order. The source now builds the managed DIDATAFORMAT, sets `DIPROP_RANGE` per
axis, detects the layout from rest positions, and maps the Sony buttons.
`--gamepad-probe` reports `connected=1`, `layout=PlayStation`, all four face buttons,
Create/Options, L3/R3, both sticks, D-pad Up/Down, and analog L2/R2; 17 DirectInput tests
pass. `SYS-23` is complete and moved to archive §12.

**2026-11-28, v1.21.0 feature release:** the desktop
**Netplay > Host Session...** and **Join Session...** dialogs now offer **Use the online
lobby**. The host creates a room at `https://lobby.purelogiccode.com`, shares the
six-character code, and chooses automatic punching with relay fallback, forced relay, or
direct only; the join enters the code. The host closes the room on **Stop Session**, and
the dialog reconnects through the stored room token after a drop. Both directions were
validated against a CLI peer through the public service: desktop host + CLI join and CLI
host + desktop join each completed 600 frames with `ok=true`, direct transport, and final
frame hash `820256197` / audio `56582933`. The suite is **2,694/2,694**. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46115932046> published 17 assets; both
checksum manifests verify with 0 mismatches. The published win-x64 bundle reports 1.21.0,
passes `selftest` 15/15 and `FRONTEND SMOKE OK 1.21.0`, and hosted room `3UTU8Z` for a
600-frame lobby join with the bundled CLI (`ok=true`, direct; frame hash `820256197` /
audio `56582933`). XGrid client integration, room persistence, and matchmaking remain.

**2026-11-28, v1.20.0 feature release:** the emulator-agnostic
VPS lobby prototype ships in the CLI. `5do netplay host|join --lobby
https://lobby.purelogiccode.com` creates or joins a room, exchanges WebSocket signaling,
and uses TCP/UDP relays when direct punching fails; `FiveDo.LobbyProbe` exercises the same
contract without a disc. The public service was validated end to end on 2026-11-27:
room create/join/delete returned `201/200/204`, WebSocket signaling returned `101` with a
`welcome` message, the TCP control relay paired on `lobby-direct.purelogiccode.com:40000`,
and the UDP
relay exchanged 7/8 probe pings. Cloudflare runs the host proxied with Full (strict), a
cache-bypass rule, and an origin-secret header; `lobby-direct` is DNS-only for relay
traffic. The suite is **2,688/2,688**. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/46108633103> published 17 assets; both
checksum manifests verify with 0 mismatches. The published win-x64 bundle reports 1.20.0,
passes `selftest` 15/15 and `FRONTEND SMOKE OK 1.20.0`, and reproduces the 600-frame hash
`0x110E7DC5` / PC `0x00059960`. The desktop lobby followed in 1.21.0;
XGrid client integration, room persistence, and automated origin-certificate renewal
remain post-release. See
[Lobby.md](Lobby.md) and [ReleaseNotes-1.20.0.md](ReleaseNotes-1.20.0.md).

**2026-11-27, v1.19.0 feature release:** direct-IP two-player netplay ships in the
desktop and CLI. **Netplay > Host Session** and **Join Session** transfer a compressed
machine state over TCP, then exchange per-frame PBUS input, frame hashes, and cumulative
audio hashes over UDP; `5do netplay host|join` exposes the same core. Reconnect resumes
from the host's current state. A 36,000-frame two-process run with different P1/P2 scripts
matched the single-machine reference (`0x342EA767`), and desktop host and join were each
validated against a CLI peer with matching hashes. The suite is **2,677/2,677**. The tag
workflow <https://github.com/purelogiccode/5DO/actions/runs/45960321450> published 17
assets; both checksum manifests verify with 0 mismatches. The published win-x64 bundle
reports 1.19.0, `selftest` 15/15, hash `0x110E7DC5` / PC `0x00059960`, netplay hashes
`0x110E7DC5` / `0x035F6315`, and `FRONTEND SMOKE OK 1.19.0`; its 600-frame MP4 is
10.010 s H.264/AAC with DAR 4:3. See [ReleaseNotes-1.19.0.md](ReleaseNotes-1.19.0.md),
[NetplayProbe.md](NetplayProbe.md), and [UserGuide.md](UserGuide.md#netplay-direct-ip).

**2026-11-26, v1.18.1 patch release:** MP4 recording no longer requires a manual
FFmpeg setup. **Configuration > Install FFmpeg**, the MP4 prompt, and
`5do ffmpeg install` download a pinned FFmpeg build (6.1.1 Windows, 7.0.2 Linux, 6.0
macOS), verify its SHA-256, test H.264/AAC support, and install it beside 5DO when
writable (otherwise in the user data `tools/` folder). The downloader is explicit and
HTTPS-only; FFmpeg is still not bundled. The Windows arm64 build uses the x64 binary under
Windows emulation. New tests cover the pinned source table and checksum rejection. The
CLI install was validated on Windows x64, Linux x64, and macOS arm64; Windows MP4
recording used the installed binary. The 1.18.1 suite was **2,651/2,651** (see
[TestCorpus.md](TestCorpus.md) 1.1cy). The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45916148140> published 17 assets; both
checksum manifests verify with 0 mismatches. The published win-x64 bundle reports 1.18.1,
`selftest` 15/15, hash `0x110E7DC5` / PC `0x00059960`, `FRONTEND SMOKE OK 1.18.1`, and
installed FFmpeg 6.1.1 beside the CLI; its 600-frame MP4 is 10.010 s H.264/AAC with DAR
4:3. See [ReleaseNotes-1.18.1.md](ReleaseNotes-1.18.1.md).

**2026-11-26, NET-01 direct-IP netplay (unreleased):** **Netplay > Host Session** and
**Join Session** transfer a compressed machine state over TCP, then exchange per-frame
input and frame/audio hashes over UDP. The CLI exposes `5do netplay host|join`. A
36,000-frame two-process run with different P1/P2 scripts matched the single-machine
reference (`0x342EA767`, audio `0xB6AB50D0`) in about 154 s; reconnect resumed at frame
304 and finished with matching host/join hashes and audio. The probe measured about
**16.8 KB/s**, 240.7 fps, and a 650 KB state (38 ms save / 24 ms load); 50 ms one-way
latency and every-third-input-packet loss passed. The suite is **2,677/2,677**. Desktop
host and join were each validated against a CLI peer with matching frame/audio hashes; an
optional session token and a two-window physical-controller smoke remain post-release
hardening. The active plan tracks **13 open items**. A lobby/NAT prototype (`NET-02`)
is available from the CLI; matchmaking, the desktop lobby UI, authentication/encryption,
more than two players, and pointer devices remain out of scope for now.
See [NetplayProbe.md](NetplayProbe.md), the [User Guide](UserGuide.md#netplay-direct-ip),
and [TestCorpus.md](TestCorpus.md) 1.1da.

**2026-11-26, v1.18.0 feature release (published):** the release adds read-only
Alcohol MDS/MDX and CloneCD CCD/IMG/SUB images, optional H.264/AAC MP4 recording through
an external FFmpeg with Low/Medium/High quality, high-refresh frame interpolation,
patterned GPU void bars on OpenGL/Direct3D 11/Vulkan, and live CPU-clock changes that
apply at the next frame boundary. Windows desktop/CLI, Linux x64 CLI, and macOS arm64 CLI
validated the MP4 path; the full suite is **2,644/2,644**. The active plan tracks
**13 open items**. The tag workflow
<https://github.com/purelogiccode/5DO/actions/runs/45855166556> published 17 assets; both
checksum manifests verify with 0 mismatches. The published win-x64 bundle reports 1.18.0,
`selftest` 15/15, the 600-frame hash `0x110E7DC5` / PC `0x00059960`, a 10.010 s MP4 with
DAR 4:3, and `FRONTEND SMOKE OK 1.18.0`. See
[ReleaseNotes-1.18.0.md](ReleaseNotes-1.18.0.md).

**2026-11-26, MP4 video recording:** `UX-38` is complete. The desktop **File > Record
MP4...** menu and CLI `--record-mp4` use an external FFmpeg (`FIVEDO_FFMPEG`, apphost
folder, or `PATH`), record the presented frame and DSP/CD audio mix, and mux H.264/AAC
with Low/Medium/High quality (`--record-quality` / Settings > Video > MP4 quality).
Windows desktop (17.601 s) and CLI, Linux CLI, and macOS CLI (60.06 s) produced H.264/AAC
files at 60000/1001 with non-silent audio; Linux Low/Medium/High sizes were 1.72/2.97/5.19 MB.
FFmpeg is not bundled. The active plan now tracks **13 open items**; the suite is
**2,641/2,641**; build, `dotnet format`, and `mkdocs build --strict` are clean.

**2026-11-26, patterned GPU bars and live CPU clock:** `UX-33` and `SYS-25` are complete.
The selected void pattern (Solid, Checker, Grid, Scanline, FourDO, Bumps, or Metal) now
renders in the GPU letterbox/pillarbox bars on OpenGL, Direct3D 11, and Vulkan, and the
CPU-clock setting applies at the next frame boundary without recreating the machine.
Checker and FourDO were verified on OpenGL, Checker on Direct3D 11 and Vulkan, and six
`LiveClockTests` prove the live switch matches a clock override of the same pre-switch
state, a post-switch state round-trip is deterministic, stock runs are unchanged, and all
component clocks follow the machine. At that point the active plan tracked **14 open
items**; the suite was **2,638/2,638**, with build, `dotnet format`, and `mkdocs build
--strict` clean.

**2026-11-26, high-refresh frame interpolation:** `VID-22` is complete. **Settings > Video
> Frame interpolation** blends the two most recent completed fields at the presentation
rate; it requires a fixed rate above 60 Hz and is disabled with VRR. Road Rash on the
RTX 4070 / 164 Hz host held 59.4-60.4 fps with 148-167 Hz presentation on OpenGL, 132 Hz
on Vulkan, and 83 Hz on Direct3D 11, `audio ... u0 d0`, and ~3 ms input-to-submit latency;
the toggle-off run presented at 167 Hz without interpolation. The emulated machine, audio
clock, frame/state/audio hashes, and save states are unchanged; blended frames use the
15-bit direct-color path and the visible output lags the newest field by up to one field.
`PLAT-19` native Wayland Vulkan is parked in plan §4 until Avalonia officially supports
Wayland, so the active plan now tracks **16 open items**. The suite is **2,627/2,627**;
build, `dotnet format`, and `mkdocs build --strict` are clean; scoped InspectCode on the
changed Video, Frontend, and Host projects is clean (the full-solution run still hits the
environment's JetBrains `FileSystemWatcher` cleanup crash).

**2026-11-26, MDS/CCD readers and post-1.17.1 plan review:** the license review is
complete. 5DO **retains the FreeDO modified GNU LGPL** as non-commercial donationware;
the 4DO game database is resolved as a separate **GPL-2.0** data component with its
complete text in `docs/GPL-2.0.txt`. Official Debian/Ubuntu/Fedora/openSUSE archives and
Flathub remain **not eligible**. The post-decision documentation sweep is complete, so
`REL-13` and `REL-12` are closed and the active plan tracks `REL-14` RetroAchievements
hardcore approval (request submitted; awaiting external review), `TEST-09`'s unique-title
baseline (414 titles at 30,000 frames; the 1,371-image tier is deferred), `UX-38`
video recording, and `SYS-29` representative real 3DO MDS/CCD validation. `SYS-29`'s
read-only MDS/MDX and CloneCD readers are implemented with synthetic data/audio tests and a
real MDS v2 compressed-fixture smoke; only representative real 3DO MDS/CCD boot-hash parity
remains. `SYS-28` is closed by the issue #8 re-burn evidence: the 1.17.0 CD-R boot logged
no warnings or read errors over more than 3,000 frames, `disc verify` read
157,996/157,996 sectors with 0 errors, and the Red Book audio CD extracted without a core
stop. The README, Roadmap, FAQ, Compatibility, KnownIssues, ReleaseLegalReview,
THIRD-PARTY-NOTICES, Licensing, GameDatabase, LinuxDistribution, Installation, Installers,
BuildAndTest, ReferenceStrategy, UserGuide, Performance, OpenALSoft, ReleaseChecklist, and
the wiki Legal page were corrected to the retained-license state.

**2026-11-25, v1.17.1 bug-fix release:** the release fixes the malformed-ZIP library
refresh (#70180), routes unobserved `OpenGL FBO` compositor failures to the CPU presenter
(#70015, #70377), and waits five seconds before reporting a slow emulation stop while
filing one report instead of two (#70299, #70300). Linux releases now publish
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` only; detached `.asc` signatures and the GPG
keyring were removed. Avalonia 12.2.0, CHDSharp 1.7.2, Meziantou.Analyzer 3.0.342,
mkdocs-material 9.8.2, and the current action pins are included. The suite is
**2,602/2,602**; build, `dotnet format`, `jb inspectcode`, and `mkdocs build --strict`
are clean. The same release bundles were exercised on Windows x64, Windows arm64,
Linux x64, Linux arm64, and macOS arm64 with Wolfenstein 3D (USA) and `panafz1.bin`:
all produced frame hash `0x110E7DC5`, PC `366944`, game ID
`3dfcdbbff14ffb59e157e27f18d9df7b`, and identical 600-frame PNG SHA-256;
`selftest` 15/15 and the frontend smoke passed on every target (the pre-release bundles
carry the 1.17.0 version string; the release workflow rebuilds the same sources as
1.17.1). Windows x64
OpenGL/Direct3D 11 probes pass on the Radeon RX 580; Windows arm64 GL/ANGLE and
Direct3D 11 probes pass on the Microsoft Basic Render Driver. Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.17.1>; release run
<https://github.com/purelogiccode/5DO/actions/runs/45690464736> published all 17 assets
with no signature assets, and both checksum manifests verify. Evidence:
[ReleaseNotes-1.17.1.md](ReleaseNotes-1.17.1.md),
[Compatibility.md](Compatibility.md) §10.10, and [KnownIssues.md](KnownIssues.md).

**2026-11-22, v1.17.0 release:** the autosave and archive-container release ships two
new features. **UX-37** keeps a rolling autosave under `states/autosave/`, written on
pause, clean exit, and a configurable 1-60 minute interval, and restores it at startup
only when the disc game ID and effective BIOS MD5 match; manual slots are never touched,
and hardcore mode suppresses both. **SYS-27** opens one ISO/BIN or CUE+BIN set directly
from a ZIP or 7z archive through SharpCompress, with relative CUE paths and clear
refusal of CHD/CDI/NRG, encrypted, multi-volume, and unsupported CUE layouts. The
Windows desktop acceptance wrote frame 792 on clean exit, restored 792 on relaunch and
continued to 1532, left the file unchanged with both options off, refused a modified
disc and a different BIOS, and wrote frame 3655 at the 60-second interval. Theme Park
from the extracted ISO, a ZIP of that ISO, and a 7z CUE+BIN set produced the same
600-frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256. The suite is
**2,595/2,595**; build, `dotnet format`, `jb inspectcode`, and `mkdocs build --strict`
are clean. The local win-x64 release candidate (`5do-1.17.0-win-x64.zip`, SHA-256
`d056dacd9a02860fe2cff3494570038392aadcdc744afa1c07ddf08d7d8599f1`) reports 1.17.0,
passes `selftest` 15/15, writes `FRONTEND SMOKE OK 1.17.0`, opens ZIP/7z images, and
includes the SharpCompress notice with no PDB/XML files. Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.17.0>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44982714233> passed all five bundle
jobs, both AppImage/Flatpak package jobs, signing, and the publish job. The five
downloaded bundles match `SHA256SUMS.txt`; the published win-x64 bundle reports 1.17.0,
`selftest` 15/15, `FRONTEND SMOKE OK 1.17.0`, and verifies a 7z CUE+BIN image. The x64
AppImage passes FUSE and `--appimage-extract-and-run`, reports 1.17.0, writes
`FRONTEND SMOKE OK 1.17.0`, verifies with its detached `.asc`, and its embedded
`.upd_info`/`.zsync` target the versioned 1.17.0 image. The Linux x64 tarball CLI reports
1.17.0, passes `selftest`, and verifies the 7z CUE+BIN image. Evidence:
[ReleaseNotes-1.17.0.md](ReleaseNotes-1.17.0.md),
[SaveStates.md](SaveStates.md) §10, [Compatibility.md](Compatibility.md) §2, and
[KnownIssues.md](KnownIssues.md).

**2026-11-21, v1.16.1 release:** the optical verification and CD-DA diagnostics patch
release adds `disc audio <disc> --track N --out trackN.wav` for extracting Red Book
tracks from a CUE/CHD image or a host optical drive, with automatic first-audio selection
and a clear data-only message. `disc verify` now prints opening/progress lines on
non-JSON runs and uses the native track total so mixed-mode audio does not report a short
disc. The release also records the full optical sweep: 1,366 CHDs / 496 unique game IDs
opened and track-probed, 496 unique-title representatives fully sector-verified with 0
errors, and a 26-case BIOS matrix. The issue #8 reporter's Way of the Warrior CD-R read
157,996/157,996 sectors with hash `0x84b2bef01d157a9f`, matching the CHD; that burn is
data-only and has no CD-DA tracks. On 2026-11-22 the reporter's Red Book audio CD passed
the hardware CD-DA test: `disc tracks E:` listed six audio tracks and `disc audio E:`
extracted track 1 as a 164.28 s WAV with peak 31659 and RMS 7248.66 (0 clipped), so the
Windows raw-CDDA path works on a real drive. All **672** Redump 3DO cue sheets are
single-track MODE1, so no known retail 3DO game has a CD-DA track; a music CD is the
correct CD-DA test, and the FZ-10 audio-only player transport remains SYS-01 only. The
suite is **2,579/2,579**; build, `dotnet format`, and `jb inspectcode` are clean.
Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.16.1>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44962202917> passed all five bundle
jobs, both AppImage/Flatpak package jobs, signing, and the publish job. The five
downloaded bundles match `SHA256SUMS.txt`; the win-x64 bundle reports 1.16.1, `selftest`
15/15, writes `FRONTEND SMOKE OK 1.16.1`, and `disc audio` extracts a non-silent A&M
track. The x64 AppImage runs through FUSE, reports 1.16.1, passes the smoke, verifies
with its detached `.asc`, and its embedded `.upd_info`/`.zsync` target the versioned
1.16.1 image. Release evidence is in [ReleaseNotes-1.16.1.md](ReleaseNotes-1.16.1.md),
[Compatibility.md](Compatibility.md) §10.8-10.9, and [KnownIssues.md](KnownIssues.md).

**2026-11-21, SYS-27 ZIP/7z containers (post-1.16.1):** `ArchiveDiscImage` opens a ZIP
or 7z archive that contains one ISO/BIN or one CUE+BIN set, decompressing entries in
memory through SharpCompress (1.5 GB per-entry limit). CUE `FILE` paths resolve relative
to the CUE entry, including subfolders. CHD/CDI/NRG entries, encrypted archives, and
multi-volume archives are refused with extraction/decryption guidance. The archive path
works through `DiscImageFactory`, the game library, drag/drop, recent discs, the playlist
editor, file pickers, and the CLI (`run`, `info`, `disc ...`, `fs ...`). Theme Park
(`33e5afe454a7c4da20b419a09e2045e2`) from the extracted ISO, a ZIP of that ISO, and a 7z
CUE+BIN set produced the same 600-frame hash `0x110E7DC5`, PC `0x0000596C`, and identical
PNG SHA-256. `ArchiveDiscImageTests` covers ZIP ISO reads, 7z CUE+BIN data/audio tracks,
nested CUE paths, multiple-image/CHD/PREGAP rejection, encrypted archives, and unrelated
entries; `GameLibraryScannerTests` covers archive discovery. The suite is
**2,595/2,595** and InspectCode is clean.

**2026-11-21, UX-37 rolling autosave and auto-resume (post-1.16.1):** the desktop now
keeps one autosave under `<save directory>/autosave/`, written on pause, clean exit, and
a configurable 1-60 minute interval (default 5), without touching manual slots. On
startup the last disc reopens and the autosave restores only when its disc game ID and
effective BIOS MD5 match; a mismatch is refused with an actionable message.
`AutoSaveEnabled` and `AutoResumeEnabled` are separate settings, **Emulation > Resume
Autosave** and **Delete Autosave** expose the file on demand, and RetroAchievements
hardcore suppresses writes and restores. Settings schema 11 adds the three fields.
`AutoSaveManagerTests` covers the relaunch round-trip, disc/BIOS refusal, corrupt state,
rolling overwrite, and delete; the suite is **2,586/2,586** and InspectCode is clean.
The Windows desktop pass on 2026-11-22 wrote frame 792 on clean exit, restored it on
relaunch and continued to frame 1532, left the file unchanged with both options off,
refused a modified disc and a different BIOS, and wrote frame 3655 at the 60-second
interval.

**2026-11-21, v1.16.0 release:** the physical CD-DA and disc read-error release ships
CD-DA playback from a host optical drive, guest-reported disc read errors instead of a
faulted core, and guarded screenshot/thumbnail writes. `PhysicalDiscSource` implements
`ITrackedDiscSource`: the drive TOC (`IOCTL_CDROM_READ_TOC` on Windows,
`CDROMREADTOCHDR`/`CDROMREADTOCENTRY` on Linux) supplies data and audio tracks, raw
2352-byte Red Book frames use `IOCTL_CDROM_RAW_READ` in CDDA mode or
`CDROMREADAUDIO`, and CD-DA end addressing follows the physical track table rather than
the volume-header data limit. A failed host read (the issue #8 CRC report at sector
103777) is zero-filled, reported to the guest as MEI receive-ECC, and logged while the
transfer continues; the boot-time volume-header probe and CD-DA sample reads share the
guard. The suite is **2,576/2,576**; build, `dotnet format`, and `jb inspectcode` are
clean. Published at <https://github.com/purelogiccode/5DO/releases/tag/v1.16.0>;
release run <https://github.com/purelogiccode/5DO/actions/runs/44917920441> passed all
five bundle jobs, both AppImage/Flatpak package jobs, signing, and the publish job. The
five downloaded bundles match `SHA256SUMS.txt`. The win-x64 bundle reports 1.16.0,
passes `selftest --json` with all 15 checks, and writes `FRONTEND SMOKE OK 1.16.0`; the
Linux x64 CLI/frontend smoke and the `.deb`/`.rpm` installs passed in CI. The issue #8
reporter's 1.16.0 test confirms the sector-103777 CRC is now a Warning and emulation
continues; the Way of the Warrior FMV pauses for the drive's recovery and then resumes.
A Red Book audio CD reaches the FZ-10 CD player with track 1 listed, but the transport
remains inert (SYS-01), and the opt-in DIPIR path still has to be off for a disc boot. The
hardware CD-DA check was completed on 2026-11-22 under 1.16.1 with the reporter's Red
Book audio CD (see above); the Windows TOC and cooked paths had been validated on a
mounted virtual optical drive. Evidence is recorded in
[ReleaseNotes-1.16.0.md](ReleaseNotes-1.16.0.md), [Compatibility.md](Compatibility.md)
§10.7, and [KnownIssues.md](KnownIssues.md).

**2026-11-21, 3DO collection optical sweep:** the local `J:\Panasonic 3DO` collection
has 1,366 CHDs and 496 unique game IDs. All 1,366 opened and every track's first,
middle, and last native sector read successfully; 496 unique-title representatives,
including all three audio-only discs, were fully sector-verified with **0 read errors**.
A 26-case BIOS matrix covered US FZ-1/FZ-10/GoldStar/Sanyo, JP FZ-10J plus the Kanji
BIOS2, PAL FZ-10E Anvil, patched FZ-10 + `3do_arcade_saot` for the Arcade titles, and
the audio-only discs; every case booted at 3,000 frames. The FZ-10 player lists the
audio-only TOC but its transport remains STOP (SYS-01, matching 4DO). Non-JSON
`disc verify` now prints opening and progress lines, the verifier uses the native track
total so mixed-mode audio does not report a short disc, and the new
`disc audio <disc> --track N --out trackN.wav` command extracts a CD-DA track to WAV
from an image or a physical drive. The issue #8 reporter's Way of the Warrior CD-R
verified at 157,996/157,996 sectors, hash `0x84b2bef01d157a9f`, matching the CHD; that
burn has only a data track, so CD-DA needs an audio CD. That audio-CD pass was completed
on 2026-11-22 under 1.16.1. Full suite **2,579/2,579**, build/format/InspectCode clean.
Evidence:
[TestCorpus.md](TestCorpus.md) §1.1ci and [Compatibility.md](Compatibility.md) §10.8.

**2026-11-21, v1.15.0 release:** the Steam Deck first-run, Arcade CRT, and physical
optical-drive release ships the Deck/gamescope welcome layout with **Scan** and
**Open Folder**, the stronger `ArcadeCrt` filter on OpenGL/GLES, Vulkan, Direct3D 11,
and the software fallback, and the issue #8 optical-drive discovery fix. It also fixes
the JIT soft-reset state overwrite and the single-joypad PBUS packet selection, centers
and sizes the welcome guide for its discovered-BIOS panel, and aligns the Direct3D
Arcade CRT clamps with the other backends. The suite is **2,561/2,561**; build,
`dotnet format`, and `jb inspectcode` are clean. Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.15.0>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44905930950> passed all five bundle
jobs, both AppImage/Flatpak package jobs, signing, and the publish job. The five
downloaded bundles match `SHA256SUMS.txt`. The win-x64 bundle reports 1.15.0, passes
`selftest` 15/15, the 600-frame Theme Park hash `0x110E7DC5` / PC `0x596C` and the
3,000-frame hash `0xAD4F370C` / PC `0x7AEF8`, and writes
`FRONTEND SMOKE OK 1.15.0`. The Linux x64 tarball reports 1.15.0, passes `selftest` and
the frontend smoke on hardware OpenGL 4.2, and reproduces the same 600/3,000-frame
hashes. The x64 AppImage runs through FUSE and `--appimage-extract-and-run`, reports
1.15.0, passes the frontend smoke, and its detached `.asc` verifies with the release
key. `appimageupdatetool -j` on the published 1.14.2 AppImage reported an update
available; `-d` fetched 52,845,048 bytes and produced a 1.15.0 AppImage whose SHA-256
matches `SHA256SUMS.txt`, and the updated image passed the 1.15.0 smoke. Evidence is
recorded in [ReleaseNotes-1.15.0.md](ReleaseNotes-1.15.0.md),
[Compatibility.md](Compatibility.md) §10.7, and [KnownIssues.md](KnownIssues.md).

**2026-11-21, v1.14.2 release:** the packaging and diagnostics bug-fix release ships the
app-local MSVC runtime in the Windows bundles, corrected AppImage update metadata,
cover-catalog HTTP fallback, and quieter bug reports for expected conditions. The five
bundles, both AppImages with `.zsync`, both Flatpaks, and the signed Linux packages are
built from the tagged source. The suite is **2,535/2,535**, `dotnet build` reports
0 warnings/0 errors, and `dotnet format` and `jb inspectcode` are clean. Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.14.2>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44861080545> passed all five bundle
jobs, both Linux package jobs, signing, and the publish job. The five downloaded bundles
match `SHA256SUMS.txt`; the published win-x64 CLI `selftest` and frontend smoke report
`FRONTEND SMOKE OK 1.14.2`. Post-release CI run
<https://github.com/purelogiccode/5DO/actions/runs/44863848266> passed on Windows, Linux,
and macOS. Evidence is recorded in
[ReleaseNotes-1.14.2.md](ReleaseNotes-1.14.2.md),
[Compatibility.md](Compatibility.md) §10.6, and [KnownIssues.md](KnownIssues.md).

**2026-11-21, Arcade CRT filter:** a new `ArcadeCrt` video filter adds a stronger
old-television/arcade-monitor look: thicker scanlines, an RGB triad mask, slight
phosphor fringing, warm 5x5 halation, more curvature, and a heavier vignette. It is
available on OpenGL/GLES, Vulkan, and Direct3D 11 and uses the existing CRT bloom
control; the software presenter applies the scanline/mask/vignette pass after bilinear
scaling. `--gl-probe-filter arcade-crt` and the Vulkan/Direct3D probe aliases pass with
`filterFallback: false`; captured frames show the effect on all three backends. The suite
is **2,547/2,547**.

**2026-11-21, physical optical-drive discovery (issue #8):** **File > Boot Optical
Drive...** no longer relies on `DriveInfo.IsReady`. A 3DO disc's custom filesystem is not
mountable by Windows, so the drive can have no ready volume or no drive letter even with
a disc inserted. `PhysicalDiscSource.GetOpticalDriveNames` now opens the optical device
and probes media with `IOCTL_STORAGE_CHECK_VERIFY2`, falls back to the CD-ROM geometry
request, maps letters through `QueryDosDevice`, and enumerates `\\.\CdRomN` for drives
without a letter. The picker labels those entries **no drive letter**, and the CLI,
startup path, and `doctor` accept the same form. Evidence: a 3DO ISO was rejected by
Windows `Mount-DiskImage` as an unreadable filesystem; a valid ISO mounted as a virtual
DVD drive, its drive letter was removed with `mountvol`, `doctor` then reported
`\\.\CdRom0`, and `info \\.\CdRom0` opened the device and read all 22 sectors. The issue
reporter then confirmed that burned CD-R games boot and play their FMV intro sequences,
closing the SYS-21 hardware `Done when` line. The suite is **2,558/2,558**.

**2026-11-21, optical-drive follow-ups:** two issue #8 regressions found after the CD-R
boot report are fixed. The JIT backend no longer lets an interrupted block's local
PC/CPSR overwrite a CLIO CSTAT soft reset; the reset resumes at address zero with
`R14_svc`/`SPSR_svc` intact. `InputDeviceSet.HasPeripheral` now examines only active
ports, so a single joypad with disabled ports 7-8 left at `None` uses the legacy 16-byte
PBUS packet instead of the Opera daisy chain, restoring keyboard and gamepad input.
`ArmJitSoftResetTests` covers the JIT reset path, and `InputManagerTests` covers both
packet-format choices. The Opera soft-reset path itself remains opt-in and still needs a
CSTAT/DIPIR boot transcript for full accuracy validation.

**2026-11-21, REL-10 Steam Deck first-run:** the welcome guide now detects
`SteamDeck`/`SteamOS`/`SteamGamepadUI`/gamescope and uses a 960x680 layout with 54 px
buttons, the BIOS folder path, **Scan**, and **Open Folder**. Discovery still prefers
the `5DO data folder/bios` location, and the BIOS requirement remains visible for
keyboard-less sessions. [Installation.md](Installation.md) documents Desktop Mode,
copying the BIOS, adding the AppImage/Flatpak as a non-Steam game, `--fullscreen`, and a
trackpad controller layout. The upstream EmuDeck/RetroDeck entry is the only remaining
REL-10 item. `DeckModeTests` covers environment detection and the larger layout.

**2026-11-21, REL-07 closed:** the published `5do-1.14.2-linux-x86_64.AppImage` reports
`gh-releases-zsync|purelogiccode|5DO|latest|5do-*-linux-x86_64.AppImage.zsync`, and its
`.zsync` URL points at the versioned AppImage. On the LAN Linux x64 host it runs through
FUSE and `--appimage-extract-and-run`, reports 1.14.2, passes the frontend smoke
(`FRONTEND SMOKE OK 1.14.2`) on hardware OpenGL 4.2, and its detached `.asc` verifies
with the release key. `appimageupdatetool -d` resolved the latest 1.14.2 `.zsync`,
`-j` reported no update, and a local 1.14.2-to-test-1.14.3 pass fetched 2,570 bytes over
an HTTP Range server and matched the target hash. CI does not embed an AppImage
signature, so detached `.asc` remains the signing format. Evidence:
[LinuxDistribution.md](LinuxDistribution.md) §5,
[ImplementationPlan.md](ImplementationPlan.md) §4.6.

**2026-11-20, REL-11 Windows app-local MSVC runtime:** the Windows bundles now ship
`vcruntime140.dll` and `msvcp140.dll` (plus `vcruntime140_1.dll` on x64) beside
`OpenAL32.dll`, closing the clean-image audio prerequisite. `package-bundle.ps1` resolves
the target-architecture files through `vswhere` (or an explicit `-VcRuntimeDirectory`) and
rejects missing or wrong-architecture DLLs; `build-bundle.yml` verifies the extracted
bundle. On the Windows 11 ARM64 VM with the VC++ redistributable uninstalled, the old
bundle reported `OpenAL: not found (OpenAL32.dll)` and the new 1.14.2 ARM64 bundle
reported `OpenAL: loaded OpenAL32.dll`; the x64 bundle also loaded its app-local runtime
under x64 emulation. `selftest --json` passed 15/15, and a 600-frame Theme Park run
produced frame hash `0x110E7DC5` and PC `22892`, matching Windows x64. A 60-frame
`--audio openal` run with `ALSOFT_DRIVERS=null` exited 0 with 44,144 samples,
and the desktop smoke reported `FRONTEND SMOKE OK 1.14.2`. The suite is
**2,535/2,535**; build, `dotnet format`, and `jb inspectcode` are clean. The VM was
deallocated after the pass. Evidence:
[Compatibility.md](Compatibility.md) §10.6, [KnownIssues.md](KnownIssues.md).

**2026-11-20, v1.14.1 release:** the deep-review bug-fix release aligns CHD Mode 2
native track sectors (2336-byte track data and disc-health/DAT hashing), drops stale
cropped-frame dimensions when auto-crop stops, and hardens persistence, malformed
settings, CD-ROM/state validation, and shutdown across the OpenAL, RetroAchievements,
Vulkan, Direct3D, and core workers. Writes for save slots, screenshots, NVRAM, BIOS,
movies, caches, and diagnostics are atomic with unique temporary names, and the new
2336-byte CUE/CHD round-trip test covers the native-sector and user-data paths. The
suite is **2,534/2,534**, `dotnet build` reports 0 warnings/0 errors, `dotnet format`
and `jb inspectcode` are clean, and CI passes on Windows, Linux, and macOS. Release
notes: [ReleaseNotes-1.14.1.md](ReleaseNotes-1.14.1.md). Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.14.1>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44829339302>, CI run
<https://github.com/purelogiccode/5DO/actions/runs/44827374563>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/44827374615>, and platform runtime
validation <https://github.com/purelogiccode/5DO/actions/runs/44827374731> passed (the
Windows arm64 job was rerun after a runner-level PowerShell CLR crash). The five
published bundles match `SHA256SUMS.txt`; the win-x64 CLI `selftest` and frontend smoke
report `FRONTEND SMOKE OK 1.14.1`.

**2026-11-20, v1.14.0 release:** the high-resolution and input fix release makes
`--high-res` presentation-only (the guest stays at native 320x240 and VDLP performs an
exact 2x upscale for 320-wide modes), fixes the OpenGL `RG32UI` 480-line upload, and
completes the Gamegun defaults: retail American Laser Games titles keep a joypad on port
1, Demolition Man starts with the pad and connects the gun with F1, and the database
input devices now resolve for both the full disc checksum and the 8-character 4DO ID.
The legacy gun-only override migration now runs once instead of deleting an explicit
choice on every launch. Defaults are P to pause, Space to toggle fast-forward, F1 to
connect the Gamegun, and Alt+Enter for fullscreen. The suite is **2,475/2,475**,
`dotnet format` and `jb inspectcode` are clean, and a 300-frame Road Rash `--high-res`
run matches a 2x nearest upscale of the native frame with 0 differing pixels. Release
notes: [ReleaseNotes-1.14.0.md](ReleaseNotes-1.14.0.md). Published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.14.0>; release run
<https://github.com/purelogiccode/5DO/actions/runs/44781829378>, CI run
<https://github.com/purelogiccode/5DO/actions/runs/44774987267>, and docs run
<https://github.com/purelogiccode/5DO/actions/runs/44774985985> passed. The five
published bundles match `SHA256SUMS.txt`, and the win-x64 CLI `selftest` plus frontend
smoke report `FRONTEND SMOKE OK 1.14.0`.

**2026-11-19, v1.13.2 release:** the bug-fix release ships the `SYS-26`
movie-verification fix and the `UX-36` partial-extraction preflight, with CHDSharp 1.7.1
and refreshed lock files. The suite is **2,449/2,449**, `dotnet format` and
`jb inspectcode` are clean, and `dotnet restore --locked-mode` passes; CI publishes the
five bundles and the signed Linux assets. Release notes:
[ReleaseNotes-1.13.2.md](ReleaseNotes-1.13.2.md).

**2026-11-19, startup preflight for partial extractions:** issues #69923/#69924 reported
`SkiaSharp.SKImageInfo` / `Dll was not found` from a bundle run out of `Downloads`. The
desktop frontend now verifies that `libSkiaSharp` and `libHarfBuzzSharp` sit beside the
apphost before Avalonia starts, then shows a **5DO cannot start** message naming the
missing files and the extraction steps (Windows dialog; stderr for automated runs) and
exits 1 without logging a fatal or filing a bug report. Verified against a self-contained
win-x64 publish: the apphost alone gets the message, and the complete folder passes the
smoke test. Evidence: `NativeRuntimeCheckTests` (6), [Troubleshooting.md](Troubleshooting.md)
§1, README bundle notes.

**2026-11-19, SYS-26 fixed:** `movie verify` no longer stops one frame early. The movie
header now records the emulated frame span (`EmulatedFrames`, absent on older movies), so
a 600-frame recording verifies its 599 packets over 600 frames, and verification compares
that span instead of the packet counter. Playback and verification resolve the recorded
disc by file name beside the movie or in the working directory and the BIOS by MD5 in the
default folders, failing with an actionable message instead of silently replaying without
them; `movie record --disc` now behaves like `movie play --disc`. A 600-frame Theme Park
movie and a 300-frame `--state-in` branch verify with exit 0, the suite is
**2,443/2,443**, and `dotnet format` is clean. Evidence: [Tas.md](Tas.md) §4,
[ImplementationPlan.md](ImplementationPlan.md) §4.

**2026-11-19, Windows arm64 hardware validation:** the published `win-arm64` ZIP ran on
an Azure Cobalt 100 VM (Windows 11 Pro 25H2 build 26200, ARM64, no GPU). The SHA-256
matches, every apphost and native DLL is an ARM64 PE, the suite is **2,439/2,439**, and
the 600-frame hash `0x110E7DC5`, the 3,000-frame hash `0xAD4F370C` with PC `0x0007AEF8`,
and the Road Rash 20,000-frame autopilot hash `0x898FAD6E` match Windows x64 and Linux
arm64 exactly. The CLI, audio capture, trace, doctor, state resume, movie record/play,
CHD conversion, portable mode, and update check pass; the desktop renders through
ANGLE/GL ES 3.0 at 61.5 fps and covers fullscreen; `--gl-probe` and `--d3d-probe` pass
while Vulkan is absent on this VM. The bundled OpenAL DLL needs the VC++ 2015-2022 ARM64
redistributable on a clean image; recorded in [KnownIssues.md](KnownIssues.md). Evidence:
[Compatibility.md](Compatibility.md) §10.6.

**2026-11-19, Linux arm64 hardware validation:** the published `linux-arm64` release
artifacts ran on ARM64 hardware for the first time. On an Azure `Standard_D2ps_v6`
(Neoverse-N2, aarch64, Ubuntu 24.04.5, no GPU) the 1.13.1 bundle matches its published
SHA-256, passes **2,439/2,439** tests with .NET 11.0.100, and reproduces the Windows x64
frame hashes exactly (600 frames `0x110E7DC5`, 3,000 frames `0xAD4F370C`, PC
`0x0007AEF8`). The CLI `selftest`/`bench`/`bios`/`info`/`trace`/`doctor` paths, audio
capture, 4DO state roundtrip, CHD conversion, and the Road Rash autopilot pass; the
desktop shell renders under XFCE (software and Vulkan/lavapipe) at 59.9 fps, and the
AppImage, `.deb`, `.rpm`, and Flatpak packages install and run on the host. llvmpipe
OpenGL still times out and `movie verify` stops one frame early on every platform; both
are recorded in [KnownIssues.md](KnownIssues.md). Evidence:
[Compatibility.md](Compatibility.md) §10.5.

**2026-11-18, v1.13.1 release:** a naming and documentation update. The RPM, AppImage, and
Flatpak assets now include the version and `linux` in their file names
(`5do-1.13.1-1.linux.x86_64.rpm`, `5do-1.13.1-linux-x86_64.AppImage`,
`5do-1.13.1-linux-x86_64.flatpak`), while the `.deb` keeps the Debian convention, and
every release page opens with a per-platform download table. `jb inspectcode` is clean.

**2026-11-18, v1.13.0 release:** 5DO 1.13.0 ships the native macOS Metal surface, the
four Phoenix/4DO presentation options (audio channel swap, named void patterns, GPU void
color, and the emulation-health badge), and a signed Linux release chain. The release is
published at <https://github.com/purelogiccode/5DO/releases/tag/v1.13.0> with the five
bundles, both Flatpaks, both AppImages, the `.deb`/`.rpm` sets, `5do-archive-keyring.gpg`,
a signed `SHA256SUMS-linux.txt`, and a detached `.asc` for every Linux artifact. The
suite is **2,439/2,439**; CI builds and signs both architectures, installs the
`.deb`/`.rpm` and the Flatpak bundles, runs the sandboxed `selftest`, and verifies the
signed APT/RPM mirror trees. Release key: ed25519 `Pure Logic Code (5DO releases)`,
fingerprint `E69FF266D1FB01D3411578775C4C1E8EAFD44075`, expires 2029-11-18; the
fingerprint and the rotation rules are in [LinuxDistribution.md](LinuxDistribution.md)
§4. Release notes: [ReleaseNotes-1.13.0.md](ReleaseNotes-1.13.0.md).

**2026-11-18, native macOS Metal surface:** **macOS arm64 now presents through a native
`CAMetalLayer` surface (`VK_EXT_metal_surface`), with no per-frame CPU readback.** On a
rented NoMac Apple M5 Pro (Virtual, macOS 26.6.2, MoltenVK 1.4.363) `--vk-window-probe`
reports `ok: true`, 60.1 fps at 1080p FIFO, and 0 renderer bytes/frame; a 320x240
Accurate capture matches the CPU oracle with 0 different pixels. The desktop shell plays
Wolfenstein 3D at 59.9 fps and follows live resize and fullscreen through the same
surface. The full suite is **2,429/2,429**, and CLI `selftest` plus frontend
`--smoke-test` pass. The offscreen MoltenVK presenter remains the fallback. macOS OpenGL
is still not a presentation path (Avalonia has no macOS OpenGL control); `--gl-probe`
fails fast and points at `--vk-probe`. The macOS presentation matrix (windowed, resize,
fullscreen, 320x240 capture, 4K offscreen) is validated at 1x; the remaining macOS work
is the `PLAT-17` Retina 2x row, which the rented host's 1x-only display cannot exercise,
and `PLAT-05` (physical gamepad). Evidence:
[Compatibility.md](Compatibility.md) §10.4, [Vulkan.md](Vulkan.md),
[TestCorpus.md](TestCorpus.md) §1.1co and §1.1ct.

**2026-11-17, v1.12.0 macOS GPU release:** macOS arm64 renders through Vulkan/MoltenVK
on Metal. The v1.12.0 desktop shell used the offscreen presenter (since replaced by the
native surface above), reported `Vulkan (Metal)`, and played Wolfenstein 3D at
59.8-60.1 fps; all eight filters pass the Vulkan probe without fallback. The full suite
was **2,394/2,394**, CLI `selftest` and frontend `--smoke-test` passed, and the
native `.dmg`/`.pkg`/`.tar.gz` smoke-tested from both the extracted tarball and the
mounted DMG with matching SHA-256. The macOS audio live-switch fix passes all three audio
tests after outputs were made to share one OpenAL context per device. The build now runs
the net8.0 shader compiler on the installed .NET 9/10/11 runtime, so only the .NET 11 SDK
is required for builds. Release bundles are self-contained: the .NET 11 runtime is
embedded and no separate runtime install is required. Intel macOS support was dropped in
1.12.0; Apple Silicon is the only supported macOS target.
[KnownIssues.md](KnownIssues.md), [ReleaseNotes-1.12.0.md](ReleaseNotes-1.12.0.md).

**v1.12.0 release evidence:** five self-contained bundles and `SHA256SUMS.txt` are
published at <https://github.com/purelogiccode/5DO/releases/tag/v1.12.0>. Release run
<https://github.com/purelogiccode/5DO/actions/runs/44141799807> passed all five bundle
jobs and the publish job; every published SHA-256 entry verified locally after download
(win-x64 113.9 MB, win-arm64 108 MB, linux-x64 106.5 MB, linux-arm64 99.9 MB,
osx-arm64 117 MB). CI run
<https://github.com/purelogiccode/5DO/actions/runs/44144837632>, platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/44141793058>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/44141793084>, and CodeQL run
<https://github.com/purelogiccode/5DO/actions/runs/44141793190> passed; the macOS
bundle job verified the bundled Vulkan/MoltenVK runtime and self-contained apphosts.

**2026-11-17, REL-07/REL-09 (next release):** **Linux x64 and arm64 now have the full
bundle set.** `linux-packages.yml` builds `5do-x86_64.AppImage` and
`5do-aarch64.AppImage` with zsync information on their native runners, plus
`5do-x86_64.flatpak` and `5do-aarch64.flatpak` from the published apphosts. The manifest
(`packaging/linux/io.github.purelogiccode.FiveDO.yml`) repackages the self-contained
apphosts, disables stripping, and declares the network, X11/Wayland, PulseAudio, device,
home, `/media` + `/run/media`, and screen-saver permissions. CI installs each bundle and runs
`5do-cli selftest --json` inside the sandbox; the 2026-11-18 run
<https://github.com/purelogiccode/5DO/actions/runs/44324226502> built
`5do-x86_64.flatpak` and `5do-aarch64.flatpak` on their own architectures, installed them
with `flatpak install --user`, and passed the version check and the sandboxed selftest.
The runbook is in [LinuxDistribution.md](LinuxDistribution.md).

**2026-11-17, REL-04..REL-07:** **Linux packages and release signing are implemented and
wired into the release pipeline.** `packaging/linux/` now builds `.deb`/`.rpm` packages
with AppStream metadata, 256 px icons, translated desktop entries, and a self-contained
dependency list (the old `dotnet-runtime-11.0` dependency is gone), plus an x64 AppImage
with zsync update information. `sign-artifacts.sh` adds detached `.asc` signatures and a
published `5do-archive-keyring.gpg`. The packages are published as **GitHub release
assets**; users install them with `sudo apt install ./5do_<version>_amd64.deb` or
`sudo dnf install ./5do-<version>-1.x86_64.rpm`, and no package repository is hosted.
`build-apt-repo.sh`/`build-rpm-repo.sh` build signed `apt`/`dnf` trees for operators who
mirror the files; the path is validated on Debian 13, Ubuntu 22.04.1, Linux Mint 22.3,
and Fedora 45 (2026-11-17, [LinuxDistribution.md](LinuxDistribution.md) §5.1 and
[TestCorpus.md](TestCorpus.md) §1.1cn). GNOME Software 46.0 on Linux Mint 22.3 renders the
installed package with its icon and screenshots, and a real ISO keeps its ISO MIME type
(2026-11-18, [LinuxDistribution.md](LinuxDistribution.md) §5.2). `linux-packages.yml` runs
from `release.yml` and installs both the `.deb` and the `.rpm` in CI to verify the desktop
integration and that the packaged apphosts start; CI builds the unsigned path on every
push.
**Validated 2026-11-17** by CI run
<https://github.com/purelogiccode/5DO/actions/runs/44193278546>: native x86_64/aarch64
builds, desktop/MIME/AppStream validation, `.deb` and `.rpm` install tests (both
apphosts start), AppImage self-check, and checksums. The run is unsigned because
`LINUX_GPG_PRIVATE_KEY` is not configured; the signing path activates on the first
tagged run with the secret. The runbook, verification steps, and announcement channels
are in [LinuxDistribution.md](LinuxDistribution.md). Linux arm64 packages are validated
on hardware (2026-11-19); the AUR/AppImageHub/itch.io channel listings stay open as
`REL-08`..`REL-10`.

**2026-11-17, UX-34/UX-35:** **BIOS discovery and `5do-cli doctor` remove the two biggest
Linux support round-trips.** `bios discover` searches `FIVEDO_BIOS_DIR`, `<data>/bios`,
`bios` next to the executable, `~/BIOS`, and `<Documents>/BIOS`, and the first-run guide
offers the best image with a one-click **Use this BIOS** button. `doctor` reports the
session (including Wayland-only detection), data-folder write access, disk space,
OpenGL/Vulkan/OpenAL loading, evdev and optical devices, settings access, and BIOS
discovery, with `--json` and `--strict`. The Linux bundle now also carries its desktop,
MIME, AppStream, and icon files under `packaging/`, and the desktop entry has a
**Play in fullscreen** action. Suite: **2,401/2,401**; format clean; frontend smoke
passes. Evidence: `BiosDiscoveryTests` (4), `DoctorReportTests` (3),
[Installation.md](Installation.md), [Diagnostics.md](Diagnostics.md).

**2026-11-16, VID-19:** **The true 2× CEL high-resolution prototype is opt-in and tested.**
The new `--true-2x` machine option (Settings > Emulation > **True 2x CEL fields**, per-game
**TrueHighResolution**, and a save-state field) keeps the four-plane VRAM layout but writes
even output lines to planes 0/1 and odd output lines to planes 2/3, so arbitrary CELs gain
real vertical detail at 640x480. Packed and scaled 2D CELs expand to 2x2 blocks; bitmap and
SPORT content remains line-doubled. Jurassic Park Interactive's Raptor Maze renders the full
corridor and raptor encounter (38.41% of pixels differ from a 2x nearest upscale), while
Family Feud is a clean 2x scale (0.00% difference). Native hashes are unchanged
(`0xD5D6A993` at 63,000), the full suite passes (2,367 tests), and true 2× costs about 30%
more emulation time (177 fps versus 232 fps, two-run average), still more
than 3x real time. **The OpenGL 480-line line-parameter upload bug caused the Road Rash
bottom rainbow; it was fixed on 2026-11-19.** The true 2× option is now available for
every title; Jurassic Park Interactive and Family Feud remain the visually validated
references, and unvalidated titles may misrender bitmap/SPORT or framebuffer-read
content. The legacy presentation-only `--high-res` mode remains available. Remaining
production work is bitmap/SPORT sampling, framebuffer-read semantics, and a full-collection
sweep under VID-01. Evidence: `benchmarks/diff/vid19-true2x.json`, `artifacts/vid19`,
[TestCorpus.md](TestCorpus.md) 1.1cl, and
[HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1.

**2026-12-12, VID-20:** **True 2× is production-complete for bitmap, SPORT, wide-mode, and
framebuffer-read sampling.** A 384/512/640/1024-pixel VDL mode is now treated as a native
wide field: the CEL rasterizer stays at native coordinates, SPORT and CPU writes touch the
visible plane, and VDLP line-doubles the native line instead of producing a 1280-wide
left-half crop. Native-width modes keep the four-plane 2x path; plane 0 at a native address
is the even-column native view for CPU reads. The CLI reports `vdlMaxModulo`,
`vdlWideLines`, `sportOperations`, and `highResolutionVramReads` for true 2× runs. The
378-title corpus and 50-title panel were run paired native/true-2x; 378/378 native
frame/PC/audio hashes match the pre-change build, 336/378 titles are exact upscales or
high-res CEL detail, the 37 review rows are documented per title, and Jurassic Park's
63,000 hash `0xF67CF55B` is unchanged. True-2x frame hashes are identical on 377/378
titles between Linux and Windows x64; Olympic Soccer is the only timeout (native
completes). The mode remains opt-in. Evidence:
[TestCorpus.md](TestCorpus.md) 1.1di and [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1.

**2026-11-16, ACC-04:** **Jurassic Park Interactive now reaches in-park gameplay.**
The earlier stop on the Security Tracking map was input scripting, not CEL accounting or
rendering: the Operations console is a pointer interface, and the old script never moved
the pointer hand onto a guest or confirmed a destination. The new
`jurassic-park-raptor-maze.txt` selects Robert Muldoon, chooses the Rest Room, and starts
the **Raptor Maze** at 63,000 frames; the raptor encounter and **SECURITY BREACH** outcome
render at 65,000/65,500 and the map returns at 66,000. 5DO and OperaCore frame hashes
match at 40,000/42,000/57,000/62,000/63,000. The first observed visual divergence is the
65,000 checkpoint: the default FreeDO CEL model is ahead of the reference's static
corridor, while `--cel-timing opera` matches the reference hash `0xD5D6A993` exactly. ACC-04 closes as an
input-scripting fix plus a default-CEL-pacing residual (§4 of the plan); the row stays
`Playable` until the driving/Spitter paths are scripted and the default pacing is
resolved. Evidence: `artifacts/acc04`,
[TestCorpus.md](TestCorpus.md) 1.1ck, and
[DifferentialHarness.md](DifferentialHarness.md) §8.

**2026-11-15, v1.10.2 release:** **`SYS-24` is complete and the Windows OpenAL
runtime is fixed.** DiscJuggler `.cdi` and Nero `.nrg` images now open through the CLI,
File > Open Disc, and the game library. Two standalone readers, `CDISharp` and
`NRGSharp`, parse the trailing CDI descriptor and the NERO/NER5 chunk chain;
`CdiDiscImage` and `NrgDiscImage` normalize cooked 2048-byte, 2336-byte Mode 2, raw
2352-byte, and the 2353/2368/2448/2449-byte variants to the shared
`IDiscSource`/`ITrackedDiscSource` contract. Malformed images fail with typed errors.

Windows bundles now publish **`OpenAL32.dll`** beside `soft_oal.dll`. The publish target
previously copied only the NuGet package name, so Silk.NET loaded a system OpenAL build
and bug reports 69885-69891 failed with *The OpenAL context could not be made current*.
`package-bundle.ps1` and the bundle workflow reject an archive without the loader-named
runtime, and audio startup failures are logged with the failing path and ALC error
without being submitted as bug reports. The suite is **2,365 tests**; build, format,
and InspectCode are clean. Existing 1.9.x and 1.10.0/1.10.1 copies can copy `soft_oal.dll` to
`OpenAL32.dll` as a workaround.

**v1.10.2 release evidence:** the six bundles and `SHA256SUMS.txt` are published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.10.2>. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43776600683> passed all six bundle
jobs and the publish job; all six hashes verify, and the assets are copied into
`src/FiveDo.Frontend.Avalonia/bin/Release`. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43776600895> passed after a
transient win-x64 artifact-upload retry. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43778248201> deployed the Pages site
and wiki; `WhatsNew.html`, `ReleaseNotes-1.10.2.html`, and `wiki/Release-1.10.2` return
HTTP 200.

**2026-11-17, v1.11.0 release:** **Linux x64 is validated end to end and the
found defects are fixed.** On the bare-metal Linux Mint 22.3 host (Intel HD 4000, Mesa
25.2.8, 1920x1080 X11), hardware OpenGL 4.2 presents at 61 fps, Vulkan 1.2 presents
through X11 in the window probe (0 different pixels at 320x240) and the desktop shell
(no per-frame readback, resize supported), a 600 s real-device audio soak reports 0
dropped samples and 0 underruns, evdev gamepads drive the 3DO, display sleep is
inhibited while unpaused, and fullscreen/save/load/pause/screenshots/exit pass. The
release also adds the opt-in true 2x CEL path for Jurassic Park Interactive and Family
Feud and fixes the Linux gamepad ioctl encoding, the OpenAL PipeWire exit segfault, the
1x1 software/Vulkan screenshots, the noisy save-state version warning, and the macOS
Vulkan-to-OpenGL fallback. The suite is **2,393 tests**; build, format, and InspectCode
are clean.

**v1.11.0 release evidence:** the six bundles and `SHA256SUMS.txt` are published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.11.0>. Release run
<https://github.com/purelogiccode/5DO/actions/runs/44028488601> passed all six bundle
jobs and the publish job; all six hashes verify, and the assets are copied into
`src/FiveDo.Frontend.Avalonia/bin/Release`. CI run
<https://github.com/purelogiccode/5DO/actions/runs/44027199860>, docs run
<https://github.com/purelogiccode/5DO/actions/runs/44027199667>, platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/44027199636>, CodeQL, and Scorecard
all passed.

**2026-11-15 update:** **v1.10.1** adds RetroAchievements save-state progress
persistence, renames the desktop apphost to **`FiveDo`** (`FiveDo.exe` on Windows), and
cuts time to the first window with lazy audio, deferred BIOS/disc loading, background
cache loads, and ReadyToRun release bundles. Achievement hit counts, measured values,
delta/prior memory references, and active leaderboard attempts now live in a dedicated
`RetroAchievements` section of the `.tdos` save state and are restored only when the
game hash and every definition match; otherwise the runtime resets normally. The suite
is **2,344 tests**; build, format, and InspectCode are clean. The validation host reached
the first window in about **0.62 s** with the ReadyToRun bundle versus **1.09 s** with
the debug build. The shell also shows a localized **Loading game...** overlay until the
first visible frame, and the first Escape in a running fullscreen game now leaves
fullscreen and pauses in one step. See [WhatsNew.md](WhatsNew.md) and
[ReleaseNotes-1.10.1.md](ReleaseNotes-1.10.1.md).

**1.10.1 release update (2026-11-15):** **v1.10.1** is published on
[GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.10.1) as six
framework-dependent bundles (macOS as DMG) plus `SHA256SUMS.txt`. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43760004443> passed every required
job, including the six bundle smoke jobs. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43760492909> built and published the
bundles. Docs run <https://github.com/purelogiccode/5DO/actions/runs/43760004392>
deployed the Pages site and published the wiki. All six checksums verify; the assets are
copied into `src/FiveDo.Frontend.Avalonia/bin/Release`.

**1.10.0 update:** **v1.10.0** adds RetroAchievements as a managed in-tree feature.
The MIT rcheevos evaluation engine is ported to `FiveDo.Achievements`, 3DO disc hashing
is byte-identical to RAHasher 1.8.3 on real CHD images, and the desktop shell integrates
sign-in, game identification, achievements, hardcore rules, leaderboards, rich presence,
and OSD notifications. Achievement unlocks survive disconnects in a checksummed,
atomically written offline queue; hardcore mode blocks save-state loads, rewind, frame
advance, cheats, TAS/movie playback, input recording, and input tools while permitting
fast-forward and creating save states; casual-to-hardcore switches reset the game before
the hardcore session starts. Leaderboard entries are submitted only in hardcore, and
casual-only unlocks remain active in hardcore. The suite is **2,338 tests**; build,
format, and InspectCode are clean. Live login, patch, session, ping, hardcore-session,
and casual-award validation passed against the real server; leaderboard submission was
not exercised because the tested 3DO sets had no leaderboards. Hardcore credit is pending
RetroAchievements client approval. See [RetroAchievements.md](RetroAchievements.md) and
[RetroAchievementsCompliance.md](RetroAchievementsCompliance.md).

**1.10.0 release update (2026-11-15):** **v1.10.0** is published on
[GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.10.0) as six
framework-dependent bundles (macOS as DMG) plus `SHA256SUMS.txt`. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43735222579> passed every required
job. The docs workflow deployed the Pages site and wiki. All six checksums verify; the
assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`.

**2026-11-14 update:** **v1.9.1** is a localization and quality-of-life release. It adds
Brazilian Portuguese, French, Spanish, Italian, Japanese, Korean, and Simplified Chinese
to the English/German UI catalogs (`--locale`, `--list-locales`, Settings > General > UI
language), fixes switching the desktop back to English without a restart, and adds the
two-step Escape pause/quit shortcut. The full v1.9.0 feature set remains: external
metadata and media, physical optical-drive boot, Windows DirectInput/HID gamepads, the
controller preview, auto-crop, display-sleep inhibition, Lua input scripting, the input
timeline, and best-effort 4DO `.4dosav` import/export. The suite is **2,259 tests**;
build, format, and InspectCode are clean. SYS-21 and SYS-23 keep their `Done when` lines
open pending physical hardware evidence. See [Localization.md](Localization.md),
[Metadata.md](Metadata.md), [Tas.md](Tas.md) §8-9, [SaveStates.md](SaveStates.md) §9,
and [TestCorpus.md](TestCorpus.md) 1.1bw, 1.1bx, 1.1bz, and 1.1cd.

**Snapshot:** 2026-11-17, v1.11.0: Linux x64 is validated end to end on bare-metal hardware (hardware OpenGL 4.2, Vulkan X11 probe and desktop shell, 600 s real-device audio with 0 drops/underruns, evdev gamepads, display sleep, full acceptance, clean exit); the opt-in true 2× CEL path, Jurassic Park Interactive
reaches the in-park Raptor Maze and SECURITY BREACH outcome with a default-CEL-pacing
residual; CDI and NRG disc images, the Windows OpenAL bundle
fix, RetroAchievements with a managed rcheevos engine,
save-state hit persistence, durable offline unlocks, hardcore rules, leaderboards, rich
presence, and OSD notifications; the `FiveDo` desktop apphost; deferred startup work and
ReadyToRun release bundles; nine UI catalogs with reversible locale switching,
two-step Escape pause/quit, external metadata and media, physical optical-drive boot,
Windows DirectInput/HID gamepads, controller preview, auto-crop, display-sleep
inhibition, Lua input scripting, the input timeline, and 4DO state interop.
The underlying v1.8.0 snapshot remains: MMPX 2x and bicubic filters, wider aspect
presets, the .NET 11 / C# 15 toolchain, the CHD startup-stutter fix and dependency
refresh; the native platform runtime smoke, CD subcode, disc
conversion, focus/void/pixel-format work, the two Tier C gameplay-depth increments, and
the 1.6.0 compatibility-completion release; the TEST-07
audio-gating, scripted-input, and nightly
baseline update; the 1.5.0 GPU-HQx, video-clean VDLP, field-boundary, and
CD-parity update; the 1.4.0 cover-art, latency, unsigned-disc, exact-clock,
and differential-harness update; the TEST-07 oracle increment, the VID-12 latency update,
the PERF-02 AOT/trimming audit, the 1.3.0 field-handling update, the 1.2.2
performance/library update, the 1.2.1 arm64 packaging update, the 1.2.0
feature/accuracy update, the rewind-capture stall fix, SYS-12 SWI HLE, SYS-17
game-database expansion, SYS-08 clock validation, the third PERF-08 JIT pass, the ENG-02
interpreter hot-path increment, and the PERF-05 high-resolution VDLP copy: Direct3D 11,
startup release checks, the fuzz harness, per-edge overscan/void border, screenshot
gallery filters, FIQ/DMA/DSP telemetry, flat CHD/raw ISO support, and display-refresh
control. The earlier first full-collection sweep, performance, timing-option, BIOS,
NVRAM, rewind, cheat, TAS, disc-browser, input, OSD/quick-menu, library, CD-DA,
multi-disc, portable, PAL/NTSC, diagnostics, save-state, overscan, and fix-parity
passes are retained below. Road Rash's
100k-state race now measures
4.20 ms/frame total (p99 7.40 ms),
Debug core builds are optimized, and Auto presentation frame skip is the default.
**594 discs tested: 593 Loadable/Rendered, 1 Loadable/No video (known boot failure), 0 Not Loadable.**

**Corpus update (2026-11-08):** the current collection is **1,371 images → 414 unique
titles / 378 game test set**. Under the compatibility plan's binary beyond-title rule,
**375 of 378 games are Playable** — the full 147-title peer gap is verified, the
comparison has **0 `Behind` and 0 `Regression` rows**, and 5DO is a strict superset of
the **252-title peer union** (after the evidenced *Return Fire – Maps O' Death* data-disc
invalidation). The original **≥254** numeric target is exceeded. The two `Title-only`
rows and one `No video` row are non-retail test images (`Joypad Test v1.0`,
*Return Fire – Maps O' Death* data disc, and `LameNES Emulator`). Per-title BIOS, disc
hash, capture frame, screenshot, and failure reason live in
[`BeyondTitleEvidence.md`](BeyondTitleEvidence.md) and
`docs/data/beyond-title-results.csv`. The unique-title 5DO/4DO/Phoenix comparison is in
[`CompatibilityComparison.md`](CompatibilityComparison.md); the 594-disc legacy sweep
above remains the per-image baseline.

**1.6.0 release update (2026-11-08):** **v1.6.0** completes the compatibility plan on the
current corpus: **1,371 images / 414 unique titles / 378 game-test-set titles**, with
**375 Playable**, **0 `Behind`/`Regression`**, and a strict superset of the 252-title peer
union. The release publishes the authoritative 5DO/4DO/Phoenix matrix and the
beyond-title ledger, tightens CD poll reset, guest drive speed, SESSION INFO, TOC
Q-position, and volume-header readable-disc behavior, and moves the CD-ROM save-state
section to version 5. Settings and NVRAM persistence now fall back to a direct copy when
an atomic replace is denied, preserve newer-schema settings as
`settings.json.v<version>.bak`, and survive null/short `Players` arrays; the desktop adds
tooltip coverage and logs expected fallback paths. The suite is **2,061 tests**; build,
format, and InspectCode are clean; `verify-beyond-title-ledger.py` and
`generate-compat-comparison.py --check` pass; Road Rash boots for 600 frames in both the
compatible and accuracy profiles. The six framework-dependent bundles and
`SHA256SUMS.txt` are published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.6.0>. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42552318341> passed all six bundle
jobs and the publish job; CI run
<https://github.com/purelogiccode/5DO/actions/runs/42552303788> passed every required
job; docs run
<https://github.com/purelogiccode/5DO/actions/runs/42552303805> deployed Pages and the
wiki. All published checksums verify. See
[`WhatsNew.md`](WhatsNew.md) and [`ReleaseNotes-1.6.0.md`](ReleaseNotes-1.6.0.md).

**1.7.0 release update (2026-11-10):** **v1.7.0** publishes six bundles with macOS as a
drag-to-Applications DMG. The CD-ROM accepts Opera's 2449-byte wire size and packs Q
into the READ_DATA subcode block; the CD-ROM state section moves to v6 while v1-5 states
remain loadable. `disc convert` writes data-only ISO/BIN/CUE/flat CHD and verifies the
game ID, and CHD conversion no longer collides with a same-stem source BIN. The desktop
adds focus-loss pausing, selectable void patterns, and pointer input scripts; macOS
gains a native IOKit HID gamepad source. The suite is **2,124 tests**; build, format,
and InspectCode are clean. CI run
<https://github.com/purelogiccode/5DO/actions/runs/42877150967> passed every required
job, including the six bundle jobs and both native macOS DMG builds; native runtime
smoke run <https://github.com/purelogiccode/5DO/actions/runs/42876332881> passed macOS
x64/arm64, Linux arm64, and Windows arm64. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42878260384> published the six assets
at <https://github.com/purelogiccode/5DO/releases/tag/v1.7.0>; all published checksums
verify. See [`WhatsNew.md`](WhatsNew.md) and
[`ReleaseNotes-1.7.0.md`](ReleaseNotes-1.7.0.md).

**1.9.1 release update (2026-11-14):** **v1.9.1** publishes six framework-dependent
single-file bundles (macOS as DMG) and `SHA256SUMS.txt` at
<https://github.com/purelogiccode/5DO/releases/tag/v1.9.1>. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43565870407> passed every required
job: Windows/Linux/macOS build-test, the RID-agnostic lock check, format, benchmark
gates, trimmed CLI/frontend publishes, both NativeAOT apphosts, all six bundle jobs, and
the aggregate gate. The Windows build-test job was rerun once after an ILLink native
crash during the trimmed publish; the rerun passed. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43566963957> built and published all
six assets; every checksum verifies, and the assets are copied into
`src/FiveDo.Frontend.Avalonia/bin/Release`. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43565870395> deployed Pages and the
wiki. The suite is **2,259 tests**; build, format, and InspectCode are clean. See
[`WhatsNew.md`](WhatsNew.md) and [`ReleaseNotes-1.9.1.md`](ReleaseNotes-1.9.1.md).

**1.9.0 release update (2026-11-14):** **v1.9.0** publishes six framework-dependent
single-file bundles (macOS as DMG) and `SHA256SUMS.txt` at
<https://github.com/purelogiccode/5DO/releases/tag/v1.9.0>. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43558322127> passed every required
job: Windows/Linux/macOS build-test, the RID-agnostic lock check, format, benchmark
gates, trimmed CLI/frontend publishes, both NativeAOT apphosts, all six bundle jobs,
and the aggregate gate. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43558324543> built and published all
six assets; every checksum verifies, and the assets and internal macOS tarballs are
copied into `src/FiveDo.Frontend.Avalonia/bin/Release`. The suite is **2,252 tests**;
the three analysis-only `GameLibraryWindow` symbol errors were resolved with a type
alias in 1.9.1. Docs for `WhatsNew`, the 1.9.0 release notes,
and `wiki/Release-1.9.0` return HTTP 200. See
[`WhatsNew.md`](WhatsNew.md) and [`ReleaseNotes-1.9.0.md`](ReleaseNotes-1.9.0.md).

**1.8.0 release update (2026-11-11):** **v1.8.0** adds MMPX 2x and Catmull-Rom
bicubic filtering to OpenGL/GLES, Direct3D 11, Vulkan, and the CPU fallback, with opt-in
GPU parity coverage against `MmpxFilter` and `FrameScaler`. Settings > Video > Aspect
adds 5:4, 16:9, 16:10, and 21:9 presets. The repository moves to .NET SDK **11.0.100**,
`net11.0`, and **C# 15**, with DependencyInjection 11.0.0 and the SDK's implicit
ILLink.Tasks 11.0.0. The
release also fixes the invalid `global.json` pin, restores the reference MMPX luma
tie-breaks (including a triangle-tip regression test), and matches OpenGL's MMPX
finishing sampler to Direct3D 11/Vulkan. The suite is **2,158 tests**; build, format,
and InspectCode are clean. CI run
<https://github.com/purelogiccode/5DO/actions/runs/42958451196> passed every required
job; platform runtime run
<https://github.com/purelogiccode/5DO/actions/runs/42958451118> passed macOS
x64/arm64, Linux arm64, and Windows arm64. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42959751665> published six
framework-dependent bundles (macOS as DMG) and `SHA256SUMS.txt` at
<https://github.com/purelogiccode/5DO/releases/tag/v1.8.0>; all six checksums verify.
See [`WhatsNew.md`](WhatsNew.md) and
[`ReleaseNotes-1.8.0.md`](ReleaseNotes-1.8.0.md).

**1.7.1 release update (2026-11-10):** **v1.7.1** removes the desktop startup stutter
and audio underruns caused by the host disc prefetcher wrapping CHDSharp's own
read-ahead. CHD images now use the CHDSharp reader directly, and the remaining sector
prefetcher runs below normal priority and yields between read-ahead sectors. The
release also updates Avalonia to 12.1.6, System.CommandLine to 3.0.0, and
Microsoft.NET.Test.Sdk to 18.11.1. A 20-second desktop Road Rash run reports **0 audio
underruns** and no skipped frames. The suite is **2,126 tests**; build, format, and
InspectCode are clean. Fresh Windows/Linux/macOS x64/arm64 bundles are built from the
`v1.7.1` tag. The release run
<https://github.com/purelogiccode/5DO/actions/runs/42898378598> built and published all
six bundles; docs run
<https://github.com/purelogiccode/5DO/actions/runs/42897688864> deployed Pages and the
wiki. See [`WhatsNew.md`](WhatsNew.md) and
[`ReleaseNotes-1.7.1.md`](ReleaseNotes-1.7.1.md).

**Tier C gameplay-depth update (2026-11-09):** the first Tier C increment re-ran the
25 titles still graded `Playable` after Tier B with title-specific start and gameplay
scripts. Eight were promoted to `Good`: **Olympic Soccer** (full match to FULL-TIME),
**John Madden Football** (live football gameplay through 36,000 frames), **Crime
Patrol** and **Mad Dog II** (live-action lightgun scenes at 48,000), **Shootout at Old
Tucson** (lightgun scene with the ammo HUD), **Guardian War** (world-map gameplay
through 36,000 frames), **Hell - A Cyberpunk Thriller** (3D adventure gameplay at
44,000/48,000 frames), and **Slayer** (first-person dungeon gameplay at 80,000/90,000
frames). A fixed-script run withdrew the earlier PGA Tour 96 promotion; the Player List
stays put, so it remains `Playable`.
The CSV ledger moved to **101 rows: 84 `Good`, 17 `Playable`**. The 378-title playable
count stays **375** because Tier C changes the quality grade, not the binary
compatibility result. The 25-title baseline completed 25/25. See
[`TestCorpus.md`](TestCorpus.md) 1.1bm and [`CompatibilitySweep.md`](CompatibilitySweep.md)
4.3.

**Tier C second increment (2026-11-09):** input scripts now support pointer devices
(`@mouse`, `@lightgun`, `@arcadegun`, `@trackball`) with one-frame relative motion and
persistent buttons; `ScriptedPbusSource` applies them per configured port and the parser
has six new tests. Four more titles were promoted to `Good`: **Carrier - Fortress at
Sea** (trap menu to a live trap approach and WAVE OFF at 14,000 frames), **Family Feud**
(home questions and letter keyboard at 9,000/12,000), **Insect War** (first-person HUD
and WARNING state at 58,000/62,000), and **N. O. B.** (VITALITY HUD gameplay at 9,000).
At that point the ledger was **101 rows: 88 `Good`, 13 `Playable`**; seven of the
remaining rows were media/reference/add-on discs, and six were game leads (BladeForce,
DeathKeep, Jurassic Park, Kingdom, Off-world Interceptor, PGA Tour 96). Differential
triage closed the three
suspected core defects as content/script limits: DeathKeep and Kingdom show the same
black screen/title screen on OperaCore, and BladeForce reaches the same Main Options
menu on both engines. The quality ledger gate (`tools/verify-playability-grades.py` and
`compat-baseline.yml`) now fails on a `Good` -> `Playable` drop. The suite is **2,068
tests**; build, format, and InspectCode are clean. See [`TestCorpus.md`](TestCorpus.md)
1.1bo and [`CliReference.md`](CliReference.md#input-and-automation-options).

**P0 quality closure (2026-11-09):** the remaining menu/cutscene leads were converted
into mission, terminal, and round evidence. **BladeForce** now types a name, selects
START GAME, and reaches the Supply Depot first-person mission at 70,000/80,000/90,000
frames. **Off-world Interceptor** launches its first mission from the loadout at 12,000
frames. **PGA Tour 96** reaches Hole 1 at 64,000 frames. **Jurassic Park Interactive**
opens the Security Systems / Security Tracking terminal, and **Alone in the Dark** adds
room exploration plus the Actions menu (`Fight`/`Open/Search`/`Close`/`Push`). The three
promotions move the ledger to **101 rows: 91 `Good`, 10 `Playable`**. AUD-01's
10-minute real-time soak passes on Windows with both the null and real OpenAL devices
and on the Linux VM with the null driver: 0 dropped samples and 0 underruns on all three
runs. The Linux VM has no PCM endpoint, so a Linux real-device soak remains a hardware
limitation. Road Rash's full 5.5-mile race is still open; a fresh 150,000-frame autopilot
run ends with the rider off the bike. See [`TestCorpus.md`](TestCorpus.md) 1.1bp and
[`Audio.md`](Audio.md) §9.

**Platform and feature update (2026-11-10):** native runtime smoke now passes on
macOS x64 (`macos-15-intel`), macOS arm64 (`macos-latest`), Linux arm64
(`ubuntu-24.04-arm`), and Windows arm64 (`windows-11-arm`): each target runs the CLI
`selftest` and the frontend `--smoke-test` (`FRONTEND SMOKE OK 1.6.0`). Run
<https://github.com/purelogiccode/5DO/actions/runs/42770783778> passed all four jobs,
closing PLAT-03/PLAT-04. The CD-ROM wire size now accepts Opera's 2449-byte maximum,
so a 2352-byte digital-audio block plus 96-byte subcode is valid; READ_DATA exposes
the Q subchannel and the FZ-10 BIOS CD player lists the A&M Music Sampler's first
track (transport playback remains a documented BIOS limit). `disc convert` writes
ISO/BIN/CUE/flat CHD and verifies the game ID; Lemmings (USA) round-trips with
`discHash 0be38b22987b40b5d48f70a167656049` and a 600-frame hash of `675291253`.
The desktop adds opt-in focus-loss pausing with input release, selectable void
patterns (solid/checker/grid/scanline), and 0RGB1555/RGB565/XRGB8888 frame conversion
helpers. The suite is **2,119 tests**; build, format, and InspectCode are clean. See
[`TestCorpus.md`](TestCorpus.md) 1.1br/1.1bs, [`Compatibility.md`](Compatibility.md)
§10.3, and [`KnownIssues.md`](KnownIssues.md).

**1.5.0 release update (2026-11-08):** **v1.5.0** moves HQx 2x/3x/4x to shared
rule-table GPU passes in OpenGL/GLES, Direct3D 11, and Vulkan, with the CPU filter kept
as the reference oracle. The 3DO background is now 24-bit end to end, a zero VDL
display-list word is a stop, `RunFrame` ends on the reference field boundary, and CD
poll/FIQ/READ_DATA behavior is closer to Opera. The 50-title panel is **50/50 frame
hashes at 60/120/300 with 0 errors**: the same-frame instruction delta is 11-20 at
frame 60 and 23-2,223 at frame 120, and the remaining behavioral divergence is CD
command cadence. The command-50 boot handoff fell from +207,707 cycles / +86,511
instructions to -818 / -376. The suite is **2,033 tests**; build, format, and
InspectCode are clean. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42445302517> passed all six bundle
jobs and the publish job; CI run
<https://github.com/purelogiccode/5DO/actions/runs/42445297515> passed every required
job. The six bundles and `SHA256SUMS.txt` are attached at
<https://github.com/purelogiccode/5DO/releases/tag/v1.5.0>, all checksums verify, and
local copies are kept in `src/FiveDo.Frontend.Avalonia/bin/Release`. See
[`WhatsNew.md`](WhatsNew.md), [`ReleaseNotes-1.5.0.md`](ReleaseNotes-1.5.0.md), and
[`DifferentialHarness.md`](DifferentialHarness.md).

**TEST-07 audio and scripted-input update (2026-11-08):** the differential harness now
gates the cumulative audio hash when both engines have produced the same sample count.
The 50-title panel matches **150/150 audio fields** at frames 60/120/300, so all 50
titles match video, samples, and audio at the panel checkpoints. The one measured
long-run limit is the reference clock: 5DO follows the exact `60000/1001` NTSC rate
(59.940059940 Hz), while OperaCore's 16.16 constant is `3,928,227/65,536`
(59.939987183 Hz), **1.214 ppm lower**. On Lemmings the sample counts match through
1,000 frames, then the reference is **+1 at 2,000** and **+2 at 3,000** frames
(2.68 predicted); the harness labels that as an alignment state instead of a waveform
divergence. A difference at an aligned count is still a hard failure. Scripted input is
wired into both engines: the five-title, 900-frame `samples5-input` panel matches
**5/5 frame hashes at 60/300/600**, the generic menu script changes guest output at
600/900, and the no-input control confirms the matches are not from an ignored script.
The nightly workflow now runs the showcase fresh, uploads `report.html`, and fails only
when a 5DO field changes against the checked-in baseline. The suite is **2,048 tests**;
build, format, and InspectCode are clean. See
[`DifferentialHarness.md`](DifferentialHarness.md) §4.1/§4.2/§6 and
[`TestCorpus.md`](TestCorpus.md) 1.1bd.

**CORE-04 CD register and metadata parity update (2026-11-08):** the debug reference core
now records every CD command byte, poll write/read, status read, and data read with
cycle and PC, and the harness writes matched `fivedo.cdreg.txt`/`opera.cdreg.txt` traces
with `--cd-register-trace`. On 20th Century Video Almanac the two engines' command
packets, status bytes, and 2048-byte sector data are identical through command 105, the
last command before the sequence divergence; the remaining difference is guest sleep
time, not the CD register contract. The trace exposed and fixed the XBUS 2x status bit
(`MEI_CDROM_DOUBLE_SPEED` is `0x80`, and the drive starts at double speed), the guest
speed cap in `cdrom_effective_speed`, the readable-disc limit (3DO volume header
`volume_block_count`, not the physical image size), and the TOC Q-position bit plus the
8-byte READ_SESSION_INFO payload. The confirmation panel
(`test110-panel50-metadata`, 50 titles, 300 frames) captures **50/50 with 0 errors**,
**0 frame-hash divergences**, **150/150 aligned audio fields**, **39 phase-only**
titles, and the same **11 CD-only first behavioral divergences** at f=300. The CD-ROM
save-state section is version 5. The suite is **2,048 tests**; build and format are
clean. See [`TestCorpus.md`](TestCorpus.md) 1.1bf and
[`PortingNotes.md`](PortingNotes.md) 12.19.

**1.4.0 release update (2026-11-07):** **v1.4.0** adds online cover art (473 unique
WebP covers, 645/653 game IDs mapped), VID-12 run-ahead/frame-delay/VRR/audio-sync
controls, SYS-06 unsigned-disc support, the exact 60000/1001 NTSC field clock and rational
VDL accumulator, VDLP blanking/background fixes, and the live OpenAL device-switching and
test-tone fixes. The suite is **1,905 tests**; build, format, and InspectCode are clean.
The 50-title differential panel remains the current accuracy evidence: 32/50 titles match
every frame hash at 60/120/300, every sample delta is within 9, and Space Ace,
Wolfenstein 3D, Alone in the Dark, and Lemmings match Opera at 3,000 frames while Road
Rash still diverges. See [`WhatsNew.md`](WhatsNew.md),
[`ReleaseNotes-1.4.0.md`](ReleaseNotes-1.4.0.md), [`DifferentialHarness.md`](DifferentialHarness.md),
and [`CoverArt.md`](CoverArt.md).

**Post-1.4.0 differential update (2026-11-07):** the 50-title panel is now
**video-clean**: **50/50 titles match every frame hash** at frames 60/120/300 (up
from 32/50), with **0 errors** in `test55-panel50-first-sector`. **48/50 first PC
divergences instruction-align to Opera frame 59** and **2/50 to frame 119** (the
f=60 checkpoint itself matched on those two), at a residual of only -55..-415
instructions (same-frame delta ~89,000). The
fixes are a 24-bit VDL background (the old 5-bit narrowing rendered near-black as
pure black) and treating a zero VDL display-list word as a stop that retains the
previous bitmap, matching `opera_vdlp.c`. The only remaining behavioral
divergence is CD command cadence: 36 titles first differ by 1-2 commands at
frame 120 (in-flight at the checkpoint) and 13 at frame 300 (seven FMV titles at
+3/+4, six at -1/-2). The 5-title panel matches **5/5** video at 300 frames; at
3,000 frames Alone, Lemmings, Space Ace, and Wolfenstein match and Road Rash
still diverges. The harness now records `pcPhaseFrame`/`pcPhaseInstructionDelta`
and per-command PC/retired-instruction stamps. Those stamps showed the earlier
command-50 handoff was **+207,707 cycles / +86,511 instructions** of extra guest
work; matching the oracle's first-sector READ_DATA status publication reduced it
to **-818 / -376**, and the f=300 command-104 cycle delta fell from **+324,027**
to **+111,990**. READ_DATA deadlines now accumulate from the previous deadline
instead of re-basing to `now`. The residual universal frame-60 one-field phase is
separate from that handoff and remains open. The harness also stages ISOs
atomically, retries a transient CHD read once, and reports a per-title capture
failure as an `Error` instead of aborting the run. The suite is **1,922 tests**;
build, format, and InspectCode are clean. See
[`DifferentialHarness.md`](DifferentialHarness.md) and
[`TestCorpus.md`](TestCorpus.md) 1.1az.

**CD cadence triage (2026-11-07):** the harness now classifies every final CD
transcript and reports the largest cumulative cycle-delta step with its
command-issue PC and retired-instruction jump (`cdCadence`, plus a `CD cadence`
column in the reports). The 50-title panel resolves to **39 identical command
streams, 8 prefix-only, and 3 one-command READ_ID poll shifts** (Chiki Chiki,
Dragon's Lair, Virtual Horror). **24/50 titles have a significant step and all 24
issue the step command from the same PC on both engines** (17 at 60-100k cycles,
six at 20-60k, one >=100k). The fresh five-title run confirms Alone 361/361
(`+379` cycles at the last command), Road Rash 395/395 (`+468`), Wolfenstein
341/341 (`-345`), Lemmings 109/105 with one `+22,834` step at command 51
(`+8,242` instructions), and Space Ace 168/168 with one `+80,567` step at
command 164 (`+32,330` instructions). The residual count difference is guest
wait-loop cadence, not a divergent CD command table. The new `--cd-register-trace`
shows **no CD register access during the 237,794-cycle Space Ace wait or the
2.17M-cycle Lemmings wait**, so the guest is waiting on a non-CD source
(timer/VBlank); this moves the next measurement to CORE-07. The suite is
**1,922 tests**. See [`DifferentialHarness.md`](DifferentialHarness.md) 8 and
[`TestCorpus.md`](TestCorpus.md) 1.1bb.

**Frame-boundary parity (2026-11-07):** the universal frame-60 PC/CPSR phase had
two causes. The harness finalized each Opera checkpoint at the next video
callback, so ARM/CD state belonged to the following field while the audio hash
was already correct; the harness now captures ARM/CD state in the checkpoint's
own callback. `FiveDoMachine.RunFrame` also stopped on the rounded
208,541-cycle budget while Opera stops on the 263-line scanline boundary, so the
discarded last-batch overshoot accumulated about 3.3 instructions per field;
`RunFrame` now ends on `Quartz.VdlFieldIndex`. On the 50-title confirmation
panel the same-frame retired-instruction delta is **11-20** at f=60 (average
15.3) and **23-2,223** at f=120, with **50/50 frame hashes** and **0 errors**.
The CD count matches on **50/50 titles at f=60 and f=120** (down from 36 first
divergences at f=120), and the first behavioral divergence moved to **11 titles
at f=300** (8 count, 3 sequence); the other 39 titles are phase-only. This
supersedes the "5DO frame 60 aligns with Opera frame 59" interpretation. The
3,000-frame showcase keeps **4/5 video matches** (Road Rash is the only
frame-hash divergence) with CD counts Lemmings 365/352, Gex 548/547, Road Rash
851/836, Wolfenstein 862/861, and Alone 932/932. The suite is **1,923 tests**.
See [`DifferentialHarness.md`](DifferentialHarness.md) 8 and
[`TestCorpus.md`](TestCorpus.md) 1.1bc.

Release workflow
<https://github.com/purelogiccode/5DO/actions/runs/42399055155> passed all six bundle
jobs and published six versioned archives plus `SHA256SUMS.txt`; all six checksums verify.
CI run <https://github.com/purelogiccode/5DO/actions/runs/42398646569> passed every
required job, including the six bundle builds, NativeAOT CLI/frontend, format, tests, and
benchmark gates. The release is published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.4.0>. Local bundles are kept under
`src/FiveDo.Frontend.Avalonia/bin/Release`.

**TEST-07 exact-clock and 50-title panel update (2026-11-06):** the earlier claim that the frame-60 CPSR difference was the FIQ-disable bit was wrong: `0x600000d3` and `0x800000d3` differ in the N/Z/C condition flags. The real defect was the field clock. 5DO now runs NTSC at the exact 60000/1001 field rate (208,541 cycles at 12.5 MHz) and uses a rational VDL accumulator, removing both the 1 ms/60-field drift and the per-batch 8.24 rounding that ran the scanline clock ~0.09% fast. Sample counts now track Opera within 1-8 samples at 300 frames (all 50 panel titles are within 9 at frame 300), and **32/50 titles match every frame hash** at frames 60/120/300. The 50-title panel captured 50/50 with 0 errors; CD counts match 49/50 at frame 60. The absolute instruction count carries a fixed ~89,000 startup offset, but the per-frame retirement rate matches within 0.1% on 4/5 titles, so PC/CPSR is a phase sample rather than a cycle-model gap. The new CD cycle stamps localize the remaining CD cadence difference. At 3,000 frames Alone, Lemmings, Space Ace, and Wolfenstein match Opera's hash; Road Rash still diverges. The suite is now **1,905 tests**. See [`DifferentialHarness.md`](DifferentialHarness.md) and [`TestCorpus.md`](TestCorpus.md) 1.1ax.
**TEST-07 oracle increment (2026-11-06, superseded by the exact-clock update above; the FIQ-bit and 59.94/60 Hz statements below are incorrect):** the differential harness now applies a
fixed seed to both engines (`--seed`, default 1488), compares ARM CPSR and CD
command counts/opcode hashes, and reports the **first divergence** in the console,
JSON, and Markdown. Two consecutive runs of the new five-title
`benchmarks/diff/samples5.json` panel produced identical checkpoint arrays for both
engines. The first divergence is the ARM PC at frame 60 on all five titles;
Lemmings' CD commands match 9/9 at frame 60 and 50/50 at frame 120, then 108/105 at
frame 300, and its CPSR differs at frame 60 by the FIQ-disable bit. The cumulative
audio hash is recorded but not gated because the 59.94/60 Hz field-rate offset
leaves a systematic sample-count delta. The `panel` command generated
`benchmarks/diff/panel50.json` (50 evenly spaced titles from the 594-disc
manifest). A 3,000-frame follow-up separates PC drift from visible divergence:
Lemmings matches the frame hash at every checkpoint, while Road Rash and Space
Ace show different animation frames/scenes and no ±60-frame hash match. The full
CD command sequence localizes the first command divergence to READ_DATA (`0x10`)
versus READ_ID (`0x83`) transitions, giving CORE-04 a concrete next target. The
suite is **1,881 tests**. See
[`DifferentialHarness.md`](DifferentialHarness.md) 8 and
[`TestCorpus.md`](TestCorpus.md) 1.1aw.

**Performance increment (2026-11-05):** the default rewind history no longer stalls the
emulation thread. Keyframe capture on Lemmings fell from **139.3 ms** to **7.4-9.2 ms**
(one 14.1 ms outlier), per-1,200-frame allocations fell from ~1.5 GB to 16 MB with no
gen0/gen2 collections, and the frame loop measured p50 **1.34 ms** / p99 **6.85 ms** /
max **14.76 ms** with the mailbox and rewind active. The memory save-state section
(version 4) now stores only the live RAM/VRAM range, cutting a stock-layout uncompressed
state from ~26 MB to ~10 MB, and the frontend requests the host-side prefetch cache
for uncompressed images (CHD uses CHDSharp's own hunk read-ahead).
See [`Performance.md`](Performance.md) 8.5. The suite is **1,866 tests**.

**CPU and high-res increment (2026-11-06):** the third PERF-08 pass gives compiled blocks a
shared PC/CPSR/cycle/instruction context, compiles register-specified shifts, and replaces
the compile-hit dictionary with a direct-mapped table. Lemmings improved from 1.60-1.66 to
**1.23-1.37 ms/frame** (about 20% faster than the old JIT) but is still ~1.25x slower than
the 1.00-1.02 ms/frame interpreter, so the interpreter remains the default; the synthetic
loop is 0.89-0.99 ms/frame versus 1.20-1.30 for the interpreter. The second pass had replaced
per-instruction JIT verification with exact RAM-write block invalidation and fixed compiled
R15 operands. ENG-02 added direct RAM/ROM instruction fetch, inline LSL#0/rotated-immediate
operand paths, a flag-preserving ALU dispatch, and population-count LDM/STM iteration; an
interleaved A/B measured synthetic **1.58→1.33 ms/frame** and Lemmings **1.43→1.13 ms/frame**
with unchanged hashes. PERF-05 now reads the raw VRAM word span for high-resolution scanline
DMA, cutting Lemmings high-res from **2.42-2.47** to **1.30-1.43 ms/frame** (about 1.8x) with
an identical high-res hash. See [`Performance.md`](Performance.md) 8.4 and 8.6.

**Latency and AOT increment (2026-11-06):** VID-12 adds 0-2 frame run-ahead, 0-8 frame
presentation delay, VRR-friendly compositor presentation, a -250..250 ms audio sync offset
(expanded to -512..512 ms in 1.27.0),
per-game profile fields, and software input-latency telemetry. Run-ahead uses a reusable
uncompressed `MachineStateSnapshot`; `bench --latency` measures a 9,348,438-byte snapshot,
~3.6-3.9 ms capture, and ~1.6-2.0 ms restore. AOT CLI/frontend win-x64 builds start, render,
play audio, and pass smoke tests; the AOT frontend booted Lemmings with run-ahead 1, frame
delay 1, VRR, and audio sync 40 ms. PERF-02 is complete; VID-12 and SYS-12 are marked done.
Full optical input-to-photon measurement and real adaptive-sync hardware confirmation remain
documented validation caveats. See [`Performance.md`](Performance.md) 8.7 and
[`Trimming.md`](Trimming.md).

**Release status (2026-11-02):** **v1.0.0 is released** as a documented-compatibility
release. The version is bumped, the source is tagged `v1.0.0`, and one unified bundle
per system (Windows, Linux, macOS x64) plus checksums is attached to the
[GitHub release](https://github.com/purelogiccode/5DO/releases/tag/v1.0.0). Linux x64
validation passed on Linux Mint 22.3: the full test suite
(**1,473/1,473**), `selftest`, `bench`, a 3,000-frame Wolfenstein boot, non-silent
audio, and the frontend `--smoke-test`. The GL probe timed out under the VM's
llvmpipe/SSH session, so Linux GPU presentation is a **preview/best-effort** limitation.
Legal/attribution sign-off is recorded under the FreeDO modified GNU LGPL as free,
open-source donationware (non-commercial; voluntary donations only). M13 loadability is
complete; M13.5/M13.6 visual/high-resolution review and M14 high-resolution CEL research
are **post-1.0**.

**Field-handling update (2026-11-06):** **v1.3.0** was the previous release,
published at <https://github.com/purelogiccode/5DO/releases/tag/v1.3.0>. It adds
`InterlaceProcessor` with auto 480i detection, bob, weave, and blend modes; per-game and
`--deinterlace` selection; interlace-aware viewport geometry; screenshot/GIF capture of
the presented frame; and `run --json` mode/detection fields. The suite is **1,866 tests**.
Bob-vs-auto hashes match on five local titles (3,000 frames for Road Rash, Space Ace, and
Alone in the Dark; 300 for Wolfenstein 3D and Lemmings), forced weave produces a 320x480
frame, and high-resolution output remains 640x480. The CLI and core default to bob; the
desktop defaults to auto. No local title is confirmed 480i, so synthetic complementary
field tests are the current 480i evidence.

Release workflow <https://github.com/purelogiccode/5DO/actions/runs/42235476257> passed
all six bundle jobs and published six versioned archives plus `SHA256SUMS.txt`; the docs
workflow <https://github.com/purelogiccode/5DO/actions/runs/42235456021> deployed the
Pages site and wiki. All release checksums verify. Local bundles and an archive of every
historical release asset are kept under
`src/FiveDo.Frontend.Avalonia/bin/Release`.

**Performance and library update (2026-11-06):** **v1.2.2** was the previous release,
published at <https://github.com/purelogiccode/5DO/releases/tag/v1.2.2>. It adds the
interpreter, high-resolution VDLP, and rewind performance work; the opt-in managed JIT;
the expanded game database and library health/DAT verification; eight Opera memory
layouts; eight PBUS ports; opt-in Portfolio OS SWI HLE; and audio-only CHD cataloging.
The suite is **1,815 tests**. Release workflow
<https://github.com/purelogiccode/5DO/actions/runs/42169040644> passed all six bundle
jobs and published six versioned archives plus `SHA256SUMS.txt`; all six checksums
verify. The docs workflow deployed the Pages site and published the wiki. A post-1.2.1
audit fixed eight bugs: the JIT register-shift PC delta, stale ROM-bank and soft-reset
blocks, FIQ entry telemetry, the prefetch track-sector length, legacy PBUS slots 7-8,
the pointer-exit port bound, and the ARM clock range.

**Arm64 packaging update (2026-11-03):** **v1.2.1** was the arm64 packaging release,
published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.2.1>. It added
framework-dependent Windows arm64, Linux arm64, and macOS arm64 bundles alongside the
x64 bundles, for six versioned archives plus `SHA256SUMS.txt`. CI verifies each arm64
apphost's PE/ELF/Mach-O machine type; the x64 bundles keep their runtime smoke tests.
No emulator behavior changed. Release workflow
<https://github.com/purelogiccode/5DO/actions/runs/41583317988> passed all six bundle
jobs; every checksum was verified after publication.

**Feature update (2026-11-03):** **v1.2.0** added the optional
Windows Direct3D 11 presenter, startup GitHub release checks, deterministic fuzzing,
per-edge overscan/void border, screenshot gallery filters/compare/export, display-refresh
control, flat 2048-byte CHD and raw `.iso` detection, FIQ request-to-vector latency
telemetry, DSP per-tick statistics, and the CLIO/DIPIR/FIFO/MCTL/XBUS audit fixes. The
1.2.0 suite was **1,597/1,597** passing. WebAssembly/browser, Android/iOS, and Raspberry Pi
were removed from the roadmap; desktop Windows/Linux/macOS remain supported. The three
versioned bundles and `SHA256SUMS.txt` are attached to the release; every checksum was
verified after publication.

**Maintenance update (2026-11-02):** **v1.1.0** remains available at
<https://github.com/purelogiccode/5DO/releases/tag/v1.1.0>. It adds game
library deduplication by 3DO game ID, moves the OpenAL license text to
`docs/OpenAL-Soft-COPYING.txt`, removes the frame/PC/cycle counter from the desktop
status bar, and completes the Serilog catch-block coverage and launch-statistics
wiring. The 1.1.0 suite was **1,597/1,597** passing. The bundle layout is unchanged:
framework-dependent single-file apphosts, no bundled .NET runtime, no PDB/XML files.

**Latest work (2026-11-05):** Settings > Paths now edits game library folders directly
(type or paste a path, Browse, or Remove), and the scanner indexes cover images once per
folder instead of probing every cover extension for every disc. Cover art now decodes on
bounded background tasks, so the non-virtualizing grid does not block the list. On the local
2,732-image collection the cached listing fell from 2.8 s to 0.33 s, and a cold listing shows
all entries in 17 ms before background metadata hashing. The library now reports both counts
(for example `653 games · 1,366 images`) because discs are identified by the 4DO game ID
(MD5 of the first two data sectors); **Settings > Paths > Show duplicate disc images** lists
every renamed or GoodTools/Redump/No-Intro copy. PERF-08 added an opt-in managed IL JIT (`--cpu-backend jit`) for hot data-processing, load/store, and branch blocks. A third pass shares a PC/CPSR/cycle context across blocks, compiles register-specified shifts, and uses a direct-mapped compile-hit cache. It is bit-identical on the test corpus and a 500-frame CLI A/B matches Road Rash, Powers Kingdom, and Lemmings hashes/instructions/cycles, but Lemmings boot improved only to 1.23-1.37 ms/frame and is still ~1.25x slower than the interpreter, so PERF-08 remains Partial and the interpreter remains the default. SYS-17 expanded the game database from 518 to 653
records and added `gamedb stats|scan|export|merge`, `docs/GameDatabase.md`, and a
filename parser for Redump/GoodTools/No-Intro layouts. The schema now carries revision,
disc number, BIOS/BIOS2, fix mode, input devices, NVRAM, and cheat fields; fix, BIOS, and
input values are consumed at runtime. `gamedb stats --folder "J:\Panasonic 3DO"` reports
1,366 readable images, 653 unique IDs, and 100% metadata coverage with no errors
(the three exceptions are audio-only `[CD-Audio]` CHDs). SYS-08 added the five-title
0.5x-1x-2x-4x A/B in `Performance.md` §8.3 and kept the stock 12.5 MHz default; every
non-stock clock changed guest behavior. The suite is **1,866 tests**.

**SYS-12 (2026-11-04):** Portfolio OS SWI HLE is available behind `--swi-hle`,
Settings > Emulation, and per-game profiles. It handles Opera's 14 fixed-point math SWIs
on the host, records the option in save-state Options v9, and reports per-comment
coverage with `--swi-comments`. The host routines match `opera_fixedpoint_math.c`; a
real-BIOS 4x4 benchmark cuts 847,860 guest steps to 24,578. HLE is an opt-in performance
mode and skips the guest handler's cycles/register clobbers, so some titles change
behavior. Default-off hashes are unchanged. Input devices also support eight PBUS ports:
ports 7-8 use the Opera daisy chain, `--active-devices`/Settings caps the polled ports at
0-8, and the MADAM PBUS buffer matches Opera's 256 bytes (state section v4). The
hide-lightgun-crosshair option is also available.

**SYS-07 (2026-11-04):** all eight Opera DRAM/VRAM layouts
(2/4/8/14/15 MB DRAM and 1/2 MB VRAM) are selectable behind `--memory`, Settings > Emulation >
Memory, per-game profiles, CLI JSON, and save states. VRAM is decoded directly above
DRAM, VDLP/SPORT/CEL use the live layout, and MADAM RED SYSBITS reports the capacity to
the BIOS. A homebrew probe ROM uses 4 MB DRAM + 2 MB VRAM; retail titles remain on the
stock 2 MB/1 MB default because Opera documents expanded memory as homebrew-only. The
CPU-clock matrix (0.5x-4x) and `bench --cpu-clock`/`--memory` were also added; the suite
is now **1,866 tests**. See [`TestCorpus.md`](TestCorpus.md) 1.1al, 1.1an, 1.1ao, 1.1aq, 1.1ar, 1.1as, 1.1at, and
[`Performance.md`](Performance.md) 8.1.

**Latest work (2026-11-02):** the CLI and desktop shell check the public GitHub release
feed at startup (cached, opt-out) and offer the download page; `5do update` exposes the
same check. The optional `FiveDo.Video.Direct3D` Windows backend adds a FL11_0
two-stage presenter, runtime HLSL, a DXGI flip-model child swapchain,
`--gl-backend d3d11`, Settings selection, and `--d3d-probe`/`--d3d-window-probe`.
320x240 Accurate matches the CPU oracle (0 different pixels); 4K sharp-bilinear
measures present p99 0.23 ms and GPU p99 0.07 ms. OpenGL remains the default.

The 2026-11-02 hardening pass added `tools/FiveDo.Fuzz` (state, disc, CUE, Opera-FS,
CD command-stream, and ARM60 targets plus a nightly workflow), per-edge overscan and
per-game crop profiles with a configurable void border, and screenshot gallery filters,
side-by-side compare, export, and settings sidecars. The same pass added FIQ
request-to-vector latency telemetry and `--fiq-trace` request/entry lines, closed the
CLIO output-FIFO/DIPIR/MADAM-MCTL/XBUS poll audit gaps, and exposed DSP per-tick
statistics in `run --json`. The 1.2.0 suite was **1,597 tests**.

SYS-01 and AUD-05 now expose multi-track CUE/CHD tables and CD-DA: `ITrackedDiscSource`
carries native 2048/2336/2352-byte sectors, `CueDiscImage` handles multi-file/multi-track
`INDEX`/`PREGAP`/`POSTGAP` layouts, `ChdDiscImage` exposes audio tracks, and
`CdromDevice` implements multi-track READ TOC/lead-out, READ SUB-Q, MODE SET/SENSE,
PLAY_AUDIO position tracking, 2352-byte digital-audio reads, and guest inject. CD-DA is
mixed into the 44.1 kHz DSP output with persisted volume/mute; CD state v4 stores the
mode, audio position, volume, and mute. `disc tracks` reports every track, and SYS-02
adds an M3U/M3U8 playlist, playlist editor, drag-and-drop import, File > Swap Disc/F3,
guest-eject ODE auto-advance, and `run --playlist/--swap-at/--swap-disc`. SYS-03 adds
NTSC/PAL1/PAL2 timing: PAL runs at 50 Hz with 288 visible lines, a 312-line field, and
region-aware VDLP/machine timing. Battle Chess Europe renders correctly at 320x288.
Per-game region overrides and state-driven region switching are supported. CORE-04 now
returns illegal-request statuses for unsupported/unknown CD commands, implements the
guest RESET command, exposes `CdromCommandTranscript`/`run --cd-transcript`, and
read-aheads native audio sectors in the disc prefetch cache.
FND-02 is complete with settings schema v2, legacy normalization, malformed-file backup,
per-game profiles, and `settings validate|migrate`. UX-15 adds portable mode:
`portable.flag`, `--portable`, `FIVEDO_DATA_DIR`, and named profiles redirect settings,
NVRAM, cheats, library state, and logs; `InstanceLock` prevents two desktop processes
from writing the same directory. **F2** toggles the frame/lag/skip and selected-player
input overlay. AUD-01 adds OpenAL device selection and a 20-500 ms buffer target with
live output recreation; `audio devices` lists playback devices. FND-08/UX-17 add
`diagnostics bundle` and **Help > Save Diagnostics Bundle...** with path/account
scrubbing. Save-state format v3 now declares feature flags and a section table, keeps
v1/v2 readable, records the live region, and supports warn/reject unknown sections.
Remaining disc work is known-title
CD-DA evidence and a real in-game multi-disc swap, plus subcode. A 10-disc
Release smoke after the
TOC change reported 10/10 Loadable/Rendered. **1,473 tests pass.**
The five not-loadable rows are resolved or explained: Mirai Shounen Conan now runs
(transient CHD read error), and the four Arcade CD-ROM titles load with
`panafz10-patched.bin` plus the default headless pad. The extended-boot retry renders
all 18 former failures except one: 593 of 594 discs now render, and Crash 'n Burn
(Japan) remains a known boot failure. WorldCup Super Stadium needs the FZ-10J BIOS
plus its Kanji font ROM (BIOS2), which the BIOS library now classifies correctly. Headless
`run`/`trace` now attach a default player-1 pad,
fixing Olympic Summer Games' controller check. Fifteen triaged titles now have a
reviewed 5DO status in [`GameCompatibilityList.md`](GameCompatibilityList.md); the
rest remain `No data`. The CORE-01 ARM timing option (`--arm-timing freedo|arm60`), its
save-state snapshot, `--cpu-clock 0.5x-4x`, and `--random-seed` are implemented with
tests. `run --cycle-classes` adds a per-instruction-class instruction/cycle ledger
(`cycleClasses` in `run --json`), and the exact N=2/N=4 class-cost table is documented in
`PortingNotes.md` 12.28. A 40-title A/B reports 17/40 matches with ARM60 versus 15/40
with FreeDO (`TestCorpus.md` 1.1a1); the differential harness now accepts
`--arm-timing`, `--cel-timing`, and `--cd-timing` alongside `--clio-timers` and
`--profile`. The CORE-02 CLIO timer option (`--clio-timers freedo|opera`) now implements
Opera's per-slot scan and cascade carry behind the safe FreeDO-compatible default, with
a state snapshot, 16-bit timer-register masking in Opera mode, a reference-model
conformance test, per-timer telemetry (`--clio-timer-stats`), a bounded
`--clio-timer-trace`, and the smoke/A-B differentials in `TestCorpus.md` 1.1b. The
reference debug core now records matching timer/read events (`--timer-trace`), which show
the timer-14 period equal at 12,384/12,396 cycles (`TestCorpus.md` 1.1az).
The CORE-03 CEL option (`--cel-timing freedo|opera`) now implements Opera's deferred
draw and pixel/texel busy deadline behind the unchanged synchronous default, with a
Madam section v2 busy snapshot, an Options v3 mode snapshot, and a three-title
3,000-frame smoke differential in `TestCorpus.md` 1.1c.
The CORE-04 CD option (`--cd-timing freedo|opera`) now implements Opera's cycle-based
2048-byte data-sector readiness at the stock 2x drive speed, including delayed data
polling, deferred read-data status, the XBUS CD FIQ, a CD-ROM section v2 clock
snapshot, and an Options v4 mode snapshot. The immediate FreeDO path remains the
default; the three-title smoke differential is in `TestCorpus.md` 1.1d. The Opera
poll reset now keeps the three interrupt enables (`0x87`), and the XBUS CD FIQ is
level-held each clock batch as in `opera_xbus_tick`; `TestCorpus.md` 1.1az records
the fix and the remaining guest copy/decrypt wait.
SYS-09 adds `--cd-speed unbounded|1x|2x|4x|8x|16x|24x|32x` (Settings > Emulation > CD
speed), Opera's per-speed overhead table, an Options v5 speed snapshot with a mismatch
warning, and the three-title 3,000-frame smoke differential in `TestCorpus.md` 1.1e.
CORE-08 adds `EmulationProfile` (`Compatible`, `Accuracy`, `Performance`, `Custom`),
`--profile`, and Settings > Emulation > Timing profile; the accuracy profile enables the
ARM60, Opera timer, CEL busy, and CD cycle options together, and `run --json` reports the
profile derived from the actual options. `bench --profile` measures any named profile and
reports its timing modes, `selftest` checks determinism plus state round-trip for every
named profile, and the differential harness accepts `--profile` for a full-collection A/B.
A 40-title A/B reports 17/40 matches for both `compatible` and `accuracy` with identical
per-title statuses (`TestCorpus.md` 1.1ak1); the 594-title A/B remains.
SYS-14 adds per-game NVRAM and versions. `NvramStorageMode` (`Global`, `PerGame`),
`NvramVersion` (0-9), and `NvramDirectory` select shared `nvram.ram`, versioned
`nvram.<n>.ram`, or `nvram/per-game/<gameId>.<n>.ram` images. The store reads migration
fallbacks from per-game version 0, the shared version, and the legacy image; saves stay
atomic, and a corrupt primary is backed up rather than replaced by an older image.
Settings > Emulation exposes the mode and version. The CLI adds `--nvram-mode`,
`--nvram-version`, and `--nvram-dir`, reports the resolved path in `run --json`, and
adds `nvram path|list|export|import|reset`.
SYS-04 adds the BIOS manager: a built-in MD5 catalog, `BiosLibrary` scanning/validation,
region/Kanji/Anvil/patch metadata, `--bios2` and `--bios-auto`, `bios list|scan|select`,
Settings > Paths BIOS folder/auto-select/scan, per-game BIOS overrides, and the
Settings > Emulation override combo. Auto-selection uses the game database region plus
known requirements for Slayer Europe/USA, Powers Kingdom (Europe), and Arcade CD-ROM
discs; the configured BIOS remains the fallback when no BIOS folder is set. The
five-title 3,000-frame smoke run and four known-requirement 12,000-frame runs are in
[`TestCorpus.md`](TestCorpus.md) 1.1f. The first Opera parity batch (VDLP, ARM carry, DSP FIFO, MADAM span/MARIA/BPP0/SKIPX/LRFORM/blue-LSB/REGCTL/PIXC, CLIO FIFO), OP-14 (XYPOSH/XYPOSL origin, retired `GraphicsStepY`/`BitTiming6`), OP-SYS-02 (Opera CD poll/local reset), OP-SYS-01/03's ROM overlay, DIPIR, XBUS, and CSTAT soft-reset work, and OP-SYS-06's separate CLIO PRNG are complete (the DIPIR/soft-reset path remains opt-in pending a boot transcript); see `FixParity.md` and the completed log in [ImplementationPlan.md](ImplementationPlan.md) §4.
UX-01/UX-02 add rewind and fast-forward. `RewindBuffer` keeps compressed keyframes plus
the per-frame PBUS packet, replays input deterministically after the nearest keyframe,
clears on timeline jumps, and enforces a 256 MB default cap; `CoreRunner.Rewind` restores
the machine and presents the frame. `CoreRunner.SpeedMultiplier` runs 2x-10x frames per
presentation tick with intermediate rendering skipped and audio muted. The shell binds
`R` (one-second rewind), `Shift+F9` (one-frame rewind), and hold-`Tab` (fast-forward);
Settings > Emulation controls the history length and multiplier. UX-04 adds per-game RAM
cheats: `FiveDo.Cheats` parses raw, typed, conditional, and button-activated codes;
`CheatStore` owns the per-game JSON files; `FiveDoMachine.BeforeFrame` applies them every
frame (including rewind replay and fast-forward); the shell adds **Emulation > Cheats...**
and Settings > Paths > Cheats; the CLI adds `--cheat`, `--cheat-code`, `--cheat-auto`,
`--cheats-dir`, and `cheat list|add|enable|disable|remove|import|export`. UX-06 adds
deterministic TAS movies: `FiveDo.Tas` owns the versioned `.5domovie` container
(per-frame PBUS packets, optional starting state, CRC-32 and Brotli), record/replay,
branch/trim, and verification; the CLI adds `--movie-record`, `--movie-play`,
`--movie-verify`, and `movie info|record|play|verify|branch`; the shell adds
**Emulation > Record Movie.../Play Movie.../Stop Movie** and a live player-1 input
display. UX-11 adds a disc browser and disc-info dialog: `FiveDo.Host.DiscBrowser`
mounts the Opera file system without starting the machine, shows a sorted
directories-first tree with sizes/LBAs, extracts a file, directory, or the whole
disc with safe path containment, and reports the volume label/comment, game ID,
4DO database metadata, and automatic fixes. File > Disc Browser... and File > Disc
Info... expose it in the shell. SYS-15 adds the missing 3DO input devices:
`InputDeviceSet` selects a joypad, flightstick, mouse, lightgun, arcade lightgun,
Orbatak trackball, or no device on each of six ports; `PbusChainEncoder` emits Opera's
daisy-chain records and keeps the legacy 4DO packet while every port is a joypad. The
desktop shell adds Settings > Emulation > Input devices, pointer-driven mouse/lightgun
input with a crosshair, and the CLI adds `--input-device` and `--pbus-format`. Crime
Patrol, Mad Dog II, Orbatak, and Shootout at Old Tucson boot and detect the selected
arcade device; scripted gameplay and calibration remain.
UX-12 adds **File > BIOS / NVRAM Manager...**, a two-tab manager that scans and
classifies BIOS images, imports validated `.bin`/`.rom` files, sets BIOS1/BIOS2, pins
or clears per-game BIOS assignments, and lists shared/per-game NVRAM images with
validation, game metadata, version, size, and modification time. The NVRAM tab backs
up one image or the whole layout, imports a validated 32 KB image, resets an image to a
fresh volume, and deletes an image with a second-click confirmation. `BiosInventory`
and `NvramInventory` isolate the file operations for tests and use atomic writes.
UX-19 adds OSD notifications and the in-game quick menu. `FiveDo.Host.Osd` owns a
bounded, time-expiring notification list and validated position/opacity/duration
options; the game view shows colour-coded toasts for save/load, slot changes, rewind,
fast-forward, screenshots, reset, and settings. **F4** or the gamepad Select+Start
chord opens a quick menu that pauses the game and offers resume/pause, save/load,
rewind, fast-forward, screenshot, reset, cheats, settings, stop, and close; Up/Down
and Enter navigate, and closing resumes the prior state. Settings > Video exposes the
OSD and quick-menu options. UX-13 adds persistent library favorites, launch counts,
last-played timestamps, and play time (`library-state.json`); a 60-second flush
bounds crash loss. `LibraryPlaytimeTracker` measures only running emulation. An
optional offline `library-metadata.json` overlay adds title/developer/publisher/
year/genre/region/players/description by game ID or path, while the 4DO database now
supplies year/publisher/region directly. The game list adds star toggles,
metadata/play-time text, All/Favorites/Played/Unplayed filters, and
Title/Recently played/Most played/Release year/Publisher sorts; Settings > Paths
chooses the metadata file. External metadata providers, rich media, and the >=90%
rich-metadata target remain. The Lemmings 300-frame differential smoke still passes
(1 match, 0 diverged). **1381 tests pass.**
The differential harness (FND-05/CORE-11/CORE-16) is implemented:
`tools/FiveDo.DiffHarness` stages the bundled OperaCore and BIOS, runs both engines
with identical options, compares checkpoint frame hashes, applies manifest
allowances, and writes JSON/Markdown/HTML reports. The Lemmings (USA) 300-frame
smoke matches at frame 300 (`0x110E7DC5` on both engines); the five-title showcase
manifest is `benchmarks/diff/showcase.json`, and its first 3,000-frame run
video-matched Wolfenstein 3D and Alone in the Dark while Lemmings, Gex, and Road
Rash diverged. The strict PC gate shows 0/5 matches: the video matches still have
PC deltas of 184,696 and 739,184 bytes, so frame hashes alone are not sufficient
evidence. The `manifest` command generated the portable 594-title
`benchmarks/diff/full.json`. See
[`DifferentialHarness.md`](DifferentialHarness.md) and
[`TestCorpus.md`](TestCorpus.md) 1.1g. The remaining work is the full-collection
run, state/CD transcript fields, and the nightly baseline.
The v1.0 documented-compatibility release is ready: M13 loadability is complete
(593/594 render), legal/attribution sign-off is recorded, and M13.5/M13.6 plus M14
are post-1.0. The project is **donationware** (non-commercial, source-available,
voluntary donations only). See
[`CompatibilitySweep.md`](CompatibilitySweep.md),
[`GameCompatibilityList.md`](GameCompatibilityList.md), and
[`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).
**Release definition:** documented compatibility, not full compatibility; see
[`ReleaseChecklist.md`](ReleaseChecklist.md).
**Scope:** pure C# 3DO emulator, desktop GL/GLES presenter, optional Vulkan and Direct3D 11 backends, CLI, and deterministic tests.
**Reference:** `References/opera-libretro-master/libopera` is now the primary
behavioral reference for new compatibility work; see
[`ReferenceStrategy.md`](ReferenceStrategy.md).

> **2026-10-30 priority change (superseded 2026-11-02):** the v1.0 release was
> deferred for the **M13 full-collection loadability and in-game sweep** and **M14
> high-resolution CEL research**. M13 loadability is now complete (594 tested, 593
> render, 1 known boot failure, 0 not loadable); M13.5/M13.6 and M14 are post-1.0.
> Gameplay-depth work (full races, inventory interaction, long playthroughs) remains
> post-1.0. The project is **donationware**: non-commercial, source-available, and
> funded by voluntary donations rather than sales. The Linux validation target is the
> local Hyper-V VM `LinuxMint` (`D:\Hyper-V\VMs\LinuxMint`). See
> [`CompatibilitySweep.md`](CompatibilitySweep.md),
> [`GameCompatibilityList.md`](GameCompatibilityList.md), and
> [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).

This is the short, current answer to "where are we?" The documentation index is
[documentation index](index.md). The detailed task list is in
[`ImplementationPlan.md`](ImplementationPlan.md), the performance contract in
[`Performance.md`](Performance.md), the local game corpus in
[`TestCorpus.md`](TestCorpus.md), the release gate in
[`ReleaseChecklist.md`](ReleaseChecklist.md), and the compatibility completion
plan/next actions in [`ImplementationPlan.md`](ImplementationPlan.md).

---

## 1. What works today

- **Core:** ARM60 interpreter, configurable 2-15 MB DRAM / 1-2 MB VRAM (stock 3 MB total) with 2 MB ROM, shared/per-game NVRAM, CLIO timers/FIQ/FIFO/DMA,
  MADAM CEL/pixel/matrix engines, VDLP, SPORT, DSP, Quartz scheduler, XBUS, CD-ROM,
  ISO/BIN/CUE/CHD/CDI/NRG storage, input/PBUS, game database, deterministic save states.
- **Save states:** state format version 2 compresses large section payloads with Brotli
  while keeping the CRC over the uncompressed data. Version-1 states still load. A
  24,902,592-byte local state becomes 647,647 bytes (300-frame Gex) or 2,001,229 bytes
  (14,900-frame Gex); the section inspector reads the header without decompressing
  payloads, and `state inspect` reports stored/compressed sizes.
- **BIOS:** `panafz1.bin` boots, runs the splash/animation, initializes the OS, and
  reaches the shell. The earlier `PC 0x205C4` "halt" was the Portfolio idle loop.
  SYS-04 adds a BIOS manager: `BiosLibrary` scans `.bin`/`.rom` files, computes MD5, and
  classifies region, video standard, Kanji, Anvil, and patch state; the built-in catalog
  covers the common FZ-1/FZ-10/FZ-10E/FZ-10JA, GoldStar, Sanyo, patched arcade, Kanji
  font, and arcade support images. `--bios-auto` and Settings > Paths > Auto-select BIOS
  choose a region-appropriate primary plus optional BIOS2; `--bios2` loads an explicit
  secondary. `bios list|scan|select` expose the catalog, and per-game BIOS overrides are
  stored by 4DO game ID. The configured `BiosPath` remains the fallback, so existing
  settings keep their exact BIOS.
- **Video:** the desktop two-stage presenter expands palettes at native resolution
  into an FBO, then scales/filters to the output. Desktop GL 3.3 and GLSL ES 300
  sources are selected from the context version; the frontend can force the backend
  with `--gl-backend auto|wgl|angle|software`. Windows ANGLE/EGL OpenGL ES 3.0 is
  validated on the development RTX 4070: all filters compile and a 320x240 Accurate
  capture matches the CPU oracle pixel-for-pixel. The VDLP bitmap path now honors the
  modulo-derived line width (320/384/512/640/1024). The palette shader was fixed in the
  eighth pass to use independent red, green, and blue CLUT indices; the previous shader
  used only the low five bits and made real games grayscale. An opt-in high-resolution
  mode (`--high-res`, `EmulatorTuning.HighResolution`) renders CELs and bitmap lines
  into four 1 MB VRAM planes and presents 640x480 by line-doubling the 640x240 source;
  Lemmings' title screen now matches the 640x480 reference. This is not true vertical
  640x480 rendering; the internal high-resolution research is M14. The mode is off by default
  because 320x240 titles must not be upscaled, and the desktop shell exposes it as a
  Hi-Res checkbox that restarts the machine. An opt-in xBR-lv2 4x filter, HQx
  2x/3x/4x filters, MMPX 2x, bicubic sampling, and CRT bloom are available in Settings; xBR and HQx are GPU
  passes over the GPU-expanded native source with sharp-bilinear finishing, MMPX runs a
  2x GPU rule pass, and CRT
  bloom adds a 3x3 native-resolution glow in the CRT filter. The CPU HQx reference
  hashes remain the oracle, and the GPU HQx rule table matches them in the opt-in
  parity tests.
- **Performance:** the machine runs on a dedicated core thread paced by the 44.1 kHz
  audio clock (60 Hz fallback) with a frame pacer; the UI renders on demand; uploads use `TexImage2D` allocation + `TexSubImage2D`;
  uniform locations and the present delegate are cached; physical-pixel sizing is
  implemented and unit-tested at 100/125/150/200% scaling. The benchmark reports
  p50/p95/p99 and per-stage allocations, and the
  synthetic steady state is 0 bytes/frame. An opt-in bounded prefetch cache is
  available for CHD/ISO streaming. The `--gl-probe` validates both WGL and
  ANGLE/GLES: 4K sharp-bilinear presents in 0.14 ms mean / 0.47 ms p99 with 0
  renderer allocations/frame on the RTX 4070; a 320x240 Accurate capture matches
  the CPU oracle on both backends.
- **Optional Vulkan:** `FiveDo.Video.Vulkan` is an offscreen Vulkan 1.0 two-stage
  presenter with build-time SPIR-V shaders, sampled R16_UINT/CLUT/parameter
  textures, accurate/nearest/sharp-bilinear/CRT/xBR/FSR/HQx filters, GPU timestamp
  queries, and a host readback buffer. xBR-lv2 runs as a 4x GPU pass; FSR 1.0 runs
  EASU plus RCAS; HQx 2x/3x/4x run as a GPU rule-table pass over the palette texture.
  `--vk-probe` writes the shared
  GPU probe JSON and PNG captures; `--vk-window-probe` creates a native Win32 or
  Linux/X11 swapchain, presents through FIFO vsync, and writes the same report with
  `offscreen: false`; `--gl-backend vulkan` hosts the optional desktop Win32 or
  Linux/X11 child surface. On the bare-metal Linux HD 4000 host (2026-11-16) the X11
  window probe presents at 1920x1080 FIFO (60.1 fps, 16.4 ms present, 6.3 ms GPU,
  0 bytes/frame) and the 320x240 Accurate capture matches the CPU oracle with 0
  different pixels; the Linux shell presents through a depth-24 X11 child window at
  1060x466 and rescales on resize.
  The 320x240 Accurate probe matches the CPU oracle
  (`0xD6BD89C5`, 0 different pixels); 4K sharp-bilinear measures 0.24 ms mean /
  1.06 ms p99 present and 0.075/0.091 ms GPU, 4K xBR 0.32/0.80 ms present and
  0.13/0.14 ms GPU, 4K FSR 0.60/1.30 ms present and 0.40/0.42 ms GPU, and 4K HQx
  2x/3x/4x 0.26/0.41, 0.29/0.34, and 0.34/0.52 ms present with 0.10/0.12/0.15 ms
  GPU, all with 0 managed bytes/frame on the RTX 4070. The 4K window probe reports
  0.077/0.088 ms GPU and 5.96/6.53 ms present (including the 165 Hz FIFO wait), 0
  managed bytes/frame. Wayland and Metal surfaces remain future work; Wayland-only
  sessions use the OpenGL presenter. See [`Vulkan.md`](Vulkan.md).
- **Renderer robustness:** GL/GLES capability parsing reports the API and version,
  fullscreen/F11/Escape work, GL readback screenshots are implemented, and GL init
  failure or context loss switches the shell to the CPU `WriteableBitmap` presenter.
  An optional FPS/status overlay is available in the settings dialog.
- **Desktop shell:** the game library scans configured folders through the 4DO
  database, previews sibling cover art, and opens the selected disc. Library
  favorites, play time, launch history, and an optional offline metadata overlay
  persist in `library-state.json`/`library-metadata.json`; the game list adds star
  toggles, metadata/play-time text, collection filters, and sort orders. The settings
  dialog edits video, audio, emulation, and paths; keyboard bindings for all eight players can be captured with
  automatic conflict removal and reset-to-defaults; gamepads are mapped through a
  Gamepad tab (Windows XInput, Linux evdev, macOS IOKit HID). Save states use ten numbered slots with
  next/previous, a list/save/load/delete window, JSON metadata, and PNG thumbnails;
  screenshots are PNG files named by game, time, and frame. **File > Disc Browser...**
  lists the current disc's Opera tree and extracts a file, directory, or the whole
  disc; **File > Disc Info...** shows the volume, game ID, database metadata, and
  automatic fixes. **File > BIOS / NVRAM Manager...** lists the BIOS library, sets
  BIOS1/BIOS2 and per-game assignments, and backs up, imports, resets, or deletes
  shared/per-game NVRAM images. The shell has a first-run
  guide, error dialogs, and an in-app diagnostic log viewer with level/category/search
  filters. The app accepts a positional disc path or `--disc <path>` and ships a Linux
  `.desktop` entry; Windows/macOS associations remain installer work. Per-game fix flags
  and configuration are applied automatically when a disc opens; explicit masks can be
  set in the settings dialog. The shell dispatches the configurable `InputProfile.Hotkeys`
  bindings (F5 save, F8 load, F6/F7 previous/next slot, F9 frame advance, F10
  reset, F11 fullscreen, F12 screenshot, Escape pause by default) before forwarding
  keys to the emulated pad. **Emulation > Record Input** captures player-1 input to
  a replayable script. Loading a state
  whose recorded disc hash differs from the current disc reports a warning in the
  status line and log instead of loading silently.
- **Logging and bug reports:** Serilog is configured once by each host through
  `FiveDo.Diagnostics.Logging`. The pipeline writes rolling daily files, stderr
  (desktop), the in-memory **Log Viewer**, and an asynchronous bug-report sink for
  `Warning`-or-higher events. Reports include the required environment, error, and
  exception blocks; submission is deduplicated for five minutes, capped at ten per
  minute, and disabled in CI/test runs. `FIVEDO_BUG_REPORTS=0` disables it and
  `FIVEDO_LOG_DIR` redirects the files.
- **Cheats:** per-game JSON cheat files are applied before every frame by
  `FiveDoMachine.BeforeFrame`, so state loads, rewind replay, and fast-forward keep the
  configured entries active. The engine supports raw byte writes, typed
  `write8`/`write16`/`write32` writes, memory conditions, player-1 button conditions, and
  `and`/`or`/`not` combinations. Emulation > Cheats... and Settings > Paths > Cheats
  manage files; the CLI exposes `cheat list|add|enable|disable|remove|import|export` and
  `run --cheat`/`--cheat-code`/`--cheat-auto`. See [`Cheats.md`](Cheats.md).
- **Per-game fixes:** `GameCompatibility` maps the game IDs to `FixMode` bits.
  The CLI exposes `--fix-mode 0xMASK` and `--no-game-fixes`, and `run --json` /
  `info` report the applied mask. Alone in the Dark's `FIX_BIT_TIMING_6` is applied
  automatically; the current 3,000-frame boot keys are in
  [`TestCorpus.md`](TestCorpus.md) 1.1 after the audio-clock rebaseline.
- **Tooling:** CLI `run`, `trace`, `bench`, `selftest`, `info`, `disc dump/tracks`
  (`disc tracks` covers ISO/BIN/CUE/CHD/CDI/NRG), `fs list/extract` (the
  first-party Opera parser covers ISO/BIN/CUE/CHD/CDI/NRG),
  `disasm`, plus KPRINT, CD, CLIO, FIQ, RAM-write watchpoints,
  RAM/DSP dumps, DSP-instruction rings, CEL command/geometry traces, PBUS packet
  traces, CPU instruction-ring diagnostics, scripted input, NVRAM load/save, periodic
  frame capture (`--capture-dir`/`--capture-every`), RAM patches at run start
  (`--poke ADDR=HEX`), an experimental Road Rash road-following driver
  (`--autopilot road`), an opt-in bounded disc prefetch cache (`--prefetch`), and RAM
  dumps at trace stops. `run --json` reports the source size, VDL modulo, road
  coverage, autopilot state (including `autopilotMenuAdvance`), and CD status/poll
  for mode/crop, driver, and wait-state investigations.
- **Audio:** the DSP executes in every run, including headless runs with no host
  audio sink. The AudioFolio semaphore handshake works, instrument programs run, and
  the corpus produces non-silent 44.1 kHz stereo WAV output. The DSP sample clock is
  now exact: 44,100 samples per emulated second (600 frames = 441,015-441,020
  samples, 10.000 s), replacing FreeDO's 8.24 accumulator that ran ~0.7% fast
  (444,097 samples / 10.070 s). Road Rash's 6,000-frame capture has the same peak,
  RMS, and spectral peaks as before; only the timebase changed. Live output uses
  a bundled OpenAL Soft 1.23.1 runtime (no system OpenAL install required), makes
  the context current on the audio thread, pads underruns, and reports
  dropped/underrun/queued counters. The fill loop now rents only buffers OpenAL
  has released (the old queued-count index rewrote buffers still attached to the
  playing source and caused constant crackle), and `FIVEDO_AUDIO_TAP=<prefix>`
  records the exact queued PCM plus a per-buffer timing log. `CoreRunner` paces frames against the audio
  clock (with a 60 Hz fallback), the CLI can play live with `--audio openal
  [--realtime]`, and `audio analyze <wav> --json` reports peak/RMS/clipping/DC
  statistics. Exact-clock 600-frame captures: Wolfenstein 18,100 / 2,168,
  Lemmings 8,192 / 1,661, Gex 12,964 / 2,089, Road Rash 32,768 / 11,012 (2,036
  clipped), Theme Park silent; see `TestCorpus.md` 1.5a2. The trimmed win-x64 and
  linux-x64 CLI and the opt-in NativeAOT CLI open the same backend. The opt-in
  NativeAOT frontend completed 10-minute null and default-device soaks with
  **0 dropped samples / 0 underruns** (2026-11-10).
- **Input:** joypad, flightstick, mouse, lightgun, arcade lightgun, and Orbatak
  trackball devices are supported on six PBUS ports. The legacy 4DO packet remains the
  default for all-joypad configurations; selecting a peripheral emits Opera's
  daisy-chain records. Settings > Emulation > Input devices and the CLI
  `--input-device` select devices; `--pbus-format opera` forces the chain layout. The
  desktop pointer drives the first mouse/lightgun/trackball port and shows a crosshair
  for lightguns. See [`Architecture.md`](Architecture.md) §9.
- **Input scripting:** the CLI accepts `--input-script <path>` with
  `frame button[,button...]` lines for repeatable controller taps. Input has been
  validated in Road Rash (race state/wreck), Wolfenstein (menus, gameplay, level
  start), Alone (scene/menu/intro), Lemmings (menu and passcode entry), and Space Ace
  (X menu, A play).
- **Tests:** 1381 passing (`dotnet test -c Release`), including high-resolution CEL and
  VDLP regression coverage, RAM-patch and Road Rash autopilot contracts, CLI process
  tests, zero-allocation uploader/mailbox assertions, OpenGL capability parsing,
  bounded prefetch-cache tests, game-fix mapping, save-slot metadata/roundtrips and
  thumbnails, keyboard/gamepad binding capture, gamepad mapping, log filtering,
  source-generated CLI JSON contracts, frontend startup-argument parsing, renderer
  backend selection, GPU-probe capture/parity contracts, shader source invariants,
  Vulkan xBR/FSR/HQx split-frame orientation, save-state disc-hash warnings, hotkey
  routing, input-recorder coalescing/roundtrip, ISO/BIN `disc tracks`, Opera FS parsing
  (multi-block directories, `burst`/`gap` reads, invalid headers, and CLI ISO
  extraction), and BIOS catalog/scan/selection/override tests.
- **Packaging:** CI builds/tests/formats and publishes one bundle per system
  (`5do-win-x64.zip`, `5do-linux-x64.tar.gz`, `5do-osx-x64.dmg`). Each bundle
  contains the CLI and desktop app as framework-dependent single-file apphosts, the
  README/license/notices/whatsnew, and a generated `PACKAGE.txt`. The .NET 11 runtime
  is required on the host and is **not** bundled; PDB and XML documentation files are
  removed. Native OpenAL Soft/Skia/ANGLE libraries stay beside the apphosts for LGPL
  replacement. The CLI also has an opt-in NativeAOT win-x64 publish
  (`-p:FiveDoNativeAot=true`) that is CI-smoke-tested with `--version`, `selftest`,
  `bench`, `info`, `fs list`, a golden 3,000-frame boot, and live OpenAL audio. The
  frontend has an opt-in NativeAOT single-file publish that passes `--smoke-test` and
  the WGL/ANGLE parity probes. Unsigned installer/package scaffolding now covers the
  Windows Inno Setup installer with `.iso`/`.cue`/`.chd` associations, Linux
  `.deb`/`.rpm` packages with a desktop entry and `application/x-3do-disc` MIME type,
  and macOS `.app`/`.dmg`/`.pkg` with a document UTI. See
  [`Installers.md`](Installers.md) and
  [`packaging/README.md`](https://github.com/purelogiccode/5DO/blob/master/packaging/README.md).

---

## 1a. Latest compatibility sweep (2026-10-30)

The first full loadability pass over both collections is complete. It booted every
disc for 3,000 frames and recorded JSON/PNG evidence under `artifacts/compat-full/`.
The committed summary is [`GameCompatibilityResults.md`](GameCompatibilityResults.md).

| Result | Count | Meaning |
|---|---:|---|
| `Loadable/Rendered` | **593** | Completed 3,000 frames (18 rows retried at 20,000-65,000 frames); final frame is non-black. |
| `Loadable/No video` | **1** | Completed 65,000 frames; still stuck on a boot screen. |
| `Not Loadable` | **0** | No CLI error or timeout remains. |
| **Total** | **594** | 589 main collection + 5 MAME software-list images. |

The 2026-11-01 extended-boot retry reran every one of the 18 non-rendered rows. The
five former `Not Loadable` rows (`Crime Patrol`, `Mad Dog II`, `Mirai Shounen Conan`,
`Orbatak`, and `Shootout at Old Tucson RE3`) now complete and render at 20,000 frames
with `panafz10`, and 11 of the 13 former black/blank rows render at 20,000 frames or at
65,000 with the Anvil BIOS. The two remaining rows are known Anvil boot-screen hangs:
`Crash 'n Burn (Japan)`. WorldCup Super Stadium now renders when the FZ-10J BIOS is paired with its Kanji font ROM (BIOS2).

The 2026-11-01 retry reran all 13 former `Loadable/No video` titles. Ishida Yoshio
Kudan no Igo Seiha, both Konpeki no Kantai discs, all three Myst discs, Olympic Summer
Games, and all three Slayer discs render at 20,000 frames with `panafz10`; Powers
Kingdom (Europe) renders its live-action intro at 65,000 frames with
`panafz10e-anvil`. Only `Crash 'n Burn (Japan)` remains on the Anvil boot screen at 65,000 frames;
WorldCup Super Stadium renders with the FZ-10J BIOS and its Kanji font ROM.

`Loadable/Rendered` is **not** a final compatibility grade; it still needs the visual
and input review described in [`CompatibilitySweep.md`](CompatibilitySweep.md).

## 2. Real-game status (local corpus, `panafz1.bin`)

The table below is the curated five-title showcase set. The full local collection
(594 images across `J:\Panasonic 3DO` and `G:\MAME\MAME Software List CHDs\3do`) is
being swept in M13; the working matrix is
[`GameCompatibilityList.md`](GameCompatibilityList.md).

The 2026-10-24 comparison used the same BIOS and an ISO extracted from the same CHD
on both sides. Opera is the bundled Windows `OperaCore` build in
`References/CPP_SimpleGui`; it is a behavioral reference, not product code.

| Title | Our C# port | Opera reference |
|---|---|---|
| Lemmings (USA) | **Boots, renders, plays DSP audio**; reaches the title screen and the passcode screen; with `--high-res` the 640x480 title renders all four buttons and the full logo, matching the reference. The Fun 4 code `HNLHCIOECW` is now typed entirely with the D-pad (`docs/scripts/lem-fun4-dpad.txt`); gameplay starts at 23,000 frames (`PC 0x00083FE8`, hash `0x63C02DED`) and roundtrips (`PC 0x000230A4`, `0x4CA339CD` twice). 600-frame WAV evidence in `TestCorpus.md` 1.5a | Not re-tested this pass; expected to pass |
| Space Ace (USA) | **Boots, renders, plays DSP audio**; ReadySoft player runs the animated demo past 12,000 frames. The interactive path is now validated: X returns to the title/menu, A starts the scene; the 15,000-frame state roundtrips (`0x7E780D93` -> `PC 0x000284EC`, `0x70B16422` twice) and the gameplay WAV is non-silent | **Plays the demo intro for 60 s, no runaway** |
| Road Rash (USA) | **Boots, renders, plays DSP audio**; the 3D race renders correctly and the attract race runs past 60,000 frames with no allocator error; B accelerates, A brakes, the D-pad steers, C attacks, and P pauses. The CD media-access pulse fixes the old ~42k/~92k READ_ID-only wait: those screens advance to `BUSTED`, the race-select menu, and a new race. The autopilot now passes `GAME LOADING`/`Get ready` and cycles race -> wreck -> menu -> new race to 100k, but still does not finish a full 5.5-mile race | **Renders the intro FMV, then a race** |
| Wolfenstein 3D (USA) | **Boots, renders, plays DSP audio**; A opens the preview menu, selecting a level starts a fresh game (FLOOR 1-1), the player can walk/turn/fire, and save/load roundtrips in-game (`0xF568EBCA` -> `PC 0x000782B8` twice); 600-frame WAV evidence captured. The fresh-game load advances with A pulses (character select -> FLOOR 1-1 at 64,000, hash `0x2F5B9864`) | **Renders the intro for 60 s** |
| Alone in the Dark (USA) | **Boots, renders, plays DSP audio**; reaches the in-game staircase/room with an upright character; the Up/Left/A/Down sequence reaches the Begin/Resume menu, A starts the intro scene, A pulses pass the intro, and a scripted room movement sequence roundtrips (`0x44C7576B` -> two 120-frame continuations at `PC 0x0008BF00`, `0xE490C8C7`) | **Renders the intro/loading for 60 s** |

**Additional corpus (2026-10-26).** Seven more titles were booted, rendered, and
save-state-roundtripped with `panafz1.bin`: Gex, Need for Speed, Super Street
Fighter II Turbo, Total Eclipse, Killing Time, Theme Park, and Return Fire. Gex,
Total Eclipse, and Super Street Fighter II Turbo show gameplay/attract scenes;
Need for Speed, Killing Time, Theme Park, and Return Fire render menus. Six produce
non-silent 44.1 kHz stereo audio; Theme Park's captured menu is silent. Hashes and
commands are in [`TestCorpus.md`](TestCorpus.md) 1.7 and the matrix in
[`Compatibility.md`](Compatibility.md) §10.

The CD disc-end fix on 2026-10-23 is what unblocked Road Rash, Space Ace, and
Wolfenstein: `InitCd` no longer double-adds the 150-frame lead-in, so the CD DIPIR
accepts discs whose volume block count is less than the physical track length.

The 2026-10-25 eighth pass fixed a real-content renderer bug: the GPU palette shader
used the low five bits of each pixel as a single CLUT index for all three channels,
so games appeared grayscale. It now uses the red, green, and blue indices independently
and matches the CPU frame assembler. Lemmings gameplay was captured through
sharp-bilinear and xBR with correct colors. The 2026-10-29 pass removed the former
CPU-expanded xBR source; xBR now samples the GPU palette texture directly.

The 2026-10-24 session found and fixed the common blockers:

1. **DSP execution.** `AudioSink?.PushSample(Dsp.Loop())` skipped the DSP entirely
   when the host had no audio sink, which is the default headless path. The machine
   now always executes the DSP; the sink only receives samples.
2. **DSP immediate operands.** The loader shifted un-justified immediates left by
   two instead of zero. The AudioFolio tail program's `Sema4Status & 8` test became
   `Sema4Status & 0x20`, so the DSP always skipped the ARM command. The fix uses the
   reference's `IMMEDIATE << (JUSTIFY & 3)`. SAudio `-6996` is gone and the DSP now
   runs instrument code.
3. **DSP multiplier rounding.** MUXB=3 now masks the product
   (`(MULT1 * (Y >> 15)) & ~1`) instead of masking the shifted accumulator first.
4. **CCB field order.** The parser now reads position, size, perspective, and
   pixel-processor control before `PRE0`/`PRE1`, matching FreeDO. The old order
   mis-decoded every 3D CEL; Road Rash's race produced a bogus 1987x583 CEL and
   appeared to hang. The rasterizer's missing `cnt_cross > 2` x-point sort was also
   ported.
5. **NVRAM initialization.** The CLI now loads a fresh 32 KB NVRAM volume by default
   (and `--nvram <path>` persists it). Without it, Alone in the Dark saw zero free
   save slots, displayed its save-space warning, and shut down. It now reaches the
   in-game room/inventory scene.
6. **Arbitrary-CEL transposition.** `TexelDrawArbitrary` passed `(i, j)` to `(x, y)`
   read/write helpers, so every asymmetric quad was written transposed. Road Rash's
   race CELs overwrote the OS VRAM free list at `0x2FC000` (`AllocMem error, bad node
   address`) and the race froze; Alone's character was drawn horizontally. Passing
   `(j, i)` fixed both. The VDLP bitmap copy now uses the modulo-derived line width
   (no 320-pixel crop), and state loads restore the VDL pixel buffers.

Space Ace's former frame-681 crash was a downstream consequence of the failed
`AllocInstrument`: the player copied a decoded buffer to a null pointer, wiping the
ARM vectors. It now runs past 12,000 frames.

**Gameplay is now reachable and renderer-correct.** Road Rash's 3D race renders like
the Opera reference and runs past 60,000 frames; Wolfenstein 3D starts a fresh game,
walks/turns/fires, and its save states roundtrip; Alone in the Dark's in-game character
is upright and its Begin/Resume menu is reachable; Lemmings completes a Fun 4 passcode
(`HNLHCIOECW`) end-to-end into gameplay with save/load roundtrip, and its 640x480
high-resolution title matches the reference; Space Ace starts its interactive scene
(X -> menu, A -> play) and plays. Per-title save-state, PNG, and WAV evidence is
recorded in `TestCorpus.md` 1.5a.

The ninth pass corrected the Road Rash diagnosis and fixed the wait: the ~42k and
~92k stops were a static READ_ID-only CD wait, not wall pins or driving failures.
The CD device now raises a media-access event (`0x40`) after two consecutive
READ_ID polls with an idle gap; this advances those screens to `BUSTED`, race
select, and a new race. `run --json` exposes `cdStatus`/`cdPoll`, and the autopilot
reports `autopilotMenuAdvance` while it pulses A through the post-race flow. The
3,000-frame keys were later re-baselined by the exact audio clock; see
[`TestCorpus.md`](TestCorpus.md) 1.1. From the 60k state the autopilot now starts
a new race at 80k and cycles race -> wreck -> menu -> new race to 100k; the
remaining Road Rash work is finishing a full race without wrecking, not the CD
wait. That is post-1.0 backlog; it is not a v1 release gate.

---

## 3. Performance snapshot

Release build, development machine, 600 frames, CPU side only:

| Case | Total | p50 | p95 | p99 | Allocations |
|---|---:|---:|---:|---:|---:|
| Synthetic | **1.250 ms/frame** | 1.218 ms | 1.434 ms | 1.638 ms | **0 bytes/frame** |
| Lemmings CHD | **1.281 ms/frame** | 1.088 ms | 2.005 ms | 3.398 ms | ~5.9 KB/frame (CHD decode) |
| Lemmings CHD, high-res | **1.605 ms/frame** | 1.398 ms | 2.497 ms | 4.598 ms | ~5.8 KB/frame (CHD decode) |
| Road Rash 3D race (100k state) | **4.20 ms/frame** | 2.15 ms | 7.13 ms | 7.40 ms | **0 bytes/frame** |

This leaves ~15.4 ms of headroom against the 16.67 ms frame budget for the synthetic
case. The 2026-10-31 hot-path pass reduced the Road Rash race from 5.46 to 4.20 ms
mean and from 13.14 to 7.40 ms p99 (frame hash unchanged). The core projects are also
compiled with JIT optimizations in Debug, so an IDE Debug run is no longer limited to
~40 fps. CI now runs the synthetic benchmark with `--gate`: it fails on any steady-state
allocation, core p99 > 8 ms, total mean > 8 ms, or total p99 > 16.667 ms, and uploads
the JSON result as the baseline artifact. The benchmark's `--baseline` option also
implements the same-machine >10% relative comparison (core p99, total mean, total
p99; exit code 4); wiring it to CI awaits a stable/self-hosted runner. **Tier B
desktop numbers and GLES timing are not measured yet.** CHD decode allocations are
host-side and are attributed to the core stage; the synthetic
core/pack/mailbox/read path is allocation-free in steady state.

The desktop renderer uses a `GL_TIME_ELAPSED` query and reports GPU/present time in
the FPS overlay. The fourteenth pass added a true-4K offscreen `--gl-probe` and
measured the presentation path on Windows 11 (Ryzen 9 7900, RTX 4070, OpenGL 4.0):

| 4K case (3840x2160) | Present mean | Present p99 | GPU mean | GPU p99 | Renderer alloc |
|---|---:|---:|---:|---:|---:|
| Sharp-bilinear | **0.080 ms** | **0.208 ms** | **0.086 ms** | **0.089 ms** | **0 B/frame** |
| Accurate | 0.082 ms | 0.178 ms | 0.091 ms | 0.287 ms | 0 B/frame |
| CRT | 0.147 ms | 1.157 ms | 0.191 ms | 0.193 ms | 0 B/frame |
| xBR 4x | 0.283 ms | 1.466 ms | 0.185 ms | 0.324 ms | 0 B/frame |
| FSR (EASU + RCAS) | 0.132 ms | 1.191 ms | 0.441 ms | 0.483 ms | 0 B/frame |

The xBR row now uses the GPU-expanded palette texture directly; the previous path
uploaded a CPU `FrameAssembler` copy. The optional Vulkan offscreen backend was also
measured on the same machine: 4K sharp-bilinear present 0.24 ms mean / 1.06 ms p99,
GPU 0.075/0.091 ms, 0 managed bytes/frame; 4K xBR present 0.32/0.80 ms, GPU
0.13/0.14 ms; 4K FSR present 0.60/1.30 ms, GPU 0.40/0.42 ms; 4K HQx 2x/3x/4x
present 0.32/0.83, 0.32/0.48, and 0.40/0.69 ms with GPU 0.10/0.11, 0.12/0.13, and
0.15/0.16 ms; 1080p sharp-bilinear present 0.17/0.79 ms, 1080p xBR
0.21/0.38 ms, and 1080p FSR 0.27/0.78 ms, all with 0 managed bytes/frame. GPU time
excludes the optional per-frame readback. Its 320x240 Accurate output matches the CPU
oracle (`0xD6BD89C5`, 0 different pixels). See [`Vulkan.md`](Vulkan.md).

The platform swap interval is wired through `SwapInterval.TryCreate` (WGL/GLX/EGL);
the Windows WGL path resolves `WGL_EXT_swap_control` and reports `vsyncActive: true`
when requested. The Avalonia compositor paces the window independently, so the probe
reports ~64 fps throughput even when vsync is requested; the renderer cost itself is
far below the 16.67 ms budget. `DisplayRefreshRate` (Settings > Video, default 60)
re-presents the latest frame above 60 Hz when the user wants a faster swap rate; it
does not add motion because the emulated 3DO still outputs 60 fields per second.

### 4K60 feasibility

- **Desktop (Tier A): measured.** The core is ~1.25-1.6 ms/frame; the 4K presentation
  pass is one fullscreen textured quad after native-resolution palette expansion.
  The RTX 4070 measured GPU p99 0.089 ms and present p99 0.208 ms for sharp-bilinear,
  leaving ample headroom for 60 Hz. The remaining risk is the Avalonia/WGL compositor
  and frame pacing, not the emulator core.
- **Tier B desktops: unmeasured.** The presenter should handle 1080p60; integrated
  GPUs and older CPUs may be the limiting factor in complex scenes.
- **4K internal CEL rendering is not a v1 goal.** The target is 4K output, not 4K
  internal rendering.

CPU p99 and per-stage allocations are measured, and Tier A 4K GPU/present p99 is now
recorded. Remaining performance work is post-1.0: GLES 3.1 and DPI validation,
Tier B timing, and the CI relative gate. WebAssembly, Android/iOS, and Raspberry Pi
are out of scope. See [`Performance.md`](Performance.md).

---

## 4. How far from a release?

The original 157 developer-day plan assumed full compatibility hardening and a full
platform matrix. **v1.0 adopts a documented-compatibility release scope instead.**
Ship the platforms and titles that are validated, publish the per-title matrix and
known issues, and move the rest to the post-1.0 backlog. Most emulators release this
way; full compatibility is not a v1 requirement.

**As of 2026-11-02 the v1.0.0 documented-compatibility release is published on
[GitHub](https://github.com/purelogiccode/5DO/releases/tag/v1.0.0).** M13 loadability is
complete (594 tested, 593 render, 1 known boot failure, 0 not loadable), legal/attribution
sign-off is recorded, and M14 is post-1.0 research. Linux x64 CLI/frontend smoke and the
full test suite passed (see [`Compatibility.md`](Compatibility.md) §10.3); the GL probe
timed out under llvmpipe, so Linux GPU presentation is preview/best-effort. The release
artifacts and checksums are attached to the GitHub release.

| Release workstream | State | Remaining |
|---|---|---:|
| M0-M8 core, CPU, boot, MADAM, DSP, CD, input, save states | Functionally complete | 0 |
| M9 Avalonia frontend | Feature-complete for the tested workflow | 0 (optional polish is post-1.0) |
| M9R OpenGL presenter | Windows WGL + ANGLE validated; CPU fallback, filters, parity, 4K probe | 0 on Windows; Linux x64 full suite passed, GL probe timed out under llvmpipe |
| M9P performance/pacing | Tier A measured, zero-allocation steady state, CI gate | 0 (Tier B/Pi and hot-path are post-1.0) |
| M10 packaging | Unified Windows/Linux/macOS x64 bundles, framework-dependent single-file apps, optional NativeAOT, unsigned installer/package scaffolding | 0 (signed/notarized installers require certificates; macOS package build needs a macOS host) |
| M11 compatibility | 12 titles boot/render; five have scripted gameplay evidence; matrix and known issues documented | 0 |
| **M13 compatibility sweep** | **Loadability complete: 594 tested, 593 render, 1 known boot failure** | M13.5/M13.6 post-1.0; Linux x64 full suite passed |
| **M14 high-res CEL research** | **Research plan written; post-1.0** | **Not a v1.0 gate** |
| M11 release/legal | OpenAL notice/source offer/relinking record and license text ship in every bundle; FreeDO modified GNU LGPL, donationware | Legal sign-off recorded 2026-11-02 |

**Current estimate:** roughly **100% complete** against the documented-compatibility
release scope. v1.0.0 is published on GitHub with the release artifacts.

**Release decisions (2026-11-02):** Windows x64 is validated; Linux x64 CLI/frontend
smoke and the full test suite passed (GPU presentation is preview/best-effort); the current release version is `1.7.0`;
installers, signing, and notarization are post-1.0; the compatibility set is the 12
documented titles, with five showcase titles carrying scripted gameplay evidence. The
distribution model is recorded as **donationware** (non-commercial, source-available).

The project license is recorded in [`LICENSE`](https://github.com/purelogiccode/5DO/blob/master/LICENSE) as the FreeDO modified
GNU LGPL, so release builds are **donationware**: non-commercial, source-available, and
funded by voluntary donations rather than sales. The 2026-11-25 `REL-13` decision retained
those terms. The 4DO game database is a separate GPL-2.0 data component; its complete
license text is in [`GPL-2.0.txt`](GPL-2.0.txt). The project-owner legal/attribution
sign-off is recorded in [`ReleaseLegalReview.md`](ReleaseLegalReview.md). The OpenAL Soft
LGPL-2.0-or-later binary-distribution obligation is handled: the notice, complete
license text, three-year source offer, and relinking instructions ship in
[`OpenALSoft.md`](OpenALSoft.md) and
[`OpenAL-Soft-COPYING.txt`](OpenAL-Soft-COPYING.txt). See
[`Licensing.md`](Licensing.md), [`ReleaseLegalReview.md`](ReleaseLegalReview.md), and
[`THIRD-PARTY-NOTICES.md`](https://github.com/purelogiccode/5DO/blob/master/THIRD-PARTY-NOTICES.md).

Gameplay-depth and full-compatibility work is **post-release**, not a current gate:
finishing Road Rash's 5.5-mile race, scripting Alone's inventory, adding gameplay
scripts for the other seven titles, and further CD/CLIO/MADAM/ARM timing triage.
M13.5/M13.6 visual/high-resolution review and M14 research are post-1.0. The current
v1.0 gate is release mechanics (version bump, tag, and artifacts).

---

## 5. Current path (compatibility and video quality)

### P0 - v1.0 release work

1. **M13 loadability sweep: complete.** 594 discs tested: 593 `Loadable/Rendered`,
   1 known `Loadable/No video` failure (`Crash 'n Burn Japan`), 0 `Not Loadable`. See
   [`GameCompatibilityResults.md`](GameCompatibilityResults.md).
2. **Failure triage: complete.** The five former not-loadable rows and 12 black/blank
   titles are resolved or explained; Crash 'n Burn (Japan) remains the only known boot
   failure. WorldCup Super Stadium renders with the FZ-10J BIOS plus its Kanji font ROM.
3. **Linux x64 validation: complete (2026-11-02).** The full test suite
   (**1,473/1,473**), CLI `selftest`, `bench`, `info`, `bios info`, a 3,000-frame
   Wolfenstein boot, non-silent audio, and the frontend `--smoke-test` passed on Linux
   Mint 22.3. The GL probe timed out under llvmpipe, so Linux GPU presentation is
   preview/best-effort. See [`Compatibility.md`](Compatibility.md) §10.3.
4. **Release v1.0.0: complete (2026-11-02).** The version is bumped, the source is
   tagged `v1.0.0`, the unified Windows/Linux/macOS x64 bundles and checksums are
   attached to the [GitHub release](https://github.com/purelogiccode/5DO/releases/tag/v1.0.0),
   and the release-owner/QA sign-off is recorded.
5. **M13.5/M13.6 visual and high-resolution review (post-1.0).** Inspect every rendered
   final frame, record `Unplayable`/`Playable`/`Good`, and run the `-HighRes` comparison.

### P1 - research and later work

6. **M14 high-resolution CEL research (post-1.0):** measure the current mode, prototype
   true 640x480 and 2x supersampling, and write the GPU CEL feasibility note.
7. **Compatibility fixes:** only after the failure classes are triaged and compared
   with the 4DO/Opera reference.
8. **Gameplay depth (deferred):** finish a full Road Rash race, script Alone's
   inventory, and add input scripts for the other seven titles.
9. **Platforms/performance/packaging (post-1.0):** Pi/GLES 3.1, arm64 hardware, DPI,
   Tier B timing, installers/signing, file associations, and the optional M12 JIT.
10. **Release status:** v1.0.0 is published on GitHub with the artifacts attached.
    Legal/attribution sign-off is recorded, CI is green, and Linux x64 full suite
    passed. Post-1.0 work remains.

---

## 6. Next session

**v1.0.0 is published on GitHub** (source tag `v1.0.0`, unified
Windows/Linux/macOS x64 bundles and checksums attached). Linux x64 validation passed on
Linux Mint 22.3: the full test suite (**1,473/1,473**), CLI `selftest`/`bench`/`info`,
a 3,000-frame Wolfenstein boot, non-silent audio, and the frontend `--smoke-test`. The
GL probe timed out under llvmpipe and is a documented preview/best-effort limitation. The BIOS-aware
retry is complete: **593 of 594 discs render**, and only Crash 'n Burn (Japan) remains
stuck on the Anvil boot screen. The next session is **post-1.0**:

1. The v1.0.0 GitHub release is published; collect feedback and compatibility reports.
2. Run the M13.5/M13.6 in-game/visual and high-resolution review.
3. Start M14 from [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).

Do not re-enable the null audio-sink short-circuit, do not change the XBUS DMA byte
order (the raw `IRam` order is correct), do not port `opera_cdrom.c` wholesale, and do
not redo the trimmed CLI/frontend or source-generated JSON work; see
[`Trimming.md`](Trimming.md). Do not treat full-race completion, scripts for the other
seven titles, Pi/arm64 validation, or installers as current gates; they are later
backlog.

---

## 7. Reproduce

```powershell
dotnet build -c Release
dotnet test tests/FiveDo.Tests -c Release

# The corpus roots are machine-specific; set them once per shell.
$env:FIVEDO_GAMES = "J:\Panasonic 3DO"
$env:FIVEDO_MAME  = "G:\MAME\MAME Software List CHDs\3do"
$env:FIVEDO_DISC  = "$env:FIVEDO_GAMES\Road Rash (USA).chd"

# Full-collection loadability sweep (3000 frames, resume-safe)
pwsh -File tools/compat-sweep.ps1 -Frames 3000 -Resume -OutDir artifacts/compat

# Regenerate the 4DO reference table after changing the collection
python tools/generate-compat-list.py

# Build/test/format
dotnet build -c Release
dotnet test tests/FiveDo.Tests -c Release
dotnet format --verify-no-changes

# Synthetic CPU-side baseline
dotnet run -c Release --project benchmarks/FiveDo.Benchmarks -- --frames 600

# Real disc baseline
dotnet run -c Release --project benchmarks/FiveDo.Benchmarks -- `
  --frames 600 --bios bios/panafz1.bin `
  --disc "$env:FIVEDO_GAMES\Lemmings (USA).chd" --label lemmings

# Boot a disc and dump the last frame
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Lemmings (USA).chd" --bios bios/panafz1.bin `
  --frames 3000 --nvram artifacts/lemmings.ram --frame-out artifacts/lemmings.png

# Scripted input, frame sequence, and PBUS packet trace
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Wolfenstein 3D (USA).chd" --bios bios/panafz1.bin `
  --frames 12000 --input-script artifacts/input.txt `
  --capture-dir artifacts/w3d-frames --capture-every 1000 `
  --frame-out artifacts/w3d.png --state-out artifacts/w3d.state

# RAM dump at a KPRINT stop
dotnet run -c Release --project src/FiveDo.Cli -- trace `
  "$env:FIVEDO_DISC" --bios bios/panafz1.bin `
  --frames 16000 --trace-frames 2200 --stop-kprint "AllocMem error" --ring 40000 `
  --out artifacts/rr-trace.txt --dump-ram artifacts/rr-stop-ram.bin `
  --dump-ram-offset 0 --dump-ram-length 0x300000

# Opera reference: extract the data track to ISO, then run the bundled SimpleGui
dotnet run -c Release --project src/FiveDo.Cli -- disc dump `
  "$env:FIVEDO_DISC" --sector 0 --count 328130 `
  --out "$env:TEMP\roadrash.iso"
& "References\CPP_SimpleGui\cmake-build-release\SimpleGui\SimpleGui.exe" `
  --debug-messages -n "$env:TEMP\roadrash.iso"
```

The desktop frontend is `dotnet run -c Release --project src/FiveDo.Frontend.Avalonia`.
See [`ReferenceStrategy.md`](ReferenceStrategy.md) for the full differential procedure.
