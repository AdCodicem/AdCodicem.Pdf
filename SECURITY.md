# Security policy

## Why this matters more than usual here

This library parses files that arrive from outside your system. A malformed PDF that makes it crash,
hang, or allocate without bound is not a robustness bug — it is a denial of service in whatever service
embeds it. Those reports are treated as security reports.

"Without bound" means past the reader's limits in force. They are on by default; an application that
raises them, or chooses `PdfReaderLimits.Unbounded` for documents it trusts, lets a file use what those
limits allow, and that is by design. A file that makes the reader exceed a limit it is under is a
vulnerability.

So are: reading outside the bounds of the input, following a reference in a file to a resource on the
machine, and anything that lets a document's content influence what the host process does beyond
returning data.

## Supported versions

While the version is below 1.0, only the latest published version receives fixes, until the next one; fixes are
not backported. A preview receives no fix of its own: the fix ships in the next preview and the next stable release.
After 1.0, the latest major does.

## Reporting a vulnerability

Please **do not** open a public issue.

Use GitHub's private vulnerability reporting:
**[Report a vulnerability](https://github.com/AdCodicem/AdCodicem.Pdf/security/advisories/new)**. That
opens an advisory visible only to the maintainer, and is the fastest way to get a fix moving without
disclosing the issue before a patch exists. The same form is behind the **Security** tab of this
repository, under **Advisories**.

If a document reproduces the problem, attach it — a file that triggers the bug is worth more than any
description of it. If the document is confidential, say so and send a reduced or synthetic reproduction
instead; the reporting thread is private, but a published advisory and its regression test are not.

Security contact: [@AdCodicem](https://github.com/AdCodicem), through private vulnerability reporting.

## Coordinated disclosure

1. **Within 14 days**: a first answer, confirming the report or explaining why it is not a vulnerability.
2. **Within 90 days of the report**: a fix, developed privately in a GitHub security advisory, released, then the
   advisory published with its CVE, the affected and fixed versions, and credit to the reporter unless they prefer
   otherwise.
3. If a fix needs longer, a new date is agreed with the reporter. If the vulnerability is already public or actively
   exploited, the advisory is published as soon as a fix or a mitigation exists.

Published advisories are listed on the
[advisories page](https://github.com/AdCodicem/AdCodicem.Pdf/security/advisories).

## What this repository does to earn that trust

Its supply-chain posture is measured rather than asserted, and the report is public:
[the OpenSSF Scorecard report](https://scorecard.dev/viewer/?uri=github.com/AdCodicem/AdCodicem.Pdf).
Every GitHub Action used by a
workflow here is pinned to a commit hash, NuGet dependency versions
are set in one central file, dependency updates wait seven days after their release, and every pull request is
analyzed by CodeQL, whose check it must pass before it merges. How the repository itself is protected is in the
[security assessment](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/docs/security-assessment.md); who holds
which access is in [GOVERNANCE.md](GOVERNANCE.md).

### Verifying a release

Every package published from `0.2.0-preview` on, and every assembly inside it, carries a signed SLSA build
provenance attestation (Sigstore), made by the workflow run that built it ([ADR 49](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/docs/adr/0049-previews-weekly-when-a-package-input-changed.md)).
nuget.org re-signs every `.nupkg` it accepts, which changes the file's digest, but leaves the assemblies inside
as they were built, and NuGet restores them unchanged. So a package restored from nuget.org is checked through
its assembly, with the [GitHub CLI](https://cli.github.com/).

A stable release is built and signed by `release.yml`, dispatched from `main`:

```sh
gh attestation verify ~/.nuget/packages/adcodicem.pdf/<version>/lib/net11.0/AdCodicem.Pdf.dll \
  --repo AdCodicem/AdCodicem.Pdf \
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/release.yml \
  --source-ref refs/heads/main
```

The `.nupkg` and `.snupkg` files attached to the GitHub Release verify the same way, and the release carries the
bundle itself, `AdCodicem.Pdf.<version>.sigstore.json`.

`adpdf`'s Native AOT executables, which every release and prerelease attaches since
[#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036), `adpdf-<version>-<rid>` (`.exe` on Windows), carry the
same attestation, and so does the executable `dotnet tool install AdCodicem.Pdf.Tool` installs on those platforms:
the two are the same bytes. Each is checked as it is, before it is run:

```sh
gh attestation verify adpdf-<version>-linux-x64 \
  --repo AdCodicem/AdCodicem.Pdf \
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/release.yml \
  --source-ref refs/heads/main
```

with `preview.yml` as the signer for a preview's. The notices attached beside them are attested too, and so are the
Debian and RPM packages of the `linux-x64` executable, `adpdf-<version>-linux-x64.deb` and `.rpm`, attached since
[#1089](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089): each is checked as it is, with the same command, before
it is installed. The executables and packages the CI builds, from pull requests among them, carry no attestation and are
not releases.

The container image, `ghcr.io/adcodicem/adpdf:<version>`, pushed since
[#1089](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089), is attested in the registry: verify the image before
running it, by its tag or, better, by the digest you run,

```sh
gh attestation verify oci://ghcr.io/adcodicem/adpdf:<version> \
  --repo AdCodicem/AdCodicem.Pdf \
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/release.yml \
  --source-ref refs/heads/main
```

with `preview.yml` as the signer for a preview's. The attestation covers the image, not the executable alone: the
image's check compares the executable it holds with the release's, byte for byte, before the push.

The Homebrew formula of [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap) installs the `osx-arm64` and `linux-x64`
executables of the release it follows, each checked against this attestation before the formula names it, and pinned
to its SHA-256. The file it installs is checked the same way, whatever the tap says:

```sh
gh attestation verify "$(brew --prefix)/bin/adpdf" \
  --repo AdCodicem/AdCodicem.Pdf \
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/preview.yml
```

with `release.yml` and `--source-ref refs/heads/main` once the formula follows a stable release, whose
`adpdf --version` shows no `-preview`. The Scoop manifest of [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket) installs the
`win-x64` executable the same way, checked and pinned, and the file it installs is checked in PowerShell:

```powershell
gh attestation verify "$(scoop prefix adpdf)\adpdf.exe" `
  --repo AdCodicem/AdCodicem.Pdf `
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/preview.yml
```

with the same signer for a stable release as above.

A preview is built and signed by `preview.yml`:

```sh
gh attestation verify ~/.nuget/packages/adcodicem.pdf/<version>/lib/net11.0/AdCodicem.Pdf.dll \
  --repo AdCodicem/AdCodicem.Pdf \
  --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/preview.yml
```

The command fails if the file changed after the build, if the attestation was not issued by GitHub's Sigstore
instance, or if the signer is not that workflow. Earlier previews, `0.1.1-preview.*`, carry no attestation.

Every preview published after `0.2.0-preview.831` is also tagged `preview/<version>`, on the commit it was built
from, and has a GitHub prerelease of that name whose notes list what changed since the previous preview, the
security advisories it fixes included, and carrying the attestation bundle, `AdCodicem.Pdf.<version>.sigstore.json`,
and, from the first preview built after [#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036), `adpdf`'s
executables with their notices; each package's `releaseNotes` links to it. The tag, the commit named by
the package's nuspec (`<repository commit="…">`) and the commit in the attestation are the same. Earlier previews
have none of these, and are not given them after the fact.

What the library defends against, where each defense lives, and the defenses still missing are written down in
the [threat model](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/docs/threat-model.md).
