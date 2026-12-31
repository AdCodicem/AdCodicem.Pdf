namespace AdCodicem.Pdf.Layers;

/// <summary>The source of a configuration a caller made, which holds what it was given and nothing else.</summary>
internal sealed class NoLayerConfigurationSource : ILayerConfigurationSource
{
    private NoLayerConfigurationSource()
    {
    }

    public static NoLayerConfigurationSource Instance { get; } = new();

    public IReadOnlyList<PdfLayer> ReadShown() => [];

    public IReadOnlyList<PdfLayer> ReadLocked() => [];

    public IReadOnlyList<IReadOnlyList<PdfLayer>> ReadRadioGroups() => [];

    public IReadOnlyList<PdfLayerPanelItem> ReadPanel() => [];
}
