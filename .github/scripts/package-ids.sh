#!/usr/bin/env bash
# Prints the ID of every package the packable projects under src/ make, one per line, sorted.
#
# Usage: package-ids.sh [--portable | --native] [root]
#   (none)       every package: one per packable project, and for a tool packed per platform
#                (ToolPackageRuntimeIdentifiers), one more per runtime identifier, <id>.<rid>
#   --portable   the packages `dotnet pack` makes on any machine: all but the Native AOT ones
#   --native     the Native AOT packages alone, as "<id> <rid> <project>" lines: each is packed by
#                `dotnet pack -r <rid>` on a machine of that system (release-pack.sh --rid), since Native AOT does
#                not compile across systems
#
# Every runtime identifier of a tool but `any` is a Native AOT package: AdCodicem.Pdf.Tool.csproj turns PublishAot on
# for any other, and packs `any`, framework-dependent, beside the pointer package (#1071).
#
# The list is read from MSBuild rather than written down, so that a package added under src/ is packed,
# checked, pushed and linked from the GitHub Release without anyone remembering to add it anywhere.
# release-pack.sh and verify-packages.sh check it against what was actually packed before anything is
# pushed. preview-gate.sh also passes the root of an older commit's tree, to learn what that commit packed.
#
# jq writes CRLF on Windows, where pack-native.yml's win-x64 leg reads this list: the carriage returns are dropped.
#
# Evaluation only, no restore: IsPackable comes from Directory.Build.props, which sets it false, and the
# project that sets it true.
set -euo pipefail

mode=all
case "${1:-}" in
  --portable) mode=portable; shift ;;
  --native) mode=native; shift ;;
  -*) echo "::error::Unknown option $1." >&2; exit 1 ;;
esac

cd "${1:-$(dirname "$0")/../..}"

shopt -s nullglob
projects=(src/*/*.csproj)
(( ${#projects[@]} > 0 )) || { echo "::error::No project under src/." >&2; exit 1; }
for project in "${projects[@]}"; do
  dotnet msbuild "$project" -nologo -getProperty:IsPackable -getProperty:PackageId \
    -getProperty:ToolPackageRuntimeIdentifiers |
    jq -r --arg mode "$mode" --arg project "$project" '
      .Properties | select(.IsPackable == "true") | .PackageId as $id
      | (.ToolPackageRuntimeIdentifiers | split(";") | map(select(length > 0))) as $rids
      | if $mode == "native" then $rids[] | select(. != "any") | "\($id) \(.) \($project)"
        elif $mode == "portable" then $id, ($rids[] | select(. == "any") | "\($id).\(.)")
        else $id, ($rids[] | "\($id).\(.)")
        end'
done | tr -d '\r' | LC_ALL=C sort -u
