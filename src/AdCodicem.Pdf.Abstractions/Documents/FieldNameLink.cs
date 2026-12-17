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

    /// <summary>
    /// Makes the fully qualified name a message quotes, as <see cref="ToQualifiedName()"/> does but from the field up, going
    /// up <paramref name="levels"/> links at most and keeping <paramref name="maxBytes"/> bytes of strings and periods at
    /// most: past either, it starts with an ellipsis, the cut keeping the end of the string it falls in, which tells two
    /// fields apart. What it walks and decodes is bounded by those counts, whatever the tree and its strings weigh.
    /// </summary>
    /// <param name="levels">The links walked at most, this one included.</param>
    /// <param name="maxBytes">The bytes of the strings and periods kept at most.</param>
    public string? ToQualifiedName(int levels, int maxBytes)
    {
        if (!HasText)
        {
            return null;
        }

        if (Links <= levels && Weight <= maxBytes)
        {
            return ToQualifiedName();
        }

        var parts = new List<string>();
        var prefix = string.Empty;
        var length = -1L;
        var walked = 0;

        for (var link = this; link is not null; link = link._parent)
        {
            if (walked++ == levels)
            {
                prefix = "….";
                break;
            }

            if (link._partial is not { } partial)
            {
                continue;
            }

            if (length + 1 + partial.Length > maxBytes)
            {
                parts.Add(Tail(partial, (int)Math.Max(0, maxBytes - length - 1)));
                prefix = "…";
                break;
            }

            parts.Add(partial.ToText());
            length += 1 + partial.Length;
        }

        parts.Reverse();
        return prefix + string.Join('.', parts);
    }

    /// <summary>
    /// Gives <paramref name="text"/> as a name kept for a message holds it: a copy, sharing no buffer the reader parsed, of it
    /// whole up to <paramref name="maxBytes"/> bytes; past them, of its last bytes, more than <paramref name="maxBytes"/> still
    /// with its byte order mark, so that <see cref="ToQualifiedName(int, int)"/> cuts the name there, as it would the string.
    /// </summary>
    public static PdfString Kept(PdfString text, int maxBytes)
    {
        if (text.Length > maxBytes && Last(text, maxBytes + 3) is { } end && end.Length > maxBytes)
        {
            return end;
        }

        // Whole: up to maxBytes, and past them where its end would not be — a UTF-16 string one odd byte past them —, so that
        // a message still cuts it.
        return new PdfString(text.Bytes.ToArray());
    }

    /// <summary>Gives what the last bytes of <paramref name="text"/> decode to, as <see cref="Last"/> keeps them.</summary>
    private static string Tail(PdfString text, int room) => Last(text, room).ToText();

    /// <summary>
    /// Gives the last bytes of <paramref name="text"/>, <paramref name="room"/> at most with its byte order mark, where it has
    /// one, kept in front of them: a UTF-16 string's taken up to its last whole code unit, and as many as keep them whole; a
    /// string with no mark's without a first byte that would start one, so that they decode as the string does.
    /// </summary>
    private static PdfString Last(PdfString text, int room)
    {
        var span = text.Bytes.Span;
        var mark = span is [0xFE, 0xFF, ..] ? 2 : span is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0;
        var end = mark == 2 ? mark + ((span.Length - mark) & ~1) : span.Length;
        var body = Math.Max(0, room - mark);
        body = Math.Min(mark == 2 ? body & ~1 : body, end - mark);

        if (mark == 0 && span[(end - body)..end] is [0xFE, 0xFF, ..] or [0xEF, 0xBB, 0xBF, ..])
        {
            body--;
        }

        var kept = new byte[mark + body];
        span[..mark].CopyTo(kept);
        span[(end - body)..end].CopyTo(kept.AsSpan(mark));
        return new PdfString(kept);
    }
}
