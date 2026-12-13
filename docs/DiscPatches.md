# Disc patches

5DO can apply user-supplied **IPS**, **BPS**, and **xdelta3/VCDIFF** patches to a
single-file disc image and write a new patched image. Patches are never bundled with 5DO;
the user supplies a patch they are allowed to use and is responsible for its source and
licensing.

For the in-memory runtime manager that keeps the clean image and applies patches at boot,
see [GamePatches.md](GamePatches.md).

## Scope

- Supported sources: **ISO**, **BIN**, and **IMG** with one data track, plus **CHD**.
- Supported outputs: **ISO**, **BIN**, and **IMG** for the patched 2048-byte image, or
  **CHD** for a flat 2048-byte-unit CHD. The output format is inferred from the `--out`
  extension.
- CUE, CDI, NRG, MDS, and CCD containers are rejected with an actionable error. Convert
  or extract the data track first:
  ```powershell
  5do disc convert game.cue --out game.iso
  ```
- The source image is read-only. The patched image must be a new path; 5DO refuses to
  overwrite the source or the patch file.
- The output is written to a temporary file in the destination directory and moved into
  place only after every check succeeds. A failed apply never leaves a partial image.
- The output must not already exist. Choose a new `-patched` name, or delete the old one.
- The patch reader accepts up to 256 MiB so large xdelta3 translation patches fit; the
  source and target are limited to 4 GiB.

## CHD sources and outputs

CHD is a compressed container, not a byte-for-byte image. A CHD stores compressed hunks
and a compressed block map, and its header SHA-1 covers the decompressed data. There is
no safe in-place update of a single hunk: changing one hunk can move every later block
and requires rewriting the map and the combined SHA-1. CHDSharp therefore exposes
metadata editing and full re-encoding, not a hunk-write API. 5DO does not try to patch
the CHD file itself.

Instead, `disc patch` treats a CHD source as its **2048-byte data track**:

1. The CHD is decompressed to a temporary cooked ISO.
2. The patch is applied to that ISO with the normal IPS/BPS/xdelta3 checks.
3. The patched ISO is written to the requested `.iso`, `.bin`, or `.img` output, or
   re-encoded as a flat 2048-byte-unit CHD when `--out` ends in `.chd`.

The patch source/target sizes and SHA-256 values therefore describe the cooked ISO, not
the CHD file. A `.chd` output is a **standalone flat CHD**; it is not a delta child of the
source, and CD track/subcode metadata from a `createcd` source is not preserved. Use
`disc convert --format chd` on the patched ISO if you want the same re-encode without
the patch step. Delta CHD sources can be read with `--chd-parent <parent.chd>`.

Patches must target the 2048-byte cooked image. A patch built for a raw 2352-byte BIN
uses different offsets and is not supported through a CHD source; extract a raw BIN/CUE
first. Multi-track or audio-bearing CHDs are rejected because the offline patch path
writes only the data track.

CHDSharp's encoder can create a delta child with `ChdEncodeOptions.ParentPath`, but 5DO
does not use that for patch output: the patched image is cooked, while typical Redump
3DO CHDs use 2448-byte CD frames, so the parent's hunk/unit geometry usually does not
match. A standalone flat CHD is portable across 5DO readers and other CHD-aware tools.

## Verification

- **BPS** patches always verify the embedded source CRC-32, target CRC-32, and patch
  CRC-32. A source with the wrong size or content is rejected before it is written.
- **xdelta3/VCDIFF** patches support multiple target windows, source/target copies, the
  default RFC 3284 instruction table, and LZMA or DJW secondary compression. Each window
  with `VCD_ADLER32` is verified against its recorded Adler-32. When the xdelta3
  application header contains `#<sha256>` values, the source SHA-256 is checked before
  decoding and the target SHA-256 is checked before the output is moved into place.
- xdelta3 source sizes are a **minimum**: the patch only declares the source window
  offsets and lengths it needs. A larger source is accepted only when its embedded
  SHA-256 matches; otherwise the per-window Adler-32 catches the mismatch.
- FGK adaptive-Huffman xdelta3 patches, application-defined code tables, and
  `VCD_TARGET` windows are rejected with a typed error. Re-encode FGK patches with
  `xdelta3 -S lzma` or `-S djw`.
- **IPS** patches contain no hashes, so pass `--source-sha256` and/or `--target-sha256`
  when the patch provider publishes them.
- All formats report the lowercase SHA-256 of the source and patched image.
- The `--source-sha256`/`--target-sha256` values accept an optional `sha256:` prefix and
  are case-insensitive. A mismatch aborts the apply and removes the temporary output.

## CLI

```powershell
# Apply a translation or bug-fix patch
5do disc patch game.iso --patch translation.bps --out game-patched.iso
5do disc patch game.iso --patch translation.xdelta3 --out game-patched.iso

# Patch a CHD source and keep the result as a flat CHD
5do disc patch game.chd --patch translation.xdelta3 --out game-patched.chd

# Read a differential CHD source
5do disc patch game.chd --patch fix.ips --out game-patched.iso --chd-parent base.chd

# Verify the expected source and patched image
5do disc patch game.iso --patch fix.ips --out game-patched.iso `
  --source-sha256 0123abcd... --target-sha256 fedcba98...

# Inspect a patch without applying it
5do disc patch inspect translation.xdelta3 --json
5do disc patch inspect translation.bps --source game.iso --json
5do disc patch inspect translation.bps --source game.chd --json
```

The apply JSON response reports `ok`, `source`, `patch`, `output`, `format`, `sourceBytes`,
`targetBytes`, `sourceSha256`, `targetSha256`, `outputBytes`, `outputSha256`,
`secondaryCompressor`, `windowCount`, `applicationHeader`, `declaredSourceSha256`,
`declaredTargetSha256`, and the BPS `sourceCrc32`/`targetCrc32`/`patchCrc32` values when
present. For a CHD source, `sourceBytes`/`sourceSha256` and `targetBytes`/`targetSha256`
describe the cooked 2048-byte image; `outputBytes`/`outputSha256` describe the file that
was actually written. They differ when the output is a CHD.

`disc patch inspect` reports the format, patch size, declared/minimum source size, target
size, BPS CRCs, xdelta3 secondary compressor/window count/application header, and any
embedded source/target SHA-256. `--source` checks the source size and, when available, its
SHA-256 or BPS CRC-32. A CHD source is compared through its extracted 2048-byte data
track and the `note` field says so.

## Desktop

**Disc > Apply Disc Patch...** selects an IPS, BPS, or xdelta3 patch and a new output path
for the current disc. The same checks run, and the result is shown in the status bar and
OSD. The action is available for the mounted ISO/BIN/IMG/CHD image; it reads the source
without modifying it, and the running disc keeps using the original file.

## Per-game patch profiles

When a game ID is loaded, the desktop remembers the last successful patch settings under
the game ID:

- patch path and patched output path,
- verified source and target SHA-256 values,
- last-used UTC timestamp.

Reusing the same patch path verifies the remembered hashes before writing. Profiles are
stored in `settings.json` under `DiscPatchProfiles` and do not activate automatically;
**Apply Disc Patch...** is always an explicit action.

## Format notes

- **IPS** records are 24-bit offsets, literal writes, and RLE runs. The IPS32 truncate
  extension and trailing data after `EOF` are not applied.
- **BPS** follows the standard action stream: source read, target read, source copy, and
  target copy, with the three trailing CRC-32 values. Overlapping target copies are
  supported.
- **xdelta3/VCDIFF** follows RFC 3284: a header, one or more target windows, the default
  instruction table, the near/same address cache, and per-window Adler-32 checks. LZMA
  secondary sections are an XZ stream that xdelta3 flushes with `LZMA_SYNC_FLUSH`; 5DO
  decodes the partial XZ block without requiring the index/footer and keeps the LZMA
  decoder state across windows. DJW is the xdelta3 static-Huffman extension; its sections
  are independent.
- Patches that would grow an image beyond 4 GiB are rejected.
- The first implementation patches the raw file, not a CUE track map. BIN images with a
  matching CUE should keep the CUE and point it at the patched BIN, or be converted to a
  single-file image first.
- A `.chd` output uses the same flat 16384-byte-hunk, 2048-byte-unit, zlib CHD profile as
  `disc convert --format chd`. It is not a `createcd` CHD and has no CD track table.

## Evidence (2026-12-10, IPS/BPS)

- Source: `J:\Panasonic 3DO\Space Invaders Invaders (2014)(Mihai, Sebastian).chd`,
  converted with `disc convert` to a 3,407,872-byte ISO (1,664 sectors).
- IPS patch: changes only the final four bytes to `DE AD BE EF`.
- `disc patch` produced the same SHA-256 as a separately pre-patched reference:
  source `6784e911ea7f71bb3d50b2cd64864544adbc2eb8db505e70cc88e3d5a97cae78`,
  patched `31059e764cc53769d8520e48e820dabd878c7274a392ec4c130760a1e9353f1b`.
- 600-frame CLI boot on both images (`panafz1.bin`, MD5 `f47264dd47fe30f73ab3c010015c155b`)
  produced frame hash `0x110E7DC5` and PC `0x0002ACB8` on both. The source image was
  unchanged.

## Evidence (2026-12-11, xdelta3)

- Synthetic 256 KiB source and 263 KiB target generated deterministically in
  `tests/FiveDo.Tests/Storage/DiscPatchXdeltaTests.cs`.
- Real `xdelta3 3.0.11` patches were generated with `-S none`, `-S lzma`, `-S djw`,
  `-S fgk`, and `-W 16384` (17 windows). The none/LZMA/DJW patches round-trip
  byte-for-byte; the FGK patch is reported by `inspect` and rejected by the apply path
  with a typed error.
- Committed fixtures under `tests/FiveDo.Tests/TestData/DiscPatch/` cover no secondary,
  LZMA, DJW, a 17-window LZMA patch, and an xdelta3 application header with source and
  target SHA-256 values.
- `disc patch inspect` was run against the local collection:
  - Belzerion: xdelta3, 34 windows, 507,123,824-byte minimum source, 282,853,376-byte
    target.
  - Doctor Hauzer: xdelta3/DJW, 24 windows, 258,446,016-byte minimum source,
    199,065,600-byte target.
  - Royal Pro Wrestling: xdelta3/DJW, 50 windows, 359,514,112-byte minimum source,
    419,430,400-byte target.
  - Twinkle Knights: xdelta3, 81 windows, 671,088,640-byte minimum source,
    671,703,040-byte target, with source/target SHA-256 values from the application
    header.
  - Oyaji Hunter Mahjong hardware fix: xdelta3/LZMA, 67 windows.
  - Oukoku no Grand Chef: BPS, source CRC-32 `0x8b29e14c`, target CRC-32 `0x6f5acd57`.
  - Supreme Warrior Easy Disc 1: IPS, minimum target offset 918,070.
- The real patches were inspected without applying them because their original source
  discs are not present on this machine. The synthetic real-encoder fixtures validate
  the apply path.

## Evidence (2026-12-11, CHD source and output)

- `DiscPatchTests.ChdSource_AppliesPatchAndWritesPatchedIso` creates an 8-sector
  deterministic ISO, encodes it as a flat CHD with `DiscImageWriter`, applies an IPS patch
  to the CHD source, and verifies the patched ISO bytes, the logical source/target sizes,
  the output SHA-256, and that the source CHD bytes are unchanged.
- `DiscPatchTests.ChdSource_WritesAPatchedFlatChd` verifies the re-encoded `.chd` output
  opens through `DiscImageFactory`, has the same 8 sectors, and returns the patched bytes.
- `DiscPatchTests.ChdSource_ReadsADifferentialChildWithParent` creates a delta child with
  `ChdEncodeOptions.ParentPath`, applies an IPS patch to the child with `chdParentPath`,
  and verifies the patched ISO.
- `DiscPatchTests.Inspect_ChdSourceUsesTheExtractedDataTrack` verifies a BPS source CRC
  against the extracted 2048-byte data track and checks the explanatory `note`.
- `CliProcessTests.DiscPatch_AcceptsChdSourceAndWritesChd` covers the CLI `--out
  patched.chd` flow and the `outputBytes`/`outputSha256` JSON fields.
- CHDSharp capability check: `ChdImageStream.CanWrite` is `false`; `CHDFile` exposes
  `SetMetadata`/`DeleteMetadata` (metadata-chain rewrite plus reopen) but no hunk write;
  `ChdEncoder` provides `EncodeRaw`, `EncodeCd`, and `Copy`, all of which write a new CHD.
  The CHD map is compressed as a whole and the header SHA-1 covers the decompressed data,
  so a single-hunk in-place update is not a supported operation.
