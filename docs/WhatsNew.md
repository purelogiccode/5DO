# What's new in 5DO 1.21.2

**Released:** 2026-11-30

5DO 1.21.2 is a maintenance release for large ZIP and 7z disc libraries. The desktop
library no longer decompresses a whole ISO/BIN/CUE+BIN image just to read its game ID,
so scanning several archives no longer exhausts memory on a small machine. When an image
is opened for play, entries use one exact-size buffer, and an archive that still cannot
fit reports clear extraction guidance instead of crashing.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.21.2-win-x64.zip` |
| Windows on ARM | `5do-1.21.2-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.21.2-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.21.2_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.21.2-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.21.2-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.21.2-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.21.2-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.21.2).

## Highlights

- **Archive library scans are memory-safe.** The scanner reads the sector count and game
  ID from the archive directory, the CUE sheet, and the first two data sectors. The full
  image is decompressed only when the disc is opened.
- **One copy, not two.** Full archive entries are read into a single exact-size buffer
  instead of a `MemoryStream` plus `ToArray()`, halving peak memory.
- **Actionable memory errors.** An archive that cannot be allocated now shows an
  extraction-guidance disc error. It no longer aborts the scan or terminates the app
  (#70764-#70770).
- **Clear truncation errors.** A short read or declared-size mismatch names the affected
  entry and recommends extracting the disc.
- **Dependency refresh.** CodeQL Action 4.39.5 and
  `mkdocs-git-revision-date-localized-plugin` 1.7.2.

## What remains from 1.21.1

- Windows DirectInput gamepads with a managed `DIJOYSTATE2` format and PlayStation axis
  mapping.
- Staged large-library startup and in-place cover updates.
- Specific, non-bug-reporting lobby join errors.
- 640x480 presentation enabled for new desktop settings.
- The emulation-health badge removed from the status bar.
- The shared lobby server maintained in the separate **GameLobby** repository.

## Known issues

- A mid-session reconnect can leave the host one frame short when the join finishes first.
- A hard all-UDP network cut can end a desktop session with a socket error.
- XGrid has its own client; a recorded cross-emulator session and matchmaking remain.
- The 1,371-image soak tier is deferred; the 414-title unique-title tier is the baseline.
- ZIP/7z entries are still decompressed in memory for play (1.5 GB per-entry limit);
  larger images must be extracted. Library scans no longer hit that limit.
