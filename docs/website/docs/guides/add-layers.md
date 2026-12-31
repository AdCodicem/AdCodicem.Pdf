---
title: Add layers, and marks for paper or the screen only
sidebar_label: Add layers and print-only marks
description: Add a layer to a PDF, put stamps, headers and page numbers in it so that a reader can hide them, and write a mark that shows only once printed, or only on a screen.
---

# Add layers, and marks for paper or the screen only

This guide shows how to put marks in a layer that a reader switches on and off, and how to write a mark that is seen only on paper, or only on a screen. It assumes you
can [stamp pages](stamps-and-watermarks.md). [Layers](../concepts/optional-content.md) explains what a layer is; to take one
out, see [Remove or flatten the layers of a document](layers.md).

## Put a mark in a layer

```csharp
using AdCodicem.Pdf.Documents;

var stamper = new PdfStamper();

using var document = new PdfReader().Open("contract.pdf");
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Received").AtTopRight().InLayer("Office use").Build());
document.Save("contract-received.pdf");
```

Viewers with a layers panel list `Office use` there, visible. Every mark takes `InLayer`: stamps, headers and footers, exhibit stamps and Bates numbers. Those that name one layer share it.

If the document has a layer of that name, the mark goes in it. If it has several, the mark goes in the first, and the save reports
[`optional-content.name-ambiguous`](../reference/stamp-report-codes.md#codes-of-a-mark). Otherwise the layer is added, and leaves the document with the last mark in it when you
[remove them](stamps-and-watermarks.md#change-or-remove-a-mark-later).

## Print a mark without showing it

```csharp
stamper.Stamp(document, PdfStamp.Watermark("COPY").ToBuilder().OnlyWhenPrinted().Build());
```

The document reads as before on a screen, and every printed page says COPY. For the opposite, a notice that never reaches paper:

```csharp
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Draft under review").AtTopCenter().OnlyOnScreen().Build());
```

The library writes such a mark as an annotation or in a layer, whichever the document allows, and `Find`, `Remove` and a later stamp of the same name treat it as any other mark. A viewer that knows
neither way shows it and prints it: check the viewers your readers use before you count on it.

## Choose how a layer starts

Add the layer yourself before you stamp, to say more than its name:

```csharp
using AdCodicem.Pdf.Layers;

document.Layers.Add("Office use", layer => layer.Hidden().Locked());
stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Received").InLayer("Office use").Build());
```

A hidden layer is neither shown nor printed until the reader switches it on; a locked one is not switched from the viewer's panel. `PrintedOnly()` and `ShownOnly()` make a layer whose content is
all for paper, or all for the screen. A layer added this way stays when the marks in it are removed.

`Add` refuses a name the document already has. To use the layer where there is one:

```csharp
if (!document.Layers.Any(layer => layer.Name == "Office use"))
{
    document.Layers.Add("Office use");
}
```

## When the document claims PDF/A or PDF/UA

PDF/A-1 has no layers, and PDF/A-1, 2 and 3 have no content for paper or the screen only: a mark or a layer that asks for it is refused with a `PdfConformanceException`, before anything changes.
PDF/UA takes such a mark over the page, not under it, and no layer added with `PrintedOnly()` or `ShownOnly()`; a document that claims both PDF/A-4 and PDF/UA takes neither.
Decide what the document needs most:

- to keep the claim, leave the mark visible everywhere, in a layer from PDF/A-2 on;
- to keep the mark, let the stamper take the claim out. The save then reports
  [`stamp.conformance-claim-removed`](../reference/stamp-report-codes.md#codes-of-a-mark):

```csharp
var removing = new PdfStamper(options => options.RemoveBrokenClaims());
removing.Stamp(document, PdfStamp.Watermark("COPY").ToBuilder().OnlyWhenPrinted().Build());
```

`document.Layers.Add` never takes a claim out.
