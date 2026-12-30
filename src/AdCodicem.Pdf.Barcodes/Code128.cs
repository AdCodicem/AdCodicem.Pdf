namespace AdCodicem.Pdf.Barcodes;

/// <summary>A Code 128 (ISO/IEC 15417): any text in ASCII, digits taking half the room of the rest.</summary>
/// <remarks>
/// <para>
/// The shortest symbol its three code sets allow is chosen, and of several the one that changes sets the least: the same text always gives
/// the same bars.
/// </para>
/// <para>
/// The standard bounds no length; a code has <see cref="MaximumSymbolCharacters"/> symbol characters at most, which is wider than a scanner
/// reads in one line at any size a page holds.
/// </para>
/// </remarks>
public sealed record Code128 : LinearBarcode
{
    /// <summary>
    /// How many symbol characters a code has at most, its start, its check and its stop characters included: 250 digits, or 125 letters.
    /// </summary>
    public const int MaximumSymbolCharacters = 128;

    private Code128(string text, LinearPattern pattern)
        : base(text, pattern)
    {
    }

    internal override int LeftQuietZone => 10;

    internal override int RightQuietZone => 10;

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text: characters U+0000 to U+007F.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> is empty, holds a character outside ASCII, or takes more than <see cref="MaximumSymbolCharacters"/> symbol characters.
    /// </exception>
    public static Code128 Create(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(text, Code128Encoder.Encode(text));
    }
}
