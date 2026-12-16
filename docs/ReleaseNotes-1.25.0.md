# 5DO 1.25.0

**Released:** 2026-12-15

5DO 1.25.0 adds stable per-device controller mapping with a guided Detect and map
wizard, live OpenAL endpoint hot-plug and Bluetooth reconnect recovery, curated per-game
compatibility recommendations, an arbitrary-CEL performance fast path, and older-Windows
Direct3D 11 shader compatibility. Deterministic emulation, save states, and frame/audio
hashes stay unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.25.0-win-x64.zip` |
| Windows on ARM | `5do-1.25.0-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.25.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.25.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.25.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.25.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.25.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.25.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.25.0).

## Highlights

- **Per-device controller mapping.** The Input Bindings Gamepad tab adds a Device
  selector, assigned player port, per-device binding overrides, **Detect and map...**
  with Skip/cancel, and Remove profile. Stable backend-scoped device IDs preserve each
  pad's port and mapping across hot-plug order changes; unassigned pads keep the global
  player bindings, and device profiles round-trip through named, exported, and per-game
  input profiles. Settings schema 16 migrates older files with an empty device map.
- **Live audio endpoint recovery.** Default endpoint changes, Bluetooth reconnects, and
  device loss recover in place without restarting the game, resetting emulation, or
  changing hashes, save states, or recordings. Missing endpoints wait and start when they
  appear; explicit device selections fall back to the system default with an OSD/log
  notice and return when available. Windows x64 hardware validation moved live audio
  between Bluetooth headphones and NVIDIA HDMI with zero drops/underruns and recovered an
  audio-service disconnect in about 0.54 s.
- **Curated compatibility recommendations.** AutoBahn Tokio (retail and demo) receives
  ARM60 datasheet + CEL Opera busy timing, and The Eye of Typhoon variants receive a
  4-pixel left/right/bottom overscan crop. They apply automatically with automatic game fixes
  when no per-game profile exists, cold starts retune after the disc game ID is known,
  and high-resolution presentation scales the crop correctly.
- **CEL performance.** Minified arbitrary CELs predecode raw texels once and skip
  degenerate subpixel quads without per-CEL temporary allocation. The AutoBahn Tokio
  160-frame headless segment drops from ~7.40 s to ~6.05-6.35 s and the desktop attract
  scene rises from ~15-20 fps to ~23-26 fps, with frame hashes unchanged.
- **Compatibility and hardening.** Direct3D 11 pixel shaders use explicit-LOD
  `SampleLevel(..., 0.0)` for older Windows D3DCompiler builds; handled Direct3D
  fallback and disc-read errors no longer file bug reports; repeated same-frame
  screenshots use unique millisecond-plus-suffix names; and the ODE virtual-disc
  homebrew browse/launch acceptance (`SYS-31`) is complete.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50 differential
oracle panel, and the 375/378 beyond-title playability result are unchanged.

## Validation

- Full Debug suite: **3,372/3,372**.
- `dotnet build 5DO.sln -c Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict`: success.
- Desktop `--smoke-test` and bundle validation are recorded in [Status.md](Status.md) and
  [Compatibility.md](Compatibility.md).
- Windows x64 live audio validation: default endpoint switches between JBL DUET NC
  Bluetooth headphones and NVIDIA HDMI (0 dropped samples, 0 underruns), an audio-service
  disconnect recovered in ~0.54 s, and a mid-run CLI test matched null-audio frame hash
  `0x4368642D`, PC `0x000B9E24`, and audio hash `0xE8041A58`.
- CI and the tag release workflow results are recorded in [Status.md](Status.md).

## Known issues

The 1.24.0 known issues remain; see [KnownIssues.md](KnownIssues.md). Automatic updates
are unsigned until `UX-16` signing is available. Linux/macOS live default-endpoint
hardware switching was not run in the Windows validation pass; physical two-pad
per-device mapping hardware acceptance also remains unrecorded.
