using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfAnnotator.DrawMissingAppearances"/> gives the annotations of a file that have no appearance.</summary>
public sealed class MissingAppearanceTests
{
    private const string Quads = "/QuadPoints [20 212 120 212 20 200 120 200]";
    private static readonly int[] Corners = [20, 212, 120, 212, 20, 200, 120, 200];
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_highlight_is_drawn_as_one_we_write_and_keeps_what_it_says(PdfSaveMode mode)
    {
        using var document = Open(
            file => file.WithObject(40, $"<< /Subtype /Highlight /Rect [0 0 1 1] /T (A) /C [1 0.5 0] /CA 0.5 /AS /Off /AP << /N << /On null >> >> {Quads} >>"),
            $"/Annots [40 0 R << /Subtype /Highlight /Contents (direct) {Quads} >>]");
        var alike = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), highlight => highlight.Colored(new PdfRgbColor(1, 0.5, 0)).Faded(0.5)));

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(0, "none is without any more");
        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            saved.Report.Entries.Should().BeEmpty();
            var read = written.Annotations.Cast<PdfHighlightAnnotation>().ToArray();
            read.Should().OnlyContain(annotation => annotation.HasAppearance && annotation.Area == new PdfRectangle(20, 200, 120, 212));
            read[0].Author.Should().Be("A");
            read[1].Contents.Should().Be("direct");
            read[1].Color.Should().BeNull("what the file does not say stays unsaid");
            Drawing(document, 0).Should().Equal(Drawing(document, 2), "it says the same as the one written");
            alike.HasAppearance.Should().BeTrue();
        }
    }

    [Fact]
    public void What_the_filter_leaves_or_has_an_appearance_or_has_none_to_have_is_passed_over()
    {
        using var document = Open(
            file => file.Stream(40, "/Subtype /Form /BBox [0 0 1 1]", "f"),
            $"/Annots [<< /Subtype /Highlight /T (A) {Quads} /AP << /N 40 0 R >> >> << /Subtype /Highlight /T (B) {Quads} >> << /Subtype /Link >> << /Subtype /Popup >> << /Subtype /Widget >>]");

        Annotator.DrawMissingAppearances(document, filter => filter.By("A")).Should().Be(0);
        Annotator.DrawMissingAppearances(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Popup)).Should().Be(0);
        document.Changes.Should().BeNull();
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Widget))).Should().Throw<ArgumentException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, (PdfAnnotationFilter)null!)).Should().Throw<ArgumentNullException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(null!, PdfAnnotationFilter.Default)).Should().Throw<ArgumentNullException>().WithParameterName("document");
    }

    [Fact]
    public void What_cannot_be_drawn_is_reported_for_each_page_and_kind()
    {
        using var document = Open(
            "/Annots [<< /Subtype /Highlight >> << /Subtype /Highlight /QuadPoints [1 1 2 1 1 1 2 1] >> << /Subtype /Custom >> << /Subtype /Sound >> << >>]",
            $"/Annots [<< /Subtype /Highlight /QuadPoints [1 1 2 1 1 1 2 1 20 212 120 212 20 200 120 200] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1, "a quad that covers nothing is left out of the drawing");

        document.PendingReport.Entries.Select(entry => (entry.Code, entry.PageIndex, entry.Message)).Should().Equal(
            (PdfOperationCode.AnnotationNotDrawn, (PdfPageIndex)0, "2 annotation(s) (Highlight) of the page have no appearance, and were given none."),
            (PdfOperationCode.AnnotationNotDrawn, (PdfPageIndex)0, "3 annotation(s) (of another kind) of the page have no appearance, and were given none."));
    }

    [Fact]
    public void A_drawing_that_breaks_the_claim_of_the_document_is_refused_or_takes_the_claim_out()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("vendor/verapdf/pdfa1b-annotations-pass.pdf"));
        var id = document.Pages[(PdfPageIndex)0].Id!.Value;
        var page = ((PdfDictionary)document.GetObject(id)).Clone();
        var highlight = new PdfDictionary(2);
        highlight.Set(PdfName.Subtype, PdfName.Get("Highlight"));
        highlight.Set(PdfName.Get("QuadPoints"), new PdfArray([.. Corners.Select(static number => PdfInteger.Create(number))]));
        page.Set(PdfName.Get("Annots"), new PdfArray([highlight]));
        document.SetObject(id, page);
        var before = document.ChangeState;

        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default)).Should().Throw<PdfConformanceException>();
        document.ChangeState.Should().Be(before);
        document.Annotations.Made.Should().BeEmpty();
        new PdfAnnotator(options => options.RemoveBrokenClaims()).DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateConformanceClaimRemoved);
    }

    private static byte[] Drawing(PdfDocument document, int at) =>
        document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![at].AsDictionary().GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N"))!.Decode().ToArray();

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static PdfDocument Open(Action<TestPdfBuilder> more, params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: more));
}
