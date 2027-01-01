# 5DO 1.28.0

**Released:** 2026-12-22

5DO 1.28.0 is the Windows OpenGL presentation, pacing, and maintenance release on top of
1.27.0. Save-state formats and recorded compatibility baselines are unchanged.

## Highlights

- **Native Windows OpenGL presentation.** The Windows WGL renderer now owns a
  click-through native child HWND and WGL 3.3 context, with DXGI flip-model presentation
  through `WGL_NV_DX_interop` (WGL `SwapBuffers` fallback). The library UI and game no
  longer share a WGL swapchain, so local ReShade-style `opengl32.dll` injectors target
  the game surface while the UI prefers ANGLE; fullscreen presentation can use
  Independent Flip/VRR. `FIVEDO_GL_PRESENT=auto|wgl|dxgi` overrides the path.
- **`--library` launch flag.** Opens the game library without auto-resuming the last
  configured disc when no explicit disc argument is supplied; an explicit disc still
  starts.
- **Pacing fixes.** Frame submission now precedes rewind/history capture and
  `FrameCompleted` callbacks on normal and run-ahead paths, and Windows DirectInput
  hot-plug re-enumeration runs on a background worker instead of stalling the emulation
  thread every 10 seconds.
- **Deep-review fixes.** IPC responses up to 1 MiB are accepted; 32-character orphan
  cheat files are detected; secure-token process I/O cannot deadlock and macOS Keychain
  operations avoid passing the token in process arguments; the soak/true-2x tooling
  resume bugs are fixed; and review hardening covers native OpenGL lifecycle/ANGLE
  fallback, ODE run-ahead/rewind startup, GPU renderer and Vulkan surface recovery, MARIA
  packed-scale repeats, prefetched game patches and validation, disc-cache cleanup,
  archive CUE probing, OpenAL fallback/ring reset, WAV tap overflow, diagnostics
  scrubbing, and macOS packaging errors.
- **Dependencies.** XenoAtom.ShaderCompiler.Build 2.0.0, CHDSharp 1.7.9, mkdocs-material
  9.8.3, and pinned GitHub Actions updates, with refreshed 1.28.0 lock files.

## Validation

- Full Debug and Release suites **3,788/3,788** each; Debug/Release build, format,
  InspectCode (0 results), `mkdocs --strict`, compatibility-site data check, and desktop
  smoke (`FRONTEND SMOKE OK 1.28.0`) passed.
- Windows `--gl-probe` verified the DXGI flip-model, WGL fallback, local `opengl32.dll`
  proxy, and ANGLE paths with zero different pixels against the CPU oracle.
- CI ([`51083743737`](https://github.com/purelogiccode/5DO/actions/runs/51083743737)), Docs
  ([`51083743248`](https://github.com/purelogiccode/5DO/actions/runs/51083743248)), CodeQL
  ([`51083743109`](https://github.com/purelogiccode/5DO/actions/runs/51083743109)), and
  Scorecard ([`51083743220`](https://github.com/purelogiccode/5DO/actions/runs/51083743220)),
  and Platform runtime ([`51083743512`](https://github.com/purelogiccode/5DO/actions/runs/51083743512))
  workflows passed on `a3be3ce5`; the CI Release bundles job built all five RID bundles,
  and the v1.28.0 tag release workflow
  ([`51091341962`](https://github.com/purelogiccode/5DO/actions/runs/51091341962))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests.

See [WhatsNew](https://purelogiccode.github.io/5DO/WhatsNew.html) and
[ReleaseNotes-1.28.0](https://purelogiccode.github.io/5DO/ReleaseNotes-1.28.0.html) for
the full details.
