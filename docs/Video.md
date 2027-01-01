# Video and GPU Presenters

This document describes how 5DO turns MADAM/VDLP output into a window image: the
frame data model, the CPU accuracy oracle, the two-stage GPU presenter, every filter
(including FSR 1.0), backend selection, vsync, screenshots, the GPU probe, and known
limitations.

Source map:

| Area | Files |
|---|---|
| VDLP parser | `src/FiveDo.Video/Vdlp.cs` |
| Frame model | `src/FiveDo.Core/VdlFrame.cs`, `VdlLine.cs`, `FrameBuffer.cs` |
| Field handling | `src/FiveDo.Video/InterlaceProcessor.cs` |
| CPU assembler | `src/FiveDo.Video/FrameAssembler.cs`, `GpuPalette.cs` |
| GPU uploader | `src/FiveDo.Video/VdlFrameUploader.cs` |
| Mailbox | `src/FiveDo.Video/VdlFrameMailbox.cs` |
| Viewport/aspect | `src/FiveDo.Video/ViewportCalculator.cs` |
| CPU fallback | `src/FiveDo.Video/CpuVideoRenderer.cs` |
| GPU presenter | `src/FiveDo.Video.OpenGL/OpenGlRenderer.cs`, `Shaders.cs` |
| Optional Vulkan presenter | `src/FiveDo.Video.Vulkan/VulkanOffscreenRenderer.cs`, `Frame.vert`, `Palette.frag`, `Scale.frag`, `Xbr.frag`, `Hqx.frag`, `Mmpx.frag`, `FsrEasu.frag`, `FsrRcas.frag` |
| Optional Direct3D 11 presenter | `src/FiveDo.Video.Direct3D/Direct3D11Renderer.cs`, `Shaders.cs` |
| Filters | `src/FiveDo.Video/HqxFilter.cs`, `MmpxFilter.cs`, `HqxRules.cs`, xBR/MMPX/FSR shader bodies (OpenGL, Vulkan, and Direct3D 11) |
| Capabilities/vsync | `OpenGlCapabilities.cs`, `SwapInterval.cs` |
| Avalonia surface | `src/FiveDo.Frontend.Avalonia/Controls/VideoSurface.cs` |
| GPU probes | `src/FiveDo.Frontend.Avalonia/GlProbeWindow.cs`, `GlProbeOptions.cs`, `VkProbeRunner.cs`, `VkProbeOptions.cs` |

---

## 1. Resolution and frame model

The 3DO renders at **320x240** (NTSC, 4:3) in the default mode. Wider VDLP bitmap
modes are parsed as **384, 512, 640, or 1024** pixels per line. The
**high-resolution** mode (`--high-res`, Settings > Emulation, or
`EmulatorTuning.HighResolution`) is enabled by default for new desktop settings and
presents a line-doubled **640x480** frame. The CEL
X coordinate is 640-wide, but the source remains 240 lines; see the limitation below.

`VdlFrame` contains:

- `SourceWidth`, `SourceHeight`: visible dimensions.
- `Lines`: up to 576 reusable `VdlLine` objects (240/288 visible field lines, 480/576
  woven lines, or 480 high-resolution lines).
- `VdlLine`:
  - `Width`: valid pixels in this line.
  - `Pixels` / `PixelBuffer`: up to 1280 indexed 16-bit pixels.
  - `ClutB/G/R`: 32 entries per component.
  - `OutControl`, `ClutDma`, `Background`.

The frame object is reused every frame; the host must copy it before handing it to
another thread (`VdlFrameMailbox` does this).

### VDLP

`Vdlp` parses the display list in VRAM, exactly like FreeDO's `vdlp.cpp`:

- VRAM is read at `(addr & 0xFFFFF) + 2 MB`.
- The current display-list entry selects a control/background/CLUT-DMA command.
- A zero display-list word is a stop: the previous control word and bitmap are
  retained, so the remaining visible lines repeat the last entry
  (`opera_vdlp.c`: `if(!entry) return;`).
- Bitmap lines copy indexed pixels from the previous/current bitmap, honoring
  `Modulo` (320/384/512/640/1024).
- The line's CLUT is copied into the `VdlLine`.
- At the V1 line, the machine sets the frame source dimensions and presents.

High-resolution mode has two paths. The legacy `--high-res` option
(`EmulatorTuning.HighResolution`) is presentation-only: the guest machine, CEL
coordinates, VRAM, CPU bitmap reads, and SPORT behavior are identical to native, and
`Vdlp` samples each native line to the region's double-width frame (640 pixels for
NTSC/PAL1, 768 for PAL2) and emits it twice. For native-width modes that is an exact 2x
nearest-neighbor enlargement; wider modes are resampled instead of cropped. This path
cannot crop content or corrupt video planes, so it is safe for every title.

The opt-in **true 2×** mode (`--true-2x`, Settings > Emulation > True 2x CEL fields,
`EmulatorTuning.TrueHighResolution`, or the per-game **TrueHighResolution** setting)
is the guest-visible path. For a native-width VDL mode it uses four 1 MB VRAM planes:
CEL writes select planes 0/1 for even output lines and planes 2/3 for odd output lines.
Arbitrary (3D) CEL geometry is evaluated in 640x480 space, while packed and scaled 2D
CELs expand each source pixel to a 2x2 block. Bitmap and SPORT content is mirrored into
all four planes, so it is an exact 2x nearest-neighbor view of the native line. CPU
framebuffer reads at a native address return plane 0, which is the even-column native
image; the high-resolution planes keep the odd columns for presentation.

A title that programs a **wide VDL mode** (384/512/640/1024 pixels) already addresses a
wider native bitmap. In that field the CEL rasterizer stays at native coordinates, SPORT
and CPU writes use the visible plane only, and `Vdlp` samples the native line 1:1,
resamples it to the region's 4:3 output width, and emits two output lines. This fixes the
old wide-mode behavior, which treated a 512/640-wide bitmap as four 320-wide planes and
produced a 1280-wide frame containing only the left half of each line. Road Rash's
512-wide menu/transition field exercises this path.

The four-plane CEL path also caps its source clip to the visible region width. Titles that
program the hardware clip register to 639 with a 320-pixel display no longer wrap scaled
writes into the next scanline; the native path keeps the register value. This fixed the
striped DinoPark Tycoon menu, Dragon Tycoon Edge's oversized block, and the title/native
divergence in Adventures of Captain J in the no-input captures. Titles that display a
separate 640-wide offscreen buffer through a 320-wide VDL can still diverge and are
recorded individually.

The mode is available for every title. Jurassic Park Interactive's Raptor Maze, Family
Feud, and Road Rash are the visually validated references; the 378-title corpus and the
50-title panel have paired native/true-2x evidence. Default 320x240 output and the legacy
presentation mode are unchanged.

The legacy mode is an output enlargement, not true internal 640x480 rendering. The true 2×
path is production-complete for bitmap, SPORT, wide-mode, and framebuffer-read sampling;
the remaining research item (4K internal rendering) is tracked separately. The
compatibility-safe default remains 320x240 plus output filtering.

### GPU CEL feasibility

The `VID-21` GPU CEL probe is deferred. CEL rasterization remains
software at native resolution, and the CPU rasterizer stays the accuracy oracle. The
probe added `Madam.ProfileCel`/`CelProfileStats` and `run --cel-profile`, measured a
title-dependent 0.25-34% CPU CEL share (Road Rash gameplay is the high case), and
documented why command capture, fixed-point fill rules, guest VRAM readback, and
three-backend parity make the full path an XL renderer project. See
[`GpuCelFeasibility.md`](GpuCelFeasibility.md).

### 480i/240p field handling

The 3DO VDLP and the reference cores emit one 240-line (288-line PAL) field per 59.94 Hz
(50 Hz) tick. Interlaced titles split a 480-line image across alternating fields, so
presenting every field as a full frame loses half the vertical detail and combs during
motion. `InterlaceProcessor` keeps the previous field and presents one of four modes:

| Mode | Output | Behavior |
|---|---|---|
| `Auto` | 240 or 480 lines | Detects complementary fields and weaves them; progressive content stays bob. This is the desktop default. |
| `Bob` | 240 lines | Presents each field unchanged. This is the historical behavior and the CLI/headless default. |
| `Weave` | 480 lines | Places the two fields on alternate rows of a doubled-height frame. |
| `Blend` | 240 lines | Averages the current and previous field per pixel using 15-bit direct color. |

The woven frame has half-height rows (`VdlFrame.PixelAspect = 0.5`), so the presenter
keeps the same display rectangle as the field (4:3 for the default 320x240 mode) and
integer scaling works in display space. PAL 288-line fields weave to 576 lines, the
frame-store limit. The opt-in 640x480 high-resolution mode is already progressive
line-doubled output and ignores weave/blend.

`Auto` compares the same line index in two adjacent fields with the vertical difference
inside the current field. A progressive 240p title repeats the same row in both fields,
so its temporal difference is near zero; an interlaced title puts an adjacent source row
in each field, so the temporal and vertical differences are comparable. A verdict must
persist for 12 fields before weaving starts and 30 progressive fields before it stops.
The detector is intentionally conservative; a title that still combs can be pinned to
`Weave` or `Blend` in Settings > Video or through a per-game profile. `run --json`
reports the configured mode, whether the presented frame was woven (`interlaced`), and
the detector verdict (`interlaceDetected`).

Field handling is presentation-only. It does not change guest state, input, audio, or
save states. The CLI defaults to `bob` so diagnostic frame hashes stay byte-identical to
the reference; the desktop defaults to `auto`. Select `bob` when comparing hashes,
capture a woven frame with the CPU or GPU screenshot path, and expect an explicit
`weave` capture to be 320x480 with half-height pixels.

---

## 2. CPU frame assembler (accuracy oracle)

`FrameAssembler.Assemble` is the reference for what the GPU must produce. It is used by
the CLI, headless tests, save-state thumbnails, CPU fallback, and the GPU parity probe.

For each visible pixel:

```text
pixel = line.Pixels[x]
if pixel == 0:
    B = background & 0xFF
    G = (background >> 8) & 0xFF
    R = (background >> 16) & 0xFF
else if (line.OutControl & 0x02000000) != 0 && (pixel & 0x8000) != 0:
    B = expand5(pixel bits 0..4)
    G = expand5(pixel bits 5..9)
    R = expand5(pixel bits 10..14)
else:
    B = line.ClutB[pixel & 0x1F]
    G = line.ClutG[(pixel >> 5) & 0x1F]
    R = line.ClutR[(pixel >> 10) & 0x1F]
```

`expand5(v) = (v << 3) | (v >> 2)`, matching the GLSL bit replication. The result is
BGRA8888 or RGBA8888 in a `FrameBuffer`; alpha is 255. The VDL background register is
24-bit RGB (`0xRRGGBB`); the CPU/GPU 8-bit output paths preserve all eight bits per
channel, and only a 0RGB1555 output path narrows to five bits.

**The GPU palette shader is a direct port of this algorithm**, including independent
R/G/B CLUT indices. A 320x240 `Accurate` GPU capture must match the CPU assembler
pixel-for-pixel; the probe verifies this with an FNV-1a hash and a pixel diff.

---

## 3. Two-stage GPU pipeline

The presenter deliberately separates palette expansion from output scaling:

```text
VdlFrame
  |
  +--> indexed pixel texture: R16UI, width x height
  +--> palette texture:       RGB8, 32 entries x height
  +--> line-param texture:    RG32UI, 1 x height (background, out-control)
        |
        v
Stage 1: palette expansion at native resolution (e.g. 320x240)
  -> RGB8/RGBA8 native-resolution FBO texture
        |
        v
Stage 2: scaling/filtering at output resolution (up to 4K)
  -> window / fullscreen framebuffer
```

Why two stages: a single output-resolution shader would perform palette/CLUT work for
every one of ~8.3M 4K pixels (~108x the native 320x240 pixel count). The two-stage
design performs palette work once per emulated pixel and leaves a cheap texture-filter
pass for the output.

### Uploads

`VdlFrameUploader` packs:

- `Pixels`: `ushort[1280 * 480]` (max source).
- `Clut`: `byte[32 * 3 * 480]` (R/G/B per entry per line).
- `LineParams`: `uint[2 * 480]` (background, out-control).

`OpenGlRenderer` allocates its GL 3.3/GLES 3.0-compatible texture storage with
`TexImage2D` and updates with `TexSubImage2D` (or the equivalent path) each frame.
Uniform locations, the VAO, and the present callback are cached. Steady-state
presentation performs **0 managed allocations/frame** on the measured path.

Approximate upload cost for 320x240:

- Indexed pixels: ~150 KB/frame.
- CLUT: ~23 KB/frame.
- Line params: ~2 KB/frame.

The upload is independent of output resolution.

### Mailbox

The machine reuses its `VdlFrame`, so `VdlFrameMailbox` keeps a snapshot. `Write` copies
the visible width under a short lock. `Read(destination, reader)` copies into a
caller-owned frame, releases the lock, then invokes the renderer so GPU submission
cannot stall the emulation thread. The mailbox drops stale frames rather than queueing
them; the core never waits for the GPU.

---

## 4. Filters

`VideoFilter` values and behavior:

| Filter | Stage 2 behavior | Cost / notes |
|---|---|---|
| `Accurate` | Nearest sampling, integer scaling; 1:1 at 320x240. | Accuracy oracle; matches CPU `FrameAssembler` pixel-for-pixel. |
| `Nearest` | Nearest sampling with arbitrary scale/letterbox. | Cheapest; can shimmer at non-integer scales. |
| `SharpBilinear` | Integer prescale then hardware bilinear sub-texel blend. | Default enhanced mode; crisp at integer scales, cheap. |
| `Bicubic` | Catmull-Rom 4x4 sampling at output resolution. | Opt-in; 16 taps per output pixel; smooth 3D/FMV. |
| `Crt` | Barrel distortion, scanlines, 3-pixel aperture mask, vignette, 3x3 bloom. | Opt-in; more GPU work. |
| `ArcadeCrt` | Stronger curvature, thick scanlines, RGB triad mask, phosphor fringing, warm 5x5 halation, heavy vignette. | Opt-in; heavier than `Crt` at 4K. |
| `Xbr` | GPU palette expansion, xBR-lv2 4x edge-directed pass, sharp-bilinear finish. | Opt-in; 1280x960 intermediate for 320x240; 4K WGL present 0.28/1.47 ms. |
| `Hqx` | GPU palette expansion, HQx 2x rule-table pass, sharp-bilinear finish. | Opt-in; 4K WGL present 0.23/0.32 ms, GPU 0.11 ms. |
| `Hqx3x` | HQx 3x rule-table pass, same finish. | Opt-in; 4K WGL present 0.32/0.53 ms, GPU 0.13 ms. |
| `Hqx4x` | HQx 4x rule-table pass, same finish. | Opt-in; 4K WGL present 0.25/0.45 ms, GPU 0.16 ms. |
| `Mmpx` | GPU palette expansion, MMPX 2x rule pass, sharp-bilinear finish. | Opt-in; 640x480 intermediate for 320x240; MIT attribution. |
| `Fsr` | FSR 1.0 EASU upscale to viewport, then RCAS sharpen to output. | Opt-in; two GPU passes; 4K WGL present 0.13/1.19 ms; sharpness slider. |

### Accurate / Nearest

`Accurate` uses `AspectMode`/integer scaling and nearest sampling. At a 320x240 output
it is 1:1. `Nearest` uses the same sampling but allows arbitrary scale/letterboxing.
Neither touches emulated state.

### Sharp-bilinear

The shader prescales by the integer output/source factor and clamps the sub-texel
fraction to the integer-scale region before the hardware bilinear sample. This keeps
integer scales crisp and avoids the blur of a plain bilinear stretch. It is the default
`SharpBilinear` filter.

### Bicubic

`Bicubic` samples a 4x4 source neighbourhood with Catmull-Rom weights (`a = -0.5`) and
writes the weighted sum at output resolution. It is a single-pass filter: no intermediate
target and no palette re-expansion. The 16 taps are `texelFetch` reads clamped to the
source edges; the same taps and Catmull-Rom weights are used on desktop GL, GLES,
Vulkan, and Direct3D 11.
It is a good match for 3DO's 3D and full-motion content, where sharp-bilinear can look
brittle at fractional scales; the CPU fallback implements the same weights in
`FrameScaler.ScaleBicubic`.

### CRT

The CRT shader (`uFilter == 2`) applies:

- Mild barrel distortion: `centered *= 1 + 0.055 * dot(centered, centered)`.
- Black outside the curved screen (does not stretch edge texels).
- Scanlines: `color *= 1 - uScanline * (fragY & 1)`.
- Aperture mask: 3-pixel R/G/B-ish mask, mixed by `uScanline * 0.5`.
- Vignette: `1 - 0.12 * dot(centered, centered)`.
- Bloom: 3x3 native-resolution glow around pixels above `BloomThreshold`, scaled by
  `Bloom`. Sampling the native source keeps the glow soft and resolution-independent.
  Bloom is active in both `Crt` and `ArcadeCrt` modes.

`RendererSettings.ScanlineStrength` defaults to 0.25; `Bloom` defaults to 0.35;
`BloomThreshold` defaults to 0.6. Settings exposes Bloom (and FSR sharpness); the other
values are renderer defaults.

### Arcade CRT

The `ArcadeCrt` filter (`uFilter == 4`) is the stronger old-television/arcade-monitor
preset. It shares the CRT path but adds:

- More barrel curvature (`0.10` instead of `0.055`).
- Thicker scanlines driven by both the output row and the native source row.
- A stronger RGB triad mask.
- A 0.35-texel horizontal phosphor fringe on the red and blue channels.
- A 5x5 warm halation glow around bright areas.
- A heavier vignette (`0.26` instead of `0.12`).

It uses the same **CRT bloom** setting and is available on OpenGL/GLES, Vulkan, and
Direct3D 11. The software fallback applies the scanline, mask, and vignette pass after
bilinear scaling; bloom and phosphor fringing are GPU-only.

### xBR

`Xbr` samples the GPU-expanded palette texture at native resolution, runs the xBR-lv2
4x edge-directed shader into a 4x offscreen target, then finishes with sharp-bilinear.
The earlier CPU `FrameAssembler` expansion and upload were removed on 2026-10-29; the
320x240 WGL/ANGLE captures remain top-down and within one mean channel level of the
accurate frame. If the 4x target exceeds `MaxTextureSize`, the renderer falls back to
the normal sharp-bilinear path instead of failing.

### HQx

`HqxFilter` (in `FiveDo.Video`) remains the CPU reference for Maxim Stepin's
hq2x/hq3x/hq4x (via Cameron Zemek's C port, LGPL-2.1-or-later). Both the CPU
reference and the GPU presenters use `HqxRuleTable`, a 256x32 table of packed blend
rules (three weight/index taps plus a shift and a condition index), generated from
the 4DO C++ sources by `tools/generate_hqx_rules.py`. The table matches the C++
`hq2x_32_rb`/`hq3x_32_rb`/`hq4x_32_rb` reference hashes.

Each fragment (and the CPU reference) computes the HQx pattern from the 3x3
native-resolution neighbourhood, looks up the rule for its output subpixel, and
evaluates the same integer blend. The table is uploaded once as an `RG32UI`
(OpenGL) / `R32G32_UInt` (Direct3D/Vulkan) texture. The opt-in D3D/Vulkan tests
compare all three scales against `HqxFilter.Expand` and match with 0 differing
pixels; the CPU reference hashes are the ground truth.

### MMPX

`Mmpx` is Morgan McGuire and Mara Gagiu's style-preserving 2x pixel-art filter. The
palette shader expands the native frame, an MMPX fragment pass writes a 2x target, and
the sharp-bilinear scale pass finishes into the output rectangle. The rules compare the
3x3 neighbourhood and the two-pixel diamond points, so curves, diagonals, sharp corners,
and single-pixel features survive without introducing new palette colours. The CPU
`MmpxFilter` is the reference oracle for the GPU passes and the opt-in parity tests,
and the CPU fallback also runs it before scaling into a fixed output size. The
implementation is MIT-licensed; see `THIRD-PARTY-NOTICES.md`. VDL frames are opaque
(alpha 255), so the reference luma term reduces to `r + g + b + 1`; the luminance
tie-break and triangle-tip rules stay active, and a regression test covers the
triangle-tip case.

### FSR 1.0

`Fsr` runs AMD FidelityFX Super Resolution 1.0 as two spatial passes:

1. **EASU** (edge-adaptive spatial upsampling) reads the native-resolution expanded
   texture and writes a viewport-sized FBO. It uses the output/source ratio, 12-tap
   directional/edge analysis, and a 3x3 neighborhood to reconstruct edges.
2. **RCAS** (robust contrast-adaptive sharpening) reads the EASU result and writes the
   final output rectangle. It computes per-channel lobes, clamps the lobe, and applies
   the sharpening kernel.

`RendererSettings.FsrSharpness` is 0 (soft) to 1 (maximum). The shader uniform is in
stops: `(1 - FsrSharpness) * 2`, so 1.0 gives 0 stops (maximum sharpening) and 0.0
gives 2 stops (soft). The Settings > Video slider edits this value. The shader is
adapted to GLSL 3.30 / GLSL ES 300 and is attributed to AMD under the MIT license in
`THIRD-PARTY-NOTICES.md`.

FSR is presentation-only and does not feed back into VRAM or emulation. The 4K WGL
probe measures present 0.132 ms mean / 1.191 ms p99 and GPU 0.441/0.483 ms; the
optional Vulkan backend measures present 0.604/1.303 ms and GPU 0.404/0.415 ms
(excluding the optional per-frame readback). It is opt-in and costs two GPU passes.

---

## 5. Aspect, integer scaling, and viewport

`ViewportCalculator.Compute` returns a centered destination rectangle:

- `Stretch`: full output rectangle.
- `FourThree`: target aspect 4:3.
- `FiveFour`: target aspect 5:4.
- `SixteenNine`: target aspect 16:9.
- `SixteenTen`: target aspect 16:10.
- `TwentyOneNine`: target aspect 21:9.
- `Custom`: `RendererSettings.CustomAspect` (default 4:3; the Settings UI exposes the
  enum and a custom-ratio editor).
- `Integer`: target aspect = source aspect, then integer scale with letterboxing.

`IntegerScale` also forces integer scaling when `Aspect == FourThree`. The scale is
`floor(min(maxWidth/sourceWidth, maxHeight/sourceHeight))`, at least 1. The rectangle is
centered in the output. The wider preset ratios are not integer-scaled by this option;
they fit the requested target aspect directly so 16:9 and 21:9 content fills the
intended rectangle.

The renderer clears to black before drawing, so letterbox/pillarbox bars are black.

`RendererSettings.OutputResolution` selects the final output size. `Window` follows the
physical window size; the fixed presets render the filtered image offscreen and scale it
into the window. This is output upscaling only: the emulated frame and CEL/VRAM resolution
do not change. The CPU fallback applies the same viewport policy when it scales its native
frame into a fixed output buffer.

---

## 6. Backends, capabilities, and fallback

| Backend | API / shader | Platforms | Notes |
|---|---|---|---|
| Desktop GL | OpenGL 3.3 core / GLSL 330 | Windows WGL, Linux GLX/EGL, macOS 4.1 core | Primary desktop path; `R16UI`, `usampler2D`, `texelFetch`. On Windows the WGL context/presenter runs in its own native Win32 child surface (DXGI flip-model bridge when `WGL_NV_DX_interop` is available, otherwise WGL `SwapBuffers`), separate from Avalonia's library UI swapchain. |
| GLES | OpenGL ES 3.0/3.1 / GLSL ES 300 | Windows ANGLE, other desktop GLES contexts | Same two-stage pipeline. |
| Vulkan | Vulkan 1.0 / SPIR-V 1.0 | Windows/Linux native surfaces; macOS via MoltenVK offscreen | Optional backend and probe; embedded Win32 child surface for the Windows desktop path; macOS uses offscreen Vulkan plus a bitmap readback; CPU readback fallback. |
| Direct3D 11 | Direct3D 11 / HLSL SM 5.0 | Windows 10/11 with feature level 11_0 | Optional Windows backend and probe; embedded Win32 child swapchain; OpenGL remains the default. |
| CPU | `WriteableBitmap` + `FrameAssembler` | Any | Fallback when no usable GL/GLES/Vulkan/Direct3D context; accuracy oracle. |

On Windows, `--gl-backend auto|wgl|angle|software|vulkan` selects the Avalonia rendering
mode and the game presenter:

- `auto` (default): the game uses the native Windows WGL child surface below; the
  library UI prefers WGL, then ANGLE/EGL, then software. When a local `opengl32.dll`
  injector (for example ReShade) is present next to the executable, the UI prefers ANGLE
  first so the OpenGL effect only hooks the game's WGL context.
- `wgl`: force desktop OpenGL. On Windows this uses the native WGL child surface, not
  Avalonia's `OpenGlControlBase`, so the emulated picture has its own swapchain and is
  not composited with the library UI.
- `angle`: force ANGLE/GLES through Avalonia's OpenGL control.
- `software`: force Avalonia software rendering (no GL surface).
- `vulkan`: hide the OpenGL surface and use the optional embedded Vulkan Win32 child
  surface; platforms without a Win32 surface fall back to the offscreen/readback path.
- `d3d11` (Windows): hide the OpenGL surface and use the optional embedded Direct3D 11
  Win32 child swapchain. Other platforms normalize this selection to OpenGL.

Windows native OpenGL presentation uses a click-through child HWND with its own WGL
context on a separate drawable. When `WGL_NV_DX_interop` is available, the rendered
frame is copied into a shared Direct3D 11 texture and presented through a
`DXGI_SWAP_EFFECT_FLIP_DISCARD` swapchain (`DXGI` flip model), with tearing enabled when
vsync is off. A point-sampled full-screen Direct3D 11 blit flips the shared texture into
the back buffer on each present so the bottom-up WGL framebuffer displays upright. If
interop is unavailable or fails, the surface falls back to WGL
`SwapBuffers` on the child window. A locally loaded `opengl32.dll` proxy keeps working:
the WGL drawable is an off-screen visible popup, the frame renders through
`wglSwapBuffers` so the injector can apply its effect, and the processed front buffer is
copied into the flip-model swapchain. `FIVEDO_GL_PRESENT=auto|wgl|dxgi` overrides the
selection (`wgl` forces child-window WGL `SwapBuffers`; `dxgi` requires the flip bridge
when available). The child surface is outside Avalonia's compositor, so Avalonia-drawn
overlays over the video rectangle are obscured, matching the Vulkan and Direct3D 11
child surfaces.

`GlBackendOption` also accepts aliases: `default`, `desktop`, `gl`, `angleegl`, `egl`,
`gles`, `cpu`, `vk`, `dx11`, `directx`, and `d3d`. The option is wired through `Win32PlatformOptions.RenderingMode`;
on non-Windows platforms the platform's default context selection applies.

macOS is a special case: Avalonia's backend composes with Metal and does not implement
`OpenGlControlBase`, so the OpenGL surface never initializes. The shell maps `OpenGl`,
`Vulkan`, and `Direct3D11` selections to Vulkan and creates a
`VulkanOffscreenRenderer` with `CaptureToFrame=true`; the readback is copied into the
same `WriteableBitmap` used by the CPU presenter. The macOS arm64 release bundle ships
MoltenVK and the Vulkan loader; a development build can use Homebrew
(`brew install molten-vk vulkan-loader`). Without either, the shell falls back to the
CPU presenter. `--gl-probe` is not available on macOS and
reports that immediately; use `--vk-probe` instead.

`OpenGlCapabilities.Detect` parses `GL_VERSION` and reports:

- `Api`: `OpenGl`, `OpenGlEs`, or `Cpu`.
- `MajorVersion`/`MinorVersion`.
- `MaxTextureSize` (`GL_MAX_TEXTURE_SIZE`).
- `SupportsIntegerTextures`: major >= 3 (R16UI/usampler2D/texelFetch).
- `SupportsVsync`: whether a swap-interval extension was found.
- `SupportsOpenGl33`: desktop GL only.

If GL initialization fails or the context is lost, the frontend logs the error and
switches to `CpuVideoRenderer` + `WriteableBitmap`. Calling `Initialize` again recreates
all GL objects; the frontend re-uploads the latest frame. The CPU fallback is not
expected to hit 4K60; it exists for compatibility and headless/CI use.

### Optional Vulkan backend

`FiveDo.Video.Vulkan` is an optional, offscreen Vulkan 1.0 backend. It mirrors the
two-stage pipeline with SPIR-V shaders compiled at build time:

```text
VdlFrame
  -> R16_UINT pixel texture / R8G8B8A8 CLUT / R32G32_UINT line params
  -> palette pass at native resolution
  -> optional xBR 4x pass or FSR EASU pass
  -> scale/filter pass (or FSR RCAS) at output resolution
  -> B8G8R8A8 (or R8G8B8A8) color target
  -> readback buffer
```

The desktop shell uses it when `--gl-backend vulkan` is selected. Because it renders
offscreen, the result is copied into the existing `WriteableBitmap` path; the OpenGL
presenter remains the full-performance path. The probe uses the same renderer without
Avalonia and is the recommended way to validate a Vulkan device:

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --vk-probe artifacts/vk-probe/4k-sharp.json `
  --vk-probe-size 3840x2160 --vk-probe-frames 30 --vk-probe-warmup 10 `
  --vk-probe-filter sharp-bilinear
```

Supported filters are `accurate`, `nearest`, `sharp-bilinear`, `bicubic`, `crt`,
`arcade-crt`, `xbr`, `fsr`, `hqx`/`hqx3x`/`hqx4x`, and `mmpx`. xBR runs as a 4x GPU pass over the GPU-expanded
native frame and finishes with sharp-bilinear; FSR runs EASU into a viewport-sized target,
then RCAS into the output. HQx 2x/3x/4x run as GPU rule-table passes over the
palette texture and finish with sharp-bilinear; MMPX runs a 2x GPU rule pass and finishes
the same way. The desktop Vulkan path hosts a
native Win32 child window inside the Avalonia
window, so it presents through a swapchain without CPU readback. It is still optional
and does not replace the WGL/ANGLE presenter; non-Windows platforms fall back to the
offscreen/readback path. The `--vk-window-probe` validates FIFO presentation separately.

A 320x240 `accurate` probe compares the GPU output with `FrameAssembler` and reports the
same FNV-1a hash as the OpenGL probe (`0xD6BD89C5`, 0 different pixels, no vertical flip).
On the development RTX 4070, 4K sharp-bilinear measured 0.24 ms mean / 1.06 ms p99
present and 0.075/0.091 ms GPU time, with 0 managed bytes/frame; 4K xBR measured
0.32/0.80 ms present and 0.13/0.14 ms GPU; 4K FSR measured 0.60/1.30 ms present and
0.40/0.42 ms GPU; 1080p sharp-bilinear measured 0.17/0.79 ms present, 1080p xBR
0.21/0.38 ms, and 1080p FSR 0.27/0.78 ms. GPU time excludes the optional per-frame
readback. See [`Vulkan.md`](Vulkan.md) for the full report and limitations.

### Optional Direct3D 11 backend

`FiveDo.Video.Direct3D` is an optional Windows backend. It mirrors the same two-stage
pipeline with HLSL shaders compiled at runtime:

```text
VdlFrame
  -> R16_UINT pixel texture / R8G8B8A8 CLUT / R32G32_UINT line params
  -> palette pass at native resolution
  -> optional xBR 4x pass or FSR EASU pass
  -> scale/filter pass (or FSR RCAS) at output resolution
  -> B8G8R8A8 output target
  -> DXGI flip-model swapchain (desktop) or staging readback (probe)
```

Select it with `--gl-backend d3d11` or **Settings > Video > Graphics API > DirectX 11
(Windows)**. The option is Windows-only; a persisted selection is normalized to OpenGL
on other platforms. If Direct3D initialization or presentation fails, the shell tries
OpenGL and then the CPU presenter. OpenGL remains the fresh-install default.

The offscreen probe validates device timing and CPU parity:

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --d3d-probe artifacts/d3d-probe/4k-sharp.json `
  --d3d-probe-size 3840x2160 --d3d-probe-frames 30 --d3d-probe-warmup 10 `
  --d3d-probe-filter sharp-bilinear
```

`--d3d-window-probe` presents through the native flip-model swapchain and reports
`vsyncBackend: "fifo"` when vsync is active. On the development RTX 4070, 4K
sharp-bilinear measured present p99 0.23 ms and GPU p99 0.07 ms; a 320x240 Accurate
capture matched the CPU oracle with 0 different pixels. See
[`Direct3D.md`](Direct3D.md) for the full report and limitations.

---

## 7. Vsync and presentation

`SwapInterval.TryCreate` resolves the first available platform extension from the
context's `GetProcAddress`:

1. `wglSwapIntervalEXT` (`WGL_EXT_swap_control`).
2. `glXSwapIntervalEXT` + current display/drawable (`GLX_EXT_swap_control`).
3. `glXSwapIntervalMESA` (`GLX_MESA_swap_control`).
4. `glXSwapIntervalSGI` (`GLX_SGI_swap_control`).
5. `eglSwapInterval` + current display (`EGL`).

The renderer reports `VsyncActive` and `VsyncBackend`. A missing extension is not an
error; `SupportsVsync` is false and the platform keeps its default presentation
behavior. The Windows native OpenGL child surface uses the DXGI flip-model present
interval (or WGL `SwapBuffers` when interop is unavailable); the Avalonia compositor may
pace the library window and non-Windows GL paths independently, so a requested vsync
there may not cap presentation at 60 Hz. The probe reports renderer/present cost
separately.

Frame pacing is audio-derived on the core thread (44.1 kHz, 59.94 Hz fallback); the UI
renders on demand when the mailbox sequence or output size changes. The core thread
submits each completed frame immediately after `RunFrame`, before rewind-history
keyframe capture and `FrameCompleted` host callbacks, so variable host bookkeeping does
not stretch the presentation interval. Status/FPS updates run at 4 Hz.

### Latency presentation options

- **Run-ahead (0-2 frames)** is implemented in `CoreRunner`, not in the renderer. It saves
  the machine state, runs the hidden speculative frames with the host frame and audio sinks
  suppressed, then re-runs the visible frame from the saved point. The displayed timeline
  still advances one frame per presentation; the extra frames are discarded and replayed.
  Hidden frames must render through `Vdlp.DoLine` because its bitmap cursors and line delay
  are stateful. The runner auto-disables run-ahead after repeated budget overruns and the
  frontend disables it while recording or playing a deterministic movie.
- **Frame delay (0-8 frames)** holds the presented image behind the core in a
  `VdlFrame` ring. It intentionally increases input-to-photon latency and is useful for
  matching a high-latency audio path or inspecting a frame while the game runs. Each slot
  copies only the visible lines; eight slots cost roughly 20-23 MB of managed memory.
- **VRR/adaptive sync** sets `Vsync=false` in `RendererSettings` and presents each new
  emulated field without a compositor re-presentation loop. 5DO cannot enable VRR itself;
  the GPU driver, monitor, and desktop must already support it. The default remains vsync
  on with no VRR. In VRR mode the 3DO field rate (~59.94 Hz NTSC) owns the cadence; the
  shell does not keep re-presenting the latest frame at the monitor's maximum refresh.
  The Windows OpenGL child surface presents through the DXGI flip model (or WGL
  `SwapBuffers` when interop is unavailable), so it can use the same adaptive-sync path
  as Direct3D 11 and Vulkan; the non-Windows OpenGL/Avalonia path remains best-effort for
  actual adaptive-sync engagement.

The FPS overlay reports the rolling input-poll-to-frame-submit time and the active
`raN`/`fdN` values. See `Performance.md` §8.7.

### High-refresh interpolation

`FrameInterpolator` keeps the two most recent completed `VdlFrame` snapshots and returns
either endpoint unchanged or a blended frame at a position between them. The blend expands
both palettes and packs the result through the fixed 15-bit direct-color path, so the CPU,
OpenGL, Direct3D 11, and Vulkan palette pipelines all understand it with no shader change.
All buffers are reused; `Blend_DoesNotMutateTheInputs` and the 0-bytes/frame allocation
test guard the presentation-only contract.

`VideoSurface`, `Direct3DVideoSurface`, and `VulkanVideoSurface` own one interpolator each.
`AppSettings.ResolveFrameInterpolation()` enables `RendererSettings.FrameInterpolation`
only for a fixed display rate above 60 Hz with VRR off; below that the control resets the
interpolator and presents the latest frame exactly as before. On each new mailbox sequence
the control advances the interpolator with the core-thread submit timestamp and the
smoothed submit interval, then calls `FrameAt(PositionAt(now))` on every re-presentation
tick. A live toggle-off returns the interpolator to its cold state. Screenshots force the
current frame, not a blend.

Blended frames are 5 bits per channel; the endpoints retain the full 8-bit palette. The
constructed frame deliberately trails the newest completed field by up to one field
period, and the status bar shows `interp` while the mode is active. See
`Performance.md` §8.9 for the measured rates.

### Void patterns

`VoidPattern` is shared by settings, the shell brush, and the GPU renderers. Each backend
draws a fullscreen pattern in logical 16 px tiles (32 px for FourDO): OpenGL uses
`Shaders.VertexFullscreen`/`FragmentVoidPattern` in a separate pass before the video draw,
and `DrawVoidPattern` again when the filtered image lives in an offscreen target;
Direct3D 11 adds `VoidPattern.frag` and a fullscreen pass before the scale or FSR draw;
Vulkan adds `VoidPattern.frag` and a push-constant pass before the final scale or FSR
draw. The renderer's `PatternScale` carries the physical/logical window scale so the bars
match the shell. Solid is the configured base color; Checker, Grid, Scanline, FourDO,
Bumps, and Metal use the same geometry, gradients, and 28/255 accent as `CreateVoidBrush`.
The pass is presentation-only and does not touch frame, state, or audio data.

---

## 8. Screenshots

**Screenshot** writes an image from the OpenGL output when available, from the Direct3D 11
readback when that presenter is active, otherwise from the CPU frame. The
**Screenshot format** setting chooses PNG, JPEG, or WebP:

```text
<game>-<yyyyMMdd-HHmmss>-f<frames:D6>.<png|jpg|webp>
```

With **Also save the native CPU frame with screenshots**, a second file is written:

```text
<game>-<yyyyMMdd-HHmmss>-f<frames:D6>-native.<png|jpg|webp>
```

The filtered screenshot comes from `OpenGlRenderer.ReadPixels`, which reads RGBA,
flips bottom-up rows to top-down, and converts to BGRA. The native screenshot uses
`FrameAssembler`. The default directory is Pictures; change it in Settings > Paths.
Both paths capture the presented frame, including the active field handling: a woven
480i frame is written at 480 lines and the sidecar records `deinterlace` and
`interlaced`. GIF recording receives the same presented frame and rescales a mid-recording
240↔480 size change to the initial canvas instead of dropping those frames.

**MP4 recording** uses `Mp4Recorder` in `FiveDo.Host`: the machine's `FrameSink` supplies
the presented frame and a `WavAudioSink` receives the DSP/CD mix through the host audio
tee. On stop, FFmpeg muxes the encoded video with AAC audio into the requested MP4 through
a sibling temp file (`-c:v copy`, `-aspect 4:3`, `-movflags +faststart`) and moves it into
place only after success. Two capture backends are selectable through
`--record-backend` / **Settings > Video > Recording > MP4 backend** (`Mp4Backend`):

- **FFmpeg (default, universal):** `FrameAssembler` assembles CPU BGRA frames and streams
  them to an external FFmpeg raw-video encoder. The recorder reads FFmpeg's `-encoders`
  list at start and selects the requested codec, or prefers `libx264`, then a platform
  H.264 encoder, then FFmpeg's `mpeg4`. An explicit codec that the build lacks throws
  `RecordingCodecUnavailableException`. Quality is Low/Medium/High (libx264 CRF 30/23/18)
  through `--record-quality` unless an average bitrate is set.
- **GPU (opt-in, Windows Direct3D 11):** `Direct3D11GpuMp4Encoder` in
  `FiveDo.Video.Direct3D` renders the VDL frame into an offscreen `Direct3D11Renderer`
  output texture at the chosen recording resolution (the CLI uses the accurate
  full-frame nearest renderer; the desktop passes its active filter and void colors with
  stretched full-frame geometry), copies the output texture into a bounded six-slot GPU
  texture ring, and submits each slot as a DXGI surface sample to a Media Foundation
  `IMFSinkWriter` configured with `MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS` and the
  renderer's `IMFDXGIDeviceManager`. Media Foundation selects the hardware H.264 encoder
  MFT for the active adapter and requested vendor: NVENC (`NVIDIA H.264 Encoder MFT`),
  QSV, or AMF. No per-frame CPU BGRA assembly, readback, or raw-video pipe is used. A
  worker thread drains the ring; when all six slots are in flight the newest frame is
  dropped and counted so emulation never blocks. Quality Low/Medium/High maps to
  2/4/8 Mb/s average bitrate unless `--record-bitrate` sets one. The GPU backend supports
  hardware H.264 only: explicit software codecs (`LibX264`, `Mpeg4`, `H264Videotoolbox`),
  non-Windows hosts, missing hardware MFTs, or a requested vendor that does not match the
  active adapter automatically fall back to the FFmpeg path, and the recorder exposes
  `Backend`, `FallbackReason`, `Encoder`, and `Stats` (submitted/encoded/dropped frames,
  max queue depth, average/max submit and worker-encode milliseconds). GPU recording
  captures the filtered Direct3D 11 rendered output; the CPU path captures the
  `FrameAssembler` oracle frame, so the two can differ slightly in filtering and H.264
  color conversion while emulation frame hashes, save states, and audio are unchanged.

The same section controls the output resolution (nearest scaling to 640x480, 960x720, or
1440x1080) and the capture frame rate (source or a lower decimated rate) plus the GIF
frame rate; the values persist in `settings.json`. Fast-forward and rewind stop the
recording before the frame/audio timelines diverge; pause omits the wall-clock gap, and a
region/field-rate change stops it. FFmpeg is still required for the final AAC mux and the
universal fallback; when it is missing, the desktop prompts to install a pinned,
SHA-256-verified build and the CLI offers `5do ffmpeg install`; FFmpeg is never bundled.
The GPU backend needs only the OS Media Foundation stack and a vendor GPU driver that
registers a hardware H.264 encoder MFT; no native encoder DLLs are bundled. See
[`KnownIssues.md`](KnownIssues.md) "MP4 video recording" and
[`Performance.md`](Performance.md) §8.13.

---

## 9. GPU probes

The OpenGL probe is a developer/validation tool that opens the real Avalonia GL surface,
presents synthetic 320x240 VDL frames, and writes JSON. It never loads a BIOS or disc.
The Vulkan probe runs the optional offscreen backend headlessly and writes the same
report shape with `RequestedBackend: "Vulkan"`. The Direct3D probe runs the optional
Direct3D 11 backend headlessly (or through a Win32 swapchain with
`--d3d-window-probe`) and reports `RequestedBackend: "Direct3D11"`.

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --gl-probe artifacts/gl-probe/4k-sharp.json `
  --gl-probe-size 3840x2160 --gl-probe-frames 120 --gl-probe-warmup 30 `
  --gl-probe-filter sharp-bilinear --gl-probe-offscreen
```

Options are listed in [`BuildAndTest.md`](BuildAndTest.md) section 5. `--gl-probe-filter`
accepts `accurate`, `nearest`, `sharp-bilinear`/`sharp`, `bicubic`/`catmull-rom`, `crt`,
`arcade-crt`/`old-crt`, `xbr`/`xbrlv2`, `fsr`/`fsr1`/`fsr10`, `hqx`/`hqx2x`/`hq2x`,
`hqx3x`/`hq3x`, `hqx4x`/`hq4x`, and `mmpx`/`mmpx2x`.

### Report fields

The report is PascalCase JSON:

| Field | Meaning |
|---|---|
| `Ok`, `Error` | Completion status/message. |
| `RequestedBackend`, `Backend` | CLI request vs detected backend. |
| `Vendor`, `Renderer`, `Api` | GL strings/API. |
| `MajorVersion`, `MinorVersion`, `MaxTextureSize` | Capabilities. |
| `SupportsIntegerTextures`, `SupportsVsync` | Feature flags. |
| `VsyncRequested`, `VsyncActive`, `VsyncBackend` | Vsync request/result. |
| `SourceWidth`, `SourceHeight` | Synthetic source (320x240). |
| `OutputWidth`, `OutputHeight` | Physical output. |
| `Filter`, `Offscreen` | Probe settings. |
| `CapturePath` | Optional PNG. |
| `Parity` | `{ Compared, Matches, DifferentPixels, CpuHash, GpuHash, VerticalFlip }` for a 1:1 Accurate capture. |
| `Frames`, `WarmupFrames` | Measured/warm-up counts. |
| `ElapsedSeconds`, `Fps` | Wall-clock/present rate. |
| `AllocatedBytes`, `AllocatedBytesPerFrame` | Total managed allocation. |
| `RendererAllocatedBytes`, `RendererAllocatedBytesPerFrame` | Renderer + mailbox path. |
| `RendererOnlyAllocatedBytes`, `RendererOnlyAllocatedBytesPerFrame` | Renderer `Present` only. |
| `RendererMeasureAllocations` | Whether stage counters were active. |
| `RendererPresentAllocatedBytes`, `UploadAllocatedBytes`, `PaletteAllocatedBytes`, `ScaleAllocatedBytes` | Last-frame stage allocation. |
| `Present` | `{ MeanMs, P50Ms, P95Ms, P99Ms, MaxMs }`. |
| `Gpu` | Same timing summary, or null if GPU timing is unavailable. |
| `FilterFallback` | True when the backend substituted sharp-bilinear for an unsupported filter. |

The Vulkan probe uses the same report shape and adds no GL-specific fields:

```powershell
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia -- `
  --vk-probe artifacts/vk-probe/parity.json `
  --vk-probe-size 320x240 --vk-probe-frames 20 --vk-probe-warmup 5 `
  --vk-probe-filter accurate --vk-probe-capture artifacts/vk-probe/parity.png
```

### Parity

A capture at 320x240 with `accurate` triggers a CPU/GPU comparison. The probe computes
the CPU oracle with `FrameAssembler`, compares RGB pixels (trying both orientations),
and reports `DifferentPixels = 0` when they match. The documented Windows result is
`CpuHash = GpuHash = 0xD6BD89C5` with 0 different pixels on both WGL and ANGLE.

### Measured Windows results

On Windows 11, Ryzen 9 7900, RTX 4070 (OpenGL 4.0):

- 4K sharp-bilinear WGL: GPU p99 0.089 ms, present p99 0.208 ms, 0 renderer/mailbox
  allocations/frame after warm-up.
- 4K sharp-bilinear ANGLE/GLES 3.0: present p99 0.47 ms, 0 renderer allocations.
- 320x240 Accurate parity: pixel-identical to the CPU oracle on both backends.

These are development-machine numbers, not a hardware guarantee. Tier B desktop,
100/150/200% DPI, and Linux GL launch validation remain open. macOS uses the
Vulkan/MoltenVK offscreen path (validated 2026-11-17) and has no Avalonia OpenGL launch
path.

---

## 10. Performance notes

- Core cost is independent of output resolution: palette expansion is at native
  resolution, and the output pass is one/few fullscreen quads.
- 4K output is upscaling, not 4K internal CEL rendering. `--high-res` and
  `--true-2x` are 640x480 internal, not 4K. On the Jurassic Park Raptor Maze,
  true 2× measured about 30% more emulation time than the native path (177 fps
  versus 232 fps, two-run average over the same 10,000-frame segment), still more
  than 3x real time.
- The CPU side currently runs at ~1.25-1.6 ms/frame for the synthetic benchmark;
  Road Rash's 3D race measured 5.46 ms/frame total (p50 2.91, p95 10.60, p99 13.14)
  with 0 bytes/frame.
- xBR/HQx add GPU passes proportional to the native frame; HQx 4x has the largest
  intermediate target but is no longer CPU-bound.
- FSR adds two GPU passes; its 4K WGL and Vulkan budgets are recorded above.
- The CPU fallback uses `WriteableBitmap` and is not a 4K60 path.

See [`Performance.md`](Performance.md) for the full budget and methodology.

---

## 11. Tests

| Test | Covers |
|---|---|
| `VdlpTests` | Display-list parsing, bitmap widths, line duplication, high-res. |
| `InterlaceProcessorTests` | Bob/weave/blend, direct-color blend, detection hysteresis, PAL/high-res limits, pixel-aspect viewport. |
| `FrameAssemblerTests` | Background/fixed-CLUT/per-line CLUT, BGRA/RGBA. |
| `GlRendererContractTests` | `GpuPalette` vs CPU assembler, viewport aspect/integer/custom/stretch, renderer contract/settings. |
| `VdlFrameMailboxTests` | Snapshot copy, sequence, no retention. |
| `VideoAllocationTests` | Zero-allocation uploader/mailbox steady state. |
| `OffscreenRenderTargetTests` | Offscreen probe target creation. |
| `ShaderSourceTests` | GLSL 330/ES 300 sources, uniforms, FSR/CRT/Arcade CRT strings. |
| `HqxFilterTests` | 2x/3x/4x reference hashes, uniform image, allocation. |
| `MmpxFilterTests` | 2x expansion, uniform image, single-pixel feature preservation, validation. |
| `FrameScalerTests` | Bicubic uniform/interpolation behavior. |
| `HqxRuleTableTests` | Rule encoding, weights, conditions, and table-vs-CPU expansion parity. |
| `OpenGlCapabilitiesTests` | Version parsing, API, integer textures, vsync. |
| `SwapIntervalTests` | WGL/GLX/EGL selection and return conventions. |
| `GlRendererContractTests` | Renderer contract, settings validation. |
| `GpuProbeIntegrationTests` (opt-in `FIVEDO_GPU_TESTS=1`) | Real WGL/ANGLE 320x240 parity, a 4K pass, and an HQx probe. |
| `VulkanShaderTests` | All eight generated SPIR-V modules and the `RendererApi.Vulkan` capability contract. |
| `VulkanRendererTests` (opt-in `FIVEDO_VULKAN_TESTS=1`) | CPU parity, fixed/background CLUTs, source/output size changes, xBR/FSR/HQx/MMPX split-frame orientation, HQx 2x/3x/4x CPU-expansion parity, and MMPX CPU-expansion parity. |
| `VulkanProbeIntegrationTests` (opt-in `FIVEDO_VULKAN_TESTS=1`) | Real Vulkan 320x240 parity, a 4K probe pass, and 640x480 xBR/FSR/HQx passes. |
| `VkProbeOptionsTests` | Vulkan probe option parsing and defaults. |
| `Direct3D11ShaderTests` | All eight HLSL modules compile for shader model 5.0. |
| `Direct3D11RendererTests` (opt-in `FIVEDO_D3D_TESTS=1`) | CPU parity, source/output size changes, letterboxing, xBR/FSR/HQx/MMPX orientation, HQx 2x/3x/4x CPU-expansion parity, and MMPX CPU-expansion parity. |
| `D3dProbeIntegrationTests` (opt-in `FIVEDO_D3D_TESTS=1`) | Real probe parity report. |
| `D3dProbeOptionsTests` | Direct3D probe option parsing and defaults. |

---

## 12. Limitations

- GLES 3.1, Tier B desktop timing, and DPI validation are not complete. Raspberry Pi is out of scope.
- Linux OpenGL launch validation is complete on the 2026-11-16 bare-metal host; macOS
  has no Avalonia OpenGL launch path and uses Vulkan/MoltenVK offscreen instead.
- Windows OpenGL presentation now uses a native child surface; the Avalonia compositor
  still paces the non-Windows OpenGL path and the library window independently.
- The GPU probe's residual ~2.3 KB/frame allocation is outside
  `OpenGlRenderer.Present` and comes from the Avalonia UI/compositor loop; the
  renderer/mailbox path is zero-allocation after warm-up.
- HQx 2x/3x/4x and xBR use the GPU palette texture in all three accelerated backends.
- FSR's 4K WGL and Vulkan budgets are recorded above; it remains opt-in.
- The Vulkan backend is offscreen and readback-based by default. The optional Win32
  child surface presents through a swapchain; other window-system surfaces are future
  work. OpenGL remains the required desktop presenter. Vulkan device/driver validation
  outside the development machine is pending.
- The Direct3D 11 backend is Windows-only for desktop presentation. It is optional and
  OpenGL remains the default; non-Windows settings normalize to OpenGL. Device removal
  falls back through OpenGL to the CPU presenter.
- No GPU CEL compositing. The `VID-21` probe is deferred; CEL rendering remains
  software at native resolution. See [`GpuCelFeasibility.md`](GpuCelFeasibility.md).
- No PAL video modes; high-resolution is the opt-in 640x480 mode, not a general 4K
  internal renderer.
- Custom aspect ratio is represented in `RendererSettings` but not edited by the
  current Settings dialog.
- `Auto` interlace detection is a content heuristic, not a header bit. It stays bob on
  progressive content and requires 12 complementary fields before weaving; explicit
  `weave`/`blend` modes are available when a title still combs or flickers.
- A woven capture is stored at the native 320x480 (PAL 320x576) geometry with
  half-height pixels. PNM/PNG viewers that assume square pixels will show it taller
  than 4:3; the presenter applies the correct aspect from `VdlFrame.PixelAspect`.
