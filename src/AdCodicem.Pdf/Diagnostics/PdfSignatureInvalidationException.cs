namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// Thrown when a save would invalidate the document's signatures and the caller did not say it may: a full rewrite of a
/// signed document, which renumbers and rewrites every byte its signatures cover.
/// </summary>
/// <remarks>
/// An incremental update (<see cref="Documents.PdfSaveMode.Incremental"/>), which appends the changes after the signed
/// bytes, saves a signed document without invalidating its signatures. <see cref="Documents.PdfSaveOptions.AllowInvalidatingSignatures"/> lets a full rewrite go on,
/// and the save then reports each loss as <see cref="PdfDiagnosticCodes.WriteSignatureInvalidated"/>.
/// </remarks>
public sealed class PdfSignatureInvalidationException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    public PdfSignatureInvalidationException(string message)
        : base(message)
    {
    }
}
