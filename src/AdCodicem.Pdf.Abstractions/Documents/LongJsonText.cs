using System.Text.Json;

namespace AdCodicem.Pdf.Documents;

/// <summary>Writes the texts of a file as JSON, however long: the writer takes no value of more than some 166 million characters at once, and holds what it is given.</summary>
internal static class LongJsonText
{
    /// <summary>How much of a text is given to the writer at once, in characters.</summary>
    private const int SegmentLength = 1 << 20;

    /// <summary>Writes the member <paramref name="name"/>, letting go of what is written of a long text as it goes.</summary>
    public static void Write(Utf8JsonWriter writer, string name, string text)
    {
        if (text.Length <= SegmentLength)
        {
            writer.WriteString(name, text);
            return;
        }

        writer.WritePropertyName(name);

        for (var at = 0; at < text.Length; at += SegmentLength)
        {
            writer.WriteStringValueSegment(text.AsSpan(at, Math.Min(SegmentLength, text.Length - at)), isFinalSegment: text.Length - at <= SegmentLength);
            writer.Flush();
        }
    }
}
