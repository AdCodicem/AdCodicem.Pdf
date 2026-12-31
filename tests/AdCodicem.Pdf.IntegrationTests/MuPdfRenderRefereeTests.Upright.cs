using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What stands upright on a page shown turned: the captions of lines and the carets, and the dots of a pen, beside the same on a page that is not.</summary>
public partial class MuPdfRenderRefereeTests
{
    /// <summary>The size of the page as it is shown, in its own units.</summary>
    private const double Across = 400;
    private const double Up = 300;

    /// <summary>pdf.js draws the page that is not turned, MuPDF the one that is, whose annotations lie where the reader sees those of the first.</summary>
    [Fact]
    public async Task Captions_and_carets_are_drawn_on_a_turned_page_as_on_one_that_is_not()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var cases = new List<(string Name, AnnotatedPage Page, bool IsAlike)>();

        foreach (var unit in (double[])[1, 1.5])
        {
            var (upright, own) = Marked(0, unit);
            cases.Add(($"the page as it is, in units of {unit}", new AnnotatedPage(upright, default, own), true));

            foreach (var rotation in (int[])[90, 180, 270])
            {
                var (turned, areas) = Marked(rotation, unit);
                cases.Add(($"turned by {rotation}, in units of {unit}", new AnnotatedPage(upright, default, areas) { PathForMuPdf = turned }, true));

                // The other way round, each engine draws both; the areas are those of the page MuPDF draws.
                cases.Add(($"turned by {rotation} in pdf.js, in units of {unit}", new AnnotatedPage(turned, default, own) { PathForMuPdf = upright }, true));
            }
        }

        // A page turned once it is marked, where nothing is upright any more: the comparison sees it.
        foreach (var rotation in (int[])[90, 180, 270])
        {
            var (late, areas) = Marked(rotation, unit: 1, isMarkedFirst: true);
            cases.Add(($"turned by {rotation} once marked", new AnnotatedPage(Marked(0, 1).Path, default, areas) { PathForMuPdf = late }, false));
        }

        var compared = await AnnotationRendering.CompareAsync(referee, viewer, output, "annotation-upright", [.. cases.Select(static entry => entry.Page)]);

        using var scope = new AssertionScope();

        foreach (var ((name, _, isAlike), drawings) in cases.Zip(compared))
        {
            foreach (var (at, drawing) in drawings.Index())
            {
                // The dots are the same whichever way they are seen, and so may be a caption when the page is turned the way it reads.
                if (isAlike)
                {
                    drawing.IsAlike.Should().BeTrue($"annotation {at} {name}: {drawing}");
                }
            }

            if (!isAlike)
            {
                drawings.Count(static drawing => !drawing.IsAlike).Should().BeGreaterThan(5, name);
                drawings.TakeLast(4).Take(2).Should().NotContain(static drawing => drawing.IsAlike, $"no caret is upright {name}");
            }
        }
    }

    /// <summary>
    /// MuPDF draws what its own flag keeps upright where flattening puts it for good, by the rules of the standard: pdf.js leaves that to its viewer, which
    /// this comparison does not run.
    /// </summary>
    [Fact]
    public async Task A_missing_appearance_kept_upright_by_its_flag_is_where_flattening_puts_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] annotations =
        [
            "/Subtype /FreeText /Rect [60 220 160 260] /Contents (Upright) /CA 0.5", "/Subtype /Line /L [200 240 300 240] /Rect [190 220 310 260] /Cap true /Contents (Level) /LE [/None /OpenArrow]",
            "/Subtype /Square /Rect [60 120 160 160] /C [1 0 0] /CA 0.5", "/Subtype /FileAttachment /Rect [200 130 220 150] /FS << /Type /Filespec /F (a) >>", "/Subtype /Caret /Rect [260 130 280 150]",
        ];
        var annotator = new PdfAnnotator();
        var compared = new List<(string Before, string After, double Scale, bool Annotated)>();

        foreach (var rotation in (int[])[90, 180, 270])
        {
            var file = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 400] /Rotate {rotation} /Annots [{string.Concat(annotations.Select(static said => $"<< /Type /Annot /F 20 {said} >> "))}] >>");
            var (drawn, flattened) = (output.PathOf($"kept-upright-{rotation}.pdf"), output.PathOf($"kept-upright-{rotation}-flattened.pdf"));
            using var document = new PdfReader().Open(file.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
            annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(annotations.Length);
            document.Save(drawn, cancellationToken: TestContext.Current.CancellationToken);
            using var written = new PdfReader().Open(drawn, cancellationToken: TestContext.Current.CancellationToken);
            annotator.Flatten(written).Should().Be(annotations.Length);
            written.Save(flattened, cancellationToken: TestContext.Current.CancellationToken);
            compared.Add((drawn, flattened, 1, true));
        }

        foreach (var pages in await CompareAsync(compared[0].Before, "kept-upright", [.. compared]))
        {
            Differing(pages).Should().BeEmpty();
            pages.Single().Blank.Should().BeFalse();
        }
    }

    /// <summary>Writes a page shown turned, cropped as well, with the marks of <see cref="Marks"/> where they are shown on one that is not.</summary>
    private (string Path, IReadOnlyList<PdfRectangle> Areas) Marked(int rotation, double unit, bool isMarkedFirst = false)
    {
        var (width, height) = rotation % 180 == 0 ? (Across, Up) : (Up, Across);
        const double Left = 30;
        const double Bottom = 50;
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, FormattableString.Invariant(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 600] /CropBox [{Left} {Bottom} {Left + width} {Bottom + height}] /UserUnit {unit} /Rotate {(isMarkedFirst ? 0 : rotation)} >>"));
        using var document = new PdfReader().Open(file.BuildClassic(rootNumber: 1));
        var annotator = new PdfAnnotator();
        PdfRectangle[] areas = [.. MarksShown(At).Select(mark => annotator.Add(document, default, mark).Area!.Value)];

        if (isMarkedFirst)
        {
            document.Pages.Rotate(default, PdfPageRotation.Create(rotation));
        }

        var path = output.PathOf(FormattableString.Invariant($"upright-{rotation}-{unit}-{isMarkedFirst}.pdf"));
        document.Save(path);
        return (path, areas);

        PdfPoint At(double x, double y) => rotation switch
        {
            90 => new(Left + width - y, Bottom + x),
            180 => new(Left + width - x, Bottom + height - y),
            270 => new(Left + y, Bottom + height - x),
            _ => new(Left + x, Bottom + y),
        };
    }

    /// <summary>Gives lines that go every way, with a caption in them or beside them, then two carets and two dots, each where it is shown.</summary>
    private static IEnumerable<PdfAnnotationSpec> MarksShown(Func<double, double, PdfPoint> at)
    {
        (double X, double Y)[] ways = [(1, 0), (-1, 0), (0, 1), (0, -1), (0.7, 0.7), (-0.7, 0.7)];

        foreach (var (column, (x, y)) in ways.Index())
        {
            var (across, up) = (40 + (60 * column), 230);
            yield return Captioned("Flight", 27, 0);
            up = 150;
            yield return Captioned("Flight", 5, 0);
            up = 90;
            yield return Captioned("Flight", 5, column % 2 == 0 ? 10 : -10);

            PdfLine Captioned(string text, double half, double leaders)
            {
                var line = PdfLine.Between(at(across - (half * x), up - (half * y)), at(across + (half * x), up + (half * y)), line => line.EndingIn(PdfLineEnding.OpenArrow).Captioned(text));
                return leaders == 0 ? line : line with { LeaderLength = leaders };
            }
        }

        var (word, paragraph) = (at(60, 40), at(140, 40));
        yield return PdfCaret.At(word.X, word.Y, static caret => caret.OfHeight(20));
        yield return PdfCaret.At(paragraph.X, paragraph.Y, static caret => caret.OfHeight(20).NewParagraph());
        yield return PdfInk.Along([[at(220, 30)]], static ink => ink.Outlined(6));
        yield return PdfInk.Along([[at(260, 30), at(260, 30)]], static ink => ink.Outlined(6));
    }
}
