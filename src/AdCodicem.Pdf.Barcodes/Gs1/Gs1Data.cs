using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// GS1 data: values, each after the Application Identifier (AI) that says what it is, such as <c>(01)</c> for the number of an article and
/// <c>(17)</c> for its expiry date.
/// </summary>
/// <remarks>
/// <para>
/// It is checked against GS1's Barcode Syntax Dictionary: each value's length and characters; its check digit, date, country or whatever else its
/// AI holds; and the AIs that need another beside them, or cannot be with it.
/// </para>
/// <para>The order of the AIs is kept. Two are equal when their <see cref="ElementString"/> is the same.</para>
/// </remarks>
public sealed record Gs1Data
{
    /// <summary>What ends a value where another AI follows, but for the AIs whose length every reader knows, in <see cref="ElementString"/>: the group separator, U+001D.</summary>
    internal const char Separator = '\x1D';

    private Gs1Data(string text, string elementString)
    {
        Text = text;
        ElementString = elementString;
    }

    /// <summary>Gets the data as it is printed under a code, each AI in parentheses: <c>(01)09506000134352(10)ABC123</c>.</summary>
    /// <remarks>A parenthesis of a value is printed as it is. To keep the data and read it again, keep <see cref="ElementString"/>.</remarks>
    public string Text { get; }

    /// <summary>
    /// Gets the data as a scanner gives it, without its symbology identifier: AIs and values one after the other, a group separator (U+001D) after
    /// each that is not the last, but for the AIs whose length GS1 has predefined: 00 to 03, 11 to 17, 20, and those that start with 31 to 36 or 41.
    /// </summary>
    public string ElementString { get; }

    /// <summary>Reads GS1 data.</summary>
    /// <param name="text">
    /// <para>The data, in one of two forms, told apart by the first character:</para>
    /// <para>each AI in parentheses, <c>(01)09506000134352(17)201231(10)ABC123</c>, an opening parenthesis of a value written <c>\(</c>;</para>
    /// <para>
    /// or as <see cref="ElementString"/> has it, where a group separator it would not have, one after such an AI or at the end, is accepted and left out.
    /// </para>
    /// </param>
    /// <returns>The data.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="Gs1DataException">The text is no GS1 data: the exception says why, and where.</exception>
    public static Gs1Data Parse(string text) =>
        Check(text) switch
        {
            Gs1Data data => data,
            Gs1Fault fault => throw new Gs1DataException(fault),
            null => throw new InvalidOperationException("A check gives the data or the fault."),
        };

    /// <summary>
    /// Reads the GS1 data of a label that splits it over several codes, such as <c>(02)09506000134352(37)20</c> in one and
    /// <c>(00)395011015300000011</c> in another: an AI may have the one it needs in any of them.
    /// </summary>
    /// <param name="texts">The data of each code, as <see cref="Parse"/> takes it.</param>
    /// <returns>The data of each code, in the order given.</returns>
    /// <exception cref="ArgumentNullException">One of <paramref name="texts"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="texts"/> has none.</exception>
    /// <exception cref="Gs1DataException">
    /// One of <paramref name="texts"/> is no GS1 data, or they do not go together: the exception says why, in which and where.
    /// </exception>
    public static IReadOnlyList<Gs1Data> ParseLabel(params ReadOnlySpan<string> texts)
    {
        if (texts.IsEmpty)
        {
            throw new ArgumentException("A label has the data of one code at least, and none was given.", nameof(texts));
        }

        var all = new List<Gs1Element>();
        var data = new Gs1Data[texts.Length];

        for (var index = 0; index < texts.Length; index++)
        {
            ArgumentNullException.ThrowIfNull(texts[index], nameof(texts));

            switch (Gs1Reader.Read(texts[index], index))
            {
                case List<Gs1Element> elements:
                    all.AddRange(elements);
                    data[index] = Of(elements);
                    break;
                case Gs1Fault fault:
                    throw new Gs1DataException(fault);
                case null:
                    throw new InvalidOperationException("A reading gives the elements or the fault.");
            }
        }

        return Gs1Associations.Check(all) is { } wrong ? throw new Gs1DataException(wrong) : Array.AsReadOnly(data);
    }

    /// <summary>Reads GS1 data that may be wrong.</summary>
    /// <param name="text">The text <see cref="Parse"/> takes.</param>
    /// <returns>The data, or its first fault.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static Gs1Check Check(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Gs1Reader.Read(text, 0) switch
        {
            List<Gs1Element> elements when Gs1Associations.Check(elements) is { } fault => fault,
            List<Gs1Element> elements => Of(elements),
            Gs1Fault fault => fault,
            null => throw new InvalidOperationException("A reading gives the elements or the fault."),
        };
    }

    /// <summary>Gives <see cref="Text"/>.</summary>
    public override string ToString() => Text;

    private static Gs1Data Of(List<Gs1Element> elements)
    {
        var text = new StringBuilder();
        var data = new StringBuilder();

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            text.Append('(').Append(element.Code).Append(')').Append(element.Value);
            data.Append(element.Code).Append(element.Value);

            if (index < elements.Count - 1 && !element.Identifier.IsPredefined)
            {
                data.Append(Separator);
            }
        }

        return new(text.ToString(), data.ToString());
    }
}
