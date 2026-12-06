# 58. `PdfObject` is closed

Date: 2026-12-06

## Status

Accepted on 2026-12-06, by the maintainer, settling [#483] before M03's writer depends on the object model: "`PdfObject`
becomes `closed`".

## Context

`PdfObject` is the base of the ten COS types — null, boolean, integer, real, name, string, array, dictionary, stream
and reference —, a public `abstract class` whose constructor is `private protected`, every subtype sealed in the core.
No other assembly can derive from it: the set is closed in fact, and ISO 32000 adds no object type (its eight basic
types and the indirect reference have stayed the same since PDF 1.0).

C# 15's `closed` modifier states that set in the type itself. The compiler then knows every subtype, and a `switch`
over a `PdfObject` that names each one is exhaustive without a discard: the consumer's and the library's own. Seven of
the library's switches ended in `_ =>`, standing for the cases they did not name — a reference, null, a stream —, so
that a new kind would have fallen silently into whatever their last arm said.

ADR 56 left the type `abstract` on the move to `net11.0`, to decide before 1.0, since the modifier is a public shape: a
stable release that ships it closed makes adding a kind a break for every consumer's exhaustive switch.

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
  and package validation sees no break. The type is still `abstract` in metadata, marked with
  `IsClosedTypeAttribute`, which names the ten subtypes.
- Adding an object kind is a break: every consumer's exhaustive switch stops compiling. Reopening the decision after a
  stable release — removing `closed` — is a break too, in the other direction: those switches warn that they are no
  longer exhaustive. Either needs a major version. What would reopen it is a new COS type in ISO 32000, which no
  revision has brought.

[#483]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/483
