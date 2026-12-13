using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FileRootDirect"/>: the trailer's <c>/Root</c> is an indirect reference, not the catalog
/// written in the trailer (ISO 32000-1, Table 15).
/// </summary>
/// <remarks>
/// The reader takes a direct dictionary of <c>/Type /Catalog</c>, or one holding <c>/Pages</c>, as the catalog it is: the
/// file reads as written, and <see cref="PdfValidationRuleId.FileRootInvalid"/>, whose error is the reader choosing a
/// catalog the file does not name, does not apply. A warning (ADR 45): an object no reference names has no number for an
/// incremental update to replace it under, nor for a signature or a structure to name it by. A direct dictionary that is no
/// catalog is <see cref="PdfValidationRuleId.FileRootInvalid"/>'s; one a guard cut, which the reader takes for the catalog as
/// read, is no reference whatever lay past the cut, and is reported. It judges the trailer
/// <see cref="PdfValidationRuleId.FileRootInvalid"/> judges: the one the chain gave, as written; where the chain gave no
/// index, the one the rebuild merged.
/// </remarks>
internal sealed class RootDirectRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FileRootDirect;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var structure = context.Structure;
        var reader = context.Document.Reader;
        PdfValidationLocation trailer;

        if (structure.ChainRead)
        {
            // /Root as the chain's trailer wrote it, which the reader took for the catalog as the document opened: whole, or
            // cut by a guard and taken as read, which is no reference whatever lay past the cut.
            if (!structure.TrailerRead || !(structure.RootUsable || structure.RootCutByGuard) || structure.RootAsWritten is not PdfDictionary)
            {
                return;
            }

            // A chain that gave an index read its newest section, whose trailer the merged one starts from.
            trailer = PdfValidationLocation.AtPosition(structure.Sections[0].TrailerLocation);
        }
        else
        {
            // The rebuild's trailer: a catalog its search took is written as a reference, so a direct one is the trailer's.
            if (!reader.HasCatalog || context.Document.Trailer.GetRaw(PdfName.Root) is not PdfDictionary)
            {
                return;
            }

            trailer = reader.TrailerLocation >= 0 ? PdfValidationLocation.AtPosition(reader.TrailerLocation) : default;
        }

        if (context.HasRoomFor(this))
        {
            context.Report(
                this,
                trailer,
                "The trailer's /Root is the document catalog written in the trailer, not an indirect reference to it.",
                "Write the catalog as an indirect object, and point /Root at it.");
        }
    }
}
