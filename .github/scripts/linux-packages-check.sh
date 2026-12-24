#!/usr/bin/env bash
# Checks adpdf's .deb and .rpm packages (linux-packages.sh): what each holds, five files and no script, then each as a
# user gets it, installed by its system's
# package manager, which resolves what it depends on, on the oldest and the newest line of the distributions it names,
# then run and removed. The run shows the dependencies are enough: the executable starts, and a repair that rewrites a
# PDF loads OpenSSL's libssl, which only writing does. The installed executable is compared with the release's, byte for
# byte, and the notices are looked for where the packages put them.
#
# Usage: linux-packages-check.sh <packages-dir> <release-dir> <version>
#   <packages-dir>  linux-packages.sh's output
#   <release-dir>   release-binaries.sh's output, which holds the executable the packages were built from
#
# The images are pinned by digest, which Renovate updates (renovate.json); a person moves a line. Debian 12 and 13 name
# OpenSSL's library differently (libssl3, libssl3t64), and AlmaLinux 8 has the oldest glibc the packages accept (2.28)
# and OpenSSL 1.1. Fedora comes from Docker Hub: quay.io rebuilds its image every day and drops the digest it replaces,
# so that a pin holds a day at most there (#1190).
set -euo pipefail

images=(
  "deb docker.io/library/debian:12@sha256:b67460dbc208490b4a9bc304fbf64bdbba683ac535343686e2fe5639eeffd9e6"
  "deb docker.io/library/debian:13@sha256:db311a288aef4e4e0a3c2c1de9a948150774c7a16ac449fc117c899faff8902c"
  "rpm quay.io/almalinuxorg/almalinux:8@sha256:e85b75cd6ce05cd1e7616d4b2590077e0acc395e7ee73a9f887b17d1591b6ef3"
  "rpm docker.io/library/fedora:45@sha256:a7d72ba2745b100a3351087472e5ee7b2450af7cf331e7673007e3817612839c"
)

packages="${1:?packages directory required}"
release="${2:?release directory required}"
version="${3:?version required}"
root="$(cd "$(dirname "$0")/../.." && pwd)"

[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] ||
  { echo "::error::'$version' is not a version." >&2; exit 1; }
packages="$(cd "$packages" && pwd)"
release="$(cd "$release" && pwd)"
executable="$release/adpdf-$version-linux-x64"
[[ -s "$executable" ]] || { echo "::error::$executable is missing." >&2; exit 1; }
document="$root/tests/corpus/documents/contract/chromium-contract-fr.pdf"

# Run in the container, as root: install, run, compare, remove. $1 is deb or rpm.
# shellcheck disable=SC2016 # expanded in the container
inner='
set -eu
package="/packages/adpdf-$VERSION-linux-x64.$1"
# What the package holds and runs: the five files linux-packages.sh staged, each with its mode and owner, and no
# script or trigger, so that installing it runs nothing but the package manager. Directories are left out.
expected="-rwxr-xr-x root/root /usr/bin/adpdf
-rw-r--r-- root/root /usr/share/doc/adpdf/LICENSE-arlington-pdf-model
-rw-r--r-- root/root /usr/share/doc/adpdf/LICENSE-dotnet.txt
-rw-r--r-- root/root /usr/share/doc/adpdf/NOTICE
-rw-r--r-- root/root /usr/share/doc/adpdf/THIRD-PARTY-NOTICES-dotnet.txt"
case "$1" in
  deb)
    files="$(dpkg-deb --fsys-tarfile "$package" | tar -tv | grep -v "^d" |
      awk "{ sub(/^\.\//, \"/\", \$6); print \$1, \$2, \$6 }" | LC_ALL=C sort -k 3)"
    scripts="$(dpkg-deb --ctrl-tarfile "$package" | tar -t | grep -vxE "\./|\./control|\./md5sums" || true)" ;;
  rpm)
    files="$(rpm -qp --qf "[%{FILEMODES:perms} %{FILEUSERNAME}/%{FILEGROUPNAME} %{FILENAMES}\n]" "$package" |
      grep -v "^d" | LC_ALL=C sort -k 3)"
    scripts="$(rpm -qp --scripts --triggers --filetriggers "$package")" ;;
esac
[ "$files" = "$expected" ] || { printf "The package holds:\n%s\n" "$files" >&2; exit 1; }
[ -z "$scripts" ] || { printf "The package runs scripts:\n%s\n" "$scripts" >&2; exit 1; }
case "$1" in
  deb)
    export DEBIAN_FRONTEND=noninteractive
    apt-get update -qq
    apt-get install -y -qq --no-install-recommends "$package" >/dev/null ;;
  rpm)
    dnf install -y -q "$package" >/dev/null ;;
esac
# Resolved: Fedora has one directory for /usr/bin and /usr/sbin, and its image looks in /usr/sbin first.
found="$(command -v adpdf || true)"
[ "$(readlink -f "$found")" = /usr/bin/adpdf ] || { echo "adpdf is ${found:-not found}, not /usr/bin/adpdf." >&2; exit 1; }
[ "$(sha256sum < /usr/bin/adpdf)" = "$(sha256sum < /release/executable)" ] ||
  { echo "/usr/bin/adpdf is not the release'"'"'s executable." >&2; exit 1; }
found="$(adpdf --version)"
case "$found" in
  "$VERSION" | "$VERSION+"*) echo "adpdf --version: $found" ;;
  *) echo "adpdf --version printed $found, not $VERSION." >&2; exit 1 ;;
esac
adpdf repair /check/document.pdf -o /tmp/rebuilt.pdf --mode rebuild
adpdf validate /tmp/rebuilt.pdf
for notice in NOTICE LICENSE-arlington-pdf-model LICENSE-dotnet.txt THIRD-PARTY-NOTICES-dotnet.txt; do
  [ -s "/usr/share/doc/adpdf/$notice" ] || { echo "No /usr/share/doc/adpdf/$notice." >&2; exit 1; }
done
case "$1" in
  deb) apt-get remove -y -qq adpdf >/dev/null ;;
  rpm) dnf remove -y -q adpdf >/dev/null ;;
esac
[ ! -e /usr/bin/adpdf ] || { echo "Removing the package left /usr/bin/adpdf." >&2; exit 1; }
'

for line in "${images[@]}"; do
  read -r format image <<<"$line"
  package="$packages/adpdf-$version-linux-x64.$format"
  [[ -s "$package" ]] || { echo "::error::$package is missing." >&2; exit 1; }
  echo "::group::$format on ${image%@*}"
  docker run --rm --env "VERSION=$version" \
    --volume "$packages:/packages:ro" --volume "$executable:/release/executable:ro" \
    --volume "$document:/check/document.pdf:ro" \
    "$image" sh -c "$inner" sh "$format" ||
    { echo "::endgroup::"; echo "::error::adpdf-$version-linux-x64.$format failed on ${image%@*}." >&2; exit 1; }
  echo "::endgroup::"
done
