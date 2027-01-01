---
title: Crop, fit and normalize pages
description: Crop pages to a rectangle or by margins, fit them to A4, set their boxes, move them to the origin, fold their user unit and flatten their rotation, for every page of a document or for some, with the links and annotations that follow.
---

# Crop, fit and normalize pages

`document.Pages` changes the geometry of every page, and `document.Pages.Only(…)` that of the pages it names, by the
[selection](../reference/page-selection.md) an assembly takes. Each call waits in the document's change set, and the next
save writes it, as a full rewrite or an incremental update.

A page's own content is never written again: a transformation goes in a stream placed before it. Annotations,
links to the page, bookmarks, articles and the bounding boxes of a tagged document's structure move with the page.

## Fit pages to a size

`FitTo` scales what is visible of each page onto a size, turned to landscape for a landscape page:

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("exhibits.pdf");
document.Pages.FitTo(PdfPageSize.A4, fit => fit.KeepMargins(20).OnlyShrink());
document.Save("exhibits-a4.pdf");
```

| To | Call |
|---|---|
| Shrink a larger page and grow a smaller one, the default | `ShrinkOrGrow()` |
| Leave a page smaller than the size at its own | `OnlyShrink()` |
| Cover the size, cutting what passes it | `FillPage()` |
| Place the page elsewhere than at the center | `AlignLeft()`, `AlignRight()`, `AlignTop()`, `AlignBottom()` |

What a crop box hid of the page's content stays hidden; [an annotation there shows again](#read-what-did-not-follow). The page keeps its rotation, and has no user unit any more.

## Crop pages

Margins are points, taken from what the reader sees of the page, whatever its rotation:

```csharp
document.Pages.Only(2, 3..5).Crop(PdfCropArea.Margins(left: 40, top: 60, right: 40, bottom: 40));
```

A rectangle is in the page's own units and coordinates, as its boxes are:

```csharp
document.Pages.Only(0).Crop(PdfCropArea.Rectangle(new PdfRectangle(50, 50, 545, 792)));
```

:::warning
A crop hides, and removes nothing. What is outside the crop box is still in the file, for a text search, a copy or another
viewer to find: do not crop to redact.
:::

## Set the boxes

`SetBoxes` keeps each box it is not told about:

```csharp
document.Pages.SetBoxes(boxes => boxes.Trim(new PdfRectangle(8.5, 8.5, 603.8, 850.4)).RemoveArt());
```

A box is cut to the media box where it passes it, which the save's report says (`geometry.box-clipped`).

## Normalize pages for other software

Some software misplaces what it adds to a page whose media box does not start at the origin or that is shown turned, or
ignores the user unit:

```csharp
document.Pages.MoveOriginToZero();
document.Pages.FoldUserUnit();
document.Pages.FlattenRotation();
```

The pages look the same, at the same size on paper. `FoldUserUnit` refuses a page that would pass 14,400 points, the longest a
page without a user unit is: leave it out with `Only`. `FlattenRotation` turns the appearances of annotations and form fields
too; an annotation that asks to stay upright, as a note's icon does, stays so. A link always turns with its text.

## Stamp the pages, or copy them

A [stamp](stamps-and-watermarks.md) goes on the page as its geometry leaves it, at the size it was given, whether you stamp the
document before or after: fit exhibits to A4 and every stamp is as large.

An assembly, a split or a copy of the pages needs the changes saved. It throws `InvalidOperationException` until then: save
the document, and open the file saved.

A signed document is saved as an [incremental update](save-a-document.md), which leaves its signatures the revision they cover. A signature can lock
form fields: a change that moves one of them, as `FlattenRotation` and `FitTo` do, breaks that lock, and the save refuses it unless
[you allow it](../reference/saving.md).

To lay several pages on a sheet, see [Lay pages on sheets](page-geometry.md).

## Read what did not follow

A few things keep the coordinates or the size they had, and each is an entry of the save's report,
`geometry.annotation-not-transformed`: the scale of a measuring annotation or of a page's viewports, a page's
geographic registration, the views of a 3D
annotation, the text of a form field the document asks viewers to draw again, the text of a field or of a free text that has no
appearance, which a viewer draws at the size it had unless it is sized to its box, an annotation that several pages share, which moves with one of them, and the bounding boxes that a page's own content gives its
artifacts, such as a header or a footer. Nothing is drawn in the wrong place for the last: only software that reads those boxes is misled.

```csharp
PdfSaveResult result = document.Save("normalized.pdf");

foreach (var entry in result.Report.Entries)
{
    Console.WriteLine($"{entry.Code}: {entry.Message} (page {(int?)entry.PageIndex + 1})");
}
```

A page whose content moved, and that leaves something open or is damaged, has an entry too, under the
[page content and geometry report codes](../reference/stamp-report-codes.md). A page's thumbnail stays as it is, and is not reported.

A comment, a stamp or a link that lay where the page was cropped can show once the page is fitted to a size: only the page's own
content stays hidden there. The annotation is left as it is, and the report says so, `geometry.annotation-revealed`, with
its page: look at that page before you send the file, for it may show a comment its author had cropped away.

From a shell, [`adpdf normalize`](command-line/normalize-pages.md) does the same.
