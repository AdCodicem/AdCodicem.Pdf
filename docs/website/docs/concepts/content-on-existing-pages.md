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

No stream of the page is decoded to be written, copied, or compressed again. What the page showed it still shows, to the
byte, whatever its producer wrote and whether or not the library understands it. A stream several pages share stays shared.
And in an [incremental update](writing.md), the revision added holds the pages marked, the marks and their fonts, and
nothing else the document had, but its catalog where the version it declares has to change, or where a page drawn brings layers.

## What a page leaves behind

A page's content owes nothing to what comes after it, since nothing was to come. Chromium flips the page's coordinates once,
at the start, and never flips them back. PDFKit saves a graphics state it does not restore. A page cut short ends in
the middle of a line of text. Drawn right after any of these, a mark would be upside down, clipped, or lost.

So the library reads the content of the pages it marks, once, and counts what it leaves open. It saves the graphics state
before the page's content and restores it after, as many times as that content needs, and ends the text and the marked
content left open: a mark is always drawn in the state the page starts with. The save's report says where that
took more than one save and one restore ([Stamp report codes](../reference/stamp-report-codes.md)).

There is one thing this cannot mend. Where the compressed data of a page is damaged, viewers draw what comes before the
damage and stop: poppler, MuPDF and PDFium all do. What follows is not shown, whether it is the rest of the page or a mark
over it. So there, and there only, a mark asked over the page is put under it, where it is drawn first, and the page is reported.

## Where the reader sees it

A page may be shown turned, start away from the origin, be cropped, or count in units larger than a point. A mark's place is
given on the page as it is shown, and its sizes on paper: the library works back from there to the page's own coordinates, so
the same stamp stands at the same place, upright, on every page. It does so at the save, on the page as your other changes leave it.

## Written once

What a stamp says alike on every page is one object of the file, which the pages draw. Only what differs — a page's number, and
the frame around it where its width changes with it — is written in each. A font is embedded once.
A stamp that holds a page or an image as large as each page lets it is laid out on each: what it draws of other files, and its drawings, are
still written once.

## A page drawn on a page

A page of another document comes as a form: a drawing with resources of its own, which a page draws by its name. It is held
once, whatever the number of pages that draw it, and cut to its visible part, its rotation undone. Its content is not rewritten: where it
was several streams they are joined, since a form has one, and its fonts and its images come as they were, those that two pages of one document share only once.

`Stamp` reads the content of the page, to check it, and the save reads the rest, its fonts and its images, which is why its
document must stay open. An image file is
the same thing: a page made of the image, drawn on yours.

A document that claims to conform to PDF/A or PDF/UA makes a promise for all it holds, the pages drawn on it included. The library does not
check yet that a page or an image it brings keeps that promise: a letterhead whose fonts lack what PDF/A-1 asks breaks it. Bring
to such a document pages that conform to the same standard, and validate what you save.

## Names

A mark's font, or the page it draws, has a name in the page's resources, and a page's resources may be shared by many. A page marked gets
a resource dictionary of its own, which holds everything the one it had, or inherited, holds; that one is not changed. The
names the library gives start with `Adc`, and are past any the page's resources or its content already use.

## Marks are not the document's words

A mark is written as an artifact: content that is there for the page, not for the text. A screen reader passes over it, and
the logical structure of a tagged document does not know it. The structure of a page drawn on another stays in its own document. What you
draw yourself may well be the document's words, and is an artifact all the same: the save's report says so for each page of a tagged document.

## When it happens

`Stamp` records the mark in the document's [change set](the-change-set.md); a save writes it. Until then the document reads
as it did, and a mark follows its page wherever it is moved, or goes with it when it is removed. The save leaves the
document you hold as it was, its marks still in the change set. So a document marked is copied from nowhere — `Extract`,
`Insert`, a merge, a split and an imposition refuse it, for all its pages —, since the copy would lack them: save it, and open the file saved.
