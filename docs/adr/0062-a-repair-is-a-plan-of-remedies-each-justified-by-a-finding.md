# 62. A repair is a plan of remedies, each justified by a finding

Date: 2026-12-10

## Status

Accepted on 2026-12-10, by the maintainer, who read the draft when M05 opened. The maintainer decided that day, through questions put when the milestone
opened, each answered with the recommended option: a repair entry point with `Analyze` and `Apply`; a dedicated, immutable
`PdfRepairOptions`; a plan the caller may narrow but not change; no `Critical` severity ([#109], recorded in ADR 45); and
that this record be written. Reading the draft, the maintainer asked for a service, an interface and its implementation,
rather than a static class: `IPdfRepairer` and `PdfRepairer`, its options given at construction. To be implemented by M05's slices; explained in `docs/website/docs/concepts/repair.md`.

Amended on 2026-12-10, by the maintainer's decision, after [#801]: in a signed file, the conservative repair's cross-reference
section lists only what differs from the signed revision.

Amended on 2026-12-10, by the maintainer's decision, after [#817] and [#818]: in a plan made for a rebuild, `Without` refuses
a remedy the full rewrite applies whatever the plan says; and `Analyze` refuses a document whose change set holds edits.

## Context

M01 to M04 built the three things a repair is made of. The reader recovers what it can from a damaged file — it rebuilds
an index it cannot follow, takes a stream's data to where `endstream` really is, closes a dictionary that lost its `>>` —
and says so in `PdfDocument.Diagnostics`. The validator judges the file as written, and each of its findings has a stable
`RuleId` (ADR 45). The writer saves a document anew or as an incremental update, refuses what would break a signature
(ADR 60), and reports what it left out.

Saving a damaged document already repairs most of it, silently: the five damaged invoices of the corpus come out of a full
rewrite with nothing for the validator to report. That is the danger M05 exists to remove. A caller who saves a received
file cannot tell what the library changed, what it dropped as unreachable, what content was gone before it started, nor
whether its signatures still hold. Repair is where a library quietly destroys data; ours must say, change by change, why
it changed something and what was lost.

## Decision

- **A plan, then its application, behind a service.** `IPdfRepairer.Analyze(document, progress, token)` returns a
  `PdfRepairPlan` and writes nothing; `IPdfRepairer.Apply(plan, output, progress, token)` writes the repaired file into a
  stream, or a path, and returns a `PdfRepairReport`. `PdfRepairer` implements it, its `PdfRepairOptions` given at
  construction as `PdfValidator` takes its options: it holds no other state, so one instance serves any number of
  threads and registers as a singleton (D07), and a caller depends on the interface, which a test substitutes. The
  decision layer stays out of `PdfDocument`.
- **Every remedy is justified by a finding.** The plan runs the structural profile (M02) over the document and gives each
  finding either one remedy or the reason it is left alone — out of repair's scope (a font, metadata, conformance: M15,
  M21), nothing a structural change can restore, or a change that would invent content. A change no finding justifies is
  not made: the plan is the whole of what `Apply` may change. A `PdfRepairRemedy` names its finding, its kind, the objects
  it changes, what it will change, what it loses, and the revision it lands in (M04).
- **The plan is immutable, and the caller may narrow it.** `plan.Without(remedy)` gives a plan without that remedy, whose
  finding the report then lists as left alone at the caller's request. Nothing adds a remedy or changes one: a caller who
  wants another change makes it through the change set, outside repair. A plan applies to the document it was made from,
  unchanged since: `Apply` refuses another document, or one whose change set moved after `Analyze`. `Analyze` refuses a
  document whose change set holds edits, which the repair's save would write with no finding to justify them: the caller
  saves them, and repairs the file saved ([#818]). A full rewrite writes every stream under the length of its data, the
  header at the file's first byte, a fresh index and trailer, each object as the reader recovered it, and null for a
  reference to nothing, whatever the plan says: in a plan made for a rebuild, each remedy it so applies is marked
  `IsInevitable`, and `Without` refuses it with `ArgumentException`, so that only the page tree's remedies can be taken out;
  a rebuild refuses a plan, made for a conservative repair, whose caller took one of them out ([#817]).
- **Two modes, conservative by default.** `PdfRepairer.Options.Mode` is `PdfRepairMode.Conservative` or
  `PdfRepairMode.Rebuild`. Conservative writes an incremental update: the file's bytes are copied unchanged and the
  remedies follow as a new revision. When the index had to be rebuilt, its cross-reference section lists every object where
  the reader found it. In a signed file, where that section names the newest signed revision by `/Prev`, it lists only the
  rows that differ from what that revision's own index gives, and writes free what that index holds in use and the rebuilt
  one does not. A row restating where a signed revision places an object would move that object, the signature's
  dictionary among them, into the repair's revision: a validator following the chain would no longer find the signature
  covering its revision ([#801]). A remedy that needs bytes to move — a junk prefix, a header past the file's start — cannot land
  in an update; the report leaves its finding alone and says that `Rebuild` would apply it. Rebuild is a full rewrite:
  objects renumbered, duplicates dropped, the index written afresh. The options also carry
  `AllowInvalidatingSignatures` and `DocumentId`, which `Apply` passes to the save.
- **A signed revision is never rewritten in conservative mode.** Every remedy names the revision it lands in. Before
  writing, conservative mode asks M04's write guard about the change set the remedies make, judged as the save would write
  it: a remedy a certification or a lock forbids is refused with `PdfSignatureInvalidationException`, unless the caller
  sets `AllowInvalidatingSignatures`, and then reported. Rebuild rewrites every revision, so it is refused on a signed
  document under the same option, as ADR 60 refuses any full rewrite.
- **Loss is never implicit.** `PdfRepairReport` lists the remedies applied, the findings left alone with their reasons,
  the reader's own repairs and the save's diagnostics, and **what was lost**: an object dropped, a reference set to null,
  a stream cut short, a page whose content could not be recovered — never a page quietly written blank.
- **No-op and idempotence are guarantees.** A conservative repair of a document with no finding to remedy writes the file
  byte for byte and an empty report. A repaired document, analyzed again, gives a plan with no remedy.
- **The caller's document is left as it was.** `Apply` makes its edits in the document's change set for the time of the
  save and takes them back after it, whether the save succeeds, fails or is canceled. `Analyze` and `Apply` follow ADR 61:
  a token checked per object, and progress under the stages they run — `Validating` for the plan, then the save's — with a
  new stage, `Repairing`, for the remedies `Apply` prepares.
- **The public surface**, in a new namespace `AdCodicem.Pdf.Repair`: `IPdfRepairer` and `PdfRepairer`; `PdfRepairPlan` (`Remedies`,
  `LeftAlone`, `IsEmpty`, `Without`); `PdfRepairRemedy` and `PdfRepairRemedyKind` (one kind a row of M05's table of
  remedies); `PdfRepairExclusion` and `PdfRepairExclusionReason` (a finding left alone, and why); `PdfRepairOptions` and
  `PdfRepairMode`; `PdfRepairReport` (`Mode`, `Applied`, `LeftAlone`, `Losses`, `Diagnostics`, the revision the remedies
  landed in); `PdfRepairLoss` and `PdfRepairLossKind`. A remedy names the revision that holds what it changes, so a caller
  sees a remedy that touches what a signature covers; in conservative mode every remedy lands in the one revision the
  update appends, which the report names.
- **Three severities suffice** ([#109]). Whether a finding is repairable is read in the plan — a remedy, or a reason it is
  left alone — not in a fourth severity, which would copy the repair's knowledge into the validator.

## Rejected alternatives

- **Methods on `PdfDocument`**, as M04's `GetRevisions` and `ClassifyChanges`. Repair composes the reader, the validator
  and the writer; on the document it would grow the one type every caller meets, and `PdfValidator` already sets the
  pattern of a separate entry point.
- **A static class, `PdfRepair`**, the first draft: nothing to register in a container and nothing a test substitutes, so a
  caller's code that repairs could not be tested without repairing a file. The service costs one allocation, once.
- **The options at each call**, `Apply(plan, output, options, …)`: a configuration outlives a call (ADR 61), and an
  instance built with its options is what a container registers.
- **Reusing `PdfSaveOptions`.** Conservative is more than an incremental save — the no-op guarantee, the remedies left
  alone that need bytes moved, the signed revisions — and most of the save's options (the cross-reference format, object
  streams, the version) mean nothing to a repair, or would let a caller ask for a normalization no finding justifies.
- **An all-or-nothing plan.** It makes "reversible by not applying it" true of the whole plan only; a caller who trusts
  the index remedy but not the page tree's could only refuse both.
- **A mutable plan**, each remedy with an `Enabled` flag: the public API is immutable by default (invariant 8), and a
  plan changed while `Apply` reads it is a race the immutable one cannot have.
- **Repairing as the reader reads**, with no plan: what the reader recovers stays a recovery for reading, reported in
  `Diagnostics`; writing it into a file is a decision the caller takes, on a plan they can read first.
- **A `Critical` severity** ([#109]): see the last point of the decision.

## Consequences

- A caller can show a plan before applying it, refuse a remedy, and keep the report beside the repaired file as the
  record of what changed.
- Every remedy needs a finding: a damage the validator does not report cannot be repaired until a rule reports it. A
  remedy added later comes with its rule, or uses an existing one.
- Conservative mode keeps signatures and external byte ranges, at the price of a larger file and of the findings that need
  bytes moved, which it leaves alone; Rebuild gives a clean file and breaks every byte offset.
- `Apply` validates the document once for the plan; the idempotence tests validate the output again. Repair costs a
  validation and a save, which the budget on the 1000-page journal holds.
- A new progress stage, `Repairing`, joins `PdfProgressStage`.

[#109]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/109
[#801]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/801
[#817]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/817
[#818]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/818
