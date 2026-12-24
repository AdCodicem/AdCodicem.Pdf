---
title: Links between pieces
sidebar_position: 13
description: How an assembly recognizes a link from one of its documents to another's file, where it makes the link lead, what it leaves alone, and how a split does the reverse.
---

# Links between pieces

The documents of a case file often link to one another: the pleading opens `exhibit-12.pdf` at its third page. Once both are
pages of one volume, that link still opens a file, which the reader of the volume may not have. An assembly therefore makes
it lead to the page of the volume where the exhibit now is, and says so in its report.

This is on by default. `LeavePieceLinks()` leaves every link to a file as it is, as `--links keep` does for [`adpdf merge` and
`adpdf collate`](../reference/tool/index.md).

## What a part answers to

A link names a file, so a part has to have a name. It answers to its own file name when it is given by its path, and to the
names it is said to have:

```csharp
var assembler = new PdfAssembler();
var plan = assembler.Analyze(
[
    PdfAssemblyPart.FromFile("pleading.pdf"),
    PdfAssemblyPart.FromFile("scans/0012.pdf", part => part.KnownAs("exhibit-12.pdf")),
]);
```

Give the names of a part that comes from a stream or from a document already open, which has none, and of a file renamed since the
links were made.

Only the last segment of a path is compared, whatever the case: a link seldom tells where the documents are now. Where the
set has files of one name in several folders, compare whole paths instead:

```csharp
var assembler = new PdfAssembler(volume => volume.LinkPieces(PdfPieceLinkMatching.RelativePath));
```

A relative link is then followed from the folder of the document that holds it, so the names of every part start from one
folder: give each part by its path, or, where the files are stored elsewhere, each one the path it had, the documents that hold the
links included: `KnownAs("pleading.pdf")`, `KnownAs("annexes/exhibit-12.pdf")`.

A name two documents answer to is nobody's: the link is left as it is, and reported as ambiguous.

## Which links

A PDF opens another file in three ways, and producers use them all: a go-to of another file (`GoToR`, LibreOffice), a file to
launch (`Launch`, Word with PDFMaker) and an address (`URI`, a browser). Each is recognized where the file it names ends in
`.pdf`. An address counts when it is relative or starts with `file:`; one on a server never does, whatever its name, nor
does a relative one in a document whose base address is a server's.

A fourth, `GoToE`, opens a file embedded in a document. It leads to the part that the embedded file became, recognized by
its file's name alone, which is the name the document embeds it under where the link goes through another document. A name
two parts have is ambiguous even where whole paths are compared, since the link tells no folder; so is one that a part and
a member of a portfolio left attached both have. Where it became none, the link is kept, even when unresolved links are removed,
since the volume may carry the attachment.

Links, buttons and bookmarks are treated alike. An action run after another, or by an event such as the document's opening, is led
into the volume by the same rules, but the report says nothing of it: neither that it was, nor that its place is missing, nor that
its file is unknown or ambiguous.

## Where the link leads

- To the page or the named destination it gives, by its own destination or by its address: `#page=3`, `#nameddest=clause-4`,
  `#clause-4`.
  An address that says how to show the page, `#page=3&zoom=150`, keeps the zoom or the fit, not the place on the page.
  A page number is the one the document had before the assembly, whatever pages were taken of it, and a named destination
  renamed because two documents had it is followed under its new name.
- To the part's first page where it gives none.
- To the part's first page as well where the volume does not have the place: the page was not taken, or no such
  destination exists. The report tells these apart (`link.destination-missing`).
- To the page a name tells, where the part has that page and no destination of that name. LibreOffice makes such links: it writes one
  to `exhibit.pdf#page=2` as a named destination, `page3D2`, that no document defines. `page2` is read likewise. The report says
  the page was read from the name.

A link to a PDF file that is none of the parts is kept, since the file may travel beside the volume, and reported
(`link.unresolved`). So is a link whose address escapes the name in an older encoding than UTF-8, as `pi%E8ce.pdf` does for
`pièce.pdf`: the address does not say which encoding, so the name is not guessed. `LinkPieces(unresolved: PdfUnresolvedPieceLinks.Remove)` removes such a link instead; a bookmark or a
button that opens the file stays.

[Assembly report codes](../reference/assembly-report-codes.md#codes-a-merge-reports) lists the four codes.

## Write the address of a place in a file

[`PdfOpenParameters`](../reference/api/AdCodicem.Pdf.Documents.PdfOpenParameters.md) reads and writes what follows the number
sign of such an address:

```csharp
var place = new PdfOpenParameters { Page = (PdfPageIndex)2, View = PdfOpenView.Magnified(1.5) };
var address = $"exhibit-12.pdf#{place.Format()}"; // exhibit-12.pdf#page=3&zoom=150
```

Every viewer opens the page. They differ on the view, as the reference of
[`PdfOpenView`](../reference/api/AdCodicem.Pdf.Documents.PdfOpenView.md) says.

## A split does the reverse

A link that a [split](../guides/splitting.md) puts in one file and its page in another is made to open that other file, at a
named destination created there. Parts put together again under the names they were given lead to one another inside the
volume, as they did before the split.
