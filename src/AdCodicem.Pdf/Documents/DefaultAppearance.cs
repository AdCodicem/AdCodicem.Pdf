using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Rewrites the font a default appearance string (<c>/DA</c>) names, when a merge renamed it in the form's default resources:
/// <c>/DA</c> is a fragment of a content stream, the one place a resource name hides in a string rather than a name object
/// (M06, *Forms*).
/// </summary>
/// <remarks>
/// The fragment is read as a content stream's tokens — white space and comments between them, literal strings with their
/// nested parentheses and escapes, hexadecimal strings, dictionary and array brackets, names with their <c>#xx</c> escapes,
/// and the regular tokens numbers and operators are —, and only the name operand of a <c>Tf</c> operator, the font, changes:
/// a name elsewhere, a <c>Tf</c> with other operands, and the spacing are written as they are. One pass over the bytes, the
/// string's own length a bound on everything it does.
/// </remarks>
internal static class DefaultAppearance
{
    private const byte Solidus = (byte)'/';

    /// <summary>
    /// Gives <paramref name="appearance"/> with the font of each <c>Tf</c> renamed as <paramref name="fonts"/> says, or null
    /// when it names none of them.
    /// </summary>
    /// <param name="appearance">The default appearance string, as read.</param>
    /// <param name="fonts">Each font name renamed, and its new name.</param>
    public static PdfString? Rewrite(PdfString appearance, IReadOnlyDictionary<PdfName, PdfName> fonts)
    {
        if (fonts.Count == 0)
        {
            return null;
        }

        var bytes = appearance.Bytes.Span;
        List<(int Start, int End, PdfName Name)>? renamed = null;

        // The two tokens before the current one: a Tf's operands are the name and the size right before it.
        Token before = default;
        Token last = default;
        var at = 0;

        while (Next(bytes, ref at) is { Kind: not TokenKind.End } token)
        {
            if (token.Kind == TokenKind.Regular && token.Length == 2 && bytes[token.Start] == (byte)'T' && bytes[token.Start + 1] == (byte)'f' &&
                before.Kind == TokenKind.Name && last.Kind == TokenKind.Regular &&
                fonts.TryGetValue(NameOf(bytes.Slice(before.Start + 1, before.Length - 1)), out var name))
            {
                (renamed ??= []).Add((before.Start, before.Start + before.Length, name));
            }

            before = last;
            last = token;
        }

        if (renamed is null)
        {
            return null;
        }

        var written = new List<byte>(bytes.Length + (8 * renamed.Count));
        var from = 0;

        foreach (var (start, end, name) in renamed)
        {
            written.AddRange(bytes[from..start]);
            Append(written, name);
            from = end;
        }

        written.AddRange(bytes[from..]);
        return new PdfString(written.ToArray());
    }

    /// <summary>What a default appearance says of the text it is for: the last of each it says, as a viewer reads it.</summary>
    /// <param name="Font">The name of its font; null for none.</param>
    /// <param name="Size">The size of the font; null for none, or for what is no number.</param>
    /// <param name="Color">The color it is filled with, its amounts brought within 0 and 1; null for none.</param>
    internal sealed record Said(PdfName? Font, double? Size, PdfColor? Color);

    /// <summary>Reads the font, the size and the color <paramref name="appearance"/> sets.</summary>
    public static Said Read(PdfString appearance)
    {
        var bytes = appearance.Bytes.Span;
        var said = new Said(null, null, null);
        Span<Token> before = stackalloc Token[4];
        before.Clear();
        var at = 0;

        while (Next(bytes, ref at) is { Kind: not TokenKind.End } token)
        {
            if (token.Kind == TokenKind.Regular)
            {
                said = bytes.Slice(token.Start, token.Length) switch
                {
                    [(byte)'T', (byte)'f'] when before[2].Kind == TokenKind.Name => said with
                    {
                        Font = NameOf(bytes.Slice(before[2].Start + 1, before[2].Length - 1)),
                        Size = NumberOf(bytes, before[3]),
                    },
                    [(byte)'g'] when NumberOf(bytes, before[3]) is { } level => said with { Color = new PdfGrayColor(Amount(level)) },
                    [(byte)'r', (byte)'g'] when NumberOf(bytes, before[1]) is { } red && NumberOf(bytes, before[2]) is { } green && NumberOf(bytes, before[3]) is { } blue =>
                        said with { Color = new PdfRgbColor(Amount(red), Amount(green), Amount(blue)) },
                    [(byte)'k'] when NumberOf(bytes, before[0]) is { } cyan && NumberOf(bytes, before[1]) is { } magenta && NumberOf(bytes, before[2]) is { } yellow
                        && NumberOf(bytes, before[3]) is { } black => said with { Color = new PdfCmykColor(Amount(cyan), Amount(magenta), Amount(yellow), Amount(black)) },
                    _ => said,
                };
            }

            before[1..].CopyTo(before);
            before[3] = token;
        }

        return said;
    }

    private static double Amount(double number) => Math.Clamp(number, 0, 1);

    private static double? NumberOf(ReadOnlySpan<byte> bytes, Token token) =>
        token.Kind == TokenKind.Regular
        && double.TryParse(bytes.Slice(token.Start, token.Length), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
        && double.IsFinite(number) ? number : null;

    /// <summary>Reads the token that starts at or after <paramref name="at"/>, and moves past it.</summary>
    private static Token Next(ReadOnlySpan<byte> bytes, ref int at)
    {
        while (at < bytes.Length)
        {
            var value = bytes[at];

            if (PdfCharacters.IsWhitespace(value))
            {
                at++;
            }
            else if (value == (byte)'%')
            {
                while (at < bytes.Length && bytes[at] is not ((byte)'\r' or (byte)'\n'))
                {
                    at++;
                }
            }
            else
            {
                break;
            }
        }

        if (at >= bytes.Length)
        {
            return new Token(TokenKind.End, at, 0);
        }

        var start = at;

        switch (bytes[at])
        {
            case (byte)'(':
                SkipLiteral(bytes, ref at);
                return new Token(TokenKind.Other, start, at - start);
            case (byte)'<' when at + 1 < bytes.Length && bytes[at + 1] == (byte)'<':
            case (byte)'>' when at + 1 < bytes.Length && bytes[at + 1] == (byte)'>':
                at += 2;
                return new Token(TokenKind.Other, start, 2);
            case (byte)'<':
                var close = bytes[at..].IndexOf((byte)'>');
                at = close < 0 ? bytes.Length : at + close + 1;
                return new Token(TokenKind.Other, start, at - start);
            case (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)')' or (byte)'>':
                at++;
                return new Token(TokenKind.Other, start, 1);
            case Solidus:
                at++;
                SkipRegular(bytes, ref at);
                return new Token(TokenKind.Name, start, at - start);
            default:
                SkipRegular(bytes, ref at);
                return new Token(TokenKind.Regular, start, at - start);
        }
    }

    /// <summary>Moves past a literal string, its balanced parentheses and its escapes; to the end when it is not closed.</summary>
    private static void SkipLiteral(ReadOnlySpan<byte> bytes, ref int at)
    {
        var depth = 0;

        while (at < bytes.Length)
        {
            switch (bytes[at])
            {
                case (byte)'\\':
                    at += 2;
                    continue;
                case (byte)'(':
                    depth++;
                    break;
                case (byte)')':
                    depth--;
                    break;
            }

            at++;

            if (depth == 0)
            {
                return;
            }
        }

        at = Math.Min(at, bytes.Length);
    }

    private static void SkipRegular(ReadOnlySpan<byte> bytes, ref int at)
    {
        while (at < bytes.Length && PdfCharacters.IsRegular(bytes[at]))
        {
            at++;
        }
    }

    /// <summary>The name a name token's bytes, past its solidus, stand for: each <c>#xx</c> the byte it escapes.</summary>
    private static PdfName NameOf(ReadOnlySpan<byte> written)
    {
        Span<char> characters = written.Length <= 256 ? stackalloc char[written.Length] : new char[written.Length];
        var length = 0;

        for (var i = 0; i < written.Length; i++)
        {
            if (written[i] == (byte)'#' && i + 2 < written.Length && PdfCharacters.HexValue(written[i + 1]) is >= 0 and var high &&
                PdfCharacters.HexValue(written[i + 2]) is >= 0 and var low)
            {
                characters[length++] = (char)((high << 4) | low);
                i += 2;
            }
            else
            {
                characters[length++] = (char)written[i];
            }
        }

        return PdfName.Get(new string(characters[..length]));
    }

    /// <summary>Appends <paramref name="name"/> as a writer writes it: its solidus, and <c>#xx</c> for a byte not written as itself.</summary>
    private static void Append(List<byte> written, PdfName name)
    {
        written.Add(Solidus);

        foreach (var character in name.Value)
        {
            var value = (byte)character;

            if (PdfCharacters.IsNameVerbatim(value))
            {
                written.Add(value);
            }
            else
            {
                written.Add((byte)'#');
                written.Add((byte)"0123456789ABCDEF"[value >> 4]);
                written.Add((byte)"0123456789ABCDEF"[value & 0xF]);
            }
        }
    }

    private enum TokenKind : byte
    {
        End,
        Regular,
        Name,
        Other,
    }

    private readonly record struct Token(TokenKind Kind, int Start, int Length);
}
