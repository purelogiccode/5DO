# 5DO 1.26.0

**Released:** 2026-12-18

5DO 1.26.0 is the netplay, homebrew-debugging, GPU-recording, and TAS-quality release on
top of 1.25.1. It adds four-player netplay with read-only spectator slots and encrypted
transport, an opt-in ARM60 GDB remote stub, Windows Direct3D 11 GPU zero-copy MP4
recording through Media Foundation hardware encoders, and hardened TAS movie editing,
verification, and desktop playback. Save-state formats and the recorded compatibility
baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.26.0-win-x64-setup.exe` (installer) or `5do-1.26.0-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.26.0-win-arm64-setup.exe` (installer) or `5do-1.26.0-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.26.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.26.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.26.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.26.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.26.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.26.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.26.0).

## Highlights

- **Four-player netplay, read-only spectators, and encrypted transport (`UX-66`,
  `UX-69`).** Lockstep supports 2-4 players with a host-relayed star, per-player input
  delays, PBUS controller slot assignment, read-only spectators that receive the same
  input stream without sending input, and host-state re-sync on reconnect. Lobby protocol
  v2 adds player slots 0-3, spectator slots 128-129, host-star rendezvous/relay routing,
  HMAC-signed/replay-protected UDP control datagrams, and one-time challenge-response TCP
  relay authentication so bearer tokens never cross the relay. Control/state/game/chat
  traffic is encrypted end-to-end with ephemeral P-256 ECDH, HKDF, and AES-256-GCM,
  authenticated by the TLS-issued room secret in lobby sessions or an optional
  `--netkey <64-hex>` 256-bit pre-shared key for direct-IP sessions. Lobby HTTP/WebSocket
  clients require HTTPS/WSS and refuse insecure redirects unless
  `--allow-insecure-lobby` is explicit; `--plaintext-lan` is the explicit encryption
  opt-out. CLI adds `--players 2-4`, `--spectators 0-2`, `--spectator`, `--netkey`,
  `--allow-insecure-lobby`, and `--plaintext-lan`. The desktop Netplay dialog remains
  the two-player default path.
- **ARM60 GDB remote stub (`UX-68`).** `5do run --gdb <port>` and **Settings >
  Automation > Enable local GDB stub (ARM60)** host an opt-in loopback-only GDB Remote
  Serial Protocol server for `gdb-multiarch`: `r0`-`r15` and `cpsr` registers, CPU-visible
  memory read/write, execution breakpoints, single-step/continue, Ctrl-C interrupt,
  detach, stop replies, and an `org.gnu.gdb.arm.core` target description for the
  big-endian ARM60. While attached, the frame loop uses the interpreter path and disables
  run-ahead so JIT blocks cannot skip breakpoints. Settings schema 17 adds
  `GdbStubEnabled` and `GdbStubPort` (default 1234).
- **GPU zero-copy hardware-encoder recording (`VID-23`).** Windows Direct3D 11 MP4
  recording gains an opt-in GPU backend (`--record-backend gpu`; **Settings > Video >
  Recording > MP4 backend**; settings schema 18 `Mp4Backend`).
  `Direct3D11GpuMp4Encoder` renders the VDL frame to an offscreen D3D11 texture and
  submits DXGI surface samples through a bounded six-slot ring and worker thread to a
  Media Foundation hardware H.264 encoder MFT (NVENC/QSV/AMF selected by the active
  adapter and requested vendor), with no per-frame CPU BGRA assembly or raw-video pipe.
  The CPU FFmpeg path remains the default and automatic fallback for software codecs,
  unavailable/mismatched encoders, or non-Windows hosts; FFmpeg is still used for AAC
  muxing. Per-recording submit/encode/drop/queue statistics appear in desktop logs/status
  and CLI text/JSON.
- **TAS movie editing and verification hardening (`UX-50` quality pass).** Movie and
  timeline edits preserve raw PBUS packet layouts, including Opera chain records for
  mice, lightguns, flightsticks, and Orbatak devices, while rejecting non-empty edits to
  slots that have no controller record. Pointer-device timeline entries are rejected
  explicitly. Desktop movie playback loads completion evidence at the exact recorded
  frame boundary, verifies the final frame hash/PC/state hash, warns on a missing movie
  completion record, and surfaces disc/BIOS mismatches.
- **Reconnect and netplay accounting fixes (`NET-02`).** Join frame accounting now
  rebases onto the authoritative host state frame after a mid-session reconnect instead
  of adding pre-reconnect executed frames. Multi-player chat is re-sequenced by the host
  so leaf chat lines no longer collide with host sequence numbers, spectators ignore
  malformed traffic without failing players, and unauthenticated lobby punch datagrams
  can no longer create or replace rendezvous-assigned peer endpoints. Control-channel
  handshakes and state exchange are bounded by the reconnect timeout.
- **Handled fallback logging.** Expected fallback/environmental conditions across NVRAM,
  RetroAchievements, donations, audio, rendering, IPC, settings, recording, export, and
  CLI paths now log with `WithoutBugReport()` so they remain visible locally without
  filing defect reports.

## Compatibility

No save-state format changed. The recorded 414-title unique baseline, the 50/50
differential panel, and the 375/378 beyond-title result are carried forward from
v1.25.1. Network protocol v2 is required for multi-player and spectator lobby sessions;
two-player direct and lobby sessions keep the existing flow.

## Validation

- Full Debug suite: **3,460/3,460**.
- `dotnet build 5DO.sln -c Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Desktop `--smoke-test` passes.
- CI and the tag release workflow results, checksums, and published asset checks are
  recorded in [Status.md](Status.md) and [Compatibility.md](Compatibility.md).

## Known issues

See [KnownIssues.md](KnownIssues.md). The desktop lobby UI remains the two-player
default; three/four-player and read-only spectator sessions are exposed through the CLI
and protocol core. Windows setup installers remain unsigned until `UX-16` signing is
available. GPU MP4 recording is Windows-only and still requires FFmpeg for AAC muxing;
OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work.
