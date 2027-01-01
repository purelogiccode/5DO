# Third-Party Notices

This file records the projects and licenses that influence or ship with 5DO. It is updated as dependencies are added.

## Emulation reference

### FreeDO

- Source: `References/freedo-master`, `References/4DO-master/FreeDOCore`
- Website: `www.freedo.org`
- Authors: Alexander Troosh, Maxim Grishin, Allen Wright, John Sammons, Felix Lazarev
- License: modified GNU LGPL with additional restrictions. Non-commercial use requires full credits; commercial use requires the owners' approval. See the original source headers and [`docs/Licensing.md`](docs/Licensing.md).

### 4DO

- Source: `References/4DO-master`
- Web: <https://fourdo.com>
- Project license: GNU General Public License version 2.0 (GPLv2), as stated on
  the 4DO download page and its SourceForge project metadata. The FreeDO-derived
  core retains the FreeDO modified GNU LGPL upstream terms.
- The embedded game database (`src/FiveDo.Storage/Data/GameDatabase.xml`) is a
  separate GPL-2.0 data component derived from the 4DO project. The complete
  GPL-2.0 text ships in [`docs/GPL-2.0.txt`](docs/GPL-2.0.txt). The 5DO-generated
  records and extension fields in that file are contributed under the same
  GPL-2.0 terms. The database is read at runtime and is not linked into the
  emulator code.
- This project is a C# port/derivative of the FreeDO/4DO emulation core and preserves attribution.

### Opera (opera-libretro)

- Source: `References/opera-libretro-master`
- Used as the primary behavioral reference for new compatibility work. The C# port
  remains FreeDO/4DO-based; Opera is used to trace structure, comments, and hardware
  behavior for fixes added after the initial port.

### MAME (3DO M2 BSD-3-Clause source files)

- Source: `mamedev/mame` commit `5f27a4278175a8709b4dfb9efb4ea04b6616ba40`
  (2026-12-18). The MAME tree as a whole is GPL-2.0-or-later; only files carrying
  `// license:BSD-3-Clause` in their headers were ported or used as source material.
- Copyright holders noted in the audited headers include Phil Bennett, Aaron Giles,
  R. Belmont, smf, and other MAMEdev contributors; the BSD-3-Clause permission terms
  apply to the adapted portions.
- Use: the pure C# `FiveDo.M2` 3DO M2 sibling core ports behavior and adapted code
  from MAME's Konami M2 driver, Bulldog BDA/VDU/TE/CDE/MPEG, PowerPC 602 core, DSPP,
  ATAPI/CR589 and CD helpers, EEPROM/timekeeper, and YMZ280B/DAC/CD-DA sound devices.
  No MAME binary, source tree, or GPL-only file is linked or shipped. The full
  attribution, file list, and BSD-3-Clause license text are in
  [`docs/M2-Notices.md`](docs/M2-Notices.md), which is copied into every bundle.
- Behavioral references only: the GPL-3.0-or-later `Arcade-KonamiM2_MiSTer` core and
  Portfolio OS v3.0 documentation were used for hardware behavior and test oracles;
  no GPL-3 RTL/helper code or Portfolio OS source is translated into or distributed
  with 5DO. User-supplied M2 ROM ZIPs/BIOS/discs are not included.

## RetroAchievements

### rcheevos

- Source: <https://github.com/RetroAchievements/rcheevos> (pinned reference
  `rcheevos` 12.4.0 in `..\CSharp_RetroAchievementsSharp\References\rcheevos-12.4.0`).
- License: MIT.
- Use: `FiveDo.Achievements/Rcheevos` is a C# port of the condition, trigger, value,
  leaderboard, rich-presence, formatting, and runtime containers; `ThreeDoHasher` is a
  port of `src/rhash/hash_disc.c` (`rc_hash_3do`). The port keeps the upstream state
  machine, constants, and evaluation order so achievement definitions behave like the
  original engine. The API request shapes in `RetroAchievementsClient` follow rcheevos'
  `rc_api_*` helpers.
- The GPL-2.0-or-later `RetroAchievementsSharp` hashing package was used only as an
  external parity oracle. It is not linked into 5DO; the in-tree 3DO hash comes from the
  MIT rcheevos source so it remains compatible with the project's FreeDO modified LGPL.
- RetroAchievements is a separate service with its own terms. 5DO is not affiliated with
  or endorsed by RetroAchievements.org.

## Shader algorithms

### xBR-lv2 (Hyllian)

- Source algorithm: Hyllian (sergiogdb@gmail.com), xBR-lv2, as published in the
  libretro `glsl-shaders` collection.
- License: MIT.
- Use: the opt-in `VideoFilter.Xbr` 4x edge-directed pass in
  `FiveDo.Video.OpenGL/Shaders.cs`, `FiveDo.Video.Vulkan/Xbr.frag`, and
  `FiveDo.Video.Direct3D/Shaders.cs`. The shader was adapted to the emulator's
  native-resolution palette output and uniform layout; the copyright and permission
  notice is preserved in the shader comments.

### MMPX (Morgan McGuire, Mara Gagiu)

- Source algorithm: Morgan McGuire and Mara Gagiu, "MMPX Style-Preserving
  Pixel Art Magnification" (Journal of Computer Graphics Techniques, 2021).
- License: MIT.
- Use: the opt-in `VideoFilter.Mmpx` 2x pass in
  `FiveDo.Video.OpenGL/Shaders.cs`, `FiveDo.Video.Vulkan/Mmpx.frag`,
  `FiveDo.Video.Direct3D/Shaders.cs`, and the CPU reference
  `FiveDo.Video/MmpxFilter.cs`. The copyright and MIT permission notice is
  preserved in the shader and filter comments.

### FidelityFX Super Resolution 1.0 (AMD)
- Source algorithm: Advanced Micro Devices, Inc., FidelityFX FSR 1.0 (`ffx_fsr1.h`,
  v1.20210629).
- License: MIT.
- Use: the opt-in `VideoFilter.Fsr` presenter path in
  `FiveDo.Video.OpenGL/Shaders.cs`, `FiveDo.Video.Vulkan/FsrEasu.frag`/`FsrRcas.frag`,
  and `FiveDo.Video.Direct3D/Shaders.cs`. The EASU and RCAS passes are adapted to the
  emulator's two-stage presenter and use integer texel taps. The AMD copyright and MIT
  permission notice is preserved in the shader comments. FSR 2/3 and DLSS are not
  used because they require motion vectors and engine integration that a 3DO
  framebuffer does not provide.
- FSR 1.0 is a spatial post-process only; it does not change emulated output.

### OpenAL Soft

- Version: 1.23.1, bundled through `Silk.NET.OpenAL.Soft.Native` 1.23.1.
- License: GNU Library General Public License 2.0 or later
  (LGPL-2.0-or-later); the complete text is in
  [`docs/OpenAL-Soft-COPYING.txt`](docs/OpenAL-Soft-COPYING.txt).
- Copyright: OpenAL Soft is Copyright (C) 1999-2007 by authors and is
  distributed under the LGPL-2.0-or-later.
- Use: the native OpenAL runtime loaded by `FiveDo.Audio` for live playback.
  The binary is unmodified. Windows ships `soft_oal.dll` and `OpenAL32.dll`
  (the same binary under the loader name); Linux ships `libopenal.so`; macOS
  ships `libopenal.dylib`.
- Source offer and relinking instructions: [`docs/OpenALSoft.md`](docs/OpenALSoft.md).
  The corresponding source is the unmodified upstream 1.23.1 release
  (<https://github.com/kcat/openal-soft>); 5DO also offers the complete source
  on request through the project issue tracker. The library is dynamically
  loaded, so users may replace it with a compatible build without rebuilding 5DO.

### Microsoft Visual C++ Redistributable (Windows bundle)

- Files: `vcruntime140.dll` and `msvcp140.dll` (plus the x64-only
  `vcruntime140_1.dll` helper), copied app-local beside the Windows apphosts.
- Copyright: Microsoft Corporation.
- License: Microsoft Visual Studio redistributable terms; the files are deployed
  app-local under the redistribution terms that accompany Visual Studio
  (<https://visualstudio.microsoft.com/license-terms/>). They are not covered by
  this project's licence.
- Use: OpenAL Soft's Windows build imports this runtime. The .NET runtime does not
  provide it, so the bundle carries the target-architecture copies to work on a clean
  Windows image without `vc_redist.*.exe`. See
  [`docs/OpenALSoft.md`](docs/OpenALSoft.md) §1.

### Vulkan Loader and MoltenVK (macOS arm64 bundle)

- Version: Vulkan Loader 1.4.363 and MoltenVK 1.4.x (Homebrew `vulkan-loader` and
  `molten-vk` at build time).
- License: Apache License 2.0; the complete texts are in
  [`docs/Vulkan-Loader-LICENSE.txt`](docs/Vulkan-Loader-LICENSE.txt) and
  [`docs/MoltenVK-LICENSE.txt`](docs/MoltenVK-LICENSE.txt).
- Copyright: The Khronos Group Inc. and contributors; MoltenVK is Copyright (c)
  2015-2026 The Brenwill Workshop Ltd.
- Use: `libvulkan.1.dylib` and `libMoltenVK.dylib` are copied unmodified beside the
  macOS arm64 executables, with a generated `MoltenVK_icd.json` that points the loader
  at the bundled ICD. They are not used on Windows, Linux, or unsupported macOS targets.
- Source: <https://github.com/KhronosGroup/Vulkan-Loader> and
  <https://github.com/KhronosGroup/MoltenVK>.

### MoonSharp

- Package: `MoonSharp` 2.0.0.
- License: 3-clause BSD.
- Use: the sandboxed Lua interpreter in `FiveDo.Scripting` for deterministic TAS input
  authoring. Scripts run under MoonSharp's hard sandbox preset and emit controller
  entries; no Lua code or MoonSharp source is modified. MoonSharp is not used on the
  emulation hot path.

### Serilog

- Packages: `Serilog` 4.4.0, `Serilog.Sinks.Console` 6.1.1, and
  `Serilog.Sinks.File` 7.0.0.
- License: Apache-2.0.
- Use: structured logging in `FiveDo.Diagnostics.Logging`. The rolling file,
  stderr console, in-memory viewer, and asynchronous bug-report sinks all consume
  the same Serilog event stream. No Serilog source is modified.

### HQx (Maxim Stepin, Cameron Zemek)

- Source: `References/4DO-master/FreeDOCore/Filters/hq2x.cpp`, `hq3x.cpp`,
  `hq4x.cpp`, and `hqx_common.h`.
- Authors: Maxim Stepin (maxst@hiend3d.com), Cameron Zemek (grom@zeminvaders.net).
- License: GNU Lesser General Public License 2.1 or later.
- Use: the opt-in `VideoFilter.Hqx`/`Hqx3x`/`Hqx4x` filters in
  `FiveDo.Video/HqxFilter.cs` and the generated `FiveDo.Video/HqxRules.cs`
  table. The interpolation helpers and table structure are ported; the
  original copyright and license notice is preserved in the source header.
  The filters are opt-in and can be removed from a distribution that cannot
  comply with the LGPL.

## Disc-image libraries

### MDSSharp

- Package: `MDSSharp` 1.3.2 (<https://www.nuget.org/packages/MDSSharp>).
- License: MIT.
- Use: parses Alcohol 120% `.mds` descriptors and prepares the `.mdf`/split/MDX data
  for the shared CUE reader in `FiveDo.Storage/MdsDiscImage.cs`. The package is pure
  managed code with no native dependency.

### CCDSharp

- Package: `CCDSharp` 1.0.4 (<https://www.nuget.org/packages/CCDSharp>).
- License: MIT.
- Use: parses CloneCD `.ccd` descriptors and generates the CUE used by
  `FiveDo.Storage/CcdDiscImage.cs`. The optional `.sub` file is ignored because the
  3DO CD-ROM device does not need subcode. The package is pure managed code with no
  native dependency.

## Runtime and build dependencies

| Dependency | Purpose | License / status |
|---|---|---|
| .NET 11 / runtime | Platform; **embedded in the self-contained single-file apphosts** | MIT |
| Avalonia UI | Desktop frontend | MIT |
| Avalonia.Desktop / Themes.Fluent / Fonts.Inter | Desktop frontend | MIT |
| CommunityToolkit.Mvvm | ViewModels | MIT |
| Microsoft.Extensions.DependencyInjection | Frontend composition | MIT |
| System.CommandLine | CLI parsing | MIT |
| Serilog / Serilog.Sinks.Console / Serilog.Sinks.File | Structured logging, console, and rolling-file sinks | Apache-2.0 |
| MoonSharp 2.0.0 | Sandboxed Lua input scripting for TAS movies | BSD-3-Clause |
| xUnit | Tests | Apache-2.0 |
| Microsoft.NET.Test.Sdk | Tests | MIT |
| coverlet.collector | Coverage | MIT |
| BenchmarkDotNet | Benchmarks | MIT |
| Silk.NET.Vulkan 2.23.0 + Silk.NET.Vulkan.Extensions.KHR/EXT 2.23.0 | Optional Vulkan backend, native Win32/X11/Metal swapchain, and `--vk-probe`/`--vk-window-probe` | MIT |
| Vortice.Direct3D11 3.9.0 + Vortice.DXGI 3.9.0 + Vortice.D3DCompiler 3.9.0 | Optional Direct3D 11 presenter, DXGI swapchain, and runtime HLSL compilation; SharpGen.Runtime is a transitive dependency | MIT |
| XenoAtom.ShaderCompiler.Build 2.0.0 | Build-time GLSL-to-SPIR-V compilation for the Vulkan backend; not distributed at runtime | BSD-2-Clause |
| Vulkan Loader 1.4.363 (macOS only) | `libvulkan.1.dylib` bundled beside the macOS arm64 app | Apache-2.0 |
| MoltenVK 1.4.x (macOS only) | `libMoltenVK.dylib` and `MoltenVK_icd.json` bundled beside the macOS arm64 app | Apache-2.0 |
| Silk.NET.OpenAL 2.23.0 | Desktop audio bindings | MIT |
| Silk.NET.OpenAL.Soft.Native 1.23.1 | Native OpenAL Soft runtime bundled beside the CLI/frontend (win-x64/win-arm64/win-x86, linux-x64/linux-arm64, osx-x64/osx-arm64); `soft_oal.dll` is copied as `OpenAL32.dll` on Windows | MIT wrapper for OpenAL Soft; OpenAL Soft itself is LGPL-2.0-or-later. The notice, source offer, relinking rights, and license text ship in [`docs/OpenALSoft.md`](docs/OpenALSoft.md) and [`docs/OpenAL-Soft-COPYING.txt`](docs/OpenAL-Soft-COPYING.txt). |
| OS XInput / Linux evdev | Gamepad input (optional, no bundled native library) | OS API; no third-party runtime dependency |
| CHDSharp 1.7.10 | CHD disc images (v1) | MIT + LGPL-2.1 component; pure C#, no native dependency. Package license reviewed for the 1.19.0 dependency set and rechecked for 1.25.0 through 1.28.3. |
| MDSSharp 1.3.3 | Alcohol MDS/MDF and MDS v2/MDX disc images | MIT; pure managed, no native dependency. |
| CCDSharp 1.0.5 | CloneCD CCD/IMG/SUB disc images | MIT; pure managed, no native dependency. |
| SharpCompress 1.0.0 | ZIP/7z disc containers (ISO/BIN/CUE+BIN) | MIT; pure C#, no native dependency. |
| FFmpeg (optional, not bundled) | H.264/AAC MP4 recording through a separate executable; the desktop and `5do ffmpeg install` can download a pinned build on request | GPL-2.0-or-later for the pinned builds because they include libx264 (FFmpeg is LGPL-2.1-or-later without GPL components). Downloaded from the `eugeneware/ffmpeg-static` `b6.1.1` release: gyan.dev Windows, johnvansickle Linux, eugeneware macOS. 5DO does not redistribute it. |
| 4DO game database | Game IDs and fix flags | **GPL-2.0.** Separate data component derived from the 4DO project's `GameDatabase.xml`; complete text in [`docs/GPL-2.0.txt`](docs/GPL-2.0.txt). The 5DO-generated records and extension fields are under the same terms. Read at runtime, not linked into the emulator code. |

## Project license

5DO is distributed under the **FreeDO modified GNU LGPL**. The root
[`LICENSE`](LICENSE) reproduces the FreeDO notice verbatim, includes the GNU LGPL 2.1
text, and records the additional project terms. The FreeDO additional terms take
precedence where they conflict with the LGPL.

The 2026-11-25 `REL-13` review retained those terms. The emulator core is a
derivative of FreeDO/4DO/Opera, and the project is non-commercial donationware,
so replacing the upstream restrictions would require written rights-holder
permission or a clean-room reimplementation. Neither has been secured for this
release. The 4DO game database is a separate GPL-2.0 data component with its
complete license text in [`docs/GPL-2.0.txt`](docs/GPL-2.0.txt); it is not
linked into the emulator code.

Release builds are **donationware**: non-commercial, source-available, and funded by
voluntary donations rather than sales. Commercial use requires prior written approval
from the FreeDO rights holders; the owner/legal sign-off is tracked in
[`docs/ReleaseLegalReview.md`](docs/ReleaseLegalReview.md). Donations do not grant a
license or commercial rights. Keep the FreeDO/4DO/Opera attribution intact.

Official Debian/Ubuntu/Fedora/openSUSE archives and Flathub remain **not eligible**
under the retained non-commercial terms. Direct downloads and the optional
self-hosted mirror tooling are the supported Linux paths.

## Assets and content

- No BIOS ROMs, game discs, screenshots of copyrighted games, or other 3DO content are included.
- The UI uses original artwork or permissively licensed assets only.
- Test fixtures are synthetic unless explicitly marked as user-provided.

## Disclaimer

"3DO", "Panasonic", and "GoldStar" are trademarks of their respective owners. This project is not affiliated with or endorsed by them.

This notice is not legal advice. Verify every dependency's license before distributing binaries.
