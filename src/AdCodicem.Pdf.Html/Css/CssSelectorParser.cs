using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Parses lists of selectors as Selectors 4 says (sections 3, 5 and 16). A list with one that is none is none, unless it is in
/// <c>:is()</c> or <c>:where()</c>, which drop that one; either is reported. One that browsers read and this engine does not support is
/// reported as well, and matches nothing, so that the rest of its list applies as it does in a browser; but one of what a control
/// holds, which <c>:not()</c> would turn into a match, makes that <c>:not()</c> as good as invalid.
/// </summary>
/// <remarks>
/// What is in others is parsed first, so each run of <see cref="CssSelectors"/> is gathered beside before it is added whole. Parsing calls
/// itself for selectors within others, and matching as well, which <see cref="MostNested"/> bounds.
/// </remarks>
internal sealed class CssSelectorParser
{
    /// <summary>
    /// How many lists may be within each other: <c>:not(:is(a))</c> is two. Any more is read by no engine alike and is not written by hand
    /// nor by a tool; matching them one within the other would take the stack.
    /// </summary>
    internal const int MostNested = 32;

    private const string NotSelector = "A selector does not read as one.";
    private const string UndeclaredPrefix = "A selector has a namespace prefix no @namespace declares.";
    private const string UnknownPseudoClass = "A selector has a pseudo-class that is not supported.";
    private const string UnknownPseudoElement = "A selector has a pseudo-element that is not supported.";
    private const string ColumnCombinator = "A selector has the column combinator, which is not supported.";
    private const string TooNested = "A selector has more selectors within each other than are supported.";

    private readonly CssSelectors _selectors;
    private readonly CssNamespaces _namespaces;
    private readonly ICssReport _report;
    private readonly List<CssSimpleSelector> _simples = [];
    private readonly List<CssCompoundSelector> _compounds = [];
    private readonly List<int> _list = [];

    private CssSyntaxTree _tree = null!;
    private string _fault = NotSelector;
    private bool _isUnsupported;
    private int _nested;
    private bool _isInHas;
    private int _negations;

    /// <summary>Whether what does not read is a state in <c>:not()</c> no one knows, which no list within it may drop.</summary>
    private bool _isUnknown;

    /// <summary>Makes a parser for a stylesheet.</summary>
    /// <param name="selectors">Receives the selectors.</param>
    /// <param name="namespaces">The namespaces declared.</param>
    /// <param name="report">Receives what was dropped.</param>
    internal CssSelectorParser(CssSelectors selectors, CssNamespaces namespaces, ICssReport report)
    {
        _selectors = selectors;
        _namespaces = namespaces;
        _report = report;
    }

    private CssNames Names => _selectors.Names;

    /// <summary>Parses the list a style rule starts with.</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="values">The list: a part of the stylesheet's tokens, of which there is one at least.</param>
    /// <param name="list">Receives the indexes of its selectors, or nothing where it is none.</param>
    /// <returns>Whether it is a list of selectors.</returns>
    internal bool TryParse(CssSyntaxTree tree, CssComponentValues values, List<int> list)
    {
        _tree = tree;
        _isUnknown = false;
        list.Clear();
        var start = values.Position;

        if (TryReadList(ref values, CssListKind.Rule, out var read, out _))
        {
            list.AddRange(_selectors.ListAt(read));
            return true;
        }

        Report(start);

        return false;
    }

    /// <summary>Reads a list to the end of the values, and gives the specificity of its most specific.</summary>
    private bool TryReadList(ref CssComponentValues values, CssListKind kind, out (int Start, int Count) list, out CssSpecificity greatest)
    {
        list = default;
        greatest = default;
        var first = _list.Count;

        while (true)
        {
            values.PassWhiteSpace();
            var start = values.Position;

            if (TryReadSelector(ref values, kind, out var index))
            {
                _list.Add(index);
                var specificity = _selectors[index].Specificity;
                greatest = specificity.CompareTo(greatest) > 0 ? specificity : greatest;
            }
            else if (kind != CssListKind.Forgiving || (_isUnknown && _negations > 0))
            {
                _list.RemoveRange(first, _list.Count - first);
                return false;
            }
            else
            {
                _isUnknown = false;

                // An empty place is nothing to tell: a list may be empty.
                while (!values.IsEmpty && values.Kind != CssTokenKind.Comma)
                {
                    values.Pass();
                }

                if (values.Position > start)
                {
                    Report(start);
                }
            }

            if (values.IsEmpty)
            {
                break;
            }

            // What a selector is read to is a comma.
            values.Pass();
        }

        list = _selectors.AddList(CollectionsMarshal.AsSpan(_list)[first..]);
        _list.RemoveRange(first, _list.Count - first);

        return true;
    }

    /// <summary>Reads a selector to a comma or the end.</summary>
    private bool TryReadSelector(ref CssComponentValues values, CssListKind kind, out int index)
    {
        index = -1;
        var firstSimple = _simples.Count;
        var firstCompound = _compounds.Count;
        var isRead = TryReadCompounds(ref values, kind, firstSimple, firstCompound, out var specificity, out var pseudoElement, out var start);

        if (isRead)
        {
            var compounds = CollectionsMarshal.AsSpan(_compounds)[firstCompound..];
            var (line, column) = _tree.PositionOf(_tree.Tokens[start]);
            index = _selectors.Add(new CssSelector
            {
                Start = _selectors.Add(compounds),
                Count = compounds.Length,
                Specificity = specificity,
                PseudoElement = pseudoElement,
                Memory = kind == CssListKind.Relative ? _selectors.AddMemory() : -1,
                Ancestors = AncestorsOf(compounds),
                Position = (_tree.Source, line, column),
            });
        }

        _simples.RemoveRange(firstSimple, _simples.Count - firstSimple);
        _compounds.RemoveRange(firstCompound, _compounds.Count - firstCompound);

        return isRead;
    }

    private bool TryReadCompounds(
        ref CssComponentValues values,
        CssListKind kind,
        int firstSimple,
        int firstCompound,
        out CssSpecificity specificity,
        out CssPseudoElement pseudoElement,
        out int start)
    {
        specificity = default;
        pseudoElement = CssPseudoElement.None;
        values.PassWhiteSpace();
        start = values.Position;
        var combinator = CssCombinator.Descendant;

        if (kind == CssListKind.Relative && TryReadCombinator(ref values, out combinator))
        {
            values.PassWhiteSpace();
        }

        while (true)
        {
            if (!TryReadCompound(ref values, kind, out var hasType, ref specificity, ref pseudoElement))
            {
                return false;
            }

            var hasSpace = values.PassWhiteSpace();
            var isLast = values.IsEmpty || values.Kind == CssTokenKind.Comma;

            // The default namespace is a compound's without a type, but for the one that stands for the element :is() and :not() are on.
            if (!hasType && _namespaces.Default != CssSimpleSelector.AnyNamespace && !(isLast && (kind is CssListKind.Forgiving or CssListKind.Negated)))
            {
                _simples.Add(CssSimpleSelector.InNamespace(_namespaces.Default));
            }

            AddCompound(combinator, firstSimple);

            if (isLast)
            {
                return true;
            }

            if (pseudoElement != CssPseudoElement.None)
            {
                return Invalid();
            }

            if (TryReadCombinator(ref values, out combinator))
            {
                values.PassWhiteSpace();
            }
            else if (IsColumnCombinator(values))
            {
                return Unsupported(ColumnCombinator);
            }
            else if (!hasSpace)
            {
                return Invalid();
            }
        }
    }

    /// <summary>Adds the simple selectors gathered as a compound, those that have selectors after those that cost less.</summary>
    private void AddCompound(CssCombinator combinator, int firstSimple)
    {
        var simples = CollectionsMarshal.AsSpan(_simples)[firstSimple..];
        var start = _selectors.SimpleCount;

        foreach (ref readonly var simple in simples)
        {
            if (!simple.HasSelectors)
            {
                _selectors.Add(simple);
            }
        }

        foreach (ref readonly var simple in simples)
        {
            if (simple.HasSelectors)
            {
                _selectors.Add(simple);
            }
        }

        _compounds.Add(new CssCompoundSelector(combinator, start, simples.Length));
        _simples.RemoveRange(firstSimple, simples.Length);
    }

    /// <summary>Gives the marks of the types, ids and classes the ancestors of the element matched must have.</summary>
    private CssAncestors AncestorsOf(ReadOnlySpan<CssCompoundSelector> compounds)
    {
        var ancestors = default(CssAncestors);

        for (var i = compounds.Length - 1; i > 0; i--)
        {
            // What a sibling of the element is in, the element is in: only the compounds read as siblings are not ancestors.
            if (compounds[i].Combinator is not (CssCombinator.Descendant or CssCombinator.Child))
            {
                continue;
            }

            foreach (ref readonly var simple in _selectors.SimplesOf(compounds[i - 1]))
            {
                // A name with capitals is another one on an element of HTML or in quirks mode: it is left to the walk.
                if (simple.Kind is CssSimpleKind.Type or CssSimpleKind.Id or CssSimpleKind.Class && simple.Name == simple.LowercaseName)
                {
                    ancestors = ancestors.With(simple.Kind, simple.Name);
                }
            }
        }

        return ancestors;
    }

    private static bool TryReadCombinator(ref CssComponentValues values, out CssCombinator combinator)
    {
        (combinator, var isRead) = values.Kind == CssTokenKind.Delim ? values.Current.Delim switch
        {
            '>' => (CssCombinator.Child, true),
            '+' => (CssCombinator.NextSibling, true),
            '~' => (CssCombinator.LaterSibling, true),
            _ => (CssCombinator.Descendant, false),
        }
        : (CssCombinator.Descendant, false);

        if (isRead)
        {
            values.Pass();
        }

        return isRead;
    }

    private static bool IsColumnCombinator(CssComponentValues values)
    {
        if (!IsDelim(values, '|'))
        {
            return false;
        }

        values.Pass();

        return IsDelim(values, '|');
    }

    private static bool IsDelim(in CssComponentValues values, char character) => values.Kind == CssTokenKind.Delim && values.Current.IsDelim(character);

    /// <summary>Reads the simple selectors of one element, which no white space parts.</summary>
    private bool TryReadCompound(
        ref CssComponentValues values,
        CssListKind kind,
        out bool hasType,
        ref CssSpecificity specificity,
        ref CssPseudoElement pseudoElement)
    {
        var start = values.Position;

        if (!TryReadType(ref values, out hasType, ref specificity))
        {
            return false;
        }

        while (true)
        {
            switch (values.Kind)
            {
                case CssTokenKind.Hash when pseudoElement == CssPseudoElement.None:
                    if ((values.Current.Flags & CssTokenFlags.Id) == 0)
                    {
                        return Invalid();
                    }

                    AddNamed(CssSimpleKind.Id, values.Current);
                    specificity += CssSpecificity.Id;
                    values.Pass();
                    break;
                case CssTokenKind.Delim when pseudoElement == CssPseudoElement.None && values.Current.IsDelim('.'):
                    values.Pass();

                    if (values.Kind != CssTokenKind.Ident)
                    {
                        return Invalid();
                    }

                    AddNamed(CssSimpleKind.Class, values.Current);
                    specificity += CssSpecificity.Class;
                    values.Pass();
                    break;
                case CssTokenKind.OpenBracket when pseudoElement == CssPseudoElement.None:
                    if (!TryReadAttribute(values.Inside))
                    {
                        return false;
                    }

                    specificity += CssSpecificity.Class;
                    values.Pass();
                    break;
                case CssTokenKind.Colon:
                    values.Pass();

                    if (!TryReadPseudo(ref values, kind, ref specificity, ref pseudoElement))
                    {
                        return false;
                    }

                    break;
                default:
                    return values.Position > start || Invalid();
            }
        }
    }

    /// <summary>Reads a type or <c>*</c>, and its namespace, where there is one (section 5).</summary>
    private bool TryReadType(ref CssComponentValues values, out bool hasType, ref CssSpecificity specificity)
    {
        hasType = false;
        var first = values;
        var hasName = values.Kind == CssTokenKind.Ident || IsDelim(values, '*');

        if (hasName)
        {
            values.Pass();
        }

        var space = _namespaces.Default;

        if (IsDelim(values, '|') && !IsColumnCombinator(values))
        {
            values.Pass();

            // Nothing before the bar is no namespace, and a star any.
            if (!hasName)
            {
                space = CssNames.None;
            }
            else if (first.Kind != CssTokenKind.Ident)
            {
                space = CssSimpleSelector.AnyNamespace;
            }
            else if (!_namespaces.TryFind(_tree.Tokens.ValueOf(first.Current), out space))
            {
                return Invalid(UndeclaredPrefix);
            }

            first = values;
            hasName = values.Kind == CssTokenKind.Ident || IsDelim(values, '*');

            if (!hasName)
            {
                return Invalid();
            }

            values.Pass();
        }

        if (!hasName)
        {
            return true;
        }

        hasType = true;

        if (first.Kind == CssTokenKind.Ident)
        {
            AddNamed(CssSimpleKind.Type, first.Current);
            specificity += CssSpecificity.Type;
        }

        if (space != CssSimpleSelector.AnyNamespace)
        {
            _simples.Add(CssSimpleSelector.InNamespace(space));
        }

        return true;
    }

    private void AddNamed(CssSimpleKind kind, in CssToken token)
    {
        var name = _tree.Tokens.ValueOf(token);
        _simples.Add(CssSimpleSelector.Named(kind, Names.NumberOf(name), Names.LowercaseNumberOf(name)));
    }

    /// <summary>Reads what is between the brackets of an attribute selector (section 6).</summary>
    private bool TryReadAttribute(CssComponentValues values)
    {
        values.PassWhiteSpace();
        var space = CssNames.None;
        var first = values;
        var hasPrefix = values.Kind == CssTokenKind.Ident || IsDelim(values, '*');

        if (hasPrefix)
        {
            values.Pass();
        }

        // A bar before an equals sign is an operator's.
        if (IsDelim(values, '|') && !StartsDashMatch(values))
        {
            values.Pass();

            if (hasPrefix && first.Kind != CssTokenKind.Ident)
            {
                space = CssSimpleSelector.AnyNamespace;
            }
            else if (hasPrefix && !_namespaces.TryFind(_tree.Tokens.ValueOf(first.Current), out space))
            {
                return Invalid(UndeclaredPrefix);
            }

            first = values;
            values.Pass();
        }

        if (first.Kind != CssTokenKind.Ident)
        {
            return Invalid();
        }

        var written = _tree.Tokens.ValueOf(first.Current);
        var name = Names.NumberOf(written);
        var lowercaseName = Names.LowercaseNumberOf(written);
        values.PassWhiteSpace();

        if (values.IsEmpty)
        {
            _simples.Add(CssSimpleSelector.Attribute(space, name, lowercaseName, CssAttributeOperator.Exists, 0, CssAttributeCase.Sensitive));
            return true;
        }

        if (!TryReadOperator(ref values, out var operation))
        {
            return Invalid();
        }

        values.PassWhiteSpace();

        if (values.Kind is not (CssTokenKind.Ident or CssTokenKind.String))
        {
            return Invalid();
        }

        var value = _tree.Tokens.ValueOf(values.Current);
        values.Pass();
        values.PassWhiteSpace();
        var letterCase = space == CssNames.None && IsInsensitiveInHtml(Names[lowercaseName]) ? CssAttributeCase.InsensitiveInHtml : CssAttributeCase.Sensitive;

        if (!values.IsEmpty)
        {
            if (values.Kind != CssTokenKind.Ident)
            {
                return Invalid();
            }

            if (_tree.Tokens.ValueIsKeyword(values.Current, "i"))
            {
                letterCase = CssAttributeCase.Insensitive;
            }
            else if (_tree.Tokens.ValueIsKeyword(values.Current, "s"))
            {
                letterCase = CssAttributeCase.Sensitive;
            }
            else
            {
                return Invalid();
            }

            values.Pass();
            values.PassWhiteSpace();
        }

        // No text has an empty one in it, and no word of a list is empty nor has white space (section 6).
        var isNever = value.Length == 0
            ? operation is not (CssAttributeOperator.Equals or CssAttributeOperator.DashMatch)
            : operation == CssAttributeOperator.Includes && value.AsSpan().ContainsAny(" \t\n\r\f");
        _simples.Add(isNever
            ? CssSimpleSelector.Never
            : CssSimpleSelector.Attribute(space, name, lowercaseName, operation, _selectors.AddValue(value), letterCase));

        return values.IsEmpty || Invalid();
    }

    private static bool StartsDashMatch(CssComponentValues values)
    {
        values.Pass();

        return IsDelim(values, '=');
    }

    private static bool TryReadOperator(ref CssComponentValues values, out CssAttributeOperator operation)
    {
        operation = CssAttributeOperator.Equals;

        if (values.Kind != CssTokenKind.Delim)
        {
            return false;
        }

        if (!values.Current.IsDelim('='))
        {
            operation = values.Current.Delim switch
            {
                '~' => CssAttributeOperator.Includes,
                '|' => CssAttributeOperator.DashMatch,
                '^' => CssAttributeOperator.Prefix,
                '$' => CssAttributeOperator.Suffix,
                '*' => CssAttributeOperator.Substring,
                _ => CssAttributeOperator.Exists,
            };
            values.Pass();
        }

        var isRead = operation != CssAttributeOperator.Exists && IsDelim(values, '=');

        if (isRead)
        {
            values.Pass();
        }

        return isRead;
    }

    /// <summary>Gives whether HTML compares the value of an attribute of its elements in any case (4.16.2).</summary>
    private static bool IsInsensitiveInHtml(string name) => name is "accept" or "accept-charset" or "align" or "alink" or "axis" or "bgcolor"
        or "charset" or "checked" or "clear" or "codetype" or "color" or "compact" or "declare" or "defer" or "dir" or "direction"
        or "disabled" or "enctype" or "face" or "frame" or "hreflang" or "http-equiv" or "lang" or "language" or "link" or "media"
        or "method" or "multiple" or "nohref" or "noresize" or "noshade" or "nowrap" or "readonly" or "rel" or "rev" or "rules" or "scope"
        or "scrolling" or "selected" or "shape" or "target" or "text" or "type" or "valign" or "valuetype" or "vlink";

    /// <summary>Reads a pseudo-class or a pseudo-element past its first colon.</summary>
    private bool TryReadPseudo(ref CssComponentValues values, CssListKind kind, ref CssSpecificity specificity, ref CssPseudoElement pseudoElement)
    {
        var isElement = values.Kind == CssTokenKind.Colon;

        if (isElement)
        {
            values.Pass();
        }

        if (values.Kind is not (CssTokenKind.Ident or CssTokenKind.Function))
        {
            return Invalid();
        }

        // No name there is has more characters, and a longer one is none.
        Span<char> buffer = stackalloc char[32];
        var name = NameOf(values.Current, buffer);
        var isFunction = values.Kind == CssTokenKind.Function;
        var arguments = isFunction ? values.Inside : default;
        var position = values.Position;
        values.Pass();

        if (isElement || (!isFunction && name is "before" or "after" or "first-line" or "first-letter"))
        {
            specificity += CssSpecificity.Type;

            // What one matches is no element: none is in a list but a rule's.
            return (kind == CssListKind.Rule && HasArguments(isFunction, arguments))
                ? TryAddPseudoElement(name, isFunction, position, ref pseudoElement)
                : Invalid();
        }

        if (pseudoElement != CssPseudoElement.None)
        {
            // A part of an element is in no state but those of who reads it, which are never; one that is never is in any, as ::-webkit-scrollbar:vertical.
            return (!isFunction && (pseudoElement == CssPseudoElement.Never || IsAction(name))) ? AddClass(CssSimpleSelector.Never, ref specificity) : Unsupported(UnknownPseudoClass);
        }

        if (name is not ("is" or "where") && !HasArguments(isFunction, arguments))
        {
            return Invalid();
        }

        if (isFunction ? name is "host" or "host-context" or "state" : name is "host")
        {
            // No document has a shadow tree nor a custom state.
            SayUnsupported(UnknownPseudoClass, position);
            return AddClass(CssSimpleSelector.Never, ref specificity);
        }

        if (!isFunction && IsUnknown(name))
        {
            if (_negations > 0)
            {
                _isUnknown = true;
                return Unsupported(UnknownPseudoClass);
            }

            SayUnsupported(UnknownPseudoClass, position);
            return AddClass(CssSimpleSelector.Never, ref specificity);
        }

        return isFunction
            ? TryReadFunction(name, arguments, ref specificity)
            : TryAddPseudoClass(name, ref specificity);
    }

    /// <summary>Gives whether a function has something in it, as all do.</summary>
    private static bool HasArguments(bool isFunction, CssComponentValues arguments)
    {
        arguments.PassWhiteSpace();

        return !isFunction || !arguments.IsEmpty;
    }

    /// <summary>Says that one is not supported which is read all the same, and matches nothing.</summary>
    private void SayUnsupported(string fault, int position)
    {
        Unsupported(fault);
        Report(position);
    }

    private ReadOnlySpan<char> NameOf(in CssToken token, Span<char> buffer)
    {
        var decoder = _tree.Tokens.Decoder(token);
        var length = 0;

        while (decoder.TryRead(out var character))
        {
            if (length == buffer.Length || !character.IsAscii)
            {
                // A prefixed name is known by its start.
                return buffer[..length] is ['-', ..] ? buffer[..length] : default;
            }

            buffer[length++] = char.ToLowerInvariant((char)character.Value);
        }

        return buffer[..length];
    }

    private bool TryAddPseudoElement(ReadOnlySpan<char> name, bool isFunction, int position, ref CssPseudoElement pseudoElement)
    {
        if (pseudoElement is CssPseudoElement.None or CssPseudoElement.Never)
        {
            if (IsUnsupportedElement(name, isFunction))
            {
                SayUnsupported(UnknownPseudoElement, position);
                return AddNever(out pseudoElement);
            }

            // A name of WebKit's is one every engine reads and matches nothing with (appendix B).
            if (IsNeverElement(name, isFunction) || (!isFunction && name.StartsWith("-webkit-")))
            {
                return AddNever(out pseudoElement);
            }
        }

        if (isFunction)
        {
            return Unsupported(UnknownPseudoElement);
        }

        if (pseudoElement is not (CssPseudoElement.None or CssPseudoElement.Never))
        {
            // A part has one of its own where it is a list item.
            if (name is not "marker" || pseudoElement is not (CssPseudoElement.Before or CssPseudoElement.After))
            {
                return Unsupported(UnknownPseudoElement);
            }

            pseudoElement = pseudoElement == CssPseudoElement.Before ? CssPseudoElement.BeforeMarker : CssPseudoElement.AfterMarker;
            return true;
        }

        pseudoElement = name switch
        {
            "before" => CssPseudoElement.Before,
            "after" => CssPseudoElement.After,
            "marker" => CssPseudoElement.Marker,
            "first-line" => CssPseudoElement.FirstLine,
            "first-letter" => CssPseudoElement.FirstLetter,
            "placeholder" => CssPseudoElement.Placeholder,
            "footnote-call" => CssPseudoElement.FootnoteCall,
            "footnote-marker" => CssPseudoElement.FootnoteMarker,
            _ => CssPseudoElement.None,
        };

        return pseudoElement != CssPseudoElement.None || Unsupported(UnknownPseudoElement);
    }

    private bool AddNever(out CssPseudoElement pseudoElement)
    {
        pseudoElement = CssPseudoElement.Never;
        _simples.Add(CssSimpleSelector.Never);

        return true;
    }

    /// <summary>Gives whether a pseudo-class is of what a reader does, which nobody does in print.</summary>
    private static bool IsNever(ReadOnlySpan<char> name) => IsAction(name) || name is "visited" or "target" or "target-within" or "fullscreen" or "modal"
        or "autofill" or "-webkit-autofill" or "popover-open" or "picture-in-picture" or "user-valid" or "user-invalid" or "active-view-transition" or "-webkit-full-screen";

    /// <summary>Gives whether a pseudo-class is of a user's action, which a part of an element may have as well (section 3.6.3).</summary>
    private static bool IsAction(ReadOnlySpan<char> name) => name is "hover" or "active" or "focus" or "focus-visible" or "focus-within";

    /// <summary>Gives whether a pseudo-element is of a screen alone: what is selected, found, misspelled, or shown over the page.</summary>
    private static bool IsNeverElement(ReadOnlySpan<char> name, bool isFunction) => isFunction
        ? name is "highlight" or "cue" or "picker" or "scroll-button" || name.StartsWith("view-transition-")
        : name is "selection" or "backdrop" or "target-text" or "search-text" or "spelling-error" or "grammar-error" or "cue" or "view-transition"
            or "checkmark" or "picker-icon" or "scroll-marker" or "scroll-marker-group";

    /// <summary>Gives whether browsers read a state this engine does not know of a control: what it holds.</summary>
    private static bool IsUnknown(ReadOnlySpan<char> name) => name is "valid" or "invalid" or "in-range" or "out-of-range";

    /// <summary>Gives whether browsers read a pseudo-element this engine does not support: of a shadow tree, or of a control.</summary>
    private static bool IsUnsupportedElement(ReadOnlySpan<char> name, bool isFunction) => isFunction
        ? name is "part" or "slotted"
        : name is "file-selector-button" or "details-content";

    private bool AddClass(CssSimpleSelector simple, ref CssSpecificity specificity)
    {
        _simples.Add(simple);
        specificity += CssSpecificity.Class;

        return true;
    }

    private bool TryAddPseudoClass(ReadOnlySpan<char> name, ref CssSpecificity specificity)
    {
        var first = new CssNth(0, 1);

        switch (name)
        {
            // Nothing is scoped: what a selector is from is the document's element.
            case "root" or "scope":
                return AddClass(CssSimpleSelector.Of(CssSimpleKind.Root), ref specificity);
            case "empty":
                return AddClass(CssSimpleSelector.Of(CssSimpleKind.Empty), ref specificity);
            case "first-child":
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthChild, first), ref specificity);
            case "last-child":
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthLastChild, first), ref specificity);
            case "first-of-type":
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthOfType, first), ref specificity);
            case "last-of-type":
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthLastOfType, first), ref specificity);
            case "only-child":
                _simples.Add(CssSimpleSelector.At(CssSimpleKind.NthChild, first));
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthLastChild, first), ref specificity);
            case "only-of-type":
                _simples.Add(CssSimpleSelector.At(CssSimpleKind.NthOfType, first));
                return AddClass(CssSimpleSelector.At(CssSimpleKind.NthLastOfType, first), ref specificity);
            default:
                break;
        }

        if (IsNever(name))
        {
            return AddClass(CssSimpleSelector.Never, ref specificity);
        }

        var state = name switch
        {
            "link" or "any-link" => CssElementState.Link,
            "checked" => CssElementState.Checked,
            "disabled" => CssElementState.Disabled,
            "enabled" => CssElementState.Enabled,
            "required" => CssElementState.Required,
            "optional" => CssElementState.Optional,
            "read-write" => CssElementState.ReadWrite,
            "read-only" => CssElementState.ReadOnly,
            "placeholder-shown" => CssElementState.PlaceholderShown,
            "default" => CssElementState.Default,
            "indeterminate" => CssElementState.Indeterminate,
            "defined" => CssElementState.Defined,
            "open" => CssElementState.Open,
            _ => CssElementState.None,
        };

        return state == CssElementState.None ? Unsupported(UnknownPseudoClass) : AddClass(CssSimpleSelector.InState(state), ref specificity);
    }

    private bool TryReadFunction(ReadOnlySpan<char> name, CssComponentValues arguments, ref CssSpecificity specificity)
    {
        switch (name)
        {
            case "is" or "where":
                if (!TryReadNested(ref arguments, CssListKind.Forgiving, out var any, out var greatest))
                {
                    return false;
                }

                _simples.Add(CssSimpleSelector.With(CssSimpleKind.Is, any));
                specificity += name is "is" ? greatest : default;
                return true;
            case "not":
                _negations++;
                var isNegated = TryReadNested(ref arguments, CssListKind.Negated, out var none, out greatest);
                _negations--;

                if (!isNegated)
                {
                    return false;
                }

                _simples.Add(CssSimpleSelector.With(CssSimpleKind.Not, none));
                specificity += greatest;
                return true;
            case "has":
                // One within another is invalid: what each would be asked of grows with every one (section 4.5).
                if (_isInHas)
                {
                    return Invalid();
                }

                _isInHas = true;
                var isRead = TryReadNested(ref arguments, CssListKind.Relative, out var seen, out greatest);
                _isInHas = false;

                if (!isRead)
                {
                    return false;
                }

                _simples.Add(CssSimpleSelector.With(CssSimpleKind.Has, seen));
                specificity += greatest;
                return true;
            case "nth-child":
                return TryReadNth(CssSimpleKind.NthChild, arguments, ref specificity);
            case "nth-last-child":
                return TryReadNth(CssSimpleKind.NthLastChild, arguments, ref specificity);
            case "nth-of-type":
                return TryReadNth(CssSimpleKind.NthOfType, arguments, ref specificity);
            case "nth-last-of-type":
                return TryReadNth(CssSimpleKind.NthLastOfType, arguments, ref specificity);
            case "lang":
                return TryReadLanguages(arguments, ref specificity);
            case "dir":
                return TryReadDirection(arguments, ref specificity);
            default:
                return Unsupported(UnknownPseudoClass);
        }
    }

    private bool TryReadNested(ref CssComponentValues values, CssListKind kind, out (int Start, int Count) list, out CssSpecificity greatest)
    {
        if (_nested == MostNested)
        {
            (list, greatest) = (default, default);
            return Unsupported(TooNested);
        }

        _nested++;
        var isRead = TryReadList(ref values, kind, out list, out greatest);
        _nested--;

        return isRead;
    }

    /// <summary>Reads the places of <c>:nth-child()</c> and its like, and for the first two the selectors they are among (section 13.3).</summary>
    private bool TryReadNth(CssSimpleKind kind, CssComponentValues values, ref CssSpecificity specificity)
    {
        if (!CssNth.TryRead(ref values, out var nth))
        {
            return Invalid();
        }

        values.PassWhiteSpace();

        if (values.IsEmpty)
        {
            return AddClass(CssSimpleSelector.At(kind, nth), ref specificity);
        }

        if (kind is not (CssSimpleKind.NthChild or CssSimpleKind.NthLastChild)
            || values.Kind != CssTokenKind.Ident
            || !_tree.Tokens.ValueIsKeyword(values.Current, "of"))
        {
            return Invalid();
        }

        values.Pass();

        if (!TryReadNested(ref values, CssListKind.Real, out var list, out var greatest))
        {
            return false;
        }

        specificity += greatest;

        return AddClass(CssSimpleSelector.AtAmong(kind, nth, list, _selectors.AddMemory()), ref specificity);
    }

    /// <summary>Reads the ranges of <c>:lang()</c> (section 7.2).</summary>
    private bool TryReadLanguages(CssComponentValues values, ref CssSpecificity specificity)
    {
        var first = _list.Count;

        while (true)
        {
            values.PassWhiteSpace();

            if (values.Kind is not (CssTokenKind.Ident or CssTokenKind.String))
            {
                break;
            }

            _list.Add(_selectors.AddValue(_tree.Tokens.ValueOf(values.Current)));
            values.Pass();
            values.PassWhiteSpace();

            if (values.IsEmpty)
            {
                var list = _selectors.AddList(CollectionsMarshal.AsSpan(_list)[first..]);
                _list.RemoveRange(first, _list.Count - first);

                return AddClass(CssSimpleSelector.With(CssSimpleKind.Language, list), ref specificity);
            }

            if (values.Kind != CssTokenKind.Comma)
            {
                break;
            }

            values.Pass();
        }

        _list.RemoveRange(first, _list.Count - first);

        return Invalid();
    }

    /// <summary>Reads the direction of <c>:dir()</c>, where any other name than the two is valid and matches nothing (section 7.1).</summary>
    private bool TryReadDirection(CssComponentValues values, ref CssSpecificity specificity)
    {
        if (!values.TryReadOnly(out var value) || value.Kind != CssTokenKind.Ident)
        {
            return Invalid();
        }

        var isRightToLeft = _tree.Tokens.ValueIsKeyword(value.Current, "rtl");
        var isKnown = isRightToLeft || _tree.Tokens.ValueIsKeyword(value.Current, "ltr");

        return AddClass(isKnown ? CssSimpleSelector.Direction(isRightToLeft) : CssSimpleSelector.Never, ref specificity);
    }

    private bool Invalid(string fault = NotSelector)
    {
        _fault = fault;
        _isUnsupported = false;

        return false;
    }

    private bool Unsupported(string fault)
    {
        _fault = fault;
        _isUnsupported = true;

        return false;
    }

    private void Report(int token)
    {
        var (line, column) = _tree.PositionOf(_tree.Tokens[token]);

        if (_isUnsupported)
        {
            _report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssSelectorUnsupported, _fault, _tree.Source, line, column);
        }
        else
        {
            _report.Report(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, _fault, _tree.Source, line, column);
        }
    }
}
