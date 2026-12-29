namespace AdCodicem.Pdf.Documents;

/// <summary>A document of a <see cref="PdfBatesMap"/>, and the numbers it was given. Immutable, and compared by what it holds.</summary>
public sealed record PdfBatesMapEntry
{
    /// <summary>Initializes an entry.</summary>
    /// <param name="name">What the document is known by, its file name most often.</param>
    /// <param name="range">The numbers of its pages.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="range"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank, or holds a lone surrogate, which no JSON writes.</exception>
    public PdfBatesMapEntry(string name, PdfBatesRange range)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(range);

        if (!System.Text.Unicode.Utf16.IsValid(name))
        {
            throw new ArgumentException("The name holds a lone surrogate, which UTF-16 does not encode.", nameof(name));
        }

        (Name, Range) = (name, range);
    }

    /// <summary>Gets what the document is known by.</summary>
    public string Name { get; }

    /// <summary>Gets the numbers of its pages.</summary>
    public PdfBatesRange Range { get; }
}
