# 5DO 1.28.2

**Released:** 2026-12-22

5DO 1.28.2 is a maintenance release on top of 1.28.1. It fixes ReShade overlay mouse
input on the Windows DXGI flip-model OpenGL path. Save-state formats and recorded
compatibility baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.28.2-win-x64-setup.exe` (installer) or `5do-1.28.2-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.28.2-win-arm64-setup.exe` (installer) or `5do-1.28.2-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.28.2-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.28.2_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.28.2-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.28.2-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.28.2-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.28.2-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.28.2).

## Highlights

- **ReShade overlay mouse input on the DXGI flip-model OpenGL path (#34).** The Windows
  OpenGL presenter's WGL drawable used by a local `opengl32.dll` proxy is now a visible
  child of the Avalonia top-level window, positioned at the game-surface bounds
  immediately behind the DXGI flip-model present window. ReShade routes input by finding
  its render HWND among the top-level window's children with `EnumChildWindows` and
  converting cursor coordinates with `ScreenToClient(renderHwnd)`. The drawable previously
  lived at `-32000,-32000` as a separate top-level window, so ReShade displayed its
  overlay but received no mouse position or button messages. Mouse movement, the overlay
  cursor, and clicks on tabs/settings now work on the default DXGI path as they do with
  `FIVEDO_GL_PRESENT=wgl`. The custom Win32 window procedure also uses
  `DefWindowProcW` for Unicode text queries.
- **1.28.1 fixes remain included.** The three-step Escape flow (exit fullscreen and
  pause, stop the game and open the library, close 5DO), stopping-core save/load handling
  (#71232), Netplay corrupt-disc error dialog (#71195), and the OpenAL shutdown-warning
  classification (#71231) carry forward.

## Compatibility

No save-state file format or recorded compatibility baseline changed. The 414-title
unique baseline, the 50/50 differential panel, and the 375/378 beyond-title result carry
forward from v1.28.1.

## Validation

- Full Debug and Release suites: **3,792/3,792** each.
- `dotnet build 5DO.sln -c Debug/Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Windows `--gl-probe` with the local ReShade 6.9.0 `opengl32.dll` proxy: `ok=true` on the
  DXGI flip-model + WGL swap-hook path; the WGL drawable is a visible child of the
  Avalonia top-level at the same bounds as the present window and behind it in Z-order,
  so ReShade's input routing resolves the render HWND and cursor coordinates.
- Desktop `--smoke-test` reports `FRONTEND SMOKE OK 1.28.2`.
- CI ([`51157731256`](https://github.com/purelogiccode/5DO/actions/runs/51157731256)),
  Docs ([`51157729628`](https://github.com/purelogiccode/5DO/actions/runs/51157729628)),
  CodeQL ([`51157729999`](https://github.com/purelogiccode/5DO/actions/runs/51157729999)),
  Scorecard ([`51157729436`](https://github.com/purelogiccode/5DO/actions/runs/51157729436)),
  and Platform runtime ([`51157729208`](https://github.com/purelogiccode/5DO/actions/runs/51157729208))
  workflows are on `527f8e42` (Docs, CodeQL, Scorecard, and Platform runtime passed; all
  non-macOS CI jobs passed with the CI macOS `Build and test` job queued on GitHub-hosted
  runner capacity at publication); the v1.28.2 tag release workflow
  ([`51157736171`](https://github.com/purelogiccode/5DO/actions/runs/51157736171))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
  `SHA256SUMS-linux.txt` verified).

## Known issues

See [KnownIssues.md](KnownIssues.md). Windows setup installers remain unsigned until
`UX-16` signing is available. GPU MP4 recording is Windows-only and still requires FFmpeg
for AAC muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work. The
Windows native OpenGL/Direct3D 11/Vulkan child surfaces sit outside Avalonia's
compositor, so Avalonia-drawn overlays over the video rectangle are obscured.
