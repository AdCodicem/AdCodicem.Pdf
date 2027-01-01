using System.Text;
using System.Xml;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Reads the text of an annotation's rich text, which is XHTML (ISO 32000-2, 12.7.4.4), and what its styles ask for where that is asked.</summary>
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

    /// <summary>How many bytes of markup are read whatever they hold, and weigh nothing against the guard: more than any annotation of a real document says.</summary>
    private const int FreeLength = 1 << 18;

    /// <summary>How many elements and attributes are read whatever they hold.</summary>
    private const int FreeNames = 256;

    /// <summary>What a byte of markup takes, in bytes, with room to spare: held as characters, read, and copied into the text.</summary>
    private const int ByteCost = 16;

    /// <summary>
    /// What an element or an attribute takes, in bytes, with room to spare: <see cref="XmlReader"/> keeps each element left open and each attribute of the
    /// element it reads, some 300 bytes for as few as three characters, and the names it met.
    /// </summary>
    private const int NameCost = 512;

    /// <summary>Gives the text of <paramref name="value"/>, a string or a stream, a line for each paragraph; null where it is not well-formed XML, or takes too much.</summary>
    /// <param name="value">The value.</param>
    /// <param name="guards">What is told of a guard its decoding reaches.</param>
    /// <param name="takes">Tells whether to read markup that takes so many bytes past what is read of any.</param>
    /// <param name="decoded">How many bytes decoding it produced, whatever is left of them; 0 where nothing encodes it.</param>
    /// <param name="isIllFormed">Whether what the file holds, no guard having cut it, is not well-formed XML.</param>
    /// <param name="looks">Is added the style of each part of the text; null to read the text alone.</param>
    public static string? Read(PdfObject value, PdfDiagnostics guards, Func<long, bool> takes, out long decoded, out bool isIllFormed, TextLooks? looks = null)
    {
        decoded = 0;
        isIllFormed = false;
        var reached = guards.LimitsReached;
        var held = value switch
        {
            PdfString text => text,
            PdfStream stream => new PdfString(ConformanceClaims.DecodeWeighed(stream, out _, out decoded, guards)),
            _ => null,
        };

        if (held is not { Length: > 0 } || (CostOf(held.Bytes.Span) is > 0 and var cost && !takes(cost)))
        {
            return null;
        }

        var read = new StringBuilder();

        try
        {
            using var reader = XmlReader.Create(new StringReader(held.ToText()), Settings);

            var styles = new Stack<DefaultStyle>();
            var paragraphs = 0;
            var isParted = false;

            while (reader.Read())
            {
                if (looks is not null)
                {
                    Look(reader, styles, looks);
                }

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
            isIllFormed = guards.LimitsReached == reached && value is not PdfStream { Data.CutByGuard: true };
            return null;
        }

        return read.ToString().TrimEnd('\n');
    }

    /// <summary>Follows the style of what <paramref name="reader"/> is at, that of each element left open on a stack, and adds that of a text that shows.</summary>
    private static void Look(XmlReader reader, Stack<DefaultStyle> styles, TextLooks looks)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.Element when !reader.IsEmptyElement:
                styles.TryPeek(out var around);
                var own = reader.LocalName switch
                {
                    "b" or "strong" => DefaultStyle.Read("font-weight:bold", around),
                    "i" or "em" => DefaultStyle.Read("font-style:italic", around),
                    "u" or "ins" => DefaultStyle.Read("text-decoration:underline", around),
                    "s" or "strike" or "del" => DefaultStyle.Read("text-decoration:line-through", around),
                    "sub" or "sup" => DefaultStyle.Read("vertical-align:super", around),
                    _ => around ?? DefaultStyle.Read([]),
                };
                styles.Push(reader.GetAttribute("style") is { } said ? DefaultStyle.Read(said, own) : own);
                break;
            case XmlNodeType.EndElement:
                _ = styles.Pop();
                break;
            case XmlNodeType.Text or XmlNodeType.CDATA when styles.TryPeek(out var style) && !string.IsNullOrWhiteSpace(reader.Value):
                looks.Add(style);
                break;
        }
    }

    /// <summary>
    /// Gives what reading <paramref name="markup"/> takes at most, past what is read of any. Each element has a <c>&lt;</c> and each attribute an <c>=</c>, whose byte every
    /// encoding of a text string writes: counted before any is read, since the reader takes all the attributes of an element at once.
    /// </summary>
    private static long CostOf(ReadOnlySpan<byte> markup)
    {
        var names = (long)markup.Count((byte)'<') + markup.Count((byte)'=');
        return (ByteCost * Math.Max(0L, markup.Length - FreeLength)) + (NameCost * Math.Max(0, names - FreeNames));
    }
}
