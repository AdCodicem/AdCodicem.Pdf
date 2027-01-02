using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Lays out documents on pages whose content is 100 by 100 CSS pixels, unless a test says otherwise: five lines.</summary>
internal sealed class PageBench(PlainLines? lines = null, PdfRenderOptions? options = null) : IPageSheets
{
    private readonly RenderFindings _findings = new(100);

    /// <summary>Gets what gives the height of the content of a page.</summary>
    internal Func<PageTraits, double> HeightOf { get; init; } = _ => 100;

    /// <summary>Gets what gives the width of the content of a page.</summary>
    internal Func<PageTraits, double> WidthOf { get; init; } = _ => 100;

    /// <summary>Gets what gives the margins of a page, the same on each side.</summary>
    internal Func<PageTraits, double> MarginOf { get; init; } = _ => 10;

    internal PlainLines Lines { get; } = lines ?? new();

    internal IReadOnlyList<PdfRenderFinding> Findings => _findings.ToReport().Findings;

    public PageSheet Of(PageTraits page, IElement first) => new(WidthOf(page) + (2 * MarginOf(page)), HeightOf(page) + (2 * MarginOf(page)), new EdgeLengths(MarginOf(page), MarginOf(page), MarginOf(page), MarginOf(page)), default, default, PdfPageRotation.None);

    internal IEnumerable<LaidOutPage> Paginate(Box root, CancellationToken cancellationToken = default)
    {
        static HtmlLocation Locate(IElement element) => new(element.Id is { Length: > 0 } id ? id : element.LocalName, 1, 1);

        return new Paginator(new BlockLayout(Lines, cancellationToken), this, new BreakReport(_findings, Locate), new LimitGuard(options ?? PdfRenderOptions.Default, _findings), Locate).Paginate(root);
    }

    internal List<LaidOutPage> PagesOf(string body, string html = "") =>
        [.. Paginate(new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><html {html}><body style=\"margin: 0; line-height: 20px; font-size: 10px; orphans: 1; widows: 1\">{body}"))!)];

    /// <summary>Writes pages as a test reads them: <c>a 0 20, b 20 80 | b 0 10</c>, what has an <c>id</c>, its top and its height, page after page. A blank page is <c>-</c>.</summary>
    internal static string Say(string body, string html = "") => new PageBench().SayAll(body, html);

    internal string SayAll(string body, string html = "") => string.Join(" | ", PagesOf(body, html).Select(Say));

    internal static string Say(LaidOutPage page) => page.Root is { } root ? string.Join(", ", PlacesIn(root).Select(static place => place.ToString())) : "-";

    /// <summary>Gives what each page has of the boxes with an <c>id</c>.</summary>
    internal static List<PartPlace> PlacesIn(PlacedFragment root)
    {
        List<PartPlace> places = [];
        Gather(root, 0, 0, places);

        return places;
    }

    private static void Gather(PlacedFragment placed, double left, double top, List<PartPlace> places)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);

        if (placed.Fragment is BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source: { Part: CssPseudoElement.None, Element.Id: { Length: > 0 } id } } } box)
        {
            places.Add(new PartPlace(id, left, top, box));
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, top, places);
        }

        foreach (var aside in (placed.Fragment as BoxFragment)?.Asides ?? [])
        {
            if (aside.Placed is { } there)
            {
                Gather(there, left, top, places);
            }
        }
    }
}

/// <summary>Where a part of an element is on a page, in CSS pixels.</summary>
internal sealed record PartPlace(string Name, double Left, double Top, BoxFragment Part)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} {Top:0.##} {Part.Height.Pixels:0.##}");
}
