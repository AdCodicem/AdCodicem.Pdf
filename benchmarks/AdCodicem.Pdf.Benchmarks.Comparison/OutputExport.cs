using System.Text.Json;
using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Runs every scenario of the benchmarks once per library and document and keeps what each wrote, so that what a library
/// produced — its pages, outline, links, form, structure, size, and whether qpdf finds it sound — can be compared beside
/// how fast it produced it. A library that throws is recorded with the exception's type and message: that it gave up is a
/// result too.
/// </summary>
internal static class OutputExport
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private delegate long Scenario(Stream output);

    public static int Run(string directory)
    {
        Directory.CreateDirectory(directory);
        var results = new List<Dictionary<string, object?>>();

        foreach (var set in ComparisonDocuments.MergeSetNames)
        {
            var inputs = ComparisonDocuments.LoadMergeSet(set);
            Export(results, directory, "merge", set, "AdCodicem.Pdf", output => AdCodicemScenarios.Merge(inputs, output, pagesOnly: false));
            Export(results, directory, "merge", set, "AdCodicem.Pdf (pages only)", output => AdCodicemScenarios.Merge(inputs, output, pagesOnly: true));
            Export(results, directory, "merge", set, "PdfPig", output => PdfPigScenarios.Merge(inputs, output));
            Export(results, directory, "merge", set, "PDFsharp", output => PdfSharpScenarios.Merge(inputs, output));
            Export(results, directory, "merge", set, "iText", output => ITextScenarios.Merge(inputs, output, pagesOnly: false));
            Export(results, directory, "merge", set, "iText (pages only)", output => ITextScenarios.Merge(inputs, output, pagesOnly: true));
        }

        foreach (var name in ComparisonDocuments.Names)
        {
            var bytes = ComparisonDocuments.Load(name);
            Export(results, directory, "split", name, "AdCodicem.Pdf", output => AdCodicemScenarios.Split(bytes, output));
            Export(results, directory, "split", name, "PdfPig", output => PdfPigScenarios.Split(bytes, output));
            Export(results, directory, "split", name, "PDFsharp", output => PdfSharpScenarios.Split(bytes, output));
            Export(results, directory, "split", name, "iText", output => ITextScenarios.Split(bytes, output));
            Export(results, directory, "edit", name, "AdCodicem.Pdf", output => AdCodicemScenarios.Edit(bytes, output, incremental: false));
            Export(results, directory, "edit", name, "PDFsharp", output => PdfSharpScenarios.Edit(bytes, output));
            Export(results, directory, "edit", name, "iText", output => ITextScenarios.Edit(bytes, output, incremental: false));
            Export(results, directory, "edit-incremental", name, "AdCodicem.Pdf", output => AdCodicemScenarios.Edit(bytes, output, incremental: true));
            Export(results, directory, "edit-incremental", name, "iText", output => ITextScenarios.Edit(bytes, output, incremental: true));
            Export(results, directory, "rewrite", name, "AdCodicem.Pdf", output => AdCodicemScenarios.Rewrite(bytes, output));
            Export(results, directory, "rewrite", name, "PdfPig", output => PdfPigScenarios.Rewrite(bytes, output));
            Export(results, directory, "rewrite", name, "PDFsharp", output => PdfSharpScenarios.Rewrite(bytes, output));
            Export(results, directory, "rewrite", name, "iText", output => ITextScenarios.Rewrite(bytes, output));
        }

        foreach (var name in ComparisonDocuments.DamagedNames)
        {
            var bytes = ComparisonDocuments.LoadDamaged(name);
            Export(results, directory, "repair", name, "AdCodicem.Pdf (rebuild)", output => AdCodicemScenarios.Repair(bytes, output, rebuild: true));
            Export(results, directory, "repair", name, "AdCodicem.Pdf (conservative)", output => AdCodicemScenarios.Repair(bytes, output, rebuild: false));
            Export(results, directory, "repair", name, "PdfPig", output => PdfPigScenarios.Rewrite(bytes, output));
            Export(results, directory, "repair", name, "PDFsharp", output => PdfSharpScenarios.Rewrite(bytes, output));
            Export(results, directory, "repair", name, "iText", output => ITextScenarios.Rewrite(bytes, output));
        }

        var summary = Path.Combine(directory, "export.json");
        File.WriteAllText(summary, JsonSerializer.Serialize(results, Indented));
        Console.WriteLine($"{results.Count} outputs; summary in {summary}");
        return 0;
    }

    private static void Export(List<Dictionary<string, object?>> results, string directory, string scenario, string input, string library, Scenario run)
    {
        var folder = Path.Combine(directory, scenario, input);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Slug(library) + ".pdf");
        string? error = null;

        try
        {
            using var output = File.Create(path);
            _ = run(output);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            error = $"{exception.GetType().Name}: {exception.Message}";
            File.Delete(path);
        }

        results.Add(new()
        {
            ["scenario"] = scenario,
            ["input"] = input,
            ["library"] = library,
            ["file"] = error is null ? Path.GetRelativePath(directory, path) : null,
            ["bytes"] = error is null ? new FileInfo(path).Length : null,
            ["error"] = error,
        });

        Console.WriteLine($"{scenario,-17} {input,-20} {library,-30} {error ?? new FileInfo(path).Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " B"}");
    }

    private static string Slug(string library) =>
        library.ToLowerInvariant().Replace(" (", "-", StringComparison.Ordinal).Replace(")", "", StringComparison.Ordinal).Replace(' ', '-').Replace(".", "", StringComparison.Ordinal);
}
