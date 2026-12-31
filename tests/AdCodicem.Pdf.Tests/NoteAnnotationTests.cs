using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a <see cref="PdfNote"/> is written as.</summary>
public sealed class NoteAnnotationTests
{
    private static readonly PdfPageIndex First = (PdfPageIndex)0;
    private static readonly PdfAnnotator Annotator = new();

    public static TheoryData<string> Icons => [.. PdfNoteIcon.KnownValues.Select(static icon => icon.Value)];

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_note_is_an_icon_of_a_fixed_size_and_the_window_of_its_text(PdfSaveMode mode)
    {
        using var document = Open("");

        var added = Annotator.Add(document, First, PdfNote.At(50, 120, static note => note.Saying("À vérifier").By("Me Martin").Showing(PdfNoteIcon.Comment).Open()));

        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var read = written.Annotations.ToArray();
            read.Should().HaveCount(2);
            var note = read[0].Should().BeOfType<PdfNoteAnnotation>().Subject;
            note.Name.Should().Be(added.Name);
            note.Area.Should().Be(new PdfRectangle(50, 100, 70, 120));
            note.Icon.Should().Be(PdfNoteIcon.Comment);
            note.IsOpen.Should().BeTrue();
            note.Contents.Should().Be("À vérifier");
            note.Author.Should().Be("Me Martin");
            note.Color.Should().Be(new PdfRgbColor(1, 1, 0));
            note.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate);
            note.HasAppearance.Should().BeTrue();
            note.Parent.Should().BeNull();
            read[1].Should().BeOfType<PdfPopupAnnotation>().Which.Should().Match<PdfPopupAnnotation>(popup => popup.Parent == note.Id && popup.IsOpen);
        }
    }

    [Fact]
    public void A_note_not_told_otherwise_is_a_sheet_whose_window_is_closed()
    {
        using var document = Open("");

        var note = (PdfNoteAnnotation)Annotator.Add(document, First, PdfNote.At(50, 120));

        note.Icon.Should().Be(PdfNoteIcon.Note);
        note.IsOpen.Should().BeFalse();
        document.Annotations.OfType<PdfPopupAnnotation>().Should().ContainSingle().Which.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void A_window_is_seen_where_its_note_is_and_names_its_page()
    {
        using var document = Open("");

        _ = Annotator.Add(document, First, PdfNote.At(50, 120) with { Visibility = PdfAnnotationVisibility.OnlyWhenPrinted });

        var popup = document.Annotations.OfType<PdfPopupAnnotation>().Single();
        popup.Flags.Should().HaveFlag(PdfAnnotationFlags.NoView).And.HaveFlag(PdfAnnotationFlags.Print);
        ((PdfReference)((PdfDictionary)document.GetObject(popup.Id!.Value)).GetRaw(PdfName.Get("P"))!).Id.Should().Be(document.Pages[First].Id!.Value);
    }

    [Theory]
    [MemberData(nameof(Icons))]
    public void Each_icon_is_a_drawing_of_its_own_in_the_note_s_color(string name)
    {
        var icon = PdfNoteIcon.Create(name);
        var drawing = DrawingOf(PdfNote.At(0, 20, note => note.Showing(icon).Colored(new PdfRgbColor(0, 0.5, 1))));

        drawing.Should().StartWith("0 0.5 1 rg\n").And.NotContain("BT");
        PdfNoteIcon.KnownValues.Count(other => DrawingOf(PdfNote.At(0, 20, note => note.Showing(other).Colored(new PdfRgbColor(0, 0.5, 1)))) == drawing).Should().Be(1);
    }

    [Fact]
    public void An_icon_the_standard_does_not_name_is_written_and_drawn_as_a_sheet()
    {
        using var document = Open("");

        var note = (PdfNoteAnnotation)Annotator.Add(document, First, PdfNote.At(0, 20, static note => note.Showing(PdfNoteIcon.Create("Star"))));

        note.Icon.Value.Should().Be("Star");
        Encoding.Latin1.GetString(AppearanceOf(document, note).Decode().Span).Should().Be(DrawingOf(PdfNote.At(0, 20)));
    }

    [Fact]
    public void A_faded_note_is_drawn_at_once_and_then_let_through()
    {
        using var document = Open("");
        var note = Annotator.Add(document, First, PdfNote.At(50, 120, static note => note.Faded(0.25)));

        var outer = AppearanceOf(document, note);
        var resources = outer.Dictionary.GetDictionary(PdfName.Resources)!;
        var inner = resources.GetDictionary(PdfName.XObject)!.Single().Value.Resolve().Should().BeOfType<PdfStream>().Subject;

        resources.GetDictionary(PdfName.Get("ExtGState"))!.Single().Value.AsDictionary()!.GetNumber(PdfName.Get("ca")).Should().Be(0.25);
        inner.Dictionary.GetDictionary(PdfName.Get("Group"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("Transparency");
        PdfPage.Box(outer.Dictionary.Get(PdfName.Get("BBox"))).Should().Be(new PdfRectangle(0, 0, 20, 20));
        PdfPage.Box(inner.Dictionary.Get(PdfName.Get("BBox"))).Should().Be(new PdfRectangle(0, 0, 20, 20));
    }

    [Theory]
    [InlineData(double.NaN, 0, "x")]
    [InlineData(double.NaN, 2e9, "x")]
    [InlineData(0, double.PositiveInfinity, "y")]
    [InlineData(1e10, 0, "x")]
    [InlineData(0, -1e10, "y")]
    public void A_note_is_at_a_place_a_viewer_can_hold(double x, double y, string name) =>
        FluentActions.Invoking(() => PdfNote.At(x, y)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName(name);

    [Fact]
    public void What_is_as_far_and_as_high_as_a_viewer_holds_is_put()
    {
        PdfNote.At(1e9, -1e9).Position.Should().Be(new PdfPoint(1e9, -1e9));
        PdfCaret.At(0, 0, static caret => caret.OfHeight(1e9)).Height.Should().Be(1e9);
    }

    [Fact]
    public void What_names_no_icon_and_what_says_nothing_is_refused()
    {
#pragma warning disable VO0010 // The default no factory gives is what is refused.
        FluentActions.Invoking(() => PdfNote.At(0, 0, static note => note.Showing(default))).Should().Throw<ArgumentException>().WithParameterName(nameof(PdfNote.Icon));
#pragma warning restore VO0010
        FluentActions.Invoking(() => PdfNote.At(0, 0, null!)).Should().Throw<ArgumentNullException>();
    }

    private static string DrawingOf(PdfNote note)
    {
        using var document = Open("");
        return Encoding.Latin1.GetString(AppearanceOf(document, Annotator.Add(document, First, note)).Decode().Span);
    }

    private static PdfStream AppearanceOf(PdfDocument document, PdfAnnotation annotation) =>
        ((PdfDictionary)document.GetObject(annotation.Id!.Value)).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));
}
