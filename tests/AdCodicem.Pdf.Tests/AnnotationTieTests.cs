using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>How <see cref="AnnotationWriter"/> ties an annotation to another, the one it answers and the window of its text, and finds the one answered.</summary>
public sealed class AnnotationTieTests
{
    private const string Written = "/Annots [<< /Subtype /Link /Rect [0 0 1 1] >> << /Subtype /Square /Rect [10 10 30 30] /Contents (Here) >>]";

    private static readonly PdfHighlight Said = PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), static highlight => highlight.Saying("Agreed"));
    private static readonly PdfPageIndex First = (PdfPageIndex)0;

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_answer_names_what_it_answers_and_the_window_of_its_text(PdfSaveMode mode)
    {
        using var document = Open("");
        var parent = new PdfAnnotator().Add(document, First, Said);

        var answer = Answer(document, parent, new AnnotationWindow(IsOpen: true));

        answer.Parent.Should().Be(new PdfAnnotationParent(parent.Id!.Value, PdfAnnotationRelation.Reply));
        document.Annotations.Select(annotation => annotation.Subtype!.Value.Value).Should().Equal("Highlight", "Highlight", "Popup");
        document.Annotations.ElementAt(1).Should().Be(answer);
        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var read = written.Annotations.ToArray();
            ((PdfHighlightAnnotation)read[1]).Parent!.Id.Should().Be(read[0].Id!.Value);
            var popup = read[2].Should().BeOfType<PdfPopupAnnotation>().Subject;
            popup.Parent.Should().Be(read[1].Id);
            popup.IsOpen.Should().BeTrue();
            popup.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate);
            popup.HasAppearance.Should().BeFalse();
            ((PdfReference)Dictionary(written, read[1]).GetRaw(PdfName.Get("Popup"))!).Id.Should().Be(popup.Id!.Value);
            written.Version.ToString().Should().Be("1.7");
        }
    }

    [Fact]
    public void An_annotation_written_in_its_page_is_made_an_object_to_be_answered_and_is_found_again()
    {
        using var document = Open(Written);
        var parent = document.Annotations.Last();
        parent.Id.Should().BeNull();

        var first = Answer(document, parent);
        var second = Answer(document, parent);

        var made = document.Annotations.ElementAt(1);
        made.Should().BeOfType<PdfSquareAnnotation>().Which.Contents.Should().Be("Here");
        first.Parent!.Id.Should().Be(made.Id!.Value);
        second.Parent.Should().Be(first.Parent);
        document.Annotations.Should().HaveCount(4);
    }

    [Fact]
    public void An_annotation_is_found_where_the_edits_moved_it()
    {
        using var document = Open("", "", Written);
        var parent = document.Annotations.Last();
        var added = new PdfAnnotator().Add(document, (PdfPageIndex)2, Said);
        document.Pages.RemoveAt(First);
        var holder = document.Pages[(PdfPageIndex)1];
        var page = holder.Dictionary.Clone();
        var annotations = page.GetArray(PdfName.Get("Annots"))!.Clone();
        annotations.RemoveAt(0);
        page.Set(PdfName.Get("Annots"), annotations);
        document.SetObject(holder.Id!.Value, page);

        document.Annotations.Locate(parent).Should().Match<AnnotationPlace>(place => place.Page.Index.Value == 1 && place.Position == 0 && place.Id == null);
        document.Annotations.Locate(added).Should().Match<AnnotationPlace>(place => place.Page.Index.Value == 1 && place.Position == 1 && place.Id == added.Id);
        Answer(document, parent).Page.Value.Should().Be(1);
    }

    [Fact]
    public void An_annotation_the_document_no_longer_has_or_never_gave_is_refused()
    {
        using var document = Open(Written, "", Written);
        using var other = Open(Written);
        var gone = document.Annotations.Last();
        var foreign = other.Annotations.Last();
        var removed = document.Annotations.First();
        document.Pages.RemoveAt((PdfPageIndex)2);
        var page = document.Pages[First].Dictionary.Clone();
        page.Set(PdfName.Get("Annots"), new PdfArray(0));
        document.SetObject(document.Pages[First].Id!.Value, page);

        foreach (var absent in new[] { gone, removed })
        {
            FluentActions.Invoking(() => document.Annotations.Locate(absent)).Should().Throw<ArgumentException>().WithMessage("*no longer has*");
        }

        page = page.Clone();
        _ = page.Remove(PdfName.Get("Annots"));
        document.SetObject(document.Pages[First].Id!.Value, page);
        FluentActions.Invoking(() => document.Annotations.Locate(removed)).Should().Throw<ArgumentException>().WithMessage("*no longer has*");
        FluentActions.Invoking(() => document.Annotations.Locate(foreign)).Should().Throw<ArgumentException>().WithMessage("*not one this document gave*");
    }

    [Fact]
    public void An_answer_and_its_window_are_in_the_layer_of_what_is_answered()
    {
        using var document = Open("");
        var parent = new PdfAnnotator().Add(document, First, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), static highlight => highlight.InLayer("Review")));

        Answer(document, parent, new AnnotationWindow(IsOpen: false)).Layer.Should().Be("Review");

        document.Annotations.Should().HaveCount(3).And.OnlyContain(annotation => annotation.Layer == "Review");
    }

    [Theory]
    [InlineData(100, 700, 120, 720, 120, 600, 300, 720)]
    [InlineData(590, 780, 610, 800, 432, 672, 612, 792)]
    [InlineData(-50, 10, -30, 30, 0, 0, 180, 120)]
    public void A_window_lies_beside_its_annotation_within_the_page(double left, double bottom, double right, double top, double l, double b, double r, double t) =>
        AnnotationWindow.Beside(new PdfRectangle(left, bottom, right, top), new PdfRectangle(0, 0, 612, 792)).Should().Be(new PdfRectangle(l, b, r, t));

    [Fact]
    public void A_window_is_no_larger_than_the_page() =>
        AnnotationWindow.Beside(new PdfRectangle(5, 5, 25, 25), new PdfRectangle(0, 0, 100, 50)).Should().Be(new PdfRectangle(0, 0, 100, 50));

    private static PdfMarkupAnnotation Answer(PdfDocument document, PdfAnnotation answered, AnnotationWindow? window = null) =>
        (PdfMarkupAnnotation)AnnotationWriter.Answer(
            document,
            answered,
            Said,
            judge => AnnotationDraft.Of(Said, judge) with { Window = window },
            PdfConformancePolicy.RefuseConformanceLoss,
            new Lazy<PdfFontRegistry>(static () => new PdfFontRegistry()));

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));
}
