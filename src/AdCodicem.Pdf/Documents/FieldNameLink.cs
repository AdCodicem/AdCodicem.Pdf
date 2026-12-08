using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The partial name of a field, linked to those of the fields above it: a field's fully qualified name, kept as the walk
/// met it, whose text is made only when asked.
/// </summary>
/// <remarks>
/// A tree as deep as the file allows gives a link per entry of a field, never a string per field: each name made costs the
/// depth it is at, and is made each time it is asked, never kept.
/// </remarks>
/// <param name="partial">The field's <c>/T</c>, when it is a string; null otherwise.</param>
/// <param name="parent">The link of the nearest field above it with a <c>/T</c>, or null.</param>
internal sealed class FieldNameLink(PdfString? partial, FieldNameLink? parent)
{
    /// <summary>
    /// Gets the bytes the name's strings and the periods between them take, which bound the characters it decodes to: a
    /// string decodes to no more characters than it has bytes. Counted without decoding anything.
    /// </summary>
    public long Weight
    {
        get
        {
            long bytes = -1;

            for (var link = this; link is not null; link = link.Parent)
            {
                if (link.Partial is { } partial)
                {
                    bytes += partial.Length + 1;
                }
            }

            return Math.Max(bytes, 0);
        }
    }

    /// <summary>
    /// Makes the fully qualified name: the partial names from the root down, joined by periods, an empty one included
    /// (ISO 32000-1, 12.7.3.2); null when no link holds a string.
    /// </summary>
    public string? ToQualifiedName()
    {
        var parts = new List<string>();

        for (var link = this; link is not null; link = link.Parent)
        {
            if (link.Partial is { } text)
            {
                parts.Add(text.ToText());
            }
        }

        if (parts.Count == 0)
        {
            return null;
        }

        parts.Reverse();
        return string.Join('.', parts);
    }

    private PdfString? Partial => partial;

    private FieldNameLink? Parent => parent;
}
