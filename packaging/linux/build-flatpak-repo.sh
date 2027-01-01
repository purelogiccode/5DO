#!/usr/bin/env bash
#
# Build a self-hosted Flatpak repository from a published linux bundle.
#
# The output contains:
#   repo/                 OSTree repository suitable for a static HTTPS host
#   packages/*.flatpak    the single-file bundle and its SHA-256 sidecar
#   5do.flatpakrepo       remote descriptor for `flatpak remote-add`
#   5do.flatpakref        one-file install descriptor
#   README.md             hosting and client instructions
#
# Signing is optional but recommended. Pass --gpg-key so the repository summary and the
# descriptors carry the public key; without it, clients must opt out of GPG verification.
#
# Usage:
#   bash packaging/linux/build-flatpak-repo.sh \
#       --bundle artifacts/bundle/linux-x64 --rid linux-x64 \
#       --version 1.22.0 --repo-url https://example.com/5do \
#       --output artifacts/flatpak-repo --gpg-key 0123456789ABCDEF
#
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo_root="$(cd "$script_dir/../.." && pwd)"
app_id="io.github.purelogiccode.FiveDO"
branch="stable"
arch=""
bundle=""
rid="linux-x64"
version=""
output=""
repo_url=""
gpg_key=""
runtime_version="26.08"
deps_remote="flathub"

usage() {
    sed -n '2,27p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --bundle) bundle="${2:-}"; shift 2 ;;
        --rid) rid="${2:-}"; shift 2 ;;
        --version) version="${2:-}"; shift 2 ;;
        --output) output="${2:-}"; shift 2 ;;
        --repo-url) repo_url="${2:-}"; shift 2 ;;
        --gpg-key) gpg_key="${2:-}"; shift 2 ;;
        --arch) arch="${2:-}"; shift 2 ;;
        --runtime-version) runtime_version="${2:-}"; shift 2 ;;
        --deps-remote) deps_remote="${2:-}"; shift 2 ;;
        -h|--help) usage; exit 0 ;;
        *) echo "Unknown argument: $1" >&2; usage >&2; exit 2 ;;
    esac
done

if [[ -z "$bundle" || -z "$output" || -z "$repo_url" ]]; then
    echo "--bundle, --output, and --repo-url are required." >&2
    exit 2
fi
if [[ ! -d "$bundle" ]]; then
    echo "Bundle directory not found: $bundle" >&2
    exit 1
fi
if [[ ! "$repo_url" =~ ^https?:// ]]; then
    echo "--repo-url must be an absolute http or https URL." >&2
    exit 2
fi
repo_url="${repo_url%/}"

if [[ -z "$version" ]]; then
    version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo_root/Directory.Build.props" | head -n1)"
fi
version="${version#v}"
if [[ -z "$version" ]]; then
    version="0.0.0"
fi

if [[ -z "$arch" ]]; then
    case "$rid" in
        linux-x64) arch="x86_64" ;;
        linux-arm64) arch="aarch64" ;;
        *) echo "Unsupported --rid: $rid (expected linux-x64 or linux-arm64)" >&2; exit 2 ;;
    esac
fi

mkdir -p "$output"
output="$(cd "$output" && pwd)"
packages="$output/packages"
repo="$output/repo"
rm -rf "$packages" "$repo"
mkdir -p "$packages" "$repo"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# Build the .flatpak and keep the OSTree repo. build-flatpak.sh owns the manifest,
# runtime installation, and the self-contained apphost checks.
bash "$script_dir/build-flatpak.sh" \
    --bundle "$bundle" \
    --rid "$rid" \
    --version "$version" \
    --output "$packages" \
    --arch "$arch" \
    --runtime-version "$runtime_version" \
    --deps-remote "$deps_remote" \
    --repo-dir "$work/repo"

cp -a "$work/repo"/. "$repo"/

update_args=(--generate-static-deltas)
if [[ -n "$gpg_key" ]]; then
    update_args+=(--gpg-sign="$gpg_key")
fi
flatpak build-update-repo "${update_args[@]}" "$repo"

gpg_key_value=""
if [[ -n "$gpg_key" ]]; then
    gpg_key_value="$(gpg --export "$gpg_key" | base64 -w0)"
fi

write_descriptor() {
    local path="$1"
    shift
    cat >"$path"
}

write_descriptor "$output/5do.flatpakrepo" <<EOF
[Flatpak Repo]
Title=5DO
Url=$repo_url/repo
Homepage=https://github.com/purelogiccode/5DO
Comment=3DO Interactive Multiplayer emulator
Description=A modern, source-available C# emulator for the 3DO Interactive Multiplayer.
EOF
if [[ -n "$gpg_key_value" ]]; then
    printf 'GPGKey=%s\n' "$gpg_key_value" >>"$output/5do.flatpakrepo"
fi

write_descriptor "$output/5do.flatpakref" <<EOF
[Flatpak Ref]
Title=5DO
Name=$app_id
Branch=$branch
Url=$repo_url/repo
SuggestRemoteName=5do
RuntimeRepo=https://flathub.org/repo/flathub.flatpakrepo
IsRuntime=false
EOF
if [[ -n "$gpg_key_value" ]]; then
    printf 'GPGKey=%s\n' "$gpg_key_value" >>"$output/5do.flatpakref"
fi

cat >"$output/README.md" <<EOF
# 5DO Flatpak repository

Serve this directory over HTTPS. The client commands are:

\`\`\`sh
flatpak remote-add --user --if-not-exists 5do $repo_url/5do.flatpakrepo
flatpak install --user 5do $app_id
flatpak run $app_id
\`\`\`

The one-file reference \`5do.flatpakref\` can be opened directly by a desktop
software center.

The repository is unsigned unless this build was made with \`--gpg-key\`. For an
unsigned test repository, add \`--no-gpg-verify\` to \`flatpak remote-add\`; do not use
that option for a public repository.

The runtime \`org.freedesktop.Platform\` is fetched from Flathub by the client. The
single-file bundle in \`packages/\` remains available for local installation.
EOF

(cd "$packages" && sha256sum ./*.flatpak) >"$packages/SHA256SUMS-flatpak.txt"
printf 'Built Flatpak repository at %s\n' "$output"
printf '  remote:  %s/5do.flatpakrepo\n' "$repo_url"
printf '  package: %s\n' "$(basename "$(find "$packages" -maxdepth 1 -name '*.flatpak' | head -n1)")"
