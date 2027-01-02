using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Puts the text of a body in lines, in the Liberation fonts, and says what each line has.</summary>
internal sealed class LineBench : IDisposable
{
    private readonly RenderFindings _findings = new(100);

    public LineBench(PdfFontRegistry? fonts = null, PdfRenderOptions? options = null, IPdfHyphenator? hyphenator = null, CancellationToken cancellationToken = default)
    {
        Lines = new InlineLayout(fonts ?? ShapingBench.Fonts, hyphenator, new LimitGuard(options ?? PdfRenderOptions.Default, _findings), _findings, cache: null, cancellationToken);
        Boxes = new BlockLayout(Lines, cancellationToken);
    }

    /// <summary>Gets what was found wrong.</summary>
    public IReadOnlyList<PdfRenderFinding> Findings => _findings.ToReport().Findings;

    /// <summary>Gets what puts text in lines.</summary>
    public InlineLayout Lines { get; }

    /// <summary>Gets what lays out boxes.</summary>
    public BlockLayout Boxes { get; }

    public void Dispose() => Lines.Dispose();

    /// <summary>Gives the lines of a body, in the order of the document.</summary>
    public IReadOnlyList<PlacedFragment> LinesIn(string body)
    {
        var lines = new List<PlacedFragment>();
        var box = new LayoutBench().Build(LayoutBench.Parse("<!doctype html><html><body style=\"margin: 0\">" + body))!;
        Gather(new PlacedFragment(default, default, Boxes.LayOut(box, LayoutBench.Page).Fragment), default, default, lines);

        return lines;
    }

    /// <summary>Gives the text of each line of a body.</summary>
    public IReadOnlyList<string> TextsIn(string body) => [.. LinesIn(body).Select(line => TextOf(line.Fragment))];

    /// <summary>Gives the text of each line in something laid out.</summary>
    public static IReadOnlyList<string> TextsOf(PlacedFragment placed)
    {
        var lines = new List<PlacedFragment>();
        Gather(placed, default, default, lines);

        return [.. lines.Select(line => TextOf(line.Fragment))];
    }

    /// <summary>Gives the text of each line of a body, the lines parted by a bar.</summary>
    public static string Break(string body)
    {
        using var bench = new LineBench();

        return string.Join("|", bench.TextsIn(body));
    }

    /// <summary>Gives the text of something, a box being there as <c>#</c>.</summary>
    public static string TextOf(Fragment fragment)
    {
        var text = new StringBuilder();
        Write(fragment, text);

        return text.ToString();
    }

    /// <summary>Says where everything in a line is: what it is, its left, its top, its width and its height.</summary>
    public static string Say(PlacedFragment line)
    {
        var said = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"line {line.Left.Pixels:0.##} {line.Top.Pixels:0.##} {line.Fragment.Width.Pixels:0.##} {line.Fragment.Height.Pixels:0.##} at {((LineFragment)line.Fragment).FirstLine!.Value.Baseline.Pixels:0.##}"));
        Say(line.Fragment, default, default, said);

        return said.ToString();
    }

    /// <summary>Says the same of a line that is on its own.</summary>
    public static string SayLine(PlacedLine line) => Say(new PlacedFragment(line.Left, line.Top, line.Line));

    private static void Say(Fragment of, LayoutUnit left, LayoutUnit top, StringBuilder said)
    {
        foreach (var child in of.Children)
        {
            var (x, y) = (left + child.Left, top + child.Top);
            var name = child.Fragment switch
            {
                TextFragment text => $"'{text.Run.Shaped.Run.Text}'",
                InlineBoxFragment { Box.Source.Element: { } element } => element.Id is { Length: > 0 } id ? id : element.LocalName,
                _ => "#",
            };
            said.Append(CultureInfo.InvariantCulture, $", {name} {x.Pixels:0.##} {y.Pixels:0.##} {child.Fragment.Width.Pixels:0.##} {child.Fragment.Height.Pixels:0.##}");

            if (child.Fragment is InlineBoxFragment)
            {
                Say(child.Fragment, x, y, said);
            }
        }
    }

    private static void Write(Fragment fragment, StringBuilder text)
    {
        switch (fragment)
        {
            case TextFragment { Run.Shaped.Run.Text: var letters }:
                text.Append(letters);
                break;

            case BoxFragment:
                text.Append('#');
                break;

            default:
                foreach (var child in fragment.Children)
                {
                    Write(child.Fragment, text);
                }

                break;
        }
    }

    private static void Gather(PlacedFragment placed, LayoutUnit left, LayoutUnit top, List<PlacedFragment> lines)
    {
        placed = placed with { Left = placed.Left + left, Top = placed.Top + top };

        if (placed.Fragment is LineFragment)
        {
            lines.Add(placed);
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, placed.Left, placed.Top, lines);
        }
    }
}
