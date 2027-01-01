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
  --baseline benchmarks/FiveDo.M2.Benchmarks/baselines/m2-perf-2027-01-01-win-x64.json --threshold 0.15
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

The committed baseline JSON (`baselines/m2-perf-2027-01-01-win-x64.json`) was captured
sequentially on:

- **CPU:** AMD Ryzen 9 7900 12-Core Processor (12 cores / 24 logical processors)
- **RAM:** 31 GB
- **OS:** Windows 11 Pro 10.0.26300 (Windows 10.0.26300 reported by .NET)
- **Runtime:** .NET 11.0.1 (SDK 11.0.100)
- **Power plan:** High performance

Measurement protocol: Release build, no debugger, sequential runs (no concurrent build/test
or benchmark), warmups where applicable, and the `--baseline` gate compares `msPerUnit` and
checksums. The committed baseline JSON is a single reference pass per scenario; formal gate
runs should repeat each scenario 5 times and compare medians. Host timing is noisy; always
record the host and runtime with new numbers.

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
# CPU sampling (relative shares; absolute timings change under sampling)
dotnet-trace collect --profile cpu-sampling --output artifacts/m2-bench/traces/polystar.nettrace -- `
  dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- --mode polystar --frames 950 --render
dotnet-trace report topN artifacts/m2-bench/traces/polystar.nettrace --number 50

# Counters + optional phase timings for attribution
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release --no-build -- `
  --mode polystar --state-in artifacts/m2-bench/states/polystar-28s.m2state `
  --input-profile polystar-gameplay --duration-ms 14000 --counters --timings --json
```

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

## Hotspot ledger (Phase 1 template)

Keep local traces/states in `artifacts/m2-bench/`; record committed measurements and the
ranked ledger here.

### Run log

| Commit | Date | Host | Scenario | Flags | Elapsed ms | ms/unit | Real-time | Checksum | Notes |
|---|---|---|---|---|---:|---:|---:|---|---|

### Ranked optimization ledger

| Rank | Area / item | Evidence (profile/counter) | Cost share | Expected gain | Risk | Phase |
|---:|---|---|---:|---:|---|---|---|
| 1 |  |  |  |  |  |  |
| 2 |  |  |  |  |  |  |
| 3 |  |  |  |  |  |  |
