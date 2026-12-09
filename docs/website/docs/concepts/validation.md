---
title: Validation
sidebar_position: 4
description: What validation answers that reading does not, where the line between a warning and an error lies, and how the Arlington model is used.
---

# Validation

Reading answers "can I get at this document?". Validation answers another question: **is it sound?** The
reader opens damaged files and works around what it can; the validator says what is wrong with a file,
whether or not the reader could work around it — the verdict you want before accepting a third-party
document into your system. [Validate a document before accepting it](../guides/validate-a-received-document.md)
shows how; the [reference](../reference/validation.md) describes the report, and
[Validation rules](../reference/validation-rules.md) every rule.

:::info What the structural profile checks

Validation arrived rule by rule, in the order the [M02 milestone](/project/milestones/M02) gave, and its rules are
all there: the structural profile checks the file's **structure and cross-references** — its header, `startxref`, its
trailer, each cross-reference section and each entry of its index —, the **objects** its trailer reaches —
references to objects the file lacks, `endobj`, names, and each object's **shape** against the Arlington PDF Model —,
its **page tree**, its **streams** and what they decode to, its **annotations and destinations**, its **metadata**, its
**security** dictionary and its **fonts** — and, from the [M04 milestone](/project/milestones/M04) on, its
**signatures**: each byte range and the gap it leaves, whether it covers a whole revision, a placeholder never signed,
the permissions a certification or a lock declares, and the later changes they forbid or nothing explains
([Revisions and signatures](revisions-and-signatures.md)). It says what a signature covers, never whether it is valid.
The PDF/A and PDF/UA profiles come later, with their own milestones.

:::

## Findings are not diagnostics

`PdfDocument.Diagnostics` is the reader's account of what **it did** to read the file: a repair, a limit
reached. A finding is the validator's verdict on **the file**. They have separate types, separate
severities — the reader's `Repair` says what it did, not how wrong the file is — and codes that never
collide: no rule identifier is ever a diagnostic code. A rule may base its verdict on what the reader
noticed; the rules table says when one does.

## Where a warning ends and an error begins

What separates a warning from an error is whether the file reads as it was written
([ADR 45](/project/adr/a-findings-severity-says-whether-the-file-reads-as-written)), which the validator checks
against what the reader did rather than guesses about other readers. An error means the reader cannot vouch that it
reads what was written: it rebuilt the index by scanning the file, lost part of it, or chose what the file does not
designate. A warning means the file breaks the specification and is read all the same, as it was evidently meant.

It errs toward `Warning`: a validator that calls sound files broken teaches its users to ignore it. Output from
Chromium, LibreOffice, Word and the other producers in the test corpus earns no error; some of it earns a warning —
Microsoft Print to PDF names the line feed before each object as its offset, and Word's hybrid files miscount a
`/Size` —, which every reader reads past.

## A report you can rely on

Rules run in the profile's order, and findings are kept in the order they were found, so two validations of the same
document give the same report, whatever was read in between (see [Reading, limits and
exceptions](#reading-limits-and-exceptions) for the exceptions): it can be stored, compared and asserted on. Each
rule reports at one severity, always, and its identifier is public API, so that a filter written against it keeps
working.

The report is bounded. A hostile file can have a fault in every object; a report that kept every finding would let
the file decide how much memory validating it takes. It keeps a fixed number, and still counts every one. What builds
the report is bounded alike: the validator writes no finding the report has no room for, and only counts it, so that a
fault in each of a million objects costs a count rather than a sentence, and the report holds the findings a report of
every one would have begun with
([#168](https://github.com/AdCodicem/AdCodicem.Pdf/issues/168)).

## Profiles

A profile is an ordered set of rules with a name and a version. The structural profile holds the rules that apply to
any PDF, whatever it claims to conform to, and lives in the core package, with the validator
([ADR 36](/project/adr/validation-lives-in-the-core-conformance-in-a-satellite)). Conformance — PDF/A, PDF/UA — is a
profile too, and comes with its own package, since what it checks only matters to documents that claim it.

Some rules read content: the structural profile's `stream.data-lost`, `stream.data-malformed` and
`stream.checked-in-part` decode every stream the trailer reaches, to say whether its filters decode it, and
`signature.forbidden-change`, `signature.unexplained-change` and `signature.checked-in-part` classify the changes after
each signature, which may decode a stream a later revision rewrote. They cost what
the streams decode to, rather than what the index holds, so they can be left out, and a report says which rules it
skipped; what they decode across a document is bounded by a reader guard of its own
([ADR 57](/project/adr/content-rules-are-skippable-and-bounded-across-a-document)). Every other rule reads objects
only, and a stream's length is judged from what the reader found as it read the object, without its data.

## Object shapes: the Arlington PDF Model

Four rules check every object the trailer reaches against the
[Arlington PDF Model](https://github.com/pdf-association/arlington-pdf-model), the PDF Association's machine-readable
description of every object ISO 32000 defines — each key, its types, whether it is required, the versions that bring
it in and deprecate it: whether a key the object's type requires is missing, whether a value has a type its key
allows, whether a `/Type` or `/Subtype` is one the model lists, and whether a key is deprecated in the version the
file declares ([ADR 44](/project/adr/object-shape-rules-generated-from-the-arlington-model)).

Each object is given its type in the model by how it is reached — the catalog's `/Pages` is the page tree's root, a
page's `/Annots` holds annotations, whose `/Subtype` says which — and is checked once; one whose type the file leaves
ambiguous is not checked, rather than judged against a guess. The rules are
**version-aware**: a key is required, or deprecated, as of the version the file declares, which `PdfDocument.Version`
gives — its header's, or its catalog's `/Version` when that is later. A file that declares no version — its header
names none, whatever its catalog says — or one the model does not describe, such as 1.8, from its header or from its
catalog, is not judged on what depends on one.

The model describes ISO 32000-2. Where it asks more than ISO 32000-1, the version nearly every file declares, the
library follows ISO 32000-1: such rows are overridden by name, each with the words of the specification that justify
it, and what a file breaks that ISO 32000-1 does require is reported. Where a page tree rule already reports a fault,
these four say nothing more of it: one fault, one finding. Each fault is reported once per type and key, at
the first object, with how many objects have it — a thousand structure elements without `/P` are one finding, not a
thousand. The [rules table](../reference/validation-rules.md#object-shapes-from-the-arlington-pdf-model) lists the
overrides, and what these rules leave unchecked for now.

The model is compiled into the library as static tables, at a pinned commit: nothing is read from disk, and the tables
cost no allocation to look up. Its notice, under the Apache License 2.0, travels in the package's `NOTICE` file.

## Reading, limits and exceptions

The validator reads through the document you give it, lazily, once it has done what the next paragraph says: its
rules read only what they inspect, what they resolve joins the document's cache — the cross-reference rules' own reads
aside, below —, and anything the reader notices on the way joins `document.Diagnostics`.

It does one thing first, before any rule. A read can make the reader rebuild its index: when the index is
incomplete because the file is damaged, or when an entry places its object where neither its offset nor the 512 bytes
either side of it hold its header. If some read still could, the validator has the reader rebuild the index then, as
that read would have; to find out, it reads the header each entry written directly in the file places, or looks for
it nearby as a load would, and nothing of any object's body. A header that runs past the reader's
[object limit](reader-limits.md) is taken as a read takes it: reported under `limit.object` and looked for nearby, or,
for a document opened to throw on a limit, left to the read that reaches it. What reading the headers consumes — the
bytes crossed up to each decision, past the first 64 of each, and every byte read past a run an entry skips — is twice
the file's length at most, which a valid file's headers, distinct bytes, never reach: past it, the validator rebuilds the index rather than read on. A run of white
space is crossed once, the entries placed inside it, or that reach it, reading on from its end, as blocks of zeros a
fault left would otherwise be read again for each — sixteen runs remembered at most, the longest kept, so that entries
placed in more blocks than that cross the shorter ones again, and may spend what reading the headers may consume. A rebuild costs a whole read of
the file, even when no rule would have reached the damage. No rule then reads part of the document before a rebuild and part
after it, and a document gives the same report whatever you read before validating it — nothing, every object, or a
previous validation.

Six things change the report from one validation to the next. One is changing the document yourself: the validator
validates it as you changed it. Another is a document opened to throw on a limit ([`ThrowOnLimit`](reader-limits.md))
whose rebuild before the first rule reaches one: the rebuild throws once, in the first validation, with the index
whole; a later validation reads that index, and throws only where its rules read what the limit cut or left out, as
any read under `ThrowOnLimit` does. A third is a call to `ClassifyChanges` before the validation: the changes it
classified are kept, and the signature rules reuse them without spending
[`MaxSignatureClassifications`](../reference/reader-limits.md) or `MaxContentCheckLength` on them, so the signatures
those bounds leave unjudged — `signature.checked-in-part` — can differ
([#741](https://github.com/AdCodicem/AdCodicem.Pdf/issues/741)). The last three are files crafted for it, or the thread. In one, where a damaged
stream's data is taken to end can still depend on which stream was read first
([#138](https://github.com/AdCodicem/AdCodicem.Pdf/issues/138)). In another, one of the library's walks reaches
[`MaxObjectStreamDecodePasses`](../reference/reader-limits.md), whose cut depends on what the reader kept before the
walk began. In the last, the thread has little stack: the reader's stack probe cuts sooner, even with nothing read
first, and so does the validator's own, which it asks before each level of its walk of what an object stream's decoding
reads; what it has no room to load reads as null, reported under `limit.nested-loads`
([#312](https://github.com/AdCodicem/AdCodicem.Pdf/issues/312)). A load past the reader's nesting no longer makes the
report depend on what was read before: what a read kept serves a later one only where it would read the same
([#163](https://github.com/AdCodicem/AdCodicem.Pdf/issues/163)). Nor does a value an object stream's decoding reads
that a stream on a loop holds: the probe of the file's index reads it as null, as the walk of the streams' dependencies
does ([#313](https://github.com/AdCodicem/AdCodicem.Pdf/issues/313)).

The cross-reference rules read where each entry of the file's index places its object as a load reads it, and decide
what a load would find there as settling decides it, through one function of the reader — a few dozen bytes of its
header in a sound file, never its body —, and each object stream once, without keeping it, or once more when the file's
index places some of its objects and only an index the reader rebuilt others, or that index serves elsewhere some the
file's places. An entry outside the file is looked
for near its offset, as a load looks for it. An entry whose header runs past the reader's object limit, or that they had
not decided once reading the headers had consumed twice the file's length, is said not checked rather than broken. They judge the rows as the file
wrote them, not as the reader corrected them, and read each object stream where the file's own index places it,
outside the document's cache: what they find there of a definition the reader no longer serves, once a rebuild serves a
later one, is noted of no object ([#255](https://github.com/AdCodicem/AdCodicem.Pdf/issues/255)). Working out which
object streams need one another, they follow what the reader reads to decode each stream, and nothing it does not —
its length, type, count and start, then what its filters read of their parameters
([#277](https://github.com/AdCodicem/AdCodicem.Pdf/issues/277)) —, reading there too each object written directly in
the file such a value leads through, once a validation for as many of them as the document's cache holds, however many
streams share it ([#201](https://github.com/AdCodicem/AdCodicem.Pdf/issues/201)). A member of another object stream
they read through the reader, and follow, only when that stream decodes alike in every read order — decoding it, as a
first read of one of its members does, meets no member of its own, nor of a stream that does not decode alike in turn
or lies on a loop with it, no stream read again while the reader is still reading it, after a rebuild nothing the
rebuilt index places otherwise, and nothing the reader's nesting cuts —, since its decoding then gives the same
whatever was read before; a member of any other stream they take as a need, read as null, as the reader reads a member
of a stream it is still decoding, so that the verdict does not depend on what you read before validating. A loop that
closes only through the value of such a member, or through what decoding reads after it, is left to the reader to
report ([#314](https://github.com/AdCodicem/AdCodicem.Pdf/issues/314)). Which streams lead back to themselves through what
they need is worked out once, in time in proportion to the streams and what they need
([#168](https://github.com/AdCodicem/AdCodicem.Pdf/issues/168)). Of an
index the reader rebuilt, they judge, besides, an object it places in an object stream, written there as a stream — which the reader reads
as null —, where the file's own index places nothing under its number, or, where one of the reader's limits stopped the
chain short, where the part of it the reader read places nothing; the object stream is read where the rebuilt index
places it ([#161](https://github.com/AdCodicem/AdCodicem.Pdf/issues/161)), and no row the reader read would say that
object is lost. So is an object the file's own index places soundly in an object stream, that the rebuilt index lacks or
places in an object stream where it is written as a stream: the rebuild serves another definition of the stream, or
another stream ([#276](https://github.com/AdCodicem/AdCodicem.Pdf/issues/276)). When the file gave no index at all, the object streams the rebuilt index places are the ones whose
needs they work out, and whose integers written as reals they report. The other values written
elsewhere that a row's object needs — a stream's own `/Length` written as a reference, the values an object stream's
header gives as reals, a decoding parameter the trailer names — are read as any read reads them, through the index the
reader settled on.

The object and page tree rules walk what the trailer reaches, once: the page tree through its `/Kids`, and every
object a reference leads to, each walked a single time and read through the document's cache — stream
dictionaries, never stream data, which only the content rules decode. They keep what they found wrong, counted by object, a set of the object numbers
they met, and of what they have still to walk numbers rather than values: the object graph keeps the number of each
object a reference named and it has not read yet, never a value of the object that named it, and the page tree walk
keeps, of each node on its path, the `/Count` it gives and its array of kids, never the node
([#168](https://github.com/AdCodicem/AdCodicem.Pdf/issues/168),
[#201](https://github.com/AdCodicem/AdCodicem.Pdf/issues/201)). What the objects hold stays the document cache's to
keep or let go, so that a long chain of references or a deep tree holds what the cache holds. One walk holds more of a
hostile file: the arrays of kids along the page tree's path
([#311](https://github.com/AdCodicem/AdCodicem.Pdf/issues/311)). They read an object they found something wrong in
again once the walk is done, to say where in it the first fault lies, while the report has room for its finding; on the
corpus's thousand-page journal, opening it and validating it allocates about 7 MB, the content rules,
on by default, decoding its 1,000 content streams included. Pages are
counted as the tree lists
them, as qpdf counts them: a kid that is null, or that names an object the file lacks, takes the place of a page
with nothing on it. Where the index is sound and whole — the reader rebuilt it neither as the document opened nor
before the first rule —, one rule also looks at every object it holds, to name the pages the tree leaves out.

The document's [reader limits](reader-limits.md) apply to validation too. An object the reader cut at a
limit is not a fault of the file, so a rule meeting one judges nothing of what it lacks or holds, or says, as
information, that it could not check it whole, rather than calling the file broken; opening the document with a raised
limit lets it check the rest. The same holds of a value that leads to such an object: a cross-reference stream whose
`/W`, `/Index`, `/Filter` or `/DecodeParms`, or `/Size` with no `/Index`, leads to one is said not checked rather than
malformed — so is one whose `/Length`, which the chain could not read, leads to one where only that length could say
where its data ends —, unless what the values read say makes it unreadable whatever the guard hid, or data whose length the file gives, its
filters written direct, lacks the rows they declare whatever it hid — the file's, such a section read as read whole,
lacking rows, the rows it may still hold said not checked, nor the `/Size` they bear on;
a `/Prev` or an `/XRefStm` the reader follows that leads to one ends the chain there rather than naming a section not found;
a section whose rows a limit cut, or filled the index at, ends the chain too, though what it names that can name no
section whatever the limit hid — no offset, an offset outside the file, the section itself — is found as in the file
read whole
([#264](https://github.com/AdCodicem/AdCodicem.Pdf/issues/264)), and so is the `/Prev` of a stream whose value a limit
cut, or one written whole before a limit cut a trailer
([#329](https://github.com/AdCodicem/AdCodicem.Pdf/issues/329),
[#328](https://github.com/AdCodicem/AdCodicem.Pdf/issues/328)); and an
object stream whose `/Filter` or `/DecodeParms` leads to one, or to an object a limit left out of the index, is left
encoded, the objects it holds said not checked rather than lost
([#263](https://github.com/AdCodicem/AdCodicem.Pdf/issues/263)). The page tree rules take a node so cut to give what its
pages inherit, and leave its `/Count`, the value of those above it and the pages the tree may leave out unjudged; the
reader takes a catalog so cut for the catalog, as it read it — one such an object stream holds included —, rather than
look for another, and does not look for one either when a limit left the object `/Root` names out of the index.
Validation throws only for the caller's own mistakes, and for a limit when the document was opened to throw on one.
