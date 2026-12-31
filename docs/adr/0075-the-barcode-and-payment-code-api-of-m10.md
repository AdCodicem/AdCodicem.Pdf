# 75. The barcode and payment code API of M10

Date: 2026-12-30

## Status

Accepted on 2026-12-30 by the maintainer, once its text was read. The shape and most names come from the maintainer's answers of that day, when
M10 opened; what this record adds to them is listed under *Added here*. To be implemented by M10's slices. Builds on
[ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (services),
[ADR 65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) (value objects),
[ADR 69](0069-every-options-type-has-a-fluent-builder.md) (fluent builders),
[ADR 70](0070-an-invalid-state-is-not-written.md) (an invalid state is not written) and
[ADR 73](0073-the-liberation-fonts-in-a-package-and-one-in-the-core.md) (the fonts). Adds to
[ADR 74](0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md), M09's marks, a drawing that knows its page.

Amended by the maintainer: the same day, as the slices were written, points 10 to 23 of *Added here* and the rows of the tables they
complete; on 2026-12-31, after the milestone's review (`docs/reviews/M10.md`), points 24 to 27, which change points 18 and 22.

## Context

M10's milestone file was written before those records. It drew static encoders that returned a symbol, a painter that turned the
symbol into a form XObject, and a stamp element of its own. A package outside the core cannot add a case to a closed type, so
that element cannot exist. `IPdfCanvas`, which M08 and M09 gave since, is one surface for a generated page, a form, a received page and
a stamp.

Version 2.4 of SIX's guidelines for the QR-bill has been in force since 14 November 2026. The milestone file was written for 2.3.

## Decision

**A code is a checked value, not a service.** `Create` refuses what the symbology cannot say, so that a code that exists can be
drawn. Encoding calls on nothing outside the program: there is nothing to inject or to stand in for.

```csharp
QrCode link = QrCode.Create("https://example.com/i/2026-118", q => q.CorrectHigh());
Ean13 product = Ean13.Create("4006381333931");   // a wrong check digit is refused here

page.DrawBarcode(link, x: 40, y: 60, width: 80);
page.DrawBarcode(product, x: 140, y: 60, width: 106, height: 73);
```

**Two families, so that the compiler refuses a height on a square code.** Both are closed records.

| `Barcode` | Cases | Drawn with |
|---|---|---|
| `MatrixBarcode` | `QrCode`, `DataMatrix`, `Pdf417` | A width; the height follows |
| `LinearBarcode` | `Code128`, `Ean13`, `Ean8`, `UpcA`, `UpcE` | A width and a height, the digits under the bars included |

| Options | Verbs; `*` marks the default |
|---|---|
| `QrCodeOptions` | `CorrectLow` / `CorrectMedium`* / `CorrectQuartile` / `CorrectHigh`, `AtLeastVersion(n)`, `DeclareEncoding`* / `LeaveEncodingUndeclared` |
| `DataMatrixOptions` | `AsSquare`* / `AsRectangle`, `DeclareEncoding`* / `LeaveEncodingUndeclared` |
| `Pdf417Options` | `CorrectAsNeeded`* / `CorrectAtLevel(n)`, `ColumnsAsNeeded`* / `InColumns(n)`, `Full`* / `Compact`, `DeclareEncoding`* / `LeaveEncodingUndeclared` |

- A matrix code takes a text, bytes or `Gs1Data`; `Code128`, a text or `Gs1Data`. **Linear codes have no options**: their standards fix
  everything.
- `WidthAt(module)` gives the width, in points, of a code whose smallest bar has the size asked.
- `Gs1Data` is one type for the three codes GS1 allows, GS1-128, GS1 DataMatrix and the GS1 QR code. `Gs1Data.Parse` throws;
  `Gs1Data.Check` gives a union, `Gs1Check(Gs1Data, Gs1Fault)`.

**A code is drawn by an extension of the canvas**, `DrawBarcode`, and so on every surface that has one. The core knows nothing of barcodes.

| `MatrixBarcodeStyle`, `LinearBarcodeStyle` | Default |
|---|---|
| `Colored(color)` | Black |
| `BackgroundAsNeeded` / `WithoutBackground` / `OnBackground(color)` | As needed: white in a mark, where a code would otherwise lie on the page's content; none elsewhere |
| `NarrowBars(fraction)`, of a module, for the ink a printer spreads | 0 |
| `ShowText` / `HideText`, `TextInFont(font)`, linear codes alone | Shown, in the embedded sans |

**A mark can have a drawing that knows its page.** This is the core's, for any drawing. A `PdfStampDrawing` stays what it is, drawn once and
shared by every page.

```csharp
PdfBatesNumbering.CreateBuilder()
    .Prefixed("ABC")
    .Barcode(page => Code128.Create(page.Bates), width: 120, height: 24)
    .Build();
```

| Mark | Verb | The page given |
|---|---|---|
| `PdfStamp` | `Drawing(width, height, (canvas, page) => …)`, the element `PdfStampPerPageDrawing` | `PdfMarkPage`: `Number`, `Count`, `Label` |
| `PdfExhibitStamp` | The same, `PdfExhibitDrawing`, under the lines | `PdfExhibitPage`: these, and `Piece`, `PiecePage`, `PiecePages` |
| `PdfBatesNumbering` | The same, `PdfBatesDrawing`, above the number | `PdfBatesPage`: these, and `Bates`, the text the page shows |

`Barcode(code, …)` and `Barcode(page => code, …)` are extensions of the three builders, written with `Drawing`. A matrix code made from its page is
given a width and a height, and drawn as large as fits, centered: its proportions are not known before it is made. A code that cannot say what its
page gives it throws in the save, as any drawing does.

**Six value objects**, in the package that uses them:

| Type | Rule |
|---|---|
| `Iban` | The length its country has, and its check digits; spaces are no part of it |
| `Bic` | 8 or 11 characters, as ISO 9362 has them |
| `CreditorReference` | ISO 11649: `RF`, its check digits, 25 characters at most; `Complete` makes one from the number it carries |
| `SwissQrReference` | 27 digits, not all zeros, the last one their check digit; `Complete` makes one from the first 26 |
| `PaymentPurpose` | 1 to 4 letters or digits |
| `CountryCode` | Two letters; `Switzerland` and `Liechtenstein` named |

Amounts, names and messages stay primitives: their bounds are those of the payment that has them.

**The SEPA credit transfer** is `SepaTransfer`, whose `ToQrCode()` gives the code: `To(name, iban)`, `ThroughBank(bic)`, `Amount(euros)`,
`Reference(rf)` or `Message(text)`, `For(purpose)`, `Note(text)`. `WithoutBank`, `LeaveAmountBlank`, `WithoutRemittance`, `WithoutPurpose` and
`WithoutNote` undo them. Version 002 of EPC069-12 alone. The BIC is asked for where the account is outside the European Economic Area.

**The Swiss QR-bill** is `SwissQrBill`, drawn by `canvas.DrawSwissQrBill(bill, SwissQrLanguage.French)`.

| Verb | |
|---|---|
| `PaidTo(iban, party)` | `SwissQrParty`: a name and a structured address |
| `OwedBy(party)` / `LeaveDebtorBlank`* | A blank one is a box to fill in by hand |
| `InFrancs`* / `InEuros`, `Amount(m)` / `LeaveAmountBlank`* | |
| `Reference(…)` / `WithoutReference`* | A `SwissQrReference` or a `CreditorReference` |
| `Message`, `BillingInformation`, `AlternativeScheme` | `WithoutMessage`*, `WithoutBillingInformation`*, `WithoutAlternativeSchemes`* |

- **Every fault is given at once.** Its rules tie fields together, and whoever fills a form in corrects them together. `Build` throws
  `SwissQrBillException`, which has them all; `Check` gives a union, `SwissQrBillCheck(SwissQrBill, SwissQrBillFaults, SwissQrBillWithFaults)`, whose third
  case only a code that is read has (point 24). A `SwissQrBillFault` has the field, the message and the guideline's section.
- `SwissQrBill.FromPayload(text)` and `CheckPayload(text)` read back the text of a code.
- **The language has no default.** `SwissQrBillLayout` has `WithScissors`* / `OnPerforatedPaper`, and `At(x, y)`, the page's bottom left corner by default.
- **The bold face comes from the caller's fonts.** Without a bold Liberation Sans, Arial, Helvetica or Frutiger the drawing is refused, and
  the message names `AdCodicem.Pdf.Fonts`. A bold imitated from the regular face is not accepted.

**No prefix.** The package's types are `QrCode`, `Pdf417`, `SwissQrBill`: they are no objects of PDF. The core's keep theirs.

**The command line.**

```text
adpdf barcode qr --data TEXT -o FILE [--correct high] [--gs1] [--width N] [--height N] [--hide-text]
adpdf qrbill BILL.json --language fr -o FILE [--append-to FILE | --page a4|slip] [--perforated]
adpdf qrbill BILL.json --check
adpdf stamp FILE -o OUT --barcode "qr?data=…&width=80"
adpdf bates FILE… -o DIR --prefix ABC --barcode code128
```

`--check` lists every fault, and ends with exit code 1 where there is one. What `--barcode` takes is a `BarcodeSpecification`, which M12.5 reads after
`barcode:` in a page's HTML: `Parse`, and `Check`, which gives the code or the fault and where it is.

## Added here

What writing the record down brought, beyond the answers given:

1. **Two styles rather than one.** The text under the bars is a linear code's alone: a single `BarcodeStyle` would let `HideText` be written
   for a QR code, and mean nothing.
2. **`DescribedAs`, the alternative text, waits for M13.** Until a generated document is tagged nothing reads it, and an option without
   effect misleads.
3. **`PiecePage` and `PiecePages`** in place of `PieceNumber` and `PieceCount`: the names of the fields `{piece-page}` and `{piece-pages}`. A piece's number is
   `2.1`, which is another thing.
4. **`IPdfCanvas.Fonts`**, the registry the canvas draws with. Without it a drawing cannot measure a text, nor know that a bold face is
   missing.
5. **Version 2.4 of the Swiss guidelines, and it alone.** A QR-IBAN and its reference are for francs only; a bill in euros has an IBAN. Romansh
   is a fifth language. A code written under 2.3 for euros and a QR-IBAN, valid until November 2027, is read back with a fault.
6. **A character the guidelines do not allow is a fault**, never replaced: the name paid would not be the one given.
7. **A code is drawn into the content, not as an XObject of its own.** A fixed stamp is one XObject already, and `AddForm` makes one for a code many
   generated pages show. A cache keyed by the code would do the same a third way.
8. **`TryCreate` on the four EAN and UPC codes**, whose number a person may type.
9. **The package depends on `AdCodicem.Pdf.Abstractions` alone**, as `AdCodicem.Pdf.Fonts` does: all it draws with is there.
10. **What a missing background meant has a name.** `BarcodeBackground` is a closed record, `BarcodeBackgroundAsNeeded`, `BarcodeNoBackground` or
    `BarcodeColorBackground`, and `BarcodeText` another, `BarcodeNoText` or `BarcodeShownText`. So are the choices of a PDF417: `Pdf417Correction`, `Pdf417Columns`.
11. **Three more value objects**, `QrCodeVersion` (1 to 40), `Pdf417ColumnCount` (1 to 30) and `Pdf417CorrectionLevel` (0 to 8). The verbs take the plain number.
12. **A code says what its encoder chose, and does not give its content back**: `Version`, `Correction` and `Mask` for a QR code; `Rows`, `Columns`,
    `CorrectionLevel` and `IsCompact` for a PDF417; `Rows` and `Columns` for a Data Matrix, whose shape is the enumeration `DataMatrixShape`. A linear code has
    `Text`, what is printed under its bars. `Code128.MaximumSymbolCharacters`, 128, is a bound of ours.
13. **No check digit is computed in silence.** `Create` and `TryCreate` take the whole number of an EAN or a UPC; `Complete` computes its last digit, in a call of
    its own. A number typed with a digit left out would otherwise be another article's. There is no `TryComplete`.
14. **The size of an EAN or a UPC may miss its bounds**, 80 % and 200 %, by half a percent of the nominal size, so that a rounded width passes.
15. **A mark has one drawing**, `WithoutDrawing` takes it away, and `PdfMarkPage`, `PdfExhibitPage` and `PdfBatesPage` have public constructors, for the tests of who
    writes a drawing. A drawing that awaits is refused as the caller compiles.
16. **What a SEPA transfer says is a closed record**, `SepaRemittance`: a reference (`SepaReferenceRemittance`) or a text (`SepaTextRemittance`).
17. **The names of the Swiss bill**: `SwissQrCurrency`; the union `SwissQrBillReference(SwissQrReference, CreditorReference)`; `SwissQrBillFaults.Items`,
    `SwissQrBillFault.Field`, `.Message` and `.Section`, and the enumeration `SwissQrBillField`. The text of the code stays internal.
18. **Where the guidelines and the milestone file differ, the guidelines win**: an amount of 0.00 is accepted with the message they give for a notice
    that is not to be paid; an alternative scheme too long for its line ends with an ellipsis; a street is left out of a receipt that lacks the room; and a code
    is read as strictly as a bill is built, but for its additional lines (point 24).
19. **A label may split its GS1 data over several codes.** `Gs1Data.ParseLabel(texts)` gives one `Gs1Data` for each and checks over all of them the data GS1 wants
    together; `Parse` checks one code on its own. The most common logistic label has its content in one GS1-128 and its SSCC in another.
20. **The names of GS1**: `Gs1Data.Text`, with its parentheses, as printed; `Gs1Data.ElementString`, as a scanner gives it; `Gs1Fault.Position`, `.Message`
    and `.TextIndex`, which text of a label; `Gs1DataException.Fault`; `Code128.MaximumGs1Characters`, 48.
21. **`adpdf qrbill` reads a plain JSON**, its values as the bill prints them: the amount a number, the reference one string whose first character tells its kind, a member left
    out left blank, no currency meaning francs, and null refused. A bill with a fault has every one listed, with its member and its section, and is never drawn. `--append-to` always adds
    an A4 page after the last: no page received has room that is known to be free. `--perforated` leaves the lines out. The tool carries the Liberation faces, so that a slip needs no
    font installed.
22. **A specification has a content and few options**: `data`, `width`, `height`, `correct`, `gs1=yes` and `text=hide`; one unknown, repeated or that does not go with the
    symbology is a fault. Without a size, a matrix code and a Code 128 have modules of 1 point and bars of 15 mm, and an EAN or a UPC its nominal size. An EAN or a
    UPC without its check digit is refused, with the digit in the message; twelve digits given as an EAN-13 that are also a whole UPC-A are told both. The names: `BarcodeSpecification.Parse` and `Check`, `Code`, `Width` and `Height`; the union
    `BarcodeSpecificationCheck(BarcodeSpecification, BarcodeSpecificationFault)`; `BarcodeSpecificationFault.Position` and `.Message`;
    `BarcodeSpecificationException.Fault`; `canvas.DrawBarcode(specification, x, y)`; `ShowsText`, whether the text under a linear code is drawn. A position counts
    from 0, and is the character's own where one is refused. A side is 14,400 points at most, a page's: a greater one is a fault. A PDF417 is as large as fits its width and its height, and its height alone
    gives its width. A GS1-128 without a width is 468 points wide at most.
23. **`adpdf barcode` draws a page of the code's size**, for another program to place, and has `--json` and `--overwrite` as the other verbs that write a file. `stamp --barcode` takes its content as it is, as a stamp plan does: no field is read in it.
    `bates --barcode` takes a specification without its content, which is each page's number, and refuses an EAN or a UPC, the number of an article.
24. **A received bill faulty in its additional lines alone is given without them.** The guidelines ask not to reject a bill for an error in the billing information or the
    alternative schemes (4.2.1, table 7, status A). `CheckPayload` gives a `SwissQrBillWithFaults`, with `Bill`, which has not the faulty lines, and `Faults`; a message and
    billing information too long only together leave the message. `FromPayload` throws all the same, so that nothing is lost in silence, and a bill is built as strictly as before.
25. **The generation options take M06's viewer preferences.** `PdfGenerationOptions.ViewerPreferences` is `PdfViewerPreferences.None` by default, never null, and writes nothing
    then; `ViewedWith(configure)` changes it and `WithoutViewerPreferences` takes it away. `adpdf qrbill` asks for no print scaling on a document of the slip alone; one the slip is appended
    to keeps its own.
26. **A mark scaled down with its drawing is reported**: `PdfOperationCode.MarkScaledDown`, `stamp.scaled-down`: one entry in a save for each stamp, and for each call that puts an
    exhibit stamp or numbers pages, with the first page, how many there are and the smallest scale. A code in it may be too small for its scanner. A scale above 99.9 % is not
    reported, nor is a mark without a drawing.
27. **`BarcodeNarrowing` is a value object**, from 0 to 0.5 of a module, `None` its 0 and the default; `NarrowBars` takes the plain number. **`SwissQrBillException` is a
    `FormatException`**, as `Gs1DataException` and `BarcodeSpecificationException` are: no PDF is involved.

## Rejected alternatives

- **An encoder as a service**, `IBarcodeEncoder`: a request, a call and a result where a value does.
- **A service that draws codes on pages**: the canvas and the stamper place things already.
- **A template for a code's content**, `"{bates}"`: shorter, but it computes nothing, a digest or a signed link, and serves codes alone.
- **The bold face in the package, or a dependency on `AdCodicem.Pdf.Fonts`**: 170 KB under another license, or 2 MB, for whoever wants a QR code.
- **Version 001 of the SEPA code**: it asks for a BIC everywhere and says nothing more.
- **A fault at a time**: one round trip to the user for each.
- **The smaller of the two shapes, for a Data Matrix**: the shape on the paper would change with the content.
- **A square as wide as it is high for a code made from its page**: a PDF417 would leave most of it empty.

## Consequences

- `AdCodicem.Pdf` gains the drawing that knows its page and `IPdfCanvas.Fonts`; the rest is the new package's.
- A mark that has a drawing for each page writes it on each page: a Code 128 is a few hundred bytes a page, measured when it is written.
- A new version of the Swiss guidelines is a change of the library, which its release notes say.
- M10 needs [#42](https://github.com/AdCodicem/AdCodicem.Pdf/issues/42) first: an API baseline for each package.
