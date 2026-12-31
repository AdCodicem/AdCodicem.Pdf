---
title: Leave notes and answer them
description: Put a note or an insertion mark on a page of an existing document, answer an annotation, say that it is accepted, rejected or done, and read a thread back.
---

# Leave notes and answer them

`IPdfAnnotator` puts annotations on the pages of a document you opened, and the next save writes them. A reader of the document sees them in
any viewer that shows annotations, and answers them in one that writes them; you answer theirs the same way.
An answer is read under its note where the viewer shows threads; pdf.js, in Firefox, shows the note alone.

## Put a note on a page

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

var annotator = new PdfAnnotator();

using var document = new PdfReader().Open("contract.pdf");
var note = annotator.Add(document, (PdfPageIndex)0, PdfNote.At(520, 700, note => note
    .Saying("Is the notice period three months?")
    .By("A. Martin")));
document.Save("contract-reviewed.pdf");
```

The point is the icon's upper left corner. The library draws the icon, so every viewer shows the same one; choose another, or have its window open at once:

```csharp
annotator.Add(document, (PdfPageIndex)0, PdfNote.At(520, 640, note => note
    .Saying("See the annex.")
    .Showing(PdfNoteIcon.Help)
    .Open()));
```

No date comes from the clock, so that the same calls write the same bytes: give one with `At` where it matters.

```csharp
annotator.Add(document, (PdfPageIndex)0, PdfNote.At(520, 580, note => note
    .Saying("Checked.")
    .At(DateTimeOffset.Now)));
```

## Mark where a text is missing

`PdfCaret` points at the place, and says what to insert:

```csharp
annotator.Add(document, (PdfPageIndex)0, PdfCaret.At(214, 431, caret => caret.Saying("of the lessee")));
```

The caret stands under that point as the page is shown, on a turned page too. `NewParagraph` adds the mark of a paragraph beside it. A caret needs PDF 1.5, and a save raises the version of an older document.

## Answer an annotation

`Reply` answers an annotation the document lists, or one you just put. Any markup is answered, a highlight or another answer among them:

```csharp
var answer = annotator.Reply(document, note, reply => reply
    .Saying("Yes, article 4.")
    .By("B. Durand"));

annotator.Reply(document, answer, reply => reply.Saying("Thank you.").By("A. Martin"));
```

An answer without text is refused: to say only what comes of an annotation, give its state.

## Accept, reject or tick an annotation

```csharp
annotator.Review(document, note, PdfReviewState.Accepted, reply => reply.By("B. Durand"));
```

`PdfReviewState` names the others: `Rejected`, `Cancelled`, `Completed` and `None`, and `Marked` and `Unmarked` for a tick. Each state is an answer of its
own, so a viewer keeps who said what. To change a state you gave, review that state, with a date:

```csharp
var accepted = annotator.Review(document, note, PdfReviewState.Accepted, reply => reply.By("B. Durand"));
annotator.Review(document, accepted, PdfReviewState.Rejected, reply => reply.By("B. Durand").At(DateTimeOffset.Now));
```

## Read a thread

An answer names what it answers in `Parent`, and a review state is in `State`:

```csharp
foreach (var markup in document.Annotations.OfType<PdfMarkupAnnotation>())
{
    if (markup.Parent is { Relation: PdfAnnotationRelation.Reply } parent)
    {
        Console.WriteLine($"{markup.Author} answers {parent.Id}: {markup.State?.Value ?? markup.Contents}");
    }
}
```

## Keep a conformance claim

An annotation that breaks what the document claims is refused with `PdfConformanceException`, before anything changes: a caret on PDF/A-1, or a color
the document's output intent does not define. Choose a color it does — PDF/A-1 colors annotations
in RGB alone —, or have the annotator take the claim out:

```csharp
var lenient = new PdfAnnotator(options => options.RemoveBrokenClaims());
```

To pin a file on a page instead of a text, see [Pin a file on a page](attachments.md#pin-a-file-on-a-page).
