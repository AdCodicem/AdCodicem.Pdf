---
title: Install the tool
description: Install adpdf as a .NET tool, Native AOT on the platforms that have a build, with Homebrew on macOS and Linux, Scoop on Windows, a Debian or RPM package on Linux, run its container image, or take its executable from a release.
---

# Install the tool

`adpdf`, the command-line tool, comes three ways: as a .NET tool, installed with `dotnet tool install`; as an
executable attached to every release since [#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036), which
runs without .NET; as that executable installed by Homebrew on macOS and Linux, by Scoop on Windows, or by a
Debian or RPM package that a release attaches; and as a container image.
[The adpdf command](../reference/tool/index.md) describes it; [Use the command-line tool](use-the-command-line-tool.md)
puts it to work.

## As a .NET tool

From nuget.org, for your user on the machine (a preview, while the library has no stable release):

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
| Linux x64, musl (Alpine 3.15 and later) | Native AOT | 10 or later | OpenSSL's `libssl`, 1.1 or 3 |
| Windows x64 | Native AOT | 10 or later | Nothing |
| macOS Arm64, macOS 14 or later | Native AOT | 10 or later | Nothing |
| Any other: Linux Arm64, Windows Arm64, macOS x64… | Framework-dependent | 11 or later | The .NET 11 runtime |

An SDK older than 11 refuses the framework-dependent build, which is built for .NET 11, with `The settings file in
the tool's NuGet package is invalid: Settings file 'DotnetToolSettings.xml' was not found in the package`. On Linux,
most distributions install `libssl`; a minimal container image may lack it (`apt-get install libssl3`,
`dnf install openssl-libs`, `apk add libssl3`), and then every command that writes a PDF — `repair`, `merge`, `pages`,
`attachments add` and `remove` — aborts with `No usable version of libssl was found` and exit code 134.

The framework-dependent build answers as the Native AOT one does, and runs wherever the .NET 11 runtime does. To
install it on a machine that has a Native AOT build, name it instead of `AdCodicem.Pdf.Tool`:

```bash
dotnet tool install --global AdCodicem.Pdf.Tool.any --prerelease
```

## With Homebrew

On macOS Arm64, macOS 14 or later, and on Linux x64, glibc 2.28 or later,
[the project's tap](https://github.com/AdCodicem/homebrew-tap) installs the executable a release attaches, with its
notices:

```bash
brew install adcodicem/tap/adpdf
adpdf --version
```

`brew upgrade adpdf` takes the latest. The formula follows the latest stable release, or the latest preview while
there is none; the tap's workflow updates it each day. The file installed, `$(brew --prefix)/bin/adpdf`, is the
release's executable, and verifies as
[`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md#verifying-a-release) says. Homebrew
does not quarantine a formula's download, so macOS runs the executable, which is not notarized, without asking: the
tap's workflow checks it for each release. On Linux, the executable needs OpenSSL's `libssl`, as the table above says.
Elsewhere, use Scoop on Windows, or install the .NET tool, or on musl take the executable from a release.

## With Scoop

On Windows x64, [the project's bucket](https://github.com/AdCodicem/scoop-bucket) installs the executable a release
attaches, with its notices:

```powershell
scoop bucket add adcodicem https://github.com/AdCodicem/scoop-bucket
scoop install adcodicem/adpdf
adpdf --version
```

`scoop update adpdf` takes the latest. The manifest follows the latest stable release, or the latest preview while
there is none; the bucket's workflow updates it each day. The file installed, `$(scoop prefix adpdf)\adpdf.exe`, is
the release's executable, and verifies as
[`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md#verifying-a-release) says. Where Smart
App Control is on, Windows may refuse it, as [the section on executables](#as-an-executable-from-a-release) says.

## With a Debian or RPM package

On Linux x64, every release since [#1089](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089) attaches the
linux-x64 executable as a Debian package and an RPM package. Each installs it as `/usr/bin/adpdf`, with its notices in
`/usr/share/doc/adpdf`, and has the package manager install what it needs: glibc 2.28 or later and OpenSSL's `libssl`.
Download the one your system takes from the [release](https://github.com/AdCodicem/AdCodicem.Pdf/releases), check it as
[`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md#verifying-a-release) says, then
install it:

```bash
sudo apt install ./adpdf-<version>-linux-x64.deb   # Debian 10, Ubuntu 20.04 and later
sudo dnf install ./adpdf-<version>-linux-x64.rpm   # RHEL 8 and later, Fedora
adpdf --version
```

No repository serves them: a later version installs the same way, over the one before, and `sudo apt remove adpdf` or
`sudo dnf remove adpdf` removes it.

## With Docker

From [#1089](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089) on, a version whose image passed its checks is
also a container image for `linux/amd64`, `ghcr.io/adcodicem/adpdf:<version>`: the linux-musl-x64 executable on Alpine, as its entry point. `latest`
names the latest stable release; a preview has its version's tag alone. Check the image as
[`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md#verifying-a-release) says, then run it
on the current directory, mounted on `/work`, as your own user, so that what it writes is yours:

```bash
docker run --rm --network none --user "$(id -u):$(id -g)" --volume "$PWD:/work" \
  ghcr.io/adcodicem/adpdf:<version> repair document.pdf -o repaired.pdf
```

`adpdf` opens no connection, so `--network none` costs nothing. Without `--user`, it runs as the image's own user,
uid 10001, which writes only where that user may.

## As an executable from a release

Every [release](https://github.com/AdCodicem/AdCodicem.Pdf/releases) since
[#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036), stable or preview, attaches the Native AOT executables,
one file each, needing only what the table above says:

| File | Platform |
|---|---|
| `adpdf-<version>-linux-x64` | Linux x64, glibc 2.28 or later (RHEL 8, Debian 10, Ubuntu 20.04 and later) |
| `adpdf-<version>-linux-musl-x64` | Linux x64, musl (Alpine 3.15 and later) |
| `adpdf-<version>-win-x64.exe` | Windows x64 |
| `adpdf-<version>-osx-arm64` | macOS Arm64, macOS 14 or later |

Each is the same file the .NET tool installs on that platform, and carries the release's signed build provenance
attestation. Check it before running it, with the [GitHub CLI](https://cli.github.com/), as
[`SECURITY.md`](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/SECURITY.md#verifying-a-release) says: the
command it gives fails if the file changed after the build, or was not built from `main` by the release's workflow.
Then name it `adpdf` (`adpdf.exe` on Windows), put it on your `PATH`, and on Linux and macOS make it executable:

```bash
mv adpdf-<version>-linux-x64 adpdf
chmod +x adpdf
./adpdf --version
```

The executables are not code-signed. On macOS, a file a browser downloaded is quarantined, and the executable is not
notarized by Apple: once the attestation is verified, `xattr -d com.apple.quarantine adpdf` lets it run. A file
`gh release download` or `curl` fetched is not quarantined. On Windows, SmartScreen may warn about a downloaded
executable it does not know: once the attestation is verified, *More info*, then *Run anyway*, lets it run. Where Smart
App Control is on, Windows may refuse the executable however it arrived, the .NET tool's included.

Beside the executables, each release attaches the notices of what they contain: `NOTICE`, this project's,
`LICENSE-arlington-pdf-model`, and the license and third-party notices of the .NET runtime each executable compiles in,
`LICENSE-dotnet.txt` and `THIRD-PARTY-NOTICES-dotnet.txt`.

The executables answer every command as the .NET tool does: CI runs each one and the .NET tool, on its system, over
every document of the corpus, and compares their output byte for byte. Only a document nested deeper than the limits
allow, read with `--no-limits`, is cut at another depth, each build's stack holding a different number of levels.
