---
title: Stamp exhibits from the command line
description: Stamp a file as a piece of a case file, or every piece of a volume with a separator page before each, with adpdf stamp.
---

# Stamp exhibits from the command line

A file that is one piece of a case file:

```bash
adpdf stamp contract.pdf -o piece-2.1.pdf --piece 2.1 --firm "Cabinet Martin"
```

Its first page bears the firm, "Pièce n° 2.1" and its page number in a frame at the top right, and each other page its number.

A volume holds several pieces. Say in a plan which pages each has, and what the page inserted before each says:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json",
  "marks": [
    {
      "kind": "exhibit",
      "french": { "firm": "Cabinet Martin", "date": "2026-12-29" },
      "separators": "Pièce n° {piece}",
      "pieces": [
        { "number": "1", "title": "Contrat du 3 mars 2026", "pages": "1-16" },
        { "number": "2", "title": "Mise en demeure", "pages": "17-z" }
      ]
    }
  ]
}
```

```bash
adpdf stamp volume.pdf -o stamped.pdf --plan pieces.json --json
```

The JSON gives the `pages` each piece now has, the separators having moved those after them, as a plan takes them.

For another wording, give `lines` in place of `french`:

```json
"lines": [{ "text": "Exhibit {piece}" }],
"pageNumbers": "{piece-page} of {piece-pages}"
```

Stamp the file again when a number changes: the new stamps take the place of the old ones, and no separator is inserted twice. Keep `separators` in the plan,
and name the pages as they now are.

`adpdf stamp FILE -o OUT --remove exhibit` takes the stamps out, and leaves the separators as blank pages. They are no longer known as
separators: delete them with `adpdf pages` before you stamp the file with separators again.

[The stamp plan](../../reference/tool/index.md#stamp-plan) lists what an exhibit can say, and [Number exhibits and sets of documents](../exhibits-and-bates-numbers.md)
does the same from code.
