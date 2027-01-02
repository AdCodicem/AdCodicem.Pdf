using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>WeasyPrint as a referee of paged media (<c>Referees/weasyprint/weasyprint_referee.py</c>).</summary>
public sealed class WeasyPrintReferee(WeasyPrintRefereeContainer container, RefereeOutput output)
{
    /// <summary>Has WeasyPrint lay out documents, in one run.</summary>
    /// <param name="documents">The documents.</param>
    /// <returns>For each document and each of its pages, what each margin box it has shows, by its name, such as <c>top-left</c>.</returns>
    public async Task<IReadOnlyList<IReadOnlyList<IReadOnlyDictionary<string, string>>>> MarginsAsync(params IReadOnlyList<string> documents)
    {
        var path = output.PathOf($"weasyprint-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(documents), TestContext.Current.CancellationToken).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("margins", container.Map(path)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<Dictionary<string, string>[][]>(stdout)!
            : throw new InvalidOperationException($"WeasyPrint could not answer:\n{stderr}");
    }

    /// <summary>Reads the text of each page of a document of the corpus with <c>pdftotext</c>.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The texts, in page order.</returns>
    public async Task<IReadOnlyList<string>> PagesOfAsync(CorpusDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var (exitCode, stdout, stderr) = await container.RunAsync("pdftotext", "-layout", container.Map(document.File), "-").ConfigureAwait(false);

        // Each page ends with a form feed.
        return exitCode == 0 ? stdout.Split('\f')[..^1] : throw new InvalidOperationException($"pdftotext could not answer:\n{stderr}");
    }
}
