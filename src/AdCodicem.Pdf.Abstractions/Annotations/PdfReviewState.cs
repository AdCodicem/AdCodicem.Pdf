using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What someone says of an annotation in a reply that is only that, its <c>/State</c> (ISO 32000-2, 12.5.6.3, table 174).</summary>
/// <remarks>
/// The named values are those the standard lists. <see cref="Marked"/> and <see cref="Unmarked"/> are of the <c>Marked</c> model, the others of the
/// <c>Review</c> model. A file may write another, which reads as itself, up to 127 characters.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "What someone says of an annotation, such as Accepted.")]
public readonly partial struct PdfReviewState : IValueObjectValidator<string>
{
    /// <summary>The change is accepted.</summary>
    [KnownValue]
    public static readonly PdfReviewState Accepted = Known("Accepted");

    /// <summary>It is rejected.</summary>
    [KnownValue]
    public static readonly PdfReviewState Rejected = Known("Rejected");

    /// <summary>It is given up.</summary>
    [KnownValue]
    public static readonly PdfReviewState Cancelled = Known("Cancelled");

    /// <summary>It is done.</summary>
    [KnownValue]
    public static readonly PdfReviewState Completed = Known("Completed");

    /// <summary>Nothing is said of it: what was said before is taken back.</summary>
    [KnownValue]
    public static readonly PdfReviewState None = Known("None");

    /// <summary>The annotation is ticked.</summary>
    [KnownValue]
    public static readonly PdfReviewState Marked = Known("Marked");

    /// <summary>It is not ticked.</summary>
    [KnownValue]
    public static readonly PdfReviewState Unmarked = Known("Unmarked");

    /// <summary>Gets the model the state is of, its <c>/StateModel</c>; null for a state the standard does not name.</summary>
    internal string? Model => Value switch
    {
        "Marked" or "Unmarked" => "Marked",
        "Accepted" or "Rejected" or "Cancelled" or "Completed" or "None" => "Review",
        _ => null,
    };

    /// <summary>Accepts a text of one character at least, without a null character: a file writes a state as a text, in any language.</summary>
    /// <param name="value">The text.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => value.Length > 0 && !value.Contains('\0', StringComparison.Ordinal)
        ? ValidationResult.Success
        : ValidationResult.InvalidFormat("A review state is a text of one character at least, without a null character.");
}
