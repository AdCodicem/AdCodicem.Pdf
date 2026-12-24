---
title: Edit pages from the command line
description: Select, remove, rotate, move or insert the pages of a PDF with adpdf pages.
---

# Edit pages from the command line

```bash
adpdf pages scan.pdf -o scan.pdf rotate 2,4 --degrees 180
adpdf pages report.pdf -o summary.pdf select 1,5-7,z
adpdf pages contract.pdf -o contract.pdf insert-blank 3 --size a4
adpdf pages contract.pdf -o contract.pdf insert 1-2 --from annex.pdf --to 4
```

Pages are numbered from 1, `z` is the last. `select` keeps the pages named in the order named, so `select z-1` reverses
a document. Labels, bookmarks, odd and even pages and exclusions can name pages too: `select 'label:A-1..A-9,!z'`
([Page selection](../../reference/page-selection.md)). `insert` takes the pages named of `--from` and puts them before page `--to`, with their bookmarks, fields and
structure, as a merge does. A removal reports what pointed at the pages removed — links, bookmarks, named destinations — counted by code;
`--json` lists each. On a signed file, add `--incremental`: the edit is appended and the signed bytes stay as they are.
[The adpdf command](../../reference/tool/index.md) lists every action and option.
