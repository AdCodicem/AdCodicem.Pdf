#!/usr/bin/env bash
# Extracts every assembly the packages ship, so that the provenance attestation can name them as subjects next to the
# .nupkg and .snupkg files.
#
# Usage: package-assemblies.sh <packages-dir> <output-dir>
#
# nuget.org adds its repository signature (.signature.p7s) to every .nupkg it accepts, so the copy a user
# restores no longer has the digest that was attested. The entries inside are left byte for byte as packed,
# and NuGet extracts them unchanged into the global packages folder: attesting the assemblies is what makes a
# restored DLL verifiable with
#   gh attestation verify ~/.nuget/packages/adcodicem.pdf/<version>/lib/net11.0/AdCodicem.Pdf.dll \
#     --repo AdCodicem/AdCodicem.Pdf
# Each package is extracted into a directory of its own, so that two packages shipping an assembly of the
# same name never overwrite each other.
#
# A tool's Native AOT package ships no assembly but one native executable, the entry point its DotnetToolSettings.xml
# names for the executable runner, which has no extension on Linux and macOS. It is checked to be there and extracted
# with the rest, so that the package does not read as empty; the workflows attest it under the name the GitHub Release
# attaches it by, the same bytes (release-binaries.sh, #1036). A tool's pointer package ships nothing to run: it only
# names the platform packages.
set -euo pipefail

packages_dir="${1:?packages directory required}"
output_dir="${2:?output directory required}"

shopt -s nullglob
packages=("$packages_dir"/*.nupkg)
(( ${#packages[@]} > 0 )) || { echo "::error::No package in $packages_dir." >&2; exit 1; }

rm -rf "$output_dir"
mkdir -p "$output_dir"
total=0
for package in "${packages[@]}"; do
  name="$(basename "$package" .nupkg)"
  listing="$(unzip -Z1 "$package")"
  mapfile -t entries < <(grep -iE '\.(dll|exe)$' <<<"$listing" || true)
  # A settings file whose command runs an executable: the native entry point sits beside it.
  while read -r settings; do
    entry_point="$(unzip -p "$package" "$settings" |
      grep -oP '<Command\b(?=[^>]*\bRunner="executable")[^>]*\bEntryPoint="\K[^"]+' || true)"
    [[ -n "$entry_point" ]] || continue
    entry="$(dirname "$settings")/$entry_point"
    grep -qxF -- "$entry" <<<"$listing" ||
      { echo "::error::$name names $entry_point as its entry point, which it does not ship." >&2; exit 1; }
    [[ "$entry" =~ \.exe$ ]] || entries+=("$entry")
  done < <(grep -E '^tools/.*/DotnetToolSettings\.xml$' <<<"$listing" || true)
  if (( ${#entries[@]} == 0 )); then
    # Every other package of this repository ships an assembly; one that does not means the pack went wrong.
    pointer="$(unzip -p "$package" 'tools/*/any/DotnetToolSettings.xml' 2>/dev/null || true)"
    if grep -q '<RuntimeIdentifierPackage\b' <<<"$pointer"; then
      echo "$name: a tool's pointer package, nothing to extract."
      continue
    fi
    echo "::error::$name ships no assembly and no executable." >&2
    exit 1
  fi
  unzip -q "$package" "${entries[@]}" -d "$output_dir/$name"
  printf '%s\n' "${entries[@]/#/$name: }"
  total=$(( total + ${#entries[@]} ))
done
echo "Extracted $total assemblies and executables from ${#packages[@]} packages."
