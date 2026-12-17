using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// Thrown when an edit would break what the document says it conforms to — the PDF/A or PDF/UA part its metadata claims, or the
/// version of PDF it declares —, refused before anything changes.
/// </summary>
/// <remarks>
/// The edits refused are those of <see cref="IPdfAttachmentCollection"/>, whose members say what each claim asks of a file: the
/// message names the claim, the rule and, where one exists, what the caller sets for the edit to go through.
/// </remarks>
public sealed class PdfConformanceException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="message">The message.</param>
    public PdfConformanceException(string message)
        : base(message)
    {
    }
}
