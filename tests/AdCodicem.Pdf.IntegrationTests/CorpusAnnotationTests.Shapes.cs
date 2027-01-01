using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The shapes put on received pages — turned, scaled by a user unit, cropped —, as pdf.js and MuPDF draw them and as qpdf writes them again.</summary>
public partial class CorpusAnnotationTests
{
    private static readonly string[] ShapedPages =
    [
        "documents/invoice/chromium-invoice-fr.pdf",
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
    ];

    [Fact]
    public async Task Every_shape_displays_alike_in_pdfjs_and_mupdf()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var pages = WriteShapes("alike").Select(path => new AnnotatedPage(path, (PdfPageIndex)0, AreasOf(path))).ToList();

        // What MuPDF is given otherwise is refused: dashes of another length, another ending, a stroke less. Dashes of a line
        // half as wide would differ by pieces under the comparison's limit: what the content says of them is held by the unit tests.
        PdfInk ink = PdfInk.Along([[new(100, 100), new(160, 140)], [new(100, 160), new(160, 200)]], ink => ink.Outlined(3));
        PdfShape[] drawn =
        [
            PdfSquare.In(new PdfRectangle(100, 500, 260, 600), square => square.Outlined(6).Dashed(12, 6)),
            PdfLine.Between(new(100, 400), new(300, 400), line => line.Outlined(3).EndingIn(PdfLineEnding.ClosedArrow)),
            ink,
        ];
        PdfShape[] otherwise =
        [
            PdfSquare.In(new PdfRectangle(100, 500, 260, 600), square => square.Outlined(6).Dashed(24, 12)),
            PdfLine.Between(new(100, 400), new(300, 400), line => line.Outlined(3).EndingIn(PdfLineEnding.ClosedArrowReversed)),
            PdfInk.Along([ink.Strokes[0]], stroke => stroke.Outlined(3)),
        ];
        var (control, changed) = (Write("shapes-control.pdf", ShapedPages[0], drawn), Write("shapes-control-otherwise.pdf", ShapedPages[0], otherwise));
        pages.Add(new AnnotatedPage(control, (PdfPageIndex)0, AreasOf(control)) { PathForMuPdf = changed });

        var answers = await AnnotationRendering.CompareAsync(referee, viewer, output, "shapes", pages);

        using var scope = new AssertionScope();

        foreach (var (page, drawings) in answers.Index())
        {
            foreach (var (shape, drawing) in drawings.Index())
            {
                drawing.IsAlike.Should().Be(page < answers.Count - 1, $"annotation {shape} of {Path.GetFileName(pages[page].Path)}: {drawing}");
            }
        }

        static PdfRectangle[] AreasOf(string path)
        {
            using var document = new PdfReader().Open(path);
            return [.. document.Annotations.Where(annotation => annotation.Page == 0).OfType<PdfShapeAnnotation>().Select(annotation => annotation.Area!.Value)];
        }
    }

    /// <summary>A larger rectangle shows nothing more, and one two points smaller cuts each shape; what is written along a line is its text.</summary>
    [Fact]
    public async Task No_shape_is_cut_by_its_rectangle_and_captions_are_written()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var paths = WriteShapes("uncut");

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["uncut", .. paths.Select(referee.Map)]);

        exitCode.Should().Be(0, stderr);
        var captions = Shapes(new PdfRectangle(0, 0, 600, 800)).Select(shape => shape.Contents?.ReplaceLineEndings(" ") ?? string.Empty).ToArray();
        JsonSerializer.Deserialize<Uncut[]>(stdout, JsonSerializerOptions.Web).Should().HaveCount(paths.Length)
            .And.AllSatisfy(document => document.Texts.Should().Equal(captions))
            .And.OnlyContain(document => document.Grown == 0 && document.Cut.Length > 0 && document.Cut.All(pixels => pixels > 0));
    }

    /// <summary>The shapes read back from qpdf's own rewrite of a document are those written.</summary>
    [Fact]
    public async Task Every_shape_survives_qpdf()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var paths = WriteShapes("qpdf");
        using var scope = new AssertionScope();

        await Parallel.ForEachAsync(paths, TestContext.Current.CancellationToken, async (path, _) =>
        {
            var rewritten = output.PathOf($"rewritten-{Path.GetFileName(path)}");
            var (exitCode, _, stderr) = await referee.RunScriptAsync("pikepdf_referee.py", ["rewrite", referee.Map(path), referee.Map(rewritten)]);
            exitCode.Should().Be(0, stderr);
            ReadShapes(rewritten).Should().Equal(ReadShapes(path)).And.HaveCount(Shapes(new PdfRectangle(0, 0, 600, 800)).Count());
        });

        static PdfAnnotation[] ReadShapes(string path)
        {
            using var document = new PdfReader().Open(path);
            return [.. document.Annotations.OfType<PdfShapeAnnotation>().Select(shape => shape with { Id = null, Source = null })];
        }
    }

    /// <summary>Puts every shape on the first page of each document, whole then cropped.</summary>
    private string[] WriteShapes(string prefix) =>
    [
        .. from file in ShapedPages
           from isCropped in (bool[])[false, true]
           select Write($"shapes-{prefix}-{(isCropped ? "cropped" : "whole")}-{Path.GetFileName(file)}", file, shapes: null, isCropped),
    ];

    /// <summary>Puts shapes on the first page of a document; those of <see cref="Shapes"/> where none is given.</summary>
    private string Write(string name, string file, PdfShape[]? shapes, bool isCropped = false)
    {
        var path = output.PathOf(name);
        var annotator = new PdfAnnotator();
        using var document = new PdfReader().Open(Corpus.PathOf(file));

        if (isCropped)
        {
            document.Pages.Crop(PdfCropArea.Margins(60, 40, 30, 90));
        }

        foreach (var shape in shapes ?? [.. Shapes(document.Pages[(PdfPageIndex)0].CropBox)])
        {
            _ = annotator.Add(document, (PdfPageIndex)0, shape);
        }

        _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return path;
    }

    /// <summary>Puts each of <see cref="Shapes"/> on the first page.</summary>
    internal static void PutShapes(IPdfDocument document)
    {
        foreach (var shape in Shapes(document.Pages[(PdfPageIndex)0].CropBox))
        {
            _ = Annotator.Add(document, (PdfPageIndex)0, shape);
        }
    }

    /// <summary>Gives a shape of every kind, and a line with every ending, spread over what a page shows.</summary>
    private static IEnumerable<PdfShape> Shapes(PdfRectangle page)
    {
        var pale = new PdfRgbColor(1, 1, 0.6);
        yield return PdfSquare.In(Within(0.05, 0.8, 0.25, 0.95), square => square.Outlined(3).Dashed(8, 4).Filled(pale));
        yield return PdfCircle.In(Within(0.3, 0.8, 0.5, 0.95), circle => circle.Outlined(3).Filled(pale).Faded(0.5));
        yield return PdfPolygon.Through([At(0.55, 0.8), At(0.75, 0.8), At(0.65, 0.95)], polygon => polygon.Outlined(4).Filled(pale));
        yield return PdfPolyline.Through(
            [At(0.05, 0.6), At(0.2, 0.75), At(0.35, 0.6), At(0.45, 0.75)],
            line => line.Outlined(2).StartingIn(PdfLineEnding.Diamond).EndingIn(PdfLineEnding.ClosedArrow).Filled(pale));
        yield return PdfInk.Along([[At(0.5, 0.6), At(0.55, 0.7), At(0.6, 0.62), At(0.65, 0.72)], [At(0.7, 0.65)]], ink => ink.Outlined(6));
        yield return PdfLine.Between(
            At(0.1, 0.45), At(0.6, 0.52), line => line.StartingIn(PdfLineEnding.ClosedArrow).EndingIn(PdfLineEnding.ClosedArrow).Captioned("12,50 m").WithLeaders(12).Faded(0.6));
        yield return PdfLine.Between(At(0.6, 0.4), At(0.65, 0.4), line => line.Outlined(2).StartingIn(PdfLineEnding.ClosedArrow).Captioned("Longer than\nits line"));
        yield return PdfLine.Between(At(0.6, 0.3), At(0.74, 0.3), line => line.Captioned("12,50 m"));

        foreach (var (row, ending) in PdfLineEnding.KnownValues.Index())
        {
            var y = 0.38 - (row * 0.035);
            yield return PdfLine.Between(At(0.1, y), At(0.4, y + 0.01), line => line.Outlined(2).StartingIn(ending).EndingIn(ending).Filled(pale).Dashed(5, 3));
        }

        PdfPoint At(double across, double up) => new(page.Left + (across * page.Width), page.Bottom + (up * page.Height));

        PdfRectangle Within(double left, double bottom, double right, double top) => new(At(left, bottom).X, At(left, bottom).Y, At(right, top).X, At(right, top).Y);
    }

    private sealed record Uncut(int Grown, int[] Cut, string[] Texts);
}
