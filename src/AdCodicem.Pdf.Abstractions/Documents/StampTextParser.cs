using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads the text of a <see cref="PdfStampText"/>. Total: any text gives its parts, or what is wrong with it and where, in one pass.
/// </summary>
internal static class StampTextParser
{
    private const string Known = "{page}, {pages}, {label}, {title}, or in an exhibit stamp {piece}, {piece-page}, {piece-pages}";

    /// <summary>Reads <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="parts">The parts, in order, no two literals in a row; null where the text is refused.</param>
    /// <param name="error">What is refused and where, in a sentence; null where the text is accepted.</param>
    /// <returns>Whether the text is accepted.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out List<StampTextPart>? parts, [NotNullWhen(false)] out string? error)
    {
        var read = new List<StampTextPart>();
        var literal = new StringBuilder();
        var at = 0;
        parts = null;

        while (text[at..].IndexOfAny('{', '}') is var brace and >= 0)
        {
            _ = literal.Append(text.Slice(at, brace));
            at += brace;

            if (at + 1 < text.Length && text[at + 1] == text[at])
            {
                _ = literal.Append(text[at]);
                at += 2;
                continue;
            }

            if (text[at] == '}')
            {
                error = Refused(at, "a closing brace that ends no field is written twice, }}.");
                return false;
            }

            var name = text[(at + 1)..];
            var end = name.IndexOfAny('{', '}');

            if (end < 0 || name[end] == '{')
            {
                error = Refused(at, "an opening brace starts a field that nothing closes; one that is text is written twice, {{.");
                return false;
            }

            if (Field(name[..end]) is not { } field)
            {
                error = Refused(at, $"no such field; the fields are {Known}, and a brace that is text is written twice, {{{{.");
                return false;
            }

            Flush(read, literal);
            read.Add(new StampTextFieldPart(field, at));
            at += end + 2;
        }

        _ = literal.Append(text[at..]);
        Flush(read, literal);
        parts = read;
        error = null;
        return true;
    }

    private static void Flush(List<StampTextPart> parts, StringBuilder literal)
    {
        if (literal.Length > 0)
        {
            parts.Add(new StampTextLiteral(literal.ToString()));
            _ = literal.Clear();
        }
    }

    private static StampTextField? Field(ReadOnlySpan<char> name) => name switch
    {
        "page" => StampTextField.Page,
        "pages" => StampTextField.Pages,
        "label" => StampTextField.Label,
        "title" => StampTextField.Title,
        "piece" => StampTextField.Piece,
        "piece-page" => StampTextField.PiecePage,
        "piece-pages" => StampTextField.PiecePages,
        _ => null,
    };

    private static string Refused(int position, string why) =>
        string.Create(CultureInfo.InvariantCulture, $"A mark's text is wrong at position {position}: {why}");
}
