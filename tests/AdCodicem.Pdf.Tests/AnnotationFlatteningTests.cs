using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfAnnotator.Flatten"/> draws into the pages, and what it takes out of them.</summary>
public sealed partial class AnnotationFlatteningTests
{
    private const string Appearance = "/Rect [10 20 30 60] /AP << /N 90 0 R >>";

    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_annotation_becomes_the_page_s_and_its_appearance_is_drawn_where_it_was(PdfSaveMode mode)
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square {Appearance} >>")
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 5 5] >>")
            .WithObject(42, $"<< /Subtype /Stamp /Rect [0 0 20 10] /AP << /N << /On 91 0 R /Off 90 0 R >> >> /AS /On >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [-1 -1 1 1] /Matrix [0 1 -1 0 0 0]", "% second"));

        Annotator.Flatten(document).Should().Be(2);

        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            written.Annotations.Should().ContainSingle().Which.Should().BeOfType<PdfLinkAnnotation>();
            Drawn(written).Should().Equal("/Artifact BMC q 2 0 0 4 10 20 cm % first Q EMC", "/Artifact BMC q 10 0 0 5 10 5 cm % second Q EMC");
            saved.Report.Entries.Should().BeEmpty();
        }
    }

    [Fact]
    public void Annotations_that_share_an_appearance_name_one_resource()
    {
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat($"<< /Subtype /Square {Appearance} >>", 3))}]");

        Annotator.Flatten(document).Should().Be(3);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().HaveCount(3);
        written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Count.Should().Be(1);
    }

    /// <summary>The flags as PDF numbers them, and where each mode draws: qpdf's table but for Invisible, which says nothing of a subtype PDF names.</summary>
    [Fact]
    public void Every_combination_of_flags_is_drawn_where_it_is_seen_and_stays_an_annotation_elsewhere()
    {
        const int Invisible = 1;
        const int Hidden = 2;
        const int Print = 4;
        const int NoView = 32;
        var flags = Enumerable.Range(0, 64).ToArray();

        foreach (var subtype in new[] { "Square", "Unheard" })
        {
            foreach (var mode in Enum.GetValues<PdfFlattenMode>())
            {
                using var document = Open($"/Annots [{string.Concat(flags.Select(flag => $"<< /Subtype /{subtype} /F {flag} {Appearance} >>"))}]");
                var stay = flags.Where(flag => (flag & Hidden) != 0
                    || (subtype == "Unheard" && (flag & Invisible) != 0)
                    || (mode == PdfFlattenMode.AsPrinted && (flag & Print) == 0)
                    || (mode == PdfFlattenMode.AsShown && (flag & NoView) != 0)).ToArray();

                Annotator.Flatten(document, new PdfFlattenOptions { Mode = mode }).Should().Be(flags.Length - stay.Length);

                document.Annotations.Select(annotation => (int)annotation.Flags).Should().Equal(stay, $"{subtype}, {mode}");
                var entry = document.Save(Stream.Null).Report.Entries.Should().ContainSingle().Subject;
                entry.Code.Should().Be(PdfOperationCode.FlattenHiddenSkipped);
                entry.Message.Should().StartWith($"{stay.Length} annotation(s)");
                entry.PageIndex.Should().Be((PdfPageIndex)0);
            }
        }
    }

    [Fact]
    public void What_answers_it_goes_with_it_and_what_no_drawing_shows_is_reported()
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R 43 0 R 44 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Text /T (A) /Contents (note) /Popup 41 0 R {Appearance} >>")
            .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R >>")
            .WithObject(42, "<< /Subtype /Text /T (B) /F 2 /Contents (answer) /IRT 40 0 R >>")
            .WithObject(43, $"<< /Subtype /FreeText /T (A) /Contents (seen) {Appearance} >>")
            .WithObject(44, $"<< /Subtype /Screen /T (A) /A << /S /Rendition >> {Appearance} >>"));

        Annotator.Flatten(document, options => options.Only(filter => filter.Matching(annotation => annotation is not PdfMarkupAnnotation { Author: "B" }))).Should().Be(3);

        document.Annotations.Should().BeEmpty();
        document.Save(Stream.Null).Report.Entries.Select(entry => (entry.Code, entry.Message.Split(' ')[0])).Should().BeEquivalentTo(
        [
            (PdfOperationCode.FlattenContentsLost, "2"),
            (PdfOperationCode.FlattenActiveContentRemoved, "1"),
            (PdfOperationCode.AnnotationRepliesRemoved, "1"),
        ]);
    }

    [Theory]
    [InlineData(true, 1, 1)]
    [InlineData(false, 0, 2)]
    public void An_annotation_without_an_appearance_is_given_one_first_unless_asked_not_to(bool draws, int drawn, int left)
    {
        using var document = Open("/Annots [<< /Subtype /Highlight /Rect [0 0 1 1] /QuadPoints [20 212 120 212 20 200 120 200] >> << /Subtype /Unheard /Rect [0 0 1 1] >>]");

        Annotator.Flatten(document, new PdfFlattenOptions { DrawsMissingAppearances = draws }).Should().Be(drawn);

        document.Annotations.Should().HaveCount(left);
        var (written, saved) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            saved.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.FlattenNoAppearance && entry.Message.StartsWith($"{left} "));
            written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)?.Count.Should().Be(drawn);
        }
    }

    [Theory]
    [InlineData("/Rect [10 20 10 60] /AP << /N 90 0 R >>")]
    [InlineData("/AP << /N 90 0 R >>")]
    [InlineData("/Rect [10 20 30 60] /AP << /N 91 0 R >>")]
    [InlineData("/Rect [10 20 30 60] /AP << /N 92 0 R >>")]
    public void One_that_shows_nothing_is_taken_out_and_draws_nothing(string entries)
    {
        using var document = Open($"/Annots [<< /Subtype /Text /Contents (said) {entries} >>]", file => file
            .Stream(91, "/Subtype /Form /BBox [0 0 0 0]", "")
            .Stream(92, "/Subtype /Form", ""));

        Annotator.Flatten(document).Should().Be(0);

        document.Annotations.Should().BeEmpty();
        document.Changes!.PageEdits.Should().BeEmpty();
        document.Save(Stream.Null).Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.FlattenContentsLost);
    }

    [Fact]
    public void An_annotation_in_a_layer_is_drawn_in_it_and_one_that_says_no_form_is_made_one()
    {
        using var document = Open(
            "/Annots [<< /Subtype /Square /OC 80 0 R /Rect [0 0 2 2] /AP << /N 91 0 R >> >> << /Subtype /Square /OC << /Type /OCMD /OCGs 80 0 R >> /Rect [0 0 2 2] /AP << /N 91 0 R >> >> << /Subtype /Square /OC 81 0 R /Rect [0 0 2 2] /AP << /N 91 0 R >> >>]",
            file => file.WithObject(80, "<< /Type /OCG /Name (A) >>").Stream(91, "/BBox [0 0 2 2]", "% third"),
            "/OCProperties << /OCGs [80 0 R] /D << >> >>");

        Annotator.Flatten(document).Should().Be(3);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().Equal(
            "/OC /AdcMC1 BDC /Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC EMC", "/OC /AdcMC2 BDC /Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC EMC", "/Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC");
        var layers = written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.Get("Properties"))!;
        layers.Select(layer => layer.Value.AsDictionary()!.GetName(PdfName.Type)!.Value).Should().Equal("OCG", "OCMD");
        written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Single().Value.Resolve().Should().BeOfType<PdfStream>().Which.Dictionary.GetName(PdfName.Subtype)!.Value.Should().Be("Form");
    }

    [Fact]
    public void What_was_drawn_moves_with_the_page_that_changes_after_it_and_not_with_what_changed_before()
    {
        using var document = Open($"/Annots [<< /Subtype /Square {Appearance} >>]");
        document.Pages.FitTo(new PdfPageSize(400, 600));
        Annotator.Flatten(document).Should().Be(1);
        document.Pages.FitTo(new PdfPageSize(200, 300));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Text(written).Should().Contain("0.5 0 0 0.5 0 0 cm").And.Contain("4 0 0 8 20 40 cm");
    }

    [Fact]
    public void A_mark_put_before_is_under_it_one_put_after_is_over_it_and_both_go_without_it()
    {
        using var document = Open($"/Annots [<< /Subtype /Square {Appearance} >>]");
        var stamper = new PdfStamper();
        stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.Content.Rectangle(1, 1, 1, 1).Fill());
        Annotator.Flatten(document).Should().Be(1);
        stamper.Stamp(document, PdfStamp.Watermark("OVER"));
        stamper.Remove(document, PdfStamp.Watermark("OVER").Id).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var text = Text(written);
        text.IndexOf("1 1 1 1 re", StringComparison.Ordinal).Should().BePositive().And.BeLessThan(text.IndexOf("% first", StringComparison.Ordinal));
    }

    [Fact]
    public void An_annotation_added_and_flattened_before_the_save_is_drawn_once()
    {
        using var document = Open("");
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212)));

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;
        written.Annotations.Should().BeEmpty();
        Drawn(written).Should().ContainSingle();
    }

    [Theory]
    [InlineData(90, "0 2 -4 0 50 60 cm")]
    [InlineData(0, "2 0 0 4 10 20 cm")]
    public void A_note_stays_upright_on_a_page_that_is_turned(int rotation, string placed)
    {
        using var document = Open($"/Rotate {rotation} /Annots [<< /Subtype /Text {Appearance} >>]");

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Single().Should().Contain(placed);
    }

    [Fact]
    public void What_cannot_be_flattened_is_refused_and_nothing_is_edited()
    {
        using var document = Open("/Annots [<< /Subtype /Link >>]");

        FluentActions.Invoking(() => Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Link)))).Should().Throw<ArgumentException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Widget)))).Should().Throw<ArgumentException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.Flatten(null!)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => PdfAnnotatorExtensions.Flatten(null!, document, static _ => { })).Should().Throw<ArgumentNullException>().WithParameterName("annotator");
        Annotator.Flatten(document).Should().Be(0);
        document.Changes?.IsEmpty.Should().NotBe(false);
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => Annotator.Flatten(document)).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void A_certification_that_allows_annotations_forbids_it()
    {
        var file = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Annots [4 0 R 9 0 R] >>")
            .WithObject(9, $"<< /Type /Annot /Subtype /Square {Appearance} >>")
            .Stream(90, "/Subtype /Form /BBox [0 0 10 10]", "% first")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 3 /V /1.2 >> >>]"))
            .BuildClassic(1);
        using var document = (PdfDocument)new PdfReader().Open(SignedFiles.Cover(file, file.Length));

        Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Square))).Should().Be(1);

        FluentActions.Invoking(() => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }))
            .Should().Throw<PdfSignatureInvalidationException>().WithMessage("*a change of class Other*");
    }

    /// <summary>What each annotation is drawn as, its form's own content in place of its name.</summary>
    private static string[] Drawn(PdfDocument written) => [.. DrawnRegex().Matches(Text(written)).Select(match => match.Value)];

    /// <summary>The content of the first page, on one line, a form's own in place of what draws it.</summary>
    private static string Text(PdfDocument written)
    {
        var page = written.Pages[(PdfPageIndex)0];
        var text = new StringBuilder();

        foreach (var piece in page.Dictionary.GetArray(PdfName.Contents)!)
        {
            _ = text.Append(Encoding.Latin1.GetString(((PdfStream)piece.Resolve()).Decode().Span)).Append('\n');
        }

        foreach (var (name, form) in page.Resources.GetDictionary(PdfName.XObject)!)
        {
            _ = text.Replace($"/{name.Value} Do", Encoding.Latin1.GetString(((PdfStream)form.Resolve()).Decode().Span));
        }

        return text.Replace('\n', ' ').ToString();
    }

    [GeneratedRegex("(/OC /\\w+ BDC )?/Artifact BMC.*?EMC( EMC)?")]
    private static partial Regex DrawnRegex();

    private static PdfDocument Open(string page, Action<TestPdfBuilder>? more = null, string catalog = "") => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], catalog, file =>
    {
        _ = file.Stream(90, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first");
        more?.Invoke(file);
    }));
}
