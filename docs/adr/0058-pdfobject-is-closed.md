# 58. `PdfObject` is closed

Date: 2026-12-06

## Status

Accepted on 2026-12-06, by the maintainer, settling [#483] before M03's writer depends on the object model: "`PdfObject`
becomes `closed`".

## Context

`PdfObject` is the base of the ten COS types — null, boolean, integer, real, name, string, array, dictionary, stream
and reference —, a public `abstract class` whose constructor is `private protected`, every subtype sealed in the core.
No other assembly can derive from it: the set is closed in fact, and ISO 32000 adds no object type (its eight basic
types — integer and real counted as one — and the indirect reference have stayed the same since PDF 1.0).

C# 15's `closed` modifier states that set in the type itself. The compiler then knows every subtype, and a `switch`
over a `PdfObject` that names each one is exhaustive without a discard: the consumer's and the library's own. Seven of
the library's switches ended in `_ =>`, standing for the cases they did not name — a reference, null, a stream —, so
that a new kind would have fallen silently into whatever their last arm said.

The move to `net11.0` (ADR 56) and M03's opening left the type `abstract`, as the maintainer chose on 2026-11-30 and
again on 2026-12-06, to decide before 1.0, since the modifier is a public shape: a stable release that ships it closed
makes adding a kind a break for every consumer's exhaustive switch.

## Decision

**We will declare `PdfObject` `closed`.** The library's switches over it name their last cases rather than end in a
discard, so that adding a kind fails the build where it is not handled; the object model's reference page says a
consumer's switch is exhaustive.

## Rejected alternatives

- **Keep it `abstract`.** Nothing would break the day a kind is added, but nothing would say where it is unhandled
  either, in the library or in a consumer: every switch keeps a discard, which takes the new kind for whatever its arm
  says. The set has not changed in thirty years, and the private constructor already forbids a subtype outside the
  core.

## Consequences

- A consumer's `switch` over a `PdfObject` that names the ten types is exhaustive, with no `_` arm and no warning.
- `closed` adds no member and removes none: a consumer that derived nothing — no consumer could — compiles as before,
  a switch with a `_` arm included. The type is still `abstract` in metadata, marked with `IsClosedTypeAttribute`,
  which names the ten subtypes; no stable release precedes it, so package validation has no baseline to hold it to.
- Adding an object kind is a break: every consumer's exhaustive switch warns that it is no longer exhaustive (CS8509),
  an error where warnings are errors. Reopening the decision after a stable release — removing `closed` — is a break
  too, in the other direction: those switches warn that they are no longer exhaustive. Either needs a major version.
  What would reopen it is a new COS type in ISO 32000, which no revision has brought.

[#483]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/483
