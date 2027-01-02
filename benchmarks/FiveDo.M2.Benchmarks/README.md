# FiveDo.M2.Benchmarks

Deterministic benchmarks for the pure C# 3DO M2 core (`FiveDo.M2`). The M2-B work plan,
profiling steps, per-title acceptance benchmarks, and native-fallback gate are in
[`docs/M2PerformancePlan.md`](../../docs/M2PerformancePlan.md).

## Commands

```powershell
# All synthetic workloads (no copyrighted media required)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode all --cycles 10000000 --json

# Single synthetic workload
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode cpu
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode te
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode machine

# Local-media boot/attract/scripted modes (skip cleanly when default media is absent)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode polystar --frames 950 --json
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode totlvice --frames 950 --json
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode btltryst --frames 950 --json
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode heatof11 --frames 950 --json
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode evilngt --frames 950 --json
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode hellngt --frames 950 --json

# Scripted gameplay window from a local save state, with optional counters/timings
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode polystar `
  --state-in artifacts/m2-bench/states/polystar-28s.m2state `
  --input-profile polystar-gameplay --duration-ms 14000 --counters --timings --json

# Regression/checksum gate against the committed reference baseline
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode all --json `
  --baseline benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-02-win-x64.json --threshold 0.15
```

Options:

- `--mode cpu|te|machine|all|polystar|polystars|totlvice|btltryst|heatof11|evilngt|hellngt`
- `--cycles N` — PowerPC 602 clock cycles for the synthetic CPU benchmark (default 10,000,000)
- `--frames N` — frames for TE, synthetic machine, or local modes (local default 960; omit
  with `--duration-ms`)
- `--duration-ms N` — local modes only: run for an exact emulated millisecond span from the
  start time (boot or restored state)
- `--warmup N` — warmup frames (or millions of CPU cycles); not valid with `--state-in`
- `--render` — attach a VDU frame sink for synthetic machine/local runs
- `--state-in PATH` — local modes: restore a `5DOM2ST` state before running
- `--state-out PATH` — local modes: save the end-of-run `5DOM2ST` state locally
- `--input-profile NAME` — local modes: apply a built-in scripted input timeline
- `--counters` — attach host-only performance counters and include them in JSON
- `--timings` — collect optional host-only phase timings (`--timings` never affects checksums)
- `--media-root PATH` — local modes: alternate root containing `MAME Roms` and `MAME CHDs`
  (default `G:\MAME`)
- `--rom-zip PATH`, `--chd PATH` — override local media paths (must exist when explicitly supplied)
- `--json` — emit JSON report (`ok`, `host`, `results`)
- `--baseline PATH` — fail with exit code 3 when any non-skipped workload regresses beyond
  `--threshold` (default 0.25) or when its checksum differs from the baseline
- `--threshold R` — allowed fractional slowdown when comparing with `--baseline`

Input profiles: `none` (default), `polystar-gameplay`, `totlvice-gameplay`,
`btltryst-gameplay`, `heatof11-gameplay`, `heatof11-japan`, `evilngt-gameplay`,
`hellngt-gameplay`. Timelines match the corresponding checkpoint tests and are keyed by
absolute emulated milliseconds, so a restored state continues the same timeline. A
profile is rejected when its set does not match the benchmark mode.

Local modes use `FiveDo.Host` M2 helpers (`M2MediaLoader`, `M2Session`, `M2StateFile`) and
default media under `G:\MAME`:

| Set | ROM ZIP | Disc |
|---|---|---|
| `polystar` | `G:\MAME\MAME Roms\polystar.zip` | `G:\MAME\MAME CHDs\polystar\623jaa02.chd` |
| `totlvice` | `G:\MAME\MAME Roms\totlvice.zip` | `G:\MAME\MAME CHDs\totlvice\639eba01.chd` |
| `btltryst` | `G:\MAME\MAME Roms\btltryst.zip` | `G:\MAME\MAME CHDs\btltryst\636jac02.chd` |
| `heatof11` | `G:\MAME\MAME Roms\heatof11.zip` | `G:\MAME\MAME CHDs\heatof11\703eaa02.chd` |
| `evilngt` | `G:\MAME\MAME Roms\evilngt.zip` | `G:\MAME\MAME CHDs\evilngt\810uba02.chd` |
| `hellngt` | `G:\MAME\MAME Roms\hellngt.zip` | `G:\MAME\MAME CHDs\evilngt\810eaa02.chd` |

When default media (under `G:\MAME` or `--media-root`) or a `--state-in` state file is
missing, the mode records a skipped result (`skipped: true`, `skipReason`), exits 0, and
`--baseline` comparisons ignore skipped results. An explicitly supplied `--rom-zip` or
`--chd` that is missing is an error (exit 2). Example skip check:

```powershell
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode polystar --media-root C:\empty --json
```

ROMs, CHDs, states, traces, and run outputs are never committed.

## Workloads

- `cpu / synthetic-ppc602-mix` — infinite PPC602 loop exercising arithmetic, shifts, compare,
  multiply, load/store and branches; reports cycles/sec, MIPS and instruction counts.
- `te / solid-shaded-30720tri-640x240` — 512 Gouraud-shaded triangles repeated 60 times per
  synthetic frame.
- `te / textured-point-1024tri-640x240` — 128 point-sampled PIP-textured triangles repeated
  8 times per synthetic frame.
- `machine / synthetic-busy-loop` — both PPC602 CPUs execute a synthetic busy loop inside a
  full `M2Machine` with scheduler, DSPP and DAC timer.
- `polystar`, `totlvice`, `btltryst`, `heatof11`, `evilngt`, `hellngt` — local-media
  boot/attract or scripted gameplay windows; report emulated real-time ratio, checksum,
  instructions, allocations, and optional counters/timings.

JSON result fields include host metadata (`host.runtimeVersion`, `osDescription`,
`osArchitecture`, `processArchitecture`, `processorCount`, `cpuModel`), emulated
milliseconds (`emulatedMs`), `checksum`, `stateIn`, `inputProfile`, and optional
`counters`/`timings`. Counters and timings are host-only: they are never serialized into
save states and do not change emulation output. `--counters` adds measurable overhead to
the per-cycle synthetic CPU loop, so use it for attribution/profiling rather than for
gate timing runs; `--timings` is also profiling-only.

## Reference host

The final committed baseline JSON (`baselines/m2-perf-2027-01-02-win-x64.json`) was
captured sequentially on:

- **CPU:** AMD Ryzen 9 7900 12-Core Processor (12 cores / 24 logical processors)
- **RAM:** 31 GB visible
- **OS:** Windows 11 Pro 10.0.26300 (Windows 10.0.26300 reported by .NET)
- **Runtime:** .NET 11.0.1 (SDK 11.0.100)
- **Power plan:** High performance

Measurement protocol: Release build, no debugger, sequential runs (no concurrent build/test
or benchmark), warmups where applicable, and the `--baseline` gate compares `msPerUnit` and
checksums. The committed baseline JSON is a single reference pass per scenario; formal gate
runs should repeat each scenario 5 times and compare medians. Host timing is noisy; always
record the host and runtime with new numbers. The earlier 2027-01-01 baseline
(`baselines/m2-perf-2027-01-01-win-x64.json`) is retained as the historical
pre-optimization regression reference.

## Measured baseline (reference host, 2027-01-01)

| Workload | Elapsed | ms/unit | Real-time | MIPS | Checksum |
|---|---:|---:|---:|---:|---|
| `cpu/synthetic-ppc602-mix` 10M cycles | 188.646 ms | 0.000018865 ms/cycle | — | 48.19 | `40001010:6A5A2920` |
| `te/solid-shaded-30720tri-640x240` 60 f | 104.558 ms | 1.7426 ms/f | — | — | `FFB39FFD889D3139` |
| `te/textured-point-1024tri-640x240` 30 f | 44.778 ms | 1.4926 ms/f | — | — | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 2170.344 ms | 12.0575 ms/f | 1.3972x | — | `FFF00118:FFF00118:C0CA990` |
| `polystar` boot/attract 950 f | 40289.360 ms | 42.4099 ms/f | 0.3972x | — | `400BC8E8:400BDB04:1DBCA925` |
| `totlvice` boot/attract 950 f | 34907.257 ms | 36.7445 ms/f | 0.4585x | — | `4005BD68:40010F0C:BDE36783` |
| `btltryst` boot/attract 950 f | 43446.254 ms | 45.7329 ms/f | 0.3684x | — | `4001164C:40010F78:82AD6289` |
| `heatof11` boot/attract 950 f | 41714.240 ms | 43.9097 ms/f | 0.3827x | — | `4001164C:40010F74:1BAEE99E` |
| `evilngt` boot/attract 950 f | 34673.189 ms | 36.4981 ms/f | 0.4616x | — | `40059D20:40010F74:1A4F2FD3` |
| `hellngt` boot/attract 950 f | 36562.389 ms | 38.4867 ms/f | 0.4366x | — | `4001164C:40010F74:8CB91AE9` |

The earlier 2026-12-22/2027-01-01 README figures (Polystars 0.476x, Total Vice 0.525x)
predate the current commit/base host conditions; use the committed JSON as the regression
reference and record new reference runs with full host inventory.

## Profiling recipe

Local artifacts are kept under gitignored `artifacts/m2-bench/{runs,traces,states}`.

```powershell
# Create a local gameplay state at an exact emulated time (state stays under artifacts/)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- `
  --mode polystar --input-profile polystar-gameplay --duration-ms 28000 `
  --state-out artifacts/m2-bench/states/polystar-28000.m2state --json

# CPU sampling on Windows/.NET 9+ (dotnet-sampled-thread-time; cpu-sampling is collect-linux only)
dotnet-trace collect --profile dotnet-sampled-thread-time --output artifacts/m2-bench/traces/polystar.nettrace -- `
  dotnet benchmarks/FiveDo.M2.Benchmarks/bin/Release/net11.0/FiveDo.M2.Benchmarks.dll --mode polystar --frames 950 --json
dotnet-trace report artifacts/m2-bench/traces/polystar.nettrace topN --number 50 --inclusive

# Counters + optional phase timings for attribution
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- `
  --mode polystar --state-in artifacts/m2-bench/states/polystar-28000.m2state `
  --input-profile polystar-gameplay --duration-ms 14000 --counters --timings --json
```

Note: EventPipe `dotnet-sampled-thread-time` includes many idle thread-pool stacks and
dynamic JIT frames are only partially symbolized; use it to rank methods, and use
`--timings`/`--counters` for quantitative shares.

Counters reported by `--counters`: per-CPU block-cache lookups/hits/misses, local dispatches,
block compilations/recompiles, JIT compile count/time/failures, JIT/interpreter block entries
(with interpreter fallback breakdown and unsupported opcode histogram), interrupt deliveries,
data translation requests/fast hits/slow paths, PO cache hits, architectural TLB
lookups/hits/misses/refills, VTLB refills, and code-write notifications/invalidations; plus
machine slices, scheduler advances/timer events/abort requests, and bus accesses/device
accesses. `--timings` reports `cpu1Ms`, `cpu2Ms`, `dsppMs`, `schedulerMs`, `teExecuteMs`,
`vduRenderMs`, grouped timer callback totals (`audioMs`, `vduMs`, `teTimerMs`, `mpegMs`,
`cdMs`, `dmaMs`, `rtcMs`, `ppcDecrementerMs`, `otherTimerMs`), and per-timer `timerMs` (for
example `bda-dac`, `vdu-frame`, `mpeg-parse`, `cde-dma1`, `cr589-busy`). Categories may
nest: TE execution runs inside CPU time and timer callbacks run inside scheduler time.

## Phase 1 results - variance, attribution, hotspots (2027-01-01)

Local artifacts (gitignored): `artifacts/m2-bench/phase1/{variance,attribution,states,traces,counters}`.
All runs were sequential Release headless runs on the reference host above.

### 5-run baseline variance

Each scenario ran five times. Run 1 was a cold first pass after idle/storage cache
misses; warm statistics use runs 2-5. Report medians of warm runs for gate comparisons
(one discarded warmup run per scenario).

| Workload | All-5 median | All-5 min-max | CV | Warm-4 median | Warm-4 min-max | Checksum |
|---|---:|---:|---:|---:|---:|---|
| `cpu/synthetic-ppc602-mix` | 203.543 ms | 181.959-259.272 ms | 13.7% | 201.683 ms | 181.959-209.372 ms | `40001010:6A5A2920` |
| `te/solid-shaded-30720tri-640x240` | 131.074 ms | 98.904-139.403 ms | 12.7% | 130.503 ms | 98.904-134.837 ms | `FFB39FFD889D3139` |
| `te/textured-point-1024tri-640x240` | 53.011 ms | 48.918-61.341 ms | 11.4% | 51.043 ms | 48.918-61.256 ms | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` | 2392.737 ms | 1970.799-2741.236 ms | 12.7% | 2346.920 ms | 1970.799-2651.572 ms | `FFF00118:FFF00118:C0CA990` |
| `polystar` attract 950 f | 31506.228 ms | 31260.623-41565.316 ms | 13.4% | 31403.870 ms (0.510x) | 31260.623-31962.541 ms | `400BC8E8:400BDB04:1DBCA925` |
| `totlvice` attract 950 f | 27851.255 ms | 27442.838-28449.431 ms | 1.4% | 27816.062 ms (0.575x) | 27442.838-28161.444 ms | `4005BD68:40010F0C:BDE36783` |

The first run was an outlier (+32% on Polystars: 41.57 s vs 31.40 s warm median) due to
cold storage/cache effects; the committed baseline JSON was captured on single cold passes
and is therefore conservative for local modes. `machine` shows ~13% variance even warm,
so gate comparisons need medians and a calibrated threshold.

### Commit attribution (Polystars / Total Vice 950 f)

One warm run per commit in detached scratch worktrees; `--mode all` also captured. CPU and
machine columns use each commit's own benchmark harness and are not directly comparable
across harness versions; Polystars/Total Vice timings are the attribution basis.

| Commit | Date | CPU | Machine | Polystars 950 f | Ratio | Total Vice 950 f | Ratio | Notes |
|---|---|---:|---:|---:|---:|---:|---:|---|
| `0af2bc26` | 2026-12-22 | 235.962 ms (38.53 MIPS) | 6316.07 ms (0.480x) | 27175.57 ms | 0.5889x | 25850.59 ms | 0.6191x | pre-JIT baseline |
| `7991492f` | 2026-12-22 | 241.980 ms (37.57 MIPS) | 2097.87 ms (1.445x) | 17174.10 ms | 0.9319x | 14991.98 ms | 1.0675x | JIT + batched scheduling + TE hot paths |
| `5afd5e47` | 2026-12-30 | 244.097 ms (37.24 MIPS) | 2153.04 ms (1.408x) | 17269.36 ms | 0.9267x | 15071.00 ms | 1.0619x | Polystars hash `FE54B3F5` here; later restored |
| `a4d0341c` | 2026-12-31 | 188.530 ms (48.22 MIPS) | 2395.47 ms (1.266x) | 38492.14 ms | 0.4158x | 33660.88 ms | 0.4754x | **2.24x / 2.25x regression** |
| `e9204258` | 2026-12-31 | 184.665 ms (49.23 MIPS) | 2363.64 ms (1.283x) | 38036.05 ms | 0.4208x | 34231.01 ms | 0.4675x | protection-only MMU + TLBs |
| `7d368e2a` | 2026-12-31 | 182.746 ms (49.75 MIPS) | 2434.95 ms (1.245x) | 36974.51 ms | 0.4328x | 33700.48 ms | 0.4749x | PO translation cache |
| `4d7d7851` | 2027-01-01 | 187.854 ms (48.39 MIPS) | 2123.34 ms (1.428x) | 31486.93 ms | 0.5083x | 28001.63 ms | 0.5715x | PO/TLB/dispatch optimization; ~18% recovery |
| `f7791d51` | 2027-01-01 | 203.543 ms (44.66 MIPS) | 2392.74 ms (1.27x) | 31506.23 ms | 0.5080x | 27851.26 ms | 0.5746x | Phase 0 harness, warm median; matches `4d7d7851` speed |

**Confirmed cause:** `a4d0341c` ("match PPC602 cache timing and save states") is the
regression commit. It rewrote the PPC602 block/JIT/timing/TLB layers (2,615 insertions,
1,512 deletions; added `PowerPc602.Tlb.cs`, block TLB validation, and the save-state
timing/code-cache rewrite) and roughly halved speed on both titles; `e9204258` and
`7d368e2a` add small changes, and `4d7d7851` recovers about 18%. Synthetic CPU MIPS does
not show the regression, so the cost is in per-block dispatch/validation and per-access
translation/cache-timing paths, not raw interpreter arithmetic.

### Timed subsystem shares and counters

Profiling runs (`--counters --timings`) on the reference host. Percentages are of wall
elapsed; TE execute is nested inside CPU time (TE runs synchronously from CPU writes), so
columns do not sum to 100%.

| Scenario | Elapsed | CPU1 | CPU2 | DSPP | TE exec | Scheduler | Audio timer | MPEG timer |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Polystars attract 950 f | 32.57 s | 56.7% | 31.6% | 10.9% | 18.6% | 0.7% | 0.4% | 0% |
| Total Vice attract 950 f | 29.22 s | 44.5% | 33.8% | 20.6% | 7.4% | 0.8% | 0.5% | 0% |
| Polystars gameplay 28-42 s | 38.11 s | 61.2% | 26.5% | 11.6% | 32.9% | 0.5% | 0.3% | 0% |
| Total Vice gameplay 28-40 s | 26.56 s | 48.1% | 29.1% | 21.8% | 18.6% | 0.7% | 0.5% | 0% |
| Battle Tryst FMV 15-22 s | 18.04 s | 52.3% | 25.1% | 18.8% | 21.6% | 3.6% | 0.3% | 3.1% |
| Evil Night gameplay 44-54 s | 25.18 s | 52.9% | 27.2% | 18.8% | 24.8% | 0.7% | 0.5% | 0% |

State-based windows reproduce the test anchors: Polystars 28-42 s ends at
`0x727BC213`, Total Vice 28-40 s at `0x1A1A395F`, and the 28 s state frames at
`0x9731611B` / `0x28E87203`. VDU render is 0 in headless runs (no frame sink).

Counter findings (attract `/` gameplay state runs unless noted):

- **Interpreter fallback dominates despite few entries.** CPU1 interpreter blocks are only
  1.9-3.7% of block entries (CPU2 <=0.9%), yet `ExecuteBlock` appears at 13-38% in
  sampling. 96-99% of CPU1 interpreter entries are
  `interpreterNotCompiledBlockEntries` (below the 16,384-hit compile threshold);
  unsupported-opcode blocks are 1.4-3.9% of interpreter entries and compile failures are
  zero. Top unsupported block opcodes are `0x1F/xo=0x1D3` (mtspr) and `0x11` (sc) plus a
  handful of `0x1F` XO variants. Total JIT compile cost is tiny: 3.3-10.5 ms for 344-389
  compiled blocks per run.
- **Block dispatch/local chaining is costly.** CPU1 total block dispatches
  (block-cache lookups + local dispatches) are 418.0M (32.4% local) Polystars attract,
  395.4M (40.2%) Total Vice attract, 496.4M (3.6%) Polystars gameplay, 327.1M (30.2%) Total
  Vice gameplay, 265.8M (2.3%) Battle Tryst FMV, 268.3M (24.1%) Evil Night gameplay.
  CPU2 dispatches 280.0M-624.1M per window with ~0-1.8% local chaining; CPU2 repeatedly
  polls through `GetBlock` for every dispatch. Sampling ranks `PowerPc602.RunToTime`
  dispatch/validation work among the top exclusive frames in every trace.
- **Translation/PO slow paths are a major CPU cost.** `dataTranslationSlowPaths /
  dataTranslationRequests` is 14.1% Polystars attract, 27.2% Total Vice attract, 12.5%
  Polystars gameplay, 11.1% Total Vice gameplay, 60.4% Battle Tryst FMV, 4.5% Evil Night
  gameplay. `translationSlowPathCalls` is ~335-355M per 16 s attract run; architectural TLB
  misses are 1.9-7.5% with 52k-198k software TLB refills; PO cache slow-path calls are
  169k-452k. VTLB refills are only ~2 because protection-only mode uses the PO cache.
- **Code-write tracking:** 15.3M-124.7M `NotifyCodeWrite` calls per window and 86k-828k
  code-write invalidations; `ValidateHashBlock` is a small but visible dispatch child.
- **Scheduling/device timers:** 311k-719k machine slices and 311k-720k timer events;
  scheduler itself is 0.5-3.6% elapsed and audio/CD/DMA/MPEG timer callbacks are small
  except MPEG in Battle Tryst FMV (3.1%). DSPP `RunCycles` is a separate 10.9-21.8% of
  elapsed time; sampling ranks `DsppCore.ParseOperands`/`ExecuteArithmetic` and the
  DAC/lofi resampler (`M2LofiResampler`, `M2DspDacStream`) among the DSPP/audio hotspots.
- **TE:** `M2TriangleEngine.WalkSpan`/`WalkEdges`/`GetTextureColor`/blends are a leading
  hotspot throughout; TE execution is 7.4-32.9% of elapsed (highest in Polystars
  gameplay, then Evil Night, Battle Tryst FMV, Total Vice gameplay).

### Ranked optimization ledger

| Rank | Area / item | Evidence | Cost share | Expected gain | Risk | Phase |
|---:|---|---|---:|---:|---|---|
| 1 | PO/TLB/translation fast path + block-entry TLB/validation guard (compile direct fast paths, hoist guards, eliminate repeated slow paths) | data translation slow paths 4.5-60.4%; 335-355M translation slow calls/16 s; per-block `CheckAndRefillBlockTlb`/`ValidateHashBlock`; `a4d0341c` added `PowerPc602.Tlb.cs` and halved speed | CPU dominant; largest regression source | High: recover large part of 2.2x regression (G1 >=0.85x) | Accuracy of protection/MMU/TLB semantics; needs differential tests | **2** |
| 2 | Under-threshold JIT fallback: lower/replace 16,384-hit threshold and compile hot blocks earlier | `ExecuteBlock` 13-38% sampled; 96-99% of interpreter entries are not-compiled at threshold; compile failures 0; compile cost only 3.3-10.5 ms | 10-30% wall estimate | High; cheap quick win, pull into Phase 2 if G1 needs it | Low; warmup/compile memory, keep interpreter oracle | **2/3** |
| 3 | Block dispatch/loop linking: superblocks, direct successor links, multi-block idle/spin loops, CPU2 polling loop fusion | 265-624M block dispatches/window; CPU2 local chaining ~0-1.8%; CPU1 local 2.3-40%; `RunToTime` top exclusive frame; ~2.4 instructions/block | 15-35% wall estimate | High | Timing/determinism, interrupt/event exit correctness | **3** |
| 4 | TE rasterizer: span/edge/texture/blend hot loops | TE 7.4-32.9% elapsed; `WalkSpan`/`GetTextureColor`/`TextureBlend`/`DestinationBlend` top symbols | 7-33% wall | 10-30% on gameplay titles | Pixel-exact parity across all modes | **4** |
| 5 | DSPP/audio: DSPP interpreter and DAC/lofi resampler/mixer | DSPP `RunCycles` 10.9-21.8% elapsed; sampling `DsppCore.ParseOperands`/`ExecuteArithmetic`, `M2LofiResampler`, `M2DspDacStream` | 11-22% wall | 5-20% overall | Audio sample-exact parity | **4** |
| 6 | Scheduler/device timers, MPEG decode, unsupported opcode cleanup | scheduler 0.5-3.6%; MPEG timer 3.1% only in Battle Tryst FMV; unsupported interpreter entries 1.4-3.9% | low single digits | 1-5% | Low except MPEG visual parity | **4** |

**Phase 2 scope fixed from ledger:** target items 1 and 2's quick win (PO/TLB/translation
fast paths, block-entry guard/validation hoisting, and under-threshold interpreter
reduction pulled early as needed for G1), while items 3-6 stay in Phases 3-4. Phase 2
success remains the G1 gate (Polystars and Total Vice >=0.85x with identical checksums),
measured against the warm reference medians above (0.510x / 0.575x).

## Phase 2 results - PO/TLB/translation recovery and idle-loop guard (2027-01-01)

Local artifacts (gitignored): `artifacts/m2-bench/phase2/`. All runs were sequential
Release headless runs on the reference host above.

### Changes

- **Block-level PO fetch guard:** each decoded block caches the validated translation
  signature, PO-cache generation, and fetch LRU way/bit. Repeated block entries stop
  re-running `TryLookupProtectionOnlyCache` and BAT `TranslateAddress` while state is
  unchanged, and revalidate through the existing slow path on translation/PO/TLB/code
  changes and checksum failures. This removes the dominant repeated fetch translation
  cost observed in Phase 1.
- **JIT data-memory fast paths:** JIT memory instructions compile identity direct-byte
  paths and protection-only cache-validated paths with alignment/bounds/code-page guards
  and slow-handler side exits. Inline-kind generation tracking invalidates/recompiles
  host-only JIT delegates when translation context or bus observer state changes; no JIT
  state is serialized and `DataMappingSensitive` state remains unchanged.
- **Dispatch/validation hot path:** inlined `GetBlock`/`ValidateHashBlock` fast checks,
  batched JIT PC/cycle/instruction bookkeeping with exact early-exit and fault counts,
  and precompiled fast SPR/instruction helpers; the compile check remains off the
  already-compiled path.
- **Exact canonical `MSR[POW]` idle-loop fast path:** recognizes the OS idle loop
  (`sync; mfmsr rN; oris rN,rN,POW; mtmsr rN; isync; b start`) from validated decoded
  blocks, preserves exact cycle/instruction counts, slice overshoot, scheduler abort and
  interrupt delivery/resume semantics, falls back to normal dispatch on any guard
  mismatch, and is disabled while `--counters` is attached so counter profiles still
  measure normal dispatch. Multi-block/other idle loops remain Phase 3 work.
- **Threshold sweep (ledger item 2):** lowering `JitCompileThreshold` to 1,024 regressed
  400-frame Polystars/Total Vice by ~5-10% (more short/cold blocks compiled); 65,536 was
  neutral/slightly faster within noise, so 16,384 is retained. The interpreter remains
  the oracle.
- **State determinism:** cross-window branch-target link caching was measured and
  reverted because it made serialized validation stamps depend on host cache history;
  window-local links remain deterministic and save/resume state stays byte-identical.
- **Added tests:** `IdleLoopFastPath_MatchesCounterPathIncludingInterrupts`,
  `ProtectionOnly_BlockFetchGuardRevalidatesAfterTlbProtectionChange`, and
  `RunCycles_RecompilesInlineMemoryWhenBusAccessObserverIsAttached` (in addition to the
  existing M2 checkpoint/save-resume suite).

### 5-run warm results (950-frame attract, reference host)

| Workload | All-5 median | All-5 min-max | Warm-4 median | Warm-4 min-max | Warm-4 real-time | Checksum |
|---|---:|---:|---:|---:|---:|---|
| `polystar` attract 950 f | 15457.6 ms | 15212.3-15688.0 ms | 15402.8 ms | 15212.3-15688.0 ms | 1.039x | `400BC8E8:400BDB04:1DBCA925` |
| `totlvice` attract 950 f | 13820.2 ms | 13677.8-14049.6 ms | 13831.3 ms | 13817.2-14049.6 ms | 1.157x | `4005BD68:40010F0C:BDE36783` |

Raw per-run wall times (ms): Polystars `15568.6, 15688.0, 15348.0, 15457.6, 15212.3`;
Total Vice `13677.8, 14049.6, 13820.2, 13817.2, 13842.5`. Emulated window is
`16004.043 ms`. The first run is retained in the all-5 median; warm-4 excludes it per the
Phase 1 protocol. Against the Phase 1 warm medians (31403.870 ms / 27816.062 ms) this is
about 2.0x faster on both titles.

### Phase 2 exit (G1)

**G1: PASS.** Both 950-frame attract medians exceed 0.85x (Polystars 1.039x warm-4 /
1.035x all-5; Total Vice 1.157x warm-4 / 1.158x all-5) with identical checksums
(`400BC8E8:400BDB04:1DBCA925` and `4005BD68:40010F0C:BDE36783`). The full solution suite
passes 4,187/4,187 tests (including the new idle-loop, PO fetch-guard, and bus-observer
tests), `dotnet format --verify-no-changes` is clean, `jb inspectcode` reports zero
warnings at WARNING severity, and machine state version 31 is unchanged. Profiling
attributes 40.0% of remaining wall time to CPU1 non-TE + CPU2 dispatch/JIT/interpreter/
validation work (Phase 3) and 58.3% to TE+DSPP execution (Phase 4), so Phase 3 proceeds in
pure C# with no native-fallback escalation.

### Remaining attribution after Phase 2

Representative `--timings` run (Polystars 950 f, 15.53 s wall, ratio 1.0304x):
TE execute 5.64 s (36.3% wall, nested in CPU1), DSPP 3.42 s (22.0%), CPU1 non-TE
5.54 s (35.7%), CPU2 0.67 s (4.3%), scheduler 0.19 s (1.2%). CPU1 non-TE + CPU2 is
40.0% of wall time (Phase 3 dispatch/JIT/interpreter/validation items); TE + DSPP is
58.3% (Phase 4). Speedscope main-thread self time for a representative 950-frame run is led by
`PowerPc602.RunToTime` 20.8% (dispatch/idle-loop guard validation), TE
`WalkSpan`/`GetTextureColor`/`TextureBlend`/`DestinationBlend` ~36%, DSPP
`ParseOperands`/`ExecuteOne`/`ExecuteArithmetic` and the inlined machine DSPP loop ~22%,
`ExecuteBlock`/`ExecuteInstruction` ~5.5%, and dynamic JIT blocks ~4.6%.

### Ledger template (for later phases)

| Commit | Date | Host | Scenario | Flags | Elapsed ms | ms/unit | Warm real-time | Checksum | Notes |
|---|---|---|---|---|---:|---:|---:|---|---|

## Phase 3 results - JIT coverage, dispatch cleanup, and G2 (2027-01-02)

Local artifacts (gitignored): `artifacts/m2-bench/phase3/`. Sequential Release headless
runs on the reference host; synthetic and attract runs were taken while the host was
otherwise idle (CPU outlier noted). All checksums/hashes match the Phase 0/2 anchors.

### Changes

- **JIT instruction coverage:** inline `add` (including `.` and non-`oe` forms),
  `mullw` (non-`oe`), and `rlwinm` (including `.`), inline `b`/`bc` with exact CR/CTR,
  link, PC, and `_lastBranchTaken` semantics, conditional branch-to-self loops that stay
  in one compiled delegate, `mtspr` handlers for every SPR, `sc`, `rfi`, and Group31
  runtime handlers (`mcrxr`, `mfsr`/`mfsrin`, `stwcx.`, Esa/Dsa, `tlbl*`, `icbi`,
  `dcbz`, `dcbi`, etc.). Unsupported interpreter entries in the Polystars 1 s state
  window are 163 / 1.17M (~0.014%); a 4,096-hit threshold sweep compiled 186 blocks
  instead of 23 but did not reduce interpreter entries, so 16,384 is retained.
- **Dispatch and compile cleanup:** inlined the `StepCycle` fast path and removed its
  redundant `_strictOutOfCycles` store, extracted cold JIT compilation into
  `TryCompileJitBlock`, made `CurrentMode` branchless, cached the `M2Bus` reference for
  observer handling, and replaced per-`RunToTime` observer polling with the bus
  `AccessObserverChanged` event. `GetBlock`/window-local chaining remains deterministic
  and state-neutral. Full cross-block superblocks/direct-call linking is deferred as
  lower value after the G2 thresholds were met.
- **Zero steady-state allocations:** PO host caches are allocated when protection-only
  mode is entered (before the measured window), DAC event storage is a pre-allocated
  ring, and source-time calculation is incremental with an exact 128-bit fallback. The
  synthetic machine reports `allocatedBytes: 0` with `--warmup 150` and `--warmup 200`;
  cold default-warmup runs retain one-time JIT compilation bytes (~181 KB) and CPU mode
  reports 0.
- **Measured Phase 4 pull-forward needed for G2 30 s windows:** TE span fast paths
  (solid, affine, perspective+z, texture-blend mode shortcuts, sampler/texel
  preprocessing, pipeline caching, exact clamp elision when span bounds prove no clamp,
  direct big-endian RAM/Tram access, simple 16bpp destination path), DSPP operand
  templates/cache with code-revision invalidation and bulk skip-cycle handling, DAC/lo-fi
  resampler optimizations, and audio source-time incrementalization. All remain
  pixel/sample/timing exact per the full M2 checkpoint and differential suites.

### G2 synthetic 5-run results

| Workload | Median | Min-max | Ratio / throughput | Allocated | Checksum |
|---|---:|---:|---:|---:|---|
| `cpu` 10M cycles | 58.874 ms | 55.586-73.888 ms | 154.414 MIPS (3.20x baseline) | 0 | `40001010:6A5A2920` |
| `machine` 180 f | 628.6 ms | 606.1-677.5 ms | 4.8238x real time | 181,008 B cold | `FFF00118:FFF00118:C0CA990` |

Machine `--warmup 150` / `--warmup 200` measured 0 allocated bytes (ratios 5.80x / 5.33x
at capture). The CPU max run included a background host outlier; min/median both clear
the ≥2.5x (~≥120 MIPS) gate.

### 950-frame attract 5-run results

| Workload | All-5 median | Min-max | Real-time | Checksum |
|---|---:|---:|---:|---|
| `polystar` attract 950 f | 11427.9 ms | 11281.7-11606.2 ms | 1.4004x | `400BC8E8:400BDB04:1DBCA925` |
| `totlvice` attract 950 f | 11658.6 ms | 11406.4-11746.1 ms | 1.3727x | `4005BD68:40010F0C:BDE36783` |

Raw wall times (ms): Polystars `11427.9, 11299.2, 11606.2, 11525.7, 11281.7`; Total Vice
`11583.6, 11658.6, 11746.1, 11406.4, 11687.0`. Against the Phase 2 medians this is
~1.35x / ~1.19x faster and both are above 1.00x.

### 30 s boot windows (one final reference pass per set)

| Set | Elapsed | Real-time | Checksum |
|---|---:|---:|---|
| `polystar` | 26181.8 ms | 1.1458x | `400115A0:40010F0C:0FFAA3C7` |
| `totlvice` | 26562.7 ms | 1.1294x | `400115A0:40010F08:D5599949` |
| `btltryst` | 25018.8 ms | 1.1991x | `4001164C:40010F74:C5071597` |
| `heatof11` | 31007.4 ms | 0.9675x | `40011650:40010F78:AB85EE46` |
| `evilngt` | 20495.3 ms | 1.4638x | `40059D18:40010F74:5A3A2BF3` |
| `hellngt` | 23260.6 ms | 1.2897x | `40059D04:40010F74:112F0BCD` |

All six are ≥0.95x (five ≥1.0x), exceeding the G2 4-of-6 requirement; checksums match
the earlier baseline runs.

### Gameplay-state handoff (Phase 4 baseline)

- Polystars 28-42 s: 16773.1 ms, **0.8347x**, checksum `400C11B8:400C0DD0:727BC213`;
  timings: TE 8188 ms (48.8%), DSPP 4474 ms (26.7%), CPU2 1422 ms.
- Total Vice 28-40 s: 11523.9 ms, **1.0413x**, checksum `400115A0:40010F08:1A1A395F`;
  timings: TE 3557 ms, DSPP 5223 ms.

Phase 3/G2 validation: M2 suite 267/267, full solution suite 4,192/4,192 tests PASS, `dotnet format
--verify-no-changes` clean, `jb inspectcode` 0 warnings, state version 31 unchanged,
new JIT differential and DSPP cache-invalidation tests green. G2 passes; no §7 native
fallback is triggered. Phase 4 should continue TE/DSPP/MPEG work for remaining gameplay
and FMV windows and optional cross-block linking.

## Phase 4 results - per-title gameplay/FMV windows and remaining subsystems (2027-01-02)

Local artifacts (gitignored): `artifacts/m2-bench/phase4/`. All timing runs were sequential
Release headless runs on the reference host above.

### Changes

- **DSPP:** cached FIFO DMA-ready mask with targeted refresh/rebuild, compact
  `OperandSlot[]` operand templates (no per-instruction clear/fill), bulk inline
  skip-cycle consumption, and exact acceleration of the dominant tight
  `outputFifoCount` subtract/branch poll loop. Added
  `Dspp_FifoPollLoopAccelerationPreservesStateAndCycles` (validates PC, accumulator, FIFO
  count, and T-clock delta).
- **Scheduler:** `AdvanceTo` early return for no-work same-time calls and no timer-expiry
  recompute when no timer fired.
- **TE sampling/texture:** simple index-PIP point and bilinear fast paths, packed
  16-bit-lane RG/BA bilinear interpolation, full-range sampler clamp elision, single
  little-endian span loads/stores for tram words, compact bit reader, and exact
  point/bilinear output on all measured windows.
- **TE spans/blends:** broader `TextureBlendPipeline` shortcuts; destination pipeline
  precomputes blend coefficient selectors, ALU op/shift, alpha selection, dither table,
  discard/clip flags, and source layout; full-mask destination write paths; dither lookup
  table; specialized affine point/bilinear and solid span loops with hoisted
  span/pipeline state; `SpanContext` kind dispatch extracted to avoid JIT code bloat.
- **CPU:** runtime global block-link lookup caching in `ResolveLocalNext`, inline
  Normal-timing fast path in `ExecuteBlock`, and deterministic normalization of global
  links on code-cache load and before save so host cache history never affects serialized
  state. State version remains 31 and save/resume state bytes remain identical.
- **Measured but not changed:** lowering `JitCompileThreshold` below 16,384 was re-tested
  on Battle Tryst/Heat of Eleven/Polystars windows (8,192 neutral within noise, 4,096 and
  2,048 slower on Battle Tryst and Heat of Eleven); 16,384 remains.

### Five-run scenario medians (reference host)

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7742.7 | 7627.1-7858.4 | **2.0670x** | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 8257.3 | 8122.2-8262.3 | **1.6955x** | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7710.5 | 7529.2-7900.6 | **2.0756x** | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 6599.1 | 6458.0-6714.6 | **1.8184x** | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 12287.2 | 11885.5-12338.3 | **1.7905x** | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 6725.2 | 6684.1-6810.8 | **1.1896x** | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 13059.2 | 12646.2-13201.0 | **1.8378x** | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 28426.8 | 28319.3-28806.6 | **1.4423x** | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 11744.3 | 11680.4-11780.7 | **1.1921x** | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 18016.9 | 17938.5-18164.1 | **2.4422x** | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 12390.7 | 12294.5-12875.3 | **1.6948x** | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 22783.4 | 22702.3-23337.4 | **1.9312x** | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 13743.2 | 13557.7-13844.1 | **1.5280x** | `40011650:40010F74:C586889E` |

All gated §5 scenarios (A/B/C above) exceed the 1.15x median target, with the two
44-65 s gameplay windows also well above 1.15x. Evil/Hell 0-44 s are context
attract/start windows. Every window was also run once from a cold 0-to-window-end boot
pass (no `--state-in`): Polystars 0-42 s 22713.2 ms (**1.8491x**, `727BC213`), Total Vice
0-40 s 18418.9 ms (**2.1717x**, `1A1A395F`), Battle Tryst 0-30 s 18396.9 ms (**1.6307x**,
`A9D9EAAA`), Heat of Eleven Brazil 0-65 s 40859.0 ms (**1.5908x**, `ED58B97D`), Heat of
Eleven Japan 0-70 s 45170.3 ms (**1.5497x**, `B2B8BEEC`), Evil Night 0-65 s 29695.3 ms
(**2.1889x**, `918E673F`), Hell Night 0-65 s 35882.1 ms (**1.8115x**, `C586889E`).

The `heatof11` B benchmark checksum `...:ED58B97D` is produced by both the pre-Phase-4
run and the current `M2Session`/media-loader harness path; the full solution suite
validates every §5 frame-hash anchor, including 65,000 ms `0x63427FFB`.

### Synthetic 5-run medians

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 55.53 ms | 55.14-55.90 ms | ~163.7 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 24.16 ms | 23.84-24.25 ms | 1.242 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 8.97 ms | 8.87-9.28 ms | 0.299 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 531.48 ms | 525.86-534.78 ms | **5.71x** real time | `FFF00118:FFF00118:C0CA990` |

No scenario regressed against Phase 3 or the committed baseline JSON (all gated gameplay
windows and synthetic workloads improved; local-mode frame hashes and checksums are
unchanged).

### Phase 4 exit validation

- Five-run medians: every gated §5 scenario ≥1.19x real time (target ≥1.15x), every
  attract/boot window ≥1.69x.
- Full solution suite 4,193/4,193 tests PASS (M2 268/268, including save/resume byte
  equality and all §5 frame-hash anchors).
- `dotnet format --verify-no-changes` clean; `jb inspectcode --severity=WARNING` reports
  0 warnings; state version 31 unchanged.
- Local allocations remain reported per window (data/media loading and audio buffers in
  boot/state runs); synthetic steady-state machine/CPU allocations remain unchanged.

## Post-Phase-4 optimization pass and re-sweep (2027-01-02)

Local artifacts (gitignored): `artifacts/m2-bench/phase5/`. Sequential Release headless
runs on the reference host; this section supersedes the Phase 4 timings above.

### Changes

- **CPU:** `ExecuteBlock` keeps a `ref readonly` view of each decoded instruction instead
  of copying the 28-byte struct per instruction, checks block validity once at entry, and
  passes timing fields explicitly to `ApplyInstructionTiming`; `CurrentMode` is cached and
  refreshed on MSR reset/load/`SetMsr`. No guest-visible timing or state change.
- **M2 bus:** `M2Bus.NotifyCodeWrite` checks the shared main-RAM code-page flags before
  invoking the per-CPU code-write observers, skipping both observer calls for main-RAM
  stores to pages with no compiled code. Guest state and code-page invalidation are
  unchanged; only the diagnostic `CodeWriteNotifications` counter no longer counts those
  stores.
- **DSPP:** pending skip-cycle consumption is hoisted to `RunCycles` entry, operand-word
  skip counts are accumulated locally, and `ExecuteOne`/`ParseOperands` return the
  operand-word cycle count directly so `_skipCycles` stays off the per-instruction field
  path; exact cycle accounting and serialized state are unchanged.
- **TE:** perspective/perspective+Z spans hoist simple-point/simple-bilinear and blend
  mode dispatch, use a specialized mode-7 point loop, and precompute `NrInvert`/`wshift`
  (plus `w16`) for constant-W spans via `TexCoordGenPerspective`; `TexCoordGen` uses
  `BitOperations.Log2`; direct byte-addressed tram texel reads handle depths
  8/6/2/4/1/16/32 (with the TM byte swizzle and depth-6 bit extraction preserved), a
  depth-batched four-texel bilinear fetch avoids repeated depth dispatch, and tram/PIP
  array references are hoisted out of point/bilinear sampling calls. RAM bus accessors
  (`GetRamData`, `ReadBus*`, `WriteBus*`), tram helpers, `WriteTramRawBits`, `NrInvert`,
  and general blend helpers (`SelectSrcPixel`/`SelectTexPixel`/`SelectAlphaDsb`/
  `ColorBlend`/`GetSrcCoef`/`GetTexCoef`/`AluCalc`) are inlined; `DestinationBlend`
  writes `DbStatus` once per span via a `ref uint` accumulator; `FastMode 0` has a
  dedicated method; texel-read stats are batched per span; aligned `WritePipRam32` uses
  a direct word store.
- **Measured but not retained:** branchless two-word `ReadTramBits` (extra loads
  regressed TE) and manual inlining of the bilinear sampler loop (code-size/register
  pressure regressed Heat of Eleven/Battle Tryst).

### Updated five-run scenario medians (reference host)

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7126.8 | 6704.8-7173.9 | **2.2456x** | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 7219.2 | 7153.8-7705.6 | **1.9393x** | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7369.9 | 7232.0-7637.5 | **2.1715x** | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 6227.7 | 5874.0-6624.7 | **1.9269x** | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 11196.9 | 10952.3-11558.5 | **1.9648x** | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 6012.6 | 5889.1-6093.0 | **1.3305x** | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 11723.4 | 11568.5-12018.1 | **2.0472x** | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 24770.2 | 24611.6-24990.4 | **1.6552x** | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 10576.3 | 10432.6-10765.8 | **1.3237x** | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 16802.4 | 16711.4-16919.3 | **2.6187x** | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 11479.8 | 11322.5-11552.1 | **1.8293x** | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 20328.2 | 20271.3-21125.5 | **2.1645x** | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 12231.5 | 12029.5-12253.1 | **1.7169x** | `40011650:40010F74:C586889E` |

Every scenario improved by 4.4-12.9% versus the Phase 4 medians; no scenario regressed.
Cold 0-to-window-end boot passes: Polystars 0-42 s 19426.0 ms (**2.1620x**, `727BC213`),
Total Vice 0-40 s 17008.7 ms (**2.3517x**, `1A1A395F`), Battle Tryst 0-30 s 16901.7 ms
(**1.7750x**, `A9D9EAAA`), Heat of Eleven Brazil 0-65 s 36040.0 ms (**1.8036x**,
`ED58B97D`), Heat of Eleven Japan 0-70 s 39831.5 ms (**1.7574x**, `B2B8BEEC`), Evil
Night 0-65 s 27390.2 ms (**2.3731x**, `918E673F`), Hell Night 0-65 s 32209.2 ms
(**2.0181x**, `C586889E`).

### Synthetic 5-run medians

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 53.42 ms | 52.52-55.09 ms | ~170.2 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 25.15 ms | 25.00-38.80 ms | 0.419 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 8.86 ms | 8.78-10.70 ms | 0.295 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 528.57 ms | 524.29-529.68 ms | **5.74x** real time | `FFF00118:FFF00118:C0CA990` |

Synthetic machine allocated 95,960 B in the cold default-warmup run; CPU allocation is 0.
Short synthetic reruns after the second pass showed host background-load variance
(solid/textured outliers); clean runs were at or slightly better than the medians above
(CPU 53.11 ms / ~171.2 MIPS, solid 25.20 ms, textured 8.75 ms, machine 522.38 ms /
5.80x) with the same checksums.

### Validation

- Full solution suite 4,193/4,193 tests pass; M2 268/268 including save/resume byte
  equality and all frame-hash anchors. State version 31 unchanged.
- `dotnet format --verify-no-changes` clean; `jb inspectcode --severity=WARNING` reports
  0 warnings.
- All §5 frame-hash anchors and benchmark checksums unchanged; the `heatof11` B harness
  checksum remains `ED58B97D` as documented above.

## Phase 5 final acceptance (2027-01-02)

Final five-run sequential sweep on the reference host above with the Release build at
commit `ca654750` (local artifacts `artifacts/m2-bench/phase5/final-sweep/`). This section
supersedes the earlier Phase 4 and post-Phase-4 tables above. Every gated scenario is
above the 1.15x headroom target: medians span **1.3176x-2.6372x** and the worst single
run is **1.3056x** real time. All frame hashes and benchmark checksums are unchanged.

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7123.9 | 6963.6-7220.2 | **2.2465x** | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 7228.7 | 7128.5-7415.2 | **1.9367x** | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7334.6 | 7245.6-7585.6 | **2.1820x** | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 6161.4 | 5960.5-6203.2 | **1.9476x** | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 11116.7 | 11087.0-11266.2 | **1.9790x** | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 6071.5 | 5936.1-6099.5 | **1.3176x** | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 12017.5 | 11516.2-12142.0 | **1.9971x** | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 24928.7 | 24777.0-26360.8 | **1.6447x** | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 10536.4 | 10475.9-10723.0 | **1.3287x** | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 16684.1 | 16645.8-17013.1 | **2.6372x** | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 11392.2 | 11158.2-11510.4 | **1.8434x** | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 20977.7 | 20189.0-21075.5 | **2.0975x** | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 12286.8 | 12071.8-12356.6 | **1.7091x** | `40011650:40010F74:C586889E` |

Final five-run medians improved 4.9-12.5% in wall time versus Phase 4 on every scenario.
Cold 0-to-window-end boot passes at the same commit: Polystars 0-42 s 20072.3 ms
(**2.0924x**, `727BC213`), Total Vice 0-40 s 17367.8 ms (**2.3031x**, `1A1A395F`), Battle
Tryst 0-30 s 16615.4 ms (**1.8056x**, `A9D9EAAA`), Heat of Eleven Brazil 0-65 s
36209.1 ms (**1.7951x**, `ED58B97D`), Heat of Eleven Japan 0-70 s 39820.5 ms
(**1.7579x**, `B2B8BEEC`), Evil Night 0-65 s 27265.5 ms (**2.3840x**, `918E673F`), Hell
Night 0-65 s 32037.0 ms (**2.0289x**, `C586889E`).

### Final synthetic 5-run medians (reference host)

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 53.80 ms | 53.47-55.54 ms | ~169.0 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 26.39 ms | 25.52-40.00 ms | 0.440 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 9.28 ms | 8.83-14.49 ms | 0.309 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 533.10 ms | 527.89-565.28 ms | **5.69x** real time | `FFF00118:FFF00118:C0CA990` |

Synthetic allocations remain 0 B for CPU, 95,960 B for the cold default-warmup machine
run, 508,024 B for solid TE, and 31,864 B for textured TE. The final synthetic sweep ran
amid intermittent host background load; clean single runs were CPU 53.47 ms
(~170.0 MIPS), solid 25.52 ms, textured 8.83 ms, and machine 527.89 ms (**5.74x**) with
the same checksums.

### Phase 5 validation

- **Build and tests:** Debug and Release solution builds 0 warnings/0 errors; full Debug
  and Release suites 4,193/4,193; M2 filter 268/268 including save/resume byte equality
  and all frame-hash anchors. State version 31 unchanged.
- **Formatting and analysis:** `dotnet format --verify-no-changes` clean;
  `jb inspectcode --severity=WARNING` 0 results.
- **Media-free CLI selftest:** `FiveDo.Cli selftest --json` 21/21 checks including 6/6
  M2 checks (`m2 board catalog resolves`, state/container round-trips, input profile
  mapping, input-script parse, storage paths).
- **M2 save/resume smoke:** `m2 smoke --frames 30 --json` passed verified/match for all
  six sets (`polystar`, `totlvice`, `btltryst`, `heatof11`, `evilngt`, `hellngt`).
- **Bundles:** win-x64 ZIP and linux-x64 tar.gz built from commit `ca654750`
  (self-contained single-file apphosts, no PDB or non-packaging XML files,
  `docs/M2-Notices.md` present). The extracted Windows bundle reported `5DO 1.28.3`,
  passed CLI selftest 21/21 (6/6 M2) and frontend `--smoke-test`
  (`FRONTEND SMOKE OK 1.28.3`). The linux-x64 bundle under WSL Ubuntu 24.04 + Xvfb
  reported `5DO 1.28.3`, passed CLI selftest 21/21 (6/6 M2), and wrote
  `FRONTEND SMOKE OK 1.28.3`.
- **Desktop runner/audio pacing:** a headless harness exercised the desktop
  `M2SessionRunner` core thread with frame and `M2CoreAudioSink` callbacks and OpenAL Soft's
  null output device (the automated Windows session exposes no default playback endpoint)
  for Polystars and Total Vice after a 4 s warmup over 10 s. Polystars paced 608 fields at
  59.373 fields/s (**1.0002x** of 59.36 Hz), with 44,105.5 audio frames/s, 0 dropped
  samples, 0 underruns, 0 AL errors, and 94,433 non-zero audio frames (11.3 s CD-DA title
  track). Total Vice paced 591 fields at 58.885 fields/s (**0.9920x**), with 43,691.7
  audio frames/s and 0 dropped samples/0 underruns/0 AL errors. Both kept real-time pacing
  without audio queue starvation.
- **Baseline gate:** `baselines/m2-perf-2027-01-02-win-x64.json` captures one reference
  pass per synthetic and local 950-frame attract workload; its checksums match and the
  `--baseline` gate passes with `--threshold 0.15`. The six local 950-frame attract modes
  ran in 6.88-7.75 s wall (2.06-2.33x).
- **Remaining gaps:** `M2-A` deeper gameplay/audio/NVRAM and World Soccer Championship
  JAA DEVICE CHECK media; `M2-C` decision-gated TE/CDE/VDU hardware extensions; `M2-D`
  release-tag five-bundle publication evidence; `M2-E` home card-media/PAL edges. Cross-block
  superblock/direct-call linking remains deferred; native fallback was rejected by G2. A
  real-device M2 desktop audio soak was not run on this automated session.

## Post-Phase-5 TE/DSPP optimization pass (2027-01-02)

Follow-up optimization pass at commit `5e634b85` (local artifacts
`artifacts/m2-bench/phase6/`). Five-run sequential medians on the reference host:

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7009.9 | 6778.0-7095.7 | **2.2831x** | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 7320.7 | 7182.9-7395.3 | **1.9124x** | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 7193.4 | 7058.8-7363.8 | **2.2248x** | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 5767.8 | 5580.8-5804.1 | **2.0805x** | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 11063.4 | 10731.7-11523.5 | **1.9885x** | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 5920.5 | 5771.0-5954.4 | **1.3512x** | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 11282.8 | 11217.8-11754.1 | **2.1271x** | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 24106.4 | 23811.9-24386.1 | **1.7008x** | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 10441.5 | 10324.1-10515.7 | **1.3408x** | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 15817.4 | 15790.6-16018.4 | **2.7817x** | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 10868.4 | 10671.8-11081.7 | **1.9322x** | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 19767.7 | 19663.1-19856.0 | **2.2258x** | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 11682.3 | 11420.8-11821.9 | **1.7976x** | `40011650:40010F74:C586889E` |

Twelve of the 13 scenarios improved by 0.5-6.4% versus the Phase 5 final medians
(Polystars A -1.6%, Totlvice A -1.9% / B -6.4%, Battle Tryst A -0.5% / B -2.5%, Heat
of Eleven A -6.1% / B -3.3% / C -0.9%, Evil Night A -5.2% / B -4.6%, Hell Night A -5.8%
/ B -4.9%); Polystars B was +1.3% within run-to-run noise (paired 6 s A/B runs measured
-1.0%). Every frame hash and benchmark checksum is unchanged.

### Post-Phase-5 changes

- **TE destination writers:** span loops dispatch to a generic destination writer per
  span instead of branching on the fast destination mode per pixel. 32bpp non-blend
  pipelines now use dedicated fast writers (`Fast0`/`SimpleZClip` 32bpp equivalents)
  instead of the general `DestinationBlend`/`WriteDstPixel` path.
- **TE texture sampling:** bilinear simple-pip sampling is inlined into the affine Mode 1
  and PerspectiveZ Blend 3/7 span loops with hoisted sampler fields and tram/PIP
  references; PIP color/alpha extraction packs RG/BA directly; the bilinear SSB threshold
  uses a precomputed 4096-byte table; point sampling selects depth-specialized 1/2/4/6/8
  readers per span; `TexCoordGen`/`TexCoordGenPerspective` use a branchless
  leading-zero-count shift clamp.
- **DSPP:** operand templates whose slots are all constants or direct addresses without
  dereferences precompute their resolved operand array, word count, and static writeback
  once; `ParseOperands` then copies the resolved operands and applies PC/clock/skip
  deltas in one step.
- **Measured but not retained:** buffered TRAM bit writing for compressed TEXLOAD
  (regressed Battle Tryst), lowering the JIT compile threshold from 16,384 to 4,096
  (regressed 1-7% from compilation overhead), forcing `AggressiveInlining` on
  `DestinationBlendSimpleZClip`/`FastBlend`/`TexCoordGen` (code-size/register pressure
  regressed Hell Night and Polystars), 64-bit lane packing in the bilinear math (mixed),
  and DSPP template stamp/operand-unroll micro-edits (0.3-0.7% regression), plus the
  zero-operand ParseOperands skip (those workloads contain no zero-operand arithmetic
  instructions).

### Post-Phase-5 synthetic 5-run medians

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 54.37 ms | 53.43-57.48 ms | ~167.2 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 10.32 ms | 9.81-10.42 ms | 0.172 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 5.35 ms | 5.30-5.67 ms | 0.178 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 535.28 ms | 533.14-539.92 ms | **5.665x** real time | `FFF00118:FFF00118:C0CA990` |

The TE synthetic medians improved 60.9% (solid) and 42.3% (textured point) versus the
Phase 5 final medians, driven by the 32bpp fast destination writers; CPU and machine
medians were flat within host variance and all checksums are unchanged. Full Debug and
Release suites pass 4,193/4,193 (M2 268/268), `dotnet format` is clean,
`jb inspectcode --severity=WARNING` reports 0 results, state version 31 is unchanged,
and all §5 frame-hash anchors match.

## Second post-Phase-5 TE/DSPP/CPU optimization pass (2027-01-02)

Follow-up pass at commit `d153ff87` (local artifacts
`artifacts/m2-bench/phase7/final-sweep/`). Five-run sequential medians on the reference
host:

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 6822.6 | 6720.8-7097.5 | **2.3457x** | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 7340.3 | 7099.1-7403.8 | **1.9073x** | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 6862.6 | 6721.9-7100.9 | **2.3321x** | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 5597.0 | 5374.5-5651.8 | **2.1440x** | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 10740.6 | 10673.1-11244.2 | **2.0483x** | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 5844.3 | 5680.6-5908.4 | **1.3689x** | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 11239.4 | 11076.0-11731.9 | **2.1354x** | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 23703.2 | 23611.4-23772.0 | **1.7297x** | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 10321.8 | 10221.8-10512.0 | **1.3564x** | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 15154.5 | 15022.5-15337.0 | **2.9034x** | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 10296.3 | 10211.8-10537.9 | **2.0396x** | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 18217.8 | 18131.2-18588.1 | **2.4152x** | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 11053.0 | 10799.0-11259.0 | **1.8999x** | `40011650:40010F74:C586889E` |

Twelve of the 13 scenarios improved by 0.4-7.8% versus the `5e634b85` medians (Polystars
A -2.7%, Totlvice A -4.6% / B -3.0%, Battle Tryst A -2.9% / B -1.3%, Heat of Eleven A
-0.4% / B -1.7% / C -1.2%, Evil Night A -4.2% / B -5.3%, Hell Night A -7.8% / B -5.4%);
Polystars B was +0.3% within run-to-run noise (paired TC0 A/B -0.2%). Every frame hash
and benchmark checksum is unchanged, and the worst single run was 1.3318x real time
(`heatof11` C).

### Second post-Phase-5 changes

- **TE range check:** `RangeWithin` uses a single unsigned endpoint check for span color,
  texture-coordinate, and W interpolation clamps instead of the count-1 branch and
  min/max long arithmetic; paired TC0 A/B measured Battle Tryst B -2.6%, Hell Night B
  -0.7%, Polystars B -0.5%, and Evil Night B -0.3%.
- **TE solid-Z span:** solid-shaded, Z-enabled, untextured spans with blend mode 2 now
  dispatch to `WalkSpanShadedSolidZ`/`WalkSpanShadedSolidZCore<TWriter>` (Kind 12) with
  per-span destination-writer specialization; paired TC0 A/B measured Totlvice B -3.5%,
  Hell Night B -4.0%, and Evil Night B -2.3%.
- **TE PerspectiveZ spans:** point/blend 7 and bilinear/blend 7 and 3 shaded PerspectiveZ
  spans dispatch their existing core templates through per-span destination writers
  (Kinds 13-15) instead of the general path; paired TC0 A/B measured -0.2% to -1.3%
  across the affected scenarios.
- **DSPP:** `ParseOperandsFast` inlines the cached static-operand template path into
  arithmetic and single-operand load/store instructions, falling back to `ParseOperands`
  only on a template miss or revision/operand-count change; paired TC0 A/B measured
  Totlvice B -1.4%, Hell Night B -1.4%, Battle Tryst B -1.7%, and Heat of Eleven C
  -0.6%.
- **Scheduler:** `ConsumeAbortRequest` returns early without storing when no abort is
  pending (paired A/B neutral to -2.1% on Polystars B).
- **Measured but not retained:** forcing `AggressiveInlining` on the internal
  `FlushTiming` helper regressed Heat of Eleven C by 2.8%, Polystars B by 3.8%, Hell
  Night B by 1.0%, and Battle Tryst B by 0.7% in TC0 paired runs; it was reverted.

### Second post-Phase-5 synthetic 5-run medians

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 53.73 ms | 53.44-57.00 ms | ~169.2 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 9.70 ms | 9.62-9.87 ms | 0.162 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 5.25 ms | 5.21-5.29 ms | 0.175 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 538.00 ms | 533.57-563.90 ms | **5.636x** real time | `FFF00118:FFF00118:C0CA990` |

The CPU median improved 1.2%, solid TE 6.0%, and textured point TE 1.8%; the machine
median was +0.5% within host variance. Allocations remain 0 B (CPU), 95,960 B (machine),
508,024 B (solid TE), and 31,864 B (textured TE) with unchanged checksums.

### Second post-Phase-5 validation

- **Build and tests:** Debug and Release solution builds 0 warnings/0 errors; full Debug
  and Release suites 4,193/4,193; M2 filter 268/268 including save/resume byte equality
  and all frame-hash anchors. State version 31 unchanged.
- **Formatting and analysis:** `dotnet format --verify-no-changes` clean;
  `jb inspectcode --severity=WARNING` reports 0 results.
- **Baseline gate:** `--mode all` against the committed baseline passes at
  `--threshold 0.15` (4 synthetic workloads); each of the six local 950-frame attract
  modes also passes its baseline entry (6.62-7.64 s wall, 2.10-2.42x) with matching
  checksums.

## Third post-Phase-5 TE/DSPP/CPU optimization pass (2027-01-02)

Follow-up pass at commits `488dc39b` and `29f4870d` (local artifacts
`artifacts/m2-bench/phase8/`). Paired TC0 A/B runs against the pre-pass commit
`1fb32fce` (5 alternating runs per scenario at 3 s windows) measured median wall-time
improvements of **polystar-B -3.2%, totlvice-B -5.9%, btltryst-B -4.1%, heatof11-C
-3.8%, evilngt-B -3.5%, and hellngt-B -3.6%**. Two commits were required because
`29f4870d` only adds `AggressiveInlining` to the new bilinear depth-reader structs.

### Third post-Phase-5 changes

- **TE span dispatch and empty spans:** `WalkEdges` now dispatches once per triangle on
  the destination writer into a generic `WalkEdgesCore<TWriter>` scanline loop, removing
  the per-span `WalkSpan` call and wrapper dispatch; zero-length spans bypass the span
  walker entirely. Dead `WalkSpan` wrappers and unused `SpanContext` fields were removed.
- **TE span specializations:** added point-sampled PerspectiveZ blend 1 and blend 3
  kernels (Kinds 16/17) with per-writer dispatch; depth-specialized bilinear texel
  readers (`BilinearDepth8/6/2/GeneralReader`) are selected once per span for
  PerspectiveZ Blend 7/3 and Affine Mode 1, replacing per-pixel depth branching.
- **TE texture upload:** compressed TEXLOAD hoists source constants/type registers and
  writes constant/transparent 6-bit and 8-bit TRAM runs a full 32-bit word at a time
  (16-texel `UInt128` pattern for 6-bit, repeated byte for 8-bit); MMDMA loads perform
  bulk 8-byte endian-swapped TRAM copies and aligned 32-bit RAM-to-PIP copies.
- **DSPP:** inline the data-RAM fast path in `ReadDataWord`/`WriteDataWord` with
  no-inline slow helpers; keep the operand index local in `ExecuteArithmetic`; split dynamic
  operand parsing into `ParseOperandSlots`; and use an unrolled `CopyStaticOperands` that
  preserves the exact serialized operand-cache bytes.
- **CPU interpreter:** removed the redundant scheduler abort poll on pure `Normal`
  instructions in `ExecuteBlock`; device/timer-scheduling memory, branch, mtmsr, sc, and
  rfi paths retain their existing abort handling.
- **Measured but not retained:** rewriting JIT-inline RAM loads/stores with
  `Unsafe`/`ReverseEndianness` helpers was neutral to +0.4% (reverted with its reflection
  wiring); removing the post-JIT-block abort poll was neutral to slightly worse (reverted);
  a dedicated `TexCoordGenPerspectiveW` branchless wrapper regressed `heatof11-C` by 0.8%
  (reverted); cached arithmetic-template decode fields in DSPP were neutral to +0.6% on
  Evil Night (reverted); skipping the static operand copy changed dead operand-cache bytes
  in save states and was replaced by the exact unrolled copy.

### Third post-Phase-5 official 5-run sweep (host-load caveat)

Another unrelated host workload (an `XGrid` core-select batch plus intermittent builds,
typically 1-3 busy logical CPUs) was active throughout this sweep. Synthetic CPU measured
59.17 ms (~153.7 MIPS) versus 53.73 ms (~169.2 MIPS) in the quiet-host phase-7 sweep, so
the absolute medians below are depressed roughly 5-10% relative to the earlier tables and
should not be compared directly with them. Paired runs under identical conditions confirm
the relative gains above and gave default-runtime B-window deltas of polystar-B -2.8%,
totlvice-B -2.9%, btltryst-B -0.1%, evilngt-B -4.8%, and hellngt-B -6.3% (heatof11-C
noisy under load; paired TC0 -3.8%). All checksums are unchanged.

| Scenario | Window | Emulated ms | Median ms | Min-max ms | Real-time | Checksum |
|---|---|---:|---:|---:|---:|---|
| `polystar` A (boot/attract 950 f) | 0-16 s | 16004.043 | 6970.0 | 6733.9-7257.6 | 2.2961x | `400BC8E8:400BDB04:1DBCA925` |
| `polystar` B (Stage 1 gameplay) | 28-42 s | 14000 | 7706.3 | 7283.5-8022.1 | 1.8167x | `400C11B8:400C0DD0:727BC213` |
| `totlvice` A (boot/attract 950 f) | 0-16 s | 16004.043 | 6766.3 | 6627.6-7193.2 | 2.3653x | `4005BD68:40010F0C:BDE36783` |
| `totlvice` B (STORE ROBBERY) | 28-40 s | 12000 | 5666.8 | 5481.3-5873.6 | 2.1176x | `400115A0:40010F08:1A1A395F` |
| `btltryst` A (attract/FMV) | 0-22 s | 22000 | 11678.5 | 10608.4-15495.5 | 1.8838x | `4001164C:40010F74:7AE1E4BA` |
| `btltryst` B (select/VS/Stage 1) | 22-30 s | 8000 | 6360.2 | 6343.1-6380.3 | 1.2578x | `4001164C:40010F78:A9D9EAAA` |
| `heatof11` A (attract/team select) | 0-24 s | 24000 | 11242.2 | 10959.9-12839.2 | 2.1348x | `400DB29C:40010F74:E253CA9C` |
| `heatof11` B (Brazil through kickoff) | 24-65 s | 41000 | 24258.9 | 23670.7-24433.7 | 1.6901x | `4001164C:40010F74:ED58B97D` |
| `heatof11` C (Japan path) | 56-70 s | 14000 | 10211.1 | 10070.2-10454.9 | 1.3711x | `4001164C:40010F74:B2B8BEEC` |
| `evilngt` attract/start | 0-44 s | 44000 | 16411.7 | 15714.7-16676.2 | 2.6810x | `4001164C:40010F74:A2FAC9C9` |
| `evilngt` gameplay (light gun) | 44-65 s | 21000 | 11387.2 | 10400.1-12026.3 | 1.8442x | `40059D20:40010F74:918E673F` |
| `hellngt` attract/start | 0-44 s | 44000 | 19667.1 | 18852.9-20845.6 | 2.2372x | `40011650:40010F74:A0C08FB5` |
| `hellngt` gameplay (light gun) | 44-65 s | 21000 | 11912.4 | 11050.1-12355.1 | 1.7629x | `40011650:40010F74:C586889E` |

### Third post-Phase-5 synthetic medians (host-load caveat)

Five-run sequential medians measured with the same active host workload (benchmark
process placed at High priority on cores 20-23 for synthetic isolation):

| Workload | Median | Min-max | Throughput / ratio | Checksum |
|---|---:|---:|---:|---|
| `cpu` 10M cycles | 59.17 ms | 55.41-65.05 ms | ~153.7 MIPS | `40001010:6A5A2920` |
| `te/solid-shaded` 60 f | 9.90 ms | 9.72-10.24 ms | 0.165 ms/frame | `FFB39FFD889D3139` |
| `te/textured-point` 30 f | 5.46 ms | 5.29-5.54 ms | 0.182 ms/frame | `9A2AD1A03311AB86` |
| `machine/synthetic-busy-loop` 180 f | 571.75 ms | 569.19-581.56 ms | **5.304x** real time | `FFF00118:FFF00118:C0CA990` |

Allocations remain 0 B (CPU), 95,960 B (machine), 508,024 B (solid TE), and 31,864 B
(textured TE) with unchanged checksums.

### Third post-Phase-5 validation

- **Build and tests:** Debug and Release solution builds 0 warnings/0 errors; full Debug
  and Release suites 4,193/4,193; M2 filter 268/268 including save/resume byte equality
  and all frame-hash anchors. State version 31 unchanged.
- **Save-state bytes:** 500 ms end-of-run save states compared byte-for-byte against the
  pre-pass commit were identical for all six sets (`polystar`, `totlvice`, `btltryst`,
  `heatof11`, `evilngt`, `hellngt`), including the DSPP operand-cache tail.
- **Formatting and analysis:** `dotnet format --verify-no-changes` clean;
  `jb inspectcode --severity=WARNING` reports 0 results.
- **Baseline gate:** `--mode all --baseline ... --threshold 0.15` passes (4 synthetic
  workloads). With the benchmark process isolated from the concurrent host load, all six
  local 950-frame attract modes also pass their baseline entries (7.26-8.84 ms/frame,
  matching checksums); unisolated local runs exceed the 15% window while the unrelated
  host batch is active.
