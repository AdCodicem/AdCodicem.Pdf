namespace AdCodicem.Pdf.Barcodes;

/// <summary>A reference the creditor's accounting reads by itself.</summary>
public sealed record SepaReferenceRemittance : SepaRemittance
{
    internal SepaReferenceRemittance(CreditorReference reference) => Reference = reference;

    /// <summary>Gets the reference.</summary>
    public CreditorReference Reference { get; }
}
