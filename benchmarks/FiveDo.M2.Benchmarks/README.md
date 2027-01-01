# FiveDo.M2.Benchmarks

Deterministic benchmarks for the pure C# 3DO M2 core (`FiveDo.M2`).

## Commands

```powershell
# All synthetic workloads (no copyrighted media required)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode all --cycles 10000000 --json

# Single synthetic workload
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode cpu
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode te
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode machine

# Optional local-media checks (skip/error only when local ROM ZIP/CHD are absent)
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode polystar --frames 950
dotnet run --project benchmarks/FiveDo.M2.Benchmarks -c Release -- --mode totlvice --frames 950
```

Options:

- `--mode cpu|te|machine|all|polystar|totlvice`
- `--cycles N` — PowerPC 602 clock cycles for the synthetic CPU benchmark (default 10,000,000)
- `--frames N` — frames for TE, synthetic machine, or local-media benchmarks
- `--warmup N` — warmup frames (or millions of CPU cycles) before measurement
- `--render` — attach a VDU frame sink for synthetic machine/local runs
- `--rom-zip PATH`, `--chd PATH` — override local media paths
- `--json` — emit JSON report (`{"ok":true,"results":[...]}`)
- `--baseline PATH` — fail with exit code 3 when any matching workload regresses beyond `--threshold` (default 0.25) relative to the baseline JSON
- `--threshold R` — allowed fractional slowdown when comparing with `--baseline`

## Workloads

- `cpu / synthetic-ppc602-mix` — infinite PPC602 loop exercising arithmetic, shifts, compare, multiply, load/store and branches; reports cycles/sec, MIPS and instruction counts.
- `te / solid-shaded-30720tri-640x240` — 512 Gouraud-shaded triangles repeated 60 times per synthetic frame.
- `te / textured-point-1024tri-640x240` — 128 point-sampled PIP-textured triangles repeated 8 times per synthetic frame.
- `machine / synthetic-busy-loop` — both PPC602 CPUs execute a synthetic busy loop inside a full `M2Machine` with scheduler, DSPP and DAC timer.
- `polystar` / `totlvice` — local-media boot/attract runs (hash/PC checksum, emulated real-time ratio, allocation count).

No ROMs, CHDs, ISO images or captures are committed; local-media modes read user-supplied files only.

## Measured baseline (dev x64 host, 2027-01-01)

Host timing is noisy; run local/TE benchmarks sequentially (not alongside a build or
test run) and use longer local runs for comparisons. The 2026-12-22 snapshot recorded
~2.0-2.1 s for the synthetic machine and ~17-18 s for 950-frame Polystars before the
late-December protection-only/MMU work; the 2027-01-01 pass below was measured
back-to-back on the same host after optimizing the PO/TLB-heavy and dispatch paths.

Optimizations in the 2027-01-01 pass:

- Per-physical-code-page write generations so checksum validation only rescans a
  sequence when one of its own code pages changed instead of on every code-page write.
- Precomputed window-local linear-next and intra-block branch-target links replacing
  per-dispatch dictionary lookups (window-local only, preserving save/resume state
  metadata determinism).
- Protection-only translation-cache fast path in data/fetch translation, direct PO
  cache lookup in `TranslateDataAddress`, and skipping translation-signature recompute
  when `MSR` bits unrelated to translation change.
- Fast writable main-RAM store path bypassing bus region lookup when no diagnostic
  observer is attached; `M2BusRegion` is a reference type so region lookup no longer
  copies a GC-reference-bearing struct.
- JIT tight self-loop emission for unconditional branch-to-self blocks; the block loops
  inside JIT code until slice exit, interrupt/soft-reset, translation change, or code
  write generation change, then falls back to the normal dispatch path.
- Removed redundant scheduler execution-offset updates from every timing flush (device
  bus accesses still set the exact execution time before accessing the device).

| Workload | 2027-01-01 baseline | After pass |
|---|---:|---:|
| `cpu` 10M cycles `StepCycle` | - | ~184 ms (~49.5 MIPS) |
| `te` solid 60 frames | - | ~103 ms (1.72 ms/frame) |
| `te` textured 30 frames | - | ~44 ms (1.48 ms/frame) |
| `machine` 180 frames | 2.61 s (`1.16x`) | 2.10 s (`1.44x` real-time) |
| `polystar` 950 frames (local media) | 40.44 s (`0.396x`) | 33.59 s (`0.476x` real-time) |
| `totlvice` 950 frames (local media) | - | 30.49 s (`0.525x` real-time) |

The 200-frame Polystars run improved from 7.45 s to ~5.55 s (~25%) with identical
checksum (`4005C528:40010F08:BEAE241D`); the 950-frame Polystars frame hash remains
`1DBCA925` and the synthetic-machine checksum is unchanged (`FFF00118:FFF00118:C0CA990`).
Save-state version remains 30 and JIT/block-cache data stay host-only; save/resume
stays byte-identical.

Remaining gaps: Polystars and Total Vice are still below real time in this local
snapshot (previously reported 0.91-0.95x/1.10x figures predate the PO/MMU work), and the
30 s Evil Night, Hell Night, Heat of Eleven, and World Soccer runs remain roughly
59-79 s wall in the 2026-12-31 measurements. Interpreter fallback on
PO/TLB-heavy code and further block-dispatch/loop fusion remain open targets.
