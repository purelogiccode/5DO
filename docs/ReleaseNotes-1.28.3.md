# 5DO 1.28.3

**Released:** 2026-12-27

5DO 1.28.3 is a crash-report and dependency maintenance release on top of 1.28.2.
Save-state formats and recorded compatibility baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.28.3-win-x64-setup.exe` (installer) or `5do-1.28.3-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.28.3-win-arm64-setup.exe` (installer) or `5do-1.28.3-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.28.3-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.28.3_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.28.3-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.28.3-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.28.3-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.28.3-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.28.3).

## Highlights

- **Desktop DirectInput shutdown crash (#71391).** The Windows DirectInput gamepad source
  now records its background enumeration worker only after `Thread.Start()` succeeds,
  resets its running flag if a start fails, and treats an unstarted worker as stopped
  during `Dispose()` instead of calling `Thread.Join` and raising
  `ThreadStateException`. A worker that is the current thread still counts as running so
  native DirectInput state stays alive. `DirectInputGamepadSourceTests` covers null,
  current-thread, unstarted, and started workers.
- **CLI hardware dump with trace writers (#71386).** `run --hardware-dump` now detaches
  every machine trace observer (CLIO trace/read/timer writers, CD and register traces,
  CEL trace, FIQ handlers, KPRINT, and the RAM write observer) before closing trace
  streams. Reading CLIO registers for the hardware snapshot can therefore no longer throw
  `ObjectDisposedException` by writing to a closed `StreamWriter`, and the snapshot no
  longer pollutes the trace output. A CLI regression test covers the combined trace
  writers and hardware dump.
- **Secure-token process drain stability.** The secure-token helper allows 10 seconds for
  a child process to complete while draining stdout and stderr concurrently, and the
  regression fixture emits fewer lines, removing slow-runner timeouts.
- **Dependencies.** CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and
  Roslynator.Analyzers 5.1.1, with refreshed RID-agnostic lock files.
- **1.28.2 and 1.28.1 fixes remain included.** The ReShade overlay mouse-input fix on
  the default Windows DXGI flip-model OpenGL path (#34), the three-step Escape flow, and
  the stopping-core save/load (#71232), Netplay corrupt-disc (#71195), and OpenAL
  shutdown-warning (#71231) fixes carry forward.

## Compatibility

No save-state file format or recorded compatibility baseline changed. The 414-title
unique baseline, the 50/50 differential panel, and the 375/378 beyond-title result carry
forward from v1.28.2.

## Validation

- Full Debug and Release suites: **3,797/3,797** each.
- `dotnet build 5DO.sln -c Debug/Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Desktop `--smoke-test` reports `FRONTEND SMOKE OK 1.28.3`.
- CI ([`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491)),
  Docs ([`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489)),
  CodeQL ([`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361)),
  Scorecard ([`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358)),
  and Platform runtime
  ([`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377))
  workflows passed on `d6c6a616`; the v1.28.3 tag release workflow
  ([`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428),
  attempt 2 after a macOS runner queue cancellation) published 19 assets including the
  five bundles, macOS DMG, Windows setup installers, Linux packages, and checksum
  manifests. **17/17** `SHA256SUMS.txt` and **8/8** `SHA256SUMS-linux.txt` entries were
  verified with 0 mismatches, and the extracted win-x64 bundle reports `5DO 1.28.3`,
  passes `selftest` (`ok=true`) and `FRONTEND SMOKE OK 1.28.3`, and contains 0 PDB/XML
  files.

## Known issues

See [KnownIssues.md](KnownIssues.md). Windows setup installers remain unsigned until
`UX-16` signing is available. GPU MP4 recording is Windows-only and still requires FFmpeg
for AAC muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work. The
Windows native OpenGL/Direct3D 11/Vulkan child surfaces sit outside Avalonia's
compositor, so Avalonia-drawn overlays over the video rectangle are obscured.
