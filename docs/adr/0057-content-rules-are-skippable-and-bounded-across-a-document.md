# 57. Content rules are skippable, and bounded across a document

Date: 2026-12-03

## Status

Accepted on 2026-12-03, by the maintainer, during M02's fourth slice
([#60](https://github.com/AdCodicem/AdCodicem.Pdf/issues/60)): the option, its default, the profile's list and the report's
list settled on 2026-12-02, the guard's shape and default on 2026-12-03. Implemented by `PdfValidatorOptions.IncludeContentRules`,
`ValidationProfile.ContentRuleIds`, `PdfValidationReport.SkippedRuleIds`, `PdfReaderLimits.MaxContentCheckLength` and
`StreamDataCheck`, and documented in `docs/website/docs/reference/validation.md`.

Amended on 2026-12-05 by the maintainer, after M02's review (R-03): the streams an encrypted document's content rules
leave unread are reported, where the decision first passed over them in silence ([#591]).

## Context

Until slice 4 the validator read objects only: no rule decoded a stream, and what a validation cost followed the
document's index (ADR 36, [#168]). M02's specification asks the stream rules to say whether a stream's filters decode
its data, and says that rules needing content say so and the caller can leave them out.

Decoding every stream reachable from the trailer changes two things. Its cost follows what the streams decode to, not
the index: the corpus's 1,000-page journal decodes 5.4 MB of content, a 63 MB topographic map 518 MB. And it opens a new
surface to a hostile file: each stream may decode to `MaxDecodedStreamLength` (256 MB), and a file of a few megabytes can
hold thousands of such streams, or name the same data for thousands of stream objects; no bound of the reader's covers
their sum, because no read of the reader's decodes them all.

## Decision

- A rule says whether it decodes stream data (`IValidationRule.ReadsContent`). The structural profile's content rules are
  `stream.data-lost`, `stream.data-malformed` and `stream.checked-in-part`; `ValidationProfile.ContentRuleIds` lists them.
- `PdfValidatorOptions.IncludeContentRules`, true by default, runs them. Left out, they read no stream data, and the
  report names them in `PdfValidationReport.SkippedRuleIds`, so that a report never passes for a check it did not make.
- What the content rules read and decode across one document is bounded by a guard, `PdfReaderLimits.MaxContentCheckLength`,
  1 GB by default, `int.MaxValue` bounding nothing (ADR 34): the encoded bytes each stream reads and the bytes each of its
  filters decodes — a step before the last, which the last may decode to nothing, included —, counted together, weighed before each stream. Once it is spent, the streams left are not checked; the guard reports
  `limit.content-check` once, or throws under `ThrowOnLimit`, and `stream.checked-in-part` says from which stream on.
- The content rules judge a decoding by what the filter pipeline reports of it, into diagnostics of the check's own, so
  that a stream's damage is judged whatever an earlier decoding reported in the document's ([#144]); and the output of a
  last Flate step that no predictor reads is counted rather than kept, so that checking a document holds none of what its
  streams decode to.
- An encrypted document's stream data waits for decryption (M16): the content rules do not decode it, and one
  `stream.checked-in-part` finding says how many streams they left so, from which object on (amended on 2026-12-05,
  [#591]).

## Rejected alternatives

- **Off by default.** Validation would stay as cheap as before, but the default report would never say that a stream
  does not decode, which is what a caller ingesting third-party files most needs; the option exists for the caller who
  wants the cheaper check.
- **A bound relative to the file's length**, as `MaxRebuildReadPasses` is: it follows the file, but a small valid file
  whose streams compress well — a blank scan, a long table — reaches it, and its meaning is harder to state.
- **A bound in `PdfValidatorOptions`**: a guard a valid file can reach belongs with the others, reported under its own
  `limit.*` code and lifted where every other guard is (ADR 34).
- **Counting decoded bytes only**: data that decodes to nothing — white space under ASCIIHex, a Flate stream that fails
  at its first byte — would cost its reading for free, and a file naming the same 256 MB of such data for thousands of
  streams would read it as many times.

## Consequences

- A default validation decodes every reachable stream that has no image filter, and costs time in proportion to what they
  decode to: the journal's 1,000 content streams add 2.6 MB of allocation and none of what they decode to — the ASCII85
  step before each Flate step hands it its decoded data, about 1 KB a stream; the budget its test holds goes from 6 MB to
  8 MB.
- The guard is an `int`, as every other guard and `PdfLimitExceededException.Limit` are: 2 GB is the most it bounds, and
  a validation that must decode more lifts it to `int.MaxValue`, which bounds nothing.
- A stream begun within the bound is decoded whole, under `MaxDecodedStreamLength`: a validation counts at most the
  bound and a few times that one — a chain's filters before the last share one, the last keeps its own, and data whose end
  a guard hides is decoded again —; the work behind a count is a small constant times it, Flate reading data that faults
  up to three times.
- What is read before validating still changes nothing (ADR 50): the content rules decode the streams the object graph
  walked, in the order of their numbers, and judge each decoding afresh.

[#144]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/144
[#168]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/168
[#591]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/591
