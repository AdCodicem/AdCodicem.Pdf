# 9. A dependency-free core plus satellites

Date: 2026-09-12

## Status

Accepted. Amended by [64](0064-every-service-is-an-interface-and-an-implementation.md) on 2026-12-12: the core
is two packages, `AdCodicem.Pdf.Abstractions` and `AdCodicem.Pdf`, the second depending on the first at exactly its own
version; and by [65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) on 2026-12-13: both may depend on the
runtime contracts of `AdCodicem.ValueObjects`.

## Context

A consumer who only manipulates PDFs should not pull in AngleSharp or a native binary.

## Decision

See the package table in `architecture.md`.

## Consequences

Recorded so the choice is not silently revisited.

---

Recorded as `D08` before this project adopted Architecture Decision Records; the identifier still
appears in commit messages and in `CLAUDE.md`.
