using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>A document read, or one of the parts it is read in.</summary>
/// <param name="Document">The document, which a section is in the body of.</param>
/// <param name="Source">What its places are in (<see cref="HtmlLocation.Source"/>).</param>
/// <param name="Lines">The lines of the text it was read from.</param>
/// <param name="Encoding">The name of the encoding it was read in, which a stylesheet it names and that says none is read in too.</param>
/// <param name="Body">The body a section is in; null for a document.</param>
/// <param name="Lead">How many characters were put before its first, on its first line.</param>
internal readonly record struct DocumentPart(IHtmlDocument Document, string Source, SourceLines Lines, string Encoding, IElement? Body = null, int Lead = 0)
{
    /// <summary>Gets its nodes: those of a document, its <c>html</c> element among them, or those of a section.</summary>
    public INodeList Nodes => (Body ?? (INode)Document).ChildNodes;

    /// <summary>Gets how deep its nodes are, the <c>html</c> element of a document being the first level.</summary>
    public int Depth => Body is null ? 1 : 3;

    /// <summary>
    /// Gives the place a node was read at: an element's own; for a text, or an element the parser added, such as the <c>tbody</c> of a table that has none, that of
    /// the element it is in; the start of the part where none was written.
    /// </summary>
    public HtmlLocation LocationOf(INode node)
    {
        for (var element = node as IElement ?? node.ParentElement; element is not null; element = element.ParentElement)
        {
            if (HasPlace(element))
            {
                var (line, column) = Lines.PlaceOf(element.SourceReference!.Position.Index);
                return new HtmlLocation(Source, line, line == 1 ? column - Lead : column);
            }
        }

        return new HtmlLocation(Source, 1, 1);
    }

    /// <summary>Tells whether an element has a place of its own: an <c>svg</c>, or an element the parser added, has none.</summary>
    /// <param name="element">The element.</param>
    public bool HasPlace(IElement element) => element.SourceReference is { Position.Index: var index } && index >= Lead;
}
