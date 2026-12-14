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
        new PdfAssemblyPartOptions { Pages = [new((PdfPageIndex)0, (PdfPageIndex)4), PdfPageRange.Of((PdfPageIndex)9)] }),
]);

using var output = File.Create("case-file.pdf");
var report = assembler.Write(plan, output);
```

## Name the parts

A part reads a file (`FromFile`), the streams a factory gives (`FromStream`), or a document you opened and keep
(`FromDocument`). The assembler opens a file or a stream under `PdfAssemblyOptions.ReaderOptions` when it reads the part,
and closes it once done; a document you give is read where it stands and left open.

`PdfAssemblyPartOptions.Pages` takes ranges of pages, counted from 0, in the order given; left null, the part gives every
page. `Analyze` refuses a part that names a page its document lacks, or one page twice: give the document as two parts to
repeat a page.

## Read the plan, then write it

`IPdfAssemblyPlan.Parts` says what the analysis found of each part — its document's page count, and how many pages it
gives —, and `PageCount` the pages the document will have. A plan applies to the parts as they stood: `Write` refuses a
part whose page count changed since.

The pages follow one another under a balanced page tree, each keeping what it inherited; a resource two parts share in
equal copies is written once. `PdfAssemblyOptions.SaveOptions` set the version, the cross-reference format and the object
streams; the same parts and options write the same bytes.

No signature of a part survives into the document written, which is new bytes: each is left out and reported. A
certified part is refused — `Write` throws `PdfSignatureInvalidationException` before writing anything — unless
`SaveOptions.AllowInvalidatingSignatures` is set, and its certification is then reported void.

## Read the report

`Write` returns a `PdfOperationReport`: each reference to a page not taken written as nothing, each key of a part's
catalog left out, each page the file lacked written blank, each link, outline item or named destination that led to a page
not taken, each named destination renamed where two parts' collide, and the open action of a first page not taken; an
entry about one part names it in `Part`, counted from 0. [Assembly report codes](../reference/assembly-report-codes.md)
lists the codes. Each part's outline, named destinations and links come with its pages; the form and the structure are
carried as the slices of M06 bring them, and until then left out and reported.
