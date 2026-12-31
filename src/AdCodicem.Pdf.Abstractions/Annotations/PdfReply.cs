namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// What someone answers to an annotation, or says of it with a <see cref="PdfReviewState"/> (<see cref="IPdfAnnotator.Reply"/>,
/// <see cref="IPdfAnnotator.Review"/>). Immutable, and safe to share.
/// </summary>
/// <remarks>
/// It has no place, no color and no layer of its own: viewers show it in the thread of what it answers. As for an annotation, no date and no name
/// comes from a clock or from chance (<see cref="PdfAnnotationSpec"/>).
/// </remarks>
public sealed record PdfReply
{
    /// <summary>Gets what the answer says, its <c>/Contents</c>; null for nothing, which a review state alone may say.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Contents
    {
        get;
        init => field = SpecText.Checked(value, nameof(Contents));
    }

    /// <summary>Gets who answers, its <c>/T</c>; null to say nothing of it.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Author
    {
        get;
        init => field = SpecText.Checked(value, nameof(Author));
    }

    /// <summary>Gets what the answer is about, in a few words, its <c>/Subj</c>; null to say nothing of it.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Subject
    {
        get;
        init => field = SpecText.Checked(value, nameof(Subject));
    }

    /// <summary>Gets when the answer was made, its <c>/M</c> and its <c>/CreationDate</c>, to the second; null to say nothing of it.</summary>
    public DateTimeOffset? Date { get; init; }

    /// <summary>Gets what the answer is known by among the annotations of its page, its <c>/NM</c>; null for a name the annotator derives.</summary>
    /// <exception cref="ArgumentException">The value is its type's default, which names nothing.</exception>
    public PdfAnnotationName? Name
    {
        get;
        init => field = value is { } name && string.IsNullOrEmpty(name.Value)
            ? throw new ArgumentException("The value names no annotation.", nameof(Name))
            : value;
    }

    /// <summary>Starts an answer that says nothing yet.</summary>
    /// <returns>The builder.</returns>
    public static PdfReplyBuilder CreateBuilder() => new(new PdfReply());

    /// <summary>Starts an answer from this one.</summary>
    /// <returns>A builder that holds what this answer holds.</returns>
    public PdfReplyBuilder ToBuilder() => new(this);
}
