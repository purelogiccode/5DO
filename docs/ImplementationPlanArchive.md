> **Archived 2026-11-08; merged 2026-11-09; consolidated 2026-11-17; partial-delivery
> split 2026-11-25.** This file is the evidence and completed-history store. Do not add
> open tasks here. The active backlog is [ImplementationPlan.md](ImplementationPlan.md),
> which now carries only the remaining work for each open ID.
> **Part I** below is the 2026-11-08 plan snapshot. **Part II** holds the completed
> baseline, results, completed backlog rows, partial deliveries, stable IDs, platform
> workstreams, and release history through v1.21.0.

<a id="master-dashboard"></a>
# 5DO — Implementation Plan

**Snapshot:** 2026-11-08 (feasibility revision)
**Current release:** `1.6.0`
**Repository:** <https://github.com/purelogiccode/5DO><br>
**Branch:** `master`<br>
**Status:** **2,051 tests pass**; build, format, and InspectCode are clean. The local collection now inventories **1,371 disc images**, which collapse to **414 unique titles** and a **378-title game test set**. The new 3-way matrix matches **232 titles to 4DO** and **246 to Phoenix** (194 to both), with **0 loadability regressions**, **5 titles where 5DO is ahead of 4DO**, and **0 untested**; the four no-video results are secondary media/homebrew, not retail game regressions. Tier B batches 1-4 reviewed **107 titles** (81 `Good`, 26 `Playable`); **307 titles** still have automated loadability only. The remaining `Behind` rows are **22 vs 4DO / 25 vs Phoenix**, all explicit and documented. The 50-title accuracy panel keeps **50/50 frame hashes** and **150/150 audio hashes** at frames 60/120/300. The 594-disc legacy sweep remains **593 rendered, 1 known failure** (Crash 'n Burn Japan). Full evidence: `docs/CompatibilityComparison.md`, `docs/DifferentialHarness.md` §8, `docs/GameCompatibilityResults.md`.
**Goal:** beat 4DO and Phoenix on **measured, player-visible compatibility**, and remain the best standalone desktop 3DO emulator on Windows, Linux, and macOS.<br>
**Plan shape:** **three phases, one corpus, one comparison, four gates.** Research, product, and speculative timing work are out of scope until the compatibility gate is green.

> **2026-11-08 feasibility revision.** The previous plan carried 49 open IDs, eight gates, and an 800-850 developer-day backlog. That is not a plan; it is a wish list. This revision keeps every stable ID for traceability, but only **nine backlog entries** are allowed to block a release. Everything else is explicitly deferred or closed in §3.4, with a revisit condition. The full per-image differential is replaced by the **414-title unique corpus**; the open-ended timing audit is replaced by a **time-boxed residual** that must show a game-visible effect to stay open.

> **This was the single source of truth until 2026-11-08.** It replaced the former
> dashboard, milestone log, feature spec, parity audit, and session handoff. It is now
> historical; the active task list is [ImplementationPlan.md](ImplementationPlan.md).

---

## 1. How to use this plan

1. **Work the phases in order.** Phase 1 is the only compatibility phase; do not start Phase 2 before every unique title has a status, and do not start Phase 3 before the peer comparison has no unexplained regression.
2. **The unique corpus is the test set.** Compatibility claims are made on the **378-title game test set**, not on 1,371 regional copies. The image inventory is for loadability and duplicate accounting only.
3. **One feature per change, tests first.** Every behavior change needs a unit, golden, differential, or scripted test. State the reference: Opera, 4DO, hardware documentation, or a 5DO decision.
4. **Evidence before checkbox.** Mark an item done only when its "Done when" line is satisfied and the evidence is committed or linked.
5. **No work without a player-visible outcome.** If a task cannot change a game's status, a gate, or a release artifact, it belongs in §3.4, not in the backlog.
6. **Timing work is conditional.** Open `CORE-02`/`CORE-03`/`CORE-06`/`CORE-07` only when a matrix regression or a panel divergence points at that subsystem. A trace difference with no game-visible effect is documentation, not a release blocker.
7. **No default timing change without panel evidence.** A 40-title, 300-frame sample is a smoke test, not a gate.

### Legend

- `[ ]` — remaining work. `[x]` is used only in the completed log.
- **Pending** — not started, or research/design only.
- **Partial** — a usable subset ships; the remaining scope is listed in the item.
- **Conditional** — work only if the measurement panel proves it changes a game-visible outcome.
- **Deferred** — explicitly out of scope for this plan; see §3.4.
- **Closed** — a recorded decision not to pursue the work; it is not "done".
- **Priority** — **P0** correctness/compatibility, **P1** release evidence, **P2/P3** post-compatibility.
- **Effort** — **S** under 3 developer-days, **M** 3-10, **L** 10-30, **XL** 30-90+.

---

## 2. Current state

### 2.1 Verified snapshot (2026-11-08)

| Gate | Result |
|---|---|
| Build | `dotnet build 5DO.sln -c Debug` - **0 warnings, 0 errors** |
| Tests | **2,051 / 2,051 passed** in Debug |
| Format | `dotnet format --verify-no-changes` - clean |
| Static analysis | `jb inspectcode --severity=WARNING` - **0 results** |
| CLI | `5DO 1.5.0 (FiveDo)`; `selftest --json` - all checks `ok: true` |
| Corpus inventory | **1,371 images**, **653 distinct game IDs**, **414 unique titles**, **378 game test set** |
| 3-way comparison | 4DO **232** matched, Phoenix **246** matched, both **194**; **0 regressions**, **5 ahead of 4DO**, **22 `Behind` vs 4DO / 25 vs Phoenix** (107 reviewed titles, all explicit) |
| 50-title panel | **50/50 captured, 0 errors**; **50/50 frame hashes** at 60/120/300; **150/150 audio hashes** |
| Scripted input | 5 titles, 900 frames; **5/5 frame hashes** at 60/300/600; input changes guest output |
| 3,000-frame sample | 4/5 video matches; Road Rash still diverges; first behavioral difference is CD cadence |
| Legacy sweep | **594 discs, 593 rendered, 1 known failure** (Crash 'n Burn Japan) |
| Visual/input validation | **12 titles** in the curated matrix; a handful have scripted gameplay |

The corpus and comparison numbers come from `artifacts/corpus/inventory.json` and `docs/data/compatibility-comparison.json`; the `J:` corpus is not mounted in every session. Re-run §7 before quoting them.

### 2.2 What "better than 4DO and Phoenix" means

"Better" is not a feature list. It is measured on the **same BIOS, same unique titles, and same input scripts**:

| Claim | Evidence required |
|---|---|
| Better coverage | All **378** unique games have a dated 5DO status; every image-only exception is explained. |
| No regressions | **Zero** titles where 4DO or Phoenix loads/plays and 5DO does not; every remaining gap has a root cause. |
| Better playability | The **top 50** titles are **100% reaching gameplay** and **≥95% Good or Playable**. |
| Better accuracy | The 50-title panel has no video or audio divergence; remaining CD cadence differences are documented and do not change the player-visible path. |
| Better disc support | Only the matrix titles that need CD-DA, multi-track, or multi-disc are verified; not a speculative full-collection program. |
| Better input | The matrix titles that need mouse, lightgun, arcade lightgun, flightstick, or trackball are verified. |
| Better product | Save states/rewind, CHD, library, per-game profiles, 4K output, and six-platform packaging stay shipped; new product work is deferred. |

A **Good** title boots, reaches gameplay, survives 10 minutes of scripted input without a hang or crash, and has no visible or audio defect a player would notice. **Playable** means it runs but has a documented defect. **Unplayable** means it does not reach or sustain gameplay.

### 2.3 Shipped baseline

These are done and must not regress. They are listed here once; the backlog contains only missing work.

| Area | Shipped capabilities |
|---|---|
| Core | ARM60 interpreter; CLIO timers, FIFO, DMA, interrupts; MADAM CEL/pixel/matrix; VDLP; SPORT; DSP; XBUS; CD-ROM; NVRAM; Quartz state v4; save states v3; rewind buffer; fast-forward; cheats; TAS movie container/record/replay/verify/branch; six-port PBUS input |
| Disc | ISO/BIN/CUE/CHD, parent/child CHD, multi-track TOC, CD-DA mixing and volume, M3U/M3U8 playlist, live/F3/UI/CLI swap, guest inject, Opera FS parser, prefetch cache, Redump/No-Intro DAT verification, library health badges |
| Video | OpenGL/GLES two-stage presenter; optional Vulkan offscreen and Win32 surface; optional Direct3D 11 Windows presenter; 4K output; nearest/accurate/sharp-bilinear/CRT/xBR/HQx/FSR (HQx is a GPU rule-table pass); per-edge overscan; void border/color; opt-in line-doubled high-res; 480i/240p detection with bob/weave/blend field handling; presentation frame delay; VRR/adaptive-sync compositor presentation; screenshots; gallery filters/compare/export/sidecars; GIF recording |
| Audio | Exact 44.1 kHz clock; OpenAL Soft; WAV capture; `audio analyze`; CD-DA mix; volume/mute; audio-driven pacing; −250…250 ms audio sync offset; queue-latency/underrun counters; AOT null-device validation |
| Frontend | Library scan/dedupe; local and online cover art; favorites/playtime/history; offline metadata editor; settings; keyboard/gamepad bindings; ten save slots with thumbnails; screenshot gallery; log viewer; disc browser/info; BIOS/NVRAM manager; OSD/quick menu; input display; playlist editor; portable mode; instance lock; diagnostics bundle; startup update check; startup auto-open of the last BIOS/disc; 0-2 frame run-ahead; 0-8 frame presentation delay; VRR option; software input-latency overlay |
| CLI | `run`, `trace`, `bench`, `selftest`, `info`, `disc dump/tracks/verify/playlist`, `library verify`, `covers update/download/match/verify/cache`, `fs`, `bios`, `nvram`, `cheat`, `movie`, `settings`, `audio`, `state`, `disasm`, `update` |
| Release | v1.5.0 six bundles; versioned archives; checksums; legal/attribution sign-off; OpenAL LGPL obligations |

**Scope decisions (unchanged):** WebAssembly/browser, Android/iOS, Raspberry Pi, and Steam Deck are **out of scope**. Desktop Windows, Linux, and macOS (x64/arm64) remain the supported targets. 4K *internal* CEL rendering is research, not a release blocker; 4K *output* upscaling is supported. Distribution remains free, open-source **donationware** under the FreeDO modified GNU LGPL (non-commercial; voluntary donations only).

### 2.4 Evidence gaps that block the claim

1. **Loadability is not playability.** The matrix has **107 manual gameplay grades** and **307 automated loadability results**, with **0 untested**; the four `No video` rows are secondary media/homebrew. Tier B's ~100-title target is met; the grade gap is now the work.
2. **The peer comparison is now explicit, not unknown.** After Tier B batches 1-4, **107 titles have a manual grade** and **22 rows remain `Behind` vs 4DO / 25 vs Phoenix**. Every one has a recorded reason (lightgun menu, media disc, instructional disc, or a missing title-specific script); none is an unexplained loading failure.
3. **The CD cadence residual is still open.** Eleven 50-title panel titles diverge in command cadence at frame 300; video and audio still match. It is a diagnostic difference until a title shows a player-visible effect.
4. **Platform evidence is asymmetric.** Windows and Linux are validated; macOS is documented best-effort. That is acceptable for the compatibility claim but must be stated in the release notes.

**Honest current claim:** 5DO is a better *product* than 4DO, a credible challenger to Phoenix, and — on the tested panel — video/audio-accurate. It is **not yet a proven playability win**. Phase 1 exists to settle that.

### 2.5 Completed IDs (traceability only)

| ID | What shipped | Evidence |
|---|---|---|
| TEST-08 | Unique-corpus inventory and 5DO/4DO/Phoenix comparison: 1,371 images collapsed to 414 titles by game ID, canonical test-set selection, peer matching, regression/ahead verdicts, and committed JSON/CSV | `CompatibilityComparison.md`; `data/unique-corpus.csv`; `data/compatibility-comparison.json`; `tools/corpus-inventory.py`, `tools/generate-compat-comparison.py`. Log 2026-11-08. |
| TEST-07 | Reference oracle: fixed-seed deterministic captures, PC/CPSR/instructions, CD cycle/PC/instruction stamps, transcript and cadence classification, timer/read/register traces, instruction-phase triage, audio hash gating with sample alignment, scripted input, and the nightly baseline gate | `DifferentialHarness.md` §4.1/§4.2/§6/§8; `TestCorpus.md` 1.1bd; `test93-panel50-audio`, `test94-samples5-input`; 2,051 tests. Log 2026-11-08. |
| SYS-06 | RSA/unsigned-disc option; two-site in-memory patch; no BIOS or game content bundled | `BiosRsaPatch`; known No-RSA MD5s reproduced; signed-title hashes unchanged. Log 2026-11-06. |
| SYS-08 | CPU clock matrix 0.5x-4x; stock 12.5 MHz default unchanged; non-stock clocks are a compatibility variable | `Performance.md` §8.1/§8.3; five-title A/B. Log 2026-11-05. |
| SYS-12 | Portfolio OS SWI HLE (14 SWIs, opt-in); per-comment histograms | `ArmSwiHleTests`; 847,860 LLE steps vs 24,578 HLE; default-off hashes unchanged. Log 2026-11-04. |
| SYS-17 | Game database 653 records; 1,366 images; 100% metadata coverage; `gamedb scan/export/merge` | `GameDatabase.md`; 12 storage/host/CLI tests. Log 2026-11-05. |
| SYS-18 | Auto per-game profile; BIOS/region/fix/input applied with zero manual steps | Five-title evidence (WorldCup, Powers Kingdom, Slayer, Crash 'n Burn, Crime Patrol). Log 2026-11-05. |
| UX-26 | Online cover catalog: 473 unique WebP covers, 645/653 game IDs mapped, catalog + on-demand + 27 MB ZIP, annotation-stripped Jaro-Winkler fallback | `CoverArt.md`; 14 host tests; packager catalog reload/hash verification. Log 2026-11-07. |
| VID-04 | 480i/240p detection; bob/weave/blend; interlace-aware geometry; screenshots/GIF | `InterlaceProcessor`; 16 tests; five-title bob-vs-auto hashes. Log 2026-11-06. |

**Full completed-ID index (including the nine above):** FND-01, FND-02, FND-03, CORE-09, CORE-12, CORE-14, CORE-15, SYS-04, SYS-06, SYS-07, SYS-08, SYS-09, SYS-10, SYS-11, SYS-12, SYS-13, SYS-14, VID-04, VID-05, VID-06, VID-14, VID-15, AUD-05, TEST-07, TEST-08, UX-01, UX-02, UX-04, UX-11, UX-12, UX-15, UX-19, UX-23, UX-26, ENG-03, PERF-02, VID-12, BAK-12, BAK-17.

**Milestone aliases:** M9R/M9P → P3/P6/TEST-04; M10 → PERF-02; M12 → PERF-08; M13.5/M13.6 → TEST-06; M14 → VID-01/02/03; M15 → CORE-11/16 + FND-05.

---

## 3. Missing features — canonical backlog

Each entry is a single feature or a tightly-scoped bundle. **No feature appears in more than one category.** The backlog is deliberately short: everything that does not block Gates A-D lives in §3.4.

### 3.1 P0 — Playability proof

- [ ] **TEST-06 — Playability audit on the unique corpus**
  **Status:** Partial · **Priority:** P0 · **Effort:** L
  **Remaining:**
  - **Tier A (all 378 unique games): done.** Every unique title has a 5DO status; the initial pass had **371 automated loadability results and 43 manual grades, with 0 untested**. The 44 previously untested images now have a status; the four `No video` results are secondary media/homebrew, not retail games.
  - **Tier B (target ~100 titles): met.** **107 titles** have a 10-minute scripted pass and a checkpoint capture; **307 titles** remain automated loadability only.
  - **Tier C (top 50):** full gameplay review to `Good`/`Playable`/`Unplayable` with a reason and evidence.
  **Done when:** all 378 games have a reviewed status; Tier B has zero unexplained regressions; Tier C is ≥95% Good/Playable; the matrix and per-game database are updated.
  **Evidence (2026-11-08 batch 1):** the ten comparison diffs were run through a 10-minute 5DO-only scripted pass (`artifacts/tierb-behind-clean`, `benchmarks/diff/tierb-behind.json`). Five reached and sustained gameplay (**Battle Chess**, **Crash 'n Burn**, **Myst**, **Olympic Summer Games**, **Orbatak**) and were promoted to `Good`; the other five stay `Playable` pending title-specific scripts (Crime Patrol, Mad Dog II, Guardian War, Shootout at Old Tucson, Slayer).
  **Evidence (2026-11-08 batch 2):** 32 titles where both 4DO and Phoenix claim `Playable`/`Good` were reviewed with `--bios-auto`; **25 were promoted to `Good`** and **7 kept `Playable`** (20th Century Almanac, BladeForce, Carrier, Club 3DO, DeathKeep, Dennis Miller, Digital Dreamware). The ledger is `docs/data/playability-grades.csv`.
  **Evidence (2026-11-08 batch 3):** 32 more peer-flagged titles were run with `--bios-auto`; **24 were promoted to `Good`** and **8 kept `Playable`** (ESPN Golf, Family Feud, Hell, Insect War, John Madden Football, Jurassic Park Interactive, Kingdom, Life Stage). An 18,000-frame audio-hash pass produced non-zero hashes and `dspRunning` on all 32. The comparison moved to **75 reviewed titles** (54 `Good`, 21 `Playable`), **339 automated loadability only**, and **17/20 explicit `Behind` rows**. See `TestCorpus.md` §1.1bk.
  **Evidence (2026-11-08 batch 4):** the last 32 titles in the peer-flagged set were run with `--bios-auto`; **27 were promoted to `Good`** and **5 kept `Playable`** (N.O.B., Off-world Interceptor, Olympic Soccer, PGA Tour 96, Return Fire - Maps O' Death). Title-specific `tierb-panzer-start` and `tierb-quarterback-start` scripts confirmed Panzer General's scenario map and Quarterback Attack's kickoff/football gameplay. An extra capture pass confirmed Real Pinball's dark late frame is an attract/transition view, not a render failure. The comparison now has **107 reviewed titles** (81 `Good`, 26 `Playable`), **307 automated loadability only**, and **22/25 explicit `Behind` rows** — more evidence, not a regression. See `TestCorpus.md` §1.1bl.
  **Why first:** this is the only evidence that answers "better than 4DO and Phoenix" for a player. The old 594-title "renders" count does not.
  **Ref:** `docs/CompatibilityComparison.md`; `docs/Compatibility.md` §10/§13.

- [ ] **CORE-13 — Matrix-driven compatibility fixes**
  **Status:** Partial · **Priority:** P0 · **Effort:** L
  **Remaining:** review every title that `CompatibilityComparison.md` marks `Behind`; fix or re-grade it with evidence; fix Crash 'n Burn (Japan); retry any Tier A `No video` that is a retail title; add a regression test or matrix note for each change.
  **Done when:** the matrix has no unexplained regression; every remaining exception has a root cause and a documented workaround; Tier B is clean.
  **Rule:** do not add speculative per-title fixes. Every fix starts from a matrix row.
  **Ref:** `References/4DO-master/FourDO/Emulation/GameSource/GameDatabase.xml`; `docs/GameCompatibilityResults.md`.

- [ ] **CORE-11/16 + FND-05 — Regression harness on the unique corpus**
  **Status:** Partial · **Priority:** P0 · **Effort:** M
  **Remaining:** keep the 50-title panel green; add the 378-title loadability set to the weekly run; keep the image inventory as the duplicate/region record; publish a nightly dashboard with frame/audio/CD fields; document every allowance with a date.
  **Done when:** the nightly run has no unexplained divergence, and every allowance is documented and dated.
  **Rule:** a frame-hash match without PC/CD/audio evidence is a smoke result, not a pass.
  **Evidence (2026-11-08):** the audio-gated 50-title panel (`test93-panel50-audio/report.json`) captures **50/50 with 0 errors**, **50/50 frame hashes**, and **150/150 audio hashes** at 60/120/300; it leaves **39/50 phase-only** and **11 CD-only first behavioral divergences at f=300**. The same-frame retired-instruction delta is **11-20** at f=60, `-46..2,164` at f=120, and `-36,104..3,591` at f=300; **50/50 first PC/CPSR divergences are same-frame phase**. See `DifferentialHarness.md` §8.

### 3.2 P0 — Accuracy, time-boxed

- [ ] **CORE-04 — CD-ROM command and timing residual**
  **Status:** Partial · **Priority:** P0 · **Effort:** M (time-boxed)
  **Remaining:** close the 20th Century guest read-schedule residual or document it as a guest-scheduling difference with no video/audio impact; keep the command/status/metadata transcripts green; verify CD-DA and multi-disc only on matrix titles that need them.
  **Done when:** the 50-title panel has no video/audio divergence; every remaining CD cadence difference is documented with its first mismatch and its player-visible impact; no 594-sweep regression.
  **Why time-boxed:** the command table, status bytes, READ_ID payload, sector-time formula, FIQ delivery, and timer period already match. The residual is guest software pacing, not a CD register-contract bug.
  **Evidence (2026-11-08 increment 4):** the 5DO timer trace now emits the reference's FIQ/XBUS event kinds (`fiqgen`, `fiqwrite`, `xbussel`, `xbuspoll`, `xbusfiq` with source 1-5). On 20th Century both engines read the active-FIQ register **exactly 99 times** with identical masks. 5DO leaves the OS idle loop on the VBlank FIQ at **59,021,271** and issues `READ_DATA` at **59,063,402**; Opera stays idle until `READ_ID` at **70,080,576**. The periodic `READ_ID` cadence matches within **+0.21M cycles**. The residual is the guest file-system read-request schedule. **2,051 tests pass.**
  **Ref:** `opera_cdrom.c`; `docs/ReferenceStrategy.md` §6.

- [ ] **CORE-02 / CORE-03 / CORE-06 / CORE-07 — Conditional timing evidence**
  **Status:** Conditional · **Priority:** P1 · **Effort:** S each
  **Remaining:** open only when a matrix regression or a panel divergence points at CLIO timers, CEL busy, SPORT/XBUS/DMA, or FIQ/IRQ ordering. Record the trace, the game-visible effect, and the fix. Otherwise leave the subsystem at its measured-parity state and cite the evidence in `DifferentialHarness.md` §8.
  **Done when:** each item is either closed with reference evidence or promoted to P0 with a named title that changes status.
  **Evidence:** timer 14 is 12,384 cycles in Opera and 12,396 in 5DO; the Lemmings READ_ID-to-READ_ERROR residual is guest copy/decrypt work; the XBUS CD FIQ is level-held like the reference. `CORE-01` is closed (see §3.5).

- [ ] **AUD-01 — Audio output quality, reduced scope**
  **Status:** Partial · **Priority:** P1 · **Effort:** S
  **Remaining:** one 10-minute real-time soak on Windows and Linux with the null device and one real device; confirm 0 dropped samples/underruns; keep the existing sync-offset and device-recreation tests.
  **Done when:** the soak is clean on both platforms and the result is recorded in `Audio.md`.
  **Evidence:** `AudioSyncMilliseconds` applies a fixed host offset; `OpenAlAudioOutput` recreates output safely and exposes drop/underrun/latency counters; a 240-frame AOT null-device run reported 0 drops and 0 underruns.

### 3.3 P1 — Release blockers (not accuracy blockers)

- [ ] **ECO-04 — Windows and Linux release validation**
  **Status:** Partial · **Priority:** P0 for release · **Effort:** M
  **Remaining:** Windows x64/arm64 bundle smoke; Linux x64 (Hyper-V `LinuxMint`) full suite, CLI smoke, frontend `--smoke-test`, and a 3,000-frame disc boot; macOS x64/arm64 build validation with GPU presentation documented as best-effort.
  **Done when:** Windows and Linux pass the release gate; macOS builds and is documented; the six bundles are published with `SHA256SUMS.txt`.
  **Note:** this blocks the release gate, not the compatibility claim.

- [ ] **SYS-03 / SYS-15 / SYS-01 / SYS-02 — Conditional disc and input coverage**
  **Status:** Conditional · **Priority:** P1 · **Effort:** S each
  **Remaining:** run only the matrix titles that need PAL, lightgun/arcade/flightstick/trackball input, CD-DA, or multi-disc. Record the title, BIOS, input script, and result. Do not build a speculative full-library program.
  **Done when:** every matrix title with that requirement is verified or documented as a known limitation.

- [ ] **ENG-01/09 — Minimal release CI**
  **Status:** Partial · **Priority:** P1 · **Effort:** S
  **Remaining:** keep `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` green on Windows; run the docs JSON `--check`; publish the six bundles and checksums. SBOM and reproducible-build work are release-note items, not blockers.
  **Done when:** every release candidate passes the four commands and publishes the bundles.

### 3.4 Deferred and cut (not release blockers)

These items are explicitly **not** part of this plan. They stay in the repository's history and stable-ID index; they do not block Gates A-D. Reopen only under the stated condition.

| ID or area | Decision | Why | Reopen if |
|---|---|---|---|
| CORE-01 ARM60 cycle-class | **Closed** | The 50-title panel proved the startup difference is frame-boundary phase, not a cycle model; no game-visible effect. | A title's frame hash changes with the ARM timing model and no other cause explains it. |
| CORE-10 hardware test ROM suite | **Dropped** | The differential oracle, 2,051 unit tests, and fuzz targets already catch the regressions a ROM suite would. | A hardware-only defect appears that the oracle cannot reproduce. |
| AUD-04 audio golden corpus | **Folded** into TEST-07 | The cumulative audio hash at aligned sample counts is the regression gate. | A waveform defect passes the hash gate. |
| VID-13 video test suite | **Folded** into TEST-07 + the 12-title visual matrix | Frame hashes plus the curated visual matrix cover the same claim. | A color/presenter defect passes both. |
| TEST-01 save-state migration matrix | **Reduced** to current-version round-trip | `selftest` already round-trips every profile; old state versions are not a supported product surface. | A user reports a state that the loader mishandles. |
| TEST-04 GPU/platform CI matrix | **Reduced** to one Windows + one Linux smoke per release | A full GL/GLES/Vulkan/D3D11 matrix costs more than the compatibility claim needs. | A platform-specific presenter regression escapes the smoke. |
| TEST-05 performance regression matrix | **Reduced** to `bench --gate` in CI | The measured frame budget is stable; a trend dashboard is product work. | A release shows a >10% regression on a real title. |
| SYS-05 embedded boot ROM | **Closed** | GPL-2.0-only licensing risk; retail titles still need a user BIOS, so it does not change the compatibility claim. | Legal sign-off and a distributable ROM exist. |
| SYS-16 six-player/multi-tap | **Deferred** | No matrix title requires it; hardware is unavailable. | A matrix title requires six players. |
| PERF-01/04/05/06/07, ENG-02 | **Deferred** | No measured gate failure; performance is already inside the 60 fps budget on the reference machine. | A measured Tier A/B budget miss or a real-title stall. |
| UX-03/05/06/07/20/21/22/24 | **Deferred** | Product work; does not change compatibility. | Gate B is green and a product roadmap is opened. |
| VID-01/02/03/07/08/11/16/17 | **Deferred** | Research/presentation work; 4DO and Phoenix do not require it. | Gate B is green and a visual-quality program is opened. |
| AUD-03, TEST-02, ECO-09 | **Deferred** | Debugger/UI/CD-player work; not a release blocker. | Post-compatibility roadmap. |
| Full 594/1,371-image differential | **Replaced** by the 414-title corpus | Regional copies do not add compatibility signal; they add hours and noise. | A region-specific defect is suspected. |
| Top-100 audit | **Replaced** by Tier A 378 + Tier B ~100 + Tier C 50 | The corpus has 378 games, not 594; Tier B already covers every peer-flagged title. | The matrix shows a blind spot outside Tier B. |

> **Historical note (2026-12-10).** The deferred-ID row above is a snapshot from the
> compatibility phase. Several IDs it lists have since shipped: `UX-06`/`UX-29` (TAS,
> Lua/timeline), `UX-07`/`UX-20` (partial input/per-game work), `UX-21`/`UX-22`
> (diagnostics/CLI tracing), `UX-24` (Lua), and `VID-16`/`VID-17` (VDLP formats and void
> patterns). Check §12 and §17 before treating a listed ID as missing; the active plan is
> the source of truth.

### 3.5 Closed decisions (not backlog)

These are recorded decisions, not completed work. Do not reopen them without new measurement.

| ID | Decision | Evidence | Revisit only if |
|---|---|---|---|
| PERF-08 | **Stop investment** in the managed ARM JIT. Keep `--cpu-backend jit` as an experimental, opt-in backend; the interpreter remains the default and the accuracy oracle. | Three passes. Best result: Lemmings **1.23-1.37 ms/frame** vs **1.00-1.02** for the interpreter (~1.25x slower), despite a synthetic win (0.89-0.99 vs 1.20-1.30). ~24% of instructions still fall back. Hashes/instructions match. `Performance.md` §8.4. | A measured 1.5x end-to-end win on a real title, or a platform where the interpreter cannot hit 60 fps. |
| CORE-05 | **Do not implement** the threaded DSP. The handoff and validation cost exceeds the work it would offload. | DSP share on Lemmings: **0.141 ms/frame (~14%)**. A per-sample worker is slower; a speculative pipeline must validate every ARM write and replay on change. `Performance.md` §8.5. | A title where DSP exceeds ~30% of frame time, or a bit-identical speculative pipeline measures a real win. |
| CORE-01 | **Close** the ARM60 cycle-class mode as a compatibility item. Keep the existing `--arm-timing arm60` option as an experimental switch. | The frame-boundary phase fix removed the apparent one-field offset; the panel shows same-frame phase, not a cycle-model gap. | A title changes status with `--arm-timing arm60` and no other cause explains it. |

---

## 4. Suggested execution order

This is the phased order. The IDs are the canonical entries in §3.

| Phase | Window | IDs | Exit gate |
|---|---|---|---|
| **0 — Corpus** | Done | TEST-08 | 1,371 images → 414 titles; 378-game test set; 4DO/Phoenix comparison committed. |
| **1 — Playability** | Weeks 1-6 | TEST-06, CORE-13, CORE-11/16 | All 378 classified; zero unexplained regressions; top 50 ≥95% Good/Playable. |
| **2 — Accuracy** | Weeks 7-8 | CORE-04; CORE-02/03/06/07 conditional; AUD-01 | 50-title panel clean; every CD/timing residual documented with player-visible impact. |
| **3 — Release** | Weeks 9-10 | ECO-04, ENG-01/09; SYS-01/02/03/15 conditional | Windows + Linux passed; six bundles published; docs current. |

**If you only do three things:** `TEST-06`, `CORE-13`, and `CORE-11/16`. They produce the playability proof, the fixes that proof drives, and the regression signal that keeps both honest.

**Rule:** do not start Phase 3 while any Phase 1 P0 item is open. Do not start §3.4 work at all until Gate B is green.

### 4.1 Effort reality

By the plan's own S/M/L/XL scale, the **blocking path through Gate D is roughly 60-80 developer-days**, down from 240-850 in the previous plan. The savings come from the unique corpus, the folded evidence items, and the explicit cut list — not from lowering the bar.

- A 378-title loadability pass is ~1 hour at the current CLI speed.
- A Tier B 10-minute scripted pass is ~2-3 hours of emulated runtime for ~100 titles, plus visual review.
- Tier C is 50 titles × review; budget 1-2 weeks even with automation.
- The capture, audit, and hardware half does not compress with AI assistance.

A realistic wall-clock target for Gate D is **8-12 weeks** at the project's recent AI-assisted velocity, with Tier C review as the bottleneck. The deferred list is intentionally large; it is the post-compatibility product roadmap, not this plan.

---

## 5. "Best 3DO emulator" gates

These are the release/quality gates for the goal, not a second backlog. They reference canonical IDs only. A gate is green only when the evidence is committed, reproducible, and dated.

| Gate | Required evidence | Required IDs |
|---|---|---|
| **A. Corpus** | Unique-corpus inventory and canonical test set; 4DO and Phoenix matching; summary counts and unmatched list | TEST-08 |
| **B. Compatibility** | All 378 games classified; **zero unexplained regressions**; top 50 **100% reach gameplay**, **≥95% Good/Playable**; every exception documented | TEST-06, CORE-13, CORE-11/16; SYS-01/02/03/15 conditional |
| **C. Accuracy** | 50-title panel: no video or audio divergence; 11 CD-cadence divergences documented; no unexplained PC/CPSR state divergence; audio soak clean | CORE-04, CORE-11/16, AUD-01; CORE-02/03/06/07 conditional |
| **D. Release** | Build/test/format/InspectCode clean; Windows and Linux smoke; six bundles and `SHA256SUMS.txt`; docs current | ECO-04, ENG-01/09 |

**Release rule:** Gates A-D must be green. There is no Gate 5-8. Performance, platforms beyond Windows/Linux, product, and research are **not** release blockers for the compatibility claim; they are post-compatibility roadmap items.

---

## 6. Reference strategy

### 6.1 Primary and secondary references

| Reference | Role | Use it for |
|---|---|---|
| `References/opera-libretro-master` | **Timing/behavior oracle** | CD-ROM, DSP, peripherals, SWI HLE, boot ROM, accuracy fixes |
| `References/4DO-master` | **Compatibility oracle** | Game database, fix flags, known-bad titles, UI behavior |
| `References/fourdo-code-r389-trunk` | Historical 4DO snapshot | Older behavior and regression comparisons |
| `References/FourDO Ported` | Porting notes/code | 4DO-to-C# mapping and conventions |
| `References/freedo-master`, `References/freedo-master (1)` | Original core reference | FreeDO quirks, ARM/CLIO/MADAM/DSP baseline |
| `References/CPP_SimpleGui` | Opera test harness | Differential runs and reference captures |
| `References/Docs`, `References/Docs2`, `References/Docs3` | Hardware/SDK documentation | ARM60, 3DO, CD-ROM, VDLP, and Portfolio details |
| `References/RMG-master`, `References/rpcs3-0.0.43` | **UX benchmarks only** | Library, netplay, controller profiles, packaging, per-game config, debugger |

**Reference hierarchy:** Opera wins on timing where it is measurable; 4DO wins on known game-specific fixes; hardware documentation wins when the two disagree. RMG and rpcs3 are product inspiration, not accuracy references.

### 6.2 Rules

1. **Port behavior, not code.** 5DO is a clean C# implementation; do not copy C/C++ source.
2. **One reference per change.** Record the source in the commit/PR and in `docs/PortingNotes.md` if the behavior diverges.
3. **Tests first.** Add the failing test or differential fixture before the fix.
4. **Preserve determinism.** No wall clock, unordered iteration, or environment-dependent seeds in emulated state.
5. **Keep the core single-threaded by default.** Threaded work must be opt-in and bit-identical; `CORE-05` is closed.
6. **Do not anchor to Opera's bugs.** Opera is a reference, not ground truth. If the hardware documentation is clear, follow the hardware and record why.
7. **Do not ship copyrighted BIOS/game content.** Embedded boot ROM work is closed (`SYS-05`); retail titles still need a user-supplied BIOS.
8. **Document intentional divergence** in `docs/PortingNotes.md` and `docs/Compatibility.md`.

---

## 7. Verification commands

Run these before marking work done.

```powershell
# Build and test
dotnet build 5DO.sln -c Debug
dotnet test 5DO.sln -c Debug --no-build --no-restore
dotnet format 5DO.sln --verify-no-changes --no-restore

# Static analysis
jb inspectcode 5DO.sln --output=inspectcode.sarif --format=Sarif --sEverity=WARNING --no-build

# Unique corpus inventory and 3-way comparison (TEST-08)
python tools/corpus-inventory.py --jobs 8 --out artifacts/corpus/inventory.json
python tools/generate-compat-comparison.py --inventory artifacts/corpus/inventory.json --sweep artifacts/compat-full/summary-merged.csv --sweep artifacts/compat-unique/summary.csv --reference docs/GameCompatibilityList.md

# Compatibility sweep (full images for loadability; unique test set for the matrix)
pwsh -NoProfile -File tools/compat-sweep.ps1 -Roots "J:\Panasonic 3DO","G:\MAME\MAME Software List CHDs\3do" -Frames 3000 -Resume
pwsh -NoProfile -File tools/compat-sweep.ps1 -FileList artifacts/corpus/unique-testset.txt -Frames 3000 -Resume -OutDir artifacts/compat-unique

# Differential smoke and showcase (current oracle)
dotnet run --project tools/FiveDo.DiffHarness -c Release -- --manifest benchmarks/diff/smoke.json
dotnet run --project tools/FiveDo.DiffHarness -c Release -- --manifest benchmarks/diff/showcase.json
dotnet run --project tools/FiveDo.DiffHarness -c Release -- --manifest benchmarks/diff/showcase.json --compare-pc --core artifacts/diff/opera-build/out/OperaCore.dll

# After TEST-07: the 50-title accuracy panel
dotnet run --project tools/FiveDo.DiffHarness -c Release -- --manifest benchmarks/diff/panel50.json --strict --compare-pc --core artifacts/diff/opera-build/out/OperaCore.dll

# Benchmark gate
dotnet run --project benchmarks/FiveDo.Benchmarks -c Release -- --frames 120 --label ci --json --gate

# GPU probes (Windows)
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --gl-probe --gl-probe-backend wgl --gl-probe-capture
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --d3d-probe artifacts/d3d-probe/parity.json --d3d-probe-size 320x240 --d3d-probe-frames 20 --d3d-probe-warmup 5 --d3d-probe-filter accurate --d3d-probe-capture artifacts/d3d-probe/parity.png
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --vk-probe

# Frontend smoke
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --smoke-test

# Frontend fullscreen launch evidence (marker records windowState=FullScreen)
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --smoke-test --fullscreen --smoke-output artifacts/frontend-fullscreen-smoke.txt
```

**Differential rule:** attach the report (manifest hash, BIOS hash, disc hash, frame count, build) to any accuracy claim. A frame-hash match alone is not evidence of accuracy.

**Linux validation:** use the local Hyper-V VM `LinuxMint` (`D:\Hyper-V\VMs\LinuxMint`). Read `AGENTS.local.md` for credentials. Publish `linux-x64` on the host and copy the output into the guest, or install the SDK in the guest. Record evidence in `docs/Compatibility.md` §10.3 and `docs/KnownIssues.md`.

**Release:** run the commands in [`ReleaseChecklist.md`](ReleaseChecklist.md); build bundles with `packaging/package-bundle.ps1`; keep a local copy in `src/FiveDo.Frontend.Avalonia/bin/Release`; remove PDB/XML files; publish `SHA256SUMS.txt`.

---

## 8. Maintenance rules

1. **This file is the single source of truth.** Do not recreate separate plan, backlog, handoff, or roadmap files.
2. **One canonical entry per feature.** Do not add a second checklist for the same work. Reference IDs instead.
3. **Retire duplicates.** `BAK-*` and `MOON-*` are aliases only; see Appendix B. Do not reintroduce them.
4. **Check the box only when "Done when" is satisfied.** Include behavior, tests, docs, and no regressions.
5. **Move completed items to §2.5 and the completed log.** Do not leave them in the missing-feature category.
6. **One feature per pull request.** No mixed accuracy/rendering/UX changes.
7. **No default timing change without panel evidence.** A 40-title, 300-frame sample is a smoke test, not a gate.
8. **Keep evidence current.** Update `TestCorpus.md`, `Compatibility.md`, `PortingNotes.md`, and `KnownIssues.md` when behavior changes.
9. **Keep the plan readable.** Keep §§1-8 lean; the completed log is append-only history and the appendices are reference material. Put long evidence in the linked docs; keep the decision and the number here.
10. **Record closures.** A "won't do" decision needs a measurement and a revisit condition, like §3.5.
11. **Refresh the snapshot monthly** or after every release: version, test count, compatibility counts, performance numbers, and platform validation status.
12. **Keep the cross-document anchors stable.** `#2-current-state`, `#3-missing-features-canonical-backlog`, `#4-suggested-execution-order`, `#7-verification-commands`, and `#9-completed-log` are linked from `NextSession.md`.

---

## 9. Completed log

Append new entries here; do not delete history. Each entry is a completed canonical item or a release milestone.

- **2026-11-21 - REL-07 AppImage updates.** The published
  `5do-1.14.2-linux-x86_64.AppImage` embeds
  `gh-releases-zsync|purelogiccode|5DO|latest|5do-*-linux-x86_64.AppImage.zsync`, and
  its `.zsync` URL points at the versioned AppImage. On the LAN Linux x64 host the image
  ran through FUSE and `--appimage-extract-and-run`, reported 1.14.2, passed the desktop
  smoke (`FRONTEND SMOKE OK 1.14.2`) on hardware OpenGL 4.2, and its detached `.asc`
  verified with the release key. `appimageupdatetool -d` resolved the latest 1.14.2
  `.zsync`, `-j` reported no update, and a local 1.14.2-to-test-1.14.3 pass fetched
  2,570 bytes over an HTTP Range server and matched the target hash. The prior 1.14.1
  assets embedded a version-pinned URL and a `.zsync` that targeted the `.zsync`; those
  users must download 1.14.2 manually. CI keeps detached `.asc` signatures instead of
  embedding an AppImage signature. Evidence:
  [LinuxDistribution.md](LinuxDistribution.md) §5,
  [ImplementationPlan.md](ImplementationPlan.md) §3.3,
  `packaging/linux/build-appimage.sh`.

- **2026-11-20 - REL-11 Windows app-local MSVC runtime.** The Windows bundles now stage
  `vcruntime140.dll` and `msvcp140.dll` (and `vcruntime140_1.dll` on x64) beside
  `OpenAL32.dll`. `package-bundle.ps1` resolves the target-architecture files through
  `vswhere`, falls back to the same-architecture system copies on a matching host, or
  accepts `-VcRuntimeDirectory`, and rejects a missing or wrong-machine DLL;
  `build-bundle.yml` verifies the extracted files. On the clean Windows 11 ARM64 VM with
  the VC++ redistributable uninstalled, the old 1.13.1 bundle reported
  `OpenAL: not found (OpenAL32.dll)` while the new ARM64 bundle reported
  `OpenAL: loaded OpenAL32.dll`; the x64 bundle loaded its app-local runtime under x64
  emulation. `selftest --json` passed 15/15, and a 600-frame Theme Park run produced
  frame hash `0x110E7DC5` and PC `22892`, matching Windows x64. A 60-frame
  `--audio openal` run with `ALSOFT_DRIVERS=null` exited 0 with 44,144 samples, and the
  desktop smoke reported `FRONTEND SMOKE OK 1.14.1`. Evidence:
  [Compatibility.md](Compatibility.md) §10.6, [OpenALSoft.md](OpenALSoft.md) §1,
  [Troubleshooting.md](Troubleshooting.md) §1, `packaging/package-bundle.ps1`,
  `.github/workflows/build-bundle.yml`.

- **2026-11-18 - REL-06 software-center metadata.** Installed `5do_1.12.0_amd64.deb` on
  Linux Mint 22.3 with GNOME Software 46.0. After `appstreamcli refresh --force` the
  Installed list shows *5DO* with the 256 px icon, and the details page renders the icon,
  name, developer, summary, description, both screenshots, and an Open button.
  `appstreamcli validate --no-net` passes with one pedantic `cid-contains-uppercase-letter`
  hint that the existing Flatpak app ID requires. A file with the ISO-9660 `CD001`
  signature still queries as `application/vnd.efi.iso` (the canonical alias of
  `application/x-iso9660-image`), 5DO remains the handler for
  `application/x-3do-disc`/`application/x-cd-image`/`application/x-iso9660-image`, `.bin`
  maps to the 3DO type, `.cue` keeps the system type, and `desktop-file-validate` accepts
  the entry. The `.rpm` installs the same five metadata files. Evidence:
  [LinuxDistribution.md](LinuxDistribution.md) §5.2, [TestCorpus.md](TestCorpus.md)
  1.1cp, `docs/assets/screenshots/gnome-software-5do.png`.

- **2026-11-18 - PLAT-14 macOS native Metal surface.** Replaced the macOS offscreen
  Vulkan plus bitmap-readback shell path with a native `CAMetalLayer` surface. The
  renderer gained `VulkanSurfaceKind.Metal`, `VK_EXT_metal_surface`, portability
  enumeration, and `VK_KHR_portability_subset`; the frontend gained an Objective-C
  interop surface (`NSView` + `CAMetalLayer`, click-through `hitTest:`, flipped-view
  aware point conversion, backing-scale drawable) used by `VulkanVideoSurface` and a new
  macOS `--vk-window-probe` window. On a NoMac Apple M5 Pro (macOS 26.6.2, MoltenVK
  1.4.363) the 1080p probe reports `ok: true`, 60.144 fps, FIFO, and 0 renderer
  bytes/frame; a 320x240 Accurate capture matches the CPU oracle (0 different pixels,
  hash `4167670981`); the shell presents Wolfenstein 3D at 59.9 fps, resizes live
  (1060x466→900x438→1250x524), and goes fullscreen (1440x900 / viewport 960x720). The
  suite passes 2,403/2,403 and the frontend smoke passes. Evidence:
  [Compatibility.md](Compatibility.md) §10.4, [Vulkan.md](Vulkan.md),
  [TestCorpus.md](TestCorpus.md) 1.1co.

- **2026-11-17 - REL-05 signed mirror repositories.** `build-apt-repo.sh` and
  `build-rpm-repo.sh` now publish `5do-archive-keyring.gpg` (plus `.asc` and
  `.fingerprint`) at the repository root, because the generated `5do.list`/`5do.repo`
  already point there; `--no-keyring` opts out and `LINUX_GPG_HOME` selects a non-default
  keyring. With the 1.12.0 packages and a throwaway ed25519 key, APT (Debian 13,
  apt 3.0.3; Ubuntu 22.04.1, apt 2.4.8; Linux Mint 22.3, apt 2.8.3) and dnf5 (Fedora 45,
  dnf5 5.4.6.0) verified the metadata with only the published keyring, installed `5do`,
  ran `5do-cli selftest --json` (`"ok": true`), and removed it cleanly; a tampered
  `Packages` index failed with a hash mismatch and a tampered `repomd.xml` failed with
  `repomd.xml GPG signature verification error`. `linux-packages.yml` gained a
  "Verify the mirror repository scripts" step that rebuilds both trees with a throwaway
  key in CI. Evidence: [LinuxDistribution.md](LinuxDistribution.md) §5.1,
  [TestCorpus.md](TestCorpus.md) 1.1cn.

- **2026-11-16 - VID-19 true 2× CEL high-resolution prototype.** Added the opt-in
  `--true-2x` machine option (Settings > Emulation, per-game `TrueHighResolution`, and
  save-state field) without changing the default path. The four-plane VRAM layout now
  carries independent 480-line fields: even output lines use planes 0/1, odd output lines
  use planes 2/3, arbitrary CEL geometry evaluates at 640x480, and packed/scaled 2D CELs
  expand to 2x2 blocks. Jurassic Park Interactive's Raptor Maze renders the full corridor
  and raptor at 63,000/65,000 (38.41% of pixels differ from a 2x nearest upscale), while
  Family Feud matches a clean 2x scale (0.00%). Native hashes are unchanged
  (`0xD5D6A993` at 63,000), the suite passes (2,367 tests), and true 2× costs about 30%
  more emulation time (177 fps versus 232 fps, two-run average). Bitmap/SPORT content
  remains line-doubled. Road Rash shows stale/rainbow rows at the bottom of the presented
  frame during scene transitions, so the host gates the mode to Jurassic Park and Family
  Feud and falls back to native 320x240 elsewhere. Evidence:
  `benchmarks/diff/vid19-true2x.json`, `artifacts/vid19`,
  [TestCorpus.md](TestCorpus.md) 1.1cl, [HighResolutionCelResearch.md](HighResolutionCelResearch.md).

- **2026-11-16 - ACC-04 Jurassic Park Interactive CEL timing.** Closed the investigation
  with a working in-park script. The old terminal script stopped on the Security
  Tracking map because it never moved the Operations pointer hand onto a guest; the new
  `benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt` selects Robert Muldoon,
  cycles to the Rest Room, and starts the Raptor Maze at 63,000 frames. The corridor,
  key, raptor, and SECURITY BREACH outcome render through 65,500 and return to the map at
  66,000. The OperaCore run in `benchmarks/diff/acc04-jurassic-cel.json` matches every
  frame hash through 63,000; the first observed visual divergence is the 65,000
  checkpoint, where the default FreeDO CEL model is ahead of the static reference
  corridor. `--cel-timing opera`
  produces the reference hash `0xD5D6A993` exactly, so the residual is the default CEL
  busy model, not input or rendering. Evidence: `artifacts/acc04`,
  [TestCorpus.md](TestCorpus.md) 1.1ck.

- **2026-11-10 - PLAT-03/PLAT-04 native runtime, ACC-03 subcode, SYS-22 conversion,
  UX-25 focus, VID-16/VID-17.** Added `.github/workflows/platform-runtime.yml`, which
  publishes the framework-dependent CLI/frontend on macOS x64 (`macos-15-intel`),
  macOS arm64 (`macos-latest`), Linux arm64 (`ubuntu-24.04-arm`), and Windows arm64
  (`windows-11-arm`); every target reports `5DO 1.6.0`, `selftest ok: true`, and
  `FRONTEND SMOKE OK 1.6.0` (run 42770783778). Raised the CD wire limit to Opera's
  2449 bytes, accepted 2352-byte digital-audio blocks with the 96-byte subcode flag,
  packed the Q subchannel (control/track/index/MSF/CRC) into READ_DATA, and kept the
  10-byte READ SUB-Q response; the FZ-10 BIOS CD player now lists the A&M Music
  Sampler's first track but its transport remains inert, so SYS-01 moved to §4.
  Added `disc convert` for ISO/BIN/CUE/flat CHD with game-ID verification (Lemmings
  USA: `0be38b22987b40b5d48f70a167656049`, 600-frame `675291253` on every output).
  Added opt-in focus-loss pausing with full input release, selectable void patterns
  (solid/checker/grid/scanline), and 0RGB1555/RGB565/XRGB8888 frame conversion helpers.
  Evidence: [TestCorpus.md](TestCorpus.md) 1.1br/1.1bs, [Compatibility.md](Compatibility.md)
  §10.3, [Audio.md](Audio.md) §9, [CliReference.md](CliReference.md) §6.

- **2026-11-10 - PLAT-05/PLAT-07/PLAT-09 and UX-16 scaffolding.** macOS gamepad:
  added `MacOsGamepadSource` on IOKit HID Manager plus the pure
  `MacOsHidGamepadMapper`; `MacOsGamepadMapperTests` covers face buttons, sticks,
  triggers, signed Z/Rz fallback, hats, button-only d-pads, and the eight-player
  profile (**21/21**). Physical detection still needs a macOS host. NativeAOT frontend
  audio: added the headless `--audio-soak` mode (real `FiveDoMachine`/`CoreRunner`/
  `OpenAlAudioOutput` path); the win-x64 AOT binary ran Lemmings (USA) for 600 s on
  the null device (35,968 frames, 26,462,916 samples) and the NVIDIA playback endpoint
  (35,966 frames, 26,461,445 samples), both **0 dropped samples / 0 underruns / 0
  OpenAL errors** with the DSP running. Later HDMI-endpoint repeats produced 1-2
  transient underruns and then lost the endpoint; sample drops stayed 0, and the
  documented 0/0 result is the uninterrupted run. PAL: all eight Europe-only/PAL-sensitive
  matrix titles captured with `panafz10e-anvil.bin` and `--region pal1` at 50 Hz
  (Battle Chess, Defcon 5, PAL Sampler, Powers Kingdom, Remute 3D, Striker, True Golf
  Classics, Zhadnost); a PAL2 probe rendered 384x288. Packaging: unsigned Inno Setup
  Windows installer with `.iso`/`.cue`/`.chd`/`.bin`/`.m3u` associations, Linux
  `.deb`/`.rpm` with desktop/MIME, and macOS `.app`/`.dmg`/`.pkg` scaffolding with
  conditional signing/notarization; Windows install/launch/association/uninstall and
  Linux package metadata/MIME validated. Evidence: `Audio.md` §9,
  `PalValidation.md`, `Installers.md`, `docs/data/pal-validation.csv`.
  **2,098/2,098 tests pass**, format is clean, and InspectCode reports 0 results;
  see `TestCorpus.md` 1.1bq.

- **2026-11-08 - TEST-06 Tier B batch 4 (last 32 peer-flagged titles).** Generated `benchmarks/diff/tierb-panel-4.json` and ran the 36,000-frame `--bios-auto` pass. All 32 completed with exit code 0 and `dspRunning: true`; **27 promoted to `Good`** and **5 kept `Playable`** (N.O.B., Off-world Interceptor, Olympic Soccer, PGA Tour 96, Return Fire - Maps O' Death). Title-specific `tierb-panzer-start` and `tierb-quarterback-start` scripts confirmed Panzer General's scenario map and Quarterback Attack's kickoff/football gameplay; a 5-frame Real Pinball recheck showed the full table at frame 30,000 and confirmed the dark frame is the attract/transition view. The comparison now has **107 reviewed titles** (81 `Good`, 26 `Playable`), **307 automated loadability only**, **22 `Behind` vs 4DO / 25 vs Phoenix**, and **5 titles where 5DO is ahead of 4DO**. The higher `Behind` count is the explicit grade gap, not a loadability regression. See `TestCorpus.md` §1.1bl.

- **2026-11-08 - TEST-06 Tier B batch 3 (32 peer-flagged titles).** Generated `benchmarks/diff/tierb-panel-3.json` and ran the 36,000-frame `--bios-auto` pass. All 32 completed; **24 promoted to `Good`** and **8 kept `Playable`** (ESPN Golf, Family Feud, Hell, Insect War, John Madden Football, Jurassic Park Interactive, Kingdom, Life Stage). An 18,000-frame audio-hash pass produced non-zero hashes and `dspRunning` on all 32. The comparison now has **75 reviewed titles** (54 `Good`, 21 `Playable`), **339 automated loadability only**, and **17/20 explicit `Behind` rows**. See `TestCorpus.md` §1.1bk.

- **2026-11-08 - TEST-06 Tier B batch 2 (32 peer-flagged titles).** Generated the next batch with `tools/build-tierb-manifest.py` (both 4DO and Phoenix claim `Playable`/`Good`, 5DO had only loadability). All 32 completed a 36,000-frame `--bios-auto` pass; **25 were promoted to `Good`** and **7 kept `Playable`** with recorded reasons (20th Century Almanac, BladeForce, Carrier, Club 3DO, DeathKeep, Dennis Miller, Digital Dreamware). An 18,000-frame audio-hash pass produced non-zero hashes and `dspRunning` on all 32; 13,243,230 samples each (Defcon 5: 15,876,000). Added the Tier B grade ledger `docs/data/playability-grades.csv` and the contact-sheet tool. The comparison now has **43 reviewed titles** (30 `Good`, 13 `Playable`) and **10/12 explicit `Behind` rows**. See `TestCorpus.md` §1.1bj.

- **2026-11-08 - TEST-06 Tier B batch 1 (10 comparison diffs).** Ran the ten titles where 5DO differed from 4DO or Phoenix through a 5DO-only 36,000-frame scripted pass (`tools/playability-sweep.py`, `benchmarks/diff/tierb-behind.json`, `benchmarks/diff/scripts/tierb-10min.txt`) with captures at 600/3,600/18,000/36,000. Five titles reached and sustained gameplay and were promoted to `Good`: Battle Chess, Crash 'n Burn, Myst, Olympic Summer Games, and Orbatak. The five promoted titles were re-run on stock BIOS behavior with **13,243,230 samples** and non-zero audio hashes; Crash 'n Burn's 18,000-frame WAV is non-silent (peak 7,631, RMS 1,190, 0 clipped). Crime Patrol, Mad Dog II, Guardian War, Shootout at Old Tucson, and Slayer remain `Playable` pending title-specific scripts. The comparison moved from **8 `Behind` vs 4DO / 10 vs Phoenix** to **4 vs 4DO / 5 vs Phoenix**, with 0 loadability regressions. See `TestCorpus.md` §1.1bi.

- **2026-11-08 - TEST-08 unique-corpus inventory and 5DO/4DO/Phoenix comparison.** Added `tools/corpus-inventory.py`, which fingerprints every local image with the 5DO `gameId` (MD5 of the first two 2048-byte sectors) and reads the database metadata, and `tools/generate-compat-comparison.py`, which collapses identical images, groups regional revisions, chooses a canonical disc, parses both saved compatibility lists, and writes the comparison. On the current `J:`/`G:` collection the inventory finds **1,371 images**, **653 distinct game IDs**, and **414 unique titles**, including a **378-title game test set**; **232 titles match 4DO** and **246 match Phoenix** (194 both). A 44-disc gap-fill pass with `-AllowUnsigned` classified the remaining titles: **40 rendered**, **4 no video** (all secondary media/homebrew), so **0 titles are untested**. The matrix finds **0 loadability regressions**, **2 titles where 5DO is ahead of 4DO** (Orbatak and Shootout at Old Tucson), **8 `Behind` rows vs 4DO**, and **10 vs Phoenix** (all manual `Playable` vs peer `Good`, not failures). `docs/CompatibilityComparison.md`, `docs/data/unique-corpus.csv`, and `docs/data/compatibility-comparison.json` are committed. `tools/compat-sweep.ps1` gained `-FileList` and `-AllowUnsigned` for the unique test set and homebrew images. **2,051 tests pass**; build and format are clean.

- **2026-11-08 - CORE-04/CORE-07 guest wake-source parity and 20th Century read schedule.** The 5DO `--clio-timer-trace` now emits the reference debug core's FIQ/XBUS events: `event=fiqgen` (CD bit-4 edge only), `event=fiqwrite` for `0x40`-`0x6c`, `event=xbussel`/`event=xbuspoll`, and `event=xbusfiq` with the reference source codes (1 tick, 2 poll tick, 3 built-in command, 4 device command/poll, 5 built-in poll); two new `ClioTests` and an `XbusTests` tick-source test cover the names and the edge rule. The probe (`artifacts/diff/probe-20th-wake`, 20th Century, 290 frames) shows both engines read the active-FIQ register **exactly 99 times** during the 57.8M-59.0M wait with identical masks (38x `00000001`, 33x `80000001`, 23x `80000801`, 5x `80000003`). The guest is in the Portfolio OS idle loop at `0x205f4..0x20600`; 5DO leaves it on the VBlank FIQ at **59,021,271** and issues `READ_DATA` at **59,063,402**, while Opera stays idle until its `READ_ID` at **70,080,576**. On 900-frame captures (`artifacts/diff/probe-20th-wake-900`) the periodic `READ_ID` cadence then matches (Opera 70.08M/82.59M/95.11M/107.62M/120.13M/132.64M; 5DO 70.29M/82.80M/95.31M/107.83M/120.34M/132.85M, **+0.21M phase**) and the divergence is 5DO's `READ_DATA` bursts between polls (59.06M/59.12M/61.56M/64.07M/66.57M/69.07M). The `READ_ID` payload is identical (`83 00 10 00 01 00 00 00 00 00 00 e3`). FIQ delivery, masks, timer scheduling, SPORT, the command table, status bytes, and the ID payload are therefore not the residual; the guest file-system read-request schedule is. The next measurement is the FS read request and the CD task wake queue. **2,051 tests pass**; build and format are clean.

- **2026-11-08 - CORE-04 CD register trace and status/metadata parity.** Added reference-side recording of every CD command byte, poll write/read, status read, and data read with cycle and PC (`sg_debug_cd_register_*`), harness `--cd-register-trace` output (`fivedo.cdreg.txt`/`opera.cdreg.txt`), and 5DO `datr` tracing for non-empty data reads. On 20th Century Video Almanac (290 frames, unbounded speed) the command packets, status bytes, and 2048-byte sector data are **identical through command 105**, the last command before the 5DO `READ_DATA`/Opera `READ_ID` sequence divergence. The trace exposed four reference divergences now fixed: the XBUS 2x status bit (`MEI_CDROM_DOUBLE_SPEED` is `0x80`, and `cdrom_mode_reset` starts at double speed; the guest mode byte is stored separately and re-applied on inject); `EffectiveSpeed` follows `cdrom_effective_speed` (unbounded stays unbounded, configured >1x drops to 1x while the guest selects single speed); the readable-disc limit is the 3DO volume header's `volume_block_count` (sector 0 offset `0x50`), not the physical image size (20th Century: 327,168 declared vs 327,320 physical); and the TOC control includes the Q-position bit plus the 8-byte READ_SESSION_INFO payload. The CD-ROM save-state section is version 5 for the guest speed mode and readable limit. The remaining 20th Century wait is guest sleep time (6 frames vs 60) with matching CD values, so the residual is not the CD register contract; the next measurement is the wake source (FIQ/timer/SPORT). The 11-title `cd-cadence` panel keeps the same first mismatch indices. The confirmation panel (`test110-panel50-metadata`, 50 titles, 300 frames) captures **50/50 with 0 errors**, **0 frame-hash divergences**, **150/150 aligned audio fields**, **39 phase-only** titles, and the same **11 CD-only first behavioral divergences** at f=300. **2,048 tests pass**; build and format are clean. The local InspectCode host crashed before emitting a result in this session; the prior complete run was clean. Evidence: `artifacts/diff/test104-20th-cdreg3` through `test110-panel50-metadata`; `DifferentialHarness.md` §8; `PortingNotes.md` 12.19; `TestCorpus.md` 1.1bf.

- **2026-11-08 - TEST-07 audio gating, scripted input, and the nightly baseline.** The differential harness now gates the cumulative audio hash at aligned sample counts, reports a count difference as `cumulative hash not comparable ... (reference 16.16 field-rate quantization, 1.214 ppm)`, and adds audio aligned/lag/diverged summary rows plus an HTML card. The alignment probe (`audio-probe.json`, Lemmings, 3,000 frames) measured 5DO's exact `60000/1001` rate against OperaCore's `3,928,227/65,536` (59.939987 Hz, 1.214 ppm lower): the sample counts match through 1,000 frames, then the reference is **+1 at 2,000** and **+2 at 3,000** (2.68 predicted). The 50-title panel (`test93-panel50-audio/report.json`) captures **50/50 with 0 errors**, **50/50 frame hashes**, and **150/150 audio hashes** at 60/120/300; the 11 CD-only first behavioral divergences at f=300 remain. Scripted input is wired through both engines: `test94-samples5-input` matches **5/5 frame hashes at 60/300/600**, the generic menu script changes guest output at 600/900, the no-input control matches the same checkpoints, and Road Rash's f=600 divergence reproduces without input (`test95-roadrash-noinput`). The nightly workflow now captures fresh (`--force`), uploads `report.html`, and fails only on a 5DO field change against the checked-in `benchmarks/diff/baseline/showcase-report.json`; `baseline --write` generates the trimmed baseline. **2,040 tests pass**; build, format, and InspectCode are clean. **Moves TEST-07 to completed.**
- **2026-11-08 — UX-27 Tooltip coverage, host logging hardening, XML-doc enforcement, and UI test expansion.** Every window in `FiveDo.Frontend.Avalonia` now exposes `ToolTip.Tip` on all interactive controls and on the information labels that previously had none: `DiscInfoWindow` (all 24 fields plus Close), `DiscBrowserWindow` field labels/values, `GameMetadataWindow` (developer, publisher, genre), `MovieEditorWindow` (11 pad buttons), `CheatsWindow` syntax help, `DiscPlaylistWindow` status, `ScreenshotCompareWindow` captions and panes, `MainWindow` library/icon/log headers, and the BIOS/NVRAM tab strip. A new `FrontendToolTipTests` parses every `Views/*.axaml` as XML and fails if an interactive element (`Button`, `TextBox`, `ComboBox`, `Slider`, `CheckBox`, `ListBox`, `TabControl`, `MenuItem`, …) has no `ToolTip.Tip` on itself or an ancestor, so the requirement is enforced by CI. Logging: added the missing `Debug` events to fallback/cleanup catch blocks (`Direct3D`/`Vulkan` surface initialization, cover resolution/download, DAT reads, void-color and refresh-rate fallbacks, random-seed parsing), guarded `App.Initialize` and the donation/update dialog `ShowAsync` entry points with `try`/`catch` + log, and kept every `Warning`+ event in the bug-report sink with the required environment/error/exception blocks. Naming/visibility: `CoverCache.LoadAsyncCore`→`LoadCoreAsync` and `OnCompareClick`→`OnCompareClickAsync` (the only production async methods without the `Async` suffix; `Main` is the framework exception), `Program` properties and `AsyncEvent.Run` are now `internal` to match their internal containing types. Documentation: `GenerateDocumentationFile` is enabled for `FiveDo.Cli` and `FiveDo.Frontend.Avalonia`, closing the last five CS1591 gaps. Dead code: InspectCode can be run at `WARNING` with **0 results**; a reference scan of the two host projects found no unreferenced members. Added 94 tests (LoggingInfrastructure, LibraryPresentation, UpdateInfo, FrontendToolTip); the suite is **2,033 tests**, with build, `dotnet format`, and InspectCode clean.

- **2026-11-08 — CORE-02/CORE-04/CORE-07 CLIO timer/read trace, CD poll enables, and level-held XBUS FIQ.** Added reference-side CLIO timer/read/XBUS/FIQ event instrumentation (`opera_clio_debug_*`, `sg_debug_timer_*`) and harness `--timer-trace`; 5DO gained `--clio-read-trace` and cycle stamps on `--clio-trace`. Measured timer 14 underflow periods on Lemmings under the accuracy profile: **12,384 cycles in Opera, 12,396 in 5DO**, a constant ~285-cycle phase offset, proving the old "~10,400" figure was the FreeDO mode and the residual is not the timer period. The READ_ID-to-READ_ERROR wait remains +22,834 cycles but is **+8,694 retired instructions** in a data-dependent guest copy/decrypt loop; the first 0x118 read is 29,491,640/29,469,632 and the last pre-READ_ERROR reads are identical. The trace exposed two reference-parity bugs: Opera resets the CD poll to `CDROM_POLL_INTEN_MASK` (`0x07`) plus the boot media latch (`0x87`), while 5DO reset to `0x80` and lost all enables on the guest's read-modify-write; and Opera asks every XBUS device for `XBP_FIQ` each batch (level-held) while 5DO only raised FIQ 4 on sector/status publication. `CdromDevice.ResetPoll`, `Xbus.FiqPending`, and the `FiveDoMachine` level check now match the reference. The A/B then isolated the old READ_ID media-access heuristic: poll fix only and level FIQ only both kept Space Ace's 3,000-frame hash at `0x46916C61`, while both together diverged; retiring the heuristic restored the hash and left Road Rash's `0xD5895AD5` unchanged. The final 50-title panel (`test91-panel50-heuristic-retired`) keeps **50/50 frame hashes, 0 errors**, improves **Daedalus Encounter to a full match**, and leaves **38 phase-only** plus the same **11 CD-only behavioral divergences**; the 5-title sample keeps **5/5 frame hashes**. The 3,000-frame sample (`test92-samples5-long-final`) keeps **4/5 video matches** (Alone `0x175B8FE4`, Lemmings `0xEBDB01CA`, Space Ace `0x46916C61`, Wolfenstein `0x175B8FE4`); Road Rash remains the only video divergence (`0xD5895AD5` vs `0x0528251F`). Lemmings is still 109/105 commands at f=300. **1,926 tests pass**; `dotnet format` and InspectCode are clean. Evidence: `artifacts/diff/test69-timer-traces` through `test92-samples5-long-final`; `TestCorpus.md` 1.1az; `PortingNotes.md` 12.38.

- **2026-11-07 — TEST-07/CORE-07 frame-boundary parity and checkpoint capture order.** Two independent defects produced the universal frame-60 phase. `OperaCoreHost` finalized each checkpoint at the next video callback, so ARM PC/CPSR/instructions and CD state belonged to the following field while the audio hash was already correct; the harness now captures ARM/CD state in the checkpoint's own video callback and fills the audio hash when that field's audio callback completes. `FiveDoMachine.RunFrame` also ended on the rounded 208,541-cycle budget while Opera ends on the 263-line scanline boundary (`opera_3do_process_frame`), and the discarded last-batch overshoot accumulated about 3.3 instructions per field; `RunFrame` now ends on `Quartz.VdlFieldIndex`, matching the reference's `line < opera_region_scanlines()` loop. On the five-title sample (`test63-line-boundary/report.json`) the same-frame retired-instruction delta at f=60 fell from ~89,000 (misaligned) / ~219 (after the capture fix) to **8-17**, and at f=120 to **24-84**; PCs match within one instruction. The 50-title confirmation panel (`test64-panel50-line-boundary/report.json`) captures **50/50 with 0 errors** and **50/50 frame hashes**, with a same-frame delta of **11-20** at f=60 and **23-2,223** at f=120. The CD count matches on **50/50 titles at f=60 and f=120** (down from 36 first divergences at f=120), and the first behavioral divergence moved to **11 titles at f=300** (8 count differences, 3 one-command sequence differences); the other 39 titles are phase-only. The 3,000-frame showcase keeps **4/5 video matches** (Road Rash is the only frame-hash divergence) with CD counts Lemmings 365/352, Gex 548/547, Road Rash 851/836, Wolfenstein 862/861, and Alone 932/932 (Alone's sequence hash differs but the video matches). This supersedes the earlier "5DO frame 60 aligns with Opera frame 59" interpretation. **1,923 tests pass**; build, format, and the focused machine/Quartz suites are clean.

- **2026-11-07 — TEST-07/CORE-04 CD register trace and cadence root-cause split.** Added `--cd-register-trace` (`cdreg f=<frame> cycle=<cycle> pc=<pc> op value`) covering command writes, poll writes/reads, status reads, data writes, and empty data reads. On Space Ace the READ_DATA status is drained by cycle 58,934,229, then there is **no CD register access for 237,794 cycles** before command 164 at 59,174,910. On Lemmings all 12 READ_ID status bytes are drained by 29,431,952, then there is **no CD access until 31,599,968** (2.17M cycles). Both large cadence steps are therefore guest waits on a non-CD source (timer/VBlank), not CD readiness. This confirms the transcript-classifier result (39 identical / 8 prefix / 3 READ_ID-shift streams) and moves the residual lead from CORE-04 to CORE-07. **1,922 tests pass**; build, format, and the focused CD/DiffComparer suites are clean.

- **2026-11-07 — TEST-07/CORE-04 CD transcript classification and cadence-step evidence.** Added `CdCadenceAnalyzer` to the differential harness. Every report now carries `cdCadence` (Equal / PrefixAhead / SequenceDiverged, first mismatch, last matched cycle/instruction delta) and the largest cadence step (cycle jump, opcodes, command-issue PCs, retired-instruction jump); the Markdown/HTML reports add a `CD cadence` column and detail line. On the existing 50-title panel the command streams are **39 identical, 8 prefix-only, and 3 sequence-shifted**; the three shifts are a one-command READ_ID poll placement (Chiki Chiki 111/112, Dragon's Lair 111/108, Virtual Horror 110/107). **24/50 titles have a significant step above 1,000 cycles and all 24 issue the step command from the same PC on both engines** (17 at 60-100k, six at 20-60k, one >=100k). The fresh five-title `test60-cadence-samples5/report.json` confirms Alone 361/361 (`+379`), Road Rash 395/395 (`+468`), Wolfenstein 341/341 (`-345`), Lemmings 109/105 with one `+22,834` step at command 51 (PC `0x00022140`, `+8,242` instructions), and Space Ace 168/168 with one `+80,567` step at command 164 (PC `0x0002aa18`, `+32,330` instructions). The residual `cdCommandCount` difference is guest wait-loop cadence, not a divergent CD command table; the next measurement is a CD register-access trace around the step. `benchmarks/diff/samples5.json` now points at the local `J:/Panasonic 3DO` corpus used by the panel. **1,921 tests pass**; build, format, and the focused DiffComparer suite are clean.

- **2026-11-07 — TEST-07 per-command PC/instruction stamps and READ_DATA first-sector parity.** The debug oracle now exports `sg_debug_cd_pc_at` and `sg_debug_cd_instructions_at`; 5DO records the same PC/retired-instruction stamps with every issued opcode. `--cd-commands` writes `opcode cycle pc instructions`, and captures carry `cdCommandPcs`/`cdCommandInstructions`. The new evidence showed the 20th Century boot handoff (last READ_DATA to READ_ID) cost **+207,707 cycles / +86,511 instructions**; matching the oracle's first-sector POLST publication reduced it to **-818 / -376**, and the f=300 command-104 cycle delta fell from **+324,027** to **+111,990**. READ_DATA deadlines now accumulate like `cdrom_data_schedule_next` instead of re-basing to `now + sector_cycles`. The confirmation panel (`test55-panel50-first-sector`) is **50/50 hashes, 0 errors**, with **48/50 first PC divergences at frame 59 and 2/50 at frame 119**, and the same **36/13/1** CD count distribution as test43. The 5-title sample keeps 5/5 frame hashes at 60/120/300 at unbounded and stock 2x speed; the 3,000-frame sample keeps the established 4/5 video result (Road Rash still diverges) and the same CD counts. **1,919 tests pass**; build, format, and InspectCode are clean.
- **2026-11-07 — Frontend `-fullscreen` launch alias.** The desktop shell now accepts `-fullscreen` in addition to `-f` and `--fullscreen`, with a unit test and an end-to-end smoke check. `--smoke-test --fullscreen` enters fullscreen before the smoke marker is written; the marker records `windowState=FullScreen` (normal smoke records `windowState=Normal`). `docs/UserGuide.md` documents all three spellings. **1,919 tests pass.**
- **2026-11-07 — CORE-04 READ_DATA validation and negative oracle evidence.** `CdromDevice.ReadDataCommand` now rejects an invalid MSF with MEI address error, rejects a transfer that starts at or runs past the last disc sector with MEI end address, and aborts any previous transfer so a stale sector cannot leak into the FIFO. Three CD tests cover the two error paths and the abort. The 5-title and 20th Century CD counts are unchanged. A separate oracle build with the current Opera transfer-completion read-status rule also produced identical counts, ruling out both the local oracle's first-sector status publication and past-end reads as the cause of the residual FMV cadence difference. **1,916 tests pass.** **Superseded:** the first-sector entry above shows the publication rule did change the handoff cycle/instruction timing; the earlier count-only test was too narrow.
- **2026-11-07 — 50-title panel video-clean (CORE-13/VID-13 lead).** The VDL background word now keeps all 24 bits and the CPU/OpenGL/Direct3D background paths output them directly; the previous 5-bit narrowing rendered `0x010101` as pure black. A zero VDL display-list word is now a stop that retains the previous control word and bitmap, matching `opera_vdlp.c`, instead of blanking the last visible scanline. The VDL frame save-state section is version 4 and converts version 1-3 packed backgrounds on load. Result: the 50-title panel matches **50/50 frame hashes** at frames 60/120/300 (up from 32/50), and the 5-title panel matches **5/5** (Space Ace and Wolfenstein 3D were previously divergent). Road Rash still diverges at 1,000/3,000. **1,916 tests pass**; build, format, and InspectCode are clean. Evidence: `artifacts/diff/test43-panel50-bg/report.json`, `artifacts/diff/test39-vdlstop-samples5/report.json`, `artifacts/diff/test44-long-bg/report.json`.
- **2026-11-07 — TEST-07 instruction-phase triage and harness robustness.** The harness now searches the checkpoint frame window for the neighboring reference frame whose retired-instruction count aligns with 5DO, records `pcPhaseFrame`/`pcPhaseInstructionDelta` per title, and labels every PC/CPSR divergence as an instruction phase in the report. The 50-title panel proves all 50 first PC divergences align to Opera frame 59 with a residual of only -55..-256 instructions (same-frame delta ~89,000), fixing the earlier "fixed startup offset" interpretation. ISO staging is now atomic (`.tmp` + move, no partial file on failure), retries once on a transient CHD read error, and a per-title capture exception is reported as an `Error` instead of aborting the panel. **1,916 tests pass**.

- **2026-11-08 - v1.5.0.** GPU HQx 2x/3x/4x rule-table passes in OpenGL/GLES, Direct3D 11, and Vulkan; 24-bit VDL background and zero-entry stop; reference field-boundary `RunFrame`; CD poll/FIQ/READ_DATA parity and first-sector status; instruction-phase and CD-cadence harness reporting; atomic ISO staging with a transient-CHD retry; `-fullscreen` desktop alias. The 50-title panel matches **50/50 frame hashes** at 60/120/300 with **0 errors**; the command-50 boot handoff fell from +207,707 cycles / +86,511 instructions to -818 / -376. VDLP state is version 4 and Machine state version 3 for the 24-bit background. **1,939 tests pass**; build, format, and InspectCode are clean. See `WhatsNew.md` and `ReleaseNotes-1.5.0.md`.

- **2026-11-07 - v1.4.0.** Six framework-dependent single-file bundles plus `SHA256SUMS.txt`; online cover art (UX-26), VID-12 latency controls, SYS-06 unsigned-disc support, the exact 60000/1001 NTSC field clock and rational VDL accumulator, VDLP blanking/background fixes, live OpenAL device-switching and test-tone fixes, and differential-harness CD-sequence/cycle evidence. The machine frame section now preserves dimensions and pixel aspect across load, run-ahead invalidates its snapshot after external machine actions, and the cover CLI/UI fail clearly when the catalog is unavailable. **1,905 tests pass**; build, format, and InspectCode are clean. Release run <https://github.com/purelogiccode/5DO/actions/runs/42399055155>; CI run <https://github.com/purelogiccode/5DO/actions/runs/42398646569>. See `WhatsNew.md` and `ReleaseNotes-1.4.0.md`.

- **2026-11-07 - UX-26 online cover catalog.** Added `FiveDo.Host/Covers` (catalog model and validation, content-addressed cache, conditional HTTP downloader, local/online resolver, annotation stripping, Jaro-Winkler, token/no-space/subtitle aliases, sequel-number guard, region/year/retail tie-breaks), the `covers` CLI, Settings > Covers, and `Configuration > Cover Art`. The packager deduplicates the 1,356-file source collection to **473 unique images**, encodes 600 px WebP q85 (**25.4 MB**, **26.7 MB** ZIP), maps **645/653** 4DO game IDs (9 manual overrides, 5 weak, 8 homebrew/emulator entries without covers), and reloads the generated catalog to verify every image hash and unique game-ID assignment. The catalog is hosted at `https://assets.purelogiccode.com/5do/v1`; see `CoverArt.md`. 14 host cover tests pass.

- **2026-11-06 — InspectCode cleanup.** Removed the last seven `jb inspectcode --sEverity=WARNING` warnings without changing behavior. `StateWriter` lost two redundant `(ushort)0` casts. `JitInstruction` no longer stores the unused `Terminator` property (the classifier's `terminator` local still stops the block) and declares `LayoutKind.Auto`. The unused `EmitStoreUserConstant` helper was deleted. `EmitDataProcessing` and `EmitBranch` no longer take an unused `state` local. `EnterFiqFromJit` is invoked only from generated JIT IL, so it is now looked up with `nameof` and carries a scoped `SuppressMessage("ReSharper", "UnusedMember.Local")` with a justification rather than being deleted. InspectCode reports **0 results**; 1,885 tests pass and format is clean.

- **2026-11-06 — Exact NTSC field clock and rational VDL (TEST-07/CORE-13 lead).** NTSC was modeled at 60.00 Hz (208,333 cycles/field) instead of the hardware and reference 60000/1001 (208,541.67). The 1 ms per 60 fields difference produced a 44-sample audio drift at frame 60 (44,101 vs 44,144) and 2,514 samples at 3,000 frames. The VDL accumulator also added the per-batch rounded 8.24 ARM fraction, running the scanline clock ~0.09% fast and slipping the VDLP phase. `VideoRegionProfile` now exposes exact numerator/denominator and `GetFrameCycles`; `Quartz` uses an exact rational VDL accumulator (`cycles * fieldLines * fieldRateNumerator` against `armClock * fieldRateDenominator`) and the Quartz state section is version 4 (v1-3 states convert their 8.24 fraction on load). On the 50-title panel every sample delta is now **≤9** at frame 300, and **32/50 titles match every frame hash** at 60/120/300. At 3,000 frames Space Ace, Wolfenstein, Alone, and Lemmings match Opera's hash exactly; Road Rash still diverges. 1,885 tests pass.
- **2026-11-06 — TEST-07 command-cycle and instruction-parity instrumentation.** `CdromCommandTranscript` records the ARM cycle of every issued opcode; the debug reference core adds `sg_debug_cd_cycle_at` (exact command boundary via `cmd_idx`, fixing the old byte-modulo-seven transcript for one-byte ABORT packets) and `sg_debug_arm_instructions`. The harness now reports the first **behavioral** divergence separately from PC/CPSR frame-boundary phase, prints the first CD command cycle delta, and records retired-instruction counts. 50-title result: 50/50 captured, 0 errors; CD count matches 49/50 at frame 60; The absolute instruction count carries a fixed ~89,000-instruction startup offset, but per-frame retirement matches within 0.1% on 4/5 titles; PC/CPSR is a phase sample, not a cycle-model gap. See `DifferentialHarness.md` §8 and `TestCorpus.md` 1.1ax.

- **2026-11-06 - TEST-07 oracle increment.** Added `sg_debug_set_seed`, `sg_debug_arm_cpsr`, `sg_debug_cd_command_count`, `sg_debug_cd_command_hash`, and `sg_debug_cd_command_at` to the debug reference core; added fixed-seed plumbing (default 1488), CPSR and CD command/sequence comparison, `sampleTolerance`, and `firstDivergence` reporting to `FiveDo.DiffHarness`; added issue-time command counters and the opcode list to `CdromCommandTranscript` and `CdromDevice`. `benchmarks/diff/samples5.json` runs five local titles at 300 frames. Two consecutive runs produced identical checkpoint arrays for both engines. Result: 0 match / 5 diverged / 0 error; first divergence is PC at frame 60 on all five; Lemmings CD commands match 9/9 at f=60 and 50/50 at f=120, then 108/105 at f=300; CPSR differs at f=60 by the FIQ-disable bit. Added the `panel` generator and produced `benchmarks/diff/panel50.json` (50 evenly spaced titles from the 594-disc manifest). The 3,000-frame follow-up shows Lemmings matching the frame hash at every checkpoint, Wolfenstein/Alone recovering after transient mismatches, and Road Rash/Space Ace visibly diverging; a ±60-frame window found no neighboring hash match. 1,881 tests pass. See `DifferentialHarness.md` §8 and `TestCorpus.md` 1.1aw.
- **2026-11-06 — Plan rewrite (focused execution plan).** Reorganized the backlog around the compatibility claim. Added `TEST-07` (reference oracle instrumentation and first-divergence metric), promoted `TEST-06` to P0 as a staged top-100 playability audit, moved performance and product work to §3.5, moved research to §3.6, and closed `PERF-08`/`CORE-05` with their measured negative evidence. `SYS-05` is blocked on GPL-2.0 licensing, not engineering. No IDs were retired; `SYS-06`, `SYS-08`, `SYS-12`, `SYS-17`, `SYS-18`, and `VID-04` moved to §2.5. The plan retains the five anchors other docs link to.
- **2026-11-06 - VID-12 latency features.** Added 0-2 frame run-ahead and 0-8 frame presentation delay in `CoreRunner`, VRR/adaptive-sync presentation, and a −250…250 ms audio sync offset. Run-ahead uses a reusable uncompressed `MachineStateSnapshot`; hidden frames suppress audio/host submission but still render through `Vdlp.DoLine` so visible hashes match the normal timeline. State frame section v2 writes only visible lines and the RAM loader clears only the previously addressable tail. Each depth step removes one field of emulator-side input delay (16.7 ms at 60 Hz, 20 ms at 50 Hz PAL). `bench --latency` measured a 9,348,438-byte snapshot, ~3.6-3.9 ms capture, and ~1.6-2.0 ms restore; one-frame run-ahead stays inside the 60 Hz budget on a typical title, and the runner auto-disables after 45 overruns or a rejected snapshot. `LatencyTests` covers snapshot round-trip, 1-/2-frame timeline parity, visible-only audio, frame-delay holding, range validation, and telemetry. Settings, per-game profiles, the FPS overlay, and `--audio-sync` expose the options. Real AOT frontend run: Lemmings booted with run-ahead 1, frame delay 1, VRR, and audio sync 40 ms; OpenAL initialized at 44.1 kHz through the null device with no fault. Full optical input-to-photon measurement and real adaptive-sync hardware confirmation remain validation caveats documented in `Performance.md` §8.7 and `KnownIssues.md`. See `Audio.md` §3 and `Video.md` §7.
- **2026-11-06 - PERF-02/BAK-08 NativeAOT, trimming, and audio validation.** CLI and frontend AOT win-x64 single-file publishes build and start. The CLI AOT executable passes `--version`, `selftest --json`, `bench --frames 2 --json`, and `bench --latency`; a 3,000-frame Lemmings boot and a 240-frame realtime OpenAL run with `--audio openal --audio-sync 40` under `ALSOFT_DRIVERS=null` completed with 0 dropped samples and 0 underruns. The AOT frontend `--smoke-test` returns `FRONTEND SMOKE OK 1.3.0`, opens the real OpenGL 4.0 surface, boots Lemmings, and logs `OpenAL audio ready (44100 Hz stereo, 100 ms, sync 40 ms)` with run-ahead 1, frame delay 1, and VRR enabled. Sizes: CLI AOT 16.6 MB exe / 18.7 MB runtime folder; frontend AOT 34.5 MB exe / 54.6 MB runtime folder; trimmed frontend 27.9 MB exe / 48.0 MB folder; trimmed CLI 19.4 MB. Startup: CLI AOT `--version` 69 ms, `bench --frames 2` 65 ms; AOT frontend `--version` 70 ms and smoke 1.2 s; trimmed frontend smoke 3.2 s. Added four opt-in `.pubxml` profiles. Artifacts remain framework-dependent by default; AOT/trimming stay opt-in. Silk.NET `IL3000`/`IL3002` and CHDSharp/SharpGen `IL2104` warnings remain visible but non-fatal. See `Trimming.md`.
- **2026-11-06 - SYS-06 RSA/unsigned-disc option.** Added `BiosRsaPatch`, the documented two-site media-RSA bypass, applied only in memory. Applying it to retail `panafz10.bin` and `panafz10e-anvil.bin` reproduces the known No-RSA MD5s `1477bda8...` and `cf11bbb5...` exactly. The BIOS catalog now identifies the No-RSA FZ-1J/FZ-10/FZ-10E images, automatic selection prefers them when `--allow-unsigned-discs`/Settings > Paths is enabled, and a compatible retail image is patched otherwise. `run`/`trace` report `biosRsaPatched`/`biosRsaDisabled`, `bios info` reports `rsaDisabled`/`rsaPatchSites`, and `bios select` accepts `--allow-unsigned-discs`. Signed Wolfenstein 3D and Road Rash 600-frame hashes are unchanged; the option never writes the BIOS file and no BIOS/game content is bundled. See `TestCorpus.md` 1.1au.
- **2026-11-06 - v1.3.0.** Six framework-dependent single-file bundles plus `SHA256SUMS.txt`; 480i/240p field handling (auto detection, bob, weave, blend), interlace-aware viewport geometry, screenshot/GIF support, per-game and CLI mode selection, and 1,833 tests. The release is presentation-only over 1.2.2: default bob hashes and save states are unchanged. Release workflow <https://github.com/purelogiccode/5DO/actions/runs/42235476257>; docs/wiki workflow <https://github.com/purelogiccode/5DO/actions/runs/42235456021>.
- **2026-11-06 - VID-04 480i/240p field handling.** Added `InterlaceProcessor` with bob, weave, blend, and content-based auto detection; wired it through `FiveDoMachine`, `AppSettings`/`GameProfile`, Settings > Video, screenshots/GIF, and `--deinterlace`; added `VdlFrame.PixelAspect` and interlace-aware viewport scaling so a woven 320x480 frame keeps its display geometry and integer scaling. Sixteen processor tests plus bob-vs-auto hashes on five local titles (3,000 frames for Road Rash, Space Ace, and Alone in the Dark) are unchanged. See `Video.md` §1.
- **2026-11-05 - PERF-06 ANGLE revalidation.** Re-ran the 4K offscreen probe through ANGLE/D3D11 on the RTX 4070: OpenGL ES 3.0, integer textures, sharp-bilinear present mean 0.67 ms / p99 1.29 ms over 120 measured frames, with 0 B/frame in the renderer. Real GLES 3.1 hardware and Tier B percentile runs remain open, so PERF-06 stays Partial. See `Performance.md` §8.
- **2026-11-05 - ENG-02 interpreter hot-path increment.** Added a direct DRAM/ROM instruction fetch (`IAddressBus.ReadInstruction`), inline LSL#0 and rotated-immediate operand handling, a flag-preserving data-processing dispatch that avoids the generic `ArmAlu` call, `BitOperations.PopCount`/`TrailingZeroCount` LDM/STM iteration, and a cached PC-adjust source. Interleaved same-host A/B: synthetic 1.58→1.33 ms/frame and Lemmings 1.43→1.13 ms/frame, with unchanged hashes. ENG-02 stays Partial pending a decoded block cache; see `Performance.md` §8.6.
- **2026-11-05 - PERF-08 managed IL JIT second pass.** Replaced per-instruction verification with exact RAM-write invalidation, kept PC/CPSR/operands/flags in block locals, compiled through RAM stores and conditional-branch fallthroughs, added direct `IRam` load/store fast paths, and fixed R15 operands to use the block-local PC. Correctness: 1,000-frame CLI hashes match the interpreter on Road Rash `0x41D2A1DA`, Powers Kingdom `0xDCE31DC5`, and Lemmings `0x110E7DC5`, with identical instructions/cycles. On the synthetic ALU/store loop the old JIT measured 1.32-1.36 ms/frame and the new JIT 0.78 ms/frame (1.7x faster); Lemmings improved from 1.58-2.60 to 1.40-1.78 ms/frame but remains slower than the 1.08-1.25 ms/frame interpreter, so the interpreter remains the default and PERF-08 stays Partial. See `Performance.md` §8.4.
- **2026-11-06 - PERF-08 JIT context ABI and register shifts.** Compiled blocks now share PC/CPSR/cycle/instruction state through `ref` parameters, so a chain of blocks inside one 16-cycle batch does not reload and flush architectural state per block. The FIQ exit stores the post-vector context, fixing a frame-loop rewind to the interrupted PC. Register-specified shifts are compiled with the interpreter's extra internal cycle and have a dedicated parity test. The compile-hit counter is an 8,192-entry direct-mapped table; 4,096 hits remains the best measured threshold. Lemmings improved from 1.60-1.66 to 1.23-1.37 ms/frame (~20% faster than the previous JIT) but is still ~1.25x slower than the 1.00-1.02 ms/frame interpreter; the synthetic loop is 0.89-0.99 versus 1.20-1.30 ms/frame. Hashes and instruction counts match on the 600-frame Lemmings checkpoint and 500-frame CLI runs for Road Rash, Powers Kingdom, and Lemmings. PERF-08 stays Partial. See `Performance.md` §8.4.
- **2026-11-06 - CORE-05 threaded-DSP analysis.** Measured the DSP share on Lemmings (USA): 0.141 ms/frame of ~1.0 ms/frame (~14%), with 3.2M DSP instructions, 441k loop calls, and ~16.8 instructions per running loop. A per-sample worker handoff would cost more than the ~0.19 µs of DSP work, and a one-sample-ahead speculative pipeline must validate every ARM write to FIFO buffers, FIFO descriptors, semaphore, DSP memory, and CPU-supplied coefficients, replaying on any change. No threaded path was shipped because it would be slower on the measured workload and risks FIQ/FIFO timing; CORE-05 remains Pending. See the CORE-05 item for the full analysis.
- **2026-11-05 - PERF-05 high-resolution VDLP copy.** High-resolution scanline DMA now reads the raw word backing span directly instead of four `IRam.Read16` calls per pixel, with the same lane and plane handling. Interleaved A/B on Lemmings measured high-res 2.42-2.47→1.30-1.43 ms/frame (about 1.8x) with an identical high-res frame hash; PERF-05 stays Partial pending rasterizer and Tier B work. See `Performance.md` §8.6.
- **2026-11-05 - Rewind capture stall and state-size increment.** Fixed the sub-second gameplay freezes caused by the default rewind history capturing a keyframe on the emulation thread every 120 frames. Rewind keyframes now use `CompressionLevel.Fastest` and unchecked transient CRCs, the memory section (version 4) stores only the live high-resolution RAM range, `StateCrc32` is slicing-by-8, and `RewindBuffer`/`StateWriter` pool their capture stream, state arrays, payload buffer, and compression scratch. The BIOS MD5 in the header is cached, and the frontend opens discs through the prefetch cache. On Lemmings the worst keyframe capture fell from **139.3 ms** to **7.4-9.2 ms** (one 14.1 ms outlier), allocations fell from ~1.5 GB to 16 MB per 1,200 frames, and the uncompressed stock-layout state fell from ~26 MB to ~10 MB. See `Performance.md` §8.5 and `SaveStates.md`.
- **2026-11-04 - SYS-07 memory capacity options.** Added the eight Opera DRAM/VRAM layouts (`21`, `22`, `41`, `42`, `81`, `82`, `E2`, `F1`) through `MemoryConfiguration`/`MemoryLayout`, dynamic RAM/VRAM decode, VRAM base and masks for VDLP/SPORT/CEL, capacity-derived MADAM RED SYSBITS, `--memory`/Settings/profile/state plumbing, memory state section v3, Options section v8, a homebrew probe ROM that uses 4 MB DRAM + 2 MB VRAM, and 34 memory tests. Stock hashes are unchanged; expanded memory is documented as homebrew-only.
- **2026-11-04 - SYS-08 clock matrix increment.** `bench --cpu-clock`/`--memory` measure the supported clock range; the 0.5x-4x matrix and unchanged stock default are recorded in `Performance.md` §8.1.
- **2026-11-05 - Library duplicate visibility.** The library identifies discs by the MD5 of their first two data sectors (the 4DO game ID), so renamed copies and GoodTools/Redump/No-Intro variants collapse to one entry. The header now reports `653 games · 1,366 images`, and **Settings > Paths > Show duplicate disc images** lists every file. `GameLibraryScanner.BeginScan`/`InspectPending`/`Scan` accept `deduplicate`, and `library verify` checks every image. Added scanner tests for duplicate listing and `ImageCount`.
- **2026-11-05 - Settings game folders and fast library listing.** Added a **Game folders** editor to **Settings > Paths**: type or paste one or more folder paths, press Enter or click Add, Browse, or Remove. The list persists in `LibraryFolders` and refreshes the library when it changes. `GameLibraryScanner` now builds a per-directory cover index instead of calling `File.Exists` for four extensions per disc, sibling folder, and cover folder, and `LibraryItem` decodes covers on bounded background tasks at 256 px so the non-virtualizing grid never blocks the list. On the local 2,732-image collection the cached listing dropped from 2.8 s to 0.33 s (86% of the old time was cover probes), and a cold listing now returns 2,732 placeholders in 17 ms before background metadata hashing and cover decoding. Added cover-index tests for cached entries and PNG-over-JPG precedence.
- **2026-11-05 - PERF-08 managed IL JIT (partial).** Added `Arm60.Jit.cs`, a `DynamicMethod` JIT behind `--cpu-backend jit` that compiles hot data-processing, load/store, and branch blocks. Blocks verify every instruction against current memory, stop at the machine's 16-cycle batch boundary, return after stores/branches, and fall back for unsupported instructions, SWIs, mode changes, register shifts, self-modifying code, and runtimes without dynamic code. Correctness: 100M-instruction lockstep parity on Lemmings and identical 3,000-frame Lemmings plus 1,000-frame Road Rash/Powers Kingdom hashes. Per-class microbenchmarks are 1.9-3.3x faster, but end-to-end boot is 1.17-1.85x slower, so PERF-08 remains Partial and the interpreter remains the default. See `Performance.md` §8.4.
- **2026-11-05 - PERF-04 prefetch buffer increment.** `PrefetchingDiscSource` now reuses evicted cache arrays through a bounded pool, keeps one worker buffer for 2048-byte data reads and one for 2352-byte audio reads, and clears the pool on dispose. Cache hits are allocation-free on the caller thread and covered by a 1,000-read test. Continuous miss/eviction streaming still needs an end-to-end allocation gate.
- **2026-11-05 - SYS-18 auto per-game profile completion.** Database `inputDevices` now drives `AppSettings.ResolveInputDevices` and CLI runs without `--input-device`; auto-input seeding no longer persists a shadowing override. The settings dialog applies one effective profile snapshot, updates input/filter/high-resolution live, and restarts only for BIOS/NVRAM/fix/timing changes. `GameProfile` gained a `CheatBundle` field and `Clone`. Evidence: WorldCup Super Stadium (JP) auto-selected FZ-10J + Kanji and rendered "Story of the World Cup"; Powers Kingdom Europe auto-selected Anvil/PAL1; Slayer USA auto-selected FZ-10; Crash 'n Burn USA applied fix bit 1; Crime Patrol auto-selected the lightgun and rendered its intro.
- **2026-11-05 - SYS-17 game database expansion.** Grew `GameDatabase.xml` from 518 to 653 records, added `revision`, `discNumber`/`discTotal`, `bios`/`bios2`, `fixMode`, `inputDevices`, `nvram`, and `cheats`, and wired `fixMode` into `GameCompatibility`, BIOS fields into `BiosLibrary`, and input fields into `GameControlDefaults`. Added `gamedb stats|scan|export|merge`, the filename parser, serial retry for transient CHD read failures, and `docs/GameDatabase.md`. `gamedb stats --folder "J:\Panasonic 3DO"` reports 1,366 readable images, 653 unique IDs, and 100% metadata coverage with no errors; the three former exceptions were audio-only `[CD-Audio]` CHDs, which now open and get TOC-derived IDs.
- **2026-11-05 - SYS-01 audio-only CHD increment.** `ChdDiscImage` no longer requires a data track, audio-only discs get a stable TOC-derived `GameId`, and `info` reports `audioCd`/`trackCount`. This let the game database catalogue the three local `[CD-Audio]` bonus discs. In-emulator playback still needs a disc with a data track or a guest CD player, so SYS-01 remains partial.
- **2026-11-05 - SYS-08 CPU clock validation.** Recorded the five-title 0.5x/1x/2x/4x A/B in `Performance.md` §8.3. Every non-stock clock changed the frame hash, and AutoBahn Tokio's wall time rose from 9.1 s at 1x to 84.4 s at 2x and 271.7 s at 4x. The stock 12.5 MHz default and the no-per-title-clock decision are unchanged.
- **2026-11-04 - SYS-12 Portfolio OS SWI HLE.** Ported Opera's 14 fixed-point math SWIs (`0x50000`-`0x50012`, with the object/Dot4 cases left to the guest), added `--swi-hle`/Settings/profile/state v9 plumbing, `--swi-comments` histograms, 33 CPU/machine tests that match `opera_fixedpoint_math.c`, and a real-BIOS synthetic 4x4 benchmark. Default-off hashes are unchanged; HLE is an opt-in performance mode and intentionally skips the guest handler's cycles and register clobbers, so some titles (AutoBahn Tokio, Ballz) change frame hashes.
- **2026-11-04 - FND-01 machine option registry.** Added `MachineOptionRegistry` (13 validated options with CLI/Settings/profile/state mappings), typed `MachineOptionValidationException`/`UnknownMachineOptionException`, Opera DIPIR and soft-reset controls, `--opera-dipir`/`--opera-soft-reset`/`--cpu-backend`, `settings options` generated documentation, `docs/MachineOptions.md`, save-state Options v7 coverage for every option, mismatch warnings, and CLI/Settings/profile parity tests.
- **2026-11-04 - Plan rewrite.** Consolidated the former dashboard, parts I-IV, feature spec, parity audit, and handoff into this single backlog; retired duplicate `BAK-*`/`MOON-*` trackers.
- **2026-11-06 — v1.2.2.** Six framework-dependent single-file bundles plus `SHA256SUMS.txt`; interpreter, high-resolution VDLP, and rewind performance; opt-in managed JIT; expanded game database; library health/DAT verification and duplicate image counts; eight Opera memory layouts; eight PBUS ports; opt-in Portfolio OS SWI HLE; audio-only CHD cataloging; 1,815 tests.
- **2026-11-03 — v1.2.1.** Six x64/arm64 bundles plus `SHA256SUMS.txt`; CI verified every apphost machine type and every checksum.
- **2026-11-03 — v1.2.0.** Direct3D 11 presenter, startup release checks, deterministic fuzz harness, per-edge overscan/void border, screenshot gallery filters/compare/export, display-refresh control, flat CHD/raw ISO detection, FIQ/DSP telemetry, CLIO/DIPIR/FIFO/MCTL/XBUS audit fixes.
- **2026-11-02 — Hardening pass.** Fuzz harness, overscan profiles, gallery features, FIQ request-to-vector latency, DSP per-tick statistics, 1,622 tests.
- **2026-11-01 — Disc/UX/accuracy pass.** CD-DA and multi-track, M3U/live swap, PAL/NTSC, BIOS manager, per-game NVRAM, rewind, fast-forward, cheats, TAS, disc browser, input devices, OSD/quick menu, library metadata, portable mode, instance lock, save-state format v3.
- **Earlier:** v1.0.0 documented-compatibility release; 594-disc sweep; legal/attribution sign-off; six-RID packaging; OpenGL/GLES, Vulkan, and Direct3D 11 presenters; 4K output; differential harness.

---

## Appendix A — Opera option coverage

This is a crosswalk, not a second backlog. "Canonical item" is the only place the remaining work is tracked. Rows updated in the 2026-11-06 rewrite reflect the plan's own completed evidence.

| Opera feature/option | 5DO status | Canonical item |
|---|---|---|
| BIOS (rom1), including embedded Opera Boot | Partial (retail BIOS); embedded boot closed as not distributable | SYS-05 (closed) |
| Font/Kanji ROM (rom2) | Shipped | — |
| CPU overclock 0.5×-4× | Shipped (experimental; not seeded into profiles) | SYS-08 (done) |
| Memory capacity 2/4/8/14/15 MB DRAM, 1/2 MB VRAM | Shipped | SYS-07 (done) |
| Random-number seed | Shipped | — |
| CD speed unbounded/1×-32× | Shipped | — |
| Region NTSC/PAL1/PAL2 | Partial | SYS-03 |
| VDLP pixel format 0RGB1555/RGB565/XRGB8888 | Deferred | VID-16 (deferred) |
| VDLP bypass CLUT | Shipped | — |
| HiRes CEL rendering | Partial (line-doubled); true 640x480 deferred | VID-01 (deferred) |
| MADAM matrix hardware/software | Shipped | — |
| OperaOS SWI HLE | Shipped (opt-in) | SYS-12 (done) |
| NVRAM storage per-game/shared | Shipped | — |
| NVRAM version 0-9 | Shipped | — |
| Active input devices 0-8 | Shipped (device cap); per-device evidence partial | SYS-15 |
| Hide lightgun crosshairs | Shipped | SYS-15 |
| Debug output (KPRINT) | Shipped | — |
| Joypad/flightstick/mouse/lightgun/arcade lightgun/trackball | Partial | SYS-15 |
| Up to eight input ports | Shipped; six-player verification deferred | SYS-15 (SYS-16 deferred) |
| Cycle-based CD timing, read-ahead, DIPIR, tagged status, chunks, subcode | Partial | CORE-04 |
| CD-DA/Red Book, ODE, multi-track TOC | Partial | SYS-01, SYS-02 |
| ARM N=2 cycle model | Experimental option; closed as a compatibility item | CORE-01 (closed) |
| CEL busy pacing | Measured parity; conditional | CORE-03 (conditional) |
| Per-timer CLIO scheduling | Measured parity; conditional | CORE-02 (conditional) |
| Threaded DSP | Closed — not pursuing | CORE-05 |
| Deterministic PRNG | Shipped | — |
| Versioned state chunks | Shipped | — |
| Headless test harness | Shipped | — |

**Additional 4DO/Opera UX gaps already covered elsewhere:** physical CD drive (SYS-21), disc conversion (SYS-22), void patterns (VID-17), auto-load/auto-open (shipped), localization (UX-09), installers/file associations (UX-16), session focus behavior (UX-25).

---

## Appendix B — Retired and duplicate IDs

| Retired ID | Canonical replacement |
|---|---|
| BAK-01 | TEST-07 |
| BAK-02 | TEST-07 |
| BAK-03 | TEST-07 |
| BAK-04 | CORE-01, CORE-02, CORE-03, CORE-08, SYS-08, CORE-04 |
| BAK-05 | ECO-04, PERF-03, TEST-04 |
| BAK-06 | PERF-07 |
| BAK-07 | UX-16 + ENG-10 |
| BAK-08 | Completed (PERF-02) |
| BAK-09 | TEST-02 |
| BAK-10 | PERF-08 |
| BAK-11 | VID-01 |
| BAK-12 | Completed 2026-11-02 |
| BAK-13 | CORE-11/16 + FND-05, CORE-13 |
| BAK-14 | SYS-19 |
| BAK-15 | Retired; covered by SYS-01/03/15 and UX-01/03/21 |
| BAK-16 | UX-16 + ENG-10 |
| BAK-17 | Completed (UX-15) |
| BAK-18 | ECO-04 |
| BAK-19 | VID-11 |
| MOON-01 | SYS-05, SYS-06 |
| MOON-02 | SYS-17, SYS-18 |
| MOON-03 | CORE-11/16 + FND-05 |
| MOON-04 | UX-08 |
| MOON-05 | UX-06, UX-21/22, UX-24 |
| MOON-06 | ECO-04, PERF-03 |
| MOON-07 | SYS-19, SYS-20, SYS-22 |
| MOON-08 | VID-01/02/03, VID-07/08 |
| MOON-09 | PERF-07, ENG-02, PERF-08 |
| MOON-10 | SYS-17, SYS-18, ECO-10 + ENG-07, ECO-11, UX-09 |

**Priority changes in the 2026-11-06 rewrite (historical traceability):**

> This table records the 2026-11-06 rewrite. The 2026-11-08 feasibility revision
> supersedes it: `SYS-05` is closed, `CORE-01` is closed, and `TEST-06` now starts
> with the unique corpus (Tier A complete) rather than a 594-disc audit.

| ID | Before | After | Reason |
|---|---|---|---|
| TEST-07 | (did not exist; BAK-01/02/03 were dangling aliases) | P0, Phase 0 | The oracle is the prerequisite for every accuracy claim. |
| TEST-06 | P1 | P0, Phase 3 | The playability audit is the proof of "better than 4DO/Opera". |
| SYS-05 | P0 | Blocked, P2 | GPL-2.0 licensing; homebrew-only; no retail impact. |
| CORE-01 | P0 | Conditional P0 | The 17/40 vs 15/40 result is a two-title delta on a weak metric. |
| PERF-08 | P2 | Closed | Three passes; still ~1.25x slower than the interpreter on real titles. |
| CORE-05 | P1 | Closed | DSP is ~14% of frame time; handoff cost exceeds the work. |
| §3.5 | P1/P2/P3 backlog | Deferred | Product/performance work does not move the compatibility claim. |

**Dropped scope (do not add checkboxes):** WebAssembly/browser (ECO-02), Android/iOS (ECO-03), Raspberry Pi/arm64 GLES optimization (ECO-05), Steam Deck. The libretro core wrapper is not planned; 5DO stays standalone.

---

## Appendix C — Source-of-truth links

- [Status](Status.md) — short current answer.
- [Compatibility](Compatibility.md) — supported set and platform evidence.
- [Game compatibility results](GameCompatibilityResults.md) - per-disc sweep table.
- [5DO vs 4DO vs Phoenix](CompatibilityComparison.md) - unique-title comparison.
- [Known issues](KnownIssues.md) — current limitations.
- [Performance](Performance.md) — budgets and measurements.
- [Test strategy](TestStrategy.md) and [Test corpus](TestCorpus.md) — test evidence.
- [Differential harness](DifferentialHarness.md) — Opera comparison.
- [Reference strategy](ReferenceStrategy.md) — Opera/4DO mapping.
- [High-resolution CEL research](HighResolutionCelResearch.md) — VID-01/02/03.
- [Release checklist](ReleaseChecklist.md) — release gate.
- [Porting notes](PortingNotes.md) — intentional divergences.

---

# Part II — Consolidated baseline and completed backlog (2026-11-09 → 2026-12-10)

> **Added 2026-11-17.** The active plan was reduced to missing features only. This part
> receives the completed baseline, results, completed backlog rows, stable-ID index,
> platform workstream records, and release history that used to live in
> [ImplementationPlan.md](ImplementationPlan.md). Open work stays in the active plan and is
> never added here.

## 10. Completed baseline (through v1.12.0)

### 10.1 Compatibility definition (retained)

A title is **Playable** when all four are true:

1. It boots from its canonical image with a supported BIOS.
2. It renders at least one non-black frame.
3. A standard input script reaches a distinct interactive or content screen beyond the
   title/attract loop.
4. It does not hang or crash before that screen is captured.

Deep gameplay, ending validation, full-game completion, and frame-perfect peer parity are
not required. Claims are measured on the **378 unique games**; the remaining images are
loadability and duplicate coverage.

### 10.2 Results

| Area | Completed result | Evidence |
|---|---|---|
| Corpus | 1,371 images → 414 unique titles → **378 game test set** | `artifacts/corpus/inventory.json`, `docs/data/unique-corpus.csv` |
| 5DO playability | **375 / 378 Playable**; 2 `Title-only`; 1 `No video` | `docs/data/beyond-title-results.csv`, [BeyondTitleEvidence.md](BeyondTitleEvidence.md) |
| Peer comparison | **0 `Behind`**, **0 `Regression`**; strict superset of the **252-title** peer union (4DO **167**, Phoenix **233**) | [CompatibilityComparison.md](CompatibilityComparison.md) |
| Quality ledger | **101 rows: 91 `Good`, 10 `Playable`**; seven are media/reference/add-on discs, three are game leads (DeathKeep, Jurassic Park, Kingdom). Jurassic Park reaches in-park gameplay; its remaining item is default CEL pacing, recorded in the active plan §4. | `docs/data/playability-grades.csv`, `playability-grades-baseline.json` |
| Accuracy panel | **50/50 frame hashes**, **150/150 audio fields** at frames 60/120/300 | [DifferentialHarness.md](DifferentialHarness.md) §8 |
| High-resolution CEL | Opt-in `--true-2x` prototype: independent 480-line CEL fields, validated on Jurassic Park's Raptor Maze and Family Feud; native hashes unchanged | [TestCorpus.md](TestCorpus.md) 1.1cl, [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1 |
| Long-run sample | 4/5 titles match at 3,000 frames; Road Rash first diverges at frame 600 | `artifacts/diff/roadrash-acc1-timers` |
| Build gate | Debug build, full test suite, format, InspectCode, docs checks green | [Status.md](Status.md), [ReleaseChecklist.md](ReleaseChecklist.md) |
| Regression gates | Weekly beyond-title baseline and quality-ledger gate run unattended | `.github/workflows/compat-baseline.yml` |
| Platform | Windows x64 validated; macOS arm64, Linux arm64, and Windows arm64 native runtime smoke passed; Linux x64 GL/Vulkan/audio/input/acceptance validated on the bare-metal HD 4000 host (2026-11-16/17); macOS arm64 Vulkan/MoltenVK presentation, all eight GPU filters, packaged DMG, and a 60 fps Wolfenstein session validated on a NoMac Apple M5 Pro (2026-11-17). Intel macOS was dropped in 1.12.0 because no Intel Mac is available for GPU validation; Wayland surfaces, accelerated macOS OpenGL, and non-Intel GPUs remain best-effort | [Compatibility.md](Compatibility.md) §10.3/§10.4, [KnownIssues.md](KnownIssues.md) |
| RetroAchievements | Managed rcheevos evaluation, 3DO `rc_hash_3do` parity with RAHasher 1.8.3, hardcore rules, durable offline unlock queue, hardcore-only leaderboard submission, rich presence, OSD, and achievement window; hardcore credit pending RA approval | [RetroAchievements.md](RetroAchievements.md), [RetroAchievementsCompliance.md](RetroAchievementsCompliance.md) |
| Localization | Nine embedded UI catalogs (English, German, Brazilian Portuguese, French, Spanish, Italian, Japanese, Korean, Simplified Chinese); `--locale`/`--list-locales`; translated smoke marker `firstMenuHeader=Datei` | [Localization.md](Localization.md), [TestCorpus.md](TestCorpus.md) 1.1bw |
| Metadata | External metadata lookup with deterministic cache and manual media attachments | [Metadata.md](Metadata.md), [TestCorpus.md](TestCorpus.md) 1.1bx |

The remaining non-playable rows are three non-retail/add-on images: `Joypad Test v1.0`
(static pad card), `LameNES Emulator` (minimal "HELLO, WORLD!" frame), and the standalone
*Return Fire – Maps O' Death* data disc (static box-art card).

Release history for v1.9.1–v1.12.0 is in §14.

## 11. Completed stable IDs

**Completed:** COMPAT-01 … COMPAT-16, REL-01 … REL-03, REL-07, REL-11 … REL-13,
QUAL-01 … QUAL-04,
QUAL-03A … QUAL-03D, QUAL-05A, ACC-01 … ACC-04, AUD-01, AUD-02, PLAT-01 … PLAT-04,
PLAT-07 … PLAT-13, PLAT-15, PLAT-16, PLAT-18, TEST-06/07/08, CORE-11/16, FND-05, ECO-04,
ENG-01/09, SYS-06/07/08/12/17/18/22/24/28, UX-09, UX-25, UX-26, UX-28 … UX-32, UX-34, UX-35,
VID-04/12/16/17/18, and VID-19.

`REL-13` retained the FreeDO modified GNU LGPL and resolved the 4DO game database as a
separate GPL-2.0 data component; `REL-12` completed the post-decision documentation and
claims sweep. `SYS-21` closed with the physical CD-R boot; `SYS-23` closed with the
physical DirectInput pad validation on 2026-11-28 (archive §12). `SYS-29` is
code-complete for the MDS/MDX and CloneCD readers and
remains open for representative real-image boot-hash parity.
`PLAT-08B` closed on 2026-11-17; its native-surface remainder became `PLAT-14`.
`UX-16` is complete for the unsigned installer/package scaffolding; signing and
notarization remain blocked.

`ACC-01` and `ACC-02` are closed as documented residuals; their revisit conditions are in
the active plan §4. `ACC-04` is closed with the in-park gameplay script and a
default-CEL-pacing residual. `VID-19` is closed as the tested opt-in `--true-2x` path; its
remaining production items stay under `VID-01`. `QUAL-03` and `QUAL-04` closed the first
quality pass; `QUAL-03A`…`QUAL-03D` and `QUAL-05A` completed the follow-on scripts, and
`QUAL-05B` (the full Road Rash race) stays blocked. The full completed-ID index, milestone
aliases, old gates, and dated evidence entries are in Part I. Do not reopen a completed ID
without new measurement.

## 12. Completed backlog rows (2026-11-09 → 2026-11-28)

| ID | Priority | Completed result | Evidence |
|---|---|---|---|
| **QUAL-03A** | P0 | **BladeForce**: reached the Training Mission, Recon Maps, and Supply Depot at 70,000/80,000/90,000 frames; promoted to `Good`. | [TestCorpus.md](TestCorpus.md) 1.1bp |
| **QUAL-03B** | P0 | **Jurassic Park Interactive**: opened **Security Systems / Security Tracking** at 42,000/52,000 frames. No in-park gameplay at that point; superseded by `ACC-04`. | [TestCorpus.md](TestCorpus.md) 1.1bp |
| **QUAL-03C** | P0 | **Off-world Interceptor**: passed the pre-mission shop, launched the first mission at 12,000 frames, and held 3D vehicle/HUD gameplay through 16,000; promoted to `Good`. | [TestCorpus.md](TestCorpus.md) 1.1bp |
| **QUAL-03D** | P0 | **PGA Tour 96**: broke the Golf Bag → Pro Info cycle, reached **Hole 1** at 64,000 frames, and held golf gameplay through 80,000; promoted to `Good`. | [TestCorpus.md](TestCorpus.md) 1.1bp |
| **QUAL-05A** | P0 | **Alone in the Dark**: extended the script through room exploration at 30,000-35,000 frames and the **Actions** menu (`Fight`/`Open/Search`/`Close`/`Push`); the monster encounter is visible at 34,000. | [TestCorpus.md](TestCorpus.md) 1.1bp |
| **AUD-01** | P0 | 10-minute real-time audio soak: Windows null and real devices pass with 0 drops/0 underruns (600.6 s each); Linux null driver passes 0/0 (600.6 s). The Hyper-V VM had no PCM playback endpoint, so the Linux real-device soak was left to `AUD-02`. | [Audio.md](Audio.md) §9 |
| **AUD-02** | P0 | Linux real-device soak on bare metal: default PipeWire endpoint, 35,966 frames, 26,461,445 samples, **0 dropped**, **0 underruns**, 0 OpenAL errors, DSP running. | [Audio.md](Audio.md) §9, [TestCorpus.md](TestCorpus.md) 1.1cm |
| **PLAT-02** | P1 | Linux x64 GPU presentation: 1920x1080 sharp-bilinear probe `ok: true` at 61.0-61.6 fps (present mean 1.9-2.5 ms, GPU 1.2-1.3 ms, `filterFallback: false`) and 1280x720 vsync `vsyncActive: true` via `GLX_EXT_swap_control`. The pass found and fixed the Linux WGL/GLX swap-interval misdetection. | [Compatibility.md](Compatibility.md) §10.3, [TestCorpus.md](TestCorpus.md) 1.1cm |
| **PLAT-03** | P1 | macOS arm64 runtime validation: the arm64 bundle starts, runs `selftest`, and passes the frontend `--smoke-test`. | `platform-runtime.yml` run 42770783778 (2026-11-10), [Compatibility.md](Compatibility.md) §10.4 |
| **PLAT-04** | P1 | Windows/Linux arm64 hardware validation: CLI and frontend smoke pass on both arm64 targets. | `platform-runtime.yml` run 42770783778 (2026-11-10) |
| **PLAT-07** | P1 | Frontend NativeAOT audio validation: the real machine/CoreRunner/OpenAL path ran 600 s on the null device and the NVIDIA endpoint, both 0 drops/0 underruns. | [Audio.md](Audio.md) §9 |
| **PLAT-08A** | P1 | Vulkan Linux surfaces and device selection: `VK_KHR_xlib_surface`, swapchain/present-mode selection, resize/`OUT_OF_DATE` recreation, the X11 probe window, the Linux `VulkanVideoSurface` child surface, and physical-device ranking. X11 probe presents FIFO at 60.1 fps/1080p with 0 renderer bytes/frame; a 320x240 Accurate capture matches the CPU oracle (`0x5DD1D7C5`); device ranking selects the Intel device without `VK_ICD_FILENAMES`; `--gl-backend vulkan` runs in the shell through a depth-24 X11 child window (1060x466 at 60 Hz, viewport 370,113 320x240, resize to 1400x820); Wayland-only sessions fall back cleanly. | [Vulkan.md](Vulkan.md), [TestCorpus.md](TestCorpus.md) 1.1cm |
| **PLAT-09** | P1 | Full PAL library validation: eight PAL-sensitive titles captured with `panafz10e-anvil.bin`, plus a PAL2 presentation probe (384x288 at 50 Hz). | [PalValidation.md](PalValidation.md), `docs/data/pal-validation.csv` |
| **PLAT-10** | P1 | Real-machine acceptance on the bare-metal Linux host: boot on all three backends, `F11` fullscreen round-trip, `F5`/`F8` slot save/load, `Escape` pause, `F12` 320x240 PNG, real-device audio 0/0, virtual evdev pad driving the 3DO, inhibitor acquire/release, library listing, and exit code 0. The pass found and fixed the 1x1 screenshot bug. Optical drive N/A (no `/dev/sr*`). | [TestCorpus.md](TestCorpus.md) 1.1cm, [Compatibility.md](Compatibility.md) §10.3 |
| **PLAT-11** | P1 | Linux evdev gamepad validation. Found and fixed a real defect: `EventIoctl` encoded the ioctl **type and request number in the wrong bit positions**, so no evdev device was ever accepted. `--gamepad-probe` now samples for two seconds. A virtual 8-button/4-axis uinput pad is detected (`connected=1`), its South button maps to `buttons=South`, and the `input`-group/udev requirement is documented. | [TestCorpus.md](TestCorpus.md) 1.1cm, `EvdevGamepadSourceTests` |
| **PLAT-12** | P1 | Linux display-sleep inhibit: freedesktop screen-saver inhibitor (`org.freedesktop.ScreenSaver.Inhibit`/`UnInhibit`) held by a persistent `python3-dbus` helper. A running game logged the acquired cookie, `dbus-monitor` observed `Inhibit`/`UnInhibit` with the same cookie, and closing released it (`307216972`, `1192968952`, `1965464518`). Hosts without a session bus skip cleanly. | [TestCorpus.md](TestCorpus.md) 1.1cm, `DisplaySleepPolicyTests` |
| **PLAT-13** | P1 | Linux desktop exit segfault: Silk.NET unloaded `libopenal.so` when the last context was disposed, leaving the PipeWire backend's `atexit` handler pointing at unmapped code. `OpenAlAudioOutput` keeps one reference to the library on Linux; software, OpenGL, and Vulkan sessions close with exit code 0 and `--smoke-test` still passes. | [TestCorpus.md](TestCorpus.md) 1.1cm |
| **PLAT-14** | P1 | macOS native Metal surface: `VulkanSurfaceKind.Metal` + `MacMetalSurface` build an `NSView` backed by a `CAMetalLayer` (Objective-C interop, click-through `hitTest:`, points→Cocoa conversion, backing-scale drawable) and pass it through `VK_EXT_metal_surface`; the renderer also enables `VK_KHR_portability_enumeration`/`_subset`. `--vk-window-probe` presents 1080p FIFO at 60.1 fps with 0 renderer bytes/frame, a 320x240 Accurate capture matches the CPU oracle with 0 different pixels, and the shell resizes (1060x466→900x438→1250x524) and goes fullscreen (1440x900) through the same surface. The offscreen MoltenVK and CPU presenters remain fallbacks. | [Compatibility.md](Compatibility.md) §10.4, [Vulkan.md](Vulkan.md), [TestCorpus.md](TestCorpus.md) 1.1co |
| **PLAT-15** | P1 | macOS GPU runtime packaging: the arm64 tarball/DMG contains `libvulkan.1.dylib`, `libMoltenVK.dylib`, `MoltenVK_icd.json`, and both Apache-2.0 notices. A self-contained bundle with no `DOTNET_ROOT` loads `/tmp/.../libvulkan.1.dylib` and `/tmp/.../libMoltenVK.dylib` (`DYLD_PRINT_LIBRARIES`), and `--vk-probe` returns `ok: true`. | [Compatibility.md](Compatibility.md) §10.4, [Vulkan.md](Vulkan.md) |
| **PLAT-16** | P1 | macOS OpenAL live-switch fix: 18 `AL_INVALID_ENUM` errors when a second output replaced an open one. macOS has no `ALC_EXT_thread_local_context`, so the output now shares one context per device and clears it only after the last output. `FIVEDO_AUDIO_TESTS=1` passes all three audio tests on macOS; Windows passes; a live switch reports 0 AL errors. | [Audio.md](Audio.md), [Compatibility.md](Compatibility.md) §10.4 |
| **PLAT-18** | P1 | macOS NoMac release gate: [BuildAndTest.md](BuildAndTest.md) §7.2 is the runbook. The 2026-11-17 run reproduced the [Compatibility.md](Compatibility.md) §10.4 table from a clean checkout, including the self-contained DMG, bundled MoltenVK, and the 60 fps game session. | [BuildAndTest.md](BuildAndTest.md) §7.2, [Compatibility.md](Compatibility.md) §10.4 |
| **REL-04** | P1 | Linux release signing: the ed25519 release key (`E69FF266D1FB01D3411578775C4C1E8EAFD44075`, expires 2029-11-18) signs `SHA256SUMS-linux.txt`, both `.deb`/`.rpm` sets, both AppImages, both Flatpaks, both portable tarballs, and the APT/RPM mirror metadata. CI signs every push; `release.yml` published `5do-archive-keyring.gpg` plus a detached `.asc` for every artifact with v1.13.0. A clean download imported the keyring to that fingerprint, `gpg --verify` reported a good signature on the manifest and on `5do_1.13.0_amd64.deb`, and the manifest hash matched. | [LinuxDistribution.md](LinuxDistribution.md) §4 and §3, [TestCorpus.md](TestCorpus.md) 1.1cv, release v1.13.0 |
| **REL-05** | P1 | Optional signed mirror tooling: both scripts now publish `5do-archive-keyring.gpg` with the trees, `InRelease`/`Release.gpg`/`repomd.xml.asc` verify with only that keyring, and Debian 13 (apt 3.0.3), Ubuntu 22.04.1 (apt 2.4.8), Linux Mint 22.3 (apt 2.8.3), and Fedora 45 (dnf5 5.4.6.0) installed 1.12.0 from a served tree and rejected a tampered index. A CI step rebuilds and verifies both trees with a throwaway key. | [LinuxDistribution.md](LinuxDistribution.md) §5.1, [TestCorpus.md](TestCorpus.md) 1.1cn |
| **REL-06** | P1 | Software-center metadata: GNOME Software 46.0 on Linux Mint 22.3 lists 5DO with the 256 px icon and shows the name, developer, summary, description, both screenshots, and an Open button on the details page; `appstreamcli validate --no-net` passes (one pedantic uppercase-ID hint required by the Flatpak ID). MIME typing is unchanged for real discs (`application/vnd.efi.iso`, aliased to `application/x-iso9660-image`), and 5DO is the handler for the 3DO/CD-image types. KDE Discover not exercised (no Plasma host). | [LinuxDistribution.md](LinuxDistribution.md) §5.2, [TestCorpus.md](TestCorpus.md) 1.1cp, `docs/assets/screenshots/gnome-software-5do.png` |
| **ACC-03** | P2 | CD subcode support: 2352+96 wire size and Q packing (control/track/index/MSF/CRC) into `READ_DATA`, with the 10-byte `READ SUB-Q` response. A synthetic subcode test decodes the same values. | `CdromMultiTrackTests` (2026-11-10), [TestCorpus.md](TestCorpus.md) 1.1bs |
| **ACC-04** | P2 | Jurassic Park Interactive CEL timing: `benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt` moves the pointer hand onto Robert Muldoon, cycles to the Rest Room, and starts the in-park **Raptor Maze** at 63,000 frames; the raptor encounter and **SECURITY BREACH** render at 65,000/65,500. 5DO and OperaCore frame hashes match at 40,000/42,000/57,000/62,000/63,000. The first visual divergence is the 65,000 checkpoint: the default FreeDO CEL model is ahead of the reference's static corridor, while `--cel-timing opera` produces the reference hash `0xD5D6A993` exactly. The residual is the default CEL busy model. | `artifacts/acc04`, `benchmarks/diff/acc04-jurassic-cel.json`, [TestCorpus.md](TestCorpus.md) 1.1ck |
| **SYS-22** | P3 | Disc image conversion between ISO/BIN/CUE/CHD from the CLI. Lemmings (USA) CHD → ISO/BIN/CUE/CHD all report the same `discHash` and a 600-frame `frameHash` of `675291253`. | [TestCorpus.md](TestCorpus.md) 1.1bs |
| **SYS-24** | P3 | CDI/NRG disc image support: the standalone `CDISharp` and `NRGSharp` libraries plus `CdiDiscImage`/`NrgDiscImage`; `DiscImageFactory`, the game library, File > Open Disc, and the CLI accept both. 21 tests cover the 2353/2368/2448/2449-byte and raw Mode 1/2 variants; malformed images fail cleanly. | `CdiNrgDiscImageTests`, `ParserFuzzTests`, [TestCorpus.md](TestCorpus.md) 1.1ch, [Compatibility.md](Compatibility.md) §10.3 |
| **UX-09** | P3 | Localization: nine embedded catalogs, a General settings tab, and `--locale`/`--list-locales` in both executables; the translated smoke marker records `firstMenuHeader=Datei`, and switching back to English restores labels immediately. | `LocalizationTests`, `LocalizationCoverageTests`, [Localization.md](Localization.md), [TestCorpus.md](TestCorpus.md) 1.1bw |
| **UX-25** | P3 | Session focus behavior: focus loss pauses or releases input per the setting; tests cover the transition. | `FocusPausePolicyTests` (2026-11-10), [TestCorpus.md](TestCorpus.md) 1.1bs |
| **VID-17** | P3 | Void-area patterns: selectable checker, grid, and scanline brushes render behind OpenGL/GLES/Vulkan/D3D11 and round-trip through settings. | `VoidPatternTests` (2026-11-10) |
| **VID-16** | P3 | VDLP pixel formats: 0RGB1555, RGB565, and XRGB8888 conversion paths, each matching the CPU reference on a synthetic frame with no default hash change. | `FrameAssemblerTests` (2026-11-10), [TestCorpus.md](TestCorpus.md) 1.1bs |
| **UX-28** | P3 | Metadata providers and media: external lookup with a deterministic cache, clean failure fallback, and manual media attachments. Uses the existing `library-metadata.json` schema as the provider format, writes a canonical `metadata-cache.json`, and manages manual media paths through `5do metadata media`. | `MetadataCatalogClient`, `metadata lookup`/`metadata media`, `MetadataCatalogClientTests`, [Metadata.md](Metadata.md), [TestCorpus.md](TestCorpus.md) 1.1bx |
| **UX-29** | P3 | TAS Lua scripting and input timeline: sandboxed `frame`/`hold`/`press`/`release`, a Lua-authored movie that replays deterministically, and timeline export/set/apply with **Emulation > Input Timeline...**. | `FiveDo.Scripting`, `LuaInputScript`, `InputTimeline`, `LuaTimelineTests` (5) and the CLI tests (2026-11-13), [Tas.md](Tas.md) §8-9 |
| **UX-30** | P3 | 4DO `.4dosav` import/export (best-effort): imports with warnings where fields are unsupported and round-trips in 5DO. Native 4DO state compatibility is explicitly not a goal. | `FourDoSaveState`, `FourDoStateConverter`, `state import-4do`/`state export-4do`, `FourDoStateTests` (5) and the CLI round-trip test (2026-11-13), [SaveStates.md](SaveStates.md) §9 |
| **UX-31** | P3 | Controller preview: Input Bindings draws a 3DO pad, selecting a row highlights its button, and a pressed key/gamepad control lights the mapped button; the dialog still round-trips the profile. | `ControllerPadPreview` (2026-11-13), `ControllerPreviewTests`, [TestCorpus.md](TestCorpus.md) 1.1bu |
| **UX-32** | P3 | Screen-saver/display-sleep inhibit: a running unpaused game keeps the display awake on Windows and releases it on pause/stop/exit, with the platform caveats documented. | `DisplaySleepPolicy` (2026-11-13), `DisplaySleepPolicyTests`, [TestCorpus.md](TestCorpus.md) 1.1bv |
| **VID-18** | P3 | Automatic blank-border crop: detects black borders with a one-second hysteresis, never changes frame/state/audio hashes, respects a manual crop and per-game profile, and reproduces the 4DO border on the capture set. | `AutoCropDetector` (2026-11-13), `AutoCropTests`, [TestCorpus.md](TestCorpus.md) 1.1bv |
| **VID-19** | P3 | True 2× CEL high-resolution spike, shipped as the opt-in `--true-2x` machine option: independent 480-line fields, arbitrary CEL geometry at 640x480, and 2x2 packed/scaled 2D CELs. Jurassic Park's Raptor Maze renders at 63,000/65,000 (38.41% of pixels differ from a 2x nearest upscale); Family Feud matches a clean 2x scale (0.00%); native hashes unchanged (`0xD5D6A993`); true 2× costs about 30% more emulation time (177 fps versus 232 fps, two-run average). The host gates the mode to game IDs `18036597` and `55f8ccf1`; other titles fall back with a warning. | `benchmarks/diff/vid19-true2x.json`, `artifacts/vid19`, [TestCorpus.md](TestCorpus.md) 1.1cl, [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1 |
| **UX-34** | P3 | BIOS discovery and first-run offer: `BiosDiscovery` searches `FIVEDO_BIOS_DIR`, `<data>/bios`, `bios` next to the executable, `~/BIOS`, and `<Documents>/BIOS`; `5do-cli bios discover [--json]` exposes the result; the welcome dialog offers the image with **Use this BIOS**. | `BiosDiscoveryTests` (4) (2026-11-17) |
| **UX-35** | P3 | `5do-cli doctor` host report: read-only OS/session, data-folder, disk-space, OpenGL/Vulkan/OpenAL, evdev/optical, settings, and BIOS-discovery report with `--json` and `--strict`. | `DoctorReport`, `DoctorCommand`, `DoctorReportTests` (3) (2026-11-17) |
| **SYS-26** | P1 | Movie verification false failure: the header records the emulated frame span (`EmulatedFrames`, null on older movies) and verification compares that span instead of the packet counter, so a 600-frame recording verifies its 599 packets over 600 frames. Playback and verification resolve the recorded disc by file name beside the movie or in the working directory and the BIOS by MD5 in the default folders, and fail with an actionable message instead of replaying without them; `movie record --disc` now matches `movie play --disc`. A 600-frame Theme Park movie and a 300-frame `--state-in` branch verify with exit 0; suite 2,443/2,443. | [Tas.md](Tas.md) §4, `MovieVerifierTests`, `MovieFileTests`, `MovieRecordAndVerify_RoundtripFromState`, [Compatibility.md](Compatibility.md) §10.6 |
| **UX-36** | P3 | Startup preflight for partial extractions: the desktop frontend verifies that `libSkiaSharp` and `libHarfBuzzSharp` sit beside the apphost before Avalonia initializes, then shows a "5DO cannot start" message naming the missing files and the extraction steps (Windows dialog; stderr for automated runs) and exits 1 at Error level, so no fatal crash or bug report is produced. Issues #69923/#69924 (`SkiaSharp.SKImageInfo`/`Dll was not found` from a bundle run out of `Downloads`) reproduce it and now receive the actionable message. A published win-x64 apphost run alone shows the dialog; the complete folder passes the smoke test. | `NativeRuntimeCheck`, `NativeRuntimeCheckTests` (6), [Troubleshooting.md](Troubleshooting.md) §1, README bundle notes, issues #69923/#69924 |
| **REL-11** | P1 | Windows bundles ship the app-local MSVC runtime required by OpenAL Soft: `vcruntime140.dll` and `msvcp140.dll` (and `vcruntime140_1.dll` on x64) sit beside `OpenAL32.dll`. `package-bundle.ps1` resolves them through `vswhere` or `-VcRuntimeDirectory` and rejects missing/wrong-architecture files; `build-bundle.yml` verifies the extracted bundle. On a clean Windows 11 ARM64 image with the VC++ redistributable uninstalled, the old bundle reported `OpenAL: not found (OpenAL32.dll)` and the new bundle reported `OpenAL: loaded OpenAL32.dll`; the x64 bundle loaded under x64 emulation. `selftest --json` passed 15/15, a 600-frame Theme Park run matched Windows x64 at `0x110E7DC5` / PC `22892`, and the frontend smoke reported `FRONTEND SMOKE OK 1.14.1`. | [Compatibility.md](Compatibility.md) §10.6, [OpenALSoft.md](OpenALSoft.md) §1, [Troubleshooting.md](Troubleshooting.md) §1, `packaging/package-bundle.ps1`, `.github/workflows/build-bundle.yml` |
| **REL-07** | P1 | AppImage update metadata now resolves the next release: the 1.14.2 x64 image embeds `gh-releases-zsync`, its `.zsync` URL points at the versioned AppImage, and `build-appimage.sh` validates both. The image runs through FUSE and `--appimage-extract-and-run`, reports 1.14.2, passes the desktop smoke on hardware OpenGL 4.2, and its detached `.asc` verifies. `appimageupdatetool -d` resolved the latest 1.14.2 `.zsync`, `-j` reported no update, and a local 1.14.2-to-test-1.14.3 pass fetched 2,570 bytes and matched the target hash. | [LinuxDistribution.md](LinuxDistribution.md) §5, [Compatibility.md](Compatibility.md) §10.3, `packaging/linux/build-appimage.sh` |
| **REL-13** | P0 | License-compliance and relicense review: the project retained the FreeDO modified GNU LGPL as non-commercial donationware. Written rights-holder permission has not been obtained and a clean-room replacement has not been performed; the 4DO game database was resolved as a separate GPL-2.0 data component with the complete text in `docs/GPL-2.0.txt`, a copyright/license header in the XML, and a copy in every bundle. Official Debian/Ubuntu/Fedora/openSUSE archives and Flathub remain not eligible. | [ReleaseLegalReview.md](ReleaseLegalReview.md) §3.1/§3.2/§3.5/§5, [Licensing.md](Licensing.md) §1b, [GPL-2.0.txt](GPL-2.0.txt), `LICENSE`, `THIRD-PARTY-NOTICES.md`, `packaging/package-bundle.ps1` |
| **REL-12** | P1 | Documentation and legal-claim consistency: the post-`REL-13` sweep aligned README, Roadmap, FAQ, Compatibility, KnownIssues, ReleaseLegalReview, THIRD-PARTY-NOTICES, Licensing, GameDatabase, LinuxDistribution, Installation, Installers, BuildAndTest, ReferenceStrategy, UserGuide, Performance, OpenALSoft, ReleaseChecklist, and wiki Legal with the retained-license decision and the separate GPL-2.0 database; `mkdocs build --strict` passes. | [ReleaseChecklist.md](ReleaseChecklist.md) post-1.17.1 gate, [Status.md](Status.md) 2026-11-25 entry, `python -m mkdocs build --strict` |
| **SYS-28** | P1 | Physical-disc stall verification: the 1.17.0 issue #8 re-burn booted the CD-R, played the FMV through to gameplay, and logged no warnings, read errors, or sector retries over more than 3,000 frames; `disc verify` read 157,996/157,996 sectors with hash `0x84b2bef01d157a9f` and 0 errors. The reporter's Red Book audio CD listed six tracks and extracted track 1 at peak 31659 / RMS 7248.66 without a core stop. Bounded read-ahead is not needed. | [Compatibility.md](Compatibility.md) §10.11, [KnownIssues.md](KnownIssues.md) "Physical optical drives", issue #8 reporter comment 2026-11-25 |
| **VID-22** | P3 | High-refresh frame interpolation: `FrameInterpolator` blends the two most recent completed VDL frames through the existing 15-bit direct-color path and returns the exact endpoint frames. The Settings > Video toggle requires a fixed rate above 60 Hz and is disabled with VRR. On the RTX 4070 / 164 Hz host, Road Rash held 59.4-60.4 fps while presentation measured 148-167 Hz on OpenGL, 132 Hz on Vulkan, and 83 Hz on Direct3D 11, with `audio ... u0 d0` and ~3 ms input-to-submit latency; the toggle-off run presented at 167 Hz without interpolation. A 36,000-frame CLI run kept the current baseline `0x8929E80A` / PC `0x0006826C`, two 600-frame runs matched at `0x76175DC5` / PC `0x00001BD0`, and the suite reports 2,627/2,627. | `FrameInterpolator`, `FrameInterpolatorTests`, `VdlFrameMailboxTests`, [Performance.md](Performance.md) §8.9, [KnownIssues.md](KnownIssues.md) "High-refresh interpolation", [TestCorpus.md](TestCorpus.md) 1.1cv |
| **UX-33** | P3 | Patterned GPU void bars: `VoidPattern` moved to `FiveDo.Video` and carried in `RendererSettings`; OpenGL (fullscreen `FragmentVoidPattern` pass), Direct3D 11 (`VoidPattern.frag` pass), and Vulkan (`VoidPattern.frag` push-constant pass) render Solid, Checker, Grid, Scanline, FourDO, Bumps, and Metal with the same logical tile size and accent color. Checker and FourDO were verified on OpenGL at 1612x986; Checker was verified on Direct3D 11 and Vulkan at 1590x697; Solid mode keeps the configured base color. The pattern is presentation-only and the settings round-trip through `RendererSettings`. | `VoidPattern` (video model), `RendererSettings.VoidPattern`, `Shaders.FragmentVoidPattern`, `VoidPattern.frag`, `VoidPatternTests`, `VoidBrushTests`, `Direct3D11ShaderTests`, `VulkanShaderTests`, [TestCorpus.md](TestCorpus.md) 1.1cw, [Video.md](Video.md) "Void patterns" |
| **SYS-25** | P3 | Live CPU-clock changes: `FiveDoMachine.SetArmClock` updates `Tuning`, `Quartz`, `Madam`, `Cdrom`, and `Clio` without recreating the machine, and the desktop settings path applies the clock at the next frame boundary. Six `LiveClockTests` prove a live switch matches a clock-override of the same pre-switch state, a post-switch state round-trip is deterministic, stock-speed runs are unchanged, and every component clock follows the machine. | `FiveDoMachine.SetArmClock`, `Clio.SetArmClock`, `LiveClockTests`, [TestCorpus.md](TestCorpus.md) 1.1cw |
| **SYS-23** | P1 | Windows DirectInput/generic-HID gamepad physical validation. Found and fixed three real defects: `c_dfDIJoystick2` is not exported by `dinput8.dll`, so the DirectInput source never initialized and only the XInput fallback ran; the HID axes report 0-65535 while the translator assumed -10000..10000; and the pad uses the PlayStation axis/button order instead of the classic Xbox order. The source now builds a managed DIDATAFORMAT with optional axes/POV/buttons, sets `DIPROP_RANGE` to -10000..10000, detects the layout from the rest positions, and maps the Sony button order (Square/Cross/Circle/Triangle, Create/Options, L3/R3). A USB DualSense (`VID_054C&PID_0CE6`) was detected (`connected=1`, `layout=PlayStation`); face buttons mapped to South/East/North/West, Create/Options to Select/Start, L3/R3 to LeftStick/RightStick, both sticks, D-pad Up/Down, and analog L2/R2 all mapped. XInput remains the fallback. | `DirectInputGamepadSource`, `DirectInputDataFormatTests`, `DirectInputAxisMappingTests`, `DirectInputStateTranslatorTests`; [TestCorpus.md](TestCorpus.md) 1.1dd; [Configuration.md](Configuration.md) §3.1; [KnownIssues.md](KnownIssues.md) "Windows gamepads" |
| **UX-38** | P3 | MP4 video recording: `Mp4Recorder` streams presented BGRA frames to H.264 and the DSP/CD mix to a WAV tee, then muxes H.264/AAC with `+faststart`; Low/Medium/High quality presets, desktop **File > Record MP4...**, CLI `--record-mp4`/`--record-quality`, `mp4Path`/`mp4Frames`, pause/FF/rewind handling, and external FFmpeg detection (`FIVEDO_FFMPEG`, apphost, PATH). Windows desktop (17.601 s) and CLI, Linux CLI, and macOS CLI (60.06 s) produced H.264/AAC files at 60000/1001 with non-silent audio; Linux Low/Medium/High sizes were 1.72/2.97/5.19 MB, and a UI-automation pass saved the desktop MP4 quality selector as High. | `Mp4Recorder`, `Mp4RecorderTests`, [TestCorpus.md](TestCorpus.md) 1.1cx, [Compatibility.md](Compatibility.md) §10.14, [KnownIssues.md](KnownIssues.md) "MP4 video recording" |

`UX-16` unsigned scaffolding is also complete: the Windows Inno Setup installer with
`.iso`/`.cue`/`.chd`/`.bin`/`.m3u` associations, the Linux `.deb`/`.rpm` with desktop and
MIME entries, and the macOS `.app`/`.dmg`/`.pkg` are built on native CI runners. Signing
and notarization remain blocked; see the active plan §4.

The requested 4DO parity order (`UX-09` → `SYS-21` → `SYS-23`) is complete in code
(2026-11-13) and hardware (2026-11-28). `UX-09` shipped, `SYS-21` closed with the
physical CD-R boot, and `SYS-23` closed with the physical DirectInput pad validation.

## 13. Platform workstreams (2026-11-16/17)

**Linux workstream (2026-11-16).** A bare-metal Linux Mint 22.3 host removed the hardware
blocker that kept Linux at preview/best-effort: Intel Core i7-3615QM, Intel HD 4000 (Ivy
Bridge), Mesa 25.2.8 with hardware OpenGL 4.2 (crocus) and Vulkan 1.2 (`hasvk`), a live
Cinnamon/X11 session at 1920x1080, and HDA Intel PCH audio. `PLAT-02` (hardware GL 4.2
probe), `PLAT-08A` (X11 surface, device ranking, and Linux shell child surface), `PLAT-12`
(D-Bus screen-saver inhibitor), `PLAT-13` (the OpenAL PipeWire exit segfault found during
the `PLAT-12` pass), `PLAT-11` (the evdev ioctl fix validated with a virtual pad), `AUD-02`
(600 s real-device soak with 0 drops/underruns), and `PLAT-10` (full acceptance pass,
including the 1x1 screenshot fix) are done. The Linux workstream has no remaining §3 items;
GLES 3.1/Tier B timing stays in `PLAT-06`. `hasvk` reports "Ivy Bridge Vulkan support is
incomplete", so this host is the legacy/integrated validation target, not the primary
Vulkan reference. CI `Xvfb` smokes run `llvmpipe` without a swapchain and are not GPU
evidence.

**macOS full-support workstream (2026-11-17).** A rented NoMac Apple M5 Pro (Virtual,
macOS 26.6.2, arm64) unblocked macOS GPU work. The first pass validated the offscreen
Vulkan/MoltenVK presenter (all eight filters, a 60 fps packaged Wolfenstein session, and
2,394/2,394 tests) and removed the external .NET 8 build requirement. Full support is
defined as: a native Metal/MoltenVK surface with no per-frame readback; a packaged GPU
runtime or actionable first-run guidance; working macOS audio live-switch; Retina/DPI;
physical gamepad detection; and a signed/notarized DMG. Intel macOS is out of scope
(dropped in 1.12.0), so the target is Apple Silicon only. `PLAT-15` (GPU runtime
packaging), `PLAT-16` (audio live-switch), and `PLAT-18` (NoMac release gate) are done;
`PLAT-14` (native surface), `PLAT-17` (Retina/DPI), and `PLAT-05` (physical controller)
remain in the active plan. Credentials and start/stop commands are in the gitignored
`AGENTS.local.md`; stop the Mac after each run to end billing. Signing and notarization
(`UX-16`) are intentionally out of scope for this release by owner decision; the DMG
remains unsigned.

## 14. Release history (v1.9.1 - v1.21.0)

- **v1.21.0 (2026-11-28):** feature release - desktop lobby netplay in **Netplay >
  Host/Join Session** with room codes, automatic punching/relay fallback, forced relay or
  direct-only transport, room close on stop, and reconnect; malformed lobby-data and
  room-close-timeout hardening; suite 2,694/2,694. Published 17 assets in run
  <https://github.com/purelogiccode/5DO/actions/runs/46115932046>; both checksum manifests
  verify with 0 mismatches, and the published win-x64 bundle reports 1.21.0, passes
  `selftest`/frontend smoke, and completes a 600-frame lobby join at hash `820256197`.
- **v1.20.0 (2026-11-28):** feature release - emulator-agnostic VPS lobby prototype
  (ASP.NET Core 11 room service, WebSocket signaling, TCP control relay, UDP punch/relay,
  CLI `--lobby`, and `FiveDo.LobbyProbe`), 11 lobby tests, suite 2,688/2,688. Published 17
  assets in run <https://github.com/purelogiccode/5DO/actions/runs/46108633103>; both
  checksum manifests verify with 0 mismatches, and the published win-x64 bundle reports
  1.20.0, passes `selftest`/frontend smoke, and reproduces the 600-frame hash.
- **v1.19.0 (2026-11-27):** feature release - direct-IP two-player netplay with TCP
  compressed-state transfer, UDP delay-based lockstep, reconnect from the host's current
  state, desktop **Netplay > Host/Join Session**, the `5do netplay host|join` CLI, and the
  `BeforeFrame` session step. Suite 2,677/2,677. Published 17 assets in run
  <https://github.com/purelogiccode/5DO/actions/runs/45960321450>; both checksum manifests
  verify with 0 mismatches, and the published win-x64 bundle reproduces the netplay and
  frontend smokes.
- **v1.18.1 (2026-11-26):** patch release - one-click FFmpeg installation for MP4
  recording (Configuration > Install FFmpeg, missing-FFmpeg prompt, and
  `5do ffmpeg install`) with pinned SHA-256 verification. Suite 2,651/2,651. Published
  17 assets in run <https://github.com/purelogiccode/5DO/actions/runs/45916148140>;
  both checksum manifests verify with 0 mismatches.
- **v1.18.0 (2026-11-26):** feature release - read-only Alcohol MDS/MDX and CloneCD
  CCD/IMG/SUB images, optional FFmpeg H.264/AAC MP4 recording with quality presets,
  high-refresh frame interpolation, patterned GPU void bars, live CPU-clock changes, and
  the GPL-2.0 4DO database record. The pre-release review fixed MDS/CCD relative
  paths/pregaps/split volumes/cache identity, MP4 frame-skip/cleanup/atomic mux/aspect
  handling, the Vulkan void flip, the OpenGL program leak, interpolation invalidation,
  and live-clock rewind/accumulator scaling; suite 2,644/2,644. Published 17 assets in
  run <https://github.com/purelogiccode/5DO/actions/runs/45855166556>; both checksum
  manifests verify with 0 mismatches.
- **v1.17.1 (2026-11-25):** bug-fix release - malformed ZIP central-directory failures
  are translated to `DiscImageException` and listed as library errors (#70180);
  unobserved `OpenGL FBO` compositor failures fall back to the CPU presenter without a
  bug report (#70015, #70377); stop waits five seconds and reports once (#70299,
  #70300). Linux releases publish `SHA256SUMS` only; GPG signatures/keyring removed.
  Avalonia 12.2.0, CHDSharp 1.7.2, Meziantou.Analyzer 3.0.342, mkdocs-material 9.8.2.
  Suite 2,602/2,602; five-target bundle check (Windows/Linux x64+arm64 and macOS arm64)
  produced identical Wolfenstein 3D 600-frame hash `0x110E7DC5`, PC `366944`, and PNG
  SHA-256. Release run recorded in `docs/Status.md`.
- **v1.17.0 (2026-11-22):** autosave and archive-container release - UX-37 adds a
  rolling `states/autosave/` copy written on pause, clean exit, and a 1-60 minute
  interval, restored at startup only when the disc game ID and effective BIOS MD5
  match; SYS-27 opens one ISO/BIN or CUE+BIN set directly from ZIP/7z through
  SharpCompress. Windows desktop acceptance: 792 on clean exit, restored 792, continued
  to 1532, disabled mode left the file unchanged, disc/BIOS mismatches refused, and the
  60-second interval wrote 3655. Theme Park extracted, zipped ISO, and 7z CUE+BIN all
  produced frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256. Suite
  2,595/2,595. Release run <https://github.com/purelogiccode/5DO/actions/runs/44982714233>.
- **SYS-27 (2026-11-21, post-1.16.1):** ZIP/7z disc containers - `ArchiveDiscImage`
  opens one ISO/BIN or one CUE+BIN set directly from a ZIP or 7z entry through
  SharpCompress, with in-memory decompression, relative CUE paths, and clear refusal of
  CHD/CDI/NRG, encrypted, and multi-volume archives. Wired through `DiscImageFactory`,
  the library, drag/drop, recent discs, the playlist editor, file pickers, and every CLI
  disc command. Theme Park extracted, zipped ISO, and 7z CUE+BIN all produced the
  600-frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256. Suite
  2,595/2,595.
- **UX-37 (2026-11-21, post-1.16.1):** rolling autosave and auto-resume - a dedicated
  `states/autosave/` copy is written on pause, clean exit, and a configurable 1-60 minute
  interval; startup restores it only when the disc game ID and effective BIOS MD5 match,
  and manual slots are never touched. `AutoSaveEnabled`/`AutoResumeEnabled` are separate,
  hardcore mode suppresses both, and **Emulation > Resume/Delete Autosave** expose the
  file on demand. Windows desktop acceptance: clean exit frame 792, relaunch restored
  792 and continued to 1532, disabled mode left the file unchanged, disc/BIOS mismatches
  were refused, and a 60-second interval wrote frame 3655. Suite 2,586/2,586.
- **v1.16.1 (2026-11-21):** optical verification and CD-DA diagnostics patch - adds
  `disc audio` for extracting Red Book tracks to WAV from an image or a host drive,
  makes `disc verify` print progress and honor mixed-mode track totals, and records the
  1,366-CHD/496-title optical sweep, 26-case BIOS matrix, issue #8 physical CD-R hash
  match, and the Red Book audio-CD hardware pass (six tracks; track 1 peak 31659, RMS
  7248.66). All 672 Redump 3DO cue sheets are single-track `MODE1/2352`, so no retail
  3DO game has a CD-DA track. Suite 2,579/2,579; release run
  <https://github.com/purelogiccode/5DO/actions/runs/44962202917>.
- **v1.16.0 (2026-11-21):** physical CD-DA and disc read-error release -
  `PhysicalDiscSource` exposes the host drive TOC through `ITrackedDiscSource`, raw
  Red Book frames use `IOCTL_CDROM_RAW_READ`/`CDROMREADAUDIO`, and mixed-mode CD-DA end
  addressing follows the physical track table. A failed host sector read (issue #8's CRC
  error at sector 103777) is zero-filled, reported as MEI receive-ECC, and logged while
  the transfer continues; screenshot and save-slot thumbnail writes are guarded.
  Suite 2,576/2,576; release run
  <https://github.com/purelogiccode/5DO/actions/runs/44917920441>. The hardware CD-DA
  check was completed under 1.16.1 with the reporter's Red Book audio CD (six audio
  tracks; track 1 peak 31659, RMS 7248.66).
- **v1.15.0 (2026-11-21):** Steam Deck, Arcade CRT, and optical-drive release - the
  welcome guide detects Deck/SteamOS/gamescope and uses a 960x680 layout with the BIOS
  folder, Scan, and Open Folder; `ArcadeCrt` adds thick scanlines, an RGB triad mask,
  phosphor fringing, warm halation, and a heavier vignette on OpenGL/GLES, Vulkan,
  Direct3D 11, and the software fallback; Windows physical optical drives are found
  through `IOCTL_STORAGE_CHECK_VERIFY2` and `\\.\CdRomN` when the 3DO filesystem is not
  mountable (issue #8, CD-R boot closes SYS-21); JIT soft resets keep their reset state,
  and one active joypad with inactive `None` ports uses the legacy 16-byte PBUS packet.
  Suite 2,561/2,561; release run
  <https://github.com/purelogiccode/5DO/actions/runs/44905930950>. The published x64
  AppImage updated from 1.14.2 with 52,845,048 fetched bytes and matched the 1.15.0
  `SHA256SUMS.txt` hash.
- **v1.14.2 (2026-11-21):** packaging and diagnostics bug-fix release - Windows bundles
  ship the app-local MSVC runtime OpenAL Soft needs, AppImage update metadata uses
  `gh-releases-zsync` with a versioned `.zsync` target, cover-catalog HTTP failures fall
  back to the cached catalog, and expected state/experimental/deployment conditions no
  longer file bug reports. Suite 2,535/2,535; release run
  <https://github.com/purelogiccode/5DO/actions/runs/44861080545>.
- **v1.14.1 (2026-11-20):** deep-review bug-fix release - CHD Mode 2 native track
  sectors, stale crop dimensions, atomic persistence, malformed cache/settings recovery,
  state/CD validation, and shutdown/device-loss hardening; suite 2,534/2,534.
- **v1.14.0 (2026-11-20):** high-resolution and input fix release — `--high-res` is
  presentation-only (native guest, exact 2x VDLP upscale), the OpenGL 480-line upload
  uses `RG32UI`, retail ALG Gamegun titles keep a joypad on port 1, Demolition Man starts
  with the pad and connects the gun with F1, full-checksum database input lookup works,
  and the legacy gun-only override migration runs once. P pauses, Space toggles
  fast-forward, and Alt+Enter toggles fullscreen. Suite 2,475/2,475.
- **v1.13.2 (2026-11-19):** bug-fix release — `SYS-26` makes movie verification use the
  recorded emulated frame span and resolves the disc/BIOS, `UX-36` turns a partial
  extraction into a "5DO cannot start" message instead of a Skia crash, and CHDSharp
  1.7.1 refreshes the lock files. Suite 2,449/2,449.
- **v1.13.1 (2026-11-18):** naming and documentation update — the RPM, AppImage, and
  Flatpak assets carry the version and `linux` in their names, the `.deb` keeps the
  Debian convention, and every release page opens with a per-platform download table;
  `jb inspectcode` is clean.
- **v1.13.0 (2026-11-18):** native macOS Metal surface, the four Phoenix/4DO presentation
  options (audio channel swap, named void patterns, GPU void color, and the
  emulation-health badge), and the signed Linux release chain (keyring, signed
  `SHA256SUMS-linux.txt`, and a detached `.asc` per artifact); suite 2,439/2,439.
- **v1.12.0 (2026-11-17):** macOS GPU presentation — arm64 Vulkan/MoltenVK presenter, all
  eight filters, 2,394 tests, packaged DMG, and a .NET 8-free build; macOS full-support
  backlog tracked as `PLAT-14`..`PLAT-18`.
- **v1.11.0:** Linux validation and stability — hardware OpenGL/Vulkan X11, 600 s
  real-device audio, evdev gamepads, display sleep, full acceptance, true 2x CEL, and the
  Linux gamepad/exit/screenshot fixes; six framework-dependent bundles (macOS as DMG) with
  `SHA256SUMS.txt`.
- **v1.10.2:** CDI/NRG disc images and the Windows OpenAL runtime fix.
- **v1.10.1:** RetroAchievements save-state hit persistence, the `FiveDo` apphost rename,
  deferred/ReadyToRun startup, the fullscreen pause/Escape flow, and the localized loading
  overlay.
- **v1.10.0:** managed rcheevos engine, 3DO hashing, durable offline unlocks, hardcore
  rules, leaderboards, rich presence, OSD notifications, and the achievement window.
- **v1.9.1:** nine UI catalogs, reversible locale switching, two-step Escape, metadata,
  optical-drive boot, DirectInput gamepads, auto-crop, display-sleep inhibition, Lua input
  scripting, input timeline, and 4DO state interop.

The v1.12.0 release page is
<https://github.com/purelogiccode/5DO/releases/tag/v1.12.0>; the v1.11.0 evidence remains at
<https://github.com/purelogiccode/5DO/releases/tag/v1.11.0>.

## 15. Plan rewrites and retirements

| Date | Rewrite | Effect |
|---|---|---|
| 2026-11-08 | Feasibility revision | Cut 49 open IDs and eight gates to nine release-blocking entries; replaced the full differential with the 414-title unique corpus. |
| 2026-11-09 | Merge | Folded the active plan into the consolidated plan; this archive became the evidence and completed-log store. |
| 2026-11-17 | Missing-features rewrite | The active plan now lists missing work only. The completed baseline, results table, 37 completed backlog rows, stable-ID index, platform workstreams, and release history moved here. Open at rewrite: `PLAT-05`, `PLAT-06`, `PLAT-14`, `PLAT-17`, `REL-04`..`REL-10`, `SYS-21`, `SYS-23`, `UX-33`, `SYS-25`. |
| 2026-11-25 | Partial-delivery split | Completed sub-features of the still-open IDs moved to §17; the active plan now states only the remaining work. No open ID was closed. |
| 2026-11-25 | REL-13/REL-12 closure | Retained the FreeDO modified GNU LGPL, resolved the 4DO database as GPL-2.0, and completed the post-decision claims sweep. Open items dropped from 21 to 19. |
| 2026-11-26 | SYS-28 closure | The issue #8 re-burn and Red Book audio-CD evidence closed the physical-disc stall verification. Open items dropped from 19 to 18. |
| 2026-11-26 | VID-22 completion and PLAT-19 upstream block | High-refresh frame interpolation shipped with a >60 Hz/VRR-gated toggle, three-backend presentation evidence, and unchanged core hashes; the active plan now tracks 16 items. Native Wayland Vulkan moved to §4 because Avalonia has no officially supported Wayland backend yet. |
| 2026-11-26 | UX-33/SYS-25 completion | Patterned void bars now render on OpenGL, Direct3D 11, and Vulkan; live CPU-clock changes apply at the next frame boundary after the six-test determinism probe. The active plan now tracks 14 items. |
| 2026-11-26 | UX-38 completion | MP4 recording with Low/Medium/High quality is validated on Windows desktop/CLI, Linux CLI, and macOS CLI with 60.06 s H.264/AAC files and non-silent audio. The active plan now tracks 13 items. |
| 2026-11-26 | FFmpeg installer | Added the pinned, SHA-256-verified FFmpeg downloader, desktop prompt/menu, and `5do ffmpeg install`; the suite now has 2,651 tests. |
| 2026-11-26 | NET-01 loopback probe | Delay-based lockstep over UDP loopback kept two independent machines in sync for 36,000 frames with 0 desyncs, 0 host/join/reference checkpoint mismatches, and about 16.8 KB/s; 50 ms one-way latency and every-third-packet loss also passed. TCP state sync, reconnect, CLI host/join, the desktop dialog, and 26 netplay tests complete NET-01; desktop host and join were each validated against a CLI peer, and an optional session token/two-window physical smoke remains post-release hardening. |

## 16. ARM64 validation workstream (2026-11-19)

Two Azure ARM64 hosts closed the "arm64 hardware" evidence gap for Linux and Windows.
Access details are in the gitignored `AGENTS.local.md`; both VMs are deallocated when not
testing.

**Linux arm64.** `Standard_D2ps_v6` (Neoverse-N2, 2 vCPU / 8 GB), Ubuntu 24.04.5, no GPU.
The published `5do-1.13.1-linux-arm64.tar.gz` verified against `SHA256SUMS.txt` and ran
the full suite **2,439/2,439**, the CLI gate, a 3,000-frame boot with hash `0xAD4F370C`
and PC `0x0007AEF8` matching Windows x64, audio capture, the Road Rash autopilot, and the
AppImage, `.deb`, `.rpm`, and Flatpak packages. Vulkan runs on lavapipe (52.0 fps
offscreen, 30.8 fps windowed); the llvmpipe OpenGL probe still times out, and the auto
backend needs `--gl-backend software` or `vulkan`. Evidence:
[Compatibility.md](Compatibility.md) §10.5.

**Windows arm64.** `Standard_D2ps_v6` (Cobalt 100, 2 vCPU / 8 GB), Windows 11 Pro 25H2
build 26200, no GPU or audio endpoint. The published `5do-1.13.1-win-arm64.zip` verified
against `SHA256SUMS.txt`, every apphost and native DLL is an ARM64 PE, and the suite is
**2,439/2,439**. The same 600/3,000-frame hashes and the 20,000-frame autopilot hash
`0x898FAD6E` match Windows x64 and Linux arm64 exactly. The desktop renders through
ANGLE/GL ES 3.0 at 61.5 fps and covers fullscreen; `--gl-probe` and `--d3d-probe` pass
while `--vk-probe` reports `ErrorIncompatibleDriver`. Evidence:
[Compatibility.md](Compatibility.md) §10.6.

This workstream advanced `REL-07` (the aarch64 AppImage ran on hardware through FUSE and
`--appimage-extract-and-run`) and `REL-09` (the aarch64 Flatpak installed with its 26.08
runtime and ran the CLI selftest, frontend smoke, and game), and produced two new backlog
rows: `SYS-26` (movie verification stops one frame early on every platform) and `REL-11`
(the Windows bundles need the MSVC runtime for the bundled OpenAL). `SYS-26` was fixed the
same day and is recorded in §12; the partial-extraction crash reported in #69923/#69924
was closed by `UX-36` (startup preflight, §12). The NoMac M5 Pro VM reports
`kern.hv_support=0`, so it cannot host accelerated Linux or Windows guests; the ARM64
Azure VMs remain the practical targets for those platforms.

## 17. Partial deliveries moved from the active plan (2026-11-25)

> **Added 2026-11-25.** The active plan now lists only the remaining work for each open
> ID. The completed portions below were moved here so the backlog no longer repeats
> shipped features. `REL-12`, `SYS-28`, and `SYS-23` were completed and moved to §12;
> `REL-13` was resolved in §12 without a partial-delivery row. Each remaining ID stays
> open in
> [ImplementationPlan.md](ImplementationPlan.md) until its remaining `Done when`
> condition is satisfied.

| ID | Completed portion moved from the active plan | Evidence |
|---|---|---|
| **REL-14** | The RetroAchievements client path, hardcore rules, and approval switch are implemented; external approval, the switch flip, and a live hardcore award remain. | `src/FiveDo.Achievements/RetroAchievementsCompliance.cs`; [RetroAchievementsCompliance.md](RetroAchievementsCompliance.md); [RetroAchievements.md](RetroAchievements.md) |
| **PLAT-17** | Windowed, live resize, fullscreen, the 320x240 capture, and 4K offscreen output are validated at 1x on the NoMac host (2026-11-18). | [Compatibility.md](Compatibility.md) §10.4; [Performance.md](Performance.md) §8.8; [TestCorpus.md](TestCorpus.md) 1.1ct |
| **PLAT-05** | `MacOsGamepadSource` (IOKit HID), `MacOsHidGamepadMapper`, and the 21 mapping/profile tests are complete. | `MacOsGamepadSource`, `MacOsHidGamepadMapper`; `MacOsGamepadMapperTests`; [Status.md](Status.md) 2026-11-10 entry |
| **PLAT-06** | DPI math for 100/125/150/200% (unit tests; live OS-scaling remains best-effort), GLES 3.0 through ANGLE, 4K WGL, and the 2026-11-13 presentation-matrix refresh are recorded. | [Performance.md](Performance.md) §8.8; [Compatibility.md](Compatibility.md) §10.3/§10.6 |
| **REL-08** | The AUR `5do-bin` PKGBUILD, desktop entry, MIME XML, AppStream metainfo, and both icons ship and are packaged/verified. | `packaging/linux/aur/`; [LinuxDistribution.md](LinuxDistribution.md) §8.1 |
| **REL-09** | `build-flatpak.sh` and the manifest build x64/arm64 bundles; the arm64 Flatpak installed with its 26.08 runtime and passed the CLI selftest, frontend smoke, and Theme Park at 59.9 fps; CI runs the sandboxed selftest. | [Compatibility.md](Compatibility.md) §10.5; `packaging/linux/build-flatpak.sh`; `.github/workflows/linux-packages.yml` |
| **REL-10** | The Deck/gamescope first-run layout, BIOS offer, Scan/Open Folder, controller layout, and Desktop Mode/non-Steam documentation are complete (2026-11-21). | `DeckModeTests`; [Installation.md](Installation.md); [Status.md](Status.md) 2026-11-21 entry |
| **VID-20** | The opt-in `--true-2x` path, independent 480-line CEL fields, the host gate removal, and the OpenGL 480-line line-parameter upload fix are complete (VID-19); Jurassic Park Interactive and Family Feud are the validated references. | [TestCorpus.md](TestCorpus.md) 1.1cl; [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1; [Status.md](Status.md) 2026-11-16 entry |
| **SYS-29** | Read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB readers: `MdsDiscImage`/`CcdDiscImage`, `DiscImageFactory`/library/CLI wiring, per-source prepared-CUE cache, synthetic single-track and mixed-mode data/audio tests, malformed-input cases, and a real MDS v2 compressed-fixture smoke. | `MdsDiscImage.cs`, `CcdDiscImage.cs`, `DiscPreparationCache.cs`, `MdsCcdDiscImageTests`, [TestCorpus.md](TestCorpus.md) 1.1cu, [KnownIssues.md](KnownIssues.md) "Alcohol MDS and CloneCD CCD containers" |
| **NET-01** | Direct-IP two-player netplay: TCP handshake/compressed state transfer, UDP delay-based lockstep, reconnect, CLI `netplay host|join`, desktop **Netplay** menu/dialog, port/input-delay settings, and 26 tests. Desktop host and join were each validated against a CLI peer with matching frame/audio hashes; the 36,000-frame CLI run matches the single-machine reference. | [NetplayProbe.md](NetplayProbe.md); [UserGuide.md](UserGuide.md#netplay-direct-ip); [CliReference.md](CliReference.md#12c-netplay); [TestCorpus.md](TestCorpus.md) 1.1da |

## 18. v1.22.0 re-baseline and reference audit (2026-12-10)

> **Added 2026-12-10.** The active plan was re-baselined so that
> [ImplementationPlan.md](ImplementationPlan.md) contains only missing work. The
> completed v1.22.0 baseline, the 4DO/FreeDO/opera-libretro feature audit, and the
> completed portions of the new partial IDs are recorded here.

### 18.1 Completed baseline retained

The v1.22.0 release is the current baseline:

- **Compatibility:** 414 unique titles soaked at 30,000 frames (60,000 for known-slow
  titles), 378-title beyond-title matrix, 375 playable, 0 `Behind`, 0 `Regression`.
- **Desktop:** Avalonia shell with a paged library, covers, favorites, playtime,
  metadata cache, BIOS/NVRAM managers, ten save slots with thumbnails, rolling
  autosave/auto-resume, rewind/fast-forward/run-ahead, cheats, TAS movies/timelines,
  screenshots/gallery/GIF/WAV/MP4, eight-player PBUS devices, RetroAchievements,
  direct-IP and lobby netplay, per-game profiles, and nine UI locales.
- **Core:** ARM60 interpreter plus experimental JIT, CLIO, MADAM/CEL, VDLP, SPORT, DSP,
  XBUS, CD-ROM, NVRAM, Quartz state v4, exact NTSC/PAL timing, CHD/CDI/NRG/MDS/CCD and
  ZIP/7z containers, physical optical drives, and CD-DA.
- **Release:** five self-contained bundles, Linux `.deb`/`.rpm`/AppImage/Flatpak, AUR
  PKGBUILD, unsigned Inno Setup installer scaffold, and SHA-256 manifests.
- **v1.21.3/v1.22.0 fixes:** OpenGL context-loss recovery, Opera grouping-slash names,
  fully filled directory blocks, duplicate names, deleted records, VRR source pacing,
  paged/cache-first library, welcome-guide BIOS folder crash, and cover-cache clear.

Completed IDs and detailed evidence remain in §10–§17.

### 18.2 Reference audit findings

The 2026-12-10 audit checked the four requested reference trees plus the product
benchmarks:

| Reference | Finding |
|---|---|
| `References/4DO-master` | 4DO 1.3.2.4 (.NET 4.0/WinForms, FreeDOCore). All user-facing behavior is covered by 5DO or intentionally not adopted (health light, legacy plugins, global keyboard hook, TopMost fullscreen, raw unversioned states). Remaining small gaps: direct gamepad hotkeys, optional auto-load last manual slot, window snap, Set All/Clear All. |
| `References/fourdo-code-r389-trunk` | **Byte-identical to 4DO-master**: 492 extracted files with the same SHA-256; both are 4DO 1.3.2.4. It is not a separate historical snapshot and should not get its own regression track. |
| `References/freedo-master` | Static core (`libfreedo.a`) with no shell. The sibling Qt frontend is minimal: no save-state UI, cheats, CD-DA/CUE/multi-track, mouse/lightgun, region/PAL, or CLI. 5DO far exceeds it. |
| `References/opera-libretro-master` | 18 core options, all covered by 5DO (BIOS/font, overclock, memory capacity, random seed, CD speed, NTSC/PAL1/PAL2, VDLP formats/bypass CLUT, 2x HiRes, matrix engine, SWI HLE, threaded DSP, NVRAM storage/version, active devices, crosshair, KPRINT). The only behavior not modeled is the ODE virtual-disc guest file API (`SYS-31`). |
| `References/RMG-master`, `References/rpcs3-0.0.43` | UX benchmarks only: input-profile database, patch manager, compatibility surfaces, auto-updater. No code copied. |

Consequences recorded in the active plan:

- The 4DO r389 row in §7 is now marked as a duplicate and removed from the
  regression-comparison budget.
- The 4DO fix table is not treated as authoritative: `FIX_BIT_TIMING_2` is assigned but
  never tested, and `FIX_BIT_TIMING_4`/`7` are never assigned in this snapshot.
- The new product backlog (`UX-39`–`UX-50`, `NET-03`, `SYS-30`, `SYS-31`, `REL-15`) was
  created from the audit and the desktop gap analysis.

### 18.3 Completed portions of new partial IDs

| ID | Completed portion moved from the active plan | Evidence |
|---|---|---|
| **UX-39** | Library scan/dedupe/cache, covers, favorites, playtime/last played, offline metadata overlay, external metadata client/cache, manual media, and the 30+100 paged grid. | `GameLibraryScanner`, `LibraryState`, `CoverService`, `MetadataCatalogClient`; [UserGuide.md](UserGuide.md) §library; [Metadata.md](Metadata.md) |
| **UX-40** | Per-game profiles, 4DO database metadata, compatibility JSON and playability ledger, automatic fix mode, and the game-ID lookup. | `GameProfile`, `GameCompatibility`, `docs/data/compatibility.json`, `docs/data/playability-grades.csv`; [FixParity.md](FixParity.md) |
| **UX-41** | Eight-player keyboard/gamepad profile, rebind editor, controller preview, hotkey router, quick-menu chord, DirectInput/XInput/evdev/IOKit backends, and pointer/lightgun calibration. | `InputProfile`, `HotkeyRouter`, `InputBindingsWindow`, `PlatformGamepadBackend`; [UserGuide.md](UserGuide.md) §input |
| **UX-42** | rcheevos-compatible engine, RA client, game identification, hardcore rules, offline unlock queue, save-state progress, leaderboards, rich presence, OSD, and the achievements window. | [RetroAchievements.md](RetroAchievements.md) §5; `RetroAchievements*Tests` |
| **UX-44** | Deck/gamescope first-run layout, larger welcome controls, and the Select+Start quick menu. | `DeckMode`, `GamepadMenuChord`; [Installation.md](Installation.md) §Steam Deck |
| **UX-45** | Resizable window, fullscreen, integer scaling, aspect presets, and display-sleep inhibit. | `MainWindow`, `AppSettings`; [UserGuide.md](UserGuide.md) §display |
| **UX-46** | Ten configurable slots, PNG thumbnails, sidecar metadata, rolling autosave/auto-resume, and 4DO state import/export. | `SaveStateSlotManager`, `AutoSaveManager`, `FourDoStateConverter`; [SaveStates.md](SaveStates.md) |
| **UX-49** | PNG screenshots, sidecars, native companion image, gallery filters/open/export/compare/delete, GIF, WAV, and MP4. | `ScreenshotLibrary`, `ScreenshotGalleryWindow`, `Mp4Recorder`; [UserGuide.md](UserGuide.md) §screenshots |
| **NET-02** | Lobby server/client, room codes, WebSocket signaling, TCP/UDP relay, punch/fallback, rate limits, desktop/CLI lobby, and the headless probe. | [Lobby.md](Lobby.md); `GameLobby`; `FiveDo.LobbyProbe` |
| **NET-03** | Lobby, control channel, metrics, and desktop/CLI session dialogs. | `LobbyNetplaySession`, `NetplayWindow`; [Lobby.md](Lobby.md) |
| **REL-15** | Startup update check, release feed parsing, cache, update dialog, and release-page browser launch. | `UpdateChecker`, `UpdateAvailableWindow`, `UpdateLauncher`; [Privacy.md](Privacy.md) §update checks |
| **VID-20** | Opt-in true-2x path, independent 480-line fields, host gate removal, and the OpenGL 480-line upload fix (VID-19). | [HighResolutionCelResearch.md](HighResolutionCelResearch.md) §1; [TestCorpus.md](TestCorpus.md) 1.1cl |
| **SYS-29** | MDS/MDX and CCD/IMG/SUB readers, factory/library/CLI wiring, synthetic/malformed tests, and a real MDS v2 smoke. | `MdsDiscImage`, `CcdDiscImage`, `MdsCcdDiscImageTests`; [TestCorpus.md](TestCorpus.md) 1.1cu |
| **TEST-09** | 414 unique titles at 30,000 frames (60,000 for known-slow), one reduced 10,000-frame Policenauts run, per-title hashes/screenshots, and the resumable runner. | `docs/data/unique-soak.csv`; [RenderCapabilities.md](RenderCapabilities.md); [Status.md](Status.md) 2026-11-29 |

## 19. Product backlog completed sub-features (2026-12-10 onward)

> **Added 2026-12-10.** When a shipped sub-feature of a partial `UX`/`NET`/`SYS` row no
> longer appears in the active plan, record it here. The active row keeps only the
> remaining work.

| ID | Completed sub-feature | Evidence |
|---|---|---|
| **REL-09** | Self-hosted Flatpak repository and sandbox diagnostics: `build-flatpak-repo.sh` exports a static OSTree repository, `.flatpakrepo`/`.flatpakref` descriptors, and a hosting README, with optional GPG signing. `5do-cli doctor` reports the Flatpak sandbox permissions and display-sleep backend, CI validates the repository, sandbox permissions, `selftest`, and `doctor --json`, and the Flatpak builds a native `5do-display-inhibit` libdbus helper. Physical gamepad/audio acceptance remains hardware-dependent. | `build-flatpak-repo.sh`, `display-sleep-inhibit.c`, `LinuxDisplaySleepBackend`, `DoctorReport.ProbeSandbox`/`ProbeDisplaySleep`, `linux-packages.yml`; `DoctorReportTests`; [LinuxDistribution.md](LinuxDistribution.md) §5.3, [Installation.md](Installation.md); suite 3,013/3,013 |
| **NET-02** | Reconnect finish race: a normal bye now marks the remote as completed instead of ending a pending final-frame wait. The finishing peer stays in `Complete` for two seconds to answer input resend requests; the other peer recovers the last frame and completes. A test holds every packet carrying the final frame until after the bye and fails against the old handler. | `LockstepSession` `_remoteCompleted`/`CompletionGrace`/`Step`/`Complete`, `InMemoryNetplayTransport.HoldInputContainingFrame`; `NetplaySessionTests.Session_CompletesFinalFrameWhenCompletionNoticeArrivesFirst`; suite 3,013/3,013 |
| **NET-02** | Desktop hard-network-cut resilience: UDP send, poll, and receive socket errors are packet loss rather than exceptions through the emulation thread, so a firewall blackhole or route change reaches the normal lockstep timeout and the desktop reconnect flow. | `LockstepSession.Send/Pump`, `UdpNetplayTransport`, `LobbyNetplayTransport`; `NetplayResilienceTests`; suite 3,013/3,013 |
| **NET-03** | In-session chat: a normalized, 200-byte UTF-8 line travels as a redundant UDP message on the same path as input, with sequence-based duplicate suppression and a bounded receive queue. The desktop adds a modeless **Netplay > Chat...** window plus OSD toasts; the CLI relays interactive stdin lines and prints `[chat]` lines on stderr. Control and terminal-escape characters are stripped. | `NetplayCodec.WriteChat/TryReadChat`, `NetplayChatText`, `LockstepSession.SendChat/TryDequeueChat`, `NetplayChatWindow`, `MainWindow.Netplay` menu/wiring, `CliChatRelay`; `NetplayCodecTests`, `NetplaySessionTests.Session_DeliversChatOnceDespiteRedundancy`; [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md); suite 3,013/3,013 |
| **NET-03** | Fresh-session automatic delay selection: the host answers the join request before capturing state, the join measures the control RTT, and a `DelayRequest`/`DelayResponse` exchange raises the delay up to 30 frames before the first state transfer. Reconnects reuse the same exchange with the previous RTT as the starting request. The desktop enables **Auto-tune input delay** for joins; the CLI adds `--auto-delay`/`--no-auto-delay` and reports `inputDelay`. | `NetplayJoinRequest.AutoDelay`, `NetplayControlCodec` delay messages, `NetplayDelayNegotiation.Recommend`, `NetplayWindow`, `MainWindow.Netplay`, `NetplayCommand`; `NetplayControlTests`, `NetplayDelayNegotiationTests`; [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md); suite 3,013/3,013 |
| **UX-41** | Keyboard hotkey remapping UI: the Input Bindings dialog now has a Hotkeys tab with rebind/clear/reset, conflict detection, persistent empty bindings, and localized labels for the new non-tooltip strings. | `HotkeyBindingEditor`, `InputBindingsWindow`, `Locales/*.json`; `HotkeyBindingEditorTests`, `LocalizationCoverageTests`; suite 2,750/2,750 at this increment |
| **UX-41** | Direct gamepad hotkeys: each console action can be bound to an optional physical pad control. `PlatformGamepadBackend` resolves edges on the emulation thread, `MainWindow.ProcessGamepadHotkeys` dispatches them, a 50 ms UI pump keeps them working while paused, and a hold-style Fast forward binding stops on release. Duplicate controls and controls already mapped to a player button are reported. | `GamepadHotkeyRouter`, `PlatformGamepadBackend`, `MainWindow.ProcessGamepadHotkeys`, `InputProfile.GamepadHotkeys`; `GamepadHotkeyRouterTests`; suite 2,764/2,764 at this increment |
| **UX-41** | Configurable gamepad dead zone and trigger threshold in the Input Bindings Gamepad tab. `InputProfile` clamps and persists both; mapping, hotkey routing, and the live controller preview all honor the profile values. | `InputProfile.GamepadDeadZone/GamepadTriggerThreshold`, `GamepadMapper`, `PlatformGamepadBackend`, `InputBindingsWindow`; `InputProfileTests`; suite 2,781/2,781 |
| **UX-41** | Configurable analog stick response curve: `InputProfile.GamepadStickCurve` (0.5-2, default 1.0) is clamped, persisted, and cloned; the mapper exponentiates stick travel before the dead-zone comparison, and mapping, hotkey routing, and the live preview all use it. | `InputProfile.GamepadStickCurve`, `GamepadMapper.StickPastDeadZone`, `GamepadHotkeyRouter`, `InputBindingsWindow`; `GamepadMapperTests`, `InputProfileTests`, `GamepadHotkeyRouterTests`; suite 2,799/2,799 |
| **UX-41** | Named input profiles with import/export: profiles are JSON files under `<data>/input-profiles`, and the Input Bindings dialog can load, save as, delete (two-click confirmation), import, and export them. Names are normalized to stay inside the profile directory, and the current dialog edits are applied before save/export. | `NamedInputProfileStore`, `InputBindingsWindow` profile row; `NamedInputProfileStoreTests`; suite 2,805/2,805 |
| **UX-46** | Save-slot names and notes: the sidecar stores optional `Name`/`Notes`, the slot window edits them below the thumbnail, the list prefers the custom name, and saving over a slot preserves the details unless changed. | `SaveStateSlotMetadata`, `SaveStateSlotInfo`, `SaveStateSlotManager.UpdateMetadata`, `SaveSlotsWindow`; `SaveStateSlotManagerTests`; suite 2,769/2,769 at this increment |
| **UX-46** | Save-slot filtering, search, and sorting: the slot window filters to the current game, searches name/game/notes/ID/slot, and sorts by slot, name, newest save, or frames. | `SaveSlotQuery`, `SaveSlotsWindow`; `SaveSlotQueryTests`; suite 2,774/2,774 |
| **UX-46** | **Complete:** opt-in "load newest manual slot when a game opens" (`AutoLoadLastManualSlot`, default off). It loads the newest manual save whose game ID matches at disc open, skips hardcore/netplay/movie/smoke runs, and suppresses autosave-resume for that open so the manual slot wins. | `AppSettings.AutoLoadLastManualSlot`, `SettingsWindow`, `MainWindow.TryLoadLastManualSlot`; `AppSettingsStoreTests`; docs |
| **UX-45** | **Complete:** remembered window size/position/maximized state, start-fullscreen setting, and fullscreen monitor selection. Off-screen saved positions are ignored and the window centers; normal geometry is preserved across fullscreen/maximized sessions. Snap-to-160×120 is not adopted because integer scaling already covers clean window sizes. | `AppSettings` window fields, `MainWindow.RestoreWindowSize/RestoreWindowPosition/SaveWindowGeometry/EnterFullscreen`, `SettingsWindow`; `AppSettingsStoreTests`; suite 2,781/2,781 |
| **UX-43** | Settings > Privacy toggles for automatic bug reports and launch statistics (read at startup; environment variables/automated runs still override), a clear-saved-token action, and accurate Privacy.md/UserGuide wording. Secure OS-keychain token storage and a live payload preview remain. | `AppSettings.EnableBugReports/EnableLaunchStatistics`, `Program` logging/stats gates, `SettingsWindow` Privacy tab; `AppSettingsStoreTests`; suite 2,781/2,781 |
| **UX-43** | Live "What is sent" payload preview: Settings > Privacy expands a read-only box with the bug-report POST body (real environment block plus a labelled example warning/exception) and the launch-statistics POST body (application id and version only). The bodies are generated by the same formatters used by the senders and include no token, path, or user fields. | `BugReportFormatter.CreatePreviewJson`, `ApplicationStatsClient.CreatePreviewJson`, `SettingsWindow.UpdatePrivacyPayloadPreview`; `LoggingInfrastructureTests`; suite 2,801/2,801 |
| **UX-49** | **Complete:** screenshot tags and notes, a PNG/JPEG/WebP format setting for new captures, and file clipboard copy from the gallery. The sidecar stores optional `Tags`/`Notes`, the gallery edits both for one selected screenshot, old sidecars load with empty values, and the capture path/native companion/gallery/export use the selected extension. | `ScreenshotFormat`, `ScreenshotEncoder`, `ScreenshotMetadata.Tags/Notes`, `ScreenshotGalleryWindow`, `ScreenshotLibrary`; `ScreenshotEncoderTests`, `ScreenshotMetadataTests`, `ScreenshotLibraryTests`, `AppSettingsStoreTests`; suite 2,789/2,789 |
| **UX-50** | TAS movie editor supports every recorded player: a player selector switches the button grid, the frame list shows each pressed player, and applying edits writes only the selected player's controller state. | `MovieEditorWindow`, `MovieFrameRow`, `MovieEditor.SetFrame`; `MovieEditorTests`; suite 2,781/2,781 |
| **UX-50** | **Complete:** multi-player input recording and timeline. `InputRecorder` captures every active PBUS port and writes players 2-6 with the `@pN` script token; `InputScript`/`ScriptedPbusSource` apply per-port state; `InputTimeline` stores every port, preserves untracked players, and round-trips through the player selector in the Input Timeline window; `movie timeline export|set` accept `--player 1-6`. | `InputRecorder`, `InputScript`, `ScriptedPbusSource`, `InputTimeline`, `InputTimelineWindow`, `TimelineStrip`, CLI timeline commands, `Locales/*.json`; `MultiPlayerTimelineTests`, `InputScriptTests`, `InputRecorderTests`, `LuaTimelineTests`, `CliProcessTests`; suite 2,813/2,813 |
| **UX-47** | **Complete:** 0.5x/0.25x slow motion with a hotkey (`T` cycles off/half/quarter), Emulation menu check items, a quick-menu button, audio muting, mutual exclusion with fast-forward, and hardcore blocking. The core loop holds each emulated frame across two or four pacer ticks, so emulated frames, input packets, save states, and hashes are unchanged. | `CoreRunner.SlowMotionFactor`, `HotkeyRouter`, `MainWindow`, `InputProfile`; `CoreRunnerTests`, `HotkeyRouterTests`; suite 2,793/2,793 |
| **UX-41** | **Complete:** per-game input profiles, Set All/Clear All, and optional host rumble. `Use for this game` stores the full keyboard/gamepad/hotkey profile in `AppSettings.InputProfiles` and `ResolveInputProfile` applies it when the disc opens; unchecking removes the override. Keyboard **Set All** walks from the first unbound button and advances after each key; keyboard and gamepad **Clear All** remove the current player's bindings; **Rumble on gamepad hotkeys** is opt-in and drives XInput `XInputSetState` for 120 ms on a hotkey press, with a no-op path on unsupported backends. | `AppSettings.InputProfiles/ResolveInputProfile`, `InputBindingsWindow`, `KeyboardBindingEditor.ClearAll/FirstUnbound`, `PlatformGamepadBackend.PulseRumble`, `XInputGamepadSource`, `MainWindow`; `InputProfileTests`, `KeyboardBindingEditorTests`, `GamepadRumbleTests`, `AppSettingsStoreTests`; [Configuration.md](Configuration.md) §3; suite 2,846/2,846 |
| **UX-43** | **Complete:** secure RetroAchievements token storage. Windows DPAPI (`ra-token.dat`), macOS login Keychain, and Linux libsecret backends; the token is `[JsonIgnore]` and never serialized to `settings.json`; legacy plaintext values are migrated and the settings file is rewritten; no secure backend falls back to memory-only and reports the backend in Settings > Privacy. | `SecureTokenStore`, `AppSettings.RetroAchievementsToken`, `AppSettingsStore` migration/sync, `SettingsWindow` privacy status; `SecureTokenStoreTests`; [Privacy.md](Privacy.md), [RetroAchievements.md](RetroAchievements.md); suite 2,841/2,841 |
| **UX-40** | **Complete:** in-app compatibility panel. Embedded `docs/data/compatibility.json`, title/disc-name matching, grade/status/notes/known-issues display, conservative BIOS/region/input/CEL/fix recommendations, and **Apply Recommended Settings** that writes per-game overrides while reporting explicit user overrides as skipped. | `CompatibilityCatalog`, `CompatibilityInfo`, `CompatibilityRecommendation`, `BiosFileNames`, `CompatibilityWindow`, **File > Compatibility...**; `CompatibilityCatalogTests`; [Compatibility.md](Compatibility.md) §5.1; suite 2,836/2,836 |
| **SYS-30** | **Complete:** disc patch manager. IPS and BPS application to a new ISO/BIN/IMG image, BPS source/target/patch CRC-32 validation, optional source/target SHA-256 checks, atomic temp-file output, source immutability, CLI `disc patch`, desktop **File > Apply Disc Patch...**, and per-game patch profiles in `AppSettings.DiscPatchProfiles`. CUE/CHD/CDI/NRG/MDS/CCD containers are rejected with conversion guidance; no patches are bundled. | `DiscPatch`, `DiscPatchResult`, `DiscPatchException`, `DiscPatchProfile`, `AppSettings.DiscPatchProfiles`, CLI `disc patch`, `MainWindow.ApplyDiscPatchAsync`; `DiscPatchTests`, `CliProcessTests`, `AppSettingsStoreTests`; [DiscPatches.md](DiscPatches.md); suite 2,826/2,826 |
| **UX-42** | **Complete:** RetroAchievements 2.0 — badge images in unlock toasts and the achievements window, a four-second in-game unlock overlay, screenshot-on-unlock, a durable offline unlock and leaderboard-score queue, a dedicated leaderboard browser with remote entries and official page links, the opt-in unofficial achievement set, and the team badge/overlay presentation. Bonus/specialty/exclusive subset selection is recorded as blocked by the RetroAchievements API in §20; hardcore approval remains `REL-14`. | `RetroAchievementsClient`, `RetroAchievementsService`, `RetroAchievementsState`, `RetroAchievementsWindow`, `LeaderboardEntriesWindow`, `AsyncBadge`, `PendingUnlockQueue`, `PendingLeaderboardQueue`, `MainWindow` overlay/screenshot/pending text, `SecureTokenStore.DefaultWebApiKey`, `AppSettings`, `Locales/*.json`; `RetroAchievementsClientTests`, `RetroAchievementsUnofficialTests`, `AchievementBadgeTests`, `AchievementOverlayTests`, `AchievementScreenshotTests`, `PendingLeaderboardQueueTests`, `OsdNotificationsTests`, `OsdEntryTests`, `AppSettingsStoreTests`; [RetroAchievements.md](RetroAchievements.md), [UserGuide.md](UserGuide.md); suite 2,984/2,984 |
| **UX-42** | In-client remote leaderboard entries: the Leaderboards tab loads up to 50 official entries with rank, player, formatted score, and submission date through a securely stored web API key. The RetroAchievements window saves/clears the key without restarting the game. | `RetroAchievementsClient.FetchLeaderboardEntriesAsync`, `RaLeaderboardEntry`/`RaLeaderboardEntriesResult`, `RetroAchievementsService.GetLeaderboardEntriesAsync`/`SetWebApiKey`, `SecureTokenStore.DefaultWebApiKey`, `AppSettings.RetroAchievementsWebApiKey`, `RetroAchievementsWindow` key controls, `LeaderboardEntriesWindow`, `AppSettingsStore` secure sync; `RetroAchievementsClientTests`, `AppSettingsStoreTests`; [RetroAchievements.md](RetroAchievements.md) settings/features; suite 2,984/2,984 |
| **UX-42** | Official leaderboard page link: the local Leaderboards tab enables **Open leaderboard page** when a board is selected and launches the configured host's `/leaderboard/<id>` page after validating the HTTP/HTTPS scheme. | `RetroAchievementsLinks`, `RetroAchievementsWindow` selection/button handler, `Locales/*.json`; `RetroAchievementsLinksTests`; [RetroAchievements.md](RetroAchievements.md) features/limitations; suite 2,981/2,981 |
| **UX-42** | In-game achievement badge overlay: unlocks show a four-second bottom-left panel with the earned badge, title, and points, replacing the compact toast while the unlock-toast setting is enabled. The timer stops and clears the badge on close. | `MainWindow` `AchievementUnlockPanel`/`AchievementUnlockBadge`/`AchievementUnlockTitle`/`AchievementUnlockPoints`, `ShouldShowAchievementOverlay`/`ShowAchievementUnlock`; `AchievementOverlayTests`; [RetroAchievements.md](RetroAchievements.md) features; suite 2,976/2,976 |
| **NET-03** | Reconnect-time automatic delay negotiation: **Auto-tune delay on reconnect** asks the join to request the latency-derived recommendation, and the host accepts a higher request up to 30 frames through the existing join-request delay field. | `NetplayDelayNegotiation`, `NetplayWindow` auto-delay checkbox and request/response delay handling, `NetplayWindowOptions.LastHandshakeRttMilliseconds`, `MainWindow` RTT handoff; `NetplayDelayNegotiationTests`; [UserGuide.md](UserGuide.md) netplay; suite 2,997/2,997 |
| **NET-03** | Latency-aware delay recommendation: the join handshake RTT produces an advisory input delay (`ceil(one-way / field time) + 2`, clamped 2-30), and the status line shows both the negotiated delay and the recommendation. | `NetplayDelayRecommendation`, `NetplayQualityEvaluator.Describe`, `MainWindow.Netplay.UpdateNetplayStatus`; `NetplayDelayRecommendationTests`, `NetplayQualityTests`; [UserGuide.md](UserGuide.md) netplay; suite 2,992/2,992 |
| **NET-03** | Netplay handshake RTT: the join peer times the control-channel join request/response round trip, carries it into the session, and the status bar appends `RTT <n> ms` to the quality summary. | `NetplaySetup.HandshakeRttMilliseconds`, `NetplayWindow.CompleteJoinAsync`, `MainWindow.Netplay` RTT field, `NetplayQualityEvaluator.Describe`; `NetplayQualityTests`; [UserGuide.md](UserGuide.md) netplay; suite 2,977/2,977 |
| **NET-03** | Lobby invite links: a hosted room exposes **Copy invite**, which writes the lobby URL with `join=CODE` to the clipboard. The join field accepts a bare code or a full invite link, adopts the link's lobby URL, preserves other query parameters, and validates the six-character code. | `LobbyInviteLink`, `NetplayWindow` room-code copy button and join parsing; `LobbyInviteLinkTests`; [UserGuide.md](UserGuide.md) netplay; suite 2,971/2,971 |
| **NET-03** | Netplay quality display: the status bar shows a Good/Fair/Poor band from the lockstep maximum input wait and input-resend counters, plus the wait and resend values; it hides when the session stops. | `NetplayQuality`, `NetplayQualityEvaluator`, `MainWindow.Netplay.UpdateNetplayStatus`, status-bar `NetplayText`; `NetplayQualityTests`; [UserGuide.md](UserGuide.md) netplay; suite 2,957/2,957 |
| **UX-42** | Opt-in unofficial achievement sets: the Include unofficial option activates unofficial definitions locally, allows local unlocks and toasts, updates their status text, and keeps them out of official totals and the award queue. | `RetroAchievementsSettings.IncludeUnofficialAchievements`, `AppSettings.RetroAchievementsIncludeUnofficial`, `RetroAchievementsService.ShouldActivateAchievement`/`OnAchievementUnlocked`, `RetroAchievementsWindow` option, `AchievementProgress.StatusText`; `RetroAchievementsUnofficialTests`, `AppSettingsStoreTests`; [RetroAchievements.md](RetroAchievements.md) settings/features/limitations; suite 2,948/2,948 |
| **UX-42** | Dedicated leaderboard browser: the achievements window gains Achievements/Leaderboards tabs; the browser lists each activated board's description, value format, lower-is-better direction, current local attempt value, active/idle/hidden status, and an empty state. | `LeaderboardProgress.Description/Format/LowerIsBetter/Hidden/StatusText`, service population, `RetroAchievementsWindow` tabs, `Locales/*.json`; `RetroAchievementsClientTests`; [RetroAchievements.md](RetroAchievements.md) features/limitations; suite 2,941/2,941 |
| **UX-42** | Durable offline leaderboard-score queue: transient hardcore submission failures are written to a checksummed, atomic `retroachievements-leaderboard-pending.json`; a 30-second/login-triggered flush replays them with the completion age (`o`), removes successes, drops permanent rejections, caps at 500 entries, and expires after 30 days. Pending unlock and score counts appear in the status bar and achievements window. | `PendingLeaderboardScore`, `PendingLeaderboardQueue`, `RetroAchievementsService.SubmitLeaderboardAsync`/`FlushPendingLeaderboardsOnceAsync`, `RetroAchievementsState.PendingLeaderboardScores`, `RetroAchievementsWindow`/`MainWindow` pending text; `PendingLeaderboardQueueTests`; [RetroAchievements.md](RetroAchievements.md) features/limitations; suite 2,941/2,941 |
| **UX-42** | Badge images in unlock toasts and the achievements window: a custom async image control loads the locked or unlocked badge from the RetroAchievements media host, caches successful images in memory, and rejects non-HTTP URLs or oversized responses without disrupting the UI. The OSD queue carries the badge URL. | `AsyncBadge`, `BadgeUrlPolicy`, `AchievementProgress.DisplayBadgeUrl`, `RetroAchievementsWindow` list template, `OsdMessage.BadgeUrl`, `OsdEntry` badge binding, OSD template; `AchievementBadgeTests`, `OsdNotificationsTests`, `OsdEntryTests`; [RetroAchievements.md](RetroAchievements.md) features; suite 2,936/2,936 |
| **UX-42** | Screenshot on achievement unlock: the RetroAchievements window adds a persisted option; an unlock writes a quiet, achievement-tagged screenshot through the active presenter with the configured format and normal sidecar metadata. | `RetroAchievementsSettings.ScreenshotOnUnlock`, `AppSettings.RetroAchievementsScreenshotOnUnlock`, `RetroAchievementsWindow` option, `MainWindow.CaptureScreenshot(label, quiet)`, notification handler; `AppSettingsStoreTests`, `AchievementScreenshotTests`; [RetroAchievements.md](RetroAchievements.md) settings/features; suite 2,922/2,922 |
| **UX-44** | **Complete:** Accessibility and couch UI — dark/light/high-contrast themes, a 100–200% interface scale for the chrome/library/dialogs/quick menu with the game video left at native resolution, screen-reader names/help text and live status, controller-only focus navigation for the library/settings/dialogs/quick menu, and a larger Steam Deck/gamescope main-window layout with bigger menu, toolbar, heading, and status text plus a larger default library card. | `UiTheme`, `ThemeManager`, `Styles/ThemeLight.axaml`, `Styles/ThemeHighContrast.axaml`, `UiScale`, `UiScaleManager`, `AccessibilityLabeler`, `DesktopGamepadNavigator`, `DeckMode.MainLayout`, `Styles/Controls.axaml` deck rules, Settings General tab, `Locales/*.json`; `ThemeManagerTests`, `UiScaleManagerTests`, `AccessibilityLabelerTests`, `DesktopGamepadNavigatorTests`, `DeckModeTests`, `AppSettingsStoreTests`; [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md) §3, [Installation.md](Installation.md) Steam Deck; suite 2,916/2,916 |
| **UX-44** | Screen-reader labels and live status: the window Loaded pass derives missing automation names and help text from translated labels and tooltips, preserves explicit overrides, names the library lists and game video, and marks the status bar and OSD list as polite live regions. | `AccessibilityLabeler`, App window Loaded pass, `MainWindow` automation names/live regions; `AccessibilityLabelerTests`, `UiLocalizerTests`; [UserGuide.md](UserGuide.md) screen-reader paragraph; suite 2,898/2,898 |
| **UX-44** | Controller-only desktop focus navigation: the raw D-pad/left stick moves focus in the library and dialogs with a 0.55 dead zone and held-direction repeat; South accepts, East cancels, Start opens the File menu, and the quick menu uses the same mapping. The navigator routes to the active modal window and drains emulation hotkeys while a dialog is focused. | `DesktopGamepadNavigator`, `MainWindow` gamepad poll timer, quick-menu routing; `DesktopGamepadNavigatorTests`; [UserGuide.md](UserGuide.md) gamepad section; suite 2,893/2,893 |
| **UX-44** | Light and high-contrast themes: Settings > General > Appearance selects Dark, Light, or High contrast; `ThemeManager` swaps the palette resource dictionary at runtime and the choice is stored in `settings.json`. Presentation-only, no restart, and unaffected emulation/hash behavior. | `UiTheme`, `ThemeManager`, `Styles/ThemeLight.axaml`, `Styles/ThemeHighContrast.axaml`, Settings General tab, `Locales/*.json`; `ThemeManagerTests`, `AppSettingsStoreTests`; [UserGuide.md](UserGuide.md) language section, [Configuration.md](Configuration.md) §3; suite 2,885/2,885 |
| **UX-39** | **Complete:** RetroAchievements progress in details. `RetroAchievementsLibraryProgress` hashes the disc image, resolves the RA game, fetches game data and user unlocks with the signed-in account/hardcore setting, and reports official achievement/point totals without starting a session. The details pane shows the totals and inline disabled/signed-out/offline errors. This closes UX-39 after the details pane, metadata lookup, facets, collections/hidden/random, screenshot gallery, and multi-disc work. | `RetroAchievementsLibraryProgress`, `LibraryAchievementProgress`, `GameDetailsWindow` RetroAchievements section, `MainWindow` settings handoff; `RetroAchievementsLibraryProgressTests`; [RetroAchievements.md](RetroAchievements.md), [UserGuide.md](UserGuide.md) library; suite 2,881/2,881 |
| **UX-39** | Multi-disc grouping and playlist launch: the details pane detects sibling discs with matching base titles (`Disc 1`, `CD2`, `Disk 3`, `(Disc 1 of 2)`), removes the marker for the group title, sorts by disc number, and shows a **Disc Set** selector. **Play Selected** boots one disc; **Play Set** opens the selected disc with an in-memory `DiscPlaylist` for F3/automatic swap, without writing an M3U. | `MultiDiscCatalog`, `MultiDiscSet`, `GameDetailsWindow` disc-set selector/actions, `MainWindow` playlist playback, `Locales/*.json`; `MultiDiscCatalogTests`; [UserGuide.md](UserGuide.md) library; suite 2,878/2,878 |
| **UX-39** | Game-scoped screenshot gallery: the library details pane gains **Screenshots**, which opens the existing gallery with the selected game name pre-filled in its game filter; closing the gallery refreshes the screenshot count in details. | `GameDetailsWindow` screenshots action, `ScreenshotGalleryWindow` initial game filter; `ScreenshotLibraryTests`, `LocalizationCoverageTests`; [UserGuide.md](UserGuide.md) library; suite 2,874/2,874 |
| **UX-39** | In-app metadata lookup: the Game Metadata editor accepts an HTTP(S) catalog URL, `file:` URI, or local JSON path (with **Browse...**) and **Look up** fills title/developer/publisher/year/genre/regions/players/description from the best external match. It uses the existing catalog client/cache, keeps manual media attachments, and reports cache/offline warnings without blocking the library. | `MetadataCatalogClient.NormalizeCatalogLocation`, `GameMetadataWindow` lookup row, `Locales/*.json`; `MetadataCatalogClientTests`, `LocalizationCoverageTests`; [Metadata.md](Metadata.md); suite 2,874/2,874 |
| **UX-39** | Library collections, hidden games, and random selection: the details pane's **Collections** action manages custom collection membership, creates new collections, and hides a game from the All/Favorites/Played/Unplayed views. Hidden games are reachable through the **Hidden** collection filter, collection membership is a library facet, and **View > Random Game** opens a random game from the currently filtered list. | `LibraryGameState.Hidden/Collections`, `LibraryState.SetHidden/SetCollections/AllCollections`, `GameCollectionsWindow`, `LibraryFacets.Collection`, `LibraryFilter.Hidden`, `MainWindow` random action, `Locales/*.json`; `LibraryStateTests`, `LibraryFacetsTests`; [UserGuide.md](UserGuide.md) library; suite 2,873/2,873 |
| **UX-39** | Library metadata facets: **Filters** opens a dialog for genre, publisher, release year, region, and player count. Facets combine with the search text, collection filter, and sort; values are built from the current decorated library entries, regions match whole tokens, the button shows the active count, and **Clear** removes every facet. | `LibraryFacets`, `LibraryFacetOptions`, `LibraryQuery` facet overloads, `LibraryFiltersWindow`, `MainWindow` **Filters** button, `Locales/*.json`; `LibraryFacetsTests`, `LibraryStateTests`; [UserGuide.md](UserGuide.md) library, [Metadata.md](Metadata.md); suite 2,868/2,868 |
| **UX-39** | Rich library details pane: selecting a game and choosing **Details** opens a window with cover art, format/game ID/sectors/file size/path, offline metadata, playtime/last played/launch count, screenshot count, compatibility grade/notes/known issues, matching save slots, and manual media. Save slots match by game ID (or display name for unknown discs) and sort newest first; **Play**, **Edit Metadata...**, **Open Folder**, and media **Open** are wired to the existing host actions. | `GameDetailsInfo`, `GameDetailsWindow`, `MainWindow` library **Details** button, `Locales/*.json`; `GameDetailsTests`, `LocalizationCoverageTests`; [UserGuide.md](UserGuide.md) library, [Metadata.md](Metadata.md); suite 2,861/2,861 |
| **UX-48** | **Complete:** RAM search and freeze. `RamSearch` first-scans exact 8/16/32-bit little-endian values at a selectable alignment, follow-up scans filter by equal/not-equal/less/less-or-equal/greater/greater-or-equal/changed/unchanged/increased/decreased, and candidates generate normal `write8`/`write16`/`write32` codes. The Cheats window gains a **RAM Search** dialog that snapshots RAM on the emulation thread and can copy, add, or freeze a candidate; `cheat search` persists `RamSearchDocument` JSON with `--out`, resumes with `--scan`, and supports `--json`. | `RamSearch`, `RamSearchResult`, `RamSearchDocument`, `RamSearchWindow`, `CheatsWindow`, CLI `cheat search`, `CliRamSearchResult`; `RamSearchTests`, `CliCheatSearchTests`; [Cheats.md](Cheats.md), [CliReference.md](CliReference.md) §8.2; real-corpus evidence on a 600-frame Lemmings USA state: exact `0xEA00409E` scan found one candidate at `0x00000004`, equal kept one, changed kept zero, and the scan document is 143 bytes; suite 2,856/2,856 |

## 20. Blocked, residual, and not-achievable decisions

These items are not missing features and are not checkboxes. They stay out of the active
plan until the named condition changes. "Residual" means the item was measured and closed
with a documented limitation, not that it is unachievable.

| Item | Why it is not in the achievable backlog | Revisit if |
|---|---|---|
| **UX-42 bonus/specialty/exclusive set selection** | The documented RetroAchievements web API has no endpoint that lists a game's subsets. Bonus/specialty/exclusive sets are separate game IDs and the current patch/login endpoints return only the requested game's set; scraping the site is not acceptable. | RetroAchievements adds a supported subset-list endpoint or a maintained local game-to-subset mapping is available. |
| **REL-14 hardcore approval** | Pending RetroAchievements' external client review; the code path is complete. | The client is approved and a live hardcore award is recorded. |
| **BIOS-less/HLE boot** | Explicitly out of scope for 1.x. 5DO uses the real BIOS boot path and would need a separate compatibility matrix and licence review. | Product scope changes and an HLE boot can be validated against the real-BIOS oracle. |
| **UX-16 signing/notarization** | A Windows code-signing certificate purchase is planned; an Apple developer account is still required for macOS notarization. Current release artifacts are unsigned ZIP/DMG/tar.gz bundles. | The Windows certificate and Apple account are available, and signed artifacts pass the release gate. |
| **Official Linux archives (Debian, Ubuntu, Fedora, openSUSE)** | The FreeDO notice forbids commercial use without the rights holders' approval, which fails the Debian DFSG and Fedora legal tests; the archive builders also run without network access. | The rights holders grant a compatible licence **or** the restricted core is replaced, **and** a network-free vendored source build exists. |
| **Intel macOS** | Dropped in 1.12.0; the validation host is arm64 and Intel Mac Metal hardware is unavailable. | Product scope changes and an Intel Mac becomes available. |
| **PLAT-17 Retina 2x row** | The rented macOS host's paravirtual display advertises only 1:1 modes. | A macOS host with a HiDPI display is available. |
| **PLAT-19 native Wayland Vulkan surface** | Avalonia 12.2 has no officially supported native Wayland backend; there is no stable native child-window/subsurface handoff. | Avalonia officially supports Wayland in the default backend and a Wayland-only host is available. |
| **SYS-16 six-player/multi-tap validation** | No matrix title requires it and the hardware is unavailable; the 8-port PBUS model exists. | A matrix title requires it and hardware is available. |
| **SYS-01 audio-only CD playback** | The FZ-10 BIOS CD player lists the TOC but transport controls remain inert; 4DO documents the same BIOS limitation. | A guest CD-player application or a hardware/Opera capture proves the transport path. |
| **CORE-01 ARM60 cycle-class** | Closed: the panel proved frame-boundary phase, not a cycle-model gap; no game-visible effect. | A title changes status with the ARM timing model and no other cause explains it. |
| **CORE-05 threaded DSP** | Closed: DSP is ~14% of frame time; handoff/validation cost exceeds the work. | A title spends >30% of frame time in DSP. |
| **PERF-08 managed JIT** | Closed: the interpreter remains faster on real titles and is the accuracy oracle. | A measured 1.5× end-to-end win on a real title. |
| **VID-01 true 640×480 / 4K internal CEL** | Open-ended 4K research; `VID-20` tracks the bounded 2x production slice. | A hardware/reference capture proves a 4K internal path is bounded, or `VID-20` produces a compatibility/visual win. |
| **Full 594/1,371-image differential** | Replaced by the unique-title corpus; `TEST-09`’s 414-title tier is the accepted baseline. | A region-specific defect is suspected. |
| **Top-100 audit** | Replaced by Tier A (378) + Tier B (~100) + Tier C (50). | The matrix shows a blind spot outside Tier B. |
| **Hardware test ROM suite** | Dropped; the differential oracle, 2,600+ tests, and fuzz targets already catch the regressions a ROM suite would. | A hardware-only defect appears that the oracle cannot reproduce. |
| **WebAssembly/browser, Android/iOS, Raspberry Pi, libretro core** | Explicitly out of scope for the desktop product; Steam Deck is covered by the Linux packaging path (`REL-10`). | Product scope changes. |
| **Full debugger UI** | Out of scope for the 1.x desktop product; CLI tracing/disassembly/diagnostics remain. | A post-compatibility product roadmap opens and a debugger is prioritized. |
| **Custom shader pipeline, Discord Rich Presence, cloud saves** | Explicitly not planned for 1.x. | Product scope changes and a concrete integration requirement is accepted. |
| **3DO M2** | A different console, not a 5DO feature; the closed feature request is recorded. | A separate M2 emulator project starts. |
| **Video CD / Photo CD add-ons** | No reference support; large scope and low demand. | A reference implementation or a concrete title requirement appears. |
| **ACC-01 Road Rash long-run divergence** | Documented residual: first behavioral divergence is frame 600 (guest read-request ordering); no game-visible impact shown. | A Road Rash gameplay scene diverges, or a matrix title changes status. |
| **ACC-04 Jurassic Park default CEL pacing** | Documented residual: the default FreeDO CEL model advances the Raptor Maze ahead of the reference; `--cel-timing opera` matches the OperaCore hash. | A per-game Opera-busy profile is adopted or the default CEL model is retuned. |
| **VID-19 true 2x presentation residual** | Documented blocker, tracked by `VID-20`: unvalidated titles may misrender bitmap/SPORT or framebuffer-read content. | `VID-20` corrects the remaining paths and passes a frame-by-frame comparison. |
| **CORE-04 CD command-cadence residual** | 11/50 panel titles still differ at frame 300; video/audio match. | A title shows a player-visible CD/audio effect, or a matrix title changes status. |
| **Crash 'n Burn (Japan)** | The Japan dump/BIOS pair is the limit; every tested BIOS stays on the Anvil boot screen. USA/Korea work. | A verified Japan dump/BIOS pair renders the game. |
| **DeathKeep / Kingdom gameplay** | Both match the reference’s black/title screen; no known input reaches gameplay. | A reference gameplay capture proves a reachable scene. |
| **480i real-title validation** | No local title is confirmed 480i; only synthetic processor tests exist. | A confirmed 480i title or hardware capture is available. |
| **Deep playthrough of all 378 titles** | The compatibility claim is beyond-title, not full-game completion; TEST-09’s soak is not a scripted full-game completion. | A title’s status or quality grade depends on deeper play. |

---
