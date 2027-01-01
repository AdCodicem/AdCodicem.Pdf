using System.Text.Json.Nodes;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Writes what was parsed in the form css-parsing-tests gives its expectations in (its <c>README.rst</c>, <em>Result representation</em>).</summary>
internal static class CssTrees
{
    /// <summary>Writes items side by side, and <c>["error", "invalid"]</c> where one between them was dropped.</summary>
    internal static JsonArray Items(CssSyntaxTree tree, CssNodeRange items, CssFindings findings)
    {
        var all = new SortedDictionary<(int Line, int Column), JsonNode>();
        var inside = new List<((int, int) From, (int, int) To)>();

        foreach (var index in items)
        {
            var node = tree[index];
            all.Add(tree.PositionOf(node), Item(tree, node));

            if (node.HasBlock)
            {
                var close = tree.Tokens[node.ValueEnd].Match;
                inside.Add((tree.PositionOf(tree.Tokens[node.ValueEnd]), close != CssToken.NothingCloses ? tree.PositionOf(tree.Tokens[close]) : (int.MaxValue, 0)));
            }
        }

        foreach (var finding in findings.All)
        {
            var at = (finding.Line, finding.Column);

            if (!inside.Exists(block => block.From.CompareTo(at) < 0 && at.CompareTo(block.To) < 0))
            {
                all.Add(at, Error("invalid"));
            }
        }

        return [.. all.Values];
    }

    internal static JsonNode Item(CssSyntaxTree tree, in CssNode node)
    {
        var value = Values(tree.ValueOf(node));
        JsonNode? block = node.HasBlock ? Values(new CssComponentValues(tree.Tokens, node.ValueEnd + 1, Math.Min(tree.Tokens[node.ValueEnd].Match, tree.Tokens.Count))) : null;

        return node.Kind switch
        {
            CssNodeKind.AtRule => new JsonArray("at-rule", tree.Tokens.ValueOf(tree.NameOf(node)), value, block),
            CssNodeKind.QualifiedRule => new JsonArray("qualified rule", value, block),
            _ => new JsonArray("declaration", tree.Tokens.ValueOf(tree.NameOf(node)), value, node.IsImportant),
        };
    }

    internal static JsonArray Values(CssComponentValues values)
    {
        var array = new JsonArray();

        for (; !values.IsEmpty; values.Pass())
        {
            array.Add(Value(values));

            if ((values.Current.Flags & CssTokenFlags.Unterminated) != 0)
            {
                array.Add((JsonNode)Error(values.Kind == CssTokenKind.Url ? "eof-in-url" : "eof-in-string"));
            }
        }

        return array;
    }

    internal static JsonNode Value(CssComponentValues values)
    {
        var token = values.Current;
        var tokens = values.Tokens;
        var text = tokens.Text.Substring(token.Start, token.Length);
        var value = tokens.ValueOf(token);

        return token.Kind switch
        {
            CssTokenKind.Ident => new JsonArray("ident", value),
            CssTokenKind.AtKeyword => new JsonArray("at-keyword", value),
            CssTokenKind.Hash => new JsonArray("hash", value, (token.Flags & CssTokenFlags.Id) != 0 ? "id" : "unrestricted"),
            CssTokenKind.String => new JsonArray("string", value),
            CssTokenKind.Url => new JsonArray("url", value),
            CssTokenKind.BadString => Error("bad-string"),
            CssTokenKind.BadUrl => Error("bad-url"),
            CssTokenKind.Delim => JsonValue.Create(token.Delim.ToString()),
            CssTokenKind.Number => new JsonArray("number", text, token.Number, NumberType(token)),
            CssTokenKind.Percentage => new JsonArray("percentage", text[..^1], token.Number, NumberType(token)),
            CssTokenKind.Dimension => new JsonArray("dimension", text[..(token.ValueStart - token.Start)], token.Number, NumberType(token), value),
            CssTokenKind.UnicodeRange => new JsonArray("unicode-range", token.RangeStart, token.RangeEnd),
            CssTokenKind.WhiteSpace => JsonValue.Create(" "),
            CssTokenKind.CloseBrace or CssTokenKind.CloseBracket or CssTokenKind.CloseParenthesis => Error(text),
            CssTokenKind.Function => Block(["function", value], values.Inside),
            CssTokenKind.OpenBrace => Block(["{}"], values.Inside),
            CssTokenKind.OpenBracket => Block(["[]"], values.Inside),
            CssTokenKind.OpenParenthesis => Block(["()"], values.Inside),
            _ => JsonValue.Create(text),
        };
    }

    internal static JsonArray Error(string what) => ["error", what];

    private static string NumberType(in CssToken token) => token.IsInteger ? "integer" : "number";

    private static JsonArray Block(JsonArray start, CssComponentValues inside)
    {
        foreach (var value in Values(inside).ToArray())
        {
            start.Add(value!.DeepClone());
        }

        return start;
    }
}
