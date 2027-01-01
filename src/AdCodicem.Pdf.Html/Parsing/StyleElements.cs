using AdCodicem.Pdf.Html.Resources;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>What a part of a document says of its styles and of where its addresses start, gathered before it is laid out.</summary>
/// <param name="Base">The address its <c>base</c> gives; <see cref="ResourceAddress.Root"/> where it has none.</param>
/// <param name="Stylesheets">The <c>link</c> elements that name a stylesheet to apply, and the <c>style</c> elements that are one, in their order.</param>
internal sealed record StyleElements(ResourceAddress Base, IReadOnlyList<IElement> Stylesheets)
{
    /// <summary>Gathers them.</summary>
    /// <param name="nodes">The nodes of the part.</param>
    public static StyleElements Of(INodeList nodes)
    {
        ResourceAddress? found = null;
        var stylesheets = new List<IElement>();
        var levels = new Stack<(INodeList Nodes, int Next)>();
        levels.Push((nodes, 0));

        while (levels.TryPop(out var level))
        {
            if (level.Next == level.Nodes.Length)
            {
                continue;
            }

            levels.Push(level with { Next = level.Next + 1 });

            if (level.Nodes[level.Next] is not IElement element)
            {
                continue;
            }

            // An SVG image may have elements of these names, which are not HTML's.
            var name = element.NamespaceUri == NamespaceNames.HtmlUri || (element.NamespaceUri == NamespaceNames.SvgUri && element.LocalName == "style") ? element.LocalName : string.Empty;

            switch (name)
            {
                // The first that has one counts, wherever it is (HTML Standard, 4.2.3, The base element).
                case "base" when found is null && element.GetAttribute("href") is { } href:
                    found = BaseOf(href);
                    break;

                case "link" when NamesStylesheet(element):
                    stylesheets.Add(element);
                    break;

                // One in an SVG image is the document's as well (SVG 2, 6.6, The style element).
                case "style" when element.GetAttribute("type") is null or "" || element.GetAttribute("type")!.Equals("text/css", StringComparison.OrdinalIgnoreCase):
                    stylesheets.Add(element);
                    break;
            }

            levels.Push((element.ChildNodes, 0));
        }

        return new StyleElements(found ?? ResourceAddress.Root, stylesheets);
    }

    /// <summary>
    /// Gives how many characters the tag that opens an element has, so that its text is placed: right where its attributes are written the common way, with one
    /// space before each and quotes around its value, and near it otherwise, on a line that is right where the tag is on one.
    /// </summary>
    /// <param name="element">The element.</param>
    public static int LengthOfTag(IElement element) => LengthBefore(element, string.Empty) + 1;

    /// <summary>Gives how many characters the tag that opens an element has before the value of its <c>style</c> attribute, as right as <see cref="LengthOfTag"/> is.</summary>
    /// <param name="element">The element, which has the attribute.</param>
    public static int LengthBeforeStyle(IElement element) => LengthBefore(element, "style") + " style='".Length;

    private static int LengthBefore(IElement element, string name)
    {
        var length = element.LocalName.Length + 1;

        foreach (var attribute in element.Attributes)
        {
            if (attribute.Name == name)
            {
                break;
            }

            length += attribute.Name.Length + (attribute.Value.Length == 0 ? 1 : attribute.Value.Length + 4);
        }

        return length;
    }

    /// <summary>Gives the text of a <c>style</c> element: its own, and not that of the elements in it, which one in an SVG image may have (HTML Standard, 4.2.6).</summary>
    /// <param name="style">The element.</param>
    /// <remarks>With theirs, the same text would be read once for each level of elements that are one in the other.</remarks>
    public static string TextOf(IElement style) => string.Concat(style.ChildNodes.OfType<IText>().Select(static text => text.Data));

    /// <summary>Gives the address of a <c>base</c>: one that runs, holds data or does not read is as none (HTML Standard, 4.2.3, set the frozen base URL).</summary>
    private static ResourceAddress BaseOf(string href) => AddressResolver.ResolveBase(href, ResourceAddress.Root) switch
    {
        DataAddress or UnreadableAddress or OtherAddress { Uri.Scheme: "javascript" } => ResourceAddress.Root,
        PlacedAddress placed => placed,
        FileAddress file => file,
        OtherAddress other => other,
        RefusedAddress refused => refused,
    };

    /// <summary>
    /// Tells a link to a stylesheet that applies: neither one turned off nor an alternative one, which is for a reader to choose, nor one in another language of
    /// styles (HTML Standard, 4.6.8.23, Link type "stylesheet"). Those with titles of their own all apply, where a browser takes the first title alone.
    /// </summary>
    private static bool NamesStylesheet(IElement link)
    {
        var rel = (link.GetAttribute("rel") ?? string.Empty).AsSpan();
        var (isStylesheet, isAlternate) = (false, false);

        foreach (var range in rel.SplitAny(" \t\n\f\r"))
        {
            var word = rel[range];
            isStylesheet |= word.Equals("stylesheet", StringComparison.OrdinalIgnoreCase);
            isAlternate |= word.Equals("alternate", StringComparison.OrdinalIgnoreCase);
        }

        return isStylesheet
            && !(isAlternate && !string.IsNullOrEmpty(link.GetAttribute("title")))
            && !link.HasAttribute("disabled")
            && (link.GetAttribute("type") is not { Length: > 0 } type || EssenceOf(type).Equals("text/css", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Gives a media type without its parameters, as in <c>text/css; charset=utf-8</c>.</summary>
    private static ReadOnlySpan<char> EssenceOf(ReadOnlySpan<char> type)
    {
        var end = type.IndexOf(';');
        return (end < 0 ? type : type[..end]).Trim();
    }
}
