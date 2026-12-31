using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What veraPDF asks of the annotations of a tagged document, and of what the library says a claim breaks.</summary>
[Collection(VeraPdfCollection.Name)]
public class AnnotationVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private const string Chapter = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";

    private static readonly PdfRectangle Line = new(80, 300, 220, 314);

    private readonly VeraPdfReferee _veraPdf = new(referee);

    /// <summary>PDF/UA-1 has a popup in the structure, and PDF/UA-2 out of it.</summary>
    [Fact]
    public async Task A_popup_is_placed_as_the_part_claimed_asks()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        string[] ua1 = [Corpus.PathOf(Chapter), output.PathOf("annotation-ua1-popup.pdf"), output.PathOf("annotation-ua1-popup-out.pdf")];
        var ua2 = output.PathOf("annotation-ua2-popup.pdf");

        using (var document = (PdfDocument)new PdfReader().Open(ua1[0], cancellationToken: token))
        {
            var (_, window) = WindowedAnnotation.Put(document, (PdfPageIndex)1, Line);
            document.Save(ua1[1], cancellationToken: token);
            var bare = ((PdfDictionary)document.GetObject(window)).Clone();
            bare.Remove(PdfName.Get("StructParent"));
            bare.Remove(PdfName.Get("Contents"));
            document.SetObject(window, bare);
            document.Save(ua1[2], cancellationToken: token);
        }

        using (var document = (PdfDocument)new PdfReader().Open(PdfUA2Document.Build(), cancellationToken: token))
        {
            _ = WindowedAnnotation.Put(document, (PdfPageIndex)0, new PdfRectangle(80, 100, 90, 110));
            document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(80, 80, 80, 80), new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));
            new PdfAnnotator().Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(80, 60, 90, 70), highlight => highlight.OnlyWhenPrinted()));
            document.Save(ua2, cancellationToken: token);
        }

        var rules = await _veraPdf.FailedRulesAsync("ua1", ua1, ofInput: true);
        rules[1].Keys.Should().BeEquivalentTo(rules[0].Keys);
        rules[2].Keys.Except(rules[0].Keys).Should().BeEquivalentTo("7.18.1-1", "7.18.1-2");
        (await _veraPdf.FailedUaRulesAsync(ua2, part: 2)).Should().BeEmpty();
    }

    [Fact]
    public async Task What_describes_an_annotation_needs_a_language()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        string[] paths = [Corpus.PathOf(Chapter), output.PathOf("annotation-ua1-language.pdf")];

        using (var document = (PdfDocument)new PdfReader().Open(paths[0], cancellationToken: token))
        {
            var catalog = document.Catalog!.Clone();
            catalog.Remove(PdfName.Get("Lang"));
            document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Target(), catalog);
            new PdfAnnotator(options => options.RemoveBrokenClaims()).Add(document, (PdfPageIndex)1, PdfHighlight.Over(Line));
            document.Save(paths[1], cancellationToken: token).Report.Entries.Select(entry => entry.Code)
                .Should().Equal(PdfOperationCode.AnnotateConformanceClaimRemoved, PdfOperationCode.AnnotateTagAppended);
        }

        var rules = await _veraPdf.FailedRulesAsync("ua1", paths, ofInput: true);
        rules[1].Keys.Except(rules[0].Keys).Should().Contain(["5-1", "7.2-24"], "the first is the claim, which was taken out");
    }

    [Theory]
    [InlineData("highlight", true)]
    [InlineData("uri", true)]
    [InlineData("structured", true)]
    [InlineData("bare", false)]
    [InlineData("page", false)]
    public async Task An_annotation_keeps_a_pdfua2_claim_as_verapdf_reads_it(string kind, bool isHeld)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string names = "/Names << /Dests << /Names [(bare) [4 0 R /Fit] (structured) << /D [4 0 R /Fit] /SD [14 0 R /Fit] >>] >> >>";
        using var document = new PdfReader().Open(PdfUA2Document.Build(catalog: names), cancellationToken: TestContext.Current.CancellationToken);
        PdfAnnotationSpec annotation = kind switch
        {
            "highlight" => PdfHighlight.Over(Line),
            "uri" => PdfLink.In(Line, PdfLinkTarget.ToUri("https://example.com/")),
            "page" => PdfLink.In(Line, PdfLinkTarget.ToPage((PdfPageIndex)1)),
            _ => PdfLink.In(Line, PdfLinkTarget.ToNamedDestination(kind)),
        };
        var path = output.PathOf($"annotation-ua2-{kind}.pdf");

        if (!isHeld)
        {
            FluentActions.Invoking(() => new PdfAnnotator().Add(document, (PdfPageIndex)0, annotation)).Should().Throw<PdfConformanceException>();
            new PdfAnnotator(options => options.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, annotation);
        }
        else
        {
            new PdfAnnotator().Add(document, (PdfPageIndex)0, annotation);
        }

        document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        (await _veraPdf.FailedUaRulesAsync(path, part: 2)).Keys.Should().BeEquivalentTo(isHeld ? [] : (string[])["5-1", "8.8-1"]);
    }
}
