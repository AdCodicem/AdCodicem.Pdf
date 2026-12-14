using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the parts' document actions (<c>/AA</c>: before closing, saving or printing; M06, *Catalog structures*): the
/// base's are carried as they are, each other part's left out and reported
/// (<see cref="PdfOperationCode.DocumentActionDropped"/>), as one document closes, saves and prints once.
/// </summary>
internal sealed class DocumentActionsMerge : CatalogMerge
{
    private static readonly PdfName AA = PdfName.Get("AA");

    private PdfObject? _kept;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == AA;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetRaw(AA) is not { } actions)
        {
            return;
        }

        if (part.Source.IsBase)
        {
            _kept = part.Copier.Carry(actions, part.Buffer);
        }
        else
        {
            output.Report(
                PdfOperationCode.DocumentActionDropped,
                "The part's document actions (/AA) are not the base's: they were left out.",
                part.Source.Reported);
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_kept is not (null or PdfNull))
        {
            output.Catalog.Set(AA, _kept);
        }
    }
}
