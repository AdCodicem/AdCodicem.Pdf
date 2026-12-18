---
title: Pages
sidebar_position: 11
description: How the library lists a document's pages, what a page inherits from the page tree, what its effective boxes are, and how its labels follow it.
---

# Pages

A document's pages are not stored as a list. The catalog's `/Pages` names the root of a **page tree**: nodes that list
kids, which are nodes again or pages. [`PdfDocument.Pages`](../reference/api/AdCodicem.Pdf.Documents.PdfDocument.md)
walks that tree and gives the pages in the order it lists them, as a
[`PdfPageCollection`](../reference/api/AdCodicem.Pdf.Documents.PdfPageCollection.md) of
[`PdfPage`](../reference/api/AdCodicem.Pdf.Documents.PdfPage.md).

## Which pages a tree has

The library counts pages the way its validation does, and the way qpdf, poppler and PDFium show them:

- a kid that is null, names an object the file lacks, or is neither a page nor a node still takes a page's place. It is
  a blank US Letter page with no resources, whose `IsStandIn` is set, so that every page after it keeps its number;
- a page or a node listed twice is listed twice;
- a kid that loops back to a node above it lists nothing.

A tree that lists nodes again can describe more pages than any file could hold — sixty nodes each naming the next twice
describe 2<sup>60</sup>. The pages a repeat adds are bounded by the number of objects in the file, which a valid tree,
listing each page once, never reaches; past it the list stops and the document reports `pages.repeats-cut`.

## What a page inherits

Four keys may be given by a node for every page below it: `/MediaBox`, `/CropBox`, `/Rotate` and `/Resources`. A page
takes its own value, or else the value of the nearest node on the path from the root down to it.

That path is the one the walk went down. A page's `/Parent`, which is meant to point back up, is never followed: on a
damaged file it can point at a node that does not list the page, or at nothing.

## Effective boxes, rotation and user unit

`PdfPage` gives each attribute as a viewer applies it:

| Property | Value |
|---|---|
| `MediaBox` | The page's own or inherited `/MediaBox`; US Letter (612 × 792) when it is missing or is no rectangle |
| `CropBox` | The page's own or inherited `/CropBox`, cut to the media box; the media box when it is missing, no rectangle, or outside it |
| `BleedBox`, `TrimBox`, `ArtBox` | The page's own value, cut to the crop box; the crop box otherwise. These are not inherited |
| `Rotate` | A `PdfPageRotation`, 0, 90, 180 or 270: the page's own or inherited `/Rotate`, normalized; a value that is not a whole quarter turn reads as 0 |
| `UserUnit` | The page's own positive `/UserUnit`; 1 otherwise |
| `Resources` | The page's own or inherited resource dictionary, or null |

Every rectangle is a [`PdfRectangle`](../reference/api/AdCodicem.Pdf.Documents.PdfRectangle.md), normalized so that its
lower-left corner comes first whatever order the file wrote them in.

## How an edit changes the tree

An edit — a rotation, a removal, a move, a page inserted ([Edit pages](../guides/edit-pages.md)) — changes the tree
in place: only the nodes on the path of the page it touches, and the page, are recorded in the document's change set,
so that an incremental update writes those and nothing else. A rotation writes the page's own `/Rotate`; a page moved
under another node writes what it inherited as its own entries; a page removed leaves its node, every `/Count` above it
is lowered, and its object goes from the document, every reference to it dropped by its owner and reported
([Assembly report codes](../reference/assembly-report-codes.md)).

Pages inserted from another document are an assembly of two parts, the document the first and kept as it is: the pages
are copied as a merge copies a part ([Merge fidelity](merge-fidelity.md)), what they bring goes into the document's own
outline, form, name trees and structure, and the document's objects keep their numbers. The insertion is recorded in the
change set like any edit — the pages, the nodes they land under, and the catalog entries they add to —, so that an
incremental update leaves the signed revisions as they are; the pages' content is not read until the save, which reads it
from the document they came from.

Only a tree whose every page and node is an object of its own, listed once, can be changed in place. Any other — a
page or a node listed twice, a kid that is no page, a page written inside its node — is refused: no in-place change of
it would give the pages a reader expects, and a repair derives the tree again.

## Page labels

A page's label is what a viewer shows in place of its number. The document gives it by ranges, in the `/PageLabels`
number tree: each range starts at a page and gives a style — decimal, Roman numerals or letters, upper or lower case,
or none —, a prefix and the number its first page has. The library reads the ranges once and makes a label only when it
is asked for, so that a document of thousands of pages in a few ranges costs a few ranges.

An edit works on labels page by page: each page's label — its range's style and prefix, and its own number — goes with
the page, and the ranges are made again from the labels in their new order, each range as long as the labels go on one
from the other. An order no range can follow, numbers running down after a reorder, costs a range a page; past 64 ranges
the tree is balanced into leaves of 64.

A document made of other documents' pages — pages extracted, or the parts of a case file — is labeled by a plan,
`PdfPageLabelPlan`: `Keep`, the default, gives each page the label its document gave it, and a page whose document had no
labels its number in the new document; `Continuous` numbers every page in one decimal run; `PerPart` numbers each part
from 1 behind a prefix of its own; `Explicit` gives the ranges. Whichever it is, the labels are written as the fewest ranges
that give them.

Letters run `A` to `Z`, then `AA` to `ZZ`, then `AAA`: the letter is repeated, not counted in base 26. A Roman numeral
past 3,999 repeats `M`, as pdf.js writes it. A tree without the entry for the first page, which ISO 32000 requires and
many producers leave out, gives the pages before its first range an empty label, which is what viewers show; a tree the
library writes always has it.

## What it costs

The tree is walked the first time the collection is read, and again after the document changes. The walk parses each
node and page once; the collection then keeps 16 bytes a page, and a `PdfPage` is read when it is asked for. Listing the
pages of the 1,000-page journal in the corpus allocates about 2.4 MB, nearly all of it the parsing of the pages
themselves.
