# Cheats

5DO has a per-game RAM cheat engine (UX-04). It applies enabled entries once before
every emulated frame, so cheats survive save-state loads, rewind replay, and
fast-forward. The desktop shell and the CLI share the same parser and files.

## Important scope and legal notes

- 3DO does not have a standard, publicly documented RAM cheat-code format comparable to
  Game Genie or GameShark. The Game Guru is a **save-file editor**, not a RAM cheat
  device. 5DO therefore implements a documented raw/typed RAM code syntax rather than
  pretending to decode a format that does not exist.
- 5DO does not ship cheat lists, copyrighted code databases, or game assets. Codes are
  user-supplied, and users are responsible for their legality and for the game versions
  they target.
- `--poke` remains a one-shot diagnostic patch. The cheat engine is the persistent,
  per-game feature.

## Files

Cheat files live in the configured cheat directory:

- Default: `%LOCALAPPDATA%\5DO\cheats` on Windows, or the equivalent local application
  data directory on Linux/macOS.
- Settings > Paths > Cheats changes the directory.
- The file name is the 4DO game ID, for example `ABCD1234.json`. With no disc loaded
  the shared file is `global.json`.

The document is JSON:

```json
{
  "Version": 1,
  "GameId": "ABCD1234",
  "Cheats": [
    {
      "Name": "Infinite health",
      "Description": "Keeps the health word at 100.",
      "Code": "write16 0x00123456 = 0x0064",
      "Enabled": true
    }
  ]
}
```

Invalid individual codes are preserved and shown in the UI/CLI with an error. They are
not applied. A document version newer than the supported format is rejected rather than
silently misread.

## Code syntax

Numbers are **hexadecimal by default**. Use `0x`/`$` for explicit hex and `0d` for
decimal. Statements are separated by `;` or newlines. `#` and `//` start a comment.

### Raw byte writes

```text
0x00123456 = 12 34 56
write 0x00123456 = 12 34 56
```

The bytes are written in the order shown. This is the same syntax as `--poke`, so a
diagnostic patch can be copied into a cheat entry.

### Typed writes

```text
write8  0x00123456 = 0x64
write16 0x00123456 = 0x0064
write32 0x00123456 = 0x00000064
```

Typed writes store the value in the guest's word order. Reading the same address with
`Read8`/`Read16`/`Read32` observes the intended value.

### Conditional writes

```text
if 0x00123456 == 0x64 then write8 0x00123456 = 0xFF
if byte 0x00123456 != 0 then write8 0x00123456 = 0
if word 0x00123456 >= 0x10 then write16 0x00123456 = 0x10
if dword 0x00123456 < 0x1000 then write32 0x00123456 = 0x1000
```

Conditions compare a guest memory value. The default width is 32 bits; `byte`, `word`,
and `dword` select 8, 16, or 32 bits. Operators are `==`, `!=`, `<`, `<=`, `>`, `>=`.
A single `=` is accepted as equality in a condition. Semicolons after a conditional
write on the same line keep the following writes under the same condition, so
`if 0x1000 == 1 then write8 0x1001 = 1; write8 0x1002 = 2` performs both writes only
when the condition is true. Use a newline to start an independent statement.

### Button conditions

```text
if button A then write8 0x00123456 = 0x01
if not button Start then write8 0x00123456 = 0
if button B and 0x00123456 == 0 then write8 0x00123456 = 0x01
```

Buttons are read from the player-1 PBUS record (the legacy packet or the first joypad
in the Opera chain). Supported names: `A`, `B`, `C`, `P`
(also `Start`/`Pause`), `X`, `L`, `R`, `Up`, `Down`, `Left`, `Right`. Conditions can be
combined with `and`, `or`, `not`, and parentheses. The packet is the one the machine
used for the previous frame, so a button condition reacts on the next frame.

### Examples

```text
# Freeze a 32-bit score at 999999.
write32 0x00200000 = 0x000F423F

# Only restore health when the game has reduced it below 50.
if word 0x00200100 < 0x0032 then write16 0x00200100 = 0x0064

# Give a one-frame item grant while B is held.
if button B then write8 0x00200200 = 0x01
```

## RAM search

When a code is not known, **RAM Search** in the Cheats window (or `cheat search` in
the CLI) finds a value in CPU-visible guest RAM and turns the address into a normal
`write` code:

1. Load a save state from the same game and moment, or start the game.
2. Enter a value (decimal or `0x` hex) and its width (8, 16, or 32 bits), then **Scan**.
3. Change the value in the game, enter the new value, and use **Filter** with a
   comparison such as equal, less, greater, changed, unchanged, increased, or
   decreased. Repeat until the candidate list is small.
4. Select a candidate and **Copy Code**, **Add** (disabled), or **Freeze** (an enabled
   write that runs every frame). The result is an ordinary cheat entry and can be
   edited or disabled like any other.

The desktop search starts at the width's natural alignment and snapshots RAM on the
emulation thread, so a scan is safe while the game is running. The candidate list is
capped at 100,000 addresses per scan; the window displays the first 1,000 and reports a
truncated scan. The CLI persists the full candidate list so a follow-up scan can run in
a later process:

```powershell
# First scan of a saved state; writes the candidate list.
5do cheat search --state run.state --value 0x12345678 --size 32 --out scan.json

# Follow-up scan after loading the next state.
5do cheat search --state later.state --scan scan.json --compare changed --value 0 --out scan2.json

# Filter by an absolute value and print the generated write codes.
5do cheat search --state run.state --scan scan.json --compare less --value 100
```

`--size` accepts `8`, `16`, or `32`; `--alignment` overrides the default width
alignment. `--compare` accepts `equal`, `not-equal`, `less`, `less-or-equal`, `greater`,
`greater-or-equal`, `changed`, `unchanged`, `increased`, and `decreased`.
`--out` writes a `RamSearchDocument` JSON file, and `--json` prints
`state`, `scanInput`, `scanOutput`, `size`, `alignment`, `comparison`, `count`,
`truncated`, and up to 1,000 `results` with `address`, `value`, and `writeCode`.

## Memory viewer

**Emulation > Memory Viewer...** opens a read-only hex/ASCII view of captured DRAM and
VRAM while the game keeps running. The snapshot is taken on the emulation thread at the
end of a frame; the window never reads the live machine and never pauses or tears
emulation. Use **Refresh** to request another snapshot.

- **Region** selects DRAM, VRAM, or the combined CPU-visible space. VRAM addresses are
  relative to the VRAM base, so address zero is the first VRAM byte.
- **Address** accepts decimal, `0x`/`$` hexadecimal, or a `dram:`, `vram:`, or `ram:`
  prefix. **Page Up** and **Page Down** move 320 bytes; **Follow PC** jumps to the ARM
  program counter and switches to DRAM or VRAM when the PC lands there.
- Addresses use the same raw RAM/VRAM offsets and little-endian 8/16/32-bit order as
  cheats and RAM Search. This is the order that `write8`/`write16`/`write32` codes use.
- **Search** finds UTF-8 text (optionally ASCII case-insensitive), separated hex bytes,
  or an aligned 8/16/32-bit value. Double-click a result to jump to it.
- **Copy Dump** copies the visible rows; the dump box also supports normal selection and
  Ctrl+C.
- **Add Cheat** writes a disabled `write` entry for the value at the current address.
  **Freeze Value** writes an enabled entry, reapplied every frame, which is the normal
  freeze behavior. Both are disabled in RetroAchievements hardcore mode.

The CLI works from a save state so it can inspect a run without the desktop:

```powershell
5do memory read --state run.state --region dram --address 0x100 --length 128
5do memory search --state run.state --region all --type string --value "GAME" --ignore-case
5do memory search --state run.state --type dword --value 0xDEADBEEF --json
```

See [`CliReference.md`](CliReference.md#83-memory-commands) for every option and the JSON
contract.

## CLI

```powershell
# List the current game's cheats.
5do cheat list --game ABCD1234

# Add an entry (enabled by default).
5do cheat add --game ABCD1234 --name "Infinite health" --code "write16 0x00123456 = 0x0064"

# Enable, disable, or remove by name.
5do cheat disable --game ABCD1234 --name "Infinite health"
5do cheat enable  --game ABCD1234 --name "Infinite health"
5do cheat remove  --game ABCD1234 --name "Infinite health"

# Import/export a whole document. Import merges by name; existing names are replaced.
5do cheat import --game ABCD1234 --in my-cheats.json
5do cheat export --game ABCD1234 --out my-cheats.json

# Use a cheat file or a one-off code for a run.
5do run game.chd --bios bios/panafz1.bin --cheat cheats/ABCD1234.json
5do run game.chd --bios bios/panafz1.bin --cheat-code "write8 0x00200000 = 1"

# Load the per-game file from the configured cheat directory.
5do run game.chd --bios bios/panafz1.bin --cheat-auto --cheats-dir C:\cheats
```

`run --json` reports `cheatCount`, `cheatWrites`, and `cheatPath`. `--cheat-auto`
silently uses an empty set when the game has no file; an explicit `--cheat` path must
exist. `--cheat` and `--cheat-auto` cannot be combined.

## Desktop shell

**Emulation > Cheats...** opens the per-game manager:

- Check a cheat to enable it.
- Select an entry to edit its name, description, or code.
- Add, Update, and Delete write the JSON file immediately.
- Invalid code is shown in red and is not applied.
- The running machine picks up the new set without restarting; the rewind history is
  cleared when the set changes.

Cheats are applied before each frame, so loading a save state does not disable them.
The saved state itself contains the RAM values produced by the cheats; the file remains
the source of truth for which entries are enabled.

## Tests and evidence

- Parser/engine tests cover raw and typed writes, memory conditions, button conditions,
  logical operators, malformed code, disabled entries, duplicate names, and state-load
  reapplication.
- Store tests cover atomic roundtrip, missing files, invalid-code preservation, malformed
  JSON, unsupported document versions, and game ID normalization.
- RAM-search tests cover values in 8/16/32-bit widths, alignment, every follow-up
  comparison, generated write codes, snapshot byte order, document roundtrip, and the
  first-scan-before-filter guard.
- CLI process tests cover add/list/enable/disable/remove, malformed-code errors, first
  and follow-up RAM scans, JSON output, saved scan files, and missing `--value` errors.
- The `run --cheat-code` smoke path reports the write count in `run --json` and the
  patched bytes in `--dump-ram`.
