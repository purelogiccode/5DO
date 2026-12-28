# 5DO Wiki

**5DO** is a modern, source-available **C# 15/.NET 11** emulator for the **3DO
Interactive Multiplayer**. It combines a deterministic managed emulation core with an
Avalonia desktop app, a headless CLI, and a reproducible test harness.

> **v1.28.3 is released (2026-12-27).** It fixes the Windows desktop DirectInput
> enumeration-worker shutdown crash (#71391) and the CLI `--hardware-dump` crash when
> trace writers were already closed (#71386), refreshes CHDSharp 1.7.10 and the analyzer
> packages, and keeps the 1.28.2 ReShade overlay mouse-input fix on the default Windows
> DXGI flip-model OpenGL path (#34). The 1.28.1 three-step Escape shortcut and
> crash-report fixes (#71232, #71195, #71231), the 1.28.0 native Windows OpenGL child
> surface with DXGI flip-model presentation, `--library`, pacing fixes, and deep-review
> fixes remain included. Download the current release from
> [GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.28.3).
> No BIOS ROMs or game images are included. Supply legally obtained files.

## Download

There is **one bundle per system and architecture**, and each bundle contains both the
desktop app and the CLI. Windows also has unsigned x64/arm64 setup installers; Linux
also has `.deb`, `.rpm`, AppImage, and Flatpak downloads:

| System | Bundle / installer |
|---|---|
| Windows x64 | `5do-1.28.3-win-x64-setup.exe` or `5do-1.28.3-win-x64.zip` |
| Windows arm64 | `5do-1.28.3-win-arm64-setup.exe` or `5do-1.28.3-win-arm64.zip` |
| Linux x64 | `5do-1.28.3-linux-x64.tar.gz` |
| Linux arm64 | `5do-1.28.3-linux-arm64.tar.gz` |
| macOS arm64 | `5do-1.28.3-osx-arm64.dmg` |

The apps are self-contained single-file executables with the **.NET 11 runtime
embedded** and the Windows MSVC runtime app-local; no separate runtime install is
required. The Windows setup installer restores pre-existing disc/playlist associations
on uninstall only when 5DO still owns them, and setup-installed copies update by running
the next setup executable instead of the portable ZIP overlay.

## Start here

- [[Installation]] - requirements, installers, first run, data folders.
- [[Quick-Start]] - the shortest path from download to gameplay.
- [[FAQ]] - BIOS, discs, releases, saves, platforms, and licensing.
- [[Troubleshooting]] - common failures and fixes.
- [[Compatibility]] - the 594-disc sweep, library counts, and known limitations.
- [[Building-from-Source]] - build, test, and publish commands.
- [[Contributing]] - issues, pull requests, and evidence.
- [[Legal]] - license, donationware, and trademark rules.
- [[Release-1.28.3]] - what changed in the current release.
- [[Release-1.28.2]] - previous release details.
- [[Release-1.28.1]] - previous release details.
- [[Release-1.28.0]] - previous release details.
- [[Release-1.27.0]] - previous release details.
- [[Release-1.26.0]] - previous release details.

## Full documentation

The complete documentation site is
**<https://purelogiccode.github.io/5DO/>**.

Useful direct links:

- [User guide](https://purelogiccode.github.io/5DO/UserGuide.html)
- [CLI reference](https://purelogiccode.github.io/5DO/CliReference.html)
- [Configuration](https://purelogiccode.github.io/5DO/Configuration.html)
- [Compatibility notes](https://purelogiccode.github.io/5DO/Compatibility.html)
- [Known issues](https://purelogiccode.github.io/5DO/KnownIssues.html)
- [What's new](https://purelogiccode.github.io/5DO/WhatsNew.html)
- [Developer guide](https://purelogiccode.github.io/5DO/DeveloperGuide.html)

## Project status

- **v1.28.3** fixes the Windows desktop DirectInput enumeration-worker shutdown crash
  (#71391) and the CLI `--hardware-dump` crash when trace writers were already closed
  (#71386), and updates CHDSharp 1.7.10 plus Meziantou.Analyzer 3.0.365 and
  Roslynator.Analyzers 5.1.1.
- **v1.28.2** fixed ReShade overlay mouse input on the Windows DXGI flip-model OpenGL
  path (#34) by keeping the local `opengl32.dll` proxy's WGL drawable as a visible child
  of the Avalonia top-level at the game-surface bounds behind the flip-model present
  window; ReShade resolves its render HWND and mouse coordinates for movement, cursor
  drawing, and clicks.
- **v1.28.1** three-step Escape shortcut (fullscreen exit and pause, then stop game and
  open library, then close 5DO), save/load/IPC handling when the core thread is still
  stopping (#71232), Netplay error dialog for corrupt-disc hash failures (#71195), and
  confirmation that the OpenAL shutdown warning no longer files a crash report (#71231).
- **v1.28.0** native Windows OpenGL child surface with DXGI flip-model presentation
  (WGL fallback and local ReShade-style proxy support), the `--library` launch flag,
  frame submission before rewind/host capture work, background DirectInput hot-plug
  enumeration, and review fixes for IPC framing, orphan cheat cleanup, secure-token
  process handling, and soak/true-2x tooling. v1.27.0 per-game config JSON files with
  loose release seeds and seed updates, per-game save-state directories, expanded
  per-game overrides, audio sync, Street Fighter II overscan, architecture hardening,
  and final deep-review fixes remain included. v1.26.0 four-player encrypted netplay,
  ARM60 GDB stub, Windows GPU hardware-encoder recording, and TAS-quality release
  remain published; macOS ships as a DMG and Linux ships `.deb`/`.rpm`/AppImage/Flatpak
  packages.
- 414 unique titles across 1,371 library images; the 378-title game test set has 375
  playable titles under the binary beyond-title rule, with 0 `Behind`/`Regression` rows.
- The earlier 594-disc sweep has 593 loadable/rendered, 1 known no-video case, and 0
  not-loadable rows.
- 3,797 tests in the current test assembly.
- Windows x64, Linux x64, and macOS arm64 are validated GPU targets; Linux arm64 and
  Windows arm64 pass the native CLI/frontend runtime smoke. Intel macOS is unsupported.

See [Status](https://purelogiccode.github.io/5DO/Status.html),
[What's new](https://purelogiccode.github.io/5DO/WhatsNew.html), and
[Roadmap](https://purelogiccode.github.io/5DO/Roadmap.html).

## Community

- [GitHub Discussions](https://github.com/purelogiccode/5DO/discussions)
- [Issues](https://github.com/purelogiccode/5DO/issues)
- [Contributing](https://github.com/purelogiccode/5DO/blob/master/CONTRIBUTING.md)
- [Security policy](https://github.com/purelogiccode/5DO/blob/master/SECURITY.md)

5DO is donationware: non-commercial, source-available software. Donations do not grant
commercial rights. "3DO" and "Panasonic" are trademarks of their respective owners.
