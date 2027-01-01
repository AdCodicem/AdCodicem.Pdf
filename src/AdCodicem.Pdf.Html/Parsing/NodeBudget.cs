using System.Runtime.InteropServices;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Html.Parser.Tokens;
using AngleSharp.Html.Parser.Tokens.Struct;
using AngleSharp.Mathml.Dom;
using AngleSharp.Svg.Dom;
using AngleSharp.Text;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Counts the elements and the attributes the parser makes, and the comments, and stops it past the most allowed; those it makes do nothing of their own.</summary>
/// <remarks>
/// The length of a document does not bound them: after a <c>&lt;b&gt;</c> that is not closed, each paragraph starts with a copy of it, and so for hundreds of
/// them (HTML Standard, 13.2.4.3, The list of active formatting elements). The parser makes most elements through the factories of its context, which this is, copies
/// among them, and says which it makes of a tag, those the factories do not see among them: each is counted once. It does neither for a fragment, where the
/// factories are its own and an <c>svg</c> is told by nothing: so a section is read as a document (<see cref="DocumentReader"/>). Where the parser starts again, at a
/// <c>meta</c> that names another encoding, what it read before counts still.
/// </remarks>
/// <param name="limit">The most elements and attributes of a part of the document, and the most comments.</param>
internal sealed class NodeBudget(int limit)
    : IElementFactory<Document, HtmlElement>, IElementFactory<Document, SvgElement>, IElementFactory<Document, MathElement>
{
    private static readonly IElementFactory<Document, SvgElement> Svg = FactoryOf<SvgElement>();
    private static readonly IElementFactory<Document, MathElement> Math = FactoryOf<MathElement>();

    private readonly PlainElementFactory _html = new();

    /// <summary>The most attributes an HTML element of each name was written with: what a copy of one may have, which the factory is not told. None is made of another element.</summary>
    private readonly Dictionary<string, int> _attributes = new(StringComparer.Ordinal);

    /// <summary>The characters of the shortest comment, <c>&lt;!&gt;</c> or <c>&lt;?&gt;</c>; only the last of a document may lack its end.</summary>
    private const int ShortestComment = 3;

    private long _count;
    private long _comments;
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

    /// <summary>Ends a part of the document, and lets go of it.</summary>
    public void Reset()
    {
        (_count, _comments, _made, _copied, _tag, Document) = (0, 0, null, 0, default, null);
        _attributes.Clear();
        _html.Clear();
    }

    /// <inheritdoc/>
    HtmlElement IElementFactory<Document, HtmlElement>.Create(Document document, string localName, string? prefix, NodeFlags flags) =>
        Make(_html, document, localName, prefix, flags);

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
        // The last the factory made is no copy if it is this one, whose attributes were counted as they were read.
        if (!ReferenceEquals(element, _made))
        {
            Add(1 + _copied);
        }

        _copied = 0;

        if (element is HtmlElement && _tag.Position.Equals(position) && _tag.Attributes > _attributes.GetValueOrDefault(element.LocalName))
        {
            _attributes[element.LocalName] = _tag.Attributes;
        }
    }

    /// <summary>Gives whether a document may have more comments than allowed: one that is shorter has no need of <see cref="AddToken"/>.</summary>
    /// <param name="length">The length of the document.</param>
    public bool MayHaveTooManyComments(long length) => length > (long)limit * ShortestComment;

    /// <summary>
    /// Counts a comment, which the parser makes a node of, and another of the text after it. They are apart from the elements, so that whether they are counted
    /// changes nothing for a document with few of them.
    /// </summary>
    /// <param name="token">What was read.</param>
    /// <param name="range">Where it is.</param>
    public void AddToken(HtmlToken token, TextRange range)
    {
        if (token.Type == HtmlTokenType.Comment && ++_comments > limit)
        {
            throw new SpentException();
        }
    }

    /// <summary>Counts an attribute as it is read.</summary>
    /// <param name="token">The tag it is in.</param>
    /// <param name="name">Its name.</param>
    /// <returns>
    /// Whether it is kept: all are but the address of a <c>frame</c>, which the parser makes without this, and resolves. The engine draws none, and reports no script
    /// in it.
    /// </returns>
    public bool AddAttribute(ref StructHtmlToken token, ReadOnlyMemory<char> name)
    {
        _tag = (token.Position, _tag.Position.Equals(token.Position) ? _tag.Attributes + 1 : 1);
        Add(1);
        return !(name.Span.SequenceEqual("src") && token.Name.Memory.Span.SequenceEqual(TagNames.Frame));
    }

    private static IElementFactory<Document, TElement> FactoryOf<TElement>()
        where TElement : Element =>
        Configuration.Default.Services.OfType<IElementFactory<Document, TElement>>().Single();

    private TElement Make<TElement>(IElementFactory<Document, TElement> factory, Document document, string localName, string? prefix, NodeFlags flags)
        where TElement : Element
    {
        // The first is the document's own: what a template holds is of another.
        Document ??= document;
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

    /// <summary>
    /// Makes HTML elements that do nothing of their own, but for those the parser asks for by their type. AngleSharp's have their addresses resolved as they are
    /// made, frames open the document they hold, and a choice looks through all of its options at each one more: what each costs grows with the document, or with the
    /// square of an attribute, and none of it is the engine's. The name, the flags and the attributes are the same; a <c>selectedcontent</c> is left empty, where
    /// AngleSharp's <c>select</c> copies the option selected into it.
    /// </summary>
    private sealed class PlainElementFactory : IElementFactory<Document, HtmlElement>
    {
        private static readonly IElementFactory<Document, HtmlElement> Typed = FactoryOf<HtmlElement>();

        /// <summary>What the parser knows of each name met in the part, which it reads off an element AngleSharp makes.</summary>
        private readonly Dictionary<string, NodeFlags> _flags = new(StringComparer.Ordinal);

        /// <summary>Forgets the names met, which are as many and as long as a document has them.</summary>
        public void Clear() => _flags.Clear();

        public HtmlElement Create(Document document, string localName, string? prefix, NodeFlags flags)
        {
            if (localName is "html" or "head" or "body" or "table")
            {
                return Typed.Create(document, localName, prefix, flags);
            }

            ref var known = ref CollectionsMarshal.GetValueRefOrAddDefault(_flags, localName, out var isKnown);

            if (!isKnown)
            {
                known = Typed.Create(document, localName, prefix, flags).Flags;
            }

            return new HtmlElement(document, localName, prefix, known | flags);
        }
    }

    /// <summary>Stops the parser, which has no other way to be: what it made so far is the document.</summary>
    public sealed class SpentException : Exception;
}
