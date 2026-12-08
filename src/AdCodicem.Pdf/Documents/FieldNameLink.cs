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
    /// Makes the fully qualified name: the partial names from the root down, joined by periods, an empty one included
    /// (ISO 32000-1, 12.7.3.2); null when no link holds a string, or when the strings' bytes and the periods would take more
    /// than <paramref name="most"/> — a name longer than the file it is read from, which only a partial name several
    /// ancestors share can make, is not made.
    /// </summary>
    /// <param name="most">The most bytes the name's strings and periods may take: the file's length.</param>
    public string? ToQualifiedName(long most)
    {
        // Weighed before anything is decoded: a string decodes to no more characters than it has bytes.
        long bytes = -1;

        for (var link = this; link is not null; link = link.Parent)
        {
            if (link.Partial is { } partial && (bytes += partial.Length + 1) > most)
            {
                return null;
            }
        }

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
