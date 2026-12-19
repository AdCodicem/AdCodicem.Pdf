#!/usr/bin/env bash
# Packs adpdf's Native AOT package for one runtime identifier (release-pack.sh --rid), on this machine or, for Linux,
# in a container: each leg of pack-native.yml runs it.
#
# Usage: native-pack.sh <rid> <version> [image]
#   image  a Linux container image to pack in, the repository mounted at /work. On an image of glibc, packages come
#          from dnf and the .NET SDK is the one this runner set up, mounted; an image of musl brings its own SDK and
#          native toolchain (Microsoft's SDK images for Native AOT), and packages come from apk. Its tag names the SDK,
#          of the feature band global.json pins, which Renovate moves patch by patch (renovate.json).
#
# A Native AOT binary needs the C library it was linked against, at the version of the machine that linked it or
# later: linked on AlmaLinux 8, the linux-x64 binary needs glibc 2.28, where linked on ubuntu-latest it would need
# 2.34, which RHEL 8 lacks. The musl binary is linked on Alpine 3.24, musl being another C library; it ran on Alpine
# 3.15 and later when this was set up.
#
# The container runs as root, over a checkout another user owns: SourceLink, which writes the commit into each nuspec
# for preview-gate.sh, reads the repository only once it is declared safe, as git does; and what the pack writes is
# handed back to the checkout's owner, for the steps after it. GITHUB_ACTIONS goes in, so that the build is the
# deterministic one of CI (ContinuousIntegrationBuild, Directory.Build.props).
set -euo pipefail

rid="${1:?runtime identifier required}"
version="${2:?version required}"
image="${3:-}"
root="$(cd "$(dirname "$0")/../.." && pwd)"

if [[ -z "$image" ]]; then
  exec "$root/.github/scripts/release-pack.sh" --rid "$rid" "$version"
fi

# shellcheck disable=SC2016 # expanded in the container
inner='set -eu
if command -v dnf >/dev/null 2>&1; then
  dnf install -y -q clang zlib-devel libicu jq findutils tar >/dev/null
  export DOTNET_ROOT=/opt/dotnet PATH="/opt/dotnet:$PATH"
elif command -v apk >/dev/null 2>&1; then
  apk add -q --no-cache bash jq >/dev/null
else
  echo "::error::The image has neither dnf nor apk." >&2
  exit 1
fi
printf "[safe]\n\tdirectory = /work\n" >> "$HOME/.gitconfig"
status=0
bash .github/scripts/release-pack.sh --rid "$RID" "$VERSION" || status=$?
chown -R "$OWNER" /work/artifacts /work/src
exit "$status"'

dotnet_root="${DOTNET_ROOT:-$(dirname "$(readlink -f "$(command -v dotnet)")")}"
RID="$rid" VERSION="$version" OWNER="$(id -u):$(id -g)" docker run --rm --network host \
  -v "$root:/work" -w /work -v "$dotnet_root:/opt/dotnet:ro" \
  -e RID -e VERSION -e OWNER -e ALLOW_ANY_VERSION -e GITHUB_ACTIONS \
  -e DOTNET_NOLOGO=true -e DOTNET_CLI_TELEMETRY_OPTOUT=true -e DOTNET_SKIP_FIRST_TIME_EXPERIENCE=true \
  -e HTTPS_PROXY -e https_proxy -e NO_PROXY -e no_proxy \
  "$image" sh -c "$inner"
