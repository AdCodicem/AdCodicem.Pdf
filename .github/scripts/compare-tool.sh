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
  for verb in info validate repair pages merge attachments outline; do
    extra=()
    [[ "$verb" == repair ]] && extra=(-o "$work/aot.pdf" --overwrite)
    [[ "$verb" == pages ]] && extra=(-o "$work/aot.pdf" --overwrite select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/aot.pdf" --overwrite "$file:1")
    [[ "$verb" == attachments ]] && extra=(list)
    [[ "$verb" == outline ]] && extra=(export)
    set +e
    "$aot" "$verb" "$file" --json ${extra[@]+"${extra[@]}"} >"$work/aot.out" 2>"$work/aot.err"; aot_code=$?
    [[ "$verb" == repair ]] && extra=(-o "$work/dll.pdf" --overwrite)
    [[ "$verb" == pages ]] && extra=(-o "$work/dll.pdf" --overwrite select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/dll.pdf" --overwrite "$file:1")
    [[ "$verb" == attachments ]] && extra=(list)
    [[ "$verb" == outline ]] && extra=(export)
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
"$aot" merge -o "$work/aot.pdf" --overwrite "${contract[@]}" --json >"$work/aot.out"
dotnet "$dll" merge -o "$work/dll.pdf" --overwrite "${contract[@]}" --json >"$work/dll.out"
if ! cmp -s "$work/aot.out" "$work/dll.out" || ! cmp -s "$work/aot.pdf" "$work/dll.pdf"; then
  echo "::error::adpdf merge of the contract set: the AOT binary and the dotnet tool differ." >&2
  diff "$work/dll.out" "$work/aot.out" | head -20 >&2 || true
  exit 1
fi
compared=$((compared + 1))

# Runs both with the arguments given, the one that begins with @ the file each writes, and holds the two to the same answer and
# file.
same() {
  local args=() arg written=
  for arg in "$@"; do
    [[ "$arg" == @* ]] && written="${arg#@}"
    args+=("${arg/#@/$work/aot}")
  done
  set +e
  "$aot" "${args[@]}" >"$work/aot.out" 2>"$work/aot.err"; aot_code=$?
  args=()
  for arg in "$@"; do args+=("${arg/#@/$work/dll}"); done
  dotnet "$dll" "${args[@]}" >"$work/dll.out" 2>"$work/dll.err"; dll_code=$?
  set -e
  if [[ "$aot_code" != "$dll_code" ]] || ! cmp -s "$work/aot.out" "$work/dll.out" || ! cmp -s "$work/aot.err" "$work/dll.err" \
    || { [[ "$aot_code" == 0 ]] && ! cmp -s "$work/aot$written" "$work/dll$written"; }; then
    echo "::error::adpdf $*: the AOT binary ($aot_code) and the dotnet tool ($dll_code) differ." >&2
    diff "$work/dll.out" "$work/aot.out" | head -20 >&2 || true
    diff "$work/dll.err" "$work/aot.err" | head -20 >&2 || true
    exit 1
  fi
  compared=$((compared + 1))
}

# M07's verbs that write from other inputs than one PDF file: every image of the corpus, refused or not, a collation, and an
# outline put in another document.
while IFS= read -r -d '' file; do
  same images -o @.pdf --overwrite "$file" --json
done < <(find "$corpus/documents" "$corpus/vendor" \( -name '*.jpg' -o -name '*.jp2' -o -name '*.tif' -o -name '*.png' \) -print0 | LC_ALL=C sort -z)

same collate -o @.pdf --overwrite "${contract[0]}" "${contract[3]}" --by duplex --json
"$aot" outline "$corpus/documents/report/libreoffice-report-fr.pdf" export -o "$work/outline.json" >/dev/null
same outline "$corpus/documents/report/libreoffice-report-fr.pdf" import "$work/outline.json" -o @.pdf --overwrite --json
# An archive for each strategy, as split replaces none; the guide has bookmarks, and links from one part to another.
for by in count=20 outline size=100KB 'ranges=1;z'; do
  same split "$corpus/vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf" --by "$by" -o "@-${by%%=*}.zip" --json
done
same split "$corpus/vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf" --by labels -o @-labels.zip --json
same split "$corpus/documents/scan/qpdf-scan-batch-blank-separators.pdf" --by blank --keep-separators -o @-blank.zip --json
same merge -o @.pdf --overwrite "${contract[0]}" "${contract[3]}:1" --links keep --json
same split "$corpus/vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf" --by count=20 --keep-unused-resources -o @-unused.zip --json
# A file that exists, refused and then replaced.
echo there >"$work/there.pdf"
same repair "${contract[0]}" -o "$work/there.pdf"
same repair "${contract[0]}" -o @.pdf --overwrite --json
same unpack "$corpus/documents/contract/qpdf-portfolio-fr-folders.pdf" -o @.pdf --overwrite --json

# A document on the standard output, its report on the standard error: a descriptor .NET opens otherwise than a file. Windows
# has no such name, and Git Bash would hand the tool the path of a file for it.
same_piped() {
  "$aot" "$@" -o /dev/stdout 2>"$work/aot.err" | cat >"$work/aot.pdf"
  dotnet "$dll" "$@" -o /dev/stdout 2>"$work/dll.err" | cat >"$work/dll.pdf"
  if ! cmp -s "$work/aot.pdf" "$work/dll.pdf" || ! cmp -s "$work/aot.err" "$work/dll.err"; then
    echo "::error::adpdf $* into a pipe: the AOT binary and the dotnet tool differ." >&2
    exit 1
  fi
  compared=$((compared + 1))
}
case "$(uname -s)" in
  MINGW* | MSYS* | CYGWIN*) ;;
  *) same_piped repair "${contract[0]}" --mode rebuild --json ;;
esac

echo "The AOT binary and the dotnet tool agree on $compared runs."
