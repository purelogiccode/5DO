# 5DO 1.21.1

**Released:** 2026-11-29

5DO 1.21.1 is a maintenance and quality release on top of the 1.21.0 desktop lobby. It
fixes Windows DirectInput gamepad detection, makes large libraries open without a long
first-paint stall, gives expected lobby join failures actionable messages, enables the
safe 640x480 presentation mode by default for new installations, and removes the
emulation-health badge from the status bar. The lobby server now lives in the separate
**GameLobby** repository; 5DO keeps its own client and `FiveDo.LobbyProbe`.

## Download

| System | File |
|---|---|
| Windows 10/11 x64 | [`5do-1.21.1-win-x64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-win-x64.zip) |
| Windows on ARM | [`5do-1.21.1-win-arm64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-win-arm64.zip) |
| macOS on Apple Silicon | [`5do-1.21.1-osx-arm64.dmg`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-osx-arm64.dmg) |
| Debian/Ubuntu/Mint x64 | [`5do_1.21.1_amd64.deb`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do_1.21.1_amd64.deb) |
| Debian/Ubuntu/Mint arm64 | [`5do_1.21.1_arm64.deb`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do_1.21.1_arm64.deb) |
| Fedora/RHEL/openSUSE x64 | [`5do-1.21.1-1.linux.x86_64.rpm`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-1.linux.x86_64.rpm) |
| Fedora/RHEL/openSUSE arm64 | [`5do-1.21.1-1.linux.aarch64.rpm`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-1.linux.aarch64.rpm) |
| Any Linux, no install (x64) | [`5do-1.21.1-linux-x86_64.AppImage`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-linux-x86_64.AppImage) |
| Any Linux, no install (arm64) | [`5do-1.21.1-linux-aarch64.AppImage`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-linux-aarch64.AppImage) |
| Any Linux, sandboxed (x64) | [`5do-1.21.1-linux-x86_64.flatpak`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-linux-x86_64.flatpak) |
| Any Linux, sandboxed (arm64) | [`5do-1.21.1-linux-aarch64.flatpak`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-linux-aarch64.flatpak) |
| Any Linux, portable folder | [`5do-1.21.1-linux-x64.tar.gz`](https://github.com/purelogiccode/5DO/releases/download/v1.21.1/5do-1.21.1-linux-x64.tar.gz) (arm64: `linux-arm64`) |

Each bundle contains both the desktop app and the CLI, with the .NET 11 runtime embedded
in the self-contained apphosts. `SHA256SUMS.txt` covers all five bundles and the Linux
packages; `SHA256SUMS-linux.txt` covers the Linux installers.

## Highlights

- **Windows DirectInput gamepads work.** The source builds the `DIJOYSTATE2` data format
  in managed code, requests the -10000..10000 logical axis range, and detects classic
  Xbox or PlayStation button order. A USB DualSense was detected and mapped through the
  face buttons, Create/Options, L3/R3, both sticks, the D-pad, and analog L2/R2.
- **Large libraries open sooner.** The first 100 games appear immediately and the rest
  arrive in 100-item dispatcher batches; cover updates modify existing cards in place.
  With 1,366 images the first page applied in 10 ms and the full staged list completed in
  about 5.7 s.
- **Expected lobby failures are quiet and actionable.** A mistyped or expired room code,
  a full room, a content/protocol/emulator mismatch, an invalid token, or a quota
  rejection now shows a specific message and logs at Information instead of generating a
  bug report (#70741).
- **High-resolution presentation is on for new settings.** The legacy 640x480 mode is a
  presentation-only 2x nearest-neighbor upscale; the guest machine stays native.
  Existing settings are unchanged, and the CLI still uses `--high-res` explicitly.
- **The status bar no longer carries the emulation-health badge.** The status message,
  RetroAchievements, renderer, and FPS labels remain.
- **The shared lobby server moved to GameLobby.** 5DO keeps `FiveDo.Lobby.Protocol` and
  `FiveDo.LobbyProbe`; the server, relays, SQLite admin dashboard, and deployment scripts
  are maintained in the separate GameLobby repository.

## Netplay validation

The 1.21.0/1.21.1 client was tested against the deployed GameLobby service without client
changes, using Road Rash and `panafz1.bin`:

| Peers | Room | Frames | Transport | Reconnects | Result |
|---|---|---|---:|---|---|
| Windows x64 host → linuxgpu x64 join | `NJFNY5` | 600 | direct | 0 | `ok=true` |
| linuxgpu x64 host → Windows x64 join | `DH8WXT` | 600 | direct | 0 | `ok=true` |
| Windows host → linuxgpu join, forced relay | `F44GRD` | 600 | relay | 0 | `ok=true` |
| Windows x64 host → Azure linux-arm64 join (cross-NAT) | `FY6K84` | 600 | direct | 0 | `ok=true` |
| Windows x64 host → Azure linux-arm64 join (cross-NAT) | `5W4C3N` | 600 | relay | 0 | `ok=true` |
| Windows desktop host ↔ linuxgpu desktop join | `W4QRUH` | 5,400 | direct | 0 | running at capture |

All completed runs produced frame hash `0x76175DC5` and audio hash `0x035F6315` with
content fingerprint `0x91EFD374103B6133`. A 3,000-frame reconnect run resumed at frame
1717, but the host stopped at 2,999 when the join exited; the reconnect finish race is a
known issue below.

## Verification

- Full Release suite **2,710/2,710**; build 0 warnings, `dotnet format`,
  `jb inspectcode --severity=WARNING` (0 results), and the frontend smoke test
  (`FRONTEND SMOKE OK 1.21.1`).
- GitHub CI and Platform runtime validation passed for the release commit.

## Known issues

- The reconnect finish race remains: after a mid-session reconnect, the host can stop one
  frame short and time out when the join completes first.
- A hard all-UDP blackhole on the desktop can surface a `SocketException` and end the
  session; use router-level loss for future reconnect acceptance.
- The lobby supports two players. Relay data is not encrypted; treat room and host tokens
  as bearer secrets.
- XGrid has its own netplay client in the XGrid repository; a recorded cross-emulator
  session and matchmaking remain.
- The 1,371-image 10,000-frame soak tier is deferred by owner decision. The 414-title
  unique-title tier remains the compatibility baseline.
- Direct-IP netplay still has no authentication or encryption; use a trusted network.
