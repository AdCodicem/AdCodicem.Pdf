#!/usr/bin/env bash
# Runs adpdf's Native AOT binary and the dotnet tool over every committed corpus document, and fails on the first
# document where they differ: in the exit code, the JSON on the standard output or the standard error. The in-process
# tests (CorpusToolTests) hold the dotnet tool to the schemas and the manifest; this holds the AOT binary to it, so
# that trimming or AOT compilation cannot change what a verb answers (M06, slice 12).
#
# Usage: compare-tool.sh <aot-binary> <adpdf.dll> [corpus-dir]
#
# Run on every system pack-native.yml packs for (native-check.sh): an empty array is expanded through ${a[@]+...},
# which the bash 3.2 of macOS reads as unset under set -u otherwise.
set -euo pipefail

aot="${1:?AOT binary required}"
dll="${2:?adpdf.dll required}"
corpus="${3:-tests/corpus}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

compared=0
while IFS= read -r -d '' file; do
  for verb in info validate repair pages merge attachments; do
    extra=()
    [[ "$verb" == repair ]] && extra=(-o "$work/aot.pdf")
    [[ "$verb" == pages ]] && extra=(-o "$work/aot.pdf" select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/aot.pdf" "$file:1")
    [[ "$verb" == attachments ]] && extra=(list)
    set +e
    "$aot" "$verb" "$file" --json ${extra[@]+"${extra[@]}"} >"$work/aot.out" 2>"$work/aot.err"; aot_code=$?
    [[ "$verb" == repair ]] && extra=(-o "$work/dll.pdf")
    [[ "$verb" == pages ]] && extra=(-o "$work/dll.pdf" select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/dll.pdf" "$file:1")
    [[ "$verb" == attachments ]] && extra=(list)
    dotnet "$dll" "$verb" "$file" --json ${extra[@]+"${extra[@]}"} >"$work/dll.out" 2>"$work/dll.err"; dll_code=$?
    set -e
    if [[ "$aot_code" != "$dll_code" ]] || ! cmp -s "$work/aot.out" "$work/dll.out" || ! cmp -s "$work/aot.err" "$work/dll.err"; then
      echo "::error::adpdf $verb $file: the AOT binary answered $aot_code, the dotnet tool $dll_code." >&2
      diff "$work/dll.out" "$work/aot.out" | head -20 >&2 || true
      diff "$work/dll.err" "$work/aot.err" | head -20 >&2 || true
      exit 1
    fi
    if [[ "$verb" == repair || "$verb" == pages || "$verb" == merge ]] && [[ "$aot_code" -le 1 ]] && ! cmp -s "$work/aot.pdf" "$work/dll.pdf"; then
      echo "::error::adpdf $verb $file: the AOT binary and the dotnet tool wrote different files." >&2
      exit 1
    fi
    compared=$((compared + 1))
  done
done < <(find "$corpus/documents" "$corpus/vendor" -name '*.pdf' -print0 | LC_ALL=C sort -z)

# The contract set merged whole, as M06's acceptance merges it (CorpusToolTests.Merge_matches_the_api holds the dotnet
# tool to the assembly service): the AOT binary writes the same bytes.
contract=(
  "$corpus/documents/contract/chromium-contract-fr.pdf"
  "$corpus/vendor/uk-ogl/word2019-ccs-contract-schedule.pdf"
  "$corpus/vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf"
  "$corpus/documents/report/chromium-report-fr.pdf"
)
"$aot" merge -o "$work/aot.pdf" "${contract[@]}" --json >"$work/aot.out"
dotnet "$dll" merge -o "$work/dll.pdf" "${contract[@]}" --json >"$work/dll.out"
if ! cmp -s "$work/aot.out" "$work/dll.out" || ! cmp -s "$work/aot.pdf" "$work/dll.pdf"; then
  echo "::error::adpdf merge of the contract set: the AOT binary and the dotnet tool differ." >&2
  diff "$work/dll.out" "$work/aot.out" | head -20 >&2 || true
  exit 1
fi
compared=$((compared + 1))

echo "The AOT binary and the dotnet tool agree on $compared runs."
