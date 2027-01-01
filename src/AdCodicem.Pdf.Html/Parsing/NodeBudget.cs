using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser.Tokens.Struct;
using AngleSharp.Mathml.Dom;
using AngleSharp.Svg.Dom;
using AngleSharp.Text;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Counts the elements and the attributes the parser makes, and stops it past the most allowed.</summary>
/// <remarks>
/// The length of a document does not bound them: after a <c>&lt;b&gt;</c> that is not closed, each paragraph starts with a copy of it, and so for hundreds of
/// them (HTML Standard, 13.2.4.3, The list of active formatting elements). The parser makes most elements through the factories of its context, which this is, copies
/// among them, and says which it makes of a tag, those the factories do not see among them: each is counted once. It does neither for a fragment, where the
/// factories are its own and an <c>svg</c> is told by nothing: so a section is read as a document (<see cref="DocumentReader"/>).
/// </remarks>
/// <param name="limit">The most elements and attributes of a part of the document.</param>
internal sealed class NodeBudget(int limit)
    : IElementFactory<Document, HtmlElement>, IElementFactory<Document, SvgElement>, IElementFactory<Document, MathElement>
{
    private static readonly IElementFactory<Document, HtmlElement> Html = FactoryOf<HtmlElement>();
    private static readonly IElementFactory<Document, SvgElement> Svg = FactoryOf<SvgElement>();
    private static readonly IElementFactory<Document, MathElement> Math = FactoryOf<MathElement>();

    /// <summary>The most attributes an element of each name was written with: what a copy of one may have, which the factory is not told.</summary>
    private readonly Dictionary<string, int> _attributes = new(StringComparer.Ordinal);

    private long _count;
    private IElement? _made;
    private int _copied;

    /// <summary>The attributes of the last tag that has any, and where it is: an element is made before it takes those of its tag.</summary>
    private (TextPosition Position, int Attributes) _tag;

    /// <summary>Gets the document being made; null until its first element is.</summary>
    public Document? Document { get; private set; }

    /// <summary>Gives the configuration of the parser that makes its elements through this.</summary>
    public IConfiguration Configure() => Configuration.Default
        .Without<IElementFactory<Document, HtmlElement>>()
        .Without<IElementFactory<Document, SvgElement>>()
        .Without<IElementFactory<Document, MathElement>>()
        .With(this);

    /// <summary>Starts a part of the document.</summary>
    public void Reset()
    {
        (_count, _made, _copied, _tag, Document) = (0, null, 0, default, null);
        _attributes.Clear();
    }

    /// <inheritdoc/>
    HtmlElement IElementFactory<Document, HtmlElement>.Create(Document document, string localName, string? prefix, NodeFlags flags) =>
        Make(Html, document, localName, prefix, flags);

    /// <inheritdoc/>
    SvgElement IElementFactory<Document, SvgElement>.Create(Document document, string localName, string? prefix, NodeFlags flags) =>
        Make(Svg, document, localName, prefix, flags);

    /// <inheritdoc/>
    MathElement IElementFactory<Document, MathElement>.Create(Document document, string localName, string? prefix, NodeFlags flags) =>
        Make(Math, document, localName, prefix, flags);

    /// <summary>Counts an element made of a tag, unless the factory made it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="position">Where its tag is.</param>
    public void AddElement(IElement element, TextPosition position)
    {
        if (!ReferenceEquals(element, _made))
        {
            Add(1);
        }

        // Not a copy: its attributes were counted as they were read.
        _copied = 0;

        if (_tag.Attributes > 0 && _tag.Position.Equals(position) && _tag.Attributes > _attributes.GetValueOrDefault(element.LocalName))
        {
            _attributes[element.LocalName] = _tag.Attributes;
        }
    }

    /// <summary>Counts an attribute as it is read.</summary>
    /// <param name="token">The tag it is in.</param>
    /// <param name="name">Its name.</param>
    /// <returns>True: every attribute is kept.</returns>
    public bool AddAttribute(ref StructHtmlToken token, ReadOnlyMemory<char> name)
    {
        _tag = (token.Position, _tag.Position.Equals(token.Position) ? _tag.Attributes + 1 : 1);
        Add(1);
        return true;
    }

    private static IElementFactory<Document, TElement> FactoryOf<TElement>()
        where TElement : Element =>
        Configuration.Default.Services.OfType<IElementFactory<Document, TElement>>().Single();

    private TElement Make<TElement>(IElementFactory<Document, TElement> factory, Document document, string localName, string? prefix, NodeFlags flags)
        where TElement : Element
    {
        Document = document;
        Add(1 + _copied);
        _copied = _attributes.GetValueOrDefault(localName);
        var element = factory.Create(document, localName, prefix, flags);
        _made = element;
        return element;
    }

    private void Add(int nodes)
    {
        _count += nodes;

        if (_count > limit)
        {
            throw new SpentException();
        }
    }

    /// <summary>Stops the parser, which has no other way to be: what it made so far is the document.</summary>
    public sealed class SpentException : Exception;
}
