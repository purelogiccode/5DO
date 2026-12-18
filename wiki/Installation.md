# Installation

## Download

Download the bundle or installer for your system and architecture from
[GitHub Releases](https://github.com/purelogiccode/5DO/releases/tag/v1.26.0):

| System | Bundle / installer |
|---|---|
| Windows x64 | `5do-1.26.0-win-x64-setup.exe` or `5do-1.26.0-win-x64.zip` |
| Windows arm64 | `5do-1.26.0-win-arm64-setup.exe` or `5do-1.26.0-win-arm64.zip` |
| Linux x64 | `5do-1.26.0-linux-x64.tar.gz` |
| Linux arm64 | `5do-1.26.0-linux-arm64.tar.gz` |
| macOS arm64 | `5do-1.26.0-osx-arm64.dmg` |

Each bundle contains both the desktop app and the CLI. The bundles are self-contained:
the **.NET 11 runtime is embedded** in the single-file apphosts, so no separate runtime
install is required. No `runtime/` folder is included.

Linux also has `.deb`, `.rpm`, AppImage, and Flatpak downloads for x64 and arm64, and
Windows setup installers are unsigned. The setup installer registers optional
`.iso`/`.cue`/`.chd`/`.bin`/`.cdi`/`.nrg`/`.mds`/`.mdx`/`.ccd` and `.m3u` associations,
backs up any pre-existing associations, and restores them on uninstall only when 5DO
still owns them. Setup-installed copies carry a `.5do-install` marker and update by
running the next setup executable.

## Requirements

- A legally obtained 3DO BIOS (1 MB; optional second 1 MB ROM for BIOS2/Kanji).
- A legally obtained disc image: ISO, BIN, CUE+BIN, CHD, CDI, NRG, MDS/MDX, CCD/IMG/SUB,
  or ISO/BIN/CUE+BIN inside ZIP/7z.
- Windows 10+, a current Linux desktop, or macOS 12+ (Apple Silicon).
- OpenGL 3.3 or GLES 3.0/3.1 for GPU presentation; a CPU fallback exists.
- No system OpenAL install is required; OpenAL Soft 1.23.1 is bundled.

The .NET 11 SDK is only needed for source builds.

## Run the downloaded bundle

Windows (portable ZIP):

```powershell
Expand-Archive .\5do-1.26.0-win-x64.zip -DestinationPath 5do-win-x64
.\5do-win-x64\FiveDo.exe
```

Linux:

```sh
mkdir 5do-linux-x64
tar -xzf 5do-1.26.0-linux-x64.tar.gz -C 5do-linux-x64
cd 5do-linux-x64
./FiveDo
```

macOS: open `5do-1.26.0-osx-arm64.dmg`, drag `5DO.app` to Applications, and launch it.
The CLI is inside `5DO.app/Contents/MacOS/FiveDo.Cli`.

If the extracted executable is not executable on Linux/macOS:

```sh
chmod +x FiveDo.Cli FiveDo
```

Open the desktop app, choose **Open BIOS**, select a BIOS such as `panafz1.bin`, choose
**Open Disc**, and press **Play**.

Open a disc directly:

```sh
./FiveDo "Road Rash (USA).chd" --bios panafz1.bin --fullscreen
```

## Headless CLI

```sh
./FiveDo.Cli run game.chd --bios panafz1.bin --frames 600 --frame-out frame.png
```

## Build and run from source

```powershell
git clone https://github.com/purelogiccode/5DO.git
cd 5DO
dotnet build 5DO.sln -c Release
dotnet run -c Release --project src/FiveDo.Frontend.Avalonia
```

## Data folders

The app stores settings, NVRAM, saves, cheats, library state, and logs under the .NET
local application data folder:

```text
Windows: %LOCALAPPDATA%\5DO\
Linux:   ~/.local/share/5DO/
macOS:   the .NET LocalApplicationData location
```

Use **Settings > Paths** or **About** for the exact paths. Portable mode uses
`portable.flag`, `--portable`, or `FIVEDO_DATA_DIR`.

## Full guide

See [Installation](https://purelogiccode.github.io/5DO/Installation.html) and the
[User guide](https://purelogiccode.github.io/5DO/UserGuide.html).
