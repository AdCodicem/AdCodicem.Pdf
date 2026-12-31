using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>How an <see cref="IPdfAnnotator"/> writes annotations on documents. Immutable, and safe to share.</summary>
public sealed record PdfAnnotatorOptions
{
    /// <summary>Gets the options of an annotator given none.</summary>
    public static PdfAnnotatorOptions Default { get; } = new();

    /// <summary>
    /// Gets what is done with an annotation that breaks the PDF/A or PDF/UA claim of the document it is put on. It is refused by default, by the
    /// call that puts it, before anything changes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is no policy.</exception>
    public PdfConformancePolicy Conformance
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Conformance), value, "The value is not a conformance policy.");
    }

    /// <summary>Starts options from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfAnnotatorOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public PdfAnnotatorOptionsBuilder ToBuilder() => new(this);
}
