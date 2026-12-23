namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that opens another PDF file (ISO 32000-1, 12.6.4.3), made with <see cref="PdfOutlineTarget.ToRemote"/>.
/// </summary>
public sealed record PdfRemoteTarget : PdfOutlineTarget
{
    internal PdfRemoteTarget(string file, PdfRemoteDestination destination) => (File, Destination) = (file, destination);

    /// <summary>
    /// Gets the file, as its file specification writes it, its separators <c>/</c> under ISO 32000-1 (7.11.2): relative to the
    /// item's document or absolute.
    /// </summary>
    public string File { get; }

    /// <summary>Gets where the file opens; one that holds null where the item says nothing, or nothing ISO 32000 defines.</summary>
    public PdfRemoteDestination Destination { get; }
}
