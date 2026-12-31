using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The comparison of pdf.js's drawing of an annotation with MuPDF's tells what is alike from what is not.</summary>
public partial class MuPdfRenderRefereeTests
{
    private const string Straight = "1 0 0 1 0 0";
    private const string Turned90 = "0 1 -1 0 20 0";
    private const string Triangle = "2 2 m 18 2 l 10 18 l h";

    /// <summary>An appearance 20 points wide, and the same in another color.</summary>
    private static readonly (string Name, string Drawing, string Recolored)[] Marks =
    [
        ("an outline of half a point", $"0.5 w 0 G {Triangle} S", $"0.5 w 1 0 0 RG {Triangle} S"),
        ("an outline of a point", $"1 w 0 G {Triangle} S", $"1 w 1 0 0 RG {Triangle} S"),
        ("a filled icon", $"0 0.4 0.8 rg {Triangle} f", $"0.8 0.2 0 rg {Triangle} f"),
        ("a pale filled icon", $"1 1 0 rg {Triangle} f", $"0 1 1 rg {Triangle} f"),
    ];

    [Fact]
    public async Task Annotations_drawn_alike_by_pdfjs_and_mupdf_are_told_from_those_that_are_not()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var cases = new List<(string Name, AnnotatedPage Page, bool IsAlike)>();

        foreach (var (name, drawing, recolored) in Marks)
        {
            // At every part of a pixel an edge may fall on.
            foreach (var at in (double[])[100, 100.13, 100.25, 100.37])
            {
                Add($"{name} at {at}", new Mark(at, drawing), new Mark(at, drawing), isAlike: true);
            }

            var mark = new Mark(100.25, drawing);
            Add($"{name} that MuPDF does not draw", mark, null, isAlike: false);
            Add($"{name} that pdf.js does not draw", null, mark, isAlike: false);
            Add($"{name} 3 points away", mark, mark with { At = 103.25 }, isAlike: false);
            Add($"{name} turned", mark, mark with { Matrix = Turned90 }, isAlike: false);
            Add($"{name} of another color", mark, mark with { Drawing = recolored }, isAlike: false);
        }

        foreach (var width in (double[])[0.5, 1, 1.5, 2])
        {
            foreach (var at in (double[])[60, 60.13, 60.25, 60.37])
            {
                var frame = new Mark(at, FormattableString.Invariant($"{width} w 0 G {(width / 2) + 0.3} {(width / 2) + 0.3} {200 - width - 0.6} {80 - width - 0.6} re S"), 200, 80);
                Add(FormattableString.Invariant($"a frame of {width} at {at}"), frame, frame, isAlike: true);
                Add(FormattableString.Invariant($"a frame of {width} at {at}, 3 points away"), frame, frame with { At = at + 3 }, isAlike: false);
            }
        }

        // Where the page shown starts elsewhere than its space does, is turned, or is of another unit, the pixels compared are still the annotation's.
        foreach (var page in (string[])
        [
            "/MediaBox [-20 -30 300 200]", "/MediaBox [-20 -30 300 200] /CropBox [10 40 260 190] /Rotate 90", "/MediaBox [-20 -30 300 200] /CropBox [10 40 260 190] /Rotate 180 /UserUnit 1.5",
            "/MediaBox [-20 -30 300 200] /CropBox [10 40 260 190] /Rotate 270", "/MediaBox [0 0 300 200] /UserUnit 0.88",
        ])
        {
            var mark = new Mark(100.25, $"0 0.4 0.8 rg {Triangle} f") { Page = page };
            Add($"an icon on a page of {page}", mark, mark, isAlike: true);
            Add($"an icon on a page of {page}, 3 points away", mark, mark with { At = 103.25 }, isAlike: false);
        }

        // What is under it, which one engine alone draws, leaves some of it to compare, or too little.
        foreach (var (covered, isAlike) in (ReadOnlySpan<(double, bool)>)[(6, true), (16, false), (40, false)])
        {
            var mark = new Mark(100.25, $"0 0.4 0.8 rg {Triangle} f");
            var under = mark with { Under = FormattableString.Invariant($"0 g 90 90 {10.25 + covered} 40 re f") };
            Add($"an icon whose page differs under {covered} points of it", mark, under, isAlike);
        }

        var compared = await AnnotationRendering.CompareAsync(referee, viewer, output, "annotation-control", [.. cases.Select(entry => entry.Page)]);

        cases.Zip(compared, static (entry, drawn) => (entry.Name, entry.IsAlike, Drawn: drawn.Single())).Where(static entry => entry.Drawn.IsAlike != entry.IsAlike)
            .Should().BeEmpty("the comparison takes what is alike and refuses what is not");

        void Add(string name, Mark? inPdfJs, Mark? inMuPdf, bool isAlike)
        {
            var mark = inPdfJs ?? inMuPdf!;
            var area = new PdfRectangle(mark.At, mark.At, mark.At + mark.Width, mark.At + mark.Height);
            var number = cases.Count;
            var page = new AnnotatedPage(Write(inPdfJs, mark.Page, $"annotation-control-{number}a.pdf"), (PdfPageIndex)0, [area]) { PathForMuPdf = Write(inMuPdf, mark.Page, $"annotation-control-{number}b.pdf") };
            cases.Add((name, page, isAlike));
        }
    }

    private string Write(Mark? mark, string page, string name)
    {
        var under = mark?.Under ?? string.Empty;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R {page} /Contents 6 0 R /Annots [{(mark is null ? string.Empty : "4 0 R")}] >>")
            .WithObject(6, FormattableString.Invariant($"<< /Length {under.Length} >>\nstream\n{under}\nendstream"));

        if (mark is not null)
        {
            _ = builder
                .WithObject(4, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Square /F 4 /Rect [{mark.At} {mark.At} {mark.At + mark.Width} {mark.At + mark.Height}] /AP << /N 5 0 R >> >>"))
                .WithObject(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /XObject /Subtype /Form /BBox [0 0 {mark.Width} {mark.Height}] /Matrix [{mark.Matrix}] /Length {mark.Drawing.Length} >>\nstream\n{mark.Drawing}\nendstream"));
        }

        var path = output.PathOf(name);
        File.WriteAllBytes(path, builder.BuildClassic(rootNumber: 1));
        return path;
    }

    /// <summary>What an annotation draws, and where.</summary>
    private sealed record Mark(double At, string Drawing, double Width = 20, double Height = 20, string Matrix = Straight)
    {
        public string Page { get; init; } = "/MediaBox [0 0 300 200]";

        /// <summary>Gets what the page itself draws.</summary>
        public string Under { get; init; } = string.Empty;
    }
}
