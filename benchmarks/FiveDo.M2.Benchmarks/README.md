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
