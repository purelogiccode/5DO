# Troubleshooting

## The app says it cannot find the .NET runtime

Current release bundles are **self-contained** and embed the .NET 11 runtime; they do
not need a separate .NET runtime install. If you see this error, make sure you are
running a current bundle (v1.12.0 or later) from
[GitHub Releases](https://github.com/purelogiccode/5DO/releases) and that the archive was
fully extracted.

If you built from source or are running an old framework-dependent bundle, install the
.NET 11 SDK/runtime from <https://dotnet.microsoft.com/download/dotnet/11.0>. On
Linux/macOS, make the apphosts executable:

```sh
chmod +x FiveDo.Cli FiveDo
```

## The app opens but the game does not start

- Confirm a BIOS is selected and the disc is a supported 3DO image.
- Try a known BIOS such as `panafz1.bin` and a known title.
- Use **Open Disc** rather than dragging an unsupported archive.
- Check **Help > View Log** and **About** for the current BIOS, disc, and renderer.

## Black screen

A black first frame can be normal while the game loads its OS. Run longer:

```powershell
dotnet run --project src/FiveDo.Cli -- run game.chd --bios panafz1.bin `
  --frames 12000 --frame-out last.png
```

Some titles need a different BIOS/region. See
[Compatibility](Compatibility) and
[Known issues](https://purelogiccode.github.io/5DO/KnownIssues.html).

## No audio

- Check **Settings > Audio**, the selected OpenAL device, volume, and mute.
- Run `audio devices` to list playback devices.
- Try `--audio null` to isolate output problems, or `--audio wav --wav-out capture.wav`
  to capture the DSP output.

## OpenGL fails or the UI is slow

5DO falls back to the CPU presenter. Force a backend with
`--gl-backend auto|wgl|angle|software|vulkan`. Update the GPU driver and try
`--gl-backend angle` on Windows. On macOS arm64, Vulkan/MoltenVK is the GPU backend.

## A controller is not detected

- Windows uses XInput; Linux uses evdev (`/dev/input/event*`).
- On Linux, the user normally needs membership in the `input` group.
- Check **Input** for bindings, **Detect and map...** for per-device mapping profiles,
  and **About** for the connected controller count.

## The Windows updater downloaded a ZIP but I installed with setup

Setup-installed copies carry a `.5do-install` marker and do not use the portable ZIP
overlay. Download and run the latest `5do-<version>-win-<arch>-setup.exe` from the
release page to update, or uninstall and switch to the portable ZIP.

## I need to send a diagnostic bundle

Use **Help > Save Diagnostics Bundle...**. The archive includes environment details,
sanitized settings, recent logs, and optional state/frame/replay evidence. Review it
before uploading; it never includes a BIOS or disc image automatically.

## More help

See the [full troubleshooting guide](https://purelogiccode.github.io/5DO/Troubleshooting.html)
and [FAQ](FAQ).
