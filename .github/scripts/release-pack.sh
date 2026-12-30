#!/usr/bin/env bash
# Packs every package at the version it is given, and checks that the packages are the ones package-ids.sh
# lists, at that version, with their symbols.
#
# Usage: release-pack.sh <version> <release-type> [last-version]
#          the portable packages (package-ids.sh --portable): every packable project under src/, and a tool's
#          pointer package and framework-dependent `any` package, on any machine
#        release-pack.sh --rid <rid> <version>
#          the Native AOT package of a tool for that runtime identifier (package-ids.sh --native), on a machine of
#          its system: Native AOT does not compile across systems, so preview.yml and release.yml run it on a
#          runner of each
#   version       what next-version.mjs computed: the stable version in release.yml, which semantic-release
#                 then refuses to publish under any other, or <next>-preview.<height> in preview.yml
#   release-type  major, minor or patch, as the commit analyzer answered (patch when it answered nothing);
#                 or repair, for preview.yml completing a version nuget.org already partly has, which was
#                 held to its baseline when it was first packed
#   last-version  the last stable release, the API baseline of a patch, and of a minor from 1.0 on
#   ALLOW_ANY_VERSION=true  takes any version, as verify-packages.sh does: ci.yml, which publishes nothing, packs at
#                 the version of a plain build, 0.1.0-alpha, held to the baseline the next release would be (#42)
#
# Only the packable projects are restored, built and packed, through the solution filter: no test,
# benchmark, sample or tool project, and none of their packages, in the job whose output is published.
#
# The version goes in as -p:Version, which overrides VersionPrefix and VersionSuffix alike. A build given
# no version is 0.1.0-alpha (Directory.Build.props), so an empty or lost version would not fail the pack: it
# would pack the wrong number. The packed file names and every nuspec are checked against it instead.
set -euo pipefail

rid=""
if [[ "${1:-}" == --rid ]]; then
  rid="${2:?runtime identifier required}"
  shift 2
fi
version="${1:?version required}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-preview\.[0-9]+)?$ || "${ALLOW_ANY_VERSION:-false}" == true ]] ||
  { echo "::error::'$version' is neither X.Y.Z nor X.Y.Z-preview.N." >&2; exit 1; }
if [[ -z "$rid" ]]; then
  release_type="${2:?release type required}"
  last_version="${3:-}"
  [[ "$release_type" =~ ^(major|minor|patch|repair)$ ]] ||
    { echo "::error::'$release_type' is not major, minor, patch or repair." >&2; exit 1; }
fi

root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"
# Every package links to its release notes: the GitHub Release of a stable version, tagged v<version> by
# release.yml, or the prerelease of a preview, tagged preview/<version> by preview.yml. Both are published after
# the push, so the link answers once the run that packed it is green.
if [[ "$version" == *-preview.* ]]; then tag="preview/$version"; else tag="v$version"; fi
notes="-p:PackageReleaseNotes=https://github.com/AdCodicem/AdCodicem.Pdf/releases/tag/$tag"

# A Native AOT package: the tool's project, for one runtime identifier it lists, on this machine. A tool has no API to
# validate against a baseline; and the SDK, not this script, refuses a system other than the machine's.
if [[ -n "$rid" ]]; then
  native="$("$root/.github/scripts/package-ids.sh" --native | awk -v rid="$rid" '$2 == rid')"
  [[ -n "$native" && "$(wc -l <<<"$native")" -eq 1 ]] ||
    { echo "::error::No tool under src/ lists $rid among its Native AOT runtime identifiers (package-ids.sh --native)." >&2; exit 1; }
  read -r id _ project <<<"$native"
  rm -rf artifacts/packages
  echo "Packing $id.$rid $version."
  dotnet pack "$project" --configuration Release --runtime "$rid" --output artifacts/packages "-p:Version=$version" "$notes"
  # The package alone, under its name and version. Its contents are checked by verify-packages.sh where the set meets,
  # on Linux: Windows and macOS lack the tools it reads packages with (unzip -Z1, grep -P).
  packed=(artifacts/packages/*)
  [[ ${#packed[@]} -eq 1 && "${packed[0]}" == "artifacts/packages/$id.$rid.$version.nupkg" ]] ||
    { echo "::error::Expected $id.$rid.$version.nupkg alone, packed: ${packed[*]}." >&2; exit 1; }
  echo "Packed $id.$rid.$version.nupkg."
  exit 0
fi

args=(src/AdCodicem.Pdf.Packages.slnf --configuration Release --output artifacts/packages "-p:Version=$version" "$notes")
feed="${NUGET_FLAT_CONTAINER:-https://api.nuget.org/v3-flatcontainer}"

# The Native AOT packages are packed on runners of their own systems (--rid): the set is completed, and checked
# whole, where the jobs' packages meet.
ids="$("$root/.github/scripts/package-ids.sh" --portable)"
[[ -n "$ids" ]] || { echo "::error::No packable project under src/." >&2; exit 1; }

# Package validation compares each package's API with a published baseline. That holds a patch, and a minor
# from 1.0 on, to the last release; a major says in its number that it breaks, and below 1.0 so does a minor
# (ADR 48), so neither is held to it. A repair completes a version that was held to its baseline when it was
# first packed.
if [[ "$release_type" == repair ]]; then
  echo "Completing $version, partly published already: no API baseline."
elif [[ -z "$last_version" ]]; then
  echo "No previous release: no API baseline."
elif [[ "$release_type" == major ]]; then
  echo "Major release: no API baseline (it breaks on purpose)."
elif [[ "$last_version" == 0.* && "$release_type" == minor ]]; then
  echo "Minor below 1.0: no API baseline (a minor is where 0.x breaks)."
else
  # Only a published package can serve as a baseline, and each only for itself: v0.1.0 is a tag with no
  # package behind it, and a package added since the last release has nothing to compare with. Restoring a
  # baseline nuget.org lacks fails the pack (NU1101), so each package is looked up, and the projects
  # nuget.org lacks at that version are packed without one, through the hook in Directory.Build.props. A
  # lookup that fails stops the pack rather than switching the check off.
  validated=() without=()
  index="$(mktemp)"
  trap 'rm -f "$index"' EXIT
  for project in src/*/*.csproj; do
    properties="$(dotnet msbuild "$project" -nologo \
      -getProperty:IsPackable -getProperty:PackageId -getProperty:MSBuildProjectName)"
    [[ "$(jq -r .Properties.IsPackable <<<"$properties")" == true ]] || continue
    id="$(jq -r .Properties.PackageId <<<"$properties")"
    code="$(curl --silent --show-error --location --retry 3 --output "$index" --write-out '%{http_code}' \
      "$feed/${id,,}/index.json")" || code=000
    if [[ "$code" == 200 ]] && jq -e --arg v "${last_version,,}" '.versions | index($v) != null' "$index" >/dev/null; then
      validated+=("$id")
    elif [[ "$code" == 200 || "$code" == 404 ]]; then
      echo "$id $last_version is not on nuget.org: packing it without a baseline."
      without+=("$(jq -r .Properties.MSBuildProjectName <<<"$properties")")
    else
      echo "::error::nuget.org answered HTTP $code for $id: cannot tell whether $last_version is a baseline." >&2
      exit 1
    fi
  done
  if (( ${#validated[@]} == 0 )); then
    echo "$last_version was never published to nuget.org: no API baseline."
  else
    echo "Validating the API of ${validated[*]} against $last_version."
    args+=("-p:ReleaseBaselineVersion=$last_version")
    (( ${#without[@]} == 0 )) || args+=("-p:ProjectsWithoutBaseline=${without[*]}")
    # A plain build's 0.1.0 is lower than any release, which the validation refuses of an assembly (CP0003).
    [[ "${ALLOW_ANY_VERSION:-false}" != true ]] || args+=("-p:AssemblyVersion=$last_version.0")
  fi
fi

rm -rf artifacts/packages
echo "Packing $version ($release_type)."
dotnet pack "${args[@]}"

elsewhere="$("$root/.github/scripts/package-ids.sh" --native | awk '{ print $1 "." $2 }')"
PACKED_ELSEWHERE="$elsewhere" "$root/.github/scripts/verify-packages.sh" artifacts/packages "$version" "$ids"
