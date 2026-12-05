# 55. Renovate replaces Dependabot for dependency updates

Date: 2026-11-30

## Status

Accepted on 2026-11-30, by the maintainer, with the repository-standard upgrade that brings it in. It supersedes the
section *Dependabot follows the same lines* of [48](0048-one-version-for-every-package-independent-of-dotnet.md),
whose other decisions stand: the release age it set is kept, and what it said would come with the first satellite
that ships a dependency now comes as a Renovate rule.

Amended on 2026-12-05, as the maintainer chose after M02's review (`docs/reviews/M02.md`, R-55): the `main` ruleset
requires the `CodeQL` check as well, so Renovate's updates wait on it too. CodeQL's advanced setup (`codeql.yml`)
analyzes a GitHub App's pull requests, unlike Dependabot's, so the check passes for them. The decision is unchanged.

## Context

Dependabot has proposed every update since the repository began: `dependabot.yml` with a week of cooldown per
ecosystem, and `dependabot-auto-merge.yml` queuing what `dependabot/fetch-metadata` classified as a patch or a minor
(ADR 48, #196). The same upgrade puts `main` under two layered rulesets: `main`, which every change meets, the
`CodeQL` check among its required checks, and `main-human-gates`, which adds for people a branch up to date with
`main`, the same checks strict. A bot
that merges unattended has to be exempt from the second, and Dependabot cannot be:

- the auto-merge a workflow enables runs as `GITHUB_TOKEN`, which no ruleset's bypass list can name (#41 met the same
  limit for the release);
- Dependabot never rebases a branch that is only behind `main`, so under the "up to date" rule its pull requests would
  wait for a person;
- CodeQL leaves Dependabot's pull requests unanalyzed on purpose, so a required `CodeQL` check would never pass for
  them;
- its `Bump <dependency> from <a> to <b>` subjects are not Conventional Commits, and `commitlint.config.mjs` carried an
  exception for exactly that subject (#196).

A GitHub App is an identity a ruleset can exempt. The maintainer runs Renovate as one, self-hosted from the private
`AdCodicem/renovate` repository, with the shared presets of the public
[AdCodicem/renovate-config](https://github.com/AdCodicem/renovate-config).

## Decision

**We will take every dependency update from self-hosted Renovate, configured in `renovate.json`, and keep Dependabot
for its security alerts only.**

- **Seven days of release age.** `minimumReleaseAge: "7 days"` holds every update until the version has been public a
  week, ADR 48's cooldown, so that a broken or compromised release has time to be pulled first. The shared preset sets
  three days; this repository keeps seven. A vulnerability fix skips the delay: Renovate reads Dependabot's alerts and
  opens it at once.
- **Grouped by ecosystem** (`github>AdCodicem/renovate-config:groups-ecosystem`): one pull request for each
  ecosystem's non-major tooling updates — the actions, the pre-commit hooks, the npm release tooling, the NuGet
  packages —, the documentation site's in a group of its own, and Microsoft.Testing.Platform's packages kept on one
  release line. A major, a vulnerability fix, and an update of a dependency a package ships each keep a pull request
  of their own.
- **The commit type follows what ships.** An update of a dependency a package ships is `fix(deps)`, which releases a
  patch, so a security fix reaches the people who reference the package. Everything else is `build(deps)`, which
  releases nothing. Today no package ships a dependency (invariant 1), so every update is `build(deps)`: the NuGet
  packages, the SDK in `global.json` and the local tools are tests, benchmarks and tooling, and the documentation
  site ships in no package. The first satellite that ships one, `AdCodicem.Pdf.Html` or `AdCodicem.Pdf.AspNetCore`,
  adds the rule that titles its updates `fix(deps)` in the same change.
- **Majors are left to a person.** Minor, patch, digest, pin and lock file updates merge unattended once the `main`
  ruleset's checks pass; Renovate merges them itself, as the App `main-human-gates` exempts. A major waits for someone
  to read its notes, a new .NET SDK major above all, which goes with a framework upgrade. A new major of a framework a
  package ships is supported by a decision — a floor, a target framework (ADR 48) —, never by a merge. `engines.node`
  is a support policy, never changed by the bot.
- **Dependabot keeps the alerts.** `dependabot.yml` and `dependabot-auto-merge.yml` go; its version and security
  updates are turned off in the settings, its alerts stay on, and the Security tab still lists them.
- **Subjects pass the commit check as they are.** Renovate writes Conventional Commits, so `commitlint.config.mjs`
  loses its exception for Dependabot's subject.

## Rejected alternatives

- **Keeping Dependabot under the new rulesets.** Its pull requests would wait for a person at every behind-`main`
  branch and every `CodeQL` check, and its auto-merge could not be exempted.
- **Keeping Dependabot and dropping the human gates.** The gates are what a person's change has to meet; removing
  them to suit a bot weakens every merge.
- **The Mend-hosted Renovate App.** Free, but it holds write access from outside the account, runs one job at a time
  and visits a repository every few hours; the self-hosted runner keeps the App's key in the account and its schedule
  in the maintainer's hands.
- **The shared preset's three days of release age.** ADR 48 chose a week for a library that runs in other people's
  services; the upgrade gave no reason to shorten it.

## Consequences

`docs/releasing.md`'s settings name the Renovate App, exempt from `main-human-gates`, instead of Dependabot on the
bypass list. `CONTRIBUTING.md`, `ARCHITECTURE.md` (*Dependency policy*), `GOVERNANCE.md` and the threat model say
Renovate where they said Dependabot. The pinned actions' `# vX.Y.Z` comments are what Renovate reads, as Dependabot
did.

The runner, its App and the shared presets live outside this repository, in the maintainer's account. A change to the
presets reaches this repository at Renovate's next run, without a pull request here.

When the first satellite ships a dependency, `renovate.json` gains its `fix(deps)` rule, and the framework-major rule
ADR 48 deferred, in the change that adds the dependency.
