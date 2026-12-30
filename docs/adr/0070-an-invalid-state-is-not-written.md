# 70. An invalid state is not written: unions, closed records and no bare null

Date: 2026-12-23

## Status

Accepted on 2026-12-23 by the maintainer, who set the rule on null, asked where C# 15's unions would serve the solution, and
settled the points below through questions, the names included. Complements
[ADR 8](0008-facade-immutable-options-dependency-injection.md), [ADR 56](0056-net110-only-c-15.md), which brought C# 15, and
[ADR 69](0069-every-options-type-has-a-fluent-builder.md), which it amends. To be implemented under M07.

Amended on 2026-12-29, by the maintainer, after M08 (#1329): `PdfTextFont` in the table of closed types, and the types that name one kind of
object, `PdfFormReference`, `PdfImageReference` and `PdfFontReference`.

## Context

A type that is one thing among several was written as a `Kind` enumeration beside nullable properties, one of which holds a value.
`PdfAssemblyPart` had a source and a path, a stream opener and a document; an image would have added two more. Nothing stops a
caller from reading the wrong one, nor from forgetting a kind, and the library itself wrote
`new(PdfAssemblyPartSource.File, path, null, null, options)`, where a reader cannot tell what each null stands for.

C# 15 has two constructions for this, both checked against the pinned SDK:

- a **`union`** takes case types that need no common parent, an interface among them. It is a structure: its `default` holds
  null, and a switch without a `null` arm throws on it, with no warning. A value-type case is boxed;
- a **`closed` class** has all its direct subtypes in its assembly, and no such default.

In both, a switch that leaves out a case raises a warning, which this build makes an error.

## Decision

**What is one thing among several, each with its data, is a union or a closed record, never a kind beside nullable properties.**

- **A union, when its cases have no common parent, or are shared by several unions.** A part's source is a file path, a stream,
  an `IPdfDocument` or an image; an image's source shares the first two.
- **A closed record, when every case is ours and the caller gives the value.** Its cases are public sealed records, one file each,
  and its static factories stay the way to create it: `PdfPageOrder.Collate(2)`.
- **An enumeration, when no alternative carries data.** A policy stays one.
- **A switch is exhaustive without a discard**, so that a new case is an error wherever it matters. Over a union, it has a `null`
  arm. A member that receives a union refuses its default, unless it is an optional parameter's and says something:
  `ToRemote("a.pdf")` lets the file open as it does.
- **A union's cases are types that say what they are**: a `PdfFilePath`, not a `string`. One exception: where another PDF opens is
  a destination or its name, the name being a `string`, so that `ToRemote("a.pdf", "chapter")` needs no type of its own.
- **Its cases are held by the public API's baseline** as its constructors, and named by `<see cref>` in its summary: neither the
  baseline's generator nor the site's reference shows them otherwise.
- **Not on a hot path** where a case is a value type (invariant 3), nor where properties may be absent independently of one
  another, as a destination's numbers are.

| Type | Form | Cases |
|---|---|---|
| `PdfAssemblyPartSource` | union | `PdfFilePath`, `PdfStreamFactory`, `IPdfDocument`, `PdfImagePart` |
| `PdfImageSource` | union | `PdfFilePath`, `PdfStreamFactory` |
| `PdfImagePageSize` | closed record | `PdfTrueImagePageSize`, `PdfA4LimitedImagePageSize`, `PdfFittedImagePageSize` |
| `PdfOutlineTarget` | closed record | `PdfPageTarget`, `PdfNamedDestinationTarget`, `PdfRemoteTarget`, `PdfEmbeddedTarget`, `PdfUriTarget`, `PdfOtherTarget` |
| `PdfRemoteDestination` | union | `PdfDestination`, `string` |
| `PdfPageOrder` | closed record | `PdfSequentialPageOrder`, `PdfCollatedPageOrder`, `PdfDuplexPageOrder` |
| `PdfSplitStrategy` | closed record | `PdfRangeSplitStrategy`, `PdfPageCountSplitStrategy`, `PdfLabelSplitStrategy`, `PdfOutlineSplitStrategy`, `PdfSizeSplitStrategy`, `PdfSeparatorSplitStrategy` |
| `PdfSplitOutput` | closed record | `PdfFolderSplitOutput`, `PdfZipSplitOutput`, `PdfStreamSplitOutput` |
| `PdfUnpackOutcome` | closed record | `PdfUnpackedPages`, `PdfUnpackedPortfolio`, `PdfKeptAttachment` |
| `PdfPortfolioValue` | closed record | `PdfPortfolioText`, `PdfPortfolioNumber`, `PdfPortfolioDate` |
| `PdfScratchStorage` | closed record | `PdfTemporaryFileScratchStorage`, `PdfDirectoryScratchStorage`, `PdfStreamScratchStorage` |
| `PdfPageLabelPlan` | closed record | `PdfKeptPageLabels`, `PdfContinuousPageLabels`, `PdfPerPartPageLabels`, `PdfExplicitPageLabels` |
| `PdfPieceLinks` | closed record | `PdfInternalPieceLinks`, `PdfUntouchedPieceLinks` |
| `PdfOpenView` | closed record | `PdfZoomView`, `PdfFitView`, `PdfRectangleView` |
| `PdfTextFont` | closed record | `PdfFamilyTextFont`, with the weight, the width, the slope and the synthesis asked of its families; `PdfStandardTextFont` (M08, decided on 2026-12-29) |

**What names one kind of object is a type of its own, where giving another kind would be written without a word**: `PdfFormReference`,
`PdfImageReference` and `PdfFontReference` (M08, decided on 2026-12-29), sealed classes around a `PdfReference`, which have no default that
means nothing.

**No parameter takes null, unless it is optional.** An optional parameter has a default value, and leaving it out says the same.

- What null meant has a name: `RemoveInfo()` beside `SetInfo(info)`, `TakeEveryPage()` beside `Take(pages)`.
- It holds for the public API, and for all code written from this date, internal included. The internal code written before is a
  debt ([#1140](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1140)).
- It does not concern a signature a framework's interface imposes (`IFormatProvider?`), the receiver of an extension method, nor a
  property, whose null says that the value is absent.

## Rejected alternatives

- **A union everywhere**: one construction to know, but every property a caller sets would have to refuse a default, and every
  switch to answer for it.
- **The kind and its nullable properties**: no work, and no check either.
- **Cases nested in their type**: shorter names, against the rule of one public type per file, and a case cannot take the name of
  the factory that gives it.
- **A union for the items of a page selection**: an `int` does not reach a union of `Index` and `Range` in `[0..3, 5, ^1]`, and
  each item would be boxed.
- **A union of a path and a stream in place of overloads**: `Open(path)` and `Open(stream)` read well, and take different options.
- **Every null of the internal code at once**: about 230 lines, in files the open pull requests of M07 change.

## Consequences

- `PdfAssemblyPart.Path`, `OpenStream` and `Document` go, and with them `PdfPageLabelPlanKind`: a caller that reads them switches
  over the source or the plan. Previews carry no guarantee (ADR 30), and no stable release has shipped.
- A case added after a stable release breaks a caller's exhaustive switch: it is a breaking change, and released as one.
- `PdfObject` is a closed class already.
- About thirty-five public types are added, one per case.
