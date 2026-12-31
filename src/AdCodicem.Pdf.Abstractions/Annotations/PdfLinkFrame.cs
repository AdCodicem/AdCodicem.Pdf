using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The frame a viewer draws around a link (<see cref="PdfLink.Frame"/>). Immutable, and safe to share.</summary>
public sealed record PdfLinkFrame
{
    /// <summary>Makes a frame.</summary>
    /// <param name="width">How wide its line is.</param>
    /// <param name="color">Its color.</param>
    /// <exception cref="ArgumentException"><paramref name="width"/> is the default one, which is no length.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfLinkFrame(PdfLength width, PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Width = width.Made(nameof(width));
        Color = color;
    }

    /// <summary>Gets how wide the line is.</summary>
    public PdfLength Width { get; }

    /// <summary>Gets the line's color.</summary>
    public PdfColor Color { get; }
}
