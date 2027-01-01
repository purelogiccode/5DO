# 3DO M2 Sibling Core Notices

This file records the third-party attribution and reference boundaries for the
`FiveDo.M2` 3DO M2 sibling core shipped in 5DO.

## MAME (BSD-3-Clause source files)

The pure C# `FiveDo.M2` core is an original C# implementation whose behavior was
studied against and ported from audited **BSD-3-Clause** MAME source files from the
pinned MAME snapshot `mamedev/mame` commit
`5f27a4278175a8709b4dfb9efb4ea04b6616ba40` (2026-12-18):

- Konami M2 driver (`src/mame/konami/konamim2.cpp`)
- BDA / VDU / CDE / MPEG (`src/mame/konami/3dom2.cpp`, `3dom2.h`)
- Triangle Engine (`src/mame/konami/3dom2_te.cpp`, `3dom2_te.h`)
- PowerPC 602 and PPC core (`src/devices/cpu/powerpc/ppc*.cpp`, `ppc*.h`)
- DSPP core (`src/devices/cpu/dspp/dspp*.cpp`, `dspp*.h`)
- ATAPI / CR589 and CD media helpers (`src/devices/bus/ata/*`, `src/devices/machine/t10mmc.*`, `src/lib/util/cdrom.cpp`)
- EEPROM and timekeeper devices (`src/devices/machine/eepromser.*`, `timekpr.*`)
- Sound devices (`src/devices/sound/ymz280b.*`, `dac.*`, `cdda.*`)

The MAME tree as a whole is distributed under the GNU General Public License; only
files carrying `// license:BSD-3-Clause` in their headers were used as source
material, and no MAME binary, source tree, or GPL-only file is included in 5DO or its
release bundles. Copyright notices and license headers are preserved in the adapted
C# sources; copyright holders noted in the audited MAME headers include Phil
Bennett, Aaron Giles, R. Belmont, smf, and other MAMEdev contributors.

The BSD-3-Clause permission terms applying to those adapted portions are reproduced
below:

```text
Copyright (c) 1997-2026 MAMEdev and contributors

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

1. Redistributions of source code must retain the above copyright
   notice, this list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright
   notice, this list of conditions and the following disclaimer in the
   documentation and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS
IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED
TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A
PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED
TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR
PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF
LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING
NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Behavioral references only

- **Arcade-KonamiM2_MiSTer** (`decoryah/Arcade-KonamiM2_MiSTer`, commit
  `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea`, GPL-3.0-or-later) was used only as a
  behavioral reference, hardware-notes source, and test oracle. Its GPL-3 RTL,
  reference models, scripts, and helper C++ are not translated into `FiveDo.M2` and
  are not distributed in 5DO; the MPEG-1 decoder is an independent C# implementation.
- **Portfolio OS v3.0** documentation and the MIT-licensed IMSA recomp documentation
  (commit `6147f7659acb1ca5f73b7e934f8e336c9e85c292`) were used as behavioral and
  format references only; no Portfolio OS source, runtime code, or game assets are
  included.
- **3DO M2 media** (ROM ZIPs, FZ-35S BIOS, CHDs, ISOs, and prototype discs) is not
  included in 5DO or its release bundles. Users must supply their own legally
  obtained media; media-gated tests skip cleanly when it is absent.

## Trademarks

"3DO", "Panasonic", "GoldStar", "Konami", "M2", "MAME", and "MiSTer" are trademarks
or names of their respective owners. 5DO is not affiliated with or endorsed by them.
