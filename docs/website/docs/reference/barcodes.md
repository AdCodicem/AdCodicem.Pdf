---
title: Barcodes
description: The barcodes the library draws, what each holds, its size and its quiet zone.
---

# Barcodes

The codes of `AdCodicem.Pdf.Barcodes`. [Draw barcodes](../guides/barcodes.md) says how to use them.

| Code | Type | Holds | Quiet zone, each side | Size |
|---|---|---|---|---|
| QR Code, ISO/IEC 18004 model 2 | `QrCode` | Any text, or bytes: 2,953 bytes at most | 4 modules | Any width; the height follows |
| Data Matrix, ISO/IEC 16022 ECC 200 | `DataMatrix` | Any text, or bytes: 1,556 bytes at most | 1 module | Any width; the height follows |
| PDF417, ISO/IEC 15438 | `Pdf417` | Any text or bytes: 1,850 letters, 2,710 digits or 1,108 bytes at most | 2 modules, above and below too | Any width; the height follows |
| QR code of a SEPA credit transfer, EPC069-12 version 3.1 | `SepaTransfer.ToQrCode` | A payment, 331 bytes at most: [draw payment codes](../guides/payment-codes.md) | 4 modules | Any width; the height follows |
| Slip of a Swiss QR-bill, SIX's guidelines version 2.4 | `SwissQrBill`, `DrawSwissQrBill` | A bill, 997 bytes at most: [draw payment codes](../guides/payment-codes.md) | 5 mm, in the slip | 210 by 105 mm; its code 46 mm |
| Code 128, ISO/IEC 15417 | `Code128` | ASCII, U+0000 to U+007F: 250 digits, or 125 letters, at most | 10 modules | Any width and height |
| GS1-128, GS1 General Specifications | `Code128`, of a `Gs1Data` | [GS1 data](#gs1-data): 48 characters at most, separators included | 10 modules | 165.1 mm wide at most, quiet zones included |
| GS1 QR code, GS1 General Specifications | `QrCode`, of a `Gs1Data` | [GS1 data](#gs1-data), as long as a QR Code holds | 4 modules | Any width; the height follows |
| GS1 DataMatrix, GS1 General Specifications | `DataMatrix`, of a `Gs1Data` | [GS1 data](#gs1-data), as long as a Data Matrix holds | 1 module | Any width; the height follows |
| EAN-13, ISO/IEC 15420 | `Ean13` | 13 digits | 11 modules on the left, 7 on the right | 80 % to 200 %: 29.8 to 74.6 mm wide |
| EAN-8, ISO/IEC 15420 | `Ean8` | 8 digits | 7 modules | 80 % to 200 %: 21.4 to 53.5 mm wide |
| UPC-A, ISO/IEC 15420 | `UpcA` | 12 digits | 9 modules | 80 % to 200 %: 29.8 to 74.6 mm wide |
| UPC-E, ISO/IEC 15420 | `UpcE` | 8 digits, or the 12 of a UPC-A it can stand for | 9 modules on the left, 7 on the right | 80 % to 200 %: 17.7 to 44.2 mm wide |

## QR Code

| Level of correction | Verb | [Codewords that can be lost](api/AdCodicem.Pdf.Barcodes.QrCodeCorrection.md) | Digits | Capitals and digits | Bytes |
|---|---|---|---|---|---|
| Low (L) | `CorrectLow` | 7 % | 7,089 | 4,296 | 2,953 |
| Medium (M), the default | `CorrectMedium` | 15 % | 5,596 | 3,391 | 2,331 |
| Quartile (Q) | `CorrectQuartile` | 25 % | 3,993 | 2,420 | 1,663 |
| High (H) | `CorrectHigh` | 30 % | 3,057 | 1,852 | 1,273 |

The last three columns are the most a code holds. *Capitals and digits* are `0` to `9`, `A` to `Z`, the space and `$ % * + - . / :`; anything else is written as
bytes, a text in UTF-8, and one byte less where the text declares it. A content that mixes them is cut where that makes it shorter.

| Property of `QrCodeOptions` | Verbs | Default |
|---|---|---|
| `Correction` | `CorrectLow`, `CorrectMedium`, `CorrectQuartile`, `CorrectHigh` | Medium |
| `MinimumVersion` | `AtLeastVersion` | 1 |
| `DeclareEncoding` | `DeclareEncoding`, `LeaveEncodingUndeclared` | Declared |

A version, 1 to 40, is a size: 17 modules and 4 more for each version, and 8 for the quiet zones. The smallest that holds the content is chosen. `QrCode.Version`,
`Correction` and `Mask` say what the code has. Micro QR Code, structured append and the Kanji mode are not written.

QR Code is a registered trademark of DENSO WAVE INCORPORATED.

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

## Data Matrix

| Shape | Verb | Sizes, in modules | Digits | Capitals and digits | Bytes |
|---|---|---|---|---|---|
| Square, the default | `AsSquare` | 10 × 10 to 144 × 144, 24 of them | 3,116 | 2,335 | 1,556 |
| Rectangle | `AsRectangle` | 8 × 18, 8 × 32, 12 × 26, 12 × 36, 16 × 36, 16 × 48 | 98 | 72 | 47 |

The last three columns are the most a code holds. *Capitals and digits* are `0` to `9`, `A` to `Z` and the space; small letters take as little room as capitals, and a
content that mixes kinds is written in the encodations that give the smallest code. A text outside ASCII is written in UTF-8, and holds two bytes less where it declares it.

| Property of `DataMatrixOptions` | Verbs | Default |
|---|---|---|
| `Shape` | `AsSquare`, `AsRectangle` | Square |
| `DeclareEncoding` | `DeclareEncoding`, `LeaveEncodingUndeclared` | Declared |

The smallest size of the shape that holds the content is chosen; `DataMatrix.Rows` and `Columns` say which. The size sets the correction, which has no level.
Some scanners do not read [the largest size](api/AdCodicem.Pdf.Barcodes.DataMatrix.md), 144 × 144.
The rectangular extension (DMRE), structured append and the older versions, ECC 000 to 140, are not written.

## Code 128

The shortest symbol is chosen, two digits taking the room of one letter. In modules, a code is 55 wide for its quiet zones, its start, its check and
its stop characters, and 11 more for each symbol character of its content: `ABC-000123` takes 8, for 143 modules.

## GS1 data

[`Gs1Data`](api/AdCodicem.Pdf.Barcodes.Gs1Data.md) is checked against [GS1's Barcode Syntax Dictionary](https://github.com/gs1/gs1-syntax-dictionary) as it was on
December 28, 2026: every Application Identifier it has, the length and the characters of each value, its check digits, its dates, its codes of countries,
currencies and packages, and the AIs that need another or cannot be with it. Whether GS1 gave a company prefix to anyone is not checked, nor whether a date is past.

Two values are taken as their own standards have them, where GS1's Syntax Engine differs: the International Bank Account Number of AI 8007 may be Kosovo's, `XK`, and the
digital signature of AI 8030 is completed with `=` to a multiple of four characters, as RFC 4648 has it. Leave those signs out, which both allow.

| Form | Example |
|---|---|
| With parentheses, `Gs1Data.Text` | `(01)09506000134352(10)ABC123(17)201231` |
| As a scanner gives it, `Gs1Data.ElementString`; `␝` is U+001D | `010950600013435210ABC123␝17201231` |

`Parse`, `Check` and `ParseLabel` read both. In the first, an opening parenthesis of a value is written `\(`, which `Text` prints without its backslash: keep `ElementString` to read the data again. The separator follows each value that is not the last, but those of the AIs 00 to 03, 11 to
17 and 20, and of those that start with 31 to 36 or 41. The order of the AIs is kept. A scanner sends `]C1` before the
data of a GS1-128, `]d2` before that of a GS1 DataMatrix, and `]Q3` before that of a GS1 QR code.

## EAN and UPC

The last digit is a check digit. `Create` and `TryCreate` take the whole number and verify it; `Complete` takes the number without it, one digit shorter, and computes it. At 100 %, a module is 0.33 mm.

A UPC-E stands for a UPC-A of number system 0 or 1 whose zeros it leaves out:

| Last digit before the check digit | UPC-E | UPC-A |
|---|---|---|
| 0, 1 or 2 | `s ab cde x` | `s abx00 00cde` |
| 3 | `s abc de 3` | `s abc00 000de` |
| 4 | `s abcd e 4` | `s abcd0 0000e` |
| 5 to 9 | `s abcde x` | `s abcde 0000x` |

## Where a code is drawn

[A barcode specification](barcode-specification.md) names a code and its size in a line of text.

| On | With | The code |
|---|---|---|
| A canvas: a page, a form, a drawing | [`DrawBarcode`](api/AdCodicem.Pdf.Barcodes.BarcodeCanvasExtensions.md) | One |
| A stamp | [`Barcode`](api/AdCodicem.Pdf.Barcodes.BarcodeStampExtensions.md) | One, written once, or one of each page's own |
| An exhibit stamp | [`Barcode`](api/AdCodicem.Pdf.Barcodes.BarcodeExhibitStampExtensions.md) | One, or one of each page's own |
| A Bates numbering | [`Barcode`](api/AdCodicem.Pdf.Barcodes.BarcodeBatesNumberingExtensions.md) | One, or one of each page's own |

## Style

`LinearBarcodeStyle` sets how a linear code looks, `MatrixBarcodeStyle` a matrix code, which has no text.

| Property | Verbs | Default |
|---|---|---|
| `Color` | `Colored` | Black |
| `Background` | `BackgroundAsNeeded`, `OnBackground`, `WithoutBackground` | [As needed](api/AdCodicem.Pdf.Barcodes.BarcodeBackgroundAsNeeded.md): white in a mark's `Barcode`, nothing where `DrawBarcode` draws |
| [`Narrowing`](api/AdCodicem.Pdf.Barcodes.BarcodeNarrowing.md), in modules, 0 to 0.5 | `NarrowBars` | `BarcodeNarrowing.None`, 0 |
| `Text`, a linear code's alone | `ShowText`, `HideText`, `TextInFont` | Shown, in the registry's sans-serif font; the digits of an EAN or a UPC in groups, between its longer bars |

[`BarcodeShownText`](api/AdCodicem.Pdf.Barcodes.BarcodeShownText.md) says what size the text has.
