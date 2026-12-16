# 5DO 1.25.1

**Released:** 2026-12-16

5DO 1.25.1 is a deep-review maintenance release on top of 1.25.0. It fixes data-safety,
emulation, audio, frontend lifecycle, input, networking, and packaging defects found in a
full codebase review. It also publishes the unsigned Windows x64/arm64 setup installers
that were added after the 1.25.0 tag, and includes the post-1.25.0 per-game overscan crop,
right-click library settings menus, and right-edge Eye of Typhoon crop recommendation.
Save-state formats and the recorded compatibility baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.25.1-win-x64-setup.exe` (installer) or `5do-1.25.1-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.25.1-win-arm64-setup.exe` (installer) or `5do-1.25.1-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.25.1-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.25.1_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.25.1-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.25.1-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.25.1-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.25.1-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.25.1).

## Highlights

- **Safer Windows installer and updates.** The setup installer backs up pre-existing
  disc/playlist associations and restores them on uninstall only when 5DO still owns the
  association; it also removes only the `Applications\FiveDo.exe` values it created. A
  `.5do-install` marker makes the in-app updater fall back to downloading the latest setup
  installer instead of overwriting an Inno-installed directory like a portable ZIP.
  Installer builds derive the version from `PACKAGE.txt`, validate the bundle manifest
  unconditionally, require Inno Setup 6.3+ and PowerShell 7, and are covered by the
  extended CI smoke test that seeds and verifies association restoration.
- **Data-safety hardening.** Orphan and per-game data cleanup now deletes only files with
  clear 5DO provenance (generated screenshot names and sidecars, timestamped recordings,
  and 8-hex game-ID cheat files) instead of unrelated files in shared folders such as
  Pictures. Settings load preserves secure RetroAchievements tokens/API keys when a
  settings file is corrupt or unreadable, rejects JSON `null` roots, shares full
  `GameProfile` normalization with profile import, and tolerates case-insensitive
  duplicate library-state keys. The ODE virtual-disc root rejects symlink/reparse-point
  escapes.
- **Emulation fixes.** VDLP high-resolution paths wrap VRAM correctly and no longer read
  out of bounds; arbitrary CEL spans use the read modulo independently of the write
  modulo; the JIT disables its fast RAM path when high-resolution mirroring is active and
  synchronizes CPSR around soft-resetting MMIO stores; MADAM resets its retained CEL
  engine on reset/load and bounds cyclic CCB chains; CD-DA playback reloads the sector
  buffer after state load and validates saved offsets/ranges; state inspection rejects
  overflowing section lengths; memory states validate their stored size; BIOS files are
  size-checked before reading; archived CUE sheets accept UTF-8 BOMs and reject MSF
  overflow; rcheevos formatting handles negative fixed-point values and malformed legacy
  values; RAM write observers run after the store and once per access; OpenGL FSR checks
  texture limits and failed initialization frees resources; audio buffer upload/queue
  errors are no longer confused by stale OpenAL errors.
- **Netplay, IPC, RetroAchievements, and CLI fixes.** Lobby UDP transports reject forged
  source datagrams and validate peer/relay endpoints; direct UDP transports reject
  unexpected sources and close sockets on bind failure. RA responses handle non-object
  JSON, offline leaderboard scores are removed only when the exact score is confirmed,
  and queue persistence failures roll back and report failure. IPC handles null commands,
  faults poisoned client connections after timeouts/desynchronized response IDs, and uses
  unique atomic token temp files. CLI options missing values fail cleanly, and `fs
  extract` containment is separator- and case-safe.
- **Frontend reliability.** Stopping a hosted netplay session no longer deadlocks the UI
  thread; failed netplay starts resume the runner; audio wrappers are applied on machine
  creation and netplay restore, and disabling audio detaches the sink before disposal;
  per-game input devices are applied through the effective settings. Per-game settings
  validate all rows transactionally, load and clear live filter/input override maps
  correctly, and game profiles no longer clear newer explicit overrides. Settings no
  longer overwrite global input devices with a game's resolved layout or rotate the IPC
  token during validation, and the token rotates once on OK. NVRAM storage mode/version
  and region resolution honor per-game profiles; patch-set hashes are preserved on all
  save/load paths; CPU fallback updates the loading overlay and cadence; detached OpenGL
  surfaces reattach; renderer updates resize/invalidate correctly; update and FFmpeg
  dialogs cancel background work when closed; save-slot callbacks report errors instead
  of throwing; and localization no longer replaces bound tooltip values.
- **Per-game settings additions from master.** Per-game overscan crop overrides and
  right-click library menus for **Per-Game Settings...** and **Game Details...**, plus
  the 4-pixel left/right/bottom Eye of Typhoon recommendation, are included.

## Compatibility

No save-state format changed. The recorded 414-title unique baseline, the 50/50
differential panel, and the 375/378 beyond-title result are carried forward from
v1.25.0; the emulation fixes target edge-case bounds, overflow, and lifecycle defects.

## Validation

- Full Debug suite: **3,396/3,396**.
- `dotnet build 5DO.sln -c Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results.
- `mkdocs build --strict` and the compatibility-site data check: success.
- Desktop `--smoke-test` passes.
- Windows Inno Setup 6.7.1 local builds of both architectures pass bundle validation,
  silent per-user install, CLI/frontend smoke, pre-existing `.iso`/`.m3u`/`.chd`
  association restoration, and uninstall cleanup.
- CI and the tag release workflow results, checksums, and published asset checks are
  recorded in [Status.md](Status.md) and [Compatibility.md](Compatibility.md).

## Known issues

The 1.25.0 known issues remain; see [KnownIssues.md](KnownIssues.md). The Windows setup
installers are unsigned until `UX-16` signing is available. In-app automatic updates
handle portable ZIPs, Linux AppImage/tarballs, and macOS DMGs; setup-installed copies
download the setup installer manually from the release page.
