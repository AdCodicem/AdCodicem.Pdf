using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Annotations taken out of the PDF/UA-1 documents of <see cref="TaggedVolume"/>, held to veraPDF: none fails a
/// rule it passed.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class AnnotationRemovalVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task A_tagged_document_fails_no_PDF_UA_rule_it_passed_once_its_annotations_are_taken_out()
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

        var failed = await new VeraPdfReferee(referee).FailedRulesAsync("ua1", [.. TaggedVolume.Files, .. paths]);

        for (var i = 0; i < paths.Count; i++)
        {
            failed[TaggedVolume.Files.Length + i].Keys.Should().BeSubsetOf(failed[i].Keys, TaggedVolume.Files[i]);
        }
    }
}
