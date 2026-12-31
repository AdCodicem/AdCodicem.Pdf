namespace AdCodicem.Pdf.Layers;

/// <summary>A line of the panel a viewer lists the layers in (<see cref="PdfLayerConfiguration.Panel"/>): a layer, or a title over some.</summary>
public closed record PdfLayerPanelItem
{
    private protected PdfLayerPanelItem(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        Level = level;
    }

    /// <summary>Gets how far the line is indented: 0 at the edge, one more than the line it is under.</summary>
    public int Level { get; }
}
