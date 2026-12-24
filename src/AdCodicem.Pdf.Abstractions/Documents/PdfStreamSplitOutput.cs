namespace AdCodicem.Pdf.Documents;

/// <summary>The output that writes each part into a stream the caller opens (<see cref="PdfSplitOutput.To"/>).</summary>
/// <remarks>
/// The stream of a part whose write fails, or is canceled, is closed as the others are, holding what was written before the
/// failure, which is no document.
/// </remarks>
public sealed record PdfStreamSplitOutput : PdfSplitOutput
{
    internal PdfStreamSplitOutput(Func<PdfSplitPart, Stream> open) => Open = open;

    /// <summary>Gets what opens the stream of a part, which the write closes.</summary>
    public Func<PdfSplitPart, Stream> Open { get; }
}
