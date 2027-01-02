# CLI Reference

`FiveDo.Cli` is the headless command-line interface. It is intended for automation,
CI, frame/state/audio capture, and debugging. The desktop app is documented in
[`UserGuide.md`](UserGuide.md).

- Executable name in published packages: `FiveDo.Cli` (`.exe` on Windows).
- Installed package command names: `/usr/bin/5do` is the **desktop app** and
  `/usr/bin/5do-cli` is this **CLI** (the `.deb`/`.rpm` install both). The command
  examples below use `5do` as shorthand for the CLI apphost; type `5do-cli` on an
  installed Linux package, or `./FiveDo.Cli` in a portable bundle.
- From source: `dotnet run --project src/FiveDo.Cli -- <command> ...`
- Version: `--version` or `-v`.
- Help: `--help`, `-h`, or `help`.
- Exit codes: `0` success, `1` handled error, `2` unknown command.
- The benchmark has additional exit codes: `3` performance gate failure, `4` baseline
  regression failure.

---

## 1. Argument rules

- Options are `--name value`. Boolean flags are bare (`--json`, `--realtime`,
  `--high-res`, `--true-2x`, `--opera-dipir`, `--opera-soft-reset`, `--swi-hle`,
  `--swi-comments`, `--prefetch`, `--no-game-fixes`).
- A flag followed by a non-`--` token consumes that token as its value. Put boolean
  flags last or before another `--option` to avoid ambiguity.
- The first non-option token is the positional path for `run`, `trace`, `info`,
  `disc convert`, `disc dump`, `disc tracks`, `disc playlist`, `bios info`, `audio analyze`, `state inspect`,
  `settings validate|migrate`, and `disasm` (disc or file, depending on the command). `fs` uses fixed positional
  subcommand/path positions.
- Integer options accept decimal and, where noted, `0x` hexadecimal. Some address
  options (`--watch-start`, `--watch-end`, `--stop-pc`, `--stop-cd`,
  `--dump-ram-offset`, `--base`) are parsed as **hexadecimal even without `0x`**.
- Paths may be absolute or relative to the current directory. Output directories are
  created when the command writes files.
- `--portable` stores the default settings/NVRAM/cheat/log directory beside the
  executable. `FIVEDO_DATA_DIR` overrides the data directory even when `--portable` is
  not used. `--config-profile <name>` selects `<data-directory>/profiles/<name>/` for
  an isolated named configuration; `FIVEDO_PROFILE` is the environment equivalent.
- `--locale <code>` selects the CLI UI language (`de`, `en`, `es`, `fr`, `it`, `ja`,
  `ko`, `pt-br`, or `zh`); `--list-locales` prints the embedded catalogs.
  Machine-readable JSON remains English. See [`Localization.md`](Localization.md).
- A disc argument may be a host optical-drive root (`D:`, `D:\`, `\\.\D:`, or
  `/dev/sr0`) instead of an image file. Data discs boot through the cooked block
  interface, and the drive's table of contents exposes data and CD-DA tracks; raw audio
  frames use the host's CDDA request. See
  [`Configuration.md`](Configuration.md) §6.
- `--json` is accepted by commands that have structured output. It is ignored by
  `trace` and `disasm`, which are text-only.
- On startup, an interactive CLI run without `--json` checks GitHub's public release feed
  and offers to open the download page when a newer release exists. Use
  `--no-update-check` or `FIVEDO_UPDATE_CHECK=0` to skip it; `5do update` checks on
  demand.
- JSON field casing is mixed by design: most command results are camelCase
  (`run`, `info`, `bios`, `audio`, `bench`, `selftest`, `fs`); `state inspect` and
  `state slots` preserve PascalCase property names for historical compatibility.
- Errors with `--json` produce `{ "ok": false, "error": "..." }` and exit 1.
  Unknown commands produce the same shape (or a plain stderr line) and exit 2.

---

## 2. Command summary

| Command | Purpose |
|---|---|
| `run [disc] [--cel-profile]` | Boot a BIOS/disc or load a state, run frames, capture output. `--cel-profile` adds aggregate CEL rasterizer counters and timing to the text/JSON result. |
| `m2 info\|verify\|run <romzip>` | Inspect, validate, or run the pure C# 3DO M2 sibling core with a MAME ROM ZIP and optional disc; saves state/frame/NVRAM. |
| `trace [disc]` | Run with a diagnostic instruction ring and stop conditions. |
| `info <disc>` | Disc geometry, volume header, game ID, database metadata, fixes. |
| `gamedb stats [folder]` | Embedded game-database count and, with a folder, image/unique/match coverage. |
| `gamedb scan <folder> --out <file>` | Derive XML records from disc IDs and filenames. |
| `gamedb export --out <file>` | Export the embedded database. |
| `gamedb merge <file> --out <file>` | Merge a fragment into the embedded database for review. |
| `disc patch <iso\|bin\|img\|chd> --patch <ips\|bps\|xdelta3> --out <iso\|bin\|img\|chd> [--chd-parent <parent>]` | Apply a user-supplied patch to a new image; verifies BPS CRC-32, xdelta3 Adler-32/application hashes, and optional SHA-256 values. A CHD source is patched through its extracted 2048-byte data track. |
| `disc patch inspect <patch> [--source <iso\|bin\|img\|chd>] [--chd-parent <parent>]` | Read patch format, sizes, CRCs/SHA-256, secondary compressor, and window count without applying it. |
| `patch list --game <gameId\|disc>` | List resolved in-memory patch entries, origin, order, file hash, and the stable patch-set hash. |
| `patch import <patch> --game <gameId\|disc>` | Import an IPS/BPS/xdelta3 file into the game patch document and optionally enable it. |
| `patch enable\|disable\|remove <id> --game <gameId\|disc>` | Toggle or remove a patch entry. |
| `patch verify --game <gameId\|disc> [--source <image>]` | Verify patch files and, when a source is supplied, apply the set in memory and report the target hash. |
| `patch scan [dir] [--import]` | Detect IPS/BPS/xdelta3 files and optionally import them. |
| `disc convert <disc> --out <path> [--format iso\|bin\|cue\|chd]` | Convert a data-only image and verify the game ID. |
| `disc audio <disc> --track N --out path.wav` | Extract a CD-DA track to WAV (images or a physical drive). |
| `disc dump <disc>` | Write raw 2048-byte sectors. |
| `disc tracks <disc>` | List the CUE/CHD/CDI/NRG/MDS/CCD/ZIP/7z track table (data and audio), or one data track for ISO/BIN. |
| `disc playlist <m3u>` | List multi-disc playlist entries and the selected disc. |
| `disc verify <disc> [--json] [--max-errors N] [--dat <path>]` | Read every native sector, report the first LBA errors, verified count, bytes, and content hash; with `--dat`, match the native track hashes against a Redump/No-Intro DAT. Exits 1 on a read error or DAT mismatch. |
| `library list [--folder <dir>] [--compat] [--scan-cache <path>] [--json]` | List every library game with its format and game ID; `--compat` adds the embedded compatibility category and grade. |
| `library verify [--folder <dir>] [--dat <path>] [--cache <path>] [--json]` | Verify every disc in a library folder (or the configured library folders) and update the desktop known-dump cache. Exits 1 on a read error. |
| `library completion [--folder <dir>] [--status <all\|unset\|playing\|completed\|abandoned>] [--game <path> --set <status>] [--state <path>] [--json]` | List or set per-game completion state in `library-state.json`. |
| `library note --game <path> [--set <note>\|--clear] [--state <path>] [--folder <dir> [--query <text>] [--all]] [--scan-cache <path>] [--json]` | Show, set, clear, list, or search private per-game notes in `library-state.json`. |
| `library data --game <path> [--save <dir>] [--screenshots <dir>] [--cheats <dir>] [--covers <dir>] [--metadata <path>] [--state <path>] [--json]` | Show save-state, screenshot, recording, cheat, patch, cover, and metadata usage for one game. |
| `library clean [--folder <dir>] [--dry-run\|--confirm] [--scan-cache <path>] [--save <dir>] [--screenshots <dir>] [--cheats <dir>] [--covers <dir>] [--metadata <path>] [--state <path>] [--json]` | Preview or remove data that no longer belongs to a library game. |
| `fs list <disc>` | List the 3DO file tree (ISO, BIN, CUE, CHD, CDI, NRG, MDS, CCD, ZIP, or 7z). |
| `fs extract <disc>` | Extract files from a 3DO disc image (ISO, BIN, CUE, CHD, CDI, NRG, MDS, CCD, ZIP, or 7z). |
| `bios info <path>` | BIOS size, MD5, region, Kanji, Anvil, and RSA-patch detection. |
| `bios list\|scan <folder>` | Scan and validate a BIOS folder. |
| `bios discover [--folder <dir>] [--recursive] [--json]` | Search the default BIOS folders (`FIVEDO_BIOS_DIR`, `<data>/bios`, `bios` next to the executable, `~/BIOS`, `<Documents>/BIOS`) and report the best primary image. |
| `bios select <disc> --folder <dir>` | Choose a region-appropriate BIOS for a disc; `--allow-unsigned-discs` prefers No-RSA images. |
| `nvram path [disc]` | Resolve the shared or per-game NVRAM image. |
| `nvram list` | List global and per-game NVRAM images. |
| `nvram export\|import\|reset` | Back up, restore, or clear an NVRAM image. |
| `settings validate\|migrate` | Check or normalize a `settings.json` file. |
| `settings game show\|set\|clear\|path` | Show, set, or clear per-game presentation, input, and emulation overrides, or print the game's editable JSON configuration path. |
| `settings profiles` | List named configuration profiles under the data directory. |
| `settings options` | Print the validated machine-option registry as Markdown, text, or JSON. |
| `cheat list\|add\|enable\|disable\|remove\|import\|export\|search` | Manage per-game RAM cheat files and search guest RAM for write codes. |
| `memory read\|search` | Show or search captured DRAM/VRAM from a save state. |
| `movie info\|record\|play\|verify\|branch\|timeline` | Inspect, record, replay, verify, branch, or edit `.5domovie` TAS movies and their input timeline. |
| `metadata lookup <title>` | Match and cache an external library-metadata catalog. |
| `metadata media <disc>` | Add, remove, or list manual media attachments. |
| `audio devices [--json]` | List OpenAL playback devices. |
| `diagnostics bundle [--out path]` | Write a privacy-scrubbed support zip. Options: `--state`, `--frame`, `--hardware`, `--m2-report`, `--m2-state`, `--movie`, `--settings`, `--logs`, `--notes`, `--json`. |
| `doctor [--json] [--strict] [--folder <dir>] [--recursive]` | Read-only host report: OS/session, data-folder write access, disk space, OpenGL/Vulkan/OpenAL loading, evdev and optical devices, settings access, and BIOS discovery. `--strict` exits 1 on a warning. |
| `state diff <a> <b> [--json]` | Compare two states section by section (presence, version, length, hash, first difference). |
| `audio analyze <wav>` | WAV format, peak, RMS, clipping, silence, DC offset. |
| `state inspect <path>` | Save-state header and section table (full CRC validation, including Brotli sections). |
| `state slots <dir> [--game <id>]` | List per-game numbered save slots and metadata. |
| `state import-4do <file>` | Import a 4DO `.4dosav` into a native `.tdos` state. |
| `state export-4do <state>` | Export a native `.tdos` state as a 4DO `.4dosav`. |
| `disasm <file>` | Disassemble raw little-endian ARM words. |
| `bench` | Synthetic-ROM frame benchmark (or real content with options); `--profile` selects the timing bundle. |
| `selftest` | Determinism and state roundtrip checks for every named timing profile. |
| `update` | Check GitHub, download and verify the platform bundle, or stage an automatic update. |
| `ffmpeg` | Install or inspect the pinned FFmpeg used for MP4 recording. |
| `netplay host\|join` | Run a direct-IP two-player session over TCP control and UDP input. |
| `ipc <command>` | Query or control a running desktop session through the local control socket. |
| `--version`, `--help` | Identity/help. |

---

## 3. `run`

### Synopsis

```text
5do run [disc] --bios <path> [--bios2 <path>] [options]
5do run [disc] --bios-auto <folder> [--bios2 <path>] [options]
5do run [disc] --state-in <path> [options]
```

`--bios` or `--bios-auto` is required unless `--state-in` supplies the ROM/RAM state.
A disc is optional for a BIOS-only boot. `--bios-auto` scans the folder, computes the
game ID/region, and selects a primary BIOS plus an optional Kanji/BIOS2 image; explicit
`--bios2` overrides the selected secondary. `--bios` and `--bios-auto` are mutually
exclusive. `--state-in` restores ROM, RAM, NVRAM, device state, and the current VDL
frame. `--allow-unsigned-discs` disables the BIOS media RSA check in memory for unsigned,
homebrew, and arcade discs; it is independent of `--bios`/`--bios-auto` and never modifies
the BIOS file.

### Order of operations

1. Open the disc (if any) and compute its game ID.
2. Resolve the fix mode: explicit `--fix-mode`, else `--no-game-fixes`, else the
   built-in per-game mapping for the game ID.
3. Apply `--profile` (if any), then create the machine with `--high-res`,
   `--deinterlace`, `--arm-timing`, `--clio-timers`, `--cel-timing`, `--cd-timing`,
   `--cd-speed`, `--memory`, `--cpu-clock`, `--random-seed`, `--opera-dipir`,
   `--opera-soft-reset`, `--swi-hle`, `--cpu-backend`, and the resolved fix mode.
   Explicit options override the profile.
4. Resolve `--bios`/`--bios-auto` and load BIOS1/BIOS2 (unless `--state-in`).
5. Create the audio backend and insert the disc.
6. Reset the machine.
7. Load NVRAM unless `--state-in`: the explicit `--nvram` file, or the image resolved
   by `--nvram-mode`/`--nvram-version`/`--nvram-dir` (with shared-image migration
   fallbacks). With no NVRAM option, a fresh image is used.
8. Load the input script, validate `--script-base`, and set up `--autopilot`.
9. Install trace writers/watchpoints/KPRINT hooks.
10. Load `--state-in` (and offset the script if `--script-base state`).
11. Apply `--poke` patches.
12. Load `--cheat`/`--cheat-auto` and/or add `--cheat-code`, then attach the per-frame
    cheat hook.
13. When `--gdb` is set, listen on loopback and wait for `gdb-multiarch` to connect before
    running frames.
14. Run frames (paced with `--realtime`; `--gdb` enables real-time pacing and an
    unbounded default frame count when `--frames` is omitted).
14. Write RAM/DSP dumps, dispose traces, write `--frame-out`, write `--state-out`.
15. Emit the result and, when an explicit or layout NVRAM path was resolved, save NVRAM.

### Emulation options

| Option | Default | Meaning |
|---|---:|---|
| `--bios <path>` | none | BIOS1 path (exactly 1 MB). Required unless `--bios-auto` or `--state-in`. |
| `--bios2 <path>` | none | Optional BIOS2/Kanji font path. Requires `--bios` or `--bios-auto`. |
| `--bios-auto <folder>` | none | Scan a folder and select a region-appropriate BIOS for the disc. |
| `--allow-unsigned-discs` | off | Patch the media RSA check in memory so unsigned, homebrew, and arcade discs can boot. A known No-RSA BIOS is preferred by `--bios-auto`; otherwise a compatible retail 1 MB BIOS is patched with the documented two-site bypass. The BIOS file is not modified. The effective ROM hash is reported as `biosMd5` and `biosRsaPatched`. |
| `--frames N` | 600 | Number of frames to run. Decimal or `0x`. |
| `--state-in <path>` | none | Load a `.tdos` state instead of booting. |
| `--state-out <path>` | none | Save a `.tdos` state after the run. |
| `--nvram <path>` | none | Load a 32 KB NVRAM image before the run and save it after. Missing file means a fresh image. Cannot be combined with the layout options below. |
| `--nvram-mode global\|per-game` | `global` when a layout option is used | Resolve the shared or per-game NVRAM image. Per-game mode needs a disc for its game ID. |
| `--nvram-version 0-9` | `0` | Independent NVRAM version slot. |
| `--nvram-dir <path>` | settings directory | Root directory for the resolved NVRAM layout. |
| `--high-res` | off | Enable the opt-in 640x480 presentation mode. The guest machine stays native; the frame is a 2x nearest upscale for 320-wide modes. |
| `--true-2x` | off | Enable the opt-in true 2× CEL path. Implies `--high-res`; arbitrary CELs render independent 480-line fields and packed/scaled 2D CELs expand to 2x2 blocks. Native-width bitmap/SPORT content is an exact 2x view; wide VDL modes use native coordinates and vertical line doubling. It is available for every title, with paired corpus/panel evidence; Jurassic Park Interactive, Family Feud, and Road Rash are the visual references. |
| `--cel-profile` | off | Collect aggregate CEL rasterizer data: lists, commands, packed/literal/LR/arbitrary counts, pixels, texels, elapsed milliseconds, and the slowest command. Adds a `celProfile` object to `--json` and a `cel profile` line to text output. It is a measurement option; frame hashes are unchanged. |
| `--deinterlace auto\|bob\|weave\|blend` | `bob` | Presentation-side field handling. `auto` detects 480i fields and weaves them; `bob` keeps each 240-line field (reference-compatible hashes); `weave` always doubles to 480 lines; `blend` averages two fields into one frame. |
| `--game-profile <json>` | none | Load a per-game profile as the timing/region baseline before explicit flags. |
| `--region auto\|ntsc\|pal1\|pal2` | `auto` | Video region. `auto` chooses PAL1 when the selected BIOS is a PAL image, otherwise NTSC; `pal2` is the 384-wide PAL mode. |
| `--profile compatible\|accuracy\|performance\|custom` | `compatible` | Timing profile. `accuracy` enables ARM60 N=2, Opera CLIO/CEL/CD timing, and the stock 2x drive; `performance` uses a 1.5x CPU clock with FreeDO timing; `custom` keeps the individual options. Explicit timing options override the profile. |
| `--arm-timing freedo\|arm60` | `freedo` | ARM60 N-cycle class. `freedo` keeps the FreeDO-compatible N=4 baseline; `arm60` uses the ARM60 datasheet/SDK N=2 timing from Opera. |
| `--clio-timers freedo\|opera` | `freedo` | CLIO timer scan model. `freedo` services all sixteen timers per 25 MHz/64 event; `opera` walks one slot per four M25M ticks with the `0x220` slack gap and an explicit cascade carry. |
| `--cel-timing freedo\|opera` | `freedo` | MADAM CEL timing model. `freedo` draws synchronously and returns the FSM to idle; `opera` defers the draw to the next CPU tick and keeps the status register busy until the pixel/texel deadline (nine million pixels per second plus 64 setup cycles per list entry). |
| `--cd-timing freedo\|opera` | `freedo` | CD-ROM data-sector timing. `freedo` transfers each sector immediately; `opera` schedules each 2048-byte sector at the configured speed, clears the data/status poll bits while waiting, publishes status after the transfer drains, and raises the XBUS CD FIQ when ready. |
| `--cd-speed unbounded\|1x\|2x\|4x\|8x\|16x\|24x\|32x` | `2x` | Effective read speed for the `opera` timing model. `unbounded` publishes sectors immediately; `1x` is the slowest and `32x` the fastest. The option has no effect with `--cd-timing freedo`. |
| `--memory 21\|22\|41\|42\|81\|82\|E2\|F1` | `21` | DRAM/VRAM capacity. Codes are two hexadecimal nibbles (DRAM MB, then VRAM MB); `4/2` and `4MB/2MB` are also accepted. `21` is the stock 2 MB DRAM / 1 MB VRAM layout. Expanded layouts move the VRAM base above DRAM and report the capacity through MADAM RED SYSBITS. Recorded in save states. |
| `--input-device 1=joypad,2=mouse,...` | all joypads | PBUS device on each of the eight ports. Devices: `joypad`, `flightstick`, `mouse`, `lightgun`, `arcade-lightgun`, `orbatak-trackball`, `none`. Selecting a peripheral or a port above six switches the packet to the Opera chain format; the legacy 4DO packet is kept while ports 1-6 are all joypads. |
| `--active-devices 0-8` | automatic | Maximum polled PBUS devices. `0` reports an empty chain; `8` allows every port. Omit it to keep 5DO's automatic behavior (one joypad, growing to the highest configured peripheral port). |
| `--pbus-format legacy\|opera` | automatic | Force the PBUS packet layout. `opera` emits the 3DO daisy-chain records and is useful for differential tests; the chain is selected automatically when a peripheral is present or ports 7-8 are active. |
| `--cpu-clock 0.5x-4x\|6.25-50MHz` | 1x (12.5 MHz) | ARM clock multiplier or absolute MHz. Values outside 0.5x-4x (6.25-50 MHz) fail. |
| `--random-seed default\|random\|SEED` | `default` | Initial DSP PRNG seed. `default` keeps `0xa5a5a5a5`, `random` picks a fresh 32-bit value, and a decimal or `0x` value fixes the seed. |
| `--opera-dipir` | off | Enable CLIO DIPIR latches and XBUS access aborts. Recorded in save states; a per-game profile can also enable it. |
| `--opera-soft-reset` | off | Use Opera's ARM/MADAM/DSP reset path for CLIO CSTAT soft resets. Recorded in save states. |
| `--swi-hle` | off | Handle Opera's 14 Portfolio OS fixed-point math SWIs (`0x50000`-`0x50012`) on the host. Opt-in performance mode; it skips the guest handler's cycles and register clobbers, so some titles change behavior. Recorded in save states and per-game profiles. |
| `--swi-comments` | off | Collect a per-comment SWI histogram and include it as `swiComments` in `--json`. Use it to discover which math SWIs a title calls. Diagnostic only. |
| `--cpu-backend interpreter\|jit` | `interpreter` | Guest ARM60 backend. `jit` compiles hot blocks and falls back safely when dynamic code or a supported block is unavailable. |
| `--prefetch` | off | Enable the bounded disc read-ahead cache for uncompressed images (32 sectors ahead, 128-sector capacity). CHD images use CHDSharp's built-in hunk read-ahead instead. |
| `--playlist <m3u>` | none | Open the first entry of an M3U/M3U8 playlist. Cannot be combined with a positional disc. A positional `.m3u`/`.m3u8` is also detected. |
| `--swap-at N` | none | With `--swap-disc`, replace the disc at emulated frame N without resetting the machine. |
| `--swap-disc <path>` | none | Disc opened at `--swap-at`; the reported disc hash updates after the swap. |
| `--ode-root <dir>` | none | Enable the Opera ODE virtual-disc guest API with `<dir>` as the root. The guest browses `.iso`/`.cue` files and subdirectories through CD commands `0x93`, `0xC0`-`0xC5`, `0xD1`, `0xE0`-`0xE8`, and `0xF0`; file paths are sandboxed to this tree. A `0xC5` playlist launch opens the selected image and cold-resets the machine. Once the guest issues an ODE command, save states are unavailable until the root is reset. |
| `--fix-mode 0xMASK` | database | Explicit `FixMode` bits. Accepts hex with or without `0x`. Overrides `--no-game-fixes`. |
| `--no-game-fixes` | off | Disable automatic built-in per-game fixes. |
| `--poke ADDR=HEX[;...]` | none | Patch RAM bytes after state load. Address decimal or `0x`; bytes hex with optional spaces/commas. |
| `--cheat <path>` | none | Load a cheat document and apply its enabled entries every frame. The file must exist. |
| `--cheat-code <code>` | none | Add a one-off enabled cheat. Can be combined with `--cheat` or `--cheat-auto`. |
| `--cheat-auto` | off | Load `<gameId>.json` (or `global.json`) from `--cheats-dir`. A missing file is an empty set. |
| `--cheats-dir <path>` | default cheat directory | Directory used by `--cheat-auto`. Requires `--cheat-auto`. |
| `--patch <file>` | none | Apply an ad-hoc IPS/BPS/xdelta3 file in memory at boot. Repeatable; applied after enabled document entries. |
| `--patch-dir <path>` | default patch directory | Directory that owns `patches/<gameId>.json` and imported patch files. |
| `--no-game-patches` | off | Skip the resolved per-game patch document; explicit `--patch` files still apply. |
| `--movie-record <path>` | none | Record one PBUS packet per frame to a `.5domovie` file. Cannot be combined with `--movie-play`. |
| `--movie-play <path>` | none | Play a movie. The embedded state is loaded unless `--state-in` is supplied. Cannot be combined with `--input-script` or `--autopilot`. |
| `--movie-verify` | off | With `--movie-play`, replay every frame and compare the recorded frame/PC/state evidence. Exit code 2 on mismatch. |
| `--movie-no-state` | off | With `--movie-record`, omit the starting save state. |
| `--realtime` | off | Pace the run against the audio clock instead of running as fast as possible. |
| `--gdb <port>` | none | Start the loopback-only ARM60 GDB stub on port `0-65535` (`0` picks an ephemeral port) and wait for the first `gdb-multiarch` connection before running frames. Implies real-time pacing; an omitted `--frames` becomes unbounded. See [ARM60 GDB stub](GdbStub.md). |

### Audio options

| Option | Default | Meaning |
|---|---|---|
| `--audio null|wav|openal` | `null` | Audio backend. `null` still executes the DSP but discards samples. |
| `--wav-out <path>` | `audio.wav` | WAV destination for `--audio wav`. |
| `--volume 0..1` | 1.0 | OpenAL gain. Invalid values fail. |
| `--audio-device <name>` | default | OpenAL playback device; use `audio devices` to list names. |
| `--audio-buffer 20..500` | 100 | Target OpenAL buffer latency in milliseconds. |
| `--audio-sync -512..512` | 0 | Host audio/video offset in milliseconds. Positive delays audio; negative advances it. |
| `--audio-swap` | off | Swap left/right on the live `openal` output. The audio hash and WAV captures keep the emulated channel order. |
| `--record-gif <path>` | off | Record emulated frames as an animated GIF. |
| `--record-fps 1..60` | 30 | GIF capture rate (legacy alias of `--record-gif-fps`). The effective rate is clamped to 50 fps. |
| `--record-gif-fps 1..60` | 30 | GIF capture rate; the effective rate is clamped to the 50 fps GIF animation limit. |
| `--record-mp4 <path>` | off | Record the presented frames and DSP/CD audio as H.264/AAC MP4. |
| `--record-backend ffmpeg|gpu` | `ffmpeg` | MP4 capture/encode backend. `ffmpeg` (alias `cpu`) assembles CPU BGRA frames and pipes them to FFmpeg; `gpu` renders on a Windows Direct3D 11 offscreen texture and submits GPU surface samples to a Media Foundation hardware H.264 encoder (NVENC/QSV/AMF), falling back to FFmpeg when unavailable. |
| `--record-quality low|medium|high` | `medium` | MP4 quality preset used when the bitrate is automatic (libx264 CRF 30/23/18; Media Foundation GPU path 2/4/8 Mb/s average bitrate; FFmpeg hardware encoders use the nearest equivalent). |
| `--record-codec auto|libx264|nvenc|qsv|amf|videotoolbox|mpeg4` | `auto` | MP4 encoder. `auto` prefers libx264, then a hardware H.264 encoder, then MPEG-4. A requested encoder that the installed FFmpeg lacks fails before the run with a typed error. |
| `--record-bitrate <kbps>` | 0 | MP4 average video bitrate in kb/s. 0 uses the quality preset. Range 0-100000. |
| `--record-resolution native|480p|720p|1080p` | `native` | MP4 output size. Fixed sizes are 640x480, 960x720, and 1440x1080 (4:3). |
| `--record-mp4-fps 0..60` | 0 | MP4 capture rate. 0 records every presented frame at the emulated field rate; lower values decimate frames after presentation. |
| `--record-frames N` | 0 | Stop GIF/MP4 capture after N captured frames (0 = unlimited). |
| `--cd-volume 0..1` | 0.8 | CD-DA mix level. Invalid values fail. |
| `--mute-cd` | off | Keep CD-DA playback running but remove it from the mixed output. |

`--audio wav` writes 44.1 kHz, 16-bit stereo PCM and reports capture statistics.
`--audio openal` opens the default OpenAL Soft device; if no device is available it
logs/tracks a waiting notice and starts when an endpoint appears. While running it follows
OS default endpoint changes, retries `--audio-device` with fallback to the default when
the configured device is absent, and reopens a lost device without resetting emulation.
`--realtime` only affects pacing, not the backend.
`--gdb 1234` holds the ARM60 at its initial PC until `gdb-multiarch` connects. The ARM60
is big-endian; use `set architecture arm` and `set endian big` before `target remote
127.0.0.1:1234`. The stub exposes registers, CPU-visible memory, execution breakpoints,
single-step, and continue; see [ARM60 GDB stub](GdbStub.md) for the full workflow.
`--record-mp4` requires FFmpeg on `PATH`, `FIVEDO_FFMPEG`, or beside the apphost for the
final AAC mux and the universal CPU path. Use `5do ffmpeg install` to download the pinned,
verified build. On the `ffmpeg` backend, encoder selection reads FFmpeg's `-encoders`
capability list before the first frame; an explicit `--record-codec` that is unavailable
fails before the run with a typed error. On the `gpu` backend (Windows only), the
Direct3D 11 offscreen output is submitted to a Media Foundation hardware H.264 encoder
MFT (NVENC/QSV/AMF matching the active adapter); explicit `libx264`, `mpeg4`, or
`videotoolbox` codecs, missing MFTs, or a vendor mismatch fall back to FFmpeg and print a
`mp4:` notice with the reason. `--record-bitrate` sets an average bitrate; on the GPU
backend the Low/Medium/High preset maps to 2/4/8 Mb/s when the bitrate is 0. Audio is AAC
at 192 kb/s. `--record-resolution` scales/renders to the requested size, and
`--record-mp4-fps` decimates frames while keeping emulation and audio at full speed.
Pause compresses the gap, and fast-forward/rewind are not captured. Text output adds
`mp4 backend:` and `mp4 stats:` lines (dropped frames, max queue depth, submit/encode
average and max milliseconds); `--json` reports the same fields. A failed MP4 finalize
sets `ok` to `false`, adds an `mp4:` warning, omits `mp4Path`/`mp4Frames`, and exits with
code 2; a missing FFmpeg is reported as an expected user error before the run starts.

### Input and automation options

| Option | Default | Meaning |
|---|---|---|
| `--input-script <path>` | none | Frame-stamped controller script. |
| `--input-lua <path>` | none | Sandboxed Lua input script that emits frame/button entries. Cannot be combined with `--input-script`, `--autopilot`, or `--movie-play`. |
| `--script-base absolute|state` | `absolute` | `state` shifts script frames by the loaded state's frame count. Requires `--state-in`. |
| `--autopilot road` | none | Road Rash autopilot. Cannot be combined with `--input-script`. |
| `--progress N` | 0 (off) | Print a progress line to stderr every N frames. |

`run` and `trace` always attach a default player-1 pad, matching the desktop shell;
without `--input-script` the pad is connected but idle. This matters for titles such
as Olympic Summer Games that reject the boot when PBUS reports no controller.

Input script format:

```text
# frame [@pN]  buttons
0        None
120      A
180      A,Down
240      None
0        @p2 B
60       @p2 None
```

Frames are absolute emulated frame numbers (decimal or `0x`). An optional `@pN` token
selects the PBUS port (1-6; omitted means player 1), and each port keeps its own state.
Button names are case-insensitive `A`, `B`, `C`, `P`, `X`, `L`, `R`, `Up`, `Down`,
`Left`, `Right`. `Start`, `Play`, and `Pause` are aliases for `P`; `Stop` is an alias for
`X`. Separators are comma, plus, or vertical bar. `None` or an empty field releases all
buttons on that port. The state persists until the next entry for the same port.
Duplicate frame/port pairs keep the last entry.
With `--state-in`, a script starting at `0` applies its last entry immediately unless
`--script-base state` is used.

A line may also carry one pointer-device state after the pad buttons. The device must
be selected with `--input-device` on the same port; otherwise the pointer state is
ignored. Pointer buttons persist until the next entry, while relative mouse and
trackball motion applies to one frame only:

```text
# frame  pad buttons  pointer token
300      A            @mouse 40 -20 left
320      None         @mouse 0 0
340      None         @lightgun 160 120 trigger
360      None         @arcadegun 200 150 trigger,coins
380      None         @trackball 6 -2 start1,coin2
```

| Token | Coordinates | Optional buttons |
|---|---|---|
| `@mouse` | relative `dx dy`, each -512..511 | `left`, `middle`, `right`, `shift` |
| `@lightgun` (`@gun`) | screen `x y`, 0-319/0-239 | `trigger`, `option`, `reload`, `offscreen` |
| `@arcadegun` (`@arcade`) | screen `x y` | `trigger`, `service`, `coins`, `start`, `holster`, `offscreen` |
| `@trackball` (`@orbatak`) | relative `dx dy`, each -24..24 | `start1`, `start2`, `coin1`, `coin2`, `service` |

A line without a pointer token releases every pointer button. The reference
`OperaCore` wrapper used by the differential harness currently exposes only a joypad,
so pointer scripts produce 5DO-only evidence until that bridge gains pointer support.

### Output options

| Option | Default | Meaning |
|---|---:|---|
| `--frame-out <path>` | none | Write the final frame. `.png` writes PNG; any other extension writes BMP. |
| `--hardware-dump <path>` | none | Write the read-only hardware inspector snapshot (JSON) after the run. Includes ARM60, CLIO, MADAM, SPORT, DSP, CD-ROM, and the memory map. |
| `--capture-dir <dir>` | none | Write periodic frame PNGs. Requires `--capture-every > 0` or `--capture-frames`. |
| `--capture-every N` | 0 | Capture every N frames after execution. Files are `f000123.png`. |
| `--capture-frames N,N,...` | none | Capture the listed frames as `fNNNNNN.png` in `--capture-dir`. |
| `--dump-ram <path>` | none | Write raw CPU-visible RAM bytes after the run. |
| `--dump-ram-offset N` | 0 | Byte offset. Parsed as hex even without `0x`. |
| `--dump-ram-length N` | 0x1000 | Byte count. Decimal or `0x`. |
| `--dump-dsp <prefix>` | none | Write `<prefix>.imem.bin` and `<prefix>.dmem.bin` (little-endian `ushort` words). |
| `--checkpoints N,N,...` | none | Emit deterministic samples at the listed frames. Forces the frame-by-frame run path and enables audio hashing. |
| `--audio-hash` | off | Hash every DSP sample with FNV-1a and report `audioHash`. |
| `--state-hash` | off | Serialize and hash the machine state at every checkpoint (`stateHash`). |
| `--cycle-classes` | off | Record instructions and ARM cycles per instruction class and report `cycleClasses`. |
| `--clio-timer-stats` | off | Record the per-timer execution/wrap/reload/stop/FIQ ledger and report `timerStats`. |
| `--json` | off | Emit a structured result instead of text. |

`--frame-out` and `--capture-dir` use the CPU `FrameAssembler`, so the image is the
accuracy oracle, not the filtered GPU output. They capture the presented frame, so an
explicit `--deinterlace weave` writes a 480-line PNG. `run --json` adds `deinterlace`,
`interlaced` (the presented frame was woven), and `interlaceDetected` (the detector
verdict).

### Diagnostic options

| Option | Meaning |
|---|---|
| `--cd-trace <path>` | CD command and sector trace. |
| `--cd-transcript <path>` | Full CD command/status/poll transcript (one line per command). |
| `--cd-commands <path>` | Issue-order list: `opcode cycle pc instructions` per command, used by the differential harness. |
| `--cd-register-trace <path>` | CD register accesses: `cdreg f=<frame> cycle=<cycle> pc=<pc> <op> <value>`. |
| `--clio-trace <path>` | CLIO register-write and DMA trace. |
| `--clio-read-trace <path>` | CLIO timer-counter, VCNT, and FIQ register reads, stamped with frame, cycle, PC, address, and value. |
| `--fiq-trace <path>` | FIQ reason trace. |
| `--kprint <path>` | KPRINT character stream (CR/LF become newlines). |
| `--kprint-pc <path>` | One line per KPRINT value with PC, LR, SP, and eight stack words. |
| `--watch-lowmem <path>` | RAM write watchpoint. |
| `--watch-from-frame N` | First frame to record. Decimal or `0x`. |
| `--watch-start N` | First watched address. Parsed as hex even without `0x`. |
| `--watch-end N` | One-past-last watched address. Parsed as hex even without `0x`. |
| `--cel-trace <path>` | CEL command/geometry/progress trace. |
| `--clio-timer-trace <path>` | State-changing CLIO timer trace: counter/control/slack writes, wraps, reloads, stops, and FIQs. Slot scans are not logged. |
| `--pbus-trace <path>` | One PBUS packet per frame. |

File formats are documented in [`Diagnostics.md`](Diagnostics.md) and summarized in
section 12 below.

### `run` text output

```text
frames:      600
elapsed:     0.123 s
cycles/frm:  208333
source:      320x240
vdl modulo:  320
pc:          0x0012B3C8
frame hash:  0x932C7722
samples:     441015
audio:       10.000 s, peak 32767, RMS 8123.4, clipped 0, silent 0
disc hash:   0123456789abcdef0123456789abcdef
game id:     0123456789abcdef0123456789abcdef
fix mode:    0x00000000
bios:        Panasonic FZ-1 (f47264dd47fe30f73ab3c010015c155b)
bios region: USA (NTSC) [auto]
bios reason: Auto-selected Panasonic FZ-1 for US (USA (NTSC)).
dsp running: True
dsp pc:      0x0000
dsp sema:    0x00000000
dsp seed:    0x00000000
```

`openal:` is printed instead of `audio:` when `--audio openal` is used. It reports
dropped samples, underruns, queued buffers, buffered frames, and estimated latency.

### `run --json` schema

All fields are camelCase. Nullable fields are omitted or `null` when not applicable.

| Field | Type | Meaning |
|---|---|---|
| `ok` | bool | Always `true` on success. |
| `frames` | long | `machine.FramesExecuted` after the run. |
| `elapsedSeconds` | double | Wall-clock time of the run loop. |
| `cyclesPerFrame` | int | ARM cycles in the last frame. |
| `sourceWidth`, `sourceHeight` | int | Visible source dimensions (640x480 in high-res; 320x288 or 384x288 in PAL). |
| `region` | string | `Ntsc`, `Pal1`, or `Pal2`. |
| `gifPath`, `gifFrames`, `gifFrameRate` | string?, int?, double? | GIF output path, captured frame count, and effective capture rate when `--record-gif` is used. |
| `mp4Path`, `mp4Frames` | string?, int? | MP4 output path and captured frame count when `--record-mp4` is used. |
| `mp4Encoder`, `mp4FrameRate`, `mp4BitrateKbps`, `mp4Width`, `mp4Height`, `mp4Resolution` | string?, double?, int?, int?, int?, string? | Effective encoder, capture rate, requested bitrate (0 = preset), output size, and requested resolution for an MP4 recording. |
| `mp4Backend`, `mp4FallbackReason` | string?, string? | Effective recording backend (`Ffmpeg` or `Gpu`) and the reason the requested GPU backend fell back to FFmpeg, when any. |
| `mp4DroppedFrames`, `mp4MaxQueueDepth`, `mp4AverageSubmitMs`, `mp4MaxSubmitMs`, `mp4AverageEncodeMs`, `mp4MaxEncodeMs` | int?, int?, double?, double?, double?, double? | Per-recording frame drop/queue and performance measurements for the MP4 backend (GPU ring queue or CPU frame work). |
| `fieldRate` | int | `60` for NTSC or `50` for PAL. |
| `vdlModulo` | uint | VDLP line width. |
| `pc` | uint | CPU program counter at the end. |
| `instructions` | long | Instructions executed since reset/state load. |
| `frameHash` | uint | FNV-1a hash of the CPU-assembled BGRA frame. |
| `samples` | long | WAV stereo frames or OpenAL pushed+dropped samples. |
| `discHash` | string | Game ID (MD5 of first two sectors), or empty. |
| `gameId` | string? | Same game ID, or null when no disc. |
| `patchSetHash` | string? | Stable hash of the applied in-memory patch set, or omitted when unpatched. |
| `profile` | string | Timing profile derived from the actual options: `Compatible`, `Accuracy`, `Performance`, or `Custom`. |
| `armTiming` | string | `FreeDoCompatible` or `Arm60Datasheet`. |
| `clioTimers` | string | `FreeDoCompatible` or `OperaScheduler`. |
| `celTiming` | string | `FreeDoCompatible` or `OperaBusy`. |
| `celBusyCycles` | ulong | CEL busy cycles remaining at the end of the run. |
| `cdromTiming` | string | `FreeDoCompatible` or `OperaCycleBased`. |
| `cdSpeed` | string | `Unbounded`, `X1`, `X2`, `X4`, `X8`, `X16`, `X24`, or `X32`. |
| `memory` | string | Active DRAM/VRAM capacity code: `21`, `22`, `41`, `42`, `81`, `82`, `E2`, or `F1`. |
| `inputDevices` | string | Per-port device list, for example `1=joypad,2=mouse,3=lightgun,4=joypad,5=joypad,6=joypad`. |
| `cpuClock` | int | ARM clock in hertz (12,500,000 at the stock 1x setting). |
| `fixMode` | uint | Applied fix-mode bits. |
| `dspRunning` | bool | DSP running flag. |
| `dspPc` | uint | DSP program counter. |
| `dspSema` | uint | `(status << 16) | data`. |
| `dspSeed` | uint | DSP PRNG seed. |
| `cdStatus` | byte | CD drive status byte. |
| `cdPoll` | byte | CD poll byte. |
| `autopilot` | string? | `"road"` when the autopilot ran. |
| `autopilotLineX` | double? | Detected road line X. |
| `autopilotRoadCoverage` | double? | Road coverage estimate. |
| `autopilotSteering` | int? | Steering command. |
| `autopilotObstacle` | int? | Obstacle avoidance steering. |
| `autopilotRecovery` | bool? | Recovery mode active. |
| `autopilotCrashRestart` | bool? | Crash restart active. |
| `autopilotMenuAdvance` | bool? | Menu advance active. |
| `autopilotStaticFrames` | int? | Static-frame counter. |
| `autopilotPacing` | bool? | Urban pacing active. |
| `autopilotUpset` | bool? | Detector upset flag. |
| `autopilotLookahead` | double[]? | Left/centre/right lookahead. |
| `audioDurationSeconds` | double? | WAV capture duration. |
| `audioPeak` | int? | Peak absolute sample (0..32768). |
| `audioRms` | double? | Combined RMS in sample units. |
| `audioClippedFrames` | long? | Frames where either channel hit full scale. |
| `audioSilentFrames` | long? | Frames where both channels were zero. |
| `audioDcOffsetLeft`, `audioDcOffsetRight` | double? | DC offset in sample units. |
| `audioDroppedSamples` | long? | OpenAL ring-full drops. |
| `audioUnderrunBuffers` | long? | Silent filler buffers queued after a dry ring. |
| `audioQueuedBuffers` | long? | Buffers attached to the OpenAL source at the end. |
| `audioBufferedFrames` | int? | Frames waiting in the emulation ring. |
| `audioLatencyMilliseconds` | double? | `(queuedFrames + bufferedFrames) * 1000 / 44100`. |
| `biosPath` | string? | Primary BIOS path used for the run. |
| `bios2Path` | string? | BIOS2/font path used for the run, if any. |
| `biosMd5`, `bios2Md5` | string? | Lowercase MD5 hashes of the loaded BIOS images. With unsigned-disc support, `biosMd5` is the effective patched hash. |
| `biosRsaPatched` | bool | Whether the in-memory RSA check patch was applied to this run. Omitted when false. |
| `biosRsaDisabled` | bool | Whether the effective BIOS has the RSA check disabled, including known No-RSA images. Omitted when false. |
| `biosName` | string? | Human-readable BIOS profile name. |
| `biosRegion` | string? | Region label such as `USA (NTSC)` or `Europe (PAL)`. |
| `biosSelection` | string? | Why automatic selection chose this image. |
| `biosSource` | string | `auto`, `configured`, or `none`. |
| `nvramPath` | string? | Resolved NVRAM path, or null when NVRAM persistence was not requested. |
| `nvramMode` | string | `disabled`, `explicit`, `global`, or `per-game`. |
| `nvramVersion` | int | Resolved NVRAM version 0-9. |
| `audioHash` | uint? | FNV-1a hash of all packed stereo samples, when hashing is enabled. |
| `checkpoints` | object[] | Samples at the requested frames. Each entry has `frame`, `pc`, `instructions`, `frameHash`, `samples`, `audioHash`, `stateHash`, `cdStatus`, `cdPoll`, `dspPc`, `dspSema`, `dspSeed`, and `celBusyCycles`. |
| `warnings` | string[] | `machine.StateWarnings` after a state load. |
| `notes` | string[] | `machine.StateNotes` after a state load; benign differences such as a state written by an older version. |
| `cheatCount` | int | Enabled, valid cheats attached to the run. |
| `cheatWrites` | long | Bytes written by the cheat engine, including the initial apply. |
| `cheatPath` | string? | Loaded cheat document path, or null when no file was used. |
| `moviePath` | string? | Recorded or played `.5domovie` path, when movie options were used. |
| `movieFrames` | int? | Frames recorded or played by the movie. |
| `movieVerification` | string? | `pass` or `fail` when `--movie-verify` ran. |
| `movieFailures` | string[]? | Recorded evidence that differed during verification. |
| `fiq` | object | Request/entry telemetry: `requests`, `entries`, `matchedEntries`, `unmatchedEntries`, `coalescedRequests`, `lastLatencyCycles`, `maxLatencyCycles`, `averageLatencyCycles`. |
| `dspStats` | object | DSP sample-loop telemetry: `instructions`, `loopCalls`, `runningLoops`, `sleepingLoops`, `maxInstructionsPerLoop`, `averageInstructionsPerLoop`. |
| `cycleClasses` | object[]? | Per-class ARM cycle ledger, present only with `--cycle-classes`. Each entry has `instructionClass`, `instructions`, `cycles`, and `cyclesPerInstruction`. |
| `timerStats` | object[]? | Per-timer CLIO ledger, present only with `--clio-timer-stats`. Each entry has `timer`, `executions`, `underflows`, `reloads`, `stops`, and `fiqs`. |

`--fiq-trace` writes request and entry lines with ARM-cycle timestamps and matched
latency; see [`Diagnostics.md`](Diagnostics.md) §7 for the format and the measurement
invariants.

`cdStatus=0xE1` and `cdPoll=0x0C` is the historical static READ_ID-only wait signature.

---

## 4. `trace`

### Synopsis

```text
5do trace [disc] --bios <path> [--frames N] [--trace-frames N] [options]
```

`trace` runs `--frames` frames first, then traces up to `--trace-frames` frames with an
instruction ring buffer. It stops early on a stop condition or `--count` limit.

### Options

| Option | Default | Meaning |
|---|---:|---|
| `--bios <path>` | none | BIOS1. Required unless `--bios-auto` or `--state-in`. |
| `--bios2 <path>` | none | Optional BIOS2/Kanji font path. |
| `--bios-auto <folder>` | none | Auto-select a region-appropriate BIOS for the disc. |
| `--allow-unsigned-discs` | off | Patch the media RSA check in memory, as in `run`. |
| `--state-in <path>` | none | Load a state before tracing. |
| `--frames N` | 0 | Frames to run before tracing. |
| `--trace-frames N` | 1 | Frames to trace. |
| `--ring N` | 4096 | Instruction ring capacity. |
| `--count N` | 0 | Stop after N observed instructions; 0 means no limit. |
| `--stop-pc 0xADDR` | none | Stop before executing this PC. Parsed as hex even without `0x`. |
| `--stop-kprint <text>` | none | Stop when the KPRINT line ends with this text. |
| `--stop-cd 0xCMD` | none | Stop when the CD executes this command byte. Parsed as hex. |
| `--stop-invalid` | off | Stop when PC >= `0x04000000`. |
| `--out <path>` | stdout | Write the trace text to a file. |
| `--dsp-trace <path>` | none | Write the DSP instruction ring. |
| `--dump-dsp <prefix>` | none | Write DSP IMem/DMem after the trace. |
| `--dump-ram <path>` | none | Write RAM after the trace. |
| `--dump-ram-offset N` | 0 | Hex byte offset. |
| `--dump-ram-length N` | 0x1000 | Byte count. |
| `--nvram <path>` | none | Load NVRAM before, save after. Cannot be combined with the layout options. |
| `--nvram-mode global\|per-game` | none | Resolve the shared or per-game NVRAM image. |
| `--nvram-version 0-9` | `0` | NVRAM version slot. |
| `--nvram-dir <path>` | settings directory | Root directory for the NVRAM layout. |
| `--input-script <path>` | none | Scripted input (absolute frames only). |
| `--high-res`, `--true-2x`, `--prefetch` | off | As in `run`. |
| `--deinterlace auto\|bob\|weave\|blend` | `bob` | As in `run`. |
| `--profile compatible\|accuracy\|performance\|custom` | `compatible` | As in `run`. |
| `--arm-timing freedo\|arm60` | `freedo` | As in `run`. |
| `--clio-timers freedo\|opera` | `freedo` | As in `run`. |
| `--cel-timing freedo\|opera` | `freedo` | As in `run`. |
| `--cd-timing freedo\|opera` | `freedo` | As in `run`. |
| `--cd-speed unbounded\|1x\|2x\|4x\|8x\|16x\|24x\|32x` | `2x` | As in `run`. |
| `--memory 21\|22\|41\|42\|81\|82\|E2\|F1` | `21` | As in `run`. |
| `--input-device 1=joypad,2=mouse,...` | all joypads | As in `run`. |
| `--active-devices 0-8` | automatic | As in `run`. |
| `--pbus-format legacy\|opera` | automatic | As in `run`. |
| `--cpu-clock 0.5x-4x\|6.25-50MHz` | 1x | As in `run`. |
| `--random-seed default\|random\|SEED` | `default` | As in `run`. |
| `--opera-dipir`, `--opera-soft-reset` | off | As in `run`. |
| `--swi-hle` | off | As in `run`. `--swi-comments` is only meaningful for `run --json`. |
| `--cpu-backend interpreter\|jit` | `interpreter` | As in `run`. |
| `--fix-mode`, `--no-game-fixes` | database | As in `run`. |

### Output format

```text
# stopped at 0x0012B3C8 after 4096 instructions
# pc=0012B3C8 cpsr=60000010 r0=... r1=... ... sp=... lr=...
# dsp running=True pc=0000 sema=0000/0000 prld=... audcnt=... seed=...
# stack: 00000000 00000000 ...
0012B3B0 e6000010 00000000 mov r0, r0
...
```

Each ring line is `<pc> <cpsr> <instruction> <disassembly>`. The ring holds the most
recent N instructions. `--stop-kprint` matches the rolling text after the last CR/LF;
`--stop-cd` observes the command opcode; `--stop-invalid` catches a PC outside the
mapped low region.

`trace` has no JSON mode.

---

## 5. `info`

```powershell
dotnet run --project src/FiveDo.Cli -- info game.chd
dotnet run --project src/FiveDo.Cli -- info game.chd --json
```

Fields: `path`, `sectorCount`, `volumeLabel`, `volumeBlockCount`, `blockSize`,
`gameId`, `fixMode`, `known`, `name`, `publisher`, `releaseYear`, `regions`.
`gameId` is the lowercase MD5 of the first two 2048-byte sectors. The volume header's
block count is the authoritative disc size for the emulated CD device.

Text output includes the path, sector count, label, blocks, game ID, fix mode, and
either the database title or `unknown`.

---

## 6. `disc`

### `disc patch`

```powershell
5do disc patch game.iso --patch translation.bps --out game-patched.iso
5do disc patch game.iso --patch translation.xdelta3 --out game-patched.iso
5do disc patch game.chd --patch translation.xdelta3 --out game-patched.chd
5do disc patch game.chd --patch fix.ips --out game-patched.iso --chd-parent base.chd
5do disc patch game.iso --patch fix.ips --out game-patched.iso `
  --source-sha256 0123abcd... --target-sha256 fedcba98... --json
5do disc patch inspect translation.xdelta3 --json
5do disc patch inspect translation.bps --source game.iso --json
```

`disc patch` applies IPS, BPS, or xdelta3/VCDIFF records to a new ISO/BIN/IMG file, or to
a flat CHD when the output ends in `.chd`. The source is never modified, the output must
not already exist, and BPS patches always verify their embedded source, target, and patch
CRC-32 values. xdelta3 patches support the RFC 3284 instruction table, multiple target
windows, source and target copies, per-window Adler-32 checks, and LZMA or DJW secondary
compression; source/target SHA-256 values in the xdelta3 application header are enforced
when present. FGK secondary compression, application-defined code tables, and
`VCD_TARGET` windows are rejected with a typed error. IPS patches have no hashes, so pass
the optional SHA-256 values when the patch provider publishes them.

A CHD source is decompressed to its 2048-byte data track in a temporary ISO, patched, and
written to the requested container. The source/target hashes describe the cooked image;
`outputBytes`/`outputSha256` describe the actual file. A `.chd` output is a standalone flat
16384-byte-hunk, 2048-byte-unit CHD, not a `createcd` CHD and not a delta child; use
`--chd-parent` only to read a differential source. Patches must target the cooked image.
Raw 2352-byte BIN patches, multi-track, and audio-bearing CHDs are not supported through a
CHD source. CUE/CDI/NRG/MDS/CCD containers must be converted or extracted first. See
[`DiscPatches.md`](DiscPatches.md).

`disc patch inspect` reads a patch without applying it. It reports the format, patch size,
declared/minimum source size, target size, BPS CRC-32 values, xdelta3 secondary
compressor/window count/application header, and any embedded source/target SHA-256. Pass
`--source <image>` to check the source size and, when available, its SHA-256 or BPS CRC-32.
A CHD source is checked through its extracted 2048-byte data track and the `note` field
records that. JSON fields: `ok`, `patch`, `source`, `format`, `patchBytes`, `sourceBytes`,
`targetBytes`, `sourceCrc32`, `targetCrc32`, `patchCrc32`, `secondaryCompressor`,
`applicationHeader`, `sourceName`, `targetName`, `sourceSha256`, `targetSha256`,
`windowCount`, `sourceSizeMatches`, and `note`.

### `patch`

```powershell
5do patch import translation.xdelta3 --game game.chd --enable --name "Translation"
5do patch list --game game.chd --verify --json
5do patch verify --game game.chd --source game.iso --json
5do patch disable 39ff6cc2e44b --game game.chd
5do patch scan D:\patches --import --game game.chd --enable
5do run game.iso --bios bios.bin --frames 600 --patch extra.ips --patch-dir D:\patches
```

`patch` manages per-game in-memory patch documents under `patches/`. The source image is
never modified and no patched image is written. `--game` accepts a game ID or a disc
path; the path is opened only to compute the 3DO game ID. `--global` writes or updates
`global.json`; per-game enable/disable/remove operations only touch the game document
and never fall back to mutating a shared global entry, so use `--global` to change one.
`--games ID1,ID2` restricts a global entry to those games. Imported files
are copied to `patches/files/<sha256>.<ext>` and are verified against the recorded
SHA-256 before every apply. `--sha256` verifies a downloaded patch before import.

`patch list` reports each entry's ID, name, origin, order, enabled state, format, and
hashes. `--verify` also checks the files. `patch verify` reports the stable patch-set
hash; with `--source` it applies the enabled set to that clean ISO/IMG in memory and
reports the source and target SHA-256. Errors (missing file, hash mismatch, duplicate
entry, or broken source/target chain) cause exit code 1.

`run --patch` is repeatable. Ad-hoc patches are applied after the enabled document
entries and are included in the patch-set hash. `--no-game-patches` skips the document.
Runtime patches currently require a single-track 2048-byte ISO/IMG; other containers
boot unpatched with a warning. See [`GamePatches.md`](GamePatches.md).

### `disc convert`

```powershell
5do disc convert game.chd --out game.iso
5do disc convert game.chd --out game.cue --format cue --json
```

Converts a data-only image between ISO, BIN, CUE, and a flat 2048-unit CHD. The
source may be any supported reader, including CDI, NRG, MDS, and CloneCD; the output formats remain
ISO/BIN/CUE/flat CHD because 5DO does not write CDI/NRG containers. The
format is inferred from `--out` or set with `--format iso|bin|cue|chd`. CUE output
writes a companion BIN and a single `MODE1/2048` track. The command reopens the
output, computes both `GameId` hashes, and exits 1 on a mismatch. JSON fields:
`ok`, `source`, `output`, `format`, `sectors`, `bytes`, `sourceHash`, `outputHash`.
Audio-track images are rejected until a raw audio writer is added. CHD encoding uses a
unique temporary BIN, so a same-stem source (for example `game.bin` -> `game.chd`) is
never overwritten. A CUE output that would overwrite the source BIN is rejected; choose
a different output name.

### ZIP/7z containers

A `.zip` or `.7z` path is accepted anywhere a disc path is accepted. The archive must
contain one `.iso`, one `.bin`, or one `.cue` with its BIN files; CUE `FILE` entries are
resolved relative to the CUE entry, including subfolders. Entries are decompressed in
memory (1.5 GB per-entry limit), so very large images should be extracted. CHD, CDI, and
NRG entries are rejected with extraction guidance; encrypted and multi-volume archives
fail with an actionable message. `disc tracks` labels the outer container (`zip`/`7z`)
while reporting the inner CUE track table.

### `disc dump`

```powershell
5do disc dump game.chd --out sector0.bin --sector 0 --count 1
```

Writes `count` raw 2048-byte user-data sectors starting at `--sector` (default 0) to
`--out`. `--sector` and `--count` accept decimal or `0x`. Works for ISO/BIN/CUE/CHD/CDI/NRG/MDS/CCD
and ZIP/7z archives. No JSON.

### `disc audio`

```powershell
5do disc audio game.cue --track 2 --out track2.wav
5do disc audio E: --track 2 --out physical-track2.wav --json
```

Extracts one Red Book audio track to a 44.1 kHz, 16-bit stereo WAV through
`ITrackedDiscSource.ReadTrackSector`. It works for CUE/CHD audio tracks and for a host
optical drive, so it verifies CD-DA reads without relying on the FZ-10 BIOS player (whose
transport remains inert; see SYS-01). Without `--track`, the first audio track is used;
with `--track N`, that track must be audio. A data-only 3DO disc has no CD-DA tracks, so
use an audio CD or mixed-mode disc for this test. JSON fields: `ok`, `path`, `track`,
`frames`, `bytes`, and `output`.

### `disc tracks`

```powershell
5do disc tracks game.chd
```

Lists every track for CUE, CHD, CDI, NRG, MDS/MDX, CloneCD CCD, and archive-contained
CUE+BIN images: `track <n>: type=<data|audio> format=<cue|chd|cdi|nrg|mds|ccd>
dataSize=<n> frames=<n> start=<lba>`.
`start` is the track's first logical block address (LBA 0 = MSF 00:02:00). Audio tracks
report `dataSize=2352`. CDI and NRG tracks report their native layout: 2048 for cooked
data, 2336 for a Mode 2 body, and 2352 for raw data/audio; the adapter normalizes the
2353/2368/2448/2449-byte container strides to those native sizes. MDS/MDX and CloneCD
images report the descriptor's native track sizes and are prepared through MDSSharp and
CCDSharp. For ISO and BIN images it reports the single 2048-byte user-data
track: `track 1: type=data format=<iso|bin> dataSize=<total bytes> frames=<n> start=0`.
`--json` emits `{ "ok": true, "path": "...", "tracks": [{ "number", "type", "dataSize",
"frames", "start" }] }`; `dataSize` is the native per-sector size in JSON and the
total payload size in the text line for ISO/BIN.

### `disc verify`

```powershell
5do disc verify game.chd
5do disc verify game.chd --json --max-errors 8
```

Reads every data and audio track sector through the native-sector path, so
CHD/CUE/BIN/CDI/NRG/MDS/CCD and ZIP/7z corruption surfaces without booting. The report includes the declared and verified
sector counts, tracks, native bytes read, an FNV-1a content hash, and up to
`--max-errors` failures with LBA numbers. The command exits 1 when any sector cannot be
read or the verified count is short. Without `--json`, it prints the opening path and
progress to stderr while it reads; a physical disc can take several minutes. With
`--json`, the progress lines are suppressed so stdout remains one JSON document.

With `--dat <path>`, the command also parses a Redump/No-Intro XML DAT and hashes each
native track with CRC-32, MD5, and SHA-1. A track matches when its size and every hash
present in the DAT entry agree. The JSON result adds `dat.knownDump`, `dat.gameName`,
`dat.matchedTracks`, and the per-track hashes; the command exits 1 on a mismatch.

### `disc playlist`

```powershell
5do disc playlist "3DO Multi-Disc.m3u" --json
```

Loads an M3U/M3U8 playlist and lists each entry with its title (from `#EXTINF`), resolved
path, and one-based position. Relative paths resolve against the playlist directory. The
text output marks the selected entry with `*`; `--json` returns `path`, `current`,
`count`, and an `entries` array of `index`, `path`, `title`, and `displayName`.

### `library list`

```powershell
5do library list --folder "D:\Games\3DO"
5do library list --folder "D:\Games\3DO" --compat --json
```

Lists every supported image in `--folder` or the configured `LibraryFolders`, sorted by
title. `--compat` adds the coarse compatibility category (`Playable`, `Unplayable`, or
`Unknown`) and the raw grade from the embedded catalog that **Disc > Compatibility...**
shows, plus `playable`, `unplayable`, and `ungraded` counts. Grades never change game
fixes or boot behavior. `--scan-cache` redirects the library metadata cache. The JSON
response carries `folders`, `total`, the three counts, `showCompatibility`, and a `games`
array of `path`, `gameId`, `gameName`, `format`, `compatibility`, and `grade`.

### `library verify`

```powershell
5do library verify --folder "D:\Samples\3DO" --cache artifacts\library-health.json
5do library verify --folder "D:\Samples\3DO" --dat 3do.dat --json
```

Reads every supported image in a library folder (or the configured `LibraryFolders` when
`--folder` is omitted), reports `Verified`, `Mismatch`, `ReadError`, or `NoDat` per disc,
and updates the same `library-health.json` cache the desktop uses for its known-dump
badges. `--cache` redirects the cache for CI or a portable run. `--dat` matches each disc
against a Redump/No-Intro DAT; when omitted, the configured `DiscDatPath` is used. The
command exits 1 when any disc has a read error.

### `library completion`

```powershell
5do library completion --folder "D:\Games\3DO"
5do library completion --folder "D:\Games\3DO" --status completed --json
5do library completion --game "D:\Games\3DO\Battle Chess.iso" --set completed
5do library completion --game "D:\Games\3DO\Battle Chess.iso" --set playing --state portable-library-state.json
```

Lists or sets the per-game completion state stored in `library-state.json` (or `--state`).
The statuses are `Unset`, `Playing`, `Completed`, and `Abandoned`. `--set` needs `--game`
with an existing supported disc image; the command inspects the image for its game ID so
the state key matches the desktop library. Listing scans `--folder` or the configured
`LibraryFolders`, applies the saved state, and reports per-status counts; `--status`
filters the printed games, and `--scan-cache` redirects the library metadata cache. The
JSON response carries `statePath`, the counts, `updated`, and a `games` array of `path`,
`gameId`, `gameName`, `status`, and `completedAtUtc`.

### `library note`

```powershell
5do library note --game "D:\Games\3DO\Battle Chess.iso"
5do library note --game "D:\Games\3DO\Battle Chess.iso" --set "Use the east entrance."
5do library note --game "D:\Games\3DO\Battle Chess.iso" --clear
5do library note --folder "D:\Games\3DO" --query "east entrance" --json
5do library note --folder "D:\Games\3DO" --all --state portable-library-state.json
```

Shows, sets, or clears the private note stored for one game in `library-state.json`
(or `--state`). `--set` needs `--game` with an existing supported disc image; the command
inspects the image for its game ID so the state key matches the desktop library.
`--clear` removes the note text but keeps the game's favorites, play time, collections,
and completion state. Without `--set`/`--clear`, `--game` prints that game's note; using
`--folder` (or the configured `LibraryFolders`) lists games that have notes.
`--query` matches note text case-insensitively, and `--all` includes games without notes.
`--scan-cache` redirects the library metadata cache. The JSON response carries
`statePath`, `total`, `withNotes`, `updated`, and a `games` array of `path`, `gameId`,
`gameName`, and `notes`. Notes are trimmed and limited to 4,000 characters.

### `library data`

```powershell
5do library data --game "D:\Games\3DO\Battle Chess.iso"
5do library data --game "D:\Games\3DO\Battle Chess.iso" --save "D:\5DO\states" --json
```

Measures the managed data for one game without changing anything. The seven categories
are **SaveStates** (numbered slots and the rolling autosave, including sidecars and
thumbnails), **Screenshots** (images and their JSON sidecars), **Recordings** (`gif`,
`mp4`, and `wav` captures in the screenshot folder; captures saved elsewhere are not
tracked), **Cheats** (`<gameId>.json` in the cheat folder), **Patches** (the saved patch
profile plus its patch and patched-image files), **Covers** (the cover path resolved by
the library, when one is available), and **Metadata** (the offline metadata record and
the library-state record for favorites, play time, completion, and private notes).
File sizes come from disk; record sizes are the UTF-8 byte count of the serialized record.

The JSON response carries `gameId`, `gameName`, `discPath`, `totalBytes`, `totalSize`,
and `categories`, where each category has `category`, `name`, `items`, `bytes`, `size`,
and `entries`. Each entry carries `kind` (`File`, `MetadataRecord`, `LibraryStateRecord`,
or `PatchProfile`), `path`, `key`, `bytes`, `size`, `description`, `canDelete`, and
`refusalReason`. `--save`, `--screenshots`, `--cheats`, `--covers`, `--metadata`, and
`--state` override the configured locations for a portable run or a test.

### `library clean`

```powershell
5do library clean --folder "D:\Games\3DO" --dry-run
5do library clean --folder "D:\Games\3DO" --confirm --json
```

Scans the managed folders for save states, screenshots, recordings, cheats, patch
profiles, offline metadata records, and library-state records that do not match a game
in `--folder` (or the configured library folders). `--dry-run` prints the list and
deletes nothing; `--confirm` performs the deletion. A run with neither flag is rejected,
and an empty library is rejected so a missing folder cannot turn every file into an
orphan.

Deletion is scoped to files the command discovered inside the managed folders and to
records in the JSON stores. Patch files, patched images, and local covers outside the
managed folders are reported with a refusal reason instead of being deleted. The shared
content-addressed online cover cache is not treated as one game's orphan; use
**Settings > Cover Art > Clear Cover Cache** to clear it. The JSON response carries
`dryRun`, `orphans`, `bytes`, `size`, `deleted`, `freedBytes`, `freedSize`, `entries`,
`refused`, and `errors`.

### `metadata` commands

```powershell
5do metadata lookup "Battle Chess" --url https://example.invalid/metadata.json --cache cache.json --json
5do metadata lookup "Battle Chess" --url file:///C:/metadata.json --write
5do metadata media "Battle Chess (USA).cue" --add "C:\media\manual.pdf" --json
5do metadata media "Battle Chess (USA).cue" --list
5do metadata media --game-id TETU0001 --remove "C:\media\manual.pdf"
```

`lookup` downloads a library-metadata JSON catalog (the same `Version: 1` schema as
`library-metadata.json`), caches the canonical document at `<data>/metadata-cache.json`,
and searches by title and optional `--game-id`. `--write` adds the best record to the
offline metadata file (or the `--write <path>` target), so the library picks it up on the
next scan. When the download fails, a valid cache is used and a warning is emitted.
`file:` URLs work offline and in tests. `media --add/--remove/--list` manages manual
media attachments on a game's metadata record; paths are stored absolute and the files
are never copied or modified. See [Metadata.md](Metadata.md).

### `covers` commands

```powershell
5do covers update
5do covers update --force --json
5do covers match "Battle Chess"
5do covers match "Blade Force" --threshold 0.90 --json
5do covers download --folder "D:\Games\3DO" --dry-run
5do covers download --folder "D:\Games\3DO"
5do covers download --all
5do covers verify --fix
5do covers cache path
5do covers cache clear
```

`update` downloads or revalidates the online catalog. `match` prints the best catalog
matches with their score, game IDs, and matched alias; the default threshold is 0.70 so
the command is useful for diagnosing a catalog entry without listing unrelated covers. `download` scans the configured
library (or `--folder`) and fetches only the covers that are not cached; `--all` downloads
the bulk pack instead. `verify` checks every cached image against its SHA-256; `--fix`
deletes corrupt files. `cache path` and `cache clear` manage the cover cache in the
active data directory (or the active named profile).

`--catalog <path>` accepts a local `catalog.json` and resolves relative image paths
beside it, which makes the commands usable offline and in tests. `--url` overrides the
configured catalog URL, `--cache` redirects the cache, and `--threshold` overrides the
fuzzy threshold. JSON output is available for every subcommand.

### `gamedb` commands

```powershell
5do gamedb stats --folder "D:\3DO" --json
5do gamedb scan "D:\3DO" --out local-gamedb.xml
5do gamedb export --out GameDatabase.xml
5do gamedb merge local-gamedb.xml --out src/FiveDo.Storage/Data/GameDatabase.xml
```

`stats` reports the embedded record count and image/unique/match coverage. `scan`
computes the 4DO ID for every `.chd`, `.cue`, or `.iso` below the folder, derives metadata
from the filename, and writes a fragment for records that are not already present.
`--include-known` writes every scanned record, and `--max-parallel N` caps the readers.
`export` writes the complete embedded database. `merge` combines a fragment with the
embedded database; existing records win unless `--overwrite` is supplied. The merged file
is written to `--out` so it can be reviewed before replacing the embedded XML. See
[`GameDatabase.md`](GameDatabase.md) for the schema and contribution workflow.

`info --json` includes the same optional metadata (`revision`, `discNumber`, `discTotal`,
`bios`, `bios2`, `inputDevices`, `nvram`, `cheats`) when the database provides it.

---

## 7. `fs`

```powershell
5do fs list game.chd
5do fs list game.iso --json
5do fs extract game.cue --out extracted/ --filter GAME/
```

`fs` mounts the 3DO Opera file system directly through `FiveDo.Storage.OperaFileSystem`
for ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS, CCD, ZIP, and 7z images. The same parser handles every container, so the
tree and extracted bytes are identical regardless of format. Directory blocks are
chained through the on-disc `nextBlock` field, and files with `burst`/`gap` layouts are
read with the gaps skipped.

- `list` prints `volume=<name> entries=<n>` and a tree of `[D]`/`[F]` entries with size
  and LBA. JSON: `{ "ok": true, "entries": [{ "path", "directory", "size", "lba" }] }`.
- `extract` requires `--out`. `--filter` is a case-insensitive path prefix. Extraction
  refuses entries that would escape the output directory. JSON:
  `{ "ok": true, "extracted": N, "output": "<full path>" }`.

---

## 8. `bios` commands

```powershell
5do bios info panafz1.bin [--bios2 panafz1-kanji.bin] [--json]
5do bios list bios --recursive --json
5do bios scan bios --json
5do bios select "Lemmings (USA).chd" --folder bios --json
```

`bios info` reports `path`, `size`, `md5`, `anvil`, `anvilKind`, `name`, `kind`,
`territory`, `videoStandard`, `region`, `kanji`, `patched`, `rsaDisabled`,
`rsaPatchSites`, `preference`, `notes`, and `md5Bios2`. BIOS1 must be exactly 1 MB; a
smaller file is classified as a BIOS2/Kanji font or arcade support ROM. Anvil is detected
by `byte[28] == 234`. `rsaPatchSites` is the number of documented RSA check sites found in
the image; zero means the image is already No-RSA or has an unsupported layout.

`bios list`/`bios scan` scan `.bin` and `.rom` files, classify known MD5 hashes from the
built-in catalog, validate sizes, and report skipped files. Add `--recursive` to include
subfolders. JSON fields: `folder`, `primaryCount`, `secondaryCount`, `errorCount`,
`profiles`, and `errors`.

`bios select` opens a disc, computes its game ID/region, and prints the selected primary
and optional BIOS2 with the reason. Options: `--folder <dir>` (required),
`--recursive`, `--allow-patched`, `--allow-unsigned-discs`, `--require-kanji`,
`--prefer-anvil`, and `--md5 <hash>`. `--allow-unsigned-discs` permits No-RSA images for
non-arcade discs and prefers them when they match the region. Known title requirements
currently cover Slayer Europe/USA, Powers Kingdom (Europe), and Arcade CD-ROM discs;
other titles use region matching plus per-game overrides.

Known BIOS hashes include Panasonic FZ-1/FZ-10/FZ-10E/FZ-10JA, GoldStar, Sanyo TRY, the
No-RSA FZ-1J/FZ-10/FZ-10E images, the FZ-1 Kanji font, and the 3DO arcade support ROM.
Unknown images are still accepted, but their metadata is inferred from the file name and
marked unverified in `notes`. File names containing `norsa`, `no-rsa`, `rsa disabled`, or
`unsigned` are treated as No-RSA candidates for `--allow-unsigned-discs`.

---

## 8.1 `nvram` commands

```powershell
5do nvram path "Lemmings (USA).chd" --mode per-game --version 1 --dir data --json
5do nvram list --dir data --json
5do nvram export "Lemmings (USA).chd" --out lemmings.ram --mode per-game --dir data
5do nvram import "Lemmings (USA).chd" --in lemmings.ram --mode per-game --dir data
5do nvram reset "Lemmings (USA).chd" --mode per-game --dir data
```

The layout matches the desktop settings: shared version 0 is `<dir>/nvram.ram`, shared
version 1-9 is `<dir>/nvram.<version>.ram`, and per-game images are
`<dir>/nvram/per-game/<gameId>.<version>.ram`. `--mode` defaults to `global` and
`--version` to `0`; per-game mode requires a disc so the game ID can be computed.
`--dir` defaults to the desktop settings directory.

- `path` prints `path`, `mode`, `version`, `gameId`, `exists`, and `length`.
- `list` scans both layouts and reports `path`, `mode`, `version`, `gameId`, `length`,
  and `lastWriteTimeUtc`.
- `export` loads the resolved image (including shared-to-per-game migration fallbacks)
  and writes a 32 KB copy to `--out`.
- `import` validates `--in` as a 32 KB image and writes it atomically to the resolved
  path.
- `reset` writes a fresh initialized image to the resolved path. It does not delete the
  shared fallback, so the reset image remains authoritative.

JSON actions use `{ "ok": true, "action", "path", "source", "length" }`. A missing image
is not an error for `path` or `export`; both use a fresh image.

---

## 8.2 `cheat` commands

```powershell
5do cheat list --game ABCD1234 --dir data
5do cheat add --game ABCD1234 --name "Infinite health" --code "write16 0x00123456 = 0x0064"
5do cheat enable --game ABCD1234 --name "Infinite health"
5do cheat disable --game ABCD1234 --name "Infinite health"
5do cheat remove --game ABCD1234 --name "Infinite health"
5do cheat import --game ABCD1234 --in my-cheats.json
5do cheat export --game ABCD1234 --out my-cheats.json
```

`--game` is the 4DO game ID; a disc path may be supplied instead. `--dir` defaults to
the desktop cheat directory. `add` needs `--name` and `--code`; `--description` is
optional and `--disabled` adds the entry disabled. `import` merges by name and replaces
existing entries with the same name. The file format and code syntax are documented in
[`Cheats.md`](Cheats.md).

`cheat list --json` returns `{ "ok": true, "path", "gameId", "cheats": [...] }` with
`name`, `description`, `code`, `enabled`, and `error` per entry. Actions return
`{ "ok": true, "action", "path", "gameId", "name", "count" }`. Invalid code is an error
for `add` and is preserved with an `error` field when it is already in a file.

`cheat search --state <state> --value <number>` scans CPU-visible guest RAM for an exact
value. `--size 8|16|32` selects the width (default 32), `--alignment N` overrides the
default width alignment, and `--out <file>` writes the candidate list. A later process
can resume with `--scan <file>` and filter with `--compare`. The comparison names are
`equal`, `not-equal`, `less`, `less-or-equal`, `greater`, `greater-or-equal`, `changed`,
`unchanged`, `increased`, and `decreased`.
`--json` returns `state`, `scanInput`, `scanOutput`, `size`, `alignment`, `comparison`,
`count`, `truncated`, and up to 1,000 `results` with `address`, `value`, and `writeCode`.
A first scan requires `--value`; a resumable scan can omit it and defaults to zero. See
[`Cheats.md`](Cheats.md).

---

## 8.3 `memory` commands

```powershell
5do memory read --state run.state --region dram --address 0x100 --length 128
5do memory read --state run.state --region vram --address 0 --length 256 --out dump.txt --json
5do memory search --state run.state --region all --type string --value "GAME" --ignore-case
5do memory search --state run.state --type dword --value 0xDEADBEEF --json
5do memory search --state run.state --type hex --value "48 65 6C 6C 6F" --limit 50
```

`memory read` loads a save state and prints a hex/ASCII dump from captured DRAM or VRAM.
`--region` accepts `dram`, `vram`, or `all` (the linear CPU-visible space, default).
Addresses are region-relative: VRAM address zero is the VRAM base, while `all` uses the
CPU-visible offset. `--length` defaults to 256 bytes and stops at the end of the region.
`--bytes-per-row` defaults to 16 and accepts 1-64. `--out` also writes the dump text.

`memory search` supports `--type string|hex|byte|word|dword` (aliases `text`, `bytes`,
`8`, `16`, and `32`). Text and hex patterns scan every byte; numeric values scan their
natural little-endian alignment. `--ignore-case` applies to text searches, and `--limit`
defaults to 1,000 matches. The JSON result includes `state`, `region`, `type`, `query`,
`ignoreCase`, `count`, `truncated`, and `results` with `region`, `address`,
`absoluteAddress`, `length`, and `preview`. `absoluteAddress` is the value to pass to a
normal `write8`/`write16`/`write32` cheat. Use [`Cheats.md`](Cheats.md) for the code syntax.

---

## 8.4 `movie` commands

```powershell
5do movie info run.5domovie --json
5do movie record "game.chd" --bios bios/panafz1.bin --frames 6000 --out run.5domovie
5do movie play run.5domovie --disc "game.chd" --bios bios/panafz1.bin
5do movie verify run.5domovie --json
5do movie branch run.5domovie --frame 1200 --out branch.5domovie
```

`movie record` forwards normal `run` options and writes a versioned `.5domovie`
container with one raw PBUS packet per frame, an optional starting state, and
frame/PC/state evidence. `movie play` restores the embedded state unless `--state-in`
is supplied. `movie verify` replays every frame and exits with code 2 on a mismatch, including a movie
with no recorded completion evidence (unextended branches fail with `movie has no recorded
completion evidence`). `movie branch` keeps the prefix before `--frame` and clears
completion evidence and the emulated-frame span so a new branch can be recorded. `movie
info` loads and validates the movie without starting the emulator.

`movie info --json` returns the format/version, game/disc/BIOS metadata, frame range,
final hashes, state size, options, notes, and file size. `movie verify` uses the
normal `run --json` contract with `moviePath`, `movieFrames`, `movieVerification`
(`pass`/`fail`), and `movieFailures`.

### `movie timeline`

```powershell
5do movie timeline export run.5domovie --out run.timeline.txt --json
5do movie timeline export run.5domovie --out player2.txt --player 2 --json
5do movie timeline set player2.txt --frame 300 --buttons Down,A --player 2 --out edited.txt --json
5do movie timeline apply edited.txt run.5domovie --out edited.5domovie --json
```

`export` writes the movie's state changes as a plain input-script document; omit
`--player` to export every port, or pass `--player 1-6` for one port (players 2-6 use
the `@pN` token; `--player 0` is rejected). `set` replaces one frame's buttons for
`--player` (`--frames` defaults to unlimited); because timelines store state changes, the
new state holds from that frame until the next entry for the player. `apply` rewrites
every port that has timeline entries, preserves the other slots, peripheral device
records, packet layout, and embedded state, and clears completion evidence and the
emulated-frame span. Pointer-device tokens (`@mouse`, `@gun`, `@arcade`, `@orbatak`) are
rejected in timeline documents; movies containing peripherals keep those bytes intact
when controller buttons are edited. See [`Tas.md`](Tas.md) §9.

### Lua input

`run` and `movie record` accept `--input-lua <path>`. The sandboxed Lua API provides
`frame(n, buttons)`, `hold(from, to, buttons)`, `press(n, buttons, count)`, and
`release(n)` (also under `input.*`). The script emits a normal input-script entry list;
replay determinism still comes from the resulting movie. See [`Tas.md`](Tas.md) §8.

---

## 8.5 `settings` commands

```powershell
5do settings validate
5do settings validate "C:\Users\me\AppData\Local\5DO\settings.json" --json
5do settings migrate --path settings.json
5do settings game show --game "C:\3DO\Road Rash (USA).chd"
5do settings game path --game ABC123
5do settings game path --game ABC123 --json
5do settings game set --game ABC123 --renderer Vulkan --output Hd720 --vsync false
5do settings game set --game ABC123 --overscan 4,0,4,4 --audio-device Headphones --volume 0.4
5do settings game set --game ABC123 --input-devices Joypad,Mouse,Joypad,Joypad
5do settings game set --game ABC123 --arm-timing Arm60Datasheet --clio-timers OperaScheduler --cel-timing OperaBusy
5do settings game set --game ABC123 --cd-timing OperaCycleBased --cd-speed X8 --cpu-clock 1.5
5do settings game set --game ABC123 --memory Dram4MbVram2Mb --cpu-backend Jit --random-seed 0x1234
5do settings game set --game ABC123 --high-res true --true-2x false --deinterlace Bob
5do settings game set --game ABC123 --opera-dipir true --opera-soft-reset true --swi-hle true
5do settings game set --game ABC123 --run-ahead 1 --frame-delay 2 --vrr true --audio-sync -20
5do settings game set --game ABC123 --nvram-storage PerGame --nvram-version 2 --bios-md5 0123456789ABCDEF0123456789ABCDEF
5do settings game clear --game ABC123 --arm-timing
5do settings game clear --game ABC123 --all
5do settings options --format markdown
5do settings options --json
```

`settings validate [path]` checks that the file exists and parses, and reports its
`SettingsVersion`. It exits 1 when the file is missing or malformed and never rewrites
it. `settings migrate [path]` normalizes a valid file at the current schema version and
rewrites it atomically; it exits 1 rather than overwrite a malformed file. The path
defaults to `AppSettingsStore.DefaultPath` (`%LOCALAPPDATA%\5DO\settings.json` on
Windows). JSON output: `{ "ok", "path", "exists", "valid", "version", "error" }` for
validate and `{ "ok", "path", "fromVersion", "toVersion", "changed" }` for migrate.

`settings game path` prints the game's resolved `game-configs/<GAMEID>.json` path; with
`--json` it returns `{ "ok", "gameId", "settingsPath", "configPath", "exists" }`.
`settings game show` prints the global, per-game override, and effective value for
every per-game key. Presentation keys are `renderer`, `output`, `filter`, `aspect`,
`custom-aspect`, `overscan`, `vsync`, `audio-device`, `volume`, `cd-volume`, and `cd-mute`;
input keys are `input-devices` and `active-input-devices`; emulation keys are `region`,
`arm-timing`, `clio-timers`, `cel-timing`, `cd-timing`, `cd-speed`, `cpu-clock`, `memory`,
`cpu-backend`, `random-seed`, `fix-mode`, `high-res`, `true-2x`, `deinterlace`,
`opera-dipir`, `opera-soft-reset`, `swi-hle`, `run-ahead`, `frame-delay`, `vrr`,
`audio-sync`, `nvram-storage`, `nvram-version`, and `bios`. CLI option names mirror the
keys (`--arm-timing`, `--cpu-clock`, `--high-res`, `--bios-md5`, and so on). `--audio-sync
-512..512` sets a per-game host audio playback offset in milliseconds: positive values
delay audio and negative values advance it. `--overscan`
takes four comma-separated native pixel values (`left,top,right,bottom`, each 0-32); an
explicit `0,0,0,0` disables the crop. `--random-seed` accepts `default` to override the
global seed with the core default or a 32-bit hexadecimal value; `--fix-mode` accepts a
hexadecimal mask, `None`, or `automatic` to clear the override; `--bios-md5` accepts a
32-character MD5 or `automatic`; and `--active-input-devices` accepts 0-8 or `automatic`.
Boolean options accept `true`/`false` (also `on`/`off` and `enabled`/`disabled`). `set`
accepts one or more matching options; `clear` removes the named overrides or every
override with `--all`. Unknown options are rejected, and `clear` requires `--all` or at
least one named override flag. `--game` accepts a game ID or a disc path; JSON output
normalizes `gameId` to the 8-character uppercase ID used by `game-configs/`, even for
full hashes or disc paths. Any explicit override
wins over a stored profile snapshot, curated recommendations, and global settings;
clearing it restores the underlying value. Per-game settings are stored in
`<settings-directory>/game-configs/<GAMEID>.json`; the printed `path` is the settings
file path and the per-game file sits in the sibling `game-configs/` folder.
JSON output uses `{ "ok", "gameId", "path", "settings": [{ "key", "global", "override",
"effective" }] }`.

`settings options` prints the machine-option registry as generated Markdown (the source
for [`MachineOptions.md`](MachineOptions.md)), a compact text table with
`--format text`, or a JSON array with `--json`. Every option lists its CLI flag, settings
property, profile property, default, range, and save-state coverage.

---

## 9. `audio analyze`

```powershell
5do audio analyze capture.wav
5do audio analyze capture.wav --json
```

Supports 16-bit signed PCM, mono or stereo, any sample rate. Fields: `path`,
`sampleRate`, `channels`, `bitsPerSample`, `frames`, `durationSeconds`, `dataBytes`,
`peak`, `rms`, `clippedFrames`, `silentFrames`, `dcOffsetLeft`, `dcOffsetRight`.

Definitions:

- `peak`: largest absolute sample, 0..32768.
- `rms`: `sqrt((sum(left^2) + sum(right^2)) / (2 * frames))`, in sample units.
- `clippedFrames`: frames where either channel is `short.MinValue` or `short.MaxValue`.
- `silentFrames`: frames where both channels are exactly zero.
- `dcOffset*`: mean sample value per channel.

See [`Audio.md`](Audio.md) for interpretation.

---

## 10. `state`

### `state inspect`

```powershell
5do state inspect quick.tdos
5do state inspect quick.tdos --json
```

Reads the full file and validates every section CRC, decompressing Brotli sections when
needed. JSON is PascalCase:

```json
{
  "Version": 2,
  "EmulatorVersion": "1.0.0",
  "ArmClock": 12500000,
  "FixMode": 0,
  "BiosHash": "....",
  "DiscHash": "....",
  "FramesExecuted": 12000,
  "Sections": [
    { "Id": 1, "Version": 1, "PayloadLength": 199, "Compressed": false, "StoredLength": 199 },
    { "Id": 2, "Version": 1, "PayloadLength": 22052866, "Compressed": true, "StoredLength": 640070 }
  ],
  "Compressed": true,
  "StoredLength": 647647
}
```

Text output prints the header fields, the stored file size, and one
`section <id>: v<version>, <bytes> bytes` line per section; compressed sections add
`(stored <n>, compressed)`. See [`SaveStates.md`](SaveStates.md) for the binary layout.

### `state slots`

```powershell
5do state slots artifacts/states
5do state slots artifacts/states --game 9F7D72BC --count 10 --json
```

Lists `slot-00` through `slot-(count-1)` in each per-game subdirectory under the save
root (or in a raw directory); legacy flat root slots are migrated into their per-game
directories before listing, including with `--game`. `--game` restricts the listing to
one game's normalized game ID and accepts a game ID or disc path; `--count` defaults to
10. Without `--game`, text output prefixes each line with the relative game directory
(for example `[9F7D72BC] slot 00: ...` or `[root]`) so slots from multiple games are
distinguishable; with `--game`, lines keep the `slot NN:` prefix. JSON is a PascalCase
array of `SaveStateSlotInfo`:

### `state import-4do` / `state export-4do`

```powershell
5do state import-4do run.4dosav --bios bios/panafz1.bin --out run.tdos --json
5do state export-4do run.tdos --out run.4dosav --json
```

`import-4do` needs `--bios` (or `--bios-auto`) to build the base 5DO state for the
sections 4DO does not record. `--out` defaults to the input name with `.tdos` or
`.4dosav`. Both commands return:

| Field | Meaning |
|---|---|
| `ok` | Whether the conversion completed. |
| `inputPath` | Source file. |
| `outputPath` | Written file. |
| `bytes` | Written file size. |
| `warnings` | Unsupported fields and conversion notes. |

See [`SaveStates.md`](SaveStates.md) §9 for the container mapping.

| Field | Meaning |
|---|---|
| `Slot` | Zero-based slot number. |
| `StatePath` | `.tdos` path. |
| `Exists` | Whether the state file exists. |
| `GameId` | `DiscHash` from the state header, or sidecar metadata. |
| `GameName` | Sidecar display name, or empty. |
| `SavedAtUtc` | Sidecar timestamp, or null. |
| `FramesExecuted` | Frame count from the state header, or -1 on error. |
| `FileSize` | State file size. |
| `Error` | Why the state could not be inspected, or empty. |
| `ThumbnailPath` | PNG thumbnail path, or empty. |

---

## 11. `disasm`

```powershell
5do disasm artifacts/ram.bin --offset 0x12380 --count 64 --base 0x12380
```

Reads raw little-endian 32-bit ARM words. `--offset` is a byte offset (decimal or
`0x`), `--count` is a word count (default 32), and `--base` is the address printed for
the first word (parsed as hex even without `0x`, default 0). Output:

```text
00012380 e3a00000 mov r0, #0
```

No JSON.

---

## 12. `bench` and `selftest`

### `bench`

```powershell
5do bench --frames 600
5do bench --frames 600 --profile accuracy --json
5do bench --frames 120 --latency
```

Runs a synthetic ARM program (MADAM/SPORT writes and a branch loop), warms up 10
frames, then measures `--frames` frames. `--profile` accepts `compatible`, `accuracy`,
`performance`, or `custom` and applies the same timing bundle as `run`; the default is
`compatible`. `--cpu-clock` and `--memory` accept the same values as `run` for the clock
matrix and capacity checks. Fields:
`ok`, `frames`, `seconds`, `framesPerSecond`, `cyclesPerFrame`, `instructions`,
`frameHash`, `profile` (derived from the active options), `armTiming`, `clioTimers`,
`celTiming`, `cdromTiming`, `cpuClock`, and `memory`. Run the compatible and accuracy
profiles back to back to measure the accuracy cost before changing the default; the
clock matrix is recorded in [`Performance.md`](Performance.md) §8.1. `--latency` adds
`snapshotBytes`, `snapshotCaptureMilliseconds`, and `snapshotRestoreMilliseconds` from an
uncompressed `MachineStateSnapshot`, which is the per-frame cost of run-ahead; see
[`Performance.md`](Performance.md) §8.7.

The separate benchmark project (`benchmarks/FiveDo.Benchmarks`) adds p50/p95/p99,
per-stage timings/allocations, the CI gate, and baseline comparison. See
[`BuildAndTest.md`](BuildAndTest.md) section 4.

### `selftest`

```powershell
5do selftest
5do selftest --json
```

Checks for each named profile (`compatible`, `accuracy`, `performance`):

1. the applied options detect as that profile;
2. two synthetic machines produce the same frame hash;
3. the frame hash is non-zero;
4. a save/load roundtrip then 30 frames matches the uninterrupted machine;
5. the loaded state has no warnings.

Check names are prefixed with the profile, for example `accuracy state roundtrip`.
Exit code is 1 if any check fails. JSON: `{ "ok": true, "checks": [{ "name", "ok" }] }`.

---

## 12a. `update`

```powershell
5do update
5do update --json
5do update --force
5do update download
5do update install
5do update install --yes
```

`check` (the default) prints the release notice. Successful responses are cached under
the 5DO data directory for six hours; `--force` bypasses the cache. The command exits 0
when the feed was read (whether or not an update exists) and 1 when the request failed.

`download` selects the platform bundle, downloads it over HTTPS, verifies it against the
release `SHA256SUMS.txt`, and prints the verified path and SHA-256. A matching cached
package is reused.

`install` downloads and verifies the bundle, extracts or copies it into a staging folder,
and prints the install target and strategy. Without `--yes` it does not change the
running installation. With `--yes` it holds the data-directory instance lock and starts the
detached helper, which waits for 5DO to exit, updates the build files, restarts it, and
rolls back if the new process exits with an error. It refuses while a 5DO desktop is
running, or when `FIVEDO_ALLOW_MULTIPLE=1` is set; close 5DO and rerun the command.
Windows uses a hidden PowerShell helper; Linux and macOS use a Bash helper. Package-manager
installs and read-only folders fall back to the release page. See
[`Updates.md`](Updates.md) for the trust model and platform details.

JSON fields for `check`: `ok`, `error`, `currentVersion`, `latestVersion`,
`updateAvailable`, `releaseName`, `releasePageUrl`, `downloadUrl`, `publishedAtUtc`,
`fromCache`, `assetName`, `checksumsUrl`, `canAutoUpdate`. JSON fields for
`download`/`install`: `ok`, `error`, `version`, `assetName`, `packagePath`, `sha256`,
`installKind`, `installTarget`, `installScheduled`, `releasePageUrl`.

The interactive startup check prints a one-line notice, asks `Open the download page now?
[y/N]`, and uses the system browser only after confirmation. `--json`, redirected
output, CI, `--no-update-check`, and `FIVEDO_UPDATE_CHECK=0` skip the prompt.

---

## 12b. `ffmpeg`

```powershell
5do ffmpeg status
5do ffmpeg status --json
5do ffmpeg install
5do ffmpeg install --force
5do ffmpeg install --json
```

`status` prints the FFmpeg path and exits 0 when the executable reports a version,
libx264 (or a platform H.264 encoder), and AAC. `install` downloads the pinned FFmpeg
build for the current platform (6.1.1 Windows, 7.0.2 Linux, 6.0 macOS) from GitHub,
verifies its SHA-256, marks it executable on Linux/macOS, tests it, and places it beside
`5do` when that folder is writable. Read-only installs and macOS app bundles use the user
data `tools/` folder.
`--force` replaces an existing installed copy. The download is explicit; a missing
FFmpeg for `--record-mp4` produces a clean user error and does not start a download.

JSON fields: `ok`, `path`, `version`, `platform`, `sourceUrl`, `sha256`, `bytes`, `error`.
The Windows arm64 build uses the x64 FFmpeg binary under Windows' x64 emulation. FFmpeg
is not bundled or redistributed by 5DO.

---

## 12c. `netplay`

```powershell
5do netplay host game.chd --bios bios/panafz1.bin --port 5600 --frames 3600
5do netplay join 192.168.1.20 game.chd --bios bios/panafz1.bin --port 5600 --frames 3600
```

`netplay host` hosts a lobby room or a direct TCP/UDP session. By default it is the
two-player fast path; `--lobby` with `--players` extends it to three or four players and
up to two read-only spectators. The host sends a compressed save-state (about 650 KB for
a stock machine) and the frame hash over TCP, then exchanges per-frame PBUS input and
frame/audio hashes over UDP. `netplay join` connects, receives the state, validates the
frame hash, and applies it before running. The host is player 1 (slot 0); joins receive
slots 1-3. In multi-player sessions the host relays each player's input/hash stream to
the other leaves, and spectators receive the same stream without sending input. Both
sides must use the same BIOS, disc, and behavior-affecting tuning.

Options:

- `--bios <path>` (required), `--bios2 <path>`.
- `--port <n>`: TCP and UDP port (default 5600; host prints the actual port).
- `--delay <n>`: input lead in frames for this peer (default 4; per-player delays are
  negotiated independently for joins).
- `--auto-delay` / `--no-auto-delay`: let the join raise the delay from the measured
  handshake RTT before the first state transfer and on each reconnect (default enabled).
  When the final profile changes, the host distributes the complete per-player profile
  to every player and spectator before sending the state, so all peers use matching
  future-window limits for three/four-player sessions.
- `--frames <n>`: frames to execute (default 3600).
- `--input-script <path>`: local player's deterministic input script.
- `--reconnect-timeout <seconds>`: reconnect/listen deadline (default 30; 0 disables the
  wait).
- `--profile compatible|accuracy|performance`: timing bundle (default compatible).
- `--high-res` / `--true-2x`: match a desktop high-resolution/true-2x tuning.
- `--no-audio-hash`: compare frame hashes only (diagnostic).
- `--lobby <url>`: use an HTTPS lobby for room codes and NAT traversal instead of a
  direct IP; `http://` requires `--allow-insecure-lobby` for explicit LAN debugging.
- `--allow-insecure-lobby`: explicit opt-out from the HTTPS/WSS requirement (LAN debug
  only; never use for production).
- `--lobby-name <name>`: display name shown in lobby room status.
- `--lobby-relay`: force the lobby TCP/UDP relay path.
- `--lobby-direct`: require direct UDP punching; disable relay fallback.
- `--lobby-timeout <seconds>`: direct-punch deadline before relay fallback (default 3).
- `--players <2-4>`: host room player count (default 2; above 2 requires `--lobby`).
- `--spectators <0-2>`: host read-only spectator slots (requires `--lobby`).
- `--spectator`: join as a read-only spectator (requires `--lobby`).
- `--netkey <64-hex>`: optional 256-bit pre-shared key to authenticate a direct-IP
  encrypted session (both peers must use the same key).
- `--plaintext-lan`: explicit LAN-debug opt-out that disables netplay transport
  encryption; both peers must opt in, otherwise the handshake is refused/times out.
- `--json`: emit `CliNetplayResult`.

The default transport is end-to-end encrypted: control/state frames use AES-256-GCM with
keys derived from ephemeral P-256 ECDH and, in lobby sessions, authenticated by the TLS
delivered room secret; UDP inputs, hashes, and chat use the same ECDH/AES-GCM scheme with
a replay window. Direct-IP mode without a lobby uses opportunistic ECDH unless
`--netkey` is supplied. The lobby HTTP/WebSocket client requires TLS by default and
refuses insecure redirects.

If the UDP link drops, the host keeps the TCP listener open and the join reconnects.
The host sends its current state and both resume at that frame, so the join may move
forward past its last confirmed frame. The join includes its last frame and hash in the
reconnect request. A normal completion uses a two-way bye handshake: the peer that
finishes first keeps answering resend requests for two seconds, so a lost final input
packet cannot leave the other peer one frame short. A deliberate packet loss of every
third input datagram is recovered by the eight-entry redundant input window; longer gaps
use an explicit input request.

When stdin is interactive, each line typed while a session runs is sent as netplay chat
and echoed on stderr as `[chat] you: ...`. Incoming lines print as `[chat] peer: ...`;
they also appear on the desktop as an on-screen message. Chat is skipped automatically
when stdin is redirected, so scripted runs and JSON output are unchanged. Chat shares the
best-effort encrypted UDP path, can still lose a line under packet loss, and strips
control characters.

JSON fields: `ok`, `role`, `host`, `port`, `frames`, `startFrame`, `sessionId`,
`contentHash`, `finalFrameHash`, `finalAudioHash`, `reconnects`, `bytesSent`,
`bytesReceived`, `seconds`, `inputDelay`, `failure`, and the lobby fields `lobby`,
`roomCode`, and `transport` when `--lobby` is used.

Lobby mode keeps the same TCP state transfer and UDP lockstep core. The lobby allocates
a TCP control relay and a UDP rendezvous/relay; 5DO punches a direct UDP path first and
falls back to the relay after `--lobby-timeout`. The service is described in
[Lobby service](Lobby.md). Default sessions are encrypted and authenticated; lobby
tokens are proved with challenge/HMAC and never sent over the relay/UDP control plane.
The explicit LAN-debug opt-out is `--plaintext-lan` (matching peers required) and
`--allow-insecure-lobby` for plain HTTP/WS. Three/four-player and spectator sessions
require `--lobby`; only digital controller states are sent (no pointer coordinates or
peripheral chain payloads), and save-state/device-assignment limits are documented in
[Lobby service](Lobby.md) §7. Pause, rewind, fast-forward, state load, and frame skip are
disabled while a desktop session is active.

## 12d. `ipc`

`5do ipc` is the built-in client for the desktop's opt-in local control socket. It never
runs the emulator itself: it connects to a running desktop session over a Windows named
pipe or a Unix domain socket and prints the response. The full protocol, security model,
and automation examples are in [Local IPC control](IpcControl.md).

```powershell
5do ipc info
5do ipc status
5do ipc pause
5do ipc save --slot 4
5do ipc screenshot --json
5do ipc cheat "Infinite Cash" --enable
```

Commands: `hello`, `ping`, `status`, `game`, `frame`, `paused`, `fps`, `start`, `stop`,
`pause`, `resume`, `save`, `load`, `screenshot`, `cheats`, `cheat`, `patches`, `patch`,
`call`, `info`, and `token`.

Options:

- `--slot <n>`: zero-based slot for `save` and `load`.
- `--disc <path>`: absolute or relative disc image for `start`; the client resolves it.
- `--enable` / `--disable`: required for `cheat` and `patch`.
- `--json`: print the response envelope (`id`, `ok`, `protocol`, `result`/`error`).
- `--token <token>`: override the token file.
- `--timeout <seconds>`: response timeout, 1-600 (default 30).
- `--rotate`: rotate the token with `ipc token`.

`ipc info` prints the resolved endpoint, transport, token path, token presence, and the
saved `IpcControlEnabled` value. `ipc token` prints the current bearer token; treat it as a
secret. `ipc call <json>` sends a raw request object for forward compatibility.

Exit codes are `0` on success, `1` for a typed error or connection failure, and `2` for an
unknown `ipc` subcommand. Typed errors include `unauthorized`, `session.not_running`,
`slot.unavailable`, `target.not_found`, and `command.unsupported`. Patch commands list the
resolved game-patch entries and persist enable/disable toggles; the next disc boot applies
the updated set.

The socket is disabled by default. Enable **Settings > Automation > Enable local IPC
control socket**, or pass `--ipc` to the desktop executable for one launch. `--no-ipc`
forces it off. The endpoint is scoped to the active data directory, so
`FIVEDO_DATA_DIR`, `FIVEDO_PROFILE`, and `FIVEDO_PORTABLE` select the same socket for the
CLI and the desktop.

---

## 12e. 3DO M2 (`m2`)

The `m2` commands expose the pure C# 3DO M2 sibling core headlessly. They require
user-supplied MAME ROM ZIPs and optional disc images; no ROM/BIOS/CHD data is bundled.

```powershell
# Inspect or validate a set
5do m2 info polystar.zip --disc 623jaa02.chd --json
5do m2 verify polystar.zip --disc 623jaa02.chd --json

# Run frames, save a state, frame PNG, WAV audio, and persisted NVRAM
5do m2 run polystar.zip --disc 623jaa02.chd --frames 300 `
  --state-out artifacts/m2/polystar.m2state --frame-out artifacts/m2/polystar.png `
  --wav-out artifacts/m2/polystar.wav --nvram-dir artifacts/m2/nvram --json

# Inspect a state container header
5do m2 state inspect artifacts/m2/polystar.m2state --json

# Resume from a state
5do m2 run polystar.zip --disc 623jaa02.chd --frames 120 `
  --state-in artifacts/m2/polystar.m2state --json

# Verify deterministic frame/state round-trip parity
5do m2 smoke polystar.zip --disc 623jaa02.chd --frames 30 --json

# Inspect or reset persisted NVRAM, and list save slots
5do m2 nvram path polystar.zip --nvram-dir artifacts/m2/nvram --json
5do m2 nvram reset polystar.zip --nvram-dir artifacts/m2/nvram --yes --json
5do m2 slots polystar.zip --save-dir artifacts/m2/states --json

# Scripted input and rolling autosave
5do m2 run polystar.zip --disc 623jaa02.chd --frames 300 `
  --input-script artifacts/m2/polystar-input.txt `
  --save-dir artifacts/m2/states --autosave-out --json
5do m2 run polystar.zip --disc 623jaa02.chd --frames 120 `
  --save-dir artifacts/m2/states --autosave-in --json
5do m2 autosave path polystar.zip --save-dir artifacts/m2/states --json
5do m2 autosave reset polystar.zip --save-dir artifacts/m2/states --yes --json

# Diagnostics report and support bundle
5do m2 diagnostics polystar.zip --save-dir artifacts/m2/states `
  --nvram-dir artifacts/m2/nvram --out artifacts/m2/diagnostics.json --json
5do diagnostics bundle --out artifacts/support.zip `
  --m2-report artifacts/m2/diagnostics.json --m2-state artifacts/m2/autosave.m2state
```

M2 input scripts use one line per state change:

```text
# frame [actions] [pointer tokens]
0        None
120      Start
180      Start,A+Right
240      None @lightgun 320 120 trigger
300      Start @mouse 4 -2 left @stick 512 256 512 fire
```

Frames are zero-based rendered frames from the start of the run (decimal or `0x` hex).
Action names are `StickUp`/`Up`, `StickDown`/`Down`, `StickLeft`/`Left`,
`StickRight`/`Right`, `A`-`F`, `Trigger`/`Fire`, `Start`, `Coin`/`Select`, `Service`,
`Service2`, `Service3`, `AimUp`, and `Reload`, separated by commas, `+`, or `|`; each
line replaces the complete snapshot until the next line. Pointer tokens may be
combined: `@lightgun x y [trigger,reload,aimup]`, `@mouse dx dy
[left,middle,right,shift]`, and `@stick x y z [fire,a,b,c,up,down,left,right,play,stop,
leftshift,rightshift]` / `@wheel ...` for the ten-bit pod axes.

- `--set <name>` selects the board when the ZIP filename does not match a known set
  (`polystar`, `totlvice`, `totlvicu`, `totlvica`, `totlvicj`, `btltryst`,
  `btltrysta`, `heatof11`, `evilngt`, `hellngt`, `3do_m2`).
- `--frames N` counts presented frames (combined 480i frames count once).
- `--frame-out` writes the final visible area as a PNG.
- `--wav-out` captures the 44.1 kHz stereo mixed output to a 16-bit WAV while running.
- `m2 state inspect <path>` reads the `5DOM2ST` header without restoring the state.
- `m2 smoke` runs the frame count twice (original then state restore) and exits 1 if
  the frame hashes or field counts differ.
- `m2 slots <romzip> [--save-dir dir]` lists slots 1-10 with header metadata.
- `m2 nvram path|reset <romzip> [--nvram-dir dir] [--yes]` shows or clears persisted
  `eeprom.bin`, `timekeeper.bin`, and `battery.bin` files.
- `m2 autosave path|reset <romzip> [--save-dir dir] [--yes]` shows or clears the rolling
  `<save-root>/M2_<SET>/autosave.m2state` file. `m2 run`/`smoke` accept
  `--input-script <path>`; `m2 run` also accepts `--save-dir`, `--autosave-in` (loads
  the rolling autosave; cannot be combined with `--state-in`), and `--autosave-out`.
- `m2 diagnostics <romzip> [--disc path] [--set name] [--save-dir dir] [--nvram-dir
  dir] [--out report.json] [--json]` reports board/media identity, storage and NVRAM
  presence, the configured `M2Input` profile and pods, and optional live counters.
- `diagnostics bundle` includes `m2.json` with `--m2-report` and `m2-state.bin` with
  `--m2-state`; the desktop support bundle adds both plus the M2 frame when an M2
  session is active.
- `selftest` includes six `m2 ...` checks (board catalog, machine/container state
  round-trips, input profile mapping, input-script parsing, and autosave storage
  paths) that run without ROM/disc media; release bundle workflows require them to
  pass.
- `--nvram-dir` is the NVRAM root; persisted files live under
  `<root>/M2/M2_<SET>/` (`eeprom.bin`, `timekeeper.bin`, `battery.bin`).
- `--state-in`/`--state-out` use the `5DOM2ST` container (`M2StateFile`), which rejects
  states saved for a different M2 set.
- The CLI prints set/timing/frame-hash/NVRAM details in text mode and structured
  `{ "ok": true, ... }` objects with `--json`.

## 13. Diagnostic file formats

| Option | Format |
|---|---|
| `--cd-trace` | `cd f=<frame> pc=<pc> cmd <7 hex bytes>`; `cd read sector <n>`. |
| `--cd-transcript` | `f=<frame> cmd=<op> ... status=<hex> poll=<hex> drive=<hex>`; captures every command/status exchange. |
| `--cd-commands` | `<op> <cycle> <pc> <instructions>` per issued command; PC is eight hex digits, cycle and instructions are decimal. |
| `--cd-register-trace` | `cdreg f=<frame> cycle=<cycle> pc=<pc> <op> <value>`; `op` is `cmdw`, `pollw`, `pollr`, `statusr`, `dataw`, or `datr_empty`. |
| `--clio-trace` | `clio f=<frame> cyc=<cycles> write <addr:x3>=<value:x8> delay=<n>`; `clio dma f=... select=... target=... len=... first=...`. |
| `--clio-read-trace` | `clio-read f=<frame> cyc=<cycles> pc=<pc> addr=<addr:x3> value=<value:x8>` for timer counters, `0x120`, `0x34`, and the FIQ registers. |
| `--clio-timer-trace` | `clio-timer f=<frame> cyc=<cycles> [slot=<n>] event=<slack\|control\|counter\|underflow> ...`; slot scans are omitted, wraps add `reload=` or `stop=1`, `fiq=<mask>`, and `carry=1`. |
| `--fiq-trace` | `f=<frame> pc=<pc> reason1=<hex> reason2=<hex>`. |
| `--kprint` | Decoded characters; CR/LF become newlines; control characters below space are skipped. |
| `--kprint-pc` | `<pc> <byte> lr=<lr> sp=<sp> <8 stack words>`. |
| `--watch-lowmem` | `f=... pc=... addr=... value=... size=... r0=... r1=... r2=... r3=... sp=... lr=... stack=<6 words>caller=<frames>`. |
| `--cel-trace` | `cel <n> <kind> ccb=... next=... flags=... pre0=... pre1=... data=... bpp=... size=WxH pos=... h=... v=... hd=... clip=... src=... dst=...`; plus `progress`, `arb`, `ccbdata`, `done` lines. |
| `--pbus-trace` | `f=<frame> pbus=<32 hex chars>`. |
| `--progress` | stderr: `frame <n> pc=... dsp=... run=... sema=... audio=...` plus autopilot fields. |
| `--dump-ram` | Raw bytes from CPU-visible RAM. |
| `--dump-dsp` | `<prefix>.imem.bin` (1024 words) and `<prefix>.dmem.bin` (2048 words), little-endian 16-bit. |
| `--frame-out` | PNG if the extension is `.png`, otherwise BMP. |
| `--hardware-dump` | Hardware inspector JSON snapshot. |
| `--capture-dir` | `f%06d.png` at frame multiples of `--capture-every`. |
| `--wav-out` | 44.1 kHz, 16-bit, stereo RIFF/WAVE. |
| `--state-out` | Native `.tdos` save state. |
| `--gl-probe` | JSON report; see [`Video.md`](Video.md). |

---

## 14. Examples

### Boot and capture a frame

```powershell
dotnet run --project src/FiveDo.Cli -- run game.cue --bios panafz1.bin `
  --frames 600 --frame-out artifacts/frame.png --json
```

### Capture 10 seconds of audio and analyze it

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --audio wav --wav-out artifacts/capture.wav --json

dotnet run --project src/FiveDo.Cli -- audio analyze artifacts/capture.wav --json
```

### Live OpenAL playback paced at the audio clock

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 600 --audio openal --volume 0.5 --realtime
```

### Load a state, apply a script, save a new state

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --state-in artifacts/race.state --frames 1200 `
  --input-script docs/scripts/lem-fun4-dpad.txt --script-base state `
  --state-out artifacts/after.tdos --json
```

### Trace a stuck READ_ID wait

```powershell
dotnet run --project src/FiveDo.Cli -- trace game.chd --bios panafz1.bin `
  --frames 40000 --trace-frames 2 --stop-cd 0x83 --count 200000 `
  --out artifacts/trace.txt --dump-ram artifacts/ram.bin --dump-dsp artifacts/dsp
```

### Inspect a state and its slot metadata

```powershell
dotnet run --project src/FiveDo.Cli -- state inspect artifacts/states/9F7D72BC/slot-00.tdos --json
dotnet run --project src/FiveDo.Cli -- state slots artifacts/states --count 10 --json
```

### Disassemble a RAM dump

```powershell
dotnet run --project src/FiveDo.Cli -- disasm artifacts/ram.bin `
  --offset 0x12380 --count 64 --base 0x12380
```

---

## 15. Limitations and gotchas

- `run --audio openal` on a machine with no device logs a waiting notice and runs
  silently until an endpoint appears; it does not fail the run. A missing
  `--audio-device` falls back to the default device and retries the configured one.
- `--realtime` is pacing only; without it, live OpenAL audio is a short burst.
- `--capture-dir` does nothing unless `--capture-every` is greater than zero.
- `--frame-out` and captures use the CPU assembler, not the selected GPU filter.
- `fs` reads the 3DO Opera file system from ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS, CCD, ZIP, and 7z images. A
  malformed volume/directory record fails with a clear parse error; `disc dump`
  remains available for raw sector inspection.
- `trace` and `disasm` have no JSON output.
- `state inspect`/`state slots` JSON is PascalCase; all other CLI JSON is camelCase.
- `--watch-start`, `--watch-end`, `--stop-pc`, `--stop-cd`, `--dump-ram-offset`, and
  `--base` are hexadecimal even without `0x`; do not pass a decimal address expecting
  decimal interpretation.
- `--poke` writes raw RAM bytes once, bypassing the MMIO map; it is a diagnostic tool.
  For persistent per-game cheats use `--cheat`, `--cheat-code`, or the `cheat`
  commands. See [`Cheats.md`](Cheats.md).
- A save state records the BIOS hash and disc hash, but the current loader only warns
  on a BIOS/emulator-version mismatch; it does not reject a different disc. See
  [`SaveStates.md`](SaveStates.md).

---

## 16. Full-collection sweep

`tools/compat-sweep.ps1` wraps `run` for the local collection. It starts a fresh CLI
process per disc, uses a fresh NVRAM image, records `result.json`/`stderr.txt`/`frame.png`,
enforces a timeout, and writes `summary.csv`/`summary.md`.

```powershell
# Smoke test
pwsh -File tools/compat-sweep.ps1 -Limit 2 -Frames 3000 -OutDir artifacts/compat-smoke

# Full collection, resume-safe
pwsh -File tools/compat-sweep.ps1 -Frames 3000 -Resume -OutDir artifacts/compat

# High-resolution pass
pwsh -File tools/compat-sweep.ps1 -Frames 3000 -HighRes -OutDir artifacts/compat-highres
```

The sweep uses the same `run --json` fields documented in §3, plus image metrics from
the final CPU-assembled PNG. See [`CompatibilitySweep.md`](CompatibilitySweep.md) for
status definitions and triage, and
[`GameCompatibilityList.md`](GameCompatibilityList.md) for the per-title matrix.
