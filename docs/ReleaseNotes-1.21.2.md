# 5DO 1.21.2

**Released:** 2026-11-30

5DO 1.21.2 is an archive-scan maintenance release. It fixes the out-of-memory failures
reported when the desktop library scanned or opened large ZIP/7z disc images
(#70764-#70770). Library metadata now comes from the archive directory, the CUE sheet,
and the first two data sectors instead of a full decompression, and an archive that
genuinely cannot fit in memory reports extraction guidance instead of aborting the scan
or crashing the UI.

## Download

| System | File |
|---|---|
| Windows 10/11 x64 | [`5do-1.21.2-win-x64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-win-x64.zip) |
| Windows on ARM | [`5do-1.21.2-win-arm64.zip`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-win-arm64.zip) |
| macOS on Apple Silicon | [`5do-1.21.2-osx-arm64.dmg`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-osx-arm64.dmg) |
| Debian/Ubuntu/Mint x64 | [`5do_1.21.2_amd64.deb`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do_1.21.2_amd64.deb) |
| Debian/Ubuntu/Mint arm64 | [`5do_1.21.2_arm64.deb`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do_1.21.2_arm64.deb) |
| Fedora/RHEL/openSUSE x64 | [`5do-1.21.2-1.linux.x86_64.rpm`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-1.linux.x86_64.rpm) |
| Fedora/RHEL/openSUSE arm64 | [`5do-1.21.2-1.linux.aarch64.rpm`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-1.linux.aarch64.rpm) |
| Any Linux, no install (x64) | [`5do-1.21.2-linux-x86_64.AppImage`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-linux-x86_64.AppImage) |
| Any Linux, no install (arm64) | [`5do-1.21.2-linux-aarch64.AppImage`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-linux-aarch64.AppImage) |
| Any Linux, sandboxed (x64) | [`5do-1.21.2-linux-x86_64.flatpak`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-linux-x86_64.flatpak) |
| Any Linux, sandboxed (arm64) | [`5do-1.21.2-linux-aarch64.flatpak`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-linux-aarch64.flatpak) |
| Any Linux, portable folder | [`5do-1.21.2-linux-x64.tar.gz`](https://github.com/purelogiccode/5DO/releases/download/v1.21.2/5do-1.21.2-linux-x64.tar.gz) (arm64: `linux-arm64`) |

Each bundle contains both the desktop app and the CLI, with the .NET 11 runtime embedded
in the self-contained apphosts. `SHA256SUMS.txt` covers all five bundles and the Linux
packages; `SHA256SUMS-linux.txt` covers the Linux installers.

## Highlights

- **Large archive libraries open again.** The scanner probes `ArchiveDiscImage` metadata
  without decompressing the ISO/BIN/CUE+BIN payload. A 4-core/4 GB system no longer needs
  room for several full images just to list the library.
- **One full copy at most.** When an image is opened for play, entries are read into a
  single exact-size buffer instead of a `MemoryStream` followed by `ToArray()`, halving
  the peak allocation.
- **No unhandled OOM.** An entry that cannot be allocated now shows an extraction-guidance
  disc error. One oversized archive no longer aborts a parallel scan or terminates the
  desktop app.
- **Clear corruption reporting.** Truncated or size-mismatched entries name the affected
  archive entry and suggest extracting the disc.

## Verification

- Full Debug suite **2,714/2,714**; Release build 0 warnings, `dotnet format`,
  `jb inspectcode --severity=WARNING` (0 results), and the frontend smoke test
  (`FRONTEND SMOKE OK 1.21.2`).
- New regression tests cover ZIP ISO, ZIP CUE+BIN, and 7z CUE+BIN probe/open parity and
  verify that probing does not read the whole image entry.
- GitHub CI and CodeQL passed. The `v1.21.2` tag workflow
  <https://github.com/purelogiccode/5DO/actions/runs/46500454083> published 17 assets;
  all 13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries verified with 0
  mismatches, and the published win-x64 bundle reports `FRONTEND SMOKE OK 1.21.2`.

The 1.21.1 desktop features remain unchanged: DirectInput gamepads, staged large-library
startup, actionable lobby errors, 640x480 presentation for new settings, the status-bar
cleanup, and the GameLobby server split.
