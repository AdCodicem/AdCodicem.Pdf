using System.Text;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// Writes XMP packets (ISO 16684-1): a new one, for a document that has none, or a packet read from the file with some of its
/// properties taken out and a description of the library's added before the end of its <c>rdf:RDF</c> element.
/// </summary>
/// <remarks>
/// A packet written new is UTF-8, inside the <c>xpacket</c> wrapper, followed by 2,048 bytes of padding so that a later
/// writer can edit it in place. A description gives its properties in the order of <see cref="XmpProperty"/>, and
/// declares the namespaces it uses itself, <c>rdf</c> among them: the packet it goes into may bind those prefixes to other
/// namespaces, or bind <c>rdf</c>'s namespace to another prefix. Nothing is written that the caller or the document did not
/// give: no identifier, no date, no tool name.
/// </remarks>
internal static class XmpPacketWriter
{
    /// <summary>The bytes of padding a new packet carries before its trailer.</summary>
    public const int Padding = 2048;

    /// <summary>
    /// Determines whether <paramref name="text"/> can stand in XML 1.0: no control character but a tab, a line feed and a
    /// carriage return, no half of a surrogate pair alone, no U+FFFE or U+FFFF (XML 1.0, 2.2).
    /// </summary>
    public static bool IsRepresentable(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if ((c < 0x20 && c is not ('\t' or '\n' or '\r')) || char.IsSurrogate(c) || c is '￾' or '￿')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes a new packet holding <paramref name="values"/>.</summary>
    public static byte[] Create(IReadOnlyList<XmpEdit> values)
    {
        var text = new StringBuilder();
        _ = text.Append("<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n")
            .Append("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n")
            .Append("  <rdf:RDF xmlns:rdf=\"").Append(XmpPropertyInfo.Rdf).Append("\">\n");
        AppendDescription(text, string.Empty, values, "    ", "    ", string.Empty, declareRdf: false);
        _ = text.Append("  </rdf:RDF>\n</x:xmpmeta>\n");

        // The padding: lines of 63 spaces and a line feed, 2,048 bytes in all.
        for (var line = 0; line < Padding / 64; line++)
        {
            _ = text.Append(' ', 63).Append('\n');
        }

        _ = text.Append("<?xpacket end=\"w\"?>");
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text.ToString());
    }

    /// <summary>
    /// Writes <paramref name="packet"/> again, the text at <paramref name="removed"/> taken out and a description holding
    /// <paramref name="values"/> inserted before its <c>rdf:RDF</c> end tag, in the packet's own encoding.
    /// </summary>
    /// <remarks>
    /// A value replaces only what <paramref name="packet"/> read of its property: a language alternative keeps the items in
    /// other languages than <c>x-default</c> the packet held it with, the value written as its <c>x-default</c> item — an item
    /// that held the value replaced, a language's copy of it or the item read as it, taking the new one —, unless the value
    /// stands for the whole property (<see cref="XmpEdit.Whole"/>), and an ordered
    /// array the packet held as more than one item is written item by item, the value split at each <c>"; "</c>, as the
    /// reader joins them — an item that held <c>"; "</c> itself is split there too, which the joined value cannot tell —; one
    /// the packet held as one item, or did not hold as an array, is written as one.
    /// </remarks>
    /// <param name="packet">The packet read from the file.</param>
    /// <param name="removed">Places in its text, none overlapping another, each before <see cref="XmpPacket.InsertAt"/>.</param>
    /// <param name="values">The properties of the description inserted; none inserts none.</param>
    public static byte[] Edit(XmpPacket packet, IReadOnlyList<XmpSpan> removed, IReadOnlyList<XmpEdit> values)
    {
        var spans = new List<XmpSpan>(removed);
        spans.Sort(static (left, right) => left.Start.CompareTo(right.Start));

        var source = packet.Text;
        var text = new StringBuilder(source.Length + 512);
        var at = 0;

        foreach (var span in spans)
        {
            _ = text.Append(source, at, span.Start - at);
            at = span.End;
        }

        _ = text.Append(source, at, packet.InsertAt - at);

        if (values.Count > 0)
        {
            // The description goes where the end tag stood, after the white space that indents it, and the end tag on a line
            // of its own after it, indented as it was.
            var lineStart = packet.InsertAt;

            while (lineStart > 0 && source[lineStart - 1] is ' ' or '\t')
            {
                lineStart--;
            }

            var lineIndent = source[lineStart..packet.InsertAt];
            AppendDescription(text, packet.About, values, "  ", lineIndent + "  ", lineIndent, declareRdf: true, packet);
        }

        _ = text.Append(source, packet.InsertAt, source.Length - packet.InsertAt);

        var body = packet.Encoding.GetBytes(text.ToString());

        if (!packet.ByteOrderMark)
        {
            return body;
        }

        var mark = packet.Encoding.Preamble;
        var bytes = new byte[mark.Length + body.Length];
        mark.CopyTo(bytes);
        body.CopyTo(bytes, mark.Length);
        return bytes;
    }

    /// <summary>
    /// Appends a description: <paramref name="open"/> before its start tag, each property on a line of its own indented
    /// past <paramref name="indent"/>, its end tag after <paramref name="indent"/>, then a line feed and <paramref name="close"/>;
    /// an array keeping what <paramref name="source"/>, the packet edited, read of its items (<see cref="Edit"/>).
    /// </summary>
    private static void AppendDescription(
        StringBuilder text,
        string about,
        IReadOnlyList<XmpEdit> values,
        string open,
        string indent,
        string close,
        bool declareRdf,
        XmpPacket? source = null)
    {
        _ = text.Append(open).Append("<rdf:Description rdf:about=\"");
        AppendEscaped(text, about, attribute: true);
        _ = text.Append('"');

        if (declareRdf)
        {
            _ = text.Append(" xmlns:rdf=\"").Append(XmpPropertyInfo.Rdf).Append('"');
        }

        foreach (var (prefix, ns) in (ReadOnlySpan<(string, string)>)[("dc", XmpPropertyInfo.DublinCore), ("pdf", XmpPropertyInfo.AdobePdf), ("xmp", XmpPropertyInfo.XmpBasic)])
        {
            foreach (var (info, _, _) in values)
            {
                if (info.Prefix == prefix)
                {
                    _ = text.Append(" xmlns:").Append(prefix).Append("=\"").Append(ns).Append('"');
                    break;
                }
            }
        }

        _ = text.Append(">\n");

        foreach (var (info, value, whole) in values)
        {
            _ = text.Append(indent).Append("  <").Append(info.QualifiedName).Append('>');

            switch (info.Form)
            {
                case XmpValueForm.LanguageAlternative:
                    _ = text.Append("<rdf:Alt><rdf:li xml:lang=\"x-default\">");
                    AppendEscaped(text, value, attribute: false);
                    _ = text.Append("</rdf:li>");

                    // An item that held the value replaced — a language's copy of the x-default item, or the item read as
                    // the value where there is no x-default item — takes the new one, as XMPCore's SetLocalizedText does.
                    var replaced = source?.ValueOf(info.Property);

                    foreach (var (language, item) in (whole ? null : source?.OtherLanguagesOf(info.Property)) ?? [])
                    {
                        _ = text.Append("<rdf:li");

                        if (language.Length > 0)
                        {
                            _ = text.Append(" xml:lang=\"");
                            AppendEscaped(text, language, attribute: true);
                            _ = text.Append('"');
                        }

                        _ = text.Append('>');
                        AppendEscaped(text, item == replaced ? value : item, attribute: false);
                        _ = text.Append("</rdf:li>");
                    }

                    _ = text.Append("</rdf:Alt>");
                    break;
                case XmpValueForm.OrderedArray:
                    _ = text.Append("<rdf:Seq>");

                    if (source?.ItemCountOf(info.Property) > 1)
                    {
                        foreach (var item in value.Split("; "))
                        {
                            _ = text.Append("<rdf:li>");
                            AppendEscaped(text, item, attribute: false);
                            _ = text.Append("</rdf:li>");
                        }
                    }
                    else
                    {
                        _ = text.Append("<rdf:li>");
                        AppendEscaped(text, value, attribute: false);
                        _ = text.Append("</rdf:li>");
                    }

                    _ = text.Append("</rdf:Seq>");
                    break;
                default:
                    AppendEscaped(text, value, attribute: false);
                    break;
            }

            _ = text.Append("</").Append(info.QualifiedName).Append(">\n");
        }

        _ = text.Append(indent).Append("</rdf:Description>\n").Append(close);
    }

    /// <summary>
    /// Appends <paramref name="value"/> escaped: the markup characters as entities, a carriage return as a character
    /// reference, which a reader would otherwise read as a line feed (XML 1.0, 2.11), and white space in an attribute,
    /// which a reader would otherwise read as a space (3.3.3).
    /// </summary>
    private static void AppendEscaped(StringBuilder text, string value, bool attribute)
    {
        foreach (var c in value)
        {
            _ = c switch
            {
                '&' => text.Append("&amp;"),
                '<' => text.Append("&lt;"),
                '>' => text.Append("&gt;"),
                '\r' => text.Append("&#xD;"),
                '"' when attribute => text.Append("&quot;"),
                '\n' when attribute => text.Append("&#xA;"),
                '\t' when attribute => text.Append("&#x9;"),
                _ => text.Append(c),
            };
        }
    }
}
