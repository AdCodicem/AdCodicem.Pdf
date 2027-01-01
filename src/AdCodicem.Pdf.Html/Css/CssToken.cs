namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// One token of a stylesheet: where it is in the text, and what was read of it. It holds no text: <see cref="CssTokenList"/> gives
/// its value from the text it came from.
/// </summary>
/// <remarks>
/// One structure for every kind, its payload read by the property its kind has, rather than a union: there is one for every few
/// characters of a stylesheet, and a union would box each (ADR 70, hot paths).
/// </remarks>
internal readonly struct CssToken
{
    /// <summary>The <see cref="Match"/> of a token that opens a block or a function nothing closes: past every token.</summary>
    internal const int NothingCloses = int.MaxValue;

    private readonly long _payload;

    private CssToken(CssTokenKind kind, CssTokenFlags flags, int start, int length, int valueStart, long payload)
    {
        Kind = kind;
        Flags = flags;
        Start = start;
        Length = length;
        ValueStart = valueStart;
        _payload = payload;
    }

    /// <summary>Gets the offset of its first character in the text.</summary>
    internal int Start { get; }

    /// <summary>Gets how many characters it has in the text.</summary>
    internal int Length { get; }

    /// <summary>Gets the offset its value starts at: for a dimension, its unit's.</summary>
    internal int ValueStart { get; }

    /// <summary>Gets its kind.</summary>
    internal CssTokenKind Kind { get; }

    /// <summary>Gets what it says beside.</summary>
    internal CssTokenFlags Flags { get; }

    /// <summary>Gets the offset past its last character.</summary>
    internal int End => Start + Length;

    /// <summary>Gets the offset past the last character of its value.</summary>
    internal int ValueEnd => Kind switch
    {
        CssTokenKind.Function => End - 1,
        CssTokenKind.String => (Flags & CssTokenFlags.Unterminated) != 0 ? End : End - 1,
        CssTokenKind.Url => (int)_payload,
        _ => End,
    };

    /// <summary>Gets the value of a number, a percentage (50 for <c>50%</c>) or a dimension, always finite.</summary>
    internal double Number => BitConverter.Int64BitsToDouble(_payload);

    /// <summary>Gets whether a number is written without a decimal point nor an exponent.</summary>
    internal bool IsInteger => (Flags & CssTokenFlags.Integer) != 0;

    /// <summary>Gets the character of a <see cref="CssTokenKind.Delim"/>.</summary>
    internal char Delim => (char)_payload;

    /// <summary>Gets the first character of a <see cref="CssTokenKind.UnicodeRange"/>.</summary>
    internal int RangeStart => (int)(_payload >> 32);

    /// <summary>Gets the last character of a <see cref="CssTokenKind.UnicodeRange"/>, before the first in a range that has none.</summary>
    internal int RangeEnd => (int)_payload;

    /// <summary>
    /// Gets, in a <see cref="CssTokenList"/>, the index of what closes a token that opens a block or a function —
    /// <see cref="NothingCloses"/> where nothing does —, and of what opened a token that closes one, or -1 where nothing did.
    /// </summary>
    internal int Match => (int)_payload;

    /// <summary>Gets whether the token opens a block or a function.</summary>
    internal bool IsOpening => Kind is CssTokenKind.Function or CssTokenKind.OpenBracket or CssTokenKind.OpenParenthesis or CssTokenKind.OpenBrace;

    /// <summary>Gets whether the token is a closing character that closes nothing.</summary>
    internal bool IsUnmatched => Kind is CssTokenKind.CloseBracket or CssTokenKind.CloseParenthesis or CssTokenKind.CloseBrace && Match < 0;

    /// <summary>Makes a token that is its text.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="start">Its first character.</param>
    /// <param name="end">Past its last character.</param>
    /// <returns>The token.</returns>
    internal static CssToken Simple(CssTokenKind kind, int start, int end) => new(kind, CssTokenFlags.None, start, end - start, start, -1);

    /// <summary>Makes a token that has a value.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="flags">What it says beside.</param>
    /// <param name="start">Its first character.</param>
    /// <param name="end">Past its last character.</param>
    /// <param name="valueStart">Its value's first character.</param>
    /// <returns>The token.</returns>
    internal static CssToken Named(CssTokenKind kind, CssTokenFlags flags, int start, int end, int valueStart) => new(kind, flags, start, end - start, valueStart, -1);

    /// <summary>Makes an address without quotes.</summary>
    /// <param name="flags">What it says beside.</param>
    /// <param name="start">Its first character.</param>
    /// <param name="end">Past its last character.</param>
    /// <param name="valueStart">The address's first character.</param>
    /// <param name="valueEnd">Past the address's last character.</param>
    /// <returns>The token.</returns>
    internal static CssToken Url(CssTokenFlags flags, int start, int end, int valueStart, int valueEnd) => new(CssTokenKind.Url, flags, start, end - start, valueStart, valueEnd);

    /// <summary>Makes a number, a percentage or a dimension.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="flags">What it says beside.</param>
    /// <param name="start">Its first character.</param>
    /// <param name="end">Past its last character.</param>
    /// <param name="numberEnd">Past the number's last character.</param>
    /// <param name="number">The number.</param>
    /// <returns>The token.</returns>
    internal static CssToken Numeric(CssTokenKind kind, CssTokenFlags flags, int start, int end, int numberEnd, double number) =>
        new(kind, flags, start, end - start, numberEnd, BitConverter.DoubleToInt64Bits(number));

    /// <summary>Makes a character that is no other token.</summary>
    /// <param name="start">Where it is.</param>
    /// <param name="character">The character.</param>
    /// <returns>The token.</returns>
    internal static CssToken Delimiter(int start, char character) => new(CssTokenKind.Delim, CssTokenFlags.None, start, 1, start, character);

    /// <summary>Makes a range of characters.</summary>
    /// <param name="start">Its first character in the text.</param>
    /// <param name="end">Past its last character in the text.</param>
    /// <param name="first">The first character of the range.</param>
    /// <param name="last">The last character of the range.</param>
    /// <returns>The token.</returns>
    internal static CssToken Range(int start, int end, int first, int last) =>
        new(CssTokenKind.UnicodeRange, CssTokenFlags.None, start, end - start, start, ((long)first << 32) | (uint)last);

    /// <summary>Gives the same token with the index of its counterpart (<see cref="Match"/>).</summary>
    /// <param name="match">The index.</param>
    /// <returns>The token.</returns>
    internal CssToken MatchedWith(int match) => new(Kind, Flags, Start, Length, ValueStart, match);

    /// <summary>Gives whether the token is this character and no other token.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsDelim(char character) => Kind == CssTokenKind.Delim && Delim == character;
}
