using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// What the change rules of the <c>signature</c> family need of a signature's classified changes: its verdict, and the count
/// and first of the changes it forbids and of those no class explains. A validation keeps this, never the changes: what it
/// holds grows with the signatures, not with their changes.
/// </summary>
/// <param name="Verdict">The verdict on the changes after the signature.</param>
/// <param name="Forbidden">How many changes break a permission.</param>
/// <param name="FirstForbidden">The first change that breaks a permission; null when none does.</param>
/// <param name="Unexplained">How many changes of class <see cref="PdfChangeClass.Other"/> break no permission.</param>
/// <param name="FirstUnexplained">The first of those; null when there is none.</param>
internal readonly record struct SignatureChangeSummary(
    PdfChangeVerdict Verdict, int Forbidden, PdfObjectChange? FirstForbidden, int Unexplained, PdfObjectChange? FirstUnexplained)
{
    /// <summary>Summarizes <paramref name="changes"/>.</summary>
    /// <param name="changes">A signature's classified changes.</param>
    public static SignatureChangeSummary Of(PdfSignatureChanges changes)
    {
        var forbidden = 0;
        var unexplained = 0;
        PdfObjectChange? firstForbidden = null;
        PdfObjectChange? firstUnexplained = null;

        foreach (var change in changes.Changes)
        {
            if (change.BrokenPermission is not null)
            {
                firstForbidden ??= change;
                forbidden++;
            }
            else if (change.Class == PdfChangeClass.Other)
            {
                firstUnexplained ??= change;
                unexplained++;
            }
        }

        return new SignatureChangeSummary(changes.Verdict, forbidden, firstForbidden, unexplained, firstUnexplained);
    }
}
