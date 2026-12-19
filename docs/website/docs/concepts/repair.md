---
title: Repair
sidebar_position: 10
description: Why a repair is a plan of remedies, each justified by a finding; what it leaves alone and why; the conservative and rebuild modes; how loss is reported; and what a repair keeps of a signed document.
---

# Repair

A damaged PDF is common: a file cut short in transit, a cross-reference index whose offsets no longer match, a stream
whose `/Length` lies, a page tree whose counts disagree with its pages. The reader already reads past most of that damage,
and says so in `PdfDocument.Diagnostics` ([Diagnostics](diagnostics.md)). Repair is the step after: it writes a sound file,
and says precisely what it changed to get there, and what was lost.

The [how-to guide](../guides/repairing-a-document.md) shows the calls. This page explains what lies behind them. The
decision itself is recorded in
[ADR 62](/project/adr/a-repair-is-a-plan-of-remedies-each-justified-by-a-finding).

## Why saving is not repairing

Saving a damaged document already repairs most of it, silently. A full rewrite writes the objects the reader recovered,
where the reader recovered them, and a fresh index: the result validates cleanly. But nothing tells the caller what the
library changed, what it dropped because nothing referred to it, what content was already gone before it started, or
whether a signature still holds.

Repair is where a library quietly destroys data. So repair does not change anything it cannot justify, and it reports
every change and every loss.

## A plan, then its application

A repair has two steps, behind one service,
[`IPdfRepairer`](../reference/api/AdCodicem.Pdf.Repair.IPdfRepairer.md):

- **`Analyze`** validates the document under the structural profile ([Validation](validation.md)) and gives a
  [`PdfRepairPlan`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairPlan.md). It writes nothing.
- **`Apply`** writes the repaired file and returns a
  [`PdfRepairReport`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairReport.md).

Between the two, the plan can be read, shown to someone, or narrowed. A repair is a decision, and the caller takes it on
a plan they can read first.

### Every remedy is justified by a finding

The plan gives each finding of the structural profile one of two answers: a
[`PdfRepairRemedy`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairRemedy.md), or the reason the finding is left alone.
A remedy names its finding, its [kind](../reference/api/AdCodicem.Pdf.Repair.PdfRepairRemedyKind.md), the object it
changes, what it will change, what it loses, and the revision that holds what it changes.

The rule runs the other way too: a change no finding justifies is not made. The plan is the whole of what `Apply` may
change. A damage the validator does not report cannot be repaired until a rule reports it, which is why each remedy
added later comes with its rule ([Validation rules](../reference/validation-rules.md)).

### Findings past the validation's cap

A validation keeps a bounded number of findings, and counts the rest
([`FindingCapacity`](../reference/api/AdCodicem.Pdf.Validation.PdfValidatorOptions.md)). A file damaged everywhere can
have more findings than the plan sees one by one. Two remedies act on the whole document, and so are planned from the
rules the validation counted, whether or not it kept their findings: writing the index again, and deriving the page tree
again. A file whose thousand dangling references come before a page tree that lies about its count still gets its tree
derived again. Only such a remedy whose findings all lie past the cap names a finding built from the count, a finding of
its rule with no place in the file; one with a finding kept names that finding. In a signed document, an index written
again from a count is left to a rebuild: no finding says whether the faults lie in a signed revision, which an update
must keep.

A remedy for one object needs its finding: a reference nulled, a stream's length, an object reconstructed. One whose
finding lies past the cap is not applied. The plan's validation says how many findings it did not keep, and a repair of
the repaired document applies the rest. One exception: a page's array of content streams, which readers refuse with a
reference to nothing in it, is written without such references whatever the plan's findings say — every page in a
rebuild, and in a conservative repair each page or array another remedy writes again —, the page reported lost, where
the validation stopped keeping findings before it reached them. A finding it kept is the plan's to answer, as any other.
[`PdfRepairPlan.Validation`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairPlan.md) states the rule.

### What a repair leaves alone, and why

A finding without a remedy is listed with its
[reason](../reference/api/AdCodicem.Pdf.Repair.PdfRepairExclusionReason.md). The reasons draw the edge of what structural
repair is:

- **Out of scope.** A font that is not embedded, missing metadata, a broken destination, a conformance claim. Bringing a
  sound document up to a standard is not repair, and reading content is a later milestone's work.
- **Would invent content.** A page with no `/MediaBox`, a required entry that is absent. Putting it right would mean
  writing a value the file never held. A repair that invents content is a corruption.
- **Not restorable.** What the finding reports is gone from the file, and no structural change brings it back. It is
  reported as lost instead.
- **Informational.** The finding reports no fault. A page that nothing in a sound page tree reaches is the usual case:
  an incremental update often takes a page out and leaves its object behind. It is attached again only where the page
  tree is derived again anyway — and then every such page is, those past the validation's cap of findings included. It
  keeps what it inherited from the nodes above it: a light value, a media box or a rotation, is written into it, and one
  that weighs, a resources dictionary naming many fonts, once, as an object of its own that every page taking it names.
  Such a page is found in a damaged index too — one the reader rebuilt, or one an object stream it could read only in
  part leaves — among the objects that index holds, and one an update deleted is not among them. Where the rebuild cannot
  tell what an update deleted, none is looked for: where the scan met more than one classic trailer, with no chain to
  read their tables through, or where a section that frees could not be read again whole.

Where the damage to the index took part of the page tree with it — its root, a node, or a node's array of kids, whose
entry leads to nothing the reader can read — no rule of the tree's own says so: what lay below is unknown to the walk.
The pages it listed are found nonetheless, as pages nothing reaches, and the tree is derived again: the first of their
findings justifies it, and the plan attaches every one of them. Beside a lost node, the tree keeps its root and its
shape, the kid that named nothing reported as a lost page, and the pages are attached at its end, in either mode. Beside
a lost root, they are gathered under a new one, which only a rebuild does.
- **Needs a rebuild.** The remedy needs bytes to move, which a conservative repair cannot do (see below).
- **Removed by the caller.** The caller took the remedy out of the plan.

### Narrowing a plan

A plan is immutable. [`Without`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairPlan.md) gives a new plan without one
remedy, whose finding the report then lists as left alone at the caller's request. Nothing adds a remedy or changes one:
a caller who wants another change makes it through the [change set](the-change-set.md), outside repair.

Some remedies are one act, and go together. Writing the index again also writes its trailer, so the remedies that
rebuild the index, recompute `/Size`, adopt the catalog and derive `/ID` are taken out together. Deriving the page tree
again rewrites every node, so taking one of its remedies out takes out the others, and the pages it would have attached.
`Without` says which go with which.

What can be taken out depends on the mode. A conservative repair applies only what its plan holds. A rebuild writes the
file anew, and the full rewrite writes every stream under the length of its data, the header at the file's first byte, a
fresh index and trailer, each object as the reader recovered it, and null for each reference to nothing, whatever the plan
says. Taking one of those remedies out of a rebuild's plan would make the report lie, so a plan made for a rebuild marks
them [inevitable](../reference/api/AdCodicem.Pdf.Repair.PdfRepairRemedy.md), and `Without` refuses them: only the page
tree's remedies can be left out of a rebuild. A rebuild refuses, for the same reason, a plan made for a conservative repair
whose caller took one of them out.

A plan applies to the document it was made from, as it stood then. A change made to the document afterwards makes the
plan stale, and `Apply` refuses it. A change made before is refused too: `Analyze` refuses a document whose change set
holds edits, since the repair's save would write them with no finding to justify them. A caller saves its edits, and
repairs the file it saved.

## Two modes

[`PdfRepairOptions.Mode`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairMode.md) chooses how the repaired file is
written.

### Conservative, the default

A conservative repair copies the file's bytes unchanged, then appends its remedies as one incremental update
([Writing](writing.md)). Whatever depends on the original bytes survives: a signature, a reference to a byte range kept
somewhere else.

Two guarantees follow from it:

- **A sound document comes out unchanged.** When the plan holds no remedy, the output is the input, byte for byte, and
  the report is empty.
- **A repaired document needs no repair again.** Analyzed again, it gives a plan with no remedy, except those only a
  rebuild applies, and those for one object whose findings lay past the validation's cap (see above).

The price is what an update cannot do. A remedy that needs bytes to move — junk before the header, a header that does not
start the file — cannot land in an update: the report leaves its finding alone and says that a rebuild would apply it.
The same holds where the page tree's root is lost with the damage, the file lacking it or its index leading to nothing
there: only a rebuild, which writes each object afresh, gathers the pages it held. And the damaged bytes stay where they were: a stream the file was cut inside is still cut in
the original's bytes, and a tool that reads them, as qpdf does, still warns about it.

When the index has to be written again, the update appends a cross-reference section of its own, which names each
object it lists at the first byte of its header, though the file's own index named the white space before it — but the
rows of a signed revision, which it keeps as they are written, and, in a file whose white space runs on past twice its
length of reading, a header too far to reach. What it read of an object stream the damage left readable only in part
is written again in the update, each member an object of its own, so that no row it writes sends a reader into the broken
stream's data, which each reader decodes its own way — but for a member a signed revision places, whose row the
update keeps as written, still naming the broken stream: the report then leaves that stream's fault to a rebuild, and
where that leaves no fault the index answers, no index is written at all, nor anything else no applied remedy asks for.
A member one of the reader's limits cut short, or left out of the index, stays where its row places it, neither dropped
nor written again: what the reader holds of it is the limit's, and a read with the limit lifted finds it whole. Its row
then still names the broken stream, so that the stream's index fault is answered for every member but that one; a
repair under the lifted limit answers the rest. In a
signed file the update
keeps the signed revisions in the chain, so that every signature still covers the revision it signed, and lists only what
differs from the newest signed revision's own index;
[`PdfRepairReport.Revision`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairReport.md) says exactly what that section
lists and what the repaired file's history then holds. An index fault written in the bytes of a signed revision, or of an
older one, is left alone, since the chain has to keep it: only a rebuild mends it. A missing or malformed `/ID` needs no
new index: every update's trailer carries an identifier, so the update that adds one keeps the file's history.

### Rebuild

A rebuild is a full rewrite that normalizes the file: objects renumbered, duplicate definitions dropped, the index
written afresh, the objects nothing refers to left out. The output is smaller and cleaner, and every remedy the plan holds
is applied; but every byte offset changes.

## Loss is never implicit

The report lists the remedies applied, the findings left alone with their reasons, the save's own diagnostics, and
[what was lost](../reference/api/AdCodicem.Pdf.Repair.PdfRepairLoss.md): a stream's data cut short, an object read only
up to its damage, an object the index lists that could not be read at all, dropped so that what referred to it reads
`null`, references set to `null` because they named an object the file lacks — or left out, from a dictionary and from
a page's array of content streams, which lists streams only, whether the page's dictionary holds it or names it as an
object of its own, in either mode, a page the tree derived again attaches or gathers included, and an orphaned page the
repair leaves alone too —, a duplicate definition dropped, the pages readers
counted that the page tree dropped — kids that named no page, or a page listed already, a loss of their own kind, `Page` —,
unreferenced objects and leading bytes a rebuild left out. A loss that
touches one page names it: a kid the page tree loses is named by the page it held in the damaged tree, and a page that
drew with a reference to nothing by its index in the tree written, a tree derived again included; an orphaned page left
out of the tree has no index, and what it lost is counted with the other references, on no page. Content that several
pages share — a content stream, or an array of them stored as an object of its own — names the first of them.

A page whose content could not be recovered is reported as such, never quietly written blank. A repair cannot bring back
what the damage took; it can say exactly what that was.

A stream the file cuts short shows in its structure; one the file holds whole whose data does not decode is known only by
decoding it, which the analysis does by default with the structural profile's content rules. A caller who leaves them out
([`IncludeContentRules`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairOptions.md#AdCodicem_Pdf_Repair_PdfRepairOptions_IncludeContentRules))
gets a faster repair whose plan answers the findings it keeps as it would, and a report that names the rules it left out
rather than one that lists no lost stream, nor any change made after a signature, as though it had looked.

A loss is what a repair did lose, not what the mode might: a conservative repair copies the file's bytes, so a duplicate
definition the reader set aside is still in them, and is not reported as lost. What was lost is reckoned from the file
before anything is written, so that a repair that fails or is canceled while reckoning it leaves the output untouched, and
a file written always comes with its report.

A report with nothing applied and nothing lost is
[empty](../reference/api/AdCodicem.Pdf.Repair.PdfRepairReport.md), which does not make the file sound: a conservative repair
whose every remedy needs a rebuild applies nothing. `LeavesFaults` says whether the repaired file still holds an error or a
warning the repair could have answered or reported as gone — one only a rebuild applies, one whose content cannot be
restored, one whose remedy the caller took out; an informational finding reports no fault and never counts. A file that cannot be repaired fails loudly: one without a catalog has its fault reported as
lost by a conservative repair, and a rebuild, which would write a file without one, refuses with `PdfWriteException`.

## Signed documents

A signature signs a range of bytes. A conservative repair keeps those bytes and appends after them, so a signature that
was valid before is still valid after, over the same ranges.

Every remedy names the revision that holds what it changes, so a caller sees a remedy that touches what a signature
covers. Before writing, a conservative repair asks the write guard about the changes its remedies make, as the save would
write them ([ADR 60](/project/adr/a-signed-documents-full-rewrite-is-refused-unless-the-caller-insists)): a remedy a
certification or a field lock forbids is refused with `PdfSignatureInvalidationException`, unless the caller sets
`AllowInvalidatingSignatures`, and the report then records the loss. A rebuild rewrites every revision, so it is refused
on a signed document under the same option.

The signed bytes being kept is what the library vouches for, and what `pdfsig` confirms. The library's own check and
pyHanko, which judges a signature by the revisions it finds, both read each signature as covering the revision it covered
before the repair ([#801](https://github.com/AdCodicem/AdCodicem.Pdf/issues/801)).

## The caller's document is left as it was

`Apply` makes its edits in the document's change set for the time of the save, and takes them back after it, whether the
save succeeds, fails or is canceled. The plan can be applied again.

`Analyze` and `Apply` follow the library's convention for long operations
([Cancellation and progress](cancellation-and-progress.md)): a token checked as they go, and progress reported under the
stages they run, with a stage of its own, `Repairing`, for the remedies `Apply` prepares.

## How it is checked

The damaged documents of the corpus are kept beside the undamaged originals they were derived from, so that a repair is
compared with an original rather than judged by eye. Each is repaired in both modes — a signed one conservatively only —
and put to tools the library did not write, each in a container: qpdf checks the repaired file and counts its pages;
poppler counts its pages and extracts its text, compared with the original's; pyHanko and `pdfsig` read each signature
after a conservative repair.
