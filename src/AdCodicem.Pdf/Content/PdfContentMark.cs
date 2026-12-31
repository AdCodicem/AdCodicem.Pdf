using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>Reads the number the structure tree knows a marked-content section by, in a property list written in the content (ISO 32000-1, 14.7.4.2).</summary>
internal static class PdfContentMark
{
    /// <summary>Gives the <c>/MCID</c> of <paramref name="list"/>, a dictionary as it is written, or null where it has none.</summary>
    public static int? In(ReadOnlySpan<byte> list)
    {
        var lexer = new PdfLexer(list);
        var depth = 0;

        while (lexer.Read() is { Kind: not PdfTokenKind.EndOfInput } token)
        {
            switch (token.Kind)
            {
                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    depth++;
                    break;
                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    depth--;
                    break;
                case PdfTokenKind.Name when depth == 1 && token.Text.SequenceEqual("MCID"u8):
                    var after = lexer.Position;

                    if (lexer.Read() is { Kind: PdfTokenKind.Integer, Integer: >= 0 and <= int.MaxValue and var number })
                    {
                        return (int)number;
                    }

                    lexer.Position = after;
                    break;
                default:
                    break;
            }
        }

        return null;
    }
}
