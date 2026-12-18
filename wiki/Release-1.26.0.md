# 5DO 1.26.0

**Released:** 2026-12-18

5DO 1.26.0 is the netplay, debugging, GPU-recording, and TAS-quality release on top of
1.25.1. It adds four-player netplay with read-only spectators and encrypted transport,
an opt-in ARM60 GDB remote stub, Windows Direct3D 11 GPU zero-copy MP4 recording through
Media Foundation hardware encoders, and hardened TAS movie editing, verification, and
desktop playback. Save-state formats and the recorded compatibility baselines are
unchanged.

Download from [GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.26.0).

## Download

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
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the release page.

## Highlights

- **Four-player netplay, spectators, and encryption.** The CLI and protocol v2 support
  2-4 players plus up to two read-only spectator slots through lobby rooms, with
  per-player input delays, PBUS slot assignment, host-state re-sync on reconnect,
  signed/replay-protected UDP rendezvous and relay control, one-time challenge-response
  TCP relay authentication, and end-to-end ECDH + AES-256-GCM encryption authenticated
  by the lobby room secret. Direct-IP sessions support `--netkey` or the explicit
  `--plaintext-lan` opt-out. The desktop Netplay dialog keeps the two-player default path.
- **ARM60 GDB remote stub.** `5do run --gdb <port>` and Settings > Automation open a
  loopback `gdb-multiarch` server with ARM60 registers, memory, breakpoints, stepping,
  interrupt, and detach; the interpreter path is used while attached so JIT blocks
  cannot skip breakpoints.
- **GPU hardware-encoder MP4 recording.** Windows Direct3D 11 can encode offscreen
  frames through Media Foundation hardware H.264 (NVENC/QSV/AMF) with a bounded GPU
  texture ring, automatic FFmpeg fallback, and per-recording drop/queue/submit/encode
  statistics; FFmpeg remains required for AAC muxing.
- **TAS movie quality pass.** Editing preserves PBUS chain/peripheral packet layouts,
  timeline pointer entries are rejected, desktop playback verifies at the exact recorded
  frame boundary, and missing completion evidence is reported.
- **Netplay and logging hardening.** Join reconnect frame accounting rebases onto the
  host state, multi-player chat uses host-sequenced messages, malformed spectator
  traffic cannot fail players, lobby punch packets cannot poison peer mappings without
  rendezvous data, and handled fallback warnings no longer file bug reports.

## Compatibility

No save-state format changed. The 414-title unique baseline, 50/50 differential panel,
and 375/378 beyond-title result carry forward from v1.25.1.

## Verification

- Full Debug suite: **3,460/3,460**.
- Release build, `dotnet format`, and `jb inspectcode` clean.
- Strict documentation build and desktop smoke passed.
- CI and release workflow results are recorded in the full release notes and Status page.
