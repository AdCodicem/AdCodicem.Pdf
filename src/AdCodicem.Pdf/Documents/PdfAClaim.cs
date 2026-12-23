using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The part of PDF/A a document claims: the <c>pdfaid:part</c> property of the XMP packet its catalog's <c>/Metadata</c>
/// holds (ISO 19005-1, 6.7.11), which a save reads to keep a PDF/A-1 document on a classic table (M03, *Cross-reference
/// output*); and, read the same way under another namespace, the part of PDF/UA it claims (<c>pdfuaid:part</c>).
/// </summary>
/// <remarks>
/// <para>
/// The packet comes from the file, hence is hostile, and is often not well-formed XML — control characters, Latin-1 bytes,
/// entities HTML defines, a NUL where the <c>xpacket</c> instruction wants a byte order mark —, which veraPDF reads past. The
/// claim is ASCII, so it is found by a scan of the packet's bytes rather than by an XML parser, in two passes each linear
/// whatever the packet holds: the prefixes bound to the PDF/A identification namespace
/// (<c>xmlns:p="http://www.aiim.org/pdfa/ns/id/"</c>), then each <c>:part</c> under one of them, as an attribute
/// (<c>p:part="1"</c>) or an element (<c>&lt;p:part&gt;1&lt;</c>), whose start tag may declare namespaces, as pikepdf
/// declares the property's own, the forms producers write, the first giving a number
/// counting. Other forms RDF allows read as no claim: a default namespace, an element with other attributes, character
/// references, CDATA, UTF-32, and UTF-16 without a byte order mark that begins with white space. A claim missed so
/// misses <see cref="PdfDiagnosticCode.WriteConformanceLost"/> when the caller asks for streams: left to
/// <see cref="PdfCrossReferenceFormat.Auto"/>, a PDF/A-1 file, which has no cross-reference stream, gets a table all the same. Nothing is expanded or fetched, and nothing is allocated past the decoded packet but for a UTF-16 one, read
/// through the low byte of each code unit. A claim in a comment, out of its binding's scope, or under a prefix its element
/// binds again to another namespace, counts all the same: it keeps a document on a classic table, which every reader reads,
/// and reports <see cref="PdfDiagnosticCode.WriteConformanceLost"/> where the caller asks for streams.
/// A claim missed also lets a file be pinned on a page, or attached, where it would be refused (<see cref="PdfAttachmentCollection"/>).
/// </para>
/// <para>
/// The packet is decoded under the document's limits, which bound it. A limit reached under
/// <see cref="PdfReaderOptions.ThrowOnLimit"/> is not the save's to throw: the claim is read as absent.
/// </para>
/// </remarks>
internal static class PdfAClaim
{
    /// <summary>The distinct prefixes bound to the namespace the scan follows: 16.</summary>
    /// <remarks>
    /// An internal bound: a packet binds the namespace once in each <c>rdf:Description</c> that uses it, under one prefix or a
    /// few; only a packet written to slow the scan binds more, and the claim under them is then read as absent.
    /// </remarks>
    private const int MaxBindings = 16;

    /// <summary>The longest prefix the scan follows: 64 bytes.</summary>
    /// <remarks>An internal bound: producers write <c>pdfaid</c>, or a few letters; a longer prefix is read as no binding.</remarks>
    private const int MaxPrefixLength = 64;

    /// <summary>The longest run of namespace declarations read past in a <c>part</c> element's start tag: 1,024 bytes.</summary>
    /// <remarks>
    /// An internal bound: it keeps what a match reads bounded whatever quotes the packet nests, a declaration's value being
    /// able to hold other <c>:part</c>s. A producer declares the property's own namespace there, in some fifty bytes; a longer
    /// run is read as no claim.
    /// </remarks>
    private const int MaxDeclarationsLength = 1024;

    /// <summary>Gets the PDF/A identification namespace.</summary>
    internal static ReadOnlySpan<byte> PdfANamespace => "http://www.aiim.org/pdfa/ns/id/"u8;

    /// <summary>Gets the PDF/UA identification namespace (ISO 14289-1, 5), whose <c>pdfuaid:part</c> reads alike.</summary>
    internal static ReadOnlySpan<byte> PdfUANamespace => "http://www.aiim.org/pdfua/ns/id/"u8;

    private static ReadOnlySpan<byte> Xmlns => "xmlns:"u8;

    private static ReadOnlySpan<byte> Spaces => " \t\r\n"u8;

    /// <summary>Returns the part of PDF/A <paramref name="catalog"/>'s metadata claims, or 0 when it claims none.</summary>
    public static int Part(PdfDictionary catalog) => Part(catalog, PdfANamespace);

    /// <summary>
    /// Returns the part the XMP packet <paramref name="catalog"/>'s <c>/Metadata</c> holds claims under the identification
    /// schema <paramref name="schema"/> — <see cref="PdfANamespace"/> or <see cref="PdfUANamespace"/> —, or 0 when it claims none.
    /// </summary>
    public static int Part(PdfDictionary catalog, ReadOnlySpan<byte> schema)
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

        return Part(packet.Span, schema);
    }

    /// <summary>Returns the part of PDF/A the XMP packet <paramref name="packet"/> claims, or 0 when it claims none.</summary>
    internal static int Part(ReadOnlySpan<byte> packet) => Part(packet, PdfANamespace);

    /// <summary>
    /// Returns the part the XMP packet <paramref name="packet"/> claims under the identification schema
    /// <paramref name="schema"/> — <see cref="PdfANamespace"/> or <see cref="PdfUANamespace"/> —, or 0 when it claims none.
    /// </summary>
    internal static int Part(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> schema)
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

            return Scan(low, schema);
        }

        return Scan(packet, schema);
    }

    private static int Scan(ReadOnlySpan<byte> packet, ReadOnlySpan<byte> schema)
    {
        // The prefixes, kept as places in the packet.
        Span<int> starts = stackalloc int[MaxBindings];
        Span<int> lengths = stackalloc int[MaxBindings];
        var bindings = 0;
        var from = 0;

        while (bindings < MaxBindings && packet[from..].IndexOf(schema) is var found and >= 0)
        {
            var at = from + found;
            from = at + schema.Length;

            // The namespace whole: the quote that opens it closes it right after.
            if (at == 0 || packet[at - 1] is not ((byte)'"' or (byte)'\'') || from >= packet.Length || packet[from] != packet[at - 1])
            {
                continue;
            }

            if (BoundPrefix(packet[..(at - 1)], out var start) is var length and > 0
                && Find(packet, starts[..bindings], lengths[..bindings], packet.Slice(start, length)) < 0)
            {
                starts[bindings] = start;
                lengths[bindings] = length;
                bindings++;
            }
        }

        if (bindings == 0)
        {
            return 0;
        }

        from = 0;

        while (packet[from..].IndexOf(":part"u8) is var found and >= 0)
        {
            var colon = from + found;
            from = colon + 5;

            // "part" as a whole local name, after a prefix — a name with no colon — read back over a bounded number of bytes.
            if (from < packet.Length && IsNameByte(packet[from]))
            {
                continue;
            }

            var start = colon;

            while (start > 0 && colon - start <= MaxPrefixLength && IsNameByte(packet[start - 1]) && packet[start - 1] != ':')
            {
                start--;
            }

            if (start == colon || (start > 0 && IsNameByte(packet[start - 1]))
                || Find(packet, starts[..bindings], lengths[..bindings], packet[start..colon]) < 0)
            {
                continue;
            }

            var after = packet[from..];
            var value = start > 0 && packet[start - 1] == '<' ? ElementValue(after) : AttributeValue(after);

            if (value > 0)
            {
                return value;
            }
        }

        return 0;
    }

    /// <summary>Where <paramref name="name"/> stands among the prefixes kept as places in <paramref name="packet"/>, or -1.</summary>
    private static int Find(ReadOnlySpan<byte> packet, ReadOnlySpan<int> starts, ReadOnlySpan<int> lengths, ReadOnlySpan<byte> name)
    {
        for (var i = 0; i < starts.Length; i++)
        {
            if (lengths[i] == name.Length && packet.Slice(starts[i], lengths[i]).SequenceEqual(name))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The length of the prefix an <c>xmlns:prefix=</c> ending <paramref name="before"/> binds, and where it starts; 0 when
    /// none does, or one longer than <see cref="MaxPrefixLength"/>.
    /// </summary>
    private static int BoundPrefix(ReadOnlySpan<byte> before, out int start)
    {
        start = 0;
        before = before.TrimEnd(Spaces);

        if (before is not [.., (byte)'='])
        {
            return 0;
        }

        before = before[..^1].TrimEnd(Spaces);
        var end = before.Length;
        var name = end;

        // A bounded walk: a name longer than any prefix the scan follows is not one.
        while (name > 0 && end - name <= MaxPrefixLength + Xmlns.Length && IsNameByte(before[name - 1]))
        {
            name--;
        }

        var length = end - name - Xmlns.Length;

        if (length <= 0 || length > MaxPrefixLength || (name > 0 && IsNameByte(before[name - 1])) || !before[name..].StartsWith(Xmlns)
            || before[(name + Xmlns.Length)..end].Contains((byte)':'))
        {
            return 0;
        }

        start = name + Xmlns.Length;
        return length;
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
        return after is [(byte)'"' or (byte)'\'', ..] ? Number(after[1..], after[0]) : 0;
    }

    /// <summary>
    /// The number an element's text gives, after its start tag's <c>&gt;</c> and up to a <c>&lt;</c>, or 0: the start tag
    /// holding nothing after the name but namespace declarations.
    /// </summary>
    private static int ElementValue(ReadOnlySpan<byte> after)
    {
        after = after[DeclarationsLength(after)..].TrimStart(Spaces);
        return after is [(byte)'>', ..] ? Number(after[1..], (byte)'<') : 0;
    }

    /// <summary>
    /// The length of the namespace declarations — white space, <c>xmlns</c> or <c>xmlns:prefix</c>, <c>=</c>, a quoted
    /// value — <paramref name="tag"/> begins with, those that end within <see cref="MaxDeclarationsLength"/> bytes.
    /// </summary>
    private static int DeclarationsLength(ReadOnlySpan<byte> tag)
    {
        tag = tag[..Math.Min(tag.Length, MaxDeclarationsLength)];
        var length = 0;

        while (true)
        {
            var rest = tag[length..];
            var name = rest.TrimStart(Spaces);

            if (name.Length == rest.Length || !name.StartsWith(Xmlns[..^1]))
            {
                return length;
            }

            var end = Xmlns.Length - 1;

            if (end < name.Length && name[end] == ':')
            {
                while (end < name.Length && IsNameByte(name[end]))
                {
                    end++;
                }
            }

            var value = name[end..].TrimStart(Spaces);

            if (value is not [(byte)'=', ..] || value[1..].TrimStart(Spaces) is not [(byte)'"' or (byte)'\'', ..] quoted
                || quoted[1..].IndexOf(quoted[0]) is not (var close and >= 0))
            {
                return length;
            }

            length = tag.Length - quoted.Length + close + 2;
        }
    }

    /// <summary>
    /// A part number at the start of <paramref name="text"/>: white space, one to four digits, white space, then
    /// <paramref name="end"/>; 0 otherwise. Each step reads what it takes and stops: a value is never searched for its end,
    /// which keeps the scan linear.
    /// </summary>
    private static int Number(ReadOnlySpan<byte> text, byte end)
    {
        text = text.TrimStart(Spaces);
        var value = 0;
        var digits = 0;

        while (digits < text.Length && digits < 5 && text[digits] is >= (byte)'0' and <= (byte)'9')
        {
            value = (value * 10) + (text[digits] - '0');
            digits++;
        }

        if (digits is 0 or > 4)
        {
            return 0;
        }

        text = text[digits..].TrimStart(Spaces);
        return text is [var next, ..] && next == end ? value : 0;
    }

    /// <summary>Whether <paramref name="value"/> may stand in an XML name: an ASCII letter or digit, <c>-</c>, <c>_</c>, <c>.</c>, <c>:</c>, or a byte past ASCII.</summary>
    private static bool IsNameByte(byte value) =>
        value is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9'
            or (byte)'-' or (byte)'_' or (byte)'.' or (byte)':' or >= 0x80;
}
