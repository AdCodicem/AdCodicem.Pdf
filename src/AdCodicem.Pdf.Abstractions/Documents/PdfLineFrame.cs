using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>Lines around a stamp, one point thick each. Immutable, and safe to share; built by <see cref="CreateBuilder"/>.</summary>
public sealed record PdfLineFrame : PdfStampFrame
{
    /// <summary>Gets a frame of one black line, square, with nothing painted within it.</summary>
    public static PdfLineFrame Default { get; } = new();

    /// <summary>Gets what its corners are; <see cref="PdfFrameCorners.Squared"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFrameCorners"/>'s.</exception>
    public PdfFrameCorners Corners
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Corners), value, "The value is not a frame's corners.");
    }

    /// <summary>Gets how many lines it has; <see cref="PdfFrameLines.One"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFrameLines"/>'s.</exception>
    public PdfFrameLines Lines
    {
        get;
        init => field = Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(Lines), value, "The value is not a frame's lines.");
    }

    /// <summary>Gets the color of its lines; <see cref="PdfColor.Black"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Color));
            field = value;
        }
    } = PdfColor.Black;

    /// <summary>Gets the color painted within it, behind the stamp; null, the default, to let the page show.</summary>
    public PdfColor? Fill { get; init; }

    /// <summary>Gets the room between its lines and what the stamp holds, in points; 6 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, or no finite number a reader holds.</exception>
    public double Padding
    {
        get;
        init
        {
            PdfContentWriter.CheckNumber(value, nameof(Padding));
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(Padding));
            field = value;
        }
    } = 6;

    /// <summary>Starts a frame from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfLineFrameBuilder CreateBuilder() => new(Default);

    /// <summary>Starts a frame from this one.</summary>
    /// <returns>A builder that holds what this frame holds.</returns>
    public PdfLineFrameBuilder ToBuilder() => new(this);
}
