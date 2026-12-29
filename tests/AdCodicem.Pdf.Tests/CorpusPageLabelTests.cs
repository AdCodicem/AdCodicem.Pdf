using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice on the corpus: every page of a document with a <c>/PageLabels</c> tree shows the label qpdf gives it,
/// and keeps it through edits that move, remove and insert pages, saved either way.
/// </summary>
/// <remarks>
/// pdf.js's labels, and the labels of merged documents, are held by the integration suite and by
/// <c>CorpusAssemblyTests</c>.
/// </remarks>
public class CorpusPageLabelTests
{
    /// <summary>The documents qpdf labels; the encrypted ones are skipped until M16 reads what their encryption hides.</summary>
    public static TheoryData<string> Labeled => [.. Corpus.PathsWhere(document => document.Expect.PageLabels is not null)];

    [Theory]
    [MemberData(nameof(Labeled))]
    public void Every_page_shows_the_label_qpdf_gives_it(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.Encrypted, $"{entry.Name} is encrypted: its pages are read once M16 decrypts them");
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_page_shows_the_label_qpdf_gives_it)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = Open(entry);

        PageLabelTests.Labels(document.Pages.Labels, document.Pages.Count).Should().Equal(entry.Expect.PageLabels!, $"{entry.Name}: qpdf's labels");
    }

    [Theory]
    [MemberData(nameof(Labeled))]
    public void Edits_keep_each_page_s_label_with_it(string file)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.Encrypted, $"{entry.Name} is encrypted: its pages are read once M16 decrypts them");
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Edits_keep_each_page_s_label_with_it)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = Open(entry);
        var expected = new List<string>(entry.Expect.PageLabels!);
        var pages = document.Pages;

        // The last page first, then the first page removed where another remains, then a blank page after the new first.
        pages.Move((PdfPageIndex)(pages.Count - 1), (PdfPageIndex)0);
        expected.Insert(0, expected[^1]);
        expected.RemoveAt(expected.Count - 1);

        if (pages.Count > 1)
        {
            pages.RemoveAt((PdfPageIndex)1);
            expected.RemoveAt(1);
        }

        pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);
        expected.Insert(1, Next(document, entry));

        PageLabelTests.Labels(pages.Labels, pages.Count).Should().Equal(expected, $"{entry.Name}: the labels after the edits");

        foreach (var mode in (PdfSaveMode[])[PdfSaveMode.Incremental, PdfSaveMode.FullRewrite])
        {
            using var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            using var saved = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);

            PageLabelTests.Labels(saved.Pages.Labels, saved.Pages.Count).Should().Equal(expected, $"{entry.Name}: the labels saved by {mode}");
        }

        // The page inserted continues the label of the page before it, the source's last: qpdf's label of that page, its number
        // one further.
        static string Next(PdfDocument document, CorpusDocument entry)
        {
            var before = document.Pages.Labels.LabelAt(0);
            PdfPageLabels.Format(before, PdfReaderLimits.Default.MaxPageLabelLength).Should().Be(entry.Expect.PageLabels![^1]);
            return PdfPageLabels.Format(before.After(1), PdfReaderLimits.Default.MaxPageLabelLength);
        }
    }

    private static PdfDocument Open(CorpusDocument entry) =>
        new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(entry.File), cancellationToken: TestContext.Current.CancellationToken);
}
