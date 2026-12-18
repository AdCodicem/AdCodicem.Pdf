using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document says of itself in its document information dictionary (<c>/Info</c>; ISO 32000-2, 14.3.3): its title,
/// author, subject and keywords, the application that created it and the one that produced the file, and its two dates.
/// Immutable, and safe to share.
/// </summary>
/// <remarks>
/// Each entry is one the XMP metadata has an equivalent for, and is written in both forms (ADR 40); an entry left null is
/// not written. A date is written to the second, with its offset from universal time: a fraction of a second is not.
/// </remarks>
public sealed record PdfDocumentInformation
{
    /// <summary>Gets the document's title (<c>/Title</c>, <c>dc:title</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Title
    {
        get;
        init => field = Text(value, nameof(Title));
    }

    /// <summary>
    /// Gets the name of the person who created the document (<c>/Author</c>, <c>dc:creator</c>), or null for none; several
    /// people are separated by <c>"; "</c>, as a reader joins the items of <c>dc:creator</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Author
    {
        get;
        init => field = Text(value, nameof(Author));
    }

    /// <summary>Gets the document's subject (<c>/Subject</c>, <c>dc:description</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Subject
    {
        get;
        init => field = Text(value, nameof(Subject));
    }

    /// <summary>Gets keywords associated with the document (<c>/Keywords</c>, <c>pdf:Keywords</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Keywords
    {
        get;
        init => field = Text(value, nameof(Keywords));
    }

    /// <summary>
    /// Gets the name of the application that created the document's original content (<c>/Creator</c>,
    /// <c>xmp:CreatorTool</c>), or null for none.
    /// </summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Creator
    {
        get;
        init => field = Text(value, nameof(Creator));
    }

    /// <summary>Gets the name of the application that produced the file (<c>/Producer</c>, <c>pdf:Producer</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string? Producer
    {
        get;
        init => field = Text(value, nameof(Producer));
    }

    /// <summary>Gets when the document was created (<c>/CreationDate</c>, <c>xmp:CreateDate</c>), or null for none.</summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>Gets when the document was last modified (<c>/ModDate</c>, <c>xmp:ModifyDate</c>), or null for none.</summary>
    public DateTimeOffset? ModificationDate { get; init; }

    /// <summary>Refuses a text with a lone surrogate, which a text string written in UTF-16 cannot hold.</summary>
    private static string? Text(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        var rest = value.AsSpan();

        while (!rest.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(rest, out _, out var read) != System.Buffers.OperationStatus.Done)
            {
                var at = value.Length - rest.Length;
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The text holds a lone surrogate, U+{(int)value[at]:X4} at character {at}, which no text string encodes."),
                    name);
            }

            rest = rest[read..];
        }

        return value;
    }
}
