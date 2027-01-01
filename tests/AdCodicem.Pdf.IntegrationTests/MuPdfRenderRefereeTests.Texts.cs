using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <content>Free texts and stamps (M11, slice 4).</content>
public partial class MuPdfRenderRefereeTests
{
    /// <summary>Pages turned each way, one in a unit of its own, and one whose crop box is not its media box.</summary>
    private static readonly string[] Displayed =
    [
        "documents/contract/chromium-contract-fr.pdf",
        "vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf",
        "vendor/us-federal/docusign-pdfkit-gsa-sf30-contract-modification.pdf",
        "vendor/pdf-association/handwritten-compacted-syntax.pdf",
        "documents/invoice/chromium-invoice-fr.pdf",
        "vendor/uk-ogl/word2019-ccs-contract-schedule.pdf",
        "CROPPED",
    ];

    [Fact]
    public async Task Texts_and_stamps_display_alike_in_pdfjs_and_mupdf()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);

        // The last, a control: the same text, and another 3 points away.
        var pages = Displayed.Select(file => Written(file)).ToList();
        pages.Add(pages[0] with { PathForMuPdf = Written(Displayed[0], away: 3).Path });

        var compared = await AnnotationRendering.CompareAsync(referee, viewer, output, "annotation-texts", pages);

        using var scope = new AssertionScope();

        foreach (var (file, areas) in Displayed.Zip(compared))
        {
            areas.Should().HaveCount(5).And.OnlyContain(drawn => drawn.IsAlike, file);
        }

        compared[^1].Should().NotContain(drawn => drawn.IsAlike, "each is drawn 3 points away");

        // The size and the color its editor opens each text with, the faded one's drawn in a form of its own among them.
        foreach (var read in await new PdfJsReferee(viewer).AnswerAsync("annotations", [.. pages[..Displayed.Length].Select(page => page.Path)]))
        {
            read.GetProperty("annotations").EnumerateArray().Where(annotation => annotation.GetProperty("subtype").GetString() == "FreeText" && annotation.GetProperty("page").GetInt32() == 0)
                .Select(annotation => (annotation.GetProperty("size").GetDouble(), string.Join(' ', annotation.GetProperty("color").EnumerateArray())))
                .Should().BeEquivalentTo([(12d, "0 0 0"), (12d, "0 0 0"), (12d, "0 0 255"), (14d, "255 0 0")]);
        }
    }

    private AnnotatedPage Written(string file, double away = 0)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file == "CROPPED" ? Displayed[0] : file));

        if (file == "CROPPED")
        {
            document.Pages.Only(0).Crop(PdfCropArea.Margins(60));
        }

        var shown = document.Pages[default].CropBox;
        var annotator = new PdfAnnotator();
        var areas = new List<PdfRectangle>();
        void Add(PdfFreeText text) => areas.Add(annotator.Add(document, default, text).Area!.Value);
        PdfRectangle Part(double left, double bottom, double right, double top) => new(
            shown.Left + (left * shown.Width) + away, shown.Bottom + (bottom * shown.Height), shown.Left + (right * shown.Width) + away, shown.Bottom + (top * shown.Height));

        // Not black: pdf.js smooths a line at the very edge of an annotation twice, by itself then by the box that cuts it, and MuPDF once.
        static void Framed(PdfLineFrameBuilder frame) => frame.Filled(new PdfRgbColor(1, 1, 0.6)).Colored(new PdfGrayColor(0.6));
        Add(PdfFreeText.In(Part(0.05, 0.75, 0.45, 0.95), "À vérifier avant la signature", text => text
            .Framed(Framed).AlignedCenter()));
        Add(PdfFreeText.In(Part(0.05, 0.45, 0.4, 0.65), "Montant ?", text => text
            .Framed(Framed).PointingAt(new PdfPoint(shown.Left + (0.7 * shown.Width) + away, shown.Bottom + (0.4 * shown.Height)))));
        Add(PdfFreeText.In(Part(0.55, 0.75, 0.95, 0.95), "Typewritten", text => text
            .Typewritten().StyledAs(style => style.Colored(new PdfRgbColor(0, 0, 1)))));
        Add(PdfFreeText.In(Part(0.05, 0.05, 0.45, 0.25), "Faded", text => text
            .Framed(Framed).Faded(0.5).StyledAs(style => style.Bold().OfSize(14).Colored(new PdfRgbColor(1, 0, 0)))));
        areas.AddRange(annotator.Stamp(document, PdfStamp.CreateBuilder().Line("APPROVED").AtCenter(away, 0).Framed(PdfLineFrame.Default).OnPages(0).Build()).Select(static stamp => stamp.Area!.Value));
        var path = output.PathOf($"texts-{away}-{file.Replace('/', '_')}");

        // In an update, as one of them is signed.
        document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return new AnnotatedPage(path, default, areas);
    }
}
