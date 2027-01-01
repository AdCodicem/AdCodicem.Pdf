---
title: Edit pages
description: Turn, remove, reorder and insert pages of a document — blank or from another document —, read their labels, save the edits as a full rewrite or an incremental update, extract pages into a new document, and read what each took with it.
---

# Edit pages

`PdfDocument.Pages` edits a document's pages in place. Each edit waits in the document's change set and is written by the
next save, as a full rewrite or an incremental update; nothing in the file changes before. [Pages](../concepts/pages.md)
explains what a page inherits and why some trees cannot be edited in place; [Assembly report codes](../reference/assembly-report-codes.md)
lists what a save reports of the edits.

A page is named by its index, a `PdfPageIndex` counted from 0: a cast makes one from an `int`, `(PdfPageIndex)3`, and refuses
a negative number; `page.Index` gives a page's, and converts to an `int` where one is expected.

## Turn a page

`Rotate` turns a page by a `PdfPageRotation`: a quarter turn clockwise, `Clockwise90`, a half turn, three quarters, or any
multiple of 90 degrees through `PdfPageRotation.Create`, counterclockwise when negative. The page gets a `/Rotate` of its
own, so that a rotation it inherited is never changed for its siblings:

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("scan.pdf");
document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
document.Pages.Rotate((PdfPageIndex)3, PdfPageRotation.Create(-90));
document.Save("scan-turned.pdf");
```

## Remove pages

`RemoveAt` takes the indexes of the pages to remove, each counted before any is removed:

```csharp
document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)4, (PdfPageIndex)5);
```

Every reference to a page removed is dropped by its owner: a link on a page that stays, an outline item's destination
(the item keeps its title and its children), a named destination, the open action, the content of structure elements, a
field's widgets — and the field, once none is left —, an article's beads. Each drop is an entry of the save's report:

```csharp
var result = document.Save("trimmed.pdf");

foreach (var entry in result.Report.Entries)
{
    Console.WriteLine($"{entry.Code}: {entry.Message} (page {(int?)entry.PageIndex + 1})");
}
```

## Reorder pages

`Move` takes a page's index and the index it has once moved:

```csharp
document.Pages.Move((PdfPageIndex)(document.Pages.Count - 1), (PdfPageIndex)0);   // the last page first
```

A page that lands under another node of the tree takes what it inherited as entries of its own, so that it keeps its
boxes, its rotation and its resources.

## Insert a blank page

`InsertBlank` puts a page with no content at an index, from 0 to `Count`; `AddBlank` puts it last:

```csharp
document.Pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
document.Pages.AddBlank(new PdfRectangle(0, 0, 595.28, 841.89));   // A4
```

## Insert an image

`InsertImage` puts the page made of an image file at an index: [Make pages of images](images-to-pdf.md) says which files it
takes and how to size the page.

## Insert pages of another document

`Insert` puts pages of another document at an index, from 0 to `Count`. `PdfAssemblyPartOptions` names which pages — all by
default — and the title their outline goes under:

```csharp
using var document = new PdfReader().Open("contract.pdf");
using var annex = new PdfReader().Open("annex.pdf");

document.Pages.Insert((PdfPageIndex)3, annex, new PdfAssemblyPartOptions
{
    Pages = [0..2],
    Title = "Annex",
});

var result = document.Save("contract-with-annex.pdf");
```

Keep the other document open, and its file as it is, for as long as the document is used: the insertion copies no
content, and every save reads the pages' streams from it.

The insertion is a merge of two parts, the document kept in place ([Assemble documents](assemble-documents.md)): the pages
are copied with everything they lead to, what they share written once, and they bring their outline, named destinations,
attachments, layers, form fields and logical structure, a name that collides renamed. The document's own objects, fields
and structure elements keep their numbers, so that an incremental update writes the pages, what they bring and what they
changed, and leaves the document's signatures as they are. `PdfPageInsertOptions` sets the policies, as an assembler's
options do — what a field whose name collides becomes, where the pages' structure goes, which labels the pages show, what
becomes of signed and certified pages:

```csharp
document.Pages.Insert((PdfPageIndex)document.Pages.Count, annex, options: new PdfPageInsertOptions
{
    FieldCollisions = PdfFieldCollisionPolicy.Nest,   // the annex's fields under a field of their own
    PageLabels = PdfPageLabelPlan.Continuous,         // one decimal run over every page
});
```

With builders, one titles the annex and the other,
[`PdfPageInsertOptionsBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfPageInsertOptionsBuilder.md), sets the same
policies:

```csharp
document.Pages.Insert(
    (PdfPageIndex)document.Pages.Count,
    annex,
    part => part.Titled("Annex"),
    insertion => insertion.NestFields().NumberContinuously());
```

To set the policies alone, name the argument: `options: insertion => insertion.NestFields()`.

An insertion that takes some of the other document's pages leaves behind the fonts, images and other resources those
pages do not use; `insertion => insertion.KeepUnusedResources()` brings them all.

Each policy and its default are in [`PdfPageInsertOptions`](../reference/api/AdCodicem.Pdf.Documents.PdfPageInsertOptions.md).
What the pages brought, and what a policy renamed or left out, is in `result.Report`
([Assembly report codes](../reference/assembly-report-codes.md)).

## What a save writes of the tree

A full rewrite after a page was moved, removed or added writes a fresh balanced page tree, each page carrying the boxes,
rotation and resources it inherited; an incremental update writes only the nodes and pages the edits changed. A rotation
alone leaves the tree as it is.

## Read the page labels

A page's label is the number a viewer shows for it — `iv`, `A-3`, `Cover` — as the document's `/PageLabels` tree gives it.
`Labels` reads the ranges once, and `GetLabel` gives a page's:

```csharp
var labels = document.Pages.Labels;

for (var index = 0; index < document.Pages.Count; index++)
{
    Console.WriteLine($"page {index + 1}: {labels.GetLabel((PdfPageIndex)index)}");
}
```

A document without a tree labels its pages `1`, `2`, `3`, and `Ranges` is empty. A page before the tree's first range has an
empty label, as viewers show it.

Every edit keeps each page's label with it: a page removed takes its label away, a page moved keeps its own, and a blank page
inserted continues the label of the page before it, or has none when it comes first. The save writes the fewest ranges that
give those labels. A document without labels is given none, and a tree that labels no page left is removed. What the
reader does with a tree that is not what ISO 32000 describes is in [the property's reference](../reference/api/AdCodicem.Pdf.Documents.IPdfPageCollection.md#AdCodicem_Pdf_Documents_IPdfPageCollection_Labels),
and the bound on a label's length is `MaxPageLabelLength` ([Reader limits](../reference/reader-limits.md)).

## Keep the file's signatures

On a signed document, save the edits as an incremental update, which leaves the signed revisions as they are:

```csharp
document.Save("edited.pdf", new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
```

A page edit is a change no certification allows: the save of a certified document throws
`PdfSignatureInvalidationException`, unless `Signatures` is `PdfSignaturePolicy.AllowInvalidatingSignatures`, and the certification is then reported
void. [Save a document](save-a-document.md) says more of signed documents.

## Extract pages into a new document

`Extract` writes the pages named, in that order, into a new document, and leaves the document as it is — its pending
edits are what is copied. A document with [stamps](stamps-and-watermarks.md) is refused: save it, and extract from the file saved.

```csharp
using var output = File.Create("chapter-2.pdf");
var result = document.Pages.Extract(output, [(PdfPageIndex)4, (PdfPageIndex)5, (PdfPageIndex)6]);
```

Each page keeps what it inherited, and everything it leads to — content, fonts, images — is copied with its streams as
they are encoded; a resource two pages share in equal copies is written once. Each page keeps its label, and the new
document is given labels only where the document had some. The new document carries the pages, their labels, the
document information and the metadata, with the layers, output intents, viewer preferences and articles of the catalog —
an article keeps the beads on the pages extracted —, the attachments, the logical structure — pruned of the elements
whose content lies on pages not extracted —, its name trees — the document's scripts among them, carried as written,
never run, and reported —, the interactive form — the fields with a widget on a page extracted and those with no widget
at all —, and what leads to the pages: the outline items, named destinations and links whose page it copied, each
opening that page in the new document, and the open action. An item that led to a page not extracted stays, without a
destination, only while an item below it stays; a link to such a page goes. A PDF/A or PDF/UA claim the copy no longer
meets is taken out of the metadata, and a key of the catalog no merge carries yet is left out. Everything left out, each
widget and field among it, is named in `result.Report` ([Assembly report codes](../reference/assembly-report-codes.md)).

Producers often give every page of a document one list of resources, so that a page would bring the fonts and images of
all the others. `Extract` leaves behind those the content of the pages extracted does not name; what a page shows does not
change, and the report does not list what was left. Content that cannot be decoded keeps every resource, which the report says. To keep them all, for a caller who will
add content that uses them:

```csharp
var result = document.Pages.Extract(output, [(PdfPageIndex)4], save => save.KeepUnusedResources());
```

Pages extracted from a signed document are new bytes, which no signature covers: each signature field is carried without
its signature, and named in the report. A certified document's pages are not extracted unless `Signatures` is
`PdfSignaturePolicy.AllowInvalidatingSignatures`, which carries them the same way and reports the certification void:

```csharp
var result = document.Pages.Extract(output, [(PdfPageIndex)0], save => save.AllowInvalidatingSignatures());
```

[Assembly report codes](../reference/assembly-report-codes.md) lists what each entry of the report means.

## When a tree cannot be edited in place

A tree that lists a page or a node twice, holds a kid that is no page, or writes a page inside its node's array cannot be
changed in place: `RemoveAt`, `Move`, `InsertBlank` and `Insert` throw `InvalidOperationException`. Repair the document first
([Repair a document](repairing-a-document.md)): the repair derives the tree again.
