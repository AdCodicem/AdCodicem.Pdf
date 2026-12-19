#!/usr/bin/env bash
# Checks adpdf's Native AOT binary of one platform, as native-pack.sh published it, on a machine of its system: the
# binary starts, reads the contract as written, and over every committed document answers as the dotnet tool does
# (compare-tool.sh). ci.yml's legs of pack-native.yml run it, then keep the binary it copies to artifacts/adpdf; the
# legs of a preview or a release, whose binary ships, check that it starts and reads the contract, in a minute.
#
# Usage: native-check.sh [--start-only] <rid> [image]
#   --start-only  the start and the contract, not the comparison
#   image  the image the binary was linked in (native-pack.sh). A glibc binary starts there, on the oldest C library it
#          needs, and is compared on this runner, whose glibc is later; a musl binary is compared there, the dotnet
#          tool built and run by the image's SDK, since the runner's C library is not musl.
#
# validate exits 0 only on a document read as written: the musl binary once read every document as nested too deep,
# its main thread's stack misread, and a check of its exit code alone let it through (#1075).
set -euo pipefail

start_only=false
[[ "${1:-}" == --start-only ]] && { start_only=true; shift; }
rid="${1:?runtime identifier required}"
image="${2:-}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$root"

[[ "$rid" =~ ^[a-z0-9.-]+$ ]] || { echo "::error::'$rid' is not a runtime identifier." >&2; exit 1; }
name=adpdf
[[ "$rid" == win-* ]] && name=adpdf.exe
rm -rf artifacts/adpdf
mkdir -p artifacts/adpdf
cp src/AdCodicem.Pdf.Tool/bin/Release/net11.0/"$rid"/publish/* artifacts/adpdf/
ls -l artifacts/adpdf

binary="artifacts/adpdf/$name"
contract=tests/corpus/documents/contract/chromium-contract-fr.pdf
tool=src/AdCodicem.Pdf.Tool/AdCodicem.Pdf.Tool.csproj
dll=src/AdCodicem.Pdf.Tool/bin/Release/net11.0/adpdf.dll
start="$binary --version && $binary validate $contract"

if [[ "$rid" == linux-musl-* ]]; then
  [[ -n "$image" ]] || { echo "::error::A musl binary is checked in the image it was linked in." >&2; exit 1; }
  # shellcheck disable=SC2016 # expanded in the container
  inner='set -eu
apk add -q --no-cache bash >/dev/null
status=0
{ sh -c "$START" && { [ "$START_ONLY" = true ] || { dotnet build "$TOOL" -c Release -nologo -v quiet &&
  bash .github/scripts/compare-tool.sh "$BINARY" "$DLL"; }; }; } || status=$?
chown -R "$OWNER" /work/artifacts /work/src
exit "$status"'
  START="$start" START_ONLY="$start_only" TOOL="$tool" BINARY="$binary" DLL="$dll" OWNER="$(id -u):$(id -g)" docker run --rm --network host \
    -v "$root:/work" -w /work \
    -e START -e START_ONLY -e TOOL -e BINARY -e DLL -e OWNER -e GITHUB_ACTIONS \
    -e DOTNET_NOLOGO=true -e DOTNET_CLI_TELEMETRY_OPTOUT=true -e DOTNET_SKIP_FIRST_TIME_EXPERIENCE=true \
    -e HTTPS_PROXY -e https_proxy -e NO_PROXY -e no_proxy \
    "$image" sh -c "$inner"
  exit 0
fi

if [[ -n "$image" ]]; then
  docker run --rm -v "$root:/work" -w /work "$image" sh -c "$start"
else
  sh -c "$start"
fi
[[ "$start_only" == false ]] || exit 0
dotnet build "$tool" -c Release -nologo -v quiet
.github/scripts/compare-tool.sh "$binary" "$dll"
