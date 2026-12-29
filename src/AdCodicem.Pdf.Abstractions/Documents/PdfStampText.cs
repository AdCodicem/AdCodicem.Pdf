using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A line of a mark's text, with fields between braces that each page fills: <c>Page {page} / {pages}</c>.
/// </summary>
/// <remarks>
/// <para>Written <c>(PdfStampText)"Page {page}"</c>. A field is written exactly as here:</para>
/// <list type="bullet">
/// <item><description><c>{page}</c> and <c>{pages}</c>: the page's number in the document, from 1, and how many pages the document has;</description></item>
/// <item><description><c>{label}</c>: the page's label, as viewers show it;</description></item>
/// <item><description><c>{title}</c>: the document's title;</description></item>
/// <item><description><c>{piece}</c>, <c>{piece-page}</c> and <c>{piece-pages}</c>: a piece's number, the page's place in the piece, from 1,
/// and how many pages the piece has. Only an exhibit stamp has them to give, and any other mark refuses them when it is built.</description></item>
/// </list>
/// <para>
/// A brace of the text itself is written twice, <c>{{</c> or <c>}}</c>. A text that is empty, has another field or a brace alone is
/// refused, and the message says at which position, counted from 0.
/// </para>
/// </remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Description = "A line of a mark's text, with fields between braces, such as Page {page} / {pages}.")]
public readonly partial struct PdfStampText : IValueObjectValidator<string>
{
    /// <summary>Accepts a text whose every field is known and whose every other brace is written twice.</summary>
    /// <param name="value">The text.</param>
    /// <returns>Success, or an invalid-format failure that gives the position of what is refused.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        StampTextParser.TryParse(value, out _, out var error) ? ValidationResult.Success : ValidationResult.InvalidFormat(error);

    /// <summary>Writes <paramref name="literal"/> as a text that says it as it is, its braces twice.</summary>
    internal static string Escape(string literal) => literal.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);

    /// <summary>Reads the text's parts, in order: what is drawn as it is, and the fields, each with its position for a mark that cannot fill it to say where it stands.</summary>
    /// <returns>The parts; none for the default, which no mark takes.</returns>
    internal IReadOnlyList<StampTextPart> ReadParts()
    {
        // The parser accepts every text the type holds, the default's empty one included: it gave them then.
        _ = StampTextParser.TryParse(Value, out var parts, out _);
        return parts!;
    }
}
