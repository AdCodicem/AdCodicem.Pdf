using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Lines of text, read both ways or not: as the engine has them, and drawn on pages for other tools to read.</summary>
internal static class BidiPages
{
    /// <summary>What a document says before the body a test gives: nothing around it, and a font with the letters of Arabic after the one that has the others.</summary>
    internal const string Start = "<body style=\"margin: 0; line-height: 1.25; font-family: 'Liberation Serif', 'Noto Sans Arabic'\">";

    private const double PointsPerPixel = 0.75;

    internal static Box Build(string body) => new LayoutBench().Build(LayoutBench.Parse("<!doctype html>" + Start + Unescape(body)))!;

    /// <summary>Gives a body with its feeds and its tabs, written <c>\n</c> and <c>\t</c> in the file of those asked of Chromium.</summary>
    internal static string Unescape(string body) => body.Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\t", "\t", StringComparison.Ordinal);

    /// <summary>Draws the letters of each body on a page of its own, of 800 by 1000 CSS pixels.</summary>
    internal static byte[] Draw(params IEnumerable<string> bodies)
    {
        using var bench = new LineBench();

        return Draw(750, bodies.Select(body => bench.Boxes.LayOut(Build(body), LayoutBench.Page).Fragment));
    }

    /// <summary>Draws the letters of each thing laid out on a page of its own, 600 points wide.</summary>
    internal static byte[] Draw(double height, IEnumerable<Fragment> pages)
    {
        using var file = new MemoryStream();
        var document = new GeneratedDocument(file, PdfGenerationOptions.Default, ShapingBench.Fonts);

        foreach (var page in pages)
        {
            Draw((GeneratedCanvas)document.AddPage(new PdfPageSize(600, height)), new PlacedFragment(default, default, page), 0, 0, height);
        }

        document.Finish(cancellationToken: TestContext.Current.CancellationToken);

        return file.ToArray();
    }

    /// <summary>Gives the letters of a run from left to right, each with where it starts from the left of the run, in CSS pixels; of those that are drawn together, the first.</summary>
    internal static IEnumerable<(char Letter, double Left)> LettersOf(TextRun run, bool hasSpaces = false)
    {
        var (face, text) = (run.Shaped.Run.Face, run.Shaped.Run.Text);
        var glyphs = run.Shaped.Run.Glyphs.ToArray();
        var left = 0d;

        foreach (var cluster in glyphs.GroupBy(static glyph => glyph.Cluster))
        {
            var width = (cluster.Sum(static glyph => (double)glyph.Advance) * run.Size / face.UnitsPerEm) + run.LetterSpacing;

            if (width > 0 && (hasSpaces || !char.IsWhiteSpace(text[cluster.Key])))
            {
                yield return (text[cluster.Key], left);
            }

            left += width;
        }
    }

    private static void Draw(GeneratedCanvas canvas, PlacedFragment placed, double left, double top, double height)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);

        if (placed.Fragment is TextFragment text)
        {
            text.Run.Draw(canvas, left * PointsPerPixel, height - ((top + text.Baseline.Pixels) * PointsPerPixel), PdfColor.Black);
        }

        foreach (var child in placed.Fragment.Children)
        {
            Draw(canvas, child, left, top, height);
        }
    }
}
