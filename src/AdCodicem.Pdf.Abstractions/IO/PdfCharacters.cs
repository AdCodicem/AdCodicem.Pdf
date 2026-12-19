using System.Buffers;
using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.IO;

/// <summary>Character classes of the PDF syntax, as defined by the specification's lexical rules.</summary>
/// <remarks>
/// A byte's class is read from a table, not from a <see cref="SearchValues{T}"/>: the lexer asks for every byte it
/// reads, and under Native AOT a <see cref="SearchValues{T}.Contains(T)"/> stays a virtual call behind a check of this
/// class's static constructor, where the JIT devirtualizes and inlines it. The table is data in the assembly, which
/// needs no constructor; and Native AOT, which has no profile to tell it the lookups are hot, inlines them only when told
/// to (#1072).
/// </remarks>
internal static class PdfCharacters
{
    /// <summary>The six bytes the specification treats as white space, for the searches of a span.</summary>
    public static readonly SearchValues<byte> Whitespace = SearchValues.Create([0x00, 0x09, 0x0A, 0x0C, 0x0D, 0x20]);

    private const byte WhitespaceClass = 1;

    /// <summary>
    /// The class of the bytes that delimit a token regardless of what surrounds them: <c>()&lt;&gt;[]{}/%</c>.
    /// </summary>
    private const byte DelimiterClass = 2;

    /// <summary>
    /// The class of the bytes a writer writes in a name as themselves (ISO 32000-1, 7.3.5): printable ASCII but the
    /// number sign and the delimiters. Every other byte is written <c>#xx</c>.
    /// </summary>
    private const byte NameVerbatimClass = 4;

    /// <summary>Each byte's classes, sixteen a row: 1 white space, 2 a delimiter, 4 written as itself in a name.</summary>
    private static ReadOnlySpan<byte> Classes =>
    [
        1, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 0, 1, 1, 0, 0, // 0x00
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0x10
        1, 4, 4, 0, 4, 2, 4, 4, 2, 2, 4, 4, 4, 4, 4, 2, // 0x20
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 2, 4, 2, 4, // 0x30
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, // 0x40
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 2, 4, 2, 4, 4, // 0x50
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, // 0x60
        4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 4, 2, 4, 2, 4, 0, // 0x70
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0x80
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0x90
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xA0
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xB0
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xC0
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xD0
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xE0
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, // 0xF0
    ];

    /// <summary>Determines whether <paramref name="value"/> is one of the six bytes of white space.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsWhitespace(byte value) => (Classes[value] & WhitespaceClass) != 0;

    /// <summary>A regular character is anything that is neither white space nor a delimiter.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsRegular(byte value) => (Classes[value] & (WhitespaceClass | DelimiterClass)) == 0;

    /// <summary>Determines whether a name holds <paramref name="value"/> as itself, not as <c>#xx</c>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNameVerbatim(byte value) => (Classes[value] & NameVerbatimClass) != 0;

    public static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';

    /// <summary>
    /// Determines whether a token may start right after <paramref name="value"/>: white space, or a delimiter that ends a
    /// token or stands alone — a closing parenthesis, an angle bracket, a bracket, a brace. A regular character runs on
    /// into the token, and an opening parenthesis, an opening angle bracket, a solidus or a percent sign start a string, a
    /// name or a comment that holds what follows.
    /// </summary>
    public static bool EndsToken(byte value) =>
        IsWhitespace(value) || value is (byte)')' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}';

    /// <summary>Returns the value of a hexadecimal digit, or -1 if the byte is not one.</summary>
    public static int HexValue(byte value) => value switch
    {
        >= (byte)'0' and <= (byte)'9' => value - '0',
        >= (byte)'A' and <= (byte)'F' => value - 'A' + 10,
        >= (byte)'a' and <= (byte)'f' => value - 'a' + 10,
        _ => -1,
    };
}
