# 5DO Implementation Plan

**Snapshot:** 2027-01-02
**Release:** v1.28.3 (3DO baseline; crash-report and dependency maintenance)
**M2 status:** pure C# 3DO M2 sibling core merged into `master` on 2027-01-01 (`research/3do-m2-core` branch merged and deleted); state version 31; desktop/CLI/library/diagnostics/bundle integration shipped; `M2-B` performance gate closed 2027-01-02 (Phase-5 sweep 1.3176x–2.6372x median; post-gate passes `5e634b85`/`d153ff87` 1.3564x–2.9034x median); release-tag five-bundle evidence, cross-platform perf/pacing evidence, and a real-device M2 audio soak remain open.
**Suite:** 4,248/4,248 (includes 276 M2 tests)

This is the single plan and completed-feature record for both the 3DO emulator and the
`FiveDo.M2` sibling core on `master` (merged from `research/3do-m2-core`). Open work is listed first. Each
top-level feature has one checkbox:

- `[X]` — complete and evidenced.
- `[ ]` — missing, partial, deferred, or blocked. The label on the item says which.
- `[ ] **Blocked**` — do not start until the named prerequisite changes.
- `[ ] **Deferred**` — owner decision; not next work.
- `[ ] **Candidate**` — bounded probe; commit only after the stated evidence exists.

Partial items list only their remaining work. Check the feature box when every remaining
sub-item is done. Do not reopen a completed ID without a new failing title, test, or
measurement.

---

## 1. Recommended next work

1. **3DO M2 sibling core (`master`, active):** the pure C# `FiveDo.M2` core is merged
   into `master` and tracked in §2.9/§4.8. Landed: PPC602 interpreter/JIT/MMU,
   BDA/VDU/TE/audio/CDE/MPEG, all six Konami arcade attract/gameplay checkpoints, the
   home FZ-35S/prototype boot track, and M2-D desktop/CLI/library/diagnostics/bundle
   integration (CI five-bundle build passed on `c7bb66fb`). `M2-B` performance closed on
   2027-01-02 (Phase-5 sweep every gated scenario 1.3176x-2.6372x median, worst single
   run 1.3056x; the two post-gate passes at `5e634b85`/`d153ff87` moved the range to
   1.3564x-2.9034x, worst single run 1.3318x). Remaining order: `M2-D` release-tag
   five-bundle evidence (tracked in [ReleaseChecklist.md](ReleaseChecklist.md)),
   cross-platform performance/pacing evidence, and a real-device desktop M2 audio soak;
   `M2-A` per-title gameplay/service/NVRAM depth (arcade NVRAM owned there); `M2-E` home
   card-media/PAL edges plus an owner decision on unsigned-prototype RSA protection;
   decision-gated `M2-C`. See [Create3doM2Core.md](Create3doM2Core.md).
2. **Architecture hardening (P0, complete 2026-12-20):** `ARCH-01` through `ARCH-10` are
   complete (§4.7). The review fixes landed on `master` (merged from
   `feat/architecture-hardening`), with tests and documentation recorded in §4.7.
3. **Code:** `VID-20` true-2x completeness and `SYS-31` ODE virtual-disc guest API
   (including the real ODE-aware homebrew browse/launch run) are shipped. The `VID-21`
   GPU CEL probe is explicitly deferred; it is not current release work. `UX-71`
   per-device controller mapping, `AUD-03` live audio-device recovery, `UX-68` ARM60
   GDB stub, `UX-66` four-player netplay/spectator mode, and `UX-69` encrypted netplay
   transport are complete. `UX-70` is deferred by owner decision (2026-12-17) because it
   depends on the deferred `UX-53` parser. `VID-23` GPU zero-copy hardware-encoder recording
   (Windows Direct3D 11 + Media Foundation NVENC/QSV/AMF with FFmpeg fallback) is complete.
   No bounded 3DO code candidate remains open; the remaining 3DO items are external,
   hardware, or deferred/blocked (§2, §5).
4. **External/parallel:** `REL-08` (AUR, AppImageHub, itch.io) and `REL-10`
   (EmuDeck/RetroDeck upstream) need accounts or upstream acceptance.
5. **Hardware/evidence:** `REL-09` physical gamepad/audio inside the Flatpak;
   `PLAT-05`/`PLAT-06`/`PLAT-17` when the named macOS/GLES hardware is available.
   `SYS-29` is deferred by owner decision (2026-12-17).
6. **Release automation:** `REL-15` ships the unsigned download/verify/stage/restart path
   for Windows ZIP, Linux AppImage/tarball, and macOS DMG, including rollback, the
   `update download|install` CLI, instance-lock refusal while the desktop is running, and
   1.22.9-to-1.23.0 plus 1.23.9-to-1.24.0 acceptance on Windows and Linux x64. Remaining:
   signed-manifest verification and silent/background apply, deferred by owner decision
   (2026-12-17) with `UX-16`.
7. **RPCS3-benchmark UX:** `UX-51` runtime game patches, `UX-54` recording
   settings, `UX-55` per-game notes, `UX-59` visual patch creator, `UX-57` per-game
   settings, and `UX-67` hardware inspector are complete. `UX-53` CEL/VRAM inspector is
   deferred by owner decision (2026-12-12). `UX-58` library compatibility badges, filters,
   and sort are complete.
8. **5DO-native candidates:** `SYS-32` xdelta3/VCDIFF support, `UX-61` completion
   tracking, `UX-62` per-game data cleanup, `UX-65` local IPC control, `UX-68` ARM60 GDB
   stub, `UX-71` per-device controller mapping, `UX-66` four-player netplay/spectator
   mode, and `UX-69` encrypted netplay transport are complete. `UX-60` disc ripper is
   deferred by owner decision (2026-12-12); `UX-70` CEL capture/replay is deferred by
   owner decision (2026-12-17) because it depends on the deferred `UX-53` parser.
   `VID-23` GPU zero-copy hardware-encoder recording is complete (§4.4); its
   OpenGL/Vulkan/Linux/macOS follow-ups are tracked in §5.

`REL-14` is an external RetroAchievements review; `TEST-09` is owner-deferred.

---

## 2. Open work

### 2.1 P0 — Compliance and evidence

- [ ] **REL-14 — RetroAchievements hardcore approval** — **Blocked (external review; six-month wait)**, S.
  - Remaining: the client approval request was submitted; RetroAchievements instructed a
    six-month wait before approval can be recorded. After that, remove the pending wording
    and record a live hardcore award. The client code path and rules are complete.
  - Done when: the approval is recorded; `RetroAchievementsCompliance.IsHardcoreApproved()`
    returns `true`; KnownIssues/FAQ/README no longer say pending; a live hardcore award is
    recorded.

- [ ] **TEST-09 — Extended full-library soak** — **Deferred (owner)**, L.
  - Current accepted baseline: 414 unique titles at 30,000 frames (60,000 for known-slow
    titles), with per-title hashes/screenshots and the resumable runner.
  - Remaining: the 1,371-image 10,000-frame tier is deferred by owner decision
    (2026-11-29); the Policenauts 30k stall and weekly/release gate are optional follow-ups.
  - Done when: the 414/414 baseline remains current with 0 crashes and 0
    loadability/status regressions, and any resumption of the 1,371-image tier is
    explicitly documented.

### 2.2 P1 — macOS platform

- [ ] **PLAT-17 — macOS Retina 2x row** — **Blocked (HiDPI hardware)**, S.
  - Remaining: validate the shell on a HiDPI display. The paravirtual host advertises only
    1:1 modes, so `backingScaleFactor` stays 1.0. The 1x matrix is complete.
  - Done when: a run on a HiDPI display records `scale 2.0`, a drawable at twice the points,
    and an unstretched 4:3 viewport in `Performance.md` §8.8.

- [ ] **PLAT-05 — macOS physical gamepad detection** — **Blocked (hardware)**, S.
  - Remaining: detect and map a physical controller through the existing eight-player
    profile. The IOKit HID source and 21 mapping/profile tests are complete.
  - Done when: a macOS gamepad is detected and mapped through the existing profile.

- [ ] **PLAT-06 — GLES 3.1 and Tier B timing validation** — **Blocked (hardware)**, M.
  - Remaining: run real GLES 3.1 hardware and a real Tier B percentile run. The earlier
    DPI/ANGLE/4K matrix is complete.
  - Done when: results are recorded in `Performance.md` §8.8 with every residual labeled
    `validated` or `best-effort`.

### 2.3 P1 — Release, packaging, and updates

- [ ] **REL-08 — Third-party channel listings** — **External**, M.
  - Remaining: publish the AUR package, AppImageHub entry, and itch.io project page under
    the retained non-commercial terms. No code change is required.
  - Done when: `yay -S 5do-bin` installs and launches on Arch; the AppImageHub entry
    appears; the itch.io page serves the current AppImage with the FreeDO notice and
    GPL-2.0 database text.

- [ ] **REL-09 — Flatpak sandbox and self-hosted distribution** — **Partial**, L.
  - Shipped: manifest sandbox permissions; `build-flatpak-repo.sh` with OSTree repository,
    `.flatpakrepo`/`.flatpakref`, optional GPG signing, and hosting notes; `doctor`
    Flatpak-sandbox and display-sleep rows; native `5do-display-inhibit` libdbus helper;
    CI repository export, permission, `selftest`, and `doctor` checks.
  - Remaining:
    - [ ] Verify a physical gamepad inside the sandbox.
    - [ ] Verify a real audio device inside the sandbox.
  - Done when: `flatpak install --user ./5do-<arch>.flatpak` then
    `flatpak run io.github.purelogiccode.FiveDO` launches with gamepad, audio, and
    display-sleep inhibit working; CI runs `5do-cli selftest` inside the sandbox; the
    self-hosted repository is documented.

- [ ] **REL-10 — Steam Deck and EmuDeck integration** — **Partial (upstream)**, S.
  - Shipped: Deck/gamescope first-run layout, controller layout, and the Linux packaging
    path. Remaining: the upstream EmuDeck/RetroDeck 3DO entry, which needs their repository.
  - Done when: a Deck user installs from the AppImage or EmuDeck, boots a game with a
    controller, and reaches gameplay without a keyboard; setup steps are in
    `Installation.md`.

- [ ] **REL-15 — Automatic updates (in-app updater)** — **Partial / signed apply deferred with UX-16 (2026-12-17)**, M.
  - Shipped: opt-in startup check, release-feed parsing, cache, update dialog, release-page
    browser launch, and the unsigned one-click path. The updater downloads the matching
    release bundle over HTTPS, verifies it against the release `SHA256SUMS.txt`, stages it,
    closes the app, updates the build files with a detached helper, restarts it, and rolls back if
    the new process exits with an error. Covered paths: Windows portable ZIP, Linux
    AppImage/tarball, and macOS DMG. CLI: `update download` and `update install --yes`.
    Read-only folders and package-manager installs fall back to the release page.
    `update install --yes` holds the instance lock and refuses while the desktop is running.
    Acceptance: a local 1.22.9 bundle updated to the published 1.23.0 on Windows x64 and
    Linux x64, and a local 1.23.9 bundle updated to the published 1.24.0 on both platforms;
    portable settings, saves, and games were preserved, and forced new-process failures
    rolled back to 1.22.9 on both platforms.
  - Remaining (deferred with `UX-16`, owner decision 2026-12-17): signed-manifest
    verification, silent/background apply, and installer integration that trusts the
    signed publisher.
  - Done when: Windows portable/installer and AppImage/DMG paths download, verify, and
    apply an update with rollback on failure; offline/declined behavior still works; docs
    record the trust model and the unsigned-download limitation.

### 2.5 P2/P3 - Media, hardware, and preservation

- [ ] **SYS-29 - Representative real-image validation** - **Deferred (owner, 2026-12-17)**, M.
  - Deferred by owner decision; not current work. Shipped: read-only Alcohol MDS/MDX and
    CloneCD CCD/IMG/SUB readers, factory/scanner/file-picker wiring, prepared-CUE cache,
    synthetic/malformed tests, and one real MDS v2 fixture. Remaining if resumed: open
    representative real 3DO MDS/MDF and CCD/IMG/SUB images, list tracks, verify sectors,
    and compare the 600-frame hash/PC with the equivalent BIN/CUE.
  - Done when: representative images open, list tracks, verify sectors, and boot to the
    same 600-frame hash/PC as BIN/CUE; malformed inputs fail with typed errors; tests/docs
    record the evidence.

### 2.7 P2/P3 - RPCS3-benchmark patches, tools, and UX

RPCS3 0.0.43 is a UX benchmark only (§7). The 2026-12-11 survey found the gaps below;
none changes emulation behavior. `SYS-30` (offline IPS/BPS application) and `SYS-32`
(xdelta3/VCDIFF application) are complete and are not reopened by `UX-51`. RPCS3
references: `rpcs3/rpcs3qt/patch_manager_dialog.*`,
`patch_creator_dialog.*`, and `Utilities/bin_patch.*` (patches);
`rpcs3/rpcs3qt/memory_viewer_panel.*` (memory viewer);
`rpcs3/rpcs3qt/rsx_debugger.*` (rendering inspector);
`rpcs3/rpcs3qt/recording_settings_dialog.*` (recording);
`Emu/RSX/Overlays/overlay_perf_metrics.*` (performance overlay); and
`rpcs3/rpcs3qt/game_list_frame.*` plus `settings_dialog.*` (library notes and per-game
config).

- [ ] **UX-53 — CEL/VRAM inspector** — **Deferred (owner, 2026-12-12)**, L.
  - Deferred by owner decision; not current work. The remaining scope is an interactive
    frame inspector that captures the CEL list/CCB chain, flags, PRE0/PRE1, data address,
    bpp, size, positions, clip, source/destination, and a VRAM/CLUT preview, with
    pause/frame-step and JSON/PNG export. Reuse the `--cel-trace` parser so both paths agree.

### 2.8 P2/P3 - Additional 5DO-native features

These come from the 5DO platform and preservation review, not RPCS3 parity. `UX-60`
(deferred 2026-12-12) and `UX-70` (deferred 2026-12-17) are deferred by owner decision;
neither is current work.

| ID | Gap |
|---|---|
| `UX-60` | 5DO can boot and verify a physical disc, but it cannot rip one. |
| `UX-70` | CEL traces and frame dumps can be inspected but not replayed deterministically. |

- [ ] **UX-60 - Disc ripper and DAT verification** - **Deferred (owner, 2026-12-12)**, L.
  - Deferred by owner decision; not current work. The remaining scope is `disc rip <drive>`
    and **File > Rip Disc...** to read data and CD-DA tracks from an attached optical drive
    with read retries, write ISO or BIN/CUE with track metadata, and verify the result
    against the configured Redump/No-Intro DAT. Reuse the physical-disc source,
    `DiscImageWriter`, `DiscHealthCache`, and `disc verify` when resumed.

- [ ] **UX-70 - CEL frame capture and replay** - **Deferred (owner, 2026-12-17)**, L.
  - Deferred by owner decision; not current work. It depends on the deferred `UX-53`
    parser and captures/parser would have to be built fresh if resumed. The scope is to
    extend `UX-53` from inspection to deterministic replay: record the CEL
    command stream plus VRAM/CLUT/SPORT snapshot and replay it without the CPU for
    GPU-parity and regression tests; reuse the `UX-53` parser and the `VID-21` profiler
    counters. Capture files should attach to diagnostics bundles and the CLI.
  - Done when: a captured frame replays to the same CPU reference at frame N, a documented
    pixel-difference threshold is met, captures are stable across runs, and the
    CLI/desktop/docs path is covered.

### 2.9 P1/P2 — 3DO M2 sibling core (merged on `master`)

The pure C# `FiveDo.M2` sibling core is merged into `master` (current state version 31;
the `research/3do-m2-core` branch was merged and deleted on 2027-01-01). Design boundaries,
hardware notes, evidence, and per-title detail remain in
[Create3doM2Core.md](Create3doM2Core.md). Rules: no ROMs, BIOS files, CHDs, game assets,
source archives, or local captures in tracked files (keep user media under the gitignored
`artifacts/` tree); media-gated tests skip cleanly without copyrighted data; port only
audited BSD-3-Clause MAME code, with MiSTer GPL-3 and Portfolio OS material as behavioral
reference only; bump `M2Machine` state versions with round-trip tests.

- [ ] **M2-D — 5DO product integration** — **Partial**, L.
  - Shipped (2027-01-01): host `M2BoardCatalog`/`M2MediaLoader`/`M2Session`/
    `M2SessionRunner`/`M2CoreAudioSink`; desktop **File > Boot 3DO M2 Set...** dialog
    and unified `MainWindow` emulation view (`M2Video` BGRA bitmap presenter) with
    keyboard/mouse light-gun/gamepad input (D-pad/left stick, face/shoulder buttons,
    triggers, Start/Select), live OpenAL audio, pause/resume/reset/stop, header Save/Load
    State with 10 slots, screenshots, and automatic NVRAM persistence on pause/stop;
    `M2StateFile`/`M2NvramStore`/`M2StoragePaths`; library scanner pairing of M2 ROM ZIPs
    with set disc folders (including parent ZIP fallback for clones and known home
    prototypes), `GamePlatform.M2` entry metadata, M2 library badge, and library launch;
    remappable `M2InputConfig` profiles (keyboard/gamepad bindings, named
    `m2-input-profiles` store, import/export, presets, home control-port pad/pod
    configuration, optional DIP override) and **Emulation > 3DO M2 Input...**;
    **Emulation > 3DO M2 Manager...** for save-slot listing/save/load/delete and NVRAM
    status/reset with live default restoration; CLI `m2 info|verify|run|smoke|slots|
    nvram|autosave|diagnostics|state inspect` with state/frame/WAV/NVRAM/save-root
    options, `--input-script` M2 action/pointer scripts, rolling `autosave.m2state`
    with `--autosave-in`/`--autosave-out`, and `--out` diagnostic reports;
    `M2Diagnostics` report plus diagnostics-bundle `m2.json`/`m2-state.bin` evidence
    (desktop support bundle captures M2 state/report/frame when an M2 session is
    active); `docs/M2-Notices.md` MAME BSD-3-Clause attribution/license and
    MiSTer/Portfolio notice copied into every bundle by `packaging/package-bundle.ps1`;
    six media-free `m2 ...` checks in `FiveDo.Cli selftest` required by bundle
    workflows; local win-x64 and linux-x64 bundle smoke verified the M2 self-test
    checks and `docs/M2-Notices.md`; host
    loader/runner/persistence/library/input/script/diagnostics/CLI tests.
  - Remaining:
    - [X] Add a narrow M2 session/runner abstraction and raw-frame presenter.
    - [X] Add M2 save-state and NVRAM persistence (EEPROM/timekeeper/battery) with
      portable-mode storage paths and desktop Save/Load State controls.
    - [X] Move M2 presentation into the unified Avalonia `MainWindow` game view with
      header pause/stop/state/slot/screenshot controls and Escape handling.
    - [X] Add M2 platform/catalog/library metadata separated from the 3DO game database.
    - [X] Expose M2 input configuration/profiles (arcade sticks, light guns, home
      controller and pod types) and full NVRAM/save-slot management UI.
    - [X] Extend CLI commands for diagnostics, autosave management, and input scripting
      (`m2 info|verify|run|smoke|slots|nvram|autosave|diagnostics|state inspect`,
      `--input-script`, and `--autosave-in`/`--autosave-out` are shipped).
    - [ ] Package all five release bundles (`win-x64`, `win-arm64`, `linux-x64`,
      `linux-arm64`, `osx-arm64`) as self-contained single-file apphosts, including legal
      notices, no PDB/XML files, and cross-platform smoke/validation gates. Shipped:
      `docs/M2-Notices.md` copy, M2 `selftest` gates, and M2 CLI/frontend checks are in
      the bundle workflow; local 2027-01-01 win-x64 and linux-x64 bundle smoke passed
      all six M2 checks; CI run `53161696145` passed all five bundle builds on
      `c7bb66fb` (with M2 selftest checks in the Windows/Linux bundle gates and
      `docs/M2-Notices.md` validation). Remaining: run the full release tag build and
      record the published five-bundle release evidence. Tracked as the open item in
      [ReleaseChecklist.md](ReleaseChecklist.md) "3DO M2 integration gate"; mark this
      item complete when that checklist item lands.
    - [ ] Record cross-platform M2 performance/pacing evidence (`win-arm64`,
      `linux-x64`, `linux-arm64`, and `osx-arm64` if reachable): run the committed M2
      benchmark synthetic workloads plus at least one 950-frame attract scenario, and a
      desktop `M2SessionRunner` pacing check, and compare against the baseline. `M2-B`
      measured only win-x64 on the Ryzen 9 7900 reference host and the tightest gated
      scenarios have ~1.33x headroom; record results, or a documented gap, in
      Compatibility §10.41 and KnownIssues.
    - [ ] Run a real-device desktop M2 audio soak (`M2SessionRunner` + live OpenAL
      playback endpoint, e.g. on the bare-metal Linux GPU host or a Windows host with a
      playback device) and record fields/s, audio frames/s, dropped samples, and
      underruns; the 2027-01-02 pacing check used OpenAL Soft's null device only.
    - [X] Update user-facing compatibility/known-issues/release docs and licensing
      notices when M2 ships.
  - Done when: M2 launches from the desktop UI and CLI with input, saves, NVRAM,
    packaging, docs, cross-platform performance/pacing evidence, real-device audio soak,
    and no 3DO regressions.

- [ ] **M2-A — Arcade title depth and validation** — **Partial**, L.
  - Shipped: all six Konami sets boot/attract with MAME-aligned checkpoints; Polystars
    and Total Vice gameplay; Battle Tryst FMV, gameplay, opening audio and service-menu
    BOOKKEEPING; Evil Night and Hell Night light-gun gameplay/reload/service menus and
    audio; Heat of Eleven '98 Brazil and Japan gameplay paths, service menu and audio;
    Total Vice regional stop checkpoints; World Soccer JAA DEVICE CHECK checkpoints.
  - Remaining (arcade NVRAM belongs here: 93C46 EEPROM, M48T58 timekeeper, battery
    images, defaults/writes/reset; home SplitterJr/RTC EEPROM stays under `M2-E`):
    - [ ] Arcade NVRAM/EEPROM defaults, writes, persistence, and reset-to-default
      behavior validated per set and recorded in Compatibility/KnownIssues.
    - [ ] Polystars: deeper gameplay beyond the Stage 1 checkpoints.
    - [ ] Total Vice: working AAB/JAD/UAC regional media/protection/audio transitions,
      long-run gameplay/audio transitions, and deeper NVRAM.
    - [ ] Battle Tryst: deeper gameplay, remaining service-menu pages, and longer audio
      windows.
    - [ ] Heat of Eleven '98: moving-gameplay audio parity once MAME input-frame
      injection is exact, remaining service-menu pages, and longer gameplay.
    - [ ] Evil Night / Hell Night: richer aim/P2 reload behavior, 512x384 ArcRes gameplay
      checks, and longer audio windows.
    - [ ] World Soccer Championship JAA: obtain matching boot/protection media and a
      shared stopping point, or close as a documented non-gated gap.
    - [ ] Parent/clone ROM/EEPROM/catalog resolution and regional-media parity tests.
  - Done when: per-title workstream A/C/D exit criteria are met, every remaining checkbox
    above is closed or explicitly documented as a non-gated gap, and user-facing status
    is recorded in [Compatibility.md](Compatibility.md) and [KnownIssues.md](KnownIssues.md).

- [x] **M2-B - Performance and benchmark gate** - **Complete (2027-01-02)**, M.
  - Plan: [M2PerformancePlan.md](M2PerformancePlan.md) — phases, profiling steps,
    per-title acceptance benchmarks, and the native-fallback go/no-go gate.
  - Shipped: `benchmarks/FiveDo.M2.Benchmarks`; host-only PPC602 decoded block cache and
    managed IL JIT, 16-cycle machine batching, shared code-page invalidation, VDU/TE hot
    paths; 2027-01-01 pass: per-code-page write-generation validation, precomputed
    window-local block links, PO/TLB cache fast paths, skipped redundant translation
    signature recomputes, fast writable main-RAM stores, reference-type bus regions, JIT
    tight self-loop emission, and removed redundant per-flush scheduler offset updates.
    Local dev x64 measurements: synthetic machine 2.10 s for 180 frames (`1.44x` real
    time, checksum unchanged), Polystars 950 frames 33.59 s (`0.476x`, hash
    `1DBCA925`), Total Vice 950 frames 30.49 s (`0.525x`), CPU synthetic ~49.5 MIPS;
    save/resume state remains byte-identical. Phase 0 harness landed: all six set modes,
    `--state-in`/`--duration-ms`, scripted input profiles, `--counters`/`--timings`,
    host metadata, checksum-enforcing `--baseline`, committed reference baseline
    `benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-01-win-x64.json`, and the
    Phase 1 hotspot ledger template in the benchmark README. Phase 1 attribution (2027-01-01):
    `a4d0341c` confirmed as the 2.24x/2.25x regression commit; warm reference medians are
    Polystars 31403.870 ms (0.510x) / Total Vice 27816.062 ms (0.575x), with the ranked
    hotspot ledger and counter/profile evidence recorded in the benchmark README.
    Phase 2 (2027-01-01, G1 passed): block-level PO fetch guards avoid repeated
    `TryLookupProtectionOnlyCache`/BAT translations, JIT inline identity and
    protection-only data-memory fast paths with slow-handler side exits, inline block
    lookup/validation, batched JIT pc/cycle/instruction bookkeeping, and an exact
    canonical `MSR[POW]` idle-loop fast path. Both 950-frame attract runs are now above
    real time (>1.0x, medians in the benchmark README) with identical checksums
    (`1DBCA925` / `BDE36783`), all M2 tests pass (including new idle-loop, fetch-guard,
    and bus-observer differential tests), and state version 31 is unchanged. Remaining
    wall time is ~40% CPU dispatch/JIT/interpreter/validation work (Phase 3) and ~59%
    TE/DSPP execution (Phase 4).
    Phase 3 (2027-01-02, G2 passed): expanded JIT coverage (inline add/mullw/rlwinm,
    conditional self-loops and branch inlining, all-SPR mtspr, sc, rfi, and Group31
    handlers), bus-observer refresh hook, inline StepCycle fast path and dispatch
    cleanups, PO cache preallocation on PO-mode entry, DAC event ring buffer and
    incremental source index, DSPP operand-template cache, bulk skip-cycle handling,
    and TE span/texture/blend fast paths. G2 synthetic medians are CPU 58.874 ms /
    154.4 MIPS (0 allocations; check `40001010:6A5A2920`), machine 628.6 ms / 4.8238x
    real time (`FFF00118:FFF00118:C0CA990`), steady-state `--warmup 150/200` 0 allocated
    bytes. Both 950-frame attract medians exceed 1.0x (Polystars 11427.9 ms / 1.4004x;
    Total Vice 11658.6 ms / 1.3727x) with unchanged checksums (`1DBCA925` / `BDE36783`),
    and all six 30 s windows are ≥0.95x (Polystars 1.1458x, Total Vice 1.1294x, Battle
    Tryst 1.1991x, Heat of Eleven 0.9675x, Evil Night 1.4638x, Hell Night 1.2897x) with
    identical checksums. Polystars gameplay 28-42 s is 0.8347x (`727BC213`, TE+DSPP
    dominated) and Total Vice 28-40 s is 1.0413x (`1A1A395F`), recorded for Phase 4.
    Phase 4 (2027-01-02, exit met): exact DSPP FIFO/poll-loop and operand-template
    optimizations, scheduler fast paths, broader TE span/texture/destination-blend fast
    paths (precomputed pipeline state, full-range simple samplers, packed tram word
    access, specialized span dispatch), CPU runtime block-link caching normalized
    deterministically on load/save, and an exact poll-loop regression test. Five-run
    medians for every gated §5 scenario are ≥1.19x real time (Polystars A 2.0670x /
    B 1.6955x, Total Vice A 2.0756x / B 1.8184x, Battle Tryst A 1.7905x / B 1.1896x,
    Heat of Eleven A 1.8378x / B 1.4423x / C 1.1921x, Evil Night gameplay 1.6948x,
    Hell Night gameplay 1.5280x) with all anchors/checksums unchanged; single
    boot-to-window passes are 1.55-2.19x. Full solution suite 4193/4193, M2 268/268,
    format and InspectCode clean (0 warnings), state version 31 unchanged.
    Post-Phase-4 follow-up (2027-01-02, two passes): ExecuteBlock ref-readonly
    instruction access and entry-only invalidation check, cached CPU current mode,
    M2Bus code-write observer skip for main-RAM pages without compiled code, DSPP
    pending-skip hoist, local operand skip accumulation, and direct extra-cycle returns
    from ExecuteOne/ParseOperands, TE perspective sampler/blend hoisting, constant-W
    TexCoordGenPerspective, mode-7 point span loop, span-batched DbStatus/texel stats,
    direct byte-addressed tram texel reads, depth-batched four-texel bilinear fetch,
    hoisted tram/PIP array refs in point/bilinear samplers, inlined TE bus/tram/blend
    helpers, dedicated FastMode 0 path, and aligned PIP word stores. Re-sweep five-run
    medians improved 4.4-12.9% versus Phase 4 on every scenario (Polystars A 2.2456x /
    B 1.9393x, Total Vice A 2.1715x / B 1.9269x, Battle Tryst A 1.9648x / B 1.3305x,
    Heat of Eleven A 2.0472x / B 1.6552x / C 1.3237x, Evil Night attract 2.6187x /
    gameplay 1.8293x, Hell Night attract 2.1645x / gameplay 1.7169x); synthetic CPU
    53.42 ms / ~170.2 MIPS, machine 528.57 ms / 5.74x (clean second-pass reruns reached
    53.11 ms and 522.38 ms / 5.80x). Full suite 4193/4193 and M2 268/268 pass,
    format/InspectCode clean, state version 31 unchanged.
    Phase 5 (2027-01-02, exit met): final five-run acceptance sweep put all 13 gated
    scenarios at 1.3176x-2.6372x median (worst single run 1.3056x), with cold
    boot-to-window passes at 1.7579x-2.3840x and unchanged hashes/checksums; synthetic
    medians CPU 53.80 ms (~169.0 MIPS; clean best 53.47 ms / ~170.0 MIPS), solid TE
    26.39 ms, textured TE 9.28 ms, machine 533.10 ms / 5.69x. Final baseline
    `benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json`
    committed and passing the 15% `--baseline` gate. Debug/Release builds clean, full
    suites 4,193/4,193 (M2 268/268), format/InspectCode clean, CLI selftest 21/21 (6/6
    M2), `m2 smoke` all six sets matched, win-x64/linux-x64 bundle smoke passed, and
    desktop `M2SessionRunner`/audio pacing held 1.0002x (Polystars) and 0.9920x (Total
    Vice) with 0 dropped samples/0 underruns on OpenAL Soft's null device. State version
    31 and save/resume bytes unchanged.
    Post-Phase-5 optimization pass (2027-01-02, commit `5e634b85`): span-level generic
    TE destination writers, dedicated 32bpp fast destination writers, inlined/hoisted
    bilinear simple-pip sampling with SSB lookup table, depth-specialized point samplers,
    branchless TexCoordGen shift clamp, and DSPP precomputed static operand templates.
    Five-run medians: Polystars A 2.2831x / B 1.9124x, Total Vice A 2.2248x / B 2.0805x,
    Battle Tryst A 1.9885x / B 1.3512x, Heat of Eleven A 2.1271x / B 1.7008x / C 1.3408x,
    Evil Night attract 2.7817x / gameplay 1.9322x, Hell Night attract 2.2258x / gameplay
    1.7976x (12/13 improved 0.5-6.4%; Polystars B within noise); synthetic solid TE
    26.39 -> 10.32 ms and textured point TE 9.28 -> 5.35 ms; CPU/machine flat. Full
    Debug/Release suites 4,193/4,193, M2 268/268, format/InspectCode clean, state version
    31 and all checksums unchanged.
    Second post-Phase-5 optimization pass (2027-01-02, commit `d153ff87`): unsigned
    `RangeWithin` endpoint check, solid-shaded Z-blend span specialization, per-span
    destination-writer dispatch for point/blend 7 and bilinear/blend 3/7 PerspectiveZ
    spans, inlined cached DSPP static-operand templates (`ParseOperandsFast`), and
    scheduler abort-check early-out. Five-run medians: Polystars A 2.3457x / B 1.9073x,
    Total Vice A 2.3321x / B 2.1440x, Battle Tryst A 2.0483x / B 1.3689x, Heat of Eleven
    A 2.1354x / B 1.7297x / C 1.3564x, Evil Night attract 2.9034x / gameplay 2.0396x,
    Hell Night attract 2.4152x / gameplay 1.8999x (12/13 improved 0.4-7.8%; Polystars B
    within noise; worst single run 1.3318x); synthetic CPU 53.73 ms (~169.2 MIPS), solid
    TE 9.70 ms, textured point TE 5.25 ms, machine 538.00 ms / 5.636x. Full Debug/Release
    suites 4,193/4,193, M2 268/268, format/InspectCode clean, state version 31 and all
    checksums unchanged; 15% baseline gate passes for synthetic and all six local
    950-frame attract modes.
    Third post-Phase-5 optimization pass (2027-01-02, commits `488dc39b` / `29f4870d`):
    generic `WalkEdgesCore<TWriter>` per-triangle destination dispatch in the TE scanline
    loop, zero-length span skip, point PerspectiveZ blend 1/3 span kernels, per-span
    depth-specialized bilinear texel readers for Blend 7/3 and Affine Mode 1, compressed
    TEXLOAD full-word constant runs and bulk MMDMA texture copies, DSPP inline data-RAM
    fast paths with local `ExecuteArithmetic` operand index and exact unrolled
    static-operand copy, and removal of the redundant interpreter `Normal` abort poll.
    Paired TC0 A/B medians against `1fb32fce`: polystar-B -3.2%, totlvice-B -5.9%,
    btltryst-B -4.1%, heatof11-C -3.8%, evilngt-B -3.5%, hellngt-B -3.6%; default-runtime
    paired B runs showed -2.8% to -6.3% on polystar/totlvice/evilngt/hellngt. The five-run
    absolute sweep ran while an unrelated host batch (`XGrid` core-select plus builds) was
    active, depressing raw medians ~5-10% (raw 1.26x-2.68x; synthetic CPU 59.17 ms /
    ~153.7 MIPS vs 53.73 ms quiet) with all checksums unchanged. Full Debug/Release suites
    4,193/4,193, M2 268/268, format/InspectCode clean, state version 31 and all six
    save-state files byte-identical to the pre-pass commit at 500 ms; 15% baseline gate
    passes for synthetic and isolated local 950-frame attract modes. Rejected: JIT RAM
    `Unsafe`/endian rewrite, removing the post-block abort poll, `TexCoordGenPerspectiveW`,
    and cached DSPP arithmetic decode metadata.
  - Remaining/deferred (outside M2-B): `M2-A` deeper title/NVRAM validation and World
    Soccer JAA DEVICE CHECK media, `M2-C` decision-gated hardware extensions, `M2-D`
    release-tag five-bundle evidence, `M2-E` home card-media/PAL edges, optional
    cross-block superblock/direct-call linking, and a real-device desktop M2 audio soak.
    Native fallback was rejected for this cycle by G2.
  - Done when: benchmark baseline/gate is committed, interpreter vs cached/JIT execution
    is differentially clean, and every arcade title has documented real-time coverage or
    a stated gap. **Met 2027-01-02** for the gated Konami M2 §5 scenarios; World Soccer
    JAA remains an explicitly documented non-gated M2-A dependency.

- [ ] **M2-E — Home FZ-35S / prototype track** — **Partial**, P2/P3.
  - Shipped: FZ-35S BIOS boot through DIPIR/OperaFS/`System.m2`; signed `ponponland`
    banner/attract/Start+A progression checkpoints; two-field 480i interlace; LCCD
    CD/subcode/speed-pitch; home control port with pad chain and mouse/glasses/
    analog-stick/steering-wheel/light-gun/splitter/keyboard pods; SplitterJr RTC/NVRAM,
    MicroSlot/MicroCard, PCMCIA, CDE DMA/GPIO/unique-ID, and TE regular `TEXLOAD`;
    Oldsmobile disc 2 and unsigned prototype checkpoints.
  - Remaining:
    - [ ] **Owner decision (unsigned prototypes):** `multimega`, `poly-wip4`, and
      `shootr2d` stop at the retail-RSA `Please Wait` screen. Choose either a
      signed-media-only scope (document them as unsupported for now) or explicitly
      approve investigation of the RSA/protection path; no bypass work starts without
      that decision.
    - [ ] Physical/signed MicroCard and PCMCIA card media validation and persistence.
    - [ ] Host-side pad audio routing; PAL/vertical-interpolation refinement.
    - [ ] Home EEPROM/NVRAM behavior (SplitterJr RTC/NVRAM; arcade NVRAM is owned by
      `M2-A`).
    - [ ] Broader prototype media validation: Oldsmobile disc 2 partial boot, Oldsmobile
      disc 1 missing/nodump, and `imsa racing.chd` 16-byte-shifted dump.
  - Done when: the owner decision is recorded, home-track exit criteria for saved media,
    storage, video, NVRAM, and prototype coverage are met or documented as gaps, and
    results are recorded without blocking arcade delivery.

- [ ] **M2-C — Hardware-accurate extensions** — **Candidate (decision-gated)**, M/L.
  - Matching MAME is the baseline; implement beyond it only when required by a title or
    explicitly prioritized. TE `long`/`point` vertex formats are also unsupported in
    MAME, so they do not block MAME parity. Remaining: TE long/point vertex formats,
    LOD/filter variants, Z/blend/color corrections, TE timing/DMA/cache model; remaining
    CDE register/control quirks; VDU PAL/raw raster timing and vertical interpolation
    filtering.

---

## 3. Completed baseline

**v1.28.3** is the current baseline (v1.28.2 features plus DirectInput enumeration-worker
shutdown crash handling (#71391), CLI trace-observer detachment before hardware dump
(#71386), secure-token process drain hardening, and CHDSharp 1.7.10/analyzer updates).
**v1.28.2** was the prior baseline (v1.28.1 features plus the Windows ReShade overlay
mouse-input fix on the DXGI flip-model OpenGL path, with the WGL drawable placed behind
the present window as a surface-sized child so ReShade resolves its render HWND and
cursor coordinates, plus `DefWindowProcW`). **v1.28.1** was the prior baseline (v1.28.0
features plus the three-step Escape shortcut, stopping-core save/load handling, netplay
corrupt-disc error reporting, and the OpenAL shutdown-warning classification). **v1.28.0** was the prior baseline (v1.27.0
features plus the native Windows OpenGL child surface with DXGI flip-model presentation
and WGL fallback, `--library`, frame submission before rewind/host capture work, background
DirectInput hot-plug enumeration, and review fixes for IPC framing, orphan cheat cleanup,
secure-token process handling, and soak/true-2x tooling). **v1.27.0** was the prior
baseline (v1.26.0 features plus editable per-game config JSON
files with loose release seeds and seed-revision updates, per-game save-state/autosave
directories, expanded per-game emulation overrides, -512..512 ms audio sync, Street
Fighter II overscan, and deep-review hardening for config persistence, export/import,
legacy migration, and compatibility recommendations). **v1.26.0** was the previous baseline (v1.25.1 features and fixes
plus four-player encrypted netplay, the ARM60 GDB stub, Windows D3D11 GPU hardware-encoder
recording, and the TAS quality pass). **v1.25.1** was the prior baseline (v1.25.0
features plus the deep-review bug fixes, per-game overscan/right-click library menus,
and published Windows setup installers):

- **Compatibility:** 414 unique titles soaked at 30,000 frames (60,000 for known-slow
  titles), a 378-title beyond-title matrix, **375 playable**, 0 `Behind`, 0 `Regression`.
- **Desktop:** Avalonia shell with a paged library, covers, favorites, playtime, metadata
  cache, BIOS/NVRAM managers, ten save slots with thumbnails, rolling autosave/auto-resume,
  rewind/fast-forward/run-ahead, cheats, TAS movies/timelines, screenshots/gallery/GIF/WAV/
  MP4, eight-player PBUS devices, per-device controller mapping profiles,
  RetroAchievements, direct-IP and lobby netplay, per-game profiles, a read-only
  hardware inspector, verified automatic updates, live audio endpoint recovery, and nine
  UI locales.
- **Core:** ARM60 interpreter plus experimental JIT, CLIO, MADAM/CEL, VDLP, SPORT, DSP,
  XBUS, CD-ROM, ODE virtual-disc guest API, NVRAM, Quartz state v4, exact NTSC/PAL
  timing, CHD/CDI/NRG/MDS/CCD and ZIP/7z containers, physical optical drives, and CD-DA.
- **Release:** five self-contained bundles, unsigned Windows x64/arm64 Inno Setup setup
  installers built and published by the release workflow, Linux
  `.deb`/`.rpm`/AppImage/Flatpak, AUR PKGBUILD, SHA-256 manifests, and the unsigned
  download/verify/stage/restart updater with rollback.
- **3DO M2 sibling core (merged into `master` 2027-01-01):** pure C# `FiveDo.M2`
  project with 246 M2 tests (4,090 solution tests; machine state version 30), covering
  PPC602 interpreter/JIT/PO-TLB, BDA/VDU/TE/audio/CDE/MPEG, all six Konami arcade sets
  through attract and gameplay checkpoints, the FZ-35S/home-prototype boot/storage/input
  track, and desktop/CLI/library/diagnostics/bundle integration. Remaining work is
  `M2-A`, `M2-C`, `M2-D`, and `M2-E` in §2.9.

Detailed current evidence is in [Status.md](Status.md), [Compatibility.md](Compatibility.md),
[TestCorpus.md](TestCorpus.md), and [KnownIssues.md](KnownIssues.md). Detailed pre-2026-12-11
history remains in git history; the checklist below is the current record.

---

## 4. Completed features

### 4.1 Compatibility, quality, and audio

- [X] **QUAL-03A** — BladeForce: Training Mission, Recon Maps, and Supply Depot reached.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03B** — Jurassic Park Interactive: Security Systems / Security Tracking opened.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03C** — Off-world Interceptor: pre-mission shop and first mission.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03D** — PGA Tour 96: Golf Bag / Pro Info cycle and Hole 1.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-05A** — Alone in the Dark: room exploration through 30,000-35,000 frames.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **AUD-01** — 10-minute Windows real-time audio soak, null and real devices, 0 drops.
  Evidence: [Performance.md](Performance.md).
- [X] **AUD-02** — Linux real-device audio soak on bare metal.
  Evidence: [Performance.md](Performance.md).
- [X] **AUD-03** — Live audio endpoint hot-plug and Bluetooth reconnect recovery:
  resilient `TryCreateLive`, 250 ms health checks (`ALC_EXT_disconnect`, Windows Core
  Audio default-endpoint polling, queue/source health), in-place reopen without resetting
  the machine, explicit-device fallback to the default with 500 ms retry, missing-device
  wait/start, desktop OSD + CLI log notices, and zero leaked sessions/sources/buffers.
  Evidence: [Audio.md](Audio.md), [KnownIssues.md](KnownIssues.md),
  `OpenAlAudioOutputRecoveryTests`, `OpenAlAudioOutputTests`.
- [X] **UX-64** — Pitch-preserving live time stretch at 0.5x/2x/4x with a configurable
  mute threshold, raw capture/hash isolation, and allocation-free WSOLA.
  Evidence: [Audio.md](Audio.md), [Configuration.md](Configuration.md),
  [UserGuide.md](UserGuide.md).
- [X] **ACC-03** — CD subcode support (2352+96 wire size, Q packing, CRC).
  Evidence: [TestCorpus.md](TestCorpus.md).

### 4.2 Core, storage, and media

- [X] **SYS-22** — Disc image conversion between ISO/BIN/CUE/CHD from the CLI.
  Evidence: [CliReference.md](CliReference.md).
- [X] **SYS-23** — Windows DirectInput/generic-HID gamepad physical validation.
  Evidence: [Compatibility.md](Compatibility.md).
- [X] **SYS-24** — CDI and NRG read-only disc images with standalone readers.
  Evidence: [KnownIssues.md](KnownIssues.md), [TestCorpus.md](TestCorpus.md).
- [X] **SYS-25** — Live CPU-clock changes at the next frame boundary.
  Evidence: [Performance.md](Performance.md).
- [X] **SYS-26** — Movie verification fixed for multi-disc/emulated frame spans.
  Evidence: [Status.md](Status.md).
- [X] **SYS-28** — Physical-disc stall verification on the re-burned CD-R.
  Evidence: [Compatibility.md](Compatibility.md).
- [X] **SYS-30** — Disc patch manager: IPS/BPS with CRC/SHA checks, atomic output, CLI and
  desktop profiles. Evidence: [DiscPatches.md](DiscPatches.md).
- [X] **SYS-31** — ODE virtual-disc guest API: Opera's ODE CD commands (`0x93`,
  `0xC0`-`0xC5`, `0xD1`, `0xE0`-`0xE8`, `0xF0`), 2048-byte TOC list/window, playlist
  launch/restart drain, sandboxed guest file/buffer commands, save-state blocking, CLI
  `--ode-root`, and desktop **Settings > Paths > ODE virtual disc root** with the
  post-frame launch callback. A real 3DO ODE Menu (`v2026-11-07`) run browsed a
  `Homebrew/` folder through `0xC0`/`0xD1`, wrote its `_odemenu` index/settings through
  guest file commands, and launched `Controller Test.iso` via `0xC3`/`0xC4`/`0xC5`;
  the cold-reset title matched the standalone homebrew hash/PC. Status-only ODE
  responses raise `PollStatus` until drained, and the CLI launch path clears DRAM before
  reset. Evidence: [TestCorpus.md](TestCorpus.md) 1.1dh,
  [Compatibility.md](Compatibility.md) 10.29, [PortingNotes.md](PortingNotes.md) 12.39,
  `CdromOdeTests`, `CoreRunnerTests`, `AppSettingsStoreTests`.
- [X] **SYS-32** - xdelta3/VCDIFF patch support with LZMA/DJW secondary compression,
  per-window Adler-32, application-header SHA-256 checks, `disc patch inspect`, committed
  real-encoder fixtures, and CHD sources/outputs through extract-patch-re-encode.
  Evidence: [DiscPatches.md](DiscPatches.md), [CliReference.md](CliReference.md).

### 4.3 Desktop, library, input, and accessibility

- [X] **UX-09** — Nine embedded localization catalogs, language settings, `--locale`.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-25** — Session focus behavior: pause or release input on focus loss.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-28** — Metadata providers and media cache with deterministic failure handling.
  Evidence: [Metadata.md](Metadata.md).
- [X] **UX-29** — Sandboxed Lua input scripting and the input timeline.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-30** — 4DO `.4dosav` best-effort import/export.
  Evidence: [SaveStates.md](SaveStates.md).
- [X] **UX-31** — Controller preview in Input Bindings.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-32** — Display-sleep inhibition while a game runs.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-33** — Patterned GPU void bars.
  Evidence: [Video.md](Video.md).
- [X] **UX-34** — BIOS discovery and first-run offer.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-35** — `5do-cli doctor` host report.
  Evidence: [CliReference.md](CliReference.md).
- [X] **UX-36** — Startup preflight for partial extractions and missing native libraries.
  Evidence: [KnownIssues.md](KnownIssues.md).
- [X] **UX-38** — MP4 H.264/AAC video recording with an external FFmpeg.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-39** — Library 2.0: details pane, metadata lookup, facets, collections,
  hidden/random, screenshot gallery, multi-disc sets, achievement progress.
  Evidence: [UserGuide.md](UserGuide.md), [Metadata.md](Metadata.md).
- [X] **UX-40** - Compatibility panel: embedded catalog, grades, notes, recommended
  settings, apply without replacing explicit overrides. Curated 4DO game-ID timing and
  overscan recommendations auto-apply when `AutoGameFixes` is enabled and no per-game
  profile exists.
  Evidence: [Compatibility.md](Compatibility.md), [KnownIssues.md](KnownIssues.md).
- [X] **UX-41** — Input polish: hotkey remapping, direct gamepad hotkeys, dead zone,
  trigger threshold, stick curve, named profiles, per-game profiles, Set All/Clear All,
  optional rumble. Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md).
- [X] **UX-42** — RetroAchievements 2.0: badges, in-game overlay, remote leaderboard
  entries and official links, unofficial sets, screenshot on unlock, durable offline
  unlock and leaderboard queues, leaderboard browser. Bonus/specialty/exclusive subsets
  remain blocked by the API (see §5). Evidence: [RetroAchievements.md](RetroAchievements.md).
- [X] **UX-43** — Privacy/trust: bug-report and statistics toggles, payload preview,
  secure token storage (DPAPI/Keychain/libsecret), clear-token action.
  Evidence: [Privacy.md](Privacy.md).
- [X] **UX-44** — Accessibility/couch UI: dark/light/high-contrast themes, 100-200% scale,
  screen-reader labels/live regions, controller-only navigation, larger Deck layout.
  Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md).
- [X] **UX-45** — Window/display QoL: remembered geometry, start-fullscreen, monitor
  selection, integer scaling, aspect presets, display-sleep inhibit.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-46** — Save-state QoL: ten slots, thumbnails, names/notes, filtering/search/
  sorting, rolling autosave/auto-resume, opt-in newest manual slot, 4DO state import/export.
  Evidence: [SaveStates.md](SaveStates.md).
- [X] **UX-47** — Slow motion 0.5x/0.25x with hotkey, menu, quick-menu button, audio mute,
  hardcore/netplay blocking. Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-48** — RAM search/freeze and persisted scan documents; CLI `cheat search`.
  Evidence: [Cheats.md](Cheats.md), [CliReference.md](CliReference.md).
- [X] **UX-49** — Screenshot extras: tags/notes, PNG/JPEG/WebP, gallery filters/export/
  compare/delete, GIF/WAV/MP4. Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-50** — TAS multi-player movie editor, input recorder/timeline for players 1-6.
  Quality pass (2026-12-18): packet-preserving edits keep Opera-chain format, peripheral
  records, and ports 7-8; pointer tokens are rejected in timelines; timeline application
  clears the emulated span; verification rejects movies without completion evidence;
  desktop recording/playback uses the emulated frame span, atomic stop-evidence capture,
  zero-frame cancel, mismatch warnings, and finish verification; editor errors are
  reported and edited rows refresh in place.
  Evidence: [Tas.md](Tas.md), [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md),
  [KnownIssues.md](KnownIssues.md), [TestCorpus.md](TestCorpus.md) 1.1ds.
- [X] **UX-51** — Runtime game-patch manager: `GamePatchDocument` at
  `patches/<gameId>.json` plus `global.json`, imported files deduplicated by SHA-256, a
  sparse `PatchOverlay`/`PatchedDiscSource` that applies IPS/BPS/xdelta3 in memory at
  boot, groups/authors/notes, ordering and source/target-chain conflict validation, and a
  stable patch-set hash. CLI `patch list|enable|disable|remove|import|inspect|scan|verify`
  and repeatable `run --patch`; **Disc > Game Patches...** desktop window, library
  **Patched** badge, and Game Details row. The hash is stored in save-state format v4 and
  movie headers, included in the netplay content fingerprint, and suspends
  RetroAchievements hardcore for patched sessions. A real 600-frame ISO boot confirmed
  an unchanged source image and deterministic patched frame/PC/patch-set results.
  Evidence: [GamePatches.md](GamePatches.md), [CliReference.md](CliReference.md),
  [UserGuide.md](UserGuide.md), [SaveStates.md](SaveStates.md), [Tas.md](Tas.md),
  [Configuration.md](Configuration.md), `GamePatchTests`, `CliGamePatchTests`,
  `LibraryPatchesTests`, `SaveStateTests`, `MovieVerifierTests`, `NetplayCodecTests`.

- [X] **UX-52** — Read-only DRAM/VRAM memory viewer with paging, follow-PC, region labels,
  text/hex/8/16/32-bit search, copy, add/freeze-as-cheat, frame-end emulation-thread
  snapshots, and CLI `memory read|search`.
  Evidence: [Cheats.md](Cheats.md), [CliReference.md](CliReference.md),
  [UserGuide.md](UserGuide.md), [Performance.md](Performance.md) §8.12.
- [X] **UX-67** — Read-only live hardware inspector for ARM60 registers/CPSR/mode, CLIO
  timers/interrupts/registers, MADAM CEL/DMA/PLUT/PBUS state, SPORT, DSP, CD-ROM, and the
  memory map, with pause/resume, frame step, JSON snapshots, frame PNG capture, and
  diagnostics-bundle attachment. CLI `run --hardware-dump` and
  `diagnostics bundle --hardware` expose the same snapshot. Values match the live machine
  and serialized snapshots re-open deterministically. Evidence:
  [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md),
  [Diagnostics.md](Diagnostics.md), `HardwareInspectorTests`,
  `DiagnosticsBundleTests`, `CliProcessTests.Run_HardwareDump_WritesTheInspectorSnapshot`.
- [X] **UX-54** — Recording settings: the MP4 recorder reads FFmpeg's encoder list at
  start, selects an explicit codec or Auto, and honours quality preset, average bitrate,
  native or 640x480/960x720/1440x1080 resolution, and source or decimated 10-60 fps
  capture. GIF frame rate is configurable, all values persist in `settings.json`
  (schema 14), Settings > Video > Recording exposes them, and `run` adds
  `--record-codec`, `--record-bitrate`, `--record-resolution`, `--record-mp4-fps`, and
  `--record-gif-fps` while reporting the effective encoder/rate/size/bitrate in text and
  JSON. A requested codec that FFmpeg lacks throws
  `RecordingCodecUnavailableException`.
  Evidence: [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md),
  [Video.md](Video.md), [KnownIssues.md](KnownIssues.md), [TestCorpus.md](TestCorpus.md),
  `Mp4RecorderTests`, `AppSettingsStoreTests`, `CliRecordingTests`.
- [X] **UX-55** — Per-game user notes: a private `Notes` field in `LibraryState`
  (version 3 with in-place version 1/2 migration), editable in Game Details and Game
  Metadata, visible in the details pane and library tooltip, matched by library search,
  and exposed through CLI `library note` (`--set`, `--clear`, `--query`, `--state`).
  Provider metadata and user notes stay separate.
  Evidence: [Compatibility.md](Compatibility.md) §10.5C,
  [Configuration.md](Configuration.md), [CliReference.md](CliReference.md),
  [UserGuide.md](UserGuide.md), `LibraryNotesTests`, `CliLibraryNoteTests`,
  `LibraryItemTests`.
- [X] **UX-56** — Performance overlay: rolling frame-time graph, p50/p95/p99/max/dropped
  statistics, optional core/GPU/present/audio lines, persisted position/opacity/scale,
  allocation-free monitor, and unchanged 600-frame hash `0x76175DC5`.
  Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md),
  [Performance.md](Performance.md) §8.12.
- [X] **UX-58** — Library compatibility badge, filter, and sort: a coarse
  `CompatibilityGrade` (`Unknown`/`Playable`/`Unplayable`) mapped from the embedded catalog
  grade, a **Playable**/**Unplayable** card badge and list column, header filters, a
  **Compatibility** sort, and CLI `library list --compat`. The 4DO known/unknown badge and
  the `GameCompatibility` fix mapping are unchanged.
  Evidence: [Compatibility.md](Compatibility.md) §5.1, [CliReference.md](CliReference.md),
  [UserGuide.md](UserGuide.md), `LibraryCompatibilityTests`, `LibraryItemTests`,
  `CliLibraryListTests`.

- [X] **UX-61** - Game completion tracking and Continue shelf: `LibraryCompletionStatus`
  (`Unset`/`Playing`/`Completed`/`Abandoned`) and `CompletedAtUtc` in `LibraryState`
  (version 2 with in-place version 1 migration), library badges plus
  Playing/Completed/Abandoned filters and a Completion sort, completion editing in Game
  Details, CLI `library completion`, and a Continue shelf that boots the most recently
  played game with its newest manual slot or the rolling autosave (manual wins a tie).
  Also fixed the cover-resolution in-place update that dropped user decorations from
  visible cards.
  Evidence: [Compatibility.md](Compatibility.md) §10.5A, [Configuration.md](Configuration.md),
  [CliReference.md](CliReference.md), [UserGuide.md](UserGuide.md),
  `LibraryCompletionTests`, `ContinueShelfTests`, `CliLibraryCompletionTests`,
  `LibraryItemTests`.

- [X] **UX-62** - Per-game data cleanup and disk usage: a host `GameDataService` that
  measures save states, screenshots, recordings, cheats, patches, covers, and metadata
  (including path-keyed library-state migration), scoped deletion, local cover/folder
  actions, and a dry-run-first orphan scan. Game Details and **Disc > Manage Game Data...**
  open the new manager; CLI `library data --game` and `library clean --dry-run/--confirm`
  expose the same inventory. User-owned patch and cover files outside the managed folders
  and the shared online cover cache are refused.
  Evidence: [CliReference.md](CliReference.md), [UserGuide.md](UserGuide.md),
  `GameDataUsageTests`, `CliLibraryDataTests`.

- [X] **UX-63** — Turbo/autofire and macro bindings: per-player/per-button turbo at
  2-30 Hz with Hold/Toggle modes, frame-aligned macro playback of recorder scripts,
  profile persistence, hardcore suppression, and an Input Bindings tab.
  Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md),
  [KnownIssues.md](KnownIssues.md), [TestCorpus.md](TestCorpus.md).

- [X] **UX-65** — Local IPC control socket: an opt-in `IpcControlServer` in the host
  speaks newline-delimited JSON over a Windows named pipe or a Unix domain socket scoped
  to the data directory, with a 256-bit `ipc/control.token`, constant-time comparison,
  request/response limits, typed errors, and no TCP listener. The desktop implements
  `IIpcSessionControl` (status, game, frame, fps, paused, start/stop/pause/resume,
  save/load slot, screenshot, cheat list/toggle, patch list/toggle) and exposes
  **Settings > Automation**; `5do ipc` adds the client plus `info`, `token`, and `call`.
  Range checks, framing, authentication, concurrency, and command tests pass.
  Evidence: [IpcControl.md](IpcControl.md), [CliReference.md](CliReference.md),
  [Configuration.md](Configuration.md), [Privacy.md](Privacy.md),
  `IpcControlSocketTests`, `CliIpcTests`, `IpcPatchControllerTests`.

- [X] **UX-68** - ARM60 GDB stub: an opt-in loopback `ArmGdbStub` in the host exposes
  r0-r15/CPSR, CPU-visible memory, execution breakpoints, single-step, continue, Ctrl-C
  interrupt, detach, and stop reasons over the GDB Remote Serial Protocol; the CLI adds
  `--gdb <port>`, Settings > Automation adds `GdbStubEnabled`/`GdbStubPort` (schema 17),
  and GDB-target XML describes the big-endian ARM core. Breakpoints use the interpreter
  fallback and explicit JIT invalidation. Evidence: [GdbStub.md](GdbStub.md),
  [CliReference.md](CliReference.md), [Configuration.md](Configuration.md),
  [Diagnostics.md](Diagnostics.md), [TestCorpus.md](TestCorpus.md) 1.1do,
  `ArmGdbStubTests`, `AppSettingsStoreTests`. Real `gdb-multiarch` 12.1 acceptance on
  Jingles Defense homebrew (`jdef.iso`) and `panafz1.bin` passed attach/registers/memory/
  step/breakpoint/continue/detach with the resumed 300-frame run completing at PC
  `0x0000072C`, frame hash `0xACE174D4`.
- [X] **UX-57** - Per-game all-settings page: renderer, output resolution, filter,
  aspect/custom aspect, overscan crop (L/T/R/B), vsync, audio device, volume, input-device
  and active-input overrides, CD-DA volume/mute, and the emulation controls (video region,
  ARM timing, CLIO timers, CEL timing, CD timing, CD speed, CPU clock, memory layout, CPU
  backend, random seed, fix mode, high-resolution, true 2x CEL, deinterlace, Opera
  DIPIR/soft reset, SWI HLE, run-ahead, frame delay, VRR, audio sync, NVRAM storage/version,
  and BIOS MD5). Every control has explicit Use global/reset actions and right-click
  access from library cards, Continue-shelf buttons, and Game Details. Per-game overrides
  win over global settings, stored profiles, and recommendations. The page keeps theme,
  UI scale, and paths global; the CLI `settings game show|set|clear` exposes the same
  fields and precedence. **Disc > Per-Game Settings...** also targets the selected library
  game when one is selected, falling back to the current disc only when no library game is
  selected.
  Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md),
  [CliReference.md](CliReference.md), `GameSettingsOverridesTests`,
  `CliGameSettingsTests`.
- [X] **Library infinite scroll, persisted view mode, and settings folder** - the
  **Load more** footer is replaced by automatic scroll-near-end batch loading in grid,
  list, and coverless list modes (initial 30, batches of 100); `LibraryViewMode`
  persists the layout (`Grid`, `List`, `CoverlessList`) in `settings.json` (schema 19,
  with legacy `LibraryGridView` migration); **Settings > Open Settings Folder** opens the
  active data directory. Evidence: [UserGuide.md](UserGuide.md),
  [Configuration.md](Configuration.md), `AppSettingsStoreTests`, `LibraryViewModesTests`.
- [X] **UX-59** — Visual patch creator: the Game Patches window creates disc-file or
  RAM-code entries, edits metadata/order/kind, validates files and codes against the
  clean image, imports/exports patch documents, and applies RAM codes once at boot.
  Disc-only patch-set hashes remain unchanged; RAM entries extend the hash.
  Evidence: [GamePatches.md](GamePatches.md), [UserGuide.md](UserGuide.md),
  [CliReference.md](CliReference.md), `GamePatchRamTests`, `GamePatchTests`.
- [X] **UX-71** — Per-device controller mapping: stable backend-scoped device IDs
  (`xinput:slotN`, `dinput:<guid>`, `evdev:<bus>:<vendor>:<product>:<version>:<discriminator>`,
  `iokit:<vendor>:<product>:<location>[:serial]`), `InputProfile.DeviceProfiles` with
  optional player assignment and per-device gamepad overrides, global-profile fallback,
  hot-plug routing by device ID, and the Input Bindings **Device** selector plus
  **Detect and map...** wizard with player assignment and remove-profile actions.
  Device profiles round-trip through named, exported, and per-game input profiles;
  settings schema 16 preserves old files with an empty map. Evidence:
  [TestCorpus.md](TestCorpus.md) 1.1dn, [Configuration.md](Configuration.md) §3,
  [UserGuide.md](UserGuide.md), [Compatibility.md](Compatibility.md) §4 and §10.30,
  `GamepadDeviceProfileTests`, `GamepadDeviceIdentityTests`,
  `GamepadDeviceRoutingTests`, `AppSettingsStoreTests`.

### 4.4 Video and presentation

- [X] **VID-16** — VDLP pixel formats 0RGB1555, RGB565, XRGB8888.
  Evidence: [Video.md](Video.md).
- [X] **VID-17** — Void-area patterns: checker, grid, scanline brushes.
  Evidence: [Video.md](Video.md).
- [X] **VID-18** — Automatic blank-border crop with 25% edge limit and hysteresis.
  Evidence: [Video.md](Video.md).
- [X] **VID-19** — Opt-in true-2x CEL high-resolution spike; residual tracked by `VID-20`.
  Evidence: [HighResolutionCelResearch.md](HighResolutionCelResearch.md).
- [X] **VID-20** — True 2x production completeness: mode-aware native/wide sampling, CEL
  clip cap, exact bitmap/SPORT views, CPU framebuffer-read contract, VDL/Sport/VRAM
  diagnostics, 378-title/50-title paired evidence, and per-title residuals.
  Evidence: [TestCorpus.md](TestCorpus.md) 1.1di,
  [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1, [Video.md](Video.md),
  [KnownIssues.md](KnownIssues.md), `docs/data/vid20-true2x-corpus.csv`.
- [X] **VID-22** — High-refresh frame interpolation.
  Evidence: [Video.md](Video.md), [Performance.md](Performance.md).
- [X] **VID-23** — GPU zero-copy hardware-encoder recording: an opt-in `Gpu` MP4 backend
  renders the VDL frame on an offscreen Direct3D 11 renderer and submits its output texture
  to a Media Foundation hardware H.264 encoder (NVENC/QSV/AMF selected from the registered
  hardware MFTs and active adapter) as DXGI surface samples through a bounded GPU texture
  ring and worker thread, with no per-frame CPU BGRA assembly or raw-video pipe. The GPU
  frame is dropped (counted) when the ring is full; the existing FFmpeg raw-BGRA recorder
  remains the default and universal fallback (including explicit software codecs), and
  audio stays on the existing WAV/AAC mux path. CLI `--record-backend ffmpeg|gpu`, desktop
  **MP4 backend** (schema 18 `Mp4Backend`), fallback reporting, and per-frame
  submit/encode/drop/queue stats are exposed in text/JSON/logs. Evidence: 600-frame
  Lemmings (USA) and Road Rash (USA) Windows GPU runs matched FFmpeg-path frame hash/PC,
  0 drops, 600 frames at native 320x240 and 300 frames at 1440x1080/30 fps, GPU-vs-CPU
  decoded PSNR 62.2 dB average; [TestCorpus.md](TestCorpus.md) 1.1dq,
  [Video.md](Video.md) §8, [Performance.md](Performance.md) §8.13,
  [CliReference.md](CliReference.md), [Configuration.md](Configuration.md),
  [UserGuide.md](UserGuide.md), [KnownIssues.md](KnownIssues.md),
  `GpuMp4RecorderTests`, `Mp4RecorderTests`, `CliRecordingTests`, `AppSettingsStoreTests`.
- [X] **VID-24** - Windows native OpenGL child surface and flip-model presentation
  (issue #33): a click-through Win32 child HWND owns a separate WGL 3.3 context and
  presents through a DXGI `FLIP_DISCARD` swapchain when `WGL_NV_DX_interop` is available
  (WGL `SwapBuffers` fallback, local `opengl32.dll` ReShade-style injector swap-hook
  path, and ANGLE UI isolation when a local proxy is present). `FIVEDO_GL_PRESENT`
  overrides the path; `--library` opens the library without auto-resuming the last disc.
  Evidence: [Compatibility.md](Compatibility.md) §10.36, [Video.md](Video.md),
  [KnownIssues.md](KnownIssues.md), [UserGuide.md](UserGuide.md),
  [Configuration.md](Configuration.md), `GlPresentationOptionsTests`,
  `GlBackendOptionTests`, `FrontendStartupTests`.
- [X] **VID-25** - Post-v1.27.0 deep review: fixed native OpenGL resize/hidden/ANGLE
  fallback lifecycle, ODE run-ahead/rewind startup, GPU renderer re-init/resize/Vulkan
  surface-loss and GPU MP4 lifecycle races, MARIA packed-scale repeats, prefetched game
  patches and precedence/validation, disc-cache cleanup, archive CUE probing, IPC
  response framing, orphan cheat detection, secure-token process/Keychain handling,
  OpenAL fallback/ring reset, WAV tap overflow, diagnostics scrubbing, soak/true-2x
  tooling, and macOS packaging errors. Evidence: [Compatibility.md](Compatibility.md)
  §10.37, [KnownIssues.md](KnownIssues.md), and the regression tests added in this
  release.
- [X] **VID-26** - Post-v1.28.0 maintenance: three-step Escape shortcut (exit fullscreen
  and pause, stop the game and open the library, close 5DO), stopping-core save/load
  handling (#71232), netplay corrupt-disc error dialog (#71195), and OpenAL
  shutdown-warning confirmation (#71231). Evidence:
  [Compatibility.md](Compatibility.md) §10.38, [WhatsNew.md](WhatsNew.md),
  `EscapeQuitPolicyTests`, `NetplayDiscIdentityTests`.
- [X] **VID-27** - Windows ReShade overlay mouse input on the DXGI flip-model OpenGL path
  (#34): keep the local `opengl32.dll` proxy's WGL drawable as a visible child of the
  Avalonia top-level at the game-surface bounds behind the flip-model present window so
  ReShade resolves its render HWND with `EnumChildWindows` and maps cursor coordinates
  with `ScreenToClient`; use `DefWindowProcW` for Unicode captions. Evidence:
  [Compatibility.md](Compatibility.md) §10.39, [WhatsNew.md](WhatsNew.md), Windows
  `--gl-probe` with the local ReShade proxy (`ok=true`, `DXGI flip-model + WGL swap
  hook`).
- [X] **VID-28** - Post-v1.28.2 crash-report maintenance: DirectInput enumeration-worker
  shutdown stores a worker only after `Start()` succeeds and treats unstarted threads as
  stopped (#71391); CLI trace observers and FIQ handlers detach before trace writers close
  so `--hardware-dump` can snapshot CLIO without writing to a disposed stream (#71386);
  secure-token drain timeout/fixture hardening; CHDSharp 1.7.10 and analyzer updates.
  Evidence: [Compatibility.md](Compatibility.md) §10.40, [WhatsNew.md](WhatsNew.md),
  [TestCorpus.md](TestCorpus.md) 1.1ec, `DirectInputGamepadSourceTests`,
  `Run_HardwareDumpWithTraceWriters_WritesBothOutputs`.

### 4.5 Netplay

- [X] **NET-01** — Direct-IP netplay: TCP handshake/state transfer, UDP delay lockstep,
  reconnect, CLI host/join, desktop dialog, 36,000-frame and packet-loss evidence.
  Evidence: [NetplayProbe.md](NetplayProbe.md), [UserGuide.md](UserGuide.md).
- [X] **NET-02** — VPS lobby and NAT traversal: emulator-agnostic GameLobby server, room
  and join codes, WebSocket signaling, TCP control relay, UDP rendezvous/punch/relay,
  rate limits, quotas, health, admin dashboard, 5DO transport, desktop/CLI lobby,
  headless probe, reconnect finish-race handshake, and hard-cut socket-error handling.
  Production v2 deployment and automated origin-certificate renewal completed
  2026-12-18: GameLobby protocol v2 is live on the VPS IIS site with protocol bounds 2,
  and CertifyTheWeb 6.0.18 auto-renews the `lobby.purelogiccode.com` Let's Encrypt
  certificate over HTTP-01 and automatically rebinds the IIS SNI binding (certificate
  `C12B0561169D505CD0D202B30C6DDA74DB11E273`, valid to 2027-03-17). A fresh cross-NAT
  Windows x64 host / Azure `linuxarm-test` join completed 3,000 Road Rash frames after
  a 12-second join pause and reconnect on both the direct path (room `9NJVEE`, frame
  hash `0x83C07082`) and forced-relay path (room `K4T9L5`, frame hash `0x83C07082`),
  with both peers `ok=true` and `reconnects=1`; a targeted router-level UDP blackhole
  also reconnected and completed (room `VQVLK5`, 3,000 frames, `0x83C07082`). The
  reconnect path exposed and fixed a join-side frame-accounting bug (rebased joins now
  count progress from the host state frame; `NetplayReconnectAccountingTests`, netplay
  filter 95/95). `FiveDo.LobbyProbe --emulator xgrid --relay` completed production room
  `YXH79Y` on `path=Relay`. Evidence: [TestCorpus.md](TestCorpus.md) 1.1dr,
  [Compatibility.md](Compatibility.md) §10.21, [Lobby.md](Lobby.md), [KnownIssues.md](KnownIssues.md),
  `NetplayReconnectAccountingTests`; GameLobby `docs/Lobby.md`,
  `packaging/windows/enable-lobby-certificate-renewal.ps1`.
- [X] **NET-03** - Netplay social QoL: chat (desktop window/OSD, CLI stdin relay),
  Good/Fair/Poor quality, handshake RTT, delay recommendation, fresh-session and reconnect
  automatic delay negotiation, invite links.
  Evidence: [Lobby.md](Lobby.md), [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md).
- [X] **UX-66** - Four-player netplay and spectator mode: lockstep supports 2-4 players
  with a host star relay, per-player input delays, PBUS slot assignment, read-only
  spectators, and host state re-sync on reconnect; lobby v2 adds slots 1-3 and spectator
  slots 128-129 with host-star rendezvous and relay routing. Four-player plus spectator
  CLI sessions completed on direct and forced-relay paths with matching deterministic
  frame/audio hashes; pointer-device and save-state limits are documented in
  [Lobby.md](Lobby.md) §7 and [KnownIssues.md](KnownIssues.md).
  Evidence: [Lobby.md](Lobby.md), [CliReference.md](CliReference.md), [UserGuide.md](UserGuide.md).
- [X] **UX-69** - Encrypted netplay transport: lobby HTTP/WebSocket require HTTPS/WSS
  with explicit LAN-debug opt-in, TCP relay uses one-time challenge/HMAC proofs, UDP
  lobby control is signed/replay-protected, and 5DO control/state/game/chat traffic uses
  ECDH P-256 + HKDF + AES-256-GCM authenticated by the TLS room secret (or optional
  `--netkey`, with explicit `--plaintext-lan` opt-out). Downgrade, tamper, replay, and
  wrong-key refusal tests cover both control and datagram layers. Threat model and
  limits are in [Lobby.md](Lobby.md) §7 and [KnownIssues.md](KnownIssues.md).
  Evidence: [Lobby.md](Lobby.md), [CliReference.md](CliReference.md), [Status.md](Status.md).

### 4.6 Platform and release

- [X] **PLAT-02** — Linux x64 GPU presentation, 1920x1080 sharp-bilinear probe.
- [X] **PLAT-03** — macOS arm64 runtime validation.
- [X] **PLAT-04** — Windows/Linux arm64 hardware validation.
- [X] **PLAT-07** — Frontend NativeAOT audio validation.
- [X] **PLAT-08A** — Vulkan Linux surfaces and device selection.
- [X] **PLAT-09** — Full PAL library validation.
- [X] **PLAT-10** — Real-machine acceptance on the bare-metal Linux host.
- [X] **PLAT-11** — Linux evdev gamepad validation and fixes.
- [X] **PLAT-12** — Linux display-sleep inhibit.
- [X] **PLAT-13** — Linux desktop exit segfault fix.
- [X] **PLAT-14** — macOS native Metal surface.
- [X] **PLAT-15** — macOS GPU runtime packaging.
- [X] **PLAT-16** — macOS OpenAL live-switch fix.
- [X] **PLAT-18** — macOS NoMac release gate.
  - Platform evidence: [Compatibility.md](Compatibility.md) §10, [Performance.md](Performance.md),
    [BuildAndTest.md](BuildAndTest.md) §7.2.
- [X] **REL-06** — Software-center/AppStream metadata.
  Evidence: [LinuxDistribution.md](LinuxDistribution.md) §5.2.
- [X] **REL-07** — AppImage update metadata.
  Evidence: [LinuxDistribution.md](LinuxDistribution.md).
- [X] **REL-11** — Windows app-local MSVC runtime for OpenAL Soft.
  Evidence: [ReleaseChecklist.md](ReleaseChecklist.md).
- [X] **REL-12** — Documentation and legal-claim consistency.
  Evidence: [ReleaseLegalReview.md](ReleaseLegalReview.md).
- [X] **REL-13** — License-compliance and FreeDO modified LGPL decision.
  Evidence: [ReleaseLegalReview.md](ReleaseLegalReview.md).

> **Historical note.** `REL-04` (Linux release signing) and `REL-05` (signed mirror tooling)
> were retired in 1.17.1. Current release artifacts are SHA-256-only; optional mirror
> signing is operator tooling. They are not current feature checkboxes.

---

### 4.7 Architecture hardening (2026-12-20)

Architecture review follow-up. All items preserve emulation behavior and compatibility
output. Evidence: Debug and Release builds 0 warnings/0 errors; Debug and Release
suites both 3,755/3,755; `dotnet restore 5DO.sln --locked-mode`;
`dotnet format --verify-no-changes`; `python -m mkdocs build --strict`; review findings
and implementation in `Architecture.md` and `DeveloperGuide.md`.

- [X] **ARCH-01 - Presentation thread ownership and overscan race.**
  `PresentationFramePipeline` now owns manual/auto crop state and the reused cropped frame
  under one lock; the core thread submits through the pipeline into the presenter mailbox
  and UI threads read only the immutable `PresentationFrameInfo` snapshot. `MainWindow`
  no longer holds `_overscanFrame`, `_autoCrop`, or manual-crop fields; core-callback
  fields (`_achievements`, `_netplay`, `_netplayEnding`) are volatile and snapshot
  requests remain lock/Interlocked protected. Stress coverage:
  `tests/FiveDo.Tests/Host/PresentationFramePipelineTests.cs` (concurrent configure and
  submit, manual/high-resolution crop, capture copy, controller state).
- [X] **ARCH-02 - Architecture documentation semantic drift.**
  `docs/Architecture.md` and `docs/DeveloperGuide.md` now describe the v1.28.0 baseline,
  portable mode, the optional managed IL JIT as implemented (`CpuBackendKind.Jit`), the
  full project catalog (`FiveDo.Platform`, `FiveDo.Achievements`,
  `FiveDo.Lobby.Protocol`, `FiveDo.Localization`, `FiveDo.Scripting`,
  `FiveDo.Video.Direct3D`), and the module dependency graph.
- [X] **ARCH-03 - Settings persistence single entry point and failure evidence.**
  `SettingsPersistence` is the single save path for `settings.json` and
  `game-configs/*.json`; writes roll back in reverse order on failure. Desktop and CLI
  callers use `SettingsPersistence.Save` (no UI `AppSettingsStore.Save` call remains);
  `AppSettingsStore.Save` is a compatibility wrapper for existing callers/tests.
  Failure/rollback coverage: `tests/FiveDo.Tests/Host/SettingsPersistenceTests.cs`;
  updated `AppSettingsStoreTests.Save_GameConfigWriteFailureRollsBackAndSkipsSettingsJson`.
- [X] **ARCH-04 - Dependency-rule guard and package cleanup.**
  `tests/FiveDo.Tests/Architecture/DependencyRuleTests.cs` guards Core references, chip
  and renderer references, Host/Machine frontend isolation, Core filesystem operations,
  Platform references, and the central package list. Unused
  `Microsoft.Extensions.DependencyInjection` entries were removed from
  `Directory.Packages.props`; lock files were refreshed and `--locked-mode` restore
  passes.
- [X] **ARCH-05 - Application layer and god-class reduction.**
  `GameSessionBootstrapper`/`EmulationSession` centralize effective per-game tuning,
  machine and runner construction, ODE-root resolution, CD-DA volume, interlace mode,
  and host hooks; desktop, CLI run/trace/netplay/state helpers, and frontend audio soak
  use it, and no frontend or CLI project constructs `FiveDoMachine`/`CoreRunner`
  directly. `MainWindowIpcSession` separates the IPC session adapter from `MainWindow`;
  CLI commands live in their own `internal static class *Command` classes:
  `RunCommand`, `TraceCommand`, `CoverCommand`, `MovieCommand`,
  `BiosCommand`, `NvramCommand`, `AudioCommand`, `DiagnosticsCommand`, `NetplayCommand`,
  `IpcCommand`, `UpdateCommand`, `FfmpegCommand`, `InfoCommand`, `GameDbCommand`,
  `SettingsCommand`, `MetadataCommand`, `LibraryCommand`, `PatchCommand`,
  `DiscCommand`, `DiscPatchCommand`, `FsCommand`, `StateCommand`, `CheatCommand`,
  `MemoryCommand`, `BenchCommand`, `SelfTestCommand`, and `DisassembleCommand`, with
  shared `ParsedOptions`/`InlineProgress` helpers in `CliOptions.cs` and shared
  dispatch/parsing/session helpers left in `Program.cs`; `CpuFrameSurface` owns the CPU
  bitmap/pixel/timer loop; `OsdOverlayPresenter` owns the OSD queue/rows/timer;
  `AudioOutputController` owns the live OpenAL output lifecycle, device-notice
  marshaling/deduplication, and the channel-swap/time-stretch live sink chain;
  `ViewerSnapshotBroker<T>` owns the thread-safe memory/hardware viewer snapshot handoff;
  `DisplayRefreshController` owns the display refresh timer, compositor loop, VRR,
  frame-interpolation state, and static renderer-selection policy; `LibraryController`
  owns library filter/sort/pagination state, facets, view mode, deferred selection, and
  selection-sync guards; `SaveStateController` owns the slot/autosave managers, slot
  selection, last autosave timing/frame, and save/load/autosave refusal and scheduling
  plans; `GameSessionController` owns the running/session-active flags and orders the
  start/pause/stop/reset lifecycle around the core runner and machine;
  `CaptureController` owns input/audio/GIF/MP4/movie recording and playback state,
  recording start/stop/conflict gates, movie boundary/completion decisions, and
  screenshot path/metadata decisions; `OverlayController` owns presented-frame cadence,
  overlay rate/log windows, drag/offset state, and status/cadence formatting;
  `InputController` owns pointer/button state, held toggle keys, fast-forward latch,
  key/hotkey resolution, and desktop gamepad navigation/focus rules;
  `MainWindow` is split into domain partials (`Media`, `Session`, `SaveState`, `Capture`,
  `Library`, `Dialogs`, `Viewers`, `Settings`, `Overlay`, `Presentation`, `Machine`,
  `Input`, `Ipc`, `Netplay`, `Debug`), leaving `MainWindow.axaml.cs` at ~1,700 lines; and
  `ScreenshotNaming` owns unique-path/sanitize rules in Host. Headless lifecycle coverage:
  `tests/FiveDo.Tests/Host/GameSessionBootstrapperTests.cs`,
  `Frontend/AudioOutputControllerTests.cs`, `Frontend/ViewerSnapshotBrokerTests.cs`,
  `Frontend/DisplayRefreshControllerTests.cs`, `Frontend/LibraryControllerTests.cs`, and
  `Frontend/SaveStateControllerTests.cs`, `Frontend/GameSessionControllerTests.cs`, and
  `Frontend/CaptureControllerTests.cs`, `Frontend/OverlayControllerTests.cs`, and
  `Frontend/InputControllerTests.cs`.
  Remaining handler grouping in `MainWindow`/`Program.cs` is incremental for future
  feature work.
- [X] **ARCH-06 - Host module boundaries, IPC decoupling, and Core file-I/O removal.**
  `FiveDo.Platform` now owns `PortablePaths` and `InstanceLock`; Core has no direct
  filesystem operations (guarded by `DependencyRuleTests`). Host modules have explicit
  namespaces (`Ipc`, `Netplay`, `Debugging`, `Osd`, `Rewind`, `Presentation`, `Session`,
  `Covers`, `Updates`); `MainWindowIpcSession` implements `IIpcSessionControl` outside
  the window and the existing socket tests exercise the server against a headless
  `FakeSession`.
- [X] **ARCH-07 - Presentation controller and renderer lifecycle.**
  `PresentationController` owns renderer kind, OpenGL/Vulkan/Direct3D presenter flags,
  renderer label, CPU/offscreen renderer reference, and the frame pipeline; `MainWindow`
  has no renderer selection/flag fields and dispatches frames through `Frames.Submit`.
  `CpuFrameSurface` owns the CPU/offscreen bitmap, pixel buffer, render timer, resize,
  and framebuffer copy path. Controller state coverage:
  `PresentationFramePipelineTests.Controller_*`.
- [X] **ARCH-08 - Settings schema decomposition.**
  `AppSettingsSchema` maps every persistent property (168 public settable/initializer
  properties, including the legacy `PreferOpenGl` alias) to one of six cohesive sections
  (`Application`, `PathsAndStorage`, `Online`, `EmulationAndPresentation`, `Input`,
  `Recording`); `AppSettingsSchemaTests` verifies complete, disjoint coverage.
  Migration/version-19 and game-config behavior remain covered by
  `AppSettingsStoreTests`/`GameConfigStoreTests`; multi-file rollback is covered by
  `SettingsPersistenceTests`.
- [X] **ARCH-10 - Post-hardening deep review.** Review of every commit after v1.26.0
  fixed presentation high-resolution/geometry refresh after state loads, machine
  retuning on disc reopen/swap, per-game override precedence over stored profiles,
  true-2x flag reconciliation, settings persistence partial-save/secret ordering/pruning,
  profile import validation, exported config normalization, legacy seed/override
  precedence, cleared-override persistence, newer-schema preservation, autosave game-ID
  validation, normalized game IDs, local-cover cache invalidation, per-game settings
  rollback, legacy BIOS preservation, lazy/fatal logging, GPU/MP4/RetroAchievements/CLI
  logger wiring, capture await-state validation, and library paging reentrancy guards.
  Regression tests: `ReviewRegressionTests`, `LoggingRegressionTests`, and the updated
  host/frontend suites (3,755/3,755).
- [X] **ARCH-09 - Logging injection and update trust documentation.**
  `FiveDo.Core.IAppLogger`/`NullAppLogger` define the service logging contract and
  `FiveDo.Diagnostics.SerilogAppLogger` adapts it at the host edge. `UpdateChecker`
  accepts an injected logger through `UpdateCheckOptions.Logger` and is covered by
  `UpdateCheckerTests.CheckAsync_UsesTheInjectedLoggerForDiagnostics`;
  `CoverService`, `CoverDownloader`, and `CoverStore` accept injected loggers and pass
  one through the cover pipeline; `SaveStateSlotManager`, `CoreRunner`,
  `IpcControlServer`, `GameDataService`, `GameLibraryScanner`,
  `LibraryMetadataCatalog`/`LibraryMetadataStore`, `LibraryState`/`LibraryStateStore`,
  `MetadataCatalogClient`, and `AtomicFile` accept or forward injected loggers.
  The settings stack (`AppSettingsStore`, `GameConfigStore`, `SettingsPersistence`),
  update services, BIOS/disc/NVRAM/save-state/continue-shelf/display-sleep/doctor
  helpers, screenshot metadata, cover catalog/index, and IPC token/transport now route
  diagnostics through `IAppLogger`; `IAppLogger.WithoutBugReport()` marks handled
  conditions for non-defect diagnostics. The same migration now covers the remaining
  source layers: `FiveDo.Audio`, `FiveDo.Storage`, `FiveDo.Achievements`,
  `FiveDo.Diagnostics` clients, `FiveDo.Video.Direct3D`/`Vulkan` renderers,
  `FiveDo.Cli`, and the Avalonia frontend/controls/views use injected loggers or the
  `SerilogAppLogger` edge adapter. `AppLogTemplate` and template extension overloads in
  `IAppLogger.cs` keep structured log calls without a Serilog logger dependency.
  No source outside `FiveDo.Diagnostics/Logging` calls the global `Serilog.Log` facade
  or imports the `Serilog` alias (guarded by
  `DependencyRuleTests.Source_ContainsNoDirectCallsToTheGlobalSerilogFacade`);
  Serilog packages are referenced only by `FiveDo.Diagnostics` and the frontend log
  viewer (guarded by
  `DependencyRuleTests.SerilogPackages_AreReferencedOnlyByLoggingInfrastructureAndFrontendLogViewer`).
  `LibraryStoreLoggingTests`, `HostLoggingInjectionTests`, `AppLoggerTemplateTests`,
  `DiagnosticsLoggingInjectionTests`, and `HandledFallbackLoggingTests` cover injected
  diagnostics, template formatting, and bug-report suppression.
  The process-wide logger remains configured only at entry points. `docs/Updates.md` records the
  HTTPS/SHA-256 trust anchor and the signed-manifest deferral under `REL-15`/`UX-16`.

### 4.8 3DO M2 sibling core (2026-12-22 – 2027-01-01; merged into `master`)

Pure C# sibling core under `src/FiveDo.M2` (no C/C++ sidecar or native dependency; does
not extend `FiveDoMachine` or reuse 3DO ARM/CEL types). The branch baseline is
`d1656570` (2027-01-01), merged with v1.28.3; desktop/CLI/library/diagnostics/bundle
integration followed on `master` (CI run `53161696145` passed on `c7bb66fb`); 246 M2
tests, 4,090 solution tests, and state version 30 at merge; current `master` has 276 M2
tests, 4,248 solution tests, and state version 31 with `M2-B` performance closed on
2027-01-02 (Phase-5 sweep 1.3176x-2.6372x median; post-gate passes
`5e634b85`/`d153ff87` 1.3564x-2.9034x median). Open follow-up work is
`M2-A`, `M2-C`, `M2-D`, and `M2-E` in §2.9. Evidence and detailed hardware notes:
[Create3doM2Core.md](Create3doM2Core.md), [M2MpegDesign.md](M2MpegDesign.md),
`benchmarks/FiveDo.M2.Benchmarks/README.md`, `tools/m2-oracle/README.md`, and
`tests/FiveDo.Tests/M2/`. State/quality gates: deterministic state round-trip tests for
each version change, media-gated tests skipping cleanly without user media, no committed
ROM/BIOS/CHD/capture data, and clean Debug build/test/format/InspectCode gates.

- [X] **M2-01 — Core scaffolding and boot-path devices (M0–M2):** `FiveDo.M2` projects,
  interfaces, deterministic `M2Scheduler`, `M2Bus`, BDA PowerBus/MemCtl/VDU, CDE DMA,
  CR589 ATAPI + CD-DA, 93C46 EEPROM, M48T58 timekeeper, Konami I/O and light guns, and
  board factories for all six Konami sets; local MAME 0.289 oracle captures in gitignored
  `artifacts/m2-oracle/`.
- [X] **M2-02 — PowerPC 602 CPU, JIT, and MMU:** interpreter, BAT/exceptions/FPU/SPRs,
  MAME 0.289-compatible cycle timing (branch folding, 100-cycle `MFTB TBL`/`MFSPR
  TBL`/`DEC` reads), host-only decoded block cache and managed IL JIT with cross-CPU
  code-page invalidation and interpreter/JIT differential tests, protection-only key=1
  ITLB/DTLB architecture with LRU/TGPR/SRR1 miss state, MAME sequence/window cache and
  VTLB semantics, and serialized CPU state through version 29.
- [X] **M2-03 — Video and Triangle Engine:** VDU display-list parser/scanout and raw-frame
  sink; VDU register lane readback; home two-field 480i interlace and combined
  640x480/768x524 frames; TE register/list/setup/edge/span/texture/destination-blend
  core with TRAM/PIP, indexed/literal/PIP texels, point/bilinear filtering, dither/Z/clip;
  hardware compressed `TEXLOAD` decompression and regular uncompressed `TEXLOAD`
  bitstream copy; flat-top endpoint swap with MAME-compatible long/point paths still
  `NotSupportedException`; synthetic and local MAME byte-parity coverage.
- [X] **M2-04 — Audio, MPEG, and decoders:** DSPP Bulldog core with 1.536 MHz R2R DAC/lofi
  stream (state v21), YMZ280B with stream-update chunking and lofi resampler (v20/v22),
  CD-DA mixing, WAV capture, deterministic 44.1 kHz mixer; pure C# MPEG unit/parser/
  formatter and ISO 11172-2 MPEG-1 video decoder with Battle Tryst FMV checkpoints and
  save/resume parity; standalone ISO 11172-3 MPEG-1 Layer II audio decoder validated
  within 1 LSB of ffmpeg; `docs/M2MpegDesign.md` records design and evidence.
- [X] **M2-05 — CDE, storage, and home hardware:** CDE GPIO1/2, PowerBus↔BioBus 8/16-bit
  DMA and next-descriptor chaining, Dallas/LoneStar unique-ID, PCMCIA slots 5–7 with
  synthetic VISA/card memory, MicroSlot/MicroCard storage, SplitterJr battery RTC/NVRAM,
  home LCCD CD/audio/subcode/Q/speed-pitch path, and the home control port with 1–4 M2
  pads plus mouse, stereo-glasses, analog-stick, steering-wheel, light-gun, splitter, and
  0x4B keyboard pods (state v30). All home devices have round-trip/synthetic coverage and
  arcade boards keep MAME-compatible stubs.
- [X] **M2-06 — Konami arcade validation and checkpoints:** all six sets reach attract/boot
  checkpoints with MAME frame parity; Polystars and Total Vice gameplay/audio through
  40 s; Battle Tryst FMV/gameplay/opening audio/service-menu BOOKKEEPING; Evil Night and
  Hell Night coin-start/Chapter 1/light-gun/reload/service-menu/audio windows; Heat of
  Eleven '98 Brazil and Japan team paths/service menu/audio; Total Vice regional
  AAB/JAD/UAC/AAC/EAC shared-stop checkpoints; World Soccer JAA DEVICE CHECK checkpoints;
  media-gated save/resume tests reproduce frames, audio, and byte-identical state.
- [X] **M2-07 — Performance benchmark and JIT gate:** committed
  `benchmarks/FiveDo.M2.Benchmarks` (CPU/TE/machine/local-media modes, JSON/baseline
  gate), decoded block cache/managed IL JIT, 16-cycle machine batching, scheduler abort
  semantics, VDU raster fast paths, TE span/blend hoisting; Polystars ~0.91–0.95x and
  Total Vice ~1.10x real time on the dev x64 host; synthetic machine 180 frames ~2.0–2.1 s.
- [X] **M2-08 — Home FZ-35S/prototype boot track:** verified FZ-35S BIOS through
  DIPIR/OperaFS/`System.m2`; signed `ponponland` banner/attract/Start+A progression
  checkpoints (`M2HomePrototypeTests`) with 480i frames and save/resume; Oldsmobile disc 2
  partial boot; unsigned `multimega`/`poly-wip4`/`shootr2d` pinned at the retail-RSA
  `Please Wait` screen; `imsa racing.chd` 16-byte dump offset and missing Oldsmobile disc
  1 documented.

### 4.9 Post-v1.28.3 deep review (2027-01-02)

Full-codebase deep review across the 3DO core/CPU/MADAM/DSP, M2 sibling core, host,
storage, CLI, netplay, frontend, achievements, diagnostics, tools, and
packaging/workflows. Save-state formats, MAME-pinned M2 frame hashes, and recorded
compatibility baselines are unchanged; post-v1.28.3 work remains untagged.

- [X] **REV-01 - Full-codebase deep review fixes.** Verified and fixed findings in:
  M2 CDE DMA validation/rollback, MPEG-16bpp bounds, TE mode/blend/wrap and destination
  alpha state; CEL pointer latching, CD-DA state bounds, unknown-section policy,
  `FixMode` validation; rewind/PAL/presented frames/run-ahead/MP4/IPC lifecycle;
  netplay lobby cleanup, IPv4-only resolution, complete per-player delay-profile
  distribution and byte accounting; big-endian physical TOC, BIOS/disc sanitization
  and collision-safe extraction, game-patch ID enforcement and no global-mutation
  fallback, library release-year sort, `gamedb merge` counts, diagnostics scrub/bounds;
  RetroAchievements queue/comparison/cancellation and service state; OpenAL silence
  queuing, DirectInput axis/trigger mapping, crop validation, save-slot/load error
  reporting, Unix instance-lock and IPC socket hardening; release tag/version
  validation, Linux package version checks, macOS installer signing/notarization
  enforcement, deterministic bundle/tarball timestamps, docs-workflow beyond-title
  checks, and missing `FiveDo.Achievements`/`FiveDo.M2.Benchmarks` lock files.
  Evidence: Debug and Release suites **4,248/4,248** each (276 M2 tests), builds 0
  warnings/0 errors, locked restore clean, `dotnet format --verify-no-changes`,
  `jb inspectcode --severity=WARNING` 0 results, compatibility-site/beyond-title checks,
  `mkdocs build --strict`, and CI on the review commit. Details:
  [`CHANGELOG.md`](https://github.com/purelogiccode/5DO/blob/master/CHANGELOG.md),
  [WhatsNew.md](WhatsNew.md), and [Compatibility.md](Compatibility.md) §10.42.

---

## 5. Blocked, residual, and not planned

These are not actionable checklist items until the named condition changes. The blocked
open features `REL-14`, `PLAT-05`, `PLAT-06`, and `PLAT-17` are listed in §2 with their
status; `REL-15` ships the unsigned download/verify/stage/restart path and
its signed, silent-apply phase is deferred with `UX-16` (owner decision 2026-12-17).

- [ ] **UX-42 bonus/specialty/exclusive set selection** — **Blocked by API.** The
  RetroAchievements web API has no endpoint that lists a game's subsets; scraping is not
  acceptable. Revisit if a supported endpoint or maintained mapping exists.
- [ ] **UX-16 signing/notarization** - **Deferred (owner, 2026-12-17; certificate/account).**
  Windows signing certificate and Apple developer account are required; unsigned Windows
  x64/arm64 setup installers are built and published by the release workflow, and current
  artifacts remain unsigned. Deferred by owner decision at this time; revisit when both are
  available and signed artifacts pass the release gate.
- [ ] **PLAT-19 native Wayland Vulkan surface** — **Blocked (Avalonia).** Avalonia 12.2
  has no officially supported native Wayland child-window/subsurface handoff. Revisit when
  Avalonia supports Wayland in the default backend.
- [ ] **SYS-16 six-player/multi-tap validation** — **Blocked (hardware).** The 8-port PBUS
  model exists; no matrix title requires it and the hardware is unavailable.
- [ ] **SYS-01 audio-only CD playback** — **Residual.** The FZ-10 BIOS CD player lists the
  TOC but transport controls remain inert; 4DO documents the same BIOS limitation.
- [ ] **CORE-01 ARM60 cycle-class** — **Residual/closed.** The panel proved frame-boundary
  phase, not a cycle-model gap.
- [ ] **CORE-04 CD command-cadence residual** — **Residual.** 11/50 panel titles still
  differ at frame 300; video/audio match.
- [ ] **CORE-05 threaded DSP** — **Closed.** DSP is ~14% of frame time; handoff/validation
  cost exceeds the work.
- [ ] **PERF-08 managed JIT** — **Closed.** The interpreter remains faster on real titles
  and is the accuracy oracle.
- [ ] **VID-21 GPU CEL rasterization** - **Deferred (current-pass no-go).** The feasibility
  probe added `Madam.ProfileCel`, `CelProfileStats`, and `run --cel-profile`, and measured a
  title-dependent 0.25–34% CPU CEL share (Road Rash gameplay is the high case). Full GPU
  CEL is deferred because it requires a command-stream capture, exact fixed-point
  fill-rule and pixel-processor parity, guest-visible VRAM readback, SPORT interaction,
  and OpenGL/Vulkan/Direct3D 11 agreement. The software rasterizer remains the accuracy
  oracle and the default. Revisit only for a title-specific prototype, starting with Road
  Rash; see [GpuCelFeasibility.md](GpuCelFeasibility.md), [CliReference.md](CliReference.md),
  [Compatibility.md](Compatibility.md) §10.5C.
- [ ] **VID-23 cross-platform zero-copy follow-ups** — **Tracked follow-up (not current
  work).** The shipped GPU recorder is the Windows Direct3D 11 offscreen renderer plus
  Media Foundation hardware H.264 (NVENC/QSV/AMF) with FFmpeg fallback. OpenGL/Vulkan
  texture-export interop, Linux VAAPI, and macOS VideoToolbox zero-copy recording paths
  remain unshipped; FFmpeg stays required for the AAC mux and the universal fallback.
- [ ] **VID-01 true 640x480 / 4K internal CEL** - **Out of scope.** Open-ended 4K research;
  `VID-20` completed the bounded 2x slice.
- [ ] **VID-19 true 2x residual** — **Closed by `VID-20`.** Wide-mode sampling, bitmap/
  SPORT views, and the CPU framebuffer-read contract are shipped; per-title evidence is
  recorded in [TestCorpus.md](TestCorpus.md) 1.1di.
- [ ] **ACC-01 Road Rash long-run divergence** — **Residual.** First behavioral divergence
  at frame 600 (guest read-request ordering); no game-visible impact shown.
- [ ] **ACC-04 Jurassic Park default CEL pacing** — **Residual.** The default FreeDO CEL
  model advances the Raptor Maze ahead of the reference; `--cel-timing opera` matches.
- [ ] **BIOS-less/HLE boot** — **Out of scope for 1.x.** Requires a separate compatibility
  matrix and licence review.
- [ ] **Official Debian/Ubuntu/Fedora/openSUSE archives** — **Blocked (licence).** The
  FreeDO notice forbids commercial use without rights-holder approval; archive builders also
  need a network-free vendored source build.
- [ ] **Intel macOS** — **Dropped in 1.12.0.** The validation host is arm64 and Intel Metal
  hardware is unavailable.
- [ ] **Full 594/1,371-image differential** — **Replaced** by the 414-title unique corpus;
  `TEST-09` is the accepted baseline.
- [ ] **Top-100 audit and hardware ROM suite** — **Replaced** by the 378/50-title panels,
  the differential oracle, the 3,755-test suite, and fuzz targets.
- [ ] **WebAssembly/browser, Android/iOS, Raspberry Pi, libretro core** — **Out of scope**
  for the desktop product; Steam Deck is covered by the Linux packaging path (`REL-10`).
- [ ] **Full debugger UI** — **Out of scope for 1.x**; CLI tracing/disassembly/diagnostics
  remain.
- [ ] **Custom shader pipeline, Discord Rich Presence, cloud saves** — **Not planned for
  1.x.**
- [ ] **M2-C hardware-accurate extensions** — **Decision-gated (`M2-C`).** The pure C#
  3DO M2 sibling core is active, not out of scope: completed features are in §4.8 and
  open work in §2.9. TE long/point vertices, LOD/filter variants, Z/blend/color details,
  TE timing/DMA/cache, remaining CDE quirks, and VDU PAL/vertical-interpolation work
  stay at MAME parity until a title or explicit priority requires them.
- [ ] **Video CD / Photo CD add-ons** — **Out of scope**; no reference support.
- [ ] **Crash 'n Burn (Japan)** — **Residual.** The Japan dump/BIOS pair is the limit; USA/
  Korea work.
- [ ] **DeathKeep / Kingdom gameplay** — **Residual.** Both match the reference's black/
  title screen; no known input reaches gameplay.
- [ ] **480i real-title validation** — **Blocked (no title/capture).** Only synthetic
  processor tests exist.
- [ ] **Texture replacement / HD texture packs** — **Not planned as an RPCS3-parity
  item.** RPCS3 0.0.43 has no user texture replacement or texture dumping; its texture
  cache is internal. Revisit only with a 3DO CEL pack format, a title panel, and an
  evidence path.
- [ ] **Deep playthrough of all 378 titles** — **Beyond the compatibility claim.** The
  soak is not a scripted full-game completion.

---

## 6. Execution order

**Architecture hardening:** `ARCH-01` through `ARCH-10` are complete (§4.7); no
pre-tag architecture work remains open. **3DO M2 sibling core:** M0–M7, benchmark/JIT,
arcade checkpoints, the home track, and desktop/CLI/library/diagnostics/bundle
integration (`M2-D`) are landed and merged into `master` (§4.8); release-tag five-bundle
evidence remains, with `M2-A` active in parallel and `M2-C`/`M2-E` edges after
the arcade path; `M2-B` performance closed on 2027-01-02 (Phase-5 1.3176x-2.6372x
median; post-gate passes 1.3564x-2.9034x median). The remaining order:

1. **Compliance and evidence:** `REL-14` runs in parallel as an external review. Keep the
   completed 414-title `TEST-09` baseline current before changing emulation behavior; the
   1,371-image tier stays deferred.
2. **Release and packaging:** publish `REL-08`/`REL-10`; `REL-09` repository/sandbox tooling
   is shipped with physical gamepad/audio acceptance remaining. `REL-15` ships the
   unsigned download/verify/stage/restart path; signed-manifest verification and
   silent apply are deferred with `UX-16` (owner decision 2026-12-17).
3. **Product quick wins:** complete — `UX-40`, `UX-41`, `UX-43`, `UX-48`, `UX-50`.
4. **Library 2.0:** complete — `UX-39`.
5. **Accessibility and couch play:** complete — `UX-44`.
6. **RetroAchievements 2.0:** complete — `UX-42`; bonus subsets blocked by API.
7. **Netplay:** complete — `NET-01`, `NET-02`, `NET-03`, `UX-66`, and `UX-69`.
8. **Rendering:** `VID-20` true-2x completeness is complete; the `VID-21` GPU CEL probe
   is explicitly deferred. `VID-23` GPU zero-copy hardware-encoder recording is complete
   for Windows Direct3D 11 + Media Foundation NVENC/QSV/AMF with FFmpeg fallback; the
   OpenGL/Vulkan/Linux/macOS follow-ups are tracked in §5.
9. **Media/preservation:** `SYS-29` real MDS/CCD evidence is deferred by owner decision
   (2026-12-17). `SYS-31` ODE virtual-disc guest API is complete, including the real
   ODE-aware homebrew browse/launch run.
   `SYS-30` and `SYS-32` disc patches are complete. `AUD-03` live audio endpoint
   hot-plug/Bluetooth reconnect recovery is complete.
10. **Platform evidence:** `PLAT-06`, `PLAT-17`, and `PLAT-05` when the named hardware is
    reachable. `PLAT-19` stays blocked on Avalonia Wayland support.
11. **RPCS3-benchmark UX:** `UX-51` runtime game patches, `UX-54` recording
    settings, `UX-55` per-game notes, `UX-59` visual patch creator, and `UX-57` per-game
    settings are complete. `UX-53` is deferred by owner decision (2026-12-12); `UX-58` is
    complete. None changes emulation behavior.
12. **5DO-native candidates:** `SYS-32` xdelta3/VCDIFF support, `UX-61` completion
    tracking, `UX-62` per-game data cleanup, `UX-65` local IPC control, `UX-68` ARM60 GDB
    stub, `UX-71` per-device controller mapping, `UX-66` four-player netplay/spectator
    mode, and `UX-69` encrypted netplay transport are complete; `UX-60` disc ripper
    (2026-12-12) and `UX-70` CEL capture/replay (2026-12-17) are deferred by owner
    decision.
13. **3DO M2 sibling core (merged into `master`):** pure C# core, all six arcade
    attract/gameplay checkpoints, MPEG, benchmark/JIT, and the home FZ-35S track are
    complete (`M2-01` through `M2-08`), and desktop/CLI/library/diagnostics/bundle
    integration is shipped; `M2-B` performance closed on 2027-01-02 (Phase-5 sweep
    1.3176x-2.6372x median; post-gate passes `5e634b85`/`d153ff87` 1.3564x-2.9034x
    median). Remaining: release-tag five-bundle evidence ([ReleaseChecklist.md](ReleaseChecklist.md)),
    cross-platform perf/pacing evidence, real-device audio soak, `M2-A` arcade depth
    (including arcade NVRAM), `M2-E` home edges plus the unsigned-prototype decision, and
    `M2-C` decision-gated extensions tracked in §2.9.

**Stop rule:** do not start P2/P3 product work or new architecture refactors while a P0
compliance item, a P1 platform smoke, or a packaging gate is failing. M2 work must keep
the 3DO suite, format, and packaging gates green.

---

## 7. Reference strategy

| Reference | Role | Use it for |
|---|---|---|
| `References/opera-libretro-master` | Timing/behavior oracle | CD-ROM, DSP, peripherals, SWI HLE, boot ROM, accuracy fixes |
| `References/4DO-master` | Compatibility oracle | Game database, fix flags, known-bad titles, UI behavior |
| `References/fourdo-code-r389-trunk` | **Duplicate of 4DO-master** | Byte-identical 4DO 1.3.2.4 snapshot; no separate regression track |
| `References/FourDO Ported` | Porting notes/code | 4DO-to-C# mapping and conventions |
| `References/freedo-master` | Original core reference | FreeDO quirks, ARM/CLIO/MADAM/DSP baseline; core-only |
| `References/CPP_SimpleGui` | Opera test harness | Differential runs and reference captures |
| `References/Docs`, `Docs2`, `Docs3` | Hardware/SDK documentation | ARM60, 3DO, CD-ROM, VDLP, Portfolio |
| `References/Aaru` | Disc-image format reference | MDS/MDF, CCD/IMG/SUB, CDI/NRG edge cases |
| `References/cdirip`, `References/libcdio` | Optical-format references | CDI layout, track/sector parsing |
| `References/RMG-master`, `References/rpcs3-0.0.43` | UX benchmarks only | Library, profiles, patches, packaging, video |
| `References/mame/` (pinned `5f27a427`, MAME 0.289+) | M2 primary behavioral oracle | Konami M2, PPC602, BDA/TE/CDE/DSPP/YMZ280B; BSD-3-Clause sources only, audited |
| `References/Arcade-KonamiM2_MiSTer/` (pinned `5e983434`) | M2 behavioral/test oracle only | Konami M2 hardware behavior and captures; GPL-3 RTL/helpers never translated |
| IMSA recomp docs (commit `6147f765`, MIT) | Secondary M2/Portfolio documentation | PPC602/TE/DSPP/Portfolio OS notes; no code copied |
| Local Portfolio OS v3.0 documentation | Behavioral reference only | M2 boot/driver/protocol behavior; no source copied into the repo |

**Rules:** port behavior, not code; one reference per change; tests first; preserve
determinism; keep the core single-threaded by default; do not anchor to Opera bugs; do not
ship copyrighted BIOS/game content; document intentional divergence in `PortingNotes.md`.
Aaru/cdirip/libcdio are format references only: implement parsers in-tree and cover them
with representative and malformed-input tests; do not copy code or ship binaries.

**M2 rules:** the M2 core is a pure C# sibling (`FiveDo.M2`), not a C/C++ sidecar or
native dependency; port only audited BSD-3-Clause MAME code; MiSTer GPL-3 RTL/helper and
Portfolio OS source/docs are behavioral reference only; keep ROMs, BIOS files, CHDs,
game assets, source archives, and local captures under gitignored paths (never tracked);
media-gated tests skip cleanly without copyrighted data; bump `M2Machine` state versions
for serialized-state changes and add round-trip tests.

---

## 8. Verification commands

```powershell
# Build, test, format, static analysis
dotnet build 5DO.sln -c Release
dotnet test 5DO.sln -c Release
dotnet format 5DO.sln --verify-no-changes --no-restore
jb inspectcode 5DO.sln --severity=WARNING --no-updates --no-build --output=inspectcode.sarif

# Documentation
python -m mkdocs build --strict

# Frontend smoke
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --smoke-test

# 3DO M2 sibling core (merged into `master`; media-gated tests skip without media)
dotnet build 5DO.sln -c Debug
dotnet test 5DO.sln -c Debug --no-build --no-restore
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode all --cycles 10000000 --json

# Optional local-media M2 benchmark modes (user ROM ZIP/CHD; skipped/error when absent)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode polystar --frames 950
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode totlvice --frames 950
```

```powershell
# Native platform runtime (macOS arm64, Linux arm64, Windows arm64)
gh workflow run platform-runtime.yml

# Release bundles
pwsh -NoProfile -File packaging/package-bundle.ps1

# Full-library soak (TEST-09; optional/deferred)
python tools/full-library-soak.py --jobs 4 --timeout 1800 --out results
python tools/full-library-soak.py --status --out results
```

```bash
# Linux packages, AppImage, Flatpak, checksums
bash packaging/linux/build-deb.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-rpm.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-appimage.sh --bundle artifacts/bundle/linux-x64 --name 5do-x86_64.AppImage
bash packaging/linux/build-flatpak.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-flatpak-repo.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64 \
  --repo-url https://example.invalid/5do --output artifacts/flatpak-repo
```

---

## 9. Evidence and history

- [Status.md](Status.md) — current release state, gates, and dated evidence.
- [Compatibility.md](Compatibility.md) — supported set and platform evidence.
- [CompatibilityComparison.md](CompatibilityComparison.md) — 378-title matrix.
- [BeyondTitleEvidence.md](BeyondTitleEvidence.md) — per-title captures and failure reasons.
- [TestCorpus.md](TestCorpus.md) — test inventory and dated batches.
- [KnownIssues.md](KnownIssues.md) — current limitations and residuals.
- [Performance.md](Performance.md) — timing, GPU, and platform measurements.
- [BuildAndTest.md](BuildAndTest.md) — build, test, publish, and platform runbooks.
- [ReleaseChecklist.md](ReleaseChecklist.md) — release gate.
- [ReleaseLegalReview.md](ReleaseLegalReview.md) — licence decision and channel eligibility.
- [Lobby.md](Lobby.md) — netplay lobby protocol and validation.
- [NetplayProbe.md](NetplayProbe.md) — direct-IP netplay evidence.
- [RetroAchievements.md](RetroAchievements.md) — achievement client, leaderboards, limits.
- [DiscPatches.md](DiscPatches.md) — IPS/BPS/xdelta3 patch behavior and evidence.
- [GamePatches.md](GamePatches.md) — in-memory game patch documents, overlay, hashes,
  CLI/desktop flows, and evidence.
- [IpcControl.md](IpcControl.md) — local control-socket protocol, security, and automation recipes.
- [Create3doM2Core.md](Create3doM2Core.md) — 3DO M2 hardware model, research record,
  implementation status, per-title evidence, and known gaps.
- [M2MpegDesign.md](M2MpegDesign.md) — M2 MPEG unit, MPEG-1 video decoder, and Layer II
  audio decoder design and validation.
- `benchmarks/FiveDo.M2.Benchmarks/README.md` — deterministic M2 CPU/TE/machine and
  local-media benchmark modes, baselines, and regression-gate options.
- `tools/m2-oracle/README.md` — pinned MAME oracle build/capture commands and local
  checkpoint evidence for the M2 core.

Detailed pre-2026-12-11 history is retained in git history. New work belongs here; a
completed item moves from §2 to §4 when its done-when line is satisfied and its evidence
is recorded. Blocked/residual decisions stay in §5 until their revisit condition changes.
