namespace AdCodicem.Pdf.Layers;

/// <summary>A line of the panel that is a title over the lines under it, and no layer.</summary>
public sealed record PdfLayerPanelTitle : PdfLayerPanelItem
{
    /// <summary>Initializes a line.</summary>
    /// <param name="title">The title.</param>
    /// <param name="level">How far it is indented.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is negative.</exception>
    public PdfLayerPanelTitle(string title, int level)
        : base(level)
    {
        ArgumentNullException.ThrowIfNull(title);
        Title = title;
    }

    /// <summary>Gets the title.</summary>
    public string Title { get; }
}
