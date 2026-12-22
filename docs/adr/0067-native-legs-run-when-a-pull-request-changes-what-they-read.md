# 67. The native legs run when a pull request changes what they read

Date: 2026-12-22

## Status

Accepted on 2026-12-22 by the maintainer, for #1094. Amends what `ci.yml`'s `gate` requires on a pull request, which
CLAUDE.md lets no change weaken without a decision recorded here. Implemented by the pull request that closes #1094.

## Context

`ci.yml` called `pack-native.yml` on every pull request, and `gate`, the check the rulesets require, needed every one
of its four legs and the `packages` job after them to succeed ([ADR 66](0066-adpdf-is-native-aot-per-platform-with-a-framework-dependent-fallback.md)).
On 2026-12-21 GitHub abandoned `native / osx-arm64` three times, in #1092 (run 50896077367, attempt 1) and in the
documentation-only #1093 (run 50921278983, both attempts): "The job was not acquired by Runner of type hosted even
after multiple attempts", and "Due to capacity constraints, jobs targeting macOS arm64 runners may experience longer
queue times". The job had no runner and ran no step; the REST API lists it `cancelled`, `runner_id` 0, `runner_name`
empty, no step. Neither pull request could merge, though #1093 changed nothing a leg packs, runs or compares.

The legs exist to check what ships: that each executable packs without a trimming or AOT warning, starts, and answers
as the .NET tool does over the corpus. A push to `main`, `preview.yml` and `release.yml` pack again what they publish.

## Decision

We will run the native legs on a pull request only when it changes something they read, tolerate on a pull request a
macOS Arm64 leg GitHub never gave a runner, and retry that leg where macOS is required:

1. **Scope: the native legs alone.** On a pull request, the four legs of `pack-native.yml` and `ci.yml`'s `packages`
   are skipped when the pull request changes nothing they read. Every other job runs on every pull request.
2. **A list of the paths known to have no effect, conservative.** `ci.yml`'s `changes` job runs
   `.github/scripts/native-inputs.sh` over the pull request's paths, base to head, with no rename detection. The legs
   are skipped only if every path is on the list; any other path runs them, so that a wrong call costs time, never an
   unchecked binary. An empty list of paths runs them.
3. **The list:** `docs/**`; Markdown at the root, but `README.md`, which every package carries as its readme; `.claude/**`;
   `tests/**`, but `tests/corpus/**`, which `compare-tool.sh` and `native-check.sh` read; `.github/**`, but
   `.github/workflows/**` and `.github/scripts/**`. Each was checked against what the packs, `native-check.sh`,
   `compare-tool.sh` and the projects under `src/` read; the script's header says why each is there. `NOTICE`,
   `LICENSE`, `assets/` and `tools/`, which the packages carry or compile in, are not on it, and a `.gitattributes`
   anywhere runs the legs, since it changes how the files below it are checked out. The scenarios hold every
   top-level entry off the list to running them.
4. **On a pull request, a macOS Arm64 leg that never got a runner is tolerated, and nothing else.** `gate`
   (`.github/scripts/ci-gate.sh`) accepts `native / osx-arm64` when the run's jobs, read through the API, show it
   cancelled with no runner and no step, while `native / platforms` and the three other legs succeeded. A failure, a
   timeout or a cancellation after a runner took the leg stays blocking; a Linux or Windows leg is never tolerated.
   When it tolerates, `gate` writes a `::warning::` annotation and a line in its summary, nothing else. `packages` is
   skipped with it: the push to `main` replays both, and `preview.yml` checks the whole set again before publishing.
5. **On `main` and in releases macOS stays required.** A push to `main` runs and requires every leg and `packages`;
   so do `preview.yml` and `release.yml`. Nothing ships unpacked.
6. **Retries where macOS is required.** `.github/workflows/native-retry.yml`, on `workflow_run`, re-runs the failed
   jobs of a run of `ci.yml` on a push to `main`, of `preview.yml` or of `release.yml` when its `osx-arm64` leg never
   got a runner and nothing else failed, `ci.yml`'s `gate` apart: at most twice, so three attempts, each about
   fifteen minutes after the attempt before it ended, the wait on a Linux runner. Its one job waits, re-runs, waits
   for the new attempt to end and decides again: a re-run asked with the workflow's token may start no
   `workflow_run` when it ends, so the second retry cannot count on one. Pull requests are not retried. The
   workflow checks out and runs nothing of the repository, and holds `actions: write`, in its one job, and nothing
   more; zizmor's `dangerous-triggers` is ignored where it fires, with that reason.
7. **The rules are scripts held by scenarios** in `ci.yml`'s `release-scripts` job
   (`.github/scripts/tests/native-scenarios.sh`): the paths' classification, the gate's decision over the jobs'
   results and the runner signal, and the retry's decision and its loop, read from the workflow, with its cap, the
   loop run against a fake API and a fake clock (#1098).

## Rejected alternatives

- **Skipping all heavy CI on documentation-only changes.** The build, the unit tests, the timing collection and the
  integration suite cost little in waiting and nothing in availability; only macOS Arm64 runners went missing.
- **A list of the native inputs rather than of the paths with no effect.** Writing every input down without missing
  one was the work and the risk #1094 named: a forgotten input skips a leg that should have run. A forgotten path
  with no effect only runs a leg for nothing.
- **`dorny/paths-filter`.** A third-party action deciding which checks a required check skips; a script of ours,
  held by scenarios, does it in a few lines.
- **Keeping macOS blocking on pull requests.** A pull request that changes the packs would still wait on GitHub's
  capacity, though the push to `main` checks the same leg before anything ships.
- **Tolerating any cancellation.** A leg cancelled once it started can mean a hang, a timeout cut short or a person's
  decision; only a leg that never had a runner is GitHub's, and the jobs say that much.
- **Tolerating any native leg.** Linux and Windows runners have not gone missing, and their legs check what most users
  install.
- **Checking the set without macOS in `packages`.** It would check a set that is not the one a release ships, and
  `verify-packages.sh` would have to learn a hole: the push to `main` checks the whole set instead.
- **Retries on pull requests too.** The tolerance already lets the pull request merge; a retry would hold a runner and
  the pull request's check for nothing more.
- **Three retries thirty minutes apart, or one immediate retry.** The first holds a release for up to two hours; the
  second most likely meets the same queue. Two, fifteen minutes apart, wait about forty-five minutes at most.
- **A comment on the pull request.** It would need a token that writes to pull requests; the warning and the
  summary say the same where the run is read.

## Consequences

- A pull request that changes only documentation, root Markdown, session settings, tests outside the corpus or
  repository metadata merges without a macOS runner, its `native` and `packages` skipped; any other merges with every
  leg green, or with macOS tolerated as above.
- A pull request that changes `.github/workflows/**` or `.github/scripts/**` runs every leg, so a change to the rules
  exercises them.
- What `gate` tolerated on a pull request, the push to `main` checks: a macOS Arm64 leg red there is a red `main`, and
  the next preview stops before publishing until it is green.
- The jobs do not tell GitHub's abandonment from a person's cancel of a run while only the macOS leg waited: the gate
  and the retry read both alike. Cancelling `native-retry.yml`'s run during its wait keeps a cancelled run from
  coming back; a pull request's tolerated leg is packed by the push to `main` all the same.
- A new path with no effect stays an input until it is added to the list, with the reason, and a scenario.
- What reopens this: macOS Arm64 runners missing on `main` for longer than the retries cover, which would ask for a
  larger runner or another way to pack that leg; or a path on the list found to be read by a leg, which comes off it.
