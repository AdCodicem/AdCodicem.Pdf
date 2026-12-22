# Security assessment

The most likely and most damaging security problems for this project as a repository and a supply chain, and what
addresses each. What a hostile document can make the library do, and the defenses in the code, are the subject of
the [threat model](threat-model.md), which this page does not repeat. Reviewed at each minor release and whenever a
new kind of component, workflow trigger or external interface is added. Last review: 2026-12-22, for `native-retry.yml`'s `workflow_run` trigger.

## What is at stake

The library runs inside other people's services, in their process and with their privileges, and parses documents
those services did not produce: invoices, contracts, case files, scans. An attacker who could publish a package
under `AdCodicem.*`, or slip a change into one, would run code wherever it is referenced. An attacker who can only
send a document aims at a denial of service, a read out of bounds, a wrong answer the service then trusts, or a reach
outside the document (the threat model's *Assets*).

## Threats

| # | Threat | Likelihood, impact | Controls |
| --- | --- | --- | --- |
| 1 | A malicious change reaches `main` (a compromised account) | Low, high | The `main` and `main-human-gates` rulesets: pull requests only, squash merges, required checks, no force push or deletion; multi-factor authentication; DCO sign-off on every commit. `CODEOWNERS` only requests the maintainer's review: no ruleset requires a code owner's approval |
| 2 | Supply chain: a compromised action, tool or dependency | Medium, high | Actions pinned by full SHA, which GitHub enforces; NuGet versions in one central file; npm tooling pinned by its lock and installed without scripts; Renovate proposes a version only once it has been public for seven days, and leaves majors to a person; least-privilege tokens, no secret where project code runs; zizmor and CodeQL on the workflows; the integration tests' referees in containers, with a read-only token and no secret mounted or passed into them — veraPDF's image pinned by digest, the Python referees by exact version as built wheels, pdf.js by exact version and its lock, installed without scripts; `adpdf`'s Linux executables linked in images pinned by digest |
| 3 | A tampered release | Low, high | Tests and packs run in jobs without credentials; the release job builds nothing and checks the pack's files against their SHA-256 digests; build provenance attestations on every package, assembly and executable of `adpdf`; the `nuget-stable` reviewer's approval; immutable releases; nuget.org trusted publishing and the reserved `AdCodicem.*` prefix |
| 4 | Leaked credentials | Low, high | No long-lived publishing secret: trusted publishing, Codecov by OIDC, the release App's token minted per run; its key, in this repository, only in `nuget-stable`, readable after approval, but also in the environments of the account's other releasing repositories, which share the App (*Residual risks*); gitleaks in pre-commit and CI; secret scanning with push protection |
| 5 | Workflow injection through pull request metadata or dispatch inputs | Low, high | No `pull_request_target`; the one `workflow_run`, `native-retry.yml`, checks out nothing, takes only the run's id from the event and never re-runs a pull request's run; untrusted values and `inputs.*` reach `run:` through `env:` only; zizmor in the `workflows` check |
| 6 | A vulnerability reported but left unfixed | Low, medium | Private vulnerability reporting, a first answer within 14 days, coordinated disclosure within 90 ([SECURITY.md](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md)) |
| 7 | A hostile document crashes or hangs the host, exhausts its memory, reads out of bounds, or reaches outside the document | High, high | Invariants 4, 5 and 12: every read value bounded, iterative walks, guards on by default; fuzzing on every commit and every night; property tests; referees in containers. The [threat model](threat-model.md) holds each defense and the test that fails if it goes |
| 8 | A package gains a dependency that brings code or native libraries into every application | Low, high | The core depends on nothing but the value objects' contracts, MIT, 95 KB, with no dependency of their own (invariant 1, ADR 65), which `ci.yml` checks in the packed nuspecs; a satellite's dependency needs a decision record ([ARCHITECTURE.md](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/ARCHITECTURE.md), *Dependency policy*) |

## Attack surface and critical paths

Every way untrusted input reaches code that runs with someone's privileges.

| Entry point | Input | Runs with | Critical path and protection |
| --- | --- | --- | --- |
| The public API: `PdfReader.Open`, `OpenAsync` and what reads through them, the validator, `PdfDocument.Save`, the repairer (`IPdfRepairer.Analyze` and `Apply`) | A document's bytes, entirely the attacker's; the path a save writes to, and the directory it may hold temporary files in, the caller's | The calling application's; a save, or a repair, to a path writes a temporary file beside it and replaces the file there; an incremental update past `PdfSaveOptions.IncrementalMemoryLimit` holds the rest of its revision in a temporary file beside that path or in `PdfSaveOptions.TemporaryDirectory`, under a random name, readable by no other user and deleted once closed (unlinked at once outside Windows) | The lexer, the cross-reference reader, the repair, the filters, the validator's walk, the writer: the [threat model](threat-model.md), surface by surface, with the fuzzing campaign and the property tests that reach them; a save to the path the document reads is refused |
| The command line, `adpdf` (`AdCodicem.Pdf.Tool`) | Its arguments and a merge plan, the caller's; the files they name, entirely the attacker's | The user who runs it | Calls the public API above, under the reader's default limits, so the same defenses hold — unless `--no-limits` is given, which reads under `PdfReaderLimits.Unbounded` for a file its user trusts —; text a file holds is written with its control characters escaped (`ToolTextExtensions.Printable`), so a title cannot drive the terminal; an output that replaces its input is written beside it and moved over it once whole; an attached file written out takes the last segment of its name, made safe, never over a file that exists; exit codes from one table |
| Pull requests (`ci.yml`, `lint.yml`, `commits.yml`, `codeql.yml`) | Untrusted code, titles, branch names, commit messages | A read-only token, no secret; `ci.yml`'s `gate` reads the run's jobs (`actions: read`) | No `pull_request_target`; untrusted values through `env:` only; zizmor and CodeQL; `gate`, `pr-title`, `pre-commit`, `workflows` and `CodeQL` required before a merge by both rulesets. `native` and `packages` are skipped only when every changed path is on `native-inputs.sh`'s list of paths without effect, which `gate` accepts; it tolerates only a macOS Arm64 leg the run's jobs show never got a runner, the push to `main` requiring every leg ([ADR 67](adr/0067-native-legs-run-when-a-pull-request-changes-what-they-read.md)) |
| Manual dispatches (`benchmarks.yml`, `benchmarks-comparison.yml`, `fuzz.yml`, `preview.yml`, `release.yml`) | Inputs, from someone with write access | The workflow's token | Inputs reach `run:` through `env:`; `preview.yml` publishes only when the run's ref is `main`, a check in the workflow itself, since its environment also admits `v*` tags ([#178](https://github.com/AdCodicem/AdCodicem.Pdf/issues/178)); `release.yml`'s credentials wait for the `nuget-stable` reviewer |
| Preview (`preview.yml`) | `main`, on a schedule or a dispatch | A one-hour nuget.org key, in `nuget`; the workflow's token with `contents: write`, in the prerelease job | Tests, pack and release notes without credentials (the notes' npm tooling installed without scripts or cache); the publish job runs no project code, checks the digests of the pack's and the native packs' files and the plan, attests, pushes; after the push, the prerelease job runs only `gh`, checks the notes, the attestation bundle and the executables against their digests, and creates the `preview/<version>` tag and the prerelease, never moving a tag or editing a published release |
| Native AOT packs (`pack-native.yml`, called by `ci.yml`, `preview.yml` and `release.yml`) | The commit to pack, whose tool lists the platforms; AlmaLinux 8's image from quay.io and its compiler from AlmaLinux's mirrors; the .NET SDK's Alpine image for Native AOT from mcr.microsoft.com, with packages from Alpine's mirrors | A read-only token, no secret | The commit is the run's or one of its ancestors, checked before it is checked out; a platform it lists is packed only if the workflow's own table names a runner for it, and a listed name is checked for shape first; the images pinned by digest, which Renovate moves; dnf and apk check their repositories' signatures; each package leaves as an artifact, downloaded by id and checked against the digest its own job wrote, before the set is checked whole, attested and pushed |
| Stable release (`release.yml`) | A dispatch on `main`, `dry_run` by default | The release App's token and a one-hour nuget.org key, in `nuget-stable`, after approval | Builds in credential-free jobs; digests checked; approval; attestations; a dry run reaches no credential |
| Nightly jobs (`fuzz.yml`, `remote-corpus.yml`) | Mutated corpus documents; documents fetched from their publishers | A read-only token; `remote-corpus.yml` the cache key | Remote documents pinned by size and SHA-256; the cache encrypted, its key out of every fork's reach ([GOVERNANCE.md](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/GOVERNANCE.md)) |
| `benchmarks-comparison.yml`'s `cli` job, on a dispatch that asks for it | Committed corpus documents; qpdf, mutool, pdftk-java and poppler from Ubuntu's archive, pdfcpu from the Go module proxy, pikepdf from PyPI | A read-only token, no secret | Ubuntu's archive is signed; pdfcpu is built at the version the workflow names, which Go's checksum database verifies; pikepdf and its dependencies pinned by `cli/requirements.txt`, installed without resolution as built wheels; its only output an artifact of timings and counts |
| `remote-corpus.yml`'s `referee-verdicts` job, on a dispatch that asks for it | The remote documents, fetched afresh; the corpus build's referees in `alpine:3.21`, from Alpine's packages and PyPI | A read-only token, no secret | Every Python package pinned by `tests/corpus/build/requirements.txt`, installed without resolution as built wheels; its only output an artifact, of which a pull request takes the remote entries' verdicts alone |
| Issues (`tracking.yml`, on `issues: [opened, edited]`) | An issue's body, from anyone who can open one | The workflow's token with `issues: write` | The job runs only for an issue whose author is an owner, member or collaborator (`author_association`); `sync_tracking.py`, from `main`, reads the bodies through the API, so no body reaches `run:`, and only adds or removes GitHub's dependencies between issues |
| Native retry (`native-retry.yml`, on `workflow_run` of `ci.yml`, `preview.yml` and `release.yml`) | The finished run's id, from the event; the run and its jobs, from the API | The workflow's token with `actions: write`, in its one job | No checkout, no artifact, no cache: no code of the run or of the repository runs. The decision, a jq program in the workflow held by `native-scenarios.sh`, re-runs only `ci.yml` on a push to `main`, `preview.yml` or `release.yml`, never a pull request's run, whose `head_branch` it does not trust alone; only when the one job that did not end well is an `osx-arm64` leg cancelled with no runner and no step, `ci.yml`'s `gate` apart; at most twice; and only if nobody re-ran the run during its fifteen minutes' wait. `dangerous-triggers` is ignored where zizmor raises it, with that reason ([ADR 67](adr/0067-native-legs-run-when-a-pull-request-changes-what-they-read.md)) |
| The Homebrew tap's `update` workflow, in [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap), daily and on dispatch | This repository's latest release, or its latest prerelease while no release exists: its tag, its `osx-arm64` and `linux-x64` executables and their notices | That repository's token: read-only, and `contents: write` in its publish job alone, which writes only the tap | Each file is checked with `gh attestation verify` against the workflow that signs that kind of release, as `SECURITY.md` names it; a tag neither `v*` nor `preview/*`, or a version or a download URL of another shape, stops the run; each URL is pinned to the SHA-256 of the file checked; the formula is installed and tested on macOS and Linux, the macOS executable found unquarantined and its ad hoc signature valid, before it is committed; actions pinned by SHA |
| Renovate | Package registries' metadata | The Renovate App | Seven-day release age; the `main` ruleset's required checks before its merges; majors left to a person |

## Residual risks

- **A solo maintainer reviews their own changes.** Nobody else approves a merge or a release; the rulesets ask for
  no approval, and OSPS Baseline level 3's non-author review (OSPS-QA-07.01) stays out of reach until a second
  maintainer reviews.
- **One account holds every key.** A compromised maintainer account could change the settings, the environments
  and the rulesets; multi-factor authentication is the control.
- **The release App's key is shared.** The App 5993342 serves the account's other releasing repositories, its key in
  each one's environment, and it bypasses the `main` ruleset with *Always allow*: a key leaked from any of them could
  push to this repository's `main` without a pull request or a check ([GOVERNANCE.md](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/GOVERNANCE.md)).
- **The tap's formula is code Homebrew runs, and the tap's `main` takes direct pushes.** `brew install` and
  `brew upgrade` run `Formula/adpdf.rb` as Ruby, and Homebrew checks the SHA-256 it names, not the attestation. The
  tap's `main` has no ruleset: whoever can push there, the maintainer's account, can change what an install runs, not
  only the file it downloads. `gh attestation verify` on the installed executable, as `SECURITY.md` says, detects a
  substituted executable, not what the formula ran.
- **The NuGet restore is not locked** ([#43](https://github.com/AdCodicem/AdCodicem.Pdf/issues/43)): a transitive
  version can change between two restores of the same commit.
- **The compiler of `adpdf`'s glibc executable comes from a mirror, by branch.** The images `pack-native.yml` links in
  are pinned by digest, but clang comes from AlmaLinux 8's repositories as they stand when the pack runs, and
  bash and jq from Alpine's: dnf and apk check the repositories' signatures, and nothing pins the versions. A
  compromised AlmaLinux signing key or build could change an executable that ships; the musl executable's toolchain is
  the SDK image's own, pinned with it.
- **`adpdf`'s executables take a .NET servicing fix only when they are packed again.** They compile the runtime in,
  zlib-ng and the other libraries that read a hostile document included: a fix reaches them with the next preview
  that publishes, the `global.json` bump Renovate proposes being an input of the gate, or with a stable release's
  dispatch. Between a .NET patch and the musl image's bump, that leg links the previous patch; if the patch changed
  .NET's notices, `release-binaries.sh` stops the publish rather than attach one set for both.
- **Some referees are pinned by branch, not by digest.** The `alpine:3.21` image is named by tag and its packages —
  qpdf, poppler, MuPDF, NSS, Python, Node, tzdata — by Alpine's stable branch, which takes security fixes only; the
  Python referees' wheels by exact version, not by hash; pdf.js by exact version and by the hashes its lock records. A compromised mirror could change what judges a test, never what
  ships: the referees run in the integration job, which holds no secret, and in the nightly `Remote corpus` job, whose
  cache key is in the test process's environment but never mounted or passed into a container.
- **The defenses against hostile documents have known gaps**, each listed with its issue under its surface in the
  [threat model](threat-model.md).
