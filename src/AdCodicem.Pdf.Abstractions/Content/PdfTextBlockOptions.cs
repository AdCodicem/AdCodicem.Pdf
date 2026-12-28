using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>How a text is laid in a rectangle. Immutable, and safe to share.</summary>
public sealed record PdfTextBlockOptions
{
    /// <summary>Gets the options of a block given none.</summary>
    public static PdfTextBlockOptions Default { get; } = new();

    /// <summary>Gets where the lines stand; <see cref="PdfTextAlignment.Left"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfTextAlignment"/>'s.</exception>
    public PdfTextAlignment Alignment
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Alignment), value, "The value is not an alignment.");
    }

    /// <summary>Gets the distance from a line to the next, as a multiple of the text's size; 1.2 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, or no reader holds it.</exception>
    public double LineSpacing
    {
        get;
        init => field = ContentNumber.IsWritable(value) && !ContentNumber.IsWrittenZero(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(LineSpacing), value, "A spacing is a multiple above 0.");
    } = 1.2;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfTextBlockOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfTextBlockOptionsBuilder ToBuilder() => new(this);
}
