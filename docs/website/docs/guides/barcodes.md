---
title: Draw barcodes
description: Draw a barcode on a page as vectors, choose its size for a scanner, its colors and its text, and show one on every page.
---

# Draw barcodes

The `AdCodicem.Pdf.Barcodes` package draws barcodes on the pages of `AdCodicem.Pdf`, as vectors: they stay sharp at any resolution. Add it:

```bash
dotnet add package AdCodicem.Pdf.Barcodes --prerelease
```

Make the code, then draw it:

```csharp
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

using var output = File.Create("label.pdf");
using var document = new PdfGenerator().Begin(output);

var code = Code128.Create("ABC-000123");
var page = document.AddPage(PdfPageSize.A4);
page.DrawBarcode(code, x: 72, y: 700, width: code.WidthAt(1.2), height: 50);
document.Finish();
```

`x` and `y` are its bottom left corner, in points from the page's. The height of a linear code
is yours; that of a QR Code or a Data Matrix, drawn before `Finish` like the first, follows from its width:

```csharp
var link = QrCode.Create("https://example.com/i/2026-118");
page.DrawBarcode(link, x: 72, y: 600, width: link.WidthAt(1.2));
```

[Barcodes](../reference/barcodes.md) lists the codes and what each holds.

`Create` refuses what the code cannot hold with an `ArgumentException`.

## Print the number of an article

An EAN or a UPC has a check digit, which tells most typing mistakes. `TryCreate` says whether the number is right:

```csharp
if (!Ean13.TryCreate(typed, out var product))
{
    Console.WriteLine($"{typed} is not the number of an article.");
    return;
}

page.DrawBarcode(product, 72, 500, product.WidthAt(0.94), 65);
```

For a number stored without its check digit, `Ean13.Complete` computes it. Never give it what a person typed: a digit left out would give another
article. The standard bounds their size, and `DrawBarcode` refuses a module under 0.75 point or over 1.87; 0.94 is the nominal one.

## Write GS1 data: an article, its batch, its expiry date

GS1 data gives each value an Application Identifier (AI) that says what it is: `(01)` for the number of an article, `(17)` for its expiry date,
`(10)` for its batch. Write each AI in parentheses, and put the data in a GS1-128, a GS1 DataMatrix or a GS1 QR code:

```csharp
var data = Gs1Data.Parse("(01)09506000134352(17)201231(10)ABC123");
var code = Code128.Create(data);

page.DrawBarcode(code, 72, 400, code.WidthAt(1.2), 60);
page.DrawBarcode(QrCode.Create(data), 72, 300, 60);
```

`Parse` refuses data that breaks GS1's rules: a check digit, a date, an AI that lacks the one it needs. For data a person typed, `Check` says what is
wrong and where:

```csharp
switch (Gs1Data.Check(typed))
{
    case Gs1Data data:
        page.DrawBarcode(QrCode.Create(data), 72, 400, 80);
        break;
    case Gs1Fault fault:
        Console.WriteLine($"Character {fault.Position + 1}: {fault.Message}");
        break;
    case null:
        break;
}
```

Where a value has an opening parenthesis, write it `\(`. The parentheses are printed under the bars and are not in the code. Data as a scanner gives it is
read too: [the reference](../reference/barcodes.md#gs1-data) says where its group separators (U+001D) go.

A GS1-128 holds 48 characters, and is 468 points wide at most: where `code.WidthAt(1.2)` is over that, which some thirty letters reach, draw it with a smaller module. Split the data of a label over several, and read them together, so that each AI finds the one it needs:

```csharp
var label = Gs1Data.ParseLabel("(02)09506000134352(37)20", "(00)395011015300000011");
```

Or put more in a GS1 DataMatrix or a GS1 QR code. Put the batch or the serial number last, as above: it then needs no separator, and the code is shorter.

## Choose how much of a QR Code may be lost

A QR Code reads even where a part of it is dirty or torn, as long as its three corner squares are whole. Ask for more correction where it will suffer, on a parcel or in
a workshop, and for less where the room is short; [the levels](../reference/api/AdCodicem.Pdf.Barcodes.QrCodeCorrection.md) say how much each allows:

```csharp
var label = QrCode.Create("ABC-000123", options => options.CorrectHigh());
```

The size follows from the content. Where codes of different contents must have the same, ask for the version the longest needs:

```csharp
var size = QrCode.Create(longest).Version;
var same = QrCode.Create(content, options => options.AtLeastVersion(size));
```

In a QR Code or a Data Matrix, a text outside ASCII says that it is in UTF-8. Should a scanner refuse such a code, or give a stray character before the text, an old one most
often, make it with `options.LeaveEncodingUndeclared()`: the scanner then guesses.

## Put a code where there is little room

A Data Matrix takes less room than a QR Code for a short content, half the width for `ABC-000123`, and its quiet zone is one module; a long content, of digits above all, may take more. A scanner in a workshop or a warehouse reads it; the camera of a
phone may need an application for it. Ask for a rectangle where the place is low, along the edge of a label:

```csharp
var part = DataMatrix.Create("ABC-000123", options => options.AsRectangle());
```

A rectangle holds [much less than a square](../reference/barcodes.md#data-matrix).

## Put a whole record in a PDF417

A PDF417 holds a record in any language, or bytes, in rows a laser scanner reads. It is drawn at a width as a QR Code is:

```csharp
var pdf417 = Pdf417.Create("INV-2026-118;2027-01-31;1234.50;EUR");
page.DrawBarcode(pdf417, 72, 600, pdf417.WidthAt(1.2));
```

`HeightForWidth` gives the height it takes, and `Columns` how many columns were chosen. Where the room is narrow, ask for fewer: the code is higher. Where it may be scratched or stained,
ask for more correction: the code is larger.

```csharp
var pdf417 = Pdf417.Create("INV-2026-118;2027-01-31;1234.50;EUR", options => options.InColumns(1).CorrectAtLevel(4));
```

`Compact` leaves the end of each row out. Keep it for codes that stay clean: the readers lose what they check a row by.

## Choose a size a scanner reads

A code is made of modules, the width of its thinnest bar or the side of its squares. `WidthAt` gives the width of the whole code for a module of a size, in points:

- 1.2 points, 0.42 mm, suits an office printer and a scan at 150 dots per inch;
- 0.7 points, 0.25 mm, is about the smallest a handheld scanner reads from an office printer.

When the room is fixed, divide its width by `code.WidthAt(1)`: that is the module the code would have. If it is too small, shorten the content.

The width holds the quiet zone, the light margin a scanner needs on each side of the code, and above and under a QR Code, a Data Matrix or a PDF417. Draw nothing in it. Give a linear code a height of 15 % of its
width at least, so that a scanner held askew still crosses every bar.

## Change its colors and its text

```csharp
page.DrawBarcode(code, 72, 600, code.WidthAt(1.2), 50, style => style
    .Colored(new PdfRgbColor(0, 0, 0.375))
    .OnBackground(PdfColor.White)
    .HideText());
```

By default nothing is drawn behind a code on a page or a form (`BackgroundAsNeeded`): ask for a white one over a picture or a tint. Keep the bars dark and what is
behind them light. Most scanners see in red light, where red bars vanish.

The text under the bars is in the registry's sans-serif font. `TextInFont` takes another, and `HideText` gives its room to the bars.

Where a press spreads the ink, `NarrowBars(0.1)` takes a tenth of a module off each bar. A printer that needs none is better left alone.

## Show one code on many pages

Draw it once in a form, and the form on each page, moved to its place. The file then holds the code once:

```csharp
var width = code.WidthAt(1.2);
var form = document.AddForm(new PdfRectangle(0, 0, width, 50), canvas => canvas.DrawBarcode(code, 0, 0, width, 50));

foreach (var size in sizes)
{
    document.AddPage(size).Content.Save().Transform(1, 0, 0, 1, 72, 40).DrawForm(form).Restore();
}
```

## Put a code on the pages of an existing document

A stamp takes a code, on white, which hides what the page shows behind it:

```csharp
using var received = new PdfReader().Open("contract.pdf");
var reference = Code128.Create("CASE-24-118");

new PdfStamper().Stamp(received, PdfStamp.CreateBuilder()
    .Barcode(reference, reference.WidthAt(1.2), 40)
    .AtTopRight()
    .Build());

received.Save("contract-stamped.pdf");
```

Keep the stamp opaque and over the page: `Faded` lets the page through the white, and `Under` puts the code behind it. A form field or an annotation lies over every stamp, whatever its white. The white covers what was there: choose a
place your documents leave free, or `WithoutBackground()` where the page is white. The code is written once, however many pages show it. A page can have a code of its own, its Bates number's for one: [Draw something different on each page](barcodes-per-page.md#give-each-page-its-code).

[`adpdf barcode`](command-line/draw-a-barcode.md) draws one from the command line, and `adpdf stamp --barcode` puts one on pages.
