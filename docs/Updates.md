# Updates

5DO checks the public GitHub release feed for `purelogiccode/5DO` at startup (at most
once every six hours). The check is opt-out, sends no user, machine, game, or settings
data, and only requests the public release metadata. Turn it off with **Settings > Video >
Check for updates when 5DO starts**, `--no-update-check`, or
`FIVEDO_UPDATE_CHECK=0`.

## What the desktop flow does

When a newer release is available, the update dialog shows the current and latest
versions. **Download and Install** performs the unsigned automatic-update flow:

1. Downloads the release `SHA256SUMS.txt` over HTTPS.
2. Selects the matching bundle for the running platform and architecture:
   - Windows: `5do-<version>-win-x64.zip` or `win-arm64.zip`.
   - Linux AppImage: `5do-<version>-linux-x86_64.AppImage` or `linux-aarch64.AppImage`.
   - Linux portable: `5do-<version>-linux-x64.tar.gz` or `linux-arm64.tar.gz`.
   - macOS: `5do-<version>-osx-arm64.dmg`.
3. Downloads the bundle over HTTPS, hashing it while streaming.
4. Rejects the package unless its SHA-256 exactly matches the manifest entry. Partial
   files are deleted and a failed package is never staged.
5. Verifies the package again before extraction.
6. Extracts or copies the bundle into a staging directory beside the running build, and
   copies the files that the update will replace into a timestamped backup.
7. Starts a small detached helper, then closes 5DO. The helper waits for the process to
   exit, copies the staged files over the installation, and starts the new version.
   Files that are not part of the bundle, including portable-mode settings, save states,
   NVRAM, screenshots, recordings, and game images, stay in place.
8. If the new version exits with a non-zero status within six seconds, the helper removes
   files added by the update, restores the replaced files from the backup, and starts the
   previous build.

Settings, save states, NVRAM, screenshots, recordings, and game files are never deleted.
Files stored outside the application folder are untouched; files stored inside a
portable folder are preserved by the overlay, though obsolete files from older bundles
may remain after an update.

## Platform behavior

- **Windows portable ZIP:** the application files are updated in place. Files replaced by
  the bundle are backed up; portable settings, saves, and game files are not removed. The
  helper is a hidden PowerShell script. A read-only folder (for example an all-users
  install under `Program Files`) falls back to the release page.
- **Linux AppImage:** the running AppImage file is replaced after exit. The new file is
  marked executable. The helper is a Bash script.
- **Linux tarball:** the extracted application directory is updated in place, keeping
  portable data and other files that are not part of the bundle.
- **macOS DMG:** the DMG is mounted read-only, `5DO.app` is copied to staging, and the
  installed bundle is updated in place after exit. The app bundle must be writable by the
  user.
- **Windows setup installer:** Inno-installed copies carry a `.5do-install` marker in the
  installation directory. 5DO detects that marker and falls back to the release page /
  setup executable instead of applying the portable ZIP overlay, so the Inno uninstall
  record and installed file set stay consistent. Run the latest
  `5do-<version>-win-<arch>-setup.exe` downloaded from the release page to update.
- **Package-manager installs** (`.deb`, `.rpm`, Flatpak) and unsupported targets are not
  modified. Use the distribution package manager or the release page.

## Validation

On 2026-12-14 the path was rerun against the published **1.24.0** release with locally
built 1.23.9 binaries:

- **Windows x64:** `update --force --json` selected `5do-1.24.0-win-x64.zip` and
  `SHA256SUMS.txt`; the download matched
  `e50d17254016176f60746433c83357550cf6b24278ca6fd7121e9d427fa60cff`;
  `update install --yes` staged the ZIP, replaced the application files, and logged
  `Update applied.` The portable flag, a settings file, a save, and a game image kept
  their contents, and no staging or backup directory remained.
- **Linux x64:** the same run on Linux Mint 22.3 with a live X11 session selected
  `5do-1.24.0-linux-x64.tar.gz`; the download matched
  `636b418c57faff7c6cd099a46c043b419a682ce2b6ba4fc40ac0fdfe6c030fc4`;
  the tarball helper replaced the application files and logged `update applied`. The
  portable flag, save, and game image were preserved, and the new 1.24.0 CLI started.
- **Rollback:** the forced new-process failure path remains covered by the Windows helper
  test and the 1.23.0 acceptance runs below.

On 2026-12-13 the unsigned path was exercised end to end with a locally built 1.22.9
bundle updating to the published 1.23.0 release:

- **Windows x64:** the portable 1.22.9 ZIP updated to 1.23.0 after downloading and
  verifying `5do-1.23.0-win-x64.zip` against `SHA256SUMS.txt`. A portable `settings.json`,
  save file, and game image kept their contents; the helper log recorded `Update applied.`;
  no staging or backup directory remained.
- **Windows rollback:** a staged apphost that exited with code 2 triggered
  `New version exited with 2; rolling back.`. The target returned to 1.22.9 with the
  portable data intact.
- **Linux x64:** the 1.22.9 tarball updated to 1.23.0 on Linux Mint 22.3 with the live X11
  session. Portable data was preserved, the helper log recorded `update applied`, and no
  staging or backup directory remained.
- **Linux rollback:** an unavailable display made the new 1.23.0 process exit. The helper
  logged `new version exited; rolling back` and restored 1.22.9 with the portable data
  intact. The rollback keeps the staged and backup directories for recovery rather than
  deleting them.

The CLI also refuses `update install --yes` while the desktop holds the instance lock (or
when `FIVEDO_ALLOW_MULTIPLE=1` is set); close 5DO first. This prevents the helper from
copying over a live installation.

## Trust model

The automatic-update path is currently **unsigned**. Integrity comes from the release
`SHA256SUMS.txt` fetched over HTTPS from the same GitHub release as the bundle. This
protects against download corruption and a modified asset served without a matching
manifest, but it does not authenticate a publisher independent of GitHub. Code-signing
and signed manifests are tracked by `UX-16`; silent/background apply is intentionally
deferred until signing is available.

Downloads are never taken from plain HTTP. The only exception is a loopback HTTP server
used by tests.

## CLI

```powershell
5do update                    # check only
5do update download           # download and verify the platform bundle
5do update install            # stage it and print the install target
5do update install --yes      # close 5DO and apply the staged update
5do update --force --json     # bypass the cache and print machine-readable output
```

See [`CliReference.md`](CliReference.md) for the JSON fields.
