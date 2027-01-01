using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>A document read, or one of the parts it is read in.</summary>
/// <param name="Nodes">Its nodes: the <c>html</c> element of a document, or the nodes of a section.</param>
/// <param name="Source">What its places are in (<see cref="HtmlLocation.Source"/>).</param>
/// <param name="Lines">The lines of the text it was read from.</param>
/// <param name="Depth">How deep its nodes are, the <c>html</c> element of a document being the first level, and a section in the body of one.</param>
/// <param name="Lead">How many characters were put before its first, on its first line.</param>
/// <param name="Encoding">The name of the encoding it was read in, which a stylesheet it names and that says none is read in too.</param>
internal readonly record struct DocumentPart(INodeList Nodes, string Source, SourceLines Lines, string Encoding, int Depth = 1, int Lead = 0)
{
    /// <summary>
    /// Gives the place a node was read at: an element's own; for a text, or an element the parser added, such as the <c>tbody</c> of a table that has none, that of
    /// the element it is in; the start of the part where none was written.
    /// </summary>
    public HtmlLocation LocationOf(INode node)
    {
        for (var element = node as IElement ?? node.ParentElement; element is not null; element = element.ParentElement)
        {
            if (element.SourceReference?.Position.Index is { } index && index >= Lead)
            {
                var (line, column) = Lines.PlaceOf(index);
                return new HtmlLocation(Source, line, line == 1 ? column - Lead : column);
            }
        }

        return new HtmlLocation(Source, 1, 1);
    }
}
