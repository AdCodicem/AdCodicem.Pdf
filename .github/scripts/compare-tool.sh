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
  for verb in info validate repair pages merge attachments annotations layers flatten outline stamp normalize impose; do
    extra=()
    [[ "$verb" == repair ]] && extra=(-o "$work/aot.pdf" --overwrite)
    [[ "$verb" == pages ]] && extra=(-o "$work/aot.pdf" --overwrite select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/aot.pdf" --overwrite "$file:1")
    [[ "$verb" == stamp ]] && extra=(-o "$work/aot.pdf" --overwrite --text "Page {page}" --position bottom-right --remove-broken-claims)
    [[ "$verb" == normalize ]] && extra=(-o "$work/aot.pdf" --overwrite --flatten-rotation --fit a4 --margins 20)
    [[ "$verb" == flatten ]] && extra=(-o "$work/aot.pdf" --overwrite --layers --remove-broken-claims)
    [[ "$verb" == impose ]] && extra=(-o "$work/aot.pdf" --overwrite --grid 2x1 --sheet a4)
    [[ "$verb" == attachments || "$verb" == annotations || "$verb" == layers ]] && extra=(list)
    [[ "$verb" == outline ]] && extra=(export)
    set +e
    "$aot" "$verb" "$file" --json ${extra[@]+"${extra[@]}"} >"$work/aot.out" 2>"$work/aot.err"; aot_code=$?
    [[ "$verb" == repair ]] && extra=(-o "$work/dll.pdf" --overwrite)
    [[ "$verb" == pages ]] && extra=(-o "$work/dll.pdf" --overwrite select "z,1" --incremental)
    [[ "$verb" == merge ]] && extra=(-o "$work/dll.pdf" --overwrite "$file:1")
    [[ "$verb" == stamp ]] && extra=(-o "$work/dll.pdf" --overwrite --text "Page {page}" --position bottom-right --remove-broken-claims)
    [[ "$verb" == normalize ]] && extra=(-o "$work/dll.pdf" --overwrite --flatten-rotation --fit a4 --margins 20)
    [[ "$verb" == flatten ]] && extra=(-o "$work/dll.pdf" --overwrite --layers --remove-broken-claims)
    [[ "$verb" == impose ]] && extra=(-o "$work/dll.pdf" --overwrite --grid 2x1 --sheet a4)
    [[ "$verb" == attachments || "$verb" == annotations || "$verb" == layers ]] && extra=(list)
    [[ "$verb" == outline ]] && extra=(export)
    dotnet "$dll" "$verb" "$file" --json ${extra[@]+"${extra[@]}"} >"$work/dll.out" 2>"$work/dll.err"; dll_code=$?
    set -e
    if [[ "$aot_code" != "$dll_code" ]] || ! cmp -s "$work/aot.out" "$work/dll.out" || ! cmp -s "$work/aot.err" "$work/dll.err"; then
      echo "::error::adpdf $verb $file: the AOT binary answered $aot_code, the dotnet tool $dll_code." >&2
      diff "$work/dll.out" "$work/aot.out" | head -20 >&2 || true
      diff "$work/dll.err" "$work/aot.err" | head -20 >&2 || true
      exit 1
    fi
    if [[ "$verb" == repair || "$verb" == pages || "$verb" == merge || "$verb" == stamp || "$verb" == normalize || "$verb" == impose || "$verb" == flatten ]] && [[ "$aot_code" -le 1 ]] && ! cmp -s "$work/aot.pdf" "$work/dll.pdf"; then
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

# Runs both with the arguments given, the one that begins with @, if any, the file each writes, and holds the two to the same answer and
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
    || { [[ "$aot_code" == 0 && -n "$written" ]] && ! cmp -s "$work/aot$written" "$work/dll$written"; }; then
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
# M09's verbs: marks of each kind, one from the options and several from a plan, boxes and a booklet.
cat >"$work/marks.json" <<PLAN
{ "marks": [
  { "kind": "stamp", "elements": [{ "kind": "text", "text": "COPY {label}" }, { "kind": "rule" }, { "kind": "barcode", "barcode": "qr?data=COPY" }], "frame": {}, "place": "topRight" },
  { "kind": "headerFooter", "footer": { "center": "Page {page} / {pages}" } }
] }
PLAN
for file in "${contract[@]}"; do
  same stamp "$file" -o @.pdf --overwrite --plan "$work/marks.json" --remove-broken-claims --json
done
same stamp "${contract[0]}" -o @.pdf --overwrite --text "Page {page}" --position bottom-right --opacity 0.5 --angle 90 --incremental --json
same stamp "${contract[0]}" -o @.pdf --overwrite --image "$corpus/vendor/pngsuite/ch1n3p04.png" --json
same stamp "${contract[0]}" -o @.pdf --overwrite --pdf "${contract[3]}:1" --under --json
same stamp "${contract[0]}" -o @.pdf --overwrite --barcode "code128?data=ABC-1" --json
same barcode ean13 --data 4006381333931 -o @.pdf --overwrite --json
same barcode datamatrix --data "(01)09506000134352(10)ABC" --gs1 --width 40 -o @.pdf --overwrite --json
same normalize "${contract[0]}" -o @.pdf --overwrite --boxes "trim=10,10,500,700" --crop 10 --move-origin --fold-user-unit --json
same impose "${contract[0]}" -o @.pdf --overwrite --booklet --borders --json
# A set numbered: each binary in a folder of its own, so that both name the same files.
mkdir "$work/aot-set" "$work/dll-set"
set_of=()
for file in "${contract[@]}"; do set_of+=("$(cd "$(dirname "$file")" && pwd)/$(basename "$file")"); done
aot_path="$(cd "$(dirname "$aot")" && pwd)/$(basename "$aot")"
dll_path="$(cd "$(dirname "$dll")" && pwd)/$(basename "$dll")"
numbering=(bates "${set_of[@]}" -o out --prefix ABC --digits 3 --start 999 --labels --barcode code128 --map map.json --remove-broken-claims --json)
(cd "$work/aot-set" && "$aot_path" "${numbering[@]}" >run.json)
(cd "$work/dll-set" && dotnet "$dll_path" "${numbering[@]}" >run.json)
if ! diff -r "$work/dll-set" "$work/aot-set" >&2; then
  echo "::error::adpdf bates of the contract set: the AOT binary and the dotnet tool differ." >&2
  exit 1
fi
compared=$((compared + 1))
same stamp "${contract[0]}" -o @.pdf --overwrite --piece 2.1 --firm "Cabinet Martin" --remove-broken-claims --json
# M10's verb that reads a bill: checked, with faults and without, drawn alone, and added to a document.
cat >"$work/bill.json" <<BILL
{ "account": "CH44 3199 9123 0008 8901 2", "amount": 1949.75, "reference": "21 00000 00003 13947 14300 09017",
  "creditor": { "name": "Max Muster & Söhne", "street": "Musterstrasse", "buildingNumber": "123", "postalCode": "8000", "town": "Seldwyla", "country": "CH" } }
BILL
echo '{ "account": "CH44", "currency": "GBP" }' >"$work/faults.json"
same qrbill "$work/faults.json" --check
same qrbill "$work/faults.json" --language fr -o @.pdf --overwrite --json
same qrbill "$work/bill.json" --check --json
same qrbill "$work/bill.json" --language de -o @.pdf --overwrite --json
same qrbill "$work/bill.json" --language it -o @.pdf --overwrite --page slip --json
for file in "${contract[@]}"; do
  same qrbill "$work/bill.json" --language en -o @.pdf --overwrite --append-to "$file" --remove-broken-claims --json
done
# M11's verbs: notes written by hand, removed and drawn, those of a reviewed copy carried to another, a stamp as an annotation or in a layer, and layers.
cat >"$work/notes.json" <<NOTES
{ "annotations": [
  { "page": 1, "type": "Highlight", "area": [100, 600, 300, 612], "by": "Me Martin", "saying": "À voir", "at": "2026-12-31T12:00:00Z", "layer": "Review", "replies": [{ "by": "Me Durand", "state": "Accepted" }] },
  { "page": 1, "type": "FreeText", "area": [100, 500, 300, 540], "saying": "To be signed", "callout": [[20, 20]] },
  { "page": 1, "type": "Link", "area": [100, 400, 300, 412], "saying": "Site", "target": { "uri": "https://example.com" } },
  { "page": 1, "type": "Widget" } ] }
NOTES
echo '{ "annotations": [{ "page": 1, "type": "Text", "strokes": [] }] }' >"$work/wrong.json"
for file in "${contract[@]}"; do
  same annotations "$file" add "$work/notes.json" -o @.pdf --overwrite --remove-broken-claims --json
  same stamp "$file" -o @.pdf --overwrite --text "RECEIVED {page}" --as-annotation --by "Me Martin" --remove-broken-claims --json
  same stamp "$file" -o @.pdf --overwrite --text "PAPER" --print-only --layer "Office use" --remove-broken-claims --json
  "$aot" annotations "$file" add "$work/notes.json" -o "$work/noted.pdf" --overwrite --remove-broken-claims >/dev/null
  same annotations "$work/noted.pdf" remove --type highlight --by "Me Martin" --before 2027-01-01 -o @.pdf --overwrite --incremental --json
  same flatten "$work/noted.pdf" --as printed --type FreeText --pages 1 -o @.pdf --overwrite --remove-broken-claims --json
done
same annotations "${contract[0]}" add "$work/wrong.json" -o @.pdf --overwrite
"$aot" annotations "$corpus/documents/contract/pdfjs-contract-fr-annotated-in-editor.pdf" list --json >"$work/reviewed.json"
same annotations "${contract[0]}" add "$work/reviewed.json" -o @.pdf --overwrite --json
for file in "$corpus/documents/contract/pikepdf-contract-fr-layers.pdf" "$corpus/vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf"; do
  same layers "$file" remove "$("$aot" layers "$file" list --json | sed -n 's/^ *"name": "\([^"\\]*\)",$/\1/p' | tail -1)" -o @.pdf --overwrite --json
done
# A mark put, then taken out.
"$aot" stamp "${contract[0]}" -o "$work/marked.pdf" --overwrite --text COPY >/dev/null
same stamp "$work/marked.pdf" -o @.pdf --overwrite --remove stamp --json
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
