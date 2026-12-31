using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a <see cref="PdfCaret"/> is written as.</summary>
public sealed class CaretAnnotationTests
{
    private static readonly PdfPageIndex First = (PdfPageIndex)0;

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_caret_points_from_below_at_where_a_text_goes(PdfSaveMode mode)
    {
        using var document = Open();
        _ = new PdfAnnotator().Add(document, First, PdfCaret.At(100, 60, static caret => caret.Saying("the")));

        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var caret = written.Annotations.Should().ContainSingle().Which.Should().BeOfType<PdfCaretAnnotation>().Subject;
            caret.Area.Should().Be(new PdfRectangle(96, 52, 104, 60));
            caret.IsParagraph.Should().BeFalse();
            caret.Color.Should().Be(new PdfRgbColor(1, 0, 0));
            caret.Flags.Should().Be(PdfAnnotationFlags.Print);
            var entries = Dictionary(written, caret);
            entries.ContainsKey(PdfName.Get("Sy")).Should().BeFalse();
            entries.ContainsKey(PdfName.Get("RD")).Should().BeFalse();
            DrawingOf(written, caret).Should().Be("1 0 0 rg\n4 8 m\n3.52 4 2 0.96 0 0 c\n8 0 l\n6 0.96 4.48 4 4 8 c\nh\nf\n");
        }
    }

    [Fact]
    public void The_mark_of_a_paragraph_is_drawn_right_of_the_caret_which_the_rectangle_says()
    {
        using var document = Open();

        var caret = (PdfCaretAnnotation)new PdfAnnotator().Add(document, First, PdfCaret.At(100, 60, static caret => caret.OfHeight(16).NewParagraph()));

        caret.IsParagraph.Should().BeTrue();
        caret.Area.Should().Be(new PdfRectangle(92, 44, 120, 60));
        Dictionary(document, caret).GetArray(PdfName.Get("RD"))!.Select(static side => side.AsNumber()).Should().Equal(0, 0, 12, 0);
        DrawingOf(document, caret).Should().Contain("28 16 m\n", "the mark ends where the rectangle does").And.EndWith("h\nf\n");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(1e10)]
    [InlineData(0.00001)]
    public void A_caret_has_a_height(double height) =>
        FluentActions.Invoking(() => PdfCaret.At(0, 0, caret => caret.OfHeight(height))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfCaret.Height));

    [Fact]
    public void A_caret_is_told_of_by_a_callback_that_is_there() =>
        FluentActions.Invoking(() => PdfCaret.At(0, 0, null!)).Should().Throw<ArgumentNullException>();

    private static string DrawingOf(PdfDocument document, PdfAnnotation annotation) =>
        Encoding.Latin1.GetString(Dictionary(document, annotation).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Decode().Span);

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDocument Open() => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""]));
}
