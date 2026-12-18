# GPU CEL Feasibility (VID-21)

**Status:** deferred, 2026-12-12.

**Question:** can 5DO move packed, scaled, and arbitrary CEL rasterization to the GPU
without changing the software renderer or the 3DO's guest-visible VRAM?

**Answer:** not as a bounded probe. The CPU rasterizer remains the accuracy oracle. A
GPU CEL path is a new renderer architecture, not an optimization of the presentation
pass. The measured CPU CEL share is title-dependent (0.25% in a menu capture to 34% in
Road Rash gameplay), and exact parity conflicts with the software rasterizer's
fixed-point fill rules and with guest-visible VRAM reads and SPORT copies.

---

## 1. What was measured

`Madam.ProfileCel` and `run --cel-profile` were added for this probe. The profiler
records CEL lists, dispatched commands, packed/literal/LR counts, arbitrary-quad
commands, frame-buffer pixels written, source texels walked, total rasterizer time, and
the slowest command. The counters are opt-in and do not affect normal runs.

The measurements use the local `J:\Panasonic 3DO` corpus, the USA `panafz1.bin` BIOS,
`--audio null`, and the existing Tier C scripts. The run time includes the whole core,
not just rendering. `CEL ms` is the time spent inside `CelRasterizer` calls; the
`--cel-profile` instrumentation adds a clock read and a few counters per command, so
the shares are upper bounds.

| Title | Frames | Run time | CEL time | CEL share | Commands | Pixels | Packed | Literal | Arbitrary | Max command |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jurassic Park Interactive | 6,000 | 19.41 s | 1,777.28 ms | 9.16% | 1,062 | 21,507,963 | 1,062 | 0 | 0 | 36.35 ms |
| BladeForce (menu capture) | 6,000 | 19.67 s | 49.69 ms | 0.25% | 7 | 309,714 | 7 | 0 | 0 | 21.87 ms |
| Off-world Interceptor | 8,000 | 22.87 s | 1,408.28 ms | 6.16% | 43,424 | 29,427,315 | 16,530 | 25,195 | 0 | 38.29 ms |
| Road Rash (autopilot) | 6,000 | 47.07 s | 15,999.61 ms | 34.0% | 449,203 | 232,453,460 | 160,575 | 288,628 | 315,515 | 24.25 ms |

A second Jurassic Park run at 3,000 frames reported 1,119.43 ms of CEL time in 9.07 s
(12.3%), consistent with the table. The Jurassic Park and Off-world scripts enter
gameplay after frame 3,600; the BladeForce capture remained in the menu and is included
as a low-work control. Road Rash reached gameplay through the autopilot and is the
CEL-heavy case: 34% of its run time and 315,515 arbitrary-quad CELs. The range is
therefore title-dependent, not a uniform small share.

Reproduce with the same script and BIOS:

```powershell
5do run "J:\Panasonic 3DO\Jurassic Park Interactive (1994)(Universal Interactive Studios)(US)[!].chd" `
  --bios bios\panafz1.bin --frames 6000 --audio null `
  --input-script benchmarks\diff\scripts\tierc\jurassic-park-raptor-maze.txt `
  --cel-profile --json
```

Replace the disc, frame count, and script with the other table rows.

---

## 2. Why a GPU path is not a bounded optimization

### 2.1 The CEL list is a stateful command stream

The guest writes CCB headers, PLUT entries, pixel-processor control, PLUT data, and
source bitstreams into VRAM. `CelEngine` walks that list in order and each command reads
and writes VRAM at fixed-point coordinates with the current CLIP, modulo, and projector
state. A GPU path needs all of the following:

1. Capture the CCB list, PLUT, PIXC, CLIP, PPMP, and source/VRAM ranges before the CPU
   consumes them.
2. Replay them in order on the GPU, including CELs that read pixels written by earlier
   CELs in the same list.
3. Make the resulting VRAM visible to the guest CPU, because games read the framebuffer
   and SPORT can copy pages after CEL rendering.
4. Keep a deterministic CPU fallback for headless runs, software renderers, and every
   backend that cannot create a context.

Step 3 is the blocker: a GPU-rendered VRAM would require a synchronous readback before
the next CPU instruction that reads it, or a complete CPU shadow of the GPU output. The
readback cost is comparable to the rasterization cost the path is trying to remove.

### 2.2 The software rasterizer is not triangle rasterization

The CPU path uses:

- variable-length packed/literal/LR bitstreams with run/skip/repeat packets;
- per-command PLUT loading and BPP-specific decode;
- line, scale, and arbitrary-quad texel mapping with 16.16 incremental stepping;
- clipping and a software fill rule for the arbitrary quad;
- signed-char pixel-processor arithmetic, AV/XTEND/XOR modes, and the projector;
- per-pixel read-modify-write of the destination VRAM.

A GPU triangle pipeline would have to replicate the fixed-point stepping, fill rule,
and signed integer blending to reach zero-pixel parity. GL 3.3/GLES 3.0 fragment shaders
can express integer math, but not the exact incremental loop and clip order without
effectively emulating the software loop. A compute-shader emulation would be closer,
but compute is unavailable on the GLES 3.0 and GL 3.3 baseline and would still need the
same VRAM/readback contract.

### 2.3 Performance motivation is title-dependent

The measured CEL share ranges from 0.25% in a menu capture to 34% in Road Rash gameplay.
A perfect GPU offload could therefore matter for a CEL-heavy 3D title, but it is not a
uniform win: the same path adds command capture, VRAM uploads, synchronization, and a
second renderer for every title. The presenter already does GPU palette expansion,
scaling, and filters; the GPU CEL target is not the same problem as the existing GPU
palette shader. The 34% result is the strongest reason to revisit a **title-specific**
prototype later, not a reason to ship a partial path now.

### 2.4 Cross-backend and determinism cost

The renderer has OpenGL, Vulkan, and Direct3D 11 backends plus the CPU presenter and a
headless CLI. A GPU CEL path would need all three backends to agree with the CPU oracle
and with each other, while the default path and frame hashes stay unchanged. This is an
XL renderer project with a large validation surface, not a bounded probe.

---

## 3. Decision

**Deferred for this pass; no GPU CEL path is shipped.** Keep the software rasterizer as
the default and the accuracy oracle. Do not ship a partial packed-only GPU path: a partial
path would create a second, title-dependent rendering mode with no zero-pixel proof and
no guest-visible VRAM contract. Road Rash's 34% CEL share makes a future title-specific
prototype worth considering, but the parity and readback work is still an XL project.

**Revisit condition:** a title-specific visual or performance requirement, starting with
Road Rash, plus a compute/offscreen prototype that proves zero-pixel parity on one scene.
Until then the item stays deferred and the CPU path stays the default.

The useful artifacts from this probe are:

- `Madam.ProfileCel`, `Madam.GetCelProfile()`, and `CelProfileStats` for future
  renderer work;
- `5do run --cel-profile` / `--cel-profile --json` for repeatable measurements;
- this decision record with the measured CEL share.

If a future title-specific visual requirement justifies the work, start with a
command-stream capture and a compute/offscreen parity harness before touching the
production renderer. A realistic effort estimate is 3-4 engineer-months for a
packed-only prototype with a readback contract, and 6-9 months for full packed,
literal, LR, arbitrary-quad, pixel-processor, and three-backend parity plus panel
validation. Neither fits the current post-1.0 bounded-work queue.

---

## 4. Related decisions

- The existing `--high-res` mode is presentation-only; `--true-2x` remains the
  experimental internal 640x480 CEL path tracked by `VID-19`/`VID-20`.
- Output upscaling, palette expansion, xBR/FSR/CRT/HQx/MMPX, and the GPU void pattern
  are presentation features and are unaffected by this decision.
- `UX-53` (CEL/VRAM inspector) and `UX-70` (CEL capture/replay) are deferred by owner
  decision (2026-12-12 and 2026-12-17) and are not current work.
