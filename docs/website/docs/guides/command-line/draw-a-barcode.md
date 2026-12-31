---
title: Draw a barcode from the command line
description: Make a PDF of one barcode with adpdf barcode, or put a code on the pages of a document with adpdf stamp and adpdf bates.
---

# Draw a barcode from the command line

A QR Code of a link, 80 points wide, as a page of its own for another program to place:

```bash
adpdf barcode qr --data "https://example.com/invoices/42" --width 80 -o link.pdf
```

The page is the size of the code, with the quiet zone a scanner needs around it. A Code 128 prints its content under its bars, unless told not to:

```bash
adpdf barcode code128 --data ABC-000123 --height 40 --hide-text -o reference.pdf
```

A label with GS1 data, each Application Identifier in parentheses, which is checked before it is drawn:

```bash
adpdf barcode datamatrix --gs1 --data "(01)09506000134352(17)271231(10)ABC123" -o label.pdf
```

The number of an EAN or a UPC is given with its check digit. Without it, the code is refused, and the message says which digit it would be.

A character a code does not hold is refused with its position in what you typed, counted from 0, unless it is the first.

To put a code on the pages of a document, give it to `stamp` as a [barcode specification](../../reference/barcode-specification.md); to give each page the code of its
own number, use `bates`:

```bash
adpdf stamp invoice.pdf -o coded.pdf --barcode "qr?data=INV-42&width=60" --position bottom-left --pages 1
adpdf bates production/*.pdf -o numbered --prefix ABC --digits 6 --barcode "code128?height=30"
```

[Draw barcodes](../barcodes.md) does the same from code, and [the reference](../../reference/barcodes.md) says what each code holds.
