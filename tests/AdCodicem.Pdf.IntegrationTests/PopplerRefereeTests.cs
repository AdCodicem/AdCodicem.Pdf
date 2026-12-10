namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins what poppler — <c>pdfinfo</c> and <c>pdftotext</c>, a second engine beside qpdf — reads of the committed
/// originals: the page count the manifest records, and text where the manifest says there is some.</summary>
/// <remarks>
/// A rewrite or an update is held to the same answers after it as before: the same pages counted, the same text
/// extracted. Five damaged documents are ones poppler cannot open at all, where qpdf and the reader recover them;
/// they are named, so that a sixth is a regression of the referee to look at. What poppler repairs in an original to
/// answer is recorded in the test's output, not failed on: the corpus holds damaged files on purpose.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class PopplerRefereeTests(RefereeContainer referee)
{
    /// <summary>The documents <c>pdfinfo</c> cannot count the pages of, and why.</summary>
    private static readonly Dictionary<string, string> Unopenable = new(StringComparer.Ordinal)
    {
        ["documents/damaged/invoice-no-xref.pdf"] = "no trailer, and poppler does not rebuild one",
        ["documents/damaged/invoice-truncated-tail.pdf"] = "no trailer, and poppler does not rebuild one",
        ["documents/damaged/libreoffice-invoice-fr-no-xref.pdf"] = "no trailer, and poppler does not rebuild one",
        ["documents/damaged/reader10-openoffice32-annotated-object-streams-shifted-offsets.pdf"] =
            "its trailer is the dictionary of a cross-reference stream the shifted offsets hide, which poppler does not find",
        ["vendor/pikepdf/handwritten-cyclic-toc.pdf"] = "a page tree whose /Count is null",
    };

    private readonly PopplerReferee _poppler = new(referee);

    public static TheoryData<string> WithPageCount => Theory(Corpus.PathsWhere(document =>
        document.Origin != "remote" && document.Expect.Pages is not null));

    public static TheoryData<string> WithText => Theory(Corpus.PathsWhere(document =>
        document.Origin != "remote" && document.Expect.HasExtractableText == true));

    [Theory]
    [MemberData(nameof(WithPageCount))]
    public async Task Pdfinfo_counts_the_pages_the_manifest_records(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var entry = Corpus.Get(file);
        var (pages, repairs) = await _poppler.PageCountAsync(file, entry.Expect.Password);
        RefereeRepairs.Record("pdfinfo", file, repairs);

        if (Unopenable.TryGetValue(file, out var reason))
        {
            pages.Should().BeNull(reason);
            return;
        }

        pages.Should().Be(entry.Expect.Pages);
    }

    [Theory]
    [MemberData(nameof(WithText))]
    public async Task Pdftotext_extracts_text_where_the_manifest_says_there_is_some(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (text, repairs) = await _poppler.TextAsync(file, Corpus.Get(file).Expect.Password);
        RefereeRepairs.Record("pdftotext", file, repairs);

        text.Should().NotBeNullOrWhiteSpace();
    }

    private static TheoryData<string> Theory(IReadOnlyList<string> paths)
    {
        var data = new TheoryData<string>();

        foreach (var path in paths)
        {
            data.Add(path);
        }

        return data;
    }
}
