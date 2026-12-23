using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document says of itself in its document information dictionary (<c>/Info</c>; ISO 32000-2, 14.3.3): its title,
/// author, subject and keywords, the application that created it and the one that produced the file, and its two dates.
/// Immutable, and safe to share.
/// </summary>
/// <remarks>
/// Each entry is one the XMP metadata has an equivalent for; an entry left null is not written. A text is refused when it
/// holds what neither form could carry: a lone surrogate, which no text string encodes, or a character XML 1.0 cannot hold
/// — a control character but tab, line feed and carriage return, U+FFFE or U+FFFF —, which the packet could not take. A
/// date is written to the second, with its offset from universal time: a fraction of a second is not.
/// </remarks>
public sealed record PdfDocumentInformation
{
    /// <summary>Gets the document's title (<c>/Title</c>, <c>dc:title</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Title
    {
        get;
        init => field = Text(value, nameof(Title));
    }

    /// <summary>
    /// Gets the name of the person who created the document (<c>/Author</c>, <c>dc:creator</c>), or null for none; several
    /// people are separated by <c>"; "</c>, as a reader joins the items of <c>dc:creator</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Author
    {
        get;
        init => field = Text(value, nameof(Author));
    }

    /// <summary>Gets the document's subject (<c>/Subject</c>, <c>dc:description</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Subject
    {
        get;
        init => field = Text(value, nameof(Subject));
    }

    /// <summary>Gets keywords associated with the document (<c>/Keywords</c>, <c>pdf:Keywords</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Keywords
    {
        get;
        init => field = Text(value, nameof(Keywords));
    }

    /// <summary>
    /// Gets the name of the application that created the document's original content (<c>/Creator</c>,
    /// <c>xmp:CreatorTool</c>), or null for none.
    /// </summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Creator
    {
        get;
        init => field = Text(value, nameof(Creator));
    }

    /// <summary>Gets the name of the application that produced the file (<c>/Producer</c>, <c>pdf:Producer</c>), or null for none.</summary>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, or a character XML cannot hold (<see cref="PdfDocumentInformation"/>).</exception>
    public string? Producer
    {
        get;
        init => field = Text(value, nameof(Producer));
    }

    /// <summary>Gets when the document was created (<c>/CreationDate</c>, <c>xmp:CreateDate</c>), or null for none.</summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>Gets when the document was last modified (<c>/ModDate</c>, <c>xmp:ModifyDate</c>), or null for none.</summary>
    public DateTimeOffset? ModificationDate { get; init; }

    /// <summary>Gives a builder that starts with nothing given.</summary>
    /// <returns>The builder.</returns>
    public static PdfDocumentInformationBuilder CreateBuilder() => new(new PdfDocumentInformation());

    /// <summary>Gives a builder that starts from this information, which stays as it is.</summary>
    /// <returns>The builder.</returns>
    public PdfDocumentInformationBuilder ToBuilder() => new(this);

    /// <summary>Refuses a text that holds a lone surrogate, or a character XML cannot hold, naming it and where it is.</summary>
    private static string? Text(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(c))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The text holds a lone surrogate, U+{(int)c:X4} at character {i}, which no text string encodes."),
                    name);
            }
            else if ((c < 0x20 && c is not ('\t' or '\n' or '\r')) || c is '\uFFFE' or '\uFFFF')
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The text holds U+{(int)c:X4} at character {i}, which XML cannot hold: the document's metadata could not take it."),
                    name);
            }
        }

        return value;
    }
}
