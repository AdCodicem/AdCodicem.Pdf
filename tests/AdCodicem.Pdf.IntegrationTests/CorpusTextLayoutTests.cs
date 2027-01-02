using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What the corpus's documents say, set in lines by the HTML engine, is found again by poppler and by MuPDF.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusTextLayoutTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const string Read = "import pymupdf, sys; sys.stdout.reconfigure(encoding='utf-8'); print(pymupdf.open(sys.argv[1])[0].get_text())";

    /// <summary>
    /// What the manifest has of documents in Arabic and in Hebrew, as the name and the address of the client of an invoice in French: each of its lines is read in the order it was
    /// written in, and the French, the amounts and the IBAN are whole. The manifest alone is read, no document.
    /// </summary>
    [Theory]
    [InlineData("vendor/us-federal/indesign-irs-pub1-arabic.pdf", "rtl")]
    [InlineData("vendor/us-federal/indesign-irs-pub1-arabic.pdf", "auto")]
    [InlineData("remote/census/indesign-census-2020-hebrew-guide.pdf", "rtl")]
    [InlineData("remote/census/indesign-census-2020-hebrew-guide.pdf", "auto")]
    [InlineData("remote/usda/pdfmaker23-usda-title-vi-fact-sheet-hebrew.pdf", "rtl")]
    [InlineData("remote/usda/pdfmaker23-usda-title-vi-fact-sheet-hebrew.pdf", "auto")]
    public async Task Right_to_left_text_extracts_in_logical_order(string file, string direction)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var client = TextsOf(file);
        var path = output.PathOf($"bidi-invoice-{Path.GetFileNameWithoutExtension(file)}-{direction}.pdf");
        await File.WriteAllBytesAsync(path, BidiPages.Draw(BidiInvoice.Write(direction, client)), TestContext.Current.CancellationToken);
        string[] written = [.. client, .. BidiInvoice.French, $"Client : {client[0]}"];

        var (exitCode, poppler, errors) = await referee.RunAsync("pdftotext", "-layout", referee.Map(path), "-");
        (exitCode, errors).Should().Be((0, string.Empty));
        Lines(poppler).Should().BeEquivalentTo(written);

        (exitCode, var mupdf, errors) = await referee.RunAsync(PythonRefereeContainer.Python, "-I", "-c", Read, referee.Map(path));
        exitCode.Should().Be(0, errors);
        Lines(mupdf).Should().BeEquivalentTo(written);
    }

    private static string[] TextsOf(string file)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Corpus.Root, "manifest.json")));
        var documents = manifest.RootElement.ValueKind == JsonValueKind.Array ? manifest.RootElement : manifest.RootElement.GetProperty("documents");

        return [.. documents.EnumerateArray().Single(document => document.GetProperty("file").GetString() == file)
            .GetProperty("expect").GetProperty("textContains").EnumerateArray().Select(static text => text.GetString()!)];
    }

    /// <summary>The lines of a text, without the characters poppler writes around what is read from right to left, and with one space for any white space.</summary>
    private static string[] Lines(string text) =>
    [
        .. text.Normalize(NormalizationForm.FormC).Replace("\u202B", string.Empty, StringComparison.Ordinal).Replace("\u202C", string.Empty, StringComparison.Ordinal)
            .Split(['\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => string.Join(' ', line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(static line => line.Length > 0),
    ];
}
