---
title: Content on existing pages
sidebar_position: 12
description: How a mark is put on a page someone else made — around its content, never in it —, what that leaves untouched, and what a page's content can do to it.
---

# Content on existing pages

A page's content is a program: a sequence of operators that move, scale, clip, and draw. To put something on the page,
a library can rewrite that program, or run one of its own around it. This library does the second, always.

## Around, never in

A page names its content as a stream, or as an array of streams a viewer reads one after the other. A page marked names an
array of three parts: a stream of ours, the page's own streams exactly as they were, and a second stream of ours. Marks
under the page are drawn by the first, marks over it by the last.

No stream of the page is decoded to be written, copied, or compressed again: each stays as it was, to the byte, whatever its
producer wrote and whether or not the library understands it. What the page showed it still shows, but for [one broken
shape](#what-a-page-leaves-behind). A stream several pages share stays shared.
And in an [incremental update](writing.md), the revision added holds the pages marked, the marks and their fonts, and
nothing else the document had, but its catalog where the version it declares has to change, or where a page drawn brings layers.

## What a page leaves behind

A page's content owes nothing to what comes after it, since nothing was to come. Chromium flips the page's coordinates once,
at the start, and never flips them back. PDFKit saves a graphics state it does not restore. A page cut short ends in
the middle of a line of text. Drawn right after any of these, a mark would be upside down, clipped, or lost.

So the library reads the content of the pages it marks, once, and counts what it leaves open. It saves the graphics state
before the page's content and restores it after, as many times as that content needs, and ends the text and the marked
content left open: a mark is always drawn in the state the page starts with. The save's report says where that
took more than one save and one restore ([Page content and geometry report codes](../reference/stamp-report-codes.md)).

One page can look different for it. Where its content moves or colors something at its start, saves nothing, and restores all
the same, viewers do not agree on what it shows: poppler and PDFium pass over a restore that answers no save, MuPDF goes back
to the state the page started with. Once the library has saved a state for that restore to answer, all of them go back: poppler and
PDFium then show such a page as MuPDF already did. The report names it (`stamp.content-balanced`).

There is one thing this cannot mend. Where the compressed data of a page is damaged, viewers draw what comes before the
damage and stop: poppler, MuPDF and PDFium all do. What follows is not shown, whether it is the rest of the page or a mark
over it. So there, and there only, a mark asked over the page is put under it, where it is drawn first, and the page is reported.

## Where the reader sees it

A page may be shown turned, start away from the origin, be cropped, or count in units larger than a point. A mark's place is
given on the page as it is shown, and its sizes on paper: the library works back from there to the page's own coordinates, so
the same stamp stands at the same place, upright, on every page. It does so at the save, on the page as your other changes leave it.

## Written once

What a stamp says alike on every page is one object of the file, which the pages draw. Only what differs — a page's number,
the frame around it where its width changes with it, a [drawing that knows its page](../guides/barcodes-per-page.md) — is written in each: in the page's own stream, where the mark is found again and
removed whole, and as one object a page where the mark is faded. A font is embedded once.
A stamp that holds a page or an image as large as each page lets it is laid out on each: what it draws of other files, and its drawings, are
still written once.

## A page drawn on a page

A page of another document comes as a form: a drawing with resources of its own, which a page draws by its name. It is held
once, whatever the number of pages that draw it, and cut to its visible part, its rotation undone. Its content is not rewritten: where it
was several streams they are joined, since a form has one, and its fonts and its images come as they were, those that two pages of one document share only once.

`Stamp` reads the content of the page, to check it, and the save reads the rest, its fonts and its images, which is why its
document must stay open. An image file is
the same thing: a page made of the image, drawn on yours.

## Names

A mark's font, or the page it draws, has a name in the page's resources, and a page's resources may be shared by many. A page marked gets
a resource dictionary of its own, which holds everything the one it had, or inherited, holds; that one is not changed. The
names the library gives start with `Adc`, and are past any the page's resources or its content already use.

## Marks are not the document's words

A mark is written as an artifact: content that is there for the page, not for the text. A screen reader passes over it, and
the logical structure of a tagged document does not know it. The structure of a page drawn on another stays in its own document. What you
draw yourself may well be the document's words, and is an artifact all the same: the save's report says so for each page of a tagged document.

A mark also says what it is: a header at the top of the page, a footer at the bottom, a watermark in the middle, from PDF 1.7 on, which defines
those words; a Bates number says that it is one from PDF 2.0 on, and is a header or a footer before.

## Marks and a claim to conform

A document that claims to conform to PDF/A or PDF/UA makes a promise for all it holds, its marks included. So each mark is judged by it:

- **Its fonts** must be embedded, which the 14 standard ones are not.
- **Its colors** are the device's, and an output intent must say how to show them: gray under any, RGB or CMYK under one of the same kind.
- **Transparency** is forbidden by PDF/A-1, and needs an output intent in the later parts.
- **The language** of its text must be stated for PDF/UA, by the document or by the style.
- **A page of another document** is judged by what that document claims, not by what is in it: PDF/A-2 and PDF/A-3 ask the same of a page,
  and nothing says that a page of a document that claims nothing holds to anything.

What breaks the claim is refused; or the claim is taken out of the metadata, and the report says so, for whoever prefers the mark. The claim is
never left in a file the mark made it false in. But a claim false before the mark stays: the library judges what it adds, not what was there. Validate what you
save where the claim matters, above all where a drawing of yours uses objects the document had, which are not judged.

A mark is judged once, as it is put: one the file holds already is what was there, and removing a mark gives back no claim it had taken out.

## Found again

The two streams of ours say, in their dictionaries, that they are: the last one names each mark, says which part of the two streams
draws it and which resources it uses, and what the page's own content and resources were. That goes where the page goes, through a
merge or a split. So a mark can be found, replaced or removed later, by another program using this library, from the file alone.

Whatever the number of marks, a page has one pair of streams: a second mark, put later, is written into the same two. Without its marks a page is
given back the very values it had, and nothing of ours is left on it — unless its [geometry changed](../guides/crop-and-fit-pages.md) as well: the
pair then stays, with the change alone.

A file can say anything, and another program can add to a page after us. The library believes a page only where it is as it leaves one: its stream first, its stream last, between
them the content it recorded, each mark a part that draws and closes what it opens, and nothing else drawn in its two streams. Otherwise it leaves
all of it alone, adds what you ask around it, and reports the page.

Resources are the page's, whoever gave them: those added, changed or removed since the first mark are what the page keeps when it is
marked again, or when its marks go.

What `Draw` drew has no identifier. It is kept with the page, moves with it, and is neither found nor removed.

## When it happens

`Stamp` records the mark in the document's [change set](the-change-set.md); a save writes it. Until then the document reads
as it did, and a mark follows its page wherever it is moved, or goes with it when it is removed. The save leaves the
document you hold as it was, its marks still in the change set. So a document marked is copied from nowhere — `Extract`,
`Insert`, a merge, a split and an imposition refuse it, for all its pages —, since the copy would lack them: save it, and open the file saved.
