namespace AdCodicem.Pdf.Documents;

/// <summary>Writes each part into a stream the caller opens for it, closed after.</summary>
/// <param name="open">What opens the stream of a part.</param>
internal sealed class StreamSplitTarget(Func<PdfSplitPart, Stream> open) : SplitTarget
{
    /// <inheritdoc/>
    public override ValueTask<Stream> OpenAsync(PdfSplitPart part, bool async, CancellationToken cancellationToken) =>
        new(open(part) ?? throw new InvalidOperationException($"The function given to PdfSplitOutput.To gave no stream for '{part.FileName}'."));

    /// <inheritdoc/>
    public override ValueTask CompleteAsync(PdfSplitPart part, Stream stream, bool async) => Close(stream, async);

    /// <inheritdoc/>
    public override ValueTask AbandonAsync(Stream stream, bool async) => Close(stream, async);
}
