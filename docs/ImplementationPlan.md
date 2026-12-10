# 5DO — Missing Features

**Snapshot:** 2026-12-10
**Release:** v1.22.0
**Status:** the compatibility program is complete. This file tracks **remaining work
only**; completed items, their evidence, the full stable-ID history, and the completed
portions of partially open IDs are in
[ImplementationPlanArchive.md](ImplementationPlanArchive.md) Part II §10–§20.
**Open items:** 24 — 2 P0 compliance/evidence, 6 P1 platform/release, 8 P2
product/rendering/netplay, 8 P3 optional. Several rows are **Partial** and list only the
remaining work; shipped sub-features are archived.

> **Filter rule.** An item belongs in §3 only when it can be completed and evidenced with
> the current corpus, the current codebase, and obtainable hardware or CI. Items blocked
> by licensing, missing hardware, unavailable reference captures, or open-ended research
> are archived in §20 and are **not** checkboxes.
>
> **Evidence rule.** A task is complete only when its **Done when** line is satisfied and
> the capture, hash, frame count, BIOS/disc identity, test, or release artifact is
> committed. Completed rows and shipped sub-features move to the archive; they are not
> kept here.

---

## 1. Completed baseline

The v1.22.0 baseline, completed IDs, release notes, reference-audit findings, and the
completed portions of still-partial IDs are in
[ImplementationPlanArchive.md](ImplementationPlanArchive.md) §10–§20. Do not reopen a
completed ID without new measurement. This plan intentionally keeps no shipped feature
rows.

---

## 2. How the remaining backlog works

- **Priority:** **P0** compliance/player-visible quality/evidence, **P1** release/platform
  hardening, **P2** product/accuracy features, **P3** optional product polish.
- **Effort:** **S** under 3 developer-days, **M** 3–10, **L** 10–30, **XL** 30–90+.
- **Status:** **Open** (not started), **Partial** (a usable subset ships; only remaining
  work is listed), **Candidate** (probe first, commit only on evidence), **Awaiting
  hardware**, **Awaiting external review**, **Awaiting certificate**.
- **One feature per change.** Do not mix accuracy, rendering, and UX work in one change.
- **One root cause per fix.** Every fix starts from a failing title, test, or panel row.
- **No speculative work.** If a task cannot change a status, a gate, or a release
  artifact, it does not belong in P0/P1.
- **No duplicate entries.** Reference an ID instead of restating the same work.
- **Partial rows list remaining work only.** Shipped sub-features are recorded in the
  archive; do not re-narrate them as missing work.
- **Blocked items stay blocked.** Moving an item from §4 to §3 requires the named blocking
  condition to be resolved first.

---

## 3. Missing features — achievable backlog

### 3.0 P0 — Compliance and evidence

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **REL-14** | Awaiting external review | S | **RetroAchievements hardcore client approval**: obtain approval, flip the switch, remove the pending wording, and record a live hardcore award. The client code path and rules are already complete. | The remaining step is RetroAchievements' external review, not 5DO code. | The approval is recorded; `RetroAchievementsCompliance.IsHardcoreApproved()` returns `true`; the pending wording is removed from KnownIssues/FAQ/README; a live hardcore award is recorded. |
| **TEST-09** | Deferred | L | **Full-library extended soak**: the 414-title unique-title tier is the accepted baseline. The 1,371-image 10,000-frame tier is deferred by owner decision (2026-11-29); the Policenauts 30k stall and weekly/release gate remain optional follow-ups. | The resumable Linux runner and per-title results already exist. | The 414/414 baseline remains current with 0 crashes and 0 loadability/status regressions; any resumption of the 1,371-image tier is explicitly documented. |

### 3.1 P1 — macOS platform

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **PLAT-17** | Partial | S | **macOS Retina 2x row**: validate the shell on a HiDPI display. The paravirtual host advertises only 1:1 modes, so `backingScaleFactor` stays 1.0. The 1x matrix is archived. | `PixelSizeTests` and the `MacMetalSurface` drawable math already cover points × backing scale. | A run on a HiDPI display records `scale 2.0`, a drawable at twice the points, and an unstretched 4:3 viewport in Performance.md §8.8. |
| **PLAT-05** | Awaiting hardware | S | **macOS physical gamepad detection**: detect and map a physical controller through the existing eight-player profile. The IOKit HID source and 21 mapping/profile tests are archived; only the host is missing. | Only the physical check needs a macOS host with a connected controller. | A macOS gamepad is detected and mapped through the existing eight-player profile. |

### 3.2 P1 — Presentation and performance validation

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **PLAT-06** | Partial | M | **GLES 3.1 and Tier B timing validation**: run real GLES 3.1 hardware and a real Tier B percentile run. The earlier DPI/ANGLE/4K matrix is archived. | The renderer and benchmark harness exist; only the named hardware is missing. | Results are recorded in Performance.md §8.8, with every residual labeled `validated` or `best-effort`. |

### 3.3 P1 — Release, packaging, and updates

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **REL-08** | Open | M | **Third-party channel listings**: publish the AUR package, AppImageHub entry, and itch.io project page under the retained non-commercial terms. | These channels accept a repackaged upstream release and need no code change. | `yay -S 5do-bin` installs and launches on Arch; the AppImageHub entry appears; the itch.io page serves the current AppImage with the FreeDO notice and GPL-2.0 database text. |
| **REL-09** | Partial | L | **Flatpak sandbox and self-hosted distribution**: verify gamepad, audio, and display-sleep inhibit inside the sandbox, then add a self-hosted repository. Flathub is **not eligible** under the retained terms. | The runtime supplies GL/audio and the manifest only repackages the self-contained apphosts. | `flatpak install --user ./5do-<arch>.flatpak` then `flatpak run io.github.purelogiccode.FiveDO` launches with gamepad, audio, and display-sleep inhibit working; CI runs `5do-cli selftest` inside the sandbox; the self-hosted repository is documented. |
| **REL-10** | Partial | S | **Steam Deck and EmuDeck integration**: add the upstream EmuDeck/RetroDeck 3DO entry, which needs their repository. | evdev gamepads and display-sleep inhibit are validated on Linux hardware; the rest is presentation/documentation. | A Deck user installs from the AppImage or EmuDeck, boots a game with a controller, and reaches gameplay without a keyboard; setup steps are in Installation.md. |
| **REL-15** | Partial | M | **In-app updater**: the startup check and release-page browser link exist. Add download, SHA-256/signature verification, and installer/portable-bundle replacement, phased per platform after `UX-16` signing. | The release feed, asset names, and checksums already exist; the update dialog and `UpdateChecker` are implemented. | Windows portable/installer and AppImage/DMG paths download, verify, and apply an update with rollback on failure; the update still works offline/declined; docs record the trust model. |

### 3.4 P2 — Product and UX

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **UX-39** | Partial | M | **Library 2.0 / game details**: add an in-app **Look up metadata** action (existing catalog client and offline cache), a rich details pane (description, genre, players, developer/publisher/year, playtime/last played, achievements, save slots, screenshots/media, compatibility link), genre/publisher/year/region/players facets, custom collections/hidden/random, multi-disc set grouping with a disc selector and auto-playlist. | The library, metadata client/cache, cover catalog, compatibility data, save slots, and RA client already exist. | The desktop can look up metadata from a configured catalog and works offline from cache; the details pane shows every field; facets/collections/filters work; multi-disc games group and launch the selected disc; RA progress appears without opening the game; tests/docs. |
| **UX-40** | Open | S/M | **In-app compatibility and recommended settings**: add a panel from `docs/data/compatibility.json` + `playability-grades.csv` showing grade, notes, known issues, and recommended BIOS/region/input/CEL/fix; add **Apply recommended settings** and docs links. | The compatibility data and per-game profile model already exist. | Every game with compatibility data shows the panel; applying recommendations changes only profile fields and preserves explicit user overrides; tests/docs. |
| **UX-41** | Partial | M | **Input and hotkey polish**: per-game keyboard/gamepad bindings, optional host rumble/haptics, and Set All/Clear All in the binding editor. Named input profiles with import/export and the configurable stick response curve are complete and archived. | The input profile, hotkey routers, gamepad mapper, eight-player editor, quick menu, and hotkey editor already exist. | Per-game bindings apply; optional haptics are opt-in; Set All/Clear All work; tests/docs. |
| **UX-42** | Partial | M | **RetroAchievements 2.0**: badge images and in-game overlay, a dedicated leaderboard browser, bonus/specialty/exclusive set selection, screenshot-on-unlock, an offline leaderboard-score queue, and optional unofficial sets. Hardcore approval stays `REL-14`. | The rcheevos-compatible engine, RA API client, OSD, screenshot pipeline, and save-state section already exist. | Badges render in toasts and the achievements window; the leaderboard browser lists definitions/entries; bonus sets are selectable; unlocks capture a screenshot; leaderboard scores queue and retry; tests/docs. |
| **UX-43** | Partial | S | **Privacy and trust**: store the RetroAchievements token in the OS keychain/DPAPI/libsecret instead of plaintext `settings.json`. The Settings > Privacy toggles, token clear, live "What is sent" payload preview, and documentation are complete and archived. | The log sink, stats client, settings store, secure-storage APIs, and diagnostics scrubber already exist. | The token is not plaintext or can be securely migrated/cleared; tests/docs. |
| **UX-44** | Partial | M/L | **Accessibility and couch UI**: add UI scale/text size, a light/high-contrast theme, screen-reader labels, controller-only navigation for the library/settings/dialogs, and a larger Deck layout beyond the welcome guide. | The Deck welcome layout, controller chord, and Avalonia theme resources exist; the remaining work is focus/navigation and styling. | UI scale works at 100–200%; the theme switch works without restart; keyboard/gamepad navigate the library/settings/dialogs; tests/docs. |
| **UX-48** | Open | M/L | **Cheat search / RAM search**: add first/last/equal/less/greater searches, value filters, freeze, and generate `write` codes, integrated with the Cheats window and CLI. | The cheat engine, memory access, and cheat document format already exist. | A user can find a value and create a working cheat without an external debugger; tests/docs. |
| **UX-50** | Partial | S/M | **TAS multi-player editing**: extend `InputRecorder` and the input timeline to all PBUS ports, preserving deterministic per-frame packets. The movie editor already edits every recorded player. | The movie format stores full PBUS packets and the editor supports all players; the recorder/timeline are the remaining player-1-only surfaces. | Record and replay a multi-player movie with matching frame/state hashes; tests/docs. |

### 3.5 P2/P3 — Netplay

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **NET-02** | Partial | M | **VPS lobby and NAT traversal prototype**: the emulator-agnostic ASP.NET Core 11 server lives in the separate **GameLobby** solution with room/join codes, WebSocket signaling, TCP control relay, UDP punch coordination, relay fallback, rate limits, quotas, health monitoring, and an admin dashboard. Remaining: the reconnect finish race, desktop resilience to a hard network cut, and automated origin-certificate renewal. | The control plane, relays, 5DO transport, desktop lobby, and headless probe are implemented. | Two 5DO peers complete a lobby-hosted session from different NATs with direct and relay evidence; both peers finish after a mid-session reconnect; the probe/lobby tests pass; an XGrid netplay session joins the same room contract. |
| **NET-03** | Partial | M | **Netplay social QoL**: add in-session chat, ping/quality display, invite links, and automatic delay tuning. Relay encryption, matchmaking, authentication, spectator mode, and more than two players remain out of scope. | The lobby, control channel, metrics, and CLI/desktop dialogs already exist. | Chat and ping are visible; invite links join a room; delay tunes automatically from measured RTT; tests/docs. |

### 3.6 P2/P3 — Rendering completeness

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **VID-20** | Candidate | L | **True 2x production completeness**: add bitmap/SPORT high-resolution sampling and framebuffer-read semantics, validated per title across the 378-title corpus. The `--true-2x` base path, gate removal, and OpenGL upload fix are archived. | The existing path writes independent 480-line fields and matches the reference on a 3D and a 2D title; the frame-hash harness can gate every step. | The 50-title panel and 378-title corpus run with true 2x where validated; native frame/state/audio hashes stay unchanged; Road Rash transitions show no stale rows; the mode is available or documented per title; results are recorded. |
| **VID-21** | Candidate | XL | **GPU 3D CEL rasterization**: move packed, scaled, and arbitrary CEL rasterization to the GPU with palette/CLUT-correct output, texture sampling/filtering, SPORT fill/copy interaction, and a CPU fallback. Keep the CPU rasterizer as the accuracy oracle and compare every stage. | 5DO owns the CEL parser, CLUT/VRAM layout, and GL/Vulkan/D3D11 presenters; the 50-title panel and true-2x captures provide the oracle. | A GPU path matches the CPU reference on at least the 50-title panel at frame 300 with zero pixel differences; the default path is unchanged; all three backends agree; the CPU fallback remains; a named title measures faster; otherwise the probe is closed with evidence. |

### 3.7 P3 — Media, hardware, and preservation

| ID | Status | Effort | Missing work | Why it is achievable | Done when |
|---|---|---|---|---|---|
| **SYS-29** | Partial | M | **Representative real-image validation**: the read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB readers, factory/scanner/file-picker wiring, and synthetic/malformed tests are archived. Remaining: open representative real 3DO MDS/MDF and CCD/IMG/SUB images, list tracks, verify sectors, and compare the 600-frame hash/PC with the equivalent BIN/CUE. | The `DiscImageFactory`, sector normalization, track table, and `disc info`/`tracks`/`verify` commands exist. | Representative images open, list tracks, verify sectors, and boot to the same 600-frame hash/PC as BIN/CUE; malformed inputs fail with typed errors; tests/docs. |
| **SYS-30** | Open | M | **Disc patch manager**: apply user-supplied IPS/BPS translation or bug-fix patches to ISO/BIN images (single data track first), with CLI `disc patch`, a desktop action, per-game patch profiles, source-image immutability, source/target hash verification, and no bundled patches. | `IDiscSource`, `disc convert`, the library metadata model, and per-game profiles already exist; IPS/BPS parsers are small. | A patched image boots with the same frame hash as a separately pre-patched reference; bad source hashes are rejected; the original image is untouched; tests/docs. |
| **SYS-31** | Open | M | **ODE virtual-disc guest API**: model Opera's ODE TOC window/list, playlists, guest file create/open/read/write/seek, launch, and update commands. 5DO has ODE-style disc swapping and M3U but not the guest file protocol. | The CD-ROM command state machine and M3U/disc-swap layer already exist; the reference behavior is documented in opera-libretro. | An ODE-aware title/homebrew browses and launches a disc from the virtual root; path sandboxing is enforced; save-state blocking during an active ODE session is documented; tests/docs. |

---

## 4. Blocked, residual, or not achievable (do not add checkboxes)

The blocked, residual, and out-of-scope decisions are archived in
[ImplementationPlanArchive.md](ImplementationPlanArchive.md) §20. They are not missing
features and are not part of this implementation backlog; the archive records the revisit
condition for each one.

---

## 5. Execution order

1. **Compliance and evidence:** `REL-14` runs in parallel as an external review. Keep the
   completed 414-title `TEST-09` baseline current before changing emulation behavior. The
   broader 1,371-image tier stays deferred by owner decision.
2. **Release and packaging:** publish `REL-08`/`REL-10` and finish the self-hosted Flatpak
   repository/sandbox checks (`REL-09`). Start `REL-15` only after `UX-16` signing is
   available.
3. **Product quick wins:** `UX-40` compatibility/recommended settings, `UX-41` input and
   hotkey polish, `UX-43` privacy/trust, and `UX-50` TAS multi-player editing. These are
   small, independent, and do not touch emulation behavior.
4. **Library 2.0:** `UX-39` details/metadata/facets/multi-disc/achievement progress.
5. **Accessibility and couch play:** `UX-44` UI scale/themes/controller-only navigation.
6. **RetroAchievements 2.0:** `UX-42` badges, leaderboard browser, bonus sets, screenshot
   on unlock, offline leaderboard queue.
7. **Netplay:** `NET-02` reconnect finish race/hard network cut/certificate renewal;
   `NET-03` chat/ping/invite/auto delay.
8. **Rendering:** `VID-20` true-2x completeness first, then `VID-21` GPU CEL as a bounded
   probe.
9. **Media/preservation:** `SYS-29` real MDS/CCD evidence, `SYS-30` disc patches,
   `SYS-31` ODE guest API.
10. **Platform evidence:** `PLAT-06`, `PLAT-17`, and `PLAT-05` when the named hardware is
    reachable. `PLAT-19` stays blocked on Avalonia Wayland support.

**Stop rule:** do not start P2/P3 product work while a P0 compliance item, P1 platform
smoke, or packaging gate is failing. §4 items stay blocked until their revisit condition
is met.

---

## 6. Verification commands

```powershell
# Build, test, format, static analysis
dotnet build 5DO.sln -c Debug
dotnet test 5DO.sln -c Debug --no-build --no-restore
dotnet format 5DO.sln --verify-no-changes --no-restore
jb inspectcode 5DO.sln --severity=WARNING --no-updates --no-build --output=inspectcode.sarif

# Documentation and public-claim consistency
mkdocs build --strict

# Frontend smoke and host diagnostics
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --smoke-test
dotnet run --project src/FiveDo.Cli -c Debug -- doctor --strict
dotnet run --project src/FiveDo.Cli -c Debug -- bios discover --json

# Native platform runtime smoke (macOS arm64, Linux arm64, Windows arm64)
gh workflow run platform-runtime.yml

# Release bundles
pwsh -NoProfile -File packaging/package-bundle.ps1

# Full-library extended soak (TEST-09). The resumable unique-title pass runs on the
# linuxgpu host; see AGENTS.local.md for the SMB mount and results layout.
python tools/full-library-soak.py --jobs 4 --timeout 1800 --out results
python tools/full-library-soak.py --status --out results
```

```bash
# Linux packages and checksums, AppImage, and Flatpak (Linux or WSL)
bash packaging/linux/build-deb.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-rpm.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-appimage.sh --bundle artifacts/bundle/linux-x64 --name 5do-x86_64.AppImage
bash packaging/linux/build-flatpak.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
( cd artifacts/installers && find . -maxdepth 1 -type f \
    \( -name '*.deb' -o -name '*.rpm' -o -name '*.AppImage' -o -name '*.flatpak' \) \
    -printf '%f\n' | sort | xargs -r sha256sum > SHA256SUMS-linux.txt )
```

The macOS runbook is [BuildAndTest.md](BuildAndTest.md) §7.2. Compatibility and quality
regression gates stay enforced by `compat-baseline.yml` and
`tools/verify-playability-grades.py`; the full release gate is
[ReleaseChecklist.md](ReleaseChecklist.md). Keep a local copy of each bundle in
`src/FiveDo.Frontend.Avalonia/bin/Release`, remove PDB/XML files, and publish
`SHA256SUMS.txt`.

---

## 7. Reference strategy

| Reference | Role | Use it for |
|---|---|---|
| `References/opera-libretro-master` | Timing/behavior oracle | CD-ROM, DSP, peripherals, SWI HLE, boot ROM, accuracy fixes |
| `References/4DO-master` | Compatibility oracle | Game database, fix flags, known-bad titles, UI behavior |
| `References/fourdo-code-r389-trunk` | **Duplicate of 4DO-master** | Byte-identical 4DO 1.3.2.4 snapshot; do not budget a separate regression comparison |
| `References/FourDO Ported` | Porting notes/code | 4DO-to-C# mapping and conventions |
| `References/freedo-master` | Original core reference | FreeDO quirks, ARM/CLIO/MADAM/DSP baseline; core-only, no shell |
| `References/CPP_SimpleGui` | Opera test harness | Differential runs and reference captures |
| `References/Docs`, `References/Docs2`, `References/Docs3` | Hardware/SDK documentation | ARM60, 3DO, CD-ROM, VDLP, and Portfolio details |
| `References/Aaru` | Disc-image format reference | MDS/MDF, CCD/IMG/SUB, CDI/NRG edge cases, sector normalization (`SYS-29`) |
| `References/cdirip`, `References/libcdio` | Optical-format references | CDI layout, track/sector parsing, and physical-drive behavior |
| `References/RMG-master`, `References/rpcs3-0.0.43` | UX benchmarks only | Library, controller profiles, patch managers, compatibility surfaces, packaging, video recording, high-refresh presentation |

**Rules:** port behavior, not code; one reference per change; tests first; preserve
determinism; keep the core single-threaded by default; do not anchor to Opera bugs; do not
ship copyrighted BIOS or game content; document intentional divergence in
[PortingNotes.md](PortingNotes.md). Aaru/cdirip/libcdio are **format references only**:
implement the parsers in-tree and cover them with representative images and malformed-input
tests; do not copy their code or ship their binaries.

**Reference-audit notes (2026-12-10):**

- `4DO-master` and `fourdo-code-r389-trunk` are byte-identical 4DO 1.3.2.4 trees; the
  r389 folder is not a separate historical snapshot.
- `freedo-master` is a static core (`libfreedo.a`) with no shell; the only FreeDO GUI is
  the sibling Qt frontend, which lacks save-state UI, cheats, CD-DA/CUE/multi-track,
  mouse/lightgun, region/PAL, and a CLI.
- `opera-libretro`’s 18 core options are covered by 5DO. The only reference behavior not
  modeled is the ODE virtual-disc guest file API (`SYS-31`); the rest of Opera’s gaps
  (physical CD, cheats, achievements, filters/crop/aspect, frame skip, auto-region) are
  5DO strengths.
- Do not treat 4DO’s fix table as authoritative: `FIX_BIT_TIMING_2` is assigned but never
  tested in this snapshot, and `FIX_BIT_TIMING_4`/`7` are never assigned. 5DO’s
  [FixParity.md](FixParity.md) records the actual mapping.

---

## 8. Evidence and history

- [Status](Status.md) — current position and release state.
- [Compatibility](Compatibility.md) — supported set and platform evidence.
- [5DO vs 4DO vs Phoenix](CompatibilityComparison.md) — unique-title matrix.
- [BeyondTitleEvidence.md](BeyondTitleEvidence.md) — per-title captures and failure reasons.
- [KnownIssues.md](KnownIssues.md) — current limitations.
- [DifferentialHarness.md](DifferentialHarness.md) — Opera comparison and panel evidence.
- [TestCorpus.md](TestCorpus.md) — test inventory and dated batches.
- [ReleaseLegalReview.md](ReleaseLegalReview.md) — `REL-13` licence decision, 4DO database
  provenance, and channel eligibility.
- [GPL-2.0.txt](GPL-2.0.txt) — complete GPL-2.0 text for the 4DO game database.
- [ReleaseChecklist.md](ReleaseChecklist.md) — release gate.
- [ImplementationPlanArchive.md](ImplementationPlanArchive.md) — completed baseline,
  results, completed backlog rows, reference-audit findings, and the completed portions
  of partial IDs (§10–§20).

The archive is retained for traceability only. New work belongs in this file; a whole
item leaves this file when its **Done when** line is satisfied, and a shipped sub-feature
of a partial item moves to archive §19.
