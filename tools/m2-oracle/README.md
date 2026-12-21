# M2 oracle harness

This directory documents the local MAME oracle setup for the 3DO M2 research track.
MAME is the primary behavioral oracle; MiSTer is a secondary behavioral reference only.
No ROMs, BIOS images, CHDs, or captured game content are committed to the repository.

## Pinned references

- MAME: `References/mame` at `5f27a4278175a8709b4dfb9efb4ea04b6616ba40` (BSD-3 files
  only for porting; the whole MAME tree is not linked or shipped).
- Konami M2 MiSTer: `References/Arcade-KonamiM2_MiSTer` at
  `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea` (GPL-3 behavioral reference only).

## Local media observed

- Arcade ROM ZIPs in `G:\MAME\MAME Roms`: `polystar`, `totlvice`, `btltryst`,
  `heatof11`, `evilngt`, `hellngt` (plus regional Total Vice sets using parent ROMs).
- Arcade CHDs in `G:\MAME\MAME CHDs`: `polystar/623jaa02.chd`,
  `totlvice/639eba01.chd` (EBA) and the regional sets, `btltryst/636jac02.chd`,
  `heatof11/703eaa02.chd`, and `evilngt/810eaa02.chd` + `810uba02.chd`.
- Home/prototype software-list CHDs in
  `G:\MAME\MAME Software List CHDs\3do_m2`: `imsarcng`, `olds` disc 2, and
  `shootr2d`. These are not Konami arcade discs and have no working MAME machine.
- `G:\MAME\MAME Bios Devices\3dobios.zip` (and the copy in `MAME Roms`) contains the
  original 3DO BIOS images (`goldstar.bin`, `panafz1.bin`, `panafz10.bin`,
  `sanyotry.bin`). It is not the M2 home BIOS.
- The M2 home BIOS `fz35_jpn.bin` (1,048,576 bytes, CRC `e1c5bfd3`, SHA1
  `0a3e27d672be79eeee1d2dc2da60d82f6eba7934`, SHA256
  `7845d23b2b2d8be60e1117e1c21408c4e1dfd8ca11c292279e3ab9a8185c67bd`) was located in
  `C:\Users\HomePC\Desktop\3DO_M2\3do_m2.zip` and verified against MAME's `3do_m2`
  ROM definition. Copies are placed in `G:\MAME\MAME Roms\3do_m2.zip` and
  `G:\MAME\MAME Bios Devices\3do_m2.zip`. MAME's `3do_m2` machine remains a disabled
  `CONS` stub, so the home prototypes still need a home machine model.

## MAME oracle build

The oracle must be an external local build; it is not part of 5DO and is not
shipped. Build the pinned MAME with the debugger enabled, or use an equivalent
local MAME build that includes the debugger:

```sh
cd References/mame
make -j$(nproc) DEBUG=1 SUBTARGET=mame
```

On Windows, build in an MSYS2 environment with the same pinned source tree, or
use a local MAME build whose version matches the pinned source. Keep the build
outside `src/` and do not commit it.

## Capture checklist

1. Verify MAME sees the sets without loading copyrighted data into the repo:

   ```sh
   mame -rompath 'G:\MAME\MAME Roms' -hashpath 'G:\MAME\MAME Roms' -verifyroms polystar
   mame -rompath 'G:\MAME\MAME CHDs' -rompath 'G:\MAME\MAME Roms' polystar
   ```

2. Generate a power-on CPU trace for `polystar` with the MAME debugger and the
   pinned source's memory map. The trace format is the project's own choice:
   register snapshot before each instruction, instruction word, and every data
   access (address, width, value). Keep captures local or gitignored.
3. Generate per-frame CPU traces for CPU1 and CPU2 at the boot/title checkpoints
   chosen for the first differential test.
4. Capture reference screenshots and frame checkpoints from the same runs, using
   the `polystar` `set_ntsc` raster (768x262 full raster, 640x240 visible at
   `(126, 20)`).
5. Record the capture commands, MAME build identity, hashes, and frame numbers in
   the research notes. Captures containing game content stay local.

The current workspace has no `mame.exe`/`mamedbg.exe` on `PATH` or under `G:\MAME`;
the M0 scaffolding and synthetic tests are complete, while the first real MAME
trace/screenshot capture remains pending until a debugger-capable MAME build is
available.

## M0 scaffolding status

- `src/FiveDo.M2` contains the first M2 core library scaffolding: constants,
  big-endian memory/bus interfaces and router, state interfaces/section IDs,
  raw-frame interfaces, and input snapshot types.
- `tests/FiveDo.Tests/M2` contains synthetic round-trip and validation tests and
  runs without copyrighted data.
- The next implementation milestone is M1 (PowerPC 602 interpreter), using the
  first boot trace produced by this harness.
