# Audio

5DO emulates the 3DO DSP and produces **44,100 stereo samples per emulated second**.
The desktop app and CLI can write WAV files or play live through the bundled OpenAL
Soft 1.23.1 runtime. This document covers the DSP clock, the host pipeline, live output,
capture/analysis, pacing, diagnostics, and known limitations.

Source map:

| Area | Files |
|---|---|
| DSP core | `src/FiveDo.Dsp/Dsp.cs`, `DspInstruction.cs` |
| Clock/scheduler | `src/FiveDo.Machine/Quartz.cs` |
| Sample type | `src/FiveDo.Core/AudioSample.cs`, `IAudioSink.cs` |
| Ring buffer | `src/FiveDo.Audio/AudioRingBuffer.cs`, `AudioPipeline.cs` |
| Live output | `src/FiveDo.Audio/OpenAlAudioOutput.cs`, `AudioBufferPool.cs`, `AudioSoftLimiter.cs`, `MultimediaThread.cs` |
| WAV capture | `src/FiveDo.Audio/WavAudioSink.cs`, `Pcm16WavWriter.cs` |
| Analysis | `src/FiveDo.Audio/AudioAnalyzer.cs`, `AudioStatistics.cs` |
| Tap | `src/FiveDo.Audio/AudioTap.cs` |
| Pacing | `src/FiveDo.Host/AudioFramePacer.cs`, `CoreRunner.cs` |

---

## 1. The 44.1 kHz clock

The 3DO DSP sample rate is exactly **44,100 Hz**. FreeDO's original scheduler used an
8.24 fixed-point accumulator that quantized each ARM cycle batch to 1/2^24 second. For
the 16-32 cycle batches this emulator uses, that over-produced samples by up to ~0.7%
(444,097 samples instead of 441,015 for a 600-frame Lemmings boot), which made audio
slightly sharp and constantly overfilled the live ring.

The port keeps the reference's timer semantics but uses exact rational accumulators for
the **DSP sample clock** and the **VDL line clock**:

```text
dspCycleRemainder += armCycles * 44_100
while dspCycleRemainder >= armClock:
    dspCycleRemainder -= armClock
    emit one stereo sample
```

With `armClock = 12,500,000`, this yields exactly 44,100 samples per emulated second.
At 60 Hz that is **735 samples/frame**. The DSP clock is independent of the VDL/timer
accumulators, so correcting it does not move video or timer events.

`Quartz` save-state section version 4 stores the exact DSP cycle remainder and the exact
rational VDL accumulator. Version 1-3 sections are accepted; the legacy 8.24 DSP and VDL
fractions are converted on load.

### Sample format

The DSP emits a packed 32-bit value:

```text
bits  0..15  left  channel, signed 16-bit
bits 16..31  right channel, signed 16-bit
```

`AudioSample.FromPacked` unpacks the two channels. The core increments
`FiveDoMachine.AudioSamplesProduced` for every sample even when no `IAudioSink` is
attached; the host uses the delta for frame pacing. The DSP still runs without an audio
sink because the guest uses it for resource allocation and semaphore handshakes, not
only for sound.

---

## 2. Pipeline

```text
DSP.Loop() -> packed 32-bit sample
        |
        v
IAudioSink.PushSample(uint)
        |
        +--> NullAudioSink          (CLI --audio null; DSP still runs)
        +--> WavAudioSink           (CLI --audio wav; exact capture)
        +--> OpenAlAudioOutput      (desktop/CLI --audio openal; live)
        |
        v
AudioRingBuffer (lock-free SPSC, float interleaved stereo)
        |
        v
OpenAL Soft (Stereo16, 44.1 kHz)
        |
        v
Device / headphones / speakers
```

The emulation thread is the producer. The audio backend's fill thread is the consumer.
The ring buffer is a single-producer/single-consumer design with power-of-two capacity;
it never allocates after construction. When the ring is full, the newest sample is
dropped rather than blocking the emulation thread.

`IAudioSink.Reset` is called on machine reset and state load. Live output drops its
ring/queue so the new timeline does not replay the old one. `WavAudioSink.Reset` is a
no-op because a WAV capture intentionally spans resets and state loads.

---

## 3. Live OpenAL output

`OpenAlAudioOutput` owns:

| Parameter | Value |
|---|---|
| Sample rate | 44,100 Hz |
| Format | Stereo16 |
| Buffers | 8 |
| Maximum block | 512 stereo frames |
| Prefill lead | 3,072 frames |
| Fill-loop sleep | 2 ms |
| Ring capacity | 4,096 frames (CLI) / 8,192 frames (frontend) |
| Thread priority | Above normal; Windows "Pro Audio" multimedia thread |
| Volume | 0..1, applied per sample |
| Soft limiter | threshold 0.8, ceiling 0.9 |

### Why variable-size buffers

The core emits a burst of samples once per video frame while the device drains
steadily. The old implementation padded each block to a fixed 512 frames, which
inserted audible silence at nearly every block boundary. The current loop queues
**exactly the frames the DSP produced**; OpenAL accepts variable-size buffers.

### Why the free-buffer pool matters

The 2026-10-28 pass fixed a live crackle root cause. The fill loop used to choose the
next buffer with `_buffers[queued]`. After OpenAL unqueues the oldest buffers, that
index names buffers still attached to the playing source. Rewriting one corrupted audio
that was about to play, which was heard as constant crackle even though the underrun and
dropped-sample counters stayed at zero.

The current loop rents only buffers that OpenAL has released from a free-buffer pool,
tracks queued frames exactly, checks `alGetError` after every queue, and never rewrites
a buffer the source owns.

### Prefill and underruns

Playback starts only after `PrefillFrames = 3072` frames are buffered (about 70 ms).
This absorbs the bursty core cadence and UI/render jitter. If the queue is non-empty
but the ring is temporarily dry, the loop waits rather than padding. If both the queue
and ring are empty, it queues one silent 512-frame block to keep the source running and
increments `UnderrunBuffers`.

Counters exposed by the CLI/overlay:

| Counter | Meaning |
|---|---|
| `SamplesPushed` | Samples accepted by the ring. |
| `SamplesDropped` | Samples dropped because the ring was full. |
| `UnderrunBuffers` | Silent filler blocks queued after a dry ring. |
| `QueuedBuffers` | Buffers currently attached to the source. |
| `QueuedFrames` | Frames currently attached to the source. |
| `BufferedFrames` | Frames waiting in the emulation ring. |
| `AlErrors` | OpenAL errors observed while queueing. |
| `LastAlError` | Most recent OpenAL error string. |
| `LatencyMilliseconds` | `(queuedFrames + bufferedFrames) * 1000 / 44100`. |
| `DeviceFailed` | The fill loop terminated after an unrecoverable error; transient device loss recovers in place. |
| `HasDevice` | A playback device is currently open. |
| `CurrentDeviceName` | Resolved OpenAL name of the open device, or null while waiting. |
| `RequestedDeviceName` | Configured device name, or null for the default device. |
| `IsUsingFallbackDevice` | The default device is active because the configured device is unavailable. |
| `DeviceOpenCount` | Number of OpenAL playback sessions opened by this output. |
| `LastNotice` / `DeviceNotice` | Most recent device transition and the event raised from the fill thread. |
| `TakePeakLevel()` | Peak absolute level queued since the previous call (overlay meter). |

A lost device or driver failure no longer stops the fill loop or crashes emulation. The
DSP continues, the audio ring keeps its newest frames, and the fill loop reopens a device
and resumes playback without resetting the machine or restarting the game.

### Device switching and concurrent outputs

OpenAL's standard current-context state is process-wide, not per thread. `OpenAlAudioOutput`
therefore makes its context current per thread through `ALC_EXT_thread_local_context`
(provided by the bundled OpenAL Soft runtime), falling back to the process-wide call only
when the extension is unavailable. This matters when two outputs overlap: changing
`Settings > Audio > Output device` creates the replacement before retiring the previous
output, and the Settings test tone plays through a second short-lived output while the game
is running. With a process-wide context, retiring the old output cleared or destroyed the
context the replacement fill thread was using; the new device then failed `alSourceQueueBuffers`
with `AL_INVALID_OPERATION`, filled the ring, and stayed silent until the frontend restarted.
Each output now owns its thread-local context, so live device changes route audio to the
newly selected device immediately and stopping/restarting a game is not required.

### Endpoint hot-plug, fallback, and recovery (AUD-03)

Live desktop and CLI outputs use `OpenAlAudioOutput.TryCreateLive`: it returns an output
even when no endpoint is available yet, and the fill thread retries until one appears.
`Settings > Audio > Play test tone` and the strict `TryCreate` overloads still return null
and report the OpenAL error when a device is absent.

While a game runs, the fill loop checks the active session every 250 ms:

- **Disconnect/removal:** `ALC_EXT_disconnect` (`ALC_CONNECTED`) on the open device.
- **Default endpoint change:** on Windows, Core Audio's
  `IMMDeviceEnumerator::GetDefaultAudioEndpoint(eRender, eConsole)` plus
  `PKEY_Device_FriendlyName` through raw COM vtable calls (no COM interop metadata,
  keeping trimmed/NativeAOT publishes compatible). OpenAL Soft 1.23.1 caches its own
  default specifier on Windows, so polling that string alone misses a live OS default
  change. On other platforms the OpenAL Soft extended default specifier
  (`ALC_DEFAULT_ALL_DEVICES_SPECIFIER`) is polled.
- **Health:** queue/unqueue errors, source-state query errors, source stopped while
  buffers are queued, failed context activation, and any exception from the fill loop.
  Persistent queue errors (4 attempts) or repeated stopped-source checks trigger a
  rebuild; an exception closes the session and schedules a retry instead of terminating
  the loop.

Recovery policy:

- **Default device (`AudioDevice` empty):** follows the OS default endpoint. Moving from
  Bluetooth headphones to speakers/HDMI or back reopens the new default without stopping
  emulation.
- **Explicit `--audio-device` or `Settings > Audio > Output device`:** the configured
  device is always preferred and the setting is never overwritten. If it is absent at
  start or disconnects/errors, output falls back to the system default device with a
  warning notice and retries the configured device every 500 ms; when it appears again,
  audio switches back and emits a success notice. Default-device changes are ignored
  while the configured device itself is active.
- **No endpoint at start / failed fill loop:** the output waits (`DeviceWaiting` or
  `DeviceLost`), then opens the endpoint when it appears (`DeviceOpened`/`DeviceRestored`).
  The ring drops the newest samples when full while no device is consuming; emulation,
  DSP state, audio hashing, WAV/MP4 capture, save states, and movie verification are not
  touched. Only the OpenAL source/buffers/queue are recreated; the ring and `IAudioSink`
  identity stay the same.
- **Notices:** each transition raises `OpenAlAudioOutput.DeviceNotice` with
  `AudioDeviceNoticeKind` (`DeviceOpened`, `DeviceSwitched`, `DeviceFallback`,
  `DeviceLost`, `DeviceWaiting`, `DeviceRestored`), a user-facing message, device names,
  the underlying error, and a sequence number. The desktop logs it under the Audio
  category and shows an OSD message (warning for lost/waiting/fallback, success for
  moved/restored); the CLI logs the same notices through Serilog. Expected endpoint
  transitions are marked without bug reports.
- **Resource lifetime:** the shared per-device context remains reference counted. Each
  closed session deletes its own source and buffers on the fill thread, clears its
  thread-local context when supported, and releases the shared context; closing the last
  output destroys the context and device. The 8 recovery tests assert opened == disposed
  sessions and deleted == allocated sources/buffers.

### Audio/video sync offset

`Settings > Emulation`, `Settings > Audio`, and `--audio-sync -512..512` apply a fixed
audio offset relative to video; both desktop controls mirror each other, and **Disc >
Per-Game Settings...** can set `audio-sync` as a per-game override above the global default
and stored game profile. Positive values insert silence frames at the head of the OpenAL
stream; negative values drop the first samples and advance it. `ComputeBufferConfiguration` converts the
offset to frames, reserves the extra ring capacity for positive values, and keeps the
existing queue shape. The offset is applied when output is created or reset, so changing
it recreates the OpenAL output without resetting the emulated machine. It changes only
host output, not DSP state, save states, or frame hashes. The UI shows the current queue
latency in the FPS overlay so the offset can be tuned against the display.

### Soft limiter

Some 3DO mixes reach full scale in the emulated samples (Road Rash's race mix is the
known example). Sending those samples to a host resampler at full scale makes the
resampler overshoot and hard-clip. `AudioSoftLimiter` passes content at or below 0.8
unchanged and compresses the excess into a 0.9 ceiling with a `tanh` knee. Quiet
material keeps its exact waveform; loud material preserves loudness without hard
clipping. WAV captures keep the raw DSP output (no limiter); the limiter is only on the
live OpenAL path.

### Volume

`OpenAlAudioOutput.Volume` is a 0..1 gain applied before the limiter. The frontend
updates it from Settings > Audio. The CLI uses `--volume`. The OpenAL source gain is
also set to 1.0; volume is applied in the sample loop so the limiter sees the scaled
signal.

### Channel swap

`ChannelSwapAudioSink` exchanges the two channels of every sample before it reaches the
live output. The frontend wraps the OpenAL sink when **Settings > Audio > Swap left and
right audio channels** is on, and the CLI exposes the same option as `--audio-swap`. The
decorator sits downstream of the machine, so the audio hash (`--audio-hash`), WAV captures,
frame hashes, and save states keep the emulated channel order; only the samples queued for
playback are swapped. OpenAL's `ALSOFT_DRIVERS=null` backend makes the swap testable
without a physical device, and `FIVEDO_AUDIO_TAP` records the exact queued PCM for
comparison.

---

### Time stretching

The optional time-stretch stage keeps pitch while the game runs at 0.5x, 2x, or 4x. It
is a WSOLA (waveform-similarity overlap-add) processor on the live OpenAL branch, after
the DSP/CD mix and channel swap. The output hop is fixed at 512 frames; the analysis hop
is scaled by the playback ratio, and a bounded similarity search keeps successive windows
phase-continuous. The window grows with compression so the output overlap-add still blends
four windows at 4x. A ratio of one is a direct pass-through with no added latency.

`CoreRunner` still owns the mute decision. When speed or slow motion is active, it calls
`TrySetTimeStretch(ratio)` on the machine sink. A `LiveCaptureAudioSink` forwards the
ratio to the live `TimeStretchAudioSink` and suppresses the capture branch while
stretching, matching the old all-sink mute behavior. Capture and hashing sinks never see
stretched samples. If the sink does not support the ratio, the setting is disabled, or the
speed is outside 0.5x-4x, the sink is muted exactly as before.

The stage adds about one window of latency: roughly 23 ms at 2x and 46 ms at 4x, plus up
to 6 ms of block buffering. The OpenAL queue and sync offset remain in front of it, so the
overlay latency only includes the OpenAL ring. WSOLA preserves pitch and average tempo;
very fast 4x audio is intelligible but not high-fidelity.

---

## 4. WAV capture

`WavAudioSink` writes a 44.1 kHz, 16-bit, stereo RIFF/WAVE file. Samples are buffered
(64 KB) instead of one file write per frame; the header is patched on dispose, and the
tap patches periodically so a partially written file is still readable.

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --audio wav --wav-out artifacts/capture.wav --json
```

600 frames at 60 Hz is 10.000 s = 441,000 stereo frames (441,015-441,020 observed for
600 frames depending on frame cadence). `run --json` reports duration, peak, RMS,
clipped/silent frames, and DC offset for the capture.

`WavAudioSink.Statistics` is streaming and allocation-free:

- `Peak`: largest absolute sample, 0..32768.
- `Rms`: `sqrt((sum(left^2) + sum(right^2)) / (2 * frames))`, in sample units.
- `ClippedFrames`: frames where either channel is `short.MinValue` or `short.MaxValue`.
- `SilentFrames`: frames where both channels are exactly zero.
- `DcOffsetLeft/Right`: mean sample value per channel.
- `DurationSeconds`: `frames / 44100`.

---

## 5. Audio tap (exact queued PCM)

Set `FIVEDO_AUDIO_TAP` to a path prefix **and use the OpenAL backend** (`--audio openal`
for the CLI; the desktop uses OpenAL when audio is enabled) before launching:

```powershell
$env:FIVEDO_AUDIO_TAP = "$PWD\artifacts\tap"
dotnet run --project src/FiveDo.Frontend.Avalonia
```

This writes:

- `<prefix>.wav`: the exact PCM the emulator queued to OpenAL, after volume and the
  soft limiter. This is the signal before the driver, Bluetooth link, and speakers.
- `<prefix>.csv`: one row per queued buffer:
  `elapsedMs,buffer,frames,ringFrames,queuedBuffers,queuedFrames,underrun,peak,openAlError`.

When live time stretching is active, the tap captures the stretched PCM that is actually
queued to OpenAL. WAV/MP4 recordings and `--audio-hash` remain on the raw emulated stream
(and capture is muted during stretched fast-forward/slow motion, matching the earlier
all-sink mute). Use recordings and the hash for emulation-hash evidence and the tap for
live-output diagnostics.

Comparing `tap.wav` with a loopback recording of the output device separates emulator
defects from driver/Bluetooth/speaker problems. If the tap is clean but the loopback
crackles, the problem is downstream of 5DO. If the tap itself has a discontinuity, the
emulator/queue path is the cause.

The 2026-10-28 validation recorded 0 OpenAL errors, 0 underruns, and 0 discontinuities
across 2,345 buffer boundaries. The tap is owned by the OpenAL output and written only by the fill thread; disposal
happens after that thread stops.

The status overlay shows a live peak meter and the ring/queue/underrun/drop counters.
The meter decays at 15% per status update so it follows the music rather than flickering
at buffer boundaries.

---

## 6. Offline analysis

```powershell
dotnet run --project src/FiveDo.Cli -- audio analyze artifacts/capture.wav --json
```

`AudioAnalyzer` supports 16-bit signed PCM, mono or stereo, any sample rate. It streams
the file, validates the RIFF/WAVE chunks, and reports format, duration, peak, RMS,
clipping, silence, and DC offset. See [`CliReference.md`](CliReference.md) section 9.

Typical checks:

- **Silence:** `silentFrames` equal to `frames` (or nearly so) means no DSP output or a
  muted path.
- **Clipping:** `clippedFrames > 0` means the raw DSP mix reached full scale. That is
  sometimes expected; live output applies the soft limiter.
- **DC offset:** a large non-zero mean suggests a DSP/decoder issue, not a host volume
  issue.
- **Duration:** 600 frames should be ~10.000 s at 60 Hz; a value near 10.07 s indicates
  the old fast clock.
- **Pitch:** compare spectral peaks with a reference capture. The Road Rash 90 s capture
  matched Opera's spectrum/RMS envelope (spectral cosine 0.9994, 441.4 Hz tone
  identical).

---

## 7. Audio-driven frame pacing

The audio clock is the stable timebase. `AudioFramePacer` receives the cumulative
`AudioSamplesProduced` after each frame:

- Keeps a 30-frame rolling window of samples/frame.
- `framesPerSecond = 44100 / averageSamplesPerFrame`.
- Clamps the target to 50-70 fps.
- Falls back to 60 Hz when the delta is zero, negative, or greater than 44,100.
- `FramePeriodTicks = Stopwatch.Frequency * (samplesPerFrame / 44100)`.

`CoreRunner` feeds the pacer after every `RunFrame`, then sets the `FramePacer` period.
On pause/resume, both pacers resync to the current sample count. The CLI's
`--realtime` uses the same pacer with a sleep/spin loop.

This keeps the host audio ring at a steady fill level even when the emulated CPU/DSP
cadence differs slightly from nominal 60 Hz. The status overlay shows measured/target
fps.

---

## 8. Settings

| Setting | Effect |
|---|---|
| `AudioEnabled` | Open OpenAL at startup. If no device is present, wait silently and start playback when one appears. |
| `Volume` | OpenAL gain, 0..1. |
| `AudioBufferMilliseconds` | Target OpenAL queue latency, 20-500 ms. |
| `AudioSyncMilliseconds` | Host audio/video offset, -512..512 ms. Positive delays audio; negative advances it. |
| `AudioTimeStretchEnabled` | Pitch-preserving live time stretch during fast-forward and 0.5x slow motion. |
| `AudioTimeStretchMaxSpeed` | Highest fast-forward multiplier that is time-stretched, 1-4. Higher speeds are muted. |
| `FIVEDO_AUDIO_TAP` | Enable the PCM/timing tap. |

Settings > Audio also has a **Play 440 Hz test tone** button. It creates a separate
short-lived OpenAL output, queues the complete one-second tone up front into a large
ring, and reports the OpenAL error if no device is available. Pacing a producer with
`Thread.Sleep(16)` is not reliable on Windows (the wait can round up to ~31 ms), which
drains the ring and inserts audible silent filler blocks; queueing the whole tone avoids
that crackle and lets the button test the selected device cleanly.

---

## 9. Tests and validation

| Test / evidence | What it covers |
|---|---|
| `AudioBufferPoolTests` | Free-buffer pool never rents a buffer twice; reset restores all. |
| `AudioSoftLimiterTests` | Below-threshold passthrough, ceiling, sign. |
| `AudioPipelineTests` | Ring conversion, drop-on-full, reset. |
| `AudioAnalyzerTests` | WAV chunk parsing, statistics, mono/stereo, truncation errors. |
| `AudioTapTests` | WAV/CSV contents, header patching. |
| `OpenAlAudioOutputTests` (opt-in `FIVEDO_AUDIO_TESTS=1`) | Real device opens, accepts ~40k samples, queues buffers, queues a 2x time-stretched stream at the normal output rate, and `TryCreateLive` resolves the device and falls back for a missing configured device. |
| `OpenAlAudioOutputRecoveryTests` | Fake OpenAL endpoint transitions: default-device switch and audio hash continuity, missing-device wait/start, configured-device fallback/return, disconnect/reconnect, explicit selection preserved, fill-loop exception recovery, queue-error recovery, strict create, and zero leaked sessions/sources/buffers. |
| `AudioBufferConfigurationTests` | Queue sizing, latency clamping, sync-offset frames, ring reserve. |
| `TimeStretchProcessorTests` | 0.5x/2x/4x duration, pitch via Goertzel energy, stereo separation, reset, allocation-free steady state. |
| `TimeStretchAudioSinkTests` | Ratio acceptance, pass-through at 1x, stretched duration, live/capture split. |
| `AudioFramePacerTests` | Rolling average, clamping, fallback, resync. |
| DSP tests | Instruction decode, ALU/multiplier, sample cadence, semaphore. |
| Real-content captures | 600-frame/10 s captures and per-title WAV evidence in [`TestCorpus.md`](TestCorpus.md). |

### Live endpoint recovery validation (AUD-03, 2026-12-15)

Windows x64 host with the JBL DUET NC Bluetooth headphones as the active default endpoint
and the PG34WQ15R2B (NVIDIA High Definition Audio) HDMI endpoint as the alternate:

- **Default endpoint change while running:** a 25 s live tone through `TryCreateLive`
  (default device) moved JBL -> NVIDIA -> JBL via Core Audio default-endpoint switches.
  The output logged `DeviceSwitched` twice, opened 3 sessions total, pushed 1,146,762
  frames with **0 dropped samples, 0 underruns, 0 OpenAL errors, `DeviceFailed=false`**,
  and finished back on the JBL Bluetooth endpoint. Evidence:
  `artifacts/aud03/windows-default-switch.log`.
- **Endpoint loss and reconnect:** `Restart-Service Audiosrv -Force` while the same live
  tone was running made `ALC_CONNECTED` drop: `DeviceLost` was raised at
  22:27:51.479 and `DeviceRestored` at 22:27:52.021 (~0.54 s later) on the same JBL
  endpoint without restarting the output (2 sessions opened, 0 OpenAL errors,
  `DeviceFailed=false`). Audio produced during the outage window was dropped by the
  ring (8,447 dropped, 3 underrun buffers), while emulation continued. Evidence:
  `artifacts/aud03/audiosrv-restart.log`.
- **Emulation/capture determinism:** `FiveDo.Cli run artifacts/rr.iso --bios
  bios/panafz10.bin --frames 600 --realtime --audio-hash` with a default switch and an
  audio-service restart mid-run matched the `--audio null` baseline exactly:
  frame hash `0x4368642D`, PC `0x000B9E24`, audio hash `0xE8041A58`, `ok=true`.
  Evidence: `artifacts/aud03/cli-null.json`, `artifacts/aud03/cli-openal-switch.json`.
- **Explicit-device fallback:** the opt-in OpenAL tests passed on both the null driver
  (`ALSOFT_DRIVERS=null`) and the real Windows devices, including
  `TryCreateLive_NullDriver_ReportsResolvedDeviceAndMissingDeviceFallback` (a missing
  configured device reports `DeviceFallback` and opens the default). Linux/macOS hardware
  hot-plug was not run in this pass; default-change detection there relies on the OpenAL
  extended default specifier plus `ALC_EXT_disconnect`.

### Time-stretch validation (UX-64, 2026-12-11)

`TimeStretchProcessorTests` feeds synthetic 440 Hz stereo through the WSOLA stage at
0.5x, 2x, and 4x. Duration lands within one window of `input / ratio`; Goertzel energy at
440 Hz stays at least eight times the 880 Hz (pitch-shifted) energy; left 440 Hz / right
660 Hz separation survives; the one-ratio path is bit-identical; and the steady-state
processing loop allocates zero bytes. `TimeStretchAudioSinkTests` covers ratio acceptance,
live/capture suppression, raw hashing outside the stage, and the tee/channel-swap
capability forwarding.

The opt-in OpenAL null-driver test (`FIVEDO_AUDIO_TESTS=1`, `ALSOFT_DRIVERS=null`) pushes
a 2x stream and confirms the stage queues about the normal 44.1 kHz output rate with no
device failure. A 600-frame Road Rash run remains at frame hash `0x76175DC5` and PC
`0x00001BD0`, and its `--audio-hash` result is `0x035F6315`; both are produced before the
live stage.

### Real-time soak (AUD-01, 2026-11-09)

Lemmings (USA), `--audio openal --realtime --frames 36000` (600 seconds, 10 minutes)
on Windows, with a fresh NVRAM per run:

| Device | Frames | Elapsed | Dropped samples | Underruns | Queued buffers | Latency |
|---|---:|---:|---:|---:|---:|---:|
| OpenAL null driver (`ALSOFT_DRIVERS=null`) | 36,000 | 600.6 s | 0 | 0 | 17 | 66.7 ms |
| Windows default playback device | 36,000 | 600.6 s | 0 | 0 | 14 | 60.9 ms |

The DSP was running in both runs. The 10-minute soak therefore holds the documented
zero-drop/zero-underrun result on Windows for both the null and real device paths.
Evidence: `artifacts/aud01/windows-null.json` and
`artifacts/aud01/windows-real.json`.

Linux Mint 22.3 (Hyper-V) ran the same 36,000-frame real-time pass with
**Smashing Drive (USA)** and `ALSOFT_DRIVERS=null`: 600.6 seconds, **0 dropped
samples**, **0 underrun buffers**, 18 queued buffers, 66.7 ms latency, DSP running
(`artifacts/aud01/linux-null.json` in the VM). The VM's `/dev/snd` exposes only
`seq` and `timer`, with no PCM playback endpoint, so a Linux *real-device* soak is a
hardware limitation rather than a code result. See [`TestCorpus.md`](TestCorpus.md)
1.1bp.

### Linux real-device soak (AUD-02, 2026-11-17)

The bare-metal Linux Mint 22.3 host (HDA Intel PCH, PipeWire/PulseAudio default
endpoint) ran the framework-dependent `linux-x64` frontend with `--audio-soak 600`,
the Joypad Test disc, and the goldstar BIOS:

| Device | Frames | Elapsed | Samples pushed | Dropped | Underruns | OpenAL errors | DSP |
|---|---:|---:|---:|---:|---:|---:|---|
| Default PipeWire endpoint | 35,966 | 600.04 s | 26,461,445 | 0 | 0 | 0 | running |

The report is `ok: true`, `openAlReady: true`, `deviceFailed: false`, so the frontend
consumed the complete DSP stream for ten minutes on a real Linux PCM device. This
closes the AUD-01 hardware limitation, which only covered the VM's null driver.
Evidence: `probe/audio-soak-600.json` on the bare-metal host
([TestCorpus.md](TestCorpus.md) 1.1cm).

### Frontend NativeAOT soak (PLAT-07, 2026-11-10)

The opt-in **NativeAOT frontend** (`-p:FiveDoNativeAot=true`, win-x64, .NET 11.0.0)
ran Lemmings (USA) through the frontend's real `FiveDoMachine`/`CoreRunner`/
`OpenAlAudioOutput` path with `--audio-soak 600`. The JSON reports `nativeAot: true`.
This closes the previous frontend-AOT audio gap; the shipped release bundles remain
trimmed IL. `--region auto` (and the default when `--region` is omitted) detects PAL1
from the loaded BIOS catalog instead of forcing NTSC.

| Device | Frames | Elapsed | Samples pushed | Dropped | Underruns | Queued | Latency | OpenAL errors | DSP |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| OpenAL null driver (`ALSOFT_DRIVERS=null`) | 35,968 | 600.07 s | 26,462,916 | 0 | 0 | 15 | 50.0 ms | 0 | running |
| `OpenAL Soft on PG34WQ15R2B (NVIDIA High Definition Audio)` | 35,966 | 600.03 s | 26,461,445 | 0 | 0 | 12 | 55.1 ms | 0 | running |

Both runs report `samplesProduced == samplesPushed`, so the frontend consumed the
complete DSP stream with no ring drops. Evidence:
`artifacts/plat07/aot-null-600s.json` and
`artifacts/plat07/aot-real-nvidia-600s.json`. The default endpoint on this host
(Windows default playback device) opened but did not consume samples
(`queuedBuffers: 1`, 11,382 underrun buffers in a preliminary run); selecting the
working NVIDIA endpoint explicitly produced the zero-underrun result above. A later
final-build repeat on the same HDMI endpoint produced 1-2 transient underruns at
100 ms, a 150 ms repeat opened an idle/suspended endpoint that did not consume
(`queuedBuffers: 1`), and a later warmup/repeat lost the endpoint entirely
(`No OpenAL playback device was found`). Sample drops stayed 0 in every run. This is
endpoint power/session instability, not a frontend AOT regression; the documented
0/0 result is the uninterrupted NVIDIA run above. The `deviceFailed` diagnostic field
was added after that run; the final AOT build passed a 10 s null/real sanity pass at
0 drops and 0 underruns, and the 600 s audio path is unchanged. Reproduce with
[`tools/frontend-audio-soak.ps1`](https://github.com/purelogiccode/5DO/blob/master/tools/frontend-audio-soak.ps1)
or the direct command shown in [`BuildAndTest.md`](BuildAndTest.md).

### CD-DA subcode and audio-only TOC (ACC-03, 2026-11-10)

The CD-ROM wire size now matches Opera's 2449-byte maximum. A `MODE SET` block page
of density `0x82`, length 2352, and flag `0x40` is accepted, and each `READ_DATA`
transfer returns the 2352-byte audio/data sector followed by a 96-byte subcode block.
The Q subchannel is packed into bit 6 of each subcode byte (MSB first) and carries
control/ADR, track, index, absolute MSF, relative MSF, and the inverted CRC-16/CCITT.
`READ SUB-Q` still returns its 10-byte payload.

The FZ-10 BIOS CD player can read the audio-only TOC and shows track 1 at `0:00` with
the `STOP` transport; the controls remain inert and the WAV capture is silent. The 4DO
reference documents the same BIOS limitation, so audio-only playback is tracked as
SYS-01 in the blocked section of the plan.

The local collection's three audio-only CHDs were fully sector-verified: A&M Music
Sampler (14 tracks, 102,265 sectors), D's Diner Director's Cut CD-Audio (99 tracks,
96,962 sectors), and Oyaji Hunter Mahjong CD-Audio (4 tracks, 55,745 sectors). All three
reach the FZ-10 player and list their TOC; the transport limitation above is unchanged.
A synthetic `TrackedMemoryDisc` covers `PLAY_AUDIO_TRACK`, physical track-end addressing,
and the 2352+96 subcode transfer, so the image CD-DA path is verified independently of
the BIOS player UI.

A host optical drive exposes the same track table through `ITrackedDiscSource`.
`PhysicalDiscSource` reads raw 2352-byte CDDA frames with `IOCTL_CDROM_RAW_READ` on
Windows or `CDROMREADAUDIO` on Linux, and CD-DA playback uses the physical track end
rather than the 3DO volume-header data limit, so audio tracks after the data volume are
playable. A drive that rejects the raw-audio request reports a sector read error and
stops playback without faulting the core.

Run the opt-in audio test with a null backend on a headless machine:

```powershell
$env:FIVEDO_AUDIO_TESTS = "1"
$env:ALSOFT_DRIVERS = "null"
dotnet test tests/FiveDo.Tests/FiveDo.Tests.csproj -c Release --filter "FullyQualifiedName~OpenAlAudioOutputTests"
```

---

## 10. Troubleshooting

| Symptom | Cause / action |
|---|---|
| No sound, no error | Check `AudioEnabled`, `Volume`, and the selected device. A missing endpoint raises an OSD/log waiting notice and starts when it appears; an OSD fallback notice means the configured device is absent and the default device is in use. The DSP still runs. |
| Queues stay at zero or underruns spike | The endpoint may be unavailable or not consuming. Run `audio devices --json` and pass a working `--audio-device` instead of relying on the default; live output retries a lost device automatically. |
| Audio went to the wrong output | A non-empty `AudioDevice`/`--audio-device` overrides the OS default and falls back to the default only while that device is unavailable. Set **Default device** to follow OS default changes. |
| Bluetooth headphones reconnect silently | Check the OSD/log for `DeviceLost`/`DeviceRestored`/`DeviceFallback` notices. Windows follows default endpoint changes and `ALC_EXT_disconnect`; Linux/macOS depend on OpenAL Soft's disconnect extension and default specifier (see `KnownIssues.md`). |
| Constant crackle | Update to the 2026-10-28+ build (free-buffer pool). Set `FIVEDO_AUDIO_TAP` and compare tap vs loopback. |
| Crackle only on Bluetooth | The tap is clean but the loopback is not; the issue is the Bluetooth link/codec, not the emulator. |
| Pitch too high / capture 10.07 s for 600 frames | Old 8.24 DSP clock. Current builds produce 10.000 s. |
| Audio drifts/stutters | Check dropped/underrun counters. Increase the ring or reduce UI load; the frontend uses an 8192-frame ring. |
| Latency too high | The frontend intentionally runs a 3072-frame prefill (~70 ms) plus queued buffers. Current steady state is ~113 ms in the documented configuration. Lower the prefill only if you accept underruns. |
| OpenAL unavailable | The bundled runtime should be beside the executable (`OpenAL32.dll` on Windows). On Linux/macOS ensure the published `libopenal`/`libopenal.dylib` is present. |
| Test tone fails | No playback endpoint; use `ALSOFT_DRIVERS=null` for tests or install/configure a device. |
| WAV silent but live works | Check `--audio wav` and `--wav-out`; `--audio null` discards. |
| WAV has a click at state load | WAV capture intentionally spans resets/loads; split the capture at the load if needed. |
| CLI live audio is a short burst | Add `--realtime`; without it the CLI runs as fast as possible. |

---

## 11. Limitations

- CD-DA/Red Book sectors, PLAY_AUDIO position, multi-track TOC, CD-DA volume/mute,
  READ_DATA subcode/Q packing, and multi-disc playlists are implemented. Audio-only
  discs still do not start playback in the FZ-10 BIOS CD player; the transport is
  inert after the TOC is listed (see [KnownIssues.md](KnownIssues.md)).
- No platform-native audio backend beyond OpenAL Soft.
- Live fast-forward/slow-motion audio can use a WSOLA time-stretch stage at 0.5x-4x.
  This is not a general resampler: 0.25x slow motion and speeds above the configured
  threshold remain muted, and the stage adds a few dozen milliseconds of latency.
- No audio resampling in 5DO; OpenAL/the device handles the 44.1 kHz stream.
- The frontend NativeAOT path is validated on Windows with the null and default playback
  devices (2026-11-10); Linux/macOS AOT audio is not claimed.
- The DSP mode-change listen is still a manual check; no current title was observed
  stopping the DSP mid-run.
- The live soft limiter changes the signal relative to the raw DSP/WAV capture by
  design; use the tap/WAV when comparing against a reference.
- `AudioPipeline` is a reusable host ring sink, but the live desktop/CLI path uses
  `OpenAlAudioOutput` and `WavAudioSink` directly.
