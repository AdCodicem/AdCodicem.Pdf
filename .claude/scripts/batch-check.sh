#!/usr/bin/env bash
# The check a batch's fix workflow ends with (ADR 54, the `batch` skill), run as a script rather than by an agent.
#
# Usage: bash .claude/scripts/batch-check.sh [base]    base defaults to origin/main
#
# It builds the solution in Release (warnings are errors), verifies the code style, checks as CI does that the rebuild's
# scan keeps the lexer inlined, runs the whole unit suite as CI does, and checks the subjects of the commits since the
# base against the conventional-commit rules CI applies. It compiles with the SDK band global.json pins, as CI does, so
# that its inlining check predicts CI's (#463). The suite's timing tests run last in their own collection; run the
# script while no benchmark or other heavy process loads the machine, or a timing test may fail for the load alone
# (#342). It prints one line per step and exits non-zero on the first failure, so a workflow reads its result without
# reading its logs, which are in $TMPDIR/batch-check (or /tmp/batch-check).
set -uo pipefail

base="${1:-origin/main}"
logs="${TMPDIR:-/tmp}/batch-check"
mkdir -p "$logs"

step() {
  local name="$1"; shift
  local log="$logs/$name.log"
  local start=$SECONDS
  if "$@" >"$log" 2>&1; then
    printf 'ok    %-8s %4ds\n' "$name" $((SECONDS - start))
  else
    printf 'FAIL  %-8s %4ds  see %s\n' "$name" $((SECONDS - start)) "$log"
    tail -n 30 "$log"
    exit 1
  fi
}

# Subjects only: a conventional type, an optional scope, an optional '!', at most 100 characters, no issue number. A
# pull request's own number at the end, as GitHub and a group (ADR 71) write it, is none.
check_subjects() {
  local bad=0
  while IFS= read -r subject; do
    local own="$subject"
    [[ "$subject" =~ ^(.*)\ \(#[0-9]+\)$ ]] && own="${BASH_REMATCH[1]}"
    if ! [[ "$subject" =~ ^(feat|fix|perf|docs|test|refactor|build|ci|chore|style|revert)(\([a-z0-9-]+\))?!?:\ .+ ]] \
      || (( ${#subject} > 100 )) || [[ "$own" =~ \#[0-9]+ ]]; then
      echo "refused: $subject"
      bad=1
    fi
  done < <(git log --format=%s "$base"..HEAD)
  return $bad
}

step build dotnet build AdCodicem.Pdf.slnx -c Release
step format dotnet format AdCodicem.Pdf.slnx --verify-no-changes --no-restore
step inlining dotnet run -c Release --no-build --project tests/AdCodicem.Pdf.InliningCheck
step unit dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release --no-build
step unit-html dotnet test --project tests/AdCodicem.Pdf.Html.Tests/AdCodicem.Pdf.Html.Tests.csproj -c Release --no-build
step commits check_subjects
echo "batch check passed at $(git rev-parse --short HEAD)"
