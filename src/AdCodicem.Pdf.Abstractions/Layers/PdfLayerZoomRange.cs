using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Layers;

/// <summary>The magnifications a layer is meant to be seen at (<c>/Zoom</c>, ISO 32000-1, Table 102).</summary>
/// <param name="Min">The lowest; null where it is seen however small the page is shown.</param>
/// <param name="Max">The one under which the layer is shown, itself left out; null where it is seen however large the page is shown.</param>
public sealed record PdfLayerZoomRange(PdfMagnification? Min, PdfMagnification? Max)
{
    /// <summary>Tells whether the layer is meant to be seen at <paramref name="zoom"/>.</summary>
    /// <param name="zoom">The magnification.</param>
    /// <returns>True from <see cref="Min"/> to under <see cref="Max"/>.</returns>
    public bool Contains(PdfMagnification zoom) => !(zoom < Min) && !(zoom >= Max);
}
