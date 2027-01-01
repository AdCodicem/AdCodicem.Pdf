---
title: Stamp pages
description: Put a stamp, a watermark, a header or a footer on the pages of an existing document, with a frame, the page's number, a page of another document, an image or a drawing of your own, change or remove it later, and read what the save had to close around it.
---

# Stamp pages

`IPdfStamper` puts marks on the pages of a document you opened, and the next save writes them. A stamp is what you stack in a
box — lines of text, rules, drawings, pages of other documents, images —, at one place of each page; a header and a footer are lines along its top and bottom edges. [Content on existing pages](../concepts/content-on-existing-pages.md) explains what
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

`Turned(-8)` turns the stamp, counterclockwise where the angle is positive. A stamp larger than the room its place leaves it is scaled down to stay whole on the page. Where it holds a drawing, the save's report [says so](#read-what-the-save-met).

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
To draw something else on each page, take the page as well: [Draw something different on each page](barcodes-per-page.md).

## Say what each page has

A line has fields, which each page fills:

| Field | What it says |
|---|---|
| `{page}` | The page's number in the document, from 1 |
| `{pages}` | How many pages the document has |
| `{label}` | The page's label, as a viewer shows it: `iv`, `A-3` |
| `{title}` | The document's title |

`{{` writes a brace. A document without page labels gives each page's number for its label, as viewers do. A document without a title, or a
page whose label is empty, leaves the field empty, and the save reports it (`stamp.field-empty`).

## Add a header and a footer

```csharp
stamper.Stamp(document, PdfHeaderFooter.CreateBuilder()
    .Header(header => header.Left("{title}").Right("Confidential"))
    .Footer(footer => footer.Center("{label}").Right("{page} / {pages}"))
    .SkipFirstPage()
    .Build());
```

Each has a text on the left, in the center and on the right, with the fields above. Texts too long to stand side by side are made
smaller together. `SkipFirstPage` leaves the document's cover without; the page after it is still page 2.

They stand 24 points from the edges of the page. A document that has a footer already keeps it, and nothing moves it: choose margins that clear
it, from the sides then from the top and bottom edges:

```csharp
stamper.Stamp(document, PdfHeaderFooter.CreateBuilder()
    .Footer(footer => footer.Center("{page} / {pages}"))
    .KeepMargins(40, 12)
    .Build());
```

Where odd and even pages differ, put two, each with its own identifier:

```csharp
stamper.Stamp(document, PdfHeaderFooter.CreateBuilder()
    .Footer(footer => footer.Right("{page}"))
    .OnPages(PdfPageSelection.Parse("1-z:odd"))
    .KnownAs("odd")
    .Build());
stamper.Stamp(document, PdfHeaderFooter.CreateBuilder()
    .Footer(footer => footer.Left("{page}"))
    .OnPages(PdfPageSelection.Parse("1-z:even"))
    .KnownAs("even")
    .Build());
```

## Put several stamps on a page

A page knows a mark by its identifier, `stamp` unless you say otherwise. A second stamp on the same page needs its own, or `Stamp` throws:

```csharp
stamper.Stamp(document, PdfStamp.Watermark("COPY"));
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Received").AtTopRight().KnownAs("received").Build());
```

## Change or remove a mark later

The file saved remembers the marks this library put on it. Stamp it again under the same identifier, and the new mark takes the place of
the old one:

```csharp
using var document = new PdfReader().Open("contract-copy.pdf");
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("CERTIFIED COPY").Build());
document.Save("contract-certified.pdf");
```

`Find` lists what a document has, and `Remove` takes a mark away from every page and says how many had it:

```csharp
foreach (var mark in stamper.Find(document))
{
    Console.WriteLine($"{mark.Id}: {mark.Pages.Count} pages");
}

int pages = stamper.Remove(document, (PdfMarkId)"received");
```

A page whose last mark goes has the content and the resources it had before the first. Save with a full rewrite, the default: an incremental update keeps the file as it
was before it, the marks included.

Another program's stamps are not listed, nor removed, nor is what `Draw` drew: put a drawing you may change later in a stamp. The layers of a page a stamp drew
leave the document with the last stamp that brought them, unless a page uses one. They leave with a page removed too, where the
document was not saved in between; in a file saved with the stamp, remove the stamp before the page. To have an identifier already on a page refused rather than replaced, build the stamper with
`new PdfStamper(options => options.RefuseReplacement())`.

## Put the stamp under the page

A mark is drawn over what the page shows. `Under` draws it first, below everything: a page that paints its whole
background, as a scan does, hides it.

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("DRAFT").Under().Build());
```

## Show it on paper only, or in a layer

`OnlyWhenPrinted`, `OnlyOnScreen` and `InLayer` say where a mark is seen, and what lets a reader hide it: see
[Add layers, and marks for paper or the screen only](add-layers.md).

## Put a letterhead under a letter

`Page` draws a page of another document, as text and lines, at its own size. Under the content, it is a letterhead:

```csharp
using var letterhead = new PdfReader().Open("letterhead.pdf");
using var letter = new PdfReader().Open("letter.pdf");

stamper.Stamp(letter, PdfStamp.CreateBuilder().Page(letterhead).Under().Build());
letter.Save("letter-with-letterhead.pdf");
```

Keep `letterhead` open until the last save: each reads the page from it. Its links and other annotations stay behind,
and the save's report counts them.

A stamp larger than its page is scaled down to it: an A4 letterhead fits a US Letter page. Name another page than the first, and
another size, in points on paper or as large as the page holds, scaled up as well:

```csharp
stamper.Stamp(letter, PdfStamp.CreateBuilder()
    .Page(letterhead, (PdfPageIndex)1, PdfStampSize.FitPage)
    .Under()
    .Build());
```

## Stamp an image

`Image` draws an image file, turned as the camera that took it says. At its own size, it follows the resolution its file states:

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Image(PdfImageSource.FromFile("logo.png"), PdfStampSize.Wide(90))
    .Line("Received")
    .Build());
```

The image is written once for all the pages and all the stamps that take it from the same `PdfImageSource`.

## Draw something else

`Draw` gives you a canvas on one page. Coordinates are in points on paper, from the bottom left corner of the page as it is
shown, even where it is shown turned:

```csharp
stamper.Draw(document, (PdfPageIndex)0, canvas =>
{
    canvas.Content.Rectangle(36, 36, 150, 24).Stroke();
    canvas.DrawText("Paid on 29 December", 42, 44, PdfTextStyle.Default);
});
```

The save runs this code, not the call: once in each save, so what it throws ends the save, and what it reads
must still be open then.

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

## Stamp a PDF/A or PDF/UA document

A document that claims PDF/A or PDF/UA keeps its claim: a mark that would break it throws `PdfConformanceException`, whose message says what breaks it,
the clause of the standard, and what to change. Marks as they are by default hold to PDF/A where the document has an output intent, and to PDF/UA where
it states its language. To put the mark all the same, have the stamper take the claim out of the document's metadata:

```csharp
var stamper = new PdfStamper(options => options.RemoveBrokenClaims());

stamper.Stamp(document, PdfStamp.Watermark("COPY"));
var result = document.Save("contract-copy.pdf");
```

`result.Report` then has `stamp.conformance-claim-removed`. A page of another document needs that document to claim as much, a letterhead included:
export it to PDF/A as well. What `Draw` and `Drawing` draw is judged as the save draws it. [Marks and a claim to
conform](../concepts/content-on-existing-pages.md#marks-and-a-claim-to-conform) says what is judged, and what is not.

## Read what the save met

On a page whose content is damaged, a mark or a drawing asked over it is put under it, or may not be shown. The save says which pages to look at:

```csharp
var result = document.Save("contract-copy.pdf");

foreach (var entry in result.Report.Entries.Where(entry =>
    entry.Part is null && (entry.Code == PdfOperationCode.MarkPlacedUnder || entry.Code == PdfOperationCode.ContentUnverified)))
{
    Console.WriteLine($"Look at page {(int)entry.PageIndex! + 1}: {entry.Message}");
}
```

A drawing scaled down with its mark is reported once, however many pages are concerned, under `PdfOperationCode.MarkScaledDown`: look for it where you stamp a code.

An entry whose `Part` is 1 is about a page or an image a stamp draws, and its index is in that document.
[Page content and geometry report codes](../reference/stamp-report-codes.md) lists the others. A character none of the fonts has is drawn as a box, and said
in `result.Diagnostics` under `text.code-point-not-covered`: give the stamper a font that has it.

## When a document cannot be stamped

- An encrypted document throws `PdfEncryptedException`, whether it is the one stamped or one a stamp draws a page of.
- A stamp cannot draw a page of the document it is put on, nor of one you put marks on, even once saved: save it, and open the
  file saved.
- A page tree that writes a page inside its node's array, or lists something that is no page, throws
  `InvalidOperationException`: [repair the document](repairing-a-document.md) first, or leave that page out of the
  stamp's pages.

From a shell, [`adpdf stamp`](command-line/stamp-pages.md) does the same.
