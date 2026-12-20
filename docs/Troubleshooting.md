# Troubleshooting

This is the symptom-driven guide. For tool details, see [`Diagnostics.md`](Diagnostics.md);
for every CLI option, see [`CliReference.md`](CliReference.md). Current known limitations
are in [`KnownIssues.md`](KnownIssues.md).

---

## 0. First response

1. **Check the version.** `5do --version` or **Help > About**. This documentation
   describes the `1.0.0` documented-compatibility release.
2. **Run `5do-cli doctor`.** It reports the session type, data-folder access, native
   libraries, input devices, optical drives, and BIOS discovery in one read-only pass.
   Paste the text output (or `doctor --json`) into an issue; `doctor --strict` returns 1
   on a warning for scripts.
3. **Check the Logs.** The desktop **Logs** dock and **Log Viewer** show renderer
   initialization/fallback, BIOS/disc loads, save/load, screenshots, input changes, and
   faults.
4. **Reproduce with `--json`.** A CLI run gives machine-readable state (`pc`, `frameHash`,
   `cdStatus`, `cdPoll`, DSP fields, warnings) without guessing.
5. **Try a minimal case.** BIOS-only boot, then BIOS+disc, then a state load. This
   separates BIOS, disc, and state problems.
6. **Check the known issues.** The five showcase titles have documented per-title
   limitations; do not assume every behavior is a regression.

---

## 1. The app does not start

| Symptom | Cause / action |
|---|---|
| Nothing happens / console closes | Launch from a terminal to see the error: `dotnet run --project src/FiveDo.Frontend.Avalonia`. |
| `You must install .NET` | This bundle embeds the .NET 11 runtime; an older or partial bundle does not. Re-download the current release and extract it completely. |
| `Dll was not found` / `SkiaSharp.SKImageInfo` type initializer crash | The native libraries are missing beside the apphost. Extract the ZIP/DMG/tarball as a whole; do not run the executable from inside the archive or copy it out alone. The frontend checks `libSkiaSharp`/`libHarfBuzzSharp` before starting and shows the missing names. |
| `--gl-backend does not recognize ...` | Use `auto`, `wgl`, `angle`, or `software`. |
| Crash before the window appears | Rename `settings.json` (see [`Configuration.md`](Configuration.md)); a malformed file normally falls back to defaults and is backed up. A read-only or cloud-synced data folder no longer crashes the shell; it logs the failure and continues. A bad custom path can still fail. |
| Settings changes are not saved | The data folder is read-only, held by a sync client, or the file is locked. Check the log for "could not be written", make the folder available offline, clear the read-only attribute, or point `FIVEDO_DATA_DIR` at a local folder. |
| Crash on close | Known Silk.NET/Avalonia shutdown ordering issue; the shell intentionally does not dispose the GL surface during close. If it persists, capture the stack trace. |
| Missing `OpenAL32.dll` | Rebuild so `Directory.Build.targets` copies OpenAL Soft, or place the package's `soft_oal.dll` beside the executable as `OpenAL32.dll`. 1.10.2 bundles contain both names; if an older bundle has only `soft_oal.dll`, copy it to `OpenAL32.dll`. |
| `Could not load from any of the possible library names` / audio silently disabled | The bundled OpenAL Soft DLL cannot load its MSVC runtime. Current Windows bundles ship `vcruntime140.dll` and `msvcp140.dll` (plus `vcruntime140_1.dll` on x64) beside the apphosts, so re-extract the complete current ZIP. For 1.13.x or older bundles, install the Visual C++ 2015-2022 redistributable matching the architecture (`vc_redist.x64.exe` or `vc_redist.arm64.exe`). |
| `OpenAL audio output could not be created` / *The OpenAL context could not be made current* | 1.9.x and 1.10.0/1.10.1 Windows bundles shipped only `soft_oal.dll`, so Silk.NET could load a system OpenAL build instead. Copy `soft_oal.dll` to `OpenAL32.dll` beside `FiveDo.exe` and `FiveDo.Cli.exe`, then restart. The startup failure is now logged at Debug with the ALC error and is not submitted as a bug report. |

---

## 2. BIOS problems

| Symptom | Cause / action |
|---|---|
| "Load a BIOS first" | Open a BIOS before Play. |
| "No usable BIOS was configured or selected" | Choose a BIOS before opening a disc. The desktop asks for one when needed; use **File > Open BIOS**, or set a BIOS folder in **Settings > Paths**. |
| `BIOS1 must be exactly 1048576 bytes` | The file is not a 1 MB 3DO BIOS. Check the size; do not truncate/pad unless you know the image is valid. |
| `bios info` shows an unexpected MD5 | Verify the dump. The MD5 is the identity used in save states. |
| Game hangs at boot | Try a known-good BIOS (for example `panafz1.bin`). Check the game's required BIOS/region. |
| Anvil detection | `bios info` reports `anvil`/`anvilKind`; the core applies the Anvil workaround automatically. |
| Unsigned, homebrew, or arcade disc is rejected | Enable **Settings > Paths > Allow unsigned discs** or add `--allow-unsigned-discs` to `run`/`trace`. 5DO prefers a known No-RSA BIOS and otherwise patches a compatible retail 1 MB image in memory. |
| `Unsigned-disc support is enabled, but the RSA check patch site was not found` | The selected image is neither a recognized No-RSA image nor a compatible retail layout. Use a known No-RSA BIOS or a standard 1 MB Panasonic/GoldStar/Sanyo image. The BIOS file is never modified. |
| BIOS2 | The desktop opens one BIOS; the CLI `BiosImage.Load` supports BIOS2 only through the API, not a CLI option in this release. |

BIOS ROMs are not included. Use a legally obtained image.

---

## 3. Disc problems

| Symptom | Cause / action |
|---|---|
| `Disc image ... does not exist` | Check the path; quote spaces. |
| `Cannot determine the disc image format` | Use ISO (2048-byte sectors), BIN (2352), CUE+BIN (single data track), or CHD (CD image). |
| `BIN file has neither a CD sync header nor 2048-byte sectors` | The BIN is not a raw 2352-byte CD image or a 2048-byte ISO. Convert/extract correctly. |
| `CHD is not a CD image` | 3DO software is CD-ROM; DVD/HDD/raw CHDs are rejected. |
| `CHD has no data track` | Audio-only CHD; 5DO needs a data track. |
| CUE fails | Only the first data track is used; multi-file/multi-track CUEs may not match. Try extracting the data track to ISO/CHD. |
| Wrong game title/ID | Check `info game.chd --json`; the ID is the MD5 of the first two sectors. A modified/patched disc has a different ID and may not match the database. |
| `fs` fails | The image is not a 3DO Opera volume, or its volume/directory records are malformed. Try `info` and `disc dump` to inspect the container. |
| `disc tracks` fails | The image is not ISO/BIN/CUE/CHD/CDI/NRG or its track table is malformed. |

Disc images are not included.

---

## 4. Boot or gameplay hangs

| Symptom | Cause / action |
|---|---|
| BIOS splash but no shell | Wait longer; the Portfolio idle loop can look static. Check `--progress`/`--json` `pc`. |
| Black screen after boot | Capture `--frame-out`; if the CPU frame is black too, inspect CEL/RAM; if only the window is black, check the GL backend/fallback. |
| Stuck on loading/race screen | Run with `--progress 1000`, `--cd-trace`, and `--json`; check `cdStatus`/`cdPoll`. The old READ_ID-only wait signature is `0xE1`/`0x0C`. |
| Static READ_ID wait | The CD media-access pulse should advance it; if not, record the trace and frame count. |
| Game-specific regression | Check [`KnownIssues.md`](KnownIssues.md) and [`Compatibility.md`](Compatibility.md) for the title. |
| Wrong fix mode | Try `--no-game-fixes` or `--fix-mode 0x...`; see [`Compatibility.md`](Compatibility.md) section 5. |
| High-res mode breaks a game | `--high-res` is opt-in; 320x240 titles must not be upscaled. Disable it. |
| State load diverges | See section 9. |

Useful commands:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 100000 --progress 1000 --cd-trace artifacts/cd.txt --json > artifacts/run.json

dotnet run --project src/FiveDo.Cli -- trace game.chd --bios panafz1.bin `
  --frames 40000 --trace-frames 2 --stop-cd 0x83 --count 200000 `
  --out artifacts/trace.txt --dump-ram artifacts/ram.bin
```

---

## 5. Video / OpenGL problems

| Symptom | Cause / action |
|---|---|
| "OpenGL unavailable" / CPU fallback | Update the GPU driver; check Logs for the exact init error. The CPU fallback still runs. |
| `Unable to configure OpenGL FBO` | The driver could not allocate the composition framebuffer. After repeated failures 5DO detaches the GL surface and uses the CPU presenter; update the driver or select Direct3D 11/software in Settings. |
| Black window but audio runs | Try `--gl-backend software`; if the CPU frame is visible, the GL path is at fault. Run the GPU probe parity capture. |
| Black screenshots | Fixed in the 2026-10-28 pass (float uniform casts). Update; if it persists, use `--gl-backend software` and compare. |
| Flicker/tearing | Try `Vsync` in Settings; the Avalonia compositor may pace independently. Use `--gl-probe-vsync` to check the platform result. |
| xBR/HQx slow at 4K | Use SharpBilinear/Accurate or lower output resolution. xBR and HQx run GPU passes over the GPU-expanded frame; HQx 3x/4x allocate the largest intermediate targets. |
| FSR looks soft/sharp | Adjust Settings > Video > FSR sharpness. 1.0 is maximum sharpening; 0 is soft. |
| CRT too dark/glowy | Adjust Bloom; scanline strength is a renderer default (0.25) not exposed in Settings. |
| Wrong aspect/stretch | Settings > Video > Aspect/Integer scaling. `Stretch` fills the window; `Integer` and the 4:3, 5:4, 16:9, 16:10, and 21:9 presets letterbox or pillarbox. |
| High-res mode shows a 640x480 game stretched | Hi-Res is opt-in; it is for 640x480 titles. Disable it for 320x240 games. |
| Linux/macOS GL launch fails | Desktop GL launch validation is incomplete for those platforms in this release; try `software` or a different driver/context. |

GPU probe:

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --gl-probe artifacts/gl-probe/check.json `
  --gl-probe-size 320x240 --gl-probe-filter accurate --gl-probe-offscreen `
  --gl-probe-capture artifacts/gl-probe/check.png
```

If `Parity.Matches` is false, the GPU palette path and CPU oracle disagree; record the
report and backend.

---

## 6. Audio problems

| Symptom | Cause / action |
|---|---|
| No sound at all | Check Settings > Audio (enabled/volume), OS output device, and Logs/OSD. If no OpenAL device is found, the app logs a waiting notice and starts when one appears; a fallback notice means the configured device is unavailable and the default device is in use. |
| `OpenAL audio output could not be created` | The app-local OpenAL runtime could not open a context; the Debug log records the failing path (`ALC_EXT_thread_local_context` or `alcMakeContextCurrent`) and the ALC error. On 1.9.x or 1.10.0/1.10.1 Windows bundles, first copy `soft_oal.dll` to `OpenAL32.dll` beside the executables. |
| Test tone fails | No playback endpoint; use `ALSOFT_DRIVERS=null` for tests or configure a device. |
| Constant crackle | Update to the 2026-10-28+ build (free-buffer pool fix). Capture `FIVEDO_AUDIO_TAP` and compare tap vs loopback. |
| Crackle only on Bluetooth | Tap is clean but loopback is not; the link/codec is the issue. |
| Pitch too high / 600 frames = 10.07 s | Old 8.24 DSP clock; current builds produce 10.000 s. |
| Audio drifts/stutters | Check dropped/underrun counters; reduce UI load; the frontend ring is 8192 frames. |
| High latency | The frontend uses a 3072-frame prefill (~70 ms) plus queued buffers (~113 ms steady state). Lower the audio buffer or use a negative `AudioSyncMilliseconds` only if you accept underruns; enable 1-frame run-ahead if the title has CPU headroom. Frame delay above 0 intentionally adds latency. |
| Title-specific audio/video offset | Set a per-game **Audio playback sync (ms)** in **Disc > Per-Game Settings...** (or `--audio-sync` with `5do settings game set`). Positive delays audio; negative advances it. |
| CLI live audio is a short burst | Add `--realtime`. |
| WAV silent | `--audio null` discards; use `--audio wav --wav-out <path>`. |
| WAV click at state load | WAV capture spans resets/loads by design; split the capture. |
| Frontend AOT audio is not validated | Use the trimmed IL build for audio testing; CLI AOT live OpenAL is validated. |

Audio analysis:

```powershell
dotnet run --project src/FiveDo.Cli -- audio analyze artifacts/capture.wav --json
```

See [`Audio.md`](Audio.md) for metric definitions and the tap workflow.

---

## 7. Input problems

| Symptom | Cause / action |
|---|---|
| Keyboard does nothing | Click the game view to focus it; the Library view and TextBox focus deliberately swallow game keys. |
| Wrong buttons | Check **Input Bindings**; the defaults are arrows, Z=A, X=B, C=C, A=L, S=R, Enter=P, Backspace=X. |
| Gamepad not detected (Windows) | Use XInput-compatible controller; check **About** for the connected count. |
| Gamepad not detected (Linux) | Check `input` group membership and `/dev/input/event*` permissions. |
| Gamepad not detected (macOS) | Grant Input Monitoring permission to 5DO; only Generic Desktop joystick/gamepad HID devices are matched. |
| Gamepad not detected (Linux) | Ensure the user is in the `input` group and `/dev/input/event*` is readable. |
| Gamepad not detected (macOS) | No platform backend yet; use a keyboard. |
| Game waits at "Press P to start" | The prompt means the 3DO **P** button, not the keyboard P key. Press **Enter** (default 3DO P binding), then **Z** for 3DO A. The keyboard **P** is the emulator Pause hotkey; see [Controls](UserGuide.md#controls). |
| Super Street Fighter II Turbo/X ignores P at the title/menu | These titles use the 3DO **X** button (**Backspace** by default, or gamepad **Select**) to bypass the demo and confirm menu selections; **P** pauses during a match. |
| Analog stick does nothing | Left-stick directions fall back to D-pad bindings; explicit stick bindings win. Triggers fall back to shoulders. |
| Two gamepads share one mapping | Open **Input Bindings > Gamepad**, pick the device in the **Device** selector, assign its player, and edit or use **Detect and map...**. Remove a device profile to return it to global bindings. |
| Hotkeys F5/F8/F6/F7/F9/F12/F10 do nothing | The shell dispatches the bindings in the input profile; check **Input Bindings** for a custom map, and make sure the game view has focus. The Library view and TextBox focus deliberately swallow game keys. |
| Scripted input seems offset after a state load | Scripts are absolute by default; add `--script-base state` to shift by the loaded frame count. |
| Autopilot won't combine with a script | `--autopilot road` and `--input-script` are mutually exclusive. |

---

## 8. Library problems

| Symptom | Cause / action |
|---|---|
| "No games found" | Add a folder containing `.iso`, `.bin`, `.cue`, `.chd`, `.cdi`, or `.nrg`; scanning is recursive to depth 4. |
| Game shown as Unknown | The 4DO database does not recognize the ID; the file still boots. |
| Cover art missing | Put a sibling image with the same base name: `game.png`, `.jpg`, `.jpeg`, or `.webp`. |
| Duplicate entries | A CUE and its BIN may both be scanned; use the CUE or remove the duplicate. |
| Wrong title | Check `info <disc> --json`; the database is keyed by the two-sector MD5. |
| Library slow | Large folders/CHDs are scanned on a background task; narrow the folders or use list mode. |
| `Not a valid Win32 FileTime` | A removable or network volume reported a timestamp outside the `DateTime` range. Fixed in Unreleased: the disc stays listed and is cached with an unknown stamp. |

---

## 9. Save-state problems

| Symptom | Cause / action |
|---|---|
| Save is slow / disk fills | Large sections are Brotli-compressed; a typical state is 0.6-2.0 MB on disk (the uncompressed payload is ~10 MB for the stock layout: live RAM/VRAM range + 2 MB ROM + VDL frame + devices; the largest layout is ~26 MB). Version-1 states are ~25 MB each. Ten compressed slots use a few MB; the 100-slot maximum stays well under 1 GB. |
| `invalid magic value` | Not a `.tdos`, or corrupted/truncated. |
| `failed its CRC check` | Corruption/partial copy; restore from backup. |
| `missing sections` | Truncated/incomplete state. |
| BIOS hash warning | The loaded BIOS differs from the one used to write the state; the load continues but may diverge. |
| Different disc accepted | Desktop slots are per game and reject a state whose header belongs to another game. Raw `--state-in`/manual state imports still record a disc-hash warning and load; verify the state's game ID. |
| State loads but audio glitches | Live audio is reset on load; the DSP resumes. A WAV may span both timelines. |
| Thumbnail missing | Optional; the state is still valid. |
| Metadata missing | The sidecar is optional; the header has game ID/frame count. |
| `state inspect` fails | It validates every section CRC; `state slots` uses a faster header-only path. |

See [`SaveStates.md`](SaveStates.md).

---

## 10. Screenshot problems

| Symptom | Cause / action |
|---|---|
| Screenshot is black | Update to the float-uniform fix; try `software` backend. |
| Screenshot is the CPU image, not the filter | GL was unavailable or readback failed; Logs show the fallback. |
| Native screenshot missing | Enable Settings > Video > "Also save the native CPU frame". |
| Wrong directory | Settings > Paths; empty means Pictures. |
| Filename collisions | Names include a timestamp and frame count; two captures in the same second/frame can collide. |

---

## 11. CLI problems

| Symptom | Cause / action |
|---|---|
| `run needs --bios ... unless --state-in` | Supply `--bios` or load a state. |
| `--script-base state requires --state-in` | Add `--state-in` or use `absolute`. |
| `--autopilot` + `--input-script` error | They are mutually exclusive. |
| `fs`/`disc tracks` fails on ISO/BIN | The image may not contain a valid 3DO volume/track table; check `info` and `disc dump`. |
| `state inspect` JSON is PascalCase | Historical contract; other CLI JSON is camelCase. |
| Address options behave oddly | `--watch-start`, `--watch-end`, `--stop-pc`, `--stop-cd`, `--dump-ram-offset`, `--base` are hex even without `0x`. |
| `--capture-dir` writes nothing | Add `--capture-every N` (>0). |
| `--audio openal` warns and is silent | No device; the run continues. |
| Unknown command exit 2 | Check the command name; `--help` lists commands. |

---

## 12. Performance problems

| Symptom | Cause / action |
|---|---|
| Benchmark gate fails | Run on a quiet machine; check p99 vs mean; use `--baseline` for same-machine comparison. |
| 4K stutters | Use SharpBilinear/Accurate; xBR/HQx/FSR cost more. Check GPU probe percentiles. |
| CPU fallback is slow | Expected; it is not a 4K60 path. Use a GL/GLES context. |
| High-res mode is slow | 640x480 increases CEL/VDLP/SPORT work; disable it for 320x240 titles. |
| Gameplay is slow when started from the IDE | Debug builds optimize the core projects by default (`-p:FiveDoOptimizeDebug=false` opts out). If Visual Studio's debugger suppresses JIT optimization on module load, use Start Without Debugging or disable that debugger option. Check the actual build: a Debug run with optimization disabled measured ~25 ms/frame on the Road Rash race. |
| Frame pacing oscillates | Check audio samples/frame; the pacer clamps 50-70 fps and falls back to 60 Hz. |
| Auto frame skip does not raise the presented rate | Auto is presentation-only. If the emulated CPU/CEL/DSP is the bottleneck, reducing filter cost or output resolution will not help either; use a Release/optimized build and check the benchmark core time. Fixed frame-skip modes are available when the GPU/presenter is the bottleneck. |
| Memory grows | Check for per-frame allocations with the benchmark/probe; steady state should be 0 bytes/frame. |
| A game behaves differently with `--swi-hle` | HLE is an opt-in performance mode; it skips the guest math handler's cycles and register clobbers. Disable it or use a per-game profile. `--swi-comments` shows which SWIs the title calls. |

---

## 13. Build/test problems

| Symptom | Cause / action |
|---|---|
| `NETSDK1045` | Install .NET 11 SDK 11.0.100 (the version pinned by `global.json`). |
| Restore fails | Check NuGet connectivity/proxy; run `dotnet restore 5DO.sln`. |
| Warnings are errors | The build uses `TreatWarningsAsErrors`; fix the warning or suppress with justification. |
| GPU test fails headless | `FIVEDO_GPU_TESTS` is opt-in; do not set it without a desktop GL/ANGLE context. |
| Audio test fails headless | Set `ALSOFT_DRIVERS=null` or skip `FIVEDO_AUDIO_TESTS`. |
| Frontend smoke times out | It needs a desktop window station; run interactively. |
| `dotnet format` fails | Run `dotnet format 5DO.sln`, then rebuild/test. |
| OpenAL native missing | Rebuild; check `OpenAL32.dll` beside the executable on Windows. |
| CHD test fails | CHDSharp only reads valid MAME CD CHDs. |

See [`BuildAndTest.md`](BuildAndTest.md).

---

## 14. What to include in a bug report

- 5DO version/commit (`--version`, `git rev-parse --short HEAD`).
- OS, CPU/GPU, driver version, audio device.
- Exact command line and working directory.
- BIOS/disc hashes (`bios info`, `info --json`), not the files.
- Frame count, `run --json`, `state inspect --json` (if a state is involved).
- Relevant Logs lines.
- For audio: `tap.wav`/`tap.csv` (or a short WAV capture) and `audio analyze --json`.
- For video: `--gl-probe` JSON, backend, and a CPU/GPU capture pair.
- For performance: benchmark JSON, baseline, and whether the machine was idle.
- For hangs: `--progress`, `--cd-trace`, `trace` ring, and RAM dump around the PC.
- Whether the issue reproduces from a clean BIOS/disc/state.

Do **not** attach BIOS ROMs, game images, or extracted copyrighted assets.

---

## 15. Legal / distribution

- 5DO is distributed under the FreeDO modified GNU LGPL; see [`LICENSE`](https://github.com/purelogiccode/5DO/blob/master/LICENSE).
  FreeDO/4DO are not standard OSI-licensed, and the modified LGPL includes a
  non-commercial restriction. 5DO is **donationware** (non-commercial,
  source-available; voluntary donations only). Read [`Licensing.md`](Licensing.md) and
  [`THIRD-PARTY-NOTICES.md`](https://github.com/purelogiccode/5DO/blob/master/THIRD-PARTY-NOTICES.md) before distributing builds.
- The bundled OpenAL Soft 1.23.1 runtime adds an LGPL-2.0-or-later binary distribution
  obligation; the release legal review is still pending.
- "3DO", "Panasonic", and "GoldStar" are trademarks of their respective owners. This
  project is not affiliated with or endorsed by them.
