using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's seventh slice held to qpdf: the developer extensions of merged documents read, in qpdf's JSON, as each prefix's
/// highest level under the version the output declares.
/// </summary>
[Collection(RefereeCollection.Name)]
public class ExtensionMergeRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Merged_extensions_read_in_qpdf_as_the_highest_level_of_each_prefix()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        // ADBE level 3 under a 1.4 header, then ADBE level 8 (docs/milestones/M06.md, the extensions row).
        string[] files = ["vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf"];
        var merged = output.PathOf("extensions-merged.pdf");
        var documents = files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            var parts = documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)])).ToList();
            using var stream = File.Create(merged);
            _ = PageAssemblyWriter.Write(parts, stream, null, default);
        }
        finally
        {
            documents.ForEach(document => document.Dispose());
        }

        var (checkCode, _, checkErrors) = await referee.RunAsync("qpdf", "--check", referee.Map(merged));
        checkCode.Should().Be(0, checkErrors);

        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--json=2", "--json-key=qpdf", referee.Map(merged));
        exitCode.Should().Be(0, stderr);

        using var json = JsonDocument.Parse(stdout);
        var qpdf = json.RootElement.GetProperty("qpdf");
        var objects = qpdf[1];
        qpdf[0].GetProperty("pdfversion").GetString().Should().Be("1.7", "level 8 extends PDF 1.7");

        var catalog = Resolve(objects, objects.GetProperty("trailer").GetProperty("value").GetProperty("/Root"));
        var extensions = Resolve(objects, catalog.GetProperty("/Extensions"));
        extensions.EnumerateObject().Select(prefix => prefix.Name).Should().Equal(["/ADBE"], "both parts extend the one Adobe prefix");

        var adobe = Resolve(objects, extensions.GetProperty("/ADBE"));
        adobe.GetProperty("/BaseVersion").GetString().Should().Be("/1.7");
        adobe.GetProperty("/ExtensionLevel").GetInt32().Should().Be(8, "the highest level of the prefix is kept");
    }

    /// <summary>Resolves a value of qpdf's JSON: a reference, written <c>n g R</c>, to its object's value; any other as is.</summary>
    private static JsonElement Resolve(JsonElement objects, JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString()!.EndsWith(" R", StringComparison.Ordinal)
            ? objects.GetProperty($"obj:{value.GetString()}").GetProperty("value")
            : value;
}
