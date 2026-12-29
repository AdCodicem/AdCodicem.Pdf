# 60. A signed document's full rewrite is refused unless the caller insists

Date: 2026-12-06

## Status

Accepted on 2026-12-06, by the maintainer, with M03's save API ([#601]): the exception, the option and its default were
settled with the API sketch of `docs/milestones/M03.md`, *The public API settled on 2026-12-06*. Implemented by
`PdfSignatureInvalidationException`, `PdfSaveOptions.AllowInvalidatingSignatures`, the diagnostic code
`write.signature-invalidated` and the internal `SignatureFinder`, and documented in
`docs/website/docs/reference/saving.md`. Amended on 2026-12-07 by slice 6 ([#604]), which adds the incremental update:
*Updates*, below; and on 2026-12-08 by [#667], M03's review (R-23), which counts a `/ByteRange` of more than two pairs:
*Ranges of more pairs*, below. Amended on 2026-12-08 by M04's slice 5 ([#709]), on the maintainer's decision: the
refusal, the option and the exception stand as decided; which fields and dictionaries count as signatures is written
once, in the XML documentation of `PdfDocument.GetSignatures`, whose walk the refusal uses, and its defenses in
`docs/threat-model.md` (*Signatures*), no longer here. Amended on 2026-12-09 by M04's slice 9 ([#704]), on the
maintainer's decision of 2026-12-08 that the refusal names what it breaks: *The write guard*, below. Amended on 2026-12-29
by M09's slice 4, which makes the option one value of a policy: *The policy of a save*, below.

## Context

A signature covers the bytes of the file it signed, named by its `/ByteRange` (ISO 32000-1, 12.8.1). A full rewrite
renumbers the objects and writes every byte anew: whatever it keeps of the content, each signature it carries over
covers bytes that are no longer there, and every validator reports it broken. An incremental update appends a revision
and leaves the signed bytes as they are, which is how ISO 32000 expects a signed file to change (slice 6).

The library's callers assemble case files, many of whose pieces are signed — a notice, a contract, a court decision.
Saving such a file in full by accident, because `Save` defaults to a full rewrite, would break what the file is worth,
silently if nothing said so. Yet a caller may want exactly that: a copy whose signatures need no longer hold, or a file
whose signatures were broken already.

## Decision

- A full rewrite looks for signatures before it writes a byte, in the file as it was read, whatever the change set
  holds: a rewrite invalidates what signs the file's bytes, whether an edit took its field out of the form or not, and a
  value of the caller's signs none of them. It looks at the signatures `PdfDocument.GetSignatures` lists — the walk is
  the same, documented there —, and counts those whose `/ByteRange` is pairs of integers, two pairs or more (*Ranges of
  more pairs*), and every entry of the catalog's `/Perms`: a signing tool's placeholder signs nothing.
- Where it finds one, it throws `PdfSignatureInvalidationException`, a `PdfException`, whose message counts them, names
  the first, and names `PdfSaveOptions.AllowInvalidatingSignatures`; nothing is written.
- With `AllowInvalidatingSignatures`, false by default, the rewrite proceeds and reports each signature it breaks as
  `write.signature-invalidated`, a conformance loss, in `PdfSaveResult.Diagnostics`, one diagnostic each, naming the
  field's object or the `/Perms` entry.
- The detection is internal and minimal: M04 makes signatures a public model, and classifies an update's changes against
  their permissions.

## Updates

Amended on 2026-12-07 with `PdfSaveMode.Incremental` ([#604]):

- An incremental update looks for no signature and refuses none: it copies the file byte for byte and appends a revision,
  so every `/ByteRange` covers the bytes it covered, and each signature then covers its own revision, not the whole file —
  which is how ISO 32000 expects a signed file to change. `AllowInvalidatingSignatures` does not concern it.
- The refusal's message names `PdfSaveMode.Incremental` as the save that keeps the signatures, and the option as the way to
  rewrite all the same.
- Whether the revision's changes are ones a signature's `DocMDP` or `FieldMDP` permissions allow is not judged: M04
  classifies them, and adds that guard to the update. Until then an update may make a change a certification forbids,
  which a validator reports, never a signed byte it moves. (Superseded by *The write guard*, 2026-12-09.)

## Ranges of more pairs

Amended on 2026-12-08 with [#667], from M03's review (`docs/reviews/M03.md`, R-23). The maintainer's standing instruction
for M03 — take the recommended option where several are open — chose it; it was not answered live.

- A signature dictionary signs bytes when its `/ByteRange` is integers, an even count of four or more: ISO 32000-1,
  Table 252, defines an array of pairs, each a byte offset and a length, and a signature over three ranges or more
  signs bytes a full rewrite moves as surely as one over two. Four integers, the rule of the decision above, missed it:
  such a signature was not found, and a default full rewrite broke it without the refusal.
- An odd count, fewer than four, or an element that is not an integer — a name, a real, an indirect object that holds no
  integer — still signs nothing: a placeholder, or a range no validator could check.
- No known file holds a range of more pairs; the rule follows the specification, not the corpus. Each element is read
  once, an indirect one kept by its number, as before: the count the parser read bounds the reads.

## The write guard

Amended on 2026-12-09 with M04's slice 9 ([#704]):

- Before an incremental update writes a byte, its change set is classified as if it were the next revision, against each
  signature that closes a revision. This is the classification `PdfDocument.ClassifyChanges` makes of a later revision,
  by the same classifier (`ChangeClassifier`), applied to the file as the update leaves it — the revision built whole,
  read after the file's own bytes before any is written —: a permission broken there that the same object did not
  already break before the update is the update's (amended on 2026-12-09 with [#738]). A change a certification's DocMDP
  permission or a field lock forbids refuses the update with `PdfSignatureInvalidationException`, nothing written.
- The objects the update writes of its own — the metadata a plan brings in step — are judged with the edits.
- The exception names the signature's field and the permission broken (`FieldName`, `Permission`), beside its message. A
  full rewrite leaves both null: it breaks the bytes every signature covers, not a permission.
- With `AllowInvalidatingSignatures` the update is written, and each permission it breaks is reported as
  `write.signature-invalidated`, a conformance loss, one report per signature and permission.
- Only what the update would append is judged: a change an earlier revision made is not this save's. An empty change set
  is never refused. A signature the classification cannot judge refuses nothing: the document encrypted, its history not
  reliable, or the signature's coverage undecidable. An update moves no signed byte, and `ClassifyChanges` says why it
  did not judge.
- The check is the internal `PdfDocument.WouldBreakSignatures`, which M05, M06 and M09 make before they write.

The first and third bullets of *Updates* are superseded: an update with changes now looks for signatures, and
`AllowInvalidatingSignatures` concerns it.

## The policy of a save

Added on 2026-12-29 with M09's slice 4 ([ADR 74](0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md)), as the maintainer settled:
the boolean `PdfSaveOptions.AllowInvalidatingSignatures` is now one of the three values of `PdfSaveOptions.Signatures`, a
`PdfSignaturePolicy`. `ProtectSignatures`, the default, is the boolean left false; `AllowInvalidatingSignatures` is it set;
`RefuseSignedDocuments` refuses any change of a signed document, one its signatures allow included. The rest of this record holds.

## Rejected alternatives

- **Rewriting with a diagnostic only.** The default would break signatures without the caller deciding to, and a
  diagnostic in a result the caller may not read is not a decision: invariant 7 asks a loss to be explicit, not merely
  recorded.
- **Switching to an incremental update by itself.** The caller asked for one thing and would get another, whose output
  — the whole original plus a revision — differs in size and in what it keeps; and until slice 6 there is no update to
  switch to.
- **A save mode of its own, `FullRewriteInvalidatingSignatures`.** It ties a permission to a mode, where slice 6's update
  needs none; an option says what the caller consents to, whatever the mode.
- **Counting one diagnostic for all signatures.** A caller who allowed the loss still needs to know which signatures it
  lost, the usage rights a viewer will refuse among them.

## Consequences

- `Save` of a signed document throws under the default options: a caller saving third-party files in full handles the
  exception, or sets the option knowingly.
- The look costs a walk of the field tree before the first byte is written, bounded by the fields the file holds, as
  `docs/threat-model.md` (*Signatures*) says. It runs within the save's walk of the document, whose object streams
  decoded again are bounded as the rewrite's are.
- Slice 6 added `PdfSaveMode.Incremental`, which the refusal's message names as the save that keeps the signatures
  (*Updates*).

[#601]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/601
[#604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/604
[#667]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/667
[#709]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/709
[#704]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/704
[#738]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/738
