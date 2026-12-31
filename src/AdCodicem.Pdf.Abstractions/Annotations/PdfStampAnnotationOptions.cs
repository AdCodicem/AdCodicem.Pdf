using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What a stamp put as an annotation says beside what it draws (<see cref="IPdfAnnotator.Stamp(IPdfDocument, PdfStamp, PdfStampAnnotationOptions?)"/>). Immutable, and safe to share.</summary>
/// <remarks>What it looks like, how much it hides and where it stands are the stamp's own. A date and a name not given are not made up, as for every annotation (<see cref="PdfAnnotationSpec"/>).</remarks>
public sealed record PdfStampAnnotationOptions
{
    /// <summary>Gets the options of a stamp given none.</summary>
    public static PdfStampAnnotationOptions Default { get; } = new();

    /// <inheritdoc cref="PdfAnnotationSpec.Name" path="/summary"/>
    /// <exception cref="ArgumentException">The value is its type's default, which names nothing.</exception>
    public PdfAnnotationName? Name
    {
        get;
        init => field = value is { } name && string.IsNullOrEmpty(name.Value)
            ? throw new ArgumentException("The value names no annotation.", nameof(Name))
            : value;
    }

    /// <summary>
    /// Gets what a viewer may take the stamp for, its <c>/Name</c>; null to say nothing of it. It draws nothing: the stamp looks as it was made. A reader
    /// that is told nothing takes a stamp for a <see cref="PdfStampName.Draft"/>, and shows it as it looks all the same.
    /// </summary>
    /// <exception cref="ArgumentException">The value is its type's default, which names nothing.</exception>
    public PdfStampName? Meaning
    {
        get;
        init => field = value is { } name && string.IsNullOrEmpty(name.Value)
            ? throw new ArgumentException("The value names no stamp.", nameof(Meaning))
            : value;
    }

    /// <inheritdoc cref="PdfAnnotationSpec.Contents" path="/summary"/>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Contents
    {
        get;
        init => field = SpecText.Checked(value, nameof(Contents));
    }

    /// <summary>Gets when the stamp was put, its <c>/M</c> and its <c>/CreationDate</c>, to the second; null to say nothing of it.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Gets who put the stamp, its <c>/T</c>; null to say nothing of it.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Author
    {
        get;
        init => field = SpecText.Checked(value, nameof(Author));
    }

    /// <inheritdoc cref="PdfMarkupAnnotationSpec.Subject" path="/summary"/>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Subject
    {
        get;
        init => field = SpecText.Checked(value, nameof(Subject));
    }

    /// <summary>Gets a value indicating whether viewers keep the stamp from being moved, changed or deleted; false by default.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Starts options from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfStampAnnotationOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public PdfStampAnnotationOptionsBuilder ToBuilder() => new(this);
}
