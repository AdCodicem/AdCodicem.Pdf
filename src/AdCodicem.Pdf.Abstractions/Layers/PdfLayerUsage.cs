namespace AdCodicem.Pdf.Layers;

/// <summary>
/// What a layer is used for, as its document says (<c>/Usage</c>, ISO 32000-1, Table 102). Each property is null where it says nothing.
/// </summary>
/// <remarks>
/// It hides nothing by itself: a configuration says which of it applies, to which layers and when, and
/// <see cref="IPdfLayerCollection.VisibilityFor"/> follows it.
/// </remarks>
public sealed record PdfLayerUsage
{
    /// <summary>Gets the usage of a layer whose document says nothing of it.</summary>
    internal static PdfLayerUsage None { get; } = new();

    /// <summary>Gets whether the layer is meant to be shown on a screen (<c>/View</c>).</summary>
    public bool? IsViewed { get; init; }

    /// <summary>Gets whether the layer is meant to be printed (<c>/Print</c>).</summary>
    public bool? IsPrinted { get; init; }

    /// <summary>Gets whether the layer is meant to be kept where the document is saved in a format that has no layers (<c>/Export</c>).</summary>
    public bool? IsExported { get; init; }

    /// <summary>Gets what a layer made for printing holds.</summary>
    public PdfLayerPrintKind? PrintKind { get; init; }

    /// <summary>Gets the magnifications the layer is meant to be seen at.</summary>
    public PdfLayerZoomRange? Zoom { get; init; }

    /// <summary>Gets the language of what the layer holds.</summary>
    public PdfLayerLanguage? Language { get; init; }

    /// <summary>Gets whom the layer is meant for.</summary>
    public PdfLayerAudience? Audience { get; init; }

    /// <summary>Gets the part of the page's setting the layer holds.</summary>
    public PdfLayerPageElement? PageElement { get; init; }

    /// <summary>Gets what the application that made the layer says of it.</summary>
    public PdfLayerCreator? Creator { get; init; }
}
