# 60. A signed document's full rewrite is refused unless the caller insists

Date: 2026-12-06

## Status

Accepted on 2026-12-06, by the maintainer, with M03's save API ([#601]): the exception, the option and its default were
settled with the API sketch of `docs/milestones/M03.md`, *The public API settled on 2026-12-06*. Implemented by
`PdfSignatureInvalidationException`, `PdfSaveOptions.AllowInvalidatingSignatures`, the diagnostic code
`write.signature-invalidated` and the internal `SignatureFinder`, and documented in
`docs/website/docs/reference/saving.md`. Amended on 2026-12-07 by slice 6 ([#604]), which adds the incremental update:
*Updates*, below; and on 2026-12-08 by [#667], M03's review (R-23), which counts a `/ByteRange` of more than two pairs:
*Ranges of more pairs*, below. Amended on 2026-12-08 by M04's slice 5 ([#699]), which makes the walk the one
`PdfDocument.GetSignatures` lists the signatures with: `/V` is inherited as `/FT` is ([#625]), and each field and array
of kids is entered three times at most — `docs/threat-model.md`, *Signatures*.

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
  value of the caller's signs none of them. It looks at the fields of `/AcroForm /Fields` whose type, their own
  or the nearest ancestor's, is `/Sig` and whose `/V`, their own or the nearest ancestor's since [#625] — an indirect one,
  a value written direct being handed down to no kid —, is a dictionary giving a `/ByteRange` of four integers (more pairs
  count too since [#667]: *Ranges of more pairs*), walked with
  a stack of their own, each field and each array of kids entered twice at most — three times since [#699] — the corpus holds a widget that is its
  own `/Parent` —, then the dictionaries
  of the catalog's `/Perms`, signed alike, that no field holds already, the document's MDP and usage rights; a signature
  dictionary named twice is counted once. A field
  with no value, or a value whose `/ByteRange` is not four integers (since [#667], not an even count of four or more:
  *Ranges of more pairs*) — a signing tool's placeholder —, signs nothing.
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
  which a validator reports, never a signed byte it moves.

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
- The look costs a walk of the field tree before the first byte is written, bounded by the fields the file holds, each
  entered once, or twice where it was first entered not inheriting `/Sig` and later inheriting it, so that the order of
  the walk decides nothing — since [#699], a third time where it is later reached inheriting a value it had not, and a
  signature value is read twice at most, the walk keeping no dictionary; arrays of kids alike, so that fields sharing one push its entries twice at most. An indirect
  field is known by its number before it is read, so that one named again and again costs no read past its second, and
  an indirect leaf — a field's `/FT`, a signature value, its `/ByteRange`, the range's elements — is read once, what it
  gave kept by its number: the walk's reads are bounded as its entries are, whatever the reader's cache holds. It runs
  within the save's walk of the document, whose object streams decoded again are bounded as the rewrite's are.
- Slice 6 added `PdfSaveMode.Incremental`, which the refusal's message names as the save that keeps the signatures
  (*Updates*).

[#601]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/601
[#604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/604
[#667]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/667
[#699]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/699
[#625]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/625
