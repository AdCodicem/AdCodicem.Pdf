#!/usr/bin/env bash
# Checks adpdf's container image (container-image.sh) before anything is pushed, from the archive the push copies.
# What it is: its entry point, its user, which is not root, its working directory and its labels. What it holds: the
# release's executable, byte for byte, and the notices. What it does, as a user runs it, without network: --version
# names the version, and a repair that rewrites a PDF in the mounted directory, which loads OpenSSL's libssl, writes, as
# the user the container is run as, a file that validates. Then Grype reads the archive, with the vulnerability
# database it downloads, for a high or a critical vulnerability with a fix the image lacks: one no fix exists for yet
# is not held against the image, which the next build takes the fix into, since the Dockerfile upgrades Alpine's
# packages.
#
# Usage: container-image-check.sh <archive> <release-dir> <version> <scan>
#   <archive>      container-image.sh's output
#   <release-dir>  release-binaries.sh's output, which holds the executable the image was built from
#   <scan>         gate: such a vulnerability fails the check, before a push; report: it is a warning, so that a fix
#                  Alpine has not shipped yet does not hold back a pull request
#
# Grype runs in its image, pinned by digest, which Renovate updates (renovate.json), given the archive read-only.
set -euo pipefail

grype_image=docker.io/anchore/grype:v0.124.0@sha256:4a04a5aa499cf7b31034a7a64adc098d642ab35b76535db878503dfacf8e9a77

archive="${1:?archive required}"
release="${2:?release directory required}"
version="${3:?version required}"
scan="${4:?gate or report required}"
root="$(cd "$(dirname "$0")/../.." && pwd)"

[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] ||
  { echo "::error::'$version' is not a version." >&2; exit 1; }
[[ "$scan" == gate || "$scan" == report ]] || { echo "::error::'$scan' is neither gate nor report." >&2; exit 1; }
[[ -s "$archive" ]] || { echo "::error::$archive is missing." >&2; exit 1; }
archive="$(cd "$(dirname "$archive")" && pwd)/$(basename "$archive")"
executable="$release/adpdf-$version-linux-musl-x64"
[[ -s "$executable" ]] || { echo "::error::$executable is missing." >&2; exit 1; }
document="$root/tests/corpus/documents/contract/chromium-contract-fr.pdf"
fail() { echo "::error::$1" >&2; exit 1; }

image="adpdf:$version"
loaded="$(docker load --input "$archive")"
[[ "$loaded" == *"Loaded image: $image"* ]] || fail "The archive holds no $image: $loaded"

config="$(docker image inspect --format '{{json .Config.Entrypoint}} {{.Config.User}} {{.Config.WorkingDir}}
{{index .Config.Labels "org.opencontainers.image.version"}} {{index .Config.Labels "org.opencontainers.image.source"}}' \
  "$image")"
expected='["/usr/bin/adpdf"] 10001:10001 /work
'"$version"' https://github.com/AdCodicem/AdCodicem.Pdf'
[[ "$config" == "$expected" ]] || fail "The image is configured as
$config
not as
$expected"

run() { docker run --rm --network none "$@"; }

digest="$(run --entrypoint sha256sum "$image" /usr/bin/adpdf)"
[[ "${digest%% *}" == "$(sha256sum "$executable" | cut -d' ' -f1)" ]] ||
  fail "The image's /usr/bin/adpdf is not the release's executable."
# Listed and read as the image's own user.
notices="$(run --entrypoint sh "$image" -c 'cd /usr/share/doc/adpdf && cat -- * >/dev/null && ls' | tr '\n' ' ')" ||
  fail "The image's own user cannot list or read /usr/share/doc/adpdf."
[[ "$notices" == "LICENSE-arlington-pdf-model LICENSE-dotnet.txt NOTICE THIRD-PARTY-NOTICES-dotnet.txt " ]] ||
  fail "/usr/share/doc/adpdf holds, readable, $notices"

reported="$(run "$image" --version)"
echo "adpdf --version: $reported"
[[ "$reported" == "$version" || "$reported" == "$version+"* ]] || fail "The image's adpdf reports '$reported'."
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
chmod 0755 "$work"
cp "$document" "$work/document.pdf"
run --user "$(id -u):$(id -g)" --volume "$work:/work" "$image" repair document.pdf -o rebuilt.pdf --mode rebuild
[[ -s "$work/rebuilt.pdf" && -O "$work/rebuilt.pdf" ]] || fail "The repair wrote no rebuilt.pdf of the runner's."
run --volume "$work:/work:ro" "$image" validate rebuilt.pdf

# Grype exits 2 for what --fail-on counts and 1 for any other failure, which fails in either mode: a pull request
# shows that the scan reads the image, even when what it finds is only a warning.
rc=0
docker run --rm --volume "$archive:/image.tar:ro" "$grype_image" docker-archive:/image.tar \
  --only-fixed --fail-on high || rc=$?
if (( rc == 2 )); then
  message="Grype found a high or a critical vulnerability with a fix the image lacks."
  [[ "$scan" == report ]] || fail "$message"
  echo "::warning::$message"
elif (( rc != 0 )); then
  fail "Grype could not scan the image (exit code $rc)."
fi
