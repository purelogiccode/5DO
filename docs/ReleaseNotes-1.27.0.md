# 5DO 1.27.0

**Released:** 2026-12-20

5DO 1.27.0 is the per-game configuration, per-game save-state, and audio-sync release
on top of 1.26.0. It moves per-game settings into editor-friendly JSON files, organizes
save slots and autosaves by game, expands per-game emulation overrides and audio sync to
-512..512 ms, and adds a verified Street Fighter II overscan recommendation. Save-state
formats and the recorded compatibility baselines are unchanged.

## Pick the right file

| Your system | Download |
|---|---|
| Windows 10/11 (x64) | `5do-1.27.0-win-x64-setup.exe` (installer) or `5do-1.27.0-win-x64.zip` (portable) |
| Windows on ARM | `5do-1.27.0-win-arm64-setup.exe` (installer) or `5do-1.27.0-win-arm64.zip` (portable) |
| macOS on Apple Silicon | `5do-1.27.0-osx-arm64.dmg` |
| Debian, Ubuntu, Mint | `5do_1.27.0_amd64.deb` (arm64: `_arm64`) |
| Fedora, RHEL, openSUSE | `5do-1.27.0-1.linux.x86_64.rpm` (arm64: `aarch64`) |
| Any Linux, no install | `5do-1.27.0-linux-x86_64.AppImage` (arm64: `aarch64`) |
| Any Linux, sandboxed | `5do-1.27.0-linux-x86_64.flatpak` (arm64: `aarch64`) |
| Any Linux, portable folder | `5do-1.27.0-linux-x64.tar.gz` (arm64: `linux-arm64`) |

Each bundle contains the desktop app and the CLI, with the .NET 11 runtime embedded.
Extract the archive before running it. The unsigned Windows setup installers install both
apphosts, create Start Menu/desktop shortcuts, and optionally register file associations.
`SHA256SUMS.txt` and `SHA256SUMS-linux.txt` are on the
[release page](https://github.com/purelogiccode/5DO/releases/tag/v1.27.0).

## Highlights

- **User-editable per-game config files and loose release seeds.** Per-game settings now
  live at `<data-directory>/game-configs/<GAMEID>.json` instead of inside `settings.json`.
  Each file holds optional `recommended` settings, user `overrides` from
  **Disc > Per-Game Settings...**/the CLI, an optional saved `profile`, an optional
  per-game `inputProfile` from **Settings > Input Bindings...**, and an optional
  `discPatchProfile`. Release bundles ship loose `game-configs/*.json` seed files only
  for games that need special configuration and copy missing seeds into the user settings
  folder without overwriting edits. `seedRevision` and `seedRecommendationHash` let later
  releases update untouched recommendations while preserving edited recommendations and
  all other user sections. **Settings > Paths > Game configs** shows the current game's
  path and opens the folder; Per-Game Settings adds **Open config file**; the CLI adds
  `settings game path --game <id>` with JSON output support.
- **Per-game save states and autosaves.** Numbered slots and the rolling autosave now
  live under `<save directory>/<GAMEID>/slot-NN.*` and
  `<save directory>/<GAMEID>/autosave/slot-00.*`. Saving, loading, deleting, auto-loading,
  and slot selection are scoped to the current game, and a game refuses a state whose
  header belongs to another game. Legacy flat root slots and
  `autosave/slot-00.*` files migrate without overwriting. CLI `state slots` lists
  per-game directories or accepts `--game <id>`.
- **Expanded per-game emulation overrides and audio sync.** **Disc > Per-Game Settings...**
  and `settings game show|set|clear` expose ARM/CLIO/CEL/CD timing, CD speed, CPU clock,
  memory layout, CPU backend, random seed, fix mode, high-resolution/true 2x, deinterlace,
  Opera DIPIR/soft reset, SWI HLE, CD-DA volume/mute, run-ahead, frame delay, VRR, audio
  sync, active input devices, NVRAM storage/version, and BIOS MD5. Audio playback sync
  spans -512..512 ms in **Settings > Emulation**, **Settings > Audio**, and per-game
  overrides.
- **Curated special-game configuration.** AutoBahn Tokio, The Eye of Typhoon, and the
  Super Street Fighter II Turbo/X family (`07C32F10`, `5282889F`, `CE57F905`,
  `DBB419FA`, `7340307E`) apply their timing/overscan recommendations from the editable
  per-game files when **AutoGameFixes** is enabled (on by default). The Street Fighter II
  family gets a `16,8,16,8` native-pixel overscan crop hiding the 320x240 frame borders
  around its centered 288x224 active image, verified from captures of all five releases.
  The Eye of Typhoon gets a `4,0,9,6` native-pixel crop (the snow-stage stale right strip
  extends through native column 311 and the bottom strip extends 6 rows). The five
  Street Fighter II variants also seed a 250 ms per-game audio playback sync override
  (positive values delay host audio). Seed revision increases now merge newly seeded
  override defaults once into existing user files without replacing user-set overrides.
  **AutoGameFixes** remains changeable in **Settings > Emulation**.
- **Library, input, cover, and settings fixes.** The game library uses infinite scroll
  with persisted grid, list, and coverless-list layouts (`LibraryViewMode`);
  **Settings > Open Settings Folder** opens the active data directory; default
  Enter/Backspace key names and legacy profiles migrate so 3DO
  **P**/**X** work in Street Fighter II menus; local cover images always beat downloaded
  covers and cover cache follows the active settings profile; **Disc > Per-Game
  Settings...** uses the selected library game; auto-crop remains opt-in and off by
  default.
- **Deep-review hardening.** Config files preserve external edits and unknown fields,
  portable seeding stamps its recommendation hash, newer-schema files are backed up,
  duplicate IDs prefer the canonical filename, legacy override setters stay synchronized
  with the JSON document, profile export/import is self-contained, the Compatibility
  panel honors the configured `recommended` section, and legacy save-state migration/
  exact-slot loading and the deterministic encrypted netplay test were fixed. CLI
  `settings game` rejects unknown options and requires `--all` or a named flag for
  `clear`, normalizes `gameId` in JSON output, `state slots` text output prefixes the
  game directory when listing all games, and Enter/Backspace aliases normalize in
  preview and conflict checks.
- **Architecture hardening and final review.** The architecture-hardening pass extracts
  CLI command classes and MainWindow domain controllers (`DisplayRefreshController`,
  `LibraryController`, `SaveStateController`, `GameSessionController`,
  `CaptureController`, `OverlayController`, `InputController`, `AudioOutputController`,
  and `ViewerSnapshotBroker`) and injects `IAppLogger` throughout the host, frontend,
  storage, audio, achievements, and renderers. The final review fixed presentation
  high-resolution/geometry refresh after state loads, machine retuning on disc reopen
  and swap, per-game override precedence over stored profiles, true-2x reconciliation,
  settings persistence partial saves/pruning/secret ordering, profile import validation,
  exported config normalization, legacy seed/override precedence, cleared-override
  persistence, newer-schema preservation, autosave game validation, normalized game IDs,
  local-cover cache invalidation, per-game settings rollback, legacy BIOS preservation,
  lazy/fatal logging behavior, GPU renderer/MP4/RetroAchievements/CLI logger wiring,
  capture await-state validation, and library paging reentrancy guards.

## Compatibility

No save-state file format changed. Save slots and autosaves are now stored in per-game
directories under `<save directory>/<GAMEID>/` with automatic legacy migration. The
recorded 414-title unique baseline, the 50/50 differential panel, and the 375/378
beyond-title result carry forward from v1.26.0.

## Validation

- Full Debug and Release suites: **3,755/3,755** each.
- `dotnet build 5DO.sln -c Debug/Release`: 0 warnings, 0 errors.
- `dotnet format 5DO.sln --verify-no-changes` and
  `jb inspectcode 5DO.sln --severity=WARNING`: 0 results (Inspect Code 2026.3.2).
- `mkdocs build --strict` and the compatibility-site data check: success.
- Desktop `--smoke-test`: `FRONTEND SMOKE OK 1.27.0` (source tree with default and
  persisted `CoverlessList` settings, and extracted win-x64 bundle).
- Local release bundle checks rebuilt all five RID archives (win-x64, win-arm64,
  linux-x64, linux-arm64, osx-arm64) from coverless-view commit `bf78635b` and verified
  `PACKAGE.txt`, required docs/licenses, no stray PDB/XML files, apphost/native
  architectures, and all ten loose `game-configs/*.json` files matching the source
  hashes in every archive. The extracted win-x64 bundle CLI reports `5DO 1.27.0`, passes
  `selftest` 15/15, and passed fresh-data seeding with the SF2 250 ms audio-sync
  override, external-edit/unknown-field persistence, seed-revision updates, the Eye of
  Typhoon legacy unmarked seed migration to `4,0,9,6`, final-binary CLI validation, and
  legacy `settings.json` migration checks.
- CI (run `50657689333`), Docs (`50657689175`), CodeQL (`50657689172`), Scorecard
  (`50657689121`), and Platform runtime validation (`50657689161`) passed on `bf78635b`.
  The v1.27.0 tag triggers the native release workflow, which builds and publishes the
  macOS DMG, Windows setup installers, Linux packages, checksums, and all release assets
  from the tagged commit.

## Known issues

See [KnownIssues.md](KnownIssues.md). Windows setup installers remain unsigned until
`UX-16` signing is available. GPU MP4 recording is Windows-only and still requires FFmpeg
for AAC muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work.
