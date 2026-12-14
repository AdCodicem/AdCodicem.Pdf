using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges how the parts ask a viewer to show them (<c>/ViewerPreferences</c>, <c>/PageMode</c>, <c>/PageLayout</c>; M06,
/// *Catalog structures*): the base's, carried as they are, every key of the preferences kept; the other parts', which
/// describe documents the output no longer is, left out.
/// </summary>
internal sealed class ViewerPreferencesMerge : CatalogMerge
{
    private static readonly PdfName ViewerPreferences = PdfName.Get("ViewerPreferences");
    private static readonly PdfName PageMode = PdfName.Get("PageMode");
    private static readonly PdfName PageLayout = PdfName.Get("PageLayout");

    private readonly PdfDictionary _kept = new();

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == ViewerPreferences || key == PageMode || key == PageLayout;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (!part.Source.IsBase)
        {
            return;
        }

        Keep(part, ViewerPreferences);
        Keep(part, PageMode);
        Keep(part, PageLayout);
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        foreach (var (key, value) in _kept)
        {
            output.Catalog.Set(key, value);
        }
    }

    private void Keep(in CatalogPart part, PdfName key)
    {
        if (part.Source.Catalog.GetRaw(key) is { } value && part.Copier.Carry(value, part.Buffer) is not PdfNull and var carried)
        {
            _kept.Set(key, carried);
        }
    }
}
