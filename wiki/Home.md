# 5DO Wiki

**5DO** is a modern, source-available **C# 15/.NET 11** emulator for the **3DO
Interactive Multiplayer**. It combines a deterministic managed emulation core with an
Avalonia desktop app, a headless CLI, and a reproducible test harness.

> **v1.28.0 is released (2026-12-22).** It adds the native Windows OpenGL child
> surface with DXGI flip-model presentation (WGL fallback and local ReShade-style
> `opengl32.dll` proxy support), the `--library` launch flag, presentation/input pacing
> fixes, and review fixes for IPC framing, orphan cheat cleanup, secure-token process
> handling, and the soak/true-2x tools. Download the current release from
> [GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.28.0).
> No BIOS ROMs or game images are included. Supply legally obtained files.

## Download

There is **one bundle per system and architecture**, and each bundle contains both the
desktop app and the CLI. Windows also has unsigned x64/arm64 setup installers; Linux
also has `.deb`, `.rpm`, AppImage, and Flatpak downloads:

| System | Bundle / installer |
|---|---|
| Windows x64 | `5do-1.28.0-win-x64-setup.exe` or `5do-1.28.0-win-x64.zip` |
| Windows arm64 | `5do-1.28.0-win-arm64-setup.exe` or `5do-1.28.0-win-arm64.zip` |
| Linux x64 | `5do-1.28.0-linux-x64.tar.gz` |
| Linux arm64 | `5do-1.28.0-linux-arm64.tar.gz` |
| macOS arm64 | `5do-1.28.0-osx-arm64.dmg` |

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
- [[Release-1.28.0]] - what changed in the current release.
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
- 3,788 tests in the current test assembly.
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
