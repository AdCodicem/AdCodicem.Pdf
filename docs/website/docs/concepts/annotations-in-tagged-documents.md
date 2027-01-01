---
title: Annotations in tagged documents
description: Where the annotations the library adds are in the logical structure of a tagged document, what is reported, and what becomes of a PDF/UA claim.
---

# Annotations in tagged documents

A tagged document has a *logical structure*: a tree of elements — sections, paragraphs, tables — in the order a screen
reader follows. An annotation that is not in the tree is on the page for the eye alone. So the library gives a place in
it to the annotations it adds, links and pinned files among them; a document without structure is given none.

## Where an annotation is read

The library does not know which words a highlight or a link lies over, so it cannot put the annotation beside them. Its
element, a `Link` for a link and an `Annot` for any other, goes at the end of what the structure has of the page: in the
last element there, or after it where that one can hold none, as a figure or a heading cannot. A reader comes to it after
the page's text. Each one is reported as `annotate.tag-appended`, which names the page and the annotation, so that you
can tell which documents someone may want to go over.

What is read aloud is the annotation's text. One that has none is given a description: the kind of the annotation, or
where the link leads. Give your own with `Saying`, in the language of the document.

The pages annotated are also set to be tabbed through in the order of the structure.

## What a PDF/UA claim asks

The place and the text are what PDF/UA asks of an annotation, so a claim holds, with two conditions that are the
document's: that it has a structure, and that its catalog states the language of its text. Without one of them, the
annotation is refused, or the claim taken out, as `PdfAnnotatorOptions.Conformance` says. A file pinned with
`Attachments.Add` is then refused, whatever the options.

In a PDF 2.0 document, PDF/UA-2 or not, an annotation that is only printed stays out of the structure, and nothing is
reported: no reader comes to what no screen shows.

PDF/UA-2 also asks that a link within the document lead to an element of its structure, not to a page alone. Only a named
destination can say so; a link to a page breaks that claim.

## PDF/A-1a

PDF/A-1 is made of PDF 1.4, which has no `Annot` element. In a document that claims its level A, the element is a `Note`
instead, and the claim holds. PDF/UA asks for an `Annot`: a document that claims both can take links, and no other
annotation without losing the PDF/UA claim.

## Annotations drawn into the page

Once flattened, an annotation is no more, but its words may be. A free text or a stamp holds words that a screen reader should still say: its drawing takes the
place of the annotation in the structure, and the element, an `Annot` until then, becomes a `Span`. Any other drawing — a highlight, the icon of a note, a line — says nothing by itself: it is
marked as an artifact, which a screen reader passes over, and the element goes if it held nothing else. What a note said is then in neither the page nor the
structure, and the report counts it (`flatten.contents-lost`).

## Certified documents

A certification may let annotations be added and nothing else change. Placing one would change the structure, and break the
certification: the annotation is then put beside the structure, and reported as `annotate.tag-omitted`. A certified
document that claims PDF/UA cannot keep both, and the annotation is judged to break the claim.

Taking an annotation out leaves the structure as it is for the same reason. Its place there then leads to nothing, reported as
`annotate.tag-kept`; neither the annotation nor a file it pinned can be reached through that place.
