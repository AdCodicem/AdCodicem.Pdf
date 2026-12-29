namespace AdCodicem.Pdf.Documents;

/// <summary>What an operation does where what it is asked breaks the PDF/A or PDF/UA claim the document's metadata makes.</summary>
public enum PdfConformancePolicy
{
    /// <summary>It is refused with a <see cref="Diagnostics.PdfConformanceException"/>, which names what breaks the claim, the claim and the clause.</summary>
    RefuseConformanceLoss,

    /// <summary>It is done, and the claim it breaks taken out of the metadata, which the report says: what the document says of itself stays true.</summary>
    RemoveBrokenClaims,
}
