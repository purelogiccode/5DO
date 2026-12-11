# 5DO Implementation Plan

**Snapshot:** 2026-12-11
**Release:** v1.22.0
**Suite:** 3,044/3,044

This is the single plan and completed-feature record. Open work is listed first. Each
top-level feature has one checkbox:

- `[X]` — complete and evidenced.
- `[ ]` — missing, partial, deferred, or blocked. The label on the item says which.
- `[ ] **Blocked**` — do not start until the named prerequisite changes.
- `[ ] **Deferred**` — owner decision; not next work.
- `[ ] **Candidate**` — bounded probe; commit only after the stated evidence exists.

Partial items list only their remaining work. Check the feature box when every remaining
sub-item is done. Do not reopen a completed ID without a new failing title, test, or
measurement.

---

## 1. Recommended next work

1. **Code:** `VID-20` is the next rendering item in the plan. `SYS-31`'s ODE
   device/CLI path is shipped; only desktop root wiring and a real ODE homebrew run
   remain. Neither is blocked by external services.
2. **External/parallel:** `REL-08` (AUR, AppImageHub, itch.io), `REL-10`
   (EmuDeck/RetroDeck upstream), and `NET-02` (GameLobby certificate renewal plus a fresh
   two-NAT reconnect run) need accounts, upstream acceptance, or the live lobby.
3. **Hardware/evidence:** `REL-09` physical gamepad/audio inside the Flatpak;
   `PLAT-05`/`PLAT-06`/`PLAT-17` when the named macOS/GLES hardware is available;
   `SYS-29` when representative real MDS/CCD images are available.
4. **After signing:** `REL-15` download/verify/apply/rollback needs `UX-16` signing.
5. **RPCS3-benchmark UX:** `UX-51` runtime game patches is the highest-value gap;
   `UX-52` memory viewer and `UX-53` CEL/VRAM inspector are the next developer-tool
   candidates, and `UX-59` is the visual patch creator that follows `UX-51`.
   `UX-54`-`UX-58` are P3 polish and should not displace the current rendering/media
   work.
6. **5DO-native candidates:** `SYS-32` xdelta3/VCDIFF support is complete. `UX-60`
   disc ripper, `UX-61` completion tracking, and `UX-62` per-game data cleanup are the
   strongest product candidates; `UX-63`-`UX-71` are bounded input, audio, netplay, and
   developer candidates.

`REL-14` is an external RetroAchievements review; `TEST-09` is owner-deferred.

---

## 2. Open work

### 2.1 P0 — Compliance and evidence

- [ ] **REL-14 — RetroAchievements hardcore approval** — **Blocked (external review)**, S.
  - Remaining: obtain RetroAchievements client approval, remove the pending wording, and
    record a live hardcore award. The client code path and rules are complete.
  - Done when: the approval is recorded; `RetroAchievementsCompliance.IsHardcoreApproved()`
    returns `true`; KnownIssues/FAQ/README no longer say pending; a live hardcore award is
    recorded.

- [ ] **TEST-09 — Extended full-library soak** — **Deferred (owner)**, L.
  - Current accepted baseline: 414 unique titles at 30,000 frames (60,000 for known-slow
    titles), with per-title hashes/screenshots and the resumable runner.
  - Remaining: the 1,371-image 10,000-frame tier is deferred by owner decision
    (2026-11-29); the Policenauts 30k stall and weekly/release gate are optional follow-ups.
  - Done when: the 414/414 baseline remains current with 0 crashes and 0
    loadability/status regressions, and any resumption of the 1,371-image tier is
    explicitly documented.

### 2.2 P1 — macOS platform

- [ ] **PLAT-17 — macOS Retina 2x row** — **Blocked (HiDPI hardware)**, S.
  - Remaining: validate the shell on a HiDPI display. The paravirtual host advertises only
    1:1 modes, so `backingScaleFactor` stays 1.0. The 1x matrix is complete.
  - Done when: a run on a HiDPI display records `scale 2.0`, a drawable at twice the points,
    and an unstretched 4:3 viewport in `Performance.md` §8.8.

- [ ] **PLAT-05 — macOS physical gamepad detection** — **Blocked (hardware)**, S.
  - Remaining: detect and map a physical controller through the existing eight-player
    profile. The IOKit HID source and 21 mapping/profile tests are complete.
  - Done when: a macOS gamepad is detected and mapped through the existing profile.

- [ ] **PLAT-06 — GLES 3.1 and Tier B timing validation** — **Blocked (hardware)**, M.
  - Remaining: run real GLES 3.1 hardware and a real Tier B percentile run. The earlier
    DPI/ANGLE/4K matrix is complete.
  - Done when: results are recorded in `Performance.md` §8.8 with every residual labeled
    `validated` or `best-effort`.

### 2.3 P1 — Release, packaging, and updates

- [ ] **REL-08 — Third-party channel listings** — **External**, M.
  - Remaining: publish the AUR package, AppImageHub entry, and itch.io project page under
    the retained non-commercial terms. No code change is required.
  - Done when: `yay -S 5do-bin` installs and launches on Arch; the AppImageHub entry
    appears; the itch.io page serves the current AppImage with the FreeDO notice and
    GPL-2.0 database text.

- [ ] **REL-09 — Flatpak sandbox and self-hosted distribution** — **Partial**, L.
  - Shipped: manifest sandbox permissions; `build-flatpak-repo.sh` with OSTree repository,
    `.flatpakrepo`/`.flatpakref`, optional GPG signing, and hosting notes; `doctor`
    Flatpak-sandbox and display-sleep rows; native `5do-display-inhibit` libdbus helper;
    CI repository export, permission, `selftest`, and `doctor` checks.
  - Remaining:
    - [ ] Verify a physical gamepad inside the sandbox.
    - [ ] Verify a real audio device inside the sandbox.
  - Done when: `flatpak install --user ./5do-<arch>.flatpak` then
    `flatpak run io.github.purelogiccode.FiveDO` launches with gamepad, audio, and
    display-sleep inhibit working; CI runs `5do-cli selftest` inside the sandbox; the
    self-hosted repository is documented.

- [ ] **REL-10 — Steam Deck and EmuDeck integration** — **Partial (upstream)**, S.
  - Shipped: Deck/gamescope first-run layout, controller layout, and the Linux packaging
    path. Remaining: the upstream EmuDeck/RetroDeck 3DO entry, which needs their repository.
  - Done when: a Deck user installs from the AppImage or EmuDeck, boots a game with a
    controller, and reaches gameplay without a keyboard; setup steps are in
    `Installation.md`.

- [ ] **REL-15 — In-app updater** — **Partial / blocked on UX-16**, M.
  - Shipped: startup check, release-feed parsing, cache, update dialog, and release-page
    browser launch. Remaining: download, SHA-256/signature verification,
    installer/portable-bundle replacement, and rollback, phased per platform after signing.
  - Done when: Windows portable/installer and AppImage/DMG paths download, verify, and
    apply an update with rollback on failure; offline/declined behavior still works; docs
    record the trust model.

### 2.4 P2/P3 — Netplay

- [ ] **NET-02 — VPS lobby and NAT traversal prototype** — **Partial**, M.
  - Shipped: emulator-agnostic GameLobby server, room/join codes, WebSocket signaling,
    TCP control relay, UDP punch/rendezvous, relay fallback, rate limits, quotas, health
    monitoring, admin dashboard, 5DO transport, desktop/CLI lobby, headless probe, reconnect
    finish-race handshake, and hard-cut socket-error handling.
  - Remaining:
    - [ ] Automated origin-certificate renewal in GameLobby.
    - [ ] Fresh two-NAT reconnect acceptance run with the new completion handshake.
  - Done when: two 5DO peers complete a lobby-hosted session from different NATs with
    direct and relay evidence; both peers finish after a mid-session reconnect; the
    probe/lobby tests pass; an XGrid session joins the same room contract.

### 2.5 P2/P3 — Rendering completeness

- [ ] **VID-20 — True 2x production completeness** — **Candidate**, L.
  - Remaining: bitmap/SPORT high-resolution sampling and framebuffer-read semantics,
    validated per title across the 378-title corpus. The `--true-2x` base path, gate removal,
    OpenGL upload fix, and two validated references are complete.
  - Done when: the 50-title panel and 378-title corpus run with true 2x where validated;
    native frame/state/audio hashes stay unchanged; Road Rash transitions show no stale
    rows; the mode is available or documented per title; results are recorded.

- [ ] **VID-21 — GPU 3D CEL rasterization** — **Candidate**, XL.
  - Remaining: move packed, scaled, and arbitrary CEL rasterization to the GPU with
    palette/CLUT-correct output, texture sampling/filtering, SPORT fill/copy interaction,
    and a CPU fallback. Keep the CPU rasterizer as the accuracy oracle.
  - Done when: a GPU path matches the CPU reference on at least the 50-title panel at
    frame 300 with zero pixel differences; the default path is unchanged; all three
    backends agree; the CPU fallback remains; a named title measures faster; otherwise the
    probe is closed with evidence.

### 2.6 P3 — Media, hardware, and preservation

- [ ] **SYS-29 — Representative real-image validation** — **Partial / needs images**, M.
  - Shipped: read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB readers, factory/scanner/
    file-picker wiring, prepared-CUE cache, synthetic/malformed tests, and one real MDS v2
    fixture.
  - Remaining: open representative real 3DO MDS/MDF and CCD/IMG/SUB images, list tracks,
    verify sectors, and compare the 600-frame hash/PC with the equivalent BIN/CUE.
  - Done when: representative images open, list tracks, verify sectors, and boot to the
    same 600-frame hash/PC as BIN/CUE; malformed inputs fail with typed errors; tests/docs
    record the evidence.

- [ ] **SYS-31 — ODE virtual-disc guest API** — **Partial**, M.
  - Shipped: Opera's ODE CD commands (`0x93`, `0xC0`-`0xC5`, `0xD1`,
    `0xE0`-`0xE8`, `0xF0`), the 2048-byte TOC window/list format, playlist and
    launch/restart drain, guest file create/open/seek/read/write/close,
    buffer/FIFO commands, root path sandboxing, save-state blocking, and the CLI
    `--ode-root` launch path. Tests: `CdromOdeTests`; 600-frame no-regression run.
  - Remaining: expose the root in the desktop settings/frontend and record a real
    ODE-aware title/homebrew browsing and launching a disc from the virtual root.
  - Done when: an ODE-aware title/homebrew browses and launches a disc from the virtual
    root; path sandboxing is enforced; save-state blocking during an active ODE session is
    documented; tests/docs.

### 2.7 P2/P3 — RPCS3-benchmark patches, tools, and UX

RPCS3 0.0.43 is a UX benchmark only (§7). The 2026-12-11 survey found the gaps below;
none changes emulation behavior. `SYS-30` (offline IPS/BPS application) and `SYS-32`
(xdelta3/VCDIFF application) are complete and are not reopened by `UX-51`. RPCS3
references: `rpcs3/rpcs3qt/patch_manager_dialog.*`,
`patch_creator_dialog.*`, and `Utilities/bin_patch.*` (patches);
`rpcs3/rpcs3qt/memory_viewer_panel.*` (memory viewer);
`rpcs3/rpcs3qt/rsx_debugger.*` (rendering inspector);
`rpcs3/rpcs3qt/recording_settings_dialog.*` (recording);
`Emu/RSX/Overlays/overlay_perf_metrics.*` (performance overlay); and
`rpcs3/rpcs3qt/game_list_frame.*` plus `settings_dialog.*` (library notes and per-game
config).

- [ ] **UX-51 — Runtime game-patch manager** — **Candidate**, L.
  - Remaining: add `GamePatchDocument` (`patches/<gameId>.json` plus `global.json`) and
    a sparse `DiscPatchOverlay` that applies IPS/BPS/xdelta3 patches in memory at boot
    through a `PatchedDiscSource`, instead of writing a new image. This keeps one clean
    image per game and lets translation, bug-fix, and widescreen patch packs update
    without a new 5DO release. Support enable/disable, groups, author/notes, order and
    conflict validation, and a stable patch-set hash. Reuse `DiscPatch`, `SYS-32`,
    `CheatStore`, and `DiscPatchProfile`. Add CLI
    `patch list|enable|disable|import|inspect|scan|verify` and `run --patch`, a
    **File > Game Patches...** desktop window, and a library/details badge. Record the
    patch-set hash in save-state and movie headers; require a match for netplay and
    disable or warn in RetroAchievements hardcore mode. Start with 2048-byte ISO/IMG;
    BIN/CUE/CHD raw-offset mapping is a documented residual unless the MVP covers it or
    caches a patched copy for raw containers.
    Document the IPS 16 MB offset limit; BPS covers larger patches. User-supplied patch
    packs only: do not bundle copyrighted patches, and verify any downloaded catalog
    entry with SHA-256 before import.
  - Done when: a clean ISO/IMG boots with an enabled IPS/BPS/xdelta3 patch without
    modifying the source, the source image hash is unchanged, the patched frame/state
    hash is deterministic, the CLI and desktop can list/enable/disable/import, mismatch
    handling is tested for save states/netplay/TAS, and `docs/GamePatches.md`,
    `DiscPatches.md`, `CliReference.md`, `UserGuide.md`, and `Configuration.md` are
    updated.

- [ ] **UX-52 — Memory viewer and hex editor** — **Candidate**, M.
  - Remaining: add a read-only hex/ASCII viewer for RAM and VRAM with address navigation,
    paging, follow-PC, region labels, string/hex/8/16/32-bit search, copy, and
    add/freeze-as-cheat. Take snapshots on the emulation thread. Add **Emulation >
    Memory Viewer...** and a CLI viewer. Do not add breakpoints or a full debugger
    (out of scope in §5).
  - Done when: the desktop and CLI show RAM/VRAM at an arbitrary address, searches and
    copies work, a selected value can be frozen as a normal cheat, snapshot consistency
    is tested, and the window does not pause or tear the running machine.

- [ ] **UX-53 — CEL/VRAM inspector** — **Candidate**, L.
  - Remaining: add an interactive frame inspector that captures the CEL list/CCB chain,
    flags, PRE0/PRE1, data address, bpp, size, positions, clip, source/destination, and
    a VRAM/CLUT preview; support pause/frame-step and JSON/PNG export. Feed the same
    parser from `--cel-trace` so both paths agree. This helps `VID-20`/`VID-21`; keep it
    a developer tool.
  - Done when: a captured frame shows the same CEL list and geometry as `--cel-trace`,
    the VRAM/CLUT preview matches the frame, a capture can be attached to the
    diagnostics bundle, and capture determinism is tested.

- [ ] **UX-54 — Recording settings** — **Candidate**, S.
  - Remaining: extend the existing Low/Medium/High presets with codec, bitrate,
    resolution, and frame-rate controls for MP4, plus GIF frame rate; persist the values
    and expose them from the CLI. Read FFmpeg capabilities and fail with a typed error
    when a requested codec is unavailable.
  - Done when: desktop and CLI recordings honour the selected bitrate/resolution/FPS,
    the effective settings are reported, and parsing/persistence/FFmpeg argument tests
    pass.

- [ ] **UX-55 — Per-game user notes** — **Candidate**, S.
  - Remaining: add a private `Notes` field to `LibraryState`, editable in Game Details
    and Game Metadata, visible in the details pane and tooltip, searchable, and exposed
    as `library note` in the CLI. Keep provider metadata and user notes separate.
  - Done when: notes survive library refreshes and portable profiles, search by note
    text works, clearing a note removes it, and migration/roundtrip tests pass.

- [ ] **UX-56 — Frame-time graph and profiler overlay** — **Candidate**, M.
  - Remaining: extend the FPS/status overlay with a rolling frame-time graph and
    p50/p95/p99/dropped-frame statistics, optional per-stage CPU/GPU/audio lines, and
    persisted position/opacity/size. Keep the steady-state path allocation-free.
  - Done when: the overlay renders a stable graph at 60/120 Hz without changing frame
    hashes or adding steady-state allocations, the statistics match `FrameTiming`, and
    the toggle/position persist.

- [ ] **UX-57 — Per-game all-settings page** — **Candidate**, M.
  - Remaining: add a per-game properties page that shows global values and allows
    overrides for the safe subset (renderer, output resolution, filter, aspect, vsync,
    audio device/volume, input devices); extend `GameProfiles` or add an override map
    with explicit "use global" and "reset" actions. Keep theme, UI scale, and paths
    global. Add CLI `settings game show|set|clear`.
  - Done when: a game can override the named settings without changing global settings,
    clearing restores the global value, precedence is tested, and the library/details
    page reports active overrides.

- [ ] **UX-58 — Library compatibility column and filter** — **Candidate**, S.
  - Remaining: surface the existing compatibility grade/status in the library as an
    optional column/card badge, filter, and sort; keep unknown/peer status and the
    existing `GameCompatibility` mapping unchanged. Add CLI `library list --compat`.
  - Done when: the library shows and filters playable/unplayable/unknown grades, the
    catalog and boot behavior are unchanged, and mapping/filter/sort tests pass.

- [ ] **UX-59 — Visual patch creator** — **Candidate**, M.
  - Remaining: add a small editor for the per-game patch document covering type
    (IPS/BPS/xdelta3/RAM), path/code, name, group, author, notes, and order; validate
    against the clean image and export/import the document. Reuse the `UX-51` parser and
    validator so there is one source of truth.
  - Done when: a user can create a patch entry from a selected IPS/BPS file or a RAM
    code, validate it against the clean image, and save it without editing JSON;
    malformed or mismatched patches are rejected with typed errors.

### 2.8 P2/P3 — Additional 5DO-native features

These come from the 5DO platform and preservation review, not RPCS3 parity. `UX-60` is
the strongest preservation candidate; `UX-61`/`UX-62` are library quality-of-life; the
rest are bounded input, audio, netplay, and developer candidates.

| ID | Gap |
|---|---|
| `UX-60` | 5DO can boot and verify a physical disc, but it cannot rip one. |
| `UX-61` | The library tracks played/unplayed and favorites, but not completion status or a Continue shelf. |
| `UX-62` | Per-game states, screenshots, recordings, cheats, patches, and covers have no size view or scoped cleanup. |
| `UX-63` | Lua scripts and the input recorder exist, but there is no live per-button turbo or macro binding. |
| `UX-64` | Fast-forward and slow motion do not preserve audio pitch; there is no time-stretch stage. |
| `UX-65` | The CLI cannot control a running desktop session; external tools have no IPC surface. |
| `UX-66` | Netplay is limited to two players; the 8-port PBUS model is unused online. |
| `UX-67` | Device state is visible only through CLI traces, not a live read-only inspector. |
| `UX-68` | There is no interactive debug transport for 3DO homebrew; CLI tracing is one-shot. |
| `UX-69` | Lobby and relay traffic, including chat, are unencrypted in the prototype. |
| `UX-70` | CEL traces and frame dumps can be inspected but not replayed deterministically. |
| `UX-71` | Gamepad bindings are global; mixed devices cannot keep separate mappings. |

- [ ] **UX-60 — Disc ripper and DAT verification** — **Candidate**, L.
  - Remaining: add `disc rip <drive>` and **File > Rip Disc...** to read data and CD-DA
    tracks from an attached optical drive with read retries, write ISO or BIN/CUE with
    track metadata, and verify the result against the configured Redump/No-Intro DAT.
    Reuse the physical-disc source, `DiscImageWriter`, `DiscHealthCache`, and
    `disc verify`. Require an explicit user action for copyrighted media; never upload
    automatically.
  - Done when: a physical 3DO disc rips to a playable ISO or BIN/CUE, the data and audio
    tracks match the disc TOC, the output boots to the same 600-frame hash/PC as a
    reference image, DAT match/mismatch is reported, and synthetic-source tests plus
    docs cover the path.

- [ ] **UX-61 — Game completion tracking and Continue shelf** — **Candidate**, S.
  - Remaining: add `CompletionStatus` (`Unset`, `Playing`, `Completed`, `Abandoned`) and
    `CompletedAtUtc` to `LibraryState`; show badges and filters in the library, expose
    them in Game Details and CLI `library completion`, and add a **Continue** row that
    boots the most recent game with its newest manual slot or autosave.
  - Done when: status persists and migrates, badges/filters/sort work, Continue boots
    the last game and state in one action, and roundtrip/precedence tests pass.

- [ ] **UX-62 — Per-game data cleanup and disk usage** — **Candidate**, M.
  - Remaining: add **Manage Game Data...** (Game Details/context menu) showing the size
    of save states, screenshots, recordings, cheats, patches, covers, and metadata, with
    scoped deletion, open-folder, and orphan cleanup for removed games. Add CLI
    `library data --game` and `library clean --dry-run`.
  - Done when: sizes match on-disk data, deletion is confirmed and scoped, orphan
    cleanup is dry-run first, and path/refusal/migration tests pass.

- [ ] **UX-63 — Turbo/autofire and macro bindings** — **Candidate**, M.
  - Remaining: add per-player/per-button turbo (2-30 Hz, hold/toggle), macro sequences
    recorded from the input recorder/timeline and replayed at frame boundaries, profile
    persistence, and Input Bindings UI. Define the RetroAchievements hardcore policy
    (disable or warn) and do not change frame determinism when disabled.
  - Done when: turbo and macros work in-game and survive profile roundtrip/state
    load/netplay rules, hardcore conflicts are enforced, and rate/edge-case tests pass.

- [ ] **UX-64 — Pitch-preserving time stretching** — **Candidate**, M.
  - Remaining: add an optional time-stretch stage for live OpenAL output at 0.5x-4x
    (WSOLA or a small pitch-preserving resampler), mute above a configurable threshold,
    and expose it in Audio settings. Emulated PCM, recordings, and audio hashes stay
    unchanged; only the live output is stretched.
  - Done when: 0.5x/2x/4x audio stays intelligible and in sync, hashes/recordings are
    unchanged, and ratio/disabled-path tests pass.

- [ ] **UX-65 — IPC control socket** — **Candidate**, M.
  - Remaining: add an opt-in local IPC server (Windows named pipe, Unix domain socket)
    with a small JSON request/response protocol for status, game, frame, paused, FPS,
    start/stop/pause/resume, save/load slot, screenshot, cheat enable/disable, and patch
    list/toggle. Local-only, token-authenticated, documented for Stream Deck/OBS/scripts.
  - Done when: a sample client can query and control a running session, remote and
    unauthenticated requests are rejected, errors are typed, and framing/auth/command
    tests pass.

- [ ] **UX-66 — Four-player netplay and spectator mode** — **Candidate**, L.
  - Remaining: extend the two-player lockstep/lobby contract to 3-4 players (and
    optionally the 8-port PBUS model) with host-relayed inputs, per-player delay,
    device assignment, reconnect, and a read-only spectator stream. Keep the 2-player
    path as the default/fast path; test with scripted bots rather than `SYS-16`
    hardware.
  - Done when: three/four peers complete a lobby session with deterministic frame
    hashes, a spectator sees the same frames without input, reconnect works, and the
    2-player path is unchanged. Document pointer-device and save-state limits.

- [ ] **UX-67 — Hardware state inspector** — **Candidate**, M.
  - Remaining: add a read-only live inspector for ARM60 registers/CPSR/mode, CLIO
    timers/interrupts, MADAM/SPORT registers, DSP state, CD state, and the memory map
    with pause/frame-step, JSON/PNG snapshot, and diagnostics-bundle attachment. Reuse
    `StateInspector`/`StateDiff`; do not add breakpoints (out of scope in §5).
  - Done when: values match `--trace`/state sections, snapshots re-open deterministically,
    and formatting/snapshot tests pass.

- [ ] **UX-68 — ARM60 GDB stub** — **Candidate**, L.
  - Remaining: add an opt-in localhost GDB remote stub for ARM60: register/memory
    read/write, exec breakpoints, continue/step, stop reasons, and `--gdb <port>` plus a
    desktop setting. Document a `gdb-multiarch` workflow; no debugger UI. Invalidate or
    fall back from JIT blocks that contain breakpoints.
  - Done when: GDB connects, reads registers/memory, sets/clears breakpoints, steps and
    continues on a homebrew ROM, JIT/interpreter stops agree, and protocol/breakpoint
    tests pass.

- [ ] **UX-69 — Encrypted netplay transport** — **Candidate**, M.
  - Remaining: add TLS for lobby HTTP/WebSocket, authenticated single-use room tokens,
    and end-to-end encryption for relay/direct input and state (or at least an encrypted
    relay). Keep an explicit opt-out for LAN debugging and document the threat model.
  - Done when: lobby and relay traffic are encrypted/authenticated, tokens cannot be
    reused across peers, an encrypted direct session works, and downgrade/refusal tests
    and docs cover the policy.

- [ ] **UX-70 — CEL frame capture and replay** — **Candidate**, L.
  - Remaining: extend `UX-53` from inspection to deterministic replay: record the CEL
    command stream plus VRAM/CLUT/SPORT snapshot and replay it without the CPU for
    GPU-parity and regression tests; reuse the `UX-53` parser and the `VID-21` comparison
    harness. Capture files should attach to diagnostics bundles and the CLI.
  - Done when: a captured frame replays to the same CPU reference at frame N, CPU/GPU
    outputs match within the `VID-21` threshold, captures are stable across runs, and the
    CLI/desktop/docs path is covered.

- [ ] **UX-71 — Per-device controller mapping** — **Candidate**, M.
  - Remaining: identify gamepads by stable device ID and keep a mapping profile per
    device/backend (XInput, DirectInput, evdev, IOKit), with a "Detect and map" wizard
    and fallback to the global profile. Preserve existing bindings and per-game profiles.
  - Done when: two different gamepads can use different mappings in the same session,
    hot-plug preserves the assignment, and migration/roundtrip tests pass.

---

## 3. Completed baseline

**v1.22.0** is the current baseline:

- **Compatibility:** 414 unique titles soaked at 30,000 frames (60,000 for known-slow
  titles), a 378-title beyond-title matrix, **375 playable**, 0 `Behind`, 0 `Regression`.
- **Desktop:** Avalonia shell with a paged library, covers, favorites, playtime, metadata
  cache, BIOS/NVRAM managers, ten save slots with thumbnails, rolling autosave/auto-resume,
  rewind/fast-forward/run-ahead, cheats, TAS movies/timelines, screenshots/gallery/GIF/WAV/
  MP4, eight-player PBUS devices, RetroAchievements, direct-IP and lobby netplay, per-game
  profiles, and nine UI locales.
- **Core:** ARM60 interpreter plus experimental JIT, CLIO, MADAM/CEL, VDLP, SPORT, DSP,
  XBUS, CD-ROM, NVRAM, Quartz state v4, exact NTSC/PAL timing, CHD/CDI/NRG/MDS/CCD and
  ZIP/7z containers, physical optical drives, and CD-DA.
- **Release:** five self-contained bundles, Linux `.deb`/`.rpm`/AppImage/Flatpak, AUR
  PKGBUILD, unsigned Inno Setup installer scaffold, and SHA-256 manifests.

Detailed current evidence is in [Status.md](Status.md), [Compatibility.md](Compatibility.md),
[TestCorpus.md](TestCorpus.md), and [KnownIssues.md](KnownIssues.md). Detailed pre-2026-12-11
history remains in git history; the checklist below is the current record.

---

## 4. Completed features

### 4.1 Compatibility, quality, and audio

- [X] **QUAL-03A** — BladeForce: Training Mission, Recon Maps, and Supply Depot reached.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03B** — Jurassic Park Interactive: Security Systems / Security Tracking opened.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03C** — Off-world Interceptor: pre-mission shop and first mission.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-03D** — PGA Tour 96: Golf Bag / Pro Info cycle and Hole 1.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **QUAL-05A** — Alone in the Dark: room exploration through 30,000-35,000 frames.
  Evidence: [TestCorpus.md](TestCorpus.md).
- [X] **AUD-01** — 10-minute Windows real-time audio soak, null and real devices, 0 drops.
  Evidence: [Performance.md](Performance.md).
- [X] **AUD-02** — Linux real-device audio soak on bare metal.
  Evidence: [Performance.md](Performance.md).
- [X] **ACC-03** — CD subcode support (2352+96 wire size, Q packing, CRC).
  Evidence: [TestCorpus.md](TestCorpus.md).

### 4.2 Core, storage, and media

- [X] **SYS-22** — Disc image conversion between ISO/BIN/CUE/CHD from the CLI.
  Evidence: [CliReference.md](CliReference.md).
- [X] **SYS-23** — Windows DirectInput/generic-HID gamepad physical validation.
  Evidence: [Compatibility.md](Compatibility.md).
- [X] **SYS-24** — CDI and NRG read-only disc images with standalone readers.
  Evidence: [KnownIssues.md](KnownIssues.md), [TestCorpus.md](TestCorpus.md).
- [X] **SYS-25** — Live CPU-clock changes at the next frame boundary.
  Evidence: [Performance.md](Performance.md).
- [X] **SYS-26** — Movie verification fixed for multi-disc/emulated frame spans.
  Evidence: [Status.md](Status.md).
- [X] **SYS-28** — Physical-disc stall verification on the re-burned CD-R.
  Evidence: [Compatibility.md](Compatibility.md).
- [X] **SYS-30** — Disc patch manager: IPS/BPS with CRC/SHA checks, atomic output, CLI and
  desktop profiles. Evidence: [DiscPatches.md](DiscPatches.md).
- [X] **SYS-32** - xdelta3/VCDIFF patch support with LZMA/DJW secondary compression,
  per-window Adler-32, application-header SHA-256 checks, `disc patch inspect`, committed
  real-encoder fixtures, and CHD sources/outputs through extract-patch-re-encode.
  Evidence: [DiscPatches.md](DiscPatches.md), [CliReference.md](CliReference.md).

### 4.3 Desktop, library, input, and accessibility

- [X] **UX-09** — Nine embedded localization catalogs, language settings, `--locale`.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-25** — Session focus behavior: pause or release input on focus loss.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-28** — Metadata providers and media cache with deterministic failure handling.
  Evidence: [Metadata.md](Metadata.md).
- [X] **UX-29** — Sandboxed Lua input scripting and the input timeline.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-30** — 4DO `.4dosav` best-effort import/export.
  Evidence: [SaveStates.md](SaveStates.md).
- [X] **UX-31** — Controller preview in Input Bindings.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-32** — Display-sleep inhibition while a game runs.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-33** — Patterned GPU void bars.
  Evidence: [Video.md](Video.md).
- [X] **UX-34** — BIOS discovery and first-run offer.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-35** — `5do-cli doctor` host report.
  Evidence: [CliReference.md](CliReference.md).
- [X] **UX-36** — Startup preflight for partial extractions and missing native libraries.
  Evidence: [KnownIssues.md](KnownIssues.md).
- [X] **UX-38** — MP4 H.264/AAC video recording with an external FFmpeg.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-39** — Library 2.0: details pane, metadata lookup, facets, collections,
  hidden/random, screenshot gallery, multi-disc sets, achievement progress.
  Evidence: [UserGuide.md](UserGuide.md), [Metadata.md](Metadata.md).
- [X] **UX-40** — Compatibility panel: embedded catalog, grades, notes, recommended
  settings, apply without replacing explicit overrides.
  Evidence: [Compatibility.md](Compatibility.md).
- [X] **UX-41** — Input polish: hotkey remapping, direct gamepad hotkeys, dead zone,
  trigger threshold, stick curve, named profiles, per-game profiles, Set All/Clear All,
  optional rumble. Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md).
- [X] **UX-42** — RetroAchievements 2.0: badges, in-game overlay, remote leaderboard
  entries and official links, unofficial sets, screenshot on unlock, durable offline
  unlock and leaderboard queues, leaderboard browser. Bonus/specialty/exclusive subsets
  remain blocked by the API (see §5). Evidence: [RetroAchievements.md](RetroAchievements.md).
- [X] **UX-43** — Privacy/trust: bug-report and statistics toggles, payload preview,
  secure token storage (DPAPI/Keychain/libsecret), clear-token action.
  Evidence: [Privacy.md](Privacy.md).
- [X] **UX-44** — Accessibility/couch UI: dark/light/high-contrast themes, 100-200% scale,
  screen-reader labels/live regions, controller-only navigation, larger Deck layout.
  Evidence: [UserGuide.md](UserGuide.md), [Configuration.md](Configuration.md).
- [X] **UX-45** — Window/display QoL: remembered geometry, start-fullscreen, monitor
  selection, integer scaling, aspect presets, display-sleep inhibit.
  Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-46** — Save-state QoL: ten slots, thumbnails, names/notes, filtering/search/
  sorting, rolling autosave/auto-resume, opt-in newest manual slot, 4DO state import/export.
  Evidence: [SaveStates.md](SaveStates.md).
- [X] **UX-47** — Slow motion 0.5x/0.25x with hotkey, menu, quick-menu button, audio mute,
  hardcore/netplay blocking. Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-48** — RAM search/freeze and persisted scan documents; CLI `cheat search`.
  Evidence: [Cheats.md](Cheats.md), [CliReference.md](CliReference.md).
- [X] **UX-49** — Screenshot extras: tags/notes, PNG/JPEG/WebP, gallery filters/export/
  compare/delete, GIF/WAV/MP4. Evidence: [UserGuide.md](UserGuide.md).
- [X] **UX-50** — TAS multi-player movie editor, input recorder/timeline for players 1-6.
  Evidence: [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md).

### 4.4 Video and presentation

- [X] **VID-16** — VDLP pixel formats 0RGB1555, RGB565, XRGB8888.
  Evidence: [Video.md](Video.md).
- [X] **VID-17** — Void-area patterns: checker, grid, scanline brushes.
  Evidence: [Video.md](Video.md).
- [X] **VID-18** — Automatic blank-border crop with 25% edge limit and hysteresis.
  Evidence: [Video.md](Video.md).
- [X] **VID-19** — Opt-in true-2x CEL high-resolution spike; residual tracked by `VID-20`.
  Evidence: [HighResolutionCelResearch.md](HighResolutionCelResearch.md).
- [X] **VID-22** — High-refresh frame interpolation.
  Evidence: [Video.md](Video.md), [Performance.md](Performance.md).

### 4.5 Netplay

- [X] **NET-01** — Direct-IP netplay: TCP handshake/state transfer, UDP delay lockstep,
  reconnect, CLI host/join, desktop dialog, 36,000-frame and packet-loss evidence.
  Evidence: [NetplayProbe.md](NetplayProbe.md), [UserGuide.md](UserGuide.md).
- [X] **NET-03** — Netplay social QoL: chat (desktop window/OSD, CLI stdin relay),
  Good/Fair/Poor quality, handshake RTT, delay recommendation, fresh-session and reconnect
  automatic delay negotiation, invite links.
  Evidence: [Lobby.md](Lobby.md), [UserGuide.md](UserGuide.md), [CliReference.md](CliReference.md).

### 4.6 Platform and release

- [X] **PLAT-02** — Linux x64 GPU presentation, 1920x1080 sharp-bilinear probe.
- [X] **PLAT-03** — macOS arm64 runtime validation.
- [X] **PLAT-04** — Windows/Linux arm64 hardware validation.
- [X] **PLAT-07** — Frontend NativeAOT audio validation.
- [X] **PLAT-08A** — Vulkan Linux surfaces and device selection.
- [X] **PLAT-09** — Full PAL library validation.
- [X] **PLAT-10** — Real-machine acceptance on the bare-metal Linux host.
- [X] **PLAT-11** — Linux evdev gamepad validation and fixes.
- [X] **PLAT-12** — Linux display-sleep inhibit.
- [X] **PLAT-13** — Linux desktop exit segfault fix.
- [X] **PLAT-14** — macOS native Metal surface.
- [X] **PLAT-15** — macOS GPU runtime packaging.
- [X] **PLAT-16** — macOS OpenAL live-switch fix.
- [X] **PLAT-18** — macOS NoMac release gate.
  - Platform evidence: [Compatibility.md](Compatibility.md) §10, [Performance.md](Performance.md),
    [BuildAndTest.md](BuildAndTest.md) §7.2.
- [X] **REL-06** — Software-center/AppStream metadata.
  Evidence: [LinuxDistribution.md](LinuxDistribution.md) §5.2.
- [X] **REL-07** — AppImage update metadata.
  Evidence: [LinuxDistribution.md](LinuxDistribution.md).
- [X] **REL-11** — Windows app-local MSVC runtime for OpenAL Soft.
  Evidence: [ReleaseChecklist.md](ReleaseChecklist.md).
- [X] **REL-12** — Documentation and legal-claim consistency.
  Evidence: [ReleaseLegalReview.md](ReleaseLegalReview.md).
- [X] **REL-13** — License-compliance and FreeDO modified LGPL decision.
  Evidence: [ReleaseLegalReview.md](ReleaseLegalReview.md).

> **Historical note.** `REL-04` (Linux release signing) and `REL-05` (signed mirror tooling)
> were retired in 1.17.1. Current release artifacts are SHA-256-only; optional mirror
> signing is operator tooling. They are not current feature checkboxes.

---

## 5. Blocked, residual, and not planned

These are not actionable checklist items until the named condition changes. The blocked
open features `REL-14`, `PLAT-05`, `PLAT-06`, and `PLAT-17` are listed in §2 with their
status; `REL-15` waits on `UX-16`.

- [ ] **UX-42 bonus/specialty/exclusive set selection** — **Blocked by API.** The
  RetroAchievements web API has no endpoint that lists a game's subsets; scraping is not
  acceptable. Revisit if a supported endpoint or maintained mapping exists.
- [ ] **UX-16 signing/notarization** — **Blocked (certificate/account).** Windows signing
  certificate and Apple developer account are required; current artifacts are unsigned.
  Revisit when both are available and signed artifacts pass the release gate.
- [ ] **PLAT-19 native Wayland Vulkan surface** — **Blocked (Avalonia).** Avalonia 12.2
  has no officially supported native Wayland child-window/subsurface handoff. Revisit when
  Avalonia supports Wayland in the default backend.
- [ ] **SYS-16 six-player/multi-tap validation** — **Blocked (hardware).** The 8-port PBUS
  model exists; no matrix title requires it and the hardware is unavailable.
- [ ] **SYS-01 audio-only CD playback** — **Residual.** The FZ-10 BIOS CD player lists the
  TOC but transport controls remain inert; 4DO documents the same BIOS limitation.
- [ ] **CORE-01 ARM60 cycle-class** — **Residual/closed.** The panel proved frame-boundary
  phase, not a cycle-model gap.
- [ ] **CORE-04 CD command-cadence residual** — **Residual.** 11/50 panel titles still
  differ at frame 300; video/audio match.
- [ ] **CORE-05 threaded DSP** — **Closed.** DSP is ~14% of frame time; handoff/validation
  cost exceeds the work.
- [ ] **PERF-08 managed JIT** — **Closed.** The interpreter remains faster on real titles
  and is the accuracy oracle.
- [ ] **VID-01 true 640x480 / 4K internal CEL** — **Out of scope.** Open-ended 4K research;
  `VID-20` tracks the bounded 2x slice.
- [ ] **VID-19 true 2x residual** — **Residual.** Unvalidated titles may misrender bitmap/
  SPORT or framebuffer-read content; `VID-20` tracks the correction.
- [ ] **ACC-01 Road Rash long-run divergence** — **Residual.** First behavioral divergence
  at frame 600 (guest read-request ordering); no game-visible impact shown.
- [ ] **ACC-04 Jurassic Park default CEL pacing** — **Residual.** The default FreeDO CEL
  model advances the Raptor Maze ahead of the reference; `--cel-timing opera` matches.
- [ ] **BIOS-less/HLE boot** — **Out of scope for 1.x.** Requires a separate compatibility
  matrix and licence review.
- [ ] **Official Debian/Ubuntu/Fedora/openSUSE archives** — **Blocked (licence).** The
  FreeDO notice forbids commercial use without rights-holder approval; archive builders also
  need a network-free vendored source build.
- [ ] **Intel macOS** — **Dropped in 1.12.0.** The validation host is arm64 and Intel Metal
  hardware is unavailable.
- [ ] **Full 594/1,371-image differential** — **Replaced** by the 414-title unique corpus;
  `TEST-09` is the accepted baseline.
- [ ] **Top-100 audit and hardware ROM suite** — **Replaced** by the 378/50-title panels,
  the differential oracle, the 3,013-test suite, and fuzz targets.
- [ ] **WebAssembly/browser, Android/iOS, Raspberry Pi, libretro core** — **Out of scope**
  for the desktop product; Steam Deck is covered by the Linux packaging path (`REL-10`).
- [ ] **Full debugger UI** — **Out of scope for 1.x**; CLI tracing/disassembly/diagnostics
  remain.
- [ ] **Custom shader pipeline, Discord Rich Presence, cloud saves** — **Not planned for
  1.x.**
- [ ] **3DO M2** — **Different console**, not a 5DO feature; see
  [Creating a 3DO M2 core](Create3doM2Core.md) for the research and design record.
- [ ] **Video CD / Photo CD add-ons** — **Out of scope**; no reference support.
- [ ] **Crash 'n Burn (Japan)** — **Residual.** The Japan dump/BIOS pair is the limit; USA/
  Korea work.
- [ ] **DeathKeep / Kingdom gameplay** — **Residual.** Both match the reference's black/
  title screen; no known input reaches gameplay.
- [ ] **480i real-title validation** — **Blocked (no title/capture).** Only synthetic
  processor tests exist.
- [ ] **Texture replacement / HD texture packs** — **Not planned as an RPCS3-parity
  item.** RPCS3 0.0.43 has no user texture replacement or texture dumping; its texture
  cache is internal. Revisit only with a 3DO CEL pack format, a title panel, and an
  evidence path.
- [ ] **Deep playthrough of all 378 titles** — **Beyond the compatibility claim.** The
  soak is not a scripted full-game completion.

---

## 6. Execution order

1. **Compliance and evidence:** `REL-14` runs in parallel as an external review. Keep the
   completed 414-title `TEST-09` baseline current before changing emulation behavior; the
   1,371-image tier stays deferred.
2. **Release and packaging:** publish `REL-08`/`REL-10`; `REL-09` repository/sandbox tooling
   is shipped with physical gamepad/audio acceptance remaining. Start `REL-15` only after
   `UX-16` signing is available.
3. **Product quick wins:** complete — `UX-40`, `UX-41`, `UX-43`, `UX-48`, `UX-50`.
4. **Library 2.0:** complete — `UX-39`.
5. **Accessibility and couch play:** complete — `UX-44`.
6. **RetroAchievements 2.0:** complete — `UX-42`; bonus subsets blocked by API.
7. **Netplay:** `NET-02` certificate renewal and fresh two-NAT acceptance. `NET-03` complete.
8. **Rendering:** `VID-20` true-2x completeness first, then `VID-21` GPU CEL as a bounded
   probe.
9. **Media/preservation:** `SYS-29` real MDS/CCD evidence. `SYS-31`'s ODE
   device/CLI path is shipped; desktop root wiring and a real ODE-aware homebrew
   acceptance run remain. `SYS-30` and `SYS-32` disc patches are complete.
10. **Platform evidence:** `PLAT-06`, `PLAT-17`, and `PLAT-05` when the named hardware is
    reachable. `PLAT-19` stays blocked on Avalonia Wayland support.
11. **RPCS3-benchmark UX:** `UX-51` runtime game patches is the highest-value addition
    after the current rendering/media work; `UX-52`/`UX-53` are developer tools,
    `UX-59` is the visual patch creator that follows `UX-51`, and `UX-54`-`UX-58` are P3
    polish. None changes emulation behavior.
12. **5DO-native candidates:** `SYS-32` xdelta3/VCDIFF support is complete;
    `UX-60` disc ripper, `UX-61` completion tracking, and `UX-62` per-game data cleanup
    are the strongest product candidates; `UX-63`-`UX-71` are bounded input, audio,
    netplay, and developer candidates.

**Stop rule:** do not start P2/P3 product work while a P0 compliance item, P1 platform
smoke, or packaging gate is failing.

---

## 7. Reference strategy

| Reference | Role | Use it for |
|---|---|---|
| `References/opera-libretro-master` | Timing/behavior oracle | CD-ROM, DSP, peripherals, SWI HLE, boot ROM, accuracy fixes |
| `References/4DO-master` | Compatibility oracle | Game database, fix flags, known-bad titles, UI behavior |
| `References/fourdo-code-r389-trunk` | **Duplicate of 4DO-master** | Byte-identical 4DO 1.3.2.4 snapshot; no separate regression track |
| `References/FourDO Ported` | Porting notes/code | 4DO-to-C# mapping and conventions |
| `References/freedo-master` | Original core reference | FreeDO quirks, ARM/CLIO/MADAM/DSP baseline; core-only |
| `References/CPP_SimpleGui` | Opera test harness | Differential runs and reference captures |
| `References/Docs`, `Docs2`, `Docs3` | Hardware/SDK documentation | ARM60, 3DO, CD-ROM, VDLP, Portfolio |
| `References/Aaru` | Disc-image format reference | MDS/MDF, CCD/IMG/SUB, CDI/NRG edge cases |
| `References/cdirip`, `References/libcdio` | Optical-format references | CDI layout, track/sector parsing |
| `References/RMG-master`, `References/rpcs3-0.0.43` | UX benchmarks only | Library, profiles, patches, packaging, video |

**Rules:** port behavior, not code; one reference per change; tests first; preserve
determinism; keep the core single-threaded by default; do not anchor to Opera bugs; do not
ship copyrighted BIOS/game content; document intentional divergence in `PortingNotes.md`.
Aaru/cdirip/libcdio are format references only: implement parsers in-tree and cover them
with representative and malformed-input tests; do not copy code or ship binaries.

---

## 8. Verification commands

```powershell
# Build, test, format, static analysis
dotnet build 5DO.sln -c Release
dotnet test 5DO.sln -c Release
dotnet format 5DO.sln --verify-no-changes --no-restore
jb inspectcode 5DO.sln --severity=WARNING --no-updates --no-build --output=inspectcode.sarif

# Documentation
python -m mkdocs build --strict

# Frontend smoke
dotnet run --project src/FiveDo.Frontend.Avalonia -c Release -- --smoke-test
```

```powershell
# Native platform runtime (macOS arm64, Linux arm64, Windows arm64)
gh workflow run platform-runtime.yml

# Release bundles
pwsh -NoProfile -File packaging/package-bundle.ps1

# Full-library soak (TEST-09; optional/deferred)
python tools/full-library-soak.py --jobs 4 --timeout 1800 --out results
python tools/full-library-soak.py --status --out results
```

```bash
# Linux packages, AppImage, Flatpak, checksums
bash packaging/linux/build-deb.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-rpm.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-appimage.sh --bundle artifacts/bundle/linux-x64 --name 5do-x86_64.AppImage
bash packaging/linux/build-flatpak.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64
bash packaging/linux/build-flatpak-repo.sh --bundle artifacts/bundle/linux-x64 --rid linux-x64 \
  --repo-url https://example.invalid/5do --output artifacts/flatpak-repo
```

---

## 9. Evidence and history

- [Status.md](Status.md) — current release state, gates, and dated evidence.
- [Compatibility.md](Compatibility.md) — supported set and platform evidence.
- [CompatibilityComparison.md](CompatibilityComparison.md) — 378-title matrix.
- [BeyondTitleEvidence.md](BeyondTitleEvidence.md) — per-title captures and failure reasons.
- [TestCorpus.md](TestCorpus.md) — test inventory and dated batches.
- [KnownIssues.md](KnownIssues.md) — current limitations and residuals.
- [Performance.md](Performance.md) — timing, GPU, and platform measurements.
- [BuildAndTest.md](BuildAndTest.md) — build, test, publish, and platform runbooks.
- [ReleaseChecklist.md](ReleaseChecklist.md) — release gate.
- [ReleaseLegalReview.md](ReleaseLegalReview.md) — licence decision and channel eligibility.
- [Lobby.md](Lobby.md) — netplay lobby protocol and validation.
- [NetplayProbe.md](NetplayProbe.md) — direct-IP netplay evidence.
- [RetroAchievements.md](RetroAchievements.md) — achievement client, leaderboards, limits.
- [DiscPatches.md](DiscPatches.md) — IPS/BPS/xdelta3 patch behavior and evidence.

Detailed pre-2026-12-11 history is retained in git history. New work belongs here; a
completed item moves from §2 to §4 when its done-when line is satisfied and its evidence
is recorded. Blocked/residual decisions stay in §5 until their revisit condition changes.
