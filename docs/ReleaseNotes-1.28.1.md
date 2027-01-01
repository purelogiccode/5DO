# 5DO 1.28.1

**Released:** 2026-12-22

5DO 1.28.1 is a maintenance release on top of 1.28.0. It changes the system Escape
shortcut to a three-step flow, fixes two crash reports around stopping-core save/load and
netplay disc hashing, and confirms the OpenAL shutdown warning classification. Save-state
formats and the recorded compatibility baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.28.1-win-x64-setup.exe` (installer) or `5do-1.28.1-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.28.1-win-arm64-setup.exe` (installer) or `5do-1.28.1-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.28.1-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.28.1_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.28.1-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.28.1-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.28.1-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.28.1-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.28.1).

## Highlights

- **Three-step Escape shortcut.** The first Escape press exits fullscreen (when active)
  and pauses the game; the second press stops the emulation session and opens the game
  library; the third press closes 5DO. The sequence resets when emulation resumes or
  stops through another action, when the quick menu opens, or when the window loses
  focus; Escape in the library without the sequence remains inert. README, UserGuide,
  Configuration, and DeveloperGuide were updated.
- **Save/load while the core is stopping (#71232).** `SaveStateToCurrentSlot` and
  `LoadSaveSlot` now catch `InvalidOperationException` from `CoreRunner.Invoke` and
  report the failure in the status line and OSD instead of raising an unhandled UI
  exception. The save-slots dialog and IPC save/load paths handle the same stopping-core
  condition.
- **Netplay disc hashing failures (#71195).** Netplay disc identity and content
  fingerprint calculation now run through `NetplayDiscIdentity.TryCompute`, which catches
  CHD/sector read errors and shows a Netplay error dialog instead of letting an
  `IOException` escape the join handler. The damaged disc itself remains unusable, but
  the app handles the failure cleanly.
- **OpenAL shutdown warning (#71231).** Confirmed already handled since v1.26.0: the
  defensive warning when the OpenAL fill thread cannot stop within one second is routed
  through `WithoutBugReport()` and no longer files a crash report; the shutdown guard
  itself is unchanged and remains non-fatal.

## Compatibility

No save-state file format or recorded compatibility baseline changed. The 414-title
unique baseline, the 50/50 differential panel, and the 375/378 beyond-title result carry
forward from v1.28.0.

## Validation

- Full Debug and Release suites: **3,792/3,792** each.
- `dotnet build 5DO.sln -c Debug/Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Desktop `--smoke-test` reports `FRONTEND SMOKE OK 1.28.1`.
- CI ([`51139525478`](https://github.com/purelogiccode/5DO/actions/runs/51139525478)),
  Docs ([`51139525509`](https://github.com/purelogiccode/5DO/actions/runs/51139525509)),
  CodeQL ([`51139525349`](https://github.com/purelogiccode/5DO/actions/runs/51139525349)),
  Scorecard ([`51139525179`](https://github.com/purelogiccode/5DO/actions/runs/51139525179)),
  and Platform runtime ([`51139525213`](https://github.com/purelogiccode/5DO/actions/runs/51139525213))
  workflows passed on `740da42b`; the v1.28.1 tag release workflow
  ([`51139531773`](https://github.com/purelogiccode/5DO/actions/runs/51139531773))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
  `SHA256SUMS-linux.txt` verified).

## Known issues

See [KnownIssues.md](KnownIssues.md). Windows setup installers remain unsigned until
`UX-16` signing is available. GPU MP4 recording is Windows-only and still requires FFmpeg
for AAC muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work. The
Windows native OpenGL/Direct3D 11/Vulkan child surfaces sit outside Avalonia's
compositor, so Avalonia-drawn overlays over the video rectangle are obscured.
