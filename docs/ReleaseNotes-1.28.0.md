# 5DO 1.28.0

**Released:** 2026-12-22

5DO 1.28.0 is the Windows OpenGL presentation, pacing, and maintenance release on top of
1.27.0. It gives the Windows OpenGL renderer its own native child surface and DXGI
flip-model presentation, adds the `--library` launch flag, fixes presentation/input
pacing on both normal and run-ahead paths, and resolves the deep-review findings in IPC
response framing, orphan cheat cleanup, secure-token process handling, and the
soak/true-2x tools. Save-state formats and the recorded compatibility baselines are
unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.28.0-win-x64-setup.exe` (installer) or `5do-1.28.0-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.28.0-win-arm64-setup.exe` (installer) or `5do-1.28.0-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.28.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.28.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.28.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.28.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.28.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.28.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.28.0).

## Highlights

- **Native Windows OpenGL child surface and DXGI flip-model presentation (issue #33).**
  The Windows WGL presenter now owns a click-through native child HWND and its own WGL
  3.3 context instead of rendering inside Avalonia's library window swapchain. When
  `WGL_NV_DX_interop` is available, the rendered frame is copied into a shared Direct3D 11
  texture and presented through a `DXGI_SWAP_EFFECT_FLIP_DISCARD` swapchain (tearing
  enabled when vsync is off, with a point-sampled full-screen D3D11 blit that flips the
  bottom-up WGL framebuffer into the top-down back buffer). If interop is unavailable,
  presentation falls back to WGL `SwapBuffers` on the child window. Local
  `opengl32.dll` injectors such as ReShade keep their WGL swap hook through an off-screen
  visible drawable while the processed frame is copied into the flip swapchain, and the
  library UI prefers ANGLE when a local proxy is present so the effect only targets the
  game surface. `FIVEDO_GL_PRESENT=auto|wgl|dxgi` overrides the path; `--gl-backend angle`
  keeps the Avalonia ANGLE control.
- **`--library` launch flag.** Opens the game library without auto-resuming the configured
  last disc when no explicit disc argument is supplied. An explicit positional or
  `--disc` path still opens and starts that disc.
- **Presentation cadence and periodic input stalls.** `CoreRunner` submits each completed
  frame before rewind-history/keyframe capture and `FrameCompleted` host callbacks on
  both the normal and run-ahead paths, so variable capture work no longer stretches the
  presentation interval. Windows DirectInput hot-plug re-enumeration (every 10 seconds)
  now runs on a background worker and is applied on the next poll instead of blocking
  `GetPbusData` on the emulation thread, removing the periodic ~45-50 ms long frame
  without changing emulation, input state, or frame hashes.
- **Deep-review fixes.** The IPC client now accepts responses up to the protocol's 1 MiB
  response limit instead of applying the 64 KiB request-line limit; orphan cheat cleanup
  recognizes the 32-character MD5 game-ID filenames written by the application; the
  secure-token helper drains stdout and stderr concurrently with a working timeout, and
  macOS Keychain operations use the Security framework directly so the token is not
  exposed in `security` process arguments (with the CLI fallback retained);
  `soak-to-docs.py` no longer emits empty image links; and `true2x-sweep.py` records the
  run mode and requires the requested mode's captures when resuming. Additional review
  fixes harden native OpenGL resize/hidden/ANGLE-fallback lifecycle, ODE run-ahead and
  rewind startup, GPU renderer re-initialization/resize/Vulkan surface loss and GPU MP4
  lifecycle races, MARIA packed-scale repeats, prefetched game patches and patch
  precedence/validation, disc preparation cache cleanup, archive CUE probing, OpenAL
  fallback switching and ring-reset synchronization, WAV tap overflow handling,
  diagnostics settings scrubbing, and macOS packaging Homebrew errors.
- **Dependency updates.** XenoAtom.ShaderCompiler.Build 2.0.0 (BSD-2-Clause), CHDSharp
  1.7.9, mkdocs-material 9.8.3, and the pinned GitHub Actions (`github/codeql-action`
  4.39.7 and `actions/upload-pages-artifact` 5.0.1), with refreshed RID-agnostic package
  lock files for 1.28.0.

## Compatibility

No save-state file format or recorded compatibility baseline changed. The 414-title
unique baseline, the 50/50 differential panel, and the 375/378 beyond-title result carry
forward from v1.27.0.

## Validation

- Full Debug and Release suites: **3,788/3,788** each.
- `dotnet build 5DO.sln -c Debug/Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Windows `--gl-probe`: default DXGI flip-model path, `FIVEDO_GL_PRESENT=wgl` child-window
  WGL path, local `opengl32.dll` proxy path, and `--gl-backend angle` all report
  `ok=true` with zero different pixels against the CPU oracle; desktop `--smoke-test`
  reports `FRONTEND SMOKE OK 1.28.0`.
- CI ([`51083743737`](https://github.com/purelogiccode/5DO/actions/runs/51083743737)), Docs
  ([`51083743248`](https://github.com/purelogiccode/5DO/actions/runs/51083743248)), CodeQL
  ([`51083743109`](https://github.com/purelogiccode/5DO/actions/runs/51083743109)), and
  Scorecard ([`51083743220`](https://github.com/purelogiccode/5DO/actions/runs/51083743220)),
  and Platform runtime ([`51083743512`](https://github.com/purelogiccode/5DO/actions/runs/51083743512))
  workflows pass on the release commit; the CI Release bundles job builds all five RID
  bundles, and the v1.28.0 tag release workflow
  ([`51091341962`](https://github.com/purelogiccode/5DO/actions/runs/51091341962))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
  `SHA256SUMS-linux.txt` verified).

## Known issues

See [KnownIssues.md](KnownIssues.md). Windows setup installers remain unsigned until
`UX-16` signing is available. GPU MP4 recording is Windows-only and still requires FFmpeg
for AAC muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work. The
Windows native OpenGL/Direct3D 11/Vulkan child surfaces sit outside Avalonia's
compositor, so Avalonia-drawn overlays over the video rectangle are obscured.
