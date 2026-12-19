#!/usr/bin/env bash
# Copies adpdf's Native AOT executables out of its packages, under the names the GitHub Release attaches them by
# (#1036): <command>-<version>-<rid>, with .exe on Windows. Byte for byte the files the packages hold, so that a
# downloaded binary and an installed tool verify against the same provenance attestation.
#
# Their notices go beside them, as each package holds them beside its binary (AdCodicem.Pdf.Tool.csproj): this
# project's NOTICE, the Arlington model's license, and the license and third-party notices of the .NET runtime each
# binary compiles in. One copy serves every platform: the run stops if the platforms' differ, but for line endings.
#
# Usage: release-binaries.sh <packages-dir> <version> <output-dir>
#
# The packages say which binaries there are, not MSBuild: the job that attests and publishes has the scripts and the
# packages, not the projects. A tool's pointer package names its platform packages (tools/any/any/
# DotnetToolSettings.xml); each but `any` is a Native AOT package, whose own settings name the executable it runs.
# A platform package missing from the set fails the run: a release would otherwise go out without the binary of a
# platform its notes name. What the settings name is checked for shape before it becomes a path.
set -euo pipefail

packages="${1:?packages directory required}"
version="${2:?version required}"
output="${3:?output directory required}"

# What each Native AOT package holds -> the name it is attached under.
declare -A notices=(
  [NOTICE]=NOTICE
  [licenses/arlington-pdf-model/LICENSE]=LICENSE-arlington-pdf-model
  [licenses/dotnet/LICENSE.TXT]=LICENSE-dotnet.txt
  [licenses/dotnet/THIRD-PARTY-NOTICES.TXT]=THIRD-PARTY-NOTICES-dotnet.txt
)

mkdir -p "$output"
scratch="$(mktemp)"
trap 'rm -f "$scratch"' EXIT
shopt -s nullglob
count=0
for pointer in "$packages"/*."$version".nupkg; do
  settings="$(unzip -p "$pointer" 'tools/any/any/DotnetToolSettings.xml' 2>/dev/null || true)"
  grep -q '<RuntimeIdentifierPackage\b' <<<"$settings" || continue
  command="$(grep -oP '<Command\b[^>]*\bName="\K[^"]+' <<<"$settings" | head -n 1 || true)"
  [[ "$command" =~ ^[A-Za-z0-9._-]+$ ]] ||
    { echo "::error::$(basename "$pointer") names no command of a usable name ('$command')." >&2; exit 1; }
  while read -r element; do
    rid="$(grep -oP '\bRuntimeIdentifier="\K[^"]+' <<<"$element" || true)"
    id="$(grep -oP '\bId="\K[^"]+' <<<"$element" || true)"
    [[ "$rid" == any ]] && continue
    [[ "$rid" =~ ^[a-z0-9.-]+$ && "$id" =~ ^[A-Za-z0-9.-]+$ ]] ||
      { echo "::error::$(basename "$pointer") names a platform package of an unusable shape ('$id', '$rid')." >&2; exit 1; }
    package="$packages/$id.$version.nupkg"
    [[ -f "$package" ]] || { echo "::error::$(basename "$pointer") names $id, which is not in the set." >&2; exit 1; }
    entry="$(unzip -p "$package" "tools/any/$rid/DotnetToolSettings.xml" |
      grep -oP '<Command\b(?=[^>]*\bRunner="executable")[^>]*\bEntryPoint="\K[^"]+' | head -n 1 || true)"
    [[ "$entry" =~ ^[A-Za-z0-9._-]+$ ]] ||
      { echo "::error::$id names no executable of a usable name ('$entry')." >&2; exit 1; }
    extension=""
    [[ "$entry" == *.exe ]] && extension=.exe
    target="$output/$command-$version-$rid$extension"
    unzip -p "$package" "tools/any/$rid/$entry" > "$target"
    [[ -s "$target" ]] || { echo "::error::$id holds no tools/any/$rid/$entry." >&2; exit 1; }
    echo "$target"
    for notice in "${!notices[@]}"; do
      unzip -p "$package" "$notice" > "$scratch" 2>/dev/null || true
      [[ -s "$scratch" ]] || { echo "::error::$id holds no $notice." >&2; exit 1; }
      copy="$output/${notices[$notice]}"
      if [[ -f "$copy" ]]; then
        cmp -s <(tr -d '\r' < "$scratch") <(tr -d '\r' < "$copy") ||
          { echo "::error::$id's $notice differs from another platform's: attach the notices per platform." >&2; exit 1; }
      else
        cat "$scratch" > "$copy"
        echo "$copy"
      fi
    done
    count=$((count + 1))
  done < <(grep -oP '<RuntimeIdentifierPackage\b[^>]*>' <<<"$settings")
done
(( count > 0 )) || { echo "::error::No tool package at $version names a Native AOT platform package." >&2; exit 1; }
