# FAQ

## Does 5DO include a BIOS or games?

No. Supply legally obtained files. Never upload BIOS ROMs, game images, or extracted
assets to the wiki, issues, discussions, or pull requests.

## Which disc formats work?

ISO (2048-byte sectors), BIN (2352-byte sectors), CUE+BIN, CHD (including parent/child),
CDI, NRG, Alcohol MDS/MDX, CloneCD CCD/IMG/SUB, ISO/BIN/CUE+BIN inside ZIP/7z, and
M3U/M3U8 playlists for multi-disc games.

## Is there a download?

Yes. **v1.28.1** is available on
[GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.28.1). There are
five bundles (Windows x64/arm64, Linux x64/arm64, and macOS arm64), plus unsigned
Windows x64/arm64 setup installers and Linux `.deb`, `.rpm`, AppImage, and Flatpak
packages. Each bundle contains both the desktop app and the CLI. You can also build
from source.

## Do I need .NET installed?

No. The downloaded bundles are **self-contained**: the .NET 11 runtime is embedded in
the single-file apphosts and no separate runtime install is required, including on
Windows where the app-local MSVC runtime that OpenAL Soft needs is also bundled.

The .NET 11 SDK is only required to build from source.

## How compatible is it?

The compatibility matrix covers 378 game-test-set titles: 375 are playable under the
binary beyond-title rule, with 0 `Behind`/0 `Regression` rows. The separate 594-image
loadability sweep covers 593 rendered, 1 known no-video case, and 0 not-loadable rows.
The library catalogues 414 unique titles across 1,371 images, including three audio-only
CHDs. This is documented compatibility, not full-library compatibility. See
[Compatibility](Compatibility).

## Does it run on Linux and macOS?

**Windows x64, Linux x64, and macOS arm64 are validated targets.** Linux arm64 and
Windows arm64 pass the native CLI/frontend runtime smoke. Intel macOS is unsupported;
Raspberry Pi is out of scope. See
[Compatibility](https://purelogiccode.github.io/5DO/Compatibility.html).

## Why is it called 5DO?

C# identifiers cannot start with a digit. The solution and namespaces use the
`FiveDo` prefix.

## Are save states compatible with 4DO?

No. 5DO uses `.tdos` v3. Versions 1 and 2 remain readable. See
[Save states](https://purelogiccode.github.io/5DO/SaveStates.html).

## Does it collect telemetry?

No. Diagnostics bundles are local and scrub user paths and account names. See
[Privacy](https://purelogiccode.github.io/5DO/Privacy.html).

## Can I use it commercially?

No. 5DO is donationware under the FreeDO modified GNU LGPL. Donations do not grant
commercial rights. See [Legal](Legal).

## How do I report a bug?

Use the bug or compatibility issue form with version, OS, renderer, BIOS/disc details,
exact steps, and a privacy-scrubbed diagnostics bundle. See
[Contributing](Contributing).
