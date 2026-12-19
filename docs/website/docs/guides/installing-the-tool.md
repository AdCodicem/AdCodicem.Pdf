---
title: Install the tool
description: Install adpdf as a .NET tool, Native AOT on the platforms that have a build, or take its executable from a release.
---

# Install the tool

`adpdf`, the command-line tool, comes two ways: as a .NET tool, installed with `dotnet tool install`, and as an
executable attached to every release, which needs nothing installed. [The adpdf command](../reference/tool/index.md)
describes it; [Use the command-line tool](use-the-command-line-tool.md) puts it to work.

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

Installing it takes the .NET SDK 10 or later, which picks the build made for the machine:

| Machine | Build installed | Needs to run |
|---|---|---|
| Linux x64, glibc 2.28 or later (RHEL 8, Debian 10, Ubuntu 20.04 and later) | Native AOT | Nothing |
| Linux x64, musl (Alpine) | Native AOT | Nothing |
| Windows x64 | Native AOT | Nothing |
| macOS Arm64 | Native AOT | Nothing |
| Any other: Linux Arm64, Windows Arm64, macOS x64… | Framework-dependent | The .NET 11 runtime |

The framework-dependent build answers exactly as the Native AOT one does, and runs wherever the .NET 11 runtime
does. To install it on a machine that has a Native AOT build, name it instead of `AdCodicem.Pdf.Tool`:

```bash
dotnet tool install --global AdCodicem.Pdf.Tool.any --prerelease
```

## As an executable from a release

Every [release](https://github.com/AdCodicem/AdCodicem.Pdf/releases), stable or preview, attaches the Native AOT
executables, one file each with nothing to install beside it:

| File | Platform |
|---|---|
| `adpdf-<version>-linux-x64` | Linux x64, glibc 2.28 or later |
| `adpdf-<version>-linux-musl-x64` | Linux x64, musl (Alpine) |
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

On macOS, a file a browser downloaded is quarantined, and the executable is not notarized by Apple: once the
attestation is verified, `xattr -d com.apple.quarantine adpdf` lets it run. A file `gh release download` or `curl`
fetched is not quarantined.

The executables answer every command exactly as the .NET tool does: CI runs the Linux one and the .NET tool over every
document of the corpus and compares their output byte for byte.
