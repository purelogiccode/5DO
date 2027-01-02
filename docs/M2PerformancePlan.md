# 3DO M2 Performance Plan (M2-B)

**Status:** Phases 0-5 complete (2027-01-02); G1 and G2 passed; M2-B closed with all gated scenarios ≥1.31x median and ≥1.30x worst single run; post-Phase-5 optimization passes complete (commits `5e634b85`, `d153ff87`, `488dc39b`, and `29f4870d`; latest quiet-host sweep 1.36x-2.90x median, with the third pass measuring a further 3.2-5.9% paired TC0 gain)
**Scope:** real-time arcade performance for the pure C# `FiveDo.M2` sibling core (`M2-B` in [ImplementationPlan.md](ImplementationPlan.md) §2.9)
**Related:** [Create3doM2Core.md](Create3doM2Core.md) §10, [Compatibility.md](Compatibility.md) §10.41, [KnownIssues.md](KnownIssues.md), `benchmarks/FiveDo.M2.Benchmarks/README.md`

This plan covers profiling, pure-C# optimization, per-title acceptance benchmarks, and
the go/no-go gate that decides whether a native fallback spike is justified. The project
direction remains pure C# unless the gate in §7 is failed and the owner explicitly
approves a native sidecar.

---

## 1. Goal and definition of done

**Goal:** every playable Konami M2 arcade set runs at or above real time on the reference
host with byte-identical emulated output.

M2-B is done when:

- Every gated scenario in §5 runs at ≥1.00x emulated real time (median of 5 runs), with a
  target of ≥1.15x headroom for audio pacing and host variance.
- Frame hashes, save-state round-trips, MAME parity anchors, and the full test suite are
  unchanged.
- `benchmarks/FiveDo.M2.Benchmarks` covers all six Konami sets and scripted gameplay
  profiles, and gates regressions against a committed baseline JSON.
- [Compatibility.md](Compatibility.md), [KnownIssues.md](KnownIssues.md), [Status.md](Status.md),
  and `ImplementationPlan.md` M2-B record final per-title numbers, the reference host
  specification, and any remaining gaps.

**Non-goals:** new title compatibility (`M2-A`, including World Soccer JAA protection
media), the home FZ-35S/prototype track (`M2-E`), release-tag evidence (`M2-D`), GPU
offload, and a native rewrite unless the §7 gate is met.

### 1.1 Hosts and measurement protocol

- **Reference host:** the current dev x64 host used for the 2027-01-01 numbers. Freeze
  its CPU model, core/thread count, RAM, OS build, .NET version, and power plan in the
  baseline JSON and benchmark README.
- **Minimum host (finalized in Phase 5 as a recommendation, not a measured gate):** 4+
  core x64 desktop from ~2021 or newer (Ryzen 5 5600 / Core i5-11400 class), 16 GB RAM,
  .NET 11, Release build, default tiered JIT/PGO. Only the reference host was measured for
  the final acceptance sweep; a second x64 host was not available.
- **Protocol:** Release build; no debugger attached; run benchmarks sequentially with no
  parallel build/test; one warmup; median of 5 runs per scenario. Record ms/frame,
  real-time ratio, checksum, and allocated bytes. Local-media runs use gitignored media
  under `G:\MAME`; the harness must skip cleanly when media or local states are absent.
- **Ratio:** `realTimeRatio = emulatedSeconds / wallSeconds`; 1.00x is full speed.
  Headless ratios exclude presentation/audio-pacing overhead (~1–2 ms/frame).

---

## 2. Baseline and gap (2027-01-01)

| Workload | 2027-01-01 | 2026-12-22 | Gap to 1.00x | Gap to 1.15x |
|---|---:|---:|---:|---:|
| Synthetic machine, 180 frames | 2.10 s, 1.44x | 2.10 s, 1.44x | — | — |
| Polystars, 950 frames (attract) | 33.59 s, **0.476x** | 17.54 s, **0.91–0.95x** | ~2.1x | ~2.4x |
| Total Vice, 950 frames (attract) | 30.49 s, **0.525x** | 14.50 s, **1.10x** | ~1.9x | ~2.2x |
| Evil Night / Hell Night / Heat of Eleven / World Soccer, 30 s | ~59–79 s wall (**0.38–0.51x**) | — | ~2.0–2.6x | ~2.3–3.0x |
| Synthetic PPC602 CPU, 10M cycles | ~184 ms, ~49.5 MIPS | — | — | — |

Key observations:

- Throughput regressed roughly 2x between the 2026-12-22 optimization pass and
  2027-01-01. Candidate commits in that span (newest first) are `4d7d7851` (PO/TLB block
  and dispatch optimization), `7d368e2a` (PO translation cache), `e9204258`
  (protection-only mode + architectural TLBs), `a4d0341c` (PPC602 cache timing/save
  states), and `5afd5e47` (YMZ280B/TBL/DEC timing). The docs note the earlier 0.91–1.10x
  figures predate the PO/MMU work.
- The synthetic machine is 1.44x while real arcade sets are 0.38–0.53x, so per-title
  workloads (PO/TLB-heavy code, idle/spin loops, DMA, TE, MPEG) dominate rather than the
  raw synthetic mix alone.
- The target workload is ~150M+ guest instructions/s combined including idle loops
  (MiSTer-derived estimate; ~2.6M PPC instructions/frame across both CPUs). Current
  synthetic CPU throughput is 49.5 MIPS, so ~2.5–3x is needed even before paying for
  translation and device work.
- Gameplay/FMV windows are not covered by the current benchmark modes (only Polystars and
  Total Vice boot/attract are wired into the benchmark project). Phase 0 fixes that.

---

## 3. Work plan

Estimates are focused engineer-days for one engineer familiar with `FiveDo.M2`. Total:
**22–42 engineer-days (~4.5–8.5 focused weeks, ~6–10 calendar weeks)**. Optional native
work in §7 is additional.

| Phase | Deliverable | Estimate | Exit gate |
|---|---|---:|---|
| 0 | Baseline freeze, harness extension, counters/profiling setup | 2–3 d | Baseline JSON, all six modes run/skip cleanly |
| 1 | Regression attribution and ranked hotspot ledger | 2–4 d | Ranked ledger; Phase 2 scope fixed |
| 2 | PO/TLB/translation hot-path recovery | 5–10 d | **G1** (§7) |
| 3 | JIT coverage, block linking/superblocks, loop acceleration | 5–10 d | **G2** (§7) |
| 4 | Per-title gameplay/FMV profiling and remaining subsystems | 5–10 d | All §5 scenarios ≥1.00x |
| 5 | Validation, documentation, baseline gate closure | 3–5 d | M2-B done-when met |

### Phase 0 — Baseline freeze, harness extension, instrumentation (2–3 days)

- [x] Record the reference host inventory and runtime details; add host metadata to
      benchmark JSON (`arch`, OS description, runtime version, processor count, CPU model
      if cheaply available).
- [x] Add `--baseline` checksum enforcement: a run fails when the workload checksum or
      frame hash differs from the baseline, not only when `msPerUnit` regresses.
- [x] Commit baseline JSON under `benchmarks/FiveDo.M2.Benchmarks/baselines/` for the
      synthetic modes and the local-media modes that exist on the reference host
      (`baselines/m2-perf-2027-01-01-win-x64.json`).
- [x] Extend `benchmarks/FiveDo.M2.Benchmarks`:
      - Modes for all six sets: `polystar`, `totlvice`, `btltryst`, `heatof11`,
        `evilngt`, `hellngt` (plus existing synthetic modes).
      - `--state-in <path>` to start from a local `5DOM2ST` state, plus `--duration-ms`
        for exact emulated windows.
      - `--input-profile <name>` with built-in per-title input timelines matching the
        existing checkpoint tests (keyed by absolute emulated milliseconds so a restored
        state continues the same timeline).
      - Reuse `FiveDo.Host` M2 helpers (`M2MediaLoader`, `M2Session`, `M2StateFile`,
        `M2InputScript`) via a project reference; `FiveDo.Host` has no Avalonia
        dependency.
- [x] Add host-only counters (`--counters`) and optional phase timers (`--timings`)
      (§4). Counters never enter serialized state and do not change determinism; both
      flags are opt-in because they add profiling overhead.
- [x] Add the Phase 1 hotspot ledger template and `artifacts/m2-bench/` (gitignored) for
      local traces, states, and run outputs.

**Exit:** baseline JSON and README table committed; six set modes build and skip cleanly
without media; no emulator behavior change. **Phase 0 complete (2027-01-01):** all six
local modes ran on the reference host (`m2-perf-2027-01-01-win-x64.json`); Polystars and
Total Vice attract checksums match the existing `1DBCA925` / `BDE36783` anchors, and a
full 42,000 ms Polystars scripted run reproduced the `0x727BC213` final frame hash.
Counters/timings are covered by `M2PerformanceCounterTests` (differential state equality
with profiling enabled). Skip-clean behavior is verified for all six set modes with an
empty `--media-root` and for a missing `--state-in` (skipped result, exit 0; `--baseline`
ignores skipped results), while a missing explicit `--rom-zip`/`--chd` remains an error.

### Phase 1 — Regression attribution and hotspot map (2–4 days)

- [x] Reproduce the 2027-01-01 baseline (5 runs) on the reference host and record
      variance. Warm medians: Polystars 31403.870 ms (0.510x), Total Vice 27816.062 ms
      (0.575x); synthetic machine 2346.920 ms; ~13% host CV with a +32% cold first run.
- [x] Attribute the December→January regression by benchmarking the candidate commits
      (`7991492f` / `0af2bc26` for the pre-PO/MMU optimized baseline, then `5afd5e47`,
      `a4d0341c`, `e9204258`, `7d368e2a`, `4d7d7851`) in a scratch worktree; record a
      per-commit wall-time and checksum table. Confirmed `a4d0341c` ("match PPC602 cache
      timing and save states") caused the 2.24x/2.25x regression; `4d7d7851` recovered
      ~18%, and current HEAD matches `4d7d7851` speed.
- [x] Capture CPU sampling profiles for Polystars and Total Vice (attract and gameplay
      states) plus one heavy window each for Battle Tryst (FMV) and Evil Night.
- [x] Inspect counters: interpreter vs JIT instruction share, fallback block reasons,
      translation fast/slow path counts, TLB/PO miss rates, JIT compile time, scheduler
      wakeups, TE/VDU/DMA/audio share.
- [x] Publish the ranked optimization ledger (item, cost share, expected gain, risk,
      phase) in the benchmark README or as a section of this plan, and fix Phase 2 scope
      from it.

**Exit:** ranked ledger checked in; at least one confirmed cause of the Dec→Jan
regression with measured attribution. **Phase 1 complete (2027-01-01):** tables, profiles,
counters, and the ranked ledger are in `benchmarks/FiveDo.M2.Benchmarks/README.md`
"Phase 1 results". Key ledger findings: interpreter under-threshold fallback (`ExecuteBlock`
13-38% of sampling, 96-99% of interpreter entries below the 16,384-hit threshold, compile
cost 3.3-10.5 ms), block dispatch/local chaining (265-624M dispatches per window, CPU2
local chaining ~0-1.8%), PO/TLB translation slow paths (4.5-60.4% of data translations),
DSPP `RunCycles` 10.9-21.8% of elapsed, and TE execution 7.4-32.9%.

### Phase 2 - PO/TLB/translation hot-path recovery (5-10 days)

Phase 1 fixed scope: target ledger items 1-2 (PO/TLB/translation fast paths, block-entry
guard/validation hoisting, and the under-threshold interpreter quick win), measured against
the warm reference medians (Polystars 0.510x, Total Vice 0.575x). Defer superblock/loop
linking to Phase 3 and TE/DSPP to Phase 4.

- [x] Block-level guard for PO/TLB/translation state: validate at block entry (or
      sequence entry) against generation counters, compile the direct fast path, and side
      exit on generation change instead of checking per instruction/access. Block-level PO
      fetch guards cache the validated translation signature, PO-cache generation, and
      fetch LRU way/bit; protection-only block entry avoids repeating
      `TryLookupProtectionOnlyCache`/BAT `TranslateAddress` for unchanged state and
      revalidates on translation/PO/TLB generation changes. Validation failure falls back
      to the normal entry path/recompile.
- [x] Compile data/fetch translation fast paths into JIT blocks (direct RAM access plus
      inline bounds/translation checks; call the slow path only on miss, MMU exception, or
      PO transition). JIT memory ops compile identity direct-byte paths and protection-only
      cache-validated paths with alignment/bounds/code-page guards and slow-handler side
      exits; the host-only inline-kind generation invalidates/recompiles delegates when
      translation context or bus observer state changes without serializing JIT state.
- [x] Cache block physical mapping/TLB entries; remove remaining translation-signature
      recomputation when unrelated `MSR` bits change; extend per-code-page write
      generation validation to PO translation state. Fetch guards use the existing
      translation signature and PO-cache generation; `MSR` changes outside
      IR/DR/PR/AP602 do not refresh the translation signature. Code-page write generations
      remain the checksum-validation authority.
- [x] Cover PO/TLB-heavy blocks in the JIT, or split them at guard side exits, so whole
      blocks stop falling back to the interpreter. Memory instruction specs carry width,
      signedness, update, indexed and store metadata into JIT emission; unsupported or
      guarded cases side-exit to the existing handlers instead of disabling whole-block JIT.
- [x] Pull forward the measured under-threshold interpreter quick win: lower/replace the
      16,384-hit compile threshold or compile hot blocks earlier. Phase 1 counters show
      96-99% of interpreter block entries are below threshold while JIT compile cost is only
      3.3-10.5 ms per run; keep the interpreter as oracle and preserve deterministic state.
      Measured threshold sweep (Polystars/Total Vice 400 f): 1,024 hits regressed ~5-10%
      (more short/cold blocks compiled and delegate overhead), 65,536 was neutral/slightly
      faster within noise, so 16,384 is retained; remaining interpreter entries are handled
      by the exact idle-loop fast path or deferred to Phase 3 opcode coverage.
- [x] Keep JIT compile bookkeeping off the hot path for already-compiled blocks and tune
      `JitCompileThreshold` only if measured warmup improves without compile-time cost.
      Hot-path block lookup/checksum validation is inlined, pure-inline JIT instruction
      groups batch PC/instruction/cycle bookkeeping, and the compile check remains behind
      the null-delegate path; no threshold change was justified by the sweep.

Guardrails: the interpreter remains the oracle; add/extend differential tests in
`PowerPc602BlockJitTests` and `PowerPc602ProtectionOnlyTests` for every new guard and side
exit; MAME trace/checkpoint hashes must stay identical; no state-format change.

**Exit (G1):** Polystars and Total Vice 950-frame attract ≥0.85x each with identical
checksums and all tests passing, or the §7 early escalation triggers.

**Phase 2 complete (2027-01-01):** G1 passed. Reference-host 950-frame attract medians of
five Release headless runs (warm-4): Polystars 950 f warm-4 median 15402.8 ms (1.039x; all-5 median 15457.6 ms, 1.035x;
warm range 15212.3-15688.0 ms; checksum `400BC8E8:400BDB04:1DBCA925`), Total Vice 950 f
warm-4 median 13831.3 ms (1.157x; all-5 median 13820.2 ms, 1.158x; warm range
13817.2-14049.6 ms; checksum `4005BD68:40010F0C:BDE36783`), about 2.0x faster than the
Phase 1 warm medians. Full solution suite passes 4,187/4,187 tests (including new
idle-loop, PO fetch-guard, and bus-observer differential tests); `dotnet format
--verify-no-changes` and `jb inspectcode` are clean; state version 31 is unchanged.
Speedscope/timings attribution: CPU1 non-TE + CPU2 is 40.0% of remaining wall time
(Phase 3 dispatch/JIT/interpreter/validation), TE execute 36.3%, DSPP 22.0% (Phase 4).

### Phase 3 - JIT coverage, linking, and loop acceleration (5-10 days)

- [x] Implement remaining JIT instruction support for hot unsupported opcodes measured in
      Phase 1; lower or replace the 16,384-hit compile threshold where measurements show
      warmup gains without regressions. Phase 3 added inline Add/Mullw/rlwinm (including
      rc), inline Branch/BranchConditional, Mtspr for every SPR, Sc, Rfi, and Group31
      handler coverage (Mcrxr, Mfsr/Mfsrin, Stwcx, Esa/Dsa, Tlbl*, Icbi/Dcbz, etc.);
      unsupported interpreter entries in the Polystars state window fell to 163 of 1.17M
      entries (~0.014%). A threshold sweep at 4,096 compiled 186 blocks instead of 23
      but did not reduce interpreter entries and was not retained; 16,384 remains.
- [ ] Compile superblocks and link static block successors directly across records.
      Partial: JIT blocks now self-loop in place for conditional branch targets
      (including CTR/CR exits) and share the existing deterministic window-local
      successor links; block dispatch/validation was shortened (inline StepCycle fast
      path, cold-path compile extraction, branchless mode, bus-observer event). Full
      cross-block superblock/direct-call chaining was deferred because G2 passed without
      it; carry it into Phase 4 only if profiling justifies the complexity.
- [x] Accelerate multi-block idle/spin loops with exact cycle accounting and explicit
      exit conditions (interrupt, scheduler slice end, TLB/PO/code generation change).
      Never approximate guest timing or interrupt latency. The Phase 2 canonical
      multi-block `MSR[POW]` idle loop remains; Phase 3 generalizes JIT conditional
      self-loops with exact slice, interrupt, and code-generation exits.
- [x] Ensure steady-state `M2Machine` benchmark reports zero managed allocations; trim
      remaining scheduler/dispatch overhead. With `--warmup 150`/`200` the synthetic
      machine benchmark reports `allocatedBytes: 0`; cold 180-frame runs include the
      one-time JIT delegate compile (~181 KB), and CPU mode reports 0. PO cache host
      arrays are allocated when protection-only mode is entered (state load/boot) before
      the measured window.
- [x] Apply any remaining CPU hot-path items from the Phase 1 ledger. Dispatch/validation
      hot paths, exact hook for JIT compilation, DAC ring-buffer/event and incremental
      source-index work, DSPP operand-template cache and bulk skip-cycle handling,
      and TE span/texture/blend fast paths were added to close G2 and the 30 s gates;
      remaining TE/DSPP/FMV work stays in Phase 4.

**Exit (G2):** synthetic CPU ≥2.5x baseline (~≥120 MIPS), synthetic machine ≥3.0x
real-time; Polystars and Total Vice gated scenarios ≥1.00x; at least 4 of 6 arcade sets
≥0.95x in 30 s windows; hashes identical and differential tests clean. Otherwise the
§7 native gate applies.

**Phase 3 complete (2027-01-02): G2 PASS.** Release 5-run medians on the reference host:
synthetic CPU 58.874 ms / **154.4 MIPS** (3.20x the 188.646 ms baseline; min 55.586 ms /
163.5 MIPS; checksum `40001010:6A5A2920`, 0 allocated bytes); synthetic machine 628.6 ms /
**4.8238x real time** (3.45x faster than baseline; checksum
`FFF00118:FFF00118:C0CA990`); steady-state `--warmup 150`/`200` reports 0 allocated
bytes. Polystars 950-frame attract median 11427.9 ms (**1.4004x**, range
11281.7-11606.2 ms, checksum `400BC8E8:400BDB04:1DBCA925`) and Total Vice 950-frame
attract median 11658.6 ms (**1.3727x**, range 11406.4-11746.1 ms, checksum
`4005BD68:40010F0C:BDE36783`), both above 1.00x and ~1.2-1.35x faster than Phase 2. All
six 30 s windows are ≥0.95x (five ≥1.0x): Polystars 1.1458x, Total Vice 1.1294x,
Battle Tryst 1.1991x, Heat of Eleven 0.9675x, Evil Night 1.4638x, Hell Night 1.2897x,
with all six checksums identical to the pre-change runs. Gameplay-window handoff:
Total Vice 28-40 s is already 1.0413x (`1A1A395F`), Polystars 28-42 s is 0.8347x
(`727BC213`, TE 48.8% + DSPP 26.7% of wall) for Phase 4. M2 tests pass 267/267
(including the new conditional-self-loop, inline arithmetic/branch, sc/rfi, Group31
handler, and DSPP template-cache tests); full solution suite, `dotnet format
--verify-no-changes`, and `jb inspectcode` (0 warnings) are clean; state version 31 is
unchanged. G2 does not trigger the §7 native fallback; proceed to Phase 4.

### Phase 4 — Per-title gameplay/FMV windows and remaining subsystems (5–10 days)

- [x] Measure every §5 scenario from local save states, then run one full boot-to-window
      pass per title. Measured all A/B/C windows with five-run medians from boot or local
      states and ran one 0-to-window-end boot pass per title; results and checksums are
      recorded in the benchmark README. Evil Night and Hell Night 0-44 s attract/start
      windows are included as context; their 44-65 s gameplay windows are the gated
      scenarios.
- [x] Profile and optimize only what the measurements justify: TE texture/blend paths,
      VDU raster register polling, audio/CDE DMA batching, DSPP/YMZ mixing, MPEG-1 decode
      for Battle Tryst FMV, scheduler/device accesses. Phase 4 added the DSPP cached FIFO
      DMA-ready mask, compact operand templates, bulk skip-cycle consumption, and exact
      dominant FIFO poll-loop acceleration; no-work scheduler early returns; TE simple
      index-PIP point/bilinear fast paths, packed bilinear math, full-range sampler
      clamp elision, single-load/stores for tram words, broader texture-blend and
      destination-blend fast paths, precomputed destination pipeline state (blend
      coefficient selectors, dither table, alpha selection, ALU op/shift, discard/clip
      flags), full-mask destination write paths, and specialized span dispatch; CPU
      runtime global block-link caching (deterministically normalized on load and before
      save) plus inline Normal-timing block execution.
- [x] Re-measure all scenarios; ensure no scenario regresses more than 10% against the
      baseline. Every gated §5 scenario is now at or above 1.18x median; all attract
      windows and synthetic workloads improved versus Phase 3 and the committed baseline.
      No scenario regressed.
- [x] Keep every optimization checkpoint-neutral and covered by existing/new M2 tests.
      Added `Dspp_FifoPollLoopAccelerationPreservesStateAndCycles`; frame hashes, MAME
      anchors, save/resume byte equality, and state version 31 are unchanged.

**Exit:** every gated §5 scenario ≥1.00x (median of 5, target ≥1.15x), full suite green.

**Phase 4 complete (2027-01-02): exit met.** Five-run medians on the reference host
(all ≥1.15x target): Polystars A 2.067x / B 1.6955x, Total Vice A 2.0756x / B 1.8184x,
Battle Tryst A 1.7905x / B 1.1896x, Heat of Eleven A 1.8378x / B 1.4423x / C 1.1921x,
Evil Night gameplay 1.6948x, Hell Night gameplay 1.528x, with Evil/Hell 0-44 s attract
windows at 2.4422x / 1.9312x. Single pass-through boot-to-window runs are 1.55-2.19x.
Synthetic five-run medians improved to 55.53 ms CPU (~163.7 MIPS), 24.16 ms solid TE,
8.97 ms textured TE, and 531.48 ms / 5.71x synthetic machine with unchanged checksums.
Full solution suite 4193/4193 tests pass (M2 268/268), `dotnet format --verify-no-changes`
and `jb inspectcode --severity=WARNING` are clean (0 warnings), state version 31 is
unchanged, and save/resume state bytes remain identical. §5 frame-hash anchors and
benchmark baseline checksums are unchanged; the heatof11 B 24-65 s benchmark checksum
`...:ED58B97D` matches the pre-Phase-4 run while the full suite validates all anchors
including 65,000 ms `0x63427FFB`.

**Post-Phase-4 optimization follow-up (2027-01-02):** two hot-path passes over the
remaining phase-4 profiles. First pass: `ExecuteBlock` ref-readonly instruction access
and entry-only invalidation check, cached current CPU mode, DSPP pending-skip hoist and
operand skip accumulation, TE perspective simple-sampler/blend-mode hoisting,
constant-W `TexCoordGenPerspective`, mode-7 point span loop, span-batched DbStatus
writeback and texel-read statistics, inlined TE RAM/tram/blend helpers, dedicated
FastMode 0 path, and aligned PIP word stores. Second pass: `M2Bus.NotifyCodeWrite`
skips both per-CPU code-write observers for main-RAM stores to pages with no compiled
code (guest state and code-page invalidation unchanged); DSPP `ExecuteOne`/
`ParseOperands` return operand skip cycles directly so `_skipCycles` stays off the
per-instruction path; and TE uses direct byte-addressed tram texel reads for depths
8/6/2/4/1/16/32 with a depth-batched four-texel bilinear fetch and hoisted tram/PIP
array references in point and bilinear samplers. Paired A/B runs against the first-pass
build measured Heat of Eleven C -5.8%, Hell Night B -4.7%, Battle Tryst B -0.9%, and
Polystars B -0.7%. Re-sweep five-run medians improved 4.4-12.9% versus Phase 4 on every
scenario: Polystars A 2.2456x / B 1.9393x, Total Vice A 2.1715x / B 1.9269x, Battle
Tryst A 1.9648x / B 1.3305x, Heat of Eleven A 2.0472x / B 1.6552x / C 1.3237x, Evil
Night attract 2.6187x / gameplay 1.8293x, Hell Night attract 2.1645x / gameplay
1.7169x. Synthetic medians: CPU 53.42 ms (~170.2 MIPS), solid TE 25.15 ms, textured TE
8.86 ms, machine 528.57 ms / 5.74x; clean reruns after the second pass reached CPU
53.11 ms, solid 25.20 ms, textured 8.75 ms, machine 522.38 ms / 5.80x amid host noise.
Full solution suite 4193/4193 and M2 268/268 pass; format and InspectCode clean; state
version 31 and all checksums/anchors unchanged.

### Phase 5 — Validation, documentation, and closure (3–5 days)

- [x] Final 5-run acceptance sweep on the reference host; record minimum-host/second-host
      result if available.
- [x] Run release gates: Release build, full test suite, `dotnet format` verify,
      InspectCode warning gate, M2 media-free selftests, bundle smoke (Windows + Linux at
      minimum), desktop smoke with real-time Polystars and one additional title, audio
      pacing check.
- [x] Commit the final baseline JSON; update [Compatibility.md](Compatibility.md) §10.41,
      [KnownIssues.md](KnownIssues.md), [Status.md](Status.md), `ImplementationPlan.md`
      M2-B, and the benchmark README table with per-title results, host spec, and
      remaining non-arcade gaps.
- [x] Verify state version/determinism unchanged (or bump the state version only if
      serialization genuinely changed, which this plan does not expect).

**Exit:** M2-B done-when line satisfied; plan closed or remaining gaps explicitly
documented.

**Phase 5 complete (2027-01-02): exit met; M2-B closed.** Final five-run acceptance
sweep at commit `ca654750` on the reference host measured 1.3176x-2.6372x median across
all 13 gated scenarios (worst single run 1.3056x): Polystars A 2.2465x / B 1.9367x, Total
Vice A 2.1820x / B 1.9476x, Battle Tryst A 1.9790x / B 1.3176x, Heat of Eleven A 1.9971x /
B 1.6447x / C 1.3287x, Evil Night attract 2.6372x / gameplay 1.8434x, Hell Night attract
2.0975x / gameplay 1.7091x. Cold boot-to-window passes are 1.7579x-2.3840x. Synthetic
five-run medians are CPU 53.80 ms (~169.0 MIPS; clean best 53.47 ms / ~170.0 MIPS), solid
TE 26.39 ms (clean best 25.52 ms), textured TE 9.28 ms (clean best 8.83 ms), and machine
533.10 ms / 5.69x (clean best 527.89 ms / 5.74x). Final baseline JSON:
`benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json` (passes the
`--baseline` gate at 15%; the 2027-01-01 baseline remains for history). No second x64
host was available for the optional minimum-host check. Release gates passed: Debug and
Release builds 0 warnings/0 errors, Debug and Release suites 4,193/4,193, M2 268/268,
format clean, InspectCode 0 warnings, CLI selftest 21/21 (6/6 M2 checks), `m2 smoke`
save/resume match on all six sets, and win-x64/linux-x64 bundle smoke (CLI selftest and
frontend `--smoke-test`, no PDB/XML, `docs/M2-Notices.md` present). The desktop
`M2SessionRunner`/`M2CoreAudioSink` pacing check after 4 s warmup over 10 s measured
Polystars 59.373 fields/s (1.0002x) / 44,105.5 audio frames/s and Total Vice 58.885
fields/s (0.9920x) / 43,691.7 audio frames/s, both with 0 dropped samples, 0 underruns,
and 0 AL errors on OpenAL Soft's null device (no default playback endpoint in the
automated session). State version 31, determinism, save/resume bytes, and all checkpoints
are unchanged. Residual gaps are outside M2-B: `M2-A` title depth/NVRAM and World Soccer
JAA media, `M2-C` decision-gated hardware extensions, `M2-D` release-tag bundle evidence,
`M2-E` home media/PAL edges, plus deferred cross-block superblock/direct-call linking and
no real-device desktop audio soak.

**Post-Phase-5 optimization pass (2027-01-02, commit `5e634b85`):** span-level generic
destination writers and dedicated 32bpp fast destination writers (replacing per-pixel
fast-mode dispatch and the general blend path for 32bpp non-blend pipelines); inlined
bilinear simple-pip sampling in the affine Mode 1 and PerspectiveZ Blend 3/7 loops with
hoisted sampler fields/tram/PIP references; 4096-byte bilinear SSB threshold table;
depth-specialized point samplers; branchless `TexCoordGen` shift clamp; and DSPP
precomputed static operand templates. Five-run medians: Polystars A 2.2831x / B 1.9124x,
Total Vice A 2.2248x / B 2.0805x, Battle Tryst A 1.9885x / B 1.3512x, Heat of Eleven A
2.1271x / B 1.7008x / C 1.3408x, Evil Night attract 2.7817x / gameplay 1.9322x, Hell
Night attract 2.2258x / gameplay 1.7976x. Twelve of 13 scenarios improved 0.5-6.4% over
the Phase 5 medians; Polystars B was +1.3% within host variance (paired A/B -1.0%).
Synthetic solid TE fell from 26.39 ms to 10.32 ms and textured point TE from 9.28 ms to
5.35 ms; CPU/machine were flat (54.37 ms; 535.28 ms / 5.665x) with unchanged checksums.
Full Debug and Release suites 4,193/4,193, M2 268/268, format/InspectCode clean, state
version 31 unchanged. Rejected experiments (compressed TRAM write buffering, lower JIT
threshold, forced blend/TexCoordGen inlining, 64-bit bilinear packing, DSPP stamp/unroll
micro-edits) were reverted after measurement.

**Second post-Phase-5 optimization pass (2027-01-02, commit `d153ff87`):** unsigned
endpoint check in `RangeWithin`; solid-shaded Z-blend span specialization (Kind 12);
per-span destination-writer dispatch for point/blend 7 and bilinear/blend 3/7
PerspectiveZ spans (Kinds 13-15); inlined cached static-operand template path
(`ParseOperandsFast`) for DSPP arithmetic and single-operand load/store instructions; and
a scheduler abort-check early-out. Five-run medians: Polystars A 2.3457x / B 1.9073x,
Total Vice A 2.3321x / B 2.1440x, Battle Tryst A 2.0483x / B 1.3689x, Heat of Eleven A
2.1354x / B 1.7297x / C 1.3564x, Evil Night attract 2.9034x / gameplay 2.0396x, Hell
Night attract 2.4152x / gameplay 1.8999x. Twelve of 13 scenarios improved 0.4-7.8% over
the `5e634b85` medians; Polystars B was +0.3% within host variance (paired TC0 A/B
-0.2%); the worst single run was 1.3318x. Synthetic medians: CPU 53.73 ms (~169.2 MIPS),
solid TE 9.70 ms, textured point TE 5.25 ms, machine 538.00 ms / 5.636x. All checksums,
frame hashes, allocations, and state version 31 are unchanged. Full Debug and Release
suites 4,193/4,193, M2 268/268, format/InspectCode clean, and the baseline gate passes at
15% for synthetic and all six local 950-frame attract modes. Forcing
`AggressiveInlining` on internal `FlushTiming` regressed Heat/Polystars by 2.8-3.8% in
paired TC0 runs and was reverted.

**Third post-Phase-5 optimization pass (2027-01-02, commits `488dc39b` / `29f4870d`):**
per-triangle destination-writer dispatch into a generic `WalkEdgesCore<TWriter>` scanline
loop (removing per-span `WalkSpan` frames/wrappers) and entire-zero-length span skipping;
point PerspectiveZ blend 1/3 span kernels with per-writer dispatch; depth-specialized
bilinear texel readers selected once per span for PerspectiveZ Blend 7/3 and Affine
Mode 1; compressed TEXLOAD full-word constant/transparent runs (6-bit and 8-bit TRAM) plus
bulk MMDMA TRAM/PIP copies; DSPP inline data-RAM fast paths, local arithmetic operand
index, and `ParseOperandSlots`/unrolled static-operand copy preserving exact save-state
bytes; and removal of the redundant interpreter `Normal` scheduler-abort poll. Paired TC0
A/B medians against `1fb32fce` improved polystar-B -3.2%, totlvice-B -5.9%, btltryst-B
-4.1%, heatof11-C -3.8%, evilngt-B -3.5%, and hellngt-B -3.6%. The five-run absolute sweep
ran while an unrelated host batch (`XGrid` core-select plus intermittent builds) was
active; synthetic CPU measured 59.17 ms (~153.7 MIPS) versus 53.73 ms (~169.2 MIPS) on
the quiet host, depressing absolute medians roughly 5-10% (raw medians 1.26x-2.68x, all
checksums unchanged). Default-runtime paired B runs still measured polystar-B -2.8%,
totlvice-B -2.9%, evilngt-B -4.8%, and hellngt-B -6.3%. Full Debug/Release suites
4,193/4,193, M2 268/268, format/InspectCode clean, state version 31 and all checksums
unchanged; save states at 500 ms were byte-identical to the pre-pass commit on all six
sets, and the 15% baseline gate passes for synthetic and (with isolated processes) all six
local 950-frame attract modes. Rejected after measurement: JIT RAM `Unsafe`/endian-swap
rewrite (neutral to +0.4%), removing the per-block abort poll (neutral/slightly worse),
`TexCoordGenPerspectiveW` (heat-C +0.8%), and cached DSPP arithmetic decode metadata
(neutral to +0.6% Evil Night).

---

## 4. Profiling steps

Use sampling for attribution (it does not distort frame timing) and counters for
interpreter/JIT/cache shares. Subsystem timers are for attribution only and must be
disabled for acceptance timing.

1. **Build Release and capture the synthetic baseline:**

   ```powershell
   dotnet build 5DO.sln -c Release
   dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- --mode all --json
   ```

2. **Capture local-media baselines** (media paths default to `G:\MAME`; override with
   `--rom-zip`/`--chd` when needed):

   ```powershell
   dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- --mode polystar --frames 950 --render --json
   dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- --mode totlvice --frames 950 --render --json
   ```

   Run workloads sequentially, never alongside a build or test run. Store outputs under
   `artifacts/m2-bench/`.

3. **Create gameplay-window save states locally** (gitignored, never committed): run the
   CLI with the title's input script to the checkpoint frame/time and `--state-out`, or
   use the test harness. Example shape:

   ```powershell
   dotnet src/FiveDo.Cli/bin/Release/net11.0/FiveDo.Cli.dll m2 run polystar.zip --disc 623jaa02.chd `
     --input-script artifacts/m2-bench/polystar-input.txt --frames 830 --state-out artifacts/m2-bench/polystar-28s.m2state --json
   dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- `
     --mode polystar --state-in artifacts/m2-bench/polystar-28s.m2state --input-profile polystar-gameplay --frames 830 --json
   ```

   At least once per gate, also run the full boot-to-window path without a state to rule
   out JIT-warmup artifacts.

4. **CPU sampling profile:**

   ```powershell
   dotnet-trace collect --profile dotnet-sampled-thread-time --output artifacts/m2-bench/polystar.nettrace -- `
     dotnet benchmarks/FiveDo.M2.Benchmarks/bin/Release/net11.0/FiveDo.M2.Benchmarks.dll --mode polystar --frames 950 --json
   dotnet-trace report artifacts/m2-bench/polystar.nettrace topN --number 50 --inclusive
   ```

   On .NET 9+ Windows tooling use `dotnet-sampled-thread-time` (`cpu-sampling` is
   collect-linux only). Sampling overhead and idle thread-pool stacks dilute absolute
   percentages; use it to rank methods and use `--timings`/`--counters` for quantitative
   shares. Convert to SpeedScope or use PerfView on Windows as needed.

5. **Counters in benchmark `--json` with `--counters`** (host-only; never serialized;
   opt-in because per-block counters add measurable overhead, so use them for attribution
   rather than gate timing):
   - `PowerPc602`: instructions, cycles, block-cache lookups/hits/misses, JIT blocks
     compiled and compile milliseconds, JIT block entries, self-loop entries,
     interpreter fallback blocks and top fallback reasons/opcodes, TLB
     lookups/refills/misses, PO/translation fast-path hits and slow-path calls, code-write
     invalidations, block recompiles. Existing `JitBlocksCompiled`, `JitCompileTime`, and
     `InstructionsExecuted` are the starting point.
   - Machine/scheduler: scheduler events/ticks, slice wakeups, interrupts, device
     accesses.
   - Optional subsystem timers behind an explicit flag (`--timings`): CPU1, CPU2,
     scheduler/devices (`schedulerMs` plus per-timer `timerMs` and grouped
     `audioMs`/`vduMs`/`teTimerMs`/`mpegMs`/`cdMs`/`dmaMs`/`rtcMs`/`ppcDecrementerMs`/
     `otherTimerMs`), VDU render, TE execute, and DSPP. Categories may nest; timer
     callbacks run inside `schedulerMs` and TE execution runs inside CPU time.

6. **Commit attribution:** in a scratch worktree, build each candidate commit (and use
   that commit's benchmark mode or the simplest available local mode), run Polystars and
   Total Vice 950 frames, and record commit hash, wall time, and checksum. Do not mutate
   the working tree during timing runs.

7. **Ledger update:** after each phase, append measured before/after rows, host info, and
   checksums to the benchmark README or the ledger section so every claim has evidence.

---

## 5. Acceptance benchmarks per title

All scenarios run headless (no frame sink) for timing; add one `--render` run per title
for present-path reassurance. Use local save states at the window start for fast
iteration, and one full boot-to-window run per title for gate evidence. Input profile
names/timelines mirror the existing tests; anchors are frame hashes from those tests
(`M2GameplayCheckpointTests`, `M2HeatOfElevenGameplayTests`,
`M2HeatOfElevenJapanGameplayTests`, `M2EvilNightGunTests`, `M2HellNightGunTests`, and
the benchmark README). Frame-hash anchors below are at the named emulated millisecond.

| Set / title | Media | Gated scenario window | Input timeline | Hash anchors |
|---|---|---|---|---|
| `polystar` — Tobe! Polystars | `polystar.zip`, `polystar/623jaa02.chd` | **A:** boot/attract 0–16 s (950 frames). **B:** Stage 1 gameplay 28–42 s | B: coin 16.0–16.3 s, start 17.0–17.3 s, A 24.0–24.3 s, right 40.0–41.0 s (`PolystarInput`) | A: 950-frame checksum hash `1DBCA925`, 15,000 `0x205EBAE7`. B: 28,000 `0x9731611B`, 30,000 `0x79C416A9`, 40,100 `0x2D48FFC3`, 40,500 `0xB2A4C3D7`, 41,000 `0xD34DBF71`, 41,500 `0x7347D66F`, 42,000 `0x727BC213` |
| `totlvice` — Total Vice (EBA) | `totlvice.zip`, `totlvice/639eba01.chd` | **A:** boot/attract 0–16 s (950 frames). **B:** STORE ROBBERY gameplay 28–40 s (or 24–40 s incl. level select) | B: coin 16.0–16.3 s, start 17.0–17.3 s and 28.0–28.3 s (`TotalViceInput`) | B: 15,000 `0xBDE36783`, 24,000 `0x28E87203`, 30,000 `0x28E87203`, 35,000 `0x57FDEC9B`, 40,000 `0x1A1A395F` |
| `btltryst` — Battle Tryst | `btltryst.zip`, `btltryst/636jac02.chd` | **A:** attract/live FMV 0–22 s (FMV starts ~15.2 s at ~30 pictures/s). **B:** character select/VS/Stage 1 22–30 s | B: coin 17.0–17.3 s; start 18.0–18.3, 20.0–20.3, 21.5–21.8, 23.0–23.3 s; buttons 20.5–21.0 and 22.0–22.5 s (`BattleTrystInput`) | A: 20,000 `0x3A3815AF`, 22,000 `0x7AE1E4BA`. B: 26,000 `0x3AC2635E`, 28,000 `0x5B52042A`, 30,000 `0xA9D9EAAA` |
| `heatof11` — Heat of Eleven '98 | `heatof11.zip`, `heatof11/703eaa02.chd` | **A:** attract/team select 0–24 s. **B:** Brazil path through match kickoff 24–65 s. **C:** Japan path 56–70 s | B: coin 24.0–24.2, start 25.0–25.2, A 27.0–27.2 s (`HeatOfElevenGameplayTests`). C: coin/start 24.0–25.2, down 26.0–27.4, right 27.4–27.8, A 28.0–28.2 s (`M2HeatOfElevenJapanGameplayTests`) | A/B: 24,000 `0xE253CA9C`, 25,000 `0x3C987BAE`, 26,000 `0x9691B387`, 30,000 `0xAB9901F3`, 38,000 `0x7BC5F628`, 40,000 `0xD6458812`, 42,000 `0x1F363933`, 58,000 `0x1CD02B19`, 60,000 `0x21ABFF30`, 63,000 `0xA62B9B43`, 65,000 `0x63427FFB`. C: 56,000 `0xD7D46CA7`, 58,000 `0xDDD8B6E6`, 60,000 `0xE4E433A6`, 61,000 `0x84F672E7`, 62,000 `0x8B764B59`, 65,000 `0x19D065F4`, 68,000 `0x0E87AC7B`, 70,000 `0xB2B8BEEC` |
| `evilngt` — Evil Night | `evilngt.zip`, `evilngt/810uba02.chd` | Attract/start 0–44 s; **gated gameplay** light-gun Chapter 1 44–65 s (trigger timeline) | coin 24.0–24.2, start 25.0–25.2 s; trigger 44,000 ms + 100 ms pulse every 500 ms through 65 s (`M2EvilNightGunTests`) | 46,000 `0x14577AD3`, 48,000 `0xA6D19921`, 50,000 `0x3070F75D`, 52,000 `0x77E96C6D`, 55,000 `0xD3EF5A59`, 58,000 `0xFC740D67`, 60,000 `0xF0299AB9`, 63,000 `0xE8818DF3`, 65,000 `0x918E673F` |
| `hellngt` — Hell Night | `hellngt.zip` + parent `evilngt.zip`, `evilngt/810eaa02.chd` | Same as Evil Night: gameplay 44–65 s | coin 24.0–24.2, start 25.0–25.2 s; trigger 44,000 ms + 100 ms pulse every 500 ms (`M2HellNightGunTests`) | 44,000 `0xA0C08FB5`, 46,000 `0xE156FC5D`, 48,000 `0x16E62EF4`, 50,000 `0x4E6EEB14`, 52,000 `0xF9ED835C`, 55,000 `0xFEF1B193`, 58,000 `0xBF71FBEA`, 60,000 `0x2875BE20`, 63,000 `0x4F959D75`, 65,000 `0xC586889E` |
| `World Soccer Championship JAA` | raw cue/bin with Heat board | **Not gated:** stops at black-screen `DEVICE CHECK (VER.: JAA)`; blocked by `M2-A` compatibility media | — | Run once at end as a sanity check; report but do not gate |

**Pass rules:**

- Every gated scenario A/B/C above runs at ≥1.00x median of 5 on the reference host
  (worst single run ≥0.95x); goal is ≥1.15x median headroom.
- Every listed frame-hash anchor and the benchmark checksum must match exactly.
- `m2 smoke` save/resume round-trip passes for each title; full solution tests, format,
  InspectCode, and bundle selftests pass.
- No gated or non-gated scenario regresses more than 10% in ms/frame versus the
  pre-change baseline once the baseline gate is tightened (threshold to be set from
  measured host variance in Phase 0/1, starting at 15%).
- Allocation target: zero managed allocations per emulated frame in steady-state
  `M2Machine` runs (frame/data-loading allocations outside the timed region are
  acceptable and reported).
- Optional acceptance check: desktop `MainWindow` M2 presentation for Polystars and one
  other title keeps up at real-time pacing with audio and no queue starvation.

---

## 6. Benchmark harness and gate changes (summary)

- `benchmarks/FiveDo.M2.Benchmarks` gains all-six-set modes, `--state-in`,
  `--input-profile`, optional `--timings`, and host/counter metadata in `--json`; local
  media and states stay user-local and gitignored.
- Commit a reference-host baseline JSON under `benchmarks/FiveDo.M2.Benchmarks/baselines/`;
  the `--baseline` checker verifies both checksum equality and ms/unit regression.
- Media-free CI continues to run synthetic workloads and checksum/regression checks;
  media-gated scenarios skip cleanly on CI and are recorded from local reference-host
  runs (with commands and host spec) in the benchmark README and Compatibility.md.
- Keep acceptance medians over 5 runs and a separate short warmup; do not mix benchmark
  runs with builds/tests or concurrent background workloads.

---

## 7. Go/no-go gate for native fallback

**Principle:** stay pure C# unless the gates miss. A native sidecar is only considered
through a time-boxed spike, and is only adopted with an explicit owner decision recorded
in [ImplementationPlan.md](ImplementationPlan.md) and architecture/licensing docs.

### Gate G1 — end of Phase 2 (target ≤3 calendar weeks)

- **Pass:** Polystars and Total Vice 950-frame attract both ≥0.85x with identical
  checksums/all tests passing, and profiling attributes ≥40% of remaining wall time to
  Phase 3 JIT/dispatch/loop items → continue Phase 3.
- **Fail:** either title <0.75x, or both <0.85x with <40% of remaining time attributable
  to Phase 3 work → hold a profiling review. If the review finds no credible ≥1.5x path
  within the Phase 3 timebox, trigger the native spike (§7.1) early while continuing
  non-CPU optimizations in C#.

### Gate G2 — end of Phase 3 (target ≤5 calendar weeks)

- **Pass conditions (all):**
  - Polystars and Total Vice gated scenarios ≥1.00x median of 5 (worst run ≥0.95x).
  - At least 4 of 6 arcade sets ≥0.95x on 30 s windows.
  - Synthetic CPU ≥2.5x baseline (~≥120 MIPS) and synthetic machine ≥3.0x real time.
  - Checksums/checkpoint hashes byte-identical; differential JIT/interpreter tests clean;
    no state-version change.
  - Estimated Phase 4 work ≤2 weeks to bring remaining playable titles to ≥1.00x.
- **Pass:** native fallback is rejected for this cycle; proceed to Phase 4.
- **Fail:** any of the first three conditions fails (or Polystars/Total Vice <1.00x) →
  trigger the native spike. If only one condition narrowly misses with a clear measured
  path, the owner may grant one extension of up to 5 engineer-days, then re-gate with the
  same conditions.

### 7.1 Native fallback spike (only if G1/G2 triggers it; timebox 10 engineer-days)

- **Scope:** isolated branch/worktree; prototype only the PowerPC 602 CPU behind a C ABI
  (no TE/DSPP/CD/MPEG rewrite). Use MAME `BSD-3-Clause`-derived semantics/sources or a
  new C/C++ port; never translate MiSTer GPL-3 RTL/helpers. Reuse existing memory bus,
  determinism, and state boundaries; run the same synthetic and Polystars/Total Vice
  checkpoints.
- **Deliverables:** prototype core with matching checkpoints, wall-time comparison
  (native CPU-only and end-to-end vs best pure-C# build), and an integration note
  covering native packaging for all five bundles, state/interop boundary, licensing
  notices, and maintenance cost.
- **Adopt native only if all hold:**
  - End-to-end Polystars and Total Vice ≥1.5x the best pure-C# build and ≥1.15x real
    time on the reference host.
  - CPU is ≥60% of remaining wall time in the pure-C# build (otherwise a CPU rewrite
    cannot fix the bottleneck).
  - Frame hashes, save/resume round-trips, and differential tests are identical.
  - Integration estimate ≤8 engineer-weeks including win-x64, win-arm64, linux-x64,
    linux-arm64, and osx-arm64 bundles and CI; licensing is clean (MAME BSD-3
    attribution, no GPL-3 translation; update [M2-Notices.md](M2-Notices.md)/licensing
    docs).
- **Otherwise:** reject the native fallback, record the spike evidence, and continue
  pure-C# optimization. Estimated cost if adopted: 4–8 weeks integration plus ongoing
  multi-platform native artifact maintenance.

---

## 8. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Host timing noise / power-plan variance | Median of 5, fixed reference host, sequential runs, record variance; set threshold from measured variance |
| Accuracy regressions from JIT fast paths | Interpreter oracle + differential JIT tests; every step must keep MAME anchors/checksums identical |
| State/determinism drift | Keep caches/counters host-only; no state-format change without version bump; save/resume parity tests |
| CI cannot run media scenarios | Synthetic media-free gates in CI; local reference-host acceptance runs with commands/host recorded |
| Gameplay windows heavier than attract | §5 state-based windows measured per phase; full boot-to-window run at each gate |
| Scope creep into TE rewrite or GPU work | Phase 4 limited to profile-driven fixes; TE/VDU/DMA work only with measured share |
| Native fallback cost/packaging/licensing | Strict §7 gate, timebox, owner decision, per-RID packaging estimate before any integration |
| Platform differences (ARM64/etc.) | Gate only the defined reference host; record other hosts opportunistically without claiming full speed |

---

## 9. Tracking and artifacts

- Local artifacts (gitignored): `artifacts/m2-bench/{runs,traces,states,hotspots.md}`.
- Committed: baseline JSON under `benchmarks/FiveDo.M2.Benchmarks/baselines/`, benchmark
  README numbers/host spec/hotspot ledger, and the doc updates listed in Phase 5.
- Update `ImplementationPlan.md` M2-B remaining items as each phase closes, and record
  G1/G2/spike outcomes there with measured evidence.
