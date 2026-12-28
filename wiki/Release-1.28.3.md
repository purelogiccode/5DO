# 5DO 1.28.3

**Released:** 2026-12-27

5DO 1.28.3 is a crash-report and dependency maintenance release on top of 1.28.2.
Save-state formats and recorded compatibility baselines are unchanged.

## Highlights

- **DirectInput shutdown crash (#71391).** The Windows DirectInput gamepad source now
  stores its background enumeration worker only after `Thread.Start()` succeeds, resets
  its running flag on any start failure, and treats an unstarted worker as stopped when
  the desktop shell disposes it, avoiding `ThreadStateException` from `Thread.Join`. A
  worker that is the current thread is still treated as running so native DirectInput
  state is kept alive.
- **CLI hardware dump with trace writers (#71386).** `run --hardware-dump` detaches every
  machine trace observer (CLIO trace/read/timer writers, CD and register traces, CEL
  trace, FIQ handlers, KPRINT, and the RAM write observer) before closing trace streams,
  so `HardwareInspectorSnapshot.Capture` can read CLIO registers without writing to a
  closed `StreamWriter`.
- **Secure-token process drain stability.** The helper allows 10 seconds for a child
  process to finish while draining stdout/stderr concurrently, and the regression fixture
  emits fewer lines to avoid slow-runner timeouts.
- **Dependencies.** CHDSharp 1.7.10, Meziantou.Analyzer 3.0.365, and
  Roslynator.Analyzers 5.1.1, with refreshed RID-agnostic lock files.
- **Earlier fixes remain included.** The 1.28.2 ReShade overlay mouse-input fix on the
  default Windows DXGI flip-model OpenGL path (#34), the 1.28.1 three-step Escape
  shortcut and crash-report fixes (#71232, #71195, #71231), the 1.28.0 native Windows
  OpenGL child surface with DXGI flip-model presentation, and earlier 1.27.0/1.26.0
  features carry forward.

## Validation

Full Debug and Release suites **3,797/3,797** each; Debug/Release build, format,
InspectCode (0 results), `mkdocs --strict`, compatibility-site data check, and desktop
smoke (`FRONTEND SMOKE OK 1.28.3`) passed. CI
([`52212232491`](https://github.com/purelogiccode/5DO/actions/runs/52212232491)), Docs
([`52212232489`](https://github.com/purelogiccode/5DO/actions/runs/52212232489)), CodeQL
([`52212232361`](https://github.com/purelogiccode/5DO/actions/runs/52212232361)),
Scorecard ([`52212232358`](https://github.com/purelogiccode/5DO/actions/runs/52212232358)),
and Platform runtime ([`52212232377`](https://github.com/purelogiccode/5DO/actions/runs/52212232377))
passed on `d6c6a616`; the v1.28.3 tag release workflow
([`52217462428`](https://github.com/purelogiccode/5DO/actions/runs/52217462428))
published 19 assets (17/17 `SHA256SUMS.txt` and 8/8 `SHA256SUMS-linux.txt` verified).

See [WhatsNew](https://purelogiccode.github.io/5DO/WhatsNew.html) and
[ReleaseNotes-1.28.3](https://purelogiccode.github.io/5DO/ReleaseNotes-1.28.3.html) for
the full details.
