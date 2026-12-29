using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Every committed document with a line stamped on every page, put to PyMuPDF (M09, slice 1): MuPDF, which shares nothing with
/// poppler, finds the words each page had and the stamp's.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PyMuPdfStampRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> DocumentsWithText => StampedOutput.DocumentsWithText;

    [Theory]
    [MemberData(nameof(DocumentsWithText))]
    public async Task A_stamped_page_says_its_words_and_the_stamp(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // An update, whose pages' objects are the only ones replaced, where poppler is given a rewrite.
        var (path, unverified) = StampedOutput.Write(output, file, "stamp-pymupdf", PdfSaveMode.Incremental);

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", "words", referee.Map(file), referee.Map(path));
        exitCode.Should().Be(0, $"PyMuPDF opens {file}, stamped and not: {stderr}");
        var words = JsonSerializer.Deserialize<string[][][]>(stdout)!;
        StampedOutput.ShouldSayTheirWordsAndTheStamp(file, words[0], words[1], unverified);
    }
}
