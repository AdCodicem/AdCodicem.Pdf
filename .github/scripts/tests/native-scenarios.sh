#!/usr/bin/env bash
# Holds the native legs' rules to what ADR 67 says of them: native-inputs.sh's classification of a pull request's
# paths, ci-gate.sh's decision over the jobs' results and the runner signal, and native-retry.yml's decision and loop,
# read from that workflow, with its cap of three attempts. A job never given a runner is written as the REST API listed
# `native / osx-arm64` in run 50921278983 (#1094): cancelled, runner_id 0, runner_name "", no step.
#
# Usage: native-scenarios.sh        (needs bash, git, jq, awk, GNU coreutils; ci.yml's release scripts job runs it)
set -uo pipefail

scripts="$(cd "$(dirname "$0")/.." && pwd)"
workflows="$(cd "$scripts/../workflows" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
pass=0 fail=0

check() { # check <name> <expected-exit> <expected-grep|-> <exit> <output>
  local name="$1" want="$2" grep_for="$3" code="$4" out="$5"
  if [[ "$code" == "$want" ]] && { [[ "$grep_for" == - ]] || grep -qE -- "$grep_for" <<<"$out"; }; then
    pass=$((pass + 1)); echo "PASS $name"
  else
    fail=$((fail + 1)); echo "FAIL $name (exit $code, wanted $want, looking for: $grep_for)"; head -20 <<<"$out" | sed 's/^/    /'
  fi
}

# --- native-inputs.sh: the paths with no effect ---------------------------------------------------------------------
paths() { # paths <name> <expected native=...> <path>...
  local name="$1" want="$2" out code; shift 2
  out="$(printf '%s\0' "$@" | "$scripts/native-inputs.sh" --paths 2>&1)"; code=$?
  check "$name" 0 "^native=$want$" "$code" "$out"
}
paths "documentation only: skipped" false docs/releasing.md docs/website/docs/intro.md
paths "root Markdown but the readme: skipped" false CLAUDE.md CHANGELOG.md SECURITY.md GOVERNANCE.md ARCHITECTURE.md
paths "the coding sessions' files: skipped" false .claude/settings.json .claude/scripts/setup-dotnet.sh
paths "tests outside the corpus: skipped" false tests/AdCodicem.Pdf.Tests/A.cs tests/AdCodicem.Pdf.IntegrationTests/B.cs
paths ".github outside workflows and scripts: skipped" false .github/CODEOWNERS .github/ISSUE_TEMPLATE/debt.yml \
  .github/actions/build-site/action.yml .github/zizmor.yml
paths "every kind at once: skipped" false docs/a.md README-not.md .claude/x tests/x/y.cs .github/labels.json
paths "the packed readme: run" true README.md
paths "the readme in another case: run" true docs/a.md readme.md
paths "the corpus: run" true tests/corpus/documents/contract/chromium-contract-fr.pdf
paths "the corpus's manifest: run" true tests/corpus/manifest.json
paths "a workflow: run" true .github/workflows/ci.yml
paths "a script: run" true .github/scripts/native-check.sh
paths "the sources: run" true src/AdCodicem.Pdf/X.cs
paths "the notice a package carries: run" true NOTICE
paths "the license: run" true LICENSE
paths "the build props: run" true Directory.Build.props
paths "the SDK pin: run" true global.json
paths "the package icon: run" true assets/icon.png
paths "Markdown below the root, outside docs: run" true src/AdCodicem.Pdf/README.md
paths "a root file named like a skipped directory: run" true docs
paths "one input among no-effect paths: run" true docs/a.md CLAUDE.md tools/AdCodicem.Pdf.Arlington/model/LICENSE
paths "a .gitattributes under tests: run" true tests/.gitattributes
paths "a .gitattributes under .github: run" true .github/.gitattributes
paths "a .gitattributes under docs: run" true docs/.gitattributes
# Every top-level entry of the repository off the list runs the legs, so that a change to the list cannot skip them
# silently.
root="$(cd "$scripts/../.." && pwd)"
entries=0
while IFS= read -r entry; do
  case "$entry" in docs | .claude | tests | .github | *.md) continue ;; esac
  entries=$((entries + 1))
  if [[ -d "$root/$entry" ]]; then paths "top-level $entry/: run" true "$entry/x"; else paths "top-level $entry: run" true "$entry"; fi
done < <(git -C "$root" ls-tree --name-only HEAD)
((entries > 10)) || { echo "::error::Only $entries top-level entries read from the repository." >&2; exit 1; }
out="$("$scripts/native-inputs.sh" --paths </dev/null 2>&1)"; code=$?
check "no path at all: run" 0 '^native=true$' "$code" "$out"

# Over a repository, base...head, with no rename detection.
repo="$work/repository"
mkdir -p "$repo/src" "$repo/docs"
(
  cd "$repo" || exit 1
  git init -q -b main && git config user.email a@b && git config user.name a
  echo "class A {}" >src/A.cs && echo doc >docs/a.md && git add -A && git commit -qm initial
) || { echo "::error::Could not set up the test repository." >&2; exit 1; }
base="$(git -C "$repo" rev-parse HEAD)"
git -C "$repo" checkout -q -b docs-only
echo more >>"$repo/docs/a.md" && echo x >"$repo/CLAUDE.md" && git -C "$repo" add -A && git -C "$repo" commit -qm docs
docs_head="$(git -C "$repo" rev-parse HEAD)"
git -C "$repo" checkout -q -b moved "$base"
git -C "$repo" mv src/A.cs docs/A.cs && git -C "$repo" commit -qm move
moved_head="$(git -C "$repo" rev-parse HEAD)"
# main moves on with a source change: base...head is the pull request's own change, not main's.
git -C "$repo" checkout -q main
echo "// later" >>"$repo/src/A.cs" && git -C "$repo" commit -qam later
later="$(git -C "$repo" rev-parse HEAD)"
between() { # between <name> <expected-exit> <expected-grep> <base> <head>
  local out code summary="$work/summary" output="$work/output"
  : >"$summary"; : >"$output"
  out="$(cd "$repo" && GITHUB_OUTPUT="$output" GITHUB_STEP_SUMMARY="$summary" "$scripts/native-inputs.sh" "$4" "$5" 2>&1)"; code=$?
  out+=$'\n'"output: $(cat "$output")"$'\n'"summary: $(cat "$summary")"
  check "$1" "$2" "$3" "$code" "$out"
}
between "a documentation-only branch: skipped, written to the output" 0 'output: native=false' "$base" "$docs_head"
between "a documentation-only branch: the summary says why" 0 'summary: ### Native legs' "$base" "$docs_head"
between "a source moved into docs: run, by its old name" 0 'output: native=true' "$base" "$moved_head"
between "main moved on since the base: the pull request's change alone" 0 'output: native=false' "$later" "$docs_head"
between "a base that is not a full SHA: refused" 1 'full commit SHAs' main "$docs_head"
between "a base git does not have: refused" 128 - "$(printf 'f%.0s' {1..40})" "$docs_head"

# --- ci-gate.sh: the gate --------------------------------------------------------------------------------------------
# needs <event-native> <native> <packages> [job=result ...]: every other job succeeded unless named.
needs() {
  local runs="$1" native="$2" packages="$3"; shift 3
  local json
  json="$(jq -n --arg runs "$runs" --arg native "$native" --arg packages "$packages" '{
    build: {result: "success"}, timing: {result: "success"}, integration: {result: "success"},
    docs: {result: "success"}, workflows: {result: "success"}, "release-scripts": {result: "success"},
    dco: {result: "success"}, changes: {result: "success", outputs: {native: $runs}},
    native: {result: $native, outputs: {}}, packages: {result: $packages}}')"
  local pair
  for pair in "$@"; do
    json="$(jq --arg job "${pair%%=*}" --arg result "${pair#*=}" \
      'if $result == "absent" then del(.[$job]) else .[$job].result = $result end' <<<"$json")"
  done
  echo "$json"
}
# jobs <osx> [leg=kind ...]: the native jobs of a run; a kind is success, abandoned (never given a runner), started
# (cancelled once a runner took it), failure, timed_out; collect is skipped unless named.
jobs() {
  local spec name kind list='[]'
  for spec in "native / platforms=success" "native / linux-x64=success" "native / linux-musl-x64=success" \
    "native / win-x64=success" "native / osx-arm64=$1" "native / collect=skipped" "${@:2}"; do
    name="${spec%=*}" kind="${spec##*=}"
    list="$(jq --arg name "$name" --arg kind "$kind" '
      (if $kind == "abandoned" then {status: "completed", conclusion: "cancelled", runner_id: 0, runner_name: "", steps: []}
       elif $kind == "abandoned-null" then {status: "completed", conclusion: "cancelled", runner_id: null, runner_name: null, steps: []}
       elif $kind == "started" then {status: "completed", conclusion: "cancelled", runner_id: 7, runner_name: "GitHub Actions 7", steps: [{name: "Set up job"}]}
       elif $kind == "stepped" then {status: "completed", conclusion: "cancelled", runner_id: 0, runner_name: "", steps: [{name: "Set up job"}]}
       elif $kind == "skipped" then {status: "completed", conclusion: "skipped", runner_id: null, runner_name: null, steps: []}
       elif $kind == "absent" then null
       else {status: "completed", conclusion: $kind, runner_id: 7, runner_name: "GitHub Actions 7", steps: [{name: "Set up job"}]} end) as $job
      | map(select(.name != $name)) + (if $job == null then [] else [$job + {name: $name}] end)' <<<"$list")"
  done
  list="$(jq '. + [{name: "Build and unit tests", status: "completed", conclusion: "success", runner_id: 7, runner_name: "x", steps: [{}]},
    {name: "gate", status: "in_progress", conclusion: null, runner_id: 8, runner_name: "y", steps: [{}]}]' <<<"$list")"
  jq '{total_count: length, jobs: .}' <<<"$list"
}
gate() { # gate <name> <expected-exit> <expected-grep|-> <event> <needs> [jobs-json]
  local name="$1" want="$2" grep_for="$3" event="$4" needs_json="$5" jobs_json="${6:-}" file="" out code
  if [[ -n "$jobs_json" ]]; then file="$work/jobs.json"; echo "$jobs_json" >"$file"; fi
  : >"$work/summary"
  out="$(EVENT="$event" NEEDS="$needs_json" JOBS_FILE="$file" GITHUB_STEP_SUMMARY="$work/summary" "$scripts/ci-gate.sh" 2>&1)"; code=$?
  out+=$'\n'"summary: $(cat "$work/summary")"
  check "$name" "$want" "$grep_for" "$code" "$out"
}
gate "push: every job succeeded" 0 'Every job succeeded' push "$(needs true success success)"
gate "push: a job failed" 1 'timing: failure' push "$(needs true success success timing=failure)"
gate "push: native skipped" 1 'native: skipped' push "$(needs true skipped skipped)"
gate "push: changes said skip" 1 'outside a pull request' push "$(needs false skipped skipped)"
gate "push: macOS never got a runner, still required" 1 'every leg is required' push \
  "$(needs true cancelled skipped)" "$(jobs abandoned)"
gate "dispatch: as a push" 1 'every leg is required' workflow_dispatch "$(needs true failure skipped)" "$(jobs abandoned)"
gate "pull request without native inputs: both skipped" 0 'were skipped' pull_request "$(needs false skipped skipped)"
gate "pull request without native inputs: native ran anyway" 1 'changes nothing' pull_request "$(needs false success success)"
gate "pull request without native inputs: a job failed" 1 'docs: failure' pull_request "$(needs false skipped skipped docs=failure)"
gate "pull request with native inputs: every job succeeded" 0 'Every job succeeded' pull_request "$(needs true success success)"
gate "pull request with native inputs: native skipped" 1 'native: skipped' pull_request "$(needs true skipped skipped)"
gate "pull request with native inputs: packages failed" 1 'packages: failure' pull_request "$(needs true success failure)"
gate "pull request: changes failed" 1 'changes: failure' pull_request "$(needs '' skipped skipped changes=failure)"
gate "pull request: changes gave no decision" 1 'no decision' pull_request "$(needs '' skipped skipped)"
gate "pull request: the gate does not need changes" 1 "does not need 'changes'" pull_request \
  "$(needs true success success changes=absent)"
gate "pull request: no jobs at all" 1 'no jobs' pull_request '{}'
gate "macOS never got a runner: tolerated, with a warning" 0 '::warning title=macOS Arm64 leg not run::' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned)"
gate "macOS never got a runner: the summary says so" 0 'summary: ### Gate' pull_request \
  "$(needs true failure skipped)" "$(jobs abandoned)"
gate "macOS never got a runner, its runner fields null: tolerated" 0 '::warning' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned-null)"
gate "macOS never got a runner, but the jobs are not given" 1 'were not given' pull_request "$(needs true cancelled skipped)"
gate "macOS never got a runner, but the jobs are a partial page" 1 'not one complete page' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned | jq '.total_count += 100')"
gate "macOS never got a runner, but packages ran" 1 'packages: success' pull_request \
  "$(needs true cancelled success)" "$(jobs abandoned)"
gate "macOS never got a runner, but a job failed" 1 'build: failure' pull_request \
  "$(needs true cancelled skipped build=failure)" "$(jobs abandoned)"
gate "macOS cancelled once a runner took it" 1 'not tolerated' pull_request "$(needs true cancelled skipped)" "$(jobs started)"
gate "macOS cancelled after a step, with no runner id" 1 'not tolerated' pull_request \
  "$(needs true cancelled skipped)" "$(jobs stepped)"
gate "macOS failed" 1 'not tolerated' pull_request "$(needs true failure skipped)" "$(jobs failure)"
gate "macOS timed out" 1 'not tolerated' pull_request "$(needs true failure skipped)" "$(jobs timed_out)"
gate "macOS succeeded, Linux never got a runner" 1 'osx-arm64 ended success.*not tolerated' pull_request \
  "$(needs true cancelled skipped)" "$(jobs success 'native / linux-x64=abandoned')"
gate "Windows never got a runner, nor macOS" 1 'native / win-x64: cancelled' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned 'native / win-x64=abandoned')"
gate "macOS never got a runner, and musl failed" 1 'native / linux-musl-x64: failure' pull_request \
  "$(needs true failure skipped)" "$(jobs abandoned 'native / linux-musl-x64=failure')"
gate "macOS never got a runner, and Windows is not listed" 1 'Not listed: native / win-x64' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned 'native / win-x64=absent')"
gate "macOS never got a runner, and platforms is missing" 1 'Not listed: native / platforms' pull_request \
  "$(needs true cancelled skipped)" "$(jobs abandoned 'native / platforms=absent')"
gate "macOS never got a runner, and no other leg is listed" 1 'Not listed: native / linux-x64, native / linux-musl-x64, native / win-x64' pull_request \
  "$(needs true cancelled skipped)" \
  "$(jobs abandoned 'native / linux-x64=absent' 'native / linux-musl-x64=absent' 'native / win-x64=absent')"
gate "the macOS leg is not listed" 1 'listed 0 times' pull_request "$(needs true failure skipped)" "$(jobs absent)"
gate "macOS never got a runner, and collect ran" 1 'collect did not end skipped' pull_request \
  "$(needs true failure skipped)" "$(jobs abandoned 'native / collect=failure')"

# --- native-retry.yml: the retry decision ----------------------------------------------------------------------------
# The DECIDE program of the workflow, its block's indentation removed.
decide="$(awk '
  /^ +DECIDE: \|$/ { match($0, /^ +/); indent = RLENGTH; inside = 1; next }
  inside { match($0, /^ */); if ($0 != "" && RLENGTH <= indent) exit; print substr($0, indent + 3) }
' "$workflows/native-retry.yml")"
[[ -n "$decide" ]] || { echo "::error::No DECIDE program in native-retry.yml." >&2; exit 1; }
# retry <name> <expected true|false> <expected-grep|-> <run-json> <jobs-json>
retry() {
  local out code
  out="$(jq -n --argjson run "$4" --argjson jobs "$5" '{run: $run, jobs: $jobs.jobs}' | jq -c "$decide" 2>&1)"; code=$?
  local pattern="$3"
  [[ "$pattern" != - ]] || pattern=""
  check "$1" 0 "\"retry\":$2.*$pattern" "$code" "$out"
}
run() { # run <workflow> <event> <branch> <attempt> [conclusion]
  jq -n --arg path ".github/workflows/$1" --arg event "$2" --arg branch "$3" --argjson attempt "$4" --arg conclusion "${5:-failure}" \
    '{path: $path, event: $event, head_branch: $branch, run_attempt: $attempt, status: "completed", conclusion: $conclusion}'
}
# The jobs of ci.yml once macOS was abandoned: gate fails with it, collect and packages are skipped.
ci_jobs() { jobs "$@" | jq '.jobs |= map(if .name == "gate" then .conclusion = "failure" | .status = "completed" else . end)'; }
# preview.yml and release.yml call pack-native.yml as `pack native`, and have no gate.
release_jobs() { jobs "$@" | jq '.jobs |= map(.name |= sub("^native / "; "pack native / ") | select(.name != "gate"))'; }
retry "ci.yml, push to main, attempt 1: re-run" true 'attempt 2 of 3' "$(run ci.yml push main 1)" "$(ci_jobs abandoned)"
retry "ci.yml, push to main, attempt 2: re-run" true 'attempt 3 of 3' "$(run ci.yml push main 2)" "$(ci_jobs abandoned)"
retry "ci.yml, push to main, attempt 3: no more" false 'Attempt 3 of 3' "$(run ci.yml push main 3)" "$(ci_jobs abandoned)"
retry "ci.yml, cancelled run: re-run" true - "$(run ci.yml push main 1 cancelled)" "$(ci_jobs abandoned)"
retry "ci.yml, the runner fields null: re-run" true - "$(run ci.yml push main 1)" "$(ci_jobs abandoned-null)"
retry "ci.yml on a pull request: never" false 'pull request' "$(run ci.yml pull_request main 1)" "$(ci_jobs abandoned)"
retry "ci.yml on a push to another branch: never" false 'push to main only' "$(run ci.yml push feature 1)" "$(ci_jobs abandoned)"
retry "ci.yml dispatched: never" false 'push to main only' "$(run ci.yml workflow_dispatch main 1)" "$(ci_jobs abandoned)"
retry "preview.yml, scheduled: re-run" true 'pack native / osx-arm64' "$(run preview.yml schedule main 1)" "$(release_jobs abandoned)"
retry "preview.yml, attempt 3: no more" false 'Attempt 3' "$(run preview.yml schedule main 3)" "$(release_jobs abandoned)"
retry "release.yml, dispatched: re-run" true - "$(run release.yml workflow_dispatch main 1)" "$(release_jobs abandoned)"
retry "another workflow: never" false 'does not require macOS' "$(run docs.yml push main 1)" "$(ci_jobs abandoned)"
retry "a run that succeeded: never" false 'completed, success' "$(run ci.yml push main 1 success)" "$(jobs success)"
retry "macOS failed: not a missing runner" false 'No osx-arm64 leg' "$(run ci.yml push main 1)" "$(ci_jobs failure)"
retry "macOS cancelled once started: not a missing runner" false 'No osx-arm64 leg' "$(run ci.yml push main 1)" "$(ci_jobs started)"
retry "macOS abandoned, and a Linux leg failed: no" false 'native / linux-x64 \(failure\)' "$(run ci.yml push main 1)" \
  "$(ci_jobs abandoned 'native / linux-x64=failure')"
retry "Linux abandoned: no" false 'No osx-arm64 leg' "$(run ci.yml push main 1)" \
  "$(ci_jobs success 'native / linux-x64=abandoned')"
retry "preview.yml, a failing job named gate is not excused: no" false 'gate \(failure\)' "$(run preview.yml schedule main 1)" \
  "$(release_jobs abandoned | jq '.jobs += [{name: "gate", status: "completed", conclusion: "failure", steps: [{}]}]')"
retry "an attempt that is not a number: no" false - "$(run ci.yml push main 1 | jq '.run_attempt = "1"')" "$(ci_jobs abandoned)"

# --- native-retry.yml: the loop ----------------------------------------------------------------------------------------
# The step's script, run against a fake `gh` that plays a run's attempts on a fake clock, which `sleep` moves instead of
# waiting. An attempt's macOS leg is abandoned (fifteen minutes queued, then cancelled with no runner), success or
# failure (twenty-five minutes on a runner), or stuck (never ends); an attempt ends ninety seconds after its leg, between
# two of the step's polls, and attempt 1 at time 0. FAKE_PERSON re-runs the run during the fifteen-minute wait (`wait`)
# or as soon as attempt 2 ends (`after`), before the step's next poll; FAKE_POST makes the re-run's reply
# `lost` once after GitHub took it, or `refused` every time; FAKE_FLAKY fails once the first listing of attempt 2's macOS
# leg (`list`) or the first reading of the run (`state`) made once that leg has ended. A failure writes its body to the
# standard output with no newline, as gh does, and a message to the standard error.
step="$(awk '
  /^ +- name: Decide and re-run$/ { named = 1; next }
  named && /^ +run: \|$/ { match($0, /^ +/); indent = RLENGTH; inside = 1; named = 0; next }
  inside { match($0, /^ */); if ($0 != "" && RLENGTH <= indent) exit; print substr($0, indent + 3) }
' "$workflows/native-retry.yml")"
[[ "$step" == *'rerun-failed-jobs'* ]] || { echo "::error::No 'Decide and re-run' step in native-retry.yml." >&2; exit 1; }
printf '%s\n' "$step" >"$work/loop.sh"
mkdir -p "$work/bin"
cat >"$work/bin/gh" <<'FAKE'
#!/usr/bin/env bash
set -euo pipefail
f="$FAKE_DIR" now="$(<"$FAKE_DIR/clock")"
[[ "$1" == api ]] || exit 2
shift
method=GET filter="" path=""
refuse() { printf '{"message":"%s","status":"%s"}' "$2" "$1"; echo "gh: $2 (HTTP $1)" >&2; exit 1; }
while (($#)); do
  case "$1" in -X) method="$2"; shift 2 ;; --jq) filter="$2"; shift 2 ;; *) path="$1"; shift ;; esac
done
# attempts: one line each, "start leg_end end kind"
add() { # add <start>
  local n kind leg
  n=$(($(wc -l <"$f/attempts") + 1))
  kind="$(cut -d' ' -f"$n" "$f/plan")"
  case "$kind" in abandoned) leg=$(($1 + 900)) ;; stuck) leg=999999999 ;; *) leg=$(($1 + 1500)) ;; esac
  echo "$1 $leg $((leg + 90)) $kind" >>"$f/attempts"
}
field() { sed -n "$1p" "$f/attempts" | cut -d' ' -f"$2"; }
count() { wc -l <"$f/attempts"; }
[[ -s "$f/attempts" ]] || echo "-3000 -2000 0 $(cut -d' ' -f1 "$f/plan")" >"$f/attempts"
case "${FAKE_PERSON:-}" in
  wait) if (($(count) == 1 && now >= 300)); then add 300; fi ;;
  after) if (($(count) == 2)) && ((now > $(field 2 3))); then add $(($(field 2 3) + 1)); fi ;;
esac
latest="$(count)"
ended() { ((now >= $(field "$1" 3))); }
if [[ "$method" == POST ]]; then
  echo "post" >>"$f/posts"
  [[ "${FAKE_POST:-}" != refused ]] || refuse 403 "Resource not accessible by integration"
  ended "$latest" || refuse 403 "This workflow is already running"
  add "$now"
  if [[ "${FAKE_POST:-}" == lost ]] && (($(wc -l <"$f/posts") == 1)); then refuse 502 "Bad Gateway"; fi
  echo '{}'
  exit 0
fi
conclusion() { if [[ "$(field "$1" 4)" == success ]]; then echo success; else echo failure; fi; }
flaky() { # flaky <what>: fails once, the first time it is read after attempt 2's leg ended
  [[ "${FAKE_FLAKY:-}" == "$1" ]] && ((latest >= 2 && now >= $(field 2 2))) && [[ ! -e "$f/flaked" ]] || return 0
  : >"$f/flaked"
  refuse 500 "Server Error"
}
case "$path" in
  */attempts/*/jobs*)
    n="${path#*/attempts/}" n="${n%%/*}"
    ((n <= latest)) || refuse 404 "Not Found"
    if ((now < $(field "$n" 2))); then
      osx='{status: "queued", conclusion: null, runner_id: 0, runner_name: "", steps: []}'
    else
      [[ "$filter" != *osx-arm64* ]] || flaky list
      case "$(field "$n" 4)" in
        abandoned) osx='{status: "completed", conclusion: "cancelled", runner_id: 0, runner_name: "", steps: []}' ;;
        *) osx="{status: \"completed\", conclusion: \"$(field "$n" 4)\", runner_id: 7, runner_name: \"GitHub Actions 7\", steps: [{}]}" ;;
      esac
    fi
    gate="$(if ended "$n"; then conclusion "$n"; else echo null; fi)"
    json="$(jq -n --arg gate "$gate" "[
      {name: \"native / linux-x64\", status: \"completed\", conclusion: \"success\", runner_id: 7, steps: [{}]},
      $osx + {name: \"native / osx-arm64\"},
      {name: \"native / collect\", status: \"completed\", conclusion: \"skipped\", runner_id: null, steps: []},
      {name: \"gate\", status: \"completed\", conclusion: \$gate, runner_id: 7, steps: [{}]}
    ] | {total_count: length, jobs: .}")"
    ;;
  */actions/runs/*)
    flaky state
    if ended "$latest"; then status=completed result="\"$(conclusion "$latest")\""; else status=in_progress result=null; fi
    json="{\"path\": \".github/workflows/ci.yml\", \"event\": \"${FAKE_EVENT:-push}\", \"head_branch\": \"main\",
      \"run_attempt\": $latest, \"status\": \"$status\", \"conclusion\": $result}"
    ;;
  *) echo "gh: unexpected path $path" >&2; exit 2 ;;
esac
if [[ -n "$filter" ]]; then jq -r "$filter" <<<"$json"; else echo "$json"; fi
FAKE
chmod +x "$work/bin/gh"
loops=0
# loop <name> <expected-exit> <expected-grep|-> <plan> [VAR=value ...]: the output, on one line, ends with the step's
# summary, the re-runs asked and the fake time it took, in minutes.
loop() {
  local name="$1" want="$2" grep_for="$3" plan="$4" dir out code
  shift 4
  loops=$((loops + 1)) dir="$work/loop-$loops"
  mkdir -p "$dir" && echo 0 >"$dir/clock" && echo "$plan" >"$dir/plan" && : >"$dir/posts" && : >"$dir/attempts"
  out="$(
    # shellcheck disable=SC2329 # exported, and called by the step's script
    sleep() { local t=$(($(<"$FAKE_DIR/clock") + $1)); echo "$t" >"$FAKE_DIR/clock"; SECONDS=$t; }
    export -f sleep
    env "$@" FAKE_DIR="$dir" PATH="$work/bin:$PATH" RUN_ID=42 GITHUB_REPOSITORY=o/r GITHUB_STEP_SUMMARY="$dir/summary" \
      DECIDE="$decide" timeout 60 bash "$work/loop.sh" 2>&1
  )"; code=$?
  out="$(tr '\n' ' ' <<<"$out")| summary: $(tr '\n' ' ' <"$dir/summary" 2>/dev/null)| re-runs: $(($(wc -l <"$dir/posts"))), minutes: $(($(<"$dir/clock") / 60))"
  check "$name" "$want" "$grep_for" "$code" "$out"
}
loop "loop: attempt 2 gets a runner" 0 'ended success.*re-runs: 1, minutes: 4[0-9]$' "abandoned success"
loop "loop: attempt 2 gets a runner and fails" 0 'ended failure' "abandoned failure"
loop "loop: abandoned twice, attempt 3 gets a runner" 0 'Attempt 3.s osx-arm64 leg got a runner.*re-runs: 2' \
  "abandoned abandoned success"
loop "loop: abandoned three times, no wait after the last" 0 'last re-run.*re-runs: 2, minutes: 62$' \
  "abandoned abandoned abandoned"
loop "loop: the last attempt is in the summary" 0 'summary: .*attempt 3: [^|]*last re-run' "abandoned abandoned abandoned"
loop "loop: re-run by a person during the wait" 0 'someone re-ran it.*re-runs: 0' "abandoned abandoned" FAKE_PERSON=wait
loop "loop: re-run by a person once attempt 2 ended" 0 'someone re-ran it.*re-runs: 1' \
  "abandoned abandoned abandoned" FAKE_PERSON=after
loop "loop: the re-run's reply lost" 0 'went through.*ended success.*re-runs: 3' "abandoned success" FAKE_POST=lost
loop "loop: the re-run refused" 1 '::error::GitHub refused the re-run' "abandoned success" FAKE_POST=refused
loop "loop: a listing fails once, then answers" 0 'gh: Server Error.*Attempt 2.s osx-arm64 leg got a runner and ended success.*re-runs: 1' \
  "abandoned success" FAKE_FLAKY=list
loop "loop: a reading of the run fails once, then answers" 0 'Attempt 3.s osx-arm64 leg got a runner.*re-runs: 2' \
  "abandoned abandoned success" FAKE_FLAKY=state
loop "loop: the leg never ends" 1 '::error::Attempt 2.s osx-arm64 leg did not end, or could not be listed, within 70' \
  "abandoned stuck"
loop "loop: a pull request's run, nothing asked" 0 'pull request.*re-runs: 0' "abandoned success" FAKE_EVENT=pull_request
loop "loop: a run that succeeded, nothing asked" 0 'completed, success.*re-runs: 0, minutes: 0' "success"

echo "native scenarios: $pass passed, $fail failed"
((fail == 0))
