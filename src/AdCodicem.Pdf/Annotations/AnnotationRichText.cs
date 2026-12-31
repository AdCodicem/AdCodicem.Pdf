using System.Text;
using System.Xml;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Reads the text of an annotation's rich text, which is XHTML (ISO 32000-2, 12.7.4.4), and nothing of its looks.</summary>
internal static class AnnotationRichText
{
    private static readonly XmlReaderSettings Settings = new()
    {
        // No entity but XML's own, and nothing of another file: what is read is no longer than what is written.
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,

        // Some producers write the paragraphs with no body around them.
        ConformanceLevel = ConformanceLevel.Fragment,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        CheckCharacters = false,
    };

    /// <summary>Gives the text of <paramref name="value"/>, a string or a stream, a line for each paragraph; null where it is not well-formed XML.</summary>
    public static string? Read(PdfObject? value)
    {
        var markup = value switch
        {
            PdfString text => text.ToText(),
            PdfStream stream => new PdfString(ConformanceClaims.Decode(stream, out _)).ToText(),
            _ => null,
        };

        if (string.IsNullOrEmpty(markup))
        {
            return null;
        }

        var read = new StringBuilder();

        try
        {
            using var reader = XmlReader.Create(new StringReader(markup), Settings);

            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        _ = read.Append(reader.Value);
                        break;
                    case XmlNodeType.Whitespace when read.Length > 0 && read[^1] != '\n':
                        // Between two spans it is a space of the text; between two paragraphs, how the markup is laid out.
                        _ = read.Append(reader.Value.Contains('\n', StringComparison.Ordinal) ? string.Empty : reader.Value);
                        break;
                    case XmlNodeType.EndElement when reader.LocalName == "p" && read.Length > 0:
                    case XmlNodeType.Element when reader.LocalName == "br":
                        _ = read.Append('\n');
                        break;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return read.ToString().TrimEnd('\n');
    }
}
