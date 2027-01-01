# Diagnostics

This document is the workflow guide for diagnosing emulation, renderer, audio, and
state problems. It complements the option reference in [`CliReference.md`](CliReference.md)
and the symptom checklist in [`Troubleshooting.md`](Troubleshooting.md).

---

## 1. Choose the right tool

| Question | Tool |
|---|---|
| Is this host set up correctly at all? | `5do-cli doctor [--json]`, then the support bundle |
| Did the machine boot and what state is it in? | `run --json`, `--progress`, `--frame-out` |
| What is the CPU doing? | `trace`, `--stop-pc`, `--stop-invalid`, instruction ring, or interactive `--gdb <port>` / **Settings > Automation** with `gdb-multiarch` |
| What is the guest printing? | `--kprint`, `--kprint-pc`, `trace --stop-kprint` |
| What is the CD doing? | `--cd-trace`, `--progress`, `run --json` `cdStatus`/`cdPoll` |
| What are CLIO timers/FIQ/DMA doing? | `--clio-trace`, `--fiq-trace` |
| What is the CEL engine drawing? | `--cel-trace`, `--capture-dir`, `--frame-out` |
| What input is the guest seeing? | `--pbus-trace`, `--input-script` |
| Where did a RAM value change? | `--watch-lowmem` |
| What is in RAM/DSP memory? | `--dump-ram`, `--dump-dsp`, `disasm` |
| Is the audio queue clean? | `FIVEDO_AUDIO_TAP`, `audio analyze`, OpenAL counters |
| Is the GPU presenter correct/fast? | `--gl-probe`, `--gl-probe-capture`, parity |
| Is the CPU frame budget healthy? | `benchmarks/FiveDo.Benchmarks --gate` |
| Is the save state consistent? | `state inspect`, `run --state-in`, roundtrip hashes |
| What did the app log? | in-app **Logs** / **Log Viewer** or the rolling file |

---

## 2. Logs

Both hosts configure Serilog through `FiveDo.Diagnostics.Logging.LoggingSetup`:

- Levels: Serilog `Verbose`, `Debug`, `Information`, `Warning`, `Error`, `Fatal`.
- Categories: `Cpu`, `Memory`, `Madam`, `Clio`, `Dsp`, `Sport`, `Video`, `Xbus`,
  `Cdrom`, `Storage`, `Audio`, `Input`, `Machine`, `Host`, `State`, `Diagnostics`,
  `All`. The category is attached as the `Category` property.
- Sinks: rolling file, stderr console (desktop), in-memory viewer, and the
  bug-report API for `Warning` and above.

Log files are written to `%LOCALAPPDATA%\5DO\logs\5do-YYYYMMDD.log` on Windows,
`~/Library/Logs/5DO/` on macOS, and `$XDG_STATE_HOME/5DO/logs` (or
`~/.local/state/5DO/logs`) on Linux. Seven daily files are retained.

The desktop shell feeds **Logs** and the separate **Log Viewer** from the same
Serilog pipeline (capacity 4000) with level/category/search/auto-refresh and clear
controls. The log records BIOS/disc loads, renderer initialization/fallback,
save/load, screenshots, input changes, and emulation faults. The CLI keeps its
stdout/stderr contract (JSON and concise errors) and writes diagnostics to the file
and bug-report sinks.

Warning-or-higher events are submitted asynchronously to the bug-report API with
the required environment, error, and exception blocks. Every report carries exactly
these fields:

```text
=== Environment Details ===
Date
Application Name
Application Version
OS Version
Architecture
Bitness
Windows, Linux or MacOsX Version
Processor Count
Base Directory
Temp Path

=== Error Details ===
Error message

=== Exception Details ===
Type
Message
Source
StackTrace
```

`BugReportFormatter` folds the blocks into the service's `message`, `environment`,
and `stackTrace` fields; `BugReportContractTests` locks the field names and block
headings. Expected command-line usage errors (bad arguments, missing paths, malformed
input scripts, and out-of-range offsets) are logged with `WithoutBugReport` so they do
not create bug reports.
Submissions are deduplicated for five minutes and capped at ten per minute. Set `FIVEDO_BUG_REPORTS=0` to
disable submission, `FIVEDO_LOG_DIR` to redirect log files, or
`FIVEDO_BUGREPORT_API_KEY` to override the API key. CI and test runs disable
submission automatically.

To capture a desktop log for a bug report, reproduce the issue, open **Log Viewer**,
or attach the rolling log file. For CLI issues, redirect both streams:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --json *> artifacts/run.log
```

---

## 3. `run --json` as a first check

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --json > artifacts/run.json
```

Look at:

- `frames`, `pc`, `cyclesPerFrame`: did it execute the expected amount?
- `sourceWidth`/`sourceHeight`, `vdlModulo`: is the video mode plausible?
- `frameHash`: is the frame non-zero and stable across runs?
- `samples`, `dspRunning`, `dspPc`, `dspSema`, `dspSeed`: is the DSP alive?
- `cdStatus`, `cdPoll`: is the guest stuck polling the CD?
- `warnings`: state-load BIOS/version warnings.
- `audio*`: capture/queue health.
- `autopilot*`: only when `--autopilot road`.

A static READ_ID-only wait historically showed `cdStatus=0xE1`, `cdPoll=0x0C`. The CD
media-access pulse sets poll bit `0x40` after two READ_ID polls at least 50 frames
apart, which advances the post-race/post-load transitions.

For a live view, use `--progress N`:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 100000 --progress 1000
```

The stderr line includes frame, PC, DSP PC/running/semaphore, audio sample count, and
autopilot fields when active.

---

## 4. CPU tracing

`trace` runs a warm-up then records an instruction ring:

```powershell
dotnet run --project src/FiveDo.Cli -- trace game.chd --bios panafz1.bin `
  --frames 12000 --trace-frames 2 --ring 4096 `
  --out artifacts/trace.txt
```

Stop conditions:

| Option | Stops when |
|---|---|
| `--stop-pc 0xADDR` | The PC equals the address (before executing it). |
| `--stop-kprint text` | The rolling KPRINT line ends with the text. |
| `--stop-cd 0xCMD` | The CD executes the command byte. |
| `--stop-invalid` | PC >= `0x04000000`. |
| `--count N` | N instructions have been observed. |

The output starts with a stop comment (if stopped), a register/CPSR line, a DSP line,
a 16-word stack line, then the ring:

```text
# stopped at 0x0012B3C8 after 4096 instructions
# pc=0012B3C8 cpsr=60000010 r0=... r1=... ... sp=... lr=...
# dsp running=True pc=0000 sema=0000/0000 prld=... audcnt=... seed=...
# stack: 00000000 ...
0012B3B0 e6000010 00000000 mov r0, r0
```

Use `--dump-ram` with the same stop to disassemble around the PC:

```powershell
dotnet run --project src/FiveDo.Cli -- disasm artifacts/ram.bin `
  --offset 0x12380 --count 64 --base 0x12380
```

Note: `--dump-ram-offset`, `--stop-pc`, `--stop-cd`, and `--base` are parsed as
hexadecimal even without `0x`.

For interactive inspection use `run --gdb 1234` (or **Settings > Automation > Enable local
GDB stub**) and attach `gdb-multiarch` with `set architecture arm`, `set endian big`, and
`target remote 127.0.0.1:1234`. The stub supports registers (`r0`-`r15`, `cpsr`),
CPU-visible memory, execution breakpoints, single-step, continue, and Ctrl-C interrupt.
It binds only to loopback and disables the JIT path while active so breakpoints stop
consistently. See [ARM60 GDB stub](GdbStub.md).

---

## 5. KPRINT (guest debug output)

The 3DO Portfolio kernel prints debug text through the MADAM KPRINT register.

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --kprint artifacts/kprint.txt --kprint-pc artifacts/kprint-pc.txt
```

- `--kprint` writes decoded characters; CR/LF become newlines; control characters
  below space are skipped.
- `--kprint-pc` writes one line per KPRINT value:
  `<pc> <byte> lr=<lr> sp=<sp> <8 stack words>`.

To stop at a message:

```powershell
dotnet run --project src/FiveDo.Cli -- trace game.chd --bios panafz1.bin `
  --frames 1000 --trace-frames 2 --stop-kprint "SAudioErr" `
  --out artifacts/trace.txt
```

`--stop-kprint` resets its rolling text at CR/LF and matches a suffix, so it works for
line-oriented kernel output.

---

## 6. CD-ROM tracing

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 100000 --cd-trace artifacts/cd.txt --progress 1000
```

`--cd-trace` writes:

```text
cd f=<frame> pc=<pc> cmd <7 hex bytes>
cd read sector <lba>
```

`--cd-commands <path>` writes one line per issued command:
`<opcode> <cycle> <pc> <retired-instructions>`. The PC and instruction count are
sampled at the same command boundary as the cycle stamp, so a cycle delta can be
split into extra guest work versus extra idle time. The differential harness reads
this file and the reference core's matching debug exports.

`--cd-register-trace <path>` writes one line per CD register access:
`cdreg f=<frame> cycle=<cycle> pc=<pc> <op> <value>`. `op` is `cmdw` (command
byte), `pollw`/`pollr` (poll register write/read), `statusr` (status FIFO read),
`dataw` (data FIFO write), or `datr_empty` (a data read that found no queued
byte). A large guest wait with no `cdreg` lines proves the guest is not polling
the drive; a wait full of `pollr`/`statusr`/`datr_empty` lines points at CD
readiness instead.

Use `--stop-cd 0x83` to stop on READ_ID, or `--stop-cd 0x10` for READ_DATA. Combine
with `run --json` `cdStatus`/`cdPoll` and `--progress` to see whether the guest is
polling a static state. With `--cd-timing opera`, `cd read sector <lba>` appears when
the scheduled sector deadline expires rather than at command time, so the gap between
the command and the read line is the modeled 2x drive time.

## 5.0 State diff

```powershell
dotnet run --project src/FiveDo.Cli -- state diff a.tdos b.tdos --json
```

`state diff` decompresses both states and reports each section's presence, version,
uncompressed length, FNV-1a hash, first differing byte, and differing-byte count. It
does not load either state into a machine, so it is safe for divergence triage and for
states written with option combinations this build cannot boot.

## 5.1 Support bundle

**Help > Save Diagnostics Bundle...** writes a privacy-scrubbed zip for bug reports. The
zip contains `manifest.json`, `environment.txt`, sanitized `settings.json`, the most
recent log files, and, when a game is running, `state.bin`, `frame.png`, and
`hardware.json`. The hardware file is the read-only ARM60/CLIO/MADAM/SPORT/DSP/CD/memory
snapshot from the live hardware inspector. When a 3DO M2 session is running instead, the
archive contains `m2-state.bin` (the `5DOM2ST` state container), `m2.json` (the
`M2Diagnostics` board/media/storage/input report), and `frame.png` from the M2 presenter.
The CLI produces the same archive:

```powershell
dotnet run --project src/FiveDo.Cli -- diagnostics bundle --out artifacts/support.zip
dotnet run --project src/FiveDo.Cli -- diagnostics bundle --state save.state --frame shot.png --hardware hardware.json --movie input.replay
dotnet run --project src/FiveDo.Cli -- m2 diagnostics polystar.zip --out artifacts/m2.json
dotnet run --project src/FiveDo.Cli -- diagnostics bundle --out artifacts/m2-support.zip --m2-report artifacts/m2.json --m2-state artifacts/autosave.m2state
```

Paths for the home folder, executable directory, and temp directory are replaced with
`<home>`, `<app>`, and `<temp>`, and the account name becomes `<user>`. Settings keys
that contain user paths (`DiscPath`, `RecentDiscs`, `BiosFolder`, and similar) are
removed. The manifest records the scrub count and included evidence.

`--cd-transcript <path>` writes the richer command/status record used for parity work:

```text
f=15 cmd=83 00 00 00 00 00 00 status=8300100001000000000000e1 poll=1f drive=e1
f=15 cmd=10 00 02 00 00 00 01 status=10e1 poll=3f drive=e1
```

Each line contains the frame, all seven command bytes, the status response, poll, and
drive status after the command handler. `Battle Chess (Europe)` produces 393 entries
over its first 300 frames. Unsupported/unknown commands return an illegal-request
status (`0x17` in the READ ERROR payload), and the guest RESET command restores the
default 2048-byte transfer.

`disc tracks game.chd` lists the CHD track table; `info game.chd` shows the volume
header and game ID. `disc dump` writes raw 2048-byte sectors for manual inspection.

## 5.2 Host check (`doctor`)

`doctor` answers "is this machine set up correctly" before anything is emulated. It is
read-only apart from a write probe in the data folder, and it never opens a window or
contacts the network, so it is safe over SSH and in issue reports.

```powershell
dotnet run --project src/FiveDo.Cli -- doctor
dotnet run --project src/FiveDo.Cli -- doctor --json
dotnet run --project src/FiveDo.Cli -- doctor --strict   # exit 1 on a warning
```

| Check | What it reports |
|---|---|
| Data folder | Resolved XDG/AppData path, write access, and `FIVEDO_DATA_DIR`/`FIVEDO_PROFILE`/portable overrides |
| Display session | `XDG_SESSION_TYPE`, `DISPLAY`, `WAYLAND_DISPLAY`; warns on headless and Wayland-only sessions |
| Disk space | Free space on the data volume (warns below 2 GB) |
| OpenGL / Vulkan / OpenAL | Whether each native library loads through the platform loader |
| Input devices | Linux `/dev/input/event*` count and readability, with the `usermod -aG input` hint, and `/dev/uinput` |
| Optical drive | Linux `/dev/sr*` devices |
| Settings | Whether the settings file is readable |
| BIOS | The best image found by `bios discover`, or the searched folders when none exist |

Paste the text output (or the JSON) into a bug report. `doctor --strict` is suitable for
CI and packaging smoke tests: it returns 1 when any check is a warning or failure.

---

## 7. CLIO, FIQ, and DMA tracing

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --clio-trace artifacts/clio.txt --fiq-trace artifacts/fiq.txt
```

`--clio-trace` records selected register writes and DMA activity:

```text
clio f=<frame> cyc=<cycles> write <addr:x3>=<value:x8> delay=<n>
clio dma f=<frame> select=<device> target=<addr> len=<n> first=<4 bytes>
clio dma-blocked f=<frame> select=<device> dipir=1
clio dma-done f=<frame> select=<device> target=<end addr> fiq=29
```

The trace covers timer/FIQ registers (`0x40`-`0x6C`, `0x200`-`0x20C`, `0x220`), the
timer block (`0x100`-`0x17C`), XBUS select/poll/command/data (`0x500`-`0x600`), and
`0x304`. `--clio-read-trace` records the polled side of a wait loop:

```text
clio-read f=<frame> cyc=<cycles> pc=<pc> addr=<addr:x3> value=<value:x8>
```

It covers timer counters, `0x120`, VCNT (`0x34`), and the FIQ active/enable registers.
`--fiq-trace` records both sides of the interrupt path with an ARM-cycle timestamp:

```text
f=<frame> cycle=<cycles> kind=request pc=<pc> reason1=<hex> reason2=<hex>
f=<frame> cycle=<cycles> kind=entry pc=<lr_fiq> reason1=<hex> reason2=<hex> latency=<cycles> matched=<0|1>
```

A request is reported when CLIO's active and enable masks first intersect; repeated
level-triggered raises while the level stays pending are coalesced. An entry with
`matched=0` is a level-triggered re-entry or a test-hook entry with no tracked request.
FIQ entry charges no extra cycles, matching FreeDO and Opera, so `latency` is measured
from the request to the end of the instruction that observes it. FIQ reason bit 0 is V0,
bit 1 is V1, and other bits come from CLIO/DSP/CD sources. `run --json` reports the same
counters in its `fiq` object and DSP per-tick instruction statistics in `dspStats`.
Use these when the guest hangs waiting for an interrupt or a DMA completion.

---

## 8. CEL tracing and frame capture

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --cel-trace artifacts/cel.txt `
  --capture-dir artifacts/frames --capture-every 300
```

`--cel-trace` writes one line per CEL command with CCB/next pointers, flags, PRE0/PRE1,
data address, bpp, size, positions, deltas, clip window, source/destination, plus
progress/arbitrary/`ccbdata`/`done` lines. With `--cel-timing opera`, each list also
writes a `cel-list` line with the list entry, pixel, texel, and busy-cycle totals. It is
verbose; use a short frame range or a specific state.

`--capture-dir` + `--capture-every N` writes `f%06d.png` at frame multiples. Captures
use the CPU `FrameAssembler`, so they are the oracle image, not the selected GPU filter.
`--frame-out` writes the final frame (`.png` or `.bmp`).

Typical checks:

- Does the CEL have a plausible `size`, `bpp`, and `data` address?
- Are the CLUT/background/out-control values sane?
- Does the captured frame match the reference at the same frame?
- Is the CEL repeating forever (`progress` with no `done`)?

---

## 9. RAM watchpoints and dumps

### Watchpoint

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 5000 --watch-lowmem artifacts/watch.txt `
  --watch-start 0x0 --watch-end 0x200 --watch-from-frame 1000
```

The line format is:

```text
f=<frame> pc=<pc> addr=<addr> value=<value> size=<bytes>
r0=... r1=... r2=... r3=... sp=... lr=...
stack=<6 words>caller=<managed caller>
```

`--watch-start`/`--watch-end` are hexadecimal even without `0x`. The observer sees CPU
and DMA writes. It is a developer diagnostic; leaving it enabled slows emulation.

### RAM dump

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --dump-ram artifacts/ram.bin `
  --dump-ram-offset 0x0 --dump-ram-length 0x300000
```

`--dump-ram-offset` is hexadecimal even without `0x`; `--dump-ram-length` accepts
decimal or `0x`. The dump is raw CPU-visible RAM bytes.

### DSP dump

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --dump-dsp artifacts/dsp
```

Writes:

- `dsp.imem.bin`: 1024 instruction words, little-endian 16-bit.
- `dsp.dmem.bin`: 2048 data words, little-endian 16-bit.

Use with the DSP trace or a disassembler.

---

## 10. Input scripts and PBUS tracing

Input scripts are frame-stamped button states:

```text
# frame  buttons
0        None
120      A
180      A,Down
240      None
```

Button names are `A`, `B`, `C`, `P`, `X`, `L`, `R`, and the D-pad directions.
`Start`, `Play`, and `Pause` are accepted aliases for `P`, and `Stop` for `X`.

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 3000 --input-script docs/scripts/lem-fun4-dpad.txt
```

With a state load, use `--script-base state` to shift a script written from frame 0:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --state-in artifacts/passcode.state --frames 1200 `
  --input-script docs/scripts/lem-fun4-dpad.txt --script-base state
```

`--pbus-trace` records the 20-byte PBUS queue sampled at V1:

```text
f=<frame> pbus=<40 hex chars>
```

Use it to confirm that the guest sees the buttons you expect. The legacy packet carries
controllers in the wired order 1, 3, 2, 5, 4, 6; when a peripheral is selected the
queue contains the Opera daisy-chain records instead. See
[`Architecture.md`](Architecture.md) section 9.

`--autopilot road` is a Road Rash-specific driver and cannot be combined with
`--input-script`. It is a test harness, not a general AI.

---

## 11. Audio diagnostics

### Live queue health

`run --json` with `--audio openal` reports:

- `audioDroppedSamples`: ring-full drops.
- `audioUnderrunBuffers`: silent filler blocks.
- `audioQueuedBuffers`: buffers attached to the source.
- `audioBufferedFrames`: frames waiting in the ring.
- `audioLatencyMilliseconds`: estimated output latency.

The desktop overlay shows the same counters plus a peak meter.

### Tap vs loopback

Use the OpenAL backend (desktop, or CLI `--audio openal`) and set the tap:

```powershell
$env:FIVEDO_AUDIO_TAP = "$PWD\artifacts\tap"
dotnet run --project src/FiveDo.Frontend.Avalonia
```

Compare `tap.wav` (exact queued PCM) with a loopback recording:

- Tap clean + loopback crackles -> driver/Bluetooth/speaker issue.
- Tap crackles -> emulator/queue issue; inspect `tap.csv` for underruns, queue depth,
  and OpenAL errors at the timestamp.
- Tap silent -> DSP/volume/backend issue; check `dspRunning`, `samples`, and the WAV
  analyzer.

`tap.csv` columns:
`elapsedMs,buffer,frames,ringFrames,queuedBuffers,queuedFrames,underrun,peak,openAlError`.

### Offline analysis

```powershell
dotnet run --project src/FiveDo.Cli -- audio analyze artifacts/tap.wav --json
```

See [`Audio.md`](Audio.md) for metric definitions and expected 10.000 s duration.

---

## 12. Renderer diagnostics

### Backend selection

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- --gl-backend wgl
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- --gl-backend angle
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- --gl-backend software
```

`auto` tries WGL, then ANGLE/EGL, then software. The **About** dialog and Logs report
the backend/version. If GL init fails, the shell switches to the CPU `WriteableBitmap`
presenter and logs the reason.

### GPU probe

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --gl-probe artifacts/gl-probe/4k.json `
  --gl-probe-size 3840x2160 --gl-probe-frames 120 --gl-probe-warmup 30 `
  --gl-probe-filter sharp-bilinear --gl-probe-offscreen
```

Use `--gl-probe-capture` with `--gl-probe-size 320x240 --gl-probe-filter accurate` for
CPU/GPU parity. The report includes capabilities, vsync, present/GPU percentiles,
allocations, and parity hashes. See [`Video.md`](Video.md) section 9.

### Frame hash / capture

`run --json` `frameHash` is an FNV-1a hash of the CPU-assembled BGRA frame. Compare it
across runs/states to detect divergence. `--frame-out`/`--capture-dir` write images for
visual comparison against a reference.

---

## 13. Save-state diagnostics

```powershell
dotnet run --project src/FiveDo.Cli -- state inspect artifacts/state.tdos --json
dotnet run --project src/FiveDo.Cli -- state slots artifacts/states --json
```

`state inspect` validates every section CRC and reports the header/section table.
`state slots` uses the fast header path and reports metadata/thumbnail paths for each
per-game directory under the save root (add `--game <id>` to select one game).

For divergence:

1. Save at frame N.
2. Continue uninterrupted for M frames and record `frameHash`.
3. Load the state, run M frames, and compare `frameHash`.
4. Check `warnings` for BIOS/version mismatches.
5. If the hashes differ, capture frames/audio around the divergence and inspect the
   affected subsystem (CPU trace, CD trace, CEL trace).

See [`SaveStates.md`](SaveStates.md) for the format and limitations.

---

## 14. Performance diagnostics

```powershell
dotnet run --project benchmarks/FiveDo.Benchmarks -c Release -- --frames 600 --json
dotnet run --project benchmarks/FiveDo.Benchmarks -c Release -- `
  --state-in artifacts/roadrash-race.state --frames 600 --label race --json
dotnet run --project benchmarks/FiveDo.Benchmarks -c Release -- --frames 120 --gate
dotnet run --project benchmarks/FiveDo.Benchmarks -c Release -- `
  --frames 600 --baseline artifacts/baseline.json --baseline-threshold 0.10
```

The report separates core, video pack, mailbox, and read-copy time and reports
allocations per stage. The gate enforces 0 bytes/frame, core p99 <= 8 ms, total mean
<= 8 ms, total p99 <= 16.667 ms. The baseline comparison is same-machine only; >10%
regression exits 4.

For GPU cost, use `--gl-probe`; for core-only cost, use the benchmark. Do not compare
numbers from different machines or power profiles.

---

## 15. Common investigation recipes

### "It boots but the screen is black"

1. `run --json`: check `frames`, `sourceWidth/Height`, `frameHash`, `pc`.
2. `--frame-out`: is the CPU frame black too?
3. If CPU frame is black, inspect `--cel-trace` and `--dump-ram`.
4. If CPU frame is fine but the window is black, use `--gl-backend software` and check
   Logs; run the GPU probe parity capture.

### "It hangs on a loading/race screen"

1. `--progress 1000` and `run --json` `cdStatus`/`cdPoll`.
2. `--cd-trace` and `--stop-cd 0x83`/`0x10`.
3. Check for a static READ_ID-only wait (`cdStatus=0xE1`, `cdPoll=0x0C`).
4. `trace --stop-kprint` for a kernel message.
5. `--dump-ram` + `disasm` around the PC.

### "The frame rate drops on one scene"

1. Reproduce from a save state and measure the segment:
   `run --state-in slot.tdos --frames 160 --cel-profile --json`.
2. Compare `celProfile.commands/pixels/texels/elapsedMilliseconds` with a fast segment.
   A large CEL count means the CPU rasterizer is the bottleneck, not CD or presentation.
3. Disable presentation load (`--audio null`, native output, no filter) and repeat; if
   the drop remains, it is core/CEL work.
4. `--cd-trace` and `--cd-register-trace` show whether the guest is waiting on the drive.
5. The desktop **View > Performance Overlay** separates core from GPU/present time; the
   **Logs** window records renderer and cadence changes.

### "Graphics are corrupted"

1. Capture the CPU frame (`--frame-out`) and a GPU screenshot.
2. Compare with the reference at the same frame.
3. `--cel-trace` for geometry/bpp/CLUT.
4. Try `--gl-backend software`; if CPU is correct and GPU is not, the presenter/shader
   is the suspect (check parity probe).
5. Check high-res mode: `--high-res` changes CEL/VDLP/SPORT behavior.

### "Audio crackles"

1. Set `FIVEDO_AUDIO_TAP`, reproduce, compare tap vs loopback.
2. Check `tap.csv` for underruns/OpenAL errors.
3. Check `run --json` dropped/underrun/queued/latency.
4. Try `--audio wav` to capture raw DSP output; analyze it.
5. If the WAV is clean and live is not, focus on OpenAL/device/Bluetooth.

### "State load diverges"

1. `state inspect` for CRC/header warnings.
2. Verify the BIOS hash and emulator version.
3. Roundtrip with a short continuation and compare `frameHash`.
4. Check the disc hash (the loader does not reject a different disc).
5. Capture traces around the first divergent frame.

### "The benchmark gate fails"

1. Close background CPU/GPU work.
2. Run the benchmark alone; check p99 vs mean.
3. Use `--baseline` to distinguish a real regression from machine noise.
4. Profile the stage that grew (core/pack/mailbox/read).
5. Do not relax the gate without recorded evidence and a docs update.

---

## 16. Artifact hygiene

- Keep diagnostics under `artifacts/` (ignored by git) rather than in `docs/`.
- Do not commit BIOS ROMs, game images, or extracted assets.
- Record only hashes, commands, frame counts, and measurements in docs.
- Name captures by title/frame/state so they can be reproduced.
- Compress large trace files; a CEL or CPU trace can grow quickly.
- Re-run the same command on a clean state before filing a bug.

For release evidence, record the exact commit, BIOS/disc hash, command, frame count,
and output hash in [`TestCorpus.md`](TestCorpus.md) or [`Compatibility.md`](Compatibility.md).
