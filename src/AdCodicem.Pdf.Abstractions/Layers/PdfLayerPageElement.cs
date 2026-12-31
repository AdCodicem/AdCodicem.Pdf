namespace AdCodicem.Pdf.Layers;

/// <summary>The part of the page's setting a layer holds (<c>/PageElement</c>, ISO 32000-1, Table 102).</summary>
public enum PdfLayerPageElement
{
    /// <summary>A header or a footer.</summary>
    HeaderFooter,

    /// <summary>An image or a drawing in front of the page's content, as a watermark over it is.</summary>
    Foreground,

    /// <summary>An image or a drawing behind the page's content.</summary>
    Background,

    /// <summary>A logo.</summary>
    Logo,
}
