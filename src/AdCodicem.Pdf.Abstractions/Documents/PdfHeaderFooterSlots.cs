namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a header, or a footer, says on one line: on the left, in the center and on the right, each a text with fields or nothing
/// (<see cref="PdfHeaderFooter"/>). Immutable, and safe to share.
/// </summary>
public sealed record PdfHeaderFooterSlots
{
    /// <summary>Gets the slots that say nothing.</summary>
    public static PdfHeaderFooterSlots Empty { get; } = new();

    /// <summary>Gets what is written against the left margin, or null for nothing.</summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default, or has a field an exhibit stamp alone fills.</exception>
    public PdfStampText? Left
    {
        get;
        init => field = Checked(value, nameof(Left));
    }

    /// <summary>Gets what is written in the middle of the page, or null for nothing.</summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default, or has a field an exhibit stamp alone fills.</exception>
    public PdfStampText? Center
    {
        get;
        init => field = Checked(value, nameof(Center));
    }

    /// <summary>Gets what is written against the right margin, or null for nothing.</summary>
    /// <exception cref="ArgumentException">The value is white space alone, or its type's default, or has a field an exhibit stamp alone fills.</exception>
    public PdfStampText? Right
    {
        get;
        init => field = Checked(value, nameof(Right));
    }

    /// <summary>Gets whether none of the three says anything.</summary>
    public bool IsEmpty => Left is null && Center is null && Right is null;

    /// <summary>Starts slots that say nothing.</summary>
    /// <returns>The builder.</returns>
    public static PdfHeaderFooterSlotsBuilder CreateBuilder() => new(Empty);

    /// <summary>Starts slots from these.</summary>
    /// <returns>A builder that holds what these hold.</returns>
    public PdfHeaderFooterSlotsBuilder ToBuilder() => new(this);

    private static PdfStampText? Checked(PdfStampText? value, string name)
    {
        if (value is not { } text)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(text.Value))
        {
            throw new ArgumentException("A slot says something, or is null.", name);
        }

        PdfStamp.RefuseFieldsOfAPiece(text, name);
        return text;
    }
}
