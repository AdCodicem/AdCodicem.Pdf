namespace AdCodicem.Pdf.Documents;

/// <summary>How an <see cref="IPdfStamper"/> puts marks on documents. Immutable, and safe to share.</summary>
public sealed record PdfStampOptions
{
    /// <summary>Gets the options of a stamper given none.</summary>
    public static PdfStampOptions Default { get; } = new();

    /// <summary>
    /// Gets what is done with a mark that breaks the PDF/A or PDF/UA claim of the document it is put on. It is refused by default: by the
    /// call that puts it, before anything changes, but for what a drawing of the caller's draws, which the save alone knows, and refuses
    /// as it is drawn.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no policy.</exception>
    public PdfConformancePolicy Conformance
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Conformance), value, "The value is not a conformance policy.");
    }

    /// <summary>
    /// Gets a value indicating whether a mark takes the place of the one a page of the file has under its identifier
    /// (<see cref="PdfMark.Id"/>), so that stamping a file again updates its marks: true by default. False refuses the call, and marks nothing.
    /// </summary>
    public bool ReplacesMarks { get; init; } = true;

    /// <summary>Starts options from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfStampOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public PdfStampOptionsBuilder ToBuilder() => new(this);
}
