namespace AdCodicem.Pdf.Layers;

/// <summary>What the application that made a layer says of it (<c>/CreatorInfo</c>, ISO 32000-1, Table 102).</summary>
/// <param name="Name">The application; empty where the file does not name it.</param>
/// <param name="Kind">What the layer holds; null where the file does not say.</param>
public sealed record PdfLayerCreator(string Name, PdfLayerContentKind? Kind);
