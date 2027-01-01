# M2 oracle harness

This directory documents the local MAME oracle setup for the 3DO M2 research track.
MAME is the primary behavioral oracle; MiSTer is a secondary behavioral reference only.
No ROMs, BIOS images, CHDs, or captured game content are committed to the repository.

## Pinned references

- MAME: `References/mame` at `5f27a4278175a8709b4dfb9efb4ea04b6616ba40` (BSD-3 files
  only for porting; the whole MAME tree is not linked or shipped).
- Konami M2 MiSTer: `References/Arcade-KonamiM2_MiSTer` at
  `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea` (GPL-3 behavioral reference only).

## Local media observed

- Arcade ROM ZIPs in `G:\MAME\MAME Roms`: `polystar`, `totlvice`, `btltryst`,
  `heatof11`, `evilngt`, `hellngt` (plus regional Total Vice sets using parent ROMs).
- Arcade CHDs in `G:\MAME\MAME CHDs`: `polystar/623jaa02.chd`,
  `totlvice/639eba01.chd` (EBA) and the regional sets, `btltryst/636jac02.chd`,
  `heatof11/703eaa02.chd`, and `evilngt/810eaa02.chd` + `810uba02.chd`.
- Home/prototype software-list CHDs in
  `G:\MAME\MAME Software List CHDs\3do_m2`: `imsarcng`, `olds` disc 2, and
  `shootr2d`. These are not Konami arcade discs and have no working MAME machine.
- `G:\MAME\MAME Bios Devices\3dobios.zip` (and the copy in `MAME Roms`) contains the
  original 3DO BIOS images (`goldstar.bin`, `panafz1.bin`, `panafz10.bin`,
  `sanyotry.bin`). It is not the M2 home BIOS.
- The M2 home BIOS `fz35_jpn.bin` (1,048,576 bytes, CRC `e1c5bfd3`, SHA1
  `0a3e27d672be79eeee1d2dc2da60d82f6eba7934`, SHA256
  `7845d23b2b2d8be60e1117e1c21408c4e1dfd8ca11c292279e3ab9a8185c67bd`) was located in
  `C:\Users\HomePC\Desktop\3DO_M2\3do_m2.zip` and verified against MAME's `3do_m2`
  ROM definition. Copies are placed in `G:\MAME\MAME Roms\3do_m2.zip` and
  `G:\MAME\MAME Bios Devices\3do_m2.zip`. MAME's `3do_m2` machine remains a disabled
  `CONS` stub, so the home prototypes still need a home machine model.
- Additional user collection at `J:\3DO_M2` (2026-12-22): `3do_m2.zip` (same verified
  `fz35_jpn.bin`), home/prototype OperaFS ISOs `multimega.iso` (15 MB, 358 entries),
  `poly-wip4.iso` in `poly-wip4.iso.zip` (20 MB, 354 entries), and `ponponland.iso`
  (629 MB, 1,370 entries); `MESS_0.149_CHD_3do_m2.zip` (old 487 MB IMSA CHD duplicate);
  `Minerva_Myrient/.../3DO M2 Portfolio OS (World) (v3.0).zip` (local reference source
  snapshot: `m2 src pre-release.zip` + `portfolio_os_m2-master.zip`); physical-model
  packs (`3DO_M2_3D_Logo...`, `3DO_M2_Kiosk...`) and standard GMC/Pontiac ISO9660/UDF
  DVD images; arcade raw BIN/CUE/TOC dumps for Battle Tryst AAA/JAA/JAC, Tobe Polystars
  JAA, Heat of Eleven EAA, Hell Night EAA, Total Vice AAB/AAC/EAC/EBA/UAC and JAD.rar,
  `World Soccer Championship JAA`, and `Evil Night to Hell Night Conversion`.
  None of these files are committed.

## MAME oracle build

The oracle must be an external local build; it is not part of 5DO and is not
shipped. Build the pinned MAME with the debugger enabled, or use an equivalent
local MAME build that includes the debugger:

```sh
cd References/mame
make -j$(nproc) DEBUG=1 SUBTARGET=mame
```

On Windows, build in an MSYS2 environment with the same pinned source tree, or
use a local MAME build whose version matches the pinned source. Keep the build
outside `src/` and do not commit it.

## Capture checklist

1. Verify MAME sees the sets without loading copyrighted data into the repo:

   ```sh
   mame -rompath 'G:\MAME\MAME Roms' -hashpath 'G:\MAME\MAME Roms' -verifyroms polystar
   mame -rompath 'G:\MAME\MAME CHDs' -rompath 'G:\MAME\MAME Roms' polystar
   ```

2. Generate a power-on CPU trace for `polystar` with the MAME debugger and the
   pinned source's memory map. The trace format is the project's own choice:
   register snapshot before each instruction, instruction word, and every data
   access (address, width, value). Keep captures local or gitignored.
3. Generate per-frame CPU traces for CPU1 and CPU2 at the boot/title checkpoints
   chosen for the first differential test.
4. Capture reference screenshots and frame checkpoints from the same runs, using
   the `polystar` `set_ntsc` raster (768x262 full raster, 640x240 visible at
   `(126, 20)`).
5. Record the capture commands, MAME build identity, hashes, and frame numbers in
   the research notes. Captures containing game content stay local.

## Local oracle capture

A debugger-capable MAME 0.289 binary is available locally at
`D:\Emulators\MAME\mame.exe`. The reproducible script is
`tools/m2-oracle/capture-polystar.ps1`; it writes captures to the gitignored
`artifacts/m2-oracle/polystar/` directory.

The first M0 capture completed against `polystar` with the local ROM/CHD paths:

- `polystar_ppc1_boot.tr` — 667,081 lines, 10 ms of power-on boot (SHA256
  `59babd3a919fd58298716e73ecbdefc8742c6a58e28899b09a3df263323f96e7`)
- `polystar_ppc2_boot.tr` — 285,025 lines, 10 ms of power-on boot (SHA256
  `33666ad02187b16268f0f618c08fc178b22b46dd56876f0132ac8102c622ab4f`)
- `polystar_1s.png` — 640x240, non-black boot screen (SHA256
  `ab5cc1e9dde1f6595dcf37b58f4e822eabb0bbfe8eeca22e8237d4a3d19861b3`)
- `polystar_3s.png` — 640x240 checkpoint (SHA256
  `671c59a4f79842f259106908af1b5205ee298b0ee21945d6601496f173dd624d`)
- `polystar_5s.png` — 640x240 checkpoint (SHA256
  `cff330353ce2afdfaf57c0e1ac8cd27eda3fc5e1d2903f8e86936bcb084071d6`)

The trace files are MAME's disassembly-format trace (`PC: instruction` per line);
they are local-only and must not be committed because they contain game code.

## M0 scaffolding status

- `src/FiveDo.M2` contains the first M2 core library scaffolding: constants,
  big-endian memory/bus interfaces and router, state interfaces/section IDs,
  raw-frame interfaces, and input snapshot types.
- `tests/FiveDo.Tests/M2` contains synthetic round-trip and validation tests and
  runs without copyrighted data.
- M0 is complete: scaffolding, synthetic state test, local MAME boot traces, and
  reference screenshots are captured. M1 (`PowerPc602` interpreter) is implemented
  and validated against the 10 ms CPU1/CPU2 register traces plus the 8 MB Polystars
  RAM snapshot; see `tests/FiveDo.Tests/M2/M2BootTraceTests.cs` and
  `PowerPc602InstructionTests.cs`.

### M2 device/machine implementation status

- `FiveDo.M2` now contains the deterministic `M2Scheduler`/timers, `M2Bus` zero-fill
  routing and diagnostics, `PowerPc602` interrupt/POW/ESA/DSA/exception-vector
  support, `M2PowerBus`, `M2MemCtl`, `M2Vdu` register/timer/VDL-parser core, `M2Cde`
  DMA and interrupts, `M2Cr589` ATAPI/CR589 command subset (including full READ TOC format 2 records) with a tracked-disc adapter,
  `M2Eeprom93C46`, `M2M48T58`, Konami I/O windows, Triangle Engine rasterizer, board
  config, and `M2Machine` wiring/state save/load (state version 8 adds PowerPC 602
  instruction-cycle timing state - pending/unflushed cycles and previous CR-modified
  tracking - on top of version 7's light-gun Service2/Service3 input state, Triangle
  Engine state, DAC sample index, CR589 MODE SELECT channel gains, VDU frame sequence,
  DSPP core state, and optional YMZ280B state). `M2M48T58` applies MAME's
  `0xff00ff00ff00ff00` even-byte lane mapping over the 16 KB window and initializes a
  deterministic 2000-01-01 00:00:00 clock.
  `M2Vdu` now also ports MAME's display-list parser/scanout, emits BGRA8888
  `M2RawFrame` snapshots with full raster and visible crop, and feeds an optional
  `IM2FrameSink` on frame boundaries. `M2Machine` supplies main RAM to the VDU
  renderer for display-list and frame-buffer reads.
- `M2Dspp`/`DsppCore` now implement MAME's Bulldog DSPP core: 16-bit interpreter,
  host word-port maps, DMA stack/ext controls, 32 FIFO channels with 8-bit/SQXD/16-bit
  transfers, oscillator, output FIFO/audio-frame timer, and IRQ line 25. `M2Machine`
  runs DSPP each master tick, wires DMA byte read/write to main RAM, and schedules the
  MAME-style DAC pull timer (first at 16.9345 Hz, then 44.1 kHz) publishing stereo
  samples through `IM2AudioSink`.
- `M2Cr589` streams CD-DA from raw 2352-byte audio sectors on the 44.1 kHz DAC tick
  (588 little-endian BIN/WAV 16-bit stereo frames per sector, MODE SELECT audio-page
  channel gains, 0.5 route gain per channel) and `M2Ymz280B` ports MAME's
  `ymz280b_device` (register index/data port at `0x3e800000`, ADPCM/PCM8/PCM16 voices,
  looping, status/IRQ, 88.2 kHz internal stereo). `M2Machine` uses exact rational
  44,100 Hz sample times and `M2LofiResampler` to port MAME's `audio_resampler_lofi`
  route (source divide 3, three-frame tap averages, 0x1001-entry cubic interpolation
  tables, 24-bit phase accumulator stepped by `0xAAAAAA`, four-tap zero history), then
  mixes the resampled stereo output at 0.5 per channel alongside DSPP and CD-DA,
  clamping the sum to 16-bit stereo. `M2LofiResampler` phase/history serialize in
  machine state version 20. `M2Ymz280Stream` wraps the YMZ280B with MAME's source
  stream update model: speculative chunks are rendered through the next 20 ms sound
  update boundary, committed/rolled back at data-port writes and status reads with
  deferred IRQ/status side effects, and the 88.2-to-44.1 kHz lofi route restarts at
  each 20 ms speaker block; its anchor runtime, source ring, speculation cursors,
  block, and resampler state serialize in machine state version 22.
  `M2DspDacStream` mirrors MAME's two 1,536,000 Hz (`48000 * 32`) 16-bit
  R2R two's-complement DSPP DAC streams and their lofi route (source divide 35, phase
  step `0xFEC18E`, first-pull absolute destination/source phase and 4-tap lookback,
  held DAC timeline updated before each BDA FIFO latch); its timeline/source cursor/
  resampler state serialize in machine state version 21. `M2WavAudioSink` writes
  buffered 44.1 kHz 16-bit stereo WAV files.
- `M2TriangleEngine` now ports MAME's `m2_te_device`: register file/write modes,
  TEICntl/TEDCntl, command-list fetch (write-register and short-vertex instructions,
  strip/fan queue), setup/edge/span rasterization, texture mapper (TRAM/PIP, indexed/
  literal/PIP texels, point/bilinear/perspective, MMDMA/PIPLOAD/compressed TEXLOAD,
  and hardware-bitstream regular TEXLOAD), destination blender/source
  reads/ALU/dither/Z-buffer/clip/discard/16-32 bpp writes, interrupts, and the
  `TEST_TIMING` command-done timer. Uncompressed regular TEXLOAD copies
  `TXTLDWIDTH` destination/source row bits and `TXTCOUNT` rows from main RAM into
  TRAM bit addresses using M2TX big-endian bit order, with arbitrary `SRCBITOFF`
  row offsets; literal formats use `3*cDepth + aDepth + SSB` depth and hardware-order
  TRAM extraction bypasses the PIP-index path. Compressed TEXLOAD implements the
  documented hardware decompressor (sequential MSB-first source bits, string/run/
  transparent control bytes, per-type source formats/constants, indexed/literal
  expansion, 4-to-7-bit alpha replication, SSB/alpha/color defaults, and multi-word
  big-endian TRAM bit packing) instead of MAME's unfinished path. MAME's remaining
  unsupported paths (long/point vertices) throw `NotSupportedException`; the RL
  flat-top endpoint swap follows MAME's commented intended branch.
- `M2BoardConfig` provides factories for Polystars, Total Vice, Battle Tryst, Heat of
  Eleven '98, Evil Night, and Hell Night matching MAME's RAM/raster/DIP/optional-device/
  input profiles; synthetic tests construct each machine and verify its wiring.
  `CreateHomeFz35s()` adds the separate home FZ-35S/FZ-21S configuration (8 MB RAM,
  two-field `M2RasterPreset.HomeNtsc` 59.94 Hz timing with a 640x240 field preview and
  combined 640x480 480i frames, `M2Cde.HomeSystemConfig` active-low straps, and the
  control port with a virtual M2 control pad).
- `tests/FiveDo.Tests/M2` now has 199 passing tests covering scheduler ordering/state,
  bus zero-fill/observers, CPU interrupts/decrementer/POW/ESA-DSA/exception bases and
  MAME PowerPC 602 cycle timing (multi-cycle stalls, branch folding and pending-cycle
  state), EEPROM protection reads (big-endian 93C46 image), Konami I/O/light guns,
  CDE DMA in both directions with next-descriptor chaining/readback, CDE GPIO
  register/input/edge-interrupt/state tests, BDA MREF GPIO/audio-mute tests, and validation
  paths, VDU timers/VDL parsers, 16/32 bpp display-list
  rendering, horizontal pixel doubling, Ntsc2/ArcRes raster shapes, frame-sink
  timing/state, home two-field 480i field alternation/VLOC/combined raster, `VDOUBLE`
  handling on home versus arcade rasters, field-pair frame-sink delivery, control-port
  registers/`CPST`-timed DMA/pad wire-format decoding/interrupt gating/output
  capture/per-pad audio-channel state/multi-pad daisy-chain/pending-transfer state
  round-trip, M48T58 BCD
  rollover plus bus lane-mask/deterministic-clock mapping, SplitterJr RTC/NVRAM serial
  protocol/clock tests, MicroSlot status/DIPIR/storage-card read-write/state tests,
  PCMCIA detect/window/VISA-download/state tests,
  tracked-disc adapter behavior, CD-DA
  little-endian/cross-sector streaming, MODE SELECT volume gains, rational DAC cadence
  and mixer routing, WAV capture writer, machine state round-trip, M1 MAME trace replay,
  DSPP interpreter/register/branch/DMA/oscillator/SQXD/state tests, DAC/audio sink
  delivery, YMZ280B register/ROM/PCM/state, lofi cubic-resampling golden/startup/chunk
  tests, active-resampler machine state round-trip, DSPP DAC/lofi golden first-pull
  output, mid-stream and active machine state round-trips, and machine bus/mixer/state tests
  including the PPC 64-bit lane mask, Triangle Engine register/write-mode/interrupt/list-command/
  state tests, MAME-hash rendering tests for solid/16-32 bpp/strip-fan/textured/
  perspective/bilinear/multiply/blend/Z/clip/dither/compressed-TEXLOAD scenarios
  (the compressed scenario predates the hardware-documentation decoder correction),
  a compressed-TEXLOAD string/run/transparent group test,
  regular-TEXLOAD row-crop/unaligned-bit-copy/MMDMA-parity/literal-16-32-bit sampling
  tests, and
  local-media-gated Polystars boot/500 ms render tests, FZ-35S BIOS boot-screen and
  signed prototype CD-boot banner/next-scene tests, and home-prototype ISO mount tests
  (skip cleanly without local media). The M1 trace
  replay stops at the first `MSR[POW]` sleep
  state because local MAME 0.289 executes the POW idle loop while the pinned reference
  tree sleeps until an interrupt; the C# core follows the pinned tree.
- Local Polystars boot (`623b01.8q` + `93c46.7k` + `623jaa02.chd`) reaches the OS POW
  idle loop by ~9 s of emulated time with EEPROM protection passing, CDE DMA/CR589
  packet activity recorded, and both CPUs in the idle/task loop. Against the local
  MAME 0.289 RAM snapshots at 3 s/5 s, the Triangle Engine is now active and the
  remaining large differences are the task-timing-dependent framebuffer region around
  `0x401CF000`-`0x401F1FFF` rather than missing TE output; the small dynamic/heap
  differences reflect the current interpreter timing and game-task scheduling. No
  ROMs, BIOS images, CHDs, captures, or game assets are committed.

### M3 VDU oracle details

- Local MAME captures used for M3 validation (all gitignored under
  `artifacts/m2-oracle/`): `boot500/shot_500.png`, `boot1s/boot_1000ms.png`, and
  `vducheck/vdu_*.bin` (debugger `save` of the VDU window at `0x30000` at 0.5, 1, 1.5,
  2, 3, 5 and 8 s; only `VLOC`/`VINT` are processor-readable in MAME, matching the C#
  register decode).
- Rendering the C# Polystars machine at 500 ms and 1000 ms with `M2Vdu.RenderFrame`
  and cropping the BGRA8888 full raster to `(126, 20, 640, 240)` reproduces MAME's
  screenshots with **0 differing pixels** (RGB888, 56 colors at 500 ms). The boot VDL
  uses 16 bpp RGB555 with pitch 2560 bytes at 500 ms/1 s; later game lists switch to
  sources in the TE-rendered framebuffer region, which is expected to differ until M5.
- `VLOC` checkpoint values match MAME exactly at all sampled times: `0x0628`,
  `0x0388`, `0x0678`, `0x0138`, `0x0720`, `0x07C8` at 0.5/1/2/3/5/8 s. `VINT` matches
  at 0.5 s (`0x00000000`), 1/2 s (`0x00000010`), and steady state 5/8 s
  (`0x00100010`); at 3 s MAME already has game-written `VLINE0 = 1`
  (`0x00100010`) while the C# task timing still reads `0x00000010`. This is a CPU
  task-timing delta, not a VDU line-timer delta.
- The C# renderer follows MAME's `screen_update` arithmetic, including `m_htotal`/
  `m_vtotal` derived from the visible area and MAME's row-pitch/doubling behavior;
  writes MAME would spill past a row are clipped per row, which leaves all rows that
  the next scanline overwrites identical and keeps unused rows black.
- VDU register-file evidence: Portfolio's `bdavideo`/`firq` paths preserve `VRST` and
  read `VINT`/`VLOC`, while `m2vdl.h` documents `VDC0/1`, `AVDI`, `VDLI`, `VCFG`,
  `DMT0/1`, and `LFSR` fields. `M2Vdu` now exposes direct 8/16/32-bit readback/writes
  for VDC0/VDC1, FV0A/FV1A, AVDI, VDLI, VCFG, DMT0/DMT1, LFSR, and VRST, including
  values loaded by VDL commands; a committed test covers register round-trips and
  lane writes. Remaining M3 gaps: title/attract comparisons need the game-task
  display-list setup timing (TE rasterization is now implemented). MAME's interlace
  TODO remains for the arcade presets; the separate home two-field timing now
  implements `VLOC` VIDEOFIELD, alternating `FV0A`/`FV1A` field display lists, and
  combined 768x524/640x480 480i frames, with PAL/raw raster timing and exact vertical
  filtering still open.

### M4 DSPP oracle details

- Local MAME artifacts (all gitignored under `artifacts/m2-oracle/`):
  `dsppcheck/debug.log` (`m2 dump_dspp` at 0.5/2/5/8/10 s), `dsppcheck4/code8000.bin`
  (DSPP program space at 8 s), `dsppdata/data.bin` (DSPP data space at 8 s), and
  `dspptest2/dt.tr` (8 s + 1 ms DSPP trace with `focus :bda:dspp` and
  `tracelog` PC/ACC actions). The command-register dump shows DSPP disabled before
  5 s and `DSPX_CONTROL=1`, `DSPX_INT_ENABLE=0x101`, `CHANNEL_ENABLE=0` from 8 s on.
- The C# Polystars machine at 8 s has code RAM **identical word-for-word** to MAME's
  1,024-word DSPP code dump, and matches `DSPX_CONTROL=1`, `DSPX_INT_ENABLE=0x101`,
  `CHANNEL_ENABLE=0`, output FIFO full (8 entries), and the 006/009 audio-wait loop
  (`PC=0009`/`ACC=...0010` masked to 20 bits). The first complete audio frame executes
  the same 60-instruction PC sequence as MAME; masked ACC values match at every
  instruction except two data-dependent adds after `PC=021`/`PC=057`, caused by the
  game's `data[2]` frame counter differing (`0x2359` vs MAME `0x2965`) from host CPU
  task-timing skew before 8 s.
- `M2Machine`'s DAC timer reproduces MAME's first pull at 16.9345 Hz then exact
  rational 44,100 Hz sample times; by 9 s the C# `IM2AudioSink` receives 394,222
  stereo sample pairs. The boot DSPP program writes zero samples while its channels
  remain disabled, matching the silent pre-title state (`data[0]/data[1]` remain zero
  in the MAME data dump). DSPP DAC/lofi, CD-DA, and YMZ280B mixing run in the 44.1 kHz
  DAC tick with MAME's route gains, covered by synthetic CR589/DSPP-DAC/YMZ/mixer/state
  tests.
- Local Polystars CD-DA validation: `polystar_16s.wav` (MAME 0.289, 44.1 kHz) contains
  the 11.3 s title track started by the second `PLAY AUDIO` (LBA `0x338B8`, 1,995
  blocks) after MODE SELECT volume `0xA8`; the earlier LBA `0x2F2E` track plays muted
  for ~3 s. C# `M2WavAudioSink` capture aligned at that track start matches MAME for
  all 205,079 overlapping frames (bit-identical samples). MAME's WAV additionally has
  2,604 leading stream-silence frames and a 638-frame stale previous-track tail at the
  volume unmute from its streaming buffer; C# starts at the first DAC tick. C#
  `READ SUB-CHANNEL` LBA progression matches MAME (`12080, 12082, ...`; after the
  track switch `211130, 211132, ...`). Remaining M4: audio validation for the
  remaining Konami titles (Battle Tryst's 15-18 s opening-stream audio is now
  pinned); MPEG Layer II audio decoding is available as the standalone
  `M2Mpeg1AudioDecoder` codec and validated against ffmpeg within 1 LSB.

### PowerPC 602 cycle timing and input-injection oracle

- `PowerPc602.Timing.cs` implements MAME 0.289's `ppcfe.cpp` PowerPC 602 cycle model:
  default 1 cycle; `MULLI`, MULHW/MULHWU/MULLW/O and double FMUL/FSEL/FMA forms 2;
  `SC`/`RFI` 3; `FDIVS` 17; `FDIV` 31; DIVW/U 33; variable LMW/STMW and LSWI/STSWI;
  unconditional and CR-logical branches folding to 0; memory/string/SPR/MFTB/branch
  flush points; MAME's forced-1 cycle for zero-cycle branches at block start; and
  MAME 0.289's `POWERPC_COUNT_READ_TBL`/`POWERPC_COUNT_READ_DEC` cost of 100 cycles
  for `MFTB TBL` and `MFSPR TBL`/`DEC` reads (while `MFTB TBU` and fast SPR reads
  remain 1 cycle; the newer reference tree no longer carries those constants, so the
  local 0.289 oracle/audio timing is authoritative). Two timing tests cover the
  stalled reads. `Step()` preserves single-instruction stepping for trace replay,
  while `StepCycle()` drives the machine tick loop with stalls. The timing fields are
  serialized in machine state version 8.
- This removes the earlier Total Vice YMZ key-on skew: the voice-0/voice-1 key-on
  interval is now 33,325 C# cycles vs 33,141 MAME cycles (was 26,416), the per-register
  MAME 452/469-cycle bus-write intervals match exactly, and C#/MAME both show a
  22-sample stereo left/right lag (C# was 17-18 samples before).
- With the cycle model and TBL/DEC read timing, the C# Polystars 15 s title/attract
  frame is pixel-identical to MAME's `boot_15000ms.png` at C# 15010-15020 ms; 1 s/5 s/
  10 s frames remain exact. MAME's Lua periodic snapshots are taken on the next video
  frame callback (~10-16 ms after the nominal request; the earlier Battle Tryst
  snapshot was documented at 15010 ms), so the pinned C# hashes at nominal 15/28/30 s
  and 40.1-42 s and Total Vice at 40 s were re-baselined; the pre-fix C# TBL read cost
  made C# run ~10-15 ms fast and coincidentally match the nominal filenames.
- A local-only MAME Lua input plugin/probe lives under gitignored
  `artifacts/m2-oracle/plugins/` (not part of the repository). It finds `:P1`/`:P4`/`:P5`
  ioport fields in `emu.register_prestart`, drives `field:set_value(1)` /
  `field:clear_value()` from `emu.register_periodic` using `emu.time()`, and can take
  `screen:snapshot()` and DSPP memory/state dumps at scheduled times. MAME's Lua
  `register_periodic` callbacks run once per `video_manager::frame_update()`; callbacks
  fire during `machine.start()` before the scheduler is ready (`n < 4`), so the probe
  gates on the callback count and avoids `emu.time()`/address-space access there.
- With matching injected input times (coin 16 s, start 17 s, second start 28 s; 300 ms
  holds), C# and MAME Total Vice frames are pixel-identical at the MAME periodic
  snapshot times (C# 40015 ms matches MAME's nominal `tv_40000.png`, captured on the
  next 59.36 Hz frame callback, ~15 ms later; the same applies to the nominal 15/24/
  26/28/30/32/35/36/38/40 s snapshots), covering level select, the `STORE ROBBERY`
  wait screen and gameplay. The earlier C# checkpoints 15/24/30/35 s were unchanged by
  the TBL/DEC timing fix; the 40 s pinned hash and the Polystars input-script hashes
  were updated for the corrected timing.
- Battle Tryst input-script evidence (`M2GameplayCheckpointTests`): coin at 17 s and
  start at 18 s skip the FMV into character select; start/A/start/A confirmations at
  20-23 s reach the Zankoku vs Nadjeed Stage 1 fight. Pinned VDU frame hashes cover
  character select/VS (20 s `0x3A3815AF`, 22/24 s `0x7AE1E4BA`), round start (26 s
  `0x3AC2635E`, 28 s `0x5B52042A`), and knockdown gameplay (30 s `0xA9D9EAAA`, updated
  from MAME's `0x68779A3B` after real PPC602 PO TLB handler execution).
  Saving at 28 s and resuming to 30 s reproduces the frame hash, post-save audio
  hash/sample count, and byte-identical full state. After the compressed-TEXLOAD
  hardware decoder pass, character-select/VS backgrounds, portraits, and gameplay
  scenes all render cleanly.
- Battle Tryst service-menu evidence (`M2BattleTrystServiceMenuTests`): a 200 ms
  `Service` pulse at 22 s opens the service `MAIN MENU` (default cursor `GAME MODE`);
  a 200 ms P1 Up pulse at 24 s selects `BOOKKEEPING`, and a 200 ms P1 Button 1 pulse at
  26 s opens it. The `BOOKKEEPING` page shows the live M48T58 `CLOCK ADJUSTMENT`
  (`Jan 1 2000 00:00:26..29 GMT` over 26.5-30 s), confirming guest timekeeper clock
  wiring. The test pins frame hashes at 23.5/24.5/25.5/26.5/28/30 s and saves at 28 s
  then resumes to 30 s with byte-identical frames, audio, and state. MAME 0.289 cannot
  oracle this path because its stubbed `m2_mpeg_device` leaves Battle Tryst black after
  the FMV starts at ~15 s (guest I/O register reads with injected `Service 1` and
  `Service Mode` match C#'s `0x1DEF`/`0xFFFB`, but the game does not progress to the
  menu).
- Heat of Eleven '98 service-menu evidence (`M2HeatOfElevenServiceMenuTests`): a
  200 ms `Service` pulse at 22 s opens `MAIN MENU` with the cursor on `I/O CHECK`;
  100 ms P1 Up pulses at 23.5 and 23.8 s wrap the cursor to `BOOKKEEPING`, and a 200 ms
  P1 Start pulse at 24.5 s opens `ADJUST SYSTEM CLOCK` (this menu uses Start as
  `DO CHECK`, unlike Battle Tryst's P1 Button 1). The page shows the deterministic M48T58
  `SYSTEM CLOCK` `2000/01/01(SAT) 00:00:24..29` over 25-30 s. The test pins hashes at
  23.5/24.2/25/26.5/28/30 s and saves at 28 s then resumes to 30 s with byte-identical
  frames, audio, and state. A local MAME 0.289 service-input run (P1 `Service 1` +
  P6 `Service Mode`, P1 Up, P1 Start) is pixel-identical at 23.5/24.2 s; the 25-30 s
  clock page differs only on the system-clock text line (1,504-1,553 pixels within
  y294-306) because MAME displays the host wall clock while the deterministic C# core
  shows 2000-01-01.
- Heat of Eleven '98 audio evidence (`M2HeatOfElevenAudioTests`): the 40-65 s gameplay
  capture (1,102,505 frames, FNV-1a hash `0x2D8A8FE53CE3B866`, L/R sum-of-squares
  1,476,153,030,971/1,102,708,383,920) is pinned. Heat has CD-DA + DSPP (no YMZ280B);
  component comparison against MAME native 44.1 kHz WAVs matches CD-DA exactly at
  44-49 s (lag 0), but 40-43 and 57-65 s depend on MAME Lua input-pulse frame phase.
  The unshifted run restarts CD-DA ~1860 samples late and mismatches DSPP; shifting all
  MAME input pulses 20 ms earlier (`23980/24980/26980` ms thresholds, 200 ms holds)
  aligns gameplay frames at 60/63/65 s to within 61/77/88 differing pixels (99.96% of
  the 512x384 frame identical, moving-frame callback phase) and matches total audio
  sample-for-sample at +8 samples through 59.25 s (residual 1-3 RMS) and again during
  60.75-61.25 s. Residual DSPP-only transient events remain at 59.25-60.5 s (up to
  1368 RMS at 60.0-60.25 s; best shifted match -2195 samples, correlation 0.87 over
  60.0-60.5 s) and 61.5-64.75 s (correlation 0.985-0.995, residual ~100-180 RMS with
  0/1-sample residual phase). An earlier 23980 ms capture diverged from the fresh one
  after 58.67 s, while the fresh capture reproduces C# through 59.25 s; a -37 ms shift
  (`23963/24963/26963` ms) selects a different branch, shifting video by 1-2 frames and
  audio ~1472 samples. C# Heat audio remains pinned directly by
  `M2HeatOfElevenAudioTests`.
- Evil Night service-menu evidence (`M2EvilNightServiceMenuTests`): a 200 ms `Service`
  pulse at 22 s opens `MAIN MENU` with cursor `I/O CHECK`; unlike Heat/Battle Tryst,
  this menu uses seven P1 Start pulses at 23.0-24.2 s to cycle the cursor to
  `BOOKKEEPING` and a P1 gun-trigger pulse at 24.8 s to activate it. `ADJUST SYSTEM
  CLOCK` shows `DATE 2000/1/1 SAT`, `TIME 0:01:00` and the running GMT clock
  `0:00:25..30` over 25-31 s. The test pins hashes at 23.5/24.5/25.5/27/29/31 s and saves
  at 29 s then resumes to 31 s with byte-identical frames, audio, and state. A local MAME
  0.289 service-input run is pixel-identical at 23.5/24.5 s; the 25.5-31 s clock page
  differs only in the date/time value lines (1,440-1,488 pixels within y49-119) because
  MAME displays the host wall clock while the deterministic C# core shows 2000-01-01
  00:00:25..30.
- Hell Night service-menu evidence (`M2HellNightServiceMenuTests`): the 11-item menu
  (no DIP-switch row) opens on `I/O CHECK` with a 200 ms `Service` pulse at 22 s; six
  100 ms P1 Start pulses at 23.0-24.0 s select `BOOKKEEPING`, and a 100 ms P1
  gun-trigger pulse at 24.8 s opens `ADJUST SYSTEM CLOCK` (`DATE 2000/1/1 SAT`,
  `TIME 0:01:00`, running GMT `0:00:25..30` over 25-31 s). The test pins hashes at
  23.5/24.5/25.5/27/29/31 s and saves at 29 s then resumes to 31 s with byte-identical
  frames, audio, and state. A local MAME 0.289 service-input run is pixel-identical at
  23.5/24.5 s; the 25.5-31 s clock page differs only in the date/time value lines
  (1,323-1,357 pixels within y73-179) because MAME displays the host wall clock while
  the deterministic C# core shows 2000-01-01 00:00:25..30.

### Total Vice local validation

- `M2BoardConfig.CreateTotalVice()` with local `totlvice.zip` (boot `623b01.8q`,
  EEPROM `93c46.7k`, YMZ ROM `639jaa02.bin`) and `totlvice/639eba01.chd` boots through
  CD loading into the Konami logo and attract sequence. A C# frame at 15 s matches a
  MAME 0.289 snapshot pixel-for-pixel (640x240 RGB, 0 differing pixels).
- C# and MAME 41 s captures (44.1 kHz stereo; MAME `-wavwrite`) have matching CD-DA
  title audio: after aligning MAME's stream by +2,609 samples (MAME's leading stream
  buffer/startup transient is excluded), frames from ~19.5 s to ~30.5 s match within
  1 LSB across both channels (mean absolute difference ~0.0006, >99.9% exact samples;
  the 19.0 s track-transition edge has a small buffer transient). Disabling the
  YMZ280B device in the C# build does not change this window, confirming the audio is
  CD-DA. An earlier capture made before the final cycle-timing edits aligned at +3,352
  samples; the 743-sample (~16.8 ms) difference is consistent with a one-frame game
  task/track-switch timing change at ~18.5 s. The 16-18.5 s opening jingle aligns at
  +3,352 samples (correlation 0.996), and 35.5-40.5 s DSPP gameplay music aligns with
  CDDA at +2,609 samples (correlation 0.981, RMS within ~1%).
- Real-set YMZ280B validation: MAME's `ymz280b.cpp` logs only DSP-register writes, so
  the three reset writes do not mean the chip is idle. Total Vice configures voices by
  16-bit stores at `0x3e800000`/`0x3e800002`; MAME's 64-bit PPC lane mask
  `0xff00ff0000000000` makes the high byte of those stores the active bytes at byte
  offsets 0 and 2 (register select and data), ignoring the low bytes at offsets 1/3.
  The C# YMZ280B initially used parity of every byte offset, so both high bytes
  selected registers and wrote zero data. Modeling the MAME lanes fixed the device:
  the 34.3-35.3 s gameplay sound effect is emitted with matching RMS/peaks (for
  example 34.4-35.3 s: C#/MAME RMS ~287/287, ~288/287, ~302/301, ~276/276, ~195/195,
  ~128/128, ~63/63, ~36/36; peaks within ~1%). `M2Ymz280Stream` now matches MAME's
  stream-update model: source chunks end at each data-port write, status read, and
  50 Hz sound-manager update; speculative lookahead renders through the next 20 ms
  boundary with deferred IRQ/status side effects and rolls back on writes/reads; the
  lofi route restarts its absolute phase/lookback at each 20 ms speaker block. An
  independent MAME-formula source/lofi reference matches the stream output exactly,
  and the committed test checks source chunks plus 20 ms block boundaries
  frame-for-frame. Against the local MAME 0.289 Total Vice capture, new C# audio has
  the same 22-sample stereo left/right lag as MAME and aligned per-channel waveform
  correlation ~0.995 with residual RMS ~25; the remaining residual is a fractional-
  source-sample phase offset from a ~35 us absolute CPU-timing difference, replacing
  the earlier ~0.925 correlation / ~209 RMS residual measurement. Spectral band
  energy matches within ~1% below 8 kHz and ~4-15% at 8-16/16-22 kHz, replacing the
  old two-frame average's severe high-band mismatch. DSPP gameplay audio after
  ~35.5 s remains mono in both, while the 34.3-35.3 s YMZ effect is decorrelated
  stereo, making the source attribution unambiguous. Attract scene timing without
  injected input still drifts after ~24 s.
- DSPP DAC/lofi validation: MAME routes the two DSPP FIFO samples through
  `DAC_16BIT_R2R_TWOS_COMPLEMENT` streams at `48000 * 32 = 1,536,000` Hz into the
  44.1 kHz speaker via `audio_resampler_lofi` (source divide 35, phase step `0xFEC18E`,
  4-tap lookback, held value advanced before each FIFO latch). `M2DspDacStream` matches
  an independent MAME-formula step-response reference (left channel `0, -113, 729,
  2563, 1650, -146` for a 0x1234/0x5678 first pull). Against the local Total Vice MAME
  0.289 capture, the 35.5-40.9 s DSPP gameplay music now matches spectral energy within
  ~1% in all 0-22 kHz bands (37-38 s) and RMS within ~0.1% (37-38 s: C# 156.56 vs MAME
  156.69; direct C# 157.27), replacing the prior 0.88/0.63/0.20 high-band ratios at
  4-8/8-16/16-22 kHz; fractional-aligned waveform correlation is ~0.997 (the remaining
  residual is DSPP sample/task timing and CPU skew). State version 21 serializes the
  DAC event timeline, source cursor, resampler phase, and four stereo history taps;
  state version 22 adds the YMZ280B stream wrapper anchor runtime, source ring,
  speculation/commit cursors, lofi block state, and resampler state.

### M7 remaining Konami set validation

- The M48T58 is byte-wide on the upper byte lanes of the PPC 64-bit bus. MAME installs
  the 16 KB window at `0x36c00000` with lane mask `0xff00ff00ff00ff00`, so only even
  physical byte offsets are active and collapse to device byte `offset >> 1`; odd lanes
  read zero and ignore writes. The C# device previously treated the window as linear
  bytes, so 16-bit reads of Evil Night's NVRAM header returned the wrong byte sequence
  and the boot stopped at `HARDWARE ERROR`. Modeling the MAME lanes fixed the shared
  timekeeper path. The device now also clears the control byte and initializes a
  deterministic 2000-01-01 00:00:00 (Saturday) clock copied into the clock registers
  (matching MAME's startup RTC initialization without wall-clock dependence; an
  optional `initialTime` constructor argument overrides it).
- With local ROMs/CHDs and MAME 0.289 snapshots:
  - Battle Tryst (ver JAC, `636a01.8q`, `636jac02.chd`): pixel-identical at
    1/5/10/20/25/30 s (color bars, `MASK ROM CHECK 8Q OK`, the Japan-only `WARNING`
    screen, transition screen content and black). At 15 s MAME's snapshot at 15010 ms
    still shows the transition color-bar screen while C# at 15000 ms has already moved
    to black; C# at 14.0/14.75 s shows the same screen content.
  - Heat of Eleven '98 (ver EAA, `636a01.8q`, `703eaa02.chd`, `dallas.5e`):
    pixel-identical at 1/5/10/15/20/25 s, including device check, KONAMI logo, warning
    screens and the country-flag attract scene (3,709 colors at 25 s). At 30 s a small
    crowd-animation phase difference remains (7,164 pixels, mean error 1.87 of 255).
  - Evil Night (ver UBA, `636a01.8q`, `810uba02.chd`, `810a03.16h`): pixel-identical
    at 5/10/15/20/25/30 s, including `RTC CHECK OK`, `MASK ROM CHECK 99 OK`, KONAMI
    logo, credits screen and logo animation. At 1 s the only difference is MAME's
    transient OSD light-gun crosshair overlay (a blended green reticle centered at
    screen center; the framebuffer RAM and game output are identical).
  - Hell Night (ver EAA, parent boot/YMZ from `evilngt.zip`, `hellngt.zip` EEPROM and
    `m48t58y.9n`, `810eaa02.chd`): boots on the 512x384 ArcRes raster with
    pixel-identical frames at 5/10/15/20 s; at 1 s only the MAME light-gun crosshair
    overlay differs.
- MAME's light-gun crosshair overlay is enabled briefly by default and appears in
  screenshots of early boot checkpoints for Evil Night/Hell Night, but not in the
  emulated framebuffer; compare framebuffer dumps or later checkpoints for exact game
  parity. Evil Night, Heat of Eleven '98, Hell Night and World Soccer attract
  checkpoints/save-resume parity are now pinned in `M2AttractCheckpointTests`; Battle
  Tryst's input-script character-select/gameplay checkpoint is pinned (see above).
  Evil Night and Hell Night now also have light-gun coin-start gameplay checkpoints
  in `M2LightGunGameplayTests`: coin at 24 s (200 ms hold) and start at 25 s (200 ms
  hold) move from the warning/title screens through `COURSE SELECT` countdown (9 to 1
  at 26-34 s), Chapter 1 `UNFORGETTABLE NIGHT` / `HOLD YOUR GUN` (36 s), and the 3D
  intro/hallway (40-45 s). Local MAME 0.289 `m2input` plugin runs with the same schedule
  are pixel-identical to C# at 24-40 s (Evil Night) and 24-42 s (Hell Night); the
  moving 3D frames at 42/45 s (Evil) and 45 s (Hell) differ only because MAME's periodic
  snapshot lands on the next video-frame callback ~10-15 ms later. The committed tests
  pin exact-ms checkpoints and save at 40 s then resume to 45 s with byte-identical
  frames, audio, and state. Evil Night gun input is exercised by
  `M2EvilNightGunTests`: with `GunX=320`/`GunY=120` and 100 ms trigger pulses every
  500 ms from 44 s, the core moves through the 46/48 s door cinematic, 50-52 s
  transition, and 55-65 s gameplay `RELOAD YOUR GUN` state; exact-ms 46-65 s hashes are
  pinned and save at 55 s resumed to 65 s is byte-identical for frames, audio, and
  state (a moving-gameplay Evil Night hash comparison against MAME remains open).
  Evil Night 40-65 s gameplay audio is pinned by `M2EvilNightAudioTests`: against a
  native 44.1 kHz MAME WAV over the same gun script (aligned at +752 samples), L/R RMS
  is 655.8/632.7 vs 655.7/632.6 with 0.9927/0.9914 waveform correlation (per-2 s
  windows 0.997-1.000 at best lags 750-752; residual RMS 79/83). Disabling YMZ280B drops
  the 46-48 s correlation from 0.999 to 0.930 and 58-60 s from 0.999 to 0.961, isolating
  YMZ contribution of 114 RMS overall / 258 RMS at 48 s. The test pins 1,102,505
  captured frames, FNV-1a sample hash `0x11728035ABE4CCB7`, and L/R sum-of-squares.
  Evil Night AimUp reload is exercised by `M2EvilNightReloadTests`: keeping the trigger
  script and adding 100 ms P1 `AimUp` pulses every 1 s from 65.3 s enters the skeleton
  continue countdown at 66 s (`CONTINUE 19`), counts down through 67-78 s, and reaches
  `GAME OVER` at 80 s; exact-ms 65-80 s hashes are pinned and save at 70 s resumed to
  80 s is byte-identical for frames, audio, and state. A local MAME 0.289 reload probe
  (equivalent `AimUp` via `GUNY1=0` during pulses, centered `120` otherwise) is
  pixel-identical at 65/67/68/70/74/78/80 s; 66 s differs only in countdown callback
  phase and 72/76 s in skeleton animation phase. Hell Night 40-65 s audio is pinned by `M2HellNightAudioTests`: against a native
  44.1 kHz MAME WAV over the same gun script (aligned at +8 samples), overall L/R RMS
  is 653.7/631.4 vs 653.6/632.3; outside the 56.4-57.6 s skeleton transition waveform
  correlation is 0.9916/0.9910 (most 2 s windows 0.999 at best lags 8-9, residual ~83).
  Follow-up isolated the 56.4-57.6 s non-CD/DSPP delta to the programmatic MAME trigger
  pulse applying on its next input frame during the 56.5 s skeleton transition; the
  same 40-58 s script without triggers matches sample-for-sample through 55.0-57.5 s
  (residual 0; overall L/R correlation 0.9955/0.9956, residual 60.7, 54 s residual
  12.3) across nothrottle, throttled, and `-nodrc` MAME runs, leaving no DSPP emulation
  delta. Disabling YMZ280B isolates 102.6 RMS overall (50-52 s correlation 0.992->0.917
  with 234 RMS; 54-56 s 0.9995->0.763 with 176 RMS). `M2HellNightAudioTests` pins
  1,102,505 frames, FNV-1a hash `0x212996A64491CFE3`, and L/R sum-of-squares;
  `M2HellNightNoTriggerAudioTests` pins 793,804 frames, FNV-1a hash
  `0xD4BCFFDB584152F3`, and L/R sum-of-squares.
  Hell Night gun input is exercised by `M2HellNightGunTests`: centered 512x384
  coordinates (`GunX=256`, `GunY=192`) and 100 ms trigger pulses every 500 ms from 44 s
  move through the 44-55 s cutscene and 58-65 s skeleton gameplay/`RELOAD YOUR GUN`
  state; exact-ms 44-65 s hashes are pinned and save at 55 s resumed to 65 s is
  byte-identical for frames, audio, and state. A local ignored MAME multi-trigger plugin
  run (MAME's default light-gun coordinates are 256,192) is pixel-identical at
  44/46/48/50/52/55/60/63 s; 58 s differs only by 202 pixels in the lower-left
  shell-ejection animation (the programmatic trigger applies on MAME's next input frame)
  and 65 s matches MAME's 64.99 s frame while MAME's 65.009 s callback lands on the next
  skeleton animation frame. Hell Night AimUp reload is exercised by
  `M2HellNightReloadTests`: keeping the trigger script and adding 100 ms P1 `AimUp`
  pulses every 1 s from 65.3 s drives skeleton combat through 66-78 s, the red-damage
  frame, the 80 s `CONTINUE 19` countdown, and `GAME OVER` at 100 s (held through
  104 s); exact-ms hashes at 65/66/67/68/70/72/74/76/78/80 s and every even second
  82-104 s are pinned and save at 90 s resumed to 104 s is byte-identical for frames,
  audio, and state. A local MAME 0.289 reload probe (equivalent `AimUp` via `GUNY1=0`
  during pulses, centered `192` otherwise) is pixel-identical at every even-second
  checkpoint 80-104 s including `GAME OVER` (also 66/68/70/74/76 s); 65/72/78 s differ
  only in animation/callback phase. Heat of Eleven '98 now also has
  a media-gated
  `M2HeatOfElevenGameplayTests` checkpoint: coin at 24 s, start at 25 s, and P1 Button A
  at 27 s (200 ms holds) select Brazil on team select, pass SELECT A VIEW (countdown 8
  to 0), GROUP A ROUND 1, Brazil vs Scotland VS, and enter match kickoff gameplay
  (01:58/01:56 clocks at 63/65 s). A same-schedule MAME `m2input` plugin run is
  pixel-identical at 24/25/30/38/40/42/45/48/50/52/55 s; the 26 s team-select
  countdown differs only in animation phase (3,703 pixels; MAME snapshot at 26.01 s),
  and 58/60/63/65 s are moving VS/gameplay frames captured on MAME's next-frame callback
  (~5-14 ms later). The committed test pins exact-ms hashes and saves at 60 s then
  resumes to 65 s with byte-identical frames, audio, and state. A second Heat of Eleven
  '98 script (`M2HeatOfElevenJapanGameplayTests`) selects Japan with seven Down and two
  Right pulses at 26.0-27.8 s plus Button A at 28 s, reaching GROUP H ROUND 1, Japan vs
  Argentina VS (60-62 s), and match kickoff gameplay (01:57/01:54/01:51 at 65/68/70 s);
  it pins 56/58/60/61/62/65/68/70 s hashes and save at 65 s resumed to 70 s with
  byte-identical frames, audio, and state. This also fixes the MAME driver's Japan-team
  soft-lock TODO in C#: capping `M2Machine.RunUntilTime` CPU slices to a 1024-tick
  (~15 us) interleave quantum while CPU2 is in an interrupt-disabled kernel section
  prevents CPU1 from running ahead of CPU2's MP
  `SuperMasterRequest`/`ServiceSlaveExceptions` completion poll and having the next
  dispatch dropped; existing 1 ms-driven campaign and audio hashes are unchanged. Battle
  Tryst, Heat of Eleven '98, Evil Night and Hell Night service-menu checkpoints are
  pinned above (longer Heat gameplay remains open); Battle Tryst
  MPEG-1 video decoding and end-to-end VDU display hashes/save-resume parity are
  implemented and locally validated (see the MPEG section below), while deeper P2
  reload/aiming behavior and other-title gameplay checkpoints remain. Battle Tryst
  15-18 s no-input opening-stream audio is pinned by `M2BattleTrystAudioTests`: the
  mix is DSPP-only (CD-DA inactive), with 132,301 frames from 15 s, FNV-1a hash
  `0x36330F6EF2F52F51`, L/R sum-of-squares 46,724,712,944, and a 16-18 s segment
  (88,200 frames, hash `0x8E4A12BB1E8330B1`, sums 39,093,597,152) whose 16 s save
  resumes to 18 s byte-identically for frames, audio, and state. The C# guest applies
  the game's 0.72 opening-stream volume (`SetStreamVolume` from the `opening.stream`
  descriptor, DSPP data word `0xD4`=0x0E31). MAME 0.289 matches the overlapping
  15.25-15.50 s C# WAV window's waveform shape at +2573 samples (correlation 0.9999)
  and a 1.389x MAME/C# gain, but its stubbed MPEG unit is consistent with the game's
  FMV/theater path stalling before the 0.72 volume command (MAME stays at default 1.0,
  `0xD4`=0x13B6) and its DSPP output then holds stale values after ~15.5 s; MAME is a
  partial oracle for this title. Remaining audio work is Heat of Eleven moving-gameplay audio parity (pending
  frame-exact MAME input injection) and MPEG Layer II title integration (MPEG Layer II
  audio has a standalone pure-C# decoder validated against ffmpeg).
- Total Vice regional coverage (`M2TotalViceRegionalTests`): local AAB (`totlvica.zip` +
  `639aab01.chd`), JAD (`totlvicj.zip` + `639jad01.chd`), and UAC (`totlvicu.zip` +
  `639uac01.chd`) share parent `totlvice.zip` EEPROM/boot/YMZ and reach the 1 s
  color-bar frame (C# hash `0x3B7A7641`) and then a solid-green stop frame (C#
  `0xF14AB995`) at 5/10/15 s. MAME 0.289 snapshots for the three MAME sets match the
  5/10/15 s green frame exactly; the 1 s difference is only MAME's transient light-gun
  crosshair overlay (478 pixels in a 39x19 box around the screen centre). Local raw
  AAC/EAC cue/bin dumps (`J:\3DO_M2`) stop at the same 1 s bars and 5-15 s green frame.
  The committed test pins the hashes and verifies save at 5 s resumed to 10 s remains
  byte-identical; working regional dumps/protection and gameplay remain open.
- `World Soccer Championship JAA` raw cue/bin mounts as OperaFS (9 entries, 7,758,673-byte
  `launchMe.m2`) and with the `heatof11` configuration matches MAME 0.289 at 5 s
  `DEVICE CHECK` (`VER.: JAA`) and at the subsequent black screen (10/12 s); both stop
  at the same point, so this Japanese variant needs matching board protection/boot
  media or shares a MAME limitation. The 5/10/12 s frames and save/resume parity are
  pinned in `M2AttractCheckpointTests`.

### Home FZ-35S prototype research (M9)

- `M2BoardConfig.CreateHomeFz35s()` + `M2RasterPreset.HomeNtsc` reproduce the home
  bootcode's 59.94 Hz NTSC field timing (`BV_NTSC` 640x240 active within 768x262) and
  home CDE active-low system straps (`0xFFFFF7FB`: player, Japanese, BT9103 NTSC,
  Asahi DAC). With `J:\3DO_M2\3do_m2.zip` expanded to `fz35_jpn.bin` (1 MB), the
  FZ-35S BIOS reaches its `Please Wait . . .` boot screen in `<1 s` of emulated time;
  BootGlobals at `0x40002000` reports BusClock 33,333,333 Hz, CPUClock 66,666,667 Hz,
  TicksPerSec 8,333,333, 8 MB RAM, and a 0x96000-byte 640x480x16 framebuffer. The
  unmodified Ntsc 59.36 Hz preset had caused the bootcode to measure 34/68 MHz (and an
  invalid CDE SystemConfig caused an early `b .` panic after `BootGlobals` setup).
- The local BIOS-gated test asserts the clock fields, the 768x262/`(112,18,640,240)`
  boot-field crop, a non-empty `Please Wait . . .` frame, and the combined 480-line
  interlaced frame (768x524 raster, `(112,36,640,480)` crop) with interleaved field
  content. The retail boot VDLs confirm the Portfolio field phase: `FV0A` starts one
  scanline below `FV1A` with a 2-line DMA stride (odd frame rows) while `FV1A` starts at
  row zero (even frame rows), each covering 240 lines after 18 top-blank lines. The
  C# VDU alternates fields at 59.94 Hz, reports `VLOC` bit 14 (`VIDEOFIELD`), keeps
  `RenderFrame` as the coherent 640x240 field preview, and combines both field display
  lists with `RenderInterlacedFrame` (hardware field 0 on odd frame lines, field 1 on
  even lines). The `System.m2` banner uses two 240-line fields whose field-1 VDL sets
  `VDOUBLE` alongside `VDC` VINT for vertical averaging; on two-field timings `VDOUBLE`
  is treated as that interpolation marker rather than intra-field line repetition, so
  the field renders without overrunning the raster and combines to a full 640x480
  frame. Progressive arcade presets retain MAME's `VDOUBLE` line-doubling behavior.
- New home/prototype OperaFS images (`multimega.iso`, `poly-wip4.iso`, `ponponland.iso`)
  mount with the existing parser, and `portfolio_os_m2-master.zip` / `m2 src
  pre-release.zip` locally document the bootcode, Portfolio OS, hardware registers and
  LCCD CD protocol. The home CD path is now implemented in original C#: CDE
  `CDE_CD_CMD_WRT` / `CDE_CD_STS_RD` command/status FIFOs, 8/16-bit two-direction
  BioBus DMA with next-descriptor chaining/readback, CD DMA
  channels, `CDE_RESET_CNTL` soft reset, and `M2LccdDrive` (READ_ID, MECH_TYPE,
  reports, TOC/Q reports, sector DMA, GET_WDATA). The verified FZ-35S BIOS boots the
  RSA-signed `ponponland.iso` prototype through DIPIR/OperaFS/`System.m2` to a full
  640x240 banner frame at 10 s emulated (media-gated test); unsigned `multimega.iso`
  is rejected by the retail RSA check. State version 10 covered the CDE/LCCD state and
  two-field 480i interlace added no serialized state. State version 11 adds the control
  port (`M2CtrlPort`) registers and DMA state; state version 12 adds the home
  SplitterJr battery-backed RTC/NVRAM state; state version 13 adds the home CDE
  MicroSlot controller, input FIFO, card parser, and optional card image state;
  state version 14 adds home PCMCIA slot configuration, VISA download state, and
  optional synthetic card memory images; state version 15 adds control-port output
  capture and virtual M2 pad audio-channel state; state version 16 adds the pad count
  and per-pad audio channel state for 1-4 daisy-chained M2 pads; state version 17 adds
  CDE GPIO1/GPIO2 registers and external input levels; state version 18 adds mouse
  input state and optional mouse/stereo-glasses pod settings; state version 19 adds
  Dallas/LoneStar unique-ID command/read state; state version 20 adds YMZ280B lofi
  resampler phase and four stereo history taps; state version 21 adds the DSPP DAC
  held-value timeline, source cursor, lofi phase, and four stereo history taps; state
  version 22 adds the M2Ymz280Stream source-update chunk/ring/speculation state; state
  version 23 adds extended analog-stick/steering-wheel control-port pod settings;
  version 24 adds the 0x4D light-gun pod setting; versions 25-27 add MAME-compatible
  PPC602 decoded-cache/VTLB/instruction-count state, MPEG `VBSCONFIG`/`DRIVERTYPE`
  register state, and the 0x56 splitter pod setting; state version 28 adds the LCCD
  subcode-enable setting for raw subcode streaming on CD-DMA channel 1; state version
  29 adds the PPC602 architectural ITLB/DTLB tags/protection bits/LRU masks and TGPR
  bank for protection-only mode and normal page TLB hits; state version 30 adds the
  optional 0x4B keyboard pod setting, serialized PS/2 scancode queue, and
  current/pending scancode state.
- Control-port evidence (local `ponponland.iso` run): the Portfolio `controlport`
  driver initializes around 4.7 s and `EventBroker` starts polling it. `M2CtrlPort`
  models `CPIS`/`CPIE`/`CPCFG1`/`CPCFG2`/`CPST`/`CPIA`/`CPOA`/`CPCT`; a `CPCT` write
  with bit 31 schedules a DMA transfer starting at the next scanline matching `CPST`
  and lasting one scanline per byte, writes the virtual M2 pad stream into main RAM at
  `CPIA`, latches DMA-complete in `CPIS`, and drives PowerBus interrupt line 22.
  The pad stream matches the Portfolio `ControlPadDriver` wire layout: byte 0 is
  `0xA0` plus Down/Up/Right/Left/A, byte 1 carries B/C/D/E/F/Start/Trigger/RightShift,
  byte 2 carries LeftShift, bytes 3-4 are the analog stick axes, byte 5 is the
  right/left shift nibbles, byte 6 is the neutral shuttle value, byte 7 is padding, and
  remaining bytes are `0xFF` chain-end fill. Input mapping: `StickX`/`StickY`
  negative is left/up, `Buttons` bits 0-8 are A/B/C/D/E/F/Trigger/RightShift/LeftShift,
  and `StartMask` bit 0 is Start. Without pad presses the guest driver completes
  hundreds of transfers by 10 s (media-gated banner test asserts `DmaTransferCount >
  100`). The media-gated `ponponland` test presses Start+A for 500 ms after the banner,
  advances 1.5 s, and asserts the full-screen startup-disk menu renders without
  exceptions. Local probing with periodic Start+A presses progresses through the
  startup-disk menu and loading screens to the `Pon Pon Land Project Presents` card,
  while continuing input pulses can hold or perturb the attract screen. A no-input run
  does not stall: after the banner (10-11 s) it renders changing full-screen attract
  scenes through 35 s (Presents card, cartoon stills, snowy mountain, fireworks, and a
  patterned ball) with no exceptions.
- Regular-TEXLOAD evidence (local `ponponland.iso` run): the first MAME-unsupported
  regular load observed from the prototype was `TXTLDCNTL=0`, `TXTEXPTYPE=0x408`
  (8-bit indexed), `TXTLDWIDTH=0x14001400` (5120 destination/source row bits),
  `TXTCOUNT=25` rows, destination base 0; the implementation copies rows as a
  big-endian M2TX bitstream into TRAM, matching MMDMA byte writes for aligned streams.
  Three committed synthetic TE tests cover row cropping with different source/
  destination row widths, unaligned source bit offsets and row widths against an
  independently built bitstream, byte-for-byte MMDMA parity, and literal 16/32-bit
  texel sampling (including triple-color literal depth and literal PIP bypass).
  MAME itself fatalerrors on regular TEXLOAD, so these tests use Portfolio
  `clttxload.c`/`M2TXcompress.c` plus MiSTer TRAM extraction semantics rather than a
  MAME oracle scenario; no serialized state changed (state version 11).
- SplitterJr battery/RTC evidence (home `ponponland.iso` run): Portfolio's `batt` folio
  bit-bangs the four interface lines at `0x3d000000` (`RTCCS`, `RTCWE`, `RTCCLK`,
  `RTCDI`/`RTCDO`), using mode 0 for the decimal-digit RTC/control registers and modes
  2/3 for the high/low nibbles of the 15-byte battery-backed memory. `M2SplitterJr`
  implements the serial frame/rising-edge behavior, nibble modes, 15-byte NVRAM
  image, `CNT1` 24h/counter-reset and running digit-increment writes (so Portfolio's
  `IncrReg`/`WriteBattClock` sequence loads month/day from their one-based reset state
  and carries hour-ones pulses into tens), `CNT2` PONC/BUSY and `CNT3` SYSR/mode
  handshake, optional initial battery image, and deterministic 1 Hz calendar tick.
  `CreateHomeFz35s()` maps the device at `0x3d000000` and machine state version 12
  serializes its NVRAM, digits, flags, lines, and shift/read state. Six committed tests
  cover lock/NVRAM nibble transfers, RTC rollover/counter-reset, the Portfolio clock-set
  sequence across multiple dates, serial framing/clock edges, device state round-trip,
  and home machine mapping/state. A local no-input `ponponland` probe confirms page
  `0x3d000000` no longer appears in the unmapped-access log while the game continues
  its attract animation.
- MicroSlot/MicroCard evidence: Portfolio's bootcode (`InitMicroslotForBoot`), `Dipir`
  microcard channel, `microslot` driver, and `storagecard`/`mchan` paths access the CDE
  `CDE_MICRO_RWS`/`WI`/`WOB`/`WO`/`STATUS` registers. `M2MicroSlot` implements clock
  speed and reset, `CARDLESS`/`ATTN`/`INFULL`/`OUTFULL`, `OUTSYNCH`/`OUTSELECT`/
  `OUTRESET`/`OUTIDENTIFY`/`OUTDOWNLOAD`/`OUTATTENREG`, and the storage-card 6-byte
  read/write command stream (24-bit address, 16-bit length) with an optional card image
  in slot 0 and configurable card ID. `M2BoardConfig.HasMicroSlot` enables the home path
  while arcade boards keep the MAME `0x20` micro-status stub; machine state version 13
  serializes the controller, FIFO, parser, and card image. Five committed tests model
  the DIPIR reset/probe/read-card sequence (including attention and downloadable
  `OUTDOWNLOAD`), storage-card read/write and out-of-range reads, clock/reset/cardless
  status, MicroSlot state round-trip with queued response and card mutation, and home
  machine state round-trip with an inserted card. Cardless `ponponland` boot remains
  unchanged; physical/signed MicroCard media validation remains open.
- PCMCIA evidence: Portfolio's `Dipir` PCMCIA channel and `pcmciaslot` driver use
  `CDE_DEV_DETECT`, `CDE_DEV_STATE`, `CDE_DEV_ERROR`, `CDE_DEV5/6/7_CONF`,
  `CDE_DEV5/6/7_VISA_CONF`, and `CDE_DEVx_SETUP`/`CYCLE_TIME`. `M2Pcmcia` implements
  the device-detect and write-protect bits, set/clear configuration registers, setup/
  cycle timing readback, common/attribute memory windows for synthetic cards in home
  slots 5 and 6, and serial little-endian VISA ROM download (`CDE_VISA_CONF_DOWNLOAD`
  rising edge; attribute space fetches the next 32-bit word, common space resets the
  ROM index). Slot 5 preserves the existing Konami I/O windows and slot 7 stays
  register-only because of SplitterJr/CR589. `M2BoardConfig.HasPcmcia` enables the
  home path while arcade boards remain cardless; machine state version 14 serializes
  slot configuration, VISA state, and card memory. Five committed tests cover
  detect/probe and arcade cardless behavior, common/attribute window access, write
  protection, VISA word sequencing, setup/cycle/slot-7/reset behavior, and machine
  state round-trip. Cardless `ponponland` boot remains unchanged; physical/signed
  PCMCIA media validation remains open.
- CDE DMA evidence: Portfolio `kernel/dma.c` drives `CDE_DMAx_CNTL`/`CBAD`/`CPAD`/`CCNT`
  and sets `CDE_DMA_DIRECTION` for `DMA_WRITE` (PowerBus-to-BioBus). `M2Cde` supports
  both directions at 8- and 16-bit widths, readable current/next descriptor registers
  (`CBAD`/`CPAD`/`CCNT`, `NBAD`/`NPAD`/`NCNT`), `CDE_DMA_NEXT_VALID` chaining, and
  holds the BioBus address fixed when `CDE_READ_SETUP_IO` is nonzero. Four committed
  tests cover 8/16-bit PowerBus-to-BioBus writes and address/count readback, chained
  next descriptors, PCMCIA card-memory DMA writes with fixed I/O addressing, and
  machine state round-trip of a pending chained write; machine state remained version
  14 for that pass. CDE byte/halfword bus writes now read back SDBG control, GPIO1/2,
  BBLOCK, interrupt-enable, PCMCIA configuration, and DMA registers before inserting
  their lane so adjacent bytes are preserved; a committed test covers 16/8-bit SDBG
  and BBLOCK writes.
- Control-port output evidence: Portfolio's `EventBroker`/`ControlPadDriver` pack the
  M2 pad two-bit audio channel setting into the final output byte of the `CPOA` buffer,
  and `ControlPadDriver` checks input byte 2 bit 0 for audio-controller capability.
  `M2CtrlPort` captures the `CPOA` bytes on each completed DMA, exposes the capture
  buffer, advertises the audio-controller bit, and decodes the M2 pad channel setting
  (`Mute`/right-to-both/left-to-both/`Stereo`). Two committed tests cover output
  capture/audio parsing/reset and machine state round-trip of capture and channel
  state; machine state version 15 serializes both. The multi-pad chain pass adds
  `PadCount` (1-4): pad N encodes `Player1`..`Player4` and `StartMask` bit N-1 into
  sequential 8-byte `0xA0` streams with `0xFF` tail fill, and per-pad audio channels
  decode from the final output bytes in reverse pad order. A committed two-pad chain
  test covers input/output encoding, channel parsing, validation/reset, and the
  machine-state test round-trips two-pad state; machine state version 16 serializes
  pad count and all four channel values.
- CDE GPIO evidence: the FZ-35S boot code writes `CDE_GPIO1` as a positive-edge
  interrupt (slot-7 UART) and `CDE_GPIO2` to select the motherboard/slot-5 audio
  input. `M2Cde` implements `CDE_GPIO1`/`CDE_GPIO2` output/direction/read-value bits,
  external input levels via `SetGpioInput`, rising/falling edge interrupt selection
  into `CDE_GPIO1_INT`/`CDE_GPIO2_INT`, and interrupt-enable gating. Three committed
  tests cover output/input register readback, polarity/interrupt gating, and home
  machine state round-trip; machine state version 17 serializes registers and input
  levels.
- BDA GPIO/audio-mute evidence: Portfolio's `SetROMSysInfo(SYSINFO_TAG_AUDIOMUTE, ...)`
  drives BDA MREF GPIO0 (`BDAMREF_GPIO_AUDIOMUTE`: 0 mute, 1 unmute) via `SetBDAGPIO`.
  `M2MemCtl.TryGetGpioOutput` reports driven output state/level, `M2Machine.IsAudioMuted`
  reflects GPIO0 output value 0, and the DAC mixer emits zero samples while muted
  without skipping DSPP/CDDA/YMZ state advances. Two committed tests cover MREF GPIO
  output/input sampling and mute/unmute audio sink output; no new serialized state was
  needed because MREF is already part of version 17.
- Mouse/stereo-glasses control-port pod evidence: Portfolio's `MouseDriver.c` decodes
  the four-byte `0x49` report as a high-nibble button byte plus two signed ten-bit
  deltas, while `GlassesDriver.c` packs a four-bit output with the audio-channel
  selection and opaque-lens bits. `M2CtrlPort.MouseEnabled`/`StereoGlassesEnabled`
  append the `0x49` mouse report (`M2InputState.Mouse`/`M2MouseInput`, deltas clamped
  to -512..511) and `0x41` glasses identity after the pad streams, and
  `GlassesOutput`/audio/left/right-lens properties decode the glasses output after the
  pad and optional mouse output bits. `M2Machine` state version 18 serializes mouse
  input state and both pod settings; two new tests cover pod encoding/output decoding
  and delta clamping, with state round-trip coverage expanded.
- Extended analog-stick/steering-wheel control-port pod evidence: Portfolio's
  `StickDriver.c` and `SteeringWheelDriver.c` decode the EventBroker extended-ID
  nine-byte stream (`0x01` analog joystick or `0x06` steering wheel, `0x70` length
  header, `8` payload-length byte, then six data bytes) into two packed ten-bit
  positions per byte pair plus upper button bits. `M2CtrlPort.AnalogStickEnabled` and
  `SteeringWheelEnabled` append those streams after the pad/mouse/glasses pods from
  `M2InputState.AnalogStick`/`SteeringWheel` (`M2StickInput`, X/Y/Z clamped to
  0..1023, buttons bits 31-18); both settings serialize in machine state version 23.
  One committed test covers both nine-byte streams, axis clamping, Portfolio driver
  decoding, and machine-state round-trip coverage was expanded.
- Light-gun control-port pod evidence: Portfolio's `LightGunDriver.c` decodes the
  five-byte 0x4D report as five left-justified button bits, a 20-bit internal-clock
  counter measured from vertical blanking to beam detection, and a five-bit line-pulse
  count (zero means no hit). `M2CtrlPort.LightGunEnabled` appends the 0x4D report from
  `M2InputState.LightGun`/`M2LightGunInput` (masked to the hardware counter/pulse/button
  bits), and `LightGunOutput` decodes its eight output bits after the preceding pods'
  output bits; the pod setting serializes in machine state version 24. One committed
  test covers report encoding/masking, output decoding, and machine-state round-trip
  coverage was expanded.
- Splitter control-port pod evidence: Portfolio's `SplitterDriver.c` configures a 0x56
  splitter with a 32-bit output word containing `LATCHBIT` (`0x01000000`), the
  arm-1 input byte count in bits 22-11, and the output bit count divided by two in bits
  10-0; the input block is the 0x56 device byte plus the big-endian 24-bit readback of
  the configured word (`base[1..3]`). `EventBroker.c` gives the splitter 32 input and
  32 output bits and places downstream arm-1 pods after it. `M2CtrlPort.SplitterEnabled`
  inserts the pod after the pads and before the peripheral pods, emits the readback
  block from the captured output word, shifts the peripheral output bit offsets by 32,
  and exposes `SplitterOutput`/`SplitterReadback`; the setting serializes in machine
  state version 27. Three committed tests cover readback/bit shifting, the
  `SplitterDriver` configuration-word count with downstream mouse/glasses/light-gun
  pods, and machine-state round-trip including downstream readback after restore.
- CDE unique-ID evidence: Portfolio's `kernel.init/uniqueid.c` resets a Dallas
  ("LoneStar") 1-wire chip through `CDE_UNIQ_ID_CMD`, verifies presence by
  `CDE_UNIQ_ID_RD == 0`, sends the eight-timing READ ROM command (`0x33`), and clocks 64
  data bits via read-slot commands while waiting on the `CDE_ID_READY` interrupt.
  `M2Cde` now decodes the reset/write/read command opcodes, interfaces a configured
  64-bit `UniqueIdRom`, generates valid family/serial/CRC ROM values via
  `CreateDallasUniqueId`, exposes the absent-chip `0xFFFFFFFF` stub when unconfigured,
  and serializes command/read state in machine state version 19. `CreateHomeFz35s()`
  configures a synthetic serial-1 ROM. Two committed tests cover the Portfolio command
  and 64-bit read sequence, absent-chip behavior, ROM CRC values, and mid-write/mid-read
  state round-trips. Local FZ-35S BIOS boot/banner tests remain passing.
- LCCD subcode evidence: Portfolio's `m2cd.c` requests subcode by setting the third
  byte of `CD_SECTORFORMAT` when a read's block length is at least 2436, receives
  98-byte raw subcode blocks over CD-DMA channel 1 (four 98-byte blocks per 392-byte
  descriptor), descrambles each 96-byte logical block across three consecutive raw
  blocks while masking `0x7F`, and appends it after the 2340- or 2352-byte data
  payload. `M2LccdDrive` now decodes the subcode-enable byte, emits 98-byte raw blocks
  with a `0x80` sync marker and the three-block interleave, generates a standard
  96-byte Q subchannel block (control/ADR, track, index, absolute/relative BCD MSF,
  complemented CRC-16) for data and audio tracks, continues past the final sector so
  the guest's lookahead can finish, and feeds CDE CD-DMA channel 1 alongside channel-0
  sector data. Three committed tests cover data-track Q/CRC decode, audio+subcode
  generation, and CDE channel-1 delivery; `CdeLccd_StateRoundTripsWhileStreaming`
  enables subcode and verifies delivery after restore. The subcode-enable flag
  serializes in machine state version 28.
- LCCD speed/pitch evidence: Portfolio's `CD_SETSPEED` uses the low nibble as the
  1x/2x/4x/6x/8x speed multiplier and bit `0x10` (`kFineEn`) as fine-pitch enable;
  single-speed audio sends `0x11` with pitch `0x0A`/`0xF6` (signed 0.1% units,
  +/-1%). `M2LccdDrive` now masks the fine bit and computes a rational sector period
  from signed pitch only at single speed. One committed test pins 1,005 ms cadence
  counts of 75 sectors at 1x normal, 76 at +1%, 74 at -1%, and 150 at 2x with the
  fine bit; machine state remains version 28 because speed and pitch were already
  serialized.
- PPC602 protection-only/TLB evidence: `PowerPc602.Mmu.cs` implements the 602 manual's
  16-set/two-way ITLB/DTLB, key=0 identity / key=1 TLB-enforced PO translation with
  32 NE/WE bits per 128-Kbyte RPA entry (set index EA[11:14], tag VSID+EA[0:10], page
  select EA[15:19]), `tlbld`/`tlbli`/`tlbie` and illegal `tlbia`, miss registers/ICMP/
  DCMP/HASH/SRR1, LRU/SRR1[WAY], TGPR GPR0-3 remapping, normal page TLB PP/NE/SE/C-bit
  handling, and SEBR/SER ESA gating. Architectural TLBs, LRU masks, and TGPR serialize
  in machine state version 29. 15 committed tests cover key=0 identity, PO misses and
  fences, two-way/way-bit loads, tlbie, tlbia, key/PR selection, ESA gating, TGPR/RFI,
  normal-page TLB cases, cached-hit LRU/fault revalidation, and state
  continuation/round-trip. JIT fallback for TLB load instructions and fault-cycle
  parity were fixed; Battle Tryst's 30 s PO handler timing checkpoint is now
  `0xA9D9EAAA` with save/resume still byte-identical.
- Cross-title PO/TLB evidence (local, 2026-12-31): all probed sets run with
  `HID0=0x90C080`, `SR0=0x20000000` (Kp=1) and user `PR=1`, populating both
  architectural TLBs and executing real TLB-miss handlers. By 30 s Evil Night performs
  ~472M PO key=1 translations, 27,438 misses and 399,015 `tlbld`/`tlbli` calls; Heat of
  Eleven ~425M/16,888/74,411; Hell Night ~472M/26,338/398,523; World Soccer reaches
  ~570M/528/9,995 by 12 s. C# frame hashes match the pinned MAME captures at Evil Night
  5/10/15/20/25 s, Heat 1/5/10/15/20/25 s, Hell 5/10/15/20 s (1 s differs only by
  MAME's crosshair overlay), and World Soccer 5/10/12 s; 30 s Evil/Heat and 25 s Hell
  hashes are identical to the pre-MMU baseline and pinned with save/resume parity by
  four media-gated `M2AttractCheckpointTests`. A host-only per-MMU PO translation cache
  (generation tag invalidated on TLB loads/invalidates and MMU/SR0/BAT/HID0 writes,
  preserving LRU way updates and cached protection faults, not serialized) improves
  local title runtimes over the pre-MMU baseline: Evil Night 30 s 61.6→58.7 s,
  Heat 30 s 80.1→78.5 s, Hell Night 30 s 66.4→63.1 s, World Soccer 12 s 26.0 s
  uncached→21.8 s (baseline 21.1 s). No serialized-state change; state remains 29.
- Keyboard control-port pod evidence (2026-12-31): Portfolio `EventBroker`'s
  `BitTable[24]` gives the 0x4B keyboard 24 input bits and 16 output bits, and the
  PS/2 Scan Code Set 2 driverlet behavior uses the byte after the device ID as the
  freshest scancode byte (repeated until a new byte arrives). `M2CtrlPort.KeyboardEnabled`
  adds the optional pod after the light gun: its three-byte input frame is `0x4B`,
  the current scancode byte, and zero padding; `EnqueueKeyboardScancode` queues
  nonzero bytes consumed one per control-port DMA, idle transfers repeat the last
  byte, and adjacent duplicates insert a zero no-key frame so the guest sees each
  transition; the 16-bit output word decodes PS/2 set-LEDs command `0xED` and its LED
  mask (`KeyboardOutput`, `KeyboardLedCommand`, `KeyboardLeds`). The setting, queue,
  and current/pending state serialize in machine state version 30. Two committed tests
  cover the scancode stream, duplicate separation, LED output, full light-gun/keyboard
  chain offsets, reset, and machine-state round-trip with queued and pending bytes
  (242 M2 tests).
- Home prototype validation evidence (2026-12-31): media-gated `M2HomePrototypeTests`
  pins `ponponland.iso` no-input attract frame hashes at 10/12/15/20/25/30/35 s
  (`0x2E175A95`/`0x04103EB5`/`0x20803ACF`/`0x30628539`/`0xDA009519`/`0x68046615`/
  `0xF88595ED`), the combined 640x480 interlaced frame at 10 s, control-port DMA
  activity, and byte-identical 30 s to 35 s save/resume frames, audio, and state.
  `multimega.iso`, `poly-wip4.iso` (extracted from `poly-wip4.iso.zip` because the ZIP
  also contains a `__MACOSX/._poly-wip4.iso` resource fork), and `shootr2d.chd` all stop
  at the unsigned retail-RSA `Please Wait` frame `0x66C6DB61` with zero control-port DMA
  at 5 s. Oldsmobile disc 2 (812 entries; companion browser data disc with no root
  `LaunchMe.m2`) renders `Please Wait` at 1 s (`0x66C6DB61`), `0x1676B56F` at 2 s,
  `Now Loading ...` at 5 s (`0x69CA5E55`), and black at 10 s (`0x858E7DC5`) with active
  control-port DMA and byte-identical 5 s to 10 s save/resume state. A scripted periodic
  Start+A progression (250 ms pulses every 1 s from 10 s) pins the home startup-disk
  prompt at 12 s (`0x5160BA62`), the 16 s transition (`0xCE222ED3`), the PONPON
  selection screen at 18 s (`0x1268820A`), the 20 s scene-select screen (`0xDA824575`),
  and the 22 s difficulty/options screen (`0x635AB03B`), with byte-identical 20 s to 22 s
  save/resume frames, audio, and state (245 M2 tests).
- Remaining home work: physical/signed MicroCard/PCMCIA media validation and card
  persistence, host-side pad audio routing,
  PAL/vertical-interpolation refinement, and
  other prototype media. `imsa racing.chd` does not mount because its sector-0 volume header is shifted
  by 16 bytes (old dump padding artifact), not because of an OperaFS parser gap.

### M6 Polystars/Total Vice gameplay validation and checkpoints

- Local MAME input-injection oracle runs and C# `M2BoardConfig.CreatePolystar()`
  runs use the same schedule: coin at 16 s (300 ms hold), start at 17 s (300 ms),
  button 1 at 24 s (300 ms) to move the SELECT CONTROL cursor to `Start Game`, and
  right stick held from 40 s to 41 s during the town stage. The sequence advances from
  title/attract through SELECT CONTROL (~23 s) and STAGE 1 START (~30 s) into gameplay
  (~35 s). C# and MAME frames are pixel-identical (0 differing pixels) at the MAME
  periodic snapshot times corresponding to nominal 15/28/30 s and
  40.1/40.5/41/41.5/42 s with the stick input, confirming the control path and player
  movement. The MAME plugin snapshots on the next video-frame callback (~10-16 ms
  after the nominal request), so C# 15010-15020 ms matches `boot_15000ms.png`.
- Total Vice with coin at 16 s, start at 17 s and second start press at 28 s advances
  through level select and STORE ROBBERY into gameplay; C# and MAME frames are
  pixel-identical at the periodic snapshot times corresponding to nominal
  15/24/26/28/30/32/35/36/38/40 s (including the YMZ280B effect and DSPP gameplay
  audio noted above; C# 40015 ms matches `tv_40000.png`).
- Committed media-gated tests in `tests/FiveDo.Tests/M2/M2GameplayCheckpointTests.cs`
  pin deterministic crop FNV frame hashes for both scripts (Polystars 15 s through
  42 s including stick movement; Total Vice 15 s through 40 s). The pinned hashes were
  re-baselined after the MAME 0.289 TBL/DEC read-cost fix (all Polystars checkpoints
  and Total Vice 40 s changed; earlier Total Vice checkpoints 15/24/30/35 s were
  unchanged). Each test saves machine state at 35 s, loads it into a fresh machine
  with a freshly opened disc source, runs both to the end, and asserts identical final
  frame hash, identical PCM stream (sample count and FNV-64 hash), and byte-identical
  full serialized state. Tests skip cleanly when local media is absent; no copyrighted
  data is committed.

### Performance note

- A local headless 16 s Polystars run (`M2Trace pcm 16000`) measured ~31.3 s wall
  before the bus/scheduler optimization and ~24.2 s after adding a 64 KB page-region
  lookup cache in `M2Bus` and an inlined scheduler no-timer tick; captured audio
  remained bit-identical and the M2 trace/boot tests pass. Adding the MAME PowerPC 602
  cycle model (`StepCycle()` with per-instruction stalls/flush tracking) and the YMZ
  lane fix measures ~27.4 s wall for the same 16 s run (~0.58x real time).
- M6 performance pass (2026-12-22): added a host-only PowerPC 602 decoded block cache
  and managed IL JIT with shared cross-CPU code-page invalidation, 16-cycle machine
  batching with per-cycle scheduler time reporting and timer-boundary clipping, VDU
  raster fast paths, and TE span/blend hot-loop hoisting. Save-state version remains 8
  (caches and flags are host-only); all 106 M2 tests including gameplay checkpoints
  pass, and MAME pixel parity at the committed checkpoints is unchanged. On the local
  dev x64 host, 950-frame Polystars improved from 30.15 s to ~17-18 s (~0.53x to
  ~0.91-0.95x real time), 950-frame Total Vice measured ~14.5 s (~1.10x), synthetic
  machine 180 frames improved from 7.11 s to ~2.0-2.1 s, and 600-frame TE steady-state
  runs improved ~12-14% with unchanged hashes. Host timing is noisy; use longer
  `--frames` runs for comparisons. Remaining hotspots are interpreter fallback,
  per-block JIT dispatch, raster register polling, and TE per-pixel texture/blend work.
  Benchmark commands and baseline comparison are documented in
  `benchmarks/FiveDo.M2.Benchmarks/README.md`.

### MPEG unit/decoder local validation (2026-12-30)

- `M2Mpeg` now implements the M2 MPEG unit registers (`0x00080000`), big-endian lane
  access, VBS DMA current/next buffers with a 10 us buffer timer, slice start-code
  scanning, two-byte read-ahead/parser stepping, cropped-B rewind, page-keyed
  four-picture cache, output formatter (32 bpp ARGB, 16 bpp CSC/dither/alpha,
  crop/stride, main-RAM bounds) and interrupt lines 26 (`MPG`/aggregate) and 20
  (`MPGVBD`/bitstream DMA). `M2Mpeg1VideoDecoder` is a pure-C# ISO 11172-2 MPEG-1
  picture decoder (I/P/B, VLCs, mismatch control, double-precision IDCT, half-pel
  motion compensation). `M2Machine` state version 9 includes MPEG registers, parser
  state, collected slice bytes, quant tables and reference pictures.
- Local reference-decoder verification (all harnesses/captures outside the repo):
  - An ffmpeg-generated 64x48 MPEG-1 elementary stream (I/P/B, AC coefficients) was
    decoded by both the MiSTer `hps/m2mpegd/src/3dom2_mpeg.cpp` decoder and the C#
    decoder; all six pictures (27,648 bytes of Y/Cb/Cr planes) matched byte-for-byte
    (SHA256 `4C29EF18B10A40CA4239FA51B47D5DA87368E9AD9FF8C050BCD9B6D157C6D2AD`).
  - 32 consecutive Battle Tryst pictures captured from a live C# run (registers,
    quant tables, slice bytes and formatted rows) replayed through the MiSTer
    `m2mpeg_unit` reference: 31 formatted pictures present, 0 row/geometry/picture-
    bookkeeping failures; all 32 decoded without error.
  - Live local Battle Tryst run (`btltryst.zip` + `636jac02.chd` + `m48t58`): MPEG
    decoding starts at ~15.2 s and produces ~884 pictures over 45 s (~30 pictures/s)
    with `LastDecodeError == null`; the CPU task loop continues normally.
  - Committed tests: `tests/FiveDo.Tests/M2/M2MpegTests.cs` (synthetic I/P/B vectors,
    register/parser/refill/cropped-B, formatter, interrupts, state round-trip) and
    `M2BattleTrystMpegTests.cs` (local-media-gated Battle Tryst FMV save at 15.6 s,
    resume to 16.5 s with byte-identical final state). The Battle Tryst test also
    pins non-black rendered VDU display frame hashes at 15.6 s (`0x6758F90E`, 106,450
    non-black pixels) and 16.5 s (`0xC0AAF000`, 106,258 non-black pixels) and verifies
    restored display parity. Total M2 tests: 199 passing.
- MAME itself still only stubs `m2_mpeg_device`; the local MiSTer helper was used as
  a conformance oracle only (GPL-3 tree not translated). Design/register details are
  in `docs/M2MpegDesign.md`. The standalone `M2Mpeg1AudioDecoder` now implements
  ISO/IEC 11172-3 Layer II decoding (validated against 12 ffmpeg streams within 1 LSB;
  guest software on M2, so no machine-state change). Remaining MPEG/title work:
  other Battle Tryst/Heat/Evil/Hell service pages and title integration (FMV,
  character-select, service-menu BOOKKEEPING/SYSTEM CLOCK, and Stage 1 gameplay
  checkpoints are now pinned).

### M5 Triangle Engine oracle details

- Synthetic local oracle scenarios live under gitignored
  `artifacts/m2-oracle/tetests/<scenario>/` and are generated/run by the local
  `artifacts/m2-teharness/` harness (debugger `fill`/`load` register and memory writes
  at 0.5 s of Polystars; no copyrighted data is committed). Each scenario compares the
  full 64 KB TE register dump and framebuffer bytes (and Z buffer where present)
  byte-for-byte against MAME.
- All 16 tested scenarios match MAME exactly: `tri32_simple`, `tri16_simple`,
  `tri32_strip_fan` (strip + fan), `tri32_ccw` (reverse winding), `tri32_dspoff`,
  `tex_point` (PIPLOAD + MMDMA TRAM, indexed PIP point sampling), `tex_bilinear_blend`,
  `tex_perspective`, `tex_mult_alpha` (PIP alpha/SSB + multiply blend), `tex_mmdma_pip`
  (MMDMA PIP + TRAM), `tex_compressed` (compressed TEXLOAD), `dest_blend32`,
  `dest_blend16` (16 bpp source MSBREP + 16 bpp destination), `dest_blend_sub`
  (coefficient complement, ALU subtract/clamp/divide, alpha select), `zbuf` (Z test +
  buffer write), and `clip_dither` (FB/window clip, dither, status bits). The committed
  `M2TriangleEngineTests` pin the MAME-derived framebuffer/Z-buffer FNV hashes without
  requiring local media.
- Remaining M5 gaps match MAME's documented hard stops/TODOs: long/point vertices
  throw `NotSupportedException`; the flat-top RL endpoint swap follows MAME's
  commented intended branch; compressed TEXLOAD implements the documented hardware
  decompressor (synthetic group test; the pre-correction MAME `tex_compressed` oracle
  scenario intentionally differs), and uncompressed regular TEXLOAD, literal texel
  depth, and hardware-order TRAM extraction are implemented in C# beyond MAME using
  Portfolio/MiSTer semantics and synthetic tests (no MAME oracle exists for regular
  TEXLOAD); TODO LOD/linear/quasi-trilinear behavior is mirrored, not fixed; real-game
  title/attract replay awaits game-task timing parity and hot-loop hoisting/Span
  optimization is measured by the committed M2 benchmark project (~12-14% on
  600-frame synthetic TE workloads).

### M1 oracle details

The M1 replay uses MAME's disassembly trace with a per-instruction register action
(`tracelog` of PC, R0-R31, CR, LR, CTR, XER, MSR, SRR0, SRR1, SPRG0-3, FPSCR).
The local artifacts are `ppc1_10ms.tr`, `ppc2_10ms.tr`, and
`polystar_ram_10ms.bin` under `artifacts/m2-oracle/regs/` (gitignored). The
replay compares architectural state and the main RAM image without requiring
copyrighted data in CI (the tests return cleanly when the local captures or ROM
ZIP are absent).
