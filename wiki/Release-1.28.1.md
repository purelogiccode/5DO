# 5DO 1.28.1

**Released:** 2026-12-22

5DO 1.28.1 is a maintenance release on top of 1.28.0. Save-state formats and recorded
compatibility baselines are unchanged.

## Highlights

- **Three-step Escape shortcut.** Escape now exits fullscreen (when active) and pauses
  the game on the first press, stops the game and opens the library on the second, and
  closes 5DO on the third. Resuming, stopping through another action, opening the quick
  menu, or losing focus resets the sequence; Escape in the library without the sequence
  remains inert.
- **Crash report #71232.** Save/load state paths, the save-slots dialog, and IPC save/load
  now handle `InvalidOperationException` from a core thread that is still stopping instead
  of raising an unhandled UI exception.
- **Crash report #71195.** Netplay disc identity and content hashing catch CHD/sector read
  failures through `NetplayDiscIdentity.TryCompute` and show a Netplay error dialog instead
  of an unhandled exception.
- **Crash report #71231.** Already handled since v1.26.0: the OpenAL fill-thread shutdown
  timeout logs locally with `WithoutBugReport()` and no longer files a crash report.

## Validation

- Full Debug and Release suites **3,792/3,792** each; Debug/Release build, format,
  InspectCode (0 results), `mkdocs --strict`, compatibility-site data check, and desktop
  smoke (`FRONTEND SMOKE OK 1.28.1`) passed.
- CI ([`51139525478`](https://github.com/purelogiccode/5DO/actions/runs/51139525478)), Docs
  ([`51139525509`](https://github.com/purelogiccode/5DO/actions/runs/51139525509)), CodeQL
  ([`51139525349`](https://github.com/purelogiccode/5DO/actions/runs/51139525349)),
  Scorecard ([`51139525179`](https://github.com/purelogiccode/5DO/actions/runs/51139525179)),
  and Platform runtime ([`51139525213`](https://github.com/purelogiccode/5DO/actions/runs/51139525213))
  workflows passed on `740da42b`; the v1.28.1 tag release workflow
  ([`51139531773`](https://github.com/purelogiccode/5DO/actions/runs/51139531773))
  published 19 assets including the five bundles, macOS DMG, Windows setup installers,
  Linux packages, and checksum manifests (17/17 `SHA256SUMS.txt` and 8/8
  `SHA256SUMS-linux.txt` verified).

See [WhatsNew](https://purelogiccode.github.io/5DO/WhatsNew.html) and
[ReleaseNotes-1.28.1](https://purelogiccode.github.io/5DO/ReleaseNotes-1.28.1.html) for
the full details.
