---
title: Install the tool
description: Install adpdf as a .NET tool, or take its Native AOT binary where no .NET runtime is installed.
---

# Install the tool

`adpdf`, the command-line tool, comes two ways: as a .NET tool, which needs the .NET 11 runtime, and as a Native AOT
binary, which needs nothing. [The adpdf command](../reference/tool/index.md) describes it;
[Use the command-line tool](use-the-command-line-tool.md) puts it to work.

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

## As a Native AOT binary

Where no .NET runtime is installed, the same program is built as one file with nothing to install beside it: `adpdf`
for Linux (x64) and macOS (Arm64), `adpdf.exe` for Windows (x64). CI builds the three on every change and keeps them
with the run for 14 days, as the artifacts `adpdf-linux-x64`, `adpdf-win-x64` and `adpdf-osx-arm64`; releases do not
attach them yet. Take them only from a run of `main` in this repository's Actions: a run of a pull request builds what
its author pushed, a fork's included. Unlike the packages, no attestation proves where an artifact was built
([`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md)). Put the file on your `PATH`, and
on Linux and macOS make it executable:

```bash
chmod +x adpdf
./adpdf --version
```

The binary answers every command exactly as the .NET tool does: CI runs both over every document of the corpus and
compares their output byte for byte.
