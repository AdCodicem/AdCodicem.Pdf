---
title: Use the command-line tool
description: Describe a received PDF, validate it in a script, repair it, edit its pages, merge files and take out or attach files, reading the exit code and the JSON.
---

# Use the command-line tool

This guide puts `adpdf` to the tasks it has today: looking at a file, deciding in a script whether
to accept it, repairing it, editing its pages, merging files, and taking out or attaching files. [The adpdf command](../reference/tool/index.md) lists every option, exit code and schema.

[Install the tool](installing-the-tool.md) first; `adpdf --version` says it is there.

## Look at a file

```bash
adpdf info received.pdf
```

```
Version:        1.7
Encrypted:      no
Objects:        74
Title:          Contrat de prestation de services
Creator:        Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/141.0.0.0 Safari/537.36
Producer:       Skia/PDF m141; pyHanko 0.38.2
CreationDate:   D:20260913125214+00'00'
ModDate:        D:20260302100000Z
Pages:          2
Bookmarks:      0
Attachments:    0
Revisions:      2
Signatures:     1
  approval 'Signature1': wholeFile, closes revision 1
Reader:         read as written, 0 diagnostics
```

`Reader` says whether the reader had to rebuild the file's index to read it, and lists what it met: a file that opens
here may still be damaged, which `validate` tells.

## Accept or refuse a file in a script

`validate` answers 0 when the file has no finding at error severity, 1 when it has one, and 3 when it cannot be read at
all. A script branches on the code and keeps the report:

```bash
adpdf validate received.pdf --json > report.json
case $? in
  0) echo "accepted" ;;
  1) echo "damaged: see report.json" ;;
  3) echo "not a readable PDF" ;;
  *) echo "adpdf failed" ;;
esac
```

The JSON is the validation report the library writes; `jq` reads it:

```bash
jq -r '.findings[] | select(.severity == "error") | .ruleId' report.json
```

`--no-content` leaves out the rules that decode every stream, for a quicker pass over a large file.

Every verb reads under the library's limits, which stop a hostile file from costing more than a bounded time and memory.
A valid file can reach one. Most are reported among the diagnostics and the run goes on with what the guard kept; one the
library cannot go past — a write that would lose what the guard cut, such as objects read again and again from
compressed streams — ends the run with code 3 and a message that says so. For a file you trust, `--no-limits` reads it
without them:

```bash
adpdf merge -o case-file.pdf --no-limits scans.pdf contract.pdf
```

## Repair it

```bash
adpdf repair received.pdf -o repaired.pdf
```

The default is a conservative repair: the original bytes are kept and the remedies appended as an incremental update, so
that a signature over the original stays valid. `--mode rebuild` writes the file anew instead; on a signed file it is
refused with code 4 unless `--allow-invalidating-signatures` says the signature may go. The output may be the input:
it is replaced only once the repair is written whole.

The text lists the remedies applied, the findings left alone and why, and what was lost. `--json` gives the same
report for a program; [Repair a damaged document](repairing-a-document.md) explains each part of it.

## Edit its pages

```bash
adpdf pages scan.pdf -o scan.pdf rotate 2,4 --degrees 180
adpdf pages report.pdf -o summary.pdf select 1,5-7,z
adpdf pages contract.pdf -o contract.pdf insert-blank 3 --size a4
adpdf pages contract.pdf -o contract.pdf insert 1-2 --from annex.pdf --to 4
```

Pages are numbered from 1, `z` is the last. `select` keeps the pages named in the order named, so `select z-1` reverses
a document. Labels, bookmarks, odd and even pages and exclusions can name pages too: `select 'label:A-1..A-9,!z'`
([Page selection](../reference/page-selection.md)). `insert` takes the pages named of `--from` and puts them before page `--to`, with their bookmarks, fields and
structure, as a merge does. A removal reports what pointed at the pages removed — links, bookmarks, named destinations — counted by code;
`--json` lists each. On a signed file, add `--incremental`: the edit is appended and the signed bytes stay as they are.
[The adpdf command](../reference/tool/index.md) lists every action and option.

## Make one file of several

```bash
adpdf merge -o case-file.pdf cover.pdf contract.pdf:1-4 annexes.pdf invoice.pdf:z
```

The parts follow one another in the order given; `:PAGES` after a file takes only those pages, in that order. The text
says how many pages the file has and counts, by code, what the assembly left out of the parts and what reading them and
writing the file raised; `--json` lists each, with the part it comes from. The output may be one of the parts: it is replaced only once written whole. A signed part
is merged without its signatures, each reported; a certified part is refused unless you add
`--allow-invalidating-signatures`.

To set the assembly's options — each part's bookmark title and label prefix, the page labels, the form fields' collisions,
the page mode, the viewer preferences —, write them in a plan and give it with `--plan`:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json",
  "parts": [
    { "file": "contract.pdf", "title": "Contract", "labelPrefix": "C-" },
    { "file": "annexes.pdf", "pages": "1-4", "title": "Annexes", "labelPrefix": "A-" }
  ],
  "pageLabels": "perPart"
}
```

```bash
adpdf merge -o case-file.pdf --plan case-file.json
```

A plan that names no parts takes them from the command line, after it: with `{ "pageOrder": "duplex" }` in `duplex.json`,
`adpdf merge -o scan.pdf --plan duplex.json fronts.pdf backs.pdf` puts together the two sides of a scan. [The merge plan](../reference/tool/index.md#merge-plan)
lists every member.

## Take out or attach files

```bash
adpdf attachments invoice.pdf list
adpdf attachments invoice.pdf extract -o invoice-files
adpdf attachments invoice.pdf add factur-x.xml --mime text/xml --relationship Alternative -o invoice.pdf
adpdf attachments invoice.pdf remove 2 -o invoice.pdf
```

`list` numbers the files the document carries — the document's, a page's, an annotation's —; `extract` and `remove`
take those numbers, `extract` every file without one. A file is written out under the last segment of its name, made safe
for the file system, and never over a file that exists. `--relationship` associates an attached file with the document,
as a Factur-X invoice's XML must be; `--page N` attaches it to a page instead. On a signed file, add `--incremental` to
keep the signatures; [The adpdf command](../reference/tool/index.md) lists every option.
