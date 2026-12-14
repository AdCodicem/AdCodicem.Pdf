using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice on the corpus: the labeled documents the milestone names, merged, keep each page's label under
/// <see cref="PdfPageLabelPlan.Keep"/>, and show the labels asked for under the other plans.
/// </summary>
/// <remarks>pdf.js and qpdf read the same merged sets in the integration suite's <c>PageLabelRefereeTests</c>.</remarks>
public partial class CorpusAssemblyTests
{
    /// <summary>
    /// The labeled documents the milestone's acceptance names: labels from index 7 only, lower roman then decimal from 78; a
    /// redundant second range; a UTF-16LE prefix; 56 pages in one decimal range.
    /// </summary>
    internal static readonly string[] LabeledSet =
    [
        "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf",
        "vendor/docentric/fop-factur-x-visualization.pdf",
        "vendor/pdf-association/handwritten-utf16le-strings.pdf",
        "vendor/opf-format-corpus/distiller952-pscript5-kb-pdf-risk-inventory.pdf",
    ];

    [Fact]
    public void Page_labels_follow_their_pages()
    {
        var (labels, _) = LabelsOfMergedSet(AssemblySettings.Default);

        labels.Should().Equal(LabeledSet.SelectMany(file => Corpus.Get(file).Expect.PageLabels!), "each page keeps the label qpdf gives it in its own document");
    }

    [Fact]
    public void Continuous_pagination_shows_the_labels_asked_for()
    {
        var (continuous, pages) = LabelsOfMergedSet(AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.Continuous });
        continuous.Should().Equal(Enumerable.Range(1, pages).Select(page => page.ToString(CultureInfo.InvariantCulture)));

        var prefixes = new[] { "A-", "Annexe 2-", string.Empty, "D-" };
        var (perPart, _) = LabelsOfMergedSet(AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.PerPart, PageLabelPrefixes = prefixes });
        perPart.Should().Equal(LabeledSet.SelectMany((file, part) =>
            Enumerable.Range(1, Corpus.Get(file).Expect.Pages!.Value).Select(page => prefixes[part] + page.ToString(CultureInfo.InvariantCulture))));
    }

    /// <summary>Merges <see cref="LabeledSet"/> whole, in order, under <paramref name="settings"/>, and reads back the labels.</summary>
    internal static (string[] Labels, int Pages) LabelsOfMergedSet(AssemblySettings settings)
    {
        var documents = LabeledSet.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToArray();

        try
        {
            using var output = new MemoryStream();
            _ = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))],
                output, null, default, settings);
            using var merged = new PdfReader().Open(output.ToArray());
            return (PageLabelTests.Labels(merged.Pages.Labels, merged.Pages.Count), merged.Pages.Count);
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }
}
