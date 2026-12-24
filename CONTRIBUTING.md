# Contributing

Thanks for considering a contribution. This project follows GitHub Flow: `main` is always releasable,
work happens on short-lived branches, and every change lands through a pull request, squash-merged but for a group.

## Report a bug or ask for a feature

1. Search the [open issues](https://github.com/AdCodicem/AdCodicem.Pdf/issues) first.
2. Open an issue with the **Bug report** or **Feature request** form:
   <https://github.com/AdCodicem/AdCodicem.Pdf/issues/new/choose>. For a bug, give the package version, what you
   did, what you expected and what happened, the smallest reproduction, and the document that shows it if it can be
   published.
3. Questions go to [Discussions, under Q&A](https://github.com/AdCodicem/AdCodicem.Pdf/discussions/categories/q-a).

A security problem never goes in a public issue, and a malformed document that crashes, hangs or exhausts memory is
one: follow [SECURITY](SECURITY.md).

## Setup

```bash
git clone https://github.com/AdCodicem/AdCodicem.Pdf.git
cd AdCodicem.Pdf
pre-commit install   # or: prek install
```

The SDK is the one `global.json` pins, the .NET 11 SDK, band 11.0.1xx. [pre-commit](https://pre-commit.com/) runs the
hooks of `.pre-commit-config.yaml` before each commit — whitespace, line endings, file size, and gitleaks for secrets —,
then commitlint on its message: a type, a subject, and no line of the body over 100 characters. CI checks the same on
every pull request. If you installed the hooks before commitlint was among them, run `pre-commit install` again.

The integration tests run independent tools — qpdf today, more later — inside containers via
[Testcontainers](https://dotnet.testcontainers.org/). Docker must be running; where it is not, those
tests skip with the reason attached rather than failing, so a machine without a daemon still gives a
usable run.

## Build and test

As CI runs them:

```bash
dotnet restore AdCodicem.Pdf.slnx
dotnet build AdCodicem.Pdf.slnx -c Release --no-restore
dotnet format AdCodicem.Pdf.slnx --verify-no-changes --no-restore
dotnet test --solution AdCodicem.Pdf.slnx -c Release          # unit + integration (the latter skip without Docker)
pre-commit run --all-files

# CI runs the unit tests in two jobs: the timing collection, which measures time and memory and runs alone, and the rest.
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release -- --filter-not-trait "Category=timing"
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release -- --filter-trait "Category=timing" --pre-enumerate-theories off

cd docs/website && npm ci && npm run build                     # the documentation site
```

## The most useful contribution is a document

This library reads files produced by software we cannot run: Word's print driver, Acrobat, a scanner's
firmware, a supplier's ERP. A single real document that breaks something is worth more than a patch.
[`docs/corpus-contributions.md`](docs/corpus-contributions.md) says what is wanted, what to check before
handing anything over, and where it goes — including a private corpus for documents that cannot be
published. Each document still wanted has an issue labeled
[`help wanted`](https://github.com/AdCodicem/AdCodicem.Pdf/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22help%20wanted%22),
and the *Document contribution* issue form offers one. An issue is as public as the repository: never attach
a confidential file to one.

## What is planned, and what is known to be missing

The [roadmap](docs/roadmap.md) is the reference for the milestones and their state, and each is mirrored as a
[GitHub milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestones): the milestone in progress has an
issue per slice of its specification, and known debt is issues labeled
[`debt`](https://github.com/AdCodicem/AdCodicem.Pdf/issues?q=is%3Aissue%20state%3Aopen%20label%3Adebt),
each under the milestone that will pay it. The roadmap's open questions — neither planned nor excluded — are
discussions under [Ideas](https://github.com/AdCodicem/AdCodicem.Pdf/discussions/categories/ideas): saying
there that you need one is what moves it into a milestone.

## Pull request titles and commit messages — Conventional Commits

A pull request is squash-merged, and its title and body become the one commit on `main`. Several that are ready may also
land as one, rebased, with a commit each ([ADR 71](docs/adr/0071-ready-pull-requests-may-land-as-one-rebased.md)): the maintainer groups them.
Versions and releases are generated from those commits, so the title must follow
[Conventional Commits](https://www.conventionalcommits.org/):

```
<type>[optional scope]: <description>
```

| Type | Use for | Releases |
| --- | --- | --- |
| `feat` | a new feature | a minor version |
| `fix` | a bug fix | a patch |
| `perf` | a performance improvement | a patch |
| `build(pack)` | the packages' metadata: what `dotnet pack` writes into them | a patch |
| `docs(readme)` | `README.md`, which every package carries as its readme on nuget.org | a patch |
| `docs`, `refactor`, `test`, `build`, `ci`, `chore`, `style` | everything else | nothing |

A breaking change is marked with `!` after the type, or a `BREAKING CHANGE:` footer, and bumps the minor while
the version is `0.x`, the major after ([ADR 48](docs/adr/0048-one-version-for-every-package-independent-of-dotnet.md)).

```
feat(reader): resolve object streams lazily
fix: stop relocation from recursing into itself
feat!: drop the synchronous Open overloads
```

The `pr-title` check validates the title of every pull request, and is required before a merge: a malformed title
does not look untidy, it silently produces no release. The commits inside a branch are checked too, by `pre-commit`,
which is required as well, so write them the same way: a type, a subject, and no line over 100 characters.

An issue a commit advances is named in its footer, `Refs #58`, not in its subject; the pull request says
`Closes #58` for each issue it completes, one per line, so that the merge closes it.

Merging does not release. A **preview** package is published every week when something that ships has
changed since the last one, and on demand, so a change is installable within days of landing; a stable
release is a deliberate, manual run of the `Release` workflow, approved by the maintainer, and that is what writes
the changelog and the tag. [`docs/releasing.md`](docs/releasing.md) has the detail.

A preview carries no guarantee: an API that no stable release has shipped may be reshaped or withdrawn by
the next merge, and a preview already on nuget.org is not a reason to keep it.

## What a change must carry

The project's [definition of done](docs/roadmap.md) applies to contributions too:

1. **Tests.** Unit tests for the behavior, and its degenerate and hostile cases. Anything an independent
   tool should confirm belongs in the integration suite. Codecov reports on each pull request: 95 % of the
   lines it changes covered, the project's coverage down by half a point at most. That is a signal, not a
   goal — a defensive branch no test reaches stays, and code goes only when no input can reach it.
2. **No new warnings.** The build treats them as errors. A rule that is genuinely wrong here is suppressed
   where it fires, with a written justification — never by a global `NoWarn`.
3. **Documentation.** Public API needs XML comments, and anything a consumer can call needs a page on the
   site under `docs/website/docs` — the preview's documentation, frozen by the next stable release. The site
   follows [Diátaxis](https://diataxis.fr/) ([ADR 47](docs/adr/0047-the-user-documentation-follows-diataxis.md)):
   write each page in one mode and put it in that mode's section — `tutorials/` to teach by doing, `guides/` for
   a task, `reference/` for what a caller looks up, `concepts/` for why —, and link the pages of one subject to
   each other. A tutorial's code lives in a sample under `samples/`, and a test holds the tutorial to it.
4. **The public API has a baseline**, one file per package in `tests/AdCodicem.Pdf.Tests/PublicApi/`, which
   `PublicApiTests` compares with the built assembly. A change to the public API updates it in the same commit: run
   that class with `ADCODICEM_UPDATE_PUBLIC_API=1`, and the baseline's diff shows what a reviewer must look at.
5. **`dotnet format`** before pushing; CI verifies it.
6. **A workflow change pins its actions by commit hash**: `uses: owner/action@<40 hex> # vX.Y.Z`, never
   a tag. A tag is a moving target —
   whoever can write to the action's repository can repoint it at other code, and every run that follows picks
   it up silently. The trailing comment is how Renovate knows which version the hash stands for; it rewrites
   hash and comment together when it updates one.

Dependency updates come from Renovate, configured in `renovate.json`: it proposes a version once it has been public
for seven days ([ADR 55](docs/adr/0055-renovate-replaces-dependabot-for-dependency-updates.md)). Please do not open a
pull request that only bumps a dependency.

## Reading the codebase

Start with [`CLAUDE.md`](CLAUDE.md) — it is the working frame, and it holds the architecture invariants
that are not negotiable, chief among them that nothing loads a whole document into memory and that every
byte read from a third-party file is treated as hostile. [`ARCHITECTURE.md`](ARCHITECTURE.md) maps the
layout; [`docs/adr/`](docs/adr/) records why things are the way they are.

## Sign off your commits (DCO)

Every commit must certify the [Developer Certificate of Origin](https://developercertificate.org):
that you wrote it, or otherwise have the right to submit it under the
project's license. Sign off with `-s`, which adds a `Signed-off-by` line with
your name and email:

```bash
git commit -s -m "fix: handle an empty input"
```

The `DCO` check fails a pull request with an unsigned commit. To sign off
the commits of a branch already pushed:

```bash
git rebase --signoff origin/main
git push --force-with-lease
```

Commits made by the project's GitHub Apps (Renovate, the release App) are
exempt; merges made in GitHub's interface are signed off by GitHub.

## Pull requests

1. Branch from `main`, keep the change focused: one logical change per pull request.
2. Make sure `dotnet test --solution AdCodicem.Pdf.slnx -c Release` is green and the build has no warnings.
3. Give it a Conventional Commit title, and sign off every commit.
4. Open the PR; its template asks for the rest.
