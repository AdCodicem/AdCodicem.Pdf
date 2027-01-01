using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Writes what was parsed back as CSS, as CSS Syntax 3 asks (section 9): what is written reads as the same rules and declarations.</summary>
internal static class CssWriter
{
    /// <summary>Writes a tree.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="dropped">How many items were added that are dropped when they are read.</param>
    internal static string Write(CssSyntaxTree tree, out int dropped)
    {
        var builder = new StringBuilder();
        dropped = Write(tree, tree.Roots, isInBlock: false, builder);

        return builder.ToString();
    }

    private static int Write(CssSyntaxTree tree, CssNodeRange items, bool isInBlock, StringBuilder builder)
    {
        var dropped = 0;

        foreach (var index in items)
        {
            var node = tree[index];

            if (node.Kind != CssNodeKind.QualifiedRule)
            {
                Write(tree.Tokens, tree.NameOf(node), builder);
                builder.Append(node.Kind == CssNodeKind.Declaration ? ":" : "/**/");
            }

            WriteAll(tree.Tokens, node.ValueStart, node.ValueEnd, builder);

            if (!node.HasBlock)
            {
                builder.Append(node.IsImportant ? "!important;" : ";");
                continue;
            }

            builder.Append('{');
            dropped += Write(tree, tree.ItemsOf(index), isInBlock: true, builder);
            builder.Append('}');

            // "a:{}" in a block is a declaration, but where something follows its braces, which was then dropped.
            if (isInBlock && node.Kind == CssNodeKind.QualifiedRule && IsNameAndColon(tree, node))
            {
                builder.Append("x;");
                dropped++;
            }
        }

        return dropped;
    }

    private static bool IsNameAndColon(CssSyntaxTree tree, CssNode node)
    {
        var kinds = Enumerable.Range(node.ValueStart, node.ValueEnd - node.ValueStart).Select(index => tree.Tokens[index].Kind).Where(kind => kind != CssTokenKind.WhiteSpace);

        return kinds.SequenceEqual([CssTokenKind.Ident, CssTokenKind.Colon]);
    }

    private static void WriteAll(CssTokenList tokens, int start, int end, StringBuilder builder)
    {
        var unclosed = new Stack<char>();

        for (var i = start; i < end; i++)
        {
            if (i > start && NeedComment(tokens[i - 1], tokens[i]))
            {
                builder.Append("/**/");
            }

            var token = tokens[i];
            Write(tokens, token, builder);

            if (token.IsOpening && token.Match >= end)
            {
                unclosed.Push(token.Kind switch { CssTokenKind.OpenBrace => '}', CssTokenKind.OpenBracket => ']', _ => ')' });
            }
        }

        builder.AppendJoin(string.Empty, unclosed);
    }

    /// <summary>The table of section 9.</summary>
    private static bool NeedComment(in CssToken left, in CssToken right)
    {
        var startsName = right.Kind is CssTokenKind.Ident or CssTokenKind.Function or CssTokenKind.Url or CssTokenKind.BadUrl or CssTokenKind.UnicodeRange;
        var isNumber = right.Kind is CssTokenKind.Number or CssTokenKind.Percentage or CssTokenKind.Dimension;
        var isHyphen = right.IsDelim('-') || right.Kind == CssTokenKind.Cdc;

        return left.Kind switch
        {
            CssTokenKind.Ident => startsName || isNumber || isHyphen || right.Kind == CssTokenKind.OpenParenthesis,
            CssTokenKind.AtKeyword or CssTokenKind.Hash or CssTokenKind.Dimension => startsName || isNumber || isHyphen,
            CssTokenKind.UnicodeRange => startsName || isNumber || isHyphen || right.IsDelim('?'),
            CssTokenKind.Number => startsName || isNumber || isHyphen || right.IsDelim('%'),
            CssTokenKind.Delim => left.Delim switch
            {
                '#' or '-' => startsName || isNumber || isHyphen,
                '@' => startsName || isHyphen,
                '.' or '+' => isNumber,
                '/' => right.IsDelim('*'),
                _ => false,
            },
            _ => false,
        };
    }

    private static void Write(CssTokenList tokens, in CssToken token, StringBuilder builder)
    {
        switch (token.Kind)
        {
            case CssTokenKind.Ident:
                WriteName(tokens.ValueOf(token), builder);
                break;
            case CssTokenKind.Function:
                WriteName(tokens.ValueOf(token), builder);
                builder.Append('(');
                break;
            case CssTokenKind.AtKeyword:
                builder.Append('@');
                WriteName(tokens.ValueOf(token), builder);
                break;
            case CssTokenKind.Hash:
                builder.Append('#');
                WriteName(tokens.ValueOf(token), builder, isName: (token.Flags & CssTokenFlags.Id) != 0);
                break;
            case CssTokenKind.String:
                builder.Append('"');
                WriteEscaped(tokens.ValueOf(token), builder);
                builder.Append('"');
                break;
            case CssTokenKind.Url:
                builder.Append("url(");
                WriteEscaped(tokens.ValueOf(token), builder);
                builder.Append(')');
                break;
            case CssTokenKind.BadString:
                builder.Append("\"\n");
                break;
            case CssTokenKind.BadUrl:
                builder.Append("url(()");
                break;
            case CssTokenKind.Dimension:
                builder.Append(tokens.Text, token.Start, token.ValueStart - token.Start);
                var unit = tokens.ValueOf(token);

                if (unit[0] is 'e' or 'E')
                {
                    builder.Append(CultureInfo.InvariantCulture, $"\\{(int)unit[0]:x} ");
                    WriteName(unit[1..], builder, isName: false);
                }
                else
                {
                    WriteName(unit, builder);
                }

                break;
            case CssTokenKind.WhiteSpace:
                builder.Append(' ');
                break;
            case CssTokenKind.Delim when token.Delim == '\\':
                builder.Append("\\\n");
                break;
            default:
                builder.Append(tokens.Text, token.Start, token.Length);
                break;
        }
    }

    private static void WriteName(string name, StringBuilder builder, bool isName = true)
    {
        for (var i = 0; i < name.Length; i++)
        {
            var startsDigits = isName && char.IsAsciiDigit(name[i]) && (i == 0 || (i == 1 && name[0] == '-'));

            if (CssCharacters.IsName(name[i]) && name[i] != '\0' && !startsDigits && !(isName && i == 0 && name is "-" or "--"))
            {
                builder.Append(name[i]);
            }
            else
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\{(int)name[i]:x} ");
            }
        }
    }

    private static void WriteEscaped(string value, StringBuilder builder)
    {
        foreach (var character in value)
        {
            if (character is > ' ' and not ('"' or '\'' or '(' or ')' or '\\' or '\u007F'))
            {
                builder.Append(character);
            }
            else
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\{(int)character:x} ");
            }
        }
    }
}
