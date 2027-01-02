# Runtime game patches

5DO can keep one clean disc image and apply user-supplied **IPS**, **BPS**, and
**xdelta3/VCDIFF** patches **in memory** at boot. The source image is never modified and
no patched image is written. This is the runtime companion to the offline
[disc patch](DiscPatches.md) writer.

## Scope

- Supported sources: single-track **ISO** and **IMG** images with 2048-byte sectors.
- **BIN/CUE, CHD, CDI, NRG, MDS, and CCD** sources are opened unpatched with an OSD
  warning. Convert the data track to ISO first:
  ```powershell
  5do disc convert game.cue --out game.iso
  ```
- The patch must target the 2048-byte cooked image. A patch built for a raw
  2352-byte BIN has different offsets and is rejected by the source hash/size checks,
  or by the target-size validation when it grows the image.
- Supported patch formats are the same as `disc patch`: IPS, BPS, and xdelta3 with the
  default instruction table and LZMA or DJW secondary compression. FGK xdelta3 patches
  are reported but rejected.
- IPS records are limited to 16 MiB addresses by the format. Use BPS for larger images.
- Up to 256 MiB per patch file and 4 GiB per image.

### Residual

- BIN/CUE, CHD, CDI, NRG, MDS, and CCD sources are not patched at runtime yet; booting
  them with enabled entries prints a warning and continues from the clean image.
- CLI netplay has no `--patch` option yet. Desktop netplay includes the patch-set hash in
  its content fingerprint, so a patched desktop session and an unpatched CLI session
  reject each other as a content mismatch.
- The offline `disc patch` writer remains the way to produce a persistent patched image
  for containers outside the runtime scope.

## Storage layout

The default directory is `patches` under the 5DO data directory. Set
`PatchesDirectory` in `settings.json` or pass `--patch-dir` on the CLI to override it.

```text
patches/
├── <GAMEID>.json      per-game patch document
├── global.json        shared entries for several games
└── files/
    └── <sha256>.ips   imported patch content, named by SHA-256
```

Imported files are copied into `files/` and deduplicated by SHA-256, so deleting the
original download does not break the document. Documents store relative paths and can
never reference a file outside the patch directory.

### Per-game document

```json
{
  "Version": 1,
  "GameId": "ABC123DEF456",
  "Patches": [
    {
      "Id": "39ff6cc2e44b",
      "Name": "English translation",
      "Group": "Translation",
      "Author": "Example",
      "Notes": "Text only; audio remains Japanese.",
      "Kind": "Disc",
      "Code": "",
      "File": "files/39ff6cc2e44b....xdelta3",
      "Format": "Xdelta3",
      "Sha256": "39ff6cc2e44b...",
      "SourceSha256": "",
      "TargetSha256": "",
      "Enabled": true,
      "Order": 0,
      "Games": [],
      "AddedUtc": "2026-12-12T12:00:00Z"
    }
  ]
}
```

- **Order** is ascending. Ties are broken by **Id**.
- **Kind** is `Disc` for IPS/BPS/xdelta3 entries or `Ram` for a RAM code. Existing
  documents without the field load as `Disc`.
- **Code** holds a RAM code such as `0x00100000=11223344;0x00100010=AABBCCDD`. RAM
  entries are written once after the BIOS and disc load, before the first frame.
- **Sha256** is always checked before a disc patch is applied.
- **SourceSha256** and **TargetSha256** are optional and are checked when present.
- **Enabled** controls application; disabled entries stay listed and verifiable.
- **Games** is only used by `global.json`. An empty list makes the entry available to
  every game; a non-empty list restricts it to those game IDs. Imported global entries
  start disabled unless `--enable` is passed, so a shared document cannot silently patch
  every boot.

### Conflict validation

Before applying, 5DO resolves the global entries that match the game and the per-game
entries, then checks:

- duplicate entry IDs across both documents,
- the same enabled patch file appearing twice,
- the previous patch's `TargetSha256` against the next patch's `SourceSha256`,
- missing files and SHA-256 mismatches,
- shared order values (a warning; the ID is the tie-breaker).

Any error skips the whole patch set and boots the clean image. Warnings do not block.

## Patch-set hash

The resolved enabled entries produce a stable hash:

```text
sha256("5do-patch-set-v1\n"
       + discFormat + ":" + patchSha256 + ":" + order + "\n"
       + "ram:" + code + ":" + order + "\n" ...)
```

Paths, names, notes, and authors do not affect the hash; disc content, RAM code, and
apply order do. A disc-only set keeps the original hash format; RAM entries append
`ram:<code>:<order>` lines. An empty set has an empty hash, so existing unpatched save
states, movies, and netplay sessions remain compatible.

## Save states, movies, and netplay

- Save-state format version 4 adds the patch-set hash after the disc hash. Loading a
  state with a different patch set produces the warning
  `State patch set differs from the active game patch set.` The state still loads;
  autosave restore refuses a different patch set.
- `MovieHeader.PatchSetHash` records the active set. Movie verification fails when the
  header has a patch set and the current set differs.
- The netplay content fingerprint appends the patch-set hash and changes its protocol
  domain only for patched sessions. A patched peer cannot silently join an unpatched or
  differently patched session; the existing `content_mismatch` handshake rejection
  applies.
- RetroAchievements hardcore is suspended for a patched session. 5DO switches the
  service to casual, disables hardcore entry while patches are active, and restores the
  configured hardcore setting on the next clean disc.

## CLI

```powershell
# Import a patch into the current game's document and enable it
5do patch import translation.xdelta3 --game game.chd --enable

# List entries, order, origin, file hashes, and the stable patch-set hash
5do patch list --game game.chd --verify --json

# Toggle or remove an entry
5do patch disable 39ff6cc2e44b --game game.chd
5do patch enable 39ff6cc2e44b --game game.chd
5do patch remove 39ff6cc2e44b --game game.chd

# Verify files and apply the set to a clean source without writing an image
5do patch verify --game game.chd --source game.iso --json

# Scan a directory and optionally import every IPS/BPS/xdelta3 found
5do patch scan D:\patches --import --game game.chd --enable

# Inspect one patch without a document
5do patch inspect translation.bps --json

# Boot with the document set, plus ad-hoc files, without changing the image
5do run game.iso --bios bios.bin --frames 600 --patch extra.ips --patch-dir D:\patches
5do run game.iso --bios bios.bin --no-game-patches
```

`--game` accepts either a game ID or a disc path; a path is opened just long enough to
compute the 3DO game ID. `patch import --global` writes `global.json`; add `--games
ABC123,DEF456` to restrict it. Toggling or removing a shared global entry requires
`--global`; passing `--game` only updates that game's document and leaves `global.json`
unchanged.

`run --patch` is repeatable. Ad-hoc patches are applied after the enabled document
entries and are included in the patch-set hash. `--no-game-patches` skips the document
but still applies explicit `--patch` files.

## Desktop

- **Disc > Game Patches...** lists the resolved entries for the current game, with
  checkboxes, order controls, file verification, and the **Add Patch...** importer.
  **New Patch...** creates a disc-file entry (the file is copied into `files/` on save)
  or a RAM-code entry; **Edit...** changes metadata, order, or the RAM code; **Validate**
  checks the selected entry against its file and the clean image. **Export.../Import...**
  round-trip a standalone patch document JSON file. Changes take effect on the next disc
  boot; the status bar and OSD remind you to restart.
- RAM codes are validated with the same `address=hexbytes` parser used by `--poke` and
  are written once after the BIOS/disc load. They are part of the patch-set hash and
  therefore also of save-state, movie, and netplay compatibility checks.
- The library card and list show a **Patched** badge when at least one document entry is
  enabled. Game Details shows the patch status.
- **Disc > Apply Disc Patch...** remains the offline writer and is unchanged.

## Evidence (2026-12-12)

- `GamePatchTests` covers IPS literal writes, BPS source-copy/literal/target-growth
  decoding, sparse overlay reads, source-image immutability, disabled-set behavior,
  order/hash-chain/duplicate validation, file verification, scanning, and shared global
  entries.
- `CliGamePatchTests` covers `patch import`, `list`, `verify --source`, `disable`, `scan`,
  and a rejected expected SHA-256.
- `SaveStateTests` covers the v4 patch-set header, matching/ mismatched loads, and the
  header inspector. `MovieFileTests`/`MovieVerifierTests` cover the movie header and
  mismatch failure. `NetplayCodecTests` covers the patched content fingerprint.
- `LibraryPatchesTests` covers the library badge and shared global visibility.
- `GamePatchRamTests` covers RAM-entry persistence, verification, validation, patch-set
  hash changes, and that disc application ignores RAM-only entries. `GamePatchTests`
  continues to cover the disc formats and overlay.
- Real 600-frame runtime evidence (2026-12-12): `Space Invaders Invaders (2014)`
  was converted from CHD to a 3,407,872-byte ISO. Clean SHA-256
  `fcb7753a84b6f944b4b3d640fb1ff7ceec92077ec4cac2ee5e1790d24638316f`; source hash was
  unchanged after the run. A 4-byte IPS patch changed only the final four bytes, giving
  target SHA-256 `81adc43a86d839b169fda54d2c7888b839c6b84b8d72994b2dde90ec6f0bac5a` and
  patch-set hash `385720ed639e3598beb1634c034e4e4551070f14b2429863239a5b5811ede288`.
  Clean and patched boot at 600 frames both reached frame hash `0x110E7DC5` and PC
  `0x0002ACB8` (the patched bytes are not executed in the first 600 frames). Two patched
  runs matched frame hash, PC, and patch set exactly. Two patched runs with `--state-out`
  produced byte-identical 945,674-byte states, SHA-256
  `6DFE0F5CE6975D2BE9BE297F741309F8259A47DD0503D6A4D7C158AF774DFC68`; `state inspect`
  reported version 4 and patch set
  `385720ed639e3598beb1634c034e4e4551070f14b2429863239a5b5811ede288`. This is runtime
  boot evidence, not just an offline apply.

The large translation patches in the local collection (Belzerion, Doctor Hauzer,
Oukoku no Grand Chef, Royal Pro Wrestling, Twinkle Knights, Oyaji Hunter Mahjong,
Supreme Warrior Easy, Way of the Warrior) were inspected earlier through
[DiscPatches.md](DiscPatches.md); their original source discs are not present on this
machine, so a 600-frame runtime boot on each patched image remains a future evidence
run.
