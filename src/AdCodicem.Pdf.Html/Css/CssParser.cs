using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Parses a text as CSS Syntax 3 says (section 5, the editor's draft of 2026-12-30), and recovers from its faults exactly as it says: what
/// reads as no rule nor declaration is dropped to where the specification resumes, and reported as <c>css.syntax-error</c>; a block
/// nothing closes ends with the text. It settles nothing else: a property or a selector that means nothing is its reader's to refuse.
/// </summary>
/// <remarks>
/// <para>
/// Blocks in blocks cost no stack: the rule whose block is read keeps the one around it in the place its end will take. The time is the
/// length of the text: the specification reads an item as a declaration, then again as a rule (section 5.5.5), which stops here at the
/// first brace that settles it, so that no token is read more than a few times.
/// </para>
/// <para>
/// The entry points are those of the draft. <em>Parse a list of rules</em> and <em>parse a block's contents</em>, which older ones had,
/// are what every block of a stylesheet goes through.
/// </para>
/// </remarks>
internal sealed class CssParser
{
    private const string UnfinishedRule = "A rule was dropped: no block follows it.";
    private const string CustomPropertyRule = "A rule was dropped: it starts as a custom property does, which belongs in a block.";
    private const string NoName = "A declaration was dropped: it does not start with a name.";
    private const string NoColon = "A declaration was dropped: no colon follows its name.";
    private const string BracesInValue = "A declaration was dropped: its value has braces beside something else.";
    private const string AtRuleInStyle = "An at-rule was dropped: a list of declarations has none.";

    private readonly CssSyntaxTree _tree;
    private readonly CssTokenList _tokens;
    private readonly ICssReport _report;
    private readonly int _end;

    private CssParser(CssSyntaxTree tree, ICssReport report)
    {
        _tree = tree;
        _tokens = tree.Tokens;
        _report = report;
        _end = _tokens.Count;
    }

    /// <summary>Parses a stylesheet (section 5.4.3).</summary>
    /// <param name="text">Its text, which <see cref="CssEncoding"/> decodes from bytes.</param>
    /// <param name="source">What the text was taken from.</param>
    /// <param name="report">Receives what was dropped.</param>
    /// <returns>Its rules.</returns>
    internal static CssSyntaxTree ParseStylesheet(string text, CssSource source, ICssReport report)
    {
        var tree = new CssSyntaxTree(text, source);
        new CssParser(tree, report).ReadStylesheet();

        return tree;
    }

    /// <summary>Parses a list of declarations (section 5.4.5), as the <c>style</c> attribute has: no rule is read there.</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">What the text was taken from.</param>
    /// <param name="report">Receives what was dropped.</param>
    /// <returns>The declarations.</returns>
    internal static CssSyntaxTree ParseDeclarations(string text, CssSource source, ICssReport report)
    {
        var tree = new CssSyntaxTree(text, source);
        new CssParser(tree, report).ReadDeclarations();

        return tree;
    }

    /// <summary>Parses one rule, and nothing beside it (section 5.4.6).</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">What the text was taken from.</param>
    /// <param name="report">Receives what was dropped from its block.</param>
    /// <returns>The rule, its block included, or nothing where the text is anything else.</returns>
    internal static CssSyntaxTree ParseRule(string text, CssSource source, ICssReport report)
    {
        var tree = new CssSyntaxTree(text, source);
        new CssParser(tree, report).ReadRule();

        return tree;
    }

    /// <summary>Parses one declaration, and nothing beside it, a semicolon included (section 5.4.7), as a condition of <c>@supports</c> has.</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">What the text was taken from.</param>
    /// <returns>The declaration, or nothing where the text is anything else.</returns>
    internal static CssSyntaxTree ParseDeclaration(string text, CssSource source)
    {
        var tree = new CssSyntaxTree(text, source);
        var parser = new CssParser(tree, SilentCssReport.Instance);
        var start = parser.PassWhiteSpace(0, parser._end);

        if (parser.ReadDeclaration(start, parser._end, out var declaration, out var end) is null && parser.PassWhiteSpace(end, parser._end) == parser._end)
        {
            tree.Add(declaration);
        }

        return tree;
    }

    /// <summary>Reads the rules of a stylesheet (section 5.5.1), each with its block.</summary>
    private void ReadStylesheet()
    {
        var position = 0;

        while (position < _end)
        {
            position = _tokens[position].Kind switch
            {
                CssTokenKind.WhiteSpace or CssTokenKind.Cdo or CssTokenKind.Cdc => position + 1,
                CssTokenKind.AtKeyword => ReadAtRule(position, _end),
                _ => ReadTopLevelRule(position),
            };
        }
    }

    private void ReadRule()
    {
        var start = PassWhiteSpace(0, _end);

        if (start == _end)
        {
            return;
        }

        // Nothing is added before the whole text is known to be one rule.
        var isAtRule = _tokens[start].Kind == CssTokenKind.AtKeyword;
        var valueEnd = isAtRule ? FindAtRuleEnd(start, _end) : FindBlock(start, _end, stopsAtSemicolon: false);
        var hasBlock = valueEnd < _end && _tokens[valueEnd].Kind == CssTokenKind.OpenBrace;
        var end = valueEnd < _end ? _tokens.After(valueEnd, _end) : _end;

        if ((isAtRule || (hasBlock && !StartsCustomProperty(start))) && PassWhiteSpace(end, _end) == _end)
        {
            _ = isAtRule ? ReadAtRule(start, _end) : ReadTopLevelRule(start);
        }
    }

    private void ReadDeclarations()
    {
        var position = 0;

        while (position < _end)
        {
            var kind = _tokens[position].Kind;

            if (kind is CssTokenKind.WhiteSpace or CssTokenKind.Semicolon)
            {
                position++;
            }
            else if (kind == CssTokenKind.AtKeyword)
            {
                Report(position, AtRuleInStyle);
                var end = FindAtRuleEnd(position, _end);
                position = end < _end ? _tokens.After(end, _end) : _end;
            }
            else if (ReadDeclaration(position, _end, out var declaration, out var end) is { } fault)
            {
                Report(position, fault);
                position = FindSemicolon(position, _end);
            }
            else
            {
                _tree.Add(declaration);
                position = end;
            }
        }
    }

    /// <summary>Reads a rule that is in no block (section 5.5.3).</summary>
    /// <returns>The index of the token after it.</returns>
    private int ReadTopLevelRule(int start)
    {
        var brace = FindBlock(start, _end, stopsAtSemicolon: false);

        if (brace == _end)
        {
            Report(start, UnfinishedRule);
            return _end;
        }

        if (StartsCustomProperty(start))
        {
            Report(start, CustomPropertyRule);
            return _tokens.After(brace, _end);
        }

        return ReadBlocks(_tree.Add(CssNode.QualifiedRule(start, brace, parent: -1)));
    }

    /// <summary>Reads a rule that is in no block and starts with an at sign (section 5.5.2).</summary>
    /// <returns>The index of the token after it.</returns>
    private int ReadAtRule(int start, int end)
    {
        var index = AddAtRule(start, end, parent: -1, out var next);

        return _tree[index].HasBlock ? ReadBlocks(index) : next;
    }

    /// <summary>Adds an at-rule without what its block has.</summary>
    /// <returns>Its index.</returns>
    private int AddAtRule(int start, int end, int parent, out int next)
    {
        var valueEnd = FindAtRuleEnd(start, end);
        var hasBlock = valueEnd < end && _tokens[valueEnd].Kind == CssTokenKind.OpenBrace;
        next = Math.Min(valueEnd + 1, end);

        return _tree.Add(hasBlock ? CssNode.AtRuleWithBlock(start, valueEnd, parent) : CssNode.AtRule(start, valueEnd, _tree.Count + 1));
    }

    /// <summary>
    /// Reads the block of a rule, and every block within it (sections 5.5.4 and 5.5.5). A rule whose block is being read has the index of
    /// the rule around it, or -1, as its <see cref="CssNode.End"/>.
    /// </summary>
    /// <returns>The index of the token after the block.</returns>
    private int ReadBlocks(int rule)
    {
        var position = _tree[rule].ValueEnd + 1;
        var end = BlockEnd(rule);

        while (true)
        {
            if (position >= end)
            {
                var parent = _tree[rule].End;
                _tree.SetEnd(rule, _tree.Count);
                position = Math.Min(end + 1, _end);

                if (parent < 0)
                {
                    return position;
                }

                rule = parent;
                end = BlockEnd(rule);
                continue;
            }

            var kind = _tokens[position].Kind;

            if (kind is CssTokenKind.WhiteSpace or CssTokenKind.Semicolon)
            {
                position++;
                continue;
            }

            var opened = kind == CssTokenKind.AtKeyword
                ? AddAtRule(position, end, rule, out position)
                : ReadItem(ref position, end, rule);

            if (opened >= 0 && _tree[opened].HasBlock)
            {
                rule = opened;
                position = _tree[rule].ValueEnd + 1;
                end = BlockEnd(rule);
            }
        }
    }

    /// <summary>Reads an item of a block that has no at sign: a declaration, or else a rule.</summary>
    /// <returns>The index of what was added, or -1 where it was dropped.</returns>
    private int ReadItem(ref int position, int end, int parent)
    {
        var start = position;

        if (ReadDeclaration(start, end, out var declaration, out position) is not { } fault)
        {
            return _tree.Add(declaration);
        }

        // What starts as a custom property does was read as one: it never comes here.
        var brace = FindBlock(start, end, stopsAtSemicolon: true);

        if (brace < end && _tokens[brace].Kind == CssTokenKind.OpenBrace)
        {
            return _tree.Add(CssNode.QualifiedRule(start, brace, parent));
        }

        Report(start, fault);
        position = brace;

        return -1;
    }

    private int BlockEnd(int rule) => Math.Min(_tokens[_tree[rule].ValueEnd].Match, _end);

    /// <summary>Reads a declaration to its semicolon (section 5.5.6).</summary>
    /// <param name="start">Its first token.</param>
    /// <param name="end">The end of its block.</param>
    /// <param name="declaration">The declaration, as the next item of the tree.</param>
    /// <param name="next">The index of its semicolon, or of the end of its block.</param>
    /// <returns>The fault for which it is none, or null where it is one.</returns>
    private string? ReadDeclaration(int start, int end, out CssNode declaration, out int next)
    {
        declaration = default;
        next = start;

        if (start >= end || _tokens[start].Kind != CssTokenKind.Ident)
        {
            return NoName;
        }

        var colon = PassWhiteSpace(start + 1, end);

        if (colon >= end || _tokens[colon].Kind != CssTokenKind.Colon)
        {
            return NoColon;
        }

        var isCustom = _tokens.IsCustomPropertyName(_tokens[start]);
        var valueStart = PassWhiteSpace(colon + 1, end);
        var (beforeLast, last, values, hasBraces) = (-1, -1, 0, false);
        var position = valueStart;

        for (; position < end && _tokens[position].Kind != CssTokenKind.Semicolon; position = _tokens.After(position, end))
        {
            var kind = _tokens[position].Kind;

            if (kind == CssTokenKind.WhiteSpace)
            {
                continue;
            }

            (beforeLast, last) = (last, position);
            values++;
            hasBraces |= kind == CssTokenKind.OpenBrace;

            // Braces are a value alone: past braces that are not, nothing makes this a declaration, and what follows is another item.
            if (kind == CssTokenKind.OpenBrace && values > 1 && !isCustom)
            {
                return BracesInValue;
            }
        }

        next = position;
        var valueEnd = last < 0 ? valueStart : _tokens.After(last, end);
        var isImportant = beforeLast >= 0 && _tokens[beforeLast].IsDelim('!') && _tokens[last].Kind == CssTokenKind.Ident && _tokens.ValueIsKeyword(_tokens[last], "important");

        if (isImportant)
        {
            values -= 2;
            valueEnd = beforeLast;

            while (valueEnd > valueStart && _tokens[valueEnd - 1].Kind == CssTokenKind.WhiteSpace)
            {
                valueEnd--;
            }
        }

        if (hasBraces && !isCustom && values > 1)
        {
            return BracesInValue;
        }

        if (valueEnd > valueStart && _tokens.ValueIsKeyword(_tokens[start], "unicode-range"))
        {
            valueStart = _tokens.AddUnicodeRanges(_tokens[valueStart].Start, _tokens[valueEnd - 1].End);
            valueEnd = _tokens.Count;
        }

        declaration = CssNode.Declaration(start, valueStart, valueEnd, isImportant, _tree.Count + 1);

        return null;
    }

    /// <summary>Gives whether tokens start as a custom property does: a name of two hyphens and more, and a colon.</summary>
    private bool StartsCustomProperty(int start)
    {
        var colon = PassWhiteSpace(start + 1, _end);

        return _tokens[start].Kind == CssTokenKind.Ident
            && colon < _end
            && _tokens[colon].Kind == CssTokenKind.Colon
            && _tokens.IsCustomPropertyName(_tokens[start]);
    }

    /// <summary>Gives the index of the semicolon or the brace that ends an at-rule's prelude, or the end.</summary>
    private int FindAtRuleEnd(int start, int end) => FindBlock(start, end, stopsAtSemicolon: true);

    /// <summary>Gives the index of the next brace that opens a block, or of a semicolon before it where one ends the item, or the end.</summary>
    private int FindBlock(int start, int end, bool stopsAtSemicolon)
    {
        var position = start;

        while (position < end && _tokens[position].Kind != CssTokenKind.OpenBrace && !(stopsAtSemicolon && _tokens[position].Kind == CssTokenKind.Semicolon))
        {
            position = _tokens.After(position, end);
        }

        return position;
    }

    private int FindSemicolon(int start, int end)
    {
        var position = start;

        while (position < end && _tokens[position].Kind != CssTokenKind.Semicolon)
        {
            position = _tokens.After(position, end);
        }

        return position;
    }

    private int PassWhiteSpace(int start, int end)
    {
        var position = start;

        while (position < end && _tokens[position].Kind == CssTokenKind.WhiteSpace)
        {
            position++;
        }

        return position;
    }

    private void Report(int token, string message)
    {
        var (line, column) = _tree.PositionOf(_tokens[token]);
        _report.Report(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, message, _tree.Source, line, column);
    }
}
