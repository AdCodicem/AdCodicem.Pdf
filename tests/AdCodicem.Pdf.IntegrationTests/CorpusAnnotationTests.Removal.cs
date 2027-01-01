using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <content>What pikepdf lists of the annotations a document keeps once some are taken out.</content>
public partial class CorpusAnnotationTests
{
    private const string Reviewed = "vendor/opf-format-corpus/reader10-openoffice32-annotated-object-streams.pdf";
    private const string Thread = "documents/contract/pikepdf-contract-fr-review-thread.pdf";
    private const string Attached = "vendor/opf-format-corpus/pdfmaker10-word-file-attachment-annotation.pdf";

    /// <summary>What is taken out of a document, how many annotations go, and how the listing of those that stay is told from that of all.</summary>
    private static readonly (string File, Action<PdfAnnotationFilterBuilder> Filter, int Count, Func<IEnumerable<(int Page, string? Subtype, string? Author)>, IEnumerable<(int Page, string? Subtype, string? Author)>> Stay, PdfOperationCode[] Reported)[] Removals =
    [
        (Reviewed, filter => filter.OfSubtype(PdfAnnotationSubtype.Highlight), 2, static all => all.Take(2), []),
        (Reviewed, filter => filter.By("AnJackson"), 4, static _ => [], []),
        (Thread, filter => filter.OfSubtype(PdfAnnotationSubtype.Highlight), 8, static all => all.Where(static annotation => annotation.Subtype is "Caret" or "StrikeOut"), [PdfOperationCode.AnnotateRepliesRemoved]),
        (Attached, filter => filter.OfSubtype(PdfAnnotationSubtype.FileAttachment), 1, static _ => [], [PdfOperationCode.AnnotateAttachmentRemoved]),
        (Chapter, filter => filter.OnPages(0, 3).OfSubtype(PdfAnnotationSubtype.Link), 28, static all => all.Where(static annotation => annotation.Page is not (0 or 3)), []),
        (Chapter, filter => filter.OfSubtype(PdfAnnotationSubtype.Link), 49, static _ => [], []),
    ];

    [Fact]
    public async Task Removing_by_subtype_or_author_takes_popups_and_replies_along()
    {
        var paths = new List<string>();

        foreach (var (file, filter, count, _, reported) in Removals)
        {
            foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
            {
                using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
                new PdfAnnotator().Remove(document, filter).Should().Be(count, file);
                paths.Add(output.PathOf($"annotations-removed-{paths.Count}.pdf"));
                document.Save(paths[^1], new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken).Report.Entries.Select(static entry => entry.Code).Should().Equal(reported, file);
            }
        }

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var listings = await new PikepdfReferee(referee).AnnotationTiesAsync([.. Removals.Select(static removal => Corpus.PathOf(removal.File)), .. paths]);

        for (var i = 0; i < paths.Count; i++)
        {
            var (file, _, _, stay, _) = Removals[i / 2];
            var (before, after) = (listings[i / 2], listings[Removals.Length + i]);
            after.Annotations.Should().Equal(stay(before.Annotations), paths[i]);
            after.Dangling.Should().BeSubsetOf(before.Dangling, file);
            after.Unowned.Should().BeLessThanOrEqualTo(before.Unowned, file);
            after.Problems.Should().BeLessThanOrEqualTo(before.Problems, file);
        }
    }
}
