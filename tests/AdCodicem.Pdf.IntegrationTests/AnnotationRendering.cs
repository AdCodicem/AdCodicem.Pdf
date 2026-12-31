using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Whether pdf.js and MuPDF draw annotations alike (<c>Referees/pdfjs/pdfjs_draw.mjs</c>, <c>Referees/annotation_rendering.py</c>): what the annotations
/// change on the page, at 150 dpi, with no region of touching pixels drawn otherwise over 144, a square of 2 mm.
/// </summary>
/// <remarks>
/// A call takes every page of a test at once: it costs one command in each container. pdf.js draws an annotation that is not turned with its page
/// (<c>NoRotate</c>) as if it were, and its viewer puts it upright by itself: on a page shown turned, such an annotation is not compared.
/// </remarks>
internal static class AnnotationRendering
{
    /// <summary>Compares the annotations of <paramref name="pages"/>: for each page, an answer an area, in the order given.</summary>
    /// <param name="mupdf">The container MuPDF is in.</param>
    /// <param name="pdfJs">The container pdf.js is in.</param>
    /// <param name="output">Where the images are written.</param>
    /// <param name="name">What names the images, which no other test uses.</param>
    /// <param name="pages">The pages.</param>
    public static async Task<IReadOnlyList<IReadOnlyList<AnnotationDrawing>>> CompareAsync(
        PythonRefereeContainer mupdf, PdfJsRefereeContainer pdfJs, RefereeOutput output, string name, IReadOnlyList<AnnotatedPage> pages)
    {
        var request = output.PathOf($"{name}.json");
        var items = pages.Select((page, at) => new
        {
            pdfjs = pdfJs.Map(page.Path),
            mupdf = mupdf.Map(page.PathForMuPdf ?? page.Path),
            page = page.Page.Value,
            drawing = $"{RefereeOutput.MountPoint}/{name}-{at}",
            areas = page.Areas.Select(area => new[] { area.Left, area.Bottom, area.Right, area.Top }),
        });
        await File.WriteAllTextAsync(request, JsonSerializer.Serialize(items), TestContext.Current.CancellationToken).ConfigureAwait(false);

        var (exitCode, _, stderr) = await pdfJs.RunAsync("node", $"{PdfJsRefereeContainer.Home}/pdfjs_draw.mjs", pdfJs.Map(request)).ConfigureAwait(false);
        exitCode.Should().Be(0, $"pdf.js draws the pages of {name}: {stderr}");
        (exitCode, var stdout, stderr) = await mupdf.RunScriptAsync("annotation_rendering.py", mupdf.Map(request)).ConfigureAwait(false);
        exitCode.Should().Be(0, $"MuPDF draws the pages of {name}: {stderr}");
        return JsonSerializer.Deserialize<AnnotationDrawing[][]>(stdout, JsonSerializerOptions.Web)!;
    }
}

/// <summary>A page whose annotations two engines draw.</summary>
/// <param name="Path">The document, corpus-relative or of the output directory.</param>
/// <param name="Page">The page.</param>
/// <param name="Areas">The rectangles of the annotations compared, in the page's own space.</param>
internal sealed record AnnotatedPage(string Path, PdfPageIndex Page, IReadOnlyList<PdfRectangle> Areas)
{
    /// <summary>Gets the document MuPDF draws in place of it, to show that a difference is seen; null for the same one.</summary>
    public string? PathForMuPdf { get; init; }
}

/// <summary>How two engines drew an annotation.</summary>
/// <param name="InPdfJs">How many pixels it changes in pdf.js.</param>
/// <param name="InMuPdf">How many it changes in MuPDF.</param>
/// <param name="Changed">How many it changes in either.</param>
/// <param name="Compared">How many of those are compared: where the two draw the page alike without it.</param>
/// <param name="Region">How many pixels the largest region of touching ones drawn otherwise holds.</param>
internal sealed record AnnotationDrawing(int InPdfJs, int InMuPdf, int Changed, int Compared, int Region)
{
    private const int LargestRegion = 144;

    /// <summary>Gets a value indicating whether both show it, and alike, half at least of what it changes being compared.</summary>
    public bool IsAlike => InPdfJs > 0 && InMuPdf > 0 && 2 * Compared >= Changed && Region <= LargestRegion;
}
