using AdCodicem.Pdf.IO;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The elements of a document in document order, in one array, each with its parent and its siblings: what selectors are matched
/// against. The document itself finds an element's sibling by going through its parent's children, so that a table of a thousand rows
/// would cost a million steps.
/// </summary>
/// <remarks>It is read once the document is whole: a change of the document after that is not seen.</remarks>
internal sealed class ElementTree
{
    /// <summary>The namespace of HTML.</summary>
    internal const string HtmlNamespace = "http://www.w3.org/1999/xhtml";

    /// <summary>The namespace of SVG.</summary>
    internal const string SvgNamespace = "http://www.w3.org/2000/svg";

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The language of an element neither it nor one around it says.</summary>
    private const int Undeclared = -1;

    private CssElement[] _elements = new CssElement[64];
    private int[] _classes = new int[64];
    private int _classCount;
    private int[] _attributes = new int[64];
    private int _attributeCount;
    private int[]? _typePlaces;
    private int[]? _typeCounts;
    private CssElementStates? _states;
    private CssDirections? _directions;

    private ElementTree(CssNames names, bool isQuirky)
    {
        Names = names;
        IsQuirky = isQuirky;
    }

    /// <summary>Gets the numbers of the names.</summary>
    internal CssNames Names { get; }

    /// <summary>Gets whether the document is in quirks mode, where ids and classes are in any case: their numbers are of their lowercase.</summary>
    internal bool IsQuirky { get; }

    /// <summary>Gets how many elements there are.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the body a part of a document given in sections is in, whose other children are not here; -1 where the document is given whole.</summary>
    internal int SharedBody { get; private set; } = -1;

    /// <summary>Gets whether children of the body are in the parts before this one.</summary>
    internal bool IsFollowing { get; private set; }

    /// <summary>Gives whether an element is that body, or the root it is in.</summary>
    /// <param name="index">The element's index.</param>
    internal bool IsAroundSharedBody(int index) => SharedBody >= 0 && (index == SharedBody || index == 0);

    /// <summary>Says that the body has the children of other parts too.</summary>
    /// <param name="isFollowing">Whether some are before.</param>
    internal void ShareBody(bool isFollowing)
    {
        for (var index = 1; index < Count; index = _elements[index].End)
        {
            if (_elements[index].Source is IHtmlBodyElement)
            {
                (SharedBody, IsFollowing) = (index, isFollowing);
            }
        }
    }

    /// <summary>Gets an element.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The element.</returns>
    internal ref readonly CssElement this[int index] => ref _elements.AsSpan(0, Count)[index];

    /// <summary>Gets the states of the form controls and of the links, found at the first question.</summary>
    internal CssElementStates States => _states ??= new CssElementStates(this);

    /// <summary>Gets the directions of the elements, found at the first question.</summary>
    internal CssDirections Directions => _directions ??= new CssDirections(this);

    /// <summary>Gives the names of the attributes of an element, in their order, whatever namespace they are in.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The numbers of their local names, or the complement of it for one in a namespace.</returns>
    internal ReadOnlySpan<int> AttributesOf(in CssElement element) => _attributes.AsSpan(element.AttributeStart, element.AttributeCount);

    /// <summary>Gives the classes of an element, from the least number to the greatest.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The numbers of their names.</returns>
    internal ReadOnlySpan<int> ClassesOf(in CssElement element) => _classes.AsSpan(element.ClassStart, element.ClassCount);

    /// <summary>Gives the place of an element among those of its parent that have its name, from 1.</summary>
    /// <param name="index">The element's index.</param>
    /// <param name="fromEnd">Whether they are counted from the last.</param>
    /// <returns>The place.</returns>
    internal int TypePlaceOf(int index, bool fromEnd)
    {
        if (_typePlaces is null)
        {
            CountTypes();
        }

        return fromEnd ? _typeCounts![index] - _typePlaces![index] + 1 : _typePlaces![index];
    }

    /// <summary>Reads the elements of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="names">Receives their names.</param>
    /// <returns>The elements.</returns>
    internal static ElementTree Read(IDocument document, CssNames names)
    {
        var tree = new ElementTree(names, document.CompatMode == "BackCompat");

        if (document.DocumentElement is { } root)
        {
            tree.ReadElements(root);
        }

        return tree;
    }

    private void ReadElements(IElement root)
    {
        var defaultLanguage = CssNames.None;
        var walk = new NodeWalk(root);

        // Until all are read, an element's end is its last child.
        while (walk.TryRead(out var node, out var parent))
        {
            if (node is IElement source)
            {
                Add(source, parent);

                // Each that says one sets it again (HTML, 4.2.5.3).
                var declared = DeclaredLanguageOf(Count - 1);
                defaultLanguage = declared == CssNames.None ? defaultLanguage : declared;
            }
            else
            {
                _elements[parent].HasContent |= node is ICharacterData { NodeType: NodeType.Text or NodeType.CharacterData, Length: > 0 };
            }
        }

        for (var i = Count - 1; i >= 0; i--)
        {
            ref var element = ref _elements[i];
            element.End = element.End < 0 ? i + 1 : _elements[element.End].End;

            // Where nothing says a language, the document's own does (HTML, 3.2.6.2): it may be said after the first elements.
            element.Language = element.Language == Undeclared ? defaultLanguage : element.Language;
        }
    }

    private void Add(IElement source, int parent)
    {
        if (Count == _elements.Length)
        {
            Array.Resize(ref _elements, 2 * Count);
        }

        var index = Count++;
        var previous = parent < 0 ? -1 : _elements[parent].End;
        ref var element = ref _elements[index];
        var isHtml = source.NamespaceUri == HtmlNamespace;
        element = new CssElement
        {
            Source = source,
            Parent = parent,
            Previous = previous,
            Next = -1,
            End = -1,
            Place = previous < 0 ? 1 : _elements[previous].Place + 1,
            Name = Names.NumberOf(source.LocalName),
            Namespace = Names.NumberOf(source.NamespaceUri),
            AttributeStart = _attributeCount,
            ClassStart = _classCount,
            Ancestors = parent < 0 ? default : _elements[parent].Marks,
            Language = parent < 0 ? Undeclared : _elements[parent].Language,
            IsHtml = isHtml,
        };

        if (parent >= 0)
        {
            _elements[parent].ChildCount++;
            _elements[parent].HasContent = true;
            _elements[parent].End = index;
        }

        if (previous >= 0)
        {
            _elements[previous].Next = index;
        }

        ReadAttributes(ref element);

        // Once for all it holds: for each of its children, its classes would be read a square of times.
        element.Marks = MarksWith(element);
    }

    /// <summary>Gives the marks an element leaves to what is in it: its own, and those of its ancestors.</summary>
    private CssAncestors MarksWith(in CssElement element)
    {
        var marks = element.Ancestors.With(CssSimpleKind.Type, element.Name);
        marks = element.Id == CssNames.None ? marks : marks.With(CssSimpleKind.Id, element.Id);

        foreach (var name in ClassesOf(element))
        {
            marks = marks.With(CssSimpleKind.Class, name);
        }

        return marks;
    }

    private void ReadAttributes(ref CssElement element)
    {
        var attributes = element.Source.Attributes;
        var hasXmlLanguage = false;

        for (var i = 0; i < attributes.Length; i++)
        {
            var attribute = attributes[i]!;
            var number = Names.NumberOf(attribute.LocalName);
            Add(ref _attributes, ref _attributeCount, string.IsNullOrEmpty(attribute.NamespaceUri) ? number : ~number);

            if (attribute.NamespaceUri == XmlNamespace && attribute.LocalName == "lang")
            {
                hasXmlLanguage = true;
                element.Language = Names.NumberOf(attribute.Value);
            }
            else if (!string.IsNullOrEmpty(attribute.NamespaceUri))
            {
                continue;
            }
            else if (attribute.LocalName == "id")
            {
                element.Id = NumberOf(attribute.Value);
            }
            else if (attribute.LocalName == "class")
            {
                AddClasses(ref element, attribute.Value);
            }
            else if (attribute.LocalName == "lang" && !hasXmlLanguage && (element.IsHtml || element.Source.NamespaceUri == SvgNamespace))
            {
                element.Language = Names.NumberOf(attribute.Value);
            }
        }

        element.AttributeCount = attributes.Length;
    }

    private void AddClasses(ref CssElement element, ReadOnlySpan<char> value)
    {
        foreach (var range in value.SplitAny(" \t\n\r\f"))
        {
            if (!value[range].IsEmpty)
            {
                Add(ref _classes, ref _classCount, NumberOf(value[range]));
            }
        }

        // In order, one is found among many without reading them all.
        element.ClassCount = _classCount - element.ClassStart;
        _classes.AsSpan(element.ClassStart, element.ClassCount).Sort();
    }

    private static void Add(ref int[] numbers, ref int count, int number)
    {
        if (count == numbers.Length)
        {
            Array.Resize(ref numbers, 2 * count);
        }

        numbers[count++] = number;
    }

    private int NumberOf(ReadOnlySpan<char> name) => IsQuirky ? Names.LowercaseNumberOf(name) : Names.NumberOf(name);

    /// <summary>Gives the language <c>&lt;meta http-equiv="content-language"&gt;</c> says, which is one only where it has no comma.</summary>
    private int DeclaredLanguageOf(int index)
    {
        ref readonly var element = ref _elements[index];

        if (!element.IsHtml
            || element.Source.LocalName != "meta"
            || !string.Equals(element.Source.GetAttribute("http-equiv"), "content-language", StringComparison.OrdinalIgnoreCase)
            || element.Source.GetAttribute("content") is not { } content
            || content.Contains(','))
        {
            return CssNames.None;
        }

        var language = content.AsSpan().Trim(" \t\n\r\f");
        var end = language.IndexOfAny(" \t\n\r\f");

        return Names.NumberOf(end < 0 ? language : language[..end]);
    }

    /// <summary>Counts the elements of each name of each parent, all at once: counting them for each element asked would take a square.</summary>
    private void CountTypes()
    {
        _typePlaces = new int[Count];
        _typeCounts = new int[Count];
        var last = new Dictionary<(long Parent, long Type), int>(Count, SeededComparer.Instance);

        for (var i = 0; i < Count; i++)
        {
            var type = TypeIn(_elements[i]);
            last.TryGetValue(type, out var place);
            _typePlaces[i] = place + 1;
            last[type] = place + 1;
        }

        for (var i = 0; i < Count; i++)
        {
            _typeCounts[i] = last[TypeIn(_elements[i])];
        }

        static (long Parent, long Type) TypeIn(in CssElement element) => (element.Parent, ((long)element.Namespace << 32) | (uint)element.Name);
    }
}
