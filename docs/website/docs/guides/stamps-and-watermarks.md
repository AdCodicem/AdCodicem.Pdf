---
title: Stamp pages
description: Put a stamp or a watermark on the pages of an existing document, in a corner or across them, with a frame, a drawing or the page's number, and read what the save had to close around it.
---

# Stamp pages

`IPdfStamper` puts marks on the pages of a document you opened, and the next save writes them. A stamp is what you stack in a
box — lines of text, rules, drawings —, at one place of each page. [Content on existing pages](../concepts/content-on-existing-pages.md) explains what
a mark changes in the file, and what it never touches.

## Stamp every page

```csharp
using AdCodicem.Pdf.Documents;

var stamper = new PdfStamper();

using var document = new PdfReader().Open("contract.pdf");
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
document.Save("contract-copy.pdf");
```

Each `Line` adds a line below the last, and the stamp stands in the middle of the page. It names every page unless you say which:

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Line("Received")
    .Line("29 December 2026")
    .OnPages((PdfPageIndex)0)
    .Build());
```

## Put a watermark across the pages

```csharp
stamper.Stamp(document, PdfStamp.Watermark("COPY"));
```

It is a stamp like another: a gray line, turned by 45°, faded, as large as the page lets it. Change it through its builder:

```csharp
stamper.Stamp(document, PdfStamp.Watermark("DRAFT").ToBuilder().Faded(0.15).Build());
```

`Faded` needs PDF 1.4, and a save raises the version of an older document. Where transparency is not allowed, as in PDF/A-1, put a light
color under the page instead: `.Faded(1).Under()`.

## Choose where it stands

Nine verbs name a place, from `AtTopLeft` to `AtBottomRight`. In a corner, the stamp is 24 points from both edges unless you
say how far:

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Line("RECEIVED")
    .AtTopRight(28, 28)
    .Build());
```

Places are those of the page as its reader sees it: "top right" is at the top right of a page shown turned too, and the stamp
reads upright there. Distances are in points on paper. `FromTrimBox()` and `FromMediaBox()` measure them from another of the page's boxes.

`Turned(-8)` turns the stamp, counterclockwise where the angle is positive. A stamp larger than the room its place leaves it is scaled down to stay whole on the page.

## Frame it, rule it, draw in it

```csharp
var red = new PdfRgbColor(0.7, 0, 0);

stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Drawing(60, 20, canvas => canvas.Content.SetFillColor(red).Rectangle(0, 0, 60, 20).Fill())
    .Line("RECEIVED")
    .Rule(1, red)
    .Line("Page {page} of {pages}")
    .StyledAs(style => style.Colored(red))
    .Framed(frame => frame.Rounded().DoubleLined().Colored(red).Filled(PdfColor.White))
    .AtTopRight()
    .Build());
```

`Drawing` gives you an [`IPdfCanvas`](../reference/api/AdCodicem.Pdf.Documents.IPdfCanvas.md) of the size you ask, in points, for anything else.

## Say what each page has

A line has fields, which each page fills:

| Field | What it says |
|---|---|
| `{page}` | The page's number in the document, from 1 |
| `{pages}` | How many pages the document has |
| `{label}` | The page's label, as a viewer shows it: `iv`, `A-3` |
| `{title}` | The document's title |

`{{` writes a brace. A document without a title, or a page without a label, leaves the field empty, and the save reports it
(`stamp.field-empty`).

## Put several stamps on a page

A page knows a mark by its identifier, `stamp` unless you say otherwise. A second stamp on the same page needs its own, or `Stamp` throws:

```csharp
stamper.Stamp(document, PdfStamp.Watermark("COPY"));
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Received").AtTopRight().KnownAs("received").Build());
```

## Put the stamp under the page

A mark is drawn over what the page shows. `Under` draws it first, below everything: a page that paints its whole
background, as a scan does, hides it.

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("DRAFT").Under().Build());
```

## Choose the text's style and font

`StyledAs` gives the style of every line, and `Line` takes one of its own,
a [`PdfTextStyle`](../reference/api/AdCodicem.Pdf.Content.PdfTextStyle.md); the stamper takes the registry its
fonts come from ([Register fonts](registering-fonts.md)):

```csharp
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;

var fonts = new PdfFontRegistry(registry => registry.AddFont("fonts/Inter-Bold.ttf"));
var stamper = new PdfStamper(fonts);
```

A font is embedded once in the document saved, cut down to the characters the stamps use, however many pages carry them.

## Keep the original's bytes

An incremental save appends the pages stamped to the file and changes none of its bytes, which a signed
document needs ([Save a document](save-a-document.md)):

```csharp
document.Save("contract-copy.pdf", new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
```

A signature's holder may have forbidden changes: the save then refuses, and names the signature. Where they are allowed, the save's
report names the signatures the marks come after. To leave signed documents unmarked, save with `RefuseSignedDocuments()`
([Save a signed document](save-a-document.md#save-a-signed-document)).

## Read what the save met

A page whose content is damaged may show a mark otherwise than asked, or not at all. The save says which:

```csharp
var result = document.Save("contract-copy.pdf");

foreach (var entry in result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ContentUnverified))
{
    Console.WriteLine($"Look at page {entry.PageIndex}: {entry.Message}");
}
```

[Stamp report codes](../reference/stamp-report-codes.md) lists the others. A character none of the fonts has is drawn as a box, and said
in `result.Diagnostics` under `text.code-point-not-covered`: give the stamper a font that has it.

## When a document cannot be stamped

- An encrypted document throws `PdfEncryptedException`.
- A page tree that writes a page inside its node's array, or lists something that is no page, throws
  `InvalidOperationException`: [repair the document](repairing-a-document.md) first, or leave that page out of the
  stamp's pages.
