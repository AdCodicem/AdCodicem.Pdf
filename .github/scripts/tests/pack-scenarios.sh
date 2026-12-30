#!/usr/bin/env bash
# Holds release-pack.sh to its API baselines (#42), over a synthetic repository of two packages, a fake flat container and
# a local package source: each package is held to its own last release, one added since is packed without a baseline, and
# a lookup nuget.org does not answer stops the pack. The hook of the real Directory.Build.props is what is packed with.
#
# Usage: pack-scenarios.sh        (needs dotnet, python3, jq, unzip; ci.yml's release scripts job runs it)
set -uo pipefail
scripts="$(cd "$(dirname "$0")/.." && pwd)"
S="$(mktemp -d)"
port="${FAKE_FLAT_PORT:-8768}"
R="$S/repository"; F="$S/feed"
export NUGET_PACKAGES="$S/cache" NUGET_FLAT_CONTAINER="http://127.0.0.1:$port" DOTNET_CLI_TELEMETRY_OPTOUT=1
server=""
trap '[[ -z "$server" ]] || kill "$server" 2>/dev/null; rm -rf "$S"' EXIT

mkdir -p "$R/src/Core" "$R/src/Satellite" "$R/.github/scripts" "$R/assets" "$F" "$S/source"
cp "$scripts"/{release-pack.sh,package-ids.sh,verify-packages.sh} "$R/.github/scripts/"
cp "$scripts/../../Directory.Build.props" "$scripts/../../global.json" "$R/"
cp "$scripts/../../assets/icon.png" "$R/assets/"
echo "# Test" >"$R/README.md"
echo '<Project />' >"$R/Directory.Packages.props"
echo "<configuration><packageSources><clear /><add key=\"local\" value=\"$S/source\" /></packageSources></configuration>" >"$R/nuget.config"
printf '{"solution":{"path":"../x.slnx","projects":["src/Core/Core.csproj","src/Satellite/Satellite.csproj"]}}\n' >"$R/src/AdCodicem.Pdf.Packages.slnf"
printf '<Solution>\n  <Project Path="src/Core/Core.csproj" />\n  <Project Path="src/Satellite/Satellite.csproj" />\n</Solution>\n' >"$R/x.slnx"
for name in Core Satellite; do
  cat >"$R/src/$name/$name.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><IsPackable>true</IsPackable><PackageId>AdCodicem.Test.$name</PackageId><Description>Test</Description></PropertyGroup></Project>
EOF
  echo "namespace $name; public class A { public int Kept { get; set; } }" >"$R/src/$name/A.cs"
done
cd "$R" || exit 1

python3 -m http.server "$port" --bind 127.0.0.1 --directory "$F" >/dev/null 2>&1 & server=$!
until curl --silent --output /dev/null "http://127.0.0.1:$port/"; do sleep 0.2; done
listed() { # listed <package> <version>...
  local id="adcodicem.test.${1,,}"; shift
  mkdir -p "$F/$id"
  jq -n '{versions: $ARGS.positional}' --args "$@" >"$F/$id/index.json"
}

pass=0 fail=0
run() { # run <name> <expect-exit> <expect-grep> <version> <type> [last]
  local name="$1" want="$2" pattern="$3" out code=0; shift 3
  out="$(.github/scripts/release-pack.sh "$@" 2>&1)" || code=$?
  if (( (code == 0) == (want == 0) )) && grep -qE -- "$pattern" <<<"$out"; then
    pass=$((pass + 1)); echo "ok    $name"
  else
    fail=$((fail + 1)); echo "FAIL  $name (exit $code, expected $want and /$pattern/)"; tail -n 20 <<<"$out"
  fi
}

run "a first release has no baseline" 0 "No previous release: no API baseline" 1.0.0 patch
cp artifacts/packages/AdCodicem.Test.Core.1.0.0.nupkg "$S/source/"
listed Core 1.0.0

# The satellite came after 1.0.0: nuget.org knows nothing of it, or, later, has it at another version alone.
run "a package the last release lacks is packed without a baseline" 0 "Satellite 1\.0\.0 is not on nuget\.org.*without a baseline" 1.0.1 patch 1.0.0
run "and the others are held to theirs" 0 "Validating the API of AdCodicem\.Test\.Core against 1\.0\.0" 1.1.0 minor 1.0.0
listed Satellite 1.1.0-preview.3
run "a preview of a package is no baseline" 0 "Satellite 1\.0\.0 is not on nuget\.org" 1.0.1 patch 1.0.0
run "a version of no release is refused where one is published" 1 "neither X\.Y\.Z" 0.1.0-alpha patch 1.0.0
export ALLOW_ANY_VERSION=true
run "a plain build is held to the same baselines" 0 "Validating the API of AdCodicem\.Test\.Core against 1\.0\.0" 0.1.0-alpha minor 1.0.0
unset ALLOW_ANY_VERSION

echo "namespace Satellite; public class A { }" >src/Satellite/A.cs
run "a package without a baseline may change its API" 0 "without a baseline" 1.0.1 patch 1.0.0
echo "namespace Core; public class A { }" >src/Core/A.cs
run "a public member removed from a package that has one fails the pack" 1 "CP0002.*Kept" 1.0.1 patch 1.0.0
run "but not that of a major release" 0 "Major release: no API baseline" 2.0.0 major 1.0.0
run "nor of a minor below 1.0" 0 "Minor below 1\.0: no API baseline" 0.2.0 minor 0.1.0

kill "$server"; wait "$server" 2>/dev/null; server=""
run "a feed that does not answer stops the pack" 1 "cannot tell whether 1\.0\.0 is a baseline" 1.0.1 patch 1.0.0

echo "$pass passed, $fail failed"
(( fail == 0 ))
