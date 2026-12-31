---
title: Stamp pages from the command line
description: Put text, an image, a letterhead, a header or a footer on the pages of a PDF with adpdf stamp, one mark or several from a plan.
---

# Stamp pages from the command line

Number the pages, in the footer:

```bash
adpdf stamp contract.pdf -o numbered.pdf --footer "left=File 42" --footer "center=Page {page} / {pages}"
```

Put a line in a corner of the first page, or a logo:

```bash
adpdf stamp invoice.pdf -o received.pdf --text "Received on 3 March" --position top-right --pages 1
adpdf stamp invoice.pdf -o branded.pdf --image logo.png --position top-left
```

Put a code, as a [barcode specification](../../reference/barcode-specification.md) says it:

```bash
adpdf stamp invoice.pdf -o coded.pdf --barcode "qr?data=INV-42&width=60" --position bottom-left --pages 1
```

Put a letterhead, the first page of another file, under what the pages show:

```bash
adpdf stamp letter.pdf -o letter.pdf --pdf letterhead.pdf --under
```

A page with a white background painted over its whole surface, as a scan has, hides what is under it.

Put a mark that is only printed, or only seen on a screen, or one in a layer a reader can turn off:

```bash
adpdf stamp contract.pdf -o draft.pdf --text "PRINTED COPY" --print-only
adpdf stamp contract.pdf -o office.pdf --text "Office use" --layer "Office"
```

For several marks at once, or for their style, describe them in a plan. A watermark of large gray letters across each page, and a framed
stamp:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json",
  "marks": [
    {
      "kind": "stamp",
      "id": "draft",
      "elements": [{ "kind": "text", "text": "DRAFT" }],
      "style": { "size": 144, "color": 0.5 },
      "angle": 45,
      "opacity": 0.3
    },
    {
      "kind": "stamp",
      "elements": [{ "kind": "text", "text": "COPY" }],
      "frame": {},
      "place": "bottomRight"
    }
  ]
}
```

```bash
adpdf stamp contract.pdf -o draft.pdf --plan marks.json
```

[The stamp plan](../../reference/tool/index.md#stamp-plan) lists what a mark can say.

Stamp a file again under the same name, and the new mark takes the old one's place. A mark is known as `stamp`, `header-footer` or
`exhibit` unless `--id` names it; take it out by that name:

```bash
adpdf stamp draft.pdf -o final.pdf --remove draft
```

- **A signed file**: add `--incremental`, and the signed revision stays as it is. A certified one is refused unless you add
  `--allow-invalidating-signatures`.
- **A PDF/A or PDF/UA file**: a mark that would break its conformance is refused, the message saying why and what keeps the claim.
  `--remove-broken-claims` puts the mark and takes the claim out.

[Stamps and watermarks](../stamps-and-watermarks.md) does the same from code.
