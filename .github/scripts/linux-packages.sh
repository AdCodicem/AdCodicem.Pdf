#!/usr/bin/env bash
# Builds adpdf's .deb and .rpm packages (#1089) with nFPM, from the linux-x64 executable and the notices
# release-binaries.sh copied out of the packages; packaging/linux/nfpm.yaml says what goes where and what each package
# depends on. They are named as the executables are, adpdf-<version>-linux-x64.deb and .rpm, and hold the executable
# byte for byte, which linux-packages-check.sh confirms once each is installed.
#
# Usage: linux-packages.sh <release-dir> <version> <epoch> <output-dir>
#   <release-dir>  release-binaries.sh's output: adpdf-<version>-linux-x64 and the four notices
#   <epoch>        the packed commit's time, in seconds since 1970, which every file and each package carry, so that
#                  two builds of a version are the same bytes
#
# nFPM runs in its image, pinned by digest, which Renovate updates (renovate.json): without network, given only the
# files it packs, read-only, and the directory it writes.
set -euo pipefail

nfpm_image=ghcr.io/goreleaser/nfpm:v2.49.2@sha256:e99e1949b642d2062086ad5d26e83259ff063ee5e05d7dfec2d031af6d3e9c61

release="${1:?release directory required}"
version="${2:?version required}"
epoch="${3:?commit time required}"
output="${4:?output directory required}"
root="$(cd "$(dirname "$0")/../.." && pwd)"

# Each value lands in a file name or in nFPM's environment.
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] ||
  { echo "::error::'$version' is not a version." >&2; exit 1; }
[[ "$epoch" =~ ^[0-9]{1,12}$ ]] || { echo "::error::'$epoch' is not a time in seconds." >&2; exit 1; }

executable="$release/adpdf-$version-linux-x64"
[[ -s "$executable" ]] || { echo "::error::$executable is missing: the packages hold it." >&2; exit 1; }
stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
cp "$executable" "$stage/adpdf"
for notice in NOTICE LICENSE-arlington-pdf-model LICENSE-dotnet.txt THIRD-PARTY-NOTICES-dotnet.txt; do
  [[ -s "$release/$notice" ]] || { echo "::error::$release/$notice is missing: the packages hold it." >&2; exit 1; }
  cp "$release/$notice" "$stage/$notice"
done
cp "$root/packaging/linux/nfpm.yaml" "$stage/nfpm.yaml"
chmod -R a+rX "$stage"

mkdir -p "$output"
output="$(cd "$output" && pwd)"
for format in deb rpm; do
  docker run --rm --network none --user "$(id -u):$(id -g)" \
    --env "ADPDF_VERSION=$version" --env "SOURCE_DATE_EPOCH=$epoch" \
    --volume "$stage:/stage:ro" --volume "$output:/out" --workdir /stage \
    "$nfpm_image" package --config nfpm.yaml --packager "$format" --target "/out/adpdf-$version-linux-x64.$format"
  [[ -s "$output/adpdf-$version-linux-x64.$format" ]] ||
    { echo "::error::nFPM wrote no adpdf-$version-linux-x64.$format." >&2; exit 1; }
  echo "$output/adpdf-$version-linux-x64.$format"
done
