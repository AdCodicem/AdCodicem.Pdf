using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A Code 128 (ISO/IEC 15417): any text in ASCII, digits taking half the room of the rest. With GS1 data, it is a GS1-128.</summary>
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

    /// <summary>How many characters of GS1 data a code has at most, by GS1's General Specifications: AIs, values and separators.</summary>
    public const int MaximumGs1Characters = 48;

    /// <summary>The widest a GS1-128 is, its quiet zone included: 6.5 inches, 165.1 mm, in points.</summary>
    private const double WidestGs1 = 6.5 * 72;

    private Code128(string text, LinearPattern pattern, double widest)
        : base(text, pattern) => Widest = widest;

    internal override double Widest { get; }

    internal override int LeftQuietZone => 10;

    internal override int RightQuietZone => 10;

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text: characters U+0000 to U+007F.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> is empty, holds a character outside ASCII, or takes more than <see cref="MaximumSymbolCharacters"/> symbol characters.
    /// </exception>
    [OverloadResolutionPriority(1)]
    public static Code128 Create(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(text, Code128Encoder.Encode(text), float.MaxValue);
    }

    /// <summary>Encodes GS1 data, as a GS1-128.</summary>
    /// <remarks>
    /// Its <see cref="LinearBarcode.Text"/> has each Application Identifier in parentheses, which the bars do not hold. It is drawn 165.1 mm wide at
    /// most: <see cref="BarcodeCanvasExtensions"/> refuses more.
    /// </remarks>
    /// <param name="data">The data.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The <see cref="Gs1Data.ElementString"/> of <paramref name="data"/> is longer than <see cref="MaximumGs1Characters"/>.
    /// </exception>
    public static Code128 Create(Gs1Data data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.ElementString.Length <= MaximumGs1Characters
            ? new(data.Text, Code128Encoder.EncodeGs1(data.ElementString), WidestGs1)
            : throw new ArgumentException(
                FormattableString.Invariant($"A GS1-128 holds {MaximumGs1Characters} characters at most, and the data has {data.ElementString.Length}."), nameof(data));
    }
}
