# Architecture

Where to start reading. The reasoning behind the shape is in [`docs/adr/`](docs/adr/); the detailed
design is in [`docs/architecture.md`](docs/architecture.md); the working frame every contributor should
read first is [`CLAUDE.md`](CLAUDE.md).

## Layout

```
src/
  AdCodicem.Pdf.Abstractions/  the core's contracts: service interfaces, IPdfDocument, object model, options, reports,
                            diagnostics, the value objects. Depends on AdCodicem.ValueObjects' contracts alone.
  AdCodicem.Pdf/            the core's implementation: reader, writer, pages, validation rules, repair, the services
                            and their registration. Depends on the abstractions, at its own version.
  AdCodicem.Pdf.Tool/       adpdf, the command-line tool: a .NET tool, Native AOT per platform and framework-dependent
                            elsewhere, over the core, the barcodes and the fonts, with its own argument parser
  AdCodicem.Pdf.Fonts/      the Liberation fonts, compressed, and what registers them. Depends on the abstractions.
  AdCodicem.Pdf.Barcodes/   barcodes: their encoders, and what draws them on a canvas. Depends on the abstractions.
  AdCodicem.Pdf.Html/       the HTML engine: documents parsed by AngleSharp, laid out and drawn. Depends on the abstractions
                            and the core, at its own version, and on the fonts.
  AdCodicem.Pdf.Hyphenation/  where words may be cut, by the patterns of seven languages and any the caller gives. Depends on
                            the abstractions alone.
tests/
  AdCodicem.Pdf.Tests/              unit tests — our own behavior
  AdCodicem.Pdf.Html.Tests/         unit tests of the HTML engine
  AdCodicem.Pdf.IntegrationTests/   integration tests — what independent tools say about it, in containers, and one
                                    corpus sweep of the validator's independence from read order (ADR 50)
  AdCodicem.Pdf.TestSupport/        shared fixtures, the corpus manifest reader
  corpus/                           442 committed documents from many producers, five copies damaged on purpose
                                    among them, and 242 remote ones fetched by a script, never committed
benchmarks/                 BenchmarkDotNet; run on demand, never on every push
tools/
  AdCodicem.Pdf.Arlington/  generator of the Arlington tables, and the model it reads, vendored with a lock;
                            run by hand, checked by a unit test, never packed
  AdCodicem.Pdf.UnicodeTables/  generator of the tables of scripts, composition, directions and line breaks, and the files of the Unicode
                            Character Database it reads, vendored; run by hand, checked by a unit test, never packed
  AdCodicem.Pdf.Gs1Dictionary/  generator of the table of GS1's Application Identifiers, and the files of GS1's Barcode Syntax
                            Dictionary it reads, vendored; run by hand, checked by a unit test, never packed
  AdCodicem.Pdf.HyphenationPatterns/  generator of the hyphenation patterns, and the files of hyph-utf8 it reads, vendored with
                            their notices; run by hand, checked by a unit test, never packed
  liberation-fonts/         the script that compresses the Liberation fonts of a release, run by hand
samples/                    runnable examples referencing src/ directly
docs/                       project documents, and the Docusaurus site under docs/website
```

## The two paths

Reading and writing share one object model, on purpose: adding a generated page to an existing document
is then the ordinary composition of the two, not a special case.

```
HTML ─▶ parse ─▶ CSS cascade ─▶ box tree ─▶ layout ─▶ pagination ─┐
                                                                  ├─▶ object model ─▶ writer ─▶ bytes
existing PDF ─▶ lexer ─▶ xref ─▶ lazy objects ─▶ manipulation ────┘
```

Today the lower path is built: the reader indexes a file, resolves objects on demand, repairs what is
wrong for reading and reports it; the repairer (`IPdfRepairer`) turns that recovery and the validator's findings into a
plan of remedies and writes the repaired file with a report of what was changed and lost. The upper path is being built by M12
([`docs/milestones/M12.md`](docs/milestones/M12.md)): it reads HTML and CSS, and lays out and draws the blocks and the text of a document, without images or tables yet.

## The three rules that shape everything else

1. **The core depends on nothing** — no native library, and no NuGet package but the 95 KB of contracts its value
   objects call (ADR 65). It is what keeps it AOT-friendly and deployable anywhere.
2. **Nothing loads a whole document.** Memory follows the heaviest page, not the size of the file.
   Indexing a thousand-page document costs a few hundred kilobytes.
3. **Every byte from a third-party file is hostile.** No allocation sized by a value read from the file
   without a checked bound, no unbounded recursion, no loop whose exit depends on an offset. A malformed
   PDF produces a diagnostic, never a crash. A bound that a valid file can exceed is an option, on by
   default, so that every valid PDF can still be read (ADR 34).

The rest — the layering, the conformance strategy, the threading model — follows from those, and is
written out in [`docs/architecture.md`](docs/architecture.md).

## Actors and actions

| Actor | What it does | With what rights |
|---|---|---|
| A person or a script that runs `adpdf` | Runs a verb over files it names — `info`, `validate`, `repair`, `pages`, `merge`, `collate`, `images`, `stamp`, `bates`, `normalize`, `impose`, `barcode`, `qrbill`, `outline`, `split`, `unpack`, `attachments`, `annotations`, `flatten`, `layers`, `fonts` — and reads the exit code, the text or the JSON | Its own: the tool reads the files it is given, writes only the output it is told to — a file, or for `attachments extract` and `split` the files in a directory, or an archive of them —, but for the members `unpack` decodes to files of the temporary folder, removed as it ends, and opens no socket |
| An application that references a package | Calls the public API: opens, validates and reads documents, in its own process | Its own: the library starts no process, opens no socket and reads no file it was not given |
| The maintainer, [@AdCodicem](https://github.com/AdCodicem) | Reviews and merges pull requests, approves stable releases, owns the settings | Repository admin; the `nuget-stable` reviewer ([GOVERNANCE.md](GOVERNANCE.md)) |
| A contributor | Opens issues, discussions and pull requests, signed off (DCO) | Read access; a fork's pull request runs CI with a read-only token and no secret |
| `ci.yml`, `lint.yml`, `codeql.yml` | Build, test, lint and analyze every pull request and every push to `main`; `gate` sums up `ci.yml`, and on a pull request reads the run's jobs to tolerate a macOS Arm64 leg GitHub never gave a runner ([ADR 67](docs/adr/0067-native-legs-run-when-a-pull-request-changes-what-they-read.md)) | A read-only token; `gate`, `actions: read` as well; Codecov's upload by OIDC |
| `preview.yml` | Publishes a preview to nuget.org weekly, when a package input changed, tags it `preview/<version>` with a GitHub prerelease carrying its notes, `adpdf`'s executables and its Linux packages, pushes its container image to GHCR, then redeploys the site | Its publish job alone, in the `nuget` environment, gets a one-hour nuget.org key by trusted publishing; its prerelease job alone, after the push, gets the workflow's token with `contents: write`, and runs only `gh`; its image-push job alone, after the push, gets it with `packages: write`, and runs only skopeo and the attestation |
| `release.yml` | Publishes a stable release when the maintainer dispatches it and approves it | Its release job, in `nuget-stable`, after approval: the release App's token and a one-hour nuget.org key; its image-push job, after the release job, the workflow's token with `packages: write` |
| `pack-native.yml` | Packs `adpdf`'s Native AOT packages, one runner per platform the packed commit lists, the Linux ones in a pinned container; in `ci.yml`, also checks each executable against the .NET tool. Called by `ci.yml`, `preview.yml` and `release.yml` | A read-only token; no secret |
| `native-retry.yml` | On `workflow_run`, when a run of `ci.yml` on a push to `main`, of `preview.yml` or of `release.yml` ended with its `osx-arm64` leg never given a runner, re-runs its failed jobs about fifteen minutes later, at most twice ([ADR 67](docs/adr/0067-native-legs-run-when-a-pull-request-changes-what-they-read.md)) | `actions: write` alone, in its one job; checks out and runs nothing of the repository |
| `docs.yml` | Builds and deploys the documentation site, called by `preview.yml` and `release.yml` | The `github-pages` environment |
| `scorecards.yml`, `fuzz.yml`, `remote-corpus.yml`, `systems.yml`, `benchmarks*.yml`, `tracking.yml`, `stale.yml` | Measure the supply chain, fuzz the reader, test the remote corpus and, on a dispatch that asks for it, record the referees' verdicts on it, run the HTML engine's suite on Windows and macOS, run benchmarks, mirror the roadmap's milestones and labels and, on every issue a collaborator opens or edits, bring GitHub's dependencies between issues in line with the bodies' `Blocked by` and `Blocks` lines, mark stale issues and pull requests | No permission at the top (`scorecards.yml`: `read-all`), apart from those each job names; `tracking.yml`'s jobs `issues: write` |
| The Homebrew tap's `update` workflow, in [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap) | Every six hours, checks the latest release's executables and notices against their attestations, writes `Formula/adpdf.rb`, installs and tests it on macOS and Linux, and commits it to the tap | That repository's token, `contents: write` in its publish job alone; none in this repository, which it only reads |
| The Scoop bucket's `update` workflow, in [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket) | Each day, checks the latest release's Windows executable and notices against their attestations, writes `bucket/adpdf.json`, installs it with Scoop on Windows, runs it, and commits it to the bucket | That repository's token, `contents: write` in its publish job alone; none in this repository, which it only reads |
| The release GitHub App | Commits the changelog and the frozen documentation, tags the release, drafts the GitHub Release | On the `main` ruleset's bypass list |
| The Renovate GitHub App, self-hosted | Opens dependency updates and merges the non-major ones once the checks pass | Exempt from `main-human-gates`; meets the `main` ruleset |
| The Codecov GitHub App | Reports coverage on pull requests, as `codecov[bot]` | Its installation on this repository |

## External interfaces

- **The public .NET API** of the packages, documented on the [documentation site](https://adcodicem.github.io/AdCodicem.Pdf/), its reference generated from the XML documentation.
  Its inputs are bytes, streams and file paths the caller hands over, and every byte of a document is hostile
  (invariant 4, [`docs/threat-model.md`](docs/threat-model.md)); a stream `PdfReader.OpenAsync` reads asynchronously,
  and the long operations take the caller's `CancellationToken` and `IProgress<PdfProgress>`
  ([ADR 61](docs/adr/0061-long-operations-take-a-token-and-report-their-progress.md)). Its outputs are objects,
  diagnostics and bytes written forward-only: to a stream the caller owns, or, through `PdfDocument.Save(path)` and
  `IPdfRepairer.Apply(plan, path)`, which saves through the same path, to a
  temporary file the library creates in the target's directory and moves over the target once whole, replacing a file
  there, deleted on failure. An incremental update whose revision passes `PdfSaveOptions.IncrementalMemoryLimit` holds the
  rest in a temporary file in that directory, or in the one `PdfSaveOptions.TemporaryDirectory` names, deleted once closed;
  saved to a stream with no directory named, it holds the revision in memory. The registration for dependency injection (`AddAdCodicemPdf`, [ADR 64](docs/adr/0064-every-service-is-an-interface-and-an-implementation.md))
  also reads the options from a configuration section the application hands over: its own settings, trusted, of which
  a key the options do not have is refused rather than ignored.
- **An outline's JSON and a map of Bates numbers'** (`PdfOutline` and `PdfBatesMap`, `ToJson`, `WriteJson` and `FromJson`), which follow
  published schemas: the text read may come from anywhere, and is checked as a document is, an outline's bounded as well.
- **The `adpdf` command line** ([reference](https://adcodicem.github.io/AdCodicem.Pdf/reference/tool)): its
  arguments, a barcode specification among them, and a plan of `merge` or `stamp` are the caller's, the files they name hostile like any document; it calls the public API above and nothing
  else. Its outputs are the standard output — text, or JSON following a published schema —, the standard error, the
  exit code from one documented table, and, for `repair`, the file `-o` names, written beside it and moved into place.
- **No network, no process, no file it was not given.** The core opens no connection and resolves no reference in a
  document to a resource on the machine. The HTML engine opens no connection either, and loads resources deny-by-default:
  from the folders, the assemblies and the resolvers the application allows
  ([ADR 38](docs/adr/0038-the-html-engine-loads-resources-deny-by-default.md)).
- **nuget.org** receives the packages, by trusted publishing ([ADR 25](docs/adr/0025-trusted-publishing-rather-than-an-api-key.md));
  **GitHub Releases** carry the stable packages, `adpdf`'s Native AOT executables, its `.deb` and `.rpm` packages and
  their attestation bundle, and each preview's notes, executables, Linux packages and bundle as a prerelease; **the Homebrew tap**, [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap),
  a repository of its own, installs the executables of the latest release with `brew install adcodicem/tap/adpdf`, and
  **the Scoop bucket**, [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket), installs the Windows executable with `scoop install adcodicem/adpdf`;
  **the GitHub Container Registry** serves `adpdf`'s container image, `ghcr.io/adcodicem/adpdf`, with its attestations;
  **GitHub Pages** serves the documentation site.
- **The repository's own automation** reaches nuget.org (publishing, and the API baseline package validation
  downloads), Codecov, the OpenSSF Scorecard API, the remote corpus's publishers and its copy, and, for the integration
  tests' referees and for the remote corpus's referee verdicts `remote-corpus.yml` records on demand, Docker Hub (the
  `alpine`, `python` and `verapdf/cli` images), mcr.microsoft.com (Playwright's image), Alpine's and Debian's package mirrors, PyPI and npm. To link `adpdf`'s Linux executables,
  `pack-native.yml` pulls AlmaLinux 8's image from quay.io and installs its compiler from AlmaLinux's mirrors, and pulls
  the .NET SDK's Alpine image for Native AOT from mcr.microsoft.com, with packages from Alpine's mirrors. To build and
  check `adpdf`'s `.deb` and `.rpm`, `ci.yml`, `preview.yml` and `release.yml` pull nFPM's image from ghcr.io, Debian's
  and Fedora's images from Docker Hub, AlmaLinux 8's from quay.io, and the packages each installs from those
  distributions' mirrors. To build and check `adpdf`'s container image, the same workflows pull Alpine's image and
  Grype's from Docker Hub, packages from Alpine's mirrors, and Grype's vulnerability database from Anchore; `preview.yml`
  and `release.yml` push it to ghcr.io. The comparison
  benchmarks, run on demand, also reach Ubuntu's package archive (qpdf, MuPDF, pdftk-java, poppler) and the Go module
  proxy and checksum database (pdfcpu, and the Go toolchain its module asks for when the runner's is older).

## Related repositories

| Repository | What it holds |
|---|---|
| [AdCodicem/AdCodicem.Pdf.Corpus](https://github.com/AdCodicem/AdCodicem.Pdf.Corpus) | Public copies of the remote corpus documents a license lets the project copy, fetched by `tests/corpus/build/fetch_remote.py` ([ADR 51](docs/adr/0051-the-project-keeps-a-copy-of-what-a-license-lets-it-copy.md)) |
| [AdCodicem/renovate-config](https://github.com/AdCodicem/renovate-config) | The shared Renovate presets `renovate.json` extends |
| `AdCodicem/renovate`, private | The self-hosted Renovate runner, which holds the Renovate App's key |

## Dependency policy

- **The core depends on nothing** (invariant 1) but `AdCodicem.ValueObjects.Abstractions`, the runtime contracts of the
  value objects' generator, MIT, with no dependency of its own
  ([ADR 65](docs/adr/0065-a-value-with-a-rule-of-its-own-is-a-value-object.md)); `ci.yml` checks it in the packed
  nuspecs on every pull request. The core is two packages: `AdCodicem.Pdf.Abstractions`, which declares those contracts
  alone, at the version `Directory.Packages.props` sets, and `AdCodicem.Pdf`, which declares the abstractions, at exactly
  its own version, since each shows the other its internals
  ([ADR 64](docs/adr/0064-every-service-is-an-interface-and-an-implementation.md)), and the same contracts. The generator
  and its analyzers, `AdCodicem.ValueObjects`, build the abstractions and `AdCodicem.Pdf.Barcodes`, and ship in no package. The
  `Microsoft.Extensions` abstractions its registration for dependency injection uses are part of .NET 11's shared
  framework, not packages ([ADR 64](docs/adr/0064-every-service-is-an-interface-and-an-implementation.md)). A
  satellite takes a dependency only where a decision record allows it — HarfBuzzSharp, which brings HarfBuzz, native code, in `.Html`, to shape text and
  nothing else, with its native libraries for Linux, a package of their own; SkiaSharp in `.Html` and `.Rendering`, which neither has yet ([ADR 5](docs/adr/0005-skiasharp-and-harfbuzzsharp-allowed-in-html-only.md),
  [ADR 43](docs/adr/0043-skia-in-html-and-rendering-and-text-analysis-is-ours.md)), AngleSharp, managed and without a dependency of its own, in
  `.Html`, to parse HTML and nothing else ([ADR 2](docs/adr/0002-fully-managed-rendering.md)), cryptography in its satellites
  ([ADR 41](docs/adr/0041-cryptography-lives-in-satellites.md)) — and declares it as a floor, never a range
  ([ADR 48](docs/adr/0048-one-version-for-every-package-independent-of-dotnet.md)). Third-party material a package
  carries is attributed in `NOTICE`, as the Arlington model's tables are. The hyphenation patterns are taken language by language, from files
  under a permissive license alone: many of hyph-utf8 are copyleft, and are not carried.
- **Every NuGet version is set in one place**, `Directory.Packages.props` (central package management); the SDK in
  `global.json`. Test, benchmark and tool dependencies — the other PDF libraries the benchmarks compare with among
  them — are never packed: only the projects under `src/` are restored where packages are built. The restore is not
  locked yet ([#43](https://github.com/AdCodicem/AdCodicem.Pdf/issues/43)).
- **Licenses.** The packages are MIT, but for the Liberation fonts, under the SIL Open Font License 1.1, whose text `NOTICE` gives:
  the twelve faces of `AdCodicem.Pdf.Fonts`, which `AdCodicem.Pdf.Tool` and its executables carry too, and the one of `AdCodicem.Pdf` ([ADR 73](docs/adr/0073-the-liberation-fonts-in-a-package-and-one-in-the-core.md)). MIT too are the dependencies they declare, AngleSharp, HarfBuzzSharp (the HarfBuzz in it under its own *Old MIT* license) and `AdCodicem.ValueObjects.Abstractions`, with
  the generator that builds them and the contract kit the tests hold them to, `AdCodicem.ValueObjects.Testing`. The dependencies that are never packed carry their own licenses, as their
  packages declare them: xUnit v3, AwesomeAssertions and PdfPig Apache-2.0; NSubstitute and FsCheck BSD-3-Clause;
  Testcontainers, BenchmarkDotNet,
  System.Security.Cryptography.Pkcs, the `Microsoft.Extensions` container and
  configuration the tests hold the registration to, and PublicApiGenerator, with the Mono.Cecil and System.CodeDom it
  brings, MIT; Microsoft.Testing.Extensions.CodeCoverage the Microsoft .NET Library terms;
  JsonSchema.Net MIT, under json-everything's Open Source Maintenance Fee agreement for its binaries; iText and PDFsharp AGPL-3.0. The two AGPL libraries are referenced only by
  `benchmarks/AdCodicem.Pdf.Benchmarks.Comparison`, to measure this library against them, which is never packed or
  distributed; nothing under `src/` or the tests references them. The same project's command-line comparison (`cli/compare.py`) runs, as
  processes of their own and in the `Comparison benchmarks` workflow alone, qpdf (Apache-2.0), MuPDF's `mutool`
  (AGPL-3.0), pdftk-java (GPL-2.0 or later) and poppler's `pdfunite` (GPL-2.0 or later) from Ubuntu's archive, pdfcpu
  (Apache-2.0) built by `go install` at the version the workflow names, and reads their outputs with pikepdf (MPL-2.0)
  and its dependencies at the exact versions `cli/requirements.txt` pins; none is linked, packed or distributed.
- **The integration tests' referees** run in containers and are never linked, packed or distributed
  ([ADR 27](docs/adr/0027-integration-tests-run-the-referees-in-containers.md), `docs/corpus.md`, *The referees*):
  qpdf (Apache-2.0), poppler (GPL-2.0 or later), MuPDF's `mutool` (AGPL-3.0), NSS's `certutil` (MPL-2.0) and Google's
  `woff2` (MIT) from Alpine 3.21's packages, with Python (PSF-2.0) and tzdata (public domain); pikepdf (MPL-2.0), pyHanko
  and fontTools (MIT), freetype-py, whose wheel holds FreeType, and the OpenType Sanitizer (BSD), uharfbuzz (Apache-2.0) with HarfBuzz (MIT) in it, PyMuPDF (AGPL-3.0), whose wheel holds MuPDF, Pyphen (GPL-2.0-or-later, LGPL-2.1-or-later or MPL-1.1), pypdfium2 (Apache-2.0 or BSD-3-Clause), whose wheel holds PDFium (BSD-3-Clause and Apache-2.0), with what they
  depend on — cryptography (Apache-2.0 or BSD), certifi (MPL-2.0), pillow (MIT-CMU), lxml, idna, numpy and pycparser (BSD),
  aiohttp and its companions, packaging and frozenlist (Apache-2.0), typing_extensions and aiohappyeyeballs (PSF-2.0),
  the rest MIT —, at the exact versions
  `tests/AdCodicem.Pdf.IntegrationTests/Referees/requirements.txt` pins, as built wheels from PyPI; veraPDF (GPL-3.0 or
  MPL-2.0) in the consortium's `verapdf/cli` image, pinned by digest; pdf.js's `pdfjs-dist` (Apache-2.0) under Alpine's
  Node (MIT), at the exact version `Referees/pdfjs/package.json` pins and as its lock names every file, installed by
  `npm ci` without scripts and without its optional canvas binding; GS1's Barcode Syntax Engine, `gs1encoder` (Apache-2.0), under the same Node, in the same way from
  `Referees/gs1/package.json`; zxing-cpp (Apache-2.0), segno (BSD-3-Clause), numpy and pillow, at the
  exact versions `Referees/barcodes/requirements.txt` pins, and zbar (LGPL-2.1), libdmtx (BSD-2-Clause) with its
  `dmtxread` (LGPL-2 or later), poppler and MuPDF from Debian's packages, in the
  `python` image, pinned by digest; SwissQRBill (MIT), at the exact version `SwissQrBillRefereeContainer` names, from Maven
  Central, under a JDK (GPL-2.0 with the Classpath Exception) in the `eclipse-temurin` image, pinned by digest; Chromium (BSD-3-Clause, with what it bundles) in
  Playwright's image, pinned by digest, and Playwright (Apache-2.0), greenlet (MIT and PSF-2.0), pyee (MIT) and typing_extensions (PSF-2.0), which
  drive it, at the exact versions `Referees/chromium/requirements.txt` pins, from PyPI; WeasyPrint and what it needs, at the exact versions
  `Referees/weasyprint/requirements.txt` pins, under the licenses said below for the corpus build, from PyPI, with Pango and poppler from Alpine's packages. Renovate updates the
  requirements files and the packages' pins and locks, and each image's tag and digest through a regex manager that `RenovateTests` holds
  to each place they are written.
- **The corpus build** (`tests/corpus/build/build_corpus.py`), run by a maintainer or by `remote-corpus.yml`'s
  `referee-verdicts` job in `alpine:3.21`, is never linked, packed or distributed: its producers and referees —
  ReportLab (BSD-3-Clause), pikepdf, Pillow and pyHanko with the packages they share with the integration referees,
  charset-normalizer, tzlocal, oscrypto, asn1crypto and uritools (MIT) — at the exact versions
  `tests/corpus/build/requirements.txt` pins, every one of them, as built wheels from PyPI; qpdf from Alpine's packages
  or the maintainer's system. A maintainer's run alone also uses WeasyPrint, cssselect2, pydyf, tinycss2 and webencodings (BSD-3-Clause),
  tinyhtml5, Brotli and fontTools (MIT), zopfli (Apache-2.0) and Pyphen (GPL-2.0-or-later, LGPL-2.1-or-later or MPL-1.1), as
  `requirements-weasyprint.txt` beside it pins them, with Pango (LGPL-2.0-or-later) from the system. qrbill (MIT)
  and what it needs (MIT, BSD-3-Clause, and LGPL-2.0-or-later for python-stdnum) are pinned the same way in `requirements-qrbill.txt`,
  and pypdf (BSD-3-Clause) and PyMuPDF (AGPL-3.0, the Python referees' too), which need nothing, in `requirements-annotations.txt`; pdf.js
  (Apache-2.0) is the referees' `pdfjs-dist`, from their lock file, driven by the machine's Playwright (Apache-2.0).
- **`adpdf`'s Native AOT executables**, in the tool's platform packages and attached to each release, compile in the
  .NET runtime and libraries (MIT), with the third-party software they include, whose notices each such package carries
  under `licenses/dotnet/`, beside `NOTICE`, and each release attaches beside the executables. They link the system's C
  library dynamically and, on Linux, load OpenSSL's `libssl` when they run, never ship either: the Linux ones are
  linked in pinned images, by digest, which Renovate moves — AlmaLinux 8 (glibc 2.28, clang from its repositories,
  with zlib-devel, which the link does not use), its tag never, and the .NET SDK's Alpine 3.24 image for Native AOT
  (musl), its tag by the SDK's patch within the band `global.json` pins —, `pack-native.yml`.
- **`adpdf`'s `.deb` and `.rpm` packages** hold the linux-x64 executable and its notices, byte for byte, and depend on
  the system's glibc and OpenSSL, which they never ship. nFPM (MIT) builds them, in its image (`linux-packages.sh`), and
  each is installed and run on Debian 12 and 13, AlmaLinux 8 and Fedora 45, in their images
  (`linux-packages-check.sh`): every image pinned by digest, which Renovate moves, the distributions' tags never;
  nothing of either is linked, packed or distributed.
- **`adpdf`'s container image** holds the linux-musl-x64 executable and its notices, byte for byte, on Alpine 3.24's
  image, with OpenSSL's `libssl3` (Apache-2.0) from Alpine's repositories: the image redistributes Alpine's packages,
  each under its own license — musl's MIT, BusyBox's and apk-tools' GPL-2.0 among them —, unmodified, whose sources
  Alpine publishes for the release (its `aports` repository and source mirrors). Alpine's image is pinned by digest in
  `packaging/container/Dockerfile`, which Renovate moves, its release never. Grype (Apache-2.0) scans the image, in its
  own image, pinned by digest (`container-image-check.sh`); nothing of Grype is distributed.
- **The release tooling and the documentation site** are npm packages pinned by `package-lock.json` and installed
  with `npm ci --ignore-scripts`. GitHub Actions are pinned by commit SHA. The pre-commit hooks are pinned by tag, and
  commitlint, the one from npm, by exact version, without a lock: it runs where a commit is written, never in a release.
- **Updates come from Renovate**, self-hosted, configured in `renovate.json`: a version is proposed once it has been
  public for seven days, grouped by ecosystem, and a major is left to a person
  ([ADR 55](docs/adr/0055-renovate-replaces-dependabot-for-dependency-updates.md)). Dependabot raises security alerts
  only.
