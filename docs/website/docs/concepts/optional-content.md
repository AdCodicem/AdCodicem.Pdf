---
title: Layers
sidebar_position: 17
description: What a PDF's layers are, why a content waits on a condition rather than on a layer, and how what is shown on a screen, on paper and in an export is decided.
---

# Layers

A PDF can hold content that a viewer shows or hides: a watermark that prints and is not seen on the screen, the roads of a map,
the text of one language among several. ISO 32000 calls it *optional content* and its switches *optional content groups*; viewers,
and this library, call them **layers**. [`IPdfDocument.Layers`](../reference/api/AdCodicem.Pdf.Documents.IPdfDocument.md) reads
them.

## A layer holds nothing

A layer is a name and a state. The content does not lie in it: each piece of content, wherever it is, says what it waits on — a
section of a page, a drawing, an image, an annotation. Three things follow:

- one layer governs content on any number of pages;
- a layer may govern nothing at all, which [`layer.group-unused`](../reference/validation-rules.md#layers) reports;
- hiding a layer removes nothing. The content is still in the file, and anyone can bring it back: a layer is no way to redact.

## What a content waits on

A content names a layer, or a *membership*, which combines several: shown when any of them is shown, when all are, when any is
hidden, when all are; or by an expression of *and*, *or* and *not*. The library gives one type for all of it,
[`PdfLayerCondition`](../reference/api/AdCodicem.Pdf.Layers.PdfLayerCondition.md), and answers the one question a caller has of it:
is this content shown?

An expression is never given as a tree. In a received file it may nest a million deep or hold itself, and a tree would hand that to
whoever walks it. One that means nothing is ignored, as the specification has a reader do with one it does not support, and the layers beside it
decide.

A layer the document does not declare counts for nothing in a membership, and a content that waits on nothing else is shown. That is the safe side:
content that wrongly appears is noticed, content that wrongly vanishes is not.

## Configurations: the states a document opens in

The document says which layers are on when it opens, in its *default configuration*
([`Layers.Default`](../reference/api/AdCodicem.Pdf.Layers.IPdfLayerCollection.md)), and may offer others, such as a map's for hikers and
for drivers. A configuration also holds what a viewer's panel shows: the order of the layers under their titles, those a reader
cannot change, and the sets of which one shows at a time.

The panel is not the list of the layers. Some producers leave their layer out of it: Acrobat's PDFMaker does with the headers it writes. The layer
still works; a reader simply cannot switch it. Viewers differ where a document gives no order: pdf.js lists every layer, while the library's panel is empty, as the
file's is.

Many files lack the default configuration, though the specification requires one. The library then takes every layer as shown.

## Screen, paper, export

A layer may say how it is to be used: hidden on the screen and shown on paper, shown above a zoom, or for one language. These *usages* are only
statements. They change something where the configuration applies them, for one of three events: **view**, **print** and **export**. So the question is
always asked for an event:

```csharp
var onPaper = document.Layers.VisibilityFor(PdfLayerEvent.Print);
```

The configuration's states come first, and the usages it applies for the event change them. A usage that depends on the reader — a zoom,
a language, a person — is left alone unless the caller gives a
[`PdfLayerContext`](../reference/api/AdCodicem.Pdf.Layers.PdfLayerContext.md): the library does not guess.

Viewers are looser here than the specification. pdf.js hides a layer whose usage says so even where no configuration applies it, and never shows
on paper a layer the configuration has off, though its usage says to print it. The library follows the specification. On the real documents it is
tested with the two agree but for one, a LiveCycle form whose print-only layer is off in the configuration: the library shows it on paper,
pdf.js does not.

## Removing a layer, flattening it

Hiding is a state; removing is a change to the content. Both ways of ending a layer are one operation: its state is *fixed*, hidden for a removal, and as it shows for
a flattening. Each condition is then worked out again. A content whose condition is now always true loses the condition and stays; one whose condition is always false goes; one
that still depends on other layers waits on those alone.

Taking out a section of a page is more than cutting its bytes. A page is a sequence of instructions, and an instruction in a hidden section may set the font, the color or the
position that the visible text after it relies on. Viewers obey those and only skip the painting. So the library removes what paints and keeps what sets, and
where a text taken out moved the line forward, an equal displacement takes its place.

That needs a page that can be read with certainty. Where it cannot — a damaged stream, an image whose end is a guess — the library leaves the page and
keeps the layer, set in the state it was to have for good, and [reports it](../reference/annotation-and-layer-codes.md): a page half cut would be worse than a layer
too many.

## See also

- [Remove or flatten the layers of a document](../guides/layers.md)
- [Validation rules on layers](../reference/validation-rules.md#layers)
- [What a merge keeps](merge-fidelity.md) of each document's layers
