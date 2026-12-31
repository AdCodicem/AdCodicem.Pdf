namespace AdCodicem.Pdf.Layers;

/// <summary>What a document is opened for, which its layers may be shown or hidden by (ISO 32000-1, 8.11.4.4).</summary>
public enum PdfLayerEvent
{
    /// <summary>The document is read on a screen.</summary>
    View,

    /// <summary>The document is printed.</summary>
    Print,

    /// <summary>The document is saved in a format that has no layers, as an image.</summary>
    Export,
}
