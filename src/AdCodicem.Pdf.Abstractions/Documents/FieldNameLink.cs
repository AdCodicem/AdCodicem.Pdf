using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The partial name of a field, linked to those of the fields above it: a field's fully qualified name, kept as the walk
/// met it, whose text is made only when asked.
/// </summary>
/// <remarks>
/// A tree as deep as the file allows gives a link per entry of a field, never a string per field: each name made costs the
/// depth it is at, and is made each time it is asked, never kept. What the name weighs is known as the link is made.
/// </remarks>
internal sealed class FieldNameLink
{
    private readonly PdfString? _partial;
    private readonly FieldNameLink? _parent;

    /// <summary>Initializes a link.</summary>
    /// <param name="partial">The field's <c>/T</c>, when it is a string; null otherwise.</param>
    /// <param name="parent">The link of the nearest field above it with a <c>/T</c>, or null.</param>
    public FieldNameLink(PdfString? partial, FieldNameLink? parent)
    {
        _partial = partial;
        _parent = parent;
        var above = parent?.Weight ?? 0;
        Weight = partial is null ? above : above + partial.Length + (parent?.HasText == true ? 1 : 0);
        HasText = partial is not null || parent?.HasText == true;
        Links = (parent?.Links ?? 0) + 1;
    }

    /// <summary>
    /// Gets the links of the chain, this one included: what making the name walks, whatever its strings weigh — a link
    /// whose <c>/T</c> is no string adds nothing to <see cref="Weight"/>, and is walked all the same.
    /// </summary>
    public long Links { get; }

    /// <summary>
    /// Gets the bytes the name's strings and the periods between them take, which bound the characters it decodes to: a
    /// string decodes to no more characters than it has bytes.
    /// </summary>
    public long Weight { get; }

    /// <summary>Gets a value indicating whether a link of the chain holds a string.</summary>
    private bool HasText { get; }

    /// <summary>
    /// Makes the fully qualified name: the partial names from the root down, joined by periods, an empty one included
    /// (ISO 32000-1, 12.7.3.2); null when no link holds a string. A string several links share is decoded once.
    /// </summary>
    public string? ToQualifiedName()
    {
        if (!HasText)
        {
            return null;
        }

        var parts = new List<string>();
        var decoded = new Dictionary<PdfString, string>(ReferenceEqualityComparer.Instance);

        for (var link = this; link is not null; link = link._parent)
        {
            if (link._partial is { } text)
            {
                if (!decoded.TryGetValue(text, out var part))
                {
                    part = text.ToText();
                    decoded.Add(text, part);
                }

                parts.Add(part);
            }
        }

        parts.Reverse();
        return string.Join('.', parts);
    }
}
