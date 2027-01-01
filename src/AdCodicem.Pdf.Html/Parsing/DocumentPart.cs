using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>A document read, or one of the parts it is read in.</summary>
/// <param name="Nodes">Its nodes: the <c>html</c> element of a document, or the nodes of a section.</param>
/// <param name="Source">What its places are in (<see cref="HtmlLocation.Source"/>).</param>
/// <param name="Depth">How deep its nodes are, the <c>html</c> element of a document being the first level, and a section in the body of one.</param>
/// <param name="Lead">How many characters were put before its first, on its first line.</param>
internal readonly record struct DocumentPart(INodeList Nodes, string Source, int Depth = 1, int Lead = 0)
{
    /// <summary>Gives the place a node was read at: an element's own, or, for a text, that of the element it is in.</summary>
    /// <returns>The place; null for an element the parser added, such as the <c>tbody</c> of a table that has none, outside any that was written.</returns>
    public HtmlLocation? LocationOf(INode node)
    {
        for (var element = node as IElement ?? node.ParentElement; element is not null; element = element.ParentElement)
        {
            if (element.SourceReference is { Position: { Line: > 0 } position } && position.Column - (position.Line == 1 ? Lead : 0) is > 0 and var column)
            {
                return new HtmlLocation(Source, position.Line, column);
            }
        }

        return null;
    }
}
