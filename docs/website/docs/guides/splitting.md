---
title: Split a document
description: Make several documents of one — by ranges, by page count, by file size, by bookmark, at blank pages or where the page labels change —, name them, and write them to a folder, a zip archive or your own streams.
---

# Split a document

`IPdfSplitter` makes several documents of one: a volume into its exhibits, a batch into its invoices. It works in two
steps: `Analyze` finds the parts without writing a byte; `Write` writes them, one at a time. `PdfSplitter` implements it,
built with its options; register it as a singleton ([Register the services](register-the-services.md)).

```csharp
using var volume = new PdfReader().Open("volume.pdf");
var splitter = new PdfSplitter(split => split.SplitByPageCount(50));

var plan = splitter.Analyze(volume);

foreach (var part in plan.Parts)
{
    Console.WriteLine($"{part.FileName}: {part.Pages.Count} pages");
}

var result = splitter.Write(plan, PdfSplitOutput.ToFolder("parts"));
```

The plan is exact: the write makes these parts, of these pages, under these names. Keep the document open until the plan is
written, and do not edit it: the write refuses a plan whose document changed.

## Choose where a part starts

| To start a part | Call |
|---|---|
| At each page, the default | `SplitByPageCount(1)` |
| Every *n* pages | `SplitByPageCount(n)`; the last part may be shorter |
| At pages you name | `SplitByRanges("1-3", "4-r2", "z")`, a [page selection](../reference/page-selection.md) for each part |
| Before a file is too long | `SplitBySize(10_000_000)`: as many pages in each part as 10,000,000 bytes hold |
| At each bookmark | `SplitByOutline()` for the top bookmarks, `SplitByOutline(2)` for those a level below |
| After a page that separates two documents | `SplitBySeparator()`: after each blank page, which is left out |
| Where the page labels change | `SplitByLabels()`: where their style or their prefix does, as from `i, ii, iii` to `1, 2, 3` |

A selection may also be a value, as `SplitByRanges([0..3], [3..^1])`. With ranges, a page may go into several parts,
or into none: the plan's report says how many pages are left out. Where the labels never change, or no bookmark leads to a
page, the document makes one part, and the report says that too.

A damaged document may list one page twice. No part can hold it twice, so the second starts another part, whatever the
strategy, and the plan's report counts such pages (`assembly.page-repeated`). A range that names both is refused: put
them in two ranges.

### Split by bookmark

Each part is titled by the bookmark that opens it, runs to the page before the next one's, and keeps that bookmark and those
below it as its own outline. Real outlines are not always so tidy, and the plan's report says what it met:

- **Pages before the first bookmark** make a part of their own. `JoinFrontMatter()` puts them at the start of the first
  bookmark's part.
- **Bookmarks on one page** open one part together, which has them all.
- **Bookmarks out of page order** open their parts in the order of the pages.
- **A bookmark that leads to no page** opens nothing, and goes with the part of the first bookmark below it that does; with none, it
  is in no part.

```csharp
var splitter = new PdfSplitter(split => split.SplitByOutline().JoinFrontMatter().NameFiles("{index}-{title}"));
```

### Split by size

`Analyze` writes each part to measure it, and keeps nothing of it: it takes a few times as long as the write, and no
part of the plan is longer than you asked. The one exception is a page that is too long by itself: it makes a part of its
own, which the plan's report names (`split.page-over-size`). Write the plan with the splitter that made it, since other options
would give other lengths. The links to other parts are counted under the longest names these may have, so a part with many
holds a little less than it could. What the parts share, a font or a logo, is in each of them, so together they are longer than the
document. Finding the resources the pages do not use is bounded by [`MaxContentCheckLength`](../reference/reader-limits.md) for
the whole document, and each measure counts; the memory it takes is bounded by `MaxResourceSearchMemory`, for each part. Past the first, the parts left keep every resource they had; past the second, the pages left of that part do. The report of each names it
(`assembly.resources-kept`), and it is measured with them. A document of tens of thousands of pages may need the first raised.

### Split a batch at its separators

A page is a separator when it is blank by its content: nothing on it can paint, and it has no annotation a viewer may draw. A page
that shows only spaces, or whose content the file lost or that cannot be read whole, or that a file cut short does not describe whole, is not blank. **The scan of a blank sheet is an image, so it is
not blank either**: tell such sheets yourself, with what you know of them. The function is asked about each page, in
order, while `Analyze` runs; it may read the document, and must not edit it. What it throws reaches you as it is.

```csharp
// The scanner's report says which sheets were separators.
new PdfSplitter(split => split.SplitBySeparator(page => sheets.Contains(page.Index)));
```

Separators that follow one another separate once, and no part is empty. The plan's report counts the separators left out.
`KeepSeparators()` keeps them: each opens the part that follows it. Several pages with no separator between them make one part, and so do
separators alone, whole; the report says so.

## Name the files

`NameFiles` takes a pattern, `{index}-{title}` by default: `{index}` is the part's number, `{title}` is the bookmark
that opens it, or says which pages it holds, and `{label}` is its first page's label.

```csharp
new PdfSplitter(split => split.SplitByLabels().NameFiles("volume-2 {label}"));
```

A label is the document's own text, and a name made of it is made safe: what a file system refuses, or what would mislead a
reader, is taken out, and two parts never have one name. `Analyze` reports each name that is not what the pattern gave.

## Choose where the parts go

| To write | Give |
|---|---|
| Files of a folder, made if needed | `PdfSplitOutput.ToFolder("parts")` |
| A zip archive | `PdfSplitOutput.ToZip("parts.zip")`, or a stream such as a response's body: `PdfSplitOutput.ToZip(stream)` |
| Your own streams | `PdfSplitOutput.To(part => OpenBlob(part.FileName))`; the write closes each |

A file already there stops the write before anything is written; pass `overwrite: true` to replace it. A folder split that
fails or is canceled keeps the parts written before, each whole; an archive is there only once it is whole. Check that your
own code does the same with your streams: the one being written when a split fails is closed like the others.

The document's bookmarks, names, form and structure are read once for all the parts, but each part still goes over a form's
fields, so splitting a long form a page at a time costs its pages times its fields. Past
`PdfReaderLimits.MaxSplitCatalogEntries`, which a form of 20 fields a page reaches at about 3,500 pages split so, `Analyze` or
`Write` throws `PdfLimitExceededException`, and the parts written before stay as for any other failure; make larger parts, or,
for a document you trust, raise the limit where you open it ([Reader limits](../reference/reader-limits.md)).

`WriteAsync` writes the same bytes through asynchronous writes.

## Choose what each part keeps

Each part is a document of its own, as `document.Pages.Extract` writes one: its pages keep their labels, their form fields,
their part of the logical structure, and the bookmarks and named destinations that lead to them.

- **A link, a button or a bookmark to a page of another part** opens that part's file, at a named destination the part holds, and is reported. Keep
  the files together under the names the plan gives them: a link finds the other file by its name, beside its own.
  `DropCrossPartLinks()` removes such links instead.

- **Files attached to the document as a whole** go with the first part. `AttachFilesToEveryPart()` gives them to every
  part, and `LeaveFilesOut()` to none; a part they are left out of says so.
- **A signed document** is split without its signatures, which no part could keep valid. `RefuseSignedParts()` refuses it, and
  `AttachSignedOriginals()` attaches the original to each part that loses a signature.
- **A certified document** is refused; `TakeCertifiedParts()` splits it.
- **Fonts and images its pages do not use** are left out of each part, even where every page of the document lists them all.
  `KeepUnusedResources()` carries them.
- **Labels, structure and the file's format** have the verbs of an
  [assembly](assemble-documents.md): `NumberContinuously()`, `NestStructure()`, `SaveWith(…)`.

## Read what was left out

`result.Parts` gives, for each part, its length and its report:

```csharp
foreach (var written in result.Parts)
{
    foreach (var entry in written.Report.Entries)
    {
        Console.WriteLine($"{written.Part.FileName}: {entry.Code} {entry.Message}");
    }
}
```

The [report codes](../reference/assembly-report-codes.md#codes-a-split-reports) say what each entry means. An encrypted
document is refused, as everywhere the library writes.
