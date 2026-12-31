using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The frame a viewer draws around a link (<see cref="PdfLink.Frame"/>). Immutable, and safe to share.</summary>
public sealed record PdfLinkFrame
{
    /// <summary>Makes a frame.</summary>
    /// <param name="width">How wide its line is, in default user space units.</param>
    /// <param name="color">Its color.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is no positive number.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is null.</exception>
    public PdfLinkFrame(double width, PdfColor color)
    {
        ArgumentNullException.ThrowIfNull(color);
        Width = double.IsFinite(width) && width > 0 ? width : throw new ArgumentOutOfRangeException(nameof(width), width, "A frame's line has some width.");
        Color = color;
    }

    /// <summary>Gets how wide the line is, in default user space units.</summary>
    public double Width { get; }

    /// <summary>Gets the line's color.</summary>
    public PdfColor Color { get; }
}
