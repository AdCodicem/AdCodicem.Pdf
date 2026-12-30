---
title: Barcodes
description: The barcodes the library draws, what each holds, its size and its quiet zone.
---

# Barcodes

The codes of `AdCodicem.Pdf.Barcodes`. [Draw barcodes](../guides/barcodes.md) says how to use them.

| Code | Type | Holds | Quiet zone, each side | Size |
|---|---|---|---|---|
| Code 128, ISO/IEC 15417 | `Code128` | ASCII, U+0000 to U+007F: 250 digits, or 125 letters, at most | 10 modules | Any width and height |
| PDF417, ISO/IEC 15438 | `Pdf417` | Any text or bytes: 1,850 letters, 2,710 digits or 1,108 bytes at most | 2 modules, above and below too | Any width; the height follows |

## Code 128

The shortest symbol is chosen, two digits taking the room of one letter. In modules, a code is 55 wide for its quiet zones, its start, its check and
its stop characters, and 11 more for each symbol character of its content: `ABC-000123` takes 8, for 143 modules.

## PDF417

Rows of codewords, 3 to 90, in 1 to 30 columns, 928 codewords at most. The shortest encoding is chosen: a codeword holds two letters, about three
digits, or a little more than one byte. A row is 3 modules high and `17 × columns + 69` wide, 34 less when it is compact.

| Property of `Pdf417Options` | Verbs | Default |
|---|---|---|
| `Correction`, at a level 0 to 8 | `CorrectAsNeeded`, `CorrectAtLevel` | The level the standard recommends for the content, or the highest under it there is room for |
| `Columns`, 1 to 30 | `ColumnsAsNeeded`, `InColumns` | As many as make the code about twice as wide as it is high |
| `IsCompact` | `Full`, `Compact` | Full |
| `DeclareEncoding` | `DeclareEncoding`, `LeaveEncodingUndeclared` | A text in UTF-8 says so, with ECI 26 |

| Level | Codewords that correct | Recommended for a content of |
|---|---|---|
| 0 | 2 | |
| 1 | 4 | |
| 2 | 8 | 1 to 40 codewords |
| 3 | 16 | 41 to 160 |
| 4 | 32 | 161 to 320 |
| 5 | 64 | 321 to 863 |
| 6 | 128 | |
| 7 | 256 | |
| 8 | 512 | |

The code made says what was chosen: `Rows`, `Columns` and `CorrectionLevel`.

A text that is not all ASCII is written in UTF-8. Bytes are written as they are, and declare nothing.

## Style

`LinearBarcodeStyle` sets how a linear code looks, `MatrixBarcodeStyle` a matrix code, which has no text.

| Property | Verbs | Default |
|---|---|---|
| `Color` | `Colored` | Black |
| `Background` | `BackgroundAsNeeded`, `OnBackground`, `WithoutBackground` | [As needed](api/AdCodicem.Pdf.Barcodes.BarcodeBackgroundAsNeeded.md): nothing on a page, a form or a stamp |
| `Narrowing`, in modules, 0 to 0.5 | `NarrowBars` | 0 |
| `Text`, a linear code's alone | `ShowText`, `HideText`, `TextInFont` | Shown, in the registry's sans-serif font |

[`BarcodeShownText`](api/AdCodicem.Pdf.Barcodes.BarcodeShownText.md) says what size the text has.
