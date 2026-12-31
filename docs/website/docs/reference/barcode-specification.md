---
title: Barcode specification
description: The text that names a code, its content and its size, for adpdf and for BarcodeSpecification, with its grammar and its defaults.
---

# Barcode specification

A barcode specification is a line of text that says which code to draw, what it holds and how large it is:

```
qr?data=https%3A%2F%2Fexample.com%2Finvoices%2F42&correct=high&width=80
```

[The adpdf command](tool/index.md) reads it in `stamp --barcode`, in a [stamp plan](tool/index.md#stamp-plan) and in `bates --barcode`; in C#,
[`BarcodeSpecification`](api/AdCodicem.Pdf.Barcodes.BarcodeSpecification.md) does, for a template or a setting.

## The text

```
specification = symbology "?" option { "&" option }
symbology     = "code128" | "ean13" | "ean8" | "upca" | "upce" | "pdf417" | "qr" | "datamatrix"
option        = "data=" content
              | "width=" number
              | "height=" number
              | "correct=" ( "low" | "medium" | "quartile" | "high" | "0" … "8" )
              | "gs1=yes"
              | "text=hide"
content       = { character | "%" hex hex }
number        = digits [ "." [ digits ] ] | "." digits
```

Case counts, and no space is allowed around a name or a value. `data` is needed, but in `bates --barcode`, where each page's number takes its place. The
options come in any order, each once.

In a content, `%` and two hexadecimal digits are one byte of its UTF-8: `%C3%A9` is `é`. `%` is written `%25` and `&` is written `%26`; any other
character may be escaped or not. A `+` is a plus sign. A URL is escaped whole, as `Uri.EscapeDataString` does it.

| Symbology | Code | Options besides `data` and `width` |
|---|---|---|
| `code128` | [Code 128](barcodes.md#code-128); with `gs1=yes`, a GS1-128 | `height`, `gs1`, `text` |
| `ean13`, `ean8`, `upca`, `upce` | [EAN and UPC](barcodes.md#ean-and-upc), the check digit included | `height`, `text` |
| `pdf417` | [PDF417](barcodes.md#pdf417) | `height`, `correct` from `0` to `8` |
| `qr` | [QR Code](barcodes.md#qr-code); with `gs1=yes`, a GS1 QR code | `correct`: `low`, `medium`, `quartile` or `high`; `gs1` |
| `datamatrix` | [Data Matrix](barcodes.md#data-matrix); with `gs1=yes`, a GS1 DataMatrix | `gs1` |

| Option | Meaning | Left out |
|---|---|---|
| `width` | The width in points, the quiet zone included, 14,400 at most, as the height. An EAN or a UPC takes what is [80 % to 200 %](barcodes.md) of its nominal width. | A module is 1 point, 0.35 mm; 0.33 mm for an EAN or a UPC. A GS1-128 is 468 points wide at most. A PDF417 given its `height` alone is as wide as that makes it. |
| `height` | The height in points, the text under the bars included. A PDF417 is as large as fits both its width and its height. | Bars 15 mm high for a Code 128, and the nominal height for an EAN or a UPC, in proportion to its width. |
| `correct` | How much damage the code can lose and still be read | `medium` for a QR Code; for a PDF417, what the length of its content asks |
| `gs1=yes` | The content is [GS1 data](barcodes.md#gs1-data), with its parentheses | It is text |
| `text=hide` | Nothing is printed under the bars | The content is printed |

The width left out grows with the content, 11 points a letter for a Code 128: some fifty letters are wider than an A4 page. A code is never made
smaller to fit the page, and one wider than it is cut at its edge, which no scanner reads: give such a one a `width`, or make it a `qr` or a `datamatrix`.

## What is refused

A text that names no code is refused with what is wrong and its place in the text, counted from 0: a symbology or an option there is not, an option given twice or that does
not go with the symbology, an escape that gives no character, and a content or a size the code does not take. An EAN or a UPC without its check digit is
refused too, and the message gives the digit; it also says where twelve digits given as an EAN-13 can be a whole UPC-A.

`BarcodeSpecification.Parse` throws a [`BarcodeSpecificationException`](api/AdCodicem.Pdf.Barcodes.BarcodeSpecificationException.md); `Check` gives the specification or the
[`BarcodeSpecificationFault`](api/AdCodicem.Pdf.Barcodes.BarcodeSpecificationFault.md), whatever the text.

```csharp
switch (BarcodeSpecification.Check(text))
{
    case BarcodeSpecification specification:
        canvas.DrawBarcode(specification, x: 40, y: 60);
        break;
    case BarcodeSpecificationFault fault:
        Console.WriteLine($"{fault.Position}: {fault.Message}");
        break;
}
```
