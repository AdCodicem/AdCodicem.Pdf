using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <content>The appearances given to annotations that have none, beside what pdf.js draws by itself of the same ones.</content>
public partial class CorpusAnnotationTests
{
    /// <summary>What has a level line of one point that falls between two rows of pixels, which each engine grays in its own way.</summary>
    private static readonly string[] BetweenPixels =
    [
        "pypdf-contract-fr-annotated-without-appearances FreeText", "pypdf-contract-fr-annotated-without-appearances Square",
        "pypdf-contract-fr-annotated-without-appearances Polygon", "pdfium-annotation-markup-multiline-no-ap Underline",
    ];

    /// <summary>
    /// What pdf.js draws otherwise by itself: a border it centers on the edge of the rectangle and cuts in half, a figure larger than its rectangle, which it
    /// cuts there, and a line it puts at another height of the text than viewers that write appearances do. A caret it draws none of, over a line of text.
    /// </summary>
    private static readonly string[] OtherwiseInPdfJs =
    [
        "pypdf-contract-fr-annotated-without-appearances Square", "pypdf-contract-fr-annotated-without-appearances Circle",
        "pypdf-contract-fr-annotated-without-appearances Polygon", "pdfium-ink-annot Ink", "pdfium-polygon-annot Polygon",
        "pdfium-annotation-markup-multiline-no-ap Underline", "pdfium-annotation-markup-multiline-no-ap Squiggly", "pdfium-annotation-markup-multiline-no-ap StrikeOut",
        "pikepdf-contract-fr-review-thread StrikeOut", "pikepdf-contract-fr-review-thread Caret",
    ];

    [Fact]
    public async Task Missing_appearances_are_generated_as_viewers_draw_them()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var pages = new List<AnnotatedPage>();
        var names = new List<string[]>();

        foreach (var file in Corpus.PathsWhere(static document => document.Origin != "remote" && document.Features.Contains("annotations-without-appearance")))
        {
            var path = output.PathOf($"generated-{Path.GetFileName(file)}");
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            HashSet<PdfObjectId?> had = [.. document.Annotations.Where(static annotation => annotation.HasAppearance).Select(static annotation => annotation.Id)];
            Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().BeGreaterThan(0, file);

            // MuPDF draws in its own way what is left without, an answer for one.
            _ = Annotator.Remove(document, static filter => filter.Matching(static annotation => annotation is PdfMarkupAnnotation { HasAppearance: false }));
            _ = document.Save(path, cancellationToken: TestContext.Current.CancellationToken);

            foreach (var page in document.Annotations.Where(annotation => annotation is PdfMarkupAnnotation && !had.Contains(annotation.Id)).GroupBy(static annotation => annotation.Page))
            {
                PdfRectangle[] areas = [.. page.Select(static annotation => annotation.Area!.Value)];
                pages.Add(new AnnotatedPage(path, page.Key, areas));
                pages.Add(new AnnotatedPage(file, page.Key, areas) { PathForMuPdf = path });
                names.Add([.. page.Select(annotation => $"{Path.GetFileNameWithoutExtension(file)} {annotation.Subtype?.Value}")]);
            }
        }

        var drawn = await AnnotationRendering.CompareAsync(referee, viewer, output, "generated", pages);
        var written = names.SelectMany((annotations, at) => annotations.Zip(drawn[2 * at])).ToList();
        var own = names.SelectMany((annotations, at) => annotations.Zip(drawn[(2 * at) + 1])).Where(static annotation => annotation.Second.InPdfJs > 0).ToList();

        written.Should().HaveCountGreaterThan(25).And.OnlyContain(static annotation => annotation.Second.InPdfJs > 0 && annotation.Second.InMuPdf > 0, "both draw each");
        written.Where(static annotation => !annotation.Second.IsAlike && !BetweenPixels.Contains(annotation.First)).Should().BeEmpty("the two draw what we wrote alike");
        own.Where(static annotation => !annotation.Second.IsAlike && !OtherwiseInPdfJs.Contains(annotation.First)).Should().BeEmpty("what we write is what pdf.js draws of an annotation without");
        own.Count(static annotation => annotation.Second.IsAlike).Should().BeGreaterThan(9);
    }

    /// <summary>
    /// The ends and the corners of the figures whose files give a rectangle that touches them, Okular's line and pypdf's polyline among them, are drawn whole:
    /// a larger rectangle shows nothing more.
    /// </summary>
    [Fact]
    public async Task No_missing_appearance_is_cut_by_the_rectangle_of_its_file()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] files =
        [
            "vendor/pdfjs/okular-libreoffice62-line-without-appearance.pdf", "documents/contract/pypdf-contract-fr-annotated-without-appearances.pdf",
            "documents/report/pdfium-ink-annot.pdf", "documents/report/pdfium-polygon-annot.pdf",
        ];
        var paths = files.Select(file =>
        {
            var path = output.PathOf($"held-{Path.GetFileName(file)}");
            using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().BeGreaterThan(0, file);

            // The referee has a box to enlarge in an annotation that has an appearance alone.
            _ = Annotator.Remove(document, static filter => filter.Matching(static annotation => !annotation.HasAppearance));
            _ = document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
            return path;
        }).ToArray();

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", ["uncut", .. paths.Select(referee.Map)]);

        exitCode.Should().Be(0, stderr);
        JsonSerializer.Deserialize<Uncut[]>(stdout, JsonSerializerOptions.Web)!.Select(static document => document.Grown).Should().Equal(0, 0, 0, 0);
    }
}
