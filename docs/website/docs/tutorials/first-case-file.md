---
title: Assemble your first case file
description: Put two PDFs you received into one case file, with a bookmark leading to each and the page labels they came with, and check what was written.
---

# Assemble your first case file

In this tutorial we will take two documents received from elsewhere — a service agreement and its price schedule, sent
as separate files — and make one case file of them: one document, a bookmark leading to each, and every page keeping
the number it had. Along the way you will look at what each document holds, plan the assembly before writing anything,
and check the file it writes.

It takes about fifteen minutes. You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) and a terminal.

## Create the project

Create a console application and add the library to it:

```bash
dotnet new console -o FirstCaseFile
cd FirstCaseFile
dotnet add package AdCodicem.Pdf --prerelease
```

The library only publishes previews for now, which is what `--prerelease` asks for.

Then save the two documents you received in the project's folder, beside `Program.cs`:
[`contract.pdf`](https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf/main/samples/FirstCaseFile/contract.pdf) and
[`annex.pdf`](https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf/main/samples/FirstCaseFile/annex.pdf). From
the terminal:

```bash
curl -LO https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf/main/samples/FirstCaseFile/contract.pdf
curl -LO https://raw.githubusercontent.com/AdCodicem/AdCodicem.Pdf/main/samples/FirstCaseFile/annex.pdf
```

Open `Program.cs` and delete everything in it.

## Look at what you received

Before putting documents together, look at what each one holds. Put this at the top of `Program.cs`:

```csharp
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

var reader = new PdfReader();
foreach (var file in (string[])["contract.pdf", "annex.pdf"])
{
    using var received = reader.Open(file);
    Console.WriteLine($"{file}: {received.Pages.Count} pages, labeled {Labels(received)}");
}
```

Then add this function at the very end of the file. It gives the label of each page of a document, one after the other:

```csharp
static string Labels(IPdfDocument document)
{
    var labels = new string[document.Pages.Count];
    for (var page = 0; page < labels.Length; page++)
    {
        labels[page] = document.Pages.Labels.GetLabel((PdfPageIndex)page);
    }

    return string.Join(", ", labels);
}
```

The function stays last: every step after this one adds its lines above it. The second `using` is for the end of the
tutorial.

Run the program:

```bash
dotnet run
```

```text title="Output"
contract.pdf: 4 pages, labeled i, 1, 2, 3
annex.pdf: 2 pages, labeled A-1, A-2
```

A page's label is what a viewer shows in place of its number. The contract numbers its contents page `i` and its
clauses from `1`; the annex numbers its pages `A-1` and `A-2`. Those are the numbers people cite — "see page A-2" —,
so the case file has to keep them.

## Plan the case file

An assembly is made of parts, one per document, in the order they will follow one another. Add these lines above the
`Labels` function:

```csharp
var assembler = new PdfAssembler();
var plan = assembler.Analyze(
[
    PdfAssemblyPart.FromFile("contract.pdf", new PdfAssemblyPartOptions { Title = "Service agreement" }),
    PdfAssemblyPart.FromFile("annex.pdf", new PdfAssemblyPartOptions { Title = "Annex A: Price schedule" }),
]);

Console.WriteLine();
foreach (var part in plan.Parts)
{
    if (part.Part.Source is PdfFilePath source)
    {
        Console.WriteLine($"{source.Path}: {part.PageCount} of its {part.SourcePageCount} pages");
    }
}

Console.WriteLine($"Case file: {plan.PageCount} pages");
```

Each part's `Title` is the bookmark that will lead to its first page. Run the program again:

```bash
dotnet run
```

```text title="Output"
contract.pdf: 4 pages, labeled i, 1, 2, 3
annex.pdf: 2 pages, labeled A-1, A-2

contract.pdf: 4 of its 4 pages
annex.pdf: 2 of its 2 pages
Case file: 6 pages
```

`Analyze` read both documents and made a plan, but wrote nothing: the plan says what the case file will hold, so that
you can check it first. Here it takes every page of each document, six in all.

## Write it

Add these lines above the `Labels` function:

```csharp
using (var output = File.Create("case-file.pdf"))
{
    var report = assembler.Write(plan, output);
    Console.WriteLine($"Anything to report: {!report.IsEmpty}");
}
```

Run the program again:

```bash
dotnet run
```

```text title="Output"
contract.pdf: 4 pages, labeled i, 1, 2, 3
annex.pdf: 2 pages, labeled A-1, A-2

contract.pdf: 4 of its 4 pages
annex.pdf: 2 of its 2 pages
Case file: 6 pages
Anything to report: False
```

`Write` wrote the plan into `case-file.pdf`, and returned a report of everything it changed or could not carry: a link
to a page you left out, a form field renamed because both documents had one of that name, a signature, which a new file
cannot keep. There is nothing in it here: both documents came through whole.

## Check the case file

Open the file you wrote, and print its labels as you did for the two documents. Add these lines above the `Labels`
function:

```csharp
using var caseFile = reader.Open("case-file.pdf");
Console.WriteLine();
Console.WriteLine($"case-file.pdf: {caseFile.Pages.Count} pages, labeled {Labels(caseFile)}");
```

The library does not list bookmarks for you yet, so walk them from the document's catalog: each bookmark leads to the
first of the bookmarks below it (`/First`) and to the next one beside it (`/Next`). Add these lines below the others,
still above the `Labels` function:

```csharp
var title = PdfName.Get("Title");
var next = PdfName.Get("Next");
var outline = caseFile.Catalog.GetDictionary(PdfName.Outlines);
for (var item = outline.GetDictionary(PdfName.First); item is not null; item = item.GetDictionary(next))
{
    Console.WriteLine($"  {item.GetText(title)}");
    for (var below = item.GetDictionary(PdfName.First); below is not null; below = below.GetDictionary(next))
    {
        Console.WriteLine($"    {below.GetText(title)}");
    }
}
```

Run it one last time:

```bash
dotnet run
```

```text title="Output"
contract.pdf: 4 pages, labeled i, 1, 2, 3
annex.pdf: 2 pages, labeled A-1, A-2

contract.pdf: 4 of its 4 pages
annex.pdf: 2 of its 2 pages
Case file: 6 pages
Anything to report: False

case-file.pdf: 6 pages, labeled i, 1, 2, 3, A-1, A-2
  Service agreement
    1. Parties and purpose
    2. Services
    3. Price and payment
  Annex A: Price schedule
```

Every page kept its label: the contract's pages still run from `i` to `3`, and the annex's are still `A-1` and `A-2`.
Each document has a bookmark of its own, titled as you named its part, and the contract's own bookmarks, one per clause,
are now below it.

Open `case-file.pdf` in your PDF viewer. It opens on its bookmarks, as a case file does unless you ask otherwise;
click *Annex A: Price schedule* and the viewer goes to the annex's first page, and its page number box shows `A-1`.

## What you have done

You looked at what two received documents held, planned a case file of them, wrote it, and checked that every page
kept its label and that each document got a bookmark. The complete program is the
[`FirstCaseFile` sample](https://github.com/AdCodicem/AdCodicem.Pdf/tree/main/samples/FirstCaseFile) in the repository.

From here:

- to take some pages only, number the case file another way, or decide what happens to forms and signed documents,
  follow [Assemble documents](../guides/assemble-documents.md);
- to understand what an assembly carries from each document and what it reports, read
  [Merge fidelity](../concepts/merge-fidelity.md) and [Pages](../concepts/pages.md);
- to look up a code a report gives, see [Assembly report codes](../reference/assembly-report-codes.md).
