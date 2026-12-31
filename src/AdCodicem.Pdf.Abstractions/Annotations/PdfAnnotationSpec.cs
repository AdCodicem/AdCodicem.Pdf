using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// An annotation an <see cref="IPdfAnnotator"/> writes on a page of an existing document (ADR 76). It is always valid, where one read from a file
/// (<see cref="PdfAnnotation"/>) says what the file does. Immutable, and safe to share.
/// </summary>
/// <remarks>
/// No date and no name comes from a clock or from chance: a date not given is left out, and a name not given is derived from the page, the kind of
/// annotation and its content, so that the same calls write the same bytes.
/// </remarks>
public closed record PdfAnnotationSpec
{
    private protected PdfAnnotationSpec()
    {
    }

    /// <summary>
    /// Gets what the annotation is known by among those of its page, its <c>/NM</c>; null for a name the annotator derives.
    /// </summary>
    /// <exception cref="ArgumentException">The value is its type's default, which names nothing.</exception>
    public PdfAnnotationName? Name
    {
        get;
        init => field = value is { } name && string.IsNullOrEmpty(name.Value)
            ? throw new ArgumentException("The value names no annotation.", nameof(Name))
            : value;
    }

    /// <summary>Gets what the annotation says, its <c>/Contents</c>: the text of its window, and what stands for it where it is read aloud; null for nothing.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Contents
    {
        get;
        init => field = SpecText.Checked(value, nameof(Contents));
    }

    /// <summary>Gets when the annotation was made, its <c>/M</c> and, but for a link, its <c>/CreationDate</c>, to the second; null to say nothing of it.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Gets a value indicating whether viewers keep the annotation from being moved, changed or deleted; false by default.</summary>
    public bool IsLocked { get; init; }

    /// <summary>
    /// Gets the name of the layer the annotation is in, which is created, shown, in a document that has none of that name; null for none. Of several
    /// layers of that name, the first is taken.
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty, or has a lone surrogate, which no text of a file writes.</exception>
    public string? Layer
    {
        get;
        init => field = value is { Length: 0 }
            ? throw new ArgumentException("A layer's name is not empty.", nameof(Layer))
            : SpecText.Checked(value, nameof(Layer));
    }

    /// <summary>Gets where the annotation is seen; <see cref="PdfVisibility.EverywhereAlike"/> by default, the only one PDF/A allows.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfVisibility"/>'s.</exception>
    public PdfVisibility Visibility
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Visibility), value, "The value is not where an annotation is seen.");
    }
}
