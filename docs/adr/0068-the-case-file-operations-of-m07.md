# 68. The case-file operations: selections, splits, images, outlines, links and portfolios

Date: 2026-12-23

## Status

Accepted on 2026-12-23 by the maintainer, through the questions put when M07 opened, each recorded below. To be implemented
by M07's slices. Builds on [ADR 63](0063-an-assembly-is-a-plan-of-parts-behind-a-service.md) (an assembly is a plan
of parts) and [ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (every service is an interface and an
implementation).

## Context

M07's milestone file was written before ADR 63 and ADR 64. It drew static or mutable facades — `PdfCollation`,
`PdfSplitter.Split`, `PdfImagePages.Add`, `PdfOutlineJson`, `PdfPortfolio.Unpack` —, which those records forbid or replace. M07
also changes what M06 shipped in a preview: how an assembly part names its pages, and what becomes of a link to another file
once that file is in the volume.

## Decision

- **One way to name pages.** `PdfPageSelection` is an immutable value. It is parsed from the text grammar, whose page numbers
  count from 1 (`PdfPageSelection.Parse("1-3,6,z")`), or written as a C# collection expression, whose items are indexes and
  ranges with C#'s own meaning: counted from 0, the end excluded, `^1` the last page (`Pages = [0..3, 5, ^1]`), or a
  `PdfPageRange`. `PdfAssemblyPartOptions.Pages` takes a selection in place of its list of ranges.
- **Collation is an option of the assembly.** `PdfAssemblyOptions.PageOrder` is `PdfPageOrder.Sequential` by default,
  `Collate(groupSize)`, or `Duplex(reverseBacks)`. It orders the output's pages; every policy of M06 applies as it does to parts
  that follow one another.
- **A split is a plan, then a write.** `IPdfSplitter.Analyze(document)` returns an `IPdfSplitPlan` — each part's title, pages
  and file name — and writes nothing; `Write(plan, output)` writes the parts to a `PdfSplitOutput`: a folder, a zip or the
  caller's streams. The plan is exact for every strategy: a split by size measures its parts during the analysis.
- **An image is a part.** `PdfAssemblyPart.FromImage` takes an image where `FromFile` takes a PDF, one page per frame, and
  `document.Pages.InsertImage` adds one to an open document. No service is added.
- **An image keeps its true size, up to A4.** By default a page is the image's pixels divided by its resolution when that
  fits an A4 sheet, upright or on its side; a larger one is scaled down to that limit, keeping its proportions. No pixel
  changes. True size without a limit, and fitting a given box, are options.
- **An outline is a value.** `document.Outline` reads a `PdfOutline`, an immutable tree. An edit gives another one, which
  `document.SetOutline` puts in the change set, or which an assembly takes as an option. JSON is a form of the same value.
- **Links between the pieces of a volume become internal by default.** A part is known by its file name and by the names its
  options add. A link to a file that is one part of the volume is rewritten to a destination in it, and reported; a link whose
  name fits two parts, or none, stays as it is, and is reported. This changes the output of M06's assemblies for such links.
- **A portfolio is read by the document and unpacked by a service.** `document.Portfolio` gives its members, folders and
  schema. `IPdfUnpacker.Analyze(document)` returns a plan, which owns the scratch files of compressed members and is disposed
  by its caller; `Write` writes the volume.
- **`adpdf split` takes one strategy, `--by`**: `outline`, `outline=2`, `size=32MB`, `count=10`, `labels`, `blank`,
  `'ranges=1-3;4-z'`. `--dry-run` prints the plan and writes nothing.

## Rejected alternatives

- **A selection beside the list of ranges**, both on a part's options: two ways to say the same thing, and a pair to refuse.
  A preview may still change (ADR 30).
- **Collection expressions that count from 1 with the end included**: `[1..3]` would contradict the meaning of `..` in C#, and
  `PdfPageIndex`, which counts from 0.
- **A split in one call**: nothing to show before files are written, and a shape other than assembly's and repair's.
- **A collation service**: it would repeat the assembler's options for an order of pages.
- **An image conversion service**: a mixed volume would take two passes and an intermediate file.
- **An outline edited in place**, as `Pages` is: it cannot be shared between documents, and an import would need a document to
  land in.
- **Links rewritten only on request**: a volume would keep links to files its reader does not have.
- **True size for every image**: a telephone's photograph often states 72 dots per inch, and its page would be over a meter
  wide. **A4 for every image**: a receipt would fill a sheet.
- **A portfolio that only gives parts to assemble**: the policy for signed members and the scratch files would fall to each
  caller.
- **One option per split strategy** on the command line: options that exclude each other, refused pair by pair.

## Consequences

- `PdfAssemblyPartOptions.Pages` changes type. A caller that wrote `Pages = [new PdfPageRange(0, 2)]` compiles unchanged.
- Two services are added, `IPdfSplitter` and `IPdfUnpacker`, registered as the others are.
- The analysis of a split by size costs a measuring write of each part.
- M07's milestone file follows these names. Its table of formats, its policies and its acceptance conditions do not change.
