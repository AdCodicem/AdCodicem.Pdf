---
title: Install the tool
description: Install adpdf as a .NET tool, Native AOT on the platforms that have a build, or take its executable from a release.
---

# Install the tool

`adpdf`, the command-line tool, comes two ways: as a .NET tool, installed with `dotnet tool install`, and as an
executable attached to every release from December 2026 on, which runs without .NET.
[The adpdf command](../reference/tool/index.md) describes it; [Use the command-line tool](use-the-command-line-tool.md)
puts it to work.

## As a .NET tool

From nuget.org, for every user of the machine (a preview, while the library has no stable release):

```bash
dotnet tool install --global AdCodicem.Pdf.Tool --prerelease
adpdf --version
```

Or for one repository only, recorded in its tool manifest so that everyone who clones it gets the same version:

```bash
dotnet new tool-manifest
dotnet tool install AdCodicem.Pdf.Tool --prerelease
dotnet adpdf --version
```

`dotnet tool update --global AdCodicem.Pdf.Tool --prerelease` takes the latest preview.

The .NET SDK picks the build made for the machine:

| Machine | Build installed | SDK to install it | Needs to run |
|---|---|---|---|
| Linux x64, glibc 2.28 or later | Native AOT | 10 or later | OpenSSL's `libssl`, 1.1 or 3 |
| Linux x64, musl 1.2.3 or later (Alpine 3.17 and later) | Native AOT | 10 or later | OpenSSL's `libssl`, 1.1 or 3 |
| Windows x64 | Native AOT | 10 or later | Nothing |
| macOS Arm64 | Native AOT | 10 or later | Nothing |
| Any other: Linux Arm64, Windows Arm64, macOS x64… | Framework-dependent | 11 or later | The .NET 11 runtime |

An SDK older than 11 refuses the framework-dependent build, which is built for .NET 11. On Linux, most distributions
install `libssl`; a minimal container image may lack it (`apt-get install libssl3`, `dnf install openssl-libs`), and
then the commands that compute a digest, `merge` among them, stop with `No usable version of libssl was found`.

The framework-dependent build answers exactly as the Native AOT one does, and runs wherever the .NET 11 runtime
does. To install it on a machine that has a Native AOT build, name it instead of `AdCodicem.Pdf.Tool`:

```bash
dotnet tool install --global AdCodicem.Pdf.Tool.any --prerelease
```

## As an executable from a release

Every [release](https://github.com/AdCodicem/AdCodicem.Pdf/releases) from December 2026 on, stable or preview, attaches
the Native AOT executables, one file each, needing only what the table above says:

| File | Platform |
|---|---|
| `adpdf-<version>-linux-x64` | Linux x64, glibc 2.28 or later (RHEL 8, Debian 10, Ubuntu 20.04 and later) |
| `adpdf-<version>-linux-musl-x64` | Linux x64, musl 1.2.3 or later (Alpine 3.17 and later) |
| `adpdf-<version>-win-x64.exe` | Windows x64 |
| `adpdf-<version>-osx-arm64` | macOS Arm64 |

Each is the same file the .NET tool installs on that platform, and carries the release's signed build provenance
attestation. Check it before running it, with the [GitHub CLI](https://cli.github.com/):

```bash
gh attestation verify adpdf-<version>-linux-x64 --repo AdCodicem/AdCodicem.Pdf
```

The command fails if the file changed after the build, or was not built by this repository's workflows
([`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md)). Then name it `adpdf` (`adpdf.exe`
on Windows), put it on your `PATH`, and on Linux and macOS make it executable:

```bash
mv adpdf-<version>-linux-x64 adpdf
chmod +x adpdf
./adpdf --version
```

The executables are not code-signed. On macOS, a file a browser downloaded is quarantined, and the executable is not
notarized by Apple: once the attestation is verified, `xattr -d com.apple.quarantine adpdf` lets it run. A file
`gh release download` or `curl` fetched is not quarantined. On Windows, SmartScreen may warn about a downloaded
executable it does not know: once the attestation is verified, *More info*, then *Run anyway*, lets it run.

Beside the executables, each release attaches the notices of what they contain: `NOTICE`, this project's,
`LICENSE-arlington-pdf-model`, and the license and third-party notices of the .NET runtime each executable compiles in,
`LICENSE-dotnet.txt` and `THIRD-PARTY-NOTICES-dotnet.txt`.

The executables answer every command exactly as the .NET tool does: CI runs each one and the .NET tool, on its system,
over every document of the corpus, and compares their output byte for byte.
