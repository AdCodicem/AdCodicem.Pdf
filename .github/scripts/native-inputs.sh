#!/usr/bin/env bash
# Says whether a pull request changes anything adpdf's Native AOT packs read, so that ci.yml runs pack-native.yml's
# legs and its `packages` job, or skips them (ADR 67). The rule is a list of the paths known to have no effect on
# them: the legs are skipped only when every path the pull request changes is on it, and any other path runs them, so
# a wrong call costs time, never an unchecked binary.
#
# The paths with no effect, each checked against what the packs, native-check.sh, compare-tool.sh and the projects
# under src/ read:
#   docs/**                         the documentation; no project, pack or script of the legs reads it
#   *.md at the root, but README.md  README.md is every package's readme (PackageReadmeFile, Directory.Build.props)
#   .claude/**                      the coding sessions' settings and scripts
#   tests/**, but tests/corpus/**   compare-tool.sh runs both tools over the committed corpus, and native-check.sh
#                                   reads its contract; nothing else under tests/ is built or read by the legs
#   .github/**, but .github/workflows/** and .github/scripts/**
#                                   the workflows and the scripts are what runs the legs and checks the set
# A .gitattributes runs them wherever it is: it changes how git checks out the files below it, the corpus and the
# scripts included.
# A path is the repository-relative name git prints, an old and a new name each for a rename; README.md is compared
# without regard to case, since a file system that ignores it would pack a readme.md in its place.
#
# Usage: native-inputs.sh <base> <head>   the pull request's changes, base...head, from a checkout with both commits
#        native-inputs.sh --paths         NUL-separated paths on standard input (the scenarios' entry)
# Prints native=true or native=false and the reason, and writes the first to $GITHUB_OUTPUT and the second to
# $GITHUB_STEP_SUMMARY when they are set.
set -euo pipefail

# 0 when the path is known to have no effect on the native legs.
no_effect() {
  local path="$1" lower
  case "$path" in
    # Git reads a .gitattributes in any directory for the paths below it: one under tests/ or .github/ can change the
    # bytes of the corpus or of the scripts that the legs check out.
    .gitattributes | */.gitattributes) return 1 ;;
    docs/*) return 0 ;;
    .claude/*) return 0 ;;
    tests/corpus/*) return 1 ;;
    tests/*) return 0 ;;
    .github/workflows/* | .github/scripts/*) return 1 ;;
    .github/*) return 0 ;;
    */*) return 1 ;;
    *.md)
      lower="$(tr '[:upper:]' '[:lower:]' <<<"$path")"
      [[ "$lower" != readme.md ]]
      return
      ;;
  esac
  return 1
}

decide() {
  local path count=0
  while IFS= read -r -d '' path; do
    count=$((count + 1))
    if ! no_effect "$path"; then
      echo "native=true"
      echo "$path may change what the native legs pack or check: they run."
      return
    fi
  done
  if ((count == 0)); then
    # Nothing to judge from: an empty diff, or one git could not list. Run rather than guess.
    echo "native=true"
    echo "No changed path listed: the native legs run."
    return
  fi
  echo "native=false"
  echo "All $count changed paths are known to have no effect on the native legs: they are skipped (ADR 67)."
}

if [[ "${1:-}" == --paths ]]; then
  result="$(decide)"
else
  base="${1:?base commit required}"
  head="${2:?head commit required}"
  [[ "$base" =~ ^[0-9a-f]{40}$ && "$head" =~ ^[0-9a-f]{40}$ ]] ||
    { echo "::error::'$base' and '$head' must be full commit SHAs." >&2; exit 1; }
  # No rename detection: a file moved out of src/ shows its old name, which runs the legs. Listed to a file first, so
  # that a failure of git fails the step rather than reading as an empty diff.
  list="$(mktemp)"
  trap 'rm -f "$list"' EXIT
  git diff --name-only -z --no-renames "$base...$head" >"$list"
  result="$(decide <"$list")"
fi

decision="$(head -n 1 <<<"$result")"
reason="$(tail -n +2 <<<"$result")"
echo "$decision"
echo "$reason"
[[ -z "${GITHUB_OUTPUT:-}" ]] || echo "$decision" >>"$GITHUB_OUTPUT"
[[ -z "${GITHUB_STEP_SUMMARY:-}" ]] || printf '### Native legs\n\n%s\n' "$reason" >>"$GITHUB_STEP_SUMMARY"
