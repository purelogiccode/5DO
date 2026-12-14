# 5DO 1.24.0

**Released:** 2026-12-13

5DO 1.24.0 adds verified unsigned automatic updates with rollback, a read-only live
hardware inspector with diagnostics attachment, a visual patch creator, safe per-game
settings, and the reorganized desktop menus. It also hardens macOS Vulkan/App Nap
presentation and the save-slot and startup-error paths. Emulation behavior and
deterministic frame hashes are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.24.0-win-x64.zip` |
| Windows on ARM | `5do-1.24.0-win-arm64.zip` |
| macOS on Apple Silicon | `5do-1.24.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.24.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.24.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.24.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.24.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.24.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. `SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on
the [release page](https://github.com/purelogiccode/5DO/releases/tag/v1.24.0).

## Highlights

- **Verified automatic updates.** The update dialog can download the matching Windows ZIP,
  Linux AppImage/tarball, or macOS DMG over HTTPS, verify it against the release
  `SHA256SUMS.txt`, stage it beside the installation, update the files with a detached
  helper, restart, and roll back if the new process fails. Settings, saves, NVRAM, and game
  files are preserved. The CLI adds `update check|download|install --yes`; `--yes` holds
  the instance lock and refuses while the desktop is running. Signed manifests and
  silent/background apply remain deferred behind `UX-16`.
- **Hardware inspector.** **Tools > Hardware Inspector...** shows live ARM60 registers,
  CPSR/SPSR/mode, CLIO timers/FIQ/registers, MADAM CEL/DMA/PLUT/PBUS state, SPORT, DSP,
  CD-ROM tray/poll/command state, and the CPU-visible memory map. Pause/resume and frame
  step are available without writes or breakpoints. **Save Snapshot...** writes JSON plus
  a frame PNG, diagnostics bundles attach `hardware.json`, and `run --hardware-dump` /
  `diagnostics bundle --hardware` provide the headless path.
- **Visual patch creator.** **File > Game Patches...** adds new/edit/validate/export/import
  flows for disc-file and RAM-code entries. Disc entries copy the selected IPS/BPS/xdelta3
  file into the patch directory; RAM entries use `address=hexbytes` and are written once
  after the BIOS/disc load. The stable patch-set hash includes RAM entries.
- **Per-game settings.** **Disc > Per-Game Settings...** overrides renderer, output
  resolution, filter, aspect, vsync, audio device, volume, and input devices without
  changing global settings. Clearing restores the global value; settings schema 15 stores
  `GameOverrides`, and `5do settings game show|set|clear` exposes the same fields.
- **Desktop and macOS fixes.** The menu bar is reorganized into **File**, **Disc**,
  **Emulation**, **Netplay**, **Tools**, **View**, **Settings**, and **Help**. macOS now
  accepts `VK_SUBOPTIMAL_KHR`, skips `VK_NOT_READY` frames, and holds an
  `NSProcessInfo` activity assertion so App Nap cannot starve the core thread. Stop
  timeouts from blocked disc/audio calls are handled without bug reports. Opening Save
  Slots no longer throws during XAML initialization, and stale `libSkiaSharp` or a missing
  X11 display now produce actionable startup messages instead of fatal reports.

## Compatibility

No emulation behavior changed. The 414-title unique-title baseline, the 50/50 differential
oracle panel, and the 375/378 beyond-title playability result are unchanged. The 600-frame
Wolfenstein 3D reference remains hash `0x110E7DC5` at PC `0x00059960`.

## Validation

- Full Debug suite: **3,325/3,325**.
- `dotnet build 5DO.sln -c Debug`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict`: success.
- Cross-platform CI caught two post-1.23.0 regressions that are fixed before the tag: the
  patch creator's explicit `Microsoft.NET.ILLink.Tasks` 11.0.1 pin broke trimmed, bundle,
  and NativeAOT restores with NU1009, and the update tests assumed Windows asset selection
  and staging on Linux/macOS. The SDK ILLink reference is restored and the update tests
  now pin or stage a platform explicitly.
- Desktop `--smoke-test`: `FRONTEND SMOKE OK 1.24.0` on Windows x64; the Save Slots,
  Hardware Inspector, and Update dialogs are constructed by the smoke pass.
- Updater acceptance: a local 1.23.9 build updated to the published 1.24.0 assets on
  Windows x64 and Linux x64, preserved portable settings, saves, and game files, and
  recorded `Update applied.`/`update applied` with no staging or backup left behind.
  See [Updates.md](Updates.md#validation).
- Release: tag workflow
  [49188012882](https://github.com/purelogiccode/5DO/actions/runs/49188012882) published
  17 assets. The downloaded manifests verify **13/13** `SHA256SUMS.txt` entries and
  **8/8** `SHA256SUMS-linux.txt` entries with 0 mismatches. The published win-x64 and
  linux-x64 bundles report 1.24.0, pass `selftest` 15/15, and write
  `FRONTEND SMOKE OK 1.24.0`. Results are recorded in [Status.md](Status.md) and
  [Compatibility.md](Compatibility.md#1028-v1240-automatic-update-inspector-and-patch-creator-release-2026-12-13).

## Known issues

The 1.23.0 known issues remain; see [KnownIssues.md](KnownIssues.md). Automatic updates
are unsigned; only the release `SHA256SUMS.txt` protects integrity until `UX-16` signing
is available. AppImage and DMG updater acceptance still need platform runs. Runtime patches
require a single-track 2048-byte ISO/IMG; BIN/CUE, CHD, CDI, NRG, MDS, and CCD sources boot
unpatched with a warning.
