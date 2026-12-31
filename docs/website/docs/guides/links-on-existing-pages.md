---
title: Put links on existing pages
description: Make a line of text or an area of an existing page lead to another page, a named destination, another file or an address, and list the links a document has.
---

# Put links on existing pages

A link is an annotation: `PdfAnnotator` puts it on a page, and the document's next save writes it. It leads where a
bookmark can: the target is the same `PdfLinkTarget` as [an outline item's](outlines.md).

## Link an area

`PdfLink.In` makes a rectangle of the page the link, in default user space units, from the lower left corner:

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("contract.pdf");
var annotator = new PdfAnnotator();

annotator.Add(document, (PdfPageIndex)0,
    PdfLink.In(new PdfRectangle(72, 640, 200, 654), PdfLinkTarget.ToPage((PdfPageIndex)1)));

document.Save("contract-linked.pdf");
```

## Link text that runs over several lines

`PdfLink.Over` takes a quadrilateral for each piece of a line, so that the space around the text stays free:

```csharp
PdfQuad[] pieces =
[
    new(new PdfRectangle(310, 640, 520, 654)),
    new(new PdfRectangle(72, 624, 180, 638)),
];

annotator.Add(document, (PdfPageIndex)0,
    PdfLink.Over(pieces, PdfLinkTarget.ToUri("https://eur-lex.europa.eu/"), link => link.Saying("The regulation on EUR-Lex")));
```

`Saying` gives what a screen reader says of the link. In a tagged document, a link that says nothing is given where it
leads: the address, the page, the name or the file.

## Choose where it leads

| Target | Opens |
| --- | --- |
| `PdfLinkTarget.ToPage` | A page of the document, or a `PdfDestination` with a place on it |
| `PdfLinkTarget.ToNamedDestination` | A place the document has a name for |
| `PdfLinkTarget.ToRemote` | Another PDF file |
| `PdfLinkTarget.ToEmbedded` | A PDF file attached to the document |
| `PdfLinkTarget.ToUri` | An address |

A page the document does not have is refused. A name it does not have is written as given: the place may be named later.

## Draw a frame

Nothing is drawn around a link unless you ask for it; `Framed` has viewers draw a line:

```csharp
annotator.Add(document, (PdfPageIndex)0,
    PdfLink.In(area, target, link => link.Framed(1, new PdfRgbColor(0, 0, 0.8))));
```

## List the links of a document

```csharp
foreach (var link in document.Annotations.OfType<PdfLinkAnnotation>())
{
    Console.WriteLine($"page {(int)link.Page + 1}: {link.Target}");
}
```

`Target` is null where the file does not say where the link leads, or names a place on no page of the document.

## See also

- [Annotations in tagged documents](../concepts/annotations-in-tagged-documents.md): where a link is read aloud, and what a PDF/UA
  claim asks.
- [Edit bookmarks](outlines.md), which lead to the same targets.
