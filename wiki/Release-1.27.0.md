# 5DO 1.27.0

**Released:** 2026-12-20

5DO 1.27.0 is the per-game configuration, per-game save-state, and audio-sync release on
top of 1.26.0. Save-state formats and recorded compatibility baselines are unchanged.

## Highlights

- **Editable per-game config files.** Per-game settings live at
  `<data-directory>/game-configs/<GAMEID>.json` with optional `recommended`, `overrides`,
  `profile`, `inputProfile`, and `discPatchProfile` sections. Release bundles ship loose
  `game-configs/*.json` seeds only for titles that need special configuration, and
  `seedRevision`/`seedRecommendationHash` let future releases update untouched
  recommendations while preserving edits. **Settings > Paths > Game configs**,
  **Open config file** in Per-Game Settings, and `5do settings game path --game <id>`
  expose the files.
- **Per-game save states and autosaves.** Slots and autosaves live under
  `<save directory>/<GAMEID>/slot-NN.*` and `<GAMEID>/autosave/slot-00.*`, with legacy
  flat-slot migration and `state slots --game <id>` filtering.
- **Expanded per-game overrides and audio sync.** Per-Game Settings and the CLI expose
  emulation/presentation overrides including ARM/CLIO/CEL/CD timing, CPU clock, memory,
  random seed, fix mode, high-resolution/true 2x, deinterlace, run-ahead, frame delay,
  VRR, audio sync, NVRAM, and BIOS MD5. Audio sync spans -512..512 ms.
- **Street Fighter II overscan.** The Super Street Fighter II Turbo/X family gets a
  `16,8,16,8` native-pixel overscan crop around its centered 288x224 active image when
  **AutoGameFixes** is enabled (on by default).
- **Persisted library layouts.** The infinite-scroll library remembers `Grid`, `List`,
  and `CoverlessList` (`LibraryViewMode`, schema 19; legacy `LibraryGridView` migrates),
  with a text-only coverless list selected from **View > Coverless List Mode** or the
  toolbar **No Covers** button.
- **Architecture hardening and final review.** Extracted CLI command classes and
  MainWindow domain controllers, injected `IAppLogger` with lazy process-logger
  resolution and Fatal severity, and fixed the presentation, machine-retune, per-game
  override, persistence, import/export, seed, save-state, cover-cache, settings rollback,
  logging, capture, and library paging defects found in the post-v1.26.0 review.

## Validation

- Full Debug and Release suites **3,755/3,755** each; Debug/Release build, format,
  InspectCode 2026.3.2 (0 results), `mkdocs --strict`, compatibility-site data check, and
  desktop smoke (`FRONTEND SMOKE OK 1.27.0`) passed.
- All five local RID archives (win-x64, win-arm64, linux-x64, linux-arm64, osx-arm64)
  built from `bf78635b` and verified: ten loose `game-configs/*.json` hashes match in
  every archive, architectures and macOS MoltenVK loader present, and the extracted
  win-x64 bundle CLI reports `5DO 1.27.0`, passes `selftest` 15/15, fresh seeding,
  edited-config/seed persistence, seed-revision updates, and legacy migration, plus
  source-tree smoke with persisted `LibraryViewMode=CoverlessList`. CI, Docs, CodeQL,
  Scorecard, and Platform runtime workflows passed on `bf78635b`; v1.27.0 is tagged and
  the native release workflow publishes the macOS DMG, installers, Linux packages, and
  checksums.

See [WhatsNew](https://purelogiccode.github.io/5DO/WhatsNew.html) and
[ReleaseNotes-1.27.0](https://purelogiccode.github.io/5DO/ReleaseNotes-1.27.0.html) for
the full details.
