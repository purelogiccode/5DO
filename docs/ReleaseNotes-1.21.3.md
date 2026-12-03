# 5DO 1.21.3

**Released:** 2026-12-03

5DO 1.21.3 is a disc-browser and presentation maintenance release. It fixes the 3DO
file-system parsing that made several retail discs unbrowsable, keeps repeated names in
one directory instead of rejecting the disc, and recovers a lost OpenGL context without
dropping the session to the CPU presenter or filing a bug report.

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

- **The disc browser opens the discs the reports named.** 3DO mastering tools store
  grouping separators inside the 32-byte name field: `hot/cold.cel` and
  `02_mainMenu/100` are ordinary files, not directory records. The parser rejected every
  name containing `/` or `\`, so Onee-san to Issho! Kise Kae Paradise, the 3DO
  Interactive Sampler CD 4, and the 3DO Magazine discs failed with "has an invalid
  name". The slash is now kept for display and becomes `_` only when extracting.
- **Fully filled directory blocks are accepted.** A block that ends exactly at its
  unused-offset boundary has no room for an end-of-block marker; the relative
  next-block link now ends the directory instead of failing. This blocked the
  3DO Game Guru/BladeForce hybrids at LBA 4695.
- **Repeated names are kept.** Real discs contain two `F.IS.602.cel` records with
  different data blocks (The Little House), two `black_cell.cel` files (World Cup Golf),
  and two `m11621.cel` files (Doraemons). The browser used to abort with "appears more
  than once"; later copies now get a ` (2)`, ` (3)` suffix before the extension, so both
  are browsable and extraction no longer overwrites one with the other.
- **A lost OpenGL context recovers in place.** A compositor- or driver-initiated context
  loss used to switch the session to the CPU presenter on the next frame and submit a
  bug report each time. Avalonia re-creates the context for the following render pass, so
  the surface now stays attached, the renderer initializes again, and a two-second
  watchdog falls back to the CPU presenter only when the context does not return. The
  expected event is logged without a bug report.
- **Dependency refresh.** Avalonia 12.2.1, SkiaSharp 4.159.0, and Meziantou.Analyzer
  3.0.344.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50
differential oracle panel, and the 375/378 beyond-title playability result are unchanged.
The disc-browser fixes affect the read-only Opera file-system view and extraction only;
game loads use the same sectors as before.

## Validation

- Full Debug suite: **2,719/2,719**.
- `dotnet build 5DO.sln -c Debug`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- Disc-browser review over the local corpus: the previously failing Onee-san to Issho!
  Kise Kae Paradise, 3DO Interactive Sampler CD 4, 3DO Magazine, and 3DO Game
  Guru/BladeForce images browse and extract; a 200-image random sample opened without a
  parser or browser failure (the only rejection was an audio-only CD, which is not a 3DO
  data disc).
- `--gl-probe` passes on the RTX 4070 host (OpenGL 4.0, `WGL_EXT_swap_control`) and the
  desktop `--smoke-test` writes the 1.21.3 marker.
- The published `5do-1.21.3-win-x64.zip` reports 1.21.3, passes `selftest --json` with
  15/15 checks, writes `FRONTEND SMOKE OK 1.21.3`, reproduces the 600-frame hash
  `0x110E7DC5` at PC `0x00059960`, and contains no PDB/XML files. All 13
  `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries verify with 0 mismatches; the
  release run is
  <https://github.com/purelogiccode/5DO/actions/runs/47036098062>.

## Known issues

The 1.21.2 known issues remain; see [KnownIssues.md](KnownIssues.md). The release is
still a documented-compatibility release: full compatibility, high-resolution visual
review, and the deferred 1,371-image soak tier are post-1.0 work.
