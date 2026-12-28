#!/usr/bin/env bash
# Holds preview-notes.mjs to what docs/releasing.md says of it, over a synthetic history: the notes of a preview
# start at the nearest earlier release, preview or stable, and group the commits under .releaserc.json's sections;
# a rerun ignores its own tag; notes past GitHub's limit are cut and say where the rest is. And next-version.mjs,
# like preview-gate.sh (gate-scenarios.sh), never takes a preview tag for the last stable release. And
# preview-notes-assets.sh to the packages and executables it lists, over the package IDs this repository makes.
#
# Usage: notes-scenarios.sh        (needs node, git, the root's `npm ci`, and dotnet and jq for package-ids.sh; ci.yml's
#                                   release scripts job runs it)
set -uo pipefail
scripts="$(cd "$(dirname "$0")/.." && pwd)"
top="$(cd "$scripts/../.." && pwd)"
[[ -d "$top/node_modules/semantic-release" ]] || { echo "Run npm ci at the root of the repository first." >&2; exit 1; }
S="$(mktemp -d)"
trap 'rm -rf "$S"' EXIT
R="$S/repository"
mkdir -p "$R/.github/scripts"
cd "$R" || exit 1
git init -q -b main; git config user.email a@b; git config user.name a
# Lightweight, unsigned tags and commits, as the workflows make them, whatever the global configuration says.
git config tag.gpgSign false; git config tag.forceSignAnnotated false; git config commit.gpgSign false
git remote add origin https://github.com/AdCodicem/AdCodicem.Pdf.git
cp "$scripts"/{preview-notes.mjs,next-version.mjs} .github/scripts/
cp "$top"/{.releaserc.json,package.json} .
# The tooling the root's npm ci installed, which the scripts resolve from the repository they sit in.
ln -s "$top/node_modules" node_modules || exit 1
echo node_modules > .gitignore
git add -A; git commit -qm "chore: initial"; git tag v0.1.0
c() { echo "$1" >> log.txt; git add -A; git commit -qm "$1"; git rev-parse HEAD; }
C1=$(c "feat: one")
C2=$(c "fix: two")
C3=$(c "ci: three")
C4=$(c "fix: four")

pass=0 fail=0
# run <name> <expect-exit> <pattern|-> [!<absent pattern>] -- <command...>: stdout and stderr together.
run() {
  local name="$1" want="$2" grep_for="$3"; shift 3
  local absent=""
  [[ "$1" == !* ]] && { absent="${1#!}"; shift; }
  [[ "$1" == -- ]] && shift
  local out code
  out="$("$@" 2>&1)"; code=$?
  if [[ "$code" == "$want" ]] && { [[ "$grep_for" == - ]] || grep -qE -- "$grep_for" <<<"$out"; } &&
    { [[ -z "$absent" ]] || ! grep -qE -- "$absent" <<<"$out"; }; then
    pass=$((pass+1)); echo "PASS $name"
  else
    fail=$((fail+1)); echo "FAIL $name (exit $code, wanted $want, looking for: $grep_for${absent:+, not: $absent})"
    echo "$out" | sed 's/^/    /' | head -20
  fi
}
notes() { node .github/scripts/preview-notes.mjs "$@"; }

run "with no preview tag, the notes start at the stable tag" 0 'commits since v0\.1\.0' -- notes 0.2.0-preview.4 "$C4"
run "the header compares the stable tag with the preview's" 0 'compare/v0\.1\.0\.\.\.preview%2F0\.2\.0-preview\.4\)' -- notes 0.2.0-preview.4 "$C4"
run "a feature goes under Features" 0 '^### Features' -- notes 0.2.0-preview.4 "$C4"
run "a fix is listed" 0 '^\* four ' -- notes 0.2.0-preview.4 "$C4"
run "a ci commit is hidden, as in the stable notes" 0 - '!three' -- notes 0.2.0-preview.4 "$C4"
sections() { notes "$@" 2>/dev/null | grep '^### ' | paste -sd ,; }
run "Features come before Bug fixes" 0 '^### Features,### Bug fixes$' -- sections 0.2.0-preview.4 "$C4"

# A higher preview farther away, a lower one nearer: the nearer wins, so no commit is listed twice.
git tag preview/0.9.0-preview.1 "$C1"; git tag preview/0.2.0-preview.2 "$C2"; git tag preview/garbage "$C3"
run "the notes start at the nearest preview tag" 0 'commits since preview/0\.2\.0-preview\.2 ' -- notes 0.2.0-preview.4 "$C4"
run "a commit of an earlier preview is not listed again" 0 '^\* four ' '!(^\* two |^\* one )' -- notes 0.2.0-preview.4 "$C4"
git tag preview/0.2.0-preview.4 "$C4"
run "a rerun ignores the preview's own tag" 0 'commits since preview/0\.2\.0-preview\.2 ' -- notes 0.2.0-preview.4 "$C4"
run "next-version.mjs takes no preview tag for the last release" 0 '^last_tag=v0\.1\.0$' -- node .github/scripts/next-version.mjs "$C4"

# A stable release after a preview starts a new range, and wins a tie with a preview tag on its commit.
git tag v0.2.0 "$C4"
C5=$(c "feat: five")
run "a stable tag starts a new range, and wins a tie with a preview tag" 0 'commits since v0\.2\.0 ' -- notes 0.3.0-preview.1 "$C5"
git checkout -q -b side "$C4"; c "fix: side" >/dev/null; git tag preview/0.2.1-preview.99; git checkout -q main
run "a preview tag that is not an ancestor is ignored" 0 'commits since v0\.2\.0 ' -- notes 0.3.0-preview.1 "$C5"
run "the notes of an earlier rev, past a tag that is no release" 0 'commits since preview/0\.2\.0-preview\.2 ' -- notes 0.2.0-preview.3 "$C3"

# Refusals.
run "a stable version is refused" 1 'not a preview version' -- notes 0.2.0 "$C5"
run "an unknown rev is refused" 1 'not a commit of this clone' -- notes 0.3.0-preview.1 no-such-rev

# Past GitHub's limit on a release body: 1,000 commits of 200-character subjects, through fast-import.
{
  for i in $(seq 1 1000); do
    message="fix: $(printf '%0200d' "$i")"
    echo "commit refs/heads/long"
    echo "committer a <a@b> $((1700000000 + i)) +0000"
    echo "data ${#message}"
    echo "$message"
    if (( i == 1 )); then echo "from $C5"; fi
  done
} | git fast-import --quiet
run "notes past the limit are cut, and say where the rest is" 0 'The notes stop here.*compare/v0\.2\.0\.\.\.preview%2F0\.3\.0-preview\.1001\)' -- \
  notes 0.3.0-preview.1001 long
fits() { local n; n="$(notes "$@" 2>/dev/null | wc -m)"; (( n > 100000 && n <= 120000 )) && echo "fits: $n"; }
run "notes cut fit a release body" 0 '^fits' -- fits 0.3.0-preview.1001 long

# What the notes job appends: every package the pack job names, this repository's own list, platform packages and
# their hyphen included (#1075 shipped them, and the notes job refused them until this script took over).
assets() { "$scripts/preview-notes-assets.sh" "$@"; }
ids="$("$scripts/package-ids.sh" "$top" | paste -sd ' ' -)"
count="$(wc -w <<<"$ids")"
rids="linux-x64 linux-musl-x64 win-x64 osx-arm64"
listed() { local n; n="$(assets "$@" 2>/dev/null | grep -c '^| `')"; echo "listed: $n"; }
run "every package the pack job names is listed" 0 "^listed: $count$" -- listed 0.2.0-preview.4 "$ids" "$rids"
# shellcheck disable=SC2016 # backticks for Markdown
run "a platform package is linked to its page on nuget.org" 0 \
  '^\| `AdCodicem\.Pdf\.Tool\.linux-musl-x64` \| \[0\.2\.0-preview\.4\]\(https://www\.nuget\.org/packages/AdCodicem\.Pdf\.Tool\.linux-musl-x64/0\.2\.0-preview\.4\) \|$' -- \
  assets 0.2.0-preview.4 "$ids" "$rids"
# shellcheck disable=SC2016 # backticks for Markdown
run "every executable is named, Windows' with its extension" 0 '^- `adpdf-0\.2\.0-preview\.4-win-x64\.exe`$' -- \
  assets 0.2.0-preview.4 "$ids" "$rids"
run "the example checks the linux-x64 executable, whatever the order" 0 'gh attestation verify adpdf-0\.2\.0-preview\.4-linux-x64 ' -- \
  assets 0.2.0-preview.4 "$ids" "osx-arm64 win-x64 linux-x64"
# shellcheck disable=SC2016 # backticks for Markdown
run "with a linux-x64 executable, the Linux packages are named" 0 'comes as a Debian and an RPM package.*`adpdf-0\.2\.0-preview\.4-linux-x64\.rpm`' -- \
  assets 0.2.0-preview.4 "$ids" "$rids"
run "with a linux-x64 executable, the attestation covers the Linux packages" 0 'every executable and Linux package carries' -- \
  assets 0.2.0-preview.4 "$ids" "$rids"
# shellcheck disable=SC2016 # backticks for Markdown
run "without a linux-x64 executable, the notes name no Linux package" 0 '^- `adpdf-0\.2\.0-preview\.4-linux-musl-x64`$' '!\.deb|\.rpm|Linux package' -- \
  assets 0.2.0-preview.4 "$ids" "linux-musl-x64 win-x64 osx-arm64"
run "with no executable, the notes name none" 0 '^### NuGet packages' '!adpdf executables|adpdf-0\.2\.0' -- \
  assets 0.2.0-preview.4 "$ids" ""
run "with the runtime identifiers left out, the notes name no executable" 0 '^### NuGet packages' '!adpdf executables' -- \
  assets 0.2.0-preview.4 "$ids"
run "IDs one a line, as package-ids.sh prints them, are all listed" 0 "^listed: $count$" -- \
  listed 0.2.0-preview.4 "$("$scripts/package-ids.sh" "$top")" "$rids"
run "an ID with another character is refused, and nothing is printed" 1 "'AdCodicem\.Pdf\|x' is not a package ID" '!NuGet packages' -- \
  assets 0.2.0-preview.4 "AdCodicem.Pdf AdCodicem.Pdf|x" "$rids"
run "no package is refused" 1 'named no package' -- assets 0.2.0-preview.4 "" "$rids"
run "a runtime identifier with another character is refused" 1 "'Linux_X64' is not a runtime identifier" '!NuGet packages' -- \
  assets 0.2.0-preview.4 "$ids" "linux-x64 Linux_X64"
run "a stable version is refused" 1 "'0\.2\.0' is not a preview version" -- assets 0.2.0 "$ids" "$rids"

echo "notes scenarios: $pass passed, $fail failed"
(( fail == 0 ))
