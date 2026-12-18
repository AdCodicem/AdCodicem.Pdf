using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Leaves the parts' permissions (<c>/Perms</c>; M06, *Catalog structures*) out of the output: usage rights
/// (<c>/UR3</c>, and the older <c>/UR</c>) are a signature over the document as its author wrote it, which no merge keeps
/// valid, so each part that grants them is reported (<see cref="PdfOperationCode.UsageRightsRemoved"/>).
/// </summary>
/// <remarks>
/// A certification (<c>/DocMDP</c>) is the signed-part and certified-part policies' to refuse or report, from the part's
/// signatures, before anything is written; any other key of <c>/Perms</c> is reported as a catalog entry left out.
/// </remarks>
internal sealed class PermsMerge : CatalogMerge
{
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName UR3 = PdfName.Get("UR3");
    private static readonly PdfName UR = PdfName.Get("UR");
    private static readonly PdfName DocMDP = PdfName.Get("DocMDP");

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == Perms;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.InPlace)
        {
            // The document pages are inserted into keeps its permissions: the save's write guard says what they allow.
            output.Keep(part.Source.Catalog, Perms);
            return;
        }

        if (part.Source.Catalog.GetDictionary(Perms) is not { } permissions)
        {
            return;
        }

        PdfName? rights = null;

        foreach (var (key, _) in permissions)
        {
            if (key == UR3 || key == UR)
            {
                rights ??= key;
            }
            else if (key != DocMDP)
            {
                output.Report(
                    PdfOperationCode.CatalogEntryDropped,
                    $"The catalog's /Perms {key} is not carried by a merge: it was left out.",
                    part.Source.Reported);
            }
        }

        if (rights is not null)
        {
            output.Report(
                PdfOperationCode.UsageRightsRemoved,
                $"The part grants usage rights (/Perms {rights}), a signature no merge keeps valid: they were removed.",
                part.Source.Reported);
        }
    }
}
