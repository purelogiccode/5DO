# 5DO 1.23.0

**Released:** 2026-12-12

5DO 1.23.0 adds in-memory runtime game patches, configurable MP4/GIF recording, private
per-game notes, an opt-in local IPC control socket, and CEL profiling with a documented
GPU CEL deferral. It also includes the post-1.22.0 library, input, netplay, and
presentation work. Emulation behavior and deterministic frame hashes are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.23.0-win-x64.zip` |
| Windows on ARM | `5do-1.23.0-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.23.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.23.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.23.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.23.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.23.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.23.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.23.0).

## Highlights

- **Runtime game patches.** **File > Game Patches...** imports IPS, BPS, and xdelta3 files
  into `patches/<gameId>.json` (plus `global.json`) and applies them in memory at boot
  through a sparse overlay. The clean ISO/IMG is never modified. Entries support groups,
  authors, notes, ordering, SHA-256 verification, and source/target chain checks. The
  library and Game Details show a **Patched** state. The CLI adds `patch
  list|enable|disable|remove|import|inspect|scan|verify` and repeatable `run --patch`.
  Save-state format v4 and movie headers record the stable patch-set hash, which is part
  of the netplay content fingerprint; a mismatch warns on load, fails movie verification,
  and rejects netplay. RetroAchievements hardcore is suspended for patched sessions.
  Runtime sources currently require a single-track ISO/IMG.
- **Recording settings.** Settings > Video > Recording chooses the MP4 encoder (Auto,
  libx264, NVENC, Quick Sync, AMF, VideoToolbox, MPEG-4), an optional average bitrate, the
  output size (native, 640x480, 960x720, or 1440x1080), and the capture frame rate (source
  or 10-60 fps), plus the GIF frame rate. Encoder selection reads FFmpeg's capability list
  and rejects a missing explicit codec with `RecordingCodecUnavailableException`. Settings
  persist in schema 14, and `5do run` adds `--record-codec`, `--record-bitrate`,
  `--record-resolution`, `--record-mp4-fps`, and `--record-gif-fps`.
- **Private per-game notes.** Game Details and Game Metadata store a trimmed private note
  in `library-state.json` version 3, with an in-place upgrade from versions 1 and 2. Notes
  appear in the library tooltip, are matched by library search, and are editable with
  `5do library note --set/--clear/--query`. Provider/offline metadata and user notes stay
  separate.
- **Local IPC control socket.** An opt-in named-pipe/Unix-socket server lets Stream Deck,
  OBS, and scripts query status, game, frame, fps, and paused state, and control
  start/stop/pause/resume, save/load slots, screenshots, cheat toggles, and patch toggles.
  Requests use newline-delimited JSON and a 256-bit token in `ipc/control.token`; there is
  no TCP listener. **Settings > Automation** enables the socket and rotates the token, and
  `5do ipc` adds the client plus `info`, `token`, and `call`.
- **CEL profiling and the GPU CEL deferral.** `run --cel-profile` reports CEL command
  counts and rasterizer time in text or JSON. The `VID-21` probe measured a title-dependent
  0.25-34% CPU CEL share (Road Rash gameplay is the high case) and deferred full GPU CEL
  rasterization for the current architecture; the software rasterizer remains the accuracy
  oracle. See `docs/GpuCelFeasibility.md`.
- **Library, input, and netplay work.** Completion tracking and the Continue shelf,
  compatibility badges/filter/sort, true-2x production completeness, turbo/autofire and
  macros, the ODE virtual-disc desktop root, xdelta3/VCDIFF and CHD disc patches, the
  memory viewer and frame-time overlay, pitch-preserving time stretch, netplay chat/delay
  hardening, Flatpak repository/sandbox diagnostics, and the theme-switch fix are included.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50 differential
oracle panel, and the 375/378 beyond-title playability result are unchanged. The 600-frame
Wolfenstein 3D reference remains hash `0x110E7DC5` at PC `0x00059960`.

## Validation

- Full Debug and Release suites: **3,247/3,247**.
- `dotnet build 5DO.sln -c Debug`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict`: success.
- Desktop `--smoke-test`: `FRONTEND SMOKE OK 1.23.0` on Windows x64 and under Xvfb on
  Linux x64.
- CLI: `--version`, `selftest --json` (15/15), `bios info`, `info`, and a 600-frame
  Wolfenstein 3D run reproduce hash `0x110E7DC5` at PC `0x00059960`.
- Local win-x64, linux-x64, and linux-arm64 bundles build; the win-x64 bundle repeats the
  CLI and frontend checks and the bundled IPC patch toggle. Windows arm64 and macOS arm64
  bundles are built by the release workflow.
- The tag workflow <https://github.com/purelogiccode/5DO/actions/runs/49046736995>
  published 17 assets. The five `SHA256SUMS.txt` bundle entries and all eight
  `SHA256SUMS-linux.txt` entries verify with 0 mismatches; the published win-x64 bundle
  reports 1.23.0, passes `selftest` 15/15, writes `FRONTEND SMOKE OK 1.23.0`, and
  reproduces hash `0x110E7DC5` at PC `0x00059960`. The win-arm64 PE apphosts and native
  libraries are ARM64.

## Known issues

The 1.22.0 known issues remain; see [KnownIssues.md](KnownIssues.md). Runtime patches
currently require a single-track 2048-byte ISO/IMG; BIN/CUE, CHD, CDI, NRG, MDS, and CCD
sources boot unpatched with a warning. The first-ever library scan still has to inspect
every image because no cache exists yet. The release remains a documented-compatibility
release: full compatibility, high-resolution visual review, and the deferred 1,371-image
soak tier are post-1.0 work.
