---
title: Unpack a portfolio
description: Read the members, folders and fields of a PDF portfolio, make one bookmarked volume of it, and decide what becomes of its signed members, its other files and its cover.
---

# Unpack a portfolio

A PDF portfolio is a document that holds other files, its *members*, in folders and with values for the fields of a table.
Copying its pages copies a cover sheet that asks the reader to open it in another viewer. This guide shows how to read what a
portfolio holds, and how to make one volume of it: the pages of each PDF member, under a bookmark, and the other files
attached.

## Read what it holds

`Portfolio` gives a portfolio as a value, and null for a document that is none:

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("case-file.pdf");

if (document.Portfolio is { } portfolio)
{
    foreach (var member in portfolio.Members)
    {
        Console.WriteLine($"{member.Folder?.Name} / {member}: {member.Attachment.Size} bytes");

        foreach (var field in portfolio.Fields)
        {
            if (member.Values.TryGetValue(field.Key, out var value))
            {
                Console.WriteLine($"  {field.Name}: {value.Prefix}{Shown(value)}");
            }
        }
    }
}

static string Shown(PdfPortfolioValue value) => value switch
{
    PdfPortfolioText text => text.Text,
    PdfPortfolioNumber number => number.Number.ToString(),
    PdfPortfolioDate date => date.Date.ToString("d"),
};
```

The members come in the order a viewer lists them: those in no folder, then each folder's, sorted as the portfolio says. Each
is one of the document's [attachments](attachments.md), read with `Attachment.OpenRead()`.

## Make one volume of it

`Analyze` reads the members and plans the volume; `Write` writes it. The plan holds nested portfolios and decoded members
open: dispose of it once the volume is written, and before the document.

```csharp
var unpacker = new PdfUnpacker();

using var document = new PdfReader().Open("case-file.pdf");
using var plan = unpacker.Analyze(document);

foreach (var member in plan.Members)
{
    Console.WriteLine($"{member.Title}: {member.Outcome}");
}

using var output = File.Create("volume.pdf");
var report = unpacker.Write(plan, output);
```

The volume holds the pages of each PDF member in the portfolio's order, under a bookmark that has the member's own outline
below it. Folders are bookmarks too, one inside another as the folders are; a folder none of whose files gives a page has
none. A portfolio among the members is unpacked in its place, under a bookmark of its own.

A file the portfolio names several times gives its pages each time; its own outline, attachments, scripts and output
intents are carried once, with the first.

A document that is no portfolio is refused with an `ArgumentException`.

### Title the bookmarks from a field

A bookmark is titled with the member's description, or its file's name without one. Name a field to take its value instead,
by its `Key`:

```csharp
var unpacker = new PdfUnpacker(options => options.TitleFrom("Title"));
```

A member that gives nothing for the field keeps the default title, reported under `portfolio.title-missing`.

These bookmarks lead to pages and name no structure element, which PDF/UA-2 asks for: a volume of members that all claim
PDF/UA-2 does not claim it, and the report says so ([`assembly.conformance-claim-removed`](../reference/assembly-report-codes.md)). A PDF/UA-1 claim stays.

### Know what stayed attached

A member that gives no page is never lost: it stays attached to the volume, with its bytes as they were. The plan says why
in the member's outcome, and the report names it:

```csharp
foreach (var member in plan.Members)
{
    if (member.Outcome is PdfKeptAttachment kept)
    {
        Console.WriteLine($"{member.Title} stays attached: {kept.Reason}");
    }
}
```

This is what becomes of a file that is no PDF, one that only contains a PDF — a `.p7m` signed message, an archive —, of an encrypted or damaged PDF, and of one a guard stopped at. Every code is in the
[report codes](../reference/assembly-report-codes.md#codes-the-unpacking-of-a-portfolio-reports).

### Make pages of the images

An image among the members stays attached. `MakeImagePages()` makes a page of it instead, or a page for
each frame of a TIFF file, under a bookmark as a PDF member's:

```csharp
var unpacker = new PdfUnpacker(options => options.MakeImagePages());
```

The page is the one [an image part](images-to-pdf.md) gives by default: the image's own data, at its size, up to an A4 sheet.
An image whose pixels must be encoded again — a PNG interlaced or partly transparent, a TIFF that is not compressed —
counts for its size toward the [bound on members](#unpack-untrusted-portfolios). An image of a format no page is made of, or whose headers are damaged,
stays attached and is reported. A TIFF file some of whose frames do not read gives the pages of the others, and the report
says what is lost, under `image.data-truncated`.

### Decide what becomes of signed members

No signature survives a copy of pages. By default a signed or certified member's pages are carried unsigned, and its original
file attached to the volume; a signed portfolio among the members is unpacked, its original attached too. To refuse a portfolio that holds one, with a `PdfSignatureInvalidationException`:

```csharp
var unpacker = new PdfUnpacker(options => options.RefuseSignedMembers());
```

This option decides for the members in place of the `SignedParts` and `CertifiedParts` of the assembly's options.

PDF/A-1 admits no embedded file, and PDF/A-2 and PDF/A-4 only one that is itself PDF/A, which the library does not check: a
volume of such members that attaches an original does not claim PDF/A, which the report says ([`assembly.conformance-claim-removed`](../reference/assembly-report-codes.md)).

### Keep the portfolio's own pages

The cover is left out, and reported. `KeepCoverPages()` puts it first. It is kept as well where no member gives a page, so
that the volume always has one. A page of the cover that a damaged portfolio lists twice is kept once, and reported
(`assembly.page-repeated`).

### Set how the volume is written

The volume is written by an assembly, whose options are the unpacker's too: metadata, page labels, form fields, structure.
A link from one member to another leads into the volume: each answers to its file's name, or to its place in the folders where
[whole paths are compared](../concepts/links-between-pieces.md).

```csharp
var unpacker = new PdfUnpacker(options => options
    .AssembleWith(assembly => assembly.NestFields().KeepStructure()));
```

The volume takes the document information of its first part, so it bears the title and the author of its first member, not the
portfolio's; the report does not say so. Give its own, or the portfolio's:

```csharp
var unpacker = new PdfUnpacker(options => options
    .AssembleWith(assembly => assembly.DescribedBy(information => information.Titled("Case file 2026-118"))));
```

## Unpack untrusted portfolios

Three guards bound what a portfolio can ask for, on by default: how deep portfolios nest, how many members are unpacked —
and how many files nested portfolios list —, and how many bytes are decoded in all. Lower them where the files come from outside:

```csharp
var unpacker = new PdfUnpacker(options => options
    .CapNestingDepth(2)
    .CapMembers(500)
    .CapScratchLength(1L << 30));
```

What a guard stops at stays attached to the volume, reported under a `limit.*` code whose message names the property that
lifts it. The limits the portfolio was opened under apply as well: a compressed member that decodes past
`PdfReaderLimits.MaxDecodedStreamLength`, 256 MB by default, stays attached, reported under `portfolio.member-unreadable`.

A member stored uncompressed is read in place. A compressed one is decoded to scratch storage, a temporary file by default,
which goes with the plan. Choose the directory with `SpillInto(directory)`, or give the stream yourself, to keep small
portfolios in memory or to encrypt what is written:

```csharp
var unpacker = new PdfUnpacker(options => options
    .CapScratchLength(64L << 20)
    .SpillInto(() => new MemoryStream()));
```

## See also

- [Assemble documents](assemble-documents.md): a volume made of files you choose.
- [Make pages of images](images-to-pdf.md): what an image's page is, and what its report says.
- [Attach files](attachments.md): the files a document carries, portfolio or not.
- [Register the services](register-the-services.md): the unpacker in a service container, and its options in `appsettings.json`.
- [`PdfUnpackOptions`](../reference/api/AdCodicem.Pdf.Documents.PdfUnpackOptions.md): every option, with its default.
