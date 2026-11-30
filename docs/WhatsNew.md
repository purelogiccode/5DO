# What's new in 5DO 1.21.1

**Released:** 2026-11-29

5DO 1.21.1 is a maintenance release focused on correctness, startup speed, and the
desktop experience. Windows DirectInput controllers now work, large libraries open
without a long first-paint stall, expected lobby join failures show useful messages, and
new desktop settings enable the safe 640x480 presentation mode. The emulation-health
badge is gone from the status bar, and the shared lobby server now lives in the separate
**GameLobby** repository.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.21.1-win-x64.zip` |
| Windows on ARM | `5do-1.21.1-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.21.1-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.21.1_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.21.1-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.21.1-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.21.1-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.21.1-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.21.1).

## Highlights

- **DirectInput gamepads:** a DualSense is detected through DirectInput, with correct
  face buttons, Create/Options, L3/R3, sticks, D-pad, and analog L2/R2.
- **Faster large libraries:** the first 100 games appear immediately, the rest arrive in
  batches, and cover updates no longer rebuild every card.
- **Better lobby errors:** room-not-found/expired/full and content, protocol, emulator,
  token, and quota failures are specific and no longer create bug reports.
- **High-resolution by default for new settings:** the 640x480 presentation mode is a
  safe 2x nearest upscale; the guest stays native. Existing settings keep their value and
  the CLI remains opt-in with `--high-res`.
- **Cleaner status bar:** the emulation-health badge was removed; the status message,
  RetroAchievements, renderer, and FPS remain.
- **GameLobby:** the shared server, relays, dashboard, and deployment scripts moved out of
  the 5DO repository. The 5DO client contract and `FiveDo.LobbyProbe` remain.

## Netplay

The existing desktop and CLI lobby flows are unchanged and were revalidated against the
deployed GameLobby service: 600-frame LAN sessions in both directions, forced relay, and
cross-NAT direct and relay sessions all completed with matching frame/audio hashes and
zero reconnects. The desktop host/join path ran past 5,400 frames. The reconnect finish
race is documented as a known issue.

## Known issues

- A mid-session reconnect can leave the host one frame short when the join finishes first.
- A hard all-UDP network cut can end a desktop session with a socket error.
- XGrid has its own client; a recorded cross-emulator session and matchmaking remain.
- The 1,371-image soak tier is deferred; the 414-title unique-title tier is the baseline.
