using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Reads the rules of a stylesheet that apply to printed pages, flat and in order, into a <see cref="CssRuleSet"/>: groups whose condition holds are opened
/// (<c>@media</c>, <c>@supports</c>, <c>@layer</c>), nested rules taken out of the one they are in, and it stops at each stylesheet to import, for its caller to
/// read that one first.
/// </summary>
/// <remarks>Rules within rules cost no stack: a stylesheet chooses how deep they are.</remarks>
internal sealed class CssRuleReader
{
    private const string MisplacedImport = "An @import was dropped: it comes after other rules, or in one.";
    private const string UnreadableImport = "An @import was dropped: it names no stylesheet.";
    private const string UnreadableCondition = "An @supports rule was dropped: its condition does not read.";
    private const string UnreadableLayer = "A @layer rule was dropped: it has no name that reads as one.";
    private const string NoBlock = "An at-rule was dropped: it has no block.";
    private const string MisplacedRule = "An at-rule was dropped: a style rule has none of its kind.";
    private const string MisplacedNamespace = "A @namespace was dropped: it comes after other rules than @import, or in one.";
    private const string UnreadableNamespace = "A @namespace was dropped: it names no namespace.";
    private const string LoneDeclaration = "A declaration was dropped: no style rule is around it.";
    private const string Unsupported = "An at-rule was left out with what it has: this version does not apply it.";

    private readonly CssSyntaxTree _tree;
    private readonly CssConditions _conditions;
    private readonly CssLayer _layer;
    private readonly CssRuleSet _rules;
    private readonly ICssReport _report;
    private readonly Stack<Block> _outer = [];
    private readonly CssNamespaces _namespaces = new();
    private readonly CssNames _names = new();
    private readonly CssSupports _supports;

    /// <summary>The next rule of the stylesheet that is in no other.</summary>
    private int _next;

    private ImportPlace _imports;

    /// <summary>Starts to read a stylesheet.</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="conditions">What answers its conditions.</param>
    /// <param name="layer">The layer it is in.</param>
    /// <param name="rules">Where its rules go.</param>
    /// <param name="report">Receives what is dropped or not applied.</param>
    internal CssRuleReader(CssSyntaxTree tree, CssConditions conditions, CssLayer layer, CssRuleSet rules, ICssReport report)
    {
        (_tree, _conditions, _layer, _rules, _report) = (tree, conditions, layer, rules, report);
        _supports = new CssSupports(conditions.Support, _namespaces);
    }

    /// <summary>
    /// What may still come: an <c>@import</c> is before every other rule, a <c>@layer</c> with no block aside where no import is before it (Cascade 5, section 2), and
    /// a <c>@namespace</c> before every other rule but these (CSS Namespaces 3, section 3). A rule that does not read is none of them.
    /// </summary>
    private enum ImportPlace
    {
        Open,
        AfterImport,
        AfterNamespace,
        Closed,
    }

    private enum AtRule
    {
        Unknown,
        Unsupported,
        Foreign,
        Media,
        Supports,
        Layer,
        Import,
        Charset,
        Namespace,
        Descriptor,
        WithoutEffect,
    }

    /// <summary>Gets the stylesheet.</summary>
    internal CssSyntaxTree Tree => _tree;

    /// <summary>Reads on, to the next stylesheet to import or to the end.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>What to import before reading on; null at the end.</returns>
    internal CssImport? ReadOn(CancellationToken cancellationToken)
    {
        while (_next < _tree.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var index = _next;
            _next = _tree[index].End;

            if (_tree[index].Kind == CssNodeKind.AtRule && KindOf(_tree[index]) == AtRule.Import)
            {
                if (ReadImport(_tree[index]) is { } import)
                {
                    return import;
                }
            }
            else
            {
                ReadRule(index, cancellationToken);
            }
        }

        return null;
    }

    private CssImport? ReadImport(in CssNode node)
    {
        if (_imports is ImportPlace.AfterNamespace or ImportPlace.Closed)
        {
            return Drop(node, MisplacedImport);
        }

        var values = _tree.ValueOf(node);
        values.PassWhiteSpace();

        if (node.HasBlock || AddressOf(ref values) is not { } address)
        {
            return Drop(node, UnreadableImport);
        }

        _imports = ImportPlace.AfterImport;
        values.PassWhiteSpace();

        // layer(…) with no name that reads is a media query none can answer: nothing is imported.
        string[]? layer = null;

        if (values.Kind == CssTokenKind.Ident && _tree.Tokens.ValueIsKeyword(values.Current, "layer"))
        {
            layer = [];
            values.Pass();
        }
        else if (values.Kind == CssTokenKind.Function && _tree.Tokens.ValueIsKeyword(values.Current, "layer") && NameOfLayer(values.Inside) is { } name)
        {
            layer = name;
            values.Pass();
        }

        values.PassWhiteSpace();

        if (values.Kind == CssTokenKind.Function && _tree.Tokens.ValueIsKeyword(values.Current, "supports"))
        {
            if (!_supports.MatchImport(values.Inside))
            {
                return null;
            }

            values.Pass();
        }

        if (!_conditions.Media.Match(values))
        {
            return null;
        }

        var (line, column) = _tree.PositionOf(node);
        return new CssImport(address, layer is null ? _layer : LayerOf(_layer, layer), line, column);
    }

    /// <summary>Reads the address of a stylesheet or the name of a namespace, a text or <c>url()</c>, and passes over it; null where there is none.</summary>
    private string? AddressOf(ref CssComponentValues values)
    {
        var asked = values;

        if (values.Kind == CssTokenKind.Function && _tree.Tokens.ValueIsKeyword(values.Current, "url"))
        {
            // Modifiers may follow the text (CSS Values 4, section 4.5): none is known.
            asked = values.Inside;
            asked.PassWhiteSpace();
        }

        if (asked.Kind != CssTokenKind.String && !(asked.Kind == CssTokenKind.Url && asked.Position == values.Position))
        {
            return null;
        }

        values.Pass();
        return _tree.Tokens.ValueOf(asked.Current);
    }

    /// <summary>Reads a rule that is in no other, and every rule within it.</summary>
    private void ReadRule(int index, CancellationToken cancellationToken)
    {
        var block = new Block(index, _tree[index].End, null, _layer);

        while (true)
        {
            if (block.Next == block.End)
            {
                if (!_outer.TryPop(out block))
                {
                    return;
                }

                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var node = _tree[block.Next];
            var item = block.Next;
            block = block with { Next = node.End };

            if (node.Kind == CssNodeKind.Declaration)
            {
                while (block.Next < block.End && _tree[block.Next].Kind == CssNodeKind.Declaration)
                {
                    block = block with { Next = _tree[block.Next].End };
                }

                AddDeclarations(block.Selectors, item, block.Next, block.Layer);
            }
            else if (Open(item, node, block) is { } opened)
            {
                _outer.Push(block);
                block = opened;
            }
        }
    }

    private void AddDeclarations(CssRuleSelectors? selectors, int first, int end, CssLayer layer)
    {
        if (selectors is not null)
        {
            _rules.Styles.Add(new CssStyleRule(selectors, first, end, layer));
            return;
        }

        foreach (var index in new CssNodeRange(_tree, first, end))
        {
            Drop(_tree[index], LoneDeclaration);
        }
    }

    /// <summary>Opens the block of a rule, where it applies.</summary>
    private Block? Open(int index, in CssNode node, in Block around)
    {
        if (node.Kind == CssNodeKind.QualifiedRule)
        {
            _imports = ImportPlace.Closed;
            return new Block(index + 1, node.End, new CssRuleSelectors(_tree, index, around.Selectors), around.Layer);
        }

        var kind = KindOf(node);

        if (kind is AtRule.Unsupported or AtRule.Descriptor or AtRule.WithoutEffect || (kind == AtRule.Media && node.HasBlock))
        {
            _imports = ImportPlace.Closed;
        }

        switch (kind)
        {
            case AtRule.Media or AtRule.Supports when !node.HasBlock:
                Drop(node, NoBlock);
                return null;

            case AtRule.Media:
                return _conditions.Media.Match(_tree.ValueOf(node)) ? around with { Next = index + 1, End = node.End } : null;

            case AtRule.Supports:
                var answer = _supports.Read(_tree.ValueOf(node));

                if (answer is null)
                {
                    Drop(node, UnreadableCondition);
                    return null;
                }

                _imports = ImportPlace.Closed;
                return answer == CssTruth.True ? around with { Next = index + 1, End = node.End } : null;

            case AtRule.Layer:
                return OpenLayer(index, node, around);

            case AtRule.Namespace when _imports == ImportPlace.Closed:
                Drop(node, MisplacedNamespace);
                return null;

            case AtRule.Namespace:
                if (!TryDeclareNamespace(node))
                {
                    Drop(node, UnreadableNamespace);
                    return null;
                }

                _imports = ImportPlace.AfterNamespace;
                _rules.Descriptors.Add(new CssDescriptorRule(_tree, index, around.Layer));
                return null;

            case AtRule.Descriptor when around.Selectors is not null:
                Drop(node, MisplacedRule);
                return null;

            case AtRule.Descriptor:
                _rules.Descriptors.Add(new CssDescriptorRule(_tree, index, around.Layer));
                return null;

            case AtRule.Import:
                Drop(node, MisplacedImport);
                return null;

            case AtRule.Unknown or AtRule.Unsupported:
                Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssAtRuleUnsupported, node, Unsupported);
                return null;

            case AtRule.Charset or AtRule.Foreign or AtRule.WithoutEffect:
                return null;

            default:
                throw new InvalidOperationException($"The kind of at-rule {kind} is not read.");
        }
    }

    /// <summary>Declares what a <c>@namespace</c> does, over what declared the same prefix before it (CSS Namespaces 3, section 3).</summary>
    /// <returns>Whether it reads as one.</returns>
    private bool TryDeclareNamespace(in CssNode node)
    {
        var values = _tree.ValueOf(node);
        values.PassWhiteSpace();
        string? prefix = null;

        if (values.Kind == CssTokenKind.Ident)
        {
            prefix = _tree.Tokens.ValueOf(values.Current);
            values.Pass();
            values.PassWhiteSpace();
        }

        if (node.HasBlock || AddressOf(ref values) is not { } name)
        {
            return false;
        }

        values.PassWhiteSpace();

        if (!values.IsEmpty)
        {
            return false;
        }

        var number = _names.NumberOf(name);

        if (prefix is null)
        {
            _namespaces.Default = number;
        }
        else
        {
            _namespaces.Declare(prefix, number);
        }

        return true;
    }

    /// <summary>Opens a <c>@layer</c>, or names the layers of one that has no block (Cascade 5, section 6.4.4).</summary>
    private Block? OpenLayer(int index, in CssNode node, in Block around)
    {
        var values = _tree.ValueOf(node);
        values.PassWhiteSpace();

        if (node.HasBlock)
        {
            if (NameOfLayer(values) is not { } name && !values.IsEmpty)
            {
                Drop(node, UnreadableLayer);
                return null;
            }

            _imports = ImportPlace.Closed;
            return around with { Next = index + 1, End = node.End, Layer = LayerOf(around.Layer, NameOfLayer(values) ?? []) };
        }

        // None is named where one of them does not read.
        var names = new List<string[]>();

        do
        {
            if (NameOfLayer(values.ReadToComma()) is not { } name)
            {
                Drop(node, UnreadableLayer);
                return null;
            }

            names.Add(name);
        }
        while (!values.IsEmpty);

        if (_imports != ImportPlace.Open)
        {
            _imports = ImportPlace.Closed;
        }

        foreach (var name in names)
        {
            LayerOf(around.Layer, name);
        }

        return null;
    }

    /// <summary>Reads the name of a layer: identifiers separated by periods with nothing around them, none a keyword every property has (Cascade 5, section 6.4.2).</summary>
    /// <returns>The identifiers; null where it is no name.</returns>
    private string[]? NameOfLayer(CssComponentValues values)
    {
        var tokens = _tree.Tokens;
        var names = new List<string>();
        values.PassWhiteSpace();

        while (values.Kind == CssTokenKind.Ident)
        {
            var token = values.Current;

            if (tokens.ValueIsKeyword(token, "initial") || tokens.ValueIsKeyword(token, "inherit") || tokens.ValueIsKeyword(token, "unset")
                || tokens.ValueIsKeyword(token, "revert") || tokens.ValueIsKeyword(token, "revert-layer"))
            {
                return null;
            }

            names.Add(tokens.ValueOf(token));
            values.Pass();

            if (values.IsEmpty || !values.Current.IsDelim('.'))
            {
                values.PassWhiteSpace();
                return values.IsEmpty ? [.. names] : null;
            }

            values.Pass();
        }

        return null;
    }

    private CssLayer LayerOf(CssLayer around, string[] names)
    {
        if (names.Length == 0)
        {
            return CssLayers.Anonymous(around);
        }

        foreach (var name in names)
        {
            around = _rules.Layers.Named(around, name);
        }

        return around;
    }

    private AtRule KindOf(in CssNode node)
    {
        var tokens = _tree.Tokens;
        ref readonly var name = ref _tree.NameOf(node);

        return tokens.ValueIsKeyword(name, "media") ? AtRule.Media
            : tokens.ValueIsKeyword(name, "supports") ? AtRule.Supports
            : tokens.ValueIsKeyword(name, "layer") ? AtRule.Layer
            : tokens.ValueIsKeyword(name, "import") ? AtRule.Import
            : tokens.ValueIsKeyword(name, "charset") ? AtRule.Charset
            : tokens.ValueIsKeyword(name, "font-face") || tokens.ValueIsKeyword(name, "page") || tokens.ValueIsKeyword(name, "counter-style")
                || tokens.ValueIsKeyword(name, "property") ? AtRule.Descriptor
            : tokens.ValueIsKeyword(name, "namespace") ? AtRule.Namespace

            // Nothing moves on paper.
            : tokens.ValueIsKeyword(name, "keyframes") || tokens.ValueIsKeyword(name, "-webkit-keyframes") ? AtRule.WithoutEffect
            : tokens.ValueIsKeyword(name, "container") || tokens.ValueIsKeyword(name, "scope") || tokens.ValueIsKeyword(name, "starting-style")
                || tokens.ValueIsKeyword(name, "font-feature-values") || tokens.ValueIsKeyword(name, "font-palette-values") || tokens.ValueIsKeyword(name, "position-try")
                || tokens.ValueIsKeyword(name, "view-transition") ? AtRule.Unsupported

            // Written for one browser: every other leaves it out and loses nothing.
            : tokens.ValueOf(name) is ['-', not '-', ..] ? AtRule.Foreign
            : AtRule.Unknown;
    }

    private CssImport? Drop(in CssNode node, string message)
    {
        Report(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, node, message);
        return null;
    }

    private void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, in CssNode node, string message)
    {
        var (line, column) = _tree.PositionOf(node);
        _report.Report(severity, code, message, _tree.Source, line, column);
    }

    /// <summary>Items side by side being read.</summary>
    /// <param name="Next">The index of the next.</param>
    /// <param name="End">The index past the last.</param>
    /// <param name="Selectors">The selectors of the style rule around them; null in none.</param>
    /// <param name="Layer">The layer they are in.</param>
    private readonly record struct Block(int Next, int End, CssRuleSelectors? Selectors, CssLayer Layer);
}
