using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>A footer put on the committed documents that have page labels (M09, slice 5), which it says as qpdf and pdf.js read them.</summary>
public sealed class CorpusHeaderFooterTests
{
    public static TheoryData<string> LabeledDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.PageLabels is not null && !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost)];

    [Theory]
    [MemberData(nameof(LabeledDocuments))]
    public void Footers_show_the_labels_viewers_show(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Footers_show_the_labels_viewers_show)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        new PdfStamper().Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{label} — {page}/{pages}")).KeepMargins(24, 10).Build());
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        using var stamped = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
        var labels = entry.Expect.PageLabels!;

        for (var i = 0; i < stamped.Pages.Count; i++)
        {
            var page = StampedPage.Of(stamped, i);
            var drawn = new[] { page.Prefix, page.Suffix }.Single(content => content.Contains("/Artifact", StringComparison.Ordinal));
            var line = ShownText.Of(drawn[drawn.IndexOf("/Artifact", StringComparison.Ordinal)..], page.Resources).Should().ContainSingle().Subject;
            line.Text.Should().Be($"{labels[i]} — {i + 1}/{labels.Length}", $"page {i} of {entry.Name}");

            // At the foot of the page as its reader sees it.
            var seen = ContentMatrix.OfPage(document.Pages[(PdfPageIndex)i]);
            seen.Apply(line.X, line.Y).Y.Should().BeInRange(10, 24.4);
        }
    }
}
