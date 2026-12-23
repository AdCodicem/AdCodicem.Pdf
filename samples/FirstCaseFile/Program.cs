// The program the tutorial "Assemble your first case file" builds, step by step:
// docs/website/docs/tutorials/first-case-file.md. Every C# block of the tutorial is in this file, and what it prints
// is what the tutorial shows; FirstCaseFileTutorialTests holds the two together. It reads contract.pdf and annex.pdf
// beside it, which received.py wrote, and writes case-file.pdf there.
//
//   dotnet run --project samples/FirstCaseFile

using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

var reader = new PdfReader();
foreach (var file in (string[])["contract.pdf", "annex.pdf"])
{
    using var received = reader.Open(file);
    Console.WriteLine($"{file}: {received.Pages.Count} pages, labeled {Labels(received)}");
}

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

using (var output = File.Create("case-file.pdf"))
{
    var report = assembler.Write(plan, output);
    Console.WriteLine($"Anything to report: {!report.IsEmpty}");
}

using var caseFile = reader.Open("case-file.pdf");
Console.WriteLine();
Console.WriteLine($"case-file.pdf: {caseFile.Pages.Count} pages, labeled {Labels(caseFile)}");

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

static string Labels(IPdfDocument document)
{
    var labels = new string[document.Pages.Count];
    for (var page = 0; page < labels.Length; page++)
    {
        labels[page] = document.Pages.Labels.GetLabel((PdfPageIndex)page);
    }

    return string.Join(", ", labels);
}
