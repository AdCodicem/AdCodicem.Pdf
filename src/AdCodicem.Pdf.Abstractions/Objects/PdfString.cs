using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Objects;

/// <summary>
/// Represents a PDF string: a sequence of bytes whose interpretation depends on where it appears.
/// </summary>
/// <remarks>
/// The original notation is kept so that a document can be rewritten without gratuitous differences.
/// Text strings are PDFDocEncoded, UTF-16BE behind a byte order mark, or, from PDF 2.0, UTF-8 behind one; binary
/// strings, such as the entries of a document identifier, must never be run through a text conversion.
/// </remarks>
public sealed class PdfString : PdfObject
{
    /// <summary>
    /// The most characters of its text <see cref="ToString"/> shows: as many as a name's quote shows bytes, enough for a
    /// title or a label, and few enough for a log line.
    /// </summary>
    private const int ShownCharacters = IO.FileQuote.MaxBytes;

    /// <summary>UTF-16BE that refuses a lone surrogate rather than replacing it, so that no text changes on its way to a string.</summary>
    private static readonly UnicodeEncoding StrictUtf16BigEndian = new(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>Initializes a string from its raw bytes.</summary>
    /// <param name="bytes">The bytes, already unescaped.</param>
    /// <param name="hexadecimal">Whether the string was written in hexadecimal notation.</param>
    public PdfString(ReadOnlyMemory<byte> bytes, bool hexadecimal = false)
    {
        Bytes = bytes;
        IsHexadecimal = hexadecimal;
    }

    /// <summary>Gets the raw bytes of the string.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>Gets a value indicating whether the string was written in hexadecimal notation.</summary>
    public bool IsHexadecimal { get; }

    /// <summary>Gets the number of bytes in the string.</summary>
    public int Length => Bytes.Length;

    /// <summary>
    /// Creates a text string: <paramref name="text"/> in PDFDocEncoding, a byte per character, when every character has a
    /// code there; otherwise in UTF-16BE behind its byte order mark, <c>FE FF</c>, in hexadecimal notation (ISO 32000-2
    /// 7.9.2.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The choice is made for the whole text: one character PDFDocEncoding lacks — a Greek letter, an emoji, a control
    /// character other than a tab, a line feed or a carriage return — writes all of it in two bytes per UTF-16 code unit,
    /// after the two of the mark. A text whose first characters would read as a byte order mark, <c>þÿ</c>,
    /// <c>ÿþ</c> or <c>ï»¿</c>, is written in UTF-16 too, so that <see cref="ToText"/> reads it
    /// back. A text string is never created in UTF-8, which only PDF 2.0 reads.
    /// </para>
    /// <para>
    /// A U+001B in the text may open a language escape, which <see cref="ToText"/> removes: a text written
    /// <c>"\u001Bfr\u001BBonjour"</c> carries its language, and reads back as <c>Bonjour</c>.
    /// </para>
    /// <para>
    /// A lone surrogate — half of a pair, without the other — is refused rather than replaced, as
    /// <see cref="PdfName.FromText"/> refuses one, so that no text changes on its way to a string.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a lone surrogate, which UTF-16 does not encode.</exception>
    public static PdfString FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var encoded = new byte[text.Length];
        var fits = true;
        for (var i = 0; fits && i < text.Length; i++)
        {
            fits = PdfDocEncoding.TryEncode(text[i], out encoded[i]);
        }

        if (fits && PdfTextDecoder.FormOf(encoded, out _) == PdfTextForm.PdfDocEncoding)
        {
            return new PdfString(encoded);
        }

        // Anything PDFDocEncoding cannot hold goes out as UTF-16BE with a byte order mark. Accented French text written
        // as raw bytes of another encoding is the classic way to produce metadata no reader displays correctly.
        var buffer = new byte[2 + (2 * text.Length)];
        buffer[0] = 0xFE;
        buffer[1] = 0xFF;
        try
        {
            _ = StrictUtf16BigEndian.GetBytes(text, buffer.AsSpan(2));
        }
        catch (EncoderFallbackException lone)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The text holds a lone surrogate, U+{(int)lone.CharUnknown:X4} at character {lone.Index}, which UTF-16 does not encode."),
                nameof(text),
                lone);
        }

        return new PdfString(buffer, hexadecimal: true);
    }

    /// <summary>
    /// Interprets the string as a text string (ISO 32000-2 7.9.2.2), in the encoding its first bytes select.
    /// </summary>
    /// <remarks>
    /// <para>
    /// After <c>FE FF</c>, UTF-16BE; after <c>FF FE</c>, UTF-16LE, which ISO 32000 does not allow and some producers
    /// write; after <c>EF BB BF</c>, UTF-8, as PDF 2.0 allows; otherwise PDFDocEncoding (Annex D), whose 40 codes outside
    /// Latin-1 — <c>0x80</c> a bullet, <c>0x92</c> the trade mark sign, <c>0xA0</c> the euro sign — read as the table
    /// says, and whose undefined codes, about which the table says nothing, read as the character of their own number.
    /// </para>
    /// <para>
    /// A language escape — U+001B, a two-byte language code, an optional two-byte country code, U+001B — is removed from
    /// UTF-16 and UTF-8 text where one to four code units lie between its two U+001B: <c>"\u001Ben\u001B"</c>,
    /// <c>"\u001BenUS\u001B"</c>, or the code's bytes packed two to a UTF-16 unit as the standard writes them. Any other
    /// U+001B is kept as text.
    /// </para>
    /// <para>
    /// Nothing throws. A sequence no encoding holds — a dangling last byte of UTF-16, half of a surrogate pair alone, an
    /// invalid or cut UTF-8 sequence — reads as U+FFFD, the replacement character, one for each maximal ill-formed part,
    /// as Unicode recommends; a mark alone reads as an empty text.
    /// </para>
    /// </remarks>
    public string ToText()
    {
        var length = 0;
        var decoder = new PdfTextDecoder(Bytes.Span);
        while (decoder.TryRead(out var rune))
        {
            length += rune.Utf16SequenceLength;
        }

        return string.Create(length, Bytes, static (text, bytes) =>
        {
            var decoder = new PdfTextDecoder(bytes.Span);
            var written = 0;
            // The bytes are read again, and a caller's own array may have changed since they were counted — only when a caller
            // rewrites it from another thread: what no longer fits is dropped rather than overrun, and a shorter second pass
            // leaves the rest as NUL characters.
            while (decoder.TryRead(out var rune) && rune.TryEncodeToUtf16(text[written..], out var length))
            {
                written += length;
            }
        });
    }

    /// <summary>
    /// Describes the string for a debugger or a log: its text, as <see cref="ToText"/> reads it, between double quotes,
    /// with every character outside printable ASCII escaped as C# writes it in a literal — <c>\n</c>, <c>\u001B</c>,
    /// <c>\u202E</c> —, a backslash and a double quote too, and cut past 127 characters, with how many the whole holds.
    /// </summary>
    /// <remarks>
    /// The text is content the file chose, which <see cref="ToText"/> gives as it is. What this gives is on one line, in
    /// printable ASCII, and bounded whatever the file wrote: a line feed, an escape sequence or a mark that reverses the
    /// text after it reaches no terminal or log through it, and a string of megabytes is not copied whole.
    /// </remarks>
    public override string ToString()
    {
        // The whole is counted as it is read, and only what is shown is kept: one character more than is shown, so that a
        // surrogate pair the cut falls in still gives its first half as the half it is.
        Span<char> text = stackalloc char[ShownCharacters + 1];
        Span<char> pair = stackalloc char[2];
        var filled = 0;
        var whole = 0;

        var decoder = new PdfTextDecoder(Bytes.Span);
        while (decoder.TryRead(out var rune))
        {
            var length = rune.EncodeToUtf16(pair);
            whole += length;

            for (var i = 0; i < length && filled < text.Length; i++)
            {
                text[filled++] = pair[i];
            }
        }

        var shown = Math.Min(filled, ShownCharacters);

        var described = new StringBuilder(2 + (6 * shown) + 48).Append('"');

        foreach (var c in text[..shown])
        {
            _ = c switch
            {
                '"' => described.Append("\\\""),
                '\\' => described.Append("\\\\"),
                '\0' => described.Append("\\0"),
                '\t' => described.Append("\\t"),
                '\n' => described.Append("\\n"),
                '\r' => described.Append("\\r"),
                >= ' ' and <= '~' => described.Append(c),
                _ => described.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}"),
            };
        }

        described.Append('"');

        if (whole > shown)
        {
            described.Append(CultureInfo.InvariantCulture, $" (the first {shown} of {whole} characters)");
        }

        return described.ToString();
    }
}
