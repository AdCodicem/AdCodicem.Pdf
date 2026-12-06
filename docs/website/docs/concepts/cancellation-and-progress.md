---
title: Cancellation and progress
sidebar_position: 5
description: Why every long operation takes a token and a reporter, what a canceled operation leaves behind, and what it costs.
---

# Cancellation and progress

Opening a damaged file scans it whole; validating a long document walks every object it reaches. Both grow with the
document, and a caller — a server that gives up on a request, an application whose user presses Cancel — needs to stop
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
scan that rebuilds a damaged index, a rule of a validation, and each object, page or stream its walks visit. Nothing
registers on the token and nothing is captured, so a check is a field read, and the same field read when no token is
given.

Reports are rarer still. A stage reports when it starts, with nothing completed, when it ends, with its total, and in
between only at the first unit of each percent — or every 1,000 units when the total is not known, as the number of
sections in a chain is not until the last is read. A stage reports about a hundred times whatever its size, and each
report is one interface call carrying a value, `PdfProgress`, which allocates nothing. What the reporter does with it is
the caller's: `Progress<T>` posts each report to the synchronization context it was created on, which allocates there and
keeps a user interface responsive; a reporter of the caller's own can do less.

Opening or validating with a token and a reporter allocates exactly what it allocates without them, which the benchmarks
for both measure.

## The stages

| Stage | Reported by | A unit is | The total |
|---|---|---|---|
| `Indexing` | opening | a cross-reference section of the chain | unknown until the chain is read |
| `Rebuilding` | opening, or a validation that settles the index first | a byte of the file scanned | the file's length |
| `Validating` | a validation | a rule | the rules the profile runs |
| `Writing`, `Copying` | saving, which M03 brings | — | — |

A caller that switches on the stage keeps a default arm: later milestones add theirs.

## What a canceled operation leaves behind

A canceled operation throws `OperationCanceledException`, and leaves nothing half-done for the caller to repair.

- **An opening** leaves nothing open. The file it opened from a path is closed, and a source it was given to own is
  disposed of, as on any failure.
- **A validation** leaves the document as usable as before it. What it read stays read. A rebuild of the index it began
  is withdrawn and left for the next read or validation to run again — the way the reader treats a source that fails in
  the middle of one —, and the next validation gives the report an uninterrupted one would have given.

The token and the reporter belong to the call: once it returns, what the caller reads — and a rebuild such a read sets
off — answers to no token and reports nowhere.

## Asynchronous at the edges only

The reader reads a file in small, random, synchronous reads, served at once by a file or by memory; making each await
would cost every lazy read of every caller, for nothing. What cannot be read synchronously is a network stream: ASP.NET
Core refuses a synchronous read of a request body by default. `PdfDocument.OpenAsync` serves it: it reads the stream
through `ReadAsync` alone into memory, under the token, then opens the document from there, synchronously. A seekable
stream is copied too, as `Open(Stream)` copies it — read lazily, every later read of the document would be a synchronous
read of that stream. To read a file without holding it in memory, open it from its path.
