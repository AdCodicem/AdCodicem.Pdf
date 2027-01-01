# Releasing

## Package identifiers

Confirmed, and all seven were unclaimed on nuget.org when checked on 2026-09-13. ADR 36 renamed the
validation satellite on 2026-09-26, before it was ever published: the rule engine and the structural profile
live in the core, and the satellite carries the PDF/A and PDF/UA profiles only. The revision of the roadmap
the same day added six more, all unclaimed on nuget.org when checked that day, and all under the reserved
prefix; the font set's package followed on 2026-09-27, unclaimed that day too.

| Package | Contents | Ships from |
|---|---|---|
| `AdCodicem.Pdf.Abstractions` | The core's contracts: service interfaces, `IPdfDocument`, object model, options, reports and diagnostics ([ADR 64](adr/0064-every-service-is-an-interface-and-an-implementation.md)) | M06 |
| `AdCodicem.Pdf` | The core's implementation: reader, validation and its structural profile, repair; then writer, revisions, pages, fonts, logical structure | M01 |
| `AdCodicem.Pdf.Tool` | The command-line tool: the package `dotnet tool install` names, which points to one package per platform below | M06 |
| `AdCodicem.Pdf.Tool.linux-x64`, `.linux-musl-x64`, `.win-x64`, `.osx-arm64` | The tool, Native AOT, for one platform ([#1071](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1071)) | M06 |
| `AdCodicem.Pdf.Tool.any` | The tool, framework-dependent, for every other platform | M06 |
| `AdCodicem.Pdf.Fonts` | The OFL font set — Liberation Sans, Serif and Mono | M08 |
| `AdCodicem.Pdf.Barcodes` | Vector barcodes and payment codes | M10 |
| `AdCodicem.Pdf.Html` | HTML parsing, CSS engine, layout, painting | M12 |
| `AdCodicem.Pdf.Hyphenation` | Hyphenation patterns of seven languages, and what reads them | M12 |
| `AdCodicem.Pdf.AspNetCore` | Dependency injection and `IResult` integration | M12.6 |
| `AdCodicem.Pdf.FacturX` | Factur-X and ZUGFeRD | M14 |
| `AdCodicem.Pdf.CaseFile` | Legal case files | M18 |
| `AdCodicem.Pdf.Conformance` | PDF/A and PDF/UA profiles for the validation engine | M20 |
| `AdCodicem.Pdf.Imaging` | Image decoders and lossless encoders | M22 |
| `AdCodicem.Pdf.Compare` | Comparison and templates | M24 |
| `AdCodicem.Pdf.Rendering` | Rasterization | M25 |
| `AdCodicem.Pdf.Signing` | PAdES, long-term signatures, signature validation | M26 |
| `AdCodicem.Pdf.Docx` | DOCX to HTML | M31 |

The first packages shipped on **2026-09-19**: `AdCodicem.Pdf` `0.1.1-preview.10` and following, previews from
`main`. The other identifiers are still unclaimed, and ship with the milestones above.

**The `AdCodicem.*` prefix is reserved** on nuget.org: by 2026-09-26 its search API marks `AdCodicem.Pdf` as
verified. Nobody else can publish under the name, and every package under it shows a verified owner — on
nuget.org and in Visual Studio. For the record, the
[procedure](https://learn.microsoft.com/nuget/nuget-org/id-prefix-reservation) is an email to
**account@nuget.org** giving the owner's display name and the prefix; nuget.org weighs that the prefix
identifies its owner and that packages under it carry consistent metadata and a license declared with the
`license` element, which `Directory.Build.props` gives every package (`Authors`, `PackageLicenseExpression`,
an embedded `PackageIcon`).

## Licenses and notices

Every package but `AdCodicem.Pdf.Fonts` is MIT — `PackageLicenseExpression`, from `Directory.Build.props`. Each carries
`README.md` and the icon. The core package also carries data derived from someone else's work: the tables of
`src/AdCodicem.Pdf/Validation/Arlington/ArlingtonModel.g.cs`, generated from the Arlington PDF Model, which the PDF
Association publishes under the Apache License 2.0 (ADR 44). `AdCodicem.Pdf.Barcodes` carries the table of GS1's Barcode Syntax Dictionary, under the same license. Section 4 of that license asks a redistribution to carry
the license's text and the work's notice, and to say what was changed. So:

- the root `NOTICE` names the dictionary with its commit and what was changed, and the model, the commit the tables come from and what was changed — reduced to lookup tables,
  and overridden as `tools/AdCodicem.Pdf.Arlington/overrides.tsv` records —, and quotes word for word the attribution
  notice that opens the model's `NOTICE.txt`, which is vendored whole beside its `LICENSE`;
- `src/AdCodicem.Pdf/AdCodicem.Pdf.csproj` packs `NOTICE` at the package's root, and the model's `LICENSE` as
  `licenses/arlington-pdf-model/LICENSE`: NuGet cannot rename a file as it packs it, so the text keeps its name in a
  folder of its own; `AdCodicem.Pdf.Barcodes.csproj` packs `NOTICE` and `licenses/gs1-syntax-dictionary/LICENSE` in the same way;
- `AdCodicem.Pdf.Hyphenation.csproj` packs `NOTICE`, and the copyright and the license of each pattern file as `licenses/hyph-utf8/NOTICES.txt`, which
  `tools/AdCodicem.Pdf.HyphenationPatterns` writes from the files;
- the generated file's header says the same, for whoever reads the source.

The license expression stays `MIT`, the maintainer's choice on 2026-09-28: the package's code is MIT, and `NOTICE`
attributes the data. It gives the license of the core's one face in the same way. `AdCodicem.Pdf.Fonts`, nearly all fonts, says
`MIT AND OFL-1.1` and packs the text of both, `LICENSE` and `licenses/liberation-fonts/LICENSE`, beside `NOTICE`
([ADR 73](adr/0073-the-liberation-fonts-in-a-package-and-one-in-the-core.md)); the tool's packages, which carry these faces and GS1's table inside, pack the second, and GS1's license. When the model is updated (`docs/website/docs/reference/validation-rules.md`), the commit `NOTICE` names changes with
the lock. A satellite that one day carries third-party material packs its notice the same way, and `NOTICE` gains a
paragraph for it.

## Versioning — computed from the commits

Versions are not chosen; they are derived. The *moment* of a release is chosen — see **Releasing** below.
semantic-release reads the commits since the last tag and decides: `fix:` and `perf:` bump the patch,
`feat:` the minor, and a `!` or a `BREAKING CHANGE:` footer the minor while the major is 0, the major
after (ADR 48). `build(pack):`, a change to the packages' metadata, and `docs(readme):`, a change to the
`README.md` every package carries, bump the patch too: both reach whoever installs a package (ADR 48, amended
2026-11-30). Nothing releasable in the commits means no release at all, which is the correct outcome for a run
over any other documentation change.

The commit analyzer reads the commits with the `conventionalcommits` preset. Without a preset it used
`angular`, which does not know `!`: a `feat!:` released nothing. The tooling is pinned: the root
`package.json` lists semantic-release and its plugins, `package-lock.json` pins them, and every job installs
them with `npm ci --ignore-scripts`. `.github/scripts/next-version.mjs` computes the version semantic-release
would give the next release without a token or a push right, with the same analyzer at the same version; it
agrees with semantic-release over every commit since `v0.1.0`.

A pull request is squash-merged, and its title becomes the commit on `main` that semantic-release reads. This is why the
`pr-title` check, which lints that title as a Conventional Commit and is required before a merge, is not a style rule. A
malformed title does not look untidy — it produces no release, silently. Several pull requests may land as one, merged by
rebase, whose commits semantic-release reads one by one ([ADR 71](adr/0071-ready-pull-requests-may-land-as-one-rebased.md)): the
`pre-commit` check, required as well, lints the message of every commit.

**Every package shares one version** and is published with the others, even when only one changed. They
are tightly coupled — the satellites exist to extend the core — and one number keeps the API-compatibility
baseline unambiguous. That version follows our own API, never the major of .NET or of a framework a
satellite builds on, and no package identifier names a framework major
([ADR 48](adr/0048-one-version-for-every-package-independent-of-dotnet.md)).

### Staying below 1.0

semantic-release declares `1.0.0` for a first release when it finds no previous tag. To stay in `0.x`,
the starting point is tagged once, by hand — **done on 2026-09-15**, `v0.1.0` on `2808d2f`:

```bash
git tag v0.1.0 && git push origin v0.1.0
```

From then on it continues from that tag — `fix:` gives `0.1.1`, `feat:` gives `0.2.0`, and so does a
breaking change while the major is 0. `1.0.0` is a decision of its own: the change that makes it replaces
the analyzer's `{ "breaking": true, "release": "minor" }` rule with `{ "breaking": true, "release": "major" }`
(ADR 48).

That tag has **no package behind it**: nothing was ever published as `0.1.0`. It matters because package
validation compares the public API with the last release, downloads that baseline from nuget.org, and fails
the build with `NU1101` when nuget.org does not have it. Package validation holds a patch, and a minor from
1.0 on, to the last release; a major breaks on purpose, and so does a minor below 1.0, so neither is held to
it. When it applies, `.github/scripts/release-pack.sh` asks nuget.org, package by package, whether the last
release exists, and packs the ones it lacks — the tag above, or a package added since — without a baseline,
through `ReleaseBaselineVersion` and `ProjectsWithoutBaseline` in `Directory.Build.props`. It fails the run
when nuget.org cannot be asked: a compatibility check that quietly switches itself off on a network error is
not a check.

`ci.yml` packs with the same script on every change, given what `next-version.mjs` says the next release would be, so
that a baseline that is missing, or an API a patch would break, fails on the pull request. `pack-scenarios.sh` holds the
script to it, with a package the last release lacks among its cases
([#42](https://github.com/AdCodicem/AdCodicem.Pdf/issues/42)). A pull request is judged by its commits, where a squash
leaves its title alone on `main`: when the two ask for different versions, the run on `main` is the one that decides.

### What is packed

Only the packable projects under `src/`, through the solution filter `src/AdCodicem.Pdf.Packages.slnf`: no
test, benchmark, sample or tool project is restored in the job whose output is published. Packing `src/`
restores one package, 2.7 MB (`Microsoft.NET.ILLink.Tasks`, which the SDK adds for trimming); the whole
solution restored 71, 610 MB, iText, PDFsharp, Testcontainers and BenchmarkDotNet among them. A solution
filter cannot glob, so `ci.yml` checks on every pull request that every packable project under `src/` is
packed (`.github/scripts/package-ids.sh`, `verify-packages.sh`), and that the core's nuspecs declare no
dependency but the abstractions and the value objects' contracts (invariant 1, ADR 65): `AdCodicem.Pdf.Abstractions`
`AdCodicem.ValueObjects.Abstractions` alone, at the version `Directory.Packages.props` sets, `AdCodicem.Pdf` the
abstractions, at exactly its own version, and the same contracts. Each package shows the other its internals (ADR 64), so the core's project
reference is marked `ExactVersion`, which a target of its project turns into a bracketed version in the nuspec: NuGet
writes a project reference as a minimum otherwise.

The command-line tool, `AdCodicem.Pdf.Tool` (M06), is one of them, and makes six packages (#1071). `PackAsTool` with
`ToolPackageRuntimeIdentifiers` makes `AdCodicem.Pdf.Tool` a pointer: it holds no program, only the list of the
platform packages, from which `dotnet tool install` takes the one that fits the machine (which SDK installs which,
and what each needs to run, is the guide's: `docs/website/docs/guides/installing-the-tool.md`). Four are
Native AOT, one executable each — `linux-x64`, `linux-musl-x64`, `win-x64`, `osx-arm64` —, and `AdCodicem.Pdf.Tool.any`
is the framework-dependent tool, as the package was before, for every other platform and for whoever installs it by
name. The pointer and `any` are packed with the other packages; Native AOT does not compile across systems, so each
platform package is packed on a machine of its own, by `.github/workflows/pack-native.yml`, which `ci.yml`,
`preview.yml` and `release.yml` all call (`release-pack.sh --rid`, through `native-pack.sh`). It packs the platforms
the packed commit lists, read at that commit, so that a repair of an older commit packs what that commit packed, none
before #1071. The Linux ones are packed in a container, for the C library the executable links against: `linux-x64`
on AlmaLinux 8, so that it needs glibc 2.28 and runs on RHEL 8 and its kin, where linked on `ubuntu-latest` it would
need 2.34; `linux-musl-x64` in the .NET SDK's Alpine 3.24 image for Native AOT, without which the CLI would hand
Alpine the glibc executable, `linux-musl-x64` falling back to `linux-x64` in the runtime identifier graph. Both images
are pinned by digest, which Renovate moves; their tags are a person's change, but for the SDK image's patch, which
Renovate moves within the feature band `global.json` pins, so that the musl leg packs with the SDK the others set up.
In `ci.yml`, `pack-native.yml` checks each executable on its system (`.github/scripts/native-check.sh`): it starts,
a glibc one in the image that linked it, reads a contract as written, and answers as the .NET tool does over the
committed corpus (`.github/scripts/compare-tool.sh`); the four are kept as the run's artifacts for fourteen days. In a
preview or a release, whose executables ship, each leg checks that its executable starts and reads the contract.
`ci.yml`'s `packages` job then installs the tool from the whole set, as a user would, checks that the pointer gives
`ubuntu-latest` the Native AOT executable, and copies out what a release attaches.

**When the native legs run** (ADR 67). A push to `main`, `preview.yml` and `release.yml` run and require every leg and,
in `ci.yml`, `packages`: nothing ships unpacked. A pull request runs them only when it changes a path off the list of
paths with no effect that `.github/scripts/native-inputs.sh` holds, its header saying why each is there. On a pull
request that runs them, `gate` also tolerates a macOS Arm64 leg GitHub never gave a runner, and nothing else
(`.github/scripts/ci-gate.sh` says exactly what it accepts): it then writes a warning, `packages` is skipped, and the
push to `main` packs and checks the whole set.

**Retries where macOS is required.** When a run of `ci.yml` on a push to `main`, of `preview.yml` or of
`release.yml` ends with `osx-arm64` never given a runner, and nothing else failed but `ci.yml`'s `gate` with it,
`.github/workflows/native-retry.yml` re-runs its failed jobs about fifteen minutes later, waiting on a Linux runner: at
most twice, three attempts in all. Cancelling that workflow's run during its wait cancels the re-run, which is the way
to keep a run a person cancelled on purpose from coming back, the jobs not telling the two apart. A person who re-runs
the run meanwhile stops that wait: the end of their attempt starts a run of the workflow of its own. After the third
attempt, re-run the failed jobs by hand once macOS runners are back. The workflow checks out nothing and holds
`actions: write` alone.

`release-pack.sh` packs every release, preview or stable, and `verify-packages.sh` checks the set before
anything is pushed, once every job's packages are together: one package per packable project and per platform of
the tool, all at the version asked for, in the file name and in the nuspec, each package that ships an assembly with
its `.snupkg` — the pointer and the Native AOT packages ship none —, each pointer with every platform package it
names, and nothing else. `push-packages.sh` pushes the platform packages before their pointer, as it pushes a
dependency before what depends on it, so that no pointer reaches nuget.org before its platforms. It does not wait
for them to be listed: nuget.org validates each push before listing it, and for the minutes that takes, an install
that resolves the pointer to a platform package not yet listed fails, as one that resolves the core to abstractions
not yet listed does. The script then waits until every package is listed.

Every package targets `net11.0` ([ADR 56](adr/0056-net110-only-c-15.md)) and is compiled by the SDK band
`global.json` pins, 11.0.1xx (`rollForward: latestPatch`, `allowPrerelease: false`), which every workflow installs
through `actions/setup-dotnet`'s `global-json-file` and a session's `SessionStart` hook installs too: the C# compilers of
two bands write some methods differently, and what the runtime inlines follows (#374, #463), so what a session measures
is what ships. Moving to another band is one pull request that changes `global.json` and `.claude/scripts/setup-dotnet.sh`
together, its benchmarks and inlining check run with the new band; the workflows follow `global.json`. The band is
pinned rather than rolled forward to the latest feature band for the same reason.

`VersionPrefix` in `Directory.Build.props` only matters for a build nobody handed a version to — a local
`dotnet pack` gives `0.1.0-alpha`, and the `-alpha` is there to make an accidentally published local build
obvious. `release-pack.sh` passes `-p:Version` explicitly, which overrides prefix and suffix alike. A version
lost on the way would therefore not fail the pack, it would pack `0.1.0-alpha`: that is what the check of the
set catches.

## Publishing: trusted publishing, not API keys

Publication uses [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing):
the workflow asks GitHub for a short-lived OIDC token, nuget.org validates it against a policy and returns
an API key valid for one hour and usable once. No long-lived secret exists to leak, rotate or store.

### One-time setup on nuget.org

A policy names a workflow file and an environment, and a run of any other file, or of the same file in
another environment, is refused at the OIDC exchange. There are two, one per publishing workflow (ADR 49).
Sign in, then **your username → Trusted Publishing → add a policy**, owner `AdCodicem`, repository
`AdCodicem.Pdf`, scopes *push new packages and new versions*, glob `AdCodicem.Pdf*`:

| Workflow file | Environment | Publishes |
|---|---|---|
| `preview.yml` | `nuget` | Previews, weekly and on dispatch |
| `release.yml` | `nuget-stable` | Stable releases |

The first policy, `release.yml` with `nuget`, was **done** on 2026-09-15 and **proven** on 2026-09-19, when the
first preview was pushed through the OIDC exchange; it published every preview until `preview.yml` took them
over. Add the `preview.yml` policy before that change merges, and delete the old one once `preview.yml` has
published its first preview. Renaming either workflow, or moving its publishing job to another environment,
needs the policy changed on nuget.org first. After adding a policy, check that it reads *active*.

Two things worth knowing:

- A policy on a **private** repository starts *temporarily active for seven days*. It becomes permanent
  after the first successful publish, which gives nuget.org the repository and owner identifiers it needs
  to pin the policy against a repository being deleted and recreated under the same name. If no publish
  happens in those seven days the policy goes inactive; the window can be restarted.
- The policy is tied to its owner. If it belongs to an organization and the person who created it leaves,
  it goes inactive until they are added back.

### One-time setup on GitHub

Two environments (Settings → Environments), each named by its policy:

- **`nuget`**, for `preview.yml`'s publish job: deployments from `main` and `v*` tags, and **no required
  reviewer**, which would hold every weekly preview until someone clicks.
- **`nuget-stable`**, for `release.yml`: deployments from `main` and `v*` tags, and **a required reviewer**.
  This is the approval of a stable release: the dispatch starts the workflow, and the job that holds the
  credentials waits for it.

No workflow deploys from a `v*` tag; the maintainer kept the tags in both environments on 2026-12-05. What keeps a
preview on `main` is `preview.yml`'s own ref check, which a tag's copy of the workflow can drop (#178), and what holds
a stable release is the required reviewer.

**No secret is involved in publishing.** `NuGet/login` requires a `user`, because OIDC proves the run is
authorized without saying which account the short-lived key belongs to, and that account name is
`AdCodicem` — the owner of this repository, the prefix of every package, and public on every page nuget.org
serves for them. It is written in the workflows, not kept as a secret: a secret would have hidden nothing and
added a step that fails months later, in a workflow nobody is watching, with an error about publishing when
the cause is an empty setting.

## Releasing

Two paths out of the repository, each in its workflow ([ADR 49](adr/0049-previews-weekly-when-a-package-input-changed.md)):
previews in `preview.yml`, stable releases in `release.yml`. Nothing is published by merging.

### A preview a week, when something that ships changed

`preview.yml` publishes a preview of every package every Monday at 07:15, Paris time, and whenever it is
dispatched (**Actions → preview → Run workflow**, from `main`: a dispatch from another branch stops at its
first job). It publishes only when a package input changed since the version nuget.org has from the nearest
commit, and then every package at one version, or none.

```bash
dotnet add package AdCodicem.Pdf --prerelease
```

Each run says what it decided. **compute the version** prints the version semantic-release would give the
next release, and **decide what to publish** writes a summary, *Preview: publish*, *repair* or *none*, with
the reason and the package inputs that changed:

- **publish**: the tests run on `HEAD`, the pack job packs it at `<next release>-preview.<commits since the
  last stable tag>`, **write the release notes** writes its notes, and the publish job checks, attests and
  pushes it, then waits until nuget.org lists it. **tag and publish the prerelease** then tags the commit and
  publishes the notes ([below](#release-notes-tag-and-prerelease)).
- **repair**: a previous push stopped midway, so nuget.org has the base version for some packages only. The
  run packs that commit again at that version, tests included, pushes only the missing packages, and tags and
  publishes the prerelease of that version if the stopped run had not.
  Whatever `HEAD` changed since waits for the next run: dispatch again once the repair is green. The musl leg packs
  in the SDK image `HEAD`'s `pack-native.yml` names: if `HEAD` moved it to a feature band other than the one the
  repaired commit's `global.json` pins, `pack-native.yml`'s `platforms` job stops and says so. Point the image back
  to that band in a pull request, let the repair run, then move it again.
- **none**: nothing that ships changed. The tests, the pack, the notes and the push are skipped.

Whatever it decided, a run whose jobs all succeeded redeploys the site, labeled with the version on nuget.org
that describes the commit it builds. What counts as a package input, and why, is in ADR 49 and at the top of
`.github/scripts/preview-gate.sh`.

A **push to `main`** publishes nothing. It runs the same decision, and redeploys the site when no package
input changed since the version on nuget.org, so that the project documents stay current; when one did, the
site waits for the preview that publishes it, and the run's summary says so.

The version is the next release's, suffixed `-preview.<N>`, where `N` counts the commits since the last
stable tag: `0.2.0-preview.294` is the 294th commit after `v0.1.0`, leading to `0.2.0`. A commit always gets
the same number. The previews before ADR 49, `0.1.1-preview.<run number>`, all sort below the first one after
it. After a feature is reverted the next preview can be lower than one already published; the plan warns,
and NuGet keeps offering the higher one as the latest prerelease until a higher version ships.

#### Release notes, tag and prerelease

Every preview the workflow publishes has release notes, a tag and a GitHub prerelease, as a stable release has
its notes, its `v` tag and its GitHub Release (#485):

- **The notes** are the Conventional Commits since the previous preview, grouped exactly as the stable notes
  are: breaking changes first, then *Features*, *Bug fixes*, *Performance*, *Packaging* and *Documentation*,
  with `ci:`, `test:`, `refactor:` and the like left out. `.github/scripts/preview-notes.mjs` runs the
  release-notes generator semantic-release loads, at the version `package-lock.json` pins, with the
  `@semantic-release/release-notes-generator` entry of `.releaserc.json`: the sections are written there once,
  for both. The range starts at the tag nearest the commit among the earlier previews' and the stable
  releases': the previous preview, or the stable release cut since. A fix for a published security advisory
  names the advisory (`GHSA-…`) in its subject, so the notes of the preview that ships it name it too. GitHub
  holds a release body to 125,000 characters: notes longer than that are cut at a line, and end with a link to
  the comparison that lists every commit. Below the notes, a table links each package to nuget.org, the list of
  `adpdf`'s executables follows, and the `gh attestation verify` commands check an assembly restored from nuget.org
  and an executable. `.github/scripts/preview-notes-assets.sh` writes them, and stops the run on a version, a package
  ID or a runtime identifier with a character outside what each may hold.
- **The tag** is `preview/<version>`, lightweight, on the commit the packages were built from: `HEAD`, or for a
  repair the commit it completes. semantic-release's `tagFormat` is `v${version}`, and it reads a tag as a
  release only when it matches that format from its first character, so a `preview/` tag is never taken for
  the last release; `next-version.mjs` reads the tags the same way, and `preview-gate.sh` lists `v*` only.
  The stable baseline, and with it the preview number, stays the last `v` tag.
- **The prerelease** is a GitHub Release named after the tag, marked *pre-release* and never *latest*, whose
  body is the notes. It carries the attestation bundle the publish job made,
  `AdCodicem.Pdf.<version>.sigstore.json`, as the stable release does: the OpenSSF Scorecard's Signed-Releases
  check reads the latest releases, prereleases among them, and would otherwise find a run of unsigned ones. Beside it
  are `adpdf`'s Native AOT executables, `adpdf-<version>-<rid>` (`.exe` on Windows), copied byte for byte out of
  their packages by `release-binaries.sh` and attested with them (#1036), and the notices those packages hold beside
  them: `NOTICE`, `LICENSE-arlington-pdf-model`, `LICENSE-dotnet.txt` and `THIRD-PARTY-NOTICES-dotnet.txt`; and the
  linux-x64 executable's Debian and RPM packages, `adpdf-<version>-linux-x64.deb` and `.rpm` (#1089), which the job
  **build and check the Linux packages** builds with nFPM (`linux-packages.sh`), then installs, runs and removes on the
  distributions `linux-packages-check.sh` names, with a read-only token, before the push, which waits for it; the
  publish job attests them with the executables. Releases are immutable on this repository once published,
  so `gh` creates it as a draft, attaches the files, then publishes it, and nothing edits it afterwards.
- **The container image** `ghcr.io/adcodicem/adpdf:<version>` (#1089). **build and check the container image** builds
  it from the linux-musl-x64 executable (`container-image.sh`, `packaging/container/Dockerfile`), runs it and has Grype
  scan it (`container-image-check.sh`, which says what fails it), with a read-only token; once nuget.org has the version, **push the container
  image**, the one job of the workflow that writes to the registry (`packages: write`), pushes that archive
  (`container-push.sh`) and attests its digest in the registry. A preview's image carries its version's tag alone,
  never `latest`. Nothing waits for the image: a vulnerability Grype finds holds back the image, not the preview. GHCR
  links the package to this repository by the image's `org.opencontainers.image.source` label, and the package takes
  the repository's visibility: the first push, `0.2.0-preview.1172` on 2026-12-22, created it public, pulled without
  a login.

The notes are written in a job of their own, **write the release notes**, which holds a read-only token: the
generator and its preset are npm packages, installed with `npm ci --ignore-scripts` and no cache. It runs
beside the tests, and the push waits for it, so no preview reaches nuget.org without notes; the job's summary
shows them. The file goes to the next job as an artifact, with its SHA-256 digest as a job output, and so do
the publish job's attestation bundle, executables and notices. **tag and publish the prerelease**, the one job of the
workflow that writes to the repository (`contents: write`, the workflow's own token; no App, no secret), runs only once the
push has succeeded, checks both files against their digests, then runs nothing but `gh`: it creates the tag and
the prerelease. Every step tolerates what is already there, for **Re-run failed jobs** and for a repair: a tag
already on that commit, and a prerelease already published, are left as they are, and a draft left by a run
stopped between its creation and its publication is completed. A tag on another commit fails the job.

Every package links to its notes as well: `release-pack.sh` packs the URL of the release in `releaseNotes`,
`…/releases/tag/preview/<version>` for a preview, `…/releases/tag/v<version>` for a stable release. Both are
published after the push, so the link answers once the run that packed it is green.

The previews published before this, from `0.1.1-preview.10` to `0.2.0-preview.831`, have no notes, no tag and
no prerelease, and are not given any after the fact. The first preview tagged covers every commit since
`v0.1.0`, which is why its notes are cut.

To verify a preview, open its prerelease, `https://github.com/AdCodicem/AdCodicem.Pdf/releases/tag/preview/<version>`:
the tag names the commit, which the `<repository commit="…">` of every package's nuspec on nuget.org names too,
and the attestation of an assembly restored from nuget.org names the run that built it (`SECURITY.md`).

#### When a preview run is red

- **The Linux packages job failed.** Nothing was pushed. A distribution's mirror that did not answer is retried by
  **Re-run failed jobs**; an image whose pinned digest can no longer be pulled needs Renovate's refresh of
  `linux-packages-check.sh` or `linux-packages.sh` merged first, then a new dispatch.
- **The container image job failed.** The preview went out without its image. Grype fails it only on a high or a
  critical vulnerability with a fix the image lacks, which means a fix Alpine has not shipped yet: **Re-run failed
  jobs** once Alpine has, which the image's `apk upgrade` takes; a mirror that did not answer is retried the same way.
  A failed push is re-run alike: it never pushes again a version the registry has.
- **The publish job failed.** Use **Re-run failed jobs** on that run. It pushes the same bytes, already
  tested and attested, and only what nuget.org still lacks. If a newer run has published since, its recheck
  refuses ("something was published since"): dispatch `preview.yml` instead, which decides again.
- **The wait for nuget.org timed out.** The push succeeded, but nuget.org had not listed every package, or
  served every symbol package, within 30 minutes. Re-run the failed job once nuget.org has caught up; it
  pushes nothing that is already there.
- **A symbol package is still missing.** Re-run the failed job, which pushes it. If nuget.org's validation
  rejected it, and e-mailed the account to say so, a re-run cannot help: upload the `.snupkg` from the run's
  `packages-<version>` artifact through nuget.org's upload page.
- **The plan failed right after a stable release** ("v… is tagged, but nuget.org has no version of these
  packages from … on"). nuget.org has not listed the release yet: wait, and dispatch again.
- **The plan failed because the version "is already on nuget.org (…), packed from another commit".** A
  preview left above a later, lower stable release, after a revert, holds the number this one computed. The
  next commit on `main` moves the number.
- **The plan failed because a version "was packed from …, which is not an ancestor of …".** A version on
  nuget.org, from the last stable tag on, was packed from a commit `main` does not have: a preview pushed from a
  tag whose copy of `preview.yml` dropped its ref check (#178), or a rewritten history. Every run
  fails until a stable release raises the floor above it, or the version is accounted for by hand; unlisting it
  does not help, since the gate reads unlisted versions too.
- **The pack failed on the API baseline (`CP0001` and the like).** The commits since the last release are
  typed as fixes, so the preview is held to that release's API. A breaking change typed `fix` is the usual
  cause: it needs a `!`.
- **write the release notes failed.** Nothing was pushed. A `.releaserc.json` the script does not support, or
  a generator that changed with a Renovate update, are the likely causes; once corrected, dispatch again.
- **tag and publish the prerelease failed.** The packages are on nuget.org; only the tag or the prerelease is
  missing. Use **Re-run failed jobs**: it keeps what the first attempt made and adds the rest. If the tag
  "exists on" another commit, someone tagged by hand: look at that tag before deleting it, then re-run. If creating
  the tag answers `Resource not accessible by integration`, `main`'s workflows changed since the published commit, and
  the workflow's token may not tag it ([#1107](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1107)): push the tag from a clone, `git push origin
  <commit>:refs/tags/preview/<version>`, with the commit the job's log names, then re-run the job. Left
  red, nothing is lost from the notes: the next preview's range starts at the previous tag, so its notes list
  these commits too.

#### Routines

- **Before a stable release**, dispatch `preview.yml` if package inputs changed since the last preview, and
  start the release once that run is green.
- **After 60 days without activity in the repository**, GitHub disables the schedule of a public
  repository's workflow. Turn it back on with **Actions → preview → Enable workflow**.
- **Failures of a scheduled run are notified to whoever last changed its cron line**, not to whoever
  dispatches it. If the run page names an actor other than you, push a commit of your own that touches the
  cron line, or watch the workflow.
- **After a release or a preview**, the Homebrew tap's `update` workflow, in [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap), picks up its
  executables at its next daily run: from the latest stable release, or the latest preview while there is none. Dispatch it
  there to publish the formula at once. A red run commits nothing, and the formula stays on the release before. The
  Scoop bucket's `update` workflow, in [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket), does the same for its manifest.
- **The first time `preview.yml` publishes**, and after any change to its publish job, dispatch it rather
  than wait for Monday, then check that nuget.org has the version the run printed, that an assembly restored
  from nuget.org verifies (`SECURITY.md`), that `/preview/` names that version, and that the prerelease
  `preview/<version>` is on the Releases page with its notes, on the commit the nuspec names.

### What a preview promises: nothing

A preview is a build of `main` offered for trying out, and **carries no guarantee**. Its API, its behavior
and any of its features may change or disappear in the next preview, without notice and without a
deprecation period. Compatibility promises — semantic versioning, and the public API checked against the
last stable release by package validation — hold **between stable releases only**. An application that
depends on a preview should pin its exact version, and read the notes of every preview up to the next before
moving to it (ADR 30).

This is what lets work on `main` reshape or withdraw an API that no stable release has shipped: a preview
already on nuget.org is never a reason to keep one.

### The stable release is a decision, and it is taken by hand

**The first one waits for the developer prefix.** The marks the library puts on a page are found again by a key under `ADCP`, a prefix
that is not registered yet: [#54](https://github.com/AdCodicem/AdCodicem.Pdf/issues/54) is closed before the first stable release, since
documents keep the key they were written with.

**Actions → Release → Run workflow**, from `main`. The stable path tags, writes to `main` and cannot be taken
back, so it has a workflow of its own, behind the `nuget-stable` reviewer's approval.

Before releasing, make sure what ships has been previewed: if package inputs changed since the last preview,
dispatch **preview** and wait until it is green. Its publish job ends only once nuget.org lists every
package, so a release started earlier would compare against a nuget.org that has not caught up.

**dry run** is ticked by default. Run **Release** as it is offered first: it tests and packs, and the pack job's
summary gives the version and the commits since the last stable release. Then dispatch it again with **dry run**
unticked to release.

The run has ten jobs:

1. **build and test** runs both suites on the dispatched commit, without any credential.
2. **pack**, without any credential either, computes the version with `next-version.mjs`, writes the summary —
   the version and its commits, or *Nothing to release* —, packs the packable projects under `src/` through
   `release-pack.sh`, freezes the user documentation for the release's line (`npm run snapshot`,
   [the documentation site](#the-documentation-site) below), and uploads both, with their SHA-256 digests as job
   outputs. It packs on every run, the dry run included.
3. **pack native** packs the tool's Native AOT packages at the same version, one runner per system
   (`pack-native.yml`), on the dry run too.
4. **build and check the Linux packages** builds the linux-x64 executable's `.deb` and `.rpm`, then installs, runs and
   removes them on the distributions they name, as `preview.yml` does, on the dry run too.
5. **build and check the container image** builds, runs and scans `adpdf`'s container image, as `preview.yml` does, on
   the dry run too. Nothing waits for it but the image's push.
6. **was it previewed**, beside them, warns on the run page, without ever blocking, when the release ships package
   inputs that no version on nuget.org carries, or when the version it compares with reached only some packages.
   It runs before the release job, so that its warning is there when the reviewer approves.
7. **publish**, in `nuget-stable`, runs only when dry run is unticked, a commit releases something and the Linux
   packages passed their check. It waits
   for the approval, then builds nothing: it checks the pack jobs' files against their digests and the set, puts
   the frozen documentation in place, and runs semantic-release, unless the version's tag exists already.
   semantic-release checks that the version it computes is the one packed, writes `CHANGELOG.md`, commits it with
   the frozen documentation, tags `vX.Y.Z`, and drafts the GitHub Release with the packages attached and a table
   linking each to nuget.org. The job checks that the tag and the draft are on GitHub, then, in a step of its own,
   pushes the packages through `push-packages.sh` — dependencies first, only what nuget.org lacks, waiting until
   nuget.org lists them. Every write to the repository goes through the release App's token; the job's own token
   only reads.
8. **attest provenance** attests every package, the assemblies inside them, `adpdf`'s executables and its Linux
   packages, attaches the bundle (`AdCodicem.Pdf.<version>.sigstore.json`), the executables (`adpdf-<version>-<rid>`),
   their notices and the `.deb` and `.rpm` to the draft, and publishes it.
9. **push the container image**, after the publish job, pushes the image job's archive as
   `ghcr.io/adcodicem/adpdf:<version>`, moves `<major>.<minor>` and `latest` to it when no higher stable version holds
   them, so that re-running an older release moves neither back, and attests its digest in the registry.
10. **publish documentation** redeploys the site from the release's tag, so its root is the version just released.

A **dry run** stops after the pack: the publish job is skipped, so it asks for no approval, mints no App token and
requests no publishing key, and nothing is tagged, pushed or deployed.

If the summary says *Nothing to release*, read the commits: `docs:`, `chore:`, `test:`, `refactor:`, `build:` and
`ci:` deliberately release nothing, apart from `build(pack):` and `docs(readme):`. If the push fails with an
authorization error, the mismatch is almost always between the policy and the workflow: the file name, the
environment, or the account name `user` gives `NuGet/login`.

#### When a release run is red

The publish job resumes rather than starts over: on a rerun it finds the version's tag, skips semantic-release, and
completes the release semantic-release made.

- **The tests, the pack or the Linux packages failed.** Nothing was published, tagged or committed: correct it and
  dispatch again. A distribution's mirror that did not answer the Linux packages job is retried by **Re-run failed
  jobs**.
- **The container image job, or its push, failed.** The release itself is not held back. Re-run the failed jobs once
  the cause is gone: for a vulnerability Grype found, once Alpine has shipped its fix.
- **The publish job failed before the tag.** Nothing was pushed to nuget.org. When the log says the tag "is not on
  GitHub: semantic-release released nothing", `main` moved past the dispatched commit before semantic-release ran:
  dispatch again, from the new `main`. Otherwise correct the cause, then **Re-run failed jobs**.
- **The publish job failed after the tag: the push, the wait for nuget.org, or a symbol package.** Use **Re-run
  failed jobs**. semantic-release is skipped, and `push-packages.sh` pushes only what nuget.org still lacks, at the
  same version, dependencies first; the attestation and the documentation follow. If nuget.org's validation rejected
  a symbol package, and e-mailed the account to say so, a rerun cannot help: upload the `.snupkg` from the run's
  `release-packages` artifact through nuget.org's upload page.
- **The tag exists but the draft does not** ("release not found" in the step that checks the tag and the draft).
  The run stopped between the two. Create a draft GitHub Release from the tag by hand, with that version's section
  of `CHANGELOG.md` as its notes and the files of the run's `release-packages` artifact and of its
  `native-<version>-<rid>` artifacts, one a platform, as its assets, then **Re-run failed jobs**: it pushes, attests
  and publishes the draft.
- **The attest provenance or publish documentation job failed.** Use **Re-run failed jobs**: dispatching
  the release again would find nothing to release and skip both. Do not publish the draft by hand, or the
  release goes public without its bundle.

Until a stable release that reached nuget.org in part is complete, `preview.yml` refuses to publish ("a stable
release left partial is completed by hand"): rerun the failed publish job, as above, then dispatch `preview.yml`
again.

#### The release App

The `main` ruleset takes only pull requests, and its bypass list takes repository roles, teams, GitHub
Apps and deploy keys, never the `GITHUB_TOKEN` a workflow runs with (#41). semantic-release therefore pushes
the release commit and the tag as a dedicated GitHub App:

1. Once per account, create a GitHub App (Settings → Developer settings → GitHub Apps → New), with no webhook,
   repository permissions **Contents** and **Pull requests** set to *Read and write*, installable on this account
   only.
   Generate a private key. semantic-release comments on no issue or pull request (`successCommentCondition` and
   `failCommentCondition` are off in `.releaserc.json`), so the App needs no access to issues.
2. Install it on this repository; the account's other releasing repositories share the same App.
3. Add the App to the bypass list of the `main` ruleset (Settings → Rules → Rulesets), mode *Always allow*, and to
   the `main-human-gates` ruleset's, mode *Exempt*.
4. On the `nuget-stable` environment, add the variable `RELEASE_APP_CLIENT_ID` (the App's Client ID) and the
   secret `RELEASE_APP_PRIVATE_KEY` (the whole `.pem`). On the environment rather than the repository, the
   key is readable only once the reviewer has approved the run.

Without them the release job stops at its first step, before anything is published.

## Also configured by hand, once

| What | Where | Needed for |
|---|---|---|
| Codecov | The repository is linked on codecov.io, and the Codecov **GitHub App** is installed — **done** since 2026-09-27: it reports on each pull request as `codecov[bot]` | Coverage upload in CI, by OIDC (`use_oidc`), with no stored token. A fork's pull request cannot mint the OIDC token, and uploads tokenless, which Codecov accepts for a public repository |
| Trusted Publishing policies | nuget.org, see [above](#one-time-setup-on-nugetorg) | `preview.yml` and `release.yml` |
| Environments `nuget` and `nuget-stable` | Settings → Environments, see [above](#one-time-setup-on-github) | The two publishing jobs, and the approval of a stable release |
| The release App | See [above](#the-release-app) | The stable release's commit and tag |
| The Renovate App, installed on this repository, and exempt from `main-human-gates` | The App's installation; Settings → Rules → Rulesets, `main-human-gates`, Bypass list, mode *Exempt* | Renovate merges its non-major updates itself once the `main` ruleset's checks pass, without a rebase or a person ([ADR 55](adr/0055-renovate-replaces-dependabot-for-dependency-updates.md)) |
| Dependabot alerts on; Dependabot version and security updates off | Settings → Code security | Renovate reads the alerts and opens the fixes |
| CodeQL default setup off | Settings → Code security → Code scanning | `.github/workflows/codeql.yml`, the advanced setup, replaces it; both cannot run |
| Squash merging, with the pull request title and body as the commit, and rebase merging, for a group ([ADR 71](adr/0071-ready-pull-requests-may-land-as-one-rebased.md)); merge commits off | Settings → General → Pull Requests | The title decides the next version, and `pr-title` checks it; a group's commits do, and `pre-commit` checks them |
| "Require contributors to sign off on web-based commits" | Settings → General | A merge or an edit made in the web interface carries a sign-off, as the `DCO` check asks of every other commit |
| "Require actions to be pinned to a full-length commit SHA" | Settings → Actions → General | No workflow can run an action by tag |
| The ruleset `main`: no deletion, no force push, linear history, pull requests only, squash or rebase, review threads resolved, no approval required, the required status checks below, not strict. Bypass: the release App, *Always allow*; the Admin role, *For pull requests only* | Settings → Rules → Rulesets | Every change, bots' included, lands through a pull request whose checks passed. The release App pushes the release commit and the tag |
| The ruleset `main-human-gates`: the same checks, strict (the branch up to date with `main`), plus code quality (errors) and code coverage (61 % at least). Exempt: the release App and the Renovate App | Settings → Rules → Rulesets | People meet the whole bar; the two bots meet `main`'s, so a Renovate update merges without being rebased onto `main` first |
| Required status checks **`gate`**, **`pr-title`**, **`pre-commit`**, **`workflows`** and **`CodeQL`** | Both rulesets | `gate` succeeds only when every job of `ci.yml` has. The checks are job names: renaming one leaves every pull request waiting for a check that never reports |
| Discussions, Sponsors | Settings → Features, and the GitHub account | The discussion template and `FUNDING.yml` |

## The documentation site

`docs/website` is a Docusaurus site publishing both the user-facing documentation and the project documents in
`docs/`. CI builds it on every push, so a document that does not build never reaches the default branch,
and every build ends by reading its own pages for anything rendered wrong (`scripts/check-site.mjs`).

### What the site serves

The user documentation is **versioned** (ADR 31); the project documents are not, and always come from
`main`.

| Where | What | Comes from |
|---|---|---|
| `/` | The homepage, its example read from the latest stable line | `src/pages`, and `_homepage-example.md` of `versioned_docs/version-<newest line>` |
| `/docs/` | The latest stable line | `versioned_docs/version-<newest line>` |
| `/docs/0.2/`, `/docs/1/`… | Every older stable line, under a "no longer maintained" banner | `versioned_docs/version-<line>` |
| `/docs/preview/` | The preview, behind the navbar's **Preview** button | `docs/website/docs`, the working tree |
| `/project/` | Roadmap, status, decisions, milestones | `docs/`, copied at build time |
| `/search` | The results of the local search, in the guides or the API reference | the indexes each build writes |

The user documentation was served at the root of the site until 2026-10; every page it had there, in every
version, redirects to its address under `/docs`.

A **line** is a minor version below 1.0 (`0.3`) and a major from 1.0 on (`1`), and the selector labels it
with its latest release. `versions.json` lists the lines, newest first; `releases.json` maps each to its
latest release. Both are written by the stable release — never by hand, except to prune a line.

The preview section exists only while a preview is newer than the latest stable release. Right after a
release there is none, and the **Preview** button disappears until the next preview is published. Before
the first stable release, the preview is the whole documentation, at `/docs`, under a banner saying so, and the
homepage reads its example from the working tree.

### When it is deployed

`.github/workflows/docs.yml` builds every version at once and deploys to GitHub Pages. It is called only,
with the commit to build and the version on nuget.org that describes it, which labels the preview section:

- by `preview.yml`, after every run on its schedule or on dispatch, and after a push to `main` that changed
  no package input since the version on nuget.org (ADR 49);
- by `release.yml`, after every stable release, with the release's tag, whose commit carries the frozen
  documentation.

It has no **Run workflow** button: dispatching `preview.yml` is how the site is redeployed by hand. It checks
the commit it is given before it builds a line of it, and a deployment older than the live site, which can
arrive last when two run together, stands down rather than replace it (`deployment.json`, at the site's root,
names the commit live).

### Changing the documentation

- **For the next release**: edit `docs/website/docs`. It shows under `/docs/preview` once the site is
  redeployed — after the merge, or with the next preview —, and is frozen by the next stable release.
- **For a version already released**: edit its copy in `docs/website/versioned_docs/version-<line>`, then
  merge: the push redeploys the site, unless a package input is waiting for its preview, in which case the
  preview deploys it. Make the same change in `docs/website/docs` if it still applies: the
  next release on that line re-freezes from there, and overwrites the copy.
- **To see the versioned site locally**, freeze a line without committing it —
  `node scripts/version-docs.mjs 0.2.0` in `docs/website` — then build with
  `DOCS_PREVIEW_VERSION=0.2.1-preview.1 npm run build`. Delete `versioned_docs`, `versioned_sidebars`,
  `versions.json` and `releases.json` afterwards. Without `DOCS_PREVIEW_VERSION`, a build labels the
  working tree `local build`.

### Settings

One manual step, once: **Settings → Pages → Source: GitHub Actions** — **done**. Before it was done the
deployment job failed at `configure-pages` and the site simply was not published; nothing else broke. The
`github-pages` environment deploys from `main` only.

**First published on 2026-09-19**, by dispatching `Documentation` by hand; **every user-facing page was
broken until 2026-09-22** — see the status journal for why nothing caught it.

The site lands at `https://adcodicem.github.io/AdCodicem.Pdf/`. If the repository is ever renamed, the
`baseUrl` in `docs/website/docusaurus.config.js` has to follow.

Updating the site is part of the definition of done for every milestone, not a separate chore — see
`docs/roadmap.md`.
