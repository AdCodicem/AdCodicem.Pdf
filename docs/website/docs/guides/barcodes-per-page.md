---
title: Draw something different on each page
description: Give a stamp, an exhibit stamp or a Bates numbering a drawing that knows the page it lies on — its number, its piece, its Bates number —, test it, and know what it costs.
---

# Draw something different on each page

A line of a stamp has [fields](stamps-and-watermarks.md#say-what-each-page-has). Where text is not enough — a bar that grows with the
page, a tab for each piece, a code —, give the mark a drawing that is told which page it lies on.

## Draw by the page's number

```csharp
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

var stamper = new PdfStamper();
using var document = new PdfReader().Open("report.pdf");

// How far the reader is, as a bar at the foot of each page.
stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Drawing(200, 4, (canvas, page) => canvas.Content
        .SetFillColor(new PdfGrayColor(0.4))
        .Rectangle(0, 0, 200.0 * page.Number / page.Count, 4)
        .Fill())
    .AtBottomCenter()
    .Build());

document.Save("report-with-progress.pdf");
```

You draw from the lower-left corner of a box of the size you ask, in points; what goes past it is not shown. [`PdfMarkPage`](../reference/api/AdCodicem.Pdf.Documents.PdfMarkPage.md)
gives the page's number, how many pages the document has, and the page's label.

A drawing stacks with lines, rules, images and other drawings, and the stamp is placed, framed, faded, found and removed
[as any other](stamps-and-watermarks.md).

## Draw by the piece

```csharp
var exhibit = PdfExhibitStamp.CreateBuilder()
    .Line("Exhibit {piece}")
    .NumberPages("{piece-page}/{piece-pages}")
    .OnEveryPage()
    .Drawing(60, 4, (canvas, page) => canvas.Content.Rectangle(0, 0, 60.0 * page.PiecePage / page.PiecePages, 4).Fill())
    .Build();
```

The drawing is under the lines and the page number, wherever the stamp is: on the first page of the piece, or on each after `OnEveryPage()`. It is not on a
page that has its number alone, nor on a separator. [`PdfExhibitPage`](../reference/api/AdCodicem.Pdf.Documents.PdfExhibitPage.md) gives the piece as well, with its number and its title.

## Draw by the Bates number

```csharp
var numbering = PdfBatesNumbering.CreateBuilder()
    .Prefixed("ABC")
    .Drawing(80, 12, (canvas, page) => DrawTab(canvas, page.Bates))
    .Build();
```

The drawing is above the number. [`PdfBatesPage.Bates`](../reference/api/AdCodicem.Pdf.Documents.PdfBatesPage.md) is the text the page shows, `ABC000118`.

## Give each page its code

With the [`AdCodicem.Pdf.Barcodes`](barcodes.md) package, `Barcode` puts a barcode on each page, made from what the page is:

```csharp
using AdCodicem.Pdf.Barcodes;

var coded = PdfBatesNumbering.CreateBuilder()
    .Prefixed("ABC")
    .Barcode(page => Code128.Create(page.Bates), width: 144, height: 28, style => style.HideText())
    .Build();
```

A stamp and an exhibit stamp take it too: `Barcode(page => Code128.Create($"P-{page.Number:0000}"), 144, 28)`. A numbering and an exhibit stamp have one drawing, which
`Barcode` and `Drawing` each set.

The size is that of the place, the same on every page. A linear code fills it: allow for the longest content, whose bars are the thinnest: `Code128.Create("ABC999999").WidthAt(1.2)` is a width for it. A two-dimensional code
is as large as fits, in the middle. [Choose a size a scanner reads](barcodes.md#choose-a-size-a-scanner-reads) says what is large enough.

A mark larger than its room, for a long line beside the code or a small page, is scaled down whole, the code with it: choose a size your smallest page holds. The save's
report then has a [`stamp.scaled-down`](../reference/stamp-report-codes.md#codes-of-a-mark) entry: check it before you print.

## Draw text in it

`canvas.DrawText` draws with the fonts of the stamper, and `canvas.Fonts` gives them: to measure a text, or to choose a face, before
drawing it.

## Know when it runs, and what it costs

Your drawing runs at the save, once for each page marked, and again at each save. Take what you draw from the page you are given, never from a counter:
the pages come in no order to count on. Give the same drawing for the same page, and the same document gives the same bytes.

The page's number, count and label are those your other edits leave; its place in a piece and its Bates number are those it was marked with. A drawing cannot
`await`: fetch the data first.

What it throws reaches you as it is, out of the save, and the document you hold stays as it was: mend the cause, and save again. A file being replaced keeps
what it had.

What each page draws is written for that page alone. What is the same on all of them costs less once: draw it with the `Drawing(width, height, canvas => …)` of a `PdfStamp`.

In a document that claims PDF/A or PDF/UA, each page's drawing is judged at the save, as
[any drawing is](stamps-and-watermarks.md#stamp-a-pdfa-or-pdfua-document).

## Test it

The page is a value a test makes:

```csharp
Draw(canvas, new PdfMarkPage(number: 3, count: 12, label: "iii"));
```
