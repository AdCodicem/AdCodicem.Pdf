using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A straight line, as the file has it.</summary>
public sealed record PdfLineAnnotation : PdfShapeAnnotation
{
    internal PdfLineAnnotation()
    {
    }

    /// <summary>Gets where the line starts and ends, its <c>/L</c>, and what it is ended with there, its <c>/LE</c>; null where the file does not give both points.</summary>
    public PdfLineEnds? Ends { get; internal init; }

    /// <summary>Gets the color inside the endings, its <c>/IC</c>, each amount brought within 0 and 1; null for none.</summary>
    public PdfColor? Fill { get; internal init; }

    /// <summary>Gets a value indicating whether <see cref="PdfAnnotation.Contents"/> is written along the line (<c>/Cap</c>).</summary>
    public bool IsCaptioned { get; internal init; }

    /// <summary>
    /// Gets how far the line is drawn from its two points, in points, by lines that lead to it (<c>/LL</c>): above it, from the first to the last, where
    /// positive; 0 for no such lines.
    /// </summary>
    public double LeaderLength { get; internal init; }
}
