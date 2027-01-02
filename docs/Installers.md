# Installers and file associations

5DO ships the portable five-bundle matrix as its primary release artifact; the macOS
bundle itself is a drag-to-Applications DMG. **UX-16** added installer/package scripts on
top of those bundles, and the release workflow now builds and publishes the Windows setup
installers and Linux packages. Signing is conditional: Windows Authenticode needs a
certificate, macOS notarization needs a Developer ID Application identity, a Developer ID
Installer identity for the `.pkg`, and a keychain profile. Linux and
Windows release artifacts are verified with `SHA256SUMS` only; there are no Windows
signatures or Linux GPG signatures. When a release is built from this workflow, the
Windows setup installers and Linux packages are published as release assets and install
directly from the downloaded file
(`5do-<version>-win-x64-setup.exe`, `sudo apt install ./5do_<version>_amd64.deb`,
`sudo dnf install ./5do-<version>-1.linux.x86_64.rpm`, or
`flatpak install --user ./5do-<version>-linux-x86_64.flatpak`); no package repository is hosted. Nothing
is committed to this repository when the credentials are absent; the unsigned packages
and installers remain usable.

| Platform | Artifact | Script | Status |
|---|---|---|---|
| Windows | `5do-<version>-win-x64-setup.exe`, `win-arm64` | `packaging/windows/build-installer.ps1` | Unsigned Inno Setup installers built for both architectures by `build-bundle.yml`, included in the release asset set, and covered by the x64 silent install/launch/association/uninstall smoke test. Published beginning with v1.25.1; the installer restores pre-existing associations on uninstall only when 5DO still owns them and writes a `.5do-install` marker so setup-installed copies update via the next setup executable. The portable ZIP bundles remain available. The historical v1.25.0 release predates setup-installer publication and has no setup assets. |
| Linux | `5do_<version>_amd64.deb` / `5do_<version>_arm64.deb`, `5do-<version>-1.linux.<rpm_arch>.rpm`, `5do-<version>-linux-<arch>.AppImage`, `5do-<version>-linux-<arch>.flatpak` (x64 and arm64) | `packaging/linux/build-deb.sh`, `build-rpm.sh`, `build-appimage.sh`, `build-flatpak.sh` | Built; metadata, MIME, and AppStream validated; AppImage/Flatpak smoke-tested in CI; release assets validated with SHA256SUMS only |
| macOS | `5do-<version>-osx-<arch>.dmg`, `.pkg`, `.app` | `packaging/macos/build-macos-package.sh` | Built natively in CI; DMG is the published macOS bundle |

The authoritative build instructions and script arguments are in
[`packaging/README.md`](https://github.com/purelogiccode/5DO/blob/master/packaging/README.md).

## File associations

The installed desktop app accepts a positional disc path or `--disc <path>`, which is
the same path the shell passes from a file association.

- **Windows:** Inno Setup registers `5DO.Disc` for `.iso`, `.cue`, `.chd`, `.bin`, `.cdi`, `.nrg`, `.mds`, `.mdx`, and `.ccd`
  and `5DO.Playlist` for `.m3u`. The association is per-user when the installer is not
  elevated and machine-wide when it is.
- **Linux:** the package installs `/usr/share/mime/packages/5do.xml` with the
  `application/x-3do-disc` MIME type for `.iso`, `.cue`, `.chd`, `.bin`, `.cdi`, `.nrg`, `.mds`, `.mdx`, and `.ccd`, plus the
  `5do.desktop` entry and `5do` SVG icon. `postinst` refreshes the desktop and MIME
  databases. The Flatpak bundle exports the same MIME definition, desktop entry, and
  icons from inside the sandbox under the `io.github.purelogiccode.FiveDO` app ID.
- **macOS:** the `.app` declares `com.5do.disc-image` as an exported UTI plus a
  `CFBundleDocumentTypes` viewer entry. Finder opens the selected image with the app.

## Signing and notarization

- **Windows Authenticode:** pass `-SignCommand` to `build-installer.ps1`. The wrapper
  hands it to Inno Setup as the `5doSign` sign tool; the installer and uninstaller are
  signed. Without a certificate the installer is unsigned but fully functional.
- **macOS Developer ID:** pass `--sign-identity` (or set `MACOS_SIGN_IDENTITY`). The
  script signs `5DO.app` with the hardened runtime and the JIT entitlements required by
  the self-contained .NET apphost. Pass `--installer-sign-identity` (or
  `MACOS_INSTALLER_SIGN_IDENTITY`) to sign the `.pkg` with `pkgbuild --sign`; an
  installer identity requires an app identity. Pass `--notary-profile` (or
  `MACOS_NOTARY_PROFILE`) to submit and staple the DMG and PKG with `notarytool`;
  notarization requires both identities so the `.pkg` is signed before submission.
  Without credentials, the DMG and `.pkg` remain unsigned.
- **Linux:** release downloads are validated with `SHA256SUMS.txt` /
  `SHA256SUMS-linux.txt`; there are no detached `.asc` signatures and no keyring. The
  packages are release assets, not a hosted repository; users install them with
  `sudo apt install ./5do_<version>_amd64.deb` or
  `sudo dnf install ./5do-<version>-1.linux.x86_64.rpm`. The full runbook, verification
  commands, and the optional mirror tooling are in
  [LinuxDistribution.md](LinuxDistribution.md).

No certificate, Apple account, or private key is committed to this repository.

## Linux packaging validation (2026-11-17, unsigned)

> Historical: this run predates the removal of Linux release signing. The current
> release path publishes `SHA256SUMS` only; the signing notes below are retained as
> evidence for the older workflow.

CI run <https://github.com/purelogiccode/5DO/actions/runs/44193278546> built, validated,
installed, and packaged the Linux set from the 1.12.0 bundles:

- **Artifacts:** `5do_1.12.0_amd64.deb` 83.5 MB, `5do_1.12.0_arm64.deb` 76.3 MB,
  `5do-1.12.0-1.x86_64.rpm` 83.6 MB, `5do-1.12.0-1.aarch64.rpm` 100.3 MB,
  `5do-x86_64.AppImage` 97.6 MB with a `.zsync`; the AppImage ran its `--version`
  self-check through `--appimage-extract-and-run` during the build.
- **Native builds:** x86_64 on `ubuntu-latest`, aarch64 on `ubuntu-24.04-arm`. The
  earlier cross-build failed because `rpmbuild` rejects a foreign target.
- **Metadata:** `desktop-file-validate`, `appstreamcli validate --no-net`, and
  `update-mime-database` pass; `dpkg-deb`/`rpm -qlp` confirm the desktop entry, MIME
  XML, AppStream metainfo, 256 px icon, and copyright.
- **Install tests:** `apt-get install ./5do_1.12.0_amd64.deb` succeeded on the Ubuntu
  runner, `5do --version`, `5do-cli selftest --json`, and `5do-cli doctor` ran, and
  `apt-get remove` cleaned up `/usr/bin/5do`. The x86_64 RPM installed with
  `rpm -i --nodeps`; `/opt/5do/FiveDo --version` and `/opt/5do/FiveDo.Cli --version`
  ran; `rpm -e` removed `/opt/5do`.
- **RPM strip fix:** the first green build produced a 13.2 MB RPM with a 36 MB installed
  size. `brp-strip` had rewritten the self-contained apphosts and dropped the appended
  .NET bundle. The spec now sets `%global __os_install_post %{nil}`, and the RPM
  install test guards the regression; the corrected package installs 273 MB (x86_64) /
  301 MB (aarch64).
- **Signing (historical):** `LINUX_GPG_PRIVATE_KEY` was not configured for this run, so
  the packages are unsigned and the `.asc`/keyring files are absent. The workflow at the
  time would sign when the secret existed; release signing has since been removed in
  favor of `SHA256SUMS` only.
- **Checksums:** `SHA256SUMS-linux.txt` lists all four packages and the AppImage; the
  per-file `.sha256` outputs verify. The publish job's install test is the release
  gate for the unsigned path.
- **Mirror tooling (`REL-05`, 2026-11-17):** `build-apt-repo.sh`/`build-rpm-repo.sh`
  produced signed `InRelease`/`Release.gpg` and `repomd.xml.asc` plus the published
  `5do-archive-keyring.gpg`; Debian 13, Ubuntu 22.04.1, Linux Mint 22.3, and Fedora 45
  installed `5do` from the served trees and rejected tampered metadata. Details in
  [LinuxDistribution.md](LinuxDistribution.md) §5.1 and [TestCorpus.md](TestCorpus.md)
  §1.1cn.
- **Software-center metadata (`REL-06`, 2026-11-18):** GNOME Software 46.0 on Linux Mint
  22.3 shows *5DO* in the installed list and on its details page with the 256 px icon,
  summary, description, both screenshots, and an Open button; a real ISO keeps
  `application/vnd.efi.iso` (alias `application/x-iso9660-image`) and 5DO stays the handler
  for the 3DO/CD-image types. Details in [LinuxDistribution.md](LinuxDistribution.md) §5.2
  and [TestCorpus.md](TestCorpus.md) §1.1cp.

## Windows setup-installer release integration (2026-12-16, unsigned)

Historical local validation with Inno Setup 6.7.1 before the v1.25.1 installer fixes:

- `build-installer.ps1` now validates the bundle's apphost and native DLL PE machine types
  against the requested architecture, checks `PACKAGE.txt` rid/version, supports absolute
  output paths, and emits version metadata in the setup executable. `5do.iss` accepts
  `commandline` privilege overrides so scripted `/CURRENTUSER` installs work alongside
  the interactive dialog.
- Built `5do-1.25.0-win-x64-setup.exe` (SHA-256
  `13400c68b98527015eb094146ac2e4fe1f9d9153b48df596456627ecb4ef73bd`) and
  `5do-1.25.0-win-arm64-setup.exe` (SHA-256
  `742201648165d699622a25078b92a6b48dd669e45c398ab632c8b5f8cdda2647`) from the published
  1.25.0 bundles; the arm64 build verified the ARM64 bundle inputs and both `.sha256`
  files match the produced executables.
- Silent per-user x64 install to a temporary directory succeeded; the installed
  `FiveDo.Cli.exe --version` reported `5DO 1.25.0`, `selftest --json` passed **15/15**,
  and the installed frontend `--smoke-test` wrote `FRONTEND SMOKE OK 1.25.0`. HKCU
  associations resolved `.iso` to `5DO.Disc` and `.m3u` to `5DO.Playlist`, the
  `Applications\FiveDo.exe\SupportedTypes` entry included `.iso`, and the `5DO.Disc`
  open command pointed at the installed frontend. Silent uninstall exited 0, removed the
  install directory, `5DO.Disc`/`5DO.Playlist` ProgIDs,
  `Applications\FiveDo.exe`, and the association default values (empty extension keys
  created by the installer were removed as well); the host's pre-existing `.chd`/`.m3u`
  registry state was restored after the test.
- `build-bundle.yml` builds both setup executables on the Windows bundle jobs and runs
  the x64 install/smoke/uninstall gate; `release.yml` includes both
  `5do-*-setup.exe` files in `SHA256SUMS.txt` and the published release assets. The
  setup-installer release integration landed after the v1.25.0 tag; the v1.25.1 release
  is the first to publish both setup executables (see below).
- **v1.25.1 installer hardening:** pre-existing disc/playlist associations are backed up
  in the installer and restored on uninstall only when 5DO still owns the association;
  only 5DO-created `Applications\FiveDo.exe\SupportedTypes` values are removed;
  `.5do-install` marks the installed directory for the updater fallback; `build-installer.ps1`
  requires PowerShell 7 and derives the version from `PACKAGE.txt`. Local Inno Setup 6.7.1
  x64 and arm64 builds passed validation, a silent per-user install, CLI/frontend smoke,
  seeded `.iso`/`.m3u`/`.chd` association restoration, and uninstall cleanup. Release run
  <https://github.com/purelogiccode/5DO/actions/runs/49742989653> published
  `5do-1.25.1-win-x64-setup.exe` (SHA-256
  `bf6ec30f658e2ab1a5800ace030a93e387e24786cfebae0339b0be0c4fd59c02`) and
  `5do-1.25.1-win-arm64-setup.exe` (SHA-256
  `3ef95fa7b765b88c97620effc462ca109550ef7814535a86a99ea6cf0b0b4a4f`); the workflow's
  x64 silent install/smoke/association/uninstall gate passed, and a local silent
  install/uninstall of the published x64 setup confirmed `.5do-install` creation and
  removal.

Windows x64, Inno Setup 6.7.1, unsigned 1.6.0 bundle:

- Built `5do-1.6.0-win-x64-setup.exe` from `5do-1.6.0-win-x64.zip`; SHA-256
  `e3ecba618a10aacb16225108e6c88d66d6de4fde51d34686b2462f856b830e64`.
- Silent per-user install to a temporary directory succeeded; the installed
  `FiveDo.Cli.exe --version` reported `5DO 1.6.0` and the frontend
  `--smoke-test` wrote `FRONTEND SMOKE OK 1.6.0` (`windowState=Normal`). Both
  processes exited 0.
- `HKCU\Software\Classes\.iso`, `.cue`, `.chd`, `.bin`, `.cdi`, and `.nrg` resolved to `5DO.Disc`;
  `.m3u` resolved to `5DO.Playlist`; the open command launched the installed frontend
  with `"%1"`.
- Silent uninstall exited 0 and removed the ProgIDs and default extension values.
- Built the arm64 installer from the published `win-arm64` bundle
  (`5do-1.6.0-win-arm64-setup.exe`).

Linux x64 (WSL Ubuntu 22.04):

- `5do_1.6.0_amd64.deb` built with `dpkg-deb`; control metadata reports
  `Architecture: amd64`, `Depends: dotnet-runtime-11.0`, and the expected
  `/opt/5do`, `/usr/bin/5do`, desktop, icon, and MIME paths.
- `5do-1.6.0-1.x86_64.rpm` built with `rpmbuild`; `rpm -qip` reports the expected
  name/version/license and `rpm -qlp` lists the same payload.
- `desktop-file-validate` exits 0, and `update-mime-database` produces
  `application/x-3do-disc` globs for `*.iso`, `*.cue`, `*.chd`, `*.bin`, `*.cdi`, and `*.nrg`.

macOS arm64 (native CI; Intel macOS was dropped in 1.12.0):

- `package-bundle.ps1` ran `build-macos-package.sh` from the staged bundle and produced
  `5do-1.7.1-osx-arm64.dmg` (plus `.pkg`) in CI run
  <https://github.com/purelogiccode/5DO/actions/runs/42877150967>.
- `build-bundle.yml` selected the DMG as the release asset for each macOS RID; the
  release workflow publishes the DMG instead of the internal tar.gz.
- The app bundle declares `com.5do.disc-image` and a `CFBundleDocumentTypes` viewer entry.
  Signing/notarization are skipped when no Developer ID/keychain profile is supplied.
- The six assets are published at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.7.1> with `SHA256SUMS.txt`.
  Local copies are in `src/FiveDo.Frontend.Avalonia/bin/Release`; all six
  `5do-1.7.1-*` SHA-256 entries verify.

## 1.10.2 bundle validation (2026-11-15)

- Local win-x64 bundle rebuilt from the fixed source: `FiveDo.Cli.exe --version` reports
  `5DO 1.10.2`, both `OpenAL32.dll` and `soft_oal.dll` are present, the published CLI
  loads OpenAL Soft `1.23.1`, `audio devices --json` lists the `OpenAL Soft on ...`
  endpoints, and the published frontend writes `FRONTEND SMOKE OK 1.10.2`.
- `package-bundle.ps1` rejects a publish tree missing `OpenAL32.dll` and includes both
  DLLs in the win-x64 bundle.
- Full suite **2,365/2,365**; build, locked restore, format, and InspectCode clean.
- Release run <https://github.com/purelogiccode/5DO/actions/runs/43776600683> passed
  all six bundle jobs and the publish job. Each bundle job verified the documentation,
  the absence of PDB/XML/runtime folders, the apphost architecture, the loader-named
  OpenAL runtime, CLI `selftest`, and the frontend smoke marker.
- The six bundles and `SHA256SUMS.txt` are published at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.10.2>; every published hash
  verifies and the assets are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`:
  - `5do-1.10.2-win-arm64.zip` `d9a52b8afbb855ff4632c3cd3dd50c68d7ef849f1e0763e379dd3c86ca7f0db8`
  - `5do-1.10.2-win-x64.zip` `3ac67c5ed06f52a50584f0f5c0f80249e3fe3dec0ea59f1369e74c2986671042`
  - `5do-1.10.2-linux-arm64.tar.gz` `3c36ab2454615cfc7f9a55e770fe1c97f09de276db0ddd49c5f769f1197f6529`
  - `5do-1.10.2-linux-x64.tar.gz` `f90e930a05f5d533a922492c2c8ee469797378b456651a8ac8187497add56563`
  - `5do-1.10.2-osx-arm64.dmg` `97d7202bbef7c40009fcd3e5eede201d691164fd8db4184d02db6e881971dc27`
  - `5do-1.10.2-osx-x64.dmg` `a91cfbd42e6f0b7a4f7d05437d0e8754e9faf3f8ca65ebe1f96ddd0abd28d700`
- Docs run <https://github.com/purelogiccode/5DO/actions/runs/43778248201> deployed
  the Pages site and wiki. `WhatsNew.html`, `ReleaseNotes-1.10.2.html`, and
  `wiki/Release-1.10.2` return HTTP 200.

## 1.10.1 bundle validation (2026-11-15)

- CI run <https://github.com/purelogiccode/5DO/actions/runs/43760004443> passed every
  required job, including build/test on Windows/Linux/macOS, the RID-agnostic lock
  check, format, benchmark gates, trimmed CLI/frontend, both NativeAOT apphosts, the six
  bundle jobs, and the aggregate gate. Each bundle job verified `PACKAGE.txt`, the exact
  `docs/ReleaseNotes-1.10.1.md`, the absence of PDB/XML/runtime folders, the apphost
  architecture, CLI `selftest`, and the frontend smoke marker.
- CI also exercised the renamed `FiveDo.exe` / `FiveDo` apphost and its new
  `FRONTEND SMOKE OK 1.10.1` marker.
- Release run <https://github.com/purelogiccode/5DO/actions/runs/43760492909> built and
  published the six bundles and `SHA256SUMS.txt` at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.10.1>.
- The local Windows x64 bundle reports `5DO 1.10.1`, passes `selftest`, writes
  `FRONTEND SMOKE OK 1.10.1`, and contains no `runtime/`, PDB, or XML files.
- All six published `5do-1.10.1-*` SHA-256 entries verify; the assets are copied into
  `src/FiveDo.Frontend.Avalonia/bin/Release`:
  - `5do-1.10.1-win-arm64.zip` `a20e321a178979d2106ac9b49ddd05e125ea08cdb0d5a6572ebdbf36464263c3`
  - `5do-1.10.1-win-x64.zip` `a0db37b37f62c71f2e6250326152e4dfe20958af741eb34712371eee89ffeb90`
  - `5do-1.10.1-linux-arm64.tar.gz` `899c91ee3741965111452cd703f133d0ff67013ce1b4b24d16244efc80bd5ecb`
  - `5do-1.10.1-linux-x64.tar.gz` `716633cd75683625a0b9e6dfcca302e863ba3e99a0ebc07c261838ac662b1def`
  - `5do-1.10.1-osx-arm64.dmg` `6bc0a64450fb7c9f3ed260b78b0cc3f671396371299186e26c0b51d54f6028ef`
  - `5do-1.10.1-osx-x64.dmg` `80eba4e75b5d7c03cfa411d548eaa38f688e454bd445255c6ebcda3dccab1023`
- Full suite **2,344/2,344**, locked restore, build, format, and
  `jb inspectcode --severity=WARNING` report no warnings or errors.
- Docs run <https://github.com/purelogiccode/5DO/actions/runs/43760004392> deployed the
  Pages site and wiki. `WhatsNew.html`, `ReleaseNotes-1.10.1.html`, and
  `wiki/Release-1.10.1` return HTTP 200.

## 1.10.0 bundle validation (2026-11-15)

- CI run <https://github.com/purelogiccode/5DO/actions/runs/43735222579> passed every
  required job, including the six bundle jobs. The bundle jobs now assert that each
  archive contains `README.md`, `LICENSE`, `THIRD-PARTY-NOTICES.md`, `whatsnew.md`, and
  the exact `docs/ReleaseNotes-<version>.md` for the build version.
- Initial release run
  <https://github.com/purelogiccode/5DO/actions/runs/43733549470> published
  `v1.10.0`. A packaging refresh run
  <https://github.com/purelogiccode/5DO/actions/runs/43735694120> then rebuilt the six
  bundles from master so the archives include `docs/ReleaseNotes-1.10.0.md` (the first
  build selected the lexicographically latest 1.9.1 notes).
- The release is marked latest at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.10.0> with six bundles and
  `SHA256SUMS.txt`.
- The local Windows x64 bundle reports `5DO 1.10.0`, passes `selftest`, and writes
  `FRONTEND SMOKE OK 1.10.0`; the bundle contains no `runtime/`, PDB, or XML files.
- All six published `5do-1.10.0-*` SHA-256 entries verify; the assets are copied into
  `src/FiveDo.Frontend.Avalonia/bin/Release`:
  - `5do-1.10.0-win-arm64.zip` `3ac2ebd96aebbd9ed396f7203a3ce0538c25dbd4976c83f4822c549251dc764f`
  - `5do-1.10.0-win-x64.zip` `5de65601addfb0cbd43989972bd4ef9b645fb40e144a0e268d9ff28b4c096adc`
  - `5do-1.10.0-linux-arm64.tar.gz` `c5d39d82e6681603db0adeec9be8d04344d2326972291b128609e8e971d6d795`
  - `5do-1.10.0-linux-x64.tar.gz` `8360bc40150344b824b25ba1d1f8796a578c5052a3c166e58556a602e1d62eba`
  - `5do-1.10.0-osx-arm64.dmg` `63382fa44275b9679d5e04bb2f4fc76d21f45b0931f2eeb5071bc750107a4f95`
  - `5do-1.10.0-osx-x64.dmg` `1c7063c32d4078e949a2faf386966fd45956349de36ba6f2ffcfb9dd0ba0e37d`
- Full suite **2,338/2,338**, locked restore, build, format, and
  `jb inspectcode --severity=WARNING` report no warnings or errors.
- Docs run <https://github.com/purelogiccode/5DO/actions/runs/43736567863> deployed the
  Pages site and wiki. `WhatsNew.html`, `ReleaseNotes-1.10.0.html`, and
  `wiki/Release-1.10.0` return HTTP 200.

## 1.9.1 bundle validation (2026-11-14)

- Release run <https://github.com/purelogiccode/5DO/actions/runs/43566963957> built and
  published six framework-dependent bundles and `SHA256SUMS.txt` at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.9.1>.
- The Windows x64 and Linux x64 bundle jobs ran CLI `--version`/`selftest` and the
  desktop `--smoke-test`; all jobs verified the apphost architecture, the
  no-runtime/no-PDB/no-XML rule, and the bundle contents.
- The local Windows x64 bundle reports `5DO 1.9.1`, passes `selftest`, and writes
  `FRONTEND SMOKE OK 1.9.1` with `locale=fr` and `firstMenuHeader=Fichier`; the Japanese
  smoke marker writes `firstMenuHeader=ファイル`.
- All six published `5do-1.9.1-*` SHA-256 entries verify; the assets are copied into
  `src/FiveDo.Frontend.Avalonia/bin/Release`.
- Full suite **2,259/2,259**, locked restore, build, format, and
  `jb inspectcode --severity=WARNING` report no warnings or errors.

## 1.9.0 bundle validation (2026-11-14)

- Release run <https://github.com/purelogiccode/5DO/actions/runs/43558324543> built and
  published six framework-dependent bundles and `SHA256SUMS.txt` at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.9.0>.
- The Windows x64 and Linux x64 bundle jobs ran CLI `--version`/`selftest` and the
  desktop `--smoke-test`; all jobs verified the apphost architecture, the
  no-runtime/no-PDB/no-XML rule, and the bundle contents.
- The local Windows x64 bundle reports `5DO 1.9.0`, passes `selftest`, and writes
  `FRONTEND SMOKE OK 1.9.0` with `locale=de` and `firstMenuHeader=Datei`.
- All six published `5do-1.9.0-*` SHA-256 entries verify; the assets and internal macOS
  tarballs are copied into `src/FiveDo.Frontend.Avalonia/bin/Release`.
- Full suite **2,252/2,252**, locked restore, build, format, and a clean-cache
  `jb inspectcode --severity=WARNING` pass.

## 1.8.0 bundle validation (2026-11-11)

- Release run <https://github.com/purelogiccode/5DO/actions/runs/42959751665> built and
  published six framework-dependent bundles and `SHA256SUMS.txt` at
  <https://github.com/purelogiccode/5DO/releases/tag/v1.8.0>.
- The Windows x64 and Linux x64 bundle jobs ran CLI `--version`/`selftest` and the
  desktop `--smoke-test`; all Windows, Linux, and macOS jobs verified the apphost
  architecture, the no-runtime/no-PDB/no-XML rule, and the bundle contents.
- The local Windows x64 bundle reports `5DO 1.8.0`, passes `selftest`, and writes
  `FRONTEND SMOKE OK 1.8.0` (`windowState=Normal`).
- All six published `5do-1.8.0-*` SHA-256 entries verify; the assets are copied into
  `src/FiveDo.Frontend.Avalonia/bin/Release`.
