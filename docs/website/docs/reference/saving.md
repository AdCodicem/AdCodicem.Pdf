---
title: Saving
description: What PdfDocument.Save writes — the full rewrite, its cross-reference section and object streams, its options and result, what it keeps, drops and reports, and what it refuses.
---

# Saving

`PdfDocument.Save`, `PdfDocument.SaveAsync` and the types they take and return, in `AdCodicem.Pdf.Documents`. How to save a document, and what
to do with the result, is in [Save a document](../guides/save-a-document.md).

## `Save`

| Member | Writes |
|---|---|
| `Save(Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)` | The document into `output`, forward only, from its position, through the stream's synchronous `Write`, 64 KB at a time; the stream is the caller's, left open |
| `Save(string path, …)`, the same parameters | The document into a temporary file beside `path`, moved over `path` once written whole: a failed or canceled save deletes it and leaves `path` as it was. A `path` naming the file the document reads is refused, `ArgumentException` |
| `SaveAsync(Stream output, …)`, `SaveAsync(string path, …)` | What `Save` writes, returned as a `ValueTask<PdfSaveResult>`, the stream given its bytes through `WriteAsync` alone, never `Write`; the file opened for asynchronous writes. The arguments, a disposed document, a path naming the file the document reads and a save started while another operation runs on the document are refused at the call |

Each returns a `PdfSaveResult`. The progress and the token follow
[the library's convention](../concepts/cancellation-and-progress.md): the token is checked before each object written and
each megabyte of a stream's data past the first; the stages reported are `Rebuilding` when the save settles a damaged
index first, `Writing`, one unit an object, and within it `Copying` for each stream whose data runs past a megabyte, one
unit a byte. A canceled save throws `OperationCanceledException` and leaves the document as it was. A save reads the document as it writes it, and leaves it open and as it was. Since M03
the only mode is the full rewrite; the incremental update arrives with slice 6.

## `PdfSaveOptions`

An immutable record; `PdfSaveOptions.Default` is `new()`.

| Property | Default | Meaning |
|---|---|---|
| `Mode` | `FullRewrite` | How the file is written; a value `PdfSaveMode` does not define is refused, `ArgumentOutOfRangeException` |
| `Version` | null | The version of PDF to write, `PdfOutputVersion.Pdf17` or `Pdf20`; null writes the version the document declares. The version written is the later of it and the minimum the document needs, as [PDF versions](pdf-versions.md) lists; a value `PdfOutputVersion` does not define is refused, `ArgumentOutOfRangeException` |
| `CrossReference` | `Auto` | Which cross-reference section locates the objects: `Table`, `Stream`, or `Auto` — the kind of the document's newest section, a table for a document claiming PDF/A-1. A value `PdfCrossReferenceFormat` does not define is refused, `ArgumentOutOfRangeException` |
| `ObjectStreams` | `Auto` | Whether objects are gathered into object streams: `Never`, `Generate`, or `Auto` — when a cross-reference stream is written and the document does not claim PDF/A-1. `Generate` makes `CrossReference = Auto` write a stream, and is refused with `Table`, `ArgumentException`. A value `PdfObjectStreamMode` does not define is refused, `ArgumentOutOfRangeException` |
| `DocumentId` | null | The `/ID` to write. Null keeps the input's permanent identifier, its first element, and computes the second from the bytes written |
| `AllowInvalidatingSignatures` | false | Whether a full rewrite of a signed document proceeds, reporting each signature it breaks, rather than throwing ([ADR 60](/project/adr/a-signed-documents-full-rewrite-is-refused-unless-the-caller-insists)) |

`PdfDocumentId` is an immutable pair of byte strings, `Permanent` and `Changing`, each 1 to 255 bytes, copied when it is
built and equal by value.

## `PdfSaveResult`

| Property | Value |
|---|---|
| `BytesWritten` | The bytes written to the output |
| `Version` | The version the header names, such as `1.7` |
| `Mode` | The mode the file was written in |
| `ObjectsWritten` | The objects the file holds, its free entry aside: its object streams and cross-reference stream included |
| `Diagnostics` | What the save changed as it wrote, under the [codes a save reports](diagnostics.md#codes-a-save-reports); the document's own diagnostics are not repeated there |

## What a full rewrite writes

- Every object reachable from the trailer's `/Root` and `/Info`, renumbered from 1 in the order they are met, each
  written as it was read — a value the file wrote the long way, a real or a string's escapes, written the way the
  serializer writes it, which reads back the same. A stream is copied as it is encoded, under the length the reader took
  for it: the true one, where the file's `/Length` lied. An object one of the reader's limits cut is written as the
  reader read it, reported in the document's own diagnostics, not the result's
  ([#628](https://github.com/AdCodicem/AdCodicem.Pdf/issues/628)).
- The change set ([ADR 59](/project/adr/the-change-set-and-read-only-objects)) applied: an object
  `SetObject` or `AddObject` recorded is written in place of the file's, wherever a reference reaches it, and the
  information dictionary `SetInfo` gave as `/Info`; an object `RemoveObject` removed is an object the document does not
  hold. The change set is kept: a second save writes it again.
- A classic cross-reference table and a trailer with `/Root`, `/Info`, `/Size` and `/ID`; or a cross-reference stream,
  compressed with Flate, its `/W` as narrow as its largest offset, object number and index need, whose dictionary carries
  the same entries. A hybrid file — a table naming a stream through `/XRefStm` — is never written.
- With object streams, every object but a stream and a signature dictionary — typed `/Sig` or `/DocTimeStamp`, or giving
  a `/ByteRange` — goes into one, compressed with Flate, at most 100 objects and 64 KB decoded to a stream; an object
  larger than that stands on its own. A stream's `/Length` is written direct, never in an object stream.
- `CrossReference = Auto` follows the newest section the reader read: a table after a table, a stream after a stream or
  a hybrid file; after an index the reader rebuilt, a stream when the rebuild found a cross-reference stream or an object
  stream, a table otherwise. A document whose XMP metadata claims PDF/A-1 (`pdfaid:part` 1), whose part admits neither
  cross-reference streams nor object streams, gets a table and no object stream; written with either as the options ask,
  its claim is reported lost, `write.conformance-lost`.
- The header's version is the later of the one asked — `Version`, or the version the document declares, 1.7 when its header
  names none — and the minimum the document needs, a raise reported, `write.version-raised`, as
  [PDF versions](pdf-versions.md) says. A declared version ISO 32000 does not define is read as the nearest one,
  `write.version-unknown`. A catalog `/Version` naming another version than the header's — a lower one, or one ISO 32000
  does not define — is removed, `write.catalog-version-dropped`. The catalog's `/Extensions` is written as read. A cross-reference stream or an object stream raises it to 1.5 at least.
- The metadata, as [PDF versions](pdf-versions.md#metadata) lists it: in 2.0 output, the entries of `/Info` with an XMP
  equivalent but the two dates carried into the catalog's XMP packet — a new one, uncompressed, when the document has
  none — and removed from `/Info`, `write.metadata-moved-to-xmp`, an `/Info` left with nothing not written; in 1.7 output,
  when the change set touches `/Info` or the metadata stream, the other form brought in step,
  `write.metadata-synchronized`. A value XMP holds otherwise wins, `write.metadata-conflict`; a packet that does not parse
  leaves `/Info` whole, `write.metadata-not-moved`; a PDF/A-1, 2 or 3 claim written in 2.0 is lost,
  `write.conformance-lost`.
- The `/ID`, as [`PdfDocumentId`](api/AdCodicem.Pdf.Documents.PdfDocumentId.md) says: the input's permanent element
  kept, the changing one computed from the bytes written, unless `DocumentId` gives both. The same document saved twice
  writes the same bytes, and a save of what a save wrote writes them again — but for a file that holds a stream as a
  direct value, whose rewrite numbers the stream's references at another turn.

## What it drops, and reports

| Dropped | Code |
|---|---|
| Objects nothing written refers to — reachable from neither `/Root` nor `/Info` —, counted as [its reference](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCodes.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCodes_WriteUnreferencedDropped) says | `write.unreferenced-dropped` |
| A reference to an object the document does not hold — the file does not define it, or the change set removed it or holds it under another generation —, or one built with no source, which reads as null: the dictionary entry that holds it is left out, an array's element or an object's value written `null` | `write.dangling-reference` |
| A linearized file's linearization: the file written is not linearized | `write.linearization-dropped` |
| Each signature, when `AllowInvalidatingSignatures` lets the rewrite break them | `write.signature-invalidated` |
| A PDF/A-1 claim, when the options ask for a cross-reference stream, object streams with it or not | `write.conformance-lost` |

A stream an invalid file holds directly, inside an array or a dictionary, is written as an object of its own, right after
the object that holds it, and referred to where it stood ([#613](https://github.com/AdCodicem/AdCodicem.Pdf/issues/613));
so is a catalog or an information dictionary the trailer holds directly, dictionary or stream. A trailer `/Info` that is
neither a reference nor a dictionary — an integer a cut trailer left — names no information dictionary, and is not
written.

## What it refuses

| Exception | When |
|---|---|
| `PdfEncryptedException` | The document is encrypted: saving it needs the file key, which the library cannot use yet |
| `PdfSignatureInvalidationException` | The document holds a signature — a signature field, or a `/Perms` entry, whose value gives a `/ByteRange` of four integers; a placeholder giving none signs nothing —, read in the file whatever the change set holds, and `AllowInvalidatingSignatures` is not set. Nothing is written |
| `PdfWriteException` | The document has no catalog — `Catalog` is null: its trailer's `/Root` names none, an object it does not hold, or one that is no dictionary, as a file cut before its catalog has it —, since a file written without one opens in no reader; or an object holds a value no PDF file holds, as its [reference](api/AdCodicem.Pdf.Diagnostics.PdfWriteException.md) lists them — a reference read from another document, stream data of the caller's whose bytes and length disagree —, or starts past the ten digits of a classic table's offsets, which a cross-reference stream does not have |
| `PdfLimitExceededException` | A guard of the reader's limits was reached while the save read the document, which was opened with `ThrowOnLimit`; or, whatever it was opened with, the save decoded again the object streams the reader let go past `MaxObjectStreamDecodePasses`, past which an object reads as null, which the file written cannot hold in its place (`limit.object-stream-decodes`) |
| `IOException` | The source ended before a stream's data: the file changed after the document was opened |
| `ArgumentException` | `Save(string)`'s path is empty, or names the file the document reads; or the options ask for object streams with a classic table. Nothing is written |
| `ObjectDisposedException` | The document is disposed of |
| `InvalidOperationException` | Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started before the task of a `SaveAsync` completed, or from a callback — a progress reporter, the output stream, the caller's source —, and is refused at the call, before a file is made |
| `OperationCanceledException` | The token was canceled |

An exception thrown once writing began, a cancellation included, leaves the output unfinished: a stream given to `Save`
holds a partial file, to be discarded; a save to a path leaves the target as it was.

While a save runs — until `Save` returns, or the task `SaveAsync` returned completes —, the document does not change:
`SetObject`, `AddObject`, `RemoveObject` and `SetInfo` throw `InvalidOperationException`, and the save writes what the
change set held when it began. An object given to `SetObject` is kept as given, though: changed meanwhile, it is written
as it stands when its turn comes. The four throw as well while a validation runs, and from inside a read of the document.
