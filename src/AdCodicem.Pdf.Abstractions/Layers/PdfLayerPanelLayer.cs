namespace AdCodicem.Pdf.Layers;

/// <summary>A line of the panel that is a layer, which a reader shows or hides.</summary>
public sealed record PdfLayerPanelLayer : PdfLayerPanelItem
{
    /// <summary>Initializes a line.</summary>
    /// <param name="layer">The layer.</param>
    /// <param name="level">How far it is indented.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is negative.</exception>
    public PdfLayerPanelLayer(PdfLayer layer, int level)
        : base(level)
    {
        ArgumentNullException.ThrowIfNull(layer);
        Layer = layer;
    }

    /// <summary>Gets the layer.</summary>
    public PdfLayer Layer { get; }
}
