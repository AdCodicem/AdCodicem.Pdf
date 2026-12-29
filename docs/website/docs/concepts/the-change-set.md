---
title: The change set
sidebar_position: 5
description: Why objects read from a file refuse a change, where an edit goes instead, and what reads it.
---

# The change set

A document hands out what it reads from its file, and does not keep it: its cache lets an object go, and reads it again
when it is asked for next ([Lazy reading](lazy-reading.md)). An object changed in place would lose its change the moment
the cache let it go, without a word, and the reader and the validator would meanwhile read the caller's half-made edit as
the file's. So objects read from a file refuse a change, and an edit is recorded on the document instead, in its change
set ([ADR 59](/project/adr/the-change-set-and-read-only-objects)).

## Objects read from a file are read-only

Every dictionary and array a document hands out — an object, a stream's dictionary, the trailer — is read-only:
`IsReadOnly` is true, and `Set`, `Remove`, `Add`, `Insert`, `RemoveAt` and `Clear` throw `InvalidOperationException`,
whose message names the way to make the change. A dictionary or an array you build yourself is writable.

`Clone()` gives a writable copy of a read dictionary or array: its entries, with every dictionary and array it holds
directly copied in its turn, since they are part of the object. A reference stays a reference to the same object: the
copy changes this object, not what it refers to.

```csharp
using var document = new PdfReader().Open("report.pdf");

var catalog = document.Catalog!.Clone();
catalog.Set(PdfName.Get("PageMode"), PdfName.Get("UseOutlines"));
document.SetObject(((PdfReference)document.Trailer[PdfName.Root]!).Id, catalog);
```

## The change set

Five members record an edit:

| Member | What it records |
|---|---|
| `SetObject(id, value)` | A new value for the object `id` names |
| `AddObject(value)` | A new object, numbered after every number the file names — defined, or named by a trailer or by a reference, even one to an object the file lacks — or the change set holds; it gives the reference to it |
| `RemoveObject(id)` | The removal of the object `id` names: it reads as null |
| `SetInfo(info)` | The document information dictionary the trailer's `/Info` refers to |
| `RemoveInfo()` | The removal of the trailer's `/Info` |

Page edits ([Edit pages](../guides/edit-pages.md)) and marks put on pages
([Content on existing pages](content-on-existing-pages.md)) go in the change set as well.

From then on the document reads the change set's version of what it holds: `GetObject`, every reference read from the
document, `Trailer`, `Catalog` and `Info`. The change set keeps what it is given — not a copy — and nothing else, so its
memory follows the edits, not the document, and an edit survives whatever the cache lets go.

## What does not read it

- **The reader's reads of the file's structure.** A stream's data, its `/Length`, an object stream and its members, and
  whatever the reader resolves while it loads them — a `/Length` that leads to another reference, an indirect `/N`,
  `/First`, `/Filter` or `/DecodeParms`: the reader reads them from the file, whatever the change set says of them.
- **A rebuild of the index.** The first edit settles the index first, reading the file alone, as a validation does: no
  rebuild comes after it, so none takes an edited catalog for the file's.
- **A validation.** `PdfValidator.Validate` judges the document as its file holds it, and its report is the same before
  and after an edit. Every object it reads is one the reader read, read-only, so no edit and no cycle you build reaches
  it. To judge an edit, save the document and validate what was written.
- **The document's diagnostics.** `PdfDocument.Diagnostics` is the reader's record: `Add`, `Repair` and `Warn` throw on
  it. Collect your own diagnostics in a `PdfDiagnostics` you create.

The members and their exact rules are in the [object model](../reference/object-model.md#changing-a-document) and the
[API reference](../reference/api/AdCodicem.Pdf.Documents.PdfDocument.md).
