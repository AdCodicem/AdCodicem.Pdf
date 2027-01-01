---
title: Remove annotations
description: Take the comments of a reviewed document out by kind, author, page or date, know what goes with them, and give the annotations that have no appearance one every viewer shows.
---

# Remove annotations

`IPdfAnnotator` takes annotations out of a document you opened, and the next save writes the pages without them.

## Take out every comment

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

var annotator = new PdfAnnotator();

using var document = new PdfReader().Open("reviewed.pdf");
var count = annotator.Remove(document, PdfAnnotationFilter.Default);
document.Save("final.pdf");
```

`PdfAnnotationFilter.Default` takes every annotation but links and the faces of form fields. `Remove` gives how many were taken out.

A full rewrite, which is what `Save` does by default, writes nothing of them, whatever named them. An incremental update leaves them in the bytes of the revisions before it, where
[an earlier revision](revisions.md) still shows them: do not send one to someone who must not read the comments.

## Choose which ones

A filter takes the annotations that meet all its conditions:

```csharp
annotator.Remove(document, filter => filter
    .OfSubtype(PdfAnnotationSubtype.Highlight, PdfAnnotationSubtype.Text)
    .By("Me Durand")
    .OnPages(0..10)
    .Before(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)));
```

| To take | Call |
|---|---|
| Those of some kinds | `OfSubtype(PdfAnnotationSubtype.Highlight, …)` |
| Those of some authors, as the annotations spell them | `By("Me Durand", …)` |
| Those of some pages | `OnPages(0..10)`, or any [page selection](../reference/page-selection.md) |
| Those last changed before, or after, an instant | `Before(date)`, `After(date)` |
| Those a condition of yours holds for | `Matching(annotation => annotation.Contents is null)` |

Links are taken out only where you name them: `OfSubtype(PdfAnnotationSubtype.Link)`. The face of a form field is never taken out: naming
`PdfAnnotationSubtype.Widget` is refused.

To take out one annotation you read, give it to `Remove`:

```csharp
var note = document.Annotations.First(annotation => annotation.Contents == "To check");
annotator.Remove(document, note);
```

## Know what goes with them

An annotation taken out takes along the window that shows its text, and every answer to it, whoever wrote those: an answer to nothing would mean nothing.
Remove the comments of one author, and the answers of another go with them. The save's report counts them:

```csharp
var result = document.Save("final.pdf");

foreach (var entry in result.Report.Entries)
{
    Console.WriteLine($"{entry.Code}: {entry.Message}");
}
```

A file that only the annotation held leaves the document as well, and the report names it. [Annotation codes](../reference/annotation-and-layer-codes.md)
lists what is reported.

In a tagged document, the structure no longer names what was taken out, unless the document is certified: its structure stays as it is, [reported as
`annotate.tag-kept`](../concepts/annotations-in-tagged-documents.md#certified-documents). On a signed document, the save refuses the edit where the signature forbids it, as
[for any other](save-a-document.md).

From a shell, [`adpdf annotations remove`](command-line/flatten-annotations.md) does the same.

## Give annotations the appearance they lack

Some programs write an annotation without saying what it looks like. Each viewer then draws it in its own way, and some draw nothing. Draw them once
for all:

```csharp
annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default);
```

Each is drawn as the library draws one of its own of that kind, from the colors, lines, words and opacity the file gives it. A free text is set in the fonts of
the annotator, which may break its lines elsewhere, in the size, the weight, the slant and the color the file says. What is drawn near to what the file asks for, a cloudy border as a plain one or a rich text in one style for example, is reported. So are those that
stay as they were: stamps, whose picture nothing in the file gives, and the kinds the library does not draw. An answer to a comment has nothing to draw.
