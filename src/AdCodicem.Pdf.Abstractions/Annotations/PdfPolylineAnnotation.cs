using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An open line through several points, as the file has it.</summary>
public sealed record PdfPolylineAnnotation : PdfShapeAnnotation
{
    internal PdfPolylineAnnotation()
    {
    }

    /// <summary>Gets the points the line goes through, its <c>/Vertices</c>; empty where the file gives none.</summary>
    public IReadOnlyList<PdfPoint> Points { get; internal init; } = ValueList<PdfPoint>.Empty;

    /// <summary>Gets what the line is ended with at its first point; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding StartEnding { get; internal init; } = PdfLineEnding.None;

    /// <summary>Gets what the line is ended with at its last point; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding EndEnding { get; internal init; } = PdfLineEnding.None;

    /// <summary>Gets the color inside the endings, its <c>/IC</c>, each amount brought within 0 and 1; null for none.</summary>
    public PdfColor? Fill { get; internal init; }
}
