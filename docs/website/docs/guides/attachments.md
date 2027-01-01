---
title: Attach files
description: List and read the files a document carries at every level, attach a file to the document, a page or an annotation, replace or remove one, and keep a Factur-X invoice's XML associated.
---

# Attach files

`PdfDocument.Attachments` lists the files a document carries and edits them in place. Each edit waits in the document's
change set and is written by the next save, as a full rewrite or an incremental update, as a [page edit](edit-pages.md)
is.

A file is held at one of three levels, `PdfAttachmentLevel`:

- **`Document`** — the catalog's `/EmbeddedFiles` name tree, under a key, and the catalog's `/AF` for an *associated* file,
  such as a Factur-X invoice's XML;
- **`Page`** — a page's `/AF`, and the file of a `FileAttachment` annotation, the icon a reader shows on the page;
- **`Annotation`** — an annotation's `/AF`.

## List and read the files

The collection gives the files in the order of the document — the name tree's in its keys' order, then the catalog's
`/AF`, then page by page. `OpenRead` gives a file's bytes, decoded, and the caller disposes of the stream:

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("invoice.pdf");

foreach (var attachment in document.Attachments)
{
    Console.WriteLine($"{attachment.Level} {attachment.Key ?? attachment.FileName}: {attachment.MimeType}, {attachment.Size} bytes");

    if (attachment.HasContent)
    {
        using var bytes = attachment.OpenRead();
        using var copy = File.Create(Path.Combine("extracted", Path.GetFileName(attachment.FileName)));
        bytes.CopyTo(copy);
    }
}
```

A file's name comes from the document's author and can be a path: never write it where it points, as `Path.GetFileName`
above keeps it from doing. `Find` gives the file the name tree holds under a key:

```csharp
var xml = document.Attachments.Find("factur-x.xml");
```

A file stored as it is, or compressed with Flate alone — how writers store attached files —, is read a piece at a time and
never held whole; any other is decoded under the document's [reader limits](../reference/reader-limits.md). A fault in the
compressed data ends the stream where it stopped, and is reported in the document's
[diagnostics](../reference/diagnostics.md).

## Attach a file to the document

`Add` takes a `PdfAttachmentSpec`: the file's name, and a callback that opens its bytes. The callback is called by each
save that writes the file, and by a read of the attachment before one, never at `Add`; its stream is read forward once,
compressed as it is read, and disposed of; the document holds no copy of the bytes. Its size and MD5 checksum are counted on the way:

```csharp
document.Attachments.Add(new PdfAttachmentSpec("terms.pdf", () => File.OpenRead("terms.pdf"))
{
    MimeType = (PdfMediaType)"application/pdf",
    Description = "General terms of sale",
    CreationDate = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1)),
});
document.Save("invoice-with-terms.pdf");
```

The same, with a builder ([`PdfAttachmentSpecBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfAttachmentSpecBuilder.md)):

```csharp
document.Attachments.Add("terms.pdf", () => File.OpenRead("terms.pdf"), file => file
    .OfType((PdfMediaType)"application/pdf")
    .DescribedAs("General terms of sale")
    .CreatedOn(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(1))));
```

An incremental update holds what it writes until it ends, the file included, so that a failure leaves the output untouched:
past 4 MB, in a temporary file beside the target of `Save(path)`. Saved to a stream, it holds the revision in memory unless
`PdfSaveOptions.TemporaryDirectory` names a directory for that file.

A stream you hold already — an upload, a response body — can be given in place of the callback. The save reads it from
where it stood when given and leaves it open, for you to dispose of once the document's last save has ended, or once you
removed or replaced the file, which no later save writes:

```csharp
using var upload = formFile.OpenReadStream(); // an ASP.NET Core IFormFile
document.Attachments.Add(new PdfAttachmentSpec(Path.GetFileName(formFile.FileName), upload) { MimeType = (PdfMediaType)"application/pdf" });
document.Save("invoice-with-terms.pdf");
```

Each read — a save, or a read of the attachment before it — seeks back to where the stream stood. One that cannot seek is
read once, and a second read throws `InvalidOperationException`: a document saved more than once from such a stream takes
the callback.

The dates are yours: an attachment written without them has none, so that the same inputs write the same bytes. A file
already compressed — a ZIP archive, a JPEG image — is stored as it is with `Compress = false`.

The file takes its name as its key unless `Key` gives another. A key the document holds already is refused, unless
`Collision` is `PdfAttachmentCollision.Rename`, which takes the first free key of the form `name~2`, `name~3`; the file
keeps its name either way.

## Attach many files

Each `Add` costs what the document already holds, so a loop over hundreds of files costs the square of their number.
`AddRange` attaches them in one edit, all or none, and gives the attachments in the order of the files:

```csharp
document.Attachments.AddRange(Directory.EnumerateFiles("annexes").Order(StringComparer.Ordinal)
    .Select(path => new PdfAttachmentSpec(Path.GetFileName(path), () => File.OpenRead(path))));
document.Save("case-file.pdf");
```

## Associate an invoice's XML with the document

A Factur-X or ZUGFeRD invoice, and PDF/A-3, ask that the XML be an *associated file*: listed in the catalog's `/AF` with a
relationship. Setting `Relationship` does it:

```csharp
document.Attachments.Add(new PdfAttachmentSpec("factur-x.xml", () => File.OpenRead("factur-x.xml"))
{
    MimeType = (PdfMediaType)"text/xml",
    Relationship = PdfAssociatedFileRelationship.Alternative,
});
```

`PdfAssociatedFileRelationship` names the relationships ISO 32000-2 defines — `Source`, `Data`, `Alternative`,
`Supplement`, `EncryptedPayload`, `FormData`, `SchemaFile` for `/Schema`, `Unspecified` —, and `Create` makes any other
name a file may use. `/AF` and `/AFRelationship` are written in PDF 1.7 output too, as PDF/A-3 brought them there, without
raising the version.

## Attach a file to a PDF/A document

A document whose metadata claims PDF/A keeps its claim: an attachment the claim does not admit throws
`PdfConformanceException` before anything changes, its message naming the rule and what to set. PDF/A-3 and PDF/A-4 ask
every file for a media type and a relationship, as the invoice's XML above has; `application/octet-stream` serves where
the type is not known. PDF/A-2, and PDF/A-4 but at its levels e and f, admit only a file that is PDF/A itself, which you
vouch for, the library reading none of it:

```csharp
document.Attachments.Add(new PdfAttachmentSpec("annex.pdf", () => File.OpenRead("annex.pdf"))
{
    MimeType = (PdfMediaType)"application/pdf",
    Relationship = PdfAssociatedFileRelationship.Supplement,
    IsPdfA = true,
});
```

PDF/A-1 admits no file at all. A removal that would break the claim is refused alike: the last file of a PDF/A-4f
document, or the association of a file a PDF/A-3 document's name tree keeps, which no other association lists.
`IPdfAttachmentCollection`'s [reference](../reference/api/AdCodicem.Pdf.Documents.IPdfAttachmentCollection.md) gives
each rule.

## Attach a file to a page or an annotation

A page's or an annotation's file is always associated with it, its relationship `Unspecified` unless the specification
gives one:

```csharp
document.Attachments.Add((PdfPageIndex)2, new PdfAttachmentSpec("figures.xlsx", () => File.OpenRead("figures.xlsx"))
{
    Relationship = PdfAssociatedFileRelationship.Data,
});

document.Attachments.Add(annotationId, new PdfAttachmentSpec("note.txt", () => new MemoryStream(noteBytes)));
```

The annotation is named by its object, which a page's `/Annots` must list.

## Pin a file on a page

A file can also be pinned on a page, where a viewer shows it as an icon the reader opens: `Add` with an area makes a
`FileAttachment` annotation there, in the page's own `/Annots`, its `/Contents` the file's description, or its name:

```csharp
document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(500, 700, 520, 720),
    new PdfAttachmentSpec("figures.xlsx", () => File.OpenRead("figures.xlsx")) { Description = "The figures behind this table" });
```

The library draws the pin, a push pin unless you name another icon, as large as the area holds it and upright however the page is turned:

```csharp
using AdCodicem.Pdf.Annotations;

document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(500, 660, 520, 680),
    new PdfAttachmentSpec("figures.csv", () => File.OpenRead("figures.csv")), PdfAttachmentIcon.Paperclip);
```

A document that claims PDF/A takes a pin under the rules of any file it holds, where it has an output intent, which gives the drawing's gray its meaning;
without one, the pin is refused with `PdfConformanceException`. So is a pin on a document that claims PDF/A-4 at another level than F; associate the file
with the page there. In a tagged document the annotation has [its place in the logical structure](../concepts/annotations-in-tagged-documents.md), and a
PDF/UA claim holds where the document states its language and is not certified. On PDF/A-3 the annotation also names the file as associated with
it, so the file is listed at both levels; anywhere else a relationship given is written in its file specification alone. `Replace` gives the
annotation the new file's description, or its name, where it held the old one's.

## Replace or remove a file

`Replace` puts another file in an attachment's place — under its key, at its place in an `/AF` array, or as its
annotation's file — and keeps its key and, unless the specification gives another, its relationship. `Remove` takes it out
from where it is held; a `FileAttachment` annotation leaves its page with what answers it, [as any annotation does](remove-annotations.md#know-what-goes-with-them):

```csharp
var old = document.Attachments.Find("factur-x.xml")!;
document.Attachments.Replace(old, new PdfAttachmentSpec("factur-x.xml", () => File.OpenRead("corrected.xml"))
{
    MimeType = (PdfMediaType)"text/xml",
});

document.Attachments.Remove(document.Attachments.Find("draft.txt")!);
```

An attachment from an earlier listing is found again after other edits, by its level, its owner, its key and its file
specification; one that was removed or replaced is refused.

## What is not read

- An encrypted document's files wait for its key, which the library cannot use yet: listing them throws
  `PdfEncryptedException`.
- Related files (`/RF`, the resource forks of Mac OS) are read as absent, reported as `attachment.related-files-ignored`.
- A media type that is none, such as `text/xml; charset=utf-8` or `xml`, is read as absent, reported as
  `attachment.media-type-ignored`. The name the file writes stays in the embedded file's dictionary, under `/Subtype`.
- A key the embedded files' tree holds twice gives the file it names first, as a search through the tree finds it; the
  later one, and an entry the tree cannot give, are left out and reported as `attachment.tree-entries-ignored`. An edit of
  the tree writes them no more.

## Files in a copy or a merge

A copy of pages (`Pages.Extract`) and a merge carry the documents' files: a page's and an annotation's with their page, the
document-level ones into one tree and one `/AF`. A key two parts hold — two keys that read alike, whatever their encodings —
is renamed for the later part, `factur-x.xml~2`, the file keeping its name, and reported as `assembly.attachment-key-renamed`; more than one part with document-level associated
files is reported as `assembly.associated-files-combined`, since a consumer such as Factur-X expects one
([Assembly report codes](../reference/assembly-report-codes.md)).
