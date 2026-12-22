#!/usr/bin/env bash
# ci.yml's gate: passes only when every job it needs ended as the event requires (ADR 67).
#
#   - Every job but `native` and `packages` succeeded, `changes` among them.
#   - Outside a pull request, `native` and `packages` succeeded, `changes` having said they run: a push to main runs
#     and requires every leg.
#   - On a pull request that `changes` judged without effect on the native legs, `native` and `packages` were skipped.
#   - On any other pull request, `native` and `packages` succeeded; or GitHub never gave `native / osx-arm64` a
#     runner: that leg was cancelled with no runner and no step, every other leg and `native / platforms` succeeded,
#     `native / collect` and `packages` were skipped. The run's jobs say so (JOBS_FILE); the gate then passes with a
#     warning, and the push to main replays the legs and `packages`. Nothing else is tolerated: a leg that failed,
#     timed out or was cancelled once it had started, and any Linux or Windows leg.
#
# Usage: ci-gate.sh
#   EVENT      the event that started the run (github.event_name)
#   NEEDS      the gate's needs, as toJSON(needs) gives them: each job's result, and `changes`' output `native`
#   JOBS_FILE  the run attempt's jobs, as the REST API lists them ({"total_count": n, "jobs": [...]}); read only when
#              the tolerance is the one way left to pass, and required then
# The job names are those of ci.yml run by its own events: called from another workflow, which nothing does, they
# would carry the caller's prefix, and the tolerance would never apply.
# Writes the warning to the log and a line to $GITHUB_STEP_SUMMARY when it is set.
set -euo pipefail

event="${EVENT:?the event is required}"
needs="${NEEDS:?the needs are required}"

fail() { echo "::error::$1" >&2; exit 1; }
result() { jq -r --arg job "$1" '.[$job].result // "absent"' <<<"$needs"; }

jq -e 'type == "object" and length > 0' <<<"$needs" >/dev/null || fail "The gate was given no jobs."
for job in changes native packages; do
  [[ "$(result "$job")" != absent ]] || fail "The gate does not need '$job'."
done
while IFS=$'\t' read -r job outcome; do
  [[ "$outcome" == success ]] || fail "$job: $outcome."
done < <(jq -r 'to_entries[] | select(.key != "native" and .key != "packages") | [.key, .value.result] | @tsv' <<<"$needs")

native="$(result native)"
packages="$(result packages)"
runs="$(jq -r '.changes.outputs.native // ""' <<<"$needs")"

if [[ "$event" != pull_request ]]; then
  [[ "$runs" == true ]] || fail "changes said '$runs' outside a pull request, where the native legs always run."
  [[ "$native" == success ]] || fail "native: $native; outside a pull request every leg is required."
  [[ "$packages" == success ]] || fail "packages: $packages."
  echo "Every job succeeded."
  exit 0
fi

case "$runs" in
  false)
    [[ "$native" == skipped && "$packages" == skipped ]] ||
      fail "The pull request changes nothing the native legs read, yet native is $native and packages $packages."
    echo "Every job succeeded; the native legs and packages were skipped, the pull request changing nothing they read."
    exit 0
    ;;
  true) ;;
  *) fail "changes gave no decision ('$runs')." ;;
esac

if [[ "$native" == success && "$packages" == success ]]; then
  echo "Every job succeeded."
  exit 0
fi
[[ "$native" != success ]] || fail "packages: $packages."
[[ "$packages" == skipped ]] || fail "native: $native; packages: $packages."

# The one tolerance: native / osx-arm64 never got a runner.
jobs_file="${JOBS_FILE:-}"
[[ -n "$jobs_file" && -s "$jobs_file" ]] ||
  fail "native: $native, and the run's jobs were not given to tell whether macOS Arm64 never got a runner."
jq -e '(.jobs | type == "array") and (.total_count == (.jobs | length))' "$jobs_file" >/dev/null ||
  fail "The run's jobs are not one complete page: cannot tell how native ended."
verdict="$(jq -r '
  def never_acquired: .status == "completed" and .conclusion == "cancelled"
    and ((.runner_id // 0) == 0) and ((.runner_name // "") == "") and ((.steps // []) | length) == 0;
  ["native / platforms", "native / linux-x64", "native / linux-musl-x64", "native / win-x64"] as $required
  | [.jobs[] | select(.name | startswith("native / "))] as $native
  | ($native | map(select(.name == "native / osx-arm64"))) as $osx
  | ($native | map(select(.name != "native / osx-arm64" and .name != "native / collect"))) as $others
  | ($native | map(select(.name == "native / collect"))) as $collect
  | if ($osx | length) != 1 then "native / osx-arm64 is listed \($osx | length) times, not once."
    elif ($osx[0] | never_acquired | not) then
      "native / osx-arm64 ended \($osx[0].conclusion // $osx[0].status) after a runner took it or a step ran: not tolerated."
    elif ([$required[] | select(. as $name | $others | map(.name) | index($name) | not)] | length) > 0 then
      "Not listed: " + ([$required[] | select(. as $name | $others | map(.name) | index($name) | not)] | join(", ")) + "."
    elif ($others | map(select(.conclusion != "success")) | length) > 0 then
      ($others | map(select(.conclusion != "success")) | map("\(.name): \(.conclusion // .status)") | join(", ")) + "."
    elif ($collect | length) != 1 or $collect[0].conclusion != "skipped" then "native / collect did not end skipped."
    else "tolerated" end' "$jobs_file")"
[[ "$verdict" == tolerated ]] || fail "native: $native. $verdict"

message="native / osx-arm64 never got a runner (cancelled with no runner and no step); every other leg succeeded. Tolerated on a pull request, and packages skipped with it: the push to main runs and requires every leg (ADR 67)."
echo "::warning title=macOS Arm64 leg not run::$message"
[[ -z "${GITHUB_STEP_SUMMARY:-}" ]] || printf '### Gate\n\n%s\n' "$message" >>"$GITHUB_STEP_SUMMARY"
