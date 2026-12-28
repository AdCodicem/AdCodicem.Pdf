# AdCodicem.Pdf — working frame

A **.NET 11 / C# 15** NuGet library (MIT) that **generates PDF from HTML** and **manipulates existing
PDF documents**, under a standing requirement of frugal CPU and memory use.

## How to approach a session

Read these, in this order, and nothing else:

1. **this file** — the invariant frame;
2. **`docs/status.md`** — where the project stands and what is in flight (its history is `docs/journal.md`, read
   only when a past decision's reason is needed);
3. **the current milestone file** in `docs/milestones/` — the detailed specification of the work;
4. **the current milestone's open issues** on GitHub, through the GitHub tools — its slices, and the debt
   filed under it. The rest of the known debt is the open issues labeled `debt`.

**A milestone's review is the exception** (ADR 46): the session started with `/milestone-review Mxx` worked on
none of the milestone, and its reading list and order are `docs/milestone-review.md`'s, not the list above.

Load `docs/architecture.md` only when touching a boundary between layers, and `docs/adr/` only
when considering reversing a settled choice. `docs/roadmap.md` places a milestone in the whole; it is not
a daily working document. `docs/corpus.md` is required reading before closing any milestone; `docs/corpus-contributions.md` says
what documents are still wanted and how they arrive; `docs/corpus-sources.md` says where the third-party ones came from and
why most other libraries' corpora could not be used; `docs/releasing.md` covers packaging and publishing.
`docs/threat-model.md` is required reading before opening or widening a surface a hostile input reaches —
a parser, a decoder, a resource loader —, and is completed in the same change (#135 writes its first version).

**Questions to the maintainer go through the `AskUserQuestion` tool**, never as prose at the end of a message: each
question with its options, the recommended one first and marked so, and what each implies. Up to four questions a
call; more take several calls.

At the end of every session: update `docs/status.md` (actual state, not intentions), add a short entry to
`docs/journal.md` (about thirty lines; the detail goes in the pull request's body), tick the milestone checklist,
open an issue labeled `debt` for anything found and left, commit (signed off), push, and name in the pull request the issues it
closes (`Closes #58`, one per line). **When a pull request is ready for the maintainer's review**, notify the maintainer
on the Claude app (`PushNotification`), naming the pull request, once.

**A batch of M02's step 4 follows the `batch` skill** (`.claude/skills/batch/SKILL.md`), and every pull request's
review follows ADR 54: a finding's severity comes from its effect and from whether real files have its input; the
review rounds stop at the first one with no blocker and no major, at the eighth at the latest; a batch pays at most six
issues and about 1,000 changed lines of code in `src/`.

## What the library is — and is not

- A **fully managed** HTML → PDF engine: no Chromium, no wkhtmltopdf, no external process.
- A **reader/writer pair** able to open imperfect third-party files without loading them into memory.
- It does **not** chase browser fidelity: no JavaScript, no animation, no rendering of arbitrary web
  pages. It targets **business documents** — invoices, reports, contracts, case files.

## Settled decisions — do not relitigate

Each is an Architecture Decision Record in [`docs/adr/`](docs/adr/), with its context, its rejected
alternatives and what would reopen it. The identifiers below are the ones commit messages cite.

| # | Decision |
|---|----------|
| D01 | Fully managed rendering: AngleSharp (HTML5 parsing) → our own CSS engine and layout → our own PDF writer |
| D02 | Full scope: generation **and** manipulation (assembly, content, extraction, forms, security, optimization) |
| D03 | Target content: business documents plus a chosen subset of modern CSS (flex, simple grid, SVG, paged media) |
| D04 | SkiaSharp and HarfBuzzSharp allowed — in `AdCodicem.Pdf.Html` (and Skia in `.Rendering`, ADR 43), never in the core |
| D05 | We write the PDF writer ourselves: full control over compression, conformance and streaming |
| D06 | Designed in from the start: headers/footers/numbering/links/bookmarks, PDF/A-3 and Factur-X, PDF/UA (tagged) |
| D07 | API: facade plus immutable options plus ASP.NET Core dependency injection |
| D08 | Packaging: a dependency-free core plus satellite packages |
| D09 | Single target `net11.0`, C# 15 (ADR 56, superseding ADR 10) |
| D10 | Fonts: explicit registry, an embedded OFL set, and CSS web fonts fetched on demand (off by default) |
| D11 | CI on GitHub Actions, published to nuget.org |
| D12 | Lazy reading; output either as a full rewrite or as an incremental update |
| D13 | A **tolerant** reader for non-conforming files, with a structured diagnostic report |
| D14 | Full text extraction: positioned glyphs → lines and paragraphs → tables, preferring the tagged structure where it exists |
| D15 | PDF → image rasterization: a satellite package, after the foundations |
| D16 | Conformance actively preserved through manipulation, plus a built-in PDF/A and PDF/UA validator |
| D17 | Signing: space reserved in the writer (incremental update, existing signatures preserved); PAdES in M26 and M27 |

First business priority after the foundations: **assembling case files** (generated pages plus
third-party PDFs, table of contents, bookmarks, continuous pagination).

## Architecture invariants — not negotiable

1. **The core `AdCodicem.Pdf` has no dependencies**, neither NuGet nor native, but the runtime contracts of
   `AdCodicem.ValueObjects` (ADR 65), and stays compatible with Native AOT and trimming. The core is two packages
   (ADR 64): `AdCodicem.Pdf.Abstractions`, which depends on `AdCodicem.ValueObjects.Abstractions` alone, and
   `AdCodicem.Pdf`, which depends on the abstractions, at exactly its own version, and on the same contracts.
2. **Nothing loads a whole document into memory.** Objects are read lazily, output is written forward-only,
   and memory follows the heaviest page rather than the size of the file.
3. **No allocation in hot loops** — parsing, layout, writing: `Span<T>`, `ArrayPool<T>`, reused buffers.
   No LINQ, no `string.Split`, no closures, no boxing on those paths. Elsewhere, readability wins.
4. **Everything read from a third-party file is hostile.** No allocation sized by a value from the file
   without a checked bound, no unbounded recursion, no loop whose exit depends on an offset that was read.
   A malformed PDF produces a diagnostic, never a crash and never a denial of service — under the limits in
   force, which are on by default (invariant 12).
5. **Anomalies go into `PdfDiagnostics`**, not into a logger and not into an exception, as long as reading
   can continue. Exceptions are for what makes the operation impossible, and for a guard reached when the
   caller asked for one (`PdfReaderOptions.ThrowOnLimit`).
6. **Determinism**: same inputs, same bytes out. The only permitted sources of variation are supplied
   explicitly by the caller (creation date, document identifier, the entropy source of encryption).
7. **Conformance**: PDF/A and the tagged structure are preserved, or their loss is reported explicitly.
   Never a silent break.
8. **Public type safety**: the public API is immutable by default, with no mutable static state.
   A `PdfDocument` is not thread-safe; a rendering engine is.
9. Every feature ships **with its tests**. Every optimization ships **with its benchmark**.
10. **No milestone closes on synthetic files alone.** Each one is accepted against real documents from
    `tests/corpus`, under the rules in `docs/corpus.md`.
11. **No milestone closes without both test levels and updated documentation.** Unit tests for the
    behavior, integration tests for anything an independent tool must confirm, and the documentation
    site brought in line with what now exists. Code without either is unfinished, not ahead of schedule.
12. **Every PDF valid under ISO 32000 is readable.** A bound a valid file can exceed is a guard: on by
    default, reported under its own `limit.*` code when reached, with a message that names the
    `PdfReaderLimits` property that lifts it. A bound only an invalid file reaches stays an internal
    constant, with the reason no valid file reaches it written where it is declared. A new bound is
    classified when it is added (ADR 34).

## Development environment

Claude Code web sessions: the .NET SDK is not preinstalled. `global.json` pins its feature band, **11.0.1xx**, which CI
and the releases build with, every `actions/setup-dotnet` reading it: the C# compilers of two bands write some methods differently, and what the runtime inlines
follows (#374, #463), so a session that compiled with another band would measure what does not ship. The
`SessionStart` hook (`.claude/scripts/setup-dotnet.sh`) installs `dotnet-sdk-10.0` from the Ubuntu archive for its
native libraries — the archive of 24.04 has no .NET 11 —, refreshing the package index when the container's is too old to
install from (#234), then the latest 11.0.1xx through Microsoft's `dotnet-install.sh` from `builds.dotnet.microsoft.com` into `~/.dotnet`, linked from
`/usr/local/bin`. Microsoft's hosts have been blocked by the network policy before; where the band cannot be
installed nothing builds, `global.json` refusing the archive's .NET 10 SDK. nuget.org is reachable and `dotnet restore`
works. If the band is missing: `curl -fsSL https://builds.dotnet.microsoft.com/dotnet/scripts/v1/dotnet-install.sh |
bash -s -- --channel 11.0.1xx --install-dir ~/.dotnet && ln -sf ~/.dotnet/dotnet /usr/local/bin/dotnet`.

```bash
dotnet build AdCodicem.Pdf.slnx -c Release
dotnet test --solution AdCodicem.Pdf.slnx -c Release          # unit + integration (the latter skip without Docker)
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release -- --filter-not-trait "Category=timing"  # all but the timing collection
dotnet test --project tests/AdCodicem.Pdf.Tests/AdCodicem.Pdf.Tests.csproj -c Release -- --filter-trait "Category=timing" --pre-enumerate-theories off  # that collection alone, as CI's `timing` job
dotnet run -c Release --project benchmarks/AdCodicem.Pdf.Benchmarks -- --filter '*'
dotnet run -c Release --no-build --project tests/AdCodicem.Pdf.InliningCheck   # the rebuild's scan keeps the lexer inlined (#374)

cd docs/website && npm ci && npm run build                          # the documentation site
```

Corpus documents are produced by real generators available in the container — Chromium (Skia backend),
LibreOffice, Python producers from pypi, and the other tools `docs/corpus.md` lists (pdftk-java for form fills
and exchange files, our own engine for its committed renderings) — then committed, so tests never depend on
the network.
The one exception is the remote corpus (ADR 32): documents we may use but not redistribute, or that weigh
over 2 MB, described in `tests/corpus/manifest.json` with origin `remote`, fetched by
`tests/corpus/build/fetch_remote.py`, never committed, and tested by a separate nightly job. See
`docs/corpus.md`.

## Conventions

- **Everything is written in English**, and in **American spelling** (color, catalog, license, optimize):
  code, public API, XML documentation, project documentation, commit messages, diagnostics and exception
  messages. Proper names and quoted text keep their own spelling (ADR 20).
- **The build has no warnings, and keeps none.** `TreatWarningsAsErrors` is on, analysis runs at
  `latest-recommended`, code style is enforced in the build, and XML documentation is required on the
  public API. A rule that is genuinely wrong for this codebase is suppressed **where it fires**, with a
  written justification — never by adding to a global `NoWarn` list.
- One public type per file. `sealed` by default. `internal` until an API is deliberately made public.
- **Every public operation is a service** (ADR 64): an interface `IPdf…` and a sealed implementation built with its
  immutable options, never a static method. Values and their factories, constants, extension methods, a document's
  operations on itself and internal helpers are not services.
- **Every options type has a fluent builder** (ADR 69): `CreateBuilder()`, `ToBuilder()` and `Build()`, chosen verbs rather than
  `With…`, a verb per enumeration value and one each way for a boolean, and a lambda wherever the options are taken. The names
  are public API: the maintainer settles them.
- **An invalid state is not written** (ADR 70). No parameter takes null unless it is optional: what null meant has a name. A type
  that is one thing among several, each with its data, is a C# 15 `union` (cases without a common parent, or shared) or a `closed`
  record (cases all ours), never a kind beside nullable properties; a switch over it has no discard, and a `null` arm for a union.
- **Unsafe code only where a measurement asks for it** (ADR 35): the benchmark or measurement ships with it,
  it stays in a few named types behind a safe API, `AllowUnsafeBlocks` is enabled per project on first use,
  and every unsafe block says in a comment what keeps it in bounds.
- PDF object model types carry the `Pdf` prefix; types internal to the HTML engine do not.
- Tests: **xUnit v3**, **AwesomeAssertions** (`value.Should().Be(…)`), **NSubstitute** for the few real
  seams, **FsCheck** for what must hold over every input rather than over a table of examples,
  **Testcontainers** for integration. A test name states a behavior, not a method.
- Two suites, and the difference is not speed: `tests/AdCodicem.Pdf.Tests` asserts our own behavior;
  `tests/AdCodicem.Pdf.IntegrationTests` asserts what an independent tool says about it, running that
  tool in a container. Shared fixtures live in `tests/AdCodicem.Pdf.TestSupport`.
- Integration tests **skip** when Docker is absent rather than failing, so a sandbox without a daemon
  still gives a usable run. They are not optional in CI.
- **Coverage aims at 100 % of each pull request's patch, as Codecov counts it.** `codecov.yml` is the floor,
  not the aim: 95 % of the lines a pull request changes, and the project's coverage dropping by half a point
  at most, measuring `src/` only. Every member that is not private — public, internal, protected — is covered
  as far as it can be: through a document where one reaches it, otherwise by a test that calls it directly,
  with what no file can produce. A private member, or a member of a private nested type, which a test could
  reach only by reflection, is not tested directly: its callers cover it, or it stays uncovered. A branch the
  compiler adds that no input can take — the default arm of an exhaustive switch expression, a `?.` on a
  value never null — stays partial rather than being rewritten. Code is removed for coverage only when no
  input can reach it — conditions that contradict each other, a dead branch, a member nothing calls —, never
  because no file of the corpus does. A defensive branch stays, covered or not. A public member nothing
  calls is a question for the maintainer, not a removal.
- **Mutation testing is a finite step of every pull request that adds or changes a defense in `src/`, once, after its
  review loop stops** (ADR 53, amended 2026-11-11). A fixed, first-order catalog — negate or drop a condition, shift a
  bound by one, remove a call, return the default, remove one element of a set or one arm of a switch — is run over the
  defenses among the lines the pull request adds or changes: a bound checked before an allocation, a read or a copy; a
  guard's check and its report; a depth or count limit; a visited set; the exit of a loop or a recursion that reads the
  file. In a test that reads the library's code, it runs over the conditions the pull request adds to or changes in that
  test. Each mutant makes one change at one place the code writes it. A survivor is a gap in the tests, not a review
  finding: a test kills it, or it is classed equivalent — no document and no public call tells it apart — or, in a test
  that reads the code, widening, each with a one-line reason a second agent checks, never reopened; one only an input
  no test can build tells apart is filed as `debt`. The tests written to kill survivors are never mutated in their turn.
- **A behavior is written once** (ADR 54): in the XML documentation of the diagnostic code, the rule or the member
  that has it. The user documentation says what a caller can rely on and links the reference; `docs/threat-model.md`
  names each defense, where it lives, its bounds and the test class that holds it, never a test method or a list of
  hand-made shapes; a code comment says why, not which shapes take which branch.
- The documentation site is `docs/website` (Docusaurus). It publishes the user-facing documentation *and*
  `docs/` as they are, so a project document that does not build breaks CI. The user documentation is
  versioned (ADR 31): `docs/website/docs` is the preview; a released line is frozen in
  `docs/website/versioned_docs` by the stable release, and edited there only to correct that release.
- **The user documentation follows Diátaxis** (ADR 47): one mode per page, in its section — `tutorials/`,
  `guides/` (how-to), `reference/` (with the generated API under `reference/api`), `concepts/` (explanation). A page
  that mixes modes is split, and the parts link to each other. A tutorial's code is a sample under `samples/`, and a
  test holds the tutorial's code blocks and outputs to it. A milestone names its pages by section.
- Conventional commits (`feat:`, `fix:`, `perf:`, `docs:`, `test:`, `refactor:`, `build:`, `ci:`) — **these
  decide the version**: semantic-release reads them for every stable release, and the weekly preview for its
  number (ADR 48, ADR 49), so a malformed message produces no release rather than an untidy log. A pull request is
  squash-merged with its title, which the `pr-title` check lints; ready ones may land as one, merged by rebase with a commit
  each (ADR 71), and `pre-commit` lints every commit. `build(pack)` and `docs(readme)` release a patch.
- **Sign off every commit** (`git commit -s`): the `DCO` check refuses a pull request with an unsigned one.
- **A `commit-msg` hook runs commitlint** before each commit (`.claude/scripts/setup-commit-hook.sh`, which `SessionStart`
  runs): what it refuses, a body line over 100 characters most often, is rewritten, never skipped with `--no-verify`.
- Never bump a version or edit `CHANGELOG.md` by hand: semantic-release owns both.
- Merging publishes nothing: previews go out weekly (`preview.yml`), a stable release only by a dispatch of
  `release.yml` approved in `nuget-stable`.
- Actions are pinned by full SHA with a `# vX.Y.Z` comment, never by tag; GitHub refuses a run that is not.
- Dependency updates come from self-hosted Renovate (`renovate.json`, ADR 55); Dependabot raises alerts only.
- Branches: one per session, merged into `main` through a pull request; `main` is protected by the `main` and
  `main-human-gates` rulesets.
- **Tracking lives on GitHub; the roadmap stays the reference.** `docs/roadmap.md` says what the milestones
  are and where each stands, and the `Tracking` workflow mirrors it as GitHub milestones. A milestone's
  slices are issues labeled `slice`, opened when it starts; debt is issues labeled `debt`, filed under the
  milestone that will pay it. **A debt filed under M02 is placed in a batch of its step 4 when it is filed**: an
  existing batch whose code it shares, within six issues, or a new one; `docs/status.md`'s step 4 list records it, and
  the issue's body names the batch. A milestone's last slice is its adversarial review, labeled `review` as well, whose
  findings are filed with that label too (ADR 46). A session opens, labels and comments on issues freely; an issue closes only
  through a merged pull request that says `Closes #n`. A commit names the issue it advances in its footer
  (`Refs #58`), never in its subject. Older commits cite debt as T01 to T40, mapped in `docs/status.md`.
- **What an issue waits on is written in its body, and GitHub follows.** A line `Blocked by: #55, #56` on the
  issue that waits, or `Blocks: #60` on the one it waits on; a target that is not an issue yet is named in
  words (`Blocks: M03 slice 1`), and the session that opens that milestone's slices writes each slice's number
  in its place. The body is the reference: the `Tracking` workflow adds and removes GitHub's *blocked by*
  relationships to match, so none is set by hand. A milestone closes when all its issues have: what only its
  closing waits on is filed under it, with no relationship; a `help wanted` issue is filed under the first
  milestone it unblocks that has not started.
- **A preview carries no guarantee** (ADR 30): an API no stable release has shipped may be reshaped or
  withdrawn by the next merge. Compatibility is owed between stable releases only.

## OpenSSF claims: keep them true

The project aims at the OpenSSF Best Practices badge, passing and OSPS Baseline level 2. A change that touches
what a claim rests on updates its evidence in the same pull request:

- A GitHub App, collaborator, environment, secret or permission added, changed or removed: `GOVERNANCE.md`.
- A new entry point, network call, workflow trigger or release step: `docs/security-assessment.md`,
  `docs/threat-model.md` when a hostile input reaches it, and `ARCHITECTURE.md` (actors, interfaces).
- A new dependency, registry or license: `ARCHITECTURE.md` (*Dependency policy*).
- A change to releases, support or verification: `SECURITY.md`.
- Never remove or weaken the `DCO` check, `gate`, CodeQL, the attestations, the `nuget-stable` approval, the
  rulesets or private vulnerability reporting without the maintainer's decision, recorded in an ADR.

## Known traps

- PDF is a format of **absolute offsets**: any write that shifts bytes invalidates the cross-reference
  table. Only `PdfWriter` knows positions; no layer above it computes an offset.
- PDF real numbers **admit no exponent notation**. A value the library computes is formatted with an invariant
  `"0.####"`, a matrix's elements a to d, which multiply coordinates, with ten decimals; a value read from a file is written
  back as the shortest decimal that reads back to the same
  `double`, expanded and with a decimal point, so a rewrite never rounds a `/Matrix` nor turns `4.0` into an
  integer.
- A non-ASCII PDF text string must be written as **UTF-16BE with a byte order mark**, or accented text
  breaks in every reader.
- A stream `/Length` may be an **indirect reference**; that is what makes streaming output possible.
- Page attributes (`Resources`, `MediaBox`, `CropBox`, `Rotate`) are **inherited** through the page tree: always
  go through inherited resolution, never read the page dictionary directly.
- A **span kept across an `await`**, in one expression or a `foreach`, compiles under runtime async and reads wrong data
  once the method resumes (#1262). `dotnet build AdCodicem.Pdf.slnx -c Release -p:UseRuntimeAsync=false` refuses it, as
  CI's `spans` job does.
