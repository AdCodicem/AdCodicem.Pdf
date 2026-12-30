---
title: Barcodes
description: The barcodes the library draws, what each holds, its size and its quiet zone.
---

# Barcodes

The codes of `AdCodicem.Pdf.Barcodes`. [Draw barcodes](../guides/barcodes.md) says how to use them.

| Code | Type | Holds | Quiet zone, each side | Size |
|---|---|---|---|---|
| Code 128, ISO/IEC 15417 | `Code128` | ASCII, U+0000 to U+007F: 250 digits, or 125 letters, at most | 10 modules | Any width and height |
| EAN-13, ISO/IEC 15420 | `Ean13` | 13 digits | 11 modules on the left, 7 on the right | 80 % to 200 %: 29.8 to 74.6 mm wide |
| EAN-8, ISO/IEC 15420 | `Ean8` | 8 digits | 7 modules | 80 % to 200 %: 21.4 to 53.5 mm wide |
| UPC-A, ISO/IEC 15420 | `UpcA` | 12 digits | 9 modules | 80 % to 200 %: 29.8 to 74.6 mm wide |
| UPC-E, ISO/IEC 15420 | `UpcE` | 8 digits, or the 12 of a UPC-A it can stand for | 9 modules on the left, 7 on the right | 80 % to 200 %: 17.7 to 44.2 mm wide |

## Code 128

The shortest symbol is chosen, two digits taking the room of one letter. In modules, a code is 55 wide for its quiet zones, its start, its check and
its stop characters, and 11 more for each symbol character of its content: `ABC-000123` takes 8, for 143 modules.

## EAN and UPC

The last digit is a check digit. `Create` and `TryCreate` take the whole number and verify it; `Complete` takes the number without it, one digit shorter, and computes it. At 100 %, a module is 0.33 mm.

A UPC-E stands for a UPC-A of number system 0 or 1 whose zeros it leaves out:

| Last digit before the check digit | UPC-E | UPC-A |
|---|---|---|
| 0, 1 or 2 | `s ab cde x` | `s abx00 00cde` |
| 3 | `s abc de 3` | `s abc00 000de` |
| 4 | `s abcd e 4` | `s abcd0 0000e` |
| 5 to 9 | `s abcde x` | `s abcde 0000x` |

## Style

`LinearBarcodeStyle` sets how a linear code looks, `MatrixBarcodeStyle` a matrix code, which has no text.

| Property | Verbs | Default |
|---|---|---|
| `Color` | `Colored` | Black |
| `Background` | `BackgroundAsNeeded`, `OnBackground`, `WithoutBackground` | [As needed](api/AdCodicem.Pdf.Barcodes.BarcodeBackgroundAsNeeded.md): nothing on a page, a form or a stamp |
| `Narrowing`, in modules, 0 to 0.5 | `NarrowBars` | 0 |
| `Text`, a linear code's alone | `ShowText`, `HideText`, `TextInFont` | Shown, in the registry's sans-serif font; the digits of an EAN or a UPC in groups, between its longer bars |

[`BarcodeShownText`](api/AdCodicem.Pdf.Barcodes.BarcodeShownText.md) says what size the text has.
