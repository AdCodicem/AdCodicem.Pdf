# 59. Edits go into a change set, and objects read from a file are read-only

Date: 2026-12-06

## Status

Accepted on 2026-12-06. The change set and the read-only objects were decided by the maintainer on 2026-09-27, when M03
was specified; the public surface — `PdfDocument.SetObject`, `AddObject`, `RemoveObject`, `SetInfo`, `IsReadOnly` and
`Clone()` on `PdfDictionary` and `PdfArray`, and the document's own `PdfDiagnostics` refusing a caller's entries — on
2026-12-06. Implemented by M03's slice 5 ([#603], [#310], [#615]) in `PdfDocument`, `PdfChangeSet`, `PdfDictionary`,
`PdfArray`, `PdfContainerCopier` and `PdfDiagnostics`; documented in `docs/website/docs/concepts/the-change-set.md`.

Amended on 2026-12-07, during M03's adversarial review (R-38), to record what [#654] and [#662] decided: `AddObject`
numbers above every number the file names, not only above those the index and the change set hold, within the window
[#662] sets (*Edits go into the document's change set*, below).

## Context

Until M03 a document's objects were the reader's own instances, and every one of them could be changed in place: the
trailer, the catalog, every dictionary and array the cache held, a stream's dictionary, and the document's own
`PdfDiagnostics`. Three things followed ([#310]):

- **An edit could vanish.** The reader's cache evicts ([#37]) and a rebuild empties it: a dictionary edited in place and
  then let go is read again from the file, and the edit is gone without a word.
- **The reader and the validator saw the caller's edits.** `document.Catalog.Set(/Pages, 7)` changed what `Validate`
  reported; `document.Trailer.Remove(/Root)` emptied `Catalog`; `document.Diagnostics.Add(…)` with a repair turned
  `HasRepairs` true, though nothing was repaired.
- **A cycle a caller built hung `Validate`.** `var a = new PdfArray(); a.Add(a); document.Catalog.Set(/Loop, a)` made the
  validator's object graph walk forever: it keeps no visited set for direct containers, the parser building only trees.

M03's writer needs to know what changed — an incremental update writes exactly that — and a full rewrite must write the
edited document whatever the cache let go. The previews before it shipped mutable objects; ADR 30 allows a preview's API
to be reshaped.

## Decision

- **What the reader builds is read-only.** Every dictionary and array the parser builds — an object, an object stream's
  member, a stream's dictionary, a trailer — and the trailer the reader merges are born read-only: `Set`, `Remove`, `Add`,
  `Insert`, `RemoveAt` and `Clear` throw `InvalidOperationException`, whose message names `Clone()` and
  `PdfDocument.SetObject`. `IsReadOnly` says which. The reader fills and merges through internal members the guard does
  not apply to. A container a caller builds is writable.
- **`Clone()` copies the direct content.** On a dictionary or an array it gives a writable copy of every entry, every
  dictionary and array held directly copied in its turn, as deep as they nest — they are part of the object —, and every
  other value the same instance: a reference stays a reference to the same object, a stream (which no valid file writes as
  a direct value) and a scalar stay as they are. The copy follows the containers with a work list, never by recursion, and
  copies each container once, remembered by identity: one held twice is held twice by the copy, and one a caller made
  hold itself gives a copy that holds itself rather than a copy that never ends.
- **Edits go into the document's change set.** `SetObject(id, value)` records a value under a number and generation,
  `AddObject(value)` records a new object numbered above every number the file names — defined, named by a trailer or by a
  reference inside an object, so that no dangling reference resolves to it ([#654]) — and the change set holds, within the
  window [#662] sets, under generation 0, and gives a reference to it that resolves through the document; `RemoveObject(id)` records a
  removal; `SetInfo(info)` makes the trailer's `/Info` refer to `info` — the object it refers to takes the value, or a new
  one is added —, and `RemoveInfo()` removes it (since 2026-12-23; `SetInfo(null)` did before,
  [ADR 70](0070-an-invalid-state-is-not-written.md)). A value is kept as given, not copied, and may not be a reference (ISO 32000-1,
  7.3.10). A number once given by `AddObject` is never given again. The first edit of any kind settles the index as a
  validation does ([#237]), reading the file alone: no read after it rebuilds the index, so no rebuild ever reads an edit —
  a removed or emptied catalog is never searched past, nor an edited `/Encrypt` judged —, and no object a rebuild finds
  takes a number already given. `SetInfo` reuses the number `/Info` names only when it holds a dictionary other than the
  catalog; otherwise it adds one.
- **The change set's version is what the document reads.** `GetObject`, every reference read from the document — which
  resolves through it since slice 0 ([#191]) —, `Trailer`, `Catalog` and the new `Info` read the change set's value for a
  number it holds: the value under the generation it was given, null under another or once removed. The trailer is
  copied, read-only, only while `/Info` is set or removed.
- **The change set pins what it holds and nothing else.** It is a dictionary keyed by object number, one entry per number
  edited: its memory follows the edits, not the document, and what it holds survives any eviction. The writer reads it
  through an internal view, `PdfChangeSet`: each change ordered by number — changed, added or removed, with its value —,
  whether `/Info` changed and to what, and the highest number recorded.
- **The reader's own reads of the file's structure read the file.** A stream's data and its `/Length`, an object
  stream's header and members are loaded through the reader's index; and whatever a load resolves on its way — a
  `/Length` that leads to another reference, an indirect `/N`, `/First`, `/Filter` or `/DecodeParms`, the catalog a
  rebuild looks for — is read from the file too: while the reader loads an object, the document leaves its change set
  aside. A caller's edit of such an object changes what a save writes, never how the reader reads the file, nor what it
  caches from it.
- **A validation judges the file.** For the length of `Validate`, the document leaves its change set aside: every object
  a rule reads is one the reader read, read-only, a tree. No caller's edit changes the report, and no cycle a caller builds
  reaches a walk; the walks need no visited set for direct containers. To judge the edits, the caller saves the document
  and validates what was written.
- **The document's own `PdfDiagnostics` is the reader's.** `Add`, `Repair` and `Warn` throw `InvalidOperationException` on
  it; the library writes into it through internal members. A `PdfDiagnostics` a caller creates stays writable, for what it
  passes to `Decode`.
- **`PdfArray(IEnumerable<PdfObject>)` refuses a null item** with `ArgumentException` naming its index, as `Add`, `Insert`
  and `Set` refuse one ([#615]).

## Rejected alternatives

- **Pinning every object the caller touched in the cache.** It keeps an edit, but not a rebuild's, which empties the cache;
  it tells the writer nothing of what changed; and it lets the reader and the validator see a half-made edit.
- **Copy-on-write objects** that record their own changes into the document. Every container would carry its document and
  its identifier, and a direct container nested in another would need its owner's: the object model would grow a
  back-pointer the core's frugality forbids, and two documents could not share a value.
- **The validator judging the change set.** Its rules load objects through the reader, by number and by the index's
  entries, to judge the file's own structure; judging the edits would mix the file and the change set in one report, and
  bring caller-built cycles into walks built for trees. A saved document is the edit's proper judge.
- **A visited set for direct containers in every walk.** It costs every validation memory for a case only a caller could
  build, and the read-only objects make it impossible in what a validation reads.
- **A read-only view of the document's diagnostics, the record itself kept writable.** The settled surface keeps one type;
  a refusal on the reader's record says what a view would, at no cost to the record's readers.

## Consequences

- A caller's edit can no longer vanish, nor change what the reader or the validator sees. The objects previews handed out
  as writable now refuse a change: a caller that edited in place must clone and record, which ADR 30 permits before the
  first stable release.
- The writer gets the edits explicitly: an incremental update writes `PdfChangeSet.Changes()`, a full rewrite reads the
  document through `GetObject`, which serves them.
- `Validate` says nothing of an edit until it is saved. A caller who wants a verdict on an edited document saves it to a
  stream first.
- A value given to the change set is the caller's: a writable container changed after `SetObject` is changed in the change
  set too, which is cheaper than a copy and documented on `SetObject`.
- Reopened if a caller needs the validator to judge an unsaved edit, or if a later milestone (M06, M09) finds the change
  set's granularity — whole objects — too coarse for its edits.

[#37]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/37
[#237]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/237
[#191]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/191
[#310]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/310
[#603]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/603
[#615]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/615
[#654]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/654
[#662]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/662
