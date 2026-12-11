# 5DO Implementation Plan

**Snapshot:** 2026-12-11
**Release:** v1.22.0
**Suite:** 3,024/3,024

This is the single plan and completed-feature record. Open work is listed first. Each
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

1. **Code:** `VID-20` is the next rendering item in the plan. `SYS-31`'s ODE
   device/CLI path is shipped; only desktop root wiring and a real ODE homebrew run
   remain. Neither is blocked by external services.
2. **External/parallel:** `REL-08` (AUR, AppImageHub, itch.io), `REL-10`
   (EmuDeck/RetroDeck upstream), and `NET-02` (GameLobby certificate renewal plus a fresh
   two-NAT reconnect run) need accounts, upstream acceptance, or the live lobby.
3. **Hardware/evidence:** `REL-09` physical gamepad/audio inside the Flatpak;
   `PLAT-05`/`PLAT-06`/`PLAT-17` when the named macOS/GLES hardware is available;
   `SYS-29` when representative real MDS/CCD images are available.
4. **After signing:** `REL-15` download/verify/apply/rollback needs `UX-16` signing.

`REL-14` is an external RetroAchievements review; `TEST-09` is owner-deferred.

---

## 2. Open work

### 2.1 P0 — Compliance and evidence

- [ ] **REL-14 — RetroAchievements hardcore approval** — **Blocked (external review)**, S.
  - Remaining: obtain RetroAchievements client approval, remove the pending wording, and
    record a live hardcore award. The client code path and rules are complete.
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

- [ ] **REL-15 — In-app updater** — **Partial / blocked on UX-16**, M.
  - Shipped: startup check, release-feed parsing, cache, update dialog, and release-page
    browser launch. Remaining: download, SHA-256/signature verification,
    installer/portable-bundle replacement, and rollback, phased per platform after signing.
  - Done when: Windows portable/installer and AppImage/DMG paths download, verify, and
    apply an update with rollback on failure; offline/declined behavior still works; docs
    record the trust model.

### 2.4 P2/P3 — Netplay

- [ ] **NET-02 — VPS lobby and NAT traversal prototype** — **Partial**, M.
  - Shipped: emulator-agnostic GameLobby server, room/join codes, WebSocket signaling,
    TCP control relay, UDP punch/rendezvous, relay fallback, rate limits, quotas, health
    monitoring, admin dashboard, 5DO transport, desktop/CLI lobby, headless probe, reconnect
    finish-race handshake, and hard-cut socket-error handling.
  - Remaining:
    - [ ] Automated origin-certificate renewal in GameLobby.
    - [ ] Fresh two-NAT reconnect acceptance run with the new completion handshake.
  - Done when: two 5DO peers complete a lobby-hosted session from different NATs with
    direct and relay evidence; both peers finish after a mid-session reconnect; the
    probe/lobby tests pass; an XGrid session joins the same room contract.

### 2.5 P2/P3 — Rendering completeness

- [ ] **VID-20 — True 2x production completeness** — **Candidate**, L.
  - Remaining: bitmap/SPORT high-resolution sampling and framebuffer-read semantics,
    validated per title across the 378-title corpus. The `--true-2x` base path, gate removal,
    OpenGL upload fix, and two validated references are complete.
  - Done when: the 50-title panel and 378-title corpus run with true 2x where validated;
    native frame/state/audio hashes stay unchanged; Road Rash transitions show no stale
    rows; the mode is available or documented per title; results are recorded.

- [ ] **VID-21 — GPU 3D CEL rasterization** — **Candidate**, XL.
  - Remaining: move packed, scaled, and arbitrary CEL rasterization to the GPU with
    palette/CLUT-correct output, texture sampling/filtering, SPORT fill/copy interaction,
    and a CPU fallback. Keep the CPU rasterizer as the accuracy oracle.
  - Done when: a GPU path matches the CPU reference on at least the 50-title panel at
    frame 300 with zero pixel differences; the default path is unchanged; all three
    backends agree; the CPU fallback remains; a named title measures faster; otherwise the
    probe is closed with evidence.

### 2.6 P3 — Media, hardware, and preservation

- [ ] **SYS-29 — Representative real-image validation** — **Partial / needs images**, M.
  - Shipped: read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB readers, factory/scanner/
    file-picker wiring, prepared-CUE cache, synthetic/malformed tests, and one real MDS v2
    fixture.
  - Remaining: open representative real 3DO MDS/MDF and CCD/IMG/SUB images, list tracks,
    verify sectors, and compare the 600-frame hash/PC with the equivalent BIN/CUE.
  - Done when: representative images open, list tracks, verify sectors, and boot to the
    same 600-frame hash/PC as BIN/CUE; malformed inputs fail with typed errors; tests/docs
    record the evidence.

- [ ] **SYS-31 — ODE virtual-disc guest API** — **Partial**, M.
  - Shipped: Opera's ODE CD commands (`0x93`, `0xC0`-`0xC5`, `0xD1`,
    `0xE0`-`0xE8`, `0xF0`), the 2048-byte TOC window/list format, playlist and
    launch/restart drain, guest file create/open/seek/read/write/close,
    buffer/FIFO commands, root path sandboxing, save-state blocking, and the CLI
    `--ode-root` launch path. Tests: `CdromOdeTests`; 600-frame no-regression run.
  - Remaining: expose the root in the desktop settings/frontend and record a real
    ODE-aware title/homebrew browsing and launching a disc from the virtual root.
  - Done when: an ODE-aware title/homebrew browses and launches a disc from the virtual
    root; path sandboxing is enforced; save-state blocking during an active ODE session is
    documented; tests/docs.

---

## 3. Completed baseline

**v1.22.0** is the current baseline:

- **Compatibility:** 414 unique titles soaked at 30,000 frames (60,000 for known-slow
  titles), a 378-title beyond-title matrix, **375 playable**, 0 `Behind`, 0 `Regression`.
- **Desktop:** Avalonia shell with a paged library, covers, favorites, playtime, metadata
  cache, BIOS/NVRAM managers, ten save slots with thumbnails, rolling autosave/auto-resume,
  rewind/fast-forward/run-ahead, cheats, TAS movies/timelines, screenshots/gallery/GIF/WAV/
  MP4, eight-player PBUS devices, RetroAchievements, direct-IP and lobby netplay, per-game
  profiles, and nine UI locales.
- **Core:** ARM60 interpreter plus experimental JIT, CLIO, MADAM/CEL, VDLP, SPORT, DSP,
  XBUS, CD-ROM, NVRAM, Quartz state v4, exact NTSC/PAL timing, CHD/CDI/NRG/MDS/CCD and
  ZIP/7z containers, physical optical drives, and CD-DA.
- **Release:** five self-contained bundles, Linux `.deb`/`.rpm`/AppImage/Flatpak, AUR
  PKGBUILD, unsigned Inno Setup installer scaffold, and SHA-256 manifests.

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
- [X] **UX-40** — Compatibility panel: embedded catalog, grades, notes, recommended
  settings, apply without replacing explicit overrides.
  Evidence: [Compatibility.md](Compatibility.md).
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
  Evidence: [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md).

### 4.4 Video and presentation

- [X] **VID-16** — VDLP pixel formats 0RGB1555, RGB565, XRGB8888.
  Evidence: [Video.md](Video.md).
- [X] **VID-17** — Void-area patterns: checker, grid, scanline brushes.
  Evidence: [Video.md](Video.md).
- [X] **VID-18** — Automatic blank-border crop with 25% edge limit and hysteresis.
  Evidence: [Video.md](Video.md).
- [X] **VID-19** — Opt-in true-2x CEL high-resolution spike; residual tracked by `VID-20`.
  Evidence: [HighResolutionCelResearch.md](HighResolutionCelResearch.md).
- [X] **VID-22** — High-refresh frame interpolation.
  Evidence: [Video.md](Video.md), [Performance.md](Performance.md).

### 4.5 Netplay

- [X] **NET-01** — Direct-IP netplay: TCP handshake/state transfer, UDP delay lockstep,
  reconnect, CLI host/join, desktop dialog, 36,000-frame and packet-loss evidence.
  Evidence: [NetplayProbe.md](NetplayProbe.md), [UserGuide.md](UserGuide.md).
- [X] **NET-03** — Netplay social QoL: chat (desktop window/OSD, CLI stdin relay),
  Good/Fair/Poor quality, handshake RTT, delay recommendation, fresh-session and reconnect
  automatic delay negotiation, invite links.
  Evidence: [Lobby.md](Lobby.md), [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md).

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

## 5. Blocked, residual, and not planned

These are not actionable checklist items until the named condition changes. The blocked
open features `REL-14`, `PLAT-05`, `PLAT-06`, and `PLAT-17` are listed in §2 with their
status; `REL-15` waits on `UX-16`.

- [ ] **UX-42 bonus/specialty/exclusive set selection** — **Blocked by API.** The
  RetroAchievements web API has no endpoint that lists a game's subsets; scraping is not
  acceptable. Revisit if a supported endpoint or maintained mapping exists.
- [ ] **UX-16 signing/notarization** — **Blocked (certificate/account).** Windows signing
  certificate and Apple developer account are required; current artifacts are unsigned.
  Revisit when both are available and signed artifacts pass the release gate.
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
- [ ] **VID-01 true 640x480 / 4K internal CEL** — **Out of scope.** Open-ended 4K research;
  `VID-20` tracks the bounded 2x slice.
- [ ] **VID-19 true 2x residual** — **Residual.** Unvalidated titles may misrender bitmap/
  SPORT or framebuffer-read content; `VID-20` tracks the correction.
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
  the differential oracle, the 3,013-test suite, and fuzz targets.
- [ ] **WebAssembly/browser, Android/iOS, Raspberry Pi, libretro core** — **Out of scope**
  for the desktop product; Steam Deck is covered by the Linux packaging path (`REL-10`).
- [ ] **Full debugger UI** — **Out of scope for 1.x**; CLI tracing/disassembly/diagnostics
  remain.
- [ ] **Custom shader pipeline, Discord Rich Presence, cloud saves** — **Not planned for
  1.x.**
- [ ] **3DO M2** — **Different console**, not a 5DO feature; see
  [Creating a 3DO M2 core](Create3doM2Core.md) for the research and design record.
- [ ] **Video CD / Photo CD add-ons** — **Out of scope**; no reference support.
- [ ] **Crash 'n Burn (Japan)** — **Residual.** The Japan dump/BIOS pair is the limit; USA/
  Korea work.
- [ ] **DeathKeep / Kingdom gameplay** — **Residual.** Both match the reference's black/
  title screen; no known input reaches gameplay.
- [ ] **480i real-title validation** — **Blocked (no title/capture).** Only synthetic
  processor tests exist.
- [ ] **Deep playthrough of all 378 titles** — **Beyond the compatibility claim.** The
  soak is not a scripted full-game completion.

---

## 6. Execution order

1. **Compliance and evidence:** `REL-14` runs in parallel as an external review. Keep the
   completed 414-title `TEST-09` baseline current before changing emulation behavior; the
   1,371-image tier stays deferred.
2. **Release and packaging:** publish `REL-08`/`REL-10`; `REL-09` repository/sandbox tooling
   is shipped with physical gamepad/audio acceptance remaining. Start `REL-15` only after
   `UX-16` signing is available.
3. **Product quick wins:** complete — `UX-40`, `UX-41`, `UX-43`, `UX-48`, `UX-50`.
4. **Library 2.0:** complete — `UX-39`.
5. **Accessibility and couch play:** complete — `UX-44`.
6. **RetroAchievements 2.0:** complete — `UX-42`; bonus subsets blocked by API.
7. **Netplay:** `NET-02` certificate renewal and fresh two-NAT acceptance. `NET-03` complete.
8. **Rendering:** `VID-20` true-2x completeness first, then `VID-21` GPU CEL as a bounded
   probe.
9. **Media/preservation:** `SYS-29` real MDS/CCD evidence. `SYS-31`'s ODE
   device/CLI path is shipped; desktop root wiring and a real ODE-aware homebrew
   acceptance run remain. `SYS-30` disc patches is complete.
10. **Platform evidence:** `PLAT-06`, `PLAT-17`, and `PLAT-05` when the named hardware is
    reachable. `PLAT-19` stays blocked on Avalonia Wayland support.

**Stop rule:** do not start P2/P3 product work while a P0 compliance item, P1 platform
smoke, or packaging gate is failing.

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

**Rules:** port behavior, not code; one reference per change; tests first; preserve
determinism; keep the core single-threaded by default; do not anchor to Opera bugs; do not
ship copyrighted BIOS/game content; document intentional divergence in `PortingNotes.md`.
Aaru/cdirip/libcdio are format references only: implement parsers in-tree and cover them
with representative and malformed-input tests; do not copy code or ship binaries.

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
- [DiscPatches.md](DiscPatches.md) — IPS/BPS patch behavior and evidence.

Detailed pre-2026-12-11 history is retained in git history. New work belongs here; a
completed item moves from §2 to §4 when its done-when line is satisfied and its evidence
is recorded. Blocked/residual decisions stay in §5 until their revisit condition changes.
