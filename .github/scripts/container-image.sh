#!/usr/bin/env bash
# Builds adpdf's container image (#1089) with packaging/container/Dockerfile, from the linux-musl-x64 executable and the
# notices release-binaries.sh copied out of the packages, and saves it as a Docker archive: container-image-check.sh
# runs and scans that archive, and the push copies its configuration and layers to ghcr.io/adcodicem/adpdf, the layers
# compressed on the way, under the digest the attestation names.
#
# Usage: container-image.sh <release-dir> <version> <revision> <epoch> <archive>
#   <release-dir>  release-binaries.sh's output: adpdf-<version>-linux-musl-x64 and the four notices
#   <revision>     the packed commit, which the image's labels name
#   <epoch>        the packed commit's time, in seconds since 1970: the image's creation time
#   <archive>      the file to write
#
# Docker builds it from the staged files alone, with the network, for Alpine's packages.
set -euo pipefail

release="${1:?release directory required}"
version="${2:?version required}"
revision="${3:?revision required}"
epoch="${4:?commit time required}"
archive="${5:?archive required}"
root="$(cd "$(dirname "$0")/../.." && pwd)"

# Each value lands in a tag, a label or a build argument.
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] ||
  { echo "::error::'$version' is not a version." >&2; exit 1; }
[[ "$revision" =~ ^[0-9a-f]{40}$ ]] || { echo "::error::'$revision' is not a commit." >&2; exit 1; }
[[ "$epoch" =~ ^[0-9]{1,12}$ ]] || { echo "::error::'$epoch' is not a time in seconds." >&2; exit 1; }

executable="$release/adpdf-$version-linux-musl-x64"
[[ -s "$executable" ]] || { echo "::error::$executable is missing: the image holds it." >&2; exit 1; }
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
cp "$executable" "$stage/adpdf"
for notice in NOTICE LICENSE-arlington-pdf-model LICENSE-dotnet.txt THIRD-PARTY-NOTICES-dotnet.txt; do
  [[ -s "$release/$notice" ]] || { echo "::error::$release/$notice is missing: the image holds it." >&2; exit 1; }
  cp "$release/$notice" "$stage/$notice"
done
cp "$root/packaging/container/Dockerfile" "$stage/Dockerfile"

created="$(date -u -d "@$epoch" +%Y-%m-%dT%H:%M:%SZ)"
docker build --pull --build-arg "SOURCE_DATE_EPOCH=$epoch" \
  --label "org.opencontainers.image.version=$version" \
  --label "org.opencontainers.image.revision=$revision" \
  --label "org.opencontainers.image.created=$created" \
  --tag "adpdf:$version" "$stage"
mkdir -p "$(dirname "$archive")"
docker save --output "$archive" "adpdf:$version"
[[ -s "$archive" ]] || { echo "::error::Docker wrote no $archive." >&2; exit 1; }
echo "$archive"
