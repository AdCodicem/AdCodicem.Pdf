namespace AdCodicem.Pdf.Documents;

/// <summary>How an <see cref="IPdfStamper"/> puts marks on documents. Immutable, and safe to share.</summary>
/// <remarks>It has no setting yet: those of tagged, signed and already marked documents come with what handles them (M09).</remarks>
public sealed record PdfStampOptions
{
    /// <summary>Gets the options of a stamper given none.</summary>
    public static PdfStampOptions Default { get; } = new();

    /// <summary>Starts options from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfStampOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Starts options from these.</summary>
    /// <returns>A builder that holds what these options hold.</returns>
    public PdfStampOptionsBuilder ToBuilder() => new(this);
}
