using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The part of PDF/A a document claims: the <c>pdfaid:part</c> property of the XMP packet its catalog's <c>/Metadata</c>
/// holds (ISO 19005-1, 6.7.11), which a save reads to keep a PDF/A-1 document on a classic table (M03, *Cross-reference
/// output*).
/// </summary>
/// <remarks>
/// <para>
/// The packet comes from the file, hence is hostile, and is often not well-formed XML — control characters, Latin-1 bytes,
/// entities HTML defines, a NUL where the <c>xpacket</c> instruction wants a byte order mark —, which veraPDF reads past. The
/// claim is ASCII, so it is found by a scan of the packet's bytes rather than by an XML parser: each prefix bound to the
/// PDF/A identification namespace (<c>xmlns:p="http://www.aiim.org/pdfa/ns/id/"</c>), then the property under it, as an
/// attribute (<c>p:part="1"</c>) or an element (<c>&lt;p:part&gt;1&lt;</c>), the two forms RDF gives it, the first giving a
/// number counting. Nothing is expanded or fetched, and nothing is allocated past the decoded packet but for a UTF-16 one,
/// read through the low byte of each code unit.
/// </para>
/// <para>
/// The packet is decoded under the document's limits, which bound it. A limit reached under
/// <see cref="PdfReaderOptions.ThrowOnLimit"/> is not the save's to throw: the claim is read as absent.
/// </para>
/// </remarks>
internal static class PdfAClaim
{
    /// <summary>The bindings of the namespace the scan follows, each a scan of the packet for its prefix: 16.</summary>
    /// <remarks>
    /// An internal bound: a packet binds the namespace once in each <c>rdf:Description</c> that uses it, a few times at most;
    /// only a packet written to slow the scan binds it more, and its claim is then read as absent.
    /// </remarks>
    private const int MaxBindings = 16;

    private static ReadOnlySpan<byte> Namespace => "http://www.aiim.org/pdfa/ns/id/"u8;

    private static ReadOnlySpan<byte> Xmlns => "xmlns:"u8;

    private static ReadOnlySpan<byte> Spaces => " \t\r\n"u8;

    /// <summary>Returns the part of PDF/A <paramref name="catalog"/>'s metadata claims, or 0 when it claims none.</summary>
    public static int Part(PdfDictionary catalog)
    {
        if (catalog.Get(PdfName.Metadata) is not PdfStream metadata)
        {
            return 0;
        }

        ReadOnlyMemory<byte> packet;

        try
        {
            // What decoding meets is the document's to report when a caller decodes the stream: a save reports its own.
            packet = metadata.Decode(new PdfDiagnostics());
        }
        catch (PdfLimitExceededException)
        {
            return 0;
        }

        return Part(packet.Span);
    }

    /// <summary>Returns the part of PDF/A the XMP packet <paramref name="packet"/> claims, or 0 when it claims none.</summary>
    internal static int Part(ReadOnlySpan<byte> packet)
    {
        var bigEndian = packet is [0xFE, 0xFF, ..] or [0x00, (byte)'<', ..];

        if (bigEndian || packet is [0xFF, 0xFE, ..] or [(byte)'<', 0x00, ..])
        {
            // The claim is ASCII: the low byte of each code unit carries it, whatever the other characters are.
            var low = new byte[packet.Length / 2];

            for (var i = 0; i < low.Length; i++)
            {
                low[i] = packet[(2 * i) + (bigEndian ? 1 : 0)];
            }

            return Scan(low);
        }

        return Scan(packet);
    }

    private static int Scan(ReadOnlySpan<byte> packet)
    {
        var from = 0;
        var bindings = 0;

        while (bindings < MaxBindings && packet[from..].IndexOf(Namespace) is var found and >= 0)
        {
            var at = from + found;
            from = at + Namespace.Length;

            if (BoundPrefix(packet[..at]) is { IsEmpty: false } prefix)
            {
                bindings++;

                if (Property(packet, prefix) is var part and > 0)
                {
                    return part;
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// The prefix an <c>xmlns:prefix="</c> ending <paramref name="before"/> binds, or nothing when the namespace stands
    /// elsewhere.
    /// </summary>
    private static ReadOnlySpan<byte> BoundPrefix(ReadOnlySpan<byte> before)
    {
        if (before is not [.., (byte)'"' or (byte)'\''])
        {
            return default;
        }

        before = before[..^1].TrimEnd(Spaces);

        if (before is not [.., (byte)'='])
        {
            return default;
        }

        before = before[..^1].TrimEnd(Spaces);
        var start = before.Length;

        while (start > 0 && IsNameByte(before[start - 1]))
        {
            start--;
        }

        var name = before[start..];
        return name.Length > Xmlns.Length && name.StartsWith(Xmlns) ? name[Xmlns.Length..] : default;
    }

    /// <summary>The number the first <c>prefix:part</c> of <paramref name="packet"/> that gives one gives, as an attribute or an element; 0 when none does.</summary>
    private static int Property(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> prefix)
    {
        var from = 0;

        while (packet[from..].IndexOf(prefix) is var found and >= 0)
        {
            var at = from + found;
            from = at + prefix.Length;
            var after = packet[from..];

            // The prefix as a whole name, then ":part" as a whole local name.
            if ((at > 0 && IsNameByte(packet[at - 1])) || !after.StartsWith(":part"u8) || after is [_, _, _, _, _, var next, ..] && IsNameByte(next))
            {
                continue;
            }

            after = after[5..];
            var value = at > 0 && packet[at - 1] == '<' ? ElementValue(after) : AttributeValue(after);

            if (value > 0)
            {
                return value;
            }
        }

        return 0;
    }

    /// <summary>The number <c>="1"</c> gives after an attribute's name, or 0.</summary>
    private static int AttributeValue(ReadOnlySpan<byte> after)
    {
        after = after.TrimStart(Spaces);

        if (after is not [(byte)'=', ..])
        {
            return 0;
        }

        after = after[1..].TrimStart(Spaces);

        if (after is not [(byte)'"' or (byte)'\'', ..])
        {
            return 0;
        }

        var quote = after[0];
        after = after[1..];
        var end = after.IndexOf(quote);
        return end < 0 ? 0 : Number(after[..end]);
    }

    /// <summary>The number an element's text gives, from its start tag's <c>&gt;</c> to the next <c>&lt;</c>, or 0.</summary>
    private static int ElementValue(ReadOnlySpan<byte> after)
    {
        after = after.TrimStart(Spaces);

        if (after is not [(byte)'>', ..])
        {
            return 0;
        }

        after = after[1..];
        var end = after.IndexOf((byte)'<');
        return end < 0 ? 0 : Number(after[..end]);
    }

    /// <summary>A part number: one to four digits between white space; 0 otherwise.</summary>
    private static int Number(ReadOnlySpan<byte> text)
    {
        text = text.Trim(Spaces);

        if (text.IsEmpty || text.Length > 4)
        {
            return 0;
        }

        var value = 0;

        foreach (var digit in text)
        {
            if (digit is < (byte)'0' or > (byte)'9')
            {
                return 0;
            }

            value = (value * 10) + (digit - '0');
        }

        return value;
    }

    /// <summary>Whether <paramref name="value"/> may stand in an XML name: an ASCII letter or digit, <c>-</c>, <c>_</c>, <c>.</c>, <c>:</c>, or a byte past ASCII.</summary>
    private static bool IsNameByte(byte value) =>
        value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9'
            or (byte)'-' or (byte)'_' or (byte)'.' or (byte)':' or >= 0x80;
}
