namespace AdCodicem.Pdf.Annotations;

/// <summary>The line that ties a free text to what it is about, as the file has it (<see cref="PdfFreeTextAnnotation.Callout"/>).</summary>
public sealed record PdfCallout
{
    internal PdfCallout(ValueList<PdfPoint> points, PdfLineEnding ending) => (Points, Ending) = (points, ending);

    /// <summary>Gets the points the line goes through, its <c>/CL</c>: from the one it shows to the text, by a bend where there are three.</summary>
    public IReadOnlyList<PdfPoint> Points { get; }

    /// <summary>Gets what the line is ended with at the point it shows, the annotation's <c>/LE</c>; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding Ending { get; }
}
