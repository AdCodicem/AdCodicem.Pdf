#!/usr/bin/env bash
# Prints what preview.yml's notes job appends to the notes preview-notes.mjs writes: the packages the preview pushes,
# each linked to its page on nuget.org, adpdf's executables and Linux packages the prerelease attaches, and how to
# check them, as the stable release's body has them (.releaserc.json, releaseBodyTemplate).
#
# Usage: preview-notes-assets.sh <version> <ids> [<rids>]
#   <version>  the preview's version
#   <ids>      the IDs of the packages the pack job made, as package-ids.sh prints them, separated by spaces or new
#              lines: a tool packed per platform has one package per runtime identifier, <id>.<rid>, whose ID has a
#              hyphen (#1075)
#   <rids>     the runtime identifiers of the executables the prerelease attaches, separated the same way; empty or
#              absent when it attaches none
#
# Each value lands in Markdown and in a URL, so the version, every ID and every runtime identifier is checked before
# anything is printed, and refused with any other character. notes-scenarios.sh runs it on the IDs package-ids.sh
# prints for this repository.
set -euo pipefail

(( $# == 2 || $# == 3 )) || { echo "usage: preview-notes-assets.sh <version> <ids> [<rids>]" >&2; exit 2; }
version="$1"
# One line each: read stops at the first new line.
ids_line="${2//$'\n'/ }"
rids_line="${3:-}"
rids_line="${rids_line//$'\n'/ }"
read -ra ids <<<"$ids_line"
read -ra rids <<<"$rids_line"

[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+-preview\.[0-9]+$ ]] ||
  { echo "::error::'$version' is not a preview version." >&2; exit 1; }
(( ${#ids[@]} > 0 )) || { echo "::error::The pack job named no package." >&2; exit 1; }
for id in "${ids[@]}"; do
  [[ "$id" =~ ^[A-Za-z0-9.-]+$ ]] || { echo "::error::'$id' is not a package ID." >&2; exit 1; }
done
# The linux job builds the .deb and the .rpm from the linux-x64 executable, whenever there is one.
linux=false
for rid in "${rids[@]}"; do
  [[ "$rid" =~ ^[a-z0-9.-]+$ ]] || { echo "::error::'$rid' is not a runtime identifier." >&2; exit 1; }
  [[ "$rid" == linux-x64 ]] && linux=true
done

echo
echo "### NuGet packages"
echo
echo "| Package | Version |"
echo "| --- | --- |"
for id in "${ids[@]}"; do
  echo "| \`$id\` | [$version](https://www.nuget.org/packages/$id/$version) |"
done
echo
if (( ${#rids[@]} > 0 )); then
  echo "### adpdf executables"
  echo
  echo "\`dotnet tool install AdCodicem.Pdf.Tool\` installs the Native AOT build of its platform, or the framework-dependent one elsewhere. The same executables are attached, to run without .NET:"
  echo
  for rid in "${rids[@]}"; do
    extension=""
    [[ "$rid" == win-* ]] && extension=.exe
    echo "- \`adpdf-$version-$rid$extension\`"
  done
  echo
  echo "Each executable compiles in the .NET runtime and libraries (MIT, Copyright (c) .NET Foundation and Contributors) with the third-party software they include. Their notices are attached beside the executables, with this project's: \`NOTICE\`, \`LICENSE-arlington-pdf-model\`, \`LICENSE-dotnet.txt\` and \`THIRD-PARTY-NOTICES-dotnet.txt\`."
  echo
  if [[ "$linux" == true ]]; then
    echo "The linux-x64 executable also comes as a Debian and an RPM package, which install it as \`/usr/bin/adpdf\` with its notices: \`adpdf-$version-linux-x64.deb\` and \`adpdf-$version-linux-x64.rpm\`."
    echo
  fi
fi
echo "A preview carries no guarantee: its API may change or disappear in the next one ([docs/releasing.md](https://github.com/AdCodicem/AdCodicem.Pdf/blob/main/docs/releasing.md#what-a-preview-promises-nothing))."
if (( ${#rids[@]} > 0 )); then
  # The most common platform as the example, whatever order the list has.
  example="${rids[0]}"
  for rid in "${rids[@]}"; do [[ "$rid" == linux-x64 ]] && example="linux-x64"; done
  packaged="" checked="an executable is"
  [[ "$linux" == true ]] && packaged=" and Linux package" checked="an executable or a Linux package is"
  echo "Every package, every assembly inside it and every executable$packaged carries a signed build provenance attestation (\`AdCodicem.Pdf.$version.sigstore.json\`, attached). nuget.org re-signs each \`.nupkg\`, which changes its digest, but leaves the assemblies as they were packed, so a package restored from nuget.org is checked through one of them; $checked checked as it is:"
else
  echo "Every package and every assembly inside it carries a signed build provenance attestation (\`AdCodicem.Pdf.$version.sigstore.json\`, attached). nuget.org re-signs each \`.nupkg\`, which changes its digest, but leaves the assemblies as they were packed, so a package restored from nuget.org is checked through one of them:"
fi
echo
echo '```sh'
echo "gh attestation verify ~/.nuget/packages/adcodicem.pdf/$version/lib/net11.0/AdCodicem.Pdf.dll --repo AdCodicem/AdCodicem.Pdf --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/preview.yml"
if (( ${#rids[@]} > 0 )); then
  echo "gh attestation verify adpdf-$version-$example --repo AdCodicem/AdCodicem.Pdf --signer-workflow AdCodicem/AdCodicem.Pdf/.github/workflows/preview.yml"
fi
echo '```'
