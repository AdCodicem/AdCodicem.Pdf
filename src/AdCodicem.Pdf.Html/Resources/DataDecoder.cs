using System.Buffers;
using System.Buffers.Text;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>Takes out what a <c>data:</c> address holds (Fetch Standard, 6, data: URLs).</summary>
internal static class DataDecoder
{
    private static readonly PdfMediaType PlainText = PdfMediaType.Create("text/plain");

    /// <summary>Decodes an address.</summary>
    /// <param name="address">The address.</param>
    /// <returns>What it holds; null where it has no comma, or where its base64 is none.</returns>
    public static LoadedResource? Decode(DataAddress address)
    {
        var text = address.Text.AsSpan("data:".Length);
        var comma = text.IndexOf(',');

        if (comma < 0)
        {
            return null;
        }

        var type = text[..comma].Trim(' ');
        var bytes = new byte[Encoding.UTF8.GetByteCount(text[(comma + 1)..])];
        var body = bytes.AsMemory(0, Unescape(bytes.AsSpan(0, Encoding.UTF8.GetBytes(text[(comma + 1)..], bytes))));

        if (type.EndsWith("base64", StringComparison.OrdinalIgnoreCase) && type[..^"base64".Length].TrimEnd(' ') is [.. var before, ';'])
        {
            type = before;

            if (DecodeBase64(body.Span) is not { } length)
            {
                return null;
            }

            body = body[..length];
        }

        var semicolon = type.IndexOf(';');
        var essence = semicolon < 0 ? type : type[..semicolon];
        return new LoadedResource(address, body, PdfMediaType.TryCreate(essence.Trim(' ').ToString(), out var mediaType) ? mediaType : PlainText, CharsetOf(semicolon < 0 ? [] : type[(semicolon + 1)..]));
    }

    /// <summary>Gives the first <c>charset</c> of the parameters of a type (MIME Sniffing Standard, 4.4); empty where there is none.</summary>
    private static string CharsetOf(ReadOnlySpan<char> parameters)
    {
        while (!parameters.IsEmpty)
        {
            var end = parameters.IndexOfAny(';', '=');
            var name = end < 0 ? parameters : parameters[..end];
            var hasValue = end >= 0 && parameters[end] == '=';
            parameters = end < 0 ? [] : parameters[(end + 1)..];

            if (!hasValue)
            {
                continue;
            }

            var isQuoted = parameters is ['"', ..];
            var value = isQuoted ? TakeQuoted(ref parameters) : parameters[..IndexOfSemicolon(parameters)].TrimEnd(' ').ToString();
            parameters = parameters[Math.Min(IndexOfSemicolon(parameters) + 1, parameters.Length)..];

            if (name.TrimStart(' ').Equals("charset", StringComparison.OrdinalIgnoreCase) && (isQuoted || value.Length > 0))
            {
                return value;
            }
        }

        return string.Empty;
    }

    private static int IndexOfSemicolon(ReadOnlySpan<char> text) => text.IndexOf(';') is >= 0 and var index ? index : text.Length;

    /// <summary>Takes a value in quotes, which may have a semicolon in it, and a quote after a backslash (Fetch Standard, 2.2, collect an HTTP quoted string).</summary>
    private static string TakeQuoted(ref ReadOnlySpan<char> text)
    {
        var value = new StringBuilder();
        var index = 1;

        for (; index < text.Length && text[index] != '"'; index++)
        {
            // A backslash that ends the text is one.
            index += text[index] == '\\' && index + 1 < text.Length ? 1 : 0;
            value.Append(text[index]);
        }

        text = text[Math.Min(index + 1, text.Length)..];
        return value.ToString();
    }

    /// <summary>Decodes the <c>%xx</c> of a text in its place; a percent sign two digits do not follow stays.</summary>
    /// <returns>The length of what it decodes to.</returns>
    private static int Unescape(Span<byte> text)
    {
        var written = 0;

        for (var read = 0; read < text.Length; read++, written++)
        {
            if (text[read] == '%' && read + 2 < text.Length && char.IsAsciiHexDigit((char)text[read + 1]) && char.IsAsciiHexDigit((char)text[read + 2]))
            {
                text[written] = (byte)((Digit(text[read + 1]) << 4) | Digit(text[read + 2]));
                read += 2;
            }
            else
            {
                text[written] = text[read];
            }
        }

        return written;
    }

    /// <summary>Gives the value of a hexadecimal digit, whose letters differ from the digits by the bit 0x40, and from 10 by their low bits.</summary>
    private static int Digit(byte digit) => (digit & 0xF) + (digit >= 'A' ? 9 : 0);

    /// <summary>Decodes base64 in its place, forgiving the white space in it and the padding it lacks (Infra Standard, 7, forgiving-base64 decode).</summary>
    /// <returns>The length of what it decodes to; null where it is no base64.</returns>
    private static int? DecodeBase64(Span<byte> text)
    {
        var length = 0;

        foreach (var value in text)
        {
            if (value is not ((byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\f' or (byte)'\r'))
            {
                text[length++] = value;
            }
        }

        if (length % 4 == 0 && length > 0)
        {
            length -= text[length - 1] != '=' ? 0 : text[length - 2] != '=' ? 1 : 2;
        }

        // The digits that make no whole group of four are decoded apart, with the padding they lack.
        var whole = length / 4 * 4;
        var rest = text[whole..length];

        if (rest.Length == 1 || Base64.DecodeFromUtf8InPlace(text[..whole], out var decoded) != OperationStatus.Done || decoded != whole / 4 * 3)
        {
            return null;
        }

        if (rest.IsEmpty)
        {
            return decoded;
        }

        Span<byte> last = [rest[0], rest[1], rest.Length == 3 ? rest[2] : (byte)'A', (byte)'A'];

        if (Base64.DecodeFromUtf8InPlace(last, out var tail) != OperationStatus.Done || tail != 3)
        {
            return null;
        }

        last[..(rest.Length - 1)].CopyTo(text[decoded..]);
        return decoded + rest.Length - 1;
    }
}
