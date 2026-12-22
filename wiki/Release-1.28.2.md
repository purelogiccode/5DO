# 5DO 1.28.2

**Released:** 2026-12-22

5DO 1.28.2 is a maintenance release on top of 1.28.1. Save-state formats and recorded
compatibility baselines are unchanged.

## Highlights

- **ReShade overlay mouse input on the DXGI flip-model OpenGL path (#34).** The WGL
  drawable used by a local `opengl32.dll` proxy is now a visible child of the Avalonia
  top-level window at the game-surface bounds, immediately behind the DXGI flip-model
  present window. ReShade finds its render HWND among the top-level children with
  `EnumChildWindows` and maps cursor coordinates with `ScreenToClient`, so overlay mouse
  movement, cursor drawing, and clicks now work on the default DXGI path as they do with
  `FIVEDO_GL_PRESENT=wgl`. The window procedure now uses `DefWindowProcW`. The 1.28.1
  three-step Escape shortcut, stopping-core save/load handling (#71232), Netplay
  corrupt-disc error dialog (#71195), and OpenAL shutdown-warning classification
  (#71231) remain included.
- **Validation.** Full Debug and Release suites **3,792/3,792** each; Debug/Release
  build, format, InspectCode (0 results), `mkdocs --strict`, compatibility-site data
  check, Windows `--gl-probe` with the local ReShade 6.9.0 `opengl32.dll` proxy
  (`ok=true`, `DXGI flip-model + WGL swap hook`), and desktop smoke
  (`FRONTEND SMOKE OK 1.28.2`) passed. Docs
  ([`51157729628`](https://github.com/purelogiccode/5DO/actions/runs/51157729628)), CodeQL
  ([`51157729999`](https://github.com/purelogiccode/5DO/actions/runs/51157729999)),
  Scorecard ([`51157729436`](https://github.com/purelogiccode/5DO/actions/runs/51157729436)),
  and Platform runtime ([`51157729208`](https://github.com/purelogiccode/5DO/actions/runs/51157729208))
  passed on `527f8e42`; CI
  ([`51157731256`](https://github.com/purelogiccode/5DO/actions/runs/51157731256)) had all
  non-macOS jobs passed with the macOS `Build and test` job queued on GitHub-hosted runner
  capacity at publication. The v1.28.2 tag release workflow
  ([`51157736171`](https://github.com/purelogiccode/5DO/actions/runs/51157736171))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
  `SHA256SUMS-linux.txt` verified).

See [WhatsNew](https://purelogiccode.github.io/5DO/WhatsNew.html) and
[ReleaseNotes-1.28.2](https://purelogiccode.github.io/5DO/ReleaseNotes-1.28.2.html) for
the full details.
