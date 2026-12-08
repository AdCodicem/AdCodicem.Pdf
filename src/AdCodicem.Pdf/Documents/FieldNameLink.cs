using System.Text;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The partial name of a field, linked to those of the fields above it: a field's fully qualified name, kept as the walk
/// met it, whose text is made only when asked.
/// </summary>
/// <remarks>
/// A tree as deep as the file allows gives a link per field, never a string per field: each name made costs the depth it
/// is at, and only the names asked for are made.
/// </remarks>
/// <param name="partial">The field's <c>/T</c>, resolved; anything but a string names nothing.</param>
/// <param name="parent">The link of the nearest field above it with a <c>/T</c>, or null.</param>
internal sealed class FieldNameLink(PdfObject? partial, FieldNameLink? parent)
{
    /// <summary>
    /// Makes the fully qualified name: the partial names from the root down, joined by periods (ISO 32000-1, 12.7.3.2); null
    /// when no link holds a string.
    /// </summary>
    public string? ToQualifiedName()
    {
        var parts = new Stack<string>();

        for (var link = this; link is not null; link = link.Parent)
        {
            if (link.Partial is PdfString text)
            {
                parts.Push(text.ToText());
            }
        }

        if (parts.Count == 0)
        {
            return null;
        }

        var name = new StringBuilder();

        while (parts.TryPop(out var part))
        {
            name.Append(name.Length == 0 ? string.Empty : ".").Append(part);
        }

        return name.ToString();
    }

    private PdfObject? Partial => partial;

    private FieldNameLink? Parent => parent;
}
