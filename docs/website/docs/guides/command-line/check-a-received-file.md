---
title: Check a received file from the command line
description: Describe a received PDF, then accept or refuse it in a script by the exit code of adpdf validate, and read its JSON report.
---

# Check a received file from the command line

`adpdf info` describes a file, and `adpdf validate` decides whether to take it.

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
