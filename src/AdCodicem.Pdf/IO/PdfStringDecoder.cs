using System.Buffers;

namespace AdCodicem.Pdf.IO;

/// <summary>Turns the raw bytes of a string token into the bytes the string actually denotes.</summary>
internal static class PdfStringDecoder
{
    /// <summary>
    /// The most bytes a working buffer takes on the stack; a longer token's is rented, up to <see cref="PooledBytes"/>.
    /// </summary>
    private const int StackBytes = 256;

    /// <summary>
    /// The most bytes a working buffer is rented for: a longer token's has an array of its own, which the shared pool would
    /// otherwise keep, per thread, once the token is read.
    /// </summary>
    private const int PooledBytes = 64 * 1024;

    /// <summary>Decodes the contents of a literal string, resolving backslash escapes.</summary>
    /// <remarks>
    /// Escapes are resolved into a working buffer and the bytes copied out of it into the result, of the string's exact
    /// length. The buffer is on the stack or rented, so that the result is the one array a call allocates, but for a token
    /// past 64 KB, whose buffer is an array of its own.
    /// </remarks>
    public static byte[] DecodeLiteral(ReadOnlySpan<byte> raw)
    {
        if (raw.IndexOf((byte)'\\') < 0 && raw.IndexOf((byte)'\r') < 0)
        {
            return raw.ToArray();
        }

        byte[]? rented = null;
        var buffer = raw.Length <= StackBytes ? stackalloc byte[StackBytes]
            : raw.Length <= PooledBytes ? (rented = ArrayPool<byte>.Shared.Rent(raw.Length))
            : new byte[raw.Length];

        try
        {
            return buffer[..Unescape(raw, buffer)].ToArray();
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Decodes the contents of a hexadecimal string, skipping white space, which ISO 32000-1 (7.3.4.3) lets it hold, and
    /// every other byte that is no hexadecimal digit, which it does not: those are counted, for the caller to report.
    /// </summary>
    /// <remarks>
    /// The digits are decoded into a working buffer and the bytes copied out of it into the result, of the string's exact
    /// length. The buffer holds half the token's bytes and one more, on the stack or rented, so that the result is the one
    /// array a call allocates, but for a buffer past 64 KB, which is an array of its own.
    /// </remarks>
    /// <param name="raw">The bytes between the angle brackets.</param>
    /// <param name="firstStray">Where the first byte that is neither a hexadecimal digit nor white space lies, or -1.</param>
    /// <param name="strays">How many such bytes the string holds.</param>
    public static byte[] DecodeHex(ReadOnlySpan<byte> raw, out int firstStray, out int strays)
    {
        var size = (raw.Length / 2) + 1;
        byte[]? rented = null;
        var buffer = size <= StackBytes ? stackalloc byte[StackBytes]
            : size <= PooledBytes ? (rented = ArrayPool<byte>.Shared.Rent(size))
            : new byte[size];

        try
        {
            return buffer[..Unhex(raw, buffer, out firstStray, out strays)].ToArray();
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Writes into <paramref name="buffer"/>, which holds at least as many bytes as <paramref name="raw"/>, the bytes a
    /// literal string's contents denote, and returns how many.
    /// </summary>
    private static int Unescape(ReadOnlySpan<byte> raw, Span<byte> buffer)
    {
        var length = 0;
        var index = 0;

        while (index < raw.Length)
        {
            var current = raw[index];

            if (current == (byte)'\r')
            {
                // An end-of-line inside a string means a single line feed, however it was written.
                buffer[length++] = (byte)'\n';
                index++;
                if (index < raw.Length && raw[index] == (byte)'\n')
                {
                    index++;
                }

                continue;
            }

            if (current != (byte)'\\')
            {
                buffer[length++] = current;
                index++;
                continue;
            }

            index++;
            if (index >= raw.Length)
            {
                break;
            }

            var escaped = raw[index];
            switch (escaped)
            {
                case (byte)'n':
                    buffer[length++] = (byte)'\n';
                    index++;
                    break;
                case (byte)'r':
                    buffer[length++] = (byte)'\r';
                    index++;
                    break;
                case (byte)'t':
                    buffer[length++] = (byte)'\t';
                    index++;
                    break;
                case (byte)'b':
                    buffer[length++] = (byte)'\b';
                    index++;
                    break;
                case (byte)'f':
                    buffer[length++] = (byte)'\f';
                    index++;
                    break;
                case (byte)'\n':
                    // A backslash at end of line continues the string without adding anything.
                    index++;
                    break;
                case (byte)'\r':
                    index++;
                    if (index < raw.Length && raw[index] == (byte)'\n')
                    {
                        index++;
                    }

                    break;
                case >= (byte)'0' and <= (byte)'7':
                    var value = 0;
                    var digits = 0;
                    while (digits < 3 && index < raw.Length && raw[index] is >= (byte)'0' and <= (byte)'7')
                    {
                        value = (value * 8) + (raw[index] - '0');
                        index++;
                        digits++;
                    }

                    buffer[length++] = (byte)value;
                    break;
                default:
                    // Any other escaped byte stands for itself, parentheses and backslashes included.
                    buffer[length++] = escaped;
                    index++;
                    break;
            }
        }

        return length;
    }

    /// <summary>
    /// Writes into <paramref name="buffer"/>, which holds at least one byte more than half <paramref name="raw"/>, the bytes
    /// a hexadecimal string's contents denote, and returns how many.
    /// </summary>
    private static int Unhex(ReadOnlySpan<byte> raw, Span<byte> buffer, out int firstStray, out int strays)
    {
        var length = 0;
        var high = -1;
        firstStray = -1;
        strays = 0;

        for (var index = 0; index < raw.Length; index++)
        {
            var current = raw[index];
            var value = PdfCharacters.HexValue(current);
            if (value < 0)
            {
                if (!PdfCharacters.IsWhitespace(current) && strays++ == 0)
                {
                    firstStray = index;
                }

                continue;
            }

            if (high < 0)
            {
                high = value;
            }
            else
            {
                buffer[length++] = (byte)((high << 4) | value);
                high = -1;
            }
        }

        if (high >= 0)
        {
            // An odd number of digits: the specification says the missing one is zero.
            buffer[length++] = (byte)(high << 4);
        }

        return length;
    }

    /// <summary>
    /// Decodes a name, resolving <c>#xx</c> escapes. A number sign that two hexadecimal digits do not follow is kept as
    /// the byte it is, as PDF 1.1 read it and most readers still do; ISO 32000-1 (7.3.5) has a writer write it <c>#23</c>.
    /// </summary>
    /// <param name="raw">The bytes after the solidus.</param>
    /// <param name="badEscape">Where the first number sign kept so lies, or -1.</param>
    public static string DecodeName(ReadOnlySpan<byte> raw, out int badEscape)
    {
        badEscape = -1;

        if (raw.IsEmpty)
        {
            return string.Empty;
        }

        if (raw.IndexOf((byte)'#') < 0)
        {
            return System.Text.Encoding.Latin1.GetString(raw);
        }

        Span<byte> buffer = raw.Length <= 128 ? stackalloc byte[raw.Length] : new byte[raw.Length];
        var length = UnescapeName(raw, buffer, out badEscape);
        return System.Text.Encoding.Latin1.GetString(buffer[..length]);
    }

    /// <summary>
    /// Writes the bytes of a name into <paramref name="buffer"/>, its <c>#xx</c> escapes resolved as <see cref="DecodeName"/>
    /// resolves them.
    /// </summary>
    /// <param name="raw">The bytes after the solidus.</param>
    /// <param name="buffer">Where they go: as long as <paramref name="raw"/> at least.</param>
    /// <param name="badEscape">Where the first number sign kept as it is lies, or -1.</param>
    /// <returns>How many bytes the name has.</returns>
    public static int UnescapeName(ReadOnlySpan<byte> raw, Span<byte> buffer, out int badEscape)
    {
        badEscape = -1;
        var length = 0;
        var index = 0;

        while (index < raw.Length)
        {
            if (raw[index] == (byte)'#')
            {
                if (index + 2 < raw.Length)
                {
                    var high = PdfCharacters.HexValue(raw[index + 1]);
                    var low = PdfCharacters.HexValue(raw[index + 2]);

                    if (high >= 0 && low >= 0)
                    {
                        buffer[length++] = (byte)((high << 4) | low);
                        index += 3;
                        continue;
                    }
                }

                if (badEscape < 0)
                {
                    badEscape = index;
                }
            }

            buffer[length++] = raw[index];
            index++;
        }

        return length;
    }
}
