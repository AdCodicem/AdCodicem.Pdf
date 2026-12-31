namespace AdCodicem.Pdf.Annotations;

/// <summary>Where a line starts and ends, and what it is ended with there, as the file has it (<see cref="PdfLineAnnotation.Ends"/>).</summary>
public sealed record PdfLineEnds
{
    internal PdfLineEnds(PdfPoint start, PdfLineEnding startEnding, PdfPoint end, PdfLineEnding endEnding) =>
        (Start, StartEnding, End, EndEnding) = (start, startEnding, end, endEnding);

    /// <summary>Gets where the line starts.</summary>
    public PdfPoint Start { get; }

    /// <summary>Gets what it is ended with there; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding StartEnding { get; }

    /// <summary>Gets where the line ends.</summary>
    public PdfPoint End { get; }

    /// <summary>Gets what it is ended with there; <see cref="PdfLineEnding.None"/> where the file does not say.</summary>
    public PdfLineEnding EndEnding { get; }
}
