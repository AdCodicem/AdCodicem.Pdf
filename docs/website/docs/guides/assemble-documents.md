---
title: Assemble documents
description: Make one document of several — files, streams and open documents — with the pages each gives, plan the assembly before writing, and read what it left out.
---

# Assemble documents

`IPdfAssembler` makes one document of several: a case file of generated pages and third-party documents. It works in two
steps, as a repair does: `Analyze` reads every part and plans the assembly without writing a byte; `Write` writes the
document the plan makes. `PdfAssembler` implements it, built with its options; register it as a singleton
([Register the services](register-the-services.md)).

```csharp
var assembler = new PdfAssembler();
using var cover = new PdfReader().Open("cover.pdf");

var plan = assembler.Analyze(
[
    PdfAssemblyPart.FromDocument(cover),
    PdfAssemblyPart.FromFile("contract.pdf"),
    PdfAssemblyPart.FromStream(
        () => File.OpenRead("annexes.pdf"),
        new PdfAssemblyPartOptions { Pages = [0..5, 9] }),
]);

using var output = File.Create("case-file.pdf");
var report = assembler.Write(plan, output);
```

## Name the parts

A part reads a file (`FromFile`), the streams a factory gives (`FromStream`), or a document you opened and keep
(`FromDocument`); an image file becomes a page (`FromImage`, [Make pages of images](images-to-pdf.md)). The assembler opens a file or a stream under `PdfAssemblyOptions.ReaderOptions` each time it reads the
part — once to analyze it, then once for its catalog and once for its pages as it writes, and a base other than the first
once more as the write begins —, one at a time, and closes it
after each: a case file of a hundred documents holds one open. A document you give is read where it stands and left open.

`PdfAssemblyPartOptions.Pages` takes a [page selection](../reference/page-selection.md), as a C# collection — `[0..5, 9]`,
counted from 0, the end excluded — or as text, counted from 1: `PdfPageSelection.Parse("1-5,10")`,
`PdfPageSelection.Parse("label:A-1..A-9,!label:A-4")`, `PdfPageSelection.Parse("outline:Annexes/Exhibit 3")` for the pages of
a bookmark. Left null, the part gives every page. `Analyze` refuses a part that names a page its document lacks, or one page twice: give the document as two parts to
repeat a page.

A bookmark's pages end where the next bookmark of its level starts, whatever that one lies under. The last exhibit of a
section so takes in the next chapter when that chapter has no bookmark of the exhibits' level: take the chapter's pages out,
`"outline:Annexes/Exhibit 3,!outline:Conclusions"`, or name the pages by number or label.

Parts that name the same document — the same `IPdfDocument`, the same file path, or the same stream factory — are one
document given in pieces. Its outline and named destinations are read once, through its first part, and land on the
first copy any of its parts makes of their pages; a link from one part to a page another part copies lands there, and
one to a page its own part copies stays in that copy. A top-level outline item goes, with the items below it, with the
part that holds the first copy of its page, placed as that part's `Outline` says, even `Drop`, which leaves it out though
a later part copies the page again; an item that leads to no page copied goes with the document's first part. Order the
parts so that the one whose outline you want copies the page first. Its structure tree is walked once too: each part keeps
the elements whose content lies on its own pages, with the elements above them. Pass the same factory instance, not two
lambdas, for the parts of one stream.

## Title the parts and set their labels

`PdfAssemblyPartOptions.Title` names a part: its outline goes under a bookmark of that title leading to its first page
(`Outline`, `PdfOutlinePlacement.Nest` by default; `Keep` leaves it at the top level, `Drop` leaves it out), its structure
under a `Part` element of that title and, where several parts order their layers, its own under a group of that name. A part with no title keeps its outline at the
top level. `LabelPrefix` prefixes the part's page labels under `PdfPageLabelPlan.PerPart`, and `FieldGroupName` names the
field its form goes under when the fields of two parts collide under `PdfFieldCollisionPolicy.Nest`.

```csharp
PdfAssemblyPart.FromFile("contract.pdf", new PdfAssemblyPartOptions { Title = "Contract", LabelPrefix = "C-" });
```

The same, with a builder ([`PdfAssemblyPartOptionsBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfAssemblyPartOptionsBuilder.md)):

```csharp
PdfAssemblyPart.FromFile("contract.pdf", part => part.Titled("Contract").PrefixLabels("C-"));
```

## Collate the pages of the parts

A scanner that reads one side at a time gives two files: the fronts, then, the pile turned over, the backs from the last
sheet to the first. `PdfPageOrder.Duplex()` puts each back behind its front; give the fronts first:

```csharp
var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Duplex() });
var plan = assembler.Analyze([PdfAssemblyPart.FromFile("fronts.pdf"), PdfAssemblyPart.FromFile("backs.pdf")]);
```

The same, with a builder: `new PdfAssembler(assembly => assembly.InterleaveBacks())`.

Where the backs were scanned in the order of the fronts, call `PdfPageOrder.Duplex(reverseBacks: false)`, or
`InterleaveBacks(reversed: false)` on the builder. For any number of parts,
`PdfPageOrder.Collate()`, or `CollateParts()` on the builder, takes a page of each in turn, and `PdfPageOrder.Collate(2)` two.

Where the parts give different numbers of pages, the remaining ones follow and the report says so
(`assembly.page-counts-uneven`): check it, since a sheet the feeder skipped shifts every page after it. Labels,
bookmarks, fields and every other policy work as for parts that follow one another.

## Choose the policies

`PdfAssemblyOptions` holds what the assembly does with what the parts disagree on, each checked as it is set:

| Option | Default | What it decides |
|---|---|---|
| `PageOrder` | `PdfPageOrder.Sequential` | The order of the pages: one part after the other, or [collated](#collate-the-pages-of-the-parts) |
| `PageLabels` | `PdfPageLabelPlan.Keep` | The page labels: each part's kept, continuous, per part, or explicit ranges |
| `FieldCollisions` | `Rename` | Two parts' form fields of one name: renamed, joined, nested under the part's group, or refused |
| `Structure` | `Nest` | The tagged structure: each part's under a `Part` element, kept at the root, or dropped |
| `SignedParts` | `CarryUnsigned` | A signed part: its signatures left out, its original attached as well, or refused, as `SaveOptions.Signatures` at `RefuseSignedDocuments` does |
| `CertifiedParts` | `Refuse` | A certified part: refused before a byte is written, unless `Insist` (or `SaveOptions.Signatures` is `AllowInvalidatingSignatures`) |
| `PageMode`, `PageLayout` | `UseOutlines`, null | How the document opens; null keeps the base part's |
| `ViewerPreferences` | `DisplayDocTitle` | The viewer preferences written; null keeps the base part's |
| `OpenAction` | null | Where the document opens: a page of the document written and how it is shown; null keeps the base part's open action |
| `BasePart` | 0 | The part whose catalog is the base: its metadata, document information, open action, preferences and language stand alone |
| `Deduplicate` | true | Whether what parts share — a font, an image, a profile — is written once, or copied for each part |
| `Information` | null | The document information written — title, author, subject, keywords, creator, producer, dates —; null keeps the base part's |
| `Metadata` | empty | The XMP packet the metadata is written from; empty keeps the base part's |

A case file opens on its bookmarks and shows its title by default; set `PageMode` and `ViewerPreferences` to null to keep
what the base part had, or `PageMode` to `PdfPageMode.UseNone` where no part brings an outline nor a title.

The base part is the first unless `BasePart` names another, by its index among the parts: a cover page generated first
can then leave the catalog to the contract that follows it — its metadata, and its PDF/A claim where the cover makes the
same one. The pages keep the order `PageOrder` gives, the base's print range following its pages, and `Write` refuses a base past the
last part before it writes anything:

```csharp
var options = new PdfAssemblyOptions { BasePart = 1 };
```

The base part's open action is carried, its destination following its page. To open the document elsewhere — or to drop
an action the base part runs, a script among them —, give a destination, which names a page by its index in the
document written, counted from 0; `Write` refuses a page past the last the plan writes before it writes anything:

```csharp
var options = new PdfAssemblyOptions
{
    OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)2) { Fit = PdfDestinationFit.FitH, Top = 700 }),
};
```

`IPdfDocument.OpenAction` reads where a document opens, or the action it runs: an action is carried from the base part,
never one an assembly is given. [`PdfAssemblyOptions.OpenAction`](../reference/api/AdCodicem.Pdf.Documents.PdfAssemblyOptions.md)
and [`PdfOpenAction`](../reference/api/AdCodicem.Pdf.Documents.PdfOpenAction.md) say which destinations are read and
written.

## Give the document its metadata

A case file describes itself, not the contract it opens with: give its document information, which replaces the base
part's whole — an entry left null is not written, in either form and in any language, what the base part's packet held
included, unless the packet you give changes it —, and the
XMP metadata is brought in step with it, as a save brings the two forms in step. No date is the clock's: give the dates
the document is to carry. A text XML cannot hold, such as a control character, is refused as it is set
([`PdfDocumentInformation`](../reference/api/AdCodicem.Pdf.Documents.PdfDocumentInformation.md)). A PDF/UA claim falls
with a title the document information leaves out
([`ConformanceClaimRemoved`](../reference/api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ConformanceClaimRemoved)).

```csharp
var options = new PdfAssemblyOptions
{
    Information = new PdfDocumentInformation
    {
        Title = "Dossier de plaidoirie",
        Author = "Cabinet Martin",
        CreationDate = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1)),
        ModificationDate = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1)),
    },
};
```

A builder ([`PdfAssemblyOptionsBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfAssemblyOptionsBuilder.md)) sets what nests in the options through a callback of its own — the
document information, the viewer preferences, the reader's and the save's options:

```csharp
var date = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1));
var assembler = new PdfAssembler(options => options
    .DescribedBy(information => information
        .Titled("Dossier de plaidoirie")
        .WrittenBy("Cabinet Martin")
        .CreatedOn(date)
        .ModifiedOn(date))
    .ViewedWith(viewer => viewer.PrintDuplexLongEdge())
    .SaveWith(save => save.WritePdf20()));
```

To write a packet of your own — your own schemas, an identifier your system assigns —, give its bytes as `Metadata`: it
stands in for the base part's, the document information follows it, and its PDF/A and PDF/UA claims are kept only where
every part makes them and the document written holds to them ([`assembly.conformance-claim-removed`](../reference/assembly-report-codes.md)). The assembler refuses, as it is built, a packet the library cannot edit. What the document written
does with the two forms is reported among the diagnostics (`write.metadata-*`):
[`PdfAssemblyOptions.Information`](../reference/api/AdCodicem.Pdf.Documents.PdfAssemblyOptions.md) and `Metadata` say
which form leads where they differ, and
[`write.metadata-moved-to-xmp`](../reference/api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteMetadataMovedToXmp)
what PDF 2.0 and PDF/A-4 do with the dictionary.

## Read the plan, then write it

`IPdfAssemblyPlan.Parts` says what the analysis found of each part — its document's page count, and how many pages it
gives —, and `PageCount` the pages the document will have. A plan applies to the parts as they stood: `Write` refuses a
file or a stream whose bytes are not the ones analyzed — its length, its last `startxref` or its `/ID` differ —, a document
edited since, and a part whose page count changed. The writing assembler's signature policies apply again: a plan another
assembler made under looser ones is refused before a byte is written. A write that fails later leaves what it had written
in the output, which is no document.

The pages follow one another under a balanced page tree, each keeping what it inherited; a resource two parts share in
equal copies is written once, unless `Deduplicate` is false. A part that takes some of its document's pages leaves behind
the resources those pages do not use, unless `SaveOptions.PruneResources` is false; a part that takes them all is copied as
it is. `PdfAssemblyOptions.SaveOptions` set the version, the cross-reference format and the object
streams; the same parts and options write the same bytes.

No signature of a part survives into the document written, which is new bytes: each is left out and reported. A
certified part is refused — `Analyze` throws `PdfSignatureInvalidationException`, before anything is written — unless
`SaveOptions.Signatures` is `AllowInvalidatingSignatures`, and its certification is then reported void.

To a stream that takes only asynchronous writes — an ASP.NET Core response body, a cloud blob —, write with
`WriteAsync`: the same bytes and the same report, the bytes given to the stream as its buffer fills, between pages and
between the pieces of a stream's data. Reading the parts stays synchronous.

```csharp
var report = await assembler.WriteAsync(plan, response.Body, cancellationToken: cancellationToken);
```

## Read the report

`Write` returns a `PdfOperationReport`: each reference to a page not taken written as nothing, each key of a part's
catalog left out, each page the file lacked written blank, each link, outline item or named destination that led to a page
not taken, each named destination renamed where two parts' collide, and the base part's open action to a page not taken; an
entry about one part names it in `Part`, counted from 0. [Assembly report codes](../reference/assembly-report-codes.md)
lists the codes. Each part's outline, named destinations and links come with its pages, and its
catalog's structures merge under the policies above.

`Diagnostics` adds what reading the parts raised, from the analysis on — a stream whose length its file got wrong, for one
—, each under its `Part`, then the writer's own: a part that needs a later version raises the output's, under
`write.version-raised`, its message naming the part. A part's reading past its record's capacity
(`PdfReaderOptions.DiagnosticCapacity`) counts what it raises without keeping it: `SuppressedCount` says how many. `ToJson` (or `WriteTo`, into a `Utf8JsonWriter`) gives the whole report in a
stable JSON shape, for a log or another program.
