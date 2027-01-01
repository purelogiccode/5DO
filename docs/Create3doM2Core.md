# Creating a pure C# 3DO M2 core for 5DO

- **Status:** implemented and integrated into 5DO desktop/CLI/library/diagnostics/bundles (merged into `master` on 2027-01-01; the `research/3do-m2-core` branch was merged and deleted; see [ImplementationPlan.md](ImplementationPlan.md) §2.9/§4.8 and [M2-Notices.md](M2-Notices.md)) - M0 and M1 complete; M2 boot-path device core, M3 VDU display-list scanout/raw-frame output, M4 DSPP Bulldog core/DAC pull path plus CD-DA streaming, YMZ280B synth/mixer and WAV capture, and M5 Triangle Engine register/list/setup/edge/span/texture/destination-blend core landed (PowerPC 602 interrupts/POW/ESA/DSA, deterministic scheduler, BDA PowerBus/MemCtl/VDU display-list renderer/frame sink, pure-C# DSPP interpreter/FIFOs/DMA/oscillator/audio-frame timer with IM2AudioSink, CR589 CD-DA raw-sector streaming with MODE SELECT volume/page and rational 44.1 kHz DAC timing, YMZ280B ADPCM/PCM voice core, M2WavAudioSink, MAME-compatible TE rasterizer with TRAM/PIP and command lists, CDE DMA, CR589 ATAPI subset + tracked-disc adapter, 93C46 EEPROM, M48T58 timekeeper, Konami I/O, board configs for all six Konami sets, machine wiring, MAME PowerPC 602 instruction-cycle accounting, and state version 9 with the MPEG unit/decoder). Polystars boots through CD loading, asset reads and EEPROM protection into its title/attract sequence against the local MAME oracle, with the ATAPI/CR589 command stream (fileB, asset reads, `PLAY AUDIO`, `MODE SELECT`, `READ SUB-CHANNEL`) matching MAME's order and cadence; its 500 ms/1000 ms boot pattern and 15 s title/attract frame render pixel-identically to MAME (the latter at C# 15010-15020 ms because MAME's Lua periodic snapshot is taken on the next video-frame callback ~10-16 ms after the nominal 15000 ms request), and 16 synthetic TE scenarios match local MAME register and framebuffer/Z-buffer dumps byte-for-byte. Polystars' 11.3 s CD-DA title track now matches MAME's 44.1 kHz WAV sample-for-sample across the full 205,079-frame overlapping window (little-endian PCM, MODE SELECT 0xA8/255 gain, 0.5 route gain, exact rational DAC cadence). The real-set YMZ280B path is now validated on Total Vice (its 34.3-35.3 s gameplay sound effect is non-silent and matches MAME RMS/peaks and waveform after alignment). Matching the M48T58 timekeeper's PPC 64-bit even-lane mapping (`0xff00ff00ff00ff00`) plus deterministic clock initialization also unblocked Battle Tryst, Heat of Eleven '98, Evil Night and Hell Night, whose startup/attract frames now match MAME pixel-for-pixel at validated checkpoints; remaining M4: other-title audio validation (the standalone MPEG-1 Layer II audio decoder is now implemented). M6 input/gameplay validation now drives Polystars through coin/start/button control selection into stage 1 gameplay (frames pixel-identical to MAME at the periodic snapshot times corresponding to nominal 40.1/40.5/41/41.5/42 s including stick movement) and Total Vice through level select/STORE ROBBERY into gameplay (pixel-identical at the snapshot times corresponding to nominal 15/24/26/28/30/32/35/36/38/40 s); committed media-gated tests pin frame-hash checkpoints and verify save-state resume reproduces frames, audio and full serialized state exactly. On the separate home track, the new `J:\3DO_M2` collection adds the FZ-35S BIOS, prototype discs (`multimega`, `poly-wip4`, `ponponland`), Portfolio OS v3.0 source documentation, and arcade regional/raw dumps; `CreateHomeFz35s` plus 59.94 Hz home field timing now boots the verified BIOS to its `Please Wait . . .` screen with correctly measured 33.333/66.667 MHz clocks (CDE/LCCD CD now boots signed prototype discs through DIPIR to a full banner; 480i interlace now alternates FV0A/FV1A fields into 640x480 frames). An initial M6 performance pass now adds a host-only PowerPC 602 decoded block cache and managed IL JIT, 16-cycle machine batching with per-cycle scheduler time and batched timer boundaries, VDU raster fast paths, and TE span/blend hot-loop hoisting (no serialized-state change; state version 8). Committed differential tests cover JIT versus interpreter execution, folded timing, self-modifying code invalidation, JIT data exceptions, scheduled device reads, and shared cross-CPU code pages. On the local dev x64 host, 950-frame Polystars improved from ~30.2 s to ~17-18 s (~0.91-0.95x real time), 950-frame Total Vice runs at ~14.5 s (~1.10x), the synthetic machine busy-loop improved from ~7.1 s to ~2.0-2.1 s, and 600-frame steady-state TE workloads improved ~12-14%. Full cross-title real-time speed, MAME's unsupported TE paths and remaining M7 title depth remain incomplete. The 2026-12-30 MPEG pass replaces the register stub with a pure-C# MPEG unit, bitstream DMA/parser handshake, output formatter, and ISO 11172-2 MPEG-1 video decoder (I/P/B pictures, VLCs, double-precision IDCT, motion compensation, 16/32 bpp CSC/dither output); `M2Machine` state version 9 serializes registers, parser state, collected slice bytes, and page-keyed reference pictures. Battle Tryst FMV MPEG data now decodes at ~30 pictures/s from ~15.2 s with zero decode errors, validated locally against the MiSTer helper reference decoder (byte-identical I/P/B output on an ffmpeg MPEG-1 stream and 32 real Battle Tryst pictures replayed through `m2mpeg_unit` with identical bookkeeping/formatter rows); committed tests cover synthetic I/P/B vectors, parser/refill/cropped-B behavior, formatting, interrupts, save/resume, and a media-gated Battle Tryst FMV checkpoint (123 M2 tests passing). MPEG Layer II audio is now implemented as the standalone `M2Mpeg1AudioDecoder`; end-to-end FMV/audio integration remains open (see `docs/M2MpegDesign.md`). The 2026-12-30 home CD pass adds CDE CD command/status FIFO chunking, command-write/status interrupts, CD DMA channels, an original-C# LCCD drive protocol model (READ_ID, MECH_TYPE, drive/switch/Q reports, TOC, sector DMA, GET_WDATA), clearable BBLOCK bits, and CDE soft-reset preservation; `M2Machine` state version 10 serializes the new queues, DMA descriptors, and drive state. The verified FZ-35S BIOS now boots the signed `ponponland.iso` prototype through DIPIR, OperaFS, and `System.m2` to a full 640x240 banner frame in 10 s of emulated time (media-gated test), while unsigned `multimega.iso` is rejected by the retail RSA check; the 2026-12-30 home interlace pass adds two-field `HomeNtsc` timing, `VLOC` VIDEOFIELD readback, alternating `FV0A`/`FV1A` field VDLs, combined 768x524/640x480 interlaced frames, and home `VDOUBLE`-as-interpolation handling (126 M2 tests passing; no serialized-state change); the following home control-port pass replaces MAME's random-read stub with the eight control-port registers, line-timed DMA input path, status/enable bits, PowerBus interrupt line 22, and a virtual M2 control pad responder (`M2Machine` state version 11; 129 M2 tests passing), so the Portfolio `controlport` driver and `EventBroker` run cleanly and pressing Start+A on the `ponponland` prototype banner launches its next scene, which runs through the startup-disk menu and loading screens to the prototype title card; the 2026-12-30 TE texture pass implements MAME-unsupported uncompressed regular `TEXLOAD` as a bit-accurate row-wise copy from main RAM into TRAM (`TXTLDWIDTH` destination/source row bits, `TXTCOUNT` rows, `TXTLDCNTL.SRCBITOFF`, `TXTLDDSTBASE`/`LODBASE0`), fixes literal texel depth (`3*cDepth + aDepth + SSB`), TRAM hardware-order bit extraction, and literal PIP handling, and adds three synthetic TE tests covering row cropping, unaligned bit copies against the raw TRAM stream, byte-for-byte MMDMA parity, and literal 16/32-bit texel sampling (`M2Machine` state remains version 11; 132 M2 tests passing); home PCMCIA/MicroCard storage and other I/O remain open. The 2026-12-30 home battery/RTC pass adds `M2SplitterJr` at `0x3d000000` on `CreateHomeFz35s()`: serial bit-bang interface lines, 15-byte battery-backed NVRAM selected by nibble modes, decimal-digit RTC/control registers with `CNT1.CNTR` reset semantics and running digit-increment writes matching `IncrReg`, PONC/SYSR/BUSY handshake, deterministic 1 Hz tick, optional battery image loading, and machine state version 12 serialization; six new tests cover battery nibble access/lock protocol, RTC rollover/counter-reset, Portfolio `WriteBattClock` programming, serial framing/clock-edge behavior, device state round-trip, and home machine mapping/state. A no-input local `ponponland` run now renders the prototype's attract sequence through 35 s emulated (title card, cartoon art, snow scene, fireworks, and patterned ball), and the unmapped `0x3d000000` battery accesses are gone (138 M2 tests passing); remaining home work is PCMCIA/MicroCard storage, additional control-port pod types/audio commands, PAL/interpolation refinement, and other prototype media. The 2026-12-30 home MicroSlot storage pass adds `M2MicroSlot` to the CDE on home boards (`HasMicroSlot`): status/clock-reset/CARDLESS/ATTN/FIFO flags, RWS/WOB/WO command handling, an optional MicroCard image in slot 0 with generic identify/attention/download and storage-card read/write command protocol, per-slot cardless behavior, and machine state version 13 serialization; five new tests cover status/reset/arcade-stub behavior, DIPIR storage/downloadable card reads, storage read/write commands including end-of-image reads, MicroSlot state round-trip with queued responses and card writes, and machine state round-trip with an inserted card. Cardless `ponponland` boot remains unchanged (143 M2 tests passing); PCMCIA slots 5-7 remain cardless and additional card/media validation remains open. The 2026-12-30 home PCMCIA pass adds `M2Pcmcia`/`M2PcmciaCard` for slots 5-7: CDE device-detect/state/conf/VISA-conf/error registers with set/clear semantics, `CDE_DEVx_SETUP`/`CYCLE_TIME` readback, per-slot common/attribute memory windows on slots 5 and 6, serial little-endian VISA configuration-ROM download with `VISA_DIP` completion, and optional synthetic card images in home slots 5/6; machine state version 14 serializes the slot/card state. Five new tests cover probe/common/attribute access, write-protect and arcade cardless behavior, VISA word sequencing, setup/cycle/slot-7/reset behavior, and machine state round-trip; cardless `ponponland` boot remains unchanged (148 M2 tests passing). The 2026-12-30 CDE DMA pass implements the PowerBus-to-BioBus (`CDE_DMA_DIRECTION`) path for 8-bit and 16-bit channels alongside BioBus-to-PowerBus, exposes current/next descriptor register readback (`CBAD`/`CPAD`/`CCNT`/`NBAD`/`NPAD`/`NCNT`), and holds the BioBus address fixed for setups with `CDE_READ_SETUP_IO`; four new tests cover 8/16-bit writes, chained next descriptors, PCMCIA card DMA writes with fixed I/O addressing, and machine-state round-trip of a pending chained write (152 M2 tests passing; machine state remains version 14). The 2026-12-30 control-port output pass adds `CPOA` output-buffer capture on each completed control-port DMA, advertises the M2 pad audio-controller input bit, decodes the pad two-bit audio channel setting from the captured M2 pad output byte, and serializes the capture and channel setting in `M2Machine` state version 15; two new tests cover output capture/audio-channel parsing/reset and machine-state round-trip. The 2026-12-30 multi-pad control-chain pass generalizes `M2CtrlPort` to 1-4 daisy-chained M2 pads (`PadCount`), mapping `Player1`..`Player4` and `StartMask` bits 0-3 into sequential 8-byte pad streams and decoding per-pad audio channels from the final output bytes; pad count and all four channel values serialize in `M2Machine` state version 16, with a new multi-pad chain test and expanded machine-state round-trip (155 M2 tests passing). The 2026-12-30 CDE GPIO pass models `CDE_GPIO1`/`CDE_GPIO2` (`0x030`/`0x034`) with output/direction/read-value bits, external input levels via `SetGpioInput`, and rising/falling edge interrupt status bits gated by the CDE interrupt enable; GPIO registers and pin levels serialize in `M2Machine` state version 17, with three new tests covering register readback, edge/interrupt behavior, and machine-state round-trip (158 M2 tests passing). The 2026-12-30 BDA GPIO audio-mute pass exposes `M2MemCtl.TryGetGpioOutput`, applies the MREF GPIO0 audio-mute output (output configured with value 0) to `M2Machine` audio output while still advancing DSPP/CD-DA/YMZ state, exposes `M2Machine.IsAudioMuted`, and adds two tests covering MREF GPIO output/input modes and mute/unmute mixing (160 M2 tests passing; machine state remains version 17). The 2026-12-30 non-pad pod pass adds optional `0x49` mouse and `0x41` stereo-glasses control-port devices after the pad chain: `M2CtrlPort.MouseEnabled`/`StereoGlassesEnabled` emit the Portfolio `MouseDriver` four-byte ten-bit delta/button report and glasses identity, and `GlassesOutput` decodes the four-bit audio/lens output after the pad and mouse bits. `M2InputState.Mouse` stores mouse buttons/deltas; mouse input and pod settings serialize in machine state version 18, with two tests covering mouse/glasses encoding/decoding and delta clamping (162 M2 tests passing). The 2026-12-30 VDU/FMV checkpoint pass makes the VDU register file (VDC0/VDC1, FV0A/FV1A, AVDI, VDLI, VCFG, DMT0/DMT1, LFSR, and VRST) readable/writable through 8/16/32-bit bus lanes, and extends the media-gated Battle Tryst test to pin non-black VDU display frame hashes at 15.6/16.5 s and verify save-state display resume (163 M2 tests passing; state version remains 18). The 2026-12-30 CDE unique-ID pass models the Dallas/LoneStar 1-wire ROM interface (`CDE_UNIQ_ID_CMD`/`RD`, ID-ready interrupt, family/serial/CRC ROM generation, read-ROM command sequencing) with machine state serialized in version 19; two new tests cover the Portfolio `uniqueid.c` command/read sequence, absent-chip behavior, and mid-command/mid-read state round-trips (165 M2 tests passing). The 2026-12-30 YMZ280B lofi resampler pass replaces the two-frame native average with MAME's `audio_resampler_lofi` 88.2-to-44.1 kHz filter (three-sample source divide, 0x1001-entry cubic interpolation tables, 24-bit phase accumulator stepped by `0xAAAAAA`, four-tap zero history, and 0.5 per-channel route gain) and serializes phase/history in machine state version 20; two tests cover golden cubic interpolation/startup/chunk counts and active-resampler state round-trip (167 M2 tests passing). Local Total Vice capture bands now match MAME within ~1% below 8 kHz and ~4-15% at 8-22 kHz with identical residual RMS/peaks, while remaining time-domain correlation (~0.92 after alignment) reflects YMZ register-write/stream-update timing and MAME's update-block chunking rather than the resampler filter. The 2026-12-30 DSPP DAC/lofi pass adds `M2DspDacStream`, modeling MAME's two 16-bit R2R two's-complement DAC streams at 1,536,000 Hz (`48000 * 32`), their held-value timeline around each BDA 44.1 kHz pull, and the MAME lofi resampler for that route (source divide 35, `0xFEC18E` phase step, absolute first-pull phase/lookback alignment); phase, history, timeline, and source cursor serialize in machine state version 21. Three tests cover a golden MAME first-pull response, mid-stream stream-state round-trip, and active machine state round-trip (170 M2 tests passing). Local Total Vice DSPP gameplay audio (35.5-40.9 s) now matches MAME's spectral energy within ~1% across 0-22 kHz (previously 0.88/0.63/0.20 at 4-8/8-16/16-22 kHz) and RMS within ~0.1%, with aligned waveform correlation ~0.997; the remaining time-domain residual is DSPP sample/task timing and CPU skew rather than the DAC filter. The 2026-12-30 YMZ280B stream-update and PPC602 timing pass adds `M2Ymz280Stream`: an 88.2 kHz source ring rendered in MAME update chunks ending at data-port writes, status reads, and the 50 Hz sound update, speculative lookahead through the next 20 ms speaker boundary with runtime-state rollback, deferred voice-end IRQ/status side effects, and lofi phase/lookback restarted at each 20 ms speaker block (first block 883 destination samples, then 882). The stream wrapper's anchor runtime, source ring, speculation/commit cursors, block state, and resampler phase/history serialize in machine state version 22. It also ports MAME 0.289's `POWERPC_COUNT_READ_TBL`/`POWERPC_COUNT_READ_DEC` 100-cycle costs for `MFTB TBL` and `MFSPR TBL`/`DEC` reads (other reads remain 1 cycle), bringing Total Vice YMZ key-on intervals to 33,325 C# cycles vs 33,141 MAME cycles and matching MAME's 22-sample stereo left/right lag; new C# Total Vice audio now aligns with MAME at ~0.995 correlation and ~25 RMS residual (down from ~0.925 / ~209 before stream model and timing fix). Five YMZ stream tests and two PPC602 timing tests cover update chunks/20 ms block output, deferred IRQ, status-read rollback, data-write flush, chunk-size-dependent fade tails, and TBL/DEC read stalls (177 M2 tests passing). The 2026-12-30 home extended-stick pod pass adds optional Portfolio `StickDriver`/`SteeringWheelDriver` extended-ID pods after the existing pods: `AnalogStickEnabled` emits the 0x01 analog joystick nine-byte stream (`0x70`/`8` length header, three packed ten-bit axes, upper button bits from `M2InputState.AnalogStick`/`M2StickInput`), `SteeringWheelEnabled` emits the same layout with ID 0x06 from `M2InputState.SteeringWheel`; axes clamp to 0..1023 and both pod settings serialize in machine state version 23. One new test covers both nine-byte streams, clamping, and Portfolio driver decoding, with machine-state round-trip coverage expanded (178 M2 tests passing). The 2026-12-30 home light-gun pod pass adds optional `LightGunEnabled`: a standard 0x4D pod emits Portfolio `LightGunDriver`'s five-byte report from `M2InputState.LightGun`/`M2LightGunInput` (five upper left-justified button bits, masked 20-bit timing counter, masked five-bit line-pulse/hit count), and `LightGunOutput` decodes its eight output bits after preceding pods' output bits; the pod setting serializes in machine state version 24, with one new test covering report encoding, counter/pulse masking, output decoding, and expanded machine-state round-trip coverage (179 M2 tests passing). The 2026-12-31 MPEG Layer II audio pass adds a pure-C# ISO/IEC 11172-3 decoder (`M2Mpeg1AudioDecoder`/`M2Mpeg1AudioTables`): 32/44.1/48 kHz streams, mono/stereo/dual-channel/joint intensity stereo, all four allocation tables B.2a-d, grouped 3/5/9-level codewords, scfsi, CRC-protected frames, requantization classes and the 32-band synthesis filter bank with per-channel history/`Reset`; 12 ffmpeg streams across 32/44.1/48 kHz and 48-320 kbit/s match within 1 LSB (RMS ~0.5 LSB), and seven new tests cover five golden frames (including pinned full-frame PCM hashes), synthetic joint stereo/CRC, reset and rejection. MPEG audio decoding is guest/Portfolio software on M2, so the decoder is a standalone core codec with no `M2Machine` hardware wiring or serialized-state change (machine state remains version 26). The 2026-12-31 LCCD digital-audio pass streams raw 2352-byte audio sectors when `CD_SECTORFORMAT` selects `DA_SECTOR` (audio format) and increments the current LBA for audio playback, matching Portfolio's `cd_BlockLength = DA_SECTOR ? 2352 : 2344` and `CopySectorData`/`cdrom` expectations; two new tests cover direct LCCD audio sector streaming and CDE CD-DMA channel 0 delivery (no serialized-state change; machine state remains version 26). The 2026-12-31 home splitter-pod pass adds an optional 0x56 control-port splitter after the pad chain and before the peripheral pods: it emits the four-byte input block with the big-endian 24-bit readback of its captured 32-bit output word, consumes 32 output bits that shift peripheral output offsets, exposes `SplitterOutput`/`SplitterReadback`, and serializes `SplitterEnabled` in machine state version 27; three new tests cover readback/bit shifting, the Portfolio `SplitterDriver` configuration-word count, and machine-state round-trip with downstream readback after restore. The 2026-12-31 Battle Tryst input-script pass drives coin/start at 17/18 s and character-select confirmations at 20-23 s to the Zankoku vs Nadjeed Stage 1 fight, pinning VDU frame hashes at 20/22/26/28/30 s and verifying save/resume from 28 s to 30 s reproduces frames, audio, and byte-identical state. The 2026-12-31 TE compressed-TEXLOAD pass replaces MAME's unfinished compressed loader with the documented hardware decompressor: sequential MSB-first source bit consumption, string/run/transparent control-byte groups, source-type selection/constants, indexed offset masking, 4-to-7-bit alpha replication, literal 5-to-8-bit component expansion, SSB/alpha/color defaults, and multi-word big-endian TRAM bit packing; a synthetic group test covers string, run, transparent, offset, expansion, and word-crossing packing, while Battle Tryst character-select/VS backgrounds and portraits now render cleanly. The 2026-12-31 LCCD subcode pass enables raw 98-byte subcode block streaming when the third `CD_SECTORFORMAT` byte is non-zero: `M2LccdDrive` interleaves each logical 96-byte Q subchannel block across three consecutive raw blocks (sync marker plus 7-bit payload), generates control/ADR/track/index/absolute and relative BCD MSF/complemented CRC-16 Q data for data and audio tracks, continues past the final sector for the guest's lookahead, and feeds CDE CD-DMA channel 1 alongside channel-0 data; the enable flag serializes in machine state version 28, verified by 3 new LCCD subcode tests. The 2026-12-31 LCCD speed/pitch pass masks the `CD_SETSPEED` fine-enable bit (`0x10`) from the speed multiplier and applies signed single-speed pitch (0.1% units) to the rational sector cadence, with a committed test pinning 75/76/74 sectors over 1,005 ms at 1x normal/+1%/-1% and 150 at 2x with the fine bit (no serialized-state change). The 2026-12-31 PPC602 protection-only pass implements the 602 architectural 16-set/two-way ITLB/DTLB model: SR0-key selection (key=0 identity, key=1 TLB hit required), 128-Kbyte PO entries carrying 32 NE/WE bits from RPA, LRU/WAY selection, `tlbld`/`tlbli`/`tlbie`, illegal `tlbia`, TLB-miss IMISS/DMISS/ICMP/DCMP/HASH/SRR1 state, BAT/page TLB NE/SE/C-bit handling, TGPR GPR0-3 remapping, SEBR/SER ESA gating, and machine state version 29 serialization of the architectural TLBs, LRU masks, and TGPR bank; 15 directed/state tests cover it including cached-hit LRU and fault revalidation. The 2026-12-31 PO cross-title validation pass pins media-gated attract/save-resume checkpoints for Evil Night, Heat of Eleven '98, Hell Night, and World Soccer Championship; real key=1 TLB translation leaves all probed attract hashes unchanged from the pre-MMU baseline and MAME checkpoints (Battle Tryst's cycle-sensitive 30 s input-script hash remains the only changed checkpoint), while a host-only generational PO page cache preserves LRU/way and protection-fault behavior, is invalidated on TLB/MMU-context changes, and improves local 30 s title runtimes 2-5% over baseline (World Soccer 12 s 26.0 s uncached to 21.8 s vs 21.1 s baseline); 4 new media-gated attract tests pin hashes and byte-identical save/resume state. The 2026-12-31 light-gun gameplay pass drives Evil Night and Hell Night with coin at 24 s/start at 25 s through the title, COURSE SELECT countdown, Chapter 1 transition, and 3D intro/hallway; MAME input-plugin snapshots are pixel-identical at 24-40 s (Evil) and 24-42 s (Hell), and 2 media-gated tests pin exact-ms hashes and byte-identical 40 s to 45 s save/resume state. The 2026-12-31 Heat of Eleven '98 gameplay pass drives coin (24 s)/start (25 s)/P1 Button A (27 s) through Brazil team select, SELECT A VIEW, GROUP A ROUND 1, Brazil vs Scotland VS, and match kickoff gameplay; MAME input-plugin snapshots match pixel-for-pixel at static menu/bracket times (24/25/30/38/40/42/45/48/50/52/55 s) with callback-phase differences only on 26 s countdown and moving VS/gameplay frames, and a media-gated test pins exact-ms hashes plus byte-identical 60 s to 65 s save/resume state. The 2026-12-31 Total Vice regional pass pins AAB/JAD/UAC CHDs and AAC/EAC raw cue/bin dumps at the shared 1 s color bars and 5-10 s solid-green stop screen (MAME snapshots match the 5/10/15 s green frame; 1 s differs only by MAME's light-gun crosshair overlay), with 5 s to 10 s save/resume parity, while working regional dumps/protection and gameplay remain open. The 2026-12-31 Evil Night gun-input pass sets centered light-gun coordinates plus repeated trigger pulses to drive the 46-52 s cinematic/gameplay transition into the 55-65 s `RELOAD YOUR GUN` state; a media-gated test pins 46-65 s exact-ms frame hashes and byte-identical 55 s to 65 s save/resume state, while broader aiming/reload-sensor depth remains open. The 2026-12-31 Hell Night gun-input pass uses centered 512x384 coordinates (`GunX=256`, `GunY=192`) and the same trigger pulses from 44 s to move through the 44-55 s cutscene and the 58-65 s skeleton gameplay/`RELOAD YOUR GUN` state; a media-gated test pins 44-65 s exact-ms hashes and byte-identical 55 s to 65 s save/resume state, and a local MAME multi-trigger run matches 44/46/48/50/52/55/60/63 s pixel-for-pixel (58 s differs only in 202 pixels of shell-ejection animation and 65 s matches MAME at 64.99 s). The 2026-12-31 Battle Tryst service-menu pass pulses P1 Service at 22 s, Up at 24 s, and Button A at 26 s to open MAIN MENU -> BOOKKEEPING with the live M48T58 CLOCK ADJUSTMENT display; a media-gated test pins 23.5-30 s hashes and byte-identical 28 s to 30 s save/resume state. The 2026-12-31 Heat of Eleven '98 service-menu pass pulses P1 Service at 22 s, two P1 Up pulses at 23.5/23.8 s, and P1 Start at 24.5 s to open BOOKKEEPING -> ADJUST SYSTEM CLOCK (`2000/01/01(SAT) 00:00:24..29`); a media-gated test pins 23.5/24.2/25/26.5/28/30 s hashes and byte-identical 28 s to 30 s save/resume state, while MAME 0.289 matches the service menu frames at 23.5/24.2 s and differs on the clock line only (host wall clock vs deterministic 2000-01-01). The 2026-12-31 Evil Night service-menu pass uses seven P1 Start pulses to select BOOKKEEPING and a P1 gun trigger to open ADJUST SYSTEM CLOCK (`DATE 2000/1/1 SAT`, `TIME 0:01:00`, GMT `0:00:25..30`); a media-gated test pins 23.5/24.5/25.5/27/29/31 s hashes and byte-identical 29 s to 31 s save/resume state, while MAME matches the menu frames at 23.5/24.5 s and differs on 25.5-31 s only in the date/time value lines (host wall clock vs deterministic 2000-01-01). The 2026-12-31 Hell Night service-menu pass uses six P1 Start pulses to select BOOKKEEPING (the 11-item menu has no DIP-switch row) and a P1 gun trigger to open ADJUST SYSTEM CLOCK (`DATE 2000/1/1 SAT`, `TIME 0:01:00`, GMT `0:00:25..30`); a media-gated test pins 23.5/24.5/25.5/27/29/31 s hashes and byte-identical 29 s to 31 s save/resume state, while MAME matches 23.5/24.5 s and differs on 25.5-31 s only in the date/time value lines (1,323-1,357 pixels within y73-179). The 2026-12-31 Hell Night reload pass continues the centered-gun script with 100 ms P1 `AimUp` pulses every 1 s from 65.3 s to exercise mercury-switch reload during skeleton combat, reaching the 78 s red-damage frame and 80 s `CONTINUE 19` countdown; a media-gated test pins 65-80 s hashes and byte-identical 70 s to 80 s save/resume state. The 2026-12-31 Evil Night audio pass compares C# and MAME native 44.1 kHz captures over the 40-65 s gun script (aligned at +752 samples): L/R RMS is 655.8/632.7 vs 655.7/632.6 with 0.9927/0.9914 waveform correlation (per-2 s windows 0.997-1.000 at best lags 750-752); disabling YMZ280B drops 46-48 s correlation from 0.999 to 0.930 and 58-60 s from 0.999 to 0.961 (YMZ contribution 114 RMS overall, 258 RMS at 48 s). Media-gated `M2EvilNightAudioTests` pins 1,102,505 frames, FNV-1a sample hash `0x11728035ABE4CCB7`, and L/R sum-of-squares. The 2026-12-31 Hell Night audio pass compares C# and MAME native 44.1 kHz captures over the 40-65 s gun script (aligned at +8 samples): overall L/R RMS is 653.7/631.4 vs 653.6/632.3; outside the 56.4-57.6 s skeleton transition correlation is 0.9916/0.9910 (most 2 s windows 0.999 at lags 8-9). Follow-up isolated the 56.4-57.6 s delta to the programmatic MAME trigger pulse applying on its next input frame during the 56.5 s skeleton transition; the same 40-58 s script without triggers matches sample-for-sample through 55.0-57.5 s (residual 0; overall L/R correlation 0.9955/0.9956, residual RMS 60.7) across nothrottle/throttled/nodrc MAME runs, so no DSPP emulation delta remains. YMZ isolation gives 102.6 RMS total and 234 RMS at 50-52 s (correlation 0.992->0.917 without YMZ); media-gated `M2HellNightAudioTests` pins 1,102,505 frames, FNV-1a hash `0x212996A64491CFE3`, and L/R sum-of-squares, while `M2HellNightNoTriggerAudioTests` pins 793,804 frames, FNV-1a hash `0xD4BCFFDB584152F3`, and L/R sum-of-squares. The 2026-12-31 Heat of Eleven '98 audio pass pins C# 40-65 s gameplay audio (`M2HeatOfElevenAudioTests`: 1,102,505 frames, FNV-1a hash `0x2D8A8FE53CE3B866`, L/R sum-of-squares 1,476,153,030,971/1,102,708,383,920); MAME CD-DA matches exactly at 44-49 s, while 40-43 s and 57-65 s depend on MAME Lua input-pulse frame phase (20 ms earlier aligns CD-DA restart to ~8 samples and 41-43 s DSPP near-exact, but 60-64 s DSPP RMS matches with low correlation; -37 ms changes branch), MAME `23980/24980/26980` ms input thresholds align gameplay frames at 60/63/65 s to 61/77/88 differing pixels and total audio sample-for-sample at +8 samples through 59.25 s and 60.75-61.25 s, leaving DSPP-only transient events at 59.25-60.5 s and 61.5-64.75 s open, while Evil Night/Hell Night AimUp reload from 65.3 s pins the skeleton continue countdown and `GAME OVER` (Evil 65-80 s, Hell 65-104 s) with byte-identical save/resume state and MAME pixel parity at the late Hell checkpoints. The 2026-12-31 Japan-team update caps `M2Machine.RunUntilTime` CPU slices to a 1024-tick (~15 us) quantum while CPU2 is in an interrupt-disabled kernel section so CPU1 cannot outrun the dual-CPU Portfolio MP master/slave handshake (`SuperMasterRequest` polling `MasterReq` while `ServiceSlaveExceptions` consumes the next dispatch), unlocking Heat of Eleven '98 GROUP H ROUND 1 -> Japan vs Argentina VS -> match kickoff through 70 s with byte-identical 65-70 s save/resume state; Battle Tryst's 15-18 s opening-stream audio is pinned with save/resume parity (240 M2 tests passing). The 2026-12-31 control-port keyboard-pod pass adds an optional 0x4B keyboard after the light gun using Portfolio `EventBroker`'s 24-bit-input/16-bit-output layout: a three-byte frame (`0x4B`, current PS/2 Scan Code Set 2 byte, zero padding), a serialized FIFO of scancode bytes advanced one per control-port DMA with idle repetition and duplicate-byte zero-frame separation, and a decoded 16-bit PS/2 set-LEDs (`0xED`) output word; `M2Machine` state version 30 serializes the pod setting, queue, and current/pending scancode state, with two tests covering the stream, LED decode, full pod-chain offsets, reset, and state resume (242 M2 tests passing; 3,697 solution tests). The 2026-12-31 home prototype validation pass adds `M2HomePrototypeTests`: `ponponland` no-input attract checkpoints at 10/12/15/20/25/30/35 s (`0x2E175A95`/`0x04103EB5`/`0x20803ACF`/`0x30628539`/`0xDA009519`/`0x68046615`/`0xF88595ED`) with a 640x480 interlaced frame at 10 s and byte-identical 30 s to 35 s save/resume frames, audio, and state; `multimega.iso`, `poly-wip4.iso`, and `shootr2d.chd` are verified at the unsigned retail-RSA `Please Wait` frame `0x66C6DB61` with zero control-port DMA at 5 s; and Oldsmobile disc 2 boots from `Please Wait` through `Now Loading ...` (`0x69CA5E55` at 5 s) to a black frame (`0x858E7DC5` at 10 s) with active control-port DMA and byte-identical 5 s to 10 s save/resume state; and a scripted periodic Start+A progression (250 ms pulses every 1 s from 10 s) pins the home startup-disk prompt at 12 s (`0x5160BA62`), the 16 s transition (`0xCE222ED3`), the PONPON selection screen at 18 s (`0x1268820A`), the 20 s scene-select screen (`0xDA824575`), and the 22 s difficulty/options screen (`0x635AB03B`), with byte-identical 20 s to 22 s save/resume frames, audio, and state (245 M2 tests at the 2027-01-01 merge; current `master` has 246 M2 tests and 4,090 solution tests).
- **Date:** 2027-01-01
- **Implementation branch:** merged into `master` on 2027-01-01 (`research/3do-m2-core` merged and deleted; no separate worktree)
- **Plan and open work:** [ImplementationPlan.md](ImplementationPlan.md) §2.9 and §4.8 (the former `3DO_M2_ImplementationPlan.md` was merged there)
- **Scope:** a pure C# sibling core; Konami M2 arcade hardware is the first functional target, 3DO M2 home-console/prototype support is a separate track
- **Supersedes:** the 2026-11-30 draft of this document, which recommended a C++ MAME-derived sidecar process
- **Related:** [ImplementationPlan.md](ImplementationPlan.md), [Architecture.md](Architecture.md), [ReferenceStrategy.md](ReferenceStrategy.md), [Licensing.md](Licensing.md), [Performance.md](Performance.md)

> This document records the research, verified facts, architectural decisions, and the
> recommended pure C# implementation path. It does not change 5DO's license or scope,
> does not contain ROMs, BIOS images, or game data, and does not modify the 3DO core.
>
> The reference trees are gitignored and live in the main workspace under
> `D:\repos\CSharp_5DO\References\`:
> - `mame/` — `mamedev/mame` at `5f27a4278175a8709b4dfb9efb4ea04b6616ba40` (2026-12-18)
> - `Arcade-KonamiM2_MiSTer/` — `decoryah/Arcade-KonamiM2_MiSTer` at
>   `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea` (2026-11-21)
>
> The MIT-licensed `rsantos722/imsa-wcr-m2-recomp` documentation (commit
> `6147f7659acb1ca5f73b7e934f8e336c9e85c292`, 2026-11-22) was consulted as secondary
> public documentation for the home M2 prototypes and Portfolio OS; it is not a product
> dependency and none of its code is copied.

---

## Contents

1. [Executive summary](#1-executive-summary)
2. [Scope and local media](#2-scope-and-local-media)
3. [Reference snapshot and licensing](#3-reference-snapshot-and-licensing)
4. [Hardware model](#4-hardware-model)
5. [Emulation status and known gaps](#5-emulation-status-and-known-gaps)
6. [Recommended pure C# architecture](#6-recommended-pure-c-architecture)
7. [How the core appends to 5DO](#7-how-the-core-appends-to-5do)
8. [Porting map, milestones, and effort](#8-porting-map-milestones-and-effort)
9. [Verification and differential testing](#9-verification-and-differential-testing)
10. [Performance feasibility](#10-performance-feasibility)
11. [Licensing and distribution](#11-licensing-and-distribution)
12. [Risks, open questions, and decisions](#12-risks-open-questions-and-decisions)
13. [Glossary and source index](#13-glossary-and-source-index)

---

## 1. Executive summary

The 3DO M2 is a different machine from the original 3DO: two PowerPC 602 CPUs, the
Bulldog BDA (memory controller, VDU, Triangle Engine, DSPP audio, MPEG, CDE), Portfolio
OS v3.0, and a CD-ROM path. It cannot be added as another device inside 5DO's
ARM60/CEL machine. It must be a **sibling core** that shares the frontend, storage,
audio output, input devices, and test infrastructure.

The chosen direction is a **pure C# M2 core**, not a C++ sidecar:

- No P/Invoke, C++/CLI, native library, or external MAME executable.
- New managed projects and assemblies (suggested names below) built with the existing
  .NET 11 / C# 15 settings.
- An interpreter first for correctness; a **managed IL dynamic recompiler**
  (`DynamicMethod`, following `Arm60.Jit.cs`) is the expected path to real-time speed.
- MAME's BSD-3-Clause M2, PowerPC, DSPP, ATA/CR589, and sound device sources are the
  primary behavioral source for the port. The MiSTer FPGA core is a GPL-3.0
  **behavioral reference and test oracle only**; its RTL and helper C++ are not
  translated into 5DO.
- Existing 5DO pieces that are not 3DO-specific are reused: `FiveDo.Storage`
  (including pure C# CHDSharp `ChdDiscImage` and `ITrackedDiscSource`), `FiveDo.Audio`
  sinks/rings, `IStateWriter`/`IStateReader` and the state container, input device
  plumbing, and the test/benchmark patterns.

Verified status of the reference landscape at this snapshot:

- MAME emulates the **Konami M2 arcade board** (`konamim2.cpp`, `3dom2.cpp`,
  `3dom2_te.cpp`). MAME master at 2026-12-18 still flags `btltryst` and `heatof11`
  as not working, and `totlvicj`/`totlvica`/`totlvicu` as not working; `polystar`,
  `totlvice`, `evilngt`, and `hellngt` run with imperfect-timing flags.
- MiSTer's `Arcade-KonamiM2_MiSTer` is a Konami M2 arcade core for the DE10-Nano.
  It reports six sets working on real hardware (including Battle Tryst and Heat of
  Eleven '98, which MAME still flags) with its own board builds and fixes, and it has
  a GPL-3 helper `m2mpegd` for Battle Tryst's MPEG video. It is not a general 3DO M2
  home-console emulator.
- MAME's `3do_m2` home-console machine is a disabled `CONS` stub. Its `fz35_jpn.bin`
  BIOS has been located and verified locally (`C:\Users\HomePC\Desktop\3DO_M2\3do_m2.zip`,
  1 MB, CRC `e1c5bfd3`, SHA1 `0a3e27d672be79eeee1d2dc2da60d82f6eba7934`; copied to the
  local MAME ROM/BIOS folders), but the home machine configuration is still absent and
  no general-purpose home-console M2 emulator exists in these references.
- The local `G:\MAME\MAME Software List CHDs\3do_m2` discs are **unreleased home /
  prototype M2 titles** (`imsarcng`, `olds` disc 2, `shootr2d`), not Konami arcade
  games. The Konami M2 ROM ZIPs and CHDs are also present locally under
  `G:\MAME\MAME Roms` and `G:\MAME\MAME CHDs` — see §2.

Recommended delivery order:

1. Pure C# core library plus headless CLI verifications, starting with the PPC602
   boot path and Polystars.
2. Add BDA/VDU/CDE/DSPP and the Triangle Engine from MAME's BSD-3 sources.
3. Integrate through a small machine/session abstraction and a new raw-frame video
   path, without disturbing the existing 3DO path.
4. Add M2-specific library catalog, inputs, NVRAM, save states, MPEG, and the
   remaining Konami titles.
5. Treat FZ-35S/home prototype boot as a later board/boot track.

This is a multi-month pure C# project (roughly 6–12+ months for one experienced
developer to reach broad Konami arcade compatibility, depending heavily on how quickly
the CPU and Triangle Engine reach frame time). It is not a weeks-long sidecar wrapper.
The incremental milestones in §8 are designed to prove or disprove the hard parts
early.

---

## 2. Scope and local media

### 2.1 Konami M2 arcade sets present locally

The local MAME tree at `G:\MAME` already contains the Konami M2 arcade media. This is
separate from the `MAME Software List CHDs\3do_m2` folder mentioned in the request.

ROM ZIPs observed in `G:\MAME\MAME Roms`:

| Set | Files in ZIP | Notes |
|---|---|---|
| `polystar` | `623b01.8q` (2 MB boot), `93c46.7k` (128 B EEPROM) | parent |
| `totlvice` | `623b01.8q`, `639jaa02.bin` (1 MB YMZ280B), `93c46.7k` | parent; regional clones reuse parent files |
| `btltryst` | `636a01.8q` (2 MB boot), `93c46.7k`, `m48t58` (8 KB timekeeper) | parent |
| `heatof11` | `636a01.8q`, `93c46.7k`, `dallas.5e` (8 KB timekeeper) | parent |
| `evilngt` | `636a01.8q`, `810a03.16h` (4 MB YMZ280B), `93c46.7k`, `m48t58y.9n` | parent |
| `hellngt` | `93c46.7k`, `m48t58y.9n` | clone of `evilngt`; boot and YMZ ROM come from the parent set |

CHDs observed in `G:\MAME\MAME CHDs`:

| Directory | CHD | Set(s) |
|---|---|---|
| `polystar` | `623jaa02.chd` | `polystar` (MAME `BAD_DUMP`; music gaps) |
| `totlvice` | `639eba01.chd` | `totlvice` (EBA, MAME `BAD_DUMP`, the MiSTer-supported version) |
| `totlvice` | `639aab01.chd`, `639uac01.chd`, `639jad01.chd` | `totlvica`, `totlvicu`, `totlvicj` (MAME flags not working; `totlvicu`/`totlvicj` BAD_DUMP) |
| `btltryst` | `636jac02.chd` | `btltryst` |
| `heatof11` | `703eaa02.chd` | `heatof11` |
| `evilngt` | `810uba02.chd`, `810eaa02.chd` | `evilngt`, and `hellngt` (`810eaa02.chd` is in the `evilngt` directory locally) |

All nine CHD files were opened successfully with the existing pure C# 5DO storage
stack (`DiscImageFactory` / `ChdDiscImage`). Most are CHD v5 (CD codec `cdlz`/`cdzl`/
`cdfl`, 2448-byte units); `639jad01.chd` and `639uac01.chd` are v4 and are also handled
by CHDSharp. No `chdman.exe` or `mame.exe` was found in the scanned places, so local
5DO code is the practical CHD reader.

### 2.2 Local `3do_m2` software-list discs (home / prototype)

`G:\MAME\MAME Software List CHDs\3do_m2` contains three CHDs matching MAME's
`hash/3do_m2.xml` software list. That list is explicitly documentation-only
(`NOTE: This list is here only to document available dumps and it's not used (yet) by
MAME!`), and all entries are `supported="no"`.

| Local file | Software list entry | Probe result with 5DO `ChdDiscImage` |
|---|---|---|
| `imsarcng\imsa racing.chd` | IMSA Racing (unreleased) | 1 data track, 285,459 2048-byte sectors; `OperaFileSystem.Mount` failed in 5DO (the existing 3DO-oriented parser did not recognize its volume header) |
| `olds\oldsmobile (disc 2).chd` | Oldsmobile (USA), disc 2 of 2 | 1 data track, 143,360 sectors; OperaFS mounts (812 entries, includes `\External\IBCApp.m2`, `\External\WebApp.m2`) |
| `shootr2d\shootr2d.chd` | Shooter 2D (aftermarket, 2008) | 1 data track, 4,096 sectors; OperaFS mounts (292 entries, includes `LaunchMe.m2`, `System.m2\Audio\dsp\...`) |

Important distinctions:

- These are **not the Konami M2 arcade discs**. They are from the cancelled Panasonic
  M2 home/prototype ecosystem and would need the FZ-35S/FZ-21S boot path, home I/O,
  and a supported home BIOS.
- The 5DO storage stack can read the CHDs, but that does not make the console
  emulatable. MAME's disabled `3do_m2` stub references a 1 MB `fz35_jpn.bin`
  (CRC `e1c5bfd3`, SHA1 `0a3e27d672be79eeee1d2dc2da60d82f6eba7934`). The BIOS is now
  present locally and matches those hashes, but the home machine configuration is
  still not implemented or documented.
- `oldsmobile (disc 1)` is marked `nodump` in MAME's software list; only disc 2 is
  present locally.
- The MIT IMSA recomp documentation describes `LaunchMe.m2`, `System/Scripts/startopera`,
  `.m2` ELF modules, Portfolio OS folios, the TE, DSPP audio, and MPEG device; it is
  a static recompilation with a Portfolio OS shim, not a hardware emulator. It is useful
  for documenting behavior and file formats, but does not execute arbitrary M2 discs.
- `imsa racing.chd` sector 0 is shifted by 16 bytes relative to a standard OperaFS
  volume header (`CD-ROM` at 0x18 instead of 0x28; all fields offset -0x10), consistent
  with the old MESS 0.149 CHD/raw-dump padding rather than a parser format gap. The new
  `MESS_0.149_CHD_3do_m2.zip` contains the same 487,564,667-byte `imsarcng` CHD. Do not
  "fix" the parser by guessing an offset for a misaligned dump.

#### Additional `J:\3DO_M2` collection (2026-12-22)

The user supplied a larger local collection at `J:\3DO_M2` (all local-only, never
committed):

- Home/prototype OperaFS ISO images (2048-byte sectors, label `CD-ROM`), all mounting
  with the existing 5DO `OperaFileSystem`:
  - `multimega.iso` - 7,680 sectors (15 MB), 358 entries, root `LaunchMe.m2` (32,305
    bytes), `LaunchScript`, `Message.cel`, and `System\Audio` AIFF/DSP demo assets.
  - `poly-wip4.iso` (inside `poly-wip4.iso.zip`) - 10,240 sectors (20 MB), 354 entries,
    root `LaunchMe` (7,552 bytes), `Message.cel`, and `System\Audio` assets (an early
    WIP/home build; not a retail disc).
  - `ponponland.iso` - 307,350 sectors (629 MB), 1,370 entries, root `LaunchMe.m2`
    (2,093,955 bytes), `System.m2` drivers/DSP assets, and game asset files (`BK_*`,
    `BT_*`, fonts, etc.).
- `3do_m2.zip` - verified 1 MB `fz35_jpn.bin` BIOS (same CRC/SHA1 as existing copy).
- `Minerva_Myrient/No-Intro/Source Code - Panasonic - M2/3DO M2 Portfolio OS (World)
  (v3.0).zip` - local reference archive with `m2 src pre-release.zip` (M2 source:
  bootcode, Portfolio OS, device headers, examples/tools) and
  `portfolio_os_m2-master.zip` (Portfolio OS v3.0 source snapshot, 6,505 entries).
  Use only as local hardware/behavior documentation; do not copy source into 5DO.
- `3DO_M2_3D_Logo_5866014_5866014.zip` and `3DO_M2_Kiosk_FZ-35S_LED_diffuser_4836950.zip`
  are 3D-printable model/image packs, not emulation assets. `GMC 2.ISO`, `Pontiac.iso`,
  and `Pontiac 2.iso` are standard ISO9660/UDF DVD volume images labeled GMC/Pontiac,
  not 3DO M2 Portfolio volumes.
- Arcade raw dumps: `World Soccer Championship JAA.bin/.cue` (27-track Japanese
  release/variant; `OperaFileSystem` mounts 9 entries with a 7,758,673-byte
  `launchMe.m2`; with the `heatof11` board configuration it matches MAME 0.289 at
  C# 5 s `DEVICE CHECK` showing `VER.: JAA` and stops black at 10 s in both emulators,
  likely needing its matching board boot/protection media or sharing MAME's limitation);
  `Battle Tryst AAA/JAA/JAC`, `Tobe Polystars JAA`, `Heat of Eleven 98 EAA`, `Hell Night
  EAA`, and `Total Vice AAB/AAC/EAC/EBA/UAC` raw BIN/CUE dumps (plus `Total Vice JAD.rar`);
  `Evil Night to Hell Night Conversion.bin/.toc` (modded data track is 2048-byte-sector
  IDE-style BIN, 57,978,880 bytes for track 1 plus audio tracks; `.toc` is CDRWIN format
  not yet wired through `DiscImageFactory`). Several dumps duplicate the existing CHDs
  and are useful for regional/CHD parity checks.

### 2.3 Media policy

ROMs, BIOS images, CHDs, and extracted game data are copyrighted and must remain
user-supplied. They are not committed to 5DO or its bundles. The core and its tests must
be able to run without any copyrighted data (synthetic tests and golden data derived
from public/hardware behavior), with optional differential tests that use the user's local
sets.

---

## 3. Reference snapshot and licensing

| Reference | Location | Commit | License / use |
|---|---|---|---|
| MAME | `References/mame` | `5f27a4278175a8709b4dfb9efb4ea04b6616ba40` (2026-12-18) | Individual M2/PPC/DSPP/ATA/sound files are BSD-3-Clause; whole tree is GPL-2.0+ due to other files. Port only audited BSD-3 files and reimplement the behavior in C#. |
| Konami M2 MiSTer | `References/Arcade-KonamiM2_MiSTer` | `5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea` (2026-11-21) | GPL-3.0-or-later. Behavioral reference, hardware notes, and test-oracle design only. Do not translate RTL or helper C++ into 5DO. |
| IMSA M2 recomp docs | temp/research reference; upstream `rsantos722/imsa-wcr-m2-recomp` | `6147f7659acb1ca5f73b7e934f8e336c9e85c292` (2026-11-22) | MIT. Secondary documentation for home M2/Portfolio OS/file formats; no game data included. |

### 3.1 License headers verified in the MAME sources needed for the port

The following direct dependencies all carry `// license:BSD-3-Clause` in their headers:

| Area | Files (line counts from the pinned MAME tree) |
|---|---|
| Konami driver | `src/mame/konami/konamim2.cpp` (1,698) |
| BDA / VDU / CDE / MPEG | `src/mame/konami/3dom2.cpp` (2,006), `3dom2.h` (716) |
| Triangle Engine | `src/mame/konami/3dom2_te.cpp` (3,882), `3dom2_te.h` (418) |
| PowerPC 602 + PPC core | `src/devices/cpu/powerpc/ppccom.cpp` (3,860), `ppcdrc.cpp` (5,207), `ppcfe.cpp` (1,707), `ppc.h` (983), `ppccom.h` (480), `ppcfe.h` (139), `ppc_dasm.cpp` (1,015), `ppc_dasm.h` (147) |
| DSPP | `src/devices/cpu/dspp/dspp.cpp` (2,975), `dspp.h` (468), `dsppdrc.cpp` (1,319), `dsppfe.cpp` (320), `dsppdasm.cpp` (522) |
| ATAPI / CR589 | `src/devices/bus/ata/cr589.cpp` (201), `cr589.h`, `atapicdr.cpp` (207), `atapicdr.h`, `ataintf.cpp` (271), `ataintf.h`, `atadev.cpp` (85), `atadev.h`, `atapihle.cpp` (308), `atapihle.h` |
| CD media / T10 MMC | `src/devices/machine/t10mmc.cpp` (1,693), `t10mmc.h`, `src/lib/util/cdrom.cpp` (3,253) (only the small subset needed if not reimplemented directly) |
| EEPROM / timekeeper | `src/devices/machine/eepromser.cpp` (1,175), `eepromser.h`, `timekpr.cpp` (497), `timekpr.h` |
| Sound | `src/devices/sound/ymz280b.cpp` (926), `ymz280b.h`, `dac.cpp` (137), `dac.h`, `cdda.cpp` (462), `cdda.h` |

This audit covers the files the M2 port would inspect. Before any file is adapted, its
header and transitive dependencies must still be checked: the MAME tree as a whole is
GPL-2.0+ and must not be copied wholesale. Preserve the BSD copyright notice and license
text in each adapted C# file and add the attribution to `THIRD-PARTY-NOTICES.md` when
code lands.

### 3.2 GPL-3 MiSTer boundary

The MiSTer repository is GPL-3.0-or-later. Its RTL (`rtl/`), reference model
(`tools/ref/ppc602`), capture scripts (`tools/lua`, `tools/m2disc.py`), and helper
(`hps/m2mpegd`) are valuable for:

- understanding observed behavior and hardware workarounds;
- designing equivalent tests and benchmarks;
- checking edge cases where MAME is incomplete.

They are **not** source material to translate into the FreeDO-modified-LGPL 5DO
codebase. In particular, `m2_te.sv`, `m2_dspp.sv`, `ppc_pipe.sv`, and `m2_mpeg.sv` must
be treated as behavioral specifications. The helper's `src/3dom2_mpeg.cpp` carries a
MAME BSD-3-Clause header, but it lives in the GPL-3 tree and `m2mpeg_unit.cpp` says it
follows MAME's BSD-3 code; the clean approach for 5DO is an independent C# MPEG-1
decoder (see §6.8), using the helper only as a conformance oracle.

The MIT IMSA recomp documentation can inform formats and hardware behavior if its
MIT notice is retained; its GPL/third-party runtime code and game assets are not copied.

---

## 4. Hardware model

All addresses below are physical CPU addresses as seen by both PowerPC 602s, matching
MAME's `m2_map` and BDA `configure_ppc_address_map`.

### 4.1 CPUs and time base

- Two PowerPC 602s at `M2_CLOCK = 66,666,700 Hz`; bus frequency `M2_CLOCK / 2`
  (33.33 MHz), 64-bit bus, big-endian.
- `ppc1` is the primary CPU. It takes the BDA PowerBus interrupt line. `ppc2` is
  optional in MAME's driver but present on every Konami game configuration; it takes
  the memory controller's GPIO 3 output (inverted).
- PowerPC 602 features relevant to the port: 32-bit big-endian GPRs, BAT-based MMU,
  602 SPRs, decrementer/time base, single-precision FPU in hardware. MAME runs both
  CPUs with `PPCDRC_COMPATIBLE_OPTIONS` (see §5.3).
- The IMSA M2 documentation records the real-board time base as `bus clock / 4`
  (8,333,333.25 Hz) and the OS scheduler quantum as 15,000 us; in MAME the timer values
  come from its scheduler/CPU model. The M2 core must pick one deterministic time model
  and validate it against MAME traces and game behavior.
- The two CPUs share main RAM and BDA registers. MAME has no cache model in this driver
  (cache management instructions are effectively no-ops/ignored); MiSTer models 4/8 KB
  caches for speed. A software emulator can follow MAME's coherent flat-memory model
  without cache timing, but any JIT must invalidate translated code on guest writes
  (CPU stores, CDE/DSPP DMA, TE writes if executable memory is ever touched).

### 4.2 Address map

| Address / range | Size | Device |
|---|---|---|
| `0x00010000` | 64 KB | BDA PowerBus interrupt controller |
| `0x00020000` | 64 KB | BDA memory controller (`MCFG`, `MREF`, GPIO) |
| `0x00030000` | 64 KB | BDA VDU registers (display-list engine, line interrupts) |
| `0x00040000` | 64 KB | BDA Triangle Engine registers |
| `0x00060000` | 64 KB | BDA DSPP Bulldog host port |
| `0x00070000` | 64 KB | BDA control port (registers, line-timed DMA, 1-4 daisy-chained virtual M2 pads; MAME stub returned `machine().rand()`) |
| `0x00080000` | 64 KB | BDA MPEG unit (stub in MAME) |
| `0x000c0000` | 16 KB | TE texture RAM (TRAM, 4,096 32-bit words / 4,096-word mask) |
| `0x04000000` | 16 MB slot window | CDE ASIC (slot 4) |
| `0x10000000` | 64 KB | CPU ID register: bit 31 = CPU 2, bit 30 = video resolution DIP |
| `0x20000000`–`0x201fffff` | 2 MB | Boot ROM (BIOBUS slot 0) |
| `0xfff00000`–`0xffffffff` | 1 MB mirror of boot ROM | Boot alias |
| `0x36c00000`–`0x36c03fff` | 16 KB | M48T58 timekeeper (on sets with it; MAME 64-bit lane mask `0xff00ff00ff00ff00`) |
| `0x37400000`–`0x37400007` | 8 B | Konami serial EEPROM write strobe (CS/CLK/DI bits in 16-bit write) |
| `0x37600000`–`0x3760000f` | 16 B | ATAPI reset/DOIO glue |
| `0x37a00020`–`0x37a0003f` | 32 B | Konami I/O 0: gun X/Y ADC values, board inputs |
| `0x37c00010`–`0x37c0001f` | 16 B | Konami 003461 SIO registers |
| `0x37e00000`–`0x37e0000f` | 16 B | Konami I/O 1: coins, service, DIP switches, player buttons, ATA interrupt status |
| `0x3d000000`–`0x3d00000f` | 16 B | Home SplitterJr battery-backed RTC/NVRAM serial interface (15-byte NVRAM, decimal-digit RTC) |
| `0x3e800000`–`0x3e80000f` | 16 B | YMZ280B (on sets with it; MAME lane mask `0xff00ff0000000000`) |
| `0x3f000000`–`0x3fffffff` | 16 MB | ATA/ATAPI task-file window (CR589, byte-swapped CS0 access) |
| `0x40000000`–`0x40ffffff` (max) | 8 or 16 MB | Shared main RAM: 2 banks; Polystars 2 × 4 MB, all other Konami configs 2 × 8 MB |

The MAME driver installs the device handlers on the 64-bit PPC bus with masks and
swaps (`umask64`, `cs0_swap`, `swapendian_int16`). The C# memory/bus layer must model
these byte-lane details explicitly; it is one of the easiest places to lose bit-exact
agreement with MAME. MAME's BDA itself stores RAM in host-order 32-bit words with
`BYTE8_XOR_BE`/`WORD2_XOR_BE`/`DWORD_XOR_BE` address transforms for the BDA-local bus
helpers.

### 4.3 BDA blocks

**PowerBus** (`m2_powerbus_device`): interrupt enable/status registers at
`BDAPCTL_PBINTENSET`/`PBINTSTAT`/`ERRSTAT`; `int_status & int_enable` drives CPU1's
IRQ line. BDA interrupt sources include `EXTD4` (CDE), VINT0/VINT1, DSP, MPEG, TE
trigger/deferred/immediate/list-end/window-clip. MAME's handler setup wires each source.

**Memory controller** (`m2_memctl_device`): MCFG fields derived from the board's two
RAM bank sizes, MREF GPIO bits (GPIO3 is the CPU2 interrupt path), MCNTL/MRESET.
`TryGetGpioOutput` reports whether a line has both the general-purpose and output-enable
bits set and its driven level. `M2Machine` applies GPIO0 as the BDA audio-mute output
when it is a driven output with value 0 (`IsAudioMuted`): mixed output samples are
silenced while DSPP, CD-DA, and YMZ280B state still advances. The CPUID read exposes
CPU ID and the video-res DIP (bit 30 via `videores_in`).

**VDU** (`m2_vdu_device`): registers `VLOC`, `VINT`, `VDC0/1`, `FV0A/1A`, `AVDI`,
`VDLI`, `VCFG`, `DMT0/1`, `LFSR`, `VRST`. It reads video display lists from RAM:
each 16-byte header contains DMA control, lower/upper source addresses, and next-list
pointer; following command words parse `DC`, `AV`, and `LC` control words. The renderer
fills the whole raster (black borders included) and outputs 16-bit RGB555 expanded to
MAME RGB32, or raw 32-bit pixels when `VDLI_FBFORMAT_32` is set. `VINT` line timers
generate VINT0/VINT1; `VLOC` exposes the current line count. The C# `M2Vdu` ports this
parser and scanout through the main-RAM window, including DC/AV/LC/NOP commands,
16-bit RGB555 expansion, 32-bit direct pixels, horizontal/vertical doubling, blank
blocks and VRST/zero-framebuffer blanking. It emits BGRA8888 `M2RawFrame` snapshots
with the full raster and visible-crop metadata, and an optional scheduler frame timer
publishes frames to `IM2FrameSink`. On the two-field home timing
(`M2ScreenTiming.FieldsPerFrame == 2`, `HomeNtsc`) `VLOC` bit 14 reports the hardware
video field, `FV0A`/`FV1A` alternate at 59.94 Hz, and `RenderInterlacedFrame` interleaves
both field display lists into a 768x524 raster with a 640x480 visible crop (hardware
field 0/`FV0A` on odd frame rows, field 1/`FV1A` on even rows, matching the Portfolio
graphics folio phase and retail FZ-35S boot VDLs). `RenderFrame` remains a coherent
768x262/640x240 field preview and the frame sink emits one combined 480i frame per
field pair. On two-field timings `VDOUBLE` is treated as the graphics folio's
vertical-averaging marker (alongside `VDC` VINT) rather than intra-field line
repetition; progressive arcade presets keep MAME's line-doubling behavior. Direct
8/16/32-bit readback and writes cover VDC0/VDC1, FV0A/FV1A, AVDI, VDLI, VCFG, DMT0/DMT1,
LFSR, and VRST (fields loaded by VDL words are also readable). Remaining VDU gaps are
PAL/raw raster timing, exact `VLOC`/reserved-bit behavior, and the vertical
interpolation filter.

**CDE** (`m2_cde_device`): slot 4 registers for device ID/version, serial debug,
interrupt status/enable, reset control, BIO bus device setup/cycle timing, system
configuration (`SYSCONFIG_ARCADE` = `0x63659000` from the driver's symbolic flags), and
two BioBus DMA channels. On reset `m_bblock_en = 1`;
writing `CDE_RESET_CNTL` bit 0 pulses the accessing CPU's reset line and clears
`BBLOCK_EN`, which is what lets the boot ROM proceed to load the OS. BioBus-to-PowerBus
and PowerBus-to-BioBus DMA move bytes/words between PowerBus memory, the ATA data port,
PCMCIA/card windows, and other slots; the C# port supports both directions at 8- and
16-bit widths, readable current/next descriptor registers (`CBAD`/`CPAD`/`CCNT` and
`NBAD`/`NPAD`/`NCNT`) with `CDE_DMA_NEXT_VALID` chaining, and a fixed BioBus address
when `CDE_READ_SETUP_IO` is nonzero. `CDE_GPIO1`/`CDE_GPIO2` (`0x030`/`0x034`) store
the direction, output value, output-select and edge-interrupt control bits; `RD_VALUE`
reflects the driven output value or the external input level supplied by
`M2Cde.SetGpioInput`, and enabled rising/falling edges set `CDE_GPIO1_INT` (`0x4`) or
`CDE_GPIO2_INT` (`0x2`) in the CDE interrupt status. The home implementation additionally models the CDE CD
serial command/status FIFO (12-byte status chunks, `CDE_CD_CMD_WRT` done and status
ready/flush interrupts), the two CD-to-main-RAM DMA channels with current/next
descriptors, and `M2LccdDrive` (original-C# LCCD protocol backed by
`ITrackedDiscSource`, streaming 2344-byte Mode 1 blocks for data formats and
2352-byte raw audio blocks when `CD_SECTORFORMAT` selects `DA_SECTOR`/digital
audio). Home boards set `HasLccd = true`, `HasMicroSlot = true`, and
`HasPcmcia = true`; arcade boards keep the MAME-compatible micro-slot stub, no LCCD and
cardless PCMCIA registers so their existing boot path is unchanged. Byte and 16-bit
CDE register writes preserve adjacent lanes across SDBG control, GPIO, BBLOCK,
interrupt-enable, PCMCIA configuration, and DMA descriptor registers. CDE reset preserves
CPU state via `PowerPc602.SoftReset()` so the FZ-35S soft-reset DIPIR path can resume.
`M2Cde` optionally attaches a Dallas/LoneStar 64-bit unique-ID ROM (`UniqueIdRom`);
`CDE_UNIQ_ID_CMD` decodes reset/write/read slots, the reset readback distinguishes a
present chip (`0`) from the absent stub (`0xFFFFFFFF`), and write-slot timing selects
the READ ROM `0x33` command before LSB-first bit reads through `CDE_UNIQ_ID_RD`.
`CreateDallasUniqueId` builds the family/serial/CRC ROM, and `CreateHomeFz35s()` uses
a deterministic synthetic serial-1 ROM.

**MPEG** (`m2_mpeg_device`): MAME only has a register stub (`read` returns 0,
`write` logs, no interrupt wiring). `FiveDo.M2` implements the unit, bitstream
DMA/parser and MPEG-1 video decoder in pure C#: registers at `0x00080000`,
picture decode/format into shared main RAM, interrupt lines 26 (`MPG`) and 20
(`MPGVBD`), `VBSCONFIG` snoop/status and `DRIVERTYPE` register readback, and MPEG save-state
fields added in version 9 (current version 30). See §6.8 and
`docs/M2MpegDesign.md`.

**Control port** (`m2_ctrlport_device`): MAME returns random values on reads and
ignores writes. `M2CtrlPort` now models `CPIS`/`CPIE`/`CPCFG1`/`CPCFG2`/`CPST`/`CPIA`/
`CPOA`/`CPCT`; starting a transfer with `CPCT` bit 31 schedules line-timed DMA from the
next scanline matching `CPST` (one byte per scanline), writes the pad input stream into
main RAM at `CPIA`, latches DMA-complete in `CPIS`, and drives PowerBus interrupt line
22. A daisy-chained virtual M2 control pad chain (`PadCount` 1-4) supplies `0xA0`
device bytes, button/analog bytes, audio-controller bits, and `0xFF` chain-end fill
decoded by Portfolio's `ControlPadDriver`; pad N uses `Player1`..`Player4` and
`StartMask` bit N-1 (`StickX`/`StickY`, `Buttons` bits 0-8). Optional `MouseEnabled`
and `StereoGlassesEnabled` pods follow the pads: the mouse emits the four-byte `0x49`
report from `M2InputState.Mouse` (button nibble plus ten-bit signed deltas clamped to
-512..511, per Portfolio's `MouseDriver`), and the stereo glasses emit their `0x41`
identity while `GlassesOutput`/audio-channel/opaque-lens properties decode the
four-bit glasses output after the pad and mouse output bits. Optional extended-ID
`AnalogStickEnabled` (0x01) and `SteeringWheelEnabled` (0x06) pods follow in that order
with Portfolio's `StickDriver`/`SteeringWheelDriver` nine-byte input layout: `0x70`
extended length header, `8` payload-length byte, three packed ten-bit axes (X/Y/Z,
clamped 0..1023 from `M2InputState.AnalogStick`/`SteeringWheel` `M2StickInput`), and
upper left-justified button bits. Optional `LightGunEnabled` adds the 0x4D five-byte
light-gun report decoded by Portfolio's `LightGunDriver`: five upper button bits,
a masked 20-bit timing counter, and a masked five-bit line-pulse/hit count from
`M2InputState.LightGun` (`M2LightGunInput`); `LightGunOutput` decodes its eight output
bits after the preceding pods' output bits. Optional `SplitterEnabled` inserts the
Portfolio 0x56 control-port splitter after the pads and before those peripheral pods: its
input block is four bytes (0x56 plus the big-endian 24-bit readback of the captured
32-bit splitter output) and its 32 output bits precede the peripheral output bits,
shifting the glasses/light-gun output offsets; `SplitterOutput`/`SplitterReadback`
expose the decoded word. Control-port fields entered `M2Machine` state version 11
(current version 30). The Portfolio `controlport`
driver and `EventBroker` run with this model; Start+A in the `ponponland` banner
launches the next prototype scene, and a no-input run enters the prototype's attract
sequence, rendering the title card and changing full-screen scenes through 35 s
emulated. `M2CtrlPort` also captures the `CPOA` output bytes read during each DMA
transfer, advertises the M2 pad audio-controller bit in input byte 2, and decodes each
pad's two-bit audio channel setting (`Mute`, right/left to both, or `Stereo`) from the
final captured output bytes (pad 1 in the final byte, pad 2 in the preceding byte, up
to pad 4); output capture, pad count, per-pad channel state, optional mouse/stereo-
glasses pod settings, extended analog-stick/steering-wheel pod settings, light-gun
pod settings, and the splitter pod setting entered machine state versions 15-16, 18,
23, 24, and 27. Optional `KeyboardEnabled` adds the 0x4B keyboard pod after the light
gun using EventBroker's 24-bit-input/16-bit-output entry: a three-byte input frame
(`0x4B`, current PS/2 Scan Code Set 2 byte, zero padding), a serialized FIFO fed by
`EnqueueKeyboardScancode` and advanced one byte per control-port DMA (idle repeats the
last byte and adjacent duplicates insert a zero-valued no-key frame), and a 16-bit
PS/2 output word exposing `KeyboardOutput`, `KeyboardLedCommand`, and `KeyboardLeds`
for the 0xED set-LEDs command; its setting, queue, and current/pending scancode state
entered machine state version 30. Host-side pad audio routing/commands remain
open.

**SplitterJr** (home battery-backed RTC/NVRAM): Portfolio's `batt` folio bit-bangs a
four-line serial interface at `0x3d000000` (`/CS`, write enable/read select, clock,
bidirectional data) and selects 15 bytes of battery-backed NVRAM through nibble modes
(`CNT3` bits 1-0 = 0 for the RTC, 2 for high nibbles, 3 for low nibbles). `M2SplitterJr`
models the LSB-first serial shift protocol on rising clock edges, the decimal-digit RTC
registers and control flags (`CNT1` 24h/counter-reset with 2000-01-01 00:00:00 reset
state, `CNT2` PONC/BUSY, `CNT3` SYSR/mode), running zero-data digit writes that pulse
the selected calendar digit counter with ripple carry (matching Portfolio's
`IncrReg`/`WriteBattClock` sequence), a deterministic 1 Hz calendar tick, and optional
initial 15-byte NVRAM images. `CreateHomeFz35s()` sets `HasSplitterJr` and maps the
device at `0x3d000000`; arcade boards leave it absent. Its state entered
`M2Machine` state version 12, and six tests cover the serial lock/battery nibble
protocol, RTC rollover/counter-reset, Portfolio clock-set programming, serial
framing/clock-edge behavior, device state round-trip, and home machine mapping/state.

**MicroSlot / MicroCard storage** (home CDE): Portfolio's `Dipir` microcard channel and
`microslot`/`storagecard` drivers access `CDE_MICRO_STATUS` (`0x2a0`), `RWS` (`0x290`),
`WI` (`0x294`), `WOB` (`0x298`), and `WO` (`0x29c`). `M2MicroSlot` models the clock
speed and reset bits, `CARDLESS` for unselected or empty slots, `ATTN` for a newly
inserted card, `INFULL`/`OUTFULL`, the `OUTSYNCH`/`SELECT`/`RESET`/`IDENTIFY`/
`OUTDOWNLOAD`/`OUTATTENREG` opcodes, and the storage-card 6-byte read/write command
stream (`SCC_READ`, `SC_READCONFIG`, `SCC_WRITE`, 24-bit address and 16-bit length).
An optional card image can be attached in slot 0 with configurable card ID and is
returned through `OUTIDENTIFY`, `OUTDOWNLOAD`, and storage reads; writes update the
card image. `M2MicroSlot` state (selected slot, flags, input FIFO, parser state, and
optional card image) is serialized as part of the CDE in `M2Machine` state version 13.
Five tests cover cardless/clock-reset/arcade-stub behavior, DIPIR storage-card reads,
downloadable and read/write storage-card sequences, MicroSlot state round-trip, and
home machine state round-trip with a card image. Physical/signed MicroCard media
validation remains open.

**PCMCIA slots 5-7** (home CDE): Portfolio's `Dipir` PCMCIA channel and `pcmciaslot`
driver probe `CDE_DEV_DETECT` (`0x200`), configure `CDE_DEV5/6/7_CONF`
(`0x20c`/`0x214`/`0x22c`) and read back `CDE_DEVx_SETUP`/`CYCLE_TIME`
(`0x268`-`0x27c`), inspect `CDE_DEV_STATE` (`0x210`) write-protect and VISA-DIP bits,
and download the little-endian VISA configuration ROM by setting
`CDE_VISA_CONF_DOWNLOAD` in attribute space and reading `CDE_DEV5/6/7_VISA_CONF`
(`0x218`/`0x21c`/`0x230`); common space with a download rising edge resets the serial
ROM index. `M2Pcmcia` implements those registers with `SetPowerBusBits`/
`ClearPowerBusBits` set/clear-address semantics (`0x400` clear offset), per-slot
`M2PcmciaCard` common/attribute memory arrays with optional write protection, and a
synthetic little-endian VISA ROM; an instantaneous VISA download leaves
`VISA_DIP` clear. `CreateHomeFz35s()` sets `HasPcmcia`, maps slot 5
(`0x34000000`-`0x38000000`) and slot 6 (`0x38000000`-`0x3c000000`) memory windows while
leaving the existing Konami I/O windows in place around slot 5's range, and slot 7
remains register-only because its range hosts SplitterJr and the CR589 ATAPI window.
Slot/card/config/VISA state entered `M2Machine` state version 14. Five tests
cover detect/common/attribute/window access, write-protect and arcade cardless behavior,
VISA word sequencing, setup/cycle/slot-7/reset behavior, and machine state round-trip;
cardless `ponponland` boot is unchanged, and physical/signed PCMCIA media validation
remains open.

### 4.4 Triangle Engine (TE)

The TE is 3DO's fixed-function triangle rasterizer in the Bulldog ASIC (not
PowerVR-derived; the public patent is `WO1996036011A1`). MAME's `3dom2_te.cpp` is the
main behavioral source.

Register space (`0x00040000`), organized in five units selected by offset bits
`[15:13]` (word-index bits `[13:11]`), with write mode in offset bits `[12:11]`
(write, invalid, set bits, clear bits):

| Unit | Contents |
|---|---|
| 0 GC | master mode, `TEICntl`/data (start/restart/stop/step), `TEDCntl`/data (TLD/load texture, JA/JR jumps, INT, PSE, SYNC), IWP/IRP, interrupt enable/status, vertex state |
| 1 SE | setup engine: three vertex slots (`x, y, r, g, b, a, w, u/w, v/w`) and state |
| 2 ES | edge walker: start values/slopes for x, colour, UV, W; `es_cntl` |
| 3 TM | PIP palette RAM (256 words, below `0x400` byte offset) and texture mapper controls: source/load/address/filter/LOD/format/constants |
| 4 DB | destination blender: user/supervisor control, discards, window/framebuffer clip, destination/source buffers, Z buffer/control, blend multipliers, ALU, alpha, dither matrices |

Command lists live in RAM and are read from `IRP` until `IRP == IWP`:

- `0x1nnnoooo`: register write, `nn + 1` values starting at TE register offset `oooo`;
- `0x2xxxxxxx`: short vertex packet (`0x20..`), `cnt + 1` vertices, flags `SHADE`,
  `TEXTURE`, `PERSPECTIVE`, `NEW`, `FAN`; coordinates are floats in the order
  `x, y [, r,g,b,a] [, w] [, u/w, v/w]`;
- `0x30..` long vertices and `0x40..` points are **not implemented in MAME**
  (`fatalerror`) — current games avoid them, but the C# port should decide whether to
  implement them from hardware docs or fail with a clear diagnostic;
- texture loads via `TEDCntl.TLD`: MMDMA (copy to TRAM/PIPRAM), PIPLOAD,
  compressed TEXLOAD (MAME has an unfinished texture-compression path; the C# core
  implements the documented hardware decompressor with string/run/transparent
  control bytes, per-type source formats and constants, indexed/literal expansion,
  4-to-7-bit alpha replication, SSB/alpha/color defaults, and sequential TRAM bit
  packing), and uncompressed regular TEXLOAD (MAME throws `fatalerror("REGULAR TEXTURE NOT
  SUPPORTED")`; the C# core implements it from Portfolio `clttxload.c`/
  `M2TXcompress.c` and MiSTer TRAM bitstream behavior: `TXTLDWIDTH` holds destination
  row bits in bits 31-16 and source row bits in bits 15-0, `TXTCOUNT` is the row
  count, `TXTLDCNTL.SRCBITOFF` is the source bit offset, and each row copies
  `dstRowBits` bits from ascending destination TRAM bit addresses in M2TX big-endian
  bit order);
- `TXTADDRCNTL` point/bilinear filtering exists; linear and quasi-trilinear filters
  are TODO stubs in MAME; multiple LODs and some expansion formats are TODOs.

MAME's `execute()` is triggered synchronously from the CPU's `TEICntl` START/RESTART
register write. It walks the full list (setup slopes, edge walk, span walk, texture,
destination blend) inside that call stack, then (with `TEST_TIMING` enabled, which it
is) schedules a `command_done` timer after an estimated cycle count and sets
`INTSTAT_LIST_END` when `IRP == IWP`. Thus CPU-visible TE time is not realistic while
list content is processed synchronously; the C# port should first reproduce MAME's
observable memory writes and interrupts, then optionally schedule rasterization more
realistically if timing-sensitive titles require it.

Implementation note (M5 bring-up): `M2TriangleEngine` now ports MAME's register file,
write modes, TEICntl/TEDCntl control, list fetch/execution (`0x1nnnoooo` write-register
and short vertex instructions, strip/fan vertex queue), setup engine (float-to-TE fixed
point, slopes, sorting, W-range), edge and span walkers, texture mapper (PIP/PAL and
TRAM access, indexed/literal/PIP formats, point/bilinear filtering, perspective
correction, MMDMA/PIPLOAD/compressed/regular TEXLOAD), destination blender (source pixel read,
texture/shading blend selects, coefficient/ALU/dither, Z test/update, clip/discard,
16/32 bpp writes), interrupt lines, and the MAME `TEST_TIMING` command-done timer. MAME
unsupported paths (`long`/`point` vertices) throw `NotSupportedException`;
the flat-top RL endpoint swap follows MAME's commented intended branch. Compressed
TEXLOAD implements the hardware decompressor documented in the M2 Command List Toolkit
(sequential source bits, string/run/transparent groups, source types/constants,
expansion, and TRAM packing) rather than MAME's unfinished path; TODO LOD/filter
behavior remains as in MAME. Regular TEXLOAD follows the hardware
M2TX uncompressed bitstream layout, literal formats count `3*cDepth + aDepth + SSB`
bits (unlike MAME's depth calculation), TRAM texels are extracted in hardware
big-endian stream order across 32-bit words, and literal texels bypass the PIP-index
path; three synthetic tests cover destination-row cropping, unaligned source bit
offsets/row widths, byte-for-byte equality with MMDMA for aligned streams, and literal
16/32-bit sampling, and a compressed-load group test covers string/run/transparent
control bytes, offsets/constants, alpha replication, SSB defaults, and word-crossing
TRAM packing. `M2Machine` supplies main RAM
and TRAM and wires TE interrupts to PowerBus lines 27-31; TE state is part of machine
state version 8. Synthetic local MAME oracle scenarios (solid 16/32 bpp and strip/fan
triangles, reverse winding, DSPOFF, indexed PIP textures, bilinear, perspective,
multiply texture blending, MMDMA TRAM/PIP, PIPLOAD, compressed TEXLOAD, 32/16 bpp
source+destination blending, coefficient complement/ALU subtract, Z buffer,
clip/window/dither) match MAME's 64 KB register dump and framebuffer/Z dumps
byte-for-byte across 16 scenarios before the compressed-TEXLOAD correction (the
`tex_compressed` oracle scenario now intentionally differs from MAME's unfinished
decoder); committed unit tests pin the MAME-derived FNV hashes.
The command-done timer sets MAME's `INTSTAT_IMMEDIATE_INSTR` (`0x200`) and drives
PowerBus line 29; that interrupt fix unblocks Polystars' render/stream task and allows
the title/attract sequence to advance. Runtime performance optimization, input/gameplay
integration, and any remaining game-task parity work are M5/M6 follow-up.

Performance sensitive hot paths in the TE: float triangle setup in the same order as
MAME's C floats, fixed-point edge walking, span pixel loop, texture fetch from TRAM/PIP,
RGBA blending, destination blender and Z-buffer access through the BDA RAM bus. There
are no caches in MAME's model (it reads/writes main RAM per pixel through bus helpers);
MiSTer documents the real chip's 32-byte FIFO/cache behavior and a write-back cache in
RTL. The C# port can first match MAME directly (correctness), then optimize memory
access and hot loops (see §10).

### 4.5 DSPP Bulldog and audio

- The Bulldog DSPP is a 16-bit fixed-point audio DSP with 1,024 × 16-bit program words
  and 736 words of data memory (`0x000..0x2DF`), hardware I/O at `0x2E0..0x3FF`, a
  20-bit accumulator, flags, FIFO DMA channels (32 channels in MAME; 16 reachable by
  a program), oscillator/clock/noise/semaphore registers, and dual output registers
  feeding the DACs. MAME's `dspp_bulldog_device` uses the shared `dspp.cpp` core with a
  Bulldog data map and a free-running CPU model (unlike the original 3DO's
  once-per-frame Green-chip model).
- `m2_bda_device` pulls two words per 44.1 kHz sample from the DSPP output FIFO into
  left/right 16-bit DACs (`dac_update` timer initially 16.9345 Hz then re-armed at
  44,100 Hz in MAME). MAME's DSPP frame counter uses a default period of 568 clocks
  relative to its clock and `new_frame()` copies output registers into the FIFO; host
  DMA is serviced by `update_fifo_dma` at each instruction/step. The MiSTer notes say
  the OS's DSP program spends ~90% of its time waiting for output FIFO space, so the
  C# DSPP does not need a DRC initially; a fast interpreter or simple compile is enough.
- DMA channels service input/output FIFOs from/to main RAM (16-bit samples or 8-bit
  samples; SQXD decode; pushed/popped FIFO depths, done/interrupt status), plus
  oscillator/clock regs and host semaphore/audio interrupt/tick registers. The port
  must preserve all state for save states.
- Additional audio on Konami boards: YMZ280B (16.9344 MHz clock; sample ROM 1 MB on
  Total Vice, 4 MB on Evil Night/Hell Night) routed to stereo outputs on the sound/gun
  sub-board; CD-DA from the CR589 disc drive (44.1 kHz stereo, mixed through the
  speaker at 0.5 per channel per MAME's routing). Polystars uses DSPP + CD-DA only.
- 5DO's existing `FiveDo.Audio` ring/pipeline speaks packed 32-bit stereo samples at
  44.1 kHz (`AudioSample`), which matches M2's DSPP/CD-DA domain. A new M2 mixer can
  sum DSPP D/A, CD-DA, and YMZ280B into the existing sink path.
- Implementation note: `FiveDo.M2` now ports the MAME `dspp_bulldog_device` core into
  `DsppCore`/`M2Dspp` (interpreter, host word port, DMA stack, 32 FIFO channels,
  8-bit/SQXD and 16-bit transfers, oscillator, output FIFO, audio timer, interrupt
  line 25). `M2Machine` advances the DSPP every master cycle, maps DSPP DMA byte
  callbacks to main RAM, and reproduces MAME's DAC pull timer (first sample at
  `16.9345 Hz`, then `44,100 Hz`), publishing interleaved stereo pairs through
  `IM2AudioSink`. `M2Cr589` streams Red Book CD-DA from raw 2352-byte audio sectors
  (588 little-endian 16-bit stereo frames per sector in BIN/WAV byte order, 75
  sectors/s) on the same DAC tick, applies MODE SELECT audio-page channel volumes
  (data[ptr+9]/255 and data[ptr+11]/255, default 255) alongside MAME's 0.5 route gain,
  and keeps `READ SUB-CHANNEL` LBA progress in step with MAME's buffered `get_audio_lba`
  accounting. The DAC timer now uses MAME's first pull at 16.9345 Hz followed by exact
  rational 44,100 Hz sample times (`M2Timing.TickForSample`) instead of a rounded
  1512-tick period. `M2Ymz280B` ports MAME's `ymz280b_device` (register index/data port
  at `0x3e800000`, ADPCM/PCM8/PCM16 voices, looping, status/IRQ mask, 88.2 kHz internal
  stereo). `M2Machine` sums DSPP at 1.0, CD-DA at 0.5 per channel times its MODE SELECT
  channel gain, and the lofi-resampled YMZ280B stream at 0.5 per channel matching
  MAME's `cr589_config` and `add_ymz280b` routes, then clamps to 16-bit stereo for
  `IM2AudioSink`. `M2Ymz280Stream` wraps the YMZ280B with MAME's source-stream update
  model: the 88.2 kHz source ring is rendered speculatively through the next 20 ms
  sound-update boundary and committed/rolled back at data-port writes and status reads,
  with IRQ/status side effects deferred until the boundary or actual update. `M2LofiResampler`
  ports MAME's `audio_resampler_lofi` for the 88.2 to 44.1 kHz route: source divide
  `1 + fs/ft = 3` (three native frames averaged per source tap), the 0x1001-entry cubic
  interpolation tables, a 24-bit phase accumulator stepped by `0xAAAAAA`, and four
  zero-history source taps; the lofi route restarts its absolute phase/lookback at each
  20 ms speaker block (883 destination samples for the first block, 882 thereafter),
  and phase plus four stereo history taps serialize in `M2Machine` state version 20.
  The stream wrapper's anchor runtime, source ring, speculation/commit cursors, block
  state, and resampler state serialize in machine state version 22; extended control-port
  analog-stick/steering-wheel pod settings serialize in version 23, light-gun pod
  settings in version 24, and the MAME-compatible PPC602 decoded cache/VTLB/instruction
  count in version 25. `M2DspDacStream` models
  MAME's BDA DSPP DAC path: two 16-bit R2R two's-complement DAC streams at
  `48000 * 32 = 1,536,000` Hz route through `audio_resampler_lofi` (source divide 35,
  phase step `0xFEC18E`) at gain 1.0; each 44.1 kHz BDA pull first advances the DAC
  stream through current machine time with the held value and then latches the new
  DSPP FIFO sample. The DAC held-value timeline, source cursor, resampler phase, and
  four stereo history taps serialize in `M2DspDacStream` as machine state version 21.
  `M2WavAudioSink` writes buffered 44.1 kHz 16-bit stereo WAV files and patches
  RIFF/data sizes on disposal.
  Local Polystars validation against a MAME 0.289 `-wavwrite` capture shows 0 differing
  frames across all 205,079 overlapping frames of the 11.3 s title track (MAME includes
  2,604 leading silence frames and a 638-frame stale previous-track tail at the volume
  unmute from its streaming buffer; C# capture begins at the first DAC tick). The
  real-set YMZ280B lane mapping is keyed to MAME's 64-bit PPC bus mask
  (`0xff00ff0000000000`): only byte offsets 0 and 2 in each 8-byte block are active, so
  the game's 16-bit stores at `0x3e800000`/`0x3e800002` carry the register index and
  data byte in their high bytes. On Total Vice, the 34.3-35.3 s YMZ280B gameplay sound
  effect residual matches MAME's RMS and peaks (209.54/209.58 RMS; 759/759 peak), and
  the lofi pass matches spectral band energy within ~1% below 8 kHz and ~4-15% at
  8-16/16-22 kHz versus the old two-frame average's severe high-band mismatch. With
  `M2Ymz280Stream` and the MAME 0.289 TBL/DEC read timing fix, aligned per-channel
  waveform correlation is ~0.995 with residual RMS ~25 (previously ~0.925 / ~209),
  and both C# and MAME show a 22-sample stereo left/right lag; the remaining residual
  is a fractional source-sample phase offset from a ~35 us absolute CPU-timing
  difference. Total Vice's DSPP gameplay music window (35.5-40.9 s) now matches MAME's
  spectral band energy within ~1% across 0-22 kHz—versus 0.88/0.63/0.20 at
  4-8/8-16/16-22 kHz before the DAC lofi path—and RMS within ~0.1% (37-38 s:
  156.56 vs 156.69); aligned waveform correlation is ~0.997, with the remaining
  time-domain difference attributable to DSPP sample/task timing and CPU skew.
  Remaining M4: audio validation for the remaining Konami titles (Battle Tryst
  opening-stream audio is now pinned); MPEG Layer II audio decoding is available as
  the standalone `M2Mpeg1AudioDecoder` codec.
- `FiveDo.Dsp.Dsp` implements the original 3DO audio DSP (FreeDO lineage). It is
  related DSPP-family logic but has the original 3DO host/DMA interface and a
  different scheduling model. Do not refactor it to serve M2 blindly; port the
  Bulldog/MAME IPC model separately (or extract shared pure arithmetic helpers only
  after differential tests prove equivalence).

### 4.6 Video timing variants

MAME's `konamim2.cpp` defines four configuration fragments:

| Config | Screen raw params | Visible area | Used by |
|---|---|---|---|
| `set_ntsc` | refresh 59.360001 Hz, size 768 × 262 | 640 × 240 at (126, 20) | `polystar`, `btltryst`, `evilngt` |
| `set_ntsc2` | refresh 59.360001 Hz, size 768 × 524 (total lines doubled; Total Vice workaround) | 640 × 240 at (126, 20) | `totlvice` (and clones) |
| `set_arcres` | raw pixel clock 16,934,500 Hz, 684 × 416, hstart 104, vstart 26 | 512 × 384 at (104, 26) | `heatof11`, `hellngt` |

MAME notes the 768×262 timing as approximate (`TODO` raw 11.75 MHz/766×260 line
commented out). MiSTer describes the standard arcade raster as 640×240 (NTSC) and
Hell Night/512×384 at about 24 kHz (~59.53 Hz). The core should represent the full
MAME raster (for VLOC and VINT accuracy) and deliver the visible rectangle or full
raster plus crop metadata to the frontend. Existing 5DO `VdlFrame` is a 3DO VDLP line
format (16-bit indexed pixels + per-line CLUT, max 1,280 px) and cannot represent M2's
direct RGB555/32bpp framebuffer output; a new raw frame type is required (§7).

### 4.7 Konami board I/O, EEPROM, timekeeper, CD path

- **93C46 serial EEPROM** (`93c46.7k`, 128 bytes, 16-bit mode): connected to Konami
  I/O 0 write bits (CS bit 7, CLK bit 6, DI bit 5); readback on P1 bit 8 via the
  `eeprom_serial_93cxx` read line. MAME's `konami_io0_w`/`konami_eeprom_w`. The EEPROM
  initial contents differ per set and include factory settings/calibrated guns.
- **Konami I/O**:
  - I/O 0 (`0x37a00020`): reads gun X values (offsets 0–2, byte-swapped 16-bit),
    constant `0xffff` (3), gun Y values (4–6, forced 0 if X is off-screen edge),
    zero (7), P5 input/gun switches (8); writes ignored.
  - I/O 1 (`0x37e00000`): reads `0xffff` (0/1), DIP switches (2), P1/coin byte (3,
    including EEPROM D0, ADC, SIO bits, ATA interrupt bit 13, CD status), P4 player
    buttons (4), `0xffff` (5/7), P6 service/buttons (6); writes log coin counters and
    CD mute bits (`0x2000`), though MAME's driver currently only drives bookkeeping.
    `M2InputState.StartMask` bits 0-2 and `CoinMask` bit 2 map to start1/2/3 and coin3
    on light-gun sets; `Service`, `Service2`, and `Service3` map to the service inputs
    on P1/P4/P6.
  - SIO (`0x37c00010`): data/status register stub, read/write at offset 7.
  - P1/DSW bits feed video resolution (`DSW` bit 0), mono/stereo, flip screen, and
    inputs; per-set input tables define players, buttons, and light guns.
- **Dallas/ST M48T58Y timekeeper** (8 KB battery-backed RAM + clock): addressed at
  `0x36c00000` on `btltryst`, `heatof11`, `evilngt`, `hellngt`; initial contents in
  MAME ROM sets (`m48t58`, `dallas.5e`, `m48t58y.9n`). MAME maps the 16 KB window with
  the 64-bit PPC lane mask `0xff00ff00ff00ff00`: even physical byte offsets (0, 2, 4,
  6 in each 8-byte block) are active and collapse to device byte `offset >> 1`, while
  odd lanes read zero and ignore writes. The core clears the control register and
  initializes the clock to the deterministic default 2000-01-01 00:00:00 (Saturday;
  optional constructor time override) and copies it into the clock registers, matching
  MAME's startup RTC initialization without wall-clock dependence. Some games also
  check the EEPROM against NVRAM for anti-game-swap protection (driver comments);
  preserve both.
- **CR589 ATAPI CD drive**: Matsushita CR-589 8× drive on ATA interface at
  `0x3f000000` (CS0 swapped). MAME uses `ataintf` + `atapicdr` + `cr589` +
  `t10mmc` + `cdrom_image` + `cdda`. The boot ROM issues ATAPI PACKET commands
  (IDENTIFY PACKET, TEST UNIT READY, REQUEST SENSE, READ TOC, MODE SENSE, READ
  CAPACITY, READ(12) via CDE DMA); games also issue PLAY AUDIO and related CD-DA
  commands. MAME's CR589 adds vendor commands INQUIRY/WRITE BUFFER/READ BUFFER/feature
  download. The C# implementation can target the command subset actually observed
  plus standard ATAPI/MMC behavior; `READ TOC` formats 0/1/2 (including full TOC
  A0/A1/A2 lead-in/lead-out records and MAME-compatible response lengths) follow
  `t10mmc`; CHD reading is already solved by 5DO.Storage.

### 4.8 Konami configurations and game matrix

| Set | Board config specifics | Boot ROM | Extra devices | MAME flags (pinned tree) | MiSTer support |
|---|---|---|---|---|---|
| `polystar` | 2 × 4 MB RAM, `set_ntsc` | `623b01.8q` | none (DSPP + CD-DA) | imperfect timing, imperfect sound; CHD BAD_DUMP | yes |
| `totlvice` (EBA) | 2 × 8 MB, `set_ntsc2` | `623b01.8q` | YMZ280B `639jaa02.bin` | imperfect timing; CHD BAD_DUMP | yes (EBA) |
| `totlvicu` / `totlvica` / `totlvicj` | same hw as `totlvice` | `623b01.8q` | YMZ280B | not working, imperfect timing; `totlvicu`/`totlvicj` CHD BAD_DUMP | not supported; C# matches MAME's shared 1 s bars / 5-15 s green stop |
| `totlvicd` | disabled (`#if 0`) | — | — | not converted to CHD | not supported |
| `btltryst` | 2 × 8 MB, `set_ntsc` | `636a01.8q` | M48T58 (`m48t58`) | not working, imperfect timing, imperfect graphics | yes (own build, MPEG helper) |
| `heatof11` | 2 × 8 MB, `set_arcres` | `636a01.8q` | M48T58 (`dallas.5e`) | not working, imperfect timing, imperfect graphics | yes (own build) |
| `evilngt` | 2 × 8 MB, `set_ntsc` | `636a01.8q` | M48T58 (`m48t58y.9n`), YMZ280B `810a03.16h` | imperfect timing | yes |
| `hellngt` (clone of evilngt) | 2 × 8 MB, `set_arcres` | parent `636a01.8q` | M48T58, YMZ280B | imperfect timing | yes (own build) |
| `3do_m2` (home FZ-35S) | disabled `CONS` stub | `fz35_jpn.bin` (verified, local) | home hardware: `CreateHomeFz35s()` boot screen, signed prototype CD boot via LCCD, two-field 480i interlace, and control port/M2 pad input | not working stub | no |

`M2BoardConfig` exposes `CreatePolystar`, `CreateTotalVice`, `CreateBattleTryst`,
`CreateHeatOfEleven`, `CreateEvilNight`, and `CreateHellNight` factories matching this
matrix (RAM bank sizes, raster preset, video-resolution/sound DIP defaults, optional
M48T58/YMZ280B devices, input profile, and light-gun bounds); synthetic tests construct
each configuration and verify its machine wiring. The separate home factory
`CreateHomeFz35s()` configures the FZ-35S/FZ-21S 8 MB RAM layout,
`M2RasterPreset.HomeNtsc` (59.94 Hz two-field 480i timing with a 640x240 field preview within 768x262 and a 640x480 combined frame) and
`M2Cde.HomeSystemConfig` (active-low player/Japanese/BT9103-NTSC/Asahi straps).

ROM/NVRAM CRCs/SHA1s are in `konamim2.cpp`'s `ROM_START` blocks and can be turned into a
small C# M2 catalog when library integration starts. The local CHD dir has all active
Konami CHDs plus all regional Total Vice CHDs; local `totlvica.zip`/`totlvicu.zip`/
`totlvicj.zip` carry the shared boot/YMZ ROMs and inherit EEPROM from parent
`totlvice.zip`; raw AAC/EAC cue/bin dumps are also present locally. The AAB/JAD/UAC CHDs
match MAME's shared 1 s color-bar / 5-15 s solid-green stop, and the raw AAC/EAC dumps
stop at the same point (`M2TotalViceRegionalTests`).

---

## 5. Emulation status and known gaps

### 5.1 Corrections to common claims

- **"MAME 0.289 made all five Konami M2 games playable"**: not true as a MAME status
  claim. At the pinned MAME tree, Battle Tryst and Heat of Eleven '98 still carry
  `MACHINE_NOT_WORKING` (plus imperfect timing/graphics), and Total Vice JAD/AAB/UAC
  are not working. Polystars/Total Vice EBA/Evil Night/Hell Night run with
  imperfect-timing flags. The MiSTer FPGA core is the project that reports all six
  targeted sets playable, with its own fixes/builds; it is not a statement about MAME.
- **"MAME's `konamim2` is a shared BIOS set"**: `konamim2.cpp` is a driver source file;
  boot ROMs are per-board EPROMs (`623b01.8q` and `636a01.8q`), loaded per game.
- **"The M2 TE is PowerVR-derived"**: no; it is 3DO's own fixed-function Triangle
  Engine (TRAM, PIP palette, destination blender, patent WO1996036011A1).
- **"MAME emulates the M2 home console"**: no; `3do_m2` is a commented-out stub with
  `fz35_jpn.bin`; there is no working machine configuration.
- **"M2 support can be added to the 3DO core"**: no; different CPU, bus, graphics,
  audio, OS, and state model.

### 5.2 MAME driver and TE gaps to plan around

MAME's driver TODO header (`konamim2.cpp` at pinned commit):

- Fix Heat of Eleven '98 soft-lock when selecting Japan as a team.
- Fix incorrect speed in Tobe! Polystars.
- Fix texture compression.
- Sort out CD images.
- Fix PowerPC 602 Protection-Only mode handling.

The C# core resolves the Heat of Eleven '98 Japan soft-lock by interleaving the two
PowerPC 602s at a 1024-tick (~15 us) quantum while CPU2 is in an interrupt-disabled
kernel section; coarse 1ms-style slices let CPU1 complete the master interrupt handler,
wake the game task, and issue the next MP dispatch while
CPU2 was still polling `MasterReq` inside `SuperMasterRequest`, causing
`ServiceSlaveExceptions` to consume and drop the next dispatch.

MAME's TE TODOs and hard stops (`3dom2_te.cpp`):

- Long vertex format and point format: `fatalerror("... unimplemented")`.
- Regular (uncompressed) TEXLOAD: MAME `fatalerror("REGULAR TEXTURE NOT SUPPORTED")`;
  the C# core implements the hardware bitstream copy described in §4.4.
- Compressed texture path exists but carries a TODO/comment (the C# core implements the
  documented hardware decompressor instead); linear and quasi-trilinear filters,
  multiple LODs, some expansion formats, ALU/Z status details
  are TODOs/unconfirmed; one flat-top triangle special case throws fatal error; some
  comments question correctness of Z comparison, blending, and color checks.
- TE lists execute synchronously on the CPU write that starts them; only an estimated
  completion timer/IRQ is scheduled. No cache/DMA timing model like hardware.

MAME's BDA/VDU/CDE gaps:

- VDU interlace TODO in MAME (implemented for the home two-field timing in C#),
  `VLOC`/VDU register read approximations, raw/PAL screen timing TODO.
- CDE DMA gap registers, blocking/timing details and some register quirks remain
  approximations (8/16-bit DMA in both directions with current/next descriptor chaining
  is now implemented).
- MPEG device is a stub; no MPEG-1 decoder or picture output in MAME mainline.
- MAME's control port returns random data and ignores writes. The C# core models its
  eight registers, line-timed DMA input buffer, status/enable interrupt line 22, and a
  virtual M2 control pad stream (Portfolio `controlport`/`EventBroker`/`ControlPadDriver`
  were behavioral reference only); additional pod types and pad audio output commands
  remain open.

### 5.3 PowerPC 602 semantics to preserve (MAME-compatible mode)

MAME configures both PPC602s with `PPCDRC_COMPATIBLE_OPTIONS`
(`PPCDRC_STRICT_VERIFY | PPCDRC_FLUSH_PC | PPCDRC_ACCURATE_SINGLES`). MiSTer's
`tools/ref/ppc602/ppc602.h` documents the resulting MAME-vs-real-602 differences
(behavioral reference, GPL-3; do not copy code):

- Single-precision arithmetic is performed as double-precision steps followed by a
  round to single; `fmadds` is a double multiply, double add, and round — not fused.
- `frsqrte` is `1 / sqrt(x)` in double semantics (MAME's model); `fres` is reciprocal
  in single; `fctiw[z]` out of range or NaN yields `0x80000000`.
- MAME's 602 leaves `tlbld`/`tlbli` as no-ops and treats HID0's protection-only bit
  (`0x80`) as an identity map. The C# core preserves key=0 identity mapping but models
  the manual's PO key=1 ITLB/DTLB lookup, 32-page NE/WE protection bits, `tlbld`/
  `tlbli`/`tlbie`, illegal `tlbia`, miss registers/HASH/ICMP/DCMP/SRR1, TGPR GPR0-3
  remapping, and SEBR/SER ESA gating; normal page-mode TLB hits (PP/NE/SE/C bit) are
  also modeled. A host-only per-MMU PO page cache (generation tag invalidated on TLB
  loads/invalidates and MMU/SR0/BAT/HID0 context changes, preserving LRU way updates
  and protection faults, not serialized) keeps translation cost near baseline. Real PO
  TLB handler execution shifts Battle Tryst's 30 s gameplay checkpoint from MAME's
  identity-map hash `0x68779A3B` to `0xA9D9EAAA`; Evil Night/Heat/Hell attract hashes
  remain identical to the pre-MMU baseline and MAME checkpoints, and four media-gated
  attract tests pin save/resume parity.
- No FP-unavailable exception; `MSR[POW]` does not stop the core.
- `divw`/`divwu` by zero (and `0x80000000 / -1`) yield 0 with CR0 = EQ.
- Float behavior follows MAME's x64 SSE backend: denormals preserved, NaN quieting and
  default NaN `0xfff8000000000000`, etc.
- `fneg`, `fmr`, `fabs`, `fnabs`, `fctiw[z]`, and `fsel` leave CR1 unchanged even for
  record forms. MAME may skip CR0/XER[CA] updates that no later instruction reads;
  the C# core should update all architectural state unconditionally (observably the
  same, simpler for save states/differential tests).
- Real 602 differences (single-precision FPRs, fused multiply-add, FP-unavailable
  exception, undocumented `frsqrte` seed table) are documented by the MiSTer reference
  model. Start with MAME-compatible semantics because MAME traces and game behavior
  are validated under them; consider an optional hardware-accurate mode later.

The MiSTer core also found an OS/decrementer race: enabling CPU 2's decrementer
interrupt (real 602 behavior) can let the M2 OS scheduler run on CPU 2 and corrupt its
task queue after hours; their release default gates it off. MAME compatibility mode
remains the baseline for 5DO; expose any CPU2 DEC gating as an advanced option only if
testing shows the same long-run issue.

### 5.4 What MiSTer proves and what it does not

MiSTer proves the hardware model is tractable enough for a real-time FPGA core and
provides an independent behavioral oracle for the six Konami sets:

- Polystars runs at full speed on a real MiSTer (documented as 112% of the real board
  on a timed stage, with weaker slowdown than hardware where the board slows).
- Its compiled core includes fixes/features beyond MAME: compressed texture loads,
  high-resolution Hell Night raster, Battle Tryst CD streaming, MPEG helper, gun input
  handling, SDRAM Z-buffer builds for Hell Night/Battle Tryst/Heat of Eleven, and
  hardware-like cache/Z timing.
- Known slow scenes on MiSTer: Hell Night continue screen, Battle Tryst character
  select (~1/3 speed); matches close to full speed. Speed has not been timed against a
  real board for every title.
- It does not implement the FZ-35S home console, the home prototypes, or Total Vice
  JAD/AAB/UAC; it requires user-supplied MAME sets/discs.

These are behavioral facts to test against, not code to port. Where MAME and MiSTer
disagree (compressed textures, MPEG, high-res raster, specific TE fixes), implement
from hardware documentation/MAME BSD source and verify against MAME (when it works)
or MiSTer/hardware output as a separate oracle; record intentional divergences in
`docs/PortingNotes.md` / `docs/Compatibility.md` when code lands.

---

## 6. Recommended pure C# architecture

### 6.1 Project layout

Follow 5DO's project-per-subsystem style, but keep the M2 code isolated from the 3DO
core until integration boundaries are stable. Suggested initial layout:

| Project | Responsibility | Depends on |
|---|---|---|
| `src/FiveDo.M2` (or `FiveDo.M2.Core`) | M2 machine, boards/configs, memory/bus, scheduler, state, BDA, VDU, TE, CDE/ATAPI, MPEG, Konami I/O, NVRAM, catalog metadata | `FiveDo.Core`, `FiveDo.Storage` (disc/CHD), `FiveDo.Audio` (sinks), optional `FiveDo.Input` types |
| `src/FiveDo.M2.Cpu` (optional split) | PowerPC 602 interpreter, managed IL JIT, disassembler, CPU save-state section | `FiveDo.Core` |
| `src/FiveDo.M2.Dspp` (optional split) | DSPP/Bulldog instruction core, FIFO/DMA/oscillator, YMZ280B? (sound chips may live in main M2 project) | `FiveDo.Core` |
| `tests/FiveDo.Tests/M2/...` | unit, golden, differential harness tests | test project references |

If the number of projects becomes overhead, one `FiveDo.M2` assembly with clear
folders (`Cpu/`, `Bda/`, `Te/`, `Audio/`, `Storage/`, `Boards/`) is acceptable; what
matters is that it does not reference `FiveDo.Machine` or 3DO-only types and can be
built/tested standalone. The final project names should be settled before code lands
and added to `5DO.sln`, `Directory.Build.props` optimized-debug list, and package
metadata like other emulation projects.

### 6.2 Memory, bus, and endianness

- Model main RAM as byte-addressable, big-endian canonical memory (up to 16 MB; 8 MB
  on Polystars). Boot ROM 2 MB mapped at `0x20000000` and mirrored at `0xFFF00000`.
  Provide fast inlined helpers for big-endian 8/16/32/64-bit loads/stores backed by
  `Span<byte>`/`Unsafe`/`BinaryPrimitives`; avoid per-access virtual calls on the CPU
  hot path.
- Represent device windows in a bus router with alignment/lane rules that mirror
  MAME's masks/swaps. Explicitly test unaligned and byte/halfword accesses through
  devices, the ATA `cs0_swap` path, Konami I/O 16-bit byte swap, and PPC 64-bit bus
  lane behavior against MAME traces. Do not assume little-endian C# pointer casts match
  MAME's XOR-BE memory macros.
- Keep devices as explicit C# classes with `Read/Write` methods and callback/delegate
  interrupt lines or a small event/signal object; avoid MAME-style global state. Each
  device owns serializable fields and implements state read/write through
  `IStateWriter`/`IStateReader` (or a small M2 state interface) for save states.
- Main RAM shared by both CPUs, CDE DMA, TE, VDU, DSPP DMA, and MPEG. Define a clear
  memory-access API with separate CPU/device paths so access side effects/watches can
  be added for debugging without slowing all RAM reads.

### 6.3 Scheduling and timing

Use a deterministic single-threaded event scheduler for the core thread:

- Master clock is `M2_CLOCK = 66,666,700 Hz`; derive bus (`/2`), VDU pixel/line/field
  timing, DSPP/DAC sample clock (`44,100 Hz`), CDE/DMA timing, and PPC decrementer/time
  base from integer rational/fixed-point accumulators. Avoid `double` accumulation for
  long-run timing; mirror 5DO's fixed-point philosophy (`Quartz.cs`) with enough
  precision to avoid drift.
- Run both CPUs in small instruction batches (e.g., 16–64 CPU cycles) and process
  pending timers/interrupts at batch boundaries, as 5DO does for ARM60, or use an
  event queue with exact next-event timestamps. Interrupts and timer reads must be
  deterministic and match MAME trace positions; validate boot trace and per-frame
  snapshots. Keep exact video frame boundaries aligned with the VDU line/field counter
  rather than a rounded nominal cycle budget (5DO already learned this for 3DO fields).
- TE command execution starts from a CPU register write in MAME. Decide whether to
  keep synchronous execution (simplest compatibility) or run a rasterization state
  machine over subsequent emulated cycles; whichever is chosen, keep save states and
  deterministic tests consistent. For MVP, synchronous TE with completion timer/IRQ
  like MAME gives the same CPU-visible memory results and avoids interleaving hazards.
- CPU2 behavior: schedule both CPUs with MAME-like alternation/batch sizes; validate
  the boot ROM/OS handshake where CPU1 waits for CPU2 to clear a RAM flag (MiSTer
  documents this at about 0.6 s / frame 30). Expose CPU2 decrementer gating if needed.

### 6.4 PowerPC 602 CPU

Implement a standalone `M2Cpu`/`PowerPc602` class (do not implement 3DO's ARM-specific
`ICpuBackend`):

1. **Interpreter/reference core**: full PPC 602 instruction set used by the games,
   big-endian memory interface, BAT/TLB translation and protection, exceptions,
   SPRs (including 602-specific registers), time base/decrementer, MSR/FPSCR,
   single/double FP semantics matching MAME's model, cache instructions as
   no-ops/invalidation hooks, `lwarx`/`stwcx.` reservation, string/multiple
   load/store, trap/illegal handling. Structure decode like MAME's opcode tables or a
   switch/table hybrid; keep routines small and allocation-free.
2. **Managed IL JIT** (after interpreter proves boot/traces): compile hot basic
   blocks to `DynamicMethod` delegates using the same pattern as `Arm60.Jit.cs`:
   - block cache keyed by guest PC with page/hash invalidation on RAM/DMA/TE writes;
   - direct field/array access for RAM fast path, calls/jumps back to C# helpers for
     MMIO, exceptions, memory translation, and cold instructions;
   - interpreter remains oracle and fallback; unsupported/self-modifying cases fall
     back; cycle accounting must match interpreter for deterministic timing;
   - no native executable-memory emission (consistent with 5DO's pure C# policy).
3. **Validation**: replay MAME-generated power-on boot trace (MiSTer reports 581,443
   instructions in the Polystars boot ROM trace) and per-frame CPU traces (both CPUs
   at frame 900 etc.) with register/memory/exception checks; add random-instruction
   differential/unit tests for arithmetic, branches, FP edge cases, exceptions, and
   state save/load. The MiSTer reference model is a useful second oracle for its
   documented MAME-compatible quirks, but do not copy its code.

Implementation note: `PowerPc602` now models MAME's PowerPC 602 instruction cycle
table (`ppcfe.cpp`): default one cycle; `MULLI`, MULHW/MULHWU/MULLW/O and double
FMUL/FSEL/FMA forms cost 2; `SC`/`RFI` cost 3; `FDIVS` 17; `FDIV` 31; DIVW/U 33;
LMW/STMW and LSWI/STSWI are variable. Unconditional and CR-logical branches can fold
to zero cycles, memory/SPR/string and branch flush points reset MAME's unflushed cycle
accumulator, and a zero-cycle branch at block start is forced to one cycle as in the
DRC. `Step()` keeps one-instruction stepping for trace replay and test harnesses;
`StepCycle()` advances one master clock, applying stalls and zero-cycle chains, and is
used by `M2Machine`. The cycle timing fields are part of machine state version 8.

### 6.5 DSPP and audio subsystem

- Port MAME's `dspp.cpp` Bulldog behavior to C# as `M2Dspp`: 16-bit instruction
  execution, operand decode/parse, 20-bit accumulator/flags, stack/PC, rmap/rbase,
  FIFO DMA channels, oscillator/clock/noise/semaphores, host register interface at
  `0x00060000`, interrupts to PowerBus, output FIFO/DAC words. Start as interpreter;
  measure; only add a simple JIT/block cache if profiling requires it (unlikely given
  44.1 kHz workload).
- Implement M2 audio mixer: DSPP left/right output at 44.1 kHz + CD-DA playback +
  YMZ280B (port MAME's `ymz280b.cpp` or reuse/adapt existing? 5DO has no YMZ280B
  implementation, so port BSD-3 device) -> saturating stereo mix -> existing
  `IAudioSink`/`AudioPipeline` or a new M2 sink. Respect DIP mono/stereo, CD mute bit,
  and volume settings. Verify against MAME audio dumps/hashes and MiSTer behavior.
- Reuse `FiveDo.Audio` data structures (`AudioRingBuffer`, `Pcm16WavWriter`,
  `AudioTap`, `TimeStretchAudioSink` if appropriate); the existing `AudioFramePacer`
  assumes 44.1 kHz and 50–70 fps, which fits M2's 44.1 kHz domain, but check frame-rate
  bounds for 59.53/59.36 Hz and make M2 pacing derive from M2's own clock/audio output.

### 6.6 Video / VDU

- Port `m2_vdu_device` registers, line interrupts, display-list parser, scanline
  rendering (`draw_scanline`, 16-bit pal555 expansion `(v << 3)`? MAME uses
  `pal555(srcdata, 10, 5, 0)` -> standard RGB555-to-RGB888 bit replication), 32-bit
  direct pixels, horizontal/vertical double, blanking, and the `VLOC`/`VINT` timers.
  Reproduce the two raster configurations and `set_ntsc2` total-lines workaround.
- Output a new M2 raw frame (`M2VideoFrame`/generic `RawFrame`) with visible dimensions
  and pixel format (e.g., `Bgra8888` or `Rgb888` converted once per frame, or keep
  RGB555 with format tag), sequence number, and optional crop/full-raster metadata.
  Do not force M2 pixels into `VdlFrame`.
- Implement frame timing at the scheduler level: at each field/frame boundary run VDU
  scanout into a back buffer, swap/publish completed frame, and fire VINT/line
  interrupts at the correct scanline. MAME's `screen_update` is called by the screen
  device at frame refresh; in C# we can render on demand at the field boundary from
  the same VDU state so frame output is deterministic and headless tests can run
  without a window.

### 6.7 Triangle Engine

- Port `3dom2_te.cpp` semantics in stages, with MAME dumps as byte-for-byte oracle:
  1. Register file/write modes and control flow (master mode, TEICntl/TEDCntl,
     interrupts, reset), command list fetch (`0x1...`, short vertices, stop/pause/step).
  2. Setup engine: vertex queue (strip/fan), float-to-TE fixed-point conversion
     (`ieee754_to_tefix`, truncation, slopes), triangle sorting, w-range.
  3. Edge walker and span walker: exact fixed-point order and clamps; flat-top
     special case; all pixel handoffs.
  4. Texture mapper: TRAM/PIP access, bitfield extraction, texel formats, point and
     bilinear filtering (matching MAME), compression/regular TEXLOAD, MMDMA/PIPLOAD,
     LOD/bases; mark unimplemented MAME paths clearly and implement only with hardware
     evidence.
  5. Destination blender: source/destination buffer formats/strides/offsets, Z test
     and update, clipping/discards, alpha/blend coefficient selection, ALU, dithering,
     RGB555/RGBA writes, status bits, interrupts.
- Use C# structs/arrays/pointers carefully for speed; keep the exact float operation
  order where results depend on it (MAME's float setup uses x86/SSE? C++ floats; test
  with dumps). Consider precomputed lookup tables where MAME already uses them
  (`m_nr_rom`, filter tables). Avoid function-pointer/delegate calls per pixel.
- Implementation status: the five stages above are ported; local MAME synthetic TE
  oracle scenarios and committed hash tests cover 16/32 bpp shaded triangles, strip/fan,
  reverse winding, DSPOFF, point/bilinear indexed PIP textures, perspective, texture
  multiply blending, MMDMA/PIPLOAD, compressed and regular TEXLOAD, source/destination
  blending, ALU subtract/complement, Z-buffer, and clip/window/dither. Long/point vertex
  formats remain `NotSupportedException`; the flat-top RL endpoint swap follows
MAME's commented intended branch;
  MAME's TODO LOD/filter behavior is preserved for parity, while compressed TEXLOAD,
  regular TEXLOAD, literal texel depth, and hardware-order TRAM extraction follow
  documented/MiSTer bitstream semantics. Optimize hot loops only after real-game list
  replay/title parity is established.
- The TE writes to shared main RAM through the BDA bus; implement a fast internal
  RAM path for the TE with the same endianness/address semantics as BDA bus helpers,
  and invalidate any CPU JIT blocks for written pages if code memory could overlap.
- Later, if game-specific gaps remain (long/point vertices, filters, Z/blend fixes),
  implement from the hardware patents/docs/MiSTer behavior and add regression dumps;
  do not claim Battle Tryst/Heat compatibility until their lists render correctly.

### 6.8 MPEG unit and decoder

- MAME's `m2_mpeg_device` is a stub, so a working pure C# implementation is new work.
  Split it into:
  - **M2 MPEG unit/control** at `0x00080000`: register set (config, interrupt, parser
    config, image size, forward/reverse prediction buffers, output DMA config, format
    config/input/crop/output, dither matrices, format size, alpha fill, quant tables),
    bitstream fetch/DMA from RAM, start-code parsing/driver handshake, picture
    completion and interrupts. MiSTer's `docs`/`rtl/m2_mpeg.sv` and `m2mpegd`
    protocol describe the behavior; reimplement independently.
  - **MPEG-1 video picture decoder (ISO 11172-2)**: parse picture/slice headers,
    Huffman/VLC tables, IDCT, motion compensation, prediction buffers, output pixel
    conversion into the M2 pixel format and stride/offset/crop/dither settings.
    Implement in C# from the ISO spec/clean-room sources (e.g., an MIT/BSD-licensed
    pure algorithm reference if fully compatible with 5DO's license) rather than
    copying GPL-3 helper code. Verify against MiSTer helper output dumps or an
    independent decoder on user-supplied test streams.
- Battle Tryst (and home prototypes) need MPEG video for FMV/stills; before the
  decoder is ready, mirror MiSTer's non-MPEG fallback where useful (game boots/plays
  with black FMV if the unit accepts data/raises interrupts appropriately), but
  do not mark video complete until pixels match.
- MPEG audio (Layer II) is a guest-side/Portfolio folio in home titles; for Konami
  arcade titles CD-DA/DSPP/YMZ280B cover audio. Track any home-console need separately.
  The pure-C# `M2Mpeg1AudioDecoder` now provides Layer II decoding for this path
  without adding hardware or machine state.
- **Implementation status (2026-12-30):** `M2Mpeg` implements the register file,
  big-endian lane access, 10 us buffer timer, bitstream DMA/current-next buffer
  refill, slice-end start-code detection, two-byte read-ahead with parser stepping,
  cropped-B rewind, page-keyed four-picture cache, output formatter (32 bpp ARGB,
  16 bpp CSC/dither/alpha, crop/stride, main-RAM bounds) and interrupt lines 26/20.
  `M2Mpeg1VideoDecoder` implements slice/macroblock VLCs, address stuffing/escapes,
  skipped macroblocks, intra/non-intra dequantisation and mismatch control,
  double-precision separable IDCT, half-pel motion compensation and I/P/B
  prediction. `M2Machine` wires the unit to shared RAM, CPU code-cache invalidation
  and state version 9 (registers, parser, slice bytes and reference pictures).
  Local validation: 10 new tests (I/P/B synthetic vectors, parser/refill/cropped-B,
  formatter, interrupts, save/resume, media-gated Battle Tryst FMV resume and pinned
  VDU display frame hashes at 15.6/16.5 s), 163 M2 tests passing; ffmpeg MPEG-1 I/P/B
  stream compared byte-for-byte to the local MiSTer helper reference decoder; 32
  Battle Tryst pictures replayed through `m2mpeg_unit` with identical bookkeeping
  and formatter rows; live Battle Tryst decodes ~30 pictures/s from ~15.2 s with
  zero decode errors and displays changing non-black FMV frames. Design and oracle
  details are in `docs/M2MpegDesign.md`. The pure-C# ISO/IEC 11172-3 Layer II
  audio decoder (`M2Mpeg1AudioDecoder`) is implemented and ffmpeg-validated
  within 1 LSB (no M2 hardware/state change). Remaining: other-title service-menu
  validation and end-to-end FMV/audio integration.

### 6.9 CDE, ATAPI/CR589, discs, and NVRAM

- Reuse `FiveDo.Storage` `DiscImageFactory.Open` / `ChdDiscImage` /
  `ITrackedDiscSource`: it already reads CD CHDs (v4/v5, CD codecs) with track tables,
  2048-byte user sectors and raw 2352-byte track sectors for CD-DA. It is pure managed
  C# and already used by 5DO, so no MAME CHD code is needed. `ChdDiscImage` mirrors
  MAME `cdrom_file`'s logical track layout: unstored track pregaps advance logical track
  starts (e.g. Polystars track 2 begins at LBA `0x2F2E`, matching MAME's TOC/leadout),
  and CHD raw reads skip each track's 4-frame alignment padding (`ExtraFrames`). Verify
  track layout/TOC and CD-DA sectors against MAME local discs.
- Port/implement the `m2_cde_device` registers/DMA and the needed ATAPI/CR589 subset
  (`IDENTIFY PACKET`, `TEST UNIT READY`, `REQUEST SENSE`, `READ TOC`, `MODE SENSE`,
  `READ CAPACITY`, `READ(12)`, `PLAY AUDIO`, `READ SUB-CHANNEL`, `PAUSE`, `STOP`,
  `ABORT`, plus CR589 INQUIRY/WRITE BUFFER/READ BUFFER if games use them). Drive
  sector reads from the disc source, model TOC/track data and CD-DA status; use MAME's
  `t10mmc`/`cr589`/`atapicdr` BSD sources as the behavioral reference. The MiSTer
  `m2_atapi.sv` notes its exact tested command subset/quirks; use it to guide tests.
- 93C46 EEPROM and M48T58: port simple serial EEPROM and timekeeper RAM/clock models
  (MAME `eepromser.cpp`/`timekpr.cpp` BSD-3 as reference). Store user NVRAM in 5DO's
  host NVRAM area under an M2-specific layout once integrated; include clock handling
  for Battle Tryst/Heat of Eleven (MiSTer notes their service menus show the clock).
- Implement 16-bit/32-bit lane swapping and DMA details exactly; boot ROM OS loading
  depends on CDE reset/DMA and ATAPI timing.

### 6.10 Konami I/O, YMZ280B, and board variants

- Implement board configuration as data (`M2BoardConfig`), not scattered conditionals:
  RAM bank sizes, raster config, presence of YMZ280B with sample ROM, timekeeper type
  and initial image, EEPROM initial image, M48T58/EEPROM address mapping, input
  profile (players, buttons, guns, DIP definitions), clone/parent ROM resolution.
- Konami I/O 0/1/SIO as above; map inputs to a `M2InputState` (coins, service, start,
  P1/P2/P3 joystick/buttons; gun X/Y 16-bit values 0..639/239 or 0..511/383 plus
  trigger/reload/aim-up; DIP switches). Reproduce MAME's off-screen-edge behavior
  and byte swaps; port default per-game input/DIP tables into the M2 catalog.
- YMZ280B: port MAME's BSD-3 device (registers, sample playback, ADPCM/Delta-T,
  timers/IRQs if used) or implement its register subset; mix stereo outputs at 0.5
  each per MAME. It is needed for Total Vice, Evil Night, Hell Night.
- Persist EEPROM/timekeeper separately from save states where appropriate; respect
  the EEPROM/NVRAM anti-swap check.

---

## 7. How the core appends to 5DO

### 7.1 Why it must be a sibling core

`FiveDoMachine` and its interfaces are 3DO-specific: `ICpuBackend` exposes ARM
CPSR/program counter and ARM cycles; `IAddressBus` documents the 3DO word-swapped
`address ^ 2` convention; `IFrameSink` receives a `VdlFrame` of parsed VDLP palette
lines; `IAudioSink` receives packed 32-bit stereo; `CoreRunner` is a concrete
`FiveDoMachine` runner; `MainWindow.axaml.cs` (11,787 lines) directly holds
`FiveDoMachine` and `CoreRunner`. Adding M2 devices inside `FiveDoMachine` would create
two incompatible machines in one type, bloat every 3DO operation, and conflict with the
3DO state format and frontend code.

The existing old design considered a C++ sidecar for license/performance reasons. This
research chooses pure C# and accepts that the core and its host integration are a
significant engineering effort.

### 7.2 Existing 5DO pieces that are reusable versus 3DO-specific

| Area | Existing 5DO code | Reuse for M2? |
|---|---|---|
| Disc/CHD reading | `FiveDo.Storage/Chd/ChdDiscImage.cs` (328 lines), `DiscImageFactory.cs`, `ITrackedDiscSource`, `DiscTrack`, `ChdSharp` | Yes — verified to open local Konami CHDs and local `3do_m2` CHDs; supports audio tracks/raw sectors. Note `OperaFileSystem` is 3DO-oriented and failed to mount local IMSA CHD; home filesystem parsing may need work. |
| Audio output | `FiveDo.Audio` (`AudioPipeline`, `AudioRingBuffer`, `Pcm16WavWriter`, `AudioTap`, `NullAudioSink`, OpenAL output) and `AudioFramePacer` | Yes — M2 is 44.1 kHz stereo like 3DO; add M2 mixer/sources feeding existing sink/pacing; adjust pacer only if needed. |
| State primitives | `FiveDo.Core` `IStateWriter`/`IStateReader`, `StateFormat`/`StateWriter`/`StateReader`, `StateCompression`, `StateCrc32` | Yes for container/serialization design; `StateSectionIds` has IDs 1–13 for 3DO; add M2 section IDs without renumbering (or use a separate M2 state document). M2 cannot load 3DO states. |
| Input plumbing | `FiveDo.Input` device/gamepad/keyboard infrastructure | Partially — raw device mapping and profiles can be reused conceptually; `IPbusSource`/PBUS encoding is 3DO-specific, so add `M2InputState` mapping. |
| Video | `FiveDo.Core.Models.VdlFrame`/`VdlLine`, `FiveDo.Video` (`VdlFrameUploader`, `FrameAssembler`, `FrameScaler`, `FrameHasher`, `VdlFrameMailbox`, recorders), OpenGL/Vulkan/Direct3D frontends | Mostly no for `VdlFrame`/palette/VDLP paths; reuse generic scaling/filter/hash/capture ideas and GPU backends only after adding a raw-frame upload path. |
| CPU | `FiveDo.Cpu/Arm60.cs` (1,236 lines), `Arm60.Jit.cs` (1,920 lines), `ICpuBackend` | No code reuse for PowerPC; reuse the JIT architecture/pattern (`DynamicMethod` block cache, interpreter oracle, invalidation) and test strategy. |
| DSP | `FiveDo.Dsp/Dsp.cs` (1,235 lines) | Not directly; original 3DO DSP interface/scheduling differs. Port Bulldog DSPP separately; compare arithmetic behavior with tests. |
| Machine/core loop | `FiveDo.Machine/FiveDoMachine.cs` (1,445 lines), `Quartz.cs`, `FiveDo.Host/CoreRunner.cs` (1,465 lines) | Patterns only; do not force M2 into `FiveDoMachine`. `CoreRunner` loop features (frame pacing, rewind, run-ahead, frame skip, recording, IPC) are valuable to preserve for M2, so an abstraction is needed (§7.3). |
| Library catalog/NVRAM | `FiveDo.Storage/GameDatabase`, scanner (`GameLibraryScanner.cs` 775 lines), `NvramStore`, `BiosResolver` | 3DO-specific scanner/game ID; add a separate M2 platform/catalog and NVRAM layout. 3DO game DB must not be polluted with unrelated M2 IDs. |
| Tests/benchmarks | `tests/FiveDo.Tests`, `benchmarks/FiveDo.Benchmarks`, `tools/FiveDo.DiffHarness` | Reuse test style and benchmark harness; add M2 folders/suites; differential harness can be adapted or a separate M2 oracle harness added. |

### 7.3 Integration strategy (phased, minimal risk)

1. **Standalone first**: build `FiveDo.M2` as a library plus a small headless test/CLI
   harness (e.g., in the new project's test host or `FiveDo.Cli` under a new `m2`
   command). Boot ROM execution, traces, TE dumps, and screenshots can all run without
   touching `MainWindow` or `CoreRunner`. This gets the hard emulation work validated
   while the other agent/main branch continues.
2. **Introduce a minimal generic session abstraction**: rather than rewriting all
   `CoreRunner`/`MainWindow` references at once, define a new interface layer with the
   subset M2 needs, e.g.:
   - `IEmulationSession` (start/pause/resume/reset/stop/run frame/invoke; input
     snapshot; save/load state; NVRAM/disc callbacks; status/events; rendered frame
     and audio sinks);
   - a generic `RawVideoFrame` (`Width`, `Height`, `Stride`, `PixelFormat`
     (`Bgra8888`/`Rgb555`/`Rgb888`), `Sequence`, reusable pixel memory) and
     `IRawFrameSink`;
   - adapt `FiveDoMachine` behind an adapter for the existing 3DO path (or keep
     `CoreRunner` and add `M2CoreRunner` initially), and implement `M2Machine` behind
     the same interface;
   - factor the frame pacing/audio-derived deadline/timing telemetry loop if practical,
     or write a parallel `M2CoreRunner` using `AudioFramePacer` and the same status
     semantics.
3. **Raw-frame presentation**: add a direct texture upload path to the existing
   frontend video controls/renderers for RGBA/RGB555 frames (nearest/bilinear plus
   existing filters where practical). Do not route M2 pixels through `VdlFrame`.
   Screenshot/recording/GIF/MP4 paths can consume the raw frame type; add `FrameHasher`
   support for M2 frame hashes. This is the main frontend work item.
4. **Platform/library/catalog**: add an explicit platform discriminator (3DO vs Konami
   M2; later home M2) so the existing 3DO `GameId` first-two-sector scanner does not
   mis-detect M2 CHDs. Add an `M2GameCatalog` containing set/parent names, boot/EEPROM/
   NVRAM/YMZ CRCs/SHA1s, CHD names, board config, input/DIP metadata, and
   compatibility labels. Scan pairs of ROM ZIP(s) + CHD, allow user folder layouts,
   validate required files with helpful errors. Do not bundle ROMs/CHDs.
5. **Host features**: map to existing UX in stages: video/audio/pause/reset/save states/
   screenshots/cheats-like memory tools (generic memory access), input config, DIPs,
   NVRAM persistence, fast-forward/slow motion/rewind if state snapshots support it;
   netplay/achievements/GDB/ODE/TAS are 3DO-specific and can be disabled or adapted
   later. Update CLI docs/JSON contracts alongside.
6. **Keep 3DO green**: all work is additive; run the full existing test suite and
   frontend smoke checks before merging. Add M2 tests alongside; do not modify 3DO
   behavior to fit M2. Resolve the `ImplementationPlan.md` entry only after the branch
   is accepted/merged.

### 7.4 Save states, NVRAM, and determinism

- Define an M2 save-state schema/version using the existing state container
  primitives and new section IDs or a self-contained M2 state document. Include both
  PPC602 states (GPRs/FPRs/SPRs/MMU/timers), main RAM, TE TRAM/PIP/registers/state,
  VDU registers, DSPP memory/DMA/FIFOs/state, CDE registers/DMA, ATA/CR589 state,
  EEPROM and M48T58 contents/clock, MPEG registers/buffers, board config/DIP/input
  latches, scheduler time and pending events. JIT-compiled delegates and hit counters
  are host-only; deterministic decoded sequence/window cache metadata is serialized
  because MAME's hash/compile-window history affects sequence boundaries and cycle
  flushing.
- NVRAM persistence should be separate from save states: per-set EEPROM/M48T58 files
  with defaults loaded from the user's ROM set; support reset-to-defaults and
  portable-mode paths following 5DO's existing `NvramStore`/portable paths.
- Current `M2Machine` state version 30 serializes both CPUs (including architectural
  ITLB/DTLB tags/protection bits/LRU masks, TGPR bank, VTLB snapshot,
  decoded window/sequence/block cache metadata and effective code pages),
  scheduler time/timers
  (including the rational DAC pull cadence/sample index, TE command-done timer, MPEG
  parser delay timer, and control-port DMA timer), VDU registers/frame sequence, DSPP
  code/data/core state/FIFOs/DMA channels and DSPP DAC timeline/lofi phase/history,
  Triangle Engine register file/TRAM/PIP/state,
  PowerPC 602 cycle timing state (pending/unflushed cycles and instruction count),
  MPEG registers (including `VBSCONFIG` and `DRIVERTYPE`), parser state/collected
  slice bytes/quant tables/page-keyed reference pictures, CDE
  CD/DMA/LCCD (including subcode enable)/GPIO/unique-ID state, control-port registers/DMA transfer
  state/diagnostics/output capture/pad count/per-pad audio channels/mouse/stereo-glasses pods/extended analog-stick, steering-wheel, light-gun, splitter, and 0x4B keyboard pod settings/queued scancodes, optional YMZ280B registers/voice state, M2Ymz280Stream anchor runtime/ring/speculation/commit/block state and lofi resampler phase/four stereo history taps, CR589 CD-DA playback
  position and MODE SELECT channel volumes, optional SplitterJr NVRAM/digits/flags/
  serial-line state, MicroSlot status/parser/input-FIFO/card-image state, PCMCIA
  per-slot configuration/VISA/card memory state, EEPROM and
  M48T58 contents/clocks, input state including the
  light-gun service/start/coin extension bits, all other implemented devices, main
  RAM and boot ROM.
- Determinism: no wall-clock/random dependence in emulation; the control port uses
  deterministic line-timed DMA and pad snapshots. Avoid unordered dictionary
  iteration/hash codes in hot state logic. Test save/load round-trips and replay
  determinism frame-by-frame.

### 7.5 CLI and UI touchpoints (when integration begins)

- CLI: add `5do m2 info <set/chd>`, `run`, `probe`/`trace` (headless frame/audio
  capture, state save/load) or a separate top-level command; output JSON consistent
  with existing CLI conventions; reuse WAV/frame output helpers where possible.
- Frontend: new platform filter/section in library; game details showing set/version/
  board features/DIP options/controls; a launch path selecting the M2 session; renderer
  raw-frame presenter; input profiles for joystick games and light-gun games (mouse/
  controller crosshair or absolute gun mapping; P1–P3); audio volume/CD mute/sound
  DIP; service mode button; NVRAM reset; compatibility label reflecting MAME/MiSTer
  status (e.g., "experimental" until playable).
- The 11,787-line `MainWindow` should not be rewritten wholesale. Introduce the
  abstraction at the launch/runner/frame-sink boundaries and conditionally skip 3DO
  only panels. Plan/measure this refactor before starting it; it is a separate
  integration workstream from emulation bring-up.

---

## 8. Porting map, milestones, and effort

### 8.1 Component mapping from references to C#

| C# component | Primary reference (pinned MAME, BSD-3 unless noted) | Secondary/behavioral reference | Notes / rough size |
|---|---|---|---|
| `M2Cpu` interpreter | `ppccom.cpp`, `ppccom.h`, `ppcfe.cpp`, `ppc.h`; use `ppcdrc.cpp` for quirks/FPU semantics | MiSTer `tools/ref/ppc602` (GPL-3, do not copy; trace replay tests) | MAME PPC core is ~11k lines C++ with DRC; C# interpreter likely 3–6k lines, JIT another 2–4k. |
| `M2Dspp` | `dspp.cpp`, `dspp.h` (and map/device glue in `3dom2.cpp`) | MiSTer `sim/dspp`, `rtl/m2_dspp.sv` (behavior only), IMSA `m2/dsp-audio.md` | ~1.5–2.5k C# lines including FIFO/DMA/oscillator. |
| `M2Bda` + subdevices | `3dom2.cpp`, `3dom2.h` | MiSTer `docs/hardware.md`, `docs/design.md`, RTL behavioral notes | ~2–3k C# lines (excluding TE/DSPP/CDE). |
| `M2Te` | `3dom2_te.cpp`, `3dom2_te.h` | MiSTer `rtl/m2_te.sv` + `sim/te` tests (behavioral oracle), IMSA `m2/triangle-engine.md` | ~3–5k C# lines; performance-critical; largest compatibility risk. |
| `M2Vdu`/frame output | `3dom2.cpp` VDU section | MAME screen configs, MiSTer `rtl/m2_vdu.sv`/`mt_vtiming.sv` | ~1k C# lines + new raw-frame sink. |
| `M2Cde`, ATAPI/CR589 | `3dom2.cpp` CDE section, `cr589.cpp`, `atapicdr.cpp`, `ataintf.cpp`, `atapihle.cpp`, `t10mmc.cpp` subset | MiSTer `rtl/m2_cde.sv`, `m2_atapi.sv`, `m2_cdda.sv` (behavior) | ~1.5–3k C# lines; reuse 5DO.Storage for discs. |
| YMZ280B + CD-DA mixer | `ymz280b.cpp`, `cdda.cpp`, `dac.cpp` | MiSTer `rtl/m2_ymz280b.sv`/`m2_cdda.sv` tests | ~1k C# lines + mixer. |
| EEPROM/M48T58 | `eepromser.cpp`, `timekpr.cpp` | hardware docs | ~300–600 C# lines. |
| Konami I/O/inputs/catalog | `konamim2.cpp` | MAME input tables; MiSTer `m2_guns.sv`/`m2_kio.sv` behavior | ~1k C# lines + metadata. |
| MPEG unit + decoder | No decoder in MAME (stub only); ISO 11172-2/11172-3 specifications + independent C# implementation (`M2Mpeg`, `M2Mpeg1VideoDecoder`, `M2Mpeg1AudioDecoder`, `docs/M2MpegDesign.md`) | MiSTer `rtl/m2_mpeg.sv`, `hps/m2mpegd` (GPL-3 reference only, not translated), IMSA `m2/mpeg-fmv.md`, Portfolio SDK register definitions | Implemented 2026-12-30/31: ~1.7k C# video decoder + unit, validated against local reference decoder; standalone Layer II audio decoder validated against 12 ffmpeg streams within 1 LSB. MPEG audio is guest software on M2, so it adds no hardware/machine state. |
| Host/state/tests | Existing 5DO patterns | MAME debugger traces, `tools/lua` concepts (GPL-3, reimplement) | Separate integration milestones. |

### 8.2 Milestones and exit criteria

Estimates are rough for one experienced developer, assuming the reference MAME build
and local media are available for oracle captures.

| Milestone | Work | Exit criteria / evidence |
|---|---|---|
| **M0 - Scaffolding and oracle (1-2 weeks)** | Create `FiveDo.M2` projects/tests; define memory/bus/state/frame/input interfaces; pin MAME oracle setup; generate initial MAME traces/screenshots from `polystar` boot ROM + CHD using local files. | Solution builds/tests with no copyrighted data; synthetic M2 state round-trip test; MAME boot trace and reference screenshot captured locally. **Complete:** scaffolding and 10 synthetic tests landed; local MAME 0.289 captured 10 ms CPU1/CPU2 boot traces and 1 s/3 s/5 s screenshots in `artifacts/m2-oracle/polystar/` (gitignored). |
| **M1 - PPC602 interpreter (3-6 weeks)** | Port PPC602 interpreter + MMU/exceptions/FPU/SPRs; implement boot ROM mapping/memory; unit tests; replay power-on boot trace and per-frame traces (CPU1/CPU2). | Boot trace instruction/register/memory match (no differences on generated trace); random/directed PPC tests pass; save/load state stable. **Complete:** `PowerPc602` interpreter with integer/branch/load-store/system/FPU instructions, BAT translation, exceptions, SPRs, and state save/load; 17 directed/random tests pass; CPU1 and CPU2 10 ms MAME traces replay with matching registers, PC, and CR, and the 8 MB Polystars RAM snapshot matches byte-for-byte. Per-frame trace checkpoints remain to be captured during M2/M3 timing bring-up. |
| **M2 - BDA + CDE + IO boot path (3-5 weeks)** | BDA units, interrupts/timers, VDU registers (stub raster), CDE registers/DMA, ATAPI/CR589 subset backed by `ChdDiscImage`, 93C46, M48T58, Konami I/O; run Polystars boot. | Polystars reaches OS load/title with frame/PC checkpoints matching MAME; CD command transcript matches; EEPROM protection passes; screenshots at checkpoints. **Complete for the boot path:** `FiveDo.M2` includes all listed devices, machine wiring, deterministic scheduler, and save states; 99 M2 tests pass (including local-media-gated Polystars boot-to-idle, 500 ms boot-frame render, FZ-35S BIOS boot-screen and home-prototype ISO mount tests, plus PowerPC 602 cycle-timing, YMZ280B lane-mapping, and M48T58 lane-mask/clock tests). With local Polystars ROM/EEPROM/CHD, the C# machine executes the ATAPI/CDE read path, reads the `GX623` EEPROM protection block, runs the boot ROM checksum, reaches the OS POW idle/task loop, and after the TE command-done interrupt fix continues through fileB/asset loading, CD-DA `PLAY AUDIO`, title/attract progression and recurring `READ SUB-CHANNEL` polling matching MAME's command order and ~33 ms cadence (C# trail is ~34-35 ms by 8 s). RAM matches MAME through the established 7.9 s checkpoint outside the TE framebuffer/TE-rendered regions. The CHD adapter now also matches MAME `cdrom_file` logical TOC/leadout (Polystars track starts `0, 0x2F2E, 0x633D, ...`, leadout `0x38B1F`) and raw alignment-padding skip. Full gameplay/input and long-run game-task parity remain M6 follow-up. |
| **M3 - VDU video (1-2 weeks)** | Full VDU display-list/scanline renderer, timers/interrupts, both rasters, raw-frame output, frame hashing/screenshot writer. | Polystars boot/title/attract screenshots compare to MAME (pixel/tolerance policy documented); VINT/VLOC timing trace matches; Hell Night/Heat raster frame shape correct. **In progress:** `M2Vdu` ports MAME's display-list parser/scanout (DMA headers/stride, DC/AV/LC/NOP commands, 16 bpp RGB555 expansion and 32 bpp direct pixels, horizontal/vertical doubling, borders/blank blocks, VRST and zero-framebuffer blanking), emits BGRA8888 `M2RawFrame` full-raster snapshots with visible crop, and presents at frame boundaries to `IM2FrameSink`. State version 8 includes PowerPC 602 cycle timing state, VDU frame sequence, DSPP, Triangle Engine, optional YMZ280B and CR589 CD-DA state. Synthetic Ntsc, Ntsc2 and ArcRes raster tests pass. Local Polystars frames at 500 ms and 1000 ms match MAME screenshots pixel-for-pixel (0 differing pixels in the 640x240 RGB888 crop; 56 colors at 500 ms); MAME VLOC checkpoints at 0.5/1/2/3/5/8 s match exactly and VINT matches except one game-written VLINE0 field near 3 s caused by CPU task timing. Local Polystars title/attract progression now renders: the 15 s frame at C# 15010-15020 ms matches MAME's `boot_15000ms.png` pixel-for-pixel (0 differing pixels; 1000/5000/10000 ms frames are exact), confirming VDU scanout across the title/attract scene; MAME's periodic Lua snapshot is taken on the next video-frame callback ~10-16 ms after the nominal request. MAME's interlace TODO remains for arcade presets; on the separate two-field home timing, `M2Vdu` now reports `VLOC` VIDEOFIELD, alternates `FV0A`/`FV1A` field VDLs, and combines them into 768x524/640x480 480i frames while retaining the `HomeNtsc` 640x240 field preview and treating `VDOUBLE` as a vertical-averaging flag there. VDU registers VDC0/1, FV0A/1A, AVDI, VDLI, VCFG, DMT0/1, LFSR, and VRST now support direct 8/16/32-bit reads and writes, and the Battle Tryst MPEG test pins rendered VDU display hashes at 15.6/16.5 s with save/resume display parity. |
| **M4 - DSPP + audio (2-4 weeks)** | DSPP interpreter/DMA/FIFOs/oscillator/IRQ; DAC pull timer; CD-DA + YMZ280B mixer; WAV capture. | Random DSPP programs and game DSP dumps match MAME traces; Polystars/Total Vice audio non-silent and matches MAME sample/RMS/peaks; YMZ280B tests match MAME port; audio ring pacing stable. **In progress:** `M2Dspp` wraps a pure-C# port of MAME's `dspp_bulldog_device` core: 16-bit interpreter (arithmetic/multiply/barrel shifts/flags/branches/stack/special moves/register bases+maps), host word port (code RAM, data memory/map registers, DMA stack, external controls), 32 FIFO DMA channels with 8-bit/SQXD/16-bit transfers, oscillator, output FIFO/audio-frame timer, and DSPP interrupt line 25. `M2Machine` advances the core each master cycle, attaches main-RAM DMA byte callbacks, and pulls stereo pairs via the MAME-style first-at-16.9345 Hz then rational 44,100 Hz DAC timer into `IM2AudioSink`; synthetic tests cover instructions/registers/branches/DMA/oscillator/SQXD/state. `M2Cr589` streams little-endian BIN/WAV CD-DA (588 frames/sector, 2352-byte raw audio sectors), decodes MODE SELECT audio-page per-channel gains, and mixes at MAME's 0.5 per-channel route gain; `M2Ymz280B` ports `ymz280b_device` (8 voices, ADPCM/PCM8/PCM16, looping, status/IRQ, 88.2 kHz internal stereo, optional ROM and `0x3e800000` register port) with a MAME lofi 88.2-to-44.1 kHz stream resampler (three-frame source divide, cubic interpolation, state version 20 phase and four stereo history taps) mixed at 0.5 per channel; `M2DspDacStream` models the two 1.536 MHz 16-bit R2R two's-complement DSPP DAC streams through lofi (source divide 35, `0xFEC18E` step, first-pull absolute phase/lookback alignment, held-value timeline) with state version 21 serialization, matching MAME DSPP spectral energy within ~1% and RMS within ~0.1% across the 35.5-40.9 s Total Vice gameplay window (remaining residual is DSPP sample/task timing); `M2WavAudioSink` provides buffered 44.1 kHz 16-bit stereo WAV capture. Unit/mixer/state tests cover both. Local MAME 8 s code-memory dump matches 1024/1024 words, `DSPX_CONTROL=1`/`DSPX_INT_ENABLE=0x101` match, and the first audio-frame 60-instruction PC/ACC trace matches modulo data-dependent counter timing; 9 s audio sink receives 394,222 stereo pairs, zero-valued because the booting game leaves DSPP channels disabled in both emulators. Local MAME CD-DA capture validation: the Polystars title track at 11.3 s (PLAY AUDIO LBA `0x338B8`, MODE SELECT volume `0xA8`) matches MAME's WAV bit-for-bit across all 205,079 overlapping frames (0 differing frames); `READ SUB-CHANNEL` LBA progression also matches MAME. The real-set YMZ280B lane mapping was fixed to match MAME's 64-bit PPC bus mask (`0xff00ff0000000000`, active byte offsets 0 and 2); on Total Vice the 34.3-35.3 s YMZ280B gameplay sound effect is emitted with matching RMS/peaks and, after the lofi resampler and `M2Ymz280Stream` stream-update passes and the MAME 0.289 TBL/DEC read-cost timing fix, spectral bands matching MAME within ~1% below 8 kHz, aligned waveform correlation ~0.995 with residual RMS ~25, and the same 22-sample stereo left/right lag (remaining residual is fractional source-sample phase from ~35 us CPU skew). The stream wrapper state serializes in machine state version 22. Remaining M4: other-title CD-DA/audio validation (Battle Tryst's 15-18 s opening-stream audio is now pinned); the standalone `M2Mpeg1AudioDecoder` now provides MPEG-1 Layer II audio decoding without hardware/state changes. |
| **M5 — Triangle Engine bring-up (4–8 weeks)** | Port TE registers, list parser, setup/edge/span, TM/DB, TRAM/PIP, point/bilinear; replay/compare MAME TE dumps from Polystars lists. | Dumped TE lists produce byte-identical memory/register results vs MAME; Polystars attract/title/gameplay renders; frame rate benchmark recorded. **In progress:** `M2TriangleEngine` (split across register/control, `Execute`, `Texture`, `Blend` partial files) now ports MAME's register file/write modes, command-list fetch/execution (`0x1` register writes, short vertices with strip/fan queue), setup/slope/sorting/W-range, edge and span walkers, texture mapper (PIP/TRAM layout, indexed/literal/PIP texels, point/bilinear, perspective `nr_invert`, MMDMA/PIPLOAD/compressed TEXLOAD, and hardware-bitstream regular TEXLOAD), destination blender (source 16/32 bpp read, blend coefficient selects, ALU, dither, Z test/update, clip/discard, 16/32 bpp write), interrupt handlers, and command-done timer. Regular uncompressed TEXLOAD is implemented in C# (MAME fatalerrors), including `TXTLDWIDTH` row cropping, `TXTCOUNT` rows, `SRCBITOFF`, hardware big-endian TRAM bitstream copy, literal depth (`3*cDepth + aDepth + SSB`), hardware-order TRAM extraction, and literal PIP bypass; three new synthetic TE tests cover row cropping, unaligned bit copies, MMDMA byte parity, and literal 16/32-bit sampling. MAME-unsupported long/point vertex paths still throw `NotSupportedException`; the RL flat-top endpoint swap follows MAME's commented intended branch and is covered by a wrapping fixed-point synthetic test; MAME's TODO LOD/filter quirks are preserved; compressed TEXLOAD instead implements the documented hardware decompressor (synthetic string/run/transparent group test) and Battle Tryst character-select/VS frames now render cleanly. 16 synthetic local MAME scenarios matched the 64 KB TE register dump plus framebuffer/Z-buffer bytes before the compressed-TEXLOAD correction; committed unit tests pin MAME-derived FNV hashes (state version 8). The command-done timer now raises MAME's `INTSTAT_IMMEDIATE_INSTR` (`0x200`, PowerBus line 29) instead of the wrong immediate status bit; this unblocks Polystars' stream/render task and the title/attract scene renders, with the 15 s attract frame at C# 15010-15020 ms (MAME's `boot_15000ms.png` capture callback time) pixel-identical to MAME. Remaining M5/M6: input/gameplay rendering and broader game-task parity remain; TE hot-loop hoisting/Span optimizations and the committed M2 benchmark project are landed, while long/point-vertex hardware extensions remain unimplemented as in MAME. |
| **M6 — Polystars MVP + performance (2–4 weeks)** | Full game loop validation, input/coin/start, NVRAM defaults, save states, deterministic frame/audio checkpoints; optimize hot paths/JIT as measured. | Polystars boots and plays through attract/first stage in headless harness; frame/audio state checkpoints; target real-time performance on reference x64 host (or documented gap with plan). **In progress:** local headless input smoke injects coin (16 s) and start (17 s), transitions through `SELECT CONTROL!` at 23 s and `STAGE 1 START!` at 30 s with TE frames rendering. PowerPC 602 instruction-cycle accounting matching MAME 0.289's 602 cycle table/branch folding/flush points and TBL/DEC 100-cycle read costs (state version 8) aligns the C# 15 s Polystars title/attract frame with MAME's `boot_15000ms.png` capture callback at C# 15010-15020 ms; with coin(16 s)/start(17 s)/start2(28 s) inputs, Total Vice frames match MAME pixel-for-pixel at the periodic snapshot times corresponding to nominal 15/24/26/28/30/32/35/36/38/40 s. Committed gameplay checkpoints, save/resume parity, a PowerPC 602 block cache/managed IL JIT, batched scheduling, VDU fast paths, and TE hot-loop optimization now pass all M2 tests; deeper title validation and remaining real-time performance tuning stay open. |
| **M7 - Remaining Konami sets (4-8+ weeks)** | Total Vice (YMZ + ntsc2), Evil Night/Hell Night (guns, M48T58, YMZ, arcres), Heat of Eleven (arcres/M48T58 + MAME soft-lock issue), Battle Tryst (compressed TE loads, M48T58, MPEG fallback then decoder); add MPEG unit/decoder workstream. | Each title reaches attract/playable state with documented compatibility; TE compressed loads validated; MPEG FMV/intro works or is explicitly documented as not yet; tests/checkpoints per game. **In progress:** Total Vice (ver EBA) boots to attract with `M2BoardConfig.CreateTotalVice()` and local media; its 15 s Konami-logo frame matches MAME pixel-for-pixel and its 19.5-30.5 s CD-DA title/next-track audio matches MAME's WAV within 1 LSB after alignment (YMZ280B inactive in that early window). Light-gun P4 service2/service3/start3/coin3 inputs are mapped and serialized in state version 8. With coin(16 s)/start(17 s)/start2(28 s) input injection, C# and MAME match pixel-for-pixel through level select, the `STORE ROBBERY` wait screen and gameplay at 15/24/26/28/30/32/35/36/38/40 s. Fixing the YMZ280B PPC 64-bit lane mapping (`0xff00ff0000000000`: register high byte at offset 0, data high byte at offset 2) made the 34.3-35.3 s real-set YMZ280B gameplay sound effect match MAME RMS/peaks within a few percent (now ~0.995 aligned correlation and ~25 RMS residual after the stream-update and MAME 0.289 TBL/DEC timing passes, with matching 22-sample stereo lag); YMZ280B remains inactive on the title screen. Matching the M48T58 lane mask (`0xff00ff00ff00ff00`, even byte lanes active with device byte = physical offset >> 1) and deterministic clock initialization unblocked the other timekeeper sets: Battle Tryst frames match MAME at 1/5/10/20/25/30 s (15 s is a screen transition whose adjacent sample matches), Heat of Eleven '98 matches at 1/5/10/15/20/25 s (30 s differs only in a small crowd-animation phase), Evil Night matches at 5/10/15/20/25/30 s with RTC CHECK OK (1 s differs only by MAME's light-gun crosshair overlay), and Hell Night matches at 5/10/15/20 s on its 512x384 ArcRes raster. Attract timing without inputs is now pinned for Evil Night/Heat of Eleven/Hell Night/World Soccer by `M2AttractCheckpointTests` with byte-identical save/resume state; service menus and deeper gameplay validation remain; Battle Tryst now has a compressed-TEXLOAD decoder and input-script character-select/gameplay checkpoint. **PO/TLB update (2026-12-31):** all probed sets execute real SR0 key=1 PO TLB translation (Evil Night ~472M translations/27.4k misses/399k TLB loads by 30 s; Heat ~425M/16.9k/74.4k; Hell ~472M/26.3k/398.5k; World Soccer ~570M/528/10.0k by 12 s), attract hashes remain unchanged from the pre-MMU/MAME checkpoints, and a host-only generational PO cache preserving LRU/way and fault behavior keeps local runtimes at or above baseline (World Soccer 12 s 26.0 s uncached to 21.8 s vs 21.1 s baseline). **MPEG update (2026-12-30):** `M2Mpeg`/`M2Mpeg1VideoDecoder` now decode Battle Tryst FMV MPEG-1 video (I/P/B, formatter 32/16 bpp, interrupts, state version 9): live local run begins decoding at ~15.2 s, emits ~30 pictures/s with zero decode errors (884 pictures by 45 s), and local reference-decoder cross-checks are byte-identical; committed `M2BattleTrystMpegTests` verifies FMV save/resume from 15.6 s to 16.5 s and pins non-black VDU frame hashes at both checkpoints with display parity after restore; `M2GameplayCheckpointTests` now drives coin/start and character-select confirmations to the Zankoku vs Nadjeed Stage 1 fight and pins character-select/VS, round-start, and knockdown gameplay hashes with save/resume parity from 28 s to 30 s (all frames render cleanly after the compressed-TEXLOAD decoder pass); other service-menu validation remains. **Light-gun gameplay update (2026-12-31):** coin at 24 s/start at 25 s drives Evil Night and Hell Night through the title, COURSE SELECT countdown, Chapter 1 transition, and 3D intro/hallway; MAME input-plugin snapshots match C# pixel-for-pixel at 24-40 s (Evil) and 24-42 s (Hell), while 2 media-gated `M2LightGunGameplayTests` pin exact-ms checkpoints and byte-identical 40 s to 45 s save/resume state. **Evil Night gun input (2026-12-31):** centered `M2KonamiIo` gun coordinates (`GunX=320`, `GunY=120`) plus repeated trigger pulses from 44 s reach the 50-52 s transition and 55-65 s `RELOAD YOUR GUN` gameplay; `M2EvilNightGunTests` pins 46-65 s exact-ms frame hashes and byte-identical 55 s to 65 s save/resume state; richer aiming and P2 reload simulation remain. **Evil Night audio update (2026-12-31):** C# and MAME native 44.1 kHz captures over the same 40-65 s gun script align at +752 samples with L/R RMS 655.8/632.7 vs 655.7/632.6 and waveform correlation 0.9927/0.9914 (per-2 s windows 0.997-1.000 at best lags 750-752, residual RMS 79/83); disabling YMZ280B drops 46-48 s correlation from 0.999 to 0.930 and 58-60 s from 0.999 to 0.961 (YMZ contribution 114 RMS overall, 258 RMS at 48 s); media-gated `M2EvilNightAudioTests` pins 1,102,505 frames, FNV-1a hash `0x11728035ABE4CCB7`, and L/R sum-of-squares. **Evil Night reload update (2026-12-31):** continuing the same centered-coordinate script with 100 ms P1 `AimUp` pulses every 1 s from 65.3 s enters the skeleton continue countdown at 66 s (`CONTINUE 19`), counts down through 67-78 s, and reaches `GAME OVER` at 80 s; media-gated `M2EvilNightReloadTests` pins 65/66/67/68/70/72/74/76/78/80 s frame hashes and byte-identical 70 s to 80 s save/resume state. A local MAME 0.289 reload probe (equivalent `AimUp` via `GUNY1=0` during pulses, centered `120` otherwise) is pixel-identical at 65/67/68/70/74/78/80 s; 66 s differs only in countdown callback phase (`18` vs `19`) and 72/76 s in skeleton animation phase from the 1-15 ms periodic snapshot offset. **Hell Night audio update (2026-12-31):** C# and MAME native 44.1 kHz captures over the same 40-65 s gun script (aligned at +8 samples) match overall L/R RMS 653.7/631.4 vs 653.6/632.3; outside 56.4-57.6 s correlation is 0.9916/0.9910 (most 2 s windows 0.999 at lags 8-9, residual ~83). The 56.4-57.6 s delta was isolated to the programmatic MAME trigger pulse applying on its next input frame during the 56.5 s skeleton transition: the same 40-58 s script without triggers matches sample-for-sample through 55.0-57.5 s (residual 0; overall L/R correlation 0.9955/0.9956, residual 60.7) across nothrottle/throttled/nodrc runs, leaving no DSPP emulation delta. YMZ isolation drops 50-52 s correlation 0.992->0.917 (234 RMS) and 54-56 s 0.9995->0.763 (176 RMS), total YMZ 102.6 RMS; media-gated `M2HellNightAudioTests` pins 1,102,505 frames, FNV-1a hash `0x212996A64491CFE3`, and L/R sum-of-squares, while `M2HellNightNoTriggerAudioTests` pins 793,804 frames, hash `0xD4BCFFDB584152F3`, and L/R sum-of-squares. **Evil Night service update (2026-12-31):** a 200 ms `Service` pulse at 22 s opens `MAIN MENU` (default cursor `I/O CHECK`); seven 100 ms Start pulses at 23.0-24.2 s select `BOOKKEEPING` and a 100 ms P1 gun-trigger pulse at 24.8 s opens `ADJUST SYSTEM CLOCK` (`DATE 2000/1/1 SAT`, `TIME 0:01:00`, GMT `0:00:25..30`); media-gated `M2EvilNightServiceMenuTests` pins 23.5/24.5/25.5/27/29/31 s hashes and byte-identical 29 s to 31 s save/resume state, while a local MAME service-input run matches 23.5/24.5 s pixel-for-pixel and differs on 25.5-31 s only in the date/time value lines (1,440-1,488 pixels within y49-119; host wall clock vs deterministic 2000-01-01). **Hell Night service update (2026-12-31):** the 11-item menu (no DIP-switch row) uses six 100 ms Start pulses at 23.0-24.0 s to select `BOOKKEEPING` and a 100 ms trigger pulse at 24.8 s to open `ADJUST SYSTEM CLOCK` (`DATE 2000/1/1 SAT`, GMT `0:00:25..30`); media-gated `M2HellNightServiceMenuTests` pins 23.5/24.5/25.5/27/29/31 s hashes and byte-identical 29 s to 31 s save/resume state, while a local MAME service-input run matches 23.5/24.5 s pixel-for-pixel and differs on 25.5-31 s only in the date/time value lines (1,323-1,357 pixels within y73-179). **Hell Night gun input (2026-12-31):** centered 512x384 coordinates (`GunX=256`, `GunY=192`) plus repeated 100 ms trigger pulses every 500 ms from 44 s reach the 44-55 s cutscene and 58-65 s skeleton gameplay/`RELOAD YOUR GUN` state; `M2HellNightGunTests` pins 44-65 s exact-ms frame hashes and byte-identical 55 s to 65 s save/resume state, and a local MAME multi-trigger run is pixel-identical at 44/46/48/50/52/55/60/63 s (58 s differs only in 202 pixels of shell-ejection animation and 65 s matches MAME at 64.99 s before MAME's next callback frame). **Hell Night reload update (2026-12-31):** continuing the same trigger script with 100 ms P1 `AimUp` pulses every 1 s from 65.3 s exercises mercury-switch reload through skeleton combat, red damage at 78 s, the `CONTINUE 19` countdown at 80 s, and `GAME OVER` at 100 s (held through 104 s); media-gated `M2HellNightReloadTests` pins 65/66/67/68/70/72/74/76/78/80 s and every even second 82-104 s, with byte-identical 90 s to 104 s save/resume state. A local MAME 0.289 reload probe (equivalent `AimUp` via `GUNY1=0` during pulses, centered `192` otherwise) is pixel-identical at every even-second checkpoint 80-104 s including `GAME OVER` (also 66/68/70/74/76 s); 65/72/78 s differ only in animation/callback phase. **Heat of Eleven '98 gameplay update (2026-12-31):** coin at 24 s, start at 25 s, and P1 Button A at 27 s select Brazil, advance through SELECT A VIEW and GROUP A ROUND 1, and reach the Brazil vs Scotland VS screen and match kickoff gameplay; MAME snapshots match at 24/25/30/38/40/42/45/48/50/52/55 s (26 s countdown and moving VS/gameplay frames differ only by MAME's next-frame snapshot callback), and a media-gated test pins 24-65 s checkpoints plus byte-identical 60 s to 65 s save/resume state; a Japan team-select script (seven Down and two Right pulses at 26.0-27.8 s, Button A at 28 s) reaches GROUP H ROUND 1, Japan vs Argentina VS and match kickoff through 70 s after a 1024-tick dual-CPU interleave fix prevents CPU1 from outrunning the MP `SuperMasterRequest`/`ServiceSlaveExceptions` handshake and dropping dispatches; media-gated `M2HeatOfElevenJapanGameplayTests` pins 56/58/60/61/62/65/68/70 s hashes with byte-identical 65-70 s save/resume state; other service pages and longer gameplay remain. **Heat of Eleven '98 service update (2026-12-31):** a 200 ms `Service` pulse at 22 s opens the service `MAIN MENU` (default cursor `I/O CHECK`); two 100 ms Up pulses at 23.5/23.8 s wrap to `BOOKKEEPING` and a 200 ms Start pulse at 24.5 s opens `ADJUST SYSTEM CLOCK` (`2000/01/01(SAT) 00:00:24..29`); media-gated `M2HeatOfElevenServiceMenuTests` pins 23.5/24.2/25/26.5/28/30 s hashes and byte-identical 28 s to 30 s save/resume state, while a local MAME service-input run matches 23.5/24.2 s pixel-for-pixel and differs on 25-30 s only in the system-clock text line (1,504-1,553 pixels within y294-306; MAME shows host wall clock vs deterministic 2000-01-01). **Heat of Eleven '98 audio update (2026-12-31):** media-gated `M2HeatOfElevenAudioTests` pins C# 40-65 s gameplay audio (1,102,505 frames, FNV-1a hash `0x2D8A8FE53CE3B866`, L/R sum-of-squares 1,476,153,030,971/1,102,708,383,920); component comparison against MAME native 44.1 kHz shows exact CD-DA at 44-49 s (lag 0), while 40-43/57-65 s depend on MAME Lua input-pulse frame phase (unshifted restarts CD-DA ~1860 samples late; shifting MAME pulses 20 ms earlier aligns CD-DA restart to ~8 samples, 41-43 s DSPP residual correlation 0.997 at +8 and 57-59 s 1.0/0.71/0.81, but 60-64 s DSPP RMS matches with low ~0.2 correlation; -37 ms selects a different branch); a follow-up 23980/24980/26980 ms alignment matches gameplay frames at 60/63/65 s to 61/77/88 differing pixels and total audio sample-for-sample at +8 samples through 59.25 s and 60.75-61.25 s, leaving DSPP-only transient events at 59.25-60.5 s and 61.5-64.75 s open. **Total Vice regional update (2026-12-31):** AAB/JAD/UAC CHDs and AAC/EAC raw cue/bin dumps stop at the shared 1 s color bars (0x3B7A7641) and 5-15 s solid-green frame (0xF14AB995); MAME matches the green stop at 5/10/15 s (1 s differs only by the light-gun crosshair overlay) and `M2TotalViceRegionalTests` pins checkpoints plus 5 s to 10 s save/resume state; regional gameplay awaits working dumps/protection. **Battle Tryst service update (2026-12-31):** a 200 ms `Service` pulse at 22 s opens the service `MAIN MENU` (default cursor `GAME MODE`); a 200 ms Up pulse at 24 s selects `BOOKKEEPING` and a 200 ms Button A pulse at 26 s opens it, showing the live M48T58 `CLOCK ADJUSTMENT` (`Jan 1 2000 00:00:26..29 GMT`) and confirming guest timekeeper clock wiring; media-gated `M2BattleTrystServiceMenuTests` pins 23.5-30 s frame hashes and byte-identical 28 s to 30 s save/resume state (MAME 0.289's stubbed MPEG leaves Battle Tryst black after ~15 s, though injected `Service 1`/`Service Mode` guest I/O reads match C#), while broader service pages remain open (240 M2 tests passing). **Battle Tryst audio update (2026-12-31):** media-gated `M2BattleTrystAudioTests` pins the DSPP-only (CD-DA inactive) no-input 15-18 s opening-stream mix: 132,301 frames from 15 s, FNV-1a hash `0x36330F6EF2F52F51`, L/R sum-of-squares 46,724,712,944, with the 16-18 s segment (88,200 frames, `0x8E4A12BB1E8330B1`, sums 39,093,597,152) and save at 16 s resumed to 18 s byte-identical for frames, audio, and state. C# applies the game's 0.72 opening-stream volume (DSPP data word `0xD4`=0x0E31); MAME 0.289's stubbed MPEG unit is consistent with the game's FMV/theater path stalling before the 0.72 volume command (MAME stays at default 1.0, DSPP `0xD4`=0x13B6) and its DSPP output holds stale values after ~15.5 s, so MAME matches only the overlapping 15.25-15.50 s capture window's waveform shape at +2573 samples (correlation 0.9999, MAME/C# gain 1.389x) and is a partial oracle; C# audio is pinned directly. Standalone MPEG-1 Layer II audio decoding is implemented and ffmpeg-validated in `M2Mpeg1AudioDecoder`. |
| **M8 — 5DO integration (4–8+ weeks)** | Session abstraction/raw-frame presenter, M2 runner, platform/catalog/library scanning, input UI/profiles, save/NVRAM UI, CLI commands, packaging/docs/licensing. | Launch/play M2 from 5DO UI and CLI without regressing existing 3DO tests/smoke; docs/notices updated. |
| **M9 - Home FZ-35S/prototype research (unknown)** | Home BIOS (`fz35_jpn.bin` present/verified), home board/controller/CD differences, boot/OS path; IMSA/Olds/Shooter2d media parsing including IMSA volume. | Not promised; requires legal BIOS dump and hardware documentation; reuses BDA/TE/DSPP/VDU/CDE. **In progress:** `CreateHomeFz35s` + `HomeNtsc` boot the verified BIOS to its `Please Wait . . .` screen with correct 33.333/66.667 MHz clock detection; CDE/LCCD CD now loads signed prototype media through DIPIR/OperaFS/`System.m2` to a full 640x240 banner frame (`ponponland.iso`, 10 s emulated); Portfolio OS v3.0 source and `multimega`/`poly-wip4`/`ponponland` OperaFS images are catalogued/mounted. Two-field 480i interlace now alternates `FV0A`/`FV1A` fields (`VLOC` VIDEOFIELD) and combines them into 768x524/640x480 frames (synthetic and media-gated tests; the BIOS `Please Wait` screen and the banner both render full 480-line interlaced frames). The control-port/DMA model and virtual M2 pad now let the Portfolio `controlport` driver/EventBroker run (DMA transfers every field; state version 11), and Start+A on the banner launches the next prototype scene; regular uncompressed TE `TEXLOAD` is now implemented, and local probing renders the startup-disk menu, loading screens, title card, and a no-input attract sequence with changing full-screen scenes through 35 s. The home SplitterJr battery-backed RTC/NVRAM is implemented at `0x3d000000` with serial nibble protocol, deterministic calendar tick, battery-image loading, and machine state version 12 serialization. The home CDE also implements `M2MicroSlot` (status/clock/reset, `RWS`/`WOB`/`WO` commands, optional slot-0 MicroCard storage image, generic/storage-card read/write protocol, and machine state version 13 serialization) and `M2Pcmcia` for slots 5-7 (device-detect/state/conf/VISA-conf registers, setup/cycle timing readback, slot 5/6 common/attribute memory windows, synthetic VISA ROM download, optional card images, and machine state version 14 serialization). The CDE DMA path now supports PowerBus-to-BioBus writes at 8- and 16-bit widths, readable current/next descriptor registers, chained next descriptors, and fixed BioBus addressing for I/O-space setups, including DMA writes into PCMCIA card memory. Control-port output capture, per-pad audio-channel settings, and 1-4 daisy-chained M2 pads (`PadCount`, `Player1`..`Player4`, `StartMask` bits 0-3) are serialized in machine state version 16, `CDE_GPIO1`/`CDE_GPIO2` registers/input levels in version 17, optional mouse/stereo-glasses control-port pods in version 18, and the CDE Dallas/LoneStar unique-ID interface in version 19 (FZ-35S config uses a synthetic serial-1 ROM). Next blockers: physical/signed MicroCard/PCMCIA media validation and additional prototype/OS validation; unsigned `multimega.iso` is correctly rejected by the retail RSA check. Media-gated `M2HomePrototypeTests` now pins the signed `ponponland` no-input attract sequence at 10/12/15/20/25/30/35 s (`0x2E175A95`/`0x04103EB5`/`0x20803ACF`/`0x30628539`/`0xDA009519`/`0x68046615`/`0xF88595ED`), the 640x480 combined interlaced frame at 10 s, and 30 s to 35 s save/resume parity; verifies `multimega.iso`, `poly-wip4.iso`, and `shootr2d.chd` stay at the RSA `Please Wait` frame `0x66C6DB61` (no control-port DMA at 5 s); and pins Oldsmobile disc 2 (companion browser disc, 812 entries, no root `LaunchMe.m2`) at `Please Wait` 1 s (`0x66C6DB61`), 2 s (`0x1676B56F`), `Now Loading ...` 5 s (`0x69CA5E55`), and black 10 s (`0x858E7DC5`) with active control-port DMA and 5 s to 10 s save/resume parity; a scripted periodic Start+A progression (250 ms pulses every 1 s from 10 s) pins the 12 s startup-disk prompt (`0x5160BA62`), 16 s transition (`0xCE222ED3`), 18 s PONPON selection screen (`0x1268820A`), 20 s scene-select screen (`0xDA824575`), and 22 s difficulty/options screen (`0x635AB03B`) with byte-identical 20 s to 22 s save/resume frames, audio, and state (245 M2 tests passing). |

Overall rough estimate for one developer: **6–12+ months** to a broad, tested Konami
M2 implementation (comparable to the old estimate for a C# port), with M1–M6 being the
critical feasibility path. Parallel work on CPU, TE, DSPP, and frontend abstractions is
possible if multiple developers are available, but keep one deterministic state/memory
model and merge through tests.

---

## 9. Verification and differential testing

### 9.1 MAME oracle

MAME is the primary behavioral oracle. Its debugger can generate captures on the local
Konami sets; MiSTer's `tools/lua/m2_capture.lua` and `ppc_trace.lua` document the
capture concepts (they are GPL-3; write equivalent scripts in our tooling rather than
copying them):

- **PowerPC traces**: register snapshot before each instruction, instruction word,
  every data access (address/bits/data) for a CPU; from power-on for the boot ROM and
  one frame from attract mode for each CPU. Replay in C# and compare architectural
  state and memory. Note MAME may omit dead CR0/CA updates; compare observably used
  state and add directed tests for updates.
- **TE dumps**: dump RAM, TE registers/TRAM/PIP before successive lists, run one list,
  compare every byte changed after the list. Use randomized lists as well as game
  captures; cover textures/blending/Z/discards/compressed and regular TEXLOAD.
- **VDU screenshots/frame checkpoints**: capture MAME screen output at frame numbers
  from power-on/title/attract for both raster configs; compare with a documented
  pixel/format policy (MAME RGB32 expansion vs C# conversion). The C# renderer's
  BGRA8888 output uses the same 5-bit-field expansion as MAME's `pal555(..., 10, 5, 0)`
  and keeps 32-bit framebuffer words verbatim, so the visible 640x240 RGB888 crop is
  compared with zero tolerance wherever the VDU/TE paths are implemented; any
  remaining TE/game-state mismatch is documented per checkpoint rather than hidden by
  a tolerance. Boot-pattern frames at 500 ms/1000 ms currently match 0 differing pixels;
  the C# 15 s title/attract frame at 15010-15020 ms matches MAME's `boot_15000ms.png`
  with 0 differing pixels (MAME's Lua periodic snapshot lands on the next 59.36 Hz
  video-frame callback, ~10-16 ms after the nominal 15000 ms request; the C# 15000 ms
  frame differs only by scanout position/progression at that earlier time).
- **DSPP/audio**: random programs against MAME's `dspp.cpp` interpreter; actual
  game DSP program dumps; audio WAV comparison (sample values, RMS, spectral/peak
  checks) for DSPP, CD-DA, YMZ280B and the mix. Local-only Polystars CD-DA captures
  under gitignored `artifacts/m2-oracle/audio_mame/` are compared 1:1 with the C#
  `M2WavAudioSink` output: after aligning the 11.3 s title-track start (MAME has 2,604
  leading stream-silence frames and a 638-frame stale previous-track tail at the
  MODE SELECT unmute), all 205,079 overlapping frames are bit-identical; C# sample
  cadence is the exact rational 44,100 Hz rather than a rounded tick period. Local
  Total Vice YMZ280B audio with `M2Ymz280Stream` and the MAME 0.289 TBL/DEC read-cost
  fix aligns at ~0.995 per-channel correlation / ~25 residual RMS with the same
  22-sample stereo lag as MAME; the remaining residual is fractional source-sample
  phase from ~35 us CPU skew.
- **CD/ATAPI**: compare command transcripts (commands, responses, sector reads,
  status/IRQ) for boot and gameplay; CD-DA track reads against CHD.
- **Input/gameplay smoke**: committed media-gated tests in
  `tests/FiveDo.Tests/M2/M2GameplayCheckpointTests.cs` drive Polystars and Total Vice
  with fixed coin/start/button/stick scripts and pin frame-hash checkpoints (checkpoint
  times follow MAME's periodic snapshot capture callback after the nominal request); save-state
  snapshots at 35 s resumed in a fresh machine match the original at the end of the
  script in frame hash, audio stream and serialized state bytes. Local MAME oracle runs
  confirm pixel parity for the same input scripts, including Polystars stick movement
  during gameplay.
- **Whole machine**: frame/audio/state hashes at checkpoints; deterministic replay of
  input scripts for title/attract/play; compare PC, frame hash, audio hash, and state
  hashes against MAME where MAME is working, and against MiSTer/hardware evidence where
  MAME is flagged not working.

### 9.2 Local test media

- Arcade: user-supplied `polystar`, `totlvice`, `evilngt`, `hellngt`, `btltryst`,
  `heatof11` ROM ZIPs + CHDs under `G:\MAME` (present locally; do not commit).
- Home/prototype (separate track): `G:\MAME\MAME Software List CHDs\3do_m2` (present
  locally, plus `oldsmobile` disc 1 missing; verified `fz35_jpn.bin` BIOS present).
- Synthetic/unit tests: random instruction programs, synthetic DSPP programs,
  synthetic TE lists and CHD/ISO fixtures built by tests (no copyrighted data).
- Real hardware evidence remains the final arbiter for speed/timing and for features
  MAME gets wrong; MiSTer captures/notes are useful secondary evidence and MiSTer
  hardware is an independent implementation, but not a substitute for pure C# tests.

### 9.3 Test layers

- Unit tests for endian/lane access, address decode, PPC arithmetic/FP/exceptions/MMU,
  DSPP instructions/DMA/FIFO, TE register/list/math, VDU scanout, ATAPI commands,
  EEPROM/M48T58, save/load round-trip.
- Golden/differential tests gated on local reference captures/ROMs (skip cleanly when
  absent, like existing 5DO reference tests); never commit copyrighted captures that
  contain game content.
- Integration tests with headless frame/audio hashing and input scripts; performance
  benchmarks in `benchmarks/FiveDo.Benchmarks` or a new M2 benchmark project.
- Later cross-platform validation using the repo's documented Linux/ARM64 VM gates
  (Windows x64, Linux x64, ARM64 Linux, Windows ARM64) once the core exists and is
  integrated; record evidence in `docs/Compatibility.md`, `docs/KnownIssues.md` as
  appropriate.

---

## 10. Performance feasibility

The active M2-B work plan (phases, profiling steps, per-title acceptance benchmarks, and
the pure-C#/native-fallback go/no-go gate) is [M2PerformancePlan.md](M2PerformancePlan.md).

### 10.1 Workload and target

At ~59.36 Hz, one NTSC frame is ~16.85 ms (59.36 fps); the M2 clock is 66.67 MHz.
MiSTer's design notes measured Polystars attract frame 900:

- `ppc2`: ~557,000 instructions per frame outside its idle loop (~33 M/s, about a
  third floating point); `ppc1`: ~284,000 outside idle.
- The full per-frame traces (including idle loops) are about 1.30 M and 1.32 M
  instructions, i.e. ~2.6 M PPC instructions/frame total (~150+ M instructions/s
  combined at 60 fps).
- MiSTer says real-time needs at most ~2 clocks/instruction per CPU at 66.67 MHz for
  the busy code; cache misses included on FPGA.

The TE also does three lists per Polystars attract frame (design notes: about 0.13,
0.65, and 0.94 M clocks at 66.67 MHz with slow memory = ~1.7 M clocks/frame), i.e.
comparable work to the CPUs. DSPP at 44.1 kHz is comparatively cheap.

For C#, the frame budget is ~16.7 ms for both PPCs + TE + VDU + DSPP + CD/DMA. A
naive PPC interpreter is unlikely to hit 150+ M guest instructions/s alongside heavy TE;
a managed IL JIT and optimized TE are likely required for full-speed Polystars (and
other titles) on x64. The existing 5DO ARM benchmark provides a sanity check: its
tuned interpreter/JIT runs synthetic ARM at roughly 172 MIPS reported on the dev
machine (README/Performance notes), and the managed IL JIT compiles hot straight-line
blocks. PPC instructions are more complex and dual-CPU scheduling adds overhead, but
a block JIT with direct RAM fast paths is the right starting point. Treat the
performance target as a milestone to measure early (M1/M5), not a guaranteed outcome.

### 10.2 Performance design choices

- **Zero-allocation hot paths**: no per-instruction/per-pixel allocations; reusable
  arrays/frames; avoid LINQ/foreach interface dispatch; use structs/spans.
- **CPU**: interpreter first for correctness; add `DynamicMethod` basic-block JIT with
  direct memory fast paths, block cache, and write invalidation. Inline common integer
  ops, branches, loads/stores, and simple FP in JIT blocks; fall back for MMIO,
  exceptions, translation changes, self-modifying code, and cold opcodes. Do not
  emulate cache timing unless required for compatibility; avoid cache simulation in
  the inner loop.
- **TE**: port MAME semantics with flat `byte[]`/`Span` RAM access and inline helpers;
  specialize common pixel paths (16-bit no-blend/Z, textured point/bilinear) while
  keeping a slow reference path for every combination; keep lookup tables; avoid
  bounds checks/delegate calls in per-pixel loops using proven-safe `Unsafe`/refs.
  Measure with real game lists; do not start with GPU/threading because pixel-exact
  ordering and determinism are easier to guarantee single-threaded. If needed later,
  SIMD (`Vector128`/`Vector256`) for colour math/clears and deterministic parallel
  span rendering can be evaluated with byte-exact tests.
- **Memory**: main RAM big-endian helpers should compile to fast bswaps; consider
  caching decoded/loaded values locally per instruction/span. Keep code paths simple
  enough for .NET's JIT to inline/vectorize.
- **Audio/DSPP**: interpreter is sufficient; avoid over-optimizing before profiling.
- **Scheduling**: batch CPU execution and timers to amortize event checks, similar to
  5DO's 16-cycle ARM batches; profile interrupt/timer checks.
- **Measure early**: extend the benchmark harness with M2 workloads (CPU trace replay,
  TE list replay, full Polystars frames), track ms/frame, GC allocations, and p99
  frame times; gate regressions.

**Measured local baseline (2026-12-21, dev x64 host):** a headless 16 s Polystars run
(two CPUs, DSPP, CD-DA, VDU, TE, ATAPI/CHD) originally took ~31.3 s wall. Caching the
`M2Bus` region lookup per 64 KB page and adding an inlined no-timer fast tick to
`M2Scheduler` reduced this to ~24.2 s with bit-identical captured audio and passing
MAME trace tests (~1.29x speedup, still ~0.66x real time). Adding the MAME PowerPC 602
per-instruction cycle/branch-folding model and per-tick stalls (`StepCycle()`),
together with the YMZ280B lane fix and timing state, measures ~27.4 s wall for the same
16 s Polystars run (~0.58x real time; the tick loop now charges realistic cycles and
stalls rather than one instruction per tick). CPU sampling still shows
`PowerPc602.Step`/`StepCycle` dominating, followed by bus/address translation and the
machine loop; TE was minor during boot/early attract. Next performance work should
target a pure-C# basic-block cache/JIT for the interpreter and batched scheduling
rather than further micro-tweaks, and should add a committed M2 benchmark path for
regression gating.

**Measured optimization pass (2026-12-22, same dev x64 host; host timing is noisy,
so figures are representative runs):** the committed `benchmarks/FiveDo.M2.Benchmarks`
project now covers the synthetic `StepCycle` CPU mix, solid/textured TE workloads, the
full synthetic M2 machine, and optional local-media Polystars/Total Vice timelines.
Against the pre-optimization branch baseline: 950-frame Polystars went from 30.15 s
(~0.53x real time) to 17.54 s (~0.91x; another run 16.90 s, ~0.95x); 950-frame Total
Vice measured 14.50 s (~1.10x); synthetic machine 180 frames went from 7.11 s (~0.43x)
to 2.10 s (~1.44x; ~2.0 s in another run) with the same checksum; steady-state 600-frame
TE runs improved from ~495 ms to ~435 ms (solid shaded) and from ~359 ms to ~309 ms
(textured point) with unchanged framebuffer hashes (~12-14%). The host-only decoded
block cache/managed IL JIT, 16-cycle batching with per-cycle scheduler time reporting,
VDU raster fast paths, and TE hot-loop hoisting do not change serialized state (version
8); 106 M2 tests and 3,561 solution tests pass, including the new differential tests in
`PowerPc602BlockJitTests`. Remaining bottlenecks are interpreter fallback for cold or
unsupported blocks, per-basic-block JIT dispatch, raster register polling (VLOC/VDU),
and TE per-pixel texture/blend paths; local-media boot still allocates ~90 MB mostly
from CHD/CD loading.

If pure C# cannot reach full speed for some titles on the minimum target hardware after
JIT/optimization, the product can still ship with documented accuracy/speed
tradeoffs or require a faster host; the project direction remains pure C# rather than
introducing a native sidecar. Do not silently drop determinism/accuracy for speed
without documenting it.

---

## 11. Licensing and distribution

- **5DO license unchanged**: FreeDO modified GNU LGPL (non-commercial donationware),
  with the separate GPL-2.0 4DO game database data component as documented in
  [Licensing.md](Licensing.md). M2 support does not relicense 5DO.
- **MAME code**: individual M2/PPC/DSPP/ATA/sound files are BSD-3-Clause per their
  headers and may be ported to C# with copyright/license notices preserved and
  attribution added to `THIRD-PARTY-NOTICES.md`. Do not copy GPL-only MAME files;
  audit any additional dependency before use. MAME as a whole is not linked or shipped.
- **MiSTer**: GPL-3.0-or-later. Use it only as a behavioral reference/test oracle;
  do not translate its RTL/C++ into 5DO or copy its scripts/helper into product code.
- **IMSA recomp docs**: MIT; retain notice if quoting/adapting documentation, and do
  not copy its third-party runtime code or game assets.
- **MPEG**: implement independently from ISO 11172-2 and/or use a permissively licensed
  pure algorithm reference whose license is compatible with the project; avoid
  copying GPL-3 MiSTer helper code. Verify license provenance before adding any
  third-party decoder source.
- **User media**: no ROMs, BIOS images, CHDs, ISOs, or extracted game assets in the
  repo or release bundles. The scanner/catalog stores hashes/metadata only. Keep test
  captures free of copyrighted content or gitignored/local-only.
- **Notices/docs**: when code lands, update `THIRD-PARTY-NOTICES.md`, `README.md`,
  `docs/Licensing.md` (attribution facts if needed), About/licenses UI if appropriate,
  and release checks. Add MAME M2 source attribution (Phil Bennett, Aaron Giles,
  R. Belmont, smf, and other authors per headers) alongside 5DO's existing credits.
  The completed M2 attribution and BSD-3-Clause text live in
  [`M2-Notices.md`](M2-Notices.md), which ships in every bundle.
- **Bundles**: `package-bundle.ps1` copies `docs/M2-Notices.md` into the bundle docs
  and the release workflows assert the M2 self-test checks in every smoke run.
- **Trademarks**: 3DO, Panasonic, Konami, MiSTer, etc. belong to their owners; no
  endorsement implied.

---

## 12. Risks, open questions, and decisions

### 12.1 Risks and mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| Pure C# speed for dual 66.67 MHz PPC + heavy TE | May not reach 60 fps / playable speed | Interpreter first, measure early (M1/M5); managed IL JIT; optimized TE/Span/Intrinsics; if needed reduce scope/optimize further; never introduce native sidecar without an explicit project decision |
| MAME TE gaps/incompleteness (regular/long/point vertices, filters, LOD, compression) | Some titles may not boot/render identically; Battle Tryst/Heat flagged not working in MAME | Port MAME baseline; fill gaps from hardware docs and MiSTer behavioral oracle; add dumps/tests; document unsupported features honestly |
| MPEG not implemented in MAME | Battle Tryst intro/FMV and home prototypes need new decoder/unit | Separate workstream; implement unit + ISO 11172-2 C# decoder; first allow non-MPEG boot/fallback, verify with oracle dumps/captures |
| Home prototypes not supported by MAME/MiSTer | Local `3do_m2` CHDs cannot be expected to run soon; missing `oldsmobile` disc 1 and home machine model | Keep home track separate; BIOS is now verified; confirm user priority; reuse BDA/TE/DSPP/VDU/CDE for later FZ-35S board work |
| Frontend coupling (CoreRunner/MainWindow/VdlFrame) | Large refactor, schedule/regression risk | Standalone core + CLI first; introduce narrow session/raw-frame abstraction; keep existing 3DO path intact and test it |
| CPU semantic mismatch (MAME DRC vs real 602, floats, exceptions) | Boot/game incompatibilities; differential test failures | Replicate MAME-compatible semantics first; generate MAME traces; directed/random tests; document real-602 option later |
| Timing/scheduling mismatch (TE sync, VDU timers, CPU2 DEC) | Game hangs, speed differences, unstable long runs | Deterministic fixed-point scheduler; validate traces/boot handshake; expose options for known MiSTer/MAME differences; long-run soak tests |
| Bus/lane/endianness subtleties (64-bit PPC bus masks, byte swaps) | Subtle data corruption/boot failures | Explicit bus-lane tests vs MAME; test byte/halfword/unaligned accesses; keep access helpers centralized |
| CHD/media variants and NVRAM protection | Some sets/regions fail to boot/validate | Use 5DO.Storage CHD reader; support ROM parent/clone resolution; validate EEPROM/timekeeper defaults and NVRAM persistence; document bad dumps/regional status |
| Licensing contamination (GPL-3 MiSTer, GPL MAME files) | Distribution/legal risk | Strict BSD-3 MAME-only sourcing + audit, MiSTer reference-only, independent MPEG, notices/tests; legal review before release |
| Scope creep (netplay/achievements/TAS/UI) | Delays core | Disable/adapt 3DO-only features initially; focus on boot/play/save/input/audio/video first |
| State format/version drift | Save states break across code changes | Versioned M2 state sections; round-trip tests; keep JIT caches out of state |

### 12.2 Open questions

- **Target priority**: Konami arcade first is recommended because the references are
  strongest and the media is locally present; confirm whether the unreleased home
  prototypes (`imsa`, `oldsmobile`, `shootr2d`) are also a must-have near-term goal.
  The verified `fz35_jpn.bin` BIOS is now present locally; the home boot/boot-ROM,
  controller, and media track still need hardware documentation and a plan; MAME's
  stub is not enough.
- **Minimum host target / performance bar**: what hardware must reach full speed for
  Polystars and other titles? This drives how aggressively to build the PPC JIT and
  TE optimizations before frontend integration.
- **Frontend feature set for first M2 release**: which existing 5DO features must work
  from day one (save states, rewind, run-ahead, netplay, achievements, GDB, CLI
  movies/input scripting)? Start with core run/save/input/audio/video and add others
  deliberately.
- **MPEG source strategy**: independent ISO 11172-2 C# implementation vs porting a
  permissively licensed decoder; confirm license/quality before committing.
- **Home/prototype CD interface**: `multimega`, `poly-wip4`, `ponponland`, and Olds/Shooter2D
  mount with the existing OperaFS parser; `imsa racing.chd` is a 16-byte-shifted dump.
  The CDE/LCCD CD command/status FIFO, CD DMA, and LCCD protocol are now implemented:
  the retail FZ-35S BIOS boots the signed `ponponland.iso` prototype through DIPIR,
  OperaFS, and `System.m2` to a full banner frame, while unsigned `multimega.iso` is
  rejected by the RSA check. Two-field 480i interlace now alternates `FV0A`/`FV1A`
  fields and renders combined 640x480 frames; the control-port register/DMA model and
  virtual M2 control pad feed the Portfolio EventBroker, pressing Start+A on the
  banner launches the next prototype scene, and regular TE `TEXLOAD` is implemented so
  the startup-disk menu, loading screens, title card, and attract-sequence scenes render
  under local probing (no-input frames advance through cartoon art, a snow scene,
  fireworks, and a patterned ball by 35 s). Media-gated `M2HomePrototypeTests` now pin
  those `ponponland` attract hashes (10/12/15/20/25/30/35 s) and 30-35 s save/resume
  parity, validate `multimega.iso`/`poly-wip4.iso`/`shootr2d.chd` RSA rejection at the
  shared `Please Wait` frame `0x66C6DB61`, and pin Oldsmobile disc 2 (`Please Wait` 1/2 s,
  `Now Loading ...` 5 s, black 10 s) with save/resume parity, while a scripted periodic
  Start+A progression pins the 12/16/18/20/22 s startup-disk prompt, transition, PONPON
  selection, scene-select, and difficulty/options screens with 20-22 s save/resume
  parity. The SplitterJr battery-backed RTC/NVRAM is
  now implemented at `0x3d000000` with 15-byte NVRAM nibble modes, serial
  lock/battery/framing tests, RTC rollover/counter-reset and Portfolio clock-set tests,
  home-machine state round-trip, and machine state version 12. The home CDE MicroSlot
  controller/card model is now implemented with status/clock-reset flags, `RWS`/`WOB`/
  `WO` protocol handling, optional slot-0 MicroCard storage images, generic and
  storage-card read/write commands, state round-trip, and machine state version 13.
  The home CDE PCMCIA slot model adds `CDE_DEV_DETECT`/`DEV_STATE`/`DEVx_CONF`/
  `DEVx_VISA_CONF`/`DEV_ERROR`, setup/cycle readback, slot 5/6 common/attribute
  memory windows with optional synthetic cards, serial VISA ROM download, and
  machine state version 14. `M2Cde` DMA now also supports PowerBus-to-BioBus writes
  (8/16-bit), current/next descriptor readback and chaining, and PCMCIA card-memory
  DMA writes, with four tests covering the new paths and pending-chain state
  round-trip. `M2CtrlPort` captures `CPOA` output bytes, decodes M2 pad audio-channel
  settings (with pads advertising the audio-controller input bit; state version 15),
  and supports 1-4 daisy-chained M2 pads using `Player1`..`Player4` and `StartMask`
  bits 0-3 (state version 16). The CDE GPIO pass adds `CDE_GPIO1`/`CDE_GPIO2`
  register/readback, external input levels, and edge interrupts (state version 17);
  BDA MREF GPIO0 audio-mute silences the mixed audio output while keeping source
  state advancing; optional mouse and stereo-glasses control-port pods add their
  input/output reports and state in version 18; CDE Dallas/LoneStar unique-ID command/read
  state is in version 19, YMZ280B lofi resampler state is in version 20, DSPP DAC/lofi stream state is in version 21, YMZ280B stream-update wrapper state is in version 22, extended analog-stick/steering-wheel pod settings are in version 23, light-gun pod settings are in version 24, MAME-compatible PPC602 decoded-cache/VTLB/instruction-count state is in version 25, MPEG `VBSCONFIG`/`DRIVERTYPE` register state is in version 26, the splitter pod setting is in version 27, the LCCD subcode-enable setting is in version 28, the PPC602 architectural TLB/LRU/TGPR state is in version 29, and the 0x4B keyboard pod setting/queue/scancode state is in version 30. Remaining home work is
  physical/signed MicroCard/PCMCIA media validation,
  host-side pad audio routing, PAL/vertical-interpolation refinement, and broader
  prototype media coverage (Portfolio OS
  `lccd_cde.c`, `dev.lccd.c`, `dipir.cd.c`, `ControlPort.c`, `EventBroker.c`,
  `ControlPadDriver.c`, `MouseDriver.c`, `GlassesDriver.c`, `StickDriver.c`,
  `SteeringWheelDriver.c`, `LightGunDriver.c`, and `SplitterDriver.c` were behavioral
  reference only).
- **MAME-oracle build location**: reference MAME traces require building/running a
  pinned MAME with debugger support; decide where/how the oracle build lives (outside
  the product repo; document commands/artifacts).
- **CPU2 DEC gating default**: MAME baseline vs MiSTer's compatibility workaround;
  test long-run stability before deciding defaults/options.

### 12.3 Decision log

| Decision | Rationale |
|---|---|
| Pure C# sibling core, no C++ sidecar/native dependencies | Explicit project direction; keeps 5DO managed, portable, and consistent with its existing architecture; avoids linking MAME GPL code |
| Do not extend `FiveDoMachine` or reuse 3DO ARM/CEL types for M2 | Different CPU, bus, graphics, audio, OS, video frame format, and state model |
| Konami M2 arcade first; home FZ-35S as separate track | MAME/MiSTer references and local arcade media exist; home console has no working reference/hardware model, though the BIOS is now verified locally |
| MAME pinned commit as primary behavioral reference; port only BSD-3 components | Accurate, auditable source with permissive headers; whole MAME is GPL and not linked |
| MiSTer GPL-3 as behavioral/oracle reference only | License boundary; no RTL/helper code translation into 5DO |
| Port/interpreter first, managed IL JIT for performance | Correctness oracle and deterministic state first; pure C# JIT is the realistic path to dual-66 MHz speed |
| New raw-frame video path; do not force M2 into `VdlFrame` | 3DO VDLP/palette frame format cannot represent M2 direct-colour raster; existing renderers are 3DO-specific |
| Reuse 5DO.Storage CHD/disc layer and FiveDo.Audio sinks/pacing | Already pure C#, verified against local M2 CHDs, and 44.1 kHz stereo matches |
| Standalone core/CLI validation before `MainWindow` refactor | Minimize coupling/regression risk while proving PPC/TE/boot feasibility; integration is a separate measured workstream |
| Add M2 platform/catalog metadata without touching 3DO game DB | M2 sets are ROM ZIP + CHD pairs with different IDs/media; prevents scanner contamination |
| Update this document in place as the canonical M2 research record | `docs/ImplementationPlan.md` and `mkdocs.yml` already link `Create3doM2Core.md` |

---

## 13. Glossary and source index

### 13.1 Glossary

| Term | Meaning |
|---|---|
| **BDA** | Bulldog ASIC; M2 system/memory/video/audio/CD bridge |
| **TE** | Triangle Engine; Bulldog fixed-function triangle rasterizer |
| **TRAM** | 16 KB on-chip texture RAM |
| **PIP** | Palette/index RAM (256 words) used by the texture mapper |
| **DSPP** | Digital Signal Processing Processor / Bulldog audio DSP |
| **CDE** | CD Engine ASIC; BioBus/PowerBus DMA and CD interface |
| **VDU** | Video Display Unit; display-list scanner and raster output |
| **CR589** | Matsushita ATAPI CD-ROM drive used on Konami M2 boards |
| **RTC/NVRAM** | M48T58/Dallas timekeeper battery-backed RAM + clock, and 93C46 EEPROM |
| **PPC602** | IBM/Motorola PowerPC 602 CPU, 66.6667 MHz, single-precision FPU in hardware |
| **Portfolio OS** | 3DO M2 message-passing OS with Items/Folios/tasks |
| **OperaFS** | 3DO/M2 CD filesystem |
| **CLT** | Command List Toolkit; TE command-list format |
| **FZ-35S/FZ-21S** | Cancelled Panasonic M2 home/kiosk hardware; not supported by MAME's driver |
| **MPEG unit** | BDA MPEG-1 video/audio decode hardware; MAME stubs it, MiSTer offloads decoder |

### 13.2 Pinned reference source index

MAME (`References/mame`, pinned `5f27a4278175a8709b4dfb9efb4ea04b6616ba40`):

- `src/mame/konami/konamim2.cpp` — Konami M2 board driver, memory map, inputs,
  machine configs, ROM sets, game flags.
- `src/mame/konami/3dom2.cpp`, `3dom2.h` - BDA, PowerBus, memory controller, VDU,
  control port, CDE, MPEG stub (5DO's MPEG unit/decoder is a separate implementation
  documented in `docs/M2MpegDesign.md`), DSPP glue, TE glue.
- `src/mame/konami/3dom2_te.cpp`, `3dom2_te.h` — Triangle Engine.
- `src/mame/konami/3dom2_te.cpp` TODOs/gaps: long/point vertices, regular texture
  (implemented in C# from Portfolio/MiSTer bitstream semantics),
  filters/LOD, timing model.
- `src/devices/cpu/powerpc/` — `ppc.h`, `ppccom.*`, `ppcdrc.*`, `ppcfe.*`, `ppc_dasm.*`.
- `src/devices/cpu/dspp/` — `dspp.*`, `dsppdrc.*`, `dsppfe.*`, `dsppdasm.*`.
- `src/devices/bus/ata/` — `ataintf.*`, `atadev.*`, `atapicdr.*`, `atapihle.*`,
  `cr589.*`.
- `src/devices/machine/` — `eepromser.*`, `timekpr.*`, `t10mmc.*`.
- `src/devices/sound/` — `ymz280b.*`, `cdda.*`, `dac.*`.
- `src/lib/util/cdrom.cpp` — MAME CD image/track logic (reference only if reimplementing
  beyond 5DO.Storage).
- `hash/3do_m2.xml` — documentation-only home prototype software list.
- MAME game/ROM definitions in `konamim2.cpp`: `ROM_START(polystar|totlvice|btltryst|
  heatof11|evilngt|hellngt|3do_m2)`, and `GAME(...)` lines 1686–1698 in the pinned file.

MiSTer (`References/Arcade-KonamiM2_MiSTer`, pinned
`5e9834349f2d6e8fdfdaced63d26b60b5c6f3fea`; GPL-3 behavioral reference only):

- `README.md` — hardware summary, supported sets/status, OSD options, controls,
  verification evidence, known slow scenes, MPEG helper, build/package notes.
- `docs/hardware.md` — address map, clocks, board variants, video/TE notes, known
  MAME issues.
- `docs/design.md` — hardware/implementation plan, PPC602 pipeline/FPU semantics,
  caches, boot bring-up, TE/DSPP/CDE details, measured instruction/rate data.
- `rtl/` — `ppc_pipe.sv`, `ppc_core.sv`, `ppc_fpp.sv`, `ppc_fpu.sv`, `ppc_cache.sv`,
  `m2_te.sv`, `m2_bda.sv`, `m2_vdu.sv`, `m2_boot.sv`, `m2_cde.sv`, `m2_atapi.sv`,
  `m2_cdda.sv`, `m2_dspp.sv`, `m2_kio.sv`, `m2_tk.sv`, `m2_guns.sv`, `m2_ymz280b.sv`,
  `m2_mpeg.sv`, plus testbenches under `sim/`.
- `tools/ref/ppc602/ppc602.{h,cpp}` — instruction-at-a-time MAME-compatible PPC602
  model (GPL-3; behavior/trace reference only).
- `hps/m2mpegd/` — MPEG helper protocol/decoder (GPL-3 repo; MPEG decoder source claims
  MAME BSD-3 header but treat whole helper as reference-only and implement independently).
- `tools/lua/m2_capture.lua`, `tools/lua/ppc_trace.lua`, `tools/m2_report.py`,
  `tools/m2disc.py` — capture/disc-test approaches (GPL-3; do not copy into product).

Secondary documentation (MIT IMSA recomp, commit `6147f7659acb1ca5f73b7e934f8e336c9e85c292`):

- `docs/m2/ppc602.md`, `triangle-engine.md`, `dsp-audio.md`, `mpeg-fmv.md`,
  `operafs.md`, `portfolio-os.md` — home M2/Portfolio OS API and format notes.
- `docs/game/boot.md`, `docs/recompilation/limitations.md`, `docs/recompilation/rendering.md`
  — prototype boot/LaunchMe.m2 behavior, static-recomp limitations, rendering notes.

5DO integration files for reference:

- `src/FiveDo.Core/Interfaces/IDiscSource.cs`, `ITrackedDiscSource.cs`,
  `IStateWriter.cs`, `IStateReader.cs`, `IFrameSink.cs`, `IAudioSink.cs`,
  `ICpuBackend.cs`
- `src/FiveDo.Core/Models/VdlFrame.cs`, `VdlLine.cs`, `StateFormat.cs`,
  `StateSectionIds.cs`
- `src/FiveDo.Storage/DiscImageFactory.cs`, `Chd/ChdDiscImage.cs`,
  `OperaFileSystem.cs`, `GameDatabase.cs`
- `src/FiveDo.Audio/AudioPipeline.cs`, `AudioRingBuffer.cs`, `Pcm16WavWriter.cs`
- `src/FiveDo.Cpu/Arm60.cs`, `Arm60.Jit.cs`
- `src/FiveDo.Dsp/Dsp.cs`
- `src/FiveDo.Machine/FiveDoMachine.cs`, `Quartz.cs`
- `src/FiveDo.Host/CoreRunner.cs`, `AudioFramePacer.cs`, `GameLibraryScanner.cs`,
  `NvramStore.cs`
- `src/FiveDo.Frontend.Avalonia/Views/MainWindow.axaml.cs` (main coupling point),
  `Controls/VideoSurface.cs`, `VulkanVideoSurface.cs`, `Direct3DVideoSurface.cs`
- `docs/Architecture.md`, `docs/ReferenceStrategy.md`, `docs/Performance.md`,
  `docs/Licensing.md`, `docs/ImplementationPlan.md`

---

*End of document.*
