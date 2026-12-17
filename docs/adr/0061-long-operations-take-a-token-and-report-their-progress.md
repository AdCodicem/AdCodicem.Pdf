# 61. Long operations take a token and report their progress

Date: 2026-12-06

## Status

Accepted on 2026-12-06, by the maintainer, during M03's planning: the parameters, `PdfProgress`, `PdfProgressStage` and
`OpenAsync` settled that day ([#607]). Implemented for `PdfDocument.Open`, `PdfDocument.OpenAsync` and
`PdfValidator.Validate` by `OperationMonitor`, the reader's chain and rebuild, and the validator's walks; for `Save` and
`SaveAsync` by `DocumentRewriter`, one traversal for both, over a `PdfWriter` deferred when the save is asynchronous. Explained in `docs/website/docs/concepts/cancellation-and-progress.md`.

Amended on 2026-12-07, during M03's adversarial review: the stretches a save does not check yet are listed beside the
reader's (R-73, *Consequences*). And, its recommended option taken under the maintainer's standing instruction for M03,
not answered live (R-25): the edits — `SetObject`, `AddObject`, `RemoveObject`,
`SetInfo` — take no token. The first one may settle the index, and the first `AddObject` reads every object once
(`ReferencedNumbers`), a cost bounded by the reader's limits, about 3.5 ms on the 1,000-page journal (*Consequences*).

Amended on 2026-12-17, by the maintainer's decision, after the review of M06 (`docs/reviews/M06.md`, R-07): M06 adds
`Analyzing`, and an assembly's write reports `Writing`, as a save does, rather than a `Merging` stage of its own.

## Context

Until M03, every operation of the library ran to its end once called. Opening a document reads its chain of
cross-reference sections, or scans the whole file to rebuild its index; validating it walks every object, page and stream
the trailer reaches; saving it, from M03 on, writes every object and copies every stream. Each grows with the document:
a damaged file of a few hundred megabytes is scanned for seconds, a 9,302-page code is validated for longer. A server
that gives up on a request, a desktop application whose user presses Cancel, has no way to stop them, and no way to show
how far they have gone.

The library's hot loops allocate nothing (invariant 3), and opening must stay cheap however heavy the content (ADR 13):
whatever cancellation and progress cost has to cost nothing in the loops, and nothing at all to a caller that asks for
neither. And ASP.NET Core refuses a synchronous read of a request body by default, which `Open(Stream)` makes.

## Decision

- An operation whose work grows with the document takes `CancellationToken cancellationToken = default` last, and, when it
  can say how far it is, `IProgress<PdfProgress>? progress = null` just before. Neither goes into an options record: a token
  belongs to a call, options to a configuration that outlives it.
- `PdfProgress` is a `readonly record struct` — a stage, the units completed, the units in total, −1 while unknown. The
  stage is an enumeration later milestones extend: `Indexing` (a unit a cross-reference section), `Rebuilding` (a byte of
  the rebuild's scan), `Validating` (a rule), `Writing`, `Copying` here; M04's `Comparing`, M06's `Analyzing` (an
  assembly's write reports `Writing`, amended 2026-12-17), M12's `LayingOut` after. A stage whose total is unknown ends with the units completed as its total.
- The token is checked once per unit of work — a section of the chain, a 1 MB piece of the rebuild's scan, an entry of the
  index the validation settles, a rule, and each object, page, stream or font a validation's walks visit — with
  `ThrowIfCancellationRequested`: no registration, no closure, no allocation. Progress is reported at a stage's start, at
  its end, and between at most at the first unit of each percent of its total, or every 1,000 units when the total is
  unknown, so that a reporter costs nothing in the hot loop; `Progress<T>`'s posting to a synchronization context is the
  caller's choice and cost.
- The token and the reporter live for one call: what the caller reads after the call — and a rebuild such a read sets
  off — checks and reports nothing.
- Canceled, an operation throws `OperationCanceledException`. An opening leaves nothing open: the source it owns is
  disposed of, as on any failure. A validation leaves the document as usable as before: a rebuild it began is
  withdrawn, as one the source fails (#167), and run again, under no token, as soon as anything reads the document or
  describes its index — its trailer, its catalog, its object count or numbers —; the next validation gives the report an
  uninterrupted one would have. A save leaves the document's change set intact; to a path, it writes a
  temporary file beside the target, moved into place, deleted on cancellation; to a stream, it leaves what it wrote.
- Asynchronous at the I/O edges only (architecture §5). `OpenAsync(Stream)` reads the stream through `ReadAsync` alone,
  then opens from memory, synchronously; `SaveAsync` flushes with `WriteAsync` between objects and between the pieces of a
  copied stream, while serializing one object stays synchronous. Neither calls the stream's synchronous `Read` or `Write`.

## Rejected alternatives

- **The token in the options records.** `PdfReaderOptions` and `PdfValidatorOptions` are configurations a caller builds
  once and shares; a token is a single call's. A shared record with a token in it cancels every call that holds it.
- **A callback per unit, or an event.** Either allocates a delegate or captures state the hot loop then pays for; an
  `IProgress<T>` the caller already owns costs one interface call per report, and the rate bound makes those rare.
- **Registering on the token** to stop a read in flight. A registration allocates, and what it would interrupt — one read,
  one piece of a scan — ends within a megabyte anyway.
- **An asynchronous reader.** The reader's reads are small, random and synchronous by design (ADR 13); making them
  asynchronous would make every lazy read in every caller await, for an I/O that a file on disk or memory completes at
  once. Buffering at the edge serves the one source that refuses synchronous reads, a network stream, which `Open(Stream)`
  copies already.
- **A lazy reader over a seekable stream for `OpenAsync`.** It would keep the stream out of memory, but every later read
  of the document would be a synchronous read of that stream, which the streams `OpenAsync` exists for refuse. A file
  is opened from its path to be read without being held.

## Consequences

- Every public operation that grows with the document has the two parameters, and every later milestone adds them to
  what it brings: an operation without them is an omission the review names.
- A check or a report allocates nothing: the benchmarks for opening and validating allocate the same with and without a
  token and a reporter, and a test holds it. A property cancels each operation at each of its checks in turn.
- Some stretches between units are not checked yet — the scan for the memo, a rebuild's finish, the opening after the
  chain, the decoding of one stream by a content rule, a synchronous save's classic table and an asynchronous save's
  `FinishAsync` —: a cancellation waits for them, bounded by the reader limits or the file's length ([#620]).
- The edits take no token and report nothing (amended on 2026-12-07): the first may settle the index, and the first
  `AddObject` reads every object once, both bounded by the reader's limits.
- The reporter is called in the middle of the work and must not touch the document, which belongs to one thread at a
  time.
- A rebuild canceled half-way withdraws what it reported, and runs again from its scan as soon as the document is read
  or its index described: canceling it costs the scan done so far, never a wrong index. A rebuild a caller's own source
  fails, an `OperationCanceledException` of its own included, keeps #167's course.
- `OpenAsync` holds the whole stream in memory, as `Open(Stream)` does: the price of a source that cannot be read at
  random.
- A caller's `Progress<T>` posts each report to its synchronization context, allocating there: the rate bound keeps that
  to about a hundred reports for a stage whose total is known, one every 1,000 units for one whose total is not.

[#607]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/607
[#620]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/620
