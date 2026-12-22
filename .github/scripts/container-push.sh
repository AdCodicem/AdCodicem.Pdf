#!/usr/bin/env bash
# Pushes adpdf's container image (#1089) to ghcr.io/adcodicem/adpdf: the archive container-image.sh wrote and
# container-image-check.sh checked, its layers compressed on the way, tagged with its version. A version already pushed is never pushed again,
# whatever a rerun built, so that its tag keeps its digest and its attestation. A stable version also moves <major>.<minor>
# and latest to it, each only when no higher stable version is pushed already, so that re-running an older release
# moves neither back; a preview moves neither. Writes the digest it pushed, which the attestation names, as `digest`
# to $GITHUB_OUTPUT.
#
# Usage: container-push.sh <archive> <version>
# Reads GH_TOKEN, a token allowed to write the package (packages: write), and GITHUB_ACTOR. The login is Docker's, which
# skopeo reads, and so does actions/attest when it pushes the attestation to the registry.
set -euo pipefail

image=ghcr.io/adcodicem/adpdf

archive="${1:?archive required}"
version="${2:?version required}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] ||
  { echo "::error::'$version' is not a version." >&2; exit 1; }
[[ -s "$archive" ]] || { echo "::error::$archive is missing." >&2; exit 1; }
: "${GH_TOKEN:?GH_TOKEN required}" "${GITHUB_ACTOR:?GITHUB_ACTOR required}" "${GITHUB_OUTPUT:?GITHUB_OUTPUT required}"

docker login ghcr.io --username "$GITHUB_ACTOR" --password-stdin <<<"$GH_TOKEN"
# Only an answer that the tag or the package does not exist leads to a push: a registry that failed to answer fails
# the job, rather than have a rerun push its own build over a version.
errors="$(mktemp)"
digestfile="$(mktemp)"
trap 'rm -f "$errors" "$digestfile"' EXIT
if digest="$(skopeo inspect --no-tags --format '{{.Digest}}' "docker://$image:$version" 2>"$errors")"; then
  echo "$image:$version is pushed already, $digest: it stays."
elif ! grep -qiE 'manifest unknown|name unknown|not found|denied' "$errors"; then
  echo "::error::GHCR did not say whether $image:$version exists: $(<"$errors")" >&2
  exit 1
else
  skopeo copy --digestfile "$digestfile" "docker-archive:$archive" "docker://$image:$version"
  digest="$(<"$digestfile")"
  echo "Pushed $image:$version, $digest."
fi
[[ "$digest" =~ ^sha256:[0-9a-f]{64}$ ]] || { echo "::error::'$digest' is not a digest." >&2; exit 1; }

if [[ "$version" =~ ^([0-9]+)\.([0-9]+)\.[0-9]+$ ]]; then
  minor="${BASH_REMATCH[1]}.${BASH_REMATCH[2]}"
  # The stable versions pushed so far, this one among them.
  stable="$(skopeo list-tags "docker://$image" | jq -r '.Tags[]' | { grep -E '^[0-9]+\.[0-9]+\.[0-9]+$' || true; } |
    sort -V)"
  grep -qxF "$version" <<<"$stable" ||
    { echo "::error::The registry does not list $version yet: latest and $minor are left as they are." >&2; exit 1; }
  tags=()
  [[ "$(awk -v prefix="$minor." 'index($0, prefix) == 1' <<<"$stable" | tail -n 1)" != "$version" ]] || tags+=("$minor")
  [[ "$(tail -n 1 <<<"$stable")" != "$version" ]] || tags+=(latest)
  for tag in "${tags[@]}"; do
    skopeo copy --preserve-digests "docker://$image@$digest" "docker://$image:$tag"
    echo "Moved $image:$tag to $version."
  done
fi
echo "digest=$digest" >> "$GITHUB_OUTPUT"
