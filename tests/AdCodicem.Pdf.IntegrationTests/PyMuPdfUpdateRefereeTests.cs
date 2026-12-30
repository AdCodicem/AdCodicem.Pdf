using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Documents whose index the reader rebuilds, updated by a title alone, put to PyMuPDF (#1363): MuPDF, which repaired the input
/// and no longer has to, finds on every page the words it found there.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PyMuPdfUpdateRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> RebuiltDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect is { Encrypted: false, IndexRebuilt: true, CatalogRecoverable: true })];

    [Theory]
    [MemberData(nameof(RebuiltDocuments))]
    public async Task An_update_of_a_rebuilt_document_loses_no_word(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = IncrementalOutput.Write(output, file, "update-pymupdf", out _);
        var words = JsonSerializer.Deserialize<string[][][]>(await PyMuPdfReferee.AskAsync(referee, file, ["words", referee.Map(file)], ["words", referee.Map(file), referee.Map(path)]))!;
        ShouldSayWhatItSaid(words[0], words[1], file);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(30)]
    public async Task An_update_of_a_file_with_no_index_and_lengths_too_long_loses_no_word(int excess)
    {
        // The content's Flate data stops after its first block, stored as it is, as data that lost bytes does: read to its end, it
        // gives the text; read past it, by the length declared, the keywords that follow are no block, and MuPDF gives nothing.
        const string Text = "BT /F1 12 Tf 20 100 Td (Twelve words) Tj ET\n";
        var data = $"\u0078\u0001\0{(char)Text.Length}\0{(char)(255 - Text.Length)}\u00FF{Text}";
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var name = $"no-index-{excess}-too-long";
        var file = output.PathOf($"{name}.pdf");
        var path = output.PathOf($"{name}-updated.pdf");
        await File.WriteAllBytesAsync(
            file,
            new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>")
                .WithObject(4, $"<< /Filter /FlateDecode /Length {data.Length + excess} >>\nstream\n{data}\nendstream")
                .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
                .BuildClassic(1, includeXRef: false),
            TestContext.Current.CancellationToken);

        using (var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken))
        {
            _ = document.AddObject(new PdfDictionary());
            _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        }

        var words = JsonSerializer.Deserialize<string[][][]>(await PyMuPdfReferee.AskAsync(referee, name, ["words", referee.Map(file)], ["words", referee.Map(file), referee.Map(path)]))!;
        words[0].Should().ContainSingle().Which.Should().Equal("Twelve", "words");
        ShouldSayWhatItSaid(words[0], words[1], name);
    }

    /// <summary>Asserts that each page has every word it had, as many times: more, where the update gave MuPDF back what it had lost.</summary>
    private static void ShouldSayWhatItSaid(string[][] before, string[][] after, string file)
    {
        after.Length.Should().BeGreaterThanOrEqualTo(before.Length, $"{file} updated keeps its pages");

        for (var page = 0; page < before.Length; page++)
        {
            var left = after[page].CountBy(word => word).ToDictionary();
            before[page].CountBy(word => word).Where(word => left.GetValueOrDefault(word.Key) < word.Value)
                .Should().BeEmpty($"page {page} of {file} says the words it said, as often");
        }
    }
}
