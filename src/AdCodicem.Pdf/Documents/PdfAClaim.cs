using System.Globalization;
using System.Xml;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The part of PDF/A a document claims: the <c>pdfaid:part</c> property of the XMP packet its catalog's <c>/Metadata</c>
/// holds (ISO 19005-1, 6.7.11), which a save reads to keep a PDF/A-1 document on a classic table (M03, *Cross-reference
/// output*).
/// </summary>
/// <remarks>
/// The packet comes from the file, hence is hostile: it is decoded under the document's limits, and read with
/// <see cref="XmlReader"/> with DTDs prohibited and no resolver, so that neither an entity's expansion nor an external
/// resource is read (M03, *Traps*). The property is read as an attribute of an element or as an element of its own, the two
/// forms RDF gives it, the first met counting, whatever follows it: a packet broken past the claim keeps the document on a
/// classic table, which every reader reads. A packet that breaks before it — a DTD among the ways — claims nothing.
/// </remarks>
internal static class PdfAClaim
{
    private const string Namespace = "http://www.aiim.org/pdfa/ns/id/";

    /// <summary>Returns the part of PDF/A <paramref name="catalog"/>'s metadata claims, or 0 when it claims none.</summary>
    /// <exception cref="PdfLimitExceededException">
    /// Decoding the metadata reached one of the document's limits, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    public static int Part(PdfDictionary catalog)
    {
        if (catalog.Get(PdfName.Metadata) is not PdfStream metadata)
        {
            return 0;
        }

        // What decoding meets is the document's to report, once, when a caller decodes the stream: a save reports its own.
        var packet = metadata.Decode(new PdfDiagnostics());
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            CloseInput = true,
        };

        // ImageMagick puts a NUL in the xpacket instruction's begin attribute, where XMP wants a byte order mark or nothing:
        // the one character the reader refuses whatever its settings, read as a space.
        var bytes = packet.ToArray();
        bytes.AsSpan().Replace((byte)0, (byte)' ');

        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), settings);

            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.LocalName == "part" && reader.NamespaceURI == Namespace)
                {
                    return Parse(reader.ReadElementContentAsString());
                }

                if (reader.GetAttribute("part", Namespace) is { } attribute)
                {
                    return Parse(attribute);
                }
            }
        }
        catch (XmlException)
        {
            // A packet that breaks before the property is met claims nothing.
        }

        return 0;
    }

    private static int Parse(string text) =>
        int.TryParse(text.AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var part) ? part : 0;
}
