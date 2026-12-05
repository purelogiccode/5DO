# 5DO 1.22.0

**Released:** 2026-12-05

5DO 1.22.0 is a presentation, library-startup, and maintenance release. VRR presentation
now follows the emulated field rate instead of re-presenting at the monitor's maximum
refresh, the game library opens as a paged grid with a cache-first first page, and two
reported desktop faults are fixed. Emulation behavior and frame hashes are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.22.0-win-x64.zip` |
| Windows on ARM | `5do-1.22.0-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.22.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.22.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.22.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.22.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.22.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.22.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.22.0).

## Highlights

- **VRR follows the emulated field rate.** Adaptive-sync presentation no longer starts a
  compositor animation-frame loop that re-presents the latest frame at the monitor's
  maximum refresh. Each new emulated field is presented once; Vulkan prefers immediate
  presentation over the refresh-locked mailbox mode. A Release fullscreen WGL run
  measured **59.73 Hz** with a 21.90 ms p99 present interval and 2.7 ms mean
  input-to-submit time. Actual VRR engagement still depends on the monitor, driver, and
  desktop, and the OpenGL/Avalonia path remains best-effort.
- **The game library opens as a paged grid.** The first **30** games are shown
  immediately and `Load more` appends up to **100** rows on demand. Cached library
  entries are painted before the folder walk, so later launches show a usable first page
  while the authoritative scan runs. On the real 1,366-image corpus the first page took
  **6 ms**; all 653 deduplicated games loaded through manual pages in **76 ms of page
  work** on a warm cache.
- **BIOS folder opening no longer crashes the welcome guide.** Folder actions now use
  Explorer/open/xdg-open explicitly and report a missing or restricted folder instead of
  raising an unhandled `Win32Exception` (#70891). The BIOS/NVRAM manager, disc browser,
  and profiles folder use the same path.
- **Clearing the cover cache is safe during an active download.** A locked temporary
  `.part` file no longer produces a warning-level bug report; the clear removes what it
  can and leaves the in-use entry for the next attempt (#70885).
- **Expected non-3DO disc errors stay out of bug reports.** Disc Info and Disc Browser
  still explain why an image was rejected, but a normal user-supplied non-3DO image no
  longer files an error report (#70847).
- **Dependency refresh.** Serilog 4.4.2, Serilog.Sinks.Console 6.1.2,
  Serilog.Sinks.File 8.0.0, and xunit.runner.visualstudio 4.0.2, with all lock files
  regenerated.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50
differential oracle panel, and the 375/378 beyond-title playability result are unchanged.
The 600-frame Wolfenstein 3D reference remains hash `0x110E7DC5` at PC `0x00059960`
where that corpus title is present.

## Validation

- Full Debug and Release suites: **2,740/2,740**.
- `dotnet build 5DO.sln -c Debug`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict`: success.
- Release frontend on the real 1,366-image corpus: first page 30 of 1,366 in 6 ms;
  cold metadata inspection 46.46 s; warm listing 248 ms; all 653 rows in 76 ms of page
  work.
- Release VRR fullscreen WGL: 59.73 Hz, p99 21.90 ms; VRR off: 59.76 Hz, p99 22.89 ms.
- Linux `linuxgpu`: Release `--smoke-test` passed on OpenGL 4.2; a real-CHD functional
  run with 150 linked images completed the first page and `Load more` without errors.
- The tag workflow
  <https://github.com/purelogiccode/5DO/actions/runs/47485015465> published 17 assets. All
  13 `SHA256SUMS.txt` and 8 `SHA256SUMS-linux.txt` entries verify with 0 mismatches; the
  published `5do-1.22.0-win-x64.zip` reports 1.22.0, passes `selftest` 15/15, writes
  `FRONTEND SMOKE OK 1.22.0`, reproduces the 600-frame hash `0x110E7DC5` at PC
  `0x00059960`, and contains no PDB/XML files.

## Known issues

The 1.21.3 known issues remain; see [KnownIssues.md](KnownIssues.md). The first-ever
library scan still has to inspect every image because no cache exists yet; the cached
first page helps later launches. The release remains a documented-compatibility release:
full compatibility, high-resolution visual review, and the deferred 1,371-image soak tier
are post-1.0 work.
