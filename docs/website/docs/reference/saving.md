---
title: Saving
description: What PdfDocument.Save writes — the full rewrite, its cross-reference section and object streams, the incremental update, its options and result, what it keeps, drops and reports, and what it refuses.
---

# Saving

`PdfDocument.Save`, `PdfDocument.SaveAsync` and the types they take and return, in `AdCodicem.Pdf.Documents`. How to save a document, and what
to do with the result, is in [Save a document](../guides/save-a-document.md).

## `Save`

| Member | Writes |
|---|---|
| `Save(Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)` | The document into `output`, forward only, from its position, through the stream's synchronous `Write`: a full rewrite in writes of up to 64 KB, an incremental update the file's bytes a megabyte at a time, then its revision whole, what a temporary file holds of it 64 KB at a time; the stream is the caller's, left open |
| `Save(string path, …)`, the same parameters | The document into a temporary file beside `path`, moved over `path` once written whole: a failed or canceled save deletes it and leaves `path` as it was. A `path` naming the file the document reads, or a pipe, a device or a descriptor such as `/dev/stdout`, is refused, `ArgumentException`: open it, and save to the stream |
| `SaveAsync(Stream output, …)`, `SaveAsync(string path, …)` | What `Save` writes, returned as a `ValueTask<PdfSaveResult>`, the stream given its bytes through `WriteAsync` alone, never `Write`; the file opened for asynchronous writes. The arguments, a disposed document, a path naming the file the document reads and a save started while another operation runs on the document are refused at the call |

Each returns a `PdfSaveResult`. The progress and the token follow
[the library's convention](../concepts/cancellation-and-progress.md): the token is checked before each object written and
each megabyte of a stream's data past the first; the stages reported are `Rebuilding` when the save settles a damaged
index first; for an incremental update with edits, the write guard's `Enumerating` while it reads the history and the
signatures not yet kept — settling a damaged index there, under `Rebuilding`;
then `Writing`, one unit an object, and within it `Copying` for each stream whose data runs past a megabyte, one unit a
byte; an incremental update then reports, for a signed document, the guard's judgment of the revision built —
`Indexing` as it reads the file with the revision, `Rebuilding` where that file's index must be rebuilt, and `Enumerating`
and `Comparing` as it classifies each signature's changes before the update and after it —, and the copy of the file as `Copying`,
one unit a byte, checking the token before each megabyte. A canceled save throws `OperationCanceledException` and leaves the document as it was. A save reads
the document as it writes it, and leaves it open and as it was. `Mode` chooses a full rewrite or an
[incremental update](#what-an-incremental-update-writes).

## `PdfSaveOptions`

An immutable record; `PdfSaveOptions.Default` is `new()`.

| Property | Default | Meaning |
|---|---|---|
| `Mode` | `FullRewrite` | How the file is written: `FullRewrite`, or `Incremental`, the file copied and the change set appended. A value `PdfSaveMode` does not define is refused, `ArgumentOutOfRangeException` |
| `Version` | null | The version of PDF to write, `PdfOutputVersion.Pdf17` or `Pdf20`; null writes the version the document declares. The version written is the later of it and the minimum the document needs, as [PDF versions](pdf-versions.md) lists — an update raises it through the catalog's `/Version`; a value `PdfOutputVersion` does not define is refused, `ArgumentOutOfRangeException` |
| `CrossReference` | `Auto` | Which cross-reference section locates the objects: `Table`, `Stream`, or `Auto` — the kind of the document's newest section, a table for a document claiming PDF/A-1. An update writes the kind of the file's newest section, and refuses the other, `ArgumentException`. A value `PdfCrossReferenceFormat` does not define is refused, `ArgumentOutOfRangeException` |
| `ObjectStreams` | `Auto` | Whether objects are gathered into object streams: `Never`, `Generate`, or `Auto` — when a cross-reference stream is written and the document does not claim PDF/A-1. `Generate` makes `CrossReference = Auto` write a stream, and is refused with `Table` and with an update, which writes no object stream, `ArgumentException`. A value `PdfObjectStreamMode` does not define is refused, `ArgumentOutOfRangeException` |
| `DocumentId` | null | The `/ID` to write. Null keeps the input's permanent identifier, its first element, and computes the second from the bytes written |
| `Signatures` | `ProtectSignatures` | What becomes of a signed document, whatever the change ([`PdfSignaturePolicy`](api/AdCodicem.Pdf.Documents.PdfSignaturePolicy.md)). `ProtectSignatures` refuses what breaks a signature — a full rewrite, or an update whose changes a signature's permissions forbid —, and writes after the signatures what they allow; `AllowInvalidatingSignatures` writes all the same, reporting each signature it breaks; `RefuseSignedDocuments` refuses any change of a signed document ([ADR 60](/project/adr/a-signed-documents-full-rewrite-is-refused-unless-the-caller-insists)) |
| `PruneResources` | true | Whether pages copied into a new document — by `Extract`, or by an assembly's part that takes some of its document's pages — leave behind the fonts, images and other resources their content does not name. Finding them decodes the pages' content, up to `MaxDecodedStreamLength` a stream, which a copy with it false never does. A save ignores it ([Extract pages](../guides/edit-pages.md#extract-pages-into-a-new-document)) |
| `IncrementalMemoryLimit` | 4 MB | How many bytes of an update's revision memory holds; past it, the rest goes to a temporary file in `TemporaryDirectory`, deleted once the save ends. Null holds the whole revision in memory; a negative value is refused, `ArgumentOutOfRangeException` |
| `TemporaryDirectory` | null | Where an update makes the temporary file that holds its revision past `IncrementalMemoryLimit`: null makes it beside the target of `Save(string)`, and none for `Save(Stream)`, whose update then holds its revision in memory. `Save(string)` writes its own output beside the target whatever this names. A file that cannot be made or written there fails the save, the output untouched; outside Windows it is readable by its owner alone and unlinked as soon as it is open. An empty name is refused, `ArgumentException` |

`PdfDocumentId` is an immutable pair of byte strings, `Permanent` and `Changing`, each 1 to 255 bytes, copied when it is
built and equal by value.

## `PdfSaveResult`

| Property | Value |
|---|---|
| `BytesWritten` | The bytes written to the output: for an update, the file's and its revision's |
| `Version` | The version the file written declares, such as `1.7`: the header's; for an update, the version the file read declares as ISO 32000 defines one — a 1.8 read as 1.7, none as 1.7 —, or the catalog `/Version` it raised it to |
| `Mode` | The mode the file was written in |
| `ObjectsWritten` | The objects the file holds, its free entry aside: its object streams and cross-reference stream included; for an update, the objects its revision holds |
| `Diagnostics` | What the save changed as it wrote, under the [codes a save reports](diagnostics.md#codes-a-save-reports); the document's own diagnostics are not repeated there |
| `Report` | What the page edits it wrote did beyond what was asked of them — a reference to a page removed dropped by its owner —, under the [operation codes](assembly-report-codes.md), and what the content of the pages marked left open, under the [stamp codes](stamp-report-codes.md), what the removal of layers did or could not do, under the [layer codes](annotation-and-layer-codes.md), and what the change makes of a signed document, of usage rights and of an XFA form; empty when there were none |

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
  larger than that stands on its own. A stream's `/Length` is written outside any object stream: direct, or, for a stream
  compressed as it is written, as an object of its own.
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

## What an incremental update writes

- The file the document was read from, byte for byte — a line feed after it when it does not end on a line end —, then a
  revision: each object the change set changed under its own number and generation, each one `AddObject` added under the
  number it gave, each one `RemoveObject` removed as a free entry whose generation is one above the later of the one
  named and the one the file gives the object in use, 65,535 at most, in a free list object 0 heads. Nothing is renumbered; a reference built with no source, which reads as null, is left out of the dictionary that
  holds it and written `null` elsewhere, `write.dangling-reference`. A stream an object holds directly becomes an object
  of its own, numbered above every number the file names, as `AddObject` numbers one. No
  object is gathered into an object stream.
- A cross-reference section of the kind the file's newest is: a classic table after a table or a hybrid file — without
  `/XRefStm` —, a stream after a stream. Its trailer repeats the previous one's entries, but for `/Prev`, `/XRefStm` and a
  stream's own — a stream an invalid file holds directly in its trailer written as an object of its own, as a full
  rewrite writes it —; `/Prev` names the newest section where the reader read it; `/Size` is one above the highest number any
  section defines or the change set holds, whatever the trailer claimed — the numbers below a new object that a dangling
  reference took stay undefined —; `/ID` keeps the permanent identifier, and
  computes the changing one from the previous one and the bytes appended, unless `DocumentId` gives both. Offsets count
  in the file's own frame: from its header, where bytes come before it.
- A file whose index the reader rebuilt — a damaged one — has no section the revision could name: its section lists every
  object the index holds, where the reader found it, and names no `/Prev`, so that the file written opens without the
  repair the input needed. A viewer that found a stream's data by repairing the file then goes by its `/Length` again: each
  stream whose `/Length` the reader corrected, but a cross-reference stream, which the new section replaces — `stream.length-invalid`, `stream.truncated` — is therefore written again in
  the revision, under its own number and generation, with the length its data has and its data as the file encodes it. They
  count in `ObjectsWritten`, and the revision grows by their data, all of the file's where every length is wrong: saving a large damaged file to a
  stream, name a `TemporaryDirectory`, or that growth is held in memory. A stream
  whose `/Length` one of the reader's limits hid, whose data passes 2 GB, or whose `/Length` runs past
  another object before any `endstream` or `endobj`, is left where it is. A rebuilt index that places an object before the
  header is refused, `PdfWriteException`, unless the revision writes that object again.
- Nothing the file holds moves, so its signatures still cover the bytes they signed, and each then covers its own
  revision, not the whole file. The revision the update builds is judged first, the
  file it leaves classified as [`ClassifyChanges`](api/AdCodicem.Pdf.Documents.PdfDocument.md) classifies it: a permission
  of a certification's DocMDP or of a field lock broken there, and not before the update, refuses it,
  `PdfSignatureInvalidationException`, unless `Signatures` is `AllowInvalidatingSignatures`; under `RefuseSignedDocuments`, any revision of a signed document is refused. An empty change set that writes the file
  as it is is never refused; one that raises the version writes a revision, judged as any other. What is written after
  signatures is reported, under the [codes of a changed document](stamp-report-codes.md#codes-of-a-signed-document-an-extended-form-or-an-xfa-form).
- An empty change set writes the file as it is, reporting a declared version ISO 32000 does not define, or
  none declared, `write.version-unknown`, whether `Version` is null or names the version it is read as. A version later than the one the file declares — asked by `Version`, or
  needed by what the change set holds — is raised through the catalog's `/Version`, the catalog written in the revision
  (the change set's, where the caller changed it), `write.version-raised`; a trailer naming no catalog object to carry
  it refuses the update, `PdfWriteException`.
- The revision is built whole before a byte is written: a refusal leaves the output as it was. One past what an array
  holds, about 2 GB of stream data, is refused, `PdfWriteException`: save in full, which writes forward. It is then given to the
  output after the file's bytes, copied a megabyte at a time.

## What it drops, and reports

| Dropped | Code |
|---|---|
| Objects nothing written refers to — reachable from neither `/Root` nor `/Info` —, counted as [its reference](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteUnreferencedDropped) says | `write.unreferenced-dropped` |
| A reference to an object the document does not hold — the file does not define it, or the change set removed it or holds it under another generation —, or one built with no source, which reads as null: the dictionary entry that holds it is left out, an array's element or an object's value written as a reference to an object whose value is `null`, one for each object named, as [its reference](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteDanglingReference) says | `write.dangling-reference` |
| A linearized file's linearization: the file written is not linearized | `write.linearization-dropped` |
| Each signature, when `PdfSignaturePolicy.AllowInvalidatingSignatures` lets the rewrite break them; each signature and permission an update breaks | `write.signature-invalidated` |
| A PDF/A-1 claim, when the options ask for a cross-reference stream, object streams with it or not | `write.conformance-lost` |
| The pages, where the catalog's `/Pages` names no page tree: a save writes what the reader reads, and does not repair, nor does a conservative repair; one in `PdfRepairMode.Rebuild` ([`IPdfRepairer`](api/AdCodicem.Pdf.Repair.IPdfRepairer.md)) gathers the pages a file holds under a new root | `write.pages-lost` |

A stream an invalid file holds directly, inside an array or a dictionary, is written as an object of its own, right after
the object that holds it, and referred to where it stood ([#613](https://github.com/AdCodicem/AdCodicem.Pdf/issues/613));
so is a catalog or an information dictionary the trailer holds directly, dictionary or stream. A trailer `/Info` that is
neither a reference nor a dictionary — an integer a cut trailer left — names no information dictionary, and is not
written.

## What it refuses

| Exception | When |
|---|---|
| `PdfEncryptedException` | The document is encrypted: saving it needs the file key, which the library cannot use yet |
| `PdfSignatureInvalidationException` | A full rewrite, and the document holds a signature — a signature field, or a `/Perms` entry, whose value gives a `/ByteRange` of pairs of integers, two pairs or more; a placeholder giving none signs nothing —, read in the file whatever the change set holds; or an update whose change set breaks a signature's DocMDP permission or field lock. `Signatures` is not `AllowInvalidatingSignatures`. Or a change of a signed document, where it is `RefuseSignedDocuments`. Nothing is written. `FieldName` and `Permission` name the signature's field and the permission an update breaks; both are null for a full rewrite, and for a document the policy refuses |
| `PdfWriteException` | The document has no catalog — `Catalog` is null: its trailer's `/Root` names none, an object it does not hold, or one that is no dictionary, as a file cut before its catalog has it —, since a file written without one opens in no reader; or an object holds a value no PDF file holds, as its [reference](api/AdCodicem.Pdf.Diagnostics.PdfWriteException.md) lists them — a reference read from another document, stream data of the caller's whose bytes and length disagree —, or starts past the ten digits of a classic table's offsets, which a cross-reference stream does not have; or, for an update, as [What an incremental update writes](#what-an-incremental-update-writes) says |
| `PdfLimitExceededException` | A guard of the reader's limits was reached while the save read the document, which was opened with `ThrowOnLimit`; or, whatever it was opened with, the save decoded again the object streams the reader let go past `MaxObjectStreamDecodePasses`, past which an object reads as null, which the file written cannot hold in its place (`limit.object-stream-decodes`) |
| `IOException` | The source ended before a stream's data, or, for an update, before its length: the file changed after the document was opened |
| `ArgumentException` | `Save(string)`'s path is empty, or names the file the document reads — spelled alike, or by case alone where the file system resolves both spellings to it; a link is not seen —, or a pipe, a device or a descriptor; or the options ask for object streams with a classic table or an update, or an update for the kind of section it does not write. Nothing is written |
| `ObjectDisposedException` | The document is disposed of; or the change set holds a stream taken from another document, whose data is copied from that document's source, and that document is disposed of. Importing from another document is [M06](/project/roadmap)'s |
| `InvalidOperationException` | Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started before the task of a `SaveAsync` completed, or from a callback — a progress reporter, the output stream, the caller's source —, and is refused at the call, before a file is made |
| `OperationCanceledException` | The token was canceled |

An exception thrown once writing began, a cancellation included, leaves the output unfinished: a stream given to `Save`
holds a partial file, to be discarded; a save to a path leaves the target as it was, and deletes its temporary file — one
the file system refuses to delete stays, and the save throws its own exception, not the deletion's.

While a save runs — until `Save` returns, or the task `SaveAsync` returned completes —, the document does not change:
`SetObject`, `AddObject`, `RemoveObject`, `SetInfo` and `RemoveInfo` throw `InvalidOperationException`, and the save writes what the
change set held when it began. An object given to `SetObject` is kept as given, though: changed meanwhile, it is written
as it stands when its turn comes, but the version's rows and the metadata plan, read before the first byte, do not see
the change: a UTF-8 string can then be written under a 1.7 header, unreported. The five throw as well while a validation runs, and from inside a read of the document.

Until the task `SaveAsync` returned completes, the document is not read either: `GetObject`, `Trailer`, `Catalog`, `Info`,
`ObjectCount`, `ObjectNumbers` and every reference read from the document throw `InvalidOperationException`, since such a
read would run under the save's token, reporter and walk, or beside the save on another thread. The progress reporter,
and the output stream until its write begins to wait, read as the save does, on its thread. `Dispose` never throws: disposing the document before the task completes closes what the
save reads, and the save fails with `ObjectDisposedException` at its next read. Await the save first.
