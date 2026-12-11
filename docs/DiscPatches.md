# Disc patches

5DO can apply user-supplied **IPS** and **BPS** patches to a single-file disc image and
write a new patched image. Patches are never bundled with 5DO; the user supplies a patch
they are allowed to use and is responsible for its source and licensing.

## Scope

- Supported containers: **ISO**, **BIN**, and **IMG** with one data track.
- CUE, CHD, CDI, NRG, MDS, and CCD containers are rejected with an actionable error.
  Convert or extract the data track first:
  ```powershell
  5do disc convert game.chd --out game.iso
  ```
- The source image is read-only. The patched image must be a new path; 5DO refuses to
  overwrite the source or the patch file.
- The output is written to a temporary file in the destination directory and moved into
  place only after every check succeeds. A failed apply never leaves a partial image.
- The output must not already exist. Choose a new `-patched` name, or delete the old one.

## Verification

- **BPS** patches always verify the embedded source CRC-32, target CRC-32, and patch
  CRC-32. A source with the wrong size or content is rejected before it is written.
- **IPS** patches contain no hashes, so pass `--source-sha256` and/or `--target-sha256`
  when the patch provider publishes them.
- Both formats report the lowercase SHA-256 of the source and patched image.
- The `--source-sha256`/`--target-sha256` values accept an optional `sha256:` prefix and
  are case-insensitive. A mismatch aborts the apply and removes the temporary output.

## CLI

```powershell
# Apply a translation or bug-fix patch
5do disc patch game.iso --patch translation.bps --out game-patched.iso

# Verify the expected source and patched image
5do disc patch game.iso --patch fix.ips --out game-patched.iso `
  --source-sha256 0123abcd... --target-sha256 fedcba98...

# Machine-readable result
5do disc patch game.iso --patch translation.bps --out game-patched.iso --json
```

The JSON response reports `ok`, `source`, `patch`, `output`, `format`, `sourceBytes`,
`targetBytes`, `sourceSha256`, `targetSha256`, and the BPS `sourceCrc32`/`targetCrc32`
values when present.

## Desktop

**File > Apply Disc Patch...** selects a patch and a new output path for the current disc.
The same checks run, and the result is shown in the status bar and OSD. The action is
available only for the mounted ISO/BIN/IMG image; it does not modify the running disc.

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

- IPS records are 24-bit offsets, literal writes, and RLE runs. The IPS32 truncate
  extension and trailing data after `EOF` are not applied.
- BPS follows the standard action stream: source read, target read, source copy, and
  target copy, with the three trailing CRC-32 values. Overlapping target copies are
  supported.
- Patches that would grow an image beyond 4 GiB are rejected.
- The first implementation patches the raw file, not a CUE track map. BIN images with a
  matching CUE should keep the CUE and point it at the patched BIN, or be converted to a
  single-file image first.

## Evidence (2026-12-10)

- Source: `J:\Panasonic 3DO\Space Invaders Invaders (2014)(Mihai, Sebastian).chd`,
  converted with `disc convert` to a 3,407,872-byte ISO (1,664 sectors).
- IPS patch: changes only the final four bytes to `DE AD BE EF`.
- `disc patch` produced the same SHA-256 as a separately pre-patched reference:
  source `6784e911ea7f71bb3d50b2cd64864544adbc2eb8db505e70cc88e3d5a97cae78`,
  patched `31059e764cc53769d8520e48e820dabd878c7274a392ec4c130760a1e9353f1b`.
- 600-frame CLI boot on both images (`panafz1.bin`, MD5 `f47264dd47fe30f73ab3c010015c155b`)
  produced frame hash `0x110E7DC5` and PC `0x0002ACB8` on both. The source image was
  unchanged.
