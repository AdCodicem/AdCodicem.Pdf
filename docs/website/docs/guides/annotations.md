---
title: Read and add annotations
description: List a document's comments, highlights and other annotations, export them as JSON, and highlight, underline or strike out text.
---

# Read and add annotations

What a reviewer leaves on a page, such as a highlight, a note or a stamp, is an *annotation*: it lies over the page's content
without changing it. Links and form fields are annotations too: to add a link, see
[Put links on existing pages](links-on-existing-pages.md).

## List the annotations

`Annotations` reads them page after page as you go through it, so a long document costs no more memory than its heaviest page.
Each is a record of its own kind:

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("reviewed.pdf");

foreach (var annotation in document.Annotations)
{
    if (annotation is PdfMarkupAnnotation comment)
    {
        Console.WriteLine($"Page {(int)comment.Page + 1}, {comment.Author}: {comment.Contents}");
    }
}
```

`PdfMarkupAnnotation` is what comments share: an author, a subject, a date, what it answers. A kind the library has no
record for is a `PdfOtherAnnotation`, whose `Subtype` says what the file calls it. `OnPage` lists one page's:

```csharp
var highlights = document.Annotations.OnPage((PdfPageIndex)0).OfType<PdfTextMarkupAnnotation>();
```

An entry of a page that is no annotation is left out and reported in the document's
[diagnostics](../reference/diagnostics.md) (`annotation.entry-ignored`).

## Export them as JSON

`ToJson` gives the annotations as [`annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json)
describes them, the replies to a comment below it:

```csharp
File.WriteAllText("comments.json", document.Annotations.ToJson());
```

`WriteJson` writes the same to a `Utf8JsonWriter`, without holding it whole: use it for a document with many annotations.

## Mark text

An `IPdfAnnotator` puts an annotation on a page. Give it the area of the text, in points from the page's lower left corner:

```csharp
IPdfAnnotator annotator = new PdfAnnotator();
var line = new PdfRectangle(72, 700, 310, 714);

annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(line, highlight => highlight
    .By("Me Martin")
    .Saying("To be checked against the lease")));
annotator.Add(document, (PdfPageIndex)0, PdfStrikeOut.Over(line));

document.Save("annotated.pdf");
```

`PdfUnderline` and `PdfSquiggly` underline text, the second in a zigzag. `Colored` and `Faded` change the color, yellow for a
highlight and red for the others, and the opacity. Text over several lines, or text that is turned, takes a list of `PdfQuad`, one
for each piece of a line, its four corners named as the text reads.

The annotation is drawn in the file, so that every viewer shows the same. `Add` returns it as it will be read, and
`document.Annotations` lists it at once.

`InLayer("Review")` puts it in a layer that readers can hide, made where the document has none of that name.

### On a document that claims PDF/A or PDF/UA

An annotation that would break the claim is refused with a `PdfConformanceException`, and nothing changes. PDF/A-1 allows no
transparency: underline or strike out text there rather than highlight it. To annotate all the same and drop the claim:

```csharp
IPdfAnnotator annotator = new PdfAnnotator(options => options.RemoveBrokenClaims());
```

The save's report then says what broke the claim
([`annotate.conformance-claim-removed`](../reference/annotation-and-layer-codes.md)).

### On a signed document

Save with `PdfSaveMode.Incremental`, which keeps what the signatures cover. A certification that forbids annotations makes the save
throw a `PdfSignatureInvalidationException`: see [Save a document](save-a-document.md).

## Find comments whose links are broken

[Validating the document](validate-a-received-document.md) reports replies that answer one another in a circle and windows
attached to another comment than their own: see `annotation.reply-cycle` and `annotation.popup-parent-mismatch` among the
[validation rules](../reference/validation-rules.md).
