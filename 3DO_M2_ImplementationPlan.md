# 3DO M2 Core Implementation Plan

**Branch:** `research/3do-m2-core`

**Baseline commit:** `7991492f` - CPU block JIT, batched scheduling, and TE hot-path optimizations

**Date:** 2026-12-30

## 1. Purpose and Boundaries

Implement a pure C# 3DO M2 core (`FiveDo.M2`) as a standalone sibling to the existing
3DO core. Do not extend `FiveDoMachine` or reuse 3DO ARM/CEL types for M2 execution.

Two tracks share the same hardware core:

1. **Konami M2 arcade** — primary product target (`polystar`, `totlvice`, `btltryst`,
   `heatof11`, `evilngt`, `hellngt`).
2. **Home FZ-35S / FZ-21S prototypes** — separate research track; reuse BDA, VDU, TE,
   DSPP, CDE, and PPC602 but do not block arcade delivery on it.

Rules:

- Do not commit ROMs, BIOS files, CHDs, game assets, source archives, or local
  MAME/video/audio captures. Keep copyrighted or user-supplied material under the
  gitignored `artifacts/` tree.
- Tests must build and pass without copyrighted data; local-media tests skip cleanly.
- Port only audited BSD-3-Clause MAME code. MiSTer GPL-3 material is behavioral
  reference only. Do not copy Portfolio OS source into the repository.
- Keep `dotnet build 5DO.sln -c Debug`, `dotnet test`, `dotnet format --verify-no-changes`,
  and `jb inspectcode --severity=WARNING` clean.
- Bump machine state version whenever serialized state changes and add round-trip tests.

## 2. Current Baseline

Landed on the branch:

- **M0–M2 boot path:** deterministic scheduler, bus, BDA PowerBus/MemCtl/VDU, CDE DMA,
  CR589 ATAPI + CD-DA, 93C46 EEPROM, M48T58 timekeeper, Konami I/O and light guns,
  board configs for all six arcade sets.
- **PPC602:** interpreter, MMU/BAT/exceptions/FPU/SPRs, MAME 0.289-compatible PowerPC
  602 instruction cycle timing (including the 100-cycle `MFTB TBL` and `MFSPR TBL`/`DEC`
  read costs) and branch folding; MPEG unit/parser/reference-picture state is included
  in machine state version 9 (version 8 introduced the cycle timing state).
- **Video:** VDU display-list parser/scanout and raw-frame sink; Triangle Engine
  register/list/raster/texture/blend core with documented hardware compressed
  `TEXLOAD` decompression, uncompressed regular `TEXLOAD`, literal
  texel-depth/TRAM-extraction fixes, and the remaining MAME-unsupported
  `long`/`point` vertex paths throwing `NotSupportedException` (the flat-top
  fixed-point wrap special case follows MAME's intended endpoint swap); pure-C#
  MPEG unit, bitstream parser/DMA handshake, output formatter, and ISO 11172-2 MPEG-1
  video decoder (I/P/B, VLCs, IDCT, motion compensation, 16/32 bpp CSC/dither output,
  interrupts lines 26/20).
- **Audio:** DSPP Bulldog core with 1.536 MHz R2R DAC streams and MAME lofi
  1.536-to-0.0441 MHz resampler, YMZ280B with MAME stream-update chunking/deferred
  side effects and lofi 88.2-to-44.1 kHz resampler, CD-DA, WAV capture, deterministic
  44.1 kHz mixer, and a standalone pure-C# ISO/IEC 11172-3 MPEG-1 Layer II audio
  decoder (`M2Mpeg1AudioDecoder`; guest-software codec, no machine-state change).
- **Validation:** 245 M2 tests passing (including 3 TE regular-TEXLOAD/literal-sampling
  tests, a compressed-TEXLOAD string/run/transparent group test, a CDE register
  byte/halfword lane-write preservation test, 6 SplitterJr home
  battery/RTC tests, 5 home MicroSlot storage tests, VDU
  register readback/lane writes, Battle Tryst FMV display, opening-stream audio, and
  input-script character-select/gameplay save/resume checkpoints, CDE
  Dallas/LoneStar unique-ID tests, YMZ280B lofi interpolation/state tests, DSPP
  DAC/lofi golden/state tests, YMZ280B stream-update tests, PPC602 TBL/DEC
  read-cost tests, extended analog-stick/steering-wheel pod tests, light-gun pod
  tests, 3 splitter-pod tests, 2 keyboard-pod tests, 3 home prototype validation tests, 7 MPEG Layer II audio decoder tests, 2 LCCD
  digital-audio sector tests, 3 LCCD subcode-streaming/Q/DMA tests, 1 LCCD
  speed/fine-pitch cadence test, 15 PPC602 protection-only/TLB/TGPR/cache tests, 4
  media-gated M2 attract/save-resume tests (Evil Night, Heat of Eleven '98, Hell
  Night, World Soccer Championship), 2 Evil Night/Hell Night coin-start/Chapter 1
  gameplay save/resume tests, a Heat of Eleven '98 team-select/view/bracket/match
  kickoff save/resume test, a Total Vice AAB/JAD/UAC/AAC/EAC regional shared-stop
  save/resume test, an Evil Night gun-coordinate/trigger/reload save/resume test, a
  Hell Night gun-coordinate/trigger/skeleton save/resume test, a Battle Tryst
  service-menu BOOKKEEPING clock/save-resume test, and a Heat of Eleven '98
  service-menu SYSTEM CLOCK save/resume test, an Evil Night service-menu SYSTEM CLOCK
  save/resume test, a Hell Night service-menu SYSTEM CLOCK save/resume test, and a Hell
  Night AimUp-reload/continue save/resume test, an Evil Night 40-65 s gameplay
  audio hash/RMS parity test, a Hell Night 40-65 s gameplay audio hash/RMS test, and a
  Hell Night 40-58 s no-trigger audio hash/RMS parity test, and a Heat of Eleven '98
  40-65 s gameplay audio hash/RMS test, Evil Night/Hell Night AimUp-reload
  continue/game-over save/resume tests, a Heat of Eleven '98 Japan team-select/VS/match
  kickoff save/resume test, and a Battle Tryst 15-18 s opening-stream audio test;
  3,700 solution tests passing); all six arcade sets
  reach attract/boot checkpoints with
  MAME frame parity; Total Vice gameplay audio and frames validated through 40 s;
  YMZ280B real-set audio and M48T58 lane mapping fixed. Battle Tryst MPEG-1 FMV video
  decodes live from ~15.2 s at ~30 pictures/s with zero decode errors and save/resume
  parity through 16.5 s; local reference-decoder comparisons are byte-identical
  (ffmpeg I/P/B stream and 32 real Battle Tryst pictures replayed through `m2mpeg_unit`).
- **Home track (2026-12-30):** `CreateHomeFz35s()`, `M2RasterPreset.HomeNtsc`, and
  `M2Cde.HomeSystemConfig` boot the verified FZ-35S BIOS through DIPIR; the new CDE CD
  command/status FIFO, CD DMA channels, and original-C# LCCD drive model load the signed
  `ponponland.iso` prototype through OperaFS/`System.m2` to a full 640x240 banner frame
  (CDE/LCCD fields entered machine state version 10). Two-field 480i interlace
  alternates `FV0A`/`FV1A` fields (`VLOC` VIDEOFIELD) and renders combined
  768x524/640x480 frames while keeping the 640x240 field preview; the BIOS `Please
  Wait` screen and banner both produce full 480-line frames (no serialized-state
  change). The control-port model adds the eight registers, line-timed DMA input
  buffer, status/enable bit handling, PowerBus interrupt line 22, and a virtual M2
  control pad responder; machine state version 11 serializes control-port registers and
  diagnostics. The Portfolio `controlport` driver/EventBroker now runs cleanly
  (transfers every field); Start+A in the `ponponland` banner launches the next
  prototype scene, and the TE regular `TEXLOAD` pass implements the hardware
  bitstream row copy so input-driven probing renders the startup-disk menu, loading
  screens, and the `Pon Pon Land Project Presents` card; a no-input run renders the
  prototype's changing attract sequence across 12-35 s (title card, cartoon stills,
  snow scene, fireworks, patterned ball). Three new synthetic TE tests cover
  destination-row cropping, unaligned bit copies, MMDMA byte parity, and literal
  16/32-bit texel sampling. `M2SplitterJr` adds the home battery-backed RTC/NVRAM at
  `0x3d000000` (serial line bit-bang, 15-byte nibble-mode NVRAM, decimal RTC with
  counter-reset and digit-increment programming, PONC/SYSR handshake, deterministic
  1 Hz tick) and moved machine state to version 12; six tests cover the lock/NVRAM
  protocol, RTC rollover/reset, Portfolio `WriteBattClock` sequencing, serial framing,
  device round-trip, and machine mapping. `M2MicroSlot` adds the home CDE MicroSlot
  controller and optional slot-0 MicroCard storage image (status/clock-reset/CARDLESS/
  ATTN/FIFO flags, `RWS`/`WOB`/`WO` commands, generic identify/attention/download and
  storage-card read/write protocol), moving machine state to version 13; five tests
  cover cardless/reset/arcade behavior, DIPIR storage-card reads, downloadable and
  read/write storage-card sequences, MicroSlot state round-trip, and machine state
  round-trip with a card image. `M2Pcmcia`/`M2PcmciaCard` add home CDE PCMCIA slots
  5-7 registers, setup/cycle readback, slot 5/6 common/attribute windows, synthetic
  little-endian VISA ROM download, and optional card images, moving machine state to
  version 14; five tests cover probe/memory access, write-protect/arcade cardless
  behavior, VISA sequencing, setup/cycle/slot-7/reset behavior, and machine state
  round-trip. The CDE DMA pass implements PowerBus-to-BioBus writes for 8/16-bit
  channels, readable current/next descriptor registers, fixed BioBus addressing for
  `CDE_READ_SETUP_IO`, and next-descriptor chaining; four tests cover 8/16-bit writes,
  chained descriptors, PCMCIA card DMA writes, and pending-chain machine state
  round-trip (machine state remains version 14). The control-port output pass adds
  `CPOA` output capture, M2 pad audio-controller advertisement, two-bit pad audio
  channel decoding from the final output byte, and state version 15 serialization;
  two tests cover capture/audio parsing/reset and machine-state round-trip. The
  multi-pad control-chain pass generalizes the control port to 1-4 daisy-chained M2
  pads using `Player1`..`Player4` and `StartMask` bits 0-3, decoding per-pad audio
  channels from the final output bytes and serializing pad count/channels in state
  version 16; a new chain test and expanded machine state round-trip cover it. The
  CDE GPIO pass adds `CDE_GPIO1`/`CDE_GPIO2` register/readback, external input levels,
  and edge interrupts with state version 17 and three tests. The BDA GPIO audio-mute
  pass exposes MREF GPIO output queries and applies GPIO0 mute to mixed audio while
  keeping source state advancing; two tests cover GPIO modes and mute/unmute mixing
  (machine state remains version 17). The non-pad control-port pod pass adds optional
  `0x49` mouse and `0x41` stereo-glasses devices after the M2 pad chain, with the
  mouse ten-bit delta/button report, glasses output state decoding, and serialized
  pod settings in machine state version 18; two tests cover mouse/glasses encoding,
  output decoding and delta clamping (162 M2 tests). The VDU/FMV checkpoint pass makes
  VDU registers VDC0/1, FV0A/1A, AVDI, VDLI, VCFG, DMT0/1, LFSR, and VRST readable and
  writable through 8/16/32-bit lanes, and extends the Battle Tryst MPEG test to pin
  non-black VDU display frame hashes at 15.6/16.5 s and verify display parity after
  save-state restore (163 M2 tests; state version stays 18). The CDE unique-ID pass
  adds Dallas/LoneStar 1-wire ROM decoding for `CDE_UNIQ_ID_CMD`/`RD`, reset/write/read
  slot timing, READ ROM `0x33` plus LSB-first 64-bit reads, CRC ROM generation,
  absent-chip stub behavior, and serialized command/read state in machine state
  version 19; `CreateHomeFz35s()` attaches a synthetic serial-1 ROM, with two tests
  covering the Portfolio sequence and mid-transaction state round-trips (165 M2
  tests). The YMZ280B lofi pass replaces the two-frame native average with MAME's
  `audio_resampler_lofi` 88.2-to-44.1 kHz resampler (three-sample source divide, cubic
  interpolation tables, 24-bit phase accumulator, four-tap zero history) and serializes
  phase/history in machine state version 20; two tests cover golden interpolation and
  active-resampler state round-trip (167 M2 tests), and local Total Vice capture bands
  now match MAME while remaining time-domain residual reflects YMZ stream-update
  chunking. The 2026-12-30 DSPP DAC/lofi pass adds `M2DspDacStream`, modeling MAME's
  two 1,536,000 Hz 16-bit R2R two's-complement DAC streams, held-value timeline around
  each 44.1 kHz BDA pull, and lofi source divide 35/phase `0xFEC18E` resampling with
  absolute first-pull phase/lookback alignment; timeline, source cursor, resampler
  phase, and four stereo history taps serialize in machine state version 21. Three
  tests cover golden MAME first-pull output, mid-stream stream-state round-trip, and
  active machine state round-trip (170 M2 tests); local Total Vice DSPP gameplay
  spectral bands now match MAME within ~1% across 0-22 kHz with RMS within ~0.1%.
  The 2026-12-30 YMZ280B stream-update/PPC602 timing pass adds `M2Ymz280Stream`,
  modeling MAME's 88.2 kHz source ring/update chunks at data-port writes, status reads
  and 50 Hz sound updates, speculative lookahead through each 20 ms speaker boundary
  with runtime-state rollback, deferred IRQ/status side effects, and lofi
  phase/lookback restart per 20 ms speaker block; wrapper state serializes in machine
  state version 22. It also ports MAME 0.289's 100-cycle `POWERPC_COUNT_READ_TBL`/`DEC`
  costs for `MFTB TBL` and `MFSPR TBL`/`DEC` reads, aligning Total Vice key-on intervals
  (33,325 vs 33,141 cycles), the 22-sample stereo lag, and new C# audio against MAME
  at ~0.995 aligned correlation / ~25 RMS residual (down from ~0.925 / ~209). Five
  YMZ stream tests and two PPC602 timing tests cover the new behavior (177 M2 tests).
  The 2026-12-30 home extended-stick pod pass adds optional `AnalogStickEnabled` (0x01)
  and `SteeringWheelEnabled` (0x06) control-port pods using Portfolio's
  `StickDriver`/`SteeringWheelDriver` nine-byte extended-ID layout (0x70 header,
  8 payload bytes, three packed ten-bit axes, upper button bits) with `M2StickInput`
  axes clamped to 0..1023, and serializes both pod settings in machine state version 23;
  one new test covers stream encoding/clamping/decoding and machine-state round-trip
  coverage was expanded (178 M2 tests). The 2026-12-30 home light-gun pod pass adds
  `LightGunEnabled`, emitting Portfolio `LightGunDriver`'s five-byte 0x4D report
  (upper button bits, 20-bit counter, five-bit line-pulse count) from
  `M2InputState.LightGun`/`M2LightGunInput`, decodes eight output bits through
  `LightGunOutput`, and serializes the pod setting in machine state version 24; one
  new test covers report encoding/masking/output decoding with machine-state round-trip
  coverage expanded (179 M2 tests). The 2026-12-31 Battle Tryst input-script test drives
  coin/start and character-select confirmations to the Zankoku vs Nadjeed Stage 1
  fight, pinning rendered VDU frame hashes at 20/22/26/28/30 s (character select/VS,
  round start, and knockdown gameplay) and verifying save/resume from 28 s to 30 s
  reproduces frames, audio, and byte-identical state. The 2026-12-31 TE compressed
  `TEXLOAD` pass replaces MAME's unfinished loader with the documented hardware
  decompressor (string/run/transparent control bytes, source types/constants,
  indexed/literal expansion, 4-to-7-bit alpha replication, SSB/alpha/color defaults,
  and multi-word big-endian TRAM bit packing); Battle Tryst character-select/VS
  backgrounds and portraits now render cleanly, and a synthetic group test covers
  offsets, constants, expansions, transparency, and word-crossing packing (198 M2
  tests). The 2026-12-31 CDE register-lane pass preserves adjacent lanes when byte or
  16-bit bus writes update SDBG control, GPIO, BBLOCK, interrupt-enable, PCMCIA
  configuration, and DMA descriptor registers, with a synthetic SDBG/BBLOCK lane-write
  test (199 M2 tests). The
  2026-12-31 home splitter-pod pass adds optional
  `SplitterEnabled` for the Portfolio 0x56 control-port splitter after the pads and
  before the peripheral pods: it emits the four-byte input block with the big-endian
  24-bit readback of the captured 32-bit output word, exposes `SplitterOutput`/
  `SplitterReadback`, shifts peripheral output bit offsets by its 32 bits, and
  serializes the pod setting in machine state version 27; three new tests cover
  readback/bit shifting, the `SplitterDriver` configuration-word count, and
  machine-state round-trip including downstream readback after restore (197 M2 tests,
  198 with the compressed-TEXLOAD group test).
  Home prototype ISOs also mount with `OperaFileSystem`; physical/signed
  card media validation remains open, along with other prototype media.
- **Performance (2026-12-22):** committed `benchmarks/FiveDo.M2.Benchmarks`; host-only
  PPC602 decoded block cache/managed IL JIT, 16-cycle machine batching with per-cycle
  scheduler time reporting, shared cross-CPU code-page invalidation, VDU raster fast
  paths, and TE span/blend hot-loop hoisting. Differential JIT tests live in
  `PowerPc602BlockJitTests`; 106 M2 tests and 3,561 solution tests pass.

Already-known gaps are tracked in `docs/Create3doM2Core.md` and
`tools/m2-oracle/README.md`.

## 3. Priority Order and Exit Criteria

| Order | Workstream | Goal / exit criteria |
|---:|---|---|
| 1 | Playable arcade MVP + deterministic checkpoints | Polystars and Total Vice gameplay reproducible from save states with committed frame/audio/state checks. |
| 2 | Performance and benchmark gate | Committed benchmark path, measured baseline, block cache/JIT or equivalent speedup; no state/trace regressions. |
| 3 | Remaining arcade depth + MPEG | Per-title gameplay/service/audio validation; MPEG device and decoder unblock Battle Tryst FMV and home reuse. |
| 4 | 5DO product integration | M2 launches from UI/CLI with input, saves, NVRAM, packaging, docs, and no 3DO regressions. |
| 5 | Optional hardware extensions / home track | Decide and implement only after arcade MVP is stable; LCCD CD, DIPIR OS loading, two-field 480i interlace, control-port/M2-pad input, and TE regular `TEXLOAD` are landed, while home storage/I/O remains. |

## 4. Workstream A — Playable Arcade MVP and Deterministic Checkpoints (P0)

### A1. Polystars gameplay parity
- Extend local MAME input injection oracle runs from title/attract through coin, start,
  control select, stage start, active gameplay, pause, game over/continue, and reset.
- Capture matching checkpoints: PC/CPU state, frame hash, RAM hash, audio RMS/hash.
- Fix remaining timing/task differences instead of hiding them behind tolerances.
- Validate NVRAM/EEPROM defaults, writes, persistence, and reset-to-default behavior.
- Convert local-only checks into media-gated tests under `tests/FiveDo.Tests/M2/`.

### A2. Deterministic save/resume checkpoints
- Add reusable checkpoint utilities for machine state + external disc/NVRAM state.
- Test save at fixed time, continue original vs restored, compare frames/audio/PC/RAM
  for long windows.
- Cover both CPUs, scheduler timers, VDU/TE, DSPP, YMZ280B, CR589/CD-DA, and input state.
- Keep checkpoint fixtures synthetic or derived without copyrighted assets in the repo.

### A3. Total Vice and other sets playable loops
- Extend Total Vice validation beyond 40 s through menus/gameplay transitions and
  stage/continue paths with light-gun input.
- Repeat a minimal gameplay smoke for Evil Night/Hell Night (guns), Heat of Eleven
  (soft-lock/team selection), and Battle Tryst (FMV/fallback and fighting loop).
- Record per-title compatibility evidence in `docs/Create3doM2Core.md` and summarize
  user-facing status in `docs/Compatibility.md` / `docs/KnownIssues.md` at integration.

**Done when:** Polystars and Total Vice have committed local-media-gated gameplay
checkpoint tests, save/resume parity, and documented NVRAM behavior.

## 5. Workstream B — Performance and Benchmarking (P0/P1)

Before this pass, a 16 s Polystars headless run took ~27.4 s wall (~0.58x real time).
After the 2026-12-22 optimization pass, 950-frame Polystars runs in ~17-18 s
(~0.91-0.95x real time) versus 30.15 s (~0.53x) before; 950-frame Total Vice measured
14.50 s (~1.10x); synthetic machine 180 frames improved from 7.11 s (~0.43x) to
~2.0-2.1 s; and steady-state 600-frame TE runs improved ~12-14% (~495 ms to ~435 ms
solid, ~359 ms to ~309 ms textured) with unchanged hashes. All 106 M2 tests and 3,561
solution tests pass, including the new JIT differential and shared code-page tests.

### B1. Committed benchmark path
- Add deterministic M2 modes to `benchmarks/FiveDo.Benchmarks` or a sibling
  `FiveDo.M2.Benchmarks` project:
  - synthetic PPC602 instruction/timing mix,
  - synthetic TE triangle/texture/blend workload,
  - full synthetic M2 machine tick loop,
  - optional local-media Polystars/Total Vice timeline run.
- Emit JSON with per-frame CPU/TE/bus/audio timing, allocation counts, and hash
  fingerprints; support baseline comparison/gates like existing 3DO benchmarks.

### B2. Optimize CPU execution
- Profile `PowerPc602.StepCycle`, `ApplyInstructionTiming`, bus address translation,
  and scheduler dispatch.
- Implement a pure-C# basic-block cache or managed IL/JIT execution path for the 602:
  - decode once into compact host-side block representation;
  - preserve MAME-compatible arithmetic, FPU, exception, cycle/folding semantics;
  - keep JIT/block caches out of save states;
  - invalidate blocks on code-memory writes.
- Provide interpreter fallback and differential tests comparing interpreter vs cached
  execution on the same traces/states.

### B3. Optimize TE, bus, and scheduling
- Remove per-span allocations and virtual-call overhead in hot TE paths; use typed
  spans/pointers only where safe and benchmarked.
- Batch scheduler ticks/timers and fast-path common tick paths without changing
  deterministic ordering.
- Reduce per-tick audio/bookkeeping overhead; evaluate batched CDE/DMA processing.
- Record before/after CPU samples and wall-clock results.

**Done when:** benchmark gate is committed, interpreter vs optimized execution is
differentially clean, and speedup is documented with remaining bottlenecks.

**Status (2026-12-22):** B1 is committed; B2's decoded block cache and managed IL JIT
are implemented and differential-tested; the B3 TE/bus/scheduler hot-loop pass is
complete and measured. Remaining work is interpreter fallback/per-block dispatch
optimization, audio/CDE DMA batching evaluation, and broader real-time title coverage.

## 6. Workstream C — M4/M5/M7 Completeness and MPEG (P1)

### C1. MPEG device and decoder workstream
- Implement M2 MPEG unit register/DMA/control behavior in C#.
- Implement or integrate an independently licensed pure-C# MPEG-1 video decoder and
  MPEG audio Layer II decoder; decide source/license strategy before coding.
- Route decoded video into VDU/TE output path and decoded audio into mixer/audio sink.
- Validate against synthetic streams and local Battle Tryst/home captures; add unit
  vectors without copyrighted media.
- Provide non-MPEG fallback paths only where MAME does, and document behavior honestly.

**Status (2026-12-31):** MPEG-1 video decoder and M2 MPEG unit/control/formatter are
implemented in pure C# (`M2Mpeg`, `M2Mpeg1VideoDecoder`; design and evidence in
`docs/M2MpegDesign.md`), wired into `M2Machine`, and covered by tests including a
media-gated Battle Tryst FMV save/resume test. Local oracle validation: ffmpeg MPEG-1
I/P/B stream byte-identical to the MiSTer `m2mpegd` reference decoder; 32 real Battle
Tryst pictures replay through `m2mpeg_unit` with identical bookkeeping and formatter
rows (0 failures); live Battle Tryst decodes ~30 pictures/s from ~15.2 s with zero
decode errors. The media-gated Battle Tryst test pins rendered VDU FMV frame hashes at
15.6/16.5 s (0x6758F90E / 0xC0AAF000) and verifies save-state display parity. The
standalone pure-C# MPEG-1 Layer II audio decoder is now implemented too
(`M2Mpeg1AudioDecoder`, `M2Mpeg1AudioTables`): 32/44.1/48 kHz, mono/stereo/dual/joint
intensity stereo, all four allocation tables, grouped codewords, scfsi, CRC skipping
and the ISO 32-band synthesis filter bank; 12 ffmpeg streams match within 1 LSB and
7 audio tests cover golden frames, joint stereo/CRC, reset and rejection. Because M2
MPEG audio decoding is guest/Portfolio software, this adds no `M2Machine` state or
hardware routing (machine state remained version 26 at that pass). Battle Tryst
character-select/gameplay checkpoints are now pinned in `M2GameplayCheckpointTests`;
remaining: broader service-menu page validation and title integration docs.

### C2. Audio parity
- ~~Match MAME's default YMZ280B stream resampling (lofi/HQ configuration as applicable).~~
  **Done 2026-12-30 for YMZ280B lofi:** `M2LofiResampler` ports MAME's
  `audio_resampler_lofi` 88.2-to-44.1 kHz path with source divide 3, cubic
  interpolation tables, `0xAAAAAA` phase step, zero-history startup, 0.5 route gain,
  and state version 20 phase/history; two tests cover golden output and active
  state round-trip.
- ~~Match MAME's DSPP DAC/output filtering path.~~ **Done 2026-12-30.**
  `M2DspDacStream` models MAME's two 1,536,000 Hz (`48000 * 32`) 16-bit R2R
  two's-complement DAC streams and their lofi route (source divide 35, phase step
  `0xFEC18E`, absolute first-pull phase/lookback alignment, held-value timeline) with
  state version 21 serialization; three tests cover golden MAME first-pull output,
  mid-stream state round-trip, and active machine state round-trip. Remaining:
  other-title audio validation (MPEG-1 Layer II audio decoding is now available as
  the standalone `M2Mpeg1AudioDecoder` codec, validated against ffmpeg within 1 LSB).
- ~~Match MAME's YMZ280B stream-update chunking and deferred IRQ timing.~~ **Done
  2026-12-30.** `M2Ymz280Stream` models MAME's 88.2 kHz source stream updates at data
  writes/status reads/50 Hz boundaries, speculative 20 ms lookahead with runtime
  rollback, deferred voice-end IRQ/status, and per-20 ms-block lofi phase/lookback,
  serialized in machine state version 22; five tests cover source chunks/20 ms block
  output, deferred IRQ, status-read rollback, data-write flush, fade-tail chunk
  dependence, and state round-trips. The accompanying MAME 0.289 `MFTB TBL`/`MFSPR
  TBL`/`DEC` 100-cycle read-cost port removes the key-on skew (two timing tests) and
  brings Total Vice YMZ audio to ~0.995 correlation / ~25 residual RMS.
- Validate CD-DA, DSPP, YMZ280B, and mixed output across title/gameplay windows for
  other sets.
- Add deterministic audio hash/RMS tests and mixer/state coverage.

### C3. Per-title functionality
- **Battle Tryst:** compressed TE loads are implemented (character-select/VS and
  gameplay checkpoints pinned), the 15-18 s opening-stream audio mix is pinned with
  save/resume parity, and the service-menu BOOKKEEPING clock page is pinned with
  save/resume parity; remaining service pages, deeper gameplay, longer audio, and
  NVRAM persistence remain.
- **Heat of Eleven '98:** attract/save-resume checkpoints pinned through 30 s, and a
  coin/start/Button-A script selects Brazil on team select and reaches SELECT A VIEW,
  GROUP A ROUND 1, Brazil vs Scotland VS, and match kickoff gameplay with save/resume
  parity through 65 s; a Japan team-select script reaches GROUP H ROUND 1, Japan vs
  Argentina VS, and match kickoff through 70 s after the dual-CPU 1024-tick interleave
  fix resolves the master/slave MP handshake race; the service-menu `SYSTEM CLOCK` page
  is pinned with save/resume parity. Other service pages, longer gameplay, and residual
  animation-phase differences remain.
- **Evil Night / Hell Night:** attract/save-resume checkpoints pinned through 30 s /
  25 s with real PO/TLB translation, and coin-start gameplay checkpoints reach Course
  Select, Chapter 1 transition, and the 3D intro/hallway with save/resume parity
  (through 45 s); Evil Night and Hell Night additionally pin centered light-gun X/Y
  plus repeated trigger input from 44 s through the 46-52 s/44-55 s cinematic and
  gameplay transitions into the 55-65 s `RELOAD YOUR GUN`/skeleton checkpoints, then
  AimUp reload pulses from 65.3 s through Evil Night's 65-80 s continue/game-over
  checkpoints and Hell Night's 65-104 s red-damage/continue/game-over checkpoints, with
  save/resume parity and MAME pixel parity at the late checkpoints. Evil Night and Hell Night service-menu `ADJUST SYSTEM CLOCK`
  pages are pinned with save/resume parity; Hell Night YMZ audio, richer
  aim/P2 reload behavior, and 512×384 ArcRes gameplay checks remain.
- **Total Vice:** regional AAB/JAD/UAC CHDs and AAC/EAC raw cue/bin dumps are pinned at
  the same 1 s color bars and 5-10 s solid-green stop screen as MAME (MAME flags
  AAB/JAD/UAC clones not working/BAD_DUMP), with save/resume parity; working regional
  media/protection, long-run gameplay, and audio transitions remain open.
- **World Soccer Championship JAA:** raw JAA cue/bin with the Heat board config pins
  DEVICE CHECK (`VER.: JAA`) and black-screen checkpoints at 5/10/12 s with save/resume
  parity; identifying matching boot/protection media or recording the confirmed shared
  MAME/C# stopping point remains.
- Add parent/clone ROM/EEPROM/catalog resolution and regional-media parity tests.

### C4. Hardware-accurate extensions (decision-gated)
Matching MAME is the baseline; implement beyond MAME only when needed by a title or
explicitly prioritized:
- TE long/point vertices, LOD/filter variants, Z/blend/color corrections, TE
  timing/DMA/cache model (compressed TEXLOAD decompression, uncompressed regular
  TEXLOAD, literal texel depth, and hardware-order TRAM extraction are now
  implemented).
- CDE remaining register/control quirks (PowerBus↔BioBus DMA, 8-bit DMA,
  current/next descriptor chaining, and GPIO1/GPIO2 are now implemented).
- Control-port additional non-pad pod types (splitter, keyboard, mouse, stereo glasses,
  analog joystick, steering wheel, and light gun are now implemented) and host-side pad
  audio routing (registers, DMA, interrupt line 22, 1-4 audio-capable virtual M2 pads,
  output capture, and per-pad channel settings are now implemented); VDU PAL/raw
  raster timing/VLOC readback and vertical interpolation filtering (home two-field
  480i interlace is now implemented).

## 7. Workstream D — 5DO Integration and Productization (P1/P2, M8)

- Define a narrow M2 session/runner abstraction and raw-frame presenter; integrate with
  Avalonia `MainWindow` without rewriting or regressing 3DO paths.
- Add M2 platform/catalog/library metadata separated from the 3DO game database.
- Expose input configuration/profiles (arcade sticks, light guns, home controller when
  applicable), save-state/NVRAM UI, and portable-mode storage paths.
- Add CLI commands for running, verifying media, smoke tests, state save/load, and
  diagnostics.
- Package all five release bundles (`win-x64`, `win-arm64`, `linux-x64`,
  `linux-arm64`, `osx-arm64`) as self-contained single-file apphosts; include legal
  notices, remove PDB/XML docs, and run cross-platform smoke/validation gates.
- Update compatibility/known-issues/release documentation and licensing notices.

## 8. Workstream E — Home FZ-35S / Prototype Track (P2/P3, M9)

Coordinate with Workstream C MPEG and reuse existing BDA/VDU/TE/DSPP/PPC.

### E1. LCCD CD hardware emulation in CDE
**Done 2026-12-30.** `M2Cde` now models `CDE_CD_CMD_WRT` / `CDE_CD_STS_RD`,
status-ready/status-flush bits, command-write/status interrupts, 12-byte status chunk
batching, CD DMA channels with current/next descriptors, and `M2LccdDrive` implements
the LCCD protocol sufficient for DIPIR: device/mechanism IDs, drive/switch/Q reports,
pause/play, speed/format, TOC/disc info, seek/read Mode 1 sectors, GET_WDATA frames,
and WData energy pattern backed by `ITrackedDiscSource`. `M2Cde` also supports 8-bit
and 16-bit BioBus DMA, clearable BBLOCK bits, and the BBLOCK_EN/write path; arcade
boards keep `HasLccd = false` and the MAME-compatible micro-slot stub so existing
Konami boot behavior is unchanged. State version 10 serializes CD FIFOs, counters,
DMA descriptors, and drive state; unit tests cover CD batching, TOC reports, WData
energy, sector DMA, and round-trip state. Portfolio OS docs/source were used only as
behavioral reference; the implementation is original C#.

**Update 2026-12-31:** `M2LccdDrive` now streams raw 2352-byte audio sectors when
`CD_SECTORFORMAT` selects `DA_SECTOR`/digital audio (format value `0x00`) and
advances the current LBA for audio playback, matching Portfolio's `cd_BlockLength`
and `CopySectorData`/`cdrom` expectations; Mode 1 data formats keep the existing
2344-byte block path. Two new tests cover direct LCCD audio sector blocks and CDE
CD-DMA channel 0 transmission. Machine state remained version 26 at that pass (the
control-port splitter pod later raised it to 27, and the subcode-enable setting below
raised it to 28).

**Update 2026-12-31 (subcode):** `CD_SECTORFORMAT`'s third byte now enables the LCCD
raw subcode stream. `M2LccdDrive` emits one 98-byte raw block per sector (two sync
bytes plus 96 data bytes with bit 7 clear, permuted across three consecutive logical
blocks), generates a standard 96-byte Q subchannel payload (control/ADR, track,
index, absolute and relative BCD MSF, and complemented CRC-16) for both data and
audio tracks, continues past the last valid sector so the guest's three-block
lookahead can complete, and routes the stream to CDE CD-DMA channel 1 alongside the
existing channel-0 data stream. The subcode-enable setting serializes in machine
state version 28. Three new tests cover data-track subcode decode and Q CRC,
audio+subcode generation, and CDE channel-1 DMA delivery; the CDE streaming-state
round-trip test now enables subcode and verifies delivery after restore.
`blockLength >= 2436` guest reads combine the existing data channel with this subcode
channel in the Portfolio driver.

**Update 2026-12-31 (speed/pitch):** `CD_SETSPEED` now decodes the speed multiplier
from the low nibble and treats bit `0x10` as Portfolio's fine-pitch enable, so
single-speed audio (`0x11`) runs at 1x instead of 17x. Single-speed signed pitch
(`0x0A` = +1%, `0xF6` = -1%, 0.1% units) scales the rational sector period; variable
pitch is ignored at other speeds. The existing speed/pitch fields did not change, so
machine state remains version 28 at that pass. One test pins 1,005 ms cadence counts
at 1x normal (75 sectors), +1% (76), -1% (74), and 2x with fine bit (150).

**Update 2026-12-31 (PPC602 protection-only mode/TLB):** `PowerPc602` now implements
the 602 manual's 16-set/two-way ITLB/DTLB architecture instead of MAME's `HID0[PO]`
identity shortcut. PO key=0 remains an identity map (preserving MAME-compatible
`HID0=0x81` behavior), while key=1 (Ks for MSR[PR]=0, Kp for MSR[PR]=1) requires a
TLB hit and selects one of 32 NE (ITLB) or WE (DTLB) protection bits from RPA using
EA[15:19]; PO tags compare SR0's 24-bit VSID plus EA[0:10] at set index EA[11:14].
`tlbld`/`tlbli` load DCMP/ICMP + RPA entries by EA and SRR1[WAY] (normal-mode
set index EA[16:19]), `tlbie` invalidates both ways of the indexed set in both TLBs,
and `tlbia` raises an illegal-instruction program exception. TLB misses populate
IMISS/DMISS, ICMP/DCMP, HASH1/HASH2 and CR0/KEY/D/I/WAY/S/L SRR1 fields; hit/load
LRU updates drive SRR1[WAY]. The core models TGPR GPR0-3 remapping on TLB misses/RFI/
MTMSR, normal page-mode TLB hits with PP/NE/SE and C-bit store misses, BAT IBAT NE/SE
checks, and SEBR/SER ESA gating in PO mode (plus ITLB/BAT SE checks). Architectural
TLB entries, LRU masks, and the TGPR bank serialize in `M2Machine` state version 29;
15 directed tests cover key=0 identity, PO/key=1 misses and fences, two-way/LRU loads
and cached-hit LRU updates, `tlbie` mode-dependent set indexing, illegal `tlbia`,
BAT/page TLB behavior, ESA SEBR/SER gating, TGPR/RFI restoration, and state
continuation/round-trip. JIT blocks containing TLB loads now fall back to the
interpreter and JIT faulting-instruction cycles match the interpreter. Real PO TLB
handler timing shifts Battle Tryst's 30 s gameplay checkpoint from MAME's identity-map
hashes to `0xA9D9EAAA` (save/resume at 28 s→30 s remains byte-identical); Polystars and
Total Vice checkpoints remain unchanged.

**Update 2026-12-31 (PO cross-title validation/cache):** All probed arcade sets
exercise real PO key=1 translation (`HID0=0x90C080`, `SR0=0x20000000`, user `MSR`
with `PR=1`): by 30 s Evil Night performs ~472M PO translations, 27,438 TLB misses,
and 399,015 `tlbld`/`tlbli` calls; Heat of Eleven ~425M/16,888/74,411; Hell Night
~472M/26,338/398,523; World Soccer reaches ~570M/528/9,995 by 12 s. Frame hashes are
unchanged from the pre-MMU baseline at every probed checkpoint and match the pinned
MAME captures at Evil Night 5/10/15/20/25 s, Heat 1/5/10/15/20/25 s, Hell 5/10/15/20 s
(1 s differs only by MAME's light-gun overlay), and World Soccer 5/10/12 s; the
documented 30 s crowd/animation phase differences and 30 s/25 s baseline hashes are
now pinned by four media-gated `M2AttractCheckpointTests` with byte-identical
save-state resume. A host-only per-MMU PO translation cache (generation-invalidated
on TLB/MMU context changes, preserving LRU ways and cached protection faults, not
serialized) improves local title runtimes versus the pre-MMU baseline: Evil Night 30 s
61.6→58.7 s (+4.7%), Heat 30 s 80.1→78.5 s (+1.9%), Hell Night 30 s 66.4→63.1 s
(+5.0%), and World Soccer 12 s 26.0 s uncached→21.8 s (baseline 21.1 s). State version
remains 29.

**Update 2026-12-31 (Evil Night/Hell Night gameplay):** a light-gun input script with
coin at 24 s (200 ms hold) and start at 25 s (200 ms hold) drives both titles from the
warning/title screens through `COURSE SELECT` countdown (9 to 1 at 26-34 s), the
Chapter 1 `UNFORGETTABLE NIGHT` / `HOLD YOUR GUN` transition (36 s), and the 3D intro
and hallway/first-person scene (40-45 s). Local MAME 0.289 input-plugin runs with the
same schedule are pixel-identical to C# at 24-40 s for Evil Night and 24-42 s for Hell
Night (including RTC, title, course select, and Chapter 1 frames); the moving 3D intro
frames at 42/45 s (Evil) and 45 s (Hell) differ only by MAME's next-video-frame snapshot
callback (~10-15 ms after nominal time). Two media-gated `M2LightGunGameplayTests` pin
exact-ms frame hashes and save at 40 s, resuming to 45 s with byte-identical frames,
audio, and serialized state. Machine state remains version 29.

**Update 2026-12-31 (Heat of Eleven '98 gameplay):** coin at 24 s, start at 25 s, and
P1 Button A at 27 s (200 ms holds) select Brazil on the team-select screen and advance
through `SELECT A VIEW` (countdown 8 to 0), `GROUP A ROUND 1` bracket, the Brazil vs
Scotland VS intro, and match kickoff gameplay (clock 01:58/01:56 at 63/65 s). MAME
0.289 input-plugin runs with the same schedule are pixel-identical at 24/25/30/38/40/
42/45/48/50/52/55 s; team-select 26 s differs only in countdown/animation phase
(3,703 pixels; MAME snapshots at 26.01 s), and 58/60/63/65 s are moving VS/gameplay
frames captured on MAME's next-frame callback (~5-14 ms later). Media-gated
`M2HeatOfElevenGameplayTests` pins exact-ms hashes and saves at 60 s, resuming to 65 s
with byte-identical frames, audio, and state; other service pages and longer gameplay
remain open. Machine state remains version 29.

**Update 2026-12-31 (Heat of Eleven '98 Japan team / dual-CPU interleave):** selecting
Japan (coin 24 s, start 25 s, seven Down and two Right pulses at 26.0-27.8 s, Button A
at 28 s) reaches `GROUP H ROUND 1`, the Japan vs Argentina VS intro at 60-62 s, and
match kickoff gameplay (clock 01:57/01:54/01:51 at 65/68/70 s). Previously C# stalled
at the static VS screen, matching MAME 0.289's documented Japan-team soft-lock TODO in
`konamim2.cpp`. Root cause in C# was
coarse CPU interleaving: CPU1 could run far enough ahead while CPU2 was still polling
`MasterReq` inside `SuperMasterRequest`, so CPU1's next MP dispatch was consumed by
`ServiceSlaveExceptions` on CPU2 before the old `SuperMasterRequest` returned to
`SlaveIdleLoop`, dropping the dispatch and leaving `activeIOR`/`waitItem` pending.
Capping `M2Machine.RunUntilTime` CPU slices to a 1024-tick (~15 us) interleave quantum
while CPU2 is in an interrupt-disabled kernel section prevents CPU1 from outrunning the
slave handshake; existing 1ms-driven campaign checkpoints and audio hashes remain unchanged. Media-gated
`M2HeatOfElevenJapanGameplayTests` pins 56/58/60/61/62/65/68/70 s hashes and saves at
65 s resumed to 70 s with byte-identical frames, audio, and state. Machine state remains
version 29.

**Update 2026-12-31 (Total Vice regional sets):** local regional media (AAB `639aab01.chd`,
JAD `639jad01.chd`, UAC `639uac01.chd`, and raw AAC/EAC cue/bin dumps) all boot through
the 1 s color-bar frame (hash `0x3B7A7641`) and then stop on a solid green frame (hash
`0xF14AB995`) at 5-15 s. MAME 0.289 snapshots for AAB/JAD/UAC match the 5/10/15 s green
frame exactly; their 1 s differences are only MAME's transient light-gun crosshair
overlay (478 pixels centered at 301-339 x 111-129). The raw AAC/EAC dumps stop at the
same shared point. Media-gated `M2TotalViceRegionalTests` pins those checkpoints and
5 s-to-10 s save/resume state for all five variants; working regional dumps/protection
and gameplay remain open. Machine state remains version 29.

**Update 2026-12-31 (Evil Night gun input):** Evil Night with centered light-gun
coordinates (`GunX=320`, `GunY=120`) and a 100 ms trigger pulse every 500 ms from 44 s
moves from the 46/48 s door cinematic through the 50-52 s transition into the 55-65 s
gameplay `RELOAD YOUR GUN` state, confirming the `M2KonamiIo` gun X/Y ADC and trigger
path in a real title. Media-gated `M2EvilNightGunTests` pins 46-65 s exact-ms frame
hashes and saves at 55 s then resumes to 65 s with byte-identical frames, audio, and
state; broader aiming/gameplay depth remains open. Machine state remains version 29.

**Update 2026-12-31 (Evil Night gameplay audio):** C# and MAME native 44.1 kHz captures
over the same 40-65 s gun script (MAME aligned at +752 samples) match in overall L/R RMS
(655.8/632.7 vs 655.7/632.6) with 0.9927/0.9914 waveform correlation; per-2 s windows
reach 0.997-1.000 at best lags 750-752 (residual RMS 79/83). Disabling YMZ280B drops
46-48 s correlation from 0.999 to 0.930 and 58-60 s from 0.999 to 0.961; the isolated YMZ
contribution is 114 RMS overall and 258 RMS at 48 s. Media-gated
`M2EvilNightAudioTests` pins 1,102,505 captured frames, FNV-1a sample hash
`0x11728035ABE4CCB7`, and L/R sum-of-squares. Machine state remains version 29.

**Update 2026-12-31 (Evil Night AimUp reload):** continuing the same centered-coordinate
script with 100 ms P1 `AimUp` pulses every 1 s from 65.3 s enters the skeleton combat
continue countdown at 66 s (`CONTINUE 19`), counts down through 67-78 s, and reaches
`GAME OVER` at 80 s. Media-gated `M2EvilNightReloadTests` pins
65/66/67/68/70/72/74/76/78/80 s frame hashes and save at 70 s resumed to 80 s with
byte-identical frames, audio, and state. A local MAME 0.289 reload probe (equivalent
`AimUp` via `GUNY1=0` during the 100 ms pulses, centered `120` otherwise) is
pixel-identical at 65/67/68/70/74/78/80 s; 66 s differs only by MAME's periodic
snapshot callback landing after the countdown tick (`CONTINUE 18` vs 19), and 72/76 s
differ only in skeleton animation phase from the 1-15 ms callback offset. Machine state
remains version 29.

**Update 2026-12-31 (Hell Night gun input):** Hell Night with centered 512x384
light-gun coordinates (`GunX=256`, `GunY=192`) and the same 100 ms trigger pulse every
500 ms from 44 s moves through the 44-55 s cutscene and the 58-65 s skeleton
gameplay/`RELOAD YOUR GUN` state; the 60-63 s frames include the `INSERT COINS`
overlay. Media-gated `M2HellNightGunTests` pins 44-65 s exact-ms frame hashes and saves
at 55 s then resumes to 65 s with byte-identical frames, audio, and state. A local
ignored MAME multi-trigger plugin run (MAME's default light-gun coordinates are
(256,192)) is pixel-identical at 44/46/48/50/52/55/60/63 s; 58 s differs only by 202
pixels in the lower-left shell-ejection animation (programmatic trigger applies on
MAME's next input frame) and 65 s matches MAME at 64.99 s while MAME's 65.009 s snapshot
lands on the next skeleton animation frame. Machine state remains version 29.

**Update 2026-12-31 (Hell Night AimUp reload):** continuing the same centered-coordinate
script with 100 ms P1 `AimUp` pulses every 1 s from 65.3 s exercises the mercury-switch
reload path during skeleton combat, extending gameplay through 66-78 s, the red-damage
frame, the `CONTINUE 19` countdown at 80 s, and `GAME OVER` at 100 s (held through
104 s). Media-gated `M2HellNightReloadTests` pins 65/66/67/68/70/72/74/76/78/80 s and
every even second 82-104 s, with save at 90 s resumed to 104 s byte-identical for frames,
audio, and state. A local MAME 0.289 reload probe (equivalent `AimUp` via `GUNY1=0`
during pulses, centered `192` otherwise) is pixel-identical at every even-second
checkpoint from 80 to 104 s including `GAME OVER` (as well as 66/68/70/74/76 s); 65/72/78 s
differ only in animation/callback phase. Machine state remains version 29.

**Update 2026-12-31 (Hell Night gameplay audio):** C# and MAME native 44.1 kHz captures
over the same 40-65 s gun script (aligned at +8 samples) match overall L/R RMS
(653.7/631.4 vs 653.6/632.3); outside the 56.4-57.6 s skeleton transition the waveform
correlation is 0.9916/0.9910 (residual RMS ~83) and most 2 s windows reach 0.999 at
best lags 8-9. Within 56.4-57.6 s the non-CD-DA DSPP component (YMZ silent there)
appears shifted by ~2224 samples (~50.4 ms) in the triggered capture; follow-up
isolated this to the programmatic MAME trigger pulse, which applies on MAME's next
input frame during the 56.5 s skeleton transition and shifts the resulting
interaction/sound event ~2224 samples later. Disabling YMZ280B isolates substantial
contributions (total 102.6
RMS; 50-52 s correlation 0.992->0.917 with 234 RMS, 54-56 s 0.9995->0.763 with 176
RMS). Media-gated `M2HellNightAudioTests` pins 1,102,505 captured frames, FNV-1a hash
`0x212996A64491CFE3`, and L/R sum-of-squares. Running the same 40-58 s script without
triggers gives exact sample-for-sample parity through 55.0-57.5 s (residual 0; overall
L/R correlation
0.9955/0.9956, residual RMS 60.7, 54 s residual 12.3) and is invariant across
`-nothrottle`, throttled, and `-nodrc` MAME runs; media-gated
`M2HellNightNoTriggerAudioTests` pins 793,804 frames, FNV-1a hash
`0xD4BCFFDB584152F3`, and L/R sum-of-squares. No DSPP emulation delta remains.
Machine state remains version 29.

**Update 2026-12-31 (Battle Tryst service menu):** a 200 ms `Service` pulse at 22 s
opens the service `MAIN MENU` (default cursor `GAME MODE`); a 200 ms Up pulse at 24 s
selects `BOOKKEEPING` and a 200 ms Button A pulse at 26 s opens it. The `BOOKKEEPING`
page shows the live M48T58 `CLOCK ADJUSTMENT` (Jan 1 2000 00:00:26-29 GMT over
26.5-30 s), confirming timekeeper clock wiring at the guest service menu. Media-gated
`M2BattleTrystServiceMenuTests` pins 23.5-30 s frame hashes and save at 28 s resumed to
30 s with byte-identical frames, audio, and state; other service pages and other-title
service menus remain open. Machine state remains version 29.

**Update 2026-12-31 (Battle Tryst opening-stream audio):** a no-input run captures the
15-18 s opening-stream mix, which is DSPP-only (CD-DA inactive). The C# guest applies
the game's 0.72 volume from the `opening.stream` descriptor (`SetStreamVolume` at
~15.28 s), and the media-gated `M2BattleTrystAudioTests` pins 132,301 frames from 15 s,
FNV-1a hash `0x36330F6EF2F52F51`, and L/R sum-of-squares 46,724,712,944, plus the
16-18 s segment (88,200 frames, hash `0x8E4A12BB1E8330B1`, sums 39,093,597,152) with
save at 16 s resumed to 18 s byte-identical for frames, audio, and state. Locally,
MAME 0.289's WAV matches the C# waveform shape at a +2573-sample alignment over the
15.25-15.50 s C# capture window (correlation 0.9999), but MAME stays at the default 1.0
stream volume (consistent with its stubbed MPEG unit stalling the FMV/theater path
before the 0.72 volume command), and its DSPP output then holds stale values after
~15.5 s; MAME is therefore only a partial oracle for Battle Tryst audio. Machine state
remains version 29.

**Update 2026-12-31 (Heat of Eleven '98 service menu):** a 200 ms `Service` pulse at
22 s opens the service `MAIN MENU` (default cursor `I/O CHECK`); two 100 ms P1 Up
pulses at 23.5/23.8 s wrap the cursor to `BOOKKEEPING`, and a 200 ms P1 Start pulse at
24.5 s opens the check (`ADJUST SYSTEM CLOCK`, showing `SYSTEM CLOCK`
`2000/01/01(SAT) 00:00:24..29` over 25-30 s). Media-gated
`M2HeatOfElevenServiceMenuTests` pins 23.5/24.2/25/26.5/28/30 s frame hashes and save at
28 s resumed to 30 s with byte-identical frames, audio, and state. A local MAME 0.289
service-input run is pixel-identical at 23.5/24.2 s; its 25-30 s clock page differs
only in the system-clock text line (1,504-1,553 pixels within y294-306)
because MAME displays the host wall clock while the deterministic C# core shows
2000-01-01 00:00:24..29. Machine state remains version 29.

**Update 2026-12-31 (Evil Night service menu):** a 200 ms `Service` pulse at 22 s
opens the service `MAIN MENU` (default cursor `I/O CHECK`, where Start cycles items
and the gun trigger activates the selected check); seven 100 ms P1 Start pulses at
23.0-24.2 s select `BOOKKEEPING`, and a 100 ms P1 gun-trigger pulse at 24.8 s opens
`ADJUST SYSTEM CLOCK`, showing `DATE 2000/1/1 SAT`, `TIME 0:01:00` and the running GMT
`0:00:25..30` over 25-31 s. Media-gated `M2EvilNightServiceMenuTests` pins
23.5/24.5/25.5/27/29/31 s frame hashes and save at 29 s resumed to 31 s with
byte-identical frames, audio, and state. A local MAME 0.289 service-input run is
pixel-identical at 23.5/24.5 s; its 25.5-31 s clock page differs only in the date/time
value lines (1,440-1,488 pixels within y49-119) because MAME displays the host wall
clock while the deterministic C# core shows 2000-01-01 00:00:25..30. Machine state
remains version 29.

**Update 2026-12-31 (Hell Night service menu):** a 200 ms `Service` pulse at 22 s
opens the 11-item service `MAIN MENU` (no DIP-switch row; default cursor `I/O CHECK`,
Start cycles items and the gun trigger activates the selection); six 100 ms P1 Start
pulses at 23.0-24.0 s select `BOOKKEEPING`, and a 100 ms P1 gun-trigger pulse at 24.8 s
opens `ADJUST SYSTEM CLOCK` (`DATE 2000/1/1 SAT`, `TIME 0:01:00`, running GMT
`0:00:25..30` over 25-31 s). Media-gated `M2HellNightServiceMenuTests` pins
23.5/24.5/25.5/27/29/31 s frame hashes and save at 29 s resumed to 31 s with
byte-identical frames, audio, and state. A local MAME 0.289 service-input run is
pixel-identical at 23.5/24.5 s; its 25.5-31 s clock page differs only in the date/time
value lines (1,323-1,357 pixels within y73-179) because MAME displays the host wall
clock while the deterministic C# core shows 2000-01-01 00:00:25..30. Machine state
remains version 29.

**Update 2026-12-31 (Heat of Eleven '98 gameplay audio):** C# 40-65 s audio under the
coin 24 s/start 25 s/Button A 27 s script is pinned by media-gated
`M2HeatOfElevenAudioTests` (1,102,505 frames, FNV-1a hash `0x2D8A8FE53CE3B866`, L/R
sum-of-squares 1,476,153,030,971/1,102,708,383,920). Component comparison against
MAME 0.289 native 44.1 kHz WAVs (Heat has CD-DA + DSPP, no YMZ280B) shows exact CD-DA
at 44-49 s (lag 0); with MAME input pulses shifted 20 ms earlier
(`23980/24980/26980` ms thresholds, 200 ms holds), gameplay frames at 60/63/65 s match
to 61/77/88 differing pixels and total audio matches sample-for-sample at +8 samples
through 59.25 s and again during 60.75-61.25 s. Residual DSPP-only transient events
remain at 59.25-60.5 s and 61.5-64.75 s (correlation 0.985-0.995, residual 100-180 RMS);
a -37 ms shift selects a different branch entirely. Machine state remains version 30.

### E2. Home video and boot completion
- ~~Implement alternating VDL0/VDL1 480i fields and 640×480 frame timing; keep
  `HomeNtsc` field preview coherent.~~ **Done 2026-12-30.** `HomeNtsc` is a two-field
  timing (`FieldsPerFrame == 2`); `VLOC` bit 14 reports the hardware video field,
  `FV0A`/`FV1A` alternate per field, `RenderFrame` remains a coherent 768x262/640x240
  field preview, and `RenderInterlacedFrame` combines both field display lists into a
  768x524 raster with a 640x480 visible crop (field 0/`FV0A` on odd frame rows, field
  1/`FV1A` on even rows). The scheduler frame sink emits one combined 480i frame per
  field pair. On two-field timings `VDOUBLE` acts as the graphics folio's
  vertical-averaging marker rather than intra-field line repetition, preventing
  `System.m2` banner fields from overrunning the raster; progressive arcade presets
  keep MAME's line doubling. Interlace added no serialized state (the control-port
  pass below updated the machine state to version 11). Unit tests cover field
  alternation/VLOC/combined 480i output, the `VDOUBLE` behavior on home versus arcade
  rasters, and field-pair frame-sink timing; media-gated FZ-35S tests verify combined
  480-line frames for the BIOS `Please Wait` screen and the signed `ponponland` banner.
- ~~Add the home control port and M2 controller input.~~ **Done 2026-12-30.**
  `M2CtrlPort` models `CPIS`/`CPIE`/`CPCFG1`/`CPCFG2`/`CPST`/`CPIA`/`CPOA`/`CPCT`,
  schedules a line-timed DMA transfer from `CPST` with one byte per scanline, writes the
  pad input stream into main RAM at `CPIA`, raises the DMA-complete status/interrupt on
  PowerBus line 22, and exposes the virtual M2 control pad wire bytes decoded by
  Portfolio's `ControlPadDriver` (0xA0 device byte, button/analog bytes, 0xFF chain end).
  `M2Machine` wires the input snapshot (`StickX`/`StickY`, `Buttons` bits 0-8 for
  A/B/C/D/E/F/Trigger/RightShift/LeftShift, `StartMask` bit 0 for Start) and DMA code
  invalidation; machine state version 11 serializes all control-port registers, the
  running transfer, and diagnostics. Unit tests cover the pad stream/decoder byte
  layout, `CPST`-line DMA timing and interrupt gating, and scheduler+port round-trip of
  a pending transfer; the media-gated `ponponland` banner test verifies the guest
  control-port driver keeps completing DMA transfers, presses Start+A on the banner,
  and asserts the next full-screen menu scene renders.
- ~~Implement TE regular (uncompressed) TEXLOAD for home prototype textures.~~
  **Done 2026-12-30.** `M2TriangleEngine` now implements `TXTLDCNTL` load-mode 0
  (`TEXLOAD`) when the compressed bit is clear: `TXTLDWIDTH` (aliased with `UVMAX`)
  carries destination row bits in bits 31-16 and source row bits in bits 15-0,
  `TXTCOUNT` is the row count, `TXTLDCNTL.SRCBITOFF` is the source bit offset, and
  `TXTLDDSTBASE`/`LODBASE0` is the TRAM byte base. Each row copies `dstRowBits` bits
  from main RAM into ascending TRAM bit addresses in M2TX big-endian bitstream order
  (matching MMDMA byte writes for aligned streams); arbitrary source/destination row
  widths, non-byte-aligned bit offsets, and multi-word row packing are supported.
  Literal formats count `3*cDepth + aDepth + SSB` bits, TRAM extraction follows
  hardware big-endian bit order across 32-bit words, and literal texels bypass the
  PIP-index path. Three synthetic tests cover row cropping, unaligned bit copying,
  MMDMA byte-for-byte parity, and 16/32-bit literal sampling; local probing progresses
  from the `ponponland` startup-disk menu through loading to the title card and
  no-input attract sequence. No serialized state changed at the time (state version
  11; the SplitterJr, MicroSlot, and PCMCIA passes below move it through versions
  12-14).
- ~~Implement the home SplitterJr battery-backed RTC/NVRAM at `0x3d000000`.~~ **Done
  2026-12-30.** `M2SplitterJr` implements the Portfolio `batt` folio serial protocol:
  four byte lines (`/CS`, write/read select, clock, data), nibble modes 2/3 for the
  15-byte battery-backed NVRAM, decimal RTC digit counters with `CNT1.CNTR` reset state
  and running increment-on-write digit pulses matching `IncrReg`/`WriteBattClock`
  (including one-based month/day reset and ripple carry), PONC/SYSR/BUSY flags, a
  deterministic 1 Hz calendar tick, optional initial battery image, and machine state
  version 12 serialization. `CreateHomeFz35s()` maps the device and `M2Machine` wires
  reset/save/load. Six tests cover lock/NVRAM nibble transfers, RTC rollover/reset,
  Portfolio clock-set sequence, serial framing/edge behavior, device state round-trip,
  and home machine mapping/state. Local no-input probing confirms `0x3d000000` is no
  longer unmapped and renders the attract sequence through 35 s.
- ~~Implement the home CDE MicroSlot controller and MicroCard storage protocol.~~
  **Done 2026-12-30.** `M2MicroSlot` models the four CDE MicroSlot registers used by
  Portfolio's `microslot`/`microcard`/`storagecard` paths: clock speed and reset,
  `CARDLESS`/`ATTN`/`INFULL`/`OUTFULL`, `RWS`/`WI`/`WOB`/`WO` register handling,
  `OUTSYNCH`/`OUTSELECT`/`OUTRESET`/`OUTIDENTIFY`/`OUTDOWNLOAD`/`OUTATTENREG`, and the
  generic storage-card 6-byte read/write command stream with 24-bit address and
  16-bit length. An optional MicroCard image can be attached in slot 0 with a
  configurable card ID; card writes mutate the image and all controller/card state is
  serialized in machine state version 13. `M2Cde` routes the home registers and
  `M2BoardConfig` exposes `HasMicroSlot`; arcade boards keep the MAME stub. Five tests
  cover cardless/clock-reset/arcade-stub behavior, DIPIR storage-card reads,
  downloadable and read/write storage-card sequences, MicroSlot state round-trip with
  queued response/card writes, and home machine state round-trip with an inserted
  card. Physical/signed MicroCard media validation remains open; cardless `ponponland`
  boot is unchanged.
- ~~Implement home CDE PCMCIA slot configuration, memory windows, and synthetic cards.~~
  **Done 2026-12-30.** `M2Pcmcia`/`M2PcmciaCard` model `CDE_DEV_DETECT`,
  `CDE_DEV_STATE`, `CDE_DEV_ERROR`, `CDE_DEV5/6/7_CONF`, `CDE_DEV5/6/7_VISA_CONF`,
  set/clear register semantics, `CDE_DEVx_SETUP`/`CYCLE_TIME` readback, optional
  per-slot common/attribute card memory with write protection, and serial little-endian
  VISA configuration-ROM download. `CreateHomeFz35s()` sets `HasPcmcia` and maps slot
  5/6 windows (leaving existing Konami windows in place and keeping slot 7
  register-only); arcade boards remain cardless. Slot/card state is serialized in
  machine state version 14. Five tests cover detect/common/attribute window access,
  write-protect/arcade behavior, VISA word sequencing, setup/cycle/slot-7/reset
  behavior, and machine state round-trip; cardless `ponponland` boot is unchanged.
  Physical/signed PCMCIA media validation remains open.
- ~~Implement CDE PowerBus-to-BioBus DMA, next-descriptor registers/chaining, and
  fixed BioBus I/O addressing.~~ **Done 2026-12-30.** `M2Cde` implements both DMA
  directions for 8- and 16-bit channels, readable current/next descriptor registers
  (`CBAD`/`CPAD`/`CCNT` and `NBAD`/`NPAD`/`NCNT`), next-descriptor chaining, and holds
  the BioBus address fixed when `CDE_READ_SETUP_IO` is set; 16-bit PowerBus addresses
  and counts must be word aligned. Four tests cover 8/16-bit writes,
  chained descriptors, PCMCIA card DMA writes/fixed addressing, and machine state
  round-trip of a pending chained write; machine state remains version 14.
- ~~Implement control-port output capture and M2 pad audio-output channel state.~~
  **Done 2026-12-30.** `M2CtrlPort` reads the `CPOA` output buffer at each completed
  transfer and stores the captured bytes, advertises the M2 pad audio-controller bit
  in input byte 2 bit 0, and decodes the two-bit pad audio channel setting packed by
  Portfolio's `ControlPadDriver` in bits 7-6 of the final output byte. Capture bytes
  and channel state are serialized in machine state version 15. Two tests cover
  output capture/audio-channel parsing/reset and machine state round-trip; additional
  pod types and host-side pad audio routing remain open.
- ~~Support multi-pad control-port chains.~~ **Done 2026-12-30.** `M2CtrlPort.PadCount`
  configures 1-4 daisy-chained M2 pads; pad N encodes `M2InputState.Player1`..`Player4`
  with `StartMask` bit N-1 into sequential 8-byte `0xA0` streams followed by `0xFF`
  chain-end fill. Per-pad audio channel settings decode from the final captured output
  bytes in reverse pad order, and pad count plus all four channel values serialize in
  machine state version 16. A multi-pad chain test covers two-pad input/output
  encoding, channel parsing, invalid pad-number validation, reset preservation, and
  the machine-state test was expanded to round-trip two-pad state. Non-pad pod types
  (splitter/mouse/keyboard/glasses) remain open.
- ~~Implement CDE GPIO1/GPIO2 registers and GPIO edge interrupts.~~ **Done
  2026-12-30.** `M2Cde` models `CDE_GPIO1`/`CDE_GPIO2` (`0x030`/`0x034`) writable
  control bits (output value, direction, output select, negative/positive edge
  interrupt), the read-only `RD_VALUE` pin state (driven output or external input),
  and `SetGpioInput` for external pin levels. Enabled rising/falling edges set
  `CDE_GPIO1_INT`/`CDE_GPIO2_INT` in CDE interrupt status and respect the interrupt
  enable gate. Registers and input levels serialize in machine state version 17;
  three tests cover register output/input readback, edge polarity/interrupt gating,
  and home machine state round-trip. These registers are used by the FZ-35S boot code
  (`ConfigureCDE`/`SetROMSysInfo`).
- ~~Implement BDA MREF GPIO audio-mute output handling.~~ **Done 2026-12-30.**
  `M2MemCtl.TryGetGpioOutput` reports whether an MREF GPIO line has both GP and output
  bits set and its level. `M2Machine.IsAudioMuted` reflects GPIO0 (`BDAMREF_GPIO_AUDIOMUTE`)
  as a driven output with value 0, and `OnDacTimer` emits zero mixed samples while
  unmuted: false; DSPP/CD-DA/YMZ state still advances during mute. Two tests cover
  MREF GPIO output/input modes and mute/unmute audio sink behavior; state remains
  version 17 since MREF is already serialized.
- ~~Implement mouse and stereo-glasses control-port pods.~~ **Done 2026-12-30.**
  `M2CtrlPort.MouseEnabled` appends a `0x49` mouse report whose button nibble and
  signed ten-bit X/Y deltas are encoded from `M2InputState.Mouse` (`M2MouseInput`,
  clamped to -512..511); `StereoGlassesEnabled` appends the `0x41` output-only
  glasses pod and decodes its four-bit output after the pad/mouse output bits
  (audio channels, opaque right/left lens). Mouse input state and pod settings
  serialize in machine state version 18; two tests cover mouse/glasses input and
  output decoding plus delta clamping, and machine-state round-trips cover the new
  fields. A follow-up extended-stick pod pass adds optional `AnalogStickEnabled`
  (extended ID 0x01) and `SteeringWheelEnabled` (extended ID 0x06) pods emitting
  Portfolio `StickDriver`/`SteeringWheelDriver` nine-byte streams (`0x70`, 8 payload
  length, three packed ten-bit axes, upper button bits) from `M2InputState.AnalogStick`
  and `M2InputState.SteeringWheel` (`M2StickInput`, axes clamped 0..1023); both pod
  settings serialize in machine state version 23, with one new test covering both
  streams, axis clamping, Portfolio driver decoding, and expanded machine-state
  round-trip coverage (178 M2 tests). A follow-up light-gun pod pass adds optional
  `LightGunEnabled` with the five-byte 0x4D Portfolio `LightGunDriver` report
  (`M2InputState.LightGun`/`M2LightGunInput`: upper button bits, masked 20-bit timing
  counter, masked five-bit line-pulse count) and `LightGunOutput` output-bit decoding;
  the pod setting serializes in machine state version 24, with one new test covering
  encoding/masking/decoding and expanded machine-state round-trip coverage (179 M2
  tests). A follow-up splitter-pod pass adds optional `SplitterEnabled` (0x56) between
  the pads and peripheral pods: its four-byte input block reports the big-endian 24-bit
  readback of the captured 32-bit output word, `SplitterOutput`/`SplitterReadback`
  decode that word, and its 32 output bits shift the peripheral output offsets; the pod
  setting serializes in machine state version 27, with three new tests covering
  readback/shifting, the `SplitterDriver` configuration-word formula, and machine-state
  round-trip (196 M2 tests). The keyboard pod type is implemented in machine state
  version 30 (optional 0x4B pod with a queued PS/2 Scan Code Set 2 byte stream, 24-bit
  input/16-bit output format, PS/2 0xED set-LEDs command decode, and state round-trip).
- ~~Implement CDE Dallas/LoneStar unique-ID interface.~~ **Done 2026-12-30.**
  `M2Cde` accepts an optional 64-bit `UniqueIdRom`, generates valid family/serial/CRC
  values through `CreateDallasUniqueId`, decodes reset/write/read `CDE_UNIQ_ID_CMD`
  slots, returns the `CDE_ID_READY` interrupt, distinguishes present (`0`) from absent
  (`0xFFFFFFFF`) reset readback, and clocks out READ ROM `0x33` bits LSB-first on
  `CDE_UNIQ_ID_RD`. `M2BoardConfig` exposes `UniqueIdRom` and `CreateHomeFz35s()`
  attaches a synthetic serial-1 ROM. Unique-ID command/read state serializes in machine
  state version 19; two tests cover the Portfolio `uniqueid.c` sequence, CRC ROM
  values, absent-chip behavior, and mid-write/mid-read state round-trips.
- ~~Implement MAME lofi YMZ280B stream resampling.~~ **Done 2026-12-30.**
  `M2LofiResampler` implements MAME's `audio_resampler_lofi` 88.2-to-44.1 kHz route:
  source divide `1 + 88200/44100 = 3`, three-sample tap averages, the 0x1001-entry
  cubic interpolation tables, 24-bit phase accumulator stepped by `0xAAAAAA`, four
  zero-history taps, and 0.5 per-channel mix gain. `M2Machine` replaces the two-frame
  average with the resampler and serializes phase plus four stereo history taps in
  machine state version 20. Two tests cover golden startup/values/chunk count and an
  active looping-voice state round-trip. Local Total Vice validation against MAME
  0.289 shows matching residual RMS/peaks and spectral band energy (within ~1% below
  8 kHz); after the `M2Ymz280Stream` update-chunk/deferred-IRQ pass and the MAME
  0.289 PPC602 `MFTB TBL`/`MFSPR TBL`/`DEC` 100-cycle read-cost fix, aligned
  per-channel waveform correlation is ~0.995 with residual RMS ~25 (previously
  ~0.925 / ~209), and both emulators show the same 22-sample stereo left/right lag.
- ~~Implement MAME DSPP 1.536 MHz R2R DAC streams and lofi resampling.~~ **Done
  2026-12-30.** `M2DspDacStream` models the two 16-bit R2R two's-complement DAC
  streams at `48000 * 32 = 1,536,000` Hz, the held-value timeline updated before each
  BDA 44.1 kHz FIFO latch, and MAME's `audio_resampler_lofi` route (source divide 35,
  phase step `0xFEC18E`, first-pull absolute destination/source phase and lookback).
  Timeline, source cursor, resampler phase, and four stereo history taps serialize in
  machine state version 21. Three tests cover a golden MAME first-pull response
  (`0,-113,729,...`), mid-stream state round-trip, and active machine state round-trip.
  Local Total Vice DSPP gameplay audio (35.5-40.9 s) matches MAME spectral bands
  within ~1% across 0-22 kHz (previously 0.88/0.63/0.20 at 4-8/8-16/16-22 kHz) and RMS
  within ~0.1%, with ~0.997 aligned waveform correlation; remaining residual is DSPP
  sample/task timing and CPU skew.
- ~~Implement MAME YMZ280B source-stream update chunking and PPC602 TBL/DEC read
  timing.~~ **Done 2026-12-30.** `M2Ymz280Stream` keeps the 88.2 kHz source ring,
  renders MAME update chunks at data writes/status reads/50 Hz sound updates, rolls
  back speculative lookahead and deferred IRQ/status state on actual updates, and
  restarts lofi phase/lookback at each 20 ms speaker block; wrapper state serializes
  in machine state version 22. `PowerPc602.Timing.cs` and decoded-block timing now
  charge MAME 0.289's 100 cycles for `MFTB TBL` and `MFSPR TBL`/`DEC` reads (1 cycle
  for other reads). Five YMZ stream tests and two PPC602 timing tests cover source
  chunks/20 ms lofi blocks, deferred IRQ, status-read rollback, data-write flush,
  fade-tail chunk dependence, and TBL/DEC read stalls. Total Vice key-on interval is
  now 33,325 C# cycles vs 33,141 MAME, per-write intervals match, YMZ audio aligns at
  ~0.995 correlation / ~25 RMS residual with matching 22-sample stereo lag. Polystars
  and Total Vice frame checkpoints were re-baselined for the corrected CPU timing and
  MAME periodic-snapshot capture times (Polystars `boot_15000ms.png` matches C#
  15010-15020 ms; Total Vice `tv_40000.png` matches C# 40015 ms).
- ~~Port MAME 0.289 PPC602 sequence/DRC cache, TLB, timing, and save-state semantics.~~
  **Done 2026-12-31.** `PowerPc602` decodes MAME-FE-compatible windows/sequences,
  validates checksums and translation signatures at sequence entries, models ICBI/
  TLBIE/TLBIA/MTSR invalidation and VTLB entries, and flushes deferred cycles at
  MAME's memory/sequence boundaries. `M2Scheduler.ScheduleAt` aborts the current
  timeslice whenever the armed timer becomes `first_timer()` (including moving the
  current head later), matching MAME's timer semantics; the next-timer expiry is
  derived from armed timers so stale queue entries cannot alter timeslice boundaries.
  Machine state version 25
  serializes decoded window/sequence/block metadata, effective code pages, VTLB
  snapshot, instruction count, and RAM/boot ROM before CPU decoding; JIT delegates
  and hit counters remain host-only. Media-gated gameplay checkpoints pin the MAME
  hashes again (Polystars 15/28/30/40.1/40.5/41/41.5/42 s `205E_BAE7`/`9731_611B`/
  `79C4_16A9`/`2D48_FFC3`/`B2A4_C3D7`/`D34D_BF71`/`7347_D66F`/`727B_C213`; Total
  Vice 15/24/30/35/40 s `BDE3_6783`/`28E8_7203`/`57FD_EC9B`/`1A1A_395F`) and
  save/resume reproduces frames, audio, and byte-identical full state. MAME
  Heat of Eleven CPU1 traces at 493–500 ms and 500–506 ms match instruction-for-
  instruction after the scheduler change; tests cover sequence-cache and VTLB
  round-trips, scheduler abort semantics, and interpreter/JIT parity. The
  2026-12-31 MPEG register pass adds `VBSCONFIG` (bit 16 snoop enable, read-only
  zero `bufferByteCount` because the parser buffers only its two-byte read-ahead)
  and the stored/readable `DRIVERTYPE` register (0x58), matching the Portfolio
  driver's per-picture register reads/writes; both serialize in machine state
  version 26, with register/lane/state round-trip and full-machine-state tests.
  The 2026-12-31 TE edge pass implements MAME's commented intended RL flat-top
  endpoint swap (`xs = x2`, `xe = x1`), exercised by a wrapping fixed-point
  synthetic triangle, leaving only long/point vertex formats unsupported.
- ~~Complete DIPIR bootstrap/security/OS loading to `System.m2` and home executables.~~
  **Done 2026-12-30 for signed media:** the FZ-35S BIOS boots `ponponland.iso` through
  DIPIR, OperaFS, and the M2 OS to a full 640x240 banner frame (10 s emulated time,
  media-gated test). Unsigned `multimega.iso` is rejected by the retail RSA check.
- Add remaining home I/O, PCMCIA card persistence/media validation, and EEPROM/NVRAM
  behavior; MicroSlot/MicroCard and PCMCIA protocol are implemented with optional
  synthetic card images.
- ~~Validate `multimega`, `poly-wip4`, `ponponland`, Olds disc 2, Shooter 2D; document
  `imsa racing.chd` 16-byte dump offset and missing Oldsmobile disc 1.~~ **Done
  2026-12-31:** `M2HomePrototypeTests` pins `ponponland` no-input attract hashes at
  10/12/15/20/25/30/35 s (`0x2E175A95`/`0x04103EB5`/`0x20803ACF`/`0x30628539`/
  `0xDA009519`/`0x68046615`/`0xF88595ED`), a full 640x480 interlaced frame at 10 s,
  control-port DMA activity, and byte-identical 30 s to 35 s save/resume frames, audio,
  and state. `multimega.iso`, `poly-wip4.iso` (from the ZIP's `poly-wip4.iso` entry),
  and `shootr2d.chd` all stop at the unsigned/retail-RSA `Please Wait` frame
  `0x66C6DB61` with zero control-port DMA at 5 s. Oldsmobile disc 2 (812 entries, a
  companion browser disc with no root `LaunchMe.m2`) boots the BIOS to `0x66C6DB61` at
  1 s, `0x1676B56F` at 2 s, `0x69CA5E55` (`Now Loading ...`) at 5 s, and the black frame
  `0x858E7DC5` at 10 s with active control-port DMA and byte-identical 5 s to 10 s
  save/resume state. `imsa racing.chd` remains a 16-byte-shifted dump; Oldsmobile disc 1
  remains missing/nodump.
- Record home tests as local-media-gated; do not commit BIOS/ISO assets.

## 9. Test, State, and Quality Gates

Every merge/commit should pass:

1. `dotnet build 5DO.sln -c Debug` with zero warnings/errors.
2. `dotnet test 5DO.sln -c Debug --no-build --no-restore`.
3. `dotnet format 5DO.sln --verify-no-changes --no-restore`.
4. `jb inspectcode 5DO.sln --severity=WARNING --no-updates --no-build`.
5. M2 media-gated tests pass locally when media exists and skip cleanly otherwise.
6. State round-trip tests for any state changes; version bump documented.
7. No copyrighted/game data added to tracked files.

Test expansion targets:
- PPC602 directed/random/differential tests for interpreter vs cached/JIT path.
- TE synthetic golden tests for supported and newly added features.
- MPEG bitstream unit tests with generated/synthetic streams.
- Mixer/resampler exactness tests.
- Deterministic checkpoint tests for arcade titles and home boot.
- Benchmark regression baselines.

## 10. Risks and Decisions

- **Performance risk:** pure C# must reach usable speed; prioritize block cache/JIT and
  TE hot paths early and measure continuously.
- **MPEG licensing/implementation:** choose independent implementation or permissive
  source before work; avoid GPL/unknown code.
- **MAME gaps:** some TE/CDE/VDU/MPEG behavior is unimplemented in MAME; decide whether
  to mirror MAME or extend using hardware/MiSTer behavioral evidence.
- **Home hardware uncertainty:** LCCD protocol, home I/O/storage, and remaining video
  filtering/PAL details must be validated from Portfolio OS references and prototype
  media; keep home track isolated from arcade MVP.
- **Copyright/license boundary:** never commit media, BIOS, CHDs, captures, or borrowed
  source; preserve BSD/MIT notices where required.
- **State drift:** JIT-compiled delegates and hit counters stay host-only; deterministic
  decoded sequence/window cache metadata is serialized (state version 25) because
  MAME's hash/compile-window history affects sequence boundaries and cycle flushing.
  Maintain versioned sections and round-trip parity.

## 11. Immediate Next Sprint

1. Build a repeatable local Polystars gameplay checkpoint + save/resume validation
   script and convert it into media-gated tests.
2. Add committed M2 benchmark modes and record a baseline JSON/report.
3. Prototype the PPC602 cached/basic-block execution path behind a switch and measure
   against interpreter on boot traces and benchmark workload.
4. ~~Start the MPEG device/decoder design note and evaluate a pure-C# ISO 11172-2/audio
   implementation approach.~~ Done 2026-12-30/31: pure-C# MPEG unit + ISO 11172-2 video
   decoder + ISO 11172-3 Layer II audio decoder implemented and validated
   (`docs/M2MpegDesign.md`); Battle Tryst FMV display hashes/save-resume parity are
   pinned, with deeper title validation remaining.
5. ~~Keep home LCCD work queued after arcade MVP or in parallel only with dedicated
   ownership; home MPEG reuse can now build on `M2Mpeg`/`M2Mpeg1VideoDecoder`.~~
   Done 2026-12-30: LCCD/CDE CD path lands with signed prototype boot, followed by
   two-field 480i interlace, the control-port/M2-pad input path, TE regular
   `TEXLOAD`/literal-sampling support, SplitterJr home RTC/NVRAM, and the CDE
   MicroSlot/MicroCard storage protocol; local probing reaches the prototype
   startup-disk menu/loading/title and no-input attract sequence, plus PCMCIA
   slots 5-7 registers/memory windows/VISA download, CDE PowerBus-to-BioBus
   DMA/chaining, control-port output capture/pad audio channel state (state version
   15), 1-4 daisy-chained M2 pads (state version 16), CDE GPIO registers/edge
   interrupts (state version 17), mouse/stereo-glasses control-port pods (state version
   18), the CDE Dallas/LoneStar unique-ID interface (state version 19), the MAME
   lofi YMZ280B stream resampler (state version 20), DSPP DAC/lofi stream modeling
   (state version 21), and YMZ280B stream-update chunking/speculation plus the MAME
   0.289 PPC602 TBL/DEC read-cost fix (state version 22), plus extended analog-stick and
   steering-wheel control-port pods (state version 23), the light-gun control-port
   pod (state version 24), and MAME-compatible PPC602 decoded-cache/VTLB/instruction-
   count state (state version 25), MPEG `VBSCONFIG`/`DRIVERTYPE` registers (state
   version 26), the control-port splitter pod setting (state version 27), LCCD
   raw subcode streaming with Q generation and its enable setting (state version 28),
   PPC602 architectural TLB/LRU/TGPR state with protection-only mode (state version
   29), the control-port 0x4B keyboard pod with queued PS/2 scancodes and LED output
   (state version 30), the host-only generation-invalidated PO translation cache, pinned
   Evil Night/Heat of Eleven/Hell Night/World Soccer attract save/resume checkpoints,
   Evil Night/Hell Night coin-start/Chapter 1 gameplay checkpoints, Heat of Eleven
   '98 team-select/view/bracket/match kickoff gameplay checkpoints, Total Vice
   regional shared-stop checkpoints, an Evil Night gun-coordinate/trigger/reload
   checkpoint, a Hell Night gun-coordinate/trigger/skeleton checkpoint, a Battle Tryst
   service-menu BOOKKEEPING clock checkpoint, a Heat of Eleven '98 service-menu
   SYSTEM CLOCK checkpoint, an Evil Night service-menu SYSTEM CLOCK checkpoint, and a
   Hell Night service-menu SYSTEM CLOCK checkpoint, an Evil Night AimUp-reload
   game-over checkpoint, a Hell Night AimUp-reload through 104 s game-over
   checkpoint, an Evil Night 40-65 s gameplay audio
   capture checkpoint, a Hell Night 40-65 s gameplay audio capture checkpoint, a
   Hell Night 40-58 s no-trigger audio parity checkpoint, a Heat of Eleven '98
   40-65 s gameplay audio capture checkpoint, a Battle Tryst 15-18 s opening-stream
   audio checkpoint, and a Heat of Eleven '98 Japan
   team-select/VS/match kickoff checkpoint. Next home
   work is physical/signed card media and persistence validation and
   broader prototype media validation;
   remaining audio work is Heat of Eleven moving-gameplay audio parity once MAME
   input-frame injection is exact (Evil Night
   40-65 s and Hell Night 40-65 s triggered/40-58 s no-trigger audio are MAME-matched
   and pinned, and Heat 40-65 s and Battle Tryst 15-18 s C# audio are pinned;
   MPEG-1 Layer II audio has the standalone `M2Mpeg1AudioDecoder` codec).

**Update 2026-12-31 (control-port keyboard pod):** `M2CtrlPort` gains an optional 0x4B
keyboard pod after the light gun, modeled on Portfolio `EventBroker`'s 24-bit-input /
16-bit-output keyboard entry and the 3DO PS/2 Scan Code Set 2 driverlet behavior: the
three-byte input frame is `0x4B`, the current PS/2 scancode byte, and zero padding;
`EnqueueKeyboardScancode` feeds a serialized FIFO that advances one byte per control-port
DMA, repeats the last byte while idle, and inserts a zero-valued no-key frame between
identical consecutive bytes so the guest driver sees each transition; the 16-bit output
word decodes PS/2 set-LEDs command `0xED` and its LED mask (`KeyboardOutput`,
`KeyboardLedCommand`, `KeyboardLeds`). `KeyboardEnabled`, the queue, current/pending
scancode state, and output-bit offsets shift downstream pod layouts and serialize in
`M2Machine` state version 30; two committed tests cover the scancode stream, duplicate
separation, LED output decode, full light-gun/keyboard chain offsets, reset, and
machine-state round-trip with queued and pending keyboard bytes (242 M2 tests passing;
3,697 solution tests).

**Update 2026-12-31 (home prototype validation):** media-gated `M2HomePrototypeTests`
pins the signed `ponponland` no-input attract sequence at 10/12/15/20/25/30/35 s
(`0x2E175A95`, `0x04103EB5`, `0x20803ACF`, `0x30628539`, `0xDA009519`, `0x68046615`,
`0xF88595ED`) with a 640x480 combined interlaced frame at 10 s and byte-identical 30 s
to 35 s save/resume frames, audio, and serialized state. The same test verifies that
`multimega.iso`, the extracted `poly-wip4.iso` entry, and `shootr2d.chd` remain on the
unsigned retail-RSA `Please Wait` frame `0x66C6DB61` with no control-port DMA through
5 s, while the Oldsmobile disc 2 companion CHD (812 entries, no root `LaunchMe.m2`)
advances from `Please Wait` (`0x66C6DB61`) through `0x1676B56F` and `Now Loading ...`
(`0x69CA5E55`) at 5 s to the black frame `0x858E7DC5` at 10 s with active control-port
DMA and byte-identical 5 s to 10 s save/resume state. A scripted periodic Start+A
progression (250 ms pulses every 1 s from 10 s) pins the home startup-disk prompt at
12 s (`0x5160BA62`), the 16 s transition (`0xCE222ED3`), the PONPON selection screen at
18 s (`0x1268820A`), the 20 s scene-select screen (`0xDA824575`), and the 22 s
difficulty/options screen (`0x635AB03B`), with byte-identical 20 s to 22 s save/resume
frames, audio, and state (245 M2 tests passing; 3,700 solution tests).

**Update 2026-12-31 (Heat of Eleven MAME alignment refinement):** MAME 0.289 with input
pulse thresholds shifted 20 ms earlier (`23980/24980/26980` ms, 200 ms holds) matches C#
gameplay frames at 60/63/65 s to within 61/77/88 pixels (99.96% of the 512x384 frame
identical; moving-frame callback phase), and total audio matches sample-for-sample at
+8 samples through 59.25 s (residual 1-3 RMS) and again during 60.75-61.25 s. Residual
DSPP-only transient events remain: 59.25-60.5 s (up to 1368 RMS at 60.0-60.25 s; best
shifted match -2195 samples, correlation 0.87 over 60.0-60.5 s) and 61.5-64.75 s
(correlation 0.985-0.995, residual ~100-180 RMS with 0/1-sample residual phase). The
earlier `-37 ms` threshold branch (`23963/24963/26963` ms) shifts video by 1-2 frames and
audio ~1472 samples; C# audio remains pinned directly by `M2HeatOfElevenAudioTests`.
