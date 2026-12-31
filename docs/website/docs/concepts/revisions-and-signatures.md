---
title: Revisions and signatures
sidebar_position: 9
description: What a revision of a document is, where each one ends, why the history can be unreliable, what opening and comparing revisions read, which bytes each signature covers, what may change after it, the attacks reported, and what the library does not claim.
---

# Revisions and signatures

A PDF is rarely written once. An incremental update leaves the bytes already in the file as they are and appends
the objects it changes, a new cross-reference section that indexes them, and a trailer whose `/Prev` names the
section before. Each save of that kind is a *revision*: the original file is revision 0, and every update appended
to it is the next. What the file held at any revision is still there, byte for byte, in its first bytes. A signature
depends on that: it signs a range of bytes, and whatever an update appends falls outside that range.

The [how-to guide](../guides/revisions.md) shows the calls. This page explains what lies behind them.

## A revision is a save, not a marker

The obvious way to count revisions is to count the `%%EOF` markers. It is wrong both ways. A linearized file writes
two sections in one save: a short one for the first page, at the start of the file, ended by its own `%%EOF`, and
the main one at the end, which the first names by `/Prev`. That is one save with two markers. A `%%EOF` can also
appear inside a string, a stream's data or a comment, where it ends nothing.

So the library counts what the cross-reference chain says, not the markers. Each section the chain reads is
recorded when the document opens: where it lies, what kind it is (a classic table, a cross-reference stream, or a
table with a hybrid stream beside it) and its trailer. Opening keeps one small record per section, nothing per
object. On first use, `GetRevisions` groups those records into saves:

- **A linearized pair is one revision.** A section written *after* the newer section whose `/Prev` names it can only
  have been written in the same save.
- **A hybrid stream belongs to the table that names it.** A table's `/XRefStm` stream was written in the same save
  as that table; a stream several tables name is the oldest one's.

pyHanko, the independent tool the corpus is checked against, counts a linearized file's first-page section as a
revision of its own. On the corpus's linearized files, its count is one more than the library's. The corpus manifest
records that disagreement and its reason for each such file. The library follows ISO 32000-1, Annex F: the first-page
section and the main one are one save.

## Where a revision ends

A revision's [`End`](../reference/api/AdCodicem.Pdf.Documents.PdfRevision.md) is where its bytes stop: just past the
`%%EOF` after its last-written section, together with the white space that follows it. The library reads a table's
trailer again, or starts past a stream's data, and reads a window of about a kilobyte past it: a few kilobytes a
revision at most. Within that window it
accepts only what may stand between a trailer and its marker, and lexes strings and comments as tokens. A marker
inside a string therefore ends nothing.

Some writers end a save without a marker of its own. Word, for instance, appends a table followed by an empty table
naming it, and writes one `startxref` and one marker after both. In that case the revision ends where the next save's
first bytes start: its `xref` keyword or its first `n g obj` header. If neither a marker nor the next save's start is
found, the end is unknown. `End` is then null and `revision.end-not-found` is reported, because a revision whose end
is unknown cannot be copied or opened.

Whatever lies past the newest revision's end is counted in `TrailingBytes` and reported once as
`revision.trailing-bytes`. It may be junk after the last marker, or an update that the file's own chain does not reach.
An update between two revisions that the chain skips — a later save whose `/Prev` names an older section than the one
before it — belongs to no revision either, and is reported as `revision.unattributed-bytes`.

## When the history cannot be relied on

[`IsReliable`](../reference/api/AdCodicem.Pdf.Documents.PdfRevisionHistory.md) is false when the chain itself is in
doubt:

- the chain loops back on a section it has already read;
- a section is missing;
- a section was read without its trailer;
- one of the reader's limits stopped the chain;
- the index was rebuilt as the document opened.

In the last case, the history comes from the trailers and cross-reference streams the rebuild's scan met, each taken as
a revision of its own. That is the reader's reconstruction, not what the file says: a linearized file's first-page
section, or a table and its hybrid stream, then show as two revisions for one save. The library gives that history, and
says it cannot be relied on: what it cannot vouch for is that it lists every save, each once, or exactly where each one
starts.

## Opening a revision

`PdfRevision.Open` gives a `PdfDocument` read from the document's own source, cut at the revision's end. The view is
not a copy: it shares the source, reads lazily as any document does, and reads nothing past the end. It is read-only,
because a change to a past revision means nothing; the document itself takes changes.

The view's index is exactly that revision's: its own sections and the older ones. Opening it reads its header, its
tail, its own index and its catalog, nothing of its pages and nothing of the later revisions. On the 9,302-page
United States Code, a file of 37 MB, opening revision 0 reads under a megabyte: its cross-reference table of about
560 KB, read in growing windows, its header, its tail and its catalog.

A revision whose tail holds no `startxref` of its own is opened from its newest section. When its tail holds the
previous revision's `startxref`, which names an older section, validating the view reports it as
`file.startxref-wrong`; when it holds none, as `file.startxref-missing`. Where even that section's start is unknown,
which happens in a history rebuilt from a scan,
the view rebuilds its index from its own bytes rather than read an older revision's chain.

An encrypted view opens whatever the options say of encryption, so that its structure can be inspected without
the key.

## Comparing two revisions

`PdfRevisionHistory.Compare` opens both revisions as views and compares their indexes first. An object whose entry
is the same in both, at the same place, is the same bytes, and is never read. Only the objects whose entries differ
are read, and each is compared in depth:

- references are compared by identifier;
- dictionaries and arrays are compared entry by entry, iteratively, so that no nesting depth can exhaust the stack;
- streams are compared by their dictionary without `/Length`, then by their encoded bytes, then by their decoded data.

An object rewritten with the same value, or recompressed to the same data, is *rewritten unchanged* rather than
changed. That is what most updates do to most of the objects they touch. Object streams and cross-reference streams
are never listed themselves: they are containers, compared by the objects they hold. A stream whose data one of the
reader's limits cut compares as different, because the bytes past the cut may differ; the limit is reported.

One kind of object is not listed although the newer index gains it. If the older view does not index an object, or
holds it freed, but the newer entry points into the older revision's bytes, the object is taken as already there and
is not listed as added: Word writes a stream that only its next revision names. The same rule hides a freed object
that a later update brings back by pointing at its old bytes. The full rules are those of
[`PdfRevisionDiff`](../reference/api/AdCodicem.Pdf.Documents.PdfRevisionDiff.md).

## What a signature covers

A signature does not sign a document: it signs bytes. Its dictionary's `/ByteRange` lists pairs of an offset and a
length, and everything they name is digested; the one gap between them holds the signature's own `/Contents`, the
signature value, which cannot sign itself. `GetSignatures` lists the signatures a reader checks — each
signature field's value, `/V` and `/FT` inherited through the field tree as the specification allows, and the
certification and usage rights `/Perms` names; a signature dictionary reached any other way signs nothing a reader
checks — and says, for each, which bytes it covers. It says what is covered,
never whether the signature is valid: that is cryptography, which the core does not do.

### The byte range, read as hostile

The byte range is read before anything is trusted. It must be pairs of non-negative integers, ascending, not
overlapping, starting at 0 and inside the file, leaving exactly one gap. That gap must be exactly this signature's
`/Contents` string, from its `<` to its `>`. The library finds that string by lexing the signature dictionary's own
bytes, at the offset the index gives, never by looking for a `<` near the gap's edge: a wrapped signature puts a
plausible `<` exactly there. Every value of the range is weighed against the file's length before it is used, and none
sizes an allocation. [`ByteRange`](../reference/api/AdCodicem.Pdf.Documents.PdfSignatureInfo.md) gives the first 64
integers as written, and `ByteRangeCount` how many there are; the coverage reads them all.

### Coverage and the revision it closes

Once the range is well formed, where it ends decides what it covers. A signature closes the revision it was made in:
the covered bytes end at that revision's end — right after its `%%EOF`, or after the line end that follows it, both of
which signers write. [`Coverage`](../reference/api/AdCodicem.Pdf.Documents.PdfSignatureCoverage.md) says how it ends,
and `Revision` which revision it closes:

| Coverage | What it means |
|---|---|
| *whole file* | The covered bytes end at the last revision's end, and nothing follows. |
| *whole revision* | They end at a revision's end, and later revisions, or bytes past the last one, follow: the signature covers none of them. |
| *partial* | They end anywhere else, or leave out bytes other than the signature's own `/Contents`: bytes a reader shows that the signature does not cover. |
| *malformed* | The range or its gap is not what the specification requires, or the dictionary cannot exclude its own `/Contents` — in an object stream, written direct where no object of the file leads to it, or where a key that leads to it is written twice. |
| *placeholder* | The signature was never made: names or zeros in the range, or a `/Contents` of zeros, the room a tool reserves before it signs. |
| *not applicable* | A usage-rights signature of PDF 1.5 with no byte range at all. |
| *undecidable* | The covered bytes cannot be placed: the history is not reliable, a revision's end is unknown, or the dictionary is longer than the reader reads of one object. |

The reference, [`PdfSignatureCoverage`](../reference/api/AdCodicem.Pdf.Documents.PdfSignatureCoverage.md), gives each
case in full. A *whole revision* coverage is not a warning in itself: in a document signed twice, the first signature
covers the revision it closes and the second the one after, and archiving adds a security store and a document time
stamp after the last. What those later revisions changed is the question
[the changes after them](#signatures-and-the-changes-after-them) answers.

### What each signature says may change

A signature also declares what may change after it, read as the file declares it, in
[`Permissions`](../reference/api/AdCodicem.Pdf.Documents.PdfSignaturePermissions.md):

- a certification's access permission, `/P` 1, 2 or 3, from the DocMDP transform of the signature `/Perms /DocMDP`
  names, read as [`PdfSignaturePermissions`](../reference/api/AdCodicem.Pdf.Documents.PdfSignaturePermissions.md) says —
  what cannot be read is the most restrictive, since rejecting by default is the only safe reading;
- the fields a signature locks, declared in two places — the field's `/Lock` and the signature's `/FieldMDP` transform —,
  each kept as read, with their union in force and a flag where the two disagree;
- the usage rights a `/UR3` or `/UR` signature grants, kept as written for the forms milestone to read;
- a legacy object digest's method, recorded and never verified.

## Signatures and the changes after them

A signature covers the bytes of the revision it closes. Whatever later revisions append is not covered, and it is where
signed documents are attacked: a shadow attack carries content in the signed revision that no viewer shows, then shows it
in an update; an incremental saving attack appends content a viewer displays and no signature covers. Some later changes
are expected — a security store, a document time stamp, a form filled in, a countersignature —, and a certification says
which. `PdfDocument.ClassifyChanges` sets the signed revision against the newest, gives each change a class, and judges it
against the permissions the signed revision declares. It needs no cryptography: it says what changed, never whether a
signature is valid.

### A class for each change

The signed revision and the newest are compared object by object, as two revisions are
([revisions](../guides/revisions.md)). Each object added, defined again or freed is given a class from the structure that
reaches it in the newest revision. Only the structures a later revision may legitimately change are walked: the form's
field tree with its widgets, appearances, values and locks; each page's annotations with their appearances and pop-ups;
the document security store; `/Perms`; `/Info` and the metadata stream; and the containers that lead to them — the
catalog, the page tree, the form. A page's contents and resources are never walked, so a change there is *other*.

A container defined again is compared key by key, or item by item, and takes the class its changed keys have: a page whose
only change is its `/Annots` is an annotation change, a catalog whose only change is `/DSS` a security store change, and a
catalog that gains `/OpenAction` is *other*. An object the signed revision held in one use and a later revision puts to
another — a content stream turned into an annotation, a page's font named by a field's appearance and redefined there —
keeps no structure's class: the walk does not see page contents, so only what was a structure's in the signed revision
may stay one. What an appearance or a value refers to, below the structure itself, keeps its class only when it is
added.

The classes are those of [`PdfChangeClass`](../reference/api/AdCodicem.Pdf.Documents.PdfChangeClass.md): unchanged, security store,
document time stamp, form fill, new signature, annotation, metadata, unreferenced, other.

### What the permissions allow

The permissions in force are those the signed revision declares, read from it and never from the newest revision, which
an update may have rewritten: the certification its catalog's `/Perms /DocMDP` names, and the locks of its signed fields.

- A certification's `/P` 1 allows a security store and invisible document time stamps — ISO 32000-2 counts neither as a
  change —; 2 adds filling in forms, the values, appearances and fonts a fill rewrites included, and signing; 3 adds
  annotations. A `/P` outside 1 to 3 is read as 1.
- A field lock forbids changing the fields it names, from the signature that sets it. It names fields as the signed
  revision named them: renaming a locked field or a field above it, moving either under another, or taking either out of
  the form breaks it too, and so does changing anything its appearance draws or its value refers to — a form, a font, a resource —, shared with
  another field or not.
- A placeholder, a signature never made, declares nothing in force: neither its certification level nor its lock.
- *Metadata* is allowed beside another change made after the same signature — the revisions after it are judged
  together —, since writers touch `/Info` and the XMP with every save; alone, it breaks a certification. A catalog's
  `/Version` or `/Extensions` raised does not count as that other change; beside a forbidden change, the forbidden change
  is the one that breaks the permission, and a metadata change beside it breaks nothing more. Metadata last
  written beside an allowed change stays allowed once that change is taken out: the last comment of a
  document certified at `/P` 3 can go, though the revision that added it wrote the metadata too. Metadata written again after that is a change of its own.
- An approval signature with neither a certification before it nor a lock allows every change, as the specification
  says. Each *other* change after it is still listed: content a viewer shows and no signature covers.

### Attacks it reports, and the ones only a rendering sees

The shadow attacks that redefine what the signed revision showed — a page given another content stream, a font redefined,
a page tree that shows a page the signed revision carried unseen — are *other* changes, forbidden by any certification.
An incremental saving attack after an approval signature is a list of *other* changes. A form field whose new appearance
lies over signed text is a fill of that field, which a certification at `/P` 2 allows: the library names the field and
leaves the overlap to a rendering, which it does not do. Signature wrapping and universal signature forgery give a coverage
that closes no revision, whose changes are not classified.

### When nothing is classified

The verdict is *not analyzed*, with its reason, when the document is encrypted — ciphertext carries random initialization
vectors, so two encryptions of the same value differ, and decryption comes later —, when the revision history is not
reliable, when the signature's coverage is undecidable, and when it closes no revision: with no signed revision there is
nothing to compare the later ones with.

### Saving after a signature

The same classification guards the library's own saves. Before an incremental update writes a byte, the file as the update
will leave it is classified against each signature that closes a revision; a permission broken there that was not broken
before the update refuses it, unless the caller insists ([Writing](writing.md)). The guard follows the
classification where pyHanko does not: an edit of `/Info` alone, which the ISO text counts a change and pyHanko's policy
allows, is refused under a certification that allows no change.

## What the library does not claim

- **Covered is not valid.** The API says what a signature *covers*, never that it is valid. Whether a signature value was made by
  the key it names, over the bytes it covers, with a certificate anyone trusts, is cryptography and trust, which the core leaves to the
  signing package.
- **A change is classified, not rendered**, and an encrypted document's changes are not classified at all: see
  [the attacks it reports](#attacks-it-reports-and-the-ones-only-a-rendering-sees) and
  [when nothing is classified](#when-nothing-is-classified).
- **A finding is about the file, not the signer.** The `signature.*` rules of the structural profile
  ([Validation rules](../reference/validation-rules.md#signatures)) report what the byte ranges, the permissions and the
  later changes show, as the sections above describe them; none says that a signature is valid, and the refusal of a save
  that would break one is [above](#saving-after-a-signature).

## What it costs

Enumerating reads a few kilobytes at each revision's last section: on EU DSS's sheet of 50 revisions, it adds about
a quarter to what opening the document costs. Opening a revision reads its own index and catalog. Comparing reads the
objects whose entries differ. Listing the signatures walks the field tree once and lexes each dictionary in a window of
8 KB, grown eightfold while the dictionary runs past it — 64 KB for a common CAdES signature value. Classifying the changes after a signature compares its signed revision with the newest, as comparing
does, then walks the newest revision's form, annotations, security store and metadata once. `RevisionBenchmarks`
measures enumerating, opening, comparing and classifying, and the figures the milestone's budgets hold are in the
[project status](/project/status).

Enumerating, comparing and classifying take a cancellation token and report their progress, under stages of their own
([Cancellation and progress](cancellation-and-progress.md)); the codes they report are in
[Diagnostics](../reference/diagnostics.md).
