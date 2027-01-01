# 3DO M2 MPEG Unit, MPEG-1 Video and Layer II Audio Decoder

**Branch:** `master` (merged from `research/3do-m2-core` on 2027-01-01)

**Date:** 2026-12-31

**Sources of behavior:** ISO/IEC 11172-2 (MPEG-1 video), MAME's M2 MPEG
register/picture behavior, MiSTer `rtl/m2_mpeg.sv` and `hps/m2mpegd` behavioral
reference, and the local Portfolio OS SDK register definitions
(`M2MPEGUnit.h` for register layout only).

## 1. Scope and licensing

The implementation is an original pure C# implementation in `FiveDo.M2`:

- `src/FiveDo.M2/Bda/M2Mpeg.cs` — BDA MPEG unit registers, bitstream DMA/parser
  handshake, picture cache, output formatter, interrupts, and save state.
- `src/FiveDo.M2/Mpeg/M2Mpeg1VideoDecoder.cs` - MPEG-1 picture/slice decoder
  (I/P/B macroblocks, VLCs, dequantisation, double-precision separable IDCT,
  half-pel motion compensation, prediction).
- `src/FiveDo.M2/Mpeg/M2Mpeg1AudioDecoder.cs` - standalone MPEG-1 Layer II
  (ISO/IEC 11172-3) frame decoder with `M2Mpeg1AudioTables.cs` for the normative
  allocation, quantization, scalefactor and synthesis-window tables. M2 MPEG audio
  decoding is guest/Portfolio software rather than a hardware block, so this
  decoder is a reusable core codec and does not add `M2Machine` state fields.

No GPL-3 MiSTer RTL or helper C++ is translated or copied. The MiSTer helper's
`3dom2_mpeg.cpp`/`m2mpeg_unit.cpp` and the local Video CD SDK source were used only
as behavioral/conformance references; the local `m2mpegd` decoder was compiled in
a temporary directory as an oracle for local validation and is not part of 5DO.
The MPEG-1 VLC tables, default quantiser matrices, and arithmetic follow the
ISO 11172-2 specification.

## 2. M2 MPEG unit model (`0x00080000`)

Registers implemented as big-endian 32-bit words (byte/16-bit lane access works
through `M2RegisterLane`):

| Offset | Register | Behavior |
|---|---|---|
| `0x00` | Device ID | Reads `0x00010000` (non-pass-1 revision, matching MAME/MiSTer table semantics) |
| `0x04` | Config | Bit 1 starts/stops the bitstream parser; bit 4 steps `PARSERSTATUS0` while done |
| `0x08` | Interrupt enable | Enables any of bits 0–6 |
| `0x0c` | Interrupt status | Write-one-to-clear |
| `0x10`/`0x14` | VBS current address/length | Updated as bytes are consumed |
| `0x18`/`0x1c` | VBS next address/length | Supply next bitstream buffer; schedules parse if idle |
| `0x20` | VBS config/status | `vbdSnoopEnable` (`bit 16`) is writable; `bufferByteCount` (`[15:0]`) reads zero because no bytes are buffered beyond the two-byte parser read-ahead |
| `0x24` | Parser config | Picture type (`[2:0]`), forward/backward full-pel flags and `f_code - 1` |
| `0x28` | Parser status 0 | Up to two read-ahead bytes selected by parser stepping (`eval_pos`) |
| `0x2c` | Image size | Macroblock width (`[7:0]`) and height (`[15:8]`) |
| `0x30`/`0x54` | Forward/reverse prediction buffer addresses | Page-keyed (`& 0x01fff000`) reference pictures |
| `0x58` | Driver type | Stored/readable register (reset 0 = MPEG-1 driver type) |
| `0x34` | Output DMA config | Destination picture buffer key |
| `0x38` | Format config | 16 bpp (`bit 20`), CSC (`bit 12`), row stride chunks (`[8:0] * 32`) |
| `0x3c` | Format input | Picture buffer key selected for the formatter |
| `0x40` | Format crop | 16-pixel macroblock crop start/stop fields |
| `0x44` | Format output | Main-RAM destination address |
| `0x48`/`0x4c` | Dither matrices | Used by the 16 bpp output path |
| `0x50` | Format size | Stored/read register |
| `0x60` | Alpha fill | Low byte: bit 7 (`DSB`) plus 7-bit alpha value |
| `0x200`–`0x27f` | Intra/non-intra quant tables | Four bytes per 32-bit write, zig-zag order |

### Parser and picture flow

- A buffer supplied via `VBSNEXTADDR`/`VBSNEXTLEN` is consumed 10 us after the
  parser is started or the next length is written (M2 timer).
- Bytes consumed in the slice state are collected for the picture decoder. A
  `00 00 01 xx` start code with `xx == 0` or `xx > 0xaf` ends the slices.
- Normal pictures enter a two-byte read-ahead state; the two bytes are exposed
  through `PARSERSTATUS0` and stepped by `CONFIG` bit 4, matching the OS driver's
  `M2MPGEndDMA` recovery. Cropped B pictures finish immediately, rewind the
  four-byte terminating start code, and leave it for the driver.
- Running out of bytes raises status bit 0 (`videoBitstreamDMA`); supplying the
  next buffer resumes the same picture.
- Picture completion preserves up to four page-keyed pictures (active forward/
  reverse/formatter inputs are retained), decodes I/P/B using forward/backward
  references selected by register keys, formats via the output formatter into
  shared main RAM, and raises `0x32` (`endOfPicture | outputFormatter |
  everythingDone`). A decode error is recorded in `LastDecodeError`, but the
  picture is still kept and formatted to match the emulator behavior.
- Interrupts: the aggregate status/enable line drives BDA PowerBus line 26
  (`INT_BDA_MPG`); the video-bitstream-DMA bit additionally drives PowerBus line
  20 (`INT_BDA_MPGVBD`). Formatted main-RAM writes notify CPU code caches.

### Output formatter

The formatter converts 4:2:0 planes to M2 pixel format using the crop rectangle,
`rowChunks * 32` stride and optional ITU-R BT.601 studio-range CSC. 32 bpp
writes big-endian `alpha, red, green, blue` (M2 `0xAARRGGBB` words); 16 bpp
writes RGB555 with the alpha/DSB high bit and matrix dither. Rows outside the
shared main-RAM window are skipped.

### Save state

MPEG fields were added in `M2Machine` state version 9 (the current machine state is
version 30 after the later CDE/LCCD, control-port, PCMCIA, DMA, output-capture,
multi-pad chain, CDE GPIO, mouse/stereo-glasses pod, VDU readback, CDE unique-ID,
YMZ280B lofi-resampler, DSPP DAC/lofi-stream, YMZ280B stream-update, extended
analog-stick/steering-wheel pod, light-gun pod, PPC602 cache/VTLB, MPEG
`VBSCONFIG`/`DRIVERTYPE`, splitter-pod, LCCD subcode-enable, PPC602 protection-only
TLB/TGPR, and 0x4B keyboard-pod queue/scancode passes).
`M2Mpeg.Save`/`Load` serializes all
registers (including `VBSCONFIG` snoop enable and `DRIVERTYPE`), parser
state/read-ahead, collected picture bytes, quant tables, diagnostic counters,
and the page-keyed decoded/reference pictures. The parser
delay timer is part of the scheduler state. Round-trip tests cover parser,
reference-picture decoding, formatting, and full machine state. The Layer II
audio decoder owns its synthesis filter history and frame counters behind
`Reset()`; it is not part of the MPEG hardware unit, so the decoder adds no
serialized state (machine state is version 30 after the splitter-pod, LCCD
subcode-enable, PPC602 protection-only TLB/TGPR, and keyboard-pod passes).

## 3. Video decoder details (`M2Mpeg1VideoDecoder`)

- Slice scanning accepts `00 00 01 01..af` start codes; slice headers read
  `quantiser_scale_code` and skip extra slice information.
- Macroblock address increments include stuffing (`0x0f`) and escape (`0x08`)
  handling; skipped P/B macroblocks generate predictions.
- Macroblock types, motion vectors (forward/backward, full-pel and half-pel),
  coded block patterns, DC size prediction, AC run/level VLCs, escape codes,
  intra/non-intra dequantisation with MPEG-1 mismatch control are implemented.
- IDCT uses the same order of double-precision separable basis sums and
  `floor(sum + 0.5)` rounding as the MAME-derived reference, giving byte-exact
  planes on oracle streams. Chroma is half-resolution 4:2:0; all edge clamping
  and half-pel interpolation are implemented.

## 4. Audio decoder details (`M2Mpeg1AudioDecoder`)

- `TryDecodeFrame(data, pcm, out bytesConsumed)` validates an MPEG-1 Layer II
  header (MPEG-1 version, Layer II, supported bitrate/sample-rate index, valid
  bitrate/mode combination, frame length including padding, and optional
  16-bit CRC after the header), decodes the complete side information and all
  12 granules, then synthesizes 36 x 32 = 1,152 interleaved 16-bit PCM samples
  per channel.
- Supported streams: 32/44.1/48 kHz; mono, stereo, dual-channel and joint
  stereo with intensity-stereo subbands above the mode-extension `bound`;
  bitrate indices 32-384 kbit/s (with the Layer II mode restrictions); all four
  ISO allocation tables B.2a-d; grouped 3/5/9-level codewords; scfsi modes 0-3;
  and Layer II requantization classes (Tables B.1/B.4).
- Synthesis uses the ISO 2.4.3.3 64x32 matrixing formula, the 512-tap Table B.3
  window reconstructed from its 16-bit fixed-point values, and a 1,024-sample
  per-channel history. `Reset()` clears the history and frame counters;
  failed/truncated/undersized inputs leave committed decoder state untouched.
- The decoder is standalone because M2 MPEG audio playback is performed by
  guest software/Portfolio folio code; it does not change `M2Machine` wiring or
  serialized state (current version 30).

## 5. Validation evidence (local, 2026-12-30/31)

- 18 synthetic/unit tests (`tests/FiveDo.Tests/M2/M2MpegTests.cs`,
  `M2MpegAudioTests.cs` and `M2BattleTrystMpegTests.cs`):
  - 11 video/unit tests: I/P/B decoder vectors, register/parser state,
    read-ahead stepping, buffer refill, cropped B rewind, 32 bpp and
    CSC/dithered 16 bpp formatting, save-state round trip, machine interrupt
    wiring, MPEG `VBSCONFIG`/`DRIVERTYPE` registers, and a media-gated Battle
    Tryst FMV save/resume test with pinned VDU display hashes.
  - 7 audio tests: five ffmpeg-generated golden frames covering stereo/mono,
    32/44.1 kHz, 64/128/192 kbit/s and allocation tables B.2a-d; a synthetic
    joint-stereo intensity + CRC-protected frame (shared subband codewords with
    per-channel scalefactors, stateful history/`Reset`, and exact CRC skip);
    and truncated/invalid/undersized input rejection plus trailing-data
    framing.
- Audio oracle cross-check: the C# decoder was compared against ffmpeg 8.1.1
  decoding 12 synthetic streams spanning 32/44.1/48 kHz, mono/stereo, 48-320
  kbit/s and tables B.2a-d; every stream matched with maximum absolute error
  1 LSB and RMS error ~0.5 LSB. The embedded golden frames pin both ffmpeg
  sample values (within 1 LSB) and full-frame PCM FNV hashes.
- Decoder oracle cross-check: an ffmpeg-generated MPEG-1 elementary stream
  (64x48, I/P/B, AC coefficients) decoded byte-for-byte identical YUV planes to
  the local `m2mpegd` reference decoder.
- Real-stream unit cross-check: 32 consecutive Battle Tryst pictures captured
  from the live machine replay through `m2mpeg_unit` with identical picture
  bookkeeping, formatter geometry and row bytes (31 pictures present, 0
  failures); all 32 pictures decoded without errors.
- Live Battle Tryst run with local ROM/CHD: MPEG decoding begins at ~15.2 s and
  produces ~884 pictures over 45 s (~30 pictures/s), `LastDecodeError` remains
  null, and the game task continues normally. `M2BattleTrystMpegTests` runs to
  16.5 s, pins non-black rendered VDU frame hashes at 15.6 s (`0x6758F90E`, 106,450
  non-black pixels) and 16.5 s (`0xC0AAF000`, 106,258 non-black pixels), and verifies
  state save at 15.6 s resumes to the same displayed frames and byte-identical
  final state.
- Local artifacts/captures used for these checks remain under the gitignored
  temporary/artifacts area and are not committed.
- Battle Tryst character-select/VS and Stage 1 gameplay checkpoints (20/22/26/28/30 s,
  save/resume at 28 s to 30 s with audio and byte-identical state) are pinned in
  `M2GameplayCheckpointTests`; character-select/VS and gameplay frames render cleanly
  after the compressed-TEXLOAD decoder pass. Remaining: Battle Tryst service-menu
  checkpoints and performance profiling of decoder throughput in long runs.
  MPEG Layer II audio decoding is implemented as `M2Mpeg1AudioDecoder`; any
  guest integration of that software codec remains separate from the hardware
  state model.
