# Configuration Reference

This document describes the desktop settings file, per-game overrides, input profiles,
NVRAM, paths, and environment variables. The CLI does **not** read `settings.json`; its
behavior is controlled entirely by command-line options (see
[`CliReference.md`](CliReference.md)).

---

## 1. Where settings live

The desktop app uses .NET's local application data folder:

```text
<LocalApplicationData>/5DO/
```

`AppSettingsStore.DefaultDirectory` and `DefaultPath` implement this. On Windows:

```text
%LOCALAPPDATA%\5DO\settings.json
%LOCALAPPDATA%\5DO\nvram.ram
%LOCALAPPDATA%\5DO\states\9F7D72BC\slot-00.tdos
```

On Linux, .NET maps `LocalApplicationData` to the XDG data directory, typically
`~/.local/share/5DO`. On macOS it is the .NET `LocalApplicationData` location for the
current user; use the **About** dialog or the path shown in **Settings > Paths** to see
the exact path rather than hard-coding one.

| File / directory | Purpose |
|---|---|
| `settings.json` | Persistent global desktop settings, including the input profile. Per-game settings live in `game-configs/`. |
| `game-configs/` | User-editable per-game configuration files, one `<GAMEID>.json` per game with that game's `recommended`, `overrides`, `profile`, `inputProfile`, and `discPatchProfile` settings. Release bundles ship loose seed files for only the games that need special configuration; missing seeds are copied here on startup without overwriting user edits. **Settings > Paths > Game configs > Open folder** opens this directory and shows the current game's file path. |
| `nvram.ram` | Shared 32 KB 3DO NVRAM image (global version 0), written atomically. |
| `nvram.<version>.ram` | Global version 1-9 image. |
| `nvram/per-game/<gameId>.<version>.ram` | Per-game NVRAM image. |
| `nvram*.bad` | A corrupt NVRAM image moved aside on load; the app starts fresh. |
| `states/` | Default per-game save-state root: `states/<GAMEID>/slot-NN.tdos`, sidecar JSON, PNG thumbnail, plus a per-game `autosave/` directory. |
| `library-cache.json` | Last-known library scan cache. |
| `library-state.json` | Favorites, play time, completion, and private notes. |
| `library-metadata.json` | Optional offline metadata overlay. |
| `library-health.json` | Cached disc-health verification results. |
| `cheats/` | Default per-game cheat JSON directory. |
| `patches/` | Default per-game patch documents and imported patch files. |
| `covers/` | Downloaded online cover catalog, WebP images, and optional bulk pack. |
| `settings.json.tmp` | Temporary file used during atomic settings writes. |

The screenshot directory defaults to the user's **Pictures** folder when
`ScreenshotDirectory` is empty. The save directory defaults to
`<data-directory>/states` when empty.

**Portable mode.** Place a `portable.flag` file next to the executable (or pass
`--portable`) to keep `settings.json`, `game-configs/`, NVRAM, `states/`, cheats, library
state, and logs beside the executable. `FIVEDO_DATA_DIR` overrides the data directory and
is useful for separate instances. Portable mode never writes to `%LOCALAPPDATA%`; the
executable directory must be writable.

**Named profiles.** `--config-profile <name>` (or `FIVEDO_PROFILE`) selects
`<data-directory>/profiles/<name>/` for settings, `game-configs/`, NVRAM, save states,
cheats, patches, covers, library state, and logs. Profiles are created on first launch
and isolated from each other.
`5do settings profiles` lists existing profile directories; `FIVEDO_DATA_DIR` takes
precedence over a named profile. Settings > Paths selects a profile and writes
`<base>/default-profile.txt` for the next launch, creates a profile from the current
settings, opens the profiles folder, and imports/exports a self-contained settings JSON
(including per-game maps; it does not read or write a sibling `game-configs/` folder). The desktop
acquires `<data>/5do.instance.lock` at startup; a second process using the same directory
shows the owner and exits. `FIVEDO_ALLOW_MULTIPLE=1` disables that guard. Different
profiles or data directories use different lock files and may run together.

**Settings > Open Settings Folder** opens this effective data directory in the system
file manager (the folder containing `settings.json`). By default the settings, library
cache/state/metadata/health files, NVRAM, save states, cheats, patches, downloaded tools,
and cover cache all live under this one user-data folder. Paths that can be redirected
in **Settings > Paths** include save states, screenshots (default: the user's Pictures
folder), local covers, cheats, patches, NVRAM, and library metadata. Named profiles keep
all of the above, including `covers/`, inside `<base>/profiles/<name>/`, so everything
for that profile stays in the same folder as its `settings.json`. Game folders and BIOS
files stay wherever you keep them. Logs are written inside this folder on Windows and in
the platform log directory on Linux/macOS (see `FIVEDO_LOG_DIR`).

Settings are written through a temporary file and an atomic replace by default and carry
`"SettingsVersion": 19`. An older file is loaded with defaults for new properties and
rewritten at the current version on the next save. If a cloud-sync provider, read-only
file, or another process denies the atomic replace, the store copies the completed
temporary file over the destination; if even that write is denied, the application keeps
running and logs a warning instead of failing the action. A file written by a newer build
is copied to `settings.json.v<version>.bak` before it is loaded, so the newer bytes are
never silently replaced; unknown fields are not preserved in the rewritten file, so use
the newer build to keep them. A malformed `settings.json` is copied to
`settings.json.invalid-<timestamp>.bak` before defaults are used, so the original bytes
are never silently lost. Back up or delete the file to reset the desktop configuration.

---

## 2. `settings.json` schema

The file is indented JSON with PascalCase property names and string enum values.
Unknown properties are ignored by `System.Text.Json`. Fresh settings use the optimized
defaults: OpenGL presentation, match-window output, sharp-bilinear filtering, vsync on,
integer scaling, and automatic presentation frame skipping. The following table lists
the global serialized properties in `AppSettings`. Per-game maps (`BiosOverrides`,
`FixModeOverrides`, `FilterOverrides`, `RegionOverrides`, `InputDeviceOverrides`,
`GameProfiles`, `GameOverrides`, `InputProfiles`, and `DiscPatchProfiles`) are read from
older `settings.json` files and migrated to `game-configs/<GAMEID>.json`; new saves write
them only in the per-game files.

| Property | Type | Default | Meaning |
|---|---|---|---|
| `SettingsVersion` | int | `19` | Settings schema version. Unversioned files are migrated on load. |
| `Language` | string | `"system"` | UI locale code (`de`, `en`, `es`, `fr`, `it`, `ja`, `ko`, `pt-br`, `zh`) or `system`. Presentation-only; `--locale` overrides it for one launch. |
| `UiTheme` | enum | `"Dark"` | Desktop palette: `Dark`, `Light`, or `HighContrast`. Presentation-only and applied without restart. |
| `UiScale` | int | `100` | Desktop interface scale in percent (`100`–`200`). Applies on the next launch; emulation, input, audio, save states, and frame hashes are unchanged. |
| `EnableBugReports` | bool | `true` | Allow warning-or-higher events to be submitted to the bug-report service. Read at startup; `FIVEDO_BUG_REPORTS=0` and automated runs still override it. |
| `EnableLaunchStatistics` | bool | `true` | Send the application id and version to the launch-statistics service. Read at startup; `FIVEDO_STATS=0` and automated runs still override it. |
| `IpcControlEnabled` | bool | `false` | Host the opt-in local IPC control socket for Stream Deck, OBS, and scripts. The endpoint is a named pipe or Unix domain socket scoped to the data directory; every request needs the token in `ipc/control.token`. Never opens a TCP port. See [Local IPC control](IpcControl.md). |
| `GdbStubEnabled` | bool | `false` | Host the opt-in ARM60 GDB remote stub on `127.0.0.1` while emulation is running. Disabled by default; pausing or stopping the game stops the listener. See [ARM60 GDB stub](GdbStub.md). |
| `GdbStubPort` | int | `1234` | Loopback TCP port for the ARM60 GDB stub, 1-65535. Invalid persisted values fall back to `1234`. |
| `FirstRunCompleted` | bool | `false` | Whether the first-run guide has been shown. |
| `BiosPath` | string | `""` | Last primary BIOS path; fallback when auto-selection is off or unavailable. |
| `Bios2Path` | string | `""` | Optional BIOS2/Kanji font path. |
| `BiosFolder` | string | `""` | Folder scanned for automatic region/BIOS selection. |
| `AutoBios` | bool | `true` | Select a region-appropriate BIOS when `BiosFolder` is set. |
| `AllowUnsignedDiscs` | bool | `false` | Explicitly allow unsigned, homebrew, and arcade discs by disabling the BIOS media RSA check in memory. A known No-RSA BIOS is preferred when available; otherwise a compatible retail 1 MB image is patched with the documented two-site bypass. The BIOS file is never modified. |
| `BiosOverrides` | object | `{}` | Per-game BIOS MD5 overrides keyed by 4DO game ID. |
| `DonationEmail` | string | `""` | Optional email used to recognize a 5DO donation. |
| `HasDonated` | bool | `false` | Cached confirmation for `DonationEmail`. |
| `DonationLastCheckedUtc` | string? | `null` | UTC timestamp of the last successful donation check. |
| `DiscPath` | string | `""` | Last disc path. |
| `RecentDiscs` | string[] | `[]` | Recent disc paths, newest first, capped at 10. |
| `SaveDirectory` | string | `""` | Save-state root; empty means `<LocalApplicationData>/5DO/states`. Each game stores its numbered slots and autosave under `<GAMEID>/`. |
| `ScreenshotDirectory` | string | `""` | Screenshot directory; empty means the user's Pictures folder. |
| `CheatsDirectory` | string | `""` | Per-game cheat JSON directory; empty means `<LocalApplicationData>/5DO/cheats`. |
| `PatchesDirectory` | string | `""` | Per-game in-memory patch directory; empty means `<LocalApplicationData>/5DO/patches`. |
| `SaveSlot` | int | `0` | Selected zero-based slot number. Clamped to the slot count on load. |
| `SaveSlotCount` | int | `10` | Number of save slots per game. Clamped to 1..100 on load. |
| `AutoSaveEnabled` | bool | `true` | Write the current game's rolling autosave on pause, clean exit, and the configured interval. It never overwrites a manual slot or another game's autosave and is suppressed in RetroAchievements hardcore mode. |
| `AutoSaveIntervalSeconds` | int | `300` | Interval autosave period in seconds, clamped to 60..3600 (1-60 minutes). Zero or missing uses 300. |
| `AutoResumeEnabled` | bool | `true` | Restore the current game's per-game autosave when the last disc reopens at startup, only when its disc and BIOS hashes match. Disable to leave it under **Emulation > Resume Autosave**. |
| `AutoLoadLastManualSlot` | bool | `false` | Opt-in: when a disc opens, load the newest manual slot from that game's directory. It runs once per open, skips hardcore/netplay/movie/smoke runs, and suppresses autosave-resume for that open. |
| `LibraryFolders` | string[] | `[]` | Folders scanned by the game library. |
| `LibraryCardSize` | double | `176` | Game-card width in device-independent pixels for the grid library (128-384). Invalid values fall back to the default. |
| `LibraryViewMode` | enum string | `"Grid"` | Persisted game-library layout: `Grid` opens the cover-card grid, `List` opens the compact list with cover thumbnails, `CoverlessList` opens the text-only list without covers. Invalid values fall back to `Grid`. |
| `LibraryMetadataPath` | string | `""` | Optional offline metadata JSON; empty means `<LocalApplicationData>/5DO/library-metadata.json`. |
| `DiscDatPath` | string | `""` | Optional Redump/No-Intro DAT used by the library disc-health check; empty disables the known-dump match. |
| `OdeRoot` | string | `""` | Folder exposed to ODE-aware homebrew as the virtual disc root. Empty disables the ODE CD command set. The guest browses `.iso`/`.cue` files below it and is sandboxed to the tree. |
| `AutoGameFixes` | bool | `true` | Apply the built-in per-game fix-mode mapping and configuration file recommendations (timing and overscan) automatically when a game has no explicit profile. |
| `FixModeOverrides` | object | `{}` | Per-game fix-mode overrides, keyed by game ID. |
| `FilterOverrides` | object | `{}` | Per-game filter overrides, keyed by game ID. |
| `GameProfiles` | object | `{}` | Per-game profile snapshots, keyed by game ID. Each entry holds `Profile`, `Region`, `ArmTiming`, `ClioTimers`, `CelTiming`, `CdromTiming`, `CdSpeed`, `CpuClockMultiplier`, `RandomSeed`, `OperaDipir`, `OperaSoftReset`, `SwiHle`, `CpuBackend`, `CdAudioVolume`, `CdAudioMuted`, `RunAheadFrames`, `FrameDelayFrames`, `Vrr`, `AudioSyncMilliseconds`, `BiosMd5`, `FixMode`, `Filter`, `Deinterlace`, `HighResolution`, `TrueHighResolution`, `Overscan`, `InputDevices`, `NvramStorageMode`, `NvramVersion`, and `CheatBundle`. |
| `GameOverrides` | object | `{}` | Per-game presentation, input, and emulation overrides keyed by game ID. Each entry holds optional `Renderer`, `OutputResolution`, `Filter`, `Aspect`, `CustomAspect`, `Overscan`, `Vsync`, `AudioDevice`, `AudioVolume`, `InputDevices`, `ActiveInputDevices`, `Region`, `ArmTiming`, `ClioTimers`, `CelTiming`, `CdromTiming`, `CdSpeed`, `CpuClockMultiplier`, `MemoryConfiguration`, `CpuBackend`, `RandomSeedOverride`/`RandomSeed`, `FixMode`, `HighResolution`, `TrueHighResolution`, `Deinterlace`, `OperaDipir`, `OperaSoftReset`, `SwiHle`, `CdAudioVolume`, `CdAudioMuted`, `RunAheadFrames`, `FrameDelayFrames`, `Vrr`, `AudioSyncMilliseconds`, `NvramStorageMode`, `NvramVersion`, and `BiosMd5`. A missing/null value uses the global setting, stored profile, or recommendation. |
| `Filter` | enum string | `"SharpBilinear"` | Global presentation filter. |
| `Deinterlace` | enum string | `"Auto"` | 480i/240p field handling: `Auto` (detect and weave complementary fields), `Bob` (present every field, reference-compatible hashes), `Weave` (always combine two fields into 480/576 lines), or `Blend` (average two fields). Presentation-only. |
| `FrameSkip` | enum string | `"Auto"` | Presentation frame-skip policy: `Off`, `Auto`, `OneInTwo`, `OneInThree`, `OneInFour`, or `OneInFive`. Only presentation is skipped; emulation and audio always run every frame. |
| `Aspect` | enum string | `"FourThree"` | Aspect policy: `Integer`, `FourThree`, `FiveFour`, `SixteenNine`, `SixteenTen`, `TwentyOneNine`, `Stretch`, or `Custom`. |
| `CustomAspect` | double | `1.3333` | Width/height ratio used when `Aspect` is `Custom`. |
| `Vsync` | bool | `true` | Request platform vsync (where supported). |
| `Vrr` | bool | `false` | Disable the blocking swap interval and present each new emulated field without a compositor re-presentation loop so a VRR/adaptive-sync display can follow the field rate. Actual VRR activation depends on the GPU/driver/monitor/desktop. |
| `RunAheadFrames` | int | `0` | Speculative frames ahead of presentation, 0-2. Trades CPU for lower input latency; rewind and deterministic movie recording are disabled while active. |
| `FrameDelayFrames` | int | `0` | Hold the presented image this many frames behind the core, 0-8. Intentionally increases latency; zero is the default. |
| `IntegerScale` | bool | `true` | Prefer integer scaling for 4:3/integer modes. |
| `DisplayRefreshRate` | int | `60` | Presentation refresh rate in hertz. `60` keeps render-on-demand, `30`-`480` re-present the latest frame at that rate, and `0` follows the compositor. The 3DO still produces 60 fields per second (50 for PAL). |
| `Mp4Backend` | enum string | `"Ffmpeg"` | MP4 recording backend: `Ffmpeg` (CPU `FrameAssembler` BGRA frames to external FFmpeg) or `Gpu` (Windows Direct3D 11 offscreen output submitted to a Media Foundation hardware H.264 encoder — NVENC/QSV/AMF — with automatic fallback to FFmpeg and a reported reason). |
| `Mp4Quality` | enum string | `"Medium"` | MP4 quality preset used when the bitrate is automatic: `Low`, `Medium`, or `High`. |
| `Mp4Codec` | enum string | `"Auto"` | MP4 encoder: `Auto`, `LibX264`, `H264Nvenc`, `H264Qsv`, `H264Amf`, `H264Videotoolbox`, or `Mpeg4`. An explicit encoder missing from the installed FFmpeg fails with a typed error. |
| `Mp4BitrateKbps` | int | `0` | Average MP4 video bitrate in kb/s (0-100000). Zero keeps the quality preset; a positive value emits `-b:v` and overrides the CRF. |
| `Mp4Resolution` | enum string | `"Native"` | MP4 output size: `Native`, `Sd480` (640x480), `Hd720` (960x720), or `Hd1080` (1440x1080). Fixed sizes are nearest-neighbor scaled and tagged 4:3. |
| `Mp4FrameRate` | int | `0` | MP4 capture rate. Zero records every presented frame; a lower value (10-60) decimates after presentation while emulation and audio keep full speed. |
| `GifFrameRate` | int | `30` | Animated GIF capture rate, 1-50 fps. Sources above 50 fps are decimated. |
| `RememberWindowGeometry` | bool | `true` | Restore the last normal window size and position. Off-screen saved positions are ignored and the window is centered. |
| `WindowWidth`, `WindowHeight` | int | `1060`, `620` | Last normal window size, clamped to 640×480..10000×10000. |
| `WindowX`, `WindowY` | int? | `null` | Last normal window position; null centers the window. |
| `WindowMaximized` | bool | `false` | Restore the window maximized. |
| `StartFullscreen` | bool | `false` | Enter fullscreen when the desktop shell opens. `--fullscreen` also requests it. |
| `FullscreenMonitor` | int | `-1` | Fullscreen monitor index, or -1 for the current monitor. |
| `OverscanPixels` | int | `0` | Legacy uniform crop applied to every edge when the per-edge values are all zero (0-32). Presentation-only. |
| `OverscanLeft` | int | `0` | Left-edge crop in native pixels (0-32), doubled in high-resolution presentation. Takes precedence over `OverscanPixels` when any per-edge value is nonzero. |
| `OverscanTop` | int | `0` | Top-edge crop in native pixels (0-32), doubled in high-resolution presentation. |
| `OverscanRight` | int | `0` | Right-edge crop in native pixels (0-32), doubled in high-resolution presentation. |
| `OverscanBottom` | int | `0` | Bottom-edge crop in native pixels (0-32), doubled in high-resolution presentation. |
| `VideoBorderPixels` | int | `0` | Gray/void border around the presented image in screen pixels (0-64). Presentation-only. |
| `VoidAreaColor` | string | `"#FF101010"` | Void-area and border color as `#RRGGBB` or `#AARRGGBB`. Invalid values fall back to the default. |
| `Renderer` | enum string | `"OpenGl"` | Presentation backend: `OpenGl`, `Vulkan`, or `Software`. |
| `OutputResolution` | enum string | `"Window"` | Final output size: `Window`, `Native`, `Scale2X`, `Scale3X`, `Scale4X`, `Hd720`, `FullHd1080`, `Qhd1440`, or `Uhd2160`. |
| `ShowOverlay` | bool | `false` | Show the FPS/status overlay, frame-time graph, percentiles, and per-stage timing. |
| `ShowOverlayGraph` | bool | `true` | Draw the rolling frame-time graph inside the overlay. |
| `ShowOverlayStages` | bool | `true` | Show the per-stage core-loop/GPU/present/audio timing line. |
| `OverlayOffsetX` | double | `0` | Horizontal overlay drag offset in device-independent pixels. |
| `OverlayOffsetY` | double | `0` | Vertical overlay drag offset in device-independent pixels. |
| `OverlayOpacity` | double | `0.85` | Overlay opacity, 0.2..1. Shift+wheel changes it. |
| `OverlayScale` | double | `1.0` | Overlay text and graph scale, 0.75..2. Ctrl+wheel changes it. |
| `ShowInputDisplay` | bool | `false` | Show the frame/skip/lag counters and controller buttons over the game. |
| `InputDisplayPlayer` | int | `1` | Controller port (1-6) shown by the input display. |
| `OsdEnabled` | bool | `true` | Show transient on-screen notifications. |
| `OsdPosition` | enum string | `"TopRight"` | Notification anchor: `TopLeft`, `TopCenter`, `TopRight`, `BottomLeft`, `BottomCenter`, or `BottomRight`. |
| `OsdOpacity` | double | `0.9` | Notification opacity, 0.1..1. |
| `OsdDurationMilliseconds` | int | `2200` | Notification lifetime, 500..10000 ms. |
| `RetroAchievementsEnabled` | bool | `false` | Enable the RetroAchievements client. |
| `RetroAchievementsUsername` | string | `""` | Account name. |
| `RetroAchievementsHardcore` | bool | `false` | Use hardcore rules and unlocks. Blocks save-state loads, rewind, frame advance, cheats, TAS/movie playback, input recording, slow motion, and input tools; fast-forward and creating save states remain available. Casual-to-hardcore switches reset the game. Hardcore credit is pending RA client approval. |
| `RetroAchievementsShowNotifications` | bool | `true` | Show unlock/game-identification OSD messages. |
| `RetroAchievementsShowProgressNotifications` | bool | `false` | Show measured-progress OSD messages. |
| `RetroAchievementsShowRichPresence` | bool | `true` | Show rich presence in the shell. |
| `RetroAchievementsShowLeaderboardNotifications` | bool | `true` | Show leaderboard start/cancel/submit OSD messages. |
| `RetroAchievementsScreenshotOnUnlock` | bool | `false` | Write a tagged screenshot when an achievement unlocks. |
| `RetroAchievementsIncludeUnofficial` | bool | `false` | Activate unofficial achievements locally; excluded from totals and awards. |
| `RetroAchievementsHost` | string | `"https://retroachievements.org"` | Web API host. |
| `QuickMenuEnabled` | bool | `true` | Enable the F4/Select+Start in-game quick menu. |
| `SaveNativeScreenshot` | bool | `false` | Also write a `-native` CPU frame beside each screenshot. |
| `ScreenshotFormat` | enum string | `"Png"` | New screenshot format: `Png` (lossless), `Jpeg`, or `Webp` (both lossy, quality 90). |
| `Bloom` | float | `0.35` | CRT bloom strength, 0..1. |
| `FsrSharpness` | float | `0.8` | FSR 1.0 RCAS sharpness, 0 (soft) .. 1 (maximum). |
| `HighResolution` | bool | `true` | 640x480 presentation mode, enabled by default for new settings; the guest stays native and the frame is a 2x nearest upscale. |
| `TrueHighResolution` | bool | `false` | Experimental true 2× CEL path; independent 480-line fields, available for every title. |
| `Profile` | enum string | `"Compatible"` | Last selected timing profile: `Compatible`, `Accuracy`, `Performance`, or `Custom`. The individual timing fields remain authoritative. |
| `Region` | enum string | `"Ntsc"` | Video region used when `AutoRegion` is off: `Ntsc` (320x240, 60 Hz), `Pal1` (320x288, 50 Hz), or `Pal2` (384x288, 50 Hz). |
| `AutoRegion` | bool | `true` | Follow the resolved BIOS video standard: PAL BIOS selects PAL1, NTSC selects NTSC. Disable to force `Region`. |
| `ArmTiming` | enum string | `"FreeDoCompatible"` | ARM60 N-cycle class: `FreeDoCompatible` (N=4) or `Arm60Datasheet` (N=2, accuracy). |
| `ClioTimers` | enum string | `"FreeDoCompatible"` | CLIO timer scan: `FreeDoCompatible` (all sixteen timers per event) or `OperaScheduler` (one slot at a time with an explicit cascade carry). |
| `CelTiming` | enum string | `"FreeDoCompatible"` | MADAM CEL timing: `FreeDoCompatible` (synchronous draw) or `OperaBusy` (deferred draw with a pixel/texel busy deadline). |
| `CdromTiming` | enum string | `"FreeDoCompatible"` | CD-ROM data timing: `FreeDoCompatible` (immediate transfers) or `OperaCycleBased` (cycle-based sector readiness with delayed status/FIQ). |
| `CdSpeed` | enum string | `"X2"` | Effective read speed for `OperaCycleBased`: `Unbounded`, `X1`, `X2` (stock), `X4`, `X8`, `X16`, `X24`, or `X32`. Ignored by `FreeDoCompatible`. |
| `MemoryConfiguration` | enum string | `"Dram2MbVram1Mb"` | DRAM/VRAM capacity: `Dram2MbVram1Mb` (stock 21), `Dram2MbVram2Mb` (22), `Dram4MbVram1Mb` (41), `Dram4MbVram2Mb` (42), `Dram8MbVram1Mb` (81), `Dram8MbVram2Mb` (82), `Dram14MbVram2Mb` (E2), or `Dram15MbVram1Mb` (F1). Recorded in save states; changing it restarts the machine. |
| `CpuClockMultiplier` | double | `1.0` | ARM clock multiplier, 0.5..4.0 (6.25-50 MHz). 1.0 is the stock 12.5 MHz. |
| `RandomSeed` | uint? | `null` | Optional initial DSP PRNG seed; `null` uses FreeDO's `0xa5a5a5a5`. |
| `OperaDipir` | bool | `false` | Opt-in CLIO DIPIR latches and XBUS access aborts. Recorded in save states and included in per-game profiles. |
| `OperaSoftReset` | bool | `false` | Opt-in Opera ARM/MADAM/DSP soft-reset path for CLIO CSTAT resets. Recorded in save states and included in per-game profiles. |
| `SwiHle` | bool | `false` | Opt-in Portfolio OS fixed-point math SWI HLE (`0x50000`-`0x50012`). Recorded in save states and included in per-game profiles. It is a performance mode that skips the guest handler's cycles and register clobbers, so some titles change behavior. |
| `CpuBackend` | enum string | `"Interpreter"` | Guest ARM60 backend. `Interpreter` is the reference; `Jit` compiles hot blocks and falls back safely. |
| `NvramStorageMode` | enum string | `"Global"` | `Global` keeps one shared image; `PerGame` keeps a separate image per 4DO game ID. |
| `NvramVersion` | int | `0` | Independent NVRAM version slot, 0-9. |
| `NvramDirectory` | string | `""` | Directory that owns the NVRAM layout; empty means the resolved data directory (portable-aware). |
| `Volume` | float | `1.0` | OpenAL gain, 0..1. |
| `AudioEnabled` | bool | `true` | Enable live OpenAL output. |
| `CdAudioVolume` | float | `0.8` | CD-DA mix level, 0..1. Applies only while PLAY_AUDIO is active. |
| `CdAudioMuted` | bool | `false` | Keep CD-DA playback running but remove it from the mixed output. |
| `AudioDevice` | string | `""` | OpenAL playback device name; empty follows the system default (including live default-endpoint changes). A configured device is preferred; while unavailable/disconnected output falls back to the system default with a warning notice and switches back when it returns. |
| `AudioBufferMilliseconds` | int | `100` | Target OpenAL buffer latency, 20-500 ms. |
| `AudioSyncMilliseconds` | int | `0` | Host audio/video offset, -512..512 ms. Positive delays audio by inserting silence; negative advances it by dropping the first samples. Applied when OpenAL output is created or reset. |
| `AudioTimeStretchEnabled` | bool | `false` | Pitch-preserving live time stretch during fast-forward and 0.5x slow motion. Emulated PCM, recordings, the audio hash, frame hashes, and save states are unchanged. |
| `AudioTimeStretchMaxSpeed` | int | `4` | Highest fast-forward multiplier that is time-stretched, 1..4. Higher speeds and 0.25x slow motion stay muted. |
| `PointerPort` | int | `0` | `0` sends host pointer input to every pointer device; `1`-`8` routes it to that controller port. |
| `HideLightgunCrosshair` | bool | `false` | Hide the desktop lightgun crosshair. The pointer still drives the emulated lightgun; useful when the game draws its own reticle or when recording. |
| `PointerScale` | float | `1.0` | Pointer calibration scale (0.5-2.0). |
| `PointerOffsetX`, `PointerOffsetY` | int | `0` | Pointer calibration offset in native pixels. |
| `AutoSwapOnEject` | bool | `true` | Advance to the next playlist entry when the guest ejects the disc (ODE-style). Without a playlist, **F3** opens a disc picker. |
| `RewindEnabled` | bool | `true` | Record compressed keyframes and input for rewind. |
| `RewindSeconds` | int | `60` | Rewind history length in seconds, 30..300. |
| `FastForwardMultiplier` | int | `4` | Fast-forward speed, 2..10. Audio is muted unless `AudioTimeStretchEnabled` covers the speed. |
| `InputDevices` | string[] | eight `"Joypad"` entries | PBUS device per port: `Joypad`, `Flightstick`, `Mouse`, `Lightgun`, `ArcadeLightgun`, `OrbatakTrackball`, or `None`. Active ports 7-8 use the Opera daisy chain; the legacy 4DO packet carries six. |
| `ActiveInputDevices` | int? | `null` (automatic) | Maximum polled PBUS devices, 0-8. `0` reports no devices; `8` allows every port. Automatic keeps one joypad and grows to the highest configured peripheral port. |
| `InputDeviceOverrides` | object | `{}` | Per-game eight-device lists keyed by game ID. An override wins over `InputDevices`. |
| `AutoInputDevices` | bool | `true` | Seed a lightgun or Orbatak trackball override for known titles when the game has no override. |
| `Input` | object | defaults | Eight-player keyboard/gamepad bindings, per-device device profiles, and hotkeys. |
| `M2Input` | object | defaults | 3DO M2 input profile: keyboard/gamepad action bindings, home control-port pad/pod settings, and optional DIP override. |

The RetroAchievements Connect token and the optional web API key are not settings keys.
They are stored through Windows DPAPI, the macOS Keychain, or libsecret; legacy
`RetroAchievementsToken` values are migrated on load and removed from `settings.json`.
The web API key is used only for official leaderboard-entry pages and is entered in the
RetroAchievements window.

The legacy `PreferOpenGl` boolean is still read when loading older files; `false` maps to
`Renderer: "Software"`. New files write `Renderer` instead.

Settings schema version 19 adds `LibraryViewMode` for the persisted game-library
grid/list/coverless-list layout (default `Grid`; legacy pre-release `LibraryGridView`
`false` values migrate to `List`). Settings schema version 18 adds `Mp4Backend` for the
GPU/FFmpeg MP4 recording backend (default `Ffmpeg`; invalid values fall back to `Ffmpeg`).
Settings schema version 17 adds
the opt-in loopback ARM60 GDB stub fields
`GdbStubEnabled` (default `false`) and `GdbStubPort` (default `1234`, range `1-65535`).
Settings schema version 16 adds `Input.DeviceProfiles` for per-device gamepad mapping
profiles. Settings schema version 15 adds `GameOverrides` for the per-game
presentation, input, and emulation overrides (`Renderer`, `OutputResolution`, `Filter`,
`Aspect`, `CustomAspect`, `Overscan`, `Vsync`, `AudioDevice`, `AudioVolume`, `InputDevices`,
`ActiveInputDevices`, `Region`, `ArmTiming`, `ClioTimers`, `CelTiming`, `CdromTiming`,
`CdSpeed`, `CpuClockMultiplier`, `MemoryConfiguration`, `CpuBackend`,
`RandomSeedOverride`/`RandomSeed`, `FixMode`, `HighResolution`, `TrueHighResolution`,
`Deinterlace`, `OperaDipir`, `OperaSoftReset`, `SwiHle`, `CdAudioVolume`, `CdAudioMuted`,
`RunAheadFrames`, `FrameDelayFrames`, `Vrr`, `AudioSyncMilliseconds`, `NvramStorageMode`,
`NvramVersion`, and `BiosMd5`). These fields remain optional within schema 15; older files
load with no overrides. Settings
schema version 14
adds `Mp4Codec`, `Mp4BitrateKbps`, `Mp4Resolution`,
`Mp4FrameRate`, and `GifFrameRate` (and documents the existing `Mp4Quality`). Older files
load with the defaults in the table: Auto/libx264 preference, preset quality, native
size, source frame rate, and a 30 fps GIF. Invalid codec or resolution names fall back to
`Auto`/`Native`; the bitrate is clamped to 0-100000 kb/s, and out-of-range MP4/GIF rates
reset to the source/default values. FFmpeg-capability validation happens when a recording
starts, not on settings load, so a settings file remains portable between machines.

### Enum values

`Filter` (string): `Accurate`, `Nearest`, `SharpBilinear`, `Bicubic`, `Crt`, `ArcadeCrt`,
`Xbr`, `Hqx`, `Hqx3x`, `Hqx4x`, `Mmpx`, `Fsr`.

`FrameSkip` (string): `Off`, `Auto`, `OneInTwo`, `OneInThree`, `OneInFour`,
`OneInFive`. `Auto` skips a presentation frame only after three presented frames exceed
the audio-derived frame budget; it recovers after 120 good frames. The fixed modes
present one of every 2/3/4/5 emulated frames. In every mode the ARM CPU, CEL engine,
DSP, timers, and CD-ROM still execute all frames, so game speed, input, audio, and save
states are identical.

`Aspect` (string): `Integer`, `FourThree`, `FiveFour`, `SixteenNine`,
`SixteenTen`, `TwentyOneNine`, `Stretch`, `Custom`. The fixed ratios are presentation
presets; they letterbox or pillarbox the source without changing emulated resolution.

`Renderer` (string): `OpenGl`, `Vulkan`, `Software`.

`Mp4Backend` (string): `Ffmpeg`, `Gpu`.

`Profile` (string): `Compatible`, `Accuracy`, `Performance`, `Custom`. A profile is a
shortcut for the individual timing fields; it never changes fixes, high-resolution or
true 2× mode, or the random seed. If the fields no longer match the selected profile, the
dialog saves `Custom`.

`Region` (string): `Ntsc`, `Pal1`, `Pal2`. NTSC runs 60 fields per second with 240
visible lines. PAL1/PAL2 run 50 fields per second with 288 visible lines; PAL2 is 384
pixels wide. PAL requires a European BIOS and changes the machine timing, so restart the
machine after changing it.

`ClioTimers` (string): `FreeDoCompatible`, `OperaScheduler`.

`CelTiming` (string): `FreeDoCompatible`, `OperaBusy`.

`CdromTiming` (string): `FreeDoCompatible`, `OperaCycleBased`.

`CdSpeed` (string): `Unbounded`, `X1`, `X2`, `X4`, `X8`, `X16`, `X24`, `X32`.

`CpuBackend` (string): `Interpreter`, `Jit`. The JIT is experimental and remains slower than the interpreter on the local boot test; the interpreter is the default.

`NvramStorageMode` (string): `Global`, `PerGame`.

`OutputResolution` (string): `Window`, `Native`, `Scale2X`, `Scale3X`, `Scale4X`,
`Hd720`, `FullHd1080`, `Qhd1440`, `Uhd2160`.

`FixModeOverrides` values (string flags): `None`, `BitTiming1`, `BitTiming2`,
`BitTiming3`, `BitTiming4`, `BitTiming5`, `BitTiming6`, `BitTiming7`,
`GraphicsStepY`. Flags may be comma-separated when combined. The Settings dialog edits
the raw hexadecimal mask instead.

`FilterOverrides` values use the same filter names as `Filter`.

### Per-game override keys

Game IDs are normalized to the first eight hexadecimal characters, uppercased. A full
32-character MD5 is accepted and truncated. Example:

```json
"FixModeOverrides": {
  "0511D3D2": "BitTiming6"
},
"FilterOverrides": {
  "0511D3D2": "Fsr"
}
```

The lookup is case-insensitive and tolerates a full MD5 key.

### Example (abridged)

The real file contains six player profiles; this example shows the shape and the
player-1 defaults. See section 3 for the full input structure.

```json
{
  "SettingsVersion": 19,
  "FirstRunCompleted": true,
  "BiosPath": "C:\\3DO\\panafz1.bin",
  "Bios2Path": "",
  "BiosFolder": "C:\\3DO\\bios",
  "AutoBios": true,
  "AllowUnsignedDiscs": false,
  "BiosOverrides": {
    "6B1A7FED": "51F2F43AE2F3508A14D9F56597E2D3CE"
  },
  "DonationEmail": "",
  "HasDonated": false,
  "DonationLastCheckedUtc": null,
  "EnableBugReports": true,
  "EnableLaunchStatistics": true,
  "IpcControlEnabled": false,
  "GdbStubEnabled": false,
  "GdbStubPort": 1234,
  "DiscPath": "C:\\3DO\\Road Rash (USA).chd",
  "RecentDiscs": [
    "C:\\3DO\\Road Rash (USA).chd"
  ],
  "SaveDirectory": "C:\\Users\\me\\AppData\\Local\\5DO\\states",
  "ScreenshotDirectory": "",
  "CheatsDirectory": "",
  "PatchesDirectory": "",
  "SaveSlot": 0,
  "SaveSlotCount": 10,
  "AutoSaveEnabled": true,
  "AutoSaveIntervalSeconds": 300,
  "AutoResumeEnabled": true,
  "AutoLoadLastManualSlot": false,
  "RememberWindowGeometry": true,
  "WindowWidth": 1060,
  "WindowHeight": 620,
  "WindowX": null,
  "WindowY": null,
  "WindowMaximized": false,
  "StartFullscreen": false,
  "FullscreenMonitor": -1,
  "LibraryFolders": [
    "C:\\3DO"
  ],
  "LibraryMetadataPath": "",
  "DiscDatPath": "",
  "OdeRoot": "",
  "LibraryCardSize": 176,
  "LibraryViewMode": "Grid",
  "AutoGameFixes": true,
  "Filter": "SharpBilinear",
  "Deinterlace": "Auto",
  "Aspect": "FourThree",
  "CustomAspect": 1.3333,
  "Vsync": true,
  "Vrr": false,
  "RunAheadFrames": 0,
  "FrameDelayFrames": 0,
  "IntegerScale": true,
  "OverscanPixels": 0,
  "OverscanLeft": 0,
  "OverscanTop": 0,
  "OverscanRight": 0,
  "OverscanBottom": 0,
  "VideoBorderPixels": 0,
  "VoidAreaColor": "#FF101010",
  "Renderer": "OpenGl",
  "OutputResolution": "Window",
  "ShowOverlay": false,
  "ShowOverlayGraph": true,
  "ShowOverlayStages": true,
  "OverlayOffsetX": 0,
  "OverlayOffsetY": 0,
  "OverlayOpacity": 0.85,
  "OverlayScale": 1.0,
  "ShowInputDisplay": false,
  "OsdEnabled": true,
  "OsdPosition": "TopRight",
  "OsdOpacity": 0.9,
  "OsdDurationMilliseconds": 2200,
  "RetroAchievementsEnabled": false,
  "RetroAchievementsUsername": "",
  "RetroAchievementsHardcore": false,
  "RetroAchievementsShowNotifications": true,
  "RetroAchievementsShowProgressNotifications": false,
  "RetroAchievementsShowRichPresence": true,
  "RetroAchievementsShowLeaderboardNotifications": true,
  "RetroAchievementsScreenshotOnUnlock": false,
  "RetroAchievementsIncludeUnofficial": false,
  "RetroAchievementsHost": "https://retroachievements.org",
  "QuickMenuEnabled": true,
  "SaveNativeScreenshot": false,
  "ScreenshotFormat": "Png",
  "Bloom": 0.35,
  "FsrSharpness": 0.8,
  "HighResolution": true,
  "TrueHighResolution": false,
  "Region": "Ntsc",
  "AutoRegion": true,
  "Volume": 1.0,
  "AudioEnabled": true,
  "AudioDevice": "",
  "AudioBufferMilliseconds": 100,
  "AudioSyncMilliseconds": 0,
  "AudioTimeStretchEnabled": false,
  "AudioTimeStretchMaxSpeed": 4,
  "InputDeviceOverrides": {},
  "AutoInputDevices": true,
  "CdAudioVolume": 0.8,
  "CdAudioMuted": false,
  "AutoSwapOnEject": true,
  "RewindEnabled": true,
  "RewindSeconds": 60,
  "FastForwardMultiplier": 4,
  "Input": {
    "Players": [
      {
        "Name": "Player 1",
        "Keyboard": {
          "Up": "Up",
          "Down": "Down",
          "Left": "Left",
          "Right": "Right",
          "Z": "A",
          "X": "B",
          "C": "C",
          "A": "L",
          "S": "R",
          "Return": "P",
          "Back": "X"
        },
        "Gamepad": {
          "South": "A",
          "West": "B",
          "North": "C",
          "LeftShoulder": "L",
          "RightShoulder": "R",
          "LeftTrigger": "L",
          "RightTrigger": "R",
          "DpadUp": "Up",
          "DpadDown": "Down",
          "DpadLeft": "Left",
          "DpadRight": "Right",
          "LeftStickUp": "Up",
          "LeftStickDown": "Down",
          "LeftStickLeft": "Left",
          "LeftStickRight": "Right",
          "Start": "P",
          "Select": "X"
        }
      }
    ],
    "Hotkeys": {
      "SaveState": "F5",
      "LoadState": "F8",
      "Screenshot": "F12",
      "Fullscreen": "F11",
      "Pause": "P",
      "Reset": "F10",
      "SlotPrevious": "F6",
      "SlotNext": "F7",
      "FrameAdvance": "F9",
      "Rewind": "R",
      "FastForward": "Tab",
      "ToggleFastForward": "Space",
      "SlowMotion": "T",
      "ToggleGamegun": "F1"
    }
  }
}
```

In a real file `Players` has eight entries. Players 2-8 have no keyboard bindings by
default but do have the default gamepad mapping.

### BIOS selection

`BiosFolder` is the source of automatic selection. `AutoBios` defaults to `true`, but
selection only runs when `BiosFolder` is set; an existing `BiosPath`-only configuration
continues to use that exact BIOS. Selection order is:

1. `BiosOverrides[gameId]` (MD5), if present and found in the folder.
2. Game database `bios`/`bios2` fields for the title (Powers Kingdom Europe, Worldcup
   Super Stadium).
3. Known title filename requirements (Slayer Europe/USA, Powers Kingdom Europe, Arcade
   CD-ROM).
4. Region matching from the game database (`US`, `JP`, `EU`, and combined strings),
   including Kanji and patched-image preferences.
5. `BiosPath`/`Bios2Path` as the configured fallback.

`bios list`/`bios scan` and the Settings > Paths scan button validate the folder.
Per-game overrides can be assigned in Settings > Emulation > BIOS override, with
**Settings > System > Assign BIOS to Current Game...**, or in **Settings > System > BIOS / NVRAM Manager...**.
The manager also imports validated images and sets BIOS1/BIOS2. Save states already
warn when the loaded BIOS hash differs from the state header.

---

## 3. Input profile

`AppSettings.Input` is an `InputProfile`:

- `Players`: array of eight `PlayerProfile` objects.
- `Hotkeys`: action-name to key-name map.
- `GamepadHotkeys`: optional action-name to physical-control map. It is empty by default
  so a pad button is never consumed by both a console action and the emulated pad.
- `TurboBindings`: array of per-button autofire entries. Each has a zero-based `Player`,
  a single `Button`, `RateHz` (2-30), and `Mode` (`Hold` or `Toggle`).
- `Macros`: array of recorded button sequences. Each has `Name`, a zero-based `Player`,
  a single `Trigger` button, `DurationFrames` (1-6000), and `Steps` (frame offset plus
  `Buttons`).
- `GamepadDeadZone`: analog stick dead zone, 0-1, default 0.5.
- `GamepadTriggerThreshold`: analog trigger press threshold, 0-1, default 0.5.
- `GamepadRumbleEnabled`: opt-in XInput rumble pulse when a gamepad hotkey fires,
  default `false`.
- `DeviceProfiles`: dictionary keyed by stable backend-scoped device ID. Each value has
  `DeviceId`, `Backend` (`XInput`, `DirectInput`, `Evdev`, `IOKit`, or `Unknown`), `Name`,
  `Player` (one-based 3DO port, 1-8), and `Gamepad` (physical control name to
  `ControllerButton`; `null` inherits the global player mapping, an empty object clears
  every gamepad binding for that device). Devices without an entry use the existing
  compact-index fallback to the global `Players[index]` mapping.

Device IDs are stable within each backend: `xinput:slotN` for XInput slots,
`dinput:<instance-guid>` for DirectInput devices, `evdev:<bus>:<vendor>:<product>:<version>:<unique|phys|name>`
for Linux evdev devices, and `iokit:<vendor>:<product>:<location>[:serial]` for macOS
IOKit HID devices. A device profile keeps its assigned player and bindings when other
pads are unplugged or enumeration order changes; devices assigned to the same player merge
with a bitwise OR. Device profiles live inside `InputProfile`, so named, imported/exported,
per-game, and global input profiles all preserve them; older profiles without the map
load with an empty `DeviceProfiles` dictionary.

Each `PlayerProfile`:

| Property | Type | Meaning |
|---|---|---|
| `Name` | string | Display name, e.g. `Player 1`. |
| `Keyboard` | object | Key name (Avalonia `Key.ToString()`) to `ControllerButton`. |
| `Gamepad` | object | Physical control name to `ControllerButton`. |

`ControllerButton` values: `None`, `A`, `B`, `C`, `P`, `X`, `L`, `R`, `Up`, `Down`,
`Left`, `Right`. The main Enter and Backspace keys use their Avalonia names `Return` and
`Back`; older `Enter` and `Backspace` entries are normalized on load.

Gamepad binding names understood by `GamepadMapper`:

`South`, `East`, `West`, `North`, `LeftShoulder`, `RightShoulder`, `LeftTrigger`,
`RightTrigger`, `DpadUp`, `DpadDown`, `DpadLeft`, `DpadRight`, `LeftStick`,
`RightStick`, `LeftStickUp`, `LeftStickDown`, `LeftStickLeft`, `LeftStickRight`,
`RightStickUp`, `RightStickDown`, `RightStickLeft`, `RightStickRight`.

Default player-1 keyboard:

| 3DO | Key |
|---|---|
| Up/Down/Left/Right | Arrow keys |
| A | Z |
| B | X |
| C | C |
| L | A |
| R | S |
| P | Enter (`Return`) |
| X | Backspace (`Back`) |

Default gamepad mapping:

| Physical | 3DO |
|---|---|
| South (XInput A / evdev BTN_SOUTH) | A |
| West (XInput X / evdev BTN_WEST) | B |
| North (XInput Y / evdev BTN_NORTH) | C |
| LeftShoulder | L |
| RightShoulder | R |
| LeftTrigger | L (fallback) |
| RightTrigger | R (fallback) |
| D-pad directions | matching D-pad |
| Left stick directions | matching D-pad (fallback) |
| Start | P |
| Select | X |

PlayStation pads keep the same physical positions after layout detection: Cross is South
(A), Square is West (B), Triangle is North (C), and Circle is East (unbound by default).
Create is Select (X), Options is Start (P), and L3/R3 are the stick clicks.

Explicit stick/trigger bindings win over the fallback. The default radial dead zone is
0.5, the default trigger threshold is 0.5, and the default stick response is linear
(1.0). All three are configurable in the Input Bindings Gamepad tab; the thresholds are
clamped to 0-1 and the response curve to 0.5-2 when the profile is loaded.

The Input Bindings dialog also manages named input profiles. They are stored as the same
JSON format in `<data>/input-profiles/<name>.json`; **Save As** writes the current
bindings, selecting an entry loads it into the dialog, **Delete** requires a second click
to confirm, and **Import**/**Export** copy a profile file. The names are normalized with
`PortablePaths.NormalizeProfileName`, so path separators cannot escape the profile
folder. **OK** writes the edited bindings to the active `settings.json` profile unless
**Use for this game** is checked, in which case they are stored in that game's
`<data>/game-configs/<GAMEID>.json` file (`inputProfile`). Unchecking it for a game
removes that override and falls back to `AppSettings.Input`.

The Gamepad tab also has a **Device** selector. **Global (all other gamepads)** edits the
existing per-player bindings; selecting a detected or previously saved device edits that
device's `DeviceProfiles` entry. **Assigned player** sets the 3DO port; **Detect and map...**
prompts for each 3DO button in order and captures the next newly pressed physical control
(edge-triggered, with **Skip** and cancel), then saves the device profile. Editing a
control without a saved profile creates one from the current global player bindings;
**Remove profile** returns the device to global fallback. Unplugged devices with saved
profiles remain listed as disconnected until removed.

`Set All` on the keyboard tab starts at the first unbound button and advances through the
remaining buttons as keys are pressed; `Clear All` removes every keyboard binding for the
current player. The Gamepad tab has its own `Clear All`. Rumble is opt-in and available
only when the active backend supports it (currently XInput on Windows).

**Hotkeys:** the profile stores default F5 (save), F8 (load), F6/F7 (previous/next
slot), F9 (advance one frame while paused), Shift+F9 (rewind one frame), R (rewind one
second), P (pause/resume), Tab (hold to fast-forward), Space (toggle fast-forward),
T (cycle slow motion off/0.5x/0.25x),
F1 (connect/disconnect Gamegun), F4 (quick menu), F12 (screenshot), F11 (fullscreen),
and F10 (reset). Alt+Enter also
toggles fullscreen. The shell dispatches these bindings before forwarding a key to the
emulated pad; F11 and Alt+Enter also work from the library (after a game is loaded), and
Escape leaves fullscreen before it reaches the pause action. Escape remains a system
pause/stop/quit shortcut independent of the configured Pause key: the first press pauses,
the second stops the game and opens the library, and the third closes 5DO. Resuming,
stopping through another action, opening the quick menu, or losing window focus restarts
the sequence.
`HotkeyRouter` resolves the persisted action names case-insensitively, so a custom key
assignment in the profile is honored. Unknown action names and unbound keys are ignored.

The binding editor reports conflicts when one key/control is bound to multiple buttons,
one hotkey is bound to multiple actions, or a gamepad hotkey uses a control that is also
mapped to a player button. The **Hotkeys** tab edits the global console hotkey map
(rebind, clear, reset) and optionally assigns a physical gamepad control to each action;
cleared actions are stored as empty keys so the default binding is not re-added on the
next launch. Gamepad hotkeys are edge-triggered; a hold-style `FastForward` binding starts
on press and stops on release.

The **Turbo & Macros** tab edits `TurboBindings` and `Macros` for the selected player.
A turbo binding pulses its button at `RateHz` with a 50% duty cycle; `Hold` follows the
live button, `Toggle` starts on a rising edge and stops on the next one. A macro starts on
its trigger's rising edge and replays `Steps` at emulated frame boundaries; the steps own
only the buttons they name, the trigger is suppressed unless a step uses it, and the last
state holds until `DurationFrames` ends. Pulses and macro start frames use the machine
frame counter, so recorded input, TAS movies, and netplay peers capture the effective
state. Rewinding or loading a state clears the runtime pulse/toggle/macro state.
**Import...** accepts the frame-stamped `.txt` scripts written by **Tools > Record
Input**, keeps the selected player's entries, rebases them to frame zero, and adds a final
release when needed; **Export...** writes the macro back in the same format. The editor
drops duplicate turbo buttons and duplicate macro triggers during normalization and
reports a conflict when the same button is both a turbo binding and a macro trigger.

RetroAchievements hardcore mode suppresses turbo and macro output at runtime and shows a
warning; the bindings stay in the profile. Run-ahead, rewind, save-state hashes, and
frame determinism are unchanged when no turbo/macro bindings are configured, because the
engine then copies the live keyboard and gamepad state byte-for-byte. Run-ahead is
disabled while assist bindings exist, since speculative frames do not restore host
pulse/toggle/macro state.

`InputProfileStore` can load/save a standalone input JSON file, but the desktop shell
uses the embedded `AppSettings.Input` object. There is no separate `input.json` by
default.

### 3.1 Native gamepad backends

The Windows gamepad source is `WindowsGamepadSource`. It enumerates legacy
DirectInput 8/HID gamepads first (axes, POV hats, and triggers, with per-device trigger
rest calibration) and appends XInput slots as the fallback. XInput devices are filtered
out of the DirectInput list by name, so one physical pad is never exposed twice. The
first XInput device remains player 1 when no DirectInput pad is attached, so existing
profiles are unchanged.

- DirectInput 8 does not export `c_dfDIJoystick2`, so the source builds the
  DIDATAFORMAT in managed code with optional axes, POV hats, and buttons, then sets every
  axis to the -10000..10000 logical range.
- DirectInput uses background, non-exclusive cooperative level; the emulator does not
  take exclusive ownership of a pad.
- Devices are re-enumerated every ten seconds. Unplugged devices are released; a newly
  attached pad appears without restarting the emulator.
- The axis order is detected from the rest positions. Classic pads use X/Y for the left
  stick, Rx/Ry for the right stick, and Z/Rz for the triggers. PlayStation HID pads use
  Z/Rz for the right stick and Rx/Ry for the triggers; their buttons map Square/Cross/
  Circle/Triangle to West/South/East/North, Create/Options to Select/Start, and L3/R3 to
  the stick clicks. POV hat 0 maps to the D-pad.
- `--gamepad-probe` prints the active source, connected count, detected layout, and raw
  samples for controller diagnostics.

Linux uses `EvdevGamepadSource`; macOS uses `MacOsGamepadSource` (IOKit HID). The
eight-player binding profile is identical on every platform.

### 3.2 PBUS devices

`AppSettings.InputDevices` stores one device name per PBUS port. Missing, blank, or
unknown entries fall back to `Joypad`, so older settings files keep working. The
desktop shell applies the list through `AppSettings.ApplyInputDevices`; the connected
port count only grows to the highest non-joypad port, preserving the historical
single-pad packet for default configurations.

Selecting an active peripheral, or enabling ports 7-8, switches the packet to the Opera
daisy-chain layout. The legacy 16-byte 4DO layout remains active while every active port
is a joypad; a disabled port left at `None` does not force the chain. The CLI mirrors
the setting with `--input-device 1=mouse,3=lightgun` and can force either layout with
`--pbus-format legacy|opera`. Retail American Laser Games titles use
`1=joypad,2=lightgun`, keeping the pad on port 1 for menus and non-lightgun sections
and placing the Gamegun on port 2 where the game recognizes it. Demolition Man is the
exception: it starts as `1=joypad`, because it ignores the pad while a Gamegun is
attached during boot. Press **F1** or use **Quick Menu > Connect Gamegun** after the
game is running.

### 3.3 3DO M2 input profiles

`AppSettings.M2Input` stores an `M2InputConfig` object used by the 3DO M2 sibling core.
`Keyboard` maps normalized key names (for example `Return`, `Space`, `Z`) to actions
(`StickUp`, `StickDown`, `StickLeft`, `StickRight`, `A`-`F`, `Trigger`, `Start`, `Coin`,
`Service`, `Service2`, `Service3`, `AimUp`, `Reload`); `Gamepad` maps the physical
control names listed above to the same actions, so several keys or controls can drive
one action. `PadCount` (1-4) and the `MouseEnabled`, `StereoGlassesEnabled`,
`AnalogStickEnabled`, `SteeringWheelEnabled`, `LightGunEnabled`, `KeyboardEnabled`, and
`SplitterEnabled` flags are applied to the M2 control port when a session starts.
`DipSwitches` is an optional byte override; when omitted the board default DIP byte is
used.

**Emulation > 3DO M2 Input...** edits all of these settings and applies them to a
running session immediately (pod changes are applied on the emulation thread). Named
profiles are stored as the same JSON shape in `<data>/m2-input-profiles/<name>.json`,
with **Load**, **Save As**, two-click **Delete**, **Import...**, and **Export...**;
built-in presets cover Arcade Stick, Light Gun, Home Pad, Home 4-Pad Chain, Home Analog
Stick, Home Steering Wheel, Home Mouse + Glasses, Home Light Gun, and Home Keyboard +
Splitter. Profile names are normalized with `PortablePaths.NormalizeProfileName`.

---

## 4. Per-game fixes and filters

Resolution order in the desktop shell:

1. Explicit per-game `FixModeOverrides` entry.
2. If `AutoGameFixes` is true, `GameCompatibility.ForGameId(gameId)` (built-in per-game
   mapping).
3. `FixMode.None`.

For the CLI:

1. `--fix-mode 0xMASK`.
2. `--no-game-fixes`.
3. `GameCompatibility.ForGameId(gameId)`.
4. `FixMode.None`.

Filter resolution:

1. Per-game `FilterOverrides` entry.
2. Global `Filter`.

`GameId` is the lowercase MD5 of the first two 2048-byte sectors. The built-in per-game
fix mapping matches the first eight uppercase characters; see
[`Compatibility.md`](Compatibility.md) section 5 for the known titles.

Each game with a stored configuration has a user-editable JSON file at
`<data-directory>/game-configs/<GAMEID>.json`. The file is not embedded in the
executable. It uses camelCase JSON:

```json
{
  "schemaVersion": 1,
  "seedRevision": 1,
  "gameId": "5282889F",
  "title": "Super Street Fighter II Turbo",
  "recommended": {
    "celTiming": "FreeDoCompatible",
    "overscan": { "left": 16, "top": 8, "right": 16, "bottom": 8 }
  },
  "overrides": {
    "renderer": "Vulkan"
  }
}
```

- `seedRevision` and `seedRecommendationHash` record the bundled seed revision and hash
  of the recommendation last seeded. When a later release ships a higher `seedRevision`,
  startup updates `recommended` only if the current recommendation still matches the
  stored seed hash and merges newly seeded `overrides` fields into any currently unset
  override slots. Existing user-set override values, `profile`, `inputProfile`,
  `discPatchProfile`, and unknown fields are preserved; the override merge runs once per
  seed revision, so clearing an applied override later is not undone until a future
  revision ships. Older unmarked user files are left untouched unless they exactly match
  a known pre-release seed recommendation or the current seed recommendation, in which
  case that untouched copy is upgraded to the current revision and receives new seeded
  overrides once while preserving unknown fields and all user sections.
- `recommended` holds the built-in special-game recommendation (optional: `armTiming`,
  `celTiming`, `overscan`). Release bundles ship loose `game-configs/*.json` seed files
  for only the games that need special configuration; on startup 5DO copies any missing
  seed into the user settings folder without overwriting an existing file. Editing this
  section changes the automatic recommendation for that game, and removing it disables
  the bundled defaults for that game. It is applied only when **AutoGameFixes** is
  enabled and the game has no stored `profile`.
- `overrides` holds the per-game preferences saved by **Disc > Per-Game Settings...**,
  the CLI, and the Compatibility panel. These always win over recommendations and global
  settings. Per-Game Settings shows the exact JSON path and has an **Open config file**
  button; `5do settings game path --game <id>` prints the same path.
- `profile` holds an optional saved **Game profile** snapshot from
  **Settings > Emulation**. A profile overrides recommendations; explicit `overrides`
  still win.
- `inputProfile` holds an optional per-game controller binding profile saved with **Use
  for this game** in **Settings > Input Bindings...**.
- `discPatchProfile` holds the saved disc-patch record for the game (patch/output paths
  and verified image hashes) used by **Game Patches** and Game Data cleanup.

The per-game settings UI, Game profiles, CLI, per-game Input Bindings profiles, and disc
patch profiles write this file directly. Existing `settings.json` per-game dictionaries
(`GameProfiles`, `GameOverrides`, `InputProfiles`, `DiscPatchProfiles`, and the legacy
override maps) are migrated into `game-configs/<GAMEID>.json` when an older file is
loaded and are omitted from new `settings.json` writes; legacy partial overrides merge
with existing per-game overrides and legacy save-state companion files are never
overwritten.

Config files preserve unrecognized fields (such as seed `notes`, `titleMatches`, or
fields from a newer build). An unrelated global settings save does not rewrite a config
file whose loaded values are unchanged, so edits made in an external editor survive
until that game's settings change. A newer-schema config file is backed up as
`<GAMEID>.json.v<version>.bak` and left untouched instead of being downgraded. Duplicate
normalized game IDs prefer the canonical `<GAMEID>.json` filename, malformed files are
skipped and logged, and a per-game config write failure does not prevent `settings.json`
from being written. **Disc > Compatibility...** resolves its timing/overscan guidance from
the loaded file's `recommended` section (falling back to bundled defaults only when no
config file exists), and explicit overrides or a stored profile are reported as skipped
rather than overwritten.

`GameProfiles` stores a per-game snapshot keyed by game ID. `GetGameProfile` and
`SetGameProfile` normalize the key case-insensitively; `ApplyGameProfile(gameId)` copies
the snapshot into the live settings, and `CreateEffectiveForGame(gameId)` deep-copies the
override maps and returns a machine-creation snapshot without mutating live settings. The
snapshot covers every registered machine option (timing, region, memory capacity, clock,
random seed, Opera DIPIR/soft reset, CPU backend, fix mask), plus CD-DA, BIOS MD5, video filter,
high-resolution and true 2× modes, six PBUS devices, and NVRAM mode/version. Settings >
Emulation edits, saves, deletes, imports, and exports the current game's profile;
`run/trace --game-profile` applies the machine options headlessly. `RegionOverrides` pins
a disc to NTSC/PAL1/PAL2 and wins over the automatic/global region choice.

`GameOverrides` stores the per-game overrides used by **Disc > Per-Game Settings...**
and `settings game show|set|clear`: renderer, output resolution, filter, aspect/custom
aspect, overscan crop, vsync, audio device/volume, CD-DA volume/mute, PBUS devices,
active input devices, region, ARM/CLIO/CEL/CD timing, CD speed, CPU clock, memory
configuration, CPU backend, random seed, fix mode, high-resolution and true 2x modes,
deinterlace, Opera DIPIR/soft reset, SWI HLE, run-ahead, frame delay, VRR, audio playback
sync offset, NVRAM storage/version, and BIOS MD5. A missing field uses the global value,
stored game profile, or automatic recommendation; explicit overrides are applied after
the full `GameProfiles` snapshot and win over all of them. `CreateEffectiveForGame`
applies the override after the full `GameProfiles` snapshot, and clearing the last field
removes the map entry. For `random-seed`, `default` explicitly overrides a global seed
with the core's default seed; `0x...` selects a fixed seed, and clearing restores the
global value. For `fix-mode`, `automatic` clears the override, `0x0`/`None` explicitly
disables fixes for the game, and a bitmask of the defined FreeDO fix flags (or a
combination of them) is accepted. `bios` accepts a 32-character MD5 or `automatic`;
`active-input-devices` accepts `automatic` or `0-8`. For `audio-sync`, a positive value
delays host audio and a negative value advances it for that game only; clearing it restores
the global `AudioSyncMilliseconds` default. Settings schema 15 adds this map; older files
load with no overrides. Settings schema 16 adds `Input.DeviceProfiles`; older files load with an empty map and their
existing player bindings intact. Settings schema 17 adds `GdbStubEnabled` and
`GdbStubPort`; older files load with the stub disabled on port 1234.

When `AutoGameFixes` is true and the title has no stored `profile`, the
`recommended` section of `<data-directory>/game-configs/<GAMEID>.json` is applied by
`CreateEffectiveForGame` and `TryResolveManualCrop`. A fresh install receives the
bundled loose seed files from the release's `game-configs/` folder for the titles that
need special configuration: AutoBahn Tokio (`7DF1AD3E`, demo `634269C2`) gets
`Arm60Datasheet` + `OperaBusy` CEL timing, The Eye of Typhoon (`F172CAB6`, `52B81082`,
`11E49BBD`) gets an overscan crop of 4 native pixels left, 9 right, and 6 bottom, and
the Super Street Fighter II Turbo/X family (`07C32F10`, `5282889F`, `CE57F905`,
`DBB419FA`, `7340307E`) gets `FreeDoCompatible` CEL timing so the intro stays
synchronized with its audio, a `16,8,16,8` native-pixel overscan crop that hides the
320x240 frame's black borders around the 288x224 active image, and a seeded per-game
`audioSyncMilliseconds=250` override (positive values delay host audio playback by
250 ms). User overrides and saved profiles in the same file win and are always applied. `AutoGameFixes` defaults to
`true`; clearing **Settings > Emulation > Apply built-in per-game fixes and
configuration automatically** disables the automatic recommendation path without
discarding your saved overrides or profiles. Live settings are never mutated by the
automatic path. The complete built-in inventory of per-game timing, fix, input, and BIOS
overrides is in
[`Compatibility.md` §5.1](Compatibility.md#51-built-in-per-game-overrides).
`settings validate [path]` reports syntax and schema version; `settings migrate [path]`
normalizes a file and rewrites it at the current version.

`MachineOptionRegistry` is the single source of truth for machine options. It defines the
CLI flag, settings property, per-game profile property, default, range, validation, and
save-state coverage for every option. `settings options` prints the generated table, and
[`MachineOptions.md`](MachineOptions.md) is generated from the same registry. Invalid
values throw `MachineOptionValidationException` with the failing registry key; unknown
keys throw `UnknownMachineOptionException`.

The Settings dialog's **Emulation** page edits:

- `AutoGameFixes` checkbox.
- `HighResolution` checkbox: presentation-only 640x480 output (2x nearest upscale),
  enabled by default for new settings; it restarts the machine when changed but does not
  alter guest CEL/VRAM behavior.
- `TrueHighResolution` checkbox: the true 2× CEL path. It requires high-resolution
  mode and restarts the machine when changed. Native-width modes use four CEL planes and
  exact 2x bitmap/SPORT sampling; wide VDL modes use native coordinates with vertical line
  doubling. It is available for every title, with paired corpus/panel evidence; Jurassic
  Park Interactive, Family Feud, and Road Rash are the visual references.
- `Region` combo: NTSC, PAL1, or PAL2. PAL runs at 50 Hz with 288 visible lines and
  needs a PAL BIOS. **Choose PAL/NTSC automatically from the BIOS** is enabled by
  default and switches the running machine between frames when a newly resolved BIOS
  changes the video standard. **Region override** pins the current game to NTSC, PAL1,
  or PAL2 regardless of the automatic choice.
- **Pointer port** and **Pointer calibration**: choose all pointer devices or a single
  controller port, then scale and offset the host pointer in native pixels.
- **Output device** and **Buffer latency**: select an OpenAL device and a 20-500 ms
  target; changes recreate only the host audio output.
- **Audio sync** (-512..512 ms): shift host audio playback relative to video. Positive
  values delay audio by inserting silence; negative values advance it by dropping initial
  samples. The value applies when OpenAL output is created or reset without changing
  emulation speed or state. The same control is also available under **Settings > Audio**;
  both controls mirror each other, and **Disc > Per-Game Settings...** can override it for
  one title.
- `Profile` combo: Compatible, Accuracy, Performance, or Custom. Selecting a profile
  fills the timing controls; manually changing one of them saves `Custom`.
- `ArmTiming` combo: FreeDO-compatible N=4 or ARM60 datasheet N=2 (restarts the machine when changed).
- `ClioTimers` combo: FreeDO-compatible all-timer scan or Opera per-slot scheduler (restarts the machine when changed).
- `CelTiming` combo: FreeDO-compatible synchronous draw or Opera pixel/texel busy timing (restarts the machine when changed).
- `CdromTiming` combo: FreeDO-compatible immediate transfers or Opera cycle-based sector readiness (restarts the machine when changed).
- `CdSpeed` combo: unbounded or 1x-32x for the cycle-based model; 2x is the stock drive speed (restarts the machine when changed).
- `CpuClockMultiplier` field: 0.5..4.0 (restarts the machine when changed).
- `RandomSeed` field: blank for the FreeDO default, or a 32-bit hexadecimal value.
- `OperaDipir` checkbox: opt-in CLIO DIPIR latches and XBUS access aborts (restarts the machine).
- `OperaSoftReset` checkbox: opt-in Opera ARM/MADAM/DSP soft-reset path (restarts the machine).
- `SwiHle` checkbox: opt-in Portfolio OS fixed-point math SWI HLE (restarts the machine; per-game profiles can override it).
- Current game display and fix-mode override (`0x...` hex mask, blank = automatic).
- Per-game filter override (`Automatic` or an explicit filter).

**Disc > Per-Game Settings...** (and `settings game show|set|clear`) exposes these
emulation controls as optional per-game overrides, together with presentation, audio,
input-device, latency, and NVRAM controls. Any field left on **Use global** follows the
global setting, a stored profile snapshot, or a curated recommendation; an explicit
override wins over all three. Per-game changes are saved to
`game-configs/<GAMEID>.json` and apply the next time the disc opens. **Reset All** removes
every per-game override but keeps stored game profiles.

`CpuBackend` defaults to `Interpreter`. `Jit` is accepted on runtimes with dynamic code
support; it falls back to the interpreter for unsupported instructions or when dynamic code
is unavailable.

Changing high-resolution mode (including the true 2× mode), ARM timing, the CLIO timer
mode, the CEL timing mode, the CD-ROM timing mode, the CD-ROM speed, the ARM clock, the
random seed, Opera DIPIR, Opera soft reset, or the CPU backend recreates the machine and
reopens the current BIOS/disc; the state is not preserved. Save states record every registered machine option, and
loading a state written with another value reports a warning instead of rejecting it.

---

## 5. NVRAM

`NvramStore` manages a 32 KB image. The default is the historical shared image at
`<LocalApplicationData>/5DO/nvram.ram`; `NvramStorageMode` and `NvramVersion` select the
layout:

| Mode | Version | Path |
|---|---:|---|
| `Global` | 0 | `<root>/nvram.ram` (legacy) |
| `Global` | 1-9 | `<root>/nvram.<version>.ram` |
| `PerGame` | 0-9 | `<root>/nvram/per-game/<gameId>.<version>.ram` |

`<root>` is `NvramDirectory`, or the settings directory when empty. Per-game IDs are
the lowercase 4DO game ID (the MD5 of the first two sectors); unsafe characters are
replaced with `_`. Versions are independent images, so switching versions never
overwrites another version's data.

- A missing file produces `NvramImage.CreateFresh()`, which initializes the volume
  header and initial directory words.
- When a per-game image does not exist yet, loading falls back to the per-game version 0
  image, then the shared version, then the legacy `nvram.ram`. The next save writes the
  per-game file, so switching from shared to per-game preserves the existing data once.
- The machine writes NVRAM snapshots through `MarkChanged`; the host flushes at most
  once per 250 ms (`NvramStore.FlushInterval`) and forces a flush on pause/stop/dispose.
- Writes use a temporary file plus atomic replace.
- If the primary file is not exactly 32 KB, it is moved to `<name>.bad` and a fresh image
  is used. A corrupt primary image does not silently fall back to an older image.
- A save state also contains NVRAM; loading a state restores the state's NVRAM and the
  host later persists it through the normal path.

The CLI supports both explicit and layout-based NVRAM:

- `--nvram <path>` loads that file if it exists and writes it back after the run.
- `--nvram-mode global|per-game`, `--nvram-version 0-9`, and `--nvram-dir <path>`
  resolve the same layout as the desktop settings. These options cannot be combined
  with `--nvram`.
- `nvram path|list|export|import|reset` resolves, lists, backs up, restores, or clears
  images without running the machine.

**Settings > System > BIOS / NVRAM Manager...** lists the shared and per-game images with validation
state and game metadata, and adds per-image backup, import, reset, delete, and a
layout-preserving **Backup All...** action. Reset, delete, and import-overwrite require
a second click on the same button.

With `--state-in`, NVRAM comes from the state; a layout or explicit NVRAM path is still
written after the run when supplied.

---

## 6. Paths and library behavior

| Setting | Behavior |
|---|---|
| `BiosPath` | Primary BIOS fallback; used by **About** and optional startup auto-open. |
| `Bios2Path` | Optional BIOS2/Kanji font loaded with the primary BIOS. |
| `BiosFolder` | Folder scanned for automatic selection; required for auto BIOS. |
| `AutoBios` | Enables region/known-title selection when `BiosFolder` is set. |
| `BiosOverrides` | Per-game MD5 pins, assigned in the Settings window or **Settings > System > Assign BIOS to Current Game...**. |
| `DiscPath` | Last disc; used by optional startup auto-open. |
| `RecentDiscs` | Newest first, deduplicated case-insensitively, capped at 10. |
| `SaveDirectory` | Default `.../5DO/states`; root for per-game `SaveStateSlotManager` directories (`<GAMEID>/...`). |
| `ScreenshotDirectory` | Empty means Pictures; screenshots are named `<game>-<yyyyMMdd-HHmmss>-f<frame>.<ext>` with the configured `ScreenshotFormat` extension. |
| `CoverDirectory` | Optional folder for user-supplied cover art named after the disc files; local matches always take precedence over downloaded covers. |
| `UseOnlineCovers` | Enables the online cover catalog (default `true`). |
| `AutoDownloadCovers` | Downloads missing covers after a library scan (default `true`). |
| `CoverCatalogUrl` | Catalog or base URL; empty uses the 5DO asset server. |
| `CoverFuzzyMatching` | Enables Jaro-Winkler title matching (default `true`). |
| `CoverAnnotationStripping` | Ignores region/language/version tags before matching (default `true`). |
| `CoverFuzzyThreshold` | Fuzzy-match threshold, `0.70`–`0.95` (default `0.85`). |
| `CheatsDirectory` | Per-game cheat JSON folder; empty means `.../5DO/cheats`. |
| `PatchesDirectory` | Per-game in-memory patch folder; empty means `.../5DO/patches`. |
| `LibraryFolders` | Scanned recursively to depth 4 for `.iso`, `.bin`, `.cue`, `.chd`; edited in **Settings > Paths > Game folders** or **File > Add Game Folder...**. |
| `ShowDuplicateLibraryEntries` | When false (default), disc images that share a 3DO game ID are listed once. When true, every image file is listed. |
| `LibraryMetadataPath` | Optional offline metadata overlay; empty means `.../5DO/library-metadata.json`. |
| `DiscDatPath` | Optional Redump/No-Intro DAT for the library disc-health badge; empty asks on first verification. |
| `OdeRoot` | Folder exposed to ODE-aware homebrew as a virtual disc drive; empty disables the ODE API. The desktop edits it in **Settings > Paths > ODE virtual disc root**. |
| `IpcControlEnabled` | Hosts the local control socket. Endpoint and token live in `.../5DO/ipc/`; the endpoint has no network address and never opens a TCP port. See [Local IPC control](IpcControl.md). |
| `GdbStubEnabled`, `GdbStubPort` | Hosts the opt-in loopback ARM60 GDB stub on `127.0.0.1:<port>` while emulation runs; disabled by default. See [ARM60 GDB stub](GdbStub.md). |

**Physical optical drives.** **File > Boot Optical Drive...** lists attached CD/DVD
drives that currently contain media. A drive root can also be passed directly:
`5do run D:` or `5do info D:`. `PhysicalDiscSource` reads the host's cooked block
interface, so data discs present the same 2048-byte user-data sectors as an image file.
The drive is opened read-only with shared access and is never written. The drive's table
of contents is exposed through `ITrackedDiscSource`, so audio tracks are listed and
CD-DA plays through the 3DO player or a game. Red Book frames are read with
`IOCTL_CDROM_RAW_READ` (CDDA) on Windows and `CDROMREADAUDIO` on Linux; `disc verify`
reads every audio track the same way. A drive that rejects raw-audio reads logs a read
error and stops CD-DA playback instead of faulting emulation. Use a BIN/CUE or CHD image
when a drive does not support raw CDDA.

Windows media detection is performed through the optical device, not through
`DriveInfo.IsReady`: a 3DO disc uses a custom filesystem that Windows cannot mount, so the
drive commonly has no ready volume and may have no drive letter at all. The picker uses
a letter when one exists and falls back to `\\.\CdRomN` otherwise. Both forms are accepted
on the command line, for example `5do info \\.\CdRom0`. `5do doctor` reports the physical
optical drives it can read. Linux accepts `/dev/sr0` and similar block devices. macOS
physical drives are not validated.

Library entries are sorted by title then path. Cover art is matched by file name: a
sibling image with the same base name and an extension of `.png`, `.jpg`, `.jpeg`, or
`.webp` (for example `game.png` beside `game.chd`) takes precedence. If no sibling
exists, `CoverDirectory` is searched for `<disc base name>.<ext>`; the folder is set
under **Settings > Paths > Game covers**. Local sibling images and every local cover
folder match (exact and fuzzy) are checked before any downloaded online cover. Unknown
discs use the file name as the title and show `Unknown`; known discs use the embedded
4DO database metadata. Covers are decoded once per file at a bounded height on background
threads and shared by path, so the game list appears before cover art finishes loading
and duplicate discs in different library folders reuse the same bitmap.

Optional external metadata can be matched with `5do metadata lookup` and written into
`library-metadata.json`; the downloaded catalog is cached deterministically at
`<data>/metadata-cache.json` and is used when the source is unavailable. Manual media
paths live in the same record's `Media` list and are managed with `5do metadata media`.
See [Metadata.md](Metadata.md).

The optional online catalog is configured under **Settings > Covers**. 5DO downloads a
small `catalog.json` from `https://assets.purelogiccode.com/5do/v1`,
matches the catalog locally, and fetches only the WebP images it needs. Known discs use
a precomputed 4DO game-ID lookup; unknown discs fall back to exact, token, subtitle, and
Jaro-Winkler name matching. The default threshold is 0.85. **Download all covers** fetches
the optional bulk pack (about 27 MB) for offline use. The cache lives under
`<data-directory>/covers` — by default `%LOCALAPPDATA%\5DO\covers` on Windows, beside the
executable in portable mode, or inside the active `profiles/<name>/covers` directory for
a named profile. See [`CoverArt.md`](CoverArt.md) for the catalog schema, matching rules,
hosting, and takedown policy.

Discs are listed immediately from the folder enumeration. Cover lookup enumerates each
disc and cover directory once and indexes image base names, rather than probing every
cover extension for every disc; this keeps cold scans fast with large libraries. Game IDs
and sector counts are then computed in the background with bounded parallelism, and the
list updates as titles resolve. Results are cached in `<LocalApplicationData>/5DO/library-cache.json`; later
scans reuse the cache for files whose length and last-write time are unchanged. The
status bar reports metadata-scan progress.

A disc's **game ID** is the lowercase MD5 of its first two 2048-byte data sectors
(4,096 bytes), the identifier used by 4DO's `GameDatabase.xml`. It is content-based, so
renamed copies of the same disc, or GoodTools/Redump/No-Intro variants of one release,
share an ID. By default the library shows one entry per game ID and reports the total image
count (for example `653 games · 1,366 images`). Enable
**Settings > Paths > Show duplicate disc images** to list every file. When duplicates are
collapsed, a readable image with cover art is preferred. Audio-only CD-DA discs with no data
track use a stable table-of-contents-derived ID instead.

The **Library** view supports grid, list, and coverless list modes, search by title,
path, game ID, format, metadata, or private note, an icon-size slider,
All/Favorites/Playing/Completed/Abandoned/Played/Unplayed filters, and Title/Recently
played/Most played/Completion/Release year/Publisher sorts. The first page loads 30 games
and further batches of up to 100 load automatically as the active grid or list scrolls
near the bottom. The selected layout is stored as `LibraryViewMode` (`Grid`, `List`, or
`CoverlessList`) and restored on the next launch; **View > Grid Mode**,
**View > List Mode**, and **View > Coverless List Mode** switch and persist it
immediately. The coverless list omits cover thumbnails. Double-click or Enter boots the
selected disc. Star buttons toggle favorites.

The **Continue** shelf above the list shows the five most recently played games that have
a save state. Each button boots the game and loads its newest manual slot or the rolling
autosave in one action; a manual slot wins a tie against an equally new autosave.
**Game Details > Library > Completion** sets the completion state, and completed games
show their completion date. **Game Details > Notes** and **Game Metadata > Notes** edit a
private note for the game; the note also appears in the library tooltip and is matched by
library search.

User library data is stored in `<LocalApplicationData>/5DO/library-state.json`:

```json
{
  "Version": 3,
  "Games": {
    "id:F3AF1B13": {
      "Favorite": true,
      "PlaytimeSeconds": 4500,
      "LastPlayedUtc": "2026-11-01T15:00:00Z",
      "LaunchCount": 3,
      "CompletionStatus": "Completed",
      "CompletedAtUtc": "2026-11-02T20:15:00Z",
      "Notes": "Use the east entrance; the west door needs the blue key."
    }
  }
}
```

Records are keyed by `id:<4DO game ID>` when known and `path:<full path>` for unknown
discs. A path-keyed record migrates to the game-ID key when the disc becomes known.
Play time is measured only while emulation is running and is flushed every 60 seconds
and on pause/stop/close. `CompletionStatus` is `Unset`, `Playing`, `Completed`, or
`Abandoned`; an unknown value loads as `Unset` instead of discarding the record.
`CompletedAtUtc` is recorded when the game is marked completed and cleared when it moves
to another status. `Notes` is trimmed private user text (up to 4,000 characters) stored
separately from the offline metadata overlay; it stays local and is never sent to a
metadata provider. Clearing it removes the text without touching the game's favorites,
play time, collections, or completion state. Version 1 and 2 files upgrade in place and
keep their existing records.

The optional `<LocalApplicationData>/5DO/library-metadata.json` overlay (or the path in
`LibraryMetadataPath`) adds facts without a network provider:

```json
{
  "Version": 1,
  "Records": [
    {
      "GameId": "F3AF1B13",
      "Path": "",
      "Title": "Example Title",
      "Developer": "Example Developer",
      "Publisher": "Example Publisher",
      "ReleaseYear": "1995",
      "Genre": "Action",
      "Regions": "USA",
      "Players": 2,
      "Description": "Optional description."
    }
  ]
}
```

`GameId` and `Path` are both optional; the game ID is preferred when both match.
Non-empty overlay fields override the 4DO database and file name. The file is read on
library refresh and works fully offline.

---

## 7. Screenshots and save slots

Screenshots:

- Default directory: Pictures.
- Name: `<sanitized game name>-<yyyyMMdd-HHmmss>-f<frames:D6>.<ext>`, where `<ext>` is
  `png`, `jpg`, or `webp` from `ScreenshotFormat`.
- With `SaveNativeScreenshot`, a second
  `<name>-<stamp>-f<frames:D6>-native.<ext>` is written from the CPU assembler.
- The filtered screenshot comes from the OpenGL readback when available; otherwise the
  CPU frame is used.
- The sidecar also stores optional user `Tags` and `Notes`; the gallery edits both and
  saves them without touching the image.

Save slots:

- `SaveSlotCount` defaults to 10 per game and is clamped to 1..100 on load.
- Files: `<GAMEID>/slot-NN.tdos`, `<GAMEID>/slot-NN.json`, `<GAMEID>/slot-NN.png`
  (zero-based `NN`, normalized uppercase first eight game-ID characters). Saving or
  loading in one game never shares slots with another game.
- The state header is authoritative for game ID and frame count; the sidecar is
  metadata only and may be missing. It can also store an optional user `Name` and
  `Notes`; `SaveStateSlotManager.UpdateMetadata` updates them without rewriting the
  state.
- Scoped managers refuse a state whose header game ID differs from the manager's game.
  `SaveSlotQuery` remains the search/sort layer for the slot window and can filter legacy
  mixed lists; it never moves slot files.
- Legacy flat root slots and `autosave/slot-00.*` are migrated into the matching
  `<GAMEID>/` directory on startup using the header or sidecar game ID. Existing
  destination files are never overwritten.
- Writes are atomic; a failed load does not change the current slot index.
- See [`SaveStates.md`](SaveStates.md) for the format.

Autosave:

- Files: `<GAMEID>/autosave/slot-00.tdos`, `slot-00.json`, `slot-00.png`; one rolling
  copy per game.
- Written on pause, clean exit, and the interval (`AutoSaveIntervalSeconds`, 60..3600,
  default 300).
- `AutoResumeEnabled` restores the current game's autosave after the last disc reopens,
  but only when the state's disc game ID and effective BIOS MD5 match the current
  machine. A mismatch is refused with an actionable message and the machine is untouched.
- `AutoLoadLastManualSlot` (default false) loads the newest manual slot from the current
  game's directory when a disc opens. It skips hardcore, netplay, movie, and automated
  smoke runs, and suppresses the autosave restore for that open.
- RetroAchievements hardcore mode suppresses autosave writes and restores.
- Settings schema version 11 adds `AutoSaveEnabled`, `AutoSaveIntervalSeconds`, and
  `AutoResumeEnabled`; older files load with the defaults shown above.
- Settings schema version 19 adds `LibraryViewMode` (default `"Grid"`; legacy
  `LibraryGridView` `false` becomes `"List"`). Version 17 adds
  `GdbStubEnabled` and `GdbStubPort` (the opt-in loopback ARM60 GDB stub, default off and
  port 1234). Version 16 adds
  `Input.DeviceProfiles` (per-device gamepad mapping profiles). Version 15 adds
  `GameOverrides` (per-game presentation, input, and emulation overrides). Version 14 added
  `IpcControlEnabled` (default off). Version 13 added `OdeRoot`, and version 12 added
  the performance-overlay and audio time-stretch options.

**Manage Game Data...** (`UX-62`) measures the states, screenshots, recordings, cheats,
patch files/profile, cover, offline metadata, and library-state record for one game. The
same inventory is available from `5do library data --game <path>`; `5do library clean
--dry-run` lists orphan candidates and `--confirm` removes them. Deletion is scoped to
the configured save, screenshot, cheat, and cover folders and to records in the JSON
stores. Patch files, patched images, and local covers outside those folders are refused,
and the content-addressed cover cache is cleared only through **Settings >
Cover Art > Clear Cover Cache**.

---

## 8. Audio settings

| Setting | Effect |
|---|---|
| `AudioEnabled` | Opens OpenAL Soft at startup. If no device is present, the app logs/shows a waiting notice and starts playback when one appears; lost devices recover in place. |
| `Volume` | OpenAL gain, clamped 0..1. |
| `AudioTimeStretchEnabled` | Pitch-preserving live time stretch at 0.5x, 2x, and 4x. Recordings, hashes, and state stay raw. |
| `AudioTimeStretchMaxSpeed` | Highest fast-forward multiplier that is time-stretched (1..4). Higher speeds stay muted. |
| `CdAudioVolume` | CD-DA mix level, clamped 0..1. |
| `CdAudioMuted` | Removes CD-DA from the mix while playback continues. |
| `AutoSwapOnEject` | ODE-style automatic advance to the next playlist disc after a guest eject. |
| `Bloom` | CRT/Arcade CRT bloom only; 0 disables. |
| `FsrSharpness` | FSR RCAS sharpness; 0 soft, 1 maximum. |

The CLI matches the CD-DA controls with `run --cd-volume 0..1` and `--mute-cd`. The CD
save-state section records both values; a v3 state loads with the defaults.

The Settings > Audio page also has a **Play 440 Hz test tone** button. It opens a
separate short-lived OpenAL output, plays one second, and reports the OpenAL error if no
device is available.

See [`Audio.md`](Audio.md) for the full pipeline and diagnostics.

---

## 9. Environment variables

| Variable | Used by | Meaning |
|---|---|---|
| `FIVEDO_AUDIO_TAP` | OpenAL output (CLI `--audio openal`/desktop) | Path prefix for `<prefix>.wav` (exact queued PCM) and `<prefix>.csv` (per-buffer timing). |
| `FIVEDO_DATA_DIR` | Desktop/CLI | Override the data directory for settings, NVRAM, cheats, library state, and logs. Takes precedence over named profiles. |
| `FIVEDO_PROFILE` | Desktop/CLI | Select `<data-directory>/profiles/<name>/` as an isolated named configuration. |
| `FIVEDO_ALLOW_MULTIPLE` | Desktop | Set to `1` to skip the per-instance write lock (automation and test harnesses). |
| `FIVEDO_PORTABLE` | Desktop/CLI | Set to `1` to behave as if `portable.flag` is next to the executable. |
| `FIVEDO_LOG_DIR` | Desktop/CLI | Override the rolling log directory. |
| `ALSOFT_DRIVERS` | OpenAL Soft | Set to `null` to use OpenAL's null backend for headless tests. |
| `FIVEDO_BIOS` | Tests | Path to a 1 MB BIOS for real-BIOS tests. |
| `FIVEDO_FRAME_DUMP` | Tests | Directory for boot-frame PNGs. |
| `FIVEDO_GPU_TESTS` | Tests | Set to `1` to run the real WGL/ANGLE probe test. |
| `FIVEDO_AUDIO_TESTS` | Tests | Set to `1` to open a real OpenAL device. |
| `FIVEDO_VULKAN_TESTS` | Tests | Set to `1` to run the opt-in Vulkan renderer and window-probe integration tests. |
| `FIVEDO_BUG_REPORTS` | Desktop/CLI | Set to `0` to disable bug-report submissions. Automated smoke/probe runs disable them automatically. |
| `FIVEDO_GAMES` | `tools/release-soak.ps1` | Disc corpus root. |
| `FIVEDO_GL_PRESENT` | Desktop Windows OpenGL | `auto` (default), `wgl` (child-window WGL `SwapBuffers`), or `dxgi` (DXGI flip-model bridge when `WGL_NV_DX_interop` is available). |

The CLI does not read any of these except `FIVEDO_AUDIO_TAP` (through the OpenAL
backend) and `ALSOFT_DRIVERS` (through OpenAL Soft).

---

## 10. Precedence summary

```text
frontend launch arguments (--disc, --bios, --fullscreen/-fullscreen/-f, --library, --gl-backend)
  > CLI flags
  > per-game BIOS override (MD5)
  > known title BIOS requirement
  > region-based BIOS selection (when BiosFolder is set)
  > configured BiosPath/Bios2Path fallback
  > per-game fix/filter overrides (desktop)
  > explicit --fix-mode / --no-game-fixes (CLI)
  > automatic built-in per-game fixes
  > global settings
  > built-in defaults
```

For the desktop shell, changes made in **Settings** are applied when the dialog is
accepted; `settings.json` is written immediately. Changes to high-resolution mode (including
the true 2× mode) restart the machine. Changes to audio settings recreate the OpenAL output
if needed.
Changing `Renderer` recreates the active presenter without restarting emulation.
Changes to `OutputResolution`, filters, aspect, and vsync apply to the current renderer
without restarting the machine. `DisplayRefreshRate` applies immediately: a value above
60 re-presents the latest frame on a timer, and `0` follows the compositor's animation
frames. The 3DO only produces 60 fields per second (50 for PAL), so a higher rate lowers
presentation latency but does not add motion. Frame-skip changes apply immediately to the
running core loop. OSD enable/position/opacity/duration and the quick-menu toggle apply
immediately; notification lifetime changes affect new messages. `RunAheadFrames` and
`FrameDelayFrames` apply to the running `CoreRunner`; a positive run-ahead depth clears
rewind history and is refused while a deterministic movie is recording or playing. `Vrr`
recreates the renderer settings and presentation loop with the swap interval disabled.
`AudioSyncMilliseconds` recreates OpenAL output without resetting the machine. Per-game
profiles can override these four latency fields, and `GameOverrides` can override
`audio-sync` above the profile and global default. `GdbStubEnabled` and `GdbStubPort` start,
stop, or rebind the loopback ARM60 GDB stub while emulation is running; invalid ports are
rejected in the Settings dialog and persisted invalid values fall back to `1234`.

### Performance defaults

Fresh settings target 60 fps without lowering image quality:

- **OpenGL** presentation at **match-window** output resolution. The emulated frame stays
  at its native resolution and the GPU performs the final filtered upscale.
- **Sharp-bilinear** filtering (smooth at non-integer scale factors with far less CPU/GPU
  cost than xBR/HQx).
- **VSync** requested and **integer scaling** enabled.
- **Auto** frame skip. This is presentation-only and stays off when the core meets its
  deadline; if the host cannot present every frame, it drops presentation frames instead
  of slowing the game down.
- High-resolution presentation mode enabled by default for new settings. It is a 2x
  nearest upscale, not internal CEL rendering; disable it only if presentation is
  GPU-bound on the host.

If the machine is CPU-bound rather than presentation-bound, choose a faster filter
(`Nearest`), reduce `OutputResolution`, or run a Release build. Auto frame skip cannot make
the emulated CPU, CEL, or DSP faster; it only removes presentation work from the frame
budget.

---

## 11. Resetting configuration

To reset the desktop app to defaults:

1. Close the app.
2. Back up and delete `settings.json` (and optionally `game-configs/`, `nvram.ram`, and `states/`).
3. Start the app; it creates a fresh settings file, re-copies missing bundled seed files into `game-configs/`, and creates a fresh NVRAM image on first save.

Deleting `nvram.ram` resets the emulated console's saved settings/volume, not the
game's save data on the disc. Save states are independent files; deleting
`settings.json` does not delete them.

If the app fails to start because of settings, rename `settings.json` instead of
editing it; malformed JSON is silently replaced with defaults on the next load.
