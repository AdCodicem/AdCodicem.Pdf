using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A straight line, as the file has it.</summary>
public sealed record PdfLineAnnotation : PdfShapeAnnotation
{
    internal PdfLineAnnotation()
    {
    }

    /// <summary>Gets the two ends of the line, its <c>/L</c>; empty where the file does not give both.</summary>
    public IReadOnlyList<PdfPoint> Points { get; internal init; } = ValueList<PdfPoint>.Empty;

    /// <summary>Gets what the line is ended with at its first point; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding StartEnding { get; internal init; } = PdfLineEnding.None;

    /// <summary>Gets what the line is ended with at its last point; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding EndEnding { get; internal init; } = PdfLineEnding.None;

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
