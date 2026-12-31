using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Annotations taken out of the PDF/UA-1 documents of <see cref="TaggedVolume"/>, and ones put there drawn into their pages, held to veraPDF: none fails a
/// rule it passed.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class AnnotationRemovalVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task A_tagged_document_fails_no_PDF_UA_rule_it_passed_once_its_annotations_are_taken_out_or_flattened()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var paths = new List<string>();

        foreach (var file in TaggedVolume.Files)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            _ = new PdfAnnotator().Remove(document, static filter => filter.OnPages(0).OfSubtype(PdfAnnotationSubtype.Link));
            _ = new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default);
            paths.Add(output.PathOf($"annotations-removed-ua-{paths.Count}.pdf"));
            _ = document.Save(paths[^1], cancellationToken: TestContext.Current.CancellationToken);
        }

        foreach (var file in TaggedVolume.Files)
        {
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var annotator = new PdfAnnotator();
            var page = (PdfPageIndex)0;
            var box = document.Pages[page].CropBox;
            var (left, bottom) = (box.Left + 20, box.Bottom + 20);
            _ = annotator.Add(document, page, PdfHighlight.Over(new PdfRectangle(left, bottom, left + 60, bottom + 12), static mark => mark.Saying("Marked")));
            _ = annotator.Add(document, page, PdfFreeText.In(new PdfRectangle(left + 80, bottom, left + 200, bottom + 40), "Approved"));
            _ = annotator.Add(document, page, PdfNote.At(left + 220, bottom + 30, static note => note.Saying("See the next page")));

            new PdfStamper(static options => options.RemoveBrokenClaims()).Stamp(document, PdfStamp.CreateBuilder().Drawing(40, 40, static canvas => canvas.Content.Rectangle(0, 0, 40, 40).Fill()).OnlyWhenPrinted().OnPages(0).Build());

            annotator.Flatten(document).Should().BeGreaterThanOrEqualTo(4, file);
            paths.Add(output.PathOf($"annotations-removed-ua-{paths.Count}.pdf"));
            _ = document.Save(paths[^1], cancellationToken: TestContext.Current.CancellationToken);
        }

        var failed = await new VeraPdfReferee(referee).FailedRulesAsync("ua1", [.. TaggedVolume.Files, .. paths]);

        for (var i = 0; i < paths.Count; i++)
        {
            var source = i % TaggedVolume.Files.Length;
            failed[TaggedVolume.Files.Length + i].Keys.Should().BeSubsetOf(failed[source].Keys, $"{TaggedVolume.Files[source]}, {(i == source ? "removed" : "flattened")}");
        }
    }
}
