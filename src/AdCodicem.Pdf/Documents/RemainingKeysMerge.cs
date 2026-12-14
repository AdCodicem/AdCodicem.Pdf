using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The last row of M06's catalog table: a key of a part's catalog that no other row names — <c>/PieceInfo</c>,
/// <c>/SpiderInfo</c>, <c>/NeedsRendering</c>, <c>/DPartRoot</c>, a private key — is the base's, carried as it is; each
/// other part's is left out and reported by name (<see cref="PdfOperationCode.CatalogEntryDropped"/>).
/// </summary>
/// <remarks>
/// A key another row names is never this merge's, even before the merge that carries it exists: until then the assembly
/// leaves it out and reports it, rather than carrying the base's as a structure that would no longer hold — an outline
/// whose items lost their <c>/Parent</c>, a form whose fields lost theirs.
/// </remarks>
internal sealed class RemainingKeysMerge : CatalogMerge
{
    /// <summary>The keys of every row of the table but the last, looked up in order: a catalog has a few dozen keys.</summary>
    private static readonly PdfName[] TableKeys =
    [
        PdfName.Type,
        PdfName.Pages,
        PdfName.Version,
        PdfName.Get("Extensions"),
        PdfName.Get("PageLabels"),
        PdfName.Dests,
        PdfName.Names,
        PdfName.Outlines,
        PdfName.Get("AcroForm"),
        PdfName.Get("OCProperties"),
        PdfName.OutputIntents,
        PdfName.StructTreeRoot,
        PdfName.MarkInfo,
        PdfName.Lang,
        PdfName.Metadata,
        PdfName.Get("ViewerPreferences"),
        PdfName.Get("PageMode"),
        PdfName.Get("PageLayout"),
        PdfName.Get("OpenAction"),
        PdfName.Get("AA"),
        PdfName.Get("URI"),
        PdfName.Get("Threads"),
        PdfName.Get("Perms"),
        PdfName.Get("DSS"),
        PdfName.Get("Legal"),
        PdfName.Get("Collection"),
        PdfName.Get("AF"),
        PdfName.Get("Requirements"),
    ];

    private readonly PdfDictionary _kept = new();

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => Array.IndexOf(TableKeys, key) < 0;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        foreach (var (key, value) in part.Source.Catalog)
        {
            if (!Owns(key))
            {
                continue;
            }

            if (!part.Source.IsBase)
            {
                output.Report(
                    PdfOperationCode.CatalogEntryDropped,
                    $"The catalog's {key} is the base part's alone: this part's was left out.",
                    part.Source.Reported);
            }
            else if (part.Copier.Carry(value, part.Buffer) is not PdfNull and var carried)
            {
                _kept.Set(key, carried);
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        foreach (var (key, value) in _kept)
        {
            output.Catalog.Set(key, value);
        }
    }
}
