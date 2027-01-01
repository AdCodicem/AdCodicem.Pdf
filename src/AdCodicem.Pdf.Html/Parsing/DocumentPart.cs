using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>A document read, or one of the parts it is read in.</summary>
/// <param name="Nodes">Its nodes: the <c>html</c> element of a document, or the nodes of a section.</param>
/// <param name="Source">What its places are in (<see cref="HtmlLocation.Source"/>).</param>
internal readonly record struct DocumentPart(INodeList Nodes, string Source)
{
    /// <summary>Gives the place a node was read at: an element's own, or, for a text, that of the element it is in.</summary>
    /// <returns>The place; null for an element the parser added, such as the <c>tbody</c> of a table that has none, outside any that was written.</returns>
    public HtmlLocation? LocationOf(INode node)
    {
        for (var element = node as IElement ?? node.ParentElement; element is not null; element = element.ParentElement)
        {
            if (element.SourceReference is { Position: { Line: > 0, Column: > 0 } position })
            {
                return new HtmlLocation(Source, position.Line, position.Column);
            }
        }

        return null;
    }
}
