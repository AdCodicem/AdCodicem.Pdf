---
title: Barcodes
description: The barcodes the library draws, what each holds, its size and its quiet zone.
---

# Barcodes

The codes of `AdCodicem.Pdf.Barcodes`. [Draw barcodes](../guides/barcodes.md) says how to use them.

| Code | Type | Holds | Quiet zone, each side | Size |
|---|---|---|---|---|
| Code 128, ISO/IEC 15417 | `Code128` | ASCII, U+0000 to U+007F: 250 digits, or 125 letters, at most | 10 modules | Any width and height |

## Code 128

The shortest symbol is chosen, two digits taking the room of one letter. In modules, a code is 55 wide for its quiet zones, its start, its check and
its stop characters, and 11 more for each symbol character of its content: `ABC-000123` takes 8, for 143 modules.

## Style

`LinearBarcodeStyle` sets how a linear code looks, `MatrixBarcodeStyle` a matrix code, which has no text.

| Property | Verbs | Default |
|---|---|---|
| `Color` | `Colored` | Black |
| `Background` | `BackgroundAsNeeded`, `OnBackground`, `WithoutBackground` | [As needed](api/AdCodicem.Pdf.Barcodes.BarcodeBackgroundAsNeeded.md): nothing on a page, a form or a stamp |
| `Narrowing`, in modules, 0 to 0.5 | `NarrowBars` | 0 |
| `Text`, a linear code's alone | `ShowText`, `HideText`, `TextInFont` | Shown, in the registry's sans-serif font |

[`BarcodeShownText`](api/AdCodicem.Pdf.Barcodes.BarcodeShownText.md) says what size the text has.
