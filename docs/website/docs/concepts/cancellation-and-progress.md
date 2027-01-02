---
title: Cancellation and progress
sidebar_position: 5
description: Why every long operation takes a token and a reporter, what a canceled operation leaves behind, and what it costs.
---

# Cancellation and progress

Opening a damaged file scans it whole; validating a long document walks every object it reaches; saving it writes every
object and copies every stream. Each grows with the document, and a caller — a server that gives up on a request, an application whose user presses Cancel — needs to stop
them and to say how far they have gone. Every such operation of the library takes the same two parameters, last and in
this order: an `IProgress<PdfProgress>` and a `CancellationToken`, both optional. The convention is
[ADR 61](/project/adr/long-operations-take-a-token-and-report-their-progress).

## Why parameters, not options

`PdfReaderOptions` and `PdfValidatorOptions` describe how to read and how to validate: a caller builds them once and
shares them, often as a singleton. A token belongs to one call. Put in a shared record, it would cancel every call that
holds the record; so it travels with the call, as it does across .NET.

## What a check and a report cost

The library's loops that read a file allocate nothing, and cancellation keeps it so. The token is asked, with
`ThrowIfCancellationRequested`, once per unit of work: a cross-reference section as the document opens, a megabyte of the
scan that rebuilds a damaged index, a rule of a validation, and each object, page or stream its walks visit, each object
a save writes and each megabyte of a stream's data it copies. Nothing
registers on the token and nothing is captured: a check counts itself and reads the token's state. A few stretches between those units are not checked yet — a cancellation waits for them, bounded by the
[reader limits](reader-limits.md), or, for a scan of the whole file, by its length ([#620](https://github.com/AdCodicem/AdCodicem.Pdf/issues/620)).

Reports are rarer still: a stage reports when it starts and ends, and in between at a rate `PdfProgress` documents —
about a hundred reports for a stage whose total is known, whatever its size, one every 1,000 units for one whose total is
not, as the number of sections in a chain is not until the last is read. Each report is one interface call carrying a
value, which allocates nothing. What the reporter does with it is the caller's: `Progress<T>` posts each report to the
synchronization context it was created on, which allocates there and keeps a user interface responsive; a reporter of
the caller's own can do less. Whichever it is, it is called in the middle of the work, on the operation's thread or
posted elsewhere, and a document belongs to one thread at a time: a reporter that touches the document reads it half
rebuilt, or from another thread. The library refuses what it can tell — a save, a validation or a change started from
inside another operation, or before the task of `SaveAsync` completed —, as the
[saving](../reference/saving.md#what-it-refuses) and [validation](../reference/validation.md) references list. That is no
lock: the document checks its own state, on whichever thread calls, and is no safer to share between threads for it.

Opening, validating or saving with a token and a reporter allocates exactly what it allocates without them, which the
benchmarks for each measure.

## The stages

| Stage | Reported by | A unit is | The total |
|---|---|---|---|
| `Indexing` | opening | a cross-reference section of the chain | unknown until the chain is read |
| `Rebuilding` | opening, or a validation (a repair's analysis among them) or a save that settles the index first | a byte of the file scanned | the file's length |
| `Validating` | a validation, and so a repair's analysis (`IPdfRepairer.Analyze`) | a rule | the rules the profile runs |
| `Writing` | saving | an object written | unknown until the last is written |
| `Copying` | saving, within `Writing`, for each stream whose data runs past a megabyte; then, for an incremental update, its copy of the original bytes | a byte of the stream's data, or of the file | the data's length, or the file's |
| `Enumerating` | reading the revision history (`GetRevisions`), or the signatures (`GetSignatures`) — and so `ClassifyChanges`, a validation's signature rules and a repair's analysis, the first time either is read | a cross-reference section; a node of the field tree walked | unknown until the last is read |
| `Repairing` | applying a repair's plan (`IPdfRepairer.Apply`), before the save's own stages | a remedy prepared | the plan's remedies |
| `Comparing` | comparing two revisions (`PdfRevisionHistory.Compare`); classifying the changes after a signature (`ClassifyChanges`), which compares the signed revision with the newest, then classifies | an object number whose entry differs between the two revisions; then a change, the stage reported again from zero | those numbers; then the changes |
| `LayingOut` | rendering HTML (`IPdfRenderer.RenderAsync`), before the end of the writing | a page laid out, and written as it is; this stage and `Writing` are reported again from zero each time the document is [laid out again](../reference/paged-media.md#the-number-of-pages-in-the-text) | unknown until the last is laid out |

A caller that switches on the stage keeps a default arm: later milestones add theirs.

## What a canceled operation leaves behind

A canceled operation throws `OperationCanceledException`, and leaves nothing half-done for the caller to repair.

- **An opening** leaves nothing open. The file it opened from a path is closed, and a source it was given to own is
  disposed of, as on any failure.
- **A validation** leaves the document as usable as before it. What it read stays read. A rebuild of the index it began
  is withdrawn — the way the reader treats a source that fails in the middle of one — and run again, under no token, as
  soon as the caller reads the document or asks what its index holds; the next validation gives the report an
  uninterrupted one would have given.
- **A save** leaves the document as usable as before it, its change set as it was: the next save writes the bytes an
  uninterrupted one would have written. A rebuild that settling the index began before the first object is treated as a
  validation's is. A save to a stream leaves what it wrote there, a partial file for the caller to discard; a save to a
  path writes a temporary file beside it, deleted on cancellation, and leaves the path as it was.
- **A repair** leaves the document as it was: its analysis as a validation does, and its application by taking back the
  remedies it recorded in the change set, as on any failure. A repair after it writes the bytes an uninterrupted one would
  have written.

The token and the reporter belong to the call: once it returns, what the caller reads — and a rebuild such a read sets
off — answers to no token and reports nowhere.

## Asynchronous at the edges only

The reader reads a file in small, random, synchronous reads, served at once by a file or by memory; making each await
would cost every lazy read of every caller, for nothing. What cannot be read synchronously is a network stream: ASP.NET
Core refuses a synchronous read of a request body by default. `PdfReader.OpenAsync` serves it: it reads the stream
through `ReadAsync` alone into memory, under the token, then opens the document from there, synchronously. It treats a
stream as `Open(Stream)` does — a `MemoryStream` that exposes its buffer read where it is, any other copied, a seekable
one included —: read lazily, every later read of the document would be a synchronous read of that stream. Only a
document opened from its path is read without being held in memory.

ASP.NET Core refuses a synchronous write to a response body as well. `PdfDocument.SaveAsync` serves it: it never calls the
stream's synchronous `Write`. Each object is serialized synchronously into the save's buffer, and the buffer is given to
the stream through `WriteAsync` between objects, and between the pieces of a stream's data, once it holds 64 KB: the
buffer grows only to hold an object larger than what is left of it, keeps that size until the save ends, and never grows
with the length of a stream copied. A reporter given to `SaveAsync` is called on whichever thread the save goes on after a
write the stream completed later. Reading the document stays
synchronous, as every read of it is. `SaveAsync` to a path opens the file for asynchronous writes.
