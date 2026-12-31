using System.Text;
using System.Xml;
using AdCodicem.Pdf.Diagnostics;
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
    /// <param name="value">The value.</param>
    /// <param name="guards">What is told of a guard its decoding reaches.</param>
    /// <param name="decoded">How many bytes decoding it produced, whatever is left of them.</param>
    public static string? Read(PdfObject? value, PdfDiagnostics guards, out long decoded)
    {
        decoded = 0;
        var markup = value switch
        {
            PdfString text => text.ToText(),
            PdfStream stream => new PdfString(ConformanceClaims.DecodeWeighed(stream, out _, out decoded, guards)).ToText(),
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

            var paragraphs = 0;
            var isParted = false;

            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        _ = (isParted ? read.Append(' ') : read).Append(reader.Value);
                        isParted = false;
                        break;
                    case XmlNodeType.Whitespace when paragraphs > 0 && read.Length > 0 && read[^1] != '\n':
                        // Between two spans it is a space of the text, a line of the markup too; between two paragraphs, how the markup is laid out.
                        isParted = true;
                        break;
                    case XmlNodeType.Element when reader.LocalName == "p" && !reader.IsEmptyElement:
                        paragraphs++;
                        break;
                    case XmlNodeType.EndElement when reader.LocalName == "p":
                        paragraphs--;
                        End();
                        break;
                    case XmlNodeType.Element when reader.LocalName is "br" or "p":
                        End();
                        break;
                }
            }

            void End()
            {
                isParted = false;
                _ = read.Length > 0 ? read.Append('\n') : read;
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return read.ToString().TrimEnd('\n');
    }
}
