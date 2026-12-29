---
title: Stamp pages
description: Put a line of text on the pages of an existing document, over or under what they show, choose the pages and the font, and read what the save had to close around it.
---

# Stamp pages

`IPdfStamper` puts marks on the pages of a document you opened, and the next save writes them. For now a mark is a stamp of
one or more lines of text, in the middle of the page, turned with it where the page is shown turned. [Content on existing pages](../concepts/content-on-existing-pages.md) explains what
a mark changes in the file, and what it never touches.

## Stamp every page

```csharp
using AdCodicem.Pdf.Documents;

var stamper = new PdfStamper();

using var document = new PdfReader().Open("contract.pdf");
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
document.Save("contract-copy.pdf");
```

Each `Line` adds a line below the last. A stamp names every page unless you say which:

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder()
    .Line("Received")
    .Line("29 December 2026")
    .OnPages((PdfPageIndex)0)
    .Build());
```

## Put the stamp under the page

A mark is drawn over what the page shows. `Under` draws it first, below everything: a page that paints its whole
background, as a scan does, hides it.

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("DRAFT").Under().Build());
```

## Choose the text's style and font

`Line` takes a [`PdfTextStyle`](../reference/api/AdCodicem.Pdf.Content.PdfTextStyle.md), and the stamper the registry its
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

A signature's holder may have forbidden changes: the save then refuses, and names the signature.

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
