using System.Text;
using System.Xml;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// Reads an XMP packet from a metadata stream's decoded bytes (ISO 16684-1): the nine properties of <see cref="XmpProperty"/>,
/// and where a description can be inserted — or tells why it cannot.
/// </summary>
/// <remarks>
/// <para>
/// The packet comes from the file, hence hostile (invariant 4). It is read with <see cref="XmlReader"/>, a document type
/// declaration refused — so no entity is declared, none expanded and none fetched: a billion-laughs packet and one with an
/// external entity are malformed —, no resolver, and no more characters than the text holds. The text is bounded by the
/// stream's own decoding bound, <see cref="Documents.PdfReaderLimits.MaxDecodedStreamLength"/>, which a valid file may reach
/// and whose guard reports it; nothing here allocates past a multiple of it, and the reading loops end with the text,
/// whatever its nesting, without recursion.
/// </para>
/// <para>
/// Its bytes are UTF-8, UTF-16 or UTF-32 as their byte order mark says, UTF-16 without one when they start with
/// <c>&lt;</c> on two bytes, UTF-8 otherwise; a byte sequence the encoding does not hold makes the packet malformed. The
/// places it gives are offsets in the decoded text, which <see cref="XmlReader"/>'s line and column give, lines broken at
/// a carriage return, a line feed or the two, as XML breaks them (XML 1.0, 2.11).
/// </para>
/// </remarks>
internal static class XmpPacketReader
{
    /// <summary>The namespace <see cref="XmlReader"/> gives <c>xmlns</c> and every <c>xmlns:</c> attribute.</summary>
    private const string NamespaceDeclarations = "http://www.w3.org/2000/xmlns/";

    /// <summary>Reads <paramref name="bytes"/>; null with <paramref name="reason"/> when it is no packet the library can add to.</summary>
    public static XmpPacket? Read(ReadOnlySpan<byte> bytes, out string reason)
    {
        if (!TryDecode(bytes, out var text, out var encoding, out var byteOrderMark))
        {
            reason = "its bytes are not text in the encoding they announce";
            return null;
        }

        var packet = new XmpPacket(text, encoding, byteOrderMark);

        try
        {
            using var reader = XmlReader.Create(new StringReader(text), Settings(text.Length));
            Walk(reader, packet, LineStarts(text));
        }
        catch (XmlException exception)
        {
            // The exception's message follows the culture: the reason names its place alone.
            reason = string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"it is not well-formed XML, or declares a document type, which is refused (line {exception.LineNumber}, column {exception.LinePosition})");
            return null;
        }

        if (packet.InsertAt < 0)
        {
            reason = "it holds no rdf:RDF element with an end tag to add a description to";
            return null;
        }

        reason = string.Empty;
        return packet;
    }

    /// <summary>The reader's settings: no document type declaration, no resolver, no more characters than the text holds.</summary>
    internal static XmlReaderSettings Settings(int length) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        // Unreachable under DtdProcessing.Prohibit, which lets no entity be declared — the predefined ones and character
        // references do not count —, and kept as defense in depth: an internal constant no valid packet reaches (ADR 34).
        MaxCharactersFromEntities = 1024,
        MaxCharactersInDocument = Math.Max(1, length),
        // The default, set so that no tolerance drops it: a reference to a lone surrogate is refused, so no value reaches
        // PdfString.FromText, which refuses one (MetadataPlanner).
        CheckCharacters = true,
        CloseInput = true,
    };

    private static bool TryDecode(ReadOnlySpan<byte> bytes, out string text, out Encoding encoding, out bool byteOrderMark)
    {
        var skip = 0;
        byteOrderMark = true;

        switch (bytes)
        {
            case [0x00, 0x00, 0xFE, 0xFF, ..]:
                encoding = new UTF32Encoding(bigEndian: true, byteOrderMark: true, throwOnInvalidCharacters: true);
                skip = 4;
                break;
            case [0xFF, 0xFE, 0x00, 0x00, ..]:
                encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: true, throwOnInvalidCharacters: true);
                skip = 4;
                break;
            case [0xEF, 0xBB, 0xBF, ..]:
                encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
                skip = 3;
                break;
            case [0xFE, 0xFF, ..]:
                encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
                skip = 2;
                break;
            case [0xFF, 0xFE, ..]:
                encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
                skip = 2;
                break;
            case [0x00, 0x3C, ..]:
                encoding = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);
                byteOrderMark = false;
                break;
            case [0x3C, 0x00, ..]:
                encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
                byteOrderMark = false;
                break;
            default:
                encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                byteOrderMark = false;
                break;
        }

        try
        {
            text = encoding.GetString(bytes[skip..]);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    /// <summary>The offset at which each line of <paramref name="text"/> starts, as XML breaks lines.</summary>
    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                starts.Add(i + 1);
            }
            else if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts;
    }

    /// <summary>The offset in the text of where the reader stands — an element's or an attribute's name, a text's first character.</summary>
    private static int OffsetOf(XmlReader reader, List<int> lines)
    {
        var info = (IXmlLineInfo)reader;
        return lines[info.LineNumber - 1] + info.LinePosition - 1;
    }

    private static void Walk(XmlReader reader, XmpPacket packet, List<int> lines)
    {
        var rdfDepth = -1;
        var descriptionDepth = -1;
        var aboutRead = false;

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when rdfDepth == -1 && IsRdf(reader, "RDF"):
                    // An rdf:RDF written empty holds nothing and has no end tag to add a description before.
                    rdfDepth = reader.IsEmptyElement ? -2 : reader.Depth;
                    break;
                case XmlNodeType.Element when rdfDepth >= 0 && reader.Depth == rdfDepth + 1 && IsRdf(reader, "Description"):
                    var empty = reader.IsEmptyElement;
                    var depth = reader.Depth;
                    ReadAttributes(reader, packet, lines, ref aboutRead);
                    descriptionDepth = empty ? -1 : depth;
                    break;
                case XmlNodeType.Element when descriptionDepth >= 0 && reader.Depth == descriptionDepth + 1:
                    ReadPropertyElement(reader, packet, lines);
                    break;
                case XmlNodeType.EndElement when reader.Depth == descriptionDepth:
                    descriptionDepth = -1;
                    break;
                case XmlNodeType.EndElement when reader.Depth == rdfDepth:
                    // The end tag's name stands after "</".
                    packet.InsertAt = OffsetOf(reader, lines) - 2;
                    rdfDepth = -2;
                    break;
            }
        }
    }

    /// <summary>Whether <paramref name="ns"/> is the PDF/A or the PDF/UA identification namespace.</summary>
    private static bool IsClaim(string ns) => ns is XmpPropertyInfo.PdfAIdentification or XmpPropertyInfo.PdfUAIdentification;

    private static bool IsRdf(XmlReader reader, string name) =>
        reader.LocalName == name && reader.NamespaceURI == XmpPropertyInfo.Rdf;

    /// <summary>Reads a description's attributes: its <c>rdf:about</c>, and the properties written as attributes.</summary>
    private static void ReadAttributes(XmlReader reader, XmpPacket packet, List<int> lines, ref bool aboutRead)
    {
        while (reader.MoveToNextAttribute())
        {
            // Packets written before 2004 give an unqualified about, which RDF read then as rdf:about.
            if (!aboutRead && reader.LocalName == "about" && reader.NamespaceURI is XmpPropertyInfo.Rdf or "")
            {
                packet.About = reader.Value;
                aboutRead = true;
            }
            else if (XmpPropertyInfo.Find(reader.NamespaceURI, reader.LocalName) is { } info)
            {
                // Only simple values can be written as attributes (ISO 16684-1, 7.9.2.3): an array so written is no value.
                var value = info.Form is XmpValueForm.Text or XmpValueForm.Date ? reader.Value : null;
                packet.Record(info.Property, value, AttributeSpan(packet.Text, OffsetOf(reader, lines)));
            }
            else if (IsClaim(reader.NamespaceURI))
            {
                packet.RecordClaim(new XmpClaim(reader.NamespaceURI, reader.LocalName, reader.Value, AttributeSpan(packet.Text, OffsetOf(reader, lines))));
            }
        }

        _ = reader.MoveToElement();
    }

    /// <summary>An attribute's place: the white space before its name, through its value's closing quote.</summary>
    private static XmpSpan AttributeSpan(string text, int name)
    {
        var start = name;

        while (start > 0 && IsXmlSpace(text[start - 1]))
        {
            start--;
        }

        var equals = text.IndexOf('=', name);
        var open = equals + 1;

        while (IsXmlSpace(text[open]))
        {
            open++;
        }

        var close = text.IndexOf(text[open], open + 1);
        return new XmpSpan(start, close + 1);
    }

    /// <summary>The offset past the <c>&gt;</c> that closes the tag whose name starts at <paramref name="from"/>, quoted values skipped.</summary>
    private static int TagEnd(string text, int from)
    {
        var quote = '\0';

        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];

            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i + 1;
            }
        }

        return text.Length;
    }

    private static bool IsXmlSpace(char c) => c is ' ' or '\t' or '\r' or '\n';

    /// <summary>
    /// Reads one property element of a description through its end tag, recording it when it is one of the nine: text, or
    /// an <c>rdf:Alt</c>, <c>rdf:Seq</c> or <c>rdf:Bag</c> of text items; any other shape is held unread.
    /// </summary>
    private static void ReadPropertyElement(XmlReader reader, XmpPacket packet, List<int> lines)
    {
        var ns = reader.NamespaceURI;
        var name = reader.LocalName;
        var info = XmpPropertyInfo.Find(ns, name);
        var claim = info is null && IsClaim(ns);

        if (info is null && !claim)
        {
            Consume(reader);
            return;
        }

        var start = OffsetOf(reader, lines) - 1;
        var depth = reader.Depth;
        var form = ReadValue(reader, depth, out var value, out var languages, out var itemCount);
        var end = reader.NodeType == XmlNodeType.EndElement ? TagEnd(packet.Text, OffsetOf(reader, lines)) : TagEnd(packet.Text, start + 1);

        if (info is null)
        {
            // A claim is simple text (ISO 19005-1, 6.7.11; ISO 14289-1, 5): any other shape is held unread.
            packet.RecordClaim(new XmpClaim(ns, name, form == ReadForm.Text ? value : null, new XmpSpan(start, end)));
            return;
        }

        var readable = (info.Form, form) switch
        {
            (XmpValueForm.Text or XmpValueForm.Date, ReadForm.Text) => true,
            // FOP and early Distiller write a title, a creator or a description as simple text: its text is the value.
            (XmpValueForm.LanguageAlternative or XmpValueForm.OrderedArray, ReadForm.Container or ReadForm.Text) => true,
            _ => false,
        };
        packet.Record(info.Property, readable ? value : null, new XmpSpan(start, end));

        if (readable && form == ReadForm.Container)
        {
            packet.RecordItems(info.Property, info.Form == XmpValueForm.LanguageAlternative ? languages : null, itemCount);
        }
    }

    /// <summary>Reads past the element the reader stands on, through its end tag: the reader is left on that end tag.</summary>
    private static void Consume(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        var depth = reader.Depth;

        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
        }
    }

    private enum ReadForm
    {
        Unread,
        Text,
        Container,
    }

    /// <summary>
    /// Reads the content of the element at <paramref name="depth"/> through its end tag — or not at all when it is empty —,
    /// giving its text, or its container's value: the <c>x-default</c> item of an <c>rdf:Alt</c> or else its first, the
    /// items of an <c>rdf:Seq</c> or <c>rdf:Bag</c> joined by <c>"; "</c> —, with an <c>rdf:Alt</c>'s items in other languages
    /// than <c>x-default</c> in <paramref name="languages"/>, in their order, and the container's count of items.
    /// </summary>
    private static ReadForm ReadValue(XmlReader reader, int depth, out string? value, out List<XmpLanguageItem>? languages, out int itemCount)
    {
        value = null;
        languages = null;
        itemCount = 0;

        if (reader.IsEmptyElement)
        {
            var attributes = Qualified(reader, languageAllowed: true);
            value = attributes ? null : string.Empty;
            return attributes ? ReadForm.Unread : ReadForm.Text;
        }

        var unread = Qualified(reader, languageAllowed: true);
        var text = new StringBuilder();
        var textHasContent = false;
        var item = new StringBuilder();
        var items = new List<string>();
        string? defaultItem = null;
        string? container = null;
        string? itemLanguage = null;

        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            var level = reader.Depth - depth;

            switch (reader.NodeType)
            {
                case XmlNodeType.Element when level == 1 && container is null && !textHasContent
                    && reader.NamespaceURI == XmpPropertyInfo.Rdf && reader.LocalName is "Alt" or "Seq" or "Bag":
                    container = reader.LocalName;
                    unread |= Qualified(reader, languageAllowed: false);
                    break;
                case XmlNodeType.Element when level == 2 && container is not null && reader.NamespaceURI == XmpPropertyInfo.Rdf && reader.LocalName == "li":
                    itemLanguage = reader.XmlLang;
                    unread |= Qualified(reader, languageAllowed: true);
                    _ = item.Clear();

                    if (reader.IsEmptyElement)
                    {
                        AddItem(items, string.Empty, itemLanguage, ref defaultItem, ref languages);
                    }

                    break;
                case XmlNodeType.EndElement when level == 2:
                    AddItem(items, item.ToString(), itemLanguage, ref defaultItem, ref languages);
                    break;
                case XmlNodeType.EndElement:
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when level == 1:
                    _ = text.Append(reader.Value);
                    textHasContent |= reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace(reader.Value);
                    unread |= container is not null && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when level == 3:
                    _ = item.Append(reader.Value);
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    unread = true;
                    break;
                case XmlNodeType.Element:
                    unread = true;
                    break;
            }
        }

        if (unread)
        {
            return ReadForm.Unread;
        }

        if (container is null)
        {
            value = text.ToString();
            return ReadForm.Text;
        }

        value = container == "Alt" ? defaultItem ?? (items.Count > 0 ? items[0] : string.Empty) : string.Join("; ", items);
        languages = container == "Alt" ? languages : null;
        itemCount = items.Count;
        return ReadForm.Container;
    }

    private static void AddItem(List<string> items, string text, string? language, ref string? defaultItem, ref List<XmpLanguageItem>? languages)
    {
        items.Add(text);

        if (string.Equals(language, "x-default", StringComparison.OrdinalIgnoreCase))
        {
            // The first x-default item is the value; another is a repeat of it, which an edit of the value replaces too.
            defaultItem ??= text;
        }
        else
        {
            (languages ??= []).Add(new XmpLanguageItem(language ?? string.Empty, text));
        }
    }

    /// <summary>
    /// Whether the element has an attribute that makes its value more than its content: any but a namespace declaration,
    /// which is no attribute of the element (Namespaces in XML 1.0, 6.1) — pikepdf declares a property's namespace on the
    /// property —, and <c>xml:lang</c> where <paramref name="languageAllowed"/>.
    /// </summary>
    private static bool Qualified(XmlReader reader, bool languageAllowed)
    {
        var qualified = false;

        while (reader.MoveToNextAttribute())
        {
            qualified |= reader.NamespaceURI != NamespaceDeclarations && !(languageAllowed && reader.Name == "xml:lang");
        }

        _ = reader.MoveToElement();
        return qualified;
    }
}
