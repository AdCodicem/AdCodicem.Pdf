using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>Quotes an address in a message or in the name of a place: on one line, in printable ASCII, and cut.</summary>
internal static class AddressQuote
{
    /// <summary>The most characters of an address a message repeats.</summary>
    /// <remarks>No guard (ADR 34): it bounds what is repeated, not what is read, as <c>FileQuote</c> does for the names of a PDF. A <c>data:</c> address is as long as what it holds.</remarks>
    private const int MaxLength = 127;

    /// <summary>Quotes an address. What is not printable in it is written <c>%xx</c>, as an address writes it.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The quote.</returns>
    public static string Of(string address)
    {
        var length = Math.Min(address.Length, MaxLength);

        // Not between the two halves of a character.
        if (length < address.Length && char.IsHighSurrogate(address[length - 1]))
        {
            length--;
        }

        var quote = new StringBuilder(length);
        Span<byte> bytes = stackalloc byte[4];

        foreach (var rune in address.AsSpan(0, length).EnumerateRunes())
        {
            if (rune.Value is > ' ' and < 0x7F)
            {
                quote.Append((char)rune.Value);
                continue;
            }

            foreach (var value in bytes[..rune.EncodeToUtf8(bytes)])
            {
                quote.Append(CultureInfo.InvariantCulture, $"%{value:X2}");
            }
        }

        return length == address.Length ? quote.ToString() : quote.Append("...").ToString();
    }
}
