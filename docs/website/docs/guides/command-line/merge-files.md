---
title: Merge files from the command line
description: Make one PDF of several with adpdf merge, whole or by page ranges, with the options of an assembly given in a plan.
---

# Merge files from the command line

```bash
adpdf merge -o case-file.pdf cover.pdf contract.pdf:1-4 annexes.pdf invoice.pdf:z
```

The parts follow one another in the order given; `:PAGES` after a file takes only those pages, in that order. The text
says how many pages the file has and counts, by code, what the assembly left out of the parts and what reading them and
writing the file raised; `--json` lists each, with the part it comes from. The output may be one of the parts: it is replaced only once written whole. A signed part
is merged without its signatures, each reported; a certified part is refused unless you add
`--allow-invalidating-signatures`.

A link from one part to another's file, such as a pleading's to `annexes.pdf`, leads to that part's pages in the file written, and
is counted too; `--links keep` leaves it opening the file. [Links between pieces](../../concepts/links-between-pieces.md) says which
links count; to `adpdf`, a part answers to its own file name alone.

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

A plan that names no parts takes them from the command line, after it. [The merge plan](../../reference/tool/index.md#merge-plan)
lists every member.
