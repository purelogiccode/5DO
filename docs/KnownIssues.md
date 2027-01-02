# Known Issues

**Unreleased on `master` (2027-01-02):** after v1.28.3, `master` adds the 3DO M2
sibling-core integration and performance passes plus a full-codebase deep-review fix
pass (4,248 tests, 276 M2 tests). No release tag has been created for those changes;
save-state formats, recorded compatibility baselines, and the known issues below carry
forward unchanged.

**Snapshot:** 2026-12-27, v1.28.3. The 1.28.3 maintenance release fixes the desktop
DirectInput enumeration-worker shutdown failure (#71391) and the CLI `--hardware-dump`
failure when trace writers were already closed (#71386), and updates CHDSharp 1.7.10,
Meziantou.Analyzer 3.0.365, and Roslynator.Analyzers 5.1.1. The 1.28.2 release fixes
ReShade overlay mouse input on the default Windows DXGI flip-model OpenGL path (#34) by
keeping the local `opengl32.dll` proxy's WGL drawable as a visible child of the Avalonia
top-level at the
game-surface bounds behind the flip-model present window, so ReShade resolves its render
HWND with `EnumChildWindows` and maps cursor coordinates with `ScreenToClient`; the
window procedure also uses `DefWindowProcW`. The 1.28.1 maintenance release changes Escape to a
three-step shortcut (exit fullscreen and pause, stop the game and open the library, then
close 5DO), fixes save/load while the core thread is stopping (#71232) across
save-state/dialog/IPC paths, catches CHD/sector read failures during netplay disc hashing
(#71195) with a Netplay error dialog, and confirms the OpenAL shutdown warning (#71231)
is routed through `WithoutBugReport()`. The 1.28.0 release adds the native Windows OpenGL
child surface with DXGI flip-model presentation (`WGL_NV_DX_interop`, WGL fallback, and
local ReShade-style `opengl32.dll` proxy support), the `--library` launch flag, frame
submission before rewind/host capture work, background DirectInput hot-plug enumeration,
and review fixes for IPC framing, orphan cheat cleanup, secure-token process handling,
and soak/true-2x tooling. The 1.27.0 release added editable
`game-configs/<GAMEID>.json` per-game files with loose release seeds and seed-revision
updates, per-game save-state/autosave directories with legacy migration, expanded
per-game emulation overrides, -512..512 ms audio sync, and the Street Fighter II
`16,8,16,8` overscan recommendation, plus the architecture-hardening pass and final
deep-review fixes. The 1.26.0 release adds four-player netplay with
read-only spectator slots and encrypted transport (lobby protocol v2, signed UDP control,
challenge-response relay authentication, and optional `--netkey` direct-IP
authentication), an opt-in loopback ARM60 GDB stub, Windows Direct3D 11 GPU zero-copy
MP4 recording through Media Foundation hardware H.264 encoders with FFmpeg fallback, and
hardened TAS movie editing/verification/desktop playback, alongside netplay reconnect
accounting and hardening fixes. It carries the 1.25.1 deep-review fixes, the unsigned
Windows x64/arm64 setup installers with association backup/restore and setup-installer
update fallback, and the per-game overscan crop overrides and right-click library
settings menus. GPU MP4 recording is Windows-only and still requires FFmpeg for AAC
muxing; OpenGL/Vulkan/Linux/macOS GPU capture paths remain follow-up work. The desktop
lobby dialog remains the two-player default path; three/four-player and read-only
spectator selection are exposed through the CLI and protocol core. The 1.25.1 release
fixed data-safety, emulation, audio, frontend lifecycle, input, networking, and packaging
defects on top of 1.25.0. The 1.25.0 release added stable
per-device controller mapping profiles with player assignment, hot-plug preservation,
global fallback, and the Detect and map wizard (schema 16); live OpenAL endpoint
hot-plug/Bluetooth reconnect recovery with default-device fallback and OSD/log notices;
curated AutoBahn Tokio and Eye of Typhoon timing/overscan recommendations; the
arbitrary-CEL fast path; older-Windows Direct3D 11 shader compilation; and unique
same-frame screenshot names. The 1.24.0 release
added verified automatic updates with rollback, the read-only hardware inspector, the
visual patch creator, safe per-game settings, the reorganized menus, and macOS
presentation/App Nap and save-slot/startup hardening. The 1.23.0 release added in-memory
runtime game patches, configurable MP4/GIF recording, private per-game notes, the local
IPC control socket, and CEL profiling. The 1.22.0 release added source-paced VRR
presentation, a paged 30/100 game library with a cache-first first page, and fixes the
welcome-guide BIOS folder crash (#70891), the cover-cache clear warning during an active
download (#70885), and expected non-3DO disc errors filing bug reports (#70847). The
1.21.3 disc-browser maintenance release fixes the Opera file-system names that retail
discs store with a forward slash (`hot/cold.cel`, `02_mainMenu/100`), accepts fully filled
directory blocks that omit the end-of-block marker, skips deleted records, keeps repeated
names in one directory with a ` (2)` suffix instead of rejecting the disc, and recovers a
lost OpenGL context in place instead of filing a bug report. The 1.21.2 archive-scan
maintenance release stops the library from decompressing a whole ZIP/7z image to read its
game ID, uses one exact-size buffer when an entry is opened for play, and reports
extraction guidance instead of an unhandled `OutOfMemoryException` (#70764-#70770). The 1.21.1 release fixed
Windows DirectInput gamepads, staged large libraries, improved expected lobby errors,
enabled 640x480 presentation for new desktop settings, and removed the emulation-health
badge. The 1.21.0 feature release added desktop lobby netplay to **Netplay > Host Session...**
and **Join Session...**: room codes, automatic punching with relay fallback, forced relay
or direct-only transport, room close on stop, and reconnect. The shared server now lives
in the separate **GameLobby** repository; 5DO keeps the client protocol and
`FiveDo.LobbyProbe`. The 1.19.0 direct-IP
netplay and the 1.18.x releases remain: direct-IP netplay with TCP state transfer, UDP
lockstep, reconnect, a desktop host/join dialog, and the `5do netplay host|join` CLI; the
1.18.x releases added read-only Alcohol MDS/MDX and CloneCD CCD/IMG/SUB images, optional
H.264/AAC MP4 recording through an
external FFmpeg, one-click FFmpeg installation, high-refresh frame interpolation,
patterned GPU void bars, and live CPU-clock changes. It retains the 1.17.x rolling autosave
with validated startup resume and ZIP/7z ISO/BIN/CUE+BIN containers, the `disc audio`/`disc
verify` diagnostics, physical CD-DA and read-error recovery, the Steam Deck first-run
setup, Arcade CRT filter, Windows physical optical-drive discovery, JIT soft-reset, and
single-pad PBUS fixes.

The 1.17.1 release fixed the malformed-ZIP library refresh, unobserved OpenGL framebuffer
fallback, and slow stop reporting, and removed Linux GPG signing/keyring publication in
favor of `SHA256SUMS`-only validation. The 1.14.2 release fixed the Windows app-local MSVC runtime,
AppImage update metadata, cover-catalog HTTP
fallback, and expected-condition bug reports. The 1.14.1 deep-review release fixed CHD
Mode 2 sectors, crop dimensions, persistence, and shutdown races. The list below remains
the supported
corpus and prototype-state record. Jurassic Park Interactive reaches the in-park Raptor
Maze and SECURITY BREACH outcome, with a default-CEL-pacing residual; CDI and NRG disc
images, the Windows OpenAL bundle
fix, RetroAchievements with a managed rcheevos engine, save-state hit persistence,
3DO hashing, a durable offline unlock queue, hardcore rules, rich presence,
leaderboards, and OSD notifications, the `FiveDo` apphost rename, deferred/ReadyToRun
startup, the fullscreen pause/Escape flow, and the loading overlay, on top of the
v1.9.1 nine UI catalogs, reversible
locale switching, the two-step Escape pause/quit shortcut, external metadata and manual
media, physical optical-drive boot, Windows DirectInput/HID gamepads, the controller
preview, automatic blank-border crop, display-sleep inhibition, Lua input scripting, the
input timeline, and best-effort 4DO `.4dosav` import/export. The v1.8.0 MMPX 2x and
Catmull-Rom bicubic filtering, 5:4/16:9/16:10/21:9 aspect presets, and the .NET 11 /
C# 15 toolchain remain. This list covers the supported local corpus and the current
prototype state. It is not a compatibility guarantee.

**Release scope:** v1.0.0 ships with these known issues documented; full-race completion,
extra title scripts, M13.5/M13.6 visual/high-resolution review, M14 research, Pi, and
the optional JIT are post-1.0. arm64 runtime smoke and unsigned installers were added
after 1.0 (2026-11-10). See
[`ReleaseChecklist.md`](ReleaseChecklist.md). **As of 2026-11-02 v1.0.0 is published on
GitHub**: the source is tagged `v1.0.0`, the unified Windows/Linux/macOS x64 bundles and
checksums are attached, and legal/attribution sign-off is recorded.

## 3DO M2 sibling core (merged into `master`, 2027-01-01)

The pure C# `FiveDo.M2` core is merged into `master` and integrated into the 5DO
desktop UI, CLI, library scanner, diagnostics, and release-bundle workflows (current
`master`: 276 M2 tests, 4,248 solution tests, state version 31); the 3DO issues above
remain unchanged. The 2027-01-02 `M2-B` performance gate is closed: the Phase-5 sweep
put every gated Konami scenario at 1.3176x-2.6372x median real time on the reference
host, and the two post-gate passes at `5e634b85`/`d153ff87` moved the range to
1.3564x-2.9034x (worst single run 1.3318x). See
[Compatibility.md](Compatibility.md) §10.41 and [Create3doM2Core.md](Create3doM2Core.md).

- **5DO integration:** desktop access starts with **File > Boot 3DO M2 Set...**
  and runs inside the unified `MainWindow` emulation view (BGRA bitmap presenter with
  header pause/stop, 10 save slots, screenshots, Escape handling, automatic NVRAM
  persistence, keyboard/mouse light gun, and a fixed first-controller gamepad mapping).
  The CLI adds `m2 info|verify|run|smoke|slots|nvram|state inspect` with state/frame/
  audio/NVRAM options. M2 entries appear in the library when the scanner finds a valid
  M2 ROM ZIP and a matching set disc folder (for example `polystar.zip` plus
  `polystar/*.chd`; clone discs can pair with a parent ROM ZIP; home prototypes pair
  with a `3do_m2.zip`). **Emulation > 3DO M2 Input...** manages remappable
  `M2InputConfig` keyboard/gamepad bindings, named profiles under
  `<data>/m2-input-profiles`, home pad/pod configuration, and an optional DIP override;
  **Emulation > 3DO M2 Manager...** manages the ten save slots and NVRAM files/reset.
  Only player 1 pad bindings drive the board, and the frontend maps light-gun pointer
  input but does not yet synthesize mouse/stick/wheel/glasses/keyboard pod input frames.
  The CLI adds `m2 autosave path|reset`, `m2 diagnostics [--out report.json]`,
  `--input-script` M2 scripts, and rolling `--autosave-in`/`--autosave-out` states;
  desktop diagnostics bundles include `m2.json`, `m2-state.bin`, and the M2 frame when
  an M2 session is active. Both apphosts embed the M2 core in release bundles, every
  bundle ships `docs/M2-Notices.md`, and `FiveDo.Cli selftest` runs six media-free M2
  checks that bundle workflows require; local win-x64 and linux-x64 bundle smoke
  passed, and CI run
  [`53161696145`](https://github.com/purelogiccode/5DO/actions/runs/53161696145) passed
  on `c7bb66fb` with all five bundle builds (M2 selftest checks in the Windows/Linux
  bundle gates and `docs/M2-Notices.md` validation), Linux packages, and platform
  runtime validation. Tagged release publication/final five-bundle evidence and deeper
  M2 title work remain open (`M2-D`/`M2-A` in
  [ImplementationPlan.md](ImplementationPlan.md) §2.9). The 2027-01-02 `M2-B` final
  acceptance sweep closed with all 13 gated scenarios at 1.3176x-2.6372x median real
  time (worst single run 1.3056x), unchanged hashes/checksums, a committed final baseline
  JSON, passing win-x64/linux-x64 bundle smoke, and desktop runner pacing of 1.0002x
  (Polystars) and 0.9920x (Total Vice) with 0 dropped samples/0 underruns on OpenAL
  Soft's null device; post-gate passes `5e634b85`/`d153ff87` improved the range to
  1.3564x-2.9034x median (worst single run 1.3318x).
- **Arcade depth:** Total Vice AAB/JAD/UAC regional dumps stop at the same solid-green
  screen as MAME; World Soccer Championship JAA stops at DEVICE CHECK; Battle Tryst and
  Heat of Eleven still need longer gameplay/audio and remaining service-menu pages;
  arcade NVRAM/EEPROM defaults, persistence, and reset-to-default tests are incomplete
  (owned by `M2-A`; home SplitterJr/RTC EEPROM stays under `M2-E`); Heat of Eleven
  moving-gameplay audio parity needs frame-exact MAME input injection. The per-title
  checklist is in [ImplementationPlan.md](ImplementationPlan.md) §2.9.
- **Cross-platform performance/pacing:** `M2-B` and both post-gate passes measured only
  win-x64 on the reference host (Ryzen 9 7900). `win-arm64`, `linux-x64`, `linux-arm64`,
  and `osx-arm64` M2 benchmark/pacing results are not yet recorded; with the tightest
  gated scenarios at ~1.33x headroom, those platforms need evidence before claiming
  real-time parity (tracked as an `M2-D` item).
- **Performance:** the 2027-01-02 `M2-B` gate is closed on the reference host (Ryzen 9
  7900, Windows 11, .NET 11): the Phase-5 sweep ran all 13 gated scenarios at
  1.3176x-2.6372x median real time (worst single run 1.3056x), with cold boot-to-window
  passes at 1.7579x-2.3840x and unchanged frame hashes/checksums; after the two
  post-gate passes below, the latest medians are 1.3564x-2.9034x (worst single run
  1.3318x). The desktop `M2SessionRunner` pacing check kept
  real-time field and audio rates with 0 dropped samples/0 underruns for Polystars and
  Total Vice, but used OpenAL Soft's null device because the automated Windows session
  exposes no default playback endpoint; a real-device desktop M2 audio soak was not run
  (tracked as an `M2-D` item).
  Deferred performance work is optional cross-block superblock/direct-call linking;
  native fallback was rejected by G2. A post-Phase-5 optimization pass at commit
  `5e634b85` improved 12 of 13 gated scenarios by 0.5-6.4% over the Phase 5 medians
  (1.3408x-2.7817x; Polystars B within noise) and cut synthetic solid TE from 26.39 ms to
  10.32 ms and textured point TE from 9.28 ms to 5.35 ms. A second pass at commit
  `d153ff87` improved 12 of 13 scenarios by 0.4-7.8% further (latest range
  1.3564x-2.9034x; worst single run 1.3318x) and lowered synthetic medians to CPU
  53.73 ms (~169.2 MIPS), solid TE 9.70 ms, textured point TE 5.25 ms, and machine
  538.00 ms / 5.636x, all with unchanged frame hashes/checksums and state version 31. A
  third pass at commits `488dc39b`/`29f4870d` (generic `WalkEdgesCore` destination
  dispatch, zero-length span skip, point perspective blend 1/3 kernels, depth-specialized
  bilinear readers, compressed TEXLOAD full-word constant runs, DSPP inline data-RAM
  paths, and normal-instruction abort-poll removal) measured paired TC0 gains of 3.2-5.9%
  on the gameplay windows; its raw five-run sweep ran under an unrelated active host batch
  (`XGrid` core-select plus builds), so absolute medians were depressed ~5-10% (raw
  1.26x-2.68x, synthetic CPU 59.17 ms / ~153.7 MIPS) although all checksums and
  byte-identical save states were preserved.
- **TE/hardware limits at MAME parity:** `long` and `point` vertex formats throw
  `NotSupportedException`; LOD/linear/quasi-trilinear filters, some expansion/ALU/Z
  status details, and TE timing/DMA/cache are not modeled beyond MAME; remaining CDE
  register/blocking quirks and VDU PAL/vertical-interpolation refinement are open.
- **Home track:** physical/signed MicroCard and PCMCIA card media validation and
  persistence, host-side pad audio routing, and home EEPROM/NVRAM behavior remain open.
  Unsigned `multimega`, `poly-wip4`, and `shootr2d` stop at the retail-RSA `Please Wait`
  screen; Oldsmobile disc 2 is partially mapped; `imsa racing.chd` has a documented
  16-byte dump offset and Oldsmobile disc 1 is missing/nodump. An owner decision on the
  unsigned-prototype RSA path (signed-media-only scope vs. approved investigation) is
  pending in [ImplementationPlan.md](ImplementationPlan.md) §2.9 `M2-E`.
- **Licensing/media boundary:** ROMs, BIOS images, CHDs, prototype discs, and local
  captures are never committed; tests needing them are media-gated and skip cleanly.
  MAME BSD-3-Clause code is audited/ported; MiSTer GPL-3 RTL/helpers and Portfolio OS
  source are behavioral references only.

## Lobby prototype (v1.21.3; protocol v2 2026-12-17)

- The lobby is a prototype. Rooms and tokens are in memory only; restarting the service
  drops every room.
- The desktop lobby is available from **Netplay > Host/Join Session** and remains the
  two-player default path, now encrypted end to end and using the TLS room secret for
  authentication. XGrid has its own netplay client in the XGrid repository; a recorded
  cross-emulator session remains. Three/four-player and read-only spectator sessions
  are available from the 5DO CLI and shared protocol v2; the desktop multi-slot/spectator
  UI remains future work. Direct-IP CLI sessions support matching `--netkey` 256-bit
  pre-shared keys; `--plaintext-lan` remains the explicit LAN-debug opt-out.
- Lobby protocol v2 supports 2-4 players and up to two spectators. Lobby HTTP/WS require
  HTTPS/WSS by default (`--allow-insecure-lobby` only for explicit LAN debugging); UDP
  control datagrams are HMAC-signed/replay-protected and TCP relay connections use
  one-time challenge/HMAC proofs, so tokens are not reused across peers or sent over the
  relay. 5DO control/state/game/chat traffic is encrypted with P-256 ECDH + AES-256-GCM
  authenticated by the TLS-issued room secret. The relay sees ciphertext, while the
  lobby service itself is trusted to issue and not log that secret. Direct-IP sessions
  have opportunistic ECDH encryption; use matching `--netkey` for pre-shared peer
  authentication or `--plaintext-lan` as the explicit LAN-debug opt-out.
- Pointer devices, light guns, trackballs, and PBUS peripheral chains are not transmitted
  online; only digital controller states per player slot cross the wire. Save-state
  transfer is host-to-peer at join/reconnect; pause, rewind, fast-forward, run-ahead,
  and in-session state loading remain disabled. Spectators are read-only and receive no
  input/device state. Per-player delays and PBUS slot mapping are negotiated/assigned in
  the session core; a reconnect rebases a peer onto a fresh host state snapshot.
- The Cloudflare Free plan cannot enforce the requested 30-requests/1-minute edge rule.
  The app enforces 5 room creates, 20 joins, 10 signaling upgrades, and 120 total requests
  per IP per minute; `/healthz` is exempt.
- GameLobby stores dashboard metrics and admin data in SQLite; room state is still
  in-memory. There is no account system, moderation, or matchmaking. The
  `lobby.purelogiccode.com` origin certificate is issued and auto-renewed by
  CertifyTheWeb (Let's Encrypt HTTP-01) and rebound to IIS automatically.
- The reconnect finish race is fixed: a normal bye no longer aborts a pending final-frame
  wait, the finishing peer answers resend requests for two seconds, and the other peer
  completes after applying that frame. `NetplaySessionTests` covers the lost-final-input
  order; the 2026-12-18 cross-NAT reconnect run passed on direct and forced-relay paths
  (room `9NJVEE`/`K4T9L5`, 3,000 frames, frame hash `0x83C07082`). Rebased joins now
  count progress from the host state frame (`NetplayReconnectAccountingTests`).
- A hard UDP blackhole no longer aborts emulation: socket sends and receives treat OS
  rejection as packet loss, the lockstep timeout ends the session cleanly, and the desktop
  opens its reconnect flow. A targeted router-level UDP blackhole of the lobby
  rendezvous/relay ports reconnected and completed 3,000 frames (room `VQVLK5`); a full
  UDP outage that also blocks DNS resolution can still fail a CLI reconnect attempt with
  a connection error.
- In-session chat is best-effort encrypted UDP. A line can still be lost under packet
  loss; control characters and terminal escape sequences are stripped before sending or
  display.

## OpenAL Windows bundles (fixed in 1.10.2)

- 1.9.x and 1.10.x bundles **before 1.10.2** contain `soft_oal.dll` but not
  `OpenAL32.dll`. Silk.NET.OpenAL loads `OpenAL32.dll`, so an installed copy with a
  system OpenAL present can fail with `The OpenAL context could not be made current`
  (bug reports 69885-69891). 1.10.2 ships both names, and `package-bundle.ps1`
  rejects a bundle without the loader-named runtime. Audio startup failures now log
  the failing path and ALC error at Debug instead of submitting a bug report.
- If you are still on an older bundle, copy `soft_oal.dll` to `OpenAL32.dll` beside
  `FiveDo.exe` and `FiveDo.Cli.exe` and restart.

## Disc containers (1.10.2)

- CDI and NRG are **read-only** container readers. `disc convert` still writes
  ISO/BIN/CUE/flat CHD; it does not emit CDI or NRG.- CDI parsing requires a valid trailing DiscJuggler descriptor. NRG parsing requires a
  valid NERO/NER5 footer and a known first metadata chunk. Files with the right
  extension but without those signatures fail with a typed `DiscImageException`.
- The readers normalize 2353/2368/2448/2449-byte raw sectors to 2048-byte user data by
  skipping the trailing error byte and/or subchannel. They do not expose the raw
  subchannel through `IDiscSource`; the CD-ROM device synthesizes Q subcode for
  READ_DATA as it does for the other containers.
- Audio-only CDI/NRG images are rejected for 3DO boot because 3DO software is CD-ROM
  based. Multi-session CDI images are parsed, but 3DO boot still begins at the first
  data track.

## Alcohol MDS and CloneCD CCD containers (2026-11-26)

- MDS/MDF, MDS v2/MDX, and CloneCD CCD/IMG/SUB are **read-only** readers. `disc convert`
  still writes ISO/BIN/CUE/flat CHD; it does not emit MDS or CCD.
- MDSSharp parses Alcohol descriptors, split `.i00`/`.001` sets, per-track pregaps,
  compressed track data, and password-less/TAGES encryption. An image whose track data
  needs a user password reports the preparation failure; there is no interactive
  password prompt yet.
- Plain raw/cooked MDS images are referenced in place. Split, subchannel-bearing,
  pregap-padded, compressed, encrypted, or MDX images are prepared into a per-source
  cache under the process temp folder; the key includes the descriptor and companion
  data-file identity plus a cache-format version. Entries older than 30 days are
  cleaned up.
- Preparing a large split, subchannel-bearing, compressed, or MDX image runs
  synchronously on the opening thread. The desktop can pause with no progress or cancel
  option while gigabytes are joined, stripped, or decoded; use the CLI or wait for the
  cache entry to be prepared.
- CloneCD descriptors are parsed by CCDSharp, including TOC-only descriptors, INDEX
  00/02+, FLAGS, ISRC, and CATALOG. The `.img` is referenced by a generated CUE. The
  optional `.sub` file is ignored because the 3DO CD-ROM device does not need subcode.
- CloneCD descriptors with `DataTracksScrambled=1` are rejected with a desramble message;
  they cannot be read as a standard raw 3DO image.
- Audio-only MDS/CCD images open at the library layer but are rejected for 3DO boot,
  matching the CUE/CHD data-track requirement.

## Localization (2026-11-14)

- The English baseline externalizes every static view string and the CLI usage text.
  German, Brazilian Portuguese, French, Spanish, Italian, Japanese, Korean, and
  Simplified Chinese cover all visible shell and dialog labels, the menu tree, Settings,
  CLI messages, and the core shell tooltips. Tooltips in secondary dialogs that have no
  translation key fall back to English; they are not mistranslated.
- Switching the UI language now updates the main window immediately in both directions.
  The localization pass remembers the original English text, so selecting English again
  restores the English labels without restarting the application.
- Dynamic status sentences produced by the emulator, game titles, log messages, JSON
  fields, and developer help text remain English. Changing the locale never restarts
  the machine, resets audio, or changes frame/state hashes.
- The desktop is built with invariant globalization, so `system` resolves through the
  locale environment variables and `CurrentUICulture`; on a Windows host without those
  variables it falls back to English until a locale is selected in Settings or passed
  with `--locale`.
- The bundled Inter font has no CJK glyphs. Japanese, Korean, and Simplified Chinese
  text relies on the host's system font fallback; a minimal Linux image without a CJK
  font may show missing-glyph boxes even though the catalog is selected correctly.

## RetroAchievements (2026-11-15; updated 2026-12-10)

- The client uses the core achievement set. Bonus, specialty, and exclusive subsets are
  separate game IDs and the web API does not expose a listing endpoint, so they are not
  selectable yet. Unofficial achievements are listed and can be activated with **Include
  unofficial**; they never enter official totals or the award queue.
- **Hardcore credit is pending RetroAchievements client approval.** The server currently
  injects `Warning: Unknown Emulator` and treats hardcore unlocks as casual. Casual mode
  is fully usable. A compliance request has been submitted; the review is tracked as
  `REL-14`. See [RetroAchievementsCompliance.md](RetroAchievementsCompliance.md).
- Achievement unlocks and hardcore leaderboard scores are queued durably when the server
  is unavailable and retried every 30 seconds, after login, and when the matching game
  session starts. Leaderboard scores keep their completion age and are submitted only
  from hardcore mode.
- Hardcore permits fast-forward and creating save states (the save-slot manager can save
  and delete but not load). It blocks save-state loading, rewind, frame advance, cheats,
  TAS/movie playback, input recording, the movie editor, and the input timeline.
- The achievements window shows badge images, a four-second in-game unlock overlay, and
  the dedicated leaderboard browser with local values, remote entries, and official page
  links. RetroArch-style full-screen animations are not implemented.
- The Connect API token and the optional web API key are stored in the platform secure
  store (Windows DPAPI, macOS Keychain, or libsecret). If no secure backend exists they
  are memory-only for the session. Use dedicated credentials and protect the data
  directory if other users share the machine.
- Live validation passed for login, game identification, game data, session start,
  rich-presence ping, hardcore session start, and a real softcore award on Gex
  (achievement 579967). Leaderboard submission was not exercised because the tested 3DO
  sets had no leaderboards.

## ZIP/7z disc containers (2026-11-21)

- A ZIP or 7z may contain **one** ISO/BIN image or **one** CUE+BIN set. Multiple images
  without a CUE are ambiguous and are refused rather than guessed.
- Entries are decompressed **in memory** (1.5 GB per-entry limit) rather than to a
  temporary directory. A larger image should be extracted first. Library metadata scans
  do not decompress the full image; they parse the archive directory and read only the
  first two data sectors. Opening the disc for play still needs room for the full entry,
  and a machine that cannot allocate it now shows an extraction-guidance error instead
  of crashing.
- CHD, CDI, NRG, MDS, and CloneCD entries are not opened inside an archive; extract them with their
  native layout. ISO, BIN, and CUE+BIN are the supported archive payloads.
- Encrypted and multi-volume archives are refused with an actionable message and are
  never partially read. A CUE that uses PREGAP, POSTGAP, INDEX 00, or WAVE is also
  refused with extraction guidance; the archive parser covers explicit INDEX 01 BINARY
  tracks.
- Theme Park parity: extracted ISO, a ZIP of that ISO, and a 7z CUE+BIN set produced the
  same 600-frame hash `0x110E7DC5`, PC `0x0000596C`, and identical PNG SHA-256.

## Physical optical drives (2026-11-21)

- **File > Boot Optical Drive...** and drive-root CLI arguments read the host's cooked
  block interface. Data-only 3DO discs are supported. The drive's table of contents is
  now exposed through `ITrackedDiscSource`, so data and CD-DA tracks are listed and
  CD-DA plays through the 3DO player or a game. Audio frames are read with
  `IOCTL_CDROM_RAW_READ` (CDDA) on Windows and `CDROMREADAUDIO` on Linux.
- Physical CD-DA is implemented and the reporter's **Red Book audio CD** reaches the
  FZ-10 BIOS CD player with track 1 listed. The transport still shows **STOP** and does
  not start playback; this is the known audio-only BIOS-player residual (SYS-01), not a
  hang — the emulator keeps running at 59.9 fps. On 1.16.1 the reporter's real drive
  passed the direct test: `disc tracks E:` listed six audio tracks and `disc audio E:`
  extracted track 1 as a 164.28 s WAV with peak 31659 and RMS 7248.66 (0 clipped), so the
  Windows `IOCTL_CDROM_RAW_READ` CDDA path works on hardware. A drive that rejects the
  raw-audio request reports a sector read error and stops CD-DA playback rather than
  faulting the core.
- **A damaged or failing disc no longer stops emulation.** A host sector read that
  throws (for example a CRC error on a scratched CD-R) is zero-filled, recorded as MEI
  receive-ECC for the guest's READ_ERROR command, and logged by the host. The transfer
  continues with the next sector. The same guard covers the boot-time volume-header
  probe and CD-DA sample reads; screenshot and save-slot thumbnail writes have their own
  guarded path. The issue #8 reporter confirmed this on 1.16.0: the sector-103777 CRC is
  now a **Warning** and emulation continues. On a post-1.16.0 build a fresh burn of the
  same disc no longer faults at that sector, and `disc verify` reports the identical hash
  `0x84b2bef01d157a9f` with 0 errors, so the two burns are byte-identical and the old
  failure was intermittent read reliability, not corrupt data. One re-test showed a
  sub-second pause at the same spot, but a repeat 1.17.0 run logged no warnings or read
  errors and the FMV completed without a stall. Physical discs are still read
  synchronously on the emulation thread, so a very slow drive read can stall the core
  for that one read; that is host read latency, not a read error. The issue #8 re-burn
  verification closed `SYS-28`: more than 3,000 frames with no warnings, read errors, or
  core stop, and `disc verify` read 157,996/157,996 sectors with 0 errors. A CHD/image
  does not show it.
- **The local collection is clean at the image level.** All 1,366 CHDs opened and every
  track's first/middle/last native sector read; 496 unique-title representatives,
  including all three audio-only discs, were fully sector-verified with 0 errors. The
  collection contains no mixed-mode data+audio images; the hardware CD-DA pass used the
  reporter's Red Book audio CD instead (six audio tracks, track 1 non-silent). A 26-case
  BIOS matrix (FZ-1, FZ-10, GoldStar, Sanyo, FZ-10J+Kanji, FZ-10E Anvil, patched FZ-10 +
  `3do_arcade_saot`) booted every test at 3,000 frames. The reporter's Way of the Warrior
  CD-R verified **157,996/157,996 sectors** with hash `0x84b2bef01d157a9f`, matching the
  CHD; that burn contains only a data track, so `disc audio --track 1` correctly reports
  that it is not CD-DA. All **672** Redump 3DO cue sheets are single-track MODE1, so no
  known retail 3DO game has a CD-DA track; a music CD is the correct CD-DA test disc, and
  omitting `--track` selects its first audio track automatically.
- **Non-JSON `disc verify` now shows progress.** It prints the opening path, total
  sectors, and periodic track/sector/MiB lines to stderr; `--json` stays a single clean
  document. A physical disc can still take minutes because the command reads every data
  and audio sector. The FZ-10 audio-only player transport remains inert (SYS-01); the
  TOC and track listing work, and 4DO documents the same BIOS limitation.
- Windows discovery no longer requires `DriveInfo.IsReady`. A 3DO disc's custom
  filesystem is not mountable by Windows, so the drive may have no ready volume or no
  drive letter even though the media is present. `GetOpticalDriveNames` opens the
  optical device and uses `IOCTL_STORAGE_CHECK_VERIFY2` (with a geometry fallback), and
  it enumerates `\\.\CdRomN` for drives without a letter. The picker labels those entries
  as **no drive letter**, and both the GUI and CLI accept the path.
- The source is read-only, but some Windows systems require an elevated process for raw
  optical-device access. A permission failure is reported as a disc-open error and does
  not crash the shell.
- Windows and Linux drive paths are implemented and unit-tested. Discovery and sector
  reads were validated with a Windows virtual optical drive whose letter was removed:
  `doctor` reported `\\.\CdRom0` and `info \\.\CdRom0` read the expected 22 sectors.
  The issue #8 reporter then booted burned CD-R games on a Pioneer BD-RW and reached
  their FMV intro sequences, closing the SYS-21 hardware `Done when` line. macOS
  physical drives are not validated.
- **The opt-in Opera DIPIR path can still block a physical boot.** The reporter's
  2026-11-21 re-test boots CD-R games with the default path (DIPIR off) and reports that
  the accuracy/DIPIR option prevents the boot; the Opera soft-reset path is reported to
  boot when used on its own. The DIPIR path remains opt-in and needs a CSTAT/DIPIR boot
  transcript from a physical disc before it can be recommended.
- **Way of the Warrior from a burned CD-R no longer crashes on the FMV.** The 1.16.0 run
  turned the sector-103777 CRC into a warning while the drive recovered; a re-burn of the
  same disc tested on 1.17.0 no longer faults at all, and the final log for that run has
  no warnings, no read errors, and no sector retries, with the FMV playing through. One
  earlier re-test showed a brief sub-second pause, so an occasional slow drive read can
  still stall that one read on the emulation thread. That is host read latency, not a
  data error; a CHD/image or `disc verify` does not exhibit it. 4DO may hide the retry
  differently.
- A single active joypad with disabled ports 7-8 left at `None` used to emit the Opera
  daisy-chain PBUS packet; that configuration now uses the legacy 16-byte packet, so
  keyboard and gamepad input work. If input is still missing, check **Settings >
  Emulation > Active input devices** and the per-game override.

## Input defaults and Street Fighter II (2026-12-19)

- **Fixed in 1.28.0:** the default player-1 keyboard bindings stored `Enter` and
  `Backspace`, but the desktop shell reports those physical keys as `Return` and `Back`,
  so the default 3DO **P** and **X** bindings never matched. Profiles now store the
  desktop key names and migrate legacy `Enter`/`Backspace` entries on load; the binding
  editor displays the friendly `Enter`/`Backspace` names.
- *Super Street Fighter II Turbo* (EU/USA, `5282889F`/`07C32F10`) and *Super Street
  Fighter II X* (JP, `7340307E`) use the 3DO **X** button to bypass the attract demo and
  confirm menu selections, not **P**. With the default profile, press **Backspace**
  (or gamepad **Select**) at the title screen, then use the D-pad and **Z**/**X** to
  reach Super Battle gameplay. Scripted 4,800-frame runs from the Europe disc reached
  Round 1 after the menu sequence.
- With **CEL timing = Opera busy**, the *Street Fighter II Turbo/X* character intro and
  title-logo transitions stretch (about 15 seconds on the USA revision and 8 seconds on
  the Europe revision) while the DSP music keeps its pace, so the intro is visibly out
  of sync. The per-game JSON files `game-configs/07C32F10.json`, `5282889F.json`,
  `CE57F905.json`, `DBB419FA.json`, and `7340307E.json` (seeded from
  `src/FiveDo.Host/GameConfigs/` into the user's settings directory) select
  `FreeDoCompatible` CEL timing when `AutoGameFixes` is enabled, which restores the
  synced intro under the global Accuracy profile. An explicit per-game profile still
  wins.
- All five *Super Street Fighter II Turbo/X* game IDs render a 288x224 active image
  centered in the 320x240 frame, leaving 16-pixel left/right and 8-pixel top/bottom
  borders. Captures from the EU, USA, Germany, USA/Canada, and Japan discs at frames
  3,000 and 4,400 confirm the same bounds. The same per-game setting files apply an
  overscan crop of `16,8,16,8` native pixels when `AutoGameFixes` is enabled; the crop is
  presentation-only and changes no frame hashes or save states. A per-game overscan
  override or stored profile still wins, and `0,0,0,0` shows the full frame.

## Windows gamepads (2026-11-28)

- DirectInput 8 does not export `c_dfDIJoystick2`; the backend now builds the
  DIDATAFORMAT in managed code, sets each axis to the -10000..10000 logical range, and
  detects the classic Xbox or PlayStation axis/button order from the rest positions. A
  USB DualSense (`VID_054C&PID_0CE6`) was validated: `--gamepad-probe` reported
  `connected=1`, `layout=PlayStation`, all four face buttons, Create/Options, L3/R3,
  both sticks, D-pad Up/Down, and analog L2/R2. XInput remains the fallback when no
  DirectInput pad is present.
- DirectInput button numbering follows the pad's HID order; unusual vendor mappings can
  be remapped in Input Bindings.
- `FiveDo --gamepad-probe` prints the source, connected count, detected layout, and raw
  button/axis samples for the hardware check.
- Per-device controller profiles are keyed by backend-scoped stable IDs (`xinput:slotN`,
  `dinput:<guid>`, `evdev:<bus>:<vendor>:<product>:<version>:<discriminator>`, and
  `iokit:<vendor>:<product>:<location>[:serial]`). XInput has no public hardware serial
  API, so its slot number is the stable key. Two identical evdev pads with no unique ID
  or physical path collide on the name-based fallback; use distinct `phys`/`uniq` values
  (normally provided by USB/Bluetooth) to separate them. Device-profile routing and
  hot-plug preservation are covered with raw-source and unit tests; physical two-pad
  hardware validation has not been recorded on this host.

## Input assistance (2026-12-11)

- Turbo and macro state is host input, not part of the save-state or movie document.
  Rewinding or loading a state clears pulses, toggles, and an active macro at the restored
  frame; recorded input and TAS movies capture the effective state produced at the time.
- RetroAchievements hardcore mode suppresses turbo and macro output at runtime; the
  bindings remain in the profile and resume when hardcore is turned off.
- Macros replay 3DO controller buttons only. The input recorder and macro format do not
  contain pointer/lightgun/trackball state or flightstick axes.
- A turbo-bound button does not send its normal held state while the binding is active.
  Multiple turbo bindings for one player/button are reduced to the first entry, and a
  button cannot be both a turbo binding and a macro trigger in the same profile.
- Run-ahead is disabled while any turbo or macro binding exists; speculative frames do
  not restore host pulse, toggle, or macro state.

## External metadata and media (2026-11-13)

- UX-28 does not bundle a third-party metadata service or API key. `metadata lookup`
  downloads the catalog URL the user supplies; no library, game, or user data is sent.
- Matching is exact/containment after normalization, not the fuzzy cover matcher. A miss
  exits 1 and leaves the offline metadata file unchanged unless `--write` is used.
- Manual media paths are metadata only. The Game Metadata window lists, attaches,
  removes, and opens them; `5do metadata media` manages the same list for automation.
  A missing media file is ignored at display time and never copied or deleted by 5DO.

## Lua input and 4DO states (2026-11-14)

- Lua input scripts author controller input only. They run under MoonSharp's hard
  sandbox, cannot read files or the network, and are limited to 10,000,000 emitted
  frames. The movie/timeline path, not the Lua runtime, provides replay determinism.
- Applying an input timeline rewrites only the players with timeline entries and clears
  the recorded final evidence and emulated-frame span; re-verify the new movie before
  treating it as a validated run.
- **TAS editing preserves peripheral data but cannot edit it.** The movie editor and
  timeline edit existing PBUS controller records in place and keep chain-format packets,
  peripheral records (mouse, lightgun, flightstick, Orbatak trackball), and ports 7-8
  intact. Pointer-device motion/buttons and slots without a controller record are not
  editable; timeline scripts reject pointer tokens, and a non-empty edit to a missing
  controller slot throws `NotSupportedException` (the desktop reports it in the editor
  status line). Timeline edits are holds from the selected frame to the next entry for the
  same player. Branched/trimmed movies without final evidence fail `movie verify` until
  re-recorded; desktop playback reports such movies as unverified at finish. Desktop
  recording stops capture and completion-evidence sampling in one paused core transaction,
  records the emulated frame span, and cancels a zero-frame recording.
- 4DO `.4dosav` import/export is best-effort. The format is versionless and
  compiler-layout dependent; only the 32-bit and 64-bit ARM layouts produced by current
  FreeDOCore builds are accepted. Unsupported fields are reported as warnings, and
  native 4DO state compatibility is not guaranteed.

## Unique-title soak findings (2026-11-29)

- The 414-title render soak completed on Linux x64: **414 ok**, **0 timeouts**, **412
  rendered**, **1 minimal**, **1 no-render**. The full table, hashes, and screenshot
  links are in [RenderCapabilities.md](RenderCapabilities.md) and
  [`docs/data/unique-soak.csv`](data/unique-soak.csv).
- **3DO Interactive Sampler CD, The** stayed black at every checkpoint
  (120/600/1,200/2,400/3,600/6,000/10,000/20,000/30,000). It is a media disc; the
  auto-play/boot path remains unverified rather than a confirmed core failure.
- **LameNES Emulator** renders its `HELLO, WORLD!` homebrew screen (0.43% non-black,
  207 colors); recorded as **minimal**.
- **Policenauts - Pilot Disk** completed at 10,000 frames (`0xF95C7B2D`). Its 30,000-frame
  runs stall after roughly 10,000 frames even with a 7,200 s limit; the reduced cap is
  the recorded evidence and the post-10k stall remains open.
- **San Diego Zoo Presents... The Animals!** renders at frame 2,400 and returns to black;
  the final frame is black, so the expanded capture set classifies it as **yes**.
- **Bonogurashi** completed 60,000 frames in 3,086.8 s (`0xF747F603`) on the retry with a
  3,600 s limit.

## Beyond-title compatibility (2026-11-08)

- The binary beyond-title pass covers all **378** game/homebrew titles. Every row has a
  dated status, BIOS, disc hash, capture frame, and screenshot in
  `docs/data/beyond-title-results.csv` and
  [`BeyondTitleEvidence.md`](BeyondTitleEvidence.md).
- **375 of 378 are Playable.** The 147-title peer gap is fully Playable. The comparison
  has **0 `Behind` and 0 `Regression` rows**, a strict superset of the **252-title peer
  union**, and **375** playable titles against 4DO's **167** / Phoenix's **233**.
- **`Return Fire – Maps O' Death`** is the only peer-claim invalidation. The standalone
  data disc renders only a static box-art/title card and ignores the scripted input and
  control pair; the peer claim covers the expansion content used with the base game.
  The row carries `peerInvalid4do`, `peerInvalidPhoenix`, and a capture path.
- **`Joypad Test v1.0`** is `Title-only`: a non-retail pad status card that never leaves
  its static screen. **`LameNES Emulator`** is `No video`: a non-retail emulator test
  image that renders only a small "HELLO, WORLD!" line (0.43% non-black), below the
  0.5% video threshold. Both are outside the retail and peer corpora.
- **BIOS/input coverage:** auto-selection used FZ-10, FZ-10J + Kanji, FZ-10E Anvil, and
  the No-RSA FZ-10; no failure needs a manual BIOS step. The device set covers joypad,
  mouse (Marine Tour), lightgun, arcade lightgun, and the Orbatak trackball. Panzer
  General and Quarterback Attack use title-specific start scripts; both reach gameplay.
- **Format checks:** Night Trap Disc 1 was swapped to Disc 2 at frame 3,600 and
  completed 7,200 frames with the Disc 2 hash. Audio-only CD-DA discs now reach the
  FZ-10 BIOS CD player and list track 1: the 2352-byte digital-audio block plus the
  96-byte subcode block is accepted after the 2026-11-10 wire-size fix. The transport
  controls remain inert and the in-player WAV capture is silent; this is the documented
  SYS-01 audio-only BIOS-player residual, not a beyond-title blocker. The exact
  reproduction is *A&M Music Sampler* (`[CD-Audio].chd`): `disc tracks` reports **14
  audio tracks, no data track**, and the player shows track 1 at `0:00`. The direct
  `disc audio` command bypasses the BIOS transport and extracts real audio from the same
  disc, so SYS-01 is confined to the player UI. No matrix game needs the behavior.
- The weekly regression gate is `.github/workflows/compat-baseline.yml` on a Windows
  self-hosted runner with the collection mounted, backed by
  `docs/data/beyond-title-baseline.json` and `tools/run-beyond-title-gate.ps1`.

## Settings storage (2026-11-08)

- Settings and NVRAM writes use a temporary file plus an atomic replace. If a cloud-sync
  provider, read-only destination, or another process denies the replace, the store copies
  the completed temporary file over the destination; if that also fails, the desktop logs
  the error and keeps running instead of aborting startup.
- A `settings.json` written by a newer build is copied to `settings.json.v<version>.bak`
  before the older build loads it. The newer fields are not preserved in the rewritten
  file, so run the newer build (or a separate profile) to keep them.

## Online cover art (2026-11-07)

- The online catalog is optional and hosted separately from the application bundles.
  Cover art remains the property of the respective publishers; see
  [`CoverArt.md`](CoverArt.md) for the takedown policy.
- The pack currently maps **645/653** 4DO game IDs. Eight homebrew/emulator entries have
  no cover, and five mappings are marked weak for review. Manual overrides are in
  `packaging/cover-overrides.json`.
- The client prefers no cover over a low-confidence wrong cover. Raise the threshold in
  **Settings > Covers** if a fuzzy match is wrong, or name a local cover exactly.
- WebP decoding uses the platform Skia backend. If a platform cannot decode a cover, the
  library shows the placeholder and logs a debug message; local PNG/JPG covers are
  unaffected.
- The catalog and images are fetched over HTTPS from the configured server. The request
  contains no library, game, or user data. Offline mode uses the cached catalog and
  images.

## Differential parity (2026-11-07, video-clean panel)

- The exact NTSC clock fix aligns the emulated sample clock: all 50 panel titles
  are within 9 samples of the reference at frame 300. After the 24-bit VDL
  background and zero-entry VDL stop fixes, **50/50 titles match every frame
  hash** at frames 60/120/300. The 5-title panel matches **5/5** at 300 frames.
- The universal frame-60 PC/CPSR phase is resolved. The harness now captures
  Opera's ARM/CD state in the checkpoint's own field (it previously read one
  field late), and `RunFrame` ends a field on the 263-line scanline boundary
  like Opera instead of a rounded cycle budget. On the 50-title panel the
  same-frame retired-instruction delta is **11-20** at f=60 (average 15.3) and
  **23-2,223** at f=120 (most titles around 200). The old "5DO frame 60 aligns
  with Opera frame 59" description was a harness sampling artifact.
- The CD command count matches on **50/50 titles at f=60 and f=120**. The first
  behavioral divergence moved to **11 titles at f=300**: 8 count differences
  and 3 one-command sequence differences (Creature Shock, Foes of Ali, N.O.B.).
  The other **39/50 titles are phase-only** at the checkpoints. The final
  transcript classification is still 39 Equal / 8 PrefixAhead / 3
  SequenceDiverged. Tracked in `ImplementationPlan.md` CORE-04.
- At 3,000 frames, Alone, Lemmings, Space Ace, and Wolfenstein match the
  reference frame hash. Road Rash still diverges at 1,000 and 3,000; it is the
  remaining long-run video divergence. CD counts at 3,000 are Lemmings
  365/352, Road Rash 851/836, Space Ace 349/348, Wolfenstein 862/861, and
  Alone 932/932.

## Differential parity (2026-11-06, superseded by the video-clean update above)


The five-title TEST-07 panel is deterministic and Lemmings matches the reference
frame hash at 60/300/1000/3000 frames. Road Rash and Space Ace still show
different intro animation frames/scenes from Opera at 1,000/3,000 frames; a
±60-frame window finds no matching neighboring frame. The first CD
command-sequence divergence is a READ_DATA (`0x10`) versus READ_ID (`0x83`)
transition. These are accuracy gaps against the reference core, not crashes;
tracked in `ImplementationPlan.md` CORE-04/CORE-07/CORE-13.

## Compatibility sweep status

- The 12 titles in the matrix below are validated. The first full loadability sweep
  (`J:\Panasonic 3DO`, 589 CHDs, plus `G:\MAME\MAME Software List CHDs\3do`, 5 CHDs)
  completed on 2026-10-30 and was extended on 2026-11-01: **593 rendered, 1 known
  boot failure, 0 not loadable** out of 594.
  The procedure is in [`CompatibilitySweep.md`](CompatibilitySweep.md); the per-disc
  table is [`GameCompatibilityResults.md`](GameCompatibilityResults.md).
- The 2026-11-01 extended-boot retry reran all 18 non-rendered rows. The five former
  not-loadable rows and 12 black/blank titles now render; only Crash 'n Burn (Japan)
  remains. WorldCup Super Stadium renders with the FZ-10J BIOS plus its Kanji font
  ROM, which is now classified as BIOS2. The old triage notes are kept below.
- The five not-loadable rows were triaged on 2026-10-30:
  - `Mirai Shounen Conan - Digital Library` reported a CHD sector-read error at LBA 1
    once during the sweep. Repeated 3,000-frame runs now complete with a stable menu
    frame (`PC 0x000284EC`, hash `0xBE2A023B`); treat the sweep failure as a transient
    disc/read error, not a reproducible emulator defect.
  - The four Arcade CD-ROM titles (`Crime Patrol`, `Mad Dog II`, `Orbatak`,
    `Shootout at Old Tucson RE3`) stall at a starfield or the storage-manager shell
    with `panafz1.bin`, but complete 3,000 frames and render game content with
    `panafz10-patched.bin` plus the default pad. The 4DO notes about a patched BIOS
    match this result.
- The 12,000-frame rerun of the 13 black/blank titles shows that Ishida Yoshio Kudan
  no Igo Seiha, both Konpeki no Kantai discs, and all three Myst discs render by
  6,000-9,000 frames. The remaining titles are BIOS-sensitive or still under
  investigation:
  - Crash 'n Burn (Japan) renders a purple boot screen only with the Anvil BIOS and is
    still stuck there at 60,000 frames; `panafz1`, `panafz10`, GoldStar, and Sanyo all
    end in an invalid PC, and the Japanese Anvil BIOS gives a green screen. A 2026-11-08
    retry with `panafz10j`, with the FZ-1J or Anvil JP Kanji font, and with the RSA
    bypass also stays black at 20,000 frames, so the Japan dump/BIOS pair is the limit,
    not the 5DO boot path. The USA/Korea and USA Not-for-Resale revisions render with
    `panafz1`, so this is a Japan-revision issue, not a general Crash 'n Burn failure.
  - Powers Kingdom (Europe) renders its animated intro with the Anvil BIOS by
    30,000 frames, matching the 4DO note "Use Anvil-bios to load EU version of game".
  - Battle Chess (Europe) is PAL-only and refuses NTSC system software with "This is
    not a PAL TV system!" at `PC 0x00088EDC`. The European Anvil BIOS
    (`panafz10e-anvil.bin`) reaches the title screen at 6,000 frames and the board at
    30,000; the USA and Japan discs boot with `panafz10`.
  - Slayer is region-sensitive: the Europe disc renders its credits with `panafz1` at
    12,000 frames, while the USA disc stays black with `panafz1` and needs `panafz10`
    (also GoldStar/Sanyo) to reach its title menu at 60,000 frames.
  - WorldCup Super Stadium changes from a solid blue screen to the same Anvil boot
    screen as Crash 'n Burn (Japan); both are still stuck at 60,000 frames, so the
    Anvil BIOS is not a fix for these two.
- Olympic Summer Games now proceeds past the "Insert a controller into controller
  port!" screen because headless `run`/`trace` attach a default player-1 pad. A/P
  input reaches the credits screen. This is a CLI input fix, not a disc-specific
  patch.
- The baseline sweep used `panafz1.bin` only, so its `Loadable/No video` and
  `Not Loadable` labels must not be treated as final. A BIOS-aware sweep with
  `panafz10-patched` and the Anvil BIOS is required before the 5DO status columns are
  filled.
- The 4DO wiki list is a reference, not a guarantee. Filename matching does not prove
  the local image is the same revision, and a 4DO score of 100 does not mean 5DO has
  the same behavior.
- `--high-res` is a presentation-only 640x480 enlargement: the guest machine stays
  native and the frame is a clean 2x nearest upscale for 320-wide modes, so it does not
  crop 2D CELs, corrupt video planes, or hang gameplay. It is not true internal 640x480
  rendering. The opt-in `--true-2x` path renders independent 480-line CEL fields for
  native-width modes and keeps wide VDL modes at native coordinates with vertical line
  doubling; the 378-title corpus and 50-title panel have paired native/true-2x evidence
  (see [`TestCorpus.md`](TestCorpus.md)). The mode is not enabled by default. See
  [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md). M14 is post-1.0.
- Linux x64 validation (2026-11-02): the full test suite (**1,473/1,473**), CLI
  `selftest`, `bench`, `info`, `bios info`, a 3,000-frame Wolfenstein boot, non-silent
  audio, and the frontend `--smoke-test` pass on Linux Mint 22.3 (Mesa llvmpipe). The GL
  probe timed out in the VM's SSH/llvmpipe session, so that VM could not validate GPU
  presentation. macOS arm64, Linux arm64, and Windows arm64 now pass the native
  CLI/frontend runtime smoke (2026-11-10). On 2026-11-17/18 macOS arm64 was validated with
  the native Metal surface (2,403 tests, a native 1080p FIFO window probe at 60 fps with
  0 bytes/frame, exact 320x240 CPU parity, a 60 fps Wolfenstein 3D session with live
  resize and fullscreen, and all eight filters); macOS OpenGL presentation remains
  unavailable because Avalonia's backend has no OpenGL control. A bare-metal Linux Mint
  22.3 host (Intel HD 4000, Mesa 25.2.8, hardware OpenGL 4.2, Vulkan 1.2 `hasvk`,
  1920x1080 X11, HDA audio) is now the Linux GPU target (2026-11-16). Its GL probe
  passes at 61 fps (1920x1080, `GLX_EXT_swap_control`), and Vulkan runs on the real
  device through `hasvk`: the X11 window probe matches the CPU oracle with 0 different
  pixels and `--gl-backend vulkan` presents in the desktop shell through a depth-24 X11
  child window (`PLAT-02`, `PLAT-08A`). Wayland-only sessions have no X11 surface and
  use the OpenGL presenter; native Wayland Vulkan remains unsupported. The 600 s real-device audio soak reports 0 dropped
  samples and 0 underruns, evdev gamepads are detected after the ioctl-encoding fix, and
  the full acceptance pass (`PLAT-10`) passed on 2026-11-17 (fullscreen, save/load,
  pause, screenshots, input, display sleep, clean exit). Linux is validated on that
  hardware; GLES 3.1 and the DPI matrix remain best-effort under `PLAT-06`. The Hyper-V `LinuxMint` VM
  (`D:\Hyper-V\VMs\LinuxMint`) remains the headless build/test target.
- The project is **donationware** (non-commercial, source-available). The 2026-11-25
  `REL-13` decision retains the FreeDO modified GNU LGPL; donations do not change the
  upstream non-commercial restriction. The 4DO game database is a separate GPL-2.0 data
  component.

## Real-game status

| Title | Status | Remaining issue |
|---|---|---|
| Wolfenstein 3D | Boots, starts FLOOR 1-1, walk/turn/fire, save/load roundtrip | The fresh-game level load can stay static; A every 300 frames advances it through character select to FLOOR 1-1 (64,000 frames, hash `0x2F5B9864`) |
| Lemmings | Boots, title/passcode, pure D-pad Fun 4 passcode, gameplay, save/load, 640x480 title | The passcode is typed from a passcode-screen state; the title-to-passcode transition still uses the existing `Down`/`A` script |
| Road Rash | Boots, 3D race renders, `BUSTED`/race-select/new-race flow works, autopilot cycles race -> wreck -> menu -> new race, save/load roundtrip | A full 5.5-mile race is still not finished. A fresh 150,000-frame autopilot run ends with the rider off the bike on the sidewalk; the residual is driving/start-line and traffic avoidance, not the old CD wait |
| Alone in the Dark | Boots, in-game room, upright character, Begin/Resume menu, intro, room exploration, **Actions** menu (`Fight`/`Open/Search`/`Close`/`Push`), save/load roundtrip | The intro needs A input; the scripted pass reaches the room and opens the Actions menu, but a longer inventory-use/exploration sequence is still open |
| BladeForce | Boots, name entry, Training Mission, Recon Maps, Supply Depot first-person mission with HUD/gun/enemies | No longer menu-only. The scripted mission runs through 90,000 frames without a crash; deeper mission/level completion is not claimed |
| Jurassic Park Interactive | Boots, Operations map, Security Systems terminal, **Security Tracking** map, guest/destination selection, **Raptor Maze** corridor/key/raptor, and the **SECURITY BREACH** outcome | The earlier gap was input scripting, not CEL or rendering: the pointer hand must be moved onto a guest, a destination must be cycled and confirmed, and the in-park challenge then loads. The default FreeDO CEL model runs the Raptor Maze ahead of the reference; at 65,000 the reference is still on the 63,000 corridor frame. Set `--cel-timing opera` or the per-game CEL timing to **Opera busy** for reference pacing. Driving/Spitter minigames are not yet scripted |
| Off-world Interceptor | Boots, vehicle shop, loadout, **PLAY**, first mission with 3D vehicle/HUD/enemies | The scripted mission returns to the shop after vehicle loss; continuous 10-minute mission survival is not yet scripted |
| PGA Tour 96 | Boots, Golf Bag, Rules, Player List, Scoring, Course Selection, Round, **Hole 1** tee/gameplay | A round starts and renders; a full hole/round completion is not claimed |
| Space Ace | Boots, animated demo, audio, interactive start via X->menu, A->play, save/load roundtrip | A long no-input continuation after the 15,000-frame interactive state reaches a black wait screen; longer input-driven scene/decision validation is still needed |

## Renderer

- **Windows OpenGL child surface (2026-12-22, issue #33).** The Windows WGL presenter
  no longer renders inside Avalonia's shared window swapchain. It hosts a click-through
  native child HWND with its own WGL 3.3 context, and when `WGL_NV_DX_interop` is
  advertised it copies the frame into a shared Direct3D 11 texture and presents through a
  `DXGI_SWAP_EFFECT_FLIP_DISCARD` swapchain (`DXGI` flip model, tearing allowed when
  vsync is disabled, with a point-sampled full-screen D3D11 flip blit into the back buffer
  so the bottom-up WGL framebuffer displays upright); otherwise it falls back to WGL
  `SwapBuffers` on the child window.
  Library UI and game now have separate swapchains, and the flip-model path provides the
  Independent Flip/VRR presentation mode. Local `opengl32.dll` proxies (ReShade-style)
  are kept functional by rendering through an off-screen visible WGL popup's
  `wglSwapBuffers` hook before copying the processed front buffer into the flip swapchain;
  the UI prefers Avalonia ANGLE in that case so the OpenGL effect no longer targets the
  library. `FIVEDO_GL_PRESENT=auto|wgl|dxgi` overrides the path. `--gl-backend angle`
  keeps using Avalonia's ANGLE control. Avalonia-drawn overlays over the video rectangle
  are obscured by the native child window, like the Direct3D 11 and Vulkan surfaces.
- **`--library` launch flag.** Opens the game library instead of auto-resuming the
  configured last disc when no explicit disc argument is given. An explicit positional
  or `--disc` path still opens and starts that disc.
- HQx 2x/3x/4x are GPU rule-table passes over the palette texture, followed by
  sharp-bilinear finishing, in OpenGL, Direct3D 11, and Vulkan. The 256x32
  `RG32UI`/`R32G32_UInt` rule table is uploaded once. 4K HQx now costs 0.14-0.34 ms
  present and 0.09-0.17 ms GPU on the RTX 4070, with 0 managed bytes/frame; it is no
  longer CPU-bound. The GPU pattern uses `float` YUV while the CPU reference uses
  `double`, so a tiny fraction of colors (~0.07%) can classify differently by one
  LSB; the opt-in parity tests match the CPU expansion on the synthetic frame with 0
  differing pixels, and WGL/ANGLE/Vulkan/D3D 640x480 HQx captures are byte-identical
  to the CPU expansion. The shaders use explicit `trunc` for both the YUV and
  `fetchColor` conversions because NVIDIA's GLSL compiler rounded `int(float)` and
  ANGLE's GLES float-to-uint conversion rounded `k + 0.5` in the first version.
- MMPX 2x is a GPU rule pass over the palette texture, followed by sharp-bilinear
  finishing, in OpenGL, Direct3D 11, and Vulkan. `MmpxFilter` is the CPU reference and
  the opt-in parity tests compare the full expansion. The rules preserve the original
  palette and single-pixel features; the CPU fallback also runs MMPX before scaling.
- Bicubic is a 16-tap Catmull-Rom scale pass with clamped edges. It is implemented in
  OpenGL, Direct3D 11, Vulkan, and the CPU `FrameScaler`; no intermediate target is
  allocated.
- CRT bloom is implemented as a 3x3 native-resolution glow in the CRT filter.
- FSR 1.0 is opt-in (EASU + RCAS, two GPU passes). It has a sharpness setting and
  MIT attribution. The 4K WGL probe measures present 0.132 ms mean / 1.191 ms p99 and
  GPU 0.441/0.483 ms; the optional Vulkan backend measures 0.604/1.303 ms present and
  0.404/0.415 ms GPU. The Vulkan figures exclude the optional per-frame readback; the
  desktop `--gl-backend vulkan` path presents through a native Win32 child surface
  without a CPU readback, while the offscreen/readback path remains for probes,
  screenshots, and non-Windows fallback.
- The xBR path now samples the GPU-expanded palette texture directly; it no longer
  uploads a CPU `FrameAssembler` copy. WGL and ANGLE 4K xBR probes pass, and the
  320x240 xBR capture is within one mean channel level of the accurate frame.
- Tier A 4K presentation is measured with `--gl-probe` (RTX 4070: sharp-bilinear GPU
  p99 0.089 ms, present p99 0.208 ms, zero renderer/mailbox allocations per frame).
  Windows ANGLE/GLES 3.0 is validated (4K present p99 0.47 ms, pixel parity with the
  CPU oracle); GLES 3.1, Tier B desktop timing, and 100/150/200% DPI
  validation are not complete.
- The platform swap interval is wired (WGL/GLX/EGL) and reports whether the extension
  accepted the request. The Avalonia compositor paces the window independently, so a
  requested vsync may not cap presentation at 60 Hz; the probe reports the renderer
  cost separately.
- **High-refresh interpolation is optional and costs up to one field of display latency.**
  **Settings > Video > Frame interpolation** blends the two most recent completed frames
  at the presentation rate. It requires a fixed `DisplayRefreshRate` above 60 Hz and is
  disabled with VRR. The emulated machine, input sampling, audio clock, frame/state/audio
  hashes, and save states are unchanged. Blended frames use the 3DO's 15-bit direct-color
  path (5 bits per channel); the endpoint frames are exact. Because the blend uses two
  *completed* fields, the visible output lags the newest field by up to one field period.
  Explicit Bob deinterlacing on 480i content can ghost when two fields are blended; use
  Auto/Weave or turn interpolation off for those titles. Presentation above 60 Hz without
  the toggle is still plain re-presentation. On the Windows RTX 4070 host, OpenGL reached
  148-167 Hz, Vulkan 132 Hz, and Direct3D 11 83 Hz; see [Performance.md](Performance.md)
  §8.9.
- **Run-ahead is CPU-bound and opt-in.** One frame costs a full state capture/restore
  (~5.6 ms on the current desktop) plus one extra emulated frame. Titles that cannot hold
  the audio-derived deadline are auto-disabled after 45 overruns. Rewind history is cleared
  and deterministic movie recording/playback is refused while run-ahead is active. Frame
  delay above zero intentionally increases input-to-photon latency. VRR removes the
  blocking swap interval and avoids re-presenting the latest frame at the compositor rate;
  the driver, monitor, and desktop must enable adaptive sync. The Windows OpenGL child
  surface uses the DXGI flip model (or WGL `SwapBuffers` when interop is unavailable), so
  it can use the same adaptive-sync path as Direct3D 11 and Vulkan; the non-Windows
  OpenGL/Avalonia path remains best-effort for actual adaptive-sync engagement.
- The GPU probe's residual ~2.3 KB/frame allocation is outside `OpenGlRenderer.Present`
  and comes from the Avalonia UI/compositor loop; the renderer/mailbox path itself is
  zero-allocation after warm-up.
- **OpenGL context loss (fixed 2026-12-03):** a lost WGL/GLX context used to switch the
  session to the CPU presenter and submit a bug report on every affected driver. Avalonia
  recreates the context for the next render pass, so `VideoSurface.OpenGlLost` now keeps
  the surface attached, logs the event without reporting it, and re-arms the renderer when
  `OpenGlReady` fires. A two-second watchdog switches to the CPU presenter only if the
  compositor does not recreate the context. Handled OpenGL fallback warnings are logged
  without a bug report, so a driver that cannot create a context at all does not report
  one per launch either.
- Linux OpenGL GPU presentation is validated on the 2026-11-16 bare-metal host: the X11
  GL probe and Vulkan shell pass. **macOS OpenGL presentation is not implemented by
  Avalonia**: its macOS backend is Metal-only and never initializes `OpenGlControlBase`,
  so `--gl-probe` fails fast with that explanation. The macOS shell instead presents
  through the native `CAMetalLayer` surface (`VK_EXT_metal_surface`) and keeps the
  offscreen MoltenVK presenter as its fallback; that path passes on a NoMac Apple M5 Pro
  (Virtual) host (2026-11-18), including live resize and fullscreen.
  The paravirtual GPU exposes only `Apple Software Renderer` OpenGL 4.1, not accelerated
  OpenGL.
- Display-sleep inhibition is implemented for Windows and Linux. Linux holds an
  `org.freedesktop.ScreenSaver` inhibitor through a small `python3-dbus` helper for as
  long as an unpaused game runs; hosts without `python3-dbus` fall back silently. The
  Flatpak ships a native `5do-display-inhibit` helper built against the runtime's libdbus,
  so it does not need Python; `5do-cli doctor` reports the backend status. macOS
  compositors may still blank or dim the display during play, so macOS remains
  best-effort.
- The Flatpak sandbox requests network, X11/Wayland, PulseAudio, `devices=all`, and
  home/media filesystems. `5do-cli doctor` reports those permissions and the sandbox
  status; physical gamepad, audio-device, and display-sleep acceptance still needs the
  target Linux hardware.
- **Linux frontend exit segfault (fixed 2026-11-17):** closing the window after a game
  session crashed in a native `atexit` handler (`__run_exit_handlers`) when
  `XDG_RUNTIME_DIR` was set. The cause was the bundled OpenAL Soft 1.23.1 PipeWire
  backend: Silk.NET unloads `libopenal.so` when the last context closes, leaving the
  backend's exit handler pointing at unmapped code. `OpenAlAudioOutput` now keeps one
  reference to the library on Linux. Software, OpenGL, and Vulkan sessions exit with
  code 0. The pin can be removed once the bundle ships an OpenAL Soft release that does
  not register the handler (`PLAT-13`).
- Auto-crop follows 4DO's detector: it can remove up to 25% per edge, treats the top five
  bits of each color as the content test, and waits one second before cropping more. A
  manual or per-game crop disables it. It changes presentation and native screenshots
  only; frame hashes, audio, input, and save states are untouched.
- The optional Vulkan backend (`--gl-backend vulkan` / `--vk-probe`) hosts a native
  Win32 child window inside the Avalonia window on Windows, so the desktop path has no
  CPU readback. The Windows OpenGL, Direct3D 11, and Vulkan child windows are outside
  Avalonia's compositor, so Avalonia-drawn overlays over the video rectangle (loading
  caption, OSD, performance overlay, lightgun preview) are obscured; the toolbar, header,
  and status bar remain visible. The OpenGL child surface uses a DXGI flip-model
  swapchain when `WGL_NV_DX_interop` is available and falls back to child-window WGL
  `SwapBuffers` otherwise; `FIVEDO_GL_PRESENT=wgl|dxgi` selects the path explicitly.
  ReShade-style local `opengl32.dll` proxies are kept on the WGL swap hook while the UI
  prefers ANGLE, so the injected effect is not applied to the library UI. The X11 and
  Metal surfaces are validated; native Wayland Vulkan is deferred until Avalonia
  officially supports Wayland (plan §4).
  The offscreen/readback path remains for probes, screenshots, and non-Windows fallback.
  xBR-lv2, FSR 1.0
  (EASU + RCAS), and HQx 2x/3x/4x are GPU passes. See [`Vulkan.md`](Vulkan.md).

## Tooling and UI

- The local IPC control socket is opt-in and desktop-only. The CLI is a client, not a
  host: `5do ipc` requires a running desktop session with
  `IpcControlEnabled` (or `--ipc`) set. The protocol
  (status, lifecycle, save/load, screenshot, cheats, patches) is complete. Windows named
  pipes use
  `PipeOptions.CurrentUserOnly`, so a second user or a remote SMB client cannot connect;
  Unix sockets rely on the data-directory permissions plus the token. Rotating the token
  from Settings writes it on OK and restarts a running socket; `5do ipc token --rotate`
  rotates the file directly, and a running desktop keeps its old token until the next
  settings save or restart. A stale Unix socket file after a crash is removed by the next
  start when no listener answers. See [Local IPC control](IpcControl.md).
- `fs list`/`fs extract` now parse the Opera file system directly from ISO, BIN,
  CUE+BIN, and CHD images. The parser handles multi-block directories and
  `burst`/`gap` file layouts; malformed or non-3DO images fail with a clear parse
  error. `disc tracks` reports ISO, BIN, and CUE images as a single 2048-byte
  user-data track.
- Opera names may contain a forward slash: 3DO mastering tools group assets with
  names such as `hot/cold.cel` and `02_mainMenu/100`, which are ordinary files, not
  directory records. The parser keeps the slash for display and sanitizes it to `_`
  only when extracting to the host file system. A fully filled directory block with
  no end-of-block marker now ends through the relative next-block link instead of
  failing, and deleted records (type 0) are skipped. This restores browsing and
  extraction for titles such as Onee-san to Issho! Kisekae Paradise and the 3DO
  Interactive Sampler CD 4.
- Disc patches support single-file **ISO**, **BIN**, **IMG**, and **CHD** sources. CUE,
  CDI, NRG, MDS, and CCD containers are rejected with conversion guidance; use
  `disc convert` or extract the data track first. A CHD source is decompressed to its
  2048-byte data track before patching, and a `.chd` output is a standalone flat
  2048-byte-unit CHD, not a delta or `createcd` CHD. Raw 2352-byte BIN patches,
  multi-track, and audio-bearing CHDs are not supported through a CHD source; extract a
  raw BIN/CUE first. CHDSharp has no in-place hunk-write API, so 5DO re-encodes rather
  than updating the source container. The desktop patch action does not expose
  `--chd-parent`; use the CLI for a differential CHD source. The current implementation
  patches the raw file,
  so a BIN that is part of a CUE must be pointed to by the CUE or converted. IPS32
  truncation is not applied, and the output path must be new. IPS, BPS, and xdelta3 are
  supported; xdelta3 patches with FGK secondary compression, application-defined code
  tables, or `VCD_TARGET` windows are rejected (re-encode FGK with `-S lzma` or `-S djw`).
  xdelta3 source sizes are a minimum, and the source/target SHA-256 values in the
  application header are enforced when present.
- Runtime game patches (`Disc > Game Patches...` and `patch ...`) support single-track
  2048-byte **ISO/IMG** sources only. BIN/CUE, CHD, CDI, NRG, MDS, and CCD sources boot
  unpatched with a warning; use `disc convert` first. A sparse overlay keeps only the
  changed ranges, so a patch that rewrites most of a very large image can still use
  significant memory. CLI netplay does not accept `--patch`; patched netplay is
  desktop-only, and an unpatched peer is rejected by the content fingerprint. The patch
  document is separate from the offline `DiscPatchProfile` used by **Apply Disc
  Patch...**; both are kept for their respective flows.
- CLI JSON casing is split: `state inspect`/`state slots` are PascalCase for historical
  compatibility; other commands are camelCase.
- Save states Brotli-compress large sections, so a state is typically 0.6-2.0 MB instead
  of the ~10 MB stock-layout uncompressed size (the largest layout is ~26 MB). Version-1
  states still load and remain ~25 MB. Ten compressed slots use a few MB. Older builds
  that only understand version 1 reject section versions they do not know with
  `Unsupported section N version M.`
- Desktop save slots and rolling autosaves are stored per game under
  `<save directory>/<GAMEID>/`; a scoped slot manager refuses a state file whose header
  belongs to another game, so slots cannot overwrite or load across titles. The
  low-level `FiveDoMachine.LoadState` path used by raw CLI `--state-in` and manual
  imports still records a disc-hash mismatch in `StateWarnings` rather than rejecting
  it. Legacy flat slot files are migrated into the matching per-game directory without
  overwriting existing destinations.
- Some code comments are stale (for example `EmulatorTuning.HighResolution` says the
  mode is reserved even though it is implemented). Treat behavior/tests as authoritative.

## MP4 video recording (2026-11-26; GPU backend 2026-12-17, `VID-23`)

- **GPU backend (`--record-backend gpu`, `Mp4Backend: "Gpu"`) is Windows-only and
  opt-in.** It requires a Direct3D 11 hardware device with video support and a vendor
  Media Foundation hardware H.264 encoder MFT installed by the GPU driver (NVIDIA NVENC,
  Intel QSV, or AMD AMF); no native encoder DLLs are bundled (only managed
  `Vortice.MediaFoundation` interop). It records the filtered offscreen Direct3D 11
  rendered output, not the CPU `FrameAssembler` oracle frame, so output can differ
  slightly in filtering and H.264 color conversion while emulation frame hashes, save
  states, and audio are unchanged. Explicit `libx264`/`mpeg4`/`videotoolbox`
  selections, a missing or mismatched hardware MFT, or a non-Windows host fall back to
  the FFmpeg path with a visible `FallbackReason`. H.264 hardware encoding is the only
  GPU codec; FFmpeg is still required for the final AAC mux and remains the default
  universal backend. A bounded six-slot GPU texture ring drops the newest frame and
  counts it if the encoder falls behind (0 drops in acceptance runs). OpenGL/Vulkan
  texture-export interop, Linux VAAPI, and macOS VideoToolbox zero-copy backends are
  explicitly tracked follow-ups and are not shipped.
- MP4 recording uses an **external FFmpeg** (unless the Windows GPU backend encodes
  video). 5DO does not bundle or redistribute FFmpeg
  or its codecs. When FFmpeg is missing, the desktop offers to download a pinned FFmpeg
  build (6.1.1 Windows, 7.0.2 Linux, 6.0 macOS) and **Settings > Install FFmpeg**
  does the same; the CLI uses
  `5do ffmpeg install`. Downloads are SHA-256-verified and saved beside 5DO when that
  folder is writable (otherwise the user data `tools/` folder). The download needs a
  network connection; `PATH`, `FIVEDO_FFMPEG`, or a manually placed executable still
  work offline. The Windows arm64 build uses the x64 FFmpeg under emulation.
- Encoder selection reads FFmpeg's `-encoders` capability list. `Auto` uses `libx264`,
  then a platform H.264 encoder, then FFmpeg's native `mpeg4`. An explicit
  `--record-codec`/MP4 codec setting is checked against that list and fails with
  `RecordingCodecUnavailableException` instead of silently falling back. A hardware
  encoder that is listed but unusable can still fail at runtime on a bad driver.
- The recorder captures the presented frame at its native size (320x240 or 640x480) by
  default and the emulated 59.94/50 Hz rate. The recording settings can scale to
  640x480, 960x720, or 1440x1080 and decimate to 10-60 fps while keeping audio and
  emulation at full speed. Odd dimensions are trimmed to even values, and a
  mid-recording 240/480-line change is scaled to the initial size. Quality is
  Low/Medium/High (`--record-quality` or Settings > Video > Recording); libx264 maps
  them to CRF 30/23/18, hardware encoders use the nearest equivalent, and a fixed
  bitrate overrides the preset. The MP4 is tagged 4:3, so 480/576-line weave
  composites display with the intended pixel aspect.
- Pause suspends capture, so the paused wall-clock gap is omitted from the MP4.
  Fast-forward and rewind stop the recording before the frame/audio timeline diverges.
  A disc swap continues recording only when the region/field rate stays the same; a
  PAL/NTSC change stops it first so audio and video do not acquire different clocks.
  Saving Settings while recording keeps frame skip off.
- A zero-frame desktop stop is reported as a cancelation and removes the temp WAV/video.
  A failed mux writes to a sibling temp file and leaves the previous file untouched.
- Windows desktop/CLI, Linux x64 CLI, and macOS arm64 CLI were validated with H.264/AAC
  and non-silent audio. The desktop menu itself was exercised on Windows; Linux and macOS
  ran the frontend smoke and the same recorder path through the CLI. See
  [TestCorpus.md](TestCorpus.md) 1.1cx.

## Linux arm64 headless VM (2026-11-19)

The full pass is recorded in [Compatibility.md](Compatibility.md) §10.5. The remaining
limitations are environmental:

- **No GPU on the ARM64 VM.** Mesa provides only llvmpipe (OpenGL) and lavapipe
  (Vulkan). `--gl-probe` times out after 30 s and the auto backend leaves a 1x1 black
  video surface, so the desktop needs `--gl-backend software` or `--gl-backend vulkan`
  on this host. Hardware Linux GPU evidence remains the bare-metal Intel HD 4000 host.
- **No sound card.** OpenAL plays through a PulseAudio null sink; the 100 ms buffer
  reports 428 ms end-to-end latency and drops samples (~13% in a 10 s soak). With
  `ALSOFT_DRIVERS=null` the soak is clean (0 drops, 0 underruns, 66.7 ms).
- **`movie verify` stopped one frame early in 1.13.1.** A 600-frame recording reported
  `frames 598 != 599`; `SYS-26` fixes this in 1.13.2 by recording the emulated
  frame span and resolving the recorded disc and BIOS. Movies recorded by 1.13.1 still
  verify against the old packet count.
- **Vulkan video honours integer scaling.** With `IntegerScale` at its default, a
  1060x466 pane shows the 320x240 source at 1x because 2x does not fit. That is the
  configured behavior; use a scale-friendly window size or disable integer scaling for
  full-pane output.
- No optical drive, physical gamepad, or DPI matrix is available on the VM: the evdev
  backend detects the input nodes but no controller is attached, and the drive check
  reports no `/dev/sr*`.

## Windows arm64 (2026-11-19)

The full pass is recorded in [Compatibility.md](Compatibility.md) §10.6.

- **The bundled OpenAL runtime no longer needs the VC++ redistributable.** 1.13.x
  bundles logged `Could not load from any of the possible library names` on a clean
  image and ran silently until `https://aka.ms/vs/17/release/vc_redist.arm64.exe` was
  installed. Current bundles ship the app-local MSVC runtime beside `OpenAL32.dll`, and
  a clean image without the redistributable reports `OpenAL: loaded OpenAL32.dll`. Keep
  the redistributable step only for 1.13.x or older bundles.
- **The Azure Windows 11 ARM64 VM has no GPU and no audio endpoint.** Direct3D 11 and
  ANGLE (OpenGL ES 3.0) run on the Microsoft Basic Render Driver, `--vk-probe` fails
  with `ErrorIncompatibleDriver`, and OpenAL cannot open a device. Use
  `ALSOFT_DRIVERS=null` for audio-path tests; hardware GPU and audio evidence stays on
  the Windows x64 desktop.
- **GUI automation needs an interactive desktop.** SSH lands in session 0; run the smoke
  and game through `schtasks /IT` after autologon. Windows Terminal keeps console tabs
  on screen (force conhost), and GDI capture of a fullscreen D3D surface blocks, so use
  the software presenter for fullscreen screenshots.
- **`movie verify` stopped one frame early on Windows arm64 too** (`frames 299 != 300`
  with a different final hash). The platform-neutral `SYS-26` fix records the emulated
  frame span and resolves the recorded disc and BIOS.

## Packaging and platforms

- **The published 1.14.1 AppImages cannot auto-update to 1.14.2.** They embed
  `zsync|https://github.com/.../releases/latest/download/5do-1.14.1-linux-<arch>.AppImage.zsync`,
  which stops resolving once 1.14.1 is no longer the latest release, and their `.zsync`
  target points at the `.zsync` instead of the AppImage. Download 1.14.2 manually once;
  the 1.14.2 images embed `gh-releases-zsync` and point their `.zsync` at the versioned
  AppImage, so `AppImageUpdate` works from 1.14.2 onward. See
  [LinuxDistribution.md](LinuxDistribution.md) §5.
- CI builds five bundles. Windows x64 and Linux x64 run the CLI and frontend smoke
  tests; `.github/workflows/platform-runtime.yml` additionally runs native CLI/frontend
  smoke on macOS arm64, Linux arm64, and Windows arm64. Intel macOS support was dropped
  in 1.12.0 because no Intel Mac is available for GPU validation. The smoke hides the
  GL surface, so GPU presentation is not covered by CI. Windows arm64 desktop
  presentation, fullscreen, and the D3D11/ANGLE probes were validated separately on the
  Basic Render Driver (2026-11-19, [Compatibility.md](Compatibility.md) §10.6).
- macOS arm64 GPU presentation is validated through Vulkan/MoltenVK on a paravirtual
  Apple M5 Pro (2026-11-17), including the packaged `.app`/`.dmg`. Intel macOS is
  unsupported. macOS physical gamepad detection remains unvalidated, and accelerated
  OpenGL is not available on that host. The macOS arm64 bundle includes MoltenVK and the
  Vulkan loader (with notices); if the bundled runtime is unavailable, the shell falls
  back to the CPU presenter.
- **macOS Retina 2x is unvalidated.** The rented NoMac display advertises 11 modes that
  are all 1:1, and a private `CGVirtualDisplay` created with `hiDPI` was also handed 1x
  modes, so `NSScreen.backingScaleFactor` stays 1.0 and the drawable never doubles. The
  1x matrix — windowed, live resize, fullscreen, the 320x240 capture, and 4K offscreen
  output — is validated on that host (2026-11-18); the 2x math is covered by
  `PixelSizeTests` and `MacMetalSurface` only. See
  [Performance.md](Performance.md) §8.8 and [TestCorpus.md](TestCorpus.md) §1.1ct.
- **Linux arm64 packages now run on arm64 hardware (2026-11-19).** The published
  `5do-1.13.1-linux-aarch64.AppImage` starts through FUSE and
  `--appimage-extract-and-run`, reports `1.13.1`, and passes the Xvfb frontend smoke.
  The arm64 `.deb`, `.rpm`, and Flatpak were also installed or inspected on that host.
  See [Compatibility.md](Compatibility.md) §10.5.
- **Linux artifacts are not signed and are not served from a repository.** Each release
  carries `SHA256SUMS.txt` and `SHA256SUMS-linux.txt`; there is no keyring, no detached
  signature, no hosted `apt`/`dnf` server, and no Flathub listing. Validate downloads with
  `sha256sum -c`. Optional mirror signing is documented in
  [LinuxDistribution.md](LinuxDistribution.md) §4.
- **Release bundles are self-contained and not trimmed.** The CLI and desktop app
  publish as single-file apphosts (`PublishSingleFile=true`,
  `PublishTrimmed=false`) with the .NET 11 runtime embedded; no separate runtime install
  is required. PDB and XML documentation files are removed from the bundles. Trimming remains available for developer and NativeAOT
  experiments. See
  [`packaging/README.md`](https://github.com/purelogiccode/5DO/blob/master/packaging/README.md).
- Installer/package scripts are implemented for Windows, Linux, and macOS; the release
  workflow builds/publishes unsigned Windows setup installers and Linux packages, but
  signing and notarization are not complete. The unsigned Windows setup installers are
  published beginning with v1.25.1 and direct setup-installed copies to the next setup
  executable instead of using the portable ZIP updater. The Windows Inno Setup installer
  and Linux
  `.deb`/`.rpm` metadata were built and validated unsigned on 2026-11-10; the macOS
  `.app`/`.dmg`/`.pkg` are built natively in CI, and the DMG is the published macOS
  bundle. The opt-in win-x64 CLI AOT build is validated, including live OpenAL; the
  frontend AOT audio soak is recorded in [`Audio.md`](Audio.md) §9 (2026-11-10).
- The macOS gamepad backend is implemented on IOKit HID and its mapping layer is
  unit-tested, but no physical macOS controller has been detected in this environment.
  macOS may require Input Monitoring permission; without it the frontend falls back to
  the keyboard.
- The bundled OpenAL Soft 1.23.1 runtime adds an LGPL-2.0-or-later binary
  distribution obligation to the release. The notice, complete license text,
  three-year written source offer, and relinking instructions ship in
  [`OpenALSoft.md`](OpenALSoft.md) and
  [`OpenAL-Soft-COPYING.txt`](OpenAL-Soft-COPYING.txt); the
  project-owner legal sign-off is recorded in
  [`ReleaseLegalReview.md`](ReleaseLegalReview.md) (2026-11-02).

## Audio

- The DSP sample clock was corrected on 2026-10-27 to exactly 44,100 samples per
  emulated second. The old FreeDO 8.24 clock ran ~0.7% fast; audio content is the
  same, but the 3,000-frame boot keys and some FMV-timed frames changed. See
  [`TestCorpus.md`](TestCorpus.md) 1.1/1.5a2.
- Live OpenAL output waits for a playback device when none is present: the desktop/CLI
  log/OSD notice is raised and playback starts when an endpoint appears. During endpoint
  loss or recovery the fill loop reopens the device without restarting emulation; audio
  produced while no endpoint consumes it is dropped by the bounded ring. Windows follows
  OS default endpoint changes (`IMMDeviceEnumerator`) and `ALC_EXT_disconnect`; Linux/macOS
  rely on OpenAL Soft's disconnect extension and extended default specifier, and their
  live default-switch hardware path was not run in the 2026-12-15 Windows validation. The
  Settings test tone still reports an error when its selected device is absent. The
  CI/automated audio smoke test uses OpenAL's null backend (`ALSOFT_DRIVERS=null`).
- Road Rash's loud race mix reaches full scale (2,036 clipped frames in a 10 s
  92k-state capture). WAV captures keep the raw DSP output; live OpenAL playback
  applies a soft peak limiter (0.8 threshold / 0.9 ceiling) so the resampler does
  not hard-clip. The 2026-10-28 pass fixed the remaining live-output crackle
  (buffer ownership), and `FIVEDO_AUDIO_TAP=<prefix>` records the exact queued PCM
  plus a per-buffer timing log for future diagnosis.
- The 90 s Road Rash capture matches Opera's spectrum and RMS envelope (spectral
  cosine 0.9994, 441.4 Hz tone identical). The only remaining audio check is a
  manual DSP mode-change listen, and no current title was observed stopping the DSP
  mid-run.
- Frontend NativeAOT audio is validated on Windows with the null and default playback
  devices (0 drops/0 underruns, 600 s each); Linux/macOS AOT audio is not claimed.
- **macOS live device replacement (fixed 1.12.0):** OpenAL Soft on macOS has no
  `ALC_EXT_thread_local_context`, so clearing the current context invalidated a
  replacement output's source. Outputs now share one context per device and the context
  is cleared only when the last output is destroyed; all three `FIVEDO_AUDIO_TESTS=1`
  cases pass on macOS.
- **Psychic Detective FMV static (2026-11-29):** the first audible chapter has
  high-frequency static/crackle for roughly 10 seconds before the mix settles. All four
  Disc 1 dumps (US [!], EU [!], Europe, USA) verify **320,302/320,302 sectors** and
  produce identical 1,200-frame frame/audio hashes (`0x48F9FE65` / `0x4280D117`), so the
  image is not corrupt. The stream is the 3DO `SHDR`/`SNDS`/`SSMP`/`ADPX` ADPCM format;
  audio starts around 9.6 s and its zero-crossing rate peaks at ~1,200 around 18-19 s.
  `panafz1.bin` shifts the boot by ~2.6 s but keeps the same crackle pattern, so it is not
  a BIOS/firmware fix. RetroArch Opera reproduces the same crackle, and the 4DO
  compatibility list already records "Sound sometimes is just static during videos" for
  this title. This is a shared title/core limitation, not a 5DO-specific regression; a fix
  needs a real-hardware capture or an ADPCM/DSP reference.

## Emulation

- CD command/status timing is approximate. The README/plan describe the remaining
  `libopera` differential work; do not port `opera_cdrom.c` wholesale.
- The READ_ID media-access heuristic was retired. It raised a false `POLMA` level FIQ
  and shifted Space Ace's 3,000-frame hash; the reference's poll enables plus the
  level-held XBUS FIQ are the current model. The CD register trace now shows matching
  command bytes, status bytes, and sector data through the first command-sequence
  divergence on 20th Century Video Almanac; the residual there is the guest file-system
  read-request schedule, not CD readiness, FIQ delivery, or timer/SPORT wake timing.
  5DO and Opera deliver identical active-FIQ masks during the wait; 5DO's loader issues
  `READ_DATA` bursts between the periodic `READ_ID` polls while Opera's loader only
  polls. The current 3,000-frame audio-clock keys are in
  [`TestCorpus.md`](TestCorpus.md) 1.1.
- High-resolution mode is enabled by default for new desktop settings since the next
  release; `--high-res` remains the CLI opt-in and existing settings keep their saved
  value. The legacy path is presentation-only: the guest machine stays at native 320x240
  and the 640x480 frame is a clean 2x nearest
  upscale (0-pixel difference on the tested 2D, video, and 3D titles). The newer
  `--true-2x` path renders independent 480-line CEL fields for native-width modes and
  switches wide VDL modes to native coordinates with vertical line doubling. It is
  validated on Jurassic Park Interactive's Raptor Maze (3D), Family Feud (2D), and Road
  Rash gameplay, and has paired corpus/panel evidence. **The OpenGL 480-line
  line-parameter upload bug that produced rainbow rows at the bottom of high-resolution
  frames was fixed on 2026-11-19.** The option remains opt-in; the default path and the
  legacy presentation mode are unchanged. See
  [`HighResolutionCelResearch.md`](HighResolutionCelResearch.md).
- **True 2x residual set (2026-12-12, 378-title paired sweep).** The fixed build produced
  336/378 exact upscales or high-res CEL detail while all 378 native frame/PC/audio hashes
  matched the pre-change build. Five more titles are black in both modes (boot/BIOS), and
  37 true-2x rows need review. Use native for any review title; the per-title evidence is
  `docs/data/vid20-true2x-corpus.csv`. The groups are:
  - Guest-state/page-flip divergence (`PC`/audio differ): Bust-A-Move, Puzzle Bobble,
    ESPN Golf (both), ESPN Let's Go Skiing, ESPN Let's Play Beach Volleyball, ESPN
    Let's Play Soccer, ESPN Let's Play Tennis, Eye of Typhoon, Gex, Idol Janshi
    Suchie-Pai Special, Immercenary, Insect War, Olympic Soccer, OverDrivin', Panasonic
    Special CD-ROM, PaTaank, Perfect World, Putt-Putt to Parade ni Ikou!, Samurai
    Shodown, Shadow - War of Succession, Slam 'N Jam '95, Super Street Fighter II Turbo,
    and V Goal Soccer '96. Olympic Soccer is also the slowest case: its true-2x run took
    901 s on Windows x64 and exceeded the 900 s Linux timeout; native completes normally.
  - 640-wide offscreen buffers displayed through a 320-wide VDL (`PC`/audio match):
    DinoPark Tycoon, Dragon Tycoon Edge, Cyberia, and Armageddon.
  - Large 3D review diffs (`PC`/audio match): Off-world Interceptor, Olympic Summer Games,
    OpenLara, Powerslide, Super Wing Commander, Mazer, Guardian War, Return Fire, and
    Quarantine. The difference is concentrated on 3D edges/textures; these are not counted
    as validated.
  The native 320x240 path, save states, and audio hashes are unchanged. True 2x remains
  opt-in; the option is available per title and the residual list is advisory.
- 480i field handling is a presentation feature, not a new VDLP field model. `auto`
  detects complementary fields by content (12-field confirm, 30-field release) and can
  be overridden with `weave`/`blend`; no local title is confirmed 480i, so the synthetic
  processor tests and bob-vs-auto hash comparison are the current evidence. A woven capture
  is 320x480 (PAL 320x576) with half-height pixels, and the settings dialog and CLI
  report the configured mode and detector verdict.
- PAL1/PAL2 video and per-game PAL BIOS selection are implemented; the Europe-only
  matrix titles have dated PAL captures in [PalValidation.md](PalValidation.md).
  Guest ODE prompts are implemented through the ODE virtual-disc guest API (`SYS-31`);
  the desktop and CLI roots are shipped, and the 3DO ODE Menu homebrew browsed and
  launched a disc from a virtual root on 2026-12-15 (`Compatibility.md` §10.29).
  Audio-only BIOS playback and additional peripherals remain out of
  scope for v1. Direct-IP netplay (`NET-01`) and the lobby/NAT service (`NET-02`) are
  complete: the in-memory ASP.NET Core GameLobby service supports 2-4 IPv4 players plus
  two read-only spectators, the desktop lobby is available in **Netplay > Host/Join
  Session**, and the origin certificate auto-renews; room persistence and the XGrid
  client UI remain. Multi-track TOC, raw CD-DA
  sectors with volume/mute,
  READ_DATA subcode/Q packing, and M3U multi-disc playlists are implemented;
  known-title disc audio evidence remains pending.
- Portfolio OS SWI HLE (`--swi-hle`) is an opt-in performance mode, not a timing model.
  The host math matches `opera_fixedpoint_math.c`, but HLE skips the guest handler's
  cycles and register clobbers. AutoBahn Tokio and Ballz boot and run with HLE but
  produce different frame hashes; leave it off for compatibility or use a per-game
  profile. `--swi-comments` shows which SWIs a title calls.
- **AutoBahn Tokio attract-mode CEL load.** The attract demo after the title is a
  CEL-heavy race scene. On the 2026-12-14 slot-00 run, `--cel-profile` measured
  105,465 commands, 107,997,493 pixels, and 299,280,312 texels over 160 frames
  (about 660 commands, 0.67M pixels, and 1.9M texels per frame), with 7.43 s of CEL
  rasterization. The emulated frame rate falls to ~15 fps for that segment and recovers
  when the attract loop blanks the screen and reloads. The black gap and the returned
  intro are the game's attract loop, not a crash or a CD-read stall; press the 3DO **P**
  button (**Enter** by default) to start the game. Presentation filters, Scale2X, audio,
  and CD tracing do not remove the drop; the CPU CEL rasterizer is the cost, and a GPU
  CEL path remains `VID-21`. Use `--cel-profile` to measure the same scene.
  The 2026-12-14 arbitrary-CEL fast path predecodes small-bpp texels, skips degenerate
  subpixel quads without a PLUT decode or quad setup, and reproduces the same SpeedFixes
  latch from a raw-pixel table. The same 160-frame segment drops from **7.40 s to
  6.05-6.35 s** headless and the desktop attract scene from **~15-20 fps to ~23-26 fps**
  on the test host; frame hashes are unchanged (slot-00 continuation `0x441E5CB5`).
  The 2026-12-15 per-game recommendation uses **ARM60 datasheet timing + CEL Opera busy
  timing** (CLIO, CD timing, and CD speed stay at their FreeDO-compatible defaults). The
  same 160-frame segment drops to **~1.0-1.4 s** headless and the desktop attract scene
  holds ~60 fps; the owner validated the transition against an FZ-1 console. When
  **AutoGameFixes** is enabled, 5DO applies this recommendation automatically unless the
  title already has a per-game profile; **Disc > Compatibility...** shows it and can
  persist it as a profile. Global timing defaults remain FreeDO-compatible, and a GPU
  CEL path remains `VID-21` for the default-timing path.
- **Eye of Typhoon left/right/bottom edge pixels.** The Jarkill and snow stages leave
  stale or wrapped content at the outer 4 native pixels on the left, the outer 6 native
  pixels on the bottom, and native columns 311-319 on the right of the snow stage (outer
  9 native pixels, 18 pixels in 640x480 presentation). The Jarkill strip also appears in
  the OperaCore reference capture (frame 2300), so these are the game's overscan region
  rather than a 5DO CEL/VDLP bug. The per-game recommendation applies a presentation-only
  overscan crop of **4 native pixels left, 0 top, 9 right, and 6 bottom** for the
  title's game IDs. **AutoGameFixes** applies it automatically unless the title has a
  per-game profile, and the Compatibility panel can persist it. Manual overscan values
  are native pixels and are doubled by high-resolution presentation; the crop never
  changes frame hashes or save states. Per-game settings can also set a custom crop from
  the four L/T/R/B fields or the CLI.
- **Opera soft-reset path** (`--opera-soft-reset`, **Settings > Emulation**) remains
  opt-in and experimental. A JIT state-overwrite bug that could lose the reset PC/CPSR
  was fixed on 2026-11-21, but enabling the path without a guest CSTAT/DIPIR boot
  transcript can still change the boot path; leave it off unless you are collecting
  accuracy evidence. The default remains the FreeDO-compatible CSTAT behavior.

## Logging and bug reports

- Serilog writes rolling daily files under the per-user log directory and keeps
  seven days. The desktop Logs dock/viewer is fed by the same pipeline.
- `Warning`-or-higher events are submitted asynchronously to the configured
  bug-report API with the required environment, error, and exception details.
  Submission is deduplicated for five minutes, capped at ten per minute, and
  disabled when `FIVEDO_BUG_REPORTS=0` or in CI/test runs. Expected environmental
  conditions such as a missing audio device are logged as warnings for the user but
  marked with `WithoutBugReport()` so they are not filed as bugs. Automated smoke and
  GPU-probe runs disable bug reporting entirely. If the endpoint is unreachable, the
  local file remains the source of truth and the submission is dropped after the HTTP
  timeout.
- The submit API key is embedded per the service's client instructions; override
  it with `FIVEDO_BUGREPORT_API_KEY` for a different deployment.
- Launch statistics send only the application id (`5do`) and version to the
  ApplicationStats service. No user or game data is included; set
  `FIVEDO_STATS=0` to opt out.

## Legal

- The project is licensed under the FreeDO modified GNU LGPL (see the root `LICENSE`).
  That license includes a prohibition on commercial use without the owners' approval.
  The 2026-11-25 `REL-13` review retained those terms and recorded the 4DO game database
  as a separate GPL-2.0 data component; see [`ReleaseLegalReview.md`](ReleaseLegalReview.md)
  and [`GPL-2.0.txt`](GPL-2.0.txt). Official Debian/Ubuntu/Fedora/openSUSE archives and
  Flathub are not eligible under the retained terms.
- The repository does not include BIOS ROMs, game images, or extracted assets.
- Unsigned-disc support (`--allow-unsigned-discs` / Settings > Paths) is an explicit
  in-memory RSA-check bypass. It does not bundle or distribute a BIOS, a patched BIOS, or
  game images. The user must supply a legally obtained BIOS and is responsible for
  ensuring that the software they boot may lawfully be run. The patch is the community
  documented two-site change and reproduces the known No-RSA FZ-10/FZ-10E images exactly;
  the source BIOS file is never modified.

## Memory capacity and CPU clock options

- Expanded DRAM/VRAM layouts (41, 42, 81, 82, E2, F1) are implemented and validated by
  unit tests plus a homebrew probe ROM, but retail titles are not expected to boot with
  them. Opera documents the memory-capacity option as homebrew-only, and the local
  Lemmings (USA) test stops on the boot screen with more than 2 MB of DRAM. The stock 21
  layout remains the default and its golden hashes are unchanged.
- A 2 MB VRAM layout (22) keeps the stock DRAM amount and still runs, but changes the
  VRAM base the guest sees and therefore the rendered frame; do not use it for
  compatibility captures.
- The CPU clock option supports 0.5x-4x. It is a timing override, not a performance
  switch with a compatibility guarantee. The stock 12.5 MHz clock is unchanged and is
  the only validated setting for the compatibility matrix. Save states record the clock
  and warn on a mismatch.
