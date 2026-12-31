using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="PdfAnnotator"/> writes of an answer and of a review state, and how it finds the annotation answered.</summary>
public sealed class AnnotationReplyTests
{
    private const string Written = "/Annots [<< /Subtype /Link /Rect [0 0 1 1] >> << /Subtype /Square /Rect [10 10 30 30] /Contents (Here) >>]";

    private static readonly PdfHighlight Said = PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), static highlight => highlight.Saying("Agreed"));
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfAnnotator Annotator = new();
    private static readonly PdfPageIndex First = (PdfPageIndex)0;

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_answer_names_what_it_answers_and_the_window_of_its_text(PdfSaveMode mode)
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

        var answer = Answer(document, parent);

        answer.Parent.Should().Be(new PdfAnnotationParent(parent.Id!.Value, PdfAnnotationRelation.Reply));
        document.Annotations.Select(annotation => annotation.Subtype!.Value.Value).Should().Equal("Highlight", "Text", "Popup");
        document.Annotations.ElementAt(1).Should().Be(answer);
        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var read = written.Annotations.ToArray();
            ((PdfNoteAnnotation)read[1]).Parent!.Id.Should().Be(read[0].Id!.Value);
            var popup = read[2].Should().BeOfType<PdfPopupAnnotation>().Subject;
            popup.Parent.Should().Be(read[1].Id);
            popup.IsOpen.Should().BeFalse();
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
        document.Annotations.Should().HaveCount(6, "each answer has a window");
    }

    [Fact]
    public void An_annotation_is_found_where_the_edits_moved_it()
    {
        using var document = Open("", "", Written);
        var parent = document.Annotations.Last();
        var added = Annotator.Add(document, (PdfPageIndex)2, Said);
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
    public void Of_two_annotations_alike_the_one_given_is_answered()
    {
        const string Twice = "/Annots [<< /Subtype /Square /Rect [10 10 30 30] >> << /Subtype /Square /Rect [10 10 30 30] >>]";
        using var document = Open("", Twice, Twice);
        var parent = document.Annotations.Last();

        document.Annotations.Locate(parent).Position.Should().Be(1);

        parent = document.Annotations.ElementAt(1);
        document.Pages.RemoveAt(First);
        var holder = document.Pages[First].Id;
        document.Annotations.Locate(parent).Page.Id.Should().Be(holder, "the page after it, where it was, has one alike");
    }

    [Fact]
    public void An_annotation_whose_object_is_none_any_more_is_refused()
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

        document.SetObject(parent.Id!.Value, PdfNull.Instance);

        FluentActions.Invoking(() => document.Annotations.Locate(parent)).Should().Throw<ArgumentException>().WithMessage("*no longer has*");
    }

    [Fact]
    public void An_answer_the_document_has_no_number_for_leaves_what_is_answered_in_its_page()
    {
        using var document = Open(Written);
        document.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);

        FluentActions.Invoking(() => Answer(document, document.Annotations.Last())).Should().Throw<InvalidOperationException>();

        document.GetObject(new PdfObjectId(int.MaxValue)).Should().Be(PdfNull.Instance, "the annotation made an object is none again");
        document.Annotations.Last().Id.Should().BeNull();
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
        FluentActions.Invoking(() => Annotator.Reply(document, foreign, static reply => reply.Saying("Agreed"))).Should().Throw<ArgumentException>().WithParameterName("annotation");
        FluentActions.Invoking(() => Annotator.Review(document, removed, PdfReviewState.Accepted)).Should().Throw<ArgumentException>().WithParameterName("annotation");
    }

    [Fact]
    public void An_answer_and_its_window_are_in_the_layer_of_what_is_answered()
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), static highlight => highlight.InLayer("Review")));

        Answer(document, parent).Layer.Should().Be("Review");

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

    [Fact]
    public void An_answer_is_a_note_that_draws_nothing_and_has_no_color()
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

        var answer = Annotator.Reply(document, parent, new PdfReply { Contents = "D'accord", Author = "Me Durand", Subject = "Clause 4", Date = Noon, Name = PdfAnnotationName.Create("r1") });

        var note = answer.Should().BeOfType<PdfNoteAnnotation>().Subject;
        note.Contents.Should().Be("D'accord");
        note.Author.Should().Be("Me Durand");
        note.Subject.Should().Be("Clause 4");
        note.Created.Should().Be(Noon);
        note.Modified.Should().Be(Noon);
        note.Name!.Value.Value.Should().Be("r1");
        note.State.Should().BeNull();
        note.Color.Should().BeNull();
        note.Area.Should().Be(new PdfRectangle(20, 212, 20, 212), "an answer over the note would hide it from the pointer in pdf.js");
        note.HasAppearance.Should().BeTrue();
        note.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate);
        var entries = Dictionary(document, note);
        entries.GetName(PdfName.Get("RT"))!.Value.Should().Be("R");
        entries.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Decode().Length.Should().Be(0);
    }

    [Theory]
    [InlineData("Accepted", "Review")]
    [InlineData("Rejected", "Review")]
    [InlineData("Cancelled", "Review")]
    [InlineData("Completed", "Review")]
    [InlineData("None", "Review")]
    [InlineData("Marked", "Marked")]
    [InlineData("Unmarked", "Marked")]
    public void A_review_state_is_an_answer_of_its_model_that_has_no_window(string state, string model)
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

        var review = (PdfNoteAnnotation)Annotator.Review(document, parent, PdfReviewState.Create(state));

        review.State!.Value.Value.Should().Be(state);
        review.Parent.Should().Be(new PdfAnnotationParent(parent.Id!.Value, PdfAnnotationRelation.Reply));
        review.Contents.Should().BeNull();
        review.Author.Should().BeNull();
        Dictionary(document, review).GetText(PdfName.Get("StateModel")).Should().Be(model);
        document.Annotations.Should().HaveCount(2);
    }

    [Fact]
    public void Every_state_named_has_a_model() => PdfReviewState.KnownValues.Should().HaveCount(7).And.OnlyContain(state => state.Model != null);

    [Fact]
    public void A_callback_says_who_answers()
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

        var answer = Annotator.Reply(document, parent, static reply => reply.By("Me Durand").Saying("D'accord"));
        var review = Annotator.Review(document, answer, PdfReviewState.Accepted, static reply => reply.By("Me Martin"));

        ((PdfNoteAnnotation)answer).Author.Should().Be("Me Durand");
        ((PdfNoteAnnotation)review).Author.Should().Be("Me Martin");
        ((PdfNoteAnnotation)review).Parent!.Id.Should().Be(answer.Id!.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n")]
    public void An_answer_that_says_nothing_is_refused(string? text)
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);
        var changes = document.ChangeVersion;

        FluentActions.Invoking(() => Annotator.Reply(document, parent, new PdfReply { Contents = text })).Should().Throw<ArgumentException>().WithParameterName("reply");

        document.ChangeVersion.Should().Be(changes);
    }

    [Fact]
    public void What_no_file_writes_is_refused_of_an_answer()
    {
        FluentActions.Invoking(() => new PdfReply { Contents = "\ud800" }).Should().Throw<ArgumentException>().WithParameterName(nameof(PdfReply.Contents));
        FluentActions.Invoking(() => new PdfReply { Author = "\ud800" }).Should().Throw<ArgumentException>().WithParameterName(nameof(PdfReply.Author));
        FluentActions.Invoking(() => new PdfReply { Subject = "\ud800" }).Should().Throw<ArgumentException>().WithParameterName(nameof(PdfReply.Subject));
#pragma warning disable VO0010 // The default no factory gives is what is refused.
        FluentActions.Invoking(() => new PdfReply { Name = default(PdfAnnotationName) }).Should().Throw<ArgumentException>().WithParameterName(nameof(PdfReply.Name));
#pragma warning restore VO0010
    }

    [Fact]
    public void A_state_the_standard_does_not_name_is_refused()
    {
        using var document = Open("");
        var parent = Annotator.Add(document, First, Said);

#pragma warning disable VO0010 // The default no factory gives is what is refused.
        foreach (var state in new[] { PdfReviewState.Create("Deferred"), default })
#pragma warning restore VO0010
        {
            FluentActions.Invoking(() => Annotator.Review(document, parent, state)).Should().Throw<ArgumentException>().WithParameterName("state");
        }
    }

    [Fact]
    public void What_no_one_says_of_a_page_is_not_answered()
    {
        using var document = Open(Written);
        var link = document.Annotations.First();

        FluentActions.Invoking(() => Annotator.Reply(document, link, static reply => reply.Saying("Agreed"))).Should().Throw<ArgumentException>().WithParameterName("annotation");
        FluentActions.Invoking(() => Annotator.Review(document, link, PdfReviewState.Accepted)).Should().Throw<ArgumentException>().WithParameterName("annotation");
        FluentActions.Invoking(() => Annotator.Reply(document, null!, new PdfReply())).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Annotator.Reply(document, link, (PdfReply)null!)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Annotator.Reply(document, document.Annotations.Last(), (PdfReply)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfAnnotatorExtensions.Reply(null!, document, link, static _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfAnnotatorExtensions.Review(null!, document, link, PdfReviewState.None, static _ => { })).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Rect [9999999999 0 99999999999 10]")]
    [InlineData("/Rect [0 9999999999 10 99999999999]")]
    public void An_answer_to_what_lies_nowhere_is_in_the_page_s_corner(string place)
    {
        using var document = Open($"/Annots [<< /Subtype /Square {place} >>]");
        var corner = document.Pages[First].CropBox;

        var answer = Answer(document, document.Annotations.Single());

        answer.Area.Should().Be(new PdfRectangle(corner.Left, corner.Top, corner.Left, corner.Top));
    }

    [Fact]
    public void An_answer_to_what_lies_as_far_as_an_answer_goes_is_there()
    {
        using var document = Open("/Annots [<< /Subtype /Square /Rect [1000000000 0 1000000010 10] >>]");

        Answer(document, document.Annotations.Single()).Area.Should().Be(new PdfRectangle(1e9, 10, 1e9, 10));
    }

    [Theory]
    [InlineData("9999999999 9999999999 19999999999 19999999999")]
    [InlineData("9999999999 0 19999999999 100")]
    [InlineData("0 9999999999 100 19999999999")]
    public void An_answer_on_a_page_that_lies_nowhere_is_at_the_origin(string box)
    {
        using var document = Open($"/MediaBox [{box}] /Annots [<< /Subtype /Square >>]");

        Answer(document, document.Annotations.Single()).Area.Should().Be(new PdfRectangle(0, 0, 0, 0));
    }

    [Fact]
    public void An_annotation_of_a_page_written_in_the_tree_is_not_looked_for_on_another_such_page()
    {
        const string Page = "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Square /Rect [1 1 9 9] >>] >>";
        const string Tree = "<< /Type /Pages /Count 2 /MediaBox [0 0 100 100] /Kids";
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"{Tree} [3 0 R {Page}] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        var annotation = document.Annotations.Single();
        var tree = ((PdfDictionary)document.GetObject(new PdfObjectId(2))).Clone();
        var kids = tree.GetArray(PdfName.Get("Kids"))!;
        tree.Set(PdfName.Get("Kids"), new PdfArray([kids[1], kids[0]]));
        document.SetObject(new PdfObjectId(2), tree);

        FluentActions.Invoking(() => Annotator.Review(document, annotation, PdfReviewState.Accepted)).Should().Throw<ArgumentException>().WithMessage("*no longer has*");
    }

    private static PdfMarkupAnnotation Answer(PdfDocument document, PdfAnnotation answered) =>
        (PdfMarkupAnnotation)Annotator.Reply(document, answered, static reply => reply.Saying("Agreed"));

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));
}
