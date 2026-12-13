# 65. A value with a rule of its own is a value object

Date: 2026-12-13

## Status

Accepted on 2026-12-12 and 2026-12-13 by the maintainer, through his answers recorded below. Amends invariant 1
([ADR 9](0009-a-dependency-free-core-plus-satellites.md), D08, as [ADR 64](0064-every-service-is-an-interface-and-an-implementation.md)
split the core in two). Implemented by #904.

## Context

Taking up ADR 64, the maintainer asked that `AdCodicem.ValueObjects` be used where it is relevant, and allowed the
dependency everywhere, the core included (2026-12-12). The package is a Roslyn source generator: a `readonly partial
struct` marked `[ValueObject<T>]` over a primitive gets its validation, normalization, parsing, formatting, equality,
ordering, a `System.Text.Json` converter and a `TypeConverter` written at build time, with no reflection. At run time
the code it writes calls `AdCodicem.ValueObjects.Abstractions`, about 95 KB, MIT, with no dependency of its own; the
generator and its analyzers are build tools.

Four of its traits weigh on this library:

- **Its stable line is 0.x.** A stable release of ours cannot depend on a preview (NU5104 is an error here), so the
  dependency is the stable `0.3.0`; and a minor of a 0.x line may change the code its generator writes.
- **A module initializer** registers every value object of an assembly in a process-wide registry when the assembly
  loads: a few allocations, once.
- **Validation runs in `Create`.** A value built where the library parses, lays out or writes (invariant 3) must not pay
  a validation per byte, token or object.
- **A closed set of values is looked up through a `FrozenSet`**, which `SeededComparerTests` refuses in the library: a
  table a file's values key hashes through the process's seed ([ADR 52](0052-tables-keyed-by-numbers-are-dense-or-seeded.md)).

Asked which primitives to turn into value objects, the maintainer chose all the candidates (2026-12-13): the page
rotation, the page index, the version of PDF, the diagnostic codes, the operation codes and the validation rule
identifiers. He added that a page index converts to `int`, that the page collection is indexed by page index, its
`int` indexer withdrawn, and that the catalogs of constants become internal, the public API naming each code once.

## Decision

- **The core may depend on `AdCodicem.ValueObjects.Abstractions`, and on nothing else** (invariant 1, amended). The
  generator is referenced by `AdCodicem.Pdf.Abstractions` with `PrivateAssets="all"` and ships in no package; the
  contracts are a dependency of both core packages, declared as a floor (ADR 48), at the version `Directory.Packages.props`
  sets, which `ci.yml` checks in the packed nuspecs.
- **A value with a rule of its own crosses the public API as a value object**, declared in `AdCodicem.Pdf.Abstractions`:
  - `PdfPageRotation`, a multiple of 90 brought into 0 to 270, `None`, `Clockwise90`, `Clockwise180` and `Clockwise270`
    named: what `PdfPage.Rotate` gives and `Pages.Rotate` turns a page by;
  - `PdfPageIndex`, never negative, converting to `int` implicitly and from one with a cast that refuses a negative
    number: `PdfPage.Index`, every page edit, the page collection's one indexer — the collection is an
    `IReadOnlyCollection<PdfPage>`, no longer an `IReadOnlyList<PdfPage>` —, and the page of a finding's location, a
    repair's loss and an operation report's entry;
  - `PdfVersion`, a digit, a period and a digit, `Pdf10` to `Pdf17` and `Pdf20` named: what a document declares and what
    a save wrote;
  - the diagnostic codes, the operation codes and the validation rule identifiers, each a value object whose known values
    are the codes, documented there once (ADR 54); `PdfDiagnosticCodes`, `PdfOperationCodes` and `PdfValidationRuleIds`
    become internal constants, for a `switch` and a test's attribute, which C# wants constant.
- **What stays a primitive:** object numbers and generations, which `PdfObjectId` already types; byte positions and
  lengths; counts; the options' limits. Each is read or computed in a hot loop, and none has a rule a type would add.
- **Open sets only.** A value object states its rule through a validator, a bound or a length, never
  `ValueSet = ValueSetKind.Closed`, whose frozen set the library refuses (ADR 52).
- **No validation per use on a hot path.** A value built where the library reads or writes a file comes from a known
  value, or from `Create` once per document, page or entry, never per byte, token or object.
- **Updates are `fix(deps)`**, the generator and its contracts in one pull request; a minor of the 0.x line, like a
  major, waits for a person (`renovate.json`, ADR 55).

## Rejected alternatives

- **Hand-written structs**, as `PdfRectangle` is. No dependency, but each would repeat what the generator writes —
  equality, ordering, parsing, formatting, conversions —, and the maintainer chose the package.
- **A closed set for the rotation and the codes.** Exact, but looked up through a frozen set (above); an open set with a
  validator states the same rule.
- **The page collection keeping its `int` indexer beside the new one**, as an `IReadOnlyList<PdfPage>`. The maintainer
  withdrew it: one way to name a page.

## Consequences

- Invariant 1 reads: the core is two packages, `AdCodicem.Pdf.Abstractions`, which depends on
  `AdCodicem.ValueObjects.Abstractions` alone, and `AdCodicem.Pdf`, which depends on the abstractions, at exactly its
  own version, and on the same contracts.
- A value object is a larger public surface than the primitive it wraps: `Create`, `TryCreate`, `Parse`, `TryParse`,
  formatting, comparison operators, a JSON converter and a type converter, all generated; the public API baselines list
  them. A caller writes `(PdfPageIndex)2` and `PdfPageRotation.Clockwise90` where it wrote `2` and `90`, and a page's
  index still works as an `int`.
- A value from a file is checked once, where the reader builds it: a document's version is null when the file's is no
  version (`TryCreate`), as it was.
- The registry fills when the abstractions load. The generated converters reference `System.Text.Json` and
  `System.ComponentModel`, which a trimmed or native application keeps only where it reaches them.
- A 0.x minor of the package may change what our public types expose; Renovate leaves it to a person, who reads its notes
  and the baselines' difference.
