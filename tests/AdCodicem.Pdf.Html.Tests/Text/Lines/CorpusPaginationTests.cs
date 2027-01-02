using System.Globalization;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>The sources of the reference documents, against what Chromium makes of them: <c>tests/corpus/build/chromium_lines.mjs</c> wrote it.</summary>
public sealed class CorpusPaginationTests
{
    /// <summary>What a browser has of its own for the elements of the sources; the boxes side by side are blocks here, each put at the width Chromium gives it.</summary>
    private const string Usual = "<style>header, footer, nav, table, thead, tbody, tfoot, tr, th, td, h1, h2 { display: block } h1, h2, th, strong { font-weight: bold } h1 { font-size: 2em } h2 { font-size: 1.5em }</style>";

    [Theory]
    [InlineData("contract-fr.html")]
    [InlineData("invoice-fr.html")]
    [InlineData("report-fr.html")]
    public void Each_paragraph_of_a_source_is_in_the_lines_chromium_has(string source)
    {
        using var bench = new LineBench();
        var html = File.ReadAllText(Path.Combine(Corpus.Root, "sources", source)).Replace("<head>", "<head>" + Usual, StringComparison.Ordinal);
        var paragraphs = new List<InlineContent>();
        var boxes = new LayoutBench();
        Gather(boxes.Build(LayoutBench.Parse(html))!, paragraphs);

        foreach (var box in boxes.Fixed)
        {
            Gather(box.Box, paragraphs);
        }

        var expected = ChromiumLines.Read("chromium-lines.txt", source);

        paragraphs.Should().HaveSameCount(expected);

        foreach (var (content, (width, lines)) in paragraphs.Zip(expected))
        {
            // A block as wide as its text is so in our measure of it.
            var widthOf = width == "fit" ? bench.Lines.Measure(content, null, bench.Boxes).Most : LayoutUnit.Of(double.Parse(width, CultureInfo.InvariantCulture));

            bench.Lines.LayOut(content, default, new ContainingBlock(widthOf, null), bench.Boxes)
                .Select(line => LineBench.TextOf(line.Line).TrimEnd(' ')).Should().Equal(lines, (ours, theirs) => ours.Equals(theirs, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void The_iban_of_the_invoice_is_cut_in_a_narrow_cell_and_never_within_what_is_read_as_one_character()
    {
        // The letters after the number each have an accent of their own, and the last sign is made of several.
        LineBench.Break("<div style=\"width: 40mm; overflow-wrap: anywhere; font: 7.5pt 'Liberation Sans'\">IBAN FR76\u00A03000\u00A04008\u00A02800\u00A00123\u00A04567\u00A0890</div>")
            .Should().Be("IBAN|FR76\u00A03000\u00A04008\u00A02800\u00A00123\u00A04567|\u00A0890");
        LineBench.Break("<div style=\"width: 1px; overflow-wrap: anywhere\">Fe\u0301x\U0001F469\u200D\U0001F469</div>").Should().Be("F|e\u0301|x|\U0001F469\u200D\U0001F469");
    }

    private static void Gather(Box box, List<InlineContent> paragraphs)
    {
        switch (box)
        {
            case BlockBox { Content.Value: InlineContent content }:
                paragraphs.Add(content);
                break;

            case BlockBox { Content.Value: TableGrid grid }:
                foreach (var cell in grid.Rows.SelectMany(static row => row.Cells))
                {
                    Gather(cell.Box, paragraphs);
                }

                break;

            case BlockBox { Blocks: { } blocks }:
                foreach (var child in blocks)
                {
                    Gather(child, paragraphs);
                }

                break;
        }
    }
}
