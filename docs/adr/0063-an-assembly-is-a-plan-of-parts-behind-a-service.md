# 63. An assembly is a plan of parts, behind a service; page edits wait for the save

Date: 2026-12-12

## Status

Accepted on 2026-12-12, the day M06 opened, when the maintainer read this record. The maintainer decided that day, through questions put when the milestone
opened, each answered with the recommended option: the assembly is a service, as repair is (ADR 62), and this record is
written; a document's pages are edited through `PdfDocument.Pages`, the edits waiting for the save. To be implemented by
M06's slices 2 and 11; explained in `docs/website/docs/concepts/merge-fidelity.md` and `docs/website/docs/concepts/pages.md`.
Accepting it, the maintainer made its first point a rule for the whole library: every service is an interface and an
implementation, never a static class, so that a container injects it and a caller's test substitutes it. The services
already written are brought to that shape by their own change.

Amended on 2026-12-17, by the maintainer's decision, after the review of M06 (`docs/reviews/M06.md`, R-05): the plan
holds the parts' page counts, and a refusal throws from `Analyze`; the merges' analysis, and with it the collisions and
their resolution, runs inside `Write`, one part open at a time, as the maintainer chose on 2026-12-15.

Amended on 2026-12-17, by the maintainer's decision, after the review of M06 (R-07): the write reports `Writing`, the
stage a save reports, not a `Merging` stage of its own.

## Context

M06 composes one document from several — generated pages and third-party PDFs — and edits the pages of one. Its milestone
file first drew a facade, `PdfAssembly`, a mutable object whose `Add` took the parts in order before an `Analyze` and a
`WriteAsync`. M05 settled meanwhile how the library exposes an operation that decides, then writes: a service holding
only its options, an immutable plan the caller can read and narrow, and a report (ADR 62). The maintainer prefers that
shape, which a container registers once and a test substitutes.

Editing one document's pages is the other half. ADR 59 already put every edit into a change set the save writes, as a
full rewrite or an incremental update, under M04's write guard on signed documents (ADR 60). A second way to write a
document, beside `Save`, would duplicate both.

## Decision

- **A service.** `IPdfAssembler.Analyze(parts, progress, token)` returns a `PdfAssemblyPlan` and writes nothing;
  `IPdfAssembler.Write(plan, output, progress, token)` writes the volume into a stream, or a path, and returns a
  `PdfOperationReport`; `WriteAsync` does the same for a stream that is written asynchronously. `PdfAssembler` implements
  it, its `PdfAssemblyOptions` given at construction — the field-collision, signed-part, certified-part and structure
  policies, the page-label plan, deduplication, the output version (ADR 40), the document identifier, dates and metadata
  the caller supplies, the viewer preferences and which part is the base. It holds no other state: one instance serves
  any number of threads and registers as a singleton (D07).
- **Parts are values.** A `PdfAssemblyPart` names its source — a path, a stream factory, or an open `PdfDocument` the
  caller keeps — and its `PdfAssemblyPartOptions`: page ranges, title, outline placement, labels. The list of parts is the
  caller's, in plan order; nothing accumulates in the service.
- **The plan is immutable, and read before a byte is written**: per part, its page count in its source and in the output.
  `Analyze` reads each part's signatures and the version it needs, and a part the signature policies refuse throws
  there, before a byte is written. The merges' analysis — the name trees' keys, the fields' names, the outline, the
  labels, the catalog's keys — runs inside `Write`, each part opened for it then again for its copy, so that one part is
  open at a time (amended 2026-12-17); the collisions it finds are resolved and reported there. A plan applies to the sources it was made from: `Write` refuses one whose sources changed
  since `Analyze`, as far as it can tell — a file's length and modification time, a document's change set.
- **One report for every operation on existing documents.** `PdfOperationReport` lists entries — a code, the part or
  document, the page or object, a message —, counts them by code and serializes to stable JSON. M06's page edits and
  assembly return it, and so will M07's, M09's, M11's and M16's operations. Its codes are `assembly.` and kebab case,
  disjoint from the reader's diagnostic codes and the validation's rule identifiers.
- **Page edits wait for the save.** `PdfDocument.Pages` is a `PdfPageCollection`: it lists the pages, and its edits —
  insert a blank page or pages from another document, remove, move, rotate — go into the document's change set as
  `SetObject` does. `Save` writes them, as a full rewrite or as an incremental update, under M04's write guard, and its
  result carries the operation report of what the edits dropped. `Extract` gives pages to a new document through the
  assembler. Inserting pages from another document is a two-part assembly, sharing its copier and every policy.
- **ADR 61 holds**: a token checked per object, progress under `Analyzing` and `Writing` (amended 2026-12-17), both
  counted in pages.

## Rejected alternatives

- **The facade the milestone file first drew**, `PdfAssembly` with `Add`: a mutable object whose state a caller shares by
  accident, which a test cannot substitute, and a second shape beside repair's for the same kind of operation.
- **Static methods**, `PdfAssembly.Merge(…)`: nothing to register, nothing to substitute, and options repeated at each
  call (ADR 62's reasons).
- **A separate page editor**, a service producing a plan of page edits and writing a new file: it would leave a document's
  edits outside its change set, write it by a path the write guard and the incremental update do not take, and make a
  rotation of one page a copy of the whole document.

## Consequences

- A caller shows a merge's plan before running it, and keeps the report beside the volume.
- `PdfDocument` gains `Pages`, and its change set learns page edits, which the incremental writer writes as changed
  page-tree nodes and pages only.
- `PdfOperationReport` is public from M06 and grows with each later milestone's codes; `PdfRepairReport` stays as ADR 62
  shaped it.
- The milestone file's design is updated to these names; its catalog table, policies and acceptance do not change.
