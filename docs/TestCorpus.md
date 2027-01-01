# Local Test Corpus

**Status:** local developer machine only; not part of the repository.
**Last inventoried:** 2026-10-30

This document records the legally obtained BIOS and disc images available on the
development machine for manual compatibility, boot, audio, input, save-state, and
performance testing. None of these files may be committed, packaged, or uploaded.

- BIOS directory: `bios/` in this repository (ignored by `.gitignore`)
- Disc directories: **machine-specific**, set `FIVEDO_GAMES` to the main root:
  - Main collection: `J:\Panasonic 3DO` (589 CHDs)
  - MAME software-list collection: `G:\MAME\MAME Software List CHDs\3do` (5 CHDs)
  - Older paths used in earlier handoffs: `D:\Samples\3DO` and
    `E:\Panasonic 3DO`

All locations are outside version control. `bios/` is already ignored by
`.gitignore`, and `*.chd`/`*.iso`/`*.bin`/`*.cue`/`*.cdi`/`*.nrg` are ignored as a second guard.
The full-collection sweep uses both roots explicitly; see
[`CompatibilitySweep.md`](CompatibilitySweep.md) and
[`GameCompatibilityList.md`](GameCompatibilityList.md). The corpus root is never
hard-coded in scripts; use `$env:FIVEDO_GAMES` and the `-Roots` parameter so the same
commands work on other machines.

**The corpus contents differ between machines.** Do not treat a title that is
missing on one machine as unavailable in the project. Use
`tools/release-soak.ps1` to discover the local discs, run the 36,000-frame release
soak for the titles that are present, and record absent titles as
`Missing on this machine`. If an archived 12k state is available for an absent
disc, the script can continue it to the target frame count; that is continuation
evidence, not a fresh-boot check.

> **2026-10-27 audio-clock rebaseline.** The DSP sample clock now produces exactly
> 44,100 samples per emulated ARM second (see
> [`PortingNotes.md`](PortingNotes.md) 12.4). Hashes recorded before this date were
> produced by FreeDO's 8.24 sample accumulator, which ran ~0.7% fast. Audio content
> and spectral peaks are unchanged, but FMV/loading frames can be one or more frames
> apart. The current 3,000-frame keys are in section 1.1; longer-run hashes in this
> document are historical unless they are explicitly marked as post-audio-clock.

---

## 1. Disc images

| Title | File | Format | Size (bytes) | Game ID | Known fixes |
|---|---|---|---:|---|---|
| Alone in the Dark (USA) | `Alone in the Dark (USA).chd` | CHD | 184,385,537 | `9f7d72bc` | `FIX_BIT_TIMING_6` |
| Lemmings (USA) | `Lemmings (USA).chd` | CHD | 299,910,255 | `0be38b22` | none in the 4DO database |
| Road Rash (USA) | `Road Rash (USA).chd` | CHD | 506,330,721 | `d7672550` | none in the 4DO database |
| Space Ace (USA) | `Space Ace (USA).chd` | CHD | 229,432,527 | `112b53d0` | none in the 4DO database |
| Wolfenstein 3D (USA) | `Wolfenstein 3D (USA).chd` | CHD | 58,013,447 | `3dfcdbbf` | none in the 4DO database |

All five are CHD images. They are the primary real-content corpus for:

- BIOS + disc boot validation.
- CHD sector streaming and read-ahead.
- Title/menu rendering and input.
- DSP/audio validation.
- In-game save-state roundtrips.
- End-to-end performance and frame-pacing measurements.

Seven additional CHD titles (Gex, Need for Speed, Super Street Fighter II Turbo,
Total Eclipse, Killing Time, Theme Park, and Return Fire) were validated for boot,
render, save-state, and audio in section 1.7.

The full local collection is inventoried in section 1.1bh: **1,371 images collapse to
414 unique titles and a 378-title game test set**, with canonical disc selection and a
5DO/4DO/Phoenix comparison. Use `artifacts/corpus/unique-testset.txt` for compatibility
runs; the five-title list above remains the differential corpus.

ISO/BIN/CUE/CHD/CDI/NRG and ZIP/7z parity testing uses locally generated fixtures in the unit
suite; a legally obtained retail image in each container can extend the manual corpus.
Do not convert and commit a retail disc.

### 1.1 Current boot baseline

The following results were re-recorded on 2026-10-30 after the headless PBUS fix,
with `panafz1.bin`, a Release build, and `run --frames 3000 --audio null`. The CLI
now attaches a default player-1 pad, matching the desktop shell; the earlier keys
were recorded while headless runs reported no connected controller and are kept
below for historical comparison. The CLI loads a fresh 32 KB NVRAM volume by
default; pass `--nvram <path>` to persist it. They are the current regression
baseline, not a full compatibility pass:

| Title | Final PC | Frame hash | Frame at 3,000 | Observation |
|---|---|---|---|---|
| Alone in the Dark | `0x000C4C94` | `0x05225F76` | boot/logo | AudioFolio init succeeds; with input and NVRAM it reaches the in-game room/inventory scene by 10,000 frames |
| Lemmings | `0x0012B324` | `0x9C2E3236` | **rendered** | Reaches CyberIntro; at 10,000 frames with input it reaches the Load/Options title menu |
| Road Rash | `0x000BA0F4` | `0x5E9EE515` | **rendered** | Loads the game OS (`grafmath 21.10.504`); SAudio init succeeds; the 3,000-frame capture is an intro-FMV frame; the 30,000-frame run reaches the 3D race scene |
| Space Ace | `0x00076418` | `0xD666228E` | **rendered** | ReadySoft player finds the CD-ROM, plays the demo, and passes the former frame-681 crash; the 3,000-frame capture is the adjacent demo frame |
| Wolfenstein 3D | `0x00031F74` | `0x9A3B5131` | boot/logo | Loads Sherry/Operator/FS v24.225; differs from the pre-clock frame only in the star-field sparkle; with input it reaches gameplay (FLOOR 1-1) |

The pre-PBUS-fix 2026-10-27 keys were (`0x4EC2E1A7`, `0x6CCA83F5`,
`0xCE90FA5A`, `0xF349263B`, `0x9A3B5131`). The 2026-10-24 keys were
(`0xF4BDF79B`, `0x932C7722`, `0xEB31636F`, `0xA2B49CF0`, `0xC21BB6A1`); the
immediate pre-clock build at commit `46785b2` already produced
`0x4EC2E1A7`/`0x6CCA83F5` for Alone/Lemmings because of the VDLP pixel-stride
fix. Do not use the older keys after this date. The PBUS fix changes input-sensitive
hashes because games now see a connected pad; re-record longer-run hashes before
using them as regression keys.

### 1.1a ARM timing differential (2026-10-31; class ledger 2026-11-04)

The CORE-01 option was checked on the Lemmings boot with the same BIOS, disc, frame
count, and fresh NVRAM. The FreeDO-compatible default is unchanged; the ARM60
datasheet mode runs more instructions per frame because its N cycle is two ARM clocks
instead of four, so the guest reaches a different point at 3,000 frames.

| Mode | Final PC | Frame hash | Instructions | Cycles/frame |
|---|---|---|---:|---:|
| `--arm-timing freedo` | `0x0012B324` | `0x9C2E3236` | 194,135,650 | 208,356 |
| `--arm-timing arm60` | `0x0012A324` | `0xFBED38D3` | 272,410,816 | 208,341 |

Both modes completed the boot and produced a rendered frame. This is a single-title
smoke differential, not the full-collection report required to change the default.

The same pair of runs was repeated with `--cycle-classes` to audit the per-class ledger
introduced for CORE-01. The final frame hashes match the 2026-10-31 table above
(`0x9C2E3236` and `0xFBED38D3`), and the class averages show the expected N=2 reductions:

| Class | `freedo` cycles/instruction | `arm60` cycles/instruction |
|---|---:|---:|
| Multiply | 8.21 | 7.87 |
| Swap | 10.00 | 6.00 |
| DataProcessing | 1.06 | 1.03 |
| SingleDataTransfer | 6.38 | 3.98 |
| BlockTransfer | 10.07 | 7.42 |
| Branch | 4.18 | 3.11 |
| SoftwareInterrupt | 6.00 | 4.00 |

`Undefined` and `Coprocessor` did not occur during this boot. Every executed class is
within the exact per-instruction table in `PortingNotes.md` 12.28; the averages move only
because of operand-dependent multiply cost and condition-failed one-cycle slots. The
differential smoke (`benchmarks/diff/smoke.json`, 300 frames, accuracy profile) was
re-run after the ledger change and still reports **Match** with frame hash `0x110E7DC5`
on both engines.

#### 1.1a1 40-title ARM timing A/B (2026-11-04)

The CORE-01 option was measured across the 40-title sample
(`benchmarks/diff/sample40.json`, 300 frames, one checkpoint, `--no-game-fixes`,
`cdSpeed: unbounded`). Both 5DO runs used the same staged ISO that the Opera reference
captured from, the same BIOS, and a fresh NVRAM. The accuracy profile supplied the
CLIO/CEL/CD timing; only the ARM mode changed, selected by the new harness override
`--arm-timing freedo|arm60`.

| ARM mode | Matched | Diverged | Errors |
|---|---:|---:|---:|
| `freedo` (N=4) | 15 | 25 | 0 |
| `arm60` (N=2) | 17 | 23 | 0 |

Only two of the 40 final frame hashes changed, and both moved from Diverged to Match:

| Title | `freedo` hash | `arm60` hash | Opera hash |
|---|---|---|---|
| 20th Century Video Almanac (USA) | `0x6CDFBDC5` | `0x110E7DC5` | `0x110E7DC5` |
| Battle Chess (USA) | `0x6CDFBDC5` | `0x110E7DC5` | `0x110E7DC5` |

The other 38 hashes were identical. This is a 300-frame boot sample, not the 3,000-frame
594-disc report, so the 2026-11-04 decision keeps ARM60 opt-in. It does show that the
N=2 mode is not a regression risk on this sample and improves parity where the ARM
instruction stream reaches the frame boundary first. Command:

```powershell
tools/FiveDo.DiffHarness/bin/Release/net11.0/FiveDo.DiffHarness.exe `
  run artifacts/diff/sample40-iso.json --out artifacts/diff/sample40-arm60 `
  --arm-timing arm60 --no-images --resume
```

`sample40-iso.json` is the local sample40 manifest with each `disc`/`iso` pointing at the
staged ISO under `artifacts/diff/work/discs`; it is not committed because the paths are
machine-specific. The staged ISO is the data-sector image used by the reference core, so
CD-DA and subchannel behavior are outside this boot sample. The Opera captures are reused
by `--resume`, so the second run differs only in the 5DO ARM mode.

### 1.1b CLIO timer scheduler differential (2026-10-31)

The CORE-02 option was checked on the 3,000-frame boot with the same `panafz1.bin`,
fresh NVRAM, and disc files. The FreeDO-compatible default is unchanged; the Opera
per-slot scheduler changes when timer FIQs fire, so the guest reaches a different
instruction boundary at 3,000 frames.

| Title | Mode | Final PC | Frame hash | Instructions | Cycles/frame |
|---|---|---|---|---:|---:|
| Lemmings | `--clio-timers freedo` | `0x0012B324` | `0x9C2E3236` | 194,135,650 | 208,356 |
| Lemmings | `--clio-timers opera` | `0x0012DA44` | `0x44EEA93D` | 192,399,552 | 208,343 |
| Gex | `--clio-timers freedo` | `0x001105C4` | `0x05F38B50` | 209,334,971 | 208,338 |
| Gex | `--clio-timers opera` | `0x00110524` | `0xA9DE7B03` | 209,116,136 | 208,335 |
| Road Rash | `--clio-timers freedo` | `0x000BA0F4` | `0x5E9EE515` | 171,049,511 | 208,342 |
| Road Rash | `--clio-timers opera` | `0x00098AF0` | `0x36359402` | 170,826,129 | 208,350 |

All six runs completed and rendered. This is a smoke differential, not the full 594-disc
report required to change the default. The Lemmings and Road Rash FreeDO hashes match
the section 1.1 keys, confirming that the new option did not alter the default path.

#### 1.1b1 40-title CLIO timer A/B (2026-11-04)

The 40-title sample (`benchmarks/diff/sample40.json`, 300 frames, one checkpoint,
accuracy timing, `--no-game-fixes`, `cdSpeed: unbounded`) was captured twice with the
same build and the same Opera reference captures. Only the CLIO mode changed: the
accuracy timing selects `OperaScheduler`; the second run used the new harness override
`--clio-timers freedo`, which is forwarded to every 5DO capture.

| CLIO mode | Matched | Diverged | Errors |
|---|---:|---:|---:|
| `OperaScheduler` | 17 | 23 | 0 |
| `FreeDoCompatible` | 17 | 23 | 0 |

The same 17 titles match in both modes, and all 40 final frame hashes are identical.
The mode changes the checkpoint PC for 37 of the 40 titles but not the rendered frame at
300 frames, so the CLIO scheduler alone neither closes nor regresses a title in this
boot sample. The accuracy baseline is 17/40 rather than the previously recorded 18/40
because the CEL pixel-accounting fix changed the 5DO accuracy hashes; the Opera
reference captures are unchanged. The mode stays opt-in pending the full 594-disc
3,000-frame run.

Timer ledger and trace evidence: a 300-frame Lemmings boot with `--clio-timers opera
--clio-timer-stats --clio-timer-trace` reports timer 0 (141,814 ticks, 2 reloads),
timer 3 (70,688 ticks, 55 stops and 55 FIQs), and timer 4 (37,600 ticks, 93 reloads).
The trace shows timer 14 reloading `0x3d` every ~12,400 ARM cycles at slack `0x150`:
one scan is 15 two-cycle slots plus the `(4 + 336)` M25M-tick gap, or 200 ARM cycles,
so 62 executions take 12,400 cycles. The same title with `--clio-timers freedo` reports
183,177 timer-0 and 95,104 timer-3 ticks. That is the expected FreeDO all-timer scan
rate: 25 MHz/64 = 390.6 kHz per timer, versus Opera's 195.3 kHz at the default slack of
64 (62.5 kHz once the guest writes the `0x150` slack used by this title).

### 1.1c CEL busy timing differential (2026-10-31)

The CORE-03 option was checked on the 3,000-frame boot with the same `panafz1.bin`,
fresh NVRAM, and disc files. The FreeDO-compatible default is unchanged. Opera's busy
model defers the CEL draw and keeps the status register busy, so titles that render
large CELs early reach a different instruction boundary at 3,000 frames.

| Title | Mode | Final PC | Frame hash | Instructions | Cycles/frame |
|---|---|---|---:|---:|---:|
| Lemmings | `--cel-timing freedo` | `0x0012B324` | `0x9C2E3236` | 194,135,650 | 208,356 |
| Lemmings | `--cel-timing opera` | `0x0012B324` | `0x9C2E3236` | 194,135,650 | 208,356 |
| Gex | `--cel-timing freedo` | `0x001105C4` | `0x05F38B50` | 209,334,971 | 208,338 |
| Gex | `--cel-timing opera` | `0x001105C4` | `0x05F38B50` | 209,334,971 | 208,338 |
| Road Rash | `--cel-timing freedo` | `0x000BA0F4` | `0x5E9EE515` | 171,049,511 | 208,342 |
| Road Rash | `--cel-timing opera` | `0x000B9E9C` | `0xA39F031F` | 170,868,164 | 208,338 |

All six runs completed and rendered. Lemmings and Gex are pixel-identical because their
early boot path does not poll CEL status; Road Rash diverges at its early CEL-heavy boot
frames, which is the expected effect of serializing CEL work. This is a smoke
differential, not the full 594-disc report required to change the default.

Four more CEL-heavy titles completed 3,000 frames with `--cel-timing opera`:

| Title | Final PC | Frame hash |
|---|---|---|
| Alone in the Dark | `0x000C4CB4` | `0x328ABCD3` |
| Space Ace | `0x00076458` | `0xD666228E` |
| Wolfenstein 3D | `0x000320D8` | `0x9A3B5131` |
| Total Eclipse | `0x000C9870` | `0xAD0C92D2` |

Lemmings and Road Rash also completed 12,000 frames with the Opera model
(`0xCE7E7A74` and `0xAEE9963B` respectively), so the deferred draw and busy deadline do
not stall those boot paths.

#### 1.1c1 CEL busy work accounting (2026-11-04)

The 2026-10-31 runs used a work ledger that missed the 320x240 literal-line and
packed-repeat rasterizer paths: those paths wrote through `CelMemory.WriteHalfword`
without calling `CelEngine.AddPixels`, while the high-resolution paths went through
`WritePixel` and were counted. Opera counts every `process_pixel` call and its direct
`TexelDraw_Line` writes, so the busy deadline was too short for those lists.

After the fix, a 3,000-frame Road Rash boot with `--cel-timing opera --cel-trace` reports
five full-screen lists as `cels=1 pixels=76800 busy=106730` (two of them) and
`cels=2 pixels=153600 busy=213461`; the literal-line lists previously reported zero
pixels. The FreeDO path still produces the remembered golden frame hash `0x5E9EE515`
(PC `0x000BA0F0` on this fresh-NVRAM run; instruction totals vary with the initial NVRAM
bytes, so the frame hash is the regression key). The Opera path is now:

| Title | Mode | Final PC | Frame hash | Instructions |
|---|---|---|---:|---:|
| Road Rash | `--cel-timing opera` | `0x000B9D54` | `0x9512219E` | 170,818,687 |
| Lemmings | `--cel-timing opera` | `0x0012B324` | `0x9C2E3236` | 194,135,071 |
| Gex | `--cel-timing opera` | `0x001105C4` | `0x05F38B50` | 209,334,014 |

Road Rash also completed 12,000 frames in both modes (PC `0x00020640` for each):
FreeDO retained `0x2D05A53C` and Opera produced `0x81BDF30F`, so the longer busy
periods do not stall the boot. Lemmings and Gex do not poll CEL status in their early
boot, so they remain pixel-identical to the FreeDO path. The 300-frame accuracy-profile
smoke still matches the reference (`0x110E7DC5` on both engines). The work-accounting
change is covered by
`PackedLine_CountsDrawnPixelsForOperaBusy`,
`PackedRepeatLine_CountsEveryRetainedPixelForOperaBusy`, and
`LiteralLine_CountsDrawnPixelsForOperaBusy`.

A six-title, 3,000-frame, accuracy-profile differential on 2026-11-04 completed both
engines with no capture errors; all six still diverged at the final checkpoint. The
accounting fix changes 5DO's CEL timing but does not by itself close the remaining
scheduling/render gap, so the Opera busy mode stays opt-in.

| Title | 5DO frame hash | Opera frame hash |
|---|---|---|
| Road Rash | `0xACFEC90C` | `0x3F570FC0` |
| Gex | `0xD92DBD3C` | `0xBED174BD` |
| AutoBahn Tokio | `0x04C4738C` | `0x32A050A8` |
| Johnny Bazookatone | `0x5796BF92` | `0xA29AD2D1` |
| Primal Rage | `0xCD9812F9` | `0x8E116314` |
| DinoPark Tycoon | `0x266F986F` | `0xB45E532B` |

### 1.1d CD-ROM cycle timing differential (2026-10-31)

The CORE-04 option was checked with `panafz1.bin`, fresh NVRAM, and the same discs.
The FreeDO-compatible default is unchanged. The Opera cycle model schedules each
2048-byte data sector at the stock 2x drive speed (81,246 ARM cycles at 12.5 MHz
after Opera's 167 us overhead compensation), holds the data poll clear until the
sector is ready, and publishes the read-data status after the transfer is drained.
The XBUS CD FIQ is raised when the delayed data or status becomes ready.

| Title | Frames | Mode | Final PC | Frame hash | Observation |
|---|---|---:|---|---|---|
| Lemmings | 3,000 | `--cd-timing freedo` | `0x0012B324` | `0x9C2E3236` | unchanged baseline |
| Lemmings | 3,000 | `--cd-timing opera` | `0x00059710` | `0xB1CE635A` | still loading; expected slower CD |
| Lemmings | 12,000 | `--cd-timing freedo` | `0x00128490` | `0xCE7E7A74` | title/menu |
| Lemmings | 12,000 | `--cd-timing opera` | `0x0012918C` | `0x110E7DC5` | boot reaches the intro later |
| Lemmings | 24,000 | `--cd-timing opera` | `0x0012DE58` | `0x9D4DBD37` | intro animation rendered |
| Road Rash | 12,000 | `--cd-timing freedo` | `0x00020640` | `0x2D05A53C` | intro credits |
| Road Rash | 12,000 | `--cd-timing opera` | `0x00020640` | `0x37D5CCFE` | intro credits at a different FMV point |
| Gex | 12,000 | `--cd-timing freedo` | `0x0008D3BC` | `0x9B1F45AE` | boot/menu |
| Gex | 12,000 | `--cd-timing opera` | `0x000820F8` | `0x259870E0` | boot/menu, later CD phase |

All nine runs completed and rendered. The mode is intentionally slower than the
immediate FreeDO path because it models the real 2x drive; the important result is
that the boot, OS, and FMV paths continue rather than stalling. This is a
three-title smoke differential, not the full 594-disc report required to change the
default. The five-title 3,000-frame default regression keys are unchanged from
section 1.1 (Alone `0x05225F76`, Lemmings `0x9C2E3236`, Road Rash `0x5E9EE515`,
Space Ace `0xD666228E`, Wolfenstein `0x9A3B5131`), confirming that the new option did
not alter the FreeDO path.

At 10,000 frames with input and a fresh NVRAM (pre-transposition-fix):
 
| Title | Final PC | Frame hash | Observation |
|---|---|---|---|
| Alone in the Dark | `0x0004B6B4` | `0x67FD3C6F` | In-game room/inventory scene |
| Wolfenstein 3D | `0x0001F014` | `0xA5A33C4D` | Gameplay (FLOOR 1-1) |
 
These two hashes are retained for historical comparison; the current first-pass
numbers are in section 1.2.

### 1.1e CD speed and timing-profile differential (2026-10-31)

The SYS-09 speed option was checked with `panafz1.bin`, fresh NVRAM, and 3,000 frames.
The FreeDO path is independent of `--cd-speed`: Lemmings with `freedo`/`X2`, `freedo`/`X1`,
and `freedo`/`Unbounded` all end at `PC 0x0012B324`, hash `0x9C2E3236`, matching section
1.1. The cycle-based path changes with the speed setting, and every run completed and
rendered:

| Title | Speed | Final PC | Frame hash | CD poll |
|---|---|---:|---|---:|
| Lemmings | `1x` | `0x0012B1C0` | `0x50A882FC` | `0x4B` |
| Lemmings | `2x` | `0x00059710` | `0xB1CE635A` | `0x49` |
| Lemmings | `4x` | `0x00012A08` | `0xB5A493B9` | `0x4B` |
| Lemmings | `8x` | `0x0012DE7C` | `0x6D9321A4` | `0x49` |
| Lemmings | `32x` | `0x0012A308` | `0x1FCCAB07` | `0x49` |
| Lemmings | `unbounded` | `0x0012B42C` | `0x1F4E236C` | `0x49` |
| Gex | `1x` | `0x00013F7C` | `0xB87FA1D5` | `0x0F` |
| Gex | `2x` | `0x0010FD60` | `0x496B0DFE` | `0x0F` |
| Gex | `4x` | `0x0002A7D4` | `0x2BF57DC4` | `0x0D` |
| Gex | `8x` | `0x0000E19C` | `0xCF03CA3B` | `0x0C` |
| Gex | `unbounded` | `0x0010F908` | `0x05F38B50` | `0x0C` |
| Road Rash | `1x` | `0x000B9D08` | `0x8733E5EB` | `0x0F` |
| Road Rash | `2x` | `0x0001276C` | `0x6F93310D` | `0x0C` |
| Road Rash | `4x` | `0x000B9D80` | `0xB2B1325E` | `0x0F` |
| Road Rash | `8x` | `0x000BA0E0` | `0xA64C80AC` | `0x48` |
| Road Rash | `unbounded` | `0x000B9C40` | `0x7EBB3876` | `0x48` |

The CD poll column is diagnostic only; the `0x40` media-access pulse is expected on the
idle READ_ID paths. This is a three-title smoke differential, not the full-collection
report required to change the default timing model. The `--profile accuracy` path was
also smoke-tested through the CLI: it reports `profile: Accuracy`, `armTiming:
Arm60Datasheet`, `clioTimers: OperaScheduler`, `celTiming: OperaBusy`,
`cdromTiming: OperaCycleBased`, and `cdSpeed: X2`; the 3,000-frame Lemmings run reaches
`PC 0x000109AC`, hash `0xF303CBB4`. An explicit `--arm-timing freedo` override reports
`profile: Custom` and the FreeDO timing value. The individual option tests and
state-mismatch tests are in `tests/FiveDo.Tests`.

### 1.1f BIOS manager and auto-selection (2026-10-31)

`bios scan bios` finds 8 primary BIOS images, 2 secondary images (the FZ-1 Kanji font
and the 512 KB arcade support ROM), and 0 errors. The common Panasonic FZ-1/FZ-10/
FZ-10E/FZ-10JA, GoldStar, Sanyo, patched arcade, Kanji font, and arcade support hashes
are recognized by MD5; unknown images are classified from the file name and marked
unverified.

The five-title 3,000-frame boot corpus was rerun with `--bios-auto bios`, a fresh
NVRAM, and the Release build. Automatic selection chose the FZ-10 for these US titles;
the hashes differ from the FZ-1 section 1.1 keys because the BIOS image differs, but
every run completed and the final frame was non-black.

| Title | Selected BIOS | Final PC | Frame hash |
|---|---|---|---|
| Alone in the Dark (USA) | Panasonic FZ-10 | `0x00021BEC` | `0x175B8FE4` |
| Lemmings (USA) | Panasonic FZ-10 | `0x0012DA2C` | `0x0C5B2F8E` |
| Road Rash (USA) | Panasonic FZ-10 | `0x000BA13C` | `0x6D23530B` |
| Space Ace (USA) | Panasonic FZ-10 | `0x0007A160` | `0xF55471B4` |
| Wolfenstein 3D (USA) | Panasonic FZ-10 | `0x00018FAC` | `0x175B8FE4` |

Known-title requirements were checked at 12,000 frames. These are the BIOS choices the
BIOS-aware triage in `Compatibility.md` 13.2 identified; each final frame contained
rendered content.

| Title | Selected BIOS | Final PC | Frame hash |
|---|---|---|---|
| Powers Kingdom (Europe) | Panasonic FZ-10E (Anvil) | `0x00010F3C` | `0xD5F7AF94` |
| Slayer (USA) | Panasonic FZ-10 | `0x000EC8B8` | `0xA50A108B` |
| Slayer (Europe) | Panasonic FZ-1 | `0x00020640` | `0xAB8BC516` |
| Crime Patrol (USA) (Arcade CD-ROM) | Panasonic FZ-10 (patched) | `0x00070D20` | `0x76C2D1D1` |

This is smoke evidence, not the full-collection BIOS-aware sweep. The configured
`BiosPath` remains the fallback and is still used when `BiosFolder` is empty, so
existing settings keep their exact BIOS.

### 1.1g Per-game NVRAM smoke (2026-10-31)

Two titles were run at 3,000 frames with `panafz1.bin`, a fresh temporary NVRAM root,
`--nvram-mode per-game --nvram-version 1`, and `--audio null`. Each run created its own
32,768-byte image and left the other title untouched:

| Title | Final PC | Frame hash | NVRAM file |
|---|---|---|---|
| 3D Atlas (USA) | `0x000189C4` | `0x1187598D` | `83d70d9c6a4a525a6774ae22ddb1fa23.1.ram` |
| Lemmings (USA) | `0x0012B324` | `0x9C2E3236` | `0be38b22987b40b5d48f70a167656049.1.ram` |

Lemmings' hash matches section 1.1, confirming that per-game storage does not change
emulation. `nvram list --dir <root> --json` reported both images with the correct game
IDs, modes, versions, and lengths. The store and CLI tests cover shared-to-per-game
migration, version separation, corrupt-primary backup, and import/export/reset; see
`tests/FiveDo.Tests/Host/NvramLayoutTests.cs`, `NvramStoreTests.cs`, and
`tests/FiveDo.Tests/Cli/CliProcessTests.cs`.

The 30,000-frame Road Rash run after the CCB fix originally ended at
`PC 0x00016194` with frame hash `0xE2D08131` and rendered the race scene when run
without NVRAM. That result was produced before the arbitrary-CEL transposition fix;
the transposed CELs were corrupting the OS VRAM free list, so the "frozen race" was
actually a failed allocator. After the fix the same run reaches 60,000 frames with
`PC 0x006940C0`-class game code, DSP running, no `AllocMem` error, and a correct race
render. See section 1.2 for the new baselines.

Use the frame hash as the stable regression key and record the PC alongside the
commit. The pre-NVRAM 3,000-frame hashes were (`0x85EF87FF`, `0x932C7722`,
`0xEB31636F`, `0x2A9967FA`, `0x1A940707`); the pre-CCB hashes were
(`0x85EF87FF`, `0x932C7722`, `0xEB31636F`, `0x6AA8B441`, `0x1A940707`). The NVRAM
fix changed Wolfenstein, Alone, and Space Ace because their save-space checks now
see a valid volume; the CCB fix changed Space Ace's rendering. The 3,000-frame
hashes are **unchanged by the transposition and VDLP fixes** because those frames
are all boot/FMV screens.

`PC 0x205C4`/`0x205C8` is the Portfolio **idle loop**, not a halt: VDL and timer
interrupts continue to run and the boot log advances. Earlier baselines that
described this address as a "halt path" were misreading the idle loop.

### 1.1g Differential harness (2026-10-31)

The first automated 5DO-vs-OperaCore run uses
`tools/FiveDo.DiffHarness` and `benchmarks/diff/smoke.json`:

- Title: Lemmings (USA), `panafz1.bin`, 300 frames.
- 5DO: `--profile accuracy --cd-speed unbounded --no-game-fixes`,
  checkpoint 300, frame hash `0x110E7DC5`.
- OperaCore: same disc data (cached ISO), same BIOS, 300 frames,
  checkpoint 300, frame hash `0x110E7DC5`.
- Result: **Match**. 5DO ran 300 frames in 1.3 s; OperaCore ran in 5.1 s.
- The two engines also produced the same final frame hash at 300 frames but
  diverged at frames 100 and 200: Opera reached the Lemmings boot screen earlier.
  That is a real scheduling difference, not a renderer difference. The smoke
  manifest now checkpoints only the matched frame; the early-frame divergence is
  retained in the run history and will be triaged with CORE-01/02/04 evidence.

The five-title `benchmarks/diff/showcase.json` run (3000 frames per title) is the
next evidence set. It compares frame hashes only; the reference core seeds its PRNG
from wall-clock time, so audio hashes are recorded but not part of the pass/fail
gate. See [`DifferentialHarness.md`](DifferentialHarness.md) for the manifest,
staging rules, allowlist policy, and limitations.

**First showcase result (2026-10-31, 3,000 frames, checkpoint 3,000):**

| Title | 5DO | OperaCore | Result |
|---|---|---|---|
| Lemmings (USA) | `0x20C4E404` | `0xEBDB01CA` | Diverged |
| Gex (USA, Europe) | `0xC8A2B60F` | `0xBED174BD` | Diverged |
| Road Rash (USA) | `0x6D066B83` | `0x0528251F` | Diverged |
| Wolfenstein 3D (USA) | `0x175B8FE4` | `0x175B8FE4` | **Match** |
| Alone in the Dark (USA) | `0x175B8FE4` | `0x175B8FE4` | **Match** |

The two matches are exact pixel matches at the same frame. The three divergences
are at game-code PCs (`0x0012DE84`, `0x0011005C`, `0x000B9FAC`) with the same CD
status class, so they are candidates for the CORE-01/02/04 timing differences, not
a failure to load. The next pass adds `frameWindow: 2` diagnostics and checkpoint
images so the report can distinguish "same pixels one frame apart" from a real
pixel/state divergence.

**Strict PC gate (debug core, same captures):**

| Title | Video | PC delta (Opera - 5DO) |
|---|---|---:|
| Lemmings (USA) | Diverged | -11,076 |
| Gex (USA, Europe) | Diverged | 176 |
| Road Rash (USA) | Diverged | 284 |
| Wolfenstein 3D (USA) | **Match** | -184,696 |
| Alone in the Dark (USA) | **Match** | 739,184 |

With `--compare-pc`, every title is a divergence: Wolfenstein and Alone render
identical pixels at frame 3000 while executing completely different code paths.
This is the central lesson for CORE-16: a frame-hash match is necessary but not
sufficient. Use the video gate for renderer/CLUT regressions and the PC gate (with
the debug core) for instruction-stream timing.

**Checkpoint images (second pass, 2026-10-31):** the harness now writes
`f003000.png` for 5DO and `f003000.bmp` for Opera. The images confirm that the
divergences are state/animation differences, not palette or scaling bugs:

- Lemmings: the same intro bedroom scene, but the character's pose differs (6,160
  of 76,800 sampled pixels differ); the difference is stable across Opera frames
  2998-3000, so it is not a simple ±1/2-frame offset.
- Gex: a different camera/character pose in the same opening scene.
- The ±2-frame `frameWindow` did not find an exact hash match for either title,
  so the harness correctly reports `Diverged`, not `Offset`.

The next triage step is to compare the 5DO CEL/CD/CLIO traces at frame 3000 with
the Opera reference and determine whether the divergence starts in the CD load
handshake, CEL busy timing, or the ARM/timer scheduler.

### 1.1h SYS-15 input devices (2026-11-01)

Lemmings (USA), `panafz1.bin`, 300 frames:

| Configuration | Frame hash | PBUS packet (first frame) |
|---|---|---|
| Legacy all-joypad | `0x110E7DC5` (286,162,373) | `00480080000000000000000000800000` |
| `--pbus-format opera` | `0x110E7DC5` (286,162,373) | `8000FFFFFFFF...` |
| `--input-device 1=mouse` | `0x110E7DC5` (286,162,373) | `49000000FFFFFFFF...` |

The chain and legacy layouts render the same boot frame. Exact encoder tests cover
the joypad, flightstick (`01 7B 08` signature), mouse (`0x49`), lightgun (`0x4D`,
20-bit scan counter and `0x1F` hit count), arcade lightgun, Orbatak trackball (`0x49`),
and Orbatak buttons (`0xC0`), including `0xFF` padding and mixed-device port order.

Representative arcade titles, 3,000 frames, `panafz10-patched.bin`:

| Title | Device | Frame hash | PC | Image |
|---|---|---|---:|---|
| Crime Patrol (USA, Arcade CD-ROM) | `arcade-lightgun` | `0xFEC54535` (4,274,341,173) | `0x0008F9E0` | Non-black, differs from joypad |
| Crime Patrol (USA, Arcade CD-ROM) | joypad | `0x0430CFAD` (70,307,757) | `0x0008F744` | Reference |
| Mad Dog II (USA, Arcade CD-ROM) | `arcade-lightgun` | `0xC5F4A77C` (3,321,145,212) | `0x00090554` | Non-black |
| Orbatak (USA, Arcade CD-ROM) | `orbatak-trackball` | `0x9BCA1E9E` (2,613,714,590) | `0x000A7428` | Non-black, differs from joypad |
| Orbatak (USA, Arcade CD-ROM) | joypad | `0x322D23AB` (841,819,051) | `0x00083570` | Reference |
| Shootout at Old Tucson (USA, RE3) | `arcade-lightgun` | `0x9F199B5A` (2,669,255,514) | `0x00020600` | Non-black |

The different hashes and PCs between the joypad and peripheral runs show that the
games detect the selected device. These are boot/title checks, not scripted
playthroughs; calibration and gameplay input remain.

**Optional debug-core fields (2026-10-31):** a locally built OperaCore with the
read-only `sg_debug_*` exports records the reference PC, ARM state hash, and CD
FIFO status. On the Lemmings 300-frame smoke the frame hash matches while the PC
delta is 4 bytes (`0x000205F8` vs `0x000205FC`). At frame 3000 the delta is
`0x2B44` (11,076 bytes): 5DO `0x0012DE84`, Opera `0x0012B340`. That is a real
instruction-stream divergence, not a renderer bug. The CD FIFO status/poll values
are reference-internal and are captured for comparison but are not the same
fields as 5DO's `DriveStatus`/`Poll`; do not compare them directly.

**Opera parity batch 1 (2026-10-31):** the first source-level parity batch
(VDLP next/force-line, ARM immediate rotate carry, DSP CPU FIFO, MADAM
span/MARIA/BPP0/SKIPX/blue-LSB/REGCTL/PIXC, CLIO FIFO) was validated with the
full unit suite and the differential harness:

- `dotnet test 5DO.sln`: **1,140 passed**, 0 failed.
- Smoke: Lemmings (USA), 300 frames, checkpoint 300: **PASS**, 1 match,
  0 diverged, 5DO `0x110E7DC5` = Opera `0x110E7DC5`.
- Showcase: 3,000 frames, checkpoint 3,000: unchanged from the pre-batch
  baseline; Wolfenstein and Alone still match, Lemmings/Gex/Road Rash still
  diverge, and the 5DO hashes are identical to the pre-batch values.
- VDLP save states are now version 3; v1 and v2 states migrate to the
  head/successor cursor model.

**OP-14 retirement (2026-10-31):** the automatic `GraphicsStepY` (Samurai
Shodown) and `BitTiming6` (Alone in the Dark) mappings were removed. The enum
values remain loadable for old states, but they are no-ops. The literal-CEL
path now always reads the actual source row.

- Samurai Shodown (USA/EU): frames 3,000/4,000/5,000/6,000 are identical with
  and without `GraphicsStepY`.
- Alone in the Dark (USA): with `BitTiming6` disabled, the credits use the
  actual row and no longer stretch vertically. A 9,000-frame harness probe
  still diverges from Opera for unrelated CD/timing reasons.
- DinoPark Tycoon (USA): the 3,000-frame image renders correctly with the
  generic XYPOSH/XYPOSL origin model and its existing `BitTiming3` scale fix.
- VDLP now keeps the retained head separate from the active successor cursor
  and processes a zero-persist successor on the same line. The Opera
  scanline-5 boundary is deferred until OP-SYS-05 aligns 5DO's visible start
  line (16) with Opera's (21); the line-0 cadence keeps Lemmings at
  `0x110E7DC5`.

**OP-SYS-02 CD poll/local reset (2026-10-31):** the accuracy timing mode now uses
Opera's poll semantics. `POLREMASK` (`0x08`) performs a local reset that clears the
command/transfer FIFOs and sector position; `POLRE` (`0x80`) is a write-one-to-clear
media-access latch; status/data/command access is gated during reset; eject reports
`READY` without the FreeDO phantom disc bits; and a loaded state with reset asserted
runs the same reset. CD-DA read-ahead and the READ_ID heuristic remain for SYS-01.

- `dotnet test 5DO.sln`: **1,143 passed**, 0 failed.
- Differential smoke (Lemmings, 300 frames): **PASS**, `0x110E7DC5`.
- Five-title showcase: unchanged; all 5DO hashes identical to the pre-batch baseline.

**OP-SYS-01 ROM overlay (2026-10-31):** the memory bus now starts with the BIOS
overlaid at address zero. Low reads return the active ROM bank; the first CPU write
to DRAM clears the overlay; VRAM writes do not; reset reasserts it; and memory state
version 2 saves/migrates the flag (v1 states load as post-boot). DIPIR latches,
access-abort rules, and XBUS media access remain.

- `dotnet test 5DO.sln`: **1,147 passed**, 0 failed.
- Differential smoke (Lemmings, 300 frames): **PASS**, `0x110E7DC5`.
- Five-title showcase: unchanged; all 5DO hashes identical to the pre-batch baseline.

**OP-SYS-01 DIPIR/XBUS (2026-10-31):** CLIO now has DIPIR1/DIPIR2 latches, the
before-reset conversion, the DIPIR FIQ, and XBUS access-abort rules. The XBUS
selected-device address is available to CLIO, Opera mode stops masking the poll
high nibble, and poll/command writes can latch media access when the CD reports
`POLRE`. The DIPIR/abort path is opt-in (`EmulatorTuning.OperaDipir`) because
enabling it before OP-SYS-03's soft-reset/clear-DIPIR path changes the Lemmings
boot; the default and accuracy profiles leave it off.

- `dotnet test 5DO.sln`: **1,154 passed**, 0 failed.
- Differential smoke (Lemmings, 300 frames): **PASS**, `0x110E7DC5`.
- Five-title showcase: unchanged; all 5DO hashes identical to the pre-batch baseline.

**OP-SYS-03 CSTAT soft reset (2026-10-31):** CLIO now implements the CSTAT reset
bits, clear-on-zero bits, DIPIR-reset bit, and a soft-reset callback. The machine
handler performs an ARM soft reset (SPSR_svc/R14_svc preserved, PC=0, ROM overlay
reasserted), MADAM/DSP soft resets, and optional XBUS controller/DIPIR clearing. The
full path is opt-in (`EmulatorTuning.OperaSoftReset`) because enabling it before a
boot transcript changes the Lemmings path; the register and ARM semantics are covered
by unit tests.

- `dotnet test 5DO.sln`: **1,157 passed**, 0 failed.
- Differential smoke (Lemmings, 300 frames): **PASS**, `0x110E7DC5`.
- Five-title showcase: unchanged; all 5DO hashes identical to the pre-batch baseline.

**OP-SYS-06 PRNG split (2026-10-31):** CLIO now has its own splitmix32 generator for
`0x17F0` instead of borrowing the DSP LCG. The state is seeded from
`EmulatorTuning.RandomSeed` when provided, saved in CLIO state version 3, and migrated
from v1/v2. The DSP keeps its separate FreeDO-compatible LCG state.

- `dotnet test 5DO.sln`: **1,159 passed**, 0 failed.
- Differential smoke (Lemmings, 300 frames): **PASS**, `0x110E7DC5`.
- Five-title showcase: 2 matches (Wolfenstein, Alone); Gex's hash changed because it
  reads `0x17F0`, and its 3,000-frame image still shows a valid game scene. The other
  5DO hashes are unchanged.

**OP-SYS-10 CHD-zstd (2026-10-31):** CHDSharp 1.6.0 already supports Zstd
(`ChdCodec.Zstd`/`Cdzstd`) and ships `VendoredZSTD.dll`. Opening all 589 local CHDs
succeeded; they use CDLZMA/CDZLIB/CDFLAC, so no zstd fixture is present. No native
dependency or code change is required; add a zstd CHD fixture when one is available.

**40-title differential sample (2026-10-31):** `benchmarks/diff/sample40.json` runs
the first 40 titles from the full manifest at 300 frames with the accuracy profile,
no game fixes, unbounded CD speed, and no images. Result: **18 match, 22 diverged,
0 error**; every 5DO run completed. This is the first broad post-parity baseline.
The full 594-title collection remains runner-bound.

The next step is to capture a CLIO CSTAT/DIPIR boot transcript, compare the
`OperaDipir`/`OperaSoftReset` path against Opera, and then enable it in the accuracy
profile.

**Opera-parity title probes (2026-10-31):** 5DO completed 3,000 frames for
Samurai Shodown (USA/EU), DinoPark Tycoon, Alone in the Dark, Johnny Bazookatone,
AutoBahn Tokio, and Primal Rage with the accuracy profile. The stock OperaCore
crashed on Samurai Shodown (`0xC0000005`) inside the harness; the other probes
diverged at frame 3000, consistent with the existing PC/timing gap. A Johnny
Bazookatone checkpoint image shows the game scene without the issue #291
horizontal-line artifact.

### 1.1h Rewind and fast-forward (2026-11-01)

Rewind and fast-forward are host features and do not change emulation output. The
evidence is the unit/integration suite plus the state-equality test:

| Test | Result |
|---|---|
| `RewindBufferTests.RewindTo_ReplaysInputAndRestoresTheExactMachineState` | PASS: a 90-frame run rewound to frame 37 produces a byte-identical save state to a fresh control run to frame 37. |
| `RewindBufferTests.RewindTo_ClampsToTheOldestRetainedFrame` | PASS: targets before the oldest keyframe clamp to frame 0. |
| `RewindBufferTests.Capture_ResetsHistoryWhenTheFrameCounterJumps` | PASS: a timeline jump clears stale keyframes. |
| `RewindBufferTests.MemoryLimit_KeepsAtLeastOneKeyframe` | PASS: a one-byte cap retains one keyframe. |
| `CoreRunnerTests.Rewind_RestoresAnEarlierFrameAndUpdatesTheRunnerCounter` | PASS: the runner and machine frame counters agree after rewind. |
| `CoreRunnerTests.SpeedMultiplier_RunsEveryEmulatedFrameAndMutesAudio` | PASS: 4x runs every emulated frame, pushes no audio samples, and resets the audio queue. |
| `FrameSkipStateTests.SkipFrame_OnlyChangesThePresentedFrameBuffer` | PASS: 60 frames with three of four rendered produce identical CPU, memory, MADAM, CLIO, DSP, SPORT, VDLP, XBUS, CD, Quartz, and options sections; only the Machine frame section differs. |
| `GameDatabaseTests.AddMissingDefaultHotkeys_PreservesCustomBindings` | PASS: older profiles gain the `Rewind`/`FastForward` defaults without overwriting a custom save key. |
| `HotkeyRouterTests.Resolve_ReturnsEveryDefaultHotkey` | PASS: `R` and `Tab` resolve to `Rewind` and `FastForward`. |

Command:

```powershell
dotnet test 5DO.sln -c Release --filter "FullyQualifiedName~RewindBufferTests|FullyQualifiedName~CoreRunnerTests|FullyQualifiedName~FrameSkipStateTests|FullyQualifiedName~HotkeyRouterTests|FullyQualifiedName~GameDatabaseTests"
```

The default timing profile and golden boot hashes are unchanged because the core
machine is untouched; the rewind buffer only observes and restores complete states.
The Lemmings (USA) 300-frame CLI smoke still reports `0x110E7DC5`:

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run `
  artifacts/diff/work/discs/lemmings-usa-smoke/lemmings-usa-smoke.iso `
  --bios bios/panafz1.bin --frames 300 --json
```

### 1.1i Disc browser and disc info (2026-11-01)

The disc browser is a read-only host model; it does not start the machine. Unit tests
cover synthetic Opera images (tree order/depth, metadata totals, file/directory/all
extraction, name sanitization, a real ISO file, and missing images). A manual probe
against the local Lemmings CHD confirmed real CHD and database metadata:

| Field | Value |
|---|---|
| Source | `artifacts/chdmaker/lem.chd` |
| Format | CHD |
| Volume label | CD-ROM |
| Game ID | `0be38b22987b40b5d48f70a167656049` |
| Sectors | 206,126 |
| Contents | 461 files, 20 directories, 374,239,333 bytes |
| Database | Lemmings, US, Psygnosis, 1993 |
| Automatic fixes | None |
| Extraction | One selected file (181 bytes) written and removed |

Command:

```powershell
dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release --filter "FullyQualifiedName~DiscBrowserTests"
```

**2026-12-03 disc-browser corpus review (1.21.3).** The parser and browser were run
against the local 1,366-image CHD collection:

| Disc | Before | After |
|---|---|---|
| Onee-san to Issho! Kise Kae Paradise (Japan) | `has an invalid name` at byte 272596 (`02_mainMenu/100`) | 1,271 entries; extraction wrote 1,158 files / 530,910,406 bytes |
| 3DO Interactive Sampler CD 4 (USA) | `has an invalid name` at byte 271876404 (`hot/cold.cel`) | 4,168 entries |
| 3DO Magazine 06/09 | `has an invalid name` at byte 223540 | 901 and 4,168 entries |
| 3DO Game Guru & BladeForce hybrids | `no end-of-block marker` at LBA 4695 | 546 entries |
| The Little House (Japan) | `F.IS.602.cel` appears more than once | two entries; `F.IS.602 (2).cel` extraction |
| World Cup Golf (Europe) | `black_cell.cel` appears more than once | two entries |
| Doraemons demo (JP) | `m11621.cel` appears more than once | two entries |

A random 200-image sample opened through `DiscBrowser` with no parser or browser failure;
the only rejection was an audio-only CD (`LBA 0 is not a data track sector`), which is not
a 3DO data volume.

### 1.1j Multi-track, CD-DA, and volume (2026-11-01)

SYS-01/AUD-05 are covered by synthetic fixtures until a known CD-DA title is
validated:

- `CueSheet_ExposesMultiTrackTableOfContentsAndAudioSectors` builds one Mode 1 data
  track and one audio track, checks the logical start LBAs and native sector sizes,
  reads data through `ReadSector`, reads 2352-byte audio through `ReadTrackSector`, and
  verifies that an audio LBA has no 2048-byte user data.
- `ChdImage_ExposesAudioTracks` encodes the same layout to CHD and checks the CHD track
  table plus byte-swapped audio samples.
- `DiscInfoReportsEveryTrackAndTheLeadOut`, `ModeSetToDigitalAudioReadsRawAudioSectors`,
  `PlayAudioTrackMovesTheSubQPositionAndStopsAtTheEnd`, and
  `ModeSetRejectsAnOversizedBlock` cover the CD-ROM command path.
- `PlayAudioTrackMovesTheSubQPositionAndStopsAtTheEnd` also verifies the first CD-DA
  sample is decoded little-endian from the audio sector.
- `DiscTracks_ReportsAnIsoImage` also checks the `--json` track table.
- `CdAudioMixTests` verifies that a full-volume CD-DA stream changes the packed DSP
  output, that mute produces the same output as zero volume, and that volume/mute
  roundtrip through the CD save-state section.
- `AppSettingsStoreTests` covers FND-02 legacy migration, malformed-file backup,
  version roundtrip, invalid-value normalization, per-game profile roundtrip/apply, and
  `Inspect`/`Migrate`; the CLI tests cover `settings validate|migrate`.

The full suite is **1,381 tests** in Debug. A Release 10-disc smoke after the
track/TOC change (`tools/compat-sweep.ps1 -Limit 10 -Frames 3000`) reported
**10/10 Loadable/Rendered**, so the data-track path is unchanged. A real CD-DA title
and a 10-second DSP+CD-DA WAV capture are still required for SYS-01 completion.

### 1.1k Multi-disc playlist and live swap (2026-11-01)

SYS-02 coverage is synthetic and command-level:

- `DiscPlaylistTests` loads an extended M3U with relative paths and `#EXTINF` titles,
  checks wrapping next/previous selection, and rejects an entry-less playlist.
- `DiscPlaylist_ListsEntriesInOrder` checks the CLI text/JSON listing.
- `EjectAndInjectCycleTheVirtualTray` checks guest eject (`0x06`), inject (`0x07`), the
  Opera tray/disc/spin/ready bits, and the media-access poll.
- `Run_SwapsDiscsAtTheRequestedFrame` runs the CLI with `--swap-at 0 --swap-disc` and
  checks the swap log and successful result.
- A manual Release run also swapped from `Road Rash (USA).chd` to `Space Ace (USA).chd`
  at frame 0; the run completed and reported the new disc hash. A known multi-disc title
  roundtrip remains.

### 1.1l Portable mode (2026-11-01)

UX-15 coverage is path-resolution level:

- `PortablePathsTests` verifies that portable mode resolves to the application
  directory, non-portable mode resolves to `<LocalApplicationData>/5DO`, and an explicit
  `FIVEDO_DATA_DIR` override wins.
- A manual CLI run of `settings validate --portable --json` reported
  `<CLI output directory>/settings.json`, proving the flag is stripped before command
  dispatch and the default path follows the portable directory.
- Named profiles and a per-instance write lock remain.

### 1.1m Input display (2026-11-01)

UX-23 coverage is compile/status level:

- `CoreRunnerTests.Status_ReportsTheAudioDerivedTargetFrameRate` also asserts the new
  `SkippedFrames` and `Player1` fields are populated.
- `PbusDecoderTests` already cover the button formatting used by the overlay.
- The Avalonia overlay is build-validated. Lag detection counts frames without a PBUS
  DMA read (`CoreRunnerTests.LagFrames_...`, `MadamTests.PbusDma_...`), and the selected
  controller port is covered by `InputPlayer_RejectsPortsOutsideOneToSix`. A screenshot
  comparison remains optional future polish.

### 1.1n ODE eject and playlist editing (2026-11-01)

- `DiscPlaylistTests` covers create/add/remove/reorder/save with an extended-M3U
  roundtrip, empty-playlist rejection, and selection repair after removal.
- `CoreRunnerTests` proves a guest `0x06` raises `GuestDiscEjected` once when the tray
  opens and not again while it remains open; `CdromMultiTrackTests` verifies
  `TrayOpen`, `DiscPresent`, and the guest-eject counter across eject/inject.
- `SaveStateTests` saves and reloads after a disc swap and confirms the second disc's
  drive state and hash metadata survive.
- Manual headless evidence: an M3U for `D (USA, Europe)` disc 1/disc 2 was swapped at
  frame 300 in a 600-frame `run`; the disc hash changed to
  `a52a01c7b6d2c8740651ac952b291c0a`, 38.4 M instructions executed, and the run
  completed. This is a timed swap, not yet a game-requested swap.

### 1.1o PAL/NTSC region modes (2026-11-01)

- `VideoRegionTests` verifies NTSC/PAL1/PAL2 geometry and clocks, PAL Quartz wrapping,
  VDLP start-line mapping, 250,000-cycle PAL fields with 288 visible lines, PAL2 width,
  and the state region warning.
- `Battle Chess (Europe)` with `panafz10e-anvil.bin`: 600 frames, `region=Pal1`,
  `fieldRate=50`, `source=320x288`, frame hash `0x88883E88`. The captured PNG shows the
  3DO logo at the correct PAL size.
- `--bios-auto bios --region auto` selected `Panasonic FZ-10E (Anvil)` and PAL1.
- `FiveDoMachine.SetVideoRegion` switches NTSC/PAL1 between frames; `VideoRegionTests`
  verifies the 250,000-cycle PAL field and the return to the 208,333-cycle NTSC field.
- A 300-frame `--audio wav` run produced 264,609 samples = 6.0002 seconds at 44.1 kHz,
  confirming the 50 Hz audio/frame cadence.
- Full NTSC suite: 1,473 tests pass with no changed NTSC hashes.

### 1.1p Region overrides, instance lock, and CD transcripts (2026-11-01)

- `AppSettingsStoreTests.RegionOverrides_*` verifies that a per-game override wins over
  both the automatic and global region and persists through the settings file.
- `VideoRegionTests.StateSwitchesTheVideoRegionWhenTheStateDiffers` saves under PAL1,
  loads into an NTSC machine, and checks the switch, warning, 250,000-cycle field, and
  288-line output.
- `InstanceLockTests` acquires the lock twice, checks conflict ownership data, recovers
  after disposal, creates a missing directory, and reports an unwritable destination.
- `CdromTranscriptTests` covers command/status/poll capture, eject/inject, reset replay,
  and detach/clear. `CdromDeviceTests.UnsupportedCommandsPublishAnIllegalRequestStatus`
  checks the `0x17` READ ERROR payload, and `ResetCommandClearsTheTransfer...` restores
  the 2048-byte sector size after MODE SET.
- `PrefetchingDiscSourceTests.ReadTrackSector_CachesAndPrefetchesAudioSectors` proves a
  following audio sector comes from the native-sector cache without a second inner read.
- Manual evidence: `Battle Chess (Europe)` with `panafz10e-anvil.bin`, PAL1, 300 frames,
  `--cd-transcript artifacts/cd-transcript.txt` produced 393 entries. The first entries
  are READ_ID, READ_ERROR, MODE_SET, READ_DISC_INFO, READ_TOC, and READ_DATA; the frame
  hash `0x88883E88` is unchanged from the pre-transcript run.

### 1.1q Audio device and buffer latency (2026-11-01)

- `AudioBufferConfigurationTests` checks clamping at 1/20/100/500/10,000 ms, monotonic
  queue growth, and that a 100 ms target yields an 80-120 ms queued window.
- `AppSettingsStoreTests.AudioDeviceAndBuffer_RoundtripAndClamp` covers device-name
  trimming, buffer persistence, and 20/500 ms clamping.
- Manual evidence: `5do audio devices --json` listed
  `OpenAL Soft on Headphones (JBL DUET NC)` and
  `OpenAL Soft on PG34WQ15R2B (NVIDIA High Definition Audio)`. A 60-frame PAL
  Battle Chess run with `--audio openal --audio-buffer 20 --audio-device
  "OpenAL Soft on Headphones (JBL DUET NC)"` completed with `ok: true`, 52,921
  samples, and frame hash `0x88883E88`.

### 1.1r Diagnostics bundle (2026-11-01)

- `DiagnosticsBundleTests.Create_WritesScrubbedSettingsLogsAndManifest` builds a
  settings file and log containing the home path and account name, then verifies the
  zip entries, removed settings keys, placeholder scrubbing, and manifest fields.
- `Create_WorksWithoutOptionalEvidence` covers a minimal bundle.
- Manual evidence: `5do diagnostics bundle --out artifacts/diag-test.zip --json` wrote
  `environment.txt`, sanitized `settings.json`, five logs, and `manifest.json` with 22
  scrub replacements; the archive contained no `DiscPath` or raw user path.

### 1.1s Per-game input devices (2026-11-01)

- `AppSettingsStoreTests.InputDeviceOverrides_WinOverGlobalAndSurviveRoundtrip` checks
  override precedence, invalid-device normalization, settings roundtrip, and clearing the
  override back to the global list.
- `AutoInputDevices_SeedKnownLightgunAndTrackballTitles` verifies Crime Patrol and
  Orbatak seeding, idempotence, unknown titles, and the `AutoInputDevices` switch.
- The local `Crime Patrol (USA)` and `Orbatak (USA)` names match the prefix table; the
  auto override is written on first disc open and shown in the OSD.

### 1.1t Save-state format v3 (2026-11-01)

- `SaveState_WritesVersionThreeFeatureFlagsAndSectionTable` checks the v3 version, all
  twelve sections, and the Options/Machine entries.
- `LoadState_AcceptsVersionTwoStates` and `LoadState_AcceptsVersionOneStates` rewrite a
  v3 header as v2/v1 through `StateTestHelper.DowngradeToVersion` and confirm a
  deterministic load.
- `LoadState_UnknownSectionPolicyWarnsOrRejects` appends a declared unknown section and
  checks both `Warn` and `Reject`.
- `StateInspectorTests` covers v1, v2, and v3 headers, including the uncompressed v1
  path; `FrameSkipStateTests` still proves skip presentation changes only the Machine
  section.

### 1.1u State diff (2026-11-01)

- `StateDiffTests.Compare_IdenticalStatesReportsNoChanges` and
  `Compare_DifferentFramesReportsChangedSectionsAndOffsets` cover equal and diverging
  states, CPU hash/offset changes, and changed-section counts.
- `Compare_ReportsAnExtraSectionInOnlyOneState` appends a declared unknown section and
  checks the `only in b` shape.
- Manual evidence: Battle Chess (Europe) PAL1 states at frames 100 and 120 produced a
  CPU first difference at byte 4 (39 differing bytes) and a Memory first difference at
  byte 24,603 (4,184 differing bytes); both report format v3 and the same disc hash.

### 1.1v Screenshot gallery (2026-11-01)

- `ScreenshotLibraryTests.Parse_ReadsGameStampFrameAndNativeSuffix` covers a normal and
  native companion name.
- `List_SortsNewestFirstAndKeepsUnparsedNames` verifies metadata ordering and fallback for
  a manually named PNG.
- `Delete_RemovesTheFileAndListHandlesMissingDirectories` covers delete and an absent
  directory.
- The gallery itself is build-validated; thumbnail decoding uses
  `Bitmap.DecodeToWidth` and unreadable PNGs fall back to a blank tile.

### 1.1w GIF recording (2026-11-01)

- `GifRecorderTests` covers GIF89a header/trailer, 60-to-30 frame decimation, target-rate
  clamping, frame limits, size-change skipping, and an empty GIF.
- Manual evidence: a 40-frame PAL Battle Chess run with
  `--record-gif artifacts/test-recording.gif --record-fps 25` produced 20 frames at
  320x288. Pillow loaded every frame and the extracted pixel at (160,120) was a valid
  RGB color.
- The encoder uses a 3-3-2 global palette and a NETSCAPE2.0 loop extension; LZW output
  was validated against Pillow after the code-size transition was corrected.

### 1.1x Desktop WAV recording (2026-11-01)

- `TeeAudioSinkTests` verifies sample forwarding to both destinations, reset forwarding,
  and null-destination safety.
- The desktop path reuses `WavAudioSink`, whose WAV header/data are already covered by
  `AudioAnalyzerTests` and `AudioPipelineTests`.
- Manual smoke: start **File > Record Audio...**, run a game, stop, and analyze the WAV
  with `5do audio analyze` (same writer and sample clock as the CLI path).

### 1.1y Per-game profile editor (2026-11-01)

- `GameProfileJson_RoundtripsAndNormalizes` covers export/import and clamping of invalid
  clock/volume values.
- `CreateEffectiveForGame_AppliesProfileWithoutChangingLiveSettings` verifies the
  machine-construction copy and that global settings are untouched.
- `Run_GameProfileOption_AppliesTimingAndRegion` runs the CLI with a PAL1/Arm60/X8/1.5x
  profile and checks `region`, `armTiming`, `clioTimers`, `cdSpeed`, and `cpuClock` in
  `--json`.
- The desktop editor is build-validated; its Save/Import/Export paths use the same
  `GameProfileJson` and settings APIs.

### 1.1z Parser fuzzing (2026-11-01)

- `ParserFuzzTests.StateLoader_MutatedStatesFailWithTypedErrors` performs 80 seeded
  mutations and accepts only `InvalidStateException` (or a successful benign load).
- `IsoAndChdOpeners_RejectRandomHeadersWithoutCrashing` feeds 20 random 8 KB images to
  each container opener.
- `CueParser_MutatedTextNeverEscapesTypedErrors` mutates a valid CUE 80 times and
  requires successful parses to expose a non-negative sector count.
- The suite runs in normal `dotnet test` (~8 s) and is deterministic.

### 1.1aa Movie frame editor and real-state determinism (2026-11-01)

- `MovieEditorTests` covers per-button edits, six-controller replacement, insert/remove
  ordering and header counts, completion-evidence clearing, and range checks.
- Real save-state determinism after format v3: Battle Chess (Europe) PAL1 saved at frame
  300 with the disc attached and ran 300 more frames to hash `0x88883E88`, matching the
  uninterrupted 600-frame run. Gex saved at frame 300 and continued to `0x945B9A20`,
  also matching.
- The movie editor window is build-validated; its Load/Save path uses `MovieFile`, whose
  container roundtrip is covered by `MovieFileTests`.

### 1.1ab Game metadata editor (2026-11-01)

- `MetadataStore_UpsertReplacesByGameIdOrPathAndRemoveClearsIt` verifies case-insensitive
  game-ID replacement, path-key replacement, combined record coalescing, removal, and a
  second remove returning false.
- The editor window is build-validated; it uses the same catalog lookup and store calls.

### 1.1ac Profile selector (2026-11-01)

- `PortablePathsTests.DefaultProfile_IsStoredAndClearedInTheBaseDirectory` covers the
  normalized `default-profile.txt` roundtrip and removal.
- The Settings > Paths controls are build-validated; they use `AppSettingsStore` for
  create/import/export and `PortablePaths.SetDefaultProfile` for the next-launch choice.
- Existing portable, explicit-override, named-profile, and lock tests remain green.

### 1.1ad Disc integrity verifier (2026-11-01)

- `DiscVerifierTests` covers a clean disc and a stable hash, a mid-disc read failure that
  continues to the end, and a tracked data/audio disc using native sector sizes.
- Manual evidence: `disc verify` on Battle Chess (Europe) read 143,810/143,810 sectors,
  338,241,120 bytes, hash `0x9147e756840bc269`, with no errors.

### 1.1ae Extended-boot compatibility retry (2026-11-01)

- `tools/compat-sweep.ps1` gained `-Files` (explicit disc paths) and `-RetryFrames`
  (rerun a blank row at a deeper frame count and keep the rendered result).
- The 18 non-rendered rows from the 3,000-frame sweep were rerun:
  - All five former `Not Loadable` rows (`Crime Patrol`, `Mad Dog II`, Mirai Shounen
    Conan, `Orbatak`, `Shootout at Old Tucson RE3`) complete and render at 20,000 frames
    with `panafz10`.
  - Ishida Yoshio Kudan no Igo Seiha, both Konpeki no Kantai discs, all three Myst discs,
    Olympic Summer Games, and all three Slayer discs render at 20,000 frames.
  - Powers Kingdom (Europe) renders its live-action intro at 65,000 frames with
    `panafz10e-anvil` (3,404 colors, 86,442 non-black pixels).
  - WorldCup Super Stadium renders its "Story of the World Cup" screen with
    `panafz10j` plus the FZ-10JA Kanji font ROM as BIOS2 (2,425 colors at 20,000 frames).
  - Crash 'n Burn (Japan) remains black or on the Anvil boot screen at 65,000 frames
    with every local BIOS/font pairing.
- `BiosLibrary` now recognizes 1 MB Kanji font images by their 3DO volume-header
  signature and classifies them as secondary ROMs; the FZ-1J, FZ-1J (no RSA), FZ-10J,
  and FZ-1J Kanji font hashes are catalogued, and secondary selection prefers the
  matching FZ-1/FZ-10 family.
- Final loadability table: 594 discs, **593 Loadable/Rendered**, **1 Loadable/No video**
  (known boot failure), **0 Not Loadable**. Evidence is in `artifacts/compat-20k-10/`,
  `artifacts/compat-known/`, and the merged `artifacts/compat-full/summary-merged.csv`.
- No emulator regression: the full suite remains **1,473 tests**, build 0 warnings/0
  errors, format clean, inspectcode 0 results.

### 1.1af Overscan crop (2026-11-01)

- `CoreTypesTests.VdlFrame_CopyCroppedFromShiftsPixelsAndMetadata` verifies the pixel
  shift, palette/background/output-control/DMA metadata, and bounds checks.
- `AppSettingsStoreTests.Overscan_RoundtripsAndClamps` covers persistence and the
  0/32 px clamp.
- The desktop path applies the crop before OpenGL/Vulkan/software presentation and in
  `SaveNativeScreenshot`; it is presentation-only, so frame hashes and save states do
  not change. The full suite is **1,473 tests**.

### 1.1ai Screenshot gallery filters, compare, export, and sidecars (2026-11-02)

- `ScreenshotLibraryTests.List_FiltersByGameAndCaptureTime` covers case-insensitive
  game text, inclusive time bounds, native companions, and distinct game names.
- `ScreenshotLibraryTests.Export_CopiesToADestinationDirectory` covers directory
  creation, content copy, and a missing source.
- `ScreenshotMetadataTests` covers capture/save/load of renderer, filter, aspect,
  region, high-resolution, crop, border, profile, and CPU-clock fields; native-companion
  fallback; invalid JSON; and missing sidecars.
- The frontend `--smoke-test` constructs the updated gallery and the new compare window.
  **1,533 tests pass.**

### 1.1ah Per-edge overscan and void border (2026-11-02)

- `CropInsetsTests` covers uniform clamping, the 16-pixel visible-size rule, legacy
  `OverscanPixels` fallback, per-edge precedence, `SetOverscan` clearing the legacy
  value, and `#RRGGBB`/`#AARRGGBB` validation.
- `AppSettingsStoreTests.PerEdgeOverscanAndVoidBorder_RoundtripAndClamp` verifies the
  four edges, border 0-64 clamp, invalid-color fallback, and persistence.
- `AppSettingsStoreTests.GameProfile_FromSettingsCapturesPerGameOverrides` and
  `CreateEffectiveForGame_AppliesProfileWithoutChangingLiveSettings` verify per-game
  crop capture/application and live-settings isolation.
- The frontend `--smoke-test` constructs the updated Settings window. The crop is
  presentation-only; `CoreTypesTests.VdlFrame_CopyCroppedFromShiftsPixelsAndMetadata`
  keeps the frame-copy contract covered. **1,529 tests pass.**

### 1.1ag 4DO/Opera fix parity (2026-11-01)

- [`FixParity.md`](FixParity.md) maps every 4DO `FIX_BIT_*`: timing 1/2/3/5 are active;
  timing-6 (Alone in the Dark) and GraphicsStepY (Samurai Shodown) are retired in favor
  of the generic CEL origin/literal-row model.
- Local 3,000-frame evidence: DinoPark changes its title scene with the scale-Y fix
  (`0xA1F3E800` vs `0xF2607174`); Microcosm (`0x4E6A4651`) and Super Street Fighter II
  Turbo (`0x1FFBE3FA`) are unchanged with/without their bits; forcing timing-6 on Alone
  in the Dark (`0x175B8FE4`) or GraphicsStepY on Samurai Shodown (`0x86C04E50`) is
  byte-identical.
- `GameCompatibilityTests` covers every mapped ID, case-insensitive/full-MD5 lookups,
  unknown IDs, collisions, and explicit overrides. **1,473 tests pass.**

### 1.1ah Redump DAT matching (2026-11-01)

- `DiscHealthTests` parses a synthetic Redump DAT, checks hash normalization, matches a
  single track by MD5, reports a changed track as a mismatch, and matches two tracks.
- `disc verify artifacts/dat-test.iso --dat artifacts/dat-test.dat --json` returned
  `knownDump: true`, game `DAT Test Game`, CRC-32 `013C6AE4`, MD5
  `3224F6D33D1FB002DEAE06DD6BEBA153`, SHA-1
  `4EA34675DFFF1D66C21EC9052B387A3C82AAF7BE`. A one-byte change produced
  `knownDump: false` and exit 1.
- The full suite is **1,473 tests**.

### 1.1ai Full per-game profile (2026-11-01)

- `AppSettingsStoreTests.GameProfileJson_RoundtripsAndNormalizes` now covers BIOS MD5,
  fix mask, filter, high-resolution, six input devices, and NVRAM mode/version, including
  invalid-value normalization.
- `GameProfile_FromSettingsCapturesPerGameOverrides` verifies the profile snapshot
  captures the current per-game BIOS/fix/filter/input overrides and NVRAM choices.
- `CreateEffectiveForGame_AppliesProfileWithoutChangingLiveSettings` verifies the
  effective BIOS/fix/filter/high-res/input/NVRAM values and that the live settings and
  shared override maps are untouched (the clone is deep for the maps).
- `Run_GameProfileOption_AppliesTimingAndRegion` now includes `FixMode` and
  `HighResolution`; the CLI reports `fixMode: 16` and a 576-line PAL high-res frame.
- The full suite is **1,473 tests**.

### 1.1aj Interrupt, DMA, and DSP telemetry (2026-11-02)

The CORE-05/06/07 increment was checked with the Debug CLI, `panafz1.bin`, fresh NVRAM,
`--frames 3000 --audio null`, and the disc named in each row.

| Title | Frame hash | FIQ requests | FIQ entries | Matched | Unmatched | Coalesced | Mean latency | Max latency | DSP instructions | DSP ticks | Peak/tick | Mean/tick |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Gex (USA, Europe) | `0x05F38B50` | 21,183 | 14,345 | 13,855 | 490 | 7,328 | 7,429.8 | 859,234 | 88,955,550 | 2,205,094 | 106 | 51.7 |

The Gex frame hash matches the 3,000-frame key recorded in section 1.1b. A second
3,000-frame Gex run with `--clio-trace artifacts/clio-gex.txt` recorded **4,714** XBUS
DMA transfers, each with a paired `clio dma` start and `clio dma-done` line; no
`clio dma-blocked` line appears on the default FreeDO path, as expected.

Lemmings (USA) also booted 3,000 frames to the documented `0x9C2E3236` frame hash with
27,845 FIQ requests / 27,764 entries and a 257,935-cycle maximum latency. These runs are
smoke evidence only: the latency distribution still needs an Opera-side timeline before
CORE-07 can be marked complete.

### 1.1ak Profile coverage in bench and selftest (2026-11-04)

The CORE-08 increment closes the remaining CLI surfaces. `5do selftest --json` now runs
the profile-detection, determinism, non-empty frame, state round-trip, and empty-warning
checks for every named profile. The run passed **15/15 checks** on the Debug build:

| Profile | Checks | State round-trip |
|---|---|---:|
| `compatible` | 5/5 | PASS |
| `accuracy` | 5/5 | PASS |
| `performance` | 5/5 | PASS |

`5do bench --frames 600 --profile <name> --json` reports the derived profile and timing
modes. The synthetic program produces the same final frame hash (`0x6CDFBDC5`) in all
three profiles; the deterministic counters differ as expected:

| Profile | Profile reported | ARM timing | Cycles/frame | Instructions | CPU clock |
|---|---|---|---:|---:|---:|
| `--profile compatible` | `Compatible` | `FreeDoCompatible` | 208,336 | 127,084,960 | 12.5 MHz |
| `--profile accuracy` | `Accuracy` | `Arm60Datasheet` | 208,336 | 127,084,960 | 12.5 MHz |
| `--profile performance` | `Performance` | `FreeDoCompatible` | 312,512 | 190,632,320 | 18.75 MHz |

The measured frames-per-second values are host- and build-dependent and are not a gate;
use a Release build with `benchmarks/FiveDo.Benchmarks` for comparative performance.
The accuracy profile does not change this synthetic program's instruction count because
it does not poll CLIO timers or CEL status; the timing model is nevertheless active and
reported. The profile override in the differential harness is covered by
`MergeOptions_ProfileOverrideWinsOverDefaultsAndTitle`, and the CLI round-trip by
`Bench_ProfileOptionReportsTiming` and `SelfTest_CoversEveryNamedProfile`.

#### 1.1ak1 40-title Compatible vs Accuracy profile A/B (2026-11-04)

The CORE-08 profile A/B used the same 40-title, 300-frame staged-ISO sample and cached
Opera captures as the ARM timing A/B. Only `--profile` changed:

| Profile | Matched | Diverged | Errors |
|---|---:|---:|---:|
| `compatible` | 17 | 23 | 0 |
| `accuracy` | 17 | 23 | 0 |

Every title had the same status in both runs, so the Accuracy profile neither closed nor
regressed a title in this boot sample. The 594-title, 3,000-frame A/B is still required
before the profile can become the default, so Accuracy remains opt-in.

### 1.2 Second pass: renderer-correct gameplay (2026-10-24)

All runs use the Release build, `panafz1.bin`, and a fresh NVRAM. The 3,000-frame
regression hashes are identical to section 1.1; the longer runs changed because the
transposition fix corrected the 3D CEL output.

| Title | Frames | Final PC | Frame hash | Observation |
|---|---:|---|---|---|
| Road Rash | 30,000 | `0x000681F0` | `0xEB0AD59C` | Race renders correctly; DSP running; no allocator error |
| Road Rash | 60,000 | `0x00095E84` | `0xBF01DF59` | Attract race/FMV loop still alive; DSP running |
| Road Rash (state, 1,200 frames) | 31,200 | `0x00096300` | `0x274021FE` | Control continuation of the 30k state |
| Wolfenstein 3D | 12,000 | `0x00074B6C` | `0xC97CA7A5` | FLOOR 1-1, SCORE 2800, ITEM 01 |
| Alone in the Dark | 16,000 | `0x0008C608` | `0x3D257B5C` | Upright character at the staircase |
| Lemmings | 18,000 | `0x000205F8` | `0x5625A4CD` | Title menu (Play/New Game) |
| Space Ace | 12,000 | `0x0007D114` | `0xEF99FED7` | Animated demo, no runaway |

The exact hashes should be re-read from the `--json` output rather than copied from
memory; the stable observations are:

- **Road Rash:** the 3DO controls are B accelerate, A brake, D-pad left/right
  steer, C attack, and P pause. From the live 26,000-frame state the attract race
  auto-drives and eventually reaches the WRECK FMV; holding B starts a player race
  from the GAME LOADING screen. A hard left around frame 31,000 clears the first
  oncoming taxi. `--autopilot road` holds B and follows the gray road centre, but
  it does not yet avoid traffic or recover from a wreck. The race is visually
  correct and matches the Opera attract-mode road/rider composition.
- **Wolfenstein:** from the 12,000-frame demo state, `A` opens the Select Previews
  menu; D-pad/A navigate to Select a Level and start a fresh game at FLOOR 1-1 with
  `SCORE 0000000`. A live 60-frame state saved after that (`0xC9989182`) roundtrips:
  two independent 120-frame continuations both end at `0x370158AC`, and a zero-frame
  load reproduces `0xC9989182` exactly.
- **Alone:** the 16,000-frame state has the character upright at the staircase. The
  control run walks through the room; the scripted D-pad/A run reaches the
  Begin/Resume main menu.
- **Lemmings:** the 18,000-frame state is the title screen. `Down` + `A` opens the
  passcode screen ("Enter the access code"). The keyboard is a 9-column grid with
  five visible columns; `A` types the selected letter, `B` confirms early, and ten
  letters auto-confirm. A 15-frame D-pad hold moves the selection one key. A wrong
  code shows "Incorrect" and returns to the title. The title's `A`/`P`/`X`/Left/Right
  do not leave the attract loop, even over 20,000 further frames. The remaining task
  is a deterministic path to a valid code such as `IJJLDNCCCN` (Fun 2).
- **Space Ace:** the demo renders animated FMV frames past 12,000 frames.
- **Wolfenstein fresh-game load (open issue):** starting a new game from the preview
  menu reaches a static level screen at 14,000 frames, but it is still there at
  54,000 frames. The CD trace shows one 24-sector read every ~33 frames (~87 KB/s)
  and revisits the 05:11-05:3b region. The attract-mode gameplay at 12,000 frames is
  unaffected. The Opera-style read-completion status and the 2X drive status bit were
  tried and reverted: they did not fix the load and changed the golden CD status.
- **Audio (600 frames from the live states):** Road Rash 44.1 kHz stereo, 10.03 s,
  peak 32768, RMS 9051/9146, 191 clipped samples; Wolfenstein 44.1 kHz stereo,
  10.02 s, peak 30743, RMS 5620/5457, no clipping. Both are ~737 samples/frame.

**Where this leaves us:** all five titles boot, render, and produce non-silent DSP
audio; four of them have been driven through menus and into gameplay. The remaining
gameplay milestone is a scripted race/level completion, plus the Lemmings passcode
confirm and an Alone movement/inventory script. See [`Status.md`](Status.md) and
[`ImplementationPlan.md`](ImplementationPlan.md).

### 1.3 Third pass: gameplay loop and high-resolution rendering (2026-10-24)

All runs use the Release build, `panafz1.bin`, and a fresh NVRAM.

**Wolfenstein 3D gameplay loop.** From `w3d-fix12k.state` (the 12,000-frame demo),
`w3d-play.txt` opens the preview menu and starts FLOOR 1-1 at 14,000 frames. From
that state, `w3d-walk.txt` walks, turns, and fires through 18,000 frames:

```
14,000 frames: PC 0x0007824C, hash 0x07586A88 (FLOOR 1-1, SCORE 0000000)
18,000 frames: PC 0x00074A04, hash 0xF568EBCA (corridor, guard, pistol)
19,200 frames: PC 0x0001186C, hash 0x74FBBF0C (after walk/turn/fire script)
```

The HUD, first-person view, guard sprite, and weapon render, and the player moves.
The exact values should be re-read from `--json`; the stable observations are the
FLOOR 1-1/score HUD and the visible movement.

Save/load at 18,000 frames:

- Live state saved at 18,000: frame hash `0xF568EBCA`.
- Zero-frame load: `0xF568EBCA` (pixel-identical).
- Two independent 120-frame continuations: both `PC 0x000782B8`, hash `0xF568EBCA`
  (the level is waiting for input; the static hash is expected).

Audio from the 18,000-frame gameplay state, 4,000 frames captured with
`--audio wav`: 66.86 s, 44.1 kHz stereo, peak 32767, RMS 2980, 18 clipped samples.

**Lemmings high-resolution title.** `--high-res` renders the frontend's 640x480
high-resolution mode:

```
Low-res  (18,100 frames): 320x240, PC 0x00012B48, hash 0x5CB3039D
High-res (18,100 frames): 640x480, PC 0x00012B48, hash 0xE79E18C5
```

The high-res capture shows all four title buttons (Play, New Game, Load, Options),
the complete logo, and the marquee; it matches the 640x480 reference screenshot. The
mode is opt-in because a 320x240 title should not silently switch its internal CEL
coordinates. The passcode screen is a 320-wide UI scaled 2x; its five visible keyboard
columns are the game's own window, not a framebuffer crop.

> The `0xE79E18C5` high-res hash above was recorded with the old FreeDO `RESSCALE`
> implementation (pre-2026-11-19). The current `--high-res` option is presentation-only
> and produces an exact 2x nearest upscale of the native frame; a sampled comparison at
> frame 18,100 reports 0 differing pixels. Use the native hash plus the 2x relationship
> as the current high-resolution oracle.

The five 3,000-frame low-res baseline hashes are unchanged:
`0xF4BDF79B`, `0x932C7722`, `0xEB31636F`, `0xA2B49CF0`, and `0xC21BB6A1`.

#### Diagnostic input and RAM patches (2026-10-24 late pass)

`--poke ADDR=HEX` writes bytes into machine RAM after the state loads. It is a
diagnostic for input/state investigations, not a game fix. Multiple patches are
separated by `;`.

```powershell
# Patch the Lemmings passcode scratch buffer and inspect the next frame
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Lemmings (USA).chd" --bios bios/panafz1.bin `
  --state-in artifacts/s2/lem-pass.state --frames 3 `
  --poke "0x96574=43414A4A4C444D424556" --frame-out artifacts/poke.png
```

`--autopilot road` is an experimental Road Rash driver. It holds B and steers
toward the gray road centre (target screen X 230). It follows the road through the
first section but does not avoid traffic or recover from a wreck yet.

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Road Rash (USA).chd" --bios bios/panafz1.bin `
  --state-in artifacts/s2/rr8-30k.state --frames 10000 `
  --autopilot road --capture-dir artifacts/rr-auto --capture-every 1000 `
  --progress 1000 --json
```

The autopilot/steering tests are in
`tests/FiveDo.Tests/Host/RoadRashAutopilotTests.cs`; the RAM-patch parser tests
are in `tests/FiveDo.Tests/Host/MemoryPatchTests.cs`.

### 1.4 Fourth pass: Lemmings Fun4 gameplay and a traffic-aware Road Rash driver (2026-10-24)

All runs use the Release build, `panafz1.bin`, and a fresh NVRAM. Tests are at
572 passing (563 + closing-side, sharp-bend, pacing, coast-floor, and
detector-upset cases); `dotnet format --verify-no-changes` is clean.

**Lemmings Fun4 gameplay loop.** The passcode screen is reachable from
`lem-new-end.state` (`Down` + `A`, see `lem-pass-open.txt`); the investigation
base `lem-pass.state` is at 21,200 frames (`PC 0x20628`, hash `0x4321A4A5`)
with selection on `M` and one `M` already typed by the opening `A` press.
`Right` held 10 frames moves `M` -> `N`:

```
21,200 frames: PC 0x20628, hash 0x4321A4A5 (passcode, selection M, typed M)
21,240 frames: PC 0x230A4, hash 0x73B0DEAD (selection N, typed M, preview N)
```

`lem-toN.txt` (`21200 Right` / `21210 None`) reproduces the second line and
saves `lem-pass-N.state`. The 10-letter entry buffer is ASCII but permuted
across RAM: display order maps to `0x96577, 0x96576, 0x96575, 0x96574,
0x9657B, 0x9657A, 0x96579, 0x96578, 0x9657F, 0x9657E`, with a `JC` prefix at
`0x96572-73`. `0x96576` is the blinking preview slot and is refreshed from the
current selection every frame, so it must already hold the code's 2nd letter
when `B` is pressed. From the `N`-selected state, poking the other nine bytes
of `HNLHCIOECW` (Fun 4, 3DO list) and pressing `B` is accepted:

```powershell
# From lem-pass-N.state (selection N): poke Fun4 (2nd letter N matches), confirm
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Lemmings (USA).chd" --bios bios/panafz1.bin `
  --state-in artifacts/s2/lem-pass-N.state --frames 400 `
  --poke "0x96574=48;0x96575=4C;0x96577=48;0x96578=45;0x96579=4F;0x9657A=49;0x9657B=43;0x9657E=57;0x9657F=43" `
  --input-script artifacts/s2/lem-code-HN.txt `
  --frame-out artifacts/s2/lem-fun4-gameplay.png `
  --state-out artifacts/s2/lem-fun4.state --json
```

`lem-code-HN.txt` presses `B` (confirm), `A` (briefing), `A` (start). The game
shows `Code for 1` / `Rating = Fun` (21,320 frames, `PC 0x12B74`, hash
`0xEA7E3E8D`), then the briefing (`Press Any Button`, 21,440 frames,
`PC 0x59DD4`, hash `0x64C5DEA5`), then gameplay (21,640 frames, `PC 0x83FEC`,
hash `0x18F38B4D`) with pillars, green ground, lemmings, and the skill HUD.

Save/load at 21,640 frames:

- Live state saved at 21,640: frame hash `0x18F38B4D`.
- Zero-frame load: `0x18F38B4D` (pixel-identical).
- Two independent 120-frame continuations: both `PC 0x83FD8`, hash `0x8D628FBD`
  (deterministic; the level animates without input).

Typing ten `M`s via `A` still auto-confirms and correctly reports `Incorrect`
(`MMMMMMMMMM` is not a valid code), proving the confirm path works with and
without pokes. A sequential poke at `0x96574` alone is NOT sufficient: the
validation reads the permuted slots, so a sequential poke renders scrambled
and reports `Incorrect`.

**Road Rash driver (v8).** `--autopilot road` now holds `B`, steers to the gray
road centre (target X 230) measured in the lower band (rows 190-214, so
building facades cannot outvote the asphalt), and adds: lookahead obstacle
steering (rows 120-150, steers to the clearer side when the centre is blocked),
wall avoidance (does not steer into a walled side when the other side is open),
emergency braking (`A`, no `B`) when the road ahead is fully blocked, coasting
(no throttle) through narrow walled canyons, and stuck recovery (stable
off-centre road for 300 frames steers toward the side with visibly more road
for 90 frames). Progress lines and `run --json` report `autopilotObstacle`
and `autopilotRecovery` alongside `autopilotLineX`/`autopilotSteering`.

Best run from `rr8-30k.state` (30,000 frames) with 10,000 autopilot frames ends
at 40,000 frames (`PC 0x12850`, hash `0x1B9CCE1D`). The driver visibly corrects
away from the first city wall (`obst=1` at 31,000 frames) and triggers stuck
recovery (`RECOVERY` at 33,000-34,000 and 37,000-39,000 frames), but the bike
still pins against a city wall around 34,000 frames (speed 0, lineX frozen at
~239, `RECOVERY` cycling without movement; sustained `B`+steer/`A` inputs from
the pinned state all converge to the same hash, i.e. the pin is terminal and
input has no effect once wedged). The 5.5-mile city race is therefore NOT
finished yet; the remaining work is earlier wall anticipation (the lower band
still locks onto sidewalks/shadows before the lookahead sees the wall) and/or a
track-specific racing line through the 32,000-34,000-frame city section.

#### Road Rash driver v9: the "pin" was the BUSTED screen (2026-10-25)

The terminal pin above is the race-over `BUSTED` screen, not a physics wedge.
From `rr-auto-v8.state` (40,000 frames), 400 frames with no input followed by
`B` produce the plainclothes-cop `BUSTED` screen (hash `0x7D470158`); the same
happens from `rr-v10full.state` and `rr-v17-40k.state` (`0x9F44FAA2`). No input
resumes a lost race, so the earlier input probes could only converge.

Driver v9, covered by tests (572 passing):

- Road pixels are capped at brightness 120 (was 150), so bright concrete
  sidewalks and plazas no longer count as asphalt in the lower band.
- A frame-to-frame `lineX` jump over 25 px is treated as a detector re-lock:
  the driver holds straight for 30 frames instead of chasing the false lock.
  The test is frame-to-frame, so a frozen line cannot latch the hold.
- Closing-side steering crosses away when the steering-side lookahead fraction
  is below 0.6 while the other side is above 0.8, coasting during the crossing.
- Sharp bends (centre below 0.35, one side above 0.8, the other below 0.4) are
  braked into while steering to the open side.
- Built-up sections duty-cycle the throttle 40/60 frames, but pacing, caution,
  and bend lift may never coast more than 20 consecutive frames; the throttle
  is forced back on because a stopped bike is caught and busted.
- Stuck recovery triggers after 150 stable off-centre frames (was 300), brakes
  30 frames, then re-applies throttle with the recovery steer.
- Progress lines add `la=<left>/<centre>/<right>` plus `PACE`/`UPSET`;
  `run --json` adds `autopilotPacing`, `autopilotUpset`, and
  `autopilotLookahead`.

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Road Rash (USA).chd" --bios bios\panafz1.bin `
  --state-in artifacts\s2\rr8-30k.state --frames 10000 --autopilot road `
  --progress 1000 --frame-out artifacts\s2\rr-v17-40k.png `
  --state-out artifacts\s2\rr-v17-40k.state --json
```

Best v9 run: 40,000 frames, `PC 0x000125E4`, hash `0xE44B073D`. The bike keeps
live road detection to about 36,500 frames (the v8 run lost it at ~34,000), then
leaves the road and the race is lost. Roundtrip: zero-frame load reproduces
`0xE44B073D`; two 120-frame autopilot continuations both end at
`PC 0x000125E4` / `0xE44B073D`; pressing a button advances to `BUSTED`
(`0x9F44FAA2`). The 5.5-mile city race is still NOT finished; the next work is
vision/control quality (lane tracking through bends, police/traffic avoidance),
not pin recovery.

### 1.4a Seventh pass: per-game fixes and shell features (2026-10-25)

`GameCompatibility` now applies the per-game fix mapping automatically. Alone in the
Dark (`9f7d72bccaacfc84f230c8d1a7189329`) runs with `FIX_BIT_TIMING_6` (`0x20`);
its 3,000-frame hash remains `0xF4BDF79B`, so the fix does not change the boot
screen. The other four corpus IDs have no 4DO fix bits. The CLI reports `gameId`
and `fixMode` in `run --json` and `info`, and accepts `--fix-mode 0xMASK` /
`--no-game-fixes`. The desktop shell gained the game library, settings dialog,
six-player binding capture, numbered save slots, PNG screenshots, and the FPS
overlay; 639 tests pass. The Input dialog edits all six players.

### 1.4b Eighth pass: renderer correctness and desktop validation (2026-10-25)

The five 3,000-frame low-res regression hashes are unchanged after the eighth-pass
renderer and desktop work:

| Title | Final PC | Frame hash |
|---|---|---|
| Alone in the Dark | `0x000C4CB4` | `0xF4BDF79B` |
| Lemmings | `0x0012B3C8` | `0x932C7722` |
| Road Rash | `0x000B9F84` | `0xEB31636F` |
| Space Ace | `0x00076418` | `0xA2B49CF0` |
| Wolfenstein 3D | `0x000699E8` | `0xC21BB6A1` |

Commands:

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "$env:FIVEDO_GAMES\Lemmings (USA).chd" --bios bios/panafz1.bin `
  --frames 3000 --json
```

Desktop renderer validation (Windows, OpenGL 4.0, 1500x978 output):

- Loaded `artifacts/s2/lem-fun4.state` through the shell, ran at 60 fps, and captured
  PNG screenshots through the OpenGL readback path.
- Sharp-bilinear and xBR screenshots show the Lemmings level with correct colors;
  before the palette fix the same frames appeared grayscale.
- The xBR screenshot is edge-smoothed and retains the game image. It is an opt-in
  filter and is not part of the regression hash.
- The in-app Logs window showed the renderer-ready and shell-start events; the first-run
  guide, save-slot thumbnail, and error-dialog paths were exercised manually.

The screenshots are local artifacts and are not committed. The 659-test suite covers
the gamepad mapper, log filter, shader source invariants, and slot thumbnails.

### 1.5 Fifth pass: Road Rash v10 reaches 91,000 live frames (2026-10-25)

All runs use the Release build, `panafz1.bin`, and the local artifacts under
`artifacts/s2`. Tests are at **578 passing** at the time of this pass (572 +
close-traffic, urgent-preemption, emergency-steer-hold, stopped/wreck restart,
moving-scene, and open-road restart cases); the current suite is 605.
`dotnet format --verify-no-changes` is clean. The five
3,000-frame low-res hashes are unchanged:

```
Alone 0xF4BDF79B  Lemmings 0x932C7722  Road Rash 0xEB31636F
Space Ace 0xA2B49CF0  Wolfenstein 0xC21BB6A1
```

**Driver v10 changes.** Dense captures at 33,800-34,000 showed the loss was close
traffic, not a wall: another racer filled the lookahead centre (0.43/0.07/0.17)
while every v9 escape rule required a 0.6-wide opening. v10 adds:

- Close-traffic coast/steer: centre < 0.2, one side in [0.3, 0.6), side
  difference > 0.2 -> steer into the gap and lift. No brake: a 25-frame full
  brake from speed 43 stopped the bike and got it busted.
- Urgent preemption only for close traffic; ordinary obstacle steering stays on
  the 16-frame decision interval. Applying every obstacle bias immediately
  oversteered into a taxi at ~32,000.
- Emergency-brake steer hold: with all lookahead fractions < 0.35, keep the last
  steer and brake instead of chasing a `LineX` jump into the tree at 33,890.
- Stopped/wreck restart: a signature over the left scenery (rows 96-156,
  x 20-140) and the speed readout stays still for 40 frames -> hold B with
  straight bars for 180 frames, then retrigger. The centre is excluded because
  the rider animation reset the first signature. Manual probes: B alone
  remounts (34,500 and 80,000 -> 52 mph); steering keeps the rider running.
  A cyclic right/left search was tried and drove the 83,000 run into BUSTED
  (`0x9F44FAA2`), so it was reverted.

**Best run chain** (states are local, gitignored artifacts):

```
rr8-30k.state (30,000)
  + 6,000  -> rr-v28-36000.state (36,000)
  + 44,000 -> rr-v34-80000.state (80,000, PC 0x00098004, hash 0xD3309E17)
  + 3,000  -> rr-v35-83000.state (83,000, PC 0x00091A70, hash 0x442D7D3D)
  + 8,000  -> rr-v36-91000.state (91,000, PC 0x00085F48, hash 0x02ABE78E)
```

The 30k->36k and 36k->80k segments used earlier v10 revisions (right-steer crash
restarts); the final throttle-only code was verified on 80k->83k and 83k->91k
and reproduces the 91,000 state exactly:

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run `
  "J:\Panasonic 3DO\Road Rash (USA).chd" --bios bios\panafz1.bin `
  --state-in artifacts\s2\rr-v35-83000.state --frames 8000 --autopilot road `
  --frame-out artifacts\s2\rr-v43-91000.png `
  --state-out artifacts\s2\rr-v43-91000.state --json
```

**Save/load at 91,000 frames:**

- Live state: `PC 0x00085F48`, hash `0x02ABE78E`, `cov=0.93`, `lineX=197.9`.
- Zero-frame load: `0x02ABE78E` (pixel-identical).
- Two independent 120-frame autopilot continuations: both `PC 0x000973EC`,
  hash `0x3F27B3D6`, `lineX=197.875`.

**Wait states fixed by the media-access pulse (ninth pass).**

- The ~42,000 and ~92,000/100,000 stops were a static, input-ignoring wait; the
  CD trace contained only READ_ID polls. The fix is in the CD device: two
  consecutive READ_ID commands with no intervening command and at least 50
  frames between them set the media-access bit (`0x40`) in the poll register.
  Portfolio uses that event to finish the post-race/post-load transition.
- From the 42,000 state, the fix advances to the `BUSTED` screen (~43,500); with
  A presses it reaches the race-select menu ("The City", "Sierra Nevada", "Napa
  Valley", "The Peninsula") and starts a new race.
- From the 100,000 state, the fix advances to `BUSTED` at ~102,000. From there,
  A pulses at 300-frame intervals pass the cutscenes and race select and start a
  new race at ~112,500.
- The five 3,000-frame corpus hashes are **unchanged** by the fix. The old 91k
  autopilot state/hash (`0x02ABE78E`) was a frozen presentation; the current
  chain reaches a rider-run/BUSTED transition at 91,000 (`PC 0x00093AF4`, hash
  `0x70E1ED8E`). Do not use the old hash as a regression key.
- The autopilot now pulses A during long-static, low-road-coverage, or CD-load
  states (`autopilotMenuAdvance` in `run --json`). This gets through the
  BUSTED/race-select flow, but it still needs work at the **new race start**:
  the bike can spawn at the right edge and stay there with the throttle held.
  That is a driving/start-line problem, not the CD wait.

**Telemetry.** Progress lines add `cov=<lower-band road fraction>` and
`RESTART`; `run --json` adds `autopilotRoadCoverage`,
`autopilotCrashRestart`, and `autopilotStaticFrames` alongside the v9 fields.
The ninth pass also reports `cdStatus` and `cdPoll` in `run --json`; a
READ_ID-only wait has `cdStatus=0xE1` and `cdPoll=0x0C`.

### 1.5a Ninth pass: per-title save-state, screenshot, and WAV evidence (2026-10-25)

All runs use `panafz1.bin` and the Release build. Each case loads a live state,
captures the zero-frame frame hash, runs 120 frames, and captures a PNG. The
states are local, gitignored artifacts under `artifacts/s2` and `artifacts/`.

| Title | State | Zero-frame PC/hash | 120-frame PC/hash |
|---|---|---|---|
| Wolfenstein 3D | `w3d_gameplay.state` (18,000) | `PC 0x00074A04`, `0xF568EBCA` | `PC 0x000782B8`, `0xF568EBCA` |
| Lemmings | `lem-fun4.state` (21,640) | `PC 0x00083FEC`, `0x18F38B4D` | `PC 0x00083FD8`, `0x8D628FBD` |
| Alone in the Dark | `alone-fix16k.state` (16,000) | `PC 0x0008C608`, `0x3D257B5C` | `PC 0x00095AC0`, `0x2ECCE988` |
| Road Rash | `rr-v36-91000.state` (91,000) | `PC 0x00085F48`, `0x02ABE78E` | `PC 0x000821E0`, `0x34BAD64C` |
| Space Ace | `sa-fix12k.state` (12,000) | `PC 0x0007D114`, `0xEF99FED7` | `PC 0x000284EC`, `0xA76D03E4` |

600-frame WAV captures from the same states:

| Title | Duration | Rate | Peak | RMS L/R | Clipped |
|---|---:|---|---:|---|---:|
| Wolfenstein 3D | 10.03 s | 44.1 kHz stereo | 18100 | 2112 / 2229 | 0 |
| Lemmings | 10.04 s | 44.1 kHz stereo | 22283 | 4510 / 4526 | 0 |
| Alone in the Dark | 10.06 s | 44.1 kHz stereo | 20617 | 1879 / 1926 | 0 |
| Road Rash | 10.03 s | 44.1 kHz stereo | 32768 | 9561 / 8787 | 378 |
| Space Ace | 10.04 s | 44.1 kHz stereo | 4096 | 1832 / 1832 | 0 |

Road Rash still clips in the first 10 s of the 91k state; the game mix is loud
there. Space Ace's capture is a mono signal duplicated to both channels. The
~737 samples/frame cadence in this table is the historical FreeDO 8.24 sample
clock; see 1.5a2 for the exact 44.1 kHz clock and new captures.

**Space Ace interactive path (new).** From `sa-fix12k.state`, `X` at 12,000
returns to the title/menu (`PC 0x0000E12C`, hash `0x596B6A81`), and `A` at
12,200 starts the interactive scene. 3,000 frames later the run is at 15,000
(`PC 0x000765F0`, hash `0x7E780D93`). The 15,000 state roundtrips: zero-frame
load `0x7E780D93`; two independent 120-frame continuations both
`PC 0x000284EC`, hash `0x70B16422`. A 600-frame WAV from the gameplay state is
10.04 s, peak 4096, RMS 1832.

**Alone in the Dark menu/intro.** From `alone-fix16k.state`, the sequence
`Up, Left, A, Down` reaches the `Begin a new game / Resume a saved game` menu
at 16,380 (`PC 0x000125E4`, hash `0x22631207`). `A` at 16,600 starts the
intro/character scene (`PC 0x00095A24` at 17,200, hash `0x9C607707`). The
intro then stays completely still and ignores every button, with only READ_ID
polling in the CD trace; it has the same wait signature as the Road Rash stops.

**Road Rash 42k wait.** A fresh run from `rr8-30k.state` reaches 42,000 with
`PC 0x0001048C`, hash `0xCBDF6DDB`, `lineX=177.8`, `cov=0.90`. Before the
media-access fix, `B`, `A`, `B+Left`, `B+Right`, `A+Left`, `A+Right`, and bare
D-pad inputs all left the frame hash unchanged and the CD trace contained only
READ_ID. See 1.5b: the media-access pulse now advances this screen to `BUSTED`
and the race-select/new-race flow.

### 1.5a2 Exact DSP sample clock and live-audio validation (2026-10-27)

The DSP sample clock now accumulates the actual ARM cycle delta, producing exactly
44,100 samples per emulated second. This removes the FreeDO 8.24 over-count that
made audio ~0.7% sharp and kept the live ring overfilled.

| Check | Before | After | Reference |
|---|---:|---:|---|
| Lemmings, 600-frame boot samples | 444,097 | 441,015 | Opera 441,441 at 59.94 Hz |
| Lemmings, 600-frame boot duration | 10.070 s | 10.000 s | Opera 10.010 s |
| Road Rash, 6,000-frame WAV samples | 4,429,529 | 4,410,188 | 100.0 s at 44.1 kHz |
| Road Rash, spectral peak in 10-20 s | 442.1 Hz | 442.1 Hz | Opera 442.1 Hz |

The old and new Road Rash WAVs have the same peak (29,951), RMS within 0.2%, and
identical spectral peaks; only the sample count/timebase changed. Alone and
Lemmings 3,000-frame screenshots are pixel-identical before/after; Road Rash and
Space Ace show adjacent FMV frames; Wolfenstein differs only in the star field.

The Lemmings Fun 4 D-pad script still reaches gameplay at 23,000 frames with the
exact clock (`PC 0x00083FE8`, hash `0x63C02DED`, TIME 4:57); the old pre-clock key
`0xB7846C2D` is historical. The in-game timer differs by a few seconds because the
audio clock changed the frame/FMV timing.

600-frame WAV captures from live states with the exact clock:

| Title | State | Duration | Samples | Peak | RMS | Clipped | Silent |
|---|---|---:|---:|---:|---:|---:|---:|
| Wolfenstein 3D | `w3d_gameplay.state` (18,000) | 10.000 s | 441,020 | 18,100 | 2,168 | 0 | 8 |
| Lemmings | `lem-dpad-gameplay.state` (23,000) | 10.000 s | 441,020 | 8,192 | 1,661 | 0 | 27,903 |
| Gex | `gex-gameplay.state` (15,000) | 10.000 s | 441,019 | 12,964 | 2,089 | 0 | 6,923 |
| Theme Park | `tp-buttons.state` (15,000) | 10.000 s | 441,018 | 0 | 0 | 0 | 441,018 |
| Road Rash | `rr-t198-92k.state` (92,000) | 10.000 s | 441,019 | 32,768 | 11,012 | 2,036 | 0 |

Road Rash's race mix still reaches full scale and clips; that is the game's mix,
not the output path. Theme Park's captured menu is silent. `audio analyze <wav>
--json` prints the same peak/RMS/clipping/DC-offset statistics for any capture.
A 36,000-frame capture from `rr-t198-92k.state` produced 26,461,238 samples
(600.028 s at 44.1 kHz), only 0.005% above the nominal 36,000 x 735 samples; the
exact clock does not drift over ten minutes. That continuation reaches long static
wait sections (97.9% silent frames), so it is a cadence check rather than a
gameplay-audio sample.

**DSP start/stop.** Road Rash starts the DSP between 500 and 1,000 frames and keeps
it running through 6,000; Lemmings runs it from boot through 25,000. No title in the
current corpus was observed stopping the DSP mid-run. Resets and state loads call
`IAudioSink.Reset`, which drops the live ring/queue so a loaded timeline does not
replay old samples.

**Live audio.** `OpenAlAudioOutput.TryCreate` now brings the OpenAL context current
on the audio thread and the build/publish copies the bundled OpenAL Soft 1.23.1
runtime (`OpenAL32.dll` on Windows). A 300-frame real-time run with the OpenAL null
backend completed in 5.000 s with 220,510 samples (735.03/frame), 529 dropped
samples, 14 padded buffers, and ~89 ms output latency; the frame pacer followed the
44.1 kHz clock. The trimmed single-file CLI (win-x64 and linux-x64) and the opt-in
NativeAOT CLI both open the same backend; the Linux check used the published
`libopenal.so` and `ALSOFT_DRIVERS=null` under WSL. The opt-in
`FIVEDO_AUDIO_TESTS=1` xUnit test plays 1 s of a 440 Hz tone through the real
device.

**90-second Opera comparison (2026-10-28).** A 90 s Road Rash boot capture from
the exact-clock DSP (`artifacts/rr-90s-machine.wav`) was compared with a 95 s
WASAPI loopback of the Opera reference (`artifacts/loopback-opera-90.wav`). Both
are 44.1 kHz stereo and cover the same boot/attract sequence:

| Metric | 5DO DSP raw | Opera host |
|---|---:|---:|
| Duration | 90.0 s | 95.0 s |
| Peak | 0.914 | 0.914 |
| RMS | 0.0615 | 0.0644 |
| 20-200 Hz band | 52.7% | 50.4% |
| 200-2k Hz band | 30.4% | 33.4% |
| 2k-8k Hz band | 16.6% | 15.9% |
| 8k-20k Hz band | 0.3% | 0.3% |
| 400-500 Hz tone | 441.4 Hz | 441.4 Hz |

The log-power spectra are 0.9994 cosine-similar over 20 Hz-20 kHz. The 10 s RMS
envelopes correlate at r = 0.9685 after excluding the first window (the captures
start a few seconds apart in boot), and the per-window levels match from window 2
onward. This closes the loudness/spectrum comparison. The only remaining audio
check is a manual listen for clicks when a game stops/starts the DSP; no current
corpus title was observed stopping it mid-run.

### 1.5b Ninth pass: CD media-access pulse unblocks the post-race wait (2026-10-25)

The wait states at Road Rash ~42k/~92k/100k and Alone's intro share a CD
signature: the CD task polls READ_ID (`cmd 0x83`) every 60 frames with no other
commands, the frame is static, and every input is ignored. The ninth pass found
that Portfolio expects a **media-access event** after the drive has been idle.
The CD device now sets poll bit `0x40` when two consecutive READ_ID commands
arrive with no intervening command and at least 50 frames between them. Boot
traffic never has that pattern, so the five 3,000-frame hashes are unchanged.

Evidence:

- Road Rash `rr-42k.state` + 3,000 frames with A: `BUSTED` by ~43,500; final
  `PC 0x00020640`, hash `0x5B3159A9` (the BUSTED screen).
- Road Rash `rr-100k-base.state` + 3,000 frames with A: `BUSTED` by ~102,000.
  From there A every 300 frames passes the cutscenes and race-select menu
  ("The City" / "Sierra Nevada" / "Napa Valley" / "The Peninsula") and reaches
  a new race at 113,000 (`PC 0x0007DCBC`, hash `0x277CCED7`).
- The autopilot now pulses A during long-static, low-road-coverage (coverage
  below 0.5), frozen-road-line, or CD-load states; `run --json` reports
  `autopilotMenuAdvance`. A fresh 30k run reaches the post-race cutscene and a
  new race around 70-80k, but still needs start-line handling.
- Alone's intro uses the same wait signature, but the media pulse alone does not
  advance it: `alone-intro.state` + 3,000 frames with no input stays at hash
  `0x9C607707`. A every 300 frames advances the man-at-desk cutscene to the
  room/mansion/title scenes: 29,200 frames, `PC 0x00020640`, hash `0x62304BCF`;
  a further 10,000 frames ends at 39,200 (`PC 0x0008BCA4`, hash `0xD1FABFD3`).
  A blind A pulse is enough to leave the wait but not yet enough to reach a
  stable gameplay room.
- **Alone movement loop.** From `alone-intro-A2.state` (39,200), the sequence
  `Up, Left, A, Down, Right` moves the character around the room (the sprite
  visibly walks between frames). At 39,800: `PC 0x0008D0EC`, hash `0x44C7576B`.
  The state roundtrips: zero-frame load `0x44C7576B`; two independent 120-frame
  continuations both `PC 0x0008BF00`, hash `0xE490C8C7`. This is the first
  scripted Alone movement/save-load loop.
- Wolfenstein's fresh-game load (`w3d-loadlong.state`, 54,000 frames) also stays
  static with no input (`0x07586A88`). A every 300 frames advances to the
  character-select screen and FLOOR 1-1 at 64,000 (`PC 0x00069F3C`, hash
  `0x2F5B9864`). The media pulse alone does not advance it; A is required.
- **Road Rash race/menu cycling.** From `rr-fix-60k.state`, the autopilot now
  passes the `GAME LOADING`/`Get ready` screen and is racing at 80,000
  (`PC 0x00092FF8`, hash `0x1074EF3F`). A further 20,000 frames cycle through
  race -> wreck/menu -> new race several times and end at 100,000
  (`PC 0x0008214C`, hash `0x0D46CF56`) with the bike on a sidewalk, not a
  finished race. The `restartStuck` rule (release throttle and pulse A after
  180 restart frames) is what gets through the start-line screens.

The 91,000-frame autopilot chain now reaches a rider-run/BUSTED transition
(`PC 0x00093AF4`, hash `0x70E1ED8E`) instead of the old frozen `0x02ABE78E`
frame. The old hash is historical, not a regression key. The five 3,000-frame
corpus hashes remain the regression gate and are unchanged.

#### CD disc-end fix (2026-10-23)

`CdromDevice.InitCd` originally reproduced FreeDO's double-add of the 150-frame
lead-in (`filesize = sectors + 150` followed by `LBA2MSF`, which adds 150 again).
The CD DIPIR compares the reported disc end with the volume header's block count
and rejects the disc when the end exceeds it by more than 512 frames. Lemmings
has 302 blocks of padding and passed; Road Rash (450), Space Ace (450), and
Wolfenstein (382) were rejected and fell into the shell's InsertDisc path. The
device now reports `MSF = sectorCount + 150`, i.e. the real end. This is an
intentional divergence from the FreeDO reference, which still has the bug.

#### Reference comparison

A local FreeDO harness (`References/freedo-master`, not committed) was built from
the same source revision and run against an ISO dump of the same CHD. Before the
disc-end fix, Road Rash's kernel debug (`KPRINT`) stream was byte-for-byte
identical to FreeDO through 30,000 frames, including
`GetCDType:Got error d556f106`, `FFS-Severe-System-extended-Volume offline`, and
the `$panasplash/PanaSplash`, `$insertdisc/InsertDisc`, and `$eldemo/ELDemo`
loads. That parity confirmed the failure was in the shared CD layer rather than
in the ARM or video port. FreeDO still has the double-add and still fails on
these discs; the C# port now intentionally diverges.

After applying the same disc-size correction to the harness host (returning
`sectorCount - 150`), FreeDO also reaches Road Rash's own OS and stops at the
audio path with `>>>ARM TO DSP FIFO DIRECT!!!`. The C# port reaches the slightly
later `SAudio channel 0 failed; error = -6996` message.

**This is not a shared DSP limitation.** The 2026-10-23 Opera comparison (below)
shows Opera running the same titles past this point. The FreeDO harness result only
describes the older FreeDO baseline; it is not the compatibility ceiling.

#### Opera reference run (2026-10-23)

The data track of each CHD was extracted to ISO with `5do disc dump`, then run with
the bundled Windows OperaCore (`References/CPP_SimpleGui/Cores/OperaCore`) and the
same `panafz1.bin` BIOS. The SimpleGui wrapper was launched with
`--debug-messages -n <iso>`; screenshots were captured at 15/35/60 s.

| Title | Opera result | Our port after 2026-10-24 DSP fix |
|---|---|---|
| Road Rash | Intro FMV rendered for 60 s | Intro FMV renders; DSP/audio runs; 30,000-frame run is stable |
| Wolfenstein 3D | Intro rendered for 60 s | Boot/OS screens render; DSP/audio runs; 30,000-frame run is stable |
| Alone in the Dark | Intro/loading rendered for 60 s | Boot/logo renders; DSP/audio runs; 10,000-frame run is stable |
| Space Ace | Demo intro for 60 s, no runaway | Demo intro renders past 10,000 frames; no runaway |

Controls:

- The same ISO now also runs in our port, so the CHD reader is not the cause.
- `Arm60.Ncycle = 2` changed the execution point but was not needed for the fix.
- The DSP immediate-shift bug was the common cause of SAudio `-6996` and the Space
  Ace null-buffer copy. See [`Compatibility.md`](Compatibility.md).

The full method, reference hierarchy, and next actions are in
[`ReferenceStrategy.md`](ReferenceStrategy.md) and [`ImplementationPlan.md`](ImplementationPlan.md).

The DSP produces roughly 738 samples per frame (44.1 kHz at 60 fps) for all five
titles, and WAV capture is non-silent (Road Rash peaks around 8,800; Space Ace
around 4,096 in the first 1,200 frames). Audio content still needs a listening
check against the real hardware or Opera. The headless core runs a 3,000-frame
smoke test in roughly 4-8 seconds on the development machine; that is **not** a
4K presentation benchmark.

#### Diagnostics used

The CLI now exposes the tools used for the comparison:

```powershell
# Kernel debug output and the PC of every character (plus LR/SP/stack words)
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 3000 `
  --kprint artifacts/kprint.txt --kprint-pc artifacts/kprint-pc.txt

# CD command/sector trace
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 3000 --cd-trace artifacts/cd.log

# CLIO timer/FIQ register trace
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 3000 --clio-trace artifacts/clio.log

# Instruction ring buffer around a stop condition
dotnet run --project src/FiveDo.Cli -- trace "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --trace-frames 600 --ring 8192 `
  --stop-kprint "Chunk XTRA" --out artifacts/trace.txt

# Low-memory write watchpoint (writer PC, value, size, registers, caller)
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 700 `
  --watch-lowmem artifacts/watch.txt --watch-from-frame 681 `
  --watch-start 0 --watch-end 0x100

# RAM and DSP memory dumps at the end of a run
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 3000 `
  --dump-ram artifacts/ram.bin --dump-ram-offset 0 --dump-ram-length 0x300000 `
  --dump-dsp artifacts/dsp

# DSP instruction ring at a KPRINT stop
dotnet run --project src/FiveDo.Cli -- trace "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 0 --trace-frames 3000 `
  --stop-kprint "SAudio channel" --dsp-trace artifacts/dsp-trace.txt `
  --dump-dsp artifacts/dsp-stop --out artifacts/trace.txt

# Scripted controller taps: frame, then a comma-separated button list.
# Buttons are A,B,C,P,X,L,R,Up,Down,Left,Right; None releases all.
@'
# frame buttons
0    None
120  P
130  None
240  A
250  None
'@ | Set-Content artifacts/input.txt
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 3000 `
  --input-script artifacts/input.txt --frame-out artifacts/input.png

# Script frames are absolute. With --state-in, either use the state's frame
# numbers (for example 91000) or add --script-base state to shift a script that
# starts at 0 by the loaded state's frame count.
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --state-in artifacts/live.state --frames 300 `
  --input-script artifacts/input.txt --script-base state --json

# Controller packet trace (one 16-byte PBUS packet per frame)
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 600 `
  --input-script artifacts/input.txt --pbus-trace artifacts/pbus.log

# CEL command/geometry trace
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" --frames 600 --cel-trace artifacts/cel.log

# Disassemble raw little-endian ARM words from a RAM dump
dotnet run --project src/FiveDo.Cli -- disasm artifacts/ram.bin `
  --offset 0x12380 --count 100 --base 0x0
```

### 1.6 Tenth pass: Lemmings pure D-pad passcode and CRT bloom (2026-10-26)

**Lemmings Fun 4 passcode typed with the D-pad.** The ninth-pass path used a
diagnostic RAM poke for the passcode. The tenth pass types `HNLHCIOECW` entirely
with the controller from a passcode-screen state with an empty entry and the
selection on `V` (`artifacts/lem_pass_fresh.state`, 21,700 frames). The script is
committed as [`scripts/lem-fun4-dpad.txt`](scripts/lem-fun4-dpad.txt); it uses
15-frame direction holds and 5-frame `A` taps, with one release frame between
actions so the CLI's frame coalescing cannot swallow the release.

```powershell
dotnet run -c Release --project src/FiveDo.Cli -- run artifacts/s2/lem.iso `
  --bios bios/panafz1.bin --state-in artifacts/lem_pass_fresh.state --frames 1300 `
  --input-script docs/scripts/lem-fun4-dpad.txt --script-base state `
  --frame-out artifacts/lem-dpad-gameplay.png `
  --state-out artifacts/lem-dpad-gameplay.state --json
```

The game shows the `Fun 4 / Level 1 / Save the Lemmings` briefing at 22,600
(`PC 0x00020628`, hash `0xC1DF57C5`) and starts gameplay after the `A` tap at
22,650. At 23,000 the run is in the level (`PC 0x00083FD8`, hash `0xB7846C2D`)
with the HUD and lemmings visible. Roundtrip:

- Zero-frame load of `lem-dpad-gameplay.state`: `PC 0x00083FD8`, hash
  `0xB7846C2D` (pixel-identical).
- Two independent 120-frame continuations: both `PC 0x000230A4`, hash
  `0xEDEB1B9D`.

This closes the "pure D-pad typing of all ten letters is not scripted" item in
[`KnownIssues.md`](KnownIssues.md). The script starts at the passcode screen, not
at boot; the title-to-passcode transition is still the existing
`lem-pass-open.txt` (`Down`, `A`) path.

**CRT bloom.** `RendererSettings.Bloom` (0-1, default 0.35) and
`BloomThreshold` (0-1, default 0.6) add a 3x3 native-resolution glow around
bright areas in the CRT filter. The settings dialog exposes a CRT bloom slider.
Bloom is ignored by the non-CRT filters and by the CPU fallback. The shader is
covered by source-invariant tests; hardware GPU timing for the extra samples is
still pending.

**HQx 2x/3x/4x (historical CPU path).** This pass predates the 2026-11-07 GPU
rule-table implementation. `VideoFilter.Hqx`, `Hqx3x`, and `Hqx4x` ran Maxim
Stepin/Cameron Zemek's hq2x/hq3x/hq4x on the CPU-expanded BGRA frame, uploaded the
scaled result, and finished with sharp-bilinear. A 32x24 deterministic reference
image matches the C++ byte hashes `0xA400C421` (2x), `0x0C406F97` (3x), and
`0xBB17969C` (4x); a uniform image is unchanged. The reference's `RGBtoYUV` table
loop stops before the last entry, so pure white is deliberately excluded from the
reference image. A 320x240 synthetic benchmark measures about 2.3/4.2/7.5 ms per
frame for 2x/3x/4x on checkerboard content and about 12/13/15 ms on random noise,
so 3x/4x are opt-in and not recommended with high-res on slow CPUs. The current
implementation runs the same rule table on the GPU; see `Video.md` and
`Performance.md` for the 2026-11-07 numbers.

### 1.7 Fifteenth pass: additional boot/render/audio corpus (2026-10-26)

Seven additional titles were booted with `panafz1.bin`, a fresh NVRAM, and 12,000
frames. Each rendered a real frame and produced a deterministic save state. The
frames are not committed; the hashes below are the regression keys.

| Title | File | Frames | Final PC | Frame hash | Observation | Audio (600 frames) |
|---|---|---:|---|---|---|---|
| Gex | `Gex (USA, Europe).chd` | 12,000 | `0x000876E8` | `0x6B8760C9` | 3D platform level with HUD | 10.03 s, peak 29733, RMS 3029/3145, 0 clipped |
| Need for Speed | `Road & Track Presents - The Need for Speed (USA, Europe).chd` | 12,000 | `0x0001055C` | `0x95730015` | Car FMV and menu | 10.02 s, peak 29951, RMS 5309/5022, 0 clipped |
| Super Street Fighter II Turbo | `Super Street Fighter II Turbo (USA).chd` | 12,000 | `0x00010548` | `0x110E7DC5` | Attract demo (title, character intro, CPU fight, ending) at 2,000-10,000; black transition at 12,000 | 10.10 s, peak 21248, RMS 1569/1502, 0 clipped |
| Total Eclipse | `Total Eclipse (USA).chd` | 12,000 | `0x000106A4` | `0x280E8346` | Spaceship intro/gameplay over terrain | 10.06 s, peak 16382, RMS 2760/2760 (mono duplicated), 0 clipped |
| Killing Time | `Killing Time (USA) (RE1).chd` | 12,000 | `0x000A4128` | `0xF23DE48C` | Title menu (`START`/`OPTIONS`/`LOAD GAME`) | 10.08 s, peak 32333, RMS 5609/6357, 0 clipped |
| Theme Park | `Theme Park (USA).chd` | 12,000 | `0x0002063C` | `0x55B0AC11` | Title/menu screen | 10.11 s, silent at this menu (peak 0), DSP running |
| Return Fire | `Return Fire (USA).chd` | 12,000 | `0x000284F4` | `0xD57E56D7` | Menu screen (controller/map panels) | 10.12 s, peak 29765, RMS 2600/2600 (mono duplicated), 0 clipped |

Commands:

```powershell
$g = $env:FIVEDO_GAMES
$b = "bios\panafz1.bin"
$t = "Gex (USA, Europe).chd"
dotnet run -c Release --project src/FiveDo.Cli -- run "$g\$t" --bios $b `
  --frames 12000 --frame-out artifacts\gex-12k.png `
  --state-out artifacts\gex-12k.state --json

# Save-state roundtrip: zero-frame load + two 120-frame continuations
dotnet run -c Release --project src/FiveDo.Cli -- run "$g\$t" --bios $b `
  --state-in artifacts\gex-12k.state --frames 0 --json
dotnet run -c Release --project src/FiveDo.Cli -- run "$g\$t" --bios $b `
  --state-in artifacts\gex-12k.state --frames 120 --json

# Audio capture from the 12,000-frame state
dotnet run -c Release --project src/FiveDo.Cli -- run "$g\$t" --bios $b `
  --state-in artifacts\gex-12k.state --frames 600 --audio wav `
  --wav-out artifacts\gex-12k.wav --json
```

Roundtrips (zero-frame load matches the saved hash; two independent 120-frame
continuations match each other):

| Title | Zero-frame hash | 120-frame PC / hash (twice) |
|---|---|---|
| Gex | `0x6B8760C9` | `PC 0x00079414`, `0xC682B436` |
| Need for Speed | `0x95730015` | `PC 0x0001281C`, `0xB1FB873D` |
| Super Street Fighter II Turbo | `0x110E7DC5` | `PC 0x00020648`, `0x110E7DC5` |
| Total Eclipse | `0x280E8346` | `PC 0x000205F4`, `0xDD148BD5` |
| Killing Time | `0xF23DE48C` | `PC 0x000284EC`, `0xF23DE48C` |
| Theme Park | `0x55B0AC11` | `PC 0x00019080`, `0x55B0AC11` |
| Return Fire | `0xD57E56D7` | `PC 0x0002E21C`, `0xD57E56D7` |

The 4DO game database applies fix mask `0x2` to Super Street Fighter II Turbo; the
other six titles use mask `0`. Theme Park's menu is silent; this is recorded as an
open audio question, not a pass for title music.

---

## 2. BIOS images

The local BIOS directory contains several variants. Only 1 MB images are accepted
by `BiosImage`; the 512 KB arcade image and the truncated Kanji image are not valid
inputs for the emulator.

| File | Size (bytes) | Intended use |
|---|---:|---|
| `panafz1.bin` | 1,048,576 | Primary NTSC test BIOS (MD5 `f47264dd47fe30f73ab3c010015c155b`) |
| `panafz10.bin` | 1,048,576 | Alternate NTSC BIOS |
| `panafz10-patched.bin` | 1,048,576 | Patched NTSC BIOS; required by the Arcade CD-ROM titles |
| `goldstar.bin` | 1,048,576 | GoldStar BIOS |
| `sanyotry.bin` | 1,048,576 | Sanyo BIOS |
| `panafz10e-anvil.bin` | 1,048,576 | European/PAL Anvil BIOS (MD5 `a48e6746bd7edec0f40cff078f0bb19f`); required by Battle Chess (Europe) |
| `panafz10e-anvil-patched.bin` | 1,048,576 | European/PAL Anvil BIOS with the RSA check disabled (MD5 `cf11bbb5a16d7af9875cca9de9a15e09`) |
| `panafz10ja-anvil-kanji.bin` | 1,048,576 | Japanese Anvil/Kanji BIOS |
| `panafz1-kanji.bin` | 933,636 | Not accepted (not 1 MB) |
| `3do_arcade_saot.bin` | 524,288 | Not accepted (arcade ROM, not a 1 MB BIOS) |
| `panafz10.bin.fstree` | 17,459 | Metadata, not a BIOS |

Use `panafz1.bin` for the default smoke test. Use the Anvil and GoldStar variants
only when validating compatibility-specific code paths. `panafz10e-anvil.bin` is the
European/PAL build and is the reference BIOS for European-only discs such as Battle
Chess (Europe), which rejects NTSC system software.

---

## 3. CLI commands

Set the environment variables used by the opt-in tests. `FIVEDO_GAMES` is the
corpus root and is different on each machine; everything else is derived from it.

```powershell
$env:FIVEDO_BIOS  = (Resolve-Path "bios\panafz1.bin")
$env:FIVEDO_GAMES = "J:\Panasonic 3DO"        # main collection
# $env:FIVEDO_MAME = "G:\MAME\MAME Software List CHDs\3do"
$env:FIVEDO_DISC  = "$env:FIVEDO_GAMES\Road Rash (USA).chd"
Get-ChildItem $env:FIVEDO_GAMES
```

Inspect a disc without booting it:

```powershell
dotnet run --project src/FiveDo.Cli -- info "$env:FIVEDO_DISC" --json
```

List or extract the 3DO (Opera FS) file system:

```powershell
dotnet run --project src/FiveDo.Cli -- fs list "$env:FIVEDO_DISC" --json
dotnet run --project src/FiveDo.Cli -- fs extract "$env:FIVEDO_DISC" `
  --out "$env:TEMP\fivedo-fs" --filter "Rash/"
```

`fs` uses the first-party `FiveDo.Storage.OperaFileSystem` parser and accepts ISO,
BIN, CUE+BIN, and CHD images; `info` and `disc dump` use the emulator's own readers.
The Lemmings ISO/CHD pair was cross-checked with 482 identical entries and 461
byte-identical extracted files.

Run a fixed number of frames and dump the last frame:

```powershell
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" `
  --frames 600 `
  --nvram artifacts/nvram.ram `
  --frame-out artifacts/road-rash-600.png
```

The CLI loads a fresh 32 KB NVRAM volume when `--nvram` is omitted. Pass `--nvram`
to keep the same save data across runs; games that check save-space (Alone in the
Dark) need a valid volume to get past their startup warning.

Capture audio for listening:

```powershell
dotnet run --project src/FiveDo.Cli -- run "$env:FIVEDO_DISC" `
  --bios "$env:FIVEDO_BIOS" `
  --frames 600 `
  --audio wav `
  --wav-out artifacts/road-rash-600.wav
```

Run the deterministic self-test, the synthetic benchmark, and the CHD/ISO
prefetch comparison:

```powershell
dotnet run --project src/FiveDo.Cli -- selftest
dotnet run --project src/FiveDo.Cli -- bench --frames 600
dotnet run --project benchmarks/FiveDo.Benchmarks -- --frames 600 `
  --bios bios/panafz1.bin --disc "$env:FIVEDO_GAMES\Lemmings (USA).chd" --json
dotnet run --project benchmarks/FiveDo.Benchmarks -- --frames 600 `
  --bios bios/panafz1.bin --disc "$env:FIVEDO_GAMES\Lemmings (USA).chd" --prefetch --json
```

Desktop validation:

```powershell
dotnet run --project src/FiveDo.Frontend.Avalonia
```

Open the BIOS, open a disc, press **Play**, and check video, audio, input, pause,
reset, quick save/load, screenshots, fullscreen (button or F11/Escape), the Hi-Res
restart path, and the About dialog. If OpenGL initialization fails, the status line
should report the fallback and the CPU `WriteableBitmap` path should render.

---

## 4. Test matrix

Record the BIOS, disc, and commit for every result. A pass means the expected
screen/audio/input behavior was observed; "boots without crashing" alone is not a
compatibility pass.

| Area | Cases |
|---|---|
| BIOS boot | `panafz1.bin`, `panafz10.bin`, `goldstar.bin`, Anvil BIOS |
| Disc boot | Alone in the Dark, Lemmings, Road Rash: BIOS animation -> title/menu |
| Gameplay | Reach gameplay in each title; exercise controller buttons |
| Audio | Title music/SFX and in-game audio; WAV capture is non-silent and correctly pitched |
| Save states | Save in-game, run 60 frames, load, verify frame/state hash and continued play |
| CHD streaming | Boot, seek, and stream from each CHD without frame stalls or read errors |
| Rendering | Accurate/nearest, sharp-bilinear, CRT, integer scaling, fullscreen, window resize |
| Performance | Native, 1080p, and 4K output; record p50/p95/p99 frame time and GPU time |
| Lifecycle | Pause/resume, reset, open/replace disc, close during play, reopen |

### 1.1af Library disc-health verification (2026-11-04)

- `DiscHealthCacheTests` covers the persistent cache roundtrip, malformed files, stale
  size/timestamp records, badge text for every status, summary counts, missing files,
  unreadable images, DAT matches and mismatches, and progress reporting.
- `CliLibraryVerifyTests` runs `library verify` in-process with a synthetic ISO and DAT:
  the JSON report says `verified`, the cache file is written, a corrupt image reports
  `ReadError` and exits 1, and an empty folder returns the documented error.
- Manual evidence: `5do library verify --folder "D:\Samples\3DO" --cache <temp>` read all
  five local CHDs (Alone in the Dark, Lemmings, Road Rash, Space Ace, Wolfenstein 3D;
  1.19 GB) in 91 seconds with 0 read errors and wrote a `NoDat` record for each; no DAT is
  available locally, so the DAT path is covered by the synthetic tests.

---

## 5. Rules

- Never commit BIOS ROMs, game images, extracted assets, screenshots containing
  copyrighted content, or WAV captures of copyrighted audio.
- Keep generated artifacts under `artifacts/`, which is gitignored.
- Do not add game-specific hacks without evidence; record the disc, BIOS, and
  observed behavior in `docs/Compatibility.md`.
- Real-content tests stay opt-in. CI must continue to pass with synthetic ROMs and
  discs when `FIVEDO_BIOS`/`FIVEDO_DISC` are unset.

#### 1.1al SYS-07 memory capacity configurations (2026-11-04)

`MemoryConfiguration` and `MemoryLayout` cover the eight Opera layouts (21, 22, 41, 42,
81, 82, E2, F1). `MemoryConfigurationTests` (34 cases) covers the derived geometry, the
MADAM RED SYSBITS values, all eight DRAM/VRAM windows, byte/halfword/word decoding at the
new boundaries, the stock 3 MB boundary, `TryParse`, CLI reporting, state round-trip, and
a legacy version-2 memory section.

- **Homebrew probe:** a synthetic ARM ROM writes `0x11`, `0x22`, `0x33`, and `0x44` to
  the top of DRAM (`0x003F0000`), the VRAM base (`0x00410000`), and the top of the second
  VRAM bank (`0x005F0000`), reads them back, and stores them at `0x1000`. It also records
  MADAM RED SYSBITS at `0x2004`. With `--memory 42` the results are the four values,
  marker `0xA5` at `0x2000`, and SYSBITS `0x32`.
- **State:** a 4 MB DRAM / 2 MB VRAM machine stores `0xDEADBEEF` at `0x00500000`; the
  state reloads that value and the layout into a stock machine, with the
  `State memory capacity ... switched to ...` warning.
- **Retail compatibility:** Lemmings (USA) boots unchanged with the stock layout
  (20,000-frame hash `0xE84356D0`). The 2 MB DRAM / 2 MB VRAM layout still runs and keeps
  the DSP active. Layouts with more than 2 MB of DRAM (4/1, 4/2, 8/1, 8/2) stop on the
  boot screen, which matches Opera's documentation that expanded memory is a homebrew
  option and can break retail software. The stock layout remains the default and its
  golden hashes are unchanged.

#### 1.1am SYS-15/SYS-16 eight-port PBUS (2026-11-04)

- `PbusEncoder.MaxPorts` is 8; `MaxControllers` remains 6 for the legacy 4DO packet.
  `InputDeviceSet`, `PbusSource`, `InputManager`, the chain encoder/decoder, settings,
  and the CLI accept ports 1-8. Active ports 7-8, or any active peripheral, select the
  Opera chain; disabled ports left at `None` do not force it.
- `--active-devices 0-8` and Settings > Emulation > **Active input devices** cap the
  polled ports. Automatic (the default) keeps the historical one-joypad packet and grows
  to the highest configured peripheral port; `0` reports an empty chain.
- `Madam` now uses Opera's 256-byte PBUS buffer. The state section is version 4; v1-v3
  states read the historical 20-byte queue and fill the tail with `0xFF`.
- Tests: `EightPlayerPacket_ReachesTheMadamPbusQueue` sends eight joypads through
  `FiveDoMachine` and checks the eighth record at queue offset 14; `EightJoypads_UseTheOperaDaisyChain`
  checks the 20-byte chain packet; `ApplyInputDevices_ActiveCountControlsPolledPorts`
  covers 0, 3, and 8; `SaveState_RoundTripsTheExpandedPbusQueue` covers the 256-byte
  queue; `KeyPressed_PreservesAnEightDeviceChain` checks the tail fill.
- Hardware/test-ROM six-player and multi-tap verification remains; this is model-level
  packet and machine-path evidence, not a hardware capture.

#### 1.1an SYS-12 Portfolio OS SWI HLE (2026-11-04)

- `ArmSwiHle` ports Opera's 14 intercepted SWIs. `0x50003`, `0x50004`, `0x5000A`,
  `0x5000B`, and `0x5000D` return false so the normal guest trap runs.
- Tests: `ArmSwiHleTests` covers every intercepted function, the matrix/vector layouts,
  perspective divide, the `sqrt_frac16` restoring loop, unsupported-SWI fallback, the
  disabled trap, equal cycle cost for the SWI itself, and telemetry reset. The expected
  values for `MulVec3Mat33`, `MulMat33Mat33`, `MulVec3Mat33DivZ`, `MulVec4Mat44`,
  `MulManyVec4Mat44`, and `MulMat44Mat44` were generated with
  `References/opera-libretro-master/libopera/opera_fixedpoint_math.c` and match bit-for-bit.
- `SwiHle_IsWiredToMachineRam` executes `SWI #0x50000` through `FiveDoMachine` and checks
  the result at the guest destination.
- Options: `swiHle` is registered in `MachineOptionRegistry`, round-trips through
  Settings, per-game profiles, and save-state Options v9, and appears in
  `docs/MachineOptions.md`.
- CLI: `--swi-hle` enables the mode; `--swi-comments` emits a per-comment histogram.
- Real-BIOS benchmark (4,096 `MulMat44Mat44_F16` calls): 847,860 LLE steps /
  4,054,999 cycles / 0.025 s versus 24,578 HLE steps / 65,538 cycles / 0.002 s. See
  `Performance.md` §8.2.
- Title evidence: AutoBahn Tokio (3,891 calls in 3,000 frames) and Ballz (2,880 calls)
  boot and run with HLE. Their frame hashes differ from the default because HLE skips
  the guest handler's cycles/register clobbers; leaving the affected SWI to the guest
  restores the hash. Lemmings has no HLE calls and the differential smoke is an exact
  match. Default-off behavior is unchanged.

#### 1.1ao SYS-17 game database expansion (2026-11-05)

- `GameDatabaseNameParser` parses Redump, GoodTools, and No-Intro filenames, including
  release dates, compound `… & …` titles, region lists, language lists, disc numbers
  (`Disc 2 of 3`, `Disk B`), revisions (`Rev 1`, `RE2`, `v2.2`), and dump/edition tags.
  Unknown parenthetical groups stay in the title; uncertain fields stay empty.
- `GameDatabase` now parses and writes `revision`, `discNumber`, `discTotal`, `bios`,
  `bios2`, `fixMode`, `inputDevices`, `nvram`, and `cheats`. `Save`/`Load` roundtrip the
  full record, and `Merge` preserves curated records unless `--overwrite` is supplied.
- `gamedb stats|scan|export|merge` are covered by CLI tests. `scan` computes IDs for
  `.chd`/`.cue`/`.iso` files and writes a fragment; `merge` adds it to the embedded
  database and writes the reviewed result. Transient CHDSharp open failures are retried
  serially.
- Runtime integration: `GameCompatibility.ForGameId` reads the database `fixMode`;
  `BiosLibrary.SelectForGame` reads `bios`/`bios2` (per-game override still wins); and
  `GameControlDefaults` reads `inputDevices`. `info --json` exposes the new fields.
- Local coverage: `gamedb stats --folder "J:\Panasonic 3DO"` reports 1,366 images found,
  1,366 readable, 653 unique IDs, 1,366 matched, 100% coverage, and no errors. The three
  former exceptions were audio-only `[CD-Audio]` CHDs, which now open with TOC-derived IDs.
- Embedded database: 518 original 4DO records + 135 local records = 653. Known BIOS
  requirements (Powers Kingdom Europe, WorldCup Super Stadium Japan + Kanji), fix masks
  (Crash 'n Burn, Street Fighter II, DinoPark Tycoon, Microcosm), and lightgun/Orbatak
  input defaults are stored as data.

#### 1.1ap SYS-08 per-title CPU clock behavior (2026-11-05)

- Five titles were run for 3,000 frames at 0.5x, 1x, 2x, and 4x with `--audio null`.
  Every non-stock clock produced a different frame hash, so the clock is a compatibility
  variable rather than a speed switch. AutoBahn Tokio took 9.1 s at 1x, 84.4 s at 2x, and
  271.7 s at 4x for the same 3,000 frames.
- The stock 12.5 MHz default, the synthetic clock-invariant benchmark, and the decision
  not to seed per-title clock overrides are recorded in `Performance.md` §8.3.


#### 1.1aq SYS-01 audio-only CHD increment (2026-11-05)

- `ChdDiscImage` now opens a CHD whose track table has no data track. `ReadTrackSector`
  returns the native 2352-byte audio sectors; `ReadSector` still rejects data reads from
  an audio track.
- `GameId.Compute` gives an audio-only disc a stable MD5 derived from its track table of
  contents (`audio-cd|track:sectors|...`) instead of failing on the missing data sectors.
  The same TOC yields the same ID; a changed track length yields a different ID.
- `info` reports `audioCd = true` and `trackCount` and skips the volume-header read. The
  three local `[CD-Audio]` discs (`A&M Music Sampler`, `D's Diner - The Director's Cut`,
  `Oyaji Hunter Mahjong`) are now catalogued in the game database.
- The BIOS still requires a data track to boot, so the audio-only discs are not yet
  playable in-emulator; `PLAY_AUDIO_TRACK` and the CD-DA mix remain covered by the
  synthetic `CdromMultiTrackTests`/`CdAudioMixTests`.

#### 1.1ar SYS-18 auto per-game profiles (2026-11-05)

- `AppSettings.ResolveInputDevices` resolves a per-game override, then the game-database
  `inputDevices` spec, then the global list. CLI `run`/`trace` apply the database spec
  when `--input-device` is absent. `EnsureAutoInputDeviceOverride` skips database titles
  so a generated override cannot shadow future database updates.
- `SettingsWindow` changes flow through one `CreateEffectiveForGame` snapshot. Input,
  filter, and high-resolution changes apply live; BIOS, NVRAM, fix, and timing changes
  recreate the machine. `GameProfile.Clone` copies the device list, and the profile
  carries a `CheatBundle` name.
- Tests: database input resolution for Crime Patrol (`E8FBE61C`) and Orbatak
  (`B6B3F5B2`), no shadow override, profile clone independence, and immediate
  effective-profile changes for filter/input/fix/BIOS.
- Manual evidence, all with `--bios-auto bios` and no manual BIOS/region/fix/input flags:
  - WorldCup Super Stadium (Japan): selected `Panasonic FZ-10J` + Kanji ROM
    (`c23fb5d5e6bb1c240d02cf968972be37`) and rendered the "Story of the World Cup" screen
    at 3,000 frames.
  - Powers Kingdom (Europe): selected `Panasonic FZ-10E (Anvil)`, `region=Pal1`,
    `fieldRate=50`, `sourceHeight=288`.
  - Slayer (USA): selected `Panasonic FZ-10`.
  - Crash 'n Burn (USA): applied `fixMode=1` (`FIX_BIT_TIMING_1`).
  - Crime Patrol (USA): selected `1=lightgun` from the database and rendered its
    live-action intro at 3,000 frames.

#### 1.1as PERF-04 prefetch buffer increment (2026-11-05)

- `PrefetchingDiscSource` keeps a bounded pool of evicted sector buffers, so a full
  cache reuses its arrays instead of allocating a new `byte[]` per stored sector. The
  worker also reuses one 2048-byte data buffer and one 2352-byte audio buffer.
- `StoreData`/`StoreTrack` copy into pooled buffers; eviction returns the old array to
  the pool; `Dispose` clears the cache and pool.
- `CacheHits_DoNotAllocateOnTheCallerThread` warms a cached sector and then performs
  1,000 cache-hit reads, asserting `GC.GetAllocatedBytesForCurrentThread()` stays below 128 bytes (a one-time runtime allocation is tolerated).
- This is an increment, not completion: continuous miss/eviction streaming still needs
  an end-to-end allocation gate and frame-spike measurement.

#### 1.1at PERF-08 managed IL JIT (2026-11-05, partial)

- `Arm60.Jit.cs` compiles hot straight-line ARM60 blocks into `DynamicMethod` IL. Only
  data-processing, immediate-offset load/store, and branch instructions are compiled;
  multiply, swap, block transfer, SWI, MRS/MSR, mode changes, PC writes, and
  register-specified shifts stay on the interpreter.
- Stores and branches terminate a block. Every compiled instruction is verified against
  the current code word before it executes; a changed first word returns a stale sentinel
  and a changed later word returns the committed cycles so the next call recompiles or
  falls back. This covers self-modifying code, DMA, ROM-bank switches, and state loads.
- Blocks stop at the frame loop's 16-cycle batch boundary using the machine's current
  `batch`, so CLIO/CD/DSP/VDLP event timing matches the interpreter. Blocks compile only
  after 8,192 executions to keep one-shot boot/decompression code on the interpreter.
- `ArmJitTests` covers data processing, conditions, loads/stores, branches, link branches,
  LSL carry-out, stale-code refresh, synthetic boot, and a machine-level frame/RAM parity
  test. The CLI test compares interpreter/JIT `frameHash` and instruction counts.
- Lockstep evidence: 100,000,000 Lemmings instructions with identical PC, CPSR, registers,
  cycles, and instruction count. Full-frame hashes match for Lemmings 3,000 frames
  (`0x9C2D31F6`), Road Rash 1,000 frames (`0x41D2AC9A`), and Powers Kingdom Europe 1,000
  frames (`0xDCEB4C05`).
- Performance is a partial result: ALU/load microbenchmarks are 1.9-3.3x faster, but
  end-to-end boot is 1.17-1.85x slower because short blocks, CEL/VDLP work, and JIT code-cache
  pressure dominate. The interpreter remains the default. See `Performance.md` §8.4.

#### 1.1au SYS-06 RSA/unsigned-disc option (2026-11-06)

- `BiosRsaPatch` implements the community documented two-site media-RSA bypass:
  each `000313A0000111A0` sequence becomes `000313A0000011A0`; the
  `000213A0000111A0` guard sequence is left unchanged.
- Local verification with the retail images:
  - `panafz10.bin` (`51f2f43ae2f3508a14d9f56597e2d3ce`) + patch ->
    `1477bda80dc33731a65468c1f5bcbee9`, exactly `panafz10-patched.bin`.
  - `panafz10e-anvil.bin` (`a48e6746bd7edec0f40cff078f0bb19f`) + patch ->
    `cf11bbb5a16d7af9875cca9de9a15e09`, exactly
    `panafz10e-anvil-patched.bin`.
- `run --bios bios/panafz10.bin --allow-unsigned-discs --frames 0 --json` reports
  `biosMd5: 1477bda80dc33731a65468c1f5bcbee9`, `biosRsaPatched: true`, and
  `biosRsaDisabled: true`; the source BIOS file is unchanged.
- A 600-frame Wolfenstein 3D (USA) run produced the same frame hash
  `0x16B5C318` (381,025,496) with the retail BIOS and with the runtime-patched BIOS;
  a 600-frame Road Rash (USA) run produced the same hash `0x6CDB8B35` (1,826,602,437)
  with the retail FZ-1 and the runtime-patched FZ-1, so signed software is unaffected.
- `bios select "Wolfenstein 3D (USA).chd" --folder bios --allow-unsigned-discs`
  selects `Panasonic FZ-10 (No RSA)` (`1477bda8...`); the same command without the
  flag selects retail `Panasonic FZ-10` (`51f2f43a...`).
- Unit tests cover patch counting/idempotence, the guard sequence, in-memory-only
  patching, the no-site error, known-No-RSA catalog flags, a No-RSA file-name
  fallback, BIOS selection preference, settings round-trip, CLI JSON reporting, and
  `bios info` patch-site reporting. `bios/` local-file tests skip when the images are
  absent.
- The feature is complete: the BIOS patch is explicit and opt-in, the source image is
  never modified, known No-RSA images are preferred, and a compatible retail image is
  patched only when requested. No BIOS or game content is bundled.

#### 1.1av VID-12 latency options and PERF-02 AOT (2026-11-06)

- `bench --frames 120 --latency` (Release, this desktop): snapshot
  **9,348,438 bytes**, capture **3.6 ms/frame**, restore **2.0 ms/frame**. The synthetic
  bench hash remained `0x6CDFBDC5`. The uncompressed state is smaller than the previous
  ~10 MB because Machine section v2 writes only visible lines; RAM restore no longer
  clears the unused 22 MB tail.
- `LatencyTests` (10 tests) covers snapshot frame/hash round-trip, 1- and 2-frame run-ahead
  timeline parity against a normal run (`machineFrames = displayed + depth`), visible-only
  audio, frame-delay ring holding, range validation, and telemetry mean/max.
- Frontend Debug and AOT win-x64 runs of Lemmings (USA) with run-ahead 1, frame delay 1,
  VRR, and audio sync 40 ms logged the applied options, opened the disc, started
  emulation, and produced no core fault. The AOT run also logged `OpenAL audio ready
  (44100 Hz stereo, 100 ms, sync 40 ms, device default)` with `ALSOFT_DRIVERS=null`.
- AOT CLI: `--version` 69 ms, `bench --frames 2` 65 ms, 3,000-frame Lemmings boot
  `ok: true`, PC `0x0012B36C`, frame hash `0x0C5B2F8E`, `warnings: []`; 240-frame realtime
  OpenAL run with `--audio-sync 40` reported **0 dropped samples**, **0 underruns**, and
  frame hash `0x6CDFBDC5` matching the IL build.
  AOT frontend: 34.5 MB single file, `--version` 70 ms, smoke 1.2 s; trimmed frontend:
  27.9 MB single file, smoke 3.2 s; trimmed CLI: 19.4 MB. See `Trimming.md` and
  `Performance.md` §8.7.

#### 1.1aw TEST-07 reference oracle and five-title panel (2026-11-06)

- `benchmarks/diff/samples5.json` runs the local `D:/Samples/3DO` corpus:
  Alone in the Dark, Lemmings, Road Rash, Space Ace, and Wolfenstein 3D. Settings:
  300 frames, checkpoints 60/120/300, fixed seed **1488**, accuracy profile,
  `cdSpeed=unbounded`, `noGameFixes=true`, PC/CPSR/CD comparison, sample tolerance
  512, no images. The debug core is
  `artifacts/diff/opera-build-current/OperaCore.dll`, built from
  `artifacts/diff/opera-build` with MinGW gcc/g++ 15.2.0.
- **Determinism:** two consecutive runs with `--force` produced **identical
  checkpoint arrays** for both the 5DO and Opera captures (Compared with
  `ConvertFrom-Json` over the capture JSON). This is the fixed-seed gate that the
  previous wall-clock `std::rand`/`prng16`/`prng32` seeding could not provide.
- **Verdict:** 0 match, 5 diverged, 0 error. The report records
  `firstDivergence`; the console, JSON, and Markdown all show it.
- **First divergence:** ARM PC at frame 60 on all five titles:
  Alone `0x000057f8` vs `0x00005954`; Lemmings `0x00005aa0` vs `0x00005960`;
  Road Rash `0x000057e0` vs `0x0000597c`; Space Ace `0x0000595c` vs `0x00005948`;
  Wolfenstein `0x0000594c` vs `0x0000596c`.
  Maximum absolute PC deltas across the run: Alone 21,020; Road Rash 7,644;
  Space Ace 6,084; Wolfenstein 3,172; Lemmings 320 bytes.
- **Lemmings fields:**
  - f=60: frame hash matches `0x110e7dc5`; PC `0x00005aa0`/`0x00005960`;
    CPSR `0x600000d3`/`0x800000d3` (FIQ-disable bit); CD commands **9/9**,
    hash matches; samples 44,101/44,144 (within the 512 tolerance).
  - f=120: PC `0x00005988`/`0x00005974`; CPSR matches `0x800000d3`; CD commands
    **50/50**, hash matches; samples 88,202/88,288.
  - f=300: PC `0x000205f4`/`0x00020600`; CPSR matches `0x00000010`; CD commands
    **108/105**, hash diverges; samples 220,508/220,720.
- **CD capture semantics:** 5DO counts the opcode when the first command byte is
  written (`CommandOpcodeObserver`); the reference counts `XBP_SET_COMMAND` at
  the same phase. The earlier 7x count difference was a measurement artifact
  (the reference hook fires per command byte); counting only the first byte of
  each seven-byte packet removed it. A command in flight at a checkpoint can still
  leave a 1-3 count difference.
- **Audio:** the cumulative audio hash is recorded but not gated. The
  59.94 Hz reference field rate and 60 Hz 5DO field rate produce a systematic
  sample-count offset (43 samples at f=60, 212 at f=300), so the streams must be
  aligned or resampled before the hash is comparable.
- **3,000-frame follow-up (`samples5-long.json`):** same five titles, 3,000
  frames, checkpoints 60/300/1000/3000, no images. Lemmings matched the frame
  hash at all four checkpoints despite PC drift. Wolfenstein and Alone had
  transient frame-hash mismatches (Wolfenstein f=300; Alone f=1000) and recovered
  by f=3000. **Road Rash and Space Ace stayed visibly divergent**: f=1000 and
  f=3000 images show different animation frames/scenes, not a rendering error.
  A ±60-frame offset probe on Road Rash found **no neighboring hash match**, so
  the divergence is larger than one second of fields or the frame selection
  differs. CD command counts stayed close but not exact (Road Rash 611/598 at
  f=1000; 851/836 at f=3000). This is the first evidence that separates
  "PC drift with matching video" from "visible divergence" and gives CORE-04 and
  CORE-13 a concrete lead.
- **Full CD command sequence (`cdCommands`):** the final-checkpoint opcode
  sequence localizes the first divergence beyond count drift:
  - Lemmings command 105: 5DO `0x10` (READ_DATA) vs Opera `0x83` (READ_ID);
    5DO 364 opcodes, Opera 352.
  - Road Rash command 559: same pattern; 851/836.
  - Wolfenstein command 389: same pattern; 862/861.
  - Alone command 433: equal counts (932/932) but a shifted `0x10`/`0x83`.
  - Space Ace: prefixes match for 348 commands; 5DO has one extra `0x10`.
  This localizes CORE-04 to READ_DATA completion/read-ahead: after a few
  READ_DATA commands, Opera returns to READ_ID polling while 5DO keeps issuing
  READ_DATA. The earlier transcript-only build used a 7x byte count; the current
  export counts one opcode per seven-byte packet.
- **Panel generator:** `panel --from benchmarks/diff/full.json --out
  benchmarks/diff/panel50.json --count 50` generated a 50-title panel from the
  594-disc manifest. It selects evenly spaced titles (first and last included),
  preserves roots/BIOS/machine options, clears per-title frame overrides and
  allowlists, and applies the TEST-07 comparison policy. `validate` accepts it.
  The full panel has not been run because the `J:`/`G:` corpus is not mounted on
  every machine.
- **Tests:** 1,881 pass. New coverage: `HarnessCommonTests` (default seed, manifest
  hex seed, override precedence, random rejection), `DiffComparerTests`
  (CPSR gate, CD count/hash gate, full CD sequence divergence/prefix, sample
  tolerance, earliest first divergence), `CdromTranscriptTests` (issue-time
  hash/count, opcode list, and reset), and `DiffManifestBuilderTests` (panel
  selection, policy, and count edge cases).
- **Limitations:** five titles, not the 50-title panel; no scripted input yet; the
  audio hash is informational. See `DifferentialHarness.md` §8/§9 and
  `ImplementationPlan.md` TEST-07.

#### 1.1ax TEST-07 exact clock and 50-title panel (2026-11-06)

This entry supersedes the clock and first-divergence claims in 1.1aw. Both
statements were measurement artifacts of 5DO's 60.00 Hz NTSC clock:

- **Corrected CPSR reading:** `0x600000d3` vs `0x800000d3` differ in the N/Z/C
  condition flags (bits 31-29). The FIQ-disable bit (bit 6) is set in both
  values. The frame-60 PC/CPSR difference is a frame-boundary phase sample, not
  evidence of an FIQ-ordering bug.
- **Exact NTSC field rate.** NTSC now runs at 60000/1001 (208,541 cycles per
  field at 12.5 MHz) instead of 12,500,000/60 = 208,333. The DSP sample clock
  therefore produces 44,145 samples at frame 60 vs Opera's 44,144 (was 44,101),
  220,728 vs 220,720 at frame 300 (was 220,508/220,720), and 2,207,289 vs
  2,207,207 at frame 3,000. Every one of the 50 panel titles is within **9
  samples** at frame 300.
- **Rational VDL accumulator.** The VDL clock no longer adds the per-batch
  rounded 8.24 ARM fraction, which ran the scanline clock ~0.09% fast. Quartz
  accumulates `cycles * fieldLines * fieldRateNumerator` against
  `armClock * fieldRateDenominator`; 60 NTSC fields produce exactly 15,780
  scanlines. Quartz state version 4 stores the exact accumulator; v1-3 states
  convert their 8.24 fraction on load.
- **50-title panel (`artifacts/diff/test21-panel50/report.json`).** 50/50
  captured, **0 errors**. **32/50 titles match every frame hash** at frames
  60/120/300; 17 match one of three, and one bonus disc (`Icebreaker II`) has no
  video. **49/50 match the CD command count at frame 60** (delta -1..0); at
  frame 120 14/50 match (delta -2..0) and at frame 300 24/50 match (delta
  -2..+4). The first divergence is PC at frame 60 on 48/50 titles.
- **Instruction parity (new).** The reference core exports
  `sg_debug_arm_instructions`; the harness records it beside 5DO's
  `instructions`. At frame 60 Opera's absolute count is **89,338-90,063
  instructions higher** on all five sample titles (Lemmings 5,383,387 vs
  5,472,729), while the sample counts match. The offset is already present at
  frame 1 and stays fixed; the **per-frame retirement rate matches within 0.1%**
  over 240 frames on 4/5 titles, with Lemmings diverging only where its CD path
  diverges. This is a startup/first-field capture offset, not a cycle-model
  error, so it does not implicate CORE-01. FreeDO N=4 ARM timing is still far
  worse (3,855,498 instructions).
- **CD cycle stamps (new).** The debug core exports
  `sg_debug_cd_cycle_at`, recorded at the exact command boundary
  (`cmd_idx == 0`, also fixing the old byte-modulo-seven transcript for
  one-byte ABORT packets). The first 105 Lemmings opcodes match, but 5DO reaches
  command 104 at cycle 57,736,851 vs Opera's 57,621,696 (**+115,155 cycles,
  ~9.2 ms**). Road Rash +16,680, Space Ace +80,866, Wolfenstein +13,343, Alone
  +15,163 at their last common command. The remaining CORE-04 lead is a
  cadence/READ_DATA-completion difference, not the command table.
- **3,000-frame recheck.** With the exact clock, Space Ace matches Opera's
  frame hash at 3,000 (`0x46916c61`). Wolfenstein (`0x175b8fe4`), Alone
  (`0x175b8fe4`), and Lemmings (`0xebdb01ca`) also match at 3,000. Road Rash
  still diverges at 1,000 (`0x63165fe3` vs `0xfefd249a`) and 3,000
  (`0xd5895ad5` vs `0x0528251f`). The blanking/background fix did
  not change these long-run keys.
- **Tests:** 1,885 pass. New coverage: exact-rational frame cycles, 60 fields =
  15,780 scanlines, sample count 44,144 +/- one, state v4 round-trip, behavioral
  divergence classification, and CD cycle capture. `dotnet format` is clean.
- **VDLP blanking and background color (new).** Opera renders a black line when
  bitmap DMA is disabled; 5DO kept the previous field's pixels. `Vdlp.DoLine`
  now clears the visible pixels and background in both resolution paths. The
  background command parser also byte-swapped r/b and mixed the green channel;
  it now narrows the command's 8-bit r/g/b to the 5-bit line format used by the
  assembler and GPU. The green boot field became black, matching the reference's
  near-black; the remaining hash difference is Opera's 8-bit background
  precision (1,1,1) versus 5DO's 5-bit (0,0,0), not a game-visible defect.
- **Final long-run harness report (`artifacts/diff/test23-long/report.json`).**
  Same five titles, 3,000 frames, checkpoints 60/300/1000/3000, final build.
  Lemmings matches at all four checkpoints (`0x110e7dc5`, `0x110e7dc5`,
  `0x110e7dc5`, `0xebdb01ca`); Alone and Wolfenstein match at 60/300/3000
  (Wolfenstein's 1,000 also matches); Space Ace matches at 60 and 3,000
  (`0x46916c61`); Road Rash matches 60/300 but still diverges at 1,000
  (`0x63165fe3` vs `0xfefd249a`) and 3,000 (`0xd5895ad5` vs `0x0528251f`).
  Sample deltas stay under 100 at 3,000 frames (52-86), and the CD counts are
  within 1-13.

#### 1.1ay 50-title video-clean panel, instruction-phase triage, and VDL fixes (2026-11-07)

This entry supersedes the video and PC-phase claims in 1.1ax. The 50-title panel
now matches the reference on every frame hash, and every PC/CPSR difference is
measured as a frame-boundary instruction phase.

- **Panel command.** `FiveDo.DiffHarness.exe run artifacts/diff/panel50-local.json
  --out artifacts/diff/test43-panel50-bg --no-images --compare-cd
  --core artifacts/diff/opera-build-local/OperaCore.dll`, with the Release CLI
  built from the working tree, fixed seed 1488, accuracy profile,
  `cdSpeed=unbounded`, and `noGameFixes=true`.
- **Result.** **50/50 captured, 0 errors.** **50/50 titles match every frame
  hash** at frames 60/120/300 (up from 32/50). **50/50 first PC divergences
  instruction-align with Opera frame 59**; the residual is only **-55 to -256
  instructions**, while the same-frame delta is about **89,000**. The only
  remaining behavioral divergence is `cdCommandCount`: 36 titles first differ at
  f=120 (1-2 commands in flight; all recover by f=300), 13 at f=300 (seven FMV
  titles at +3/+4 extra READ_DATA commands, six at -1/-2), and Icebreaker II at
  f=60.
- **Reason for the video change.** Two VDLP bugs were masking the reference
  match. The background register is 24-bit RGB; 5DO narrowed it to 5 bits and
  then expanded it, turning the reference's near-black `(1,1,1)` into
  `(0,0,0)`. The CPU assembler, `GpuPalette`, the OpenGL shader, and the
  Direct3D shader now all keep the full eight bits per channel. Separately, a
  zero VDL display-list word is a stop that retains the previous control word
  and bitmap (`opera_vdlp.c`); 5DO treated it as an entry and blanked the last
  visible scanline. The machine VDL frame section is version 3 and converts
  version 1-2 5-bit backgrounds on load.
- **Five-title panel.** `test39-vdlstop-samples5` matches **5/5 frame hashes**
  at 60/120/300, including Space Ace (`0x76175dc5` at f=120,
  `0xde7d0ba6` at f=300) and Wolfenstein 3D (`0x76175dc5` at f=120 and f=300).
- **3,000-frame panel.** `test44-long-bg`: Alone, Lemmings, Space Ace, and
  Wolfenstein match the frame hash at 3,000 (`0x175b8fe4`, `0xebdb01ca`,
  `0x46916c61`, `0x175b8fe4`); Road Rash still diverges at 1,000
  (`0x63165fe3` vs `0xfefd249a`) and 3,000 (`0xd5895ad5` vs `0x0528251f`).
  CD counts are Lemmings 365/352, Road Rash 851/836, Space Ace 349/348,
  Wolfenstein 862/861, and Alone 932/932. Alone and Space Ace have transient
  video mismatches at f=1000 that recover by 3,000.
- **Harness diagnostics.** Each report now records `pcPhaseFrame` and
  `pcPhaseInstructionDelta`; the Markdown/HTML tables show a Phase column, and
  the detail text names the aligned reference frame. ISO staging is atomic
  (`.tmp` + move), retries once after a transient CHD decompression failure, and
  a per-title capture exception becomes a title `Error` instead of aborting the
  panel. A `/tmp`-style partial ISO can no longer be reused by `--resume`.
- **Johnny Bazookatone check.** The zero-entry VDL stop does not change Johnny
  Bazookatone (USA) at 3,000 frames; the pre- and post-change 5DO hashes are
  both `0xa29ad2d1` (the title's reference hash remains `0xcf5644e7`, a
  pre-existing CORE-13 divergence).
- **Tests:** **1,916 pass**. New coverage: instruction-phase neighbor matching
  and summary counts, 24-bit background expansion in both palette paths,
  eight-bit background preservation, VDL frame state version 3 round-trip, and
  atomic ISO extraction. `dotnet format` is clean and InspectCode reports 0
  results.

- **CORE-04 READ_DATA validation (2026-11-07).** `CdromDevice.ReadDataCommand`
  now rejects an invalid MSF with MEI address error, rejects a transfer that
  starts at or runs past the last disc sector with MEI end address, and aborts a
  previous transfer before starting a new one. Three tests cover both error paths
  and the stale-sector abort. The five-title and 20th Century counts are
  unchanged. A separate oracle build with the current Opera
  transfer-completion read-status rule also produced the same counts, ruling out
  the local oracle's first-sector publication and past-end reads as the cause of
  the residual FMV cadence; the next lead is the one-field boot phase and the
  guest's FMV read loop.

#### 1.1az READ_DATA first-sector status, deadline accumulation, and per-command PC/instruction stamps (2026-11-07)

This entry supersedes the count-only conclusion at the end of 1.1ay. The new
per-command stamps show that the publication rule changes the boot-handoff
timing even when the 300-frame command count is unchanged.

- **Oracle/5DO instrumentation.** The debug core exports
  `sg_debug_cd_pc_at` and `sg_debug_cd_instructions_at`; `CdromCommandTranscript`
  records `IssuedProgramCounters`/`IssuedInstructions` at the same command
  boundary as the cycle stamp. `--cd-commands` now writes
  `opcode cycle pc instructions`, and captures carry
  `cdCommandPcs`/`cdCommandInstructions`.
- **20th Century probe.** `artifacts/diff/test51-20th-boot-probe` (before) and
  `test52-20th-first-sector` (after), 300 frames, accuracy profile, unbounded
  CD speed, `artifacts/diff/opera-build-pc/OperaCore.dll`. At command 50 (the
  last boot READ_DATA to READ_ID handoff) 5DO spent **+207,707 cycles /
  +86,511 retired instructions** with the same guest PC (`0x00022140`) as the
  reference. Publishing POLST with the first queued READ_DATA sector, matching
  `cdrom_data_publish_read_status_if_ready` (`data_len != 0`), reduced the
  deltas to **-818 cycles / -376 instructions**. The f=300 command-104 cycle
  delta fell from **+324,027** to **+111,990**.
- **Deadline accumulation.** Each later READ_DATA sector now adds one
  sector-time to the previous deadline (`cdrom_data_schedule_next`) instead of
  re-basing to `now + sector_cycles`. `OperaCycleBased_AccumulatesSectorDeadlinesWhenTheGuestDrainsLate`
  covers a half-sector late drain.
- **No video regression.** `test53-samples5-first-sector` keeps **5/5 frame
  hashes** at 60/120/300 on the five-title sample; `test57-samples5-x2-final`
  keeps **5/5** at the stock 2x drive speed. `test56-long-first-sector` keeps the
  established 3,000-frame result: Alone, Lemmings, Space Ace, and Wolfenstein
  match the final frame hash, Road Rash still diverges, and the CD counts are
  Alone 932/932, Lemmings 365/352, Road Rash 851/836, Space Ace 349/348, and
  Wolfenstein 862/861. 20th Century (`test58-20th-3k`) matches all four video
  hashes through 3,000 frames and ends at CD 332/311. The 50-title count gate is
  unchanged at 300 frames; the improvement is in cycle/instruction phase, not
  in the checkpoint command count.
- **50-title confirmation panel.** `test55-panel50-first-sector` captured
  **50/50 titles with 0 errors** and **50/50 match every frame hash** at
  60/120/300 using `artifacts/diff/opera-build-pc/OperaCore.dll` (MD5
  `53c26d4cb701e3d6e3bb28e877cd502b`). **48/50 first PC divergences align with
  Opera frame 59** and **2/50 with frame 119** (those two matched at f=60). The
  first behavioral divergence is still only `cdCommandCount`: **36 at f=120, 13
  at f=300, 1 at f=60** (Icebreaker II), identical to test43. One title hit a
  transient CHD read error in the first pass; `--resume` retried it and the
  final report is error-free.
- **Tests:** **1,919 pass in Debug and Release**. New coverage: first-sector
  POLST publication, accumulated deadlines, and PC/instruction capture in the
  CD transcript. `dotnet format` is clean and InspectCode reports 0 results.

#### 1.1ba Frontend fullscreen launch argument (2026-11-07)

`-f`, `-fullscreen`, and `--fullscreen` are equivalent. `Program.IsFullscreenRequested`
has a unit test, and `--smoke-test --fullscreen` now applies the launch mode
before writing the marker:

```text
FRONTEND SMOKE OK 1.4.0
windowState=FullScreen
```

The normal smoke run records `windowState=Normal`; the marker's first line is
unchanged for existing CI consumers. **1,919 tests pass.**

#### 1.1bb CD transcript classification and cadence-step triage (2026-11-07)

The differential harness now classifies the final CD transcript and reports the
largest cadence step in the cumulative 5DO-minus-Opera cycle delta. `cdCadence`
carries the classification (`Equal`, `PrefixAhead`, `SequenceDiverged`), the
first mismatch, the last matched cycle/instruction delta, and the step's opcodes,
cycle jump, command-issue PCs, and retired-instruction jump. The Markdown and
HTML reports add a `CD cadence` column and detail line.

- **50-title panel (`test55-panel50-first-sector/report.json`).** **39 identical
  streams, 8 prefix-only, 3 sequence-shifted.** The three shifts are one READ_ID
  poll among READ_DATA commands: Chiki Chiki 111/112 (extra Opera READ_ID),
  Dragon's Lair 111/108 and Virtual Horror 110/107 (extra 5DO READ_ID).
  **24/50 titles have a step above 1,000 cycles; every one has the same
  command-issue PC on both engines** (17 at 60-100k, six at 20-60k, one >=100k).
  The 60-100k group is a single READ_DATA-to-READ_DATA step where 5DO retires
  about 32k more instructions in the same guest path.
- **Five-title run (`test60-cadence-samples5/report.json`).** Alone 361/361
  (`+379` cycles at the last command), Road Rash 395/395 (`+468`), Wolfenstein
  341/341 (`-345`), Lemmings 109/105 with one `+22,834` step at command 51
  (PC `0x00022140` both sides, `+8,242` instructions), and Space Ace 168/168
  with one `+80,567` step at command 164 (PC `0x0002aa18` both sides, `+32,330`
  instructions).
- **Register trace (`--cd-register-trace`, 2026-11-07).** The new trace records
  every CD command write, poll write/read, status read, data write, and empty
  data read with cycle and PC. Space Ace drains the READ_DATA status by cycle
  58,934,229, then has **no CD register access from 58,935,434 to 59,173,228**
  (237,794 cycles); command 164 follows at 59,174,910. Lemmings drains all 12
  READ_ID status bytes by 29,431,952, then has **no CD access until 31,599,968**
  (2.17M cycles). Both large cadence steps are guest waits on a non-CD source
  (timer/VBlank), not CD readiness. This moves the residual cadence lead from
  CORE-04 to CORE-07.
- **Interpretation.** The command table matches on 47/50 panel titles; the
  residual `cdCommandCount` difference is guest wait-loop cadence, not a
  divergent CD command/status model. The next measurement is a CLIO
  timer/VBlank trace around the step. `benchmarks/diff/samples5.json` now
  resolves the local corpus at `J:/Panasonic 3DO`.
- **Tests:** **1,922 pass**. New coverage: cadence-step detection with matching
  PC and instruction jump, sub-threshold step suppression, transcript-kind
  assertions for equal/prefix/diverged streams, and CD register-trace output for
  command/poll/status accesses. `dotnet format` is clean.

#### 1.1bc Frame-boundary parity and checkpoint capture order (2026-11-07)

Two independent defects produced the universal frame-60 PC/CPSR phase:

- **Capture order.** `OperaCoreHost` stored the checkpoint frame number in the
  video callback but finalized the sample at the *next* callback. That read the
  ARM PC/CPSR/instruction count and the CD status after the following field had
  executed, while `_pcm` already held the audio through the checkpoint field.
  The harness now captures ARM/CD state in the checkpoint's own video callback
  and fills the audio hash when that field's audio callback completes.
- **Field boundary.** `FiveDoMachine.RunFrame` stopped when the rounded
  ARM-cycle budget (208,541 cycles) elapsed. Opera stops when the scanline
  counter reaches `opera_region_scanlines()` (263 lines for NTSC), carrying the
  remaining cycles in `g_FRAME_CYCLE_REMAINDER`. The last 16-cycle batch
  overshoot was discarded, so 5DO accumulated about 3.3 extra retired
  instructions per field. `RunFrame` now ends on a change of
  `Quartz.VdlFieldIndex`, with a two-field safety cap.

Five-title sample (`test63-line-boundary/report.json`, debug core
`opera-build-pc`, MD5 `53c26d4cb701e3d6e3bb28e877cd502b`):

| Frame | Retired-instruction delta (Opera − 5DO) | Notes |
|---|---|---|
| 60 (5 titles) | **8-17** | was ~89,000 before the capture fix, ~219 after it |
| 120 (5 titles) | **24-84** | PCs match within one instruction |
| 60 (50 titles) | **11-20** | average 15.3; 50/50 frame hashes |
| 120 (50 titles) | **23-2,223** | most titles around 200; 50/50 CD count match |
| 300 (50 titles) | CD cadence only | 11 titles: 8 count, 3 one-command sequence |

The 50-title confirmation panel (`test64-panel50-line-boundary/report.json`)
captures **50/50 with 0 errors** and **50/50 frame hashes**. The CD count
matches on **50/50 titles at f=60 and f=120**, down from 36 first divergences
at f=120; the first behavioral divergence moved to **11 titles at f=300**
(8 `cdCommandCount` differences and 3 one-command `cdCommands` sequence
differences). The other **39/50 titles are phase-only** at the checkpoints.
The 3,000-frame showcase keeps **4/5 video matches** (Road Rash is the only
frame-hash divergence) with CD counts Lemmings 365/352, Gex 548/547, Road Rash
851/836, Wolfenstein 862/861, and Alone 932/932 (Alone's sequence hash differs
but the video matches).

The residual is below one 16-cycle batch. This supersedes the earlier
interpretation that 5DO frame 60 aligns with Opera frame 59; that one-field
offset was a harness sampling-order bug. `DiffComparer` now labels a same-frame
delta of at most 256 retired instructions as same-frame phase
(`pcPhaseFrame` = the checkpoint frame), so future reports carry
`pcPhaseTitles` for the small residual instead of leaving it untriaged.

The first remaining behavioral divergence on Lemmings is still the CD cadence
step between commands 50 and 51: the READ_ID-to-READ_ERROR wait is **2,169,618
cycles** in 5DO and **2,146,784** in Opera (+22,834). `--fiq-trace` has **no FIQ
events** and `--cd-register-trace` has **no CD accesses** during the wait.
`--clio-timer-trace` shows timer 14 underflowing **209 times** at roughly 10,400
cycles per period; the Opera wait is consistent with a roughly 1% shorter
period. `--clio-timers opera` changes the period to about 12,400 cycles and
shifts the boot timeline, so the opt-in Opera scheduler is not the fix. The
next measurement is the reference timer-14 period/slack (CORE-02).

**Tests:** **1,923 pass**. New coverage: `RunFrame_EndsOnTheVdlFieldBoundary`
runs 60 frames and asserts the VDL field index changes exactly once per frame
and the executed cycle count stays within 64 cycles of the exact budget.
`dotnet format` is clean.

### 1.1az CLIO timer/read trace and CD FIQ parity (2026-11-08)

The CORE-02 follow-up added reference-side CLIO timer, read, XBUS-select/poll, and
FIQ-write instrumentation (`sg_debug_timer_*`, mirrored by the harness
`--timer-trace`) and a 5DO `--clio-read-trace`. Both engines now write
`clio-timer` and `clio-read` lines with frame, ARM cycle, and guest PC stamps.

The timer-14 period is **not** the residual. On Lemmings the accuracy profile
selects the Opera scheduler in both engines, and the timer-14 underflows are
**12,384 cycles apart in Opera and 12,396 in 5DO** (the small difference is the
16-cycle guest batch), with a constant ~285-cycle phase offset. The READ_ID to
READ_ERROR wait is still 2,169,618 cycles in 5DO and 2,146,784 in Opera
(+22,834), but the instruction delta is +8,694: the guest runs a data-dependent
copy/decrypt loop between the commands, not a timer or CD-readiness wait. The
first 0x118 (timer 3 counter) read after READ_ID is 29,491,640 in 5DO and
29,469,632 in Opera, and the last reads before READ_ERROR are identical
(`0x118 = 0x368` at PC `0x00014ce0`). The residual is therefore guest work, not
the CLIO period; it is tracked under CORE-13/CORE-04.

The trace exposed two real reference-parity bugs:

- **CD poll enables.** Opera resets the CD poll to `CDROM_POLL_INTEN_MASK`
  (`0x07`) and latches `POLRE` on the boot disc access (observed `0x87`).
  5DO reset to `0x80` only, so the guest's read-modify-write
  (`read 0x540`, `write 0x540`) cleared all three enables. After the fix the
  guest writes `0x87`, the CD publishes `0x17` for READ_ID, and the reference
  and 5DO both show FIQ reason bit 2 at 28.78M cycles.
- **Level-held XBUS FIQ.** Opera's `opera_xbus_tick` asks every device for
  `XBP_FIQ` each batch; 5DO only raised FIQ 4 on sector publication. The machine
  now re-raises FIQ 4 while `Xbus.FiqPending` in `OperaCycleBased` mode.

The combination also exposed the old READ_ID media-access heuristic: with the
enables restored, its `POLMA` bit became a permanent level FIQ, and Space Ace's
3,000-frame hash moved off Opera's `0x46916C61`. The A/B matrix on Space Ace was:
poll fix only match, level FIQ only match, both fixes diverge, both fixes minus
the heuristic match. The heuristic is retired; Road Rash's 3,000-frame hash
stayed `0xD5895AD5` throughout, and the 5-title sample keeps 5/5 frame hashes.

Evidence: `artifacts/diff/test70-timer-reads` through
`test91-panel50-heuristic-retired` (local corpus, debug core
`opera-build-timers/OperaCore.dll`). The 50-title panel
(`test91-panel50-heuristic-retired/report.json`) captures **50/50 with 0 errors**,
**50/50 frame hashes** at 60/120/300, **49/50 same-frame PC phase**, and
**38 phase-only** titles. It improves **Daedalus Encounter to a full match**; the
remaining **11 first behavioral divergences are CD-only at f=300** (8 count,
3 one-command sequence). Dragon's Lair remains 111/108. The five-title sample
keeps the established 5/5 frame hashes and 4/5 phase-only statuses; Lemmings
remains the CD-count outlier (109/105 at f=300) and Space Ace its 168/168 command
stream with the +80,567 cadence step. The 3,000-frame sample
(`test92-samples5-long-final`) keeps **4/5 video matches** (Alone, Lemmings,
Space Ace, Wolfenstein); Road Rash remains the only video divergence. Tests:
`CdromDeviceTests` Opera-poll reset/READ_ID, `XbusTests.FiqPending`, and
`ClioTests.ReadTrace` cases; **1,925 pass** (one unrelated allocation test is
flaky under load and passes alone). `dotnet format` and InspectCode are clean.

### 1.1ba GPU HQx rule-table passes (2026-11-08)

HQx 2x/3x/4x now runs as a shared GPU rule-table pass in OpenGL/GLES,
Direct3D 11, and Vulkan. The compact table is generated from the 4DO
hq2x/hq3x/hq4x sources and checked in; the CPU `HqxFilter` remains the reference
oracle. The rule table is validated independently and cross-checked against the CPU
path at all three scales, and the synthetic probe frames are pixel-identical on the
Direct3D 11 and Vulkan readback paths. On the RTX 4070, 4K HQx presentation measures
**0.14-0.34 ms** per frame and the GPU pass **0.09-0.17 ms**, down from
**6.82/10.93 ms** CPU-bound. The opt-in WGL and ANGLE GL probe also passes the HQx
rule-texture path without fallback.

The same increment fixes the remaining panel-wide video divergence: the 3DO
background is kept as 24-bit RGB through the CPU assembler and all GPU palette
shaders, and a zero VDL display-list word is a stop that retains the previous
bitmap. The 50-title panel remains **50/50 frame hashes** at frames 60/120/300 with
**0 errors**. `RunFrame` ends on the reference 263/312-line field boundary, the
harness samples Opera's ARM/CD state in the checkpoint's own callback, and the CD
poll/FIQ/READ_DATA parity fixes are recorded in 1.1az. **1,939 tests pass**; build,
format, and InspectCode are clean.

### 1.1bd TEST-07 audio gating, scripted input, and the nightly baseline (2026-11-08)

The cumulative audio hash is now part of the 300-frame differential gate. The
harness compares it only when both engines produced the same sample count; a
count difference is reported as
`cumulative hash not comparable: sample delta ... (reference 16.16 field-rate
quantization, 1.214 ppm)` instead of a waveform difference. A hash difference at
an aligned count is still a hard failure. The report adds
`Audio hashes aligned (all checkpoints)`, `Audio lag (sample count)`, and
`Audio content diverged` summary rows plus an `Audio aligned` HTML card.

The alignment probe (`benchmarks/diff/audio-probe.json`, Lemmings, 3,000 frames)
measured:

| Frame | 5DO samples | Opera samples | Delta |
|---:|---:|---:|---:|
| 60 | 44,144 | 44,144 | 0 |
| 120 | 88,288 | 88,288 | 0 |
| 300 | 220,720 | 220,720 | 0 |
| 600 | 441,441 | 441,441 | 0 |
| 1,000 | 735,735 | 735,735 | 0 |
| 2,000 | 1,471,470 | 1,471,471 | +1 |
| 3,000 | 2,207,205 | 2,207,207 | +2 |

5DO follows the exact `60000/1001` rate (59.940059940 Hz). OperaCore's 16.16
constant is `3,928,227/65,536` (59.939987183 Hz), **1.214 ppm lower**; a field is
0.253 ARM cycles longer, or 0.000893 samples per field. The predicted drift at
3,000 frames is 2.68 samples, matching the measured +2. This is the reference's
clock quantization, not a 5DO sample-clock error, so 5DO does not copy the
constant.

The 50-title panel (`artifacts/diff/test93-panel50-audio/report.json`, local
corpus, debug core `opera-build-timers/OperaCore.dll`) gates audio and captures
**50/50 titles with 0 errors**, **50/50 frame hashes**, and **150/150 audio
hashes** at frames 60/120/300. The 11 CD-only first behavioral divergences at
f=300 remain; all other titles are PC/CPSR phase-only.

Scripted input is wired through both engines. `benchmarks/diff/scripts/menu-advance.txt`
is a generic menu script (Start and A with gaps); `samples5-input.json` runs the
five local titles for 900 frames. Results
(`artifacts/diff/test94-samples5-input/report.json`):

- **5/5 frame hashes at 60/300/600**; every title matches the reference video
  through the first six seconds of input.
- The script reaches the guest: 5DO output changes at f=600 for Space Ace and at
  f=900 for Alone, Lemmings, Road Rash, and Wolfenstein 3D.
- The no-input control (`test96-samples5-noinput`) matches the same checkpoints,
  so the 60/300/600 matches are not from an ignored script.
- Road Rash's f=600 video divergence reproduces with no input
  (`test95-roadrash-noinput`), so it is not input-induced.
- At f=900 the reference is one sample ahead on all five titles, so the audio
  hash is reported as the alignment state. Alone's f=900 frames are the same
  dark transition/noise screen in both engines; the pixel hash differs but the
  visible output does not.

The nightly workflow (`diff-harness.yml`) now runs the showcase with `--force`,
uploads `report.html`/`report.md`/`report.json`, and compares the fresh report
against `benchmarks/diff/baseline/showcase-report.json`. A changed 5DO field
fails the job; a baseline-known divergence (Road Rash at 3,000 frames) does not.
Generate the baseline with
`FiveDo.DiffHarness baseline --current <report.json> --write <baseline.json>`.

Tests: audio content/lag comparison, the report audio summary, and baseline
write/compare; **2,043 pass**. `dotnet format` and InspectCode are clean.

### 1.1be CORE-04 CD poll reset parity and the 900-frame cadence probe (2026-11-08)

Opera's `opera_cdrom_set_poll` treats POLREMASK (`0x08`) as a **one-shot FIFO
reset** and stores only the three interrupt enables (`0x07`) in the poll low
nibble. It also does not re-latch POLRE when the reset bit is released. 5DO stored
the whole control nibble, so a guest write of `0x08` left the reset bit asserted;
`SetCommand`, `GetStatus`, `GetData`, and `Tick` then dropped or returned zero
until the guest wrote poll again. `CdromDevice.SetPoll` now masks the stored
enables, never persists `0x08`, and no longer relatches POLRE on release. The
defensive reset gates were removed; the load-state migration still applies
`LocalReset` to old states that stored `0x08`.

New tests: `ResetControlBitDoesNotPersistInPoll`,
`ReleasingResetDoesNotLatchMediaAccess`, the updated
`LocalResetClearsTransferWithoutGatingCommands`/`MediaAccessLatchIsWriteOneToClear`,
and `Transcript_DoesNotRecordCommandParametersAsOpcodes` (a READ_DATA frame byte
`0x16` is a parameter, not an opcode). The 5-title 300-frame sample is unchanged:
**5/5 frame hashes**, Alone 358 commands, Lemmings 109, Road Rash 391, Space Ace
168, Wolfenstein 341, and Lemmings' 300-frame hash is still `0x110E7DC5`.

A 20th Century register trace (`artifacts/cdreg-20th.txt`) shows the guest writes
poll `0x87` once and then `0x07`/`0x35`; it never writes `0x08`, so this fix is
not the `109/105` cadence cause. The new `benchmarks/diff/cd-cadence.json` probe
runs the 11 panel titles that first diverge on CD to 900 frames. The count gap
grows: 20th Century **231/211**, Creature Shock 242/241, ESPN Fitness 166/154,
Dragon's Lair 169/159, Life Stage 143/131, Pebble Beach 179/167, Virtual Horror
166/155, Woody 140/128; Foes of Ali (288/287) and N.O.B. (245/244) are
prefix-only, but both also show an aligned-count audio content divergence at
f=600. The first opcode mismatch is 5DO `0x10` (READ_DATA) versus Opera `0x83`
(READ_ID) on eight titles (Virtual Horror is the reverse), so the residual is a
real guest CD read-schedule difference that reaches the audio stream, not a
300-frame in-flight artifact.
**2,043 tests pass**; build, format, and InspectCode are clean.

### 1.1bf CORE-04 CD register trace and status/metadata parity (2026-11-08)

The debug reference core now records every CD command byte, poll write/read, status
read, and data read with cycle and PC (`sg_debug_cd_register_*`), and the differential
harness writes matched `fivedo.cdreg.txt`/`opera.cdreg.txt` files with
`--cd-register-trace`. 5DO records `datr` for every non-empty data read in addition to
`datr_empty`.

On 20th Century Video Almanac (290 frames, unbounded speed, accuracy profile) the
command packets, status bytes, and 2048-byte sector data are **identical through command
105**, the last command before the sequence divergence; the first mismatch is command
106 (5DO `READ_DATA` vs Opera `READ_ID`). The trace exposed four reference divergences
now fixed:

- The XBUS 2x status bit: `MEI_CDROM_DOUBLE_SPEED` is `0x80`, not `2`, and
  `cdrom_mode_reset` starts the drive at double speed. The drive now reports `0xE3`
  from reset, the guest's MODE SELECT page 3 byte drives the bit, and the stored mode
  is re-applied on inject.
- `EffectiveSpeed` follows `cdrom_effective_speed`: unbounded stays unbounded,
  configured 1x stays 1x, and any configured speed above 1x drops to 1x while the guest
  has selected single speed. The overhead compensation follows the effective speed.
- The readable-disc limit is the 3DO volume header's `volume_block_count` (sector 0,
  offset `0x50`, big-endian), not the physical image size. 20th Century declares
  327,168 blocks in a 327,320-sector image; READ_DISC_INFO and the READ_DATA end checks
  now match the reference.
- TOC control bytes include the Q-position bit (`0x10`), and READ_SESSION_INFO returns
  the reference's 8-byte single-session payload.

The CD-ROM save-state section is version 5 for the guest speed mode and readable limit.
The confirmation panel (`artifacts/diff/test110-panel50-metadata/report.json`, 50 titles,
300 frames, debug core `opera-build-timers/OperaCore.dll`) captures **50/50 titles with
0 errors**, **0 frame-hash divergences**, **150/150 aligned audio fields**, **39
phase-only** titles, and the same **11 CD-only first behavioral divergences** at f=300.
The remaining 20th Century difference is guest sleep time (6 frames in 5DO vs 60 in
Opera) with matching CD values, so the residual is not the CD register contract; the
next measurement is the wake source (FIQ/timer/SPORT). The 11-title `cd-cadence` panel
keeps the same first mismatch indices. **2,048 tests pass**; build and format are
clean. The local InspectCode host crashed before emitting a result in this session; the
prior complete run was clean.

### 1.1bg CORE-04/CORE-07 guest wake-source parity (2026-11-08)

The 5DO `--clio-timer-trace` now emits the same diagnostic events as the reference
debug core: FIQ generation (`event=fiqgen`), FIQ-register writes (`event=fiqwrite`),
XBUS select/poll (`event=xbussel`/`event=xbuspoll`), and XBUS FIQ edges
(`event=xbusfiq`, with the reference source code 1 tick, 2 poll tick, 3 built-in
command, 4 device command/poll, 5 built-in poll). The edge rule matches
`xbus_raise_fiq`: the event is written only while CD FIQ bit 4 is not already active.

The wake-source probe (`artifacts/diff/probe-20th-wake`, 20th Century Video Almanac,
290 frames, accuracy profile, unbounded CD speed) compares the 20th Century wait
directly:

- During the 57.8M-59.0M cycle interval both engines read the active-FIQ register
  **exactly 99 times**, with identical distributions: 38x `00000001`, 33x `80000001`,
  23x `80000801`, and 5x `80000003`. FIQ delivery, masks, and handler cadence are in
  lockstep.
- The guest is in the Portfolio OS idle loop at `0x205f4..0x20600` during the wait.
  The 5DO CPU leaves the loop on the VBlank FIQ at cycle 59,021,271 and issues
  `READ_DATA` at 59,063,402. Opera stays idle; its next command is `READ_ID` at
  70,080,576, 12.46M cycles later.
- On 900-frame captures (`artifacts/diff/probe-20th-wake-900`) the `READ_ID` media-poll
  cadence after the first poll is the same on both engines (Opera
  70.08M/82.59M/95.11M/107.62M/120.13M/132.64M; 5DO
  70.29M/82.80M/95.31M/107.83M/120.34M/132.85M, a +0.21M cycle phase). 5DO inserts
  `READ_DATA` bursts between the polls (59.06M, 59.12M, 61.56M, 64.07M, 66.57M,
  69.07M); Opera issues only the polls.

The residual is therefore **not** the FIQ/timer/SPORT wake source, the CD command
table, the CD status bytes, or the READ_ID payload (both return
`83 00 10 00 01 00 00 00 00 00 00 e3`). It is the guest file-system read-request
schedule: 5DO's loader continues to request sectors after command 104 while Opera's
loader stops and only runs the periodic media poll. A 2x A/B
(`artifacts/diff/probe-20th-speed2x`, 5DO `cdSpeed=2x` against the reference's
unbounded default) grows the per-command delta by exactly **81,246 cycles per
READ_DATA**, matching `cdrom_data_sector_cycles` (104,166 - 2,087); the sector-time
formula and the panel's unbounded setting are correct. The next measurement is the FS
read request and the CD task's wake queue, not the interrupt controller.

**2,051 tests pass** (three new trace tests); build and format are clean. A forced
harness capture now deletes the title's `nvram.ram` before the 5DO run, matching the
reference host's `.srm` deletion; a fresh-NVRAM control produced the same 108/105
command cadence, ruling out saved guest settings.

### 1.1bh TEST-08 unique corpus and 3-way compatibility comparison (2026-11-08)

The local collection is now inventoried by content, not by filename. `tools/corpus-inventory.py`
asks the 5DO CLI for each image's `gameId` (the MD5 of the first two 2048-byte sectors, the
same key the library and 4DO database use) and records the database metadata. On the current
`J:\Panasonic 3DO` plus `G:\MAME\MAME Software List CHDs\3do` collection:

- **1,371 disc images** (1,366 on `J:`, 5 on `G:`), **0 read errors**.
- **653 distinct game IDs** — the same count as the game database.
- **414 unique titles** after collapsing identical images and grouping regional revisions.
- **378-title game test set** after separating demo, magazine/sampler, hack/translation, and
  audio-only images.

`tools/generate-compat-comparison.py` matches the unique titles against the saved 4DO wiki
and the Phoenix (Arts-Union) list, then joins the 5DO sweep and manual grades. The result is
`docs/CompatibilityComparison.md`, with the full mapping in `docs/data/unique-corpus.csv` and
`docs/data/compatibility-comparison.json`:

| Metric | Result |
|---|---:|
| Unique titles | 414 |
| Game test set | 378 |
| Matched to 4DO | 232 of 241 reference titles |
| Matched to Phoenix | 246 of 302 reference titles |
| Matched to both | 194 |
| 5DO manual gameplay grades | 107 |
| 5DO automated loadability | 307 |
| 5DO untested | 0 |
| 5DO ahead of 4DO | 5 (Alone in the Dark, DinoPark Tycoon, Orbatak, Psychic Detective, Shootout at Old Tucson) |
| 5DO behind 4DO | 22 after Tier B batch 4 (8 initially; batches 1-4 turned unknown rows into explicit grades) |
| 5DO behind Phoenix | 25 after Tier B batch 4 (10 initially) |
| Loadability regressions | 0 |

**Phoenix is a 100% list, not a graded database.** All 302 entries are recorded at 100%, so
an unlisted title means *no data*. The useful comparison is the reverse direction: a title
Phoenix lists as working but 5DO cannot load is a regression.

The canonical test set is written to `artifacts/corpus/unique-testset.txt` for
`tools/compat-sweep.ps1 -FileList`. The 44 titles that were previously untested were run
at 3,000 frames with `-AllowUnsigned`: **40 rendered** and **4 had no video**
(`3DO Gamepack #1`, the audio-only `A&M Music Sampler`, `Evil Australians`, and the
`LameNES` emulator). All four are secondary media/homebrew, not retail game regressions,
and all 414 unique titles now have a 5DO status. This section is the evidence for
`TEST-08`; it does not replace the 50-title accuracy panel or the playability audit.

### 1.1bi TEST-06 Tier B batch 1: the ten comparison diffs (2026-11-08)

The first Tier B batch covers the ten titles where 5DO differed from 4DO or Phoenix. It is
a **5DO-only** pass: the question is whether the shipped emulator reaches and sustains
gameplay, and Opera is real-time paced. Runner: `tools/playability-sweep.py`; manifest:
`benchmarks/diff/tierb-behind.json`; script: `benchmarks/diff/scripts/tierb-10min.txt`.

Method: 36,000 frames (10 minutes at 60 Hz), default `compatible` profile, `panafz1` for
retail discs and `panafz10-patched` for the arcade CD-ROMs, captures at frames
600/3,600/18,000/36,000, and a fresh per-title NVRAM. The generic script advances menus
for the first minute and then rotates movement/action buttons.

| Title | What the captures show | Verdict |
|---|---|---|
| Battle Chess | Interactive chessboard at 3,600, 18,000, and 36,000; no crash | **Good** (promoted) |
| Crash 'n Burn | Black boot at 3,600; in-race HUD and car at 18,000 and 36,000 | **Good** (promoted) |
| Myst | Gameplay scene at 3,600, load menu at 18,000, gameplay scene at 36,000 | **Good** (promoted) |
| Olympic Summer Games | 100m at 3,600, discus at 18,000, high jump at 36,000 | **Good** (promoted) |
| Orbatak | Black boot at 3,600; arena match at 18,000 and 36,000 | **Good** (promoted) |
| Crime Patrol | Interactive Play/Rookie/1 Player/Calibrate menu at 18,000 and 36,000 | Playable: generic pad script cannot select a lightgun target |
| Mad Dog II | Live-action intro at 3,600 and 18,000; menu at 36,000 | Playable: needs a title-specific lightgun script |
| Guardian War | Battle scene at 3,600; save menu at 18,000; transition at 36,000 | Playable: generic script does not sustain the battle |
| Shootout at Old Tucson | In-game scene at 3,600; credits at 18,000 and 36,000 | Playable: gameplay reached, then script exits to credits |
| Slayer | Title/menu at 18,000 and 36,000; no character started | Playable: needs a title-specific script |

All ten runs completed with exit code 0 and `dspRunning: true`. The five promoted titles
were re-run against a stock BIOS with no RSA patch; all produced **13,243,230 samples**
(18,000 fields) with non-zero audio hashes. Crash 'n Burn's 18,000-frame WAV is non-silent
(peak **7,631**, RMS **1,190**, **0** clipped frames, 6.6% silence).

Result: the comparison moves from **8 `Behind` vs 4DO and 10 vs Phoenix** to
**4 `Behind` vs 4DO and 5 vs Phoenix**, with **0 loadability regressions**. (Batch 2
then converted seven more unknown rows into explicit `Playable` grades; see 1.1bj.)
The remaining five rows need title-specific input scripts, not emulator fixes; that is
the next Tier B increment.

### 1.1bj TEST-06 Tier B batch 2: 32 peer-flagged titles (2026-11-08)

Batch 2 was generated with `tools/build-tierb-manifest.py`: the next 32 titles where
**both** 4DO and Phoenix claim `Playable`/`Good` and 5DO had only automated loadability
evidence. The run used the same 36,000-frame generic script, `--bios-auto` (so the
database selected the BIOS and input device), and four parallel jobs. All 32 completed
with exit code 0.

**25 promoted to `Good`:** 3D Atlas, Alone in the Dark, Alone in the Dark 2, AutoBahn
Tokio, Ballz - The Director's Cut, Battle Pinball, BattleSport, BC Racers, Brain Dead 13,
Burning Soldier, Bust-A-Move, Cannon Fodder, Captain Quazar, Casper, Corpse Killer,
Coven, Cowboy Casino, Crayon Shin-chan, Creature Shock, Cyberdillo, Cyberia, D, Daedalus
Encounter, Defcon 5, and Demolition Man.

**7 kept `Playable`:**

| Title | Why it is not Good yet |
|---|---|
| 20th Century Video Almanac | Stays on the title screen; the generic script does not enter the almanac. |
| BladeForce | Stays on the Start New Game/options menu; no mission started. |
| Carrier - Fortress at Sea | Reaches the Carrier Battle Group info menu; gameplay not reached. |
| Club 3DO - Station Invasion | Interactive menu only; it is a media/demo disc. |
| DeathKeep | Shows the title, then a black screen at 18,000/36,000; needs a recheck without the generic script. |
| Dennis Miller - That's News To Me | Reaches the Players Association show menu; it is an FMV comedy disc. |
| Digital Dreamware | Reaches the music visualizer/title; it is a media disc, not a game. |

An 18,000-frame `--audio-hash` pass covered all 32 titles: every run produced
**13,243,230 samples** (Defcon 5: **15,876,000**, its PAL/field timing), a non-zero audio
hash, and `dspRunning: true`. The ledger is `docs/data/playability-grades.csv`.

Result: **43 titles now have a manual grade** (30 `Good`, 13 `Playable`). The `Behind`
count is now **10 vs 4DO / 12 vs Phoenix**, but that is better evidence, not a regression:
seven new `Playable` grades replaced unknown loadability rows, and every one has a
recorded reason. Batches 1-2 closed the unknown-review gap; the remaining work is the
seven title-specific scripts above plus the five batch-1 titles.

### 1.1bk TEST-06 Tier B batch 3: 32 more peer-flagged titles (2026-11-08)

Batch 3 used the same generator and 36,000-frame `--bios-auto` pass. All 32 completed
with exit code 0.

**24 promoted to `Good`:** DinoPark Tycoon, Doctor Hauzer, Doom, Dragon Lore, Dragon
Tycoon Edge, Dragon's Lair, Drug Wars, Escape from Monster Manor, FIFA International
Soccer, Flashback, Flying Nightmares, Foes of Ali, Gex, Gridders, Horde, Icebreaker,
Incredible Machine, Iron Angel of the Apocalypse, Iron Angel Returns, Jammit, Jikki
Pachi-Slot Simulator Vol. 1, Johnny Bazookatone, Last Bounty Hunter, and Lemmings
(Lemmings keeps its existing Fun 4 passcode gameplay evidence; the generic pass stops at
the title menu).

**8 kept `Playable`:**

| Title | Why it is not Good yet |
|---|---|
| ESPN Golf - Shot Making | Instructor video/lesson, not a playable round; instructional disc. |
| Family Feud | Stays on the Music/Speech/Sound/Rapid Play/Difficulty options menu. |
| Hell - A Cyberpunk Thriller | Stays on the title menu. |
| Insect War | Stays on the character-select screen. |
| John Madden Football | Stays on the Scouting Report/play-selection menu. |
| Jurassic Park Interactive | Reaches the Operations terminal map; in-park gameplay not confirmed. |
| Kingdom - The Far Reaches | Stays on the title menu. |
| Life Stage - Virtual House | Sample-menu/house content; it is a virtual-house disc. |

An 18,000-frame audio-hash pass covered all 32 titles with non-zero hashes and
`dspRunning: true`.

Result: **75 titles now have a manual grade** (54 `Good`, 21 `Playable`) and **339**
titles still have automated loadability only. The `Behind` count is **17 vs 4DO / 20 vs
Phoenix**, again because eight more unknown rows became explicit `Playable` grades. The
review gap is closing; the grade gap is now the real work.

### 1.1bl TEST-06 Tier B batch 4: the last 32 peer-flagged titles (2026-11-08)

Batch 4 was generated with `tools/build-tierb-manifest.py` and covers the last 32 titles
where **both** 4DO and Phoenix claim `Playable`/`Good` and 5DO had only automated
loadability evidence. The run used the same 36,000-frame generic script, `--bios-auto`,
and four parallel jobs. All 32 completed with exit code 0 and `dspRunning: true`.

**27 promoted to `Good`:** Lost Eden, Lost Files of Sherlock Holmes, Lucienne's Quest,
Mad Dog McCree, Mazer, MegaRace, Microcosm, Need for Speed, Novastorm, Out of This World,
OverDrivin', PaTaank, Pebble Beach Golf Links, Perfect General, Phoenix 3, Plumbers Don't
Wear Ties, PO'ed, Policenauts, Primal Rage, Psychic Detective, Quarantine, Real Pinball,
Return Fire, Rise of the Robots, Road Rash, Panzer General, and Quarterback Attack.

**5 kept `Playable`:**

| Title | Why it is not Good yet |
|---|---|
| N. O. B. - Neo Organic Bioform | Stays on the Mode Select menu; the generic script does not start Survive/Versus. |
| Off-world Interceptor | Stays in the vehicle upgrade/shop menu; no mission launched. |
| Olympic Soccer | Stays on the team-select and title menu; no match started. |
| PGA Tour 96 | Stays on the Main Menu; the generic script does not start a round. |
| Return Fire - Maps O' Death | Stays on the expansion title/box-art screen; it is an add-on disc. |

Three follow-up checks changed or confirmed grades:

- **Panzer General** was `Playable` in the generic pass. A title-specific
  `benchmarks/diff/scripts/tierb-panzer-start.txt` script confirmed `START GAME` with the
  A button and reached the scenario map with units at 9,000 frames, so it is `Good`.
- **Quarterback Attack** was `Playable` in the generic pass. A title-specific
  `benchmarks/diff/scripts/tierb-quarterback-start.txt` script moved from Skill Level to
  `KICKOFF`, confirmed it, and reached football gameplay (scoreboard and play select) at
  20,800 frames, so it is `Good`.
- **Real Pinball** showed a nearly black late frame in the generic pass. A five-capture
  recheck (`artifacts/tierb-panel-4-realpinball-check`) showed the full table at frame
  30,000; the dark frame is the attract/transition view, not a render failure. It stays
  `Good`.

An 18,000-frame `--audio-hash` pass covered all 32 titles: every run produced
**13,243,230 samples**, a non-zero audio hash, and `dspRunning: true`
(`artifacts/tierb-panel-4-audio/summary.csv`). The ledger is
`docs/data/playability-grades.csv`.

Result: **107 titles now have a manual grade** (81 `Good`, 26 `Playable`) and **307**
titles still have automated loadability only. The `Behind` count is **22 vs 4DO / 25 vs
Phoenix**; all of the new rows are explicit `Playable` grades with a recorded reason or a
missing title-specific script, not loadability regressions. Five titles are now ahead of
4DO. The ~100-title Tier B target is met; converting the remaining `Playable` menus into
confirmed gameplay is the next grade-gap increment.

### 1.1bm TEST-06 Tier C: first gameplay-depth increment (2026-11-09)

Tier C targets the 25 titles still graded `Playable` after Tier B. The Tier B generic
script presses A early and often stops before the menu appears; the 3DO **C button is
the usual confirm/select button** in these menus. Added:

- `benchmarks/diff/tierc-panel.json` - the 25-title remaining-`Playable` gap.
- `benchmarks/diff/tierc-batch-3.json` and `tierc-batch-4.json` - the C-button and
  follow-up batches.
- `benchmarks/diff/scripts/tierc/` - title-specific start and gameplay scripts.
- `artifacts/tierc-baseline` - a 25-title baseline with the generic Tier B script;
  **25/25 completed** with exit code 0 and all captures written.

The scripts use C for menu confirmation, press it at the frame where the menu is
actually visible, and switch to A/B/directions for gameplay. A `Good` grade requires
reaching gameplay and completing the checkpoint window without a hang or crash.

**Promoted to `Good` in this increment (batch `tierc-1`):**

| Title | Evidence |
|---|---|
| Olympic Soccer | `tierc/olympic-soccer-play.txt`: ARCADE -> team select -> **FULL-TIME** at 18,000 frames; returns to the menu by 36,000. |
| John Madden Football | `tierc/john-madden-c2.txt`: C through the Scouting Report and play selection; live football field, players, and clock at 12,000/24,000/36,000 frames. |
| Crime Patrol | `tierc/crime-patrol-c2.txt`: C selects PLAY and 1 PLAYER; live-action lightgun scene at 48,000 frames. |
| Mad Dog II - The Lost Gold | `tierc/mad-dog-ii-c2.txt`: C selects Play and 1 Player; live-action stage at 48,000 frames. |
| Shootout at Old Tucson | `tierc/shootout-c2.txt`: skips the credits with C; live-action lightgun scene with the ammo HUD at 48,000 frames. |
| Guardian War | `tierc/guardian-war-play3.txt`: keeps the game in play after the opening battle; Goddess dialogue at 18,000 and the world-map character at 24,000/36,000 frames. |
| Hell - A Cyberpunk Thriller | `tierc/hell-play6.txt`: A activates the menu, three Downs select Start New Game, and A confirms; character select at 40,000 and 3D adventure gameplay at 44,000/48,000 frames. |
| Slayer | `tierc/slayer-play8.txt`: Create Character, Choose Face, and Dungeon Settings confirmed; first-person dungeon gameplay with map and HP/FD HUD at 80,000/90,000 frames. |

The CSV ledger now has **101 rows: 84 `Good`, 17 `Playable`**. The remaining `Playable`
rows are five media/reference discs (Club 3DO, Dennis Miller, Digital Dreamware, ESPN
Golf, Life Stage), the *Return Fire - Maps O' Death* data disc, and eleven game/script
gaps. The strongest remaining leads are BladeForce (3D mission/cinematic scenes at
24,000/36,000; interactive gameplay not yet confirmed), PGA Tour 96 (Player List, Pro
Info, and Golf Bag; bag confirm not scripted), N.O.B. (SURVIVE scene at 18,000), Insect War (3D content at
30,000), DeathKeep (late title menu), Kingdom (late title menu), Family Feud (two-stage
game options), and Jurassic Park (play-level screen). Carrier's briefing room appears
to be pointer-driven, so the scripted pad cannot select `Challenge!`; it stays
`Playable` with that reason.

**Fixed-script recheck (2026-11-09):** an early batch generator emitted a press and
its `None` release at the same frame. `InputScript.Parse` coalesces duplicate frames,
so the press could be discarded. Every affected script was repaired with an explicit
20-frame hold and the affected titles were re-run in `artifacts/tierc-fixed`,
`tierc-batch-7`, and `tierc-batch-8`. The corrected runs confirmed John Madden, Crime
Patrol, Mad Dog II, Shootout at Old Tucson, Guardian War, Hell, and Slayer, and
**withdrew the PGA Tour 96 promotion** because the fixed script stays on the Player
List. The paired BladeForce input/no-input probe now shows a real input effect, but both
runs only expose live-action cutscenes and return to the menu; BladeForce remains
`Playable`.

The Tier C workflow and grade rules are in
[`CompatibilitySweep.md`](CompatibilitySweep.md) 4.3.

### 1.1bn TEST-06 Tier C: remaining-lead probes (2026-11-09)

Batches 9-12 targeted the last `Playable` leads with longer windows, alternate confirm
buttons, a mouse-device probe, and paired input/no-input runs:

- **PGA Tour 96.** The C-driven path reaches the Player List, adds a pro (Stadler/Tom
  Kite/Brad Faxon), opens **Pro Info**, and reaches the **Golf Bag** screen. Confirming
  the bag cycles back to Pro Info instead of starting a round. Evidence:
  `artifacts/tierc-batch-10`, `tierc-batch-11`, `tierc-batch-12`.
- **Family Feud.** The options screen is reached, but Down/C toggles SPEECH and RAPID
  PLAY values and does not reliably reach DONE or the Game Options screen. Evidence:
  `artifacts/tierc-batch-9/family-feud-play6`.
- **DeathKeep.** Selecting Start Game plays the stained-glass intro and then a black
  screen at 44,000/48,000; no gameplay. Evidence:
  `artifacts/tierc-batch-9/deathkeep-play7`.
- **Kingdom - The Far Reaches.** A-only and repeated A/C title input start the intro and
  return to the title by 60,000/90,000; no gameplay. Evidence:
  `artifacts/tierc-batch-9/kingdom-play5`.
- **BladeForce.** The 60,000-frame input run still only exposes live-action cutscenes and
  returns to Main Options; the paired no-input run stays on the menu. Remains
  `Playable` as FMV-heavy content. Evidence: `artifacts/tierc-batch-5/bladeforce-*`,
  `artifacts/tierc-batch-9/bladeforce-play4`.
- **Carrier - Fortress at Sea.** The briefing room is unchanged with both the pad and the
  `1=mouse` device; the pointer-driven UI cannot be scripted with the current source.
  Evidence: `artifacts/tierc-batch-9/carrier-mouse`.

No grade changes came from these probes; the ledger stays **101 rows: 84 `Good`, 17
`Playable`**.

### 1.1bo TEST-06 Tier C: second gameplay-depth increment (2026-11-09)

The second increment added pointer state to the input-script format and re-checked the
menu leads whose earlier scripts pressed buttons before the menu was visible.

**Input-script pointer support.** `InputScript` now accepts one optional pointer token
per line after the pad buttons: `@mouse dx dy [left,middle,right,shift]`,
`@lightgun x y [trigger,option,reload,offscreen]`,
`@arcadegun x y [trigger,service,coins,start,holster,offscreen]`, and
`@trackball dx dy [start1,start2,coin1,coin2,service]`. `ScriptedPbusSource` applies
the state to every port configured with that device, keeps buttons held, and treats
relative mouse/trackball motion as a one-frame impulse. The parser and source are
covered by six new `InputScriptTests`. The reference `OperaCore` bridge is still
joypad-only, so pointer scripts are 5DO-only evidence.

**Promoted to `Good` (`tierc-2`):**

| Title | Evidence |
|---|---|
| Carrier - Fortress at Sea | `tierc/carrier-play5.txt`: the briefing room's pad path opens the trap menu (DAY/NIGHT/WEATHER TRAPS, PREFLIGHT BRIEFING), then starts a live trap approach with the 3D ocean, aircraft HUD, and a WAVE OFF glide-slope message at 8,000/14,000 frames. The earlier probe pressed buttons before the briefing room appeared, which is why it looked pointer-only. |
| Family Feud | `tierc/family-feud-play7.txt`: eight Down presses move from the options rows to DONE; the game-mode menu opens and FAMILY VS 3DO SYSTEM starts the show. Live questions, host, contestants, the $2,000/$3,000 bank, and the letter keyboard render at 9,000/12,000 frames. |
| Insect War | `tierc/insect-war-play5.txt`: Story Mode, character confirm, and match start reach the first-person HUD (timer, health bars, radar, crosshair) at 58,000/62,000 frames; the WARNING/explosion state follows. No crash through 72,000. |
| N. O. B. - Neo Organic Bioform | `tierc/nob-c2.txt`: SURVIVE starts and reaches the first-person corridor with the VITALITY HUD at 9,000 frames. The session later returns to MODE SELECT, and the script re-enters. No crash through 36,000. |

The four promotions and the BladeForce path are reproducible from
`benchmarks/diff/tierc-batch-13.json`:

```powershell
python tools/playability-sweep.py --manifest benchmarks/diff/tierc-batch-13.json `
  --out artifacts/tierc-batch-13 --jobs 4
```

At the end of this increment, the ledger was **101 rows: 88 `Good`, 13 `Playable`**.
Seven of the remaining `Playable` rows were media/reference/add-on discs (20th Century
Video Almanac, Club 3DO,
Dennis Miller, Digital Dreamware, ESPN Golf, Life Stage, and the Return Fire Maps O'
Death data disc). At the end of this increment, the six remaining game leads were
BladeForce, DeathKeep, Jurassic Park, Kingdom, Off-world Interceptor, and PGA Tour 96.
Jurassic Park's Operations hub shows
the pause menu's `TIME LEFT`/`LIVES LEFT` session state, but no in-park mini-game was
opened; PGA Tour 96 still cycles Golf Bag -> Pro Info, and Off-world Interceptor remains
in the pre-mission shop.

**DeathKeep differential (2026-11-09).** The Tier C black-screen lead is not a 5DO
defect: the reference OperaCore reached 48,000 frames with the same script and its
`f048000.bmp` capture is also pure black, while 5DO's `f048000.png` is black at the
same checkpoint. The only comparison field that diverged at 48,000 was the sample count
(35,315,280 vs 35,315,323, the documented 1.214 ppm reference-clock alignment). The
Start Game path therefore leads to a legitimate long black screen/load on both engines,
not a 5DO renderer or CD regression. Evidence:
`artifacts/diff/tierc-triage2/deathkeep-play7`.

**BladeForce differential (2026-11-09).** The reference core reaches the same Main
Options menu at 60,000 frames; the only comparison difference is the documented sample
count (44,144,100 vs 44,144,154). A new script (`tierc/bladeforce-play6.txt`) moves
Right to START NEW GAME, confirms the name entry, and plays the live-action intro and
character-platform cutscenes through 100,000 frames.
The menu/cutscene loop is therefore a content/script limit, not a 5DO input or renderer
bug; BladeForce stays `Playable` because no interactive mission was reached. Evidence:
`artifacts/bladeforce-play6`; `artifacts/diff/tierc-triage2/bladeforce-play4`.

**Kingdom differential (2026-11-09).** A 60,000-frame comparison
(`artifacts/diff/kingdom-triage-60k`) captures the same *Kingdom - The Far Reaches*
title screen on 5DO and OperaCore. The A/C intro loop is therefore a content/script
limit on both engines, not a 5DO boot or renderer defect; Kingdom stays `Playable`
because this script starts no scenario.

### 1.1bp P0 quality closure: BladeForce, Jurassic Park, Off-world, PGA Tour, and Alone (2026-11-09)

The P0 pass replaced the remaining generic menu scripts with title-specific boot
scripts. Every script is boot-absolute and reproducible from
`benchmarks/diff/p0-quality-batch.json`:

```powershell
python tools/playability-sweep.py --manifest benchmarks/diff/p0-quality-batch.json `
  --out artifacts/p0-quality --jobs 3
```

| Title | Script | Result |
|---|---|---|
| BladeForce | `tierc/bladeforce-mission-boot.txt` | The name-entry screen needs `A` to type a letter, `Down` to select **START GAME**, and `A` to confirm. The script then advances the Training Mission (65,000) and Recon Maps (66,000) screens and reaches the Supply Depot first-person mission at 70,000/80,000/90,000 frames. The HUD, gun, crates, and enemies render; no crash. Promoted to `Good`. |
| Jurassic Park Interactive | `tierc/jurassic-park-terminal-boot.txt` | From the Operations map, `R` selects **SECURITY SYSTEMS** and `A` opens **SECURITY TRACKING** at 42,000/52,000 frames. The terminal scene renders the park map and personnel markers. No in-park gameplay was reached, so the row stays `Playable` with the terminal gap closed. |
| Off-world Interceptor | `tierc/offworld-gameplay-boot.txt` | From the vehicle shop, `Down`, `Right`, and `A` open the loadout; `Up` selects **PLAY** and `A` launches the first mission at 12,000 frames. The 3D vehicle, chase HUD, and enemies render at 14,000/16,000; the run returns to the shop after vehicle loss without a crash. Promoted to `Good`. |
| PGA Tour 96 | `tierc/pga-round-boot.txt` | Golf Bag `B` opens Rules, `C` opens the Player List, three `Right` presses select the check mark, and `C` advances through Scoring, Course Selection, and Round. `C` starts **Hole 1** at 64,000 frames; the tee, scorecard, and golf HUD render at 66,000-80,000. Promoted to `Good`. |
| Alone in the Dark | `tierc/alone-room-boot.txt` | The intro reaches the room at 30,000-35,000 frames with the character, table lamp, and dog. `B` opens the **Actions** menu (`Fight`, `Open/Search`, `Close`, `Push`); movement and the monster encounter are visible at 34,000. Already `Good`; inventory/interaction evidence added. |

The ledger moved from **101 rows: 88 `Good`, 13 `Playable`** to
**101 rows: 91 `Good`, 10 `Playable`**. The remaining `Playable` rows are seven
media/reference/add-on discs plus DeathKeep, Kingdom, and Jurassic Park.

**Road Rash full-race residual.** A fresh 150,000-frame `--autopilot road` run from
boot reaches the race and cycles through traffic/wrecks, but ends at frame 150,000 with
the rider off the bike on the sidewalk (`autopilotCrashRestart: true`,
`autopilotRoadCoverage: 0.355`). The full 5.5-mile race is still not finished; this is a
driving/start-line and traffic-avoidance limit, not the old CD wait. It is tracked as
`QUAL-05B` in the blocked/residual section of the implementation plan. Evidence:
`artifacts/p0-rr-auto-boot` (captures every 10,000 frames).

**AUD-01 audio soak.** Lemmings (USA), 36,000 frames (600.6 seconds) with
`--audio openal --realtime` on Windows: the OpenAL null driver and the default Windows
playback device both reported **0 dropped samples / 0 underrun buffers**, with the DSP
running. Linux Mint 22.3 on the Hyper-V VM ran the same real-time length with
**Smashing Drive (USA)** through the OpenAL null driver: 600.6 seconds, 0 dropped
samples, 0 underruns, 18 queued buffers, 66.7 ms latency. The VM has no PCM playback
endpoint, so a Linux real-device soak remains a hardware limitation. See
[`Audio.md`](Audio.md) §9.

**Evidence paths.** The canonical captures are under `artifacts/p0-quality/`
(`bladeforce-mission`, `jurassic-park-terminal`, `offworld-mission`, `pga-round`,
and `alone-room`). The earlier direct runs are retained under
`artifacts/p0-blade-mission-boot`, `artifacts/p0-jurassic-terminal-boot`,
`artifacts/p0-offworld-boot-gameplay`, `artifacts/p0-pga-round-boot`, and
`artifacts/p0-alone-room`. The Alone Actions-menu captures are under
`artifacts/p0-quality/alone-actions` (`f031500.png`, `f032000.png`, `f033000.png`).

### 1.1bq Platform and packaging validation (2026-11-10)

**PLAT-05 macOS gamepad.** Added `MacOsGamepadSource` (IOKit HID Manager) and the pure
`MacOsHidGamepadMapper`. The mapper covers Button-page 1-14, Generic Desktop X/Y/Rx/Ry,
Z/Rz triggers, signed Z/Rz right-stick fallback, eight- and four-direction hat
switches, and the default eight-player profile. `MacOsGamepadMapperTests` passes
**21/21**. The source matches Generic Desktop Joystick, Gamepad, and Multi-axis
Controller devices and rescans every two seconds. Physical detection requires a macOS
host; no macOS controller was available here. See
[`Installation.md`](Installation.md).

**PLAT-07 frontend NativeAOT audio.** The opt-in win-x64 NativeAOT frontend ran the real
`FiveDoMachine`/`CoreRunner`/`OpenAlAudioOutput` path with `--audio-soak 600`:

| Device | Frames | Elapsed | Samples pushed | Dropped | Underruns | Queued | Latency |
|---|---:|---:|---:|---:|---:|---:|---:|
| OpenAL null driver (`ALSOFT_DRIVERS=null`) | 35,968 | 600.07 s | 26,462,916 | 0 | 0 | 15 | 50.0 ms |
| `OpenAL Soft on PG34WQ15R2B (NVIDIA High Definition Audio)` | 35,966 | 600.03 s | 26,461,445 | 0 | 0 | 12 | 55.1 ms |

Both report `nativeAot: true`, `dspRunning: true`, 0 OpenAL errors, and
`samplesProduced == samplesPushed`. Evidence:
`artifacts/plat07/aot-null-600s.json` and
`artifacts/plat07/aot-real-nvidia-600s.json`. A preliminary default-device run selected
an endpoint that opened but did not consume samples (1 queued buffer, 11,382
underruns); passing the working NVIDIA device explicitly produced the zero-underrun
result above. Later repeats on the same HDMI endpoint produced 1-2 transient underruns
and then lost the endpoint entirely (`No OpenAL playback device was found`), while
sample drops remained 0. That is host endpoint power/session behavior.

**PLAT-09 PAL library.** The eight PAL-sensitive matrix titles ran with
`--bios bios/panafz10e-anvil.bin` (MD5 `a48e6746bd7edec0f40cff078f0bb19f`),
`--region pal1`, the Tier B input script, and a fresh per-title NVRAM. All eight
completed with `fieldRate=50` and rendered captures: Battle Chess (Europe) 36,000
frames, `0xFED6B558`; Defcon 5 `0xD104CFA8`; Panasonic PAL Sampler `0x5ADC825B`
(384x288); Powers Kingdom `0x64D95FAA` (384x288); Remute 3D `0x0CDEA189`; Striker
`0x26BB8706`; True Golf Classics `0x92A0F10D`; Zhadnost `0x449D3BBD`. A PAL2 probe of
Battle Chess at 600 frames rendered 384x288 at 50 Hz with `0x466A198C`. Summary:
`docs/data/pal-validation.csv`; captures under `artifacts/pal-validation/`. See
[`PalValidation.md`](PalValidation.md).

**UX-16 installer/package scaffolding (2026-11-10).** Added the Inno Setup Windows
installer (`packaging/windows/5do.iss` + build script), Linux `.deb`/`.rpm` scripts
with desktop entry/icon/`application/x-3do-disc` MIME, and macOS `.app`/`.dmg`/`.pkg`
scripts with a document UTI and conditional signing/notarization. Windows x64:
installer built, silent install/launch/association/uninstall passed; `.iso`, `.cue`,
`.chd`, `.bin` map to `5DO.Disc`, `.m3u` to `5DO.Playlist`, and the open command
launches the installed frontend. Windows arm64 installer built. Linux x64:
`5do_1.6.0_amd64.deb` and `5do-1.6.0-1.x86_64.rpm` built with the expected payload;
`desktop-file-validate` exits 0 and `update-mime-database` registers the disc globs.
macOS packaging requires a macOS host. See [`Installers.md`](Installers.md) and
`packaging/README.md`. The full suite passes **2,098/2,098**; `dotnet format
--verify-no-changes` is clean and InspectCode reports 0 results.

### 1.1br Native platform runtime smoke (2026-11-10)

`.github/workflows/platform-runtime.yml` publishes the framework-dependent CLI and
frontend on each native runner and runs the CLI `selftest` plus the frontend
`--smoke-test`:

| Target | Runner | CLI | Frontend |
|---|---|---|---|
| macOS x64 | `macos-15-intel` | `5DO 1.6.0`; selftest `ok: true` | `FRONTEND SMOKE OK 1.6.0` |
| macOS arm64 | `macos-latest` | `5DO 1.6.0`; selftest `ok: true` | `FRONTEND SMOKE OK 1.6.0` |
| Linux arm64 | `ubuntu-24.04-arm` | `5DO 1.6.0`; selftest `ok: true` | `FRONTEND SMOKE OK 1.6.0` under Xvfb |
| Windows arm64 | `windows-11-arm` | `5DO 1.6.0`; selftest `ok: true` | `FRONTEND SMOKE OK 1.6.0` |

Run: <https://github.com/purelogiccode/5DO/actions/runs/42770783778> (all four jobs
passed, 2026-11-10). The apphosts were confirmed as Mach-O x86_64, Mach-O arm64, ELF
aarch64, and PE arm64 respectively. This closes PLAT-03 and PLAT-04. The frontend
smoke hides the GL surface, so it validates startup/XAML/settings, not GPU
presentation; Linux GPU presentation remains preview/best-effort.

### 1.1bs CD subcode, disc conversion, focus, void patterns, and pixel formats (2026-11-10)

**CD subcode (ACC-03).** `CdromDevice` now uses Opera's 2449-byte maximum wire size,
so `MODE SET` density `0x82` with a 2352-byte block and the `0x40` subcode flag is
accepted. `READ_DATA` returns the 2352-byte audio/data sector followed by a 96-byte
subcode block whose Q channel is packed into bit 6 of each byte; the 12-byte Q
payload carries control/ADR, track, index, absolute MSF, relative MSF, and the
inverted CRC-16/CCITT. `READ SUB-Q` still returns its 10-byte payload. Tests:
`ModeSetAcceptsDigitalAudioWithSubcodeAndReadDataCarriesQ` and
`ReadSubQStillReturnsTheTenBytePayload`.

**Audio-only CD player (SYS-01).** With `panafz10.bin`, the A&M Music Sampler now
lists track 1 and draws the player transport (`REPEAT OFF / NORMAL / STEREO`,
`STOP`, `0:00`) instead of the earlier empty list. The transport controls remain
inert and the WAV capture is silent; the 4DO reference documents the same BIOS
limitation. SYS-01 moved to §4 of the implementation plan.

**Disc conversion (SYS-22).** `5do disc convert <source> --out <path>` writes ISO,
BIN, CUE, or a flat 2048-unit CHD and verifies the `GameId` hash. Lemmings (USA)
round-tripped CHD → ISO/BIN/CUE/CHD with the same
`discHash` (`0be38b22987b40b5d48f70a167656049`) and a 600-frame `frameHash` of
`675291253` on every output; CUE → CHD reports the same hash. Tests:
`DiscImageWriterTests` (four containers) and
`CliProcessTests.DiscConvert_RoundTripsIsoAndReportsJson`. Evidence:
`artifacts/sys22/`.

**Focus pause (UX-25).** The desktop shell releases keyboard and PBUS input on every
deactivation. The new `PauseOnFocusLoss` setting pauses a running machine and resumes
it only when the pause was automatic; a manual start/stop clears the state.
`FocusPausePolicyTests` covers enabled/disabled/idle transitions and the manual clear.

**Void patterns (VID-17).** The void area is now a shell-composited `DrawingBrush`
selected by `VoidAreaPattern` (`Solid`, `Checker`, `Grid`, `Scanline`) and shared by
OpenGL/GLES/Vulkan/D3D11 because it sits behind every presenter. Settings >
Video exposes the pattern next to the border/color controls; `VoidPatternTests` and
the settings round-trip cover parsing and fallback.

**VDLP pixel formats (VID-16).** `FrameAssembler.Assemble1555`, `Assemble565`, and
`AssembleXrgb8888` convert the same expanded palette pixels to packed 0RGB1555,
RGB565, and opaque XRGB8888. `FrameAssemblerTests` checks each format against the
CPU palette reference on a synthetic two-pixel line; the default BGRA path and frame
hashes are unchanged. The full suite passes **2,119/2,119**; `dotnet format
--verify-no-changes` is clean.

### 1.1bt 1.7.0 release gate and compatibility fixes (2026-11-10)

**CD-ROM state compatibility.** The 2449-byte transfer buffer moved the CD-ROM section to
version 6. `Load_AcceptsVersionFiveCdromSectionWithTheHistoricalSectorBuffer` rebuilds a
v5 payload with its 2352-byte data buffer, verifies that it loads, and checks the MODE SET
state survives. `FiveDoMachine` accepts CD-ROM sections through v6.

**Disc conversion safety.** `disc convert` now uses a unique temporary BIN for CHD
encoding, so `game.bin` -> `game.chd` cannot overwrite or delete the source image. A CUE
conversion whose companion BIN is the source is rejected. Tests:
`ChdConversion_PreservesAnExistingBinWithTheSameStem`,
`CueConversion_RejectsABinOutputPath`, and
`DiscConvert_RejectsACueOutputThatWouldOverwriteTheSourceBin`.

**Audio soak region.** `--region auto` (and the default) resolves PAL1 from the loaded
BIOS catalog instead of always selecting NTSC. `TryParse_DefaultRegionUsesBiosDetection`
covers the parse path.

**Release packaging.** macOS is published as `5do-1.7.0-osx-<arch>.dmg`; the tar.gz is
only the CI extraction/smoke intermediate. `build-bundle.yml` runs the macOS jobs on
native runners and uploads the DMG.

The full suite passes **2,124/2,124**; build, format, and InspectCode are clean. CI run
<https://github.com/purelogiccode/5DO/actions/runs/42877150967> passed every required
job, including the six bundle jobs and both native macOS DMG builds. Native runtime
smoke run <https://github.com/purelogiccode/5DO/actions/runs/42876332881> passed macOS
x64/arm64, Linux arm64, and Windows arm64. Release run
<https://github.com/purelogiccode/5DO/actions/runs/42878260384> published the six assets
at <https://github.com/purelogiccode/5DO/releases/tag/v1.7.0>; all published checksums
verify. Local PE/ELF inspection confirmed the x64/arm64 apphosts for the four
Windows/Linux bundles, and the published assets (including both macOS DMGs) were copied
into `src/FiveDo.Frontend.Avalonia/bin/Release`.

### 1.1bu UX-31 controller preview (2026-11-13)

**Controller preview.** Input Bindings now shows a vector 3DO pad drawn by
`ControllerPadPreview` from the 4DO JohnnyInput layout (219x98 reference units):
mapped buttons are outlined, the hovered or focused binding row is amber, and a held
key or gamepad control lights the mapped button green. Keyboard presses are matched
through the current player profile; gamepad samples come from
`PlatformGamepadBackend.GetRawState` and are mapped with the dialog's edited copy, so
an unsaved remap lights the new button. The dialog keeps the existing editor and
round-trips the profile through `InputProfileStore`.

`ControllerPreviewTests` (9 tests) cover state precedence, per-button bit isolation,
None/combined rejection, keyboard and gamepad lookup, the `KeyboardInputMapper` press
path, and the edited-profile save/load round-trip. Full suite **2,169/2,169**; build,
format, and InspectCode are clean.

### 1.1bv VID-18 auto-crop and UX-32 display sleep (2026-11-13)

**Auto-crop borders (VID-18).** `AutoCropDetector` ports 4DO's `frame.cpp`
`Get_Frame_Bitmap` comparison: content means any color component's top five bits are at
least 15/31, a blank frame crops at 25% per edge, and `AutoCropTracker` ports
`CropHelper`'s one-second hysteresis (showing more pixels is immediate; cropping more
must stay stable). Settings > Video > Overscan adds **Auto-crop borders**.
`AppSettings.TryResolveManualCrop` gives a per-game profile precedence over the global
crop, and an explicit zero per-game crop opts out of auto-crop. The crop runs only in
`MainWindow.ApplyOverscan` and native screenshot assembly, so frame hashes, audio,
input, and save states are unchanged. `AutoCropTests` (13 tests) cover the content
border, the blank-frame limit, the 0x77/0x78 threshold, PAL dimensions, source-frame
immutability, all hysteresis transitions, and the manual override.

**Display sleep (UX-32).** `DisplaySleepPolicy` acquires on run, releases on pause,
stop, fault, and exit, and retries only on a state transition. `DisplaySleepBackend`
uses `SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED)`
on Windows; Linux/macOS return the null backend and are documented as best-effort.
`DisplaySleepPolicyTests` (7 tests) cover acquire/release, duplicate states, pause
before run, acquire failure, release, null arguments, and the platform factory.

Full suite **2,189/2,189**; build, format, and InspectCode are clean.

### 1.1bw UX-09 localization, SYS-21 optical drive, and SYS-23 DirectInput (2026-11-13)

**Localization (UX-09).** The new `FiveDo.Localization` project embeds `en.json` and
`de.json` and exposes `Localizer` plus a trimming/NativeAOT-safe `JsonDocument` parser.
The English baseline externalizes every static Avalonia view string (labels, menu items,
headers, titles, placeholders, and tooltips) and the CLI usage/error strings. The German
catalog translates the complete visible shell and dialogs, all CLI-facing strings, and
the core shell tooltips; uncatalogued secondary-dialog tooltips fall back to English.
`App.Initialize` installs a `Loaded` class handler that walks each realized window and
sets only unbound presentation properties. Settings gains **General > UI language**
(`AppSettings.Language`, settings version 8); both executables accept `--locale <code>`
and `--list-locales`. The translated smoke run on Windows x64 produced:

```text
FRONTEND SMOKE OK 1.8.0
locale=de
firstMenuHeader=Datei
windowState=Normal
```

`LocalizationTests` (12 tests) cover catalog loading, German non-tooltip parity and shell
tooltips, reverse lookup, fallback, regional normalization, malformed catalogs, and
locale switching. `LocalizationCoverageTests` verifies that every static view string is
externalized. CLI evidence: `--list-locales` printed `de\tDeutsch` and `en\tEnglish`;
`--locale de --help` printed `Aufruf: 5do <Befehl> [Optionen]` / `Befehle:`. See
[Localization.md](Localization.md).

**Physical optical drive (SYS-21).** `PhysicalDiscSource` opens a Windows CD/DVD drive
through the cooked block interface (read-only, shared) and exposes 2048-byte user-data
sectors to the existing disc abstraction. Windows enumeration walks the optical class
devices (`\\.\CdRomN`) and probes media with `IOCTL_STORAGE_CHECK_VERIFY2`, with a
CD-ROM geometry fallback, instead of relying on `DriveInfo.IsReady`. This matters for
3DO discs: their custom filesystem is not mountable by Windows, so the drive can have no
ready volume or no drive letter. The picker uses the letter when available and
`\\.\CdRomN` otherwise; `DiscImageFactory.Open` accepts `D:`, `D:\`, `\\.\D:`,
`\\.\CdRomN`, and `/dev/sr0` drive roots for CLI and startup paths. Length falls back
from `GetFileSizeEx` to `IOCTL_DISK_GET_LENGTH_INFO`, the Linux `BLKGETSIZE64` ioctl, and
a bounded read probe. Audio tracks are not exposed through `ITrackedDiscSource`; CD-DA
still requires a BIN/CUE or CHD image. `PhysicalDiscSourceTests` (27 cases) cover
drive-root recognition, `CdRomN` recognition and rejection, image-path rejection,
non-drive open rejection, and drive enumeration. A Windows virtual optical drive with
its letter removed was used to validate `doctor` reporting `\\.\CdRom0` and
`info \\.\CdRom0` reading 22 sectors. The issue #8 reporter then booted burned CD-R
games on a Pioneer BD-RW and reached their FMV intro sequences, closing the SYS-21
hardware `Done when` line. Physical CD-DA tracks remain unsupported.

**DirectInput/HID gamepads (SYS-23).** `DirectInputGamepadSource` loads `dinput8.dll`
dynamically, enumerates attached game controllers, opens each with
`c_dfDIJoystick2`, and polls axes, four POV hats, 128 buttons, and Z/Rz triggers. Trigger
rest positions are calibrated per device; a centered Z axis splits into left/right
movement. `WindowsGamepadSource` lists DirectInput pads first, filters Xbox/XInput names
to prevent duplicates, and appends XInput as the fallback. Re-enumeration every ten
seconds handles hot-plug and unplug. `--gamepad-probe` prints the active source, count,
and raw samples. `DirectInputStateTranslatorTests` (5 tests) cover buttons, diagonal POV
hats, axis normalization, trigger thresholds, and short buffers. The probe reported
`source=WindowsGamepadSource connected=0` on the validation host (no pad attached), and
the smoke log reported `Windows gamepad backend ready (DirectInput 0 device(s), XInput
fallback active)`. The physical DirectInput-only `Done when` line remains open.

Full suite **2,225/2,225**; build, format, and InspectCode are clean.

### 1.1bx UX-28 external metadata and manual media (2026-11-13)

**External metadata provider.** `MetadataCatalogClient` downloads the same
`library-metadata.json` schema from an HTTP(S) or `file:` URL, validates the version and
the 8 MB cap, writes a canonical cache through `AtomicFile` to
`<data>/metadata-cache.json`, and searches by optional game ID and normalized title. A
failed request falls back to a valid cache and returns a warning. `metadata lookup
<title> [--url ...] [--cache ...] [--write [path]]` writes the best record through
`LibraryMetadataStore.Upsert`, so the next library scan uses it.

**Manual media.** `LibraryMetadataRecord.Media` stores absolute user-attached paths.
`metadata media <disc> --add/--remove/--list` manages them; paths are never copied or
modified. `--metadata <path>` supports named profiles and tests. The Game Metadata
window lists attachments and adds, removes, or opens them while preserving the list on
save.

**Evidence.** A file catalog containing `Test Game` / `TEST0001` returned the record and
wrote the cache. After deleting the source file, the same lookup returned
`fromCache: true`, the same record, and the expected warning. `--add`, `--list`, and
`--remove` round-tripped `manual.pdf` in `library-metadata.json`.
`MetadataCatalogClientTests` (6 tests) cover file lookup, cache write, offline fallback,
game-ID preference, unsupported version, attach/detach idempotence, and an unknown game.
See [Metadata.md](Metadata.md).

Full suite **2,234/2,234**; build and format are clean, and InspectCode reports **0**
findings at warning severity for the full solution.

### 1.1by UX-30 4DO `.4dosav` import/export (2026-11-13)

**Container parser.** `FourDoSaveState` validates the FreeDOCore index table, derives
the ARM structure size from the record deltas, and accepts both the 32-bit (195-byte)
and 64-bit (207-byte) pointer layouts. It exposes the ARM register block, the 3 MB
DRAM/VRAM image, 2 MB ROM, 32 KB NVRAM, and the VDLP, DSP, CLIO, Quartz, SPORT, MADAM,
and XBUS records. Truncated, non-monotonic, or mis-sized records throw
`InvalidDataException`.

**Mapping.** `FourDoStateConverter.Import` builds a base state from a freshly reset
machine and replaces CPU, Memory, MADAM, CLIO, DSP, SPORT, VDLP, Quartz, and XBUS. The
3 MB big-endian DRAM/VRAM image is converted to 5DO words and the stock 16 mirror planes
are rebuilt; the DSP tail is read from the end of the record so the decoded instruction
cache does not shift fields. `state import-4do` and `state export-4do` expose the
conversion with a `warnings` array for unsupported fields (decoded DSP caches, derived
VDL frame, CD-ROM drive, controller attachments, exact timer slot, and matrix
temporaries). `state export-4do` writes the 32-bit ARM layout with zeroed pointer fields.

**Evidence.** `FourDoStateTests` (5 tests) cover container validation, pointer-layout
detection, architectural-field mapping, a full import/export/import round-trip, and a
truncated record. `CliProcessTests.StateFourDo_ImportAndExportRoundTrip` writes an
exported `.4dosav`, imports it through the CLI with a synthetic BIOS, exports the result,
and re-parses it. The round-trip preserved PC, R0, CPSR, DRAM/VRAM words, VDLP cursors,
DSP PC/seed, CLIO registers, Quartz accumulators, SPORT registers, and the MADAM FSM.
See [SaveStates.md](SaveStates.md) §9.

Full suite **2,240/2,240**; build, format, and InspectCode are clean.

### 1.1bz UX-29 Lua input scripting and input timeline (2026-11-13)

**Lua sandbox.** `FiveDo.Scripting` adds `LuaInputScript` on MoonSharp 2.0.0's hard
sandbox preset. Scripts emit ordinary `InputScriptEntry` values through `frame(n, buttons)`,
`hold(from, to, buttons)`, `press(n, buttons, count)`, and `release(n)`, also exposed as
`input.*`. Consecutive identical states are coalesced, frames are bounded at 10,000,000,
and file/process/clock/network APIs are unavailable. `run` and `movie record` accept
`--input-lua`; it cannot be combined with `--input-script`, `--autopilot`, or
`--movie-play`. `--script-base state` offsets Lua entries like text scripts.

**Timeline.** `InputTimeline` extracts player-1 changes from a movie, coalesces them,
edits one frame or button, trims, serializes to the normal frame/buttons script format,
and applies back to a movie while preserving the other slots and embedded state.
`movie timeline export|set|apply` expose the workflow headlessly. **Emulation > Input
Timeline...** opens an Avalonia window with one colored row per 3DO button, a one-second
grid, a clickable playhead, frame slider, button checkboxes, Save Timeline, and Apply to
Movie.

**Evidence.** `LuaTimelineTests` (5 tests) cover hold/press/release emission, Lua
loops/locals, invalid buttons/frames and sandbox rejection, deterministic replay of a
Lua-authored movie, and a timeline export/edit/load/apply round-trip.
`CliProcessTests.Run_InputLuaOptionLoadsAScript` and
`CliProcessTests.MovieTimeline_ExportSetApplyRoundTrip` cover the CLI paths. The
localization coverage gate passes with the new window strings in English and German.

**Linux x64 rerun.** The self-contained `linux-x64` 1.8.0 publish ran on the Linux Mint
22.3 VM: `selftest --json` passed, the Lua-authored 2-frame movie verified, the 4DO
export/import pair completed (5,620,420 → 8,897 bytes), and the frontend smoke wrote
`FRONTEND SMOKE OK 1.8.0`. The self-contained frontend aborts during Avalonia/OpenAL
teardown after the marker; the 1.7.1 bundle does the same on this VM, so Linux GPU
presentation remains preview/best-effort. See [Compatibility.md](Compatibility.md) §10.3.

Full suite **2,249/2,249**; build, format, and InspectCode are clean.

### 1.1ca PLAT-06 presentation matrix refresh (2026-11-13)

Reran the 4K offscreen probe on the RTX 4070 with the current build
(`--gl-probe-size 3840x2160 --gl-probe-offscreen`, 120 measured frames after 30 warm-up):

| Backend | API | Present mean / p99 | GPU mean / p99 | Managed B/frame |
|---|---|---:|---:|---:|
| WGL | OpenGL 4.0 | 0.151 / 0.459 ms | 0.118 / 0.210 ms | 0 |
| ANGLE | OpenGL ES 3.0 | 0.207 / 0.538 ms | not reported | 0 |

`PixelSizeTests` already covers 100/125/150/200% physical-pixel sizing. The synthetic
Tier A proxy measured 313.9 fps / 3.19 ms per emulated frame, below the 12 ms Tier B
core budget. Real GLES 3.1 hardware and a real Tier B device were unavailable and are
recorded as best-effort in [Performance.md](Performance.md) §8.8. `PLAT-06` remains a
documented partial measurement item, not a correctness risk.

### 1.1cb v1.9.0 feature release validation (2026-11-14)

**Review fixes.** The post-1.8.0 review fixed an optical-drive handle leak on
empty/unreadable media, an external-metadata containment match that treated an empty
title/path as matching every query, null-record handling in the metadata loader (null
records are now removed instead of skipped), `metadata lookup --write` overwriting user
media/disc path, `metadata media --remove` creating an empty record, Lua hold/press
bounds beyond the frame limit, the DirectInput enumeration callback lifetime, and the
4DO XBUS export record size (the 64-byte device-offset table is now present).

**Catalog and UI evidence.** `MetadataCatalogClientTests` adds a no-title/no-path match
case and a null-record/media normalization case; `LuaTimelineTests` adds frame-limit
cases. The translated smoke run on Windows x64 (trimmed single-file frontend) wrote
`FRONTEND SMOKE OK 1.9.0`, `locale=de`, `firstMenuHeader=Datei`, and
`windowState=Normal`. The English run wrote the same marker with `locale=en` and
`firstMenuHeader=File`. `--list-locales` printed `de	Deutsch` and `en	English`.

**Build and gates.** Full suite **2,252/2,252** passes in Debug and Release; a locked
restore, build, and `dotnet format --verify-no-changes` are clean. A clean-cache
`jb inspectcode --severity=WARNING` reports 0 results; the earlier 3 stale-cache
`GameLibraryWindow` symbol errors were not reproducible with a fresh cache. Trimmed
win-x64 CLI and frontend single-file publishes succeeded (MoonSharp/VendoredFlac/SharpGen
IL2104 warnings remain non-fatal as documented). CI run
<https://github.com/purelogiccode/5DO/actions/runs/43558322127> passed all required jobs,
including the RID-agnostic lock check and the six bundle jobs. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43558324543> published the six
`5do-1.9.0-*` assets and `SHA256SUMS.txt` at
<https://github.com/purelogiccode/5DO/releases/tag/v1.9.0>; every checksum verifies and
the assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`. The local win-x64
bundle reports `5DO 1.9.0`, passes `selftest`, and writes `FRONTEND SMOKE OK 1.9.0` with
`locale=de` and `firstMenuHeader=Datei`; `whatsnew.md`, the 1.9.0 release notes, and the
legal docs are present, with no runtime, PDB, or XML files.

### 1.1cc Additional UI languages, reversible locale switching, and two-step Escape (2026-11-14)

**Catalogs.** Seven new embedded catalogs — Brazilian Portuguese (`pt-br`), French
(`fr`), Spanish (`es`), Italian (`it`), Japanese (`ja`), Korean (`ko`), and Simplified
Chinese (`zh`) — join English and German in `FiveDo.Localization`. Each mirrors the 591-key
German catalog: every non-tooltip shell/dialog/CLI string plus the core shell tooltips.
`LocalizationCatalog` now resolves language-only and unmatched regional codes to the
shipped regional catalog (`pt`, `pt-PT`, `pt-BR` → `pt-br`; `zh-CN` → `zh`).
`--list-locales` prints all nine names, and the frontend sets UTF-8 console output so the
native names survive redirection.

**Locale switching.** `UiLocalizer` remembers the original English text per
control/property and retranslates from that source on every pass. Selecting English after
German now restores the English labels immediately instead of requiring a restart;
`UiLocalizerTests` verifies both `TextBlock.Text` and `ToolTip.Tip` restoration. The
localization tests also check every catalog's non-tooltip coverage and a de → fr → en
switch.

**Two-step Escape.** `EscapeQuitPolicy` implements the requested shortcut: while a game
runs, the first Escape pauses it; the next Escape closes 5DO. Fullscreen exit, the quick
menu, the library, and text-entry focus keep priority. Resuming, stopping, opening the
quick menu, or losing window focus disarms the quit step. `EscapeQuitPolicyTests` (4
tests) cover the sequence, the already-paused case, disarming, and repeated presses while
running.

### 1.1ce v1.10.0 RetroAchievements release validation (2026-11-15)

**Release contents.** v1.10.0 ships the managed rcheevos engine, 3DO `rc_hash_3do`
hashing, sign-in, achievements, measured progress, rich presence, hardcore rules,
hardcore-only leaderboard submission, OSD notifications, the achievement window, and
the checksummed durable offline unlock queue. Hardcore permits fast-forward and creating
save states while blocking save-state loading, rewind, frame advance, cheats,
TAS/movie playback and recording, input recording, the movie editor, and the input
timeline. Casual-to-hardcore switches reset the game before the hardcore session starts.
The version is `1.10.0` in `FiveDoVersion` and `Directory.Build.props`.

**Regression coverage.** New tests cover mode-specific hardcore unlock imports,
casual-versus-hardcore leaderboard submission, and offline queue entries for a game that
is not active. Full suite **2,338/2,338** passes in Debug. Build, locked restore,
`dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` are clean.

**Local bundle.** The Windows x64 framework-dependent bundle reports `5DO 1.10.0`,
passes `selftest`, contains no runtime/PDB/XML files, includes
`docs/ReleaseNotes-1.10.0.md`, and writes `FRONTEND SMOKE OK 1.10.0`.

**CI.** Run <https://github.com/purelogiccode/5DO/actions/runs/43735222579> passed every
required job, including the new bundle-documentation check. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43736567863> passed build, Pages
deploy, and wiki publishing.

**Release.** Tag `v1.10.0`; initial release run
<https://github.com/purelogiccode/5DO/actions/runs/43733549470> published the six
bundles and `SHA256SUMS.txt`. Packaging refresh run
<https://github.com/purelogiccode/5DO/actions/runs/43735694120> rebuilt them from master
with the exact `docs/ReleaseNotes-1.10.0.md` after the release-note selection fix. All
six refreshed checksums verify; the assets are copied into
`src/FiveDo.Frontend.Avalonia/bin/Release`.

### 1.1cf Fullscreen Escape and loading overlay behavior (2026-11-15)

**Behavior.** While a game is running in fullscreen, the first Escape now leaves
fullscreen and pauses emulation in one step, and the second Escape closes 5DO. The
windowed pause-then-quit sequence is unchanged, F11 remains the independent fullscreen
toggle, and the quick menu, library, and text-entry focus keep priority.

**Implementation.** `MainWindow.OnKeyDown` exits fullscreen before the two-step
`EscapeQuitPolicy` runs, so the same press both restores the window and arms the quit
step. `docs/UserGuide.md`, `WhatsNew.md`, `ReleaseNotes-1.10.1.md`, the wiki release page,
`CHANGELOG.md`, and the release checklist record the behavior.

**Validation.** Real fullscreen Road Rash (EU CHD, `panafz1.bin`) run: first Escape
changed the window rect from `0,0,3440,1440` to `914,191,2526,1177`, logged
`Emulation paused.`, and left the process alive; the second Escape shut down with exit
code 0. `EscapeQuitPolicyTests` remains 4/4.

**Loading overlay.** A fresh Road Rash start logged `Loading overlay shown.` before the
first frame, kept the overlay through the black boot frames, and logged `First visible
frame submitted while loading.` followed by `Loading overlay hidden.` when the first
non-black frame was presented (13.2 s on the validation host). The overlay is localized
in all nine catalogs and has a 30-second safety timeout. `Loading game...` and
`Please wait...` are covered by `LocalizationCoverageTests`.

### 1.1ch CDI and NRG container support (2026-11-15)

**Implementation.** `src/CDISharp` parses the trailing DiscJuggler descriptor, session
and track table, index lengths, CD-Text/ISRC fields, and the 2048/2336/2352-byte sector
layouts including 16-byte PQ (2368-byte stride) and 96-byte P-W (2448-byte stride)
subchannel variants. `src/NRGSharp` parses NERO/NER5 footers, DAOI/DAOX and
TINF/ETNF/ETN2 chunks, per-track offsets, and sector sizes 2048, 2324, 2336, 2352,
2353, 2368, 2448, and 2449. `CdiDiscImage`/`NrgDiscImage` adapt both to
`ITrackedDiscSource`; `DiscImageFactory`, the game library, the file pickers, and the
CLI accept `.cdi` and `.nrg`.

**Coverage.** `CdiNrgDiscImageTests` adds 21 tests: cooked/raw Mode 1 and Mode 2,
CDI 2368/2448, NRG 2353/2368/2448/2449, TAO ETNF, game-ID parity with the same ISO
sectors, header detection for renamed files, and malformed-footer/descriptor failures.
`ParserFuzzTests` now feeds random `.cdi`/`.nrg` bytes through the factory and requires
typed failures. Full suite **2,365/2,365** passes in Debug; build, locked restore,
`dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` are clean.

**Real-format check.** The libcdio reference images `p1.nrg` (NER5, two audio tracks,
2352-byte sectors) and `videocd.nrg` (NERO, five TAO tracks, 2336-byte Mode 2 sectors)
open through `NrgSharp`; `disc tracks` reports five data tracks and 1,126 sectors for
`videocd.nrg`, and `p1.nrg` parses as two 2352-byte audio tracks.

### 1.1ci OpenAL Windows bundle runtime fix (2026-11-15)

**Root cause.** `dotnet publish` for win-x64/win-arm64 copied only `soft_oal.dll`.
`Directory.Build.targets` added `OpenAL32.dll` after `Build`, which is why local
`dotnet run` and the test host worked, but the `Publish` target used
`DestinationFolder` and kept the package name. Silk.NET.OpenAL loads
`OpenAL32.dll`, so a deployed bundle fell back to a system OpenAL build. Bug
reports 69885-69891 show the resulting `InvalidOperationException: The OpenAL
context could not be made current.`

**Fix.** `FiveDoPublishOpenAlSoft` now copies both `OpenAL32.dll` and
`soft_oal.dll` to `$(PublishDir)`. The duplicate `Content` items were removed so
the single-file bundler no longer warns about the native asset. `TryCreate`
records the failing path and the ALC error at Debug and no longer submits the
expected host-audio failure as a bug report. `package-bundle.ps1` and
`build-bundle.yml` verify the loader-named runtime for Windows, Linux, and macOS
bundles.

**Evidence.** The win-x64 CLI and frontend publishes contain both DLLs; the
published CLI reports OpenAL Soft `1.23.1` with `ALSOFT_LOGLEVEL=3`, and
`audio devices --json` lists two `OpenAL Soft on ...` endpoints. The published
frontend writes `FRONTEND SMOKE OK 1.10.1`. A locally packaged win-x64 test bundle
contains `OpenAL32.dll` and `soft_oal.dll`; removing `OpenAL32.dll` from both
publish trees makes `package-bundle.ps1` exit 1 with the new guard message. Full
suite **2,365/2,365** passes in Debug; build, format, and InspectCode are clean.

### 1.1cj v1.10.2 CDI/NRG and Windows OpenAL release validation (2026-11-15)

**Release contents.** v1.10.2 ships DiscJuggler `.cdi`/Nero `.nrg` readers and the
Windows OpenAL bundle fix. The version is `1.10.2` in `FiveDoVersion` and
`Directory.Build.props`.

**Local gates.** Full suite **2,365/2,365**; build, locked restore, format, and
InspectCode clean. The local win-x64 bundle reports `5DO 1.10.2`, contains both
`OpenAL32.dll` and `soft_oal.dll`, loads OpenAL Soft `1.23.1`, lists the
`OpenAL Soft on ...` endpoints, and writes `FRONTEND SMOKE OK 1.10.2`.

**CI and release.** Release run
<https://github.com/purelogiccode/5DO/actions/runs/43776600683> passed all six bundle
jobs and the publish job; the six bundles and `SHA256SUMS.txt` are published at
<https://github.com/purelogiccode/5DO/releases/tag/v1.10.2>, every hash verifies, and
the assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`. CI run
<https://github.com/purelogiccode/5DO/actions/runs/43776600895> passed after a
transient win-x64 artifact-upload retry. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43778248201> deployed the Pages site
and wiki; `WhatsNew.html`, `ReleaseNotes-1.10.2.html`, and `wiki/Release-1.10.2` return
HTTP 200. See [Installers.md](Installers.md) §1.10.2.

### 1.1ck ACC-04 Jurassic Park Interactive in-park gameplay and CEL timing (2026-11-16)

**Finding.** The remaining Jurassic Park Interactive gap was input scripting, not CEL
cycle accounting or rendering. The earlier `jurassic-park-terminal-boot.txt` run stopped
on the Security Tracking map because it never moved the pointer hand onto a guest icon.
The Operations console is a pointer interface: the D-pad moves the hand, `A` clicks, and
`R`/`L` cycle the system and destination choices. The new boot-absolute script
`benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt` selects **Security
Tracking**, moves the hand onto **Robert Muldoon**, selects the **Rest Room**
destination, and opens the in-park **Raptor Maze** at 63,000 frames. The corridor, key
icon, and raptor render; holding `Up` moves the camera; the **SECURITY BREACH** /
"SORRY, YOU DID NOT MAKE IT" outcome appears at 65,500 and the Operations map returns at
66,000. No crash.

**Reference.** The same script runs on OperaCore through
`benchmarks/diff/acc04-jurassic-cel.json` (65,000 frames; checkpoints
40,000/42,000/57,000/62,000/63,000/65,000). 5DO and Opera frame hashes match exactly at
every checkpoint through 63,000. The first observed visual divergence is the 65,000
checkpoint: 5DO has the raptor at the camera (`0xC8FB9621`), while Opera is still on the
static corridor (`0xD5D6A993`). The only earlier field divergence is the documented
audio-clock quantization (36-59 samples, about 1.214 ppm). Phoenix's saved compatibility
list rates the title 100% with the note *"Timing: Requires CEL-Engine cycle count - 100% +
out of frame"*; a runnable Phoenix build was not available here, so Phoenix remains
list-level evidence. The exact Phoenix capture request is the same 65,000-frame Raptor
Maze run with a CEL-cycle-counting build.

**CEL timing A/B.** With `--cel-timing opera`, 5DO produces the Opera frame hash
`0xD5D6A993` at 65,000. In the movement probe the busy model records 259,061 cycles at
63,000 and 1,315,885 at 65,000, so the reference's slower in-maze pace is the CEL busy
deadline, not a renderer or input defect. The default FreeDO model draws synchronously and
runs the maze ahead; the `opera` model matches the reference at the checkpoint.

**Verdict.** ACC-04 closes as an input-scripting fix plus a documented default-CEL
residual. The row stays `Playable`: the Raptor Maze is reached and interactive, but the
default pacing still differs from the reference and the driving/Spitter minigames are not
scripted. For reference pacing set `--cel-timing opera` or the per-game **CEL timing** to
**Opera busy**. Evidence: `artifacts/acc04`; [ImplementationPlan.md](ImplementationPlan.md)
§4.

**Reproduce.**

```powershell
dotnet src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.dll run `
  "J:\Panasonic 3DO\Jurassic Park Interactive (1994)(Universal Interactive Studios)(US)[!].chd" `
  --bios bios/panafz1.bin --frames 70000 `
  --input-script benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt `
  --capture-dir artifacts/acc04/full-boot `
  --capture-frames 40000,42000,57000,62000,63000,65000,65500,66000 --json

FiveDo.DiffHarness.exe run benchmarks/diff/acc04-jurassic-cel.json `
  --out artifacts/acc04/diff-full --timeout 3600 --force `
  --cli src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.exe `
  --core References/CPP_SimpleGui/cmake-build-release/SimpleGui/Core/OperaCore.dll

# CEL A/B: the same state/script with the Opera busy model.
dotnet src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.dll run `
  "J:\Panasonic 3DO\Jurassic Park Interactive (1994)(Universal Interactive Studios)(US)[!].chd" `
  --state-in artifacts/acc04/state-muldoon-destinations.tdos --frames 10000 `
  --input-script artifacts/acc04/scripts/maze-walk.txt --cel-timing opera `
  --checkpoints 62000,63000,64000,65000,65500,66000 --json
```

### 1.1cl VID-19 true 2× CEL high-resolution prototype (2026-11-16)

**Finding.** The legacy `--high-res` path used the FreeDO `RESSCALE` line-doubling
layout, and it was visibly wrong for CEL scenes: at Jurassic Park frame 63,000 it showed
only the ceiling/upper half of the Raptor Maze corridor and a half-width HUD, and Family
Feud rendered a black frame. The new opt-in `--true-2x` path keeps the four-plane layout
but writes even output lines to planes 0/1 and odd output lines to planes 2/3, so the
VDLP reads real 480-line fields. Arbitrary (3D) CEL geometry evaluates at 640x480;
packed/scaled 2D CELs expand each source pixel to a 2x2 block. The default 320x240 path is
unchanged. The legacy `--high-res` path was replaced on 2026-11-19 by a presentation-only
exact 2x nearest upscale; the legacy column below is historical.

**Visual result.** The named CEL-heavy title is Jurassic Park Interactive's in-park Raptor
Maze (`jurassic-park-raptor-maze.txt`, 63,000/65,000). Family Feud is the 2D control
(`family-feud-play7.txt`, 9,000). Compared with a 2x nearest-neighbor upscale of the native
320x240 frame, the true 2x Raptor Maze frame changes **38.41%** of pixels
(117,992 / 307,200), while Family Feud changes **0.00%**; the latter is a clean 2x scale
with no missing columns or palette artifacts. The pixel-difference figures count non-zero
RGB differences between a 2x nearest-neighbor resize of the native PNG and the true 2x PNG.

| Title / frame | Native 320x240 | Old legacy `--high-res` | True 2× |
|---|---:|---|---:|
| Jurassic Park, 63,000 | `0xD5D6A993` | `0x79149ECD` (upper half only) | `0xF67CF55B` |
| Jurassic Park, 65,000 | `0x133DCBA8` | - | `0x130EDE0E` direct / `0xF75B56C7` harness |
| Family Feud, 9,000 | `0x8893A949` | black frame (972-byte PNG) | `0x92434A2D` |
| Family Feud, 12,000 | - | - | `0xFBBFD575` |

The harness captures are in `benchmarks/diff/vid19-true2x.json` and
`artifacts/vid19/diff`; the side-by-side direct captures are under
`artifacts/vid19/jp-boot-*` and `artifacts/vid19/ff-*`.

**Performance.** A 10,000-frame segment from the same saved state and script measured:

| Mode | Emulation time (run 1 / run 2) | Effective rate |
|---|---:|---:|
| Native 320x240 | 40.94 s / 45.17 s | 244.3 / 221.4 fps |
| Old legacy `--high-res` | 40.22 s | 248.6 fps |
| True 2× | 54.91 s / 57.88 s | 182.1 / 172.8 fps |

Across the two runs, true 2× averaged about 30% more emulation time (177 fps versus
232 fps) and still runs more than 3x real time. The full 66,000-frame Jurassic Park capture
completed in 212.1 s in the harness.

**Default stability and state.** The native 63,000 hash remains `0xD5D6A993`, matching the
ACC-04 checkpoint, and the full suite passes (2,367 tests). A state saved at frame 68,000
in true 2× mode reloads with `trueHighResolution: true` and produces the same frame hash.
The mode is opt-in and disabled by default.

**Limitations.** Bitmap and SPORT-drawn content remains line-doubled; a title that reads
the framebuffer or copies pages after CEL rendering can still need the native path. The
mode is validated on two titles, not the full collection. The production work for bitmap
sampling, framebuffer semantics, and a full sweep remains under VID-01.

**Road Rash blocker and validation gate (2026-11-16; fixed 2026-11-19).** Road Rash
(USA, game ID `d7672550...`) with `--bios bios/panafz1.bin` and true 2x showed
stale/rainbow rows at the bottom of the presented frame during scene transitions. The
captures are in `artifacts/vid19/roadrash-user`. The frontend's same-request native CPU
screenshots were clean (`artifacts/vid19/frontend-shots/*-native.png`), while the OpenGL
screenshots had the extra rows. The cause was the OpenGL 480-line line-parameter texture
upload using four components for a two-word-per-line array; it was fixed on 2026-11-19
(`RG32UI`/`RGInteger`). The host no longer gates `--true-2x`; every title can enable it,
with `18036597...` (Jurassic Park Interactive) and `55f8ccf1...` (Family Feud) as the
visually validated references. To reproduce the original glitch, use a build before the
OpenGL fix.

**Reproduce.**

```powershell
# Native and true 2x checkpoints (same script and BIOS).
dotnet src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.dll run `
  "J:\Panasonic 3DO\Jurassic Park Interactive (1994)(Universal Interactive Studios)(US)[!].chd" `
  --bios bios/panafz1.bin --frames 66000 `
  --input-script benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt `
  --capture-dir artifacts/vid19/jp-native --capture-frames 63000,65000 --json

dotnet src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.dll run `
  "J:\Panasonic 3DO\Jurassic Park Interactive (1994)(Universal Interactive Studios)(US)[!].chd" `
  --bios bios/panafz1.bin --frames 66000 --true-2x `
  --input-script benchmarks/diff/scripts/tierc/jurassic-park-raptor-maze.txt `
  --capture-dir artifacts/vid19/jp-true2x --capture-frames 63000,65000 --json

# Structured 5DO-only captures for both titles.
FiveDo.DiffHarness.exe run benchmarks/diff/vid19-true2x.json `
  --out artifacts/vid19/diff --no-opera --force `
  --cli src/FiveDo.Cli/bin/Debug/net11.0/FiveDo.Cli.exe
```

### 1.1cm Bare-metal Linux GPU validation: GL probe and Vulkan device (2026-11-16)

**Host.** Bare-metal Linux Mint 22.3 (`systemd-detect-virt` → `none`), Intel Core
i7-3615QM, Intel HD 4000 (Ivy Bridge, `8086:0166`), Mesa 25.2.8, kernel
`7.0.0-43-generic`. OpenGL 4.2 core through crocus on a live X11/Cinnamon session at
1920x1080; Vulkan 1.2 through `hasvk` (Mesa warns "Ivy Bridge Vulkan support is
incomplete"). HDA Intel PCH audio. No optical drive.

**Build.** The self-contained `linux-x64` 1.10.2 frontend was published on the Windows
host and extracted to `~/5do-linuxgpu`.

**Smoke.** `./FiveDo --smoke-test --smoke-output /tmp/smoke.txt` wrote:

```text
FRONTEND SMOKE OK 1.10.2
locale=en
firstMenuHeader=File
windowState=Normal
```

and logged `OpenGL renderer ready: OpenGL 4.2 (OpenGl), max texture 16384`.

**GL probe (`PLAT-02`).** `--gl-probe` at 1920x1080 sharp-bilinear, 120 frames after
30 warm-up frames: `ok: true`, renderer `Mesa Intel(R) HD Graphics 4000 (IVB GT2)`,
OpenGL 4.2, 61.6 fps, present mean 2.528 ms (p99 8.688), GPU mean 1.300 ms
(p99 1.703), `filterFallback: false`, `rendererAllocatedBytesPerFrame: 0`. A 1280x720
accurate run with `--gl-probe-vsync` reports `vsyncActive: true` at 61.8 fps. This is
the first hardware-accelerated Linux GPU presentation result; the previous llvmpipe VM
probe timed out with zero frames.

**Vulkan device (`PLAT-08A`).** The default `--vk-probe` at 1080p selects
**llvmpipe (LLVM 20.1.2)** even though the Intel device is present and listed first by
`vulkaninfo`; that is a device-selection gap in the backend. With
`VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/intel_hasvk_icd.json` the probe reports
`ok: true`, renderer `Intel(R) HD Graphics 4000 (IVB GT2)`, Vulkan 1.2, 103.4 fps,
`filterFallback: false`. Filter matrix at 1080p, 30 frames after 5 warm-up frames, all
`ok` with no fallback: accurate 102.5 fps (GPU 8.70 ms), xBR 46.2 (20.12), FSR 46.3
(20.25), CRT 83.1 (11.24), HQx 2x 99.2 (9.16), MMPX 82.1 (10.58).

**Vulkan X11 window probe (`PLAT-08A`).** `--vk-window-probe` now creates an X11 window
on Linux and presents through `VK_KHR_xlib_surface`. At 1920x1080 sharp-bilinear with
FIFO it reports `offscreen: false`, `vsyncActive: true`, `vsyncBackend: "fifo"`,
60.1 fps, present mean 16.405 ms, GPU mean 6.287 ms, and 0 renderer bytes/frame. A
320x240 accurate capture matches the CPU oracle exactly: `matches: true`,
`differentPixels: 0`, `verticalFlip: false`, CPU and GPU hash `1573907397`
(`0x5DD1D7C5`). The same build also fixes device selection: without
`VK_ICD_FILENAMES`, `--vk-probe` now reports `Intel(R) HD Graphics 4000 (IVB GT2)`
instead of llvmpipe (discrete > integrated > virtual > other > CPU ranking).

**Vulkan Linux shell surface (`PLAT-08A`).** `--gl-backend vulkan` now runs the desktop
shell through an X11 child window (`VulkanVideoSurface` → `X11ChildSurface`). With the
Joypad Test disc and the goldstar BIOS, the shell logs
`Vulkan surface presented its first frame (swapchain 1060x466, output 1060x466, viewport 370,113 320x240)`
and the composited screen shows the pad card centered in the video area under the
default 4:3 integer-scale settings. The child is a depth-24 TrueColor window (the
Avalonia toplevel is depth-32 ARGB), has an empty `ShapeInput` region so pointer input
stays in Avalonia, and is raised above Avalonia's render window on each present.
Resizing the window to 1400x820 recreated the swapchain and scaled the viewport. A
Wayland-only session has no X11 display, so the shell falls back to the OpenGL
presenter (the offscreen Vulkan path is probe-only).

**Linux display-sleep inhibit (`PLAT-12`).** `LinuxDisplaySleepBackend` holds an
`org.freedesktop.ScreenSaver.Inhibit` lock through a persistent `python3-dbus` helper
(the D-Bus connection owns the inhibitor, so it must stay open). With the Joypad Test
disc running, the shell logged `Display-sleep inhibitor acquired (cookie 1192968952)`
and `dbus-monitor --session "destination='org.freedesktop.ScreenSaver'"` recorded the
`Inhibit` call and the same `uint32 1192968952`. Closing the window logged
`Display-sleep inhibitor released.` and the monitor recorded `UnInhibit` with the same
cookie; the same acquire/release pair was observed for cookies `1965464518` and
`307216972`. Runs with `DBUS_SESSION_BUS_ADDRESS`/`XDG_RUNTIME_DIR` unset skip the lock
and stay clean, and `DisplaySleepPolicyTests` cover the run/pause/release transitions.

**Desktop exit segfault (`PLAT-13`, fixed 2026-11-17).** Closing the window after a
session exited `139` when `XDG_RUNTIME_DIR` was set. `coredumpctl` showed SIGSEGV in
`__run_exit_handlers` (a native `atexit` handler in an unloaded module) and the crash
reproduced with the software, OpenGL, and Vulkan backends. Triage:

- `ALSOFT_DRIVERS=null`, `alsa`, or `pulse` exited `0`; `ALSOFT_DRIVERS=pipewire`
  crashed, and the default driver order selects PipeWire on this host.
- `LD_PRELOAD=$HOME/5do-linuxgpu/libopenal.so` exited `0`, proving the handler belongs
  to libopenal and only crashes after Silk.NET unloads it.

Fix: `OpenAlAudioOutput` keeps one extra reference to the bundled `libopenal.so` on
Linux so the library stays mapped for the process lifetime. After the fix, software,
OpenGL, and Vulkan sessions (default drivers, PipeWire) each close with `exit=0`, audio
still reports `OpenAL audio ready (44100 Hz stereo)`, the display-sleep inhibitor still
acquires and releases, and `--smoke-test` reports `FRONTEND SMOKE OK 1.10.2`.

**Linux evdev gamepad (`PLAT-11`).** Validation with a virtual uinput pad found that
`EvdevGamepadSource.EventIoctl` encoded the request number in the ioctl **type** bits
and `'E'` in the number bits (`(number << 8) | 'E'` instead of
`('E' << 8) | number`). Every `EVIOCGBIT` therefore returned an error and the backend
rejected every device. After the fix, `--gamepad-probe` reports
`source=EvdevGamepadSource`, `connected=1`, and `pad0: buttons=South ...` for a virtual
pad with eight buttons, `ABS_X`/`ABS_Y`, and a hat. The probe now samples for two
seconds and merges the peak buttons/axes, because a single poll misses a press that
happens just after the device opens. `EvdevGamepadSourceTests` locks the kernel
encodings (`0x80604521`, `0x80084523`, `0x80144540`). The desktop user still needs the
`input` group (or a udev rule), as documented in [Installation.md](Installation.md).

**Linux real-device audio soak (`AUD-02`).** The framework-dependent frontend ran
`--audio-soak 600` with the Joypad Test disc on the default PipeWire endpoint:
600.04 s, 35,966 frames, 26,461,445 samples pushed, **0 dropped**, **0 underruns**,
0 OpenAL errors, DSP running, `ok: true`. This closes the AUD-01 VM hardware limitation.

**Real-machine acceptance (`PLAT-10`, 2026-11-17).** Self-contained `linux-x64` 1.10.2
frontend on the bare-metal host, Joypad Test CHD with the goldstar BIOS:

| Check | Result |
|---|---|
| Boot and video | 320x240 pad card; software, OpenGL 4.2, and Vulkan backends present |
| Fullscreen | `F11` → 1920x1080 at 0,0; `F11` again → 1060x620 at 440,282 |
| Screenshot | `F12` writes a 320x240 PNG. **Found and fixed:** with software/Vulkan the shell took the OpenGL capture branch and wrote a 1x1 image; `CaptureScreenshot` now requires the OpenGL presenter to be active |
| Save state | `F5` → `State saved to slot 1 (Joypad Test v1.0)` |
| Load state | `F8` → `State loaded from slot 1` |
| Pause | `Escape` → `Emulation paused` |
| Audio | Real-device soak, 0 dropped / 0 underruns |
| Gamepad | Virtual evdev pad drives the 3DO: the screenshot reads `PAD1:TWO MANY PRESSED KEYS` |
| Display sleep | Inhibitor acquired and released around the session |
| Library | 2 entries listed from 2 images |
| Exit | Window close exits `0` on software, OpenGL, and Vulkan |
| Optical drive | Not applicable: the host has no `/dev/sr*` |
| DPI matrix | Not exercised here; tracked by `PLAT-06` |

The screenshot path fix is covered by the manual check above; the presenter gate is
`_rendererKind == VideoRendererKind.OpenGl && !_openGlDisabled`.

**Defect found and fixed: GL swap-interval backend.** The GL probe reported
`vsyncBackend: "WGL_EXT_swap_control"` on Linux because Mesa's GLX proc-address loader
returns a non-null stub for `wglSwapIntervalEXT`. `SwapInterval.TryCreate` now probes
WGL only on Windows, and `SwapIntervalTests` covers the Unix GLX/EGL fallback (7 tests
pass). After republishing, the same 1280x720 vsync probe reports
`vsyncActive: true`, `vsyncBackend: "GLX_EXT_swap_control"`, 62.3 fps, and the
1920x1080 sharp-bilinear rerun reports 61.0 fps with present mean 1.859 ms and GPU mean
1.243 ms.

**Reproduce.**

```bash
export DISPLAY=:0 XAUTHORITY=$HOME/.Xauthority XDG_RUNTIME_DIR=/run/user/1000
cd ~/5do-linuxgpu
./FiveDo --smoke-test --smoke-output /tmp/smoke.txt
./FiveDo --gl-probe gl.json --gl-probe-size 1920x1080 --gl-probe-frames 120 \
  --gl-probe-warmup 30 --gl-probe-filter sharp-bilinear
VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/intel_hasvk_icd.json \
  ./FiveDo --vk-probe vk.json --vk-probe-size 1920x1080 --vk-probe-frames 30 \
  --vk-probe-warmup 5 --vk-probe-filter xbr
```

### 1.1cv Signed Linux artifacts and release key (2026-11-18)

**Scope (`REL-04`).** Publish a release keyring plus detached signatures for every Linux
artifact, and prove the chain from a clean download.

**Key.** ed25519 `Pure Logic Code (5DO releases) <admin@purelogiccode.com>`, fingerprint
`E69FF266D1FB01D3411578775C4C1E8EAFD44075` (key ID `5C4C1E8EAFD44075`), created
2026-11-18, expires 2029-11-18, no passphrase so CI signs unattended. The private key
exists only as the `LINUX_GPG_PRIVATE_KEY` repository secret; `LINUX_GPG_KEY_ID` holds the
fingerprint. `linux-packages.yml` now signs on every CI push (`secrets: inherit` in
`ci.yml`) and `release.yml` publishes the signatures with the tag.

**Run.** CI run <https://github.com/purelogiccode/5DO/actions/runs/44343039532> on
`bfe7af7`: both architectures built, the "Sign artifacts" step signed the two `.deb`, two
`.rpm`, both AppImages, both Flatpaks, both portable tarballs, and
`SHA256SUMS-linux.txt`, and the publish job verified the signed APT/RPM mirror trees and
installed the `.deb`/`.rpm` (including `5do-cli doctor`, which now exists in the
bundles).

**Local verification (Windows, GnuPG 2.4.8, fresh keyring).**

- Importing `5do-archive-keyring.gpg` yields exactly the fingerprint above; the keyring
  is 266 bytes and each detached signature is 228 bytes.
- `gpg --verify` reports `Good signature` (exit 0) for `SHA256SUMS-linux.txt`,
  `5do_1.12.0_amd64.deb`, `5do-aarch64.flatpak`, and `5do-x86_64.AppImage`.
- Recomputing the manifest gives **8/8 matching** SHA-256 hashes.

**Release verification (v1.13.0, 2026-11-18).** Downloading `5do-archive-keyring.gpg`,
`SHA256SUMS-linux.txt` (and `.asc`), and `5do_1.13.0_amd64.deb` (and `.asc`) from
<https://github.com/purelogiccode/5DO/releases/tag/v1.13.0> into an empty directory
reproduced the fingerprint, reported `Good signature` on the manifest and on the `.deb`,
and matched the manifest hash `0cd394904b84588f82ec710b3f54fa734db17bda29526a4ffd7e90f6dfa274a5`.
The release carries the five bundles, both Flatpaks, both AppImages with `.zsync`, both
`.deb`/`.rpm` sets, the keyring, the signed manifest, and a `.asc` per Linux artifact.

**Notes.** The key is a single sign key rather than an offline primary plus signing
subkey; rotation therefore publishes a new key and keeps the old keyring available
([LinuxDistribution.md](LinuxDistribution.md) §4). A `workflow_dispatch` run against the
v1.12.0 release bundles also signed correctly but failed later at `5do-cli doctor`,
because those released bundles predate the command; that is unrelated to signing.

### 1.1cu Void-color scanout fill on the GPU presenters (2026-11-18)

**Scope (`UX-33`, option 4, color slice).** Paint the letterbox/pillarbox bars that the GPU
presenters own with the configured void color instead of hard-coded black, so
`VoidAreaColor` stops being a software-presenter-only setting.

**Change.** `RendererSettings.VoidAreaColor` (`0xAARRGGBB`, default `#FF101010`) is filled
from `AppSettings.ResolveVoidAreaColor()` by `ToRendererSettings()`. Every backend now
clears its final target with that color: the Vulkan scale and FSR-RCAS passes, the OpenGL
FSR and scale branches (`uVoidColor`), and the Direct3D 11 FSR-RCAS and scale passes
(`VoidColor` in the constant buffer). The Vulkan and D3D11 scale shaders also use the color
for the out-of-rect fragments they already rendered, which is where most of the visible bar
comes from; the pattern stays shell-composited.

**Push-constant alignment.** The Vulkan color is a `vec4` that follows five floats, so
std430 places it at offset 64 rather than 52. `PushConstants` carries explicit
`Pad2`/`Pad3`/`Pad4` fields to keep the C# layout identical for every shader that shares
the block; without them the shader read uninitialized bytes and painted
`(255,0,0)` in the bars.

**Tests.** `RendererSettingsTests` covers the default, the packed-ARGB to float conversion,
and the black/white/default extremes. `AppSettingsStoreTests` gained `ParseColorArgb`
(`#RRGGBB` and `#AARRGGBB`) and a `ToRendererSettings` wiring case.

**GPU evidence (Windows 11, RTX 4070, Debug build).** A 320x240 synthetic frame was
rendered into an 800x450 target with 4:3 letterboxing on all three backends; left and right
bars read exactly `(16,16,16)` in the Vulkan, OpenGL, and Direct3D 11 captures while the
video rectangle keeps its own pixels. Repeating the run with the default temporarily set
to `#FF3366CC` and `#FF00FF00` produced `(51,102,204)` and `(0,255,0)` in every backend, so
the configured value, not a constant, reaches each clear. The probes normally render with
`AspectMode.Stretch` (no bars); the capture run built them with `AspectMode.FourThree` and
the shipped defaults are unchanged.

**Reproduce.** Set `Aspect = AspectMode.FourThree` in `VkProbeRunner`, `D3dProbeRunner`, and
`GlProbeWindow` (the shipped probes use `Stretch`), rebuild, then:

```powershell
dotnet build src/FiveDo.Frontend.Avalonia/FiveDo.Frontend.Avalonia.csproj -c Debug
./src/FiveDo.Frontend.Avalonia/bin/Debug/net11.0/FiveDo.exe `
  --vk-probe artifacts/void-vk.json --vk-probe-size 800x450 --vk-probe-capture artifacts/void-vk.png --vk-probe-frames 3
./src/FiveDo.Frontend.Avalonia/bin/Debug/net11.0/FiveDo.exe `
  --gl-probe artifacts/void-gl.json --gl-probe-size 800x450 --gl-probe-capture artifacts/void-gl.png --gl-probe-frames 3
./src/FiveDo.Frontend.Avalonia/bin/Debug/net11.0/FiveDo.exe `
  --d3d-probe artifacts/void-d3d.json --d3d-probe-size 800x450 --d3d-probe-capture artifacts/void-d3d.png --d3d-probe-frames 3
```

### 1.1ct macOS presentation and Retina matrix (2026-11-18)

**Scope (`PLAT-17`).** Validate the macOS presentation matrix — windowed, live resize,
fullscreen, 1x/2x Retina scaling, logical versus physical pixels, the 320x240 capture
size, and 4K offscreen output — on the rented NoMac host.

**Host/build.** NoMac Apple M5 Pro (Virtual), macOS 26.6.2, arm64, Apple Paravirtual GPU,
one 1440x900 display, MoltenVK 1.4.2 and `vulkan-loader` 1.4.363 from Homebrew, .NET
11.0.100 SDK in `~/.dotnet`. Release build of the synced `master` tree.

**Presentation matrix.** `--gl-backend vulkan --bios bios/panafz10.bin "games/Wolfenstein
3D (USA).chd"`; sizes are AppKit points, drawables are `CAMetalLayer` pixels, and every
row keeps a 4:3 viewport:

| Surface | Window (points) | Drawable (pixels) | Scale | Viewport | Result |
|---|---:|---:|---:|---|---|
| Windowed boot | 1060x466 | 1060x466 | 1.0 | 370,113 320x240 | pass |
| Resize | 900x620 | 900x438 | 1.0 | 290,99 320x240 | pass |
| Resize | 1250x706 | 1250x524 | 1.0 | 305,22 640x480 | pass |
| Fullscreen (`--fullscreen`) | 1440x900 | 1440x900 | 1.0 | 240,90 960x720 | pass |

Fullscreen fills the 1440x900 display with 240 px pillarboxes and the title screen is
not stretched. `--vk-window-probe-size 320x240 --vk-window-probe-filter accurate
--vk-window-probe-capture /tmp/vk-320.png` reports `ok: true`, 60.0 fps, 0 bytes/frame,
and `parity { compared: true, matches: true, differentPixels: 0, cpuHash: 643038405,
gpuHash: 643038405 }`; the PNG is 320x240. `--vk-probe-size 3840x2160 --vk-probe-frames
60` reports `ok: true`, 3840x2160 output, 843.7 fps, and 0 bytes/frame.

**320x240 capture.** With the window at 1250x706, F12 saved
`Wolfenstein 3d-20261118-132736-f001561.png` as a 320x240 PNG plus its metadata sidecar,
so the screenshot path stays at the emulated resolution instead of the window size:

![Native 320x240 capture](assets/screenshots/macos-native-320x240.png)

**Tests.** `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release --no-build`:
**2,429/2,429 passed** in 10 s.

**Retina 2x limitation.** The virtual display exposes 11 modes and every one is 1:1
(`CGDisplayCopyAllDisplayModes` reports `pixelWidth == width` for all of them);
`NSScreen.backingScaleFactor` is 1.0. A private `CGVirtualDisplay` created with the
`hiDPI` setting did create an extra 2560x1600 screen, but macOS also gave it only 1x
modes, so scale 2 could not be exercised end to end. The drawable math it would drive
is covered by `PixelSizeTests` and `MacMetalSurface`.

**Reproduce.**

```bash
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:/opt/homebrew/bin:$PATH"
dotnet build src/FiveDo.Frontend.Avalonia/FiveDo.Frontend.Avalonia.csproj -c Release
./src/FiveDo.Frontend.Avalonia/bin/Release/net11.0/FiveDo --fullscreen --gl-backend vulkan \
  --bios bios/panafz10.bin "games/Wolfenstein 3D (USA).chd"
./src/FiveDo.Frontend.Avalonia/bin/Release/net11.0/FiveDo \
  --vk-window-probe /tmp/vk-320.json --vk-window-probe-size 320x240 --vk-window-probe-filter accurate \
  --vk-window-probe-capture /tmp/vk-320.png
```

### 1.1cs Emulation-health badge (2026-11-18)

**Scope (`UX-33`, option 3 of 4).** Surface frame pacing and audio underrun state as a
status-bar badge that reads the existing counters.

**Change.** `EmulationHealthEvaluator` (`FiveDo.Host`) turns one `CoreStatus` snapshot plus
the OpenAL underrun/dropped totals into an `EmulationHealth` verdict: **Idle**, **Good**
(`OK`), **Warning** (`Watch`), or **Critical** (`Issue`). Rules: red below 75% of the
audio-derived target rate or on three underruns in one tick; amber below 95%, when the
display shows fewer frames than the emulator produced, on any underrun/dropped delta, or
when run-ahead disables itself; green otherwise. The status bar draws a colored dot and
the short label between the renderer text and the FPS counter, and the tooltip carries the
sentence. The badge is presentation-only.

**Tests.** `EmulationHealthTests` (10) cover idle, good at 60 Hz, good at a 50 Hz PAL
target, amber/critical pacing thresholds, amber on one underrun, red on three, historic
underruns not keeping the badge amber, display-behind, and run-ahead auto-disable.

**Visual evidence.** With Wolfenstein 3D running on the software presenter, the status bar
shows the green dot and **OK** next to `59.9 fps`:

![Emulation-health badge](assets/screenshots/health-badge.png)

### 1.1cr Named void patterns: 4DO, Bumps, Metal (2026-11-18)

**Scope (`UX-33`, option 2 of 4).** Add the Phoenix/4DO named backdrop patterns next to
the existing solid/checker/grid/scanline fills.

**Change.** `VoidPattern` gains `FourDO`, `Bumps`, and `Metal`. `MainWindow.CreateVoidBrush`
now renders all three procedurally (no third-party artwork): a 32 px diagonal blue gradient
for 4DO, a 16 px tile of soft bumps, and 16 px brushed-metal streaks. The settings combo
lists the new values automatically and the pattern is stored as its enum name, so existing
settings files keep loading.

**Tests.** `VoidPatternTests` parses the new names case-insensitively (`FourDO`, `fourdo`,
`bumps`, `METAL`) and still falls back to `Solid` for invalid values. `VoidBrushTests`
asserts that Solid returns a `SolidColorBrush`, every other pattern returns a tiled
`DrawingBrush` with a drawing, and 4DO uses the 32 px tile while the others use 16 px
(19 pattern/brush tests pass).

**Visual evidence.** With `VoidAreaPattern=FourDO`, `VoidAreaColor=#FF141414`, and a 12 px
void border, the software presenter shows the new gradient filling the pillarbox area
around the booting Wolfenstein 3D image (`--gl-backend software`). The native GPU
presenters still paint their own black letterbox inside the swapchain; filling that
scanout area is the remaining part of the "background expansion/scanout borders" option.

![4DO void pattern](assets/screenshots/void-pattern-fourdo.png)

### 1.1cq Audio channel swap (2026-11-18)

**Scope (`UX-33`, option 1 of 4).** Add a Phoenix/4DO-style left/right audio channel swap
that changes only live output and never emulation state.

**Change.** `ChannelSwapAudioSink` (`FiveDo.Audio`) exchanges the channels of every sample
and forwards it. The frontend wraps the OpenAL sink when **Settings > Audio > Swap left
and right audio channels** is on (applies live, no restart), and the CLI exposes
`--audio-swap`. WAV recordings and the audio hash stay upstream of the swap by design;
`AppSettings.AudioChannelSwap` is persisted (schema version 9).

**Tests.** `ChannelSwapAudioSinkTests` (4) cover the channel exchange, mono invariance,
reset forwarding, and hash invariance when `HashingAudioSink` wraps the swap;
`AppSettingsStoreTests.Save_WritesTheCurrentVersionAndRoundtrips` now round-trips
`AudioChannelSwap` (40 tests pass in the focused run).

**Device-queue evidence.** With `ALSOFT_DRIVERS=null` and `FIVEDO_AUDIO_TAP` set, two
900-frame Wolfenstein 3D runs (with and without `--audio-swap`) report the same
`frame hash 0xb968ff55` and `audio hash 0x33c62db1`. The tap files are the exact PCM
queued to OpenAL: 65,015 and 65,506 frames, 4,596/3,833 non-silent, and at offset 0 every
one of the first 4,096 compared frames satisfies `swap[i] == (raw[i].Right, raw[i].Left)`
— i.e. the queued output is exactly the raw stream with the channels exchanged.

**Reproduce.**

```bash
ALSOFT_DRIVERS=null FIVEDO_AUDIO_TAP=/tmp/raw/tap \
  5do-cli run "Wolfenstein 3D (USA).chd" --bios panafz10.bin --frames 900 \
    --audio openal --audio-hash --audio-buffer 100
ALSOFT_DRIVERS=null FIVEDO_AUDIO_TAP=/tmp/swap/tap \
  5do-cli run "Wolfenstein 3D (USA).chd" --bios panafz10.bin --frames 900 \
    --audio openal --audio-swap --audio-hash --audio-buffer 100
```

### 1.1cp Software-center metadata and MIME typing (2026-11-18)

**Scope (`REL-06`).** Confirm in a real software center that the AppStream metainfo,
icons, desktop entry, and MIME declarations render for an installed package, and that a
plain ISO keeps its ISO type.

**Host.** Linux Mint 22.3 (Cinnamon) Hyper-V guest, `5do_1.12.0_amd64.deb` installed with
`apt-get install ./5do_1.12.0_amd64.deb` (dwz/AppStream triggers ran), GNOME Software
46.0-1ubuntu2 from the Mint/Ubuntu archive, AppStream 1.0.2.

**Software center.** `appstreamcli refresh --force` updated the cache and
`appstreamcli search 5do` / `appstreamcli get io.github.purelogiccode.FiveDO` report the
component (`Name: 5DO`, `Summary: 3DO Interactive Multiplayer emulator`,
`Icon: 5do`). GNOME Software's **Installed** list shows *5DO* first with the 256 px icon;
its details page shows the icon, name, developer, summary, the full description, both
screenshots (Star Control II, Battle Chess), and an **Open** button. Screenshot:
`docs/assets/screenshots/gnome-software-5do.png`. `appstreamcli validate --no-net`
succeeds with one pedantic hint (`cid-contains-uppercase-letter`, required by the existing
Flatpak app ID). The GNOME Software "explore/search" catalogs do not list a locally
installed release asset, which is expected: 5DO is distributed as a release asset and not
through a repository.

**MIME.** A 1 MB file with `CD001` at offset 32769 queries as
`application/vnd.efi.iso`; on this shared-mime-info version that is the canonical type and
`application/x-iso9660-image`/`application/x-cd-image` are its aliases, so the ISO is not
retyped as a 3DO disc. `gio mime` reports 5DO as the default handler for
`application/x-3do-disc`, `application/x-cd-image`, and `application/x-iso9660-image`;
`.bin` queries as `application/x-3do-disc` and `.cue` keeps the system
`application/x-cue` type; `desktop-file-validate` accepts the desktop entry.

**Package contents.** The `.deb` installs `/usr/share/applications/5do.desktop`,
`/usr/share/metainfo/io.github.purelogiccode.FiveDO.metainfo.xml`,
`/usr/share/mime/packages/5do.xml`, `/usr/share/icons/hicolor/256x256/apps/5do.png`, and
`/usr/share/icons/hicolor/scalable/apps/5do.svg`; `rpm -qlp` shows the same five files in
the `.rpm`. KDE Discover was not exercised (no Plasma host); it reads the same AppStream
data.

**Reproduce.**

```bash
sudo apt-get install ./5do_1.12.0_amd64.deb gnome-software
sudo appstreamcli refresh --force
gnome-software --mode=installed          # Installed -> 5DO
xdg-mime query filetype real-cd.iso      # application/vnd.efi.iso
gio mime application/x-3do-disc
```

### 1.1co macOS native Metal surface (2026-11-18)

**Scope (`PLAT-14`).** Replace the macOS offscreen Vulkan plus bitmap-readback shell path
with a native `CAMetalLayer`/`NSView` surface through `VK_EXT_metal_surface`, including
swapchain creation, resize/`OUT_OF_DATE`, present-mode selection, and no per-frame CPU
readback.

**Host/build.** NoMac Apple M5 Pro (Virtual), macOS 26.6.2, arm64, Apple Paravirtual GPU;
MoltenVK 1.4.363 and `vulkan-loader` 1.4 from Homebrew; .NET 11.0.100 SDK in `~/.dotnet`.
Release build of `src/FiveDo.Frontend.Avalonia` from the synced working tree.

**Native window probe.** `--vk-window-probe /tmp/vk-window.json --vk-window-probe-size
1920x1080 --vk-window-probe-frames 60 --vk-window-probe-warmup 10` reports `ok: true`,
`offscreen: false`, renderer `Apple Paravirtual device`, **60.144 fps**, `vsyncActive:
true`, `vsyncBackend: "fifo"`, and `rendererAllocatedBytesPerFrame: 0`.

**CPU parity.** `--vk-window-probe-size 320x240 --vk-window-probe-filter accurate
--vk-window-probe-capture /tmp/vk-320.png` reports `parity: { compared: true, matches:
true, differentPixels: 0, cpuHash: 4167670981, gpuHash: 4167670981, verticalFlip: false }`;
the 3,811-byte PNG is written.

**Desktop shell.** `--gl-backend vulkan --bios bios/panafz10.bin "games/Wolfenstein 3D
(USA).chd"` logs `Vulkan renderer ready: Apple Paravirtual device.` and `Vulkan surface
presented its first frame (swapchain 1060x466, output 1060x466, viewport 370,113
320x240)`, and the game renders in the window at `59.9 fps (auto)`. A live resize via
System Events to 900x620 then 1250x706 logs `Vulkan surface resized (swapchain 900x438 …)`
and `… (swapchain 1250x524, output 1250x524, viewport 305,22 640x480)`; `Emulation >
Fullscreen` logs `Vulkan surface resized (swapchain 1440x900, output 1440x900, viewport
240,90 960x720)` and the title screen fills the display with 4:3 pillarboxing.
Screenshots: windowed boot, resized gameplay, and fullscreen title screen.

**Suite and smoke.** `dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release`:
**2,403/2,403 passed** in 11 s (includes the new `ForMetal` and platform-guard tests).
`--smoke-test` writes `FRONTEND SMOKE OK 1.12.0`, `locale=en`, `firstMenuHeader=File`,
`windowState=Normal`.

**Implementation notes.** `VulkanSurfaceKind.Metal` carries a `CAMetalLayer*`;
`MacMetalSurface` builds an `NSView` + `CAMetalLayer` via Objective-C interop, keeps it
click-through with a runtime `hitTest:` subclass, converts top-left points to Cocoa
coordinates (and respects a flipped superview), and sizes the drawable from the backing
scale. The layer is not `framebufferOnly` because the presenter blits into the drawable.
The renderer enables `VK_EXT_metal_surface` and `VK_KHR_portability_enumeration` on the
instance and `VK_KHR_portability_subset` on the device when advertised. The offscreen
MoltenVK presenter and the CPU presenter remain fallbacks.

**Reproduce.**

```bash
export DOTNET_ROOT="$HOME/.dotnet" PATH="$HOME/.dotnet:$PATH"
dotnet build src/FiveDo.Frontend.Avalonia/FiveDo.Frontend.Avalonia.csproj -c Release
./src/FiveDo.Frontend.Avalonia/bin/Release/net11.0/FiveDo \
  --vk-window-probe /tmp/vk-window.json --vk-window-probe-size 1920x1080 \
  --vk-window-probe-frames 60 --vk-window-probe-warmup 10
./src/FiveDo.Frontend.Avalonia/bin/Release/net11.0/FiveDo --gl-backend vulkan \
  --bios bios/panafz10.bin "games/Wolfenstein 3D (USA).chd"
```

### 1.1cn Signed mirror repositories: APT and RPM (2026-11-17)

**Scope (`REL-05`).** Verify that `packaging/linux/build-apt-repo.sh` and
`build-rpm-repo.sh` produce installable signed `apt`/`dnf` trees for operators who mirror
5DO, and that the release assets install on stock Debian-family and Fedora clients.

**Key.** The project release key does not exist yet, so the run used a throwaway
`ed25519` certify+sign key (`3F198C116D795FA7073FA1A70EAF04E2B6C3A37B`, signing subkey
`BCFCF1ACFAF37E875C4424D755D15A234E3B574D`) in a private `GNUPGHOME`. Clients imported
only `5do-archive-keyring.gpg` as published by the scripts; no other key was trusted.

**Artifacts.** A fresh `linux-x64` 1.12.0 bundle was published from the Windows host
(`package-bundle.ps1`), unpacked in Ubuntu 22.04.1 under WSL, and packaged with
`build-deb.sh` / `build-rpm.sh` (`5do_1.12.0_amd64.deb`, 95,407,852 bytes;
`5do-1.12.0-1.x86_64.rpm`). `sign-artifacts.sh` produced the detached `.asc` files and the
keyring.

**Trees.** `build-apt-repo.sh --base-url http://127.0.0.1:8765/apt` produced
`dists/stable/InRelease`, `dists/stable/Release`, `dists/stable/Release.gpg`,
`dists/stable/main/binary-amd64/Packages(.gz)`, `pool/main/5/5do/5do_1.12.0_amd64.deb`,
`5do.list`, and `5do-archive-keyring.gpg` (+ `.asc`, `.fingerprint`).
`build-rpm-repo.sh --gpgcheck 0` produced `x86_64/5do-1.12.0-1.x86_64.rpm`,
`x86_64/repodata/repomd.xml` + `repomd.xml.asc`, `5do.repo`, and the same keyring files.
Both trees were served by `python3 -m http.server`.

**Ubuntu 22.04.1 (apt 2.4.8).** `gpg --verify Release.gpg Release` and the clearsigned
`InRelease` both report `Good signature` from the published keyring alone. `apt-get update`
fetched `InRelease` and `Packages`; `apt-get install 5do` installed 1.12.0 and its
X11/font dependencies; `/usr/bin/5do-cli --version` reports `5DO 1.12.0 (FiveDo)`,
`5do-cli selftest --json` reports `"ok": true`, and `apt-get remove` removed `/opt/5do`.

**Debian 13 (apt 3.0.3, dpkg 1.22.22).** Built with `debootstrap --variant=minbase trixie`
and entered with `chroot`. With only `5do-archive-keyring.gpg` under
`/etc/apt/keyrings`, `apt-get update` verified `InRelease`, `apt-cache policy 5do` reports
candidate 1.12.0, `apt-get install 5do` pulled the X11/GL dependencies, `/usr/bin/5do-cli
--version` reports `5DO 1.12.0 (FiveDo)`, `selftest --json` reports `"ok": true`, and
`apt-get remove` removed `/opt/5do`.

**Linux Mint 22.3 (apt 2.8.3, Mint wrapper).** The same tree, served locally in the Hyper-V
Mint VM: `apt-get update` verified `InRelease`, `apt-get install 5do` installed 1.12.0,
`/opt/5do/FiveDo` and `/opt/5do/FiveDo.Cli` are present with the `/usr/bin` symlinks, the
desktop entry, metainfo, and MIME XML are installed and `desktop-file-validate` accepts the
entry, `selftest --json` reports `"ok": true`, and `apt-get remove` removed the package and
`/opt/5do`. A separate unprivileged run on the bare-metal Mint host verified the same
repository and downloaded the package with `apt-get download` (95.4 MB).

**Fedora 45 (dnf5 5.4.6.0, rpm 6.1.0).** Built from the official
`Fedora-Container-Base-Generic-45-1.4` rootfs and entered with `chroot`. dnf5 fetched the
`gpgkey` URL, reported `Importing OpenPGP key 0xB6C3A37B ... The key was successfully
imported.`, and accepted the signed `repomd.xml` with `repo_gpgcheck=1`. `dnf install 5do`
pulled 51 packages including the X11/GL/font dependencies, installed 1.12.0, created the
`/usr/bin` symlinks, and `/usr/bin/5do-cli selftest --json` reports `"ok": true`. `dnf
remove 5do` removed the package and `/opt/5do`.

**Tamper checks.** Appending a package entry to `Packages` and regenerating `Packages.gz`
makes `apt-get update` fail with `File has unexpected size ... Hashes of expected file`
(exit 100) and `E: Some index files failed to download`. Editing `<revision>` in
`repomd.xml` makes dnf5 print `repomd.xml GPG signature verification error: Bad PGP
signature` and keeps the repository out of the transaction; restoring the file makes
`dnf makecache` pass again.

**Script change.** Both scripts now publish `5do-archive-keyring.gpg` (`.asc`,
`.fingerprint`) at the repository root, because the generated `5do.list`/`5do.repo` already
point there; `--no-keyring` opts out, and `LINUX_GPG_HOME` selects a non-default keyring.
`linux-packages.yml` gained a "Verify the mirror repository scripts" step that builds both
trees with a throwaway key and verifies the signatures and published keyring.

**Reproduce.**

```bash
export GNUPGHOME=/tmp/mirror-gnupg   # throwaway key, or the release key
bash packaging/linux/build-apt-repo.sh --repo-dir /srv/5do/apt \
  --base-url https://mirror.example.internal/5do/apt --key-id "$KEY" /srv/5do/debs
bash packaging/linux/build-rpm-repo.sh --repo-dir /srv/5do/rpm \
  --base-url https://mirror.example.internal/5do/rpm --key-id "$KEY" --gpgcheck 0 /srv/5do/rpms
```

### 1.1cg v1.10.1 continuity and startup release validation (2026-11-15)

**Release contents.** v1.10.1 ships RetroAchievements save-state progress persistence,
the `FiveDo` desktop apphost, deferred/ReadyToRun startup, the fullscreen pause/Escape
flow, the localized loading overlay, and absolute release-note links. The version is
`1.10.1` in `FiveDoVersion` and `Directory.Build.props`.

**Local gates.** Full suite **2,344/2,344** passes in Debug. Build, locked restore,
`dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` are clean.
The local Windows x64 bundle reports `5DO 1.10.1`, passes `selftest`, writes
`FRONTEND SMOKE OK 1.10.1`, and contains no runtime/PDB/XML files.

**CI and release.** CI run
<https://github.com/purelogiccode/5DO/actions/runs/43760004443> passed build/test on
Windows/Linux/macOS, the RID-agnostic lock check, format, benchmark gates, trimmed
CLI/frontend, both NativeAOT apphosts, the six bundle smoke jobs, and the aggregate
gate. Platform runtime validation run
<https://github.com/purelogiccode/5DO/actions/runs/43760004576> passed. Release run
<https://github.com/purelogiccode/5DO/actions/runs/43760492909> published six bundles and
`SHA256SUMS.txt` at <https://github.com/purelogiccode/5DO/releases/tag/v1.10.1>; all
six checksums verify. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43760004392> deployed the Pages site
and wiki; `WhatsNew.html`, `ReleaseNotes-1.10.1.html`, and `wiki/Release-1.10.1` return
HTTP 200. Checksums and bundle details are in [Installers.md](Installers.md) §1.10.1.

### 1.1cd v1.9.1 localization and Escape release validation (2026-11-14)

**Release contents.** v1.9.1 ships the nine-catalog localization update, the reversible
locale-switching fix, the two-step Escape pause/quit shortcut, and the clean
warning-severity InspectCode gate. The version is `1.9.1` in `FiveDoVersion` and
`Directory.Build.props`; `CHANGELOG.md`, `WhatsNew.md`, `ReleaseNotes-1.9.1.md`, the
MkDocs navigation, README, installation/status pages, and curated wiki pages were
updated.

**Local gates.** Full suite **2,259/2,259** passes in Debug and Release. Locked restore,
build, `dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING`
report no warnings or errors. The Windows x64 framework-dependent bundle was built
locally, reports `5DO 1.9.1`, passes `selftest`, contains no runtime/PDB/XML files, and
writes `FRONTEND SMOKE OK 1.9.1` with `locale=fr`/`firstMenuHeader=Fichier`. The Japanese
smoke run writes `firstMenuHeader=ファイル`.

**CI.** Run <https://github.com/purelogiccode/5DO/actions/runs/43565870407> passed all
required jobs: Windows/Linux/macOS build-test, the RID-agnostic lock check, format,
benchmark gates, trimmed CLI/frontend, both NativeAOT apphosts, all six bundle jobs, and
the aggregate gate. The Windows build-test job was rerun once after an ILLink native
crash in the trimmed publish; the rerun passed. Docs run
<https://github.com/purelogiccode/5DO/actions/runs/43565870395> passed build, Pages
deploy, and wiki publishing.

**Release.** Tag `v1.9.1`; release run
<https://github.com/purelogiccode/5DO/actions/runs/43566963957> published
`5do-1.9.1-win-x64.zip`, `5do-1.9.1-win-arm64.zip`,
`5do-1.9.1-linux-x64.tar.gz`, `5do-1.9.1-linux-arm64.tar.gz`,
`5do-1.9.1-osx-x64.dmg`, `5do-1.9.1-osx-arm64.dmg`, and `SHA256SUMS.txt` at
<https://github.com/purelogiccode/5DO/releases/tag/v1.9.1>. All six checksums verify;
the assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`.

### 1.1ch Optical-drive follow-ups (2026-11-21)

**Hardware boot.** The issue #8 reporter booted burned CD-R games on a Pioneer BD-RW
BDR-S13JX and reached their FMV intro sequences, closing the SYS-21 hardware `Done when`
line. Physical CD-DA remains unsupported.

**JIT soft reset.** `Arm60.SoftReset` now leaves a pending flag that `FlushJitContext`
honors. Before the fix, a CLIO CSTAT store triggered the reset inside a compiled block,
then the block's interrupted PC/CPSR overwrote it (the local PC could become
`0xFFFFFFFC`). The reset PC/CPSR and `R14_svc` now survive the block boundary and the
next instruction executes from address zero. `ArmJitSoftResetTests` reproduces the
store-triggered reset with a custom bus and checks PC, CPSR, R14, SPSR_svc, the cleared
JIT cache, and the first instruction after the reset; the test fails without the fix.

**Input packet format.** `InputDeviceSet.HasPeripheral` now checks only active ports.
Disabled ports 7-8 left at `None` previously counted as peripherals and forced the Opera
daisy-chain packet for a single joypad. The 3DO BIOS expects the legacy 16-byte packet
in that configuration, so keyboard and gamepad input were missing. `InputManagerTests`
covers both the legacy and chain selections; the existing `PbusChainEncoderTests` still
cover an active peripheral within the port count.

**Release review.** The same pass made the automatic PBUS port count ignore trailing
`None` slots, stopped direct `SetDevice(None)` calls from growing the polled chain,
centered the welcome guide on the screen and sized it for the discovered-BIOS panel, and
aligned the Direct3D 11 Arcade CRT scanline/mask clamps with OpenGL and Vulkan.
`InputDeviceSettingsTests`, `PbusEncoderTests`, `InputManagerTests`, and the
`ShaderSourceTests` cover the changed paths.

**Verification.** Full suite **2,561/2,561**, build 0 warnings/0 errors,
`dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` clean.

### 1.1ci 3DO collection optical sweep and BIOS matrix (2026-11-21)

**Inventory and track probe.** The local `J:\Panasonic 3DO` collection contains **1,366
CHD images** and **496 unique game IDs**, all known to the database. Every image opened
successfully with `DiscImageFactory.Open`, and for every track the first, middle, and
last native sector was read without an error. Track layout: **1,363 single-data-track**
images, one 4-track audio-only disc (Oyaji Hunter Mahjong CD-Audio), one 14-track
audio-only disc (A&M Music Sampler), and one 99-track audio-only disc (D's Diner
Director's Cut CD-Audio). There are no mixed-mode data+audio images in this collection.

**Full sector verification.** One representative image for each of the 496 unique game
IDs, including all three audio-only discs, was read end-to-end with `DiscVerifier`:
**496/496 verified, 0 read errors, 0 short reads**. The three audio-only discs were also
verified separately (102,265 + 55,745 + 96,962 sectors). The verification uses the
native track path, so audio frames are checked, not just 2048-byte data sectors.

**Physical drive confirmation (issue #8).** The reporter's Way of the Warrior CD-R
reported one data track at 157,996 frames. `disc verify E:` read
**157,996/157,996 sectors**, 0 errors, hash `0x84b2bef01d157a9f`, matching the CHD's
full-verification hash exactly. The burn contains no CD-DA track: `disc audio E:
--track 1` correctly rejected track 1 as data. CD-DA requires an audio CD or a
mixed-mode disc; `disc audio` now auto-selects the first audio track when `--track` is
omitted, and explains when a data-only disc has no CD-DA.

**BIOS matrix.** 26 boot cases at 3,000 frames all returned `ok: true` with no errors:

- US NTSC: WOTW USA and Gridders USA with `panafz1`, `panafz10`, `goldstar`, and
  `sanyotry`; auto-selection chose FZ-10.
- Arcade: Crime Patrol, Mad Dog II, Orbatak, and Shootout at Old Tucson RE3 with
  `panafz10-patched` + `3do_arcade_saot`; Crime Patrol auto-selected the patched FZ-10.
- Japan: Oyaji Hunter Mahjong, D's Diner Disc A, 3DO de Shiru Miru Asobu, WorldCup Super
  Stadium, and Gridders with `panafz10j`; the two Kanji-dependent titles also loaded
  `panafz10ja-anvil-kanji` as BIOS2.
- PAL: WOTW Europe and Gridders Europe with `panafz10e-anvil`; auto-selection chose the
  Anvil FZ-10E.
- Audio-only: A&M with FZ-10, FZ-10J, GoldStar, Sanyo, and FZ-1; D's Diner CD-Audio and
  Oyaji CD-Audio with FZ-10/FZ-10J. The player lists the TOC but the FZ-10 transport
  stays at STOP; the same behavior is documented for 4DO (SYS-01).

**`disc verify` progress.** Non-JSON verification now prints the opening path, total
sector count, and periodic progress (track, sectors, percentage, MiB) to stderr; `--json`
remains a single clean document. The verifier also uses `ITrackedDiscSource.TotalSectorCount`
for `ok`, so a mixed-mode disc with audio after the data volume is not reported short.
`DiscVerifierTests` covers the progress callback and the data-volume/mixed-mode case.

**`disc audio` CD-DA extraction.** The new command writes one audio track to a 44.1 kHz,
16-bit stereo WAV through `ReadTrackSector`. A synthetic CUE with a data track followed by
an audio track verified the command end to end (`CliProcessTests`), and the same command
works with a physical drive (`disc audio E: --track N --out ...`). This gives a direct
way to confirm raw CD-DA on hardware without relying on the inert FZ-10 player transport.

**Verification.** Full suite **2,579/2,579**, build 0 warnings/0 errors,
`dotnet format --verify-no-changes`, and `jb inspectcode --severity=WARNING` clean.

### 1.1cu Alcohol MDS and CloneCD CCD readers (2026-11-26)

**Synthetic container tests.** `MdsCcdDiscImageTests` builds a raw 2352-byte
data+audio image and a matching MDS v1 descriptor and CloneCD descriptor. Both readers
open a single data track and a mixed-mode data+audio disc, expose the same logical track
table, read the expected user data and raw audio, and match `GameId.Compute` against the
equivalent `BinImage`. The factory opens `.mds` and `.ccd` by extension and by header
when the extension is ambiguous; malformed descriptors, missing data files, and missing
`.img` files fail with `DiscImageException`.

**MDS v2 fixture smoke.** The MDSSharp `test_compress.mds` + `.mdf` fixture
(`D:\repos\CSharp_CHDStudio\CHDStudio.Tests\Fixtures\MdsV2`) opens through
`MdsDiscImage` as one 177-sector data track; compressed track data is decoded by
MDSSharp and the adapter returns user-data sectors. The password-protected fixture is
expected to fail without a password, and the encrypted/compressed paths are covered by
MDSSharp's own suite.

**Limits.** No real 3DO MDS or CCD image is present on the local corpus, so the
600-frame boot-hash parity check remains pending. CloneCD scrambled data tracks and
password-protected MDS images without a supplied password are rejected with actionable
messages.

### 1.1cv High-refresh frame interpolation (2026-11-26)

**Unit coverage.** `FrameInterpolatorTests` (13 cases) covers the first-frame path, exact
endpoint frames, 0.25/0.5/0.75 blends through the fixed-CLUT direct-color path, the
measured and explicit interval estimates, incompatible sizes and pixel aspects, line
state preservation, input immutability, reset, CPU-renderer presentation, and the
`BlendedFrames` telemetry. `VdlFrameMailboxTests.ReadWithSequence_ReturnsTheSequenceOfTheCopiedSnapshot`
covers the atomic sequence handoff used by all three presenters; `VideoAllocationTests`
keeps the interpolator at 0 managed bytes/frame in steady state. `AppSettingsStoreTests`
covers the >60 Hz/VRR gate and the JSON round-trip. Full suite **2,627/2,627**; build
0 warnings/0 errors; `dotnet format --verify-no-changes` clean.

**Runtime evidence (RTX 4070, 3440x1440 at 164 Hz, Windows 11, Road Rash EU,
`panafz1.bin`).** The status bar and overlay reported:

| Renderer | Emulated | Presentation | Notes |
|---|---:|---:|---|
| OpenGL 4.0 | 59.5-60.4 fps | 148-167 Hz | 164-165 Hz typical; `gpu 0.14-0.18 ms`; `present 0.41-2.76 ms` |
| Vulkan 1.2 | 59.8 fps | 132 Hz | swapchain 1590x697, live-resized to 1978x751 |
| Direct3D 11 | 60.0 fps | 83 Hz | 640x480 child surface |

Every run showed `interp` in the status bar, `audio ... u0 d0`, and input-to-submit
telemetry around 3.0-3.4 ms mean. The first blended frame logged a 16.13-16.28 ms field
interval on OpenGL; Vulkan and Direct3D logged their respective starts. The toggle-off
run presented at 167 Hz with no `interp` marker and no interpolation log.

**Hashes.** The presentation-independent 36,000-frame headless run kept `0x8929E80A`,
PC `0x0006826C` (`five-do-cli run "Road Rash...chd" --bios bios/panafz1.bin --frames 36000
--json`). Two independent 600-frame runs matched at `0x76175DC5`, PC `0x00001BD0`.

**Limits.** Blended frames use the 15-bit direct-color path (5 bits per channel); the
endpoint frames are exact. The visible output lags the newest field by up to one field
period. Bob deinterlacing on 480i content can ghost when fields are blended, so use
Auto/Weave or turn the toggle off for those titles. Direct3D 11 and Vulkan present through
dispatcher-driven child surfaces and measured lower than OpenGL on this host, though all
three stay above 60 Hz.

### 1.1cw Patterned GPU void bars and live CPU clock (2026-11-26)

**Pattern model.** `VoidPattern` moved to `FiveDo.Video` and is carried through
`RendererSettings.VoidPattern`. `VoidPatternTests`, `VoidBrushTests`, and the new
`VoidPattern_FlowsToRendererSettings` case cover the enum, the shell brush, and the
settings mapping. OpenGL adds `Shaders.VertexFullscreen`/`FragmentVoidPattern` and draws
the fullscreen pattern before the video pass (and again in `BlitOutputToWindow` when the
filtered image is offscreen); Direct3D 11 adds `VoidPattern.frag` and a fullscreen pass
before the scale/FSR draw; Vulkan adds `VoidPattern.frag` and a push-constant pass before
the final scale/FSR draw. `PatternScale` carries the physical/logical scale so the bars
match the shell.

**Visual evidence.** At 1612x986 on the RTX 4070 host, Checker rendered in the OpenGL
bars through both the direct window path and the fixed-output blit path; FourDO showed the
32 px diagonal gradient; Solid kept the configured `#FF101010` base. Checker also rendered
in the Direct3D 11 and Vulkan 1590x697 child surfaces. The shader source, HLSL compile, and
SPIR-V tests cover every pattern branch.

**Live CPU clock.** `FiveDoMachine.SetArmClock` updates `Tuning`, `Quartz`, `Madam`,
`Cdrom`, and `Clio` without recreating the machine. The desktop settings path calls it on
the emulation thread, so the change takes effect at the next frame boundary.
`LiveClockTests` (6) cover component-clock propagation, the frame count, invalid clocks,
a live switch matching a clock override of the same pre-switch state, a post-switch state
round-trip, and unchanged stock-speed runs. Full suite **2,638/2,638**; build 0
warnings/0 errors; `dotnet format --verify-no-changes` clean.

**Limits.** Grid, Scanline, Bumps, and Metal are covered by shader source/compile tests
and the shared pattern math; Checker and FourDO were the visual captures. The D3D/Vulkan
native child surfaces continue to use the existing child-window presentation path; the
pattern pass does not change their bounds or swapchain behavior.

### 1.1cx MP4 video recording (2026-11-26)

**Recorder.** `Mp4Recorder` streams presented BGRA frames to an external FFmpeg H.264
encoder and writes 44.1 kHz stereo PCM to a temporary WAV. On stop it muxes the encoded
video and AAC audio into the requested MP4 with `-movflags +faststart`. The recorder
prefers `libx264`, then `h264_nvenc`/`h264_qsv`/`h264_amf`/`h264_videotoolbox`, and falls
back to FFmpeg's `mpeg4`; FFmpeg is auto-detected from `FIVEDO_FFMPEG`, the apphost folder,
or `PATH`. The file is not bundled. `Mp4RecorderTests` (2) cover a real 10-frame
video+audio file and the no-frames error; they skip when FFmpeg is unavailable.

**CLI evidence.** FFmpeg 8.1.1 (libx264, h264_nvenc, AAC) on Windows 11 / RTX 4070.
`run "Road Rash..." --frames 3600 --record-mp4 win-rr-3600.mp4 --record-quality medium`
produced a 3,724,569-byte MP4: H.264 320x240 at 60000/1001, AAC 44.1 kHz stereo,
60.060 s; decoded audio peak 15,551, RMS 1,860.2, 663,778 silent samples (boot/logo),
0 clipped. The JSON reported `mp4Path` and `mp4Frames: 3600`. A 3,000-frame high-quality
run was 2,964,718 bytes at 50.050 s with peak 15,551 / RMS 1,788.2.

**Desktop evidence.** Invoking **File > Record MP4...** through UI Automation, choosing
`desktop-test.mp4`, recording for ~17.6 s, and invoking **Stop MP4 Recording** produced a
2,492,694-byte MP4: H.264 640x480 at 60000/1001, AAC 44.1 kHz stereo, 17.601 s, 1,056
frames; the decoded audio had peak 29,702, RMS 4,267.8, 28,745 silent samples, 0 clipped.
The start, save, and stop paths logged normally. A UI-automation pass opened Settings > Video,
selected MP4 quality **High**, pressed OK, and wrote `"Mp4Quality": "High"` to the isolated
settings file; `Mp4Quality_RoundtripsAndFallsBackToMedium` covers the Low/Medium/High JSON
round-trip and the Medium fallback for invalid values.

**Linux x64 evidence.** Ubuntu 24.04, FFmpeg 6.1.1 (libx264, h264_nvenc, AAC).
`Mp4RecorderTests` passed 2/2. A 3,600-frame Road Rash medium run produced a
3,728,689-byte 60.060 s H.264/AAC MP4; a 3,000-frame high run was 5,190,590 bytes with
decoded audio peak 15,491 / RMS 1,787.9. Quality sizes on the same 3,000-frame source
were **Low 1,720,357 / Medium 2,967,726 / High 5,190,590 bytes**. The frontend
`--smoke-test` passed with OpenGL 4.2.

**macOS arm64 evidence.** macOS 26.6.2 (Apple M5 Pro virtual), FFmpeg 9.0.2
(libx264, h264_videotoolbox, AAC). `Mp4RecorderTests` passed 2/2. A 3,600-frame
Wolfenstein 3D high run produced a 4,123,123-byte 60.060 s H.264/AAC MP4; decoded audio
peak 32,400, RMS 5,066.3, 0 clipped. The frontend `--smoke-test` reported
`FRONTEND SMOKE OK 1.17.1`.

**Review fixes.** The post-1.17.1 review fixed MDS/CCD relative paths, stored first-track
pregaps, split-volume truncation, companion-data cache identity, case-insensitive `.img`
lookups, and cache publication/cleanup. MP4 recording now keeps frame skip off while
Settings is saved, attaches the frame sink and audio tee in one core invocation, starts
the encoder inside the guarded path, reports the stored failure on a zero-frame finalize,
muxes through a sibling temp file with a 4:3 display aspect, caps the WAV with
`--record-frames`, stops on region changes, and cancels a zero-frame desktop stop without
a modal error. The MP4 tests no longer leave temp directories. The new relative-path and
pregap tests bring the suite to **2,644**.

**Limits.** Quality is Low/Medium/High (libx264 CRF 30/23/18). Pause omits the wall-clock
gap; fast-forward and rewind stop the recording before the timeline diverges. FFmpeg is
not bundled. The desktop menu was exercised on Windows; the Linux/macOS frontend smokes
pass and both use the same validated `Mp4Recorder` path. Full suite **2,644/2,644**;
build 0 warnings/0 errors; `dotnet format --verify-no-changes` clean.

### 1.1cy Automatic FFmpeg installation (2026-11-26)

**Downloader.** `FfmpegProvisioner` pins FFmpeg 6.1.1 Windows, 7.0.2 Linux, and 6.0
macOS static builds from the `eugeneware/ffmpeg-static` `b6.1.1` GitHub release. The
Windows x64 and arm64 entries use the x64 build (arm64 through Windows x64 emulation);
Linux x64/arm64 and macOS arm64 use their native builds. Each entry carries an HTTPS URL,
byte size, and SHA-256. The installer streams the file to a temporary name, hashes while
writing, rejects a size or hash mismatch, marks the Unix file executable, runs `-version`
and `-encoders`, and only then moves it beside 5DO. Read-only app folders and macOS app
bundles fall back to the user data `tools/` directory. The desktop dialog is behind
**Configuration > Install FFmpeg** and the missing-FFmpeg MP4 prompt; the CLI command is
`5do ffmpeg install`.

**Tests.** `FfmpegProvisionerTests` (7) cover the five pinned platform entries, rejects
x86 and Intel macOS, and confirms a checksum mismatch leaves no executable or temporary
file. The CLI install was run on Windows x64: 82,797,568 bytes, SHA-256
`04e1307997530f9cf2fe35cba2ca7e8875ca91da02f89d6c7243df819c94ad00`, version
`6.1.1-essentials_build-www.gyan.dev`; `ffmpeg status --json` reported the installed path
and encoders, and the installed binary produced a 600-frame H.264/AAC MP4 with DAR 4:3.
Linux x64 installed 7.0.2 (`e7e7fb30477f717e6f55f9180a70386c62677ef8a4d4d1a5d948f4098aa3eb99`)
beside the CLI and marked it executable. macOS arm64 installed 6.0
(`a90e3db6a3fd35f6074b013f948b1aa45b31c6375489d39e572bea3f18336584`) into
`~/Library/Application Support/5DO/tools/ffmpeg`, exercising the read-only app-bundle
fallback.

**Limits.** The download needs network access and is explicit, not automatic at startup.
FFmpeg is not bundled or redistributed. The Windows arm64 entry uses x64 emulation; a
native arm64 build can be supplied with `FIVEDO_FFMPEG`. The pinned version is updated
only by a 5DO release. Full suite **2,651/2,651**.

### 1.1cz Netplay loopback probe (2026-11-26)

**Protocol and tests.** `NetplayCodec` defines a versioned little-endian datagram format
for hello/hello-ack, redundant input history, frame/audio hashes, input requests, and
close. `LockstepSession` samples local input ahead, sends the newest eight samples in every
packet, waits for the peer's current-frame input, and publishes a frame plus cumulative PCM
hash after every frame. `NetplayContentHash` covers both BIOS images, the disc identity,
and every behavior-affecting tuning value. `NetplayMachinePeer` combines both controller
states into one PBUS packet and hashes a reusable `FrameBuffer`. Fifteen tests cover the
message round-trips and malformed input, content-hash sensitivity, two-peer scripted
determinism, every-third-packet loss, burst loss recovered by input requests, desync
reporting, timeout reporting, PBUS packing, and two-machine frame/audio equality.

**Determinism baseline.** Two CLI runs of Wolfenstein 3D (USA) matched frame, PC, and
audio hashes at 60/600/1,800/3,600 without input (`0x110E7DC5`, `0x110E7DC5`,
`0x66068F5C`, `0x2460BF33`) and with `tierb-10min.txt` (`0x110E7DC5`, `0x110E7DC5`,
`0x949D1B21`, `0xDE34C159`, `0xF5D013D6` including frame 1,200).

**Loopback evidence.** The `FiveDo.NetplayProbe` 36,000-frame run (10 minutes emulated,
delay 4) completed both peers at **240.7 fps** with **0 desyncs**, **0 host/join
checkpoint mismatches**, and **0 netplay/reference mismatches**; each peer exchanged
72,003 packets / 10,080,066 bytes (about **16.8 KB/s**), with a 27.73 ms maximum wait and
no explicit resends. The reference final frame at 35,999 was `0xBA80C0E9`. A 600-frame run
with 50 ms one-way latency and delay 8 completed at 128.3 fps with 0 mismatches; a
600-frame run dropping every third input packet completed at 389 fps with 0 mismatches.
The uncompressed snapshot is 9,348,653 bytes (5.06 ms capture, 2.31 ms restore); the
compressed state is 649,639 bytes (38 ms save, 24 ms load). The probe selected delay-based
lockstep for the first direct-IP increment; see [NetplayProbe.md](NetplayProbe.md).

**Limits.** The probe is developer-only: scripted input, no lobby/NAT traversal, no
authentication or encryption, no initial state transfer, no reconnect, and no desktop or
CLI host/join surface. The first increment remains joypad-only for two players. Full suite
**2,666/2,666**.

### 1.1da Direct-IP netplay host/join and reconnect (2026-11-26)

**Core and tests.** `NetplayControlCodec`/`NetplayControlChannel` add a versioned TCP
control channel for hello, join response, compressed state, state acknowledgement, and
close; `NetplayStateTransfer` captures and applies the compressed save-state and validates
the announced frame/hash/tuning warnings; `LockstepSession.StartNegotiated` starts the UDP
session after the TCP handshake without repeating the UDP hello, and `RequestStop` makes
the stop flag thread-safe. `NetplaySessionPbusSource` drives the session from the machine's
VBI PBUS read so the desktop shell can use the normal core thread; `CoreRunner.ReplacePbusSource`
swaps the source while preserving its latency wrapper. `NetplayWindow` performs host/join
handshakes and state transfer; `MainWindow.Netplay` attaches the session, publishes
frame/audio hashes from `FrameCompleted`, disables run-ahead/frame-skip/rewind/pause, and
offers reconnect. Twenty-six netplay tests now cover the codec, malformed input, content
fingerprint, scripted determinism, packet loss, burst loss recovered by input requests,
desync, timeout, state transfer, negotiated start, PBUS packing, machine equality, and
resume from a transferred state. Full suite **2,677/2,677**.

**Two-process CLI evidence.** `5do netplay host` and `5do netplay join` on Wolfenstein 3D
(USA) ran **36,000 frames** each with different P1/P2 scripts (`tierb-10min.txt` and
`tierb-panzer-start.txt`). Both completed in about 154 s with final hash `0x342EA767` and
audio `0xB6AB50D0`, matching the single-machine reference from the probe. The host sent
the compressed state at frame 0 over TCP; the UDP peers exchanged 10,080,066 bytes each
(about 16.8 KB/s). A 1,200-frame reconnect test dropped the first join after 300 frames;
the host resumed at frame 304, the second join ran 896 frames, and both finished with hash
`0xA328CCCC` and audio `0x8B40B3CB`. Raw reports:
[host](data/netplay-cli-36000-host.json),
[join](data/netplay-cli-36000-join.json),
[reconnect host](data/netplay-cli-reconnect-host.json),
[reconnect join](data/netplay-cli-reconnect-join.json), and the
[first dropped join](data/netplay-cli-reconnect-first-join.json).

**Desktop.** The frontend adds **Netplay > Host Session.../Join Session.../Stop Session**,
a host/join dialog with port/input-delay/wait-timeout fields, automatic reconnect prompts,
and session status. Startup automation (`--netplay-host` / `--netplay-join <host>`) drives
the same dialog for acceptance. Desktop host + CLI join and desktop join + CLI host both
completed 600 frames with matching frame/audio hashes:
`0x820256197` with audio `0x4248562501` and `0x56582933` respectively (the state frame and
sink timing differ between the two roles). Desktop host reconnect dropped the CLI join
after 150 frames, resumed at state frame 7367, and the second join ran 446 frames to
`0x820256197` / audio `0x1304768837`. The desktop session step now runs in
`BeforeFrame` rather than the V1 PBUS read, because one emulated frame can skip the V1 PBUS
read and leave the session one frame behind. The frontend `--smoke-test` passes. Raw
reports: [desktop host](data/netplay-desktop-host-600.json),
[desktop join](data/netplay-desktop-join-600.json), and
[desktop reconnect join](data/netplay-desktop-reconnect-join.json). A two-window
physical-controller smoke remains post-release hardening.

**Limits.** No lobby, matchmaking, NAT traversal, authentication, or encryption; two
players and joypads only. Pause, rewind, fast-forward, state load, frame skip, and run-ahead
are disabled during a session. See [UserGuide.md](UserGuide.md#netplay-direct-ip) and
[CliReference.md](CliReference.md#12c-netplay).

### 1.1db Lobby prototype (2026-11-28)

**Core and tests.** `FiveDo.Lobby` adds an ASP.NET Core 11 room service with room/join
codes, WebSocket signaling, per-room TCP control relays, UDP rendezvous/punch coordination,
and opaque UDP relay fallback. `FiveDo.Lobby.Protocol` carries the shared models, API
client, datagram codec, and relay framing; `FiveDo.LobbyProbe` exercises the room,
signaling, control relay, and UDP relay without an emulator. Eleven lobby tests cover the
datagram and relay codecs, room creation/join/authentication, content mismatch, the per-IP
room quota, expiry cleanup, TCP relay pairing, UDP rendezvous/relay forwarding, and direct
and relayed transport. Full suite **2,688/2,688**.

**Production evidence.** The public service at `https://lobby.purelogiccode.com` was
validated end to end on 2026-11-27: room create/join/delete returned `201/200/204`,
WebSocket signaling returned `101` with a `welcome` message, the TCP control relay paired
on `lobby-direct.purelogiccode.com:40000`, and `FiveDo.LobbyProbe --relay` exchanged 7 of
8 UDP ping/pong replies over the relay path; both peers exited `0`. Cloudflare runs the
host proxied with Full (strict), a cache-bypass rule, and an origin-secret transform;
direct-origin requests without the secret return `403`.

**Limits.** Two players, in-memory rooms, and no relay encryption. The desktop lobby UI,
XGrid client integration, room persistence, and automated origin-certificate renewal
remain. The app enforces 5 room creates, 20 joins, 10 signaling upgrades, and 120 total
requests per IP per minute; `/healthz` is exempt. The Cloudflare Free plan cannot enforce
the requested 30-requests/1-minute edge rule. See [Lobby.md](Lobby.md) §7.1 and §7.4 and
[ReleaseNotes-1.20.0.md](ReleaseNotes-1.20.0.md).

### 1.1dc Desktop lobby netplay (2026-11-28)

**Core and tests.** The desktop `NetplayWindow` adds **Use the online lobby**, a lobby URL
and display name, a join-code field, a room-code display, and automatic/relay/direct
transport selection while keeping the direct-IP host/join path. `LobbyNetplaySession`
parses the room id and bearer token for the host and join slots; `MainWindow` attaches a
`LobbyNetplayTransport`, closes the host room on stop, and reconnects through the stored
room token. New `LobbyNetplaySessionTests` cover host/join parsing and malformed room-id,
token, and slot rejection, and
`LibraryCacheTests.FromAndMatches_TolerateAnInvalidFileTimestamp` covers the out-of-range
Win32 timestamp path. Full suite **2,694/2,694**.

**Desktop acceptance.** Desktop host + CLI join (room `F9EH4J`, desktop result
`host F9EH4J`) and CLI host + desktop join (room `B5K46B`, desktop result `join B5K46B`)
each completed 600 frames through `https://lobby.purelogiccode.com` with `ok=true`,
`transport=direct`, final frame hash `820256197`, and audio hash `56582933`. The desktop
host used `HighResolution=True`; the CLI peer matched it with `--high-res`. A
self-contained win-x64 bundle built from master hosted room `YAZ5DP` and joined it with
the bundled CLI: 600 frames, `ok=true`, direct transport, frame hash `820256197`, audio
`56582933`. The published v1.21.0 win-x64 bundle repeated the run: room `3UTU8Z`, 600
frames, `ok=true`, direct, frame hash `820256197`, audio `56582933`.

**Limits.** The lobby remains a two-player prototype with in-memory rooms. Relay data is
not encrypted. XGrid client integration, room persistence, and matchmaking remain. See
[Lobby.md](Lobby.md) §3 and [UserGuide.md](UserGuide.md#netplay-direct-ip).

### 1.1dd Windows DirectInput gamepad hardware validation (2026-11-28)

**Device.** Sony DualSense Wireless Controller over USB
(`USB\VID_054C&PID_0CE6`, HID usage page 0x01 / usage 0x05) on Windows 11 x64, using the
`hidgamepad` HID class driver. The legacy `winmm` joystick API already reported the pad
as joystick 0, so the hardware was present and readable before the fix.

**Defects found and fixed.**

1. `DirectInputGamepadSource.TryCreate` looked for the `c_dfDIJoystick2` data export in
   `dinput8.dll`. The DLL exports only `DirectInput8Create` (confirmed with `dumpbin
   /exports`), so the DirectInput source always returned `null` and
   `WindowsGamepadSource` fell back to XInput, which cannot see a DualSense. The source
   now builds a managed DIDATAFORMAT with 8 axes, 4 POV hats, and 128 optional buttons.
2. The HID axes report 0-65535 (X at 32768 at rest), while the translator assumed
   -10000..10000, so the left stick read as full deflection. Each axis now gets
   `DIPROP_RANGE` -10000..10000.
3. The pad uses the PlayStation order: Z/Rz for the right stick and Rx/Ry for the
   triggers, with Square/Cross/Circle/Triangle at buttons 0-3, L2/R2 at 6/7,
   Create/Options at 8/9, and L3/R3 at 10/11. The backend detects the layout from the
   axis rest positions and maps the Sony button order.

**Probe results.** After the fix, `FiveDo --gamepad-probe` reported:

- `Windows gamepad backend ready (DirectInput 1 device(s), XInput fallback active)`
- `connected=1`
- rest sample `axes=1,-78,80,-10000,-10000,-156,0,0`, all POV `0xFFFFFFFF`,
  `layout=PlayStation`; mapped rest `lx≈0 ly≈0 rx≈0 ry≈0 lt=0 rt=0`
- all four face buttons held together: `buttons=South, East, North, West`
- Create + Options: `buttons=Start, Select`
- L3: raw `pressed=[10]`, `buttons=LeftStick`; R3: raw `pressed=[11]`,
  `buttons=RightStick`
- left stick right/down: `lx=1`, `ly=-1`; right stick left: `rx=-1`
- L2/R2: `lt=1`, `rt=1`
- D-pad Up/Down: `pov=0` / `buttons=DpadDown`

**Tests.** `DirectInputDataFormatTests` (header, object offsets, GUIDs, Windows
bootstrap), `DirectInputAxisMappingTests` (classic/PlayStation detection, ambiguous
samples, and normalization), and the existing translator tests (including the
PlayStation button order and digital trigger contacts) pass: 17/17. Full suite
**2,706/2,706**.

### 1.1de Unique-title render soak (2026-11-29)

**Setup.** The 5DO 1.21.0 Linux x64 bundle ran on the bare-metal `linuxgpu` host
(Linux Mint 22.3, i7-3615QM, 8 threads) against the read-only SMB mount
`/home/user/3DO` (`\\192.168.1.77\3DO` → `J:\Panasonic 3DO`). The runner is
`tools/full-library-soak.py`; it uses the 414 canonical files from
`docs/data/unique-corpus.csv`, automatic BIOS selection, the `tierb-10min.txt` input
script, and a per-title NVRAM file. Each title ran **30,000 frames** (60,000 for titles
whose beyond-title run took at least 60 s; Policenauts - Pilot Disk was capped at 10,000
after its 30,000-frame run stalled) with checkpoints and PNG captures at 120, 600,
1,200, 2,400, 3,600, 6,000, 10,000, and 20,000 frames plus the final frame. Work was
sharded across two to four workers; the systemd unit `5do-soak.service` resumed from
`results/runs/*/result.json` after a reboot or failure.

**Result.** 414/414 titles completed: **414 ok**, **0 timeouts**, **0 crashes**;
**412 rendered**, **1 minimal**, **1 no-render**. Elapsed time was 9 h 41 m for the main
pass at an average of 336.5 s per title. Bonogurashi was retried separately with a
3,600 s limit and completed 60,000 frames in 3,086.8 s (`0xF747F603`).

**Exceptions.**

- **Policenauts - Pilot Disk** completed at 10,000 frames (`0xF95C7B2D`). Its 30,000-frame
  runs stall after roughly 10,000 frames even with a 7,200 s limit, so the reduced cap is
  the recorded evidence; the post-10k stall remains open.
- **LameNES Emulator** renders its `HELLO, WORLD!` homebrew screen (0.43% non-black, 207
  colors); recorded as **minimal**, not a failure.
- **3DO Interactive Sampler CD, The** stayed black at every checkpoint and is the only
  **no-render** result. It is a media disc; the boot/auto-play path remains unverified.
- **San Diego Zoo Presents... The Animals!** renders at frame 2,400 (33 KB capture) and
  returns to black; the first capture set missed it, so the expanded set classifies it as
  **yes**.

**Evidence.** `docs/data/unique-soak.csv` has one row per title with status, render class,
frame count, frame hash, PC, disc/game ID, BIOS selection, audio hash, wall time, warnings,
and evidence path. `docs/RenderCapabilities.md` is the readable table, and
`docs/assets/soak/` holds one best-render PNG per title plus 11 contact sheets
(`docs/assets/soak/contact-sheets/renders-*.jpg`, 40 titles per sheet). The unique-title
tier of `TEST-09` has completed all 414 titles (Policenauts - Pilot Disk at a reduced
10,000-frame cap); the 1,371-image 10,000-frame tier is deferred by owner decision
(2026-11-29).

### 1.1df Disc patch manager (2026-12-10, SYS-30)

**Setup.** `Space Invaders Invaders (2014)(Mihai, Sebastian).chd` was converted with
`disc convert` to a 3,407,872-byte ISO (1,664 sectors). A one-record IPS patch replaced
the final four bytes with `DE AD BE EF`. A separate reference ISO was patched manually
with the same four bytes.

**Result.** `disc patch` produced SHA-256
`31059e764cc53769d8520e48e820dabd878c7274a392ec4c130760a1e9353f1b`, identical to the
manually pre-patched reference (`6784e911...` source). The source image was unchanged.
Both images booted for 600 frames with `panafz1.bin` (MD5
`f47264dd47fe30f73ab3c010015c155b`) and produced frame hash `0x110E7DC5`, PC
`0x0002ACB8`. The synthetic unit tests also cover
IPS literal/RLE records, IPS extension, BPS source read/copy, overlapping target copy,
BPS source-size and CRC rejection, malformed records, bad expected SHA-256 values, and
source/output path collision. See [DiscPatches.md](DiscPatches.md).

**xdelta3 (2026-12-11, SYS-32).** `DiscPatch` now applies xdelta3/VCDIFF patches with
LZMA or DJW secondary compression and validates per-window Adler-32 plus application-header
SHA-256 values. Committed fixtures under `tests/FiveDo.Tests/TestData/DiscPatch/` were
generated with real `xdelta3 3.0.11` (`-S none`, `-S lzma`, `-S djw`, `-W 16384`) and
round-trip byte-for-byte; the 17-window fixture covers persistent LZMA decoder state. The
FGK fixture is reported by `disc patch inspect` and rejected by the apply path with a typed
error. Real collection patches (Belzerion, Doctor Hauzer, Royal Pro Wrestling, Twinkle
Knights, Oyaji Hunter, Oukoku no Grand Chef, Supreme Warrior) were inspected for format,
window count, sizes, secondary compressor, and embedded hashes; their source discs are not
present, so they were not applied. See [DiscPatches.md](DiscPatches.md).

**CHD patch sources (2026-12-11, SYS-32).** CHDSharp's reader exposes CHD data as
decompressed sectors but has no hunk-write API (`ChdImageStream.CanWrite == false`;
`SetMetadata`/`DeleteMetadata` rewrite only metadata; `EncodeRaw`/`EncodeCd`/`Copy` write
new files). `DiscPatch` therefore patches a CHD source through a temporary cooked ISO and
re-encodes a `.chd` output as a flat 2048-byte-unit CHD. The tests create an 8-sector
deterministic ISO, encode it as a CHD with `DiscImageWriter`, apply an IPS patch to the CHD
source, and verify the patched ISO and patched flat CHD; `disc patch inspect --source
game.chd` checks the extracted data track and reports that in `note`. See
[DiscPatches.md](DiscPatches.md).

### 1.1dg Netplay completion, hard-cut, chat, and delay (2026-12-10, NET-02/NET-03)

**Completion race.** `Session_CompletesFinalFrameWhenCompletionNoticeArrivesFirst` holds
every input packet that carries the final frame until the joining peer has sent its normal
bye, so the host sees the completion notice before the last input. A normal bye now marks
the remote as completed instead of ending the session: the host keeps resending an input
request for up to two seconds, applies the recovered final frame, and both peers finish at
the target frame. A peer that receives the remote bye after applying its final frame now
sends its own normal bye, releasing any final held input instead of waiting out the grace
at frame 19 of 20. The test passes in 20/20 repeated runs (2026-12-12 audit).
`Session_RemotePeerStop_CompletesWithoutFailure` covers a user Stop Session mapping the
remote to `Completed`, and the content-hash test covers a same-game-ID disc whose full
data-sector hash differs; `DiscContentHashTests` checks that a later-sector change alters
the streamed fingerprint.

**Hard network cut.** `Session_IgnoresTransientSendFailures` and
`Session_IgnoresTransientReceiveFailures` use a transport that throws
`SocketException(AccessDenied/ConnectionReset)`; the session still reaches its normal step
timeout instead of letting the exception escape the emulation thread. `UdpNetplayTransport`
and `LobbyNetplayTransport` also convert send, poll, and receive socket errors into
best-effort packet loss. Chat text is normalized with `NetplayChatText`: control and
terminal-escape characters are removed and each line is capped at 200 UTF-8 bytes.

**Chat and delay tests.** `Chat_RoundTripsAndStripsControlCharacters`,
`Chat_RejectsEmptyOversizeAndInvalidUtf8`, `Session_DeliversChatOnceDespiteRedundancy`,
`JoinRequest_AutoDelayRoundTripsAndLegacyPayloadDecodes`, `DelayMessages_RoundTripAnd
RejectOutOfRange`, and `Recommend_RaisesTheDelayFromFreshHandshakeRttOnlyWhenEnabled` cover
the new wire fields, duplicate suppression, legacy request decoding, and the fresh-session
delay recommendation. The desktop adds **Netplay > Chat...** and enables the default
**Auto-tune input delay** for joins; the CLI adds `--auto-delay`/`--no-auto-delay`, an
interactive stdin chat relay, and `inputDelay` in `CliNetplayResult`.

**Limits.** These are unit and protocol tests. The 2026-11-29 two-NAT reconnect run was
repeated with the new completion handshake on 2026-12-18 and the hard-cut path was
re-exercised with a router-level UDP blackhole; see section 1.1dr.

### 1.1dh ODE virtual-disc guest API (2026-12-11, updated 2026-12-15, SYS-31)

- `CdromOdeTests` (12) covers the ODE identity at `0x93` and the unchanged legacy response
  without a root; the 2048-byte TOC list ordering (directories before `.cue`/`.iso`, dot and
  hidden entries excluded); `..`/enter/parent navigation at `0xC0`; the 16-byte `0xC1`
  window; playlist add and `0xC5` launch, including the rule that the restart latch completes
  only after the launch status drains; create/write/seek/read/close round-trip through the
  guest file buffer and `0xE7`; `../` and absolute-path rejection; `0xE8` data-FIFO buffering;
  status-only responses raising `PollStatus` until the status drains; and save-state blocking
  until `OdeRoot` is reassigned or a state is loaded.
- No-regression evidence: Road Rash (USA) 600 frames with `panafz10.bin`, with and without
  `--ode-root D:\Samples\3DO`, produced the same PNG SHA-256
  `F716D34AC431FDBA3113177C1F379BE25AC9D92020A501DF1C8C91A2D12C0A6D`.
- Desktop wiring (2026-12-11): `CoreRunnerTests.OdeLaunch_RaisesTheCallbackOnceWithTheSelectedImage`
  drives a playlist add and `0xC5` launch through `CdromDevice`, steps a frame, and checks
  that `OdeDiscLaunchRequested` fires exactly once with the selected path and that the
  pending request clears. `AppSettingsStoreTests` checks the `OdeRoot` round-trip, the
  missing-folder rejection in `TryResolveOdeRoot`, and the schema-12 default. The settings
  dialog stores the root in **Settings > Paths > ODE virtual disc root**; the desktop opens
  the launched image through the normal disc-open path and keeps netplay from swapping
  media mid-session.
- Real ODE-aware homebrew (2026-12-15): the 3DO ODE Menu release `v2026-11-07`
  (`boot.iso`, SHA-256 `426AEDA4903D91AA769B1C110199F99CE180285CD2BB44B60A4EBA238BEBA1DF`)
  booted in the CLI with `--ode-root`. The virtual root contained `boot.iso` and
  `Homebrew/` with `biofury.iso`, `Controller Test.iso`, and `jdef.iso`. A scripted pad
  sequence dismissed **SCAN THE CARD?**, opened `/Homebrew/`, selected
  `Controller Test.iso`, and chose START GAME. The transcript shows ODE `0x93` at frame
  434, folder change `0xC0` at frame 1400, TOC list `0xD1`, guest file writes
  (`_odemenu.idx` 48/78 bytes and `_odemenu.opt` 119 bytes) through
  `0xE1`/`0xE4`/`0xE5`/`0xE6`, and `0xC3`/`0xC4`/`0xC5` at frame 2290. 5DO opened
  `Homebrew/Controller Test.iso` and cold-reset at frame 2291. After 709 frames the
  launched title matched a standalone Controller Test run: frame hash `0x136A580F`, PC
  `0x000284EC`, gameId `b213fdb26f579f453d02235afd447817`, and the title PNG SHA-256
  `35CF526445B4E755C64DFC0FE289992D98755D4017FBE7B77B6BC2C7D2BAFECB`.
- The real run exposed two defects, both fixed: status-only ODE responses (`0xC0`,
  `0xC3`, `0xE2`, `0xE5`, `0xE6`, `0xE8`, `0xF0`) now raise `PollStatus` until their
  status drains so the real ODE driver completes, and the CLI launch path clears DRAM
  before the cold reset (otherwise the BIOS stayed at PC `0x1658`). The desktop open path
  already cleared DRAM. The CLI and desktop both open the selected image and cold-reset
  the machine after `0xC5`; the virtual-root setting is surfaced in **Settings >
  Paths**.

### 1.1di Turbo/autofire and macros (2026-12-11, UX-63)

- `InputAssistEngineTests` (16) covers Hold turbo timing at 10 Hz across the 3-on/3-off
  frame pattern and release; Toggle start/stop on rising edges; per-frame caching across
  multiple PBUS polls; frame rollback clearing toggles; keyboard release on focus loss
  preserving toggle/macro state while a full reset clears it; macro start/release at exact
  frames, trigger suppression, last-state hold, masked pass-through for unrelated
  buttons, and a macro step that explicitly re-adds its trigger; the no-binding fast path
  copying the live state; `InputManager` applying turbo with the machine frame provider
  and honoring the hardcore disable; profile JSON round-trip of turbo/macro entries;
  normalization of player/rate ranges, macro duration repair, duplicate turbo and macro
  trigger removal; deep cloning; turbo pulses decoded from the encoded PBUS packet; and
  `MacroCompiler` filtering the selected player, rebasing frames, appending a release
  when the script ends on a held button, and rejecting missing players/empty presses.
- The desktop `Input Bindings > Turbo & Macros` tab imports the `.txt` scripts written by
  **Emulation > Record Input**, rebases the selected player's entries to frame zero,
  appends a release when the recording ends on a held button, and exports the selected
  macro in the same format. The `Input Bindings` tab note and the runtime hardcore policy
  keep assists disabled in RetroAchievements hardcore mode; run-ahead is disabled while
  assist bindings exist. Recorded input, movies, and netplay capture the effective state
  because the engine runs before the recorder and PBUS encoder. A desktop UI automation
  run opened Input Bindings > Turbo & Macros, added an A/10 Hz/Hold binding, clicked OK,
  and found the `TurboBindings` entry in the saved `settings.json`.
- Residuals: macros replay controller buttons only (no pointer/lightgun/trackball or
  flightstick axes), a turbo-bound button replaces its normal held state, and duplicate
  turbo/trigger entries are reduced during normalization. See `KnownIssues.md`.

### 1.1dj Theme switch fix (2026-12-11)

- Root cause: `App.axaml` merges `Palette.axaml`, `ThemeLight.axaml`, and
  `ThemeHighContrast.axaml`. Avalonia's loader materializes each `ResourceInclude` as a
  loaded `ResourceDictionary`; `ThemeManager.FindStatics` only recognized
  `ResourceInclude` providers, so `_dark`, `_light`, and `_highContrast` stayed null.
  `Apply` returned early, the three original dictionaries remained merged, and the last
  (high contrast) won every resource lookup, leaving the theme switch stuck.
- Fix: each palette carries a unique marker key (`ThemeMarkerDark`, `ThemeMarkerLight`,
  `ThemeMarkerHighContrast`). `ThemeManager.ResolvePalettes` identifies the loaded
  dictionaries by those keys (with the old `ResourceInclude` URI path retained as a
  fallback), and `Apply` removes the two unselected palettes and inserts the selected one.
  `Apply` also maps Light to `ThemeVariant.Light` and Dark/HighContrast to
  `ThemeVariant.Dark`, so Fluent control templates (combo boxes, scroll bars, menus,
  tooltips) follow the palette.
- `ThemeManagerTests` checks the marker key on each palette file, resolves three
  constructed `ResourceDictionary` instances by marker (the failing runtime shape), and
  verifies the variant mapping. A desktop UI automation run switched Dark -> Light ->
  High contrast -> Dark -> Light and sampled the toolbar as `32,34,38` -> `228,232,237`
  -> `0,0,0` -> `32,34,38` -> `228,232,237`; the repeated light screenshot hash was
  identical.

### 1.1dk VID-20 true 2x production completeness (2026-12-12)

- Implementation: native-width VDL modes keep the four-plane 2x CEL layout and exact 2x
  bitmap/SPORT mirroring. `CompatibilityState.WideScreen` is derived from the active VDLP
  modulo; 384/512/640/1024-wide modes keep the CEL rasterizer at native coordinates, write
  the visible plane only, and are line-doubled by `Vdlp`. The old wide path produced a
  1280-wide frame containing only the left half of each line. CPU reads at a native address
  return plane 0 (the even-column native view), so read-modify-write sequences stay coherent.
  The true 2x CEL path caps its source clip at the active visible width, so a title that
  programs the hardware clip to 639 on a 320-pixel display cannot wrap scaled writes into
  the next scanline; this fixed DinoPark Tycoon, Dragon Tycoon Edge, and Adventures of
  Captain J in the no-input captures. Titles that display a separate 640-wide offscreen
  buffer through a 320-wide VDL remain per-title residuals.
  The CLI exposes `vdlMaxModulo`, `vdlWideLines`, `sportOperations`,
  `sportHighResolutionMirrors`, and `highResolutionVramReads`.
- Unit tests: `VdlpTests` covers 640-wide one-to-one sampling, the legacy 2x path, and
  the PAL2 320-wide CEL clip cap; `FrameAssemblerTests` covers mixed-width line tails and
  the pixel formats; `CelGoldenSceneTests` covers native-width four-plane writes and
  wide-mode native writes; `MemoryHighResolutionTests` covers mirroring, wide-mode
  no-mirroring, and the CPU read; `SportHighResolutionTests` covers per-plane page copies
  and wide-mode no-mirroring.
- Deep references (Windows x64, `bios/panafz1.bin`): Jurassic Park Interactive native
  `0xD5D6A993` at 63,000 and true 2x `0xF67CF55B` at the same frame, with identical PC; the
  65,000 pair is `0xC8FB9621`/`0xF75B56C7`. Family Feud at 9,000/12,000 is a 0.00% upscale in
  both directions. Road Rash at 6,000 shows edge-only high-res CEL detail (17.89% of pixels
  differ from a 2x upscale; the box-filtered downsample MAE is 3.05, and the HUD and geometry
  align) with no stale bottom rows. The native Road Rash autopilot gate remains
  `0x898FAD6E` at 20,000.
- Panel: the 50-title accuracy panel ran paired at 300 frames with the accuracy profile.
  All 50 pairs completed, 50/50 native hashes/PC/audio match the pre-change build, and the
  true-2x captures are 18 exact upscales and 32 black boot frames with 0 review rows. The
  panel's MAME `espnfit` image is replaced by the J: `ESPN Step Aerobics (1994)(IntelliPlay)(US)[!].chd`
  on the Linux host; the base and new runs use the same substitute.
- Corpus: the final Linux x64 run completed 377/378 pairs at 3,000 frames (Olympic
  Soccer's true-2x run exceeded the 900 s timeout; native completes, and the Windows x64
  run finished it in 901 s). All 378 native hashes/PC/audio match the pre-change build.
  Classification: 269 exact 2x upscales, 67 high-res CEL-detail frames, 3 shifted-detail
  frames, 5 black boot frames, 20 review rows, and 14 black-mismatch rows. True-2x frame
  hashes are identical on 377/378 titles between Linux and Windows x64; audio matches
  native on 349/378, and the 29 differences are the guest-state residual group. The
  per-title results and native parity are in `docs/data/vid20-true2x-corpus.csv`. The
  residual list and per-title guidance are in [`KnownIssues.md`](KnownIssues.md).
- Residuals: the mode remains opt-in; a true 4K internal CEL path remains a separate
  research item (`VID-01`). The `VID-21` GPU CEL probe is deferred; see
  [`GpuCelFeasibility.md`](GpuCelFeasibility.md).

### 1.1dl Recording settings (2026-12-12, UX-54)

- Settings: `AppSettings` schema 14 adds `Mp4Codec` (`Auto`, `LibX264`, `H264Nvenc`,
  `H264Qsv`, `H264Amf`, `H264Videotoolbox`, `Mpeg4`), `Mp4BitrateKbps` (0 = preset),
  `Mp4Resolution` (`Native`, `Sd480`, `Hd720`, `Hd1080`), `Mp4FrameRate` (0 = source),
  and `GifFrameRate` (default 30). `AppSettingsStore` normalizes invalid codecs and
  resolutions to `Auto`/`Native`, clamps the bitrate to 0-100000 kb/s, resets invalid
  MP4/GIF rates to their source/default values, and keeps older files on the documented
  defaults. Settings > Video > Recording exposes quality, codec, bitrate, resolution,
  MP4 frame rate, and GIF frame rate.
- Recorder: `Mp4Recorder.Start` now takes `VideoRecordingSettings`, validates the ranges,
  reads FFmpeg `-encoders` before the first frame, and throws
  `RecordingCodecUnavailableException` for an explicit missing encoder. Auto keeps the
  existing libx264 -> hardware H.264 -> mpeg4 preference. A fixed bitrate emits `-b:v`
  (plus `-maxrate`/`-bufsize` for libx264); otherwise the Low/Medium/High CRF mapping is
  unchanged. Frames are nearest-neighbor scaled to the selected output size, and lower
  capture rates use the same accumulator decimation as `GifRecorder`; audio and
  emulation stay at full speed. `DescribeSettings()` reports the effective encoder,
  bitrate, size, and rate.
- CLI: `run` accepts `--record-codec`, `--record-bitrate`, `--record-resolution`,
  `--record-mp4-fps`, and `--record-gif-fps` (the existing `--record-fps` remains a GIF
  alias). Text output prints an `mp4 settings:` line; JSON adds `gifFrameRate`,
  `mp4Encoder`, `mp4FrameRate`, `mp4BitrateKbps`, `mp4Width`, `mp4Height`, and
  `mp4Resolution`.
- Tests: `Mp4RecorderTests` covers encoder-list selection and the typed missing-codec
  error, bitrate versus CRF argument construction, and a real 960x720/30 fps recording
  (20 source frames -> 10 captured). `AppSettingsStoreTests` covers the recording
  round-trip, invalid-value fallbacks, bitrate/frame-rate clamping, and size/rate
  resolution. `CliRecordingTests` rejects invalid bitrate, MP4 frame rate, codec,
  resolution, and GIF rate values. Full suite **3,184/3,184**, build 0 warnings/0
  errors, `dotnet format --verify-no-changes` clean.
- Windows x64 evidence (FFmpeg 8.1.1, libx264): a 120-frame Road Rash (USA) run with
  `--record-codec libx264 --record-bitrate 4000 --record-resolution 720p
  --record-mp4-fps 30` produced a 2.00 s H.264/AAC MP4 at 960x720, 30 fps, 60 captured
  frames; JSON reported `mp4Encoder: libx264`, `mp4FrameRate: 30`,
  `mp4BitrateKbps: 4000`, `mp4Width: 960`, `mp4Height: 720`, `mp4Resolution: Hd720`.
  A 60-frame run at 480p/30 fps printed `mp4 settings: libx264, quality preset, 640x480,
  30 fps` and captured 30 frames. `--record-codec videotoolbox` on this build failed
  before the run with the typed missing-encoder message. A 60-frame GIF run with
  `--record-gif-fps 20` produced 20 frames and reported `gifFrameRate: 20`.
- Limits: the desktop recording menu and Settings dialog were validated by build,
  localization, and smoke coverage; the codec-selection and bitrate argument paths are
  covered by unit tests but only libx264 was exercised on this host. A listed hardware
  encoder can still fail at runtime on a bad driver.

### 1.1dm Hardware inspector (2026-12-13, UX-67)

- `HardwareInspectorTests.Capture_ReadsTheLiveMachineState` sets R0/R1, PC, CPSR, CLIO
  lines/timer delay, MADAM modulo registers, and the DSP semaphore, then checks every
  captured value against the live machine.
- `Capture_IsDeterministicAtTheSameFrame` proves repeated captures serialize identically;
  `Json_RoundTripsWithoutLosingValues` checks camel-case JSON, FIQ mode, register values,
  and the DSP semaphore after reopening.
- `Text_FormatsEverySection` checks ARM60/CLIO/MADAM/SPORT/DSP/CD-ROM/Memory headings and
  the address-map row. `DiagnosticsBundleTests` verifies `hardware.json` is included in
  the bundle and manifest, with paths scrubbed.
- `CliProcessTests.Run_HardwareDump_WritesTheInspectorSnapshot` runs `--frames 0
  --hardware-dump` and checks all seven JSON sections.

### 1.1do ARM60 GDB stub (2026-12-17, UX-68)

- `ArmGdbStubTests` (8 tests) covers escaped packet encoding/checksums, `qSupported` and
  `target.xml` feature reads, big-endian register (`g`/`p`/`P`) and memory (`m`/`M`)
  round-trips, execution breakpoints, single-step and continue on both interpreter- and
  JIT-configured machines (legacy `c`/`s` and `vCont` paths), Ctrl-C interruption with
  `S02`, detach, and `CoreRunner` breakpoint/stop unblocking. The tests use a synthetic
  homebrew ROM loaded through the normal BIOS path.
- `AppSettingsStoreTests.GdbStubSettings_RoundtripAndInvalidPortFallsBackToDefault`
  round-trips `GdbStubEnabled`/`GdbStubPort` and normalizes an out-of-range port back to
  `1234`.
- Real-client acceptance (2026-12-17): under WSL2 Ubuntu 22.04 with GNU
  `gdb-multiarch` 12.1, attached to Jingles Defense homebrew (`jdef.iso`, 59,506,688
  bytes, disc hash `9ebf124fb4c17ee161e43b33d9d96c79`, `panafz1.bin` MD5
  `fa6dd45914493386c96ad75e93c7ff21`) via
  `FiveDo.Cli run ... --allow-unsigned-discs --audio null --frames 300 --realtime --gdb 1234`.
  Verified `set architecture arm` / `set endian big` / `target remote`, initial
  `pc=0x03000000 cpsr=0x13`, `info registers`, `x/6i`/`x/8bx`, register and memory writes
  (`0x12345678` in `r0`, `0xdeadbeef` at `0x2000`), `stepi` `0x03000000->0x03000004`,
  breakpoint at `0x03000008` stopped by `continue`, second `stepi` to `0x0300000c`, and
  `detach` followed by a completed 300-frame run (final PC `0x0000072C`, frame hash
  `0xACE174D4`, exit 0). Details are in [GdbStub.md](GdbStub.md).

### 1.1dn Per-device controller mapping (2026-12-15, UX-71)

- `GamepadDeviceProfileTests` (9) covers normalization of device profiles, deep clone and
  JSON roundtrip, legacy profiles without `DeviceProfiles`, two devices with different
  mappings in the same session, hot-plug order changes preserving stable device
  assignments, global fallback, `null` inheritance versus empty overrides, same-player OR
  merging, and the `GamepadDeviceMappingWizard` edge-capture/skip/unknown-control logic.
- `GamepadDeviceIdentityTests` (5) covers XInput slot IDs, DirectInput instance GUIDs and
  product names, evdev bus/vendor/product/version with `uniq`/`phys`/name discriminators
  and NUL-terminated ioctl strings, and IOKit vendor/product/location plus optional
  serial identity.
- `GamepadDeviceRoutingTests` (2) drives `PlatformGamepadBackend` with a mutable raw
  source: two gamepads map to different players and bindings in one session, unplugging
  and replugging/reordering them keeps each on its assigned player, and `UpdateProfile`
  applies a per-game device override on the next poll.
- `AppSettingsStoreTests.DeviceProfiles_RoundtripInPerGameInputProfilesAndMigrateSchema15`
  roundtrips schema 16 per-game input profiles with device profiles and loads a schema-15
  file with an empty `DeviceProfiles` map and preserved player bindings.
- Desktop wiring: the Input Bindings Gamepad tab builds the Device selector, Assigned
  player, **Detect and map...** wizard prompt, Skip, cancel, and Remove profile controls;
  existing keyboard/gamepad bindings and per-game/named profiles remain intact.
- Limits: backend routing is covered with synthetic raw-source devices and the existing
  native identity helpers; no physical two-controller hardware run was recorded on this
  host. XInput uses slot numbers as IDs because the API exposes no hardware serial.

### 1.1dp Four-player netplay/spectator and encrypted transport (2026-12-17, UX-66/UX-69)

- `NetplayMultiplayerTests` covers a four-player scripted session with per-player input
  delays, a three-player plus read-only spectator session, three PBUS controller slots,
  option bounds, and host-state re-sync/resume for three players plus a spectator; all
  peers complete with identical deterministic frame hashes.
- `NetplaySecurityTests` covers HTTPS default refusal and explicit LAN opt-in, WSS
  signaling URI policy, control-channel encryption-policy/PSK refusal, ciphertext
  round-trip/tamper/replay/plaintext-downgrade rejection, wrong-key refusal, context
  secret isolation, and an encrypted direct-UDP two-player session with matching hashes.
- `LobbyCodecTests`/`LobbyNetplaySessionTests` cover signed 56-byte v2 datagrams, replay
  tag verification, relay-data wrapping, challenge/HMAC proof and paired preamble
  encoding, v2 slot constants, room-secret/slot parsing, spectator slots, and plain-HTTP
  refusal. GameLobby `GameLobby.Tests` (29 tests) covers v2 room validation, four-player
  and spectator credentials/secrets, challenge/replay refusal, signed host-star
  rendezvous, and wrapped relay forwarding.
- Local acceptance (2026-12-17) against a local GameLobby v2 server with
  `J:\Panasonic 3DO\Wolfenstein 3D (1994)(Interplay)(US)[!].chd` and
  `bios/panafz1.bin`: four players plus one spectator (`--players 4 --spectators 1`)
  completed a 90-frame direct session with hash `0x110E7DC5` / audio `0x62608645` and a
  120-frame forced-relay session with hash `0x76175DC5` / audio `0xBC2453C5`; all five
  peers matched, the spectator sent no input, and both paths were encrypted/authenticated.
- Limits: the desktop dialog remains the two-player default path; three/four-player and
  spectator selection is exposed through the CLI and protocol core. Pointer/peripheral
  state is not transmitted online, and save-state/reconnect limits are documented in
  [Lobby.md](Lobby.md) §7.

### 1.1dq GPU zero-copy hardware-encoder recording (2026-12-17, VID-23)

- `GpuMp4RecorderTests` covers adapter-vendor selection and mismatch refusal for
  NVENC/QSV/AMF, `VideoRecordingSettings` backend validation, the direct
  `Direct3D11GpuMp4Encoder` video-only MP4 path from GPU textures (stats and `ftyp`
  verification), the `Mp4Recorder` GPU video+audio path, and the automatic FFmpeg
  fallback for an explicit software codec with the reported reason.
  `AppSettingsStoreTests` covers the schema-18 `Mp4Backend` round-trip and invalid-value
  fallback; `CliRecordingTests` rejects an invalid `--record-backend`; existing
  `Mp4RecorderTests`/GIF tests are unchanged. Full suite **3,436/3,436**.
- Windows x64 evidence on the RTX 4070 host (FFmpeg 8.1.1, `panafz1.bin`):
  - Lemmings (USA) ISO 600 frames, `--record-backend gpu`: `mp4Backend: "Gpu"`,
    `mp4Encoder: "NVIDIA H.264 Encoder MFT (NVENC)"`, 600 frames, 320x240, 0 drops,
    max queue depth 1, submit avg 0.184 ms / max 7.56 ms, encode avg 0.018 ms / max
    0.82 ms; frame hash `0x28402075`, PC `0x00012C08`. The FFmpeg backend on the same
    disc/BIOS/frames produced identical frame hash/PC at submit avg 0.251 ms / max
    26.95 ms. Decoded MP4s compared at PSNR 62.2 dB average.
  - Lemmings 600 source frames with `--record-resolution 1080p --record-mp4-fps 30`:
    300 frames, 1440x1080, 30 fps, 0 drops, submit avg 0.204 ms, encode avg 0.022 ms.
  - Road Rash (USA) ISO 600 frames: GPU and FFmpeg paths both finished at frame hash
    `0x76175DC5` / PC `0x00001BD0`, 600 frames, GPU 0 drops, submit avg 0.173 ms / max
    5.99 ms, encode avg 0.019 ms / max 0.88 ms.
- Limits: the shipped GPU path is Windows Direct3D 11 offscreen + Media Foundation
  hardware H.264 (NVENC/QSV/AMF) with FFmpeg AAC mux and fallback; explicit software
  codecs and unavailable/mismatched vendors fall back to FFmpeg. OpenGL/Vulkan interop,
  Linux VAAPI, and macOS VideoToolbox zero-copy recording remain tracked follow-ups
  (`KnownIssues.md`, `ImplementationPlan.md` §5).

### 1.1dr Netplay lobby production closure (2026-12-18, NET-02)

- **Certificate renewal.** GameLobby's `packaging/windows/enable-lobby-certificate-renewal.ps1`
  registered `lobby.purelogiccode.com` in CertifyTheWeb 6.0.18 through its local
  Windows-authenticated API, requested a Let's Encrypt certificate with HTTP-01 through
  Cloudflare, automatically rebound the IIS SNI binding, and verified the certificate
  store, SAN, binding thumbprint, and local/public `/healthz`. The create, forced-renew,
  and verify-only paths passed; the live item (id `d4901f96-fd7e-4e96-8482-88047c0c4892`)
  has `IncludeInAutoRenew=true`, certificate thumbprint
  `C12B0561169D505CD0D202B30C6DDA74DB11E273`, expiry 2027-03-17, and `certify diag`
  reports all four managed sites OK.
- **Production v2 deployment.** The VPS `FiveDoLobby` IIS site was updated in place
  with `update-lobby-iis.ps1` and its emulator policy bounds raised from protocol 1 to
  2. A v2 room create/delete returned `201`/`204`, a v1 create returned
  `400 unsupported_protocol`, and public `/healthz` stayed `status: ok`.
- **Cross-NAT reconnect.** Windows x64 host <-> Azure `linuxarm-test` join, Road Rash USA
  with `panafz1.bin` (content hash `0x8B456A2A1D30E0BB`), 3,000 frames with a 12-second
  join `SIGSTOP`/`SIGCONT` pause mid-session: direct room `9NJVEE` (reconnect at state
  frame 203) and forced-relay room `K4T9L5` (reconnect at state frame 170). Both peers
  reported `ok=true`, `reconnects=1`, 3,000 frames, and frame hash `0x83C07082`; the
  per-run audio hashes matched (`0x47FB8350` direct, `0x5CF4C9D0` relay). A targeted
  router-level `iptables` UDP blackhole of the rendezvous/relay ports (room `VQVLK5`,
  reconnect at frame 189) also completed 3,000 frames with frame hash `0x83C07082`.
- **Reconnect accounting fix.** The fresh run initially failed with host 2,999 frames
  and a mismatched hash because the join accumulated pre-reconnect frames (it can run
  ahead by the input delay) and stopped at actual frame 2990 after rebasing to host
  frame 220. `NetplayCommand` now derives join progress from the rebased host state
  frame (`CompletedFramesForState`); `NetplayReconnectAccountingTests` covers fresh,
  rebased-ahead, clamped, and negative-state cases. Full suite: **3,438/3,438**
  (netplay filter **95/95**); `dotnet format --verify-no-changes` and Release solution
  build clean.
- **XGrid room contract.** `FiveDo.LobbyProbe --lobby https://lobby.purelogiccode.com
  --emulator xgrid --content probe-test --relay --pings 4 --interval 500` completed
  production room `YXH79Y`; host and join exited `0` and host summary reported
  `path=Relay`.
- **Limits.** A full UDP blackhole that also blocks DNS resolution can still fail the
  CLI reconnect with `Could not connect to the hosting peer`; the targeted lobby UDP
  blackhole above passed.

### 1.1ds TAS movie quality pass (2026-12-18, UX-50)

- `PbusPacketEditor` edits existing PBUS controller records in place. `MovieEditorTests`
  covers preserving Opera-chain format and mouse records in `SetButton`/`InsertFrame`,
  editing the second joypad after skipping every peripheral record type (mouse, lightgun,
  arcade lightgun, flightstick, Orbatak trackball/buttons), and rejecting edits to a
  non-controller slot with `NotSupportedException`.
- `MultiPlayerTimelineTests` covers timeline application preserving chain packets and
  peripheral bytes while clearing `EmulatedFrames`/evidence, and rejecting pointer tokens
  in `InputTimeline.Parse` and the constructor.
- `MovieVerifierTests.Verify_WithoutCompletionEvidenceFails` locks the typed missing
  evidence failure for branched/trimmed movies. `MovieFileTests` adds corrupt header CRC,
  corrupt state CRC, truncated file, and invalid header-length rejection cases.
- Desktop (`MainWindow`): movie recording captures detach and completion evidence in one
  paused `CoreRunner` transaction, records `EmulatedFrames`, includes `swiHle` in options,
  and cancels zero-frame recordings; playback tracks the emulated frame span instead of
  only packet count, warns on disc/BIOS/patch mismatches, and verifies recorded evidence
  on finish (or reports unverified when there is none). `MovieEditorWindow` catches
  `NotSupportedException`/argument errors in its status line and updates edited rows in
  place; `InputTimelineWindow` reports application errors similarly. Tooltips describe
  the selected player instead of player 1.
- CLI evidence: on Windows x64 with `panafz1.bin` and the Lemmings (USA) ISO, a 120-frame
  `movie record` + `movie verify` passed; `movie branch --frame 60` then `movie verify`
  exited 2 with `movie mismatch: movie has no recorded completion evidence`.
- Docs updated: [Tas.md](Tas.md), [CliReference.md](CliReference.md),
  [UserGuide.md](UserGuide.md), [KnownIssues.md](KnownIssues.md). Merged suite
  **3,453/3,453**; build, format, and mkdocs strict are clean.

### 1.1dt v1.26.0 final review regression and release evidence (2026-12-18)

- **Netplay/spectator fixes.** Added regression coverage for two-player plus read-only
  spectator over the encrypted transport, two-player spectator sessions with malformed
  spectator Input/InputRequest packets (players stay alive), three-player host-relayed
  chat without sequence collisions, `NetplayOptions.Validate` rejecting a join-address
  slot 0 for all player counts, control-codec rejection of out-of-range delays/player
  counts, LobbyNetplaySession role/slot/room validation, `EncryptedNetplayTransport`
  slot validation, and CLI `--netkey` 64-hex parsing. The Lockstep input horizon was
  widened for spectators and symmetrical large delays so bursty future input packets are
  not discarded before catch-up; the encrypted transport pending queue was raised to
  1,024 frames/peer.
- **GDB/GPU/TAS fixes.** `ArmGdbStub` rejects overflowing/oversized memory writes,
  validates all `G` registers before writing, accepts memory reads up to 0x2000 bytes,
  exposes target-halted/stopped state, and releases a halted core before host pause/invoke
  operations; `Direct3D11GpuMp4Encoder` wraps renderer initialization failures, safely
  disposes partially created ring textures, records the first worker failure, and avoids
  disposing GPU resources while a timed-out worker is still running; desktop movie
  playback captures verification at the exact recorded frame boundary on the core thread
  before pausing.
- **Final validation.** Full Debug and Release suites **3,460/3,460**; Debug/Release
  build 0 warnings/0 errors; `dotnet format --verify-no-changes`, `jb inspectcode
  --severity=WARNING` (0 results), `mkdocs build --strict`, compatibility-site data check,
  and desktop `--smoke-test` (`FRONTEND SMOKE OK 1.26.0`) pass. CI and tag release
  workflow results are recorded in [Compatibility.md](Compatibility.md) §10.34 and
  [Status.md](Status.md).

### 1.1du v1.27.0 per-game configuration and save-state evidence (2026-12-20)

- **Per-game config files and seed tracking.** Added user-editable
  `game-configs/<GAMEID>.json` loading/saving, loose `game-configs/*.json` bundle seeds,
  legacy `settings.json` migration for profiles/overrides/input/disc-patch maps,
  `seedRevision`/`seedRecommendationHash` untouched-versus-edited update handling, and
  per-game save-state/autosave directories with legacy migration. Release bundles ship
  loose seeds for AutoBahn Tokio (`7DF1AD3E`, `634269C2`), The Eye of Typhoon
  (`F172CAB6`, `52B81082`, `11E49BBD`), and the Super Street Fighter II Turbo/X family
  (`07C32F10`, `5282889F`, `CE57F905`, `DBB419FA`, `7340307E`).
- **CLI/config coverage.** Added `CliGameSettingsPathTests` covering
  `settings game path --game <id>` text and JSON output with an explicit `--path`; the
  desktop Per-Game Settings path and **Open config file** action use
  `AppSettingsStore.GetGameConfigPath`.
- **Final validation.** Full Debug and Release suites **3,528/3,528** each;
  Debug/Release build 0 warnings/0 errors; `dotnet format --verify-no-changes`, `jb
  inspectcode --severity=WARNING` (0 results with JetBrains ReSharper GlobalTools
  2026.2.6; the host's 2026.3.0.2 install aborts on Windows with the known RSRP-505834
  FileSystemWatcher disposal regression, and the earlier 2026.2.6 pass caught and fixed
  a CA2254 warning, five nullable conditional-access warnings in `GameConfigStore`, and
  an unused `SaveStateSlotManager.RootDirectory` getter), `mkdocs build --strict`,
  compatibility-site data check, and source/extracted-bundle desktop `--smoke-test`
  (`FRONTEND SMOKE OK 1.27.0`) pass. All five local RID archives (win-x64, win-arm64,
  linux-x64, linux-arm64, osx-arm64) built; each contains `PACKAGE.txt` 1.27.0,
  required docs/licenses, no stray PDB/XML files, and ten loose `game-configs/*.json`
  files whose SHA-256 hashes match the source. PE/ELF/Mach-O architectures, win-arm64
  app-local runtime DLLs, and the macOS MoltenVK/Vulkan loader were verified. The
  extracted win-x64 bundle CLI reports `5DO 1.27.0`, passes `selftest` 15/15, fresh-data
  seeding (10 files), edited-recommendation/override persistence, seed-revision updates,
  legacy `settings.json` migration, and `settings game path --json`. CI and tag release
  workflow results remain pending; the tag has not been created.

### 1.1dv Post-v1.26.0 deep review fixes (2026-12-20)

- **Config/storage hardening.** Added baseline-aware per-game config saves that preserve
  external edits, unknown fields (`notes`/`titleMatches`), and portable seed markers;
  backed up newer-schema files and left them untouched; preferred canonical filenames
  for duplicates; merged partial legacy overrides; skipped malformed configs without
  poisoning bundled recommendations; and made export/import self-contained. Added
  `EnsureGameConfigFile` for **Open config file** and synchronized legacy override
  setters with `GameOverrides`.
- **Save states, compatibility, and tests.** Normalized short/full game IDs for
  autosave and per-game save validation, preserved existing companion files during
  legacy migration, fixed Continue shelf and all-games Save Slots exact-slot loading,
  migrated legacy slots in CLI `state slots --game`, honored configured `recommended`
  sections in the Compatibility panel, and made the encrypted multi-peer netplay test
  complete handshakes deterministically. CLI `settings game` rejects unknown options and
  requires `--all` or a named flag for `clear`, normalizes `gameId` in JSON output,
  `state slots` text output includes game-scope prefixes, and Enter/Backspace aliases
  normalize in preview/conflict paths. Regression tests cover these fixes.
- **Final validation.** Full Debug and Release suites **3,551/3,551** each; Debug/Release
  build 0 warnings/0 errors; `dotnet format --verify-no-changes`, InspectCode
  (0 results), `mkdocs build --strict`, compatibility-site data check, and desktop
  smoke passed.
- **Rebuilt bundles and CI (2026-12-20).** Rebuilt all five RID archives from final
  review commit `5a8e856a` and reverified checksums (`39e34384...` win-x64, `e97864a7...`
  win-arm64, `64798039...` linux-x64, `028b79c5...` linux-arm64, `63c323c0...`
  osx-arm64), `PACKAGE.txt`, required docs/licenses, no stray PDB/XML, PE/ELF/Mach-O
  architectures, macOS MoltenVK/Vulkan loader, and all ten loose `game-configs/*.json`
  hashes. The rebuilt win-x64 bundle passed `selftest` 15/15, `FRONTEND SMOKE OK 1.27.0`,
  fresh seeding, external-edit/unknown-field preservation, seed-revision updates,
  final-binary CLI validation, and legacy migration. CI run `50596484601`, Docs
  `50596484531`, CodeQL `50596484447`, Scorecard `50596484460`, Platform runtime
  `50596484451`, Differential harness `50610528000`, and Fuzz `50606893194` passed on
  `5a8e856a`; the tag has not been created.

### 1.1dw Eye of Typhoon snow-stage right-edge crop (2026-12-20)

- **Capture evidence.** Loaded the `11E49BBD` autosave (`slot-00.tdos`, 640x480
  high-resolution presentation, frame 3210) with the bundled seed configuration and
  compared the screenshot against the raw frame. The snow-stage stale/wrapped right strip
  spans native columns 311-319 (18 pixels in 640x480 presentation); the old 4-pixel right
  crop removed only columns 316-319 and left native columns 311-315 visible. Native
  columns 0-3 and bottom rows 236-239 are the only other stale regions hidden by the
  4-pixel left/bottom crop.
- **Recommendation and migration.** Updated the `F172CAB6`, `52B81082`, and `11E49BBD`
  seeds to `seedRevision: 2` and overscan `left=4, top=0, right=9, bottom=4`, refreshed
  their seed notes, and updated the compatibility tables, FAQ, KnownIssues, and
  user/developer/configuration docs. A narrow legacy migration upgrades untouched
  unmarked pre-release seed copies whose `recommended` still equals the old `4,0,4,4`
  value while preserving unknown fields and user sections; edited unmarked files remain
  untouched.
- **Tests.** Added regression coverage for the 9-pixel right crop across all three game
  IDs, preservation of custom unmarked files, and migration of untouched unmarked seed
  copies (including preservation of an extra user field).
- **Final validation.** Full Debug and Release suites **3,553/3,553** each; Debug/Release
  build 0 warnings/0 errors; `dotnet format --verify-no-changes`, InspectCode
  (0 results), `mkdocs build --strict`, compatibility-site data check, and desktop
  smoke passed.
- **Rebuilt bundles and CI (2026-12-20).** Rebuilt all five RID archives from final fix
  commit `580541f6` and reverified checksums (`65edde15...` win-x64, `02451e59...`
  win-arm64, `ff9968d3...` linux-x64, `d6fe7175...` linux-arm64, `cd15c8ab...`
  osx-arm64), `PACKAGE.txt` 1.27.0/`580541f6`, required docs/licenses, no stray
  PDB/XML, PE/ELF/Mach-O architectures, macOS MoltenVK/Vulkan loader, and all ten loose
  `game-configs/*.json` hashes. The rebuilt win-x64 bundle passed `selftest` 15/15,
  `FRONTEND SMOKE OK 1.27.0`, fresh seeding, external-edit/unknown-field preservation,
  seed-revision updates, the Eye of Typhoon legacy unmarked seed migration to `4,0,9,4`,
  final-binary CLI validation, and legacy migration. CI run `50638490646`, Docs
  `50638490543`, CodeQL `50638490495`, Scorecard `50638490536`, and Platform runtime
  `50638490694` passed on `580541f6`; the tag has not been created.

### 1.1dx Seeded SF2 audio sync and Eye bottom crop (2026-12-20)

- **Seed defaults.** Added `audioSyncMilliseconds: 250` under `overrides` to all five
  Street Fighter II Turbo/X seeds (`07C32F10`, `5282889F`, `CE57F905`, `DBB419FA`,
  `7340307E`) with `seedRevision: 2`; positive 250 delays host audio playback by
  250 ms. Adjusted The Eye of Typhoon seeds (`F172CAB6`, `52B81082`, `11E49BBD`) bottom
  overscan to 6 with `seedRevision: 3` and refreshed their notes. The schema-valid
  seed files were verified through the CLI (`audio-sync` effective 250; Eye effective
  `4,0,9,6`).
- **One-time propagation to existing users.** `GameConfigStore.EnsureSeeded` now merges
  newly seeded override fields into existing user configs when `seedRevision` increases,
  filling only unset override slots while preserving user-set values, profiles,
  input/disc patch profiles, and unknown fields. The merge runs once per seed revision,
  so clearing an applied override later is not undone until a future revision. Unmarked
  pre-release configs whose recommendation matches a known legacy value (`4,0,4,4` or
  `4,0,9,4` for Eye) or the current seed are upgraded once and receive the seeded
  overrides; edited or custom unmarked recommendations remain untouched.
- **Tests.** Added regression coverage for fresh seed overrides, one-time merge on
  revision increase, preservation of existing user override values, unmarked matching
  config upgrade, and the Eye `4,0,9,6` recommendation. Full Debug and Release suites
  **3,557/3,557** each; Debug/Release build 0 warnings/0 errors, `dotnet format
  --verify-no-changes`, InspectCode (0 results), `mkdocs build --strict`,
  compatibility-site data check, and desktop smoke passed.
- **Rebuilt bundles and CI (2026-12-20).** Rebuilt all five RID archives from final
  seed-update commit `415990ca` and reverified checksums (`7444d410...` win-x64,
  `5809e0a1...` win-arm64, `b8cf1ecd...` linux-x64, `0482c946...` linux-arm64,
  `bc45a579...` osx-arm64), `PACKAGE.txt` 1.27.0/`415990ca`, required docs/licenses, no
  stray PDB/XML, PE/ELF/Mach-O architectures, macOS MoltenVK/Vulkan loader, and all ten
  loose `game-configs/*.json` hashes. The rebuilt win-x64 bundle passed `selftest` 15/15,
  `FRONTEND SMOKE OK 1.27.0`, fresh seeding with the SF2 250 ms audio-sync override,
  external-edit/unknown-field preservation, seed-revision updates with one-time seed
  override merge, the Eye of Typhoon legacy unmarked seed migration to `4,0,9,6`, and
  legacy migration. CI run `50647258916`, Docs `50647258907`, CodeQL `50647258901`,
  Scorecard `50647258900`, and Platform runtime `50647258860` passed on `415990ca`; the
  tag has not been created.

### 1.1dy Coverless library list view (2026-12-20)

- **Feature.** Added `LibraryViewMode` (`Grid`, `List`, `CoverlessList`, schema 19) and a
  third coverless text-only `ListBox` (`CoverlessListLibraryList`) that shares selection
  synchronization, double-click/Enter boot, favorites, infinite scroll, filters, and
  sorting with the grid and thumbnail list while omitting the cover frame and `Cover`
  binding. **View > Coverless List Mode** and the toolbar **No Covers** button persist
  the choice; the thumbnail list and grid remain unchanged. Legacy
  `LibraryGridView` settings migrate (`false` -> `List`), explicit `LibraryViewMode`
  values win over the legacy key, and invalid enum values normalize to `Grid`. Added the
  new view, popup, button, and tooltip strings to all nine locale catalogs.
- **Tests.** `AppSettingsStoreTests` covers `LibraryViewMode` round-trips for all three
  modes, legacy boolean migration, explicit-value precedence, and invalid-value
  normalization; `LibraryViewModesTests` verifies all three list selectors/event handlers
  and asserts the coverless template has no `Image`, `coverFrame`, or `Cover` binding
  while the thumbnail list keeps its `Cover` binding. Full Debug and Release suites
  **3,560/3,560** each; Debug/Release build 0 warnings/0 errors, `dotnet format
  --verify-no-changes`, InspectCode (0 results), `mkdocs build --strict`,
  compatibility-site data check, and desktop smoke passed; source-tree smoke also passed
  with persisted `LibraryViewMode=CoverlessList`.
- **Rebuilt bundles and CI (2026-12-20).** Rebuilt all five RID archives from
  `bf78635b` and verified checksums (`7414488b...` win-x64, `a7372fa4...` win-arm64,
  `5f460ad7...` linux-x64, `a6c50d6f...` linux-arm64, `f5745dd2...` osx-arm64),
  `PACKAGE.txt` 1.27.0/`bf78635b`, required docs/licenses, no stray PDB/XML,
  PE/ELF/Mach-O architectures, win-arm64 app-local runtime DLLs, macOS
  MoltenVK/Vulkan loader, and all ten loose `game-configs/*.json` hashes. The extracted
  win-x64 bundle passed `selftest` 15/15, `FRONTEND SMOKE OK 1.27.0`, seeding, CLI, and
  legacy migration checks. CI run `50657689333`, Docs `50657689175`, CodeQL
  `50657689172`, Scorecard `50657689121`, and Platform runtime `50657689161` passed on
  `bf78635b`; the tag has not been created.

### 1.1dz Architecture hardening and final review (2026-12-20)

- **Architecture.** Extracted CLI command classes from `Program.cs`, split `MainWindow`
  into domain partials, and added `AudioOutputController`, `ViewerSnapshotBroker`,
  `DisplayRefreshController`, `LibraryController`, `SaveStateController`,
  `GameSessionController`, `CaptureController`, `OverlayController`, and
  `InputController` with headless tests; injected `IAppLogger` across host/frontend/
  storage/audio/achievements/renderers with lazy process-logger resolution and Fatal
  severity.
- **Review fixes.** Presentation high-resolution/geometry refresh after state loads,
  machine retuning on disc reopen/swap, per-game override precedence over stored
  profiles, true-2x reconciliation, settings persistence partial saves/secret ordering/
  pruning, profile import validation, exported config normalization, legacy seed/override
  precedence, cleared-override persistence, newer-schema preservation, autosave game-ID
  validation, normalized game IDs, local-cover cache invalidation, per-game settings
  rollback, legacy BIOS preservation, GPU/MP4/RetroAchievements/CLI logger wiring, capture
  await-state validation, and library paging reentrancy guards; covered by
  `ReviewRegressionTests`, `LoggingRegressionTests`, and updated host/frontend suites.
- **Gate.** Full Debug and Release suites **3,755/3,755** each; Debug/Release build
  0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode 2026.3.2
  (0 results), `mkdocs build --strict`, compatibility-site data check, and desktop
  smoke (`FRONTEND SMOKE OK 1.27.0`) passed. Tagged `v1.27.0`; CI and the native release
  workflow run from the tagged commit.

### 1.1ea Three-step Escape and crash-report fixes (2026-12-22)

- **Three-step Escape.** `EscapeQuitPolicy` now returns an `EscapeAction` for a three-step
  sequence: the first Escape exits fullscreen when active and pauses the game; the second
  stops the emulation session and opens the library; the third closes 5DO. The sequence
  survives the Escape-driven stop (`StopEmulationAsync(preserveEscapeSequence: true)`) and
  is disarmed by resuming, a non-Escape stop, opening the quick menu, or losing focus.
  Escape in the library without the sequence remains inert. README, UserGuide,
  Configuration, and DeveloperGuide updated; `EscapeQuitPolicyTests` covers the full
  sequence, disarm, already-paused, library-without-sequence, and stop-in-progress cases.
- **Crash report #71232.** `SaveStateToCurrentSlot` (F5 while the core thread is stopping)
  now catches `InvalidOperationException` from `CoreRunner.Invoke`; the save-slots dialog
  and IPC save/load paths handle the same stopping-core condition.
- **Crash report #71195.** Netplay disc identity and content hashing now run through
  `NetplayDiscIdentity.TryCompute`, catching CHD/sector read failures and showing a
  Netplay error dialog instead of letting an `IOException` escape the join handler;
  `NetplayDiscIdentityTests` covers readable and failing discs.
- **Crash report #71231.** The OpenAL fill-thread shutdown timeout remains a defensive
  local warning, already routed through `WithoutBugReport()` since v1.26.0 so it no longer
  files a crash report; the shutdown guard is unchanged.
- **Gate.** Full Debug and Release suites **3,792/3,792** each; Debug/Release build
  0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode 0 results,
  `mkdocs build --strict`, and compatibility-site data check passed.

### 1.1eb Windows ReShade overlay mouse input on the DXGI flip-model path (2026-12-22, issue #34)

- **Fix.** The Windows OpenGL presenter's WGL drawable used by a local `opengl32.dll`
  proxy is now a visible child of the Avalonia top-level window, positioned at the
  game-surface bounds immediately behind the DXGI flip-model present window instead of a
  separate `-32000,-32000` popup. ReShade 6.9.0 routes input by locating its render HWND
  with `EnumChildWindows` from the top-level message target and converting cursor
  coordinates with `ScreenToClient(renderHwnd)` (source verified against ReShade
  `source/windows/user32_input.cpp`), so the hidden popup received no mouse messages and
  produced out-of-range coordinates. `UpdateOffscreenBounds` moves/shows/hides the child
  with the present window and places it behind it with `SetWindowPos`; the custom window
  procedure now calls `DefWindowProcW` so Unicode caption queries return the full title.
- **Validation.** `--gl-probe` with ReShade 6.9.0 extracted from `ReShade_Setup_6.9.0.exe`
  as local `opengl32.dll` reports `ok=true` on `DXGI flip-model + WGL swap hook`; window
  enumeration confirms both `FiveDoOpenGlVideoSurface` children (`5DO OpenGL video` and
  `5DO OpenGL drawable`) are visible direct children of the Avalonia top-level with
  identical 320x180 client bounds, with the WGL drawable immediately behind the present
  child. Full Debug and Release suites **3,792/3,792** each; Debug/Release build
  0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode 0 results,
  `mkdocs build --strict`, compatibility-site data check, and desktop smoke
  (`FRONTEND SMOKE OK 1.28.2`) passed.

### 1.1ec Crash-report fixes #71391 and #71386 and dependency refresh (2026-12-27)

- **Review of post-1.28.2 commits.** `be2b12e3` increased the secure-token child-process
  completion window to 10 seconds and reduced the drain fixture to 1,000 lines per stream
  without changing the concurrent stdout/stderr draining contract. `77f7d55b` recorded
  the v1.28.2 release verification and updated AUR/Linux distribution checksums. The
  crash-fix commit `bebb6c97` was also reviewed: `TryJoinWorker` initially returned
  `true` when passed the current thread, which would have released native DirectInput
  state while that worker was still running; it now returns `false` for the current
  thread and the regression suite covers that case.
- **Crash report #71391.** `DirectInputGamepadSource` stores `_enumerationThread` only
  after `Thread.Start()` succeeds and resets `_enumerationRunning` on any start failure
  (rethrowing `OutOfMemoryException`). `TryJoinWorker` treats an unstarted thread as
  stopped instead of calling `Thread.Join` and throwing `ThreadStateException`, and keeps
  native DirectInput state alive when the worker is the current thread.
  `DirectInputGamepadSourceTests` covers null, current-thread, unstarted, and started
  workers.
- **Crash report #71386.** `RunCommand.DetachTraceObservers` clears CLIO trace/read/timer
  writers, CD trace/register writers, CEL trace, KPRINT, the RAM write observer, and FIQ
  trace event handlers before any trace stream is disposed on both success and failure
  paths. `HardwareInspectorSnapshot.Capture` can then read CLIO registers via
  `Clio.Peek` without writing to a closed `StreamWriter`; the
  `Run_HardwareDumpWithTraceWriters_WritesBothOutputs` CLI test covers all trace writers
  combined with `--hardware-dump`.
- **Dependencies and version.** `Directory.Build.props` and `FiveDoVersion` move to
  1.28.3; CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and Roslynator.Analyzers 5.1.1
  are recorded with refreshed RID-agnostic lock files. `dotnet restore 5DO.sln
  --locked-mode` passes.
- **Gate.** Full Debug and Release suites **3,797/3,797** each; Debug/Release build
  0 warnings/0 errors, `dotnet format --verify-no-changes`, InspectCode (0 results),
  `mkdocs build --strict`, compatibility-site data check, and desktop smoke
  (`FRONTEND SMOKE OK 1.28.3`) passed. CI [`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491),
  Docs [`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489),
  CodeQL [`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361),
  Scorecard [`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358),
  and Platform runtime [`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377)
  passed on `d6c6a616`; release workflow
  [`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428) published
  19 assets (17/17 `SHA256SUMS.txt` and 8/8 `SHA256SUMS-linux.txt` verified; win-x64
  bundle `5DO 1.28.3`, `selftest` `ok=true`, `FRONTEND SMOKE OK 1.28.3`, 0 PDB/XML).
