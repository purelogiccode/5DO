# What's new in 5DO 1.21.3

**Released:** 2026-12-03

5DO 1.21.3 is a disc-browser and presentation maintenance release. Several retail discs
that loaded and played still could not be browsed: the 3DO file system stores grouping
separators inside file names, one directory can repeat a name with different data
blocks, and a fully filled directory block has no room for its end marker. The browser
now handles all three. A lost OpenGL context also recovers in place instead of dropping
the session to the CPU presenter and filing a bug report.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.21.3-win-x64.zip` |
| Windows on ARM | `5do-1.21.3-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.21.3-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.21.3_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.21.3-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.21.3-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.21.3-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.21.3-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.21.3).

## Highlights

- **Disc names with a slash now parse.** `hot/cold.cel` and `02_mainMenu/100` are
  ordinary files recorded with a grouping separator, not directories. Onee-san to Issho!
  Kise Kae Paradise, the 3DO Interactive Sampler CD 4, and the 3DO Magazine discs no
  longer fail with "has an invalid name"; the slash is kept in the browser and becomes
  `_` only on extraction.
- **Fully filled directory blocks are accepted.** The 3DO Game Guru/BladeForce hybrids
  ended a full block at LBA 4695 without an end-of-block marker; the relative next-block
  link now ends the directory.
- **Repeated names are kept.** The Little House (`F.IS.602.cel`), World Cup Golf
  (`black_cell.cel`), and Doraemons (`m11621.cel`) discs store two records with the same
  name and different data blocks. Later copies get ` (2)`, ` (3)` before the extension,
  so both entries are browsable and extraction writes both files.
- **A lost OpenGL context recovers in place.** The surface stays attached, Avalonia
  re-creates the context, and a two-second watchdog falls back to the CPU presenter only
  when it does not return. The expected event no longer files a bug report.
- **Dependency refresh.** Avalonia 12.2.1, SkiaSharp 4.159.0, and
  Meziantou.Analyzer 3.0.344.

## What remains from 1.21.2 and 1.21.1

- ZIP/7z library scans read only the archive directory, the CUE sheet, and the first two
  data sectors, so a scan no longer decompresses whole images (#70764-#70770).
- Windows DirectInput gamepads with a managed `DIJOYSTATE2` format and PlayStation axis
  mapping, staged large-library startup, specific lobby join errors, 640x480 presentation
  for new desktop settings, and the status-bar cleanup.
- The shared lobby server maintained in the separate **GameLobby** repository.

## Known issues

- A mid-session reconnect can leave the host one frame short when the join finishes first.
- A hard all-UDP network cut can end a desktop session with a socket error.
- XGrid has its own client; a recorded cross-emulator session and matchmaking remain.
- The 1,371-image soak tier is deferred; the 414-title unique-title tier is the baseline.
- ZIP/7z entries are still decompressed in memory for play (1.5 GB per-entry limit);
  larger images must be extracted. Library scans no longer hit that limit.
