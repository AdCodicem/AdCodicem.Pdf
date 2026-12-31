---
title: Read and add annotations
description: List a document's comments, highlights and other annotations, export them as JSON, and highlight text.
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

## Find comments whose links are broken

[Validating the document](validate-a-received-document.md) reports replies that answer one another in a circle and windows
attached to another comment than their own: see `annotation.reply-cycle` and `annotation.popup-parent-mismatch` among the
[validation rules](../reference/validation-rules.md).
