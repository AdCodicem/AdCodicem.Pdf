# 66. adpdf is Native AOT per platform, with a framework-dependent fallback

Date: 2026-12-19

## Status

Accepted on 2026-12-18 by the maintainer, choosing "AOT per RID with a fallback" for #1071, with #1036 in the same
change. Amends D08 ([ADR 9](0009-a-dependency-free-core-plus-satellites.md)) for the tool's package alone. Implemented
by the pull request that closes #1071 and #1036.

## Context

`AdCodicem.Pdf.Tool` was packed framework-dependent and platform-agnostic: `dotnet tool install` gave every machine
`adpdf.dll`, run under the JIT, which pays 100 to 250 ms before any work and ten times the Native AOT executable's time
in all (#1066, #1071). The Native AOT executables CI built were kept with the run for fourteen days, attached to no
release and attested by nothing (#1036).

The .NET 10 SDK packs a tool per runtime identifier: a pointer package lists one package per platform, and
`dotnet tool install` takes the one that fits the machine through the runtime identifier graph, or `any` when none
does. Native AOT does not compile across systems, and a Native AOT executable needs the C library it was linked
against, at that version or later.

## Decision

We will pack `adpdf` Native AOT for `linux-x64`, `linux-musl-x64`, `win-x64` and `osx-arm64`, framework-dependent as
`AdCodicem.Pdf.Tool.any` for every other platform, behind the pointer package `AdCodicem.Pdf.Tool`:

- Each Native AOT package is packed on a runner of its system (`pack-native.yml`), the Linux ones in a container
  pinned by digest: AlmaLinux 8, so that the glibc executable needs 2.28, and the .NET SDK's Alpine image for Native
  AOT, for musl, which the graph would otherwise serve the glibc executable.
- `ci.yml`, `preview.yml` and `release.yml` all call that workflow; the whole set is checked once it is together, every
  pointer with every platform package it names, and the platform packages are pushed before their pointer.
- Every release and prerelease attaches the four executables, `adpdf-<version>-<rid>`, copied byte for byte out of
  their packages, with their notices, and attests them with the packages.
- The platforms packed are those the packed commit lists, so that a repair of an older commit packs what it packed.

## Rejected alternatives

- **ReadyToRun in a framework-dependent package per platform.** Halves the start-up time, where Native AOT divides it
  by ten, and still needs the .NET runtime.
- **The executables on releases alone, the tool left framework-dependent.** The documented way to install, `dotnet
  tool install`, would have kept the JIT's cost.
- **Native AOT for every platform .NET supports.** Each one is a runner, a package and a release asset more, for
  machines nobody asked for; `any` serves them.
- **Linking the Linux executable on `ubuntu-latest`.** It needed glibc 2.34, which RHEL 8 and its kin lack.

## Consequences

- `dotnet tool install AdCodicem.Pdf.Tool` gives the four platforms an executable that needs no .NET runtime, and
  `AdCodicem.Pdf.Tool.any` installs the framework-dependent tool by name anywhere; which SDK installs which, and what
  each needs to run, is the guide's that says how to install it (`docs/website/docs/guides/installing-the-tool.md`).
- A release takes four more runners and five more packages; one leg red stops it, before anything is pushed.
- The executables carry the .NET runtime and the Arlington PDF Model's tables compiled in: their packages carry
  `NOTICE`, the model's license and .NET's notices, and each release attaches them beside the executables.
- The tool runs on a thread of its own, with an 8 MiB stack: under Native AOT on musl, the main thread's stack is
  misread, and every document read as nested too deep.
- The glibc executable's compiler comes from AlmaLinux's mirrors, by branch (`docs/security-assessment.md`, *Residual
  risks*). Moving the floor past glibc 2.28, or the SDK's image to another Alpine release or feature band, is a
  person's change to a tag, never Renovate's, which moves the SDK image by its patch alone.
- A servicing fix of the .NET runtime reaches the executables only when they are packed again: a preview takes it
  with the `global.json` bump that Renovate proposes, a stable release with a dispatch (`docs/security-assessment.md`,
  *Residual risks*).
