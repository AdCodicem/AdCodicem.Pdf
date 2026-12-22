# Governance

AdCodicem.Pdf is run by a single maintainer. This page says who can change what, who holds access to each
sensitive resource, and how decisions are made.

## Members and roles

| Member | Role | Responsibilities |
| --- | --- | --- |
| [@AdCodicem](https://github.com/AdCodicem) | Maintainer, repository admin | Reviews and merges pull requests, approves stable releases, triages issues and vulnerability reports, owns the repository settings, the environments and the GitHub Apps |
| Contributors | Anyone opening an issue, a discussion or a pull request | Follow [CONTRIBUTING](CONTRIBUTING.md), and sign off their commits (DCO) |

## Access to sensitive resources

| Resource | Who has access |
| --- | --- |
| Repository administration, rulesets, settings | @AdCodicem, the only admin (multi-factor authentication required). The Admin role bypasses the rulesets through a pull request only |
| `nuget-stable` environment (stable releases): required reviewer, deployments from `main` and `v*` tags, the secret `RELEASE_APP_PRIVATE_KEY` and the variable `RELEASE_APP_CLIENT_ID` | @AdCodicem, the required reviewer. The key is readable only by `release.yml`'s release job, once the reviewer has approved the run |
| `nuget` environment (weekly previews): deployments from `main` and `v*` tags, no reviewer, no secret. No workflow deploys from a tag; the maintainer kept `v*` on 2026-12-05. What keeps a preview on `main` is `preview.yml`'s own ref check ([#178](https://github.com/AdCodicem/AdCodicem.Pdf/issues/178)) | `preview.yml`'s publish job |
| Tags and GitHub Releases: `v*` and the stable releases; `preview/*` and the prereleases | For `v*`, `release.yml`: the release GitHub App below tags and drafts, and the provenance job attaches the attestation and `adpdf`'s Native AOT executables, and publishes. For `preview/*`, `preview.yml`'s prerelease job, the one job of that workflow whose token may write (`contents: write`), after the push to nuget.org. It creates a tag and a prerelease, never moves or deletes one, and runs no npm package or project code |
| The Homebrew tap, [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap): a public repository of its own, whose `Formula/adpdf.rb` installs `adpdf`'s executables | @AdCodicem, its only admin, who pushes to its `main` directly: it has no ruleset. Its `update` workflow commits the formula to its `main` with that repository's own token, `contents: write` in its publish job alone (no App, no secret), once every file is checked against this repository's attestations and the formula installed and tested. Nothing in this repository writes to it |
| The Scoop bucket, [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket): a public repository of its own, whose `bucket/adpdf.json` installs `adpdf`'s Windows executable | As the tap: @AdCodicem, its only admin, who pushes to its `main` directly, with no ruleset; its `update` workflow commits the manifest with that repository's own token, `contents: write` in its publish job alone (no App, no secret), once every file is checked against this repository's attestations and the manifest installed and tested. Nothing in this repository writes to it |
| The container image's package, `ghcr.io/adcodicem/adpdf`, linked to this repository: public once the maintainer has made it so after its first push, and pushed to by the repository's workflows alone | @AdCodicem, who owns it and its settings. `preview.yml`'s and `release.yml`'s image-push jobs, the one job of each whose token may write to the registry (`packages: write`), after the push to nuget.org: they push the archive their image job checked, never a version the registry has, move `latest` and `<major>.<minor>` only to a stable version, attest the digest, and build and run nothing |
| `github-pages` environment: deployments from `main` | `docs.yml`, called by `preview.yml` and `release.yml` |
| `copilot` environment: no protection rule, no secret | Created by GitHub for the Copilot coding agent; nothing in the repository's workflows deploys to it |
| Release GitHub App, ID 5993342, shared by the account's releasing repositories (the stable release's changelog commit, its tag, the draft GitHub Release) | Installed on this repository and the account's other releasing repositories, owned by @AdCodicem; on the `main` ruleset's bypass list, and exempt from `main-human-gates` |
| Renovate GitHub App, ID 5953776 (dependency updates, self-hosted) | Installed on this repository; its private key lives in the maintainer's private `AdCodicem/renovate` runner, never in this repository. It merges a non-major update itself once the `main` ruleset's checks pass, and is exempt from `main-human-gates` |
| Codecov GitHub App (coverage reports on pull requests) | Installed on this repository; uploads authenticate by OIDC, with no stored token |
| nuget.org: the `AdCodicem` account, the reserved `AdCodicem.*` prefix, two trusted publishing policies (`preview.yml` in `nuget`, `release.yml` in `nuget-stable`) | @AdCodicem. No API key exists: each push exchanges the job's OIDC token for a key valid one hour ([ADR 25](docs/adr/0025-trusted-publishing-rather-than-an-api-key.md)) |
| Repository secret `REMOTE_CORPUS_CACHE_KEY` | `remote-corpus.yml` only, which runs on its schedule and on dispatch, never on a pull request |
| Re-running a workflow run's failed jobs (`actions: write`) | `native-retry.yml`'s one job, on `workflow_run`, for a run of `ci.yml` on a push to `main`, `preview.yml` or `release.yml` whose `osx-arm64` leg GitHub never gave a runner; at most twice a run. It checks out and runs nothing of the repository ([ADR 67](docs/adr/0067-native-legs-run-when-a-pull-request-changes-what-they-read.md)). `ci.yml`'s `gate` reads the run's jobs (`actions: read`) |
| Private vulnerability reports and security advisories | @AdCodicem |

No other person has write access. Access is reviewed when this page changes.

## Granting access

Before anyone receives write access, admin rights, a reviewer role on an environment, or access to a secret, the
maintainer reviews them: a history of accepted contributions, an account with multi-factor authentication, and a
stated need. Access is granted at the lowest role that meets that need, recorded in the table above in the same pull
request, and removed when it is no longer used. GitHub Apps follow the same rule: only the permissions they use,
installed only on the repositories they serve.

## Secrets and credentials

- **Storage**: secrets live in GitHub environment secrets, behind `nuget-stable`'s reviewer, apart from the one repository secret
  below, and never in files, issues or logs.
  gitleaks, in pre-commit and its CI job, and GitHub's push protection refuse a commit that contains one.
- **The one repository secret**: `REMOTE_CORPUS_CACHE_KEY` encrypts the remote corpus that `remote-corpus.yml` keeps in
  the Actions cache ([ADR 32](docs/adr/0032-documents-that-cannot-be-redistributed-are-fetched-on-demand.md)). A pull
  request's run can restore what its base branch cached, a fork's included, so the cache is stored as ciphertext; the
  key is a repository secret because no fork's run receives one. It publishes nothing and grants no write access.
- **Access**: only the jobs that need a secret run in its environment, and no job that restores, builds or tests
  project code holds one. The release job builds nothing: it checks the pack job's files against their digests.
- **Preference**: no long-lived secret where an alternative exists: nuget.org trusted publishing, Codecov by OIDC,
  short-lived GitHub App tokens minted per run.
- **Rotation**: GitHub App private keys are rotated every 12 months, and at once when a leak is suspected or a person
  with access leaves: create the new key, update the environment secret, run the workflow, then delete the old key.
  The release App is shared by the account's releasing repositories: its new key goes into each one's environment
  before the old key is deleted.
  `REMOTE_CORPUS_CACHE_KEY` is replaced the same way; the next run then fetches the corpus again.

## Decisions

The maintainer decides. Decisions that are hard to reverse are recorded as
[Architecture Decision Records](docs/adr/README.md) in `docs/adr/`. A record changed later carries a dated amendment
in its *Status*, or is superseded by a new record; its body stays as the decision was taken. Proposals and questions
are welcome in issues and [Discussions](https://github.com/AdCodicem/AdCodicem.Pdf/discussions).

## Continuity

There is no second admin. The code is under the [MIT license](LICENSE), and the history, the decision records, the
specifications and the test corpus are all in this public repository, so anyone can fork the project and carry it on.
