namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Reads the lists of a <see cref="PdfLayerConfiguration"/>, which asks it each time: a file may have thousands of configurations list the same thousands of
/// layers, and only the source knows which of them are worth keeping.
/// </summary>
internal interface ILayerConfigurationSource
{
    /// <summary>Gives the layers the configuration shows before anything the document is opened for applies.</summary>
    IReadOnlyList<PdfLayer> ReadShown();

    /// <summary>Gives the layers a viewer does not let its user change.</summary>
    IReadOnlyList<PdfLayer> ReadLocked();

    /// <summary>Gives the sets of layers of which one is shown at a time.</summary>
    IReadOnlyList<IReadOnlyList<PdfLayer>> ReadRadioGroups();

    /// <summary>Gives the lines of a viewer's panel.</summary>
    IReadOnlyList<PdfLayerPanelItem> ReadPanel();
}
