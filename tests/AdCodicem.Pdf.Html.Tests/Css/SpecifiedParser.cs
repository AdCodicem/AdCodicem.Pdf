using System.Text.Json.Nodes;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>
/// The algorithms of CSS Syntax 3, section 5.5, written down step by step as the editor's draft of 2026-12-30 has them, with its marks and its recursion, and
/// over the library's tokens: what the library's parser, which reads each block once and does not recurse, is compared with.
/// </summary>
/// <param name="text">The text.</param>
internal sealed class SpecifiedParser(string text)
{
    private readonly CssTokenList _tokens = CssTokenList.Read(text);
    private int _index;

    private CssTokenKind Next => _index < _tokens.Count ? _tokens[_index].Kind : CssTokenKind.EndOfText;

    /// <summary>5.5.1, consume a stylesheet's contents.</summary>
    internal JsonArray Stylesheet()
    {
        var rules = new JsonArray();

        while (true)
        {
            switch (Next)
            {
                case CssTokenKind.WhiteSpace or CssTokenKind.Cdo or CssTokenKind.Cdc:
                    _index++;
                    break;
                case CssTokenKind.EndOfText:
                    return rules;
                case CssTokenKind.AtKeyword:
                    rules.Add((JsonNode)AtRule(nested: false));
                    break;
                default:
                    if (QualifiedRule(stop: null, nested: false) is { } rule)
                    {
                        rules.Add((JsonNode)rule);
                    }

                    break;
            }
        }
    }

    /// <summary>5.4.5, parse a list of declarations.</summary>
    internal JsonArray Declarations()
    {
        var declarations = new JsonArray();

        while (Next != CssTokenKind.EndOfText)
        {
            PassWhiteSpace();

            if (Next == CssTokenKind.Semicolon)
            {
                _index++;
            }
            else if (Next == CssTokenKind.AtKeyword)
            {
                AtRule(nested: false);
            }
            else if (Declaration(nested: false) is { } declaration)
            {
                declarations.Add((JsonNode)declaration);
            }
        }

        return declarations;
    }

    /// <summary>5.5.2, consume an at-rule.</summary>
    private JsonArray AtRule(bool nested)
    {
        var name = _tokens.ValueOf(_tokens[_index++]);
        var prelude = new JsonArray();

        while (true)
        {
            switch (Next)
            {
                case CssTokenKind.Semicolon or CssTokenKind.EndOfText:
                    _index++;
                    return ["at-rule", name, prelude, null];
                case CssTokenKind.CloseBrace when nested:
                    return ["at-rule", name, prelude, null];
                case CssTokenKind.OpenBrace:
                    return ["at-rule", name, prelude, Block()];
                default:
                    prelude.Add(ComponentValue());
                    break;
            }
        }
    }

    /// <summary>5.5.3, consume a qualified rule.</summary>
    private JsonArray? QualifiedRule(CssTokenKind? stop, bool nested)
    {
        var prelude = new JsonArray();

        while (true)
        {
            if (Next == CssTokenKind.EndOfText || Next == stop || (Next == CssTokenKind.CloseBrace && nested))
            {
                return null;
            }

            if (Next != CssTokenKind.OpenBrace)
            {
                prelude.Add(ComponentValue());
                continue;
            }

            var values = prelude.Where(value => value!.ToJsonString() != "\" \"").ToArray();

            if (values is [JsonArray first, JsonValue second, ..] && first.Count == 2 && first[0]!.GetValue<string>() == "ident" && first[1]!.GetValue<string>().StartsWith("--", StringComparison.Ordinal) && second.ToJsonString() == "\":\"")
            {
                if (nested)
                {
                    RemnantsOfBadDeclaration(nested: true);
                }
                else
                {
                    Block();
                }

                return null;
            }

            return ["qualified rule", prelude, Block()];
        }
    }

    /// <summary>5.5.4, consume a block.</summary>
    private JsonArray Block()
    {
        _index++;
        var contents = BlockContents();
        _index++;

        return contents;
    }

    /// <summary>5.5.5, consume a block's contents; declarations stay beside the rules, where the specification groups those that follow each other.</summary>
    private JsonArray BlockContents()
    {
        var items = new JsonArray();

        while (true)
        {
            switch (Next)
            {
                case CssTokenKind.WhiteSpace or CssTokenKind.Semicolon:
                    _index++;
                    break;
                case CssTokenKind.EndOfText or CssTokenKind.CloseBrace:
                    return items;
                case CssTokenKind.AtKeyword:
                    items.Add((JsonNode)AtRule(nested: true));
                    break;
                default:
                    var mark = _index;
                    var item = Declaration(nested: true);

                    if (item is null)
                    {
                        _index = mark;
                        item = QualifiedRule(CssTokenKind.Semicolon, nested: true);
                    }

                    if (item is not null)
                    {
                        items.Add((JsonNode)item);
                    }

                    break;
            }
        }
    }

    /// <summary>5.5.6, consume a declaration.</summary>
    private JsonArray? Declaration(bool nested)
    {
        if (Next != CssTokenKind.Ident)
        {
            RemnantsOfBadDeclaration(nested);
            return null;
        }

        var name = _tokens.ValueOf(_tokens[_index++]);
        PassWhiteSpace();

        if (Next != CssTokenKind.Colon)
        {
            RemnantsOfBadDeclaration(nested);
            return null;
        }

        _index++;
        PassWhiteSpace();
        var values = new List<JsonNode>();
        var isBraces = new List<bool>();

        // 5.5.7, consume a list of component values.
        while (Next is not (CssTokenKind.EndOfText or CssTokenKind.Semicolon) && !(Next == CssTokenKind.CloseBrace && nested))
        {
            isBraces.Add(Next == CssTokenKind.OpenBrace);
            values.Add(ComponentValue());
        }

        TrimWhiteSpace();
        var isImportant = false;

        if (values is [_, .., JsonArray last] && last.Count == 2 && last[0]!.GetValue<string>() == "ident" && last[1]!.GetValue<string>().Equals("important", StringComparison.OrdinalIgnoreCase))
        {
            var mark = values.FindLastIndex(values.Count - 2, value => value.ToJsonString() != "\" \"");

            if (mark >= 0 && values[mark].ToJsonString() == "\"!\"")
            {
                values.RemoveRange(mark, values.Count - mark);
                isImportant = true;
                TrimWhiteSpace();
            }
        }

        if (!name.StartsWith("--", StringComparison.Ordinal)
            && isBraces.Take(values.Count).Contains(true)
            && values.Count(value => value.ToJsonString() != "\" \"") > 1)
        {
            return null;
        }

        if (name.Equals("unicode-range", StringComparison.OrdinalIgnoreCase) && values.Count > 0)
        {
            // Its value is read again with a tokenizer that knows the ranges, which other tests hold.
            values.Clear();
        }

        return ["declaration", name, new JsonArray([.. values]), isImportant];

        void TrimWhiteSpace()
        {
            while (values.Count > 0 && values[^1].ToJsonString() == "\" \"")
            {
                values.RemoveAt(values.Count - 1);
            }
        }
    }

    private void RemnantsOfBadDeclaration(bool nested)
    {
        while (true)
        {
            switch (Next)
            {
                case CssTokenKind.EndOfText or CssTokenKind.Semicolon:
                    _index++;
                    return;
                case CssTokenKind.CloseBrace when nested:
                    return;
                default:
                    ComponentValue();
                    break;
            }
        }
    }

    /// <summary>5.5.8 to 5.5.10, consume a component value, a simple block and a function.</summary>
    private JsonNode ComponentValue()
    {
        var ending = Next switch
        {
            CssTokenKind.OpenBrace => CssTokenKind.CloseBrace,
            CssTokenKind.OpenBracket => CssTokenKind.CloseBracket,
            CssTokenKind.OpenParenthesis or CssTokenKind.Function => CssTokenKind.CloseParenthesis,
            _ => CssTokenKind.EndOfText,
        };

        if (ending == CssTokenKind.EndOfText)
        {
            return CssTrees.Value(new CssComponentValues(_tokens, _index, ++_index));
        }

        JsonArray block = Next == CssTokenKind.Function ? ["function", _tokens.ValueOf(_tokens[_index])] : [_tokens.Text.Substring(_tokens[_index].Start, 1)];
        _index++;

        while (Next != CssTokenKind.EndOfText && Next != ending)
        {
            block.Add(ComponentValue());
        }

        _index++;

        return block;
    }

    private void PassWhiteSpace()
    {
        while (Next == CssTokenKind.WhiteSpace)
        {
            _index++;
        }
    }
}
