namespace AdCodicem.Pdf.Documents;

/// <summary>The version of PDF a save writes, when the caller chooses one (<see cref="PdfSaveOptions.Version"/>).</summary>
/// <remarks>
/// The version written is the later of the one chosen and the minimum the document needs: a document is never written below
/// the version it declares, nor below what its features need, each raise reported as
/// <see cref="Diagnostics.PdfDiagnosticCodes.WriteVersionRaised"/> (ADR 40).
/// </remarks>
public enum PdfOutputVersion
{
    /// <summary>PDF 1.7, ISO 32000-1: the base of PDF/A-2, PDF/A-3, Factur-X and PDF/UA-1.</summary>
    Pdf17,

    /// <summary>PDF 2.0, ISO 32000-2: the base of PDF/A-4, PDF/UA-2 and the ISO/TS 32001 to 32005 extensions.</summary>
    Pdf20,
}
