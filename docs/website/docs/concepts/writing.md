---
title: Writing
sidebar_position: 5
description: How a save writes a document — a full rewrite or an incremental update, forward only, deterministic —, why it reports what it changes rather than refuse or hide it, and what it holds in memory while it writes.
---

# Writing

A save writes a document into a new file. The library reads lazily ([Lazy reading](lazy-reading.md)), and it writes the
same way: forward only, an object at a time, so that a save holds what one object needs rather than what the file
weighs. How to save is in [Save a document](../guides/save-a-document.md); what a save writes, keeps, drops and refuses,
rule by rule, in [Saving](../reference/saving.md).

## A full rewrite

A full rewrite writes every object the document still uses, renumbered from 1 in the order it meets them, from the
trailer's `/Root` and `/Info` down, and a new cross-reference section after them. It is a new file: compact, its index
sound whatever the input's was — a damaged input comes out as the objects the reader recovered, which read back without
repair. Streams are copied as they are encoded: a rewrite never decodes an image only to encode it again, so a stream
that failed to decode in the input fails alike in the output, and a stream comes out byte for byte as it went in — but
an XMP packet the save rewrites ([PDF versions](pdf-versions.md)).

What a rewrite cannot carry over, it says. An object nothing refers to is left out; a reference to an object the
document does not hold is left out of the dictionary that held it, and elsewhere names an object whose value is null in its place; a
linearized file is not linearized any more; a version the document needs raises the one asked; in PDF 2.0 output, the document information dictionary's entries that have an XMP equivalent, but
its two dates, move into the XMP packet, which 2.0 makes their authoritative form ([PDF versions](pdf-versions.md)). Each is a diagnostic of the
result (`write.*`), never a silence: a caller who saves a document they did not write can see what the save changed. Three things a rewrite refuses outright rather than write: a document with
no catalog, since the file would open in no reader; an encrypted document, whose strings and streams it cannot write back
without the file key; and a signed one, whose signatures a new file breaks — unless the caller insists, and then each
broken signature is reported
([ADR 60](/project/adr/a-signed-documents-full-rewrite-is-refused-unless-the-caller-insists)).

## An incremental update

An incremental update leaves the file as it is and appends the edits after it: the objects the change set holds, under
their own numbers, a free entry for each removed one, and a cross-reference section of the newest section's kind whose
`/Prev` leads back to the file's — or, after an index the reader had to rebuild, a section that lists every object and
needs no `/Prev`, along with the streams whose length the file declares wrong
([what an update writes](../reference/saving.md#what-an-incremental-update-writes)). The original bytes come first, untouched, which is what keeps a signature valid: each
still covers the bytes it signed, and a viewer shows the edits as a later revision. An update with no edit writes the
file back byte for byte, unless the version asked is later than the file's.

Keeping the bytes is not all a signature asks. A certification declares which changes may follow it — none, filling in
forms and signing, or annotations too — and a field lock names fields that may not change once signed. An update that
breaks either leaves every signed byte in place, yet a validator reports the signature invalidated by what came after.
So an update builds its revision whole, and before it writes a byte, reads the file as the revision will leave it and
classifies each signature's changes there, by the classifier of [`ClassifyChanges`](../reference/api/AdCodicem.Pdf.Documents.PdfDocument.md),
each signed revision as the file read before the update holds it ([Revisions and signatures](revisions-and-signatures.md)). A permission broken there that
the same object did not break before the update refuses it, naming the signature and the permission, and what the update
writes of its own — the metadata it brings in step — is judged with the edits. An object an earlier update already broke a
permission with is not held against the save a second time, even where the edits change it further: the signature's
verdict says so already. An update with no edit that raises the version is judged too: raising it to 2.0 writes the information
dictionary and the catalog again, a metadata change alone, which a certification refuses. One the classification cannot judge,
of an encrypted file or of a history it cannot rely on, is not refused either, since it moves no signed byte. The caller
may insist, as for a rewrite, and each permission broken is then reported.

The two modes answer different needs. A rewrite gives a compact, sound file, and gives up the history and the
signatures; an update keeps both, and carries whatever the file already held — its unused objects, its old revisions, its
linearization, which every update leaves stale, as viewers expect. An update cannot change the header, so a version
the edits need is raised through the catalog's `/Version`; its metadata follows the rules a rewrite's does
([PDF versions](pdf-versions.md)). It builds its revision whole before writing any byte, so that a refusal or a
cancellation while it is built leaves the output untouched, and then copies the file a megabyte at a time. Given a
directory for a temporary file — beside the target of a save to a path, or one the caller names —, memory holds at most
4 MB of the revision at a time: past that, a large file attached for instance, what it holds goes to a temporary file
there, deleted once the save ends. A save to a stream given none holds the revision whole.

## Edits, and what reads them

A document's objects are read-only; an edit goes into the document's change set, which a save applies wherever a
reference reaches the object it changes ([The change set](the-change-set.md)). The change set is kept: the next save
writes it again, and a canceled save leaves it as it was.

## The same bytes on every run

The same document, the same options and the same library on the same runtime write the same bytes: the order of the
objects follows the graph, not the reader's cache, and nothing in the file comes from a clock or a random source. The
file identifier, `/ID`, keeps the input's permanent element and computes its changing one from the bytes written, unless
the caller gives both ([`PdfDocumentId`](../reference/api/AdCodicem.Pdf.Documents.PdfDocumentId.md)). Saving what a save
wrote writes it again, but for a file that holds a stream as a direct value, as
[Saving](../reference/saving.md#what-a-full-rewrite-writes) says. The one thing that can change the bytes between two runtimes is the zlib .NET ships, which
compresses the streams the writer makes — its cross-reference streams and object streams —; copied streams do not move.

## Memory

A full rewrite holds the reader's index and cache, the object being serialized, one object stream of at most 64 KB, one
1 MB buffer through which stream data is copied a piece at a time, rented from the shared pool, and the 64 KB output
buffer. What grows with the document is a few tens of bytes per object: the map from the file's object numbers to the
written ones, the list of the objects to write, and the writer's offsets, 8 bytes each in an array that doubles as it fills — up
to about 16 bytes per object, 24 while it grows —, which the cross-reference section needs whatever writes it. Nothing grows with the size of a stream or a page: a stream of 15 MB is copied in fifteen
pieces through the same buffer.

Measured on the corpus's 1,000-page journal, 1.5 MB in 2,006 objects: beside the pooled copy buffer, the retained heap
stands 181 KB above what the open document held before the save, and grows by less than 100 bytes between 10 % and 100 %
of the output; the save allocates about 600 KB and takes about 3 ms. The test suite holds those figures to a budget
(`CorpusRoundTripTests.Budgets`), and the benchmarks measure them (`WriterBenchmarks`).
An incremental update of that journal, its `/Info` edited, holds about 2 KB over the open document and takes about
0.1 ms: it holds the change set and the revision it appends, nothing of the file it copies.

## Asynchronous saving

`SaveAsync` serializes each object synchronously, as `Save` does, and gives the stream its bytes through `WriteAsync`
alone — never through `Write`, which ASP.NET Core refuses by default: a rewrite between objects and between the pieces
of a copied stream, a buffer at a time; an update the file a megabyte at a time, then its revision whole, what a temporary file holds of it 64 KB at a time. When the stream makes it wait, a network stream for instance, the save resumes where it stopped,
for about sixty bytes each time on average; nothing else differs from a synchronous save, the bytes written included
([Cancellation and progress](cancellation-and-progress.md)).
