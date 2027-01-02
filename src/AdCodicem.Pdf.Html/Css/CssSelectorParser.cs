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
/// itself for selectors within others, and matching as well: <see cref="PdfRenderLimits.MaxSelectorDepth"/> bounds it, and <see cref="OwnStack"/> has the
/// stack where that is lifted.
/// </remarks>
internal sealed class CssSelectorParser
{
    /// <summary>
    /// How many lists may be within each other where <see cref="PdfRenderLimits.MaxSelectorDepth"/> allows more, which bounds the stack: a browser reads 5,000, and
    /// Chromium crashes at as many as these. A rule nested in another is one more, <c>&amp;</c> being a list.
    /// </summary>
    internal const int MostNested = 10_000;

    private const string NotSelector = "A selector does not read as one.";
    private const string UndeclaredPrefix = "A selector has a namespace prefix no @namespace declares.";
    private const string UnknownPseudoClass = "A selector has a pseudo-class that is not supported.";
    private const string UnknownPseudoElement = "A selector has a pseudo-element that is not supported.";
    private const string ColumnCombinator = "A selector has the column combinator, which is not supported.";
    private const string TooDeep = "A selector has more selectors within each other, those of the rules around it counted, than PdfRenderLimits.MaxSelectorDepth allows: what is deeper is left out, with the selector it is in.";
    private const string TooNested = "A selector has more selectors within each other than are supported.";

    private readonly CssSelectors _selectors;
    private readonly CssNamespaces _namespaces;
    private readonly int _maxDepth;
    private readonly ICssReport _report;
    private readonly List<CssSimpleSelector> _simples = [];
    private readonly List<CssCompoundSelector> _compounds = [];
    private readonly List<int> _list = [];

    private CssSyntaxTree _tree = null!;
    private string _fault = NotSelector;
    private PdfDiagnosticCode _code = PdfDiagnosticCode.CssSyntaxError;
    private int _nested;
    private int _deepest;
    private CssSelectorList? _around;
    private bool _isInHas;

    /// <summary>Whether something was read that is not said and that <c>@supports</c> does not take: an empty place in a list, a name of WebKit's.</summary>
    private bool _isDoubtful;

    /// <summary>How many lists around what is read would match more without a part of theirs: those of <c>:not()</c>, and those an element has a place among.</summary>
    private int _exact;

    /// <summary>Whether what does not read is what such a list cannot be without, a state no one knows or what is too deep: no list within it may drop it.</summary>
    private bool _isUnknown;

    /// <summary>Makes a parser for a stylesheet.</summary>
    /// <param name="selectors">Receives the selectors.</param>
    /// <param name="namespaces">The namespaces declared.</param>
    /// <param name="maxDepth">How many lists may be within each other (<see cref="PdfRenderLimits.MaxSelectorDepth"/>).</param>
    /// <param name="report">Receives what was dropped.</param>
    internal CssSelectorParser(CssSelectors selectors, CssNamespaces namespaces, int maxDepth, ICssReport report)
    {
        _maxDepth = maxDepth;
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
        list.Clear();

        if (!TryParse(tree, values, around: null, out var read))
        {
            return false;
        }

        list.AddRange(_selectors.ListAt(read.Selectors));

        return true;
    }

    /// <summary>Parses the list of a style rule that may be nested in another (CSS Nesting 1, section 3).</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="values">The list: a part of the stylesheet's tokens, of which there is one at least.</param>
    /// <param name="around">The list of the rule around it, which <c>&amp;</c> stands for; null where there is none, and <c>&amp;</c> is the root.</param>
    /// <param name="list">The selectors read.</param>
    /// <returns>Whether it is a list of selectors.</returns>
    internal bool TryParse(CssSyntaxTree tree, CssComponentValues values, CssSelectorList? around, out CssSelectorList list)
    {
        _tree = tree;
        _around = around;
        _deepest = 0;
        _isUnknown = false;
        var start = values.Position;

        var kind = around is null ? CssListKind.Rule : CssListKind.Nested;

        // A list within another is three tokens at least.
        var isRead = _maxDepth > OwnStack.MostShared && values.End - start > 3 * OwnStack.MostShared
            ? TryReadOnOwnStack(values, kind, out var read, out var greatest)
            : TryReadList(ref values, kind, out read, out greatest);

        if (isRead)
        {
            _selectors.Deepen(_deepest);
            list = ListOf(read, greatest);
            return true;
        }

        list = default;

        Report(start);

        return false;
    }

    /// <summary>
    /// Gives whether a selector is supported, every part of it, as <c>@supports</c> asks (CSS Conditional Rules 4, section 2.1): one that reads, with nothing
    /// said of it, dropped by <c>:is()</c> or matching nothing for want of support, no empty place in a list, and no <c>::-webkit-</c> pseudo-element: none is known here.
    /// </summary>
    /// <param name="values">What is between the parentheses of <c>selector()</c>.</param>
    /// <param name="namespaces">The namespaces declared.</param>
    /// <param name="maxDepth">How many lists may be within each other (<see cref="PdfRenderLimits.MaxSelectorDepth"/>).</param>
    /// <returns>Whether it is.</returns>
    internal static bool Supports(CssComponentValues values, CssNamespaces namespaces, int maxDepth)
    {
        if (values.IsEmpty)
        {
            return false;
        }

        // Its own text, in which what it is made of is numbered apart from the selectors that are matched.
        var tokens = values.Tokens;
        using var tree = new CssSyntaxTree(tokens.Text[values.Current.Start..tokens[values.End - 1].End], new CssSource(nameof(Supports)));
        var fault = new AnyFault();
        List<int> list = [];

        var parser = new CssSelectorParser(new CssSelectors(new CssNames()), namespaces, maxDepth, fault);

        return parser.TryParse(tree, new CssComponentValues(tree.Tokens, 0, tree.Tokens.Count), list)
            && list.Count == 1
            && !fault.IsSaid
            && !parser._isDoubtful;
    }

    /// <summary>Gives a list read with what the rules nested in its own ask of it.</summary>
    private CssSelectorList ListOf((int Start, int Count) read, CssSpecificity greatest)
    {
        var first = _list.Count;
        var specificity = default(CssSpecificity);

        foreach (var index in _selectors.ListAt(read))
        {
            ref readonly var selector = ref _selectors[index];

            if (selector.PseudoElement == CssPseudoElement.None)
            {
                _list.Add(index);
                specificity = selector.Specificity.CompareTo(specificity) > 0 ? selector.Specificity : specificity;
            }
        }

        var elements = CollectionsMarshal.AsSpan(_list)[first..];
        var list = elements.Length == read.Count
            ? new CssSelectorList(read, read, greatest, _deepest)
            : new CssSelectorList(read, _selectors.AddList(elements), specificity, _deepest);
        _list.RemoveRange(first, _list.Count - first);

        return list;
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
            else if (kind != CssListKind.Forgiving || (_isUnknown && _exact > 0))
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
                else
                {
                    _isDoubtful = true;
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
            var (ancestors, marks) = MarksOf(compounds);
            index = _selectors.Add(new CssSelector
            {
                Start = _selectors.Add(compounds),
                Count = compounds.Length,
                Specificity = specificity,
                PseudoElement = pseudoElement,
                Memory = kind == CssListKind.Relative ? _selectors.AddMemory() : -1,
                Ancestors = ancestors,
                Marks = marks,
                Key = KeyOf(compounds[^1]),
                Source = _selectors.NumberOf(_tree.Source),
                Line = line,
                Column = column,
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

        var hasCombinator = kind is CssListKind.Relative or CssListKind.Nested && TryReadCombinator(ref values, out combinator);

        if (kind == CssListKind.Nested && (hasCombinator || !HasNesting(values)))
        {
            // It is relative to the rule around it (CSS Nesting 1, section 3.1).
            if (!TryAddAround(ref specificity))
            {
                return false;
            }

            AddCompound(CssCombinator.Descendant, firstSimple);
        }

        if (hasCombinator)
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
        var end = _simples.Count;

        foreach (var hasSelectors in (ReadOnlySpan<bool>)[false, true])
        {
            for (var index = firstSimple; index < end; index++)
            {
                if (_simples[index].HasSelectors == hasSelectors)
                {
                    _simples.Add(_simples[index]);
                }
            }
        }

        _compounds.Add(new CssCompoundSelector(combinator, _selectors.Add(CollectionsMarshal.AsSpan(_simples)[end..]), end - firstSimple));
        _simples.RemoveRange(firstSimple, _simples.Count - firstSimple);
    }

    /// <summary>Gives the marks of the types, ids and classes the ancestors of the element matched must have, and those of what is in that element.</summary>
    private (CssAncestors Ancestors, CssAncestors Marks) MarksOf(ReadOnlySpan<CssCompoundSelector> compounds)
    {
        var ancestors = default(CssAncestors);

        for (var i = 0; i < compounds.Length - 1; i++)
        {
            // What a sibling of the element is in, the element is in: only the compounds read as siblings are not ancestors.
            ancestors |= MarksOf(compounds[i], isIn: compounds[i + 1].Combinator is CssCombinator.Descendant or CssCombinator.Child);
        }

        return (ancestors | MarksOf(compounds[^1], isIn: false), ancestors | MarksOf(compounds[^1], isIn: true));
    }

    /// <summary>Gives the marks around an element a compound matches, or around one in it.</summary>
    private CssAncestors MarksOf(in CssCompoundSelector compound, bool isIn)
    {
        var marks = default(CssAncestors);

        foreach (ref readonly var simple in _selectors.SimplesOf(compound))
        {
            if (simple.Kind == CssSimpleKind.Is && simple.ListCount == 1)
            {
                ref readonly var only = ref _selectors[_selectors.ListOf(simple)[0]];
                marks |= isIn ? only.Marks : only.Ancestors;
            }

            // A name with capitals is another one on an element of HTML or in quirks mode: it is left to the walk.
            else if (isIn && simple.Kind is CssSimpleKind.Type or CssSimpleKind.Id or CssSimpleKind.Class && simple.Name == simple.LowercaseName)
            {
                marks = marks.With(simple.Kind, simple.Name);
            }
        }

        return marks;
    }

    /// <summary>Gives the index of the simple selector with a name that fewest elements have, of those an element a compound matches must match, and -1 for none.</summary>
    private int KeyOf(in CssCompoundSelector compound)
    {
        var (key, rarity) = (-1, 0);
        var simples = _selectors.SimplesOf(compound);

        for (var index = 0; index < simples.Length; index++)
        {
            ref readonly var simple = ref simples[index];
            var (other, otherRarity) = (compound.Start + index, simple.Rarity);

            if (simple.Kind == CssSimpleKind.Is && simple.ListCount == 1)
            {
                ref readonly var only = ref _selectors[_selectors.ListOf(simple)[0]];
                (other, otherRarity) = (only.Key, _selectors.KeyOf(only).Rarity);
            }

            (key, rarity) = otherRarity > rarity ? (other, otherRarity) : (key, rarity);
        }

        return key;
    }

    /// <summary>Gives whether a selector has <c>&amp;</c>, before the comma after it, in a list within it or not.</summary>
    private static bool HasNesting(CssComponentValues values)
    {
        while (!values.IsEmpty && values.Kind != CssTokenKind.Comma)
        {
            var start = values.Position;
            values.Pass();

            for (var index = start; index < values.Position; index++)
            {
                if (values.Tokens[index] is { Kind: CssTokenKind.Delim } token && token.IsDelim('&'))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Adds what <c>&amp;</c> is: the list of the rule around, as <c>:is()</c> would have it, or the root, which then weighs nothing (CSS Nesting 1, section 4).</summary>
    private bool TryAddAround(ref CssSpecificity specificity)
    {
        if (_around is not { } around)
        {
            _simples.Add(CssSimpleSelector.Of(CssSimpleKind.Root));
            return true;
        }

        var depth = _nested + 1 + around.Depth;

        if (IsTooDeep(depth))
        {
            return false;
        }

        _deepest = Math.Max(_deepest, depth);
        _simples.Add(CssSimpleSelector.With(CssSimpleKind.Is, around.Elements));
        specificity += around.Specificity;

        return true;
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
                case CssTokenKind.Delim when pseudoElement == CssPseudoElement.None && values.Current.IsDelim('&'):
                    if (!TryAddAround(ref specificity))
                    {
                        return false;
                    }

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
            return (kind is CssListKind.Rule or CssListKind.Nested && HasArguments(isFunction, arguments))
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
            if (_exact > 0)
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
            var isOfWebKit = !isFunction && name.StartsWith("-webkit-");
            _isDoubtful |= isOfWebKit;

            if (isOfWebKit || IsNeverElement(name, isFunction))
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
                _exact++;
                var isNegated = TryReadNested(ref arguments, CssListKind.Negated, out var none, out greatest);
                _exact--;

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
        if (IsTooDeep(_nested + 1))
        {
            (list, greatest) = (default, default);
            return false;
        }

        _nested++;
        _deepest = Math.Max(_deepest, _nested);
        var isRead = OwnStack.IsNeeded
            ? TryReadOnOwnStack(values, kind, out list, out greatest)
            : TryReadList(ref values, kind, out list, out greatest);
        _nested--;

        return isRead;
    }

    /// <summary>Gives whether a list is deeper than is read, and keeps why: no list around it that would match more without it may drop it alone.</summary>
    private bool IsTooDeep(int depth)
    {
        var most = Math.Min(_maxDepth, MostNested);

        if (depth <= most)
        {
            return false;
        }

        // Nor may a rule nested in this one have what is left of it in a negation.
        _deepest = most;
        _isUnknown = true;
        _ = depth > MostNested ? Unsupported(TooNested) : Fails(PdfDiagnosticCode.LimitSelectorDepth, TooDeep);

        return true;
    }

    private bool TryReadOnOwnStack(CssComponentValues values, CssListKind kind, out (int Start, int Count) list, out CssSpecificity greatest)
    {
        var (start, end) = (values.Position, values.End);
        (var isRead, list, greatest) = OwnStack.Call(() =>
        {
            var inside = new CssComponentValues(_tree.Tokens, start, end);
            var isRead = TryReadList(ref inside, kind, out var list, out var greatest);

            return (isRead, list, greatest);
        });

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

        _exact++;
        var isRead = TryReadNested(ref values, CssListKind.Real, out var list, out var greatest);
        _exact--;

        if (!isRead)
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

    private bool Invalid(string fault = NotSelector) => Fails(PdfDiagnosticCode.CssSyntaxError, fault);

    private bool Unsupported(string fault) => Fails(PdfDiagnosticCode.CssSelectorUnsupported, fault);

    private bool Fails(PdfDiagnosticCode code, string fault)
    {
        (_code, _fault) = (code, fault);

        return false;
    }

    private void Report(int token)
    {
        var (line, column) = _tree.PositionOf(_tree.Tokens[token]);
        var severity = _code == PdfDiagnosticCode.CssSyntaxError ? PdfDiagnosticSeverity.Information : PdfDiagnosticSeverity.Warning;
        _report.Report(severity, _code, _fault, _tree.Source, line, column);
    }

    /// <summary>Keeps whether anything was said.</summary>
    private sealed class AnyFault : ICssReport
    {
        internal bool IsSaid { get; private set; }

        public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column) => IsSaid = true;
    }
}
